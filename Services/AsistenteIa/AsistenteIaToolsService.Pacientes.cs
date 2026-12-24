using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Lista de pacientes y sugerencias cuando el nombre buscado no existe.</summary>
public sealed partial class AsistenteIaToolsService
{
    private const int PacientesPorPagina = 5;

    private sealed class PacientePadronRow
    {
        /// <summary>Número interno: nunca se envía al modelo ni se muestra.</summary>
        public int Id { get; set; }
        public long Folio { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public string Especie { get; set; } = string.Empty;
        public string Tutor { get; set; } = string.Empty;
        /// <summary>H, M o vacío.</summary>
        public string Sexo { get; set; } = string.Empty;
        public bool Fallecido { get; set; }
    }

    /// <summary>Pacientes de la empresa activa, primero los registrados más recientemente.</summary>
    private async Task<List<PacientePadronRow>> ObtenerPadronPacientesAsync() =>
        (await sql.QueryAsync<PacientePadronRow>($"""
            SELECT m.mas_nhcl AS Id, ISNULL(m.mas_folioEmpresa, 0) AS Folio,
                   RTRIM(ISNULL(m.mas_nombre, '')) AS Mascota,
                   RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                   LTRIM(RTRIM(ISNULL(t.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(t.pa_nombres, ''))) AS Tutor,
                   RTRIM(ISNULL(m.mas_sexo, '')) AS Sexo,
                   CAST(CASE WHEN CONVERT(varchar(10), ISNULL(m.fallecido, 0)) IN ('1', 'True', 'TRUE') THEN 1 ELSE 0 END AS bit) AS Fallecido
            FROM dbo.vt_pacientes m
            INNER JOIN dbo.vt_clientes t ON t.pa_codigo = m.mas_idcliente
            LEFT JOIN dbo.vt_especie e ON e.especie_id = m.mas_especie
            WHERE m.mas_estado = 'A' AND m.mas_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
            ORDER BY m.mas_nhcl DESC;
            """, new { UsuarioEmpresa = session.IdUser })).ToList();

    private static object ResumenPaciente(PacientePadronRow p) => new
    {
        nhcl = p.Folio > 0 ? p.Folio : (long?)null,
        mascota = p.Mascota,
        especie = p.Especie,
        tutor = p.Tutor,
        fallecido = p.Fallecido ? true : (bool?)null
    };

    private List<EnlaceNavegacionIaDto> EnlaceClientes(PermisosNavegacion permisos) =>
        knowledgeCatalog.ObtenerPorRutaPermitida("admision/clientes-pacientes", permisos) is { } modulo
            ? [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)]
            : [];

    [GeneratedRegex(@"[\p{L}\d]+")]
    private static partial Regex RegexPalabras();

    private static readonly HashSet<string> PalabrasSinValor = ["de", "del", "la", "el", "los", "las", "un", "una", "con", "para", "por",
        "su", "sus", "mi", "mis", "este", "esta", "ese", "esa",
        "mascota", "paciente", "perro", "perra", "perrito", "perrita", "gato", "gata", "gatito", "gatita", "tutor", "tutora", "dueno", "duena", "propietario", "propietaria", "nhcl"];

    internal static List<string> PalabrasNombre(string? texto) =>
        RegexPalabras().Matches(AsistenteIaKnowledgeCatalog.Normalizar(texto)).Select(m => m.Value).ToList();

    internal static List<string> PalabrasUtiles(string? texto) => PalabrasNombre(texto).Where(p => !PalabrasSinValor.Contains(p)).ToList();

    private static readonly HashSet<string> AntesDeUnNombre = ["y", "e", "a", "al", "de", "del", "para", "con", "sobre"];

    // "Alergia al pollo" no habla de una mascota llamada Pollo.
    private static readonly string[] AntesDeUnAlimento = ["alerg", "intoler", "reacci", "sensib"];

    // "En la última revisión" tampoco, de una llamada Revisión.
    private static readonly HashSet<string> AntesDeUnaCosa = ["un", "una", "su", "sus", "en", "por", "ultima", "ultimo", "proxima", "proximo", "primera", "primer", "otra", "otro"];

    /// <summary>Nombres que podría haber en el mensaje: lo que va tras "a", "de", "para"…, o el mensaje entero si es solo eso.</summary>
    /// <param name="enLosExtremos">También al principio y al final: "Bruno tiene alergias", "cuánto pesa Bruno".</param>
    private static HashSet<string> PosiblesNombres(string pregunta, bool enLosExtremos)
    {
        const int maxPalabras = 20, maxNombre = 3;
        var palabras = PalabrasNombre(pregunta);
        var nombres = new HashSet<string>();
        if (palabras.Count > maxPalabras) return nombres;
        int fin = palabras.Count;
        for (int i = 1; i < fin; i++)
        {
            // "La mucosa está blanca" no habla de la gata Blanca.
            int previa = i - 1;
            while (previa > 0 && palabras[previa] is "el" or "la" or "los" or "las") previa--;
            if (!AntesDeUnNombre.Contains(palabras[previa])) continue;
            if (palabras[previa] is "a" or "al" && previa > 0 && AntesDeUnAlimento.Any(r => palabras[previa - 1].StartsWith(r, StringComparison.Ordinal)))
            {
                fin = previa;
                break;
            }
            for (int n = 1; n <= maxNombre && i + n <= fin; n++) nombres.Add(string.Join(' ', palabras.Skip(i).Take(n)));
        }
        if (fin is > 0 and <= maxNombre) nombres.Add(string.Join(' ', palabras.Take(fin)));
        if (enLosExtremos)
            for (int n = 1; n <= maxNombre && n <= fin; n++)
            {
                nombres.Add(string.Join(' ', palabras.Take(n)));
                if (fin != palabras.Count) continue;
                int previa = fin - n - 1;
                while (previa > 0 && palabras[previa] is "el" or "la" or "los" or "las") previa--;
                if (previa < 0 || !AntesDeUnaCosa.Contains(palabras[previa])) nombres.Add(string.Join(' ', palabras.TakeLast(n)));
            }
        return nombres;
    }

    /// <summary>El mensaje es solo un nombre: "¿y a Luna?", "la de Bruno".</summary>
    internal static bool SoloNombra(string pregunta, string nombre)
    {
        var suyas = PalabrasNombre(nombre);
        return PalabrasNombre(pregunta).All(p => suyas.Contains(p) || AntesDeUnNombre.Contains(p) || p is "el" or "la" or "los" or "las");
    }

    /// <summary>Pacientes registrados que nombra el mensaje y no son el de la consulta anterior ("¿y a Bruno?"). Dos como mucho.</summary>
    /// <param name="argumentosActual">Datos con los que se consultó al anterior.</param>
    /// <param name="idActual">NHCL interno del anterior. Otro que se llame igual no cuenta: se sigue hablando del mismo.</param>
    internal async Task<List<string>> OtrosPacientesNombradosAsync(string pregunta, bool enLosExtremos, string? argumentosActual, int? idActual)
    {
        var actuales = PalabrasNombre(argumentosActual).ToHashSet();
        var nombres = PosiblesNombres(pregunta, enLosExtremos).Where(n => n.Length >= 3 && !n.Split(' ').All(actuales.Contains)).ToArray();
        return nombres.Length == 0 ? [] : (await sql.QueryAsync<string>($"""
            SELECT DISTINCT TOP (2) RTRIM(m.mas_nombre) FROM dbo.vt_pacientes m
            WHERE m.mas_estado = 'A' AND RTRIM(m.mas_nombre) COLLATE Latin1_General_CI_AI IN @Nombres
              AND m.mas_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
              AND NOT EXISTS (SELECT 1 FROM dbo.vt_pacientes a WHERE a.mas_nhcl = @IdActual
                AND RTRIM(a.mas_nombre) COLLATE Latin1_General_CI_AI = RTRIM(m.mas_nombre) COLLATE Latin1_General_CI_AI);
            """, new { Nombres = nombres, IdActual = idActual ?? 0, UsuarioEmpresa = session.IdUser })).ToList();
    }

    /// <summary>
    /// Pacientes con ese nombre exacto; si no, los que tienen todas las palabras completas, en cualquier orden, entre
    /// mascota, tutor y NHCL («Luna, tutor Morales»). Lo que solo se parece no cuenta: se ofrece como sugerencia.
    /// </summary>
    private static List<PacientePadronRow> BuscarEnPadron(List<PacientePadronRow> padron, string texto)
    {
        var frase = string.Join(' ', PalabrasNombre(texto));
        if (frase.Length == 0) return [];
        var exactos = padron.Where(p => string.Join(' ', PalabrasNombre(p.Mascota)) == frase).ToList();
        if (exactos.Count > 0) return exactos;
        var palabras = PalabrasUtiles(texto);
        return palabras.Count == 0 ? [] : padron.Where(p =>
        {
            var propias = PalabrasNombre($"{p.Mascota} {p.Tutor} {p.Folio}");
            return palabras.All(propias.Contains);
        }).ToList();
    }

    private static string OpcionPaciente(PacientePadronRow p) =>
        $"**{p.Mascota}**{(p.Especie.Length > 0 ? $", {p.Especie.ToLowerInvariant()}" : string.Empty)}, tutor {p.Tutor}{(p.Folio > 0 ? $" (NHCL {p.Folio})" : string.Empty)}";

    /// <summary>
    /// Paciente de una cita o cirugía a partir del nombre que dijo el usuario. Antes la IA enviaba el NHCL y, como no ve los
    /// resultados de mensajes anteriores, llegó a escribir el de otra mascota. Si no hay una única coincidencia, devuelve la
    /// pregunta con opciones reales: nunca se elige un paciente en silencio.
    /// </summary>
    private async Task<(PacientePadronRow? Paciente, string? Pregunta)> ResolverPacienteTramiteAsync(
        JsonElement args, string pregunta, PermisosNavegacion permisos, bool soloLectura = false)
    {
        var padron = await ObtenerPadronPacientesAsync();
        var nombre = LeerTexto(args, "paciente");
        if (padron.Count == 0)
            return (null, "Todavía no hay pacientes registrados en la empresa: primero hay que registrar al tutor y su mascota.");

        string elResto = $"Hay {padron.Count} en total; " + (EnlaceClientes(permisos).Count > 0
            ? "el resto se ve con el botón de abajo, o escribe el nombre." : "escribe el nombre si es otra.");
        string Opciones(string texto, IEnumerable<PacientePadronRow> filas, string? nota) =>
            ConOpciones(texto, filas.Take(PacientesPorPagina).Select(OpcionPaciente), nota);
        var recientes = padron.Where(p => !p.Fallecido).ToList();

        if (nombre.Length == 0)
            return (null, Opciones($"{pregunta} Las registradas más recientemente:", recientes, recientes.Count > PacientesPorPagina ? elResto : null));

        var hallados = BuscarEnPadron(padron, nombre);
        var palabras = PalabrasUtiles(nombre);
        // «Luna» puede ser también el apellido de un tutor: solo se da por elegida si es el nombre o el NHCL de la mascota.
        bool Directo(PacientePadronRow p) => PalabrasNombre(p.Mascota).Any(m => palabras.Contains(m) || palabras.Count == 0)
            || palabras.Contains(p.Folio.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (hallados.Count == 1 && (soloLectura || Directo(hallados[0]))) return (hallados[0], null);
        if (hallados.Count > 0)
            return (null, Opciones(hallados.All(Directo)
                    ? $"Hay {hallados.Count} pacientes que coinciden con «{nombre}». ¿Cuál es?"
                    : $"«{nombre}» es el nombre de un tutor. ¿Para cuál de sus mascotas es?", hallados,
                hallados.Count > PacientesPorPagina ? $"Y {hallados.Count - PacientesPorPagina} más: escribe también el apellido del tutor o el NHCL." : null));

        var parecidos = PacientesParecidos(nombre, padron, p => p.Mascota);
        if (parecidos.Count > 0)
            return (null, Opciones($"No hay ninguna mascota llamada «{nombre}». ¿Es alguna de estas?", parecidos, elResto));
        parecidos = PacientesParecidos(nombre, padron, p => p.Tutor);
        if (parecidos.Count > 0)
            return (null, Opciones($"No hay ninguna mascota llamada «{nombre}», pero se parece el nombre del tutor de estas. ¿Es alguna?", parecidos, elResto));
        return (null, Opciones($"No hay ninguna mascota llamada «{nombre}» ni con un nombre parecido. {pregunta} Las registradas más recientemente:", recientes, elResto));
    }

    /// <summary>"Gatos" en el catálogo es "Felinos"; el resto de especies se busca por su nombre.</summary>
    private static string RaizEspecie(string especie)
    {
        var norm = AsistenteIaKnowledgeCatalog.Normalizar(especie);
        return norm.StartsWith("gat", StringComparison.Ordinal) || norm.StartsWith("felin", StringComparison.Ordinal) ? "felin"
            : norm.StartsWith("perr", StringComparison.Ordinal) || norm.StartsWith("canin", StringComparison.Ordinal) ? "canin"
            : norm.TrimEnd('s');
    }

    private async Task<ResultadoEjecucionToolIa> ListarPacientesAsync(int pagina, string especie, PermisosNavegacion permisos)
    {
        var padron = await ObtenerPadronPacientesAsync();
        var raiz = RaizEspecie(especie);
        var lista = raiz.Length == 0 ? padron : padron.Where(p => AsistenteIaKnowledgeCatalog.Normalizar(p.Especie).Contains(raiz, StringComparison.Ordinal)).ToList();
        var filas = lista.Skip((pagina - 1) * PacientesPorPagina).Take(PacientesPorPagina).ToList();
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            totalPacientes = lista.Count,
            especie = raiz.Length > 0 ? especie : null,
            porEspecie = raiz.Length == 0 ? padron.GroupBy(p => p.Especie.Length > 0 ? p.Especie : "Sin especie").OrderByDescending(g => g.Count()).ToDictionary(g => g.Key, g => g.Count()) : null,
            pagina,
            mostrados = filas.Count,
            hayMas = lista.Count > pagina * PacientesPorPagina,
            nota = "Primero los registrados más recientemente. Muestra SOLO estos, di cuántos hay en total y, si hay más, que puede ver el resto en Clientes, tutores y mascotas (el botón sale solo debajo) o escribir el nombre. Si se estaba preparando una cita o una cirugía, pregunta para cuál de ellos es.",
            pacientes = filas.Select(ResumenPaciente)
        }, JsonExpediente), EnlaceClientes(permisos));
    }

    /// <summary>Sin coincidencias: ofrece solo nombres que de verdad se parecen. Si no hay, lo dice con el total.</summary>
    private async Task<ResultadoEjecucionToolIa> SugerirPacientesAsync(string texto, PermisosNavegacion permisos)
    {
        var padron = await ObtenerPadronPacientesAsync();
        // Primero por el nombre de la mascota; el del tutor solo cuenta si ninguna mascota se parece.
        var parecidos = PacientesParecidos(texto, padron, p => p.Mascota);
        bool porTutor = parecidos.Count == 0;
        if (porTutor) parecidos = PacientesParecidos(texto, padron, p => p.Tutor);
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            sinCoincidencias = $"No hay ningún paciente ni tutor que coincida con «{texto}».",
            totalPacientes = padron.Count,
            nota = padron.Count == 0
                ? "La empresa todavía no tiene pacientes registrados: hay que registrarlo primero."
                : parecidos.Count == 0
                    ? "Di que no existe con ese nombre y que tampoco hay nombres parecidos, cuántos pacientes hay en total y que la lista está en Clientes, tutores y mascotas (el botón sale solo debajo). Si es nuevo, primero hay que registrarlo ahí."
                    : (porTutor
                        ? "Di que no hay una mascota con ese nombre, pero que se parece el nombre del TUTOR de estas mascotas, y muéstralas."
                        : "Di que no existe con ese nombre y muestra estos nombres parecidos.")
                      + " Pregunta si es alguno de ellos; no lo elijas tú.",
            nombresParecidos = parecidos.Count > 0 ? parecidos.Select(ResumenPaciente) : null
        }, JsonExpediente), EnlaceClientes(permisos));
    }

    private static List<PacientePadronRow> PacientesParecidos(string texto, List<PacientePadronRow> padron, Func<PacientePadronRow, string> nombre)
    {
        var buscadas = TokenizarFiltro(texto).Where(t => t.Length >= 3).ToList();
        if (buscadas.Count == 0) return [];
        return padron
            .Select(p => (Paciente: p, Puntos: buscadas.Sum(b => TokenizarFiltro(nombre(p))
                .Select(palabra => Parecido(b, palabra)).DefaultIfEmpty(0).Max())))
            .Where(x => x.Puntos > 0)
            .OrderByDescending(x => x.Puntos)
            .Take(PacientesPorPagina).Select(x => x.Paciente).ToList();
    }

    /// <summary>De 0 (distinto) a 1 (igual). Tolera errores de tecleo y diminutivos: "Paquito" encuentra "Paco" y "Paquita".</summary>
    internal static double Parecido(string a, string b)
    {
        if (a == b) return 1;
        // Un número distinto (NHCL) nunca es "parecido".
        if (a.Length < 3 || b.Length < 3 || char.IsDigit(a[0]) || char.IsDigit(b[0])) return 0;
        if (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)) return 0.9;

        static string Raiz(string s)
        {
            foreach (var fin in (string[])["itos", "itas", "ito", "ita"])
                if (s.Length > fin.Length + 1 && s.EndsWith(fin, StringComparison.Ordinal)) { s = s[..^fin.Length]; break; }
            return s.TrimEnd('a', 'e', 'o', 'u').Replace("qu", "c").Replace('q', 'c').Replace('k', 'c');
        }
        var (raizA, raizB) = (Raiz(a), Raiz(b));
        if (raizA.Length >= 3 && raizA == raizB) return 0.8;

        var fila = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = fila[0];
            fila[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int arriba = fila[j];
                fila[j] = Math.Min(Math.Min(fila[j] + 1, fila[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = arriba;
            }
        }
        // Una letra de diferencia, o dos en palabras largas: "Fruna" y "Bruno" ya son nombres distintos.
        int distancia = fila[b.Length], corta = Math.Min(a.Length, b.Length);
        if (corta < 4 || distancia > (corta >= 7 ? 2 : 1)) return 0;
        if (corta == 4 && a[0] != b[0]) return 0;
        return 0.8 * (1 - (double)distancia / Math.Max(a.Length, b.Length));
    }
}
