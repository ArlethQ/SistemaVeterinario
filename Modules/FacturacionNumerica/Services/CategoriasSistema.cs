using System.Globalization;
using System.Text;

namespace Simetric.Services;

/// <summary>
/// Categorías y subcategorías que vienen con el sistema. Varios módulos (vacunación, laboratorio, imagenología,
/// cirugías, consultas, inventario…) las buscan por nombre, así que ninguna empresa puede renombrarlas,
/// desactivarlas ni eliminarlas. Las que cree cada empresa no están aquí y siguen siendo editables.
/// AppDbContext aplica la regla en cada guardado.
/// </summary>
public static class CategoriasSistema
{
    private static readonly Dictionary<string, HashSet<string>> Catalogo = new()
    {
        ["Acceso intravenoso"] = [],
        ["Administración de agua"] = [],
        ["Alimentación hospitalaria"] = [],
        ["Alimentos y Accesorios"] = ["Alimentos y Accesorios"],
        ["Anestesia y sedación"] = [],
        ["Bioseguridad y protección"] = [],
        ["Cirugías"] = ["Cirugías Generales"],
        ["Curaciones y vendajes"] = [],
        ["Farmacia"] = ["Fármacos", "Insumos Médicos"],
        ["Farmacología"] = [],
        ["Fisioterapia"] = [],
        ["Fluidoterapia"] = [],
        ["Imagenología"] = ["Ecografia", "Imagenes Rx"],
        ["Infusiones"] = [],
        ["Insumos descartables"] = [],
        ["Laboratorio"] =
        [
            "Analisis especiales", "Citologia/Origen", "Coproparasitario", "Electrolitos", "Encimas",
            "Gasometria e insumos", "Hematologia", "Hormonas", "Inmunologia", "Investigacion de drogas",
            "Microbiologia/Origen", "Perfiles", "Pruebas coagulacion", "Quimica sanguinea humeda",
            "Quimica seca / Pruebas de emergencia", "Urianalisis"
        ],
        ["Nutrición hospitalaria"] = [],
        ["Peluquería"] =
        [
            "Baño", "Corte", "Uñas y oídos", "Deslanado y cepillado",
            "Spa e higiene", "Paquetes completos", "Extras y adicionales"
        ],
        ["Procedimientos"] =
        [
            "Antiparasitario externo", "Curaciones, Vendajes e Higiene", "Desparasitación",
            "Medicación, Muestras y Soportes", "Nebulizaciones", "Sondas y Microchip", "Vacunación", "Yesos y Férulas"
        ],
        ["Servicios"] = ["Consultas", "Procedimientos Hospitalización", "Procedimientos Varios"],
        ["Servicios médicos veterinarios"] = [],
        ["Sondas"] = [],
        ["Transfusiones sanguíneas"] = []
    };

    private static readonly Dictionary<string, HashSet<string>> Normalizado = Catalogo.ToDictionary(
        x => Normalizar(x.Key), x => x.Value.Select(Normalizar).ToHashSet());
    private static readonly HashSet<string> Subcategorias = Normalizado.Values.SelectMany(x => x).ToHashSet();

    public static bool EsCategoria(string? categoria) => Normalizado.ContainsKey(Normalizar(categoria));

    public static bool EsSubcategoria(string? categoria, string? subcategoria) =>
        Normalizado.TryGetValue(Normalizar(categoria), out var subs) && subs.Contains(Normalizar(subcategoria));

    /// <summary>Descarta rápido, sin conocer la categoría, los nombres que no son de ninguna subcategoría del sistema.</summary>
    internal static bool PuedeSerSubcategoria(string? subcategoria) => Subcategorias.Contains(Normalizar(subcategoria));

    public static bool MismoNombre(string? a, string? b) => Normalizar(a) == Normalizar(b);

    /// <summary>Sin tildes, mayúsculas ni espacios repetidos.</summary>
    private static string Normalizar(string? texto)
    {
        var sb = new StringBuilder();
        foreach (var c in (texto ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (!char.IsWhiteSpace(c)) sb.Append(char.ToUpperInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }
}
