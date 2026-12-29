using System.Text.Json;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IPeluqueriaService
{
    Task EnsureSchemaAsync();
    Task<bool> TieneModuloPeluqueriaActivoEmpresaAsync(int idEmpresa);
    Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesWebAsync();
    Task<List<PeluqueriaServicioDto>> ObtenerServiciosPeluqueriaAsync(int idLocalidad, string? buscar = null);
    Task<List<PeluqueriaServicioDto>> ObtenerServiciosPeluqueriaEmpresaAsync(int idEmpresa, string? buscar = null);
    Task<List<PeluqueriaProductoPreventivoDto>> ObtenerProductosPreventivosAsync(int idLocalidad, string subtipo);
    Task<List<PeluqueriaProductoPreventivoDto>> ObtenerInsumosConStockAsync(int idLocalidad, string? buscar = null);
    Task<List<PeluqueriaPersonalDto>> ObtenerPersonalHabilitadoAsync(int idEmpresa, int? idLocalidad = null);
    Task<bool> UsuarioHabilitadoPeluqueriaAsync(int idUsuario);
    Task GuardarHabilitacionPersonalAsync(int idUsuario, bool habilitado);
    Task<HashSet<int>> ObtenerIdsPersonalHabilitadoEmpresaAsync();
    Task<List<PeluqueriaPacienteBusquedaDto>> BuscarPacientesAsync(string filtro);
    Task<List<PeluqueriaSlotDto>> ObtenerSlotsPeluqueriaAsync(int idEmpresa, int idLocalidad, int idResponsable, DateTime fecha, int duracionMinutos = 60, int? nhcl = null);
    Task<PeluqueriaResultadoDto> CrearCitaAsync(int idEmpresa, PeluqueriaCrearCitaRequest req, int? idUsuarioCreo = null, int? idClienteForzado = null);
    Task<List<PeluqueriaCitaDto>> ObtenerCitasAsync(int? idLocalidad, DateTime? desde = null, DateTime? hasta = null, int? idResponsable = null, string? estado = null);
    Task<List<PeluqueriaCitaDto>> ObtenerCitasMovilAsync(int idEmpresa, int idCliente, int nhcl);
    Task<PeluqueriaResultadoDto> CambiarEstadoCitaAsync(int idCita, string nuevoEstado, string? motivo = null, int? idEmpresaForzada = null, int? idClienteForzado = null);
    Task<PeluqueriaResultadoDto> ConvertirCitaEnOrdenAsync(int idCita);
    Task<PeluqueriaResultadoDto> CrearOrdenDirectaAsync(int idLocalidad, int nhcl, int? idResponsable, string? observaciones, List<int>? serviciosIds = null);
    Task<List<PeluqueriaOrdenResumenDto>> ObtenerOrdenesAsync(int? idLocalidad, string? estado = null, string? buscar = null);
    Task<PeluqueriaOrdenResumenDto?> ObtenerOrdenPorIdAsync(int idOrden);
    Task<List<PeluqueriaOrdenResumenDto>> ObtenerOrdenesParaFacturarAsync(string? buscar = null, int? idOrden = null);
    Task<PeluqueriaOrdenResumenDto?> ObtenerOrdenActivaMovilAsync(int idEmpresa, int nhcl);
    Task<(bool Exito, string Mensaje)> IniciarAtencionOrdenAsync(int idOrden);
    Task<(bool Exito, string Mensaje)> CambiarEstadoOrdenAsync(int idOrden, string nuevoEstado, string? nota = null);
    Task<(bool Exito, string Mensaje)> DevolverOrdenAEsperaAsync(int idOrden, string? motivo = null);
    Task<(bool Exito, string Mensaje)> GuardarMiniTriajeYNotasAsync(PeluqueriaTriajeUpdateRequest req);
    Task<(bool Exito, string Mensaje)> AgregarServicioOrdenAsync(int idOrden, int codigoProducto, decimal cantidad = 1m);
    Task<(bool Exito, string Mensaje)> AgregarAplicacionPreventivaAsync(PeluqueriaAplicacionRequest req);
    Task<(bool Exito, string Mensaje)> AgregarInsumoOrdenAsync(PeluqueriaInsumoRequest req);
    Task<(bool Exito, string Mensaje)> QuitarDetalleOrdenAsync(int idOrden, int idDetalle);
    Task<(bool Exito, string Mensaje, PeluqueriaFotoDto? Foto)> GuardarFotoOrdenAsync(int idOrden, string etapa, string nombreArchivo, byte[] contenido, string? descripcion = null);
    Task<(bool Exito, string Mensaje)> EliminarFotoOrdenAsync(int idOrden, int idFoto);
    (string Ruta, string ContentType)? ResolverRutaFotoFisica(int idEmpresa, int idOrden, string? nombreArchivo);
    Task<string?> ObtenerNombreFotoMovilAsync(int idEmpresa, int nhcl, int idOrden, int idFoto);
    Task<(bool Exito, string Mensaje)> MarcarOrdenFacturadaAsync(int idOrden, int codFactura, string numeroFactura, int idUsuario, string nombreUsuario);
}

public sealed class PeluqueriaService : IPeluqueriaService
{
    public const int MaxFotoBytes = 5 * 1024 * 1024;
    private static readonly string[] EtapasOrdenFlujo = ["EN_ESPERA", "PREPARANDO", "EN_SERVICIO", "LISTO_RETIRO", "ENTREGADO"];
    private static readonly HashSet<string> EtapasFoto = new(StringComparer.OrdinalIgnoreCase) { "ANTES", "DURANTE", "DESPUES" };
    private static readonly HashSet<string> EstadosCitaValidos = new(StringComparer.OrdinalIgnoreCase)
        { "PROGRAMADA", "CONFIRMADA", "EN_ATENCION", "COMPLETADA", "CANCELADA" };

    private static volatile bool _schemaListo;
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);

    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly IAuthService _auth;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<PeluqueriaService> _logger;
    private readonly NotificacionClinicaHub? _notificacionHub;

    public PeluqueriaService(
        ISqlDataService db,
        SessionStateService session,
        IAuthService auth,
        IWebHostEnvironment env,
        ILogger<PeluqueriaService> logger,
        NotificacionClinicaHub? notificacionHub = null)
    {
        _db = db;
        _session = session;
        _auth = auth;
        _env = env;
        _logger = logger;
        _notificacionHub = notificacionHub;
    }

    private sealed record SedeEmpresaRow(int IdLocalidad, int IdEmpresa, int IdSucursal, string Nombre);
    private sealed class ProductoRow
    {
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public int? IdSubcategoria { get; set; }
        public string Subcategoria { get; set; } = string.Empty;
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal FactorConversion { get; set; } = 1m;
        public decimal PrecioUnitario { get; set; }
        public string? CodigoImpuestoSri { get; set; }
        public string? PorcentajeImpuestoRaw { get; set; }
        public bool ManejaInventario { get; set; }
        public decimal StockDisponible { get; set; }
    }

    public async Task EnsureSchemaAsync()
    {
        if (_schemaListo) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (_schemaListo) return;
            const string sql = """
                IF OBJECT_ID(N'dbo.vt_peluqueria_personal', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_personal (
                        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdEmpresa INT NOT NULL,
                        IdUsuario INT NOT NULL,
                        Activo BIT NOT NULL CONSTRAINT DF_vt_pel_pers_Activo DEFAULT (1),
                        Observaciones NVARCHAR(300) NULL,
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_pers_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        CONSTRAINT UQ_vt_peluqueria_personal_EmpUsr UNIQUE (IdEmpresa, IdUsuario)
                    );
                END;
                IF OBJECT_ID(N'dbo.vt_peluqueria_cita', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_cita (
                        IdCita INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        FolioEmpresa BIGINT NOT NULL,
                        IdEmpresa INT NOT NULL,
                        IdLocalidad INT NOT NULL,
                        IdCliente INT NOT NULL,
                        Nhcl INT NOT NULL,
                        MascotaNombre NVARCHAR(150) NOT NULL,
                        ClienteNombre NVARCHAR(200) NOT NULL,
                        ClienteTelefono NVARCHAR(50) NULL,
                        IdResponsable INT NOT NULL,
                        FechaCita DATE NOT NULL,
                        HoraInicio VARCHAR(5) NOT NULL,
                        HoraFin VARCHAR(5) NOT NULL,
                        DuracionMinutos INT NOT NULL CONSTRAINT DF_vt_pel_cita_Dur DEFAULT (60),
                        ServiciosResumen NVARCHAR(600) NULL,
                        ServiciosIdsJson NVARCHAR(MAX) NULL,
                        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_pel_cita_Est DEFAULT ('PROGRAMADA'),
                        Origen VARCHAR(15) NOT NULL CONSTRAINT DF_vt_pel_cita_Orig DEFAULT ('WEB'),
                        Observaciones NVARCHAR(500) NULL,
                        MotivoCancelacion NVARCHAR(300) NULL,
                        IdOrdenGenerada INT NULL,
                        IdUsuarioCreo INT NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_cita_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_cita_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        CONSTRAINT UQ_vt_peluqueria_cita_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
                    );
                END;
                IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_orden (
                        IdOrden INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        FolioEmpresa BIGINT NOT NULL,
                        IdEmpresa INT NOT NULL,
                        IdLocalidad INT NOT NULL,
                        IdSucursalInventario INT NOT NULL,
                        IdCita INT NULL,
                        IdCliente INT NOT NULL,
                        ClienteNombre NVARCHAR(200) NOT NULL,
                        ClienteIdentificacion NVARCHAR(25) NULL,
                        ClienteTelefono NVARCHAR(50) NULL,
                        ClienteCorreo NVARCHAR(200) NULL,
                        Nhcl INT NOT NULL,
                        MascotaNombre NVARCHAR(150) NOT NULL,
                        MascotaEspecie NVARCHAR(80) NULL,
                        MascotaRaza NVARCHAR(100) NULL,
                        IdResponsableAsignado INT NULL,
                        IdUsuarioCreo INT NULL,
                        IdUsuarioInicio INT NULL,
                        IdUsuarioFinalizo INT NULL,
                        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_pel_ord_Est DEFAULT ('EN_ESPERA'),
                        Temperamento VARCHAR(30) NULL,
                        Peso DECIMAL(10,2) NULL,
                        Temperatura DECIMAL(5,2) NULL,
                        EstadoPelaje NVARCHAR(120) NULL,
                        AlergiasAdvertencias NVARCHAR(400) NULL,
                        ObservacionesIngreso NVARCHAR(500) NULL,
                        NotasPeluquero NVARCHAR(1000) NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ord_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaInicio DATETIME2 NULL,
                        FechaInicioBano DATETIME2 NULL,
                        FechaInicioCorte DATETIME2 NULL,
                        FechaPreparando DATETIME2 NULL,
                        FechaEnServicio DATETIME2 NULL,
                        FechaListoRetiro DATETIME2 NULL,
                        FechaEntrega DATETIME2 NULL,
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ord_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Sub DEFAULT (0),
                        TotalIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Iva DEFAULT (0),
                        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Tot DEFAULT (0),
                        EnviadoFacturacion BIT NOT NULL CONSTRAINT DF_vt_pel_ord_EnvFact DEFAULT (0),
                        Facturado BIT NOT NULL CONSTRAINT DF_vt_pel_ord_Fact DEFAULT (0),
                        CodFactura INT NULL,
                        NumeroFactura VARCHAR(50) NULL,
                        FechaFacturado DATETIME2 NULL,
                        CONSTRAINT UQ_vt_peluqueria_orden_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
                    );
                END;
                IF OBJECT_ID(N'dbo.vt_peluqueria_orden_det', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_orden_det (
                        IdDetalle INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_det_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
                        TipoLinea VARCHAR(20) NOT NULL CONSTRAINT DF_vt_pel_det_Tipo DEFAULT ('SERVICIO'),
                        SubtipoAplicacion VARCHAR(30) NULL,
                        CodigoProducto INT NOT NULL,
                        CodigoPrincipal NVARCHAR(70) NULL,
                        NombreItem NVARCHAR(500) NOT NULL,
                        Subcategoria NVARCHAR(150) NULL,
                        UnidadMedida VARCHAR(30) NULL,
                        FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_Factor DEFAULT (1),
                        PorPaquete BIT NOT NULL CONSTRAINT DF_vt_pel_det_PorPaq DEFAULT (0),
                        Cantidad DECIMAL(18,4) NOT NULL,
                        CantidadBase DECIMAL(18,4) NOT NULL,
                        PrecioUnitario DECIMAL(18,4) NOT NULL,
                        TarifaIva DECIMAL(5,2) NOT NULL CONSTRAINT DF_vt_pel_det_TarIva DEFAULT (0),
                        CodigoImpuestoSri VARCHAR(10) NOT NULL CONSTRAINT DF_vt_pel_det_CodImp DEFAULT ('2'),
                        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Sub DEFAULT (0),
                        ValorIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Iva DEFAULT (0),
                        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Tot DEFAULT (0),
                        ManejaInventario BIT NOT NULL CONSTRAINT DF_vt_pel_det_ManInv DEFAULT (0),
                        CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_CantRes DEFAULT (0),
                        YaDescargadoInventario BIT NOT NULL CONSTRAINT DF_vt_pel_det_Desc DEFAULT (0),
                        IdVacuna INT NULL,
                        Observacion NVARCHAR(300) NULL,
                        IdUsuarioRegistro INT NULL,
                        FechaRegistro DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_det_FecReg DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;
                IF OBJECT_ID(N'dbo.vt_peluqueria_evento', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_evento (
                        IdEvento INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_ev_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
                        IdEmpresa INT NOT NULL,
                        TipoEvento VARCHAR(30) NOT NULL,
                        EstadoAnterior VARCHAR(25) NULL,
                        EstadoNuevo VARCHAR(25) NULL,
                        IdUsuario INT NULL,
                        NombreUsuario NVARCHAR(150) NULL,
                        RolUsuario NVARCHAR(80) NULL,
                        Detalle NVARCHAR(400) NULL,
                        FechaEvento DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ev_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;
                IF OBJECT_ID(N'dbo.vt_peluqueria_foto', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_peluqueria_foto (
                        IdFoto INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_foto_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
                        IdEmpresa INT NOT NULL,
                        Etapa VARCHAR(20) NOT NULL CONSTRAINT DF_vt_pel_foto_Etapa DEFAULT ('DESPUES'),
                        NombreArchivo NVARCHAR(260) NOT NULL,
                        Descripcion NVARCHAR(300) NULL,
                        IdUsuarioSubio INT NULL,
                        FechaSubida DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_foto_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;
                IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'Peluqueria') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD Peluqueria BIT NOT NULL CONSTRAINT DF_VT_SUSCRIPCION_Peluqueria DEFAULT (0);
                IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.vt_peluqueria_orden', N'FechaPreparando') IS NULL
                    ALTER TABLE dbo.vt_peluqueria_orden ADD FechaPreparando DATETIME2 NULL;
                IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.vt_peluqueria_orden', N'FechaEnServicio') IS NULL
                    ALTER TABLE dbo.vt_peluqueria_orden ADD FechaEnServicio DATETIME2 NULL;
                IF OBJECT_ID(N'dbo.vt_peluqueria_orden_det', N'U') IS NOT NULL
                   AND COL_LENGTH(N'dbo.vt_peluqueria_orden_det', N'CantidadReservada') IS NULL
                    ALTER TABLE dbo.vt_peluqueria_orden_det ADD CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_CantRes DEFAULT (0);
                """;
            await _db.ExecuteAsync(sql);
            _schemaListo = true;
        }
        finally { SchemaLock.Release(); }
    }

    public async Task<bool> TieneModuloPeluqueriaActivoEmpresaAsync(int idEmpresa)
    {
        if (idEmpresa <= 0) return false;
        await EnsureSchemaAsync();
        var row = await _db.QueryFirstOrDefaultAsync<(string Plan, bool Peluqueria, DateTime? VigenciaHasta)?>(
            """
            SELECT TOP (1) RTRIM(ISNULL([Plan], '')) AS [Plan],
                   ISNULL(Peluqueria, 0) AS Peluqueria,
                   VigenciaHasta
            FROM dbo.VT_SUSCRIPCION_COMPRA WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND Estado = 'Activa'
            ORDER BY Fecha DESC;
            """,
            new { IdEmpresa = idEmpresa });

        if (row is null) return true;
        if (row.Value.VigenciaHasta.HasValue && row.Value.VigenciaHasta.Value <= DateTime.UtcNow)
            return false;

        return string.Equals(row.Value.Plan, "hospital", StringComparison.OrdinalIgnoreCase) || row.Value.Peluqueria;
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesWebAsync()
    {
        if (!_session.IsAuthenticated) return [];
        return await _auth.ObtenerLocalidadesUsuarioAsync(soloEmpresa: true);
    }

    public async Task<List<PeluqueriaServicioDto>> ObtenerServiciosPeluqueriaAsync(int idLocalidad, string? buscar = null)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return [];
        return await ObtenerServiciosPeluqueriaEmpresaAsync(sede.IdEmpresa, buscar);
    }

    public async Task<List<PeluqueriaServicioDto>> ObtenerServiciosPeluqueriaEmpresaAsync(int idEmpresa, string? buscar = null)
    {
        if (idEmpresa <= 0) return [];
        var filtro = (buscar ?? string.Empty).Trim();
        const string sql = """
            SELECT
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                p.IDSUBTIPO AS IdSubcategoria,
                RTRIM(ISNULL(ps.DESCRIPCION, 'Peluquería')) AS Subcategoria,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            WHERE p.IDEMPRESA = @IdEmpresa
              AND ISNULL(p.ESTADO, 1) <> 0
              AND UPPER(LTRIM(RTRIM(ISNULL(pt.DESCRIPCION, '')))) IN ('PELUQUERÍA', 'PELUQUERIA')
              AND (@Filtro = '' OR p.NOMBRE LIKE CONCAT('%', @Filtro, '%') OR p.CODIGO_PRINCIPAL LIKE CONCAT('%', @Filtro, '%') OR ISNULL(ps.DESCRIPCION, '') LIKE CONCAT('%', @Filtro, '%'))
            ORDER BY ISNULL(ps.DESCRIPCION, ''), p.NOMBRE;
            """;
        var rows = await _db.QueryAsync<ProductoRow>(sql, new { IdEmpresa = idEmpresa, Filtro = filtro });
        return rows.Select(r => new PeluqueriaServicioDto
        {
            CodigoProducto = r.CodigoProducto,
            CodigoPrincipal = r.CodigoPrincipal,
            Nombre = r.Nombre,
            IdSubcategoria = r.IdSubcategoria,
            Subcategoria = r.Subcategoria,
            PrecioUnitario = r.PrecioUnitario,
            TarifaIva = NormalizarTarifaIva(r.CodigoImpuestoSri, r.PorcentajeImpuestoRaw),
            CodigoImpuestoSri = string.IsNullOrWhiteSpace(r.CodigoImpuestoSri) ? "2" : r.CodigoImpuestoSri.Trim()
        }).ToList();
    }

    public async Task<List<PeluqueriaProductoPreventivoDto>> ObtenerProductosPreventivosAsync(int idLocalidad, string subtipo)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return [];

        var key = (subtipo ?? string.Empty).Trim().ToLowerInvariant();
        string condSub = key.Contains("desparasit")
            ? "(UPPER(ISNULL(ps.DESCRIPCION,'')) LIKE '%DESPARASIT%' AND UPPER(ISNULL(ps.DESCRIPCION,'')) NOT LIKE '%EXTERN%')"
            : key.Contains("extern")
                ? "(UPPER(ISNULL(ps.DESCRIPCION,'')) LIKE '%EXTERN%' OR UPPER(ISNULL(ps.DESCRIPCION,'')) LIKE '%ANTIPARASIT%')"
                : "(UPPER(ISNULL(ps.DESCRIPCION,'')) LIKE '%VACUN%' OR UPPER(ISNULL(pt.DESCRIPCION,'')) LIKE '%VACUN%')";

        var sql = $"""
            SELECT
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                RTRIM(ISNULL(ps.DESCRIPCION, pt.DESCRIPCION)) AS Subcategoria,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS bit) AS ManejaInventario,
                CAST(ISNULL(ex.StockLibre, 0) AS decimal(18,4)) AS StockDisponible
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            OUTER APPLY (
                SELECT SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0
                                THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END) AS StockLibre
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                WHERE e.codigo_producto = p.CODIGO
                  AND e.id_empresa = @IdEmpresa
                  AND e.id_sucursal = @IdSucursal
            ) ex
            WHERE p.IDEMPRESA = @IdEmpresa
              AND ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
              AND {condSub}
            ORDER BY CASE WHEN ISNULL(p.INVENTARIO, 1) = 0 OR ISNULL(ex.StockLibre, 0) > 0 THEN 0 ELSE 1 END, p.NOMBRE;
            """;

        var rows = await _db.QueryAsync<ProductoRow>(sql, new { sede.IdEmpresa, sede.IdSucursal });
        return MapearProductosPreventivos(rows);
    }

    public async Task<List<PeluqueriaProductoPreventivoDto>> ObtenerInsumosConStockAsync(int idLocalidad, string? buscar = null)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return [];
        var filtro = (buscar ?? string.Empty).Trim();

        const string sql = """
            SELECT TOP (60)
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                RTRIM(ISNULL(ps.DESCRIPCION, pt.DESCRIPCION)) AS Subcategoria,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS bit) AS ManejaInventario,
                CAST(ISNULL(ex.StockLibre, 0) AS decimal(18,4)) AS StockDisponible
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            OUTER APPLY (
                SELECT SUM(CASE WHEN e.stock_actual - ISNULL(e.stock_reservado, 0) > 0
                                THEN e.stock_actual - ISNULL(e.stock_reservado, 0) ELSE 0 END) AS StockLibre
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                WHERE e.codigo_producto = p.CODIGO
                  AND e.id_empresa = @IdEmpresa
                  AND e.id_sucursal = @IdSucursal
            ) ex
            WHERE p.IDEMPRESA = @IdEmpresa
              AND ISNULL(p.ESTADO, 1) <> 0
              AND ISNULL(UPPER(p.TIPOCOMPRAVENA), 'B') NOT IN ('S', 'SERVICIO')
              AND (ISNULL(p.INVENTARIO, 1) = 0 OR ISNULL(ex.StockLibre, 0) > 0)
              AND (@Filtro = '' OR p.NOMBRE LIKE CONCAT('%', @Filtro, '%') OR p.CODIGO_PRINCIPAL LIKE CONCAT('%', @Filtro, '%'))
            ORDER BY p.NOMBRE;
            """;

        var rows = await _db.QueryAsync<ProductoRow>(sql, new { sede.IdEmpresa, sede.IdSucursal, Filtro = filtro });
        return MapearProductosPreventivos(rows);
    }

    public async Task<List<PeluqueriaPersonalDto>> ObtenerPersonalHabilitadoAsync(int idEmpresa, int? idLocalidad = null)
    {
        if (idEmpresa <= 0) return [];
        await EnsureSchemaAsync();
        const string sql = """
            SELECT
                u.user_numero AS IdUsuario,
                RTRIM(ISNULL(u.user_nombre, '')) AS Nombre,
                RTRIM(ISNULL(t.tipuser_descripcion, 'Personal')) AS Rol,
                CAST(CASE WHEN ISNULL(u.user_tipouser_numero, 0) = 15
                               OR UPPER(ISNULL(t.tipuser_descripcion, '')) LIKE '%PELUQUER%'
                               OR UPPER(ISNULL(t.tipuser_descripcion, '')) LIKE '%GROOM%'
                          THEN 1 ELSE 0 END AS bit) AS EsPeluqueroRol
            FROM dbo.vt_usuarios u WITH (NOLOCK)
            LEFT JOIN dbo.vt_tipos_usuarios t WITH (NOLOCK) ON t.tipuser_numero = u.user_tipouser_numero
            LEFT JOIN dbo.vt_peluqueria_personal pp WITH (NOLOCK) ON pp.IdEmpresa = u.idEmpresa AND pp.IdUsuario = u.user_numero
            WHERE u.idEmpresa = @IdEmpresa
              AND ISNULL(u.user_estado, 'A') = 'A'
              AND (
                  ISNULL(u.user_tipouser_numero, 0) = 15
                  OR UPPER(ISNULL(t.tipuser_descripcion, '')) LIKE '%PELUQUER%'
                  OR UPPER(ISNULL(t.tipuser_descripcion, '')) LIKE '%GROOM%'
                  OR ISNULL(pp.Activo, 0) = 1
              )
              AND (
                  @IdLocalidad IS NULL OR @IdLocalidad <= 0
                  OR EXISTS (
                      SELECT 1 FROM dbo.vt_usuarioLocalidades ul WITH (NOLOCK)
                      WHERE ul.ul_idUsuario = u.user_numero AND ul.ul_idLocalidad = @IdLocalidad AND ISNULL(ul.ul_estado, 'A') = 'A'
                  )
                  OR NOT EXISTS (
                      SELECT 1 FROM dbo.vt_usuarioLocalidades ul2 WITH (NOLOCK)
                      WHERE ul2.ul_idUsuario = u.user_numero AND ISNULL(ul2.ul_estado, 'A') = 'A'
                  )
              )
            ORDER BY EsPeluqueroRol DESC, u.user_nombre;
            """;
        return (await _db.QueryAsync<PeluqueriaPersonalDto>(sql, new { IdEmpresa = idEmpresa, IdLocalidad = idLocalidad })).ToList();
    }

    public async Task<bool> UsuarioHabilitadoPeluqueriaAsync(int idUsuario)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp || idUsuario <= 0) return false;
        await EnsureSchemaAsync();
        return await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.vt_peluqueria_personal WITH (NOLOCK) WHERE IdEmpresa = @IdEmp AND IdUsuario = @IdUsuario AND Activo = 1;",
            new { IdEmp = idEmp, IdUsuario = idUsuario }) > 0;
    }

    public async Task<HashSet<int>> ObtenerIdsPersonalHabilitadoEmpresaAsync()
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return [];
        await EnsureSchemaAsync();
        return (await _db.QueryAsync<int>(
            "SELECT IdUsuario FROM dbo.vt_peluqueria_personal WITH (NOLOCK) WHERE IdEmpresa = @IdEmp AND Activo = 1;",
            new { IdEmp = idEmp })).ToHashSet();
    }

    public async Task GuardarHabilitacionPersonalAsync(int idUsuario, bool habilitado)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp || idUsuario <= 0) return;
        await EnsureSchemaAsync();
        const string sql = """
            MERGE dbo.vt_peluqueria_personal WITH (HOLDLOCK) AS target
            USING (SELECT @IdEmpresa AS IdEmpresa, @IdUsuario AS IdUsuario) AS src
               ON target.IdEmpresa = src.IdEmpresa AND target.IdUsuario = src.IdUsuario
            WHEN MATCHED THEN UPDATE SET Activo = @Activo, FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHEN NOT MATCHED AND @Activo = 1 THEN INSERT (IdEmpresa, IdUsuario, Activo, FechaActualizacion)
                VALUES (@IdEmpresa, @IdUsuario, 1, DATEADD(hour, -5, SYSUTCDATETIME()));
            """;
        await _db.ExecuteAsync(sql, new { IdEmpresa = idEmp, IdUsuario = idUsuario, Activo = habilitado });
    }

    public async Task<List<PeluqueriaPacienteBusquedaDto>> BuscarPacientesAsync(string filtro)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return [];
        var texto = (filtro ?? string.Empty).Trim();
        const string sql = """
            SELECT TOP (30)
                p.mas_nhcl AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS MascotaNombre,
                RTRIM(ISNULL(es.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                c.pa_codigo AS IdCliente,
                LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteIdentificacion,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS ClienteTelefono,
                RTRIM(ISNULL(c.pa_email, '')) AS ClienteCorreo
            FROM dbo.vt_pacientes p WITH (NOLOCK)
            INNER JOIN dbo.vt_clientes c WITH (NOLOCK) ON c.pa_codigo = p.mas_idcliente AND c.idEmpresa = @IdEmpresa
            LEFT JOIN dbo.vt_especie es WITH (NOLOCK) ON es.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r WITH (NOLOCK) ON r.id_raza = p.mas_raza
            WHERE ISNULL(p.mas_estado, 'A') = 'A'
              AND ISNULL(p.fallecido, 0) = 0
              AND ISNULL(c.pa_estado, 'A') = 'A'
              AND (p.idEmpresa = @IdEmpresa OR p.idEmpresa IS NULL)
              AND (@Filtro = ''
                   OR p.mas_nombre LIKE CONCAT('%', @Filtro, '%')
                   OR CAST(p.mas_nhcl AS varchar(20)) = @Filtro
                   OR c.pa_cedula LIKE CONCAT('%', @Filtro, '%')
                   OR c.pa_nombres LIKE CONCAT('%', @Filtro, '%')
                   OR c.pa_apellidos LIKE CONCAT('%', @Filtro, '%')
                   OR CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')) LIKE CONCAT('%', @Filtro, '%'))
            ORDER BY p.mas_nombre;
            """;
        return (await _db.QueryAsync<PeluqueriaPacienteBusquedaDto>(sql, new { IdEmpresa = idEmp, Filtro = texto })).ToList();
    }

    public async Task<List<PeluqueriaSlotDto>> ObtenerSlotsPeluqueriaAsync(
        int idEmpresa, int idLocalidad, int idResponsable, DateTime fecha, int duracionMinutos = 60, int? nhcl = null)
    {
        if (idEmpresa <= 0 || idLocalidad <= 0 || idResponsable <= 0) return [];
        await EnsureSchemaAsync();
        duracionMinutos = Math.Clamp(duracionMinutos, 15, 240);
        var fechaDia = fecha.Date;
        var args = new { IdEmpresa = idEmpresa, IdLocalidad = idLocalidad, IdResponsable = idResponsable, Fecha = fechaDia, Nhcl = nhcl ?? 0 };

        // Cargar bloques base: turnos de vt_horariosMedicos o jornada estándar 08:00-19:00 si no tiene turnos configurados
        var bloques = (await _db.QueryAsync<(string Dia, string Desde, string Hasta)>(
            """
            SELECT RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(hr_dia2)), ''), hr_dia)) AS Dia,
                   RTRIM(hr_desde) AS Desde,
                   RTRIM(hr_hasta) AS Hasta
            FROM dbo.vt_horariosMedicos WITH (NOLOCK)
            WHERE hr_iduser = @IdResponsable
              AND hr_localidad = @IdLocalidad
              AND (hr_vigencia_desde IS NULL OR hr_vigencia_desde <= @Fecha)
              AND (hr_vigencia_hasta IS NULL OR hr_vigencia_hasta >= @Fecha);
            """, args)).ToList();

        var diaEs = fechaDia.DayOfWeek switch
        {
            DayOfWeek.Monday => "Lunes", DayOfWeek.Tuesday => "Martes", DayOfWeek.Wednesday => "Miércoles",
            DayOfWeek.Thursday => "Jueves", DayOfWeek.Friday => "Viernes", DayOfWeek.Saturday => "Sábado",
            _ => "Domingo"
        };
        var rangosBase = new List<(TimeSpan Inicio, TimeSpan Fin)>();
        if (bloques.Count > 0)
        {
            foreach (var b in bloques.Where(x => string.Equals(x.Dia, diaEs, StringComparison.OrdinalIgnoreCase) ||
                                                 string.Equals(x.Dia, fechaDia.DayOfWeek.ToString(), StringComparison.OrdinalIgnoreCase)))
            {
                if (TimeSpan.TryParse(b.Desde, out var ini) && TryParseHoraFin(b.Hasta, out var fin) && fin > ini)
                    rangosBase.Add((ini, fin));
            }
        }
        else
        {
            rangosBase.Add((TimeSpan.FromHours(8), TimeSpan.FromHours(19)));
        }

        var ocupados = new List<(TimeSpan Ini, TimeSpan Fin, string Motivo)>();

        // 1. Bloqueos / excepciones
        foreach (var ex in await _db.QueryAsync<(string Desde, string Hasta)>(
            """
            SELECT RTRIM(cal_desde), RTRIM(cal_hasta)
            FROM dbo.vt_calendarizacionHorariosMedicos WITH (NOLOCK)
            WHERE cal_idmedico = @IdResponsable AND cal_localidad = @IdLocalidad
              AND CAST(cal_fecha AS date) = @Fecha AND ISNULL(cal_estado, 'A') = 'A';
            """, args))
        {
            if (TimeSpan.TryParse(ex.Desde, out var i) && TryParseHoraFin(ex.Hasta, out var f))
                ocupados.Add((i, f, "Bloqueo de horario"));
        }

        // 2. Citas médicas del profesional (o de la misma mascota)
        foreach (var c in await _db.QueryAsync<(string Hora, int IdMedico, int NhclCita, string EstadoCita)>(
            """
            SELECT RTRIM(CAST(ci_hora AS nvarchar(20))), ISNULL(ci_usuario, 0), ISNULL(ci_nhcl, 0),
                   UPPER(LTRIM(RTRIM(ISNULL(CAST(ci_estadocita AS nvarchar(30)), 'N'))))
            FROM dbo.vt_citas WITH (NOLOCK)
            WHERE ci_fecha >= @Fecha AND ci_fecha < DATEADD(day, 1, @Fecha)
              AND (idEmpresa = @IdEmpresa OR idEmpresa IS NULL)
              AND ISNULL(ci_estado, 'A') <> 'I'
              AND UPPER(ISNULL(CAST(ci_estadocita AS nvarchar(30)), 'N')) NOT LIKE 'CANCEL%'
              AND UPPER(ISNULL(CAST(ci_estadocita AS nvarchar(30)), 'N')) <> 'X'
              AND (ci_usuario = @IdResponsable OR (@Nhcl > 0 AND ci_nhcl = @Nhcl));
            """, args))
        {
            if (TimeSpan.TryParse(c.Hora, out var i))
            {
                var motivo = c.IdMedico == idResponsable
                    ? (c.EstadoCita == "E" ? "En consulta médica" : "Cita médica")
                    : (c.EstadoCita == "E" ? "Mascota en consulta médica" : "Mascota en cita médica");
                ocupados.Add((i, i.Add(TimeSpan.FromMinutes(30)), motivo));
            }
        }

        // 3. Cirugías programadas del profesional (o de la misma mascota)
        foreach (var q in await _db.QueryAsync<(string Ini, string Fin, int NhclCir)>(
            """
            SELECT RTRIM(horainicio), RTRIM(horafinalizacion), ISNULL(nhcl, 0)
            FROM dbo.qvt_calendario_cirugias q WITH (NOLOCK)
            INNER JOIN dbo.vt_localidades l WITH (NOLOCK) ON l.loc_id = q.localidad AND l.idEmpresa = @IdEmpresa
            WHERE CAST(q.fechacirugia AS date) = @Fecha AND ISNULL(q.estado, 'A') = 'A'
              AND (
                  q.codmed = @IdResponsable
                  OR ISNULL(q.codanestesiologo, 0) = @IdResponsable
                  OR ISNULL(q.codayudante, 0) = @IdResponsable
                  OR ISNULL(q.codcirculante, 0) = @IdResponsable
                  OR (',' + ISNULL(q.cirujanos_adicionales_ids, '') + ',' LIKE '%,' + CAST(@IdResponsable AS varchar(20)) + ',%')
                  OR (@Nhcl > 0 AND q.nhcl = @Nhcl)
              );
            """, args))
        {
            if (TimeSpan.TryParse(q.Ini, out var i) && TryParseHoraFin(q.Fin, out var f))
            {
                var motivo = nhcl > 0 && q.NhclCir == nhcl ? "Mascota en cirugía" : "Cirugía programada";
                ocupados.Add((i, f, motivo));
            }
        }

        // 4. Otras citas de peluquería del profesional (o de la misma mascota), incluyendo órdenes aún sin facturar
        foreach (var pc in await _db.QueryAsync<(string Ini, string Fin, int NhclPel, bool EnAtencion)>(
            """
            SELECT RTRIM(pc.HoraInicio), RTRIM(pc.HoraFin), pc.Nhcl,
                   CAST(CASE WHEN pc.Estado = 'EN_ATENCION' OR (o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO') THEN 1 ELSE 0 END AS bit) AS EnAtencion
            FROM dbo.vt_peluqueria_cita pc WITH (NOLOCK)
            LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = pc.IdOrdenGenerada
            WHERE pc.IdEmpresa = @IdEmpresa AND pc.FechaCita = @Fecha
              AND pc.Estado <> 'CANCELADA'
              AND (pc.Estado <> 'COMPLETADA' OR (o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO'))
              AND (pc.IdResponsable = @IdResponsable OR (@Nhcl > 0 AND pc.Nhcl = @Nhcl));
            """, args))
        {
            if (TimeSpan.TryParse(pc.Ini, out var i) && TryParseHoraFin(pc.Fin, out var f))
            {
                var motivo = nhcl > 0 && pc.NhclPel == nhcl
                    ? (pc.EnAtencion ? "Mascota en peluquería" : "Mascota ya tiene cita de peluquería")
                    : (pc.EnAtencion ? "En atención peluquería" : "Peluquería agendada");
                ocupados.Add((i, f, motivo));
            }
        }

        var ahoraEc = DateTime.UtcNow.AddHours(-5);
        var slots = new SortedDictionary<string, PeluqueriaSlotDto>(StringComparer.Ordinal);
        var dur = TimeSpan.FromMinutes(duracionMinutos);
        var paso = TimeSpan.FromMinutes(30);

        foreach (var (iniRango, finRango) in rangosBase)
        {
            for (var t = iniRango; t.Add(dur) <= finRango; t += paso)
            {
                var hIni = $"{t.Hours:D2}:{t.Minutes:D2}";
                var tFin = t.Add(dur);
                var hFin = $"{tFin.Hours:D2}:{tFin.Minutes:D2}";
                var conflicto = ocupados.FirstOrDefault(o => t < o.Fin && tFin > o.Ini);
                bool pasado = fechaDia.Add(t) <= ahoraEc;
                bool disp = !pasado && conflicto == default;
                var motivo = pasado ? "Hora pasada" : (conflicto != default ? conflicto.Motivo : "Disponible");
                slots.TryAdd(hIni, new PeluqueriaSlotDto { HoraInicio = hIni, HoraFin = hFin, Disponible = disp, Motivo = motivo });
            }
        }

        return slots.Values.ToList();
    }

    public async Task<PeluqueriaResultadoDto> CrearCitaAsync(
        int idEmpresa, PeluqueriaCrearCitaRequest req, int? idUsuarioCreo = null, int? idClienteForzado = null)
    {
        if (idEmpresa <= 0) return Err("Empresa inválida.");
        if (!await TieneModuloPeluqueriaActivoEmpresaAsync(idEmpresa))
            return Err("Esta veterinaria no tiene habilitado el módulo de Peluquería.");
        if (req.Nhcl <= 0 || req.IdResponsable <= 0 || req.IdLocalidad <= 0)
            return Err("Selecciona sucursal, mascota y responsable.");
        if (!TimeSpan.TryParse(req.HoraInicio, out var tIni))
            return Err("Hora de cita inválida.");

        await EnsureSchemaAsync();
        var dur = Math.Clamp(req.DuracionMinutos, 15, 240);
        var slots = await ObtenerSlotsPeluqueriaAsync(idEmpresa, req.IdLocalidad, req.IdResponsable, req.FechaCita, dur, req.Nhcl);
        var hIni = $"{tIni.Hours:D2}:{tIni.Minutes:D2}";
        var slot = slots.FirstOrDefault(s => s.HoraInicio == hIni);
        if (slot is null || !slot.Disponible)
            return Err($"El horario {hIni} no está disponible ({slot?.Motivo ?? "fuera de turno"}).");

        var pac = await _db.QueryFirstOrDefaultAsync<PeluqueriaPacienteBusquedaDto>(
            """
            SELECT TOP (1)
                p.mas_nhcl AS Nhcl, RTRIM(ISNULL(p.mas_nombre, '')) AS MascotaNombre,
                c.pa_codigo AS IdCliente,
                LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))) AS ClienteNombre,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS ClienteTelefono
            FROM dbo.vt_pacientes p WITH (NOLOCK)
            INNER JOIN dbo.vt_clientes c WITH (NOLOCK) ON c.pa_codigo = p.mas_idcliente AND c.idEmpresa = @IdEmpresa
            WHERE p.mas_nhcl = @Nhcl AND ISNULL(p.mas_estado, 'A') = 'A'
              AND (@CliForz IS NULL OR c.pa_codigo = @CliForz);
            """,
            new { IdEmpresa = idEmpresa, req.Nhcl, CliForz = idClienteForzado });
        if (pac is null) return Err("Mascota no encontrada en esta veterinaria.");

        var servicios = req.ServiciosIds is { Count: > 0 }
            ? (await ObtenerServiciosPeluqueriaEmpresaAsync(idEmpresa))
                .Where(s => req.ServiciosIds.Contains(s.CodigoProducto)).ToList()
            : [];
        var resumenServ = servicios.Count > 0 ? string.Join(", ", servicios.Select(s => s.Nombre)) : null;
        if (resumenServ?.Length > 600) resumenServ = resumenServ[..600];
        var idsJson = servicios.Count > 0 ? JsonSerializer.Serialize(servicios.Select(s => s.CodigoProducto).ToList()) : null;

        var res = await _db.QueryFirstOrDefaultAsync<(int IdCita, long Folio)>(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @Folio BIGINT = (SELECT ISNULL(MAX(FolioEmpresa), 0) + 1 FROM dbo.vt_peluqueria_cita WITH (UPDLOCK, HOLDLOCK) WHERE IdEmpresa = @IdEmpresa);
            INSERT INTO dbo.vt_peluqueria_cita (
                FolioEmpresa, IdEmpresa, IdLocalidad, IdCliente, Nhcl, MascotaNombre,
                ClienteNombre, ClienteTelefono, IdResponsable, FechaCita, HoraInicio, HoraFin,
                DuracionMinutos, ServiciosResumen, ServiciosIdsJson, Estado, Origen, Observaciones,
                IdUsuarioCreo, FechaCreacion, FechaActualizacion
            ) VALUES (
                @Folio, @IdEmpresa, @IdLocalidad, @IdCliente, @Nhcl, @MascotaNombre,
                @ClienteNombre, @ClienteTelefono, @IdResponsable, @FechaCita, @HoraInicio, @HoraFin,
                @DuracionMinutos, @ServiciosResumen, @ServiciosIdsJson, 'PROGRAMADA', @Origen, @Observaciones,
                @IdUsuarioCreo, DATEADD(hour, -5, SYSUTCDATETIME()), DATEADD(hour, -5, SYSUTCDATETIME())
            );
            DECLARE @Id INT = CAST(SCOPE_IDENTITY() AS INT);
            COMMIT TRANSACTION;
            SELECT @Id AS IdCita, @Folio AS Folio;
            """,
            new
            {
                IdEmpresa = idEmpresa, req.IdLocalidad, pac.IdCliente, pac.Nhcl, pac.MascotaNombre,
                pac.ClienteNombre, pac.ClienteTelefono, req.IdResponsable,
                FechaCita = req.FechaCita.Date, HoraInicio = slot.HoraInicio, HoraFin = slot.HoraFin,
                DuracionMinutos = dur, ServiciosResumen = resumenServ, ServiciosIdsJson = idsJson,
                Origen = string.Equals(req.Origen, "MOVIL", StringComparison.OrdinalIgnoreCase) ? "MOVIL" : "WEB",
                Observaciones = LimpiarNullable(req.Observaciones, 500),
                IdUsuarioCreo = idUsuarioCreo ?? (_session.IsAuthenticated ? _session.IdUser : (int?)null)
            });

        _notificacionHub?.NotificarCambio(null);
        return new PeluqueriaResultadoDto
        {
            Exito = true,
            Mensaje = $"Cita PC-{res.Folio:0000} agendada para {pac.MascotaNombre} el {req.FechaCita:dd/MM/yyyy} de {slot.HoraInicio} a {slot.HoraFin}.",
            Id = res.IdCita,
            FolioEmpresa = res.Folio,
            FolioTexto = $"PC-{res.Folio:0000}"
        };
    }

    public async Task<List<PeluqueriaCitaDto>> ObtenerCitasAsync(
        int? idLocalidad, DateTime? desde = null, DateTime? hasta = null, int? idResponsable = null, string? estado = null)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return [];
        await EnsureSchemaAsync();
        var fDesde = (desde ?? DateTime.Today).Date;
        var fHasta = (hasta ?? fDesde).Date;
        var est = string.IsNullOrWhiteSpace(estado) || estado == "TODAS" ? "" : estado.Trim().ToUpperInvariant();

        const string sql = """
            SELECT
                c.IdCita, c.FolioEmpresa, c.IdEmpresa, c.IdLocalidad, c.IdCliente, c.Nhcl,
                c.MascotaNombre, c.ClienteNombre, c.ClienteTelefono, c.IdResponsable,
                c.FechaCita, c.HoraInicio, c.HoraFin, c.DuracionMinutos,
                c.ServiciosResumen, c.ServiciosIdsJson,
                CASE WHEN o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO' AND c.Estado = 'COMPLETADA'
                     THEN 'EN_ATENCION'
                     ELSE c.Estado END AS Estado,
                c.Origen, c.Observaciones, c.MotivoCancelacion, c.IdOrdenGenerada,
                o.FolioEmpresa AS OrdenFolioEmpresa,
                o.Estado AS OrdenEstado,
                CAST(ISNULL(o.Facturado, 0) AS bit) AS OrdenFacturada,
                c.FechaCreacion,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(u.user_nombre, 'Por asignar')) AS ResponsableNombre
            FROM dbo.vt_peluqueria_cita c WITH (NOLOCK)
            LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = c.IdOrdenGenerada
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = c.IdLocalidad
            LEFT JOIN dbo.vt_usuarios u WITH (NOLOCK) ON u.user_numero = c.IdResponsable
            WHERE c.IdEmpresa = @IdEmpresa
              AND (@IdLocalidad <= 0 OR c.IdLocalidad = @IdLocalidad)
              AND (@IdResponsable <= 0 OR c.IdResponsable = @IdResponsable)
              AND (@Estado = '' OR (CASE WHEN o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO' AND c.Estado = 'COMPLETADA' THEN 'EN_ATENCION' ELSE c.Estado END) = @Estado)
              AND c.FechaCita >= @Desde AND c.FechaCita <= @Hasta
            ORDER BY c.FechaCita, c.HoraInicio, c.IdCita;
            """;
        return (await _db.QueryAsync<PeluqueriaCitaDto>(sql, new
        {
            IdEmpresa = idEmp, IdLocalidad = idLocalidad ?? 0, IdResponsable = idResponsable ?? 0,
            Estado = est, Desde = fDesde, Hasta = fHasta
        })).ToList();
    }

    public async Task<List<PeluqueriaCitaDto>> ObtenerCitasMovilAsync(int idEmpresa, int idCliente, int nhcl)
    {
        await EnsureSchemaAsync();
        const string sql = """
            SELECT TOP (60)
                c.IdCita, c.FolioEmpresa, c.IdEmpresa, c.IdLocalidad, c.IdCliente, c.Nhcl,
                c.MascotaNombre, c.ClienteNombre, c.ClienteTelefono, c.IdResponsable,
                c.FechaCita, c.HoraInicio, c.HoraFin, c.DuracionMinutos,
                c.ServiciosResumen, c.ServiciosIdsJson,
                CASE WHEN o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO' AND c.Estado = 'COMPLETADA'
                     THEN 'EN_ATENCION'
                     ELSE c.Estado END AS Estado,
                c.Origen, c.Observaciones, c.MotivoCancelacion, c.IdOrdenGenerada,
                o.FolioEmpresa AS OrdenFolioEmpresa,
                o.Estado AS OrdenEstado,
                CAST(ISNULL(o.Facturado, 0) AS bit) AS OrdenFacturada,
                c.FechaCreacion,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(u.user_nombre, 'Por asignar')) AS ResponsableNombre
            FROM dbo.vt_peluqueria_cita c WITH (NOLOCK)
            LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = c.IdOrdenGenerada
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = c.IdLocalidad
            LEFT JOIN dbo.vt_usuarios u WITH (NOLOCK) ON u.user_numero = c.IdResponsable
            WHERE c.IdEmpresa = @IdEmpresa AND c.IdCliente = @IdCliente AND c.Nhcl = @Nhcl
            ORDER BY c.FechaCita DESC, c.HoraInicio DESC;
            """;
        return (await _db.QueryAsync<PeluqueriaCitaDto>(sql, new { IdEmpresa = idEmpresa, IdCliente = idCliente, Nhcl = nhcl })).ToList();
    }

    public async Task<PeluqueriaResultadoDto> CambiarEstadoCitaAsync(
        int idCita, string nuevoEstado, string? motivo = null, int? idEmpresaForzada = null, int? idClienteForzado = null)
    {
        var idEmp = idEmpresaForzada ?? (_session.EmpresaId ?? 0);
        if (idEmp <= 0 || idCita <= 0) return Err("Cita inválida.");
        var est = (nuevoEstado ?? "").Trim().ToUpperInvariant();
        if (!EstadosCitaValidos.Contains(est)) return Err("Estado de cita no válido.");

        await EnsureSchemaAsync();
        var rows = await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_cita
            SET Estado = @Estado,
                MotivoCancelacion = CASE WHEN @Estado = 'CANCELADA' THEN @Motivo ELSE MotivoCancelacion END,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa
              AND (@CliForz IS NULL OR IdCliente = @CliForz)
              AND Estado NOT IN ('CANCELADA', 'COMPLETADA');
            """,
            new { IdCita = idCita, IdEmpresa = idEmp, Estado = est, Motivo = LimpiarNullable(motivo, 300), CliForz = idClienteForzado });
        if (rows <= 0) return Err("No se pudo actualizar la cita.");
        _notificacionHub?.NotificarCambio(null);
        return new PeluqueriaResultadoDto { Exito = true, Mensaje = $"Cita actualizada a {EtiquetaEstadoCita(est)}.", Id = idCita };
    }

    public async Task<PeluqueriaResultadoDto> ConvertirCitaEnOrdenAsync(int idCita)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return Err("Sesión inválida.");
        await EnsureSchemaAsync();
        var cita = await _db.QueryFirstOrDefaultAsync<PeluqueriaCitaDto>(
            "SELECT * FROM dbo.vt_peluqueria_cita WITH (NOLOCK) WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa;",
            new { IdCita = idCita, IdEmpresa = idEmp });
        if (cita is null) return Err("Cita no encontrada.");
        if (cita.IdOrdenGenerada is > 0)
            return new PeluqueriaResultadoDto { Exito = true, Mensaje = "La cita ya tiene una orden creada.", Id = cita.IdOrdenGenerada.Value };
        if (cita.Estado == "CANCELADA") return Err("No puedes recibir una cita cancelada.");

        var serviciosIds = new List<int>();
        if (!string.IsNullOrWhiteSpace(cita.ServiciosIdsJson))
        {
            try { serviciosIds = JsonSerializer.Deserialize<List<int>>(cita.ServiciosIdsJson) ?? []; }
            catch { serviciosIds = []; }
        }

        var resOrd = await CrearOrdenInternaAsync(cita.IdLocalidad, cita.Nhcl, cita.IdResponsable, cita.Observaciones, serviciosIds, cita.IdCita);
        if (!resOrd.Exito) return resOrd;

        await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_cita
            SET Estado = 'EN_ATENCION', IdOrdenGenerada = @IdOrden, FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa;
            """,
            new { IdOrden = resOrd.Id, IdCita = idCita, IdEmpresa = idEmp });
        return resOrd;
    }

    public Task<PeluqueriaResultadoDto> CrearOrdenDirectaAsync(
        int idLocalidad, int nhcl, int? idResponsable, string? observaciones, List<int>? serviciosIds = null)
        => CrearOrdenInternaAsync(idLocalidad, nhcl, idResponsable, observaciones, serviciosIds, null);

    private async Task<PeluqueriaResultadoDto> CrearOrdenInternaAsync(
        int idLocalidad, int nhcl, int? idResponsable, string? observaciones, List<int>? serviciosIds, int? idCita)
    {
        var sede = await ResolverSedeWebAsync(idLocalidad);
        if (sede is null) return Err("Sucursal no autorizada.");
        await EnsureSchemaAsync();

        var pac = await _db.QueryFirstOrDefaultAsync<PeluqueriaPacienteBusquedaDto>(
            """
            SELECT TOP (1)
                p.mas_nhcl AS Nhcl, RTRIM(ISNULL(p.mas_nombre, '')) AS MascotaNombre,
                RTRIM(ISNULL(es.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                c.pa_codigo AS IdCliente,
                LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteIdentificacion,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS ClienteTelefono,
                RTRIM(ISNULL(c.pa_email, '')) AS ClienteCorreo
            FROM dbo.vt_pacientes p WITH (NOLOCK)
            INNER JOIN dbo.vt_clientes c WITH (NOLOCK) ON c.pa_codigo = p.mas_idcliente AND c.idEmpresa = @IdEmpresa
            LEFT JOIN dbo.vt_especie es WITH (NOLOCK) ON es.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r WITH (NOLOCK) ON r.id_raza = p.mas_raza
            WHERE p.mas_nhcl = @Nhcl AND ISNULL(p.mas_estado, 'A') = 'A';
            """,
            new { sede.IdEmpresa, Nhcl = nhcl });
        if (pac is null) return Err("No se encontró la mascota seleccionada.");

        // Precargar últimos valores clínicos / de peluquería conocidos del paciente (peso, temperamento, alergias)
        var previas = await _db.QueryFirstOrDefaultAsync<(decimal? Peso, string? Temperamento, string? Alergias)?>(
            """
            DECLARE @Peso DECIMAL(10,2) = NULL, @FecPeso DATETIME2 = NULL;
            DECLARE @PesoMed DECIMAL(10,2) = NULL, @FecMed DATETIME2 = NULL;
            DECLARE @PesoPac DECIMAL(10,2) = NULL;
            DECLARE @Temp VARCHAR(30) = NULL, @TempMed VARCHAR(40) = NULL, @ColorTriaje VARCHAR(30) = NULL;
            DECLARE @Alerg NVARCHAR(400) = NULL;

            SELECT TOP (1) @Peso = Peso, @FecPeso = FechaActualizacion
            FROM dbo.vt_peluqueria_orden WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND Nhcl = @Nhcl AND Estado <> 'CANCELADO' AND ISNULL(Peso, 0) > 0
            ORDER BY FechaActualizacion DESC, IdOrden DESC;

            SELECT TOP (1) @PesoMed = TRY_CONVERT(decimal(10,2), f.peso), @FecMed = f.med_fecha
            FROM dbo.vt_fichamedica f WITH (NOLOCK)
            LEFT JOIN dbo.vt_ordenAtencion o WITH (NOLOCK) ON o.ordenAten_id = f.med_orden
            WHERE f.med_nhcl = @Nhcl AND ISNULL(o.idEmpresa, @IdEmpresa) = @IdEmpresa AND TRY_CONVERT(decimal(10,2), f.peso) > 0
            ORDER BY f.med_fecha DESC, f.sec DESC;

            SELECT TOP (1) @PesoPac = CASE WHEN TRY_CONVERT(decimal(10,2), tue_peso) > 0 THEN TRY_CONVERT(decimal(10,2), tue_peso) ELSE NULL END,
                           @ColorTriaje = LOWER(RTRIM(ISNULL(mas_colortriaje, '')))
            FROM dbo.vt_pacientes WITH (NOLOCK)
            WHERE mas_nhcl = @Nhcl;

            IF @Peso IS NULL AND @PesoMed IS NOT NULL SET @Peso = @PesoMed;
            ELSE IF @Peso IS NOT NULL AND @PesoMed IS NOT NULL AND @FecMed > @FecPeso SET @Peso = @PesoMed;
            IF @Peso IS NULL SET @Peso = @PesoPac;

            SELECT TOP (1) @Temp = NULLIF(RTRIM(Temperamento), '')
            FROM dbo.vt_peluqueria_orden WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND Nhcl = @Nhcl AND Estado <> 'CANCELADO' AND NULLIF(RTRIM(ISNULL(Temperamento, '')), '') IS NOT NULL
            ORDER BY FechaActualizacion DESC, IdOrden DESC;

            IF @Temp IS NULL
            BEGIN
                SELECT TOP (1) @TempMed = UPPER(RTRIM(ISNULL(f.temperamento, '')))
                FROM dbo.vt_fichamedica f WITH (NOLOCK)
                LEFT JOIN dbo.vt_ordenAtencion o WITH (NOLOCK) ON o.ordenAten_id = f.med_orden
                WHERE f.med_nhcl = @Nhcl AND ISNULL(o.idEmpresa, @IdEmpresa) = @IdEmpresa AND NULLIF(RTRIM(ISNULL(f.temperamento, '')), '') IS NOT NULL
                ORDER BY f.med_fecha DESC, f.sec DESC;

                SET @Temp = CASE
                    WHEN @TempMed LIKE '%AGRESIV%' THEN 'AGRESIVO'
                    WHEN @TempMed LIKE '%DEFENSIV%' THEN 'DEFENSIVO'
                    WHEN @TempMed LIKE '%NERVIOS%' OR @TempMed LIKE '%TIMID%' OR @TempMed LIKE '%TÍMID%' THEN 'TIMIDO'
                    WHEN @TempMed LIKE '%TRANQUIL%' OR @TempMed LIKE '%SOCIABL%' THEN 'SOCIABLE'
                    WHEN @ColorTriaje = 'red' THEN 'AGRESIVO'
                    WHEN @ColorTriaje = 'yellow' THEN 'DEFENSIVO'
                    WHEN @ColorTriaje = 'green' THEN 'SOCIABLE'
                    ELSE NULL
                END;
            END

            SELECT TOP (1) @Alerg = NULLIF(RTRIM(AlergiasAdvertencias), '')
            FROM dbo.vt_peluqueria_orden WITH (NOLOCK)
            WHERE IdEmpresa = @IdEmpresa AND Nhcl = @Nhcl AND Estado <> 'CANCELADO' AND NULLIF(RTRIM(ISNULL(AlergiasAdvertencias, '')), '') IS NOT NULL
            ORDER BY FechaActualizacion DESC, IdOrden DESC;

            SELECT @Peso AS Peso, @Temp AS Temperamento, @Alerg AS Alergias;
            """,
            new { sede.IdEmpresa, Nhcl = nhcl });

        var res = await _db.QueryFirstOrDefaultAsync<(int IdOrden, long Folio)>(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @Folio BIGINT = (SELECT ISNULL(MAX(FolioEmpresa), 0) + 1 FROM dbo.vt_peluqueria_orden WITH (UPDLOCK, HOLDLOCK) WHERE IdEmpresa = @IdEmpresa);
            INSERT INTO dbo.vt_peluqueria_orden (
                FolioEmpresa, IdEmpresa, IdLocalidad, IdSucursalInventario, IdCita,
                IdCliente, ClienteNombre, ClienteIdentificacion, ClienteTelefono, ClienteCorreo,
                Nhcl, MascotaNombre, MascotaEspecie, MascotaRaza, IdResponsableAsignado,
                IdUsuarioCreo, Estado, Temperamento, Peso, AlergiasAdvertencias,
                ObservacionesIngreso, FechaCreacion, FechaActualizacion
            ) VALUES (
                @Folio, @IdEmpresa, @IdLocalidad, @IdSucursal, @IdCita,
                @IdCliente, @ClienteNombre, @ClienteIdentificacion, @ClienteTelefono, @ClienteCorreo,
                @Nhcl, @MascotaNombre, @Especie, @Raza, @IdResponsable,
                @IdUsuarioCreo, 'EN_ESPERA', @Temperamento, @Peso, @Alergias,
                @Observaciones, DATEADD(hour, -5, SYSUTCDATETIME()), DATEADD(hour, -5, SYSUTCDATETIME())
            );
            DECLARE @Id INT = CAST(SCOPE_IDENTITY() AS INT);
            COMMIT TRANSACTION;
            SELECT @Id AS IdOrden, @Folio AS Folio;
            """,
            new
            {
                sede.IdEmpresa, sede.IdLocalidad, sede.IdSucursal, IdCita = idCita,
                pac.IdCliente, pac.ClienteNombre, pac.ClienteIdentificacion, pac.ClienteTelefono, pac.ClienteCorreo,
                pac.Nhcl, pac.MascotaNombre, pac.Especie, pac.Raza,
                IdResponsable = idResponsable is > 0 ? idResponsable : (int?)null,
                IdUsuarioCreo = _session.IdUser,
                Temperamento = LimpiarNullable(previas?.Temperamento, 30),
                Peso = previas?.Peso,
                Alergias = LimpiarNullable(previas?.Alergias, 400),
                Observaciones = LimpiarNullable(observaciones, 500)
            });

        await RegistrarEventoAsync(res.IdOrden, sede.IdEmpresa, "CREACION", null, "EN_ESPERA",
            idCita.HasValue ? $"Creada desde cita #{idCita}" : "Ingreso directo en peluquería");

        if (serviciosIds is { Count: > 0 })
        {
            foreach (var cod in serviciosIds.Distinct())
                await AgregarServicioOrdenAsync(res.IdOrden, cod, 1m);
        }

        _notificacionHub?.NotificarCambio(null);
        var folioTxt = $"PEL-{res.Folio:0000}";
        return new PeluqueriaResultadoDto
        {
            Exito = true,
            Mensaje = $"Orden {folioTxt} creada y puesta en espera.",
            Id = res.IdOrden,
            FolioEmpresa = res.Folio,
            FolioTexto = folioTxt
        };
    }

    public async Task<List<PeluqueriaOrdenResumenDto>> ObtenerOrdenesAsync(int? idLocalidad, string? estado = null, string? buscar = null)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return [];
        await EnsureSchemaAsync();
        var est = string.IsNullOrWhiteSpace(estado) || estado == "TODAS" ? "" : estado.Trim().ToUpperInvariant();
        var txt = (buscar ?? "").Trim().TrimStart('#');

        const string sql = """
            SELECT TOP (300)
                o.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(ua.user_nombre, 'Sin asignar')) AS ResponsableNombre,
                RTRIM(ISNULL(ui.user_nombre, '')) AS UsuarioInicioNombre,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_orden_det d WITH (NOLOCK) WHERE d.IdOrden = o.IdOrden) AS CantidadItems,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_foto f WITH (NOLOCK) WHERE f.IdOrden = o.IdOrden) AS CantidadFotos
            FROM dbo.vt_peluqueria_orden o WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = o.IdLocalidad
            LEFT JOIN dbo.vt_usuarios ua WITH (NOLOCK) ON ua.user_numero = o.IdResponsableAsignado
            LEFT JOIN dbo.vt_usuarios ui WITH (NOLOCK) ON ui.user_numero = o.IdUsuarioInicio
            WHERE o.IdEmpresa = @IdEmpresa
              AND (@IdLocalidad <= 0 OR o.IdLocalidad = @IdLocalidad)
              AND (@Estado = ''
                   OR (@Estado = 'EN_SERVICIO' AND o.Estado IN ('EN_SERVICIO','EN_BANO','EN_CORTE'))
                   OR (@Estado <> 'EN_SERVICIO' AND o.Estado = @Estado))
              AND (@Buscar = ''
                   OR CONCAT('PEL-', RIGHT('0000' + CAST(o.FolioEmpresa AS varchar(20)), CASE WHEN o.FolioEmpresa < 10000 THEN 4 ELSE LEN(CAST(o.FolioEmpresa AS varchar(20))) END)) LIKE CONCAT('%', @Buscar, '%')
                   OR CAST(o.FolioEmpresa AS varchar(20)) = @Buscar
                   OR o.MascotaNombre LIKE CONCAT('%', @Buscar, '%')
                   OR o.ClienteNombre LIKE CONCAT('%', @Buscar, '%')
                   OR ISNULL(o.ClienteIdentificacion, '') LIKE CONCAT('%', @Buscar, '%'))
            ORDER BY CASE WHEN o.Estado IN ('EN_ESPERA','PREPARANDO','EN_SERVICIO','EN_BANO','EN_CORTE','LISTO_RETIRO')
                               OR (o.Facturado = 0 AND o.Estado NOT IN ('CANCELADO','CANCELADA')) THEN 0 ELSE 1 END, o.FechaCreacion DESC;
            """;
        var lista = (await _db.QueryAsync<PeluqueriaOrdenResumenDto>(sql, new { IdEmpresa = idEmp, IdLocalidad = idLocalidad ?? 0, Estado = est, Buscar = txt })).ToList();
        await HidratarOrdenesAsync(lista, incluirEventos: false);
        return lista;
    }

    public async Task<PeluqueriaOrdenResumenDto?> ObtenerOrdenPorIdAsync(int idOrden)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp || idOrden <= 0) return null;
        await EnsureSchemaAsync();
        const string sql = """
            SELECT TOP (1)
                o.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(ua.user_nombre, 'Sin asignar')) AS ResponsableNombre,
                RTRIM(ISNULL(ui.user_nombre, '')) AS UsuarioInicioNombre,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_orden_det d WITH (NOLOCK) WHERE d.IdOrden = o.IdOrden) AS CantidadItems,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_foto f WITH (NOLOCK) WHERE f.IdOrden = o.IdOrden) AS CantidadFotos
            FROM dbo.vt_peluqueria_orden o WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = o.IdLocalidad
            LEFT JOIN dbo.vt_usuarios ua WITH (NOLOCK) ON ua.user_numero = o.IdResponsableAsignado
            LEFT JOIN dbo.vt_usuarios ui WITH (NOLOCK) ON ui.user_numero = o.IdUsuarioInicio
            WHERE o.IdOrden = @IdOrden AND o.IdEmpresa = @IdEmpresa;
            """;
        var ord = await _db.QueryFirstOrDefaultAsync<PeluqueriaOrdenResumenDto>(sql, new { IdOrden = idOrden, IdEmpresa = idEmp });
        if (ord is not null) await HidratarOrdenesAsync([ord], incluirEventos: true);
        return ord;
    }

    public async Task<List<PeluqueriaOrdenResumenDto>> ObtenerOrdenesParaFacturarAsync(string? buscar = null, int? idOrden = null)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp) return [];
        await EnsureSchemaAsync();
        var txt = (buscar ?? "").Trim().TrimStart('#');
        const string sql = """
            SELECT TOP (50)
                o.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(ua.user_nombre, 'Sin asignar')) AS ResponsableNombre,
                RTRIM(ISNULL(ui.user_nombre, '')) AS UsuarioInicioNombre,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_orden_det d WITH (NOLOCK) WHERE d.IdOrden = o.IdOrden) AS CantidadItems,
                (SELECT COUNT(*) FROM dbo.vt_peluqueria_foto f WITH (NOLOCK) WHERE f.IdOrden = o.IdOrden) AS CantidadFotos
            FROM dbo.vt_peluqueria_orden o WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = o.IdLocalidad
            LEFT JOIN dbo.vt_usuarios ua WITH (NOLOCK) ON ua.user_numero = o.IdResponsableAsignado
            LEFT JOIN dbo.vt_usuarios ui WITH (NOLOCK) ON ui.user_numero = o.IdUsuarioInicio
            WHERE o.IdEmpresa = @IdEmpresa
              AND o.Facturado = 0
              AND o.Estado <> 'CANCELADO'
              AND (@IdOrden IS NOT NULL AND o.IdOrden = @IdOrden
                   OR (@IdOrden IS NULL AND (o.EnviadoFacturacion = 1 OR o.Estado IN ('LISTO_RETIRO','ENTREGADO'))))
              AND (@Buscar = ''
                   OR CONCAT('PEL-', RIGHT('0000' + CAST(o.FolioEmpresa AS varchar(20)), CASE WHEN o.FolioEmpresa < 10000 THEN 4 ELSE LEN(CAST(o.FolioEmpresa AS varchar(20))) END)) LIKE CONCAT('%', @Buscar, '%')
                   OR CAST(o.FolioEmpresa AS varchar(20)) = @Buscar
                   OR o.MascotaNombre LIKE CONCAT('%', @Buscar, '%')
                   OR o.ClienteNombre LIKE CONCAT('%', @Buscar, '%')
                   OR ISNULL(o.ClienteIdentificacion, '') LIKE CONCAT('%', @Buscar, '%'))
            ORDER BY CASE WHEN o.IdLocalidad = @Loc THEN 0 ELSE 1 END, o.FechaCreacion DESC;
            """;
        var lista = (await _db.QueryAsync<PeluqueriaOrdenResumenDto>(sql, new { IdEmpresa = idEmp, IdOrden = idOrden, Buscar = txt, Loc = _session.Localidad })).ToList();
        await HidratarOrdenesAsync(lista, incluirEventos: false);
        return lista;
    }

    public async Task<PeluqueriaOrdenResumenDto?> ObtenerOrdenActivaMovilAsync(int idEmpresa, int nhcl)
    {
        if (idEmpresa <= 0 || nhcl <= 0) return null;
        await EnsureSchemaAsync();
        const string sql = """
            SELECT TOP (1)
                o.*,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreSucursal,
                RTRIM(ISNULL(ua.user_nombre, 'Por asignar')) AS ResponsableNombre,
                RTRIM(ISNULL(ui.user_nombre, '')) AS UsuarioInicioNombre
            FROM dbo.vt_peluqueria_orden o WITH (NOLOCK)
            LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = o.IdLocalidad
            LEFT JOIN dbo.vt_usuarios ua WITH (NOLOCK) ON ua.user_numero = o.IdResponsableAsignado
            LEFT JOIN dbo.vt_usuarios ui WITH (NOLOCK) ON ui.user_numero = o.IdUsuarioInicio
            WHERE o.IdEmpresa = @IdEmpresa AND o.Nhcl = @Nhcl
              AND o.Estado IN ('EN_ESPERA', 'PREPARANDO', 'EN_SERVICIO', 'EN_BANO', 'EN_CORTE', 'LISTO_RETIRO')
            ORDER BY o.FechaActualizacion DESC, o.IdOrden DESC;
            """;
        var ord = await _db.QueryFirstOrDefaultAsync<PeluqueriaOrdenResumenDto>(sql, new { IdEmpresa = idEmpresa, Nhcl = nhcl });
        if (ord is not null) await HidratarOrdenesAsync([ord], incluirEventos: false);
        return ord;
    }

    public Task<(bool Exito, string Mensaje)> IniciarAtencionOrdenAsync(int idOrden)
        => CambiarEstadoOrdenAsync(idOrden, "PREPARANDO", "Inicio de preparación en peluquería");

    public async Task<(bool Exito, string Mensaje)> CambiarEstadoOrdenAsync(int idOrden, string nuevoEstado, string? nota = null)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden de peluquería no encontrada.");
        if (ord.Estado == "CANCELADO") return (false, "No se puede modificar una orden cancelada.");
        var est = NormalizarEstadoOrden(nuevoEstado);
        if (ord.Facturado && est != "ENTREGADO") return (false, "La orden ya fue facturada.");

        if (est is not ("EN_ESPERA" or "PREPARANDO" or "EN_SERVICIO" or "LISTO_RETIRO" or "ENTREGADO" or "CANCELADO"))
            return (false, "Estado no válido.");

        var sql = """
            UPDATE dbo.vt_peluqueria_orden
            SET Estado = @Estado,
                IdUsuarioInicio = CASE WHEN @Estado IN ('PREPARANDO','EN_SERVICIO','LISTO_RETIRO') AND IdUsuarioInicio IS NULL THEN @IdUsuario ELSE IdUsuarioInicio END,
                IdResponsableAsignado = CASE WHEN @Estado IN ('PREPARANDO','EN_SERVICIO') AND IdResponsableAsignado IS NULL THEN @IdUsuario ELSE IdResponsableAsignado END,
                IdUsuarioFinalizo = CASE WHEN @Estado IN ('LISTO_RETIRO','ENTREGADO') THEN @IdUsuario ELSE IdUsuarioFinalizo END,
                FechaInicio = CASE WHEN @Estado IN ('PREPARANDO','EN_SERVICIO','LISTO_RETIRO') AND FechaInicio IS NULL THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaInicio END,
                FechaPreparando = CASE WHEN @Estado = 'PREPARANDO' AND FechaPreparando IS NULL THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaPreparando END,
                FechaEnServicio = CASE WHEN @Estado = 'EN_SERVICIO' AND FechaEnServicio IS NULL THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaEnServicio END,
                FechaListoRetiro = CASE WHEN @Estado = 'LISTO_RETIRO' AND FechaListoRetiro IS NULL THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaListoRetiro END,
                FechaEntrega = CASE WHEN @Estado = 'ENTREGADO' THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaEntrega END,
                EnviadoFacturacion = CASE WHEN @Estado IN ('LISTO_RETIRO','ENTREGADO') THEN 1 ELSE EnviadoFacturacion END,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;
            """;
        var descargadas = 0;
        var liberadas = 0;
        if (est is "LISTO_RETIRO" or "ENTREGADO")
        {
            try
            {
                descargadas = await DescargarReservasOrdenAsync(idOrden, ord.IdEmpresa, ord.IdSucursalInventario, ord.FolioTexto, _session.IdUser);
            }
            catch (InvalidOperationException exStk)
            {
                return (false, exStk.Message);
            }
        }
        else if (est == "CANCELADO")
            liberadas = await LiberarReservasOrdenAsync(idOrden, ord.IdEmpresa, ord.IdSucursalInventario, ord.FolioTexto, _session.IdUser);

        await _db.ExecuteAsync(sql, new { IdOrden = idOrden, ord.IdEmpresa, Estado = est, IdUsuario = _session.IdUser });

        if (ord.IdCita is > 0)
        {
            if (est == "CANCELADO" && !ord.Facturado)
            {
                await _db.ExecuteAsync(
                    "UPDATE dbo.vt_peluqueria_cita SET Estado = 'CANCELADA', FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()) WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa AND Estado <> 'COMPLETADA';",
                    new { IdCita = ord.IdCita.Value, ord.IdEmpresa });
            }
            else if (!ord.Facturado)
            {
                await _db.ExecuteAsync(
                    "UPDATE dbo.vt_peluqueria_cita SET Estado = 'EN_ATENCION', FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()) WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa AND Estado <> 'CANCELADA';",
                    new { IdCita = ord.IdCita.Value, ord.IdEmpresa });
            }
        }

        var sufijo = descargadas > 0
            ? $" ({descargadas} ítem(s) descargados de inventario)"
            : liberadas > 0
                ? $" ({liberadas} reserva(s) liberadas)"
                : "";
        await RegistrarEventoAsync(idOrden, ord.IdEmpresa, "CAMBIO_ESTADO", ord.Estado, est,
            (nota ?? $"Cambio a {EtiquetaEstadoOrden(est)}") + sufijo);
        _notificacionHub?.NotificarCambio(null);
        return (true, $"Estado actualizado a {EtiquetaEstadoOrden(est)}{sufijo}.");
    }

    public async Task<(bool Exito, string Mensaje)> DevolverOrdenAEsperaAsync(int idOrden, string? motivo = null)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        if (ord.Facturado || ord.Estado is "ENTREGADO" or "CANCELADO")
            return (false, "No se puede devolver a espera esta orden.");

        await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_orden
            SET Estado = 'EN_ESPERA', FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;
            """,
            new { IdOrden = idOrden, ord.IdEmpresa });

        if (ord.IdCita is > 0 && !ord.Facturado)
        {
            await _db.ExecuteAsync(
                "UPDATE dbo.vt_peluqueria_cita SET Estado = 'EN_ATENCION', FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()) WHERE IdCita = @IdCita AND IdEmpresa = @IdEmpresa AND Estado <> 'CANCELADA';",
                new { IdCita = ord.IdCita.Value, ord.IdEmpresa });
        }

        await RegistrarEventoAsync(idOrden, ord.IdEmpresa, "DEVUELTA_ESPERA", ord.Estado, "EN_ESPERA",
            string.IsNullOrWhiteSpace(motivo) ? "Devuelta a espera" : motivo.Trim());
        _notificacionHub?.NotificarCambio(null);
        return (true, "Orden devuelta a espera.");
    }

    public async Task<(bool Exito, string Mensaje)> GuardarMiniTriajeYNotasAsync(PeluqueriaTriajeUpdateRequest req)
    {
        var ord = await ObtenerOrdenPorIdAsync(req.IdOrden);
        if (ord is null) return (false, "Orden no encontrada.");

        var temperamento = LimpiarNullable(req.Temperamento, 30);
        await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_orden
            SET Temperamento = @Temperamento,
                Peso = @Peso,
                Temperatura = @Temperatura,
                EstadoPelaje = @EstadoPelaje,
                AlergiasAdvertencias = @AlergiasAdvertencias,
                ObservacionesIngreso = @ObservacionesIngreso,
                NotasPeluquero = @NotasPeluquero,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;
            """,
            new
            {
                req.IdOrden, ord.IdEmpresa,
                Temperamento = temperamento,
                req.Peso, req.Temperatura,
                EstadoPelaje = LimpiarNullable(req.EstadoPelaje, 120),
                AlergiasAdvertencias = LimpiarNullable(req.AlergiasAdvertencias, 400),
                ObservacionesIngreso = LimpiarNullable(req.ObservacionesIngreso, 500),
                NotasPeluquero = LimpiarNullable(req.NotasPeluquero, 1000)
            });

        // Sincronizar peso y semáforo de temperamento hacia la ficha general del paciente (vt_pacientes)
        var actualizarPeso = req.Peso is > 0m;
        string? colorTriaje = null;
        if (!string.IsNullOrWhiteSpace(temperamento))
        {
            colorTriaje = temperamento.ToUpperInvariant() switch
            {
                var t when t.Contains("AGRESIV") => "red",
                var t when t.Contains("DEFENSIV") => "yellow",
                _ => "green"
            };
        }

        if (ord.Nhcl > 0 && (actualizarPeso || colorTriaje is not null))
        {
            await _db.ExecuteAsync(
                """
                UPDATE dbo.vt_pacientes
                SET tue_peso = CASE WHEN @ActualizarPeso = 1 THEN @Peso ELSE tue_peso END,
                    mas_colortriaje = CASE WHEN @ColorTriaje IS NOT NULL THEN @ColorTriaje ELSE mas_colortriaje END,
                    mas_ultimamodi = DATEADD(hour, -5, SYSUTCDATETIME()),
                    mas_usuariomodi = @IdUsuario
                WHERE mas_nhcl = @Nhcl
                  AND (idEmpresa = @IdEmpresa OR idEmpresa IS NULL);
                """,
                new
                {
                    ActualizarPeso = actualizarPeso ? 1 : 0,
                    Peso = req.Peso,
                    ColorTriaje = colorTriaje,
                    IdUsuario = _session.IdUser,
                    ord.Nhcl,
                    ord.IdEmpresa
                });
        }

        return (true, "Mini triaje y notas guardados y sincronizados con la ficha del paciente.");
    }

    public async Task<(bool Exito, string Mensaje)> AgregarServicioOrdenAsync(int idOrden, int codigoProducto, decimal cantidad = 1m)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        if (ord.Facturado) return (false, "La orden ya fue facturada.");
        if (cantidad <= 0) return (false, "La cantidad debe ser mayor a cero.");

        var serv = (await ObtenerServiciosPeluqueriaEmpresaAsync(ord.IdEmpresa)).FirstOrDefault(s => s.CodigoProducto == codigoProducto);
        if (serv is null) return (false, "Servicio de peluquería no encontrado.");

        var sub = Math.Round(cantidad * serv.PrecioUnitario, 2, MidpointRounding.AwayFromZero);
        var iva = Math.Round(sub * serv.TarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
        await _db.ExecuteAsync(
            """
            INSERT INTO dbo.vt_peluqueria_orden_det (
                IdOrden, TipoLinea, CodigoProducto, CodigoPrincipal, NombreItem, Subcategoria,
                UnidadMedida, FactorConversion, PorPaquete, Cantidad, CantidadBase,
                PrecioUnitario, TarifaIva, CodigoImpuestoSri, Subtotal, ValorIva, Total,
                ManejaInventario, YaDescargadoInventario, IdUsuarioRegistro, FechaRegistro
            ) VALUES (
                @IdOrden, 'SERVICIO', @CodigoProducto, @CodigoPrincipal, @Nombre, @Subcategoria,
                'SERV', 1, 0, @Cantidad, @Cantidad,
                @PrecioUnitario, @TarifaIva, @CodigoImpuestoSri, @Sub, @Iva, @Total,
                0, 0, @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME())
            );
            """,
            new
            {
                IdOrden = idOrden, serv.CodigoProducto, serv.CodigoPrincipal, serv.Nombre, serv.Subcategoria,
                Cantidad = cantidad, serv.PrecioUnitario, serv.TarifaIva, serv.CodigoImpuestoSri,
                Sub = sub, Iva = iva, Total = sub + iva, IdUsuario = _session.IdUser
            });
        await RecalcularTotalesOrdenAsync(idOrden);
        return (true, $"Servicio '{serv.Nombre}' agregado.");
    }

    public async Task<(bool Exito, string Mensaje)> AgregarAplicacionPreventivaAsync(PeluqueriaAplicacionRequest req)
    {
        var ord = await ObtenerOrdenPorIdAsync(req.IdOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        if (ord.Facturado) return (false, "La orden ya fue facturada.");
        if (ord.Estado == "CANCELADO") return (false, "No se puede modificar una orden cancelada.");
        if (req.Cantidad <= 0) return (false, "La cantidad debe ser mayor a cero.");

        var prod = await _db.QueryFirstOrDefaultAsync<ProductoRow>(
            """
            SELECT TOP (1)
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                RTRIM(ISNULL(ps.DESCRIPCION, pt.DESCRIPCION)) AS Subcategoria,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS bit) AS ManejaInventario
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            WHERE p.IDEMPRESA = @IdEmpresa AND p.CODIGO = @CodigoProducto AND ISNULL(p.ESTADO, 1) <> 0;
            """,
            new { ord.IdEmpresa, req.CodigoProducto });
        if (prod is null) return (false, "Producto no encontrado.");

        var factor = prod.FactorConversion > 0m ? prod.FactorConversion : 1m;
        var porPaq = factor > 1m && req.PorPaquete;
        var cantBase = porPaq ? Math.Round(req.Cantidad * factor, 4, MidpointRounding.AwayFromZero) : req.Cantidad;
        var precioVenta = (porPaq || factor <= 1m) ? prod.PrecioUnitario : Math.Round(prod.PrecioUnitario / factor, 4, MidpointRounding.AwayFromZero);
        var tarifaIva = NormalizarTarifaIva(prod.CodigoImpuestoSri, prod.PorcentajeImpuestoRaw);
        var sub = Math.Round(req.Cantidad * precioVenta, 2, MidpointRounding.AwayFromZero);
        var iva = Math.Round(sub * tarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
        var tipoVacunaDb = NormalizarTipoVacuna10Chars(req.Subtipo);
        var obsPresentacion = porPaq ? $"{req.Cantidad:0.##} paq. = {cantBase:0.##} {prod.UnidadMedida}" : $"{cantBase:0.##} {prod.UnidadMedida}";
        var obsVac = $"Peluquería {ord.FolioTexto}{(string.IsNullOrWhiteSpace(req.Observacion) ? "" : " · " + req.Observacion.Trim())}";
        if (obsVac.Length > 500) obsVac = obsVac[..500];

        var idVacuna = await _db.QueryFirstOrDefaultAsync<int>(
            $"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            IF @ManejaInv = 1
            BEGIN
                DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia}, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodigoProducto AND e.id_empresa = @IdEmpresa AND e.id_sucursal = @IdSucursal;

                IF @StkAct IS NULL OR (@StkAct - @StkRes - @StockVencido) < @CantBase
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -1;
                    RETURN;
                END

                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = @StkRes + @CantBase, fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodigoProducto AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;

                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                ) VALUES (
                    @CodigoProducto, @IdEmpresa, @IdSucursal, 'RESERVA',
                    @CantBase, @Costo, ROUND(@CantBase * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                    'PROMEDIO', 'PELUQUERIA_APLICACION', @FolioTexto, @IdUsuario, SYSUTCDATETIME(),
                    LEFT('Reserva peluquería ' + @FolioTexto + ' · ' + @Subtipo + ' · ' + @NombreProd + ' (' + @ObsPresentacion + ')', 480)
                );
            END

            INSERT INTO dbo.vt_vacunas (
                vacuna_nhcl, vacuna_fecha, vacuna_revacunacion, vacuna_iduser,
                vacuna_cliente, vacuna_estado, vacuna_observacion, vacuna_orden,
                vacuna_tipo, vacuna_idprod, idEmpresa
            ) VALUES (
                @Nhcl, DATEADD(hour, -5, SYSUTCDATETIME()), @FechaProxima, @IdUsuario,
                @IdCliente, 'A', @ObsVac, 0,
                @TipoVacunaDb, @CodigoProducto, @IdEmpresa
            );
            DECLARE @NewVacId INT = CAST(SCOPE_IDENTITY() AS INT);

            INSERT INTO dbo.vt_peluqueria_orden_det (
                IdOrden, TipoLinea, SubtipoAplicacion, CodigoProducto, CodigoPrincipal, NombreItem, Subcategoria,
                UnidadMedida, FactorConversion, PorPaquete, Cantidad, CantidadBase,
                PrecioUnitario, TarifaIva, CodigoImpuestoSri, Subtotal, ValorIva, Total,
                ManejaInventario, CantidadReservada, YaDescargadoInventario, IdVacuna, Observacion, IdUsuarioRegistro, FechaRegistro
            ) VALUES (
                @IdOrden, 'APLICACION', @Subtipo, @CodigoProducto, @CodigoPrincipal, @NombreProd, @Subcategoria,
                @UnidadMedida, @Factor, @PorPaq, @Cantidad, @CantBase,
                @PrecioVenta, @TarifaIva, @CodigoImpuestoSri, @Sub, @Iva, @Total,
                @ManejaInv, CASE WHEN @ManejaInv = 1 THEN @CantBase ELSE 0 END, 0, @NewVacId, @ObsDet, @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME())
            );
            COMMIT TRANSACTION;
            SELECT @NewVacId;
            """,
            new
            {
                req.IdOrden, ord.IdEmpresa, IdSucursal = ord.IdSucursalInventario, ord.FolioTexto, ord.Nhcl, ord.IdCliente,
                prod.CodigoProducto, prod.CodigoPrincipal, NombreProd = prod.Nombre, prod.Subcategoria, prod.UnidadMedida,
                Factor = factor, PorPaq = porPaq, req.Cantidad, CantBase = cantBase, PrecioVenta = precioVenta,
                TarifaIva = tarifaIva, CodigoImpuestoSri = string.IsNullOrWhiteSpace(prod.CodigoImpuestoSri) ? "2" : prod.CodigoImpuestoSri.Trim(),
                Sub = sub, Iva = iva, Total = sub + iva, ManejaInv = prod.ManejaInventario,
                Subtipo = req.Subtipo, TipoVacunaDb = tipoVacunaDb, req.FechaProxima, ObsVac = obsVac,
                ObsPresentacion = obsPresentacion, ObsDet = LimpiarNullable(req.Observacion, 300), IdUsuario = _session.IdUser
            });

        if (idVacuna < 0)
            return (false, $"Stock insuficiente para '{prod.Nombre}' en esta sucursal (requiere {cantBase:0.##} {prod.UnidadMedida}).");

        await RecalcularTotalesOrdenAsync(req.IdOrden);
        return (true, prod.ManejaInventario
            ? $"{req.Subtipo} agregada y reservada ({cantBase:0.##} {prod.UnidadMedida}). Se descargará del inventario al finalizar la orden."
            : $"{req.Subtipo} aplicada y registrada en historial preventivo (sin inventario).");
    }

    public async Task<(bool Exito, string Mensaje)> AgregarInsumoOrdenAsync(PeluqueriaInsumoRequest req)
    {
        var ord = await ObtenerOrdenPorIdAsync(req.IdOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        if (ord.Facturado) return (false, "La orden ya fue facturada.");
        if (ord.Estado == "CANCELADO") return (false, "No se puede modificar una orden cancelada.");
        if (req.Cantidad <= 0) return (false, "La cantidad debe ser mayor a cero.");

        var prod = await _db.QueryFirstOrDefaultAsync<ProductoRow>(
            """
            SELECT TOP (1)
                p.CODIGO AS CodigoProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                RTRIM(ISNULL(ps.DESCRIPCION, pt.DESCRIPCION)) AS Subcategoria,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 0) <= 0 THEN 1 ELSE p.FACTOR_CONVERSION_INVENTARIO END AS decimal(18,4)) AS FactorConversion,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                p.CODIGOIMPUESTO AS CodigoImpuestoSri,
                p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS bit) AS ManejaInventario
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            INNER JOIN dbo.PRODUCTOTIPO pt WITH (NOLOCK) ON pt.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN dbo.PRODUCTOSUBTIPO ps WITH (NOLOCK) ON ps.IDSUBTIPO = p.IDSUBTIPO
            WHERE p.IDEMPRESA = @IdEmpresa AND p.CODIGO = @CodigoProducto AND ISNULL(p.ESTADO, 1) <> 0;
            """,
            new { ord.IdEmpresa, req.CodigoProducto });
        if (prod is null) return (false, "Producto no encontrado.");

        var factor = prod.FactorConversion > 0m ? prod.FactorConversion : 1m;
        var porPaq = factor > 1m && req.PorPaquete;
        var cantBase = porPaq ? Math.Round(req.Cantidad * factor, 4, MidpointRounding.AwayFromZero) : req.Cantidad;
        var precioVenta = (porPaq || factor <= 1m) ? prod.PrecioUnitario : Math.Round(prod.PrecioUnitario / factor, 4, MidpointRounding.AwayFromZero);
        var tarifaIva = NormalizarTarifaIva(prod.CodigoImpuestoSri, prod.PorcentajeImpuestoRaw);
        var sub = Math.Round(req.Cantidad * precioVenta, 2, MidpointRounding.AwayFromZero);
        var iva = Math.Round(sub * tarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
        var obsPresentacion = porPaq ? $"{req.Cantidad:0.##} paq. = {cantBase:0.##} {prod.UnidadMedida}" : $"{cantBase:0.##} {prod.UnidadMedida}";

        var ok = await _db.ExecuteScalarAsync<int>(
            $"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            IF @ManejaInv = 1
            BEGIN
                DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia}, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodigoProducto AND e.id_empresa = @IdEmpresa AND e.id_sucursal = @IdSucursal;

                IF @StkAct IS NULL OR (@StkAct - @StkRes - @StockVencido) < @CantBase
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT 0;
                    RETURN;
                END

                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = @StkRes + @CantBase, fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodigoProducto AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;

                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                ) VALUES (
                    @CodigoProducto, @IdEmpresa, @IdSucursal, 'RESERVA',
                    @CantBase, @Costo, ROUND(@CantBase * @Costo, 4), @StkAct, ROUND(@StkAct * @Costo, 4),
                    'PROMEDIO', 'PELUQUERIA_INSUMO', @FolioTexto, @IdUsuario, SYSUTCDATETIME(),
                    LEFT('Reserva insumo peluquería ' + @FolioTexto + ' · ' + @NombreProd + ' (' + @ObsPresentacion + ')', 480)
                );
            END
            INSERT INTO dbo.vt_peluqueria_orden_det (
                IdOrden, TipoLinea, CodigoProducto, CodigoPrincipal, NombreItem, Subcategoria,
                UnidadMedida, FactorConversion, PorPaquete, Cantidad, CantidadBase,
                PrecioUnitario, TarifaIva, CodigoImpuestoSri, Subtotal, ValorIva, Total,
                ManejaInventario, CantidadReservada, YaDescargadoInventario, Observacion, IdUsuarioRegistro, FechaRegistro
            ) VALUES (
                @IdOrden, 'INSUMO', @CodigoProducto, @CodigoPrincipal, @NombreProd, @Subcategoria,
                @UnidadMedida, @Factor, @PorPaq, @Cantidad, @CantBase,
                @PrecioVenta, @TarifaIva, @CodigoImpuestoSri, @Sub, @Iva, @Total,
                @ManejaInv, CASE WHEN @ManejaInv = 1 THEN @CantBase ELSE 0 END, 0, @ObsDet, @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME())
            );
            COMMIT TRANSACTION;
            SELECT 1;
            """,
            new
            {
                req.IdOrden, ord.IdEmpresa, IdSucursal = ord.IdSucursalInventario, ord.FolioTexto,
                prod.CodigoProducto, prod.CodigoPrincipal, NombreProd = prod.Nombre, prod.Subcategoria, prod.UnidadMedida,
                Factor = factor, PorPaq = porPaq, req.Cantidad, CantBase = cantBase, PrecioVenta = precioVenta,
                TarifaIva = tarifaIva, CodigoImpuestoSri = string.IsNullOrWhiteSpace(prod.CodigoImpuestoSri) ? "2" : prod.CodigoImpuestoSri.Trim(),
                Sub = sub, Iva = iva, Total = sub + iva, ManejaInv = prod.ManejaInventario,
                ObsPresentacion = obsPresentacion, ObsDet = LimpiarNullable(req.Observacion, 300), IdUsuario = _session.IdUser
            });
        if (ok <= 0)
            return (false, $"Stock insuficiente para '{prod.Nombre}' (requiere {cantBase:0.##} {prod.UnidadMedida}).");
        await RecalcularTotalesOrdenAsync(req.IdOrden);
        return (true, prod.ManejaInventario
            ? $"Insumo '{prod.Nombre}' agregado y reservado ({cantBase:0.##} {prod.UnidadMedida}). Se descargará al finalizar la orden."
            : $"Insumo '{prod.Nombre}' agregado (sin inventario).");
    }

    public async Task<(bool Exito, string Mensaje)> QuitarDetalleOrdenAsync(int idOrden, int idDetalle)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        if (ord.Facturado) return (false, "La orden ya fue facturada.");
        var det = ord.Items.FirstOrDefault(x => x.IdDetalle == idDetalle);
        if (det is null) return (false, "Ítem no encontrado.");
        if (det.YaDescargadoInventario)
            return (false, "Este ítem ya descargó inventario al finalizar la orden; no se elimina directamente.");

        var quitado = await _db.ExecuteScalarAsync<int>(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @ManInv BIT = 0, @YaDesc BIT = 0, @CantRes DECIMAL(18,4) = 0, @CodProd INT = 0, @IdVac INT = NULL, @Nom NVARCHAR(500) = '';
            SELECT TOP 1 @ManInv = ManejaInventario, @YaDesc = YaDescargadoInventario, @CantRes = ISNULL(CantidadReservada, 0),
                         @CodProd = CodigoProducto, @IdVac = IdVacuna, @Nom = NombreItem
            FROM dbo.vt_peluqueria_orden_det WITH (UPDLOCK, HOLDLOCK)
            WHERE IdDetalle = @IdDetalle AND IdOrden = @IdOrden;

            IF @CodProd = 0 OR @YaDesc = 1
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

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
                        'PROMEDIO', 'PELUQUERIA_LIBERACION', @FolioTexto, @IdUsuario, SYSUTCDATETIME(),
                        LEFT('Reserva liberada peluquería ' + @FolioTexto + ' · ' + @Nom, 480)
                    );
                END
            END

            IF @IdVac IS NOT NULL AND @IdVac > 0
            BEGIN
                UPDATE dbo.vt_vacunas
                SET vacuna_estado = 'I', vacuna_elimina = @IdUsuario
                WHERE vacuna_id = @IdVac AND idEmpresa = @IdEmpresa;
            END

            DELETE FROM dbo.vt_peluqueria_orden_det
            WHERE IdDetalle = @IdDetalle AND IdOrden = @IdOrden AND YaDescargadoInventario = 0;

            COMMIT TRANSACTION;
            SELECT 1;
            """,
            new
            {
                IdDetalle = idDetalle, IdOrden = idOrden, ord.IdEmpresa,
                IdSucursal = ord.IdSucursalInventario, ord.FolioTexto, IdUsuario = _session.IdUser
            });

        if (quitado <= 0)
            return (false, "No se pudo quitar el ítem (puede que ya haya sido descargado).");

        await RecalcularTotalesOrdenAsync(idOrden);
        return (true, det.ManejaInventario && det.CantidadReservada > 0m
            ? $"Ítem quitado y reserva de {det.CantidadReservada:0.##} {det.UnidadMedida} liberada."
            : "Ítem quitado de la orden.");
    }

    private async Task<int> DescargarReservasOrdenAsync(int idOrden, int idEmpresa, int idSucursal, string folioTexto, int idUsuario)
    {
        var res = await _db.QueryFirstOrDefaultAsync<(int Ok, int Descargadas, string? Mensaje)>(
            $"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @IdOrdLock INT = NULL;
            SELECT TOP 1 @IdOrdLock = IdOrden
            FROM dbo.vt_peluqueria_orden WITH (UPDLOCK, HOLDLOCK)
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;

            IF @IdOrdLock IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0 AS Ok, 0 AS Descargadas, CAST(N'Orden de peluquería no encontrada.' AS NVARCHAR(400)) AS Mensaje;
                RETURN;
            END

            DECLARE @HoyEc DATE = CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE);
            DECLARE @Descargadas INT = 0;
            DECLARE @IdDet INT, @CodProd INT, @CantBase DECIMAL(18,4), @CantRes DECIMAL(18,4),
                    @TipoLinea VARCHAR(20), @Nom NVARCHAR(500);

            DECLARE curPelDesc CURSOR LOCAL FAST_FORWARD FOR
                SELECT IdDetalle, CodigoProducto, CantidadBase, ISNULL(CantidadReservada, 0), TipoLinea, NombreItem
                FROM dbo.vt_peluqueria_orden_det WITH (UPDLOCK, HOLDLOCK)
                WHERE IdOrden = @IdOrden
                  AND ManejaInventario = 1
                  AND YaDescargadoInventario = 0
                  AND ISNULL(CantidadReservada, 0) > 0
                ORDER BY CodigoProducto, IdDetalle;

            OPEN curPelDesc;
            FETCH NEXT FROM curPelDesc INTO @IdDet, @CodProd, @CantBase, @CantRes, @TipoLinea, @Nom;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                DECLARE @StkAct DECIMAL(18,4) = NULL, @StkRes DECIMAL(18,4) = 0, @Costo DECIMAL(18,4) = 0;
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia}, @StkAct = e.stock_actual, @StkRes = ISNULL(e.stock_reservado, 0), @Costo = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProd AND e.id_empresa = @IdEmpresa AND e.id_sucursal = @IdSucursal;

                IF @StkAct IS NULL OR (@StkAct - @StockVencido) < @CantBase
                BEGIN
                    CLOSE curPelDesc;
                    DEALLOCATE curPelDesc;
                    ROLLBACK TRANSACTION;
                    SELECT -2 AS Ok, 0 AS Descargadas, CAST(CONCAT(N'Stock insuficiente para descargar ', @Nom, N' (disponible sin lotes vencidos: ', CAST(CASE WHEN ISNULL(@StkAct, 0) > @StockVencido THEN @StkAct - @StockVencido ELSE 0 END AS NVARCHAR(30)), N', requerido: ', CAST(@CantBase AS NVARCHAR(30)), N').') AS NVARCHAR(400)) AS Mensaje;
                    RETURN;
                END

                DECLARE @ResPost DECIMAL(18,4) = CASE WHEN @StkRes <= @CantRes THEN 0 ELSE @StkRes - @CantRes END;
                DECLARE @NuevoStk DECIMAL(18,4) = @StkAct - @CantBase;

                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = @ResPost,
                    stock_actual = @NuevoStk,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodProd AND id_empresa = @IdEmpresa AND id_sucursal = @IdSucursal;

                DECLARE @Rest DECIMAL(18,4) = @CantBase, @IdLote BIGINT, @DispLote DECIMAL(18,4), @Tomar DECIMAL(18,4);
                WHILE @Rest > 0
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
                    SET @Tomar = CASE WHEN @DispLote <= @Rest THEN @DispLote ELSE @Rest END;
                    UPDATE dbo.ECONTAX_INVENTARIO_LOTE SET cantidad_disponible = cantidad_disponible - @Tomar WHERE id_lote = @IdLote;
                    SET @Rest = @Rest - @Tomar;
                END

                DECLARE @RefTipo VARCHAR(40) = CASE WHEN @TipoLinea = 'APLICACION' THEN 'PELUQUERIA_APLICACION' ELSE 'PELUQUERIA_INSUMO' END;
                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                ) VALUES (
                    @CodProd, @IdEmpresa, @IdSucursal, 'SALIDA_CLINICA',
                    @CantBase, @Costo, ROUND(@CantBase * @Costo, 4), @NuevoStk, ROUND(@NuevoStk * @Costo, 4),
                    'PROMEDIO', @RefTipo, @FolioTexto, @IdUsuario, SYSUTCDATETIME(),
                    LEFT('Descarga al finalizar peluquería ' + @FolioTexto + ' · ' + @Nom, 480)
                );

                UPDATE dbo.vt_peluqueria_orden_det
                SET YaDescargadoInventario = 1,
                    CantidadReservada = 0
                WHERE IdDetalle = @IdDet;

                SET @Descargadas = @Descargadas + 1;
                FETCH NEXT FROM curPelDesc INTO @IdDet, @CodProd, @CantBase, @CantRes, @TipoLinea, @Nom;
            END
            CLOSE curPelDesc;
            DEALLOCATE curPelDesc;

            COMMIT TRANSACTION;
            SELECT 1 AS Ok, @Descargadas AS Descargadas, CAST(NULL AS NVARCHAR(400)) AS Mensaje;
            """,
            new { IdOrden = idOrden, IdEmpresa = idEmpresa, IdSucursal = idSucursal, FolioTexto = folioTexto, IdUsuario = idUsuario });

        if (res.Ok == -2)
            throw new InvalidOperationException(res.Mensaje ?? "Stock insuficiente para descargar insumos de peluquería.");

        return res.Descargadas;
    }

    private async Task<int> LiberarReservasOrdenAsync(int idOrden, int idEmpresa, int idSucursal, string folioTexto, int idUsuario)
    {
        return await _db.ExecuteScalarAsync<int>(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @IdOrdLock INT = NULL;
            SELECT TOP 1 @IdOrdLock = IdOrden
            FROM dbo.vt_peluqueria_orden WITH (UPDLOCK, HOLDLOCK)
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;

            IF @IdOrdLock IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @Liberadas INT = 0;
            DECLARE @IdDet INT, @CodProd INT, @CantRes DECIMAL(18,4), @ManInv BIT, @IdVac INT, @Nom NVARCHAR(500);
            DECLARE curPelLib CURSOR LOCAL FAST_FORWARD FOR
                SELECT IdDetalle, CodigoProducto, ISNULL(CantidadReservada, 0), ManejaInventario, IdVacuna, NombreItem
                FROM dbo.vt_peluqueria_orden_det WITH (UPDLOCK, HOLDLOCK)
                WHERE IdOrden = @IdOrden
                  AND YaDescargadoInventario = 0
                  AND ((ManejaInventario = 1 AND ISNULL(CantidadReservada, 0) > 0) OR (IdVacuna IS NOT NULL AND IdVacuna > 0))
                ORDER BY CodigoProducto, IdDetalle;

            OPEN curPelLib;
            FETCH NEXT FROM curPelLib INTO @IdDet, @CodProd, @CantRes, @ManInv, @IdVac, @Nom;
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
                            'PROMEDIO', 'PELUQUERIA_LIBERACION', @FolioTexto, @IdUsuario, SYSUTCDATETIME(),
                            LEFT('Orden cancelada peluquería ' + @FolioTexto + ' · reserva liberada · ' + @Nom, 480)
                        );
                    END
                    SET @Liberadas = @Liberadas + 1;
                END

                IF @IdVac IS NOT NULL AND @IdVac > 0
                BEGIN
                    UPDATE dbo.vt_vacunas
                    SET vacuna_estado = 'I', vacuna_elimina = @IdUsuario
                    WHERE vacuna_id = @IdVac AND idEmpresa = @IdEmpresa;
                END

                UPDATE dbo.vt_peluqueria_orden_det
                SET CantidadReservada = 0
                WHERE IdDetalle = @IdDet;

                FETCH NEXT FROM curPelLib INTO @IdDet, @CodProd, @CantRes, @ManInv, @IdVac, @Nom;
            END
            CLOSE curPelLib;
            DEALLOCATE curPelLib;

            COMMIT TRANSACTION;
            SELECT @Liberadas;
            """,
            new { IdOrden = idOrden, IdEmpresa = idEmpresa, IdSucursal = idSucursal, FolioTexto = folioTexto, IdUsuario = idUsuario });
    }

    public async Task<(bool Exito, string Mensaje, PeluqueriaFotoDto? Foto)> GuardarFotoOrdenAsync(
        int idOrden, string etapa, string nombreArchivo, byte[] contenido, string? descripcion = null)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden no encontrada.", null);
        if (contenido is null || contenido.Length == 0 || contenido.Length > MaxFotoBytes)
            return (false, "La imagen debe pesar máximo 5 MB.", null);
        var ext = DetectarExtensionImagen(contenido, nombreArchivo);
        if (ext is null) return (false, "Formato inválido. Usa PNG, JPG o WEBP.", null);

        var etapaNorm = EtapasFoto.Contains(etapa ?? "") ? etapa!.Trim().ToUpperInvariant() : "DESPUES";
        var dir = Path.Combine(_env.WebRootPath, "PeluqueriaFotos", ord.IdEmpresa.ToString(), idOrden.ToString());
        Directory.CreateDirectory(dir);
        var archivo = $"{etapaNorm.ToLowerInvariant()}_{Guid.NewGuid():N}"[..Math.Min(38, $"{etapaNorm.ToLowerInvariant()}_{Guid.NewGuid():N}".Length)] + ext;
        await File.WriteAllBytesAsync(Path.Combine(dir, archivo), contenido);

        var idFoto = await _db.ExecuteScalarAsync<int>(
            """
            INSERT INTO dbo.vt_peluqueria_foto (IdOrden, IdEmpresa, Etapa, NombreArchivo, Descripcion, IdUsuarioSubio, FechaSubida)
            VALUES (@IdOrden, @IdEmpresa, @Etapa, @NombreArchivo, @Descripcion, @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME()));
            SELECT CAST(SCOPE_IDENTITY() AS INT);
            """,
            new { IdOrden = idOrden, ord.IdEmpresa, Etapa = etapaNorm, NombreArchivo = archivo, Descripcion = LimpiarNullable(descripcion, 300), IdUsuario = _session.IdUser });

        var dto = new PeluqueriaFotoDto
        {
            IdFoto = idFoto, IdOrden = idOrden, Etapa = etapaNorm, NombreArchivo = archivo,
            Descripcion = descripcion, FechaSubida = DateTime.UtcNow.AddHours(-5),
            Url = $"/PeluqueriaFotos/{ord.IdEmpresa}/{idOrden}/{archivo}"
        };
        return (true, "Foto guardada en la orden.", dto);
    }

    public async Task<(bool Exito, string Mensaje)> EliminarFotoOrdenAsync(int idOrden, int idFoto)
    {
        var ord = await ObtenerOrdenPorIdAsync(idOrden);
        if (ord is null) return (false, "Orden no encontrada.");
        var foto = ord.Fotos.FirstOrDefault(f => f.IdFoto == idFoto);
        if (foto is null) return (false, "Foto no encontrada.");

        await _db.ExecuteAsync("DELETE FROM dbo.vt_peluqueria_foto WHERE IdFoto = @IdFoto AND IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;",
            new { IdFoto = idFoto, IdOrden = idOrden, ord.IdEmpresa });
        try
        {
            var info = ResolverRutaFotoFisica(ord.IdEmpresa, idOrden, foto.NombreArchivo);
            if (info is not null && File.Exists(info.Value.Ruta)) File.Delete(info.Value.Ruta);
        }
        catch { }
        return (true, "Foto eliminada.");
    }

    public (string Ruta, string ContentType)? ResolverRutaFotoFisica(int idEmpresa, int idOrden, string? nombreArchivo)
    {
        if (idEmpresa <= 0 || idOrden <= 0 || string.IsNullOrWhiteSpace(nombreArchivo)) return null;
        var limpio = Path.GetFileName(nombreArchivo.Trim());
        var ruta = Path.Combine(_env.WebRootPath, "PeluqueriaFotos", idEmpresa.ToString(), idOrden.ToString(), limpio);
        if (!File.Exists(ruta)) return null;
        var tipo = Path.GetExtension(limpio).ToLowerInvariant() switch
        {
            ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg"
        };
        return (ruta, tipo);
    }

    public async Task<string?> ObtenerNombreFotoMovilAsync(int idEmpresa, int nhcl, int idOrden, int idFoto)
    {
        await EnsureSchemaAsync();
        return await _db.ExecuteScalarAsync<string?>(
            """
            SELECT TOP (1) f.NombreArchivo
            FROM dbo.vt_peluqueria_foto f WITH (NOLOCK)
            INNER JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = f.IdOrden
            WHERE f.IdFoto = @IdFoto AND f.IdOrden = @IdOrden AND o.IdEmpresa = @IdEmpresa AND o.Nhcl = @Nhcl;
            """,
            new { IdFoto = idFoto, IdOrden = idOrden, IdEmpresa = idEmpresa, Nhcl = nhcl });
    }

    public async Task<(bool Exito, string Mensaje)> MarcarOrdenFacturadaAsync(
        int idOrden, int codFactura, string numeroFactura, int idUsuario, string nombreUsuario)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp || idOrden <= 0)
            return (false, "Sesión u orden inválida.");
        await EnsureSchemaAsync();
        var meta = await _db.QueryFirstOrDefaultAsync<(int IdSucursalInventario, long FolioEmpresa, bool Facturado, string Estado)?>(
            "SELECT TOP (1) IdSucursalInventario, FolioEmpresa, CAST(ISNULL(Facturado, 0) AS bit) AS Facturado, RTRIM(ISNULL(Estado, '')) AS Estado FROM dbo.vt_peluqueria_orden WITH (NOLOCK) WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa;",
            new { IdOrden = idOrden, IdEmpresa = idEmp });
        if (meta is null)
            return (false, "Orden de peluquería no encontrada.");
        if (meta.Value.Facturado || meta.Value.Estado is "CANCELADO" or "CANCELADA")
            return (false, "La orden de peluquería ya fue facturada o cancelada.");

        var filas = await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_orden
            SET Facturado = 1,
                EnviadoFacturacion = 1,
                CodFactura = @CodFactura,
                NumeroFactura = LEFT(@NumeroFactura, 50),
                FechaFacturado = DATEADD(hour, -5, SYSUTCDATETIME()),
                Estado = CASE WHEN Estado IN ('EN_ESPERA','PREPARANDO','EN_SERVICIO','EN_BANO','EN_CORTE','LISTO_RETIRO') THEN 'ENTREGADO' ELSE Estado END,
                FechaEntrega = CASE WHEN FechaEntrega IS NULL THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE FechaEntrega END,
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdOrden = @IdOrden AND IdEmpresa = @IdEmpresa AND ISNULL(Facturado, 0) = 0 AND Estado NOT IN ('CANCELADO', 'CANCELADA');
            """,
            new { IdOrden = idOrden, IdEmpresa = idEmp, CodFactura = codFactura > 0 ? codFactura : (int?)null, NumeroFactura = numeroFactura ?? "" });

        if (filas <= 0)
            return (false, "La orden de peluquería ya fue facturada o cancelada por otro usuario.");

        try
        {
            await DescargarReservasOrdenAsync(idOrden, idEmp, meta.Value.IdSucursalInventario, $"PEL-{meta.Value.FolioEmpresa:0000}", idUsuario);
        }
        catch (Exception exDesc)
        {
            _logger?.LogWarning(exDesc, "Orden Peluquería #{IdOrden} marcada facturada, pero falló la descarga de reservas.", idOrden);
            await _db.ExecuteAsync(
                """
                UPDATE dbo.vt_peluqueria_cita
                SET Estado = 'COMPLETADA',
                    FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
                WHERE IdOrdenGenerada = @IdOrden AND IdEmpresa = @IdEmpresa AND Estado <> 'CANCELADA';
                """,
                new { IdOrden = idOrden, IdEmpresa = idEmp });
            await RegistrarEventoAsync(idOrden, idEmp, "FACTURADA", null, "ENTREGADO", $"Facturada: {numeroFactura} ({nombreUsuario}) · Pendiente revisar inventario: {exDesc.Message}");
            _notificacionHub?.NotificarCambio(null);
            return (false, $"Orden marcada como facturada, pero revise la descarga de inventario: {exDesc.Message}");
        }

        await _db.ExecuteAsync(
            """
            UPDATE dbo.vt_peluqueria_cita
            SET Estado = 'COMPLETADA',
                FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE IdOrdenGenerada = @IdOrden AND IdEmpresa = @IdEmpresa AND Estado <> 'CANCELADA';
            """,
            new { IdOrden = idOrden, IdEmpresa = idEmp });
        await RegistrarEventoAsync(idOrden, idEmp, "FACTURADA", null, "ENTREGADO", $"Facturada: {numeroFactura} ({nombreUsuario})");
        _notificacionHub?.NotificarCambio(null);
        return (true, "Orden de peluquería marcada como facturada.");
    }

    private async Task RecalcularTotalesOrdenAsync(int idOrden)
    {
        await _db.ExecuteAsync(
            """
            UPDATE o
            SET o.Subtotal = ISNULL(x.Sub, 0),
                o.TotalIva = ISNULL(x.Iva, 0),
                o.Total = ISNULL(x.Tot, 0),
                o.FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
            FROM dbo.vt_peluqueria_orden o
            OUTER APPLY (
                SELECT SUM(Subtotal) AS Sub, SUM(ValorIva) AS Iva, SUM(Total) AS Tot
                FROM dbo.vt_peluqueria_orden_det d WHERE d.IdOrden = o.IdOrden
            ) x
            WHERE o.IdOrden = @IdOrden;
            """,
            new { IdOrden = idOrden });
    }

    private async Task HidratarOrdenesAsync(List<PeluqueriaOrdenResumenDto> ordenes, bool incluirEventos)
    {
        if (ordenes.Count == 0) return;
        var ids = ordenes.Select(o => o.IdOrden).Distinct().ToList();
        var detsList = new List<PeluqueriaOrdenDetalleDto>();
        var fotos = new List<PeluqueriaFotoDto>();
        var evsList = incluirEventos ? new List<PeluqueriaEventoDto>() : null;

        foreach (var chunk in ids.Chunk(500))
        {
            var chunkIds = chunk.ToArray();
            detsList.AddRange(await _db.QueryAsync<PeluqueriaOrdenDetalleDto>(
                "SELECT * FROM dbo.vt_peluqueria_orden_det WITH (NOLOCK) WHERE IdOrden IN @Ids ORDER BY IdDetalle;", new { Ids = chunkIds }));
            fotos.AddRange(await _db.QueryAsync<PeluqueriaFotoDto>(
                "SELECT IdFoto, IdOrden, Etapa, NombreArchivo, Descripcion, FechaSubida FROM dbo.vt_peluqueria_foto WITH (NOLOCK) WHERE IdOrden IN @Ids ORDER BY FechaSubida DESC;", new { Ids = chunkIds }));
            if (evsList is not null)
            {
                evsList.AddRange(await _db.QueryAsync<PeluqueriaEventoDto>(
                    "SELECT * FROM dbo.vt_peluqueria_evento WITH (NOLOCK) WHERE IdOrden IN @Ids ORDER BY FechaEvento DESC, IdEvento DESC;", new { Ids = chunkIds }));
            }
        }

        var dets = detsList.GroupBy(x => x.IdOrden).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var o in ordenes)
        {
            o.Items = dets.TryGetValue(o.IdOrden, out var ld) ? ld : [];
            o.Fotos = fotos.Where(f => f.IdOrden == o.IdOrden).Select(f =>
            {
                f.Url = $"/PeluqueriaFotos/{o.IdEmpresa}/{o.IdOrden}/{f.NombreArchivo}";
                return f;
            }).ToList();
        }
        if (evsList is not null)
        {
            var evs = evsList.GroupBy(x => x.IdOrden).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var o in ordenes)
                o.Eventos = evs.TryGetValue(o.IdOrden, out var le) ? le : [];
        }
    }

    private async Task RegistrarEventoAsync(int idOrden, int idEmpresa, string tipo, string? ant, string? nuevo, string? detalle)
    {
        var rolUsr = _session.IsAuthenticated
            ? await _db.ExecuteScalarAsync<string?>(
                "SELECT RTRIM(ISNULL(tipuser_descripcion, '')) FROM dbo.vt_tipos_usuarios WITH (NOLOCK) WHERE tipuser_numero = @Rol;",
                new { Rol = _session.TipoUser })
            : null;
        await _db.ExecuteAsync(
            """
            INSERT INTO dbo.vt_peluqueria_evento (
                IdOrden, IdEmpresa, TipoEvento, EstadoAnterior, EstadoNuevo,
                IdUsuario, NombreUsuario, RolUsuario, Detalle, FechaEvento
            ) VALUES (
                @IdOrden, @IdEmpresa, @Tipo, @Ant, @Nuevo,
                @IdUsr, @NombreUsr, @RolUsr, @Detalle, DATEADD(hour, -5, SYSUTCDATETIME())
            );
            """,
            new
            {
                IdOrden = idOrden, IdEmpresa = idEmpresa, Tipo = tipo, Ant = ant, Nuevo = nuevo,
                IdUsr = _session.IsAuthenticated ? _session.IdUser : (int?)null,
                NombreUsr = LimpiarNullable(_session.NombreUsuario, 150),
                RolUsr = LimpiarNullable(rolUsr, 80),
                Detalle = LimpiarNullable(detalle, 400)
            });
    }

    private async Task<SedeEmpresaRow?> ResolverSedeWebAsync(int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not int idEmp || idLocalidad <= 0) return null;
        return await _db.QueryFirstOrDefaultAsync<SedeEmpresaRow>(
            """
            SELECT TOP (1) CAST(loc_id AS int) AS IdLocalidad, idEmpresa AS IdEmpresa,
                   ISNULL(idSucursal, CAST(loc_id AS int)) AS IdSucursal, RTRIM(ISNULL(loc_descripcion, '')) AS Nombre
            FROM dbo.vt_localidades WITH (NOLOCK)
            WHERE idEmpresa = @IdEmpresa AND CAST(loc_id AS int) = @IdLocalidad AND ISNULL(loc_estado, 'A') = 'A';
            """,
            new { IdEmpresa = idEmp, IdLocalidad = idLocalidad });
    }

    private static List<PeluqueriaProductoPreventivoDto> MapearProductosPreventivos(IEnumerable<ProductoRow> rows)
        => rows.Select(r => new PeluqueriaProductoPreventivoDto
        {
            CodigoProducto = r.CodigoProducto, CodigoPrincipal = r.CodigoPrincipal, Nombre = r.Nombre,
            Subcategoria = r.Subcategoria, UnidadMedida = r.UnidadMedida,
            FactorConversion = r.FactorConversion > 0m ? r.FactorConversion : 1m,
            PrecioUnitario = r.PrecioUnitario,
            TarifaIva = NormalizarTarifaIva(r.CodigoImpuestoSri, r.PorcentajeImpuestoRaw),
            CodigoImpuestoSri = string.IsNullOrWhiteSpace(r.CodigoImpuestoSri) ? "2" : r.CodigoImpuestoSri.Trim(),
            ManejaInventario = r.ManejaInventario, StockDisponible = r.StockDisponible
        }).ToList();

    private static string NormalizarTipoVacuna10Chars(string? subtipo)
    {
        var s = (subtipo ?? "").Trim().ToLowerInvariant();
        if (s.Contains("extern") || s.Contains("antiparasit") || s.Contains("pipeta")) return "Externo";
        if (s.Contains("desparasit")) return "Desparasit";
        return "Vacunación";
    }

    private static decimal NormalizarTarifaIva(string? codigoImpuesto, string? porcentajeRaw)
    {
        if (!string.Equals((codigoImpuesto ?? string.Empty).Trim(), "2", StringComparison.OrdinalIgnoreCase))
            return 0m;
        if (string.IsNullOrWhiteSpace(porcentajeRaw)) return 0m;
        var limpio = new string(porcentajeRaw.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray()).Replace(',', '.');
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

    private static bool TryParseHoraFin(string valor, out TimeSpan hora)
    {
        if (valor == "24:00") { hora = TimeSpan.FromDays(1); return true; }
        return TimeSpan.TryParse(valor, out hora);
    }

    private static string? DetectarExtensionImagen(byte[] bytes, string nombre)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return ".jpg";
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50) return ".webp";
        return null;
    }

    private static string? LimpiarNullable(string? s, int max)
    {
        var t = (s ?? string.Empty).Trim();
        if (t.Length == 0) return null;
        return t.Length > max ? t[..max] : t;
    }

    private static PeluqueriaResultadoDto Err(string msg) => new() { Exito = false, Mensaje = msg };

    public static string NormalizarEstadoOrden(string? est) => (est ?? "").Trim().ToUpperInvariant() switch
    {
        "EN_BANO" or "EN_CORTE" => "EN_SERVICIO",
        var s => s
    };

    public static string EtiquetaEstadoOrden(string? est) => NormalizarEstadoOrden(est) switch
    {
        "EN_ESPERA" => "En espera",
        "PREPARANDO" => "Preparando para servicio",
        "EN_SERVICIO" => "En servicio",
        "LISTO_RETIRO" => "Listo para retirar",
        "ENTREGADO" => "Entregado",
        "CANCELADO" => "Cancelado",
        _ => est ?? ""
    };

    public static string EtiquetaEstadoCita(string? est) => (est ?? "").ToUpperInvariant() switch
    {
        "PROGRAMADA" => "Programada",
        "CONFIRMADA" => "Confirmada",
        "EN_ATENCION" => "En atención",
        "COMPLETADA" => "Completada",
        "CANCELADA" => "Cancelada",
        _ => est ?? ""
    };

    public static int IndiceEtapaFlujo(string? est) => Math.Max(0, Array.IndexOf(EtapasOrdenFlujo, NormalizarEstadoOrden(est)));
}
