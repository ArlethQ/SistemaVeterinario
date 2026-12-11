using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public sealed class PermisosNavegacion(int rol, IEnumerable<MenuItemModel> menus, bool esEnfermeria = false)
{
    public IReadOnlyList<MenuItemModel> Menus { get; } = menus.ToList();
    private readonly HashSet<string> _rutas = menus.Select(m => Normalizar(m.Url ?? "")).ToHashSet();

    public bool Permite(string ruta)
    {
        if (rol <= 0) return false;
        var clave = Normalizar(ruta);
        if (clave == "admision/triaje") return rol is 1 or 2 || esEnfermeria;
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
        ("seleccionar-contexto" or "superadministracion" or "administracion/superadministradores" or "administracion/empresas" or "administracion/usuarios" or "administracion/roles" or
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
