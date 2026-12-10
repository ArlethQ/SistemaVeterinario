namespace Simetric.Services;

internal static class ArchivosComprobantes
{
    internal static string Raiz(string contentRoot) => Path.Combine(contentRoot, "App_Data", "DocumentosPrivados");

    internal static string Privado(string contentRoot, params string[] partes) => Path.Combine(Raiz(contentRoot), Path.Combine(partes));

    internal static string Existente(string contentRoot, string webRoot, params string[] partes)
    {
        var privado = Privado(contentRoot, partes);
        if (File.Exists(privado)) return privado;
        var anterior = Path.Combine(webRoot, Path.Combine(partes));
        return File.Exists(anterior) ? anterior : privado;
    }
}
