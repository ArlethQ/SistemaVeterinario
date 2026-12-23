using Simetric.DTOs;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;
using Simetric.ViewModels;
using Simetric.Services.EContax;

namespace Simetric.Services;

public sealed class FacturaCompraManualService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly EContaxContabilidadService? _contabilidadService;

    public FacturaCompraManualService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService,
        EContaxContabilidadService? contabilidadService = null)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _contabilidadService = contabilidadService;
    }

    public async Task<int> GuardarAsync(int idUsuario, FacturaCompraManualVM modelo, bool registrarProveedor = false)
    {
        if (!modelo.EsDeducible.HasValue)
            throw new InvalidOperationException("Selecciona si la factura de compra es deducible.");

        if (string.IsNullOrWhiteSpace(modelo.RucProveedor) || string.IsNullOrWhiteSpace(modelo.Proveedor))
            throw new InvalidOperationException("Selecciona un proveedor del CRUD de proveedores.");
        if (modelo.FechaEmision == default || modelo.FechaEmision.Date > DateTime.Today)
            throw new InvalidOperationException("La fecha de emisión debe ser válida y no puede ser futura.");

        var ruc = SoloDigitos(modelo.RucProveedor);
        if (ruc.Length is not (10 or 13))
            throw new InvalidOperationException("La identificación del proveedor debe tener 10 o 13 dígitos.");
        if (string.IsNullOrWhiteSpace(modelo.FormaPago))
            throw new InvalidOperationException("Selecciona la forma de pago.");
        if (modelo.EsCredito && modelo.PlazoCredito <= 0)
            throw new InvalidOperationException("Ingresa un plazo de crédito mayor a cero.");
        if (modelo.Detalles.Count == 0 || modelo.Detalles.Any(x =>
            string.IsNullOrWhiteSpace(x.Descripcion) ||
            x.Cantidad <= 0 ||
            x.PrecioUnitario < 0 ||
            x.Descuento < 0 ||
            x.Descuento > x.Cantidad * x.PrecioUnitario ||
            x.Tarifa is not (0 or 5 or 8 or 12 or 15)))
            throw new InvalidOperationException("Agrega al menos un detalle válido a la factura.");
        if (modelo.Total <= 0m)
            throw new InvalidOperationException("La factura debe tener un total mayor a cero.");

        var clave = $"MANUAL-COMPRA-{Guid.NewGuid():N}";
        var contexto = await _tenantService.GetContextAsync(idUsuario);
        modelo.IdEmpresa = contexto.IdEmpresa;
        modelo.IdSucursal ??= contexto.IdSucursal;
        await using var context = await _dbFactory.CreateDbContextAsync();
        if (!await context.EContaxSucursales.AnyAsync(x => x.IdEmpresa == modelo.IdEmpresa && x.IdSucursal == modelo.IdSucursal && x.Estado))
            throw new UnauthorizedAccessException("Sucursal no autorizada.");
        if (modelo.CodEmisor is > 0 && !await context.Emisores.AnyAsync(e => e.Codigo == modelo.CodEmisor && e.IdEmpresa == modelo.IdEmpresa && e.Estado && !e.EsEmisorSistema))
            throw new UnauthorizedAccessException("Emisor no autorizado.");
        var proveedorPrevio = await BuscarProveedorPorRucAsync(context, idUsuario, modelo.IdEmpresa, ruc);
        if (proveedorPrevio is not null && proveedorPrevio.estado != true)
            throw new InvalidOperationException("El proveedor está inactivo. Actívalo en el catálogo de proveedores.");
        if (proveedorPrevio is null && !registrarProveedor)
            throw new ProveedorCompraNoRegistradoException();

        return await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var intento = await _dbFactory.CreateDbContextAsync();
            await using var transaccion = await intento.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var facturaGuardada = await intento.ComprasFacturas
                .Where(x => x.CodClave == clave && x.Usuario == idUsuario)
                .Select(x => (int?)x.CodFactura)
                .FirstOrDefaultAsync();
            if (facturaGuardada.HasValue)
                return facturaGuardada.Value;

            var id = await GuardarManualAsync(intento, idUsuario, modelo, ruc, clave, registrarProveedor);
            await transaccion.CommitAsync();

            if (_contabilidadService is not null)
            {
                try
                {
                    await _contabilidadService.RegistrarAsientoCompraAsync(
                        idUsuario,
                        "COMPRAS",
                        id,
                        $"COMP-{id}",
                        modelo.FechaEmision,
                        modelo.Subtotal,
                        modelo.Iva,
                        modelo.Total,
                        esInventario: false,
                        identificacionProveedor: ruc,
                        nombreProveedor: modelo.Proveedor);
                }
                catch { }
            }

            return id;
        });
    }

    private static async Task<int> GuardarManualAsync(
        AppDbContext context, int idUsuario, FacturaCompraManualVM modelo, string ruc, string clave, bool registrarProveedor)
    {
        var proveedor = await BuscarProveedorPorRucAsync(context, idUsuario, modelo.IdEmpresa, ruc);
        if (proveedor is not null && proveedor.estado != true)
            throw new InvalidOperationException("El proveedor está inactivo. Actívalo en el catálogo de proveedores.");
        if (proveedor is null && !registrarProveedor)
            throw new ProveedorCompraNoRegistradoException();

        var cliente = await context.Clientes.FirstOrDefaultAsync(x => x.Numeroidentificacion == ruc && x.Idempresa == modelo.IdEmpresa && x.Usuario == idUsuario);
        if (proveedor is null)
            cliente = await AsegurarProveedorYClienteAsync(context, idUsuario, ruc, modelo, soloUsuario: false);
        else if (cliente == null)
            cliente = await CrearClienteDesdeModeloAsync(context, idUsuario, ruc, modelo, incluirEmpresaYSucursal: true);

        var serie = "MANUAL";
        var numero = DateTime.Now.ToString("yyyyMMddHHmmssfff");
        var duplicada = await context.ComprasFacturas.AnyAsync(x =>
            x.Usuario == idUsuario && x.CodDocumento == "01" && (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
            x.Serie == serie && x.NumFactura == numero && x.CodClientes == cliente.Codcliente && x.Estado == true);
        if (duplicada)
            throw new InvalidOperationException("La factura de compra ya está registrada para este proveedor.");

        var total = modelo.Total;
        var esCredito = modelo.EsCredito;
        var compra = new ComprasFactura
        {
            CodClave = clave,
            CodClientes = cliente.Codcliente,
            IdEmpresa = modelo.IdEmpresa is > 0 ? modelo.IdEmpresa : null,
            IdSucursal = modelo.IdSucursal is > 0 ? modelo.IdSucursal : null,
            FchAutorizacion = modelo.FechaEmision.Date,
            NumFactura = numero,
            CodDocumento = "01",
            Subtotal = modelo.Subtotal,
            Subtotal0 = modelo.Detalles.Where(x => x.Tarifa == 0).Sum(x => x.Base),
            Subtotal12 = modelo.Detalles.Where(x => x.Tarifa == 12).Sum(x => x.Base),
            Iva = modelo.Iva,
            ValorTotal = total,
            FechaVence = esCredito ? modelo.FechaEmision.Date.AddDays(Math.Max(modelo.PlazoCredito, 1)) : modelo.FechaEmision.Date,
            Usuario = idUsuario,
            Autorizado = "1",
            EsDeducible = modelo.EsDeducible,
            Mensaje = string.IsNullOrWhiteSpace(modelo.Observacion)
                ? "Factura de compra registrada manualmente; no se envía al SRI."
                : modelo.Observacion.Trim(),
            Serie = serie,
            TipoPago = esCredito ? "20" : (string.IsNullOrWhiteSpace(modelo.FormaPago) ? "20" : modelo.FormaPago),
            TiempoCredito = esCredito ? Math.Max(modelo.PlazoCredito, 1) : 0,
            Estado = true,
            TipoDocumento = "COM",
            EstadoEnvioSRI = "NO APLICA",
            FechaRegistro = DateTime.Now,
            ValorApagar = esCredito ? total : 0m,
            EstadoPago = esCredito ? "PENDIENTE" : "PAGADO",
            FechaCancelado = esCredito ? null : DateOnly.FromDateTime(DateTime.Today),
            Contabilizado = false,
            Inventario = false
        };

        context.ComprasFacturas.Add(compra);
        await context.SaveChangesAsync();

        foreach (var detalle in modelo.Detalles)
        {
            context.ComprasDetalleFac.Add(new ComprasDetalleFac
            {
                CodFactura = compra.CodFactura,
                CodProducto = 0,
                CodPrincipal = detalle.Codigo.Trim(),
                CantProducto = detalle.Cantidad,
                DescripProducto = detalle.Descripcion.Trim(),
                PrecioProducto = detalle.PrecioUnitario,
                Descuento = detalle.Descuento,
                ValorTProducto = detalle.Base,
                ValorIVA = detalle.Iva,
                ValorTotal = detalle.Base + detalle.Iva,
                PorImp = (int)detalle.Tarifa,
                Tarifa = (int)detalle.Tarifa,
                Inventariado = false,
                Observacion = string.IsNullOrWhiteSpace(detalle.Detalle) ? "Factura de compra manual" : detalle.Detalle.Trim()
            });
        }

        await context.SaveChangesAsync();
        return compra.CodFactura;
    }

    public async Task<List<CompraManualVM>> ListarAsync(int idUsuario, bool incluirAnuladas = true, int? sucursalId = null)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var compras = await CargarCabecerasAsync(context, idUsuario, incluirAnuladas, sucursalId);
        var ids = compras.Select(x => x.IdFactura).ToList();
        var pagos = ids.Count == 0
            ? new Dictionary<int, decimal>()
            : await context.CuentasPorPagarPagos.AsNoTracking()
                .Where(x => x.Estado && ids.Contains(x.CodFactura))
                .GroupBy(x => x.CodFactura)
                .Select(x => new { x.Key, Total = x.Sum(p => p.Monto) })
                .ToDictionaryAsync(x => x.Key, x => x.Total);

        foreach (var compra in compras)
        {
            var pagosRegistrados = pagos.GetValueOrDefault(compra.IdFactura);
            compra.TotalPagado = compra.SaldoPendiente <= 0m && compra.EstadoPago.Contains("PAG", StringComparison.OrdinalIgnoreCase)
                ? compra.Total
                : pagosRegistrados;
            compra.SaldoPendiente = compra.Estado == "ANULADA" ? 0m : Math.Max(compra.SaldoPendiente - pagosRegistrados, 0m);
        }

        return compras;
    }

    public async Task<CompraManualVM?> ObtenerAsync(int idUsuario, int idFactura)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var compra = (await CargarCabecerasAsync(context, idUsuario, incluirAnuladas: true))
            .FirstOrDefault(x => x.IdFactura == idFactura);
        if (compra == null)
            return null;

        compra.Detalles = await context.ComprasDetalleFac.AsNoTracking()
            .Where(x => x.CodFactura == idFactura)
            .OrderBy(x => x.CodLinea)
            .Select(x => new CompraManualDetalleVM
            {
                Codigo = x.CodPrincipal ?? "",
                Descripcion = x.DescripProducto ?? "",
                Detalle = x.Observacion ?? "",
                Cantidad = x.CantProducto ?? 0m,
                PrecioUnitario = x.PrecioProducto ?? 0m,
                Descuento = x.Descuento ?? 0m,
                Base = x.ValorTProducto ?? 0m,
                Iva = x.ValorIVA ?? 0m,
                Total = x.ValorTotal ?? 0m,
                Tarifa = x.Tarifa ?? 0
            })
            .ToListAsync();
        return compra;
    }

    public async Task<bool> AnularAsync(int idUsuario, int idFactura)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var compra = await context.ComprasFacturas.FirstOrDefaultAsync(x =>
            x.CodFactura == idFactura &&
            x.Usuario == idUsuario &&
            x.CodDocumento == "01" &&
            (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
            x.CodClave != null && x.CodClave.StartsWith("MANUAL-COMPRA-") &&
            x.Estado == true);
        if (compra == null)
            return false;

        var tienePagos = await context.CuentasPorPagarPagos.AnyAsync(x => x.CodFactura == idFactura && x.Estado && x.Monto > 0m);
        if (tienePagos)
            throw new InvalidOperationException("No se puede anular una compra que ya tiene pagos registrados.");

        compra.Estado = false;
        compra.EstadoPago = "ANULADO";
        compra.ValorApagar = 0m;
        compra.FechaCancelado = null;
        compra.Mensaje = "Factura de compra manual anulada; no se envía al SRI.";
        await context.SaveChangesAsync();
        return true;
    }

    private static async Task<List<CompraManualVM>> CargarCabecerasAsync(AppDbContext context, int idUsuario, bool incluirAnuladas, int? sucursalId = null)
    {
        var comprasQuery = context.ComprasFacturas.AsNoTracking()
            .Where(x => x.Usuario == idUsuario &&
                x.CodDocumento == "01" &&
                (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
                x.CodClave != null && x.CodClave.StartsWith("MANUAL-COMPRA-"));
        if (sucursalId is > 0)
            comprasQuery = comprasQuery.Where(x => x.IdSucursal == sucursalId.Value || x.IdSucursal == null);
        if (!incluirAnuladas)
            comprasQuery = comprasQuery.Where(x => x.Estado == true);

        return await (
            from compra in comprasQuery
            join cliente in context.Clientes.AsNoTracking() on compra.CodClientes equals cliente.Codcliente into clientes
            from cliente in clientes.DefaultIfEmpty()
            orderby compra.FechaRegistro descending, compra.CodFactura descending
            select new CompraManualVM
            {
                IdFactura = compra.CodFactura,
                NumeroDocumento = FormatearDocumento(compra),
                Proveedor = cliente == null ? "Proveedor sin nombre" : (cliente.Nombrerazonsocial ?? cliente.Nombrecomercial ?? ((cliente.Nombres ?? "") + " " + (cliente.Apellidos ?? "")).Trim()),
                IdentificacionProveedor = cliente == null ? "" : cliente.Numeroidentificacion ?? "",
                FechaEmision = compra.FchAutorizacion,
                FechaVencimiento = compra.FechaVence,
                FormaPago = compra.TipoPago ?? "",
                EstadoPago = compra.EstadoPago ?? "",
                Estado = compra.Estado == true ? "ACTIVA" : "ANULADA",
                Observacion = compra.Mensaje ?? "",
                Total = compra.ValorTotal ?? 0m,
                SaldoPendiente = compra.Estado == true ? Math.Max(compra.ValorApagar ?? 0m, 0m) : 0m
            }).ToListAsync();
    }

    private static string FormatearDocumento(ComprasFactura compra)
    {
        var serie = (compra.Serie ?? "").Replace("-", "").Trim();
        var serieFormateada = serie.Length == 6 ? $"{serie[..3]}-{serie[3..]}" : serie;
        return $"{serieFormateada}-{(compra.NumFactura ?? "").PadLeft(9, '0')}";
    }

    public async Task<int> GuardarFacturaEContaxAsync(int idUsuario, FacturaCompraManualVM modelo)
    {
        if (string.IsNullOrWhiteSpace(modelo.RucProveedor) || string.IsNullOrWhiteSpace(modelo.Proveedor))
            throw new InvalidOperationException("Ingresa la identificación y razón social del proveedor.");
        if (modelo.FechaEmision == default || modelo.FechaEmision.Date > DateTime.Today)
            throw new InvalidOperationException("La fecha de emisión debe ser válida y no puede ser futura.");

        var ruc = SoloDigitos(modelo.RucProveedor);
        if (ruc.Length is not (10 or 13))
            throw new InvalidOperationException("La identificación del proveedor debe tener 10 o 13 dígitos.");
        if (string.IsNullOrWhiteSpace(modelo.FormaPago))
            throw new InvalidOperationException("Selecciona la forma de pago.");
        if (modelo.EsCredito && modelo.PlazoCredito <= 0)
            throw new InvalidOperationException("Ingresa un plazo de crédito mayor a cero.");

        var serieDigitos = SoloDigitos(modelo.Serie);
        var numeroDigitos = SoloDigitos(modelo.NumeroFactura);
        if (serieDigitos.Length != 6)
            throw new InvalidOperationException("La serie de la factura del proveedor debe tener 6 dígitos (ej. 001-001).");
        if (string.IsNullOrWhiteSpace(numeroDigitos) || numeroDigitos.Length > 9)
            throw new InvalidOperationException("El número de factura del proveedor debe tener entre 1 y 9 dígitos.");

        var numeroNormalizado = numeroDigitos.PadLeft(9, '0');
        var autorizacion = SoloDigitos(modelo.NumeroAutorizacion);
        if (!string.IsNullOrWhiteSpace(autorizacion) && autorizacion.Length is < 10 or > 49)
            throw new InvalidOperationException("El número de autorización debe tener entre 10 y 49 dígitos.");

        if (modelo.Detalles.Count == 0 || modelo.Detalles.Any(x =>
            string.IsNullOrWhiteSpace(x.Descripcion) ||
            x.Cantidad <= 0 ||
            x.PrecioUnitario < 0 ||
            x.Descuento < 0 ||
            x.Descuento > x.Cantidad * x.PrecioUnitario ||
            x.Tarifa is not (0 or 5 or 8 or 12 or 15)))
            throw new InvalidOperationException("Agrega al menos un detalle válido a la factura.");
        if (modelo.Total <= 0m)
            throw new InvalidOperationException("La factura debe tener un total mayor a cero.");

        var tenant = await _tenantService.GetContextAsync(idUsuario);
        modelo.IdEmpresa = tenant.IdEmpresa;
        modelo.IdSucursal ??= tenant.IdSucursal;
        await using var validacion = await _dbFactory.CreateDbContextAsync();
        if (!await validacion.EContaxSucursales.AnyAsync(x => x.IdEmpresa == tenant.IdEmpresa && x.IdSucursal == modelo.IdSucursal && x.Estado))
            throw new UnauthorizedAccessException("Sucursal no autorizada.");

        // Proveedor, compra y detalle se guardan juntos: si algo falla no queda una compra a medias.
        var compra = await validacion.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaccion = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var cliente = await AsegurarProveedorYClienteAsync(context, idUsuario, ruc, modelo);

            var duplicada = await context.ComprasFacturas.AnyAsync(x =>
                x.Usuario == idUsuario &&
                x.CodDocumento == "01" &&
                (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
                x.Serie == serieDigitos &&
                x.NumFactura == numeroNormalizado &&
                x.CodClientes == cliente.Codcliente &&
                x.Estado == true);
            if (duplicada)
                throw new InvalidOperationException($"La factura {serieDigitos[..3]}-{serieDigitos[3..]}-{numeroNormalizado} ya está registrada para este proveedor.");

            var claveAcceso = !string.IsNullOrWhiteSpace(modelo.ClaveAcceso)
                ? modelo.ClaveAcceso.Trim()
                : $"MANUAL-COMPRA-{Guid.NewGuid():N}";

            var total = modelo.Total;
            var esCredito = modelo.EsCredito;
            var subtotal5 = modelo.Detalles.Where(x => x.Tarifa == 5).Sum(x => x.Base);
            var subtotal8 = modelo.Detalles.Where(x => x.Tarifa == 8).Sum(x => x.Base);
            var subtotal12 = modelo.Detalles.Where(x => x.Tarifa is 12 or 15).Sum(x => x.Base);
            var iva5 = modelo.Detalles.Where(x => x.Tarifa == 5).Sum(x => x.Iva);
            var iva8 = modelo.Detalles.Where(x => x.Tarifa == 8).Sum(x => x.Iva);

            var nueva = new ComprasFactura
            {
                CodClave = claveAcceso,
                CodClientes = cliente.Codcliente,
                CodEmisor = modelo.CodEmisor is > 0 ? modelo.CodEmisor : null,
                IdEmpresa = modelo.IdEmpresa is > 0 ? modelo.IdEmpresa : null,
                IdSucursal = modelo.IdSucursal is > 0 ? modelo.IdSucursal : null,
                FchAutorizacion = modelo.FechaEmision.Date,
                NumFactura = numeroNormalizado,
                NumAutorizacion = string.IsNullOrWhiteSpace(autorizacion) ? null : autorizacion,
                CodDocumento = "01",
                Subtotal = modelo.Subtotal,
                Subtotal0 = modelo.Detalles.Where(x => x.Tarifa == 0).Sum(x => x.Base),
                Subtotal5 = subtotal5,
                Subtotal8 = subtotal8,
                Subtotal12 = subtotal12,
                Descuentos = modelo.Detalles.Sum(x => x.Descuento),
                Iva = modelo.Iva,
                Iva5 = iva5,
                Iva8 = iva8,
                ValorTotal = total,
                FechaVence = esCredito ? modelo.FechaEmision.Date.AddDays(Math.Max(modelo.PlazoCredito, 1)) : modelo.FechaEmision.Date,
                Usuario = idUsuario,
                Autorizado = "1",
                EsDeducible = modelo.EsDeducible,
                Mensaje = string.IsNullOrWhiteSpace(modelo.Observacion)
                    ? "Factura de compra registrada en e-ForVets."
                    : modelo.Observacion.Trim(),
                Serie = serieDigitos,
                TipoPago = esCredito ? "20" : (string.IsNullOrWhiteSpace(modelo.FormaPago) ? "20" : modelo.FormaPago),
                TiempoCredito = esCredito ? Math.Max(modelo.PlazoCredito, 1) : 0,
                Estado = true,
                TipoDocumento = "COM",
                EstadoEnvioSRI = string.IsNullOrWhiteSpace(modelo.ClaveAcceso) ? "NO APLICA" : "RECIBIDO",
                FechaRegistro = DateTime.Now,
                ValorApagar = esCredito ? total : 0m,
                EstadoPago = esCredito ? "PENDIENTE" : "PAGADO",
                FechaCancelado = esCredito ? null : DateOnly.FromDateTime(DateTime.Today),
                Contabilizado = false,
                Inventario = false,
                TieneRetencion = false
            };

            context.ComprasFacturas.Add(nueva);
            await context.SaveChangesAsync();

            foreach (var detalle in modelo.Detalles)
            {
                context.ComprasDetalleFac.Add(new ComprasDetalleFac
                {
                    CodFactura = nueva.CodFactura,
                    CodProducto = 0,
                    CodPrincipal = detalle.Codigo.Trim(),
                    CantProducto = detalle.Cantidad,
                    DescripProducto = detalle.Descripcion.Trim(),
                    PrecioProducto = detalle.PrecioUnitario,
                    Descuento = detalle.Descuento,
                    ValorTProducto = detalle.Base,
                    ValorIVA = detalle.Iva,
                    ValorTotal = detalle.Base + detalle.Iva,
                    CodImp = 2,
                    PorImp = (int)detalle.Tarifa,
                    Tarifa = (int)detalle.Tarifa,
                    Inventariado = false,
                    Observacion = string.IsNullOrWhiteSpace(detalle.Detalle) ? "Factura de compra" : detalle.Detalle.Trim()
                });
            }

            await context.SaveChangesAsync();
            await transaccion.CommitAsync();
            return nueva;
        });

        if (_contabilidadService is not null)
        {
            try
            {
                await _contabilidadService.RegistrarAsientoCompraAsync(
                    idUsuario,
                    "COMPRAS",
                    compra.CodFactura,
                    compra.NumFactura ?? $"COMP-{compra.CodFactura}",
                    compra.FchAutorizacion ?? modelo.FechaEmision,
                    compra.Subtotal ?? modelo.Subtotal,
                    compra.Iva ?? modelo.Iva,
                    compra.ValorTotal ?? modelo.Total,
                    esInventario: false,
                    identificacionProveedor: ruc,
                    nombreProveedor: modelo.Proveedor);
            }
            catch { }
        }

        return compra.CodFactura;
    }

    /// <summary>
    /// Compra activa de la empresa que ya tiene esta factura de proveedor, aunque la haya registrado otro usuario.
    /// Las anuladas no cuentan, para poder volver a registrarlas.
    /// </summary>
    public Task<int?> BuscarFacturaXmlRegistradaAsync(int idUsuario, CompraXmlPreviewDto preview) =>
        BuscarFacturaRegistradaAsync(idUsuario, preview.ClaveAcceso, preview.RucProveedor, preview.Serie, preview.Secuencial);

    private async Task<int?> BuscarFacturaRegistradaAsync(int idUsuario, string? claveAcceso, string? rucProveedor, string? serie, string? numero)
    {
        var tenant = await _tenantService.GetContextAsync(idUsuario);
        var ruc = SoloDigitos(rucProveedor);
        var serieDigitos = SoloDigitos(serie);
        var numeroNormalizado = SoloDigitos(numero).PadLeft(9, '0');
        var clave = (claveAcceso ?? "").Trim();

        await using var context = await _dbFactory.CreateDbContextAsync();
        return await context.ComprasFacturas.AsNoTracking()
            .Where(x => x.Estado == true && x.CodDocumento == "01" &&
                (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
                (x.IdEmpresa == tenant.IdEmpresa || (x.IdEmpresa == null && x.Usuario == idUsuario)) &&
                ((clave != "" && x.CodClave == clave) ||
                 (x.Serie == serieDigitos && x.NumFactura == numeroNormalizado &&
                  context.Clientes.Any(c => c.Codcliente == x.CodClientes && c.Numeroidentificacion == ruc))))
            .OrderBy(x => x.CodFactura)
            .Select(x => (int?)x.CodFactura)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Guarda la factura de un XML revisado en el formulario con su número y clave reales,
    /// igual que la importación de varias facturas.
    /// </summary>
    public async Task<int> GuardarDesdeXmlAsync(int idUsuario, FacturaCompraManualVM modelo, bool registrarProveedor = false)
    {
        if (!modelo.EsDeducible.HasValue)
            throw new InvalidOperationException("Selecciona si la factura de compra es deducible.");

        var ruc = SoloDigitos(modelo.RucProveedor);
        var clave = SoloDigitos(modelo.ClaveAcceso);
        // La clave de acceso lleva el RUC de quien emitió la factura.
        if (clave.Length == 49 && clave.Substring(10, 13) != ruc)
            throw new InvalidOperationException("El proveedor no es el que emitió el XML. Para registrar otra factura usa \"Limpiar pantalla\".");

        if (await BuscarFacturaRegistradaAsync(idUsuario, modelo.ClaveAcceso, ruc, modelo.Serie, modelo.NumeroFactura) is { } registrada)
            throw new InvalidOperationException($"Esta factura ya está registrada como la compra #{registrada}.");

        var tenant = await _tenantService.GetContextAsync(idUsuario);
        await using (var context = await _dbFactory.CreateDbContextAsync())
        {
            var proveedor = await BuscarProveedorPorRucAsync(context, idUsuario, tenant.IdEmpresa, ruc);
            if (proveedor is not null && proveedor.estado != true)
                throw new InvalidOperationException("El proveedor está inactivo. Actívalo en el catálogo de proveedores.");
            if (proveedor is null && !registrarProveedor)
                throw new ProveedorCompraNoRegistradoException();
        }

        return await GuardarFacturaEContaxAsync(idUsuario, modelo);
    }

    public async Task<(int CodFactura, bool Duplicada)> ImportarFacturaXmlEContaxAsync(
        int idUsuario,
        CompraXmlPreviewDto preview,
        int? idEmpresa = null,
        int? idSucursal = null,
        bool? esDeducible = null,
        string? formaPagoOverride = null,
        bool? esCreditoOverride = null)
    {
        if (preview == null)
            throw new InvalidOperationException("No hay datos del XML para importar.");

        if (preview.CodDocumentoSustento != "01")
            throw new InvalidOperationException("El XML debe corresponder a una factura electrónica (código 01).");

        var ruc = SoloDigitos(preview.RucProveedor);
        if (ruc.Length is not (10 or 13))
            throw new InvalidOperationException("El RUC del proveedor en el XML no es válido.");

        var serieDigitos = SoloDigitos(preview.Serie);
        var numeroNormalizado = SoloDigitos(preview.Secuencial).PadLeft(9, '0');
        if (serieDigitos.Length != 6 || numeroNormalizado.Length > 9)
            throw new InvalidOperationException("La serie o número de factura del XML no tiene el formato esperado.");

        if (await BuscarFacturaXmlRegistradaAsync(idUsuario, preview) is { } registrada)
            return (registrada, true);

        var vm = new FacturaCompraManualVM
        {
            EsDeducible = esDeducible,
            Serie = serieDigitos,
            NumeroFactura = numeroNormalizado,
            NumeroAutorizacion = preview.NumeroAutorizacion,
            ClaveAcceso = preview.ClaveAcceso,
            CodEmisor = preview.CodEmisor,
            IdEmpresa = idEmpresa ?? preview.IdEmpresa,
            IdSucursal = idSucursal ?? preview.IdSucursal,
            RucProveedor = ruc,
            Proveedor = string.IsNullOrWhiteSpace(preview.RazonSocialProveedor) ? ruc : preview.RazonSocialProveedor,
            TipoIdentificacion = ruc.Length == 13 ? "04" : "05",
            ObligadoContabilidad = string.IsNullOrWhiteSpace(preview.ObligadoContabilidad) ? "NO" : preview.ObligadoContabilidad,
            NombreComercial = preview.RazonSocialProveedor,
            Direccion = preview.DireccionProveedor,
            Telefono = string.IsNullOrWhiteSpace(preview.TelefonoProveedor) ? preview.TelefonoFijoProveedor : preview.TelefonoProveedor,
            Correo = preview.EmailProveedor,
            FechaEmision = preview.FechaEmision?.Date ?? DateTime.Today,
            FormaPago = esCreditoOverride == true
                ? "20"
                : (!string.IsNullOrWhiteSpace(formaPagoOverride)
                    ? formaPagoOverride.Trim()
                    : (string.IsNullOrWhiteSpace(preview.FormaPago) ? "20" : preview.FormaPago)),
            PlazoCredito = esCreditoOverride == true ? 30 : (esCreditoOverride == false ? 0 : (preview.FormaPago == "20" ? 30 : 0)),
            Observacion = $"Importada desde XML {serieDigitos[..3]}-{serieDigitos[3..]}-{numeroNormalizado}",
            Detalles = (preview.Detalles ?? new List<CompraXmlDetalleDto>())
                .Select(d => new FacturaCompraManualDetalleVM
                {
                    Codigo = string.IsNullOrWhiteSpace(d.CodPrincipal) ? d.CodAuxiliar : d.CodPrincipal,
                    Descripcion = string.IsNullOrWhiteSpace(d.Descripcion) ? "Item XML" : d.Descripcion,
                    Detalle = "Importado desde XML",
                    Cantidad = d.Cantidad > 0 ? d.Cantidad : 1m,
                    PrecioUnitario = d.PrecioUnitario >= 0 ? d.PrecioUnitario : 0m,
                    Descuento = d.Descuento >= 0 ? d.Descuento : 0m,
                    Tarifa = d.Tarifa is 0 or 5 or 8 or 12 or 15 ? d.Tarifa : 0
                })
                .ToList()
        };

        var codFactura = await GuardarFacturaEContaxAsync(idUsuario, vm);
        return (codFactura, false);
    }

    public async Task<List<CompraManualVM>> ListarComprasEContaxAsync(int idUsuario, bool incluirAnuladas = true, int? sucursalId = null)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var comprasQuery = context.ComprasFacturas.AsNoTracking()
            .Where(x => x.Usuario == idUsuario &&
                x.CodDocumento == "01" &&
                (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA"));
        if (sucursalId is > 0)
            comprasQuery = comprasQuery.Where(x => x.IdSucursal == sucursalId.Value || x.IdSucursal == null);
        if (!incluirAnuladas)
            comprasQuery = comprasQuery.Where(x => x.Estado == true);

        var rawCompras = await (
            from compra in comprasQuery
            join cliente in context.Clientes.AsNoTracking() on compra.CodClientes equals cliente.Codcliente into clientes
            from cliente in clientes.DefaultIfEmpty()
            orderby compra.FechaRegistro descending, compra.CodFactura descending
            select new
            {
                compra.CodFactura,
                compra.Serie,
                compra.NumFactura,
                compra.NumAutorizacion,
                compra.CodClave,
                compra.FchAutorizacion,
                compra.FechaVence,
                compra.TipoPago,
                compra.EstadoPago,
                compra.Estado,
                compra.Mensaje,
                compra.Subtotal,
                compra.Iva,
                compra.ValorTotal,
                compra.ValorApagar,
                compra.TieneRetencion,
                compra.NumRetencion,
                Proveedor = cliente == null
                    ? "Proveedor sin nombre"
                    : (cliente.Nombrerazonsocial ?? cliente.Nombrecomercial ?? ((cliente.Nombres ?? "") + " " + (cliente.Apellidos ?? "")).Trim()),
                IdentificacionProveedor = cliente == null ? "" : (cliente.Numeroidentificacion ?? "")
            }).ToListAsync();

        var ids = rawCompras.Select(x => x.CodFactura).ToList();
        var pagos = ids.Count == 0
            ? new Dictionary<int, decimal>()
            : await context.CuentasPorPagarPagos.AsNoTracking()
                .Where(x => x.Estado && ids.Contains(x.CodFactura))
                .GroupBy(x => x.CodFactura)
                .Select(x => new { x.Key, Total = x.Sum(p => p.Monto) })
                .ToDictionaryAsync(x => x.Key, x => x.Total);

        var retencionesPorCompra = ids.Count == 0
            ? new Dictionary<int, string>()
            : await context.RetencionInfo.AsNoTracking()
                .Where(x => x.IcCompra.HasValue && ids.Contains(x.IcCompra.Value))
                .GroupBy(x => x.IcCompra!.Value)
                .Select(g => new { CodFactura = g.Key, NumRetencion = g.OrderByDescending(r => r.Sec).Select(r => r.NumRetencion ?? "").FirstOrDefault() ?? "" })
                .ToDictionaryAsync(x => x.CodFactura, x => x.NumRetencion);

        return rawCompras.Select(x =>
        {
            var pagosRegistrados = pagos.GetValueOrDefault(x.CodFactura);
            var saldoBase = x.Estado == true ? Math.Max(x.ValorApagar ?? 0m, 0m) : 0m;
            var totalPagado = saldoBase <= 0m && (x.EstadoPago ?? "").Contains("PAG", StringComparison.OrdinalIgnoreCase)
                ? (x.ValorTotal ?? 0m)
                : pagosRegistrados;
            var tieneRet = x.TieneRetencion == true || retencionesPorCompra.ContainsKey(x.CodFactura);
            var numRet = !string.IsNullOrWhiteSpace(x.NumRetencion)
                ? x.NumRetencion!
                : retencionesPorCompra.GetValueOrDefault(x.CodFactura, string.Empty);
            var esManual = string.IsNullOrWhiteSpace(x.CodClave) || x.CodClave.StartsWith("MANUAL-COMPRA-", StringComparison.OrdinalIgnoreCase);

            return new CompraManualVM
            {
                IdFactura = x.CodFactura,
                NumeroDocumento = FormatearDocumento(new ComprasFactura { Serie = x.Serie, NumFactura = x.NumFactura }),
                Serie = x.Serie ?? "",
                NumeroFactura = x.NumFactura ?? "",
                NumeroAutorizacion = x.NumAutorizacion ?? "",
                ClaveAcceso = x.CodClave ?? "",
                Proveedor = x.Proveedor,
                IdentificacionProveedor = x.IdentificacionProveedor,
                FechaEmision = x.FchAutorizacion,
                FechaVencimiento = x.FechaVence,
                FormaPago = x.TipoPago ?? "",
                EstadoPago = x.EstadoPago ?? "",
                Estado = x.Estado == true ? "ACTIVA" : "ANULADA",
                Origen = esManual ? "MANUAL" : "XML",
                Observacion = x.Mensaje ?? "",
                Subtotal = x.Subtotal ?? 0m,
                Iva = x.Iva ?? 0m,
                Total = x.ValorTotal ?? 0m,
                TotalPagado = totalPagado,
                SaldoPendiente = x.Estado == true ? Math.Max(saldoBase - pagosRegistrados, 0m) : 0m,
                TieneRetencion = tieneRet,
                NumeroRetencion = numRet
            };
        }).ToList();
    }

    public async Task<CompraManualVM?> ObtenerCompraEContaxAsync(int idUsuario, int idFactura)
    {
        var compra = (await ListarComprasEContaxAsync(idUsuario, incluirAnuladas: true))
            .FirstOrDefault(x => x.IdFactura == idFactura);
        if (compra == null)
            return null;

        await using var context = await _dbFactory.CreateDbContextAsync();
        compra.Detalles = await context.ComprasDetalleFac.AsNoTracking()
            .Where(x => x.CodFactura == idFactura)
            .OrderBy(x => x.CodLinea)
            .Select(x => new CompraManualDetalleVM
            {
                Codigo = x.CodPrincipal ?? "",
                Descripcion = x.DescripProducto ?? "",
                Detalle = x.Observacion ?? "",
                Cantidad = x.CantProducto ?? 0m,
                PrecioUnitario = x.PrecioProducto ?? 0m,
                Descuento = x.Descuento ?? 0m,
                Base = x.ValorTProducto ?? 0m,
                Iva = x.ValorIVA ?? 0m,
                Total = x.ValorTotal ?? 0m,
                Tarifa = x.Tarifa ?? 0
            })
            .ToListAsync();
        return compra;
    }

    public async Task<bool> AnularCompraEContaxAsync(int idUsuario, int idFactura)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var compra = await context.ComprasFacturas.FirstOrDefaultAsync(x =>
            x.CodFactura == idFactura &&
            x.Usuario == idUsuario &&
            x.CodDocumento == "01" &&
            (x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA") &&
            x.Estado == true);
        if (compra == null)
            return false;

        var tieneRetencion = compra.TieneRetencion == true ||
            await context.RetencionInfo.AnyAsync(x => x.IcCompra == idFactura);
        if (tieneRetencion)
            throw new InvalidOperationException("No se puede anular una factura de compra que ya tiene una retención asociada.");

        var tienePagos = await context.CuentasPorPagarPagos.AnyAsync(x => x.CodFactura == idFactura && x.Estado && x.Monto > 0m);
        if (tienePagos)
            throw new InvalidOperationException("No se puede anular una compra que ya tiene pagos registrados.");

        compra.Estado = false;
        compra.EstadoPago = "ANULADO";
        compra.ValorApagar = 0m;
        compra.FechaCancelado = null;
        compra.Mensaje = "Factura de compra anulada en e-ForVets.";
        await context.SaveChangesAsync();
        return true;
    }

    private static async Task<Proveedor?> BuscarProveedorPorRucAsync(
        AppDbContext context,
        int idUsuario,
        int? idEmpresa,
        string ruc)
    {
        var empresaFiltro = idEmpresa > 0 ? idEmpresa : await AlcanceCuentaVeterinaria.ObtenerEmpresaDocumentosAsync(context, idUsuario);
        if (empresaFiltro is not > 0) return null;
        var candidatos = await context.Proveedores.AsNoTracking()
            .Where(x => x.IdEmpresa == empresaFiltro && x.ruc == ruc).ToListAsync();

        return candidatos
            .OrderByDescending(x => x.estado == true)
            .ThenByDescending(x => empresaFiltro.HasValue && x.IdEmpresa == empresaFiltro)

            .FirstOrDefault();
    }

    private static async Task<Cliente> AsegurarProveedorYClienteAsync(
        AppDbContext context,
        int idUsuario,
        string ruc,
        FacturaCompraManualVM modelo,
        bool soloUsuario = false)
    {
        var proveedorExistente = await BuscarProveedorPorRucAsync(context, idUsuario, modelo.IdEmpresa, ruc);
        var proveedorDb = proveedorExistente != null
            ? await context.Proveedores.FirstOrDefaultAsync(x => x.idProveedor == proveedorExistente.idProveedor && x.IdEmpresa == modelo.IdEmpresa)
            : null;
        if (proveedorDb == null)
        {
            var razonSocial = (modelo.Proveedor ?? string.Empty).Trim();
            var nombreComercial = string.IsNullOrWhiteSpace(modelo.NombreComercial) ? razonSocial : modelo.NombreComercial.Trim();
            var direccion = string.IsNullOrWhiteSpace(modelo.Direccion) ? "." : modelo.Direccion.Trim();
            var telefono = (modelo.Telefono ?? string.Empty).Trim();
            var correo = (modelo.Correo ?? string.Empty).Trim();

            context.Proveedores.Add(new Proveedor
            {
                IdEmpresa = modelo.IdEmpresa > 0 ? modelo.IdEmpresa : null,
                ruc = ruc,
                nombre = Truncar(razonSocial, 150),
                nombreComercial = modelo.EsPersonaNatural == true ? null : Truncar(nombreComercial, 150),
                direccion = Truncar(direccion, 500),
                telefono = Truncar(telefono, 50),
                telefonoMovil = Truncar(telefono, 50),
                email = Truncar(correo, 150),
                estado = true,
                fechaActualizacion = DateTime.Now,
                tipoIdentificacion = string.IsNullOrWhiteSpace(modelo.TipoIdentificacion) ? (ruc.Length == 13 ? "04" : "05") : modelo.TipoIdentificacion,
                personaNatural = (modelo.EsPersonaNatural ?? (ruc.Length == 10)) ? '1' : '0',
                obligado = string.Equals(modelo.ObligadoContabilidad, "SI", StringComparison.OrdinalIgnoreCase) ? '1' : '0',
                formaPago = string.IsNullOrWhiteSpace(modelo.FormaPago) ? "20" : modelo.FormaPago,
                plazoPago = modelo.EsCredito ? Math.Max(modelo.PlazoCredito, 1) : 0,
                saldoInicial = 0m,
                llevaRetencion = true
            });
            await context.SaveChangesAsync();
        }
        else if (proveedorDb.estado != true)
        {
            proveedorDb.estado = true;
            await context.SaveChangesAsync();
        }

        var cliente = await context.Clientes.FirstOrDefaultAsync(x =>
            x.Numeroidentificacion == ruc && x.Idempresa == modelo.IdEmpresa);
        if (cliente == null)
            cliente = await CrearClienteDesdeModeloAsync(context, idUsuario, ruc, modelo, incluirEmpresaYSucursal: true);

        return cliente;
    }

    private static async Task<Cliente> CrearClienteDesdeModeloAsync(
        AppDbContext context,
        int idUsuario,
        string ruc,
        FacturaCompraManualVM modelo,
        bool incluirEmpresaYSucursal)
    {
        var razonSocial = (modelo.Proveedor ?? string.Empty).Trim();
        var nombreComercial = string.IsNullOrWhiteSpace(modelo.NombreComercial) ? razonSocial : modelo.NombreComercial.Trim();
        var nombres = string.IsNullOrWhiteSpace(modelo.Nombres) ? razonSocial : modelo.Nombres.Trim();
        var apellidos = string.IsNullOrWhiteSpace(modelo.Apellidos) ? "." : modelo.Apellidos.Trim();

        var cliente = new Cliente
        {
            Numeroidentificacion = ruc,
            Tipoidentificacion = string.IsNullOrWhiteSpace(modelo.TipoIdentificacion) ? (ruc.Length == 13 ? "04" : "05") : modelo.TipoIdentificacion,
            Nombrerazonsocial = modelo.EsPersonaNatural == true ? null : razonSocial,
            Nombrecomercial = modelo.EsPersonaNatural == true ? null : nombreComercial,
            Nombres = modelo.EsPersonaNatural == false ? null : nombres,
            Apellidos = modelo.EsPersonaNatural == false ? null : apellidos,
            Direccion = (modelo.Direccion ?? string.Empty).Trim(),
            Telefonoconvencional = (modelo.Telefono ?? string.Empty).Trim(),
            Correo = (modelo.Correo ?? string.Empty).Trim(),
            Referencia = (modelo.Referencia ?? string.Empty).Trim(),
            Oblgconta = modelo.ObligadoContabilidad,
            Idempresa = incluirEmpresaYSucursal && modelo.IdEmpresa is > 0 ? modelo.IdEmpresa : null,
            Idsucursal = incluirEmpresaYSucursal && modelo.IdSucursal is > 0 ? modelo.IdSucursal : null,
            TipoCliente = await ResolverTipoClienteAsync(context, modelo.EsPersonaNatural),
            Usuario = idUsuario,
            Estado = true,
            Retenciones = incluirEmpresaYSucursal ? true : null,
            Fechaingreso = DateOnly.FromDateTime(DateTime.Today)
        };
        context.Clientes.Add(cliente);
        await context.SaveChangesAsync();
        return cliente;
    }

    private static string Truncar(string valor, int maxLen) =>
        valor.Length <= maxLen ? valor : valor[..maxLen];

    private static async Task<int> ResolverTipoClienteAsync(AppDbContext context, bool? esNatural)
    {
        if (!esNatural.HasValue)
            return 2;

        var tipos = await context.Tipoclientes.AsNoTracking().OrderBy(x => x.TclCodigo).ToListAsync();
        return tipos.FirstOrDefault(x => esNatural.Value
            ? TipoClienteClasificacion.EsNatural(x.TclDescripcion)
            : TipoClienteClasificacion.EsJuridica(x.TclDescripcion))?.TclCodigo
            ?? throw new InvalidOperationException("El tipo de persona del proveedor no está configurado en el catálogo.");
    }

    private static string SoloDigitos(string? valor) => new((valor ?? "").Where(char.IsDigit).ToArray());
}

public sealed class ProveedorCompraNoRegistradoException()
    : InvalidOperationException("El proveedor debe existir y estar activo en el CRUD de proveedores.");
