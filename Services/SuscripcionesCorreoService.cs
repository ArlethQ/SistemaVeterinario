using System.Globalization;
using System.Net;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

// La cola se registra junto con cada cambio comercial. SMTP nunca determina si
// una contratación, pago o alta debe confirmarse.
public sealed class SuscripcionesCorreoService(
    ISqlDataService db, SuscripcionesService suscripciones, IEmailService correo,
    ILogger<SuscripcionesCorreoService> logger)
{
    private sealed class Trabajo
    {
        public Guid IdCompra { get; set; }
        public byte Tipo { get; set; }
        public int Intentos { get; set; }
        public Guid Token { get; set; }
    }

    internal async Task ProcesarAsync(CancellationToken ct)
    {
        await suscripciones.AsegurarAsync();
        for (int i = 0; i < 10; i++)
        {
            ct.ThrowIfCancellationRequested();
            var token = Guid.NewGuid();
            var trabajo = await db.QueryFirstOrDefaultAsync<Trabajo>("""
                ;WITH siguiente AS (
                    SELECT TOP (1) c.*
                    FROM dbo.VT_SUSCRIPCION_CORREO c WITH (UPDLOCK,ROWLOCK)
                    WHERE c.EnviadoUtc IS NULL AND c.ProximoIntentoUtc <= SYSUTCDATETIME()
                        AND (c.BloqueoHastaUtc IS NULL OR c.BloqueoHastaUtc < SYSUTCDATETIME())
                        AND NOT EXISTS (
                            SELECT 1 FROM dbo.VT_SUSCRIPCION_CORREO anterior
                            WHERE anterior.IdCompra=c.IdCompra AND anterior.Tipo<c.Tipo AND anterior.EnviadoUtc IS NULL
                        )
                    ORDER BY c.FechaUtc,c.Tipo
                )
                UPDATE siguiente SET BloqueoHastaUtc=DATEADD(minute,5,SYSUTCDATETIME()),
                    Intentos=Intentos+1,Token=@token
                OUTPUT inserted.IdCompra,inserted.Tipo,inserted.Intentos,inserted.Token;
                """, new { token });
            if (trabajo is null) return;

            try
            {
                var compra = await suscripciones.ObtenerAsync(trabajo.IdCompra)
                    ?? throw new InvalidOperationException("No se encontró la solicitud.");
                var (asunto, html) = Preparar(compra, trabajo.Tipo);
                await correo.EnviarAsync(compra.Correo, asunto, html, ct);
                await db.ExecuteAsync("""
                    UPDATE dbo.VT_SUSCRIPCION_CORREO SET EnviadoUtc=SYSUTCDATETIME(),BloqueoHastaUtc=NULL,Token=NULL
                    WHERE IdCompra=@IdCompra AND Tipo=@Tipo AND Token=@Token AND EnviadoUtc IS NULL;
                    """, trabajo);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Correo pendiente de suscripción {Id} tipo {Tipo}.", trabajo.IdCompra, trabajo.Tipo);
                var minutos = Math.Min(60, 2 * Math.Max(1, trabajo.Intentos));
                await db.ExecuteAsync("""
                    UPDATE dbo.VT_SUSCRIPCION_CORREO SET BloqueoHastaUtc=NULL,Token=NULL,
                        ProximoIntentoUtc=DATEADD(minute,@minutos,SYSUTCDATETIME())
                    WHERE IdCompra=@IdCompra AND Tipo=@Tipo AND Token=@Token AND EnviadoUtc IS NULL;
                    """, new { trabajo.IdCompra, trabajo.Tipo, trabajo.Token, minutos });
            }
        }
    }

    private static (string Asunto, string Html) Preparar(CompraSuscripcion compra, byte tipo)
    {
        var plan = CatalogoSuscripciones.Obtener(compra.Plan);
        var nombre = WebUtility.HtmlEncode(compra.Contacto);
        var empresa = WebUtility.HtmlEncode(compra.Empresa);
        var usuario = WebUtility.HtmlEncode(compra.UsuarioAdministrador ?? compra.Correo);
        var nombrePlan = WebUtility.HtmlEncode(plan.Nombre);
        var total = compra.Total.ToString("N2", CultureInfo.GetCultureInfo("es-EC"));
        var asunto = tipo switch
        {
            1 when compra.Total == 0 => "Recibimos tu solicitud gratuita | e-ForVets",
            1 => "Recibimos tu solicitud de suscripción | e-ForVets",
            2 => "Pago confirmado | e-ForVets",
            3 => "Tu veterinaria está activa | e-ForVets",
            _ => throw new InvalidOperationException("Tipo de aviso no válido.")
        };
        var titulo = tipo switch { 1 => "Solicitud recibida", 2 => "Pago confirmado", _ => "¡Tu veterinaria está lista!" };
        var texto = tipo switch
        {
            1 when compra.Total == 0 => "Recibimos tu solicitud del plan Gratuito. Revisaremos el alta de tu veterinaria y te avisaremos cuando puedas ingresar. No necesitas realizar ningún pago.",
            1 => "Recibimos tu solicitud de suscripción. Si todavía no has realizado el pago, puedes completarlo desde la ventana de pago. Te notificaremos cuando lo confirmemos y cuando tu veterinaria esté activa.",
            2 => "Confirmamos el pago de tu suscripción. Estamos preparando el acceso a tu veterinaria. Recibirás otro correo cuando tu cuenta esté activa.",
            _ => $"Tu veterinaria y su administrador están activos. Ingresa a e-ForVets con el usuario <strong>{usuario}</strong> y la contraseña elegida durante el registro o proporcionada por tu administrador autorizado. Por tu seguridad, no enviamos contraseñas por correo."
        };
        var extras = "";
        if (compra.Extras > 0) extras += $"<li>{compra.Extras} usuario(s) adicional(es)</li>";
        if (compra.Contax) extras += "<li>e-Bravus</li>";
        if (compra.Petshop) extras += "<li>Petshop</li>";
        var complementos = extras.Length > 0 ? $"<ul style='margin:8px 0 0;padding-left:20px'>{extras}</ul>" : "";
        var botonContinuar = "";
        if (tipo == 1 && compra.Total > 0)
        {
            var baseUrl = string.IsNullOrWhiteSpace(compra.OrigenUrl) ? "https://e-forvets.com" : compra.OrigenUrl.TrimEnd('/');
            var expTicks = DateTimeOffset.UtcNow.AddMinutes(30).UtcTicks;
            var urlContinuar = $"{baseUrl}/registro?compra={compra.Id:N}&exp={expTicks}";
            botonContinuar = $"""
                <div style="margin:20px 0">
                    <a href="{urlContinuar}" style="display:inline-block;padding:12px 22px;background:#082868;color:#fff;text-decoration:none;border-radius:8px;font-weight:bold">Continuar con el registro y pago</a>
                    <div style="font-size:12px;color:#60758a;margin-top:8px">Este enlace es válido por 30 minutos por si se cerró tu pantalla.</div>
                </div>
                """;
        }
        var html = $"""
            <!doctype html><html lang="es"><body style="margin:0;background:#f2f6fa;font-family:Arial,sans-serif;color:#253c53">
            <div style="max-width:600px;margin:24px auto;background:#fff;border:1px solid #dce8ef;border-radius:12px;overflow:hidden">
                <div style="padding:24px;background:#082868;color:#fff"><strong style="font-size:23px">e-ForVets</strong><div style="font-size:12px;margin-top:6px">GESTIÓN VETERINARIA</div></div>
                <div style="padding:24px"><h1 style="color:#082868;font-size:23px;margin:0 0 16px">{titulo}</h1>
                    <p>Hola, {nombre}.</p><p style="line-height:1.6">{texto}</p>
                    {botonContinuar}
                    <div style="padding:16px;background:#f3f9fc;border-radius:8px;line-height:1.6">
                        <strong>Resumen de la suscripción</strong><br>
                        Veterinaria: {empresa}<br>Plan: {nombrePlan}<br>
                        Mensualidad: USD {total} (IVA incluido){complementos}
                    </div>
                    <p style="font-size:13px;color:#60758a;margin-top:24px">Gracias por confiar en e-ForVets.</p>
                </div>
                <div style="padding:16px;background:#f7fafc;font-size:12px;color:#60758a">Notificación automática de e-ForVets.</div>
            </div></body></html>
            """;
        return (asunto, html);
    }
}

public sealed class SuscripcionesCorreoWorker(IServiceScopeFactory scopes, ILogger<SuscripcionesCorreoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<SuscripcionesCorreoService>().ProcesarAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "No se procesaron los avisos de suscripciones en este ciclo.");
            }
        }
    }
}
