using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

// Per circuit, never shared as a mutable singleton. AsyncLocal also covers
// singleton EF factories and HTTP handlers during demo inbound activities.
public sealed class DemoAislamiento
{
    public bool Activo { get; private set; }
    public void Activar() => Activo = true;
    public static bool EnActividadDemo => DemoOperationScope.Active;
    public static bool EsRuta(string path) =>
        path.Equals("/demo", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/demo/", StringComparison.OrdinalIgnoreCase);

    public static void ExigirProduccion()
    {
        if (EnActividadDemo) throw new InvalidOperationException("Operación real bloqueada en la demostración.");
    }

    public void ExigirCircuitoProduccion()
    {
        if (Activo) throw new InvalidOperationException("Operación real bloqueada en la demostración.");
        ExigirProduccion();
    }

    public Task EjecutarAsync(Func<Task> siguiente) => DemoOperationScope.RunAsync(siguiente);
}

public sealed class DemoBloqueoEf : DbConnectionInterceptor
{
    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        DemoAislamiento.ExigirProduccion();
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        DemoAislamiento.ExigirProduccion();
        return ValueTask.FromResult(result);
    }
}

public sealed class DemoBloqueoHttp : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        DemoAislamiento.ExigirProduccion();
        return base.SendAsync(request, cancellationToken);
    }
}
