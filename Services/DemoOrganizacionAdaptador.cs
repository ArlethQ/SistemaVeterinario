using HosvetKardex.Web.Models;
namespace HosvetKardex.Web.Services;

public sealed class DemoOrganizacionAdaptador
{
    public required Func<List<SelectorClinicoDto>> Localidades { get; init; }
    public required Func<List<PisoClinicoDto>> Pisos { get; init; }
    public required Func<List<ConsultorioClinicoDto>> Consultorios { get; init; }
    public required Func<List<SalaQuirofanoDto>> Salas { get; init; }
    public required Func<List<JaulaClinicaDto>> Jaulas { get; init; }
    public required Func<DateTime, List<CirugiaProgramadaDto>> Reservas { get; init; }
    public required Func<PisoClinicoDto, bool> GuardarPiso { get; init; }
    public required Func<ConsultorioClinicoDto, bool> GuardarConsultorio { get; init; }
    public required Func<SalaQuirofanoDto, bool> GuardarSala { get; init; }
    public required Func<JaulaClinicaDto, bool> GuardarJaula { get; init; }
    public required Func<string, int, string, bool> Estado { get; init; }
    public required Func<string, string?> Ruta { get; init; }
}
