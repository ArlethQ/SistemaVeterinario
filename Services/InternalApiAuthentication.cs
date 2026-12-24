using System.Security.Claims;
using HosvetKardex.Web.Data;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Protege los controladores que las vistas Blazor Server consumen dentro del
/// mismo proceso. El token se crea al arrancar y nunca se entrega al navegador.
/// </summary>
public sealed class InternalApiToken
{
    public string Value { get; } = Convert.ToHexString(Guid.NewGuid().ToByteArray());
}

public sealed class InternalApiHeaderHandler(InternalApiToken token, SessionStateService session, Uri origen) : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false })
{
    public const string HeaderName = "X-Veterinaria-Internal-Api";

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        DemoAislamiento.ExigirProduccion();
        request.Headers.Remove(HeaderName);
        request.Headers.Remove("X-Vet-Actor");
        request.Headers.Remove("X-Vet-Localidad");
        if (session.IsAuthenticated && request.RequestUri is { } destino &&
            destino.GetLeftPart(UriPartial.Authority) == origen.GetLeftPart(UriPartial.Authority))
        {
            request.Headers.TryAddWithoutValidation(HeaderName, token.Value);
            request.Headers.TryAddWithoutValidation("X-Vet-Actor", session.IdUser.ToString());
            request.Headers.TryAddWithoutValidation("X-Vet-Localidad", session.Localidad.ToString());
        }
        return base.SendAsync(request, cancellationToken);
    }
}

public sealed class InternalApiAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    InternalApiToken token, ISqlDataService db, DemoComercialEntorno entornoDemo)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "VeterinariaInternalApi";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(InternalApiHeaderHandler.HeaderName, out var supplied) ||
            !string.Equals(supplied.ToString(), token.Value, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        if (!int.TryParse(Request.Headers["X-Vet-Actor"], out var actor) || actor <= 0 ||
            !int.TryParse(Request.Headers["X-Vet-Localidad"], out var localidad) || localidad <= 0)
            return AuthenticateResult.Fail("Sesión veterinaria requerida.");

        var accesoDemo = entornoDemo.Activo ? await DemoComercialEntorno.ObtenerAccesoAsync(db, actor) : null;
        if (accesoDemo is { Facturacion: false })
            return AuthenticateResult.Fail("Facturación no habilitada en esta cuenta demo.");
        if (entornoDemo.Activo && accesoDemo is null &&
            await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.vt_usuarios u JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero=u.user_tipouser_numero WHERE u.user_numero=@Actor AND u.user_estado='A' AND r.tipuser_es_superadmin=1", new {Actor=actor}) == 0)
            return AuthenticateResult.Fail("Cuenta demo vencida o inactiva.");
        var empresa = await AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(db, actor, localidad);
        var permitidos = await AlcanceFacturacionVeterinaria.ObtenerCuentasPermitidasAsync(db, actor, localidad);
        if (empresa <= 0 || permitidos.Length == 0)
            return AuthenticateResult.Fail("Empresa no autorizada.");

        int userId = 0;
        foreach (var nombre in new[] { "userId", "idUsuario" })
        {
            if (!Request.Query.TryGetValue(nombre, out var valor)) continue;
            if (valor.Count != 1 || !int.TryParse(valor, out var solicitado) ||
                (solicitado != 0 && !permitidos.Contains(solicitado)))
                return AuthenticateResult.Fail("Cuenta no autorizada.");
            if (solicitado > 0)
            {
                if (userId > 0 && userId != solicitado)
                    return AuthenticateResult.Fail("Cuenta ambigua.");
                userId = solicitado;
            }
        }
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new("IdUsuario", userId.ToString()),
            new("VeterinariaUserId", actor.ToString()),
            new("IdLocalidad", localidad.ToString()),
            new("IdEmpresa", empresa.ToString()),
            new(ClaimTypes.Name, "VeterinariaFacturacion")
        };
        claims.AddRange(permitidos.Select(id => new Claim("CuentaPermitida", id.ToString())));
        var identity = new ClaimsIdentity(claims, SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
