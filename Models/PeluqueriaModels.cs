namespace HosvetKardex.Web.Models;

public sealed class PeluqueriaServicioDto
{
    public int CodigoProducto { get; set; }
    public string CodigoPrincipal { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int? IdSubcategoria { get; set; }
    public string Subcategoria { get; set; } = string.Empty;
    public decimal PrecioUnitario { get; set; }
    public decimal TarifaIva { get; set; }
    public string CodigoImpuestoSri { get; set; } = "2";
}

public sealed class PeluqueriaProductoPreventivoDto
{
    public int CodigoProducto { get; set; }
    public string CodigoPrincipal { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Subcategoria { get; set; } = string.Empty;
    public string UnidadMedida { get; set; } = "UNIDAD";
    public decimal FactorConversion { get; set; } = 1m;
    public decimal PrecioUnitario { get; set; }
    public decimal TarifaIva { get; set; }
    public string CodigoImpuestoSri { get; set; } = "2";
    public bool ManejaInventario { get; set; }
    public decimal StockDisponible { get; set; }
    public bool TienePresentacionPaquete => FactorConversion > 1m;
    public decimal PrecioUnidadBase => FactorConversion > 1m
        ? Math.Round(PrecioUnitario / FactorConversion, 4, MidpointRounding.AwayFromZero)
        : PrecioUnitario;
    public decimal PaquetesDisponiblesExactos => FactorConversion > 1m
        ? Math.Round(StockDisponible / FactorConversion, 4, MidpointRounding.AwayFromZero)
        : StockDisponible;
    public decimal PaquetesDisponiblesEnteros => FactorConversion > 1m
        ? Math.Floor(StockDisponible / FactorConversion)
        : Math.Floor(StockDisponible);
}

public sealed class PeluqueriaPersonalDto
{
    public int IdUsuario { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
    public bool EsPeluqueroRol { get; set; }
}

public sealed class PeluqueriaPacienteBusquedaDto
{
    public int Nhcl { get; set; }
    public string MascotaNombre { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Raza { get; set; } = string.Empty;
    public int IdCliente { get; set; }
    public string ClienteNombre { get; set; } = string.Empty;
    public string ClienteIdentificacion { get; set; } = string.Empty;
    public string ClienteTelefono { get; set; } = string.Empty;
    public string ClienteCorreo { get; set; } = string.Empty;
}

public sealed class PeluqueriaSlotDto
{
    public string HoraInicio { get; set; } = string.Empty;
    public string HoraFin { get; set; } = string.Empty;
    public bool Disponible { get; set; }
    public string Motivo { get; set; } = "Disponible";
}

public sealed class PeluqueriaCitaDto
{
    public int IdCita { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto => $"PC-{FolioEmpresa:0000}";
    public int IdEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdCliente { get; set; }
    public int Nhcl { get; set; }
    public string MascotaNombre { get; set; } = string.Empty;
    public string ClienteNombre { get; set; } = string.Empty;
    public string? ClienteTelefono { get; set; }
    public int IdResponsable { get; set; }
    public string ResponsableNombre { get; set; } = string.Empty;
    public DateTime FechaCita { get; set; }
    public string HoraInicio { get; set; } = string.Empty;
    public string HoraFin { get; set; } = string.Empty;
    public int DuracionMinutos { get; set; } = 60;
    public string? ServiciosResumen { get; set; }
    public string? ServiciosIdsJson { get; set; }
    public string Estado { get; set; } = "PROGRAMADA";
    public string Origen { get; set; } = "WEB";
    public string? Observaciones { get; set; }
    public string? MotivoCancelacion { get; set; }
    public int? IdOrdenGenerada { get; set; }
    public long? OrdenFolioEmpresa { get; set; }
    public string? OrdenEstado { get; set; }
    public bool OrdenFacturada { get; set; }
    public string OrdenFolioTexto => OrdenFolioEmpresa is > 0
        ? $"PEL-{OrdenFolioEmpresa:0000}"
        : (IdOrdenGenerada is > 0 ? $"#{IdOrdenGenerada}" : "");
    public DateTime FechaCreacion { get; set; }
}

public sealed class PeluqueriaCrearCitaRequest
{
    public int IdLocalidad { get; set; }
    public int Nhcl { get; set; }
    public int IdResponsable { get; set; }
    public DateTime FechaCita { get; set; } = DateTime.Today;
    public string HoraInicio { get; set; } = string.Empty;
    public int DuracionMinutos { get; set; } = 60;
    public List<int> ServiciosIds { get; set; } = [];
    public string? Observaciones { get; set; }
    public string Origen { get; set; } = "WEB";
}

public sealed class PeluqueriaOrdenDetalleDto
{
    public int IdDetalle { get; set; }
    public int IdOrden { get; set; }
    public string TipoLinea { get; set; } = "SERVICIO"; // SERVICIO | APLICACION | INSUMO
    public string? SubtipoAplicacion { get; set; }
    public int CodigoProducto { get; set; }
    public string? CodigoPrincipal { get; set; }
    public string NombreItem { get; set; } = string.Empty;
    public string? Subcategoria { get; set; }
    public string? UnidadMedida { get; set; }
    public decimal FactorConversion { get; set; } = 1m;
    public bool PorPaquete { get; set; }
    public decimal Cantidad { get; set; }
    public decimal CantidadBase { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal TarifaIva { get; set; }
    public string CodigoImpuestoSri { get; set; } = "2";
    public decimal Subtotal { get; set; }
    public decimal ValorIva { get; set; }
    public decimal Total { get; set; }
    public bool ManejaInventario { get; set; }
    public decimal CantidadReservada { get; set; }
    public bool YaDescargadoInventario { get; set; }
    public int? IdVacuna { get; set; }
    public string? Observacion { get; set; }
    public DateTime FechaRegistro { get; set; }
}

public sealed class PeluqueriaEventoDto
{
    public int IdEvento { get; set; }
    public int IdOrden { get; set; }
    public string TipoEvento { get; set; } = string.Empty;
    public string? EstadoAnterior { get; set; }
    public string? EstadoNuevo { get; set; }
    public int? IdUsuario { get; set; }
    public string? NombreUsuario { get; set; }
    public string? RolUsuario { get; set; }
    public string? Detalle { get; set; }
    public DateTime FechaEvento { get; set; }
}

public sealed class PeluqueriaFotoDto
{
    public int IdFoto { get; set; }
    public int IdOrden { get; set; }
    public string Etapa { get; set; } = "DESPUES"; // ANTES | DURANTE | DESPUES
    public string NombreArchivo { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public DateTime FechaSubida { get; set; }
    public string Url { get; set; } = string.Empty;
}

public sealed class PeluqueriaOrdenResumenDto
{
    public int IdOrden { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto => $"PEL-{FolioEmpresa:0000}";
    public int IdEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdSucursalInventario { get; set; }
    public int? IdCita { get; set; }
    public int IdCliente { get; set; }
    public string ClienteNombre { get; set; } = string.Empty;
    public string? ClienteIdentificacion { get; set; }
    public string? ClienteTelefono { get; set; }
    public string? ClienteCorreo { get; set; }
    public int Nhcl { get; set; }
    public string MascotaNombre { get; set; } = string.Empty;
    public string? MascotaEspecie { get; set; }
    public string? MascotaRaza { get; set; }
    public int? IdResponsableAsignado { get; set; }
    public string ResponsableNombre { get; set; } = string.Empty;
    public int? IdUsuarioCreo { get; set; }
    public int? IdUsuarioInicio { get; set; }
    public string UsuarioInicioNombre { get; set; } = string.Empty;
    public int? IdUsuarioFinalizo { get; set; }
    public string Estado { get; set; } = "EN_ESPERA"; // EN_ESPERA | PREPARANDO | EN_SERVICIO | LISTO_RETIRO | ENTREGADO | CANCELADO
    public string? Temperamento { get; set; }
    public decimal? Peso { get; set; }
    public decimal? Temperatura { get; set; }
    public string? EstadoPelaje { get; set; }
    public string? AlergiasAdvertencias { get; set; }
    public string? ObservacionesIngreso { get; set; }
    public string? NotasPeluquero { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaInicio { get; set; }
    public DateTime? FechaInicioBano { get; set; }
    public DateTime? FechaInicioCorte { get; set; }
    public DateTime? FechaPreparando { get; set; }
    public DateTime? FechaEnServicio { get; set; }
    public DateTime? FechaListoRetiro { get; set; }
    public DateTime? FechaEntrega { get; set; }
    public DateTime FechaActualizacion { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TotalIva { get; set; }
    public decimal Total { get; set; }
    public bool EnviadoFacturacion { get; set; }
    public bool Facturado { get; set; }
    public int? CodFactura { get; set; }
    public string? NumeroFactura { get; set; }
    public DateTime? FechaFacturado { get; set; }
    public int CantidadItems { get; set; }
    public int CantidadFotos { get; set; }
    public List<PeluqueriaOrdenDetalleDto> Items { get; set; } = [];
    public List<PeluqueriaFotoDto> Fotos { get; set; } = [];
    public List<PeluqueriaEventoDto> Eventos { get; set; } = [];
}

public sealed class PeluqueriaTriajeUpdateRequest
{
    public int IdOrden { get; set; }
    public string? Temperamento { get; set; }
    public decimal? Peso { get; set; }
    public decimal? Temperatura { get; set; }
    public string? EstadoPelaje { get; set; }
    public string? AlergiasAdvertencias { get; set; }
    public string? ObservacionesIngreso { get; set; }
    public string? NotasPeluquero { get; set; }
}

public sealed class PeluqueriaAplicacionRequest
{
    public int IdOrden { get; set; }
    public string Subtipo { get; set; } = "Antiparasitario externo"; // Antiparasitario externo | Desparasitación | Vacunación
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; } = 1m;
    public bool PorPaquete { get; set; } = true;
    public DateTime? FechaProxima { get; set; }
    public string? Observacion { get; set; }
}

public sealed class PeluqueriaInsumoRequest
{
    public int IdOrden { get; set; }
    public int CodigoProducto { get; set; }
    public decimal Cantidad { get; set; } = 1m;
    public bool PorPaquete { get; set; } = true;
    public string? Observacion { get; set; }
}

public sealed class PeluqueriaResultadoDto
{
    public bool Exito { get; set; }
    public string Mensaje { get; set; } = string.Empty;
    public int Id { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto { get; set; } = string.Empty;
}
