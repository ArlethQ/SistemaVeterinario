using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Services;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <param name="TextoDirecto">Respuesta ya redactada para el usuario. Si viene, no hace falta otra llamada al modelo.</param>
/// <param name="Tramite">Herramienta y datos con los que continúa, cuando lo pedido era de otro trámite (una cirugía pedida como cita).</param>
/// <param name="EsAviso">El texto dice por qué no se puede hacer lo pedido.</param>
public sealed record ResultadoEjecucionToolIa(
    string JsonParaModelo,
    List<EnlaceNavegacionIaDto> Enlaces,
    AccionPendienteIaDto? AccionPendiente = null,
    string? TextoDirecto = null,
    (string Herramienta, string Argumentos)? Tramite = null,
    bool EsAviso = false,
    string? TextoSiSoloPreguntaPorEl = null,
    List<DosisConsultada>? Dosis = null);

public sealed partial class AsistenteIaToolsService(
    IEFactCatalogService catalogoService,
    IAdmisionFacturacionService admisionService,
    ISqlDataService sql,
    IDbContextFactory<AppDbContext> dbFactory,
    IEmpresaVeterinariaActual empresaActual,
    SessionStateService session,
    AsistenteIaKnowledgeCatalog knowledgeCatalog,
    AsistenteIaExpedienteService expedienteService,
    IKardexService kardexService,
    IHospitalizacionService hospitalizacionService,
    FoliosEmpresaService folios,
    IGestionMigradaService gestionService,
    IPeluqueriaService peluqueriaService,
    IPetshopService petshopService,
    DosisMedicamentosService dosisMedicamentos,
    ILogger<AsistenteIaToolsService> logger)
{
    // Sin escapar las tildes: con \u00f3 el modelo gasta más tokens y lee peor. Nunca se escribe en HTML.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    // Omite los campos vacíos del expediente: menos tokens y sin "null" que la IA pueda interpretar.
    private static readonly JsonSerializerOptions JsonExpediente = new(JsonOptions)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };
    private const int MaxEnlacesPacientes = 10;

    private static readonly string[] SubcategoriasProtegidasBienes =
    [
        "vacunacion",
        "desparasitacion",
        "antiparasitario externo"
    ];

    private static readonly IReadOnlyList<OpenAiToolDefinition> ToolDefinitions =
    [
        ToolPeluqueria,
        ToolAgendarPeluqueria,
        ToolPetshop,
        ToolDosis,
        // ======================= FASE 1 — SOLO LECTURA =======================
        new OpenAiToolDefinition
        {
            Name = "buscar_modulo_sistema",
            Description = "Busca pantallas, rutas y módulos de e-ForVets permitidos para el usuario actual para guiarlo sobre dónde realizar una tarea (ej. configurar precios de consulta, crear productos, agendar citas, facturar, inventario).",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "consulta": {
                      "type": "string",
                      "description": "Texto o intención del usuario, por ejemplo 'precios de consulta', 'crear producto', 'inventario', 'citas', 'factura'."
                    }
                  },
                  "required": ["consulta"]
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "buscar_paciente_o_tutor",
            Description = "Busca pacientes (mascotas) y tutores (propietarios) registrados únicamente en la empresa activa por nombre, apellido, cédula o número de historia clínica (NHCL). Sin `texto` devuelve la LISTA de pacientes registrados: úsala así cuando pregunten qué pacientes, mascotas o nombres hay, o cuando el usuario no sepa el nombre. Si no hay coincidencias, sugiere nombres parecidos.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "texto": {
                      "type": "string",
                      "description": "Nombre de la mascota, nombre/apellido del tutor, cédula/RUC o folio NHCL. Omítelo para listar todos los pacientes."
                    },
                    "especie": { "type": "string", "description": "Solo sin `texto`: limita la lista a una especie ('perros', 'gatos', 'aves')." },
                    "pagina": { "type": "integer", "description": "Página de la lista de pacientes (5 por página), desde 1. Solo sin `texto`." }
                  },
                  "required": []
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_catalogo_productos_servicios",
            Description = "Consulta productos (bienes), medicamentos, vacunas, servicios y tarifas de consulta predeterminadas de la empresa actual, incluyendo precio, IVA, categoría y stock disponible.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "texto": {
                      "type": "string",
                      "description": "Nombre, código o palabra clave del producto o servicio. Omítelo si preguntan en general qué hay. Para buscar varias alternativas a la vez, sepáralas con comas (ej. 'maropitant, ondansetron, metronidazol, ampicilina, lactato ringer'). Busca por principio activo o nombre comercial, no por enfermedad."
                    },
                    "tipo": {
                      "type": "string",
                      "enum": ["B", "S", "TODOS"],
                      "description": "'B' para bienes/productos con inventario, 'S' para servicios y consultas, 'TODOS' para ambos."
                    },
                    "soloConStock": { "type": "boolean", "description": "true cuando pregunten qué hay disponible o en stock: devuelve solo productos con existencias en la sucursal activa." }
                  },
                  "required": []
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_citas_agenda",
            Description = "Consulta las citas médicas de una sucursal, de cualquier época, incluyendo modalidad (Presencial, En línea, A domicilio), médico y estado.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "fechaInicio": {
                      "type": "string",
                      "description": "Fecha inicial en formato YYYY-MM-DD. Si se omiten ambas fechas, usa hoy, o todo el historial si envías paciente o todoElHistorial."
                    },
                    "fechaFin": {
                      "type": "string",
                      "description": "Fecha final en formato YYYY-MM-DD. Si se omite, usa la misma fecha inicial."
                    },
                    "paciente": { "type": "string", "description": "Nombre de la mascota, del tutor o del médico, para ver solo sus citas." },
                    "todoElHistorial": { "type": "boolean", "description": "true para buscar en todas las fechas, por ejemplo la primera cita registrada o cuántas hay en total." },
                    "ordenarPor": { "type": "string", "enum": ["mas_antiguas", "mas_recientes"], "description": "Por defecto 'mas_antiguas' (orden cronológico)." },
                    "pagina": { "type": "integer", "description": "Página de 10 citas, desde 1." },
                    "sucursal": { "type": "string", "description": "Nombre de la sucursal si el usuario menciona una (ej. 'Quito'), o 'todas'. Por defecto, la sucursal activa. Solo los administradores pueden consultar otras sucursales." }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_ordenes_activas",
            Description = "Cuenta y lista las órdenes activas (sin finalizar) de una sucursal, de cualquier fecha, con la cantidad por estado igual que en la pantalla Recepción de órdenes. NO sirve para ver una orden concreta por su número ni lo que se recetó en ella: para eso usa resumir_historial_paciente con numeroOrden. Tampoco para CREAR una orden: eso se hace en la pantalla Recepción de órdenes (usa buscar_modulo_sistema).",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "filtro": {
                      "type": "string",
                      "description": "Texto opcional para filtrar por nombre de mascota, tutor, médico, turno, número de orden o estado ('En triaje', 'Para cirugía'). NUNCA pongas aquí el nombre de una sucursal."
                    },
                    "sucursal": { "type": "string", "description": "Nombre de la sucursal si el usuario menciona una (ej. 'Quito'), o 'todas'. Por defecto, la sucursal activa. Solo los administradores pueden consultar otras sucursales." }
                  }
                }
                """)
        },

        new OpenAiToolDefinition
        {
            Name = "buscar_ordenes",
            Description = "Busca en TODO el historial de órdenes de atención, de cualquier paciente, fecha y estado: la primera o la última orden, cuántas hay, las de un período o las que registró o atendió el propio usuario. Úsala para preguntas generales sobre órdenes que no se limitan a un paciente.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "alcance": {
                      "type": "string",
                      "enum": ["todas", "registradas_por_mi", "atendidas_por_mi"],
                      "description": "'registradas_por_mi': las que creó el usuario ('que registré', 'que creé'). 'atendidas_por_mi': en las que es el médico ('que atendí'). 'todas': cualquiera. Por defecto 'todas'."
                    },
                    "ordenarPor": {
                      "type": "string",
                      "enum": ["mas_antiguas", "mas_recientes"],
                      "description": "'mas_antiguas' para la primera orden; 'mas_recientes' para la última. Por defecto 'mas_recientes'."
                    },
                    "paciente": { "type": "string", "description": "Nombre de la mascota o del tutor, solo si el usuario quiere limitarlo a uno." },
                    "fechaInicio": { "type": "string", "description": "Desde esta fecha, YYYY-MM-DD. Opcional." },
                    "fechaFin": { "type": "string", "description": "Hasta esta fecha inclusive, YYYY-MM-DD. Opcional." },
                    "limite": { "type": "integer", "description": "Cuántas órdenes devolver, de 1 a 20. Por defecto 5; usa 1 para 'la primera' o 'la última'." },
                    "pagina": { "type": "integer", "description": "Página de resultados, desde 1. Úsala para seguir viendo más órdenes." },
                    "soloAbiertas": { "type": "boolean", "description": "true para limitarla a órdenes sin terminar." },
                    "sucursal": { "type": "string", "description": "Nombre de la sucursal si el usuario menciona una (ej. 'Quito'), o 'todas'. Por defecto, la sucursal activa. Usa 'todas' si pregunta por la empresa completa, el sistema o el total de todas las sucursales; no lo arrastres de una pregunta anterior. Solo los administradores pueden consultar otras sucursales." }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "resumir_historial_paciente",
            Description = "Obtiene el expediente clínico registrado de UN paciente (consultas, órdenes con lo recetado, cantidades, indicaciones, entrega, exámenes y procedimientos solicitados, evoluciones, diagnósticos, vacunas, antecedentes y advertencias) para resumirlo o responder preguntas sobre su historial. Solo lectura. Si el usuario menciona un NÚMERO DE ORDEN (ej. 'qué le mandé en la orden 53526'), envía numeroOrden directamente: encuentra cualquier orden, antigua o ya procesada, sin necesitar el paciente. Incluye una línea de tiempo con todas sus órdenes desde la primera; el detalle es de las más recientes, salvo que pidas un período con fechaInicio y fechaFin. Si no hay número de orden, envía el nombre de la mascota en `paciente`, tal como lo dijo el usuario: NO lo busques antes, la herramienta lo encuentra y pregunta si hay varios.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "paciente": {
                      "type": "string",
                      "description": "Nombre de la mascota tal como lo dijo el usuario, con su tutor si lo mencionó. Solo si no se sabe el nombre, su NHCL. No hace falta si envías numeroOrden."
                    },
                    "numeroOrden": {
                      "type": "integer",
                      "description": "Número de la orden de atención tal como aparece en pantalla, sin '#' (ej. 53526). Cada sucursal tiene su propia numeración."
                    },
                    "sucursal": {
                      "type": "string",
                      "description": "Solo con numeroOrden: sucursal de la orden, si el usuario nombró una o si la orden es de otra sucursal. Por defecto, la activa."
                    },
                    "fechaInicio": {
                      "type": "string",
                      "description": "Opcional, YYYY-MM-DD. Trae el detalle desde esta fecha; úsala para épocas antiguas del historial."
                    },
                    "fechaFin": {
                      "type": "string",
                      "description": "Opcional, YYYY-MM-DD. Trae el detalle hasta esta fecha inclusive."
                    }
                  }
                }
                """)
        },

        new OpenAiToolDefinition
        {
            Name = "preparar_borrador_alta",
            Description = "Reúne lo registrado en UNA orden para redactar un borrador de alta: indicaciones para el tutor o epicrisis clínica. Úsala cuando pidan 'indicaciones de alta', 'qué le digo al dueño para la casa', 'epicrisis' o 'resumen de egreso'. No guarda nada: el médico revisa y copia el texto. Si no conoces el número de la orden, búscalo con buscar_ordenes.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "numeroOrden": { "type": "integer", "description": "Número de la orden tal como aparece en pantalla, sin '#'." },
                    "sucursal": { "type": "string", "description": "Sucursal de la orden, solo si el usuario nombró una distinta de la activa." },
                    "tipo": {
                      "type": "string",
                      "enum": ["indicaciones_tutor", "epicrisis"],
                      "description": "'indicaciones_tutor': hoja sencilla para la casa. 'epicrisis': resumen clínico de egreso. Por defecto 'indicaciones_tutor'."
                    }
                  },
                  "required": ["numeroOrden"]
                }
                """)
        },

        // ============== FASE 2 — PROPUESTAS CON CONFIRMACIÓN ==============
        new OpenAiToolDefinition
        {
            Name = "proponer_crear_producto",
            Description = "Llámala en cuanto el usuario dé el nombre, aunque falten datos: primero comprueba si ya existe y después indica qué falta. Prepara una tarjeta de confirmación para crear un PRODUCTO (Bien) en el catálogo de la empresa actual. NO guarda nada en la base de datos hasta que el usuario pulse 'Confirmar y guardar'. En la categoría Procedimientos solo Vacunación, Desparasitación y Antiparasitario externo son bienes.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "descripcion": {
                      "type": "string",
                      "description": "Nombre o descripción del producto/bien (ej. 'Amoxicilina 500mg tableta', 'Vacuna Polivalente')."
                    },
                    "codigo": {
                      "type": "string",
                      "description": "Código principal opcional del producto."
                    },
                    "categoria": {
                      "type": "string",
                      "description": "Solo el nombre de la CATEGORÍA de Bienes. Si el usuario escribe 'Categoría / Subcategoría' (ej. 'Farmacia / Fármacos'), envía aquí solo la parte antes de '/' ('Farmacia')."
                    },
                    "subcategoria": {
                      "type": "string",
                      "description": "Solo el nombre de la SUBCATEGORÍA. Si el usuario escribe 'Categoría / Subcategoría', envía aquí la parte después de '/' (ej. 'Fármacos')."
                    },
                    "precio": {
                      "type": "number",
                      "description": "Precio unitario de venta sin IVA. Puede omitirse si se envían costoPromedio y porcentajeGanancia."
                    },
                    "ivaPorcentaje": {
                      "type": "number",
                      "description": "Porcentaje de IVA (0, 5, 15, etc.). Por defecto 0 si no se indica."
                    },
                    "controlaInventario": {
                      "type": "boolean",
                      "description": "Si el producto controla stock/inventario. Por defecto true."
                    },
                    "unidad": {
                      "type": "string",
                      "description": "Unidad de medida (ej. 'UNIDAD', 'FRASCO', 'CAJA', 'DOSIS', 'ML'). Por defecto 'UNIDAD'."
                    },
                    "factorConversion": {
                      "type": "number",
                      "description": "Presentación / contenido por envase: cuántas unidades de medida trae 1 envase (ej. 'presentación de 20 unidades' = 20). Por defecto 1."
                    },
                    "costoPromedio": {
                      "type": "number",
                      "description": "Costo unitario opcional para calcular precio automáticamente con porcentajeGanancia."
                    },
                    "porcentajeGanancia": {
                      "type": "number",
                      "description": "Porcentaje de margen/ganancia opcional (ej. 30 para 30%)."
                    }
                  },
                  "required": ["descripcion"]
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_crear_servicio",
            Description = "Llámala en cuanto el usuario dé el nombre, aunque falten datos: primero comprueba si ya existe y después indica qué falta. Prepara una tarjeta de confirmación para crear un SERVICIO en el catálogo de la empresa actual. NO guarda nada en la base de datos hasta que el usuario pulse 'Confirmar y guardar'.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "descripcion": {
                      "type": "string",
                      "description": "Nombre o descripción del servicio (ej. 'Baño medicado canino', 'Limpieza dental')."
                    },
                    "codigo": {
                      "type": "string",
                      "description": "Código principal opcional del servicio."
                    },
                    "categoria": {
                      "type": "string",
                      "description": "Solo el nombre de la CATEGORÍA de Servicios. Si el usuario escribe 'Categoría / Subcategoría', envía aquí la parte antes de '/'."
                    },
                    "subcategoria": {
                      "type": "string",
                      "description": "Solo el nombre de la SUBCATEGORÍA de Servicios. Si el usuario escribe 'Categoría / Subcategoría', envía aquí la parte después de '/'."
                    },
                    "precio": {
                      "type": "number",
                      "description": "Precio unitario del servicio sin IVA."
                    },
                    "ivaPorcentaje": {
                      "type": "number",
                      "description": "Porcentaje de IVA (0, 5, 15, etc.). Por defecto 15 si no se indica."
                    }
                  },
                  "required": ["descripcion"]
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_editar_producto",
            Description = "Prepara una tarjeta de confirmación para MODIFICAR un producto o servicio que YA EXISTE en el catálogo de la empresa actual (precio, presentación, unidad, IVA, categoría, nombre, etc.). Úsala siempre que el usuario pida editar, cambiar o corregir un registro existente; NUNCA crees uno nuevo para eso. Llámala DIRECTAMENTE con el nombre que dijo el usuario, aunque no diga qué cambia. Envía solo los campos que cambian. NO guarda nada hasta que el usuario pulse 'Confirmar y guardar'.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "idProducto": {
                      "type": "integer",
                      "description": "Código interno del producto/servicio, SOLO si aparece en la conversación. No lo inventes: basta el nombre en `buscar`."
                    },
                    "buscar": {
                      "type": "string",
                      "description": "Nombre o código del registro a modificar, tal como lo dijo el usuario. No hace falta buscarlo antes."
                    },
                    "descripcion": { "type": "string", "description": "Nuevo nombre/descripción." },
                    "codigo": { "type": "string", "description": "Nuevo código principal." },
                    "categoria": { "type": "string", "description": "Nueva categoría (solo el nombre de la categoría)." },
                    "subcategoria": { "type": "string", "description": "Nueva subcategoría." },
                    "precio": { "type": "number", "description": "Nuevo precio unitario sin IVA." },
                    "ivaPorcentaje": { "type": "number", "description": "Nuevo porcentaje de IVA (0, 5, 15, etc.)." },
                    "unidad": { "type": "string", "description": "Nueva unidad de medida (solo productos)." },
                    "factorConversion": { "type": "number", "description": "Nueva presentación / contenido por envase (solo productos, ej. 20)." },
                    "controlaInventario": { "type": "boolean", "description": "Si controla inventario (solo productos)." }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_desactivar_producto",
            Description = "Prepara una tarjeta de confirmación para DESACTIVAR un producto o servicio existente del catálogo de la empresa actual. Úsala cuando el usuario pida eliminar, borrar, quitar o desactivar un registro: nunca se borra físicamente. Un registro por llamada. NO cambia nada hasta que el usuario pulse 'Sí, desactivar'.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "idProducto": {
                      "type": "integer",
                      "description": "Código interno del producto/servicio, SOLO si aparece en la conversación. No lo inventes: basta el nombre en `buscar`."
                    },
                    "buscar": {
                      "type": "string",
                      "description": "Nombre o código del registro a desactivar, tal como lo dijo el usuario. No hace falta buscarlo antes."
                    }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_activar_producto",
            Description = "Prepara una tarjeta de confirmación para volver a ACTIVAR un producto o servicio que está desactivado. Úsala cuando pidan activar, reactivar o habilitar un registro, o cuando digan 'actívalo' después de saber que está desactivado. No crees otro. NO cambia nada hasta que el usuario pulse 'Sí, activar'.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "idProducto": {
                      "type": "integer",
                      "description": "Código del producto/servicio, SOLO si aparece en la conversación. No lo inventes: basta el nombre en `buscar`."
                    },
                    "buscar": {
                      "type": "string",
                      "description": "Nombre o código del registro a activar, tal como lo dijo el usuario o como aparece en la conversación."
                    }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_disponibilidad_citas",
            Description = "Muestra los turnos LIBRES de los médicos en la sucursal activa. Úsala SOLO cuando pregunten qué horarios, turnos o médicos hay ('qué médicos hay', 'qué horas hay el lunes'), también en medio de una cita. No sirve para pedir ni completar una cita: para eso está proponer_agendar_cita. No necesita la especialidad: sin ella muestra a todos los médicos. Las citas ya agendadas se consultan con consultar_citas_agenda.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "fechaInicio": { "type": "string", "description": "YYYY-MM-DD. Si no se indica ninguna fecha, revisa los próximos 7 días." },
                    "fechaFin": { "type": "string", "description": "YYYY-MM-DD inclusive. Máximo 14 días por consulta." },
                    "medico": { "type": "string", "description": "Nombre del médico, solo si el usuario lo menciona." },
                    "especialidad": { "type": "string", "description": "Especialidad, solo si el usuario la menciona (ej. 'cardiología')." },
                    "atencion": {
                      "type": "string",
                      "enum": ["medicina_general", "procedimiento", "imagen", "laboratorio", "peluqueria"],
                      "description": "SOLO si el usuario lo dijo. 'procedimiento': vacuna, desparasitación, curación, etc."
                    },
                    "desdeHora": { "type": "string", "description": "HH:mm. Para 'en la tarde' usa 12:00." },
                    "hastaHora": { "type": "string", "description": "HH:mm. Para 'en la mañana' usa 11:59." }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_programar_cirugia",
            Description = "Programa una cirugía paso a paso en la sucursal activa (igual que Programación clínica) y prepara una tarjeta de confirmación; NO guarda nada hasta que el usuario confirme. Llámala con lo que el usuario haya dicho, aunque falte casi todo: responde FALTAN_DATOS con las preguntas del siguiente paso y sus opciones reales. «Hay que castrar a X» o «sacarle el bazo» también es pedirla: no preguntes tú los detalles. Envía SOLO datos que el usuario dijo en esta conversación; nunca elijas tú cirujano, ayudante, sala ni horas. No busques antes al paciente: basta su nombre.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "paciente": { "type": "string", "description": "Nombre de la mascota, SOLO si se dijo en la conversación; si no, omítelo. Si hay varias con ese nombre, añade el tutor o el NHCL que indicó el usuario." },
                    "procedimiento": { "type": "string", "description": "Nombre de la cirugía, SOLO si el usuario la nombró o eligió una de la lista; si la describió ('sacarle el bazo'), eso mismo. La especialidad del cirujano ('cardiología') no es la cirugía." },
                    "fecha": { "type": "string", "description": "YYYY-MM-DD." },
                    "cirujano": { "type": "string", "description": "Nombre del cirujano principal." },
                    "horaInicio": { "type": "string", "description": "HH:mm. Si dijo mañana, tarde, madrugada, am o pm, añádelo ('3 de la tarde')." },
                    "horaFin": { "type": "string", "description": "HH:mm, igual que horaInicio. Si dijo cuánto dura ('dos horas'), súmalo a la hora de inicio." },
                    "ayudante": { "type": "string", "description": "Nombre del ayudante (obligatorio, distinto del cirujano)." },
                    "sala": { "type": "string", "description": "Código de la sala de quirófano." },
                    "anestesiologo": { "type": "string", "description": "Nombre, o 'ninguno' si el usuario dijo que no habrá." },
                    "circulante": { "type": "string", "description": "Nombre, o 'ninguno' si el usuario dijo que no habrá." },
                    "intermitentes": { "type": "string", "description": "Personal rotativo o de apoyo, en texto libre, o 'ninguno'." }
                  },
                  "required": []
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_agendar_cita",
            Description = "Agenda una cita médica nueva en la sucursal activa: prepara una tarjeta de confirmación y NO guarda nada hasta que el usuario la confirme. Llámala DIRECTAMENTE en cuanto pidan una cita, aunque falte casi todo: responde qué preguntar, con opciones reales. No hagas tú esas preguntas ni busques antes al paciente: basta su nombre. Envía solo lo que dijo el usuario en la conversación; no completes paciente, tipo, motivo, modalidad, hora ni médico por tu cuenta. Una cita 'para cirugía', 'para operar' o 'para castrar' NO va aquí: usa proponer_programar_cirugia.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "paciente": {
                      "type": "string",
                      "description": "Nombre de la mascota, SOLO si se dijo en la conversación; si no, omítelo. Si hay varias con ese nombre, añade el tutor o el NHCL que indicó el usuario."
                    },
                    "fecha": { "type": "string", "description": "YYYY-MM-DD, solo si el usuario dijo el día." },
                    "hora": { "type": "string", "description": "HH:mm, solo si el usuario dijo la hora. Si dijo mañana, tarde, madrugada, am o pm, añádelo ('3 de la tarde')." },
                    "motivo": {
                      "type": "string",
                      "description": "Motivo que dijo el usuario, con sus palabras (ej. 'control de piel', 'no come'). 'Medicina general' o 'consulta' no son un motivo."
                    },
                    "medico": {
                      "type": "string",
                      "description": "Nombre del médico que pidió el usuario. Omítelo si no lo dijo: no elijas uno."
                    },
                    "especialidad": {
                      "type": "string",
                      "description": "Especialidad que pidió el usuario (ej. 'cardiología'). Opcional."
                    },
                    "atencion": {
                      "type": "string",
                      "enum": ["medicina_general", "especialidad", "cirugia", "procedimiento", "imagen", "laboratorio", "peluqueria"],
                      "description": "Qué necesita el paciente, SOLO si el usuario lo dijo; si no, omítelo y la herramienta te indicará qué preguntar. Un control o revisión NO va aquí: es el motivo. 'procedimiento': vacuna, desparasitación, curación, etc."
                    },
                    "modalidad": {
                      "type": "string",
                      "enum": ["PRESENCIAL", "ONLINE", "DOMICILIO"],
                      "description": "Modalidad de atención, solo si el usuario la dijo."
                    }
                  },
                  "required": []
                }
                """)
        },
        .. DefinicionesCambiosCita,
        .. DefinicionesCirugias,
        new OpenAiToolDefinition
        {
            Name = TemasIa.AbrirArea,
            Description = "Te da las herramientas de otra área cuando las que tienes no sirven para lo que piden. No consulta nada: después usa la que corresponda.",
            ParametersSchema = OpenAiClientService.ParseSchema($$"""
                {
                  "type": "object",
                  "properties": {
                    "area": {
                      "type": "string",
                      "enum": [{{string.Join(", ", TemasIa.Areas.Select(a => $"\"{a}\""))}}],
                      "description": "clinica: dosis registradas. pacientes: buscarlos y ver su historial. ordenes: órdenes de atención. citas: agenda, horarios libres, agendar y cambiar citas. cirugias: verlas y programarlas. catalogo: precios y stock. cambiar_catalogo: crear, editar, desactivar o activar productos y servicios. alta: indicaciones para la casa o epicrisis."
                    }
                  },
                  "required": ["area"]
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = SinHerramienta,
            Description = "No consulta nada. Úsala SOLO si estás obligado a llamar a una herramienta y el último mensaje no necesita datos del sistema ni continúa un trámite: un saludo, una pregunta clínica, un mensaje en otro idioma que no sea español ni inglés, o un cambio de tema. Nunca para evitar buscar un dato.",
            ParametersSchema = OpenAiClientService.ParseSchema("""{ "type": "object", "properties": {} }""")
        }
    ];

    /// <summary>Salida para cuando se obliga a la IA a usar una herramienta y el mensaje no la necesitaba.</summary>
    public const string SinHerramienta = "ninguna_herramienta";

    /// <summary>Solo las del tema, siempre en el mismo orden. Todas juntas eran unos 6.800 tokens en cada mensaje.</summary>
    /// <param name="conDosis">Hay tabla de dosis que consultar.</param>
    /// <param name="cortesia">Solo saluda, agradece o se despide.</param>
    /// <param name="masAreas">Todavía puede pedir las de otra área.</param>
    /// <param name="eleccion">La que se le obliga a usar: OpenAI falla si no está en la lista.</param>
    public static List<OpenAiToolDefinition> ObtenerDefiniciones(TemaIa temas, bool conDosis, bool cortesia, bool masAreas, string eleccion)
    {
        var nombres = TemasIa.Herramientas(temas, cortesia);
        nombres.Add(eleccion);
        if (!conDosis) nombres.Remove(ConsultarDosis);
        if (!masAreas) nombres.Remove(TemasIa.AbrirArea);
        return ToolDefinitions.Where(t => nombres.Contains(t.Name)).ToList();
    }

    public async Task<ResultadoEjecucionToolIa> EjecutarToolAsync(
        string toolName,
        string argumentsJson,
        PermisosNavegacion permisos,
        CancellationToken cancellationToken = default)
    {
        if (!session.IsAuthenticated || session.IdUser <= 0)
        {
            return RespuestaError("La sesión del usuario no está autenticada.");
        }

        int idEmpresa = await empresaActual.ObtenerAsync();
        if (idEmpresa <= 0 || (session.EmpresaId.HasValue && session.EmpresaId.Value > 0 && session.EmpresaId.Value != idEmpresa))
        {
            return RespuestaError("No se pudo verificar la empresa activa de la sesión.");
        }

        try
        {
            using var argsDoc = string.IsNullOrWhiteSpace(argumentsJson)
                ? JsonDocument.Parse("{}")
                : JsonDocument.Parse(argumentsJson);
            var root = argsDoc.RootElement;

            return toolName switch
            {
                "buscar_modulo_sistema" => await EjecutarBuscarModuloAsync(root, permisos),
                "buscar_paciente_o_tutor" => await EjecutarBuscarPacienteOTutorAsync(root, permisos),
                "consultar_catalogo_productos_servicios" => await EjecutarConsultarCatalogoAsync(root, idEmpresa, permisos, cancellationToken),
                "consultar_citas_agenda" => await EjecutarConsultarCitasAsync(root, permisos),
                "consultar_ordenes_activas" => await EjecutarConsultarOrdenesAsync(root, idEmpresa, permisos),
                "consultar_peluqueria" => await EjecutarConsultarPeluqueriaAsync(root, idEmpresa, permisos),
                "consultar_petshop" => await EjecutarConsultarPetshopAsync(root, permisos),
                ConsultarDosis => await EjecutarConsultarDosisAsync(root, idEmpresa),
                "buscar_ordenes" => await EjecutarBuscarOrdenesAsync(root, permisos),
                "resumir_historial_paciente" => RecordarExpediente(argumentsJson, await EjecutarResumirHistorialAsync(root, permisos)),
                "preparar_borrador_alta" => await EjecutarBorradorAltaAsync(root, permisos),
                "proponer_crear_producto" => await ProponerCrearProductoAsync(root, permisos),
                "proponer_crear_servicio" => await ProponerCrearServicioAsync(root, permisos),
                "proponer_editar_producto" => await ProponerEditarProductoAsync(root, permisos),
                "proponer_desactivar_producto" => await ProponerDesactivarProductoAsync(root, idEmpresa, permisos),
                "proponer_activar_producto" => await ProponerActivarProductoAsync(root, permisos),
                "consultar_disponibilidad_citas" => await EjecutarDisponibilidadCitasAsync(root, permisos),
                "proponer_agendar_cita" => await ProponerAgendarCitaAsync(root, idEmpresa, permisos),
                AgendarPeluqueria => await ProponerAgendarPeluqueriaAsync(root, idEmpresa, permisos),
                "proponer_modificar_cita" => await ProponerModificarCitaAsync(root, permisos),
                "proponer_cancelar_cita" => await ProponerCancelarCitaAsync(root, permisos),
                "proponer_programar_cirugia" => await ProponerProgramarCirugiaAsync(root, permisos),
                "listar_cirugias" => await ListarCirugiasAsync(root, permisos),
                SinHerramienta => new ResultadoEjecucionToolIa("{}", []),
                _ => RespuestaError($"La herramienta '{toolName}' no está disponible en esta versión.")
            };
        }
        catch (JsonException)
        {
            return RespuestaError("Los parámetros recibidos para la herramienta no tienen un formato JSON válido.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error ejecutando tool {ToolName} para empresa {Empresa}.", toolName, idEmpresa);
            return RespuestaError("Ocurrió un error al consultar los datos de la empresa en este momento.");
        }
    }

    public async Task<ResultadoAccionIaDto> EjecutarAccionConfirmadaAsync(
        string toolName,
        string payloadJson,
        PermisosNavegacion permisos)
    {
        if (!session.IsAuthenticated || session.IdUser <= 0)
        {
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "La sesión no está autenticada." };
        }

        int idEmpresa = await empresaActual.ObtenerAsync();
        if (idEmpresa <= 0 || (session.EmpresaId.HasValue && session.EmpresaId.Value > 0 && session.EmpresaId.Value != idEmpresa))
        {
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "No se pudo verificar la empresa activa de la sesión." };
        }

        OlvidarLecturas(); // Al guardar se comprueba con los datos de este momento.
        try
        {
            return toolName switch
            {
                "proponer_crear_producto" => await ConfirmarCrearProductoAsync(payloadJson, permisos),
                "proponer_crear_servicio" => await ConfirmarCrearServicioAsync(payloadJson, permisos),
                "proponer_editar_producto" => await ConfirmarEditarProductoAsync(payloadJson, permisos),
                "proponer_desactivar_producto" => await ConfirmarDesactivarProductoAsync(payloadJson, permisos),
                "proponer_activar_producto" => await ConfirmarActivarProductoAsync(payloadJson, permisos),
                "proponer_agendar_cita" => await ConfirmarAgendarCitaAsync(payloadJson, idEmpresa, permisos),
                AgendarPeluqueria => await ConfirmarAgendarPeluqueriaAsync(payloadJson, idEmpresa, permisos),
                "proponer_modificar_cita" => await ConfirmarModificarCitaAsync(payloadJson, permisos),
                "proponer_cancelar_cita" => await ConfirmarCancelarCitaAsync(payloadJson, permisos),
                "proponer_programar_cirugia" => await ConfirmarProgramarCirugiaAsync(payloadJson, permisos),
                _ => new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = $"Acción '{toolName}' no soportada." }
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error ejecutando acción confirmada {ToolName} para empresa {Empresa}.", toolName, idEmpresa);
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = ex is InvalidOperationException or UnauthorizedAccessException
                    ? ex.Message
                    : "Ocurrió un error al guardar la acción confirmada."
            };
        }
        finally
        {
            // La comprobación previa deja memorizados los datos de antes de guardar: el producto recién creado "no existía".
            OlvidarLecturas();
        }
    }

    // =========================================================================
    // FASE 2 — PROPUESTAS (VALIDACIÓN + TARJETA DE CONFIRMACIÓN)
    // =========================================================================

    /// <summary>
    /// Misma regla que CatalogosOperativos.razor: ver el módulo no basta, solo un administrador modifica el catálogo.
    /// </summary>
    private bool PuedeModificarCatalogo(PermisosNavegacion permisos, string ruta) =>
        session.TipoUser == 1 && knowledgeCatalog.PermiteRuta(permisos, ruta);

    private async Task<ResultadoEjecucionToolIa> ProponerCrearProductoAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/productos"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para crear productos.");

        var descripcion = LeerTexto(args, "descripcion");
        if (string.IsNullOrWhiteSpace(descripcion))
            return RespuestaError("Debes indicar la descripción o nombre del producto.");

        var codigo = LeerTexto(args, "codigo");

        // Primero el nombre: no tiene sentido pedir más datos si el registro ya existe.
        var duplicadoProducto = await BuscarDuplicadoAsync(descripcion, codigo, esServicio: false);
        if (duplicadoProducto is not null)
            return RespuestaError(duplicadoProducto);
        if (await BuscarDesactivadoAsync(descripcion, codigo) is { } productoDesactivado)
            return AvisoDesactivado(productoDesactivado, permisos, alCrear: true);
        var parecidos = await BuscarParecidosAsync(descripcion);

        var catTexto = LeerTexto(args, "categoria");
        var subTexto = LeerTexto(args, "subcategoria");
        bool sinPrecio = LeerDecimal(args, "precio") is not > 0 && !(LeerDecimal(args, "costoPromedio") is > 0 && LeerDecimal(args, "porcentajeGanancia") is >= 0);
        if ((catTexto.Length == 0 && subTexto.Length == 0) || sinPrecio)
            return RespuestaFaltanDatos(await PreguntasCatalogoAsync(catTexto.Length == 0 && subTexto.Length == 0, sinPrecio, esServicio: false),
                $"Producto nuevo: **{descripcion.ToUpperInvariant()}**." + (parecidos.Length > 0
                    ? $" Ya existen parecidos: {parecidos}. Si es uno de ellos, no hace falta crearlo; si es otro, dime:" : " Falta:"));

        var unidad = LeerTexto(args, "unidad");
        if (string.IsNullOrWhiteSpace(unidad)) unidad = "UNIDAD";
        unidad = unidad.Trim().ToUpperInvariant();

        bool controlaInventario = LeerBool(args, "controlaInventario") ?? true;
        decimal factorConversion = LeerDecimal(args, "factorConversion") ?? 1m;
        if (factorConversion <= 0 || decimal.Round(factorConversion, 4) != factorConversion)
            return RespuestaError("La presentación (contenido por envase) debe ser mayor que cero y tener hasta cuatro decimales.");
        decimal? costoPromedio = LeerDecimal(args, "costoPromedio");
        decimal? porcentajeGanancia = LeerDecimal(args, "porcentajeGanancia");
        decimal? precio = LeerDecimal(args, "precio");
        decimal ivaPct = Math.Max(0m, LeerDecimal(args, "ivaPorcentaje") ?? 0m);

        if (costoPromedio is < 0)
            return RespuestaError("El costo promedio no puede ser negativo.");
        if (porcentajeGanancia is < 0 or > 1000)
            return RespuestaError("El porcentaje de ganancia debe estar entre 0 y 1000.");

        bool precioAutomatico = false;
        if (costoPromedio is > 0 && porcentajeGanancia is >= 0)
        {
            precio = Math.Round(costoPromedio.Value * (1m + porcentajeGanancia.Value / 100m), 2, MidpointRounding.AwayFromZero);
            precioAutomatico = true;
        }

        precio = Math.Round(precio!.Value, 2, MidpointRounding.AwayFromZero);

        var (idGrupo, nombreGrupo, idSubgrupo, nombreSubgrupo, errorCat) =
            await ResolverCategoriaYSubcategoriaAsync(catTexto, subTexto, esServicio: false);
        if (!string.IsNullOrWhiteSpace(errorCat))
            return RespuestaError(errorCat);

        var (codigoImpuesto, porcentajeImpuesto, ivaEtiqueta, errorIva) = await ResolverIvaAsync(ivaPct);
        if (!string.IsNullOrWhiteSpace(errorIva))
            return RespuestaError(errorIva);

        var payload = new PropuestaProductoPayload
        {
            Descripcion = descripcion.Trim(),
            Codigo = codigo.Trim(),
            IdGrupo = idGrupo,
            Grupo = nombreGrupo,
            IdSubgrupo = idSubgrupo,
            Subgrupo = nombreSubgrupo,
            Precio = precio.Value,
            CodigoImpuesto = codigoImpuesto,
            PorcentajeImpuesto = porcentajeImpuesto,
            ControlaInventario = controlaInventario,
            UnidadMedida = unidad,
            FactorConversion = factorConversion,
            CostoPromedio = costoPromedio,
            PorcentajeGanancia = porcentajeGanancia,
            PrecioAutomatico = precioAutomatico
        };

        var campos = new List<CampoAccionIaDto>
        {
            new() { Etiqueta = "Tipo", Valor = "Producto (Bien)" },
            new() { Etiqueta = "Descripción", Valor = payload.Descripcion.ToUpperInvariant() },
            new() { Etiqueta = "Código", Valor = string.IsNullOrWhiteSpace(payload.Codigo) ? "(automático / opcional)" : payload.Codigo },
            new() { Etiqueta = "Categoría", Valor = string.IsNullOrWhiteSpace(payload.Grupo) ? "Sin categoría" : payload.Grupo },
            new() { Etiqueta = "Subcategoría", Valor = string.IsNullOrWhiteSpace(payload.Subgrupo) ? "Sin subcategoría" : payload.Subgrupo },
            new() { Etiqueta = "Precio unitario", Valor = $"${payload.Precio:F2} (sin IVA)" },
            new() { Etiqueta = "IVA", Valor = ivaEtiqueta + (LeerDecimal(args, "ivaPorcentaje") is null ? " (si lleva IVA, dímelo)" : string.Empty) },
            new() { Etiqueta = "Presentación", Valor = $"{payload.FactorConversion:0.####} {payload.UnidadMedida}" },
            new() { Etiqueta = "Controla inventario", Valor = payload.ControlaInventario ? "Sí" : "No" }
        };

        if (parecidos.Length > 0)
            campos.Add(new CampoAccionIaDto { Etiqueta = "Ya existen parecidos", Valor = parecidos });
        if (payload.CostoPromedio is > 0)
            campos.Add(new CampoAccionIaDto { Etiqueta = "Costo base", Valor = $"${payload.CostoPromedio.Value:F4}" });
        if (payload.PorcentajeGanancia is >= 0 && payload.PrecioAutomatico)
            campos.Add(new CampoAccionIaDto { Etiqueta = "Margen aplicado", Valor = $"{payload.PorcentajeGanancia.Value:0.##}%" });

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_crear_producto",
            Clave = $"producto-nuevo:{NormalizarNombreProducto(payload.Descripcion)}",
            Titulo = "Confirmar nuevo producto (Bien)",
            Resumen = "Revisa los datos antes de guardar en el catálogo de tu empresa.",
            Campos = campos,
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions),
            Estado = "PENDIENTE"
        };

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("administracion/productos", permisos);
        if (mod is not null) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));

        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó una tarjeta de confirmación para crear el producto. Pide al usuario que revise los datos y pulse 'Confirmar y guardar'. NO afirmes que ya fue creado.",
            parecidosYaRegistrados = parecidos.Length > 0 ? $"{parecidos}. Menciónalos por si ya tiene el que necesita." : null,
            resumen = payload
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion,
            $"Preparé el producto **{payload.Descripcion.ToUpperInvariant()}** a ${payload.Precio:F2} más IVA si aplica. Todavía no está guardado: revisa los datos y pulsa **Confirmar y guardar**."
            + (parecidos.Length > 0 ? $"\n\nYa existen parecidos, por si es uno de ellos: {parecidos}." : string.Empty));
    }

    internal const string PreguntaCategoria = "¿En qué categoría va?", PreguntaPrecio = "¿Cuál es el precio", HayMasCategorias = "Son 10 de ";
    private const int MaxCategorias = 10;

    /// <summary>Todas las categorías, o solo las que no cupieron en la primera lista.</summary>
    internal async Task<string> ListarCategoriasAsync(bool esServicio, bool soloLasQueFaltan, bool faltaPrecio) =>
        (soloLasQueFaltan ? "Estas son las demás. También puedes elegir una de las anteriores.\n\n" : "Estas son todas las categorías.\n\n")
        + string.Join("\n\n", await PreguntasCatalogoAsync(true, faltaPrecio, esServicio, soloLasQueFaltan ? MaxCategorias : 0, int.MaxValue));

    /// <summary>Categoría y precio que faltan para crear un producto o servicio, con las categorías reales de la empresa.</summary>
    private async Task<List<string>> PreguntasCatalogoAsync(bool faltaCategoria, bool faltaPrecio, bool esServicio, int saltar = 0, int maximo = MaxCategorias)
    {
        var preguntas = new List<string>();
        if (faltaCategoria)
        {
            var tareaCategorias = catalogoService.ObtenerCategoriasAsync();
            var tareaSubcategorias = catalogoService.ObtenerSubcategoriasAsync();
            await Task.WhenAll(tareaCategorias, tareaSubcategorias);
            var subcategorias = (await tareaSubcategorias).ToLookup(s => s.IdGrupo, s => s.Descripcion.Trim());
            var categorias = (await tareaCategorias).Where(c => (c.Tipo == "S") == esServicio && c.Estado != "I").ToList();
            preguntas.Add(ConOpciones(PreguntaCategoria, categorias.Skip(saltar).Take(maximo).Select(c =>
            {
                var propias = subcategorias[c.Id].Where(s => !MismoTexto(s, c.Descripcion.Trim())).Distinct().ToList();
                return $"**{c.Descripcion.Trim()}**{(propias.Count == 0 ? string.Empty : $": {string.Join(", ", propias.Take(6))}{(propias.Count > 6 ? "…" : string.Empty)}")}";
            }), categorias.Count > maximo ? $"{HayMasCategorias}{categorias.Count} categorías. Para ver las demás, escribe «qué otras hay»." : null));
        }
        if (faltaPrecio) preguntas.Add($"{PreguntaPrecio}{(esServicio ? string.Empty : " de venta")}, sin IVA?");
        return preguntas;
    }

    private async Task<ResultadoAccionIaDto> ConfirmarCrearProductoAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/productos"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu usuario ya no tiene permiso para crear productos en /administracion/productos."
            };
        }

        var payload = JsonSerializer.Deserialize<PropuestaProductoPayload>(payloadJson, JsonOptions);
        if (payload is null || string.IsNullOrWhiteSpace(payload.Descripcion) || payload.Precio <= 0)
        {
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos del producto inválidos." };
        }

        var duplicado = await BuscarDuplicadoAsync(payload.Descripcion, payload.Codigo, esServicio: false);
        if (duplicado is not null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = duplicado };
        if (await BuscarDesactivadoAsync(payload.Descripcion, payload.Codigo) is { } desactivado)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = TextoDesactivado(desactivado, NoDuplicar).Replace("**", string.Empty) };

        var dto = new CatalogoOperativoDto
        {
            Descripcion = payload.Descripcion,
            Codigo = payload.Codigo ?? string.Empty,
            IdGrupo = payload.IdGrupo,
            Grupo = payload.Grupo ?? string.Empty,
            IdSubgrupo = payload.IdSubgrupo,
            Subgrupo = payload.Subgrupo ?? string.Empty,
            Precio = payload.Precio,
            PrecioAutomatico = payload.PrecioAutomatico,
            PorcentajeGanancia = payload.PorcentajeGanancia,
            CostoPromedio = payload.CostoPromedio ?? 0m,
            Tipo = "B",
            Inventario = payload.ControlaInventario,
            UnidadMedida = string.IsNullOrWhiteSpace(payload.UnidadMedida) ? "UNIDAD" : payload.UnidadMedida,
            FactorConversion = payload.FactorConversion > 0 ? payload.FactorConversion : 1m,
            CodigoImpuesto = payload.CodigoImpuesto ?? string.Empty,
            PorcentajeImpuesto = payload.PorcentajeImpuesto ?? string.Empty,
            Estado = "A"
        };

        bool ok = await catalogoService.GuardarProductoAsync(dto);
        if (!ok || dto.Id <= 0)
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "No se pudo guardar el producto en el catálogo de la empresa."
            };
        }

        await sql.RegistrarBitacoraAsync($"Asistente IA: Producto creado '{dto.Descripcion}' (ID {dto.Id})", session.IdUser);
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("administracion/productos", permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"Producto '{dto.Descripcion}' creado correctamente (Código interno: {dto.Id}).",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private async Task<ResultadoEjecucionToolIa> ProponerCrearServicioAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/servicios"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para crear servicios.");

        var descripcion = LeerTexto(args, "descripcion");
        if (string.IsNullOrWhiteSpace(descripcion))
            return RespuestaError("Debes indicar la descripción o nombre del servicio.");

        var codigo = LeerTexto(args, "codigo");

        // Primero el nombre: no tiene sentido pedir más datos si el registro ya existe.
        var duplicadoServicio = await BuscarDuplicadoAsync(descripcion, codigo, esServicio: true);
        if (duplicadoServicio is not null)
            return RespuestaError(duplicadoServicio);
        if (await BuscarDesactivadoAsync(descripcion, codigo) is { } servicioDesactivado)
            return AvisoDesactivado(servicioDesactivado, permisos, alCrear: true);

        var catTexto = LeerTexto(args, "categoria");
        var subTexto = LeerTexto(args, "subcategoria");
        decimal? precio = LeerDecimal(args, "precio");
        if ((catTexto.Length == 0 && subTexto.Length == 0) || precio is not > 0)
            return RespuestaFaltanDatos(await PreguntasCatalogoAsync(catTexto.Length == 0 && subTexto.Length == 0, precio is not > 0, esServicio: true),
                $"Servicio nuevo: **{descripcion.ToUpperInvariant()}**. Falta:");
        decimal ivaPct = Math.Max(0m, LeerDecimal(args, "ivaPorcentaje") ?? 15m);
        precio = Math.Round(precio.Value, 2, MidpointRounding.AwayFromZero);

        var (idGrupo, nombreGrupo, idSubgrupo, nombreSubgrupo, errorCat) =
            await ResolverCategoriaYSubcategoriaAsync(catTexto, subTexto, esServicio: true);
        if (!string.IsNullOrWhiteSpace(errorCat))
            return RespuestaError(errorCat);

        var (codigoImpuesto, porcentajeImpuesto, ivaEtiqueta, errorIva) = await ResolverIvaAsync(ivaPct);
        if (!string.IsNullOrWhiteSpace(errorIva))
            return RespuestaError(errorIva);

        var payload = new PropuestaServicioPayload
        {
            Descripcion = descripcion.Trim(),
            Codigo = codigo.Trim(),
            IdGrupo = idGrupo,
            Grupo = nombreGrupo,
            IdSubgrupo = idSubgrupo,
            Subgrupo = nombreSubgrupo,
            Precio = precio.Value,
            CodigoImpuesto = codigoImpuesto,
            PorcentajeImpuesto = porcentajeImpuesto
        };

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_crear_servicio",
            Clave = $"servicio-nuevo:{NormalizarNombreProducto(payload.Descripcion)}",
            Titulo = "Confirmar nuevo servicio",
            Resumen = "Revisa los datos antes de guardar en el catálogo de servicios de tu empresa.",
            Campos =
            [
                new() { Etiqueta = "Tipo", Valor = "Servicio" },
                new() { Etiqueta = "Descripción", Valor = payload.Descripcion.ToUpperInvariant() },
                new() { Etiqueta = "Código", Valor = string.IsNullOrWhiteSpace(payload.Codigo) ? "(automático / opcional)" : payload.Codigo },
                new() { Etiqueta = "Categoría", Valor = string.IsNullOrWhiteSpace(payload.Grupo) ? "Sin categoría" : payload.Grupo },
                new() { Etiqueta = "Subcategoría", Valor = string.IsNullOrWhiteSpace(payload.Subgrupo) ? "Sin subcategoría" : payload.Subgrupo },
                new() { Etiqueta = "Precio unitario", Valor = $"${payload.Precio:F2} (sin IVA)" },
                new() { Etiqueta = "IVA", Valor = ivaEtiqueta }
            ],
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions),
            Estado = "PENDIENTE"
        };

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("administracion/servicios", permisos);
        if (mod is not null) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));

        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó una tarjeta de confirmación para crear el servicio. Pide al usuario que revise los datos y pulse 'Confirmar y guardar'. NO afirmes que ya fue creado.",
            resumen = payload
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion,
            $"Preparé el servicio **{payload.Descripcion.ToUpperInvariant()}** a ${payload.Precio:F2} más IVA si aplica. Todavía no está guardado: revisa los datos y pulsa **Confirmar y guardar**.");
    }

    private async Task<ResultadoAccionIaDto> ConfirmarCrearServicioAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/servicios"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu usuario ya no tiene permiso para crear servicios en /administracion/servicios."
            };
        }

        var payload = JsonSerializer.Deserialize<PropuestaServicioPayload>(payloadJson, JsonOptions);
        if (payload is null || string.IsNullOrWhiteSpace(payload.Descripcion) || payload.Precio <= 0)
        {
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos del servicio inválidos." };
        }

        var duplicado = await BuscarDuplicadoAsync(payload.Descripcion, payload.Codigo, esServicio: true);
        if (duplicado is not null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = duplicado };
        if (await BuscarDesactivadoAsync(payload.Descripcion, payload.Codigo) is { } desactivado)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = TextoDesactivado(desactivado, NoDuplicar).Replace("**", string.Empty) };

        var dto = new CatalogoOperativoDto
        {
            Descripcion = payload.Descripcion,
            Codigo = payload.Codigo ?? string.Empty,
            IdGrupo = payload.IdGrupo,
            Grupo = payload.Grupo ?? string.Empty,
            IdSubgrupo = payload.IdSubgrupo,
            Subgrupo = payload.Subgrupo ?? string.Empty,
            Precio = payload.Precio,
            Tipo = "S",
            Inventario = false,
            SujetoFiscalizacion = false,
            UnidadMedida = "UNIDAD",
            FactorConversion = 1m,
            CodigoImpuesto = payload.CodigoImpuesto ?? string.Empty,
            PorcentajeImpuesto = payload.PorcentajeImpuesto ?? string.Empty,
            Estado = "A"
        };

        bool ok = await catalogoService.GuardarProductoAsync(dto);
        if (!ok || dto.Id <= 0)
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "No se pudo guardar el servicio en el catálogo de la empresa."
            };
        }

        await sql.RegistrarBitacoraAsync($"Asistente IA: Servicio creado '{dto.Descripcion}' (ID {dto.Id})", session.IdUser);
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("administracion/servicios", permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"Servicio '{dto.Descripcion}' creado correctamente (Código interno: {dto.Id}).",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private static bool EsMedicinaGeneral(CatalogoItemGenericoDto e) =>
        e.Codigo.Equals("MG", StringComparison.OrdinalIgnoreCase) || ContieneTexto(e.Descripcion, "medicina general");

    private static bool EsCirugia(CatalogoItemGenericoDto e) =>
        e.Codigo.Equals("CIR", StringComparison.OrdinalIgnoreCase) || ContieneTexto(e.Descripcion, "cirugia");

    [GeneratedRegex(@"^(?:(?:una?|la|el|para|hacerle|programar|control de)\s+)*(?:cirugia|operacion|operar\w*|castra\w*|esteriliza\w*|quirofano)\b")]
    private static partial Regex RegexPideCirugia();

    private static bool EsDeCirugia(string texto) => RegexPideCirugia().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(texto))
        && !AsistenteIaKnowledgeCatalog.Normalizar(texto).StartsWith("control", StringComparison.Ordinal);

    /// <summary>"Una cita para cirugía" no es una consulta, aunque la IA lo envíe como nombre del paciente o como motivo.</summary>
    private static bool PideCirugia(JsonElement args) =>
        LeerTexto(args, "atencion").Equals("cirugia", StringComparison.OrdinalIgnoreCase)
        || ContieneTexto(LeerTexto(args, "especialidad"), "cirug")
        || EsDeCirugia(LeerTexto(args, "paciente")) || EsDeCirugia(LeerTexto(args, "motivo"));

    /// <summary>Continúa como cirugía con los datos que ya se dieron, sin mandar al usuario a otra pantalla ni volver a preguntar.</summary>
    private async Task<ResultadoEjecucionToolIa> SeguirComoCirugiaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        var datos = new Dictionary<string, string>();
        void Pasa(string destino, string valor) { if (valor.Length > 0) datos[destino] = valor; }
        var (paciente, motivo) = (LeerTexto(args, "paciente"), LeerTexto(args, "motivo"));
        if (!EsDeCirugia(paciente)) Pasa("paciente", paciente);
        if (PalabrasUtiles(motivo).Any(p => p is not ("cirugia" or "operacion" or "operar" or "cita" or "consulta" or "quirofano" or "programar"))) Pasa("procedimiento", motivo);
        Pasa("fecha", LeerTexto(args, "fecha"));
        Pasa("cirujano", LeerTexto(args, "medico"));
        Pasa("horaInicio", LeerTexto(args, "hora"));
        var argumentos = JsonSerializer.Serialize(datos, JsonOptions);
        using var doc = JsonDocument.Parse(argumentos);
        return await ProponerProgramarCirugiaAsync(doc.RootElement, permisos) with { Tramite = ("proponer_programar_cirugia", argumentos) };
    }

    /// <summary>
    /// La Agenda solo registra consultas. Cirugías, procedimientos y exámenes tienen su propio proceso y no deben
    /// guardarse como cita: aquí se indica dónde se hacen y qué piden.
    /// </summary>
    private ResultadoEjecucionToolIa? DerivarSiNoEsConsulta(JsonElement args, PermisosNavegacion permisos)
    {
        var atencion = LeerTexto(args, "atencion").ToLowerInvariant();
        if (PidePeluqueria(args)) atencion = "peluqueria";
        (string Ruta, string Explicacion)? destino = atencion switch
        {
            "peluqueria" => ("peluqueria/citas",
                "La peluquería tiene su propia agenda, separada de las citas médicas."),
            "procedimiento" => ("admision/ordenes",
                "Un procedimiento (vacuna, desparasitación, curación…) no se agenda como cita: se registra en **Recepción de órdenes** cuando llega el paciente, marcando la opción de procedimiento. Puede hacerlo un médico o un auxiliar."),
            "imagen" => ("diagnostico/imagenologia",
                "Las radiografías y ecografías no se agendan como cita: se piden como **orden de imagen** dentro de una atención. Si el paciente todavía no ha sido atendido, puedo agendarle una consulta."),
            "laboratorio" => ("diagnostico/laboratorio",
                "Los exámenes de laboratorio no se agendan como cita: se piden como **orden de laboratorio** dentro de una atención. Si el paciente todavía no ha sido atendido, puedo agendarle una consulta."),
            _ => null
        };
        if (destino is not { } d) return null;
        var modulo = knowledgeCatalog.ObtenerPorRutaPermitida(d.Ruta, permisos);
        var texto = d.Explicacion + (modulo is null ? " Tu usuario no tiene acceso a esa pantalla: debe hacerlo alguien con permiso."
            : atencion == "peluqueria" ? " Puedo prepararte la cita: dime la mascota, el servicio, el día y la hora." : string.Empty);
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            estado = atencion == "peluqueria" ? EsOtraAgenda : "NO_ES_CITA",
            mensaje = texto + " Explícalo brevemente al usuario. No prepares una cita en su lugar ni digas que ya se programó."
        }, JsonOptions), modulo is null ? [] : [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)], null, texto);
    }

    /// <summary>Resultado de elegir el tipo de consulta: resuelto (Especialidad), o una pregunta con sus opciones.</summary>
    private sealed record ConsultaElegida(
        CatalogoItemGenericoDto? Especialidad, List<CatalogoItemGenericoDto> Medicos,
        string? Pregunta = null, List<CatalogoItemGenericoDto>? Opciones = null, string? Error = null);

    /// <summary>
    /// Resuelve la especialidad de la consulta y los médicos que la atienden en la sucursal. Igual que en la Agenda, la
    /// especialidad siempre es una que el médico tiene: Recepción la usa después para crear la orden.
    /// </summary>
    private static ConsultaElegida ResolverConsulta(
        JsonElement args, List<CatalogoItemGenericoDto> agenda, List<CatalogoItemGenericoDto> especialidades)
    {
        var (medicos, preguntaMedico) = FiltrarMedicosAgenda(agenda, especialidades, LeerTexto(args, "medico"));
        if (preguntaMedico is not null) return new(null, [], preguntaMedico);

        var opciones = especialidades.Where(e => !EsCirugia(e) && medicos.Any(m => EspecialidadesMedico(m).Contains(e.Id))).ToList();
        if (opciones.Count == 0)
            return new(null, [], Error: "Ese médico no tiene una especialidad de consulta registrada en esta sucursal. La cita debe hacerse desde la pantalla Agenda de citas.");

        var pedida = LeerTexto(args, "especialidad");
        var atencion = LeerTexto(args, "atencion").ToLowerInvariant();
        List<CatalogoItemGenericoDto> elegidas;
        if (pedida.Length > 0 && !ContieneTexto(pedida, "general"))
        {
            elegidas = opciones.Where(e => ContieneTexto(e.Descripcion, pedida)).ToList();
            // "cardiólogo" debe encontrar CARDIOLOGIA.
            if (elegidas.Count == 0 && pedida.Length > 6)
                elegidas = opciones.Where(e => ContieneTexto(e.Descripcion, pedida[..6])).ToList();
        }
        else if (atencion == "medicina_general" || pedida.Length > 0)
            elegidas = opciones.Where(EsMedicinaGeneral).ToList();
        else
        {
            elegidas = atencion == "especialidad" ? opciones.Where(e => !EsMedicinaGeneral(e)).ToList() : opciones;
            if (elegidas.Count == 0)
                return new(null, medicos, "En esta sucursal no hay especialistas con agenda. ¿Se agenda con alguna de estas?", opciones);
            // Con el médico ya elegido se usa su especialidad principal, como en la Agenda.
            if (elegidas.Count > 1 && medicos.Count == 1 && LeerTexto(args, "medico").Length > 0 && elegidas.Any(e => e.Id == medicos[0].IdPadre))
                elegidas = elegidas.Where(e => e.Id == medicos[0].IdPadre).ToList();
            // Con una sola posibilidad no hay nada que preguntar: el tipo se ve en la tarjeta.
            if (elegidas.Count > 1)
                return new(null, medicos, atencion == "especialidad" ? "¿Qué especialidad necesita?" : "¿Para qué tipo de consulta es?", elegidas);
        }

        // Eligió a un médico después de saber que no había turnos del tipo que pidió: vale la especialidad de ese médico.
        if (elegidas.Count == 0 && LeerBool(args, "tipoAnterior") == true && medicos.Count == 1)
            elegidas = opciones.Count == 1 ? opciones : opciones.Where(e => e.Id == medicos[0].IdPadre).ToList();
        if (elegidas.Count == 0)
            return new(null, medicos, $"Ningún médico atiende {(pedida.Length > 0 ? $"«{pedida}»" : "medicina general")} en esta sucursal. ¿Con cuál de estas se agenda?", opciones);
        if (elegidas.Count > 1)
            return new(null, medicos, "¿Cuál de estas especialidades?", elegidas);
        var especialidad = elegidas[0];
        return new(especialidad, medicos.Where(m => EspecialidadesMedico(m).Contains(especialidad.Id)).ToList());
    }

    /// <summary>El sistema solo muestra la agenda de todos a administradores y recepción; los demás ven la suya.</summary>
    private async Task<ResultadoEjecucionToolIa> SinMedicosConAgendaAsync(PermisosNavegacion permisos) =>
        await admisionService.PuedeVerAgendaCompletaAsync()
            ? RespuestaAviso($"No hay médicos con agenda en {session.LocalidadDescripcion}: primero hay que registrar sus horarios en Programación clínica.", EnlaceA("programacion/clinica", permisos))
            : RespuestaAviso($"Con tu rol solo puedes ver y usar tu propia agenda, y no tienes horarios en {session.LocalidadDescripcion}. Las citas con otros médicos las agenda recepción o un administrador.");

    /// <summary>Una pregunta con sus opciones reales en lista y, si hace falta, una nota al final.</summary>
    private static string ConOpciones(string pregunta, IEnumerable<string> opciones, string? nota = null) =>
        pregunta + string.Concat(opciones.Select(o => $"\n- {o}")) + (nota is null ? string.Empty : $"\n\n{nota}");

    /// <summary>
    /// Preguntas pendientes de un trámite. El texto va directo al usuario: así las opciones llegan completas (la IA a veces
    /// las cambiaba u omitía) y se ahorra una llamada al modelo.
    /// </summary>
    /// <param name="faltaElegir">Todavía no se sabe de qué paciente, cita o producto se trata.</param>
    private static ResultadoEjecucionToolIa RespuestaFaltanDatos(
        List<string> preguntas, string? inicio = null, List<EnlaceNavegacionIaDto>? enlaces = null, bool faltaElegir = false)
    {
        var texto = preguntas.Count == 1 ? preguntas[0] : string.Join("\n\n", preguntas.Select((p, i) => $"**{i + 1}.** {p}"));
        return new(JsonSerializer.Serialize(new
        {
            estado = "FALTAN_DATOS",
            mensaje = "Todavía no hay resultado. Haz estas preguntas al usuario, juntas, mostrando sus opciones tal cual. No supongas ninguna respuesta. Cuando conteste, vuelve a llamar a la herramienta con todos los datos.",
            faltaElegir = faltaElegir ? true : (bool?)null,
            yaReunido = inicio,
            preguntas
        }, JsonExpediente), enlaces ?? [], null, inicio is null ? texto : $"{inicio}\n\n{texto}");
    }

    /// <summary>Horas libres de un día que todavía no han pasado.</summary>
    private static List<string> HorasLibres(IEnumerable<SlotHorarioMedicoDto> slots, DateTime fecha, DateTime ahora) => slots
        .Where(s => s.Disponible && TimeSpan.TryParse(s.Hora, CultureInfo.InvariantCulture, out var h) && fecha.Date.Add(h) >= ahora)
        .Select(s => s.Hora).ToList();

    private static readonly CultureInfo CulturaClinica = new("es-EC");

    /// <summary>Para los datos que lee la IA: "lunes 2026-12-28".</summary>
    private static string FechaConDia(DateTime fecha) => fecha.ToString("dddd yyyy-MM-dd", CulturaClinica);

    /// <summary>Para lo que lee el usuario: "lunes 28 de diciembre".</summary>
    private static string FechaLarga(DateTime fecha) => fecha.ToString(
        fecha.Year == DateTime.UtcNow.AddHours(-5).Year ? "dddd d 'de' MMMM" : "dddd d 'de' MMMM 'de' yyyy", CulturaClinica);

    [GeneratedRegex(@"^(?:a\s+)?(?:las?\s+)?(\d{1,2})(?:\s*(?::|\.|h|y)\s*([0-5]\d|media|cuarto))?(?::[0-5]\d)?\s*(?:h(?:oras?|rs?)?\.?)?\s*(a\s*\.?\s*m\.?|p\s*\.?\s*m\.?|de la (?:manana|madrugada|tarde|noche)|del (?:mediodia|dia))?$")]
    private static partial Regex RegexHora();

    private static TimeSpan? LeerHora(string texto) => LeerHora(texto, out _);

    /// <summary>Acepta "10:00", "10", "3 pm", "10 y media" o "a las 15h30". Null si no es una hora.</summary>
    /// <param name="conFranja">Dijo si es de mañana, tarde o madrugada: no hay que interpretarla.</param>
    internal static TimeSpan? LeerHora(string texto, out bool conFranja)
    {
        var norm = AsistenteIaKnowledgeCatalog.Normalizar(texto);
        conFranja = norm.EndsWith("mediodia", StringComparison.Ordinal);
        if (norm is "mediodia" or "al mediodia" or "medio dia" or "al medio dia") return new TimeSpan(12, 0, 0);
        var m = RegexHora().Match(norm);
        if (!m.Success) return null;
        int h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int min = m.Groups[2].Value switch
        {
            "" => 0,
            "media" => 30,
            "cuarto" => 15,
            var valor => int.Parse(valor, CultureInfo.InvariantCulture)
        };
        var franja = m.Groups[3].Value;
        conFranja = franja.Length > 0;
        bool noche = franja.EndsWith("noche", StringComparison.Ordinal);
        if (h < 12 && (franja.StartsWith('p') || franja.EndsWith("tarde", StringComparison.Ordinal) || noche)) h += 12;
        else if (h == 12 && (franja.StartsWith('a') || franja.EndsWith("madrugada", StringComparison.Ordinal) || noche)) h = 0;
        return h <= 23 ? new TimeSpan(h, min, 0) : null;
    }

    private sealed record Franja(string Nombre, TimeSpan Desde, TimeSpan Hasta)
    {
        public List<string> De(IEnumerable<string> horas) => horas.Where(h =>
            TimeSpan.TryParse(h, CultureInfo.InvariantCulture, out var hora) && hora >= Desde && hora < Hasta).ToList();
    }

    /// <summary>"En la tarde" no es una hora, pero dice qué turnos ofrecer. Null si es una hora o no dice la franja.</summary>
    private static Franja? LeerFranja(string texto)
    {
        var norm = AsistenteIaKnowledgeCatalog.Normalizar(texto);
        if (norm.Length == 0 || norm.Any(char.IsDigit)) return null;
        var (mediodia, noche) = (TimeSpan.FromHours(12), TimeSpan.FromHours(18));
        return norm.EndsWith("tarde", StringComparison.Ordinal) ? new("en la tarde", mediodia, TimeSpan.FromHours(20))
            : norm.EndsWith("noche", StringComparison.Ordinal) ? new("en la noche", noche, TimeSpan.FromHours(24))
            : norm.EndsWith("la manana", StringComparison.Ordinal) || norm.Contains("tempran", StringComparison.Ordinal) || norm.Contains("primera hora", StringComparison.Ordinal)
                ? new("en la mañana", TimeSpan.Zero, mediodia) : null;
    }

    internal static string HoraTexto(TimeSpan hora) => hora.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    /// <summary>"A las 3" en un hospital suele ser las 15:00: solo se cambia si a esa hora no se atiende y por la tarde sí.</summary>
    private static string HoraDeAtencion(TimeSpan hora, bool conFranja, IReadOnlyCollection<string> libres)
    {
        if (conFranja) return HoraTexto(hora);
        var tarde = hora + TimeSpan.FromHours(12);
        return hora < TimeSpan.FromHours(7) && !libres.Contains(HoraTexto(hora)) && libres.Contains(HoraTexto(tarde)) ? HoraTexto(tarde) : HoraTexto(hora);
    }

    /// <summary>El horario tal como lo dijo, antes de mirar la agenda: "de 09:00 a 11:00", "desde las 15:00" o "en la tarde".</summary>
    private static string HorarioDicho(string inicio, string fin)
    {
        static string? Hora(string texto) => LeerHora(texto, out var conFranja) is not { } hora ? null
            : HoraTexto(!conFranja && hora < TimeSpan.FromHours(7) ? hora + TimeSpan.FromHours(12) : hora);
        return Hora(inicio) is not { } desde ? LeerFranja(inicio)?.Nombre ?? string.Empty
            : Hora(fin) is { } hasta ? $"de {desde} a {hasta}" : $"desde las {desde}";
    }

    private static HashSet<int> EspecialidadesMedico(CatalogoItemGenericoDto medico)
    {
        var ids = medico.Codigo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x, out var id) ? id : 0).Where(id => id > 0).ToHashSet();
        if (medico.IdPadre is > 0) ids.Add(medico.IdPadre.Value);
        return ids;
    }

    private static string DescribirMedico(CatalogoItemGenericoDto medico, List<CatalogoItemGenericoDto> especialidades)
    {
        var ids = EspecialidadesMedico(medico);
        var nombres = especialidades.Where(e => ids.Contains(e.Id)).Select(e => e.Descripcion).ToList();
        return nombres.Count > 0 ? $"{medico.Descripcion} ({string.Join(", ", nombres)})" : medico.Descripcion;
    }

    /// <summary>
    /// Personas cuyo nombre coincide: exacto; si no, con todas las palabras; si no, con parte de ellas; y al final con
    /// errores de tecleo ("Pepito Mostasho"). Sin nombre, todas.
    /// </summary>
    private static List<T> CoincidenPorNombre<T>(List<T> personas, Func<T, string> nombreDe, string nombre)
    {
        var palabras = PalabrasNombre(nombre).Where(p => p is not ("dr" or "dra" or "doctor" or "doctora" or "medico" or "medica"
            or "auxiliar" or "veterinario" or "veterinaria" or "el" or "la" or "con")).ToList();
        // El nombre tal cual va primero: hay usuarios que se llaman «Auxiliar» o «Cardiologo».
        var completo = string.Join(' ', PalabrasNombre(nombre).Distinct());
        var iguales = personas.Where(p => string.Join(' ', PalabrasNombre(nombreDe(p)).Distinct()) == completo).ToList();
        if (iguales.Count > 0) return iguales;
        if (palabras.Count == 0) return personas;
        List<T> Con(Func<List<string>, bool> condicion) => personas.Where(p => condicion(PalabrasNombre(nombreDe(p)))).ToList();
        var frase = string.Join(' ', palabras);
        var hallados = Con(n => string.Join(' ', n) == frase);
        if (hallados.Count == 0) hallados = Con(n => palabras.All(n.Contains));
        if (hallados.Count == 0) hallados = Con(n => palabras.All(w => n.Any(x => x.Contains(w, StringComparison.Ordinal))));
        if (hallados.Count == 0) hallados = Con(n => palabras.All(w => n.Any(x => Parecido(w, x) > 0)));
        return hallados;
    }

    /// <summary>Médicos con agenda en la sucursal que coinciden con el nombre pedido. Sin nombre, todos.</summary>
    private static (List<CatalogoItemGenericoDto> Medicos, string? Pregunta) FiltrarMedicosAgenda(
        List<CatalogoItemGenericoDto> medicos, List<CatalogoItemGenericoDto> especialidades, string nombre)
    {
        var resultado = CoincidenPorNombre(medicos, m => m.Descripcion, nombre);
        return resultado.Count > 0
            ? (resultado, null)
            : ([], ConOpciones($"Ningún médico con agenda en esta sucursal se llama «{nombre}». ¿Con cuál es la cita?", medicos.Select(m => DescribirMedico(m, especialidades))));
    }

    private static IEnumerable<string> OpcionesTurno(IEnumerable<(CatalogoItemGenericoDto Medico, List<string> Horas)> turnos) =>
        turnos.Take(6).Select(t => $"{t.Medico.Descripcion}: {ResumirHoras(t.Horas)}");

    private const int DiasAgenda = 14;

    // Cada paso de un trámite repetía las mismas lecturas (de 2 a 5 s). Duran poco y, al confirmar, se vuelve a leer todo.
    private static readonly TimeSpan VigenciaLecturas = TimeSpan.FromSeconds(75);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int Medico, int Sucursal, DateTime Desde, int Dias),
        (DateTime Leido, Task<Dictionary<DateTime, List<SlotHorarioMedicoDto>>> Tarea)> turnosLeidos = new();
    private (DateTime Leido, string Ambito, Task<List<CatalogoOperativoDto>> Tarea)? productosLeidos;
    private (DateTime Leido, string Clave, ResultadoEjecucionToolIa Expediente)? expedienteLeido;

    private static bool Vigente(DateTime leido, Task tarea) => DateTime.UtcNow - leido < VigenciaLecturas && !tarea.IsFaulted && !tarea.IsCanceled;

    private void OlvidarLecturas()
    {
        turnosLeidos.Clear();
        productosLeidos = null;
        expedienteLeido = null;
    }

    private string ClaveExpediente(string argumentos) => $"{session.EmpresaId}|{session.Localidad}|{session.IdUser}|{argumentos}";

    private ResultadoEjecucionToolIa RecordarExpediente(string argumentos, ResultadoEjecucionToolIa expediente)
    {
        expedienteLeido = (DateTime.UtcNow, ClaveExpediente(argumentos), expediente);
        return expediente;
    }

    /// <summary>
    /// El expediente del que se viene hablando, para las preguntas que siguen ("¿cuánto pesa?"): releerlo entero añadía de 2 a 3 s
    /// a cada una. Cuando la IA lo pide por su cuenta se lee siempre de nuevo.
    /// </summary>
    internal async Task<ResultadoEjecucionToolIa> ExpedienteEnCursoAsync(string argumentos, PermisosNavegacion permisos, CancellationToken cancellationToken) =>
        expedienteLeido is { } previo && previo.Clave == ClaveExpediente(argumentos) && DateTime.UtcNow - previo.Leido < VigenciaLecturas
            && previo.Expediente.Enlaces.All(e => knowledgeCatalog.PermiteRuta(permisos, e.Ruta))
            ? previo.Expediente
            : await EjecutarToolAsync("resumir_historial_paciente", argumentos, permisos, cancellationToken);

    private Task<List<CatalogoOperativoDto>> LeerProductosAsync(bool deNuevo = false)
    {
        var ambito = $"{session.EmpresaId}|{session.Localidad}|{session.IdUser}";
        if (!deNuevo && productosLeidos is { } previo && previo.Ambito == ambito && Vigente(previo.Leido, previo.Tarea)) return previo.Tarea;
        var tarea = catalogoService.ObtenerProductosAsync();
        productosLeidos = (DateTime.UtcNow, ambito, tarea);
        return tarea;
    }

    /// <summary>Turnos por día. Para fechas cercanas se lee siempre desde hoy: así la misma lectura sirve en los pasos siguientes.</summary>
    private async Task<Dictionary<DateTime, List<SlotHorarioMedicoDto>>> LeerTurnosMedicoAsync(int idMedico, DateTime desde, int dias)
    {
        var hoy = DateTime.UtcNow.AddHours(-5).Date;
        bool cercana = desde.Date >= hoy && desde.Date.AddDays(dias) <= hoy.AddDays(DiasAgenda * 2 + 1);
        var clave = (idMedico, session.Localidad, cercana ? hoy : desde.Date, cercana ? DiasAgenda * 2 + 1 : dias);
        if (!turnosLeidos.TryGetValue(clave, out var leido) || !Vigente(leido.Leido, leido.Tarea))
            turnosLeidos[clave] = leido = (DateTime.UtcNow, admisionService.ObtenerSlotsHorarioMedicoPorRangoAsync(
                idMedico, clave.Item3, clave.Item3.AddDays(clave.Item4 - 1), session.Localidad));
        return (await leido.Tarea).Where(d => d.Key >= desde.Date && d.Key < desde.Date.AddDays(dias)).ToDictionary(d => d.Key, d => d.Value);
    }

    /// <summary>Turnos libres de un médico en un período. Sin horario registrado en la sucursal no puede recibir citas.</summary>
    private sealed record AgendaMedico(CatalogoItemGenericoDto Medico, bool ConHorario, List<(DateTime Fecha, List<string> Horas)> Libres)
    {
        public List<string> HorasDe(DateTime fecha) => Libres.Where(l => l.Fecha == fecha.Date).SelectMany(l => l.Horas).ToList();
    }

    /// <summary>Todo el período de una vez y los médicos a la vez: preguntar día por día sumaba varios segundos.</summary>
    private async Task<List<AgendaMedico>> LeerAgendasAsync(IEnumerable<CatalogoItemGenericoDto> medicos, DateTime desde, DateTime ahora, int dias = DiasAgenda)
    {
        const int maxMedicos = 15;
        return (await Task.WhenAll(medicos.Take(maxMedicos).Select(async m =>
        {
            var porDia = await LeerTurnosMedicoAsync(m.Id, desde, dias);
            return new AgendaMedico(m, porDia.Values.Any(d => d.Count > 0),
                porDia.OrderBy(d => d.Key).Select(d => (Fecha: d.Key, Horas: HorasLibres(d.Value, d.Key, ahora))).Where(d => d.Horas.Count > 0).ToList());
        }))).ToList();
    }

    /// <summary>Une los días seguidos con las mismas horas: "del jueves 24 al martes 29 de diciembre, 08:00 a 16:30".</summary>
    private static string ResumirDias(List<(DateTime Fecha, List<string> Horas)> dias, int maxTramos = 3)
    {
        var tramos = new List<(DateTime Desde, DateTime Hasta, string Horas)>();
        foreach (var (fecha, horas) in dias)
        {
            var texto = ResumirHoras(horas);
            if (tramos.Count > 0 && tramos[^1].Horas == texto && tramos[^1].Hasta.AddDays(1) == fecha) tramos[^1] = (tramos[^1].Desde, fecha, texto);
            else tramos.Add((fecha, fecha, texto));
        }
        static string Dias(DateTime d, DateTime h) => d == h ? FechaLarga(d)
            : $"del {(d.Month == h.Month ? d.ToString("dddd d", CulturaClinica) : FechaLarga(d))} al {FechaLarga(h)}";
        return string.Join("; ", tramos.Take(maxTramos).Select(t => $"{Dias(t.Desde, t.Hasta)}, {t.Horas}")) + (tramos.Count > maxTramos ? "; y más días" : string.Empty);
    }

    /// <summary>Un médico por línea con sus próximos turnos.</summary>
    private static IEnumerable<string> OpcionesDias(IEnumerable<AgendaMedico> agendas) =>
        agendas.Where(a => a.Libres.Count > 0).Take(6).Select(a => $"**{a.Medico.Descripcion}**: {ResumirDias(a.Libres)}");

    private static string Unir(IEnumerable<string> nombres)
    {
        var lista = nombres.Distinct().ToList();
        return lista.Count <= 1 ? string.Concat(lista) : $"{string.Join(", ", lista.Take(lista.Count - 1))} y {lista[^1]}";
    }

    /// <summary>Por qué no hay turnos: lo más común es que al médico no le han asignado un horario en la sucursal.</summary>
    private string ExplicarSinTurnos(List<AgendaMedico> agendas, DateTime desde)
    {
        var sinHorario = agendas.Where(a => !a.ConHorario).Select(a => a.Medico.Descripcion.Trim()).ToList();
        var llenos = agendas.Where(a => a.ConHorario).Select(a => a.Medico.Descripcion.Trim()).ToList();
        var partes = new List<string>();
        if (llenos.Count > 0) partes.Add($"{Unir(llenos)} no {(llenos.Count > 1 ? "tienen" : "tiene")} turnos libres del {FechaLarga(desde)} al {FechaLarga(desde.AddDays(DiasAgenda - 1))}.");
        if (sinHorario.Count > 0) partes.Add($"{Unir(sinHorario)} no {(sinHorario.Count > 1 ? "tienen" : "tiene")} un horario registrado en {session.LocalidadDescripcion}, y sin horario no hay turnos: se asigna en Programación clínica.");
        return string.Join(" ", partes);
    }

    private List<EnlaceNavegacionIaDto> EnlaceA(string ruta, PermisosNavegacion permisos) =>
        knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos) is { } modulo ? [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)] : [];

    private async Task<ResultadoEjecucionToolIa> EjecutarDisponibilidadCitasAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar la agenda de citas.");
        if (session.Localidad <= 0)
            return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        if (DerivarSiNoEsConsulta(args, permisos) is { } derivacion) return derivacion;
        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var inicio) || !LeerFecha(LeerTexto(args, "fechaFin"), out var fin))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");

        var ahora = DateTime.UtcNow.AddHours(-5);
        var desde = inicio ?? ahora.Date;
        var hasta = fin ?? (inicio is null ? desde.AddDays(6) : desde);
        if (hasta < desde) (desde, hasta) = (hasta, desde);
        if (hasta < ahora.Date) return RespuestaError("Esas fechas ya pasaron. Consulta desde hoy en adelante.");
        if (desde < ahora.Date) desde = ahora.Date;
        bool recortado = (hasta - desde).Days >= DiasAgenda;
        if (recortado) hasta = desde.AddDays(DiasAgenda - 1);
        var (desdeHora, hastaHora) = (LeerHora(LeerTexto(args, "desdeHora")), LeerHora(LeerTexto(args, "hastaHora")));

        var tareaEspecialidades = admisionService.ObtenerEspecialidadesAsync();
        var tareaAgenda = admisionService.ObtenerMedicosAgendaAsync(session.Localidad);
        await Task.WhenAll(tareaEspecialidades, tareaAgenda);
        var especialidades = await tareaEspecialidades;
        var todos = await tareaAgenda;
        if (todos.Count == 0) return await SinMedicosConAgendaAsync(permisos);

        // Sin decir para qué consulta es se muestran todos: preguntar solo servía para dar más vueltas.
        string? aviso = null;
        var nombre = LeerTexto(args, "medico");
        var medicos = CoincidenPorNombre(todos, m => m.Descripcion, nombre);
        if (medicos.Count == 0) (medicos, aviso) = (todos, $"Ningún médico con agenda en {session.LocalidadDescripcion} se llama «{nombre}».");
        var especialidad = LeerTexto(args, "especialidad");
        bool general = LeerTexto(args, "atencion").Equals("medicina_general", StringComparison.OrdinalIgnoreCase) || ContieneTexto(especialidad, "general");
        if (general || especialidad.Length > 0)
        {
            var ids = especialidades.Where(e => general ? EsMedicinaGeneral(e)
                : ContieneTexto(e.Descripcion, especialidad) || (especialidad.Length > 6 && ContieneTexto(e.Descripcion, especialidad[..6]))).Select(e => e.Id).ToHashSet();
            var delTipo = medicos.Where(m => EspecialidadesMedico(m).Overlaps(ids)).ToList();
            if (delTipo.Count > 0) medicos = delTipo;
            else aviso ??= $"Ningún médico atiende {(general ? "medicina general" : $"«{especialidad}»")} en {session.LocalidadDescripcion}.";
        }

        var agendas = await LeerAgendasAsync(medicos, desde, ahora);
        // El administrador figura en la agenda aunque no sea médico: sin turnos no se menciona.
        agendas.RemoveAll(a => a.Medico.Id == session.IdUser && session.EsAdministrador && a.Libres.Count == 0);
        bool EnFranja(string h) => LeerHora(h) is { } hora && (desdeHora is null || hora >= desdeHora) && (hastaHora is null || hora <= hastaHora);
        bool fueraDeFranja = false;
        var enPeriodo = agendas.Select(a =>
        {
            var dias = a.Libres.Where(d => d.Fecha <= hasta).ToList();
            var filtrados = dias.Select(d => (d.Fecha, Horas: d.Horas.Where(EnFranja).ToList())).Where(d => d.Horas.Count > 0).ToList();
            fueraDeFranja |= dias.Sum(d => d.Horas.Count) > filtrados.Sum(d => d.Horas.Count);
            return a with { Libres = filtrados };
        }).ToList();

        bool unDia = desde == hasta;
        string Tipo(AgendaMedico a) => DescribirMedico(a.Medico, especialidades) is var d && d.Length > a.Medico.Descripcion.Length
            ? d[a.Medico.Descripcion.Length..].ToLowerInvariant() : string.Empty;
        string Linea(AgendaMedico a) => $"**{a.Medico.Descripcion}**{Tipo(a)}: " + (a.Libres.Count > 0
            ? unDia ? ResumirHoras(a.Libres[0].Horas) : ResumirDias(a.Libres, 4)
            : a.ConHorario ? "sin turnos libres en esas fechas" : "sin horario registrado en esta sucursal");
        var periodo = unDia ? $"el {FechaLarga(desde)}" : $"del {FechaLarga(desde)} al {FechaLarga(hasta)}";
        var franja = (desdeHora, hastaHora) switch
        {
            ({ } d, { } h) => $", de {HoraTexto(d)} a {HoraTexto(h)}",
            ({ } d, null) => $", desde las {HoraTexto(d)}",
            (null, { } h) => $", hasta las {HoraTexto(h)}",
            _ => string.Empty
        };
        bool hayTurnos = enPeriodo.Any(a => a.Libres.Count > 0);
        var encabezado = (aviso is null ? string.Empty : aviso + " ") + (hayTurnos
            ? $"Turnos libres en {session.LocalidadDescripcion}, {periodo}{franja}:"
            : $"No hay turnos libres en {session.LocalidadDescripcion}, {periodo}{franja}.");
        var notas = new List<string>();
        if (hayTurnos && fueraDeFranja) notas.Add("También hay turnos a otras horas del día.");
        if (recortado) notas.Add($"Reviso hasta {DiasAgenda} días por consulta.");
        var ordenados = enPeriodo.OrderByDescending(a => a.Libres.Count > 0).ThenByDescending(a => a.ConHorario).ToList();
        string texto;
        if (hayTurnos)
            texto = ConOpciones(encabezado, ordenados.Take(10).Select(Linea), notas.Count > 0 ? string.Join(" ", notas) : null);
        else
        {
            var proximos = OpcionesDias(agendas).ToList();
            texto = proximos.Count > 0
                ? ConOpciones($"{encabezado} Los más cercanos:", proximos)
                : $"{encabezado} {ExplicarSinTurnos(agendas, desde)}".Trim();
        }

        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            sucursal = session.LocalidadDescripcion,
            periodo = periodo + franja,
            hayTurnosLibres = hayTurnos,
            textoParaElUsuario = texto,
            nota = "Los turnos son reales y de este momento. Muéstralos tal cual, con el médico, el día y la franja; no añadas otros."
        }, JsonExpediente), EnlaceA("admision/citas", permisos), null, texto);
    }

    private async Task<ResultadoEjecucionToolIa> ProponerAgendarCitaAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        if (PideCirugia(args)) return await SeguirComoCirugiaAsync(args, permisos);
        if (PidePeluqueria(args) && TieneAlgunPermiso(permisos, "peluqueria/citas")) return await SeguirComoPeluqueriaAsync(args, idEmpresa, permisos);
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para agendar citas.");
        if (session.Localidad <= 0)
            return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        if (DerivarSiNoEsConsulta(args, permisos) is { } derivacion) return derivacion;

        var ahora = DateTime.UtcNow.AddHours(-5);
        var fecha = ParsearFecha(LeerTexto(args, "fecha"))?.Date;
        bool yaPaso = fecha < ahora.Date;
        if (yaPaso) fecha = null;
        var desde = fecha ?? ahora.Date;

        // Todo a la vez. Los turnos se leen una sola vez y para todos los médicos de la sucursal: así, desde la primera
        // pregunta, se sabe con quién se puede agendar de verdad.
        var tareaPaciente = ResolverPacienteTramiteAsync(args, "¿Para qué mascota es la cita?", permisos);
        var tareaEspecialidades = admisionService.ObtenerEspecialidadesAsync();
        var tareaMedicos = admisionService.ObtenerMedicosAgendaAsync(session.Localidad);
        async Task<List<AgendaMedico>> LeerTurnosAsync() => await LeerAgendasAsync(await tareaMedicos, desde, ahora);
        var tareaTurnos = LeerTurnosAsync();
        await Task.WhenAll(tareaPaciente, tareaEspecialidades, tareaTurnos);

        var (paciente, preguntaPaciente) = await tareaPaciente;
        if (paciente is { Fallecido: true })
            return RespuestaAviso($"{paciente.Mascota} consta como fallecido en el sistema: no se puede agendar una cita.");
        var especialidades = await tareaEspecialidades;
        var agendas = await tareaTurnos;
        if ((await tareaMedicos).Count == 0) return await SinMedicosConAgendaAsync(permisos);
        var consulta = ResolverConsulta(args, await tareaMedicos, especialidades);
        if (consulta.Error is not null) return RespuestaAviso(consulta.Error, EnlaceA("admision/citas", permisos));
        var especialidadCita = consulta.Especialidad;
        List<AgendaMedico> De(CatalogoItemGenericoDto e, bool soloPedidos = true) => agendas.Where(a => EspecialidadesMedico(a.Medico).Contains(e.Id)
            && (!soloPedidos || consulta.Medicos.Any(m => m.Id == a.Medico.Id))).ToList();

        string? preguntaTipo = null;
        if (consulta.Pregunta is not null)
            preguntaTipo = consulta.Opciones is null ? consulta.Pregunta : ConOpciones(consulta.Pregunta, consulta.Opciones
                .Select(e => (Tipo: e, Agendas: De(e)))
                .OrderByDescending(x => x.Agendas.Any(a => a.Libres.Count > 0))
                .Select(x => $"{x.Tipo.Descripcion.Trim()}: " + (x.Agendas.Where(a => a.Libres.Count > 0).ToList() is { Count: > 0 } con
                    ? $"{Unir(con.Select(a => a.Medico.Descripcion.Trim()))}, con turnos desde el {FechaLarga(con.Min(a => a.Libres[0].Fecha))}"
                    : $"{Unir(x.Agendas.Select(a => a.Medico.Descripcion.Trim()))}, {(x.Agendas.Any(a => a.ConHorario) ? "sin turnos libres por ahora" : "sin horario registrado")}")));

        // Día y hora: siempre con turnos reales cuando ya se sabe para qué consulta es.
        var hora = LeerHora(LeerTexto(args, "hora"), out var conFranja);
        var franja = LeerFranja(LeerTexto(args, "hora"));
        CatalogoItemGenericoDto? medicoCita = null;
        string? horaCita = hora is { } dada ? HoraTexto(dada) : null;
        string? preguntaTurno = null;
        bool sinTurnos = false;
        string Aviso(string pregunta) => yaPaso ? $"Ese día ya pasó. {pregunta}" : pregunta;
        if (especialidadCita is null)
        {
            if (fecha is null) preguntaTurno = Aviso(hora is null ? "¿Qué día y a qué hora?" : "¿Qué día?");
            else if (hora is null) preguntaTurno = $"¿A qué hora el {FechaLarga(fecha.Value)}?";
        }
        else
        {
            var candidatos = De(especialidadCita);
            // "En la tarde": solo esos turnos. Si no hay ninguno, se dice y se muestran los demás.
            var enFranja = franja is null ? [] : candidatos.Select(a => a with
                { Libres = a.Libres.Select(d => (d.Fecha, Horas: franja.De(d.Horas))).Where(d => d.Horas.Count > 0).ToList() }).Where(a => a.Libres.Count > 0).ToList();
            var aMostrar = enFranja.Count > 0 ? enFranja : candidatos;
            string cuando = enFranja.Count > 0 ? $" {franja!.Nombre}" : string.Empty;
            string sinFranja = franja is not null && enFranja.Count == 0 ? $"No hay turnos libres {franja.Nombre}. " : string.Empty;
            var libres = fecha is { } dia ? candidatos.Select(a => (a.Medico, Horas: a.HorasDe(dia))).Where(l => l.Horas.Count > 0).ToList() : [];
            if (candidatos.All(a => a.Libres.Count == 0))
            {
                // Callejón sin salida: se explica y se ofrecen los médicos que sí tienen turnos.
                var otros = agendas.Where(a => a.Libres.Count > 0 && candidatos.All(c => c.Medico.Id != a.Medico.Id)
                    && especialidades.Any(e => !EsCirugia(e) && EspecialidadesMedico(a.Medico).Contains(e.Id))).ToList();
                var motivoSin = Aviso($"No hay turnos de {especialidadCita.Descripcion.Trim().ToLowerInvariant()}. {ExplicarSinTurnos(candidatos, desde)}");
                preguntaTurno = otros.Count > 0
                    ? ConOpciones($"{motivoSin}\n\nSí hay turnos con estos médicos. ¿La agendo con alguno? Dime cuál, el día y la hora:", otros.Take(6).Select(a =>
                        $"**{DescribirMedico(a.Medico, especialidades.Where(e => !EsCirugia(e)).ToList())}**: {ResumirDias(a.Libres)}"))
                    : $"{motivoSin} Tampoco hay turnos con otros médicos de la sucursal.";
                sinTurnos = true;
                (fecha, horaCita) = (null, null);
            }
            else if (fecha is null)
                preguntaTurno = ConOpciones(Aviso($"{sinFranja}{(hora is null ? "¿Qué día y a qué hora?" : "¿Qué día?")} Próximos turnos libres{cuando}:"), OpcionesDias(aMostrar));
            else if (libres.Count == 0)
            {
                preguntaTurno = ConOpciones($"El {FechaLarga(fecha.Value)} no hay turnos libres. ¿Qué otro día y a qué hora? Próximos turnos libres{cuando}:", OpcionesDias(aMostrar));
                (fecha, horaCita) = (null, null);
            }
            else if (hora is null)
            {
                var deLaFranja = franja is null ? [] : libres.Select(l => (l.Medico, Horas: franja.De(l.Horas))).Where(l => l.Horas.Count > 0).ToList();
                preguntaTurno = deLaFranja.Count > 0
                    ? ConOpciones($"¿A qué hora el {FechaLarga(fecha.Value)}? Turnos libres {franja!.Nombre}:", OpcionesTurno(deLaFranja))
                    : ConOpciones(franja is null ? $"¿A qué hora el {FechaLarga(fecha.Value)}? Turnos libres:"
                        : $"El {FechaLarga(fecha.Value)} no hay turnos libres {franja.Nombre}. ¿A qué otra hora? Ese día hay:", OpcionesTurno(libres));
            }
            else
            {
                horaCita = HoraDeAtencion(hora.Value, conFranja, libres.SelectMany(l => l.Horas).ToHashSet());
                var disponibles = libres.Where(l => l.Horas.Contains(horaCita)).Select(l => l.Medico).ToList();
                if (disponibles.Count == 0)
                {
                    preguntaTurno = ConOpciones($"El {FechaLarga(fecha.Value)} a las {horaCita} no hay turno libre. ¿A qué otra hora? Libres ese día:", OpcionesTurno(libres));
                    horaCita = null;
                }
                // Elegir médico es decisión del usuario: nunca se asigna uno en silencio.
                else if (disponibles.Count > 1)
                    preguntaTurno = ConOpciones($"El {FechaLarga(fecha.Value)} a las {horaCita} hay varios médicos libres. ¿Con cuál?", disponibles.Select(m => DescribirMedico(m, especialidades)));
                else medicoCita = disponibles[0];
            }
        }

        var preguntas = new List<string>();
        if (preguntaPaciente is not null) preguntas.Add(preguntaPaciente);
        if (preguntaTipo is not null) preguntas.Add(preguntaTipo);
        if (preguntaTurno is not null) preguntas.Add(preguntaTurno);
        var motivo = LeerTexto(args, "motivo");
        bool motivoGenerico = new[] { "especialidad", "consulta", "consulta general", "medicina general", "cita", "atencion" }.Any(g => MismoTexto(motivo, g));
        if (motivo.Length == 0 || motivoGenerico) preguntas.Add("¿Cuál es el motivo de la consulta?");
        else if (new[] { "control", "revision", "chequeo" }.Any(g => MismoTexto(motivo, g))) preguntas.Add("¿De qué es el control?");
        var modalidad = LeerTexto(args, "modalidad").ToUpperInvariant();
        if (modalidad is not ("PRESENCIAL" or "ONLINE" or "DOMICILIO")) preguntas.Add("¿Será presencial, en línea o a domicilio?");
        // Sin nadie que pueda atenderla, no tiene sentido seguir pidiendo el motivo o la modalidad.
        if (sinTurnos) preguntas = [preguntaTurno!];

        if (preguntas.Count > 0)
        {
            var reunido = string.Join(" · ", new[]
            {
                paciente is null ? null : $"**{paciente.Mascota}** (tutor {paciente.Tutor})",
                especialidadCita?.Descripcion.ToLowerInvariant(),
                fecha is null ? franja?.Nombre : FechaLarga(fecha.Value) + (horaCita is not null ? $", {horaCita}" : franja is null ? string.Empty : $" {franja.Nombre}"),
                medicoCita?.Descripcion,
                motivo.Length == 0 || motivoGenerico ? null : motivo,
                modalidad is "PRESENCIAL" or "ONLINE" or "DOMICILIO" ? FormatearModalidad(modalidad).ToLowerInvariant() : null
            }.Where(t => !string.IsNullOrWhiteSpace(t)));
            return RespuestaFaltanDatos(preguntas,
                reunido.Length == 0 ? "Para agendar la cita necesito:"
                    : $"Cita: {reunido}.{(sinTurnos ? string.Empty : preguntas.Count == 1 ? "\n\nSolo falta un dato:" : "\n\nFalta:")}",
                sinTurnos ? EnlaceA("programacion/clinica", permisos) : paciente is null ? EnlaceClientes(permisos) : [], faltaElegir: paciente is null);
        }

        var tareaContacto = sql.QueryFirstOrDefaultAsync<PacienteCitaRow>("""
            SELECT TOP (1)
                p.mas_nhcl AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Mascota,
                RTRIM(ISNULL(p.mas_origen, 'M')) AS Origen, ISNULL(p.fallecido, 0) AS Fallecido,
                RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, '')) AS Tutor,
                RTRIM(ISNULL(c.pa_movil, '')) AS Telefono,
                RTRIM(ISNULL(c.pa_email, '')) AS Email
            FROM dbo.vt_pacientes p
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            WHERE p.mas_nhcl = @Nhcl
              AND (p.idEmpresa IS NULL OR p.idEmpresa = @IdEmpresa)
              AND (c.idEmpresa = @IdEmpresa OR c.idEmpresa IS NULL);
            """, new { Nhcl = paciente!.Id, IdEmpresa = idEmpresa });
        var tareaCitas = admisionService.ObtenerCitasPorFechaAsync(ahora.Date, ahora.Date.AddYears(1), 0, session.Localidad);
        await Task.WhenAll(tareaContacto, tareaCitas);
        if (await tareaContacto is not { } contacto)
            return RespuestaError("No se encontraron los datos del paciente en la empresa activa.");
        var otrasCitas = (await tareaCitas)
            .Where(c => c.CiNhcl == paciente.Id && EsCitaModificable(c))
            .Select(c => $"{FechaLarga(c.CiFecha)} {HoraCita(c)} con {c.NombreMedico.Trim()}").Take(3).ToList();

        // Si no dijo el tipo se usa la especialidad principal del médico, y la tarjeta avisa de que atiende otras.
        bool tipoDicho = LeerBool(args, "tipoAnterior") != true && (LeerTexto(args, "especialidad").Length > 0 || LeerTexto(args, "atencion").Length > 0);
        var otrosTipos = tipoDicho ? [] : especialidades.Where(e => !EsCirugia(e) && e.Id != especialidadCita!.Id && EspecialidadesMedico(medicoCita!).Contains(e.Id))
            .Select(e => e.Descripcion.Trim().ToLowerInvariant()).ToList();
        var payload = new PropuestaCitaPayload
        {
            Nhcl = contacto.Nhcl,
            Mascota = contacto.Mascota,
            Tutor = contacto.Tutor,
            Telefono = contacto.Telefono,
            Email = contacto.Email,
            Origen = string.IsNullOrWhiteSpace(contacto.Origen) ? "M" : contacto.Origen,
            IdLocalidad = session.Localidad,
            Fecha = fecha!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Hora = horaCita!,
            Motivo = motivo,
            Modalidad = modalidad,
            IdMedico = medicoCita!.Id,
            NombreMedico = medicoCita.Descripcion,
            // La Agenda deduce el tipo de la especialidad: medicina general o especialidad.
            TipoConsulta = EsMedicinaGeneral(especialidadCita!) ? 1 : 2,
            IdEspecialidad = especialidadCita!.Id
        };

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_agendar_cita",
            Clave = $"cita-nueva:{paciente.Id}",
            Titulo = "Confirmar nueva cita médica",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos =
            [
                new() { Etiqueta = "Paciente", Valor = NombreConNhcl(payload.Mascota, paciente.Folio) },
                new() { Etiqueta = "Tutor", Valor = payload.Tutor },
                new() { Etiqueta = "Fecha y hora", Valor = $"{FechaLarga(fecha.Value)}, {payload.Hora}" },
                new() { Etiqueta = "Tipo de consulta", Valor = especialidadCita.Descripcion + (otrosTipos.Count > 0 ? $" (también atiende {Unir(otrosTipos)}: si es otra, dímelo)" : string.Empty) },
                new() { Etiqueta = "Modalidad", Valor = FormatearModalidad(payload.Modalidad) },
                new() { Etiqueta = "Médico", Valor = medicoCita.Descripcion },
                new() { Etiqueta = "Motivo", Valor = payload.Motivo },
                .. otrasCitas.Count > 0 ? new CampoAccionIaDto[] { new() { Etiqueta = "Ya tiene cita", Valor = string.Join("; ", otrasCitas) } } : [],
                new() { Etiqueta = "Correo al tutor", Valor = string.IsNullOrWhiteSpace(payload.Email) ? "No tiene correo registrado" : $"Al guardar se programa una confirmación a {payload.Email}" }
            ],
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions)
        };

        return RespuestaTarjeta(accion,
            $"Preparé la cita de **{payload.Mascota}** para el {FechaLarga(fecha.Value)} a las {payload.Hora} con {medicoCita.Descripcion}. Todavía no está guardada: revisa los datos y pulsa **Confirmar y guardar**.",
            "admision/citas", permisos);
    }

    private static string NombreConNhcl(string mascota, long folio) => folio > 0 ? $"{mascota.Trim()} (NHCL {folio})" : mascota.Trim();

    /// <summary>Tarjeta lista para confirmar, con su texto ya redactado.</summary>
    private ResultadoEjecucionToolIa RespuestaTarjeta(AccionPendienteIaDto accion, string texto, string ruta, PermisosNavegacion permisos)
    {
        var modulo = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó la tarjeta de confirmación. Pide al usuario que la revise y pulse el botón. NO afirmes que ya se guardó.",
            textoParaElUsuario = texto,
            tarjeta = accion.Campos
        }, JsonExpediente), modulo is null ? [] : [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)], accion, texto);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarAgendarCitaAsync(string payloadJson, int idEmpresa, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu usuario ya no tiene permiso para agendar citas en /admision/citas."
            };
        }

        var payload = JsonSerializer.Deserialize<PropuestaCitaPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.Nhcl <= 0 || string.IsNullOrWhiteSpace(payload.Fecha) || string.IsNullOrWhiteSpace(payload.Hora))
        {
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos de la cita inválidos." };
        }

        var fecha = ParsearFecha(payload.Fecha);
        if (fecha is null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Fecha de la cita inválida." };
        if (payload.IdLocalidad > 0 && payload.IdLocalidad != session.Localidad)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Cambiaste de sucursal después de preparar la tarjeta. No se guardó nada: vuelve a pedir la cita." };

        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, session, payload.Nhcl))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "El paciente no pertenece a la empresa activa de la sesión."
            };
        }

        var cita = new CitaMedicaDto
        {
            CiNhcl = payload.Nhcl,
            CiNombreMas = payload.Mascota,
            CiNombre = payload.Tutor,
            CiTelefono = payload.Telefono ?? string.Empty,
            CiEmail = payload.Email ?? string.Empty,
            CiTipo = string.IsNullOrWhiteSpace(payload.Origen) ? "M" : payload.Origen,
            CiFecha = fecha.Value,
            CiHora = payload.Hora,
            CiObservacion = payload.Motivo,
            CiModalidad = string.IsNullOrWhiteSpace(payload.Modalidad) ? "PRESENCIAL" : payload.Modalidad,
            CiEstadoCita = "N",
            CiEstado = "A",
            CiTipoConsulta = payload.TipoConsulta is 1 or 2 ? payload.TipoConsulta : 1,
            CiLocalidad = session.Localidad,
            CiUsuario = payload.IdMedico,
            CiEspecialidad = payload.IdEspecialidad,
            CiUsuarioEjecuta = session.IdUser
        };

        int idCita = await admisionService.AgendarCitaAsync(cita, session.IdUser);
        if (idCita <= 0)
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "No se pudo agendar la cita en la agenda."
            };
        }

        await sql.RegistrarBitacoraAsync(
            $"Asistente IA: Cita #{idCita} agendada para '{payload.Mascota}' (NHCL {payload.Nhcl}) el {payload.Fecha} {payload.Hora} ({payload.Modalidad})",
            session.IdUser);

        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"Listo: la cita #{await folios.MostrarAsync("CITA", idCita)} de {payload.Mascota} quedó agendada para el {FechaLarga(fecha.Value)} a las {payload.Hora} con {payload.NombreMedico.Trim()} ({FormatearModalidad(payload.Modalidad).ToLowerInvariant()}).",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private static string NormalizarNombreProducto(string? texto) =>
        string.Join(' ', AsistenteIaKnowledgeCatalog.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Devuelve un mensaje si ya existe un registro activo con el mismo nombre o código.</summary>
    private async Task<string?> BuscarDuplicadoAsync(string descripcion, string? codigo, bool esServicio, int? excluirId = null)
    {
        var nombre = NormalizarNombreProducto(descripcion);
        var cod = (codigo ?? string.Empty).Trim();
        var productos = await LeerProductosAsync();
        var dup = productos.FirstOrDefault(p =>
            p.Estado != "I" && p.Id != excluirId &&
            ((nombre.Length > 0 && NormalizarNombreProducto(p.Descripcion) == nombre) ||
             (cod.Length > 0 && string.Equals(p.Codigo.Trim(), cod, StringComparison.OrdinalIgnoreCase))));
        if (dup is null) return null;
        var tipo = dup.EsServicio ? "el servicio" : "el producto";
        return excluirId is null
            ? $"Ya existe {tipo} '{dup.Descripcion}' (código interno {dup.Id}). No crees otro: si el usuario quiere cambiar sus datos, usa proponer_editar_producto con idProducto {dup.Id}."
            : $"Ya existe otro registro con ese nombre o código: '{dup.Descripcion}' (código interno {dup.Id}).";
    }

    /// <summary>Registro desactivado con ese mismo nombre o código: crear otro lo dejaría duplicado.</summary>
    private async Task<CatalogoOperativoDto?> BuscarDesactivadoAsync(string descripcion, string? codigo)
    {
        var nombre = NormalizarNombreProducto(descripcion);
        var cod = (codigo ?? string.Empty).Trim();
        return (await LeerProductosAsync()).FirstOrDefault(p => p.Estado == "I" &&
            ((nombre.Length > 0 && NormalizarNombreProducto(p.Descripcion) == nombre) ||
             (cod.Length > 0 && string.Equals(p.Codigo.Trim(), cod, StringComparison.OrdinalIgnoreCase))));
    }

    private const string NoDuplicar = "No creo otro para no duplicarlo.";

    internal const string OfertaActivar = "¿Quieres que lo active?";

    /// <param name="ofrecer">Falso si el aviso no debe terminar ofreciendo activarlo.</param>
    private string TextoDesactivado(CatalogoOperativoDto p, string? aclaracion = null, bool ofrecer = true) =>
        $"**{p.Descripcion.Trim()}** ya está registrado (código {p.Id}, ${p.Precio ?? 0m:F2} sin IVA), pero está **desactivado**."
        + (aclaracion is null ? string.Empty : $" {aclaracion}")
        + (!ofrecer ? string.Empty : session.TipoUser == 1 ? $" {OfertaActivar}" : " Para volver a usarlo, pídele a un administrador que lo active.");

    private ResultadoEjecucionToolIa AvisoDesactivado(CatalogoOperativoDto p, PermisosNavegacion permisos, bool alCrear = false, bool ofrecer = true) =>
        RespuestaAviso(TextoDesactivado(p, alCrear ? NoDuplicar : null, ofrecer), EnlaceA(p.EsServicio ? "administracion/servicios" : "administracion/productos", permisos));

    /// <summary>
    /// Cuánto se parece un nombre a lo buscado, de 0 a 1, aunque falten letras. La primera palabra con significado cuenta doble
    /// porque nombra el producto: «gasa estéril prueba» se parece a «venda de gasa» y no a «prueba de Coombs».
    /// </summary>
    internal static double ParecidoProducto(string? buscado, string? nombre)
    {
        var pedidas = PalabrasUtiles(buscado);
        var propias = PalabrasNombre(nombre);
        if (pedidas.Count == 0 || propias.Count == 0) return 0;
        int principal = Math.Max(0, pedidas.FindIndex(p => p.Length >= 3 && !char.IsDigit(p[0]) && !PalabrasGenericas.Contains(p)));
        double suma = 0;
        for (int i = 0; i < pedidas.Count; i++) suma += (i == principal ? 2 : 1) * propias.Max(p => p.Length < 4 && p != pedidas[i] ? 0 : Parecido(pedidas[i], p)); // «gasa» no es «gas».
        return suma / (pedidas.Count + 1);
    }

    private const double ProductoParecido = 0.4, MismoProducto = 0.7;

    /// <summary>
    /// Productos activos que comparten la primera palabra del nombre ("Amoxicilina" → "AMOXICILINA 250MG").
    /// Solo informa: no impide crear, porque otra concentración o presentación sí es un producto distinto.
    /// </summary>
    private async Task<string> BuscarParecidosAsync(string descripcion)
    {
        var primera = NormalizarNombreProducto(descripcion).Split(' ')[0];
        if (primera.Length < 4) return string.Empty;
        var productos = await LeerProductosAsync();
        var lista = productos
            .Where(p => !p.EsServicio && (p.Estado != "I" ? NormalizarNombreProducto(p.Descripcion).Split(' ')[0] == primera || ParecidoProducto(descripcion, p.Descripcion) >= MismoProducto
                : ParecidoProducto(descripcion, p.Descripcion) >= MismoProducto))
            .OrderByDescending(p => ParecidoProducto(descripcion, p.Descripcion)).ThenBy(p => p.Descripcion).ToList();
        if (lista.Count == 0) return string.Empty;
        var texto = string.Join("; ", lista.Take(5).Select(p => $"{p.Descripcion.Trim()} (${p.Precio:F2}{(p.Estado == "I" ? ", desactivado" : string.Empty)})"));
        return lista.Count > 5 ? $"{texto} y {lista.Count - 5} más" : texto;
    }

    private async Task<string> EtiquetaIvaActualAsync(CatalogoOperativoDto producto)
    {
        if (producto.CodigoImpuesto != "2" || string.IsNullOrWhiteSpace(producto.PorcentajeImpuesto)) return "0%";
        var tarifas = await catalogoService.ObtenerTarifasIvaAsync();
        var valor = ValorTarifa(tarifas.FirstOrDefault(t => t.Codigo.Trim() == producto.PorcentajeImpuesto.Trim())?.Valor);
        return valor is null ? producto.PorcentajeImpuesto : $"{valor.Value:0.##}%";
    }

    /// <summary>
    /// Las consultas y la hospitalización no son registros del catálogo: cada empresa fija su precio en otra parte de la pantalla.
    /// Antes se contestaba que la «consulta general» no existía.
    /// </summary>
    private async Task<ResultadoEjecucionToolIa?> ExplicarTarifaFijaAsync(List<string> palabras, bool sinResultados, PermisosNavegacion permisos)
    {
        bool consulta = palabras.Any(p => p.StartsWith("consulta", StringComparison.Ordinal));
        bool hospital = !consulta && palabras.Any(p => p.StartsWith("hospitaliza", StringComparison.Ordinal) || p.StartsWith("recupera", StringComparison.Ordinal));
        if (!consulta && !hospital && !palabras.Any(p => p is "control" or "revision" or "procedimiento")) return null;
        var tarifas = hospital ? await catalogoService.ObtenerHospitalizacionDefaultAsync() : await catalogoService.ObtenerConsultasDefaultAsync();
        bool coincide = tarifas.Any(t => PalabrasNombre(t.Nombre) is var propias && palabras.All(p => propias.Any(x => x.StartsWith(p, StringComparison.Ordinal))));
        if (tarifas.Count == 0 || !(coincide || (consulta && sinResultados))) return null;
        var texto = ConOpciones($"{(hospital ? "La hospitalización y la recuperación tienen" : "Las consultas tienen")} una tarifa fija que no se cambia desde el chat, sino en **Servicios de la veterinaria**, con el botón **{(hospital ? "Hospitalización y recuperación" : "Precios de consulta")}**. Hoy cuestan, sin IVA:",
            tarifas.Select(t => $"{t.Nombre}: ${t.Precio ?? 0m:F2}"));
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new { estado = "TARIFA_FIJA", mensaje = texto }, JsonExpediente),
            EnlaceA("administracion/servicios", permisos), null, texto);
    }

    /// <summary>Registro del catálogo que se quiere cambiar. Si no es uno solo, devuelve la pregunta con los registros reales.</summary>
    private async Task<(CatalogoOperativoDto? Registro, ResultadoEjecucionToolIa? Respuesta)> BuscarRegistroCatalogoAsync(
        JsonElement args, string accion, PermisosNavegacion permisos, bool releido = false)
    {
        const int maxOpciones = 8;
        bool deMemoria = !releido && productosLeidos is not null;
        var activos = (await LeerProductosAsync()).Where(p => p.Estado != "I").ToList();
        static string Opcion(CatalogoOperativoDto p) =>
            $"**{p.Descripcion.Trim()}** ({(p.EsServicio ? "servicio" : "producto")}, ${p.Precio ?? 0m:F2}{(p.FactorConversion != 1m ? $", {p.FactorConversion:0.####} {p.UnidadMedida}" : string.Empty)})";
        (CatalogoOperativoDto?, ResultadoEjecucionToolIa?) Preguntar(string pregunta, List<CatalogoOperativoDto> opciones) =>
            (null, RespuestaFaltanDatos([ConOpciones(pregunta, opciones.Take(maxOpciones).Select(Opcion),
                opciones.Count > maxOpciones ? $"Son {maxOpciones} de {opciones.Count}: escribe otra palabra del nombre." : null)]));

        var buscar = LeerTexto(args, "buscar");
        var norm = NormalizarNombreProducto(buscar);
        var porId = LeerInt(args, "idProducto") is > 0 and var id ? activos.FirstOrDefault(p => p.Id == id) : null;
        // Si el código no corresponde al nombre pedido, manda el nombre: la IA puede equivocarse de número.
        if (porId is not null && (norm.Length == 0 || TokenizarFiltro(buscar).Any(t => AsistenteIaKnowledgeCatalog.Normalizar(porId.Descripcion).Contains(t, StringComparison.Ordinal))))
            return (porId, null);
        if (norm.Length == 0)
            return (null, RespuestaFaltanDatos([$"¿Qué producto o servicio quieres {accion}? Escribe su nombre o su código."]));

        var exactos = activos.Where(p => NormalizarNombreProducto(p.Descripcion) == norm
            || string.Equals(p.Codigo.Trim(), buscar.Trim(), StringComparison.OrdinalIgnoreCase)
            || p.Id.ToString(CultureInfo.InvariantCulture) == buscar.Trim()).ToList();
        if (exactos.Count == 1) return (exactos[0], null);
        var palabras = PalabrasUtiles(buscar);
        var hallados = exactos.Count > 0 ? exactos : activos.Where(p => NormalizarNombreProducto(p.Descripcion).Contains(norm, StringComparison.Ordinal)).ToList();
        if (hallados.Count == 0 && palabras.Count > 0)
            hallados = activos.Where(p => PalabrasNombre(p.Descripcion) is var propias && palabras.All(w => propias.Any(x => x.StartsWith(w, StringComparison.Ordinal)))).ToList();
        // Puede que se acabe de crear en otra pantalla: antes de decir que no existe, se vuelve a leer el catálogo.
        if (hallados.Count == 0 && deMemoria)
        {
            productosLeidos = null;
            return await BuscarRegistroCatalogoAsync(args, accion, permisos, releido: true);
        }
        if (exactos.Count == 0 && await ExplicarTarifaFijaAsync(palabras, hallados.Count == 0, permisos) is { } tarifaFija) return (null, tarifaFija);
        if (hallados.Count == 1) return (hallados[0], null);
        if (hallados.Count > 1) return Preguntar($"Hay {hallados.Count} que coinciden con «{buscar}». ¿Cuál quieres {accion}?", hallados);

        var desactivado = (await LeerProductosAsync()).Where(p => p.Estado == "I").Select(p => (Producto: p, Parecido: ParecidoProducto(buscar, p.Descripcion)))
            .Where(x => x.Parecido >= MismoProducto).OrderByDescending(x => x.Parecido).Select(x => x.Producto).FirstOrDefault();
        if (desactivado is not null && !activos.Any(p => ParecidoProducto(buscar, p.Descripcion) >= MismoProducto)) return (null, AvisoDesactivado(desactivado, permisos, ofrecer: accion != "desactivar"));

        var parecidos = activos.Select(p => (Producto: p, Puntos: ParecidoProducto(buscar, p.Descripcion))).Where(x => x.Puntos >= ProductoParecido)
            .OrderByDescending(x => Math.Round(x.Puntos, 1)).ThenBy(x => x.Producto.Descripcion.Length).Select(x => x.Producto).ToList();
        return parecidos.Count > 0
            ? Preguntar($"No hay ningún producto ni servicio llamado «{buscar}». ¿Es alguno de estos?", parecidos)
            : (null, RespuestaFaltanDatos([$"No hay ningún producto ni servicio llamado «{buscar}», ni con un nombre parecido. ¿Cómo se llama?"]));
    }

    private async Task<ResultadoEjecucionToolIa> ProponerDesactivarProductoAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        if (session.TipoUser != 1) return RespuestaSinPermiso("Solo un administrador puede desactivar productos o servicios.");
        var (actual, respuesta) = await BuscarRegistroCatalogoAsync(args, "desactivar", permisos);
        if (actual is null) return respuesta!;

        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return RespuestaSinPermiso($"Tu usuario no tiene permiso para desactivar productos o servicios.");
        if (EFactCatalogService.EsTipoConsultaPredeterminado(actual.Descripcion, actual.Subgrupo))
            return RespuestaError("Los tipos de consulta predeterminados del sistema no se pueden desactivar.");

        var campos = new List<CampoAccionIaDto>
        {
            new() { Etiqueta = actual.EsServicio ? "Servicio" : "Producto", Valor = actual.Descripcion },
            new() { Etiqueta = "Código interno", Valor = actual.Id.ToString(CultureInfo.InvariantCulture) },
            new() { Etiqueta = "Precio unitario", Valor = $"${actual.Precio ?? 0m:F2}" }
        };

        decimal stock = 0m;
        if (!actual.EsServicio)
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            stock = await db.EContaxInventarioExistencias.AsNoTracking()
                .Where(e => e.IdEmpresa == idEmpresa && e.CodigoProducto == actual.Id)
                .SumAsync(e => (decimal?)e.StockActual) ?? 0m;
            campos.Add(new() { Etiqueta = "Stock en la empresa", Valor = $"{stock:0.##}" });
        }

        var resumen = "Dejará de estar disponible en todas las sucursales de la empresa. No se borra: un administrador puede reactivarlo.";
        if (stock > 0)
            resumen = $"ATENCIÓN: todavía tiene {stock:0.##} en stock. " + resumen;

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_desactivar_producto",
            Clave = $"producto:{actual.Id}",
            Titulo = actual.EsServicio ? "Confirmar desactivación del servicio" : "Confirmar desactivación del producto",
            Resumen = resumen,
            Campos = campos,
            PayloadJson = JsonSerializer.Serialize(new DesactivacionProductoPayload { Id = actual.Id, Descripcion = actual.Descripcion }, JsonOptions),
            Estado = "PENDIENTE"
        };

        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó la tarjeta. Pide al usuario que la revise y pulse 'Sí, desactivar' o 'Cancelar'. NO afirmes que ya se desactivó. Si tiene stock, adviértelo.",
            registro = actual.Descripcion,
            stock
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, [], accion,
            $"Voy a desactivar **{actual.Descripcion.Trim()}**{(stock > 0 ? $", que todavía tiene {stock:0.##} en stock" : string.Empty)}. No se borra: deja de estar disponible. Todavía no hice nada: si es correcto, pulsa **Sí, desactivar**.");
    }

    private async Task<ResultadoAccionIaDto> ConfirmarDesactivarProductoAsync(string payloadJson, PermisosNavegacion permisos)
    {
        static ResultadoAccionIaDto Error(string mensaje) => new() { Exito = false, Estado = "ERROR", Mensaje = mensaje };

        var payload = JsonSerializer.Deserialize<DesactivacionProductoPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.Id <= 0)
            return Error("Datos de la desactivación inválidos.");

        var actual = (await catalogoService.ObtenerProductosAsync()).FirstOrDefault(p => p.Id == payload.Id);
        if (actual is null)
            return Error("El registro ya no existe en el catálogo de la empresa activa.");

        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return Error($"Tu usuario ya no tiene permiso para desactivar productos o servicios.");
        if (actual.Estado == "I")
            return Error($"'{actual.Descripcion}' ya estaba inactivo.");
        // El usuario aprobó el nombre que vio en la tarjeta; si cambió, debe volver a revisarlo.
        if (NormalizarNombreProducto(actual.Descripcion) != NormalizarNombreProducto(payload.Descripcion))
            return Error($"El registro cambió de nombre a '{actual.Descripcion}' después de generar la tarjeta. Vuelve a pedir la desactivación.");

        if (!await catalogoService.EliminarProductoAsync(actual.Id))
            return Error("No se pudo desactivar el registro. Puede ser un servicio compartido o pertenecer a otra cuenta.");

        await sql.RegistrarBitacoraAsync($"Asistente IA: Registro desactivado '{actual.Descripcion}' (ID {actual.Id})", session.IdUser);
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"'{actual.Descripcion}' (código interno {actual.Id}) quedó desactivado.",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private async Task<ResultadoEjecucionToolIa> ProponerActivarProductoAsync(JsonElement args, PermisosNavegacion permisos)
    {
        const int maxOpciones = 8;
        if (session.TipoUser != 1) return RespuestaSinPermiso("Solo un administrador puede activar productos o servicios.");
        var buscar = LeerTexto(args, "buscar");
        var norm = NormalizarNombreProducto(buscar);
        int id = LeerInt(args, "idProducto") ?? 0;
        if (norm.Length == 0 && id <= 0) return RespuestaFaltanDatos(["¿Qué producto o servicio quieres activar? Escribe su nombre o su código."]);

        // Siempre recién leído: pudo desactivarse hace un momento en otra pantalla.
        var todos = await LeerProductosAsync(deNuevo: true);
        bool EsElPedido(CatalogoOperativoDto p) => (norm.Length > 0 && (NormalizarNombreProducto(p.Descripcion) == norm
            || string.Equals(p.Codigo.Trim(), buscar.Trim(), StringComparison.OrdinalIgnoreCase) || p.Id.ToString(CultureInfo.InvariantCulture) == buscar.Trim()));
        var inactivos = todos.Where(p => p.Estado == "I").ToList();
        // Si el código no corresponde al nombre pedido, manda el nombre.
        var hallados = inactivos.Where(p => p.Id == id && (norm.Length == 0 || EsElPedido(p) || ParecidoProducto(buscar, p.Descripcion) >= ProductoParecido)).ToList();
        if (hallados.Count == 0) hallados = inactivos.Where(EsElPedido).ToList();
        if (hallados.Count == 0 && (todos.Find(p => p.Estado != "I" && EsElPedido(p)) ?? (norm.Length == 0 ? todos.Find(p => p.Id == id) : null)) is { } activo)
            return RespuestaAviso($"**{activo.Descripcion.Trim()}** ya está activo: no hace falta hacer nada.");
        if (hallados.Count == 0 && norm.Length > 0)
            hallados = inactivos.Select(p => (Item: p, Puntos: NormalizarNombreProducto(p.Descripcion).Contains(norm, StringComparison.Ordinal) ? 1 : ParecidoProducto(buscar, p.Descripcion)))
                .Where(x => x.Puntos >= ProductoParecido).OrderByDescending(x => Math.Round(x.Puntos, 1)).ThenBy(x => x.Item.Descripcion.Length).Select(x => x.Item).ToList();
        if (hallados.Count == 0)
            return RespuestaFaltanDatos([$"No hay ningún producto ni servicio desactivado{(norm.Length > 0 ? $" llamado «{buscar}»" : " con ese código")}. ¿Cómo se llama?"]);
        if (hallados.Count > 1)
            return RespuestaFaltanDatos([ConOpciones("¿Cuál quieres activar? Estos están desactivados:", hallados.Take(maxOpciones).Select(p => $"**{p.Descripcion.Trim()}** (código {p.Id}, ${p.Precio ?? 0m:F2})"),
                hallados.Count > maxOpciones ? $"Son {maxOpciones} de {hallados.Count}: escribe otra palabra del nombre." : null)]);

        var actual = hallados[0];
        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta)) return RespuestaSinPermiso("Tu usuario no tiene permiso para activar productos o servicios.");
        if (await BuscarDuplicadoAsync(actual.Descripcion, actual.Codigo, actual.EsServicio, actual.Id) is not null)
            return RespuestaAviso($"No se puede activar **{actual.Descripcion.Trim()}**: ya hay otro activo con el mismo nombre o código.", EnlaceA(ruta, permisos));

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_activar_producto",
            Clave = $"producto:{actual.Id}",
            Titulo = actual.EsServicio ? "Confirmar activación del servicio" : "Confirmar activación del producto",
            Resumen = "Volverá a estar disponible en todas las sucursales de la empresa, con los datos que ya tenía.",
            Campos =
            [
                new() { Etiqueta = actual.EsServicio ? "Servicio" : "Producto", Valor = actual.Descripcion },
                new() { Etiqueta = "Código interno", Valor = actual.Id.ToString(CultureInfo.InvariantCulture) },
                new() { Etiqueta = "Categoría", Valor = string.IsNullOrWhiteSpace(actual.Grupo) ? "Sin categoría" : string.IsNullOrWhiteSpace(actual.Subgrupo) ? actual.Grupo.Trim() : $"{actual.Grupo.Trim()} / {actual.Subgrupo.Trim()}" },
                new() { Etiqueta = "Precio unitario", Valor = $"${actual.Precio ?? 0m:F2} (sin IVA)" }
            ],
            PayloadJson = JsonSerializer.Serialize(new DesactivacionProductoPayload { Id = actual.Id, Descripcion = actual.Descripcion }, JsonOptions),
            Estado = "PENDIENTE"
        };
        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó la tarjeta. Pide al usuario que la revise y pulse 'Sí, activar' o 'Cancelar'. NO afirmes que ya se activó.",
            registro = actual.Descripcion
        }, JsonOptions);
        return new ResultadoEjecucionToolIa(jsonModelo, [], accion,
            $"Voy a activar **{actual.Descripcion.Trim()}**, con su precio de ${actual.Precio ?? 0m:F2} sin IVA. Todavía no hice nada: si es correcto, pulsa **Sí, activar**. Si quieres otro precio, actívalo y después dime cuál.");
    }

    private async Task<ResultadoAccionIaDto> ConfirmarActivarProductoAsync(string payloadJson, PermisosNavegacion permisos)
    {
        static ResultadoAccionIaDto Error(string mensaje) => new() { Exito = false, Estado = "ERROR", Mensaje = mensaje };

        var payload = JsonSerializer.Deserialize<DesactivacionProductoPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.Id <= 0) return Error("Datos de la activación inválidos.");
        var actual = (await LeerProductosAsync(deNuevo: true)).FirstOrDefault(p => p.Id == payload.Id);
        if (actual is null) return Error("El registro ya no existe en el catálogo de la empresa activa.");
        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta)) return Error("Tu usuario ya no tiene permiso para activar productos o servicios.");
        if (actual.Estado != "I") return Error($"'{actual.Descripcion}' ya estaba activo.");
        if (NormalizarNombreProducto(actual.Descripcion) != NormalizarNombreProducto(payload.Descripcion))
            return Error($"El registro cambió de nombre a '{actual.Descripcion}' después de generar la tarjeta. Vuelve a pedir la activación.");
        if (await BuscarDuplicadoAsync(actual.Descripcion, actual.Codigo, actual.EsServicio, actual.Id) is not null)
            return Error($"No se activó '{actual.Descripcion}': ya hay otro activo con el mismo nombre o código.");

        actual.Estado = "A";
        if (!await catalogoService.GuardarProductoAsync(actual))
            return Error("No se pudo activar el registro. Puede ser un servicio compartido o pertenecer a otra cuenta.");

        await sql.RegistrarBitacoraAsync($"Asistente IA: Registro activado '{actual.Descripcion}' (ID {actual.Id})", session.IdUser);
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"'{actual.Descripcion}' (código interno {actual.Id}) está activo otra vez, a ${actual.Precio ?? 0m:F2} sin IVA.",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private async Task<ResultadoEjecucionToolIa> ProponerEditarProductoAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (session.TipoUser != 1) return RespuestaSinPermiso("Solo un administrador puede modificar productos o servicios.");
        var (actual, respuesta) = await BuscarRegistroCatalogoAsync(args, "modificar", permisos);
        if (actual is null) return respuesta!;

        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return RespuestaSinPermiso($"Tu usuario no tiene permiso para modificar productos o servicios.");
        string[] editables = ["descripcion", "codigo", "categoria", "subcategoria", "precio", "ivaPorcentaje", "unidad", "factorConversion", "controlaInventario"];
        if (!editables.Any(campo => args.TryGetProperty(campo, out _)))
            return RespuestaFaltanDatos([$"¿Qué quieres cambiar y por cuál valor? El nombre, el precio, el IVA{(actual.EsServicio ? " o la categoría" : ", la categoría o la presentación")}."],
                $"**{actual.Descripcion.Trim()}**: ${actual.Precio ?? 0m:F2} sin IVA, IVA {await EtiquetaIvaActualAsync(actual)}, categoría {(string.IsNullOrWhiteSpace(actual.Grupo) ? "sin asignar" : actual.Grupo.Trim())}.");

        var cambios = new EdicionProductoPayload { Id = actual.Id, EsServicio = actual.EsServicio, NombreActual = actual.Descripcion };
        var campos = new List<CampoAccionIaDto>
        {
            new() { Etiqueta = actual.EsServicio ? "Servicio" : "Producto", Valor = actual.Descripcion },
            new() { Etiqueta = "Código interno", Valor = actual.Id.ToString(CultureInfo.InvariantCulture) }
        };
        static string Flecha(string antes, string despues) => $"{antes} → {despues}";

        var nuevaDescripcion = LeerTexto(args, "descripcion");
        if (nuevaDescripcion.Length > 0 && NormalizarNombreProducto(nuevaDescripcion) != NormalizarNombreProducto(actual.Descripcion))
        {
            var dup = await BuscarDuplicadoAsync(nuevaDescripcion, null, actual.EsServicio, actual.Id);
            if (dup is not null) return RespuestaError(dup);
            cambios.Descripcion = nuevaDescripcion;
            campos.Add(new() { Etiqueta = "Descripción", Valor = Flecha(actual.Descripcion, nuevaDescripcion.ToUpperInvariant()) });
        }

        var nuevoCodigo = LeerTexto(args, "codigo");
        if (nuevoCodigo.Length > 0 && !string.Equals(nuevoCodigo, actual.Codigo.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var dup = await BuscarDuplicadoAsync(string.Empty, nuevoCodigo, actual.EsServicio, actual.Id);
            if (dup is not null) return RespuestaError(dup);
            cambios.Codigo = nuevoCodigo;
            campos.Add(new() { Etiqueta = "Código", Valor = Flecha(string.IsNullOrWhiteSpace(actual.Codigo) ? "(sin código)" : actual.Codigo, nuevoCodigo) });
        }

        var catTexto = LeerTexto(args, "categoria");
        var subTexto = LeerTexto(args, "subcategoria");
        if (catTexto.Length > 0 || subTexto.Length > 0)
        {
            var (idGrupo, grupo, idSubgrupo, subgrupo, errorCat) =
                await ResolverCategoriaYSubcategoriaAsync(catTexto, subTexto, actual.EsServicio, asignarCategoriaPorDefecto: false);
            if (!string.IsNullOrWhiteSpace(errorCat)) return RespuestaError(errorCat);
            if (idGrupo != actual.IdGrupo || idSubgrupo != actual.IdSubgrupo)
            {
                cambios.CambiarCategoria = true;
                cambios.IdGrupo = idGrupo;
                cambios.IdSubgrupo = idSubgrupo;
                static string Cat(string g, string s) => string.IsNullOrWhiteSpace(g) ? "Sin categoría" : string.IsNullOrWhiteSpace(s) ? g : $"{g} / {s}";
                campos.Add(new() { Etiqueta = "Categoría", Valor = Flecha(Cat(actual.Grupo, actual.Subgrupo), Cat(grupo, subgrupo)) });
            }
        }

        var precio = LeerDecimal(args, "precio");
        if (precio is not null)
        {
            if (precio <= 0) return RespuestaError("El precio debe ser mayor a 0.");
            var nuevoPrecio = Math.Round(precio.Value, 2, MidpointRounding.AwayFromZero);
            if (nuevoPrecio != actual.Precio)
            {
                cambios.Precio = nuevoPrecio;
                campos.Add(new() { Etiqueta = "Precio unitario", Valor = Flecha($"${actual.Precio:F2}", $"${nuevoPrecio:F2} (sin IVA)") });
                if (actual.PrecioAutomatico)
                    campos.Add(new() { Etiqueta = "Precio automático", Valor = "Se desactiva (precio fijo)" });
            }
        }

        var iva = LeerDecimal(args, "ivaPorcentaje");
        if (iva is not null)
        {
            var (codImp, pctImp, etiqueta, errorIva) = await ResolverIvaAsync(Math.Max(0m, iva.Value));
            if (!string.IsNullOrWhiteSpace(errorIva)) return RespuestaError(errorIva);
            bool igual = (actual.CodigoImpuesto == "2" ? actual.PorcentajeImpuesto.Trim() : string.Empty) == pctImp;
            if (!igual)
            {
                cambios.CambiarIva = true;
                cambios.CodigoImpuesto = codImp;
                cambios.PorcentajeImpuesto = pctImp;
                campos.Add(new() { Etiqueta = "IVA", Valor = Flecha(await EtiquetaIvaActualAsync(actual), etiqueta) });
            }
        }

        var unidad = LeerTexto(args, "unidad").ToUpperInvariant();
        var factor = LeerDecimal(args, "factorConversion");
        var inventario = LeerBool(args, "controlaInventario");
        if (actual.EsServicio && (unidad.Length > 0 || factor is not null || inventario is not null))
            return RespuestaError("Los servicios no manejan unidad, presentación ni inventario.");

        if (unidad.Length > 0 && !string.Equals(unidad, actual.UnidadMedida, StringComparison.OrdinalIgnoreCase))
            cambios.UnidadMedida = unidad;
        if (factor is not null)
        {
            if (factor <= 0 || decimal.Round(factor.Value, 4) != factor.Value)
                return RespuestaError("La presentación (contenido por envase) debe ser mayor que cero y tener hasta cuatro decimales.");
            if (factor.Value != actual.FactorConversion)
                cambios.FactorConversion = factor.Value;
        }
        if (cambios.UnidadMedida is not null || cambios.FactorConversion is not null)
        {
            campos.Add(new()
            {
                Etiqueta = "Presentación",
                Valor = Flecha($"{actual.FactorConversion:0.####} {actual.UnidadMedida}",
                    $"{cambios.FactorConversion ?? actual.FactorConversion:0.####} {cambios.UnidadMedida ?? actual.UnidadMedida}")
            });
        }
        if (inventario is not null && inventario.Value != actual.Inventario)
        {
            cambios.ControlaInventario = inventario.Value;
            campos.Add(new() { Etiqueta = "Controla inventario", Valor = Flecha(actual.Inventario ? "Sí" : "No", inventario.Value ? "Sí" : "No") });
        }

        if (campos.Count <= 2)
            return RespuestaAviso("Esos datos son iguales a los que ya tiene: no hay nada que cambiar.");

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_editar_producto",
            Clave = $"producto:{actual.Id}",
            Titulo = actual.EsServicio ? "Confirmar cambios del servicio" : "Confirmar cambios del producto",
            Resumen = "Solo se modificarán los campos indicados; el resto se mantiene igual.",
            Campos = campos,
            PayloadJson = JsonSerializer.Serialize(cambios, JsonOptions),
            Estado = "PENDIENTE"
        };

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
        if (mod is not null) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));

        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó una tarjeta con los cambios. Pide al usuario que la revise y pulse 'Confirmar y guardar'. NO afirmes que ya se modificó.",
            cambios = campos.Skip(2).Select(c => $"{c.Etiqueta}: {c.Valor}")
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion,
            $"Preparé el cambio de **{actual.Descripcion.Trim()}**. Todavía no está guardado: revísalo y pulsa **Confirmar y guardar**.");
    }

    private async Task<ResultadoAccionIaDto> ConfirmarEditarProductoAsync(string payloadJson, PermisosNavegacion permisos)
    {
        var cambios = JsonSerializer.Deserialize<EdicionProductoPayload>(payloadJson, JsonOptions);
        if (cambios is null || cambios.Id <= 0)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos de la modificación inválidos." };

        // Recargar el registro actual de la empresa activa y aplicar solo los cambios.
        var dto = (await catalogoService.ObtenerProductosAsync()).FirstOrDefault(p => p.Id == cambios.Id);
        if (dto is null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "El registro ya no existe en el catálogo de la empresa activa." };

        var ruta = dto.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = $"Tu usuario ya no tiene permiso para modificar productos o servicios." };

        if (cambios.Descripcion is not null)
        {
            var dup = await BuscarDuplicadoAsync(cambios.Descripcion, null, dto.EsServicio, dto.Id);
            if (dup is not null) return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = dup };
            dto.Descripcion = cambios.Descripcion;
        }
        if (cambios.Codigo is not null) dto.Codigo = cambios.Codigo;
        if (cambios.CambiarCategoria)
        {
            dto.IdGrupo = cambios.IdGrupo;
            dto.IdSubgrupo = cambios.IdSubgrupo;
        }
        if (cambios.Precio is not null)
        {
            dto.Precio = cambios.Precio;
            dto.PrecioAutomatico = false;
            dto.PorcentajeGanancia = null;
        }
        if (cambios.CambiarIva)
        {
            dto.CodigoImpuesto = cambios.CodigoImpuesto ?? string.Empty;
            dto.PorcentajeImpuesto = cambios.PorcentajeImpuesto ?? string.Empty;
        }
        if (cambios.UnidadMedida is not null) dto.UnidadMedida = cambios.UnidadMedida;
        if (cambios.FactorConversion is not null) dto.FactorConversion = cambios.FactorConversion.Value;
        if (cambios.ControlaInventario is not null) dto.Inventario = cambios.ControlaInventario.Value;

        bool ok = await catalogoService.GuardarProductoAsync(dto);
        if (!ok)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "No se pudieron guardar los cambios en el catálogo de la empresa." };

        await sql.RegistrarBitacoraAsync($"Asistente IA: Registro modificado '{dto.Descripcion}' (ID {dto.Id})", session.IdUser);
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"'{dto.Descripcion}' (código interno {dto.Id}) se actualizó correctamente.",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private async Task<(int? IdGrupo, string Grupo, int? IdSubgrupo, string Subgrupo, string? Error)>
        ResolverCategoriaYSubcategoriaAsync(string catTexto, string subTexto, bool esServicio, bool asignarCategoriaPorDefecto = true)
    {
        var tareaCategorias = catalogoService.ObtenerCategoriasAsync();
        var subcategorias = await catalogoService.ObtenerSubcategoriasAsync();
        var categorias = await tareaCategorias;

        // "Farmacia / Fármacos" o "Farmacia > Fármacos" en un solo campo = categoría / subcategoría.
        if (string.IsNullOrWhiteSpace(subTexto))
        {
            var partes = catTexto.Split(['/', '>', '|'], 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length == 2)
            {
                catTexto = partes[0];
                subTexto = partes[1];
            }
        }

        var subNorm = AsistenteIaKnowledgeCatalog.Normalizar(subTexto);
        var catNorm = AsistenteIaKnowledgeCatalog.Normalizar(catTexto);

        bool EsDelTipo(CatalogoOperativoDto c) => esServicio ? c.Tipo == "S" : c.Tipo != "S";

        // Coincidencia exacta primero (ignorando tildes/mayúsculas) y luego parcial,
        // para que "Fármacos" no termine en "Farmacología".
        static CatalogoOperativoDto? Buscar(IEnumerable<CatalogoOperativoDto> lista, string norm)
        {
            var items = lista.ToList();
            return items.FirstOrDefault(x => AsistenteIaKnowledgeCatalog.Normalizar(x.Descripcion) == norm)
                ?? items.FirstOrDefault(x => AsistenteIaKnowledgeCatalog.Normalizar(x.Descripcion).Contains(norm, StringComparison.Ordinal));
        }

        // Si la "categoría" indicada no existe como categoría pero sí como subcategoría
        // (ej. "Fármacos"), tratarla como subcategoría y deducir su categoría padre.
        if (!string.IsNullOrWhiteSpace(catNorm) && string.IsNullOrWhiteSpace(subNorm) &&
            Buscar(categorias.Where(EsDelTipo), catNorm) is null)
        {
            var comoSub = Buscar(subcategorias.Where(s => categorias.Any(c => c.Id == s.IdGrupo && EsDelTipo(c))), catNorm);
            if (comoSub is not null)
            {
                subTexto = catTexto;
                subNorm = catNorm;
                catTexto = string.Empty;
                catNorm = string.Empty;
            }
        }

        // Validar regla de subcategorías protegidas en Procedimientos (solo bienes)
        if (!string.IsNullOrWhiteSpace(subNorm))
        {
            bool esProtegidaBien = SubcategoriasProtegidasBienes.Any(p => subNorm.Contains(p, StringComparison.Ordinal) || p.Contains(subNorm, StringComparison.Ordinal));
            if (esServicio && esProtegidaBien)
            {
                return (null, string.Empty, null, string.Empty,
                    $"La subcategoría '{subTexto}' corresponde a un Bien (producto con inventario), no a un Servicio. Usa la opción de crear producto.");
            }
        }

        CatalogoOperativoDto? catElegida = null;
        CatalogoOperativoDto? subElegida = null;

        if (!string.IsNullOrWhiteSpace(catNorm))
        {
            catElegida = Buscar(categorias.Where(EsDelTipo), catNorm);

            if (catElegida is null && !esServicio && catNorm.Contains("procedimiento", StringComparison.Ordinal))
            {
                catElegida = categorias.FirstOrDefault(c =>
                    AsistenteIaKnowledgeCatalog.Normalizar(c.Descripcion).Contains("procedimiento", StringComparison.Ordinal));
            }
        }

        if (!string.IsNullOrWhiteSpace(subNorm))
        {
            var candidatas = subcategorias.Where(s =>
                AsistenteIaKnowledgeCatalog.Normalizar(s.Descripcion).Contains(subNorm, StringComparison.Ordinal)).ToList();

            if (catElegida is not null)
                subElegida = Buscar(candidatas.Where(s => s.IdGrupo == catElegida.Id), subNorm);
            candidatas = candidatas
                .OrderBy(s => AsistenteIaKnowledgeCatalog.Normalizar(s.Descripcion) == subNorm ? 0 : 1)
                .ToList();

            subElegida ??= candidatas.FirstOrDefault(s =>
            {
                var catPadre = categorias.FirstOrDefault(c => c.Id == s.IdGrupo);
                if (catPadre is null) return false;
                if (!esServicio && SubcategoriasProtegidasBienes.Any(p => AsistenteIaKnowledgeCatalog.Normalizar(s.Descripcion).Contains(p, StringComparison.Ordinal)))
                    return true;
                return esServicio ? catPadre.Tipo == "S" : catPadre.Tipo != "S";
            });

            if (subElegida is not null && catElegida is null)
            {
                catElegida = categorias.FirstOrDefault(c => c.Id == subElegida.IdGrupo);
            }
        }

        if (!string.IsNullOrWhiteSpace(subNorm) && subElegida is null)
        {
            var disponibles = subcategorias
                .Where(sc => catElegida is not null
                    ? sc.IdGrupo == catElegida.Id
                    : categorias.Any(c => c.Id == sc.IdGrupo && EsDelTipo(c)))
                .Select(sc => catElegida is not null ? sc.Descripcion : $"{sc.Grupo} / {sc.Descripcion}")
                .Take(20)
                .ToList();
            return (null, string.Empty, null, string.Empty,
                $"No existe la subcategoría '{subTexto}'" + (catElegida is not null ? $" en la categoría '{catElegida.Descripcion}'." : ".") +
                (disponibles.Count > 0 ? $" Subcategorías disponibles: {string.Join(", ", disponibles)}. Pregunta al usuario cuál usar." : string.Empty));
        }

        if (catElegida is null && string.IsNullOrWhiteSpace(catNorm) && asignarCategoriaPorDefecto)
        {
            catElegida = categorias.FirstOrDefault(c => esServicio ? c.Tipo == "S" : c.Tipo != "S");
        }

        // Categoría pedida que no existe: no guardar "Sin categoría" en silencio.
        if (catElegida is null && !string.IsNullOrWhiteSpace(catNorm))
        {
            var disponibles = categorias
                .Where(c => esServicio ? c.Tipo == "S" : c.Tipo != "S")
                .Select(c => c.Descripcion)
                .Take(20)
                .ToList();
            return (null, string.Empty, null, string.Empty,
                $"No existe la categoría '{catTexto}' para {(esServicio ? "servicios" : "productos")}." +
                (disponibles.Count > 0
                    ? $" Categorías disponibles: {string.Join(", ", disponibles)}. Pregunta al usuario cuál usar."
                    : " La empresa no tiene categorías configuradas para este tipo."));
        }

        // Validar con las mismas reglas que aplica EFactCatalogService.GuardarProductoAsync,
        // para que la tarjeta nunca muestre una categoría/subcategoría que luego se descarte.
        if (catElegida is not null && subElegida is not null && subElegida.IdGrupo != catElegida.Id)
        {
            var disponibles = subcategorias.Where(s => s.IdGrupo == catElegida.Id).Select(s => s.Descripcion).Take(15).ToList();
            return (null, string.Empty, null, string.Empty,
                $"La subcategoría '{subElegida.Descripcion}' no pertenece a la categoría '{catElegida.Descripcion}'." +
                (disponibles.Count > 0 ? $" Subcategorías válidas: {string.Join(", ", disponibles)}." : string.Empty));
        }

        if (!esServicio && catElegida is not null && catElegida.Tipo == "S" &&
            !(subElegida is not null && EsSubcategoriaProtegidaBien(subElegida.Descripcion)))
        {
            return (null, string.Empty, null, string.Empty,
                $"La categoría '{catElegida.Descripcion}' es de Servicios. Como producto (Bien) solo se permiten sus subcategorías Vacunación, Desparasitación y Antiparasitario externo.");
        }

        return (catElegida?.Id, catElegida?.Descripcion ?? string.Empty, subElegida?.Id, subElegida?.Descripcion ?? string.Empty, null);
    }

    private static bool EsSubcategoriaProtegidaBien(string? descripcion)
    {
        var norm = AsistenteIaKnowledgeCatalog.Normalizar(descripcion);
        return SubcategoriasProtegidasBienes.Any(p => string.Equals(norm, p, StringComparison.Ordinal));
    }

    /// <summary>
    /// Resuelve la tarifa de IVA igual que la pantalla de Productos: PRODUCTO.Porcentajeimpuesto es
    /// una clave foránea a PORCENTAJEIVA.Codigo (código SRI), no el porcentaje en sí.
    /// </summary>
    private async Task<(string CodigoImpuesto, string PorcentajeImpuesto, string Etiqueta, string? Error)> ResolverIvaAsync(decimal ivaPct)
    {
        if (ivaPct <= 0m)
            return (string.Empty, string.Empty, "0%", null);

        var tarifas = await catalogoService.ObtenerTarifasIvaAsync();
        var match = tarifas.FirstOrDefault(t => ValorTarifa(t.Valor) == ivaPct);
        if (match is not null && !string.IsNullOrWhiteSpace(match.Codigo))
        {
            var pct = ivaPct.ToString("0.##", CultureInfo.InvariantCulture);
            return ("2", match.Codigo.Trim(), $"{pct}%", null);
        }

        var disponibles = tarifas
            .Select(t => ValorTarifa(t.Valor))
            .Where(v => v is > 0m)
            .Distinct()
            .Select(v => v!.Value.ToString("0.##", CultureInfo.InvariantCulture) + "%")
            .ToList();
        return (string.Empty, string.Empty, string.Empty,
            $"No existe una tarifa de IVA del {ivaPct:0.##}% configurada." +
            (disponibles.Count > 0 ? $" Tarifas disponibles: 0%, {string.Join(", ", disponibles)}." : string.Empty));
    }

    private static decimal? ValorTarifa(string? valor)
    {
        var limpio = (valor ?? string.Empty).Replace("%", string.Empty).Replace(',', '.').Trim();
        return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    // =========================================================================
    // FASE 1 — SOLO LECTURA
    // =========================================================================

    private Task<ResultadoEjecucionToolIa> EjecutarBuscarModuloAsync(JsonElement args, PermisosNavegacion permisos)
    {
        const int maxPantallas = 4, maxConFrecuentes = 2, maxBotones = 3;
        var (consulta, pregunta) = (LeerTexto(args, "consulta"), LeerTexto(args, "pregunta"));
        // Lo que escribió el usuario encuentra mejor la pregunta; lo que envía la IA son dos o tres palabras.
        var frecuentes = PreguntasFrecuentes.Parecidas($"{pregunta} {consulta}");
        var (modulos, sinAcceso) = knowledgeCatalog.BuscarModulos(consulta, pregunta, permisos, frecuentes.Count > 0 ? maxConFrecuentes : maxPantallas);
        var suyas = frecuentes.Select(p => knowledgeCatalog.ObtenerPorRutaPermitida(p.Ruta, permisos)).OfType<ModuloSistemaIaItem>();

        var payload = JsonSerializer.Serialize(new
        {
            encontrado = modulos.Count > 0 || frecuentes.Count > 0,
            mensaje = sinAcceso is not null && frecuentes.Count == 0 ? $"Eso se hace en la pantalla {sinAcceso.Nombre}, que este usuario no tiene. Dilo así y que la pida al administrador."
                : modulos.Count == 0 && frecuentes.Count == 0 ? "No hay ninguna pantalla para eso. Di que no tienes esa información; no inventes dónde está." : null,
            preguntasFrecuentes = frecuentes.Count == 0 ? null : frecuentes.Select(p => new
            {
                p.Pregunta,
                p.Respuesta,
                TambienEnElChat = p.EnElChat,
                Acceso = p.Ruta is not null && !knowledgeCatalog.PermiteRuta(permisos, p.Ruta) ? "Este usuario no tiene esa pantalla: dile que la pida al administrador." : null
            }),
            pantallas = modulos.Count == 0 ? null : modulos.Select(m => new { m.Nombre, m.Categoria, m.Ruta, m.Descripcion, m.ComoUsarlo })
        }, JsonExpediente);

        return Task.FromResult(new ResultadoEjecucionToolIa(payload,
            suyas.Concat(modulos).DistinctBy(m => m.Ruta).Take(maxBotones).Select(m => AsistenteIaKnowledgeCatalog.CrearEnlace(m)).ToList()));
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarBuscarPacienteOTutorAsync(JsonElement args, PermisosNavegacion permisos)
    {
        bool permitido = PuedeBuscarPacientes(permisos);

        if (!permitido)
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar pacientes o tutores.");

        var texto = LeerTexto(args, "texto");
        if (string.IsNullOrWhiteSpace(texto))
            return await ListarPacientesAsync(Math.Clamp(LeerInt(args, "pagina") ?? 1, 1, 100_000), LeerTexto(args, "especie"), permisos);

        var coincidencias = await admisionService.BuscarMascotasAsync(texto);
        var pacientes = coincidencias.Take(10).Select(m => new PacienteHallado(m.MasNhcl, m.MasFolioEmpresa, m.MasNombre, m.EspecieDescripcion,
            m.RazaDescripcion, m.EdadCalculada, m.ClienteNombre, m.ClienteCedula, m.ClienteTelefono)).ToList();
        int total = coincidencias.Count;
        List<ClienteDto> tutores = [];
        if (pacientes.Count < 5)
        {
            var tareaTutores = admisionService.BuscarClientesAsync(texto);
            var tareaPadron = pacientes.Count == 0 ? ObtenerPadronPacientesAsync() : Task.FromResult(new List<PacientePadronRow>());
            await Task.WhenAll(tareaTutores, tareaPadron);
            tutores = (await tareaTutores).Take(5).ToList();
            // La búsqueda anterior no encuentra "Sandra Ipiales" si el tutor está como "Ipiales Sandra".
            var padron = await tareaPadron;
            var porPalabras = BuscarEnPadron(padron, texto);
            if (porPalabras.Count == 0 && tutores.Count > 0)
                porPalabras = padron.Where(p => tutores.Any(t => MismoTexto(t.NombreCompleto, p.Tutor))).ToList();
            if (porPalabras.Count > 0)
            {
                pacientes = porPalabras.Take(10).Select(p => new PacienteHallado(p.Id, p.Folio, p.Mascota, p.Especie, null, null, p.Tutor, null, null)).ToList();
                total = porPalabras.Count;
            }
        }
        if (pacientes.Count == 0 && tutores.Count == 0)
            return await SugerirPacientesAsync(texto, permisos);

        bool puedeHistorial = knowledgeCatalog.PermiteRuta(permisos, "consulta/historial");
        bool puedeFicha = knowledgeCatalog.PermiteRuta(permisos, "consulta/fichamedica");
        var enlaces = !puedeHistorial && !puedeFicha ? EnlaceClientes(permisos) : pacientes.Take(MaxEnlacesPacientes).Select(p => new EnlaceNavegacionIaDto
        {
            Titulo = p.Mascota.Trim(),
            NombreModulo = "Expediente clínico",
            Ruta = puedeHistorial ? $"/consulta/historial/{p.Id}" : $"/consulta/fichamedica/paciente/{p.Id}",
            Descripcion = $"Tutor: {p.Tutor}",
            Detalle = string.Join(" · ", new[] { p.Especie, p.Folio > 0 ? $"NHCL {p.Folio}" : null }.Where(x => !string.IsNullOrWhiteSpace(x))),
            Icono = "bi-journal-medical"
        }).ToList();
        if (enlaces.Count == 0) enlaces = EnlaceClientes(permisos);

        var payload = JsonSerializer.Serialize(new
        {
            nota = pacientes.Count > 0 && enlaces.Count > 0
                ? "La interfaz ya muestra un botón por cada paciente para abrir su expediente. No escribas URLs ni enlaces."
                : null,
            totalPacientes = total >= 100 ? "100 o más" : total.ToString(CultureInfo.InvariantCulture),
            aclaracion = total > pacientes.Count
                ? "Se muestran los 10 pacientes registrados más recientemente. Para llegar a uno anterior, busca por nombre más exacto, tutor, cédula o NHCL."
                : pacientes.Count == 0 ? "El tutor está registrado, pero sin mascotas activas a su nombre." : null,
            pacientes = pacientes.Select(p => new
            {
                nhcl = p.Folio > 0 ? p.Folio : (long?)null,
                mascota = p.Mascota,
                especie = p.Especie,
                raza = p.Raza,
                edad = p.Edad,
                tutor = p.Tutor,
                cedulaTutor = p.Cedula,
                telefonoTutor = p.Telefono
            }),
            tutores = tutores.Count == 0 ? null : tutores.Select(t => new
            {
                nombre = t.NombreCompleto,
                documento = t.PaCedula,
                movil = t.PaMovil,
                email = t.PaEmail
            })
        }, JsonExpediente);

        return new ResultadoEjecucionToolIa(payload, enlaces);
    }

    private sealed record PacienteHallado(int Id, long Folio, string Mascota, string? Especie, string? Raza, string? Edad, string Tutor, string? Cedula, string? Telefono);

    /// <summary>Busca la orden en la sucursal pedida (la activa por defecto). Si no la encuentra, devuelve el motivo.</summary>
    private async Task<(AsistenteIaExpedienteService.OrdenEncontrada? Orden, string Error)> ResolverOrdenAsync(JsonElement args, int numeroOrden)
    {
        var sucursal = ResolverSucursal(LeerTexto(args, "sucursal"), await ObtenerSucursalesPermitidasAsync());
        if (sucursal.Error is not null) return (null, sucursal.Error);
        // El mismo número puede existir en varias sucursales: nunca se elige una distinta a la pedida en silencio.
        var encontradas = await expedienteService.BuscarOrdenAsync(numeroOrden);
        var enSucursal = encontradas.Where(o => sucursal.Id is null || o.IdSucursal == sucursal.Id).ToList();
        if (enSucursal.Count == 0)
            return (null, encontradas.Count > 0
                ? $"La orden {numeroOrden} no existe en {sucursal.Nombre}, pero sí en: {string.Join(", ", encontradas.Select(o => o.Sucursal).Distinct())}. Díselo al usuario y pregúntale si quiere ver esa; si acepta, repite la consulta con esa sucursal."
                : $"No existe la orden {numeroOrden} en {(session.EsAdministrador ? "ninguna de las sucursales a las que tiene acceso" : $"la sucursal {session.LocalidadDescripcion}, donde está trabajando el usuario; solo los administradores consultan otras sucursales")}.");
        if (enSucursal.Select(o => o.IdSucursal).Distinct().Count() > 1)
            return (null, $"Hay órdenes con el número {numeroOrden} en varias sucursales: {string.Join(", ", enSucursal.Select(o => o.Sucursal).Distinct())}. Pregunta al usuario de cuál se trata.");
        return enSucursal[0].Nhcl > 0 ? (enSucursal[0], string.Empty) : (null, $"La orden {numeroOrden} no tiene un paciente asociado.");
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarBorradorAltaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        bool puedeEpicrisis = knowledgeCatalog.PermiteRuta(permisos, "hospitalizacion/epicrisis");
        if (!puedeEpicrisis && !TieneAlgunPermiso(permisos, "consulta/historial", "consulta/fichamedica"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para preparar indicaciones de alta ni epicrisis.");
        if (LeerInt(args, "numeroOrden") is not (> 0 and var numeroOrden))
            return RespuestaError("Indica el número de la orden. Si no lo conoces, búscalo con buscar_ordenes.");

        var (orden, error) = await ResolverOrdenAsync(args, numeroOrden);
        if (orden is null) return RespuestaError(error);

        var tipo = LeerTexto(args, "tipo") == "epicrisis" ? "epicrisis" : "indicaciones_tutor";
        var alta = await expedienteService.ObtenerParaAltaAsync(orden.IdOrden, orden.Nhcl);
        List<EnlaceNavegacionIaDto> enlaces = puedeEpicrisis
            ? [new EnlaceNavegacionIaDto
              {
                  Titulo = $"Epicrisis de {alta.Paciente}",
                  NombreModulo = "Epicrisis",
                  Ruta = $"/hospitalizacion/epicrisis/{orden.IdOrden}/{orden.Nhcl}",
                  Detalle = string.Join(" · ", new[] { alta.Especie, $"Orden {numeroOrden}" }.Where(t => !string.IsNullOrWhiteSpace(t))),
                  Icono = "bi-file-earmark-medical"
              }]
            : [];
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            tipoDeBorrador = tipo,
            orden = numeroOrden,
            sucursal = orden.Sucursal,
            registrado = alta.Datos
        }, JsonExpediente), enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarResumirHistorialAsync(JsonElement args, PermisosNavegacion permisos)
    {
        bool puedeHistorial = knowledgeCatalog.PermiteRuta(permisos, "consulta/historial");
        if (!puedeHistorial && !knowledgeCatalog.PermiteRuta(permisos, "consulta/fichamedica"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar el historial clínico de los pacientes.");

        int nhcl = 0;
        int? idOrden = null;
        if (LeerInt(args, "numeroOrden") is > 0 and var numeroOrden)
        {
            // La orden manda: si el modelo envió además un paciente, se usa el real de la orden.
            var (orden, error) = await ResolverOrdenAsync(args, numeroOrden);
            if (orden is null) return RespuestaError(error);
            (idOrden, nhcl) = (orden.IdOrden, orden.Nhcl);
        }
        else if (LeerTexto(args, "paciente").Length == 0 && LeerInt(args, "nhcl") is > 0 and var folioNhcl)
        {
            // Consultas guardadas cuando la herramienta pedía el NHCL.
            nhcl = await folios.ResolverIdAsync("NHCL", folioNhcl);
            if (nhcl <= 0) return RespuestaError($"No existe un paciente con NHCL {folioNhcl} en la empresa activa.");
        }
        else
        {
            // Lo busca el servidor: cuando la IA elegía el NHCL llegó a resumir el expediente de otra mascota.
            var (paciente, pregunta) = await ResolverPacienteTramiteAsync(args, "¿De qué mascota quieres ver el historial?", permisos, soloLectura: true);
            if (paciente is null) return RespuestaFaltanDatos([pregunta!], enlaces: EnlaceClientes(permisos), faltaElegir: true);
            nhcl = paciente.Id;
        }

        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var desde) || !LeerFecha(LeerTexto(args, "fechaFin"), out var hasta))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");
        if (hasta < desde) (desde, hasta) = (hasta, desde);

        var expediente = await expedienteService.ObtenerAsync(nhcl, idOrden, desde, hasta);
        if (expediente is not { } exp)
            return RespuestaError("No se encontró ese paciente en la empresa activa.");

        var enlace = new EnlaceNavegacionIaDto
        {
            Titulo = exp.Nombre,
            NombreModulo = "Expediente clínico",
            Ruta = puedeHistorial ? $"/consulta/historial/{nhcl}" : $"/consulta/fichamedica/paciente/{nhcl}",
            Detalle = string.Join(" · ", new[] { exp.Especie, exp.Folio is > 0 ? $"NHCL {exp.Folio}" : null }.Where(t => !string.IsNullOrWhiteSpace(t))),
            Icono = "bi-journal-medical"
        };
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(exp.Datos, JsonExpediente), [enlace]);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarCatalogoAsync(
        JsonElement args,
        int idEmpresa,
        PermisosNavegacion permisos,
        CancellationToken cancellationToken)
    {
        bool permitido = PuedeVerCatalogo(permisos);

        if (!permitido)
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar el catálogo de productos, servicios o inventario.");

        var texto = LeerTexto(args, "texto");
        var tipoRaw = LeerTexto(args, "tipo").Trim().ToUpperInvariant();
        string tipoFiltro = tipoRaw is "B" or "S" ? tipoRaw : "TODOS";
        bool soloConStock = LeerBool(args, "soloConStock") == true;
        if (soloConStock) tipoFiltro = "B";

        var tareaProductos = LeerProductosAsync(deNuevo: true);
        var tareaConsultas = tipoFiltro != "B" ? catalogoService.ObtenerConsultasDefaultAsync() : Task.FromResult(new List<ServicioCompartidoDto>());
        var tareaTarifas = catalogoService.ObtenerTarifasIvaAsync();
        var tareaStock = ObtenerStockAsync(idEmpresa, cancellationToken);
        await Task.WhenAll(tareaProductos, tareaConsultas, tareaTarifas, tareaStock);
        var stock = await tareaStock;
        var tarifas = (await tareaTarifas).GroupBy(t => t.Codigo.Trim()).ToDictionary(g => g.Key, g => ValorTarifa(g.First().Valor));
        // El catálogo guarda el código del SRI (4 = 15 %), no el porcentaje: la IA lo leía como 4 % o como 0 %.
        decimal TasaIva(string? codigoImpuesto, string? porcentaje, decimal sinDato) =>
            string.IsNullOrWhiteSpace(porcentaje) ? sinDato
            : codigoImpuesto?.Trim() is not (null or "" or "2") ? 0m
            : tarifas.GetValueOrDefault(porcentaje.Trim()) ?? ValorTarifa(porcentaje) ?? 0m;

        // Con un nombre concreto se muestran también los que están en 0: "no hay resultados" parecía que no existían.
        var delTipo = (await tareaProductos)
            .Where(p => p.Estado == "A")
            .Where(p => tipoFiltro == "TODOS" || (tipoFiltro == "S" ? p.EsServicio : !p.EsServicio))
            .Where(p => !soloConStock || TokenizarFiltro(texto).Count > 0 || stock.GetValueOrDefault(p.Id).Sucursal > 0)
            .ToList();

        // Varias alternativas separadas por coma/punto y coma/barra: coincide si cumple cualquiera
        // (dentro de cada alternativa deben estar todas sus palabras).
        var alternativas = texto
            .Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => (Texto: t, Palabras: TokenizarFiltro(t)))
            .Where(t => t.Palabras.Count > 0)
            .ToList();
        static string TextoCatalogo(string? nombre, string? codigo, string? grupo, string? subgrupo) =>
            AsistenteIaKnowledgeCatalog.Normalizar($"{nombre} {codigo} {grupo} {subgrupo}");
        static bool Tiene(string combinado, List<string> palabras) => palabras.All(t => combinado.Contains(t, StringComparison.Ordinal));

        // Primero lo que hay en la sucursal, luego lo que empieza por lo buscado.
        List<CatalogoOperativoDto> Ordenar(IEnumerable<CatalogoOperativoDto> items, string buscado)
        {
            var inicio = AsistenteIaKnowledgeCatalog.Normalizar(buscado);
            return items.OrderByDescending(p => stock.GetValueOrDefault(p.Id).Sucursal > 0)
                .ThenByDescending(p => inicio.Length > 0 && AsistenteIaKnowledgeCatalog.Normalizar(p.Descripcion).StartsWith(inicio, StringComparison.Ordinal))
                .ThenBy(p => p.Descripcion).ToList();
        }

        // Pocos resultados y el total: con 40 la IA llegó a presentar la lista como si fuera todo el catálogo.
        List<CatalogoOperativoDto> mostrados;
        List<ServicioCompartidoDto> consultas = await tareaConsultas;
        List<string> sinCoincidencias = [];
        bool soloParecidos = false;
        int totalParecidos = 0;
        List<CatalogoOperativoDto> desactivados = [];
        int totalCoincidencias;
        if (alternativas.Count == 0)
        {
            totalCoincidencias = delTipo.Count;
            mostrados = Ordenar(delTipo, string.Empty).Take(soloConStock ? 12 : 6).ToList();
            consultas = tipoFiltro == "S" ? consultas.Take(6).ToList() : [];
        }
        else
        {
            var conTexto = delTipo.Select(p => (Item: p, Combinado: TextoCatalogo(p.Descripcion, p.Codigo, p.Grupo, p.Subgrupo))).ToList();
            var porAlternativa = alternativas.Select(a => (a.Texto, Items: Ordenar(conTexto.Where(x => Tiene(x.Combinado, a.Palabras)).Select(x => x.Item), a.Texto))).ToList();
            consultas = consultas.Where(c => alternativas.Any(a => Tiene(TextoCatalogo(c.Nombre, c.CodigoPrincipal, c.Grupo, c.Subgrupo), a.Palabras))).Take(10).ToList();
            totalCoincidencias = porAlternativa.SelectMany(a => a.Items).DistinctBy(p => p.Id).Count();
            mostrados = porAlternativa.SelectMany(a => a.Items.Take(alternativas.Count > 1 ? 5 : 12)).DistinctBy(p => p.Id).ToList();
            if (alternativas.Count > 1 && consultas.Count == 0)
                sinCoincidencias = porAlternativa.Where(a => a.Items.Count == 0).Select(a => a.Texto).ToList();
            if (totalCoincidencias == 0 && consultas.Count == 0)
            {
                // No hay "amoxicilina con ácido clavulánico", pero sí amoxicilina sola.
                var raices = alternativas.Select(a => RaizPrincipal(a.Palabras)).Where(r => r.Length > 0).ToList();
                // Primero los más parecidos, por si lo escribió mal: "gasa esteril preua".
                var parecidos = Ordenar(delTipo, string.Empty).Select(p => (Item: p, Puntos: alternativas.Max(a => ParecidoProducto(a.Texto, p.Descripcion))))
                    .Where(x => x.Puntos >= ProductoParecido).OrderByDescending(x => Math.Round(x.Puntos, 1)).Select(x => x.Item).ToList();
                parecidos = parecidos.Concat(Ordenar(delTipo.Where(p => TokenizarFiltro(p.Descripcion).Any(w => raices.Any(r => w.StartsWith(r, StringComparison.Ordinal)))), string.Empty))
                    .DistinctBy(p => p.Id).ToList();
                totalParecidos = parecidos.Count;
                mostrados = parecidos.Take(5).ToList();
                soloParecidos = mostrados.Count > 0;
                if (soloParecidos) sinCoincidencias = alternativas.Select(a => a.Texto).ToList();
            }
            // Uno desactivado parecía no existir, y se ofrecía crearlo de nuevo.
            var inactivos = (await tareaProductos).Where(p => p.Estado == "I" && (tipoFiltro == "TODOS" || (tipoFiltro == "S") == p.EsServicio)).ToList();
            foreach (var (nombre, items) in porAlternativa)
            {
                var exacto = NormalizarNombreProducto(nombre);
                if (items.Any(p => NormalizarNombreProducto(p.Descripcion) == exacto)) continue;
                bool hayActivo = items.Count > 0 || delTipo.Any(p => ParecidoProducto(nombre, p.Descripcion) >= MismoProducto);
                int antes = desactivados.Count;
                desactivados.AddRange(inactivos.Select(p => (Item: p, Puntos: ParecidoProducto(nombre, p.Descripcion)))
                    .Where(x => NormalizarNombreProducto(x.Item.Descripcion) == exacto || string.Equals(x.Item.Codigo.Trim(), nombre, StringComparison.OrdinalIgnoreCase) || (!hayActivo && x.Puntos >= MismoProducto))
                    .OrderByDescending(x => x.Puntos).Take(3).Select(x => x.Item));
                if (desactivados.Count > antes) sinCoincidencias.Remove(nombre); // Sí está registrado.
            }
            desactivados = desactivados.DistinctBy(p => p.Id).ToList();
        }

        var resultados = new List<object>();
        foreach (var c in consultas)
        {
            var (precio, tasa) = (c.Precio ?? 0m, TasaIva(c.CodigoImpuesto, c.PorcentajeImpuesto, sinDato: 15m));
            resultados.Add(new
            {
                codigo = c.CodigoPrincipal,
                descripcion = c.Nombre,
                tipo = "Servicio (Consulta)",
                precio = PrecioEscrito(precio, tasa),
                categoria = c.Grupo ?? "Servicios",
                subcategoria = c.Subgrupo ?? "Consultas"
            });
        }
        foreach (var p in mostrados)
        {
            var (precio, tasa) = (p.Precio ?? 0m, TasaIva(p.CodigoImpuesto, p.PorcentajeImpuesto, sinDato: 0m));
            var existencia = stock.GetValueOrDefault(p.Id);
            bool llevaStock = !p.EsServicio && p.Inventario;
            resultados.Add(new
            {
                codigo = string.IsNullOrWhiteSpace(p.Codigo) ? p.Id.ToString(CultureInfo.InvariantCulture) : p.Codigo,
                descripcion = p.Descripcion,
                tipo = p.EsServicio ? "Servicio" : "Producto / Bien",
                precio = PrecioEscrito(precio, tasa),
                categoria = p.Grupo,
                subcategoria = p.Subgrupo,
                stockSucursalActual = llevaStock ? $"{existencia.Sucursal:0.##} {p.UnidadMedida}".Trim() : p.EsServicio ? null : "No controla inventario",
                stockTotalEmpresa = llevaStock ? $"{existencia.Total:0.##} {p.UnidadMedida}".Trim() : null
            });
        }

        var enlaces = new List<EnlaceNavegacionIaDto>();
        void AgregarSiPermitido(string ruta)
        {
            if (enlaces.Count >= 2) return;
            var mod = knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos);
            if (mod is not null && enlaces.All(e => e.Ruta != mod.Ruta))
                enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));
        }

        if (consultas.Count > 0 || tipoFiltro == "S")
            AgregarSiPermitido("administracion/servicios");
        if (mostrados.Any(b => !b.EsServicio) || tipoFiltro == "B")
        {
            AgregarSiPermitido("contabilidad/inventarios");
            AgregarSiPermitido("administracion/productos");
            AgregarSiPermitido("farmacia");
        }
        if (enlaces.Count == 0)
        {
            AgregarSiPermitido("administracion/servicios");
            AgregarSiPermitido("administracion/productos");
            AgregarSiPermitido("contabilidad/inventarios");
        }

        // Si solo pregunta por ese producto, la respuesta va tal cual, sin pasar por la IA.
        string? textoDirecto = null;
        if (alternativas.Count == 1 && totalCoincidencias == 0 && consultas.Count == 0 && (desactivados.Count > 0 || mostrados.Count > 0))
        {
            string Opcion(CatalogoOperativoDto p)
            {
                var (precio, tasa) = (p.Precio ?? 0m, TasaIva(p.CodigoImpuesto, p.PorcentajeImpuesto, sinDato: 0m));
                var existencia = !p.EsServicio && p.Inventario ? $", stock {stock.GetValueOrDefault(p.Id).Sucursal:0.##} {p.UnidadMedida}".TrimEnd() : string.Empty;
                return $"**{p.Descripcion.Trim()}**: {PrecioEscrito(precio, tasa, breve: true)}{existencia}";
            }
            var partes = desactivados.Select(p => TextoDesactivado(p, ofrecer: desactivados.Count == 1)).ToList();
            if (mostrados.Count > 0)
                partes.Add(ConOpciones(desactivados.Count > 0 ? "Activos hay estos parecidos:" : $"No hay ninguno llamado «{alternativas[0].Texto}». ¿Es alguno de estos?", mostrados.Select(Opcion),
                    totalParecidos > mostrados.Count ? $"Son {mostrados.Count} de {totalParecidos} parecidos: escribe otra palabra del nombre para afinar." : null));
            if (desactivados.Count > 1 && session.TipoUser == 1) partes.Add("Si quieres activar alguno, dime cuál.");
            textoDirecto = string.Join("\n\n", partes);
        }

        int total = totalCoincidencias + consultas.Count;
        var payload = JsonSerializer.Serialize(new
        {
            sucursalActiva = session.LocalidadDescripcion,
            nota = "El precio ya viene escrito con su IVA: cópialo tal cual. El stock es el disponible en la sucursal activa.",
            totalResultados = total,
            mostrados = resultados.Count,
            aviso = total > resultados.Count
                ? $"Son {resultados.Count} de {total}. Muéstralos como ejemplos, di el total y ofrece buscar por nombre o abrir la pantalla con el botón de abajo. No los presentes como la lista completa."
                : null,
            registradosPorCategoria = alternativas.Count == 0 && !soloConStock
                ? delTipo.GroupBy(p => string.IsNullOrWhiteSpace(p.Grupo) ? "Sin categoría" : p.Grupo.Trim()).OrderByDescending(g => g.Count()).Take(10).ToDictionary(g => g.Key, g => g.Count())
                : null,
            conStockEnLaSucursal = alternativas.Count == 0 && tipoFiltro != "S" ? delTipo.Count(p => !p.EsServicio && stock.GetValueOrDefault(p.Id).Sucursal > 0) : (int?)null,
            noEstanEnElCatalogo = sinCoincidencias.Count > 0 ? sinCoincidencias : null,
            // A "¿tenemos amoxicilina con clavulánico?" contestó solo que no, habiendo amoxicilina sola.
            avisoFaltantes = sinCoincidencias.Count > 0 && resultados.Count > 0
                ? "Lo de noEstanEnElCatalogo no está registrado con ese nombre: dilo así, no como agotado. "
                    + (soloParecidos ? "Los items solo tienen un nombre parecido: pregunta si es alguno de ellos, con su precio y stock, sin decir que son lo mismo."
                        : "Menciona también lo que sí hay en items, con su stock.") : null,
            desactivados = desactivados.Count > 0 ? desactivados.Select(p => new { codigo = p.Id, descripcion = p.Descripcion, precio = PrecioEscrito(p.Precio ?? 0m, TasaIva(p.CodigoImpuesto, p.PorcentajeImpuesto, sinDato: 0m)) }) : null,
            avisoDesactivados = desactivados.Count > 0
                ? "Los de desactivados SÍ están registrados, pero no están activos. Dilo así: no digas que no existen ni ofrezcas crearlos. Pregunta si quiere activarlos: un administrador lo hace con `proponer_activar_producto`. Los de items son otros productos." : null,
            items = resultados
        }, JsonExpediente);

        return new ResultadoEjecucionToolIa(payload, enlaces, TextoSiSoloPreguntaPorEl: textoDirecto);
    }

    /// <summary>Stock disponible (sin lo reservado) en la sucursal activa y en toda la empresa, solo de lo que tiene existencias.</summary>
    private async Task<Dictionary<int, (decimal Sucursal, decimal Total)>> ObtenerStockAsync(int idEmpresa, CancellationToken cancellationToken)
    {
        int? idSucursal = session.Localidad > 0
            ? await sql.QueryFirstOrDefaultAsync<int?>(
                "SELECT idSucursal FROM dbo.vt_localidades WHERE loc_id = @Loc AND idEmpresa = @Empresa",
                new { Loc = session.Localidad, Empresa = idEmpresa })
            : null;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var existencias = await db.EContaxInventarioExistencias.AsNoTracking()
            .Where(e => e.IdEmpresa == idEmpresa && e.StockActual > 0)
            .Select(e => new { e.CodigoProducto, e.IdSucursal, Disponible = e.StockActual - e.StockReservado })
            .ToListAsync(cancellationToken);
        return existencias.GroupBy(e => e.CodigoProducto).ToDictionary(g => g.Key, g =>
        {
            decimal total = g.Sum(x => Math.Max(0m, x.Disponible));
            decimal sucursal = idSucursal is > 0 ? g.Where(x => x.IdSucursal == idSucursal.Value).Sum(x => Math.Max(0m, x.Disponible)) : total;
            return (Math.Round(sucursal, 2), Math.Round(total, 2));
        });
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarCitasAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!TieneAlgunPermiso(permisos, "admision/citas", "programacion/clinica"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar la agenda de citas.");

        var hoyClinica = DateTime.UtcNow.AddHours(-5).Date;
        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var fechaInicio) || !LeerFecha(LeerTexto(args, "fechaFin"), out var fechaFin))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");

        const int citasPorPagina = 10;
        var paciente = LeerTexto(args, "paciente");
        int pagina = Math.Clamp(LeerInt(args, "pagina") ?? 1, 1, 100_000);
        bool sinFechas = fechaInicio is null && fechaFin is null;
        bool todoElHistorial = sinFechas && (paciente.Length > 0 || LeerBool(args, "todoElHistorial") == true);
        var desde = todoElHistorial ? new DateTime(1900, 1, 1) : fechaInicio ?? fechaFin ?? hoyClinica;
        var hasta = todoElHistorial ? new DateTime(2100, 1, 1) : fechaFin ?? desde;
        if (hasta < desde) (desde, hasta) = (hasta, desde);

        var sucursales = await ObtenerSucursalesPermitidasAsync();
        var sucursal = ResolverSucursal(LeerTexto(args, "sucursal"), sucursales);
        if (sucursal.Error is not null) return RespuestaError(sucursal.Error);
        var citas = await admisionService.ObtenerCitasPorFechaAsync(desde, hasta, idMedico: 0, idLocalidad: sucursal.Id);

        var pedidas = citas.Where(c => paciente.Length == 0 || ContieneTexto(c.CiNombreMas, paciente)
            || ContieneTexto(c.CiNombre, paciente) || ContieneTexto(c.NombreMedico, paciente)).ToList();
        var filtradas = pedidas.Where(c => c.CiEstado != "I").ToList(); // El servicio ya las devuelve por fecha y hora.
        // Un médico o un auxiliar solo ve las suyas: "no hay citas en la sucursal" podía ser falso.
        bool soloPropias = !await admisionService.PuedeVerAgendaCompletaAsync();
        if (LeerTexto(args, "ordenarPor") == "mas_recientes") filtradas.Reverse();

        var items = filtradas
            .Skip((pagina - 1) * citasPorPagina)
            .Take(citasPorPagina)
            .Select(c => new
            {
                numeroCita = c.CiFolioEmpresa,
                fecha = c.CiFecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hora = c.CiHora,
                mascota = c.CiNombreMas,
                nhcl = c.CiNhclFolio,
                tutor = c.CiNombre,
                sucursal = sucursal.Id is null ? sucursales.FirstOrDefault(s => s.Id == c.CiLocalidad)?.Nombre : null,
                medico = c.NombreMedico,
                especialidad = c.Especialidad,
                modalidad = FormatearModalidad(c.CiModalidad),
                estado = FormatearEstadoCita(c.CiEstadoCita),
                observacion = c.CiObservacion
            })
            .ToList();

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var modCitas = knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos);
        if (modCitas is not null)
            enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(modCitas));

        var payload = JsonSerializer.Serialize(new
        {
            fechaInicio = todoElHistorial ? "todo el historial" : desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            fechaFin = todoElHistorial ? "todo el historial" : hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            sucursal = sucursal.Nombre,
            alcance = soloPropias ? "SOLO la agenda de este usuario: su rol no ve las citas de otros médicos. Dilo y no afirmes nada sobre toda la sucursal." : null,
            nota = "No incluye citas anuladas; revisa el estado de cada una."
                + (filtradas.Count > items.Count ? $" Son {items.Count} de {filtradas.Count}: muéstralas, di el total y que el resto se ve en la Agenda (botón de abajo) o pidiendo la página siguiente." : string.Empty),
            totalCitas = filtradas.Count,
            pagina,
            mostradas = items.Count,
            hayMas = filtradas.Count > pagina * citasPorPagina,
            citas = items
        }, JsonOptions);
        // Con un nombre, que no aparezca puede ser que esté mal escrito: eso lo atiende la IA.
        if (filtradas.Count > 0 || paciente.Length > 0) return new ResultadoEjecucionToolIa(payload, enlaces);

        string cuando = todoElHistorial ? "registradas" : desde != hasta ? $"del {FechaLarga(desde)} al {FechaLarga(hasta)}"
            : desde == hoyClinica ? "para hoy" : $"para el {FechaLarga(desde)}";
        string donde = sucursal.Id is null ? "ninguna sucursal" : sucursal.Nombre;
        string canceladas = pedidas.Count switch { 0 => string.Empty, 1 => " Hay una cancelada.", _ => $" Hay {pedidas.Count} canceladas." };
        return new ResultadoEjecucionToolIa(payload, enlaces, null, soloPropias
            ? $"No tienes citas {cuando} en {donde}.{canceladas} Con tu rol solo puedo ver tu propia agenda, no la de otros médicos."
            : $"No hay citas {cuando} en {donde}.{canceladas}", EsAviso: true);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarOrdenesAsync(
        JsonElement args,
        int idEmpresa,
        PermisosNavegacion permisos)
    {
        bool permitido = PuedeVerOrdenes(permisos);

        if (!permitido)
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar órdenes de atención.");

        var filtro = LeerTexto(args, "filtro").TrimStart('#');
        var sucursales = await ObtenerSucursalesPermitidasAsync();
        var sucursalPedida = LeerTexto(args, "sucursal");
        // La IA a veces escribe la sucursal en el filtro de mascota o tutor y la búsqueda quedaba vacía.
        if (sucursalPedida.Length == 0 && filtro.Length > 0 &&
            (filtro.Equals("todas", StringComparison.OrdinalIgnoreCase) || MismoTexto(filtro, session.LocalidadDescripcion) ||
             sucursales.Any(s => MismoTexto(s.Nombre, filtro))))
            (sucursalPedida, filtro) = (filtro, string.Empty);

        var alcance = ResolverSucursal(sucursalPedida, sucursales);
        if (alcance.Error is not null) return RespuestaError(alcance.Error);

        // Mismas fuentes y reglas que la pantalla Recepción de órdenes, para que las cantidades coincidan.
        // La lista del día solo admite la sucursal de la sesión o todas; en otra sucursal bastan las dos colas.
        var delDia = alcance.Id is null || alcance.Id == session.Localidad
            ? await admisionService.ObtenerOrdenesDelDiaAsync(DateTime.UtcNow.AddHours(-5).Date, todasSucursales: alcance.Id is null)
            : [];
        var cola = await hospitalizacionService.ObtenerColaHospitalizacionAsync(null, alcance.Id);
        var pendientes = await kardexService.ObtenerOrdenesPendientesAtencionAsync(null, alcance.Id);
        bool soloPropias = session.TipoUser == 2 && !session.EsAdministrador;
        if (soloPropias)
        {
            delDia = delDia.Where(o => o.IdMedico == session.IdUser || o.EsProcedimiento).ToList();
            pendientes = pendientes.Where(o => o.IdMedico == session.IdUser).ToList();
        }
        var ids = delDia.Select(o => o.IdOrden).Concat(cola.Select(o => o.OrdenAtencionId))
            .Concat(pendientes.Select(o => o.OrdenAtencionId)).Distinct().ToList();
        var clasificador = new ClasificadorEtapasOrden(delDia, cola, pendientes,
            await hospitalizacionService.ObtenerTiemposEtapasOrdenesAsync(ids));
        var foliosOrden = ids.Count == 0 ? [] : (await sql.QueryAsync<FolioOrdenRow>("""
            SELECT ordenAten_id AS IdOrden, CAST(ISNULL(NULLIF(ordenAten_folioEmpresa, 0), ordenAten_id) AS bigint) AS Folio,
                (SELECT CAST(NULLIF(p.mas_folioEmpresa, 0) AS bigint) FROM dbo.vt_pacientes p WHERE p.mas_nhcl = ordenAten_nhcl) AS NhclFolio
            FROM dbo.vt_ordenAtencion
            WHERE ordenAten_id IN (SELECT CAST(value AS int) FROM STRING_SPLIT(@Ids, ','))
            """, new { Ids = string.Join(',', ids) })).ToDictionary(f => f.IdOrden);

        var porEstado = EtapasActivas
            .Select(e => (e.Titulo, Ordenes: clasificador.FiltrarPorEtapa(e.Clave)))
            .Where(e => e.Ordenes.Count > 0)
            .ToList();
        var activas = porEstado.SelectMany(e => e.Ordenes.Select(o => (e.Titulo, Orden: o))).ToList();
        var coincidentes = filtro.Length == 0 ? activas : activas.Where(a =>
            ContieneTexto(a.Orden.Mascota, filtro) || ContieneTexto(a.Orden.Propietario, filtro) ||
            ContieneTexto(a.Orden.Medico, filtro) || ContieneTexto(a.Orden.Turno, filtro) || ContieneTexto(a.Titulo, filtro) ||
            foliosOrden.GetValueOrDefault(a.Orden.IdOrden)?.Folio.ToString(CultureInfo.InvariantCulture) == filtro).ToList();
        // Una orden puede estar en dos etapas a la vez: se cuenta una vez, en la más avanzada.
        coincidentes = coincidentes.GroupBy(a => a.Orden.IdOrden).Select(g => g.Last()).ToList();

        var enlaces = EnlacesOrdenes(permisos);
        const int maxMostradas = 8;
        int total = activas.Select(a => a.Orden.IdOrden).Distinct().Count();
        var payload = JsonSerializer.Serialize(new
        {
            sucursal = alcance.Nombre,
            alcance = soloPropias ? "El rol médico ve sus órdenes, los procedimientos y la cola de hospitalización y cirugía." : null,
            totalOrdenesActivas = total,
            cantidadPorEstado = porEstado.ToDictionary(e => e.Titulo, e => e.Ordenes.Count),
            notaCantidades = activas.Count > total ? "Una orden puede estar en dos estados a la vez: por eso la suma pasa del total. Si das las cantidades, dilo." : null,
            filtro = filtro.Length > 0 ? filtro : null,
            coincidenConElFiltro = filtro.Length > 0 ? coincidentes.Count : (int?)null,
            nota = filtro.Length > 0 && coincidentes.Count == 0
                ? "Ninguna orden activa coincide con el filtro, pero eso NO significa que no haya órdenes activas ni que la orden no exista: si es un número de orden, usa resumir_historial_paciente con numeroOrden."
                : coincidentes.Count > maxMostradas ? $"Son las {maxMostradas} más recientes de {coincidentes.Count}. Muestra máximo 5, di el total y que el resto se ve en Recepción de órdenes (botón de abajo) o filtrando por estado." : null,
            mostradas = Math.Min(coincidentes.Count, maxMostradas),
            ordenes = coincidentes.OrderByDescending(a => a.Orden.IdOrden).Take(maxMostradas).Select(a => new
            {
                orden = foliosOrden.GetValueOrDefault(a.Orden.IdOrden)?.Folio,
                estado = a.Titulo,
                fecha = a.Orden.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hora = a.Orden.Hora,
                mascota = a.Orden.Mascota,
                nhcl = foliosOrden.GetValueOrDefault(a.Orden.IdOrden)?.NhclFolio,
                tutor = a.Orden.Propietario,
                medico = a.Orden.Medico,
                especialidad = a.Orden.Especialidad
            })
        }, JsonExpediente);

        string donde = alcance.Id is null ? "todas las sucursales" : alcance.Nombre;
        return new ResultadoEjecucionToolIa(payload, enlaces, TextoSiSoloPreguntaPorEl: filtro.Length > 0 ? null
            : total switch { 0 => $"No hay órdenes activas en {donde}.", 1 => $"Hay una orden activa en {donde}.", _ => $"Hay {total} órdenes activas en {donde}." }
                + (soloPropias ? " Cuento las tuyas, los procedimientos y la cola de hospitalización y cirugía." : string.Empty));
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarBuscarOrdenesAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!PuedeVerOrdenes(permisos))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para consultar órdenes de atención.");

        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var desde) || !LeerFecha(LeerTexto(args, "fechaFin"), out var hasta))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");

        var alcance = LeerTexto(args, "alcance") is "registradas_por_mi" or "atendidas_por_mi" ? LeerTexto(args, "alcance") : "todas";
        bool masAntiguas = LeerTexto(args, "ordenarPor") == "mas_antiguas";
        var paciente = LeerTexto(args, "paciente");
        // Misma restricción que consultar_ordenes_activas: un médico solo ve en listas sus propias órdenes.
        bool soloPropias = session.TipoUser == 2 && !session.EsAdministrador;
        var sucursal = ResolverSucursal(LeerTexto(args, "sucursal"), await ObtenerSucursalesPermitidasAsync());
        if (sucursal.Error is not null) return RespuestaError(sucursal.Error);
        var sentido = masAntiguas ? "ASC" : "DESC";
        int limite = Math.Clamp(LeerInt(args, "limite") ?? 5, 1, 20);
        int pagina = Math.Clamp(LeerInt(args, "pagina") ?? 1, 1, 100_000);

        var filas = (await sql.QueryAsync<OrdenHistoricaRow>($"""
            SELECT COUNT(*) OVER () AS Total,
                CAST(ISNULL(NULLIF(o.ordenAten_folioEmpresa, 0), o.ordenAten_id) AS bigint) AS Folio,
                o.ordenAten_fecha AS Fecha, RTRIM(ISNULL(o.ordenAten_hora, '')) AS Hora, CAST(NULLIF(p.mas_folioEmpresa, 0) AS bigint) AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Mascota, RTRIM(ISNULL(o.ordenAten_nombre, '')) AS Tutor,
                RTRIM(ISNULL(m.user_nombre, '')) AS Medico, RTRIM(ISNULL(r.user_nombre, '')) AS RegistradaPor,
                RTRIM(ISNULL(s.loc_descripcion, '')) AS Sucursal, o.ordenAten_estado AS Estado, RTRIM(ISNULL(o.ordenAten_etapa, '')) AS Etapa
            FROM dbo.vt_ordenAtencion o
            LEFT JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_usuarios m ON m.user_numero = o.ordenAten_idMedico
            LEFT JOIN dbo.vt_usuarios r ON r.user_numero = o.ordenAten_IdUsuario
            LEFT JOIN dbo.vt_localidades s ON s.loc_id = o.ordenAten_idlocalidad
            WHERE o.ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes})
              AND (@Sucursal IS NULL OR o.ordenAten_idlocalidad = @Sucursal)
              AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
              AND (@SoloAbiertas = 0 OR ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E', 'P'))
              AND (@Alcance <> 'registradas_por_mi' OR o.ordenAten_IdUsuario = @UsuarioEmpresa)
              AND (@Alcance <> 'atendidas_por_mi' OR o.ordenAten_idMedico = @UsuarioEmpresa)
              AND (@SoloPropias = 0 OR o.ordenAten_idMedico = @UsuarioEmpresa OR o.ordenAten_IdUsuario = @UsuarioEmpresa
                   OR ISNULL(o.ordenAten_esProcedimiento, 0) = 1)
              AND (@Desde IS NULL OR o.ordenAten_fecha >= @Desde)
              AND (@Hasta IS NULL OR o.ordenAten_fecha < DATEADD(day, 1, @Hasta))
              AND (@Paciente = '' OR p.mas_nombre COLLATE Latin1_General_CI_AI LIKE '%' + @Paciente + '%'
                   OR o.ordenAten_nombre COLLATE Latin1_General_CI_AI LIKE '%' + @Paciente + '%')
            ORDER BY o.ordenAten_fecha {sentido}, o.ordenAten_id {sentido}
            OFFSET @Saltar ROWS FETCH NEXT @Limite ROWS ONLY
            """, new
        {
            Limite = limite,
            Saltar = (pagina - 1) * limite,
            SoloAbiertas = LeerBool(args, "soloAbiertas") == true ? 1 : 0,
            UsuarioEmpresa = session.IdUser,
            Sucursal = sucursal.Id,
            Alcance = alcance,
            SoloPropias = soloPropias ? 1 : 0,
            Desde = desde,
            Hasta = hasta,
            Paciente = paciente
        })).ToList();

        var payload = JsonSerializer.Serialize(new
        {
            alcance = soloPropias ? $"{alcance} (el rol médico solo ve sus propias órdenes y los procedimientos)" : alcance,
            paciente = paciente.Length > 0 ? paciente : "todos",
            orden = masAntiguas ? "de la más antigua a la más reciente" : "de la más reciente a la más antigua",
            sucursalConsultada = sucursal.Nombre,
            nota = "No incluye órdenes anuladas." + (session.EsAdministrador && sucursal.Id is not null
                ? " Los totales son solo de esta sucursal; para toda la empresa, repite con sucursal 'todas'." : string.Empty),
            pagina,
            // Sin filas en una página posterior no se conoce el total: no debe leerse como "cero órdenes".
            totalEncontradas = filas.Count > 0 ? filas[0].Total : pagina > 1 ? (int?)null : 0,
            hayMas = filas.Count > 0 && filas[0].Total > pagina * limite,
            mostradas = filas.Count,
            ordenes = filas.Select(f => new
            {
                orden = f.Folio,
                fecha = f.Fecha?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hora = f.Hora,
                mascota = f.Mascota,
                nhcl = f.Nhcl,
                tutor = f.Tutor,
                medico = f.Medico,
                registradaPor = f.RegistradaPor,
                sucursal = f.Sucursal,
                estado = FormatearEstadoOrden(f.Estado),
                etapa = f.Etapa
            })
        }, JsonExpediente);

        return new ResultadoEjecucionToolIa(payload, EnlacesOrdenes(permisos));
    }

    /// <summary>Un solo botón: con los dos no se sabía cuál abrir.</summary>
    private List<EnlaceNavegacionIaDto> EnlacesOrdenes(PermisosNavegacion permisos) => new[] { "admision/ordenes", "kardex/ordenes" }
        .Select(ruta => knowledgeCatalog.ObtenerPorRutaPermitida(ruta, permisos))
        .OfType<ModuloSistemaIaItem>().Take(1).Select(m => AsistenteIaKnowledgeCatalog.CrearEnlace(m)).ToList();

    // Títulos de las pestañas de Recepción de órdenes. "Finalizado" no cuenta como activa.
    private static readonly (string Clave, string Titulo)[] EtapasActivas =
    [
        ("ESPERA", "En espera"), ("TRIAJE", "En triaje"), ("ESPERA_CONSULTA", "En espera de consulta"), ("CONSULTA", "En consulta"),
        ("QUIROFANO_PENDIENTE", "Para cirugía"), ("PRE_CIRUGIA", "Pre-cirugía"), ("CIRUGIA", "En cirugía"), ("RECUPERACION", "En recuperación"),
        ("HOSP_PENDIENTE", "Para hospitalización"), ("HOSPITALIZACION", "En hospitalización 24h"), ("PRE_ALTA", "Pre-alta / Alta")
    ];

    private static bool ContieneTexto(string? valor, string buscado) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(
        valor ?? string.Empty, buscado, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static bool MismoTexto(string? a, string? b) => string.Compare(
        a?.Trim(), b?.Trim(), CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;

    /// <summary>Sucursales que un administrador puede consultar. Vacía para los demás roles.</summary>
    private async Task<List<SucursalRow>> ObtenerSucursalesPermitidasAsync() => !session.EsAdministrador ? [] :
        (await sql.QueryAsync<SucursalRow>($"""
            SELECT s.loc_id AS Id, RTRIM(ISNULL(s.loc_descripcion, '')) AS Nombre
            FROM dbo.vt_localidades s
            WHERE s.loc_id IN ({AlcanceEmpresaClinica.Localidades})
            ORDER BY s.loc_descripcion
            """, new { UsuarioEmpresa = session.IdUser })).ToList();

    /// <summary>
    /// Solo los administradores consultan otras sucursales (Id null = todas). El resto queda limitado
    /// a la sucursal en la que está trabajando, sin importar lo que pida la IA.
    /// </summary>
    private (int? Id, string Nombre, string? Error) ResolverSucursal(string pedida, List<SucursalRow> sucursales)
    {
        bool pideTodas = pedida.Equals("todas", StringComparison.OrdinalIgnoreCase);
        if (!session.EsAdministrador)
        {
            if (session.Localidad <= 0) return (-1, string.Empty, "No hay una sucursal activa en la sesión.");
            return pedida.Length == 0 || MismoTexto(pedida, session.LocalidadDescripcion)
                ? (session.Localidad, session.LocalidadDescripcion, null)
                : (-1, string.Empty, $"Solo los administradores pueden consultar otras sucursales. El usuario puede consultar únicamente {session.LocalidadDescripcion}, donde está trabajando.");
        }

        if (pideTodas || (pedida.Length == 0 && session.Localidad <= 0))
            return (null, "Todas las sucursales", null);
        if (pedida.Length == 0 || MismoTexto(pedida, session.LocalidadDescripcion))
            return session.Localidad > 0 ? (session.Localidad, session.LocalidadDescripcion, null) : (null, "Todas las sucursales", null);

        var coincidencias = sucursales.Where(s => MismoTexto(s.Nombre, pedida)).ToList();
        if (coincidencias.Count == 0) coincidencias = sucursales.Where(s => ContieneTexto(s.Nombre, pedida)).ToList();
        return coincidencias.Count == 1
            ? (coincidencias[0].Id, coincidencias[0].Nombre, null)
            : (-1, string.Empty, $"No se identificó la sucursal '{pedida}'. Disponibles: {string.Join(", ", sucursales.Select(s => s.Nombre))}.");
    }

    private bool TieneAlgunPermiso(PermisosNavegacion permisos, params string[] rutas) =>
        rutas.Any(r => knowledgeCatalog.PermiteRuta(permisos, r));

    // Las usan también las respuestas a "¿qué puedes hacer?", para no ofrecer lo que luego se niega.
    internal bool PuedeBuscarPacientes(PermisosNavegacion permisos) => TieneAlgunPermiso(permisos,
        "admision/clientes-pacientes", "admision/ordenes", "admision/citas",
        "consulta/fichamedica", "consulta/historial", "consulta/imprimir-fichas", "kardex/ordenes");

    internal bool PuedeVerOrdenes(PermisosNavegacion permisos) => TieneAlgunPermiso(permisos,
        "admision/ordenes", "kardex/ordenes", "admision/triaje",
        "consulta/fichamedica", "hospitalizacion/ficha", "facturacion/proformas");

    internal bool PuedeVerCatalogo(PermisosNavegacion permisos) => TieneAlgunPermiso(permisos,
        "administracion/productos", "administracion/servicios", "administracion/catalogos-operativos",
        "contabilidad/inventarios", "farmacia", "facturacion/nueva", "facturacion/proformas",
        "consulta/recetario", "consulta/fichamedica", "admision/ordenes");

    private ResultadoEjecucionToolIa RespuestaError(string mensaje) =>
        new(JsonSerializer.Serialize(new { error = true, mensaje }, JsonOptions), []);

    /// <summary>
    /// Por qué no se puede, tal cual al usuario. Redactado por la IA tardaba más y a veces cambiaba el motivo: sin médicos
    /// visibles para ese rol, sugería probar otro horario.
    /// </summary>
    private static ResultadoEjecucionToolIa RespuestaAviso(string mensaje, List<EnlaceNavegacionIaDto>? enlaces = null) =>
        new(JsonSerializer.Serialize(new { error = true, mensaje }, JsonOptions), enlaces ?? [], null, mensaje, EsAviso: true);

    private ResultadoEjecucionToolIa RespuestaSinPermiso(string mensaje) =>
        new(JsonSerializer.Serialize(new { permitido = false, mensaje }, JsonOptions), [], null, mensaje + (mensaje.StartsWith("Solo un administrador", StringComparison.Ordinal) ? " Si lo necesitas, pídeselo a uno." : " Si lo necesitas, pídele el acceso al administrador."), EsAviso: true);

    private static string LeerTexto(JsonElement root, string propiedad) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(propiedad, out var el)
            ? el.ValueKind switch
            {
                JsonValueKind.String => (el.GetString() ?? string.Empty).Trim(),
                JsonValueKind.Number => el.GetRawText(),
                _ => string.Empty
            }
            : string.Empty;

    private static int? LeerInt(JsonElement root, string propiedad)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(propiedad, out var el))
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var val)) return val;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var parsed)) return parsed;
        return null;
    }

    private static decimal? LeerDecimal(JsonElement root, string propiedad)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(propiedad, out var el))
            return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var val)) return val;
        if (el.ValueKind == JsonValueKind.String && decimal.TryParse(el.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        return null;
    }

    private static bool? LeerBool(JsonElement root, string propiedad)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(propiedad, out var el))
            return null;
        if (el.ValueKind is JsonValueKind.True) return true;
        if (el.ValueKind is JsonValueKind.False) return false;
        if (el.ValueKind == JsonValueKind.String && bool.TryParse(el.GetString(), out var parsed)) return parsed;
        return null;
    }

    private static DateTime? ParsearFecha(string texto) =>
        DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt.Date
            : null;

    private static bool LeerFecha(string texto, out DateTime? fecha)
    {
        fecha = null;
        if (texto.Length == 0) return true;
        if (!DateTime.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var valor) || valor.Year < 1900)
            return false;
        fecha = valor;
        return true;
    }

    private static DateTime? ParsearFechaHora(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        string[] formatos =
        [
            "yyyy-MM-dd HH:mm",
            "yyyy-MM-ddTHH:mm",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss"
        ];
        if (DateTime.TryParseExact(texto.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
            return exact;
        if (DateTime.TryParse(texto.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return parsed;
        return null;
    }

    private static readonly HashSet<string> PalabrasGenericas = ["examen", "examenes", "prueba", "pruebas", "cirugia", "cirugias", "operacion", "consulta", "consultas",
        "producto", "productos", "servicio", "servicios", "medicamento", "medicamentos", "medicina", "medicinas", "farmaco", "farmacos", "pastilla", "pastillas", "tableta", "tabletas", "jarabe", "inyeccion", "inyectable"];

    /// <summary>Comienzo de la primera palabra, que nombra el producto («collares isabelinos» → «collar»). Vacío si no dice nada por sí sola.</summary>
    private static string RaizPrincipal(List<string> palabras)
    {
        const int minimo = 6;
        return palabras.Count == 0 || palabras[0].Length < minimo || PalabrasGenericas.Contains(palabras[0]) ? string.Empty
            : palabras[0][..Math.Max(minimo, palabras[0].Length - 2)];
    }

    private static List<string> TokenizarFiltro(string? texto)
    {
        var norm = AsistenteIaKnowledgeCatalog.Normalizar(texto);
        if (string.IsNullOrWhiteSpace(norm)) return [];
        return norm.Split([' ', ',', ';', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static string FormatearModalidad(string? modalidad) => (modalidad ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "ONLINE" => "En línea",
        "DOMICILIO" => "A domicilio",
        _ => "Presencial"
    };

    private static string FormatearEstadoCita(string? estado) => (estado ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "C" => "Confirmada",
        "A" => "Atendida",
        "X" => "Cancelada",
        _ => "Agendada"
    };

    private static string FormatearEstadoOrden(string? estado) => (estado ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "T" => "Terminada",
        "P" => "Pre-alta",
        "E" => "En atención",
        "I" => "Anulada",
        _ => "Activa / En espera"
    };

    private sealed class OrdenHistoricaRow
    {
        public int Total { get; set; }
        public long Folio { get; set; }
        public DateTime? Fecha { get; set; }
        public string? Hora { get; set; }
        public long? Nhcl { get; set; }
        public string? Mascota { get; set; }
        public string? Tutor { get; set; }
        public string? Medico { get; set; }
        public string? RegistradaPor { get; set; }
        public string? Sucursal { get; set; }
        public string? Estado { get; set; }
        public string? Etapa { get; set; }
    }

    private sealed class FolioOrdenRow
    {
        public long? NhclFolio { get; set; }
        public int IdOrden { get; set; }
        public long Folio { get; set; }
    }

    private sealed class SucursalRow
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    private sealed class PacienteCitaRow
    {
        public bool Fallecido { get; set; }
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public string Origen { get; set; } = "M";
        public string Tutor { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
    }

    private sealed class PropuestaProductoPayload
    {
        public string Descripcion { get; set; } = string.Empty;
        public string? Codigo { get; set; }
        public int? IdGrupo { get; set; }
        public string? Grupo { get; set; }
        public int? IdSubgrupo { get; set; }
        public string? Subgrupo { get; set; }
        public decimal Precio { get; set; }
        public string? CodigoImpuesto { get; set; }
        public string? PorcentajeImpuesto { get; set; }
        public bool ControlaInventario { get; set; } = true;
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal FactorConversion { get; set; } = 1m;
        public decimal? CostoPromedio { get; set; }
        public decimal? PorcentajeGanancia { get; set; }
        public bool PrecioAutomatico { get; set; }
    }

    private sealed class PropuestaServicioPayload
    {
        public string Descripcion { get; set; } = string.Empty;
        public string? Codigo { get; set; }
        public int? IdGrupo { get; set; }
        public string? Grupo { get; set; }
        public int? IdSubgrupo { get; set; }
        public string? Subgrupo { get; set; }
        public decimal Precio { get; set; }
        public string? CodigoImpuesto { get; set; }
        public string? PorcentajeImpuesto { get; set; }
    }

    private sealed class DesactivacionProductoPayload
    {
        public int Id { get; set; }
        public string Descripcion { get; set; } = string.Empty;
    }

    private sealed class EdicionProductoPayload
    {
        public int Id { get; set; }
        public bool EsServicio { get; set; }
        public string NombreActual { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string? Codigo { get; set; }
        public bool CambiarCategoria { get; set; }
        public int? IdGrupo { get; set; }
        public int? IdSubgrupo { get; set; }
        public decimal? Precio { get; set; }
        public bool CambiarIva { get; set; }
        public string? CodigoImpuesto { get; set; }
        public string? PorcentajeImpuesto { get; set; }
        public string? UnidadMedida { get; set; }
        public decimal? FactorConversion { get; set; }
        public bool? ControlaInventario { get; set; }
    }

    /// <summary>"Ninguno", "no", "sin anestesiólogo", "no hace falta"… Solo mira la primera palabra: "Noemí" sí es un nombre.</summary>
    internal static bool EsNinguno(string texto) =>
        PalabrasNombre(texto).FirstOrDefault() is "ninguno" or "ninguna" or "ningun" or "no" or "nadie" or "sin" or "nada" or "tampoco";

    private static string NombrePersona(SelectorClinicoDto p) =>
        p.Descripcion.Replace(" (Médico)", string.Empty).Replace(" (Auxiliar)", string.Empty).Trim();

    private static string ListaPersonas(IEnumerable<SelectorClinicoDto> personas) =>
        string.Join(", ", personas.Select(p => p.Descripcion));

    private static List<SelectorClinicoDto> BuscarPersona(IEnumerable<SelectorClinicoDto> personas, string nombre) =>
        CoincidenPorNombre(personas.ToList(), NombrePersona, nombre);

    /// <summary>Junta horas seguidas de 30 min en rangos: "08:00 a 10:30, 14:00".</summary>
    private static string ResumirHoras(List<string> horas)
    {
        var tiempos = horas.Select(h => TimeSpan.Parse(h, CultureInfo.InvariantCulture)).OrderBy(h => h).ToList();
        var partes = new List<string>();
        for (int i = 0; i < tiempos.Count; i++)
        {
            int j = i;
            while (j + 1 < tiempos.Count && tiempos[j + 1] - tiempos[j] == TimeSpan.FromMinutes(30)) j++;
            string H(TimeSpan t) => t.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
            partes.Add(j == i ? H(tiempos[i]) : $"{H(tiempos[i])} a {H(tiempos[j])}");
            i = j;
        }
        return string.Join(", ", partes);
    }

    /// <summary>
    /// Horas en que puede terminar una cirugía que empieza en <paramref name="inicio"/>: mismo cálculo que Programación
    /// clínica (turnos libres seguidos y, si el turno acaba sin conflicto, hasta 4 h extra).
    /// </summary>
    private static List<string> HorasFinCirugia(List<SlotHorarioMedicoDto> slots, string inicio)
    {
        var fines = new List<string>();
        int idx = slots.FindIndex(s => s.Hora == inicio && s.Disponible);
        if (idx < 0) return fines;
        var paso = TimeSpan.FromMinutes(30);
        if (slots.Count >= 2 && TimeSpan.TryParse(slots[0].Hora, out var t0) && TimeSpan.TryParse(slots[1].Hora, out var t1) && t1 > t0) paso = t1 - t0;
        TimeSpan? ultimaFin = null;
        bool conflicto = false;
        for (int i = idx; i < slots.Count; i++)
        {
            if (!slots[i].Disponible || !TimeSpan.TryParse(slots[i].Hora, out var hi)) { conflicto = true; break; }
            if (i > idx && TimeSpan.TryParse(slots[i - 1].Hora, out var prev) && hi - prev != paso) break;
            ultimaFin = hi + paso;
            fines.Add($"{(int)ultimaFin.Value.TotalHours:D2}:{ultimaFin.Value.Minutes:D2}");
        }
        if (!conflicto && ultimaFin.HasValue)
        {
            var maxDia = new TimeSpan(23, 59, 0);
            for (var extra = ultimaFin.Value + paso; extra <= ultimaFin.Value + TimeSpan.FromHours(4) && extra <= maxDia; extra += paso)
                fines.Add($"{(int)extra.TotalHours:D2}:{extra.Minutes:D2}");
        }
        return fines;
    }

    /// <summary>Igual que la pantalla: libre a la hora de inicio y sin turnos ocupados hasta el fin.</summary>
    private static bool LibreEnRango(List<SlotHorarioMedicoDto> slots, TimeSpan inicio, TimeSpan fin) =>
        slots.Any(s => s.Disponible && TimeSpan.TryParse(s.Hora, out var h) && h == inicio)
        && !slots.Any(s => !s.Disponible && TimeSpan.TryParse(s.Hora, out var h) && h >= inicio && h < fin);

    /// <summary>Preguntas de un paso de la cirugía, con lo que ya se sabe arriba para que el usuario lo vaya comprobando.</summary>
    private static ResultadoEjecucionToolIa PreguntarPasoCirugia(int paso, string reunido, List<string> preguntas,
        List<EnlaceNavegacionIaDto>? enlaces = null, bool faltaElegir = false) =>
        RespuestaFaltanDatos(preguntas, $"**Cirugía · paso {paso} de 4**{(reunido.Length > 0 ? $"\n{reunido}" : string.Empty)}", enlaces, faltaElegir);

    private async Task<ResultadoEjecucionToolIa> ProponerProgramarCirugiaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "programacion/clinica"))
            return RespuestaSinPermiso("Tu usuario no tiene permiso para programar cirugías (Programación clínica).");
        int loc = session.Localidad;
        if (loc <= 0) return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        var ahora = DateTime.UtcNow.AddHours(-5);

        // Paso 1: paciente, cirugía y fecha.
        var tareaPaciente = ResolverPacienteTramiteAsync(args, "¿Para qué mascota es la cirugía?", permisos);
        var tareaCatalogo = gestionService.BuscarProcedimientosAsync(string.Empty);
        var tareaPersonal = gestionService.ObtenerMedicosAsync();
        var tareaAsignadas = gestionService.ObtenerLocalidadesAsignadasMedicosAsync();
        await Task.WhenAll(tareaPaciente, tareaCatalogo, tareaPersonal, tareaAsignadas);
        var preguntas = new List<string>();
        var enlacesPaso1 = new List<EnlaceNavegacionIaDto>();
        var (paciente, preguntaPaciente) = await tareaPaciente;
        if (paciente is { Fallecido: true })
            return RespuestaAviso($"{paciente.Mascota} consta como fallecido: no se puede programar una cirugía.");
        if (preguntaPaciente is not null)
        {
            preguntas.Add(preguntaPaciente);
            enlacesPaso1.AddRange(EnlaceClientes(permisos));
        }

        var procTexto = LeerTexto(args, "procedimiento");
        var procSugerido = LeerTexto(args, "procedimientoSugerido");
        var catalogo = await tareaCatalogo;
        SelectorClinicoDto? procedimiento = null;
        if (catalogo.Count == 0)
            return RespuestaAviso("El catálogo no tiene cirugías registradas: primero hay que crearlas en Servicios de la veterinaria.", EnlaceCirugias(permisos));
        var (ejemplos, notaCatalogo) = OpcionesCirugia(catalogo);
        List<SelectorClinicoDto> Buscar(string nombre)
        {
            var coinciden = BuscarCirugias(catalogo, nombre);
            return coinciden.Count > 1 && paciente is not null ? DeSuEspecie(coinciden, paciente.Especie) : coinciden;
        }
        static string PreguntarCual(List<SelectorClinicoDto> cirugias) =>
            ConOpciones(cirugias.Count == 1 ? "¿Es esta la cirugía?" : "¿Cuál de estas cirugías es?", cirugias.Take(15).Select(p => p.Descripcion));
        if (procTexto.Length == 0)
            // La IA la dedujo ("sacarle el bazo"): se propone, pero la elige el usuario.
            preguntas.Add(procSugerido.Length > 0 && Buscar(procSugerido) is { Count: > 0 } posibles
                ? PreguntarCual(posibles)
                : ConOpciones("¿Qué cirugía se le hará?", ejemplos, notaCatalogo));
        else
        {
            var halladas = Buscar(procTexto);
            var comunes = halladas.Count == 0 ? BuscarPorNombreComun(catalogo, procTexto, paciente) : [];
            if (halladas.Count == 1) procedimiento = halladas[0];
            else if (comunes.Count > 0) preguntas.Add(PreguntarCual(comunes));
            else if (halladas.Count > 1)
                preguntas.Add(ConOpciones("¿Cuál de estas cirugías es?", halladas.Take(15).Select(p => p.Descripcion),
                    halladas.Count > 15 ? $"Y {halladas.Count - 15} más: escribe otra palabra del nombre." : null));
            else preguntas.Add(ConOpciones($"«{procTexto}» no está en el catálogo de cirugías. ¿Cuál es?", ejemplos, notaCatalogo));
        }
        if (procedimiento is null) enlacesPaso1.AddRange(EnlaceCirugias(permisos));

        var fechaTexto = LeerTexto(args, "fecha");
        var fecha = ParsearFecha(fechaTexto);
        if (fecha is { } pasada && pasada.Date < ahora.Date)
        {
            preguntas.Add($"El {FechaLarga(pasada)} ya pasó. ¿Qué día será la cirugía?");
            fecha = null;
        }
        else if (fecha is null) preguntas.Add("¿Qué día será la cirugía?");

        var reunido = new List<string>();
        if (paciente is not null) reunido.Add($"**{paciente.Mascota}** (tutor {paciente.Tutor})");
        if (procedimiento is not null) reunido.Add(procedimiento.Descripcion);
        if (fecha is not null) reunido.Add(FechaLarga(fecha.Value));
        // Lo que se revisa en un paso posterior también se muestra si ya lo dijo, para que sepa que quedó anotado.
        string Dicho(string dato, string papel) => LeerTexto(args, dato) is { Length: > 0 } valor && !EsNinguno(valor) ? $"{papel} {valor}" : string.Empty;
        string[][] anotado =
        [
            [Dicho("cirujano", "cirujano")],
            [HorarioDicho(LeerTexto(args, "horaInicio"), LeerTexto(args, "horaFin"))],
            [Dicho("ayudante", "ayudante"), Dicho("anestesiologo", "anestesiólogo"), Dicho("circulante", "circulante")]
        ];
        string Reunido(int paso) => string.Join(" · ", reunido.Concat(anotado.Skip(paso - 1).SelectMany(x => x)).Where(x => x.Length > 0));
        if (preguntas.Count > 0) return PreguntarPasoCirugia(1, Reunido(1), preguntas, enlacesPaso1, faltaElegir: paciente is null);
        var dia = fecha!.Value.Date;

        // Quién puede participar: mismas reglas que Programación clínica.
        var personal = await tareaPersonal;
        var asignadas = (await tareaAsignadas).GroupBy(a => a.IdUsuario).ToDictionary(g => g.Key, g => g.Select(a => a.IdLocalidad).ToHashSet());
        static bool EsAuxiliar(SelectorClinicoDto p) => p.Rol is "Auxiliar" or "Enfermero"
            || p.Descripcion.Contains("Auxiliar", StringComparison.OrdinalIgnoreCase) || p.Descripcion.Contains("Enfermería", StringComparison.OrdinalIgnoreCase);
        var cirujanos = personal.Where(p => !EsAuxiliar(p) && asignadas.TryGetValue(p.Id, out var l) && l.Contains(loc)).ToList();
        var personalSucursal = personal.Where(p => !asignadas.TryGetValue(p.Id, out var l) || l.Count == 0 || l.Contains(loc)).ToList();
        if (cirujanos.Count == 0) return RespuestaAviso("En esta sucursal no hay médicos asignados que puedan operar.");

        // Se leen también los días siguientes: si ese día nadie puede, se ofrecen fechas reales.
        var turnos = (await Task.WhenAll(cirujanos.Select(async c =>
            (c.Id, Dias: await LeerTurnosMedicoAsync(c.Id, dia, DiasAgenda))))).ToDictionary(x => x.Id, x => x.Dias);
        var slots = turnos.ToDictionary(x => x.Key, x => x.Value.GetValueOrDefault(dia) ?? []);
        var libres = cirujanos.ToDictionary(c => c.Id, c => HorasLibres(slots[c.Id], dia, ahora));
        // La lista de personal siempre incluye al usuario conectado. Un administrador sin turno ese día no es personal
        // del quirófano: no se ofrece para ningún papel.
        if (session.EsAdministrador && !(libres.TryGetValue(session.IdUser, out var libresAdmin) && libresAdmin.Count > 0))
        {
            cirujanos.RemoveAll(p => p.Id == session.IdUser);
            personalSucursal.RemoveAll(p => p.Id == session.IdUser);
        }
        var conHoras = cirujanos.Where(c => libres[c.Id].Count > 0).ToList();
        var franja = LeerFranja(LeerTexto(args, "horaInicio"));
        string HorasDe(int idCirujano) => franja?.De(libres[idCirujano]) is { Count: > 0 } deLaFranja
            ? $"libre {franja.Nombre}, {ResumirHoras(deLaFranja)}" : $"libre {ResumirHoras(libres[idCirujano])}";

        // Paso 2: cirujano.
        if (conHoras.Count == 0)
        {
            reunido.RemoveAt(reunido.Count - 1);
            var agendas = cirujanos.Select(c => new AgendaMedico(new CatalogoItemGenericoDto { Id = c.Id, Descripcion = NombrePersona(c) }, turnos[c.Id].Values.Any(d => d.Count > 0),
                turnos[c.Id].OrderBy(d => d.Key).Select(d => (Fecha: d.Key, Horas: HorasLibres(d.Value, d.Key, ahora))).Where(d => d.Horas.Count > 0).ToList())).ToList();
            string sinHoras = $"El {FechaLarga(dia)} ningún cirujano de {session.LocalidadDescripcion} tiene horas libres.";
            return agendas.Any(a => a.Libres.Count > 0)
                ? PreguntarPasoCirugia(1, Reunido(1), [ConOpciones($"{sinHoras} ¿Qué otro día puede ser? Próximas horas libres:", OpcionesDias(agendas))])
                : PreguntarPasoCirugia(1, Reunido(1), [$"{sinHoras} {ExplicarSinTurnos(agendas, dia)} ¿Qué otro día puede ser?"], EnlaceA("programacion/clinica", permisos));
        }
        ResultadoEjecucionToolIa PreguntarCirujano(string pregunta, IEnumerable<SelectorClinicoDto>? opciones = null) => PreguntarPasoCirugia(2, Reunido(2),
            [ConOpciones(pregunta, (opciones ?? conHoras).Select(c => libres[c.Id].Count > 0 ? $"{NombrePersona(c)}: {HorasDe(c.Id)}" : $"{NombrePersona(c)}: sin horas libres"))]);
        var cirujanoTexto = LeerTexto(args, "cirujano");
        if (cirujanoTexto.Length == 0) return PreguntarCirujano("¿Quién será el cirujano principal? Con horas libres ese día:");
        var halladosCir = BuscarPersona(cirujanos, cirujanoTexto);
        if (halladosCir.Count > 1) return PreguntarCirujano($"Hay varios que coinciden con «{cirujanoTexto}». ¿Cuál será el cirujano?", halladosCir);
        if (halladosCir.Count == 0) return PreguntarCirujano($"«{cirujanoTexto}» no puede operar en esta sucursal. ¿Quién será el cirujano?");
        var cirujano = halladosCir[0];
        var libresCirujano = libres[cirujano.Id];
        if (libresCirujano.Count == 0)
            return PreguntarCirujano($"{NombrePersona(cirujano)} no tiene horas libres el {FechaLarga(dia)}. ¿Quién operará? También puedes cambiar el día.");
        reunido.Add($"cirujano {NombrePersona(cirujano)}");

        // Paso 3: horario.
        ResultadoEjecucionToolIa PreguntarHorario(string pregunta) => PreguntarPasoCirugia(3, Reunido(3), [pregunta]);
        string libreEse = $"{NombrePersona(cirujano)} está {HorasDe(cirujano.Id)}.";
        if (LeerHora(LeerTexto(args, "horaInicio"), out var franjaInicio) is not { } inicioPedido)
            return PreguntarHorario($"¿A qué hora empieza y a qué hora termina? {libreEse}");
        var inicio = HoraDeAtencion(inicioPedido, franjaInicio, libresCirujano);
        if (!libresCirujano.Contains(inicio))
            return PreguntarHorario($"A las {inicio} no está libre. ¿A qué hora empieza y a qué hora termina? {libreEse}");
        var fines = HorasFinCirugia(slots[cirujano.Id], inicio);
        if (fines.Count == 0)
            return PreguntarHorario($"No se puede empezar a las {inicio}. ¿A qué otra hora empieza? {libreEse}");
        string opcionesFin = $"Puede terminar de {fines[0]} a {fines[^1]}, cada 30 minutos; después del fin de su turno cuenta como hora extra.";
        if (LeerHora(LeerTexto(args, "horaFin"), out var franjaFin) is not { } finPedido)
            return PreguntarHorario($"Empieza a las {inicio}. ¿A qué hora termina? {opcionesFin}");
        var fin = HoraDeAtencion(finPedido, franjaFin, fines);
        if (!fines.Contains(fin))
            return PreguntarHorario($"Si empieza a las {inicio}, no puede terminar a las {fin}. ¿A qué hora termina? {opcionesFin}");
        var tIni = TimeSpan.Parse(inicio, CultureInfo.InvariantCulture);
        var tFin = TimeSpan.Parse(fin, CultureInfo.InvariantCulture);

        // Paso 4: equipo y sala.
        var salas = (await gestionService.ObtenerSalasQuirofanoAsync()).Where(s => s.Activa && s.IdLocalidad == loc).ToList();
        var cirugiasDia = (await gestionService.ObtenerCirugiasAsync(dia, dia)).Where(c => c.Estado == "A" && c.IdLocalidad == loc
            && TimeSpan.TryParse(c.HoraInicio, out var ci) && TimeSpan.TryParse(c.HoraFin, out var cf) && ci < tFin && cf > tIni).ToList();
        var salasLibres = salas.Where(s => !cirugiasDia.Any(c => c.IdSala == s.Id || c.IdSala is null)).ToList();
        if (salas.Count > 0 ? salasLibres.Count == 0 : cirugiasDia.Count > 0)
            return PreguntarHorario($"El quirófano está ocupado de {inicio} a {fin}. ¿Qué otro horario puede ser? {libreEse} También puedes cambiar el día.");
        reunido.Add($"de {inicio} a {fin}");

        var ayudantes = personalSucursal.Where(p => p.Id != cirujano.Id).ToList();
        SelectorClinicoDto? ayudante = null;
        var ayudanteTexto = LeerTexto(args, "ayudante");
        if (ayudantes.Count == 0) return RespuestaAviso("En esta sucursal no hay más personal que pueda ser ayudante, y es obligatorio.");
        if (ayudanteTexto.Length == 0)
            preguntas.Add(ConOpciones("¿Quién será el ayudante? Es obligatorio y distinto del cirujano:", ayudantes.Select(p => p.Descripcion)));
        else
        {
            var h = BuscarPersona(ayudantes, ayudanteTexto);
            if (h.Count == 1) ayudante = h[0];
            else preguntas.Add(h.Count > 1
                ? ConOpciones($"Hay varios que coinciden con «{ayudanteTexto}». ¿Cuál será el ayudante?", h.Select(p => p.Descripcion))
                : ConOpciones($"«{ayudanteTexto}» no puede ser ayudante: debe ser personal de la sucursal y distinto del cirujano. ¿Quién será?", ayudantes.Select(p => p.Descripcion)));
        }
        if (ayudante is not null) reunido.Add($"ayudante {NombrePersona(ayudante)}");

        SalaQuirofanoDto? sala = null;
        bool salaUnica = false;
        if (salas.Count > 0)
        {
            var salaTexto = LeerTexto(args, "sala");
            // Con una sola libre no hay nada que elegir: se ve en la tarjeta.
            salaUnica = salaTexto.Length == 0 && salasLibres.Count == 1;
            var hs = salaUnica ? salasLibres : salaTexto.Length == 0 ? [] : salasLibres.Where(s => MismoTexto(s.Codigo, salaTexto)).ToList();
            if (hs.Count == 0 && salaTexto.Length > 0)
                hs = salasLibres.Where(s => ContieneTexto($"{s.Codigo} {s.Piso}", salaTexto) || (s.Codigo.Length > 0 && ContieneTexto(salaTexto, s.Codigo))).ToList();
            if (hs.Count == 1) sala = hs[0];
            else preguntas.Add(ConOpciones(salaTexto.Length == 0 ? "¿En qué sala de quirófano? Libres en ese horario:" : $"No identifiqué la sala «{salaTexto}». Libres en ese horario:",
                salasLibres.Select(s => $"{s.Codigo} ({s.Piso})")));
        }
        if (sala is not null) reunido.Add($"sala {sala.Codigo}");

        // Opcionales: anestesiólogo y circulante. Se preguntan una vez; si el usuario responde uno, el otro queda sin asignar.
        var anestTexto = LeerTexto(args, "anestesiologo");
        var circTexto = LeerTexto(args, "circulante");
        var interTexto = LeerTexto(args, "intermitentes");
        // Cada persona cumple un solo papel: quien ya es ayudante no se ofrece como anestesiólogo ni circulante.
        var anestesiologos = cirujanos.Where(c => c.Id != cirujano.Id && c.Id != ayudante?.Id && LibreEnRango(slots[c.Id], tIni, tFin)).ToList();
        var circulantes = personalSucursal.Where(p => p.Id != cirujano.Id && p.Id != ayudante?.Id).ToList();
        static string NombresO(List<SelectorClinicoDto> personas, string siNoHay) => personas.Count > 0 ? string.Join(", ", personas.Select(NombrePersona)) : siNoHay;
        SelectorClinicoDto? anestesiologo = null, circulante = null;
        if (anestTexto.Length == 0 && circTexto.Length == 0 && interTexto.Length == 0)
            preguntas.Add(ConOpciones("¿Habrá anestesiólogo, circulante o personal intermitente? Son opcionales: si no, responde «ninguno».",
            [
                $"Anestesiólogos libres: {NombresO(anestesiologos, "ninguno en ese horario")}",
                $"Circulantes: {NombresO(circulantes, "ninguno")}",
                "Intermitentes (rotativos o de apoyo): escribe los nombres"
            ]));
        else
        {
            if (anestTexto.Length > 0 && !EsNinguno(anestTexto))
            {
                var h = BuscarPersona(anestesiologos, anestTexto);
                if (h.Count == 1)
                {
                    anestesiologo = h[0];
                    circulantes.RemoveAll(c => c.Id == anestesiologo.Id);
                }
                else preguntas.Add($"«{anestTexto}» no está libre como anestesiólogo de {inicio} a {fin}. Libres: {NombresO(anestesiologos, "ninguno")}. ¿Quién será, o ninguno?");
            }
            if (circTexto.Length > 0 && !EsNinguno(circTexto))
            {
                var h = BuscarPersona(circulantes, circTexto);
                if (h.Count == 1) circulante = h[0];
                else preguntas.Add($"«{circTexto}» no puede ser circulante. Opciones: {NombresO(circulantes, "ninguna")}. ¿Quién será, o ninguno?");
            }
        }
        if (preguntas.Count > 0) return PreguntarPasoCirugia(4, Reunido(4), preguntas);

        var payload = new PropuestaCirugiaPayload
        {
            Nhcl = paciente!.Id, Mascota = paciente.Mascota, IdProcedimiento = procedimiento!.Id, Procedimiento = procedimiento.Descripcion,
            Fecha = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), HoraInicio = inicio, HoraFin = fin,
            IdMedico = cirujano.Id, IdAyudante = ayudante!.Id, IdAnestesiologo = anestesiologo?.Id, IdCirculante = circulante?.Id,
            IdSala = sala?.Id, IdLocalidad = loc,
            Intermitentes = interTexto.Length == 0 || EsNinguno(interTexto) ? null : interTexto[..Math.Min(250, interTexto.Length)]
        };
        // Pasa del final de su turno: la pantalla lo marca como hora extra.
        var finTurno = slots[cirujano.Id].Select(s => TimeSpan.TryParse(s.Hora, out var h) ? h : TimeSpan.Zero).DefaultIfEmpty().Max() + TimeSpan.FromMinutes(30);
        bool horaExtra = tFin > finTurno;
        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_programar_cirugia",
            Clave = $"cirugia-nueva:{paciente.Id}",
            Titulo = "Confirmar programación de cirugía",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos =
            [
                new() { Etiqueta = "Paciente", Valor = NombreConNhcl(paciente.Mascota, paciente.Folio) },
                new() { Etiqueta = "Tutor", Valor = paciente.Tutor },
                new() { Etiqueta = "Cirugía", Valor = payload.Procedimiento },
                new() { Etiqueta = "Fecha y horario", Valor = $"{FechaLarga(dia)}, de {inicio} a {fin}" + (horaExtra ? " (incluye hora extra)" : string.Empty) },
                new() { Etiqueta = "Cirujano", Valor = NombrePersona(cirujano) },
                new() { Etiqueta = "Ayudante", Valor = NombrePersona(ayudante) },
                new() { Etiqueta = "Anestesiólogo", Valor = anestesiologo is null ? "Sin asignar" : NombrePersona(anestesiologo) },
                new() { Etiqueta = "Circulante", Valor = circulante is null ? "Sin asignar" : NombrePersona(circulante) },
                new() { Etiqueta = "Intermitentes", Valor = payload.Intermitentes ?? "Ninguno" },
                .. sala is not null ? new CampoAccionIaDto[] { new() { Etiqueta = "Sala", Valor = $"{sala.Codigo} ({sala.Piso})" + (salaUnica ? ", la única libre en ese horario" : string.Empty) } } : [],
                new() { Etiqueta = "Al guardar", Valor = "Se crea la orden de quirófano y pasa a la Bandeja de órdenes" }
            ],
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions)
        };
        return RespuestaTarjeta(accion,
            $"La cirugía de **{paciente.Mascota}** está lista para guardar: {payload.Procedimiento}, {FechaLarga(dia)} de {inicio} a {fin}. Todavía no está programada: revisa los datos y pulsa **Confirmar y guardar**.",
            "programacion/clinica", permisos);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarProgramarCirugiaAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "programacion/clinica"))
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Tu usuario ya no tiene permiso para programar cirugías." };
        var p = JsonSerializer.Deserialize<PropuestaCirugiaPayload>(payloadJson, JsonOptions);
        if (p is null || p.Nhcl <= 0 || ParsearFecha(p.Fecha) is not { } fecha)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos de la cirugía inválidos." };
        if (p.IdLocalidad != session.Localidad)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Cambiaste de sucursal después de preparar la tarjeta. No se guardó nada: vuelve a pedir la cirugía." };

        // GuardarCirugiaAsync vuelve a comprobar equipo, sala y horario dentro de una transacción.
        var dto = new CirugiaProgramadaDto
        {
            Nhcl = p.Nhcl, IdProcedimiento = p.IdProcedimiento, Fecha = fecha.Date, HoraInicio = p.HoraInicio, HoraFin = p.HoraFin,
            IdMedico = p.IdMedico, IdAyudante = p.IdAyudante, IdAnestesiologo = p.IdAnestesiologo, IdCirculante = p.IdCirculante,
            IdSala = p.IdSala, IdLocalidad = p.IdLocalidad, Intermitentes = p.Intermitentes ?? string.Empty
        };
        if (!await gestionService.GuardarCirugiaAsync(dto, session.IdUser))
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "No se pudo programar: el equipo, la sala o el horario ya no están libres. Vuelve a pedirla para ver las opciones actuales." };

        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("programacion/clinica", permisos);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"Listo: la cirugía de {p.Mascota} quedó programada ({p.Procedimiento}, {FechaLarga(fecha)} de {p.HoraInicio} a {p.HoraFin}). Ya está en la Bandeja de órdenes.",
            Enlace = mod is not null ? AsistenteIaKnowledgeCatalog.CrearEnlace(mod) : null
        };
    }

    private sealed class PropuestaCirugiaPayload
    {
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public int IdProcedimiento { get; set; }
        public string Procedimiento { get; set; } = string.Empty;
        public string Fecha { get; set; } = string.Empty;
        public string HoraInicio { get; set; } = string.Empty;
        public string HoraFin { get; set; } = string.Empty;
        public int IdMedico { get; set; }
        public int IdAyudante { get; set; }
        public int? IdAnestesiologo { get; set; }
        public int? IdCirculante { get; set; }
        public int? IdSala { get; set; }
        public int IdLocalidad { get; set; }
        public string? Intermitentes { get; set; }
    }

    private sealed class PropuestaCitaPayload
    {
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public string Tutor { get; set; } = string.Empty;
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string Origen { get; set; } = "M";
        public string Fecha { get; set; } = string.Empty;
        public string Hora { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
        public string Modalidad { get; set; } = "PRESENCIAL";
        public int IdMedico { get; set; }
        public string NombreMedico { get; set; } = string.Empty;
        public int IdEspecialidad { get; set; }
        public int IdLocalidad { get; set; }
        public int TipoConsulta { get; set; } = 1;
    }
}
