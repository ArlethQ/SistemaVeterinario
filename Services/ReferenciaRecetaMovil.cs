namespace HosvetKardex.Web.Services;

// Solo se construye desde el alcance móvil autenticado, nunca desde datos del cliente.
public sealed class ReferenciaRecetaMovil
{
    public int IdEmpresa { get; set; }
    public string Empresa { get; set; } = "";
    public string Sucursal { get; set; } = "";
    public string? FolioOrden { get; set; }
    public string? FolioNhcl { get; set; }
    public byte[]? Logo { get; set; }
}
