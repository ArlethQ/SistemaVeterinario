using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services;

public sealed class ResultadoBusquedaMapaDto
{
    public string NombreCorto { get; set; } = string.Empty;
    public string DireccionCompleta { get; set; } = string.Empty;
    public decimal Latitud { get; set; }
    public decimal Longitud { get; set; }
}

public sealed class GeocodificacionMapsService
{
    private readonly HttpClient _http;

    private static readonly Regex RegexCoordsDirectas = new(
        @"^\s*(-?\d{1,2}(?:\.\d+)?)\s*[,;\s]\s*(-?\d{1,3}(?:\.\d+)?)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex[] RegexUrlsGoogleMaps =
    [
        new(@"!3d(-?\d{1,2}\.\d+)!4d(-?\d{1,3}\.\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"@(-?\d{1,2}\.\d+),(-?\d{1,3}\.\d+)", RegexOptions.Compiled),
        new(@"[?&](?:q|query|ll)=(-?\d{1,2}\.\d+)(?:,|%2C)(-?\d{1,3}\.\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase)
    ];

    public GeocodificacionMapsService(HttpClient http)
    {
        _http = http;
    }

    public async Task<(List<ResultadoBusquedaMapaDto> Resultados, string? Aviso)> BuscarDireccionAsync(string consulta)
    {
        var q = (consulta ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(q))
            return ([], "Escribe una dirección, referencia o pega un enlace/coordenadas de Google Maps.");

        if (IntentarExtraerCoordenadas(q, out var lat, out var lng))
        {
            var dir = await ObtenerDireccionDesdeCoordenadasAsync(lat, lng);
            var coordsTexto = $"{lat.ToString("0.000000", CultureInfo.InvariantCulture)}, {lng.ToString("0.000000", CultureInfo.InvariantCulture)}";
            return ([
                new ResultadoBusquedaMapaDto
                {
                    NombreCorto = "Punto exacto (coordenadas)",
                    DireccionCompleta = !string.IsNullOrWhiteSpace(dir) ? dir : coordsTexto,
                    Latitud = lat,
                    Longitud = lng
                }
            ], null);
        }

        try
        {
            var resEc = await ConsultarNominatimAsync(q, soloEcuador: true);
            if (resEc.Count > 0)
                return (resEc, null);

            var resGlobal = await ConsultarNominatimAsync(q, soloEcuador: false);
            if (resGlobal.Count > 0)
                return (resGlobal, null);

            return ([], "No encontramos coincidencias exactas. Puedes mover el pin manualmente en el mapa, buscar en Google Maps y pegar el enlace/coordenadas aquí.");
        }
        catch (Exception)
        {
            return ([], "No se pudo consultar el servicio de mapas en este momento. Puedes fijar el punto haciendo clic directamente en el mapa o pegando coordenadas.");
        }
    }

    public async Task<string?> ObtenerDireccionDesdeCoordenadasAsync(decimal lat, decimal lng)
    {
        try
        {
            var latStr = lat.ToString("0.0000000", CultureInfo.InvariantCulture);
            var lngStr = lng.ToString("0.0000000", CultureInfo.InvariantCulture);
            var url = $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&addressdetails=1&accept-language=es&lat={latStr}&lon={lngStr}";
            using var resp = await _http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;

            await using var stream = await resp.Content.ReadAsStreamAsync();
            using var doc = await JsonDocument.ParseAsync(stream);
            var corta = FormatearDireccionCorta(doc.RootElement);
            return !string.IsNullOrWhiteSpace(corta) ? corta : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task<List<ResultadoBusquedaMapaDto>> ConsultarNominatimAsync(string q, bool soloEcuador)
    {
        var filtroPais = soloEcuador ? "&countrycodes=ec" : string.Empty;
        var url = $"https://nominatim.openstreetmap.org/search?format=jsonv2&addressdetails=1&limit=6{filtroPais}&accept-language=es&q={Uri.EscapeDataString(q)}";
        using var resp = await _http.GetAsync(url);
        if (!resp.IsSuccessStatusCode) return [];

        await using var stream = await resp.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];

        var lista = new List<ResultadoBusquedaMapaDto>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("lat", out var latEl) || !item.TryGetProperty("lon", out var lonEl))
                continue;
            if (!decimal.TryParse(latEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat))
                continue;
            if (!decimal.TryParse(lonEl.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lng))
                continue;

            var corta = FormatearDireccionCorta(item);
            var name = item.TryGetProperty("name", out var nm) ? nm.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                var idxComa = corta.IndexOf(',');
                name = idxComa > 0 ? corta[..idxComa].Trim() : corta;
            }

            lista.Add(new ResultadoBusquedaMapaDto
            {
                NombreCorto = name,
                DireccionCompleta = corta,
                Latitud = Math.Round(lat, 7),
                Longitud = Math.Round(lng, 7)
            });
        }
        return lista;
    }

    private static string FormatearDireccionCorta(JsonElement item)
    {
        if (item.TryGetProperty("address", out var addr) && addr.ValueKind == JsonValueKind.Object)
        {
            string? Obtener(params string[] claves)
            {
                foreach (var c in claves)
                {
                    if (addr.TryGetProperty(c, out var v) && v.ValueKind == JsonValueKind.String)
                    {
                        var txt = v.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(txt)) return txt;
                    }
                }
                return null;
            }

            var partes = new List<string>();
            void Agregar(string? txt)
            {
                if (string.IsNullOrWhiteSpace(txt)) return;
                if (partes.Any(p => string.Equals(p, txt, StringComparison.OrdinalIgnoreCase))) return;
                partes.Add(txt);
            }

            var calle = Obtener("road", "pedestrian", "street", "footway", "path");
            var sector = ObtenerSectorValido(addr, "neighbourhood", "residential", "suburb", "quarter", "city_district");
            var ciudad = Obtener("city", "town", "village", "municipality", "county");

            if (!string.IsNullOrWhiteSpace(calle))
                Agregar(calle);
            else
                Agregar(Obtener("amenity", "building", "shop"));

            if (!string.IsNullOrWhiteSpace(sector))
                Agregar(sector);

            if (!string.IsNullOrWhiteSpace(ciudad))
            {
                var ciudadLimpia = ciudad.StartsWith("Distrito Metropolitano de ", StringComparison.OrdinalIgnoreCase)
                    ? ciudad["Distrito Metropolitano de ".Length..].Trim()
                    : ciudad;
                Agregar(ciudadLimpia);
            }

            if (partes.Count > 0)
                return string.Join(", ", partes);
        }

        if (item.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String)
        {
            var raw = dn.GetString() ?? string.Empty;
            var segs = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => !s.Equals("Ecuador", StringComparison.OrdinalIgnoreCase)
                         && !EsEtiquetaSectorIgnorada(s)
                         && !s.All(char.IsDigit))
                .Take(3);
            var res = string.Join(", ", segs);
            if (!string.IsNullOrWhiteSpace(res)) return res;
        }

        return string.Empty;
    }

    private static string? ObtenerSectorValido(JsonElement addr, params string[] claves)
    {
        foreach (var c in claves)
        {
            if (addr.TryGetProperty(c, out var v) && v.ValueKind == JsonValueKind.String)
            {
                var txt = v.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(txt) && !EsEtiquetaSectorIgnorada(txt))
                    return txt;
            }
        }
        return null;
    }

    private static bool EsEtiquetaSectorIgnorada(string texto)
    {
        var norm = texto.Trim();
        return norm.StartsWith("Distrito Metropolitano", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Policia Nacional", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Policía Nacional", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IntentarExtraerCoordenadas(string texto, out decimal lat, out decimal lng)
    {
        lat = 0;
        lng = 0;

        var mDirecta = RegexCoordsDirectas.Match(texto);
        if (mDirecta.Success && TryParseLatLng(mDirecta.Groups[1].Value, mDirecta.Groups[2].Value, out lat, out lng))
            return true;

        foreach (var regex in RegexUrlsGoogleMaps)
        {
            var m = regex.Match(texto);
            if (m.Success && TryParseLatLng(m.Groups[1].Value, m.Groups[2].Value, out lat, out lng))
                return true;
        }

        return false;
    }

    private static bool TryParseLatLng(string latRaw, string lngRaw, out decimal lat, out decimal lng)
    {
        lat = 0;
        lng = 0;
        if (!decimal.TryParse(latRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var la)) return false;
        if (!decimal.TryParse(lngRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var lo)) return false;
        if (la < -90m || la > 90m || lo < -180m || lo > 180m) return false;
        lat = Math.Round(la, 7);
        lng = Math.Round(lo, 7);
        return true;
    }
}
