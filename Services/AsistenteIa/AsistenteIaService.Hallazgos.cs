using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>
/// Lo que consta en el expediente y cuenta para contestar, leído por el código y con su fecha. Con todos los datos delante, la IA
/// resumió a una paciente sin nombrar su gastritis aguda de hacía veinte días y después dijo que sí se le podía dar meloxicam.
/// </summary>
public sealed partial class AsistenteIaService
{
    /// <param name="Fecha">Null en un antecedente: se sabe cuándo se escribió, no cuándo pasó.</param>
    private sealed record Anotacion(string Texto, DateTime? Fecha, string? Orden, bool EsDiagnostico);

    /// <param name="Dato">Tal como se registró: "GASTRITIS AGUDA".</param>
    /// <param name="Patron">Para saber si la respuesta lo nombra.</param>
    /// <param name="Impide">Con esto no se da el fármaco. Si no, basta con mencionarlo.</param>
    /// <param name="SePasa">Una gastritis se cura y después sí se puede dar; una alergia o una enfermedad renal, no.</param>
    private sealed record Hallazgo(string Dato, Regex Patron, DateTime? Fecha, string? Orden, bool Impide, bool SePasa = false)
    {
        /// <summary>"GASTRITIS AGUDA (11/12/2026, orden 53515)".</summary>
        public override string ToString()
        {
            var detalle = string.Join(", ", new[] { Fecha?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), Orden is null ? null : $"orden {Orden}" }.OfType<string>());
            return detalle.Length == 0 ? Dato : $"{Dato} ({detalle})";
        }
    }

    /// <param name="SinAine">Días en que, por eso, no se da un antiinflamatorio. Cero: solo se menciona. Null: no le afecta.</param>
    /// <param name="Cuenta">Días en que todavía se menciona: un vómito de hace dos meses ya pasó; una enfermedad renal, no.</param>
    private sealed record SignoVigilado(Regex Patron, int? SinAine, int Cuenta);

    private const int Siempre = int.MaxValue, MaxHallazgos = 4, MaxDato = 80;

    private static Regex Patron(string palabras) => new($@"\b(?:{palabras})\b", RegexOptions.CultureInvariant);

    // Según las contraindicaciones de la ficha técnica del meloxicam y con los nombres del catálogo de diagnósticos, también los que están mal
    // escritos ("REANAL", "HEPATITS"). Primero lo más grave. Se comparan con el texto sin tildes ni mayúsculas. Enfermedades y no órganos:
    // "perfil renal" es un examen y "hígado normal", una ecografía.
    private static readonly SignoVigilado[] Vigilados =
    [
        // Riñón
        new(Patron(@"(?:insufici[ea]ncia|enfermedad|falla|fallo|dano|lesion)\s+rea?nal\w*|(?:poliquistosis|pif)\s+renal|\w*nefr(?:itis|opatia\w*|osis)|azotemia(?!\s+p(?:re|os)\w*)|uremi[ac]\w*|irc|erc|creatinina\s+(?:elevada|alta|aumentada)|etilenglicol"), Siempre, Siempre),
        new(Patron(@"azotemia\s+p(?:re|os)\w*|obstruccion\s+(?:del?\s+)?(?:la\s+)?(?:uret\w*|urinari\w*)"), 30, 180),
        // Hígado
        new(Patron(@"(?:insufici[ea]ncia|enfermedad|falla|fallo|dano|neoplasia|tumor|encefalopatia)\s+hepatic\w*|hepatiti?s|hepatopatia\w*|hepatocelular|lipidosis|higado\s+graso|cirrosis|icteri\w*|colangitis|triaditis|shunt\s+porto\w*|hipertension\s+portal"), Siempre, Siempre),
        new(Patron(@"abscesos?\s+hepatic\w*"), 90, Siempre),
        // Corazón
        new(Patron(@"(?:insufici[ea]ncia|falla|fallo)\s+cardiac\w*|icc|taponamiento\s+cardiac\w*|edema\s+pulmonar\s+cardiogenic\w*"), Siempre, Siempre),
        // Coagulación
        new(Patron(@"hemofilia|von\s+willebrand"), Siempre, Siempre),
        new(Patron(@"coagulopatia\w*|coagulacion\s+intravascular|trombocitop\w*|cumarinic\w*|rodenticid\w*|sindrome\s+de\s+evans"), 90, Siempre),
        // Digestivo. La úlcera de la córnea, la piel o la boca no contraindica nada; "ÚLCERA", sin más, no dice de dónde es.
        new(Patron(@"ulceras?\s+(?:\w+\s+){0,2}?(?:gastr\w*|duoden\w*|digestiv\w*|intestin\w*|peptic\w*|estomac\w*|estomago|esofag\w*)|perforacion\s+(?:gastr\w*|intestin\w*|duoden\w*)|gastrinoma|intoxicacion\s+(?:por|con)\s+(?:aines?|antiinflamatorios?)"), 180, Siempre),
        new(Patron(@"(?:gastritis|\w*enteritis|\w*colitis|gastropatia|enteropatia)\s+(?:\w+\s+){0,2}?cronic\w*|colitis\s+ulcerativa|enfermedad\s+inflamatoria\s+intestinal|enteropatia\s+perdedora|linfangiectasia|(?:adenocarcinoma|carcinoma|linfoma|neoplasia|tumor)\s+(?:gastr\w*|intestin\w*|alimentari\w*|de\s+(?:colon|estomago))"), 365, Siempre),
        new(Patron(@"gastritis|\w*enteritis|\w*colitis|gastropatia\w*|enteropatia\w*|esofagitis|hematemesis|melena|hematoquecia|(?:problemas?|trastornos?|sangrado|hemorragia)\s+(?:gastro\w*|digestiv\w*|intestinal\w*)|sangre\s+en\s+(?:las\s+)?heces|salmonelosis|peritonitis(?!\s+infecciosa)"), 30, 180),
        new(Patron(@"parvo\w*|panleuco\w*|coronavirus|giardi\w*|coccidi(?:a|osis)|obstruccion\s+(?:gastrica|intestinal|pilorica)|intususcepcion|(?:dilatacion|torsion|volvulo)\s+(?:y\s+)?(?:volvulo\s+)?gastric\w*|cuerpo\s+extrano\s+(?:\w+\s+){0,2}?(?:gastric\w*|intestin\w*|esofag\w*|estomac\w*|estomago|lineal)"), 30, 60),
        new(Patron(@"leptospir\w*"), 60, 180),
        new(Patron(@"pancreatitis"), 14, 180),
        // Gestación y lactancia, también la de un cachorro que aún mama
        new(Patron(@"gestante|gestacion|prenad\w*|prenez|embaraz\w*|lactan\w*|lactacion|post\s*parto|distocia"), 65, 65),
        // De ahora: a los pocos días ya no cuentan
        new(Patron(@"shock|hipovolemi\w*|hipotens\w*|sepsis|septicemi\w*|golpe\s+de\s+calor"), 7, 30),
        new(Patron(@"vomit\w*|emesis|transgresion\s+alimentaria"), 7, 30),
        new(Patron(@"deshidrat\w*"), 7, 14),
        new(Patron(@"hemorragi\w*|sangrad\w*|epistaxis|hifema"), 7, 30),
        // No lo impiden, pero hay que valorarlo
        new(Patron(@"diarrea\w*"), 0, 30),
        new(Patron(@"ulceras?(?:\s+perforad\w*)?(?!\s*\w)"), 0, 180),
        new(Patron(@"enfermedad\s+(?:cardiac\w*|valvular)|cardiopatia\w*|cardiomiopatia\w*|endocardi\w*|insuficiencia\s+(?:valvular|mitral|tricuspid\w*)|soplos?"), 0, Siempre),
        new(Patron(@"anemia\w*|ascitis|\w*erlichi\w*|\w*ehrlichi\w*|anaplasm\w*|babesi\w*|colecistitis|mucocele\s+biliar"), 0, 90),
        new(Patron(@"politraumatismo|trauma\s+de\s+(?:abdomen|torax)"), 0, 7),
        new(Patron(@"cushing|addison|hiperadrenocort\w*|hipoadrenocort\w*"), 0, Siempre),
        new(Patron(@"anafilaxia\s+(?:por|a)\s+(?:farmacos?|medicamentos?)"), 0, Siempre),
        // Solo cuentan para otros fármacos
        new(Patron(@"convuls\w*|epilep\w*|estatus\s+epileptico"), null, Siempre),
        new(Patron(@"diabet\w*"), null, Siempre),
        new(Patron(@"hipotiroid\w*|hipertiroid\w*"), null, Siempre)
    ];

    // Un colirio con corticoide apenas pasa a la sangre.
    [GeneratedRegex(@"\b(?:prednis\w*|metilprednis\w*|dexamet\w*|betamet\w*|triamcin\w*|hidrocort\w*)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCorticoide();

    // "Gotas" sola, no: el meloxicam también se da por boca en gotas.
    [GeneratedRegex(@"\b(?:oftalm\w*|ofteno|colirios?|otic\w*|crema|pomada|unguento|spray|shampoo|gel|topic\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexUsoLocal();

    // El diclofenaco en colirio no irrita el estómago. "Para el dolor del ojo" no dice que sea un colirio.
    [GeneratedRegex(@"\b(?:colirios?|crema|pomada|unguento|gel|(?:gotas|solucion|suspension)\s+(?:oftalmic\w*|(?:para|en)\s+(?:el|los)\s+ojos?))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSoloEnElSitio();

    // Con las marcas: en las recetas salen así.
    private const string AinesVeterinarios = @"\w*meloxi\w*|metacam|overxicam|mobic|carpro(?:feno|dyl|vet)|rimadyl|norocarp|ketoprofeno|keto(?:fen|nal|best)|firocoxib|previcox|robenacoxib|onsior|deracoxib|deramaxx"
        + @"|cimicoxib|cimalgex|mavacoxib|trocoxil|flunixin\w*|finadyne|banamine|acido tolfenamico|tolfedine";

    // También los de personas y la palabra suelta: "¿qué antiinflamatorio le doy?".
    [GeneratedRegex($@"\b(?:{AinesVeterinarios}|acido acetilsalicilico|aas|aspirinas?|ibuprofeno|dexketoprofeno|naproxeno|diclofenaco|piroxicam|etodolaco|ketorolaco|aines?|anti-?inflamatorios?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAntiinflamatorio();

    private static bool EsAntiinflamatorio(string texto) => RegexAntiinflamatorio().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(texto));

    // Quien es alérgico a uno puede serlo a los demás de su clase.
    [GeneratedRegex(@"\b(?:penicil\w*|amoxi\w*|ampici\w*|clavul\w*|cef[aeiou]\w*|ceftri\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexBetalactamico();

    [GeneratedRegex(@"\b(?:sulfa\w*|trimetoprim\w*|cotrimoxazol)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSulfamida();

    // ---------- Lectura del expediente ----------

    private static JsonObject? LeerExpediente(string? expediente)
    {
        if (string.IsNullOrWhiteSpace(expediente)) return null;
        try { return JsonNode.Parse(expediente) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<JsonNode> Items(JsonNode? seccion) => (seccion as JsonArray ?? (seccion as JsonObject)?["items"] as JsonArray ?? []).OfType<JsonNode>();

    private static DateTime? LeerDia(JsonNode? fecha) =>
        DateTime.TryParseExact(fecha?.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : null;

    private static decimal? LeerNumero(JsonNode? dato) =>
        decimal.TryParse(dato?.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static IEnumerable<JsonNode> Consultas(JsonObject datos) => Items(datos["consultas"]).Concat(new[] { datos["ordenSolicitada"]?["consulta"] }.OfType<JsonNode>());

    private static IEnumerable<JsonNode> Ordenes(JsonObject datos) => Items(datos["ordenes"]).Concat(new[] { datos["ordenSolicitada"]?["detalle"] }.OfType<JsonNode>());

    /// <summary>Los diagnósticos con su fecha.</summary>
    /// <param name="conLinea">También los de la línea de tiempo, que llega hasta la primera orden. Ahí van separados por comas, y alguno la lleva en el nombre.</param>
    private static List<Anotacion> Diagnosticos(JsonObject datos, bool conLinea)
    {
        var lista = new List<Anotacion>();
        void Anotar(string? texto, DateTime? fecha, string? orden)
        {
            if (!string.IsNullOrWhiteSpace(texto)) lista.Add(new(texto.Trim(), fecha, orden, EsDiagnostico: true));
        }
        foreach (var o in Ordenes(datos).Where(o => o["anulada"] is null))
            foreach (var d in Items(o["diagnosticos"])) Anotar(d.ToString(), LeerDia(o["fecha"]), o["orden"]?.ToString());
        foreach (var (orden, fecha, resto) in conLinea ? LineaDeTiempo(datos) : [])
            foreach (var d in resto.Where(r => r.StartsWith("Dx: ", StringComparison.Ordinal)).SelectMany(r => r[4..].Split(", "))) Anotar(d, fecha, orden);
        foreach (var d in Items(datos["diagnosticosYPedidosDeOrdenesAnteriores"]?["Diagnósticos"])) Anotar(d["nombre"]?.ToString(), LeerDia(d["fecha"]), null);
        return lista;
    }

    /// <summary>"#53515 | Quito | 2026-12-11 | Fiebre alta | Dx: GASTRITIS AGUDA".</summary>
    private static IEnumerable<(string Orden, DateTime? Fecha, string[] Resto)> LineaDeTiempo(JsonObject datos)
    {
        foreach (var linea in Items(datos["lineaDeTiempoCompleta"]))
        {
            var partes = linea.ToString().Split(" | ");
            int dia = Array.FindIndex(partes, p => LeerDia(p) is not null);
            if (dia > 0) yield return (partes[0].TrimStart('#'), LeerDia(partes[dia]), partes[(dia + 1)..]);
        }
    }

    /// <summary>Lo que se escribió del paciente. No entran los exámenes pedidos ni las indicaciones: "si vomita, llamar" no dice que vomitara.</summary>
    private static List<Anotacion> Anotaciones(JsonObject datos)
    {
        var notas = Diagnosticos(datos, conLinea: true);
        void Anotar(JsonNode? texto, DateTime? fecha, string? orden)
        {
            if (!string.IsNullOrWhiteSpace(texto?.ToString())) notas.Add(new(texto.ToString(), fecha, orden, EsDiagnostico: false));
        }
        foreach (var c in Consultas(datos))
        {
            foreach (var campo in (string[])["motivo", "anamnesis", "objetivo", "analisis", "auscultacion", "palpacionAbdominal", "otros"])
                Anotar(c[campo], LeerDia(c["fecha"]), c["orden"]?.ToString());
            Anotar(c["antecedente"], null, null);
        }
        foreach (var (orden, fecha, resto) in LineaDeTiempo(datos))
            foreach (var motivo in resto.Where(r => !r.StartsWith("Dx: ", StringComparison.Ordinal))) Anotar(motivo, fecha, orden);
        foreach (var seccion in (string[])["evoluciones", "apuntes"])
            foreach (var i in Items(datos[seccion])) Anotar(i["texto"], LeerDia(i["fecha"]), null);
        foreach (var i in Items(datos["antecedentes"])) Anotar(i["texto"], null, null);
        Anotar(datos["paciente"]?["antecedentesAlergiasYObservaciones"], null, null);
        foreach (var c in Consultas(datos))
            if (LeerNumero(c["deshidratacionPorcentaje"]) is { } porcentaje)
                notas.Add(new(porcentaje > 0m ? $"deshidratación del {DosisMedicamentosService.EscribirNumero(porcentaje)} %" : "sin deshidratación", LeerDia(c["fecha"]), c["orden"]?.ToString(), EsDiagnostico: true));
        return notas;
    }

    [GeneratedRegex(@"[.;\n]+|\b(?:pero|aunque|sin embargo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCortes();

    // Se escribe deprisa y sin comas ("no come vomito desde ayer"): "no" y "sin" niegan lo que viene justo después, no toda la frase.
    private const string DeTener = @"(?:h[ae]n?|hubo|hay|se|les?|presenta\w*|presento|tiene\w*|tuvo|tenido|refiere\w*|report\w*|observ\w*|evidenci\w*|existe\w*|muestra\w*|registr\w*|aprecia\w*|detect\w*|palpa\w*|ausculta\w*|sido|sufr\w*|padec\w*"
        + @"|signos?|sintomas?|presencia|histori\w+|antecedentes?|episodios?|cuadros?|problemas?|aparentes?|mas|ningun\w*|otr[oa]s?|del?|la|el|los|las|una?|compatibles?\s+con)";

    [GeneratedRegex(@"\b(?:no|sin|ni|tampoco|ausencia\s+de)\s+(?:" + DeTener + @"\s+){0,6}$|\b(?:nunca|descart(?:a|o|ad\w*))\b[^,]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNiegaLoQueSigue();

    // "No presenta tos, vómito, diarrea" niega los tres. "No presenta apetito, vómito desde ayer", no.
    [GeneratedRegex(@"\b(?:(?<no>no\s+(?:(?:h[ae]n?|se|les?)\s+)*)?(?:presenta\w*|presento|refiere\w*|reporta\w*|observa\w*|evidencia\w*|hay|hubo|tiene\w*|tuvo|tenido)|(?<no>niega\w*))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexVerbo();

    [GeneratedRegex(@"\b(?:apetito|animos?|hambre|energia|fuerzas?|ganas|sed|vacun\w*|con|desde|desparasit\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoEsUnSigno();

    // "Sin fiebre, vómito ni diarrea".
    [GeneratedRegex(@"^(?:\s*,\s*(?!no\b)\w+(?:\s+\w+)?)*\s+ni\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexListaConNi();

    // "Vómito: no". En "vómito, no come" y "vómito no come" sí vomita.
    [GeneratedRegex(@"^\s*(?:[:(=?-]\s*)?(?:negativ\w*|no|ausentes?|descartad\w*)\s*(?:$|[,)/|]|\w+\s*:)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNegadoDespues();

    // "Vómito: no, diarrea: sí".
    [GeneratedRegex(@"^\s*[:(=?-]\s*(?:si|positiv\w*|presentes?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAfirmadoDespues();

    // "Descartar insuficiencia renal" es que hay que mirarlo; "se descarta", que no la tiene.
    [GeneratedRegex(@"\b(?:evitar|prevenir|prevencion|riesgo|vigilar|descartar|en\s+caso|\w+\s+si)\b[^,]*$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSupone();

    // "Dejó de vomitar". "Dejó de comer, vómito", no.
    [GeneratedRegex(@"\b(?:(?:dejo|dejado)\s+de|ya\s+no|ceso|cesaron|cedio|cedieron|(?:recuper(?:o|ad\w*)|curad\w*)\s+de)\s+(?:" + DeTener + @"\s+){0,6}$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexYaPaso();

    [GeneratedRegex(@"^[^,]{0,25}?(?<!\b(?:no|sin)\s)\b(?:resuelt\w*|superad\w*|curad\w*|remitio|ceso|cedio)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexResuelto();

    [GeneratedRegex(@"\b(?:vacun\w*|revacun\w*|inmuniz\w*|refuerzos?|\w+uple)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexVacuna();

    [GeneratedRegex(@"^(?:parvo|hepatitis|leptospir|coronavirus|panleuco|giardi)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSeVacuna();

    private enum Mencion { Ninguna, Descartado, Superado, Consta }

    /// <summary>Qué dice la frase de ese signo. Ante la duda, consta: se cita con sus palabras y quien lee lo juzga.</summary>
    private static Mencion Dice(string frase, Regex patron)
    {
        var mencion = Mencion.Ninguna;
        foreach (Match m in patron.Matches(frase))
        {
            var (antes, despues) = (frase[..m.Index], frase[(m.Index + m.Length)..]);
            if (RegexVacuna().IsMatch(antes) && RegexSeVacuna().IsMatch(m.Value)) continue; // "Vacuna contra parvovirus y hepatitis".
            var esta = RegexAfirmadoDespues().IsMatch(despues) ? Mencion.Consta
                : RegexSupone().IsMatch(antes) ? Mencion.Ninguna
                : RegexYaPaso().IsMatch(antes) || RegexResuelto().IsMatch(despues) ? Mencion.Superado
                : RegexNiegaLoQueSigue().IsMatch(antes) || RegexNegadoDespues().IsMatch(despues) || EnUnaListaNegada(antes, despues) ? Mencion.Descartado
                : Mencion.Consta;
            if (esta > mencion) mencion = esta;
        }
        return mencion;
    }

    private static bool EnUnaListaNegada(string antes, string despues)
    {
        var verbo = RegexVerbo().Matches(antes).LastOrDefault();
        if (verbo is not null && verbo.Groups["no"].Success && !RegexNoEsUnSigno().IsMatch(antes[(verbo.Index + verbo.Length)..])) return true;
        return antes.LastIndexOf("sin ", StringComparison.Ordinal) is >= 0 and var i && !RegexNoEsUnSigno().IsMatch(antes[i..]) && RegexListaConNi().IsMatch(despues);
    }

    /// <summary>De "vomito, no come, se desmayo", lo que habla del signo: "vomito".</summary>
    private static string Parte(string frase, Regex patron) =>
        Array.Find(frase.Split(','), p => patron.IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(p))) ?? frase;

    // ---------- Lo que cuenta para dar un fármaco ----------

    [GeneratedRegex(@"\b(?:alergi\w*|anafila\w*|hipersensib\w*|reaccion(?:es)?\s+(?:advers\w*|alergic\w*|a|al))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAlergia();

    // "Alergia al pollo, recibe meloxicam" no es alergia al meloxicam.
    [GeneratedRegex(@"\b(?:recib\w*|tom[ao]\w*|trat\w*|tuvo|usa\w*|medicad\w*|desde|control\w*|se)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexOtraCosaDeLaAlergia();

    private static readonly HashSet<string> NoNombranFarmaco =
    [
        "puedo", "puede", "podria", "dolor", "tableta", "tabletas", "comprimido", "comprimidos", "capsula", "capsulas", "pastilla", "pastillas", "suspension", "inyectable", "inyeccion", "jarabe",
        "gotas", "solucion", "ampolla", "ampollas", "crema", "tratamiento", "medicamento", "medicina", "paciente", "animal", "mascota"
    ];

    /// <summary>Lo que consta del paciente y cuenta para darle eso, primero lo que lo impide.</summary>
    /// <param name="pregunta">Lo que se quiere dar, para reconocer una alergia o una advertencia suya.</param>
    /// <param name="aine">Es un antiinflamatorio no esteroideo: se sabe qué lo impide. Con los demás decide la IA, con la lista delante.</param>
    /// <param name="tabla">Para saber qué fármaco es cada marca, en la pregunta y en las recetas.</param>
    private static List<Hallazgo> HallazgosPara(string pregunta, string? expediente, bool aine, List<DosisMedicamento> tabla)
    {
        const int minimoLetras = 5, diasCorticoide = 14, diasAine = 7, minimoSinFecha = 90, diasSinDestetar = 42;
        if (LeerExpediente(expediente) is not { } datos) return [];
        var hoy = LeerDia(datos["fechaDeHoy"]) ?? DateTime.UtcNow.AddHours(-5).Date;
        var notas = Anotaciones(datos);
        var hallazgos = new List<Hallazgo>();

        var preguntado = AsistenteIaKnowledgeCatalog.Normalizar(DosisMedicamentosService.ConGenericos(pregunta, tabla));
        var farmacos = DosisMedicamentosService.Nombrados(pregunta, tabla).Select(f => f.Farmaco).ToHashSet();
        var pedido = AsistenteIaToolsService.PalabrasNombre(pregunta).Except(AsistenteIaToolsService.PalabrasNombre(datos["paciente"]?["nombre"]?.ToString()))
            .Where(p => p.Length >= minimoLetras && !NoNombranFarmaco.Contains(p) && !PidenDosis.Contains(p) && !RellenoDosis.Contains(p) && DosisMedicamentosService.LeerEspecie(p) is null).ToHashSet();
        bool EsElMismo(string texto) => AsistenteIaToolsService.PalabrasNombre(texto).Exists(pedido.Contains) || DosisMedicamentosService.Nombrados(texto, tabla).Exists(f => farmacos.Contains(f.Farmaco));
        bool EsDeEso(string texto)
        {
            var normal = AsistenteIaKnowledgeCatalog.Normalizar(DosisMedicamentosService.ConGenericos(texto, tabla));
            return EsElMismo(texto) || (aine && RegexAntiinflamatorio().IsMatch(normal))
                || new[] { RegexBetalactamico(), RegexSulfamida() }.Any(clase => clase.IsMatch(preguntado) && clase.IsMatch(normal));
        }
        foreach (var a in Items(datos["advertenciasMedicamentosVigentes"]))
            if (a["medicamento"]?.ToString() is { Length: > 0 } medicamento && EsDeEso(medicamento))
                hallazgos.Add(new($"advertencia de {medicamento.Trim()}{(a["motivo"]?.ToString() is { Length: > 0 } motivo ? $": {Recortar(motivo)}" : string.Empty)}",
                    Patron(@"advertencia\w*|reaccion\w*|alergi\w*"), null, null, Impide: true));
        foreach (var nota in notas)
            foreach (var frase in RegexCortes().Split(nota.Texto))
            {
                var texto = AsistenteIaKnowledgeCatalog.Normalizar(frase);
                if (RegexAlergia().Match(texto) is { Success: true } alergia && Dice(texto, RegexAlergia()) == Mencion.Consta && EsDeEso(RegexOtraCosaDeLaAlergia().Split(texto[alergia.Index..])[0]))
                    hallazgos.Add(new($"«{Recortar(Parte(frase, RegexAlergia()))}»", Patron(@"alergi\w*|anafila\w*|reaccion\w*|hipersensib\w*"), nota.Fecha, nota.Orden, Impide: true));
            }

        foreach (var signo in Vigilados.Where(s => !aine || s.SinAine is not null))
        {
            DateTime? superado = null;
            var suyas = new List<(Anotacion Nota, string Frase)>();
            foreach (var nota in notas)
                foreach (var frase in RegexCortes().Split(nota.Texto))
                {
                    var mencion = Dice(AsistenteIaKnowledgeCatalog.Normalizar(frase), signo.Patron);
                    if (mencion == Mencion.Consta) suyas.Add((nota, frase));
                    // "No vomita" en la misma consulta que lo diagnosticó no lo desmiente; dos días después, sí.
                    else if (mencion != Mencion.Ninguna && nota.Fecha is { } dia && (mencion == Mencion.Superado ? dia : dia.AddDays(-1)) is var hasta && !(superado > hasta)) superado = hasta;
                }
            if (suyas.Count == 0) continue;
            // El más reciente y, si es del mismo día, el diagnóstico con su número de orden.
            var (ultima, dicho) = suyas.OrderByDescending(s => s.Nota.Fecha ?? DateTime.MinValue).ThenByDescending(s => s.Nota.EsDiagnostico).ThenByDescending(s => s.Nota.Orden is not null).First();
            if (ultima.Fecha is null ? signo.Cuenta < minimoSinFecha : (hoy - ultima.Fecha.Value).Days > signo.Cuenta) continue;
            bool impide = aine && signo.SinAine is > 0 and var dias && !(superado >= ultima.Fecha)
                && (ultima.Fecha is { } fecha ? (hoy - fecha).Days <= dias : dias == Siempre);
            hallazgos.Add(new(ultima.EsDiagnostico ? Recortar(ultima.Texto) : $"«{Recortar(Parte(dicho, signo.Patron))}»", signo.Patron, ultima.Fecha, ultima.Orden, impide, SePasa: signo.SinAine != Siempre));
        }

        // Se menciona y no se niega: muchas fichas llevan de nacimiento el día en que se registró al paciente.
        if (aine && LeerDia(datos["paciente"]?["fechaNacimiento"]) is { } nacimiento && (hoy - nacimiento).Days is >= 0 and < diasSinDestetar and var edad)
            hallazgos.Add(new($"una edad de {(edad == 1 ? "1 día" : $"{edad} días")}, y no se usa antes de las 6 semanas", Patron(@"edad|dias|semanas|cachorr\w*|gatit\w*"), null, null, Impide: false));

        // Un antiinflamatorio no va con otro ni con un corticoide, y al revés.
        bool pideCorticoide = RegexCorticoide().IsMatch(preguntado);
        if (aine || pideCorticoide)
            foreach (var (pedidoAntes, orden, fechaOrden) in Ordenes(datos).Where(o => o["anulada"] is null)
                .SelectMany(o => Items(o["pedidos"]).Select(p => (p, o["orden"]?.ToString(), LeerDia(o["fecha"])))).Concat(Items(datos["recetasSinOrden"]).Select(p => (p, (string?)null, (DateTime?)null))))
            {
                if (pedidoAntes["categoria"]?.ToString() is not ("Recetado" or "Aplicado en consulta" or "Receta sin orden") || pedidoAntes["nombre"]?.ToString() is not { Length: > 0 } nombre) continue;
                var texto = AsistenteIaKnowledgeCatalog.Normalizar(DosisMedicamentosService.ConGenericos(nombre, tabla));
                bool corticoide = aine && RegexCorticoide().IsMatch(texto);
                if (RegexUsoLocal().IsMatch(texto) || !(corticoide || (RegexAntiinflamatorio().IsMatch(texto) && !EsElMismo(nombre)))) continue;
                var dia = LeerDia(pedidoAntes["fecha"]) ?? fechaOrden;
                if (dia is null || (hoy - dia.Value).Days > (corticoide ? diasCorticoide : diasAine)) continue;
                hallazgos.Add(new($"{Recortar(nombre)}, que no se combina: comprueba si aún lo toma",
                    Patron($@"{string.Join('|', DosisMedicamentosService.Nombrados(nombre, tabla).Select(f => f.Farmaco).Append(nombre).Select(n => Regex.Escape(AsistenteIaToolsService.PalabrasNombre(n).FirstOrDefault() ?? "corticoide")))}|{(corticoide ? @"corticoide\w*|corticosteroide\w*" : @"antiinflamatorio\w*|aines?")}"), dia, orden, Impide: false));
            }
        return hallazgos.DistinctBy(h => h.ToString()).OrderByDescending(h => h.Impide).ToList();
    }

    private static string Recortar(string texto)
    {
        texto = texto.Trim(' ', ',', ':', '-');
        if (texto.Length <= MaxDato) return texto;
        int corte = texto.LastIndexOf(' ', MaxDato);
        return $"{texto[..(corte > 0 ? corte : MaxDato)]}…";
    }

    private static string Enumerar(IEnumerable<Hallazgo> hallazgos) => string.Join("; ", hallazgos.Take(MaxHallazgos));

    [GeneratedRegex(@"\b(?:si|evit\w*|cuando|en\s+casos?|no\s+se\s+usa|no\s+usar|riesgos?|pued[ea]n?|podria\w*|caus\w*|provoc\w*|vigil\w*|excepto|salvo|contraindicad[oa]\s+(?:con|en|si))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexEnGeneralOSi();

    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    private static bool DiceElDia(string texto, DateTime dia) =>
        new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "dd/MM" }.Any(f => texto.Contains(dia.ToString(f, CultureInfo.InvariantCulture), StringComparison.Ordinal))
        || texto.Contains($"{dia.Day} de {Meses[dia.Month - 1]}", StringComparison.OrdinalIgnoreCase);

    /// <summary>La respuesta dice que eso le consta al paciente. "Evita su uso si hay problemas gastrointestinales" vale para cualquiera y no cuenta.</summary>
    private static bool Cita(string? texto, Hallazgo hallazgo)
    {
        foreach (var frase in RegexCortes().Split(texto ?? string.Empty))
        {
            var normal = AsistenteIaKnowledgeCatalog.Normalizar(frase);
            if (hallazgo.Patron.Match(normal) is { Success: true } m
                && ((hallazgo.Fecha is { } dia && DiceElDia(frase, dia)) || !RegexEnGeneralOSi().IsMatch(normal[..m.Index]))) return true;
        }
        return false;
    }

    [GeneratedRegex(@"^\s*(?:\*\*[^*\n]+\*\*:\s*)?(?:\*\*)?no\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexEmpiezaPorNo();

    // "No hay contraindicaciones" y "LUNA no tiene alergias: son 3 mg" lo dan. "No hay que dárselo", no.
    [GeneratedRegex(@"^\W*(?:\w+\W+){0,4}?no\s+(?:(?:se|le)\s+)*(?:hay|existen?|constan?|veo|encuentro|tiene|presenta|registra|muestra|padece|sufre|observan?|aprecian?|figuran?)\b(?!\s+(?:que|sentido|caso|indicad[oa]|indicaci[oó]n)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNadaLoImpide();

    private static bool LoNiega(string texto) => (RegexNiegaFarmaco().IsMatch(texto) || RegexEmpiezaPorNo().IsMatch(texto)) && !RegexNadaLoImpide().IsMatch(texto);

    /// <summary>La respuesta da un antiinflamatorio, lo haya nombrado la pregunta o no.</summary>
    private static bool DaUnAine(string texto) =>
        !LoNiega(texto) && Array.Exists(texto.Split('\n'), l => EsAntiinflamatorio(l) && RegexDosisMg().IsMatch(l));

    /// <summary>Lo que la respuesta tenía que decir y no dice. Si ya niega el fármaco por uno de ellos, basta con ese.</summary>
    private static List<Hallazgo> Callados(string texto, List<Hallazgo> hallazgos)
    {
        bool niega = LoNiega(texto), daDosis = !niega && RegexDosisMg().IsMatch(texto);
        if (niega && hallazgos.Exists(h => h.Impide && Cita(texto, h))) return [];
        return hallazgos.FindAll(h => (h.Impide || daDosis) && !Cita(texto, h));
    }

    private static string EmpezarPorNo(List<Hallazgo> impiden, bool aine) =>
        $"empieza por 'No', cítalo con su fecha y di en una frase qué clase de {(aine ? "analgésico" : "fármaco")} usar en su lugar, sin cifras."
        + (impiden.TrueForAll(h => h.SePasa) ? " La dosis del que preguntó, solo para cuando esté resuelto." : " No des la dosis del que preguntó.");

    /// <summary>Lo que consta, ya buscado y con su fecha: a la IA solo le queda decirlo.</summary>
    /// <param name="sabidos">Los que el usuario ya nombró o se le acaban de decir.</param>
    private static string InstruccionHallazgos(List<Hallazgo> hallazgos, List<Hallazgo> sabidos, bool aine)
    {
        var impiden = hallazgos.FindAll(h => h.Impide);
        var otros = hallazgos.FindAll(h => !h.Impide);
        return (impiden.Count > 0 ? $" En su expediente consta {Enumerar(impiden)}, que contraindica {(aine ? "un antiinflamatorio no esteroideo" : "ese fármaco")}: {EmpezarPorNo(impiden, aine)}" : string.Empty)
            + (otros.Count == 0 || (aine && impiden.Count > 0) ? string.Empty
                : aine ? $" En su expediente consta {Enumerar(otros)}: después de la dosis, dilo con su fecha en una frase, como algo que hay que valorar antes de darlo."
                : $" Consta en su expediente: {Enumerar(otros)}. Cita con su fecha solo lo que contraindique el fármaco; lo demás no lo nombres.")
            + (sabidos.Count > 0 ? $" Consta {Enumerar(sabidos)}, y el usuario ya lo sabe: tenlo en cuenta al contestar, sin repetírselo." : string.Empty);
    }

    // "Si está estable" no es un sí.
    [GeneratedRegex(@"^\s*(?<nombre>\*\*[^*\n]+\*\*:\s*)?(?:\*\*)?(?:sí\b|si(?=\s*[,.:;]))(?:\*\*)?\s*[,.:;]*\s*(?<resto>\w?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexEmpiezaPorSi();

    /// <summary>Último recurso, si la IA lo sigue callando: lo dice el código.</summary>
    private static string DecirHallazgos(string texto, List<Hallazgo> callados)
    {
        if (callados.Count == 0) return texto;
        var impiden = callados.FindAll(h => h.Impide);
        return impiden.Count > 0
            // "No se recomienda. Sí: 3 mg" se contradice.
            ? $"**Ojo:** en su expediente consta {Enumerar(impiden)}, y con eso no se recomienda.{(impiden.TrueForAll(h => h.SePasa) && RegexDosisMg().IsMatch(texto) && !LoNiega(texto) ? " Solo cuando esté resuelto:" : string.Empty)}\n\n{RegexEmpiezaPorSi().Replace(texto, m => $"{m.Groups["nombre"].Value}{m.Groups["resto"].Value.ToUpperInvariant()}", 1)}".TrimEnd()
            : $"{texto}\n\nValora antes que en su expediente consta {Enumerar(callados)}.";
    }

    // ---------- Peso con que se calcula ----------

    /// <summary>
    /// El peso con que se calcula: el último que dijo el usuario hablando de ese paciente o, si no dijo ninguno, el más reciente del
    /// expediente. Lo elegía la IA, y puede haber varios muy distintos.
    /// </summary>
    private static (decimal Kilos, DateTime? Fecha)? PesoDelPaciente(string? expediente, IEnumerable<string> dichoDelCaso)
    {
        if (LeerExpediente(expediente) is not { } datos) return null;
        var especie = DosisMedicamentosService.LeerEspecie(datos["paciente"]?["especie"]?.ToString());
        foreach (var dicho in dichoDelCaso.Reverse())
            // "Para un gato de 4 kg" en medio de la conversación es de otro animal.
            if (!RegexCasoGeneral().IsMatch(dicho) && DosisMedicamentosService.LeerPesos(dicho) is [var dichos] && DosisMedicamentosService.EsPesoPosible(dichos, especie)) return (dichos, null);
        foreach (var c in Consultas(datos).OrderByDescending(c => LeerDia(c["fecha"]) ?? DateTime.MinValue))
            if (LeerNumero(c["pesoKg"]) is { } kilos && DosisMedicamentosService.EsPesoPosible(kilos, especie)) return (kilos, LeerDia(c["fecha"]));
        return null;
    }

    /// <summary>Un gato con 50 kg registrados: con ese peso saldría una dosis diez veces mayor.</summary>
    private static string? PesoImposible(string? expediente)
    {
        if (LeerExpediente(expediente) is not { } datos || DosisMedicamentosService.LeerEspecie(datos["paciente"]?["especie"]?.ToString()) is not { } especie) return null;
        var ultimo = Consultas(datos).Where(c => LeerNumero(c["pesoKg"]) is > 0m).MaxBy(c => LeerDia(c["fecha"]) ?? DateTime.MinValue);
        return ultimo is not null && LeerNumero(ultimo["pesoKg"]) is { } kilos && !DosisMedicamentosService.EsPesoPosible(kilos, especie)
            ? $"{PesoEscrito(kilos, LeerDia(ultimo["fecha"]))}, que no puede ser el de un {DosisMedicamentosService.NombreEspecie(especie)}" : null;
    }

    /// <summary>Lo que dijo el usuario desde que se abrió ese expediente: antes podía hablar de otro animal.</summary>
    private static IEnumerable<string> DichoDelCaso(List<MensajeRow> filas, string? expediente)
    {
        static string? Nhcl(string? datos) => LeerExpediente(datos)?["paciente"]?["nhcl"]?.ToString();
        var paciente = Nhcl(expediente);
        int desde = filas.FindLastIndex(f => f.Rol == "user");
        for (int i = desde - 1; i > 0; i--)
        {
            if (filas[i].Rol != "tool" || filas[i].ToolName != HistorialPaciente) continue;
            if (paciente is null || Nhcl(filas[i].Contenido) != paciente) break;
            desde = Math.Max(0, filas.FindLastIndex(i, f => f.Rol == "user"));
        }
        return filas.Skip(Math.Max(0, desde)).Where(f => f.Rol == "user").Select(f => f.Contenido ?? string.Empty);
    }

    private static string PesoEscrito(decimal kilos, DateTime? fecha) =>
        $"{DosisMedicamentosService.EscribirNumero(kilos)} kg{(fecha is { } dia ? $", {(kilos == 1m ? "registrado" : "registrados")} el {dia:dd/MM/yyyy}" : string.Empty)}";

    /// <summary>"Para 15 kg, registrados el 16/12/2026": quien lee tiene que poder ver que se usó un peso viejo o mal escrito.</summary>
    private static string DecirPeso(string texto, decimal kilos, DateTime? fecha)
    {
        if (!Cifras(texto).Exists(c => c.EsCantidad && !c.PorKilo)) return texto; // No hay nada calculado.
        var dicho = Regex.Match(texto, $@"(?<![\d.,/])0*{Regex.Escape(kilos.ToString("0.####", CultureInfo.InvariantCulture)).Replace(@"\.", "[.,]")}(?:[.,]0+)?\s*(?:kg|kilos?)\b(?!\s*(?:[=×·/+]|\*(?!\*)|x\s))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (dicho.Success && (fecha is not { } dia || DiceElDia(texto, dia))) return texto;
        if (!dicho.Success) return $"{texto}\n\nCalculada para {PesoEscrito(kilos, fecha)}.";
        int fin = dicho.Index + dicho.Length;
        bool sigue = fin + 1 < texto.Length && texto[fin] == ' ' && (char.IsLetterOrDigit(texto[fin + 1]) || texto[fin + 1] == '*');
        return $"{texto[..dicho.Index]}{PesoEscrito(kilos, fecha)}{(sigue ? "," : string.Empty)}{texto[fin..]}";
    }

    // ---------- Resúmenes y fechas ----------

    [GeneratedRegex(@"\b(?:resum\w*|analiza\w*|analisis\s+(?:clinico|completo|general|del?)|historial|expediente|cronolog\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideHistorial();

    [GeneratedRegex(@"\b(?:vacun\w*|desparasit\w*|recet\w*|medic\w*|dosis|exame\w*|laborator\w*|sangre|orina|radiogr\w*|ecogr\w*|resultados?|alergi\w*|pes[ao]\w*|cirug\w*|orden(?:es)?|consulta|atencion|visita|ultim[oa]s?|hoy|ayer|semana|mes|cuant\w*|donde|como|abr\w*|quien|duen[oa]\w*|tutor\w*|propietari\w*|nombre|raza|edad|anos|telefono|correo)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSoloUnaParte();

    // No dicen de qué enfermedad se trata.
    private static readonly HashSet<string> PalabrasDeCualquierDiagnostico =
        ["aguda", "agudo", "cronica", "cronico", "leve", "moderada", "severa", "severo", "grave", "enfermedad", "sindrome", "insuficiencia", "glandula", "glandulas", "derecha", "derecho", "izquierda", "izquierdo", "bilateral", "paciente", "sano", "sana"];

    // Aquí hace falta la palabra que sigue: "fractura" no dice de qué.
    private static readonly HashSet<string> PalabrasQuePidenOtra = ["fractura", "luxacion", "hernia", "herida", "infeccion", "tumor", "masa", "quiste", "cuerpo", "ruptura", "lesion", "obstruccion", "inflamacion"];

    /// <summary>
    /// Diagnósticos que el resumen no nombra. De doce atenciones contó tres y dejó fuera una gastritis aguda, sin decir que había más.
    /// </summary>
    private static string? DiagnosticosOmitidos(string texto, string pregunta, string? expediente)
    {
        const int minimoLetras = 4, maximo = 8;
        var pedida = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        if (texto.Contains("BORRADOR", StringComparison.Ordinal) || !RegexPideHistorial().IsMatch(pedida) || RegexSoloUnaParte().IsMatch(pedida)) return null;
        if (LeerExpediente(expediente) is not { } datos || datos["ordenSolicitada"] is not null || datos["periodoDelDetalle"] is not null) return null;

        var dichas = AsistenteIaToolsService.PalabrasNombre(texto).Where(p => p.Length >= minimoLetras).ToHashSet();
        bool Nombrada(string palabra) => dichas.Contains(palabra) || dichas.Any(d => AsistenteIaToolsService.Parecido(palabra, d) > 0);
        var omitidos = Diagnosticos(datos, conLinea: false).OrderByDescending(d => d.Fecha ?? DateTime.MinValue)
            .Select(d => (Diagnostico: d, Palabras: AsistenteIaToolsService.PalabrasNombre(d.Texto).Where(p => p.Length >= minimoLetras && !PalabrasDeCualquierDiagnostico.Contains(p)).ToList()))
            .Where(d => d.Palabras.Count > 0 && !d.Palabras.Take(PalabrasQuePidenOtra.Contains(d.Palabras[0]) ? 2 : 1).All(Nombrada))
            .DistinctBy(d => string.Join(' ', d.Palabras)).Select(d => $"{Recortar(d.Diagnostico.Texto)}{(d.Diagnostico.Fecha is { } dia ? $" ({dia:dd/MM/yyyy})" : string.Empty)}").ToList();
        if (omitidos.Count == 0) return null;
        return $"**{(omitidos.Count == 1 ? "También consta" : "También constan")}:** {string.Join(", ", omitidos.Take(maximo))}{(omitidos.Count > maximo ? $" y {omitidos.Count - maximo} más" : string.Empty)}.";
    }

    [GeneratedRegex(@"(?<![\d/=\-])(?<a>(?:19|20)\d{2})-(?<m>0[1-9]|1[0-2])-(?<d>0[1-9]|[12]\d|3[01])(?![\d\-]|T\d)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexFechaIso();

    /// <summary>Los datos llevan 2026-12-22 y así las copiaba la IA.</summary>
    private static string FechasLegibles(string texto) => RegexFechaIso().Replace(texto, "${d}/${m}/${a}");
}
