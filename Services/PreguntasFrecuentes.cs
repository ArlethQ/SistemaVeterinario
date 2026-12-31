namespace HosvetKardex.Web.Services;

public sealed record PreguntaFrecuente(string Categoria, string Pregunta, string Respuesta);

/// <summary>
/// Preguntas frecuentes de Soporte técnico. Los nombres de menús y botones son los que se ven en pantalla:
/// si cambia una pantalla, hay que revisar aquí su respuesta.
/// </summary>
public static class PreguntasFrecuentes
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
        new(Facturacion, "¿Por qué el SRI rechazó mi comprobante?", "En Facturación → Facturas → Mis Facturas, el ícono de información junto al estado muestra el motivo que devolvió el SRI. Lo más común es la firma electrónica caducada (Facturación → Configuración → Firma), datos del emisor incompletos (Facturación → Configuración → Emisor) o una cédula o RUC del cliente incorrectos. Cuando lo corrijas, usa Reenviar al SRI en esa misma factura."),
        new(Facturacion, "¿Cómo configuro la caja y el punto de emisión?", "Ve a Facturación → Configuración → Cajas y secuencias. Ahí agregas o editas cada punto de emisión y eliges cuál es el principal, que es el que se usa en los siguientes documentos. El establecimiento no se edita en esa pantalla y primero debes tener configurado el emisor. El número de la siguiente factura lo pone el sistema: lo ves arriba en Nueva Factura."),
        new(Facturacion, "¿Cómo facturo lo que consumió un paciente?", "En Facturación → Facturas → Nueva Factura elige Orden veterinaria y busca por número de orden, NHCL, mascota o propietario. Se cargan los servicios y productos de la atención. Si antes quieres revisar los cargos o entregar una proforma en PDF, entra a Pre-facturación veterinaria."),
        new(Facturacion, "¿Por qué no puedo cambiar el precio en la factura?", "Los precios no se modifican en la factura. Se cambian en Sistema → Configuración clínica, en Productos de la veterinaria o en Servicios de la veterinaria. Las líneas con candado vienen de la atención clínica y tampoco se pueden eliminar."),
        new(Facturacion, "La orden quedó en $0.00 y no me deja facturar, ¿qué hago?", "No se puede emitir una factura en cero. Con la orden cargada en Nueva Factura usa Cerrar orden sin facturar: la orden sale de la cola y se liberan los medicamentos que estaban reservados."),
        new(Facturacion, "¿Cómo emito una nota de crédito?", "Ve a Facturación → Emisión de otros Documentos → Nota de Crédito, busca la factura por su número, indica el motivo y revisa los valores antes de enviar. También puedes hacerla desde el XML de la factura o de forma manual. Si la factura está autorizada, en Mis Facturas tienes además la opción NC Automática."),
        new(Facturacion, "¿Anular una factura en el sistema la anula también en el SRI?", "No. Anular Factura, en Mis Facturas, solo la marca como anulada dentro del sistema. Si el comprobante ya fue emitido o autorizado, debes anularlo también en el portal del SRI."),
        new(Facturacion, "¿Cómo vuelvo a enviar una factura al cliente?", "En Facturación → Facturas → Mis Facturas busca la factura y usa Enviar Correo. Ahí mismo puedes descargar el PDF o el XML."),
        new(Facturacion, "¿Dónde compro más documentos electrónicos?", "En Facturación → Configuración → Recargar documentos ves cuántos te quedan y puedes elegir un paquete."),

        new(Citas, "¿Por qué un médico no tiene turnos en la agenda?", "Porque no tiene un horario registrado para esos días o tiene un bloqueo. El administrador lo revisa en Programación clínica, en las pestañas Horarios semanales y Bloqueos y excepciones. Comprueba también que estés en la sucursal correcta."),
        new(Citas, "¿Cómo reagendo o cancelo una cita?", "En Admisión → Agenda de citas busca la cita y usa Reagendar o Cancelar. Si la cita ya pasó a ser una orden de atención, esas opciones no aparecen: continúa desde la orden."),
        new(Citas, "¿Cómo paso una cita a atención cuando llega el paciente?", "En la lista de citas programadas, usa el botón que manda la cita a Recepción de Órdenes. Si el paciente llegó sin cita, crea la orden en Admisión → Recepción de órdenes con Nueva orden."),
        new(Citas, "¿Cómo programo una cirugía?", "En Programación clínica, pestaña Cirugías. La Agenda de citas es para consultas médicas. Necesitas el paciente, el procedimiento, el equipo, la sala, la fecha y el horario."),
        new(Citas, "¿Puedo avisar al tutor por correo de una vacuna o un control?", "Sí. En Recordatorios crea uno de categoría Agenda, Vacunación o Seguimiento, activa Programar también un correo al tutor e indica el NHCL del paciente. El correo llega a la dirección registrada del tutor. Actívalo solo si el tutor aceptó recibir avisos."),

        new(Clinica, "¿Por qué la pantalla se abre vacía, sin paciente?", "Es a propósito, para que no registres datos en el paciente equivocado. Elige la orden o el paciente al entrar. Si abres la pantalla desde el expediente de la orden, ya aparece cargado."),
        new(Clinica, "¿Cómo ingreso un paciente a hospitalización?", "En Hospitalización 24h → Bandeja de órdenes, busca al paciente en la cola de ingreso y presiona Iniciar ingreso. Ahí eliges la jaula y registras las indicaciones. Si no aparece, revisa que en la Anamnesis esté marcado que requiere hospitalización."),
        new(Clinica, "¿Cómo cambio un paciente de hospitalización a cirugía o recuperación?", "En Hospitalización 24h → Bandeja de órdenes abre Expediente / Módulos y activa Requiere Cirugía. Al presionar Finalizar cirugía, el paciente pasa solo a recuperación. Para sacarlo, en Quirófano y anestesia → Sala de recuperación elige si va a hospitalización o a alta y presiona Sacar de recuperación. La jaula la eliges tú."),
        new(Clinica, "¿Por qué no puedo quitar Requiere Cirugía o Requiere Hospitalización?", "Se bloquea cuando ese módulo ya tiene registros guardados. Además, siempre debe quedar uno de los dos activo: para cambiar de uno a otro, activa primero el nuevo."),
        new(Clinica, "¿Cómo funciona el cobro de hospitalización y recuperación?", "La hospitalización tiene un precio por día y se cobra en proporción a las horas, desde el ingreso hasta el alta. La recuperación tiene un precio por hora. En ambas se cobra como mínimo una hora. Los precios se cambian en Sistema → Configuración clínica → Servicios de la veterinaria, opción Hospitalización y recuperación. Si la recuperación tiene precio $0, no se cobra."),
        new(Clinica, "¿Cómo doy de alta a un paciente?", "En Hospitalización 24h → Consentimientos y alta elige la orden, completa el plan de alta y presiona Dar de Alta. La orden sale de la bandeja, se libera la jaula y los gastos quedan listos en Facturación."),
        new(Clinica, "¿Cómo descargo la epicrisis?", "En Hospitalización 24h → Epicrisis elige la orden y presiona Descargar PDF. Activa PDF con anexos si quieres incluir el monitoreo hora por hora."),
        new(Clinica, "¿Cómo envío la receta al correo del tutor?", "En Consulta e historia → Recetario médico abre la orden y usa Firmar y enviar al correo. El tutor debe tener un correo registrado en su ficha. El certificado para firmar documentos clínicos se carga en Mi perfil y es distinto de la firma para facturar."),
        new(Clinica, "¿Puede el asistente de IA guardar cosas por su cuenta?", "No. Cuando le pides agendar una cita o programar una cirugía, prepara una tarjeta con los datos y no guarda nada hasta que la confirmas. Las dosis que muestra son referenciales: revísalas antes de administrarlas."),

        new(Inventario, "¿Por qué no me deja vender un producto si aparece con stock?", "Porque se vende solo el stock libre. No cuentan las unidades reservadas para recetas, hospitalización, cirugía o pedidos, ni las de lotes vencidos. En Farmacia y despacho, pestaña Stock físico y reservado, puedes ver cuánto hay físico, reservado y libre. Revisa también que estés en la sucursal correcta."),
        new(Inventario, "¿Cómo ingreso stock?", "Si tienes la factura del proveedor, usa Compras → Registrar la compra. Para cargar saldos iniciales usa Inventarios → Asignar stock a productos, donde también puedes importar un Excel. Si recibiste productos sin factura, usa Inventarios → Operaciones de inventario → Ingreso externo."),
        new(Inventario, "¿Cómo paso productos de una sucursal a otra?", "En Inventarios → Operaciones de inventario abre la pestaña de transferencia. La salida de una sucursal y la entrada en la otra se registran juntas."),
        new(Inventario, "¿Cómo doy de baja productos dañados o caducados?", "En Inventarios → Operaciones de inventario abre la pestaña de mermas, elige el producto e indica el motivo. Si solo está mal la fecha de vencimiento del lote, corrígela en la pestaña de caducidades."),
        new(Inventario, "El conteo físico no coincide con el sistema, ¿cómo lo corrijo?", "En Inventarios → Operaciones de inventario usa Toma física: escribes lo que contaste y el sistema registra solo la diferencia."),
        new(Inventario, "¿Dónde abro, reviso y cierro la caja?", "En Administración → Facturación → Facturas → Arqueo de caja. Abres con el saldo inicial en efectivo, revisas los cobros y pagos del turno por forma de pago y, al cerrar, cuentas el efectivo para ver si sobra o falta."),

        new(Usuarios, "¿Cómo quito o doy permisos a un rol o usuario?", "En Seguridad → Roles defines los permisos de cada rol y en Seguridad → Asignar permisos personalizas a un usuario. Mientras un usuario tenga permisos personalizados, los cambios de su rol no le llegan: para volver atrás usa Usar permisos predeterminados del rol. Los administradores siempre tienen acceso a todos los módulos. Soporte técnico es solo para administradores."),
        new(Usuarios, "Un usuario olvidó su contraseña, ¿cómo la cambio?", "Un administrador entra a Seguridad → Usuarios y usa Cambiar contraseña en ese usuario. La nueva debe tener al menos 8 caracteres. Por ahora no se puede recuperar por correo."),
        new(Usuarios, "Un usuario no ve una sucursal, ¿qué reviso?", "En Seguridad → Usuarios edita al usuario y marca las sucursales donde trabaja. La sucursal activa se cambia en el selector de la parte superior de la pantalla."),
        new(Usuarios, "¿Qué hago cuando alguien deja de trabajar en la veterinaria?", "En Seguridad → Usuarios usa Desactivar en esa cuenta. Si vuelve, la puedes activar otra vez."),

        new(Tienda, "¿Cómo activo productos en el catálogo de Petshop?", "Ve a Petshop → Catálogo de productos y activa Publicado en los que quieras mostrar. En Editar cambias la foto, la descripción y la entrega. Los que no tienen stock salen como Out of Stock (agotados) hasta que ingreses inventario."),
        new(Tienda, "Publiqué un producto y no aparece en la app, ¿por qué?", "Revisa en Petshop → Configuración de tienda que esa sucursal tenga marcado Petshop habilitado. Cada sucursal tiene su propia configuración y sus propios productos publicados."),
        new(Tienda, "¿Qué pasa con el stock si cancelo un pedido de Petshop?", "El pedido reserva el stock. Si lo cancelas, vuelve al inventario disponible en ese momento. Si lo facturas, se descuenta al emitir la factura."),
        new(Tienda, "¿Cómo cobro un servicio de peluquería?", "En Peluquería → Órdenes de peluquería, cuando el servicio esté listo, presiona Entregar y enviar a facturación. Luego, en Nueva Factura, elige Orden Peluquería."),

        new(Cuenta, "No veo un módulo en el menú, ¿por qué?", "Puede ser por los permisos del usuario o por el plan contratado. Los permisos se revisan en Seguridad → Asignar permisos y el plan en Planes y suscripciones. Por ejemplo, hospitalización y quirófano están desde el plan Clínica. Petshop y Peluquería vienen en el plan Hospital o se contratan aparte."),
        new(Cuenta, "Me dice que alcancé el límite de veterinarios, ¿qué hago?", "Cada plan incluye una cantidad de veterinarios. En Planes y suscripciones ves cuántos incluye el tuyo. Puedes desactivar las cuentas que ya no se usan o pedir una ampliación por un ticket."),
        new(Cuenta, "¿Qué debo incluir en un ticket para que lo resuelvan rápido?", "Escribe en qué pantalla estabas, qué hiciste y qué mensaje salió, y adjunta una captura. Puedes subir hasta 3 archivos PNG, JPG, WEBP o PDF de 5 MB cada uno. Nunca envíes contraseñas ni la clave de tu firma electrónica."),
        new(Cuenta, "Cerré un ticket y el problema volvió, ¿abro otro?", "No hace falta. Abre el ticket resuelto y usa Reabrir para continuar la misma conversación.")
    ];

    /// <summary>Busca por palabras, sin importar tildes ni mayúsculas: "facturacion" encuentra "Facturación".</summary>
    public static IEnumerable<PreguntaFrecuente> Buscar(string? texto, string? categoria)
    {
        var palabras = AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar(texto ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Todas.Where(p => (string.IsNullOrEmpty(categoria) || p.Categoria == categoria)
            && AsistenteIa.AsistenteIaKnowledgeCatalog.Normalizar($"{p.Categoria} {p.Pregunta} {p.Respuesta}") is var todo
            && Array.TrueForAll(palabras, x => todo.Contains(x, StringComparison.Ordinal)));
    }
}
