using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Simetric.DTOs;
using Simetric.Models;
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

public sealed record LineaCobroFactura(string FormaPago, decimal Monto, string? Referencia);
public sealed class EContaxArqueoCajaService
{
    private static readonly SemaphoreSlim SchemaGate = new(1, 1);
    private static volatile bool _schemaEnsured;

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly EContaxContabilidadService? _contabilidad;
    private readonly Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider? _auth;

    public EContaxArqueoCajaService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService, EContaxContabilidadService? contabilidad = null,
        Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider? auth = null)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _contabilidad = contabilidad;
        _auth = auth;
    }

    private async Task<EContaxUserContext> ContextoCajaAsync(int userId)
    {
        var actor = await _tenantService.GetContextAsync(userId);
        // El titular fiscal puede ser compartido entre sedes; la localidad de
        // la sesión autenticada determina qué cajón de la empresa se opera.
        if (!_tenantService.EmpresasGestionadasPorPlataforma || _auth is null) return actor;
        var auth = await _auth.GetAuthenticationStateAsync();
        if (auth.User.Identity?.IsAuthenticated != true)
            throw new InvalidOperationException("La sesión de caja no es válida.");
        if (!int.TryParse(auth.User.FindFirst("IdUsuario")?.Value, out var usuario) || usuario != userId ||
            !int.TryParse(auth.User.FindFirst("IdLocalidad")?.Value, out var localidad) || localidad <= 0)
            throw new InvalidOperationException("Selecciona una sucursal válida para operar caja.");

        await using var db = await _dbFactory.CreateDbContextAsync();
        var pertenece = await db.EContaxSucursales.AsNoTracking().AnyAsync(s =>
            s.IdEmpresa == actor.IdEmpresa && s.IdSucursal == localidad && s.Estado);
        if (!pertenece) throw new InvalidOperationException("La sucursal seleccionada no pertenece a tu empresa.");
        return actor with { IdSucursal = localidad };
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
            await conn.ExecuteAsync("""
IF COL_LENGTH('dbo.ECONTAX_ARQUEO_MOVIMIENTO', 'IdFactura') IS NULL
    ALTER TABLE dbo.ECONTAX_ARQUEO_MOVIMIENTO ADD IdFactura INT NULL;
IF COL_LENGTH('dbo.ECONTAX_ARQUEO_MOVIMIENTO', 'IdSucursal') IS NULL
    ALTER TABLE dbo.ECONTAX_ARQUEO_MOVIMIENTO ADD IdSucursal INT NULL;
""");
            _schemaEnsured = true;
        }
        finally
        {
            SchemaGate.Release();
        }
    }

    private sealed class CobroRegistrado
    {
        public int? IdFactura { get; set; }
        public string? Documento { get; set; }
        public string? Tercero { get; set; }
        public decimal Monto { get; set; }
    }

    private const string ConsultaCobros = """
        SELECT IdFactura, Documento, Tercero, SUM(Monto) AS Monto
        FROM dbo.ECONTAX_ARQUEO_MOVIMIENTO
        WHERE IdEmpresa = @IdEmpresa AND TipoMovimiento = 'COBRO_VENTA'
        GROUP BY IdFactura, Documento, Tercero;
        """;

    private static decimal TotalMovimientosFactura(IEnumerable<CobroRegistrado> movimientos, FacturaListDto factura)
        => movimientos.Where(m => m.IdFactura == factura.Codfactura ||
            (m.IdFactura is null &&
             (string.Equals(m.Documento, factura.NumeroCompleto, StringComparison.OrdinalIgnoreCase) ||
              string.Equals(m.Documento, $"FAC-{factura.Codfactura}", StringComparison.OrdinalIgnoreCase) ||
              (!string.IsNullOrWhiteSpace(factura.Numfactura) &&
               string.Equals(m.Documento, factura.Numfactura, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(m.Tercero?.Trim(), factura.Cliente?.Trim(), StringComparison.OrdinalIgnoreCase)))))
            .Sum(m => m.Monto);

    public async Task<Dictionary<int, decimal>> ObtenerCobrosFacturasAsync(int userId, IEnumerable<FacturaListDto> facturas)
    {
        await EnsureSchemaAsync();
        var actor = await ContextoCajaAsync(userId);
        await using var conn = await OpenConnectionAsync();
        var movimientos = (await conn.QueryAsync<CobroRegistrado>(ConsultaCobros, new { actor.IdEmpresa })).ToList();
        return facturas.Where(f => f.IdEmpresa == actor.IdEmpresa || f.IdEmpresa is null)
            .ToDictionary(f => f.Codfactura, f => TotalMovimientosFactura(movimientos, f));
    }

    public async Task RegistrarCobroFacturaAsync(int userId, int idFactura,
        IReadOnlyList<LineaCobroFactura> pagos, string? observacion = null)
    {
        var formas = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "EFECTIVO", "TRANSFERENCIA", "TARJETA_DEBITO", "TARJETA_CREDITO", "CHEQUE", "OTROS" };
        if (observacion?.Length > 300 || pagos.Any(p => p.Referencia?.Length > 120))
            throw new InvalidOperationException("La observación o referencia supera la longitud permitida.");
        if (pagos.Count == 0 || pagos.Any(p => p.Monto <= 0 || p.Monto != Math.Round(p.Monto, 2) || !formas.Contains(p.FormaPago)))
            throw new InvalidOperationException("Selecciona una forma de cobro válida y valores mayores a cero.");

        var monto = pagos.Sum(p => p.Monto);
        await EnsureSchemaAsync();
        var actor = await ContextoCajaAsync(userId);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var resultado = await strategyContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var conn = db.Database.GetDbConnection();
            var sqlTx = tx.GetDbTransaction();
            var bloqueo = await conn.ExecuteScalarAsync<int>("""
                DECLARE @resultado int;
                EXEC @resultado = sys.sp_getapplock @Resource = @Recurso,
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                SELECT @resultado;
                """, new { Recurso = $"CobroFactura:{actor.IdEmpresa}:{idFactura}" }, sqlTx);
            if (bloqueo < 0) throw new InvalidOperationException("La factura está siendo cobrada. Intenta nuevamente.");

            var factura = await db.Facturas.Include(f => f.CodclientesNavigation)
                .FirstOrDefaultAsync(f => f.Codfactura == idFactura && f.Estado != false &&
                    (f.Idempresa == actor.IdEmpresa ||
                     (f.Idempresa == null && f.CodemisorNavigation != null && f.CodemisorNavigation.IdEmpresa == actor.IdEmpresa)) &&
                    (f.CodemisorNavigation == null || f.CodemisorNavigation.EsEmisorSistema != true) &&
                    (f.Notas == null || !f.Notas.Contains("[COMPRA_DOCS:")));
            if (factura is null || factura.Codclientes is not > 0)
                throw new InvalidOperationException("No se encontró una factura válida de tu empresa.");

            if (actor.IdSucursal is not > 0 || (factura.Idsucursal is > 0 && factura.Idsucursal != actor.IdSucursal))
                throw new InvalidOperationException("Selecciona la sucursal de la factura para registrar su cobro.");

            var cliente = factura.CodclientesNavigation;
            var nombre = !string.IsNullOrWhiteSpace(cliente?.Nombrerazonsocial)
                ? cliente.Nombrerazonsocial : $"{cliente?.Nombres} {cliente?.Apellidos}".Trim();
            var dto = new FacturaListDto
            {
                Codfactura = factura.Codfactura, Numfactura = factura.Numfactura,
                Serie = factura.Serie, Cliente = nombre
            };
            var abonado = await db.Abonos.Where(a => a.codFactura == idFactura && a.estado == true)
                .SumAsync(a => (decimal?)a.abono) ?? 0m;
            var notas = await db.NotaCreditos.Where(n => n.IdDocModificado == idFactura &&
                    n.Estado == true && n.Autorizado == DocumentoAutorizacionHelper.EstadoAutorizado)
                .SumAsync(n => (decimal?)n.ValorTotal) ?? 0m;
            var movimientos = await conn.QueryAsync<CobroRegistrado>(ConsultaCobros, new { actor.IdEmpresa }, sqlTx);
            var registradoCaja = TotalMovimientosFactura(movimientos, dto);
            if (registradoCaja > abonado)
                throw new InvalidOperationException("Esta factura tiene cobros anteriores en caja sin abono asociado. Revisa esos movimientos antes de volver a cobrarla.");

            var saldo = Math.Max(0m, (factura.Valortotal ?? 0m) - abonado - notas);
            if (saldo <= 0 || monto > saldo)
                throw new InvalidOperationException("El valor supera el saldo pendiente actualizado de la factura. Actualiza el listado.");

            var idArqueo = await conn.QueryFirstOrDefaultAsync<int?>("""
                SELECT TOP 1 IdArqueo FROM dbo.ECONTAX_ARQUEO_CAJA WITH (UPDLOCK, HOLDLOCK)
                WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND Estado = 'ABIERTA'
                ORDER BY FechaApertura DESC
                """, new { actor.IdEmpresa, actor.IdSucursal }, sqlTx);
            if (idArqueo is null)
                throw new InvalidOperationException("Abre la caja de esta sucursal antes de registrar el cobro.");

            var ahora = DateTime.Now;
            var observacionCobro = string.IsNullOrWhiteSpace(observacion) ? "Cobro de factura" : observacion.Trim();
            var maestro = new AbonoMultiple
            {
                idCliente = factura.Codclientes, valor = monto, fechaPago = ahora, fechaTrs = ahora,
                observacion = observacionCobro, estado = true, saldoUtilizado = monto, saldo = 0m
            };
            db.AbonoMultiples.Add(maestro);
            await db.SaveChangesAsync();
            foreach (var pago in pagos)
            {
                db.Abonos.Add(new Abonos
                {
                    codFactura = idFactura, idCliente = factura.Codclientes, idAbonoMultiple = maestro.sec,
                    abono = pago.Monto, fechaPago = ahora, fechaTrs = ahora, estado = true,
                    observacion = observacionCobro, idUsuario = userId, numDocumento = pago.Referencia
                });
                await conn.ExecuteAsync("""
                    INSERT INTO dbo.ECONTAX_ARQUEO_MOVIMIENTO
                        (IdEmpresa, IdSucursal, IdArqueo, IdFactura, Fecha, TipoMovimiento, FormaPago, Monto, Referencia, Documento, Tercero, Observacion, IdUsuario)
                    VALUES (@IdEmpresa, @IdSucursal, @IdArqueo, @IdFactura, GETDATE(), 'COBRO_VENTA', @FormaPago, @Monto, @Referencia, @Documento, @Tercero, @Observacion, @UserId)
                    """, new
                    {
                        actor.IdEmpresa, actor.IdSucursal, IdArqueo = idArqueo, IdFactura = idFactura, FormaPago = pago.FormaPago.ToUpperInvariant(),
                        pago.Monto, Referencia = pago.Referencia?.Trim(), Documento = dto.NumeroCompleto,
                        Tercero = nombre, Observacion = observacionCobro, UserId = userId
                    }, sqlTx);
            }
            factura.Estadopago = monto == saldo ? "PAGADA" : "PENDIENTE";
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (sec: maestro.sec, Numeroidentificacion: cliente?.Numeroidentificacion, nombre: nombre);
        });

        // Mantiene la generación del asiento del flujo de abonos previo, sin revertir un cobro ya confirmado.
        if (_contabilidad is not null)
        {
            try
            {
                await _contabilidad.RegistrarAsientoCobroAsync(userId, resultado.sec, $"ABONO-{resultado.sec}",
                    DateTime.Today, monto, identificacionCliente: resultado.Numeroidentificacion, nombreCliente: resultado.nombre);
            }
            catch { /* El módulo contable gestiona los asientos pendientes por separado. */ }
        }
    }

    public async Task<ResumenArqueoActivoDto> ObtenerArqueoActivoAsync(int userId)
    {
        await EnsureSchemaAsync();
        var actor = await ContextoCajaAsync(userId);
        await using var conn = await OpenConnectionAsync();

        var arqueo = await conn.QueryFirstOrDefaultAsync<EContaxArqueoCaja>(
            "SELECT TOP 1 * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND Estado = 'ABIERTA' ORDER BY FechaApertura DESC",
            new { actor.IdEmpresa, actor.IdSucursal });

        if (arqueo is null)
            return new ResumenArqueoActivoDto();

        var movs = (await conn.QueryAsync<EContaxArqueoMovimiento>(
            """
            SELECT * FROM dbo.ECONTAX_ARQUEO_MOVIMIENTO
            WHERE IdEmpresa = @IdEmpresa AND (IdArqueo = @IdArqueo OR (IdArqueo IS NULL AND IdSucursal = @IdSucursal AND Fecha >= @FechaApertura))
            ORDER BY Fecha DESC, IdMovimiento DESC
            """,
            new { actor.IdEmpresa, actor.IdSucursal, arqueo.IdArqueo, arqueo.FechaApertura })).ToList();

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
        var actor = await ContextoCajaAsync(userId);
        if (actor.IdSucursal is not > 0) throw new InvalidOperationException("Selecciona una sucursal para abrir caja.");
        await using var conn = await OpenConnectionAsync();

        var abierta = await conn.QueryFirstOrDefaultAsync<EContaxArqueoCaja>(
            "SELECT TOP 1 * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND Estado = 'ABIERTA'",
            new { actor.IdEmpresa, actor.IdSucursal });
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
        var actor = await ContextoCajaAsync(userId);
        await using var conn = await OpenConnectionAsync();

        var idArqueo = await conn.QueryFirstOrDefaultAsync<int?>(
            "SELECT TOP 1 IdArqueo FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND Estado = 'ABIERTA' ORDER BY FechaApertura DESC",
            new { actor.IdEmpresa, actor.IdSucursal });

        await conn.ExecuteAsync(
            """
            INSERT INTO dbo.ECONTAX_ARQUEO_MOVIMIENTO
                (IdEmpresa, IdSucursal, IdArqueo, Fecha, TipoMovimiento, FormaPago, Monto, Referencia, Documento, Tercero, Observacion, IdUsuario)
            VALUES
                (@IdEmpresa, @IdSucursal, @IdArqueo, GETDATE(), @TipoMovimiento, @FormaPago, @Monto, @Referencia, @Documento, @Tercero, @Observacion, @IdUsuario);
            """,
            new
            {
                actor.IdEmpresa,
                actor.IdSucursal,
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
            WHERE IdArqueo = @IdArqueo AND IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND Estado = 'ABIERTA';
            UPDATE dbo.ECONTAX_ARQUEO_MOVIMIENTO SET IdArqueo = @IdArqueo
            WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal AND IdArqueo IS NULL AND Fecha >= @FechaApertura;


            """,
            new
            {
                IdArqueo = idArqueo,
                resumen.Arqueo.IdEmpresa,
                resumen.Arqueo.IdSucursal,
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
        var actor = await ContextoCajaAsync(userId);
        await using var conn = await OpenConnectionAsync();

        var lista = await conn.QueryAsync<EContaxArqueoCaja>(
            "SELECT TOP (@Top) * FROM dbo.ECONTAX_ARQUEO_CAJA WHERE IdEmpresa = @IdEmpresa AND IdSucursal = @IdSucursal ORDER BY FechaApertura DESC",
            new { Top = top, actor.IdEmpresa, actor.IdSucursal });
        return lista.ToList();
    }
}
