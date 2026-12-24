namespace HosvetKardex.Web.Models;

public sealed class PetshopConfigSucursalDto
{
    public int IdConfig { get; set; }
    public int IdEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public string DireccionSucursal { get; set; } = string.Empty;
    public string TelefonoSucursal { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public string ModalidadEntrega { get; set; } = "AMBAS"; // TIENDA | DOMICILIO | AMBAS
    public decimal CostoEnvio { get; set; }
    public bool PermiteEfectivo { get; set; } = true;
    public bool PermiteTarjeta { get; set; } = true;
    public bool PermiteTransferencia { get; set; } = true;
    public bool PermiteDeuna { get; set; } = true;
    public string? DatosTransferencia { get; set; }
    public string? DatosDeuna { get; set; }
    public string? ObservacionesTienda { get; set; }
    public DateTime? FechaActualizacion { get; set; }
    public int CantidadPublicados { get; set; }
}

public sealed class PetshopProductoDto
{
    public int CodigoProducto { get; set; }
    public string CodigoPrincipal { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int? IdCategoria { get; set; }
    public string Categoria { get; set; } = string.Empty;
    public string Subcategoria { get; set; } = string.Empty;
    public string UnidadMedida { get; set; } = "UNIDAD";
    public decimal FactorConversion { get; set; } = 1m;
    public decimal PrecioUnitario { get; set; }
    public bool TienePresentacionPaquete => FactorConversion > 1m;
    public decimal PrecioUnidadBase => FactorConversion > 1m
        ? Math.Round(PrecioUnitario / FactorConversion, 4, MidpointRounding.AwayFromZero)
        : PrecioUnitario;
    public decimal PaquetesDisponiblesEnteros => ManejaInventario && FactorConversion > 1m
        ? Math.Floor(StockDisponible / FactorConversion)
        : 0m;
    public decimal PaquetesDisponiblesExactos => ManejaInventario && FactorConversion > 1m
        ? Math.Round(StockDisponible / FactorConversion, 2, MidpointRounding.AwayFromZero)
        : 0m;
    public decimal TarifaIva { get; set; }
    public string CodigoImpuestoSri { get; set; } = "2";
    public bool ManejaInventario { get; set; } = true;
    public decimal StockActual { get; set; }
    public decimal StockReservado { get; set; }
    public decimal StockDisponible { get; set; }
    public bool Publicado { get; set; }
    public bool AgotadoManual { get; set; }
    public bool SinStockAutomatico => ManejaInventario && StockDisponible <= 0m;
    public bool OutOfStock => AgotadoManual || SinStockAutomatico;
    public string? ModalidadOverride { get; set; }
    public string ModalidadEfectiva { get; set; } = "AMBAS";
    public string? DescripcionPetshop { get; set; }
    public string? FotoNombre { get; set; }
    public string? FotoUrl { get; set; }
}

public sealed class PetshopProductoGuardarRequest
{
    public int CodigoProducto { get; set; }
    public bool Publicado { get; set; }
    public bool AgotadoManual { get; set; }
    public string? ModalidadOverride { get; set; } // null/"" = heredar | TIENDA | DOMICILIO | AMBAS
    public string? DescripcionPetshop { get; set; }
}

public sealed class PetshopPedidoDetalleDto
{
    public int IdDetalle { get; set; }
    public int IdPedido { get; set; }
    public int CodigoProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string NombreProducto { get; set; } = string.Empty;
    public bool ManejaInventario { get; set; }
    public string? UnidadMedida { get; set; }
    public decimal Cantidad { get; set; }
    public decimal CantidadReservada { get; set; }
    public decimal FactorConversion { get; set; } = 1m;
    public bool PorPaquete { get; set; }
    public decimal CantidadBase => PorPaquete && FactorConversion > 1m
        ? Math.Round(Cantidad * FactorConversion, 4, MidpointRounding.AwayFromZero)
        : Cantidad;
    public decimal PrecioUnitario { get; set; }
    public decimal TarifaIva { get; set; }
    public string CodigoImpuestoSri { get; set; } = "2";
    public decimal Subtotal { get; set; }
    public decimal ValorIva { get; set; }
    public decimal Total { get; set; }
    public string EstadoLinea { get; set; } = "RESERVADO"; // RESERVADO | FACTURADO | LIBERADO
}

public sealed class PetshopPedidoResumenDto
{
    public int IdPedido { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto => $"PET-{FolioEmpresa:0000}";
    public int IdEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdSucursalInventario { get; set; }
    public int IdCliente { get; set; }
    public string ClienteNombre { get; set; } = string.Empty;
    public string? ClienteIdentificacion { get; set; }
    public string? ClienteTelefono { get; set; }
    public string? ClienteCorreo { get; set; }
    public string ModalidadEntrega { get; set; } = "TIENDA"; // TIENDA | DOMICILIO
    public string? DireccionEntrega { get; set; }
    public string? ReferenciaEntrega { get; set; }
    public string MetodoPago { get; set; } = "EFECTIVO"; // EFECTIVO | TARJETA | TRANSFERENCIA | DEUNA
    public decimal CostoEnvio { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TotalIva { get; set; }
    public decimal Total { get; set; }
    public string Estado { get; set; } = "RESERVADO"; // RESERVADO | EN_PREPARACION | LISTO_RETIRO | EN_CAMINO | FACTURADO | CANCELADO
    public string Origen { get; set; } = "MOVIL"; // MOVIL | WEB
    public string? ObservacionesCliente { get; set; }
    public string? MotivoCancelacion { get; set; }
    public string? CanceladoPor { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime FechaActualizacion { get; set; }
    public DateTime? FechaFacturado { get; set; }
    public int? CodFactura { get; set; }
    public string? NumeroFactura { get; set; }
    public int CantidadItems { get; set; }
    public List<PetshopPedidoDetalleDto> Items { get; set; } = [];
}

public sealed class PetshopCrearPedidoItemRequest
{
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; }
    public bool? PorPaquete { get; set; }
}

public sealed class PetshopCrearPedidoRequest
{
    public int IdLocalidad { get; set; }
    public int IdCliente { get; set; }
    public string ModalidadEntrega { get; set; } = "TIENDA";
    public string? DireccionEntrega { get; set; }
    public string? ReferenciaEntrega { get; set; }
    public string MetodoPago { get; set; } = "EFECTIVO";
    public string? ObservacionesCliente { get; set; }
    public string Origen { get; set; } = "WEB";
    public List<PetshopCrearPedidoItemRequest> Items { get; set; } = [];
}

public sealed class PetshopResultadoOperacionDto
{
    public bool Exito { get; set; }
    public string Mensaje { get; set; } = string.Empty;
    public int IdPedido { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto => FolioEmpresa > 0 ? $"PET-{FolioEmpresa:0000}" : string.Empty;
}

public sealed class PetshopClienteBusquedaDto
{
    public int IdCliente { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Identificacion { get; set; }
    public string? Telefono { get; set; }
    public string? Correo { get; set; }
    public string? Direccion { get; set; }
}

public sealed class PetshopCategoriaDto
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
}
