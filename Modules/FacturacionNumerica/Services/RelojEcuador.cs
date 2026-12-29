namespace Simetric.Services;

/// <summary>
/// Reloj centralizado en hora legal de Ecuador Continental (UTC-5, sin horario de verano).
/// </summary>
public static class RelojEcuador
{
    public static readonly TimeSpan DesfaseUtc = TimeSpan.FromHours(-5);

    public static DateTime Ahora => DateTime.UtcNow.Add(DesfaseUtc);

    public static DateTime Hoy => Ahora.Date;
}
