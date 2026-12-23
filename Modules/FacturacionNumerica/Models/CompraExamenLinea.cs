using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Simetric.Models;

/// <summary>Cantidad de un examen vendido que cobra una línea de la factura de compra del laboratorio externo.</summary>
[Table("COMPRA_EXAMEN_LINEA", Schema = "dbo")]
public sealed class CompraExamenLinea
{
    [Key]
    public int Id { get; set; }
    public int CodCompra { get; set; }
    /// <summary>Línea de la factura de compra (COMPRASDETALLEFAC).</summary>
    public int CodLineaCompra { get; set; }
    /// <summary>Línea de la factura de venta (DETALLEFACTURA).</summary>
    public int CodLinea { get; set; }
    public int IdEmpresa { get; set; }
    [Precision(18, 4)]
    public decimal Cantidad { get; set; }
    [Precision(18, 2)]
    public decimal CostoEstimado { get; set; }
    [Precision(18, 2)]
    public decimal CostoReal { get; set; }
    public int IdUsuario { get; set; }
    public DateTime Fecha { get; set; }
}
