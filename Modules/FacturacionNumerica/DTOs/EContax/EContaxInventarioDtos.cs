namespace Simetric.DTOs.EContax;

public sealed class EContaxInventarioItemDto
{
    public int CodigoProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string? NombreProducto { get; set; }
    public int IdSucursal { get; set; }
    public string? NombreSucursal { get; set; }
    public int? IdBodega { get; set; }
    public string? NombreBodega { get; set; }
    public string UnidadMedida { get; set; } = "UNIDAD";
    public decimal FactorConversion { get; set; } = 1m;
    public decimal StockActual { get; set; }
    public decimal StockReservado { get; set; }
    public decimal StockDisponible => Math.Max(0, StockActual - StockReservado);
    public decimal StockDisponibleVigente { get; set; }
    public decimal StockMinimo { get; set; }
    public decimal StockMaximo { get; set; }
    public decimal CostoPromedio { get; set; }
    public string? Alerta { get; set; }
    public string? AlertaVencimiento { get; set; }
    public bool TieneLotePorVencer { get; set; }
    public DateTime? ProximoVencimiento { get; set; }
    public decimal CantidadProximoVencimiento { get; set; }
    public decimal CantidadVencida { get; set; }
}

public sealed class EContaxInventarioDashboardDto
{
    public string? EmpresaNombre { get; set; }
    public string? EmpresaRuc { get; set; }
    public string MetodoValoracion { get; set; } = "PROMEDIO";
    public bool PuedeEditar { get; set; }
    public bool PuedeConsultarTodasSucursales { get; set; }
    public int TotalProductos { get; set; }
    public decimal StockTotal { get; set; }
    public int ProductosBajoMinimo { get; set; }
    public int ProductosSobreMaximo { get; set; }
    public int LotesPorVencer { get; set; }
    public int LotesPorVencer7Dias { get; set; }
    public int LotesVencidos { get; set; }
    public decimal ValorInventario { get; set; }
    public List<EContaxSucursalDto> Sucursales { get; set; } = new();
    public List<EContaxBodegaDto> Bodegas { get; set; } = new();
    public List<EContaxInventarioItemDto> Items { get; set; } = new();
}

public sealed record EContaxLoteDescontadoDto(long IdLote, string? NumeroLote, decimal Cantidad);

public sealed class EContaxInventarioMovimientoDto
{
    public string? UnidadMedida { get; set; }
    public List<EContaxLoteDescontadoDto> LotesDescontados { get; set; } = [];
    public long IdMovimiento { get; set; }
    public int IdUsuario { get; set; }
    public string? NombreUsuario { get; set; }
    public DateTime FechaMovimiento { get; set; }
    public string TipoMovimiento { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal CostoUnitario { get; set; }
    public decimal CostoTotal { get; set; }
    public decimal SaldoCantidad { get; set; }
    public decimal SaldoCosto { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
    public string MetodoValoracion { get; set; } = "PROMEDIO";
    public string? Referencia { get; set; }
    public string? Observacion { get; set; }
    public string? EvidenciaRuta { get; set; }
    public string? PdfRuta { get; set; }
}

public sealed class EContaxInventarioKardexDto
{
    public int CodigoProducto { get; set; }
    public int IdSucursal { get; set; }
    public string? NombreProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string? NombreSucursal { get; set; }
    public int? IdBodega { get; set; }
    public string? NombreBodega { get; set; }
    public string UnidadMedida { get; set; } = "UNIDAD";
    public decimal FactorConversion { get; set; } = 1m;
    public decimal StockActual { get; set; }
    public decimal StockReservado { get; set; }
    public decimal StockDisponible => Math.Max(0, StockActual - StockReservado);
    public decimal CostoPromedio { get; set; }
    public string MetodoValoracion { get; set; } = "PROMEDIO";
    public bool PuedeEditar { get; set; }
    public bool PuedeConsultarTodasSucursales { get; set; }
    public List<EContaxSucursalDto> Sucursales { get; set; } = new();
    public List<EContaxInventarioMovimientoDto> Movimientos { get; set; } = new();
}

public sealed class EContaxInventarioAjusteDto
{
    public int CodigoProducto { get; set; }
    public int? IdSucursal { get; set; }
    public int? IdBodega { get; set; }
    public string TipoMovimiento { get; set; } = "ENTRADA";
    public decimal Cantidad { get; set; }
    public decimal? CostoUnitario { get; set; }
    public decimal? StockMinimo { get; set; }
    public decimal? StockMaximo { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioTransferenciaDto
{
    public int? IdSucursalOrigen { get; set; }
    public int? IdSucursalDestino { get; set; }
    public List<EContaxInventarioOperacionDetalleDto> Detalles { get; set; } = new();
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioDevolucionDto
{
    public int IdRecepcion { get; set; }
    public List<EContaxInventarioOperacionDetalleDto> Detalles { get; set; } = new();
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioOperacionDetalleDto
{
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; }
}

public sealed class EContaxInventarioTomaFisicaDto
{
    public int? IdSucursal { get; set; }
    public List<EContaxInventarioTomaFisicaDetalleDto> Detalles { get; set; } = new();
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioTomaFisicaDetalleDto
{
    public int CodigoProducto { get; set; }
    public decimal StockContado { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
}

public sealed record EContaxConteoLoteDto(long IdLote, string? NumeroLote, DateTime? FechaVencimiento, decimal StockSistema)
{
    public decimal StockContado { get; set; } = StockSistema;
    public DateTime? FechaVencimientoEditada { get; set; } = FechaVencimiento;
}

public sealed class EContaxInventarioReservaDto
{
    public int CodigoProducto { get; set; }
    public int? IdSucursal { get; set; }
    public decimal Cantidad { get; set; }
    public List<EContaxInventarioOperacionDetalleDto> Detalles { get; set; } = new();
    public string? Referencia { get; set; }
    public string? Observacion { get; set; }
    public string? EvidenciaRuta { get; set; }
    public string? PdfRuta { get; set; }
}

public sealed class EContaxInventarioRevalorizacionDto
{
    public int CodigoProducto { get; set; }
    public int? IdSucursal { get; set; }
    public decimal CostoUnitario { get; set; }
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioOperacionResultadoDto
{
    public string Numero { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
}

public sealed class EContaxInventarioConfiguracionDto
{
    public string MetodoValoracion { get; set; } = "PROMEDIO";
}

public sealed class EContaxInventarioReporteFiltroDto
{
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }
    public int? IdSucursal { get; set; }
    public int? CodigoProducto { get; set; }
    public string? Producto { get; set; }
    public string? TipoMovimiento { get; set; }
}

public sealed class EContaxInventarioReporteMovimientoDto
{
    public long IdMovimiento { get; set; }
    public string? UnidadMedida { get; set; }
    public List<EContaxLoteDescontadoDto> LotesDescontados { get; set; } = [];
    public DateTime FechaMovimiento { get; set; }
    public int IdUsuario { get; set; }
    public string? NombreUsuario { get; set; }
    public int CodigoProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string? NombreProducto { get; set; }
    public int IdSucursal { get; set; }
    public string? NombreSucursal { get; set; }
    public string TipoMovimiento { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal CostoUnitario { get; set; }
    public decimal CostoTotal { get; set; }
    public decimal SaldoCantidad { get; set; }
    public decimal SaldoCosto { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
    public string? Referencia { get; set; }
    public string? Observacion { get; set; }
    public string? EvidenciaRuta { get; set; }
    public string? PdfRuta { get; set; }
}

public sealed class EContaxInventarioReporteDto
{
    public int? IdEmpresa { get; set; }
    public DateTime GeneradoEn { get; set; } = DateTime.Now;
    public decimal TotalEntradas { get; set; }
    public decimal TotalSalidas { get; set; }
    public decimal ValorEntradas { get; set; }
    public decimal ValorSalidas { get; set; }
    public List<EContaxSucursalDto> Sucursales { get; set; } = new();
    public List<EContaxInventarioReporteMovimientoDto> Movimientos { get; set; } = new();
}

public sealed class EContaxProductoParaStockDto
{
    public int CodigoProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string? NombreProducto { get; set; }
    public string? Categoria { get; set; }
    public string UnidadMedida { get; set; } = "UNIDAD";
    public decimal FactorConversion { get; set; } = 1m;
    public decimal CostoReferencia { get; set; }
    public decimal StockActual { get; set; }
    public decimal StockMinimo { get; set; }
    public decimal StockMaximo { get; set; }
    public bool TieneExistencia { get; set; }
}

public sealed class EContaxProductosParaStockRespuestaDto
{
    public bool PuedeEditar { get; set; }
    public int IdSucursalActiva { get; set; }
    public List<EContaxSucursalDto> Sucursales { get; set; } = new();
    public List<EContaxProductoParaStockDto> Productos { get; set; } = new();
}

public sealed class EContaxInicializarStockItemDto
{
    public int CodigoProducto { get; set; }
    public int IdSucursal { get; set; }
    public decimal Cantidad { get; set; }
    public decimal? CostoUnitario { get; set; }
    public decimal? StockMinimo { get; set; }
    public decimal? StockMaximo { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
    public string? Observacion { get; set; }
}

public sealed class EContaxInventarioAutoconsumoDetalleDto
{
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; }
}

public sealed class EContaxInventarioAutoconsumoDto
{
    public int IdSucursal { get; set; }
    public int? IdBodega { get; set; }
    public string TipoDescuento { get; set; } = "PORCENTAJE";
    public decimal Descuento { get; set; }
    public string TipoUso { get; set; } = "USO_INTERNO";
    public string? Observacion { get; set; }
    public List<EContaxInventarioAutoconsumoDetalleDto> Detalles { get; set; } = new();
}

public sealed class EContaxInventarioMermaDto
{
    public int IdSucursal { get; set; }
    public int? IdBodega { get; set; }
    public int CodigoProducto { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
    public decimal Cantidad { get; set; }
    public string Justificacion { get; set; } = string.Empty;
    public string? EvidenciaBase64 { get; set; }
    public string? EvidenciaNombre { get; set; }
    public string? PdfBase64 { get; set; }
    public string? PdfNombre { get; set; }
}

public sealed class EContaxInventarioIngresoExternoDetalleDto
{
    public bool PorUnidadBase { get; set; }
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; }
    public decimal CostoReferencial { get; set; }
    public bool UsarCostoReferencial { get; set; }
    public string? NumeroLote { get; set; }
    public DateTime? FechaVencimiento { get; set; }
}

public sealed class EContaxInventarioIngresoExternoDto
{
    public int IdSucursal { get; set; }
    public int? IdBodega { get; set; }
    public string? Observacion { get; set; }
    public List<EContaxInventarioIngresoExternoDetalleDto> Detalles { get; set; } = new();
}
