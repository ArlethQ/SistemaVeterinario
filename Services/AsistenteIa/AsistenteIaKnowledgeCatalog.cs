using System.Globalization;
using System.Text;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

public sealed record ModuloSistemaIaItem(
    string Clave,
    string Nombre,
    string Categoria,
    string Ruta,
    string Icono,
    string Descripcion,
    string ComoUsarlo,
    string[] PalabrasClave);

public sealed class AsistenteIaKnowledgeCatalog(
    IAuthService authService,
    ILicenciaEmpresaService licencias,
    SessionStateService session)
{
    private static readonly IReadOnlyList<ModuloSistemaIaItem> Catalogo =
    [
        // General
        new("dashboard", "Dashboard", "General", "/dashboard", "bi-speedometer2",
            "Resumen general del hospital o clínica veterinaria con accesos rápidos e indicadores del día.",
            "Ingresa desde el menú lateral > General > Dashboard. Si tienes el permiso de consulta, allí también verás tus documentos electrónicos disponibles.",
            ["inicio", "panel", "resumen", "dashboard", "indicadores", "saldo", "documentos disponibles"]),
        new("suscripciones", "Planes y suscripciones", "General", "/suscripciones", "bi-credit-card",
            "Consulta el plan activo de e-ForVets, límites, módulos incluidos y renovación de suscripción.",
            "Ve a General > Planes y suscripciones para revisar o actualizar el plan de la empresa.",
            ["plan", "suscripcion", "licencia", "pago", "renovar"]),
        new("mi-perfil", "Mi perfil", "General", "/mi-perfil", "bi-person-circle",
            "Muestra tus datos y permite cargar el certificado con el que firmas documentos clínicos y el logo de los documentos. La contraseña no se cambia aquí: la cambia un administrador en Usuarios.",
            "Haz clic en tu nombre arriba a la derecha > Mi perfil.",
            ["perfil", "cuenta", "firma", "certificado", "logo"]),
        new("soporte", "Soporte técnico", "General", "/soporte", "bi-headset",
            "Tickets para pedir ayuda al equipo de e-ForVets y preguntas frecuentes del sistema.",
            "Presiona Nuevo ticket, describe el problema y adjunta una captura.",
            ["soporte", "ticket", "ayuda", "problema", "error", "preguntas frecuentes"]),
        new("feedback", "Feedback", "General", "/feedback", "bi-chat-square-text",
            "Envía sugerencias u opiniones sobre el sistema al equipo de e-ForVets.",
            "Escribe tu comentario, elige la pantalla si trata de una y presiona Enviar feedback.",
            ["feedback", "sugerencia", "opinion", "comentario", "mejora"]),

        // Admisión y Gestión
        new("admision/clientes-pacientes", "Clientes, tutores y mascotas", "Admisión y Gestión", "/admision/clientes-pacientes", "bi-people",
            "Registra y busca tutores (propietarios) y sus mascotas o fauna silvestre (NHCL, especie, raza, microchip, tipo de sangre).",
            "Busca por apellido, cédula o nombre de mascota, o crea un nuevo tutor y sus mascotas. Resumen / Historia abre el carnet preventivo, la curva de crecimiento, los apuntes y los archivos de la mascota.",
            ["cliente", "propietario", "tutor", "paciente", "mascota", "nhcl", "ficha", "especie", "raza", "microchip", "sangre", "carnet", "crecimiento"]),
        new("admision/ordenes", "Recepción de órdenes", "Admisión y Gestión", "/admision/ordenes", "bi-clipboard2-plus",
            "Crea y gestiona órdenes de atención médica, procedimientos, consultas generales, especialidades y asignación de médico.",
            "Selecciona al paciente, define especialidad/médico o procedimiento y genera el turno de atención.",
            ["orden", "nueva orden", "orden nueva", "crear orden", "orden de atencion", "recepcion", "admision", "turno", "atencion", "ingreso", "consulta"]),
        new("admision/citas", "Agenda de citas", "Admisión y Gestión", "/admision/citas", "bi-calendar2-check",
            "Agenda, confirma, reagenda o cancela citas médicas (Presencial, En línea o A domicilio) y administra bloqueos de horario.",
            "Elige sucursal, médico y fecha para visualizar los horarios disponibles y agendar la cita.",
            ["cita", "agenda", "agendar", "reagendar", "cancelar", "horario", "presencial", "online", "domicilio", "turno"]),
        new("admision/triaje", "Triaje de ingreso", "Admisión y Gestión", "/admision/triaje", "bi-heart-pulse",
            "Registra signos vitales iniciales, peso, nivel de urgencia (rojo/amarillo/verde) y procedimientos de enfermería previos a consulta.",
            "Selecciona la orden pendiente de triaje para registrar constantes vitales y enviarla al médico.",
            ["triaje", "signos", "temperatura", "peso", "urgencia", "enfermeria", "recepcion"]),
        new("seguimiento/clinico", "Seguimiento clínico", "Admisión y Gestión", "/seguimiento/clinico", "bi-activity",
            "Da seguimiento post-consulta o post-alta a pacientes y controles clínicos programados.",
            "Filtra los pacientes en seguimiento para registrar llamadas, evolución o próximos controles.",
            ["seguimiento", "control", "postoperatorio", "monitoreo", "llamada"]),
        new("gestion/recordatorios", "Recordatorios", "Admisión y Gestión", "/gestion/recordatorios", "bi-bell",
            "Centraliza recordatorios manuales y alertas automáticas de vacunas, citas, lotes por vencer, stock bajo y documentos.",
            "Revisa pendientes por prioridad o crea nuevos recordatorios asignados a un responsable.",
            ["recordatorio", "alerta", "vacuna", "aviso", "notificacion", "pendiente"]),

        // Peluquería
        new("peluqueria/citas", "Agenda de peluquería", "Peluquería", "/peluqueria/citas", "bi-calendar2-week",
            "Agenda de baño, corte y demás servicios de peluquería, separada de las citas médicas. Incluye las que el cliente pide desde la app e-ForPets.",
            "Presiona Nueva cita, busca la mascota y elige responsable, día, hora y servicios. Cuando llegue la mascota, usa Recibir y pasar a orden. Desde la lista también se confirma o se cancela.",
            ["peluqueria", "peluquero", "grooming", "bano", "banar", "corte de pelo", "cita de peluqueria", "agenda de peluqueria", "unas"]),
        new("peluqueria/ordenes", "Órdenes de peluquería", "Peluquería", "/peluqueria/ordenes", "bi-scissors",
            "Atención de la mascota en peluquería: etapas, mini triaje y notas, servicios y extras, antiparasitarios, insumos y fotos.",
            "Llega desde la agenda o con Nuevo ingreso directo si vino sin cita. Avanza las etapas: En espera, Preparando para servicio, En servicio, Listo para retirar y Entregado. Al entregar, la orden pasa a facturación.",
            ["peluqueria", "orden de peluqueria", "ingreso directo", "mini triaje", "fotos", "entregar mascota", "listo para retirar", "grooming"]),

        // Petshop
        new("petshop/pedidos", "Pedidos Petshop", "Petshop", "/petshop/pedidos", "bi-bag-check",
            "Pedidos de la tienda, hechos por los clientes en la app e-ForPets o registrados en el sistema. Reservan el stock hasta que se facturan o se cancelan.",
            "Busca el pedido por número o cliente y avánzalo: en preparación, listo para retirar o en camino, y luego Enviar a Facturación. Si se cancela, el stock reservado se devuelve. Para registrar uno, usa Nuevo pedido.",
            ["petshop", "pedido", "pedidos", "tienda", "domicilio", "envio", "retiro", "entrega", "nuevo pedido"]),
        new("petshop/catalogo", "Catálogo de productos (Petshop)", "Petshop", "/petshop/catalogo", "bi-box-seam",
            "Elige qué productos del inventario ven los clientes en la app e-ForPets, con su foto, descripción y tipo de entrega.",
            "Busca el producto y actívalo para publicarlo. En Editar cambias la foto, la descripción y la entrega. También puedes marcarlo como agotado a mano. El precio y el stock se cambian en Productos.",
            ["petshop", "publicar", "publicado", "tienda", "foto del producto", "agotado", "catalogo petshop", "app"]),
        new("petshop/configuracion", "Configuración de tienda (Petshop)", "Petshop", "/petshop/configuracion", "bi-shop",
            "Activa la tienda en cada sucursal y define entrega, costo de envío y formas de pago.",
            "Elige la sucursal, marca Petshop habilitado, la modalidad de entrega, el costo de envío y los métodos de pago, y presiona Guardar configuración.",
            ["petshop", "tienda", "configurar tienda", "costo de envio", "metodos de pago", "transferencia", "deuna", "domicilio"]),

        // Consulta e Historia
        new("consulta/fichamedica", "Anamnesis / Historia clínica", "Atención clínica", "/consulta/fichamedica", "bi-journal-medical",
            "Registra la consulta veterinaria SOAP (motivo, anamnesis, examen físico, diagnósticos CIE/veterinarios, plan y exámenes) y las vacunas aplicadas.",
            "Abre una orden en espera o selecciona un paciente para completar la ficha médica.",
            ["anamnesis", "vacuna", "historia", "clinica", "ficha", "medica", "soap", "consulta", "diagnostico", "examen", "carnet"]),
        new("consulta/historial/apuntes", "Apuntes a historias", "Atención clínica", "/consulta/historial/apuntes", "bi-pencil-square",
            "Agrega notas aclaratorias o apuntes complementarios a historias clínicas existentes.",
            "Busca el paciente por NHCL o nombre y registra un nuevo apunte con trazabilidad.",
            ["apunte", "nota", "aclaratoria", "historia", "expediente"]),
        new("consulta/recetario", "Recetario médico", "Atención clínica", "/consulta/recetario", "bi-prescription2",
            "Emite recetas médicas veterinarias con indicaciones de dosis, frecuencia, duración y envío por correo.",
            "Desde la orden clínica o sin orden, agrega medicamentos e indicaciones y genera el PDF.",
            ["receta", "recetario", "medicamento", "prescripcion", "dosis", "formula"]),
        new("consulta/imprimir-fichas", "Expediente / Lotes de fichas", "Atención clínica", "/consulta/imprimir-fichas", "bi-printer",
            "Consulta e imprime el expediente completo o lotes de fichas clínicas de un paciente.",
            "Busca el paciente para visualizar o exportar en PDF su historial completo.",
            ["expediente", "imprimir", "pdf", "lote", "historial", "ficha"]),

        // Hospitalización 24h
        new("kardex/ordenes", "Bandeja de órdenes", "Hospitalización 24h", "/kardex/ordenes", "bi-inboxes",
            "Bandeja central de órdenes clínicas activas para abrir anamnesis, hospitalización, enfermería, laboratorio o quirófano.",
            "Filtra por estado o etapa y accede directamente a cualquier ficha de la orden.",
            ["bandeja", "ordenes", "kardex", "cola", "espera", "atencion"]),
        new("kardex/signos", "Signos y balance hídrico", "Hospitalización 24h", "/kardex/signos", "bi-droplet-half",
            "Registra controles seriados de signos vitales y balance hídrico (ingresos/egresos) de pacientes hospitalizados.",
            "Selecciona la orden hospitalizada e ingresa las mediciones por horario.",
            ["signos", "balance", "hidrico", "hospitalizacion", "fluidos", "constantes"]),
        new("kardex/enfermeria", "Kardex de enfermería", "Hospitalización 24h", "/kardex/enfermeria", "bi-clipboard2-pulse",
            "Gestiona la administración de medicación, cuidados y tareas programadas de enfermería en hospitalización.",
            "Marca las aplicaciones realizadas y registra observaciones de turno.",
            ["kardex", "enfermeria", "medicacion", "administracion", "cuidados", "turno"]),
        new("consulta/evoluciones", "Evolución médica", "Hospitalización 24h", "/consulta/evoluciones", "bi-file-medical",
            "Registra evoluciones clínicas diarias y notas médicas durante el internamiento.",
            "Accede desde la orden o bandeja de hospitalización para redactar la evolución del paciente.",
            ["evolucion", "nota", "medica", "internamiento", "hospitalizado"]),
        new("hospitalizacion/ficha", "Ficha de hospitalización y Monitoreo", "Hospitalización 24h", "/hospitalizacion/ficha-actualizada", "bi-hospital",
            "Hoja de monitoreo 24h, jaula asignada, tratamientos continuos, consumos de insumos y seguimiento de hospitalización.",
            "Abre la ficha del paciente internado para controlar su monitoreo por horas e insumos.",
            ["hospitalizacion", "monitoreo", "24h", "internado", "jaula", "ficha"]),
        new("hospitalizacion/calculadora-infusiones", "Calculadora de infusiones", "Hospitalización 24h", "/hospitalizacion/calculadora-infusiones", "bi-calculator",
            "Calcula velocidades de infusión continua (CRI), fluidoterapia y diluciones por peso del paciente.",
            "Ingresa peso, dosis objetivo y concentración para obtener ml/h o gotas/min.",
            ["calculadora", "infusion", "cri", "fluidoterapia", "bomba", "dosis"]),
        new("hospitalizacion/fichas-complementarias", "Transfusiones sanguíneas", "Hospitalización 24h", "/hospitalizacion/fichas-complementarias", "bi-heart-fill",
            "Registra pruebas cruzadas, hemoderivados y monitoreo de transfusiones sanguíneas.",
            "Selecciona la orden del paciente para documentar donante, volumen y reacciones.",
            ["transfusion", "sangre", "hemoderivado", "donante", "cruzada"]),
        new("hospitalizacion/epicrisis", "Epicrisis", "Hospitalización 24h", "/hospitalizacion/epicrisis", "bi-file-earmark-medical",
            "Elabora y descarga el resumen clínico de egreso (epicrisis) e indicaciones de alta del paciente.",
            "Revisa diagnósticos, evolución y medicación de salida para generar la epicrisis firmada.",
            ["epicrisis", "alta", "egreso", "resumen", "hospitalizacion"]),
        new("consulta/autorizaciones", "Consentimientos y alta", "Hospitalización 24h", "/consulta/autorizaciones", "bi-file-earmark-check",
            "Genera y adjunta consentimientos informados quirúrgicos, de anestesia, hospitalización o alta voluntaria.",
            "Elige la plantilla de autorización para el paciente y registra la firma o archivo.",
            ["consentimiento", "autorizacion", "alta", "formato", "firma"]),

        // Quirófano, Farmacia y Diagnóstico
        new("quirofano/pausa-seguridad", "Pausa de seguridad", "Quirófano y anestesia", "/quirofano/pausa-seguridad", "bi-shield-check",
            "Lista de verificación prequirúrgica (check-list de seguridad antes de la inducción e incisión).",
            "Completa el checklist de paciente, procedimiento y equipo antes de iniciar cirugía.",
            ["pausa", "seguridad", "checklist", "quirofano", "cirugia", "prequirurgico"]),
        new("quirofano/monitorizacion-anestesia", "Monitorización de operación", "Quirófano y anestesia", "/quirofano/monitorizacion-anestesia", "bi-activity",
            "Registro transoperatorio de fármacos anestésicos, parámetros ventilatorios y constantes vitales.",
            "Documenta inducción, mantenimiento, signos cada intervalo y recuperación anestésica.",
            ["anestesia", "monitorizacion", "quirofano", "transoperatorio", "cirugia"]),
        new("quirofano/protocolo", "Protocolo quirúrgico", "Quirófano y anestesia", "/quirofano/protocolo", "bi-scissors",
            "Registra el parte operatorio, cirujano, hallazgos quirúrgicos, técnica e insumos utilizados.",
            "Completa la descripción quirúrgica y consumos asociados a la intervención.",
            ["protocolo", "quirurgico", "cirugia", "operatorio", "cirujano", "quirofano"]),
        new("quirofano/recuperacion", "Sala de recuperación", "Quirófano y anestesia", "/quirofano/recuperacion", "bi-heart",
            "Control postoperatorio inmediato hasta el alta de recuperación o traslado a hospitalización.",
            "Registra temperatura, estado de conciencia y analgesia tras la cirugía.",
            ["recuperacion", "postoperatorio", "cirugia", "quirofano"]),
        new("farmacia", "Farmacia y despacho", "Atención clínica", "/farmacia", "bi-capsule",
            "Despacha recetas médicas y realiza venta directa de medicamentos o insumos controlando lotes y stock.",
            "Busca recetas pendientes por entregar o selecciona productos para despacho/venta de mostrador.",
            ["farmacia", "despacho", "medicina", "medicamento", "venta", "receta", "lote"]),
        new("programacion/clinica", "Programación clínica", "Atención clínica", "/programacion/clinica", "bi-calendar-week",
            "Calendario y programación de procedimientos, cirugías y turnos clínicos. Aquí se registran los horarios semanales de los médicos: sin horario no tienen turnos en la agenda.",
            "Visualiza y coordina la programación clínica por fecha y sala. El horario de cada médico se asigna en la pestaña Horarios semanales.",
            ["programacion", "clinica", "calendario", "cirugias", "procedimientos", "horario", "horarios semanales", "horario medico", "turnos medicos"]),
        new("diagnostico/laboratorio", "Órdenes de laboratorio", "Laboratorio e imagen", "/diagnostico/laboratorio", "bi-eyedropper",
            "Solicita exámenes de laboratorio clínico (hematología, bioquímica, urianálisis, etc.) para una orden.",
            "Elige la orden y agrega las pruebas de laboratorio requeridas.",
            ["laboratorio", "examen", "prueba", "analisis", "muestra", "sangre"]),
        new("diagnostico/imagenologia", "Rayos X y ecografía", "Laboratorio e imagen", "/diagnostico/imagenologia", "bi-image",
            "Solicita estudios de imagenología (radiografías, ecografías, tomografías) para pacientes.",
            "Selecciona el paciente/orden y solicita los estudios de imagen correspondientes.",
            ["imagen", "imagenologia", "rayos", "radiografia", "ecografia", "ultrasonido"]),
        new("diagnostico/bandeja", "Bandeja de resultados", "Laboratorio e imagen", "/diagnostico/bandeja", "bi-file-earmark-bar-graph",
            "Carga y consulta resultados de laboratorio, imagenología y gasometrías (i-STAT).",
            "Filtra las solicitudes pendientes para ingresar resultados o adjuntar informes.",
            ["resultados", "bandeja", "informe", "gasometria", "istat", "laboratorio", "imagen"]),

        // Facturación
        new("facturacion/proformas", "Pre-facturación veterinaria", "Facturación", "/facturacion/proformas", "bi-receipt-cutoff",
            "Consolida cargos de consulta, procedimientos, hospitalización, farmacia y laboratorio en pre-facturas antes de emitir factura.",
            "Busca una orden atendida para revisar sus ítems facturables y generar la proforma o pasar a facturar.",
            ["prefactura", "proforma", "cargos", "orden", "liquidar", "cobrar"]),
        new("facturacion/nueva", "Nueva Factura", "Facturación", "/facturacion/nueva", "bi-receipt",
            "Emite facturas electrónicas SRI seleccionando cliente, productos/servicios, formas de pago o cargando una orden.",
            "Ve a Facturación > Facturas > Nueva Factura, selecciona cliente o orden, verifica totales y emite.",
            ["factura", "facturar", "nueva", "venta", "cobro", "sri", "comprobante"]),
        new("facturas", "Mis Facturas", "Facturación", "/facturas", "bi-file-text",
            "Consulta facturas emitidas, estado de autorización SRI, descarga PDF/XML y reenvío por correo.",
            "Filtra por fecha, cliente o número para descargar RIDE, XML o reenviar al tutor.",
            ["facturas", "ver facturas", "ventas", "vendido", "vendi", "comprobantes", "ride", "xml", "sri", "autorizacion", "reenviar"]),
        new("facturacion/nota-credito", "Nota de Crédito", "Facturación", "/facturacion/nota-credito", "bi-file-earmark-minus",
            "Emite notas de crédito electrónicas asociadas a una factura previa.",
            "Selecciona la factura de referencia, indica el motivo y los ítems a acreditar.",
            ["nota", "credito", "devolucion", "anulacion", "sri"]),
        new("facturacion/notas-credito-generadas", "Mis Notas de Crédito", "Facturación", "/facturacion/notas-credito-generadas", "bi-folder2-open",
            "Historial y estado SRI de notas de crédito emitidas.",
            "Consulta, descarga PDF/XML o reenvía notas de crédito.",
            ["notas", "credito", "generadas", "historial"]),
        new("facturacion/nota-debito", "Nota de Débito", "Facturación", "/facturacion/nota-debito", "bi-file-earmark-plus",
            "Emite notas de débito electrónicas sobre facturas emitidas.",
            "Ingresa la factura de sustento y los valores de débito a emitir.",
            ["nota", "debito", "sri"]),
        new("facturacion/notas-debito-generadas", "Mis Notas de Débito", "Facturación", "/facturacion/notas-debito-generadas", "bi-folder2-open",
            "Consulta las notas de débito generadas y su autorización SRI.",
            "Filtra por fecha o comprobante para descargar RIDE o XML.",
            ["notas", "debito", "generadas"]),
        new("facturacion/guia-remision", "Guía de Remisión", "Facturación", "/facturacion/guia-remision", "bi-truck",
            "Emite guías de remisión electrónicas para traslado de mercadería o insumos.",
            "Completa transportista, punto de partida/llegada y detalle de bienes.",
            ["guia", "remision", "traslado", "transporte"]),
        new("facturacion/guias-remision-generadas", "Mis Guías de Remisión", "Facturación", "/facturacion/guias-remision-generadas", "bi-folder2-open",
            "Consulta las guías de remisión emitidas.",
            "Revisa estado de autorización y descarga PDF/XML.",
            ["guias", "remision", "generadas"]),
        new("compras/nueva-liquidacion", "Liquidación de Compra", "Facturación", "/compras/nueva-liquidacion", "bi-file-earmark-text",
            "Emite liquidaciones de compra de bienes y prestación de servicios.",
            "Registra proveedor no obligado y detalle de la liquidación.",
            ["liquidacion", "compra", "emitir"]),
        new("compras/liquidaciones-generadas", "Mis Liquidaciones de Compras", "Facturación", "/compras/liquidaciones-generadas", "bi-folder2-open",
            "Consulta el listado de liquidaciones de compra generadas.",
            "Filtra por fecha o proveedor para ver RIDE y XML.",
            ["liquidaciones", "generadas"]),
        new("compras/importar-xml", "Retención de compra", "Facturación", "/compras/importar-xml", "bi-file-earmark-check",
            "Importa XML de facturas de compra para registrar la compra y emitir su comprobante de retención.",
            "Carga el XML autorizado del proveedor y genera la retención SRI.",
            ["retencion", "xml", "importar", "compra", "sri"]),
        new("facturacion/retenciones-generadas", "Mis Retenciones", "Facturación", "/facturacion/retenciones-generadas", "bi-folder2-open",
            "Consulta retenciones emitidas y su estado en el SRI.",
            "Descarga PDF/XML o reenvía al proveedor.",
            ["retenciones", "generadas", "comprobantes"]),
        new("facturacion/configuracion/emisor", "Configuración de Emisor", "Facturación", "/facturacion/configuracion/emisor", "bi-building-gear",
            "Configura razón social, RUC, dirección matriz, obligado a llevar contabilidad y ambiente SRI del emisor.",
            "Ve a Facturación > Configuración > Emisor para actualizar datos tributarios.",
            ["emisor", "ruc", "razon", "social", "sri", "ambiente", "tributario"]),
        new("facturacion/configuracion/firma", "Firma electrónica (SRI)", "Facturación", "/facturacion/configuracion/firma", "bi-key",
            "Carga y valida el certificado digital .p12/.pfx para firmar comprobantes electrónicos.",
            "Sube el archivo de firma electrónica, ingresa su clave y verifica la fecha de vigencia.",
            ["firma", "electronica", "certificado", "p12", "pfx", "token", "vigencia"]),
        new("facturacion/configuracion/caja", "Cajas y secuencias", "Facturación", "/facturacion/configuracion/caja", "bi-123",
            "Administra establecimientos, puntos de emisión y secuencias numéricas de facturas, notas y retenciones.",
            "Configura el código de establecimiento (001), punto de emisión y secuencial inicial.",
            ["caja", "secuencia", "secuencial", "punto", "emision", "establecimiento", "serie"]),
        new("contabilidad/arqueo-caja", "Arqueo de caja", "Facturación", "/contabilidad/arqueo-caja", "bi-cash-stack",
            "Abre la caja con el saldo inicial, muestra los cobros y pagos del turno por forma de pago y la cierra comparando el efectivo contado.",
            "Ve a Facturación > Facturas > Arqueo de caja.",
            ["caja", "arqueo", "abrir caja", "cerrar caja", "cierre de caja", "turno", "efectivo", "cobros"]),
        new("contabilidad/compra-documentos", "Recargar documentos", "Facturación", "/contabilidad/compra-documentos", "bi-cart-plus",
            "Adquiere o recarga paquetes de documentos electrónicos para emisión SRI.",
            "Consulta el saldo actual y, si necesitas más documentos, selecciona un paquete y registra la recarga.",
            ["recargar", "documentos", "paquete", "comprobantes", "comprar", "saldo", "disponibles", "cupo"]),

        // Compras, Abonos e Inventarios
        new("contabilidad/proveedores", "Proveedores", "Compras y Abonos", "/contabilidad/proveedores", "bi-truck-flatbed",
            "Administra el catálogo de proveedores de medicamentos, insumos y servicios.",
            "Crea o edita proveedores con RUC, contacto y condiciones de pago.",
            ["proveedor", "proveedores", "ruc", "distribuidor"]),
        new("contabilidad/compras/ordenes", "Órdenes de compra", "Compras y Abonos", "/contabilidad/compras/ordenes", "bi-bag",
            "Genera y da seguimiento a órdenes de compra enviadas a proveedores.",
            "Crea una orden de compra seleccionando proveedor, bodega e ítems.",
            ["orden", "compra", "pedido", "proveedor"]),
        new("contabilidad/compras/nueva-factura", "Registrar compra", "Compras y Abonos", "/contabilidad/compras/nueva-factura", "bi-bag-plus",
            "Registra facturas de compra a proveedores ingresando mercadería a inventario y cuentas por pagar.",
            "Ingresa los datos del comprobante del proveedor, productos, lotes y costos.",
            ["registrar", "compra", "gasto", "factura", "proveedor", "ingreso", "mercaderia"]),
        new("contabilidad/compras/recepciones", "Recepción de compra", "Compras y Abonos", "/contabilidad/compras/recepciones", "bi-box-arrow-in-down",
            "Recibe mercadería vinculada a una orden de compra.",
            "Confirma cantidades recibidas, lotes y fecha de caducidad.",
            ["recepcion", "compra", "recibir", "bodega"]),
        new("contabilidad/mis-compras", "Mis compras", "Compras y Abonos", "/contabilidad/mis-compras", "bi-receipt",
            "Consulta el historial de compras registradas en la empresa.",
            "Filtra por fechas o proveedor para revisar el detalle de compras.",
            ["compras", "historial", "facturas", "gastos"]),
        new("contabilidad/compras/descargar-sri", "Descargar compras SRI", "Compras y Abonos", "/contabilidad/compras/descargar-sri", "bi-cloud-download",
            "Importa comprobantes recibidos del SRI a partir de archivos TXT/XML.",
            "Sube el reporte del SRI para procesar y registrar tus compras.",
            ["descargar", "sri", "comprobantes", "recibidos", "compras"]),
        new("contabilidad/cuentas-por-cobrar", "Cuentas por cobrar", "Compras y Abonos", "/contabilidad/cuentas-por-cobrar", "bi-cash-coin",
            "Registra abonos y cobros de facturas pendientes a crédito de clientes.",
            "Busca el cliente o factura con saldo pendiente y registra el cobro.",
            ["cobrar", "abono", "credito", "cartera", "cliente", "saldo"]),
        new("contabilidad/cuentas-por-pagar", "Cuentas por pagar", "Compras y Abonos", "/contabilidad/cuentas-por-pagar", "bi-wallet2",
            "Visualiza facturas de proveedores pendientes de pago y vencimientos.",
            "Revisa saldos por proveedor y programa pagos.",
            ["pagar", "proveedores", "saldo", "vencimiento", "deuda"]),
        new("contabilidad/cuentas-por-pagar/registrar", "Registrar pago a proveedor", "Compras y Abonos", "/contabilidad/cuentas-por-pagar/registrar", "bi-cash-stack",
            "Registra pagos o abonos realizados a cuentas por pagar de proveedores.",
            "Selecciona el proveedor, las facturas y el medio de pago.",
            ["pago", "proveedor", "abono", "pagar"]),
        new("contabilidad/cuentas-por-pagar/estado-cuenta", "Estado de cuenta proveedores", "Compras y Abonos", "/contabilidad/cuentas-por-pagar/estado-cuenta", "bi-file-spreadsheet",
            "Consulta el estado de cuenta detallado por proveedor.",
            "Elige el proveedor y rango de fechas para ver movimientos y saldo.",
            ["estado", "cuenta", "proveedor", "movimientos"]),
        new("contabilidad/clientes", "Clientes / Terceros (Contabilidad)", "Compras y Abonos", "/contabilidad/clientes", "bi-person-vcard",
            "Directorio contable de clientes y terceros para facturación y cartera.",
            "Crea o edita datos fiscales de clientes.",
            ["terceros", "clientes", "contabilidad", "fiscal"]),
        new("contabilidad/inventarios", "Inventarios / Kardex", "Inventarios", "/contabilidad/inventarios", "bi-box-seam",
            "Consulta existencias por bodega, lotes, fechas de vencimiento, costos promedio y movimientos de kardex.",
            "Busca un producto para ver su stock actual, reservado, disponible y movimientos.",
            ["inventario", "inventarios", "stock", "existencia", "existencias", "kardex", "lote", "caducidad", "bodega"]),
        new("contabilidad/inventarios/asignar-stock", "Asignar stock a productos", "Inventarios", "/contabilidad/inventarios/asignar-stock", "bi-boxes",
            "Asigna saldos iniciales o ajusta existencias y lotes por bodega.",
            "Elige la bodega, busca el producto y registra el stock inicial o ajuste.",
            ["asignar", "stock", "inicial", "lote", "existencia"]),
        new("contabilidad/inventarios/bodegas", "Bodegas", "Inventarios", "/contabilidad/inventarios/bodegas", "bi-building",
            "Crea y administra bodegas y almacenes por sucursal.",
            "Define bodegas principales, farmacia o almacenes por sede.",
            ["bodega", "bodegas", "almacen", "sucursal"]),
        new("contabilidad/inventarios/operaciones", "Operaciones de inventario", "Inventarios", "/contabilidad/inventarios/operaciones", "bi-arrow-left-right",
            "Registra transferencias entre bodegas, autoconsumos, mermas e ingresos externos.",
            "Selecciona el tipo de movimiento y los productos con su lote y cantidad.",
            ["transferencia", "merma", "autoconsumo", "ajuste", "movimiento", "inventario"]),
        new("contabilidad/inventarios/reportes", "Reportes de inventario", "Inventarios", "/contabilidad/inventarios/reportes", "bi-graph-up",
            "Genera reportes de inventario valorado, rotación, stock mínimo y caducidad.",
            "Aplica filtros por bodega o categoría y exporta a PDF o Excel.",
            ["reporte", "inventario", "valorado", "caducidad", "minimo"]),
        new("contabilidad/inventarios/fiscalizacion", "Productos sujetos a fiscalización", "Inventarios", "/contabilidad/inventarios/fiscalizacion", "bi-shield-exclamation",
            "Control de sustancias o medicamentos sujetos a fiscalización y trazabilidad.",
            "Consulta movimientos y saldos de productos controlados.",
            ["fiscalizacion", "controlado", "psicotropico", "estupefaciente"]),

        // Contabilidad
        new("contabilidad/libros/plan-cuentas", "Plan de cuentas", "Contabilidad", "/contabilidad/libros/plan-cuentas", "bi-diagram-3",
            "Administra el plan de cuentas contables de la empresa.",
            "Consulta, agrega o ajusta cuentas contables.",
            ["plan", "cuentas", "contable", "puc"]),
        new("contabilidad/libros/configuracion-asientos", "Configuración de asientos", "Contabilidad", "/contabilidad/libros/configuracion-asientos", "bi-sliders",
            "Configura reglas automáticas de contabilización para ventas, compras e inventarios.",
            "Asocia cuentas contables por tipo de operación.",
            ["configuracion", "asientos", "reglas", "contabilizacion"]),
        new("contabilidad/libros/asientos", "Asientos contables", "Contabilidad", "/contabilidad/libros/asientos", "bi-journal-text",
            "Registra y consulta asientos contables manuales y automáticos.",
            "Crea un comprobante contable cuadrando debe y haber.",
            ["asiento", "asientos", "diario", "contable"]),
        new("contabilidad/libros/asientos-pendientes", "Asientos pendientes", "Contabilidad", "/contabilidad/libros/asientos-pendientes", "bi-hourglass-split",
            "Revisa documentos pendientes de contabilización.",
            "Contabiliza o corrige asientos pendientes por errores de mapeo.",
            ["asientos", "pendientes", "contabilizar"]),
        new("contabilidad/libros/libro-diario", "Libro diario", "Contabilidad", "/contabilidad/libros/libro-diario", "bi-book",
            "Consulta el libro diario contable por rango de fechas.",
            "Filtra por fechas y exporta los asientos del período.",
            ["libro", "diario"]),
        new("contabilidad/libros/libro-mayor", "Libro mayor", "Contabilidad", "/contabilidad/libros/libro-mayor", "bi-book-half",
            "Consulta movimientos y saldos acumulados por cuenta contable.",
            "Elige una cuenta y período para revisar su mayorización.",
            ["libro", "mayor"]),
        new("contabilidad/libros/balance-comprobacion", "Balance de comprobación", "Contabilidad", "/contabilidad/libros/balance-comprobacion", "bi-table",
            "Emite el balance de sumas y saldos de comprobación.",
            "Selecciona el corte de fechas para generar el balance.",
            ["balance", "comprobacion"]),
        new("contabilidad/libros/balance-general", "Balance general", "Contabilidad", "/contabilidad/libros/balance-general", "bi-bank2",
            "Estado de situación financiera (Activo, Pasivo y Patrimonio).",
            "Genera el balance general a una fecha de corte.",
            ["balance", "general", "situacion", "financiera"]),
        new("contabilidad/libros/estado-resultados", "Estado de resultados", "Contabilidad", "/contabilidad/libros/estado-resultados", "bi-bar-chart-line",
            "Reporte de ingresos, costos, gastos y utilidad o pérdida del período.",
            "Selecciona el período a analizar y exporta el estado.",
            ["estado", "resultados", "perdidas", "ganancias", "utilidad"]),
        new("contabilidad/libros/ats", "Anexo Transaccional (ATS)", "Contabilidad", "/contabilidad/libros/ats", "bi-file-earmark-code",
            "Genera el Anexo Transaccional Simplificado (ATS) para el SRI.",
            "Elige el período, presiona Generar ATS y descárgalo en ZIP o XML.",
            ["ats", "anexo", "transaccional"]),
        new("contabilidad/libros/flujo-efectivo", "Flujo de efectivo", "Contabilidad", "/contabilidad/libros/flujo-efectivo", "bi-currency-exchange",
            "Analiza las entradas y salidas de efectivo del negocio.",
            "Genera el flujo de efectivo por período.",
            ["flujo", "efectivo", "caja"]),
        new("contabilidad/bancos", "Bancos y conciliación", "Contabilidad", "/contabilidad/bancos", "bi-bank",
            "Gestiona cuentas bancarias, movimientos y conciliación bancaria.",
            "Registra cuentas, depósitos, egresos y concilia extractos.",
            ["banco", "bancos", "conciliacion", "cuenta", "bancaria"]),
        new("contabilidad/anticipos", "Anticipos", "Contabilidad", "/contabilidad/anticipos", "bi-piggy-bank",
            "Administra anticipos recibidos de clientes o entregados a proveedores.",
            "Registra y cruza anticipos contra facturas.",
            ["anticipo", "anticipos", "abono"]),
        new("contabilidad/nomina/empleados", "Empleados y contratos", "Nómina", "/contabilidad/nomina/empleados", "bi-people",
            "Administra fichas de empleados, sueldos y contratos para nómina.",
            "Registra colaboradores y parámetros laborales.",
            ["nomina", "empleado", "empleados", "contrato", "personal"]),
        new("contabilidad/nomina/rubros-anticipos", "Rubros y anticipos de nómina", "Nómina", "/contabilidad/nomina/rubros-anticipos", "bi-list-check",
            "Configura ingresos, descuentos, horas extras y anticipos de nómina.",
            "Asigna rubros mensuales o préstamos a empleados.",
            ["rubro", "nomina", "anticipo", "sueldo", "descuento"]),
        new("contabilidad/nomina/roles", "Roles de pago", "Nómina", "/contabilidad/nomina/roles", "bi-file-earmark-person",
            "Genera, aprueba e imprime roles de pago mensuales.",
            "Calcula el rol del mes y descarga los comprobantes.",
            ["rol", "roles", "pago", "nomina", "salario"]),
        new("contabilidad/activos-fijos/registro", "Activos fijos", "Contabilidad", "/contabilidad/activos-fijos/registro", "bi-pc-display",
            "Registra equipos médicos, mobiliario e intangibles para control y depreciación.",
            "Ingresa el activo, costo, vida útil y método de depreciación.",
            ["activo", "activos", "fijos", "equipo", "depreciacion"]),

        // Configuración clínica, Organización, Seguridad y Reportes
        new("administracion/productos", "Productos de la veterinaria", "Configuración clínica", "/administracion/productos", "bi-capsule-pill",
            "Crea y administra bienes e insumos (medicamentos, vacunas, desparasitantes, antiparasitarios, alimentos), precios, margen, IVA y categorías.",
            "Ve a Sistema > Configuración clínica > Productos de la veterinaria para crear o editar bienes.",
            ["producto", "productos", "insumo", "medicamento", "vacuna", "desparasitante", "antiparasitario", "precio", "bienes", "crear"]),
        new("administracion/servicios", "Servicios de la veterinaria", "Configuración clínica", "/administracion/servicios", "bi-tags",
            "Configura precios de consultas (Precios de consulta Default: consulta de planta, especialista de llamada, procedimiento, en línea, domicilio), servicios médicos, categorías e IVA.",
            "Ve a Sistema > Configuración clínica > Servicios de la veterinaria y selecciona 'Servicios' o 'Precios de consulta (Default)'.",
            ["servicio", "servicios", "precio", "precios", "consulta", "consultas", "tarifa", "tarifas", "valor", "planta", "domicilio", "online", "configurar"]),
        new("administracion/catalogos", "Catálogos clínicos", "Configuración clínica", "/administracion/catalogos", "bi-list-ul",
            "Administra especies, razas, colores, especialidades médicas, pruebas de laboratorio y motivos clínicos.",
            "Selecciona el catálogo a editar dentro de Configuración clínica > Catálogos clínicos.",
            ["catalogo", "catalogos", "especie", "raza", "color", "especialidad", "laboratorio"]),
        new("administracion/diagnosticos", "Diagnósticos", "Configuración clínica", "/administracion/diagnosticos", "bi-clipboard2-check",
            "Gestiona el catálogo de diagnósticos y grupos diagnósticos usados en consulta.",
            "Agrega o edita códigos y descripciones diagnósticas para tu clínica.",
            ["diagnostico", "diagnosticos", "cie10", "enfermedad", "grupo"]),
        new("administracion/localidades", "Localidades y especialidades", "Configuración clínica", "/administracion/localidades", "bi-geo-alt",
            "Configura sucursales/localidades de la veterinaria y las especialidades habilitadas en cada sede.",
            "Administra datos de sede y relaciona especialidades disponibles.",
            ["localidad", "sucursal", "crear sucursal", "nueva sucursal", "sede", "especialidades"]),
        new("administracion/menus", "Organización de menús", "Configuración clínica", "/administracion/menus", "bi-menu-button-wide",
            "Personaliza la estructura del menú lateral y plantillas de navegación.",
            "Organiza grupos, íconos y orden del menú de la empresa.",
            ["menu", "menus", "navegacion", "plantilla"]),
        new("programacion/consultorios", "Pisos y consultorios", "Organización", "/programacion/consultorios", "bi-door-open",
            "Administra pisos y consultorios físicos por sucursal.",
            "Crea consultorios y asígnalos a un piso de la sede.",
            ["piso", "pisos", "consultorio", "consultorios", "sala"]),
        new("programacion/salas-quirofano", "Salas de quirófano", "Organización", "/programacion/salas-quirofano", "bi-hospital-fill",
            "Configura salas quirúrgicas disponibles para programación de cirugías.",
            "Registra y habilita quirófanos por sucursal.",
            ["sala", "quirofano", "cirugia"]),
        new("programacion/jaulas", "Jaulas", "Organización", "/programacion/jaulas", "bi-grid",
            "Administra jaulas de hospitalización, estado de ocupación y ubicación.",
            "Crea jaulas por piso/consultorio para asignarlas en hospitalización.",
            ["jaula", "jaulas", "canil", "hospitalizacion"]),
        new("administracion/usuarios", "Usuarios", "Seguridad", "/administracion/usuarios", "bi-person-gear",
            "Crea usuarios del sistema, asigna su rol, sucursales autorizadas, especialidades y restablece contraseñas.",
            "Ve a Sistema > Seguridad > Usuarios para gestionar el equipo de tu clínica.",
            ["usuario", "usuarios", "clave", "contrasena", "rol", "medico", "recepcionista"]),
        new("administracion/roles", "Roles", "Seguridad", "/administracion/roles", "bi-person-badge",
            "Define roles del hospital/clínica y sus permisos predeterminados.",
            "Crea o edita perfiles de acceso para tu personal.",
            ["rol", "roles", "perfil", "perfiles"]),
        new("administracion/roles-permisos", "Asignar permisos", "Seguridad", "/administracion/roles-permisos", "bi-shield-lock",
            "Asigna pantallas y permisos específicos por rol o usuario.",
            "Marca las vistas autorizadas y guarda los permisos.",
            ["permiso", "permisos", "acceso", "autorizacion", "seguridad"]),
        new("administracion/bitacora", "Bitácora de auditoría", "Seguridad", "/administracion/bitacora", "bi-journal-check",
            "Consulta el registro de auditoría de inicios de sesión, acciones y accesos por usuario y sucursal.",
            "Filtra por rango de fechas, usuario o tipo de evento.",
            ["bitacora", "auditoria", "log", "historial", "seguridad"]),
        new("contabilidad/configuracion/general", "Configuración contable", "Seguridad", "/contabilidad/configuracion/general", "bi-gear",
            "Parámetros generales contables y tributarios de la empresa.",
            "Ajusta cuentas por defecto, impuestos y parámetros de operación.",
            ["configuracion", "contable", "parametros", "impuestos"]),
        new("reportes/clinicos", "Reportes clínicos", "Reportes", "/reportes/clinicos", "bi-clipboard-data",
            "Consulta estadísticas y reportes de atenciones médicas, especies, vacunas y diagnósticos.",
            "Filtra por período y sucursal para revisar indicadores clínicos.",
            ["reporte", "reportes", "clinicos", "estadisticas", "atenciones"]),
        new("reportes/tiempos-internos", "Reportes internos", "Reportes", "/reportes/tiempos-internos", "bi-stopwatch",
            "Analiza tiempos internos de espera, triaje y duración de consulta.",
            "Filtra por médico, especialidad y fechas para medir tiempos de atención.",
            ["tiempos", "internos", "espera", "reportes", "demora"])
    ];

    public async Task<PermisosNavegacion> ObtenerPermisosActualesAsync()
    {
        if (!session.IsAuthenticated || session.IdUser <= 0)
            return new(0, []);

        var permisos = await authService.ObtenerPermisosNavegacionAsync(null);
        if (session.EmpresaId is int empId && empId > 0)
            permisos = permisos.ConLicencia(await licencias.ObtenerEfectivaAsync(empId));

        return permisos;
    }

    /// <summary>
    /// Los permisos se guardan por página ("consulta/historial"), no por registro: "/consulta/historial/123" se evalúa sin el 123.
    /// </summary>
    private static string QuitarIdsFinales(string ruta)
    {
        var partes = ruta.Split('?', '#')[0].TrimEnd('/').Split('/').ToList();
        while (partes.Count > 1 && partes[^1].Length > 0 && partes[^1].All(char.IsAsciiDigit))
            partes.RemoveAt(partes.Count - 1);
        return string.Join('/', partes);
    }

    public bool PermiteRuta(PermisosNavegacion permisos, string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta)) return false;
        var norm = PermisosNavegacion.Normalizar(QuitarIdsFinales(ruta));
        if (norm == "administracion/empresas" && !session.EsSuperadministrador)
            return false;
        return permisos.Permite(norm);
    }

    public IReadOnlyList<ModuloSistemaIaItem> ObtenerModulosPermitidos(PermisosNavegacion permisos) =>
        Catalogo.Where(m => PermiteRuta(permisos, m.Clave) || PermiteRuta(permisos, m.Ruta)).ToList();

    public ModuloSistemaIaItem? ObtenerPorRutaPermitida(string? ruta, PermisosNavegacion permisos)
    {
        if (string.IsNullOrWhiteSpace(ruta)) return null;
        var norm = PermisosNavegacion.Normalizar(ruta);
        var match = Catalogo.FirstOrDefault(m =>
            PermisosNavegacion.Normalizar(m.Ruta) == norm ||
            PermisosNavegacion.Normalizar(m.Clave) == norm);
        if (match is null) return null;
        return (PermiteRuta(permisos, match.Clave) || PermiteRuta(permisos, match.Ruta)) ? match : null;
    }

    /// <summary>Raíces de las palabras de cada pantalla. Antes se buscaban trozos de texto y "ventas del día" encontraba "Diagnósticos".</summary>
    /// <param name="Claves">En orden: las primeras la definen mejor.</param>
    private sealed record Buscable(ModuloSistemaIaItem Modulo, List<string> Claves, HashSet<string> Nombre, HashSet<string> Texto)
    {
        public bool Tiene(string raiz) => Claves.Contains(raiz) || Nombre.Contains(raiz) || Texto.Contains(raiz);

        public double Puntos(string raiz)
        {
            const double clave = 30, porLugar = 1.5, nombre = 24, nombreEntero = 16, texto = 12;
            int lugar = Claves.IndexOf(raiz);
            return (lugar < 0 ? 0 : Math.Max(clave / 2, clave - porLugar * lugar)) + (Nombre.Contains(raiz) ? nombre + nombreEntero / Nombre.Count : 0) + (Texto.Contains(raiz) ? texto : 0);
        }
    }

    private static readonly Buscable[] Buscables = [.. Catalogo.Select(m => new Buscable(m, m.PalabrasClave.SelectMany(PreguntasFrecuentes.Raices).Distinct().ToList(),
        PreguntasFrecuentes.Raices(m.Nombre), PreguntasFrecuentes.Raices($"{m.Descripcion} {m.ComoUsarlo}")))];

    /// <summary>Pantallas en las que se hace lo que pide, de más a menos parecidas.</summary>
    /// <param name="consulta">Lo que busca la IA.</param>
    /// <param name="pregunta">Lo que escribió el usuario: cuenta la mitad.</param>
    /// <returns>Las que tiene el usuario y, si ninguna de ellas es la mejor, la que le falta.</returns>
    public (List<ModuloSistemaIaItem> Permitidas, ModuloSistemaIaItem? SinAcceso) BuscarModulos(string? consulta, string? pregunta, PermisosNavegacion permisos, int maxResultados)
    {
        const double deLaPregunta = 0.5, verboGeneral = 0.6, rareza = 2, minimo = 0.4, casiLaMejor = 0.7;
        var suyas = PreguntasFrecuentes.Raices(consulta);
        // "Logo" está en una pantalla y "factura" en doce: la palabra rara dice más de lo que busca.
        var buscadas = suyas.Union(PreguntasFrecuentes.Raices(pregunta)).Select(r => (Raiz: r, General: PreguntasFrecuentes.EsVerboGeneral(r), En: Buscables.Count(b => b.Tiene(r))))
            .Where(b => b.En > 0).Select(b => (b.Raiz, b.General, Peso: Math.Pow(Math.Log(1 + (double)Buscables.Length / b.En), rareza) * (suyas.Contains(b.Raiz) ? 1 : deLaPregunta) * (b.General ? verboGeneral : 1))).ToList();
        var puntuadas = Buscables.Where(m => buscadas.Exists(b => !b.General && m.Tiene(b.Raiz)))
            .Select(m => (m.Modulo, Puntos: buscadas.Sum(b => b.Peso * m.Puntos(b.Raiz)))).OrderByDescending(m => m.Puntos).ThenBy(m => m.Modulo.Nombre, StringComparer.Ordinal).ToList();
        if (puntuadas.Count == 0) return ([], null);

        double mejor = puntuadas[0].Puntos;
        var permitidas = puntuadas.Where(m => m.Puntos >= mejor * minimo && (PermiteRuta(permisos, m.Modulo.Clave) || PermiteRuta(permisos, m.Modulo.Ruta))).Take(maxResultados).ToList();
        return (permitidas.ConvertAll(m => m.Modulo), permitidas.Count == 0 || permitidas[0].Puntos < mejor * casiLaMejor ? puntuadas[0].Modulo : null);
    }

    public static EnlaceNavegacionIaDto CrearEnlace(ModuloSistemaIaItem modulo, string? rutaPersonalizada = null, string? tituloPersonalizado = null) => new()
    {
        Titulo = string.IsNullOrWhiteSpace(tituloPersonalizado) ? $"Ir a {modulo.Nombre}" : tituloPersonalizado,
        NombreModulo = modulo.Nombre,
        Ruta = string.IsNullOrWhiteSpace(rutaPersonalizada) ? modulo.Ruta : rutaPersonalizada,
        Descripcion = modulo.Descripcion,
        Icono = modulo.Icono
    };

    internal static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var formD = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
