using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services;

/// <param name="Ruta">Pantalla de la que trata: el asistente pone su botón o avisa si el usuario no la tiene.</param>
/// <param name="EnElChat">Lo que además puede hacer el asistente. Solo se dice en el chat.</param>
/// <param name="Variantes">Otras formas de preguntar lo mismo, para que el asistente la reconozca.</param>
public sealed record PreguntaFrecuente(string Categoria, string Pregunta, string Respuesta, string? Ruta = null, string? EnElChat = null, string[]? Variantes = null);

/// <summary>
/// Preguntas frecuentes de Soporte técnico, que también usa el asistente de IA. Los nombres de menús y botones son los que se ven en
/// pantalla: si cambia una pantalla, hay que revisar aquí su respuesta.
/// </summary>
public static partial class PreguntasFrecuentes
{
    private const string Facturacion = "Facturación / SRI";
    private const string Citas = "Citas y Recepción";
    private const string Clinica = "Clínica y Órdenes";
    private const string Inventario = "Inventario y Caja";
    private const string Usuarios = "Usuarios";
    private const string Tienda = "Petshop / Peluquería";
    private const string Cuenta = "Plan y Soporte";

    public static IReadOnlyList<string> Categorias { get; } = [Facturacion, Citas, Clinica, Inventario, Usuarios, Tienda, Cuenta];

    public static IReadOnlyList<PreguntaFrecuente> Todas { get; } =
    [
        new(Facturacion, "¿Por qué el SRI rechazó mi comprobante?", "En Facturación → Facturas → Mis Facturas, el ícono de información junto al estado muestra el motivo que devolvió el SRI. Lo más común es la firma electrónica caducada (Facturación → Configuración → Firma), datos del emisor incompletos (Facturación → Configuración → Emisor) o una cédula o RUC del cliente incorrectos. Cuando lo corrijas, usa Reenviar al SRI en esa misma factura.", "facturas",
            Variantes: ["¿Por qué el SRI devolvió mi factura?", "¿Por qué no se autoriza una factura?", "Factura rechazada por el SRI, ¿qué hago?"]),
        new(Facturacion, "¿Cómo configuro la caja y el punto de emisión?", "Ve a Facturación → Configuración → Cajas y secuencias. Ahí agregas o editas cada punto de emisión y eliges cuál es el principal, que es el que se usa en los siguientes documentos. El establecimiento no se edita en esa pantalla y primero debes tener configurado el emisor. El número de la siguiente factura lo pone el sistema: lo ves arriba en Nueva Factura.", "facturacion/configuracion/caja",
            Variantes: ["¿Cómo cambio el punto de emisión?", "¿Dónde configuro las cajas y secuencias?", "¿Cómo configuro el punto de emisión?"]),
        new(Facturacion, "¿Cómo facturo lo que consumió un paciente?", "En Facturación → Facturas → Nueva Factura elige Orden veterinaria y busca por número de orden, NHCL, mascota o propietario. Se cargan los servicios y productos de la atención. Si antes quieres revisar los cargos o entregar una proforma en PDF, entra a Pre-facturación veterinaria.", "facturacion/nueva",
            Variantes: ["¿Cómo facturo una orden?", "¿Cómo facturo la atención de un paciente?", "¿Cómo cobro una consulta?", "¿Cómo emito una factura?", "¿Cómo facturo?", "¿Cómo facturar?"]),
        new(Facturacion, "¿Por qué no puedo cambiar el precio en la factura?", "Los precios no se modifican en la factura. Se cambian en Sistema → Configuración clínica, en Productos de la veterinaria o en Servicios de la veterinaria. Las líneas con candado vienen de la atención clínica y tampoco se pueden eliminar."),
        new(Facturacion, "¿Dónde cambio los precios?", "En Sistema → Configuración clínica: los de productos en Productos de la veterinaria y los de servicios en Servicios de la veterinaria. Los de las consultas también están en Servicios, eligiendo Precios de consulta (Default). Los cambia un administrador.", "administracion/servicios",
            Variantes: ["¿Cómo cambio el precio de un producto?", "¿Cómo cambio el precio de un servicio?", "¿Dónde configuro los precios de consulta?", "¿Cómo cambio el precio de la consulta?"]),
        new(Facturacion, "La orden quedó en $0.00 y no me deja facturar, ¿qué hago?", "No se puede emitir una factura en cero. Con la orden cargada en Nueva Factura usa Cerrar orden sin facturar: la orden sale de la cola y se liberan los medicamentos que estaban reservados.", "facturacion/nueva",
            Variantes: ["¿Cómo cierro una orden sin facturar?", "La orden está en cero, ¿qué hago?"]),
        new(Facturacion, "¿Cómo emito una nota de crédito?", "Ve a Facturación → Emisión de otros Documentos → Nota de Crédito, busca la factura por su número, indica el motivo y revisa los valores antes de enviar. También puedes hacerla desde el XML de la factura o de forma manual. Si la factura está autorizada, en Mis Facturas tienes además la opción NC Automática.", "facturacion/nota-credito",
            Variantes: ["¿Cómo hago una nota de crédito?", "¿Dónde hago una nota de crédito?"]),
        new(Facturacion, "¿Cómo anulo una factura?", "En Facturación → Facturas → Mis Facturas usa Anular Factura. Eso solo la marca como anulada dentro del sistema: si el comprobante ya fue emitido o autorizado, debes anularlo también en el portal del SRI.", "facturas",
            Variantes: ["¿Anular una factura en el sistema la anula también en el SRI?", "¿Dónde anulo una factura?", "¿Cómo elimino una factura?"]),
        new(Facturacion, "¿Dónde veo cuánto vendí hoy?", "En Facturación → Facturas → Mis Facturas pon la fecha de hoy en Desde y en Hasta, y mira Monto filtrado. No cuenta las anuladas y tampoco resta las notas de crédito. El dinero cobrado en tu turno está en Arqueo de caja.", "facturas",
            Variantes: ["¿Dónde veo lo que vendí hoy?", "¿Dónde veo las ventas del día?", "¿Dónde veo las ventas de hoy?", "¿Dónde veo las ventas del mes?", "¿Dónde veo cuánto se ha vendido?", "¿Dónde veo cuánto vendí este mes?", "¿Dónde veo el total de ventas?", "¿Dónde veo cuánto facturé hoy?"]),
        new(Facturacion, "¿Cómo vuelvo a enviar una factura al cliente?", "En Facturación → Facturas → Mis Facturas busca la factura y usa Enviar Correo. Ahí mismo puedes descargar el PDF o el XML.", "facturas",
            Variantes: ["¿Cómo reenvío una factura?", "¿Cómo envío una factura por correo?", "¿Cómo descargo el PDF de una factura?", "¿Cómo imprimo una factura?"]),
        new(Facturacion, "¿Dónde compro más documentos electrónicos?", "En Facturación → Configuración → Recargar documentos ves cuántos te quedan y puedes elegir un paquete.", "contabilidad/compra-documentos",
            Variantes: ["¿Cómo recargo documentos?", "¿Cómo compro documentos electrónicos?"]),

        new(Citas, "¿Por qué un médico no tiene turnos en la agenda?", "Porque no tiene un horario registrado para esos días o tiene un bloqueo. El administrador lo revisa en Programación clínica, en las pestañas Horarios semanales y Bloqueos y excepciones. Comprueba también que estés en la sucursal correcta.", "programacion/clinica",
            Variantes: ["¿Por qué no salen los horarios de un médico?", "¿Por qué un médico no aparece en la agenda?"]),
        new(Citas, "¿Cómo agendo una cita?", "En Admisión → Agenda de citas elige el médico y pulsa una casilla libre de la Agenda semanal. Se abre la cita con ese día y esa hora: elige el paciente, escribe el motivo y guárdala.", "admision/citas",
            EnElChat: "También puedo prepararla aquí: dime de qué mascota es.",
            Variantes: ["¿Cómo creo una cita?", "¿Dónde agendo una cita?", "¿Cómo saco un turno?"]),
        new(Citas, "¿Cómo configuro el horario de un médico?", "En Programación clínica, pestaña Horarios semanales. Las ausencias y los días que no atiende se ponen en Bloqueos y excepciones.", "programacion/clinica",
            Variantes: ["¿Dónde pongo los horarios de los médicos?", "¿Cómo bloqueo la agenda de un médico?"]),
        new(Citas, "¿Cómo reagendo o cancelo una cita?", "En Admisión → Agenda de citas busca la cita y usa Reagendar o Cancelar. Si la cita ya pasó a ser una orden de atención, esas opciones no aparecen: continúa desde la orden.", "admision/citas",
            EnElChat: "También puedo prepararlo aquí: dime de qué mascota es la cita.",
            Variantes: ["¿Cómo reagendo una cita?", "¿Cómo cancelo una cita?", "¿Cómo cambio una cita?", "¿Cómo elimino una cita?", "¿Cómo muevo una cita?"]),
        new(Citas, "¿Cómo paso una cita a atención cuando llega el paciente?", "En la lista de citas programadas, usa el botón que manda la cita a Recepción de Órdenes. Si el paciente llegó sin cita, crea la orden en Admisión → Recepción de órdenes con Nueva orden.", "admision/citas",
            Variantes: ["¿Cómo atiendo una cita?", "¿Cómo paso una cita a recepción?", "¿Qué hago cuando llega el paciente?"]),
        new(Citas, "¿Cómo registro un cliente y su mascota?", "En Admisión → Clientes, tutores y mascotas presiona Registrar: primero guardas al tutor y después a su mascota. Si el tutor ya existe, búscalo y usa Agregar mascota.", "admision/clientes-pacientes",
            Variantes: ["¿Cómo registro un cliente?", "¿Cómo registro un tutor?", "¿Cómo registro un paciente?", "¿Cómo registro una mascota?", "¿Cómo creo un cliente?", "¿Dónde registro un paciente nuevo?", "¿Cómo agrego una mascota a un tutor?"]),
        new(Citas, "¿Cómo creo una orden de atención?", "En Admisión → Recepción de órdenes presiona + Nueva orden, elige el paciente y el tipo de consulta, y asigna el médico.", "admision/ordenes",
            Variantes: ["¿Cómo creo una orden?", "¿Dónde creo una orden nueva?", "¿Cómo registro una orden?"]),
        new(Citas, "¿Cómo programo una cirugía?", "En Programación clínica, pestaña Cirugías. La Agenda de citas es para consultas médicas. Necesitas el paciente, el procedimiento, el equipo, la sala, la fecha y el horario.", "programacion/clinica",
            EnElChat: "También puedo prepararla aquí: dime de qué mascota es.",
            Variantes: ["¿Cómo agendo una cirugía?", "¿Dónde programo una cirugía?", "¿Cómo programo una operación?"]),
        new(Citas, "¿Puedo avisar al tutor por correo de una vacuna o un control?", "Sí. En Recordatorios crea uno de categoría Agenda, Vacunación o Seguimiento, activa Programar también un correo al tutor e indica el NHCL del paciente. El correo llega a la dirección registrada del tutor. Actívalo solo si el tutor aceptó recibir avisos.", "gestion/recordatorios",
            Variantes: ["¿Cómo creo un recordatorio?", "¿Cómo envío un recordatorio al tutor?", "¿Cómo aviso al dueño de una vacuna?"]),
        new(Citas, "¿Para qué sirve el botón App de un cliente?", "Abre el acceso de ese tutor a e-ForPets, la aplicación móvil. Muestra si ya lo tiene y permite enviarle la invitación a su correo, que debe estar en su ficha. Está en Admisión → Clientes, tutores y mascotas.", "admision/clientes-pacientes",
            Variantes: ["¿Para qué sirve el botón App?", "¿Qué hace el botón App en esta pantalla?", "¿Qué es e-ForPets?", "¿Cómo invito a un tutor a la app?", "¿Cómo doy acceso a la app móvil?", "¿Cómo ve el dueño a su mascota en el celular?"]),

        new(Clinica, "¿Por qué la pantalla se abre vacía, sin paciente?", "Es a propósito, para que no registres datos en el paciente equivocado. Elige la orden o el paciente al entrar. Si abres la pantalla desde el expediente de la orden, ya aparece cargado.",
            Variantes: ["¿Por qué la pantalla sale vacía?", "¿Por qué no aparece ningún paciente en la pantalla?"]),
        new(Clinica, "¿Cómo registro una vacuna?", "En la Anamnesis abre la orden del paciente y entra a la pestaña 4, Antecedentes y Carnet Vacunas. Elige el tipo, el producto, la cantidad y la fecha del próximo refuerzo, y presiona +. Si el producto controla inventario, se descuenta del stock. El carnet completo se ve en Clientes, tutores y mascotas, en Resumen / Historia.", "consulta/fichamedica",
            Variantes: ["¿Dónde registro una vacuna?", "¿Cómo pongo una vacuna?", "¿Cómo registro una desparasitación?", "¿Dónde veo el carnet de vacunas?", "¿Dónde está el carnet de vacunas?", "¿Dónde veo las vacunas de una mascota?"]),
        new(Clinica, "¿Cómo ingreso un paciente a hospitalización?", "En Hospitalización 24h → Bandeja de órdenes, busca al paciente en la cola de ingreso y presiona Iniciar ingreso. Ahí eliges la jaula y registras las indicaciones. Si no aparece, revisa que en la Anamnesis esté marcado que requiere hospitalización.", "kardex/ordenes",
            Variantes: ["¿Cómo hospitalizo un paciente?", "¿Cómo interno un paciente?"]),
        new(Clinica, "¿Cómo cambio un paciente de hospitalización a cirugía o recuperación?", "En Hospitalización 24h → Bandeja de órdenes abre Expediente / Módulos y activa Requiere Cirugía. Al presionar Finalizar cirugía, el paciente pasa solo a recuperación. Para sacarlo, en Quirófano y anestesia → Sala de recuperación elige si va a hospitalización o a alta y presiona Sacar de recuperación. La jaula la eliges tú.", "kardex/ordenes",
            Variantes: ["¿Cómo paso un paciente a cirugía?", "¿Cómo paso un paciente a recuperación?", "¿Cómo saco un paciente de recuperación?"]),
        new(Clinica, "¿Por qué no puedo quitar Requiere Cirugía o Requiere Hospitalización?", "Se bloquea cuando ese módulo ya tiene registros guardados. Además, siempre debe quedar uno de los dos activo: para cambiar de uno a otro, activa primero el nuevo.", "kardex/ordenes"),
        new(Clinica, "¿Cómo funciona el cobro de hospitalización y recuperación?", "La hospitalización tiene un precio por día y se cobra en proporción a las horas, desde el ingreso hasta el alta. La recuperación tiene un precio por hora. En ambas se cobra como mínimo una hora. Los precios se cambian en Sistema → Configuración clínica → Servicios de la veterinaria, opción Hospitalización y recuperación. Si la recuperación tiene precio $0, no se cobra.", "administracion/servicios",
            Variantes: ["¿Cómo se cobra la hospitalización?", "¿Cómo se cobra la recuperación?", "¿Dónde cambio el precio de la hospitalización?"]),
        new(Clinica, "¿Cómo doy de alta a un paciente?", "En Hospitalización 24h → Consentimientos y alta elige la orden, completa el plan de alta y presiona Dar de Alta. La orden sale de la bandeja, se libera la jaula y los gastos quedan listos en Facturación.", "consulta/autorizaciones",
            Variantes: ["¿Cómo le doy el alta a un paciente?", "¿Dónde doy el alta?"]),
        new(Clinica, "¿Cómo descargo la epicrisis?", "En Hospitalización 24h → Epicrisis elige la orden y presiona Descargar PDF. Activa PDF con anexos si quieres incluir el monitoreo hora por hora.", "hospitalizacion/epicrisis",
            Variantes: ["¿Cómo imprimo la epicrisis?", "¿Dónde está la epicrisis?"]),
        new(Clinica, "¿Cómo envío la receta al correo del tutor?", "En Consulta e historia → Recetario médico abre la orden y usa Firmar y enviar al correo. El tutor debe tener un correo registrado en su ficha. El certificado para firmar documentos clínicos se carga en Mi perfil y es distinto de la firma para facturar.", "consulta/recetario",
            Variantes: ["¿Cómo envío una receta?", "¿Cómo firmo una receta?"]),
        new(Clinica, "¿Puede el asistente de IA guardar cosas por su cuenta?", "No. Cuando le pides agendar una cita o programar una cirugía, prepara una tarjeta con los datos y no guarda nada hasta que la confirmas. Las dosis que muestra son referenciales: revísalas antes de administrarlas."),

        new(Inventario, "¿Por qué no me deja vender un producto si aparece con stock?", "Porque se vende solo el stock libre. No cuentan las unidades reservadas para recetas, hospitalización, cirugía o pedidos, ni las de lotes vencidos. En Farmacia y despacho, pestaña Stock físico y reservado, puedes ver cuánto hay físico, reservado y libre. Revisa también que estés en la sucursal correcta.", "farmacia",
            Variantes: ["¿Por qué no puedo vender un producto?", "¿Por qué dice stock insuficiente?"]),
        new(Inventario, "¿Cómo ingreso stock?", "Si tienes la factura del proveedor, usa Compras → Registrar la compra. Para cargar saldos iniciales usa Inventarios → Asignar stock a productos, donde también puedes importar un Excel. Si recibiste productos sin factura, usa Inventarios → Operaciones de inventario → Ingreso externo.", "contabilidad/inventarios/asignar-stock",
            Variantes: ["¿Cómo agrego stock a un producto?", "¿Cómo aumento el stock de un producto?", "¿Cómo cargo el inventario?", "¿Cómo registro una compra?"]),
        new(Inventario, "¿Cómo creo un producto o un servicio?", "En Sistema → Configuración clínica entra a Productos de la veterinaria o a Servicios de la veterinaria y presiona + Nuevo registro. Solo puede hacerlo un administrador.", "administracion/productos",
            EnElChat: "Si eres administrador, también puedo prepararlo aquí: dime el nombre y el precio.",
            Variantes: ["¿Cómo creo un producto?", "¿Cómo creo un servicio?", "¿Dónde registro un producto nuevo?", "¿Cómo agrego un producto al catálogo?"]),
        new(Inventario, "¿Cómo paso productos de una sucursal a otra?", "En Inventarios → Operaciones de inventario abre la pestaña de transferencia. La salida de una sucursal y la entrada en la otra se registran juntas.", "contabilidad/inventarios/operaciones",
            Variantes: ["¿Cómo transfiero productos entre sucursales?", "¿Cómo hago una transferencia de inventario?", "¿Cómo envío productos a otra sucursal?"]),
        new(Inventario, "¿Cómo doy de baja productos dañados o caducados?", "En Inventarios → Operaciones de inventario abre la pestaña de mermas, elige el producto e indica el motivo. Si solo está mal la fecha de vencimiento del lote, corrígela en la pestaña de caducidades.", "contabilidad/inventarios/operaciones",
            Variantes: ["¿Cómo registro una merma?", "¿Cómo saco del inventario un producto vencido?", "¿Cómo corrijo la fecha de caducidad de un lote?"]),
        new(Inventario, "El conteo físico no coincide con el sistema, ¿cómo lo corrijo?", "En Inventarios → Operaciones de inventario usa Toma física: escribes lo que contaste y el sistema registra solo la diferencia.", "contabilidad/inventarios/operaciones",
            Variantes: ["¿Cómo hago una toma física?", "¿Cómo ajusto el inventario?", "¿Cómo corrijo el stock?"]),
        new(Inventario, "¿Dónde abro, reviso y cierro la caja?", "En Administración → Facturación → Facturas → Arqueo de caja. Abres con el saldo inicial en efectivo, revisas los cobros y pagos del turno por forma de pago y, al cerrar, cuentas el efectivo para ver si sobra o falta.", "contabilidad/arqueo-caja",
            Variantes: ["¿Cómo abro la caja?", "¿Cómo cierro la caja?", "¿Cómo hago el arqueo de caja?", "¿Cómo hago el cierre de caja?", "¿Dónde veo el dinero que hay en la caja?"]),

        new(Usuarios, "¿Cómo quito o doy permisos a un rol o usuario?", "En Seguridad → Roles defines los permisos de cada rol y en Seguridad → Asignar permisos personalizas a un usuario. Mientras un usuario tenga permisos personalizados, los cambios de su rol no le llegan: para volver atrás usa Usar permisos predeterminados del rol. Los administradores siempre tienen acceso a todos los módulos. Soporte técnico es solo para administradores.", "administracion/roles-permisos",
            Variantes: ["¿Cómo doy permisos a un usuario?", "¿Cómo asigno permisos?", "¿Cómo cambio los permisos de un rol?"]),
        new(Usuarios, "Un usuario olvidó su contraseña, ¿cómo la cambio?", "Un administrador entra a Seguridad → Usuarios y usa Cambiar contraseña en ese usuario. La nueva debe tener al menos 8 caracteres. Por ahora no se puede recuperar por correo.", "administracion/usuarios",
            Variantes: ["¿Cómo cambio la contraseña de un usuario?", "¿Cómo cambio mi contraseña?", "¿Cómo restablezco una contraseña?", "¿Dónde cambio la clave?"]),
        new(Usuarios, "¿Cómo creo un usuario?", "En Seguridad → Usuarios presiona + Nuevo usuario, completa sus datos, elige el rol y marca las sucursales donde trabaja.", "administracion/usuarios",
            Variantes: ["¿Cómo agrego un usuario?", "¿Cómo registro un médico nuevo?", "¿Dónde creo un usuario nuevo?"]),
        new(Usuarios, "¿Cómo creo un rol?", "En Seguridad → Roles presiona + Nuevo rol, escribe el nombre, marca los módulos que podrá usar y presiona Crear rol. Después asígnalo a cada persona en Seguridad → Usuarios.", "administracion/roles",
            Variantes: ["¿Cómo agrego un rol?", "¿Dónde creo un rol nuevo?", "¿Cómo creo un rol para un usuario?"]),
        new(Usuarios, "Un usuario no ve una sucursal, ¿qué reviso?", "En Seguridad → Usuarios edita al usuario y marca las sucursales donde trabaja. La sucursal activa se cambia en el selector de la parte superior de la pantalla.", "administracion/usuarios",
            Variantes: ["¿Por qué no veo una sucursal?"]),
        new(Usuarios, "¿Cómo cambio de sucursal?", "En el selector de la parte superior de la pantalla. Si no aparece la que buscas, un administrador debe marcarla en tu usuario, en Seguridad → Usuarios.",
            Variantes: ["¿Dónde cambio la sucursal activa?", "¿Cómo entro a otra sucursal?"]),
        new(Usuarios, "¿Qué hago cuando alguien deja de trabajar en la veterinaria?", "En Seguridad → Usuarios usa Desactivar en esa cuenta. Si vuelve, la puedes activar otra vez.", "administracion/usuarios",
            Variantes: ["¿Cómo desactivo un usuario?", "¿Cómo elimino un usuario?"]),

        new(Tienda, "¿Cómo activo productos en el catálogo de Petshop?", "Ve a Petshop → Catálogo de productos y activa Publicado en los que quieras mostrar. En Editar cambias la foto, la descripción y la entrega. Los que no tienen stock salen como Out of Stock (agotados) hasta que ingreses inventario.", "petshop/catalogo",
            Variantes: ["¿Cómo publico un producto en Petshop?", "¿Cómo publico un producto en la app?"]),
        new(Tienda, "Publiqué un producto y no aparece en la app, ¿por qué?", "Revisa en Petshop → Configuración de tienda que esa sucursal tenga marcado Petshop habilitado. Cada sucursal tiene su propia configuración y sus propios productos publicados.", "petshop/configuracion",
            Variantes: ["¿Por qué un producto publicado no aparece en la app?"]),
        new(Tienda, "¿Qué pasa con el stock si cancelo un pedido de Petshop?", "El pedido reserva el stock. Si lo cancelas, vuelve al inventario disponible en ese momento. Si lo facturas, se descuenta al emitir la factura.", "petshop/pedidos"),
        new(Tienda, "¿Cómo agendo una cita de peluquería?", "En Peluquería → Agenda de peluquería presiona Nueva cita: busca la mascota, elige el responsable, el día y una hora libre, marca los servicios y guarda.", "peluqueria/citas",
            EnElChat: "También puedo prepararla aquí: dime de qué mascota es.",
            Variantes: ["¿Cómo creo una cita de peluquería?", "¿Cómo agendo un baño?", "¿Dónde agendo un corte de pelo?"]),
        new(Tienda, "¿Cómo cobro un servicio de peluquería?", "En Peluquería → Órdenes de peluquería, cuando el servicio esté listo, presiona Entregar y enviar a facturación. Luego, en Nueva Factura, elige Orden Peluquería.", "peluqueria/ordenes",
            Variantes: ["¿Cómo facturo un servicio de peluquería?", "¿Cómo cobro un baño?"]),

        new(Cuenta, "No veo un módulo en el menú, ¿por qué?", "Puede ser por los permisos del usuario o por el plan contratado. Los permisos se revisan en Seguridad → Asignar permisos y el plan en Planes y suscripciones. Por ejemplo, hospitalización y quirófano están desde el plan Clínica. Petshop y Peluquería vienen en el plan Hospital o se contratan aparte.",
            Variantes: ["¿Por qué no veo un módulo?", "¿Por qué no me aparece un módulo?", "¿Por qué no me aparece un módulo en el menú?", "¿Por qué no veo una pantalla?"]),
        new(Cuenta, "Me dice que alcancé el límite de veterinarios, ¿qué hago?", "Cada plan incluye una cantidad de veterinarios. En Planes y suscripciones ves cuántos incluye el tuyo. Puedes desactivar las cuentas que ya no se usan o pedir una ampliación por un ticket.", "suscripciones"),
        new(Cuenta, "¿Dónde están los tutoriales?", "Abre la pantalla que quieres aprender, haz clic en tu nombre, arriba a la derecha, y elige Tutoriales. Te muestra el recorrido de esa pantalla.",
            Variantes: ["¿Dónde puedo encontrar los tutoriales?", "¿Cómo veo un tutorial?", "¿Hay tutoriales del sistema?"]),
        new(Cuenta, "¿Cómo pido ayuda a soporte?", "Un administrador entra a Soporte técnico y presiona Nuevo ticket.", "soporte",
            Variantes: ["¿Cómo contacto a soporte técnico?", "¿Cómo creo un ticket?", "¿Dónde reporto un problema del sistema?"]),
        new(Cuenta, "¿Qué debo incluir en un ticket para que lo resuelvan rápido?", "Escribe en qué pantalla estabas, qué hiciste y qué mensaje salió, y adjunta una captura. Puedes subir hasta 3 archivos PNG, JPG, WEBP o PDF de 5 MB cada uno. Nunca envíes contraseñas ni la clave de tu firma electrónica.", "soporte"),
        new(Cuenta, "Cerré un ticket y el problema volvió, ¿abro otro?", "No hace falta. Abre el ticket resuelto y usa Reabrir para continuar la misma conversación.", "soporte")
    ];

    /// <summary>Busca por palabras, sin importar tildes ni mayúsculas: "facturacion" encuentra "Facturación".</summary>
    public static IEnumerable<PreguntaFrecuente> Buscar(string? texto, string? categoria)
    {
        var palabras = AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar(texto ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Todas.Where(p => (string.IsNullOrEmpty(categoria) || p.Categoria == categoria)
            && AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar($"{p.Categoria} {p.Pregunta} {p.Respuesta}") is var todo
            && Array.TrueForAll(palabras, x => todo.Contains(x, StringComparison.Ordinal)));
    }

    // ---------- Para el asistente de IA ----------

    // Lo que sobra al comparar dos preguntas. "No" y "sin" no están: cambian lo que se pregunta.
    private static readonly HashSet<string> Relleno =
    [
        "a", "al", "algo", "ahi", "aqui", "bien", "buenas", "buenos", "como", "con", "cual", "cuando", "de", "debo", "del", "desde", "dia", "dias", "dime", "disculpa",
        "donde", "el", "ella", "en", "encontrar", "encuentro", "es", "esa", "ese", "eso", "esta", "estan", "este", "esto", "explicame", "favor", "forma", "funcionalidad", "ha",
        "hace", "hacer", "hacia", "hago", "hay", "hola", "ir", "la", "las", "le", "les", "lo", "los", "manera", "me", "mi", "mis", "necesito", "o", "oye", "para",
        "parte", "pasa", "pero", "podria", "por", "porfa", "porfavor", "porque", "puede", "puedo", "que", "quiero", "saber", "se", "ser", "si", "sirve", "sistema", "son", "su", "sus", "tal",
        "te", "tengo", "tu", "un", "una", "unas", "uno", "unos", "y", "ya", "yo"
    ];

    private static readonly HashSet<string> Niegan = ["no", "sin", "nunca", "tampoco"];

    // Pide que le expliquen algo. "Citas canceladas" o "¿cuántas facturas anulé?" piden datos, no cómo se hace.
    [GeneratedRegex(@"\b(?:como|donde|por que|porque|para que|que (?:hace|es|hago|pasa|debo)|en que|puedo|se puede|hay (?=tutorial))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideExplicacion();

    [GeneratedRegex(@"\b(?:cuant[oa]s?|cuanto|quien(?:es)?|cuales|muestra\w*|lista\w*|ultim[oa]s?|hoy|ayer|manana)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideDatos();

    // "¿Dónde veo cuánto vendí hoy?" pregunta dónde se mira, no la cantidad.
    [GeneratedRegex(@"^\W*(?:(?:hola|buen(?:as|os)?(?: dias?| tardes?| noches?)?|disculp\w+|una (?:pregunta|consulta|duda))\W+)*(?:donde|como|en que (?:pantalla|parte|modulo|menu|seccion))\s+(?:(?:puedo|se|me|lo|la)\s+)*(?:veo|ver|reviso|revisar|consulto|consultar|miro|mirar|encuentro|saco|sacar)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexDondeSeVe();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoPalabra();

    // "Hola, buenas tardes, una consulta: ¿en qué pantalla…?" no dice nada de lo que pregunta.
    [GeneratedRegex(@"^\W*(?:(?:hola|buen(?:as|os)?(?: dias?| tardes?| noches?)?|disculp\w+|una (?:pregunta|consulta|duda))\W+)+|\ben que (?:pantalla|modulo|parte|menu|opcion|seccion|lugar)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPreambulo();

    // "Reagendo", "reagendar" y "reagendada" quedan en "reagend"; "citas", en "cit". "Médico" y "medicina" siguen siendo distintas.
    [GeneratedRegex(@"(?<=\w{3})(?:[aei]r(?:l[oae]s?|se|me)?|a(?:d[oa]s?|cion(?:es)?|ndo|mos|s|n)?|e(?:s|mos)?|i(?:d[oa]s?|endo|mos)|os?)$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexTerminacion();

    /// <summary>Las que cambian de raíz o significan lo mismo.</summary>
    private static readonly Dictionary<string, string> Iguales = new(StringComparer.Ordinal)
    {
        ["veo"] = "ver", ["ve"] = "ver", ["ven"] = "ver", ["vea"] = "ver", ["cerrar"] = "cierro", ["cierre"] = "cierro", ["mover"] = "muevo", ["transferir"] = "transfiero",
        ["transferencia"] = "transfiero", ["transferencias"] = "transfiero", ["clave"] = "contrasena", ["claves"] = "contrasena", ["animal"] = "mascota",
        ["caducidad"] = "caduca", ["vence"] = "caduca", ["vencen"] = "caduca", ["vencer"] = "caduca", ["vencimiento"] = "caduca", ["vencido"] = "caduca", ["vencidos"] = "caduca",
        ["salen"] = "sale", ["aparecen"] = "aparece", ["doctor"] = "medico", ["doctora"] = "medico", ["doctores"] = "medico", ["veterinario"] = "medico"
    };

    private static string Raiz(string palabra) => RegexTerminacion().Replace(palabra.EndsWith("ologo", StringComparison.Ordinal) || palabra.EndsWith("ologa", StringComparison.Ordinal)
        ? "medico" : Iguales.GetValueOrDefault(palabra, palabra), string.Empty);

    /// <param name="Palabras">Solo la raíz, sin relleno ni repetidas.</param>
    /// <param name="Sola">La palabra entera cuando no queda más que una.</param>
    private sealed record Buscable(HashSet<string> Palabras, bool Niega, string? Sola);

    private static Buscable Preparar(string texto)
    {
        var palabras = RegexNoPalabra().Split(RegexPreambulo().Replace(AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar(texto), " ")).Where(p => p.Length > 0).ToList();
        var quedan = palabras.FindAll(p => !Relleno.Contains(p) && !Niegan.Contains(p));
        return new(quedan.Select(Raiz).ToHashSet(), palabras.Exists(Niegan.Contains), quedan.Count == 1 ? quedan[0] : null);
    }

    private static readonly (PreguntaFrecuente Frecuente, List<Buscable> Formas, HashSet<string> Todo)[] Preparadas = [.. Todas.Select(p =>
        (p, new[] { p.Pregunta }.Concat(p.Variantes ?? []).Select(Preparar).ToList(), Preparar($"{p.Pregunta} {string.Join(' ', p.Variantes ?? [])} {p.Respuesta}").Palabras))];

    private static double Parecido(Buscable a, Buscable b)
    {
        int comunes = a.Palabras.Count(b.Palabras.Contains);
        return comunes == 0 ? 0 : (double)comunes / (a.Palabras.Count + b.Palabras.Count - comunes);
    }

    /// <summary>La que pregunta lo mismo con otras palabras, para contestarla sin IA. Null si hay alguna duda.</summary>
    public static PreguntaFrecuente? LaMisma(string pregunta)
    {
        const double casiIgual = 0.8;
        var normal = AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        if (!RegexPideExplicacion().IsMatch(normal) || (RegexPideDatos().IsMatch(normal) && !RegexDondeSeVe().IsMatch(normal))) return null;
        var buscada = Preparar(pregunta);
        // "¿Dónde está la factura?" no es "¿cómo facturo?": con una sola palabra tiene que ser la misma, no solo su raíz.
        return Preparadas.Select(p => (p.Frecuente, Parecido: p.Formas.Where(f => f.Niega == buscada.Niega && f.Sola == buscada.Sola).Select(f => Parecido(buscada, f)).DefaultIfEmpty().Max()))
            .Where(p => p.Parecido >= casiIgual).OrderByDescending(p => p.Parecido).Select(p => p.Frecuente).FirstOrDefault();
    }

    /// <summary>Raíces de un texto, sin relleno: también busca con ellas las pantallas el asistente.</summary>
    internal static HashSet<string> Raices(string? texto) => Preparar(texto ?? string.Empty).Palabras;

    /// <summary>"¿Cómo creo una jaula?" no se parece a "¿cómo creo un usuario?" solo por el verbo.</summary>
    internal static bool EsVerboGeneral(string raiz) => Generales.Contains(raiz);

    private static readonly HashSet<string> Generales = [.. new[] { "ver", "creo", "registro", "agrego", "pongo", "poner", "cambio", "configuro", "nuevo", "busco", "reviso" }.Select(Raiz)];

    /// <summary>Las que pueden servir para contestar, de más a menos parecida.</summary>
    public static List<PreguntaFrecuente> Parecidas(string texto)
    {
        const int maximo = 2;
        const double minimo = 0.4, minimoPregunta = 0.25, porLaRespuesta = 0.25;
        var buscada = Preparar(texto);
        if (buscada.Palabras.IsSubsetOf(Generales)) return [];
        // "¿Cómo cancelo una cita de peluquería?" no se contesta con las citas médicas.
        string[] tiendas = [.. new[] { "peluqueria", "petshop" }.Select(Raiz).Where(buscada.Palabras.Contains)];
        return Preparadas.Where(p => Array.TrueForAll(tiendas, p.Todo.Contains)).Select(p => (p.Frecuente,
                EnLaPregunta: p.Formas.Where(f => f.Sola is null && f.Palabras.Any(x => buscada.Palabras.Contains(x) && !Generales.Contains(x))).Select(f => Parecido(buscada, f)).DefaultIfEmpty().Max(),
                EnLaRespuesta: porLaRespuesta * buscada.Palabras.Count(p.Todo.Contains) / buscada.Palabras.Count))
            .Where(p => p.EnLaPregunta >= minimoPregunta && p.EnLaPregunta + p.EnLaRespuesta >= minimo)
            .OrderByDescending(p => p.EnLaPregunta + p.EnLaRespuesta).Take(maximo).Select(p => p.Frecuente).ToList();
    }
}
