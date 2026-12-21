using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace Simetric.Services.EContax;

public sealed class EContaxArqueoCaja
{
    public int IdArqueo { get; set; }
    public int IdEmpresa { get; set; }
    public int? IdSucursal { get; set; }
    public int IdUsuarioApertura { get; set; }
    public string UsuarioApertura { get; set; } = string.Empty;
    public DateTime FechaApertura { get; set; } = DateTime.Now;
    public DateTime? FechaCierre { get; set; }
    public decimal SaldoInicial { get; set; }
    public decimal TotalEfectivoSistema { get; set; }
    public decimal TotalTransferenciaSistema { get; set; }
    public decimal TotalTarjetaSistema { get; set; }
    public decimal TotalChequeSistema { get; set; }
    public decimal TotalOtrosSistema { get; set; }
    public decimal TotalIngresosManuales { get; set; }
    public decimal TotalEgresosManuales { get; set; }
    public decimal EfectivoContado { get; set; }
    public decimal DiferenciaEfectivo { get; set; }
    public string Estado { get; set; } = "ABIERTA"; // ABIERTA | CERRADA
    public string? Observacion { get; set; }
    public string? DetalleDenominacionesJson { get; set; }
}

public sealed class EContaxArqueoMovimiento
{
    public int IdMovimiento { get; set; }
    public int IdEmpresa { get; set; }
    public int? IdArqueo { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public string TipoMovimiento { get; set; } = "COBRO_VENTA"; // COBRO_VENTA | PAGO_COMPRA | INGRESO_CAJA | EGRESO_CAJA
    public string FormaPago { get; set; } = "EFECTIVO"; // EFECTIVO | TRANSFERENCIA | TARJETA_CREDITO | TARJETA_DEBITO | CHEQUE | OTROS
    public decimal Monto { get; set; }
    public string? Referencia { get; set; }
    public string? Documento { get; set; }
    public string? Tercero { get; set; }
    public string? Observacion { get; set; }
    public int IdUsuario { get; set; }
}

public sealed class ResumenArqueoActivoDto
{
    public EContaxArqueoCaja? Arqueo { get; set; }
    public List<EContaxArqueoMovimiento> Movimientos { get; set; } = [];
    public decimal EfectivoEsperadoEnCaja { get; set; }
    public decimal TotalCobrosVentas { get; set; }
    public decimal TotalPagosCompras { get; set; }
    public Dictionary<string, decimal> TotalesPorFormaPago { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class EContaxArqueoCajaService
{
    private static readonly SemaphoreSlim SchemaGate = new(1, 1);
    private static volatile bool _schemaEnsured;

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;

    public EContaxArqueoCajaService(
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
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión para Arqueo de Caja.");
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
IF OBJECT_ID(N'[dbo].[ECONTAX_ARQUEO_CAJA]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_ARQUEO_CAJA] (
        [IdArqueo] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [IdSucursal] INT NULL,
        [IdUsuarioApertura] INT NOT NULL,
        [UsuarioApertura] NVARCHAR(150) NOT NULL DEFAULT(''),
        [FechaApertura] DATETIME2 NOT NULL DEFAULT(GETDATE()),
        [FechaCierre] DATETIME2 NULL,
        [SaldoInicial] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalEfectivoSistema] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalTransferenciaSistema] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalTarjetaSistema] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalChequeSistema] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalOtrosSistema] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalIngresosManuales] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalEgresosManuales] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [EfectivoContado] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [DiferenciaEfectivo] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [Estado] NVARCHAR(20) NOT NULL DEFAULT('ABIERTA'),
        [Observacion] NVARCHAR(500) NULL,
        [DetalleDenominacionesJson] NVARCHAR(MAX) NULL
    );
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_ARQUEO_MOVIMIENTO]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_ARQUEO_MOVIMIENTO] (
        [IdMovimiento] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [IdArqueo] INT NULL,
        [Fecha] DATETIME2 NOT NULL DEFAULT(GETDATE()),
        [TipoMovimiento] NVARCHAR(30) NOT NULL,
        [FormaPago] NVARCHAR(30) NOT NULL DEFAULT('EFECTIVO'),
        [Monto] DECIMAL(18,2) NOT NULL,
        [Referencia] NVARCHAR(120) NULL,
        [Documento] NVARCHAR(120) NULL,
        [Tercero] NVARCHAR(200) NULL,
        [Observacion] NVARCHAR(300) NULL,
        [IdUsuario] INT NOT NULL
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

    public async Task<ResumenArqueoActivoDto> ObtenerArqueoActivoAsync(int userId)
    {
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await using var conn = await OpenConnectionAsync();

        var arqueo = await conn.QueryFirstOrDefaultAsync<EContaxArqueoCaja>(
            "SELECT TOP 1 * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND Estado = 'ABIERTA' ORDER BY FechaApertura DESC",
            new { actor.IdEmpresa });

        if (arqueo is null)
            return new ResumenArqueoActivoDto();

        var movs = (await conn.QueryAsync<EContaxArqueoMovimiento>(
            """
            SELECT * FROM dbo.ECONTAX_ARQUEO_MOVIMIENTO
            WHERE IdEmpresa = @IdEmpresa AND (IdArqueo = @IdArqueo OR (IdArqueo IS NULL AND Fecha >= @FechaApertura))
            ORDER BY Fecha DESC, IdMovimiento DESC
            """,
            new { actor.IdEmpresa, arqueo.IdArqueo, arqueo.FechaApertura })).ToList();

        var resumen = new ResumenArqueoActivoDto
        {
            Arqueo = arqueo,
            Movimientos = movs
        };

        decimal efectivoEntradas = 0m, efectivoSalidas = 0m;
        decimal ingresosManuales = 0m, egresosManuales = 0m;

        foreach (var m in movs)
        {
            var fp = (m.FormaPago ?? "EFECTIVO").Trim().ToUpperInvariant();
            var esEntrada = m.TipoMovimiento is "COBRO_VENTA" or "INGRESO_CAJA";
            var esSalida = m.TipoMovimiento is "PAGO_COMPRA" or "EGRESO_CAJA";

            if (m.TipoMovimiento == "COBRO_VENTA") resumen.TotalCobrosVentas += m.Monto;
            if (m.TipoMovimiento == "PAGO_COMPRA") resumen.TotalPagosCompras += m.Monto;
            if (m.TipoMovimiento == "INGRESO_CAJA") ingresosManuales += m.Monto;
            if (m.TipoMovimiento == "EGRESO_CAJA") egresosManuales += m.Monto;

            if (esEntrada)
                resumen.TotalesPorFormaPago[fp] = resumen.TotalesPorFormaPago.GetValueOrDefault(fp) + m.Monto;
            else if (esSalida)
                resumen.TotalesPorFormaPago[fp] = resumen.TotalesPorFormaPago.GetValueOrDefault(fp) - m.Monto;

            if (fp == "EFECTIVO")
            {
                if (esEntrada) efectivoEntradas += m.Monto;
                else if (esSalida) efectivoSalidas += m.Monto;
            }
        }

        arqueo.TotalEfectivoSistema = efectivoEntradas - efectivoSalidas;
        arqueo.TotalTransferenciaSistema = resumen.TotalesPorFormaPago.GetValueOrDefault("TRANSFERENCIA");
        arqueo.TotalTarjetaSistema = resumen.TotalesPorFormaPago.GetValueOrDefault("TARJETA_CREDITO") + resumen.TotalesPorFormaPago.GetValueOrDefault("TARJETA_DEBITO");
        arqueo.TotalChequeSistema = resumen.TotalesPorFormaPago.GetValueOrDefault("CHEQUE");
        arqueo.TotalOtrosSistema = resumen.TotalesPorFormaPago.GetValueOrDefault("OTROS");
        arqueo.TotalIngresosManuales = ingresosManuales;
        arqueo.TotalEgresosManuales = egresosManuales;

        resumen.EfectivoEsperadoEnCaja = Math.Round(arqueo.SaldoInicial + efectivoEntradas - efectivoSalidas, 2);
        return resumen;
    }

    public async Task<EContaxArqueoCaja> AbrirCajaAsync(int userId, string nombreUsuario, decimal saldoInicial, string? observacion = null)
    {
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await using var conn = await OpenConnectionAsync();

        var abierta = await conn.QueryFirstOrDefaultAsync<EContaxArqueoCaja>(
            "SELECT TOP 1 * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND Estado = 'ABIERTA'",
            new { actor.IdEmpresa });
        if (abierta is not null)
            throw new InvalidOperationException("Ya existe una caja abierta. Ciérrela antes de abrir una nueva.");

        var id = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO dbo.ECONTAX_ARQUEO_CAJA
                (IdEmpresa, IdSucursal, IdUsuarioApertura, UsuarioApertura, FechaApertura, SaldoInicial, Estado, Observacion)
            OUTPUT INSERTED.IdArqueo
            VALUES
                (@IdEmpresa, @IdSucursal, @UserId, @Usuario, GETDATE(), @SaldoInicial, 'ABIERTA', @Observacion);
            """,
            new
            {
                actor.IdEmpresa,
                actor.IdSucursal,
                UserId = userId,
                Usuario = string.IsNullOrWhiteSpace(nombreUsuario) ? $"Usuario #{userId}" : nombreUsuario.Trim(),
                SaldoInicial = Math.Round(saldoInicial, 2),
                Observacion = observacion?.Trim()
            });

        return (await conn.QuerySingleAsync<EContaxArqueoCaja>(
            "SELECT * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdArqueo = @Id", new { Id = id }));
    }

    public async Task RegistrarMovimientoAsync(
        int userId,
        string tipoMovimiento,
        string formaPago,
        decimal monto,
        string? documento = null,
        string? tercero = null,
        string? referencia = null,
        string? observacion = null)
    {
        if (monto <= 0) return;
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await using var conn = await OpenConnectionAsync();

        var idArqueo = await conn.QueryFirstOrDefaultAsync<int?>(
            "SELECT TOP 1 IdArqueo FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND Estado = 'ABIERTA' ORDER BY FechaApertura DESC",
            new { actor.IdEmpresa });

        await conn.ExecuteAsync(
            """
            INSERT INTO dbo.ECONTAX_ARQUEO_MOVIMIENTO
                (IdEmpresa, IdArqueo, Fecha, TipoMovimiento, FormaPago, Monto, Referencia, Documento, Tercero, Observacion, IdUsuario)
            VALUES
                (@IdEmpresa, @IdArqueo, GETDATE(), @TipoMovimiento, @FormaPago, @Monto, @Referencia, @Documento, @Tercero, @Observacion, @IdUsuario);
            """,
            new
            {
                actor.IdEmpresa,
                IdArqueo = idArqueo,
                TipoMovimiento = tipoMovimiento.Trim().ToUpperInvariant(),
                FormaPago = formaPago.Trim().ToUpperInvariant(),
                Monto = Math.Round(monto, 2),
                Referencia = referencia?.Trim(),
                Documento = documento?.Trim(),
                Tercero = tercero?.Trim(),
                Observacion = observacion?.Trim(),
                IdUsuario = userId
            });
    }

    public async Task<EContaxArqueoCaja> CerrarCajaAsync(
        int userId,
        int idArqueo,
        decimal efectivoContado,
        string? observacion = null,
        string? detalleDenominacionesJson = null)
    {
        var resumen = await ObtenerArqueoActivoAsync(userId);
        if (resumen.Arqueo is null || resumen.Arqueo.IdArqueo != idArqueo)
            throw new InvalidOperationException("No se encontró la caja abierta indicada.");

        var esperado = resumen.EfectivoEsperadoEnCaja;
        var diferencia = Math.Round(efectivoContado - esperado, 2);

        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync(
            """
            UPDATE dbo.ECONTAX_ARQUEO_CAJA
            SET FechaCierre = GETDATE(),
                TotalEfectivoSistema = @TotalEfectivo,
                TotalTransferenciaSistema = @TotalTransferencia,
                TotalTarjetaSistema = @TotalTarjeta,
                TotalChequeSistema = @TotalCheque,
                TotalOtrosSistema = @TotalOtros,
                TotalIngresosManuales = @TotalIngresosManuales,
                TotalEgresosManuales = @TotalEgresosManuales,
                EfectivoContado = @EfectivoContado,
                DiferenciaEfectivo = @Diferencia,
                Estado = 'CERRADA',
                Observacion = @Observacion,
                DetalleDenominacionesJson = @DetalleJson
            WHERE IdArqueo = @IdArqueo;

            UPDATE dbo.ECONTAX_ARQUEO_MOVIMIENTO
            SET IdArqueo = @IdArqueo
            WHERE IdEmpresa = @IdEmpresa AND IdArqueo IS NULL AND Fecha >= @FechaApertura;
            """,
            new
            {
                IdArqueo = idArqueo,
                resumen.Arqueo.IdEmpresa,
                resumen.Arqueo.FechaApertura,
                TotalEfectivo = resumen.Arqueo.TotalEfectivoSistema,
                TotalTransferencia = resumen.Arqueo.TotalTransferenciaSistema,
                TotalTarjeta = resumen.Arqueo.TotalTarjetaSistema,
                TotalCheque = resumen.Arqueo.TotalChequeSistema,
                TotalOtros = resumen.Arqueo.TotalOtrosSistema,
                resumen.Arqueo.TotalIngresosManuales,
                resumen.Arqueo.TotalEgresosManuales,
                EfectivoContado = Math.Round(efectivoContado, 2),
                Diferencia = diferencia,
                Observacion = observacion?.Trim(),
                DetalleJson = detalleDenominacionesJson
            });

        return await conn.QuerySingleAsync<EContaxArqueoCaja>(
            "SELECT * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdArqueo = @Id", new { Id = idArqueo });
    }

    public async Task<List<EContaxArqueoCaja>> ListarHistorialAsync(int userId, int top = 30)
    {
        await EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await using var conn = await OpenConnectionAsync();

        var lista = await conn.QueryAsync<EContaxArqueoCaja>(
            "SELECT TOP (@Top) * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa ORDER BY FechaApertura DESC",
            new { Top = top, actor.IdEmpresa });
        return lista.ToList();
    }
}
