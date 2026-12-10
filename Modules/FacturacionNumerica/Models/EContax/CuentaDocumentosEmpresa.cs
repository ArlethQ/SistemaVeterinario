using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Simetric.Models.EContax;

[Table("EMPRESA_CUENTA_DOCUMENTOS")]
public sealed class CuentaDocumentosEmpresa
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int IdEmpresa { get; set; }
    public int SaldoDocumentos { get; set; }
    public DateTime? FechaUltimaRecargaDocumentos { get; set; }
    public string? HistorialComprasDocumentosJson { get; set; }
}
