namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private async Task<List<int>> ObtenerCodClientesFacturacionTutorAsync(AlcanceMovil a)
    {
        string cedula = await db.ExecuteScalarAsync<string?>(
            """
            SELECT TOP (1) RTRIM(ISNULL(pa_cedula, ''))
            FROM dbo.vt_clientes
            WHERE pa_codigo = @PaCodigo AND idEmpresa = @IdEmpresa;
            """,
            new { a.PaCodigo, a.IdEmpresa }) ?? string.Empty;

        var ids = (await db.QueryAsync<int>(
            """
            SELECT DISTINCT cl.CODCLIENTE
            FROM dbo.CLIENTES cl
            WHERE cl.IDEMPRESA = @IdEmpresa
              AND (
                    cl.CODCLIENTE = @PaCodigo
                    OR (NULLIF(LTRIM(RTRIM(@Cedula)), '') IS NOT NULL
                        AND LTRIM(RTRIM(ISNULL(cl.NUMEROIDENTIFICACION, ''))) = LTRIM(RTRIM(@Cedula)))
                  );
            """,
            new { a.IdEmpresa, a.PaCodigo, Cedula = cedula })).ToList();

        if (!ids.Contains(a.PaCodigo))
            ids.Add(a.PaCodigo);

        return ids;
    }

    public async Task<(List<Dictionary<string, object?>> Facturas, List<Dictionary<string, object?>> NotasCredito)>
        ObtenerComprobantesMovilAsync(AlcanceMovil a)
    {
        var codigosCliente = await ObtenerCodClientesFacturacionTutorAsync(a);
        if (codigosCliente.Count == 0)
            return ([], []);

        var facturas = await FilasMovilAsync(
            """
            SELECT TOP (80)
                f.CODFACTURA AS id,
                CONCAT(
                    CASE WHEN LEN(RTRIM(ISNULL(f.SERIE, ''))) = 6
                         THEN CONCAT(SUBSTRING(RTRIM(f.SERIE), 1, 3), '-', SUBSTRING(RTRIM(f.SERIE), 4, 3))
                         ELSE RTRIM(ISNULL(f.SERIE, '001-001')) END,
                    '-',
                    RIGHT('000000000' + RTRIM(ISNULL(CAST(f.NUMFACTURA AS VARCHAR(20)), '0')), 9)
                ) AS numero,
                ISNULL(CONVERT(varchar(10), f.FCHAUTORIZACION, 23), '') AS fecha,
                CAST(ISNULL(f.SUBTOTAL, 0) AS decimal(18,2)) AS subtotal,
                CAST(ISNULL(f.IVA, 0) AS decimal(18,2)) AS iva,
                CAST(ISNULL(f.VALORTOTAL, 0) AS decimal(18,2)) AS total,
                CAST(ISNULL(f.AUTORIZADO, 0) AS bit) AS autorizado,
                CAST(ISNULL(f.ESTADO, 1) AS bit) AS activa,
                RTRIM(ISNULL(f.ESTADOENVIOSRI, '')) AS estadoSri,
                RTRIM(ISNULL(f.ESTADOPAGO, '')) AS estadoPago,
                RTRIM(ISNULL(f.CODCLAVE, '')) AS claveAcceso
            FROM dbo.FACTURA f
            WHERE f.IDEMPRESA = @IdEmpresa
              AND f.CODCLIENTES IN @Codigos
            ORDER BY f.CODFACTURA DESC;
            """,
            new { a.IdEmpresa, Codigos = codigosCliente });

        var notasCredito = await FilasMovilAsync(
            """
            SELECT TOP (80)
                nc.sec AS id,
                CONCAT(
                    CASE WHEN LEN(RTRIM(ISNULL(nc.serie, ''))) = 6
                         THEN CONCAT(SUBSTRING(RTRIM(nc.serie), 1, 3), '-', SUBSTRING(RTRIM(nc.serie), 4, 3))
                         ELSE RTRIM(ISNULL(nc.serie, '001-001')) END,
                    '-',
                    RIGHT('000000000' + RTRIM(ISNULL(CAST(nc.numNotaCredito AS VARCHAR(20)), '0')), 9)
                ) AS numero,
                ISNULL(CONVERT(varchar(10), nc.fchAutorizacion, 23), '') AS fecha,
                CAST(ISNULL(nc.subtotal, 0) AS decimal(18,2)) AS subtotal,
                CAST(ISNULL(nc.iva, 0) AS decimal(18,2)) AS iva,
                CAST(ISNULL(nc.valorTotal, 0) AS decimal(18,2)) AS total,
                CAST(ISNULL(nc.autorizado, 0) AS bit) AS autorizado,
                CAST(ISNULL(nc.estado, 1) AS bit) AS activa,
                RTRIM(ISNULL(nc.motivo, '')) AS motivo,
                RTRIM(ISNULL(nc.numDocModificado, '')) AS docModificado,
                RTRIM(ISNULL(nc.codClave, '')) AS claveAcceso
            FROM dbo.NOTASCREDITO nc
            WHERE nc.idEmpresa = @IdEmpresa
              AND nc.codClientes IN @Codigos
            ORDER BY nc.sec DESC;
            """,
            new { a.IdEmpresa, Codigos = codigosCliente });

        return (facturas, notasCredito);
    }

    public async Task<(int Id, int IdUsuario, string Numero)?> ObtenerFacturaAutorizadaMovilAsync(AlcanceMovil a, int codFactura)
    {
        if (codFactura <= 0) return null;
        var codigosCliente = await ObtenerCodClientesFacturacionTutorAsync(a);
        var fila = await db.QueryFirstOrDefaultAsync<(int Id, int IdUsuario, string Numero)?>(
            """
            SELECT TOP (1)
                f.CODFACTURA AS Id,
                ISNULL(f.IDUSUARIO, 1) AS IdUsuario,
                CONCAT(RTRIM(ISNULL(f.SERIE, '')), '-', RTRIM(ISNULL(CAST(f.NUMFACTURA AS VARCHAR(20)), ''))) AS Numero
            FROM dbo.FACTURA f
            WHERE f.CODFACTURA = @CodFactura
              AND f.IDEMPRESA = @IdEmpresa
              AND f.CODCLIENTES IN @Codigos;
            """,
            new { CodFactura = codFactura, a.IdEmpresa, Codigos = codigosCliente });
        return fila;
    }

    public async Task<(int Id, int IdUsuario, string Numero)?> ObtenerNotaCreditoAutorizadaMovilAsync(AlcanceMovil a, int sec)
    {
        if (sec <= 0) return null;
        var codigosCliente = await ObtenerCodClientesFacturacionTutorAsync(a);
        var fila = await db.QueryFirstOrDefaultAsync<(int Id, int IdUsuario, string Numero)?>(
            """
            SELECT TOP (1)
                nc.sec AS Id,
                ISNULL(nc.usuario, 1) AS IdUsuario,
                CONCAT(RTRIM(ISNULL(nc.serie, '')), '-', RTRIM(ISNULL(CAST(nc.numNotaCredito AS VARCHAR(20)), ''))) AS Numero
            FROM dbo.NOTASCREDITO nc
            WHERE nc.sec = @Sec
              AND nc.idEmpresa = @IdEmpresa
              AND nc.codClientes IN @Codigos;
            """,
            new { Sec = sec, a.IdEmpresa, Codigos = codigosCliente });
        return fila;
    }

    public string? ResolverRutaPdfComprobante(string? pdfUrl, int idDocumento = 0)
    {
        if (string.IsNullOrWhiteSpace(pdfUrl)) return null;
        string limpia = pdfUrl.Split('?')[0].Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(limpia)) return null;

        string raizPrivada = AlmacenClinicoPrivado.Raiz(env);
        string candidatoPrivado = Path.Combine(raizPrivada, limpia);
        if (File.Exists(candidatoPrivado)) return candidatoPrivado;

        if (idDocumento > 0)
        {
            string nombreArchivo = Path.GetFileName(limpia);
            string candidatoFact = Path.Combine(raizPrivada, "FacturasGeneradas", idDocumento.ToString(), nombreArchivo);
            if (File.Exists(candidatoFact)) return candidatoFact;
        }

        if (!string.IsNullOrWhiteSpace(env.WebRootPath))
        {
            string candidatoWeb = Path.Combine(env.WebRootPath, limpia);
            if (File.Exists(candidatoWeb)) return candidatoWeb;
        }

        return null;
    }
}
