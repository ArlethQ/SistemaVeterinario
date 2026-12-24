using System.Text.Json;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Catálogo de cirugías de la empresa: lista corta con el total y búsqueda por nombre.</summary>
public sealed partial class AsistenteIaToolsService
{
    private const int CirugiasPorRespuesta = 8;

    private static IEnumerable<OpenAiToolDefinition> DefinicionesCirugias =>
    [
        new OpenAiToolDefinition
        {
            Name = "listar_cirugias",
            Description = "Cirugías que ofrece la veterinaria según su catálogo real. Úsala cuando pregunten qué cirugías hay ('cuáles hay', 'qué opciones tengo') o si existe una, también mientras se prepara una cirugía. Sin `texto` devuelve algunas y el total.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "texto": { "type": "string", "description": "Palabra del nombre de la cirugía, por ejemplo 'castración' u 'OVH'. Omítelo para ver qué hay." }
                  },
                  "required": []
                }
                """)
        }
    ];

    /// <summary>Unas pocas cirugías variadas (una por tipo, los tipos con más opciones primero) y cuántas hay.</summary>
    private static (List<string> Opciones, string? Nota) OpcionesCirugia(List<SelectorClinicoDto> catalogo)
    {
        if (catalogo.Count <= CirugiasPorRespuesta) return (catalogo.Select(p => p.Descripcion).ToList(), null);
        var variadas = catalogo
            .GroupBy(p => TokenizarFiltro(p.Descripcion).FirstOrDefault() ?? string.Empty)
            .OrderByDescending(g => g.Count())
            .Select(g => g.First().Descripcion)
            .Take(CirugiasPorRespuesta).ToList();
        return (variadas, $"Son {variadas.Count} de las {catalogo.Count} del catálogo. Escribe una palabra («castración») para ver las de ese tipo.");
    }

    /// <summary>Exacta; si no, las que tienen todas las palabras; si no, las parecidas (errores de tecleo).</summary>
    private static List<SelectorClinicoDto> BuscarCirugias(List<SelectorClinicoDto> catalogo, string texto)
    {
        var exactas = catalogo.Where(p => MismoTexto(p.Descripcion, texto)).ToList();
        if (exactas.Count > 0) return exactas;

        List<SelectorClinicoDto> ConTodas(List<string> palabras) => palabras.Count == 0 ? [] : catalogo
            .Where(p => palabras.All(t => AsistenteIaKnowledgeCatalog.Normalizar(p.Descripcion).Contains(t, StringComparison.Ordinal))).ToList();

        var todas = TokenizarFiltro(texto);
        var halladas = ConTodas(todas);
        if (halladas.Count > 0) return halladas;

        var utiles = todas.Where(t => t.Length >= 3 && t is not ("una" or "uno" or "del" or "para" or "con" or "las" or "los"
            or "cirugia" or "operacion" or "procedimiento")).ToList();
        halladas = ConTodas(utiles);
        if (halladas.Count > 0 || utiles.Count == 0) return halladas;
        return catalogo.Where(p =>
        {
            var palabras = TokenizarFiltro(p.Descripcion);
            return utiles.All(u => palabras.Any(w => w.Length >= 3 && Parecido(u, w) > 0));
        }).ToList();
    }

    /// <summary>Como lo dice la gente y cómo empieza su nombre en el catálogo.</summary>
    private static readonly (string[] Comunes, string[] Tecnicos)[] NombresTecnicos =
    [
        (["capar", "testicul"], ["castracion", "orquiectomia"]),
        (["ovario", "utero", "matriz"], ["ovh", "ovariohisterectomia"]),
        (["bazo"], ["esplenectomia"]),
        (["mama", "teta"], ["mastectomia"]),
        (["dental", "dient", "sarro", "muela"], ["profilaxis", "extraccion"]),
        (["vejiga", "calculo", "piedra"], ["cistotomia", "cistectomia"]),
        (["ojo"], ["enucleacion", "flap", "queratotomia"]),
        (["oreja", "oido"], ["ablacion"]),
        (["pata", "pierna"], ["amputacion"]),
        (["ligamento", "rodilla"], ["tplo", "tta"]),
        (["estomago"], ["gastropexia", "gastrotomia"])
    ];

    /// <summary>
    /// "Sacarle el bazo" es una esplenectomía; "esterilizar", OVH en una hembra y castración en un macho. Son solo propuestas:
    /// la elige el usuario.
    /// </summary>
    private static List<SelectorClinicoDto> BuscarPorNombreComun(List<SelectorClinicoDto> catalogo, string texto, PacientePadronRow? paciente = null)
    {
        var palabras = TokenizarFiltro(texto);
        var tecnicos = NombresTecnicos.Where(n => palabras.Any(p => n.Comunes.Any(x => p.StartsWith(x, StringComparison.Ordinal)))).SelectMany(n => n.Tecnicos).ToHashSet();
        if (palabras.Any(p => p.StartsWith("esteriliz", StringComparison.Ordinal)))
        {
            if (paciente?.Sexo != "M") tecnicos.UnionWith(["ovh", "ovariohisterectomia"]);
            if (paciente?.Sexo != "H") tecnicos.UnionWith(["castracion", "orquiectomia"]);
        }
        var halladas = catalogo.Where(c => TokenizarFiltro(c.Descripcion).FirstOrDefault() is { } primera && tecnicos.Contains(primera)).ToList();
        return paciente is null ? halladas : DeSuEspecie(halladas, paciente.Especie);
    }

    /// <summary>Quita las que son de otra especie ("CASTRACION GATOS" para un perro). Si no queda ninguna, las deja todas.</summary>
    private static List<SelectorClinicoDto> DeSuEspecie(List<SelectorClinicoDto> cirugias, string especie)
    {
        string[] perro = ["perro", "perra"], gato = ["gato", "gata"];
        string[] ajenas = RaizEspecie(especie) switch { "" => [], "canin" => gato, "felin" => perro, _ => [.. perro, .. gato] };
        var suyas = cirugias.Where(c => !TokenizarFiltro(c.Descripcion).Any(p => ajenas.Any(a => p.StartsWith(a, StringComparison.Ordinal)))).ToList();
        return suyas.Count > 0 ? suyas : cirugias;
    }

    private List<EnlaceNavegacionIaDto> EnlaceCirugias(PermisosNavegacion permisos) =>
        (knowledgeCatalog.ObtenerPorRutaPermitida("administracion/servicios", permisos)
         ?? knowledgeCatalog.ObtenerPorRutaPermitida("programacion/clinica", permisos)) is { } modulo
            ? [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)]
            : [];

    private async Task<ResultadoEjecucionToolIa> ListarCirugiasAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "programacion/clinica"))
            return RespuestaSinPermiso("Tu rol actual no tiene permiso para consultar cirugías (Programación clínica).");
        var catalogo = await gestionService.BuscarProcedimientosAsync(string.Empty);
        if (catalogo.Count == 0)
            return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
            {
                totalCirugias = 0,
                nota = "El catálogo no tiene cirugías registradas. Dilo: primero hay que crearlas en Servicios de la veterinaria."
            }, JsonExpediente), EnlaceCirugias(permisos));

        var texto = LeerTexto(args, "texto");
        var halladas = texto.Length > 0 ? BuscarCirugias(catalogo, texto) : [];
        if (texto.Length > 0 && halladas.Count == 0) halladas = BuscarPorNombreComun(catalogo, texto);
        var (ejemplos, notaCatalogo) = OpcionesCirugia(catalogo);
        var directo = halladas.Count > 0
            ? ConOpciones($"Cirugías que coinciden con «{texto}» ({halladas.Count}):", halladas.Take(15).Select(p => p.Descripcion),
                halladas.Count > 15 ? $"Y {halladas.Count - 15} más: escribe otra palabra del nombre." : null)
            : ConOpciones(texto.Length > 0 ? $"«{texto}» no está en el catálogo de cirugías. Estas son algunas de las que hay:"
                : $"Estas son las cirugías del catálogo{(notaCatalogo is null ? string.Empty : " (algunas)")}:", ejemplos, notaCatalogo);
        return new ResultadoEjecucionToolIa(JsonSerializer.Serialize(new
        {
            totalCirugias = catalogo.Count,
            sinCoincidencias = texto.Length > 0 && halladas.Count == 0 ? $"«{texto}» no está en el catálogo de cirugías." : null,
            coincidencias = halladas.Count > 0 ? halladas.Count : (int?)null,
            cirugias = halladas.Count > 0 ? halladas.Take(15).Select(p => p.Descripcion).ToList() : ejemplos,
            nota = "Muestra estas opciones en una lista, con su nombre tal cual, y di cuántas hay en total. Si hay más, di que puede escribir una palabra ('castración') para ver las de ese tipo o abrir la pantalla con el botón de abajo. Si se estaba preparando una cirugía, pregunta cuál de ellas es."
        }, JsonExpediente), EnlaceCirugias(permisos), null, directo);
    }
}
