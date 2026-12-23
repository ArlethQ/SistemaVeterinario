using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas/{idVinculo:int}")]
public sealed class MovilConsultasController(MovilAccesoService servicio) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h &&
        h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : "";

    private async Task<IActionResult> Ejecutar(int idVinculo, int? nhcl,
        Func<MovilAccesoService.AlcanceMovil, Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl = "private, no-store";
        var (sesion, alcance) = await servicio.AutorizarConsultaAsync(Token, idVinculo, nhcl);
        if (!sesion) return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });
        if (alcance is null) return NotFound(new { exito = false, mensaje = "No tienes acceso a estos datos." });
        return await accion(alcance);
    }

    [HttpGet("mascotas/{nhcl:int}/carnet")]
    public Task<IActionResult> Carnet(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_CARNET";
        var carnet = await servicio.CarnetDigitalAsync(a, nhcl);
        if (carnet is null) return NotFound(new { exito = false, mensaje = "No tienes acceso a esta mascota." });
        return Ok(new { exito = true, mensaje = "OK", carnet });
    });


    [HttpGet("mascotas/{nhcl:int}/desparasitaciones")]
    public Task<IActionResult> Desparasitaciones(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        Ok(new { exito = true, mensaje = "OK", desparasitaciones = await servicio.DesparasitacionesAsync(a, nhcl) }));

    [HttpGet("mascotas/{nhcl:int}/medicamentos")]
    public Task<IActionResult> Medicamentos(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        Ok(new { exito = true, mensaje = "OK", medicamentos = await servicio.MedicamentosAsync(a, nhcl) }));

    [HttpGet("mascotas/{nhcl:int}/historial")]
    public Task<IActionResult> Historial(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        Ok(new { exito = true, mensaje = "OK", historial = await servicio.HistorialAsync(a, nhcl) }));

    [HttpGet("mascotas/{nhcl:int}/citas")]
    public Task<IActionResult> Citas(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_CITAS";
            var citas = await servicio.CitasMovilAsync(a, nhcl);
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_RECORDATORIOS";
            var recordatorios = await servicio.RecordatoriosMovilAsync(a, nhcl);
            return Ok(new { exito = true, mensaje = "OK", citas, recordatorios });
        });

    [HttpGet("citas-disponibilidad")]
    public Task<IActionResult> Disponibilidad(int idVinculo, int? idLocalidad, int? idMedico, DateTime? fecha) =>
        Ejecutar(idVinculo, null, async a => Ok(new {
            exito = true, mensaje = "OK", localidades = await servicio.LocalidadesMovilAsync(a),
            medicos = await servicio.MedicosMovilAsync(a, idLocalidad),
            slots = idLocalidad > 0 && idMedico > 0 && fecha.HasValue
                ? await servicio.SlotsMovilAsync(a, idLocalidad.Value, idMedico.Value, fecha.Value) : []
        }));

    public sealed record NuevaCita(int IdLocalidad, int IdMedico, DateTime Fecha, string Hora, string? Observacion);
    public sealed record EstadoCita(bool Confirmar);

    [HttpPost("mascotas/{nhcl:int}/citas")]
    public Task<IActionResult> Agendar(int idVinculo, int nhcl, [FromBody] NuevaCita solicitud) =>
        Ejecutar(idVinculo, nhcl, async a =>
        {
            int id = await servicio.AgendarMovilAsync(a, nhcl, solicitud.IdLocalidad, solicitud.IdMedico, solicitud.Fecha, solicitud.Hora, solicitud.Observacion);
            return id > 0 ? Ok(new { exito = true, mensaje = "Cita agendada.", idCita = id })
                : Conflict(new { exito = false, mensaje = "El horario seleccionado no está disponible." });
        });

    [HttpPost("mascotas/{nhcl:int}/citas/{idCita:int}/estado")]
    public Task<IActionResult> CambiarEstado(int idVinculo, int nhcl, int idCita, [FromBody] EstadoCita solicitud) =>
        Ejecutar(idVinculo, nhcl, async a => await servicio.EstadoCitaMovilAsync(a, nhcl, idCita, solicitud.Confirmar)
            ? Ok(new { exito = true, mensaje = solicitud.Confirmar ? "Cita confirmada." : "Cita cancelada." })
            : Conflict(new { exito = false, mensaje = "La cita no está disponible para modificarla." }));

    [HttpGet("mascotas/{nhcl:int}/cirugia-activa")]
    public Task<IActionResult> Cirugia(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        Ok(new { exito = true, mensaje = "OK", cirugia = await servicio.CirugiaMovilAsync(a, nhcl) }));

    [HttpGet("notificaciones")]
    public Task<IActionResult> Notificaciones(int idVinculo) => Ejecutar(idVinculo, null, async a =>
        Ok(new { exito = true, mensaje = "OK", notificaciones = await servicio.NotificacionesMovilAsync(a) }));

    [HttpPost("notificaciones/{idNotificacion:int}/leer")]
    public Task<IActionResult> Leer(int idVinculo, int idNotificacion) => Ejecutar(idVinculo, null, async a =>
        await servicio.LeerNotificacionesMovilAsync(a, idNotificacion)
            ? Ok(new { exito = true, mensaje = "Notificación leída." })
            : NotFound(new { exito = false, mensaje = "Notificación no disponible." }));

    [HttpPost("notificaciones/leer-todas")]
    public Task<IActionResult> LeerTodas(int idVinculo) => Ejecutar(idVinculo, null, async a =>
    {
        await servicio.LeerNotificacionesMovilAsync(a, null);
        return Ok(new { exito = true, mensaje = "Notificaciones leídas." });
    });

    [HttpGet("mascotas/{nhcl:int}/recetas")]
    public Task<IActionResult> Recetas(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
        Ok(new { exito = true, mensaje = "OK", recetas = await servicio.RecetasMovilAsync(a, nhcl) }));

    [HttpGet("mascotas/{nhcl:int}/recetas/{idOrden:int}/pdf")]
    public Task<IActionResult> RecetaPdf(int idVinculo, int nhcl, int idOrden) => Ejecutar(idVinculo, nhcl, async a =>
    {
        var doc = await servicio.ObtenerRecetaPdfAsync(a, nhcl, idOrden);
        if (doc is null) return NotFound(new { exito = false, mensaje = "No se encontró la receta." });
        return File(doc.Value.Pdf, "application/pdf", doc.Value.NombreArchivo);
    });

    [HttpGet("mascotas/{nhcl:int}/autorizaciones")]
    public Task<IActionResult> Autorizaciones(int idVinculo, int nhcl) => Ejecutar(idVinculo, nhcl, async a =>
    {
        var datos = await servicio.AutorizacionesMovilAsync(a, nhcl);
        return Ok(new { exito = true, mensaje = "OK", datos });
    });

    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/preview")]
    public Task<IActionResult> AutorizacionPreview(int idVinculo, int nhcl, string tipo, int id) => Ejecutar(idVinculo, nhcl, async a =>
    {
        var preview = await servicio.ObtenerAutorizacionPreviewAsync(a, nhcl, tipo, id);
        if (preview is null) return NotFound(new { exito = false, mensaje = "No se encontró el documento." });
        return Ok(new { exito = true, mensaje = "OK", preview });
    });

    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/pdf")]
    public Task<IActionResult> AutorizacionPdf(int idVinculo, int nhcl, string tipo, int id) => Ejecutar(idVinculo, nhcl, async a =>
    {
        var archivo = await servicio.ObtenerAutorizacionArchivoAsync(a, nhcl, tipo, id);
        if (archivo is null) return NotFound(new { exito = false, mensaje = "No se encontró el documento." });
        return File(archivo.Value.Bytes, archivo.Value.ContentType, archivo.Value.NombreArchivo);
    });

    public sealed record FirmarAutorizacionRequest(int Pagina, double XNorm, double YNorm);
    public sealed record SubirEscaneadoRequest(string NombreArchivo, string Base64);

    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/firmar")]
    public Task<IActionResult> FirmarAutorizacion(int idVinculo, int nhcl, string tipo, int id, [FromBody] FirmarAutorizacionRequest req) =>
        Ejecutar(idVinculo, nhcl, async a =>
        {
            var (ok, mensaje, _) = await servicio.FirmarAutorizacionElectronicaMovilAsync(a, nhcl, tipo, id, req.Pagina, req.XNorm, req.YNorm);
            return ok ? Ok(new { exito = true, mensaje }) : BadRequest(new { exito = false, mensaje });
        });

    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/subir-escaneado")]
    public Task<IActionResult> SubirEscaneado(int idVinculo, int nhcl, string tipo, int id, [FromBody] SubirEscaneadoRequest req) =>
        Ejecutar(idVinculo, nhcl, async a =>
        {
            byte[] bytes;
            try
            {
                string limpio = req.Base64.Contains(',') ? req.Base64[(req.Base64.IndexOf(',') + 1)..] : req.Base64;
                bytes = Convert.FromBase64String(limpio);
            }
            catch
            {
                return BadRequest(new { exito = false, mensaje = "El archivo enviado no es válido." });
            }

            var (ok, mensaje) = await servicio.SubirAutorizacionEscaneadaMovilAsync(a, nhcl, tipo, id, req.NombreArchivo, bytes);
            return ok ? Ok(new { exito = true, mensaje }) : BadRequest(new { exito = false, mensaje });
        });

    [HttpGet("mascotas/{nhcl:int}/carnet-movil")]
    public Task<IActionResult> CarnetMovil(int idVinculo, int nhcl) =>
        Ejecutar(idVinculo, nhcl, async a =>
        {
            var carnet = await servicio.CarnetDigitalMovilAsync(a, nhcl);
            return carnet is null
                ? NotFound(new { exito = false, mensaje = "No se encontró el carné de esta mascota." })
                : Ok(new { exito = true, mensaje = "OK", carnet });
        });
}
