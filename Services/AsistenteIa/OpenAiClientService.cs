using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HosvetKardex.Web.Models;
using Microsoft.Extensions.Options;

namespace HosvetKardex.Web.Services.AsistenteIa;

public sealed class OpenAiChatMessage
{
    public string Role { get; set; } = string.Empty;
    public string? Content { get; set; }
    public string? ToolCallId { get; set; }
    public List<OpenAiToolCall>? ToolCalls { get; set; }
}

public sealed class OpenAiToolCall
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = "function";
    public OpenAiFunctionCall Function { get; set; } = new();
}

public sealed class OpenAiFunctionCall
{
    public string Name { get; set; } = string.Empty;
    public string Arguments { get; set; } = "{}";
}

public sealed class OpenAiToolDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public JsonElement ParametersSchema { get; set; }
}

public sealed class OpenAiCompletionResult
{
    public bool Exito { get; init; }
    public string? Content { get; init; }
    public List<OpenAiToolCall> ToolCalls { get; init; } = [];
    public string? Modelo { get; init; }
    public int? PromptTokens { get; init; }
    public int? CompletionTokens { get; init; }
    public string? MensajeErrorUsuario { get; init; }
    public int? CodigoHttp { get; init; }
    /// <summary>Clave, saldo o modelo mal configurados: repetir la consulta no lo arregla.</summary>
    public bool FalloConfiguracion { get; init; }
    /// <summary>Se llegó al máximo de texto por respuesta.</summary>
    public bool Cortada { get; init; }
}

public sealed class OpenAiClientService(
    HttpClient httpClient,
    IOptionsMonitor<OpenAiOptions> optionsMonitor,
    ILogger<OpenAiClientService> logger)
{
    /// <summary>Lo que ve el usuario si el fallo es de configuración. La causa exacta va solo al registro del servidor.</summary>
    public const string NoDisponible = "El asistente no está disponible en este momento. Inténtalo más tarde y, si sigue igual, avisa al administrador del sistema.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string LeerClave() => optionsMonitor.CurrentValue.ApiKey is { } propia && !string.IsNullOrWhiteSpace(propia)
        ? propia.Trim()
        : Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim() ?? string.Empty;

    /// <summary>Activado y con clave. Se comprueba antes de guardar la pregunta: sin clave no puede responder ninguna.</summary>
    public bool EstaDisponible()
    {
        if (!optionsMonitor.CurrentValue.Enabled) return false;
        if (LeerClave().Length > 0) return true;
        logger.LogError("El Asistente IA no puede responder: falta la clave de OpenAI. Configura OpenAI:ApiKey en appsettings.Local.json del servidor o la variable OpenAI__ApiKey.");
        return false;
    }

    public async Task<OpenAiCompletionResult> CompletarChatAsync(
        IReadOnlyList<OpenAiChatMessage> messages,
        IReadOnlyList<OpenAiToolDefinition>? tools = null,
        string? modelOverride = null,
        int? maxTokens = null,
        string eleccionHerramienta = "auto",
        bool unaHerramienta = false,
        CancellationToken cancellationToken = default)
    {
        var options = optionsMonitor.CurrentValue;
        if (!options.Enabled)
        {
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "El asistente de IA se encuentra deshabilitado en la configuración actual."
            };
        }

        if (!EstaDisponible())
            return new OpenAiCompletionResult { FalloConfiguracion = true, MensajeErrorUsuario = NoDisponible };
        var apiKey = LeerClave();

        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? "https://api.openai.com/v1/"
            : options.BaseUrl.Trim();
        if (!baseUrl.EndsWith('/'))
            baseUrl += "/";

        if (!Uri.TryCreate(baseUrl + "chat/completions", UriKind.Absolute, out var endpoint))
        {
            logger.LogError("El Asistente IA no puede responder: la dirección de OpenAI (OpenAI:BaseUrl) no es válida.");
            return new OpenAiCompletionResult { FalloConfiguracion = true, MensajeErrorUsuario = NoDisponible };
        }

        var modeloSolicitado = !string.IsNullOrWhiteSpace(modelOverride)
            ? modelOverride.Trim()
            : (!string.IsNullOrWhiteSpace(options.DefaultModel) ? options.DefaultModel.Trim() : "gpt-4o-mini");

        var limiteTokens = Math.Max(maxTokens ?? 0, options.MaxTokensPerResponse > 0 ? options.MaxTokensPerResponse : 900);

        var payload = BuildRequestJson(modeloSolicitado, limiteTokens, messages, tools, eleccionHerramienta, unaHerramienta);

        // Un segundo intento cuando el fallo es pasajero: el usuario no debería tener que repetir la pregunta.
        var resultado = await IntentarAsync(endpoint, apiKey, payload, modeloSolicitado, limiteTokens, cancellationToken);
        if (!resultado.Exito && !resultado.FalloConfiguracion && resultado.CodigoHttp is null or 408 or 429 or >= 500 && !cancellationToken.IsCancellationRequested)
        {
            // Con el límite por minuto agotado, reintentar enseguida vuelve a fallar.
            await Task.Delay(TimeSpan.FromMilliseconds(resultado.CodigoHttp == 429 ? 2500 : 800), cancellationToken);
            resultado = await IntentarAsync(endpoint, apiKey, payload, modeloSolicitado, limiteTokens, cancellationToken);
        }
        return resultado;
    }

    private async Task<OpenAiCompletionResult> IntentarAsync(
        Uri endpoint, string apiKey, string payload, string modeloSolicitado, int limiteTokens, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        // Una respuesta normal tarda de 2 a 8 s. Si se queda colgada, es mejor reintentar que agotar la paciencia del usuario.
        using var espera = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        espera.CancelAfter(TimeSpan.FromSeconds(limiteTokens > 1000 ? 38 : 22));

        try
        {
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, espera.Token);
            var responseBody = await response.Content.ReadAsStringAsync(espera.Token);

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                var motivo = LeerMotivoError(responseBody);
                // Sin saldo también responde 429, pero esperar no lo arregla.
                bool sinSaldo = ((string[])["insufficient_quota", "credit_balance_exhausted", "billing"]).Any(m => motivo.Contains(m, StringComparison.OrdinalIgnoreCase));
                bool configuracion = statusCode is 401 or 403 or 404 || sinSaldo;
                logger.Log(configuracion ? LogLevel.Error : LogLevel.Warning,
                    "OpenAI respondió con código HTTP {StatusCode} ({Motivo}).{Ayuda}", statusCode, motivo,
                    sinSaldo ? " La cuenta de OpenAI se quedó sin créditos: el Asistente IA no responderá hasta que se recargue en platform.openai.com, sección Billing."
                    : configuracion ? " Revisa la clave y el modelo configurado." : string.Empty);
                return new OpenAiCompletionResult
                {
                    Exito = false,
                    CodigoHttp = statusCode,
                    FalloConfiguracion = configuracion,
                    MensajeErrorUsuario = configuracion ? NoDisponible : MapearErrorHttp(response.StatusCode)
                };
            }

            return ParseResponse(responseBody, modeloSolicitado);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Tiempo de espera agotado al consultar OpenAI.");
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "El asistente tardó demasiado en responder. Por favor, intenta nuevamente en unos segundos."
            };
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Error de conectividad al consultar OpenAI.");
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "No se pudo conectar con el asistente. Inténtalo de nuevo en unos minutos."
            };
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "No se pudo interpretar la respuesta JSON de OpenAI.");
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "La respuesta del servicio de IA tuvo un formato inesperado. Intenta de nuevo."
            };
        }
    }

    private static string BuildRequestJson(
        string model,
        int maxTokens,
        IReadOnlyList<OpenAiChatMessage> messages,
        IReadOnlyList<OpenAiToolDefinition>? tools,
        string eleccionHerramienta, bool unaHerramienta)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("model", model);
            writer.WriteNumber("max_tokens", maxTokens);
            writer.WriteNumber("temperature", 0.2);

            writer.WriteStartArray("messages");
            foreach (var msg in messages)
            {
                writer.WriteStartObject();
                writer.WriteString("role", msg.Role);

                if (msg.ToolCalls is { Count: > 0 })
                {
                    if (msg.Content is null)
                        writer.WriteNull("content");
                    else
                        writer.WriteString("content", msg.Content);

                    writer.WriteStartArray("tool_calls");
                    foreach (var tc in msg.ToolCalls)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("id", tc.Id);
                        writer.WriteString("type", tc.Type);
                        writer.WriteStartObject("function");
                        writer.WriteString("name", tc.Function.Name);
                        writer.WriteString("arguments", tc.Function.Arguments);
                        writer.WriteEndObject();
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }
                else
                {
                    writer.WriteString("content", msg.Content ?? string.Empty);
                }

                if (!string.IsNullOrWhiteSpace(msg.ToolCallId))
                    writer.WriteString("tool_call_id", msg.ToolCallId);

                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            if (tools is { Count: > 0 })
            {
                writer.WriteStartArray("tools");
                foreach (var tool in tools)
                {
                    writer.WriteStartObject();
                    writer.WriteString("type", "function");
                    writer.WriteStartObject("function");
                    writer.WriteString("name", tool.Name);
                    writer.WriteString("description", tool.Description);
                    writer.WritePropertyName("parameters");
                    tool.ParametersSchema.WriteTo(writer);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                // Un trámite por mensaje: a veces repetía el anterior junto con el nuevo.
                if (unaHerramienta) writer.WriteBoolean("parallel_tool_calls", false);
                if (eleccionHerramienta is "auto" or "required" or "none")
                    writer.WriteString("tool_choice", eleccionHerramienta);
                else
                {
                    // El nombre de una herramienta: tiene que ser esa.
                    writer.WriteStartObject("tool_choice");
                    writer.WriteString("type", "function");
                    writer.WriteStartObject("function");
                    writer.WriteString("name", eleccionHerramienta);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static OpenAiCompletionResult ParseResponse(string json, string fallbackModel)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string modelo = root.TryGetProperty("model", out var modelEl) && modelEl.ValueKind == JsonValueKind.String
            ? modelEl.GetString() ?? fallbackModel
            : fallbackModel;

        int? promptTokens = null;
        int? completionTokens = null;
        if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
        {
            if (usageEl.TryGetProperty("prompt_tokens", out var ptEl) && ptEl.TryGetInt32(out var pt))
                promptTokens = pt;
            if (usageEl.TryGetProperty("completion_tokens", out var ctEl) && ctEl.TryGetInt32(out var ct))
                completionTokens = ct;
        }

        if (!root.TryGetProperty("choices", out var choicesEl) ||
            choicesEl.ValueKind != JsonValueKind.Array ||
            choicesEl.GetArrayLength() == 0)
        {
            return new OpenAiCompletionResult
            {
                Exito = false,
                Modelo = modelo,
                PromptTokens = promptTokens,
                CompletionTokens = completionTokens,
                MensajeErrorUsuario = "El servicio de IA no devolvió ninguna respuesta."
            };
        }

        var messageEl = choicesEl[0].GetProperty("message");
        string? content = messageEl.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String
            ? contentEl.GetString()
            : null;

        var toolCalls = new List<OpenAiToolCall>();
        if (messageEl.TryGetProperty("tool_calls", out var tcArrayEl) && tcArrayEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var tcEl in tcArrayEl.EnumerateArray())
            {
                var id = tcEl.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? string.Empty : string.Empty;
                var type = tcEl.TryGetProperty("type", out var typeEl) ? typeEl.GetString() ?? "function" : "function";
                if (!tcEl.TryGetProperty("function", out var fnEl) || fnEl.ValueKind != JsonValueKind.Object)
                    continue;

                var fnName = fnEl.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? string.Empty : string.Empty;
                var fnArgs = fnEl.TryGetProperty("arguments", out var argsEl) ? argsEl.GetString() ?? "{}" : "{}";

                if (!string.IsNullOrWhiteSpace(fnName))
                {
                    toolCalls.Add(new OpenAiToolCall
                    {
                        Id = id,
                        Type = type,
                        Function = new OpenAiFunctionCall
                        {
                            Name = fnName,
                            Arguments = fnArgs
                        }
                    });
                }
            }
        }

        return new OpenAiCompletionResult
        {
            Exito = true,
            Content = content,
            ToolCalls = toolCalls,
            Modelo = modelo,
            PromptTokens = promptTokens,
            CompletionTokens = completionTokens,
            Cortada = choicesEl[0].TryGetProperty("finish_reason", out var finEl) && finEl.ValueKind == JsonValueKind.String && finEl.GetString() == "length"
        };
    }

    /// <summary>Solo el código del error: su mensaje puede incluir parte de la clave.</summary>
    private static string LeerMotivoError(string cuerpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(cuerpo);
            if (!doc.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object) return "sin detalle";
            // Los dos: sin créditos el código es "credit_balance_exhausted" y el tipo, "insufficient_quota".
            var motivos = ((string[])["code", "type"])
                .Select(campo => error.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null)
                .Where(texto => texto is { Length: > 0 and <= 60 }).Distinct().ToList();
            if (motivos.Count > 0) return string.Join(", ", motivos);
        }
        catch (JsonException) { }
        return "sin detalle";
    }

    private static string MapearErrorHttp(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.TooManyRequests =>
            "Hay muchas consultas al asistente en este momento. Espera un minuto y vuelve a intentarlo.",
        HttpStatusCode.BadRequest =>
            "No se pudo procesar la consulta. Intenta escribirla de otra forma.",
        >= HttpStatusCode.InternalServerError =>
            "El servicio de inteligencia artificial tiene una interrupción temporal. Inténtalo de nuevo en unos minutos.",
        _ =>
            "Ocurrió un error al comunicarse con el asistente. Inténtalo de nuevo."
    };

    internal static JsonElement ParseSchema(string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        return doc.RootElement.Clone();
    }
}
