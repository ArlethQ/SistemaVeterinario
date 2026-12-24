using Simetric.ViewModels;

namespace HosvetKardex.Web.Services;

// Explicit adapter supplied only by the authorized demo host. Never resolves live services.
public sealed class DemoComprasAdaptador
{
    public required Func<List<CompraManualVM>> Compras { get; init; }
    public required Func<List<CuentaPorPagarVM>> Cuentas { get; init; }
    public required Func<List<EstadoCuentaProveedorResumenVM>> Proveedores { get; init; }
    public required Func<string, EstadoCuentaProveedorDetalleVM?> DetalleProveedor { get; init; }
    public required Func<int, bool> Anular { get; init; }
    public required Func<IReadOnlyDictionary<int, decimal>, string, string, string, bool> Pagar { get; init; }
    public required Func<string, string?> Ruta { get; init; }
}
