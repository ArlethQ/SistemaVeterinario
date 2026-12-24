using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;
namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private DemoOrganizacionAdaptador OrganizacionOriginalDemo => new()
    {
        Localidades = () => [new() { Id = 1, Descripcion = Sucursal }],
        Pisos = () => Datos.PisosDemo.ToList(),
        Consultorios = ConsultoriosOriginalDemo, Salas = SalasOriginalDemo, Jaulas = JaulasOriginalDemo,
        Reservas = fecha => Registros("cirugias").Where(r => r.Fecha.Date == fecha.Date && r.Estado is "Programada" or "En cirugía").Select(r => new CirugiaProgramadaDto
        {
            Id = r.Id, IdOrden = r.OrdenId, Nhcl = r.PacienteId, Paciente = PacienteNombre(r.PacienteId), Medico = r.Responsable,
            IdSala = Registros("salas").FirstOrDefault(s => s.Detalle == r.Categoria)?.Id, Sala = r.Categoria, Procedimiento = r.Detalle,
            Fecha = r.Fecha, HoraInicio = r.Fecha.ToString("HH:mm"), HoraFin = r.Fecha.AddHours(1).ToString("HH:mm"), IdLocalidad = 1, Estado = "A"
        }).ToList(),
        GuardarPiso = GuardarPisoOriginalDemo, GuardarConsultorio = GuardarConsultorioOriginalDemo,
        GuardarSala = GuardarSalaOriginalDemo, GuardarJaula = GuardarJaulaOriginalDemo,
        Estado = CambiarEstadoOrganizacionDemo, Ruta = RutaOriginalDemo
    };
    private List<ConsultorioClinicoDto> ConsultoriosOriginalDemo() => Registros("consultorios").Select(r => new ConsultorioClinicoDto
    {
        Id = r.Id, Nombre = r.Detalle, IdPiso = r.OrigenId, Piso = Datos.PisosDemo.FirstOrDefault(p => p.Id == r.OrigenId)?.Nombre ?? r.Responsable,
        Estado = r.Estado == "Inactivo" ? "I" : "A"
    }).ToList();
    private List<SalaQuirofanoDto> SalasOriginalDemo() => Registros("salas").Select(r => new SalaQuirofanoDto
    {
        Id = r.Id, Codigo = r.Detalle, Observacion = r.Notas, IdPiso = r.OrigenId, IdLocalidad = 1, Localidad = Sucursal,
        Piso = Datos.PisosDemo.FirstOrDefault(p => p.Id == r.OrigenId)?.Nombre ?? r.Responsable, Activa = r.Estado != "Inactiva"
    }).ToList();
    private List<JaulaClinicaDto> JaulasOriginalDemo() => Registros("jaulas").Select(r =>
    {
        var c = ConsultoriosOriginalDemo().FirstOrDefault(c => c.Id == r.OrigenId);
        return new JaulaClinicaDto { Id = r.Id, Codigo = r.Detalle, Observacion = r.Notas, IdLocalidad = 1, Localidad = Sucursal,
            IdConsultorio = r.OrigenId, Consultorio = c?.Nombre ?? r.Responsable, IdPiso = c?.IdPiso ?? 0, Piso = c?.Piso ?? "",
            Estado = r.Estado == "Inactiva" ? "I" : "A", Ocupada = r.Estado == "Ocupada", OrdenActual = r.OrdenId > 0 ? r.OrdenId : null,
            NhclActual = r.PacienteId > 0 ? r.PacienteId : null, PacienteActual = r.PacienteId > 0 ? PacienteNombre(r.PacienteId) : "" };
    }).ToList();
    private bool GuardarPisoOriginalDemo(PisoClinicoDto p)
    {
        if (!VistaPermitidaDemo("consultorios") || p.IdLocalidad != 1 || string.IsNullOrWhiteSpace(p.Nombre)
            || Datos.PisosDemo.Any(x => x.Id != p.Id && x.Nombre.Equals(p.Nombre.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        var existente = Datos.PisosDemo.FirstOrDefault(x => x.Id == p.Id);
        if (p.Id != 0 && existente is null) return false;
        if (existente is null) Datos.PisosDemo.Add(new() { Id = Siguiente(Datos.PisosDemo.Select(x => x.Id)), Nombre = p.Nombre.Trim(), IdLocalidad = 1, Localidad = Sucursal, Estado = "A" });
        else existente.Nombre = p.Nombre.Trim();
        return true;
    }
    private bool GuardarConsultorioOriginalDemo(ConsultorioClinicoDto c)
    {
        if (!VistaPermitidaDemo("consultorios") || Datos.PisosDemo.FirstOrDefault(p => p.Id == c.IdPiso && p.Estado == "A") is not { } piso || string.IsNullOrWhiteSpace(c.Nombre)
            || Registros("consultorios").Any(r => r.Id != c.Id && r.OrigenId == c.IdPiso && r.Detalle.Equals(c.Nombre.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        var r = Registros("consultorios").FirstOrDefault(r => r.Id == c.Id);
        if (c.Id > 0 && r is null) return false;
        r ??= AgregarRegistro("consultorios", 0, c.Nombre, piso.Nombre);
        r.Detalle = c.Nombre.Trim(); r.Responsable = piso.Nombre; r.OrigenId = c.IdPiso;
        return true;
    }
    private bool GuardarSalaOriginalDemo(SalaQuirofanoDto s)
    {
        if (!VistaPermitidaDemo("salas") || Datos.PisosDemo.FirstOrDefault(p => p.Id == s.IdPiso && p.Estado == "A") is not { } piso || string.IsNullOrWhiteSpace(s.Codigo)
            || Registros("salas").Any(r => r.Id != s.Id && r.Detalle.Equals(s.Codigo.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        var r = Registros("salas").FirstOrDefault(r => r.Id == s.Id);
        if (s.Id > 0 && r is null) return false;
        if (r is not null && Registros("cirugias").Any(c => c.Categoria == r.Detalle && c.Estado is "Programada" or "En cirugía") && (!s.Activa || r.Detalle != s.Codigo.Trim())) return false;
        r ??= AgregarRegistro("salas", 0, s.Codigo, piso.Nombre);
        r.Detalle = s.Codigo.Trim(); r.Responsable = piso.Nombre; r.OrigenId = s.IdPiso; r.Notas = s.Observacion; r.Estado = s.Activa ? "Disponible" : "Inactiva";
        return true;
    }
    private bool GuardarJaulaOriginalDemo(JaulaClinicaDto j)
    {
        if (!VistaPermitidaDemo("jaulas") || j.IdLocalidad != 1 || ConsultoriosOriginalDemo().FirstOrDefault(c => c.Id == j.IdConsultorio && c.IdPiso == j.IdPiso && c.Estado == "A") is not { } consultorio
            || !Datos.PisosDemo.Any(p => p.Id == j.IdPiso && p.Estado == "A") || string.IsNullOrWhiteSpace(j.Codigo)
            || Registros("jaulas").Any(r => r.Id != j.Id && r.OrigenId == j.IdConsultorio && r.Detalle.Equals(j.Codigo.Trim(), StringComparison.OrdinalIgnoreCase))) return false;
        var r = Registros("jaulas").FirstOrDefault(r => r.Id == j.Id);
        if (j.Id > 0 && r is null) return false;
        if (r?.Estado == "Ocupada" && (j.Estado != "A" || r.OrigenId != j.IdConsultorio)) return false;
        r ??= AgregarRegistro("jaulas", 0, j.Codigo, consultorio.Nombre);
        r.Detalle = j.Codigo.Trim(); r.Responsable = consultorio.Nombre; r.OrigenId = j.IdConsultorio; r.Notas = j.Observacion;
        if (r.Estado != "Ocupada") r.Estado = j.Estado == "I" ? "Inactiva" : "Disponible";
        return true;
    }
    private bool CambiarEstadoOrganizacionDemo(string modulo, int id, string estado)
    {
        if (!VistaPermitidaDemo(modulo == "pisos" ? "consultorios" : modulo)) return false;
        if (modulo == "pisos")
        {
            var p = Datos.PisosDemo.FirstOrDefault(x => x.Id == id);
            if (p is null || estado == "I" && (ConsultoriosOriginalDemo().Any(c => c.IdPiso == id && c.Estado == "A") || SalasOriginalDemo().Any(s => s.IdPiso == id && s.Activa))) return false;
            p.Estado = estado; return true;
        }
        var r = Registros(modulo).FirstOrDefault(r => r.Id == id);
        if (r is null || estado == "I" && (r.Estado == "Ocupada" || modulo == "consultorios" && JaulasOriginalDemo().Any(j => j.IdConsultorio == id && j.Estado == "A"))) return false;
        if (estado == "A" && modulo == "consultorios" && !Datos.PisosDemo.Any(p => p.Id == r.OrigenId && p.Estado == "A")) return false;
        if (estado == "A" && modulo == "jaulas" && !ConsultoriosOriginalDemo().Any(c => c.Id == r.OrigenId && c.Estado == "A")) return false;
        r.Estado = estado == "A" ? "Disponible" : modulo == "consultorios" ? "Inactivo" : "Inactiva";
        return true;
    }
}
