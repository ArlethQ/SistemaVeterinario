using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Simetric.Data;

namespace HosvetKardex.Web.Services;

// El registro y la aplicación se escriben en la misma transacción que el beneficio.
internal sealed record PagomediosControlDatos(
    Guid CompraId, string Tipo, int? IdEmpresa, string Modo, decimal Monto,
    string Descripcion, string ValorPersonalizado);

internal static class PagomediosControl
{
    internal const string DisponibleSql = """
        SELECT CASE WHEN OBJECT_ID(N'dbo.VT_PAGOMEDIOS_CONTROL', N'U') IS NOT NULL THEN 1 ELSE 0 END;
        """;

    internal const string ExigirSql = """
        SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF;
        IF OBJECT_ID(N'dbo.VT_PAGOMEDIOS_CONTROL', N'U') IS NULL
            THROW 51060, 'Falta aplicar la migracion VT_PAGOMEDIOS_CONTROL antes de usar Deuna.', 1;
        """;

    // HOLDLOCK protege también el intervalo cuando aún no existe la compra.
    internal const string PrepararSql = """
        INSERT dbo.VT_PAGOMEDIOS_CONTROL
            (Tipo, CompraId, IdEmpresa, Modo, Monto, Descripcion, ValorPersonalizado, Estado)
        SELECT @Tipo, @CompraId, @IdEmpresa, @Modo, @Monto, @Descripcion, @ValorPersonalizado, 'Pendiente'
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.VT_PAGOMEDIOS_CONTROL WITH (UPDLOCK, HOLDLOCK)
            WHERE Tipo=@Tipo AND CompraId=@CompraId
        );
        IF NOT EXISTS (
            SELECT 1 FROM dbo.VT_PAGOMEDIOS_CONTROL
            WHERE Tipo=@Tipo AND CompraId=@CompraId AND Modo=@Modo AND Monto=@Monto
              AND (IdEmpresa=@IdEmpresa OR (IdEmpresa IS NULL AND @IdEmpresa IS NULL))
              AND Descripcion=@Descripcion AND ValorPersonalizado=@ValorPersonalizado
        ) THROW 51061, 'Los datos de control de Pagomedios no coinciden.', 1;
        """;

    // Se ejecuta SOLO dentro de una transacción con la actualización de la compra.
    // PrepararSql permite incorporar solicitudes antiguas al confirmarlas, sin inventar UUID.
    internal const string AplicarSql = PrepararSql + "\n" + """
        
        IF @Uuid IS NULL THROW 51062, 'Falta UUID confirmado de Pagomedios.', 1;
        IF EXISTS (SELECT 1 FROM dbo.VT_PAGOMEDIOS_CONTROL
                   WHERE Tipo=@Tipo AND CompraId=@CompraId AND Estado='Aplicado' AND UuidPagomedios<>@Uuid)
            THROW 51063, 'El UUID del pago no coincide con el aplicado.', 1;
        DECLARE @ControlAplicado bit=0;
        UPDATE dbo.VT_PAGOMEDIOS_CONTROL
           SET UuidPagomedios=@Uuid, Referencia=@Referencia, Estado='Aplicado', AplicadoUtc=SYSUTCDATETIME()
         WHERE Tipo=@Tipo AND CompraId=@CompraId AND Estado='Pendiente';
        IF @@ROWCOUNT=1 SET @ControlAplicado=1;
        """;

    internal static async Task PrepararAsync(AppDbContext db, PagomediosControlDatos datos, CancellationToken ct = default)
    {
        var tx = db.Database.CurrentTransaction ?? throw new InvalidOperationException("Se requiere una transacción.");
        var disponible = await db.Database.GetDbConnection().QuerySingleAsync<int>(new CommandDefinition(
            DisponibleSql, transaction: tx.GetDbTransaction(), cancellationToken: ct));
        if (disponible != 1)
            throw new InvalidOperationException("Falta configurar la tabla de control de Pagomedios. Contacta a administración.");
        await db.Database.GetDbConnection().ExecuteAsync(new CommandDefinition(
            ExigirSql + "\n" + PrepararSql, datos, tx.GetDbTransaction(), cancellationToken: ct));
    }

    internal static async Task<bool> AplicarAsync(AppDbContext db, PagomediosControlDatos datos,
        Guid uuid, string? referencia, CancellationToken ct = default)
    {
        var tx = db.Database.CurrentTransaction ?? throw new InvalidOperationException("Se requiere una transacción.");
        var args = new DynamicParameters(datos);
        args.Add("Uuid", uuid);
        args.Add("Referencia", referencia is { Length: > 150 } ? referencia[..150] : referencia);
        return await db.Database.GetDbConnection().QuerySingleAsync<bool>(new CommandDefinition(
            ExigirSql + "\n" + AplicarSql + "\nSELECT @ControlAplicado;", args, tx.GetDbTransaction(), cancellationToken: ct));
    }
}
