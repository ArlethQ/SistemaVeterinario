namespace Simetric.Models.EContax;

public sealed class EContaxReglaAsiento
{
    public int IdRegla { get; set; }
    public int IdEmpresa { get; set; }
    public string CodigoEvento { get; set; } = string.Empty;
    public string NombreEvento { get; set; } = string.Empty;
    public string Modulo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public bool GenerarAutomaticamente { get; set; } = true;
    public string TipoAsiento { get; set; } = "DIARIO";
    public string EstadoInicial { get; set; } = "CONTABILIZADO"; // CONTABILIZADO | BORRADOR
    public string EtiquetaDebito { get; set; } = "Cuenta Débito";
    public string CuentaDebitoCodigo { get; set; } = string.Empty;
    public string EtiquetaCredito { get; set; } = "Cuenta Crédito";
    public string CuentaCreditoCodigo { get; set; } = string.Empty;
    public string? CuentaCreditoServiciosCodigo { get; set; }
    public string? EtiquetaImpuesto { get; set; }
    public string? CuentaImpuestoCodigo { get; set; }
    public string PlantillaGlosa { get; set; } = string.Empty;
    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;
}
