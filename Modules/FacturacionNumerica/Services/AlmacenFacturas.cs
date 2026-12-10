using System.Globalization;

namespace Simetric.Services;

internal static class AlmacenFacturas
{
    internal static string Directorio(IWebHostEnvironment entorno, int idFactura) =>
        Path.Combine(entorno.ContentRootPath, "App_Data", "DocumentosPrivados", "FacturasGeneradas",
            idFactura.ToString(CultureInfo.InvariantCulture));

    internal static string Url(int idFactura, string ruta) =>
        $"/FacturasGeneradas/{idFactura}/{Uri.EscapeDataString(Path.GetFileName(ruta))}";
}
