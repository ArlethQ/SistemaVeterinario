using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public sealed class PermisosNavegacion(int rol, IEnumerable<MenuItemModel> menus, bool esEnfermeria = false, CompraSuscripcion? suscripcion = null, DemoAcceso? accesoDemo = null, LicenciaEfectivaEmpresa? licencia = null)
{
    public IReadOnlyList<MenuItemModel> Menus { get; } = menus.ToList();
    public LicenciaEfectivaEmpresa? Licencia => licencia;
    private readonly HashSet<string> _rutas = ExpandirRutas(menus.Select(m => Normalizar(m.Url ?? ""))
        .Concat(rol == 2 ? ["admision/citas"] : [])
        .Concat(esEnfermeria ? ["admision/triaje"] : []), rol);

    private static readonly IReadOnlyDictionary<string, string[]> DependenciasPorVista = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["kardex/ordenes"] = [
            "consulta/fichamedica", "consulta/evoluciones", "hospitalizacion/ficha", "kardex/enfermeria", "kardex/signos",
            "diagnostico/laboratorio", "diagnostico/imagenologia", "diagnostico/bandeja", "programacion/clinica",
            "quirofano/pausa-seguridad", "quirofano/monitorizacion-anestesia", "quirofano/protocolo", "quirofano/recuperacion",
            "consulta/recetario", "consulta/autorizaciones"
        ],
        ["admision/ordenes"] = ["admision/clientes-pacientes", "admision/citas", "admision/triaje"],
        ["admision/citas"] = ["admision/ordenes", "programacion/clinica"],
        ["admision/clientes-pacientes"] = ["admision/ordenes", "admision/citas"],
        ["consulta/fichamedica"] = ["consulta/recetario", "consulta/evoluciones", "diagnostico/laboratorio", "diagnostico/imagenologia"],
        ["consulta/evoluciones"] = ["consulta/recetario", "diagnostico/laboratorio", "diagnostico/imagenologia", "farmacia"],
        ["hospitalizacion/ficha"] = ["quirofano/protocolo", "hospitalizacion/calculadora-infusiones"],
        ["hospitalizacion/calculadora-infusiones"] = ["hospitalizacion/ficha"],
        ["kardex/signos"] = ["kardex/enfermeria"],
        ["quirofano/pausa-seguridad"] = ["quirofano/monitorizacion-anestesia", "quirofano/protocolo", "quirofano/recuperacion"],
        ["quirofano/protocolo"] = ["quirofano/pausa-seguridad", "quirofano/recuperacion"],
        ["quirofano/recuperacion"] = ["hospitalizacion/ficha", "kardex/enfermeria"],
        ["consulta/historial"] = ["consulta/imprimir-fichas", "admision/clientes-pacientes", "consulta/fichamedica"],
        ["consulta/recetario"] = ["consulta/recetario/sin-orden"],
        ["contabilidad/libros/asientos"] = [
            "contabilidad/libros/configuracion-asientos",
            "contabilidad/libros/asientos-pendientes",
            "contabilidad/nomina/empleados",
            "contabilidad/nomina/rubros-anticipos",
            "contabilidad/nomina/roles",
            "contabilidad/arqueo-caja"
        ],
        ["contabilidad/cuentas-por-cobrar"] = ["contabilidad/arqueo-caja"],
        ["petshop"] = ["petshop/pedidos", "petshop/catalogo", "petshop/configuracion"],
        ["peluqueria"] = ["peluqueria/citas", "peluqueria/ordenes"]
    };

    /// <summary>Lo que cada vista incluye solo para el rol Médico (2). Recepción también usa la bandeja, pero no hace epicrisis.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> DependenciasMedico = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["kardex/ordenes"] = ["hospitalizacion/epicrisis"]
    };

    public sealed record DependenciaVista(string VistaPrincipal, IReadOnlyList<string> VistasIncluidas);

    public static HashSet<int> ExpandirSeleccion(IEnumerable<int> seleccion, IEnumerable<MenuItemModel> menus, int rol)
    {
        var lista = menus.ToList();
        var ids = seleccion.ToHashSet();
        var rutas = ExpandirRutas(lista.Where(m => ids.Contains(m.Id)).Select(m => Normalizar(m.Url ?? "")), rol);
        return lista.Where(m => ids.Contains(m.Id) || rutas.Contains(Normalizar(m.Url ?? "")))
            .Select(m => m.Id).ToHashSet();
    }

    public static IReadOnlyList<DependenciaVista> ObtenerDependenciasSeleccionadas(
        IEnumerable<MenuItemModel> menus, IEnumerable<int> seleccion, int rol)
    {
        var lista = menus.ToList();
        var ids = seleccion.ToHashSet();
        var rutasSeleccionadas = lista.Where(m => ids.Contains(m.Id)).Select(m => Normalizar(m.Url ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resultado = new List<DependenciaVista>();
        foreach (var principal in lista.Where(m => ids.Contains(m.Id)))
        {
            var rutas = ExpandirRutas([Normalizar(principal.Url ?? "")], rol);
            rutas.Remove(Normalizar(principal.Url ?? ""));
            var incluidas = rutas.Where(r => !rutasSeleccionadas.Contains(r))
                .Select(r => lista.FirstOrDefault(m => Normalizar(m.Url ?? "") == r)?.Descripcion ?? NombreVista(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x)
                .ToList();
            if (incluidas.Count > 0) resultado.Add(new(principal.Descripcion, incluidas));
        }
        return resultado;
    }

    private static string NombreVista(string ruta) => ruta switch
    {
        "consulta/recetario/sin-orden" => "Recetas sin orden",
        "diagnostico/imagenologia" => "Rayos X y ecografía",
        "hospitalizacion/calculadora-infusiones" => "Calculadora de infusiones",
        "kardex/enfermeria" => "Kardex de enfermería",
        "farmacia" => "Farmacia y despacho",
        "petshop/pedidos" => "Pedidos Petshop",
        "petshop/catalogo" => "Catálogo de productos",
        "petshop/configuracion" => "Configuración de tienda",
        "peluqueria/citas" => "Agenda de peluquería",
        "peluqueria/ordenes" => "Órdenes de peluquería",
        "feedback" => "Feedback",
        "soporte" => "Soporte técnico",
        _ => ruta
    };

    private static HashSet<string> ExpandirRutas(IEnumerable<string> rutasIniciales, int rol)
    {
        var rutas = new HashSet<string>(rutasIniciales.Where(r => !string.IsNullOrWhiteSpace(r)), StringComparer.OrdinalIgnoreCase);
        var pendientes = new Queue<string>(rutas);
        while (pendientes.TryDequeue(out var ruta))
        {
            var dependencias = DependenciasPorVista.GetValueOrDefault(ruta, [])
                .Concat(rol == 2 ? DependenciasMedico.GetValueOrDefault(ruta, []) : []);
            foreach (var dependencia in dependencias.Select(Normalizar))
                if (rutas.Add(dependencia)) pendientes.Enqueue(dependencia);
        }
        return rutas;
    }

    public PermisosNavegacion ConSuscripcion(CompraSuscripcion compra) => new(rol, Menus, esEnfermeria, compra, accesoDemo, licencia);
    public PermisosNavegacion ConLicencia(LicenciaEfectivaEmpresa licenciaEfectiva) => new(rol, Menus, esEnfermeria, licenciaEfectiva.SuscripcionComercial ?? suscripcion, accesoDemo, licenciaEfectiva);
    public PermisosNavegacion ConDemo(DemoAcceso acceso) => new(rol, Menus, esEnfermeria, suscripcion, acceso, licencia);

    public bool PermitePorLicencia(string ruta)
    {
        var clave = Normalizar(ruta);
        if (licencia is not null) return AccesoPlanVeterinaria.Permite(licencia, clave);
        if (suscripcion is not null) return AccesoPlanVeterinaria.Permite(suscripcion, clave);
        return true;
    }

    public bool Permite(string ruta)
    {
        if (rol <= 0) return false;
        var clave = Normalizar(ruta);
        if (accesoDemo is not null && !accesoDemo.Permite(clave)) return false;
        if (!PermitePorLicencia(clave)) return false;
        if (clave == "admision/triaje" && (rol is 1 or 2 || esEnfermeria)) return true;
        if (rol == 1 || (rol == 2 && clave == "admision/citas")) return true;
        if (!EsVistaAsignable(clave)) return false;

        if (clave == "contabilidad/compras")
            return _rutas.Contains("contabilidad/mis-compras") ||
                _rutas.Contains("contabilidad/compras/nueva-factura") ||
                _rutas.Contains("contabilidad/compras/importar-xml") ||
                _rutas.Contains("contabilidad/facturacion/retenciones-generadas");

        return clave is "dashboard" or "farmacia" or "mi-perfil" or "gestion/recordatorios" || _rutas.Contains(clave) ||
            (clave == "contabilidad/saldo-documentos" && _rutas.Contains("contabilidad/compra-documentos"));
    }

    public static bool EsVistaAsignable(string ruta) => Normalizar(ruta) is not
        ("seleccionar-contexto" or "superadministracion" or "administracion/superadministradores" or "administracion/usuarios-eforpets" or "administracion/consumo-ia" or "administracion/feedback" or "administracion/soporte" or "soporte" or "administracion/empresas" or "administracion/usuarios" or "administracion/roles" or
         "administracion/roles-permisos" or "administracion/bitacora" or "administracion/catalogos-operativos" or "facturacion/productos");

    public static string Normalizar(string ruta)
    {
        if (Uri.TryCreate(ruta, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            ruta = uri.AbsolutePath;

        var clave = ruta.Split('?', '#')[0].Trim().Replace('\\', '/').TrimStart('~').Trim('/').ToLowerInvariant();
        return clave switch
        {
            "programacion/salas-quirofano" => "programacion/consultorios",
            "hospitalizacion/ficha-actualizada" => "hospitalizacion/ficha",
            "contabilidad/dashboard" => "contabilidad",
            "contabilidad/inventarios/kardex" => "contabilidad/inventarios",
            "contabilidad/compras/ordenes/nueva" => "contabilidad/compras/ordenes",
            "contabilidad/compras/recepciones/nueva" => "contabilidad/compras/recepciones",
            "consulta/fichamedica/paciente" => "consulta/fichamedica",
            "consulta/curvacrecimiento" => "consulta/historial",
            _ => clave
        };
    }
}
