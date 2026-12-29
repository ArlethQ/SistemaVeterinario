using System.Net;
using System.Net.NetworkInformation;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

public sealed class FirmaAltaService(
    SessionStateService session, ISqlDataService db, CertificadosClinicosService certificados,
    DirectorioFirmaClinica directorio,
    IConfiguration configuration, HttpClient http, ILogger<FirmaAltaService> logger, IHttpClientFactory? httpFactory=null)
{
    public const int MaxCertificado = 1024 * 1024;
    private const int MaxPdf = 10 * 1024 * 1024;

    public async Task GuardarCertificadoAsync(byte[] archivo, string clave)
    {
        var (empresa, usuario) = await IdentidadAsync();
        if (archivo.Length is 0 or > MaxCertificado || clave.Length is 0 or > 1024)
            throw new InvalidOperationException("Selecciona un certificado y escribe su contraseña.");

        using var certificado = Abrir(archivo, clave);
        await certificados.GuardarAsync(empresa, usuario, archivo, clave);
    }

    public async Task<bool> TieneCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        return await certificados.ExisteAsync(empresa, usuario);
    }

    public async Task QuitarCertificadoAsync()
    {
        var (empresa, usuario) = await IdentidadAsync();
        await certificados.QuitarAsync(empresa, usuario);
    }

    public async Task ValidarOrdenParaFirmaAsync(int orden, int nhcl)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirOrdenAsync(orden, nhcl, empresa, usuario);
    }

    public async Task<EstadoCertificadoPersonal?> ConsultarCertificadoAsync(AltaParaFirma? vista = null)
    {
        var (empresa, usuario) = await IdentidadAsync();
        if (vista is not null && (vista.Empresa, vista.Usuario) != (empresa, usuario))
            throw new InvalidOperationException("La sesión cambió. Vuelve a abrir la vista previa.");
        var datos = await certificados.LeerAsync(empresa, usuario);
        if (datos is null) return null;
        try
        {
            using var cert = Abrir(datos.Archivo, datos.Clave, exigirVigencia: false);
            if ((empresa, usuario) != await IdentidadAsync())
                throw new InvalidOperationException("La sesión cambió durante la consulta del certificado.");
            return new(cert.GetNameInfo(X509NameType.SimpleName, false), cert.NotBefore, cert.NotAfter, cert.HasPrivateKey)
            {
                Huella = cert.GetCertHashString(HashAlgorithmName.SHA256)
            };
        }
        finally { CryptographicOperations.ZeroMemory(datos.Archivo); }
    }

    public async Task<AltaParaFirma> PrepararAsync(int orden, int nhcl, Func<Task<byte[]>> generarOriginal, TipoDocumentoFirma tipo = TipoDocumentoFirma.Alta, int documentoId = 0)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        var ruta = RutaDocumento(empresa, orden, tipo, documentoId);
        var ultima = UltimaVersion(ruta);
        var pdf = await generarOriginal();
        if (await IdentidadAsync() != (empresa, usuario))
            throw new InvalidOperationException("La sesión cambió durante la preparación del documento.");
        return new AltaParaFirma(pdf, Path.GetFileName(ultima), false, empresa, usuario, orden, nhcl, tipo, documentoId);
    }

    public async Task<byte[]> DescargarCopiaFirmadaAsync(AltaParaFirma vista)
    {
        var identidad = await IdentidadAsync();
        if (identidad != (vista.Empresa, vista.Usuario))
            throw new InvalidOperationException("La sesión cambió. Vuelve a abrir la vista previa.");

        await ExigirDocumentoAsync(vista.Orden, vista.Nhcl, vista.Tipo, vista.DocumentoId, vista.Empresa, vista.Usuario);
        var pdf = vista.Pdf;
        if (!vista.EsCopiaFirmada)
        {
            var ultima = UltimaVersion(RutaDocumento(vista.Empresa, vista.Orden, vista.Tipo, vista.DocumentoId));
            if (ultima is null)
                throw new InvalidOperationException("No hay una copia firmada disponible para descargar.");
            pdf = await File.ReadAllBytesAsync(ultima);
        }

        if (await IdentidadAsync() != identidad)
            throw new InvalidOperationException("La sesión cambió durante la descarga del documento.");
        return pdf;
    }

    public async Task<byte[]> ObtenerUltimoPdfFirmadoAsync(int orden, int nhcl, TipoDocumentoFirma tipo, int documentoId = 0)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        var ultima = UltimaVersion(RutaDocumento(empresa, orden, tipo, documentoId));
        if (ultima is null)
            throw new InvalidOperationException("Firma la receta antes de enviarla por correo.");

        var pdf = await File.ReadAllBytesAsync(ultima);
        var validacion = await ValidarPdfAsync(pdf);
        if (!validacion.Valido || validacion.CantidadFirmas <= 0 || !validacion.DocumentoCompletoCubierto)
            throw new InvalidOperationException("La última versión de la receta no tiene una firma digital válida. Vuelve a firmarla antes de enviarla.");

        if (await IdentidadAsync() != (empresa, usuario))
            throw new InvalidOperationException("La sesión cambió durante la preparación del correo.");
        return pdf;
    }

    // Solo una copia firmada por el flujo clínico, nunca un escaneo ni un sello legado del tutor.
    public async Task<byte[]> ObtenerPdfMedicoParaTutorAsync(int orden, int nhcl, TipoDocumentoFirma tipo, int documentoId)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        var ruta = RutaDocumento(empresa, orden, tipo, documentoId);
        var archivo = Directory.Exists(ruta) ? Directory.EnumerateFiles(ruta, "*.pdf")
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^\d{19}-\d+-[a-fA-F0-9]{32}\.pdf$"))
            .OrderDescending(StringComparer.Ordinal).FirstOrDefault() : null;
        if (archivo is null) throw new InvalidOperationException("Firma el documento con tu certificado clínico antes de enviarlo al tutor.");
        var pdf = await File.ReadAllBytesAsync(archivo);
        if (pdf.Length is 0 or > MaxPdf) throw new InvalidOperationException("El documento supera el tamaño permitido.");
        var validacion = await ValidarPdfAsync(pdf);
        if (!validacion.Valido || validacion.CantidadFirmas < 1 || !validacion.DocumentoCompletoCubierto)
            throw new InvalidOperationException("No se pudo validar la firma digital del médico.");
        if (await IdentidadAsync() != (empresa, usuario)) throw new InvalidOperationException("La sesión cambió.");
        return pdf;
    }

    public async Task<byte[]> FirmarAsync(int orden, int nhcl, AltaParaFirma vista, int pagina, double x, double y, double ancho, string huellaCertificado, TipoDocumentoFirma tipo = TipoDocumentoFirma.Alta, int documentoId = 0)
    {
        var (empresa, usuario) = await IdentidadAsync();
        await ExigirDocumentoAsync(orden, nhcl, tipo, documentoId, empresa, usuario);
        if ((vista.Empresa, vista.Usuario, vista.Orden, vista.Nhcl, vista.Tipo, vista.DocumentoId) !=
            (empresa, usuario, orden, nhcl, tipo, documentoId))
            throw new InvalidOperationException("El documento o la sesión cambiaron. Vuelve a abrir la vista previa.");
        if (vista.EsCopiaFirmada)
            throw new InvalidOperationException("Abre el documento original para ubicar tu firma.");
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

        var datos = await certificados.LeerAsync(empresa, usuario)
            ?? throw new InvalidOperationException("Primero registra tu certificado personal.");
        try
        {
            using var certificado = Abrir(datos.Archivo, datos.Clave);
            if (certificado.GetCertHashString(HashAlgorithmName.SHA256) != huellaCertificado)
                throw new InvalidOperationException("El certificado de tu perfil cambió. Actualízalo en este visor antes de firmar.");
            using var formulario = new MultipartFormDataContent();
            var firmasPrevias = tipo == TipoDocumentoFirma.Consentimiento
                ? (await ValidarPdfAsync(vista.Pdf)).CantidadFirmas : 0;
            AgregarPdf(formulario, vista.Pdf);
            formulario.Add(new ByteArrayContent(datos.Archivo), "certificado", "certificado.p12");
            formulario.Add(new StringContent(datos.Clave), "clave");
            formulario.Add(new StringContent(pagina.ToString(CultureInfo.InvariantCulture)), "pagina");
            formulario.Add(new StringContent(x.ToString(CultureInfo.InvariantCulture)), "xMm");
            formulario.Add(new StringContent(y.ToString(CultureInfo.InvariantCulture)), "yMm");
            formulario.Add(new StringContent(ancho.ToString(CultureInfo.InvariantCulture)), "anchoMm");
            formulario.Add(new StringContent(tipo.ToString()), "razon");
            if (await IdentidadAsync() != (empresa, usuario))
                throw new InvalidOperationException("La sesión cambió durante la preparación de la firma.");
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
            if (resultado.Firmas?.Any(firma => firma.CubreDocumentoCompleto &&
                string.Equals(firma.HuellaDigital, certificado.Thumbprint, StringComparison.OrdinalIgnoreCase)) != true)
                throw new InvalidOperationException("La firma final del PDF no coincide con el certificado de tu perfil. El documento no se guardó.");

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

    private static bool UriFirmaValida(Uri uri) =>
        string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);

    // Some IIS bindings listen on an address assigned to this same machine, not
    // specifically on 127.0.0.1. Never route credentials via a public/remote host.
    private static bool EsHostFirmaInterno(string host)
    {
        if(host=="127.0.0.1") return true;
        if(!IPAddress.TryParse(host,out var ip) || IPAddress.IsLoopback(ip))return false;
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(i=>i.OperationalStatus==OperationalStatus.Up)
                .SelectMany(i=>i.GetIPProperties().UnicastAddresses)
                .Any(a=>a.Address.Equals(ip));
        }
        catch(NetworkInformationException){return false;}
    }

    private static (string? Url,string? Clave,bool Loopback) ConfiguracionTutor(IConfiguration cfg)
    {
        // A dedicated HTTPS endpoint has priority. Otherwise reuse the exact medical key and service.
        if (!string.IsNullOrWhiteSpace(cfg["FirmaTutorApi:Url"]) || !string.IsNullOrWhiteSpace(cfg["FirmaTutorApi:ApiKey"]))
            return (cfg["FirmaTutorApi:Url"],cfg["FirmaTutorApi:ApiKey"],false);
        bool clinica=!string.IsNullOrWhiteSpace(cfg["FirmaClinicaApi:Url"]) || !string.IsNullOrWhiteSpace(cfg["FirmaClinicaApi:ApiKey"]);
        string? url=clinica?cfg["FirmaClinicaApi:Url"]:cfg["FirmaStampApi:BaseUrl"];
        string? clave=clinica?cfg["FirmaClinicaApi:ApiKey"]:cfg["FirmaStampApi:ApiKey"];
        // Explicit same-server configuration only. Use an IP already assigned to this
        // machine, or loopback. No remote HTTP, DNS aliases, redirects or system proxy.
        if (cfg.GetValue<bool>("FirmaTutorApi:UsarFirmaWebEnLoopback")
            && Uri.TryCreate(url?.Trim(),UriKind.Absolute,out var web) && UriFirmaValida(web)
            && web.Scheme==Uri.UriSchemeHttp && web.Port>0
            && string.Equals(web.Host,cfg["FirmaTutorApi:HostWebEsperado"],StringComparison.OrdinalIgnoreCase))
        {
            var local=new UriBuilder(web){Host=EsHostFirmaInterno(web.Host)?web.Host:"127.0.0.1",Port=web.Port};
            return (local.Uri.AbsoluteUri,clave,true);
        }
        return (url,clave,false);
    }

    public static bool FirmaTutorDisponible(IConfiguration cfg)
    {
        var (url,clave,loopback)=ConfiguracionTutor(cfg);
        return Uri.TryCreate(url?.Trim(),UriKind.Absolute,out var uri) && UriFirmaValida(uri)
            && (uri.Scheme==Uri.UriSchemeHttps || loopback && uri.Scheme==Uri.UriSchemeHttp && EsHostFirmaInterno(uri.Host))
            && !string.IsNullOrWhiteSpace(clave);
    }

    private async Task ComprobarLoopbackTutorAsync()
    {
        var (url,_,loopback)=ConfiguracionTutor(configuration);
        if(!loopback)return;
        if(httpFactory is null || !Uri.TryCreate(url,UriKind.Absolute,out var uri) || !EsHostFirmaInterno(uri.Host))
            throw new InvalidOperationException("La conexión interna de API Firma no está configurada.");
        using var cliente=httpFactory.CreateClient("FirmaTutorLoopback");
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var r=await cliente.GetAsync(new Uri(new Uri(uri.AbsoluteUri.TrimEnd('/')+"/"),"api/salud"),cancel.Token);
        if(!r.IsSuccessStatusCode || r.Content.Headers.ContentType?.MediaType!="application/json")
            throw new InvalidOperationException("API Firma no respondió a la comprobación interna.");
        using var salud=await System.Text.Json.JsonDocument.ParseAsync(await r.Content.ReadAsStreamAsync(cancel.Token),cancellationToken:cancel.Token);
        if(!salud.RootElement.TryGetProperty("estado",out var estado) || estado.GetString()!="disponible"
            || !salud.RootElement.TryGetProperty("utc",out _))
            throw new InvalidOperationException("El servicio interno no confirmó que API Firma esté disponible.");
    }

    public sealed class ErrorFirmaTutor(string codigo,string mensaje) : Exception(mensaje)
    {
        public string Codigo {get;}=codigo;
    }

    // Use only the existing /estampar and /validar-firma contract of API Firma.
    // For tutors, explicitly require the existing trust/revocation fields even when
    // another consumer accepts incomplete verification. This does not change e-Rubrica.
    private static void ExigirConfianzaPdfTutor(ValidacionFirma resultado)
    {
        if(resultado.Firmas is null || resultado.Firmas.Count!=resultado.CantidadFirmas)
            throw new ErrorFirmaTutor("MOVIL_FIRMA_API_RESPUESTA","API Firma no devolvió el detalle completo de las firmas.");
        foreach(var f in resultado.Firmas)
        {
            if(string.Equals(f.EstadoRevocacion,"Revocado",StringComparison.OrdinalIgnoreCase))
                throw new ErrorFirmaTutor("MOVIL_CERTIFICADO_REVOCADO","API Firma reportó un certificado revocado. No se guardó el PDF.");
            if(f.CertificadoVigente!=true)
                throw new ErrorFirmaTutor("MOVIL_CERTIFICADO_NO_VIGENTE","API Firma no confirmó la vigencia de una firma del PDF.");
            if(f.CadenaConfiable!=true)
                throw new ErrorFirmaTutor("MOVIL_CERTIFICADO_CADENA_NO_CONFIABLE","API Firma no pudo confirmar la cadena de confianza. No se guardó el PDF.");
            if(f.RevocacionValida!=true)
                throw new ErrorFirmaTutor("MOVIL_CERTIFICADO_REVOCACION_NO_COMPROBADA","API Firma no pudo comprobar la revocación. No se guardó el PDF.");
            if(f.IntegridadValida!=true || f.Valida!=true)
                throw new ErrorFirmaTutor("MOVIL_FIRMA_VALIDACION","API Firma no confirmó la integridad de todas las firmas. No se guardó el PDF.");
        }
    }

    public async Task<byte[]> FirmarPdfTutorSeguroAsync(byte[] original, byte[] archivo, string clave, X509Certificate2 cert,
        bool requiereMedico, int pagina, double xNorm, double yNorm, Action<string>? marcar=null)
    {
        marcar?.Invoke("API_CONEXION");
        if (!FirmaTutorDisponible(configuration))
            throw new ErrorFirmaTutor("MOVIL_FIRMA_API_CONFIGURACION","El servidor no tiene configurada una conexión segura con API Firma.");
        try { await ComprobarLoopbackTutorAsync(); }
        catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            logger.LogWarning("No se pudo comprobar la conexión interna de API Firma para tutor. Tipo: {Tipo}",ex.GetType().Name);
            throw new ErrorFirmaTutor("MOVIL_FIRMA_API_CONEXION_INTERNA","El servidor no pudo conectar internamente con API Firma. Contacta con soporte.");
        }
        marcar?.Invoke("PDF_POSICION");
        if (original.Length is 0 or > MaxPdf || !double.IsFinite(xNorm) || !double.IsFinite(yNorm)
            || xNorm is < 0 or > 0.70 || yNorm is < 0 or > 0.85)
            throw new InvalidOperationException("Revisa la posición de tu firma.");
        double x,y,ancho;
        int paginas;
        using (var pdf=UglyToad.PdfPig.PdfDocument.Open(original))
        {
            paginas=pdf.NumberOfPages;
            if(pagina<1 || pagina>paginas)throw new InvalidOperationException("La página no está disponible.");
            var p=pdf.GetPage(pagina);
            double w=p.Width*25.4/72,h=p.Height*25.4/72;
            x=w*xNorm; y=h*yNorm; ancho=Math.Min(160,w*0.28);
            if(ancho<50.3 || x+ancho>w || y+ancho*0.39>h)throw new InvalidOperationException("Selecciona un espacio suficiente para el sello.");
        }
        marcar?.Invoke("API_VALIDAR_ORIGINAL");
        var anterior=await ValidarPdfAsync(original,true);
        if(anterior.CantidadFirmas>0)ExigirConfianzaPdfTutor(anterior);
        if (anterior.CantidadFirmas<0 || requiereMedico && anterior.CantidadFirmas<1
            || anterior.CantidadFirmas>0 && (!anterior.Valido || !anterior.DocumentoCompletoCubierto || anterior.Firmas?.Count!=anterior.CantidadFirmas))
            throw new InvalidOperationException("No se pudieron validar las firmas originales.");
        using var formulario=new MultipartFormDataContent();
        AgregarPdf(formulario,original);
        formulario.Add(new ByteArrayContent(archivo),"certificado","certificado.p12");
        formulario.Add(new StringContent(clave),"clave");
        formulario.Add(new StringContent(pagina.ToString(CultureInfo.InvariantCulture)),"pagina");
        formulario.Add(new StringContent(x.ToString(CultureInfo.InvariantCulture)),"xMm");
        formulario.Add(new StringContent(y.ToString(CultureInfo.InvariantCulture)),"yMm");
        formulario.Add(new StringContent(ancho.ToString(CultureInfo.InvariantCulture)),"anchoMm");
        formulario.Add(new StringContent("Consentimiento del tutor"),"razon");
        marcar?.Invoke("API_ESTAMPAR");
        using var respuesta=await EnviarAsync("estampar",formulario,true);
        if(respuesta.Content.Headers.ContentType?.MediaType!="application/pdf")
            throw new InvalidOperationException("No se recibió el PDF firmado.");
        marcar?.Invoke("PDF_VALIDAR_FINAL");
        var firmado=await respuesta.Content.ReadAsByteArrayAsync();
        // Never accept a rewritten original. The new signature must be an incremental revision.
        if(firmado.Length<=original.Length || firmado.Length>MaxPdf || !firmado.AsSpan(0,original.Length).SequenceEqual(original))
            throw new InvalidOperationException("La firma no conservó el documento original.");
        using (var pdf=UglyToad.PdfPig.PdfDocument.Open(firmado))
            if(pdf.NumberOfPages!=paginas)throw new InvalidOperationException("Cambió el número de páginas.");
        var resultado=await ValidarPdfAsync(firmado,true);
        ExigirConfianzaPdfTutor(resultado);
        if(!resultado.Valido || !resultado.DocumentoCompletoCubierto || resultado.CantidadFirmas!=anterior.CantidadFirmas+1
            || resultado.Firmas?.Count!=resultado.CantidadFirmas
            || !string.Equals(resultado.Firmas.Last().HuellaDigital,cert.Thumbprint,StringComparison.OrdinalIgnoreCase)
            || !resultado.Firmas.Last().CubreDocumentoCompleto)
            throw new InvalidOperationException("No se confirmó una firma final válida del tutor.");
        for(int i=0;i<anterior.CantidadFirmas;i++)
            if(!string.Equals(anterior.Firmas![i].HuellaDigital,resultado.Firmas[i].HuellaDigital,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cambió una firma anterior.");
        return firmado;
    }

    private async Task<ValidacionFirma> ValidarPdfAsync(byte[] pdf, bool tutorSeguro = false)
    {
        using var formulario = new MultipartFormDataContent();
        AgregarPdf(formulario, pdf);
        using var respuesta = await EnviarAsync("validar-firma", formulario, tutorSeguro);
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
            FROM dbo.vt_usuarioContexto u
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

        await ExigirOrdenAsync(orden, nhcl, empresa, usuario);
        if ((tipo is TipoDocumentoFirma.Consentimiento or TipoDocumentoFirma.ConsentimientoEditor) &&
            await db.QueryFirstOrDefaultAsync<int>("""
                SELECT 1 FROM dbo.vt_autorizaciones
                WHERE autorizacion_id = @documentoId AND autorizacion_nhcl = @nhcl
                  AND autorizacion_orden = @orden
                """, new { documentoId, nhcl, orden }) != 1)
            throw new InvalidOperationException("El consentimiento no pertenece a la orden seleccionada.");
    }

    private async Task ExigirOrdenAsync(int orden, int nhcl, int empresa, int usuario)
    {
        if (orden <= 0 || nhcl <= 0 || !session.IsAuthenticated || session.IdUser != usuario)
            throw new InvalidOperationException("Selecciona una orden autorizada para firmar.");

        const string sql = """
            SELECT 1
            FROM dbo.vt_ordenAtencion o
            JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad AND ISNULL(l.loc_estado, 'A') = 'A'
            JOIN dbo.vt_usuarios u ON u.user_numero = @usuario AND u.user_estado = 'A'
            WHERE o.ordenAten_id = @orden AND o.ordenAten_nhcl = @nhcl AND l.idEmpresa = @empresa AND
            """ + " " + AuthService.AlcanceLocalidadUsuario;
        if (await db.QueryFirstOrDefaultAsync<int>(sql, new { orden, nhcl, empresa, usuario }) != 1)
            throw new InvalidOperationException("Selecciona una orden autorizada para firmar.");
    }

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
                0x80090005 => "No se pudo importar el certificado. Verifica el archivo .p12 o .pfx original y su contraseña.",
                0x80070005 or 0x80090010 => "El servidor no tiene permisos para abrir la clave privada del certificado.",
                _ => "No se pudo abrir el certificado. Verifica el archivo .p12 o .pfx y vuelve a intentarlo."
            }, ex);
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

    private async Task<HttpResponseMessage> EnviarAsync(string operacion, MultipartFormDataContent formulario, bool tutorSeguro = false)
    {
        var urlClinica = configuration["FirmaClinicaApi:Url"];
        var claveClinica = configuration["FirmaClinicaApi:ApiKey"];
        var usarConfigClinica = !string.IsNullOrWhiteSpace(urlClinica) || !string.IsNullOrWhiteSpace(claveClinica);
        var url = usarConfigClinica ? urlClinica : configuration["FirmaStampApi:BaseUrl"];
        var claveApi = usarConfigClinica ? claveClinica : configuration["FirmaStampApi:ApiKey"];
        var nombreUrl = usarConfigClinica ? "FirmaClinicaApi:Url" : "FirmaStampApi:BaseUrl";
        var nombreClave = usarConfigClinica ? "FirmaClinicaApi:ApiKey" : "FirmaStampApi:ApiKey";

        bool loopbackTutor=false;
        if (tutorSeguro)
        {
            if(!FirmaTutorDisponible(configuration))
                throw new InvalidOperationException("La conexión de firma del tutor no es segura.");
            var cfg = ConfiguracionTutor(configuration);
            loopbackTutor=cfg.Loopback;
            url = cfg.Url;
            claveApi = cfg.Clave;
            nombreUrl = "FirmaTutorApi:Url";
            nombreClave = "FirmaTutorApi:ApiKey";
        }
        var permitirHttp = loopbackTutor || !tutorSeguro && usarConfigClinica && configuration.GetValue<bool>("FirmaClinicaApi:PermitirHttp");
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && !(permitirHttp && baseUri.Scheme == Uri.UriSchemeHttp)) ||
            (loopbackTutor && !EsHostFirmaInterno(baseUri.Host)) ||
            !string.IsNullOrEmpty(baseUri.UserInfo) ||
            !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.Fragment))
            throw new InvalidOperationException($"Configura {nombreUrl} con la URL base autorizada de API.Firma publicada.");
        if (string.IsNullOrWhiteSpace(claveApi))
            throw new InvalidOperationException($"Configura {nombreClave} con la clave de esa instancia de API.Firma.");

        var baseNormalizada = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/");
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, new Uri(baseNormalizada, "api/documentos/" + operacion));
        solicitud.Headers.Add("X-API-Key", claveApi.Trim());
        solicitud.Content = formulario;
        if(loopbackTutor && httpFactory is null)throw new InvalidOperationException("Falta el cliente HTTP interno.");
        using var clienteInterno=loopbackTutor?httpFactory!.CreateClient("FirmaTutorLoopback"):null;
        var respuesta = await (clienteInterno??http).SendAsync(solicitud);
        if (respuesta.IsSuccessStatusCode)
            return respuesta;
        var estado = (int)respuesta.StatusCode;
        logger.LogWarning("API.Firma rechazó la operación {Operacion} con estado HTTP {Estado}.", operacion, estado);
        respuesta.Dispose();
        if(tutorSeguro)
            throw estado switch
            {
                401 or 403 => new ErrorFirmaTutor("MOVIL_FIRMA_API_AUTORIZACION","API Firma rechazó la autorización del servidor. Contacta con soporte."),
                404 => new ErrorFirmaTutor("MOVIL_FIRMA_API_RUTA","API Firma no encontró la operación de firma. Contacta con soporte."),
                429 => new ErrorFirmaTutor("MOVIL_FIRMA_API_LIMITE","API Firma está ocupada. Intenta más tarde."),
                >=500 or >=300 and <400 => new ErrorFirmaTutor("MOVIL_FIRMA_API_CONEXION","API Firma no está disponible. Intenta más tarde."),
                _ => new ErrorFirmaTutor("MOVIL_FIRMA_VALIDACION","API Firma rechazó el PDF o la credencial. No se guardó el documento.")
            };
        throw new InvalidOperationException(estado switch
        {
            401 => "API.Firma rechazó la clave configurada para el servicio publicado.",
            403 => "API.Firma no permite solicitudes desde este servidor.",
            404 => "La URL de API.Firma no contiene la ruta de documentos solicitada.",
            >= 300 and < 400 => "API.Firma redirigió la solicitud. Configura la URL HTTPS final del servicio.",
            _ => $"API Firma rechazó la operación ({estado}). Revisa el certificado y la posición de la firma."
        });
    }

    private static string MensajeValidacionFallida(ValidacionFirma resultado)
    {
        var motivos = resultado.Errores?.Select(error =>
        {
            var motivo = error.Codigo switch
            {
                "INTEGRIDAD_INVALIDA" => "la firma no coincide con el contenido del PDF",
                "CERTIFICADO_NO_VIGENTE" => "el certificado no estaba vigente en la fecha verificada",
                "CERTIFICADO_REVOCADO" => "la autoridad certificadora reportó el certificado como revocado",
                "REVOCACION_NO_COMPROBADA" => "API Firma no pudo completar la consulta de revocación (OCSP o CRL)",
                "CADENA_NO_CONFIABLE" => "API Firma no pudo construir la cadena hasta una autoridad de confianza",
                "SELLO_TIEMPO_INVALIDO" => "el sello de tiempo no superó la validación",
                _ => null
            };
            return motivo is not null && error.NumeroFirma is int numero ? $"En la firma {numero}, {motivo}" : motivo;
        }).OfType<string>().Distinct().ToArray();

        var mensaje = motivos is { Length: > 0 }
            ? $"El PDF no se guardó. {string.Join(". ", motivos)}."
            : "API Firma devolvió el PDF, pero no confirmó la validez de sus firmas. El documento no se guardó.";
        if (resultado.Errores?.Any(error => error.Codigo is "REVOCACION_NO_COMPROBADA" or "CADENA_NO_CONFIABLE") == true)
            mensaje += " Solicita a soporte que revise la cadena de la autoridad emisora y el acceso a sus servicios de revocación desde el servidor de API Firma.";
        return mensaje;
    }

    private sealed record ValidacionFirma(bool Valido, int CantidadFirmas, bool DocumentoCompletoCubierto,
        IReadOnlyList<ErrorValidacionFirma>? Errores, IReadOnlyList<DetalleValidacionFirma>? Firmas);
    private sealed record ErrorValidacionFirma(string? Codigo, int? NumeroFirma);
    private sealed record DetalleValidacionFirma(string? HuellaDigital, bool CubreDocumentoCompleto, bool? Valida, bool? IntegridadValida, bool? CertificadoVigente, bool? CadenaConfiable, bool? RevocacionValida, string? EstadoRevocacion);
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

public sealed record AltaParaFirma(byte[] Pdf, string? Version, bool EsCopiaFirmada,
    int Empresa, int Usuario, int Orden, int Nhcl, TipoDocumentoFirma Tipo, int DocumentoId);

public sealed record EstadoCertificadoPersonal(string Titular, DateTime Desde, DateTime Hasta, bool TieneClavePrivada)
{
    internal string Huella { get; init; } = "";
    public bool PuedeFirmar => TieneClavePrivada && DateTime.Now >= Desde && DateTime.Now <= Hasta;

    public string Vigencia => !TieneClavePrivada ? "Sin clave privada"
        : DateTime.Now < Desde ? "Aún no vigente"
        : DateTime.Now > Hasta ? "Vencido" : "Vigente";
}
