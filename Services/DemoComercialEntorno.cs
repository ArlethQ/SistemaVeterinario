using HosvetKardex.Web.Data;
using Microsoft.Data.SqlClient;

namespace HosvetKardex.Web.Services;

// Immutable startup mode. Normal installation never uses the demo database.
public sealed record DemoComercialEntorno(bool Activo, Uri? Url)
{
    public static async Task<DemoComercialEntorno> ConfigurarAsync(ConfigurationManager config)
    {
        bool activo = config.GetValue<bool>("DemoComercial:Enabled");
        Uri? url = null;
        if (!string.IsNullOrWhiteSpace(config["DemoComercial:Url"]))
        {
            if (!Uri.TryCreate(config["DemoComercial:Url"], UriKind.Absolute, out url) ||
                (url.Scheme != Uri.UriSchemeHttps && !url.IsLoopback) ||
                url.AbsolutePath != "/" || !string.IsNullOrEmpty(url.Query) ||
                !string.IsNullOrEmpty(url.Fragment) || !string.IsNullOrEmpty(url.UserInfo))
                throw new InvalidOperationException("DemoComercial:Url debe ser un origen HTTPS (o localhost para pruebas).");
        }
        if (!activo) return new(false, url);

        var exclusiva = config.GetConnectionString("DemoComercialConnection");
        if (string.IsNullOrWhiteSpace(exclusiva) || url is null)
            throw new InvalidOperationException("Configura DemoComercialConnection y DemoComercial:Url; no se permite usar la conexión normal.");
        var db = new SqlConnectionStringBuilder(exclusiva);
        if (!db.InitialCatalog.Equals("VeterinariaFacturacion", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La instalación demo requiere VeterinariaFacturacion en una instancia SQL independiente (hay referencias SQL de tres partes).");
        var normal = config.GetConnectionString("VeterinariaConnection");
        if (!string.IsNullOrWhiteSpace(normal))
        {
            var otra = new SqlConnectionStringBuilder(normal);
            if (db.DataSource.Equals(otra.DataSource, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("No se permite usar el servidor SQL de producción para la demo.");
        }
        // Before any DDL, startup services, or provisioning: verify a marker created ONLY
        // by the isolated schema preparation script. Never auto-create it on startup.
        await using var con = new SqlConnection(exclusiva);
        await con.OpenAsync();
        await using var cmd = con.CreateCommand();
        cmd.CommandText = "IF OBJECT_ID(N'dbo.VT_DEMO_ENTORNO', N'U') IS NULL SELECT 0 ELSE EXEC(N'SELECT COUNT(*) FROM dbo.VT_DEMO_ENTORNO WHERE Identificador = ''EFORVETS_DEMO_V1''')";
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1)
            throw new InvalidOperationException("La base no está preparada exclusivamente para demos. Inicio bloqueado.");
        config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:VeterinariaConnection"] = exclusiva,
            ["ConnectionStrings:DefaultConnection"] = exclusiva,
            ["ConnectionStrings:NumericaBackOfficeConnection"] = exclusiva,
            ["DemoComercial:Enabled"] = "true",
            ["Sri:EnvioHabilitado"] = "false",
            ["AppBaseUrl"] = url.AbsoluteUri,
            ["FirmaClinica:DirectorioDatos"] = "",
            ["FirmaClinica:DirectorioCertificados"] = "",
            ["FirmaClinicaApi:ApiKey"] = "",
            ["FirmaInfoApi:ApiKey"] = "",
            ["FirmaInfoApi:RutaFirmasBase"] = "App_Data",
            ["Smtp:Usuario"] = "", ["Smtp:Password"] = "",
            ["EmailComprobantes:Smtp:Usuario"] = "", ["EmailComprobantes:Smtp:Password"] = ""
        });
        return new(true, url);
    }

    public string? Enlace(string ruta) => Url is null ? null : new Uri(Url, ruta).AbsoluteUri;

    public static Task<DemoAcceso?> ObtenerAccesoAsync(ISqlDataService sql, int usuario) =>
        sql.QueryFirstOrDefaultAsync<DemoAcceso>("""
            SELECT d.VenceUtc,d.Facturacion,d.Contabilidad
            FROM dbo.VT_DEMO_SOLICITUD d
            JOIN dbo.vt_usuarios u ON u.user_numero=d.IdUsuario AND u.idEmpresa=d.IdEmpresa AND u.user_estado='A'
            JOIN dbo.EMPRESA e ON e.idEmpresa=d.IdEmpresa AND e.estado=1
            WHERE d.IdUsuario=@Usuario AND d.Estado='ACTIVA' AND d.VenceUtc>SYSUTCDATETIME()
            """, new { Usuario=usuario });
}

public sealed class DemoAcceso
{
    public DateTimeOffset VenceUtc { get; set; }
    public bool Facturacion { get; set; }
    public bool Contabilidad { get; set; }

    private static readonly HashSet<string> Clinica = new(StringComparer.OrdinalIgnoreCase)
    {
        "dashboard","admision/clientes-pacientes","admision/ordenes","admision/citas","admision/triaje",
        "gestion/recordatorios","consulta/fichamedica","consulta/historial","consulta/historial/apuntes",
        "consulta/recetario","consulta/recetario/sin-orden","consulta/imprimir-fichas","programacion/clinica"
    };
    private static readonly HashSet<string> Facturas = new(StringComparer.OrdinalIgnoreCase)
    {
        "facturacion/proformas","facturacion/nueva","facturas","facturacion/productos",
        "contabilidad/arqueo-caja","contabilidad/cuentas-por-cobrar","contabilidad/cuentas-por-cobrar/estado-cuenta"
    };
    private static readonly HashSet<string> Contable = new(StringComparer.OrdinalIgnoreCase)
    {
        "contabilidad","contabilidad/clientes","contabilidad/proveedores",
        "contabilidad/reportes/documentos"
    };
    public bool Permite(string ruta) => VenceUtc > DateTimeOffset.UtcNow &&
        (Clinica.Contains(ruta) || (Facturacion && Facturas.Contains(ruta)) || (Contabilidad && Contable.Contains(ruta)));
}

// In this separate installation, typed/default HTTP clients cannot reach real third parties.
// The existing explicitly scoped internal API handler is separate and only accepts same-origin.
public sealed class DemoSinRedExternaHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden)
        { Content = new StringContent("Integración externa no disponible en la demostración.") });
}
