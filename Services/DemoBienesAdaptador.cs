using Simetric.Models.EContax;
using Simetric.Services.EContax;

namespace HosvetKardex.Web.Services;

public sealed class DemoBienesAdaptador
{
    public required Func<List<EContaxAfCategoria>> Categorias { get; init; }
    public required Func<DateTime, List<EContaxAfSaldo>> Saldos { get; init; }
    public required Func<DateTime, int, List<EContaxAfMovimiento>> Historial { get; init; }
    public required Action<EContaxAfActivo, DateTime, decimal, decimal, bool, string, string> Crear { get; init; }
    public required Action<int, EContaxAfMovimiento> Mover { get; init; }
}
