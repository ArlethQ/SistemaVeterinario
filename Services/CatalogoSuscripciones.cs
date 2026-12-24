namespace HosvetKardex.Web.Services;

public sealed record PlanVeterinaria(string Codigo, string Nombre, decimal Precio, int? Pacientes, int Veterinarios, int? Documentos, int Nivel);
public static class CatalogoSuscripciones
{
    // Petshop se conserva internamente, pero no se ofrece comercialmente por ahora.
    public static bool PetshopDisponible => true;
    public static bool PeluqueriaDisponible => true;
    public static IReadOnlyList<PlanVeterinaria> Planes { get; } = [
        new("gratuito", "Gratuito", 0, 20, 1, 5, 0),
        new("consultorio", "Consultorio", 29, null, 1, 5, 1),
        new("clinica", "Clínica", 69, null, 3, null, 2),
        new("hospital", "Hospital", 120, null, 7, null, 3)
    ];
    public static PlanVeterinaria Obtener(string codigo) => Planes.FirstOrDefault(p => p.Codigo == codigo)
        ?? throw new InvalidOperationException("Selecciona un plan válido.");
    public static decimal Total(PlanVeterinaria plan, int extras, bool petshop, bool contax, bool peluqueria = false)
    {
        if ((!PetshopDisponible && petshop) || (!PeluqueriaDisponible && peluqueria) || extras is < 0 or > 100 ||
            (plan.Nivel == 0 && (extras > 0 || petshop || contax || peluqueria)) ||
            (plan.Nivel == 3 && (petshop || contax || peluqueria)))
            throw new InvalidOperationException("Los complementos seleccionados no corresponden al plan.");
        return plan.Precio + extras * 5 + (petshop ? 10 : 0) + (peluqueria ? 10 : 0) + (contax ? 30 : 0);
    }
}
