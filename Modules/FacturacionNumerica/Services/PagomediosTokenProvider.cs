using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Json;

namespace Simetric.Services;

/// <summary>Server-side, shared OAuth token cache for the Pagomedios integration account.</summary>
public sealed class PagomediosTokenProvider(
    IHttpClientFactory clients, IConfiguration configuration, ILogger<PagomediosTokenProvider> logger)
{
    public const string ClientName = "PagomediosOAuth";
    private const string TokenUrl = "https://auth.abitmedia.cloud/realms/abitmedia-suite/protocol/openid-connect/token";
    private const string ClientId = "integraciones-api-cloud";
    private readonly SemaphoreSlim gate = new(1, 1);
    private TokenSet? cached;

    private sealed record TokenSet(string Access, string? Refresh, DateTimeOffset Expires, DateTimeOffset RefreshExpires);
    private sealed record TokenReply(TokenSet? Tokens, string? Error);

    public bool HasCredentials => !string.IsNullOrWhiteSpace(configuration["Pagomedios:ClientSecret"]) || !string.IsNullOrWhiteSpace(configuration["Pagomedios:Username"]) || !string.IsNullOrWhiteSpace(configuration["Pagomedios:Password"]);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(configuration["Pagomedios:ClientSecret"]) &&
        !string.IsNullOrWhiteSpace(configuration["Pagomedios:Username"]) &&
        !string.IsNullOrWhiteSpace(configuration["Pagomedios:Password"]);

    public async Task InvalidateAsync(string rejectedToken)
    {
        await gate.WaitAsync();
        try { if (cached?.Access == rejectedToken) cached = null; }
        finally { gate.Release(); }
    }
    public async Task<string> GetAccessTokenAsync(string? rejectedToken = null, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Configure Pagomedios:ClientSecret, Username y Password en el servidor.");
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = DateTimeOffset.UtcNow;
            // Another request may already have replaced the rejected token.
            if (cached is { } current && current.Expires > now.AddSeconds(60) &&
                (rejectedToken is null || current.Access != rejectedToken))
                return current.Access;

            TokenReply reply;
            if (rejectedToken is null && cached is { Refresh: not null } previous && previous.RefreshExpires > now)
            {
                reply = await RequestAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = previous.Refresh }, cancellationToken);
                if (reply.Tokens is not null) { cached = reply.Tokens; return cached.Access; }
                if (reply.Error != "invalid_grant")
                    throw new InvalidOperationException("No se pudo renovar el token de Pagomedios.");
            }

            cached = null;
            reply = await RequestAsync(new()
            {
                ["grant_type"] = "password",
                ["username"] = configuration["Pagomedios:Username"]!,
                ["password"] = configuration["Pagomedios:Password"]!
            }, cancellationToken);
            if (reply.Tokens is null)
                throw new InvalidOperationException("No se pudo autenticar la cuenta de integración de Pagomedios.");
            cached = reply.Tokens;
            return cached.Access;
        }
        finally { gate.Release(); }
    }

    // Only log known media types and syntactically valid correlation IDs.
    // Never log response bodies, request forms, credentials, or tokens.
    private static string DiagnosticContentType(HttpResponseMessage response)
    {
        string? mediaType;
        try { mediaType = response.Content.Headers.ContentType?.MediaType; }
        catch (FormatException) { return "invalid"; }
        return mediaType?.ToLowerInvariant() switch
        {
            null => "missing",
            "application/json" => "application/json",
            "application/problem+json" => "application/problem+json",
            "text/html" => "text/html",
            "text/plain" => "text/plain",
            "application/xml" => "application/xml",
            "text/xml" => "text/xml",
            _ => "other"
        };
    }

    private static string DiagnosticCorrelation(HttpResponseMessage response)
    {
        foreach (var name in new[] { "X-Request-ID", "X-Correlation-ID", "CF-Ray" })
        {
            if (!response.Headers.TryGetValues(name, out var values)) continue;
            foreach (var value in values)
            {
                bool guid = value.Length == 36 && Guid.TryParseExact(value, "D", out _);
                bool hex = (value.Length is 16 or 32 or 64) && value.All(Uri.IsHexDigit);
                bool ray = name == "CF-Ray" && value.Length == 20 &&
                    value[..16].All(Uri.IsHexDigit) && value[16] == '-' &&
                    value[17..].All(c => c is >= 'A' and <= 'Z');
                if (guid || hex || ray) return name + ":" + value;
            }
        }
        return "unavailable";
    }

    private async Task<TokenReply> RequestAsync(Dictionary<string, string> fields, CancellationToken cancellationToken)
    {
        fields["client_id"] = ClientId;
        fields["client_secret"] = configuration["Pagomedios:ClientSecret"]!;
        using var client = clients.CreateClient(ClientName);
        using var body = new FormUrlEncodedContent(fields);
        var started = DateTimeOffset.UtcNow;
        using var response = await client.PostAsync(TokenUrl, body, cancellationToken);
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        JsonDocument document;
        try { document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken); }
        catch (JsonException)
        {
            logger.LogWarning("Pagomedios OAuth returned non-JSON HTTP {Status}; content type {ContentType}; correlation {Correlation}.", (int)response.StatusCode, DiagnosticContentType(response), DiagnosticCorrelation(response));
            return new(null, "invalid_response");
        }
        using (document)
        {
            var root = document.RootElement;
            string? ReadString(string key) => root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
            int ReadSeconds(string key) => root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty(key, out var p) && p.TryGetInt32(out var seconds) ? seconds : 0;
            if (!response.IsSuccessStatusCode)
            {
                var error = ReadString("error");
                // Do not log response bodies, credentials or tokens.
                logger.LogWarning("Pagomedios OAuth failed with HTTP {Status}; content type {ContentType}; correlation {Correlation}.", (int)response.StatusCode, DiagnosticContentType(response), DiagnosticCorrelation(response));
                return new(null, error);
            }
            var access = ReadString("access_token");
            var expires = ReadSeconds("expires_in");
            if (string.IsNullOrWhiteSpace(access) || expires <= 0) return new(null, "invalid_response");
            return new(new TokenSet(access, ReadString("refresh_token"), started.AddSeconds(expires),
                started.AddSeconds(Math.Max(0, ReadSeconds("refresh_expires_in")))), null);
        }
    }
}
