namespace HosvetKardex.Web.Services;

public sealed class SoporteHub
{
    public event Action<int?>? OnCambio;

    public void NotificarCambio(int? idEmpresa = null)
    {
        try
        {
            OnCambio?.Invoke(idEmpresa);
        }
        catch
        {
            // Evitar que un suscriptor desconectado interrumpa la operación principal.
        }
    }
}
