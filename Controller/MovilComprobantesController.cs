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
    NotaCreditoService notaCreditoService) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h &&
        h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : "";

    private async Task<IActionResult> EjecutarAsync(
        int idVinculo,
        Func<MovilAccesoService.AlcanceMovil, Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl = "private, no-store";
        var (sesion, alcance) = await servicio.AutorizarConsultaAsync(Token, idVinculo, null);
        if (!sesion) return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });
        if (alcance is null) return NotFound(new { exito = false, mensaje = "No tienes acceso a estos datos." });
        return await accion(alcance);
    }

    [HttpGet]
    public Task<IActionResult> Listar(int idVinculo) =>
        EjecutarAsync(idVinculo, async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_COMPROBANTES";
            var (facturas, notasCredito) = await servicio.ObtenerComprobantesMovilAsync(a);
            return Ok(new { exito = true, mensaje = "OK", facturas, notasCredito });
        });

    [HttpGet("facturas/{codFactura:int}/pdf")]
    public Task<IActionResult> FacturaPdf(int idVinculo, int codFactura) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var info = await servicio.ObtenerFacturaAutorizadaMovilAsync(a, codFactura);
            if (info is null) return NotFound(new { exito = false, mensaje = "Factura no encontrada." });

            var pdfUrl = await facturacionService.AsegurarPdfFacturaUsuarioAsync(
                info.Value.Id,
                info.Value.IdUsuario,
                FormatoImpresionDocumento.A4);

            var ruta = servicio.ResolverRutaPdfComprobante(pdfUrl, info.Value.Id);
            if (ruta is null)
                return NotFound(new { exito = false, mensaje = "No se pudo generar el PDF de la factura." });

            return PhysicalFile(ruta, "application/pdf", $"Factura_{info.Value.Numero}.pdf");
        });

    [HttpGet("notas-credito/{sec:int}/pdf")]
    public Task<IActionResult> NotaCreditoPdf(int idVinculo, int sec) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var info = await servicio.ObtenerNotaCreditoAutorizadaMovilAsync(a, sec);
            if (info is null) return NotFound(new { exito = false, mensaje = "Nota de crédito no encontrada." });

            var pdfUrl = await notaCreditoService.AsegurarPdfNotaCreditoUsuarioAsync(
                info.Value.Id,
                info.Value.IdUsuario,
                FormatoImpresionDocumento.A4);

            var ruta = servicio.ResolverRutaPdfComprobante(pdfUrl);
            if (ruta is null)
                return NotFound(new { exito = false, mensaje = "No se pudo generar el PDF de la nota de crédito." });

            return PhysicalFile(ruta, "application/pdf", $"NotaCredito_{info.Value.Numero}.pdf");
        });

    [HttpGet("consumos")]
    public Task<IActionResult> ListarConsumos(int idVinculo, [FromQuery] int? nhcl = null) =>
        EjecutarAsync(idVinculo, async a =>
        {
            HttpContext.Items[ErrorApiMovil.Operacion] = "MOVIL_CONSUMOS";
            var ordenes = await admisionService.ObtenerOrdenesProformaMovilAsync(a.IdEmpresa, a.PaCodigo, nhcl);
            var consumos = await servicio.EnriquecerResumenConsumosMovilAsync(a, ordenes, admisionService);
            return Ok(new { exito = true, mensaje = "OK", consumos });
        });

    [HttpGet("consumos/{idOrden:int}")]
    public Task<IActionResult> DetalleConsumo(int idVinculo, int idOrden) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var proforma = await admisionService.ObtenerDetalleProformaMovilAsync(a.IdEmpresa, a.PaCodigo, idOrden);
            if (proforma is null)
                return NotFound(new { exito = false, mensaje = "Orden de consumo no encontrada." });

            var detalle = await servicio.ConstruirDetalleConsumoMovilAsync(a, proforma);
            return Ok(new { exito = true, mensaje = "OK", consumo = detalle });
        });

    [HttpGet("consumos/{idOrden:int}/pdf")]
    public Task<IActionResult> ConsumoPdf(int idVinculo, int idOrden) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var proforma = await admisionService.ObtenerDetalleProformaMovilAsync(a.IdEmpresa, a.PaCodigo, idOrden);
            if (proforma is null)
                return NotFound(new { exito = false, mensaje = "Orden de consumo no encontrada." });

            var (pdf, nombre) = await servicio.GenerarProformaMovilPdfAsync(a, proforma);
            return File(pdf, "application/pdf", nombre);
        });
}
