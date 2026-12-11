using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Simetric.Models;

[Table("SERVICIO_PRECIO_EMPRESA", Schema = "dbo")]
[PrimaryKey(nameof(IdEmpresa), nameof(CodigoProducto))]
public sealed class ServicioPrecioEmpresa
{
    public int IdEmpresa { get; set; }
    public int CodigoProducto { get; set; }
    [Precision(18, 2)]
    public decimal Precio { get; set; }
    public bool Oculto { get; set; }
}
