namespace HosvetKardex.Web.Services;

public sealed class LicenciaEmpresaHub
{
    public event Action<int>? OnCambio;

    public void NotificarCambio(int idEmpresa)
    {
        var handlers = OnCambio;
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<int>>())
        {
            try
            {
                handler(idEmpresa);
            }
            catch
            {
                // Ignora errores de un circuito individual desconectado.
            }
        }
    }
}
