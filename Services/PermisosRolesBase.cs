namespace HosvetKardex.Web.Services;

/// <summary>Permisos de arranque por perfil predeterminado.</summary>
internal static class PermisosRolesBase
{
    private static readonly string[] General = ["dashboard", "gestion/recordatorios", "feedback"];
    private static readonly string[] Gestion = ["admision/clientes-pacientes", "admision/ordenes", "admision/citas"];
    private static readonly string[] Hospital = ["kardex/ordenes", "kardex/enfermeria", "kardex/signos",
        "hospitalizacion/ficha", "hospitalizacion/fichas-complementarias", "hospitalizacion/epicrisis", "hospitalizacion/calculadora-infusiones"];
    private static readonly string[] Quirofano = ["quirofano/pausa-seguridad", "quirofano/monitorizacion-anestesia",
        "quirofano/protocolo", "quirofano/recuperacion"];

    // Rutas estáticas de la aplicación, no valores de entrada ni IDs de otra empresa.
    private const string Ruta = "LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(m.url, ''))), '~/', ''), '/', ''))";
    private const string Nombre = "UPPER(RTRIM(ISNULL(r.tipuser_descripcion, '')))";
    private static string EnRutas(IEnumerable<string> rutas) =>
        Ruta + " IN (" + string.Join(", ", rutas.Distinct().Select(x => "'" + x.Replace("/", "") + "'")) + ")";

    internal static string CondicionSql { get; } = $"""
        (CASE
            WHEN r.tipuser_numero = 2 THEN CASE WHEN {EnRutas([.. General, .. Gestion, .. Hospital, .. Quirofano,
                "admision/triaje", "consulta/evoluciones", "consulta/fichamedica", "consulta/historial/apuntes",
                "consulta/recetario", "consulta/recetario/sin-orden", "consulta/autorizaciones", "consulta/imprimir-fichas",
                "consulta/historial", "seguimiento/clinico", "diagnostico/laboratorio", "diagnostico/imagenologia",
                "diagnostico/bandeja"])} THEN 1 ELSE 0 END
            WHEN r.tipuser_numero = 11 OR {Nombre} LIKE '%AUXILIAR%' OR {Nombre} LIKE '%ENFERMER%'
                THEN CASE WHEN {EnRutas([.. General, .. Hospital, "admision/triaje", "quirofano/pausa-seguridad",
                    "quirofano/monitorizacion-anestesia", "quirofano/recuperacion"])} THEN 1 ELSE 0 END
            WHEN r.tipuser_numero = 12 OR {Nombre} LIKE '%RECEP%'
                THEN CASE WHEN {EnRutas([.. General, .. Gestion])} THEN 1 ELSE 0 END
            WHEN r.tipuser_numero = 4 OR {Nombre} LIKE '%CAJER%' OR {Nombre} = 'CAJA'
                THEN CASE WHEN {EnRutas([.. General, .. Gestion, "facturacion/proformas", "facturacion/nueva",
                    "facturas", "contabilidad/cuentas-por-cobrar", "contabilidad/cuentas-por-cobrar/estado-cuenta"])}
                    THEN 1 ELSE 0 END
            WHEN r.tipuser_numero = 14 OR {Nombre} LIKE '%CONTADOR%'
                THEN CASE WHEN ({Ruta} = 'dashboard'
                    OR {Ruta} = 'feedback'
                    OR {Ruta} LIKE 'facturacion%'
                    OR {Ruta} = 'facturas'
                    OR {Ruta} LIKE 'compras%'
                    OR {Ruta} LIKE 'contabilidad%')
                    THEN 1 ELSE 0 END
            WHEN r.tipuser_numero = 15 OR {Nombre} LIKE '%PELUQUER%' OR {Nombre} LIKE '%GROOM%'
                THEN CASE WHEN {EnRutas([.. General, "admision/clientes-pacientes", "peluqueria", "peluqueria/citas", "peluqueria/ordenes"])}
                    THEN 1 ELSE 0 END
            ELSE 0
        END = 1)
        """;
}
