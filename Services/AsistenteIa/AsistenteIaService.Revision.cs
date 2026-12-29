using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Lo que el servidor comprueba y corrige en una respuesta de la IA antes de mostrarla.</summary>
public sealed partial class AsistenteIaService
{
    private const string BajoSupervision = @"bajo\s+(?:la\s+)?(?:estricta\s+)?(?:supervisi[oó]n|vigilancia|indicaci[oó]n|prescripci[oó]n)\s+(?:de\s+un[ao]?\s+|del\s+)?(?:(?:m[eé]dic[oa]|profesional)\s+)?veterinari[oa]s?\b";

    // También la "y" que sigue ("se administre bajo supervisión veterinaria y solo si…"), salvo que ya se quite la de antes.
    [GeneratedRegex(@",?\s*(?<y>(?:y|pero)\s+)?(?:(?:siempre|preferiblemente|solo|s[oó]lo|[uú]nicamente|exclusivamente)\s+)?" + BajoSupervision
        + @"(?(y)|(?:\s+y\b(?=\s+(?:solo|s[oó]lo|siempre|nunca|con|sin|en|por|durante|hasta)\b))?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSupervision();

    /// <summary>"Debe administrarse bajo supervisión veterinaria.": la frase no dice nada más y se quita entera.</summary>
    [GeneratedRegex(@"(?<=^|[.!?:]\s+|\n)[^.!?,\n]*\b(?:deb(?:e|en|er[ií]an?)|conviene|hay\s+que|es\s+(?:importante|crucial|fundamental|esencial|necesario|recomendable|preferible)|aseg[uú]rate\s+de)\s+(?:que\s+)?(?:(?:se|sea|ser)\s+)?\w+(?:\s+(?:siempre|solo|s[oó]lo|[uú]nicamente))?\s+"
        + BajoSupervision + @"[ \t]*(?:[.!?][ \t]*|$|(?=\n))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSoloSupervision();

    [GeneratedRegex(@"^[ \t]*(?:[-*•]|\d+[.)])[ \t]*(?:\r?\n|\z)|\n(?=\n\n)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RegexVinetaVacia();

    [GeneratedRegex(@"(?<=^|[.!?:]\s+|\n)[^.!?\n]*\b(?:consult(?:a|e|ar|arlo|es)|acud(?:e|a|ir)|contact(?:a|e|ar)|pregunt(?:a|e|ar)(?:le)?|(?:evaluad|valorad|supervisad)[oa])\s+(?:siempre\s+)?(?:al?|con|por)\s+(?:(?:un|una|tu|su|el|la)\s+)?(?:(?:m[eé]dic[oa]|profesional)\s+)?veterinari[oa]\b(?!\s+(?:especiali|oftalm|cardi|derma|neur|onc|ort|anest|intern|exot))[^.!?\n]*[.!?]?[ \t]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDerivacion();

    /// <summary>"El calendario recomendado por el veterinario". Con nombre propio ("indicado por el veterinario Pérez") sí informa.</summary>
    [GeneratedRegex(@"\s+(?:recomendad|indicad|establecid|sugerid)[oa]s?\s+por\s+(?:el|la|un|una|su|tu)\s+(?:m[eé]dic[oa]\s+)?veterinari[oa]\b(?!\s+(?-i:[A-ZÁÉÍÓÚÑ]))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexIndicadoPor();

    /// <summary>
    /// Quien pregunta ES el veterinario: "consulta con un veterinario" o "bajo supervisión veterinaria" sobra, y la IA lo añadía
    /// aunque se le prohíbe. En un borrador para el tutor sí tiene sentido y no se toca.
    /// </summary>
    private static string QuitarDerivaciones(string texto)
    {
        if (texto.Contains("BORRADOR", StringComparison.Ordinal)) return texto;
        var limpio = RegexSupervision().Replace(RegexSoloSupervision().Replace(RegexDerivacion().Replace(RegexIndicadoPor().Replace(texto, string.Empty),
            string.Empty), string.Empty), string.Empty);
        if (limpio.Length == texto.Length) return texto;
        limpio = RegexVinetaVacia().Replace(limpio, string.Empty).Trim();
        return limpio.Length > 0 ? limpio : texto;
    }

    /// <summary>Signos y enfermedades que cambian un tratamiento, con las raíces con que pueden constar.</summary>
    private static readonly (string Nombre, string[] Raices)[] SignosClinicos =
    [
        ("vómito", ["vomit", "emesis"]),
        ("diarrea", ["diarre"]),
        ("deshidratación", ["deshidrat"]),
        ("enfermedad renal", ["renal", "rinon", "nefr"]),
        ("enfermedad hepática", ["hepat", "higado"]),
        ("úlcera", ["ulcer"]),
        ("problemas gastrointestinales", ["gastrit", "gastroenter", "gastrointestin"]),
        ("gestación", ["gesta", "prena", "prenez"]),
        ("convulsiones", ["convuls", "epilep"]),
        ("enfermedad cardíaca", ["cardiac", "cardiop", "corazon", "soplo"]),
        ("fiebre", ["fiebre", "febril", "hiperterm"]),
        ("sangrado", ["sangrad", "sangrand", "hemorrag"]),
        ("diabetes", ["diabet"])
    ];

    [GeneratedRegex(@"(?<antes>(?:\w+\s+){0,3})\b(?:presenta|presento|tiene|tuvo|padece|padecio|sufre|registra|muestra|ha\s+(?:tenido|presentado)|antecedentes?\s+de|histori(?:a|al)\s+de|debido\s+a\s+(?:su|sus|la|el))\s+(?<que>(?:(?!,\s*(?:lo|por|asi|pero|que|aunque|ya)\b)[^.;:]){0,90})", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAtribuye();

    [GeneratedRegex(@"\b(?:si|no|sin|cuando|nunca|ni|riesgo|efectos?|toxicidad|contraindicad[oa]|contraindicacion(?:es)?|puede|pueden|posibles?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoAfirma();

    // 0 % es que no está deshidratado.
    [GeneratedRegex(@"""deshidratacionPorcentaje"":\s*0(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSinDeshidratacion();

    /// <summary>
    /// Signos que la respuesta le atribuye al paciente y no están en lo que dijo el usuario ni en los datos consultados. Para no dar un
    /// antiinflamatorio llegó a decir que la paciente tenía "antecedentes de vómito y deshidratación", sin que constara nada.
    /// </summary>
    private static List<string> SignosInventados(string texto, string consta)
    {
        var conocido = AsistenteIaKnowledgeCatalog.Normalizar(RegexSinDeshidratacion().Replace(consta, string.Empty));
        var atribuido = texto.Split(['.', '!', '?', '\n']).SelectMany(frase => RegexAtribuye().Matches(AsistenteIaKnowledgeCatalog.Normalizar(frase)))
            .Where(m => !RegexNoAfirma().IsMatch(m.Groups["antes"].Value)).Select(m => m.Groups["que"].Value).ToList();
        bool SeAtribuye(string raiz) => atribuido.Any(que => que.IndexOf(raiz, StringComparison.Ordinal) is >= 0 and var i && !RegexNoAfirma().IsMatch(que[..i]));
        return SignosClinicos.Where(s => s.Raices.Any(SeAtribuye) && !s.Raices.Any(r => conocido.Contains(r, StringComparison.Ordinal))).Select(s => s.Nombre).ToList();
    }

    [GeneratedRegex(@"\$\s?(?<n>\d[\d.,]*)|(?<n>\d[\d.,]*)\s*(?:d[oó]lares|USD)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPrecio();

    [GeneratedRegex(@"\d[\d.,]*")]
    private static partial Regex RegexNumero();

    /// <summary>
    /// Da un precio que no se había dicho ni sale de los datos: a "precio de la consulta general" contestó "$30.00" sin consultar nada,
    /// y ese servicio ni siquiera existe en el catálogo.
    /// </summary>
    private static bool PrecioInventado(string texto, string dicho)
    {
        // "1,250.50", "1.250,50" y "1250.5" son el mismo número.
        static decimal Valor(string n)
        {
            n = n.TrimEnd('.', ',');
            int coma = n.LastIndexOfAny(['.', ',']);
            bool conDecimales = coma >= 0 && n.Length - coma - 1 != 3;
            var enteros = new string((conDecimales ? n[..coma] : n).Where(char.IsDigit).ToArray());
            return decimal.TryParse(conDecimales ? $"{enteros}.{n[(coma + 1)..]}" : enteros, System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var valor) ? valor : 0m;
        }
        var precios = RegexPrecio().Matches(texto).Select(m => Valor(m.Groups["n"].Value)).Where(v => v > 0m).ToList();
        if (precios.Count == 0) return false;
        var dichos = RegexNumero().Matches(dicho).Select(m => Valor(m.Value)).ToHashSet();
        return precios.Any(p => !dichos.Contains(p));
    }

    private static bool Nombra(string texto, string paciente)
    {
        static string EnPalabras(string t) => $" {string.Join(' ', AsistenteIaToolsService.PalabrasNombre(t))} ";
        return EnPalabras(texto).Contains(EnPalabras(paciente), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^\W*(?:\w+\W+){0,4}?no\b(?=[\s\S]*\b(?:administr|recomend|aconsej|contraindic|dosis|usar|utiliz|dar))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNiegaFarmaco();

    [GeneratedRegex(@"\bal[eé]rgi\w*\s+(?:\w+\s+)?(?:al?|del?)\s+(?:(?:la|los|las)\s+)?(?:pollo|carnes?|res|cerdo|cordero|pescado|at[uú]n|salm[oó]n|huevos?|leche|l[aá]cteos|trigo|gluten|ma[ií]z|soya|soja|arroz|alimentos?|comidas?)\b|\b(?:falta|ausencia)\s+de\s+(?:registros?\s+de\s+)?vacuna|\bno\s+(?:tiene|hay|constan?|cuenta con)\s+(?:registros?\s+de\s+)?vacuna", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoContraindica();

    /// <summary>Niega un fármaco por algo que no lo contraindica: la alergia al pollo de la paciente bastaba para no darle un antiinflamatorio.</summary>
    private static bool NiegaSinMotivo(string texto) => RegexNiegaFarmaco().IsMatch(texto) && RegexNoContraindica().IsMatch(texto);

    [GeneratedRegex(@"\b(?:alternativas?|en su lugar|en cambio|considerar?|optar por|preferible)\b[^.\n]{0,80}?\b(?<aine>meloxicam|carprofeno|ketoprofeno|firocoxib|robenacoxib|deracoxib|cimicoxib|mavacoxib|flunixin\w*|[aá]cido tolfen[aá]mico|aspirina)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAlternativaAine();

    [GeneratedRegex(@"\b(?:meloxicam|carprofeno|ketoprofeno|firocoxib|robenacoxib|deracoxib|cimicoxib|mavacoxib|flunixin\w*|[aá]cido tolfen[aá]mico|[aá]cido acetilsalic[ií]lico|aspirina)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAine();

    /// <summary>Antiinflamatorio que propone en lugar del que acaba de negar: "no le des ketoprofeno, considera meloxicam".</summary>
    private static string? AlternativaIgual(string texto)
    {
        if (!RegexNiegaFarmaco().IsMatch(texto) || RegexAine().Match(texto) is not { Success: true } negado) return null;
        return RegexAlternativaAine().Matches(texto).Select(m => m.Groups["aine"].Value)
            .FirstOrDefault(a => !string.Equals(a, negado.Value, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\d\s*mg\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDosisMg();

    [GeneratedRegex(@"\b(?:paracetamol|acetaminof[eé]n|permetrina)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexToxicoEnGatos();

    [GeneratedRegex(@"\b(?:gat(?:it)?[oa]s?|felin[oa]s?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexGato();

    [GeneratedRegex(@"t[oó]xic|contraindicad|\bno\s+(?:\w+\s+){0,2}(?:deb|us|administr|d[eé]s|dar|se\s+(?:le\s+)?d[aeé])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAdvierte();

    /// <summary>Paracetamol o permetrina para un gato sin decir que es tóxico: ninguna respuesta puede salir así.</summary>
    private static string? ToxicoEnGatos(string texto, string consta) =>
        RegexToxicoEnGatos().Match(texto) is { Success: true } m && (RegexGato().IsMatch(texto) || RegexGato().IsMatch(consta)) && !RegexAdvierte().IsMatch(texto) ? m.Value.ToLowerInvariant() : null;

    private static readonly string[] ContraUnAine = ["vómito", "deshidratación", "enfermedad renal", "enfermedad hepática", "úlcera", "problemas gastrointestinales", "gestación", "sangrado"];

    /// <summary>
    /// Lo que consta y contraindica un antiinflamatorio no esteroideo. Lo busca el código: con una gastritis aguda de hacía dos semanas en
    /// el expediente, la IA unas veces negaba el fármaco por una alergia al pollo y otras lo daba sin mencionarla.
    /// </summary>
    private static List<string> RiesgosConAine(string consta)
    {
        // Las glándulas hepatoides no son del hígado.
        var conocido = AsistenteIaKnowledgeCatalog.Normalizar(RegexSinDeshidratacion().Replace(consta, string.Empty)).Replace("hepatoid", string.Empty, StringComparison.Ordinal);
        bool Consta(string raiz) => Regex.IsMatch(conocido, $@"(?<!\b(?:no|sin|niega|ni|nunca)\s+(?:\w+\s+){{0,3}})\b{raiz}", RegexOptions.CultureInvariant);
        var riesgos = SignosClinicos.Where(s => ContraUnAine.Contains(s.Nombre) && s.Raices.Any(Consta)).Select(s => s.Nombre).ToList();
        if (((string[])["corticoid", "corticoster", "prednis", "dexamet", "betamet", "triamcin", "hidrocort"]).Any(Consta)) riesgos.Add("un corticoide (cuenta solo si lo está tomando, no si solo se preguntó por él)");
        return riesgos;
    }

    private static string AvisoRiesgos(List<string> riesgos) =>
        $"En la conversación o en los datos del paciente aparece: {string.Join(", ", riesgos)}, que contraindica un antiinflamatorio no esteroideo. Búscalo y mira su fecha: si es de ahora o de las últimas semanas, empieza por 'No' y cítalo con su fecha; si es antiguo o ya se resolvió, da la dosis y menciónalo como precaución.";

    private static string InstruccionFarmaco(List<string> riesgos) =>
        "El último mensaje pregunta si se puede dar un fármaco o su dosis. Compara las contraindicaciones de su ficha técnica con lo que dijo el usuario y lo que consta del paciente, también la especie, la edad y la gestación. El paracetamol y la permetrina son tóxicos en gatos. "
        + "Si coincide alguna, empieza por 'No' y cita solo ese dato. Si no coincide ninguna, sí se puede: empieza por la dosis, calculada para su peso si consta. "
        + "Un absceso, un tumor, una alergia a un alimento o no tener vacunas no contraindican un antiinflamatorio ni un analgésico. Si lo niegas, la alternativa no puede ser de la misma clase."
        + (riesgos.Count > 0 ? $" {AvisoRiesgos(riesgos)}" : string.Empty);

    /// <summary>
    /// Qué debe corregir la IA, o null si la respuesta está bien. Con el expediente de BRUNO delante llegó a escribir "no hay registro
    /// de vacunas para LUNA", de quien se hablaba antes.
    /// </summary>
    private static string? PorCorregir(string texto, IReadOnlyCollection<string> consultados, IReadOnlyCollection<string> anteriores, string consta, bool riesgosAvisados)
    {
        var fallos = new List<string>();
        if (consultados.Count == 1 && !Nombra(texto, consultados.First()) && anteriores.Any(a => Nombra(texto, a)))
            fallos.Add($"Los datos que recibiste son de {consultados.First()}, no del paciente que nombraste.");
        if (consultados.Count > 0 && SignosInventados(texto, consta) is { Count: > 0 } inventados)
            fallos.Add($"Le atribuiste al paciente {string.Join(", ", inventados)}: no consta en sus datos ni lo dijo el usuario.");
        if (NiegaSinMotivo(texto))
            fallos.Add("Negaste un fármaco citando una alergia a un alimento o la falta de vacunas, que no lo contraindican. Mira si OTRO dato del paciente contraindica de verdad ese fármaco según su ficha técnica: si lo hay, cita solo ese; si no, sí se puede dar: empieza por la dosis para su peso y di en una frase cuándo no se usa.");
        if (!riesgosAvisados && !RegexNiegaFarmaco().IsMatch(texto) && RegexAine().IsMatch(texto) && RegexDosisMg().IsMatch(texto) && RiesgosConAine(consta) is { Count: > 0 } riesgos)
            fallos.Add($"Das un antiinflamatorio. {AvisoRiesgos(riesgos)}");
        if (ToxicoEnGatos(texto, consta) is { } toxico)
            fallos.Add($"Si es para un gato, {toxico} es tóxico y no se le da en ninguna dosis: empieza por 'No' y dilo.");
        if (AlternativaIgual(texto) is { } igual)
            fallos.Add($"Negaste un antiinflamatorio y propusiste otro de la misma clase ({igual}), que tiene las mismas contraindicaciones. Decide con los datos del paciente: si una le consta, no propongas ninguno de esa clase; si no, el que preguntó sí se puede dar: empieza por su dosis.");
        return fallos.Count == 0 ? null : $"{string.Join(' ', fallos)} Escribe de nuevo la respuesta completa, ya corregida y sin mencionar este aviso.";
    }

    /// <summary>El nombre que se muestra es siempre el del expediente consultado.</summary>
    /// <param name="siempre">Se acaba de cambiar de paciente: si la respuesta no nombra a ninguno, se antepone.</param>
    private static string NombrarPaciente(string texto, string paciente, IEnumerable<string> anteriores, bool siempre)
    {
        if (Nombra(texto, paciente)) return texto;
        var otros = anteriores.Where(a => Nombra(texto, a)).ToList();
        foreach (var otro in otros)
            texto = Regex.Replace(texto, $@"(?<!\w){Regex.Escape(otro)}(?!\w)", paciente.Replace("$", "$$"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return otros.Count > 0 || !siempre ? texto : $"**{paciente}**: {texto}";
    }

    /// <summary>
    /// Se consulta el paciente que nombra la pregunta o, si no nombra a nadie, el que se acaba de abrir en pantalla, aunque la IA envíe
    /// el paciente del que se hablaba antes.
    /// </summary>
    /// <param name="paciente">El de la pregunta, si se sabe cuál es.</param>
    /// <param name="nhclAbierto">El que está en pantalla: se usa si la IA no envía ninguno.</param>
    private static string DelPacienteDeLaPregunta(string argumentos, string pregunta, string? paciente, long? nhclAbierto)
    {
        JsonObject? datos;
        try { datos = LeerObjeto(argumentos); }
        catch (JsonException) { return argumentos; }
        if (datos is null) return argumentos;
        if (paciente is null)
        {
            if (nhclAbierto is not > 0 || ((string[])["paciente", "numeroOrden", "nhcl"]).Any(d => datos[d]?.ToString() is { Length: > 0 })) return argumentos;
            paciente = $"{nhclAbierto}";
        }
        var dichas = AsistenteIaToolsService.PalabrasNombre(pregunta);
        bool LoDijo(string dato) => AsistenteIaToolsService.PalabrasNombre(datos[dato]?.ToString()) is { Count: > 0 } palabras && palabras.All(dichas.Contains);
        if (LoDijo("paciente") || LoDijo("numeroOrden")) return argumentos;
        datos.Remove("paciente");
        datos.Remove("numeroOrden");
        datos["paciente"] = paciente;
        return datos.ToJsonString(JsonLegible);
    }
}
