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
        if (status < 500 && value is not null && value is not ProblemDetails)
        {
            var payload = JsonSerializer.SerializeToElement(value);
            if (payload.ValueKind == JsonValueKind.Object &&
                payload.TryGetProperty("mensaje", out var m) && m.ValueKind == JsonValueKind.String)
                mensaje = m.GetString();
            if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("codigo",out var codigo) && codigo.ValueKind==JsonValueKind.String &&
                codigo.GetString() is string valor && (valor.StartsWith("MOVIL_CERTIFICADO_",StringComparison.Ordinal) || valor=="MOVIL_DOCUMENTO_VERSION") && valor.Length<=80)
                codigoFuncional=valor;
        }
        context.Result = new JsonResult(ErrorApiMovil.Cuerpo(context.HttpContext, status.Value, mensaje, codigoFuncional)) { StatusCode = status };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}