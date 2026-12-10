using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Simetric.DTOs.EContax;
using Simetric.Services.EContax;

namespace HosvetKardex.Web.Components.Pages.Contabilidad;

public class InventarioOperacionesBase : ComponentBase
{
    [Inject] protected HttpClient Http { get; set; } = default!;
    [Inject] protected AuthenticationStateProvider AuthStateProvider { get; set; } = default!;
    [Inject] protected NavigationManager NavManager { get; set; } = default!;

    protected EContaxInventarioDashboardDto Dashboard { get; private set; } = new();
    protected string PestanaActiva { get; set; } = "AUTOCONSUMO";
    protected string NombreSucursalAutoconsumo =>
        Sucursales.FirstOrDefault(s => s.IdSucursal == (Autoconsumo.IdSucursal > 0 ? Autoconsumo.IdSucursal : SucursalToma))?.Nombre ?? "Sucursal actual";
    protected decimal CostoProducto(int codigoProducto) =>
        Productos.FirstOrDefault(x => x.CodigoProducto == codigoProducto)?.CostoPromedio ?? 0m;
    protected decimal SubtotalAutoconsumo =>
        Math.Round(LineasAutoconsumo.Sum(l => l.Cantidad * CostoProducto(l.CodigoProducto)), 2);
    protected decimal TotalAutoconsumo =>
        Autoconsumo.TipoDescuento == "PORCENTAJE"
            ? Math.Max(0m, Math.Round(SubtotalAutoconsumo * (1m - Autoconsumo.Descuento / 100m), 2))
            : Math.Max(0m, Math.Round(SubtotalAutoconsumo - Autoconsumo.Descuento, 2));
    protected EContaxInventarioTransferenciaDto Transferencia { get; } = new();
    protected EContaxInventarioDevolucionDto Devolucion { get; } = new();
    protected EContaxInventarioRevalorizacionDto Revalorizacion { get; } = new();
    protected EContaxInventarioAutoconsumoDto Autoconsumo { get; } = new();
    protected EContaxInventarioMermaDto Merma { get; } = new();
    protected EContaxInventarioIngresoExternoDto IngresoExterno { get; } = new();
    protected int ProductoAutoconsumoAgregar;
    protected decimal CantidadAutoconsumoAgregar;
    protected string UnidadAutoconsumoAgregar = "UNIDAD";
    protected string UnidadMerma = "UNIDAD";
    protected List<OperacionLinea> LineasAutoconsumo { get; } = new();
    protected int ProductoIngresoExternoAgregar;
    protected decimal CantidadIngresoExternoAgregar;
    protected string UnidadIngresoExternoAgregar = "UNIDAD";
    protected decimal CostoIngresoExternoAgregar;
    protected List<IngresoExternoLinea> LineasIngresoExterno { get; } = new();
    protected List<EContaxSucursalDto> Sucursales => Dashboard.Sucursales;
    protected List<EContaxInventarioItemDto> Productos => Dashboard.Items.GroupBy(x => x.CodigoProducto).Select(x => x.First()).ToList();
    protected List<EContaxInventarioItemDto> ProductosConStock(int? idSucursal = null) =>
        idSucursal is > 0
            ? Dashboard.Items.Where(x => x.IdSucursal == idSucursal.Value && x.StockDisponible > 0).OrderBy(x => x.NombreProducto).ToList()
            : Dashboard.Items.Where(x => x.StockActual > 0).GroupBy(x => x.CodigoProducto).Select(x => x.First()).OrderBy(x => x.NombreProducto).ToList();
    protected decimal FactorProducto(int codigoProducto)
    {
        var factor = Productos.FirstOrDefault(x => x.CodigoProducto == codigoProducto)?.FactorConversion ?? 1m;
        return factor > 1m ? factor : 1m;
    }
    protected string UnidadProducto(int codigoProducto) =>
        Productos.FirstOrDefault(x => x.CodigoProducto == codigoProducto)?.UnidadMedida ?? "UNIDAD";
    protected string EtiquetaUnidad(int codigoProducto) =>
        codigoProducto > 0 ? $"Unidad ({UnidadProducto(codigoProducto)})" : "Unidad";
    protected string EtiquetaPaquete(int codigoProducto) =>
        $"Paquete / Caja (x{FactorProducto(codigoProducto):0.##} {UnidadProducto(codigoProducto)})";
    protected decimal ConvertirCantidadBase(int codigoProducto, decimal cantidad, string unidadModo) =>
        unidadModo == "PAQUETE" ? cantidad * FactorProducto(codigoProducto) : cantidad;
    protected decimal MaximoDisponibleModo(int codigoProducto, int? idSucursal, string unidadModo, List<OperacionLinea>? lineas = null)
    {
        if (codigoProducto <= 0) return 0m;
        var disponibleBase = idSucursal is > 0
            ? DisponibleEnSucursal(codigoProducto, idSucursal)
            : Dashboard.Items.Where(x => x.CodigoProducto == codigoProducto).Select(x => x.StockDisponible).DefaultIfEmpty(0m).Max();
        var yaAgregado = lineas?.Where(x => x.CodigoProducto == codigoProducto).Sum(x => x.Cantidad) ?? 0m;
        var restanteBase = Math.Max(0m, disponibleBase - yaAgregado);
        var factor = FactorProducto(codigoProducto);
        return unidadModo == "PAQUETE" && factor > 1m
            ? Math.Round(restanteBase / factor, 4)
            : Math.Round(restanteBase, 4);
    }
    protected decimal SincronizarCantidadPorModo(decimal cantidad, int codigoProducto, string nuevoModo)
    {
        if (cantidad <= 0 || codigoProducto <= 0) return cantidad;
        var factor = FactorProducto(codigoProducto);
        if (factor <= 1m) return cantidad;
        return nuevoModo == "PAQUETE"
            ? Math.Round(cantidad / factor, 4)
            : Math.Round(cantidad * factor, 4);
    }
    protected decimal LimitarAMaximo(decimal cantidad, int codigoProducto, int? idSucursal, string unidadModo, List<OperacionLinea>? lineas = null)
    {
        if (cantidad < 0) return 0m;
        if (codigoProducto <= 0) return cantidad;
        var max = MaximoDisponibleModo(codigoProducto, idSucursal, unidadModo, lineas);
        return cantidad > max ? max : cantidad;
    }

    protected void OnCambioUnidadTransferencia()
    {
        CantidadTransferenciaAgregar = SincronizarCantidadPorModo(CantidadTransferenciaAgregar, ProductoTransferenciaAgregar, UnidadTransferenciaAgregar);
        CantidadTransferenciaAgregar = LimitarAMaximo(CantidadTransferenciaAgregar, ProductoTransferenciaAgregar, Transferencia.IdSucursalOrigen, UnidadTransferenciaAgregar, LineasTransferencia);
    }
    protected void OnCambioCantidadTransferencia() =>
        CantidadTransferenciaAgregar = LimitarAMaximo(CantidadTransferenciaAgregar, ProductoTransferenciaAgregar, Transferencia.IdSucursalOrigen, UnidadTransferenciaAgregar, LineasTransferencia);
    protected void OnCambioProductoTransferencia() { UnidadTransferenciaAgregar = "UNIDAD"; OnCambioCantidadTransferencia(); }

    protected void OnCambioUnidadDevolucion()
    {
        CantidadDevolucionAgregar = SincronizarCantidadPorModo(CantidadDevolucionAgregar, ProductoDevolucionAgregar, UnidadDevolucionAgregar);
        CantidadDevolucionAgregar = LimitarAMaximo(CantidadDevolucionAgregar, ProductoDevolucionAgregar, null, UnidadDevolucionAgregar, LineasDevolucion);
    }
    protected void OnCambioCantidadDevolucion() =>
        CantidadDevolucionAgregar = LimitarAMaximo(CantidadDevolucionAgregar, ProductoDevolucionAgregar, null, UnidadDevolucionAgregar, LineasDevolucion);
    protected void OnCambioProductoDevolucion() { UnidadDevolucionAgregar = "UNIDAD"; OnCambioCantidadDevolucion(); }

    protected void OnCambioUnidadAutoconsumo()
    {
        var suc = Autoconsumo.IdSucursal > 0 ? Autoconsumo.IdSucursal : SucursalToma;
        CantidadAutoconsumoAgregar = SincronizarCantidadPorModo(CantidadAutoconsumoAgregar, ProductoAutoconsumoAgregar, UnidadAutoconsumoAgregar);
        CantidadAutoconsumoAgregar = LimitarAMaximo(CantidadAutoconsumoAgregar, ProductoAutoconsumoAgregar, suc, UnidadAutoconsumoAgregar, LineasAutoconsumo);
    }
    protected void OnCambioCantidadAutoconsumo()
    {
        var suc = Autoconsumo.IdSucursal > 0 ? Autoconsumo.IdSucursal : SucursalToma;
        CantidadAutoconsumoAgregar = LimitarAMaximo(CantidadAutoconsumoAgregar, ProductoAutoconsumoAgregar, suc, UnidadAutoconsumoAgregar, LineasAutoconsumo);
    }
    protected void OnCambioProductoAutoconsumo() { UnidadAutoconsumoAgregar = "UNIDAD"; OnCambioCantidadAutoconsumo(); }

    protected void OnCambioUnidadMerma()
    {
        var suc = Merma.IdSucursal > 0 ? Merma.IdSucursal : SucursalToma;
        Merma.Cantidad = SincronizarCantidadPorModo(Merma.Cantidad, Merma.CodigoProducto, UnidadMerma);
        Merma.Cantidad = LimitarAMaximo(Merma.Cantidad, Merma.CodigoProducto, suc, UnidadMerma);
    }
    protected void OnCambioCantidadMerma()
    {
        var suc = Merma.IdSucursal > 0 ? Merma.IdSucursal : SucursalToma;
        Merma.Cantidad = LimitarAMaximo(Merma.Cantidad, Merma.CodigoProducto, suc, UnidadMerma);
    }
    protected void OnCambioProductoMerma() { UnidadMerma = "UNIDAD"; OnCambioCantidadMerma(); }

    protected void OnCambioUnidadIngresoExterno() =>
        CantidadIngresoExternoAgregar = SincronizarCantidadPorModo(CantidadIngresoExternoAgregar, ProductoIngresoExternoAgregar, UnidadIngresoExternoAgregar);
    protected void OnCambioProductoIngresoExterno() => UnidadIngresoExternoAgregar = "UNIDAD";

    protected void OnCambioUnidadReserva()
    {
        CantidadReservaAgregar = SincronizarCantidadPorModo(CantidadReservaAgregar, ProductoReservaAgregar, UnidadReservaAgregar);
        CantidadReservaAgregar = LimitarAMaximo(CantidadReservaAgregar, ProductoReservaAgregar, SucursalToma, UnidadReservaAgregar, LineasReserva);
    }
    protected void OnCambioCantidadReserva() =>
        CantidadReservaAgregar = LimitarAMaximo(CantidadReservaAgregar, ProductoReservaAgregar, SucursalToma, UnidadReservaAgregar, LineasReserva);
    protected void OnCambioProductoReserva() { UnidadReservaAgregar = "UNIDAD"; OnCambioCantidadReserva(); }

    protected void OnCambioFiltroToma() => PaginaToma = 1;

    protected string EtiquetaOpcionProducto(EContaxInventarioItemDto p, bool incluirStock = true) =>
        incluirStock
            ? $"{p.NombreProducto} ({p.StockDisponible:0.##} {p.UnidadMedida}) [#{p.CodigoProducto}]"
            : $"{p.NombreProducto} ({p.UnidadMedida}) [#{p.CodigoProducto}]";

    protected int ResolverCodigoPorTexto(string? texto, IEnumerable<EContaxInventarioItemDto> lista)
    {
        if (string.IsNullOrWhiteSpace(texto)) return 0;
        var t = texto.Trim();
        var ini = t.LastIndexOf("[#", StringComparison.Ordinal);
        var fin = t.LastIndexOf(']');
        if (ini >= 0 && fin > ini + 2 && int.TryParse(t[(ini + 2)..fin], out var id))
            return id;
        return lista.FirstOrDefault(x => string.Equals(x.NombreProducto, t, StringComparison.OrdinalIgnoreCase))?.CodigoProducto ?? 0;
    }

    protected void OnTextoProductoTransferencia()
    {
        ProductoTransferenciaAgregar = ResolverCodigoPorTexto(TextoProductoTransferencia, ProductosConStock(Transferencia.IdSucursalOrigen));
        OnCambioProductoTransferencia();
    }
    protected void OnTextoProductoDevolucion()
    {
        ProductoDevolucionAgregar = ResolverCodigoPorTexto(TextoProductoDevolucion, ProductosConStock());
        OnCambioProductoDevolucion();
    }
    protected void OnTextoProductoAutoconsumo()
    {
        var suc = Autoconsumo.IdSucursal > 0 ? Autoconsumo.IdSucursal : SucursalToma;
        ProductoAutoconsumoAgregar = ResolverCodigoPorTexto(TextoProductoAutoconsumo, ProductosConStock(suc));
        OnCambioProductoAutoconsumo();
    }
    protected void OnTextoProductoMerma()
    {
        var suc = Merma.IdSucursal > 0 ? Merma.IdSucursal : SucursalToma;
        Merma.CodigoProducto = ResolverCodigoPorTexto(TextoProductoMerma, ProductosConStock(suc));
        OnCambioProductoMerma();
    }
    protected void OnTextoProductoIngresoExterno()
    {
        ProductoIngresoExternoAgregar = ResolverCodigoPorTexto(TextoProductoIngresoExterno, Productos);
        OnCambioProductoIngresoExterno();
    }
    protected void OnTextoProductoReserva()
    {
        ProductoReservaAgregar = ResolverCodigoPorTexto(TextoProductoReserva, ProductosConStock(SucursalToma));
        OnCambioProductoReserva();
    }
    protected void OnTextoProductoRevalorizacion() =>
        Revalorizacion.CodigoProducto = ResolverCodigoPorTexto(TextoProductoRevalorizacion, ProductosConStock());
    protected List<LineaToma> LineasToma { get; private set; } = new();
    protected string? FiltroToma { get; set; }
    protected int PaginaToma { get; private set; } = 1;
    protected const int TamanoPaginaToma = 10;
    protected List<LineaToma> LineasTomaFiltradas => string.IsNullOrWhiteSpace(FiltroToma)
        ? LineasToma
        : LineasToma.Where(x => x.Nombre.Contains(FiltroToma.Trim(), StringComparison.OrdinalIgnoreCase) || x.CodigoProducto.ToString().Contains(FiltroToma.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
    protected int TotalPaginasToma => Math.Max(1, (int)Math.Ceiling(LineasTomaFiltradas.Count / (double)TamanoPaginaToma));
    protected IEnumerable<LineaToma> LineasTomaPaginadas => LineasTomaFiltradas.Skip((PaginaToma - 1) * TamanoPaginaToma).Take(TamanoPaginaToma);
    protected string TextoProductoTransferencia = string.Empty;
    protected string TextoProductoDevolucion = string.Empty;
    protected string TextoProductoAutoconsumo = string.Empty;
    protected string TextoProductoMerma = string.Empty;
    protected string TextoProductoIngresoExterno = string.Empty;
    protected string TextoProductoReserva = string.Empty;
    protected string TextoProductoRevalorizacion = string.Empty;
    protected string? ComboAbierto { get; set; }

    protected void AbrirCombo(string clave) => ComboAbierto = clave;
    protected async Task CerrarComboAsync(string clave)
    {
        await Task.Delay(150);
        if (ComboAbierto == clave) ComboAbierto = null;
    }

    protected IEnumerable<EContaxInventarioItemDto> FiltrarListaCombo(IEnumerable<EContaxInventarioItemDto> lista, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return lista;
        var q = texto.Trim();
        return lista.Where(x =>
            (x.NombreProducto ?? string.Empty).Contains(q, StringComparison.OrdinalIgnoreCase) ||
            (x.CodigoPrincipal ?? string.Empty).Contains(q, StringComparison.OrdinalIgnoreCase) ||
            x.CodigoProducto.ToString().Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    protected void SeleccionarComboProducto(string clave, EContaxInventarioItemDto p)
    {
        ComboAbierto = null;
        switch (clave)
        {
            case "AUTOCONSUMO":
                ProductoAutoconsumoAgregar = p.CodigoProducto;
                TextoProductoAutoconsumo = p.NombreProducto ?? string.Empty;
                OnCambioProductoAutoconsumo();
                break;
            case "MERMA":
                Merma.CodigoProducto = p.CodigoProducto;
                TextoProductoMerma = p.NombreProducto ?? string.Empty;
                OnCambioProductoMerma();
                break;
            case "INGRESO_EXTERNO":
                ProductoIngresoExternoAgregar = p.CodigoProducto;
                TextoProductoIngresoExterno = p.NombreProducto ?? string.Empty;
                OnCambioProductoIngresoExterno();
                break;
            case "TRANSFERENCIA":
                ProductoTransferenciaAgregar = p.CodigoProducto;
                TextoProductoTransferencia = p.NombreProducto ?? string.Empty;
                OnCambioProductoTransferencia();
                break;
            case "DEVOLUCION":
                ProductoDevolucionAgregar = p.CodigoProducto;
                TextoProductoDevolucion = p.NombreProducto ?? string.Empty;
                OnCambioProductoDevolucion();
                break;
            case "RESERVA":
                ProductoReservaAgregar = p.CodigoProducto;
                TextoProductoReserva = p.NombreProducto ?? string.Empty;
                OnCambioProductoReserva();
                break;
            case "REVALORIZACION":
                Revalorizacion.CodigoProducto = p.CodigoProducto;
                TextoProductoRevalorizacion = p.NombreProducto ?? string.Empty;
                break;
        }
    }
    protected int ProductoTransferenciaAgregar;
    protected decimal CantidadTransferenciaAgregar;
    protected string UnidadTransferenciaAgregar = "UNIDAD";
    protected int ProductoDevolucionAgregar;
    protected decimal CantidadDevolucionAgregar;
    protected string UnidadDevolucionAgregar = "UNIDAD";
    protected int ProductoReservaAgregar;
    protected decimal CantidadReservaAgregar;
    protected string UnidadReservaAgregar = "UNIDAD";
    protected List<OperacionLinea> LineasTransferencia { get; } = new();
    protected List<OperacionLinea> LineasDevolucion { get; } = new();
    protected List<OperacionLinea> LineasReserva { get; } = new();
    protected int SucursalToma { get; set; }
    protected string? ObservacionToma { get; set; }
    protected bool Cargando { get; private set; } = true;
    protected bool Guardando { get; private set; }
    protected string? Error { get; private set; }
    protected string? Mensaje { get; private set; }
    protected bool PuedeEditar => Dashboard.PuedeEditar;
    private int _usuarioId;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        var user = (await AuthStateProvider.GetAuthenticationStateAsync()).User;
        _usuarioId = int.TryParse(user.FindFirst("IdUsuario")?.Value ?? user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        if (_usuarioId <= 0)
        {
            Error = "Sesión no válida.";
            Cargando = false;
            await InvokeAsync(StateHasChanged);
            return;
        }

        await CargarAsync();
        await InvokeAsync(StateHasChanged);
    }

    private async Task CargarAsync()
    {
        var sucursalAnterior = SucursalToma;
        try
        {
            Dashboard = await Http.GetFromJsonAsync<EContaxInventarioDashboardDto>($"api/e-contax/inventarios?userId={_usuarioId}") ?? new();
            SucursalToma = Dashboard.Sucursales.Any(x => x.IdSucursal == sucursalAnterior)
                ? sucursalAnterior
                : Dashboard.Sucursales.FirstOrDefault()?.IdSucursal ?? 0;
            PrepararToma();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Cargando = false; }
    }

    protected void PrepararToma()
    {
        PaginaToma = 1;
        LineasToma = Dashboard.Items.Where(x => x.IdSucursal == SucursalToma).Select(x => new LineaToma(x.CodigoProducto, x.NombreProducto ?? string.Empty, x.StockActual)).ToList();
    }

    protected void PaginaTomaAnterior()
    {
        if (PaginaToma > 1) PaginaToma--;
    }

    protected void PaginaTomaSiguiente()
    {
        if (PaginaToma < TotalPaginasToma) PaginaToma++;
    }

    protected async Task TransferirAsync()
    {
        Transferencia.Detalles = LineasTransferencia.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/transferencias?userId={_usuarioId}", Transferencia);
        if (string.IsNullOrWhiteSpace(Error)) LineasTransferencia.Clear();
    }

    protected async Task DevolverAsync()
    {
        Devolucion.Detalles = LineasDevolucion.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/devoluciones-compra?userId={_usuarioId}", Devolucion);
        if (string.IsNullOrWhiteSpace(Error)) LineasDevolucion.Clear();
    }

    protected async Task AplicarTomaAsync() => await EjecutarAsync($"api/e-contax/inventarios/tomas-fisicas?userId={_usuarioId}", new EContaxInventarioTomaFisicaDto { IdSucursal = SucursalToma, Observacion = ObservacionToma, Detalles = LineasToma.Select(x => new EContaxInventarioTomaFisicaDetalleDto { CodigoProducto = x.CodigoProducto, StockContado = x.StockContado, NumeroLote = x.NumeroLote, FechaVencimiento = x.FechaVencimiento }).ToList() });

    protected async Task ReservarAsync() => await CambiarReservaAsync("reservas", false);
    protected async Task LiberarReservaAsync() => await CambiarReservaAsync("reservas/liberar", true);

    private async Task CambiarReservaAsync(string ruta, bool liberar)
    {
        await EjecutarAsync($"api/e-contax/inventarios/{ruta}?userId={_usuarioId}", new EContaxInventarioReservaDto
        {
            IdSucursal = SucursalToma,
            Detalles = LineasReserva.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList()
        });
        if (string.IsNullOrWhiteSpace(Error)) LineasReserva.Clear();
    }

    protected async Task RevalorizarAsync()
    {
        Revalorizacion.IdSucursal = SucursalToma;
        await EjecutarAsync($"api/e-contax/inventarios/revalorizaciones?userId={_usuarioId}", Revalorizacion);
    }

    protected void AgregarAutoconsumo()
    {
        var sucursal = Autoconsumo.IdSucursal > 0 ? Autoconsumo.IdSucursal : SucursalToma;
        var cantidadBase = ConvertirCantidadBase(ProductoAutoconsumoAgregar, CantidadAutoconsumoAgregar, UnidadAutoconsumoAgregar);
        ValidarDisponible(LineasAutoconsumo, ProductoAutoconsumoAgregar, cantidadBase, sucursal);
        if (string.IsNullOrWhiteSpace(Error))
        {
            ProductoAutoconsumoAgregar = 0;
            CantidadAutoconsumoAgregar = 0;
            UnidadAutoconsumoAgregar = "UNIDAD";
            TextoProductoAutoconsumo = string.Empty;
        }
    }

    protected async Task RegistrarAutoconsumoAsync()
    {
        if (Autoconsumo.IdSucursal <= 0) Autoconsumo.IdSucursal = SucursalToma;
        Autoconsumo.Detalles = LineasAutoconsumo.Select(x => new EContaxInventarioAutoconsumoDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/autoconsumo?userId={_usuarioId}", Autoconsumo);
        if (string.IsNullOrWhiteSpace(Error)) LineasAutoconsumo.Clear();
    }

    protected async Task RegistrarMermaAsync()
    {
        if (Merma.IdSucursal <= 0) Merma.IdSucursal = SucursalToma;
        var cantidadOriginal = Merma.Cantidad;
        Merma.Cantidad = ConvertirCantidadBase(Merma.CodigoProducto, Merma.Cantidad, UnidadMerma);
        await EjecutarAsync($"api/e-contax/inventarios/mermas?userId={_usuarioId}", Merma);
        if (string.IsNullOrWhiteSpace(Error))
        {
            Merma.CodigoProducto = 0;
            Merma.NumeroLote = null;
            Merma.Cantidad = 0;
            Merma.Justificacion = string.Empty;
            Merma.EvidenciaBase64 = null;
            Merma.EvidenciaNombre = null;
            UnidadMerma = "UNIDAD";
            TextoProductoMerma = string.Empty;
        }
        else
        {
            Merma.Cantidad = cantidadOriginal;
        }
    }

    protected async Task OnFotoMermaSeleccionadaAsync(InputFileChangeEventArgs e)
    {
        Error = null;
        var archivo = e.File;
        if (archivo is null) return;
        const long maxBytes = 5 * 1024 * 1024;
        if (archivo.Size > maxBytes)
        {
            Error = "La foto de merma no puede superar los 5 MB.";
            return;
        }
        await using var stream = archivo.OpenReadStream(maxBytes);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        Merma.EvidenciaNombre = archivo.Name;
        Merma.EvidenciaBase64 = $"data:{archivo.ContentType};base64,{Convert.ToBase64String(ms.ToArray())}";
    }

    protected void QuitarFotoMerma()
    {
        Merma.EvidenciaBase64 = null;
        Merma.EvidenciaNombre = null;
    }

    protected void AgregarIngresoExterno()
    {
        Error = null;
        if (ProductoIngresoExternoAgregar <= 0 || CantidadIngresoExternoAgregar <= 0 || CostoIngresoExternoAgregar < 0)
        {
            Error = "Selecciona un producto, cantidad mayor a cero y costo válido.";
            return;
        }

        var cantidadBase = ConvertirCantidadBase(ProductoIngresoExternoAgregar, CantidadIngresoExternoAgregar, UnidadIngresoExternoAgregar);
        LineasIngresoExterno.Add(new IngresoExternoLinea(ProductoIngresoExternoAgregar, cantidadBase, CostoIngresoExternoAgregar));
        ProductoIngresoExternoAgregar = 0;
        CantidadIngresoExternoAgregar = 0;
        CostoIngresoExternoAgregar = 0;
        UnidadIngresoExternoAgregar = "UNIDAD";
        TextoProductoIngresoExterno = string.Empty;
    }

    protected async Task RegistrarIngresoExternoAsync()
    {
        if (IngresoExterno.IdSucursal <= 0) IngresoExterno.IdSucursal = SucursalToma;
        IngresoExterno.Detalles = LineasIngresoExterno.Select(x => new EContaxInventarioIngresoExternoDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad, CostoReferencial = x.CostoReferencial }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/ingreso-externo?userId={_usuarioId}", IngresoExterno);
        if (string.IsNullOrWhiteSpace(Error)) LineasIngresoExterno.Clear();
    }

    private async Task EjecutarAsync<T>(string url, T payload)
    {
        if (Guardando) return;
        Guardando = true; Error = null; Mensaje = null;
        try
        {
            var response = await Http.PostAsJsonAsync(url, payload);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
            var resultado = await response.Content.ReadFromJsonAsync<EContaxInventarioOperacionResultadoDto>();
            Mensaje = resultado?.Mensaje ?? "Operación aplicada correctamente.";
            await CargarAsync();
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Guardando = false; }
    }

    protected void Volver() => NavManager.NavigateTo(EContaxRoutes.Inventarios);
    protected void IrAReporte(string tipoMovimiento) => NavManager.NavigateTo($"/contabilidad/inventarios/reportes?tipo={Uri.EscapeDataString(tipoMovimiento)}");

    protected string NombreProducto(int codigo) => Productos.FirstOrDefault(x => x.CodigoProducto == codigo)?.NombreProducto ?? $"Producto #{codigo}";

    protected void AgregarTransferencia()
    {
        if (Transferencia.IdSucursalOrigen is not > 0)
        {
            Error = "Selecciona la sucursal de origen antes de agregar productos.";
            return;
        }
        var cantidadBase = ConvertirCantidadBase(ProductoTransferenciaAgregar, CantidadTransferenciaAgregar, UnidadTransferenciaAgregar);
        ValidarDisponible(LineasTransferencia, ProductoTransferenciaAgregar, cantidadBase, Transferencia.IdSucursalOrigen.Value);
        if (string.IsNullOrWhiteSpace(Error))
        {
            ProductoTransferenciaAgregar = 0;
            CantidadTransferenciaAgregar = 0;
            UnidadTransferenciaAgregar = "UNIDAD";
            TextoProductoTransferencia = string.Empty;
        }
    }

    protected void AgregarDevolucion()
    {
        var cantidadBase = ConvertirCantidadBase(ProductoDevolucionAgregar, CantidadDevolucionAgregar, UnidadDevolucionAgregar);
        AgregarLinea(LineasDevolucion, ref ProductoDevolucionAgregar, ref cantidadBase);
        if (string.IsNullOrWhiteSpace(Error))
        {
            CantidadDevolucionAgregar = 0;
            UnidadDevolucionAgregar = "UNIDAD";
            TextoProductoDevolucion = string.Empty;
        }
    }

    protected void AgregarReserva()
    {
        if (SucursalToma <= 0)
        {
            Error = "Selecciona la sucursal de la reserva.";
            return;
        }
        var cantidadBase = ConvertirCantidadBase(ProductoReservaAgregar, CantidadReservaAgregar, UnidadReservaAgregar);
        ValidarDisponible(LineasReserva, ProductoReservaAgregar, cantidadBase, SucursalToma);
        if (string.IsNullOrWhiteSpace(Error))
        {
            ProductoReservaAgregar = 0;
            CantidadReservaAgregar = 0;
            UnidadReservaAgregar = "UNIDAD";
            TextoProductoReserva = string.Empty;
        }
    }

    protected void QuitarLinea(List<OperacionLinea> lineas, OperacionLinea linea) => lineas.Remove(linea);

    protected decimal DisponibleEnSucursal(int codigoProducto, int? idSucursal) =>
        idSucursal is > 0
            ? Dashboard.Items.FirstOrDefault(x => x.CodigoProducto == codigoProducto && x.IdSucursal == idSucursal.Value)?.StockDisponibleVigente ?? 0
            : 0;

    private void ValidarDisponible(List<OperacionLinea> lineas, int codigoProducto, decimal cantidad, int idSucursal)
    {
        Error = null;
        if (codigoProducto <= 0 || cantidad <= 0)
        {
            Error = "Selecciona un producto y una cantidad mayor que cero.";
            return;
        }

        var acumulado = lineas.Where(x => x.CodigoProducto == codigoProducto).Sum(x => x.Cantidad) + cantidad;
        var disponible = DisponibleEnSucursal(codigoProducto, idSucursal);
        if (acumulado > disponible)
        {
            Error = $"La cantidad solicitada supera el disponible ({disponible:N2}).";
            return;
        }

        var codigo = codigoProducto;
        var cantidadAgregar = cantidad;
        AgregarLinea(lineas, ref codigo, ref cantidadAgregar);
    }

    private void AgregarLinea(List<OperacionLinea> lineas, ref int codigo, ref decimal cantidad)
    {
        Error = null;
        if (codigo <= 0 || cantidad <= 0)
        {
            Error = "Selecciona un producto y una cantidad mayor que cero.";
            return;
        }

        var codigoActual = codigo;
        var existente = lineas.FirstOrDefault(x => x.CodigoProducto == codigoActual);
        if (existente is null) lineas.Add(new OperacionLinea(codigo, cantidad));
        else existente.Cantidad += cantidad;
        codigo = 0;
        cantidad = 0;
    }

    protected sealed record LineaToma(int CodigoProducto, string Nombre, decimal StockSistema)
    {
        public decimal StockContado { get; set; } = StockSistema;
        public string? NumeroLote { get; set; }
        public DateTime? FechaVencimiento { get; set; }
    }

    protected sealed class OperacionLinea
    {
        public OperacionLinea(int codigoProducto, decimal cantidad) { CodigoProducto = codigoProducto; Cantidad = cantidad; }
        public int CodigoProducto { get; }
        public decimal Cantidad { get; set; }
    }

    protected sealed class IngresoExternoLinea
    {
        public IngresoExternoLinea(int codigoProducto, decimal cantidad, decimal costoReferencial)
        {
            CodigoProducto = codigoProducto;
            Cantidad = cantidad;
            CostoReferencial = costoReferencial;
        }
        public int CodigoProducto { get; }
        public decimal Cantidad { get; set; }
        public decimal CostoReferencial { get; set; }
    }
}
