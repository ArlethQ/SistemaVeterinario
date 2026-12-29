using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace HosvetKardex.Web.Controller;

public sealed class ErrorApiMovil(RequestDelegate next, ILogger<ErrorApiMovil> logger)
{
    internal static readonly object Operacion = new();
    internal static bool EsMovil(HttpContext c) => c.Request.Path.StartsWithSegments("/api/movil");

    internal static object Cuerpo(HttpContext c, int estado, string? mensaje = null, string? codigoFuncional = null)
    {
        string codigo = codigoFuncional ?? (estado == 500
            ? c.Items[Operacion] as string ?? "MOVIL_ERROR_INTERNO"
            : $"MOVIL_HTTP_{estado}");
        mensaje ??= estado switch
        {
            400 => "Revisa los datos enviados.",
            401 => "Inicia sesión nuevamente.",
            403 => "No tienes acceso a esta operación.",
            404 => "El recurso solicitado no está disponible.",
            405 => "Método no permitido.",
            409 => "La operación no se puede completar en el estado actual.",
            >= 500 => "No se pudo completar la operación. Intenta nuevamente.",
            _ => "No se pudo completar la solicitud."
        };
        return new { exito = false, mensaje, codigo, traceId = c.TraceIdentifier };
    }

    public async Task InvokeAsync(HttpContext c)
    {
        if (!EsMovil(c)) { await next(c); return; }

        c.Response.Headers.CacheControl = "private, no-store";
        c.Response.Headers["X-Request-ID"] = c.TraceIdentifier;
        try
        {
            await next(c);
            if (!c.Response.HasStarted && c.Response.StatusCode >= 400 &&
                c.Response.ContentLength.GetValueOrDefault() == 0)
            {
                c.Response.ContentLength = null;
                await c.Response.WriteAsJsonAsync(Cuerpo(c, c.Response.StatusCode), c.RequestAborted);
            }
        }
        catch (OperationCanceledException) when (c.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception ex) when (!c.Response.HasStarted && !c.RequestAborted.IsCancellationRequested)
        {
            int estado = ex is BadHttpRequestException bad ? bad.StatusCode : 500;
            if (estado >= 500 && Equals(c.Items[Operacion], "MOVIL_CERTIFICADO_TUTOR"))
                logger.LogError("Error de certificado móvil {Tipo} ({TraceId})",ex.GetType().Name,c.TraceIdentifier);
            else if (estado >= 500)
                logger.LogError(ex, "Error API móvil {Operacion} ({TraceId}) en {Endpoint}",
                    c.Items[Operacion] ?? "MOVIL_ERROR_INTERNO", c.TraceIdentifier, c.GetEndpoint()?.DisplayName);
            c.Response.Clear();
            c.Response.StatusCode = estado;
            c.Response.Headers.CacheControl = "private, no-store";
            c.Response.Headers["X-Request-ID"] = c.TraceIdentifier;
            await c.Response.WriteAsJsonAsync(Cuerpo(c, estado), c.RequestAborted);
        }
    }
}

// Mantiene los mensajes funcionales existentes; nunca devuelve detalles de excepciones.
public sealed class ErrorApiMovilFilter : IAlwaysRunResultFilter
{
    // Only fixed messages/codes can cross the API boundary for a 5xx signature failure.
    private static string? MensajeFirmaControlado(string? codigo) => codigo switch
    {
        "MOVIL_FIRMA_NO_DISPONIBLE" or "MOVIL_FIRMA_API_CONFIGURACION" => "El servicio de firma no tiene una conexión segura configurada.",
        "MOVIL_FIRMA_API_CONEXION_INTERNA" => "El servidor no pudo conectar internamente con API Firma.",
        "MOVIL_FIRMA_API_AUTORIZACION" => "API Firma rechazó la autorización del servidor.",
        "MOVIL_FIRMA_API_RUTA" => "API Firma no encontró la operación solicitada.",
        "MOVIL_FIRMA_API_LIMITE" => "El servicio de firma está ocupado. Intenta más tarde.",
        "MOVIL_FIRMA_API_CONEXION" or "MOVIL_FIRMA_API_RESPUESTA" => "No se pudo confirmar la respuesta de API Firma.",
        "MOVIL_FIRMA_VALIDACION" => "No se pudo validar la firma electrónica. No se guardó el PDF.",
        "MOVIL_FIRMA_INTERNA_SOLICITUD" => "Error consultando la solicitud de firma.",
        "MOVIL_FIRMA_INTERNA_PDF_ORIGINAL" => "Error recuperando el PDF original.",
        "MOVIL_FIRMA_INTERNA_CREDENCIAL" => "Error interno al preparar el certificado.",
        "MOVIL_FIRMA_INTERNA_API_CONEXION" => "Error interno al conectar con API Firma.",
        "MOVIL_FIRMA_INTERNA_PDF_POSICION" => "Error interno al preparar la página y posición de firma.",
        "MOVIL_FIRMA_INTERNA_API_VALIDAR_ORIGINAL" => "Error interno al validar el documento original.",
        "MOVIL_FIRMA_INTERNA_API_ESTAMPAR" => "Error interno al solicitar el PDF firmado a API Firma.",
        "MOVIL_FIRMA_INTERNA_PDF_VALIDAR_FINAL" => "Error interno al validar el PDF devuelto por API Firma.",
        "MOVIL_FIRMA_INTERNA_REGISTRO" => "Error interno al registrar la firma. Consulta su estado antes de reintentar.",
        _=>null
    };

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (!ErrorApiMovil.EsMovil(context.HttpContext)) return;
        var result = context.Result;
        var value = (result as ObjectResult)?.Value ?? (result as JsonResult)?.Value;
        int? status = (result as IStatusCodeActionResult)?.StatusCode ??
                      (value as ProblemDetails)?.Status;
        if (status is not >= 400) return;
        // Dejar que autenticación/autorización apliquen sus cabeceras; el middleware
        // agrega el JSON a las respuestas vacías al final.
        if (result is ChallengeResult or ForbidResult) return;
        string? mensaje = null;
        string? codigoFuncional = null;
        bool operacionFirma=Equals(context.HttpContext.Items[ErrorApiMovil.Operacion],"MOVIL_FIRMA_CERTIFICADO");
        if ((status < 500 || operacionFirma) && value is not null && value is not ProblemDetails)
        {
            var payload = JsonSerializer.SerializeToElement(value);
            if (payload.ValueKind == JsonValueKind.Object)
            {
                if (status < 500 && payload.TryGetProperty("mensaje", out var m) && m.ValueKind == JsonValueKind.String)
                    mensaje = m.GetString();
                if (payload.TryGetProperty("codigo",out var codigo) && codigo.ValueKind==JsonValueKind.String &&
                    codigo.GetString() is string valor && valor.Length<=80)
                {
                    var controlado=operacionFirma?MensajeFirmaControlado(valor):null;
                    if(controlado is not null)
                    {
                        codigoFuncional=valor;
                        // For 5xx, never forward arbitrary message or exception details.
                        if(status>=500)mensaje=controlado;
                    }
                    else if(status<500 && (valor.StartsWith("MOVIL_CERTIFICADO_",StringComparison.Ordinal) ||
                        valor=="MOVIL_DOCUMENTO_VERSION" || valor=="MOVIL_TUTOR_IDENTIFICACION"))
                        codigoFuncional=valor;
                }
            }
        }
        context.Result = new JsonResult(ErrorApiMovil.Cuerpo(context.HttpContext, status.Value, mensaje, codigoFuncional)) { StatusCode = status };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}