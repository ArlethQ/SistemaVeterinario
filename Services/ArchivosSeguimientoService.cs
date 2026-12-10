using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

public sealed class ArchivosSeguimientoService(ISqlDataService db, SessionStateService sesion)
{
    public const int Limite = 8 * 1024 * 1024;
    private const string EmpresaOrden = """
        SELECT DISTINCT l.idEmpresa FROM dbo.vt_ordenAtencion o
        JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
        JOIN dbo.vt_usuarioContexto u ON u.idEmpresa = l.idEmpresa
        WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
          AND (@Orden = 0 OR o.ordenAten_id = @Orden) AND o.ordenAten_nhcl = @Nhcl
        """;

    public async Task<List<ArchivoSeguimiento>> ListarAsync(int orden, int nhcl)
    {
        if (!sesion.IsAuthenticated || orden < 0 || nhcl <= 0) return [];
        return (await db.QueryAsync<ArchivoSeguimiento>($"""
            SELECT a.Id, a.IdOrden, a.IdEvolucion, a.Origen, a.Seguimiento, a.Estado, a.Momento, a.Observacion,
                   a.Nombre, a.Mime, a.FechaUtc, RTRIM(u.user_nombre) AS Autor
            FROM dbo.vt_archivoSeguimientoClinico a
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = a.IdUsuario
            WHERE a.Nhcl = @Nhcl AND a.IdEmpresa = ({EmpresaOrden})
            ORDER BY a.FechaUtc DESC, a.Id DESC
            """, new { Orden = orden, Nhcl = nhcl, Usuario = sesion.IdUser })).ToList();
    }

    public async Task<bool> GuardarAsync(int orden, int nhcl, int? cirugia, int? evolucion, string origen,
        string? seguimiento, string? estado, string? momento, string observacion, string nombre, byte[] datos)
    {
        if (!sesion.IsAuthenticated || orden <= 0 || datos.Length is 0 or > Limite || nombre.Length is 0 or > 255 ||
            seguimiento?.Length > 120 || observacion.Length > 500) return false;
        var mime = DetectarMime(nombre, datos);
        if (mime is null) return false;

        return await db.ExecuteAsync($"""
            INSERT INTO dbo.vt_archivoSeguimientoClinico
                (IdEmpresa, Nhcl, IdOrden, IdCirugia, IdEvolucion, IdUsuario, Origen, Seguimiento, Estado,
                 Momento, Observacion, Nombre, Mime, Contenido)
            SELECT empresa.Id, @Nhcl, @Orden, @Cirugia, @Evolucion, @Usuario, @Origen, @Seguimiento, @Estado,
                   @Momento, @Observacion, @Nombre, @Mime, @Datos
            FROM (SELECT ({EmpresaOrden}) AS Id) empresa WHERE empresa.Id IS NOT NULL
              AND (@Evolucion IS NULL OR EXISTS (SELECT 1 FROM dbo.vt_EvolucionMedico e
                   WHERE e.idEvolucion = @Evolucion AND e.idOrden = @Orden AND e.nhcl = @Nhcl
                     AND ISNULL(e.estadoEvolucion, 'A') = 'A'))
            """, new { Orden = orden, Nhcl = nhcl, Cirugia = cirugia, Evolucion = evolucion, Usuario = sesion.IdUser,
                Origen = origen, Seguimiento = seguimiento, Estado = estado, Momento = momento,
                Observacion = observacion, Nombre = nombre, Mime = mime, Datos = datos }) == 1;
    }

    public Task<byte[]?> LeerAsync(int orden, int nhcl, int id) =>
        !sesion.IsAuthenticated ? Task.FromResult<byte[]?>(null) : db.QueryFirstOrDefaultAsync<byte[]>($"""
            SELECT a.Contenido FROM dbo.vt_archivoSeguimientoClinico a
            WHERE a.Id = @Id AND a.Nhcl = @Nhcl AND a.IdEmpresa = ({EmpresaOrden})
            """, new { Id = id, Orden = orden, Nhcl = nhcl, Usuario = sesion.IdUser });

    private static string? DetectarMime(string nombre, ReadOnlySpan<byte> datos) => Path.GetExtension(nombre).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" when datos.StartsWith(new byte[] { 255, 216, 255 }) => "image/jpeg",
        ".png" when datos.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) => "image/png",
        ".webp" when datos.Length >= 12 && datos.StartsWith("RIFF"u8) && datos[8..].StartsWith("WEBP"u8) => "image/webp",
        ".pdf" when datos.StartsWith("%PDF-"u8) => "application/pdf",
        ".docx" or ".xlsx" when datos.StartsWith(new byte[] { 80, 75, 3, 4 }) => "application/octet-stream",
        _ => null
    };
}

public sealed record ArchivoSeguimiento
{
    public int Id { get; init; }
    public int IdOrden { get; init; }
    public int? IdEvolucion { get; init; }
    public string Origen { get; init; } = "";
    public string? Seguimiento { get; init; }
    public string? Estado { get; init; }
    public string? Momento { get; init; }
    public string Observacion { get; init; } = "";
    public string Nombre { get; init; } = "";
    public string Mime { get; init; } = "";
    public DateTime FechaUtc { get; init; }
    public string? Autor { get; init; }
    public bool EsImagen => Mime.StartsWith("image/", StringComparison.Ordinal);
}
