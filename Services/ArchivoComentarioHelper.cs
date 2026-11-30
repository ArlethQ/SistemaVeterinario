using System.Text.Json;

namespace HosvetKardex.Web.Services;

public static class ArchivoComentarioHelper
{
    private const string ArchivoMetadata = "_metadata_comentarios.json";
    private static readonly object SyncLock = new();

    public static string? ObtenerComentarioPorUrl(string webRootPath, string? archivoUrl)
    {
        var (dir, nombre) = ResolverRutaFisica(webRootPath, archivoUrl);
        if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(nombre))
            return null;
        return ObtenerComentario(dir, nombre);
    }

    public static void GuardarComentarioPorUrl(string webRootPath, string? archivoUrl, string? comentario)
    {
        var (dir, nombre) = ResolverRutaFisica(webRootPath, archivoUrl);
        if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(nombre))
            return;
        GuardarComentario(dir, nombre, comentario);
    }

    public static Dictionary<string, string> LeerMapa(string directorioFisico)
    {
        if (string.IsNullOrWhiteSpace(directorioFisico))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var rutaMeta = Path.Combine(directorioFisico, ArchivoMetadata);
            lock (SyncLock)
            {
                if (!File.Exists(rutaMeta))
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(rutaMeta));
                return raw is null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(raw, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string? ObtenerComentario(string directorioFisico, string nombreArchivo)
    {
        if (string.IsNullOrWhiteSpace(directorioFisico) || string.IsNullOrWhiteSpace(nombreArchivo))
            return null;
        var mapa = LeerMapa(directorioFisico);
        return mapa.TryGetValue(nombreArchivo, out var val) && !string.IsNullOrWhiteSpace(val) ? val : null;
    }

    public static void GuardarComentario(string directorioFisico, string nombreArchivo, string? comentario)
    {
        if (string.IsNullOrWhiteSpace(directorioFisico) || string.IsNullOrWhiteSpace(nombreArchivo))
            return;

        try
        {
            lock (SyncLock)
            {
                Directory.CreateDirectory(directorioFisico);
                var rutaMeta = Path.Combine(directorioFisico, ArchivoMetadata);
                var mapa = File.Exists(rutaMeta)
                    ? (JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(rutaMeta)) ?? new Dictionary<string, string>())
                    : new Dictionary<string, string>();

                var claveExistente = mapa.Keys.FirstOrDefault(k => string.Equals(k, nombreArchivo, StringComparison.OrdinalIgnoreCase));
                if (claveExistente is not null)
                    mapa.Remove(claveExistente);

                if (!string.IsNullOrWhiteSpace(comentario))
                    mapa[nombreArchivo] = comentario.Trim();

                File.WriteAllText(rutaMeta, JsonSerializer.Serialize(mapa));
            }
        }
        catch
        {
            // No bloquear flujo clínico si falla metadato
        }
    }

    public static (string? Directorio, string? NombreArchivo) ResolverRutaFisica(string webRootPath, string? archivoUrl)
    {
        if (string.IsNullOrWhiteSpace(webRootPath) || string.IsNullOrWhiteSpace(archivoUrl))
            return (null, null);

        var limpia = archivoUrl.Split('?', '#')[0].TrimStart('/');
        if (string.IsNullOrWhiteSpace(limpia))
            return (null, null);

        var decodificada = Uri.UnescapeDataString(limpia);
        var rutaFisica = Path.Combine(webRootPath, decodificada.Replace('/', Path.DirectorySeparatorChar));
        return (Path.GetDirectoryName(rutaFisica), Path.GetFileName(rutaFisica));
    }
}
