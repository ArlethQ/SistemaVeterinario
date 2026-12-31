using System.Globalization;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Una fila de dbo.vt_dosis_medicamento (scripts/sql/012-dosis-medicamentos.sql).</summary>
public sealed class DosisMedicamento
{
    public string Codigo { get; set; } = string.Empty;
    /// <summary>Null: vale para todas las empresas.</summary>
    public int? IdEmpresa { get; set; }
    public string Farmaco { get; set; } = string.Empty;
    public string Sinonimos { get; set; } = string.Empty;
    /// <summary>CAN o FEL.</summary>
    public string Especie { get; set; } = string.Empty;
    public string Indicacion { get; set; } = string.Empty;
    public decimal DosisMin { get; set; }
    public decimal DosisMax { get; set; }
    public string Unidad { get; set; } = string.Empty;
    public string Via { get; set; } = string.Empty;
    public string Frecuencia { get; set; } = string.Empty;
    public string Nota { get; set; } = string.Empty;
    public decimal? PesoDesde { get; set; }
    public decimal? PesoHasta { get; set; }
    /// <summary>Completa, con página o registro: "Libro Plumb 2010, pág. 66".</summary>
    public string Fuente { get; set; } = string.Empty;
    /// <summary>La que se dice si la preguntan: "Libro Plumb 2010", "Ficha oficial".</summary>
    public string FuenteGeneral => Fuente.Split([':', ','])[0];
    /// <summary>Un cuidado o en qué difiere de otra fuente. Se muestra con la dosis.</summary>
    public string Aviso { get; set; } = string.Empty;
    /// <summary>Quién la revisó, o vacío si nadie la ha revisado una por una.</summary>
    public string RevisadoPor { get; set; } = string.Empty;

    /// <summary>"libro" o "ficha oficial".</summary>
    public string TipoFuente => Fuente.StartsWith("Ficha", StringComparison.Ordinal) ? "ficha oficial" : "libro";

    internal DosisMedicamento Copiar() => (DosisMedicamento)MemberwiseClone();

    private static readonly HashSet<string> Nexos = ["de", "del", "y", "o", "al", "la", "el", "con"];
    private List<List<string>>? _nombres;

    /// <summary>Su nombre y los comerciales, cada uno en palabras. Se calcula una vez: cada respuesta los compara con todas sus frases.</summary>
    internal List<List<string>> Nombres => _nombres ??= Sinonimos.Split(',').Prepend(Farmaco).Select(EnPalabras).Where(n => n.Count > 0).ToList();

    internal static List<string> EnPalabras(string nombre) => AsistenteIaToolsService.PalabrasNombre(nombre).Where(p => !Nexos.Contains(p)).ToList();
}

/// <param name="Pauta">La dosis ya escrita, con lo que toca para ese animal, la vía y cada cuánto.</param>
public sealed record DosisConsultada(DosisMedicamento Dosis, string Pauta)
{
    /// <summary>Lo que hay delante no coincide en todas las fuentes: se dice de cuál es esta.</summary>
    public bool FuentesDistintas { get; init; }

    public string ParaQue => FuentesDistintas ? $"{Dosis.Indicacion} ({Dosis.TipoFuente})" : Dosis.Indicacion;

    public string Texto => Dosis.Nota.Length == 0 ? Pauta : $"{Pauta} {char.ToUpper(Dosis.Nota[0], CultureInfo.InvariantCulture)}{Dosis.Nota[1..].TrimEnd('.')}.";
}

/// <summary>Lo que trae el producto que tiene delante: "1,5 mg/ml" o "tabletas de 50 mg".</summary>
public sealed record PresentacionFarmaco(decimal Cantidad, string Unidad, bool EsLiquida);

/// <summary>
/// Dosis tomadas de Plumb 2010, de Botana y de fichas oficiales; siempre se muestran con su fuente y su aviso. Las cuentas para el peso las hace el código: la IA llegó a dar la mitad de la dosis de
/// meloxicam con total seguridad.
/// </summary>
public sealed partial class DosisMedicamentosService(ISqlDataService sql)
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(5);
    private static volatile Tuple<DateTime, List<DosisMedicamento>>? _leidas;

    /// <summary>Todas menos las rechazadas, primero las de fichas oficiales. Vacía si no se ha ejecutado el script 012.</summary>
    public async Task<List<DosisMedicamento>> ObtenerAsync(int idEmpresa)
    {
        var leidas = _leidas;
        if (leidas is null || DateTime.UtcNow - leidas.Item1 > Vigencia)
        {
            var filas = await sql.QueryAsync<DosisMedicamento>("""
                IF OBJECT_ID('dbo.vt_dosis_medicamento', 'U') IS NOT NULL
                    SELECT Codigo, idEmpresa AS IdEmpresa, Farmaco, ISNULL(Sinonimos, '') AS Sinonimos, Especie, Indicacion, DosisMin, DosisMax, Unidad,
                           ISNULL(Via, '') AS Via, ISNULL(Frecuencia, '') AS Frecuencia, ISNULL(Nota, '') AS Nota, PesoDesde, PesoHasta, Fuente,
                           ISNULL(ObservacionRevision, '') AS Aviso, CASE WHEN Estado = 'APROBADA' THEN ISNULL(RevisadoPor, '') ELSE '' END AS RevisadoPor
                    FROM dbo.vt_dosis_medicamento
                    WHERE Estado <> 'RECHAZADA'
                    ORDER BY CASE FuenteTipo WHEN 'O' THEN 0 ELSE 1 END, IdDosis;
                """);
            _leidas = leidas = new(DateTime.UtcNow, filas.ToList());
        }
        return leidas.Item2.Where(d => d.IdEmpresa is null || d.IdEmpresa == idEmpresa).ToList();
    }

    // ---------- De qué medicamento, especie, peso y producto se habla ----------

    /// <summary>"Meloxican" es meloxicam; en palabras cortas no se admite ningún cambio.</summary>
    private static bool MismaPalabra(string a, string b)
    {
        const int minimo = 7;
        if (a == b) return true;
        if (Math.Min(a.Length, b.Length) < minimo || a[..3] != b[..3] || Math.Abs(a.Length - b.Length) > 1) return false;
        if (a.Length > b.Length) (a, b) = (b, a);
        int i = 0;
        while (i < a.Length && a[i] == b[i]) i++;
        return a.AsSpan(a.Length == b.Length ? i + 1 : i).SequenceEqual(b.AsSpan(i + 1));
    }

    /// <summary>Medicamentos de la tabla que nombra un texto y con qué palabras. "Amoxicilina con clavulánico" es el combinado, no la amoxicilina sola.</summary>
    public static List<(string Farmaco, HashSet<string> Palabras)> Nombrados(string texto, IEnumerable<DosisMedicamento> dosis)
    {
        var dichas = AsistenteIaToolsService.PalabrasNombre(texto);
        var hallados = new List<(string Farmaco, HashSet<string> Palabras)>();
        foreach (var d in dosis.DistinctBy(d => d.Farmaco))
        {
            var palabras = d.Nombres
                // Las marcas, exactas: "contenía" no es Convenia ni "simpática" es Simparica.
                .Select((propias, i) => propias.Select(p => dichas.Find(x => i == 0 ? MismaPalabra(p, x) : p == x)).ToList())
                .Where(v => v.TrueForAll(p => p is not null)).SelectMany(v => v).Select(p => p!).ToHashSet();
            if (palabras.Count > 0) hallados.Add((d.Farmaco, palabras));
        }
        return hallados.Where(h => !hallados.Any(o => h.Palabras.IsProperSubsetOf(o.Palabras))).ToList();
    }

    /// <summary>"Rimadyl" → "Rimadyl Carprofeno": por la marca no se sabe de qué clase es.</summary>
    public static string ConGenericos(string texto, IEnumerable<DosisMedicamento> dosis) =>
        string.Join(' ', Nombrados(texto, dosis).Select(n => n.Farmaco).Prepend(texto));

    /// <summary>Los que tienen esa palabra en su nombre: "insulina" no dice cuál, y "metamizol" solo está combinado.</summary>
    public static List<string> Parecidos(string nombre, IEnumerable<DosisMedicamento> dosis)
    {
        const int minimo = 5;
        var pedidas = DosisMedicamento.EnPalabras(nombre).Where(p => p.Length >= minimo).ToList();
        return pedidas.Count == 0 ? [] : dosis.DistinctBy(d => d.Farmaco)
            .Where(d => d.Nombres.Exists(propias => pedidas.TrueForAll(p => propias.Exists(x => MismaPalabra(p, x)))))
            .Select(d => d.Farmaco).ToList();
    }

    [GeneratedRegex(@"\b(?:perr(?:[oa]s?|it[oa]s?)|cachorr(?:[oa]s?|it[oa]s?)|canin[oa]s?|canes)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPerro();

    [GeneratedRegex(@"\b(?:gat(?:[oa]s?|it[oa]s?)|felin[oa]s?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexGato();

    public static bool NombraEspecie(string? texto, string especie) =>
        (especie == "FEL" ? RegexGato() : RegexPerro()).IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(texto));

    /// <summary>CAN, FEL o null si no nombra a ninguno o nombra a los dos.</summary>
    public static string? LeerEspecie(string? texto) =>
        (NombraEspecie(texto, "CAN"), NombraEspecie(texto, "FEL")) switch { (true, false) => "CAN", (false, true) => "FEL", _ => null };

    public static string NombreEspecie(string especie, bool plural = false) => (especie == "FEL" ? "gato" : "perro") + (plural ? "s" : string.Empty);

    // "10 kg", "20 libras" o "pesa 4,5". Ni "5 mg/kg" ni "de 10 a 15 kg" dicen el peso.
    [GeneratedRegex(@"(?<![\d.,/]|\d\s*(?:a|o|y|-|–)\s*)(?<n>\d{1,3}(?:[.,]\d{1,3})?)\s*(?:(?<kg>kgs?|kilos?|kilogramos?)|(?<lb>lbs?|libras?))\b|\bpes[ao]\s+(?:de\s+)?(?<n>\d{1,3}(?:[.,]\d{1,3})?)(?![.,]?\d|\s*\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPeso();

    /// <summary>Kilos que dice el texto. Con más de un peso no se sabe cuál es.</summary>
    public static List<decimal> LeerPesos(string texto)
    {
        const decimal kilosPorLibra = 0.45359m;
        return RegexPeso().Matches(texto)
            .Select(m => Math.Round(LeerDecimales(m.Groups["n"].Value) * (m.Groups["lb"].Success ? kilosPorLibra : 1m), 2)).Distinct().ToList();
    }

    /// <param name="especie">FEL: un gato no llega a 15 kg.</param>
    public static bool EsPesoPosible(decimal kilos, string? especie = null) => kilos > 0m && kilos <= (especie == "FEL" ? 15m : 120m);

    [GeneratedRegex(@"(?<![\d.,/+])(?<n>\d+(?:[.,]\d+)?)\s*(?<u>mg|mcg|µg|μg|ug|g|ui)\s*(?:/|por)\s*(?<v>\d+(?:[.,]\d+)?)?\s*(?:ml|cc)\b|\bal\s+(?<pc>\d+(?:[.,]\d+)?)\s*%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexLiquido();

    [GeneratedRegex(@"\b(?:tab(?:leta)?s?|comprimidos?|c[aá]psulas?|pastillas?|grageas?)\s+(?:(?:de|con)\s+)?(?<n>\d+(?:[.,]\d+)?)\s*(?<u>mg|mcg|µg|μg|ug|g)\b(?!\s*/)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexTableta();

    public static PresentacionFarmaco? LeerPresentacion(string texto)
    {
        if (RegexLiquido().Match(texto) is { Success: true } l)
        {
            if (l.Groups["pc"].Success) return Valida(new(LeerNumero(l.Groups["pc"].Value) * 10m, "mg", true));
            decimal volumen = l.Groups["v"].Success ? LeerNumero(l.Groups["v"].Value) : 1m;
            return volumen <= 0m ? null : Valida(EnMiligramos(LeerNumero(l.Groups["n"].Value) / volumen, l.Groups["u"].Value, true));
        }
        return RegexTableta().Match(texto) is { Success: true } t ? Valida(EnMiligramos(LeerNumero(t.Groups["n"].Value), t.Groups["u"].Value, false)) : null;

        static PresentacionFarmaco? Valida(PresentacionFarmaco p) => p.Cantidad > 0m ? p : null;
        static PresentacionFarmaco EnMiligramos(decimal n, string unidad, bool liquida) =>
            NormalizarUnidad(unidad) is var u && u == "UI" ? new(n, "UI", liquida) : new(n * Miligramos(u), "mg", liquida);
    }

    /// <summary>El texto sin el peso ni la presentación, para ver qué más dice.</summary>
    public static string SinPesoNiPresentacion(string texto) =>
        RegexPeso().Replace(RegexTableta().Replace(RegexLiquido().Replace(texto, " "), " "), " ");

    // ---------- Cuentas ----------

    /// <summary>"0,5" y "0.5".</summary>
    internal static decimal LeerDecimales(string n) => decimal.Parse(n.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    /// <summary>Igual, pero "80.000" son ochenta mil. En un peso no: "4.350 kg" es lo que marca la balanza.</summary>
    internal static decimal LeerNumero(string n) => EnMiles(n) ? LeerDecimales(n) * 1000m : LeerDecimales(n);

    /// <summary>"1.500" puede ser mil quinientos; "0.125", no.</summary>
    internal static bool EnMiles(string n) => RegexMiles().IsMatch(n);

    [GeneratedRegex(@"^[1-9]\d{0,2}[.,]\d{3}$")]
    private static partial Regex RegexMiles();

    /// <summary>Sin separador de miles: en una dosis, "1.500" se puede leer de dos formas.</summary>
    internal static string EscribirNumero(decimal n) => n.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', ',');

    internal static string NormalizarUnidad(string unidad) => unidad.ToLowerInvariant() switch
    {
        "mcg" or "ug" or "µg" or "μg" => "µg",
        "ui" => "UI",
        var u => u
    };

    private static decimal Miligramos(string unidad) => unidad switch { "g" => 1000m, "µg" => 0.001m, _ => 1m };

    [GeneratedRegex(@"^(?<base>mg|µg|g|UI|ml|mEq)/(?<por>kg|perro|gato)(?:/(?<cada>día|h|min))?$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexUnidad();

    [GeneratedRegex(@"\b(?:m[aá]ximo|no pasar de)\s+(?<n>\d+(?:[.,]\d+)?)\s*(?<u>mg|µg|UI|g|ml)\b(?!\s*/)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexTope();

    [GeneratedRegex(@"^dividido en (?<n>\d) tomas$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexTomas();

    [GeneratedRegex(@"\bo dividido en (?:2|dos)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexDosTomasOpcional();

    /// <summary>"0,1 a 0,2 mg/kg", "250 mg por gato".</summary>
    internal static string Dosis(DosisMedicamento d) =>
        $"{Rango(d.DosisMin, d.DosisMax)} {d.Unidad.Replace("/perro", " por perro").Replace("/gato", " por gato")}";

    private static string Rango(decimal min, decimal max) => min == max ? EscribirNumero(min) : $"{EscribirNumero(min)} a {EscribirNumero(max)}";

    private static string Cantidad(decimal min, decimal max, string unidad)
    {
        // El redondeo cambia la cantidad un 0,5 % como mucho.
        static decimal Redondear(decimal v) => Math.Round(v, v >= 100m ? 0 : v >= 10m ? 1 : v >= 1m ? 2 : v >= 0.1m ? 3 : 4, MidpointRounding.AwayFromZero);
        if (unidad == "µg" && max >= 1000m) (min, max, unidad) = (min / 1000m, max / 1000m, "mg");
        return $"{Rango(Redondear(min), Redondear(max))} {unidad}";
    }

    private static string? EnProducto(decimal min, decimal max, string unidad, PresentacionFarmaco? p)
    {
        static decimal Redondear(decimal v) => Math.Round(v, v >= 10m ? 1 : v >= 0.1m ? 2 : 3, MidpointRounding.AwayFromZero);
        if (p is null || unidad is "ml" or "mEq" || (unidad == "UI") != (p.Unidad == "UI")) return null;
        decimal factor = Miligramos(unidad) / p.Cantidad;
        var (desde, hasta) = (Redondear(min * factor), Redondear(max * factor));
        return desde <= 0m ? null : $"{Rango(desde, hasta)} {(p.EsLiquida ? "ml" : hasta == 1m ? "tableta" : "tabletas")}";
    }

    /// <summary>
    /// La cantidad para el animal: "15 mg (0,3 ml)", "40 mg al día en total: 20 mg en cada toma". Null si falta el peso o si la unidad
    /// no se puede calcular con él (µg/m²).
    /// </summary>
    internal static string? ParaElAnimal(DosisMedicamento d, decimal? peso, PresentacionFarmaco? presentacion)
    {
        if (RegexUnidad().Match(d.Unidad) is not { Success: true } u) return null;
        bool porKilo = u.Groups["por"].Value == "kg";
        if (porKilo && peso is not > 0m) return null;
        var unidad = u.Groups["base"].Value;
        var (min, max) = porKilo ? (d.DosisMin * peso!.Value, d.DosisMax * peso.Value) : (d.DosisMin, d.DosisMax);
        bool conTope = false;
        if (RegexTope().Match(d.Nota) is { Success: true } t && t.Groups["u"].Value == unidad && LeerNumero(t.Groups["n"].Value) is var tope && max > tope)
            (min, max, conTope) = (Math.Min(min, tope), tope, true);

        string Con(decimal a, decimal b, string cada = "") =>
            Cantidad(a, b, unidad) + cada + (EnProducto(a, b, unidad, presentacion) is { } producto ? $" ({producto})" : string.Empty);
        string? texto = u.Groups["cada"].Value switch
        {
            "h" => Con(min, max, " por hora"),
            "min" => Con(min, max, " por minuto"),
            "día" when RegexTomas().Match(d.Frecuencia) is { Success: true } n && int.Parse(n.Groups["n"].Value, CultureInfo.InvariantCulture) is > 1 and var tomas =>
                $"{Cantidad(min, max, unidad)} al día en total: {Con(min / tomas, max / tomas)} en cada toma",
            "día" when RegexDosTomasOpcional().IsMatch(d.Frecuencia) => $"{Con(min, max, " al día en total")}, o {Con(min / 2m, max / 2m)} por toma si se divide en 2",
            "día" => Con(min, max, " al día en total"),
            // "250 mg por gato" ya es la cantidad: solo se añade a cuánto equivale en el producto.
            _ => porKilo ? Con(min, max) : EnProducto(min, max, unidad, presentacion)
        };
        return conTope && texto is not null ? $"{texto}, que es el máximo" : texto;
    }

    /// <summary>Las registradas de un medicamento para ese animal o, si no hay, por qué.</summary>
    /// <param name="especie">CAN, FEL o null si no se sabe.</param>
    public static (List<DosisMedicamento> Dosis, string? Aviso) Buscar(string farmaco, string? especie, decimal? peso, List<DosisMedicamento> dosis)
    {
        var registradas = dosis.Where(d => d.Farmaco == farmaco).ToList();
        var suyas = especie is null ? registradas : registradas.Where(d => d.Especie == especie).ToList();
        if (suyas.Count == 0)
        {
            var para = especie is null ? string.Empty : $" para {NombreEspecie(especie, plural: true)}";
            return ([], $"No hay una dosis registrada de {farmaco}{para}."
                + (registradas.Count > 0 ? $" La que hay es para {NombreEspecie(registradas[0].Especie, plural: true)} y no vale{para}." : string.Empty));
        }
        var paraElPeso = ParaEsePeso(suyas, peso);
        return paraElPeso.Count > 0 ? (paraElPeso, null)
            : ([], $"Con {EscribirNumero(peso!.Value)} kg no hay una dosis registrada de {farmaco}: la que hay es para animales {string.Join("; ", suyas.Select(Pesos).Distinct())}.");
    }

    [GeneratedRegex(@"\b(?:sin|no)\s+\p{L}+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNegado();

    /// <summary>Las que son para eso: "alergia", "infección urinaria". "Inducción sin premedicación" no es para "con premedicación".</summary>
    public static List<DosisMedicamento> ParaEseUso(List<string> uso, IEnumerable<DosisMedicamento> dosis)
    {
        static string Raiz(string p) => p.Length > 5 && p.EndsWith("es", StringComparison.Ordinal) ? p[..^2] : p.TrimEnd('s');
        return dosis.Where(d => AsistenteIaToolsService.PalabrasNombre(RegexNegado().Replace(d.Indicacion, " ")) is var suyas
            && uso.TrueForAll(p => suyas.Exists(s => Raiz(s) == Raiz(p) || MismaPalabra(s, p)))).ToList();
    }

    /// <summary>Las que valen para ese peso. En el límite entre dos tramos se usa el de abajo.</summary>
    private static List<DosisMedicamento> ParaEsePeso(List<DosisMedicamento> dosis, decimal? peso) => peso is not { } kilos ? dosis
        : dosis.Where(d => kilos >= (d.PesoDesde ?? 0m) && kilos <= (d.PesoHasta ?? decimal.MaxValue)
            && !(d.PesoDesde == kilos && dosis.Exists(o => o.PesoHasta == kilos && o.Farmaco == d.Farmaco && o.Especie == d.Especie && o.Indicacion == d.Indicacion))).ToList();

    /// <summary>"de 4 a 10 kg", "de más de 3 kg"; vacío si vale para cualquier peso.</summary>
    private static string Pesos(DosisMedicamento d) => (d.PesoDesde, d.PesoHasta) switch
    {
        ( > 0m, { } hasta) => $"de {EscribirNumero(d.PesoDesde!.Value)} a {EscribirNumero(hasta)} kg",
        (_, { } hasta) => $"de hasta {EscribirNumero(hasta)} kg",
        ( > 0m, null) => $"de {EscribirNumero(d.PesoDesde!.Value)} kg o más",
        _ => string.Empty
    };

    [GeneratedRegex(@"\b(?:ficha oficial|el libro|esta ficha)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexComparaConOtra();

    [GeneratedRegex(@"(?<a>\d+(?:[.,]\d+)?)(?:(?<y>\s+a\s+)(?<b>\d+(?:[.,]\d+)?))?\s*(?<u>mg|µg)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexMasa();

    /// <summary>
    /// Las dosis ya escritas. Si la ficha oficial y el libro no coinciden, cada una dice de cuál es y las dos van en la unidad
    /// de la oficial: con una en µg y otra en mg no se notaba que una era el doble.
    /// </summary>
    public static List<DosisConsultada> Escribir(IEnumerable<DosisMedicamento> dosis, decimal? peso, PresentacionFarmaco? presentacion)
    {
        var todas = dosis.ToList();
        var resultado = new List<DosisConsultada>();
        foreach (var d in todas)
        {
            var grupo = todas.Where(x => x.Farmaco == d.Farmaco && x.Especie == d.Especie).ToList();
            bool distintas = grupo.Select(x => x.TipoFuente).Distinct().Count() > 1 && grupo.Exists(x => RegexComparaConOtra().IsMatch(x.Aviso));
            var unidades = grupo.Where(x => x.TipoFuente == "ficha oficial").Select(x => x.Unidad.Split('/')[0]).Distinct().ToList();
            var escrita = distintas && unidades.Count == 1 ? EnUnidad(d, unidades[0]) : d;
            resultado.Add(new DosisConsultada(escrita, Describir(escrita, peso, presentacion)) { FuentesDistintas = distintas });
        }
        return resultado;
    }

    private static DosisMedicamento EnUnidad(DosisMedicamento d, string unidad)
    {
        var suya = d.Unidad.Split('/')[0];
        if (suya == unidad || suya is not ("mg" or "µg") || unidad is not ("mg" or "µg")) return d;
        decimal factor = Miligramos(suya) / Miligramos(unidad);
        var copia = d.Copiar();
        (copia.DosisMin, copia.DosisMax, copia.Unidad) = (d.DosisMin * factor, d.DosisMax * factor, unidad + d.Unidad[suya.Length..]);
        copia.Nota = RegexMasa().Replace(d.Nota, m => m.Groups["u"].Value != suya ? m.Value
            : EscribirNumero(LeerNumero(m.Groups["a"].Value) * factor) + (m.Groups["b"].Success ? m.Groups["y"].Value + EscribirNumero(LeerNumero(m.Groups["b"].Value) * factor) : string.Empty) + " " + unidad);
        return copia;
    }

    /// <summary>"0,1 mg/kg = **1 mg (0,67 ml)**, oral, cada 24 h."</summary>
    public static string Describir(DosisMedicamento d, decimal? peso, PresentacionFarmaco? presentacion)
    {
        var partes = new List<string> { Dosis(d) + (ParaElAnimal(d, peso, presentacion) is { } cantidad ? $" = **{cantidad}**" : string.Empty) };
        if (d.Via.Length > 0) partes.Add(d.Via);
        if (d.Frecuencia.Length > 0) partes.Add(d.Frecuencia);
        if (peso is null && Pesos(d) is { Length: > 0 } pesos) partes.Add($"en animales {pesos}");
        return string.Join(", ", partes).TrimEnd('.') + ".";
    }
}
