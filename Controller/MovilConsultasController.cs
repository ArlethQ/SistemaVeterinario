using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas/{idVinculo:int}")]
public sealed class MovilConsultasController(MovilAccesoService servicio, FirmaAltaService firma, AlmacenCertificadosClinicos almacen, IConfiguration configuration) : ControllerBase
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
        var datos = await servicio.AutorizacionesMovilAsync(a, nhcl, Request.IsHttps && FirmaAltaService.FirmaTutorDisponible(configuration));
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

    // Los clientes antiguos no pueden registrar firmas sin solicitud y consentimiento explícitos.
    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/firmar")]
    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/subir-escaneado")]
    public Task<IActionResult> FirmaLegada(int idVinculo, int nhcl, string tipo, int id) => Ejecutar(idVinculo, nhcl, a =>
        Task.FromResult<IActionResult>(StatusCode(410, new { exito=false, mensaje="Actualiza e-ForPets para responder a una solicitud de firma." })));

    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/pdf")]
    public Task<IActionResult> PdfVersion(int idVinculo,int nhcl,string tipo,int id,Guid versionDocumento,bool original=false) => Ejecutar(idVinculo,nhcl,async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_DOCUMENTO_PDF_VERSION";
        var pdf=await servicio.PdfFirmaTutorAsync(a,nhcl,tipo,id,versionDocumento,original);
        return pdf is null ? NotFound(new { exito=false,mensaje="El documento no está disponible como PDF. Consulta los archivos enviados o el original." }) : File(pdf,"application/pdf",$"Documento_{id}{(original?"_original":"")}.pdf");
    });

    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/entrega")]
    public Task<IActionResult> EntregaVersion(int idVinculo,int nhcl,string tipo,int id,Guid versionDocumento,int intento) => Ejecutar(idVinculo,nhcl,async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_DOCUMENTO_ENTREGA";
        var entrega=await servicio.EntregaFirmaTutorAsync(a,nhcl,tipo,id,versionDocumento,intento);
        if(entrega is null) return NotFound(new{exito=false,mensaje="La entrega solicitada ya no está disponible. Actualiza tus documentos."});
        return Ok(new {exito=true,mensaje="OK",entrega});
    });

    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/entrega/{numero:int}")]
    public Task<IActionResult> ArchivoEntregaVersion(int idVinculo,int nhcl,string tipo,int id,int numero,Guid versionDocumento,int intento) => Ejecutar(idVinculo,nhcl,async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_DOCUMENTO_ENTREGA_ARCHIVO";
        var archivo=await servicio.ArchivoEntregaFirmaTutorAsync(a,nhcl,tipo,id,versionDocumento,intento,numero);
        if(archivo is null) return NotFound(new{exito=false,mensaje="El archivo solicitado no está disponible. Actualiza tus documentos."});
        Response.Headers["X-Content-SHA256"]=archivo.Value.HashArchivo;
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(archivo.Value.Bytes,archivo.Value.ContentType,archivo.Value.NombreArchivo);
    });

    // La vista previa no se regenera: hasta disponer de un renderizador exacto, el móvil abre el PDF original.
    [HttpGet("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/preview")]
    public Task<IActionResult> PreviewVersion(int idVinculo,int nhcl,string tipo,int id,Guid versionDocumento) => Ejecutar(idVinculo,nhcl,async a =>
    {
        var pdf=await servicio.PdfFirmaTutorAsync(a,nhcl,tipo,id,versionDocumento);
        return pdf is null ? NotFound(new{exito=false,mensaje="La versión no está disponible."}) : StatusCode(501,new{exito=false,mensaje="Abre el PDF original para visualizar el documento."});
    });

    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/firmar-con-certificado")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public Task<IActionResult> FirmaCertificadoVersion(int idVinculo,int nhcl,string tipo,int id,[FromBody] MovilAccesoService.FirmaElectronicaTutorRequest req) => Ejecutar(idVinculo,nhcl,async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_FIRMA_CERTIFICADO";
        if(!Request.IsHttps || !FirmaAltaService.FirmaTutorDisponible(configuration))
            return StatusCode(503,new{exito=false,codigo="MOVIL_FIRMA_NO_DISPONIBLE",mensaje="La firma electrónica necesita HTTPS o una conexión interna autorizada con API Firma."});
        try
        {
            await servicio.FirmarElectronicaTutorAsync(a,nhcl,tipo,id,req,firma,almacen,HttpContext.TraceIdentifier);
            return Ok(new{exito=true,mensaje="Firma electrónica validada y registrada.",estadoFirmaTutor="firmado"});
        }
        catch(MovilAccesoService.ErrorCertificadoTutor e)
        { return StatusCode(e.Codigo.StartsWith("MOVIL_FIRMA_INTERNA_",StringComparison.Ordinal)?500:e.Codigo.StartsWith("MOVIL_FIRMA_API_",StringComparison.Ordinal)?503:400,new{exito=false,codigo=e.Codigo,mensaje=e.Message}); }
    });

    public sealed record EscaneoV2(Guid VersionDocumento,bool Aceptado,List<MovilAccesoService.ArchivoEscaneoTutor>? Archivos);
    [HttpPost("mascotas/{nhcl:int}/autorizaciones/{tipo}/{id:int}/v2/subir-escaneado")]
    [RequestSizeLimit(22 * 1024 * 1024)]
    public Task<IActionResult> EscaneoVersion(int idVinculo,int nhcl,string tipo,int id,[FromBody] EscaneoV2 req) => Ejecutar(idVinculo,nhcl,async a =>
    {
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_FIRMA_ESCANEO";
        return await servicio.EnviarEscaneoFirmaTutorAsync(a,nhcl,tipo,id,req.VersionDocumento,req.Archivos,req.Aceptado)
            ? Ok(new { exito=true,mensaje="Documento enviado para revisión de la clínica.",estadoFirmaTutor="en_revision" })
            : BadRequest(new { exito=false,mensaje="La solicitud cambió o los archivos no corresponden al documento completo. Actualiza e intenta de nuevo.",codigo="MOVIL_DOCUMENTO_VERSION" });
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
