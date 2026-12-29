using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/perfil/certificado/v2")]
public sealed class MovilCertificadoTutorController(MovilAccesoService servicio,AlmacenCertificadosClinicos almacen,IConfiguration configuration) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h && h.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase) ? h[7..].Trim():"";
    private async Task<IActionResult> Ejecutar(Func<int,Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl="private, no-store";
        HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_CERTIFICADO_TUTOR";
        if(await servicio.CuentaFirmaTutorAsync(Token) is not int cuenta)return Unauthorized(new{exito=false,mensaje="Tu sesión ha expirado."});
        try{return await accion(cuenta);}
        catch(MovilAccesoService.ErrorCertificadoTutor e){return BadRequest(new{exito=false,mensaje=e.Message,codigo=e.Codigo});}
    }
    [HttpGet]
    public Task<IActionResult> Estado()=>Ejecutar(async cuenta=>Ok(new{exito=true,mensaje="OK",datos=await servicio.EstadoCertificadoTutorAsync(cuenta,Request.IsHttps,FirmaAltaService.FirmaTutorDisponible(configuration))}));
    [HttpPost("validar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public Task<IActionResult> Validar([FromBody] MovilAccesoService.ValidacionCertificadoTutorRequest req)=>Ejecutar(async cuenta=>
    {
        if(!Request.IsHttps)return StatusCode(403,new{exito=false,mensaje="Se requiere HTTPS para validar el certificado."});
        var datos=await servicio.ValidarCertificadoTutorAsync(cuenta,req,almacen);
        return Ok(new{exito=true,mensaje="Contraseña, titular y vigencia confirmados. La confianza y revocación se validarán al firmar. Todavía no se ha firmado ni guardado.",datos});
    });
    [HttpPost("guardar")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public Task<IActionResult> Guardar([FromBody] MovilAccesoService.CredencialCertificadoTutor req)=>Ejecutar(async cuenta=>
    {
        if(!Request.IsHttps)return StatusCode(403,new{exito=false,mensaje="Se requiere HTTPS para gestionar el certificado."});
        await servicio.GuardarCertificadoTutorAsync(cuenta,req,almacen);
        return Ok(new{exito=true,mensaje="Certificado registrado. La confianza y revocación se comprobarán al firmar.",datos=await servicio.EstadoCertificadoTutorAsync(cuenta,true,FirmaAltaService.FirmaTutorDisponible(configuration))});
    });
    public sealed record EliminarRequest(Guid CertificadoId,bool Confirmar);
    [HttpPost("eliminar")]
    public Task<IActionResult> Eliminar([FromBody] EliminarRequest req)=>Ejecutar(async cuenta=>
    {
        if(!Request.IsHttps)return StatusCode(403,new{exito=false,mensaje="Se requiere HTTPS para gestionar el certificado."});
        if(!await servicio.EliminarCertificadoTutorAsync(cuenta,req.CertificadoId,Token,req.Confirmar))return Conflict(new{exito=false,codigo="MOVIL_CERTIFICADO_CAMBIO",mensaje="El certificado cambió o no se confirmó su eliminación."});
        return Ok(new{exito=true,mensaje="Certificado eliminado.",datos=await servicio.EstadoCertificadoTutorAsync(cuenta,true,FirmaAltaService.FirmaTutorDisponible(configuration))});
    });
}
