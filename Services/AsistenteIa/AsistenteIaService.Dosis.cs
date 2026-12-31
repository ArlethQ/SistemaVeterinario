using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>
/// Con dosis en la tabla, el asistente no da ninguna otra. Las preguntas sencillas las contesta el código, sin gastar
/// en IA, y en las demás se comprueba cada cifra antes de mostrar la respuesta.
/// </summary>
public sealed partial class AsistenteIaService
{
    private const int MaxDosisDirectas = 5;
    private const string SinDosisRegistrada = "No tengo una dosis registrada para eso.";
    private const string DosisQuitada = "Quité una dosis que no está en la tabla de dosis.";
    private const string CuidadoConAine = "No se usa con vómito, deshidratación, úlcera, enfermedad renal, hepática o cardíaca, en gestación, ni junto con otro antiinflamatorio o un corticoide.";

    private const string InstruccionDosis =
        " Las cifras salen solo de `consultar_dosis`. Si el fármaco no tiene dosis registrada, dilo y no des ninguna, pero sí contesta si se puede usar y por qué.";

    /// <param name="Uso">"Alergia", si dijo para qué: solo se dan las de ese uso.</param>
    private sealed record PedidoDosis(string Farmaco, string Especie, decimal? Peso, PresentacionFarmaco? Presentacion, List<string> Uso);

    private static readonly HashSet<string> PidenDosis = ["dosis", "dosificacion", "cuanto", "cuanta", "cuantos", "cuantas", "mg", "ml", "cc", "miligramos", "mililitros"];

    // Con cualquier otra palabra ("preñada", "con diarrea", "cachorro") que no sea uno de sus usos hay algo que valorar y contesta la IA.
    private static readonly HashSet<string> RellenoDosis =
    [
        "de", "del", "la", "las", "el", "los", "un", "una", "en", "para", "por", "que", "cual", "cuales", "es", "son", "y", "e", "a", "al", "si", "se", "le", "me",
        "da", "doy", "dar", "darle", "pongo", "poner", "ponerle", "aplico", "toca", "tiene", "pesa", "peso", "dame", "dime", "puedes", "hola", "oye", "favor", "porfa",
        "porfavor", "pls", "necesito", "quiero", "saber", "entonces", "seria", "recomendada", "usual", "normal", "correcta", "macho", "hembra", "con", "tratar", "contra",
        "cada", "dan", "kg", "kilo", "kilos", "ayudame", "ayudas", "indicame", "gracias"
    ];

    /// <summary>"Dosis de meloxicam para un perro de 10 kg" y, después, "¿y para gato?", "de 1,5 mg/ml" o "para el dolor". Null si dice algo más.</summary>
    private static PedidoDosis? LeerPedidoDosis(string texto, PedidoDosis? anterior, List<DosisMedicamento> dosis)
    {
        var nombrados = DosisMedicamentosService.Nombrados(texto, dosis);
        var especie = DosisMedicamentosService.LeerEspecie(texto);
        var pesos = DosisMedicamentosService.LeerPesos(texto);
        var presentacion = DosisMedicamentosService.LeerPresentacion(texto);
        if (nombrados.Count > 1 || pesos.Count > 1 || pesos.Exists(p => !DosisMedicamentosService.EsPesoPosible(p))) return null;

        var palabras = AsistenteIaToolsService.PalabrasNombre(DosisMedicamentosService.SinPesoNiPresentacion(texto));
        bool EsEspecie(string p) => DosisMedicamentosService.LeerEspecie(p) is not null && !p.StartsWith("cachorr", StringComparison.Ordinal);
        var uso = palabras.Where(p => !PidenDosis.Contains(p) && !RellenoDosis.Contains(p) && !(especie is not null && EsEspecie(p)) && !nombrados.Exists(n => n.Palabras.Contains(p))).ToList();
        if (nombrados.Count == 0 && (anterior is null || (especie is null && pesos.Count == 0 && presentacion is null && uso.Count == 0))) return null;
        if (anterior is null && (especie is null || (pesos.Count == 0 && !palabras.Exists(PidenDosis.Contains)))) return null;

        var farmaco = nombrados.Count == 1 ? nombrados[0].Farmaco : anterior!.Farmaco;
        especie ??= anterior!.Especie;
        if (uso.Count > 0 && DosisMedicamentosService.ParaEseUso(uso, dosis.Where(d => d.Farmaco == farmaco && d.Especie == especie)).Count == 0) return null;
        if (pesos.Exists(p => !DosisMedicamentosService.EsPesoPosible(p, especie))) return null;
        // El peso y el producto de antes ya no valen si ahora es otro animal u otro medicamento.
        return new PedidoDosis(farmaco, especie, pesos.Count == 1 ? pesos[0] : especie == anterior?.Especie ? anterior.Peso : null,
            presentacion ?? (farmaco == anterior?.Farmaco ? anterior.Presentacion : null), uso.Count > 0 ? uso : anterior?.Uso ?? []);
    }

    /// <summary>La respuesta a una pregunta de dosis sin nada más que valorar, con las cifras tal como están en la tabla.</summary>
    private static (string? Texto, List<DosisConsultada> Dosis) ResponderDosis(IEnumerable<string> preguntas, List<DosisMedicamento> dosis)
    {
        PedidoDosis? pedido = null;
        foreach (var pregunta in preguntas) pedido = LeerPedidoDosis(pregunta, pedido, dosis);
        if (pedido is null) return (null, []);

        var (suyas, aviso) = DosisMedicamentosService.Buscar(pedido.Farmaco, pedido.Especie, pedido.Peso, dosis);
        if (aviso is not null) return (aviso, []);
        if (DosisMedicamentosService.ParaEseUso(pedido.Uso, suyas) is { Count: > 0 } deEseUso) suyas = deEseUso;
        var consultadas = DosisMedicamentosService.Escribir(suyas.Take(MaxDosisDirectas), pedido.Peso, pedido.Presentacion);
        var lineas = new List<string>
        {
            $"**{pedido.Farmaco}** para {DosisMedicamentosService.NombreEspecie(pedido.Especie)}{(pedido.Peso is { } kilos ? $" de {DosisMedicamentosService.EscribirNumero(kilos)} kg" : string.Empty)}:"
        };
        lineas.AddRange(consultadas.Select(c => $"- **{c.Dosis.Indicacion}**{(c.FuentesDistintas ? $" ({c.Dosis.TipoFuente})" : string.Empty)}: {c.Texto}"));
        if (suyas.Count > consultadas.Count) lineas.Add($"\nHay {suyas.Count - consultadas.Count} más, según para qué sea. Dime para qué la necesitas.");
        else if (pedido.Peso is null && suyas.Exists(d => d.Unidad.Contains("/kg", StringComparison.Ordinal))) lineas.Add("\nDime el peso y te digo la cantidad.");
        if (EsAntiinflamatorio(pedido.Farmaco)) lineas.Add($"\n{CuidadoConAine}");
        return (string.Join('\n', lineas), consultadas);
    }

    // "¿Por qué no?" después de negarlo: basta con explicarlo.
    [GeneratedRegex(@"^\W*(?:(?:y|pero|entonces)\W+)?(?:por\s*qu[eé]|a\s+qu[eé]\s+se\s+debe)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideElMotivo();

    /// <summary>Pregunta cuánto se da de algo, con su nombre o sin él: antes de contestar hay que mirar las registradas.</summary>
    private static bool PreguntaPorDosis(string pregunta, string? anterior, bool nombraFarmaco) =>
        (PreguntaPorUnFarmaco(pregunta, anterior) && !RegexPideElMotivo().IsMatch(pregunta))
        || (nombraFarmaco && !SoloPreguntaPorUnProducto(pregunta) && !RegexPreguntaPorDatos().IsMatch(pregunta)
            && (DosisMedicamentosService.LeerPesos(pregunta).Count > 0 || AsistenteIaToolsService.PalabrasNombre(pregunta).Exists(PidenDosis.Contains)));

    /// <summary>
    /// La especie, el peso y el producto los pone el código cuando constan: la IA podía enviar los de otro animal o suponerlos.
    /// </summary>
    /// <param name="dicho">Toda la conversación, con los datos consultados.</param>
    /// <param name="expediente">Datos del paciente que tiene delante, si hay uno.</param>
    /// <param name="peso">El de ese paciente, si se sabe.</param>
    private static string AjustarConsultaDeDosis(string argumentos, string pregunta, string dichoUsuario, string dicho, string? expediente, decimal? peso)
    {
        JsonObject? datos;
        try { datos = LeerObjeto(argumentos); }
        catch (JsonException) { return argumentos; }
        if (datos is null) return argumentos;

        var numeros = new Lazy<HashSet<decimal>>(() => RegexNumeroSuelto().Matches(dicho).Select(m => DosisMedicamentosService.LeerDecimales(m.Value))
            .Concat(DosisMedicamentosService.LeerPesos(dichoUsuario)).ToHashSet());

        var registrada = EspecieDelExpediente(expediente);
        var delPaciente = DosisMedicamentosService.LeerEspecie(registrada);
        var preguntada = DosisMedicamentosService.LeerEspecie(pregunta);
        if ((preguntada ?? delPaciente) is { } especie) datos["especie"] = DosisMedicamentosService.NombreEspecie(especie);
        else if (!string.IsNullOrWhiteSpace(registrada)) datos["especie"] = "otra"; // Un conejo: las dosis son de perros y gatos.
        else if (DosisMedicamentosService.LeerEspecie(datos["especie"]?.ToString()) is { } enviada && !DosisMedicamentosService.NombraEspecie(dicho, enviada)) datos.Remove("especie");

        var pesos = DosisMedicamentosService.LeerPesos(pregunta);
        bool otroAnimal = preguntada is not null && delPaciente is not null && preguntada != delPaciente;
        if (pesos.Count == 1) datos["peso"] = pesos[0];
        else if (pesos.Count == 0 && !otroAnimal && peso is not null) datos["peso"] = peso;
        else if (datos["peso"]?.ToString() is { } enviado && (otroAnimal || !decimal.TryParse(enviado, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var kilos) || !numeros.Value.Contains(kilos))) datos.Remove("peso");

        if (DosisMedicamentosService.LeerPresentacion(pregunta) is not null) datos["presentacion"] = pregunta;
        else if (datos["presentacion"]?.ToString() is { } producto
            && !RegexNumeroSuelto().Matches(producto).All(m => numeros.Value.Contains(DosisMedicamentosService.LeerDecimales(m.Value)))) datos.Remove("presentacion");
        return datos.ToJsonString(JsonLegible);
    }

    /// <summary>Los fármacos de la pregunta los pone el código: la IA podía pedir la amoxicilina sola si se preguntó por la combinada.</summary>
    private static string PedirNombrados(string argumentos, List<string> nombrados)
    {
        try
        {
            if (LeerObjeto(argumentos) is not { } datos) return argumentos;
            var propios = nombrados.ConvertAll(DosisMedicamento.EnPalabras);
            var otros = (datos["farmacos"] as JsonArray ?? []).Select(f => f?.ToString() ?? string.Empty)
                .Where(f => DosisMedicamento.EnPalabras(f) is { Count: > 0 } palabras && !propios.Exists(p => palabras.TrueForAll(p.Contains)));
            datos["farmacos"] = new JsonArray([.. nombrados.Concat(otros).Select(f => JsonValue.Create(f))]);
            return datos.ToJsonString(JsonLegible);
        }
        catch (JsonException) { return argumentos; }
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex RegexNumeroSuelto();

    private static string? EspecieDelExpediente(string? expediente)
    {
        if (string.IsNullOrWhiteSpace(expediente)) return null;
        try { return JsonNode.Parse(expediente)?["paciente"]?["especie"]?.ToString(); }
        catch (JsonException) { return null; }
    }

    // ---------- Comprobación de lo que escribe la IA ----------

    [GeneratedRegex(@"(?<![\p{L}\d.,/])(?<a>\d+(?:[.,]\d+)?)(?:\s*(?:-|–|—|a|y|o|hasta)\s*(?<b>\d+(?:[.,]\d+)?))?\s*(?<u>mg|mcg|µg|μg|ug|gr?|gramos?|miligramos?|microgramos?|u\.?i\.?|iu|unidades|meq|ml|cc|mililitros?|tab(?:leta)?s?|comprimidos?|c[áa]psulas?|pastillas?|gotas?|veces(?=\s+la\s+dosis))(?!\p{L})(?<kg>\s*(?:/|por|x)\s*(?:cada\s+)?(?:kg|kilos?|kilogramos?)\b)?(?<conc>\s*/\s*(?:\d+\s*)?(?:ml|dl|l|cc|tab\w*|comprimidos?|c[áa]psulas?)\b)?(?:\s*(?:/|al|por|cada)\s*(?:(?<dia>d[ií]a)|(?<h>h(?:ora)?)|(?<min>min(?:uto)?))\b|\s+(?<dia>diari[oa]s?)\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCifra();

    // "Cada 12 h", "repetir a las 12 semanas"; "dos veces al día" y "dividido en 2 tomas" son lo mismo que cada 12 h.
    [GeneratedRegex(@"\b(?:cada|repet\w*\s+(?:a\s+l[oa]s|al))\s+(?:(?<a>\d+)(?:\s*(?:a|-|–|o|u|y)\s*(?<b>\d+))?\s*)?(?<p>min(?:utos?)?|h(?:rs?|s|oras?)?|d[ií]as?|semanas?|mes(?:es)?)\b|\b(?:(?<w>[1-3])\s*(?:a|o|-|–)\s*)?(?<v>una|dos|tres|cuatro|[1-4])\s+(?:sola\s+)?(?:vez|veces|tomas?)\s+(?:al|por|a\s+la)\s+(?<p>d[ií]a|semana|mes)\b|\bdividid[oa]s?\s+en\s+(?<v>dos|tres|[2-4])(?:\s*(?:o|a)\s*(?<w>[2-4]))?\b|\ben\s+(?<v>[1-4])\s+o\s+(?<w>[2-4])\s+tomas\b|(?<medio>\bd[ií]a\s+por\s+medio\b|\bd[ií]as\s+alternos\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexIntervalo();

    [GeneratedRegex(@"(?<va>\b(?:durante|por|hasta|m[aá]ximo|m[ií]nimo|al\s+menos)\s+(?:de\s+|los\s+|unos\s+)?)?\b(?<a>\d+)(?:\s*(?:a|-|–|o|ó|u|y)\s*(?<b>\d+))?\s*(?<p>d[ií]as?|semanas?|mes(?:es)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexTiempoTratamiento();

    [GeneratedRegex(@"\b(?:(?<O>oral(?:es|mente)?|v\.?\s?o\.?|(?:por|en)\s+(?:la\s+)?boca)|(?<S>s\.?c\.?|subcut[aá]ne\w*)|(?<M>i\.?m\.?|intramuscular\w*)|(?<V>(?<!(?:grado|estadio|fase|clase|etapa|tipo)\s)i\.?v\.?|intraven\w*|endoven\w*)|(?<R>rectal\w*)|(?<T>t[oó]pic\w*|transd[eé]rmic\w*)|(?<E>epidural\w*)|(?<H>inhala\w*|nebuliza\w*))(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexVia();

    private const string Intervalo = "cada", Duracion = "durante", Plazo = "plazo";

    /// <param name="Unidad">mg, UI, mEq, ml, gota o tableta; <see cref="Intervalo"/>, en horas; <see cref="Duracion"/> del tratamiento o cualquier otro <see cref="Plazo"/>, en días.</param>
    /// <param name="Ritmo">"día", "h" o "min"; vacío si es lo que se da de una vez. Null si no importa.</param>
    /// <param name="Extremos">Uno, o los dos de "0,1 a 0,2 mg/kg".</param>
    private sealed record CifraDosis(string Unidad, bool PorKilo, bool EnGramos, string? Ritmo, NumeroEscrito[] Extremos)
    {
        public bool EsCantidad => Unidad is not (Intervalo or Duracion or Plazo);
    }

    /// <summary>"1.500" puede ser 1,5 o 1500: valen los dos.</summary>
    private readonly record struct NumeroEscrito(decimal Valor, bool TambienEnMiles = false)
    {
        public bool Es(NumeroEscrito otro) => Cerca(Valor, otro.Valor) || (TambienEnMiles && Cerca(Valor * 1000m, otro.Valor)) || (otro.TambienEnMiles && Cerca(Valor, otro.Valor * 1000m));

        private static bool Cerca(decimal a, decimal b)
        {
            const decimal redondeo = 0.015m;
            return Math.Abs(a - b) <= Math.Max(a, b) * redondeo;
        }
    }

    private static List<CifraDosis> Cifras(string texto)
    {
        texto = texto.Replace("*", string.Empty);
        var cifras = new List<CifraDosis>();
        foreach (Match m in RegexCifra().Matches(texto))
        {
            if (m.Groups["conc"].Success) continue; // "1,5 mg/ml" es lo que trae el producto y "90 mg/dl", un examen.
            var (unidad, factor) = m.Groups["u"].Value.ToLowerInvariant().Replace(".", string.Empty) switch
            {
                "mg" or "miligramo" or "miligramos" => ("mg", 1m),
                "mcg" or "ug" or "µg" or "μg" or "microgramo" or "microgramos" => ("mg", 0.001m),
                "g" or "gr" or "gramo" or "gramos" => ("mg", 1000m),
                "ui" or "iu" or "unidades" => ("UI", 1m),
                "meq" => ("mEq", 1m),
                "ml" or "cc" or "mililitro" or "mililitros" => ("ml", 1m),
                "gota" or "gotas" => ("gota", 1m),
                "veces" => ("veces", 1m),
                _ => ("tableta", 1m)
            };
            var ritmo = m.Groups["dia"].Success ? "día" : m.Groups["h"].Success ? "h" : m.Groups["min"].Success ? "min" : string.Empty;
            cifras.Add(new(unidad, m.Groups["kg"].Success, factor == 1000m, ritmo,
                Escritos(m, "a", "b").Select(n => new NumeroEscrito(DosisMedicamentosService.LeerDecimales(n) * factor, DosisMedicamentosService.EnMiles(n))).ToArray()));
        }
        foreach (Match m in RegexIntervalo().Matches(texto))
        {
            const decimal diaPorMedio = 48m;
            decimal periodo = Horas(m.Groups["p"].Value);
            var horas = m.Groups["medio"].Success ? [diaPorMedio]
                : m.Groups["v"].Success ? Escritos(m, "v", "w").Select(n => periodo / (n.ToLowerInvariant() switch { "una" => 1m, "dos" => 2m, "tres" => 3m, "cuatro" => 4m, _ => decimal.Parse(n) }))
                : m.Groups["a"].Success ? Escritos(m, "a", "b").Select(n => periodo * decimal.Parse(n)) : [periodo];
            cifras.Add(new(Intervalo, false, false, null, horas.Select(h => new NumeroEscrito(h)).ToArray()));
        }
        foreach (Match m in RegexTiempoTratamiento().Matches(texto))
            cifras.Add(new(m.Groups["va"].Success ? Duracion : Plazo, false, false, null,
                Escritos(m, "a", "b").Select(n => new NumeroEscrito(Horas(m.Groups["p"].Value) / 24m * decimal.Parse(n))).ToArray()));
        return cifras;

        static IEnumerable<string> Escritos(Match m, params string[] grupos) => grupos.Select(g => m.Groups[g]).Where(g => g.Success).Select(g => g.Value);
        static decimal Horas(string periodo) => periodo.ToLowerInvariant() is { Length: > 0 } p
            ? p[0] switch { 'h' => 1m, 's' => 168m, 'm' => p.StartsWith("mi", StringComparison.Ordinal) ? 1m / 60m : 720m, _ => 24m } : 24m;
    }

    private static HashSet<string> Vias(string texto) =>
        RegexVia().Matches(texto).Select(m => ((string[])["O", "S", "M", "V", "R", "T", "E", "H"]).First(g => m.Groups[g].Success)).ToHashSet();

    /// <summary>Todo lo que dice la cifra está entre las conocidas: de "5 a 10 mg/kg", los dos extremos.</summary>
    /// <param name="unaVezAlDia">Las conocidas se dan una vez al día: entonces "4 mg/kg/día" es lo mismo que 4 mg/kg. En dos tomas sería el doble.</param>
    private static bool Consta(CifraDosis cifra, List<CifraDosis> conocidas, bool unaVezAlDia = false)
    {
        var suyas = conocidas.Where(c => (c.Unidad == cifra.Unidad || (cifra.Unidad == Duracion && c.Unidad == Plazo)) && c.PorKilo == cifra.PorKilo
            && (c.Ritmo is null || cifra.Ritmo is null || c.Ritmo == cifra.Ritmo || (unaVezAlDia && c.Ritmo is "" or "día" && cifra.Ritmo is "" or "día"))).ToList();
        return Array.TrueForAll(cifra.Extremos, n => suyas.Exists(c => c.Extremos.Any(n.Es)));
    }

    /// <summary>Lo que dice una dosis registrada o su nota: cantidades, cada cuánto, cuánto dura y por dónde (vacío si no se sabe).</summary>
    /// <param name="Nota">Cifras de la nota: "repetir a los 14 días" también es cada cuánto se da.</param>
    /// <param name="Nombra">Medicamentos con los que va: "junto con medetomidina 40 µg/kg".</param>
    private sealed record FilaRegistrada(string Farmaco, string Especie, List<CifraDosis> Cifras, List<CifraDosis> Nota, HashSet<string> Vias, HashSet<string> Nombra)
    {
        private readonly bool _unaVezAlDia = Cifras.Exists(c => c.Unidad == Intervalo && c.Extremos.Any(n => n.Valor == 24m));

        public bool Tiene(CifraDosis c) => Consta(c, Cifras, _unaVezAlDia) || (c.Unidad == Intervalo && Consta(c, Nota));
    }

    /// <summary>Con qué se compara lo que escribe la IA.</summary>
    /// <param name="Constan">Cifras que dijo el usuario o están en los datos del paciente.</param>
    /// <param name="Registradas">Las que devolvió `consultar_dosis` en esta respuesta.</param>
    /// <param name="Tabla">Todos los medicamentos, para saber de cuál habla cada frase.</param>
    /// <param name="PreguntaPorFluidos">"¿Cuánto suero le pongo?": los ml de la respuesta son de eso.</param>
    private sealed record RespaldoDosis(List<CifraDosis> Constan, List<FilaRegistrada> Registradas, List<DosisMedicamento> Tabla, bool SeConsulto, bool PreguntaPorFluidos);

    private static RespaldoDosis RespaldarDosis(string pregunta, string consta, List<DosisConsultada> consultadas, List<DosisMedicamento> tabla, bool seConsulto)
    {
        return new(Cifras(consta).Select(c => c with { Ritmo = null }).ToList(), consultadas.SelectMany(Filas).ToList(), tabla, seConsulto, RegexNoEsMedicamento().IsMatch(pregunta));

        IEnumerable<FilaRegistrada> Filas(DosisConsultada c)
        {
            var (pauta, nota) = ($"{c.Dosis.Indicacion}. {c.Pauta}", Cifras(c.Dosis.Nota));
            var nombra = DosisMedicamentosService.Nombrados($"{pauta} {c.Dosis.Nota}", tabla).Select(n => n.Farmaco).ToHashSet();
            yield return new(c.Dosis.Farmaco, c.Dosis.Especie, Cifras(pauta), nota, Vias(c.Dosis.Via).Count == 0 ? [] : Vias(pauta), nombra);
            yield return new(c.Dosis.Farmaco, c.Dosis.Especie, nota, [], Vias(c.Dosis.Nota), nombra);
        }
    }

    [GeneratedRegex(@"(?<=[.;!?])\s+")]
    private static partial Regex RegexFrases();

    // Fluidos, transfusiones, vacunas y comida no son dosis de un medicamento. "2 ml con la comida" sí lo es.
    [GeneratedRegex(@"\b(?:fluid\w*|sueros?|ringer|hartmann|lactato|salin[oa]|cristaloide\w*|coloide\w*|rehidrat\w*|deshidrat\w*|plasma|sangre|transfu\w*|vacun\w*|prote[ií]nas?|grasas?|fibra|carbohidratos?|kcal|calor[ií]as?|orina|diuresis)\b|\bde\s+(?:agua|alimento|comida|balanceado|croquetas|pienso)\b|\b(?:mantenimiento|bolos?|reposici[oó]n|d[eé]ficit)\b(?=[^.\n]{0,40}\bml\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoEsMedicamento();

    // "Tóxico desde 20 mg/kg" avisa de un peligro: no es para darlo.
    [GeneratedRegex(@"\bdosis\s+(?:t[oó]xicas?|letal(?:es)?)\b|\b(?:t[oó]xic[oa]s?|letal(?:es)?|signos|s[ií]ntomas)\b[^.;\n]{0,60}\b(?:desde|a\s+partir\s+de|m[aá]s\s+de|por\s+encima\s+de)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexUmbralToxico();

    // "Revisar la creatinina cada 30 días" no es cada cuánto se da.
    [GeneratedRegex(@"\b(?:control\w*|monitor\w*|vigil\w*|revis\w*|med(?:ir|ici[oó]n\w*)|mid[ae]\w*|evalu\w*|reevalu\w*|ex[aá]men\w*|an[aá]lisis|hemograma\w*|niveles?|observ\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSeguimiento();

    // "| Fármaco | Dosis (mg/kg) |": con la unidad en la cabecera, las cifras de debajo no se pueden comprobar.
    [GeneratedRegex(@"\|.*\(\s*(?:mg|mcg|µg|μg|ug|ui|ml|meq)\b[^)\d]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCabeceraConUnidad();

    /// <summary>Cada línea en frases y si alguna da una dosis que no es la registrada.</summary>
    private static List<(string Linea, List<(string Texto, bool SinRegistrar)> Frases)> RevisarDosis(string texto, RespaldoDosis respaldo)
    {
        var lineas = new List<(string, List<(string, bool)>)>();
        // "Meloxicam:", "- Dosis: 0,1 mg/kg" y "- Frecuencia: cada 24 h" hablan de lo mismo aunque vayan en líneas distintas.
        List<string> farmacos = [];
        List<CifraDosis> cantidades = [];
        bool deFluidos = respaldo.PreguntaPorFluidos;
        foreach (var linea in texto.Split('\n'))
        {
            var frases = new List<(string, bool)>();
            foreach (var frase in RegexFrases().Split(linea))
            {
                var nombrados = DosisMedicamentosService.Nombrados(frase, respaldo.Tabla).Select(n => n.Farmaco).ToList();
                var cifras = Cifras(frase);
                // "- Dosis: 5 mg/kg, junto con medetomidina" sigue hablando de la ketamina de la línea de arriba.
                bool acompanan = nombrados.TrueForAll(n => farmacos.Contains(n) || respaldo.Registradas.Exists(f => farmacos.Contains(f.Farmaco) && f.Nombra.Contains(n)));
                if (nombrados.Count > 0) (farmacos, cantidades) = acompanan ? (farmacos.Union(nombrados).ToList(), cantidades) : (nombrados, []);
                if (cifras.Exists(c => c.EsCantidad)) cantidades = cifras.Where(c => c.EsCantidad).ToList();
                // "Mantenimiento: 60 ml/kg/día. Son 600 ml": lo segundo también es suero, si no se habla de ningún medicamento.
                bool noEsMedicamento = nombrados.Count == 0 && (RegexNoEsMedicamento().IsMatch(frase) || (deFluidos && farmacos.Count == 0));
                deFluidos |= noEsMedicamento && cifras.Exists(c => c.Unidad == "ml");
                frases.Add((frase, RegexCabeceraConUnidad().IsMatch(frase) || DaOtraDosis(frase, cifras, nombrados.Count > 0, noEsMedicamento, farmacos, cantidades, respaldo)));
            }
            lineas.Add((linea, frases));
        }
        return lineas;
    }

    /// <param name="farmacos">De los que habla la frase, los nombre o no.</param>
    /// <param name="cantidades">Las de la frase o, si no tiene, las últimas que se dieron de ese medicamento.</param>
    private static bool DaOtraDosis(string frase, List<CifraDosis> cifras, bool nombraFarmaco, bool noEsMedicamento, List<string> farmacos, List<CifraDosis> cantidades, RespaldoDosis respaldo)
    {
        if (cifras.Count == 0 && !RegexVia().IsMatch(frase) || RegexUmbralToxico().IsMatch(frase)) return false;
        var especie = DosisMedicamentosService.LeerEspecie(frase);
        var filas = respaldo.Registradas.Where(f => (farmacos.Count == 0 || farmacos.Contains(f.Farmaco)) && (especie is null || f.Especie == especie)).ToList();

        bool conCantidad = cifras.Exists(c => c.EsCantidad), conPauta = RegexPautaAdministracion().IsMatch(frase);
        bool esSeguimiento = !conCantidad && RegexSeguimiento().IsMatch(frase);
        bool EsParteDeUnaDosis(CifraDosis c) => (c.Unidad, c.EnGramos, c.PorKilo) switch
        {
            (Intervalo, _, _) => (conCantidad ? respaldo.SeConsulto || nombraFarmaco : farmacos.Count > 0) && !noEsMedicamento && !esSeguimiento,
            // Solo si contradice la registrada: muchas no dicen cuánto dura.
            (Duracion, _, _) => farmacos.Count > 0 && !esSeguimiento && filas.Exists(f => f.Cifras.Exists(x => x.Unidad is Duracion or Plazo)),
            (Plazo, _, _) => false,
            ("ml" or "gota" or "tableta", _, _) or (_, true, false) => (respaldo.SeConsulto || nombraFarmaco || conPauta) && !noEsMedicamento,
            (_, true, true) => !noEsMedicamento,
            _ => c.PorKilo || conPauta || respaldo.SeConsulto
        };
        // La cantidad de un uso con el intervalo o la vía de otro tampoco vale: tienen que estar en la misma dosis registrada.
        var conEsaCantidad = filas.Where(f => cantidades.Exists(f.Tiene)).ToList();
        if (conEsaCantidad.Count == 0) conEsaCantidad = filas;

        foreach (var c in cifras.Where(EsParteDeUnaDosis))
            if (!Consta(c, respaldo.Constan) && !(c.Unidad == Intervalo ? conEsaCantidad : filas).Exists(f => f.Tiene(c))) return true;
        return (conCantidad || RegexEsLaVia().IsMatch(frase)) && conEsaCantidad.Count > 0 && !noEsMedicamento
            && Vias(frase).Any(v => conEsaCantidad.TrueForAll(f => f.Vias.Count > 0 && !f.Vias.Contains(v)));
    }

    [GeneratedRegex(@"^\W*v[ií]as?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexEsLaVia();

    /// <summary>La respuesta da una dosis que no sale de las registradas, ni la dijo el usuario, ni está en los datos del paciente.</summary>
    private static bool DaDosisSinRegistrar(string texto, RespaldoDosis respaldo) =>
        !texto.Contains("BORRADOR", StringComparison.Ordinal) // Copia lo registrado; tiene sus propias reglas.
        && RevisarDosis(texto, respaldo).Exists(l => l.Frases.Exists(f => f.SinRegistrar));

    [GeneratedRegex(@"^\s*(?:[-*•]|\d+[.)])\s", RegexOptions.CultureInvariant)]
    private static partial Regex RegexVineta();

    /// <summary>Último recurso, si la IA insiste: se quita lo que lleva esa cifra y se ponen las registradas.</summary>
    private static string QuitarDosisSinRegistrar(string texto, RespaldoDosis respaldo, List<DosisConsultada> consultadas)
    {
        var quedan = new List<string>();
        bool enTabla = false;
        foreach (var (linea, frases) in RevisarDosis(texto, respaldo))
        {
            enTabla = linea.Contains('|') && (enTabla || RegexCabeceraConUnidad().IsMatch(linea));
            var limpias = frases.Where(f => !f.SinRegistrar).Select(f => f.Texto).ToList();
            if (enTabla) continue;
            if (limpias.Count == frases.Count) quedan.Add(linea);
            // En una viñeta, lo que sigue a la dosis habla de ese mismo medicamento y suelto no se entiende.
            else if (limpias.Count > 0 && !RegexVineta().IsMatch(linea)) quedan.Add(string.Join(' ', limpias));
        }
        // "Dosis recomendada:" sin nada debajo.
        for (int i = quedan.Count - 1; i >= 0; i--)
            if (quedan[i].TrimEnd(' ', '*').EndsWith(':') && !(quedan.Skip(i + 1).FirstOrDefault(l => l.Trim().Length > 0) is { } sigue && RegexVineta().IsMatch(sigue))) quedan.RemoveAt(i);
        var limpio = RegexSaltosMultiples().Replace(string.Join('\n', quedan), "\n\n").Trim();
        var registradas = string.Join('\n', consultadas.Take(MaxDosisDirectas)
            .Select(c => $"- **{c.Dosis.Farmaco}**, {DosisMedicamentosService.NombreEspecie(c.Dosis.Especie)}, {char.ToLowerInvariant(c.ParaQue[0])}{c.ParaQue[1..]}: {c.Texto}"));
        return (limpio.Length > 0, registradas.Length > 0) switch
        {
            (true, true) => $"{limpio}\n\nDosis registradas:\n{registradas}",
            (false, true) => $"Dosis registradas:\n{registradas}",
            (true, false) => $"{limpio}\n\n{DosisQuitada}",
            _ => SinDosisRegistrada
        };
    }

    /// <summary>El aviso que acompaña a las dosis de la respuesta y, aparte, de dónde salen. Null si no da ninguna de las registradas.</summary>
    private static (string? Aviso, string? Fuentes) OrigenDeLasDosis(string texto, List<DosisConsultada> consultadas)
    {
        static List<CifraDosis> Cantidades(string t) => Cifras(t).Where(c => c.EsCantidad).Select(c => c with { Ritmo = null }).ToList();
        var cifras = Cantidades(texto);
        if (cifras.Count == 0 || consultadas.Count == 0) return (null, null);
        var farmacos = consultadas.Select(c => c.Dosis.Farmaco).Distinct().ToList();
        var nombrados = farmacos.Count == 1 ? farmacos : DosisMedicamentosService.Nombrados(texto, consultadas.Select(c => c.Dosis)).Select(n => n.Farmaco).ToList();
        var usadas = consultadas.Where(c => nombrados.Contains(c.Dosis.Farmaco) && cifras.Exists(x => Consta(x, Cantidades(c.Texto)))).ToList();
        if (usadas.Count == 0) return (null, null);
        // 0,2 mg/kg es la dosis de varias fichas: se citan las de la vía que dice la respuesta.
        var vias = Vias(texto);
        if (usadas.Where(c => Vias(c.Dosis.Via).Overlaps(vias)).ToList() is { Count: > 0 } deEsaVia) usadas = deEsaVia;

        // "Junto con butorfanol 0,4 mg/kg" también está en la tabla.
        var registradas = usadas.SelectMany(c => Cantidades($"{c.Dosis.Indicacion}. {c.Texto}")).ToList();
        var avisos = new List<string> { "Revísala igual antes de administrarla." };
        // Con las dos a la vista, cada una ya dice de cuál es.
        bool lasDos = usadas.Where(c => c.FuentesDistintas).Select(c => c.Dosis.TipoFuente).Distinct().Count() > 1;
        if (lasDos) avisos.Add("La ficha oficial y el libro no dicen lo mismo: fíjate cuál vas a usar.");
        // Los peligros se dicen siempre; en qué difieren las fuentes, solo si es importante.
        avisos.AddRange(usadas.Select(c => c.Dosis.Aviso).Where(a => a.Length > 0 && ((a.StartsWith("IMPORTANTE", StringComparison.Ordinal) && !lasDos) || a.StartsWith("PELIGRO", StringComparison.Ordinal)
            || !RegexComparaFuentes().IsMatch(a))).Distinct());
        if (cifras.Exists(c => !Consta(c, registradas))) avisos.Add("Las demás cantidades no están verificadas.");

        var fuentes = string.Join("; ", usadas.GroupBy(c => c.Dosis.Farmaco)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(c => c.Dosis.FuenteGeneral).Distinct())}")) + ".";
        if (usadas.Exists(c => c.Dosis.Fuente.Contains("Plumb", StringComparison.Ordinal))) fuentes += " El libro es de 2010 y algunas dosis han cambiado desde entonces.";
        return (string.Join(' ', avisos), fuentes);
    }

    [GeneratedRegex(@"\b(?:libro|fichas?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexComparaFuentes();

    [GeneratedRegex(@"\bde donde\b.*\b(?:sal|sac|vien|vino|obt|tom|es|son)\w*|\b(?:fuentes?|referencias?|bibliografia)\b|\b(?:que|cual)\s+(?:libro|manual|vademecum)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideFuente();

    /// <summary>"¿De dónde salió esa dosis?": la fuente solo se dice si la preguntan. Null si pregunta otra cosa o por otro medicamento.</summary>
    private static string? ResponderFuente(string pregunta, string? fuentes, List<DosisMedicamento> dosis)
    {
        if (string.IsNullOrEmpty(fuentes) || !RegexPideFuente().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(pregunta))) return null;
        return DosisMedicamentosService.Nombrados(pregunta, dosis).TrueForAll(n => fuentes.Contains($"{n.Farmaco}: ", StringComparison.Ordinal))
            ? $"La referencia de esa dosis es:\n\n{fuentes}" : null;
    }
}
