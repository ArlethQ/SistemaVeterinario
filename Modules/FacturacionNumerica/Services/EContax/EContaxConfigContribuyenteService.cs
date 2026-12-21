using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace Simetric.Services.EContax;

public sealed class EContaxConfigContribuyente
{
    public int IdEmpresa { get; set; }
    public string TipoContribuyente { get; set; } = "EMPRESA"; // EMPRESA | PERSONA_NATURAL
    public bool LlevaContabilidad { get; set; } = true;
    public bool GenerarAsientosSinContabilidad { get; set; } = true;
    public int DiasAlertaVencimiento { get; set; } = 5;
    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;

    public bool ModuloContableActivo => LlevaContabilidad || GenerarAsientosSinContabilidad;
}

public sealed class EContaxConfigContribuyenteService
{
    private static readonly SemaphoreSlim SchemaGate = new(1, 1);
    private static volatile bool _schemaEnsured;

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;

    public event Action? OnConfigChanged;

    public EContaxConfigContribuyenteService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
    }

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var connStr = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión.");
        var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        return conn;
    }

    public async Task EnsureSchemaAsync()
    {
        if (_schemaEnsured) return;
        await SchemaGate.WaitAsync();
        try
        {
            if (_schemaEnsured) return;
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteAsync("""
IF OBJECT_ID(N'[dbo].[ECONTAX_CONFIG_CONTRIBUYENTE]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_CONFIG_CONTRIBUYENTE] (
        [IdEmpresa] INT NOT NULL PRIMARY KEY,
        [TipoContribuyente] NVARCHAR(30) NOT NULL DEFAULT('EMPRESA'),
        [LlevaContabilidad] BIT NOT NULL DEFAULT(1),
        [GenerarAsientosSinContabilidad] BIT NOT NULL DEFAULT(1),
        [DiasAlertaVencimiento] INT NOT NULL DEFAULT(5),
        [FechaActualizacion] DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME())
    );
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_CUENTA_ENTIDAD]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_CUENTA_ENTIDAD] (
        [Id] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [TipoEntidad] NVARCHAR(30) NOT NULL, -- PRODUCTO | CLIENTE | PROVEEDOR | PACIENTE
        [IdEntidad] NVARCHAR(60) NOT NULL,
        [CodigoCuenta] NVARCHAR(40) NOT NULL,
        [EsServicio] BIT NOT NULL DEFAULT(0),
        [FechaActualizacion] DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME()),
        CONSTRAINT [UX_ECONTAX_CUENTA_ENTIDAD] UNIQUE ([IdEmpresa], [TipoEntidad], [IdEntidad])
    );
END;
""");
            _schemaEnsured = true;
        }
        finally
        {
            SchemaGate.Release();
        }
    }

    public async Task<EContaxConfigContribuyente> ObtenerPorEmpresaAsync(int idEmpresa)
    {
        await EnsureSchemaAsync();
        await using var conn = await OpenConnectionAsync();
        var cfg = await conn.QueryFirstOrDefaultAsync<EContaxConfigContribuyente>(
            "SELECT * FROM dbo.ECONTAX_CONFIG_CONTRIBUYENTE WHERE IdEmpresa = @IdEmpresa",
            new { IdEmpresa = idEmpresa });
        return cfg ?? new EContaxConfigContribuyente { IdEmpresa = idEmpresa };
    }

    public async Task<EContaxConfigContribuyente> ObtenerAsync(int userId)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var actor = await _tenantService.GetContextAsync(db, userId);
            return await ObtenerPorEmpresaAsync(actor.IdEmpresa);
        }
        catch
        {
            return new EContaxConfigContribuyente();
        }
    }

    public async Task GuardarAsync(int userId, EContaxConfigContribuyente cfg)
    {
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);

        cfg.IdEmpresa = actor.IdEmpresa;
        cfg.TipoContribuyente = string.Equals(cfg.TipoContribuyente, "PERSONA_NATURAL", StringComparison.OrdinalIgnoreCase)
            ? "PERSONA_NATURAL"
            : "EMPRESA";
        if (cfg.LlevaContabilidad)
            cfg.GenerarAsientosSinContabilidad = true;
        cfg.DiasAlertaVencimiento = Math.Clamp(cfg.DiasAlertaVencimiento, 1, 60);

        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync("""
            MERGE dbo.ECONTAX_CONFIG_CONTRIBUYENTE AS t
            USING (SELECT @IdEmpresa AS IdEmpresa) AS s
            ON t.IdEmpresa = s.IdEmpresa
            WHEN MATCHED THEN
                UPDATE SET
                    TipoContribuyente = @TipoContribuyente,
                    LlevaContabilidad = @LlevaContabilidad,
                    GenerarAsientosSinContabilidad = @GenerarAsientosSinContabilidad,
                    DiasAlertaVencimiento = @DiasAlertaVencimiento,
                    FechaActualizacion = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT (IdEmpresa, TipoContribuyente, LlevaContabilidad, GenerarAsientosSinContabilidad, DiasAlertaVencimiento)
                VALUES (@IdEmpresa, @TipoContribuyente, @LlevaContabilidad, @GenerarAsientosSinContabilidad, @DiasAlertaVencimiento);
            """, cfg);

        OnConfigChanged?.Invoke();
    }

    // ==================== CUENTAS CONTABLES ASOCIADAS A ENTIDADES ====================

    public async Task<string?> ObtenerCuentaPorEmpresaAsync(int idEmpresa, string tipoEntidad, string idEntidad)
    {
        if (string.IsNullOrWhiteSpace(idEntidad)) return null;
        await EnsureSchemaAsync();
        await using var conn = await OpenConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<string?>(
            "SELECT CodigoCuenta FROM dbo.ECONTAX_CUENTA_ENTIDAD WHERE IdEmpresa = @IdEmpresa AND TipoEntidad = @Tipo AND IdEntidad = @Id",
            new { IdEmpresa = idEmpresa, Tipo = tipoEntidad.Trim().ToUpperInvariant(), Id = idEntidad.Trim() });
    }

    public async Task<string?> ObtenerCuentaEntidadAsync(int userId, string tipoEntidad, string idEntidad)
    {
        if (string.IsNullOrWhiteSpace(idEntidad)) return null;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var actor = await _tenantService.GetContextAsync(db, userId);
            return await ObtenerCuentaPorEmpresaAsync(actor.IdEmpresa, tipoEntidad, idEntidad);
        }
        catch
        {
            return null;
        }
    }

    public async Task<Dictionary<string, string>> ListarCuentasEntidadAsync(int userId, string tipoEntidad)
    {
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await using var conn = await OpenConnectionAsync();
        var rows = await conn.QueryAsync<(string IdEntidad, string CodigoCuenta)>(
            "SELECT IdEntidad, CodigoCuenta FROM dbo.ECONTAX_CUENTA_ENTIDAD WHERE IdEmpresa = @IdEmpresa AND TipoEntidad = @Tipo",
            new { actor.IdEmpresa, Tipo = tipoEntidad.Trim().ToUpperInvariant() });
        return rows.ToDictionary(x => x.IdEntidad, x => x.CodigoCuenta, StringComparer.OrdinalIgnoreCase);
    }

    public async Task GuardarCuentaEntidadAsync(int userId, string tipoEntidad, string idEntidad, string? codigoCuenta, bool esServicio = false)
    {
        if (string.IsNullOrWhiteSpace(idEntidad)) return;
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        var tipo = tipoEntidad.Trim().ToUpperInvariant();
        var id = idEntidad.Trim();

        await using var conn = await OpenConnectionAsync();
        if (string.IsNullOrWhiteSpace(codigoCuenta))
        {
            await conn.ExecuteAsync(
                "DELETE FROM dbo.ECONTAX_CUENTA_ENTIDAD WHERE IdEmpresa = @IdEmpresa AND TipoEntidad = @Tipo AND IdEntidad = @Id",
                new { actor.IdEmpresa, Tipo = tipo, Id = id });
            return;
        }

        await conn.ExecuteAsync("""
            MERGE dbo.ECONTAX_CUENTA_ENTIDAD AS t
            USING (SELECT @IdEmpresa AS IdEmpresa, @Tipo AS TipoEntidad, @Id AS IdEntidad) AS s
            ON t.IdEmpresa = s.IdEmpresa AND t.TipoEntidad = s.TipoEntidad AND t.IdEntidad = s.IdEntidad
            WHEN MATCHED THEN
                UPDATE SET CodigoCuenta = @CodigoCuenta, EsServicio = @EsServicio, FechaActualizacion = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT (IdEmpresa, TipoEntidad, IdEntidad, CodigoCuenta, EsServicio)
                VALUES (@IdEmpresa, @Tipo, @Id, @CodigoCuenta, @EsServicio);
            """, new { actor.IdEmpresa, Tipo = tipo, Id = id, CodigoCuenta = codigoCuenta.Trim(), EsServicio = esServicio });
    }
}
