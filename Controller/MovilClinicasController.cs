using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas")]
public sealed class MovilClinicasController(MovilAccesoService movilAcceso) : ControllerBase
{
    public sealed record ResponderInvitacionRequest(bool Aceptar);

    [HttpGet]
    public async Task<IActionResult> ObtenerClinicas()
    {
        var sesion = movilAcceso.ValidarTokenBearer(Request.Headers.Authorization.FirstOrDefault());
        if (sesion is null)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

        var clinicas = await movilAcceso.ObtenerClinicasMovilAsync(sesion.PaCodigo, sesion.Correo);
        return Ok(new
        {
            exito = true,
            mensaje = "OK",
            clinicas
        });
    }

    [HttpPost("{idVinculo:int}/responder")]
    public async Task<IActionResult> ResponderInvitacion(int idVinculo, [FromBody] ResponderInvitacionRequest request)
    {
        var sesion = movilAcceso.ValidarTokenBearer(Request.Headers.Authorization.FirstOrDefault());
        if (sesion is null)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

        var (exito, mensaje) = await movilAcceso.ResponderVinculoClinicaAsync(
            sesion.PaCodigo,
            sesion.Correo,
            idVinculo,
            request.Aceptar);

        if (!exito)
            return BadRequest(new { exito = false, mensaje });

        return Ok(new { exito = true, mensaje });
    }

    [HttpGet("{idVinculo:int}/mascotas")]
    public async Task<IActionResult> ObtenerMascotas(int idVinculo)
    {
        var sesion = movilAcceso.ValidarTokenBearer(Request.Headers.Authorization.FirstOrDefault());
        if (sesion is null)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

        var resultado = await movilAcceso.ObtenerMascotasPorVinculoAsync(sesion.PaCodigo, sesion.Correo, idVinculo);
        if (!resultado.Exito)
            return BadRequest(new { exito = false, mensaje = resultado.Mensaje });

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            propietario = resultado.Propietario,
            mascotas = resultado.Mascotas
        });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/vacunas")]
    public async Task<IActionResult> ObtenerVacunasMascota(int idVinculo, int nhcl)
    {
        var sesion = movilAcceso.ValidarTokenBearer(Request.Headers.Authorization.FirstOrDefault());
        if (sesion is null)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

        var resultado = await movilAcceso.ObtenerVacunasMascotaPorVinculoAsync(sesion.PaCodigo, sesion.Correo, idVinculo, nhcl);
        if (!resultado.Exito)
            return BadRequest(new { exito = false, mensaje = resultado.Mensaje });

        return Ok(new
        {
            exito = true,
            mensaje = resultado.Mensaje,
            vacunas = resultado.Vacunas
        });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/foto")]
    public IActionResult ObtenerFotoMascota(int idVinculo, int nhcl, [FromQuery] string? t)
    {
        var foto = movilAcceso.ObtenerFotoMascotaAutorizada(idVinculo, nhcl, t);
        if (foto is null)
            return Unauthorized();

        Response.Headers.CacheControl = "private, no-store";
        return PhysicalFile(foto.Value.Ruta, foto.Value.ContentType);
    }
}
