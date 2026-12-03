using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IInventarioService
{
    Task<List<FarmacoStockDto>> BuscarMedicamentosConStockAsync(string filtro, int idLocalidad, string apostrofe = "HV", int idOrdenIncluyeReserva = 0);
    Task<List<FarmacoStockDto>> BuscarProductosFichaAsync(string filtro, int idLocalidad, int idOrden = 0);
    Task<Dictionary<int, (decimal Disponible, decimal ReservadoEnOrden, string Unidad)>> ObtenerStockDisponibleProductosOrdenAsync(IEnumerable<int> codigos, int idLocalidad, int idOrden);
    Task<decimal> ObtenerStockReservadoLocalAsync(string codigoProd, string bodega);
    Task<int> GuardarReservaStockAsync(string idProd, int idUser, decimal cantidad, int localidad, string bodega, int orden, int nhcl, int idReserva, string origenReserva = "QUI", int? idRegistroAne = null, int? hoja = null);
    Task<int> EliminarReservaStockAsync(string idProd, int orden, int idReserva, string origenReserva = "QUI");
    void InvalidarCacheCatalogo();
}

public class InventarioService : IInventarioService
{
    private readonly ISqlDataService _sql;
    private readonly ILogger<InventarioService> _logger;
    private readonly IEFactCatalogService _eFactCatalog;
    private readonly SessionStateService _session;

    internal const string SedeAutorizada = """
        SELECT l.loc_id, l.idEmpresa, l.idSucursal
        FROM dbo.vt_localidades l
        JOIN dbo.vt_usuarios u ON u.user_numero = @UsuarioEmpresa AND u.user_estado = 'A'
        WHERE l.loc_id = @IdLocalidad AND l.idSucursal IS NOT NULL AND l.idEmpresa IS NOT NULL
          AND ISNULL(l.loc_estado, 'A') = 'A' AND
        """ + " " + AuthService.AlcanceLocalidadUsuario;

    internal const string CatalogoSede = """
        SELECT p.* FROM dbo.PRODUCTO p CROSS JOIN SedeAutorizada sede
        WHERE p.IDEMPRESA = sede.idEmpresa
           OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (
               SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = sede.idEmpresa
           ))
        """;
    private static readonly SemaphoreSlim _catalogoLock = new(1, 1);
    private static List<CatalogoOperativoDto>? _catalogoEFactCache;
    private static DateTime _catalogoEFactExpira = DateTime.MinValue;

    public InventarioService(ISqlDataService sql, ILogger<InventarioService> logger, IEFactCatalogService eFactCatalog, SessionStateService session)
    {
        _sql = sql;
        _logger = logger;
        _eFactCatalog = eFactCatalog;
        _session = session;
    }

    public async Task<List<FarmacoStockDto>> BuscarMedicamentosConStockAsync(string filtro, int idLocalidad, string apostrofe = "HV", int idOrdenIncluyeReserva = 0)
    {
        var resultados = new List<FarmacoStockDto>();
        if (!_session.IsAuthenticated || idLocalidad <= 0) return [];
        int sedeId = idLocalidad;
        string terminoNorm = NormalizarTexto(filtro?.Trim() ?? string.Empty);

        try
        {
            const string sql = $@"
                DECLARE @EsHosp BIT = CASE
                    WHEN @IdOrden > 0 AND (
                        EXISTS (SELECT 1 FROM dbo.vt_fichamedica WHERE med_orden = @IdOrden AND ISNULL(med_requiereHospitalizacion, 0) = 1)
                        OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden AND ISNULL(estado, 'A') = 'A')
                    ) THEN 1 ELSE 0 END;

                ;WITH SedeAutorizada AS ({SedeAutorizada}), CatalogoSede AS ({CatalogoSede}), ReservasOrden AS (
                    SELECT CodProd, SUM(Cant) AS Reservado
                    FROM (
                        SELECT
                            COALESCE(NULLIF(TRY_CAST(m.med_iddinamics AS INT), 0), p2.CODIGO, 0) AS CodProd,
                            CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS Cant
                        FROM dbo.hvt_cabMonitoreoMedBC m
                        OUTER APPLY (
                            SELECT TOP 1 p2.CODIGO FROM CatalogoSede p2
                            WHERE p2.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p2.CODIGO AS VARCHAR(50)) = m.codigoprod
                        ) p2
                        WHERE @IdOrden > 0
                          AND m.ordenId = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                          AND m.modulo = 'Monitoreo'
                          AND ISNULL(m.estado, 'A') = 'A'
                          AND ISNULL(m.grupo, 'PENDIENTE') = 'PENDIENTE'
                          AND ISNULL(m.cantprod, 0) > 0
                        UNION ALL
                        SELECT
                            ISNULL(vm.med_idProdu, 0) AS CodProd,
                            CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) AS Cant
                        FROM dbo.vt_medicinas vm
                        WHERE @IdOrden > 0
                          AND @EsHosp = 1
                          AND vm.med_id_orden = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                          AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                          AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                          AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
                    ) r
                    WHERE r.CodProd > 0
                    GROUP BY r.CodProd
                )
                SELECT
                    CAST(p.CODIGO AS VARCHAR(50)) AS Id,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS VARCHAR(50))) AS Number,
                    ISNULL(p.NOMBRE, '') AS DisplayName,
                    CASE WHEN ISNULL(p.CODIGOIMPUESTO, '') = '2' THEN 'IVA' + ISNULL(p.PORCENTAJEIMPUESTO, '15') ELSE 'IVA0' END AS TaxGroupCode,
                    CAST(SUM(e.stock_actual) AS DECIMAL(18,4)) AS Inventory,
                    CAST(SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0 THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END) AS DECIMAL(18,4)) AS Available,
                    CAST(MAX(ISNULL(ro.Reservado, 0)) AS DECIMAL(18,4)) AS ReservadoEnOrden,
                    CAST(MAX(CASE WHEN ISNULL(p.VALOR_UNITARIO, 0) > 0 THEN p.VALOR_UNITARIO ELSE ISNULL(e.costo_promedio, 0) END) AS DECIMAL(18,4)) AS UnitPrice,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS BaseUnitOfMeasureCode,
                    CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS DECIMAL(18,4)) AS FactorConversion,
                    COALESCE(
                        NULLIF(MAX(CASE WHEN b.nombre IS NOT NULL THEN b.nombre + CASE WHEN ISNULL(b.codigo, '') <> '' THEN ' (' + b.codigo + ')' ELSE '' END ELSE '' END), ''),
                        (
                            SELECT TOP 1
                                LTRIM(RTRIM(REPLACE(SUBSTRING(m.observacion, CHARINDEX('Bodega:', m.observacion) + 7, 120), ']', '')))
                            FROM dbo.ECONTAX_INVENTARIO_MOVIMIENTO m
                            WHERE m.codigo_producto = p.CODIGO
                              AND m.id_sucursal = sede.idSucursal AND m.id_empresa = sede.idEmpresa
                              AND m.observacion LIKE '%Bodega:%'
                            ORDER BY m.id_movimiento DESC
                        ),
                        (
                            SELECT STRING_AGG(bs.nombre + CASE WHEN ISNULL(bs.codigo, '') <> '' THEN ' (' + bs.codigo + ')' ELSE '' END, ', ')
                            FROM dbo.ECONTAX_BODEGA bs
                            WHERE bs.id_sucursal = sede.idSucursal AND bs.id_empresa = sede.idEmpresa AND bs.estado = 1
                        ),
                        'Bodega de la sucursal'
                    ) AS Location
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
                INNER JOIN SedeAutorizada sede ON sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal
                INNER JOIN CatalogoSede p ON p.CODIGO = e.codigo_producto
                LEFT JOIN dbo.ECONTAX_BODEGA b ON b.id_bodega = e.id_bodega AND b.id_empresa = sede.idEmpresa AND b.id_sucursal = sede.idSucursal
                LEFT JOIN ReservasOrden ro ON ro.CodProd = p.CODIGO
                WHERE ISNULL(p.ESTADO, 1) <> 0
                  AND ISNULL(p.INVENTARIO, 1) = 1
                  AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('SERVICIO', 'S')
                GROUP BY
                    p.CODIGO,
                    p.CODIGO_PRINCIPAL,
                    p.NOMBRE,
                    p.CODIGOIMPUESTO,
                    p.PORCENTAJEIMPUESTO,
                    p.UNIDAD_MEDIDA,
                    p.FACTOR_CONVERSION_INVENTARIO, sede.idEmpresa, sede.idSucursal
                HAVING (
                    SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0 THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END)
                    + CASE WHEN SUM(e.stock_actual) > 0 THEN MAX(ISNULL(ro.Reservado, 0)) ELSE 0 END
                ) > 0
                ORDER BY p.NOMBRE";

            var enStockSede = (await _sql.QueryAsync<FarmacoStockDto>(sql, new { IdLocalidad = sedeId, IdOrden = idOrdenIncluyeReserva, UsuarioEmpresa = _session.IdUser })).ToList();
            if (!string.IsNullOrWhiteSpace(terminoNorm))
            {
                enStockSede = enStockSede
                    .Where(x =>
                        NormalizarTexto(x.DisplayName).Contains(terminoNorm) ||
                        NormalizarTexto(x.Number).Contains(terminoNorm) ||
                        NormalizarTexto(x.Id).Contains(terminoNorm))
                    .Take(80)
                    .ToList();
            }

            resultados.AddRange(enStockSede);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo consultar las existencias de la sede {IdLocalidad}.", sedeId);
        }

        return resultados;
    }

    public async Task<List<FarmacoStockDto>> BuscarProductosFichaAsync(string filtro, int idLocalidad, int idOrden = 0)
    {
        var termino = NormalizarTexto((filtro ?? string.Empty).Trim());
        if (idLocalidad <= 0)
            return [];

        const string sql = $@"
            ;WITH SedeAutorizada AS ({SedeAutorizada}), CatalogoSede AS ({CatalogoSede}), ReservasOrden AS (
                SELECT CodProd, SUM(Cant) AS Reservado
                FROM (
                    SELECT
                        COALESCE(NULLIF(TRY_CAST(m.med_iddinamics AS INT), 0), p2.CODIGO, 0) AS CodProd,
                        CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS Cant
                    FROM dbo.hvt_cabMonitoreoMedBC m
                    OUTER APPLY (
                        SELECT TOP 1 p2.CODIGO FROM CatalogoSede p2
                        WHERE p2.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p2.CODIGO AS VARCHAR(50)) = m.codigoprod
                    ) p2
                    WHERE @IdOrden > 0
                      AND m.ordenId = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                      AND m.modulo = 'Monitoreo'
                      AND ISNULL(m.estado, 'A') = 'A'
                      AND ISNULL(m.grupo, 'PENDIENTE') = 'PENDIENTE'
                      AND ISNULL(m.cantprod, 0) > 0
                    UNION ALL
                    SELECT
                        ISNULL(vm.med_idProdu, 0) AS CodProd,
                        CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) AS Cant
                    FROM dbo.vt_medicinas vm
                    WHERE @IdOrden > 0
                      AND vm.med_id_orden = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                      AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
                ) r
                WHERE r.CodProd > 0
                GROUP BY r.CodProd
            )
            SELECT CAST(p.CODIGO AS varchar(50)) AS Id,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS Number,
                   ISNULL(p.NOMBRE, '') AS DisplayName,
                   ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS BaseUnitOfMeasureCode,
                   CAST(CASE
                       WHEN ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0) > ISNULL(existencia.StockTotal, 0)
                           THEN ISNULL(existencia.StockTotal, 0)
                       ELSE ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0)
                   END AS decimal(18,4)) AS Inventory,
                   CAST(ISNULL(existencia.Libre, 0) AS decimal(18,4)) AS Available,
                   CAST(ISNULL(ro.Reservado, 0) AS decimal(18,4)) AS ReservadoEnOrden,
                   CAST(ISNULL(p.INVENTARIO, 1) AS bit) AS ManejaInventario
            FROM dbo.PRODUCTO p
            OUTER APPLY (
                SELECT SUM(e.stock_actual) AS StockTotal,
                       SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0
                                THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END) AS Libre
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
                WHERE e.codigo_producto = p.CODIGO AND e.id_sucursal = sede.idSucursal AND e.id_empresa = sede.idEmpresa
            ) existencia
            LEFT JOIN ReservasOrden ro ON ro.CodProd = p.CODIGO
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
              AND (
                  (ISNULL(p.INVENTARIO, 1) = 1
                   AND (CASE
                           WHEN ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0) > ISNULL(existencia.StockTotal, 0)
                               THEN ISNULL(existencia.StockTotal, 0)
                           ELSE ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0)
                        END) > 0)
                  OR ISNULL(p.INVENTARIO, 1) = 0
              )
            ORDER BY
                CASE WHEN ISNULL(ro.Reservado, 0) > 0 THEN 0
                     WHEN ISNULL(p.INVENTARIO, 1) = 1 THEN 1
                     ELSE 2 END,
                p.NOMBRE, p.CODIGO;";

        var catalogo = (await _sql.QueryAsync<FarmacoStockDto>(sql, new { IdLocalidad = idLocalidad, IdOrden = idOrden })).ToList();
        if (termino.Length == 0)
            return catalogo;

        return catalogo.Where(p =>
                NormalizarTexto(p.DisplayName).Contains(termino) ||
                NormalizarTexto(p.Number).Contains(termino) ||
                NormalizarTexto(p.Id).Contains(termino))
            .Take(80)
            .ToList();
    }

    public async Task<Dictionary<int, (decimal Disponible, decimal ReservadoEnOrden, string Unidad)>> ObtenerStockDisponibleProductosOrdenAsync(
        IEnumerable<int> codigos, int idLocalidad, int idOrden)
    {
        var lista = codigos.Where(c => c > 0).Distinct().ToList();
        if (!_session.IsAuthenticated || lista.Count == 0 || idLocalidad <= 0)
            return new();

        const string sql = $@"
            ;WITH SedeAutorizada AS ({SedeAutorizada}), CatalogoSede AS ({CatalogoSede}), ReservasOrden AS (
                SELECT CodProd, SUM(Cant) AS Reservado
                FROM (
                    SELECT
                        COALESCE(NULLIF(TRY_CAST(m.med_iddinamics AS INT), 0), p2.CODIGO, 0) AS CodProd,
                        CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS Cant
                    FROM dbo.hvt_cabMonitoreoMedBC m
                    OUTER APPLY (
                        SELECT TOP 1 p2.CODIGO FROM CatalogoSede p2
                        WHERE p2.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p2.CODIGO AS VARCHAR(50)) = m.codigoprod
                    ) p2
                    WHERE @IdOrden > 0
                      AND m.ordenId = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                      AND m.modulo = 'Monitoreo'
                      AND ISNULL(m.estado, 'A') = 'A'
                      AND ISNULL(m.grupo, 'PENDIENTE') = 'PENDIENTE'
                      AND ISNULL(m.cantprod, 0) > 0
                    UNION ALL
                    SELECT
                        ISNULL(vm.med_idProdu, 0) AS CodProd,
                        CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) AS Cant
                    FROM dbo.vt_medicinas vm
                    WHERE @IdOrden > 0
                      AND vm.med_id_orden = @IdOrden AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrden)
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                      AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
                ) r
                WHERE r.CodProd > 0
                GROUP BY r.CodProd
            )
            SELECT p.CODIGO AS Codigo,
                   CAST(CASE
                       WHEN ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0) > ISNULL(existencia.StockTotal, 0)
                           THEN ISNULL(existencia.StockTotal, 0)
                       ELSE ISNULL(existencia.Libre, 0) + ISNULL(ro.Reservado, 0)
                   END AS decimal(18,4)) AS Disponible,
                   CAST(ISNULL(ro.Reservado, 0) AS decimal(18,4)) AS ReservadoEnOrden,
                   ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS Unidad
            FROM CatalogoSede p
            CROSS JOIN SedeAutorizada sede
            OUTER APPLY (
                SELECT SUM(e.stock_actual) AS StockTotal,
                       SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0
                                THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END) AS Libre
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
                WHERE e.codigo_producto = p.CODIGO AND e.id_sucursal = sede.idSucursal AND e.id_empresa = sede.idEmpresa
            ) existencia
            LEFT JOIN ReservasOrden ro ON ro.CodProd = p.CODIGO
            WHERE p.CODIGO IN @Codigos;";

        var rows = await _sql.QueryAsync<(int Codigo, decimal Disponible, decimal ReservadoEnOrden, string Unidad)>(
            sql, new { Codigos = lista, IdLocalidad = idLocalidad, IdOrden = idOrden, UsuarioEmpresa = _session.IdUser });
        return rows.ToDictionary(r => r.Codigo, r => (r.Disponible, r.ReservadoEnOrden, r.Unidad));
    }

    private static string NormalizarTexto(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var normalized = texto.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }
        return sb.ToString().Normalize(System.Text.NormalizationForm.FormC).ToUpperInvariant();
    }

    public static void InvalidarCache()
    {
        _catalogoEFactCache = null;
        _catalogoEFactExpira = DateTime.MinValue;
    }

    public void InvalidarCacheCatalogo() => InvalidarCache();

    private async Task<List<CatalogoOperativoDto>> ObtenerCatalogoEFactCacheAsync()
    {
        if (_catalogoEFactCache is not null && DateTime.UtcNow < _catalogoEFactExpira)
            return _catalogoEFactCache;

        await _catalogoLock.WaitAsync();
        try
        {
            if (_catalogoEFactCache is not null && DateTime.UtcNow < _catalogoEFactExpira)
                return _catalogoEFactCache;

            _catalogoEFactCache = await _eFactCatalog.ObtenerProductosAsync();
            _catalogoEFactExpira = DateTime.UtcNow.AddMinutes(2);
            return _catalogoEFactCache;
        }
        finally
        {
            _catalogoLock.Release();
        }
    }

    private sealed class ReservaStockResumen
    {
        public string Codigo { get; set; } = string.Empty;
        public decimal Cantidad { get; set; }
    }

    public async Task<decimal> ObtenerStockReservadoLocalAsync(string codigoProd, string bodega)
    {
        try
        {
            const string sql = @"
                SELECT ISNULL(SUM(cantidad), 0)
                FROM vt_reservaProductosStockBC
                WHERE idProd = @CodigoProd AND bodega = @Bodega";
            return await _sql.ExecuteScalarAsync<decimal>(sql, new { CodigoProd = codigoProd, Bodega = bodega });
        }
        catch
        {
            return 0m;
        }
    }

    public async Task<int> GuardarReservaStockAsync(
        string idProd, int idUser, decimal cantidad, int localidad, string bodega,
        int orden, int nhcl, int idReserva, string origenReserva = "QUI",
        int? idRegistroAne = null, int? hoja = null)
    {
        const string sql = @"
            INSERT INTO vt_reservaProductosStockBC
                (idProd, idUser, cantidad, localidad, bodega, fecha, orden, nhcl, idreserva, origReserva, idregistroAne, hoja)
            VALUES
                (@IdProd, @IdUser, @Cantidad, @Localidad, @Bodega, @Fecha, @Orden, @Nhcl, @IdReserva, @OrigReserva, @IdRegistroAne, @Hoja)";

        return await _sql.ExecuteAsync(sql, new
        {
            IdProd = idProd,
            IdUser = idUser,
            Cantidad = cantidad,
            Localidad = localidad,
            Bodega = bodega,
            Fecha = DateTime.Now,
            Orden = orden,
            Nhcl = nhcl,
            IdReserva = idReserva,
            OrigReserva = origenReserva,
            IdRegistroAne = idRegistroAne,
            Hoja = hoja
        });
    }

    public async Task<int> EliminarReservaStockAsync(string idProd, int orden, int idReserva, string origenReserva = "QUI")
    {
        const string sql = @"
            DELETE FROM vt_reservaProductosStockBC
            WHERE idProd = @IdProd AND orden = @Orden AND idreserva = @IdReserva AND origReserva = @OrigReserva";

        return await _sql.ExecuteAsync(sql, new
        {
            IdProd = idProd,
            Orden = orden,
            IdReserva = idReserva,
            OrigReserva = origenReserva
        });
    }

}
