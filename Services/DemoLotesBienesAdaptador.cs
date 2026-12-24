using Simetric.Services.EContax;
namespace HosvetKardex.Web.Services;
public sealed class DemoLotesBienesAdaptador
{
    public required Func<List<EContaxAfLoteResumen>> Lotes { get; init; }
    public required Func<DateTime?> Periodo { get; init; }
    public required Func<int,List<EContaxAfDetalleResumen>> Detalle { get; init; }
    public required Action<DateTime> Simular { get; init; }
    public required Action<string,int> Operar { get; init; }
}
