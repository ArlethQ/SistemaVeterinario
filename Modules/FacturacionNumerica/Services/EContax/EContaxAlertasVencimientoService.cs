using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace Simetric.Services.EContax;

public sealed class AlertaVencimientoItemDto
{
    public string Tipo { get; set; } = "VENTA"; // VENTA | COMPRA
    public int IdDocumento { get; set; }
    public string NumeroDocumento { get; set; } = string.Empty;
    public string Tercero { get; set; } = string.Empty;
    public DateTime FechaVencimiento { get; set; }
    public int DiasRestantes { get; set; }
    public decimal SaldoPendiente { get; set; }
    public bool EstaVencida => DiasRestantes < 0;
}

public sealed class ResumenAlertasVencimientoDto
{
    public int DiasAnticipacion { get; set; } = 5;
    public List<AlertaVencimientoItemDto> VentasPorVencer { get; set; } = [];
    public List<AlertaVencimientoItemDto> ComprasPorVencer { get; set; } = [];
    public int TotalAlertas => VentasPorVencer.Count + ComprasPorVencer.Count;
    public decimal TotalMontoVentas => VentasPorVencer.Sum(x => x.SaldoPendiente);
    public decimal TotalMontoCompras => ComprasPorVencer.Sum(x => x.SaldoPendiente);
}

public sealed class EContaxAlertasVencimientoService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly EContaxConfigContribuyenteService _configContribuyente;

    public EContaxAlertasVencimientoService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService,
        EContaxConfigContribuyenteService configContribuyente)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _configContribuyente = configContribuyente;
    }

    public async Task<ResumenAlertasVencimientoDto> ObtenerAlertasAsync(int userId)
    {
        var resumen = new ResumenAlertasVencimientoDto();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var actor = await _tenantService.GetContextAsync(db, userId);
            var cfg = await _configContribuyente.ObtenerPorEmpresaAsync(actor.IdEmpresa);
            var dias = Math.Clamp(cfg.DiasAlertaVencimiento, 1, 60);
            resumen.DiasAnticipacion = dias;

            var hoy = DateTime.Today;
            var limite = hoy.AddDays(dias);

            // 1. Facturas de Venta pendientes con vencimiento próximo o vencidas
            var ventas = await (from f in db.Facturas.AsNoTracking()
                                join c in db.Clientes.AsNoTracking() on f.Codclientes equals c.Codcliente into cj
                                from cli in cj.DefaultIfEmpty()
                                where f.Idempresa == actor.IdEmpresa
                                      && f.Estado == true
                                      && f.Fechavence != null
                                      && f.Fechavence <= limite
                                      && (f.Estadopago == null || f.Estadopago != "PAGADA" && f.Estadopago != "CANCELADA")
                                      && (f.Valortotal ?? 0m) > 0m
                                orderby f.Fechavence
                                select new
                                {
                                    f.Codfactura,
                                    f.Numfactura,
                                    FechaVence = f.Fechavence!.Value,
                                    Total = f.Valortotal ?? 0m,
                                    Nombre = cli != null
                                        ? (!string.IsNullOrWhiteSpace(cli.Nombrerazonsocial) ? cli.Nombrerazonsocial : $"{cli.Nombres} {cli.Apellidos}".Trim())
                                        : "Cliente"
                                })
                                .Take(50)
                                .ToListAsync();

            if (ventas.Count > 0)
            {
                var idsVentas = ventas.Select(v => v.Codfactura).ToList();
                var abonosPorVenta = await db.Abonos.AsNoTracking()
                    .Where(a => a.codFactura != null && idsVentas.Contains(a.codFactura.Value) && (a.estado == null || a.estado == true))
                    .GroupBy(a => a.codFactura!.Value)
                    .Select(g => new { Id = g.Key, Pagado = g.Sum(x => x.abono ?? 0m) })
                    .ToDictionaryAsync(x => x.Id, x => x.Pagado);

                foreach (var v in ventas)
                {
                    var pagado = abonosPorVenta.GetValueOrDefault(v.Codfactura);
                    var saldo = Math.Round(v.Total - pagado, 2);
                    if (saldo <= 0.01m) continue;

                    resumen.VentasPorVencer.Add(new AlertaVencimientoItemDto
                    {
                        Tipo = "VENTA",
                        IdDocumento = v.Codfactura,
                        NumeroDocumento = v.Numfactura ?? $"FAC-{v.Codfactura}",
                        Tercero = v.Nombre,
                        FechaVencimiento = v.FechaVence.Date,
                        DiasRestantes = (v.FechaVence.Date - hoy).Days,
                        SaldoPendiente = saldo
                    });
                }
            }

            // 2. Facturas de Compra pendientes con vencimiento próximo o vencidas
            var compras = await (from f in db.ComprasFacturas.AsNoTracking()
                                 join c in db.Clientes.AsNoTracking() on f.CodClientes equals c.Codcliente into cj
                                 from prov in cj.DefaultIfEmpty()
                                 where f.IdEmpresa == actor.IdEmpresa
                                       && f.Estado == true
                                       && f.FechaVence != null
                                       && f.FechaVence <= limite
                                       && (f.ValorTotal ?? 0m) > 0m
                                       && (f.TipoPago == "19" || (f.TiempoCredito ?? 0) > 0)
                                 orderby f.FechaVence
                                 select new
                                 {
                                     f.CodFactura,
                                     f.NumFactura,
                                     FechaVence = f.FechaVence!.Value,
                                     Total = f.ValorTotal ?? 0m,
                                     Nombre = prov != null
                                         ? (!string.IsNullOrWhiteSpace(prov.Nombrerazonsocial) ? prov.Nombrerazonsocial : $"{prov.Nombres} {prov.Apellidos}".Trim())
                                         : "Proveedor"
                                 })
                                 .Take(50)
                                 .ToListAsync();

            if (compras.Count > 0)
            {
                var idsCompras = compras.Select(c => c.CodFactura).ToList();
                var pagosPorCompra = await db.CuentasPorPagarPagos.AsNoTracking()
                    .Where(p => idsCompras.Contains(p.CodFactura))
                    .GroupBy(p => p.CodFactura)
                    .Select(g => new { Id = g.Key, Pagado = g.Sum(x => x.Monto) })
                    .ToDictionaryAsync(x => x.Id, x => x.Pagado);

                foreach (var c in compras)
                {
                    var pagado = pagosPorCompra.GetValueOrDefault(c.CodFactura);
                    var saldo = Math.Round(c.Total - pagado, 2);
                    if (saldo <= 0.01m) continue;

                    resumen.ComprasPorVencer.Add(new AlertaVencimientoItemDto
                    {
                        Tipo = "COMPRA",
                        IdDocumento = c.CodFactura,
                        NumeroDocumento = c.NumFactura ?? $"COMP-{c.CodFactura}",
                        Tercero = c.Nombre,
                        FechaVencimiento = c.FechaVence.Date,
                        DiasRestantes = (c.FechaVence.Date - hoy).Days,
                        SaldoPendiente = saldo
                    });
                }
            }
        }
        catch
        {
            // No interrumpir el panel principal si faltan tablas o contexto contable
        }

        return resumen;
    }
}
