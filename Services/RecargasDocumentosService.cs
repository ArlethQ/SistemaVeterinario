using System.Data;
using System.Text.Json;
using HosvetKardex.Web.Data;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.DTOs;
using Simetric.Models.EContax;

namespace HosvetKardex.Web.Services;

public sealed class RecargasDocumentosService(IDbContextFactory<AppDbContext> dbFactory, NumericaBackOfficeService backOffice)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static async Task<(int Empresa, int Titular)> ResolverCuentaEmpresaAsync(
        AppDbContext context, ISqlDataService datos, SessionStateService sesion)
    {
        if (!sesion.IsAuthenticated || sesion.Localidad <= 0) return (0, 0);

        var empresa = await datos.ExecuteScalarAsync<int>("""
            SELECT u.idEmpresa FROM dbo.vt_usuarioContexto u
            JOIN dbo.vt_localidades l ON l.idEmpresa = u.idEmpresa AND l.loc_id = @Localidad
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND ISNULL(l.loc_estado, 'A') = 'A'
              AND
            """ + " " + AuthService.AlcanceLocalidadUsuario,
            new { Usuario = sesion.IdUser, Localidad = sesion.Localidad });
        if (empresa <= 0) return (0, 0);

        var titular = await context.EContaxEmpresas.Where(e => e.IdEmpresa == empresa && e.Estado)
            .Select(e => e.IdTitular).FirstOrDefaultAsync();
        return (empresa, titular ?? 0);
    }

    internal static List<CompraDocumentosHistorialItem> LeerHistorial(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<CompraDocumentosHistorialItem>>(json, JsonOptions) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static void GuardarHistorial(CuentaDocumentosEmpresa cuenta, List<CompraDocumentosHistorialItem> historial) =>
        cuenta.HistorialComprasDocumentosJson = JsonSerializer.Serialize(historial, JsonOptions);

    internal static CompraDocumentosHistorialItem? ObtenerPlanVigente(IEnumerable<CompraDocumentosHistorialItem> historial, DateTime fecha) =>
        historial.Where(c => c.SaldoAplicado && c.EsIlimitado && (c.EsPermanente || c.VigenciaHasta > fecha))
            .OrderByDescending(c => c.EsPermanente).ThenByDescending(c => c.VigenciaHasta).FirstOrDefault();

    internal static void Acreditar(CuentaDocumentosEmpresa cuenta, CompraDocumentosHistorialItem compra, DateTime fecha)
    {
        if (compra.IdEmpresa != cuenta.IdEmpresa)
            throw new InvalidOperationException("La compra corresponde a otra empresa.");
        if (compra.SaldoAplicado) return;

        if (compra.EsIlimitado)
        {
            var vigente = ObtenerPlanVigente(LeerHistorial(cuenta.HistorialComprasDocumentosJson), fecha);
            compra.EsPermanente = vigente?.EsPermanente == true;
            compra.VigenciaHasta = compra.EsPermanente ? null : (vigente?.VigenciaHasta ?? fecha).AddYears(1);
        }
        else
            cuenta.SaldoDocumentos = checked(cuenta.SaldoDocumentos + compra.Documentos);

        compra.Estado = "Aprobado";
        compra.SaldoAplicado = true;
        cuenta.FechaUltimaRecargaDocumentos = fecha;
    }

    internal async Task ConciliarTransferenciasAsync(int idEmpresa, string? historial, CancellationToken cancellationToken)
    {
        foreach (var compra in LeerHistorial(historial).Where(c =>
            c.IdEmpresa == idEmpresa && c.FormaPago == "Transferencia" && !c.SaldoAplicado &&
            c.Estado == "Pendiente" && c.MontoTotal > 0 && (c.EsIlimitado || c.Documentos > 0)))
        {
            var estado = await backOffice.ObtenerEstadoTransferenciaAsync(compra.Id, compra.MontoTotal, cancellationToken);
            if (estado is null) continue;

            await ActualizarCuentaAsync(idEmpresa, (_, cuenta) =>
            {
                var items = LeerHistorial(cuenta.HistorialComprasDocumentosJson);
                var actual = items.SingleOrDefault(c => c.Id == compra.Id && c.IdEmpresa == idEmpresa &&
                    c.FormaPago == "Transferencia" && c.Estado == "Pendiente" && !c.SaldoAplicado && c.MontoTotal == compra.MontoTotal);
                if (actual is null) return Task.FromResult(false);

                if (estado == "Aprobado") Acreditar(cuenta, actual, DateTime.Now);
                else actual.Estado = estado;
                GuardarHistorial(cuenta, items);
                return Task.FromResult(true);
            }, cancellationToken);
        }
    }

    internal async Task<T> ActualizarCuentaAsync<T>(int idEmpresa, Func<AppDbContext, CuentaDocumentosEmpresa, Task<T>> actualizar,
        CancellationToken cancellationToken = default)
    {
        await using var dbEstrategia = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await dbEstrategia.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var cuenta = await db.CuentasDocumentosEmpresa.FromSqlInterpolated($"""
                SELECT * FROM dbo.EMPRESA_CUENTA_DOCUMENTOS WITH (UPDLOCK, HOLDLOCK) WHERE IdEmpresa = {idEmpresa}
                """).FirstOrDefaultAsync(cancellationToken);
            if (cuenta is null)
            {
                cuenta = new CuentaDocumentosEmpresa { IdEmpresa = idEmpresa };
                db.CuentasDocumentosEmpresa.Add(cuenta);
            }
            var resultado = await actualizar(db, cuenta);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return resultado;
        });
    }
}
