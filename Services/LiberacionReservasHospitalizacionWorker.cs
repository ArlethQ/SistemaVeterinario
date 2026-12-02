using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Servicio en segundo plano que todos los días a las 06:01 AM (hora local Ecuador)
/// devuelve automáticamente al inventario disponible cualquier stock que haya quedado
/// en reserva sin utilizar en Hospitalización.
/// </summary>
public sealed class LiberacionReservasHospitalizacionWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LiberacionReservasHospitalizacionWorker> _logger;
    private DateOnly _ultimaFechaEjecutada = DateOnly.MinValue;

    public LiberacionReservasHospitalizacionWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<LiberacionReservasHospitalizacionWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    private static DateTime ObtenerHoraLocal()
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById("SA Pacific Standard Time");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        }
        catch
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
            }
            catch
            {
                return DateTime.Now;
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Pequeña pausa inicial para permitir que el arranque de la app y BD finalice
        try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var ahora = ObtenerHoraLocal();
                var hoy = DateOnly.FromDateTime(ahora);
                var corteHoy = new DateTime(ahora.Year, ahora.Month, ahora.Day, 6, 1, 0);

                // 1. Liberar reservas de recetas que superen 6 horas sin facturarse
                await EjecutarLiberacionRecetas6hAsync();

                // 2. Corte diario 06:01 AM para reservas de hospitalización
                if (ahora >= corteHoy && _ultimaFechaEjecutada < hoy)
                {
                    await EjecutarLiberacionAsync(corteHoy);
                    _ultimaFechaEjecutada = hoy;
                }

                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en el ciclo automático de liberación de reservas.");
                try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task EjecutarLiberacionRecetas6hAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var farmacia = scope.ServiceProvider.GetRequiredService<IFarmaciaService>();
        int liberadas = await farmacia.LiberarReservasRecetasExpiradasAsync(6);
        if (liberadas > 0)
        {
            _logger.LogInformation(
                "Liberación automática (>6h sin facturar) completada: {Total} reserva(s) de recetas devueltas al inventario disponible.",
                liberadas);
        }
    }

    private async Task EjecutarLiberacionAsync(DateTime corteLocal)
    {
        using var scope = _scopeFactory.CreateScope();
        var farmacia = scope.ServiceProvider.GetRequiredService<IFarmaciaService>();
        int liberadas = await farmacia.LiberarReservasHospitalizacionDiariasAsync(corteLocal);
        if (liberadas > 0)
        {
            _logger.LogInformation(
                "Liberación automática 06:01 AM completada: {Total} reserva(s) de hospitalización devueltas al inventario disponible (corte {Corte}).",
                liberadas,
                corteLocal);
        }
    }
}
