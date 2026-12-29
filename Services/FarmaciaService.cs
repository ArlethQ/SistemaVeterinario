using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IFarmaciaService
{
    Task<List<FarmaciaOrdenColaDto>> ObtenerColaDespachoAsync(int idLocalidad, string? filtro = null, string estadoFiltro = "PENDIENTE", string? moduloFiltro = null, int? idOrden = null);
    Task<List<FarmaciaLoteRetornableDto>> ObtenerLotesRetornablesAsync(string origen, int registro, int localidad);
    Task<bool> DevolverSalidaClinicaAsync(string origen, int registro, long lote, decimal cantidad, int localidad, int usuario, bool merma);
    Task<(bool Exito, string Mensaje)> DespacharItemColaAsync(string origenTabla, int idRegistro, int idLocalidad, int idUsuarioFarmacia, string nombreUsuarioFarmacia);
    Task<(bool Exito, string Mensaje)> DespacharOrdenCompletaAsync(int idOrden, int idLocalidad, int idUsuarioFarmacia, string nombreUsuarioFarmacia);
    Task<(bool Exito, string Mensaje)> CancelarItemColaAsync(string origenTabla, int idRegistro, int idLocalidad, int idUsuarioFarmacia, string nombreUsuarioFarmacia);
    Task<bool> ReservarStockDirectoAsync(string idProductoStr, string codigoProducto, decimal cantidad, int idLocalidad, int idOrden, int nhcl, int idUsuario, string modulo, string bodega);
    Task<bool> LiberarStockDirectoAsync(string codigoProducto, decimal cantidad, int idLocalidad, int idOrden, int idUsuario, string modulo);
    Task<List<ReservaActivaOrdenDto>> ObtenerReservasActivasOrdenAsync(int idOrden, int idLocalidad);
    Task<List<AplicacionClinicaOrdenDto>> ObtenerAplicacionesOrdenAsync(int idOrden);
    Task<int> LiberarReservasSobrantesOrdenAsync(int idOrden, int idLocalidad, int idUsuario, string motivo);
    Task<int> LiberarReservasRecetaOrdenAsync(int idOrden, int idLocalidad, int idUsuario, string motivo);
    Task<int> LiberarReservasHospitalizacionDiariasAsync(DateTime corteLocal);
    Task<int> LiberarReservasRecetasExpiradasAsync(int horasExpiracion = 6);
    Task<bool> RevertirSalidaClinicaDirectaAsync(string origenTabla, int idRegistro, int idOrden, int idLocalidad, int idUsuario, string motivo);
    Task<(bool Exito, string Mensaje)> RegistrarVentaMostradorAsync(FarmaciaVentaMostradorInputDto venta, int idLocalidad, int idUsuario, string nombreUsuario, string inicialesUsuario);
    Task<List<FarmaciaVentaHistorialDto>> ObtenerHistorialVentasAsync(int idLocalidad, string? filtro = null);
    Task<List<FarmaciaStockSedeItemDto>> ObtenerStockSedeDetalladoAsync(int idLocalidad, string? filtro = null, bool incluirSinInventario = false);
    Task<List<FarmaciaRecetaSoapOrdenDto>> ObtenerRecetasSoapColaAsync(int idLocalidad, string? filtro = null, string estadoFiltro = "PENDIENTE");
    Task<(bool Exito, string Mensaje)> ActualizarReservaRecetaSoapAsync(FarmaciaRecetaSoapOrdenDto receta, int idLocalidad, int idUsuario);
    Task<(bool Exito, string Mensaje)> EnviarRecetaAFacturacionAsync(FarmaciaRecetaSoapOrdenDto receta, int idLocalidad, int idUsuario, string nombreUsuario);
    Task<(bool Exito, string Mensaje)> CompletarVentaRecetaSoapAsync(FarmaciaRecetaSoapOrdenDto receta, int idLocalidad, int idUsuario, string nombreUsuario, string inicialesUsuario);
    Task<(bool Exito, string Mensaje)> LiquidarRecetaPorFacturaAsync(int idOrden, IReadOnlyCollection<(int SecMedicina, int CodigoProducto, decimal CantidadFacturada)> itemsFacturados, int idLocalidad, int idUsuario, string nombreUsuario, string numeroFactura);
}

public class FarmaciaService : IFarmaciaService
{
    private readonly ISqlDataService _db;
    private readonly IInventarioService _inventarioService;
    private readonly ILogger<FarmaciaService> _logger;
    private readonly SessionStateService _session;
    private readonly FoliosEmpresaService _folios;

    public FarmaciaService(ISqlDataService db, IInventarioService inventarioService, ILogger<FarmaciaService> logger, SessionStateService session, FoliosEmpresaService folios)
    {
        _db = db;
        _inventarioService = inventarioService;
        _logger = logger;
        _session = session;
        _folios = folios;
    }

    public async Task<List<FarmaciaOrdenColaDto>> ObtenerColaDespachoAsync(
        int idLocalidad,
        string? filtro = null,
        string estadoFiltro = "PENDIENTE",
        string? moduloFiltro = null,
        int? idOrden = null)
    {
        if (!_session.IsAuthenticated || idLocalidad <= 0)
            return [];

        const string sql = $@"
            WITH SedeAutorizada AS (
                SELECT l.loc_id, l.idEmpresa, l.idSucursal
                FROM dbo.vt_localidades l
                WHERE l.loc_id = @IdLocalidad AND ISNULL(l.loc_estado, 'A') = 'A'
                  AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            ),
            CatalogoSede AS (
                SELECT p.CODIGO, p.CODIGO_PRINCIPAL, p.UNIDAD_MEDIDA
                FROM dbo.PRODUCTO p
                CROSS JOIN SedeAutorizada sede
                WHERE p.IDEMPRESA = sede.idEmpresa
                   OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (
                       SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = sede.idEmpresa
                   ))
            ),
            ExistenciasSede AS (
                SELECT
                    e.codigo_producto,
                    SUM(e.stock_actual) AS StockFisico,
                    SUM(ISNULL(e.stock_reservado, 0)) AS StockReservado,
                    MAX(CASE WHEN b.nombre IS NOT NULL THEN b.nombre + CASE WHEN ISNULL(b.codigo, '') <> '' THEN ' (' + b.codigo + ')' ELSE '' END ELSE '' END) AS BodegaExistencia
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
                INNER JOIN SedeAutorizada sede ON sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal
                LEFT JOIN dbo.ECONTAX_BODEGA b ON b.id_bodega = e.id_bodega
                    AND b.id_empresa = e.id_empresa AND b.id_sucursal = e.id_sucursal
                GROUP BY e.codigo_producto
            ),
            ColaUnificada AS (
                SELECT
                    'MON' AS OrigenTabla,
                    m.id AS IdRegistro,
                    ISNULL(m.ordenId, 0) AS IdOrden,
                    ISNULL(m.nhcl, 0) AS Nhcl,
                    ISNULL(mas.mas_nombre, 'Paciente #' + CAST(ISNULL(m.nhcl, 0) AS VARCHAR(20))) AS Paciente,
                    ISNULL(esp.especie_descripcion, '') AS Especie,
                    LTRIM(RTRIM(ISNULL(cli.pa_apellidos, '') + ' ' + ISNULL(cli.pa_nombres, ''))) AS Propietario,
                    ISNULL(NULLIF(LTRIM(RTRIM(m.modulo)), ''), 'Monitoreo') AS Modulo,
                    ISNULL(RTRIM(m.codigoprod), '') AS CodigoProducto,
                    COALESCE(TRY_CAST(m.med_iddinamics AS INT), p.CODIGO, 0) AS CodigoProductoInt,
                    ISNULL(m.proddescripcion, '') AS NombreProducto,
                    CAST(CASE WHEN CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) - uso.Usado > 0 THEN CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) - uso.Usado ELSE 0 END AS DECIMAL(18,4)) AS Cantidad,
                    CAST(ISNULL(m.precioprod, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                    COALESCE(NULLIF(LTRIM(RTRIM(m.med_medida)), ''), NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                    COALESCE(NULLIF(LTRIM(RTRIM(m.med_bodega)), ''), NULLIF(ex.BodegaExistencia, ''), 'Bodega de la sucursal') AS Bodega,
                    ISNULL(m.via, '') AS Via,
                    ISNULL(m.indicacionesprod, '') AS Indicaciones,
                    COALESCE(NULLIF(LTRIM(RTRIM(m.funcionario)), ''), NULLIF(LTRIM(RTRIM(m.iniciales)), ''), 'Evolución Médica') AS Solicitante,
                    ISNULL(m.fecha, CAST(GETDATE() AS date)) AS Fecha,
                    ISNULL(m.hora, '') AS Hora,
                    'PENDIENTE' AS EstadoFarmacia,
                    CASE WHEN uso.Usado > 0
                        THEN CONCAT(ISNULL(m.observaciones, ''), ' · Usado: ', CAST(CAST(uso.Usado AS DECIMAL(18,2)) AS VARCHAR(20)), ' de ', CAST(CAST(m.cantprod AS DECIMAL(18,2)) AS VARCHAR(20)))
                        ELSE ISNULL(m.observaciones, '')
                    END AS DetalleEntrega,
                    ISNULL(ex.StockFisico, 0) AS StockFisico,
                    ISNULL(ex.StockReservado, 0) AS StockReservado
                FROM dbo.hvt_cabMonitoreoMedBC m
                INNER JOIN dbo.vt_ordenAtencion orden ON orden.ordenAten_id = m.ordenId
                INNER JOIN SedeAutorizada sede ON sede.loc_id = orden.ordenAten_idlocalidad
                LEFT JOIN dbo.vt_pacientes mas ON mas.mas_nhcl = m.nhcl
                LEFT JOIN dbo.vt_especie esp ON esp.especie_id = mas.mas_especie
                LEFT JOIN dbo.vt_clientes cli ON cli.pa_codigo = mas.mas_idcliente
                LEFT JOIN CatalogoSede p ON p.CODIGO = TRY_CAST(m.med_iddinamics AS INT)
                    OR (TRY_CAST(m.med_iddinamics AS INT) IS NULL AND (p.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p.CODIGO AS VARCHAR(50)) = m.codigoprod))
                LEFT JOIN ExistenciasSede ex ON ex.codigo_producto = COALESCE(TRY_CAST(m.med_iddinamics AS INT), p.CODIGO, 0)
                CROSS APPLY (
                    SELECT ISNULL(SUM(CAST(ISNULL(u.cantprod, 0) AS DECIMAL(18,4))), 0) AS Usado
                    FROM dbo.hvt_cabMonitoreoMedBC u
                    WHERE u.ordenId = m.ordenId
                      AND ISNULL(u.estado, 'A') = 'A'
                      AND u.modulo = 'FichaHospital'
                      AND u.id > m.id
                      AND (
                          (TRY_CAST(m.med_iddinamics AS INT) > 0 AND TRY_CAST(u.med_iddinamics AS INT) = TRY_CAST(m.med_iddinamics AS INT))
                          OR (ISNULL(RTRIM(m.codigoprod), '') <> '' AND RTRIM(ISNULL(u.codigoprod, '')) = RTRIM(m.codigoprod))
                      )
                ) uso
                WHERE ISNULL(m.localidad, @IdLocalidad) = @IdLocalidad
                  AND ISNULL(m.estado, 'A') = 'A'
                  AND m.origen = 'E'
                  AND ISNULL(m.modulo, 'Monitoreo') = 'Monitoreo'
                  AND ISNULL(m.grupo, 'PENDIENTE') = 'PENDIENTE'
                  AND ISNULL(m.cantprod, 0) > 0
            ),
            ColaReciente AS (
                SELECT c.*,
                    ROW_NUMBER() OVER (PARTITION BY c.EstadoFarmacia ORDER BY c.Fecha DESC, c.IdRegistro DESC, c.OrigenTabla) AS Posicion
                FROM ColaUnificada c
                WHERE (@IdOrden IS NULL OR c.IdOrden = @IdOrden)
                  AND c.Cantidad > 0
            )
            SELECT c.*, ISNULL(d.Disponible, 0) AS CantidadRetornable,
                ISNULL(d.Devuelto, 0) AS CantidadDevuelta, ISNULL(d.Merma, 0) AS CantidadMerma
            FROM ColaReciente c
            OUTER APPLY (
                SELECT SUM(l.Cantidad - l.Devuelto - l.Merma) AS Disponible, SUM(l.Devuelto) AS Devuelto, SUM(l.Merma) AS Merma
                FROM dbo.vt_salidaClinicaLote l
                WHERE l.Origen = c.OrigenTabla AND l.IdRegistro = c.IdRegistro AND l.IdLocalidad = @IdLocalidad
                  AND l.IdEmpresa IN (SELECT idEmpresa FROM SedeAutorizada)
            ) d
            WHERE @IdOrden IS NOT NULL OR c.Posicion <= 250
            ORDER BY
                Fecha DESC,
                Hora DESC,
                IdRegistro DESC;";

        try
        {
            var lista = (await _db.QueryAsync<FarmaciaOrdenColaDto>(sql, new
            {
                IdLocalidad = idLocalidad,
                IdOrden = idOrden is > 0 ? idOrden : null,
                UsuarioEmpresa = _session.IdUser
            })).ToList();

            if (!string.IsNullOrWhiteSpace(estadoFiltro) && !string.Equals(estadoFiltro, "TODOS", StringComparison.OrdinalIgnoreCase))
            {
                lista = lista.Where(x => string.Equals(x.EstadoFarmacia, estadoFiltro, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrWhiteSpace(moduloFiltro) && !string.Equals(moduloFiltro, "TODOS", StringComparison.OrdinalIgnoreCase))
            {
                lista = lista.Where(x => x.Modulo.Contains(moduloFiltro, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (!string.IsNullOrWhiteSpace(filtro))
            {
                var term = filtro.Trim();
                lista = lista.Where(x =>
                    x.NombreProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CodigoProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Paciente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Propietario.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Solicitante.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Bodega.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.IdOrden.ToString().Contains(term) ||
                    x.Nhcl.ToString().Contains(term)).ToList();
            }

            return lista;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar la cola de despacho de Farmacia en localidad {IdLocalidad}", idLocalidad);
            return [];
        }
    }

    private const string IniciarTransaccionClinica = @"
            SET XACT_ABORT ON;
            DECLARE @TransaccionClinicaPropia bit = CASE WHEN @@TRANCOUNT = 0 THEN 1 ELSE 0 END;
            IF @TransaccionClinicaPropia = 1 BEGIN TRANSACTION;
            ";

    private const string DescargarClinicoSql = @"
            DECLARE @CodProdInt INT = 0;
            DECLARE @CodProdStr VARCHAR(50) = '';
            DECLARE @NombreProd VARCHAR(250) = '';
            DECLARE @SalidaCantidad DECIMAL(18,4) = 0;
            DECLARE @SalidaOrdenId INT = 0;
            DECLARE @SalidaNhcl INT = 0;
            DECLARE @SalidaBodega VARCHAR(120) = '';
            DECLARE @Solicitante VARCHAR(120) = '';
            DECLARE @YaEntregado BIT = 0;

            IF @OrigenTabla = 'MON'
            BEGIN
                SELECT TOP 1
                    @CodProdInt = ISNULL(TRY_CAST(med_iddinamics AS INT), 0),
                    @CodProdStr = ISNULL(RTRIM(codigoprod), ''),
                    @NombreProd = ISNULL(proddescripcion, ''),
                    @SalidaCantidad = ISNULL(cantprod, 0),
                    @SalidaOrdenId = ISNULL(ordenId, 0),
                    @SalidaNhcl = ISNULL(nhcl, 0),
                    @SalidaBodega = ISNULL(med_bodega, ''),
                    @Solicitante = COALESCE(NULLIF(LTRIM(RTRIM(funcionario)), ''), NULLIF(LTRIM(RTRIM(iniciales)), ''), 'Veterinario'),
                    @YaEntregado = CASE WHEN ISNULL(grupo, '') = 'ENTREGADO' THEN 1 ELSE 0 END
                FROM dbo.hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND localidad = @IdLocalidad
                  AND ISNULL(estado, 'A') = 'A' AND modulo = 'Monitoreo';
            END
            ELSE
            BEGIN
                SELECT TOP 1
                    @CodProdStr = ISNULL(RTRIM(CONVERT(VARCHAR(50), codigoprod)), ''),
                    @NombreProd = ISNULL(proddescripcion, ''),
                    @SalidaCantidad = ISNULL(cantprod, 0),
                    @SalidaOrdenId = ISNULL(ordenId, 0),
                    @SalidaNhcl = ISNULL(nhcl, 0),
                    @Solicitante = COALESCE(NULLIF(LTRIM(RTRIM(funcionario)), ''), NULLIF(LTRIM(RTRIM(iniciales)), ''), 'Anestesiólogo'),
                    @YaEntregado = CASE WHEN ISNULL(observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%' THEN 1 ELSE 0 END
                FROM dbo.qvt_productosUtilizados WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND localidad = @IdLocalidad
                  AND ISNULL(estado, 'Vigente') IN ('Vigente', 'A');
            END

            IF @SalidaCantidad <= 0
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT -1;
                RETURN;
            END

            IF @YaEntregado = 1
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT -2;
                RETURN;
            END

            DECLARE @EmpresaOrden INT, @SucursalInventario INT;
            SELECT @EmpresaOrden = sede.idEmpresa, @SucursalInventario = sede.idSucursal
            FROM dbo.vt_ordenAtencion orden
            INNER JOIN dbo.vt_localidades sede ON sede.loc_id = orden.ordenAten_idlocalidad
            INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = sede.idEmpresa AND empresa.estado = 1
            INNER JOIN dbo.vt_usuarioContexto actor ON actor.idEmpresa = empresa.idEmpresa
            WHERE orden.ordenAten_id = @SalidaOrdenId AND sede.loc_id = @IdLocalidad
              AND actor.user_numero = @IdUsuario AND actor.user_estado = 'A'
              AND ISNULL(sede.loc_estado, 'A') = 'A';

            IF @SucursalInventario IS NULL
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT -5;
                RETURN;
            END

            IF @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE (p.CODIGO_PRINCIPAL = @CodProdStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr)
                  AND (p.IDEMPRESA = @EmpresaOrden OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (
                      SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = @EmpresaOrden
                  )))
                ORDER BY CASE WHEN CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr AND EXISTS (
                    SELECT 1 FROM dbo.qvt_productosUtilizados q WHERE @OrigenTabla = 'QUI' AND q.id = @IdRegistro
                        AND q.modulo = 'FichaHospital') THEN 0 ELSE 1 END, p.CODIGO;
            END

            IF @CodProdInt <= 0
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT -3;
                RETURN;
            END

            DECLARE @IdEmpresa INT = NULL;
            DECLARE @StockActual DECIMAL(18,4) = 0;
            DECLARE @StockReservado DECIMAL(18,4) = 0;
            DECLARE @CostoPromedio DECIMAL(18,4) = 0;

            DECLARE @StockVencido DECIMAL(18,4) = 0;
            SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                @IdEmpresa = e.id_empresa,
                @StockActual = e.stock_actual,
                @StockReservado = ISNULL(e.stock_reservado, 0),
                @CostoPromedio = ISNULL(e.costo_promedio, 0)
            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
            WHERE e.codigo_producto = @CodProdInt
              AND e.id_sucursal = @SucursalInventario
              AND e.id_empresa = @EmpresaOrden
            ORDER BY e.stock_actual DESC;

            DECLARE @ReservadoOrden DECIMAL(18,4) = 0;
            DECLARE @EsOrdenHospitalizada BIT = 0;

            IF @Directo = 1 AND @SalidaOrdenId > 0
            BEGIN
                IF EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = @SalidaOrdenId AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
                   OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi WHERE hi.idOrden = @SalidaOrdenId AND ISNULL(hi.estado, 'A') = 'A')
                BEGIN
                    SET @EsOrdenHospitalizada = 1;
                END

                SELECT @ReservadoOrden = @ReservadoOrden + ISNULL(SUM(CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4))), 0)
                FROM dbo.hvt_cabMonitoreoMedBC m WITH (UPDLOCK, HOLDLOCK)
                WHERE m.ordenId = @SalidaOrdenId
                  AND m.modulo = 'Monitoreo'
                  AND ISNULL(m.estado, 'A') = 'A'
                  AND ISNULL(m.grupo, '') = 'PENDIENTE'
                  AND ISNULL(m.cantprod, 0) > 0
                  AND (@OrigenTabla <> 'MON' OR m.id <> @IdRegistro)
                  AND (TRY_CAST(m.med_iddinamics AS INT) = @CodProdInt
                       OR RTRIM(ISNULL(m.codigoprod, '')) = @CodProdStr
                       OR RTRIM(ISNULL(m.codigoprod, '')) = CAST(@CodProdInt AS VARCHAR(50)));

                IF @EsOrdenHospitalizada = 1
                BEGIN
                    SELECT @ReservadoOrden = @ReservadoOrden + ISNULL(SUM(CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4))), 0)
                    FROM dbo.vt_medicinas vm WITH (UPDLOCK, HOLDLOCK)
                    WHERE vm.med_id_orden = @SalidaOrdenId
                      AND vm.med_idProdu = @CodProdInt
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                      AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                      AND ISNULL(vm.med_cantidad1, 0) > 0;
                END
            END

            DECLARE @ConsumidoDeReserva DECIMAL(18,4) = CASE
                WHEN @Directo = 1 THEN (CASE WHEN @ReservadoOrden >= @SalidaCantidad THEN @SalidaCantidad ELSE @ReservadoOrden END)
                WHEN @OrigenTabla = 'QUI' THEN 0
                ELSE @SalidaCantidad
            END;
            DECLARE @RequeridoLibre DECIMAL(18,4) = CASE
                WHEN @Directo = 1 THEN (@SalidaCantidad - @ConsumidoDeReserva)
                WHEN @OrigenTabla = 'QUI' THEN @SalidaCantidad
                ELSE 0
            END;

            IF @IdEmpresa IS NULL
               OR (@StockActual - @StockVencido) < @SalidaCantidad
               OR (@StockActual - @StockReservado - @StockVencido) < @RequeridoLibre
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT -4;
                RETURN;
            END

            DECLARE @NuevoStock DECIMAL(18,4) = @StockActual - @SalidaCantidad;
            DECLARE @NuevoReservado DECIMAL(18,4) = CASE
                WHEN @ConsumidoDeReserva <= 0 THEN @StockReservado
                WHEN @StockReservado <= @ConsumidoDeReserva THEN 0
                ELSE @StockReservado - @ConsumidoDeReserva
            END;

            -- Si era consumo directo (@Directo = 1) y había reserva de esta orden, descontar esa cantidad de la reserva pendiente de la orden
            IF @Directo = 1 AND @ConsumidoDeReserva > 0
            BEGIN
                DECLARE @RestanteConsumirRes DECIMAL(18,4) = @ConsumidoDeReserva;
                DECLARE @IdResRow INT, @CantResRow DECIMAL(18,4), @UsarRes DECIMAL(18,4);

                DECLARE curResMon CURSOR LOCAL FAST_FORWARD FOR
                    SELECT m.id, CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4))
                    FROM dbo.hvt_cabMonitoreoMedBC m
                    WHERE m.ordenId = @SalidaOrdenId
                      AND m.modulo = 'Monitoreo'
                      AND ISNULL(m.estado, 'A') = 'A'
                      AND ISNULL(m.grupo, '') = 'PENDIENTE'
                      AND ISNULL(m.cantprod, 0) > 0
                      AND (@OrigenTabla <> 'MON' OR m.id <> @IdRegistro)
                      AND (TRY_CAST(m.med_iddinamics AS INT) = @CodProdInt
                           OR RTRIM(ISNULL(m.codigoprod, '')) = @CodProdStr
                           OR RTRIM(ISNULL(m.codigoprod, '')) = CAST(@CodProdInt AS VARCHAR(50)))
                    ORDER BY m.id;

                OPEN curResMon;
                FETCH NEXT FROM curResMon INTO @IdResRow, @CantResRow;
                WHILE @@FETCH_STATUS = 0 AND @RestanteConsumirRes > 0
                BEGIN
                    SET @UsarRes = CASE WHEN @CantResRow <= @RestanteConsumirRes THEN @CantResRow ELSE @RestanteConsumirRes END;
                    IF (@CantResRow - @UsarRes) <= 0
                    BEGIN
                        UPDATE dbo.hvt_cabMonitoreoMedBC
                        SET cantprod = 0, estado = 'C', grupo = 'CONSUMIDO'
                        WHERE id = @IdResRow;
                    END
                    ELSE
                    BEGIN
                        UPDATE dbo.hvt_cabMonitoreoMedBC
                        SET cantprod = CAST(ROUND(@CantResRow - @UsarRes, 2) AS INT)
                        WHERE id = @IdResRow;
                    END
                    SET @RestanteConsumirRes = @RestanteConsumirRes - @UsarRes;
                    FETCH NEXT FROM curResMon INTO @IdResRow, @CantResRow;
                END
                CLOSE curResMon;
                DEALLOCATE curResMon;

                IF @RestanteConsumirRes > 0 AND @EsOrdenHospitalizada = 1
                BEGIN
                    DECLARE curResSoap CURSOR LOCAL FAST_FORWARD FOR
                        SELECT vm.sec, CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4))
                        FROM dbo.vt_medicinas vm
                        WHERE vm.med_id_orden = @SalidaOrdenId
                          AND vm.med_idProdu = @CodProdInt
                          AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                          AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                          AND ISNULL(vm.med_cantidad1, 0) > 0
                        ORDER BY vm.sec;

                    OPEN curResSoap;
                    FETCH NEXT FROM curResSoap INTO @IdResRow, @CantResRow;
                    WHILE @@FETCH_STATUS = 0 AND @RestanteConsumirRes > 0
                    BEGIN
                        SET @UsarRes = CASE WHEN @CantResRow <= @RestanteConsumirRes THEN @CantResRow ELSE @RestanteConsumirRes END;
                        IF (@CantResRow - @UsarRes) <= 0
                        BEGIN
                            UPDATE dbo.vt_medicinas
                            SET med_cantidad1 = 0, med_estado = 'Aplicado en Hosp.'
                            WHERE sec = @IdResRow;
                        END
                        ELSE
                        BEGIN
                            UPDATE dbo.vt_medicinas
                            SET med_cantidad1 = @CantResRow - @UsarRes
                            WHERE sec = @IdResRow;
                        END
                        SET @RestanteConsumirRes = @RestanteConsumirRes - @UsarRes;
                        FETCH NEXT FROM curResSoap INTO @IdResRow, @CantResRow;
                    END
                    CLOSE curResSoap;
                    DEALLOCATE curResSoap;
                END
            END

            -- Descargar físicamente stock_actual y liberar stock_reservado
            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
            SET stock_actual = @NuevoStock,
                stock_reservado = @NuevoReservado,
                fecha_actualizacion = SYSUTCDATETIME()
            WHERE codigo_producto = @CodProdInt
              AND id_sucursal = @SucursalInventario
              AND id_empresa = @IdEmpresa;

            -- Descontar de lotes disponibles (FIFO)
            DECLARE @RestanteLote DECIMAL(18,4) = @SalidaCantidad;
            DECLARE @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);
            WHILE @RestanteLote > 0
            BEGIN
                SET @IdLote = NULL;
                SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                WHERE l.codigo_producto = @CodProdInt
                  AND l.id_sucursal = @SucursalInventario
                  AND l.id_empresa = @IdEmpresa
                  AND l.cantidad_disponible > 0
                  AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE))
                ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                IF @IdLote IS NULL BREAK;

                SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                SET cantidad_disponible = cantidad_disponible - @TomarLote
                WHERE id_lote = @IdLote;

                INSERT INTO dbo.vt_salidaClinicaLote
                    (Origen, IdRegistro, IdLote, IdOrden, IdLocalidad, IdEmpresa, CodigoProducto, Cantidad)
                VALUES (@OrigenTabla, @IdRegistro, @IdLote, @SalidaOrdenId, @IdLocalidad, @IdEmpresa, @CodProdInt, @TomarLote);
                SET @RestanteLote = @RestanteLote - @TomarLote;
            END

            IF @RestanteLote > 0
                INSERT INTO dbo.vt_salidaClinicaLote
                    (Origen, IdRegistro, IdLote, IdOrden, IdLocalidad, IdEmpresa, CodigoProducto, Cantidad)
                VALUES (@OrigenTabla, @IdRegistro, 0, @SalidaOrdenId, @IdLocalidad, @IdEmpresa, @CodProdInt, @RestanteLote);

            DECLARE @SelloEntrega VARCHAR(300) = 'Entregado por ' + @Despachador + ' (' + CONVERT(VARCHAR(16), DATEADD(HOUR, -5, SYSUTCDATETIME()), 120) + ')';

            -- Registrar movimiento de SALIDA oficial en el Kardex
            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
            ) VALUES (
                @CodProdInt, @IdEmpresa, @SucursalInventario, 'SALIDA',
                @SalidaCantidad, @CostoPromedio, ROUND(@SalidaCantidad * @CostoPromedio, 4), @NuevoStock, ROUND(@NuevoStock * @CostoPromedio, 4),
                'PROMEDIO', 'FARMACIA_DESPACHO', 'ORDEN:' + CAST(@SalidaOrdenId AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                'Despacho de Farmacia a ' + @Solicitante + ' · Orden #' + CAST(@SalidaOrdenId AS VARCHAR(20)) + ' NHCL #' + CAST(@SalidaNhcl AS VARCHAR(20)) +
                CASE WHEN @SalidaBodega <> '' THEN ' · Bodega: ' + @SalidaBodega ELSE '' END + ' · ' + @SelloEntrega
            );

            IF @OrigenTabla = 'MON'
            BEGIN
                UPDATE dbo.hvt_cabMonitoreoMedBC
                SET grupo = 'ENTREGADO',
                    observaciones = @SelloEntrega
                WHERE id = @IdRegistro;
            END
            ELSE
            BEGIN
                UPDATE dbo.qvt_productosUtilizados
                SET observaciones = '[FARMACIA:ENTREGADO] ' + @SelloEntrega
                WHERE id = @IdRegistro;
            END

            IF @TransaccionClinicaPropia = 1 COMMIT TRANSACTION;
            SELECT CASE WHEN @Directo = 1 THEN @IdRegistro ELSE 1 END;";

    internal static string GuardarSalidaClinica(string insercionSql, string origen, string antesDeInsertar = "") => $@"
        {IniciarTransaccionClinica}
        IF NOT EXISTS (
            SELECT 1 FROM dbo.vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
            WHERE ordenAten_id = @OrdenId AND ordenAten_nhcl = @Nhcl
              AND (ISNULL(ordenaten_factura, 'N') <> 'S' OR ordenaten_numfacBC LIKE 'PROF-%')
        )
        BEGIN
            IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
            SELECT -1;
            RETURN;
        END;
        {antesDeInsertar}
        {insercionSql}
        DECLARE @IdRegistro int = CONVERT(int, SCOPE_IDENTITY());
        DECLARE @OrigenTabla char(3) = '{origen}', @Directo bit = 1;
        DECLARE @IdLocalidad int = @Localidad, @IdUsuario int = @Usuario;
        DECLARE @Despachador varchar(120) = @Funcionario;
        {DescargarClinicoSql}";

    public async Task<List<FarmaciaLoteRetornableDto>> ObtenerLotesRetornablesAsync(string origen, int registro, int localidad)
    {
        if (!_session.IsAuthenticated) return [];
        return (await _db.QueryAsync<FarmaciaLoteRetornableDto>($"""
            SELECT d.IdLote, d.Cantidad - d.Devuelto - d.Merma AS Disponible,
                   COALESCE(NULLIF(l.numero_lote, ''), CASE WHEN d.IdLote = 0 THEN 'Sin lote' ELSE CONCAT('Lote #', d.IdLote) END) AS Nombre
            FROM dbo.vt_salidaClinicaLote d
            JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = d.IdOrden
            LEFT JOIN dbo.ECONTAX_INVENTARIO_LOTE l ON l.id_lote = d.IdLote
            WHERE d.Origen = @Origen AND d.IdRegistro = @Registro AND d.IdLocalidad = @Localidad
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades loc WHERE loc.loc_id = o.ordenAten_idlocalidad AND loc.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND d.Cantidad > d.Devuelto + d.Merma AND (ISNULL(o.ordenaten_factura, 'N') <> 'S' OR o.ordenaten_numfacBC LIKE 'PROF-%')
              AND (d.IdLote = 0 OR (l.id_lote IS NOT NULL AND
                   (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= CONVERT(date, GETDATE()))))
            ORDER BY d.IdLote;
            """, new { Origen = origen, Registro = registro, Localidad = localidad, UsuarioEmpresa = _session.IdUser })).ToList();
    }

    internal const string DevolverSalidaClinicaSql = IniciarTransaccionClinica + """


            DECLARE @Orden int, @Empresa int, @Producto int, @Saldo decimal(18,4), @Costo decimal(18,4);
            DECLARE @SucursalInventario int;
            SELECT @Orden = IdOrden, @Empresa = IdEmpresa, @Producto = CodigoProducto
            FROM dbo.vt_salidaClinicaLote WITH (UPDLOCK, HOLDLOCK)
            WHERE Origen = @Origen AND IdRegistro = @Registro AND IdLote = @Lote AND IdLocalidad = @Localidad
              AND Cantidad - Devuelto - Merma >= @Cantidad;

            SELECT @SucursalInventario = sede.idSucursal
            FROM dbo.vt_localidades sede
            INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = sede.idEmpresa AND empresa.estado = 1
            INNER JOIN dbo.vt_usuarioContexto actor ON actor.idEmpresa = empresa.idEmpresa
            WHERE sede.loc_id = @Localidad AND sede.idEmpresa = @Empresa
              AND actor.user_numero = @Usuario AND actor.user_estado = 'A'
              AND ISNULL(sede.loc_estado, 'A') = 'A';

            IF @Orden IS NULL OR @SucursalInventario IS NULL OR NOT EXISTS (
                SELECT 1 FROM dbo.vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                WHERE ordenAten_id = @Orden AND ordenAten_idlocalidad = @Localidad
                  AND (ISNULL(ordenaten_factura, 'N') <> 'S' OR ordenaten_numfacBC LIKE 'PROF-%')
            )
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END;

            IF @RevertirFicha = 0 AND (
                ISNULL((SELECT SUM(Cantidad - Devuelto - Merma) FROM dbo.vt_salidaClinicaLote
                        WHERE Origen = @Origen AND IdRegistro = @Registro), 0) - @Cantidad
                < ISNULL((SELECT SUM(Cantidad) FROM dbo.hvt_ficha_consumo
                          WHERE Origen = @Origen AND IdRegistro = @Registro), 0)
            )
            BEGIN
                IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END;

            IF @Merma = 0
            BEGIN
                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET @Saldo = stock_actual = stock_actual + @Cantidad,
                    @Costo = ISNULL(costo_promedio, 0), fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @Producto AND id_empresa = @Empresa AND id_sucursal = @SucursalInventario;
                IF @@ROWCOUNT <> 1
                BEGIN
                    IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                    SELECT 0;
                    RETURN;
                END;

                IF @Lote <> 0
                BEGIN
                    UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                    SET cantidad_disponible = cantidad_disponible + @Cantidad
                    WHERE id_lote = @Lote AND codigo_producto = @Producto AND id_empresa = @Empresa AND id_sucursal = @SucursalInventario
                      AND (fecha_vencimiento IS NULL OR fecha_vencimiento >= CONVERT(date, GETDATE()))
                      AND cantidad_disponible + @Cantidad <= cantidad_original;
                    IF @@ROWCOUNT <> 1
                    BEGIN
                        IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                        SELECT 0;
                        RETURN;
                    END;
                END;

            END
            ELSE
            BEGIN
                SELECT @Saldo = stock_actual, @Costo = ISNULL(costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA WITH (UPDLOCK, HOLDLOCK)
                WHERE codigo_producto = @Producto AND id_empresa = @Empresa AND id_sucursal = @SucursalInventario;
                IF @Saldo IS NULL
                BEGIN
                    IF @TransaccionClinicaPropia = 1 ROLLBACK TRANSACTION;
                    SELECT 0;
                    RETURN;
                END;
            END;

            UPDATE dbo.vt_salidaClinicaLote
            SET Devuelto = Devuelto + CASE WHEN @Merma = 0 THEN @Cantidad ELSE 0 END,
                Merma = Merma + CASE WHEN @Merma = 1 THEN @Cantidad ELSE 0 END
            WHERE Origen = @Origen AND IdRegistro = @Registro AND IdLote = @Lote
              AND IdEmpresa = @Empresa AND IdLocalidad = @Localidad;

            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                codigo_producto, id_empresa, id_sucursal, tipo_movimiento, cantidad, costo_unitario,
                costo_total, saldo_cantidad, saldo_costo, metodo_valoracion, referencia_tipo,
                referencia, id_usuario, fecha_movimiento, observacion
            ) VALUES (
                @Producto, @Empresa, @SucursalInventario, CASE WHEN @Merma = 1 THEN 'MERMA' ELSE 'ENTRADA' END, @Cantidad, @Costo,
                ROUND(@Cantidad * @Costo, 4), @Saldo, ROUND(@Saldo * @Costo, 4), 'PROMEDIO',
                CASE WHEN @Merma = 1 THEN 'MERMA_CLINICA' ELSE 'DEVOLUCION_CLINICA' END, CONCAT('ORDEN:', @Orden), @Usuario, SYSUTCDATETIME(),
                CONCAT(CASE WHEN @Merma = 1 THEN 'Merma clínica ' ELSE 'Devolución clínica ' END, @Origen, ' #', @Registro, ', lote ', @Lote)
            );

            IF @TransaccionClinicaPropia = 1 COMMIT TRANSACTION;
            SELECT 1;
            """;

    public async Task<bool> DevolverSalidaClinicaAsync(string origen, int registro, long lote, decimal cantidad, int localidad, int usuario, bool merma)
    {
        if (origen is not ("MON" or "QUI") || cantidad <= 0 || decimal.Round(cantidad, 4) != cantidad ||
            !_session.IsAuthenticated || usuario != _session.IdUser)
            return false;

        var actualizado = await _db.ExecuteScalarAsync<int>(DevolverSalidaClinicaSql, new { Origen = origen, Registro = registro, Lote = lote, Cantidad = cantidad, Localidad = localidad, Usuario = usuario, Merma = merma, RevertirFicha = false });
        if (actualizado == 1)
            _inventarioService.InvalidarCacheCatalogo();
        return actualizado == 1;
    }

    public async Task<(bool Exito, string Mensaje)> DespacharItemColaAsync(
        string origenTabla,
        int idRegistro,
        int idLocalidad,
        int idUsuarioFarmacia,
        string nombreUsuarioFarmacia)
    {
        if (!_session.IsAuthenticated || idUsuarioFarmacia != _session.IdUser || idLocalidad <= 0)
            return (false, "No se pudo verificar el usuario y la sucursal del despacho.");
        string tabla = string.Equals(origenTabla, "QUI", StringComparison.OrdinalIgnoreCase) ? "QUI" : "MON";
        string despachador = string.IsNullOrWhiteSpace(nombreUsuarioFarmacia) ? "Farmacia" : nombreUsuarioFarmacia.Trim();

        try
        {
            int code = await _db.ExecuteScalarAsync<int>(IniciarTransaccionClinica + DescargarClinicoSql, new
            {
                Directo = false,
                OrigenTabla = tabla,
                IdRegistro = idRegistro,
                IdLocalidad = idLocalidad,
                IdUsuario = _session.IdUser,
                Despachador = despachador
            });

            if (code == -2)
                return (false, "Esta orden de medicamento ya fue entregada previamente.");
            if (code == -4)
                return (false, "Stock físico insuficiente en la sucursal para completar la entrega.");
            if (code == -5)
                return (false, "La orden no corresponde a una sucursal de inventario habilitada para tu empresa.");
            if (code <= 0)
                return (false, "No se encontró el registro solicitado en la cola de Farmacia.");

            _inventarioService.InvalidarCacheCatalogo();
            return (true, "Medicamento entregado al veterinario y descargado definitivamente del inventario/Kardex.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al despachar ítem {IdRegistro} ({OrigenTabla}) en Farmacia", idRegistro, tabla);
            return (false, $"Error al despachar medicamento: {ex.Message}");
        }
    }

    public async Task<(bool Exito, string Mensaje)> DespacharOrdenCompletaAsync(
        int idOrden,
        int idLocalidad,
        int idUsuarioFarmacia,
        string nombreUsuarioFarmacia)
    {
        var pendientes = (await ObtenerColaDespachoAsync(idLocalidad, null, "PENDIENTE", null))
            .Where(x => x.IdOrden == idOrden)
            .ToList();

        if (pendientes.Count == 0)
            return (false, $"La Orden #{await _folios.MostrarAsync("ORDEN", idOrden)} no tiene medicamentos pendientes en la cola.");

        int entregados = 0;
        string? ultimoError = null;
        foreach (var item in pendientes)
        {
            var res = await DespacharItemColaAsync(item.OrigenTabla, item.IdRegistro, idLocalidad, idUsuarioFarmacia, nombreUsuarioFarmacia);
            if (res.Exito) entregados++;
            else ultimoError = res.Mensaje;
        }

        return entregados > 0
            ? (true, $"Se entregaron y descargaron {entregados} medicamento(s) de la Orden #{await _folios.MostrarAsync("ORDEN", idOrden)}.")
            : (false, ultimoError ?? "No se pudieron despachar los medicamentos de la orden.");
    }

    private const string ResolverSedeInventario = """
        DECLARE @UsuarioEmpresa INT = @IdUsuario;
        DECLARE @IdEmpresa INT, @SucursalInventario INT;

        WITH SedeAutorizada AS (
        """ + " " + InventarioService.SedeAutorizada + """

        )
        SELECT @IdEmpresa = sede.idEmpresa, @SucursalInventario = sede.idSucursal
        FROM SedeAutorizada sede
        JOIN dbo.SUCURSAL s ON s.idEmpresa = sede.idEmpresa AND s.idSucursal = sede.idSucursal AND s.estado = 1;

        IF @IdEmpresa IS NULL
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT 0;
            RETURN;
        END;
        """;

    private const string LocalidadDesdeOrden = """
        IF @IdLocalidad <= 0
            SELECT @IdLocalidad = ordenAten_idlocalidad
            FROM dbo.vt_ordenAtencion
            WHERE ordenAten_id = @IdOrden;
        """;

    private const string ValidarOrdenInventario = """

        IF @IdOrden > 0 AND NOT EXISTS (
            SELECT 1 FROM dbo.vt_ordenAtencion
            WHERE ordenAten_id = @IdOrden AND ordenAten_idlocalidad = @IdLocalidad
        )
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT 0;
            RETURN;
        END;
        """;

    public async Task<(bool Exito, string Mensaje)> CancelarItemColaAsync(
        string origenTabla,
        int idRegistro,
        int idLocalidad,
        int idUsuarioFarmacia,
        string nombreUsuarioFarmacia)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuarioFarmacia || idLocalidad <= 0)
            return (false, "La sucursal no está autorizada para esta sesión.");
        string tabla = string.Equals(origenTabla, "QUI", StringComparison.OrdinalIgnoreCase) ? "QUI" : "MON";

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ResolverSedeInventario + @"

            DECLARE @CodProdInt INT = 0;
            DECLARE @CodProdStr VARCHAR(50) = '';
            DECLARE @Cantidad DECIMAL(18,4) = 0;
            DECLARE @OrdenId INT = 0;
            DECLARE @YaEntregado BIT = 0;

            IF @OrigenTabla = 'MON'
            BEGIN
                SELECT TOP 1
                    @CodProdInt = ISNULL(TRY_CAST(med_iddinamics AS INT), 0),
                    @CodProdStr = ISNULL(RTRIM(codigoprod), ''),
                    @Cantidad = ISNULL(cantprod, 0),
                    @OrdenId = ISNULL(ordenId, 0),
                    @YaEntregado = CASE WHEN ISNULL(grupo, '') = 'ENTREGADO' THEN 1 ELSE 0 END
                FROM dbo.hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND localidad = @IdLocalidad;
            END
            ELSE
            BEGIN
                SELECT TOP 1
                    @CodProdStr = ISNULL(RTRIM(CONVERT(VARCHAR(50), codigoprod)), ''),
                    @Cantidad = ISNULL(cantprod, 0),
                    @OrdenId = ISNULL(ordenId, 0),
                    @YaEntregado = CASE WHEN ISNULL(observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%' THEN 1 ELSE 0 END
                FROM dbo.qvt_productosUtilizados WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND localidad = @IdLocalidad;
            END

            IF @Cantidad <= 0 OR @YaEntregado = 1 OR NOT EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @OrdenId AND ordenAten_idlocalidad = @IdLocalidad)
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -1;
                RETURN;
            END

            IF @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodProdStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr);
            END

            IF @CodProdInt > 0
            BEGIN
                DECLARE @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4), @CostoPromedio DECIMAL(18,4);
                SELECT TOP 1
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                IF @StockActual IS NOT NULL
                BEGIN
                    DECLARE @NuevoReservado DECIMAL(18,4) = CASE WHEN @StockReservado - @Cantidad < 0 THEN 0 ELSE @StockReservado - @Cantidad END;
                    UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                    SET stock_reservado = @NuevoReservado,
                        fecha_actualizacion = SYSUTCDATETIME()
                    WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpresa;

                    INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                        codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                        cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                        metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                    ) VALUES (
                        @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA_LIBERADA',
                        @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                        'PROMEDIO', 'FARMACIA_COLA', 'ORDEN:' + CAST(@OrdenId AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                        'Reserva liberada/cancelada en Farmacia por ' + @UsuarioNombre + ' · Orden #' + CAST(@OrdenId AS VARCHAR(20))
                    );
                END
            END

            IF @OrigenTabla = 'MON'
                DELETE FROM dbo.hvt_cabMonitoreoMedBC WHERE id = @IdRegistro AND localidad = @IdLocalidad;
            ELSE
                DELETE FROM dbo.qvt_productosUtilizados WHERE id = @IdRegistro AND localidad = @IdLocalidad;

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            int ok = await _db.ExecuteScalarAsync<int>(sql, new
            {
                OrigenTabla = tabla,
                IdRegistro = idRegistro,
                IdLocalidad = idLocalidad,
                IdUsuario = idUsuarioFarmacia,
                UsuarioNombre = string.IsNullOrWhiteSpace(nombreUsuarioFarmacia) ? "Farmacia" : nombreUsuarioFarmacia.Trim()
            });

            if (ok <= 0)
                return (false, "No se pudo liberar la solicitud (verifica que siga en estado pendiente).");

            _inventarioService.InvalidarCacheCatalogo();
            return (true, "Solicitud cancelada y unidades reservadas liberadas nuevamente al stock disponible.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cancelar ítem {IdRegistro} en Farmacia", idRegistro);
            return (false, $"Error al liberar reserva: {ex.Message}");
        }
    }

    public async Task<bool> ReservarStockDirectoAsync(
        string idProductoStr,
        string codigoProducto,
        decimal cantidad,
        int idLocalidad,
        int idOrden,
        int nhcl,
        int idUsuario,
        string modulo,
        string bodega)
    {
        if (cantidad <= 0) return false;
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || idLocalidad <= 0)
            return false;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ResolverSedeInventario + ValidarOrdenInventario + @"

            DECLARE @CodProdInt INT = TRY_CAST(@IdProductoStr AS INT);
            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodigoProducto OR CAST(p.CODIGO AS VARCHAR(50)) = @CodigoProducto);
            END

            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4), @CostoPromedio DECIMAL(18,4);
            DECLARE @StockVencido DECIMAL(18,4) = 0;
            SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                @StockActual = e.stock_actual,
                @StockReservado = ISNULL(e.stock_reservado, 0),
                @CostoPromedio = ISNULL(e.costo_promedio, 0)
            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
            WHERE e.codigo_producto = @CodProdInt AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

            IF @StockActual IS NULL OR (@StockActual - @StockReservado - @StockVencido) < @Cantidad
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
            SET stock_reservado = @StockReservado + @Cantidad,
                fecha_actualizacion = SYSUTCDATETIME()
            WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpresa;

            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
            ) VALUES (
                @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA',
                @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                'PROMEDIO', 'FARMACIA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                'En cola de Farmacia ┬À ' + @Modulo + ' Orden #' + CAST(@IdOrden AS VARCHAR(20)) + ' NHCL #' + CAST(@Nhcl AS VARCHAR(20)) +
                CASE WHEN ISNULL(@Bodega, '') <> '' THEN ' ┬À Bodega: ' + @Bodega ELSE '' END
            );

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            var ok = await _db.ExecuteScalarAsync<int>(sql, new
            {
                IdProductoStr = idProductoStr,
                CodigoProducto = codigoProducto,
                Cantidad = cantidad,
                IdLocalidad = idLocalidad,
                IdOrden = idOrden,
                Nhcl = nhcl,
                IdUsuario = idUsuario,
                Modulo = modulo,
                Bodega = bodega
            }) > 0;
            if (ok) _inventarioService.InvalidarCacheCatalogo();
            return ok;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<ReservaActivaOrdenDto>> ObtenerReservasActivasOrdenAsync(int idOrden, int idLocalidad)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return [];
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        int sedeId = idLocalidad > 0 ? idLocalidad : 1;

        const string sql = @"
            DECLARE @EsHosp BIT = 0;
            IF EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = @IdOrden AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
               OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi WHERE hi.idOrden = @IdOrden AND ISNULL(hi.estado, 'A') = 'A')
            BEGIN
                SET @EsHosp = 1;
            END

            SELECT
                'MONITOREO' AS Origen,
                m.id AS IdRegistro,
                COALESCE(TRY_CAST(m.med_iddinamics AS INT), p.CODIGO, 0) AS CodigoProductoInt,
                COALESCE(NULLIF(RTRIM(ISNULL(m.codigoprod, '')), ''), NULLIF(RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')), ''), CAST(ISNULL(p.CODIGO, 0) AS VARCHAR(50))) AS CodigoProducto,
                ISNULL(m.proddescripcion, ISNULL(p.NOMBRE, '')) AS NombreProducto,
                CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS CantidadReservada,
                COALESCE(NULLIF(RTRIM(ISNULL(m.med_medida, '')), ''), NULLIF(RTRIM(ISNULL(p.UNIDAD_MEDIDA, '')), ''), 'UNIDAD') AS UnidadMedida,
                CAST(COALESCE(NULLIF(m.precioprod, 0), p.VALOR_UNITARIO, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                ISNULL(m.med_bodega, '') AS Bodega,
                ISNULL(NULLIF(RTRIM(ISNULL(m.via, '')), ''), 'IV') AS Via,
                ISNULL(m.indicacionesprod, '') AS Indicaciones,
                ISNULL(m.med_iva, ISNULL(p.PORCENTAJEIMPUESTO, '')) AS ImpuestoIva
            FROM dbo.hvt_cabMonitoreoMedBC m
            LEFT JOIN dbo.PRODUCTO p ON p.CODIGO = TRY_CAST(m.med_iddinamics AS INT)
                OR (TRY_CAST(m.med_iddinamics AS INT) IS NULL AND (p.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p.CODIGO AS VARCHAR(50)) = m.codigoprod))
            WHERE m.ordenId = @IdOrden
              AND m.modulo = 'Monitoreo'
              AND ISNULL(m.estado, 'A') = 'A'
              AND ISNULL(m.grupo, '') = 'PENDIENTE'
              AND ISNULL(m.cantprod, 0) > 0

            UNION ALL

            SELECT
                'RECETA_SOAP' AS Origen,
                vm.sec AS IdRegistro,
                ISNULL(vm.med_idProdu, 0) AS CodigoProductoInt,
                COALESCE(NULLIF(RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')), ''), CAST(ISNULL(vm.med_idProdu, 0) AS VARCHAR(50))) AS CodigoProducto,
                COALESCE(NULLIF(RTRIM(ISNULL(p.NOMBRE, '')), ''), ISNULL(vm.med_otroMedicamento, '')) AS NombreProducto,
                CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) AS CantidadReservada,
                COALESCE(NULLIF(RTRIM(ISNULL(p.UNIDAD_MEDIDA, '')), ''), 'UNIDAD') AS UnidadMedida,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                '' AS Bodega,
                'PO' AS Via,
                ISNULL(vm.med_indicaciones, '') AS Indicaciones,
                ISNULL(p.PORCENTAJEIMPUESTO, '') AS ImpuestoIva
            FROM dbo.vt_medicinas vm
            LEFT JOIN dbo.PRODUCTO p ON p.CODIGO = vm.med_idProdu
            WHERE @EsHosp = 1
              AND vm.med_id_orden = @IdOrden
              AND ISNULL(vm.med_idProdu, 0) > 0
              AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
              AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
              AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
            ORDER BY Origen, IdRegistro;";

        try
        {
            return (await _db.QueryAsync<ReservaActivaOrdenDto>(sql, new { IdOrden = idOrden, IdLocalidad = sedeId })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al consultar reservas activas de Orden {IdOrden}", idOrden);
            return [];
        }
    }

    public async Task<List<AplicacionClinicaOrdenDto>> ObtenerAplicacionesOrdenAsync(int idOrden)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return [];
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                'MONITOREO' AS Origen,
                m.id AS IdRegistro,
                ISNULL(RTRIM(m.codigoprod), '') AS CodigoProducto,
                ISNULL(m.proddescripcion, '') AS NombreProducto,
                CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS Cantidad,
                ISNULL(NULLIF(RTRIM(ISNULL(m.med_medida, '')), ''), 'UNIDAD') AS UnidadMedida,
                ISNULL(m.via, '') AS Via,
                ISNULL(m.indicacionesprod, '') AS Indicaciones,
                COALESCE(NULLIF(RTRIM(ISNULL(m.funcionario, '')), ''), NULLIF(RTRIM(ISNULL(m.iniciales, '')), ''), 'Clínica') AS Responsable,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(VARCHAR(10), m.fecha, 23), ' ', NULLIF(LTRIM(RTRIM(ISNULL(m.hora, ''))), '')) AS DATETIME),
                    CAST(ISNULL(m.fecha, GETDATE()) AS DATETIME)
                ) AS FechaHora,
                CAST(NULL AS VARCHAR(20)) AS HoraAplicacion
            FROM dbo.hvt_cabMonitoreoMedBC m
            WHERE m.ordenId = @IdOrden
              AND m.modulo = 'Monitoreo'
              AND ISNULL(m.estado, 'A') = 'A'
              AND ISNULL(m.grupo, '') = 'ENTREGADO'
              AND ISNULL(m.cantprod, 0) > 0

            UNION ALL

            SELECT
                CASE
                    WHEN q.modulo IN ('EnfermeriaIng', 'FichaHospital') THEN 'HOSPITALIZACION'
                    WHEN q.modulo IN ('Recuperacion', 'SalaRecuperacion', 'PostOperatorio') THEN 'RECUPERACION'
                    ELSE 'QUIROFANO'
                END AS Origen,
                q.id AS IdRegistro,
                ISNULL(RTRIM(CONVERT(VARCHAR(50), q.codigoprod)), '') AS CodigoProducto,
                ISNULL(q.proddescripcion, '') AS NombreProducto,
                CAST(CASE WHEN q.modulo = 'FichaHospital' THEN ISNULL(salida.Cantidad, 0) ELSE ISNULL(q.cantprod, 0) END AS DECIMAL(18,4)) AS Cantidad,
                COALESCE(NULLIF(RTRIM(ISNULL(p.UNIDAD_MEDIDA, '')), ''), 'UNIDAD') AS UnidadMedida,
                ISNULL(q.via, '') AS Via,
                ISNULL(q.indicacionesprod, '') AS Indicaciones,
                COALESCE(NULLIF(RTRIM(ISNULL(q.funcionario, '')), ''), NULLIF(RTRIM(ISNULL(q.iniciales, '')), ''), 'Quirófano') AS Responsable,
                COALESCE(
                    CASE WHEN q.modulo = 'FichaHospital' THEN mov.FechaEcuador ELSE NULL END,
                    CASE WHEN q.modulo = 'FichaHospital' AND RTRIM(ISNULL(q.observaciones, '')) LIKE '%(____-__-__ __:__)'
                         THEN TRY_CONVERT(DATETIME, LEFT(RIGHT(RTRIM(q.observaciones), 17), 16), 120)
                         ELSE NULL END,
                    TRY_CAST(CONCAT(CONVERT(VARCHAR(10), q.fecha, 23), ' ', NULLIF(LTRIM(RTRIM(ISNULL(q.hora, ''))), '')) AS DATETIME),
                    CAST(ISNULL(q.fecha, GETDATE()) AS DATETIME)
                ) AS FechaHora,
                CASE WHEN q.modulo = 'FichaHospital' THEN NULLIF(LTRIM(RTRIM(ISNULL(q.hora, ''))), '') ELSE NULL END AS HoraAplicacion
            FROM dbo.qvt_productosUtilizados q
            LEFT JOIN dbo.PRODUCTO p ON p.CODIGO = TRY_CAST(q.codigoprod AS INT)
            OUTER APPLY (SELECT SUM(d.Cantidad - d.Devuelto) AS Cantidad FROM dbo.vt_salidaClinicaLote d
                         WHERE d.Origen = 'QUI' AND d.IdRegistro = q.id AND q.modulo = 'FichaHospital') salida
            OUTER APPLY (
                SELECT TOP 1 DATEADD(HOUR, -5, im.fecha_movimiento) AS FechaEcuador
                FROM dbo.ECONTAX_INVENTARIO_MOVIMIENTO im
                WHERE q.modulo = 'FichaHospital'
                  AND im.referencia_tipo = 'FARMACIA_DESPACHO'
                  AND im.referencia = 'ORDEN:' + CAST(q.ordenId AS VARCHAR(20))
                  AND im.codigo_producto = TRY_CAST(q.codigoprod AS INT)
                  AND im.tipo_movimiento = 'SALIDA'
                  AND im.observacion LIKE '%' + REPLACE(ISNULL(q.observaciones, ''), '[FARMACIA:ENTREGADO] ', '') + '%'
                ORDER BY im.id_movimiento DESC
            ) mov
            WHERE q.ordenId = @IdOrden
              AND (ISNULL(q.modulo, '') <> 'FichaHospital' OR salida.Cantidad > 0)
              AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
              AND ISNULL(q.observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%'
              AND ISNULL(q.cantprod, 0) > 0

            UNION ALL

            SELECT
                'CONSULTA' AS Origen,
                vm.sec AS IdRegistro,
                COALESCE(NULLIF(RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')), ''), CAST(ISNULL(vm.med_idProdu, 0) AS VARCHAR(50))) AS CodigoProducto,
                COALESCE(NULLIF(RTRIM(ISNULL(p.NOMBRE, '')), ''), ISNULL(vm.med_otroMedicamento, '')) AS NombreProducto,
                CAST(ISNULL(vm.med_cantidad, 0) AS DECIMAL(18,4)) AS Cantidad,
                COALESCE(NULLIF(RTRIM(ISNULL(p.UNIDAD_MEDIDA, '')), ''), 'UNIDAD') AS UnidadMedida,
                '' AS Via,
                ISNULL(vm.med_indicaciones, '') AS Indicaciones,
                'Consulta' AS Responsable,
                ISNULL(vm.med_fecha, GETDATE()) AS FechaHora,
                CAST(NULL AS VARCHAR(20)) AS HoraAplicacion
            FROM dbo.vt_medicinas vm
            LEFT JOIN dbo.PRODUCTO p ON p.CODIGO = vm.med_idProdu
            WHERE vm.med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(vm.med_tipo, ''))) = 'C'
              AND ISNULL(vm.med_cantidad, 0) > 0

            UNION ALL

            SELECT
                'RECUPERACION' AS Origen,
                l.id AS IdRegistro,
                '' AS CodigoProducto,
                ISNULL(l.descripcion, '') AS NombreProducto,
                CAST(1 AS DECIMAL(18,4)) AS Cantidad,
                'ADM' AS UnidadMedida,
                '' AS Via,
                ISNULL(l.observaciones, '') AS Indicaciones,
                'Recuperación' AS Responsable,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(VARCHAR(10), l.fecha, 23), ' ', NULLIF(LTRIM(RTRIM(ISNULL(l.hora, ''))), '')) AS DATETIME),
                    CAST(ISNULL(l.fecha, GETDATE()) AS DATETIME)
                ) AS FechaHora,
                CAST(NULL AS VARCHAR(20)) AS HoraAplicacion
            FROM dbo.qvt_ingliqadm l
            WHERE l.idOrden = @IdOrden
              AND ISNULL(l.estado, 'A') = 'A'
              AND UPPER(LTRIM(RTRIM(ISNULL(l.tipo, '')))) = 'I'
              AND LTRIM(RTRIM(ISNULL(l.descripcion, ''))) <> ''

            ORDER BY FechaHora DESC, IdRegistro DESC;";

        try
        {
            return (await _db.QueryAsync<AplicacionClinicaOrdenDto>(sql, new { IdOrden = idOrden })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al consultar aplicaciones clínicas de Orden {IdOrden}", idOrden);
            return [];
        }
    }

    public async Task<int> LiberarReservasHospitalizacionDiariasAsync(DateTime corteLocal)
    {
        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @Liberadas INT = 0;
            DECLARE @IdRow INT, @IdOrdenRow INT, @CodProd INT, @CodStr VARCHAR(50), @CantRes DECIMAL(18,4), @LocRow INT;

            -- 1. Liberar reservas PENDIENTE en hvt_cabMonitoreoMedBC creadas hasta el corte 06:01 AM
            DECLARE curMon0601 CURSOR LOCAL FAST_FORWARD FOR
                SELECT
                    m.id,
                    ISNULL(m.ordenId, 0),
                    ISNULL(TRY_CAST(m.med_iddinamics AS INT), 0),
                    ISNULL(RTRIM(m.codigoprod), ''),
                    CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)),
                    ISNULL(NULLIF(m.localidad, 0), 1)
                FROM dbo.hvt_cabMonitoreoMedBC m WITH (UPDLOCK, HOLDLOCK)
                WHERE m.modulo = 'Monitoreo'
                  AND ISNULL(m.estado, 'A') = 'A'
                  AND ISNULL(m.grupo, '') = 'PENDIENTE'
                  AND ISNULL(m.cantprod, 0) > 0
                  AND (
                      CAST(ISNULL(m.fecha, '1900-01-01') AS DATE) < CAST(@CorteLocal AS DATE)
                      OR (
                          CAST(ISNULL(m.fecha, '1900-01-01') AS DATE) = CAST(@CorteLocal AS DATE)
                          AND LEFT(ISNULL(NULLIF(LTRIM(RTRIM(m.hora)), ''), '00:00'), 5) <= CONVERT(VARCHAR(5), @CorteLocal, 108)
                      )
                  );

            OPEN curMon0601;
            FETCH NEXT FROM curMon0601 INTO @IdRow, @IdOrdenRow, @CodProd, @CodStr, @CantRes, @LocRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF @CodProd <= 0 AND @CodStr <> ''
                BEGIN
                    SELECT TOP 1 @CodProd = p.CODIGO
                    FROM dbo.PRODUCTO p
                    INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = @IdOrdenRow
                    INNER JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                    WHERE (p.CODIGO_PRINCIPAL = @CodStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodStr)
                      AND p.IDEMPRESA = COALESCE(sede.idEmpresa, o.idEmpresa);
                END

                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmp INT = NULL, @SucMon INT, @StkAct DECIMAL(18,4) = 0, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                    SELECT TOP 1 @IdEmp = e.id_empresa, @SucMon = e.id_sucursal, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrdenRow AND sede.loc_id = @LocRow AND sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal)
                    ORDER BY ISNULL(e.stock_reservado, 0) DESC, e.stock_actual DESC;

                    IF @IdEmp IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkRes <= @CantRes THEN 0 ELSE @StkRes - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucMon AND id_empresa = @IdEmp;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmp, @SucMon, 'RESERVA_LIBERADA',
                            @CantRes, @Costo, ROUND(@CantRes * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                            'PROMEDIO', 'CORTE_DIARIO_0601', 'ORDEN:' + CAST(@IdOrdenRow AS VARCHAR(20)), 1, SYSUTCDATETIME(),
                            'Liberación automática diaria 06:01 AM (Hospitalización) · Orden #' + CAST(@IdOrdenRow AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.hvt_cabMonitoreoMedBC
                SET estado = 'C', grupo = 'LIBERADO_0601', cantprod = 0,
                    observaciones = LEFT(ISNULL(observaciones + ' · ', '') + 'Liberación automática 06:01 AM', 250)
                WHERE id = @IdRow;

                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curMon0601 INTO @IdRow, @IdOrdenRow, @CodProd, @CodStr, @CantRes, @LocRow;
            END
            CLOSE curMon0601;
            DEALLOCATE curMon0601;

            -- 2. Liberar reservas SOAP de órdenes hospitalizadas creadas hasta el corte 06:01 AM
            DECLARE curSoap0601 CURSOR LOCAL FAST_FORWARD FOR
                SELECT
                    vm.sec,
                    ISNULL(vm.med_id_orden, 0),
                    ISNULL(vm.med_idProdu, 0),
                    CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)),
                    ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), 1)
                FROM dbo.vt_medicinas vm WITH (UPDLOCK, HOLDLOCK)
                INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = vm.med_id_orden
                WHERE ISNULL(vm.med_idProdu, 0) > 0
                  AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                  AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                  AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
                  AND ISNULL(vm.med_fecha, '1900-01-01') <= @CorteLocal
                  AND (
                      EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = vm.med_id_orden AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
                      OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi WHERE hi.idOrden = vm.med_id_orden AND ISNULL(hi.estado, 'A') = 'A')
                  );

            OPEN curSoap0601;
            FETCH NEXT FROM curSoap0601 INTO @IdRow, @IdOrdenRow, @CodProd, @CantRes, @LocRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmpS INT = NULL, @SucS INT = @LocRow, @StkActS DECIMAL(18,4) = 0, @StkResS DECIMAL(18,4) = 0, @CostoS DECIMAL(18,4) = 0;
                    SELECT TOP 1 @IdEmpS = e.id_empresa, @SucS = e.id_sucursal, @StkActS = e.stock_actual, @StkResS = ISNULL(e.stock_reservado, 0), @CostoS = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd
                      AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrdenRow AND sede.loc_id = @LocRow AND sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal);

                    IF @IdEmpS IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkResS <= @CantRes THEN 0 ELSE @StkResS - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucS AND id_empresa = @IdEmpS;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpS, @SucS, 'RESERVA_LIBERADA',
                            @CantRes, @CostoS, ROUND(@CantRes * @CostoS, 4), @StkActS, ROUND(@StkActS * @CostoS, 4),
                            'PROMEDIO', 'CORTE_DIARIO_0601', 'ORDEN:' + CAST(@IdOrdenRow AS VARCHAR(20)), 1, SYSUTCDATETIME(),
                            'Liberación automática diaria 06:01 AM (Receta Hospitalización) · Orden #' + CAST(@IdOrdenRow AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.vt_medicinas
                SET med_cantidad1 = 0, med_estado = 'Liberado 06:01',
                    med_observaciones = LEFT(ISNULL(med_observaciones + ' · ', '') + 'Liberación automática 06:01 AM', 240)
                WHERE sec = @IdRow;

                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curSoap0601 INTO @IdRow, @IdOrdenRow, @CodProd, @CantRes, @LocRow;
            END
            CLOSE curSoap0601;
            DEALLOCATE curSoap0601;

            COMMIT TRANSACTION;
            SELECT @Liberadas;";

        try
        {
            var total = await _db.ExecuteScalarAsync<int>(sql, new { CorteLocal = corteLocal });
            if (total > 0) _inventarioService.InvalidarCacheCatalogo();
            return total;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en liberación automática diaria 06:01 AM de reservas de hospitalización");
            return 0;
        }
    }

    public async Task<int> LiberarReservasRecetasExpiradasAsync(int horasExpiracion = 6)
    {
        if (horasExpiracion <= 0) horasExpiracion = 6;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @Liberadas INT = 0;
            DECLARE @OrdenesExpiradas TABLE (IdOrden INT NOT NULL);
            DECLARE @Sec INT, @IdOrdenRow INT, @CodProd INT, @CantRes DECIMAL(18,4), @LocRow INT, @ObsRow NVARCHAR(300);

            DECLARE curRecetasExp CURSOR LOCAL FAST_FORWARD FOR
                SELECT
                    vm.sec,
                    ISNULL(vm.med_id_orden, 0),
                    ISNULL(vm.med_idProdu, 0),
                    CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)),
                    ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), 1),
                    ISNULL(vm.med_observaciones, '')
                FROM dbo.vt_medicinas vm WITH (UPDLOCK, HOLDLOCK)
                INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = vm.med_id_orden
                INNER JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                    AND (o.idEmpresa IS NULL OR o.idEmpresa = sede.idEmpresa)
                WHERE ISNULL(vm.med_idProdu, 0) > 0
                  AND sede.idEmpresa IS NOT NULL AND sede.idSucursal IS NOT NULL
                  AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_tipo)), ''), 'M') IN ('M', 'I')
                  AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                  AND CAST(ISNULL(vm.med_cantidad1, 0) AS DECIMAL(18,4)) > 0
                  -- Excluir hospitalización y evolución médica (esas solo se liberan a las 06:01 AM o al crear nueva evolución)
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_fichamedica fm
                      WHERE fm.med_orden = vm.med_id_orden
                        AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi
                      WHERE hi.idOrden = vm.med_id_orden
                        AND ISNULL(hi.estado, 'A') = 'A'
                  )
                  -- Hospitalización y cirugía solo se facturan tras el alta: no caducan a las 6 horas.
                  -- Sin ficha médica la regla da NULL (ni sí ni no); el CASE lo toma como que no requiere alta.
                  AND CASE WHEN " + AltaClinica.RequiereAlta + @" THEN 1 ELSE 0 END = 0
                  AND ISNULL(vm.med_observaciones, '') NOT LIKE '%Evoluci%'
                  AND (
                      (vm.med_fecha IS NOT NULL
                       AND (DATEPART(HOUR, vm.med_fecha) + DATEPART(MINUTE, vm.med_fecha) + DATEPART(SECOND, vm.med_fecha)) > 0
                       AND vm.med_fecha <= DATEADD(HOUR, -@HorasExpiracion, GETDATE()))
                      OR (
                          (vm.med_fecha IS NULL
                           OR (DATEPART(HOUR, vm.med_fecha) = 0 AND DATEPART(MINUTE, vm.med_fecha) = 0 AND DATEPART(SECOND, vm.med_fecha) = 0))
                          AND COALESCE(
                              (SELECT MAX(mov.fecha_movimiento)
                               FROM dbo.ECONTAX_INVENTARIO_MOVIMIENTO mov WITH (NOLOCK)
                               WHERE mov.codigo_producto = vm.med_idProdu
                                 AND mov.id_empresa = sede.idEmpresa AND mov.id_sucursal = sede.idSucursal
                                 AND mov.tipo_movimiento = 'RESERVA'
                                 AND mov.referencia = 'ORDEN:' + CAST(ISNULL(vm.med_id_orden, 0) AS VARCHAR(20))),
                              CAST(ISNULL(vm.med_fecha, '1900-01-01') AS DATETIME)
                          ) <= DATEADD(HOUR, -@HorasExpiracion, SYSUTCDATETIME())
                      )
                  );

            OPEN curRecetasExp;
            FETCH NEXT FROM curRecetasExp INTO @Sec, @IdOrdenRow, @CodProd, @CantRes, @LocRow, @ObsRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                DECLARE @ResPos INT = CHARINDEX('[RES:', @ObsRow);
                IF @ResPos > 0
                BEGIN
                    DECLARE @ResFin INT = CHARINDEX(']', @ObsRow, @ResPos);
                    IF @ResFin > @ResPos + 5
                    BEGIN
                        DECLARE @ResVal DECIMAL(18,4) = TRY_CAST(SUBSTRING(@ObsRow, @ResPos + 5, @ResFin - @ResPos - 5) AS DECIMAL(18,4));
                        IF @ResVal IS NOT NULL AND @ResVal > 0
                            SET @CantRes = @ResVal;
                    END
                END

                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmp INT = NULL, @SucRes INT = @LocRow, @StkAct DECIMAL(18,4) = 0, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                    SELECT TOP 1
                        @IdEmp = e.id_empresa,
                        @SucRes = e.id_sucursal,
                        @StkAct = e.stock_actual,
                        @StkRes = ISNULL(e.stock_reservado, 0),
                        @Costo = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd
                      AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad WHERE o.ordenAten_id = @IdOrdenRow AND sede.loc_id = @LocRow AND sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal);

                    IF @IdEmp IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkRes <= @CantRes THEN 0 ELSE @StkRes - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucRes AND id_empresa = @IdEmp;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmp, @SucRes, 'RESERVA_LIBERADA',
                            @CantRes, @Costo, ROUND(@CantRes * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                            'PROMEDIO', 'EXPIRACION_RECETA_6H', 'ORDEN:' + CAST(@IdOrdenRow AS VARCHAR(20)), 1, SYSUTCDATETIME(),
                            'Liberación automática por caducidad de receta (>' + CAST(@HorasExpiracion AS VARCHAR(10)) + 'h sin facturar) · Orden #' + CAST(@IdOrdenRow AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.vt_medicinas
                SET med_cantidad1 = 0,
                    med_estado = 'Expirado 6h',
                    med_observaciones = LEFT(ISNULL(med_observaciones + ' · ', '') + 'Reserva expirada (>6h sin facturar)', 240)
                WHERE sec = @Sec;

                INSERT INTO @OrdenesExpiradas (IdOrden) VALUES (@IdOrdenRow);
                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curRecetasExp INTO @Sec, @IdOrdenRow, @CodProd, @CantRes, @LocRow, @ObsRow;
            END
            CLOSE curRecetasExp;
            DEALLOCATE curRecetasExp;

            IF @Liberadas > 0
            BEGIN
                -- Solo cerrar la orden como EXPIRADA-6H si era exclusivamente venta/receta sin atención clínica ni otros cargos facturables.
                UPDATE o
                SET o.ordenAten_estado = 'I',
                    o.ordenaten_factura = 'S',
                    o.ordenaten_numfacBC = 'EXPIRADA-6H'
                FROM dbo.vt_ordenAtencion o
                WHERE EXISTS (SELECT 1 FROM @OrdenesExpiradas exp WHERE exp.IdOrden = o.ordenAten_id)
                  AND EXISTS (
                      SELECT 1 FROM dbo.vt_cabecerareceta receta
                      WHERE receta.id_orden = o.ordenAten_id AND receta.nhcl = o.ordenAten_nhcl
                  )
                  AND ISNULL(o.ordenaten_factura, 'N') <> 'S'
                  AND ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                  -- Una orden de atención puede no tener ficha todavía porque el médico sigue atendiendo: no se cierra.
                  AND ISNULL(o.ordenAten_tipoConsulta, 0) = 0
                  AND ISNULL(o.ordenAten_estado, 'A') <> 'E'
                  AND RTRIM(ISNULL(o.ordenAten_etapa, '')) NOT IN ('Consulta', 'Hospitalización', 'Quirófano', 'Laboratorio', 'Imagenología')
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_fichamedica fm
                      WHERE fm.med_orden = o.ordenAten_id
                  )
                  AND NOT EXISTS (SELECT 1 FROM dbo.vt_proformaCargosManuales cm WHERE cm.IdOrden = o.ordenAten_id)
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_procedimientos pr
                      WHERE pr.proc_idOrden = o.ordenAten_id
                        AND UPPER(LTRIM(RTRIM(ISNULL(pr.proc_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_fisioterapia_ordenes fi
                      WHERE fi.fisioO_id_orden = o.ordenAten_id AND ISNULL(fi.fisioO_estado, 'A') = 'A'
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.hvt_cabMonitoreoMedBC hm
                      WHERE hm.ordenId = o.ordenAten_id AND ISNULL(hm.estado, 'A') = 'A' AND ISNULL(hm.cantprod, 0) > 0
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.qvt_productosUtilizados pu
                      WHERE pu.ordenId = o.ordenAten_id AND ISNULL(pu.estado, 'Vigente') IN ('Vigente', 'A') AND ISNULL(pu.cantprod, 0) > 0
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_vacunas v
                      WHERE v.vacuna_orden = o.ordenAten_id AND ISNULL(v.vacuna_estado, 'A') = 'A'
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_labOrdenes lo
                      WHERE lo.labO_id_orden = o.ordenAten_id
                        AND UPPER(LTRIM(RTRIM(ISNULL(lo.labO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_rxOrdenes ro
                      WHERE ro.rxO_id_orden = o.ordenAten_id
                        AND UPPER(LTRIM(RTRIM(ISNULL(ro.rxO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.qvt_calendario_cirugias cc
                      WHERE cc.id_orden = o.ordenAten_id
                        AND UPPER(LTRIM(RTRIM(ISNULL(cc.estado, 'A')))) NOT IN ('E', 'I', 'C')
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi
                      WHERE hi.idOrden = o.ordenAten_id
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.vt_medicinas vm
                      WHERE vm.med_id_orden = o.ordenAten_id
                        AND ISNULL(NULLIF(LTRIM(RTRIM(vm.med_estado)), ''), 'Por Entregar')
                            IN ('Por Entregar', 'Por Facturar', 'Entregado', 'Parcial', 'Administrado', 'Descargado', 'Aplicado en Hosp.', 'Facturado')
                  );
            END

            COMMIT TRANSACTION;
            SELECT @Liberadas;";

        try
        {
            var total = await _db.ExecuteScalarAsync<int>(sql, new { HorasExpiracion = horasExpiracion });
            if (total > 0) _inventarioService.InvalidarCacheCatalogo();
            return total;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en liberación automática de reservas de recetas expiradas (>{Horas}h)", horasExpiracion);
            return 0;
        }
    }

    public async Task<int> LiberarReservasRecetaOrdenAsync(int idOrden, int idLocalidad, int idUsuario, string motivo)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated || _session.IdUser != idUsuario)
            return 0;

        string motivoLimpio = string.IsNullOrWhiteSpace(motivo) ? "Orden cerrada sin factura" : motivo.Trim();
        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + LocalidadDesdeOrden + ResolverSedeInventario + ValidarOrdenInventario + @"

            DECLARE @Liberadas INT = 0;
            DECLARE @Sec INT, @CodProd INT, @CantRes DECIMAL(18,4), @ObsRow NVARCHAR(300);
            DECLARE curRecetaCerrar CURSOR LOCAL FAST_FORWARD FOR
                SELECT sec, ISNULL(med_idProdu, 0), CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4)), ISNULL(med_observaciones, N'')
                FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
                WHERE med_id_orden = @IdOrden
                  AND ISNULL(NULLIF(LTRIM(RTRIM(med_tipo)), ''), 'M') IN ('M', 'I')
                  AND ISNULL(NULLIF(LTRIM(RTRIM(med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar');

            OPEN curRecetaCerrar;
            FETCH NEXT FROM curRecetaCerrar INTO @Sec, @CodProd, @CantRes, @ObsRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                DECLARE @ResPos INT = CHARINDEX('[RES:', @ObsRow);
                IF @ResPos > 0
                BEGIN
                    DECLARE @ResFin INT = CHARINDEX(']', @ObsRow, @ResPos);
                    IF @ResFin > @ResPos + 5
                    BEGIN
                        DECLARE @ResVal DECIMAL(18,4) = TRY_CAST(SUBSTRING(@ObsRow, @ResPos + 5, @ResFin - @ResPos - 5) AS DECIMAL(18,4));
                        IF @ResVal IS NOT NULL AND @ResVal > 0
                            SET @CantRes = @ResVal;
                    END
                END

                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmpR INT = NULL, @StkActR DECIMAL(18,4) = 0, @StkResR DECIMAL(18,4) = 0, @CostoR DECIMAL(18,4) = 0;
                    SELECT TOP 1
                        @IdEmpR = e.id_empresa,
                        @StkActR = e.stock_actual,
                        @StkResR = ISNULL(e.stock_reservado, 0),
                        @CostoR = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd
                      AND e.id_sucursal = @SucursalInventario
                      AND e.id_empresa = @IdEmpresa;

                    IF @IdEmpR IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkResR <= @CantRes THEN 0 ELSE @StkResR - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpR;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpR, @SucursalInventario, 'RESERVA_LIBERADA',
                            @CantRes, @CostoR, ROUND(@CantRes * @CostoR, 4), @StkActR, ROUND(@StkActR * @CostoR, 4),
                            'PROMEDIO', 'CIERRE_SIN_FACTURA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            LEFT(@Motivo + ' · Orden #' + CAST(@IdOrden AS VARCHAR(20)), 280)
                        );
                    END
                END

                UPDATE dbo.vt_medicinas
                SET med_cantidad1 = 0,
                    med_estado = 'No Comprado',
                    med_observaciones = LEFT(ISNULL(med_observaciones + ' · ', '') + @Motivo, 240)
                WHERE sec = @Sec;

                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curRecetaCerrar INTO @Sec, @CodProd, @CantRes, @ObsRow;
            END
            CLOSE curRecetaCerrar;
            DEALLOCATE curRecetaCerrar;

            COMMIT TRANSACTION;
            SELECT @Liberadas;";

        var total = await _db.ExecuteScalarAsync<int>(sql, new
        {
            IdOrden = idOrden,
            IdLocalidad = idLocalidad,
            IdUsuario = idUsuario,
            Motivo = motivoLimpio
        });
        if (total > 0) _inventarioService.InvalidarCacheCatalogo();
        return total;
    }

    public async Task<int> LiberarReservasSobrantesOrdenAsync(int idOrden, int idLocalidad, int idUsuario, string motivo)
    {
        if (idOrden <= 0) return 0;
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return 0;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + LocalidadDesdeOrden + ResolverSedeInventario + ValidarOrdenInventario + @"

            DECLARE @Liberadas INT = 0;
            DECLARE @SucursalOrden INT = @IdLocalidad;

            DECLARE @EsHosp BIT = 0;
            IF EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = @IdOrden AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
               OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi WHERE hi.idOrden = @IdOrden AND ISNULL(hi.estado, 'A') = 'A')
            BEGIN
                SET @EsHosp = 1;
            END

            -- 1. Liberar reservas sobrantes en Monitoreo 24h (hvt_cabMonitoreoMedBC PENDIENTE)
            DECLARE @IdRow INT, @CodProd INT, @CodStr VARCHAR(50), @CantRes DECIMAL(18,4), @LocRow INT;
            DECLARE curMon CURSOR LOCAL FAST_FORWARD FOR
                SELECT id, ISNULL(TRY_CAST(med_iddinamics AS INT), 0), ISNULL(RTRIM(codigoprod), ''), CAST(ISNULL(cantprod, 0) AS DECIMAL(18,4)), ISNULL(NULLIF(localidad, 0), @SucursalOrden)
                FROM dbo.hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
                WHERE ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad AND modulo = 'Monitoreo' AND ISNULL(estado, 'A') = 'A' AND ISNULL(grupo, '') = 'PENDIENTE' AND ISNULL(cantprod, 0) > 0;

            OPEN curMon;
            FETCH NEXT FROM curMon INTO @IdRow, @CodProd, @CodStr, @CantRes, @LocRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF @CodProd <= 0
                BEGIN
                    SELECT TOP 1 @CodProd = p.CODIGO FROM dbo.PRODUCTO p
                    WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodStr);
                END

                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmpM INT = NULL, @StkActM DECIMAL(18,4) = 0, @StkResM DECIMAL(18,4) = 0, @CostoM DECIMAL(18,4) = 0;
                    SELECT TOP 1 @IdEmpM = e.id_empresa, @StkActM = e.stock_actual, @StkResM = ISNULL(e.stock_reservado, 0), @CostoM = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                    IF @IdEmpM IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkResM <= @CantRes THEN 0 ELSE @StkResM - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpM;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpM, @SucursalInventario, 'RESERVA_LIBERADA',
                            @CantRes, @CostoM, ROUND(@CantRes * @CostoM, 4), @StkActM, ROUND(@StkActM * @CostoM, 4),
                            'PROMEDIO', 'CIERRE_ORDEN', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            @Motivo + ' · Orden #' + CAST(@IdOrden AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.hvt_cabMonitoreoMedBC
                SET estado = 'C', grupo = 'LIBERADO_CIERRE', cantprod = 0, observaciones = LEFT(ISNULL(observaciones + ' · ', '') + @Motivo, 280)
                WHERE id = @IdRow;

                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curMon INTO @IdRow, @CodProd, @CodStr, @CantRes, @LocRow;
            END
            CLOSE curMon;
            DEALLOCATE curMon;

            -- 2. Liberar reservas sobrantes en Quirófano si hubiera alguna PENDIENTE sin despachar
            DECLARE curQui CURSOR LOCAL FAST_FORWARD FOR
                SELECT id, ISNULL(RTRIM(CONVERT(VARCHAR(50), codigoprod)), ''), CAST(ISNULL(cantprod, 0) AS DECIMAL(18,4)), ISNULL(NULLIF(localidad, 0), @SucursalOrden)
                FROM dbo.qvt_productosUtilizados WITH (UPDLOCK, HOLDLOCK)
                WHERE ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad AND ISNULL(estado, 'Vigente') IN ('Vigente', 'A')
                  AND ISNULL(observaciones, '') NOT LIKE '%[[]FARMACIA:ENTREGADO]%' AND ISNULL(cantprod, 0) > 0;

            OPEN curQui;
            FETCH NEXT FROM curQui INTO @IdRow, @CodStr, @CantRes, @LocRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                SET @CodProd = 0;
                SELECT TOP 1 @CodProd = p.CODIGO FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodStr);

                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmpQ INT = NULL, @StkActQ DECIMAL(18,4) = 0, @StkResQ DECIMAL(18,4) = 0, @CostoQ DECIMAL(18,4) = 0;
                    SELECT TOP 1 @IdEmpQ = e.id_empresa, @StkActQ = e.stock_actual, @StkResQ = ISNULL(e.stock_reservado, 0), @CostoQ = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                    IF @IdEmpQ IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkResQ <= @CantRes THEN 0 ELSE @StkResQ - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpQ;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpQ, @SucursalInventario, 'RESERVA_LIBERADA',
                            @CantRes, @CostoQ, ROUND(@CantRes * @CostoQ, 4), @StkActQ, ROUND(@StkActQ * @CostoQ, 4),
                            'PROMEDIO', 'CIERRE_ORDEN', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            @Motivo + ' · Quirófano Orden #' + CAST(@IdOrden AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.qvt_productosUtilizados
                SET estado = 'Cerrado', cantprod = 0, observaciones = LEFT(ISNULL(observaciones + ' · ', '') + @Motivo, 280)
                WHERE id = @IdRow;

                SET @Liberadas = @Liberadas + 1;
                FETCH NEXT FROM curQui INTO @IdRow, @CodStr, @CantRes, @LocRow;
            END
            CLOSE curQui;
            DEALLOCATE curQui;

            -- 3. Si es orden hospitalizada, liberar también reservas sobrantes de la receta SOAP (vt_medicinas) que no se usaron
            IF @EsHosp = 1
            BEGIN
                DECLARE curSoap CURSOR LOCAL FAST_FORWARD FOR
                    SELECT sec, ISNULL(med_idProdu, 0), CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4))
                    FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
                    WHERE med_id_orden = @IdOrden
                      AND ISNULL(NULLIF(LTRIM(RTRIM(med_tipo)), ''), 'M') IN ('M', 'I')
                      AND ISNULL(NULLIF(LTRIM(RTRIM(med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                      AND CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4)) > 0;

                OPEN curSoap;
                FETCH NEXT FROM curSoap INTO @IdRow, @CodProd, @CantRes;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    IF @CodProd > 0 AND @CantRes > 0
                    BEGIN
                        DECLARE @IdEmpS INT = NULL, @SucS INT = @SucursalOrden, @StkActS DECIMAL(18,4) = 0, @StkResS DECIMAL(18,4) = 0, @CostoS DECIMAL(18,4) = 0;
                        SELECT TOP 1 @IdEmpS = e.id_empresa, @SucS = e.id_sucursal, @StkActS = e.stock_actual, @StkResS = ISNULL(e.stock_reservado, 0), @CostoS = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodProd
                          AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                        IF @IdEmpS IS NOT NULL
                        BEGIN
                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_reservado = CASE WHEN @StkResS <= @CantRes THEN 0 ELSE @StkResS - @CantRes END,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @CodProd AND id_sucursal = @SucS AND id_empresa = @IdEmpS;

                            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                            ) VALUES (
                                @CodProd, @IdEmpS, @SucS, 'RESERVA_LIBERADA',
                                @CantRes, @CostoS, ROUND(@CantRes * @CostoS, 4), @StkActS, ROUND(@StkActS * @CostoS, 4),
                                'PROMEDIO', 'CIERRE_ORDEN', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                                @Motivo + ' · Receta Hosp. Orden #' + CAST(@IdOrden AS VARCHAR(20))
                            );
                        END
                    END

                    UPDATE dbo.vt_medicinas
                    SET med_cantidad1 = 0, med_estado = 'Cerrado Hosp.', med_observaciones = LEFT(ISNULL(med_observaciones + ' · ', '') + @Motivo, 240)
                    WHERE sec = @IdRow;

                    SET @Liberadas = @Liberadas + 1;
                    FETCH NEXT FROM curSoap INTO @IdRow, @CodProd, @CantRes;
                END
                CLOSE curSoap;
                DEALLOCATE curSoap;
            END

            COMMIT TRANSACTION;
            SELECT @Liberadas;";

        try
        {
            var total = await _db.ExecuteScalarAsync<int>(sql, new
            {
                IdOrden = idOrden,
                IdLocalidad = idLocalidad,
                IdUsuario = idUsuario,
                Motivo = string.IsNullOrWhiteSpace(motivo) ? "Liberación automática de sobrante reservado al cerrar atención" : motivo
            });
            if (total > 0) _inventarioService.InvalidarCacheCatalogo();
            return total;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error liberando reservas sobrantes de Orden {IdOrden}", idOrden);
            return 0;
        }
    }

    public async Task<bool> RevertirSalidaClinicaDirectaAsync(string origenTabla, int idRegistro, int idOrden, int idLocalidad, int idUsuario, string motivo)
    {
        if (idRegistro <= 0 || idOrden <= 0) return false;
        var tabla = string.Equals(origenTabla, "MON", StringComparison.OrdinalIgnoreCase) ? "MON" : "QUI";
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return false;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + LocalidadDesdeOrden + ResolverSedeInventario + ValidarOrdenInventario + @"

            IF EXISTS (
                SELECT 1 FROM dbo.vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                WHERE ordenAten_id = @IdOrden AND ISNULL(ordenaten_factura, 'N') = 'S' AND ISNULL(ordenaten_numfacBC, '') NOT LIKE 'PROF-%'
            )
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @CodProdInt INT = 0, @CodProdStr VARCHAR(50) = '', @Cant DECIMAL(18,4) = 0, @Loc INT = @IdLocalidad, @YaEntregado BIT = 0;

            IF @OrigenTabla = 'MON'
            BEGIN
                SELECT TOP 1
                    @CodProdInt = ISNULL(TRY_CAST(med_iddinamics AS INT), 0),
                    @CodProdStr = ISNULL(RTRIM(codigoprod), ''),
                    @Cant = CAST(ISNULL(cantprod, 0) AS DECIMAL(18,4)),
                    @Loc = ISNULL(NULLIF(localidad, 0), @IdLocalidad),
                    @YaEntregado = CASE WHEN ISNULL(grupo, '') = 'ENTREGADO' THEN 1 ELSE 0 END
                FROM dbo.hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad;
            END
            ELSE
            BEGIN
                SELECT TOP 1
                    @CodProdStr = ISNULL(RTRIM(CONVERT(VARCHAR(50), codigoprod)), ''),
                    @Cant = CAST(ISNULL(cantprod, 0) AS DECIMAL(18,4)),
                    @Loc = ISNULL(NULLIF(localidad, 0), @IdLocalidad),
                    @YaEntregado = CASE WHEN ISNULL(observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%' THEN 1 ELSE 0 END
                FROM dbo.qvt_productosUtilizados WITH (UPDLOCK, HOLDLOCK)
                WHERE id = @IdRegistro AND ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad;
            END

            IF @Cant <= 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            IF @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodProdStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr);
            END

            IF @CodProdInt > 0
            BEGIN
                DECLARE @IdEmp INT = NULL, @StkAct DECIMAL(18,4) = 0, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                SELECT TOP 1 @IdEmp = e.id_empresa, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                IF @IdEmp IS NOT NULL
                BEGIN
                    IF @YaEntregado = 1
                    BEGIN
                        DECLARE @NuevoStk DECIMAL(18,4) = @StkAct + @Cant;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_actual = @NuevoStk, fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmp;

                        -- Devolver a los lotes originales registrados en vt_salidaClinicaLote
                        UPDATE l
                        SET l.cantidad_disponible = l.cantidad_disponible + (s.Cantidad - s.Devuelto - s.Merma)
                        FROM dbo.ECONTAX_INVENTARIO_LOTE l
                        INNER JOIN dbo.vt_salidaClinicaLote s ON s.IdLote = l.id_lote
                        WHERE s.Origen = @OrigenTabla AND s.IdRegistro = @IdRegistro AND s.IdOrden = @IdOrden
                          AND s.IdEmpresa = @IdEmpresa AND l.id_empresa = @IdEmpresa AND l.id_sucursal = @SucursalInventario
                          AND s.IdLote > 0 AND (s.Cantidad - s.Devuelto - s.Merma) > 0;

                        DELETE FROM dbo.vt_salidaClinicaLote
                        WHERE Origen = @OrigenTabla AND IdRegistro = @IdRegistro AND IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmp, @SucursalInventario, 'ENTRADA',
                            @Cant, @Costo, ROUND(@Cant * @Costo, 4), @NuevoStk, ROUND(@NuevoStk * @Costo, 4),
                            'PROMEDIO', 'REVERSO_CLINICO', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            @Motivo + ' · Orden #' + CAST(@IdOrden AS VARCHAR(20))
                        );
                    END
                    ELSE
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkRes <= @Cant THEN 0 ELSE @StkRes - @Cant END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmp;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmp, @SucursalInventario, 'RESERVA_LIBERADA',
                            @Cant, @Costo, ROUND(@Cant * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                            'PROMEDIO', 'REVERSO_CLINICO', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            @Motivo + ' · Orden #' + CAST(@IdOrden AS VARCHAR(20))
                        );
                    END
                END
            END

            IF @OrigenTabla = 'MON'
                DELETE FROM dbo.hvt_cabMonitoreoMedBC WHERE id = @IdRegistro AND ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad;
            ELSE
                DELETE FROM dbo.qvt_productosUtilizados WHERE id = @IdRegistro AND ordenId = @IdOrden AND ISNULL(NULLIF(localidad, 0), @IdLocalidad) = @IdLocalidad;

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            var ok = await _db.ExecuteScalarAsync<int>(sql, new
            {
                OrigenTabla = tabla,
                IdRegistro = idRegistro,
                IdOrden = idOrden,
                IdLocalidad = idLocalidad,
                IdUsuario = idUsuario,
                Motivo = string.IsNullOrWhiteSpace(motivo) ? "Anulación de registro clínico antes de facturar" : motivo
            }) > 0;
            if (ok) _inventarioService.InvalidarCacheCatalogo();
            return ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al revertir salida clínica {Origen} #{IdRegistro}", tabla, idRegistro);
            return false;
        }
    }

    public async Task<bool> LiberarStockDirectoAsync(
        string codigoProducto,
        decimal cantidad,
        int idLocalidad,
        int idOrden,
        int idUsuario,
        string modulo)
    {
        if (cantidad <= 0) return false;
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || idLocalidad <= 0)
            return false;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ResolverSedeInventario + ValidarOrdenInventario + @"

            DECLARE @CodProdInt INT = NULL;
            SELECT TOP 1 @CodProdInt = p.CODIGO
            FROM dbo.PRODUCTO p
            WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodigoProducto OR CAST(p.CODIGO AS VARCHAR(50)) = @CodigoProducto);

            IF @CodProdInt > 0
            BEGIN
                DECLARE @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4), @CostoPromedio DECIMAL(18,4);
                SELECT TOP 1
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa;

                IF @StockActual IS NOT NULL
                BEGIN
                    UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                    SET stock_reservado = CASE WHEN @StockReservado - @Cantidad < 0 THEN 0 ELSE @StockReservado - @Cantidad END,
                        fecha_actualizacion = SYSUTCDATETIME()
                    WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpresa;

                    INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                        codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                        cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                        metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                    ) VALUES (
                        @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA_LIBERADA',
                        @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                        'PROMEDIO', 'FARMACIA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                        'Liberación de reserva · ' + @Modulo + ' Orden #' + CAST(@IdOrden AS VARCHAR(20))
                    );
                END
            END

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            var ok = await _db.ExecuteScalarAsync<int>(sql, new
            {
                CodigoProducto = codigoProducto,
                Cantidad = cantidad,
                IdLocalidad = idLocalidad,
                IdOrden = idOrden,
                IdUsuario = idUsuario,
                Modulo = modulo
            }) > 0;
            if (ok) _inventarioService.InvalidarCacheCatalogo();
            return ok;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(bool Exito, string Mensaje)> RegistrarVentaMostradorAsync(
        FarmaciaVentaMostradorInputDto venta,
        int idLocalidad,
        int idUsuario,
        string nombreUsuario,
        string inicialesUsuario)
    {
        if (venta.Lineas.Count == 0 || venta.Lineas.Any(l => l.CantidadBase <= 0))
            return (false, "Agregue al menos un producto con cantidad válida para realizar la venta/despacho.");

        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || idLocalidad <= 0)
            return (false, "La sucursal no está autorizada para esta sesión.");
        string despachador = string.IsNullOrWhiteSpace(nombreUsuario) ? "Farmacia" : nombreUsuario.Trim();
        string iniciales = string.IsNullOrWhiteSpace(inicialesUsuario) ? "FAR" : inicialesUsuario.Trim();
        if (iniciales.Length > 5) iniciales = iniciales[..5];
        string clienteRef = string.IsNullOrWhiteSpace(venta.ClienteReferencia) ? "Mostrador / Venta directa" : venta.ClienteReferencia.Trim();

        const string sqlLinea = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ResolverSedeInventario + ValidarOrdenInventario + @"

            DECLARE @CodProdInt INT = TRY_CAST(@IdProducto AS INT);
            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa AND (p.CODIGO_PRINCIPAL = @CodigoProducto OR CAST(p.CODIGO AS VARCHAR(50)) = @CodigoProducto);
            END


            DECLARE @StockActual DECIMAL(18,4);
            DECLARE @StockReservado DECIMAL(18,4) = 0;
            DECLARE @CostoPromedio DECIMAL(18,4) = 0;

            IF @CodProdInt > 0
            BEGIN
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt
                  AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @IdEmpresa
                ORDER BY e.stock_actual DESC;
            END

            IF @StockActual IS NULL OR (@StockActual - @StockReservado - @StockVencido) < @CantidadBase
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -2;
                RETURN;
            END

            DECLARE @NuevoStock DECIMAL(18,4) = @StockActual - @CantidadBase;

            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
            SET stock_actual = @NuevoStock,
                fecha_actualizacion = SYSUTCDATETIME()
            WHERE codigo_producto = @CodProdInt
              AND id_sucursal = @SucursalInventario
              AND id_empresa = @IdEmpresa;

            -- Descontar de lotes disponibles (FIFO)
            DECLARE @RestanteLote DECIMAL(18,4) = @CantidadBase;
            DECLARE @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);
            WHILE @RestanteLote > 0
            BEGIN
                SET @IdLote = NULL;
                SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                WHERE l.codigo_producto = @CodProdInt
                  AND l.id_sucursal = @SucursalInventario
                  AND l.id_empresa = @IdEmpresa
                  AND l.cantidad_disponible > 0
                  AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE))
                ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                IF @IdLote IS NULL BREAK;

                SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                SET cantidad_disponible = cantidad_disponible - @TomarLote
                WHERE id_lote = @IdLote;

                SET @RestanteLote = @RestanteLote - @TomarLote;
            END

            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
            ) VALUES (
                @CodProdInt, @IdEmpresa, @SucursalInventario, 'SALIDA',
                @CantidadBase, @CostoPromedio, ROUND(@CantidadBase * @CostoPromedio, 4), @NuevoStock, ROUND(@NuevoStock * @CostoPromedio, 4),
                'PROMEDIO', 'FARMACIA_VENTA', @Referencia, @IdUsuario, SYSUTCDATETIME(),
                'Venta/Despacho directo en Farmacia · Cliente: ' + @ClienteRef +
                CASE WHEN ISNULL(@Bodega, '') <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END +
                ' · Atendido por: ' + @Despachador
            );

            INSERT INTO dbo.hvt_cabMonitoreoMedBC (
                ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                via, origen, iniciales, funcion, funcionario, estado, grupo, modulo,
                med_iva, med_iddinamics, med_medida, med_bodega, observaciones
            ) VALUES (
                @IdOrden, @Nhcl, CONVERT(VARCHAR(5), GETDATE(), 108), CAST(GETDATE() AS date), @CodigoProducto, @PrecioUnitario, CAST(@NuevoStock AS INT),
                @Indicaciones, @CantidadBase, @IdUsuario, @IdLocalidad, @NombreProducto,
                'MOSTRADOR', 'F', @Iniciales, 'Farmacia', @Despachador, 'A', 'ENTREGADO', 'VentaFarmacia',
                @Iva, CAST(@CodProdInt AS VARCHAR(50)), @UnidadMedida, @Bodega, @ClienteRef
            );

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            int procesadas = 0;
            string referencia = venta.IdOrden is > 0 ? $"ORDEN:{venta.IdOrden.Value}" : $"VENTA:{DateTime.Now:yyyyMMddHHmmss}";

            foreach (var linea in venta.Lineas)
            {
                int res = await _db.ExecuteScalarAsync<int>(sqlLinea, new
                {
                    linea.IdProducto,
                    linea.CodigoProducto,
                    linea.NombreProducto,
                    linea.CantidadBase,
                    linea.PrecioUnitario,
                    linea.UnidadMedida,
                    linea.Bodega,
                    linea.Iva,
                    Indicaciones = string.IsNullOrWhiteSpace(linea.Indicaciones) ? venta.Observacion : linea.Indicaciones,
                    IdOrden = venta.IdOrden ?? 0,
                    Nhcl = venta.Nhcl ?? 0,
                    IdLocalidad = idLocalidad,
                    IdUsuario = idUsuario,
                    Despachador = despachador,
                    Iniciales = iniciales,
                    ClienteRef = clienteRef,
                    Referencia = referencia
                });

                if (res == 0)
                    return (false, "La sucursal o la orden no está autorizada para esta venta.");
                if (res == -2)
                    return (false, $"Stock disponible insuficiente para '{linea.NombreProducto}'.");
                if (res > 0)
                    procesadas++;
            }

            _inventarioService.InvalidarCacheCatalogo();
            return (true, $"Venta/despacho de Farmacia registrado correctamente ({procesadas} producto(s) descargados del inventario).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al registrar venta de mostrador en Farmacia");
            return (false, $"Error al registrar la venta de Farmacia: {ex.Message}");
        }
    }

    public async Task<List<FarmaciaVentaHistorialDto>> ObtenerHistorialVentasAsync(int idLocalidad, string? filtro = null)
    {
        if (!_session.IsAuthenticated || idLocalidad <= 0) return [];
        const string sql = $@"
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada})
            SELECT TOP 150
                m.id AS Id,
                ISNULL(m.ordenId, 0) AS IdOrden,
                ISNULL(m.nhcl, 0) AS Nhcl,
                ISNULL(m.fecha, CAST(GETDATE() AS date)) AS Fecha,
                ISNULL(m.hora, '') AS Hora,
                ISNULL(RTRIM(m.codigoprod), '') AS CodigoProducto,
                ISNULL(m.proddescripcion, '') AS NombreProducto,
                CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)) AS Cantidad,
                ISNULL(NULLIF(LTRIM(RTRIM(m.med_medida)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(ISNULL(m.precioprod, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                ISNULL(m.med_bodega, '') AS Bodega,
                ISNULL(m.observaciones, 'Mostrador') AS ClienteReferencia,
                ISNULL(m.funcionario, 'Farmacia') AS DespachadoPor
            FROM dbo.hvt_cabMonitoreoMedBC m
            INNER JOIN SedeAutorizada sede ON sede.loc_id = m.localidad
            WHERE m.modulo = 'VentaFarmacia'
              AND ISNULL(m.estado, 'A') = 'A'
            ORDER BY m.id DESC;";

        try
        {
            var lista = (await _db.QueryAsync<FarmaciaVentaHistorialDto>(sql, new { IdLocalidad = idLocalidad, UsuarioEmpresa = _session.IdUser })).ToList();
            if (!string.IsNullOrWhiteSpace(filtro))
            {
                var term = filtro.Trim();
                lista = lista.Where(x =>
                    x.NombreProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CodigoProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.ClienteReferencia.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Bodega.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            return lista;
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<FarmaciaStockSedeItemDto>> ObtenerStockSedeDetalladoAsync(int idLocalidad, string? filtro = null, bool incluirSinInventario = false)
    {
        if (!_session.IsAuthenticated || idLocalidad <= 0) return [];
        const string sql = $@"
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada}),
                 CatalogoSede AS ({InventarioService.CatalogoSede})
            SELECT
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS VARCHAR(50))) AS CodigoPrincipal,
                ISNULL(p.NOMBRE, '') AS NombreProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS DECIMAL(18,4)) AS FactorConversion,
                COALESCE(
                    NULLIF(MAX(CASE WHEN b.nombre IS NOT NULL THEN b.nombre + CASE WHEN ISNULL(b.codigo, '') <> '' THEN ' (' + b.codigo + ')' ELSE '' END ELSE '' END), ''),
                    (
                        SELECT STRING_AGG(bs.nombre + CASE WHEN ISNULL(bs.codigo, '') <> '' THEN ' (' + bs.codigo + ')' ELSE '' END, ', ')
                        FROM dbo.ECONTAX_BODEGA bs
                        WHERE bs.id_sucursal = sede.idSucursal AND bs.id_empresa = sede.idEmpresa AND bs.estado = 1
                    ),
                    'Bodega de la sucursal'
                ) AS Bodega,
                CAST(SUM(e.stock_actual) AS DECIMAL(18,4)) AS StockFisico,
                CAST(SUM(ISNULL(e.stock_reservado, 0)) AS DECIMAL(18,4)) AS StockReservado,
                CAST(MAX(CASE WHEN ISNULL(p.VALOR_UNITARIO, 0) > 0 THEN p.VALOR_UNITARIO ELSE ISNULL(e.costo_promedio, 0) END) AS DECIMAL(18,4)) AS PrecioUnitario,
                CAST(MAX(ISNULL(e.costo_promedio, 0)) AS DECIMAL(18,4)) AS CostoPromedio,
                CAST(1 AS BIT) AS ControlaInventario
            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
            INNER JOIN CatalogoSede p ON p.CODIGO = e.codigo_producto
            INNER JOIN SedeAutorizada sede ON sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal
            LEFT JOIN dbo.ECONTAX_BODEGA b ON b.id_bodega = e.id_bodega AND b.id_empresa = sede.idEmpresa AND b.id_sucursal = sede.idSucursal
            WHERE ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(p.INVENTARIO, 1) = 1
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('SERVICIO', 'S')
            GROUP BY
                p.CODIGO,
                p.CODIGO_PRINCIPAL,
                p.NOMBRE,
                p.UNIDAD_MEDIDA,
                p.FACTOR_CONVERSION_INVENTARIO, sede.idEmpresa, sede.idSucursal
            HAVING SUM(e.stock_actual) > 0 OR SUM(ISNULL(e.stock_reservado, 0)) > 0

            UNION ALL

            SELECT
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS VARCHAR(50))) AS CodigoPrincipal,
                ISNULL(p.NOMBRE, '') AS NombreProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS DECIMAL(18,4)) AS FactorConversion,
                'Sin inventario' AS Bodega,
                CAST(0 AS DECIMAL(18,4)) AS StockFisico,
                CAST(0 AS DECIMAL(18,4)) AS StockReservado,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                CAST(0 AS DECIMAL(18,4)) AS CostoPromedio,
                CAST(0 AS BIT) AS ControlaInventario
            FROM CatalogoSede p
            WHERE @IncluirSinInventario = 1
              AND ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(p.INVENTARIO, 1) = 0
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('SERVICIO', 'S')

            ORDER BY NombreProducto;";

        try
        {
            var lista = (await _db.QueryAsync<FarmaciaStockSedeItemDto>(sql, new { IdLocalidad = idLocalidad, UsuarioEmpresa = _session.IdUser, IncluirSinInventario = incluirSinInventario ? 1 : 0 })).ToList();
            if (!string.IsNullOrWhiteSpace(filtro))
            {
                var term = filtro.Trim();
                lista = lista.Where(x =>
                    x.NombreProducto.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CodigoPrincipal.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Bodega.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            return lista;
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<FarmaciaRecetaSoapOrdenDto>> ObtenerRecetasSoapColaAsync(
        int idLocalidad,
        string? filtro = null,
        string estadoFiltro = "PENDIENTE")
    {
        if (!_session.IsAuthenticated || idLocalidad <= 0) return [];

        const string sql = $@"
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada}), CatalogoSede AS ({InventarioService.CatalogoSede}), ExistenciasSede AS (
                SELECT
                    e.codigo_producto,
                    SUM(e.stock_actual) AS StockFisico,
                    SUM(ISNULL(e.stock_reservado, 0)) AS StockReservado,
                    MAX(ISNULL(e.costo_promedio, 0)) AS CostoPromedio,
                    MAX(CASE WHEN b.nombre IS NOT NULL THEN b.nombre + CASE WHEN ISNULL(b.codigo, '') <> '' THEN ' (' + b.codigo + ')' ELSE '' END ELSE '' END) AS BodegaExistencia
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
                INNER JOIN SedeAutorizada sede ON sede.idEmpresa = e.id_empresa AND sede.idSucursal = e.id_sucursal
                LEFT JOIN dbo.ECONTAX_BODEGA b ON b.id_bodega = e.id_bodega AND b.id_empresa = sede.idEmpresa AND b.id_sucursal = sede.idSucursal
                GROUP BY e.codigo_producto
            ),
            BodegaPorDefecto AS (
                SELECT STRING_AGG(bs.nombre + CASE WHEN ISNULL(bs.codigo, '') <> '' THEN ' (' + bs.codigo + ')' ELSE '' END, ', ') AS NombreBodegaSede
                FROM dbo.ECONTAX_BODEGA bs CROSS JOIN SedeAutorizada sede
                WHERE bs.id_sucursal = sede.idSucursal AND bs.id_empresa = sede.idEmpresa AND bs.estado = 1
            )
            SELECT TOP 300
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                ISNULL(NULLIF(RTRIM(mas.mas_nombre), ''), 'Paciente #' + CAST(ISNULL(m.med_nhcl, 0) AS VARCHAR(20))) AS Paciente,
                ISNULL(esp.especie_descripcion, '') AS Especie,
                LTRIM(RTRIM(ISNULL(cli.pa_apellidos, '') + ' ' + ISNULL(cli.pa_nombres, ''))) AS Propietario,
                ISNULL(u.user_nombre, 'Médico Veterinario') AS Medico,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                COALESCE(NULLIF(m.med_idProdu, 0), pMatch.CODIGO, 0) AS CodigoProductoInt,
                ISNULL(COALESCE(p.CODIGO_PRINCIPAL, pMatch.CODIGO_PRINCIPAL), '') AS CodigoPrincipal,
                COALESCE(
                    NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(ISNULL(m.med_otroMedicamento, ''), CHAR(13), ''), CHAR(10), ''))), ''),
                    NULLIF(LTRIM(RTRIM(ISNULL(p.NOMBRE, ''))), ''),
                    'Medicamento recetado'
                ) AS NombreRecetado,
                ISNULL(COALESCE(p.NOMBRE, pMatch.NOMBRE), '') AS NombreProductoInventario,
                ISNULL(m.med_indicaciones, '') AS Indicaciones,
                CAST(ISNULL(m.med_cantidad, 1) AS DECIMAL(18,4)) AS CantidadRecetada,
                ISNULL(m.med_cantidadLetras, '') AS CantidadLetras,
                CAST(ISNULL(m.med_cantidad1, 0) AS DECIMAL(18,4)) AS CantidadReservadaLinea,
                CASE
                    WHEN CHARINDEX('[RES:', ISNULL(m.med_observaciones, '')) > 0
                     AND CHARINDEX(']', ISNULL(m.med_observaciones, ''), CHARINDEX('[RES:', ISNULL(m.med_observaciones, ''))) > CHARINDEX('[RES:', ISNULL(m.med_observaciones, '')) + 5
                    THEN COALESCE(TRY_CAST(SUBSTRING(m.med_observaciones, CHARINDEX('[RES:', m.med_observaciones) + 5, CHARINDEX(']', m.med_observaciones, CHARINDEX('[RES:', m.med_observaciones)) - CHARINDEX('[RES:', m.med_observaciones) - 5) AS DECIMAL(18,4)), CAST(ISNULL(m.med_cantidad1, 0) AS DECIMAL(18,4)))
                    ELSE CAST(ISNULL(m.med_cantidad1, 0) AS DECIMAL(18,4))
                END AS ReservadoRealLinea,
                ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Por Entregar') AS Estado,
                ISNULL(m.med_observaciones, '') AS Observaciones,
                ISNULL(NULLIF(LTRIM(RTRIM(COALESCE(p.UNIDAD_MEDIDA, pMatch.UNIDAD_MEDIDA))), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(COALESCE(p.FACTOR_CONVERSION_INVENTARIO, pMatch.FACTOR_CONVERSION_INVENTARIO), 0) <= 0 THEN 1 ELSE COALESCE(p.FACTOR_CONVERSION_INVENTARIO, pMatch.FACTOR_CONVERSION_INVENTARIO) END AS DECIMAL(18,4)) AS FactorConversion,
                COALESCE(NULLIF(ex.BodegaExistencia, ''), NULLIF((SELECT TOP 1 NombreBodegaSede FROM BodegaPorDefecto), ''), 'Bodega de la sucursal') AS Bodega,
                CAST(CASE WHEN ISNULL(COALESCE(p.VALOR_UNITARIO, pMatch.VALOR_UNITARIO), 0) > 0 THEN COALESCE(p.VALOR_UNITARIO, pMatch.VALOR_UNITARIO) ELSE ISNULL(ex.CostoPromedio, 0) END AS DECIMAL(18,4)) AS PrecioUnitario,
                CAST(ISNULL(ex.StockFisico, 0) AS DECIMAL(18,4)) AS StockFisicoSede,
                CAST(ISNULL(ex.StockReservado, 0) AS DECIMAL(18,4)) AS StockReservadoTotalSede,
                CAST(ISNULL(COALESCE(p.INVENTARIO, pMatch.INVENTARIO), 1) AS BIT) AS ControlaInventario
            FROM dbo.vt_medicinas m
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = m.med_id_orden
            INNER JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad
            LEFT JOIN dbo.vt_pacientes mas ON mas.mas_nhcl = m.med_nhcl
            LEFT JOIN dbo.vt_especie esp ON esp.especie_id = mas.mas_especie
            LEFT JOIN dbo.vt_clientes cli ON cli.pa_codigo = COALESCE(mas.mas_idcliente, o.ordenAten_idcliente)
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            LEFT JOIN CatalogoSede p ON p.CODIGO = m.med_idProdu AND m.med_idProdu > 0
            OUTER APPLY (
                SELECT TOP 1 pm.CODIGO, pm.CODIGO_PRINCIPAL, pm.NOMBRE, pm.UNIDAD_MEDIDA, pm.FACTOR_CONVERSION_INVENTARIO, pm.VALOR_UNITARIO, pm.INVENTARIO
                FROM CatalogoSede pm
                WHERE (m.med_idProdu IS NULL OR m.med_idProdu <= 0)
                  AND NULLIF(LTRIM(RTRIM(ISNULL(m.med_otroMedicamento, ''))), '') IS NOT NULL
                  AND (pm.NOMBRE = LTRIM(RTRIM(m.med_otroMedicamento)) OR pm.CODIGO_PRINCIPAL = LTRIM(RTRIM(m.med_otroMedicamento)))
            ) pMatch
            LEFT JOIN ExistenciasSede ex ON ex.codigo_producto = COALESCE(NULLIF(m.med_idProdu, 0), pMatch.CODIGO, 0)
            WHERE ISNULL(m.med_id_orden, 0) > 0
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_tipo)), ''), 'M') <> 'C'
            ORDER BY
                CASE WHEN ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar') THEN 0 ELSE 1 END,
                m.med_id_orden DESC,
                m.sec ASC;";

        try
        {
            var items = (await _db.QueryAsync<FarmaciaRecetaSoapItemDto>(sql, new { IdLocalidad = idLocalidad, UsuarioEmpresa = _session.IdUser })).ToList();

            foreach (var it in items)
            {
                if (it.EstaPorFacturar)
                {
                    it.SeVende = it.TieneProductoEnCatalogo && it.CantidadReservadaLinea > 0;
                    it.CantidadAVender = it.SeVende ? Math.Min(it.CantidadReservadaLinea, it.MaximoDisponibleParaEstaLinea) : 0m;
                }
                else if (it.EstaEnCola)
                {
                    var maxDisp = it.MaximoDisponibleParaEstaLinea;
                    it.SeVende = it.TieneProductoEnCatalogo && maxDisp > 0;
                    it.CantidadAVender = it.SeVende ? Math.Min(it.CantidadRecetada, maxDisp) : 0m;
                }
                else
                {
                    it.SeVende = it.CantidadReservadaLinea > 0;
                    it.CantidadAVender = it.CantidadReservadaLinea;
                }

                it.VenderPorPaquete = it.FactorConversion > 1m &&
                    !string.IsNullOrWhiteSpace(it.CantidadLetras) &&
                    it.CantidadLetras.Contains("PAQUETE", StringComparison.OrdinalIgnoreCase);
            }

            var ordenes = items
                .GroupBy(x => x.IdOrden)
                .Select(g =>
                {
                    var first = g.First();
                    return new FarmaciaRecetaSoapOrdenDto
                    {
                        IdOrden = first.IdOrden,
                        Nhcl = first.Nhcl,
                        Paciente = first.Paciente,
                        Especie = first.Especie,
                        Propietario = first.Propietario,
                        Medico = first.Medico,
                        Fecha = g.Max(x => x.Fecha),
                        Items = g.ToList()
                    };
                })
                .ToList();

            if (string.Equals(estadoFiltro, "PENDIENTE", StringComparison.OrdinalIgnoreCase))
                ordenes = ordenes.Where(o => o.TienePendientes).ToList();
            else if (string.Equals(estadoFiltro, "PROCESADA", StringComparison.OrdinalIgnoreCase))
                ordenes = ordenes.Where(o => !o.TienePendientes).ToList();

            if (!string.IsNullOrWhiteSpace(filtro))
            {
                var term = filtro.Trim();
                ordenes = ordenes.Where(o =>
                    o.IdOrden.ToString().Contains(term) ||
                    o.Nhcl.ToString().Contains(term) ||
                    o.Paciente.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.Propietario.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.Medico.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.Items.Any(i =>
                        i.NombreRecetado.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        i.CodigoPrincipal.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();
            }

            return ordenes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar recetas de anamnesis en cola de Farmacia");
            return [];
        }
    }

    public Task<(bool Exito, string Mensaje)> ActualizarReservaRecetaSoapAsync(
        FarmaciaRecetaSoapOrdenDto receta,
        int idLocalidad,
        int idUsuario)
        => GuardarReservaLineasRecetaSoapAsync(receta, idLocalidad, idUsuario, marcarPorFacturar: false, nombreUsuario: null);

    public async Task<(bool Exito, string Mensaje)> EnviarRecetaAFacturacionAsync(
        FarmaciaRecetaSoapOrdenDto receta,
        int idLocalidad,
        int idUsuario,
        string nombreUsuario)
    {
        var pendientes = receta.Items.Where(x => x.EstaEnCola).ToList();
        if (pendientes.Count == 0)
            return (false, "Esta receta ya fue liquidada previamente.");

        foreach (var item in pendientes.Where(x => x.SeVende && x.CantidadAVender > 0))
        {
            if (item.CodigoProductoInt <= 0)
                return (false, $"El medicamento '{item.NombreRecetado}' no está vinculado a un producto en stock. Vincúlalo o desmárcalo.");
            if (item.CantidadAVender > item.MaximoDisponibleParaEstaLinea)
                return (false, $"La cantidad seleccionada de '{item.NombreRecetado}' ({item.CantidadAVender:0.##}) supera el stock disponible ({item.MaximoDisponibleParaEstaLinea:0.##}).");
        }

        return await GuardarReservaLineasRecetaSoapAsync(receta, idLocalidad, idUsuario, marcarPorFacturar: true, nombreUsuario);
    }

    private const string ValidarSedeRecetaSql = $@"
            DECLARE @EmpresaSede INT, @SucursalContable INT;
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada})
            SELECT @EmpresaSede = sede.idEmpresa, @SucursalContable = sede.idSucursal
            FROM SedeAutorizada sede
            JOIN dbo.vt_ordenAtencion o ON o.ordenAten_idlocalidad = sede.loc_id
            WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl;

            IF @EmpresaSede IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -3;
                RETURN;
            END;
            ";

    private const string ValidarProductoRecetaSql = $@"
            DECLARE @ProductoValido bit = 0;
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada}),
                 CatalogoSede AS ({InventarioService.CatalogoSede})
            SELECT @ProductoValido = 1 FROM CatalogoSede WHERE CODIGO = @ProductoSolicitado;

            IF @ProductoSolicitado > 0 AND @ProductoValido = 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -3;
                RETURN;
            END;
            ";

    private async Task<(bool Exito, string Mensaje)> GuardarReservaLineasRecetaSoapAsync(
        FarmaciaRecetaSoapOrdenDto receta,
        int idLocalidad,
        int idUsuario,
        bool marcarPorFacturar,
        string? nombreUsuario)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || idLocalidad <= 0)
            return (false, "Sucursal o usuario no autorizado.");
        string despachador = string.IsNullOrWhiteSpace(nombreUsuario) ? "Farmacia" : nombreUsuario.Trim();

        const string sqlLinea = $@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            {ValidarSedeRecetaSql}
            {ValidarProductoRecetaSql}

            DECLARE @CodAnterior INT = 0;
            DECLARE @ReservadoAnterior DECIMAL(18,4) = 0;
            DECLARE @EstadoActual VARCHAR(30) = '';
            DECLARE @ObsActual NVARCHAR(300) = '';

            SELECT TOP 1
                @CodAnterior = ISNULL(med_idProdu, 0),
                @ReservadoAnterior = CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4)),
                @EstadoActual = ISNULL(NULLIF(LTRIM(RTRIM(med_estado)), ''), 'Por Entregar'),
                @ObsActual = ISNULL(med_observaciones, '')
            FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
            WHERE sec = @Sec AND med_id_orden = @IdOrden AND med_nhcl = @Nhcl;

            IF @EstadoActual NOT IN ('Por Entregar', 'Por Facturar', 'Administrado')
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @ResTagPos INT = CHARINDEX('[RES:', @ObsActual);
            IF @ResTagPos > 0
            BEGIN
                DECLARE @ResTagFin INT = CHARINDEX(']', @ObsActual, @ResTagPos);
                IF @ResTagFin > @ResTagPos + 5
                BEGIN
                    DECLARE @ResParsed DECIMAL(18,4) = TRY_CAST(SUBSTRING(@ObsActual, @ResTagPos + 5, @ResTagFin - @ResTagPos - 5) AS DECIMAL(18,4));
                    IF @ResParsed IS NOT NULL
                        SET @ReservadoAnterior = @ResParsed;
                END
            END

            -- Al enviar a Facturación (@MarcarPorFacturar = 1), mantenemos intacta la reserva original en stock_reservado
            -- hasta que Caja genere la factura (evita conflictos si el cliente decide llevarse todo en Caja).
            IF @MarcarPorFacturar = 1
            BEGIN
                DECLARE @CantAEnviar DECIMAL(18,4) = CASE WHEN @CantidadDeseada > 0 THEN @CantidadDeseada ELSE 0 END;
                UPDATE dbo.vt_medicinas
                SET med_idProdu = @NuevoCodProd,
                    med_cantidad1 = @CantAEnviar,
                    med_estado = 'Por Facturar',
                    med_observaciones = LEFT('Farmacia->Caja (' + CONVERT(VARCHAR(16), GETDATE(), 120) + '): ' + CAST(@CantAEnviar AS VARCHAR(20)) + ' a cobrar · ' + @Despachador + ' [RES:' + CAST(@ReservadoAnterior AS VARCHAR(20)) + ']', 240)
                WHERE sec = @Sec AND med_id_orden = @IdOrden AND med_nhcl = @Nhcl;

                COMMIT TRANSACTION;
                SELECT 1;
                RETURN;
            END

            -- 1. Si tenía reserva previa, liberarla primero
            IF @CodAnterior > 0 AND @ReservadoAnterior > 0
            BEGIN
                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = CASE WHEN ISNULL(stock_reservado, 0) - @ReservadoAnterior < 0 THEN 0 ELSE ISNULL(stock_reservado, 0) - @ReservadoAnterior END,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodAnterior AND id_sucursal = @SucursalContable AND id_empresa = @EmpresaSede;
            END

            -- 2. Reservar la nueva cantidad deseada (limitada al disponible real, sin descontar stock_actual ni Kardex)
            DECLARE @NuevoReservadoLinea DECIMAL(18,4) = 0;
            IF @NuevoCodProd > 0 AND @CantidadDeseada > 0
            BEGIN
                DECLARE @ControlaInvNuevo BIT = 1;
                SELECT TOP 1 @ControlaInvNuevo = CAST(ISNULL(INVENTARIO, 1) AS BIT)
                FROM dbo.PRODUCTO
                WHERE CODIGO = @NuevoCodProd;

                IF @ControlaInvNuevo = 0
                BEGIN
                    SET @NuevoReservadoLinea = @CantidadDeseada;
                END
                ELSE
                BEGIN
                    DECLARE @IdEmpresa INT, @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4);
                    DECLARE @StockVencido DECIMAL(18,4) = 0;
                    SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia},
                        @IdEmpresa = e.id_empresa,
                        @StockActual = e.stock_actual,
                        @StockReservado = ISNULL(e.stock_reservado, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @NuevoCodProd AND e.id_sucursal = @SucursalContable AND id_empresa = @EmpresaSede;

                    IF @IdEmpresa IS NOT NULL
                    BEGIN
                        DECLARE @Disp DECIMAL(18,4) = CASE WHEN @StockActual - @StockReservado - @StockVencido > 0 THEN @StockActual - @StockReservado - @StockVencido ELSE 0 END;
                        SET @NuevoReservadoLinea = CASE WHEN @Disp >= @CantidadDeseada THEN @CantidadDeseada ELSE @Disp END;

                        IF @NuevoReservadoLinea > 0
                        BEGIN
                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_reservado = @StockReservado + @NuevoReservadoLinea,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @NuevoCodProd AND id_sucursal = @SucursalContable AND id_empresa = @IdEmpresa;
                        END
                    END
                END
            END

            UPDATE dbo.vt_medicinas
            SET med_idProdu = @NuevoCodProd,
                med_cantidad1 = @NuevoReservadoLinea,
                med_estado = CASE WHEN @MarcarPorFacturar = 1 THEN 'Por Facturar' ELSE @EstadoActual END,
                med_observaciones = CASE
                    WHEN @MarcarPorFacturar = 1 THEN LEFT('Farmacia->Caja (' + CONVERT(VARCHAR(16), GETDATE(), 120) + '): ' + CAST(@NuevoReservadoLinea AS VARCHAR(20)) + ' en cola · ' + @Despachador, 240)
                    ELSE med_observaciones
                END
            WHERE sec = @Sec AND med_id_orden = @IdOrden AND med_nhcl = @Nhcl;

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            foreach (var item in receta.Items.Where(x => x.EstaEnCola))
            {
                decimal deseada = item.SeVende && item.CantidadAVender > 0 ? item.CantidadAVender : 0m;
                int resultado = await _db.ExecuteScalarAsync<int>(sqlLinea, new
                {
                    item.Sec,
                    UsuarioEmpresa = _session.IdUser,
                    ProductoSolicitado = item.CodigoProductoInt,
                    NuevoCodProd = item.CodigoProductoInt,
                    receta.IdOrden,
                    receta.Nhcl,
                    CantidadDeseada = deseada,
                    IdLocalidad = idLocalidad,
                    MarcarPorFacturar = marcarPorFacturar ? 1 : 0,
                    Despachador = despachador
                });
                if (resultado <= 0)
                    return (false, "La línea de receta o el producto no están disponibles para esta sucursal.");
            }

            if (marcarPorFacturar && receta.IdOrden > 0)
            {
                await _db.ExecuteAsync(
                    $@"WITH SedeAutorizada AS ({InventarioService.SedeAutorizada})
                    UPDATE o SET ordenAten_fechaProcesado = DATEADD(hour, -5, SYSUTCDATETIME())
                    FROM dbo.vt_ordenAtencion o JOIN SedeAutorizada sede ON sede.loc_id = o.ordenAten_idlocalidad
                    WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl;",
                    new { receta.IdOrden, receta.Nhcl, IdLocalidad = idLocalidad, UsuarioEmpresa = _session.IdUser });
            }

            _inventarioService.InvalidarCacheCatalogo();
            return marcarPorFacturar
                ? (true, $"Receta Orden #{await _folios.MostrarAsync("ORDEN", receta.IdOrden)} enviada a Facturación. Se mantiene la reserva original intacta hasta que se genere la factura.")
                : (true, $"Reserva en cola actualizada para la Receta de la Orden #{await _folios.MostrarAsync("ORDEN", receta.IdOrden)}. Las unidades no seleccionadas quedaron libres.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al actualizar reserva de receta de anamnesis Orden {IdOrden}", receta.IdOrden);
            return (false, $"No se pudo actualizar la reserva: {ex.Message}");
        }
    }

    public async Task<(bool Exito, string Mensaje)> CompletarVentaRecetaSoapAsync(
        FarmaciaRecetaSoapOrdenDto receta,
        int idLocalidad,
        int idUsuario,
        string nombreUsuario,
        string inicialesUsuario)
    {
        int sedeId = idLocalidad > 0 ? idLocalidad : 1;
        var pendientes = receta.Items.Where(x => x.EstaEnCola).ToList();
        if (pendientes.Count == 0)
            return (false, "Esta receta ya fue procesada previamente.");

        foreach (var item in pendientes.Where(x => x.SeVende && x.CantidadAVender > 0))
        {
            if (item.CodigoProductoInt <= 0)
                return (false, $"El medicamento '{item.NombreRecetado}' no está vinculado a un producto en stock. Vincúlalo o desmárcalo de la compra.");
            if (item.CantidadAVender > item.MaximoDisponibleParaEstaLinea)
                return (false, $"La cantidad a vender de '{item.NombreRecetado}' ({item.CantidadAVender:0.##}) supera el stock disponible ({item.MaximoDisponibleParaEstaLinea:0.##}).");
        }

        var cantidades = pendientes.ToDictionary(
            x => x.Sec,
            x => x.SeVende && x.CantidadAVender > 0 ? x.CantidadAVender : 0m);

        return await LiquidarLineasRecetaAsync(
            receta,
            pendientes,
            cantidades,
            sedeId,
            idUsuario,
            nombreUsuario,
            inicialesUsuario,
            referenciaTipo: "FARMACIA_RECETA",
            referenciaValor: $"ORDEN:{receta.IdOrden}",
            etiquetaOrigen: "Farmacia");
    }

    public async Task<(bool Exito, string Mensaje)> LiquidarRecetaPorFacturaAsync(
        int idOrden,
        IReadOnlyCollection<(int SecMedicina, int CodigoProducto, decimal CantidadFacturada)> itemsFacturados,
        int idLocalidad,
        int idUsuario,
        string nombreUsuario,
        string numeroFactura)
    {
        if (idOrden <= 0)
            return (false, "Orden inválida para liquidar farmacia.");

        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return (false, "Usuario no autorizado.");

        int sedeOrden = await _db.ExecuteScalarAsync<int>("""
            SELECT l.loc_id
            FROM dbo.vt_ordenAtencion o
            JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
            JOIN dbo.vt_usuarios u ON u.user_numero = @Usuario AND u.user_estado = 'A'
            WHERE o.ordenAten_id = @IdOrden AND ISNULL(l.loc_estado, 'A') = 'A'
              AND l.idEmpresa IS NOT NULL AND l.idSucursal IS NOT NULL AND
            """ + " " + AuthService.AlcanceLocalidadUsuario,
            new { IdOrden = idOrden, Usuario = idUsuario });
        if (sedeOrden <= 0)
            return (false, "La orden no tiene una sucursal autorizada para liquidar farmacia.");

        var ordenes = await ObtenerRecetasSoapColaAsync(sedeOrden, idOrden.ToString(), "PENDIENTE");
        var receta = ordenes.FirstOrDefault(x => x.IdOrden == idOrden);
        var pendientes = receta?.Items.Where(x => x.EstaEnCola).ToList() ?? [];

        var aplicadosConsulta = (await _db.QueryAsync<FarmaciaRecetaSoapItemDto>("""
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                ISNULL(NULLIF(RTRIM(mas.mas_nombre), ''), 'Paciente #' + CAST(ISNULL(m.med_nhcl, 0) AS VARCHAR(20))) AS Paciente,
                LTRIM(RTRIM(ISNULL(cli.pa_apellidos, '') + ' ' + ISNULL(cli.pa_nombres, ''))) AS Propietario,
                ISNULL(m.med_idProdu, 0) AS CodigoProductoInt,
                ISNULL(p.CODIGO_PRINCIPAL, '') AS CodigoPrincipal,
                COALESCE(NULLIF(LTRIM(RTRIM(m.med_otroMedicamento)), ''), NULLIF(LTRIM(RTRIM(ISNULL(p.NOMBRE, ''))), ''), 'Medicamento aplicado') AS NombreRecetado,
                ISNULL(p.NOMBRE, '') AS NombreProductoInventario,
                ISNULL(m.med_indicaciones, '') AS Indicaciones,
                CAST(ISNULL(m.med_cantidad, 0) AS DECIMAL(18,4)) AS CantidadRecetada,
                CAST(ISNULL(m.med_cantidad1, ISNULL(m.med_cantidad, 0)) AS DECIMAL(18,4)) AS CantidadReservadaLinea,
                CAST(ISNULL(m.med_cantidad1, ISNULL(m.med_cantidad, 0)) AS DECIMAL(18,4)) AS ReservadoRealLinea,
                'Administrado' AS Estado,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                'Bodega de la sucursal' AS Bodega
            FROM dbo.vt_medicinas m
            LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = m.med_id_orden
            LEFT JOIN dbo.vt_pacientes mas ON mas.mas_nhcl = m.med_nhcl
            LEFT JOIN dbo.vt_clientes cli ON cli.pa_codigo = COALESCE(mas.mas_idcliente, o.ordenAten_idcliente)
            LEFT JOIN dbo.PRODUCTO p ON p.CODIGO = m.med_idProdu
            WHERE m.med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(m.med_tipo, ''))) = 'C'
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), '') = 'Administrado'
              AND CAST(ISNULL(m.med_cantidad, 0) AS DECIMAL(18,4)) > 0;
            """, new { IdOrden = idOrden })).ToList();

        if (aplicadosConsulta.Count > 0)
        {
            pendientes.AddRange(aplicadosConsulta);
            receta ??= new FarmaciaRecetaSoapOrdenDto
            {
                IdOrden = idOrden,
                Nhcl = aplicadosConsulta[0].Nhcl,
                Paciente = aplicadosConsulta[0].Paciente,
                Propietario = aplicadosConsulta[0].Propietario,
                Items = pendientes
            };
        }

        if (receta is null || pendientes.Count == 0)
            return (true, "La orden no tenía medicamentos pendientes en cola de Farmacia ni aplicados en consulta.");

        var porSec = itemsFacturados
            .Where(x => x.SecMedicina > 0 && x.CantidadFacturada > 0)
            .GroupBy(x => x.SecMedicina)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.CantidadFacturada));

        var manualesPorProducto = itemsFacturados
            .Where(x => x.SecMedicina <= 0 && x.CodigoProducto > 0 && x.CantidadFacturada > 0)
            .GroupBy(x => x.CodigoProducto)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.CantidadFacturada));

        var cantidades = new Dictionary<int, decimal>();
        foreach (var item in pendientes)
        {
            if (porSec.TryGetValue(item.Sec, out var cantSec) && cantSec > 0)
            {
                cantidades[item.Sec] = cantSec;
            }
            else if (item.CodigoProductoInt > 0 && manualesPorProducto.TryGetValue(item.CodigoProductoInt, out var cantManual) && cantManual > 0)
            {
                bool hayOtraLineaMismoProducto = pendientes.Any(p =>
                    p.Sec != item.Sec &&
                    p.CodigoProductoInt == item.CodigoProductoInt &&
                    !cantidades.ContainsKey(p.Sec) &&
                    !porSec.ContainsKey(p.Sec));
                var asignar = hayOtraLineaMismoProducto
                    ? Math.Min(cantManual, Math.Max(item.CantidadRecetada, item.CantidadReservadaLinea))
                    : cantManual;
                cantidades[item.Sec] = asignar;
                manualesPorProducto[item.CodigoProductoInt] = cantManual - asignar;
            }
        }

        // Mantener en reserva las líneas de receta omitidas/eliminadas en facturación (no liberar ni marcar 'No Comprado');
        // si no se facturan, expirarán automáticamente a las 6 horas.
        var pendientesALiquidar = pendientes
            .Where(p => cantidades.TryGetValue(p.Sec, out var q) && q > 0)
            .ToList();

        if (pendientesALiquidar.Count == 0)
            return (true, "Sin ítems de receta liquidados en esta factura; las reservas pendientes se mantienen vigentes.");

        string refDoc = string.IsNullOrWhiteSpace(numeroFactura)
            ? $"ORDEN:{idOrden}"
            : $"FAC:{numeroFactura.Trim()}";

        return await LiquidarLineasRecetaAsync(
            receta,
            pendientesALiquidar,
            cantidades,
            sedeOrden,
            idUsuario,
            nombreUsuario,
            inicialesUsuario: "CAJ",
            referenciaTipo: "FACTURA_FARMACIA",
            referenciaValor: refDoc,
            etiquetaOrigen: string.IsNullOrWhiteSpace(numeroFactura) ? "Factura" : $"Factura {numeroFactura.Trim()}");
    }

    private async Task<(bool Exito, string Mensaje)> LiquidarLineasRecetaAsync(
        FarmaciaRecetaSoapOrdenDto receta,
        List<FarmaciaRecetaSoapItemDto> pendientes,
        Dictionary<int, decimal> cantidadesCompradas,
        int sedeId,
        int idUsuario,
        string nombreUsuario,
        string inicialesUsuario,
        string referenciaTipo,
        string referenciaValor,
        string etiquetaOrigen)
    {
        string despachador = string.IsNullOrWhiteSpace(nombreUsuario) ? "Farmacia" : nombreUsuario.Trim();
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || sedeId <= 0)
            return (false, "Sucursal o usuario no autorizado.");
        string iniciales = string.IsNullOrWhiteSpace(inicialesUsuario) ? "FAR" : inicialesUsuario.Trim();
        if (iniciales.Length > 5) iniciales = iniciales[..5];

        var itemsJson = System.Text.Json.JsonSerializer.Serialize(
            pendientes.Select(item =>
            {
                decimal cantComprada = cantidadesCompradas.TryGetValue(item.Sec, out var q) && q > 0 ? q : 0m;
                return new
                {
                    item.Sec,
                    ProductoSolicitado = item.CodigoProductoInt,
                    CodProdFinal = item.CodigoProductoInt,
                    CantidadComprada = cantComprada,
                    CodigoPrincipal = string.IsNullOrWhiteSpace(item.CodigoPrincipal) ? item.CodigoProductoInt.ToString() : item.CodigoPrincipal,
                    NombreProducto = string.IsNullOrWhiteSpace(item.NombreProductoInventario) ? item.NombreRecetado : item.NombreProductoInventario,
                    NombreRecetado = item.NombreRecetado ?? string.Empty,
                    item.PrecioUnitario,
                    UnidadMedida = item.UnidadMedida ?? string.Empty,
                    Bodega = item.Bodega ?? string.Empty,
                    Indicaciones = item.Indicaciones ?? string.Empty
                };
            }));

        const string sqlBatch = $@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @EmpresaSede INT, @SucursalContable INT;
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada})
            SELECT @EmpresaSede = sede.idEmpresa, @SucursalContable = sede.idSucursal
            FROM SedeAutorizada sede
            JOIN dbo.vt_ordenAtencion o ON o.ordenAten_idlocalidad = sede.loc_id
            WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl;

            IF @EmpresaSede IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -3 AS Ok, CAST(N'La orden o la sucursal no está autorizada.' AS NVARCHAR(400)) AS Mensaje, 0 AS Comprados, 0 AS Omitidos;
                RETURN;
            END;

            DECLARE @HoyEc DATE = CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE);
            DECLARE @Comprados INT = 0, @Omitidos INT = 0;

            DECLARE @Sec INT, @ProductoSolicitado INT, @CodProdFinal INT, @CantidadComprada DECIMAL(18,4),
                    @CodigoPrincipal VARCHAR(80), @NombreProducto NVARCHAR(300), @NombreRecetado NVARCHAR(300),
                    @PrecioUnitario DECIMAL(18,4), @UnidadMedida VARCHAR(60), @Bodega NVARCHAR(120), @Indicaciones NVARCHAR(400);

            DECLARE @ProductoValido BIT, @CodAnterior INT, @CantRecetada DECIMAL(18,4), @ReservadoAnterior DECIMAL(18,4),
                    @EstadoActual VARCHAR(30), @ObsActual NVARCHAR(300), @ResTagPos INT, @ResTagFin INT, @ResParsed DECIMAL(18,4),
                    @ControlaInvFinal BIT, @IdEmpresa INT, @StockActual DECIMAL(18,4), @StockReservadoRestante DECIMAL(18,4),
                    @CostoPromedio DECIMAL(18,4), @NuevoStock DECIMAL(18,4), @RestanteLote DECIMAL(18,4),
                    @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);

            DECLARE curRecLiq CURSOR LOCAL FAST_FORWARD FOR
                SELECT Sec, ProductoSolicitado, CodProdFinal, CantidadComprada, CodigoPrincipal,
                       NombreProducto, NombreRecetado, PrecioUnitario, UnidadMedida, Bodega, Indicaciones
                FROM OPENJSON(@ItemsJson) WITH (
                    Sec INT '$.Sec',
                    ProductoSolicitado INT '$.ProductoSolicitado',
                    CodProdFinal INT '$.CodProdFinal',
                    CantidadComprada DECIMAL(18,4) '$.CantidadComprada',
                    CodigoPrincipal VARCHAR(80) '$.CodigoPrincipal',
                    NombreProducto NVARCHAR(300) '$.NombreProducto',
                    NombreRecetado NVARCHAR(300) '$.NombreRecetado',
                    PrecioUnitario DECIMAL(18,4) '$.PrecioUnitario',
                    UnidadMedida VARCHAR(60) '$.UnidadMedida',
                    Bodega NVARCHAR(120) '$.Bodega',
                    Indicaciones NVARCHAR(400) '$.Indicaciones'
                )
                ORDER BY CodProdFinal, Sec;

            OPEN curRecLiq;
            FETCH NEXT FROM curRecLiq INTO @Sec, @ProductoSolicitado, @CodProdFinal, @CantidadComprada, @CodigoPrincipal,
                @NombreProducto, @NombreRecetado, @PrecioUnitario, @UnidadMedida, @Bodega, @Indicaciones;

            WHILE @@FETCH_STATUS = 0
            BEGIN
                SET @ProductoValido = 0;
                SET @CodAnterior = 0;
                SET @CantRecetada = 0;
                SET @ReservadoAnterior = 0;
                SET @EstadoActual = '';
                SET @ObsActual = '';
                SET @ControlaInvFinal = 1;
                SET @IdEmpresa = NULL;
                SET @StockActual = 0;
                SET @StockReservadoRestante = 0;
                SET @CostoPromedio = 0;
                SET @NuevoStock = 0;
                SET @RestanteLote = 0;
                SET @IdLote = NULL;
                SET @DispLote = 0;
                SET @TomarLote = 0;
                SET @ResTagPos = 0;
                SET @ResTagFin = 0;
                SET @ResParsed = NULL;

                WITH SedeAutorizada AS ({InventarioService.SedeAutorizada}),
                     CatalogoSede AS ({InventarioService.CatalogoSede})
                SELECT @ProductoValido = 1 FROM CatalogoSede WHERE CODIGO = @ProductoSolicitado;

                IF @ProductoSolicitado > 0 AND @ProductoValido = 0
                BEGIN
                    CLOSE curRecLiq;
                    DEALLOCATE curRecLiq;
                    ROLLBACK TRANSACTION;
                    SELECT -3 AS Ok, CAST(N'La orden o el producto no están disponibles para esta sucursal.' AS NVARCHAR(400)) AS Mensaje, 0 AS Comprados, 0 AS Omitidos;
                    RETURN;
                END

                SELECT TOP 1
                    @CodAnterior = ISNULL(med_idProdu, 0),
                    @CantRecetada = CAST(ISNULL(med_cantidad, 0) AS DECIMAL(18,4)),
                    @ReservadoAnterior = CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4)),
                    @EstadoActual = ISNULL(NULLIF(LTRIM(RTRIM(med_estado)), ''), 'Por Entregar'),
                    @ObsActual = ISNULL(med_observaciones, '')
                FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
                WHERE sec = @Sec AND med_id_orden = @IdOrden AND med_nhcl = @Nhcl;

                IF @EstadoActual IN ('Por Entregar', 'Por Facturar', 'Administrado')
                BEGIN
                    SET @ResTagPos = CHARINDEX('[RES:', @ObsActual);
                    IF @ResTagPos > 0
                    BEGIN
                        SET @ResTagFin = CHARINDEX(']', @ObsActual, @ResTagPos);
                        IF @ResTagFin > @ResTagPos + 5
                        BEGIN
                            SET @ResParsed = TRY_CAST(SUBSTRING(@ObsActual, @ResTagPos + 5, @ResTagFin - @ResTagPos - 5) AS DECIMAL(18,4));
                            IF @ResParsed IS NOT NULL
                                SET @ReservadoAnterior = @ResParsed;
                        END
                    END

                    IF @CodAnterior > 0 AND @ReservadoAnterior > 0
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN ISNULL(stock_reservado, 0) - @ReservadoAnterior < 0 THEN 0 ELSE ISNULL(stock_reservado, 0) - @ReservadoAnterior END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodAnterior AND id_sucursal = @SucursalContable AND id_empresa = @EmpresaSede;
                    END

                    IF @CodProdFinal > 0
                        SELECT TOP 1 @ControlaInvFinal = CAST(ISNULL(INVENTARIO, 1) AS BIT) FROM dbo.PRODUCTO WHERE CODIGO = @CodProdFinal;

                    IF @CodProdFinal > 0 AND @CantidadComprada > 0 AND @ControlaInvFinal = 1
                    BEGIN
                        DECLARE @StockVencido DECIMAL(18,4) = 0;
                        SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia},
                            @IdEmpresa = e.id_empresa,
                            @StockActual = e.stock_actual,
                            @StockReservadoRestante = ISNULL(e.stock_reservado, 0),
                            @CostoPromedio = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodProdFinal AND e.id_sucursal = @SucursalContable AND e.id_empresa = @EmpresaSede;

                        IF @IdEmpresa IS NULL OR (@StockActual - @StockReservadoRestante - @StockVencido) < @CantidadComprada
                        BEGIN
                            CLOSE curRecLiq;
                            DEALLOCATE curRecLiq;
                            ROLLBACK TRANSACTION;
                            SELECT -2 AS Ok, CAST(CONCAT(N'Stock insuficiente (sin contar lotes vencidos) al procesar ''', @NombreRecetado, N'''.') AS NVARCHAR(400)) AS Mensaje, 0 AS Comprados, 0 AS Omitidos;
                            RETURN;
                        END

                        SET @NuevoStock = @StockActual - @CantidadComprada;

                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_actual = @NuevoStock,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdFinal
                          AND id_sucursal = @SucursalContable
                          AND id_empresa = @IdEmpresa;

                        SET @RestanteLote = @CantidadComprada;
                        WHILE @RestanteLote > 0
                        BEGIN
                            SET @IdLote = NULL;
                            SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                            FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                            WHERE l.codigo_producto = @CodProdFinal
                              AND l.id_sucursal = @SucursalContable
                              AND l.id_empresa = @IdEmpresa
                              AND l.cantidad_disponible > 0
                              AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= @HoyEc)
                            ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                            IF @IdLote IS NULL BREAK;

                            SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                            UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                            SET cantidad_disponible = cantidad_disponible - @TomarLote
                            WHERE id_lote = @IdLote;

                            SET @RestanteLote = @RestanteLote - @TomarLote;
                        END

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdFinal, @IdEmpresa, @SucursalContable, 'SALIDA',
                            @CantidadComprada, @CostoPromedio, ROUND(@CantidadComprada * @CostoPromedio, 4), @NuevoStock, ROUND(@NuevoStock * @CostoPromedio, 4),
                            'PROMEDIO', @ReferenciaTipo, LEFT(@ReferenciaValor, 100), @IdUsuario, SYSUTCDATETIME(),
                            @EtiquetaOrigen + ' Receta SOAP Orden #' + CAST(@IdOrden AS VARCHAR(20)) + ' NHCL #' + CAST(@Nhcl AS VARCHAR(20)) +
                            ' · Comprado: ' + CAST(@CantidadComprada AS VARCHAR(20)) + ' de ' + CAST(@CantRecetada AS VARCHAR(20)) + ' recetado' +
                            CASE WHEN ISNULL(@Bodega, '') <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END +
                            ' · Responsable: ' + @Despachador
                        );

                        INSERT INTO dbo.hvt_cabMonitoreoMedBC (
                            ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                            indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                            via, origen, iniciales, funcion, funcionario, estado, grupo, modulo,
                            med_iva, med_iddinamics, med_medida, med_bodega, observaciones
                        ) VALUES (
                            @IdOrden, @Nhcl, CONVERT(VARCHAR(5), DATEADD(hour, -5, SYSUTCDATETIME()), 108), CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS date), @CodigoPrincipal, @PrecioUnitario, CAST(@NuevoStock AS INT),
                            @Indicaciones, @CantidadComprada, @IdUsuario, @IdLocalidad, @NombreProducto,
                            'RECETA SOAP', 'F', @Iniciales,
                            CASE WHEN @ReferenciaTipo = 'FACTURA_FARMACIA' THEN 'Factura' ELSE 'Farmacia' END,
                            @Despachador, 'A', 'ENTREGADO', 'VentaFarmacia',
                            'IVA0', CAST(@CodProdFinal AS VARCHAR(50)), @UnidadMedida, @Bodega,
                            'Receta SOAP Orden #' + CAST(@IdOrden AS VARCHAR(20)) + ' · ' + @PacienteRef
                        );
                    END

                    DECLARE @NuevoEstado VARCHAR(15) = CASE
                        WHEN @CantidadComprada <= 0 THEN 'No Comprado'
                        WHEN @CantidadComprada < @CantRecetada THEN 'Parcial'
                        ELSE 'Entregado'
                    END;

                    DECLARE @ObsFinal VARCHAR(240) = LEFT(@EtiquetaOrigen + ' (' + CONVERT(VARCHAR(16), DATEADD(hour, -5, SYSUTCDATETIME()), 120) + '): comprado ' +
                        CAST(@CantidadComprada AS VARCHAR(20)) + ' de ' + CAST(@CantRecetada AS VARCHAR(20)) + ' · ' + @Despachador, 240);

                    UPDATE dbo.vt_medicinas
                    SET med_idProdu = @CodProdFinal,
                        med_cantidad1 = @CantidadComprada,
                        med_estado = @NuevoEstado,
                        med_utilizado = 1,
                        med_observaciones = @ObsFinal
                    WHERE sec = @Sec AND med_id_orden = @IdOrden AND med_nhcl = @Nhcl;

                    IF @CantidadComprada > 0 SET @Comprados = @Comprados + 1;
                    ELSE SET @Omitidos = @Omitidos + 1;
                END

                FETCH NEXT FROM curRecLiq INTO @Sec, @ProductoSolicitado, @CodProdFinal, @CantidadComprada, @CodigoPrincipal,
                    @NombreProducto, @NombreRecetado, @PrecioUnitario, @UnidadMedida, @Bodega, @Indicaciones;
            END
            CLOSE curRecLiq;
            DEALLOCATE curRecLiq;

            COMMIT TRANSACTION;
            SELECT 1 AS Ok, CAST(N'' AS NVARCHAR(400)) AS Mensaje, @Comprados AS Comprados, @Omitidos AS Omitidos;";

        try
        {
            var res = await _db.QueryFirstOrDefaultAsync<(int Ok, string? Mensaje, int Comprados, int Omitidos)>(sqlBatch, new
            {
                ItemsJson = itemsJson,
                UsuarioEmpresa = _session.IdUser,
                IdOrden = receta.IdOrden,
                Nhcl = receta.Nhcl,
                IdLocalidad = sedeId,
                IdUsuario = idUsuario > 0 ? idUsuario : 1,
                Despachador = despachador,
                Iniciales = iniciales,
                ReferenciaTipo = referenciaTipo,
                ReferenciaValor = referenciaValor,
                EtiquetaOrigen = etiquetaOrigen,
                PacienteRef = $"{receta.Paciente} ({receta.Propietario})"
            });

            if (res.Ok <= 0)
                return (false, res.Mensaje ?? "No se pudo liquidar la receta en esta sucursal.");

            _inventarioService.InvalidarCacheCatalogo();
            return (true, $"Receta de anamnesis de la orden #{await _folios.MostrarAsync("ORDEN", receta.IdOrden)} completada: {res.Comprados} medicamento(s) descargados del Kardex, {res.Omitidos} no comprados (reserva liberada).");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al liquidar receta de anamnesis Orden {IdOrden}", receta.IdOrden);
            return (false, $"Error al procesar la receta: {ex.Message}");
        }
    }
}
