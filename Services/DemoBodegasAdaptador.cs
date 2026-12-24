using Simetric.DTOs.EContax;
namespace HosvetKardex.Web.Services;
public sealed class DemoBodegasAdaptador
{
    public required string Sucursal { get; init; }
    public required Func<List<EContaxBodegaDto>> Listar { get; init; }
    public required Action<EContaxBodegaUpsertDto> Guardar { get; init; }
    public required Action<int,bool> Estado { get; init; }
}
