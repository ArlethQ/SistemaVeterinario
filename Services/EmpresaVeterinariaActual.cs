using HosvetKardex.Web.Data;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

public sealed class EmpresaVeterinariaActual(SessionStateService session, ISqlDataService db, IHttpContextAccessor http) : IEmpresaVeterinariaActual
{
    public Task<int> ObtenerAsync() => session.IsAuthenticated
        ? AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(db, session.IdUser, session.Localidad)
        : Task.FromResult(http.HttpContext?.User.Identity?.AuthenticationType == InternalApiAuthenticationHandler.SchemeName
            ? AlcanceApiFacturacionFilter.Empresa(http.HttpContext.User) : 0);
}
