using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.Circuits;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

// An open Blazor circuit must not keep writing after expiry or revocation.
public sealed class DemoCircuitHandler(SessionStateService session, ISqlDataService sql, NavigationManager navigation)
    : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) => async context =>
    {
        if (session.IdUser > 0 && !session.EsSuperadministrador)
        {
            if (!session.IsAuthenticated || await DemoComercialEntorno.ObtenerAccesoAsync(sql, session.IdUser) is null)
            {
                session.ClearFromBrowserWipe();
                navigation.NavigateTo("/demo-finalizada", forceLoad: true);
                return;
            }
        }
        await next(context);
    };
}
