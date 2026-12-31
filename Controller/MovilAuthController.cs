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
    public sealed record ConfigurarPinRequest(string Pin, string? DispositivoNombre);
    public sealed record LoginPinRequest(string CredencialId, string SecretoDispositivo, string Pin);
    public sealed record RevocarPinRequest(string CredencialId, string? SecretoDispositivo);
    public sealed record SolicitarRecuperacionRequest(string Correo);
    public sealed record ConfirmarRecuperacionRequest(string Correo, string Codigo, string NuevaClave);
    public sealed record ConfigurarBiometriaRequest(string? DispositivoNombre);
    public sealed record LoginBiometriaRequest(string CredencialId, string SecretoDispositivo);
    public sealed record RevocarBiometriaRequest(string CredencialId, string? SecretoDispositivo);

    private string ExtraerBearerToken()
    {
        string? authHeader = Request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(authHeader) &&
            authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return authHeader["Bearer ".Length..].Trim();
        }
        return string.Empty;
    }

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
            cliente = resultado.Cliente,
            tipoUsuario = resultado.TipoUsuario,
            veterinario = resultado.Veterinario,
            sucursales = resultado.Sucursales
        });
    }

    [HttpGet("veterinario/sucursales")]
    public async Task<IActionResult> SucursalesVeterinario()
    {
        string token = ExtraerBearerToken();
        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized(new { exito = false, mensaje = "Falta el token de sesión móvil." });

        var sucursales = await movilAcceso.ObtenerSucursalesVeterinarioAsync(token);
        if (sucursales is null)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

        return Ok(new { exito = true, mensaje = string.Empty, sucursales });
    }

    [HttpPost("cambiar-clave")]
    public async Task<IActionResult> CambiarClave([FromBody] CambiarClaveRequest request)
    {
        string token = ExtraerBearerToken();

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

    [HttpPost("pin/configurar")]
    public async Task<IActionResult> ConfigurarPin([FromBody] ConfigurarPinRequest request)
    {
        string token = ExtraerBearerToken();
        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized(new { exito = false, mensaje = "Falta el token de sesión móvil." });

        var resultado = await movilAcceso.ConfigurarPinMovilAsync(
            token,
            request.Pin,
            request.DispositivoNombre);

        if (!resultado.Exito)
            return StatusCode(resultado.StatusHttp, new { exito = false, mensaje = resultado.Mensaje });

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            credencialId = resultado.CredencialId,
            secretoDispositivo = resultado.SecretoDispositivo,
            maxIntentos = resultado.MaxIntentos
        });
    }

    [HttpPost("pin/login")]
    public async Task<IActionResult> LoginPin([FromBody] LoginPinRequest request)
    {
        var resultado = await movilAcceso.LoginPinMovilAsync(
            request.CredencialId,
            request.SecretoDispositivo,
            request.Pin);

        if (!resultado.Exito)
        {
            return StatusCode(resultado.StatusHttp, new
            {
                exito = false,
                mensaje = resultado.Mensaje,
                intentosRestantes = resultado.IntentosRestantes,
                bloqueado = resultado.Bloqueado,
                requiereCambioClave = resultado.RequiereCambioClave
            });
        }

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            token = resultado.Token,
            intentosRestantes = resultado.IntentosRestantes,
            bloqueado = false,
            requiereCambioClave = false
        });
    }

    [HttpPost("pin/revocar")]
    public async Task<IActionResult> RevocarPin([FromBody] RevocarPinRequest request)
    {
        string token = ExtraerBearerToken();
        var (exito, mensaje) = await movilAcceso.RevocarPinMovilAsync(
            request.CredencialId,
            request.SecretoDispositivo,
            string.IsNullOrWhiteSpace(token) ? null : token);

        if (!exito)
            return Unauthorized(new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }

    [HttpPost("recuperar/solicitar")]
    public async Task<IActionResult> SolicitarRecuperacion([FromBody] SolicitarRecuperacionRequest request, CancellationToken cancellationToken)
    {
        var (exito, mensaje) = await movilAcceso.SolicitarRecuperacionMovilAsync(request.Correo, cancellationToken);
        if (!exito)
            return BadRequest(new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }

    [HttpPost("recuperar/confirmar")]
    public async Task<IActionResult> ConfirmarRecuperacion([FromBody] ConfirmarRecuperacionRequest request)
    {
        var (exito, mensaje, statusHttp) = await movilAcceso.ConfirmarRecuperacionMovilAsync(
            request.Correo,
            request.Codigo,
            request.NuevaClave);

        if (!exito)
            return StatusCode(statusHttp, new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }

    [HttpPost("biometria/configurar")]
    public async Task<IActionResult> ConfigurarBiometria([FromBody] ConfigurarBiometriaRequest? request)
    {
        string token = ExtraerBearerToken();
        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized(new { exito = false, mensaje = "Falta el token de sesión móvil." });

        var resultado = await movilAcceso.ConfigurarBiometriaMovilAsync(token, request?.DispositivoNombre);
        if (!resultado.Exito)
            return StatusCode(resultado.StatusHttp, new { exito = false, mensaje = resultado.Mensaje });

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            credencialId = resultado.CredencialId,
            secretoDispositivo = resultado.SecretoDispositivo
        });
    }

    [HttpPost("biometria/login")]
    public async Task<IActionResult> LoginBiometria([FromBody] LoginBiometriaRequest request)
    {
        var resultado = await movilAcceso.LoginBiometriaMovilAsync(
            request.CredencialId,
            request.SecretoDispositivo);

        if (!resultado.Exito)
        {
            return StatusCode(resultado.StatusHttp, new
            {
                exito = false,
                mensaje = resultado.Mensaje,
                requiereCambioClave = resultado.RequiereCambioClave
            });
        }

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            token = resultado.Token,
            requiereCambioClave = false
        });
    }

    [HttpPost("biometria/revocar")]
    public async Task<IActionResult> RevocarBiometria([FromBody] RevocarBiometriaRequest request)
    {
        string token = ExtraerBearerToken();
        var (exito, mensaje) = await movilAcceso.RevocarBiometriaMovilAsync(
            request.CredencialId,
            request.SecretoDispositivo,
            string.IsNullOrWhiteSpace(token) ? null : token);

        if (!exito)
            return Unauthorized(new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }
}
