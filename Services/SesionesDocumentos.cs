using Microsoft.Extensions.Caching.Memory;

namespace HosvetKardex.Web.Services;

internal sealed record SesionDocumento(int Usuario, int Localidad, int? Empresa, bool Superadministrador, DateTimeOffset Inicio);

public sealed class SesionesDocumentos(IMemoryCache cache)
{
    internal const string Cookie = "Hosvet.Documentos";

    internal void Guardar(Guid clave, SesionDocumento sesion, DateTimeOffset expiracion) =>
        cache.Set((Cookie, clave), sesion, expiracion);

    internal void Cerrar(Guid clave) => cache.Remove((Cookie, clave));

    internal SesionDocumento? Obtener(string? valor) => Guid.TryParseExact(valor, "N", out var clave)
        ? cache.Get<SesionDocumento>((Cookie, clave))
        : null;

    internal static IResult VincularNavegador(HttpContext context, SesionesDocumentos sesiones)
    {
        var clave = context.Request.Headers["X-Hosvet-Sesion-Documentos"].ToString();
        if (sesiones.Obtener(clave) is null) return Results.Unauthorized();

        context.Response.Headers.CacheControl = "no-store";
        context.Response.Cookies.Append(Cookie, clave, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "/"
        });
        return Results.NoContent();
    }
}
