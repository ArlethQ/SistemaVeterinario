using System.Net;
using HosvetKardex.Web.Data;
using SkiaSharp;
using Microsoft.JSInterop;

namespace HosvetKardex.Web.Services;

public sealed class IdentidadDocumento
{
    public const string CampoLogo = "<!--hosvet-logo-empresa-->";

    private static readonly System.Text.RegularExpressions.Regex RegexLogoSistema =
        new(@"<img\b[^>]*\bsrc\s*=\s*[""']/?imagenes/(?:numerica_veterinaria_logo\.png|veterinaria\.jpg)[""'][^>]*/?>",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex RegexMarcaSistema =
        new(@"NUM[EÉ]RICA\s+SOFTWARE",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string ReemplazarMarcaSistema(string html, string? nombreEmpresa)
    {
        if (string.IsNullOrEmpty(html)) return string.Empty;
        var sinLogo = RegexLogoSistema.Replace(html, CampoLogo);
        if (string.IsNullOrWhiteSpace(nombreEmpresa)) return sinLogo;
        var nombreCodificado = WebUtility.HtmlEncode(nombreEmpresa.Trim());
        return RegexMarcaSistema.Replace(sinLogo, match =>
            match.Value == match.Value.ToUpperInvariant()
                ? nombreCodificado.ToUpperInvariant()
                : nombreCodificado);
    }

    public int IdEmpresa { get; init; }
    public string Nombre { get; init; } = "";
    public byte[]? Logo { get; init; }
    public string? LogoUrl => Logo is null ? null : "data:image/png;base64," + Convert.ToBase64String(Logo);

    public string AnteponerA(string html)
    {
        var (contenido, encabezado) = PrepararHtml(html);
        return encabezado + contenido;
    }

    public (string Contenido, string Encabezado) PrepararHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(Nombre) && Logo is null)
            return (html.Replace(CampoLogo, "", StringComparison.Ordinal), "");

        var logoUrl = LogoUrl;
        var ubicacionManual = html.Contains(CampoLogo, StringComparison.Ordinal);
        var logoEnContenido = logoUrl is null ? "" : ImagenLogo(logoUrl);
        var logoEnEncabezado = !ubicacionManual && logoUrl is not null
            ? ImagenLogo(logoUrl) + " "
            : "";
        var encabezado = $"<div style=\"margin:0 0 8px;padding-bottom:5px;border-bottom:1px solid #cbd5e1\">{logoEnEncabezado}<strong>{WebUtility.HtmlEncode(Nombre)}</strong></div>";
        return (html.Replace(CampoLogo, logoEnContenido, StringComparison.Ordinal), encabezado);
    }

    private static string ImagenLogo(string url) =>
        $"<img src=\"{url}\" alt=\"Logo de la empresa\" style=\"max-width:104px;max-height:48px;width:auto;height:auto;vertical-align:middle\">";
}

public sealed class IdentidadDocumentosService(ISqlDataService db, SessionStateService session)
{
    public const int MaxLogo = 2 * 1024 * 1024;

    private const string EmpresaActiva = """
        FROM dbo.EMPRESA empresa
        JOIN dbo.vt_usuarioContexto u ON u.idEmpresa = empresa.idEmpresa
        JOIN dbo.vt_localidades l ON l.idEmpresa = empresa.idEmpresa AND l.loc_id = @Localidad
        WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND empresa.estado = 1
          AND ISNULL(l.loc_estado, 'A') = 'A' AND
        """ + " " + AuthService.AlcanceLocalidadUsuario;

    public async Task<IdentidadDocumento> ObtenerAsync()
    {
        if (!session.IsAuthenticated || session.Localidad <= 0)
            return new();

        var usuario = session.IdUser;
        var localidad = session.Localidad;
        var identidad = await db.QueryFirstOrDefaultAsync<IdentidadDocumento>("""
            SELECT empresa.idEmpresa AS IdEmpresa,
                   COALESCE(NULLIF(TRIM(empresa.nombre), ''), NULLIF(TRIM(l.loc_nom_empresa), ''), '') AS Nombre,
                   empresa.LogoDocumentos AS Logo
            """ + " " + EmpresaActiva, new { Usuario = usuario, Localidad = localidad });

        return session.IsAuthenticated && session.IdUser == usuario && session.Localidad == localidad
            ? identidad ?? new()
            : new();
    }

    public async Task ImprimirPaginaAsync(IJSRuntime js)
    {
        var identidad = await ObtenerAsync();
        await js.InvokeVoidAsync("hosvetPrintPage", identidad.AnteponerA(""), identidad.Nombre);
    }

    public async Task ImprimirSeccionAsync(IJSRuntime js, string elementId, string titulo)
    {
        var identidad = await ObtenerAsync();
        await js.InvokeVoidAsync("hosvetPrintSection", elementId, titulo, identidad.AnteponerA(""), identidad.Nombre);
    }

    public async Task ImprimirEditorAsync(IJSRuntime js, string idTitulo, string idEditor)
    {
        var documento = await js.InvokeAsync<DocumentoEditor>("hosvetEditor.getDocument", idTitulo, idEditor);
        await ImprimirHtmlAsync(js, documento.Titulo, documento.Html);
    }

    private sealed record DocumentoEditor(string Titulo, string Html);

    public async Task ImprimirHtmlAsync(IJSRuntime js, string titulo, string html)
    {
        var identidad = await ObtenerAsync();
        await js.InvokeVoidAsync("hosvetEditor.printDocument", titulo, identidad.AnteponerA(html));
    }

    public Task GuardarLogoAsync(int idEmpresa, byte[] archivo) => ActualizarLogoAsync(idEmpresa, archivo);

    public Task QuitarLogoAsync(int idEmpresa) => ActualizarLogoAsync(idEmpresa, null);

    private async Task ActualizarLogoAsync(int idEmpresa, byte[]? archivo)
    {
        if (!session.IsAuthenticated || !session.EsAdministrador || idEmpresa <= 0 || session.Localidad <= 0)
            throw new UnauthorizedAccessException("Solo un administrador puede actualizar el logo de la empresa.");

        var usuario = session.IdUser;
        var localidad = session.Localidad;
        var logo = archivo is null ? null : PrepararLogo(archivo);
        var actualizadas = await db.ExecuteAsync(
            "UPDATE empresa SET LogoDocumentos = @Logo " + EmpresaActiva + " AND empresa.idEmpresa = @Empresa AND u.user_tipouser_numero = 1",
            new { Usuario = usuario, Localidad = localidad, Empresa = idEmpresa, Logo = logo });
        if (actualizadas != 1)
            throw new UnauthorizedAccessException("Solo un administrador puede actualizar el logo de la empresa.");
    }

    private static byte[] PrepararLogo(byte[] archivo)
    {
        const string error = "Selecciona una imagen PNG, WebP o JPG válida de hasta 2 MB y 4096 píxeles por lado.";
        if (archivo.Length is 0 or > MaxLogo)
            throw new InvalidDataException(error);

        using var datos = SKData.CreateCopy(archivo);
        using var codec = SKCodec.Create(datos);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp or SKEncodedImageFormat.Jpeg) ||
            codec.Info.Width is < 1 or > 4096 || codec.Info.Height is < 1 or > 4096)
            throw new InvalidDataException(error);

        using var original = new SKBitmap(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(original.Info, original.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(error);

        var escala = Math.Min(1d, 640d / Math.Max(original.Width, original.Height));
        using var reducido = new SKBitmap(Math.Max(1, (int)Math.Round(original.Width * escala)),
            Math.Max(1, (int)Math.Round(original.Height * escala)), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(reducido);
        canvas.Clear(SKColors.Transparent);
        using var pintura = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(original, new SKRect(0, 0, reducido.Width, reducido.Height), pintura);
        canvas.Flush();

        using var png = reducido.Encode(SKEncodedImageFormat.Png, 100);
        return png?.ToArray() ?? throw new InvalidDataException(error);
    }
}
