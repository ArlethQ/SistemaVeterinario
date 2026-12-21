using HosvetKardex.Web.Data;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services;

public sealed class FoliosEmpresaService(ISqlDataService db, SessionStateService session, ILogger<FoliosEmpresaService> logger)
{
    private readonly object _lock = new();
    private readonly List<Solicitud> _pendientes = [];
    private bool _procesando;

    private sealed record Solicitud(string Entidad, int Id, int Usuario, int Empresa, TaskCompletionSource<long?> Resultado);
    private sealed class Fila { public int Id { get; set; } public long Folio { get; set; } }
    private sealed class CodigoProducto { public string Id { get; set; } = ""; public string Codigo { get; set; } = ""; }

    public Task<long?> ObtenerAsync(string entidad, int? id)
    {
        if (id is not > 0 || !session.IsAuthenticated) return Task.FromResult<long?>(null);
        if (session.EmpresaId is not int empresa) return Task.FromResult<long?>(null);

        var resultado = new TaskCompletionSource<long?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            _pendientes.Add(new(entidad, id.Value, session.IdUser, empresa, resultado));
            if (!_procesando)
            {
                _procesando = true;
                _ = ProcesarAsync();
            }
        }
        return resultado.Task;
    }

    public async Task<string> MostrarAsync(string entidad, int? id) =>
        (await ObtenerAsync(entidad, id))?.ToString() ?? "—";

    public async Task<Func<string, string>> CodigosProductosAsync(IEnumerable<string> identificadores)
    {
        var resultado = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!session.IsAuthenticated || session.EmpresaId is not > 0) return _ => "—";
        var usuario = session.IdUser;
        var empresa = session.EmpresaId.Value;
        foreach (var ids in identificadores.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Chunk(500))
        {
            var filas = await db.QueryAsync<CodigoProducto>($"""
                SELECT CONVERT(varchar(50), CODIGO) Id, RTRIM(CODIGO_PRINCIPAL) Codigo
                FROM dbo.PRODUCTO WHERE idEmpresa=@Empresa
                  AND @Empresa IN ({AlcanceEmpresaClinica.Empresa})
                  AND (CONVERT(varchar(50), CODIGO) IN @Ids OR RTRIM(CODIGO_PRINCIPAL) IN @Ids)
                  AND NULLIF(RTRIM(CODIGO_PRINCIPAL),'') IS NOT NULL
                """, new { Ids = ids, Empresa = empresa, UsuarioEmpresa = usuario });
            foreach (var fila in filas) { resultado[fila.Id] = fila.Codigo; resultado.TryAdd(fila.Codigo, fila.Codigo); }
        }
        return id => !string.IsNullOrWhiteSpace(id) && session.IdUser == usuario && session.EmpresaId == empresa && resultado.TryGetValue(id, out var codigo) ? codigo : "—";
    }

    // Audit text is stored with internal references for workflow and security checks.
    // Translate those references only in the copies shown or exported to the company.
    public async Task<string> MostrarDetalleAuditoriaAsync(string detalle)
    {
        if (string.IsNullOrWhiteSpace(detalle)) return detalle;
        var coincidencias = Regex.Matches(detalle,
            @"(?<tipo>NHCL|Orden(?: de atenci[óo]n)?|Cita|Propietario|Autorizaci[óo]n|Evoluci[óo]n(?: m[ée]dica)?|Receta externa(?: guardada)?)(?<sep>\s*(?:#|=)\s*|\s+)(?<id>\d+)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (coincidencias.Count == 0) return detalle;

        var numeros = await Task.WhenAll(coincidencias.Cast<Match>().Select(async m =>
        {
            var tipo = m.Groups["tipo"].Value.ToUpperInvariant();
            string? entidad = tipo.StartsWith("ORDEN") ? "ORDEN" : tipo.StartsWith("CITA") ? "CITA" :
                tipo.StartsWith("EVOLUCI") ? "EVOLUCION" : tipo.StartsWith("AUTORIZACI") ? "AUTORIZACION" :
                tipo.StartsWith("RECETA EXTERNA") ? "RECETA" : tipo == "NHCL" ? "NHCL" :
                tipo == "PROPIETARIO" ? "CLIENTE" : null;
            return entidad is not null && int.TryParse(m.Groups["id"].Value, out var id)
                ? await MostrarAsync(entidad, id) : "—";
        }));
        var resultado = new System.Text.StringBuilder(detalle);
        for (var i = coincidencias.Count - 1; i >= 0; i--)
        {
            var grupo = coincidencias[i].Groups["id"];
            resultado.Remove(grupo.Index, grupo.Length).Insert(grupo.Index, numeros[i]);
        }
        return resultado.ToString();
    }

    public async Task<int> ResolverIdAsync(string entidad, long folio)
    {
        if (folio <= 0 || !session.IsAuthenticated) return 0;
        if (session.EmpresaId is not int empresa) return 0;
        var e = FoliosEmpresaSchema.Entidades.Single(x => x.Nombre == entidad);
        var usuario = session.IdUser;
        var sql = entidad == "ORDEN"
            ? $"""
                SELECT TOP (1) [ordenAten_id] FROM dbo.[vt_ordenAtencion]
                WHERE [ordenAten_folioEmpresa]=@Folio AND [idEmpresa]=@Empresa
                  AND @Empresa IN ({AlcanceEmpresaClinica.Empresa})
                ORDER BY CASE WHEN ordenAten_idlocalidad=@Localidad THEN 0 ELSE 1 END, ordenAten_id DESC
                """
            : $"""
                SELECT [{e.Id}] FROM dbo.[{e.Tabla}]
                WHERE [{e.Folio}]=@Folio AND [{e.Empresa}]=@Empresa
                  AND @Empresa IN ({AlcanceEmpresaClinica.Empresa})
                """;
        var id = await db.ExecuteScalarAsync<int>(sql, new { Folio = folio, Empresa = empresa, Localidad = session.Localidad, UsuarioEmpresa = usuario });
        return session.IdUser == usuario && session.EmpresaId == empresa ? id : 0;
    }

    private async Task ProcesarAsync()
    {
        // Group the numbers requested during a render into one query per entity.
        while (true)
        {
            await Task.Delay(10);
            Solicitud[] lote;
            lock (_lock)
            {
                if (_pendientes.Count == 0) { _procesando = false; return; }
                lote = _pendientes.ToArray();
                _pendientes.Clear();
            }
            foreach (var grupo in lote.GroupBy(x => (x.Entidad, x.Usuario, x.Empresa)))
            {
                try
                {
                    var e = FoliosEmpresaSchema.Entidades.Single(x => x.Nombre == grupo.Key.Entidad);
                    var folios = new Dictionary<int, long>();
                    foreach (var ids in grupo.Select(x => x.Id).Distinct().Chunk(500))
                    {
                        var filas = await db.QueryAsync<Fila>($"""
                            SELECT [{e.Id}] Id,[{e.Folio}] Folio FROM dbo.[{e.Tabla}]
                            WHERE [{e.Id}] IN @Ids AND [{e.Empresa}]=@Empresa AND [{e.Folio}] IS NOT NULL
                              AND @Empresa IN ({AlcanceEmpresaClinica.Empresa})
                            """, new { Ids = ids, grupo.Key.Empresa, UsuarioEmpresa = grupo.Key.Usuario });
                        foreach (var fila in filas) folios[fila.Id] = fila.Folio;
                    }
                    foreach (var item in grupo)
                        item.Resultado.TrySetResult(session.IdUser == item.Usuario && session.EmpresaId == item.Empresa &&
                            folios.TryGetValue(item.Id, out var folio) ? folio : null);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "No se pudieron consultar los folios de {Entidad}.", grupo.Key.Entidad);
                    foreach (var item in grupo) item.Resultado.TrySetResult(null);
                }
            }
        }
    }
}
