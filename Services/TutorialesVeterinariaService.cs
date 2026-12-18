using Simetric.Tutorials;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

/// <summary>Catálogo de recorridos que se abren a petición del usuario.</summary>
public sealed partial class TutorialesVeterinariaService
{
    private static readonly TutorialRegistryService numerica = new();
    private const string Encabezado = "h1, h2, h4, .page-title";
    private const string Filtros = "input[type='search'], input[placeholder*='Buscar' i], input[placeholder*='Filtrar' i]";
    private const string Tabla = "table thead, [role='table']";

    private static TutorialStep Paso(string titulo, string texto, string? selector = null) => new()
    {
        Id = titulo, Title = titulo, Description = texto,
        TargetSelector = selector is null ? null : string.Join(", ", selector.Split(',').Select(s => ".workspace-content " + s.Trim())),
        Padding = 8
    };

    private static TutorialStep PasoVista(string vista, string titulo, string texto, string selector, string? alternativo = null) => new()
    {
        Id = titulo, Title = titulo, Description = texto, ViewKey = vista,
        TargetSelector = ".workspace-content " + selector,
        FallbackTargetSelector = alternativo is null ? null : ".workspace-content " + alternativo,
        Padding = 8
    };

    private static TutorialStep PasoFormulario(string clave, string titulo, string texto, string? campo = null, string? vista = null) => new()
    {
        Id = titulo, Title = titulo, Description = texto, FormKey = clave, ViewKey = vista,
        TargetSelector = ".workspace-content [data-vet-tutorial-panel='" + clave + "']" + (campo is null ? "" : " " + campo),
        // No iluminar un panel completo si el campo requerido no está disponible.
        Padding = 8
    };

    private static TutorialDefinition Guia(string ruta, string titulo, params TutorialStep[] pasos) => new()
    {
        Id = "vet-" + ruta.Replace('/', '-'), Route = "/" + ruta, Title = titulo,
        Description = "Guía de uso de " + titulo, Steps = pasos
    };

    private static TutorialDefinition Flujo(string ruta, string titulo, string inicio, string trabajo, string cierre,
        string? selectorInicio = Filtros, string? selectorTrabajo = null) => Guia(ruta, titulo,
        Paso("Empieza aquí", inicio, selectorInicio), Paso("Cómo trabajar", trabajo, selectorTrabajo),
        Paso("Antes de terminar", cierre));

    public TutorialDefinition Obtener(string ruta)
    {
        ruta = ruta.Trim('/').ToLowerInvariant();
        if ((GuiaClinicaDetallada(ruta) ?? GuiaAdministrativaDetallada(ruta) ?? GuiaContableDetallada(ruta) ?? GuiaComplementariaDetallada(ruta)) is { } detallada)
            return detallada;
        if (ruta is "firma" or "facturacion/configuracion/firma" or "contabilidad/configuracion/firma")
            return Guia(ruta, "Firma electrónica de facturación",
                Paso("Certificado configurado", "Consulta el certificado de facturación de la empresa y su estado. No lo confundas con la firma clínica de tu perfil.", Encabezado),
                Paso("Registrar o actualizar", "Selecciona el archivo del certificado de facturación y completa su contraseña mediante el formulario autorizado."),
                Paso("Validar vigencia", "Comprueba la información y vigencia del certificado antes de utilizarlo en comprobantes electrónicos."),
                Paso("Guardar y comprobar", "Guarda la configuración y comprueba el estado mostrado. Mantén protegido el certificado y su contraseña."));
        if (ruta is "contabilidad" or "contabilidad/dashboard")
            return Guia(ruta, "Panel contable",
                Paso("Contexto contable", "Comprueba la empresa y sucursal activa antes de consultar registros.", Encabezado),
                Paso("Indicadores", "Consulta los indicadores de facturación, compras y contabilidad en el periodo presentado."),
                Paso("Módulos contables", "Abre las opciones disponibles de comprobantes, inventario, compras, cobros y pagos según tu función."),
                Paso("Revisión", "Verifica el periodo, los documentos incluidos y el contexto de los datos antes de interpretar los indicadores."));

        // Los formularios migrados de e-Fact ya poseen selectores data-tour propios.
        var equivalente = ruta switch
        {
            "facturacion/configuracion/emisor" => "/emisor",
            "facturacion/configuracion/caja" => "/mi-caja",
            "contabilidad/facturacion/documentos" => "/facturas",
            "contabilidad/administracion/identificaciones" => "/configuracion/identificaciones",
            "contabilidad/administracion/impuestos" => "/configuracion/impuestos",
            "contabilidad/administracion/retenciones" => "/configuracion/retenciones",
            "contabilidad/configuracion/puntos-emision" => "/mi-caja",
            "contabilidad/perfil" => "/perfil",
            "contabilidad/administracion/usuarios" => "/configuracion/usuarios",
            "contabilidad/facturacion/nueva" => "/facturacion/nueva",
            _ when ruta.StartsWith("contabilidad/") && ruta is not "contabilidad/dashboard" => "/" + ruta["contabilidad/".Length..],
            _ => "/" + ruta
        };
        if (ruta != "contabilidad/compras/nueva-factura" && numerica.GetByRoute(equivalente) is { } existente)
            return existente;

        // Vistas adicionales: orientación básica, sin ejecutar acciones ni presumir controles inexistentes.
        var nombre = string.Join(" ", ruta.Split('/').Last().Split('-'));
        nombre = nombre.Length > 0 ? char.ToUpperInvariant(nombre[0]) + nombre[1..] : "Vista actual";
        if (ruta.StartsWith("contabilidad/inventarios"))
            return Flujo(ruta, "Inventario · " + nombre, "Identifica la bodega, producto o sucursal con los filtros disponibles.", "Consulta existencias y movimientos; para ajustes o transferencias, comprueba producto, cantidad y bodega de origen y destino.", "Revisa los datos antes de registrar la operación o exportar el resultado.", Encabezado);
        if (ruta.StartsWith("contabilidad/compras") || ruta is "contabilidad/mis-compras" or "contabilidad/historial-compras")
            return Flujo(ruta, "Compras · " + nombre, "Localiza el proveedor o comprobante correspondiente.", "Consulta las compras, órdenes o recepciones; verifica fechas, referencias e importes en el formulario disponible.", "Comprueba el proveedor, los artículos y totales antes de confirmar cualquier operación.", Encabezado);
        if (ruta.StartsWith("contabilidad/cuentas-por-") || ruta is "contabilidad/anticipos" or "contabilidad/bancos")
            return Flujo(ruta, nombre, "Selecciona la cuenta, cliente o proveedor correspondiente y el periodo a consultar.", "Revisa los saldos y movimientos; si registras un pago o abono, selecciona la referencia y verifica el importe.", "Comprueba la cuenta, el documento y el valor antes de confirmar.", Encabezado);
        if (ruta.StartsWith("contabilidad/libros/"))
            return Flujo(ruta, nombre, "Elige el periodo contable y los filtros disponibles.", "Consulta las cuentas, asientos o resultados reflejados en la vista; revisa el origen de los movimientos cuando esté disponible.", "Verifica los saldos, fechas y contexto antes de confirmar cambios o exportar reportes.", Encabezado);
        if (ruta.StartsWith("contabilidad/activos-fijos/"))
            return Flujo(ruta, "Activos · " + nombre, "Selecciona el activo o la categoría correspondiente.", "Revisa su ficha, movimientos y valores; si la vista permite registrar movimientos, comprueba los datos del activo.", "Revisa las fechas y los importes antes de guardar o generar un reporte.", Encabezado);
        if (ruta.StartsWith("contabilidad/nomina/"))
            return Flujo(ruta, "Nómina · " + nombre, "Consulta el empleado o periodo de nómina que corresponde.", "Revisa las fichas, rubros o roles disponibles y completa los campos necesarios según tu función.", "Confirma la identidad del empleado, el periodo y los valores antes de guardar.", Encabezado);
        return Guia(ruta, nombre,
            Paso("Ubícate en la vista", "Comprueba el título, la empresa y la sucursal activa antes de trabajar.", Encabezado),
            Paso("Consulta y selecciona", "Si la vista ofrece filtros o un listado, utiliza esas herramientas para localizar el registro que necesitas. Las acciones disponibles dependen de tus permisos."),
            Paso("Revisa tus cambios", "Antes de guardar, emitir, aprobar o eliminar información, verifica los datos y el contexto. El tutorial no realiza ninguna operación por ti."));
    }
}

