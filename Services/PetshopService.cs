using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IPetshopService
{
    Task EnsureSchemaAsync();
    Task<bool> TieneModuloPetshopActivoEmpresaAsync(int idEmpresa);
    Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesWebAsync();
    Task<List<PetshopCategoriaDto>> ObtenerCategoriasAsync(int idLocalidad);
    Task<PetshopConfigSucursalDto> ObtenerConfigSucursalAsync(int idLocalidad);
    Task<PetshopConfigSucursalDto?> ObtenerConfigSucursalEmpresaAsync(int idEmpresa, int idLocalidad);
    Task<(bool Exito, string Mensaje)> GuardarConfigSucursalAsync(PetshopConfigSucursalDto config);
    Task<List<PetshopProductoDto>> ObtenerCatalogoAdminAsync(int idLocalidad, string? buscar = null, int? idCategoria = null, string filtroEstado = "TODOS");
    Task<List<PetshopProductoDto>> ObtenerCatalogoMovilAsync(int idEmpresa, int idLocalidad, string? buscar = null, int? idCategoria = null);
    Task<List<PetshopConfigSucursalDto>> ObtenerSucursalesMovilAsync(int idEmpresa);
    Task<(bool Exito, string Mensaje)> GuardarProductoPetshopAsync(int idLocalidad, PetshopProductoGuardarRequest req);
    Task<(bool Exito, string Mensaje)> TogglePublicadoAsync(int idLocalidad, int codigoProducto, bool publicado);
    Task<(bool Exito, string Mensaje)> ToggleAgotadoManualAsync(int idLocalidad, int codigoProducto, bool agotado);
    Task<(bool Exito, string Mensaje, string? FotoNombre)> GuardarFotoProductoAsync(int idLocalidad, int codigoProducto, string nombreArchivo, byte[] contenido);
    Task<(bool Exito, string Mensaje)> EliminarFotoProductoAsync(int idLocalidad, int codigoProducto);
    (string Ruta, string ContentType)? ResolverRutaFotoFisica(int idEmpresa, string? fotoNombre);
    Task<string?> ObtenerFotoNombreProductoMovilAsync(int idEmpresa, int idLocalidad, int codigoProducto);
    Task<List<PetshopClienteBusquedaDto>> BuscarClientesWebAsync(string filtro);
    Task<PetshopResultadoOperacionDto> CrearPedidoAsync(int idEmpresa, PetshopCrearPedidoRequest req, int? idUsuarioCreo = null);
    Task<List<PetshopPedidoResumenDto>> ObtenerPedidosWebAsync(int? idLocalidad, string? estado = null, string? buscar = null);
    Task<PetshopPedidoResumenDto?> ObtenerPedidoPorIdAsync(int idPedido);
    Task<List<PetshopPedidoResumenDto>> ObtenerPedidosParaFacturarAsync(string? buscar = null, int? idPedido = null);
    Task<List<PetshopPedidoResumenDto>> ObtenerPedidosMovilAsync(int idEmpresa, int idCliente);
    Task<(bool Exito, string Mensaje)> ActualizarEstadoPedidoAsync(int idPedido, string nuevoEstado);
    Task<PetshopResultadoOperacionDto> CancelarPedidoAsync(int idPedido, string canceladoPor, string? motivo, int? idEmpresaForzada = null, int? idClienteForzado = null, int? idUsuario = null);
    Task<(bool Exito, string Mensaje)> LiquidarPedidoPorFacturaAsync(
        int idPedido,
        IReadOnlyCollection<(int IdDetalle, int CodigoProducto, decimal CantidadFacturada)> itemsFacturados,
        int codFactura,
        string numeroFactura,
        int idUsuario,
        string nombreUsuario);
}

public sealed class PetshopService : IPetshopService
{
    public const int MaxFotoBytes = 3 * 1024 * 1024;
    private static readonly HashSet<string> ModalidadesConfig = new(StringComparer.OrdinalIgnoreCase) { "TIENDA", "DOMICILIO", "AMBAS" };
    private static readonly HashSet<string> ModalidadesPedido = new(StringComparer.OrdinalIgnoreCase) { "TIENDA", "DOMICILIO" };
    private static readonly HashSet<string> MetodosPago = new(StringComparer.OrdinalIgnoreCase) { "EFECTIVO", "TARJETA", "TRANSFERENCIA", "DEUNA" };
    private static readonly HashSet<string> EstadosAvance = new(StringComparer.OrdinalIgnoreCase) { "RESERVADO", "EN_PREPARACION", "LISTO_RETIRO", "EN_CAMINO" };

    private static volatile bool _schemaListo;
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);

    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly IAuthService _auth;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<PetshopService> _logger;
    private readonly NotificacionClinicaHub? _notificacionHub;

    public PetshopService(
        ISqlDataService db,
        SessionStateService session,
        IAuthService auth,
        IWebHostEnvironment env,
        ILogger<PetshopService> logger,
        NotificacionClinicaHub? notificacionHub = null)
    {
        _db = db;
        _session = session;
        _auth = auth;
        _env = env;
        _logger = logger;
        _notificacionHub = notificacionHub;
    }

    private sealed record SedeEmpresaRow(int IdLocalidad, int IdEmpresa, int IdSucursal, string Nombre, string Direccion, string Telefono);

    private sealed class ProductoPetshopRow
    {
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public int? IdCategoria { get; set; }
        public string Categoria { get; set; } = string.Empty;
        public string Subcategoria { get; set; } = string.Empty;
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal FactorConversion { get; set; } = 1m;
        public decimal PrecioUnitario { get; set; }
        public string? CodigoImpuestoSri { get; set; }
        public string? PorcentajeImpuestoRaw { get; set; }
        public bool ManejaInventario { get; set; }
        public decimal StockActual { get; set; }
        public decimal StockReservado { get; set; }
        public bool Publicado { get; set; }
        public bool AgotadoManual { get; set; }
        public string? ModalidadOverride { get; set; }
        public string? DescripcionPetshop { get; set; }
        public string? FotoNombre { get; set; }
    }

    private sealed class ProductoValidacionRow
    {
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public decimal PrecioUnitario { get; set; }
        public string? CodigoImpuestoSri { get; set; }
        public string? PorcentajeImpuestoRaw { get; set; }
        public string? UnidadMedida { get; set; }
        public decimal FactorConversion { get; set; } = 1m;
        public bool ManejaInventario { get; set; }
        public bool Publicado { get; set; }
        public bool AgotadoManual { get; set; }
        public string? ModalidadOverride { get; set; }
    }

    private sealed class ClienteRow
    {
        public int IdCliente { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Identificacion { get; set; }
        public string? Telefono { get; set; }
        public string? Correo { get; set; }
        public string? Direccion { get; set; }
    }

    public async Task EnsureSchemaAsync()
    {
        if (_schemaListo) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (_schemaListo) return;
            const string sql = """
                IF OBJECT_ID(N'dbo.vt_petshop_config', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_petshop_config (
                        IdConfig INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdEmpresa INT NOT NULL,
                        IdLocalidad INT NOT NULL,
                        Activo BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Activo DEFAULT (1),
                        ModalidadEntrega VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_config_Mod DEFAULT ('AMBAS'),
                        CostoEnvio DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_config_Envio DEFAULT (0),
                        PermiteEfectivo BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Efec DEFAULT (1),
                        PermiteTarjeta BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Tarj DEFAULT (1),
                        PermiteTransferencia BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Transf DEFAULT (1),
                        PermiteDeuna BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Deuna DEFAULT (1),
                        DatosTransferencia NVARCHAR(500) NULL,
                        DatosDeuna NVARCHAR(300) NULL,
                        ObservacionesTienda NVARCHAR(500) NULL,
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_config_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        IdUsuarioModifica INT NULL,
                        CONSTRAINT UQ_vt_petshop_config_EmpLoc UNIQUE (IdEmpresa, IdLocalidad)
                    );
                END;

                IF OBJECT_ID(N'dbo.vt_petshop_producto', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_petshop_producto (
                        IdPetshopProducto INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdEmpresa INT NOT NULL,
                        IdLocalidad INT NOT NULL,
                        CodigoProducto INT NOT NULL,
                        Publicado BIT NOT NULL CONSTRAINT DF_vt_petshop_prod_Pub DEFAULT (0),
                        AgotadoManual BIT NOT NULL CONSTRAINT DF_vt_petshop_prod_Agot DEFAULT (0),
                        ModalidadOverride VARCHAR(20) NULL,
                        DescripcionPetshop NVARCHAR(1000) NULL,
                        FotoNombre NVARCHAR(260) NULL,
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_prod_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        IdUsuarioModifica INT NULL,
                        CONSTRAINT UQ_vt_petshop_prod_EmpLocCod UNIQUE (IdEmpresa, IdLocalidad, CodigoProducto)
                    );
                END;

                IF OBJECT_ID(N'dbo.vt_petshop_pedido', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_petshop_pedido (
                        IdPedido INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        FolioEmpresa BIGINT NOT NULL,
                        IdEmpresa INT NOT NULL,
                        IdLocalidad INT NOT NULL,
                        IdSucursalInventario INT NOT NULL,
                        IdCliente INT NOT NULL,
                        ClienteNombre NVARCHAR(200) NOT NULL,
                        ClienteIdentificacion NVARCHAR(25) NULL,
                        ClienteTelefono NVARCHAR(50) NULL,
                        ClienteCorreo NVARCHAR(200) NULL,
                        ModalidadEntrega VARCHAR(20) NOT NULL,
                        DireccionEntrega NVARCHAR(400) NULL,
                        ReferenciaEntrega NVARCHAR(300) NULL,
                        MetodoPago VARCHAR(25) NOT NULL,
                        CostoEnvio DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Envio DEFAULT (0),
                        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Sub DEFAULT (0),
                        TotalIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Iva DEFAULT (0),
                        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Tot DEFAULT (0),
                        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_petshop_ped_Est DEFAULT ('RESERVADO'),
                        Origen VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_ped_Orig DEFAULT ('MOVIL'),
                        ObservacionesCliente NVARCHAR(500) NULL,
                        MotivoCancelacion NVARCHAR(300) NULL,
                        CanceladoPor VARCHAR(20) NULL,
                        IdUsuarioCancelo INT NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_ped_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_ped_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaFacturado DATETIME2 NULL,
                        CodFactura INT NULL,
                        NumeroFactura VARCHAR(50) NULL,
                        IdUsuarioFacturo INT NULL,
                        IdUsuarioCreo INT NULL,
                        CONSTRAINT UQ_vt_petshop_pedido_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
                    );
                    CREATE INDEX IX_vt_petshop_pedido_EmpLocEstado
                        ON dbo.vt_petshop_pedido (IdEmpresa, IdLocalidad, Estado, FechaCreacion DESC);
                END;

                IF OBJECT_ID(N'dbo.vt_petshop_pedido_det', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_petshop_pedido_det (
                        IdDetalle INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdPedido INT NOT NULL CONSTRAINT FK_vt_petshop_pedido_det_Pedido REFERENCES dbo.vt_petshop_pedido(IdPedido),
                        CodigoProducto INT NOT NULL,
                        CodigoPrincipal NVARCHAR(70) NULL,
                        NombreProducto NVARCHAR(1000) NOT NULL,
                        ManejaInventario BIT NOT NULL,
                        UnidadMedida VARCHAR(30) NULL,
                        Cantidad DECIMAL(18,4) NOT NULL,
                        CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Res DEFAULT (0),
                        FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Factor DEFAULT (1),
                        PorPaquete BIT NOT NULL CONSTRAINT DF_vt_petshop_det_PorPaq DEFAULT (0),
                        PrecioUnitario DECIMAL(18,4) NOT NULL,
                        TarifaIva DECIMAL(5,2) NOT NULL CONSTRAINT DF_vt_petshop_det_TarIva DEFAULT (0),
                        CodigoImpuestoSri VARCHAR(10) NOT NULL CONSTRAINT DF_vt_petshop_det_CodImp DEFAULT ('2'),
                        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Sub DEFAULT (0),
                        ValorIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Iva DEFAULT (0),
                        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Tot DEFAULT (0),
                        EstadoLinea VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_det_Est DEFAULT ('RESERVADO')
                    );
                    CREATE INDEX IX_vt_petshop_pedido_det_Pedido
                        ON dbo.vt_petshop_pedido_det (IdPedido);
                END;

                IF COL_LENGTH(N'dbo.vt_petshop_pedido_det', N'FactorConversion') IS NULL
                    ALTER TABLE dbo.vt_petshop_pedido_det ADD FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Factor DEFAULT (1);
                IF COL_LENGTH(N'dbo.vt_petshop_pedido_det', N'PorPaquete') IS NULL
                    ALTER TABLE dbo.vt_petshop_pedido_det ADD PorPaquete BIT NOT NULL CONSTRAINT DF_vt_petshop_det_PorPaq DEFAULT (0);
                """;
            await _db.ExecuteAsync(sql);
            _schemaListo = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }

    public async Task<bool> TieneModuloPetshopActivoEmpresaAsync(int idEmpresa)
    {
        if (idEmpresa <= 0) return false;
        var row = await _db.QueryFirstOrDefaultAsync<(string Plan, bool Petshop, DateTime? VigenciaHasta)?>(
            """
            SELECT TOP (1) RTRIM(ISNULL([Plan], '')) AS [Plan],
                   ISNULL(Petshop, 0) AS Petshop,
                   VigenciaHasta
            FROM dbo.VT_SUSCRIPCION_COMPRA WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND Estado = 'Activa'
            ORDER BY Fecha DESC;
            """,
            new { IdEmpresa = idEmpresa });

        // Empresas anteriores sin fila de suscripción conservan acceso completo.
        if (row is null) return true;
        if (row.Value.VigenciaHasta.HasValue && row.Value.VigenciaHasta.Value <= DateTime.UtcNow)
            return false;

        return string.Equals(row.Value.Plan, "hospital", StringComparison.OrdinalIgnoreCase) || row.Value.Petshop;
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesWebAsync()
    {
        if (!_session.IsAuthenticated) return [];
        return await _auth.ObtenerLocalidadesUsuarioAsync(soloEmpresa: true);
    }

    public async Task<List<PetshopCategoriaDto>> ObtenerCategoriasAsync(int idLocalidad)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return [];
        const string sql = """
            SELECT DISTINCT pt.IDTIPOPRODUCTO AS Id, RTRIM(ISNULL(pt.DESCRIPCION, '')) AS Nombre
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            WHERE p.IDEMPRESA = @IdEmpresa
              AND ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
              AND NULLIF(LTRIM(RTRIM(pt.DESCRIPCION)), '') IS NOT NULL
            ORDER BY Nombre;
            """;
        return (await _db.QueryAsync<PetshopCategoriaDto>(sql, new { sede.IdEmpresa })).ToList();
    }

    public async Task<PetshopConfigSucursalDto> ObtenerConfigSucursalAsync(int idLocalidad)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return new PetshopConfigSucursalDto { IdLocalidad = idLocalidad };
        return await ObtenerConfigSucursalEmpresaAsync(sede.IdEmpresa, sede.IdLocalidad)
            ?? CrearConfigDefault(sede);
    }

    public async Task<PetshopConfigSucursalDto?> ObtenerConfigSucursalEmpresaAsync(int idEmpresa, int idLocalidad)
    {
        await EnsureSchemaAsync();
        const string sql = """
            SELECT
                ISNULL(c.IdConfig, 0) AS IdConfig,
                l.idEmpresa AS IdEmpresa,
                CAST(l.loc_id AS int) AS IdLocalidad,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(l.loc_direccion, '')) AS DireccionSucursal,
                RTRIM(ISNULL(l.loc_telefono, '')) AS TelefonoSucursal,
                ISNULL(c.Activo, 1) AS Activo,
                ISNULL(NULLIF(RTRIM(c.ModalidadEntrega), ''), 'AMBAS') AS ModalidadEntrega,
                ISNULL(c.CostoEnvio, 0) AS CostoEnvio,
                ISNULL(c.PermiteEfectivo, 1) AS PermiteEfectivo,
                ISNULL(c.PermiteTarjeta, 1) AS PermiteTarjeta,
                ISNULL(c.PermiteTransferencia, 1) AS PermiteTransferencia,
                ISNULL(c.PermiteDeuna, 1) AS PermiteDeuna,
                c.DatosTransferencia,
                c.DatosDeuna,
                c.ObservacionesTienda,
                c.FechaActualizacion,
                (SELECT COUNT(*) FROM dbo.vt_petshop_producto pp WITH (NOLOCK)
                 WHERE pp.IdEmpresa = l.idEmpresa AND pp.IdLocalidad = CAST(l.loc_id AS int) AND pp.Publicado = 1) AS CantidadPublicados
            FROM dbo.vt_localidades l WITH (NOLOCK)
            LEFT JOIN dbo.vt_petshop_config c WITH (NOLOCK)
                ON c.IdEmpresa = l.idEmpresa AND c.IdLocalidad = CAST(l.loc_id AS int)
            WHERE l.idEmpresa = @IdEmpresa
              AND CAST(l.loc_id AS int) = @IdLocalidad
              AND ISNULL(l.loc_estado, 'A') = 'A';
            """;
        return await _db.QueryFirstOrDefaultAsync<PetshopConfigSucursalDto>(sql, new { IdEmpresa = idEmpresa, IdLocalidad = idLocalidad });
    }

    public async Task<(bool Exito, string Mensaje)> GuardarConfigSucursalAsync(PetshopConfigSucursalDto config)
    {
        var sede = await ResolverSedeWebAsync(config.IdLocalidad);
        if (sede is null) return (false, "Sucursal no autorizada para tu empresa.");

        var modalidad = NormalizarModalidadConfig(config.ModalidadEntrega);
        if (config.CostoEnvio < 0) return (false, "El costo de envío no puede ser negativo.");
        if (config.Activo && !config.PermiteEfectivo && !config.PermiteTarjeta && !config.PermiteTransferencia && !config.PermiteDeuna)
            return (false, "Activa al menos un método de pago para la tienda.");

        await EnsureSchemaAsync();
        const string sql = """
            SET XACT_ABORT ON;
            MERGE dbo.vt_petshop_config WITH (HOLDLOCK) AS target
            USING (SELECT @IdEmpresa AS IdEmpresa, @IdLocalidad AS IdLocalidad) AS src
               ON target.IdEmpresa = src.IdEmpresa AND target.IdLocalidad = src.IdLocalidad
            WHEN MATCHED THEN UPDATE SET
                Activo = @Activo,
                ModalidadEntrega = @ModalidadEntrega,
                CostoEnvio = @CostoEnvio,
                PermiteEfectivo = @PermiteEfectivo,
                PermiteTarjeta = @PermiteTarjeta,
                PermiteTransferencia = @PermiteTransferencia,
                PermiteDeuna = @PermiteDeuna,
                DatosTransferencia = @DatosTransferencia,
                DatosDeuna = @DatosDeuna,
                ObservacionesTienda = @ObservacionesTienda,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                IdUsuarioModifica = @IdUsuario
            WHEN NOT MATCHED THEN INSERT (
                IdEmpresa, IdLocalidad, Activo, ModalidadEntrega, CostoEnvio,
                PermiteEfectivo, PermiteTarjeta, PermiteTransferencia, PermiteDeuna,
                DatosTransferencia, DatosDeuna, ObservacionesTienda, FechaActualizacion, IdUsuarioModifica
            ) VALUES (
                @IdEmpresa, @IdLocalidad, @Activo, @ModalidadEntrega, @CostoEnvio,
                @PermiteEfectivo, @PermiteTarjeta, @PermiteTransferencia, @PermiteDeuna,
                @DatosTransferencia, @DatosDeuna, @ObservacionesTienda, DATEADD(hour, -5, SYSUTCDATETIME()), @IdUsuario
            );
            """;

        await _db.ExecuteAsync(sql, new
        {
            sede.IdEmpresa,
            sede.IdLocalidad,
            config.Activo,
            ModalidadEntrega = modalidad,
            CostoEnvio = Math.Round(config.CostoEnvio, 2),
            config.PermiteEfectivo,
            config.PermiteTarjeta,
            config.PermiteTransferencia,
            config.PermiteDeuna,
            DatosTransferencia = LimpiarNullable(config.DatosTransferencia, 500),
            DatosDeuna = LimpiarNullable(config.DatosDeuna, 300),
            ObservacionesTienda = LimpiarNullable(config.ObservacionesTienda, 500),
            IdUsuario = _session.IdUser
        });

        return (true, $"Configuración de Petshop guardada para {sede.Nombre}.");
    }

    public async Task<List<PetshopProductoDto>> ObtenerCatalogoAdminAsync(
        int idLocalidad, string? buscar = null, int? idCategoria = null, string filtroEstado = "TODOS")
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return [];
        await EnsureSchemaAsync();

        var config = await ObtenerConfigSucursalEmpresaAsync(sede.IdEmpresa, sede.IdLocalidad) ?? CrearConfigDefault(sede);
        var items = await ConsultarProductosAsync(sede.IdEmpresa, sede.IdLocalidad, sede.IdSucursal, config.ModalidadEntrega, soloPublicados: false, buscar, idCategoria);

        return filtroEstado?.ToUpperInvariant() switch
        {
            "PUBLICADOS" => items.Where(x => x.Publicado).ToList(),
            "NO_PUBLICADOS" => items.Where(x => !x.Publicado).ToList(),
            "OUT_OF_STOCK" => items.Where(x => x.OutOfStock).ToList(),
            "AGOTADO_MANUAL" => items.Where(x => x.AgotadoManual).ToList(),
            "SIN_INVENTARIO" => items.Where(x => !x.ManejaInventario).ToList(),
            _ => items
        };
    }

    public async Task<List<PetshopProductoDto>> ObtenerCatalogoMovilAsync(
        int idEmpresa, int idLocalidad, string? buscar = null, int? idCategoria = null)
    {
        if (!await TieneModuloPetshopActivoEmpresaAsync(idEmpresa))
            return [];
        await EnsureSchemaAsync();

        var sede = await ObtenerSedeEmpresaAsync(idEmpresa, idLocalidad);
        if (sede is null) return [];

        var config = await ObtenerConfigSucursalEmpresaAsync(idEmpresa, idLocalidad);
        if (config is null || !config.Activo) return [];

        return await ConsultarProductosAsync(idEmpresa, idLocalidad, sede.IdSucursal, config.ModalidadEntrega, soloPublicados: true, buscar, idCategoria);
    }

    public async Task<List<PetshopConfigSucursalDto>> ObtenerSucursalesMovilAsync(int idEmpresa)
    {
        if (!await TieneModuloPetshopActivoEmpresaAsync(idEmpresa))
            return [];
        await EnsureSchemaAsync();

        const string sql = """
            SELECT
                ISNULL(c.IdConfig, 0) AS IdConfig,
                l.idEmpresa AS IdEmpresa,
                CAST(l.loc_id AS int) AS IdLocalidad,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(l.loc_direccion, '')) AS DireccionSucursal,
                RTRIM(ISNULL(l.loc_telefono, '')) AS TelefonoSucursal,
                ISNULL(c.Activo, 1) AS Activo,
                ISNULL(NULLIF(RTRIM(c.ModalidadEntrega), ''), 'AMBAS') AS ModalidadEntrega,
                ISNULL(c.CostoEnvio, 0) AS CostoEnvio,
                ISNULL(c.PermiteEfectivo, 1) AS PermiteEfectivo,
                ISNULL(c.PermiteTarjeta, 1) AS PermiteTarjeta,
                ISNULL(c.PermiteTransferencia, 1) AS PermiteTransferencia,
                ISNULL(c.PermiteDeuna, 1) AS PermiteDeuna,
                c.DatosTransferencia,
                c.DatosDeuna,
                c.ObservacionesTienda,
                c.FechaActualizacion,
                (SELECT COUNT(*) FROM dbo.vt_petshop_producto pp WITH (NOLOCK)
                 WHERE pp.IdEmpresa = l.idEmpresa AND pp.IdLocalidad = CAST(l.loc_id AS int) AND pp.Publicado = 1) AS CantidadPublicados
            FROM dbo.vt_localidades l WITH (NOLOCK)
            LEFT JOIN dbo.vt_petshop_config c WITH (NOLOCK)
                ON c.IdEmpresa = l.idEmpresa AND c.IdLocalidad = CAST(l.loc_id AS int)
            WHERE l.idEmpresa = @IdEmpresa
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND ISNULL(c.Activo, 1) = 1
              AND (c.IdConfig IS NOT NULL OR EXISTS (
                  SELECT 1 FROM dbo.vt_petshop_producto pp WITH (NOLOCK)
                  WHERE pp.IdEmpresa = l.idEmpresa AND pp.IdLocalidad = CAST(l.loc_id AS int) AND pp.Publicado = 1
              ))
            ORDER BY NombreSucursal;
            """;

        return (await _db.QueryAsync<PetshopConfigSucursalDto>(sql, new { IdEmpresa = idEmpresa })).ToList();
    }

    public async Task<(bool Exito, string Mensaje)> GuardarProductoPetshopAsync(int idLocalidad, PetshopProductoGuardarRequest req)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return (false, "Sucursal no autorizada.");
        if (!await ProductoPerteneceAEmpresaAsync(sede.IdEmpresa, req.CodigoProducto))
            return (false, "El producto no pertenece a esta empresa o está inactivo.");

        var sinStockAuto = await EstaSinStockEnSucursalAsync(sede.IdEmpresa, sede.IdSucursal, req.CodigoProducto);
        var modOverride = string.IsNullOrWhiteSpace(req.ModalidadOverride)
            ? null
            : NormalizarModalidadConfig(req.ModalidadOverride);

        await EnsureSchemaAsync();
        const string sql = """
            MERGE dbo.vt_petshop_producto WITH (HOLDLOCK) AS target
            USING (SELECT @IdEmpresa AS IdEmpresa, @IdLocalidad AS IdLocalidad, @CodigoProducto AS CodigoProducto) AS src
               ON target.IdEmpresa = src.IdEmpresa AND target.IdLocalidad = src.IdLocalidad AND target.CodigoProducto = src.CodigoProducto
            WHEN MATCHED THEN UPDATE SET
                Publicado = @Publicado,
                AgotadoManual = CASE WHEN @SinStockAuto = 1 THEN target.AgotadoManual ELSE @AgotadoManual END,
                ModalidadOverride = @ModalidadOverride,
                DescripcionPetshop = @DescripcionPetshop,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                IdUsuarioModifica = @IdUsuario
            WHEN NOT MATCHED THEN INSERT (
                IdEmpresa, IdLocalidad, CodigoProducto, Publicado, AgotadoManual,
                ModalidadOverride, DescripcionPetshop, FechaActualizacion, IdUsuarioModifica
            ) VALUES (
                @IdEmpresa, @IdLocalidad, @CodigoProducto, @Publicado, CASE WHEN @SinStockAuto = 1 THEN 0 ELSE @AgotadoManual END,
                @ModalidadOverride, @DescripcionPetshop, DATEADD(hour, -5, SYSUTCDATETIME()), @IdUsuario
            );
            """;

        await _db.ExecuteAsync(sql, new
        {
            sede.IdEmpresa,
            sede.IdLocalidad,
            req.CodigoProducto,
            req.Publicado,
            req.AgotadoManual,
            SinStockAuto = sinStockAuto ? 1 : 0,
            ModalidadOverride = modOverride,
            DescripcionPetshop = LimpiarNullable(req.DescripcionPetshop, 1000),
            IdUsuario = _session.IdUser
        });

        return (true, sinStockAuto
            ? "Ficha de Petshop actualizada. El producto sigue bloqueado como Out of Stock porque tiene 0 stock disponible."
            : "Ficha de Petshop actualizada.");
    }

    public async Task<(bool Exito, string Mensaje)> TogglePublicadoAsync(int idLocalidad, int codigoProducto, bool publicado)
        => await UpsertFlagProductoAsync(idLocalidad, codigoProducto, publicado, null);

    public async Task<(bool Exito, string Mensaje)> ToggleAgotadoManualAsync(int idLocalidad, int codigoProducto, bool agotado)
        => await UpsertFlagProductoAsync(idLocalidad, codigoProducto, null, agotado);

    private async Task<(bool Exito, string Mensaje)> UpsertFlagProductoAsync(int idLocalidad, int codigoProducto, bool? publicado, bool? agotado)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return (false, "Sucursal no autorizada.");
        if (!await ProductoPerteneceAEmpresaAsync(sede.IdEmpresa, codigoProducto))
            return (false, "El producto no pertenece a esta empresa.");

        if (agotado.HasValue && await EstaSinStockEnSucursalAsync(sede.IdEmpresa, sede.IdSucursal, codigoProducto))
            return (false, "Este producto tiene 0 stock disponible en esta sucursal; permanece automáticamente como Out of Stock hasta que ingrese inventario.");

        await EnsureSchemaAsync();
        const string sql = """
            MERGE dbo.vt_petshop_producto WITH (HOLDLOCK) AS target
            USING (SELECT @IdEmpresa AS IdEmpresa, @IdLocalidad AS IdLocalidad, @CodigoProducto AS CodigoProducto) AS src
               ON target.IdEmpresa = src.IdEmpresa AND target.IdLocalidad = src.IdLocalidad AND target.CodigoProducto = src.CodigoProducto
            WHEN MATCHED THEN UPDATE SET
                Publicado = COALESCE(@Publicado, target.Publicado),
                AgotadoManual = COALESCE(@AgotadoManual, target.AgotadoManual),
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                IdUsuarioModifica = @IdUsuario
            WHEN NOT MATCHED THEN INSERT (
                IdEmpresa, IdLocalidad, CodigoProducto, Publicado, AgotadoManual, FechaActualizacion, IdUsuarioModifica
            ) VALUES (
                @IdEmpresa, @IdLocalidad, @CodigoProducto, ISNULL(@Publicado, 0), ISNULL(@AgotadoManual, 0), DATEADD(hour, -5, SYSUTCDATETIME()), @IdUsuario
            );
            """;
        await _db.ExecuteAsync(sql, new
        {
            sede.IdEmpresa,
            sede.IdLocalidad,
            CodigoProducto = codigoProducto,
            Publicado = publicado,
            AgotadoManual = agotado,
            IdUsuario = _session.IdUser
        });

        var msg = publicado.HasValue
            ? (publicado.Value ? "Producto publicado en Petshop." : "Producto ocultado del Petshop.")
            : (agotado!.Value ? "Producto marcado como Out of Stock." : "Producto disponible (en stock) para Petshop.");
        return (true, msg);
    }

    public async Task<(bool Exito, string Mensaje, string? FotoNombre)> GuardarFotoProductoAsync(
        int idLocalidad, int codigoProducto, string nombreArchivo, byte[] contenido)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return (false, "Sucursal no autorizada.", null);
        if (!await ProductoPerteneceAEmpresaAsync(sede.IdEmpresa, codigoProducto))
            return (false, "Producto no encontrado.", null);
        if (contenido is null || contenido.Length == 0 || contenido.Length > MaxFotoBytes)
            return (false, "La imagen debe pesar máximo 3 MB.", null);

        var ext = DetectarExtensionImagen(contenido, nombreArchivo);
        if (ext is null)
            return (false, "Formato inválido. Usa una imagen PNG, JPG o WEBP.", null);

        await EnsureSchemaAsync();
        var fotoAnterior = await _db.ExecuteScalarAsync<string?>(
            "SELECT FotoNombre FROM dbo.vt_petshop_producto WHERE IdEmpresa = @IdEmpresa AND IdLocalidad = @IdLocalidad AND CodigoProducto = @CodigoProducto;",
            new { sede.IdEmpresa, sede.IdLocalidad, CodigoProducto = codigoProducto });

        var dir = Path.Combine(ObtenerWebRoot(), "PetshopFotos", sede.IdEmpresa.ToString());
        Directory.CreateDirectory(dir);
        var nuevoNombre = $"{codigoProducto}_{Guid.NewGuid():N}"[..Math.Min(40, $"{codigoProducto}_{Guid.NewGuid():N}".Length)] + ext;
        var rutaCompleta = Path.Combine(dir, nuevoNombre);
        await File.WriteAllBytesAsync(rutaCompleta, contenido);

        const string sql = """
            MERGE dbo.vt_petshop_producto WITH (HOLDLOCK) AS target
            USING (SELECT @IdEmpresa AS IdEmpresa, @IdLocalidad AS IdLocalidad, @CodigoProducto AS CodigoProducto) AS src
               ON target.IdEmpresa = src.IdEmpresa AND target.IdLocalidad = src.IdLocalidad AND target.CodigoProducto = src.CodigoProducto
            WHEN MATCHED THEN UPDATE SET
                FotoNombre = @FotoNombre,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                IdUsuarioModifica = @IdUsuario
            WHEN NOT MATCHED THEN INSERT (
                IdEmpresa, IdLocalidad, CodigoProducto, Publicado, AgotadoManual, FotoNombre, FechaActualizacion, IdUsuarioModifica
            ) VALUES (
                @IdEmpresa, @IdLocalidad, @CodigoProducto, 0, 0, @FotoNombre, DATEADD(hour, -5, SYSUTCDATETIME()), @IdUsuario
            );
            """;
        await _db.ExecuteAsync(sql, new
        {
            sede.IdEmpresa,
            sede.IdLocalidad,
            CodigoProducto = codigoProducto,
            FotoNombre = nuevoNombre,
            IdUsuario = _session.IdUser
        });

        BorrarArchivoFotoSiExiste(sede.IdEmpresa, fotoAnterior);
        return (true, "Foto guardada correctamente.", nuevoNombre);
    }

    public async Task<(bool Exito, string Mensaje)> EliminarFotoProductoAsync(int idLocalidad, int codigoProducto)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return (false, "Sucursal no autorizada.");
        await EnsureSchemaAsync();

        var fotoAnterior = await _db.ExecuteScalarAsync<string?>(
            "SELECT FotoNombre FROM dbo.vt_petshop_producto WHERE IdEmpresa = @IdEmpresa AND IdLocalidad = @IdLocalidad AND CodigoProducto = @CodigoProducto;",
            new { sede.IdEmpresa, sede.IdLocalidad, CodigoProducto = codigoProducto });

        await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_petshop_producto
            SET FotoNombre = NULL, FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()), IdUsuarioModifica = @IdUsuario
            WHERE IdEmpresa = @IdEmpresa AND IdLocalidad = @IdLocalidad AND CodigoProducto = @CodigoProducto;
            """,
            new { sede.IdEmpresa, sede.IdLocalidad, CodigoProducto = codigoProducto, IdUsuario = _session.IdUser });

        BorrarArchivoFotoSiExiste(sede.IdEmpresa, fotoAnterior);
        return (true, "Foto eliminada.");
    }

    private string ObtenerWebRoot() =>
        !string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? _env.WebRootPath
            : Path.Combine(_env.ContentRootPath, "wwwroot");

    public (string Ruta, string ContentType)? ResolverRutaFotoFisica(int idEmpresa, string? fotoNombre)
    {
        if (idEmpresa <= 0 || string.IsNullOrWhiteSpace(fotoNombre)) return null;
        var limpio = Path.GetFileName(fotoNombre.Trim());
        if (string.IsNullOrWhiteSpace(limpio)) return null;

        var ruta = Path.Combine(ObtenerWebRoot(), "PetshopFotos", idEmpresa.ToString(), limpio);
        if (!File.Exists(ruta)) return null;

        var tipo = Path.GetExtension(limpio).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return (ruta, tipo);
    }

    public async Task<string?> ObtenerFotoNombreProductoMovilAsync(int idEmpresa, int idLocalidad, int codigoProducto)
    {
        if (!await TieneModuloPetshopActivoEmpresaAsync(idEmpresa)) return null;
        await EnsureSchemaAsync();
        return await _db.ExecuteScalarAsync<string?>(
            """
            SELECT TOP (1) FotoNombre
            FROM dbo.vt_petshop_producto WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND IdLocalidad = @IdLocalidad AND CodigoProducto = @CodigoProducto AND Publicado = 1;
            """,
            new { IdEmpresa = idEmpresa, IdLocalidad = idLocalidad, CodigoProducto = codigoProducto });
    }

    public async Task<List<PetshopClienteBusquedaDto>> BuscarClientesWebAsync(string filtro)
    {
        if (!_session.IsAuthenticated) return [];
        var idEmpresa = _session.EmpresaId ?? 0;
        if (idEmpresa <= 0) return [];

        var texto = (filtro ?? string.Empty).Trim();
        const string sql = """
            SELECT TOP (30)
                c.pa_codigo AS IdCliente,
                LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))) AS Nombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Identificacion,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS Telefono,
                RTRIM(ISNULL(c.pa_email, '')) AS Correo,
                RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion
            FROM dbo.vt_clientes c WITH (NOLOCK)
            WHERE c.idEmpresa = @IdEmpresa
              AND ISNULL(c.pa_estado, 'A') = 'A'
              AND (@Filtro = ''
                   OR c.pa_cedula LIKE CONCAT('%', @Filtro, '%')
                   OR c.pa_nombres LIKE CONCAT('%', @Filtro, '%')
                   OR c.pa_apellidos LIKE CONCAT('%', @Filtro, '%')
                   OR CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')) LIKE CONCAT('%', @Filtro, '%'))
            ORDER BY c.pa_nombres, c.pa_apellidos;
            """;
        return (await _db.QueryAsync<PetshopClienteBusquedaDto>(sql, new { IdEmpresa = idEmpresa, Filtro = texto })).ToList();
    }

    public async Task<PetshopResultadoOperacionDto> CrearPedidoAsync(int idEmpresa, PetshopCrearPedidoRequest req, int? idUsuarioCreo = null)
    {
        if (idEmpresa <= 0)
            return ErrorResultado("Empresa inválida.");
        if (!await TieneModuloPetshopActivoEmpresaAsync(idEmpresa))
            return ErrorResultado("Esta veterinaria no tiene habilitado el módulo Petshop.");
        if (req.IdCliente <= 0)
            return ErrorResultado("Selecciona un cliente para el pedido.");
        if (req.Items is null || req.Items.Count == 0)
            return ErrorResultado("Agrega al menos un producto al pedido.");

        var itemsValidos = req.Items
            .Where(i => i.CodigoProducto > 0 && i.Cantidad > 0)
            .ToList();
        if (itemsValidos.Count == 0)
            return ErrorResultado("Las cantidades de los productos deben ser mayores a cero.");

        await EnsureSchemaAsync();
        var sede = await ObtenerSedeEmpresaAsync(idEmpresa, req.IdLocalidad);
        if (sede is null)
            return ErrorResultado("Sucursal no encontrada o inactiva.");

        var config = await ObtenerConfigSucursalEmpresaAsync(idEmpresa, req.IdLocalidad) ?? CrearConfigDefault(sede);
        if (!config.Activo)
            return ErrorResultado("El Petshop de esta sucursal está desactivado temporalmente.");

        var modalidad = (req.ModalidadEntrega ?? "TIENDA").Trim().ToUpperInvariant();
        if (!ModalidadesPedido.Contains(modalidad))
            return ErrorResultado("Modalidad de entrega inválida. Usa TIENDA o DOMICILIO.");
        if (!PermiteModalidad(config.ModalidadEntrega, modalidad))
            return ErrorResultado(modalidad == "DOMICILIO"
                ? "Esta sucursal solo ofrece retiro en tienda."
                : "Esta sucursal solo ofrece entrega a domicilio.");

        var metodoPago = (req.MetodoPago ?? string.Empty).Trim().ToUpperInvariant();
        if (!MetodosPago.Contains(metodoPago))
            return ErrorResultado("Método de pago inválido. Usa EFECTIVO, TARJETA, TRANSFERENCIA o DEUNA.");
        if (!PermiteMetodoPago(config, metodoPago))
            return ErrorResultado($"Esta sucursal no acepta pagos con {EtiquetaMetodoPago(metodoPago)}.");

        var direccion = LimpiarNullable(req.DireccionEntrega, 400);
        if (modalidad == "DOMICILIO" && string.IsNullOrWhiteSpace(direccion))
            return ErrorResultado("Ingresa la dirección de entrega para pedidos a domicilio.");

        var cliente = await _db.QueryFirstOrDefaultAsync<ClienteRow>(
            """
            SELECT TOP (1)
                c.pa_codigo AS IdCliente,
                LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))) AS Nombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Identificacion,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS Telefono,
                RTRIM(ISNULL(c.pa_email, '')) AS Correo,
                RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion
            FROM dbo.vt_clientes c WITH (NOLOCK)
            WHERE c.pa_codigo = @IdCliente AND c.idEmpresa = @IdEmpresa AND ISNULL(c.pa_estado, 'A') = 'A';
            """,
            new { req.IdCliente, IdEmpresa = idEmpresa });
        if (cliente is null)
            return ErrorResultado("El cliente no pertenece a esta veterinaria.");

        var origen = string.Equals(req.Origen, "MOVIL", StringComparison.OrdinalIgnoreCase) ? "MOVIL" : "WEB";
        var idUsuarioMov = idUsuarioCreo ?? (_session.IsAuthenticated ? _session.IdUser : 1);

        try
        {
            var codigos = itemsValidos.Select(x => x.CodigoProducto).Distinct().ToList();
            var productosInfo = (await _db.QueryAsync<ProductoValidacionRow>(
                """
                SELECT
                    p.CODIGO AS CodigoProducto,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                    ISNULL(p.NOMBRE, 'Producto') AS Nombre,
                    CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                    p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                    p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                    CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                    CAST(ISNULL(p.INVENTARIO, 1) AS bit) AS ManejaInventario,
                    CAST(ISNULL(pp.Publicado, 0) AS bit) AS Publicado,
                    CAST(ISNULL(pp.AgotadoManual, 0) AS bit) AS AgotadoManual,
                    pp.ModalidadOverride
                FROM dbo.PRODUCTO p WITH (NOLOCK)
                LEFT JOIN dbo.vt_petshop_producto pp WITH (NOLOCK)
                    ON pp.IdEmpresa = @IdEmpresa AND pp.IdLocalidad = @IdLocalidad AND pp.CodigoProducto = p.CODIGO
                WHERE p.IDEMPRESA = @IdEmpresa
                  AND ISNULL(p.ESTADO, 1) <> 0
                  AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
                  AND p.CODIGO IN @Codigos;
                """,
                new { IdEmpresa = idEmpresa, IdLocalidad = req.IdLocalidad, Codigos = codigos }))
                .ToDictionary(x => x.CodigoProducto, x => x);

            foreach (var it in itemsValidos)
            {
                if (!productosInfo.TryGetValue(it.CodigoProducto, out var prod))
                    return ErrorResultado($"El producto #{it.CodigoProducto} no existe o no está activo.");
                if (!prod.Publicado)
                    return ErrorResultado($"'{prod.Nombre}' no está publicado en el Petshop de esta sucursal.");
                if (prod.AgotadoManual)
                    return ErrorResultado($"'{prod.Nombre}' está marcado como agotado (Out of Stock) en esta sucursal.");
                var modEfectiva = string.IsNullOrWhiteSpace(prod.ModalidadOverride) ? config.ModalidadEntrega : prod.ModalidadOverride.Trim().ToUpperInvariant();
                if (!PermiteModalidad(modEfectiva, modalidad))
                    return ErrorResultado($"'{prod.Nombre}' no está disponible para entrega {(modalidad == "DOMICILIO" ? "a domicilio" : "en tienda")}.");
            }

            // Resolver modalidad por paquete vs unidad base y agrupar duplicados de la misma presentación
            var itemsAgrupados = itemsValidos
                .Select(i =>
                {
                    var prod = productosInfo[i.CodigoProducto];
                    var factor = prod.FactorConversion > 0m ? prod.FactorConversion : 1m;
                    var porPaquete = factor > 1m && (i.PorPaquete ?? true);
                    return (i.CodigoProducto, PorPaquete: porPaquete, Factor: factor, i.Cantidad);
                })
                .GroupBy(x => (x.CodigoProducto, x.PorPaquete))
                .Select(g => new
                {
                    g.Key.CodigoProducto,
                    g.Key.PorPaquete,
                    Factor = g.First().Factor,
                    Cantidad = g.Sum(x => x.Cantidad)
                })
                .ToList();

            // Crear pedido y reservar stock en una sola transacción SQL atómica
            decimal costoEnvio = modalidad == "DOMICILIO" ? Math.Max(0m, Math.Round(config.CostoEnvio, 2)) : 0m;
            decimal subtotalPedido = 0m;
            decimal ivaPedido = 0m;

            var lineasCalc = itemsAgrupados.Select(it =>
            {
                var prod = productosInfo[it.CodigoProducto];
                var tarifaIva = NormalizarTarifaIva(prod.CodigoImpuestoSri, prod.PorcentajeImpuestoRaw);
                var cantidadBase = it.PorPaquete && it.Factor > 1m
                    ? Math.Round(it.Cantidad * it.Factor, 4, MidpointRounding.AwayFromZero)
                    : it.Cantidad;
                var precioUnitVenta = (it.PorPaquete || it.Factor <= 1m)
                    ? prod.PrecioUnitario
                    : Math.Round(prod.PrecioUnitario / it.Factor, 4, MidpointRounding.AwayFromZero);
                var sub = Math.Round(it.Cantidad * precioUnitVenta, 2, MidpointRounding.AwayFromZero);
                var iva = Math.Round(sub * tarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
                subtotalPedido += sub;
                ivaPedido += iva;
                return (
                    Prod: prod,
                    Cantidad: it.Cantidad,
                    CantidadBase: cantidadBase,
                    Factor: it.Factor,
                    PorPaquete: it.PorPaquete,
                    PrecioUnitarioVenta: precioUnitVenta,
                    TarifaIva: tarifaIva,
                    Subtotal: sub,
                    ValorIva: iva,
                    Total: sub + iva);
            }).ToList();

            decimal totalPedido = subtotalPedido + ivaPedido + costoEnvio;

            var res = await _db.QueryFirstOrDefaultAsync<(int IdPedido, long Folio, int CodError, string? ProdError)>(
                """
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                DECLARE @Folio BIGINT = (
                    SELECT ISNULL(MAX(FolioEmpresa), 0) + 1
                    FROM dbo.vt_petshop_pedido WITH (UPDLOCK, HOLDLOCK)
                    WHERE IdEmpresa = @IdEmpresa
                );

                INSERT INTO dbo.vt_petshop_pedido (
                    FolioEmpresa, IdEmpresa, IdLocalidad, IdSucursalInventario,
                    IdCliente, ClienteNombre, ClienteIdentificacion, ClienteTelefono, ClienteCorreo,
                    ModalidadEntrega, DireccionEntrega, ReferenciaEntrega, MetodoPago,
                    CostoEnvio, Subtotal, TotalIva, Total,
                    Estado, Origen, ObservacionesCliente,
                    FechaCreacion, FechaActualizacion, IdUsuarioCreo
                ) VALUES (
                    @Folio, @IdEmpresa, @IdLocalidad, @IdSucursalInventario,
                    @IdCliente, @ClienteNombre, @ClienteIdentificacion, @ClienteTelefono, @ClienteCorreo,
                    @ModalidadEntrega, @DireccionEntrega, @ReferenciaEntrega, @MetodoPago,
                    @CostoEnvio, @Subtotal, @TotalIva, @Total,
                    'RESERVADO', @Origen, @ObservacionesCliente,
                    DATEADD(hour, -5, SYSUTCDATETIME()), DATEADD(hour, -5, SYSUTCDATETIME()), @IdUsuarioCreo
                );

                DECLARE @IdPedido INT = CAST(SCOPE_IDENTITY() AS INT);
                COMMIT TRANSACTION;
                SELECT @IdPedido AS IdPedido, @Folio AS Folio, 0 AS CodError, CAST(NULL AS NVARCHAR(200)) AS ProdError;
                """,
                new
                {
                    IdEmpresa = idEmpresa,
                    IdLocalidad = sede.IdLocalidad,
                    IdSucursalInventario = sede.IdSucursal,
                    cliente.IdCliente,
                    ClienteNombre = string.IsNullOrWhiteSpace(cliente.Nombre) ? "Cliente" : cliente.Nombre,
                    ClienteIdentificacion = LimpiarNullable(cliente.Identificacion, 25),
                    ClienteTelefono = LimpiarNullable(cliente.Telefono, 50),
                    ClienteCorreo = LimpiarNullable(cliente.Correo, 200),
                    ModalidadEntrega = modalidad,
                    DireccionEntrega = direccion,
                    ReferenciaEntrega = LimpiarNullable(req.ReferenciaEntrega, 300),
                    MetodoPago = metodoPago,
                    CostoEnvio = costoEnvio,
                    Subtotal = subtotalPedido,
                    TotalIva = ivaPedido,
                    Total = totalPedido,
                    Origen = origen,
                    ObservacionesCliente = LimpiarNullable(req.ObservacionesCliente, 500),
                    IdUsuarioCreo = idUsuarioCreo
                });

            // Reservar líneas y stock en transacción separada sobre el IdPedido; si falla una línea, compensar (eliminar pedido y revertir previas)
            var folioTexto = $"PET-{res.Folio:0000}";
            var lineasReservadas = new List<(int CodigoProducto, decimal CantidadBase)>();
            try
            {
                foreach (var ln in lineasCalc)
                {
                    decimal cantRes = ln.Prod.ManejaInventario ? ln.CantidadBase : 0m;
                    var unidadDet = string.IsNullOrWhiteSpace(ln.Prod.UnidadMedida) ? "UNIDAD" : ln.Prod.UnidadMedida.Trim();
                    var obsPresentacion = ln.PorPaquete && ln.Factor > 1m
                        ? $"{ln.Cantidad:0.##} paq. ({ln.CantidadBase:0.##} {unidadDet})"
                        : $"{ln.CantidadBase:0.##} {unidadDet}";
                    if (ln.Prod.ManejaInventario)
                    {
                        var okStock = await _db.ExecuteScalarAsync<int>(
                            $"""
                            SET XACT_ABORT ON;
                            BEGIN TRANSACTION;
                            DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                            DECLARE @StockVencido DECIMAL(18,4) = 0;
                            SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia},
                                @StkAct = e.stock_actual,
                                @StkRes = ISNULL(e.stock_reservado, 0),
                                @Costo = ISNULL(e.costo_promedio, 0)
                            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                            WHERE e.codigo_producto = @CodigoProducto
                              AND e.id_empresa = @IdEmpresa
                              AND e.id_sucursal = @IdSucursal;

                            IF @StkAct IS NULL OR (@StkAct - @StkRes - @StockVencido) < @Cantidad
                            BEGIN
                                ROLLBACK TRANSACTION;
                                SELECT 0;
                                RETURN;
                            END

                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_reservado = @StkRes + @Cantidad,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @CodigoProducto
                              AND id_empresa = @IdEmpresa
                              AND id_sucursal = @IdSucursal;

                            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                            ) VALUES (
                                @CodigoProducto, @IdEmpresa, @IdSucursal, 'RESERVA',
                                @Cantidad, @Costo, ROUND(@Cantidad * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                                'PROMEDIO', 'PETSHOP_PEDIDO', @Referencia, @IdUsuario, SYSUTCDATETIME(),
                                LEFT('Reserva Petshop ' + @Referencia + ' · ' + @ObsPresentacion + ' · ' + @NombreCliente, 480)
                            );
                            COMMIT TRANSACTION;
                            SELECT 1;
                            """,
                            new
                            {
                                ln.Prod.CodigoProducto,
                                IdEmpresa = idEmpresa,
                                IdSucursal = sede.IdSucursal,
                                Cantidad = ln.CantidadBase,
                                Referencia = folioTexto,
                                IdUsuario = idUsuarioMov,
                                ObsPresentacion = obsPresentacion,
                                NombreCliente = cliente.Nombre
                            });

                        if (okStock <= 0)
                            throw new InvalidOperationException($"Stock insuficiente para '{ln.Prod.Nombre}' en esta sucursal (requiere {ln.CantidadBase:0.##} {unidadDet}).");

                        lineasReservadas.Add((ln.Prod.CodigoProducto, ln.CantidadBase));
                    }

                    await _db.ExecuteAsync(
                        """
                        INSERT INTO dbo.vt_petshop_pedido_det (
                            IdPedido, CodigoProducto, CodigoPrincipal, NombreProducto, ManejaInventario,
                            UnidadMedida, Cantidad, CantidadReservada, FactorConversion, PorPaquete,
                            PrecioUnitario, TarifaIva, CodigoImpuestoSri, Subtotal, ValorIva, Total, EstadoLinea
                        ) VALUES (
                            @IdPedido, @CodigoProducto, @CodigoPrincipal, @NombreProducto, @ManejaInventario,
                            @UnidadMedida, @Cantidad, @CantidadReservada, @FactorConversion, @PorPaquete,
                            @PrecioUnitario, @TarifaIva, @CodigoImpuestoSri, @Subtotal, @ValorIva, @Total, 'RESERVADO'
                        );
                        """,
                        new
                        {
                            res.IdPedido,
                            ln.Prod.CodigoProducto,
                            ln.Prod.CodigoPrincipal,
                            NombreProducto = ln.Prod.Nombre,
                            ln.Prod.ManejaInventario,
                            ln.Prod.UnidadMedida,
                            ln.Cantidad,
                            CantidadReservada = cantRes,
                            FactorConversion = ln.Factor,
                            ln.PorPaquete,
                            PrecioUnitario = ln.PrecioUnitarioVenta,
                            ln.TarifaIva,
                            CodigoImpuestoSri = string.IsNullOrWhiteSpace(ln.Prod.CodigoImpuestoSri) ? "2" : ln.Prod.CodigoImpuestoSri.Trim(),
                            ln.Subtotal,
                            ln.ValorIva,
                            ln.Total
                        });
                }
            }
            catch (Exception exLinea)
            {
                // Compensación: devolver reservas ya tomadas y limpiar pedido incompleto
                foreach (var rev in lineasReservadas)
                {
                    await _db.ExecuteAsync(
                        """
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN ISNULL(stock_reservado, 0) <= @Cantidad THEN 0 ELSE ISNULL(stock_reservado, 0) - @Cantidad END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodigoProducto AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;
                        """,
                        new { rev.CodigoProducto, Cantidad = rev.CantidadBase, IdEmpresa = idEmpresa, IdSucursal = sede.IdSucursal });
                }
                await _db.ExecuteAsync("DELETE FROM dbo.vt_petshop_pedido_det WHERE IdPedido = @IdPedido; DELETE FROM dbo.vt_petshop_pedido WHERE IdPedido = @IdPedido;", new { res.IdPedido });
                return ErrorResultado(exLinea.Message);
            }

            _notificacionHub?.NotificarCambio(null);
            return new PetshopResultadoOperacionDto
            {
                Exito = true,
                Mensaje = $"Pedido {folioTexto} creado y reservado correctamente.",
                IdPedido = res.IdPedido,
                FolioEmpresa = res.Folio
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al crear pedido Petshop en empresa {IdEmpresa}, localidad {IdLocalidad}.", idEmpresa, req.IdLocalidad);
            return ErrorResultado($"No se pudo crear el pedido: {ex.Message}");
        }
    }

    public async Task<List<PetshopPedidoResumenDto>> ObtenerPedidosWebAsync(int? idLocalidad, string? estado = null, string? buscar = null)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa) return [];
        await EnsureSchemaAsync();

        var filtroEst = string.IsNullOrWhiteSpace(estado) || estado == "TODOS" ? string.Empty : estado.Trim().ToUpperInvariant();
        var texto = (buscar ?? string.Empty).Trim().TrimStart('#');

        const string sql = """
            SELECT TOP (300)
                p.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                (SELECT COUNT(*) FROM dbo.vt_petshop_pedido_det d WITH (NOLOCK) WHERE d.IdPedido = p.IdPedido) AS CantidadItems
            FROM dbo.vt_petshop_pedido p WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = p.IdLocalidad
            WHERE p.IdEmpresa = @IdEmpresa
              AND (@IdLocalidad <= 0 OR p.IdLocalidad = @IdLocalidad)
              AND (@Estado = '' OR p.Estado = @Estado)
              AND (@Buscar = ''
                   OR CONCAT('PET-', RIGHT('0000' + CAST(p.FolioEmpresa AS VARCHAR(20)), CASE WHEN p.FolioEmpresa < 10000 THEN 4 ELSE LEN(CAST(p.FolioEmpresa AS VARCHAR(20))) END)) LIKE CONCAT('%', @Buscar, '%')
                   OR CAST(p.FolioEmpresa AS VARCHAR(20)) = @Buscar
                   OR p.ClienteNombre LIKE CONCAT('%', @Buscar, '%')
                   OR ISNULL(p.ClienteIdentificacion, '') LIKE CONCAT('%', @Buscar, '%'))
            ORDER BY CASE WHEN p.Estado NOT IN ('FACTURADO', 'CANCELADO') THEN 0 ELSE 1 END,
                     p.FechaCreacion DESC, p.IdPedido DESC;
            """;

        var pedidos = (await _db.QueryAsync<PetshopPedidoResumenDto>(sql, new
        {
            IdEmpresa = idEmpresa,
            IdLocalidad = idLocalidad ?? 0,
            Estado = filtroEst,
            Buscar = texto
        })).ToList();

        await CargarDetallesPedidosAsync(pedidos);
        return pedidos;
    }

    public async Task<PetshopPedidoResumenDto?> ObtenerPedidoPorIdAsync(int idPedido)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa || idPedido <= 0) return null;
        await EnsureSchemaAsync();

        const string sql = """
            SELECT TOP (1)
                p.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                (SELECT COUNT(*) FROM dbo.vt_petshop_pedido_det d WITH (NOLOCK) WHERE d.IdPedido = p.IdPedido) AS CantidadItems
            FROM dbo.vt_petshop_pedido p WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = p.IdLocalidad
            WHERE p.IdPedido = @IdPedido AND p.IdEmpresa = @IdEmpresa;
            """;
        var pedido = await _db.QueryFirstOrDefaultAsync<PetshopPedidoResumenDto>(sql, new { IdPedido = idPedido, IdEmpresa = idEmpresa });
        if (pedido is not null)
            await CargarDetallesPedidosAsync([pedido]);
        return pedido;
    }

    public async Task<List<PetshopPedidoResumenDto>> ObtenerPedidosParaFacturarAsync(string? buscar = null, int? idPedido = null)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa) return [];
        await EnsureSchemaAsync();

        var texto = (buscar ?? string.Empty).Trim().TrimStart('#');
        const string sql = """
            SELECT TOP (50)
                p.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                (SELECT COUNT(*) FROM dbo.vt_petshop_pedido_det d WITH (NOLOCK) WHERE d.IdPedido = p.IdPedido) AS CantidadItems
            FROM dbo.vt_petshop_pedido p WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = p.IdLocalidad
            WHERE p.IdEmpresa = @IdEmpresa
              AND p.Estado NOT IN ('FACTURADO', 'CANCELADO')
              AND (@IdPedido IS NULL OR p.IdPedido = @IdPedido)
              AND (@Buscar = ''
                   OR CONCAT('PET-', RIGHT('0000' + CAST(p.FolioEmpresa AS VARCHAR(20)), CASE WHEN p.FolioEmpresa < 10000 THEN 4 ELSE LEN(CAST(p.FolioEmpresa AS VARCHAR(20))) END)) LIKE CONCAT('%', @Buscar, '%')
                   OR CAST(p.FolioEmpresa AS VARCHAR(20)) = @Buscar
                   OR p.ClienteNombre LIKE CONCAT('%', @Buscar, '%')
                   OR ISNULL(p.ClienteIdentificacion, '') LIKE CONCAT('%', @Buscar, '%'))
            ORDER BY CASE WHEN p.IdLocalidad = @LocalidadSesion THEN 0 ELSE 1 END, p.FechaCreacion DESC;
            """;

        var pedidos = (await _db.QueryAsync<PetshopPedidoResumenDto>(sql, new
        {
            IdEmpresa = idEmpresa,
            IdPedido = idPedido,
            Buscar = texto,
            LocalidadSesion = _session.Localidad
        })).ToList();

        await CargarDetallesPedidosAsync(pedidos);
        return pedidos;
    }

    public async Task<List<PetshopPedidoResumenDto>> ObtenerPedidosMovilAsync(int idEmpresa, int idCliente)
    {
        if (idEmpresa <= 0 || idCliente <= 0) return [];
        await EnsureSchemaAsync();

        const string sql = """
            SELECT TOP (80)
                p.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                (SELECT COUNT(*) FROM dbo.vt_petshop_pedido_det d WITH (NOLOCK) WHERE d.IdPedido = p.IdPedido) AS CantidadItems
            FROM dbo.vt_petshop_pedido p WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = p.IdLocalidad
            WHERE p.IdEmpresa = @IdEmpresa AND p.IdCliente = @IdCliente
            ORDER BY p.FechaCreacion DESC, p.IdPedido DESC;
            """;
        var pedidos = (await _db.QueryAsync<PetshopPedidoResumenDto>(sql, new { IdEmpresa = idEmpresa, IdCliente = idCliente })).ToList();
        await CargarDetallesPedidosAsync(pedidos);
        return pedidos;
    }

    public async Task<(bool Exito, string Mensaje)> ActualizarEstadoPedidoAsync(int idPedido, string nuevoEstado)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa) return (false, "Sesión inválida.");
        var est = (nuevoEstado ?? string.Empty).Trim().ToUpperInvariant();
        if (!EstadosAvance.Contains(est)) return (false, "Estado de pedido no permitido.");

        await EnsureSchemaAsync();
        var rows = await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_petshop_pedido
            SET Estado = @Estado, FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdPedido = @IdPedido
              AND IdEmpresa = @IdEmpresa
              AND Estado NOT IN ('FACTURADO', 'CANCELADO');
            """,
            new { IdPedido = idPedido, IdEmpresa = idEmpresa, Estado = est });

        if (rows <= 0) return (false, "El pedido no se puede modificar porque ya está facturado o cancelado.");
        _notificacionHub?.NotificarCambio(null);
        return (true, $"Estado actualizado a {EtiquetaEstado(est)}.");
    }

    public async Task<PetshopResultadoOperacionDto> CancelarPedidoAsync(
        int idPedido, string canceladoPor, string? motivo,
        int? idEmpresaForzada = null, int? idClienteForzado = null, int? idUsuario = null)
    {
        var idEmpresa = idEmpresaForzada ?? (_session.EmpresaId ?? 0);
        if (idEmpresa <= 0 || idPedido <= 0)
            return ErrorResultado("Pedido inválido.");

        var actor = string.Equals(canceladoPor, "CLIENTE", StringComparison.OrdinalIgnoreCase) ? "CLIENTE" : "CLINICA";
        var idUsr = idUsuario ?? (_session.IsAuthenticated ? _session.IdUser : 1);
        var motivoLimpio = LimpiarNullable(motivo, 300) ?? (actor == "CLIENTE" ? "Cancelado por el cliente" : "Cancelado por la clínica");

        await EnsureSchemaAsync();
        var res = await _db.QueryFirstOrDefaultAsync<(int Ok, long Folio, string? Mensaje)>(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @Estado VARCHAR(25) = NULL, @Folio BIGINT = 0, @IdSucursal INT = 0, @CliId INT = 0;
            SELECT @Estado = Estado, @Folio = FolioEmpresa, @IdSucursal = IdSucursalInventario, @CliId = IdCliente
            FROM dbo.vt_petshop_pedido WITH (UPDLOCK, HOLDLOCK)
            WHERE IdPedido = @IdPedido AND IdEmpresa = @IdEmpresa;

            IF @Estado IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0 AS Ok, CAST(0 AS BIGINT) AS Folio, 'Pedido no encontrado.' AS Mensaje;
                RETURN;
            END
            IF @Actor = 'CLIENTE' AND @CliId <> ISNULL(@IdClienteForzado, 0)
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0 AS Ok, @Folio AS Folio, 'No tienes permiso para cancelar este pedido.' AS Mensaje;
                RETURN;
            END
            IF @Estado IN ('FACTURADO', 'CANCELADO')
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0 AS Ok, @Folio AS Folio, 'El pedido ya fue facturado o cancelado previamente.' AS Mensaje;
                RETURN;
            END

            DECLARE @Ref VARCHAR(100) = 'PET-' + RIGHT('0000' + CAST(@Folio AS VARCHAR(20)), CASE WHEN @Folio < 10000 THEN 4 ELSE LEN(CAST(@Folio AS VARCHAR(20))) END);
            DECLARE @IdDet INT, @CodProd INT, @CantRes DECIMAL(18,4), @ManInv BIT;
            DECLARE curDet CURSOR LOCAL FAST_FORWARD FOR
                SELECT IdDetalle, CodigoProducto, CantidadReservada, ManejaInventario
                FROM dbo.vt_petshop_pedido_det WITH (UPDLOCK, HOLDLOCK)
                WHERE IdPedido = @IdPedido AND EstadoLinea = 'RESERVADO';

            OPEN curDet;
            FETCH NEXT FROM curDet INTO @IdDet, @CodProd, @CantRes, @ManInv;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF @ManInv = 1 AND @CantRes > 0
                BEGIN
                    DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                    SELECT TOP 1 @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd AND e.id_empresa = @IdEmpresa AND e.id_sucursal = @IdSucursal;

                    IF @StkAct IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StkRes <= @CantRes THEN 0 ELSE @StkRes - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpresa, @IdSucursal, 'RESERVA_LIBERADA',
                            @CantRes, @Costo, ROUND(@CantRes * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                            'PROMEDIO', 'PETSHOP_CANCELACION', @Ref, @IdUsuario, SYSUTCDATETIME(),
                            LEFT('Cancelación Petshop ' + @Ref + ' (' + @Actor + '): ' + @Motivo, 480)
                        );
                    END
                END

                UPDATE dbo.vt_petshop_pedido_det
                SET EstadoLinea = 'LIBERADO', CantidadReservada = 0
                WHERE IdDetalle = @IdDet;

                FETCH NEXT FROM curDet INTO @IdDet, @CodProd, @CantRes, @ManInv;
            END
            CLOSE curDet;
            DEALLOCATE curDet;

            UPDATE dbo.vt_petshop_pedido
            SET Estado = 'CANCELADO',
                CanceladoPor = @Actor,
                MotivoCancelacion = @Motivo,
                IdUsuarioCancelo = @IdUsuario,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdPedido = @IdPedido;

            COMMIT TRANSACTION;
            SELECT 1 AS Ok, @Folio AS Folio, 'Pedido cancelado y stock liberado.' AS Mensaje;
            """,
            new
            {
                IdPedido = idPedido,
                IdEmpresa = idEmpresa,
                Actor = actor,
                IdClienteForzado = idClienteForzado,
                Motivo = motivoLimpio,
                IdUsuario = idUsr
            });

        if (res.Ok > 0) _notificacionHub?.NotificarCambio(null);
        return new PetshopResultadoOperacionDto
        {
            Exito = res.Ok > 0,
            Mensaje = res.Mensaje ?? "Operación completada.",
            IdPedido = idPedido,
            FolioEmpresa = res.Folio
        };
    }

    public async Task<(bool Exito, string Mensaje)> LiquidarPedidoPorFacturaAsync(
        int idPedido,
        IReadOnlyCollection<(int IdDetalle, int CodigoProducto, decimal CantidadFacturada)> itemsFacturados,
        int codFactura,
        string numeroFactura,
        int idUsuario,
        string nombreUsuario)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa || idPedido <= 0)
            return (false, "Sesión o pedido inválido.");

        await EnsureSchemaAsync();
        var pedido = await ObtenerPedidoPorIdAsync(idPedido);
        if (pedido is null) return (false, "Pedido Petshop no encontrado.");
        if (pedido.Estado is "FACTURADO" or "CANCELADO")
            return (false, $"El pedido {pedido.FolioTexto} ya se encuentra en estado {pedido.Estado}.");

        var porDetalle = itemsFacturados
            .Where(x => x.IdDetalle > 0 && x.CantidadFacturada > 0)
            .GroupBy(x => x.IdDetalle)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadFacturada));

        var refFactura = string.IsNullOrWhiteSpace(numeroFactura) ? pedido.FolioTexto : numeroFactura.Trim();
        if (refFactura.Length > 100) refFactura = refFactura[..100];

        var itemsJson = System.Text.Json.JsonSerializer.Serialize(
            pedido.Items.Where(x => x.EstadoLinea == "RESERVADO").Select(det =>
            {
                decimal cantFact = porDetalle.TryGetValue(det.IdDetalle, out var cf) ? cf : 0m;
                decimal cantBaseFact = det.PorPaquete && det.FactorConversion > 1m
                    ? Math.Round(cantFact * det.FactorConversion, 4, MidpointRounding.AwayFromZero)
                    : cantFact;
                var unidadDet = string.IsNullOrWhiteSpace(det.UnidadMedida) ? "UNIDAD" : det.UnidadMedida.Trim();
                var obsPres = det.PorPaquete && det.FactorConversion > 1m
                    ? $" ({cantFact:0.##} paq. = {cantBaseFact:0.##} {unidadDet})"
                    : string.Empty;
                return new { det.IdDetalle, CantFact = cantBaseFact, ObsPres = obsPres };
            }));

        try
        {
            var res = await _db.QueryFirstOrDefaultAsync<(int Ok, string? Mensaje)>(
                $"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                DECLARE @EstadoActual VARCHAR(30) = NULL, @IdSucursal INT = 0, @FolioEmp BIGINT = 0;
                SELECT TOP 1
                    @EstadoActual = RTRIM(ISNULL(Estado, '')),
                    @IdSucursal = IdSucursalInventario,
                    @FolioEmp = FolioEmpresa
                FROM dbo.vt_petshop_pedido WITH (UPDLOCK, HOLDLOCK)
                WHERE IdPedido = @IdPedido AND IdEmpresa = @IdEmpresa;

                IF @EstadoActual IS NULL
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT 0 AS Ok, CAST(N'Pedido Petshop no encontrado.' AS NVARCHAR(400)) AS Mensaje;
                    RETURN;
                END

                IF @EstadoActual IN ('FACTURADO', 'CANCELADO')
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT 0 AS Ok, CAST(CONCAT(N'El pedido ya se encuentra en estado ', @EstadoActual, N'.') AS NVARCHAR(400)) AS Mensaje;
                    RETURN;
                END

                DECLARE @FolioTexto VARCHAR(30) = CONCAT('PET-', RIGHT('0000' + CAST(@FolioEmp AS VARCHAR(20)), CASE WHEN @FolioEmp < 10000 THEN 4 ELSE LEN(CAST(@FolioEmp AS VARCHAR(20))) END));
                DECLARE @HoyEc DATE = CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE);

                DECLARE @IdDet INT, @CodProd INT, @ManInv BIT, @CantRes DECIMAL(18,4), @CantFact DECIMAL(18,4), @ObsPres NVARCHAR(200), @NomProd NVARCHAR(300);
                DECLARE curPet CURSOR LOCAL FAST_FORWARD FOR
                    SELECT d.IdDetalle, d.CodigoProducto, d.ManejaInventario, ISNULL(d.CantidadReservada, 0),
                           ISNULL(j.CantFact, 0), ISNULL(j.ObsPres, N''), ISNULL(d.NombreProducto, N'')
                    FROM dbo.vt_petshop_pedido_det d WITH (UPDLOCK, HOLDLOCK)
                    LEFT JOIN OPENJSON(@ItemsJson) WITH (
                        IdDetalle INT '$.IdDetalle',
                        CantFact DECIMAL(18,4) '$.CantFact',
                        ObsPres NVARCHAR(200) '$.ObsPres'
                    ) j ON j.IdDetalle = d.IdDetalle
                    WHERE d.IdPedido = @IdPedido AND d.EstadoLinea = 'RESERVADO'
                    ORDER BY d.CodigoProducto, d.IdDetalle;

                OPEN curPet;
                FETCH NEXT FROM curPet INTO @IdDet, @CodProd, @ManInv, @CantRes, @CantFact, @ObsPres, @NomProd;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    IF @ManInv = 1
                    BEGIN
                        DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                        DECLARE @StockVencido DECIMAL(18,4) = 0;
                        SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia}, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodProd AND e.id_empresa = @IdEmpresa AND e.id_sucursal = @IdSucursal;

                        IF @CantFact > 0 AND (@StkAct IS NULL OR (@StkAct - @StockVencido) < @CantFact)
                        BEGIN
                            CLOSE curPet;
                            DEALLOCATE curPet;
                            ROLLBACK TRANSACTION;
                            SELECT -2 AS Ok, CAST(CONCAT(N'Stock insuficiente para liquidar ', @NomProd, N' (disponible sin lotes vencidos: ', CAST(CASE WHEN ISNULL(@StkAct, 0) > @StockVencido THEN @StkAct - @StockVencido ELSE 0 END AS NVARCHAR(30)), N', requerido: ', CAST(@CantFact AS NVARCHAR(30)), N').') AS NVARCHAR(400)) AS Mensaje;
                            RETURN;
                        END

                        IF @StkAct IS NOT NULL
                        BEGIN
                            DECLARE @ResPost DECIMAL(18,4) = CASE WHEN @StkRes <= @CantRes THEN 0 ELSE @StkRes - @CantRes END;
                            DECLARE @NuevoStk DECIMAL(18,4) = CASE WHEN @CantFact > 0 THEN @StkAct - @CantFact ELSE @StkAct END;

                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_reservado = @ResPost,
                                stock_actual = @NuevoStk,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @CodProd AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;

                            IF @CantFact > 0
                            BEGIN
                                DECLARE @RestanteLote DECIMAL(18,4) = @CantFact;
                                DECLARE @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);
                                WHILE @RestanteLote > 0
                                BEGIN
                                    SET @IdLote = NULL;
                                    SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                                    FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                                    WHERE l.codigo_producto = @CodProd
                                      AND l.id_empresa = @IdEmpresa
                                      AND l.id_sucursal = @IdSucursal
                                      AND l.cantidad_disponible > 0
                                      AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= @HoyEc)
                                    ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                                    IF @IdLote IS NULL BREAK;
                                    SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                                    UPDATE dbo.ECONTAX_INVENTARIO_LOTE SET cantidad_disponible = cantidad_disponible - @TomarLote WHERE id_lote = @IdLote;
                                    SET @RestanteLote = @RestanteLote - @TomarLote;
                                END

                                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                                ) VALUES (
                                    @CodProd, @IdEmpresa, @IdSucursal, 'SALIDA',
                                    @CantFact, @Costo, ROUND(@CantFact * @Costo, 4), @NuevoStk, ROUND(@NuevoStk * @Costo, 4),
                                    'PROMEDIO', 'PETSHOP_FACTURA', @Referencia, @IdUsuario, SYSUTCDATETIME(),
                                    LEFT('Venta Petshop ' + @FolioTexto + @ObsPres + ' · Factura ' + @Referencia + ' · ' + @Responsable, 480)
                                );
                            END
                            ELSE IF @CantRes > 0
                            BEGIN
                                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                                ) VALUES (
                                    @CodProd, @IdEmpresa, @IdSucursal, 'RESERVA_LIBERADA',
                                    @CantRes, @Costo, ROUND(@CantRes * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                                    'PROMEDIO', 'PETSHOP_FACTURA', @Referencia, @IdUsuario, SYSUTCDATETIME(),
                                    LEFT('Ítem omitido al facturar ' + @FolioTexto + ' · reserva liberada', 480)
                                );
                            END
                        END
                    END

                    UPDATE dbo.vt_petshop_pedido_det
                    SET EstadoLinea = CASE WHEN @CantFact > 0 THEN 'FACTURADO' ELSE 'LIBERADO' END,
                        CantidadReservada = 0
                    WHERE IdDetalle = @IdDet;

                    FETCH NEXT FROM curPet INTO @IdDet, @CodProd, @ManInv, @CantRes, @CantFact, @ObsPres, @NomProd;
                END
                CLOSE curPet;
                DEALLOCATE curPet;

                UPDATE dbo.vt_petshop_pedido
                SET Estado = 'FACTURADO',
                    CodFactura = @CodFactura,
                    NumeroFactura = LEFT(@Referencia, 50),
                    FechaFacturado = DATEADD(hour, -5, SYSUTCDATETIME()),
                    IdUsuarioFacturo = @IdUsuario,
                    FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
                WHERE IdPedido = @IdPedido AND IdEmpresa = @IdEmpresa;

                COMMIT TRANSACTION;
                SELECT 1 AS Ok, CAST(CONCAT(N'Pedido ', @FolioTexto, N' facturado y stock descargado.') AS NVARCHAR(400)) AS Mensaje;
                """,
                new
                {
                    IdPedido = idPedido,
                    IdEmpresa = idEmpresa,
                    CodFactura = codFactura > 0 ? codFactura : (int?)null,
                    Referencia = refFactura,
                    IdUsuario = idUsuario,
                    Responsable = nombreUsuario ?? "Sistema",
                    ItemsJson = itemsJson
                });

            if (res.Ok <= 0)
                return (false, res.Mensaje ?? "No se pudo liquidar el pedido Petshop.");

            _notificacionHub?.NotificarCambio(null);
            return (true, res.Mensaje ?? $"Pedido {pedido.FolioTexto} facturado y stock descargado.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error liquidando pedido Petshop #{IdPedido} por factura {Factura}.", idPedido, refFactura);
            return (false, ex.Message);
        }
    }

    private async Task<List<PetshopProductoDto>> ConsultarProductosAsync(
        int idEmpresa, int idLocalidad, int idSucursal, string modalidadSucursal,
        bool soloPublicados, string? buscar, int? idCategoria)
    {
        var texto = (buscar ?? string.Empty).Trim();
        var sql = $"""
            SELECT
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                p.TIPO_PRODUCTO AS IdCategoria,
                RTRIM(ISNULL(pt.DESCRIPCION, 'Sin categoría')) AS Categoria,
                RTRIM(ISNULL(ps.DESCRIPCION, '')) AS Subcategoria,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                CAST(ISNULL(p.INVENTARIO, 1) AS bit) AS ManejaInventario,
                CAST(ISNULL(ex.StockActual, 0) AS decimal(18,4)) AS StockActual,
                CAST(ISNULL(ex.StockReservado, 0) AS decimal(18,4)) AS StockReservado,
                CAST(ISNULL(pp.Publicado, 0) AS bit) AS Publicado,
                CAST(ISNULL(pp.AgotadoManual, 0) AS bit) AS AgotadoManual,
                pp.ModalidadOverride,
                pp.DescripcionPetshop,
                pp.FotoNombre
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            LEFT JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            LEFT JOIN dbo.vt_petshop_producto pp WITH (NOLOCK)
                ON pp.IdEmpresa = @IdEmpresa AND pp.IdLocalidad = @IdLocalidad AND pp.CodigoProducto = p.CODIGO
            OUTER APPLY (
                SELECT SUM(e.stock_actual) AS StockActual,
                       SUM(ISNULL(e.stock_reservado, 0)) AS StockReservado
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                WHERE e.codigo_producto = p.CODIGO
                  AND e.id_empresa = @IdEmpresa
                  AND e.id_sucursal = @IdSucursal
            ) ex
            WHERE p.IDEMPRESA = @IdEmpresa
              AND ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
              {(soloPublicados ? "AND ISNULL(pp.Publicado, 0) = 1" : string.Empty)}
              AND (@IdCategoria IS NULL OR @IdCategoria <= 0 OR p.TIPO_PRODUCTO = @IdCategoria)
              AND (@Buscar = '' OR p.NOMBRE LIKE CONCAT('%', @Buscar, '%') OR p.CODIGO_PRINCIPAL LIKE CONCAT('%', @Buscar, '%'))
            ORDER BY CASE WHEN ISNULL(pp.Publicado, 0) = 1 THEN 0 ELSE 1 END, p.NOMBRE;
            """;

        var rows = await _db.QueryAsync<ProductoPetshopRow>(sql, new
        {
            IdEmpresa = idEmpresa,
            IdLocalidad = idLocalidad,
            IdSucursal = idSucursal,
            IdCategoria = idCategoria,
            Buscar = texto
        });

        return rows.Select(r =>
        {
            var disp = r.ManejaInventario ? Math.Max(0m, r.StockActual - r.StockReservado) : 0m;
            var modEf = string.IsNullOrWhiteSpace(r.ModalidadOverride)
                ? modalidadSucursal
                : NormalizarModalidadConfig(r.ModalidadOverride);
            return new PetshopProductoDto
            {
                CodigoProducto = r.CodigoProducto,
                CodigoPrincipal = r.CodigoPrincipal,
                Nombre = r.Nombre,
                IdCategoria = r.IdCategoria,
                Categoria = r.Categoria,
                Subcategoria = r.Subcategoria,
                UnidadMedida = r.UnidadMedida,
                FactorConversion = r.FactorConversion > 0m ? r.FactorConversion : 1m,
                PrecioUnitario = r.PrecioUnitario,
                TarifaIva = NormalizarTarifaIva(r.CodigoImpuestoSri, r.PorcentajeImpuestoRaw),
                CodigoImpuestoSri = string.IsNullOrWhiteSpace(r.CodigoImpuestoSri) ? "2" : r.CodigoImpuestoSri.Trim(),
                ManejaInventario = r.ManejaInventario,
                StockActual = r.StockActual,
                StockReservado = r.StockReservado,
                StockDisponible = disp,
                Publicado = r.Publicado,
                AgotadoManual = r.AgotadoManual,
                ModalidadOverride = string.IsNullOrWhiteSpace(r.ModalidadOverride) ? null : NormalizarModalidadConfig(r.ModalidadOverride),
                ModalidadEfectiva = modEf,
                DescripcionPetshop = r.DescripcionPetshop,
                FotoNombre = r.FotoNombre,
                FotoUrl = string.IsNullOrWhiteSpace(r.FotoNombre) ? null : $"/PetshopFotos/{idEmpresa}/{r.FotoNombre}"
            };
        }).ToList();
    }

    private async Task CargarDetallesPedidosAsync(List<PetshopPedidoResumenDto> pedidos)
    {
        if (pedidos.Count == 0) return;
        var ids = pedidos.Select(p => p.IdPedido).Distinct().ToList();
        var detalles = new List<PetshopPedidoDetalleDto>();
        foreach (var chunk in ids.Chunk(500))
        {
            detalles.AddRange(await _db.QueryAsync<PetshopPedidoDetalleDto>(
                "SELECT * FROM dbo.vt_petshop_pedido_det WITH (NOLOCK) WHERE IdPedido IN @Ids ORDER BY IdDetalle;",
                new { Ids = chunk.ToArray() }));
        }
        var porPedido = detalles.GroupBy(d => d.IdPedido).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var p in pedidos)
            p.Items = porPedido.TryGetValue(p.IdPedido, out var list) ? list : [];
    }

    private async Task<SedeEmpresaRow?> ResolverSedeWebAsync(int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmpresa || idLocalidad <= 0) return null;
        return await ObtenerSedeEmpresaAsync(idEmpresa, idLocalidad);
    }

    private async Task<SedeEmpresaRow?> ObtenerSedeEmpresaAsync(int idEmpresa, int idLocalidad)
    {
        const string sql = """
            SELECT TOP (1)
                CAST(l.loc_id AS int) AS IdLocalidad,
                l.idEmpresa AS IdEmpresa,
                ISNULL(l.idSucursal, CAST(l.loc_id AS int)) AS IdSucursal,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS Nombre,
                RTRIM(ISNULL(l.loc_direccion, '')) AS Direccion,
                RTRIM(ISNULL(l.loc_telefono, '')) AS Telefono
            FROM dbo.vt_localidades l WITH (NOLOCK)
            WHERE l.idEmpresa = @IdEmpresa
              AND CAST(l.loc_id AS int) = @IdLocalidad
              AND ISNULL(l.loc_estado, 'A') = 'A';
            """;
        return await _db.QueryFirstOrDefaultAsync<SedeEmpresaRow>(sql, new { IdEmpresa = idEmpresa, IdLocalidad = idLocalidad });
    }

    private async Task<bool> EstaSinStockEnSucursalAsync(int idEmpresa, int idSucursal, int codigoProducto)
    {
        const string sql = """
            SELECT
                CAST(ISNULL(p.INVENTARIO, 1) AS bit) AS ManejaInventario,
                CAST(ISNULL((
                    SELECT SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0
                                    THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                    WHERE e.codigo_producto = p.CODIGO
                      AND e.id_empresa = @IdEmpresa
                      AND e.id_sucursal = @IdSucursal
                ), 0) AS decimal(18,4)) AS Disponible
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            WHERE p.IDEMPRESA = @IdEmpresa AND p.CODIGO = @CodigoProducto;
            """;
        var row = await _db.QueryFirstOrDefaultAsync<(bool ManejaInventario, decimal Disponible)?>(sql, new
        {
            IdEmpresa = idEmpresa,
            IdSucursal = idSucursal,
            CodigoProducto = codigoProducto
        });
        return row.HasValue && row.Value.ManejaInventario && row.Value.Disponible <= 0m;
    }

    private async Task<bool> ProductoPerteneceAEmpresaAsync(int idEmpresa, int codigoProducto)
    {
        if (idEmpresa <= 0 || codigoProducto <= 0) return false;
        var count = await _db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM dbo.PRODUCTO WITH (NOLOCK)
            WHERE IDEMPRESA = @IdEmpresa
              AND CODIGO = @CodigoProducto
              AND ISNULL(ESTADO, 1) <> 0
              AND ISNULL(UPPER(TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO');
            """,
            new { IdEmpresa = idEmpresa, CodigoProducto = codigoProducto });
        return count > 0;
    }

    private void BorrarArchivoFotoSiExiste(int idEmpresa, string? fotoNombre)
    {
        try
        {
            var info = ResolverRutaFotoFisica(idEmpresa, fotoNombre);
            if (info is not null && File.Exists(info.Value.Ruta))
                File.Delete(info.Value.Ruta);
        }
        catch { }
    }

    private static string? DetectarExtensionImagen(byte[] bytes, string nombreArchivo)
    {
        if (bytes.Length >= 8 && bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return ".webp";
        return null;
    }

    private static PetshopConfigSucursalDto CrearConfigDefault(SedeEmpresaRow sede) => new()
    {
        IdEmpresa = sede.IdEmpresa,
        IdLocalidad = sede.IdLocalidad,
        NombreSucursal = sede.Nombre,
        DireccionSucursal = sede.Direccion,
        TelefonoSucursal = sede.Telefono,
        Activo = true,
        ModalidadEntrega = "AMBAS",
        CostoEnvio = 0m,
        PermiteEfectivo = true,
        PermiteTarjeta = true,
        PermiteTransferencia = true,
        PermiteDeuna = true
    };

    private static string NormalizarModalidadConfig(string? val)
    {
        var norm = (val ?? "AMBAS").Trim().ToUpperInvariant();
        return ModalidadesConfig.Contains(norm) ? norm : "AMBAS";
    }

    private static bool PermiteModalidad(string configMod, string pedMod) =>
        configMod == "AMBAS" || string.Equals(configMod, pedMod, StringComparison.OrdinalIgnoreCase);

    private static bool PermiteMetodoPago(PetshopConfigSucursalDto cfg, string metodo) => metodo switch
    {
        "EFECTIVO" => cfg.PermiteEfectivo,
        "TARJETA" => cfg.PermiteTarjeta,
        "TRANSFERENCIA" => cfg.PermiteTransferencia,
        "DEUNA" => cfg.PermiteDeuna,
        _ => false
    };

    private static decimal NormalizarTarifaIva(string? codImp, string? pctRaw)
    {
        if (!string.Equals((codImp ?? string.Empty).Trim(), "2", StringComparison.OrdinalIgnoreCase))
            return 0m;
        if (string.IsNullOrWhiteSpace(pctRaw)) return 0m;
        var limpio = new string(pctRaw.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray()).Replace(',', '.');
        if (!decimal.TryParse(limpio, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var val))
            return 0m;
        if (val > 0m && val <= 1m) val *= 100m;

        var codigo = (int)Math.Round(val, 0, MidpointRounding.AwayFromZero);
        return codigo switch
        {
            0 => 0m,
            2 => 12m,
            3 => 14m,
            4 => 15m,
            5 => 5m,
            6 => 0m,
            7 => 0m,
            8 => 8m,
            10 => 13m,
            13 => 10m,
            14 => 3m,
            15 => 15m,
            _ => Math.Max(0m, decimal.Round(val, 0, MidpointRounding.AwayFromZero))
        };
    }

    private static string? LimpiarNullable(string? val, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(val)) return null;
        var trimmed = val.Trim();
        return trimmed.Length > maxLen ? trimmed[..maxLen] : trimmed;
    }

    private static PetshopResultadoOperacionDto ErrorResultado(string mensaje) => new() { Exito = false, Mensaje = mensaje };

    public static string EtiquetaEstado(string estado) => estado switch
    {
        "RESERVADO" => "Reservado",
        "EN_PREPARACION" => "En preparación",
        "LISTO_RETIRO" => "Listo para retirar",
        "EN_CAMINO" => "En camino",
        "FACTURADO" => "Facturado",
        "CANCELADO" => "Cancelado",
        _ => estado
    };

    public static string EtiquetaMetodoPago(string metodo) => metodo switch
    {
        "EFECTIVO" => "Efectivo",
        "TARJETA" => "Tarjeta",
        "TRANSFERENCIA" => "Transferencia",
        "DEUNA" => "DeUna",
        _ => metodo
    };

    public static string EtiquetaModalidad(string modalidad) => modalidad switch
    {
        "TIENDA" => "Solo tienda",
        "DOMICILIO" => "Solo domicilio",
        "AMBAS" => "Tienda y domicilio",
        _ => modalidad
    };
}
