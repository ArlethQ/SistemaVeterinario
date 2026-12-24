using HosvetKardex.Web.Services;
using Simetric.ViewModels;

namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private string? RutaOriginalDemo(string id) => VistaPermitidaDemo(id) && RutasDemo.TryGetValue(id, out var ruta) ? "/demo/" + ruta : null;
    private DemoComprasAdaptador ComprasOriginalDemo => new()
    {
        Compras = () => Extra.Compras.Select(CompraOriginalDemo).ToList(),
        Cuentas = () => Extra.Compras.Select(CuentaCompraOriginalDemo).ToList(),
        Proveedores = ResumenProveedoresOriginalDemo,
        DetalleProveedor = DetalleProveedorOriginalDemo,
        Anular = AnularCompraOriginalDemo,
        Pagar = PagarComprasOriginalDemo,
        Ruta = RutaOriginalDemo
    };

    private CompraManualVM CompraOriginalDemo(CompraPrueba c) => new()
    {
        IdFactura = c.Id, NumeroDocumento = c.Numero, Proveedor = c.Proveedor,
        IdentificacionProveedor = IdentificacionProveedorDemo(c.Proveedor), FechaEmision = c.Fecha,
        FechaVencimiento = c.Vencimiento, FormaPago = c.Metodo, EstadoPago = c.Saldo == 0 ? "PAGADA" : "PENDIENTE",
        Estado = "ACTIVA", Origen = "DEMO", Observacion = c.Recibida ? "Recepción simulada" : "Pendiente de recepción",
        Subtotal = c.Costo * c.Cantidad, Iva = c.Iva, Total = c.Total, TotalPagado = c.Pagado, SaldoPendiente = c.Saldo,
        Detalles = [new() { Codigo = Folio(c.ProductoId), Descripcion = ProductoCompra(c.ProductoId), Cantidad = c.Cantidad,
            PrecioUnitario = c.Costo, Base = c.Cantidad * c.Costo, Iva = c.Iva, Total = c.Total }]
    };
    private string IdentificacionProveedorDemo(string proveedor) => Registros("proveedores").FirstOrDefault(p => p.Detalle == proveedor) is { } p ? Folio(p.Id) : proveedor;
    private CuentaPorPagarVM CuentaCompraOriginalDemo(CompraPrueba c) => new()
    {
        IdFactura = c.Id, NumeroDocumento = c.Numero, Proveedor = c.Proveedor,
        IdentificacionProveedor = IdentificacionProveedorDemo(c.Proveedor), FechaEmision = c.Fecha, FechaVencimiento = c.Vencimiento,
        Total = c.Total, TotalPagado = c.Pagado, SaldoPendiente = c.Saldo, Estado = c.Saldo == 0 ? "PAGADO" : c.Vencimiento.Date < DateTime.Today ? "VENCIDO" : "PENDIENTE",
        FechaUltimoPago = Extra.Pagos.Where(p => p.CompraId == c.Id).Select(p => (DateTime?)p.Fecha).Max()
    };
    private List<EstadoCuentaProveedorResumenVM> ResumenProveedoresOriginalDemo() => Extra.Compras.GroupBy(c => c.Proveedor).Select(g => new EstadoCuentaProveedorResumenVM
    {
        Proveedor = g.Key, IdentificacionProveedor = IdentificacionProveedorDemo(g.Key),
        TotalFacturado = g.Sum(c => c.Total), TotalPagado = g.Sum(c => c.Pagado), SaldoActual = g.Sum(c => c.Saldo),
        CuentasPendientes = g.Count(c => c.Saldo > 0), CuentasVencidas = g.Count(c => c.Saldo > 0 && c.Vencimiento.Date < DateTime.Today)
    }).ToList();
    private EstadoCuentaProveedorDetalleVM? DetalleProveedorOriginalDemo(string id)
    {
        var compras = Extra.Compras.Where(c => IdentificacionProveedorDemo(c.Proveedor) == id).ToList();
        if (compras.Count == 0) return null;
        var pagos = Extra.Pagos.Select((p, i) => (p, i)).Where(x => compras.Any(c => c.Id == x.p.CompraId))
            .Select(x => new CuentaPorPagarPagoVM { IdPago = x.i + 1, IdFactura = x.p.CompraId, FechaPago = x.p.Fecha,
                NumeroDocumento = compras.First(c => c.Id == x.p.CompraId).Numero, Monto = x.p.Valor, FormaPago = x.p.Metodo, Referencia = x.p.Referencia }).ToList();
        var movimientos = compras.Select(c => new EstadoCuentaMovimientoVM { Fecha = c.Fecha, Documento = c.Numero, Concepto = "Compra demo", Debito = c.Total, Tipo = "CARGO" })
            .Concat(pagos.Select(p => new EstadoCuentaMovimientoVM { Fecha = p.FechaPago, Documento = p.NumeroDocumento, Concepto = "Pago demo", Credito = p.Monto, Tipo = "PAGO-" + p.IdPago })).OrderBy(m => m.Fecha).ThenBy(m => m.Credito > 0).ToList();
        decimal saldo = 0;
        foreach (var m in movimientos) { saldo += m.Debito - m.Credito; m.Saldo = saldo; }
        return new() { Proveedor = compras[0].Proveedor, IdentificacionProveedor = id, SaldoActual = compras.Sum(c => c.Saldo),
            Cuentas = compras.Select(CuentaCompraOriginalDemo).ToList(), Pagos = pagos, Movimientos = movimientos };
    }
    private bool AnularCompraOriginalDemo(int id)
    {
        if (!VistaPermitidaDemo("miscompras")) return false;
        var c = Extra.Compras.FirstOrDefault(x => x.Id == id);
        if (c is null || c.Recibida || c.Pagado > 0 || Extra.Documentos.Any(d => d.Sustento == c.Numero)) return false;
        Extra.Compras.Remove(c);
        Extra.Libro.Add(new(DateTime.Today, "Anulación " + c.Numero, "2.01.01", "1.01.04", c.Total));
        Registrar("Compra demo anulada " + c.Numero);
        return true;
    }
    private bool PagarComprasOriginalDemo(IReadOnlyDictionary<int, decimal> pagos, string metodo, string referencia, string observacion)
    {
        if (!VistaPermitidaDemo("registrarpago")) return false;
        var positivos = pagos.Where(p => p.Value > 0).ToArray();
        if (positivos.Length == 0 || positivos.Any(p => !Extra.Compras.Any(c => c.Id == p.Key && p.Value <= c.Saldo))) return false;
        foreach (var p in positivos)
        {
            var c = Extra.Compras.First(x => x.Id == p.Key);
            c.Pagado += p.Value;
            Extra.Pagos.Add(new(c.Id, DateTime.Now, p.Value, metodo, referencia));
            Extra.Libro.Add(new(DateTime.Today, "Pago " + c.Numero, "2.01.01", metodo == "Efectivo" ? "1.01.01" : "1.01.02", p.Value));
            Registrar("Pago de compra demo " + c.Numero);
        }
        return true;
    }
}
