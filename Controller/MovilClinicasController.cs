using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

// La sesión móvil se valida en MovilAccesoService con el token Bearer, igual que en MovilAuthController.
[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas")]
public sealed class MovilClinicasController(MovilAccesoService movilAcceso, IWebHostEnvironment entorno) : ControllerBase
{
    public sealed record RespuestaInvitacion(bool Aceptar);

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var clinicas = await movilAcceso.ObtenerClinicasAsync(LeerToken());
        return clinicas is null ? SesionInvalida() : Ok(new { exito = true, mensaje = string.Empty, clinicas });
    }

    [HttpGet("{idVinculo:int}/mascotas")]
    public async Task<IActionResult> Mascotas(int idVinculo)
    {
        var (sesionValida, ficha) = await movilAcceso.ObtenerFichaAsync(LeerToken(), idVinculo);
        if (!sesionValida) return SesionInvalida();
        if (ficha is null)
            return NotFound(new { exito = false, mensaje = "Ya no tienes acceso a este hospital." });
        return Ok(new { exito = true, mensaje = string.Empty, propietario = ficha.Propietario, mascotas = ficha.Mascotas });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/vacunas")]
    public async Task<IActionResult> Vacunas(int idVinculo, int nhcl)
    {
        var (sesionValida, vacunas) = await movilAcceso.ObtenerVacunasMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        if (vacunas is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", vacunas });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/cirugia-activa")]
    public async Task<IActionResult> CirugiaActiva(int idVinculo, int nhcl)
    {
        var (sesionValida, cirugia) = await movilAcceso.ObtenerCirugiaActivaMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        return Ok(new { exito = true, mensaje = "OK", cirugia });
    }

    [HttpGet("{idVinculo:int}/notificaciones")]
    public async Task<IActionResult> Notificaciones(int idVinculo)
    {
        var (sesionValida, notificaciones) = await movilAcceso.ObtenerNotificacionesAsync(LeerToken(), idVinculo);
        if (!sesionValida) return SesionInvalida();
        if (notificaciones is null)
            return NotFound(new { exito = false, mensaje = "Ya no tienes acceso a este hospital." });
        return Ok(new { exito = true, mensaje = "OK", notificaciones });
    }

    [HttpPost("{idVinculo:int}/notificaciones/{idNotificacion:int}/leer")]
    public async Task<IActionResult> MarcarNotificacionLeida(int idVinculo, int idNotificacion)
    {
        var ok = await movilAcceso.MarcarNotificacionLeidaAsync(LeerToken(), idVinculo, idNotificacion);
        if (ok is null) return SesionInvalida();
        if (ok == false) return NotFound(new { exito = false, mensaje = "No tienes acceso a este hospital." });
        return Ok(new { exito = true, mensaje = "OK" });
    }

    [HttpPost("{idVinculo:int}/notificaciones/leer-todas")]
    public async Task<IActionResult> MarcarTodasNotificacionesLeidas(int idVinculo)
    {
        var ok = await movilAcceso.MarcarTodasNotificacionesLeidasAsync(LeerToken(), idVinculo);
        if (ok is null) return SesionInvalida();
        if (ok == false) return NotFound(new { exito = false, mensaje = "No tienes acceso a este hospital." });
        return Ok(new { exito = true, mensaje = "OK" });
    }

    // Mismo directorio que usa /pacientes-fotos en la web, con token firmado o sesión móvil.
    [HttpGet("{idVinculo:int}/mascotas/{idMascota:int}/foto")]
    public async Task<IActionResult> Foto(int idVinculo, int idMascota, [FromQuery] string? t)
    {
        Response.Headers.CacheControl = "private, no-store";

        if (!string.IsNullOrWhiteSpace(t))
        {
            var foto = movilAcceso.ObtenerFotoMascotaAutorizada(idVinculo, idMascota, t);
            if (foto is null) return Unauthorized();
            return PhysicalFile(foto.Value.Ruta, foto.Value.ContentType);
        }

        var permitido = await movilAcceso.PuedeVerMascotaAsync(LeerToken(), idVinculo, idMascota);
        if (permitido is null) return SesionInvalida();
        if (permitido == false) return NotFound();

        string directorio = Path.Combine(entorno.WebRootPath, "PacientesFotos");
        string? archivo = Directory.Exists(directorio)
            ? Directory.EnumerateFiles(directorio, $"{idMascota}.*").FirstOrDefault()
            : null;
        if (archivo is null) return NotFound();
        string tipo = Path.GetExtension(archivo).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return PhysicalFile(archivo, tipo);
    }

    [HttpPost("{idVinculo:int}/responder")]
    public async Task<IActionResult> Responder(int idVinculo, [FromBody] RespuestaInvitacion respuesta)
    {
        var actualizada = await movilAcceso.ResponderInvitacionAsync(LeerToken(), idVinculo, respuesta.Aceptar);
        if (actualizada is null) return SesionInvalida();
        if (actualizada == false)
            return NotFound(new { exito = false, mensaje = "La invitación ya no está pendiente." });
        return Ok(new { exito = true, mensaje = respuesta.Aceptar ? "Invitación aceptada." : "Invitación rechazada." });
    }

    private IActionResult SesionInvalida() =>
        Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });

    private string LeerToken()
    {
        string cabecera = Request.Headers.Authorization.ToString();
        return cabecera.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? cabecera["Bearer ".Length..].Trim() : string.Empty;
    }
}
