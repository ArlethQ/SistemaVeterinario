using Microsoft.AspNetCore.Components.Forms;

namespace HosvetKardex.Web.Services;

internal sealed record FotoPaciente(string Nombre, string Extension, string TipoContenido, byte[] Datos)
{
    internal const int LimiteBytes = 5 * 1024 * 1024;

    internal string VistaPrevia => $"data:{TipoContenido};base64,{Convert.ToBase64String(Datos)}";

    internal static async Task<FotoPaciente> LeerAsync(IBrowserFile archivo)
    {
        var extension = Path.GetExtension(archivo.Name).ToLowerInvariant();
        var tipoContenido = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => throw new InvalidDataException("Seleccione una imagen JPG, PNG o WEBP.")
        };
        if (archivo.Size > LimiteBytes)
            throw new InvalidDataException("La imagen no puede superar 5 MB.");

        await using var entrada = archivo.OpenReadStream(LimiteBytes);
        using var memoria = new MemoryStream();
        await entrada.CopyToAsync(memoria);
        return new FotoPaciente(archivo.Name, extension, tipoContenido, memoria.ToArray());
    }

    internal async Task GuardarAsync(string webRoot, int nhcl)
    {
        var directorio = Path.Combine(webRoot, "PacientesFotos");
        Directory.CreateDirectory(directorio);
        var destino = Path.Combine(directorio, $"{nhcl}{Extension}");
        var temporal = Path.Combine(directorio, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporal, Datos);
            File.Move(temporal, destino, overwrite: true);
            foreach (var anterior in Directory.EnumerateFiles(directorio, $"{nhcl}.*"))
            {
                if (!string.Equals(anterior, destino, StringComparison.OrdinalIgnoreCase))
                    File.Delete(anterior);
            }
        }
        finally
        {
            File.Delete(temporal);
        }
    }
}
