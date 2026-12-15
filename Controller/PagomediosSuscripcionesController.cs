using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController, AllowAnonymous, IgnoreAntiforgeryToken, RequestSizeLimit(32768)]
[Route("api/pagomedios/notificacion-suscripcion")]
public sealed class PagomediosSuscripcionesController(SuscripcionesService suscripciones) : ControllerBase
{
    [HttpGet, HttpPost]
    public async Task<IActionResult> Confirmar([FromQuery] string? purchase, CancellationToken ct)
    {
        if (!Guid.TryParseExact(purchase,"N",out var id)) return BadRequest();
        await suscripciones.ConfirmarAsync(id,ct);
        return Redirect($"/registro?compra={id:N}");
    }
}
