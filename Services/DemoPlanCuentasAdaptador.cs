using Simetric.Models.EContax;
namespace HosvetKardex.Web.Services;
public sealed class DemoPlanCuentasAdaptador
{
    public required Func<List<EContaxCuentaContable>> Cuentas { get; init; }
    public required Func<List<EContaxConfigCuentaContable>> Configuraciones { get; init; }
    public required Action<EContaxCuentaContable> Guardar { get; init; }
    public required Action<string, string> Configurar { get; init; }
    public required Func<Stream, (int Insertadas, int Actualizadas)> Importar { get; init; }
}
