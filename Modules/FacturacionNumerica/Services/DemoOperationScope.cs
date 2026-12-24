namespace Simetric.Services;

// Shared by the host and the billing module. The value flows with the
// asynchronous operation, not across independent user circuits.
public static class DemoOperationScope
{
    private static readonly AsyncLocal<bool> Current = new();
    public static bool Active => Current.Value;
    public static void ThrowIfActive()
    {
        if (Active) throw new InvalidOperationException("Operación real bloqueada en la demostración.");
    }
    public static async Task RunAsync(Func<Task> action)
    {
        var previous = Current.Value;
        Current.Value = true;
        try { await action(); }
        finally { Current.Value = previous; }
    }
}
