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
    [FromKeyedServices("FirmaClinica")] IDataProtectionProvider protection,
    IDataProtectionProvider proteccionAnterior, DirectorioFirmaClinica directorio,
    IConfiguration configuration, HttpClient http, ILogger<FirmaAltaService> logger)
{
    public const int MaxCertificado = 1024 * 1024;
    private const int MaxPdf = 10 * 1024 * 1024;

    public async Task GuardarCertificadoAsync(byte[] archivo, string clave)
    {
        var (empresa, usuario) = await IdentidadAsync();
        if (archivo.Length is 0 or > MaxCertificado || clave.Length is 0 or > 1024)
            throw new InvalidOperationException("Selecciona un certificado y escribe su contraseña.");

        using var certificado = Abrir(archivo, clave);
        var datos = new CertificadoPersonal(archivo, clave);
        var contenido = JsonSerializer.SerializeToUtf8Bytes(datos);
        try
        {
            var protegido = Protector(empresa, usuario).Protect(contenido);
            await GuardarArchivoAsync(RutaCertificado(empresa, usuario), protegido, reemplazar: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contenido);
        }
    }

    public async Task<bool> TieneCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        return File.Exists(RutaCertificado(empresa, usuario));
    }

    public async Task QuitarCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        File.Delete(RutaCertificado(empresa, usuario));
    }

    public async Task ValidarOrdenParaFirmaAsync(int orden, int nhcl)
    {
        await IdentidadAsync();
        await ExigirOrdenAsync(orden, nhcl);
    }

    public async Task<EstadoCertificadoPersonal?> ConsultarCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        var ruta = RutaCertificado(empresa, usuario);
        if (!File.Exists(ruta)) return null;
        var datos = await LeerCertificadoGuardadoAsync(ruta, empresa, usuario);
        try
        {
            using var cert = Abrir(datos.Archivo, datos.Clave, exigirVigencia: false);
            return new(cert.GetNameInfo(X509NameType.SimpleName, false), cert.NotBefore, cert.NotAfter, cert.HasPrivateKey);
        }
        finally { CryptographicOperations.ZeroMemory(datos.Archivo); }
    }

    public async Task<AltaParaFirma> PrepararAsync(int orden, int nhcl, Func<Task<byte[]>> generarOriginal, TipoDocumentoFirma tipo = TipoDocumentoFirma.Alta, int documentoId = 0, bool nuevaRevision = false)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        var ruta = RutaDocumento(empresa, orden, tipo, documentoId);
        var ultima = UltimaVersion(ruta);
        var pdf = ultima is null || nuevaRevision
            ? await generarOriginal()
            : await File.ReadAllBytesAsync(ultima);
        if (await IdentidadAsync() != (empresa, usuario))
            throw new InvalidOperationException("La sesión cambió durante la preparación del documento.");
        return new AltaParaFirma(pdf, Path.GetFileName(ultima), nuevaRevision, empresa, usuario, orden, nhcl, tipo, documentoId);
    }

    public async Task<byte[]> FirmarAsync(int orden, int nhcl, AltaParaFirma vista, int pagina, double x, double y, double ancho, TipoDocumentoFirma tipo = TipoDocumentoFirma.Alta, int documentoId = 0)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        if ((vista.Empresa, vista.Usuario, vista.Orden, vista.Nhcl, vista.Tipo, vista.DocumentoId) !=
            (empresa, usuario, orden, nhcl, tipo, documentoId))
            throw new InvalidOperationException("El documento o la sesión cambiaron. Vuelve a abrir la vista previa.");
        if (vista.Pdf.Length is 0 or > MaxPdf || pagina <= 0 ||
            !double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(ancho) ||
            x is < 0 or > 2000 || y is < 0 or > 2000 || ancho is < 40 or > 160)
            throw new InvalidOperationException("Revisa el tamaño del PDF y la posición de la firma.");

        var ruta = RutaDocumento(empresa, orden, tipo, documentoId);
        Directory.CreateDirectory(ruta);
        using var bloqueo = new FileStream(Path.Combine(ruta, ".firma.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var ultima = UltimaVersion(ruta);
        if (Path.GetFileName(ultima) != vista.Version)
            throw new InvalidOperationException("El documento tiene una firma nueva. Vuelve a abrir la vista previa.");

        var rutaCertificado = RutaCertificado(empresa, usuario);
        if (!File.Exists(rutaCertificado))
            throw new InvalidOperationException("Primero registra tu certificado personal.");
        var datos = await LeerCertificadoGuardadoAsync(rutaCertificado, empresa, usuario);
        try
        {
            using var certificado = Abrir(datos.Archivo, datos.Clave);
            using var formulario = new MultipartFormDataContent();
            var usaOriginal = ultima is null || vista.NuevaRevision;
            var fuente = usaOriginal ? vista.Pdf : await File.ReadAllBytesAsync(ultima!);
            var firmasPrevias = usaOriginal && tipo != TipoDocumentoFirma.Consentimiento
                ? 0 : (await ValidarPdfAsync(fuente)).CantidadFirmas;
            AgregarPdf(formulario, fuente);
            formulario.Add(new ByteArrayContent(datos.Archivo), "certificado", "certificado.p12");
            formulario.Add(new StringContent(datos.Clave), "clave");
            formulario.Add(new StringContent(pagina.ToString(CultureInfo.InvariantCulture)), "pagina");
            formulario.Add(new StringContent(x.ToString(CultureInfo.InvariantCulture)), "xMm");
            formulario.Add(new StringContent(y.ToString(CultureInfo.InvariantCulture)), "yMm");
            formulario.Add(new StringContent(ancho.ToString(CultureInfo.InvariantCulture)), "anchoMm");
            formulario.Add(new StringContent(tipo.ToString()), "razon");
            using var respuesta = await EnviarAsync("estampar", formulario);
            if (respuesta.Content.Headers.ContentType?.MediaType != "application/pdf")
                throw new InvalidOperationException("API Firma no devolvió un PDF firmado.");
            var firmado = await respuesta.Content.ReadAsByteArrayAsync();
            if (firmado.Length is 0 or > MaxPdf)
                throw new InvalidOperationException("El PDF firmado excede el límite permitido.");

            var resultado = await ValidarPdfAsync(firmado);
            if (resultado.CantidadFirmas <= firmasPrevias)
                throw new InvalidOperationException(firmasPrevias == 0
                    ? "API Firma no encontró una firma digital en el PDF devuelto."
                    : $"API Firma esperaba al menos {firmasPrevias + 1} firmas en el PDF devuelto y encontró {resultado.CantidadFirmas}.");
            if (!resultado.DocumentoCompletoCubierto)
                throw new InvalidOperationException("La última firma no cubre todo el PDF. El documento no se guardó.");
            if (!resultado.Valido)
                throw new InvalidOperationException(MensajeValidacionFallida(resultado));

            if (await IdentidadAsync() != (empresa, usuario))
                throw new InvalidOperationException("La sesión cambió durante la firma.");
            await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);

            var nombre = $"{DateTime.UtcNow.Ticks:D19}-{usuario}-{Guid.NewGuid():N}.pdf";
            await GuardarArchivoAsync(Path.Combine(ruta, nombre), firmado, reemplazar: false);
            return firmado;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(datos.Archivo);
        }
    }

    private async Task<ValidacionFirma> ValidarPdfAsync(byte[] pdf)
    {
        using var formulario = new MultipartFormDataContent();
        AgregarPdf(formulario, pdf);
        using var respuesta = await EnviarAsync("validar-firma", formulario);
        return await respuesta.Content.ReadFromJsonAsync<ValidacionFirma>()
            ?? throw new InvalidOperationException("API Firma no devolvió el resultado de la validación.");
    }

    private string RutaDocumento(int empresa, int orden, TipoDocumentoFirma tipo, int documentoId)
    {
        if (!Enum.IsDefined(tipo) || documentoId < 0 ||
            (tipo is TipoDocumentoFirma.Consentimiento or TipoDocumentoFirma.ConsentimientoEditor or TipoDocumentoFirma.InformeDiagnostico or
                TipoDocumentoFirma.InformeImagen or TipoDocumentoFirma.InformeEcografia or
                TipoDocumentoFirma.RecetaExterna && documentoId == 0))
            throw new InvalidOperationException("Selecciona un documento registrado para firmar.");

        var raiz = Path.Combine(directorio.Ruta, empresa.ToString());
        if (tipo == TipoDocumentoFirma.Alta)
            return Path.Combine(raiz, "Altas", orden.ToString());
        if (tipo == TipoDocumentoFirma.RecetaExterna)
            return Path.Combine(raiz, "RecetasExternas", documentoId.ToString());

        var carpetaTipo = tipo == TipoDocumentoFirma.ConsentimientoEditor ? TipoDocumentoFirma.Consentimiento : tipo;
        return Path.Combine(raiz, "Documentos", orden.ToString(), carpetaTipo.ToString(), documentoId.ToString());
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

    private async Task ExigirDocumentoAsync(int orden, int nhcl, TipoDocumentoFirma tipo, int documentoId, int empresa, int usuario)
    {
        if (tipo == TipoDocumentoFirma.RecetaExterna)
        {
            var permitido = await db.QueryFirstOrDefaultAsync<int>("""
                SELECT 1
                FROM dbo.vt_cabecerareceta r
                JOIN dbo.vt_pacientes p ON p.mas_nhcl = r.nhcl
                JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
                WHERE r.idficha = @documentoId AND r.nhcl = @nhcl AND r.userid = @usuario
                  AND c.idEmpresa = @empresa
                """, new { documentoId, nhcl, usuario, empresa });
            if (permitido != 1)
                throw new InvalidOperationException("La receta debe estar registrada a tu nombre y en tu empresa.");
            return;
        }

        await ExigirOrdenAsync(orden, nhcl);
        if ((tipo is TipoDocumentoFirma.Consentimiento or TipoDocumentoFirma.ConsentimientoEditor) &&
            await db.QueryFirstOrDefaultAsync<int>("""
                SELECT 1 FROM dbo.vt_autorizaciones
                WHERE autorizacion_id = @documentoId AND autorizacion_nhcl = @nhcl
                  AND autorizacion_orden = @orden
                """, new { documentoId, nhcl, orden }) != 1)
            throw new InvalidOperationException("El consentimiento no pertenece a la orden seleccionada.");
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

    private async Task<CertificadoPersonal> LeerCertificadoGuardadoAsync(string ruta, int empresa, int usuario)
    {
        var protegido = await File.ReadAllBytesAsync(ruta);
        var contenido = DescifrarCertificado(protegido, empresa, usuario);

        try
        {
            return JsonSerializer.Deserialize<CertificadoPersonal>(contenido)
                ?? throw new InvalidOperationException("Vuelve a registrar tu certificado personal.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contenido);
        }
    }

    private byte[] DescifrarCertificado(byte[] protegido, int empresa, int usuario)
    {
        try
        {
            return Protector(empresa, usuario).Unprotect(protegido);
        }
        catch (CryptographicException exActual)
        {
            try
            {
                return proteccionAnterior.CreateProtector("FirmaClinica.Certificado.v1", empresa.ToString(), usuario.ToString())
                    .Unprotect(protegido);
            }
            catch (CryptographicException exAnterior)
            {
                var errores = new AggregateException(exActual, exAnterior);
                logger.LogWarning(errores, "No se pudo descifrar el certificado clínico guardado.");
                throw new CertificadoClinicoNoDescifrableException(errores);
            }
        }
    }

    private string RutaCertificado(int empresa, int usuario) =>
        Path.Combine(directorio.Ruta, empresa.ToString(), "Certificados", $"{usuario}.bin");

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
                unchecked((uint)ex.HResult) is 0x80070002 or 0x80090005 or 0x80090016 or 0x80090017 or 0x80090014 or 0x80090029)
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
                0x80090005 => "El servidor no pudo importar el certificado (0x80090005). Verifica el archivo .p12 o .pfx original y su contraseña.",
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
        formulario.Add(archivo, "pdf", "documento.pdf");
    }

    private async Task<HttpResponseMessage> EnviarAsync(string operacion, MultipartFormDataContent formulario)
    {
        var urlClinica = configuration["FirmaClinicaApi:Url"];
        var claveClinica = configuration["FirmaClinicaApi:ApiKey"];
        var usarConfigClinica = !string.IsNullOrWhiteSpace(urlClinica) || !string.IsNullOrWhiteSpace(claveClinica);
        var url = usarConfigClinica ? urlClinica : configuration["FirmaStampApi:BaseUrl"];
        var claveApi = usarConfigClinica ? claveClinica : configuration["FirmaStampApi:ApiKey"];
        var nombreUrl = usarConfigClinica ? "FirmaClinicaApi:Url" : "FirmaStampApi:BaseUrl";
        var nombreClave = usarConfigClinica ? "FirmaClinicaApi:ApiKey" : "FirmaStampApi:ApiKey";

        var permitirHttp = usarConfigClinica && configuration.GetValue<bool>("FirmaClinicaApi:PermitirHttp");
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && !(permitirHttp && baseUri.Scheme == Uri.UriSchemeHttp)) ||
            !string.IsNullOrEmpty(baseUri.UserInfo) ||
            !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
            throw new InvalidOperationException($"Configura {nombreUrl} con la URL base autorizada de API.Firma publicada.");
        if (string.IsNullOrWhiteSpace(claveApi))
            throw new InvalidOperationException($"Configura {nombreClave} con la clave de esa instancia de API.Firma.");

        var baseNormalizada = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/");
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, new Uri(baseNormalizada, "api/documentos/" + operacion));
        solicitud.Headers.Add("X-API-Key", claveApi.Trim());
        solicitud.Content = formulario;
        var respuesta = await http.SendAsync(solicitud);
        if (respuesta.IsSuccessStatusCode)
            return respuesta;
        var estado = (int)respuesta.StatusCode;
        respuesta.Dispose();
        throw new InvalidOperationException(estado switch
        {
            401 => "API.Firma rechazó la clave configurada para el servicio publicado.",
            403 => "API.Firma no permite solicitudes desde este servidor.",
            404 => "La URL de API.Firma no contiene la ruta de documentos solicitada.",
            >= 300 and < 400 => "API.Firma redirigió la solicitud. Configura la URL HTTPS final del servicio.",
            _ => $"API Firma rechazó la operación ({estado}). Revisa el certificado y la posición de la firma."
        });
    }

    private sealed record CertificadoPersonal(byte[] Archivo, string Clave);
    private static string MensajeValidacionFallida(ValidacionFirma resultado)
    {
        var motivos = resultado.Errores?.Select(error => error.Codigo switch
        {
            "INTEGRIDAD_INVALIDA" => "la firma no coincide con el contenido del PDF",
            "CERTIFICADO_NO_VIGENTE" => "el certificado no estaba vigente en la fecha verificada",
            "CERTIFICADO_REVOCADO" => "la autoridad certificadora reportó el certificado como revocado",
            "REVOCACION_NO_COMPROBADA" => "no se pudo consultar el estado de revocación del certificado",
            "CADENA_NO_CONFIABLE" => "el servidor no pudo verificar la cadena de confianza del certificado",
            "SELLO_TIEMPO_INVALIDO" => "el sello de tiempo no superó la validación",
            _ => null
        }).OfType<string>().Distinct().ToArray();

        return motivos is { Length: > 0 }
            ? $"API Firma rechazó la validación del PDF por los siguientes motivos: {string.Join("; ", motivos)}. El documento no se guardó."
            : "API Firma devolvió el PDF, pero no confirmó la validez de sus firmas. El documento no se guardó.";
    }

    private sealed record ValidacionFirma(bool Valido, int CantidadFirmas, bool DocumentoCompletoCubierto, IReadOnlyList<ErrorValidacionFirma>? Errores);
    private sealed record ErrorValidacionFirma(string? Codigo);
}

public sealed record DirectorioFirmaClinica(string Ruta);

public sealed class CertificadoClinicoNoDescifrableException(Exception causa) : InvalidOperationException(
    "Este servidor no pudo descifrar el certificado guardado. Puedes reemplazarlo desde Mi perfil.", causa);

public enum TipoDocumentoFirma
{
    Alta, Consentimiento, Receta, ProtocoloQuirurgico, InformeDiagnostico, InformeImagen, InformeEcografia,
    OrdenLaboratorio, OrdenImagen, OrdenCirugia, OrdenFisioterapia, FichaMedica,
    EvolucionMedica, Recuperacion, Hospitalizacion, RecetaExterna, ConsentimientoEditor
}

public sealed record AltaParaFirma(byte[] Pdf, string? Version, bool NuevaRevision,
    int Empresa, int Usuario, int Orden, int Nhcl, TipoDocumentoFirma Tipo, int DocumentoId);

public sealed record EstadoCertificadoPersonal(string Titular, DateTime Desde, DateTime Hasta, bool TieneClavePrivada)
{
    public string Vigencia => !TieneClavePrivada ? "Sin clave privada"
        : DateTime.Now < Desde ? "Aún no vigente"
        : DateTime.Now > Hasta ? "Vencido" : "Vigente";
}
