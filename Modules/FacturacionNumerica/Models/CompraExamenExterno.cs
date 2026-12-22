using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Simetric.Models;

/// <summary>Examen vendido (línea de factura) cubierto por una factura de compra del laboratorio externo.</summary>
[Table("COMPRA_EXAMEN_EXTERNO", Schema = "dbo")]
public sealed class CompraExamenExterno
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int CodLinea { get; set; }
    public int CodCompra { get; set; }
    public int IdEmpresa { get; set; }
    [Precision(18, 2)]
    public decimal CostoEstimado { get; set; }
    [Precision(18, 2)]
    public decimal CostoReal { get; set; }
    public int IdUsuario { get; set; }
    public DateTime Fecha { get; set; }
}
