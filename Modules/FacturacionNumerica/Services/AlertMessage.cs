using System.Text.RegularExpressions;

namespace Simetric.Services;

public static partial class AlertMessage
{
    public const string UnexpectedError = "No se pudo completar la operación. Inténtalo de nuevo.";

    public static string? ForDisplay(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return message;

        var text = InternalReference().Replace(message, "").Trim();
        var details = TechnicalDetails().Match(text);
        if (details.Success)
        {
            var prefix = text[..details.Index].TrimEnd();
            var separator = prefix.IndexOfAny([':', '\n']);
            if (separator >= 0)
                prefix = prefix[..separator].Trim();

            return IsOperationMessage().IsMatch(prefix) ? prefix.TrimEnd('.', ' ', '(', '-', '—') + "." : UnexpectedError;
        }

        if (text == message.Trim())
            return message;

        text = text.TrimEnd(':', '-', '—', ' ', '.', ';');
        return text.Any(char.IsLetter) ? text + (text.EndsWith('?') || text.EndsWith('!') ? "" : ".") : UnexpectedError;
    }

    public static string ForException(Exception exception, string fallback = UnexpectedError)
    {
        if (exception is not InvalidOperationException)
            return fallback;

        var message = ForDisplay(exception.Message);
        return string.IsNullOrWhiteSpace(message) || message == UnexpectedError ? fallback : message;
    }

    [GeneratedRegex(@"\s*(?:\(\s*)?(?:(?:c[oó]digo\s+)?HTTP\s+[1-5]\d{2}\b|(?:c[oó]digo\s+)?0x[\da-f]{4,}\b|(?:c[oó]digo\s+(?:interno|t[eé]cnico|de error|criptogr[aá]fico)|(?:request|trace|correlation|clientconnection)\s*id)\s*[:=#]?\s*(?:[\w-]*\d[\w.-]*|[a-z][a-z0-9]*(?:[-_][a-z0-9]+)+)|(?:idEmpresa|idSucursal)\s*[:=#]\s*\d+)(?:\s*\))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InternalReference();

    [GeneratedRegex(@"\b(?:Invalid (?:column|object) name|Cannot (?:insert|read propert\w*)|Could not find stored procedure|Violation of (?:PRIMARY|UNIQUE|FOREIGN)|String or binary data would be truncated|Object reference not set|Sequence contains|Response status code does not indicate success|SQL\s*Server|SqlException|JSException|NullReferenceException|InvalidOperationException|Supplied value is not a typed array or blob|Error al establecer una conexi[oó]n con SQL|(?:dbo|sys)\.[\w]+|vt_[\w]+|stack\s*trace|HResult|ERR_[\w]+)\b|\b\w+Exception:|\n\s*at\s+[\w.]+\(|(?:^|\s)[a-z]:\\[^\r\n]+|(?:^|\n)\s*\{\s*""(?:error|errors|status|title|traceId|detail)""\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TechnicalDetails();

    [GeneratedRegex(@"^(?:no se (?:pudo|pudieron|puede|pueden)|no (?:fue|es) posible|error al|aviso al|ocurri[oó] un error)\s+\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IsOperationMessage();
}
