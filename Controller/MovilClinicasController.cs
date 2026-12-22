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
    public sealed record EstadoCitaMovilRequest(bool Confirmar);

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

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/desparasitaciones")]
    public async Task<IActionResult> Desparasitaciones(int idVinculo, int nhcl)
    {
        var (sesionValida, desparasitaciones) = await movilAcceso.ObtenerDesparasitacionesMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        if (desparasitaciones is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", desparasitaciones });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/medicamentos")]
    public async Task<IActionResult> Medicamentos(int idVinculo, int nhcl)
    {
        var (sesionValida, medicamentos) = await movilAcceso.ObtenerMedicamentosMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        if (medicamentos is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", medicamentos });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/historial")]
    public async Task<IActionResult> Historial(int idVinculo, int nhcl)
    {
        var (sesionValida, historial) = await movilAcceso.ObtenerHistorialClinicoMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        if (historial is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", historial });
    }

    [HttpGet("{idVinculo:int}/mascotas/{nhcl:int}/citas")]
    public async Task<IActionResult> Citas(int idVinculo, int nhcl)
    {
        var (sesionValida, datos) = await movilAcceso.ObtenerCitasMascotaAsync(LeerToken(), idVinculo, nhcl);
        if (!sesionValida) return SesionInvalida();
        if (datos is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", citas = datos.Citas, recordatorios = datos.Recordatorios });
    }

    [HttpGet("{idVinculo:int}/citas-disponibilidad")]
    public async Task<IActionResult> CitasDisponibilidad(
        int idVinculo,
        [FromQuery] int? idLocalidad,
        [FromQuery] int? idMedico,
        [FromQuery] string? fecha)
    {
        var (sesionValida, agenda) = await movilAcceso.ObtenerAgendaDisponibleAsync(LeerToken(), idVinculo, idLocalidad, idMedico, fecha);
        if (!sesionValida) return SesionInvalida();
        if (agenda is null)
            return NotFound(new { exito = false, mensaje = "Ya no tienes acceso a este hospital." });
        return Ok(new { exito = true, mensaje = "OK", localidades = agenda.Localidades, medicos = agenda.Medicos, slots = agenda.Slots });
    }

    [HttpPost("{idVinculo:int}/mascotas/{nhcl:int}/citas")]
    public async Task<IActionResult> AgendarCita(int idVinculo, int nhcl, [FromBody] AgendarCitaMovilRequest request)
    {
        var (sesionValida, exito, mensaje, idCita) = await movilAcceso.AgendarCitaMovilAsync(LeerToken(), idVinculo, nhcl, request);
        if (!sesionValida) return SesionInvalida();
        if (!exito) return BadRequest(new { exito = false, mensaje });
        return Ok(new { exito = true, mensaje, idCita });
    }

    [HttpPost("{idVinculo:int}/mascotas/{nhcl:int}/citas/{idCita:int}/estado")]
    public async Task<IActionResult> ActualizarEstadoCita(int idVinculo, int nhcl, int idCita, [FromBody] EstadoCitaMovilRequest request)
    {
        var (sesionValida, exito, mensaje) = await movilAcceso.ActualizarEstadoCitaMovilAsync(LeerToken(), idVinculo, nhcl, idCita, request.Confirmar);
        if (!sesionValida) return SesionInvalida();
        if (!exito) return BadRequest(new { exito = false, mensaje });
        return Ok(new { exito = true, mensaje });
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
            var foto = await movilAcceso.ObtenerFotoMascotaAutorizadaAsync(idVinculo, idMascota, t);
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
