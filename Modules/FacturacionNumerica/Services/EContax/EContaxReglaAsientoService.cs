using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed class EContaxReglaAsientoService
{
    private static readonly SemaphoreSlim SchemaGate = new(1, 1);
    private static volatile bool _schemaEnsured;

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly EContaxErpSchemaService _erpSchema;

    public EContaxReglaAsientoService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService,
        EContaxErpSchemaService erpSchema)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _erpSchema = erpSchema;
    }

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var connStr = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión para reglas contables.");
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
            await _erpSchema.EnsureSchemaAsync();
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteAsync("""
IF OBJECT_ID(N'[dbo].[ECONTAX_REGLA_ASIENTO]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_REGLA_ASIENTO] (
        [IdRegla] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [CodigoEvento] NVARCHAR(50) NOT NULL,
        [NombreEvento] NVARCHAR(150) NOT NULL,
        [Modulo] NVARCHAR(40) NOT NULL,
        [Descripcion] NVARCHAR(300) NOT NULL,
        [GenerarAutomaticamente] BIT NOT NULL DEFAULT(1),
        [TipoAsiento] NVARCHAR(25) NOT NULL DEFAULT('DIARIO'),
        [EstadoInicial] NVARCHAR(20) NOT NULL DEFAULT('CONTABILIZADO'),
        [EtiquetaDebito] NVARCHAR(100) NOT NULL,
        [CuentaDebitoCodigo] NVARCHAR(40) NOT NULL,
        [EtiquetaCredito] NVARCHAR(100) NOT NULL,
        [CuentaCreditoCodigo] NVARCHAR(40) NOT NULL,
        [CuentaCreditoServiciosCodigo] NVARCHAR(40) NULL,
        [EtiquetaImpuesto] NVARCHAR(100) NULL,
        [CuentaImpuestoCodigo] NVARCHAR(40) NULL,
        [PlantillaGlosa] NVARCHAR(250) NOT NULL,
        [FechaActualizacion] DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME()),
        CONSTRAINT [UX_ECONTAX_REGLA_ASIENTO_EMP_EVT] UNIQUE ([IdEmpresa], [CodigoEvento])
    );
END;

IF COL_LENGTH(N'dbo.ECONTAX_REGLA_ASIENTO', N'CuentaCreditoServiciosCodigo') IS NULL
BEGIN
    ALTER TABLE [dbo].[ECONTAX_REGLA_ASIENTO] ADD [CuentaCreditoServiciosCodigo] NVARCHAR(40) NULL;
END;
""");
            await conn.ExecuteAsync("""
UPDATE [dbo].[ECONTAX_REGLA_ASIENTO]
SET [CuentaCreditoServiciosCodigo] = '4.1.2.6',
    [EtiquetaCredito] = 'Cuenta Crédito (Venta de Bienes)'
WHERE [CodigoEvento] IN ('FACTURA_VENTA_CONTADO', 'FACTURA_VENTA_CREDITO')
  AND ([CuentaCreditoServiciosCodigo] IS NULL OR LTRIM(RTRIM([CuentaCreditoServiciosCodigo])) = '');

DELETE FROM [dbo].[ECONTAX_REGLA_ASIENTO]
WHERE [CodigoEvento] IN ('FACTURA_VENTA_SERVICIO_CONTADO', 'FACTURA_VENTA_SERVICIO_CREDITO');
""");
            _schemaEnsured = true;
        }
        finally
        {
            SchemaGate.Release();
        }
    }

    public static List<EContaxReglaAsiento> ObtenerReglasDefault(int idEmpresa) =>
    [
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "FACTURA_VENTA_CONTADO",
            NombreEvento = "Factura de Venta (Contado)",
            Modulo = "FACTURACION",
            Descripcion = "Asiento generado al emitir una factura al contado. Si el ítem no tiene cuenta propia, aplica la cuenta de Bienes o de Servicios según corresponda.",
            GenerarAutomaticamente = true,
            TipoAsiento = "INGRESO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Caja / Cobro)",
            CuentaDebitoCodigo = "1.1.1.1.1",
            EtiquetaCredito = "Cuenta Crédito (Venta de Bienes)",
            CuentaCreditoCodigo = "4.1.1",
            CuentaCreditoServiciosCodigo = "4.1.2.6",
            EtiquetaImpuesto = "Cuenta Crédito (IVA en Ventas)",
            CuentaImpuestoCodigo = "2.1.7.4.1",
            PlantillaGlosa = "Factura de venta {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "FACTURA_VENTA_CREDITO",
            NombreEvento = "Factura de Venta (Crédito)",
            Modulo = "FACTURACION",
            Descripcion = "Asiento generado al emitir una factura a crédito. Si el ítem/cliente no tiene cuenta propia, aplica la cuenta de Bienes o de Servicios según corresponda.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Clientes CxC)",
            CuentaDebitoCodigo = "1.1.2.5.1",
            EtiquetaCredito = "Cuenta Crédito (Venta de Bienes)",
            CuentaCreditoCodigo = "4.1.1",
            CuentaCreditoServiciosCodigo = "4.1.2.6",
            EtiquetaImpuesto = "Cuenta Crédito (IVA en Ventas)",
            CuentaImpuestoCodigo = "2.1.7.4.1",
            PlantillaGlosa = "Factura de venta a crédito {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "MERMA_INVENTARIO",
            NombreEvento = "Merma / Baja de Inventario",
            Modulo = "INVENTARIOS",
            Descripcion = "Asiento para mermas generales de inventario (se usa si no se indica una cuenta en la operación).",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Gasto por Mermas)",
            CuentaDebitoCodigo = "5.2.1.2.73",
            EtiquetaCredito = "Cuenta Crédito (Inventario de Mercadería)",
            CuentaCreditoCodigo = "1.1.3.6",
            EtiquetaImpuesto = null,
            CuentaImpuestoCodigo = null,
            PlantillaGlosa = "Merma de inventario {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "NOTA_CREDITO",
            NombreEvento = "Nota de Crédito en Ventas",
            Modulo = "NOTA_CREDITO",
            Descripcion = "Reversa el ingreso, el IVA y abona la cuenta por cobrar del cliente.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Devoluciones / Descuentos)",
            CuentaDebitoCodigo = "4.1.12",
            EtiquetaCredito = "Cuenta Crédito (Clientes CxC)",
            CuentaCreditoCodigo = "1.1.2.5.1",
            EtiquetaImpuesto = "Cuenta Débito (IVA en Ventas)",
            CuentaImpuestoCodigo = "2.1.7.4.1",
            PlantillaGlosa = "Nota de Crédito {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "NOTA_DEBITO",
            NombreEvento = "Nota de Débito en Ventas",
            Modulo = "NOTA_DEBITO",
            Descripcion = "Incrementa la cuenta por cobrar del cliente y registra el ingreso adicional.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Clientes CxC)",
            CuentaDebitoCodigo = "1.1.2.5.1",
            EtiquetaCredito = "Cuenta Crédito (Otros Ingresos / Ventas)",
            CuentaCreditoCodigo = "4.1.1",
            EtiquetaImpuesto = "Cuenta Crédito (IVA en Ventas)",
            CuentaImpuestoCodigo = "2.1.7.4.1",
            PlantillaGlosa = "Nota de Débito {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "COMPRA_GASTO",
            NombreEvento = "Factura de Compra (Gasto)",
            Modulo = "COMPRAS",
            Descripcion = "Registra el gasto, el crédito tributario IVA y la cuenta por pagar al proveedor.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Gasto / Compra)",
            CuentaDebitoCodigo = "5.2.1.2.73",
            EtiquetaCredito = "Cuenta Crédito (Proveedores CxP)",
            CuentaCreditoCodigo = "2.1.3.1.1",
            EtiquetaImpuesto = "Cuenta Débito (IVA en Compras)",
            CuentaImpuestoCodigo = "1.1.5.1.1",
            PlantillaGlosa = "Compra {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "COMPRA_INVENTARIO",
            NombreEvento = "Factura de Compra (Inventario)",
            Modulo = "COMPRAS",
            Descripcion = "Registra el ingreso a inventario de mercadería, IVA y cuenta por pagar.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Inventario Mercadería)",
            CuentaDebitoCodigo = "1.1.3.6",
            EtiquetaCredito = "Cuenta Crédito (Proveedores CxP)",
            CuentaCreditoCodigo = "2.1.3.1.1",
            EtiquetaImpuesto = "Cuenta Débito (IVA en Compras)",
            CuentaImpuestoCodigo = "1.1.5.1.1",
            PlantillaGlosa = "Compra inventario {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "LIQUIDACION_COMPRA",
            NombreEvento = "Liquidación de Compra",
            Modulo = "LIQUIDACION_COMPRA",
            Descripcion = "Asiento generado al emitir una liquidación de compra de bienes o servicios.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Gasto / Compra)",
            CuentaDebitoCodigo = "5.2.1.2.73",
            EtiquetaCredito = "Cuenta Crédito (Proveedores CxP)",
            CuentaCreditoCodigo = "2.1.3.1.1",
            EtiquetaImpuesto = "Cuenta Débito (IVA en Compras)",
            CuentaImpuestoCodigo = "1.1.5.1.1",
            PlantillaGlosa = "Liquidación de compra {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "RETENCION_COMPRA",
            NombreEvento = "Comprobante de Retención",
            Modulo = "RETENCION",
            Descripcion = "Disminuye CxP del proveedor y registra obligaciones por retención de Renta e IVA.",
            GenerarAutomaticamente = true,
            TipoAsiento = "DIARIO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Proveedores CxP)",
            CuentaDebitoCodigo = "2.1.3.1.1",
            EtiquetaCredito = "Cuenta Crédito (Ret. Fuente Renta por Pagar)",
            CuentaCreditoCodigo = "2.1.7.2",
            EtiquetaImpuesto = "Cuenta Crédito (Ret. IVA por Pagar)",
            CuentaImpuestoCodigo = "2.1.7.3",
            PlantillaGlosa = "Comprobante de Retención {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "COBRO_CXC",
            NombreEvento = "Cobro / Abono de Clientes (CxC)",
            Modulo = "COBRO",
            Descripcion = "Registra el ingreso de dinero y rebaja la cuenta por cobrar del cliente.",
            GenerarAutomaticamente = true,
            TipoAsiento = "INGRESO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Caja / Banco Ingreso)",
            CuentaDebitoCodigo = "1.1.1.1.1",
            EtiquetaCredito = "Cuenta Crédito (Clientes CxC)",
            CuentaCreditoCodigo = "1.1.2.5.1",
            EtiquetaImpuesto = null,
            CuentaImpuestoCodigo = null,
            PlantillaGlosa = "Cobro / Abono {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "PAGO_CXP",
            NombreEvento = "Pago a Proveedores (CxP)",
            Modulo = "PAGO",
            Descripcion = "Cancela la cuenta por pagar del proveedor contra la salida de banco o caja.",
            GenerarAutomaticamente = true,
            TipoAsiento = "EGRESO",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Proveedores CxP)",
            CuentaDebitoCodigo = "2.1.3.1.1",
            EtiquetaCredito = "Cuenta Crédito (Bancos / Caja Salida)",
            CuentaCreditoCodigo = "1.1.1.3.1",
            EtiquetaImpuesto = null,
            CuentaImpuestoCodigo = null,
            PlantillaGlosa = "Pago a proveedor {Referencia} - {Tercero}"
        },
        new()
        {
            IdEmpresa = idEmpresa,
            CodigoEvento = "NOMINA",
            NombreEvento = "Rol de Pagos de Nómina",
            Modulo = "NOMINA",
            Descripcion = "Registra gasto de sueldos, beneficios sociales, aportes IESS y sueldos por pagar.",
            GenerarAutomaticamente = true,
            TipoAsiento = "NOMINA",
            EstadoInicial = "CONTABILIZADO",
            EtiquetaDebito = "Cuenta Débito (Gasto Sueldos y Salarios)",
            CuentaDebitoCodigo = "5.2.1.2.1",
            EtiquetaCredito = "Cuenta Crédito (Sueldos por Pagar)",
            CuentaCreditoCodigo = "2.1.7.7.1",
            EtiquetaImpuesto = "Cuenta Crédito (Aportes IESS por Pagar)",
            CuentaImpuestoCodigo = "2.1.7.1",
            PlantillaGlosa = "Rol de pagos nómina {Referencia}"
        }
    ];

    public async Task EnsureSeedEmpresaAsync(int idEmpresa)
    {
        await EnsureSchemaAsync();
        await using var conn = await OpenConnectionAsync();
        var existentes = (await conn.QueryAsync<string>(
            "SELECT CodigoEvento FROM dbo.ECONTAX_REGLA_ASIENTO WHERE IdEmpresa = @IdEmpresa",
            new { IdEmpresa = idEmpresa })).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var defaults = ObtenerReglasDefault(idEmpresa)
            .Where(r => !existentes.Contains(r.CodigoEvento))
            .ToList();

        if (defaults.Count == 0) return;

        await conn.ExecuteAsync("""
            INSERT INTO dbo.ECONTAX_REGLA_ASIENTO
                (IdEmpresa, CodigoEvento, NombreEvento, Modulo, Descripcion, GenerarAutomaticamente,
                 TipoAsiento, EstadoInicial, EtiquetaDebito, CuentaDebitoCodigo, EtiquetaCredito,
                 CuentaCreditoCodigo, CuentaCreditoServiciosCodigo, EtiquetaImpuesto, CuentaImpuestoCodigo, PlantillaGlosa)
            VALUES
                (@IdEmpresa, @CodigoEvento, @NombreEvento, @Modulo, @Descripcion, @GenerarAutomaticamente,
                 @TipoAsiento, @EstadoInicial, @EtiquetaDebito, @CuentaDebitoCodigo, @EtiquetaCredito,
                 @CuentaCreditoCodigo, @CuentaCreditoServiciosCodigo, @EtiquetaImpuesto, @CuentaImpuestoCodigo, @PlantillaGlosa)
            """, defaults);
    }

    public async Task<List<EContaxReglaAsiento>> ListarReglasAsync(int userId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await EnsureSeedEmpresaAsync(actor.IdEmpresa);

        await using var conn = await OpenConnectionAsync();
        var lista = await conn.QueryAsync<EContaxReglaAsiento>(
            "SELECT * FROM dbo.ECONTAX_REGLA_ASIENTO WHERE IdEmpresa = @IdEmpresa ORDER BY IdRegla",
            new { actor.IdEmpresa });
        return lista.ToList();
    }

    public async Task<EContaxReglaAsiento?> ObtenerReglaEmpresaAsync(int idEmpresa, string codigoEvento)
    {
        await EnsureSeedEmpresaAsync(idEmpresa);
        await using var conn = await OpenConnectionAsync();
        return await conn.QueryFirstOrDefaultAsync<EContaxReglaAsiento>(
            "SELECT * FROM dbo.ECONTAX_REGLA_ASIENTO WHERE IdEmpresa = @IdEmpresa AND CodigoEvento = @CodigoEvento",
            new { IdEmpresa = idEmpresa, CodigoEvento = codigoEvento });
    }

    public async Task GuardarReglaAsync(int userId, EContaxReglaAsiento regla)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await EnsureSeedEmpresaAsync(actor.IdEmpresa);

        if (string.IsNullOrWhiteSpace(regla.CuentaDebitoCodigo) || string.IsNullOrWhiteSpace(regla.CuentaCreditoCodigo))
            throw new InvalidOperationException("Las cuentas contables de Débito y Crédito son obligatorias.");

        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync("""
            UPDATE dbo.ECONTAX_REGLA_ASIENTO SET
                GenerarAutomaticamente = @GenerarAutomaticamente,
                TipoAsiento = @TipoAsiento,
                EstadoInicial = @EstadoInicial,
                CuentaDebitoCodigo = @CuentaDebitoCodigo,
                CuentaCreditoCodigo = @CuentaCreditoCodigo,
                CuentaCreditoServiciosCodigo = @CuentaCreditoServiciosCodigo,
                CuentaImpuestoCodigo = @CuentaImpuestoCodigo,
                PlantillaGlosa = @PlantillaGlosa,
                FechaActualizacion = SYSUTCDATETIME()
            WHERE IdRegla = @IdRegla AND IdEmpresa = @IdEmpresa
            """, new
        {
            regla.GenerarAutomaticamente,
            TipoAsiento = string.IsNullOrWhiteSpace(regla.TipoAsiento) ? "DIARIO" : regla.TipoAsiento.Trim().ToUpperInvariant(),
            EstadoInicial = string.Equals(regla.EstadoInicial, "BORRADOR", StringComparison.OrdinalIgnoreCase) ? "BORRADOR" : "CONTABILIZADO",
            CuentaDebitoCodigo = regla.CuentaDebitoCodigo.Trim(),
            CuentaCreditoCodigo = regla.CuentaCreditoCodigo.Trim(),
            CuentaCreditoServiciosCodigo = string.IsNullOrWhiteSpace(regla.CuentaCreditoServiciosCodigo) ? null : regla.CuentaCreditoServiciosCodigo.Trim(),
            CuentaImpuestoCodigo = string.IsNullOrWhiteSpace(regla.CuentaImpuestoCodigo) ? null : regla.CuentaImpuestoCodigo.Trim(),
            PlantillaGlosa = string.IsNullOrWhiteSpace(regla.PlantillaGlosa) ? regla.NombreEvento + " {Referencia}" : regla.PlantillaGlosa.Trim(),
            regla.IdRegla,
            actor.IdEmpresa
        });
    }

    public async Task RestablecerDefaultAsync(int userId, string? codigoEvento = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await EnsureSeedEmpresaAsync(actor.IdEmpresa);

        var defaults = ObtenerReglasDefault(actor.IdEmpresa);
        if (!string.IsNullOrWhiteSpace(codigoEvento))
            defaults = defaults.Where(x => string.Equals(x.CodigoEvento, codigoEvento, StringComparison.OrdinalIgnoreCase)).ToList();

        await using var conn = await OpenConnectionAsync();
        foreach (var d in defaults)
        {
            await conn.ExecuteAsync("""
                UPDATE dbo.ECONTAX_REGLA_ASIENTO SET
                    GenerarAutomaticamente = @GenerarAutomaticamente,
                    TipoAsiento = @TipoAsiento,
                    EstadoInicial = @EstadoInicial,
                    CuentaDebitoCodigo = @CuentaDebitoCodigo,
                    CuentaCreditoCodigo = @CuentaCreditoCodigo,
                    CuentaCreditoServiciosCodigo = @CuentaCreditoServiciosCodigo,
                    CuentaImpuestoCodigo = @CuentaImpuestoCodigo,
                    PlantillaGlosa = @PlantillaGlosa,
                    FechaActualizacion = SYSUTCDATETIME()
                WHERE IdEmpresa = @IdEmpresa AND CodigoEvento = @CodigoEvento
                """, d);
        }
    }

    public static string FormatearGlosa(string plantilla, string referencia, string? tercero)
    {
        return (plantilla ?? string.Empty)
            .Replace("{Referencia}", referencia ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{Tercero}", string.IsNullOrWhiteSpace(tercero) ? "General" : tercero.Trim(), StringComparison.OrdinalIgnoreCase)
            .Trim();
    }
}
