using Microsoft.AspNetCore.Components.Forms;

namespace HosvetKardex.Web.Services;

internal static class AlmacenClinicoPrivado
{
    internal static string Raiz(IWebHostEnvironment entorno) =>
        Path.Combine(entorno.ContentRootPath, "App_Data", "DocumentosPrivados");

    internal static string DirectorioAutorizaciones(IWebHostEnvironment entorno, int nhcl) =>
        Path.Combine(Raiz(entorno), "archivosPacientes", nhcl.ToString(), "autorizaciones");

    internal static async Task<string> GuardarImagenConsentimientoAsync(IWebHostEnvironment entorno, int nhcl,
        IBrowserFile archivo, long limite)
    {
        if (nhcl <= 0) throw new InvalidOperationException("Selecciona un paciente para adjuntar la imagen.");

        var extension = Path.GetExtension(archivo.Name).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".bmp"))
            throw new InvalidDataException("El formato de la imagen no está permitido.");

        var directorio = Path.Combine(Raiz(entorno), "archivosPacientes", nhcl.ToString(), "imagenes-consentimiento");
        Directory.CreateDirectory(directorio);
        var nombre = $"{Guid.NewGuid():N}{extension}";
        await using var origen = archivo.OpenReadStream(limite);
        await using var destino = new FileStream(Path.Combine(directorio, nombre), FileMode.CreateNew);
        await origen.CopyToAsync(destino);
        return $"/archivosPacientes/{nhcl}/imagenes-consentimiento/{nombre}";
    }

    internal static string RaizDeArchivo(IWebHostEnvironment entorno, string? url)
    {
        var raiz = Raiz(entorno);
        var (directorio, nombre) = ArchivoComentarioHelper.ResolverRutaFisica(raiz, url);
        return directorio is not null && nombre is not null && File.Exists(Path.Combine(directorio, nombre))
            ? raiz : entorno.WebRootPath;
    }
}
