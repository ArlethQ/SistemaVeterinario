using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Pasa a hora de Ecuador las fechas que la base guardó con su propio reloj (GETDATE()). El servidor de la base
/// está en otra zona y, a diferencia de Ecuador, cambia de hora en verano.
/// </summary>
internal sealed class RelojServidor(TimeSpan desfase)
{
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);
    private static readonly TimeZoneInfo? Pacifico =
        TimeZoneInfo.TryFindSystemTimeZoneById("Pacific Standard Time", out var zona) ? zona : null;

    // Si no es la zona conocida, se usa el desfase de hoy para todas las fechas.
    private readonly TimeZoneInfo? _zona = Pacifico?.GetUtcOffset(DateTime.UtcNow) == desfase ? Pacifico : null;

    public static async Task<RelojServidor> LeerAsync(ISqlDataService db) =>
        new(TimeSpan.FromMinutes(await db.ExecuteScalarAsync<int>("SELECT DATEPART(TZOFFSET, SYSDATETIMEOFFSET())")));

    private TimeSpan Adelanto(DateTime fecha) => Ecuador - (_zona?.GetUtcOffset(fecha) ?? desfase);

    /// <summary>Una fecha sin hora la eligió alguien en pantalla: no es una marca del servidor y no se mueve.</summary>
    public DateTime HoraClinica(DateTime marca) => marca.TimeOfDay == TimeSpan.Zero ? marca : marca + Adelanto(marca);

    /// <summary>
    /// Día real de un registro que guardó el día del servidor y la hora de la clínica: de madrugada, el servidor
    /// todavía está en el día anterior.
    /// </summary>
    public DateTime DiaClinico(DateTime diaServidor, TimeSpan horaClinica) =>
        diaServidor.Date.AddDays(-Math.Floor((horaClinica - Adelanto(diaServidor)).TotalDays));
}
