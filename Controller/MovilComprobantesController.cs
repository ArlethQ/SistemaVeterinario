using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Simetric.Models.Glogales;
using Simetric.Services;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas/{idVinculo:int}/comprobantes")]
public sealed class MovilComprobantesController(
    MovilAccesoService servicio,
    IAdmisionFacturacionService admisionService,
    FacturacionService facturacionService,
    NotaCreditoService notaCreditoService,
    IFacturaPdfService facturaPdfService,
    INotaCreditoPdfService notaCreditoPdfService) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h &&
        h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : "";

    private async Task<IActionResult> EjecutarAsync(
        int idVinculo, int? nhcl,
        Func<MovilAccesoService.AlcanceMovil, Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl = "private, no-store";
        var (sesion, alcance) = await servicio.AutorizarConsultaAsync(Token, idVinculo, nhcl);
        if (!sesion) return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });
        if (alcance is null) return NotFound(new { exito = false, mensaje = "No tienes acceso a estos datos." });
        return await accion(alcance);
    }

    [HttpGet]
    public Task<IActionResult> Listar(int idVinculo, [FromQuery] int? nhcl = null, [FromQuery] bool alcanceCliente=false) =>
        EjecutarAsync(idVinculo, alcanceCliente?null:nhcl, async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_COMPROBANTES";
            var (facturas, notasCredito) = await servicio.ObtenerComprobantesMovilAsync(a,nhcl,alcanceCliente);
            if(alcanceCliente) return Ok(new { exito = true, mensaje = "OK", alcanceCliente=1, idVinculo=a.IdVinculo, facturas, notasCredito });
            return Ok(new { exito = true, mensaje = "OK", alcanceMascota=2, nhcl, facturas, notasCredito });
        });

    private static string? AvisoPdf(MovilAccesoService.ComprobanteMovilAcceso info)
    {
        if(!info.Activa)return info.PdfAutorizado ? "ANULADA EN EL SISTEMA - CONSULTA HISTÓRICA" : "ANULADA EN EL SISTEMA - AUTORIZACIÓN SRI NO CONFIRMADA";
        if(!info.PdfAutorizado)return "VISTA PREVIA - AUTORIZACIÓN SRI NO CONFIRMADA";
        return info.Ambiente==1 ? "AMBIENTE DE PRUEBAS - SIN VALIDEZ FISCAL EN PRODUCCIÓN" : null;
    }

    [HttpGet("facturas/{codFactura:int}/pdf")]
    public Task<IActionResult> FacturaPdf(int idVinculo, int codFactura, [FromQuery] int? nhcl = null, [FromQuery] bool alcanceCliente=false) =>
        EjecutarAsync(idVinculo,alcanceCliente?null:nhcl,async a =>
        {
            var info=await servicio.ObtenerFacturaAutorizadaMovilAsync(a,codFactura,nhcl,alcanceCliente);
            if(info is null)return NotFound(new {exito=false,mensaje="Factura no encontrada para este vínculo."});
            // Consulta de solo lectura y PDF temporal en memoria. No reconstruir clave,
            // no regenerar XML, no escribir la factura ni contactar al SRI.
            var vista=await facturacionService.GetFacturaCompletaUsuarioAsync(info.Id,info.IdUsuario);
            if(vista?.Factura is null || vista.Emisor is null)return NotFound(new {exito=false,mensaje="No se pudo consultar el comprobante."});
            vista.Factura.Idempresa=a.IdEmpresa;
            vista.Emisor.IdEmpresa=a.IdEmpresa;
            if(!info.PdfAutorizado)
            {
                // Solo la copia en memoria; no guardar ni modificar el documento fiscal.
                vista.Factura.Autorizado=false;
                if(DocumentoAutorizacionHelper.EsEstadoAutorizado(vista.Factura.Estadoenviosri)) vista.Factura.Estadoenviosri="DATOS INCOMPLETOS";
                vista.Factura.Numautorizacion=null;
            }
            vista.Emisor.TipoAmbiente=info.Ambiente.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return File(facturaPdfService.GenerarPdfFacturaTemporal(vista,FormatoImpresionDocumento.A4,AvisoPdf(info)),"application/pdf",$"{(info.PdfAutorizado?"Factura":"VistaPrevia_Factura")}_{info.Numero}.pdf");
        });

    [HttpGet("notas-credito/{sec:int}/pdf")]
    public Task<IActionResult> NotaCreditoPdf(int idVinculo,int sec,[FromQuery] int? nhcl=null, [FromQuery] bool alcanceCliente=false) =>
        EjecutarAsync(idVinculo,alcanceCliente?null:nhcl,async a =>
        {
            var info=await servicio.ObtenerNotaCreditoAutorizadaMovilAsync(a,sec,nhcl,alcanceCliente);
            if(info is null)return NotFound(new {exito=false,mensaje="Nota de crédito no encontrada para este vínculo."});
            var vista=await notaCreditoService.GetNotaCreditoDetalleUsuarioAsync(info.Id,info.IdUsuario);
            if(vista?.NotaCredito is null || vista.Emisor is null)return NotFound(new {exito=false,mensaje="No se pudo consultar la nota de crédito."});
            vista.Emisor.IdEmpresa=a.IdEmpresa;
            if(!info.PdfAutorizado){vista.NotaCredito.Autorizado="0";vista.NotaCredito.NumAutorizacion=null;}
            vista.Emisor.TipoAmbiente=info.Ambiente.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return File(notaCreditoPdfService.GenerarPdfNotaCreditoTemporal(vista,FormatoImpresionDocumento.A4,AvisoPdf(info)),"application/pdf",$"{(info.PdfAutorizado?"NotaCredito":"VistaPrevia_NC")}_{info.Numero}.pdf");
        });

    [HttpGet("facturas/{codFactura:int}/xml")]
    public Task<IActionResult> FacturaXml(int idVinculo,int codFactura,[FromQuery] int? nhcl=null,[FromQuery] bool alcanceCliente=false) =>
        EjecutarAsync(idVinculo,alcanceCliente?null:nhcl,async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_FACTURA_XML";
            var info=await servicio.ObtenerFacturaAutorizadaMovilAsync(a,codFactura,nhcl,alcanceCliente);
            if(info is null)return NotFound(new {exito=false,mensaje="Factura no encontrada para este vínculo."});
            if(!info.PdfAutorizado)return Conflict(new {exito=false,mensaje="La factura todavía no tiene autorización SRI confirmada."});
            var bytes=await servicio.LeerXmlComprobanteMovilAsync(info,false);
            if(bytes is null)return NotFound(new {exito=false,mensaje="No se encontró el XML autorizado original del comprobante."});
            return File(bytes,"application/xml",$"Factura_{info.Numero}.xml");
        });

    [HttpGet("notas-credito/{sec:int}/xml")]
    public Task<IActionResult> NotaCreditoXml(int idVinculo,int sec,[FromQuery] int? nhcl=null,[FromQuery] bool alcanceCliente=false) =>
        EjecutarAsync(idVinculo,alcanceCliente?null:nhcl,async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion]="MOVIL_NC_XML";
            var info=await servicio.ObtenerNotaCreditoAutorizadaMovilAsync(a,sec,nhcl,alcanceCliente);
            if(info is null)return NotFound(new {exito=false,mensaje="Nota de crédito no encontrada para este vínculo."});
            if(!info.PdfAutorizado)return Conflict(new {exito=false,mensaje="La nota de crédito no tiene autorización SRI confirmada."});
            var bytes=await servicio.LeerXmlComprobanteMovilAsync(info,true);
            if(bytes is null)return NotFound(new {exito=false,mensaje="No se encontró el XML autorizado original del comprobante."});
            return File(bytes,"application/xml",$"NotaCredito_{info.Numero}.xml");
        });

    [HttpGet("consumos")]
    public Task<IActionResult> ListarConsumos(int idVinculo, [FromQuery] int? nhcl = null) =>
        EjecutarAsync(idVinculo,nhcl,async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_CONSUMOS";
            var ordenes = await admisionService.ObtenerOrdenesProformaMovilAsync(a.IdEmpresa, a.PaCodigo, nhcl);
            var consumos = await servicio.EnriquecerResumenConsumosMovilAsync(a, ordenes, admisionService);
            return Ok(new { exito = true, mensaje = "OK", consumos });
        });

    [HttpGet("consumos/{idOrden:int}")]
    public Task<IActionResult> DetalleConsumo(int idVinculo, int idOrden, [FromQuery] int? nhcl=null) =>
        EjecutarAsync(idVinculo,nhcl,async a =>
        {
            var proforma = await admisionService.ObtenerDetalleProformaMovilAsync(a.IdEmpresa, a.PaCodigo, idOrden);
            if (proforma is null || (nhcl.HasValue && proforma.Nhcl!=nhcl.Value))
                return NotFound(new { exito = false, mensaje = "Orden de consumo no encontrada." });

            var detalle = await servicio.ConstruirDetalleConsumoMovilAsync(a, proforma);
            return Ok(new { exito = true, mensaje = "OK", consumo = detalle });
        });

    [HttpGet("consumos/{idOrden:int}/pdf")]
    public Task<IActionResult> ConsumoPdf(int idVinculo,int idOrden,[FromQuery] int? nhcl=null) =>
        EjecutarAsync(idVinculo,nhcl,async a =>
        {
            var proforma = await admisionService.ObtenerDetalleProformaMovilAsync(a.IdEmpresa, a.PaCodigo, idOrden);
            if (proforma is null || (nhcl.HasValue && proforma.Nhcl!=nhcl.Value))
                return NotFound(new { exito = false, mensaje = "Orden de consumo no encontrada." });

            var (pdf, nombre) = await servicio.GenerarProformaMovilPdfAsync(a, proforma);
            return File(pdf, "application/pdf", nombre);
        });
}
