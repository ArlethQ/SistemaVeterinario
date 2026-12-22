using System.Globalization;
using System.Text.Json;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Services;

namespace HosvetKardex.Web.Services.AsistenteIa;

public sealed record ResultadoEjecucionToolIa(
    string JsonParaModelo,
    List<EnlaceNavegacionIaDto> Enlaces,
    AccionPendienteIaDto? AccionPendiente = null);

public sealed class AsistenteIaToolsService(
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
    ILogger<AsistenteIaToolsService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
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
            Description = "Busca pacientes (mascotas) y tutores (propietarios) registrados únicamente en la empresa activa por nombre, apellido, cédula o número de historia clínica (NHCL).",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "texto": {
                      "type": "string",
                      "description": "Nombre de la mascota, nombre/apellido del tutor, cédula/RUC o folio NHCL."
                    }
                  },
                  "required": ["texto"]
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
                      "description": "Nombre, código o palabra clave del producto o servicio (puede estar vacío para listar los primeros). Para buscar varias alternativas a la vez, sepáralas con comas (ej. 'maropitant, ondansetron, metronidazol, ampicilina, lactato ringer'). Busca por principio activo o nombre comercial, no por enfermedad."
                    },
                    "tipo": {
                      "type": "string",
                      "enum": ["B", "S", "TODOS"],
                      "description": "'B' para bienes/productos con inventario, 'S' para servicios y consultas, 'TODOS' para ambos."
                    }
                  },
                  "required": ["texto"]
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
                    "paciente": { "type": "string", "description": "Nombre de la mascota o del tutor, para ver solo sus citas." },
                    "todoElHistorial": { "type": "boolean", "description": "true para buscar en todas las fechas, por ejemplo la primera cita registrada o cuántas hay en total." },
                    "ordenarPor": { "type": "string", "enum": ["mas_antiguas", "mas_recientes"], "description": "Por defecto 'mas_antiguas' (orden cronológico)." },
                    "pagina": { "type": "integer", "description": "Página de 25 citas, desde 1." },
                    "sucursal": { "type": "string", "description": "Nombre de la sucursal si el usuario menciona una (ej. 'Quito'), o 'todas'. Por defecto, la sucursal activa. Solo los administradores pueden consultar otras sucursales." }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_ordenes_activas",
            Description = "Cuenta y lista las órdenes activas (sin finalizar) de una sucursal, de cualquier fecha, con la cantidad por estado igual que en la pantalla Recepción de órdenes. NO sirve para ver una orden concreta por su número ni lo que se recetó en ella: para eso usa resumir_historial_paciente con numeroOrden.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "filtro": {
                      "type": "string",
                      "description": "Texto opcional para filtrar por nombre de mascota, tutor, médico, turno o número de orden. NUNCA pongas aquí el nombre de una sucursal."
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
                    "limite": { "type": "integer", "description": "Cuántas órdenes devolver, de 1 a 40. Por defecto 10; usa 1 para 'la primera' o 'la última'." },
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
            Description = "Obtiene el expediente clínico registrado de UN paciente (consultas, órdenes con lo recetado, cantidades, indicaciones, entrega, exámenes y procedimientos solicitados, evoluciones, diagnósticos, vacunas, antecedentes y advertencias) para resumirlo o responder preguntas sobre su historial. Solo lectura. Si el usuario menciona un NÚMERO DE ORDEN (ej. 'qué le mandé en la orden 53526'), envía numeroOrden directamente: encuentra cualquier orden, antigua o ya procesada, sin necesitar el paciente. Incluye una línea de tiempo con todas sus órdenes desde la primera; el detalle es de las más recientes, salvo que pidas un período con fechaInicio y fechaFin. Si no hay número de orden, envía el NHCL; si no lo conoces, búscalo antes con buscar_paciente_o_tutor.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "nhcl": {
                      "type": "integer",
                      "description": "Número de historia clínica (NHCL) del paciente. No hace falta si envías numeroOrden."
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
            Description = "Prepara una tarjeta de confirmación para MODIFICAR un producto o servicio que YA EXISTE en el catálogo de la empresa actual (precio, presentación, unidad, IVA, categoría, nombre, etc.). Úsala siempre que el usuario pida editar, cambiar o corregir un registro existente; NUNCA crees uno nuevo para eso. Envía solo los campos que cambian. NO guarda nada hasta que el usuario pulse 'Confirmar y guardar'.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "idProducto": {
                      "type": "integer",
                      "description": "Código interno del producto/servicio (ej. 36140). Úsalo si lo conoces."
                    },
                    "buscar": {
                      "type": "string",
                      "description": "Nombre o código principal del registro a modificar, si no conoces el idProducto."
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
                      "description": "Código interno del producto/servicio (ej. 36140). Úsalo si lo conoces."
                    },
                    "buscar": {
                      "type": "string",
                      "description": "Nombre o código principal del registro a desactivar, si no conoces el idProducto."
                    }
                  }
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "consultar_disponibilidad_citas",
            Description = "Muestra los turnos LIBRES de los médicos en la sucursal activa. Úsala cuando pregunten qué horarios o médicos hay disponibles, o cuando quieran una cita sin haber dicho la hora. Llámala aunque falten datos: indica qué preguntar. Las citas ya agendadas se consultan con consultar_citas_agenda.",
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
                      "enum": ["medicina_general", "especialidad", "cirugia", "procedimiento", "imagen", "laboratorio"],
                      "description": "Qué necesita el paciente, SOLO si el usuario lo dijo; si no, omítelo y la herramienta te indicará qué preguntar. Un control o revisión NO va aquí: es el motivo. 'procedimiento': vacuna, desparasitación, curación, etc."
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
            Description = "Programa una cirugía paso a paso en la sucursal activa (igual que Programación clínica) y prepara una tarjeta de confirmación; NO guarda nada hasta que el usuario confirme. Llámala con lo que el usuario haya dicho, aunque falte casi todo: responde FALTAN_DATOS con las preguntas del siguiente paso y sus opciones reales. Envía SOLO datos que el usuario dijo en esta conversación; nunca elijas tú cirujano, ayudante, sala ni horas. Si dio el nombre del paciente, busca antes su NHCL con buscar_paciente_o_tutor.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "nhcl": { "type": "integer", "description": "NHCL del paciente." },
                    "procedimiento": { "type": "string", "description": "Cirugía, tal como la nombró el usuario o la opción que eligió." },
                    "fecha": { "type": "string", "description": "YYYY-MM-DD." },
                    "cirujano": { "type": "string", "description": "Nombre del cirujano principal." },
                    "horaInicio": { "type": "string", "description": "HH:mm." },
                    "horaFin": { "type": "string", "description": "HH:mm." },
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
            Description = "Prepara una tarjeta de confirmación para agendar una cita médica en la empresa y sucursal activas. NO guarda nada hasta que el usuario pulse 'Confirmar y guardar'. Llámala aunque falten datos: responde qué preguntar. Envía solo lo que dijo el usuario; no completes tipo, motivo, modalidad ni médico por tu cuenta. Si dio el nombre del paciente, busca antes su NHCL con buscar_paciente_o_tutor.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "nhcl": {
                      "type": "integer",
                      "description": "Número de historia clínica (NHCL) del paciente, el que se ve en pantalla."
                    },
                    "fechaHora": {
                      "type": "string",
                      "description": "Fecha y hora de la cita en formato 'YYYY-MM-DD HH:mm' (hora local clínica UTC-5)."
                    },
                    "motivo": {
                      "type": "string",
                      "description": "Motivo u observación breve de la cita."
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
                      "enum": ["medicina_general", "especialidad", "cirugia", "procedimiento", "imagen", "laboratorio"],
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
        }
    ];

    public IReadOnlyList<OpenAiToolDefinition> ObtenerDefinicionesFase1() => ToolDefinitions;

    public IReadOnlyList<OpenAiToolDefinition> ObtenerDefiniciones() => ToolDefinitions;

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
                "buscar_ordenes" => await EjecutarBuscarOrdenesAsync(root, permisos),
                "resumir_historial_paciente" => await EjecutarResumirHistorialAsync(root, permisos),
                "preparar_borrador_alta" => await EjecutarBorradorAltaAsync(root, permisos),
                "proponer_crear_producto" => await ProponerCrearProductoAsync(root, permisos),
                "proponer_crear_servicio" => await ProponerCrearServicioAsync(root, permisos),
                "proponer_editar_producto" => await ProponerEditarProductoAsync(root, permisos),
                "proponer_desactivar_producto" => await ProponerDesactivarProductoAsync(root, idEmpresa, permisos),
                "consultar_disponibilidad_citas" => await EjecutarDisponibilidadCitasAsync(root, permisos),
                "proponer_agendar_cita" => await ProponerAgendarCitaAsync(root, idEmpresa, permisos),
                "proponer_programar_cirugia" => await ProponerProgramarCirugiaAsync(root, permisos),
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

        try
        {
            return toolName switch
            {
                "proponer_crear_producto" => await ConfirmarCrearProductoAsync(payloadJson, permisos),
                "proponer_crear_servicio" => await ConfirmarCrearServicioAsync(payloadJson, permisos),
                "proponer_editar_producto" => await ConfirmarEditarProductoAsync(payloadJson, permisos),
                "proponer_desactivar_producto" => await ConfirmarDesactivarProductoAsync(payloadJson, permisos),
                "proponer_agendar_cita" => await ConfirmarAgendarCitaAsync(payloadJson, idEmpresa, permisos),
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
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para crear productos en /administracion/productos.");

        var descripcion = LeerTexto(args, "descripcion");
        if (string.IsNullOrWhiteSpace(descripcion))
            return RespuestaError("Debes indicar la descripción o nombre del producto.");

        var codigo = LeerTexto(args, "codigo");

        // Primero el nombre: no tiene sentido pedir más datos si el registro ya existe.
        var duplicadoProducto = await BuscarDuplicadoAsync(descripcion, codigo, esServicio: false);
        if (duplicadoProducto is not null)
            return RespuestaError(duplicadoProducto);

        var catTexto = LeerTexto(args, "categoria");
        var subTexto = LeerTexto(args, "subcategoria");
        if (string.IsNullOrWhiteSpace(catTexto) && string.IsNullOrWhiteSpace(subTexto))
            return RespuestaError("El nombre está disponible, pero falta la categoría. Pregunta al usuario la categoría y subcategoría, junto con el precio si tampoco lo indicó. Si no sabe cuál, sugiérele una y espera su confirmación.");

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
        else if (precio is null or <= 0)
        {
            return RespuestaError("Indica un precio de venta válido mayor a 0 (o costoPromedio y porcentajeGanancia para calcularlo).");
        }

        precio = Math.Round(precio.Value, 2, MidpointRounding.AwayFromZero);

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
            new() { Etiqueta = "IVA", Valor = ivaEtiqueta },
            new() { Etiqueta = "Presentación", Valor = $"{payload.FactorConversion:0.####} {payload.UnidadMedida}" },
            new() { Etiqueta = "Controla inventario", Valor = payload.ControlaInventario ? "Sí" : "No" }
        };

        if (payload.CostoPromedio is > 0)
            campos.Add(new CampoAccionIaDto { Etiqueta = "Costo base", Valor = $"${payload.CostoPromedio.Value:F4}" });
        if (payload.PorcentajeGanancia is >= 0 && payload.PrecioAutomatico)
            campos.Add(new CampoAccionIaDto { Etiqueta = "Margen aplicado", Valor = $"{payload.PorcentajeGanancia.Value:0.##}%" });

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_crear_producto",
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
            resumen = payload
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarCrearProductoAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/productos"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu rol ya no tiene permiso para crear productos en /administracion/productos."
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
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para crear servicios en /administracion/servicios.");

        var descripcion = LeerTexto(args, "descripcion");
        if (string.IsNullOrWhiteSpace(descripcion))
            return RespuestaError("Debes indicar la descripción o nombre del servicio.");

        var codigo = LeerTexto(args, "codigo");

        // Primero el nombre: no tiene sentido pedir más datos si el registro ya existe.
        var duplicadoServicio = await BuscarDuplicadoAsync(descripcion, codigo, esServicio: true);
        if (duplicadoServicio is not null)
            return RespuestaError(duplicadoServicio);

        var catTexto = LeerTexto(args, "categoria");
        var subTexto = LeerTexto(args, "subcategoria");
        if (string.IsNullOrWhiteSpace(catTexto) && string.IsNullOrWhiteSpace(subTexto))
            return RespuestaError("El nombre está disponible, pero falta la categoría. Pregunta al usuario la categoría y subcategoría, junto con el precio si tampoco lo indicó. Si no sabe cuál, sugiérele una y espera su confirmación.");

        decimal? precio = LeerDecimal(args, "precio");
        decimal ivaPct = Math.Max(0m, LeerDecimal(args, "ivaPorcentaje") ?? 15m);

        if (precio is null or <= 0)
            return RespuestaError("Indica un precio unitario válido mayor a 0 para el servicio.");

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

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarCrearServicioAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!PuedeModificarCatalogo(permisos, "administracion/servicios"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu rol ya no tiene permiso para crear servicios en /administracion/servicios."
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

    /// <summary>
    /// La Agenda solo registra consultas. Cirugías, procedimientos y exámenes tienen su propio proceso y no deben
    /// guardarse como cita: aquí se indica dónde se hacen y qué piden.
    /// </summary>
    private ResultadoEjecucionToolIa? DerivarSiNoEsConsulta(JsonElement args, PermisosNavegacion permisos)
    {
        var atencion = LeerTexto(args, "atencion").ToLowerInvariant();
        if (ContieneTexto(LeerTexto(args, "especialidad"), "cirug")) atencion = "cirugia";
        if (atencion == "cirugia")
            return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
            {
                estado = "USA_OTRA_HERRAMIENTA",
                mensaje = "Una cirugía no es una cita. No mandes al usuario a otra pantalla: llama ahora a proponer_programar_cirugia con lo que ya dijo (paciente, cirugía, fecha) y sigue sus preguntas paso a paso."
            }, JsonOptions), []);
        (string Ruta, string Explicacion)? destino = atencion switch
        {
            "procedimiento" => ("admision/ordenes",
                "Un procedimiento (vacuna, desparasitación, curación…) NO se agenda como cita: se registra en Recepción de órdenes marcando la opción de procedimiento cuando llega el paciente. El responsable puede ser un médico o un auxiliar, o quedar sin asignar."),
            "imagen" => ("diagnostico/imagenologia",
                "Las radiografías y ecografías NO se agendan como cita: se piden como orden de imagen dentro de una atención. Si el paciente aún no ha sido atendido, puede agendarse una consulta."),
            "laboratorio" => ("diagnostico/laboratorio",
                "Los exámenes de laboratorio NO se agendan como cita: se piden como orden de laboratorio dentro de una atención. Si el paciente aún no ha sido atendido, puede agendarse una consulta."),
            _ => null
        };
        if (destino is not { } d) return null;
        var modulo = knowledgeCatalog.ObtenerPorRutaPermitida(d.Ruta, permisos);
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            estado = "NO_ES_CITA",
            mensaje = d.Explicacion + " Explícalo brevemente al usuario. No prepares una cita en su lugar ni digas que ya se programó.",
            acceso = modulo is null ? "Su rol no tiene permiso para esa pantalla: debe hacerlo alguien con acceso." : "La interfaz muestra un botón a esa pantalla."
        }, JsonOptions), modulo is null ? [] : [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)]);
    }

    /// <summary>
    /// Resuelve la especialidad de la consulta y los médicos que la atienden en la sucursal. Igual que en la Agenda, la
    /// especialidad siempre es una que el médico tiene: Recepción la usa después para crear la orden.
    /// </summary>
    private static (CatalogoItemGenericoDto? Especialidad, List<CatalogoItemGenericoDto> Medicos, string? Pregunta, string? Error) ResolverConsulta(
        JsonElement args, List<CatalogoItemGenericoDto> agenda, List<CatalogoItemGenericoDto> especialidades)
    {
        var (medicos, error) = FiltrarMedicosAgenda(agenda, especialidades, LeerTexto(args, "medico"));
        if (error is not null) return (null, [], null, error);

        var opciones = especialidades.Where(e => !EsCirugia(e) && medicos.Any(m => EspecialidadesMedico(m).Contains(e.Id))).ToList();
        string Lista(IEnumerable<CatalogoItemGenericoDto> items) => string.Join(", ", items.Select(e => e.Descripcion));
        if (opciones.Count == 0)
            return (null, [], null, "Ese médico no tiene una especialidad de consulta registrada en esta sucursal. La cita debe hacerse desde la pantalla Agenda de citas.");

        var pedida = LeerTexto(args, "especialidad");
        var atencion = LeerTexto(args, "atencion").ToLowerInvariant();
        List<CatalogoItemGenericoDto> elegidas;
        if (atencion == "medicina_general" || ContieneTexto(pedida, "general"))
            elegidas = opciones.Where(EsMedicinaGeneral).ToList();
        else if (pedida.Length > 0)
        {
            elegidas = opciones.Where(e => ContieneTexto(e.Descripcion, pedida)).ToList();
            // "cardiólogo" debe encontrar CARDIOLOGIA.
            if (elegidas.Count == 0 && pedida.Length > 6)
                elegidas = opciones.Where(e => ContieneTexto(e.Descripcion, pedida[..6])).ToList();
        }
        else
        {
            if (atencion == "especialidad") opciones = opciones.Where(e => !EsMedicinaGeneral(e)).ToList();
            if (opciones.Count == 0) return (null, [], null, "En esta sucursal no hay médicos especialistas con agenda; solo medicina general.");
            if (opciones.Count > 1 || LeerTexto(args, "medico").Length == 0)
                return (null, [], atencion == "especialidad"
                    ? $"¿Qué especialidad necesita? Con agenda en esta sucursal: {Lista(opciones)}."
                    : $"¿Para qué tipo de consulta es? Con agenda en esta sucursal: {Lista(opciones)}.", null);
            elegidas = opciones;
        }

        if (elegidas.Count == 0)
            return (null, [], null, $"No hay médicos con agenda para esa consulta en esta sucursal. Disponibles: {Lista(opciones)}. Díselo al usuario y pregunta cuál prefiere.");
        if (elegidas.Count > 1)
            return (null, [], $"¿Cuál de estas especialidades? {Lista(elegidas)}.", null);
        var especialidad = elegidas[0];
        return (especialidad, medicos.Where(m => EspecialidadesMedico(m).Contains(especialidad.Id)).ToList(), null, null);
    }

    private ResultadoEjecucionToolIa RespuestaFaltanDatos(List<string> preguntas) =>
        new(JsonSerializer.Serialize(new
        {
            estado = "FALTAN_DATOS",
            mensaje = "Todavía no hay resultado. Haz estas preguntas al usuario, juntas y en lenguaje natural, mostrando sus opciones. No supongas ninguna respuesta. Cuando conteste, vuelve a llamar a la herramienta con todos los datos.",
            preguntas
        }, JsonOptions), []);

    /// <summary>Horas libres de un día que todavía no han pasado.</summary>
    private static List<string> HorasLibres(IEnumerable<SlotHorarioMedicoDto> slots, DateTime fecha, DateTime ahora) => slots
        .Where(s => s.Disponible && TimeSpan.TryParse(s.Hora, CultureInfo.InvariantCulture, out var h) && fecha.Date.Add(h) >= ahora)
        .Select(s => s.Hora).ToList();

    private static string FechaConDia(DateTime fecha) => fecha.ToString("dddd yyyy-MM-dd", new CultureInfo("es-EC"));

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

    /// <summary>Médicos con agenda en la sucursal que coinciden con el nombre pedido. Sin nombre, todos.</summary>
    private static (List<CatalogoItemGenericoDto> Medicos, string? Error) FiltrarMedicosAgenda(
        List<CatalogoItemGenericoDto> medicos, List<CatalogoItemGenericoDto> especialidades, string nombre)
    {
        if (medicos.Count == 0) return ([], "No hay médicos con agenda habilitada en la sucursal activa.");
        var resultado = medicos;
        var palabras = nombre.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.ToLowerInvariant() is not ("dr" or "dra" or "doctor" or "doctora" or "médico" or "medico")).ToArray();
        if (palabras.Length > 0)
        {
            var exactos = resultado.Where(m => MismoTexto(m.Descripcion, string.Join(' ', palabras))).ToList();
            resultado = exactos.Count > 0 ? exactos : resultado.Where(m => palabras.All(p => ContieneTexto(m.Descripcion, p))).ToList();
        }
        return resultado.Count > 0
            ? (resultado, null)
            : ([], $"Ningún médico con agenda en esta sucursal coincide con lo pedido. Disponibles: {string.Join(", ", medicos.Select(m => DescribirMedico(m, especialidades)))}. Díselo al usuario y pregunta con cuál quiere la cita.");
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarDisponibilidadCitasAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar la agenda de citas.");
        if (session.Localidad <= 0)
            return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        if (DerivarSiNoEsConsulta(args, permisos) is { } derivacion) return derivacion;
        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var inicio) || !LeerFecha(LeerTexto(args, "fechaFin"), out var fin))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");

        const int maxDias = 14;
        var ahora = DateTime.UtcNow.AddHours(-5);
        var desde = inicio ?? ahora.Date;
        var hasta = fin ?? (inicio is null ? desde.AddDays(6) : desde);
        if (hasta < desde) (desde, hasta) = (hasta, desde);
        if (hasta < ahora.Date) return RespuestaError("Esas fechas ya pasaron. Consulta desde hoy en adelante.");
        if (desde < ahora.Date) desde = ahora.Date;
        bool recortado = (hasta - desde).Days >= maxDias;
        if (recortado) hasta = desde.AddDays(maxDias - 1);

        TimeSpan? Hora(string campo) => TimeSpan.TryParse(LeerTexto(args, campo), CultureInfo.InvariantCulture, out var h) ? h : null;
        var (desdeHora, hastaHora) = (Hora("desdeHora"), Hora("hastaHora"));

        var especialidades = await admisionService.ObtenerEspecialidadesAsync();
        var (especialidadCita, medicos, pregunta, error) = ResolverConsulta(args, await admisionService.ObtenerMedicosAgendaAsync(session.Localidad), especialidades);
        if (error is not null) return RespuestaError(error);
        if (pregunta is not null) return RespuestaFaltanDatos([pregunta]);

        int maxPorDia = (hasta - desde).Days >= 3 ? 8 : 40;
        var resultado = new List<object>();
        var sinTurnos = new List<string>();
        int libresFueraDeFranja = 0;
        foreach (var med in medicos)
        {
            var dias = (await admisionService.ObtenerSlotsHorarioMedicoPorRangoAsync(med.Id, desde, hasta, session.Localidad))
                .OrderBy(d => d.Key)
                .Select(d => (Fecha: d.Key, Horas: HorasLibres(d.Value, d.Key, ahora).Where(h =>
                {
                    var hora = TimeSpan.Parse(h, CultureInfo.InvariantCulture);
                    bool enFranja = (desdeHora is null || hora >= desdeHora) && (hastaHora is null || hora <= hastaHora);
                    if (!enFranja) libresFueraDeFranja++;
                    return enFranja;
                }).ToList()))
                .Where(d => d.Horas.Count > 0).ToList();
            if (dias.Count == 0)
            {
                // El administrador figura en la agenda aunque no sea médico: no se menciona.
                if (med.Id != session.IdUser || !session.EsAdministrador) sinTurnos.Add(med.Descripcion);
                continue;
            }
            resultado.Add(new
            {
                medico = med.Descripcion,
                especialidad = DescribirMedico(med, especialidades),
                dias = dias.Select(d => new
                {
                    fecha = FechaConDia(d.Fecha),
                    turnosLibres = d.Horas.Count,
                    horas = string.Join(", ", d.Horas.Take(maxPorDia)) + (d.Horas.Count > maxPorDia ? " y más" : string.Empty)
                })
            });
        }

        var enlaces = new List<EnlaceNavegacionIaDto>();
        if (knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos) is { } mod) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            sucursal = session.LocalidadDescripcion,
            tipoDeConsulta = especialidadCita!.Descripcion,
            desde = FechaConDia(desde),
            hasta = FechaConDia(hasta),
            nota = recortado ? $"Solo se revisan {maxDias} días por consulta." : null,
            franjaConsultada = desdeHora is null && hastaHora is null ? "todo el día"
                : $"solo de {LeerTexto(args, "desdeHora") switch { "" => "la primera hora", var h => h }} a {LeerTexto(args, "hastaHora") switch { "" => "la última hora", var h => h }}",
            avisoFranja = libresFueraDeFranja > 0
                ? "Hay más turnos libres FUERA de esta franja y no están en la lista. Di qué franja muestras y que también hay turnos a otras horas del día."
                : null,
            medicosConTurnosLibres = resultado,
            sinTurnosLibresUHorarioEnEsasFechas = sinTurnos.Count > 0 ? sinTurnos : null
        }, JsonExpediente), enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> ProponerAgendarCitaAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para agendar citas en /admision/citas.");

        if (session.Localidad <= 0)
            return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");

        int folioNhcl = LeerInt(args, "nhcl") ?? 0;
        if (DerivarSiNoEsConsulta(args, permisos) is { } derivacion) return derivacion;
        var especialidades = await admisionService.ObtenerEspecialidadesAsync();
        var (especialidadCita, candidatos, preguntaTipo, errorConsulta) =
            ResolverConsulta(args, await admisionService.ObtenerMedicosAgendaAsync(session.Localidad), especialidades);
        if (errorConsulta is not null) return RespuestaError(errorConsulta);

        var preguntas = new List<string>();
        if (folioNhcl <= 0) preguntas.Add("¿Para qué mascota es la cita?");
        if (preguntaTipo is not null) preguntas.Add(preguntaTipo);
        if (LeerTexto(args, "fechaHora").Length == 0) preguntas.Add("¿Qué día y a qué hora?");
        var motivoDado = LeerTexto(args, "motivo");
        if (motivoDado.Length == 0 || new[] { "especialidad", "consulta", "consulta general", "medicina general", "cita" }.Any(g => MismoTexto(motivoDado, g)))
            preguntas.Add("¿Cuál es el motivo de la consulta?");
        else if (new[] { "control", "revision", "chequeo" }.Any(g => MismoTexto(motivoDado, g)))
            preguntas.Add("¿De qué es el control?");
        if (LeerTexto(args, "modalidad").Length == 0) preguntas.Add("¿Será presencial, en línea o a domicilio?");
        if (preguntas.Count > 0) return RespuestaFaltanDatos(preguntas);
        if (folioNhcl <= 0)
            return RespuestaError("Debes indicar el NHCL del paciente (búscalo primero con buscar_paciente_o_tutor).");
        // La IA solo conoce el NHCL de pantalla (folio de la empresa); el interno no sale de aquí.
        int nhcl = await folios.ResolverIdAsync("NHCL", folioNhcl);
        if (nhcl <= 0)
            return RespuestaError($"No existe un paciente con NHCL {folioNhcl} en la empresa activa. Búscalo por nombre con buscar_paciente_o_tutor.");

        var fechaHoraTexto = LeerTexto(args, "fechaHora");
        var fechaHora = ParsearFechaHora(fechaHoraTexto);
        if (fechaHora is null)
            return RespuestaError("Indica una fecha y hora válida en formato YYYY-MM-DD HH:mm.");

        var ahoraClinica = DateTime.UtcNow.AddHours(-5);
        if (fechaHora.Value < ahoraClinica.AddMinutes(-5))
            return RespuestaError($"La fecha y hora ({fechaHora.Value:yyyy-MM-dd HH:mm}) está en el pasado.");

        var motivo = LeerTexto(args, "motivo");
        if (string.IsNullOrWhiteSpace(motivo))
            return RespuestaError("Indica el motivo u observación de la cita.");

        var modalidadRaw = LeerTexto(args, "modalidad").ToUpperInvariant();
        string modalidad = modalidadRaw is "ONLINE" or "DOMICILIO" ? modalidadRaw : "PRESENCIAL";

        bool pacienteValido = await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, session, nhcl);
        if (!pacienteValido)
            return RespuestaError("El paciente indicado no pertenece a la empresa activa de tu sesión.");

        var paciente = await sql.QueryFirstOrDefaultAsync<PacienteCitaRow>("""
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
            """, new { Nhcl = nhcl, IdEmpresa = idEmpresa });

        if (paciente is null)
            return RespuestaError("No se encontraron los datos del paciente en la empresa activa.");
        if (paciente.Fallecido)
            return RespuestaError($"{paciente.Mascota} consta como fallecido en el sistema: no se puede agendar una cita.");

        string horaFmt = fechaHora.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
        var libresPorMedico = new List<(CatalogoItemGenericoDto Medico, List<string> Horas)>();
        foreach (var med in candidatos)
        {
            var slots = await admisionService.ObtenerSlotsHorarioMedicoAsync(med.Id, fechaHora.Value.Date, session.Localidad);
            libresPorMedico.Add((med, HorasLibres(slots, fechaHora.Value.Date, ahoraClinica)));
        }

        var disponibles = libresPorMedico.Where(m => m.Horas.Contains(horaFmt)).Select(m => m.Medico).ToList();
        if (disponibles.Count == 0)
        {
            var alternativas = libresPorMedico.Where(m => m.Horas.Count > 0).Select(m =>
                $"{m.Medico.Descripcion}: {string.Join(", ", m.Horas.OrderBy(h => Math.Abs((TimeSpan.Parse(h, CultureInfo.InvariantCulture) - fechaHora.Value.TimeOfDay).TotalMinutes)).Take(4).Order())}").ToList();
            return RespuestaError($"No hay turno libre el {FechaConDia(fechaHora.Value)} a las {horaFmt} en {session.LocalidadDescripcion}. " + (alternativas.Count > 0
                ? $"Horas libres más cercanas ese día: {string.Join("; ", alternativas)}. Ofrécelas al usuario."
                : "Ese día no queda ninguna hora libre: usa consultar_disponibilidad_citas para ofrecer otros días."));
        }
        // Elegir médico es decisión del usuario: nunca se asigna uno en silencio.
        if (disponibles.Count > 1)
            return RespuestaError($"A esa hora hay varios médicos libres: {string.Join(", ", disponibles.Select(m => DescribirMedico(m, especialidades)))}. Pregunta al usuario con cuál quiere la cita.");

        var medicoCita = disponibles[0];
        // La Agenda deduce el tipo de la especialidad: medicina general o especialidad.
        int tipoConsulta = EsMedicinaGeneral(especialidadCita!) ? 1 : 2;

        var otrasCitas = (await admisionService.ObtenerCitasPorFechaAsync(ahoraClinica.Date, ahoraClinica.Date.AddYears(1), 0, session.Localidad))
            .Where(c => c.CiNhcl == nhcl && c.CiEstado != "I" && c.CiEstadoCita is not ("X" or "A"))
            .Select(c => $"{c.CiFecha:yyyy-MM-dd} {c.CiHora} con {c.NombreMedico}").Take(3).ToList();

        var payload = new PropuestaCitaPayload
        {
            Nhcl = paciente.Nhcl,
            Mascota = paciente.Mascota,
            Tutor = paciente.Tutor,
            Telefono = paciente.Telefono,
            Email = paciente.Email,
            Origen = string.IsNullOrWhiteSpace(paciente.Origen) ? "M" : paciente.Origen,
            Fecha = fechaHora.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Hora = horaFmt,
            Motivo = motivo.Trim(),
            Modalidad = modalidad,
            IdMedico = medicoCita.Id,
            NombreMedico = medicoCita.Descripcion,
            TipoConsulta = tipoConsulta,
            IdEspecialidad = especialidadCita!.Id
        };

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_agendar_cita",
            Titulo = "Confirmar nueva cita médica",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos =
            [
                new() { Etiqueta = "Paciente", Valor = $"{payload.Mascota} (NHCL {folioNhcl})" },
                new() { Etiqueta = "Tutor", Valor = payload.Tutor },
                new() { Etiqueta = "Fecha y hora", Valor = $"{FechaConDia(fechaHora.Value)} {payload.Hora}" },
                new() { Etiqueta = "Tipo de consulta", Valor = especialidadCita.Descripcion },
                new() { Etiqueta = "Modalidad", Valor = FormatearModalidad(payload.Modalidad) },
                new() { Etiqueta = "Médico", Valor = medicoCita.Descripcion },
                new() { Etiqueta = "Motivo", Valor = payload.Motivo },
                .. otrasCitas.Count > 0 ? new CampoAccionIaDto[] { new() { Etiqueta = "Ya tiene cita", Valor = string.Join("; ", otrasCitas) } } : [],
                new() { Etiqueta = "Correo al tutor", Valor = string.IsNullOrWhiteSpace(payload.Email) ? "No tiene correo registrado" : $"Al guardar se programa una confirmación a {payload.Email}" }
            ],
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions),
            Estado = "PENDIENTE"
        };

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var mod = knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos);
        if (mod is not null) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));

        var jsonModelo = JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó una tarjeta de confirmación para agendar la cita. Pide al usuario que revise los datos y pulse 'Confirmar y guardar'. NO afirmes que la cita ya fue agendada.",
            tarjeta = accion.Campos
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarAgendarCitaAsync(string payloadJson, int idEmpresa, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
        {
            return new ResultadoAccionIaDto
            {
                Exito = false,
                Estado = "ERROR",
                Mensaje = "Tu rol ya no tiene permiso para agendar citas en /admision/citas."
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
            Mensaje = $"Cita #{idCita} agendada para {payload.Mascota} el {payload.Fecha} a las {payload.Hora} ({FormatearModalidad(payload.Modalidad)}).",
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
        var productos = await catalogoService.ObtenerProductosAsync();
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

    private async Task<string> EtiquetaIvaActualAsync(CatalogoOperativoDto producto)
    {
        if (producto.CodigoImpuesto != "2" || string.IsNullOrWhiteSpace(producto.PorcentajeImpuesto)) return "0%";
        var tarifas = await catalogoService.ObtenerTarifasIvaAsync();
        var valor = ValorTarifa(tarifas.FirstOrDefault(t => t.Codigo.Trim() == producto.PorcentajeImpuesto.Trim())?.Valor);
        return valor is null ? producto.PorcentajeImpuesto : $"{valor.Value:0.##}%";
    }

    /// <summary>Localiza un registro del catálogo por idProducto o por nombre/código; si es ambiguo, devuelve las opciones.</summary>
    private async Task<(CatalogoOperativoDto? Registro, string Error)> BuscarRegistroCatalogoAsync(JsonElement args, string accion)
    {
        var productos = await catalogoService.ObtenerProductosAsync();
        int? idProducto = LeerInt(args, "idProducto");
        var buscar = LeerTexto(args, "buscar");

        CatalogoOperativoDto? registro;
        if (idProducto is > 0)
        {
            registro = productos.FirstOrDefault(p => p.Id == idProducto.Value);
        }
        else if (!string.IsNullOrWhiteSpace(buscar))
        {
            var norm = NormalizarNombreProducto(buscar);
            var exactos = productos.Where(p => p.Estado != "I" &&
                (NormalizarNombreProducto(p.Descripcion) == norm ||
                 string.Equals(p.Codigo.Trim(), buscar.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
            var candidatos = exactos.Count > 0
                ? exactos
                : productos.Where(p => p.Estado != "I" && NormalizarNombreProducto(p.Descripcion).Contains(norm, StringComparison.Ordinal)).ToList();
            if (candidatos.Count > 1)
            {
                var lista = string.Join("; ", candidatos.Take(8).Select(p =>
                    $"{p.Descripcion} (código interno {p.Id}, {(p.EsServicio ? "servicio" : "producto")}, {p.FactorConversion:0.####} {p.UnidadMedida}, ${p.Precio:F2})"));
                return (null, $"Hay varios registros que coinciden: {lista}. Pregunta al usuario cuál {accion} y usa su idProducto.");
            }
            registro = candidatos.FirstOrDefault();
        }
        else
        {
            return (null, $"Indica el código interno (idProducto) o el nombre del registro a {accion}.");
        }

        return registro is null
            ? (null, "No se encontró ese producto o servicio en el catálogo de la empresa activa.")
            : (registro, string.Empty);
    }

    private async Task<ResultadoEjecucionToolIa> ProponerDesactivarProductoAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        var (actual, errorBusqueda) = await BuscarRegistroCatalogoAsync(args, "desactivar");
        if (actual is null)
            return RespuestaError(errorBusqueda);

        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return RespuestaSinPermiso($"Tu rol actual no tiene permiso para desactivar registros en /{ruta}.");
        if (actual.Estado == "I")
            return RespuestaError($"'{actual.Descripcion}' (código interno {actual.Id}) ya está inactivo.");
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

        return new ResultadoEjecucionToolIa(jsonModelo, [], accion);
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
            return Error($"Tu rol ya no tiene permiso para desactivar registros en /{ruta}.");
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

    private async Task<ResultadoEjecucionToolIa> ProponerEditarProductoAsync(JsonElement args, PermisosNavegacion permisos)
    {
        var (actual, errorBusqueda) = await BuscarRegistroCatalogoAsync(args, "modificar");
        if (actual is null)
            return RespuestaError(errorBusqueda);

        var ruta = actual.EsServicio ? "administracion/servicios" : "administracion/productos";
        if (!PuedeModificarCatalogo(permisos, ruta))
            return RespuestaSinPermiso($"Tu rol actual no tiene permiso para modificar registros en /{ruta}.");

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
            return RespuestaError("Los datos indicados son iguales a los actuales; no hay cambios que guardar.");

        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_editar_producto",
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

        return new ResultadoEjecucionToolIa(jsonModelo, enlaces, accion);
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
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = $"Tu rol ya no tiene permiso para modificar registros en /{ruta}." };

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
        var categorias = await catalogoService.ObtenerCategoriasAsync();
        var subcategorias = await catalogoService.ObtenerSubcategoriasAsync();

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
        var consulta = LeerTexto(args, "consulta");
        var modulos = knowledgeCatalog.BuscarModulosPermitidos(consulta, permisos, maxResultados: 5);

        if (modulos.Count == 0)
        {
            var payloadVacio = JsonSerializer.Serialize(new
            {
                encontrado = false,
                mensaje = "No se encontró un módulo coincidente al que tu rol actual tenga acceso. Indica al usuario que puede solicitar el permiso al administrador si necesita esa pantalla.",
                modulos = Array.Empty<object>()
            }, JsonOptions);

            return Task.FromResult(new ResultadoEjecucionToolIa(payloadVacio, []));
        }

        var enlaces = modulos
            .Take(3)
            .Select(m => AsistenteIaKnowledgeCatalog.CrearEnlace(m))
            .ToList();

        var payload = JsonSerializer.Serialize(new
        {
            encontrado = true,
            modulos = modulos.Select(m => new
            {
                m.Nombre,
                m.Categoria,
                m.Ruta,
                m.Descripcion,
                m.ComoUsarlo
            })
        }, JsonOptions);

        return Task.FromResult(new ResultadoEjecucionToolIa(payload, enlaces));
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarBuscarPacienteOTutorAsync(JsonElement args, PermisosNavegacion permisos)
    {
        bool permitido = TieneAlgunPermiso(permisos,
            "admision/clientes-pacientes", "admision/ordenes", "admision/citas",
            "consulta/fichamedica", "consulta/historial", "consulta/imprimir-fichas", "kardex/ordenes");

        if (!permitido)
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar pacientes o tutores.");

        var texto = LeerTexto(args, "texto");
        if (string.IsNullOrWhiteSpace(texto))
            return RespuestaError("Indica el nombre de la mascota, apellido del tutor, cédula o NHCL para realizar la búsqueda.");

        var coincidencias = await admisionService.BuscarMascotasAsync(texto);
        var mascotas = coincidencias.Take(10).ToList();
        var tutores = mascotas.Count < 5
            ? (await admisionService.BuscarClientesAsync(texto)).Take(5).ToList()
            : [];

        var enlaces = new List<EnlaceNavegacionIaDto>();
        bool puedeHistorial = knowledgeCatalog.PermiteRuta(permisos, "consulta/historial");
        bool puedeFicha = knowledgeCatalog.PermiteRuta(permisos, "consulta/fichamedica");
        bool puedeClientes = knowledgeCatalog.PermiteRuta(permisos, "admision/clientes-pacientes");

        var pacientesDto = mascotas.Select(m =>
        {
            string? rutaPaciente = puedeHistorial
                ? $"/consulta/historial/{m.MasNhcl}"
                : puedeFicha
                    ? $"/consulta/fichamedica/paciente/{m.MasNhcl}"
                    : puedeClientes
                        ? "/admision/clientes-pacientes"
                        : null;

            if (!string.IsNullOrWhiteSpace(rutaPaciente) && enlaces.Count < MaxEnlacesPacientes &&
                enlaces.All(e => !string.Equals(e.Ruta, rutaPaciente, StringComparison.OrdinalIgnoreCase)))
            {
                bool esExpediente = puedeHistorial || puedeFicha;
                enlaces.Add(new EnlaceNavegacionIaDto
                {
                    Titulo = esExpediente ? m.MasNombre : "Ir a Clientes, tutores y mascotas",
                    NombreModulo = puedeHistorial ? "Expediente clínico" : "Clientes y pacientes",
                    Ruta = rutaPaciente,
                    Descripcion = $"Tutor: {m.ClienteNombre}",
                    Detalle = esExpediente
                        ? string.Join(" · ", new[] { m.EspecieDescripcion, m.MasFolioEmpresa > 0 ? $"NHCL {m.MasFolioEmpresa}" : null }.Where(x => !string.IsNullOrWhiteSpace(x)))
                        : string.Empty,
                    Icono = esExpediente ? "bi-journal-medical" : "bi-people"
                });
            }

            return new
            {
                nhcl = m.MasFolioEmpresa,
                mascota = m.MasNombre,
                especie = m.EspecieDescripcion,
                raza = m.RazaDescripcion,
                edad = m.EdadCalculada,
                tutor = m.ClienteNombre,
                cedulaTutor = m.ClienteCedula,
                telefonoTutor = m.ClienteTelefono,
                estadoTriaje = m.MasColorTriaje
            };
        }).ToList();

        if (enlaces.Count == 0 && puedeClientes)
        {
            var mod = knowledgeCatalog.ObtenerPorRutaPermitida("admision/clientes-pacientes", permisos);
            if (mod is not null)
                enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));
        }

        var payload = JsonSerializer.Serialize(new
        {
            nota = enlaces.Count > 0
                ? "La interfaz ya muestra un botón por cada paciente para abrir su expediente. No escribas URLs ni enlaces."
                : null,
            totalPacientes = coincidencias.Count >= 100 ? "100 o más" : coincidencias.Count.ToString(CultureInfo.InvariantCulture),
            aclaracion = coincidencias.Count > pacientesDto.Count
                ? "Se muestran los 10 pacientes registrados más recientemente. Para llegar a uno anterior, busca por nombre más exacto, tutor, cédula o NHCL."
                : null,
            pacientes = pacientesDto,
            tutores = tutores.Select(t => new
            {
                idCliente = t.PaCodigo,
                nombre = t.NombreCompleto,
                documento = t.PaCedula,
                movil = t.PaMovil,
                email = t.PaEmail
            })
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(payload, enlaces);
    }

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
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para preparar indicaciones de alta ni epicrisis.");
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
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar el historial clínico de los pacientes.");

        int folioNhcl = LeerInt(args, "nhcl") ?? 0;
        int nhcl = 0;
        int? idOrden = null;
        if (LeerInt(args, "numeroOrden") is > 0 and var numeroOrden)
        {
            // La orden manda: si el modelo envió además un NHCL, se usa el paciente real de la orden.
            var (orden, error) = await ResolverOrdenAsync(args, numeroOrden);
            if (orden is null) return RespuestaError(error);
            (idOrden, nhcl) = (orden.IdOrden, orden.Nhcl);
        }
        else if (folioNhcl > 0)
        {
            nhcl = await folios.ResolverIdAsync("NHCL", folioNhcl);
            if (nhcl <= 0)
                return RespuestaError($"No existe un paciente con NHCL {folioNhcl} en la empresa activa. Búscalo por nombre con buscar_paciente_o_tutor.");
        }
        if (nhcl <= 0)
            return RespuestaError("Indica el NHCL del paciente o el número de la orden.");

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
        bool permitido = TieneAlgunPermiso(permisos,
            "administracion/productos", "administracion/servicios", "administracion/catalogos-operativos",
            "contabilidad/inventarios", "farmacia", "facturacion/nueva", "facturacion/proformas",
            "consulta/recetario", "consulta/fichamedica", "admision/ordenes");

        if (!permitido)
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar el catálogo de productos, servicios o inventario.");

        var texto = LeerTexto(args, "texto");
        var tipoRaw = LeerTexto(args, "tipo").Trim().ToUpperInvariant();
        string tipoFiltro = tipoRaw is "B" or "S" ? tipoRaw : "TODOS";

        var productos = await catalogoService.ObtenerProductosAsync();
        var itemsFiltrados = productos
            .Where(p => p.Estado == "A")
            .Where(p => tipoFiltro == "TODOS" || (tipoFiltro == "S" ? p.EsServicio : !p.EsServicio))
            .ToList();

        List<ServicioCompartidoDto> consultasDefault = tipoFiltro != "B"
            ? await catalogoService.ObtenerConsultasDefaultAsync()
            : [];

        // Varias alternativas separadas por coma/punto y coma/barra: coincide si cumple cualquiera
        // (dentro de cada alternativa deben estar todas sus palabras).
        var alternativas = texto
            .Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(TokenizarFiltro)
            .Where(t => t.Count > 0)
            .ToList();

        bool Coincide(string? nombre, string? codigo, string? grupo, string? subgrupo)
        {
            if (alternativas.Count == 0) return true;
            var combinado = AsistenteIaKnowledgeCatalog.Normalizar($"{nombre} {codigo} {grupo} {subgrupo}");
            return alternativas.Any(tokens => tokens.All(t => combinado.Contains(t, StringComparison.Ordinal)));
        }

        var bienesYServicios = itemsFiltrados
            .Where(p => Coincide(p.Descripcion, p.Codigo, p.Grupo, p.Subgrupo))
            .ToList();
        // Antes se cortaba en 15 sin avisar y la IA presentaba la lista como completa.
        int limite = alternativas.Count > 1 ? 30 : 40;
        int totalCoincidencias = bienesYServicios.Count;
        bienesYServicios = bienesYServicios.Take(limite).ToList();

        var consultasCoincidentes = consultasDefault
            .Where(c => Coincide(c.Nombre, c.CodigoPrincipal, c.Grupo, c.Subgrupo))
            .Take(10)
            .ToList();

        var codigosBienes = bienesYServicios.Where(p => !p.EsServicio).Select(p => p.Id).Distinct().ToArray();
        Dictionary<int, (decimal StockSucursalActual, decimal StockTotalEmpresa)> stockPorProducto = [];

        if (codigosBienes.Length > 0)
        {
            int? idSucursalActiva = session.Localidad > 0
                ? await sql.QueryFirstOrDefaultAsync<int?>(
                    "SELECT idSucursal FROM dbo.vt_localidades WHERE loc_id = @Loc AND idEmpresa = @Empresa",
                    new { Loc = session.Localidad, Empresa = idEmpresa })
                : null;

            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            var existencias = await db.EContaxInventarioExistencias.AsNoTracking()
                .Where(e => e.IdEmpresa == idEmpresa && codigosBienes.Contains(e.CodigoProducto))
                .Select(e => new { e.CodigoProducto, e.IdSucursal, e.StockActual, e.StockReservado })
                .ToListAsync(cancellationToken);

            stockPorProducto = existencias
                .GroupBy(e => e.CodigoProducto)
                .ToDictionary(g => g.Key, g =>
                {
                    decimal totalEmpresa = g.Sum(x => Math.Max(0m, x.StockActual - x.StockReservado));
                    decimal sucursalActual = idSucursalActiva is > 0
                        ? g.Where(x => x.IdSucursal == idSucursalActiva.Value)
                            .Sum(x => Math.Max(0m, x.StockActual - x.StockReservado))
                        : totalEmpresa;
                    return (Math.Round(sucursalActual, 2), Math.Round(totalEmpresa, 2));
                });
        }

        var resultados = new List<object>();

        foreach (var c in consultasCoincidentes)
        {
            resultados.Add(new
            {
                codigo = c.CodigoPrincipal ?? "CONS",
                descripcion = c.Nombre,
                tipo = "Servicio (Consulta)",
                precio = c.Precio ?? 0m,
                ivaPorcentaje = c.PorcentajeImpuesto ?? "15",
                categoria = c.Grupo ?? "Servicios",
                subcategoria = c.Subgrupo ?? "Consultas",
                unidadMedida = "SERVICIO",
                controlaInventario = false,
                stockSucursalActual = (decimal?)null,
                stockTotalEmpresa = (decimal?)null
            });
        }

        foreach (var p in bienesYServicios)
        {
            var stock = !p.EsServicio && stockPorProducto.TryGetValue(p.Id, out var s)
                ? s
                : (0m, 0m);

            resultados.Add(new
            {
                codigo = string.IsNullOrWhiteSpace(p.Codigo) ? p.Id.ToString(CultureInfo.InvariantCulture) : p.Codigo,
                descripcion = p.Descripcion,
                tipo = p.EsServicio ? "Servicio" : "Producto / Bien",
                precio = p.Precio ?? 0m,
                ivaPorcentaje = p.PorcentajeImpuesto,
                categoria = p.Grupo,
                subcategoria = p.Subgrupo,
                unidadMedida = p.UnidadMedida,
                controlaInventario = !p.EsServicio && p.Inventario,
                stockSucursalActual = p.EsServicio ? (decimal?)null : stock.Item1,
                stockTotalEmpresa = p.EsServicio ? (decimal?)null : stock.Item2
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

        if (consultasCoincidentes.Count > 0 || tipoFiltro == "S")
            AgregarSiPermitido("administracion/servicios");
        if (bienesYServicios.Any(b => !b.EsServicio) || tipoFiltro == "B")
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

        var payload = JsonSerializer.Serialize(new
        {
            sucursalActiva = session.LocalidadDescripcion,
            totalResultados = totalCoincidencias + consultasCoincidentes.Count,
            mostrados = resultados.Count,
            aviso = totalCoincidencias > limite
                ? $"Solo se muestran {resultados.Count} de {totalCoincidencias + consultasCoincidentes.Count}. Dilo y ofrece afinar la búsqueda: no la presentes como lista completa."
                : null,
            items = resultados
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(payload, enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarCitasAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!TieneAlgunPermiso(permisos, "admision/citas", "programacion/clinica"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar la agenda de citas.");

        var hoyClinica = DateTime.UtcNow.AddHours(-5).Date;
        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var fechaInicio) || !LeerFecha(LeerTexto(args, "fechaFin"), out var fechaFin))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");

        const int citasPorPagina = 25;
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

        var filtradas = citas
            .Where(c => c.CiEstado != "I" && (paciente.Length == 0 || ContieneTexto(c.CiNombreMas, paciente) || ContieneTexto(c.CiNombre, paciente)))
            .ToList(); // El servicio ya las devuelve por fecha y hora.
        if (LeerTexto(args, "ordenarPor") == "mas_recientes") filtradas.Reverse();

        var items = filtradas
            .Skip((pagina - 1) * citasPorPagina)
            .Take(citasPorPagina)
            .Select(c => new
            {
                idCita = c.CiId,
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
            nota = "No incluye citas anuladas; revisa el estado de cada una.",
            totalCitas = filtradas.Count,
            pagina,
            mostradas = items.Count,
            hayMas = filtradas.Count > pagina * citasPorPagina,
            citas = items
        }, JsonOptions);

        return new ResultadoEjecucionToolIa(payload, enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarOrdenesAsync(
        JsonElement args,
        int idEmpresa,
        PermisosNavegacion permisos)
    {
        bool permitido = TieneAlgunPermiso(permisos,
            "admision/ordenes", "kardex/ordenes", "admision/triaje",
            "consulta/fichamedica", "hospitalizacion/ficha", "facturacion/proformas");

        if (!permitido)
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar órdenes de atención.");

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
            ContieneTexto(a.Orden.Medico, filtro) || ContieneTexto(a.Orden.Turno, filtro) ||
            foliosOrden.GetValueOrDefault(a.Orden.IdOrden)?.Folio.ToString(CultureInfo.InvariantCulture) == filtro).ToList();

        var enlaces = new List<EnlaceNavegacionIaDto>();
        var modKardex = knowledgeCatalog.ObtenerPorRutaPermitida("kardex/ordenes", permisos);
        var modAdmision = knowledgeCatalog.ObtenerPorRutaPermitida("admision/ordenes", permisos);
        if (modKardex is not null) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(modKardex));
        if (modAdmision is not null && enlaces.Count < 2) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(modAdmision));

        const int maxMostradas = 40;
        var payload = JsonSerializer.Serialize(new
        {
            sucursal = alcance.Nombre,
            alcance = soloPropias ? "El rol médico ve sus órdenes, los procedimientos y la cola de hospitalización y cirugía." : null,
            totalOrdenesActivas = activas.Select(a => a.Orden.IdOrden).Distinct().Count(),
            cantidadPorEstado = porEstado.ToDictionary(e => e.Titulo, e => e.Ordenes.Count),
            filtro = filtro.Length > 0 ? filtro : null,
            coincidenConElFiltro = filtro.Length > 0 ? coincidentes.Select(a => a.Orden.IdOrden).Distinct().Count() : (int?)null,
            nota = filtro.Length > 0 && coincidentes.Count == 0
                ? "Ninguna orden activa coincide con el filtro, pero eso NO significa que no haya órdenes activas ni que la orden no exista: si es un número de orden, usa resumir_historial_paciente con numeroOrden."
                : null,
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

        return new ResultadoEjecucionToolIa(payload, enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarBuscarOrdenesAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!TieneAlgunPermiso(permisos, "admision/ordenes", "kardex/ordenes", "admision/triaje",
                "consulta/fichamedica", "hospitalizacion/ficha", "facturacion/proformas"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar órdenes de atención.");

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
        int limite = Math.Clamp(LeerInt(args, "limite") ?? 10, 1, 40);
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

        return new ResultadoEjecucionToolIa(payload, []);
    }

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

    private ResultadoEjecucionToolIa RespuestaError(string mensaje) =>
        new(JsonSerializer.Serialize(new { error = true, mensaje }, JsonOptions), []);

    private ResultadoEjecucionToolIa RespuestaSinPermiso(string mensaje) =>
        new(JsonSerializer.Serialize(new { permitido = false, mensaje }, JsonOptions), []);

    private static string LeerTexto(JsonElement root, string propiedad) =>
        root.ValueKind == JsonValueKind.Object &&
        root.TryGetProperty(propiedad, out var el) &&
        el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? string.Empty).Trim()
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

    private static bool EsNinguno(string texto) => AsistenteIaKnowledgeCatalog.Normalizar(texto).Trim() is
        "ninguno" or "ninguna" or "no" or "nadie" or "sin" or "sin anestesiologo" or "sin circulante" or "no habra" or "no hay";

    private static string NombrePersona(SelectorClinicoDto p) =>
        p.Descripcion.Replace(" (Médico)", string.Empty).Replace(" (Auxiliar)", string.Empty).Trim();

    private static string ListaPersonas(IEnumerable<SelectorClinicoDto> personas) =>
        string.Join(", ", personas.Select(p => p.Descripcion));

    /// <summary>Busca a una persona por su nombre: primero exacto y luego por todas las palabras.</summary>
    private static List<SelectorClinicoDto> BuscarPersona(IEnumerable<SelectorClinicoDto> personas, string nombre)
    {
        var lista = personas.ToList();
        var exactos = lista.Where(p => MismoTexto(NombrePersona(p), nombre.Trim())).ToList();
        if (exactos.Count > 0) return exactos;
        var palabras = nombre.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.ToLowerInvariant() is not ("dr" or "dra" or "doctor" or "doctora" or "medico" or "médico" or "auxiliar")).ToArray();
        return palabras.Length == 0 ? [] : lista.Where(p => palabras.All(w => ContieneTexto(p.Descripcion, w))).ToList();
    }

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

    private ResultadoEjecucionToolIa PreguntarPasoCirugia(int paso, List<string> preguntas) =>
        new(JsonSerializer.Serialize(new
        {
            estado = "FALTAN_DATOS",
            paso = $"{paso} de 4",
            mensaje = "Todavía no hay tarjeta. Haz estas preguntas al usuario juntas, mostrando sus opciones tal cual. No elijas por él ni supongas respuestas. Cuando conteste, vuelve a llamar a proponer_programar_cirugia con TODOS los datos ya dados en esta conversación más los nuevos.",
            preguntas
        }, JsonOptions), []);

    private async Task<ResultadoEjecucionToolIa> ProponerProgramarCirugiaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "programacion/clinica"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para programar cirugías (Programación clínica).");
        int loc = session.Localidad;
        if (loc <= 0) return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        var ahora = DateTime.UtcNow.AddHours(-5);

        // Paso 1: paciente, cirugía y fecha.
        var preguntas = new List<string>();
        int folioNhcl = LeerInt(args, "nhcl") ?? 0;
        if (folioNhcl <= 0) preguntas.Add("¿Para qué mascota es la cirugía?");

        var procTexto = LeerTexto(args, "procedimiento");
        var catalogo = await gestionService.BuscarProcedimientosAsync(string.Empty);
        SelectorClinicoDto? procedimiento = null;
        string Opciones(IEnumerable<SelectorClinicoDto> items, int max) =>
            string.Join(", ", items.Take(max).Select(p => p.Descripcion)) + (items.Count() > max ? " y más" : string.Empty);
        if (procTexto.Length == 0)
            preguntas.Add($"¿Qué cirugía se le hará? Del catálogo: {Opciones(catalogo, 60)}.");
        else
        {
            var exactos = catalogo.Where(p => MismoTexto(p.Descripcion, procTexto)).ToList();
            var tokens = TokenizarFiltro(procTexto);
            var parecidos = exactos.Count > 0 ? exactos
                : catalogo.Where(p => tokens.All(t => AsistenteIaKnowledgeCatalog.Normalizar(p.Descripcion).Contains(t, StringComparison.Ordinal))).ToList();
            if (parecidos.Count == 1) procedimiento = parecidos[0];
            else if (parecidos.Count > 1) preguntas.Add($"¿Cuál de estas cirugías es? {Opciones(parecidos, 30)}.");
            else preguntas.Add($"No encontré «{procTexto}» en el catálogo de cirugías. ¿Cuál es? Opciones: {Opciones(catalogo, 60)}.");
        }

        var fechaTexto = LeerTexto(args, "fecha");
        var fecha = fechaTexto.Length > 0 ? ParsearFecha(fechaTexto) : null;
        if (fechaTexto.Length == 0) preguntas.Add("¿Qué día será la cirugía?");
        else if (fecha is null) preguntas.Add("¿Qué día será la cirugía? (No entendí la fecha.)");
        else if (fecha.Value.Date < ahora.Date) preguntas.Add($"El {FechaConDia(fecha.Value)} ya pasó. ¿Qué día será la cirugía?");
        if (preguntas.Count > 0) return PreguntarPasoCirugia(1, preguntas);

        int nhcl = await folios.ResolverIdAsync("NHCL", folioNhcl);
        if (nhcl <= 0 || !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, session, nhcl))
            return RespuestaError($"No existe un paciente con NHCL {folioNhcl} en la empresa activa. Búscalo por nombre con buscar_paciente_o_tutor.");
        var paciente = await sql.QueryFirstOrDefaultAsync<(string Mascota, bool Fallecido)?>(
            "SELECT RTRIM(ISNULL(mas_nombre,'')), CAST(ISNULL(fallecido,0) AS bit) FROM dbo.vt_pacientes WHERE mas_nhcl = @Nhcl", new { Nhcl = nhcl });
        if (paciente is null) return RespuestaError("No se encontraron los datos del paciente.");
        if (paciente.Value.Fallecido) return RespuestaError($"{paciente.Value.Mascota} consta como fallecido: no se puede programar una cirugía.");
        var dia = fecha!.Value.Date;

        // Quién puede participar: mismas reglas que Programación clínica.
        var personal = await gestionService.ObtenerMedicosAsync();
        var asignadas = (await gestionService.ObtenerLocalidadesAsignadasMedicosAsync())
            .GroupBy(a => a.IdUsuario).ToDictionary(g => g.Key, g => g.Select(a => a.IdLocalidad).ToHashSet());
        static bool EsAuxiliar(SelectorClinicoDto p) => p.Rol is "Auxiliar" or "Enfermero"
            || p.Descripcion.Contains("Auxiliar", StringComparison.OrdinalIgnoreCase) || p.Descripcion.Contains("Enfermería", StringComparison.OrdinalIgnoreCase);
        var cirujanos = personal.Where(p => !EsAuxiliar(p) && asignadas.TryGetValue(p.Id, out var l) && l.Contains(loc)).ToList();
        var personalSucursal = personal.Where(p => !asignadas.TryGetValue(p.Id, out var l) || l.Count == 0 || l.Contains(loc)).ToList();
        if (cirujanos.Count == 0) return RespuestaError("En esta sucursal no hay médicos asignados que puedan operar.");

        var slots = new Dictionary<int, List<SlotHorarioMedicoDto>>();
        foreach (var c in cirujanos) slots[c.Id] = await admisionService.ObtenerSlotsHorarioMedicoAsync(c.Id, dia, loc);
        var libres = cirujanos.ToDictionary(c => c.Id, c => HorasLibres(slots[c.Id], dia, ahora));
        // La lista de personal siempre incluye al usuario conectado. Un administrador sin turno ese día no es personal
        // del quirófano: no se ofrece para ningún papel.
        if (session.EsAdministrador && !(libres.TryGetValue(session.IdUser, out var libresAdmin) && libresAdmin.Count > 0))
        {
            cirujanos.RemoveAll(p => p.Id == session.IdUser);
            personalSucursal.RemoveAll(p => p.Id == session.IdUser);
        }
        var conHoras = cirujanos.Where(c => libres[c.Id].Count > 0).ToList();
        string CirujanosLibres() => string.Join("; ", conHoras.Select(c => $"{c.Descripcion}: {ResumirHoras(libres[c.Id])}"));
        string resumenPaso1 = $"{paciente.Value.Mascota}, {procedimiento!.Descripcion}, {FechaConDia(dia)}";

        // Paso 2: cirujano.
        if (conHoras.Count == 0)
            return RespuestaError($"El {FechaConDia(dia)} ningún cirujano de {session.LocalidadDescripcion} tiene horas libres. Pregunta por otro día.");
        var cirujanoTexto = LeerTexto(args, "cirujano");
        SelectorClinicoDto? cirujano = null;
        if (cirujanoTexto.Length == 0)
            return PreguntarPasoCirugia(2, [$"Para {resumenPaso1}: ¿quién será el cirujano principal? Con horas libres ese día: {CirujanosLibres()}."]);
        var halladosCir = BuscarPersona(cirujanos, cirujanoTexto);
        if (halladosCir.Count != 1)
            return PreguntarPasoCirugia(2, [halladosCir.Count > 1
                ? $"Hay varios con ese nombre: {ListaPersonas(halladosCir)}. ¿Cuál será el cirujano?"
                : $"«{cirujanoTexto}» no puede operar en esta sucursal. ¿Quién será el cirujano? Con horas libres: {CirujanosLibres()}."]);
        cirujano = halladosCir[0];
        if (libres[cirujano.Id].Count == 0)
            return PreguntarPasoCirugia(2, [$"{NombrePersona(cirujano)} no tiene horas libres el {FechaConDia(dia)}. ¿Otro cirujano u otro día? Con horas libres: {CirujanosLibres()}."]);

        // Paso 3: horario.
        string Normalizar(string h) => TimeSpan.TryParse(h, CultureInfo.InvariantCulture, out var t) ? $"{(int)t.TotalHours:D2}:{t.Minutes:D2}" : h;
        var inicio = Normalizar(LeerTexto(args, "horaInicio"));
        var fin = Normalizar(LeerTexto(args, "horaFin"));
        var libresCirujano = libres[cirujano.Id];
        if (inicio.Length == 0)
            return PreguntarPasoCirugia(3, [$"¿A qué hora empieza y a qué hora termina? {NombrePersona(cirujano)} está libre el {FechaConDia(dia)}: {ResumirHoras(libresCirujano)}."]);
        if (!libresCirujano.Contains(inicio))
            return PreguntarPasoCirugia(3, [$"{NombrePersona(cirujano)} no está libre a las {inicio}. ¿A qué hora empieza? Libre: {ResumirHoras(libresCirujano)}."]);
        var fines = HorasFinCirugia(slots[cirujano.Id], inicio);
        if (fines.Count == 0)
            return PreguntarPasoCirugia(3, [$"No se puede empezar a las {inicio}. ¿Otra hora? Libre: {ResumirHoras(libresCirujano)}."]);
        string OpcionesFin() => $"de {fines[0]} a {fines[^1]} (cada 30 min; después del fin de su turno cuenta como hora extra)";
        if (fin.Length == 0)
            return PreguntarPasoCirugia(3, [$"Empieza a las {inicio}. ¿A qué hora termina? Puede terminar {OpcionesFin()}."]);
        if (!fines.Contains(fin))
            return PreguntarPasoCirugia(3, [$"No puede terminar a las {fin}. Si empieza a las {inicio}, puede terminar {OpcionesFin()}. ¿A qué hora termina?"]);
        var tIni = TimeSpan.Parse(inicio, CultureInfo.InvariantCulture);
        var tFin = TimeSpan.Parse(fin, CultureInfo.InvariantCulture);

        // Paso 4: equipo y sala.
        preguntas = [];
        var ayudantes = personalSucursal.Where(p => p.Id != cirujano.Id).ToList();
        SelectorClinicoDto? ayudante = null;
        var ayudanteTexto = LeerTexto(args, "ayudante");
        if (ayudanteTexto.Length == 0)
            preguntas.Add($"¿Quién será el ayudante? Es obligatorio y distinto del cirujano. Opciones: {ListaPersonas(ayudantes)}.");
        else
        {
            var h = BuscarPersona(ayudantes, ayudanteTexto);
            if (h.Count == 1) ayudante = h[0];
            else preguntas.Add(h.Count > 1 ? $"Hay varios con ese nombre: {ListaPersonas(h)}. ¿Cuál será el ayudante?"
                : $"«{ayudanteTexto}» no puede ser ayudante (debe ser personal de la sucursal y distinto del cirujano). Opciones: {ListaPersonas(ayudantes)}.");
        }

        var salas = (await gestionService.ObtenerSalasQuirofanoAsync()).Where(s => s.Activa && s.IdLocalidad == loc).ToList();
        var cirugiasDia = (await gestionService.ObtenerCirugiasAsync(dia, dia)).Where(c => c.Estado == "A" && c.IdLocalidad == loc
            && TimeSpan.TryParse(c.HoraInicio, out var ci) && TimeSpan.TryParse(c.HoraFin, out var cf) && ci < tFin && cf > tIni).ToList();
        var salasLibres = salas.Where(s => !cirugiasDia.Any(c => c.IdSala == s.Id || c.IdSala is null)).ToList();
        SalaQuirofanoDto? sala = null;
        if (salas.Count > 0)
        {
            if (salasLibres.Count == 0)
                return PreguntarPasoCirugia(3, [$"Todas las salas de quirófano están ocupadas de {inicio} a {fin}. ¿Otra hora u otro día?"]);
            var salaTexto = LeerTexto(args, "sala");
            string listaSalas = string.Join(", ", salasLibres.Select(s => $"{s.Codigo} ({s.Piso})"));
            if (salaTexto.Length == 0) preguntas.Add($"¿En qué sala de quirófano? Libres en ese horario: {listaSalas}.");
            else
            {
                var hs = salasLibres.Where(s => MismoTexto(s.Codigo, salaTexto)).ToList();
                if (hs.Count == 0) hs = salasLibres.Where(s => ContieneTexto(s.Codigo, salaTexto) || ContieneTexto($"{s.Codigo} {s.Piso}", salaTexto)).ToList();
                if (hs.Count == 1) sala = hs[0];
                else preguntas.Add($"¿En qué sala? Libres de {inicio} a {fin}: {listaSalas}.");
            }
        }
        else if (cirugiasDia.Count > 0)
            return PreguntarPasoCirugia(3, [$"El quirófano ya está ocupado de {inicio} a {fin} en esta sucursal. ¿Otra hora u otro día?"]);

        // Opcionales: anestesiólogo y circulante. Se preguntan una vez; si el usuario responde uno, el otro queda sin asignar.
        var anestTexto = LeerTexto(args, "anestesiologo");
        var circTexto = LeerTexto(args, "circulante");
        var interTexto = LeerTexto(args, "intermitentes");
        var anestesiologos = new List<SelectorClinicoDto>();
        // Cada persona cumple un solo papel: quien ya es ayudante no se ofrece como anestesiólogo ni circulante.
        foreach (var c in cirujanos.Where(c => c.Id != cirujano.Id && c.Id != ayudante?.Id))
            if (LibreEnRango(slots[c.Id], tIni, tFin)) anestesiologos.Add(c);
        var circulantes = personalSucursal.Where(p => p.Id != cirujano.Id && p.Id != ayudante?.Id).ToList();
        SelectorClinicoDto? anestesiologo = null, circulante = null;
        if (anestTexto.Length == 0 && circTexto.Length == 0 && interTexto.Length == 0)
            preguntas.Add($"¿Habrá anestesiólogo, circulante o personal intermitente (rotativo o de apoyo)? Son opcionales: si no, responde 'ninguno'. Anestesiólogos libres en ese horario: {(anestesiologos.Count > 0 ? ListaPersonas(anestesiologos) : "ninguno")}. Circulantes: {ListaPersonas(circulantes)}. Intermitentes: nombres libres.");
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
                else preguntas.Add($"«{anestTexto}» no está libre como anestesiólogo de {inicio} a {fin}. Libres: {(anestesiologos.Count > 0 ? ListaPersonas(anestesiologos) : "ninguno")}. ¿Quién, o ninguno?");
            }
            if (circTexto.Length > 0 && !EsNinguno(circTexto))
            {
                var h = BuscarPersona(circulantes, circTexto);
                if (h.Count == 1) circulante = h[0];
                else preguntas.Add($"«{circTexto}» no puede ser circulante. Opciones: {ListaPersonas(circulantes)}. ¿Quién, o ninguno?");
            }
        }
        if (preguntas.Count > 0) return PreguntarPasoCirugia(4, preguntas);

        var payload = new PropuestaCirugiaPayload
        {
            Nhcl = nhcl, Mascota = paciente.Value.Mascota, IdProcedimiento = procedimiento.Id, Procedimiento = procedimiento.Descripcion,
            Fecha = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), HoraInicio = inicio, HoraFin = fin,
            IdMedico = cirujano.Id, IdAyudante = ayudante!.Id, IdAnestesiologo = anestesiologo?.Id, IdCirculante = circulante?.Id,
            IdSala = sala?.Id, IdLocalidad = loc,
            Intermitentes = interTexto.Length == 0 || EsNinguno(interTexto) ? null : interTexto.Trim()[..Math.Min(250, interTexto.Trim().Length)]
        };
        // Pasa del final de su turno: la pantalla lo marca como hora extra.
        var finTurno = slots[cirujano.Id].Select(s => TimeSpan.TryParse(s.Hora, out var h) ? h : TimeSpan.Zero).DefaultIfEmpty().Max() + TimeSpan.FromMinutes(30);
        bool horaExtra = tFin > finTurno;
        var accion = new AccionPendienteIaDto
        {
            ToolName = "proponer_programar_cirugia",
            Titulo = "Confirmar programación de cirugía",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos =
            [
                new() { Etiqueta = "Paciente", Valor = $"{payload.Mascota} (NHCL {folioNhcl})" },
                new() { Etiqueta = "Cirugía", Valor = payload.Procedimiento },
                new() { Etiqueta = "Fecha y horario", Valor = $"{FechaConDia(dia)}, de {inicio} a {fin}" + (horaExtra ? " (incluye hora extra)" : string.Empty) },
                new() { Etiqueta = "Cirujano", Valor = NombrePersona(cirujano) },
                new() { Etiqueta = "Ayudante", Valor = NombrePersona(ayudante) },
                new() { Etiqueta = "Anestesiólogo", Valor = anestesiologo is null ? "Sin asignar" : NombrePersona(anestesiologo) },
                new() { Etiqueta = "Circulante", Valor = circulante is null ? "Sin asignar" : NombrePersona(circulante) },
                new() { Etiqueta = "Intermitentes", Valor = payload.Intermitentes ?? "Ninguno" },
                .. sala is not null ? new CampoAccionIaDto[] { new() { Etiqueta = "Sala", Valor = $"{sala.Codigo} ({sala.Piso})" } } : [],
                new() { Etiqueta = "Al guardar", Valor = "Se crea la orden de quirófano y pasa a la Bandeja de órdenes" }
            ],
            PayloadJson = JsonSerializer.Serialize(payload, JsonOptions),
            Estado = "PENDIENTE"
        };
        var enlaces = new List<EnlaceNavegacionIaDto>();
        if (knowledgeCatalog.ObtenerPorRutaPermitida("programacion/clinica", permisos) is { } mod) enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            estado = "PENDIENTE_CONFIRMACION",
            mensaje = "Se generó la tarjeta. Pide al usuario que revise los datos y pulse 'Confirmar y guardar'. NO digas que la cirugía ya quedó programada.",
            tarjeta = accion.Campos
        }, JsonOptions), enlaces, accion);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarProgramarCirugiaAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "programacion/clinica"))
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Tu rol ya no tiene permiso para programar cirugías." };
        var p = JsonSerializer.Deserialize<PropuestaCirugiaPayload>(payloadJson, JsonOptions);
        if (p is null || p.Nhcl <= 0 || ParsearFecha(p.Fecha) is not { } fecha)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Datos de la cirugía inválidos." };
        if (p.IdLocalidad != session.Localidad)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Cambiaste de sucursal: vuelve a preparar la cirugía." };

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
            Mensaje = $"Cirugía programada: {p.Procedimiento} para {p.Mascota} el {p.Fecha} de {p.HoraInicio} a {p.HoraFin}. Ya está en la Bandeja de órdenes.",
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
        public int TipoConsulta { get; set; } = 1;
    }
}
