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
    /// <summary>Se llegó al máximo de texto por respuesta.</summary>
    public bool Cortada { get; init; }
}

public sealed class OpenAiClientService(
    HttpClient httpClient,
    IOptionsMonitor<OpenAiOptions> optionsMonitor,
    ILogger<OpenAiClientService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

        var apiKey = !string.IsNullOrWhiteSpace(options.ApiKey)
            ? options.ApiKey.Trim()
            : Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "Falta configurar la clave de OpenAI (OpenAI:ApiKey) en appsettings.Local.json del servidor."
            };
        }

        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? "https://api.openai.com/v1/"
            : options.BaseUrl.Trim();
        if (!baseUrl.EndsWith('/'))
            baseUrl += "/";

        if (!Uri.TryCreate(baseUrl + "chat/completions", UriKind.Absolute, out var endpoint))
        {
            return new OpenAiCompletionResult
            {
                Exito = false,
                MensajeErrorUsuario = "La URL configurada para OpenAI no es válida."
            };
        }

        var modeloSolicitado = !string.IsNullOrWhiteSpace(modelOverride)
            ? modelOverride.Trim()
            : (!string.IsNullOrWhiteSpace(options.DefaultModel) ? options.DefaultModel.Trim() : "gpt-4o-mini");

        var limiteTokens = Math.Max(maxTokens ?? 0, options.MaxTokensPerResponse > 0 ? options.MaxTokensPerResponse : 900);

        var payload = BuildRequestJson(modeloSolicitado, limiteTokens, messages, tools, eleccionHerramienta, unaHerramienta);

        // Un segundo intento cuando el fallo es pasajero: el usuario no debería tener que repetir la pregunta.
        var resultado = await IntentarAsync(endpoint, apiKey, payload, modeloSolicitado, limiteTokens, cancellationToken);
        if (!resultado.Exito && resultado.CodigoHttp is null or 408 or 429 or >= 500 && !cancellationToken.IsCancellationRequested)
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
                logger.LogWarning("OpenAI respondió con código HTTP {StatusCode}.", statusCode);
                return new OpenAiCompletionResult
                {
                    Exito = false,
                    CodigoHttp = statusCode,
                    MensajeErrorUsuario = MapearErrorHttp(response.StatusCode)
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
                MensajeErrorUsuario = "No se pudo conectar con el servicio de OpenAI. Verifica la conexión a internet del servidor."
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

    private static string MapearErrorHttp(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "La clave de OpenAI configurada en el servidor no es válida o no tiene permisos para este modelo.",
        HttpStatusCode.TooManyRequests =>
            "Se alcanzó temporalmente el límite de solicitudes o cuota de OpenAI. Intenta nuevamente en unos momentos.",
        HttpStatusCode.BadRequest =>
            "No se pudo procesar la consulta enviada al asistente de IA. Intenta reformular tu pregunta.",
        >= HttpStatusCode.InternalServerError =>
            "El servicio de OpenAI presenta una interrupción temporal. Por favor, intenta nuevamente en unos minutos.",
        _ =>
            "Ocurrió un error al comunicarse con el asistente de IA. Intenta nuevamente."
    };

    internal static JsonElement ParseSchema(string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        return doc.RootElement.Clone();
    }
}
