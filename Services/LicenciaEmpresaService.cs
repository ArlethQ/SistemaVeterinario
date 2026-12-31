using System.Collections.Concurrent;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface ILicenciaEmpresaService
{
    Task EnsureSchemaAsync();
    Task<LicenciaEfectivaEmpresa> ObtenerEfectivaAsync(int idEmpresa, bool forzarRecarga = false);
    Task<LicenciaConfiguracionAdminDto> ObtenerConfiguracionAdminAsync(int idEmpresa);
    Task<Dictionary<int, LicenciaEmpresaResumenDto>> ListarResumenesAdminAsync();
    Task<(bool Exito, string Mensaje)> GuardarConfiguracionAsync(LicenciaGuardarRequest req);
    Task<List<LicenciaHistorialDto>> ObtenerHistorialAsync(int idEmpresa);
    void InvalidarCache(int idEmpresa);
}

public sealed class LicenciaEmpresaService : ILicenciaEmpresaService
{
    private static volatile bool _schemaListo;
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);
    private static readonly ConcurrentDictionary<int, (LicenciaEfectivaEmpresa Licencia, DateTime ExpiraUtc)> Cache = new();
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(2);

    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly LicenciaEmpresaHub _hub;
    private readonly ILogger<LicenciaEmpresaService> _logger;

    public LicenciaEmpresaService(
        ISqlDataService db,
        SessionStateService session,
        LicenciaEmpresaHub hub,
        ILogger<LicenciaEmpresaService> logger)
    {
        _db = db;
        _session = session;
        _hub = hub;
        _logger = logger;
    }

    public async Task EnsureSchemaAsync()
    {
        if (_schemaListo) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (_schemaListo) return;
            await _db.ExecuteAsync("""
                IF OBJECT_ID(N'dbo.vt_empresa_licencia', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_empresa_licencia (
                        IdEmpresa INT NOT NULL PRIMARY KEY,
                        ModoLicencia VARCHAR(20) NOT NULL CONSTRAINT DF_vt_emp_lic_Modo DEFAULT ('SUSCRIPCION'),
                        PlanManual VARCHAR(20) NULL,
                        VigenciaManualHasta DATETIME2 NULL,
                        Suspendida BIT NOT NULL CONSTRAINT DF_vt_emp_lic_Susp DEFAULT (0),
                        MotivoSuspension NVARCHAR(300) NULL,
                        OverrideEBravus TINYINT NULL,
                        OverridePetshop TINYINT NULL,
                        OverridePeluqueria TINYINT NULL,
                        OverrideConsultorio TINYINT NULL,
                        OverrideClinica TINYINT NULL,
                        OverrideHospital TINYINT NULL,
                        OverrideAsistenteIa TINYINT NULL,
                        CuotaIaMensualManual INT NULL,
                        NotasInternas NVARCHAR(500) NULL,
                        ActualizadoPor NVARCHAR(150) NULL,
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_emp_lic_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;

                IF OBJECT_ID(N'dbo.vt_empresa_licencia_historial', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_empresa_licencia_historial (
                        IdHistorial INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdEmpresa INT NOT NULL,
                        Accion NVARCHAR(80) NOT NULL,
                        DetalleAnterior NVARCHAR(1000) NULL,
                        DetalleNuevo NVARCHAR(1000) NULL,
                        Motivo NVARCHAR(300) NULL,
                        UsuarioSuperadmin NVARCHAR(150) NOT NULL,
                        Fecha DATETIME2 NOT NULL CONSTRAINT DF_vt_emp_lichist_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );

                    CREATE INDEX IX_vt_empresa_licencia_historial_EmpFec
                        ON dbo.vt_empresa_licencia_historial (IdEmpresa, Fecha DESC);
                END;
                """);
            _schemaListo = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }

    public void InvalidarCache(int idEmpresa)
    {
        if (idEmpresa > 0)
            Cache.TryRemove(idEmpresa, out _);
        else
            Cache.Clear();

        if (idEmpresa > 0)
            _hub.NotificarCambio(idEmpresa);
    }

    public async Task<LicenciaEfectivaEmpresa> ObtenerEfectivaAsync(int idEmpresa, bool forzarRecarga = false)
    {
        if (idEmpresa <= 0)
            return LicenciaEfectivaEmpresa.Heredado(idEmpresa);

        if (!forzarRecarga && Cache.TryGetValue(idEmpresa, out var cached) && cached.ExpiraUtc > DateTime.UtcNow)
            return cached.Licencia;

        await EnsureSchemaAsync();

        var configTask = _db.QueryFirstOrDefaultAsync<LicenciaEmpresaConfigDto>(
            "SELECT * FROM dbo.vt_empresa_licencia WITH (NOLOCK) WHERE IdEmpresa = @IdEmpresa;",
            new { IdEmpresa = idEmpresa });

        var compraTask = _db.QueryFirstOrDefaultAsync<CompraSuscripcion>(
            """
            IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                EXEC sys.sp_executesql
                    N'SELECT TOP (1) * FROM dbo.VT_SUSCRIPCION_COMPRA WITH (NOLOCK) WHERE IdEmpresa = @id ORDER BY Fecha DESC;',
                    N'@id int', @id = @IdEmpresa;
            ELSE
                SELECT CAST(NULL AS uniqueidentifier) AS Id WHERE 1 = 0;
            """,
            new { IdEmpresa = idEmpresa });

        await Task.WhenAll(configTask, compraTask);
        var efectiva = CalcularEfectiva(idEmpresa, configTask.Result, compraTask.Result);
        Cache[idEmpresa] = (efectiva, DateTime.UtcNow.Add(CacheTtl));
        return efectiva;
    }

    public async Task<LicenciaConfiguracionAdminDto> ObtenerConfiguracionAdminAsync(int idEmpresa)
    {
        if (!await _session.PuedeAdministrarEmpresasAsync())
            throw new UnauthorizedAccessException();

        await EnsureSchemaAsync();

        var config = await _db.QueryFirstOrDefaultAsync<LicenciaEmpresaConfigDto>(
            "SELECT * FROM dbo.vt_empresa_licencia WHERE IdEmpresa = @IdEmpresa;",
            new { IdEmpresa = idEmpresa });

        var compra = await _db.QueryFirstOrDefaultAsync<CompraSuscripcion>(
            """
            IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                EXEC sys.sp_executesql
                    N'SELECT TOP (1) * FROM dbo.VT_SUSCRIPCION_COMPRA WHERE IdEmpresa = @id ORDER BY Fecha DESC;',
                    N'@id int', @id = @IdEmpresa;
            ELSE
                SELECT CAST(NULL AS uniqueidentifier) AS Id WHERE 1 = 0;
            """,
            new { IdEmpresa = idEmpresa });

        var historial = await ObtenerHistorialInternoAsync(idEmpresa);
        var efectiva = CalcularEfectiva(idEmpresa, config, compra);

        LicenciaEmpresaConfigDto configUi;
        if (config is not null)
        {
            configUi = config.Clonar();
        }
        else if (compra is not null)
        {
            configUi = new LicenciaEmpresaConfigDto
            {
                IdEmpresa = idEmpresa,
                ModoLicencia = "SUSCRIPCION",
                PlanManual = compra.Plan,
                VigenciaManualHasta = compra.VigenciaHasta
            };
        }
        else
        {
            configUi = new LicenciaEmpresaConfigDto
            {
                IdEmpresa = idEmpresa,
                ModoLicencia = "HEREDADO",
                PlanManual = "hospital"
            };
        }

        return new LicenciaConfiguracionAdminDto
        {
            Config = configUi,
            SuscripcionComercial = compra,
            Efectiva = efectiva,
            Historial = historial,
            TieneConfigGuardada = config is not null
        };
    }

    public async Task<Dictionary<int, LicenciaEmpresaResumenDto>> ListarResumenesAdminAsync()
    {
        if (!await _session.PuedeAdministrarEmpresasAsync())
            throw new UnauthorizedAccessException();

        await EnsureSchemaAsync();

        var empresasTask = _db.QueryAsync<int>("SELECT idEmpresa FROM dbo.EMPRESA WITH (NOLOCK);");
        var configsTask = _db.QueryAsync<LicenciaEmpresaConfigDto>("SELECT * FROM dbo.vt_empresa_licencia WITH (NOLOCK);");
        var comprasTask = _db.QueryAsync<CompraSuscripcion>(
            """
            IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                EXEC sys.sp_executesql N'SELECT * FROM dbo.VT_SUSCRIPCION_COMPRA WITH (NOLOCK) WHERE IdEmpresa IS NOT NULL ORDER BY Fecha DESC;';
            ELSE
                SELECT CAST(NULL AS uniqueidentifier) AS Id WHERE 1 = 0;
            """);

        await Task.WhenAll(empresasTask, configsTask, comprasTask);

        var configsPorEmpresa = configsTask.Result.ToDictionary(c => c.IdEmpresa);
        var comprasPorEmpresa = new Dictionary<int, CompraSuscripcion>();
        foreach (var c in comprasTask.Result)
        {
            if (c.IdEmpresa is int empId && empId > 0 && !comprasPorEmpresa.ContainsKey(empId))
                comprasPorEmpresa[empId] = c;
        }

        var resultado = new Dictionary<int, LicenciaEmpresaResumenDto>();
        foreach (var idEmpresa in empresasTask.Result)
        {
            configsPorEmpresa.TryGetValue(idEmpresa, out var cfg);
            comprasPorEmpresa.TryGetValue(idEmpresa, out var compra);
            var ef = CalcularEfectiva(idEmpresa, cfg, compra);

            var estadoVisual = ef.EstaSuspendida
                ? "Suspendida"
                : ef.EstaVencida
                    ? "Vencida"
                    : ef.ModoLicencia switch
                    {
                        "MANUAL" => "Manual",
                        "SUSCRIPCION" => "Suscripción",
                        _ => "Heredado"
                    };

            resultado[idEmpresa] = new LicenciaEmpresaResumenDto
            {
                IdEmpresa = idEmpresa,
                ModoLicencia = ef.ModoLicencia,
                PlanEfectivo = ef.PlanEfectivo,
                NombrePlan = ef.NombrePlanEfectivo,
                EstadoVisual = estadoVisual,
                VigenciaHasta = ef.VigenciaHasta,
                EstaVencida = ef.EstaVencida,
                EstaSuspendida = ef.EstaSuspendida,
                TieneOverridesManuales = cfg?.TieneOverridesManuales ?? false,
                PermiteEBravus = ef.PermiteEBravus,
                PermitePetshop = ef.PermitePetshop,
                PermitePeluqueria = ef.PermitePeluqueria,
                PermiteAsistenteIa = ef.PermiteAsistenteIa
            };
        }

        return resultado;
    }

    public async Task<(bool Exito, string Mensaje)> GuardarConfiguracionAsync(LicenciaGuardarRequest req)
    {
        if (!await _session.PuedeAdministrarEmpresasAsync())
            throw new UnauthorizedAccessException();

        if (req.IdEmpresa <= 0)
            return (false, "Empresa inválida.");

        var modo = (req.ModoLicencia ?? "SUSCRIPCION").Trim().ToUpperInvariant();
        if (modo is not ("SUSCRIPCION" or "MANUAL" or "HEREDADO"))
            return (false, "Modo de licencia inválido.");

        string? planManual = null;
        if (modo == "MANUAL")
        {
            planManual = (req.PlanManual ?? "gratuito").Trim().ToLowerInvariant();
            if (planManual is not ("gratuito" or "consultorio" or "clinica" or "hospital" or "completo"))
                return (false, "Selecciona un plan base válido.");
        }
        else if (!string.IsNullOrWhiteSpace(req.PlanManual))
        {
            planManual = req.PlanManual.Trim().ToLowerInvariant();
        }

        static byte? NormalizarOverride(byte? v) => v is 0 or 1 ? v : null;
        var ovEBravus = NormalizarOverride(req.OverrideEBravus);
        var ovPetshop = NormalizarOverride(req.OverridePetshop);
        var ovPeluqueria = NormalizarOverride(req.OverridePeluqueria);
        var ovConsultorio = NormalizarOverride(req.OverrideConsultorio);
        var ovClinica = NormalizarOverride(req.OverrideClinica);
        var ovHospital = NormalizarOverride(req.OverrideHospital);
        var ovIa = NormalizarOverride(req.OverrideAsistenteIa);

        int? cuotaIa = req.CuotaIaMensualManual is >= 0 ? req.CuotaIaMensualManual : null;
        var motivoSusp = req.Suspendida ? Cortar(req.MotivoSuspension, 300) : null;
        var notas = Cortar(req.NotasInternas, 500);
        var motivo = Cortar(req.MotivoCambio, 300);
        var usuario = Cortar(!string.IsNullOrWhiteSpace(_session.NombreUsuario) ? _session.NombreUsuario : _session.LoginUser, 150) ?? "Superadministrador";

        await EnsureSchemaAsync();

        var anterior = await _db.QueryFirstOrDefaultAsync<LicenciaEmpresaConfigDto>(
            "SELECT * FROM dbo.vt_empresa_licencia WHERE IdEmpresa = @IdEmpresa;",
            new { req.IdEmpresa });

        var nuevoObj = new LicenciaEmpresaConfigDto
        {
            IdEmpresa = req.IdEmpresa,
            ModoLicencia = modo,
            PlanManual = planManual,
            VigenciaManualHasta = modo == "MANUAL" ? req.VigenciaManualHasta : req.VigenciaManualHasta,
            Suspendida = req.Suspendida,
            MotivoSuspension = motivoSusp,
            OverrideEBravus = ovEBravus,
            OverridePetshop = ovPetshop,
            OverridePeluqueria = ovPeluqueria,
            OverrideConsultorio = ovConsultorio,
            OverrideClinica = ovClinica,
            OverrideHospital = ovHospital,
            OverrideAsistenteIa = ovIa,
            CuotaIaMensualManual = cuotaIa,
            NotasInternas = notas,
            ActualizadoPor = usuario
        };

        try
        {
            await _db.ExecuteAsync("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                IF EXISTS (SELECT 1 FROM dbo.vt_empresa_licencia WITH (UPDLOCK, HOLDLOCK) WHERE IdEmpresa = @IdEmpresa)
                BEGIN
                    UPDATE dbo.vt_empresa_licencia
                    SET ModoLicencia = @ModoLicencia,
                        PlanManual = @PlanManual,
                        VigenciaManualHasta = @VigenciaManualHasta,
                        Suspendida = @Suspendida,
                        MotivoSuspension = @MotivoSuspension,
                        OverrideEBravus = @OverrideEBravus,
                        OverridePetshop = @OverridePetshop,
                        OverridePeluqueria = @OverridePeluqueria,
                        OverrideConsultorio = @OverrideConsultorio,
                        OverrideClinica = @OverrideClinica,
                        OverrideHospital = @OverrideHospital,
                        OverrideAsistenteIa = @OverrideAsistenteIa,
                        CuotaIaMensualManual = @CuotaIaMensualManual,
                        NotasInternas = @NotasInternas,
                        ActualizadoPor = @ActualizadoPor,
                        FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
                    WHERE IdEmpresa = @IdEmpresa;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.vt_empresa_licencia (
                        IdEmpresa, ModoLicencia, PlanManual, VigenciaManualHasta,
                        Suspendida, MotivoSuspension,
                        OverrideEBravus, OverridePetshop, OverridePeluqueria,
                        OverrideConsultorio, OverrideClinica, OverrideHospital, OverrideAsistenteIa,
                        CuotaIaMensualManual, NotasInternas, ActualizadoPor, FechaActualizacion
                    )
                    VALUES (
                        @IdEmpresa, @ModoLicencia, @PlanManual, @VigenciaManualHasta,
                        @Suspendida, @MotivoSuspension,
                        @OverrideEBravus, @OverridePetshop, @OverridePeluqueria,
                        @OverrideConsultorio, @OverrideClinica, @OverrideHospital, @OverrideAsistenteIa,
                        @CuotaIaMensualManual, @NotasInternas, @ActualizadoPor, DATEADD(hour, -5, SYSUTCDATETIME())
                    );
                END;

                INSERT INTO dbo.vt_empresa_licencia_historial (
                    IdEmpresa, Accion, DetalleAnterior, DetalleNuevo, Motivo, UsuarioSuperadmin, Fecha
                )
                VALUES (
                    @IdEmpresa, @Accion, @DetalleAnterior, @DetalleNuevo, @Motivo, @ActualizadoPor, DATEADD(hour, -5, SYSUTCDATETIME())
                );
                COMMIT;
                """,
                new
                {
                    nuevoObj.IdEmpresa,
                    nuevoObj.ModoLicencia,
                    nuevoObj.PlanManual,
                    nuevoObj.VigenciaManualHasta,
                    nuevoObj.Suspendida,
                    nuevoObj.MotivoSuspension,
                    nuevoObj.OverrideEBravus,
                    nuevoObj.OverridePetshop,
                    nuevoObj.OverridePeluqueria,
                    nuevoObj.OverrideConsultorio,
                    nuevoObj.OverrideClinica,
                    nuevoObj.OverrideHospital,
                    nuevoObj.OverrideAsistenteIa,
                    nuevoObj.CuotaIaMensualManual,
                    nuevoObj.NotasInternas,
                    nuevoObj.ActualizadoPor,
                    Accion = anterior is null ? "CONFIGURACION_INICIAL" : "ACTUALIZACION_LICENCIA",
                    DetalleAnterior = Cortar(anterior is null ? "Sin configuración manual previa" : ResumirConfig(anterior), 1000),
                    DetalleNuevo = Cortar(ResumirConfig(nuevoObj), 1000),
                    Motivo = motivo
                });

            InvalidarCache(req.IdEmpresa);
            return (true, "Licencia y módulos actualizados. Los cambios ya están activos en vivo para esta empresa.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar licencia de empresa {IdEmpresa}", req.IdEmpresa);
            return (false, "No se pudo guardar la configuración de licencia.");
        }
    }

    public async Task<List<LicenciaHistorialDto>> ObtenerHistorialAsync(int idEmpresa)
    {
        if (!await _session.PuedeAdministrarEmpresasAsync())
            throw new UnauthorizedAccessException();

        await EnsureSchemaAsync();
        return await ObtenerHistorialInternoAsync(idEmpresa);
    }

    private async Task<List<LicenciaHistorialDto>> ObtenerHistorialInternoAsync(int idEmpresa) =>
        (await _db.QueryAsync<LicenciaHistorialDto>(
            """
            SELECT TOP (50) IdHistorial, IdEmpresa, Accion, DetalleAnterior, DetalleNuevo, Motivo, UsuarioSuperadmin, Fecha
            FROM dbo.vt_empresa_licencia_historial
            WHERE IdEmpresa = @IdEmpresa
            ORDER BY Fecha DESC, IdHistorial DESC;
            """,
            new { IdEmpresa = idEmpresa })).ToList();

    public static LicenciaEfectivaEmpresa CalcularEfectiva(
        int idEmpresa,
        LicenciaEmpresaConfigDto? config,
        CompraSuscripcion? compra)
    {
        // 1. Empresas preexistentes sin configuración manual ni suscripción web mantienen acceso heredado.
        if (config is null && compra is null)
            return LicenciaEfectivaEmpresa.Heredado(idEmpresa);

        var modo = config is not null
            ? (config.ModoLicencia ?? "SUSCRIPCION").Trim().ToUpperInvariant()
            : "SUSCRIPCION";

        var ef = new LicenciaEfectivaEmpresa
        {
            IdEmpresa = idEmpresa,
            ModoLicencia = modo,
            SuscripcionComercial = compra,
            ConfigManual = config,
            CuotaIaMensualManual = config?.CuotaIaMensualManual
        };

        // 2. Suspensión explícita corta todos los módulos excepto rutas mínimas en AccesoPlanVeterinaria.
        if (config?.Suspendida == true)
        {
            ef.EstaSuspendida = true;
            ef.MotivoBloqueo = string.IsNullOrWhiteSpace(config.MotivoSuspension)
                ? "El acceso de esta empresa está suspendido temporalmente por administración."
                : config.MotivoSuspension;
            ef.PlanEfectivo = modo == "MANUAL" ? (config.PlanManual ?? "gratuito") : (compra?.Plan ?? "heredado");
            ef.NombrePlanEfectivo = NombrePlan(ef.PlanEfectivo);
            ef.VigenciaHasta = modo == "MANUAL" ? config.VigenciaManualHasta : compra?.VigenciaHasta;
            ef.PermiteConsultorio = false;
            ef.PermiteClinica = false;
            ef.PermiteHospital = false;
            ef.PermiteEBravus = false;
            ef.PermitePetshop = false;
            ef.PermitePeluqueria = false;
            ef.PermiteAsistenteIa = false;
            return ef;
        }

        // 3. Base según modo efectivo.
        if (modo == "HEREDADO")
        {
            ef.PlanEfectivo = "heredado";
            ef.NombrePlanEfectivo = "Acceso heredado";
            ef.EsHeredadoSinRestriccion = true;
            ef.PermiteConsultorio = true;
            ef.PermiteClinica = true;
            ef.PermiteHospital = true;
            ef.PermiteEBravus = true;
            ef.PermitePetshop = true;
            ef.PermitePeluqueria = true;
            ef.PermiteAsistenteIa = true;
        }
        else if (modo == "MANUAL")
        {
            var planCod = (config?.PlanManual ?? "gratuito").Trim().ToLowerInvariant();
            ef.PlanEfectivo = planCod;
            ef.NombrePlanEfectivo = NombrePlan(planCod);
            ef.VigenciaHasta = config?.VigenciaManualHasta;
            var vencida = config?.VigenciaManualHasta.HasValue == true && config.VigenciaManualHasta.Value <= DateTime.UtcNow;
            ef.EstaVencida = vencida;

            if (planCod == "completo")
            {
                ef.EsHeredadoSinRestriccion = !vencida;
                ef.PermiteConsultorio = !vencida;
                ef.PermiteClinica = !vencida;
                ef.PermiteHospital = !vencida;
                ef.PermiteEBravus = !vencida;
                ef.PermitePetshop = !vencida;
                ef.PermitePeluqueria = !vencida;
                ef.PermiteAsistenteIa = !vencida;
            }
            else
            {
                var nivel = NivelPlan(planCod);
                ef.PermiteConsultorio = !vencida && nivel >= 1;
                ef.PermiteClinica = !vencida && nivel >= 2;
                ef.PermiteHospital = !vencida && nivel >= 3;
                ef.PermiteEBravus = !vencida && nivel >= 3;
                ef.PermitePetshop = !vencida && nivel >= 3;
                ef.PermitePeluqueria = !vencida && nivel >= 3;
                ef.PermiteAsistenteIa = !vencida;
            }
        }
        else // SUSCRIPCION
        {
            if (compra is null)
            {
                // Fallback seguro: empresa sin registro comercial todavía.
                ef.ModoLicencia = "HEREDADO";
                ef.PlanEfectivo = "heredado";
                ef.NombrePlanEfectivo = "Acceso heredado";
                ef.EsHeredadoSinRestriccion = true;
                ef.PermiteConsultorio = true;
                ef.PermiteClinica = true;
                ef.PermiteHospital = true;
                ef.PermiteEBravus = true;
                ef.PermitePetshop = true;
                ef.PermitePeluqueria = true;
                ef.PermiteAsistenteIa = true;
            }
            else
            {
                var activa = string.Equals(compra.Estado, "Activa", StringComparison.OrdinalIgnoreCase);
                var vencida = !activa || (compra.VigenciaHasta.HasValue && compra.VigenciaHasta.Value <= DateTime.UtcNow);
                var nivel = NivelPlan(compra.Plan);

                ef.PlanEfectivo = compra.Plan.Trim().ToLowerInvariant();
                ef.NombrePlanEfectivo = NombrePlan(ef.PlanEfectivo);
                ef.VigenciaHasta = compra.VigenciaHasta;
                ef.EstaVencida = vencida;
                ef.PermiteConsultorio = !vencida && nivel >= 1;
                ef.PermiteClinica = !vencida && nivel >= 2;
                ef.PermiteHospital = !vencida && nivel >= 3;
                ef.PermiteEBravus = !vencida && (nivel >= 3 || compra.Contax);
                ef.PermitePetshop = !vencida && (nivel >= 3 || compra.Petshop);
                ef.PermitePeluqueria = !vencida && (nivel >= 3 || compra.Peluqueria);
                ef.PermiteAsistenteIa = !vencida;
            }
        }

        // 4. Overrides manuales de 3 estados (siempre mandan sobre plan y suscripción).
        if (config is not null)
        {
            ef.PermiteConsultorio = AplicarOverride(ef.PermiteConsultorio, config.OverrideConsultorio);
            ef.PermiteClinica = AplicarOverride(ef.PermiteClinica, config.OverrideClinica);
            ef.PermiteHospital = AplicarOverride(ef.PermiteHospital, config.OverrideHospital);
            ef.PermiteEBravus = AplicarOverride(ef.PermiteEBravus, config.OverrideEBravus);
            ef.PermitePetshop = AplicarOverride(ef.PermitePetshop, config.OverridePetshop);
            ef.PermitePeluqueria = AplicarOverride(ef.PermitePeluqueria, config.OverridePeluqueria);
            ef.PermiteAsistenteIa = AplicarOverride(ef.PermiteAsistenteIa, config.OverrideAsistenteIa);

            // Si un override bloquea algo en un entorno heredado/completo, ya no es "sin restricción".
            if (config.OverrideConsultorio == 0 || config.OverrideClinica == 0 || config.OverrideHospital == 0 ||
                config.OverrideEBravus == 0 || config.OverridePetshop == 0 || config.OverridePeluqueria == 0 ||
                config.OverrideAsistenteIa == 0)
            {
                ef.EsHeredadoSinRestriccion = false;
            }
        }

        return ef;
    }

    private static bool AplicarOverride(bool baseValor, byte? ov) => ov switch
    {
        1 => true,
        0 => false,
        _ => baseValor
    };

    private static int NivelPlan(string? codigo)
    {
        var c = (codigo ?? "").Trim().ToLowerInvariant();
        if (c == "completo") return 3;
        return CatalogoSuscripciones.Planes.FirstOrDefault(p =>
            string.Equals(p.Codigo, c, StringComparison.OrdinalIgnoreCase))?.Nivel ?? 0;
    }

    public static string NombrePlan(string? codigo) => (codigo ?? "").Trim().ToLowerInvariant() switch
    {
        "gratuito" => "Gratuito",
        "consultorio" => "Consultorio",
        "clinica" => "Clínica",
        "hospital" => "Hospital",
        "completo" => "Completo (todo incluido)",
        "heredado" => "Acceso heredado",
        _ => string.IsNullOrWhiteSpace(codigo) ? "Sin plan" : codigo
    };

    private static string ResumirConfig(LicenciaEmpresaConfigDto c)
    {
        static string Ov(byte? v) => v switch { 1 => "ON", 0 => "OFF", _ => "Plan" };
        var vig = c.VigenciaManualHasta.HasValue ? c.VigenciaManualHasta.Value.ToString("dd/MM/yyyy") : "Sin venc.";
        return $"Modo={c.ModoLicencia}; Plan={c.PlanManual ?? "-"}; Vig={vig}; Susp={(c.Suspendida ? "SI" : "NO")}; " +
               $"eBravus={Ov(c.OverrideEBravus)}; Petshop={Ov(c.OverridePetshop)}; Peluqueria={Ov(c.OverridePeluqueria)}; " +
               $"Consultorio={Ov(c.OverrideConsultorio)}; Clinica={Ov(c.OverrideClinica)}; Hospital={Ov(c.OverrideHospital)}; IA={Ov(c.OverrideAsistenteIa)}";
    }

    private static string? Cortar(string? s, int max)
    {
        var t = s?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length <= max ? t : t[..max];
    }
}
