using System.Net;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace HosvetKardex.Web.Services;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "mail.numericasoftware.com";
    public int Puerto { get; set; } = 8889;
    public string Usuario { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string NombreRemitente { get; set; } = "Sistema Veterinario";
    public int TimeoutMs { get; set; } = 15000;
    public string Seguridad { get; set; } = "Auto";
}

public interface IEmailService
{
    Task EnviarAsync(
        string destinatario,
        string asunto,
        string contenidoHtml,
        CancellationToken cancellationToken = default,
        (string Nombre, byte[] Contenido)? pdf = null,
        byte[]? logoInline = null);
}

public static class PlantillaCorreoEmpresarial
{
    public const string LogoContentId = "empresa-logo";

    public static string Construir(
        string nombreEmpresa,
        string? subtitulo,
        string badge,
        string titulo,
        string contenidoHtml,
        string notaPie,
        bool tieneLogo,
        string colorBadgeFondo = "#e0f2fe",
        string colorBadgeTexto = "#0369a1")
    {
        var empresa = string.IsNullOrWhiteSpace(nombreEmpresa) ? "Tu clínica veterinaria" : nombreEmpresa.Trim();
        var empresaHtml = WebUtility.HtmlEncode(empresa);
        var subtituloHtml = string.IsNullOrWhiteSpace(subtitulo)
            ? ""
            : $"<div style=\"font-size:12px;color:#bfdbfe;margin-top:3px;letter-spacing:0.3px;\">{WebUtility.HtmlEncode(subtitulo.Trim())}</div>";
        var badgeHtml = WebUtility.HtmlEncode(badge);
        var tituloHtml = WebUtility.HtmlEncode(titulo);
        var pieHtml = WebUtility.HtmlEncode(notaPie);
        var anio = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).Year;

        var cabeceraInterna = tieneLogo
            ? $"""
              <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="width:100%;border-collapse:collapse;">
                <tr>
                  <td style="width:1%;padding-right:16px;vertical-align:middle;">
                    <div style="background:#ffffff;border-radius:10px;padding:6px 10px;display:inline-block;line-height:0;">
                      <img src="cid:{LogoContentId}" alt="{empresaHtml}" style="max-height:46px;max-width:140px;width:auto;height:auto;display:block;border:0;" />
                    </div>
                  </td>
                  <td style="vertical-align:middle;">
                    <div style="font-size:20px;font-weight:700;line-height:1.25;color:#ffffff;letter-spacing:-0.2px;">{empresaHtml}</div>
                    {subtituloHtml}
                  </td>
                </tr>
              </table>
              """
            : $"""
              <div style="font-size:22px;font-weight:700;line-height:1.25;color:#ffffff;letter-spacing:-0.2px;">{empresaHtml}</div>
              {subtituloHtml}
              """;

        return $"""
            <!doctype html>
            <html lang="es">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width,initial-scale=1" />
            </head>
            <body style="margin:0;padding:0;background-color:#eef4f9;font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#1f364d;-webkit-font-smoothing:antialiased;">
              <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="width:100%;background-color:#eef4f9;padding:28px 12px;">
                <tr>
                  <td align="center">
                    <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="width:100%;max-width:600px;background-color:#ffffff;border:1px solid #dbe6f0;border-radius:16px;overflow:hidden;box-shadow:0 6px 22px rgba(8,47,92,0.08);">
                      <tr>
                        <td style="padding:24px 28px;background-color:#082f5c;background-image:linear-gradient(135deg,#082f5c 0%,#0e5a9c 100%);">
                          {cabeceraInterna}
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:28px 30px;">
                          <div style="margin-bottom:12px;">
                            <span style="display:inline-block;background-color:{colorBadgeFondo};color:{colorBadgeTexto};font-size:11px;font-weight:700;letter-spacing:0.7px;text-transform:uppercase;padding:4px 11px;border-radius:999px;">
                              {badgeHtml}
                            </span>
                          </div>
                          <h1 style="margin:0 0 16px;font-size:21px;line-height:1.3;color:#082868;font-weight:700;">
                            {tituloHtml}
                          </h1>
                          <div style="font-size:15px;line-height:1.65;color:#253c53;">
                            {contenidoHtml}
                          </div>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:18px 30px;background-color:#f8fafc;border-top:1px solid #e2e8f0;">
                          <p style="margin:0 0 8px;font-size:12px;line-height:1.55;color:#64748b;">
                            {pieHtml}
                          </p>
                          <p style="margin:0;font-size:11px;color:#94a3b8;">
                            © {anio} {empresaHtml} · Enviado automáticamente
                          </p>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    public static string TarjetaDetalles(params (string Etiqueta, string Valor)[] filas)
    {
        var visibles = filas.Where(f => !string.IsNullOrWhiteSpace(f.Valor)).ToList();
        if (visibles.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        sb.Append("""<table role="presentation" cellpadding="0" cellspacing="0" border="0" style="width:100%;border-collapse:collapse;background-color:#f4f8fc;border:1px solid #dce8f2;border-radius:12px;overflow:hidden;margin:18px 0;">""");
        for (var i = 0; i < visibles.Count; i++)
        {
            var (etiqueta, valor) = visibles[i];
            var borde = i < visibles.Count - 1 ? "border-bottom:1px solid #e2edf5;" : "";
            sb.Append($"""
                <tr>
                  <td style="padding:11px 16px;font-size:13px;font-weight:600;color:#52677d;width:36%;vertical-align:top;{borde}">{WebUtility.HtmlEncode(etiqueta)}</td>
                  <td style="padding:11px 16px;font-size:14px;font-weight:600;color:#0f2942;vertical-align:top;{borde}">{WebUtility.HtmlEncode(valor)}</td>
                </tr>
                """);
        }
        sb.Append("</table>");
        return sb.ToString();
    }
}

public sealed class EmailService(
    IOptions<SmtpOptions> options,
    ILogger<EmailService> logger) : IEmailService
{
    private readonly SmtpOptions _options = options.Value;

    public async Task EnviarAsync(
        string destinatario,
        string asunto,
        string contenidoHtml,
        CancellationToken cancellationToken = default,
        (string Nombre, byte[] Contenido)? pdf = null,
        byte[]? logoInline = null)
    {
        DemoAislamiento.ExigirProduccion();
        ValidarConfiguracion();

        var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress(_options.NombreRemitente, _options.Usuario));
        mensaje.To.Add(MailboxAddress.Parse(destinatario));
        mensaje.Subject = asunto;
        var cuerpo = new BodyBuilder { HtmlBody = contenidoHtml };
        if (logoInline is { Length: > 0 })
        {
            var recurso = cuerpo.LinkedResources.Add("logo-empresa.png", logoInline, new ContentType("image", "png"));
            recurso.ContentId = PlantillaCorreoEmpresarial.LogoContentId;
            recurso.ContentDisposition = new ContentDisposition(ContentDisposition.Inline);
        }
        if (pdf is { } adjunto)
            cuerpo.Attachments.Add(adjunto.Nombre, adjunto.Contenido, new ContentType("application", "pdf"));
        mensaje.Body = cuerpo.ToMessageBody();

        using var cliente = new SmtpClient { Timeout = _options.TimeoutMs };
        try
        {
            var seguridad = ParseSeguridad(_options.Seguridad);
            await cliente.ConnectAsync(_options.Host, _options.Puerto, seguridad, cancellationToken);
            await cliente.AuthenticateAsync(_options.Usuario, _options.Password, cancellationToken);
            await cliente.SendAsync(mensaje, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo enviar el correo por SMTP.");
            throw;
        }
        finally
        {
            if (cliente.IsConnected)
                await cliente.DisconnectAsync(true, cancellationToken);
        }
    }

    private void ValidarConfiguracion()
    {
        if (string.IsNullOrWhiteSpace(_options.Host))
            throw new InvalidOperationException("No se configuró el host SMTP.");
        if (string.IsNullOrWhiteSpace(_options.Usuario) || string.IsNullOrWhiteSpace(_options.Password))
            throw new InvalidOperationException("No se configuraron las credenciales SMTP.");
        if (_options.Puerto is < 1 or > 65535)
            throw new InvalidOperationException("El puerto SMTP configurado no es válido.");
    }

    private static SecureSocketOptions ParseSeguridad(string? valor) =>
        Enum.TryParse<SecureSocketOptions>(valor, true, out var seguridad)
            ? seguridad
            : SecureSocketOptions.Auto;
}
