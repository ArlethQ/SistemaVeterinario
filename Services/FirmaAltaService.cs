using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.DataProtection;

namespace HosvetKardex.Web.Services;

public sealed class FirmaAltaService(
    SessionStateService session, ISqlDataService db,
    IDataProtectionProvider protection, IWebHostEnvironment environment,
    IConfiguration configuration, HttpClient http)
{
    public const int MaxCertificado = 1024 * 1024;
    private const int MaxPdf = 10 * 1024 * 1024;
    private string Directorio => Path.Combine(environment.ContentRootPath, "App_Data", "FirmasClinicas");

    public async Task GuardarCertificadoAsync(byte[] archivo, string clave)
    {
        var (empresa, usuario) = await IdentidadAsync();
        if (archivo.Length is 0 or > MaxCertificado || clave.Length is 0 or > 1024)
            throw new InvalidOperationException("Selecciona un certificado y escribe su contraseña.");

        using var certificado = Abrir(archivo, clave);
        var datos = new CertificadoPersonal(archivo, clave);
        var protegido = Protector(empresa, usuario).Protect(JsonSerializer.SerializeToUtf8Bytes(datos));
        await GuardarArchivoAsync(RutaCertificado(empresa, usuario), protegido, reemplazar: true);
    }

    public async Task<bool> TieneCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        return File.Exists(RutaCertificado(empresa, usuario));
    }

    public async Task<EstadoCertificadoPersonal?> ConsultarCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        var ruta = RutaCertificado(empresa, usuario);
        if (!File.Exists(ruta)) return null;
        var contenido = Protector(empresa, usuario).Unprotect(await File.ReadAllBytesAsync(ruta));
        try
        {
            var datos = JsonSerializer.Deserialize<CertificadoPersonal>(contenido)
                ?? throw new InvalidOperationException("Vuelve a registrar tu certificado personal.");
            try
            {
                using var cert = Abrir(datos.Archivo, datos.Clave, exigirVigencia: false);
                return new(cert.GetNameInfo(X509NameType.SimpleName, false), cert.NotBefore, cert.NotAfter, cert.HasPrivateKey);
            }
            finally { CryptographicOperations.ZeroMemory(datos.Archivo); }
        }
        finally { CryptographicOperations.ZeroMemory(contenido); }
    }

    public async Task<AltaParaFirma> PrepararAsync(int orden, int nhcl, byte[] original)
    {
        var (empresa, _) = await IdentidadAsync();
        await ExigirOrdenAsync(orden, nhcl);
        var ruta = Path.Combine(Directorio, empresa.ToString(), "Altas", orden.ToString());
        var ultima = UltimaVersion(ruta);
        return ultima is null
            ? new AltaParaFirma(original, null)
            : new AltaParaFirma(await File.ReadAllBytesAsync(ultima), Path.GetFileName(ultima));
    }

    public async Task<byte[]> FirmarAsync(int orden, int nhcl, AltaParaFirma vista, int pagina, double x, double y, double ancho)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirOrdenAsync(orden, nhcl);
        if (vista.Pdf.Length is 0 or > MaxPdf || pagina <= 0 ||
            !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(ancho) ||
            x is < 0 or > 2000 || y is < 0 or > 2000 || ancho is < 40 or > 160)
            throw new InvalidOperationException("Revisa el tamaño del PDF y la posición de la firma.");

        var ruta = Path.Combine(Directorio, empresa.ToString(), "Altas", orden.ToString());
        Directory.CreateDirectory(ruta);
        using var bloqueo = new FileStream(Path.Combine(ruta, ".firma.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var ultima = UltimaVersion(ruta);
        if (Path.GetFileName(ultima) != vista.Version)
            throw new InvalidOperationException("El documento tiene una firma nueva. Vuelve a abrir la vista previa.");

        var rutaCertificado = RutaCertificado(empresa, usuario);
        if (!File.Exists(rutaCertificado))
            throw new InvalidOperationException("Primero registra tu certificado personal.");
        var protegido = await File.ReadAllBytesAsync(rutaCertificado);
        var datos = JsonSerializer.Deserialize<CertificadoPersonal>(Protector(empresa, usuario).Unprotect(protegido))
            ?? throw new InvalidOperationException("Vuelve a registrar tu certificado personal.");
        try
        {
            using var certificado = Abrir(datos.Archivo, datos.Clave);
            using var formulario = new MultipartFormDataContent();
            AgregarPdf(formulario, vista.Pdf);
            formulario.Add(new ByteArrayContent(datos.Archivo), "certificado", "certificado.p12");
            formulario.Add(new StringContent(datos.Clave), "clave");
            formulario.Add(new StringContent(pagina.ToString(CultureInfo.InvariantCulture)), "pagina");
            formulario.Add(new StringContent(x.ToString(CultureInfo.InvariantCulture)), "xMm");
            formulario.Add(new StringContent(y.ToString(CultureInfo.InvariantCulture)), "yMm");
            formulario.Add(new StringContent(ancho.ToString(CultureInfo.InvariantCulture)), "anchoMm");
            formulario.Add(new StringContent("Alta médica veterinaria"), "razon");
            using var respuesta = await EnviarAsync("estampar", formulario);
            if (respuesta.Content.Headers.ContentType?.MediaType != "application/pdf")
                throw new InvalidOperationException("API Firma no devolvió un PDF firmado.");
            var firmado = await respuesta.Content.ReadAsByteArrayAsync();
            if (firmado.Length is 0 or > MaxPdf)
                throw new InvalidOperationException("El PDF firmado excede el límite permitido.");

            using var comprobacion = new MultipartFormDataContent();
            AgregarPdf(comprobacion, firmado);
            using var validacion = await EnviarAsync("validar-firma", comprobacion);
            var resultado = await validacion.Content.ReadFromJsonAsync<ValidacionFirma>();
            if (resultado is not { Valido: true, CantidadFirmas: > 0, DocumentoCompletoCubierto: true })
                throw new InvalidOperationException("API Firma no pudo validar todas las firmas del PDF.");

            if (await IdentidadAsync() != (empresa, usuario))
                throw new InvalidOperationException("La sesión cambió durante la firma.");
            await ExigirOrdenAsync(orden, nhcl);

            var nombre = $"{DateTime.UtcNow.Ticks:D19}-{usuario}-{Guid.NewGuid():N}.pdf";
            await GuardarArchivoAsync(Path.Combine(ruta, nombre), firmado, reemplazar: false);
            return firmado;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(datos.Archivo);
        }
    }

    private async Task<(int Empresa, int Usuario)> IdentidadAsync()
    {
        if (!session.IsAuthenticated)
            throw new InvalidOperationException("Inicia sesión para usar tu firma.");
        var usuario = session.IdUser;
        var localidad = session.Localidad;
        var empresa = await db.QueryFirstOrDefaultAsync<int>("""
            SELECT e.idEmpresa
            FROM dbo.vt_usuarios u
            JOIN dbo.EMPRESA e ON e.idEmpresa = u.idEmpresa AND e.estado = 1
            JOIN dbo.vt_localidades l ON l.idEmpresa = e.idEmpresa
            WHERE u.user_numero = @usuario AND u.user_estado = 'A'
              AND l.loc_id = @localidad AND ISNULL(l.loc_estado, 'A') = 'A'
            """, new { usuario, localidad });
        if (empresa <= 0 || !session.IsAuthenticated || session.IdUser != usuario || session.Localidad != localidad)
            throw new InvalidOperationException("Tu sesión no tiene una empresa activa para firmar.");
        return (empresa, usuario);
    }

    private async Task ExigirOrdenAsync(int orden, int nhcl)
    {
        if (orden <= 0 || nhcl <= 0 || !session.IsAuthenticated)
            throw new InvalidOperationException("Selecciona una orden autorizada para firmar.");

        const string sql = """
            SELECT 1
            FROM dbo.vt_ordenAtencion o
            JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad AND ISNULL(l.loc_estado, 'A') = 'A'
            JOIN dbo.vt_usuarios u ON u.user_numero = @usuario AND u.user_estado = 'A'
            WHERE o.ordenAten_id = @orden AND o.ordenAten_nhcl = @nhcl AND
            """ + " " + AuthService.AlcanceLocalidadUsuario;
        if (await db.QueryFirstOrDefaultAsync<int>(sql, new { orden, nhcl, usuario = session.IdUser }) != 1)
            throw new InvalidOperationException("Selecciona una orden autorizada para firmar.");
    }

    private IDataProtector Protector(int empresa, int usuario) =>
        protection.CreateProtector("FirmaClinica.Certificado.v1", empresa.ToString(), usuario.ToString());

    private string RutaCertificado(int empresa, int usuario) =>
        Path.Combine(Directorio, empresa.ToString(), "Certificados", $"{usuario}.bin");

    private static X509Certificate2 Abrir(byte[] archivo, string clave, bool exigirVigencia = true)
    {
        X509Certificate2 certificado;
        try
        {
            try
            {
                certificado = X509CertificateLoader.LoadPkcs12(archivo, clave, X509KeyStorageFlags.EphemeralKeySet);
            }
            catch (CryptographicException ex) when (OperatingSystem.IsWindows() &&
                unchecked((uint)ex.HResult) is 0x80070002 or 0x80090016 or 0x80090017 or 0x80090014 or 0x80090029)
            {
                certificado = X509CertificateLoader.LoadPkcs12(archivo, clave, X509KeyStorageFlags.MachineKeySet);
            }
        }
        catch (Pkcs12LoadLimitExceededException)
        {
            throw new InvalidOperationException("El certificado supera los límites de seguridad del cargador. Vuelve a exportar el archivo e inténtalo otra vez.");
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(unchecked((uint)ex.HResult) switch
            {
                0x80070056 => "La contraseña no coincide con la del certificado seleccionado.",
                0x80070005 or 0x80090010 => "El servidor no tiene permisos para abrir la clave privada del certificado.",
                _ => $"No se pudo abrir el certificado .p12 o .pfx (código 0x{ex.HResult:X8})."
            });
        }

        if (!exigirVigencia || (certificado.HasPrivateKey && DateTime.Now >= certificado.NotBefore && DateTime.Now <= certificado.NotAfter))
            return certificado;
        certificado.Dispose();
        throw new InvalidOperationException("El certificado debe estar vigente y contener su clave privada.");
    }

    private static string? UltimaVersion(string ruta) => Directory.Exists(ruta)
        ? Directory.EnumerateFiles(ruta, "*.pdf").OrderDescending(StringComparer.Ordinal).FirstOrDefault()
        : null;

    private static async Task GuardarArchivoAsync(string ruta, byte[] contenido, bool reemplazar)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var temporal = ruta + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporal, contenido);
            File.Move(temporal, ruta, reemplazar);
        }
        finally
        {
            File.Delete(temporal);
        }
    }

    private static void AgregarPdf(MultipartFormDataContent formulario, byte[] pdf)
    {
        var archivo = new ByteArrayContent(pdf);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        formulario.Add(archivo, "pdf", "alta.pdf");
    }

    private async Task<HttpResponseMessage> EnviarAsync(string operacion, MultipartFormDataContent formulario)
    {
        var claveApi = configuration["FirmaClinicaApi:ApiKey"];
        if (!Uri.TryCreate(configuration["FirmaClinicaApi:Url"]?.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(claveApi))
            throw new InvalidOperationException("Configura la URL HTTPS y la clave de API Firma para documentos clínicos.");

        using var solicitud = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, "api/documentos/" + operacion));
        solicitud.Headers.Add("X-API-Key", claveApi);
        solicitud.Content = formulario;
        var respuesta = await http.SendAsync(solicitud);
        if (respuesta.IsSuccessStatusCode)
            return respuesta;
        var estado = (int)respuesta.StatusCode;
        respuesta.Dispose();
        throw new InvalidOperationException($"API Firma rechazó la operación ({estado}). Revisa el certificado y la posición de la firma.");
    }

    private sealed record CertificadoPersonal(byte[] Archivo, string Clave);
    private sealed record ValidacionFirma(bool Valido, int CantidadFirmas, bool DocumentoCompletoCubierto);
}

public sealed record AltaParaFirma(byte[] Pdf, string? Version);

public sealed record EstadoCertificadoPersonal(string Titular, DateTime Desde, DateTime Hasta, bool TieneClavePrivada)
{
    public string Vigencia => !TieneClavePrivada ? "Sin clave privada"
        : DateTime.Now < Desde ? "Aún no vigente"
        : DateTime.Now > Hasta ? "Vencido" : "Vigente";
}
