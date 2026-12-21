using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using Simetric.DTOs.EContax;
using Simetric.Services.EContax;

namespace HosvetKardex.Web.Components.Pages.Contabilidad;

public class InventarioOperacionesBase : ComponentBase
{
    [Inject] protected HttpClient Http { get; set; } = default!;
    [Inject] protected AuthenticationStateProvider AuthStateProvider { get; set; } = default!;
    [Inject] protected NavigationManager NavManager { get; set; } = default!;
    [Inject] protected IJSRuntime JS { get; set; } = default!;
    [Inject] protected HosvetKardex.Web.Services.BorradorRegistroService BorradoresPersistentes { get; set; } = default!;
    [Inject] protected EContaxContabilidadService ContabilidadService { get; set; } = default!;

    protected List<Simetric.Models.EContax.EContaxCuentaContable> CuentasContablesMovimiento { get; private set; } = [];
    protected string CuentaContableMerma { get; set; } = string.Empty;
    protected int? IdBodegaOrigenTransferencia { get; set; }
    protected int? IdBodegaDestinoTransferencia { get; set; }

    protected void AsegurarBodegasTransferencia()
    {
        var bodsOrig = BodegasDeSucursal(Transferencia.IdSucursalOrigen);
        IdBodegaOrigenTransferencia = bodsOrig.Any(b => b.IdBodega == IdBodegaOrigenTransferencia)
            ? IdBodegaOrigenTransferencia
            : bodsOrig.FirstOrDefault()?.IdBodega;

        var bodsDest = BodegasDeSucursal(Transferencia.IdSucursalDestino);
        IdBodegaDestinoTransferencia = bodsDest.Any(b => b.IdBodega == IdBodegaDestinoTransferencia)
            ? IdBodegaDestinoTransferencia
            : bodsDest.FirstOrDefault()?.IdBodega;
    }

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
    protected decimal? CostoIngresoExternoAgregar;
    protected bool IngresoExternoPorUnidadBase;
    protected bool UsarCostoReferencialIngresoExterno;
    protected string? LoteIngresoExternoAgregar;
    protected DateTime? VencimientoIngresoExternoAgregar;
    protected List<IngresoExternoLinea> LineasIngresoExterno { get; } = new();
    protected IReadOnlyList<int> ProductosIngresoRegistrado { get; private set; } = [];
    protected int SucursalIngresoRegistrado { get; private set; }
    protected List<EContaxSucursalDto> Sucursales => Dashboard.Sucursales;
    protected List<EContaxBodegaDto> BodegasDeSucursal(int? idSucursal = null)
    {
        if (idSucursal is not > 0) return new();
        return Dashboard.Bodegas.Where(b => b.IdSucursal == idSucursal.Value).OrderBy(b => b.Nombre).ToList();
    }
    protected List<EContaxInventarioItemDto> Productos => Dashboard.Items.GroupBy(x => x.CodigoProducto).Select(x => x.First()).ToList();
    protected List<EContaxInventarioItemDto> ProductosConStock(int? idSucursal = null, int? idBodega = null) =>
        idSucursal is > 0
            ? Dashboard.Items.Where(x => x.IdSucursal == idSucursal.Value && x.StockDisponible > 0 && (idBodega is not > 0 || x.IdBodega == idBodega.Value)).OrderBy(x => x.NombreProducto).ToList()
            : Dashboard.Items.Where(x => x.StockActual > 0 && (idBodega is not > 0 || x.IdBodega == idBodega.Value)).GroupBy(x => x.CodigoProducto).Select(x => x.First()).OrderBy(x => x.NombreProducto).ToList();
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
    protected string? HoraBorradorLocal { get; private set; }
    protected bool BorradorRestaurado { get; private set; }
    protected int _mermaFileKey;
    protected int _mermaPdfKey;
    protected bool PuedeEditar => Dashboard.PuedeEditar;
    private int _usuarioId;
    private string ClaveBorradorLocal => "inventario-operaciones/registro";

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
        await RestaurarBorradorLocalAsync();
        await InvokeAsync(StateHasChanged);
    }

    protected async Task GuardarBorradorLocalAsync()
    {
        if (_usuarioId <= 0) return;
        try
        {
            var borrador = new OperacionesBorradorLocalDto
            {
                PestanaActiva = PestanaActiva,
                GuardadoEn = DateTime.Now,
                AutoconsumoIdSucursal = Autoconsumo.IdSucursal,
                AutoconsumoIdBodega = Autoconsumo.IdBodega,
                AutoconsumoTipoUso = Autoconsumo.TipoUso,
                AutoconsumoTipoDescuento = Autoconsumo.TipoDescuento,
                AutoconsumoDescuento = Autoconsumo.Descuento,
                AutoconsumoObservacion = Autoconsumo.Observacion,
                LineasAutoconsumo = LineasAutoconsumo.Select(x => new BorradorLineaDto(x.CodigoProducto, x.Cantidad)).ToList(),
                MermaIdSucursal = Merma.IdSucursal,
                MermaIdBodega = Merma.IdBodega,
                MermaCodigoProducto = Merma.CodigoProducto,
                TextoProductoMerma = TextoProductoMerma,
                MermaNumeroLote = Merma.NumeroLote,
                MermaFechaVencimiento = Merma.FechaVencimiento,
                MermaCantidad = Merma.Cantidad,
                MermaJustificacion = Merma.Justificacion,
                IngresoExternoIdSucursal = IngresoExterno.IdSucursal,
                IngresoExternoIdBodega = IngresoExterno.IdBodega,
                IngresoExternoObservacion = IngresoExterno.Observacion,
                LineasIngresoExterno = LineasIngresoExterno.Select(x => new BorradorIngresoExternoDto(x.CodigoProducto, x.Cantidad, x.CostoReferencial, x.UsarCostoReferencial, x.NumeroLote, x.FechaVencimiento, x.PorUnidadBase)).ToList(),
                TransferenciaOrigen = Transferencia.IdSucursalOrigen,
                TransferenciaDestino = Transferencia.IdSucursalDestino,
                TransferenciaObservacion = Transferencia.Observacion,
                LineasTransferencia = LineasTransferencia.Select(x => new BorradorLineaDto(x.CodigoProducto, x.Cantidad)).ToList(),
                DevolucionIdRecepcion = Devolucion.IdRecepcion,
                DevolucionObservacion = Devolucion.Observacion,
                LineasDevolucion = LineasDevolucion.Select(x => new BorradorLineaDto(x.CodigoProducto, x.Cantidad)).ToList(),
                LineasReserva = LineasReserva.Select(x => new BorradorLineaDto(x.CodigoProducto, x.Cantidad)).ToList(),
                ObservacionToma = ObservacionToma,
                TomaConteos = LineasToma.Where(x => x.StockContado != x.StockSistema || !string.IsNullOrWhiteSpace(x.NumeroLote) || x.FechaVencimiento.HasValue)
                    .Select(x => new BorradorTomaDto(x.CodigoProducto, x.StockContado, x.NumeroLote, x.FechaVencimiento)).ToList()
            };
            await BorradoresPersistentes.GuardarActualAsync(ClaveBorradorLocal, JsonSerializer.Serialize(borrador));
            HoraBorradorLocal = borrador.GuardadoEn.ToString("HH:mm");
            BorradorRestaurado = false;
        }
        catch { }
    }

    private bool TieneDatosEnBorrador(OperacionesBorradorLocalDto b) =>
        b.LineasAutoconsumo.Count > 0 ||
        b.LineasIngresoExterno.Count > 0 ||
        b.LineasTransferencia.Count > 0 ||
        b.LineasDevolucion.Count > 0 ||
        b.LineasReserva.Count > 0 ||
        b.TomaConteos.Count > 0 ||
        b.MermaCodigoProducto > 0 ||
        !string.IsNullOrWhiteSpace(b.MermaJustificacion) ||
        !string.IsNullOrWhiteSpace(b.AutoconsumoObservacion) ||
        !string.IsNullOrWhiteSpace(b.IngresoExternoObservacion) ||
        !string.IsNullOrWhiteSpace(b.TransferenciaObservacion) ||
        !string.IsNullOrWhiteSpace(b.DevolucionObservacion) ||
        !string.IsNullOrWhiteSpace(b.ObservacionToma);

    private async Task RestaurarBorradorLocalAsync()
    {
        if (_usuarioId <= 0) return;
        try
        {
            var raw = await BorradoresPersistentes.LeerActualAsync(ClaveBorradorLocal);
            if (string.IsNullOrWhiteSpace(raw)) return;
            var b = JsonSerializer.Deserialize<OperacionesBorradorLocalDto>(raw);
            if (b is null || !TieneDatosEnBorrador(b)) return;

            var continuar = await ConfirmarSwalAsync(
                "Borrador encontrado",
                $"Tienes un borrador guardado en tu cuenta a las <strong>{b.GuardadoEn:HH:mm}</strong>.<br/>¿Deseas continuar donde lo dejaste o empezar de nuevo?",
                "Sí, continuar borrador",
                "Empezar de nuevo");

            if (!continuar)
            {
                try { await BorradoresPersistentes.EliminarActualAsync(ClaveBorradorLocal); } catch { }
                return;
            }

            if (!string.IsNullOrWhiteSpace(b.PestanaActiva)) PestanaActiva = b.PestanaActiva;
            Autoconsumo.IdSucursal = b.AutoconsumoIdSucursal;
            Autoconsumo.IdBodega = b.AutoconsumoIdBodega;
            Autoconsumo.TipoUso = b.AutoconsumoTipoUso ?? "USO_INTERNO";
            Autoconsumo.TipoDescuento = b.AutoconsumoTipoDescuento ?? "PORCENTAJE";
            Autoconsumo.Descuento = b.AutoconsumoDescuento;
            Autoconsumo.Observacion = b.AutoconsumoObservacion;
            LineasAutoconsumo.Clear();
            foreach (var l in b.LineasAutoconsumo) LineasAutoconsumo.Add(new OperacionLinea(l.CodigoProducto, l.Cantidad));

            Merma.IdSucursal = b.MermaIdSucursal;
            Merma.IdBodega = b.MermaIdBodega;
            Merma.CodigoProducto = b.MermaCodigoProducto;
            TextoProductoMerma = b.TextoProductoMerma ?? string.Empty;
            Merma.NumeroLote = b.MermaNumeroLote;
            Merma.FechaVencimiento = b.MermaFechaVencimiento;
            Merma.Cantidad = b.MermaCantidad;
            Merma.Justificacion = b.MermaJustificacion ?? string.Empty;

            IngresoExterno.IdSucursal = b.IngresoExternoIdSucursal;
            IngresoExterno.IdBodega = b.IngresoExternoIdBodega;
            IngresoExterno.Observacion = b.IngresoExternoObservacion;
            LineasIngresoExterno.Clear();
            foreach (var l in b.LineasIngresoExterno) LineasIngresoExterno.Add(new IngresoExternoLinea(l.CodigoProducto, l.Cantidad, l.CostoReferencial, l.UsarCostoReferencial, l.NumeroLote, l.FechaVencimiento, l.PorUnidadBase ?? (l.Cantidad % FactorProducto(l.CodigoProducto) != 0)));

            Transferencia.IdSucursalOrigen = b.TransferenciaOrigen;
            Transferencia.IdSucursalDestino = b.TransferenciaDestino;
            Transferencia.Observacion = b.TransferenciaObservacion;
            LineasTransferencia.Clear();
            foreach (var l in b.LineasTransferencia) LineasTransferencia.Add(new OperacionLinea(l.CodigoProducto, l.Cantidad));

            Devolucion.IdRecepcion = b.DevolucionIdRecepcion;
            Devolucion.Observacion = b.DevolucionObservacion;
            LineasDevolucion.Clear();
            foreach (var l in b.LineasDevolucion) LineasDevolucion.Add(new OperacionLinea(l.CodigoProducto, l.Cantidad));

            LineasReserva.Clear();
            foreach (var l in b.LineasReserva) LineasReserva.Add(new OperacionLinea(l.CodigoProducto, l.Cantidad));

            ObservacionToma = b.ObservacionToma;
            var mapaToma = b.TomaConteos.ToDictionary(x => x.CodigoProducto);
            foreach (var lt in LineasToma)
            {
                if (mapaToma.TryGetValue(lt.CodigoProducto, out var saved))
                {
                    lt.StockContado = saved.StockContado;
                    lt.NumeroLote = saved.NumeroLote;
                    lt.FechaVencimiento = saved.FechaVencimiento;
                }
            }

            HoraBorradorLocal = b.GuardadoEn.ToString("HH:mm");
            BorradorRestaurado = true;
            AsegurarBodegasPredeterminadas();
        }
        catch { }
    }

    protected async Task RestablecerBorradorLocalAsync()
    {
        if (!await ConfirmarSwalAsync("¿Restablecer borrador local?", "Se borrarán las líneas y cambios pendientes que no hayas guardado en la base de datos.", "Sí, restablecer"))
            return;
        try { await BorradoresPersistentes.EliminarActualAsync(ClaveBorradorLocal); } catch { }
        LineasAutoconsumo.Clear();
        LineasIngresoExterno.Clear();
        LineasTransferencia.Clear();
        LineasDevolucion.Clear();
        LineasReserva.Clear();
        Autoconsumo.Descuento = 0; Autoconsumo.Observacion = null;
        Merma.CodigoProducto = 0; Merma.Cantidad = 0; Merma.NumeroLote = null; Merma.FechaVencimiento = null; Merma.Justificacion = string.Empty; Merma.EvidenciaBase64 = null; Merma.EvidenciaNombre = null; TextoProductoMerma = string.Empty;
        IngresoExterno.Observacion = null;
        Transferencia.Observacion = null;
        Devolucion.Observacion = null;
        ObservacionToma = null;
        PrepararToma();
        HoraBorradorLocal = null;
        BorradorRestaurado = false;
    }

    protected void CambiarPestana(string pestana)
    {
        if (Guardando) return;
        if (PestanaActiva != pestana)
            LimpiarConteoLotes();
        PestanaActiva = pestana;
        _ = GuardarBorradorLocalAsync();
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
            AsegurarBodegasPredeterminadas();
            AsegurarBodegasTransferencia();
            PrepararToma();
            if (_usuarioId > 0 && CuentasContablesMovimiento.Count == 0)
            {
                try { CuentasContablesMovimiento = await ContabilidadService.ListarPlanCuentasAsync(_usuarioId, soloMovimiento: true, soloActivas: true); }
                catch { }
            }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally { Cargando = false; }
    }

    protected void AsegurarBodegasPredeterminadas()
    {
        Autoconsumo.IdBodega = ResolverBodegaPredeterminada(Autoconsumo.IdSucursal, Autoconsumo.IdBodega);
        Merma.IdBodega = ResolverBodegaPredeterminada(Merma.IdSucursal, Merma.IdBodega);
        IngresoExterno.IdBodega = ResolverBodegaPredeterminada(IngresoExterno.IdSucursal, IngresoExterno.IdBodega);
    }

    private int? ResolverBodegaPredeterminada(int idSucursal, int? actual)
    {
        if (idSucursal <= 0) return null;
        var bodegas = BodegasDeSucursal(idSucursal);
        if (bodegas.Count == 0) return null;
        return actual is > 0 && bodegas.Any(b => b.IdBodega == actual.Value)
            ? actual
            : bodegas[0].IdBodega;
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
        if (LineasTransferencia.Count == 0 && ProductoTransferenciaAgregar > 0 && CantidadTransferenciaAgregar > 0)
        {
            AgregarTransferencia();
            if (!string.IsNullOrWhiteSpace(Error)) return;
        }
        if (LineasTransferencia.Count == 0)
        {
            await MostrarSwalAsync("warning", "Sin productos", "Agrega al menos un producto a la lista antes de transferir.");
            return;
        }
        var bodOrigNombre = Dashboard.Bodegas.FirstOrDefault(b => b.IdBodega == IdBodegaOrigenTransferencia)?.Nombre;
        var bodDestNombre = Dashboard.Bodegas.FirstOrDefault(b => b.IdBodega == IdBodegaDestinoTransferencia)?.Nombre;
        var detalleBodegas = (!string.IsNullOrWhiteSpace(bodOrigNombre) || !string.IsNullOrWhiteSpace(bodDestNombre))
            ? $"[Bodega origen: {bodOrigNombre ?? "General"} → Bodega destino: {bodDestNombre ?? "General"}]"
            : string.Empty;
        if (!await ConfirmarSwalAsync("¿Confirmar transferencia?", $"Se transferirán <strong>{LineasTransferencia.Count}</strong> producto(s).<br/>{detalleBodegas}", "Sí, transferir")) return;
        if (!string.IsNullOrWhiteSpace(detalleBodegas))
            Transferencia.Observacion = string.IsNullOrWhiteSpace(Transferencia.Observacion)
                ? detalleBodegas
                : $"{detalleBodegas} {Transferencia.Observacion}".Trim();
        Transferencia.Detalles = LineasTransferencia.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/transferencias?userId={_usuarioId}", Transferencia);
        if (string.IsNullOrWhiteSpace(Error))
        {
            LineasTransferencia.Clear();
            Transferencia.Observacion = null;
            ProductoTransferenciaAgregar = 0; CantidadTransferenciaAgregar = 0; UnidadTransferenciaAgregar = "UNIDAD"; TextoProductoTransferencia = string.Empty;
            await GuardarBorradorLocalAsync();
        }
    }

    protected async Task DevolverAsync()
    {
        if (LineasDevolucion.Count == 0 && ProductoDevolucionAgregar > 0 && CantidadDevolucionAgregar > 0)
        {
            AgregarDevolucion();
            if (!string.IsNullOrWhiteSpace(Error)) return;
        }
        if (LineasDevolucion.Count == 0)
        {
            await MostrarSwalAsync("warning", "Sin productos", "Agrega al menos un producto a la lista antes de devolver.");
            return;
        }
        if (!await ConfirmarSwalAsync("¿Confirmar devolución?", $"Se devolverán <strong>{LineasDevolucion.Count}</strong> producto(s) al proveedor.", "Sí, devolver")) return;
        Devolucion.Detalles = LineasDevolucion.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/devoluciones-compra?userId={_usuarioId}", Devolucion);
        if (string.IsNullOrWhiteSpace(Error))
        {
            LineasDevolucion.Clear();
            Devolucion.IdRecepcion = 0; Devolucion.Observacion = null;
            ProductoDevolucionAgregar = 0; CantidadDevolucionAgregar = 0; UnidadDevolucionAgregar = "UNIDAD"; TextoProductoDevolucion = string.Empty;
            await GuardarBorradorLocalAsync();
        }
    }

    protected List<EContaxConteoLoteDto>? ConteoLotes { get; set; }
    protected string? ProductoConteoLotes { get; private set; }
    protected string? ErrorConteoLotes { get; private set; }
    protected string? MensajeConteoLotes { get; private set; }
    protected int SucursalCaducidades { get; set; }
    protected int ProductoCaducidades { get; set; }
    protected IEnumerable<EContaxInventarioItemDto> ProductosCaducidades =>
        Dashboard.Items.Where(x => x.IdSucursal == SucursalCaducidades && x.StockActual > 0);
    private string? _urlConteoLotes;
    private int _sucursalConteoLotes;

    protected void LimpiarConteoLotes()
    {
        ConteoLotes = null;
        ErrorConteoLotes = MensajeConteoLotes = null;
    }

    protected void CambiarSucursalCaducidades()
    {
        ProductoCaducidades = 0;
        LimpiarConteoLotes();
    }

    protected Task ConsultarCaducidadesAsync()
        => AbrirConteoLotesAsync(SucursalCaducidades, ProductoCaducidades, NombreProducto(ProductoCaducidades));

    protected Task AbrirConteoLotesAsync(LineaToma linea)
        => AbrirConteoLotesAsync(SucursalToma, linea.CodigoProducto, linea.Nombre);

    private async Task AbrirConteoLotesAsync(int idSucursal, int codigoProducto, string nombreProducto)
    {
        if (Guardando) return;
        Guardando = true;
        ConteoLotes = null;
        ErrorConteoLotes = MensajeConteoLotes = null;
        try
        {
            _sucursalConteoLotes = idSucursal;
            _urlConteoLotes = $"api/e-contax/inventarios/tomas-fisicas/lotes?userId={_usuarioId}&sucursalId={idSucursal}&codigoProducto={codigoProducto}";
            ProductoConteoLotes = nombreProducto;
            using var response = await Http.GetAsync(_urlConteoLotes);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
            ConteoLotes = await response.Content.ReadFromJsonAsync<List<EContaxConteoLoteDto>>() ?? [];
        }
        catch (Exception ex) { ErrorConteoLotes = ex.Message; }
        finally { Guardando = false; }
    }

    protected async Task GuardarConteoLotesAsync()
    {
        if (Guardando || ConteoLotes is null || _urlConteoLotes is null) return;
        var editandoCaducidades = PestanaActiva == "CADUCIDADES";
        if (_sucursalConteoLotes != (editandoCaducidades ? SucursalCaducidades : SucursalToma))
        {
            ErrorConteoLotes = "La sucursal cambió. Vuelve a abrir el conteo del producto.";
            return;
        }
        Guardando = true;
        ErrorConteoLotes = null;
        try
        {
            using var response = await Http.PostAsJsonAsync(_urlConteoLotes, ConteoLotes);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
            MensajeConteoLotes = editandoCaducidades ? "Fechas de caducidad guardadas." : "Conteo por lote guardado. Se conservó el stock total.";
            ConteoLotes = null;
        }
        catch (Exception ex) { ErrorConteoLotes = ex.Message; }
        finally { Guardando = false; }
    }

    protected async Task AplicarTomaAsync()
    {
        if (!await ConfirmarSwalAsync("¿Aplicar toma física?", "Se ajustará el inventario según las diferencias contadas.", "Sí, aplicar")) return;
        await EjecutarAsync($"api/e-contax/inventarios/tomas-fisicas?userId={_usuarioId}", new EContaxInventarioTomaFisicaDto { IdSucursal = SucursalToma, Observacion = ObservacionToma, Detalles = LineasToma.Select(x => new EContaxInventarioTomaFisicaDetalleDto { CodigoProducto = x.CodigoProducto, StockContado = x.StockContado, NumeroLote = x.NumeroLote, FechaVencimiento = x.FechaVencimiento }).ToList() });
        if (string.IsNullOrWhiteSpace(Error))
        {
            ObservacionToma = null; FiltroToma = null;
            await GuardarBorradorLocalAsync();
        }
    }

    protected async Task ReservarAsync() => await CambiarReservaAsync("reservas", false);
    protected async Task LiberarReservaAsync() => await CambiarReservaAsync("reservas/liberar", true);

    private async Task CambiarReservaAsync(string ruta, bool liberar)
    {
        if (LineasReserva.Count == 0 && ProductoReservaAgregar > 0 && CantidadReservaAgregar > 0)
        {
            AgregarReserva();
            if (!string.IsNullOrWhiteSpace(Error)) return;
        }
        if (LineasReserva.Count == 0)
        {
            await MostrarSwalAsync("warning", "Sin productos", "Agrega al menos un producto a la lista.");
            return;
        }
        var titulo = liberar ? "¿Liberar reserva?" : "¿Reservar stock?";
        if (!await ConfirmarSwalAsync(titulo, $"Se aplicará sobre <strong>{LineasReserva.Count}</strong> producto(s).", liberar ? "Sí, liberar" : "Sí, reservar")) return;
        await EjecutarAsync($"api/e-contax/inventarios/{ruta}?userId={_usuarioId}", new EContaxInventarioReservaDto
        {
            IdSucursal = SucursalToma,
            Detalles = LineasReserva.Select(x => new EContaxInventarioOperacionDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList()
        });
        if (string.IsNullOrWhiteSpace(Error))
        {
            LineasReserva.Clear();
            ProductoReservaAgregar = 0; CantidadReservaAgregar = 0; UnidadReservaAgregar = "UNIDAD"; TextoProductoReserva = string.Empty;
            await GuardarBorradorLocalAsync();
        }
    }

    protected async Task RevalorizarAsync()
    {
        if (!await ConfirmarSwalAsync("¿Guardar revalorización?", "Se actualizará el costo promedio del producto seleccionado en Kardex.", "Sí, guardar")) return;
        Revalorizacion.IdSucursal = SucursalToma;
        await EjecutarAsync($"api/e-contax/inventarios/revalorizaciones?userId={_usuarioId}", Revalorizacion);
        if (string.IsNullOrWhiteSpace(Error))
        {
            Revalorizacion.CodigoProducto = 0; Revalorizacion.CostoUnitario = 0; Revalorizacion.Observacion = null;
            TextoProductoRevalorizacion = string.Empty;
            await GuardarBorradorLocalAsync();
        }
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
            _ = GuardarBorradorLocalAsync();
        }
    }

    protected async Task RegistrarAutoconsumoAsync()
    {
        if (LineasAutoconsumo.Count == 0 && ProductoAutoconsumoAgregar > 0 && CantidadAutoconsumoAgregar > 0)
        {
            AgregarAutoconsumo();
            if (!string.IsNullOrWhiteSpace(Error)) return;
        }
        if (LineasAutoconsumo.Count == 0)
        {
            await MostrarSwalAsync("warning", "Sin productos", "Agrega al menos un producto antes de registrar el autoconsumo.");
            return;
        }
        if (!await ConfirmarSwalAsync("¿Confirmar autoconsumo?", $"Se descontarán <strong>{LineasAutoconsumo.Count}</strong> producto(s) por un total de <strong>{TotalAutoconsumo:C2}</strong>.", "Sí, registrar")) return;
        if (Autoconsumo.IdSucursal <= 0) Autoconsumo.IdSucursal = SucursalToma;
        Autoconsumo.Detalles = LineasAutoconsumo.Select(x => new EContaxInventarioAutoconsumoDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/autoconsumo?userId={_usuarioId}", Autoconsumo);
        if (string.IsNullOrWhiteSpace(Error))
        {
            LineasAutoconsumo.Clear();
            Autoconsumo.Descuento = 0; Autoconsumo.Observacion = null;
            ProductoAutoconsumoAgregar = 0; CantidadAutoconsumoAgregar = 0; UnidadAutoconsumoAgregar = "UNIDAD"; TextoProductoAutoconsumo = string.Empty;
            await GuardarBorradorLocalAsync();
        }
    }

    protected async Task RegistrarMermaAsync()
    {
        if (Merma.CodigoProducto <= 0 || Merma.Cantidad <= 0 || string.IsNullOrWhiteSpace(Merma.Justificacion))
        {
            await MostrarSwalAsync("warning", "Datos incompletos", "Selecciona el producto, cantidad mayor a cero y escribe la justificación.");
            return;
        }
        if (!await ConfirmarSwalAsync("¿Confirmar merma?", $"Se dará de baja <strong>{Merma.Cantidad:0.##}</strong> ({(UnidadMerma == "PAQUETE" ? "paquetes" : "unidades")}) de <strong>{System.Net.WebUtility.HtmlEncode(NombreProducto(Merma.CodigoProducto))}</strong>.", "Sí, registrar merma")) return;
        if (Merma.IdSucursal <= 0) Merma.IdSucursal = SucursalToma;
        var cantidadOriginal = Merma.Cantidad;
        var costoUnitarioMerma = CostoProducto(Merma.CodigoProducto);
        var nombreProdMerma = NombreProducto(Merma.CodigoProducto);
        var justifMerma = Merma.Justificacion;
        Merma.Cantidad = ConvertirCantidadBase(Merma.CodigoProducto, Merma.Cantidad, UnidadMerma);
        await EjecutarAsync($"api/e-contax/inventarios/mermas?userId={_usuarioId}", Merma);
        if (string.IsNullOrWhiteSpace(Error))
        {
            if (_usuarioId > 0 && Merma.Cantidad * costoUnitarioMerma > 0)
            {
                try
                {
                    await ContabilidadService.RegistrarAsientoMermaAsync(
                        _usuarioId,
                        $"MERMA-{Merma.CodigoProducto}-{DateTime.Now:yyyyMMddHHmm}",
                        DateTime.Today,
                        Math.Round(Merma.Cantidad * costoUnitarioMerma, 2),
                        CuentaContableMerma,
                        $"{nombreProdMerma}: {justifMerma}");
                }
                catch { }
            }
            Merma.CodigoProducto = 0;
            Merma.NumeroLote = null;
            Merma.FechaVencimiento = null;
            Merma.Cantidad = 0;
            Merma.Justificacion = string.Empty;
            Merma.EvidenciaBase64 = null;
            Merma.EvidenciaNombre = null;
            Merma.PdfBase64 = null;
            Merma.PdfNombre = null;
            _mermaFileKey++;
            _mermaPdfKey++;
            UnidadMerma = "UNIDAD";
            TextoProductoMerma = string.Empty;
            await GuardarBorradorLocalAsync();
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
            await MostrarSwalAsync("warning", "Atención", Error);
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
        _mermaFileKey++;
    }

    protected async Task OnPdfMermaSeleccionadoAsync(InputFileChangeEventArgs e)
    {
        Error = null;
        var archivo = e.File;
        if (archivo is null) return;
        const long maxBytes = 10 * 1024 * 1024;
        if (archivo.Size > maxBytes)
        {
            Error = "El PDF de justificación no puede superar los 10 MB.";
            await MostrarSwalAsync("warning", "Atención", Error);
            return;
        }
        await using var stream = archivo.OpenReadStream(maxBytes);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        Merma.PdfNombre = archivo.Name;
        Merma.PdfBase64 = Convert.ToBase64String(ms.ToArray());
    }

    protected void QuitarPdfMerma()
    {
        Merma.PdfBase64 = null;
        Merma.PdfNombre = null;
        _mermaPdfKey++;
    }

    protected void OnCambioUsarCostoReferencial()
    {
        if (!UsarCostoReferencialIngresoExterno)
            CostoIngresoExternoAgregar = null;
    }

    protected void AgregarIngresoExterno()
    {
        Error = null;
        if (ProductoIngresoExternoAgregar <= 0 || CantidadIngresoExternoAgregar <= 0 ||
            (!IngresoExternoPorUnidadBase && CantidadIngresoExternoAgregar != decimal.Truncate(CantidadIngresoExternoAgregar)) ||
            (UsarCostoReferencialIngresoExterno && (CostoIngresoExternoAgregar ?? -1m) < 0))
        {
            Error = "Ingresa una cantidad positiva y un costo válido. Los paquetes se ingresan completos.";
            _ = MostrarSwalAsync("warning", "Atención", Error);
            return;
        }

        var factor = FactorProducto(ProductoIngresoExternoAgregar);
        var cantidadBase = CantidadIngresoExternoAgregar * (IngresoExternoPorUnidadBase ? 1m : factor);
        var costoBase = (CostoIngresoExternoAgregar ?? 0m) / factor;
        LineasIngresoExterno.Add(new IngresoExternoLinea(ProductoIngresoExternoAgregar, cantidadBase, costoBase, UsarCostoReferencialIngresoExterno, LoteIngresoExternoAgregar, VencimientoIngresoExternoAgregar, IngresoExternoPorUnidadBase));
        ProductosIngresoRegistrado = [];
        LimpiarEditorIngresoExterno();
        _ = GuardarBorradorLocalAsync();
    }

    private void LimpiarEditorIngresoExterno()
    {
        ProductoIngresoExternoAgregar = 0;
        CantidadIngresoExternoAgregar = 0;
        CostoIngresoExternoAgregar = null;
        UsarCostoReferencialIngresoExterno = false;
        LoteIngresoExternoAgregar = null;
        VencimientoIngresoExternoAgregar = null;
        TextoProductoIngresoExterno = string.Empty;
        IngresoExternoPorUnidadBase = false;
    }

    protected async Task RegistrarIngresoExternoAsync()
    {
        if (Guardando) return;
        if (LineasIngresoExterno.Count == 0 && ProductoIngresoExternoAgregar > 0 && CantidadIngresoExternoAgregar > 0)
        {
            AgregarIngresoExterno();
            if (!string.IsNullOrWhiteSpace(Error)) return;
        }
        if (LineasIngresoExterno.Count == 0)
        {
            await MostrarSwalAsync("warning", "Sin productos", "Agrega al menos un producto antes de registrar el ingreso externo.");
            return;
        }
        if (!await ConfirmarSwalAsync("¿Confirmar ingreso externo?", $"Se sumarán <strong>{LineasIngresoExterno.Count}</strong> producto(s) al inventario sin crédito de IVA.", "Sí, registrar ingreso")) return;
        if (IngresoExterno.IdSucursal <= 0) IngresoExterno.IdSucursal = SucursalToma;
        IngresoExterno.Detalles = LineasIngresoExterno.Select(x => new EContaxInventarioIngresoExternoDetalleDto { CodigoProducto = x.CodigoProducto, Cantidad = x.Cantidad, PorUnidadBase = x.PorUnidadBase, CostoReferencial = x.CostoReferencial, UsarCostoReferencial = x.UsarCostoReferencial, NumeroLote = x.NumeroLote, FechaVencimiento = x.FechaVencimiento }).ToList();
        await EjecutarAsync($"api/e-contax/inventarios/ingreso-externo?userId={_usuarioId}", IngresoExterno, () =>
        {
            ProductosIngresoRegistrado = IngresoExterno.Detalles.Select(x => x.CodigoProducto).Distinct().ToList();
            SucursalIngresoRegistrado = IngresoExterno.IdSucursal;
            LineasIngresoExterno.Clear();
            IngresoExterno.Detalles.Clear();
            IngresoExterno.Observacion = null;
            LimpiarEditorIngresoExterno();
        });
    }

    private async Task<bool> ConfirmarSwalAsync(string titulo, string html, string textoConfirmar = "Sí, confirmar", string textoCancelar = "Cancelar")
    {
        var res = await JS.InvokeAsync<JsonElement>("Swal.fire", new
        {
            icon = "question",
            title = titulo,
            html,
            showCancelButton = true,
            confirmButtonText = textoConfirmar,
            cancelButtonText = textoCancelar,
            reverseButtons = true,
            focusCancel = true,
            buttonsStyling = false,
            customClass = new
            {
                popup = "numerica-swal-popup",
                title = "numerica-swal-title",
                htmlContainer = "numerica-swal-body",
                actions = "numerica-swal-actions",
                confirmButton = "numerica-swal-confirm",
                cancelButton = "numerica-swal-cancel"
            }
        });
        return res.TryGetProperty("isConfirmed", out var ok) && ok.GetBoolean();
    }

    private async Task MostrarSwalAsync(string icon, string titulo, string texto)
    {
        await JS.InvokeVoidAsync("Swal.fire", new
        {
            icon,
            title = titulo,
            text = texto,
            confirmButtonText = "Aceptar",
            buttonsStyling = false,
            customClass = new
            {
                popup = "numerica-swal-popup",
                title = "numerica-swal-title",
                htmlContainer = "numerica-swal-body",
                actions = "numerica-swal-actions",
                confirmButton = "numerica-swal-confirm"
            }
        });
    }

    private async Task EjecutarAsync<T>(string url, T payload, Action? alRegistrar = null)
    {
        if (Guardando) return;
        Guardando = true; Error = null; Mensaje = null;
        try
        {
            using var response = await Http.PostAsJsonAsync(url, payload);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await response.Content.ReadAsStringAsync());
            var resultado = await response.Content.ReadFromJsonAsync<EContaxInventarioOperacionResultadoDto>();
            Mensaje = resultado?.Mensaje ?? "Operación aplicada correctamente.";
            alRegistrar?.Invoke();
            await CargarAsync();
            await GuardarBorradorLocalAsync();
            StateHasChanged();
            await MostrarSwalAsync("success", "Operación registrada", Mensaje);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            await MostrarSwalAsync("error", "No se pudo completar", Error);
        }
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
            _ = MostrarSwalAsync("warning", "Atención", Error);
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
            _ = GuardarBorradorLocalAsync();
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
            _ = GuardarBorradorLocalAsync();
        }
    }

    protected void AgregarReserva()
    {
        if (SucursalToma <= 0)
        {
            Error = "Selecciona la sucursal de la reserva.";
            _ = MostrarSwalAsync("warning", "Atención", Error);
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
            _ = GuardarBorradorLocalAsync();
        }
    }

    protected void QuitarLinea(List<OperacionLinea> lineas, OperacionLinea linea)
    {
        lineas.Remove(linea);
        _ = GuardarBorradorLocalAsync();
    }

    protected void QuitarLineaIngresoExterno(IngresoExternoLinea linea)
    {
        LineasIngresoExterno.Remove(linea);
        _ = GuardarBorradorLocalAsync();
    }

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
            _ = MostrarSwalAsync("warning", "Atención", Error);
            return;
        }

        var acumulado = lineas.Where(x => x.CodigoProducto == codigoProducto).Sum(x => x.Cantidad) + cantidad;
        var disponible = DisponibleEnSucursal(codigoProducto, idSucursal);
        if (acumulado > disponible)
        {
            Error = $"La cantidad solicitada supera el disponible ({disponible:N2}).";
            _ = MostrarSwalAsync("warning", "Stock insuficiente", Error);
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
            _ = MostrarSwalAsync("warning", "Atención", Error);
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

    protected string TextoCantidadIngresoExterno(IngresoExternoLinea linea)
    {
        var factor = FactorProducto(linea.CodigoProducto);
        if (linea.PorUnidadBase || factor <= 1m)
            return $"{linea.Cantidad:0.####} {UnidadProducto(linea.CodigoProducto)}";
        var paquetes = linea.Cantidad / factor;
        return $"{paquetes:0.####} {(paquetes == 1m ? "paquete" : "paquetes")}";
    }

    protected sealed class IngresoExternoLinea
    {
        public bool PorUnidadBase { get; }

        public IngresoExternoLinea(int codigoProducto, decimal cantidad, decimal costoReferencial, bool usarCostoReferencial, string? numeroLote, DateTime? fechaVencimiento, bool porUnidadBase)
        {
            PorUnidadBase = porUnidadBase;
            CodigoProducto = codigoProducto;
            Cantidad = cantidad;
            CostoReferencial = costoReferencial;
            UsarCostoReferencial = usarCostoReferencial;
            NumeroLote = numeroLote;
            FechaVencimiento = fechaVencimiento;
        }
        public int CodigoProducto { get; }
        public decimal Cantidad { get; set; }
        public decimal CostoReferencial { get; set; }
        public bool UsarCostoReferencial { get; set; }
        public string? NumeroLote { get; set; }
        public DateTime? FechaVencimiento { get; set; }
    }

    private sealed record BorradorLineaDto(int CodigoProducto, decimal Cantidad);
    private sealed record BorradorIngresoExternoDto(int CodigoProducto, decimal Cantidad, decimal CostoReferencial, bool UsarCostoReferencial, string? NumeroLote, DateTime? FechaVencimiento, bool? PorUnidadBase = null);
    private sealed record BorradorTomaDto(int CodigoProducto, decimal StockContado, string? NumeroLote, DateTime? FechaVencimiento);
    private sealed class OperacionesBorradorLocalDto
    {
        public string? PestanaActiva { get; set; }
        public DateTime GuardadoEn { get; set; }
        public int AutoconsumoIdSucursal { get; set; }
        public int? AutoconsumoIdBodega { get; set; }
        public string? AutoconsumoTipoUso { get; set; }
        public string? AutoconsumoTipoDescuento { get; set; }
        public decimal AutoconsumoDescuento { get; set; }
        public string? AutoconsumoObservacion { get; set; }
        public List<BorradorLineaDto> LineasAutoconsumo { get; set; } = new();
        public int MermaIdSucursal { get; set; }
        public int? MermaIdBodega { get; set; }
        public int MermaCodigoProducto { get; set; }
        public string? TextoProductoMerma { get; set; }
        public string? MermaNumeroLote { get; set; }
        public DateTime? MermaFechaVencimiento { get; set; }
        public decimal MermaCantidad { get; set; }
        public string? MermaJustificacion { get; set; }
        public int IngresoExternoIdSucursal { get; set; }
        public int? IngresoExternoIdBodega { get; set; }
        public string? IngresoExternoObservacion { get; set; }
        public List<BorradorIngresoExternoDto> LineasIngresoExterno { get; set; } = new();
        public int? TransferenciaOrigen { get; set; }
        public int? TransferenciaDestino { get; set; }
        public string? TransferenciaObservacion { get; set; }
        public List<BorradorLineaDto> LineasTransferencia { get; set; } = new();
        public int DevolucionIdRecepcion { get; set; }
        public string? DevolucionObservacion { get; set; }
        public List<BorradorLineaDto> LineasDevolucion { get; set; } = new();
        public List<BorradorLineaDto> LineasReserva { get; set; } = new();
        public string? ObservacionToma { get; set; }
        public List<BorradorTomaDto> TomaConteos { get; set; } = new();
    }
}
