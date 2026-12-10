using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace HosvetKardex.Web.Services;

public sealed class ConciliacionTransferenciasDocumentos(
    IServiceScopeFactory scopeFactory, ILogger<ConciliacionTransferenciasDocumentos> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
                var recargas = scope.ServiceProvider.GetRequiredService<RecargasDocumentosService>();
                await using var db = await factory.CreateDbContextAsync(stoppingToken);
                var cuentas = await db.CuentasDocumentosEmpresa.FromSqlRaw("""
                    SELECT c.* FROM dbo.EMPRESA_CUENTA_DOCUMENTOS c
                    JOIN dbo.EMPRESA e ON e.idEmpresa = c.IdEmpresa AND e.estado = 1
                    WHERE EXISTS (SELECT 1 FROM OPENJSON(c.HistorialComprasDocumentosJson) j
                        WHERE COALESCE(JSON_VALUE(j.value, '$.formaPago'), JSON_VALUE(j.value, '$.FormaPago')) = N'Transferencia'
                          AND COALESCE(JSON_VALUE(j.value, '$.estado'), JSON_VALUE(j.value, '$.Estado')) = N'Pendiente')
                    """).AsNoTracking().ToListAsync(stoppingToken);

                foreach (var cuenta in cuentas)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    await recargas.ConciliarTransferenciasAsync(cuenta.IdEmpresa, cuenta.HistorialComprasDocumentosJson, stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "No se pudieron conciliar las transferencias de documentos en este ciclo.");
            }
        }
    }
}
