using System.Text.Json;
using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.DTOs;
using Simetric.Models;
using Simetric.Services;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[RequestSizeLimit(32 * 1024)]
[Route("api/pagomedios/notificacion-compra-documentos")]
public sealed class PagomediosRecargasController(
    IDbContextFactory<AppDbContext> dbFactory,
    RecargasDocumentosService recargas,
    PagoService pagos,
    NumericaBackOfficeService numericaBackOffice,
    ILogger<PagomediosRecargasController> logger) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get([FromQuery] int uid, [FromQuery] string? purchase, CancellationToken cancellationToken) =>
        ProcesarAsync(uid, purchase, cancellationToken);

    [HttpPost]
    public async Task<IActionResult> Post([FromQuery] int uid, [FromQuery] string? purchase, CancellationToken cancellationToken)
    {
        if (uid > 0 && !string.IsNullOrEmpty(purchase))
            return await ProcesarAsync(uid, purchase, cancellationToken);

        string? valor;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(cancellationToken);
            valor = form["customValue"].FirstOrDefault() ?? form["custom_value"].FirstOrDefault();
        }
        else
        {
            try
            {
                using var documento = await JsonDocument.ParseAsync(Request.Body, cancellationToken: cancellationToken);
                valor = LeerCustomValue(documento.RootElement);
                if (valor is null && documento.RootElement.ValueKind == JsonValueKind.Object &&
                    documento.RootElement.TryGetProperty("data", out var data))
                    valor = LeerCustomValue(data);
            }
            catch (JsonException)
            {
                return BadRequest("La notificación de pago no contiene datos válidos.");
            }
        }

        int.TryParse(Segmento(valor, "user"), out uid);
        return await ProcesarAsync(uid, Segmento(valor, "purchase"), cancellationToken);
    }

    private async Task<IActionResult> ProcesarAsync(int idTitular, string? compraId, CancellationToken cancellationToken)
    {
        if (idTitular <= 0 || !Guid.TryParseExact(compraId, "N", out var identificador))
            return Volver(null);

        compraId = identificador.ToString("N");
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var cuentas = await db.CuentasDocumentosEmpresa.FromSqlInterpolated($"""
            SELECT c.* FROM dbo.EMPRESA_CUENTA_DOCUMENTOS c
            JOIN dbo.EMPRESA e ON e.idEmpresa = c.IdEmpresa AND e.estado = 1
            WHERE EXISTS (SELECT 1 FROM OPENJSON(c.HistorialComprasDocumentosJson) j
                WHERE COALESCE(JSON_VALUE(j.value, '$.id'), JSON_VALUE(j.value, '$.Id')) = {compraId}
                  AND TRY_CONVERT(int, COALESCE(JSON_VALUE(j.value, '$.idTitular'), JSON_VALUE(j.value, '$.IdTitular'))) = {idTitular})
            """).AsNoTracking().Take(2).ToListAsync(cancellationToken);
        if (cuentas.Count != 1) return Volver(compraId);
        var historial = cuentas[0].HistorialComprasDocumentosJson;
        var compra = BuscarCompra(historial, compraId, idTitular);
        if (compra is null || compra.IdEmpresa != cuentas[0].IdEmpresa)
            return Volver(compraId);

        var confirmacion = compra.SaldoAplicado ? null : await pagos.ConfirmarRecargaAsync(
            compra.DescripcionPagomedios!, compra.CustomValue!, compra.MontoTotal);
        if (!compra.SaldoAplicado && confirmacion is null)
            return Volver(compraId);

        var venta = await recargas.ActualizarCuentaAsync(cuentas[0].IdEmpresa, async (contexto, cuenta) =>
        {
            var items = RecargasDocumentosService.LeerHistorial(cuenta.HistorialComprasDocumentosJson);
            var actual = items.FirstOrDefault(item => EsCompraEnLinea(item, compraId, idTitular));
            if (actual is null || actual.IdEmpresa != compra.IdEmpresa || actual.MontoTotal != compra.MontoTotal ||
                actual.DescripcionPagomedios != compra.DescripcionPagomedios || actual.CustomValue != compra.CustomValue)
                return null;

            var empresa = await contexto.EContaxEmpresas.Where(e => e.IdEmpresa == actual.IdEmpresa && e.Estado)
                .Select(e => e.Nombre).FirstOrDefaultAsync(cancellationToken);
            if (empresa is null) return null;

            if (!actual.SaldoAplicado)
            {
                if (confirmacion?.Uuid is not Guid uuid || (!actual.EsIlimitado && actual.Documentos <= 0)) return null;

                var aplicado = await PagomediosControl.AplicarAsync(contexto, new PagomediosControlDatos(
                    identificador, "Recarga", actual.IdEmpresa, pagos.ModoControl, actual.MontoTotal,
                    actual.DescripcionPagomedios!, actual.CustomValue!), uuid,
                    confirmacion.Reference ?? confirmacion.AuthorizationCode, cancellationToken);
                if (!aplicado) throw new InvalidOperationException("El control ya registra el pago; revisa la compra antes de acreditar.");

                actual.Reference = confirmacion.Reference;
                actual.AuthorizationCode = confirmacion.AuthorizationCode;
                RecargasDocumentosService.Acreditar(cuenta, actual, DateTime.Now);
                RecargasDocumentosService.GuardarHistorial(cuenta, items);
            }

            return new ReporteVentaBackOffice
            {
                Cliente = Cortar(string.IsNullOrWhiteSpace(actual.EmailDestino) ? empresa : $"{empresa} | {actual.EmailDestino}", 150),
                Producto = "E-FORVETS",
                PlanPaquete = actual.EsIlimitado ? "Ilimitados durante 1 año" : $"{actual.Documentos} documentos",
                Valor = actual.MontoTotal,
                Fecha = actual.Fecha,
                Canal = "Web Veterinaria",
                Vendedor = "Pago en línea",
                Estado = "pagada",
                FormaPago = "DeUna",
                Observacion = Cortar($"Compra #{compraId} | Empresa {actual.IdEmpresa} | Ref: {actual.Reference} / {actual.AuthorizationCode}", 500)
            };
        }, cancellationToken);

        if (venta is null) return Volver(compraId);

        try
        {
            await numericaBackOffice.RegistrarVentaAsync(venta, cancellationToken, $"Compra #{compraId} | ");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "La recarga {CompraId} se acreditó, pero quedó pendiente su registro en BackOffice.", compraId);
            if (HttpMethods.IsPost(Request.Method)) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return Volver(compraId, aprobada: true);
    }

    private static CompraDocumentosHistorialItem? BuscarCompra(string? historial, string compraId, int titular) =>
        RecargasDocumentosService.LeerHistorial(historial).FirstOrDefault(item => EsCompraEnLinea(item, compraId, titular));

    private static bool EsCompraEnLinea(CompraDocumentosHistorialItem item, string compraId, int titular) =>
        item.Id == compraId && item.IdEmpresa is > 0 && item.IdTitular == titular && item.MontoTotal > 0 &&
        item.FormaPago == "DeUna" && !string.IsNullOrWhiteSpace(item.DescripcionPagomedios) &&
        !string.IsNullOrWhiteSpace(item.CustomValue);

    private IActionResult Volver(string? compra, bool aprobada = false) => Redirect(
        $"/contabilidad/compra-documentos?estado={(aprobada ? "aprobado" : "pendiente")}&purchase={Uri.EscapeDataString(compra ?? string.Empty)}");

    private static string Cortar(string valor, int maximo) => valor.Length <= maximo ? valor : valor[..maximo];

    private static string? Segmento(string? valor, string clave) => valor?
        .Split('|', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Split(':', 2))
        .FirstOrDefault(x => x.Length == 2 && x[0].Equals(clave, StringComparison.OrdinalIgnoreCase))?[1];

    private static string? LeerCustomValue(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object) return null;
        foreach (var propiedad in json.EnumerateObject())
            if ((propiedad.Name.Equals("customValue", StringComparison.OrdinalIgnoreCase) || propiedad.NameEquals("custom_value")) &&
                propiedad.Value.ValueKind == JsonValueKind.String)
                return propiedad.Value.GetString();
        return null;
    }
}
