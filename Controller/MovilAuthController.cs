using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/auth")]
public sealed class MovilAuthController(MovilAccesoService movilAcceso) : ControllerBase
{
    public sealed record LoginRequest(string Correo, string Password);
    public sealed record CambiarClaveRequest(string ClaveActual, string NuevaClave);

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var resultado = await movilAcceso.LoginMovilAsync(request.Correo, request.Password);
        if (!resultado.Exito)
            return Unauthorized(new { exito = false, mensaje = resultado.Mensaje });

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            token = resultado.Token,
            requiereCambioClave = resultado.RequiereCambioClave,
            cliente = resultado.Cliente
        });
    }

    [HttpPost("cambiar-clave")]
    public async Task<IActionResult> CambiarClave([FromBody] CambiarClaveRequest request)
    {
        string? authHeader = Request.Headers.Authorization.FirstOrDefault();
        string token = string.Empty;
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            token = authHeader["Bearer ".Length..].Trim();
        }

        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized(new { exito = false, mensaje = "Falta el token de sesión móvil." });

        var (exito, mensaje) = await movilAcceso.CambiarClaveMovilAsync(
            token,
            request.ClaveActual,
            request.NuevaClave);

        if (!exito)
            return BadRequest(new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }
}
