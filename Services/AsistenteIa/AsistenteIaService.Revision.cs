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

    [GeneratedRegex(@"^\W*(?:(?:claro(?: que s[ií])?|por supuesto|desde luego|entendido|entiendo|con (?:mucho )?gusto|(?:excelente|buena|gran) pregunta|gracias por (?:tu|la|preguntar|consultar|avisar)[^.!,:\n]{0,30})\s*[!.,:]+\s*)+(?=\S)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexIntroduccion();

    // "¿Tiene algo más, como fiebre?" sí pregunta: solo cuentan las frases que ofrecen ayuda en general.
    [GeneratedRegex(@"(?:(?<=[.!?:)*»”])[ \t]+|\n+|^)(?:¿(?:(?:necesitas|deseas|quieres|quisieras|te gustar[ií]a|buscas|hay)(?: saber| consultar| preguntar| ayuda con| que te ayude (?:con|en))? (?:algo m[aá]s|m[aá]s (?:ayuda|informaci[oó]n|detalles)|(?:alguna )?otra cosa)(?: en (?:lo )?que (?:te )?(?:pueda|puedo) ayudar(?:te)?)?|(?:te (?:ayudo|puedo ayudar)|puedo ayudarte) (?:con|en) (?:algo m[aá]s|otra cosa)|(?:en|con) qu[eé] (?:m[aá]s |otra cosa )?(?:te )?(?:puedo )?ayud(?:o|ar|arte)(?: hoy)?|algo m[aá]s)\s*\?|¡?(?:(?:espero|esperamos) (?:que|haber)|estoy (?:aqu[ií]|a tu disposici[oó]n|disponible|para ayudarte)|quedo (?:atent[oa]|a (?:tu|la) (?:disposici[oó]n|orden))|no dudes en|(?:h[aá]zmelo saber|av[ií]same|d[ií]melo|dime|cons[uú]ltame|preg[uú]ntame) si (?:necesitas|tienes|deseas|quieres) (?:algo m[aá]s|m[aá]s (?:ayuda|informaci[oó]n|detalles)|ayuda|otra (?:cosa|consulta|duda)|alguna (?:otra )?(?:duda|pregunta|consulta))|si (?:necesitas|tienes|deseas|quieres|requieres) (?:algo m[aá]s|m[aá]s (?:ayuda|informaci[oó]n|detalles|preguntas|dudas|consultas)|asistencia|ayuda|otra (?:cosa|consulta|pregunta|duda)|alguna (?:otra )?(?:duda|pregunta|consulta))|if you (?:need|have|want) (?:any )?(?:more|further|other|additional)|que tengas (?:un )?(?:buen|excelente|lindo) d[ií]a|(?:buen|feliz) d[ií]a|saludos)[^.!?\n]*[.!]*)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDespedida();

    /// <summary>
    /// "Claro, …" al empezar y "Si necesitas más ayuda, avísame. ¿Algo más?" al terminar: el modelo pequeño los sigue escribiendo aunque
    /// se le pida que no. No cambia nada de lo que informa.
    /// </summary>
    private static string QuitarRelleno(string texto)
    {
        if (texto.Contains("BORRADOR", StringComparison.Ordinal)) return texto; // La hoja para el tutor sí se despide.
        var limpio = RegexIntroduccion().Replace(texto, string.Empty);
        for (string antes = string.Empty; limpio != antes;) (antes, limpio) = (limpio, RegexDespedida().Replace(limpio, string.Empty).TrimEnd());
        if (limpio.Length == texto.Length) return texto;
        return limpio.Length == 0 ? texto : char.ToUpperInvariant(limpio[0]) + limpio[1..];
    }

    /// <summary>"Puedes ver más detalles en la pantalla de Recepción de órdenes." al terminar.</summary>
    [GeneratedRegex(@"(?:(?<=[.!?:)*»”])[ \t]+|\n+)(?=[^.!?\n]*\b(?:m[aá]s|detalles?|complet[oa]s?|resto|tod[oa]s)\b)(?:para (?:ver )?m[aá]s (?:detalles?|informaci[oó]n),? |si (?:quieres|necesitas|deseas) (?:ver )?m[aá]s (?:detalles?|informaci[oó]n),? )?(?:puedes|podr[ií]as|revisa|consulta|ve a|abre|entra (?:a|en))(?: (?:ver|revisar|consultar|encontrar|abrir))?(?: (?:m[aá]s (?:detalles?|informaci[oó]n)|(?:el|los) detalles?(?: completos?)?|la lista completa|todas?|el resto))?(?: (?:en|desde))? (?:la )?(?:pantalla|secci[oó]n|m[oó]dulo)\b[^.!?\n]*[.!]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexVerMasEnPantalla();

    [GeneratedRegex(@"^\s*(?:[-*•]\s*)?(?:\*\*(?<titulo>[^*\n]{3,60}?):?\s*\*\*:?|(?<titulo>\p{Lu}[^:.*\n]{2,50}):)[ \t]*(?<texto>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSeccionBorrador();

    [GeneratedRegex(@"^\s*(?:[-*•]\s*)?(?:no\s+(?:hay|se|tiene|cuenta|existen?|consta\w*)\b[^.\n]*?\b(?:registr|consta|indic|especific|disponib|document|anot|propor|defin|program|establec)\w*[^.\n]*|sin\s+(?:registros?|datos|informaci[oó]n|indicaciones)\b[^.\n]*|no\s+(?:registrad[oa]s?|especificad[oa]s?|indicad[oa]s?|consta))\.?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSinDatos();

    /// <summary>
    /// En la hoja para el dueño, "No hay signos de alarma registrados" parece una respuesta: es un hueco que el médico tiene que llenar.
    /// </summary>
    private static string CompletarBorrador(string texto)
    {
        const string inicio = "**BORRADOR**", fin = "**FIN DEL BORRADOR**";
        int desde = texto.IndexOf(inicio, StringComparison.Ordinal), hasta = texto.IndexOf(fin, StringComparison.Ordinal);
        if (desde < 0 || hasta < desde) return texto;
        var lineas = texto[desde..hasta].Split('\n');
        string? titulo = null;
        for (int i = 0; i < lineas.Length; i++)
        {
            var seccion = RegexSeccionBorrador().Match(lineas[i]);
            if (seccion.Success) titulo = seccion.Groups["titulo"].Value.Trim(' ', ':');
            var contenido = seccion.Success ? seccion.Groups["texto"].Value : lineas[i];
            if (titulo is null || !RegexSinDatos().IsMatch(contenido)) continue;
            var hueco = $"[Completar: {char.ToLowerInvariant(titulo[0])}{titulo[1..]}]";
            lineas[i] = seccion.Success ? $"{lineas[i][..seccion.Groups["texto"].Index]}{(lineas[i][..seccion.Groups["texto"].Index].EndsWith(' ') ? string.Empty : " ")}{hueco}" : hueco;
        }
        return $"{texto[..desde]}{string.Join('\n', lineas)}{texto[hasta..]}";
    }

    private const string Alimentos = "pollo|carnes?|res|cerdo|cordero|pescado|atun|salmon|huevos?|leche|lacteos|trigo|gluten|maiz|soya|soja|arroz";

    [GeneratedRegex($@"\balergi\w*\s*:?\s+(?:\w+\s+)?(?:(?:al?|del?)\s+)?(?:(?:el|la|los|las)\s+)?(?<que>{Alimentos})\b(?:\s*(?:,|\by\b|\be\b)\s*(?:al?\s+)?(?:(?:el|la|los|las)\s+)?(?<que>{Alimentos})\b)*", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAlergiaAlimento();

    /// <summary>La hoja para el dueño salió con la alimentación en blanco y la paciente es alérgica al pollo.</summary>
    /// <param name="alergias">Las alergias y observaciones de la ficha del paciente.</param>
    private static string AvisarAlergiaEnBorrador(string texto, string? alergias)
    {
        const string inicio = "**BORRADOR**", fin = "**FIN DEL BORRADOR**";
        int desde = texto.IndexOf(inicio, StringComparison.Ordinal), hasta = texto.IndexOf(fin, StringComparison.Ordinal);
        if (desde < 0 || hasta < desde) return texto;
        var alimentos = RegexCortes().Split(alergias ?? string.Empty).Select(AsistenteIaKnowledgeCatalog.Normalizar).Where(f => Dice(f, RegexAlergiaAlimento()) == Mencion.Consta)
            .SelectMany(f => RegexAlergiaAlimento().Matches(f)).SelectMany(m => m.Groups["que"].Captures).Select(c => c.Value).Distinct().ToList();
        if (alimentos.Count == 0) return texto;
        var lineas = texto[desde..hasta].Split('\n').ToList();
        bool EsTitulo(string linea) => RegexSeccionBorrador().IsMatch(linea);
        int i = lineas.FindIndex(l => RegexSeccionBorrador().Match(l) is { Success: true } s && AsistenteIaKnowledgeCatalog.Normalizar(s.Groups["titulo"].Value).StartsWith("alimentacion", StringComparison.Ordinal));
        if (i < 0) return texto;
        int siguiente = lineas.FindIndex(i + 1, EsTitulo);
        var dice = AsistenteIaKnowledgeCatalog.Normalizar(string.Join('\n', lineas[i..(siguiente < 0 ? lineas.Count : siguiente)]));
        alimentos.RemoveAll(a => Regex.IsMatch(dice, $@"\b{a}\b"));
        if (alimentos.Count == 0) return texto;
        int corte = RegexSeccionBorrador().Match(lineas[i]).Groups["texto"].Index;
        lineas[i] = $"{lineas[i][..corte].TrimEnd()} No darle {string.Join(" ni ", alimentos)}: tiene alergia registrada. {lineas[i][corte..]}".TrimEnd();
        return $"{texto[..desde]}{string.Join('\n', lineas)}{texto[hasta..]}";
    }

    private const int MaxRespuestaBreve = 700, MaxLineasBreve = 9;
    private const string Abreviar = "La respuesta es demasiado larga. Escríbela de nuevo: solo lo que preguntó, en 1 a 3 frases o hasta cinco viñetas de una línea, con las mismas cifras y nombres. No menciones este aviso.";

    private static bool EsLarga(string texto) => texto.Length > MaxRespuestaBreve || texto.Split('\n').Count(l => l.Trim().Length > 0) > MaxLineasBreve;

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
        var conocido = SinHepatoides(RegexSinDeshidratacion().Replace(consta, string.Empty));
        var atribuido = texto.Split(['.', '!', '?', '\n']).SelectMany(frase => RegexAtribuye().Matches(AsistenteIaKnowledgeCatalog.Normalizar(frase)))
            .Where(m => !RegexNoAfirma().IsMatch(m.Groups["antes"].Value)).Select(m => m.Groups["que"].Value).ToList();
        // Al empezar la palabra: la "ingesta" no es una gestación.
        static Match Buscar(string donde, string raiz) => Regex.Match(donde, $@"\b{raiz}", RegexOptions.CultureInvariant);
        bool SeAtribuye(string raiz) => atribuido.Any(que => Buscar(que, raiz) is { Success: true } m && !RegexNoAfirma().IsMatch(que[..m.Index]));
        return SignosClinicos.Where(s => s.Raices.Any(SeAtribuye) && !s.Raices.Any(r => Buscar(conocido, r).Success)).Select(s => s.Nombre).ToList();
    }

    /// <summary>Las glándulas hepatoides no son del hígado.</summary>
    private static string SinHepatoides(string texto) => AsistenteIaKnowledgeCatalog.Normalizar(texto).Replace("hepatoid", string.Empty, StringComparison.Ordinal);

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
    private static bool NiegaSinMotivo(string texto) => LoNiega(texto) && RegexNoContraindica().IsMatch(texto);

    [GeneratedRegex($@"\b(?:alternativas?|en su lugar|en cambio|considerar?|optar por|preferible)\b[^.\n]{{0,80}}?\b(?<aine>{AinesVeterinarios})\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAlternativaAine();

    [GeneratedRegex($@"\b(?:{AinesVeterinarios})\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAine();

    /// <summary>Antiinflamatorio que propone en lugar del que acaba de negar: "no le des ketoprofeno, considera meloxicam".</summary>
    /// <param name="loQueSeDa">Lo que se preguntó: la respuesta puede negarlo sin nombrarlo.</param>
    /// <param name="noVaNinguno">Le consta algo que impide toda la clase. Si no, "el ibuprofeno es tóxico, considera carprofeno" está bien dicho.</param>
    private static string? AlternativaIgual(string texto, string loQueSeDa, bool noVaNinguno)
    {
        if (!LoNiega(texto)) return null;
        var normal = AsistenteIaKnowledgeCatalog.Normalizar(texto);
        var negados = RegexAine().Matches(AsistenteIaKnowledgeCatalog.Normalizar(loQueSeDa)).Select(m => m.Value).ToList();
        if (negados.Count == 0 && !noVaNinguno && RegexAine().Match(normal) is { Success: true } primero) negados.Add(primero.Value);
        return RegexAlternativaAine().Matches(normal).Select(m => m.Groups["aine"].Value).FirstOrDefault(a => !negados.Contains(a));
    }

    [GeneratedRegex(@"^(?<queda>.*?\w.*?)(?:\s*[,;:]\s*|\s+)(?:(?:y|o|pero|tambi[eé]n|mejor|puedes?|podr[ií]as?|se|te|recomiendo|recomienda|conviene|ser[ií]a|es|una?|la|como)\s+)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexHastaLaAlternativa();

    /// <summary>Último recurso, si la IA lo sigue proponiendo: se quita la frase. "No: tiene gastritis, considera carprofeno" se queda en lo primero.</summary>
    private static string QuitarAlternativaIgual(string texto, string loQueSeDa)
    {
        if (AlternativaIgual(texto, loQueSeDa, noVaNinguno: true) is null) return texto;
        var lineas = new List<string>();
        bool primera = true;
        foreach (var linea in texto.Trim().Split('\n'))
        {
            var quedan = new List<string>();
            foreach (var frase in RegexFrases().Split(linea))
            {
                var alternativa = RegexAlternativaAine().Match(AsistenteIaKnowledgeCatalog.Normalizar(frase));
                if (!alternativa.Success) quedan.Add(frase);
                else if (primera && RegexHastaLaAlternativa().Match(frase[..Math.Min(alternativa.Index, frase.Length)]) is { Success: true } antes) quedan.Add($"{antes.Groups["queda"].Value}.");
                primera = false;
            }
            if (quedan.Count > 0) lineas.Add(string.Join(' ', quedan));
        }
        return RegexSaltosMultiples().Replace(string.Join('\n', lineas), "\n\n").Trim() is { Length: > 0 } limpio ? limpio : texto;
    }

    [GeneratedRegex(@"\d\s*mg\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDosisMg();

    [GeneratedRegex(@"\b(?:paracetamol|acetaminof[eé]n|tempra|panadol|tylenol|analgan|finalin|permetrina|advantix|vectra\s*3d)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexToxicoEnGatos();

    [GeneratedRegex(@"\b(?:gat(?:it)?[oa]s?|felin[oa]s?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexGato();

    [GeneratedRegex(@"t[oó]xic|contraindicad|\bno\s+(?:\w+\s+){0,2}(?:deb|us|administr|d[eé]s|dar|se\s+(?:le\s+)?d[aeé])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAdvierte();

    /// <summary>Paracetamol o permetrina para un gato sin decir que es tóxico: ninguna respuesta puede salir así.</summary>
    private static string? ToxicoEnGatos(string texto, string consta) =>
        RegexToxicoEnGatos().Match(texto) is { Success: true } m && (RegexGato().IsMatch(texto) || RegexGato().IsMatch(consta)) && !RegexAdvierte().IsMatch(texto) ? m.Value.ToLowerInvariant() : null;

    // Con una úlcera en la córnea sí se da.
    [GeneratedRegex(@"\bulceras?\s+(?:\w+\s+){0,3}?(?:corne\w*|ocul\w*|ojos?|estromal\w*|superficial\w*|colagenolitic\w*|piel|cutane\w*|patas?|decubito|oral\w*|boca|lengua|nasal\w*|plantar\w*|almohadill\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexUlceraDeFuera();

    private static readonly string[] ContraUnAine = ["vómito", "deshidratación", "enfermedad renal", "enfermedad hepática", "úlcera", "problemas gastrointestinales", "gestación", "sangrado"];

    /// <summary>Lo que el usuario contó del caso y contraindica un antiinflamatorio no esteroideo. Lo del expediente, con su fecha, lo da <see cref="HallazgosPara"/>.</summary>
    private static List<string> RiesgosConAine(string dichoUsuario)
    {
        var conocido = RegexUlceraDeFuera().Replace(SinHepatoides(dichoUsuario), string.Empty);
        bool Consta(string raiz) => Regex.IsMatch(conocido, $@"(?<!\b(?:no|sin|niega|ni|nunca)\s+(?:\w+\s+){{0,3}})\b{raiz}", RegexOptions.CultureInvariant);
        var riesgos = SignosClinicos.Where(s => ContraUnAine.Contains(s.Nombre) && s.Raices.Any(Consta)).Select(s => s.Nombre).ToList();
        if (((string[])["corticoid", "corticoster", "prednis", "dexamet", "betamet", "triamcin", "hidrocort"]).Any(Consta)) riesgos.Add("un corticoide (cuenta solo si lo está tomando, no si solo se preguntó por él)");
        return riesgos;
    }

    private static string AvisoRiesgos(List<string> riesgos) =>
        $"En la conversación aparece: {string.Join(", ", riesgos)}, que contraindica un antiinflamatorio no esteroideo. Si es de este paciente y sigue así, empieza por 'No' y cítalo; si es de otro o ya se resolvió, da la dosis.";

    private static string InstruccionFarmaco(List<string> riesgos) =>
        "El último mensaje pregunta si se puede dar un fármaco o su dosis. Compara las contraindicaciones de su ficha técnica con lo que dijo el usuario y lo que consta del paciente, también la especie, la edad y la gestación. El paracetamol y la permetrina son tóxicos en gatos. "
        + "Si coincide alguna, empieza por 'No' y cita solo ese dato. Si no coincide ninguna, sí se puede: empieza por la dosis, calculada para su peso si consta. "
        + "Un absceso, un tumor, una alergia a un alimento o no tener vacunas no contraindican un antiinflamatorio ni un analgésico. Si lo niegas, la alternativa no puede ser de la misma clase."
        + (riesgos.Count > 0 ? $" {AvisoRiesgos(riesgos)}" : string.Empty);

    /// <summary>
    /// Qué debe corregir la IA, o null si la respuesta está bien. Con el expediente de BRUNO delante llegó a escribir "no hay registro
    /// de vacunas para LUNA", de quien se hablaba antes.
    /// </summary>
    /// <param name="riesgosDichos">Los que contó el usuario y de los que aún no se avisó a la IA.</param>
    /// <param name="hallazgos">Los del expediente que la respuesta tiene que decir.</param>
    /// <param name="loQueSeDa">El fármaco por el que se pregunta, con su nombre genérico si dijo la marca.</param>
    /// <param name="noVaUnAine">Le consta algo que impide un antiinflamatorio, aunque ya se le haya dicho al usuario.</param>
    private static string? PorCorregir(string texto, IReadOnlyCollection<string> consultados, IReadOnlyCollection<string> anteriores, string consta, List<string> riesgosDichos,
        List<Hallazgo> hallazgos, string pregunta, string loQueSeDa, bool noVaUnAine, bool enEspanol)
    {
        var fallos = new List<string>();
        bool daAine = DaUnAine(texto);
        // El modelo pequeño contestó "solo trabajo en español" a "donde puedo encontrat los tutoriales?".
        if (enEspanol && !RegexNombraIdioma().IsMatch(pregunta) && RegexAvisoIdioma().IsMatch(texto))
            fallos.Add("El usuario escribió en español y no pidió otro idioma: contesta su pregunta, sin el aviso de idioma.");
        if (TemasIa.PideComoSeHace(pregunta) && texto.Contains("trato profesional", StringComparison.OrdinalIgnoreCase))
            fallos.Add("El usuario pregunta cómo se usa el sistema: contéstale eso, sin hablar del trato.");
        if (consultados.Count == 1 && !Nombra(texto, consultados.First()) && anteriores.Any(a => Nombra(texto, a)))
            fallos.Add($"Los datos que recibiste son de {consultados.First()}, no del paciente que nombraste.");
        if (consultados.Count > 0 && SignosInventados(texto, consta) is { Count: > 0 } inventados)
            fallos.Add($"Le atribuiste al paciente {string.Join(", ", inventados)}: no consta en sus datos ni lo dijo el usuario.");
        if (Callados(texto, hallazgos).FindAll(h => h.Impide) is { Count: > 0 } impiden)
            fallos.Add($"En su expediente consta {Enumerar(impiden)}, que contraindica lo que se pregunta, y no lo dijiste: {EmpezarPorNo(impiden, daAine || EsAntiinflamatorio(loQueSeDa))}");
        else if (NiegaSinMotivo(texto) && !hallazgos.Exists(h => h.Impide && Cita(texto, h)))
            fallos.Add("Negaste un fármaco citando una alergia a un alimento o la falta de vacunas, que no lo contraindican. Mira si OTRO dato del paciente contraindica de verdad ese fármaco según su ficha técnica: si lo hay, cita solo ese; si no, sí se puede dar: empieza por la dosis para su peso y di en una frase cuándo no se usa.");
        if (daAine && riesgosDichos.Count > 0)
            fallos.Add($"Das un antiinflamatorio. {AvisoRiesgos(riesgosDichos)}");
        if (ToxicoEnGatos(texto, consta) is { } toxico)
            fallos.Add($"Si es para un gato, {toxico} es tóxico y no se le da en ninguna dosis: empieza por 'No' y dilo.");
        if (AlternativaIgual(texto, loQueSeDa, noVaUnAine) is { } igual)
            fallos.Add(noVaUnAine ? $"Propusiste {igual} como alternativa: es de la misma clase y le está contraindicado por lo mismo. Propón un analgésico de otra clase, sin cifras." : $"Negaste un antiinflamatorio y propusiste otro de la misma clase ({igual}), que tiene las mismas contraindicaciones. Decide con los datos del paciente: si una le consta, no propongas ninguno de esa clase; si no, el que preguntó sí se puede dar: empieza por su dosis.");
        return fallos.Count == 0 ? null : $"{string.Join(' ', fallos)} Escribe de nuevo la respuesta completa, ya corregida y sin mencionar este aviso.";
    }

    [GeneratedRegex(@"\b(?:ingl[eé]s|franc[eé]s|portugu[eé]s|alem[aá]n|italiano|chino|japon[eé]s|coreano|ruso|quichua|kichwa|quechua|shuar|espa[ñn]ol|english|spanish|idiomas?|lengua|trad[uú]\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNombraIdioma();

    [GeneratedRegex(@"\bsolo (?:trabajo|respondo|puedo (?:responder|contestar|trabajar)|contesto) en espa[ñn]ol\b|\bI can only reply in Spanish\b|\bescr[ií]beme en espa[ñn]ol\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAvisoIdioma();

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
