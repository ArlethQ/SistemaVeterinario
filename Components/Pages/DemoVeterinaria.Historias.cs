using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private int NhclApuntesDemo;
    private IReadOnlyList<PacienteApunteHistoriaDto> PacientesApuntesDemo=>Pacientes.Select(p=>new PacienteApunteHistoriaDto{Nhcl=p.Id,IdCliente=p.Id,Paciente=p.Nombre,Propietario=p.Tutor,Cedula=p.Documento,Celular=p.Telefono,Email=p.Email,Sexo=p.Sexo,Especie=p.Especie,Raza=p.Raza,FechaNacimiento=p.Nacimiento}).ToList();
    private List<ApunteHistoriaClinicaDto> ConsultarApuntesDemo(int nhcl)=>Registros("apuntes").Where(r=>r.PacienteId==nhcl&&r.Estado!="Anulado").OrderByDescending(r=>r.Fecha).ThenByDescending(r=>r.Id).Select(r=>new ApunteHistoriaClinicaDto{Id=r.Id,Nhcl=nhcl,IdCliente=nhcl,Fecha=r.Fecha,Observacion=string.IsNullOrWhiteSpace(r.Notas)?r.Detalle:r.Notas,RegistradoPor=r.Responsable}).ToList();
    private void GuardarApunteDemo(ApunteHistoriaClinicaDto a)
    {
        var r=AgregarRegistro("apuntes",a.Nhcl,"Apunte clínico","Administrador Demo");r.Fecha=a.Fecha;r.Notas=a.Observacion;r.Estado="Registrado";Registrar("Apunte registrado "+Folio(a.Nhcl));
    }
    private void AnularApunteDemo(int id){if(Registros("apuntes").FirstOrDefault(r=>r.Id==id)is { } r){r.Estado="Anulado";Registrar("Apunte anulado "+Folio(id));}}
    private void SeleccionarApunteDemo(int nhcl){NhclApuntesDemo=nhcl;NavegarDemo("apuntes",nhcl);}
    private void VerHistoriaDesdeApuntesDemo(int nhcl){if(Pacientes.FirstOrDefault(p=>p.Id==nhcl) is { } p)VerResumen(p);}
    private IReadOnlyList<PacienteMascotaDto> MascotasExpedienteDemo=>Pacientes.Select(p=>new PacienteMascotaDto{MasNhcl=p.Id,MasIdCliente=p.Id,MasNombre=p.Nombre,ClienteNombre=p.Tutor,ClienteCedula=p.Documento,EspecieDescripcion=p.Especie,RazaDescripcion=p.Raza,SexoDescripcion=p.Sexo,MasFechaNace=p.Nacimiento}).ToList();
    private PacienteHeaderDto? CabeceraExpedienteDemo(int nhcl)=>Pacientes.FirstOrDefault(p=>p.Id==nhcl) is { } p?new(){Nhcl=p.Id,PacienteNombre=p.Nombre,ClienteNombre=p.Tutor,ClienteCedula=p.Documento,Sexo=p.Sexo,Especie=p.Especie,Raza=p.Raza,FechaNacimiento=p.Nacimiento,EdadAnios=Math.Max(0,DateTime.Today.Year-p.Nacimiento.Year)}:null;
    private List<FichaMedicaResumenLoteDto> AtencionesExpedienteDemo(int nhcl)=>Ordenes.Where(o=>o.PacienteId==nhcl&&o.Estado is "Consulta" or "Finalizada").OrderByDescending(o=>o.Fecha).Select(o=>new FichaMedicaResumenLoteDto{Orden=o.Id,Nhcl=nhcl,Fecha=o.Fecha,Paciente=PacienteNombre(nhcl),Cliente=TutorNombre(nhcl),Medico=o.Medico,Especialidad=o.Especialidad,Motivo=o.Motivo,Diagnosticos=o.Diagnostico,Peso=o.Peso,Temperatura=o.Temperatura,FrecuenciaCardiaca=o.Frecuencia}).ToList();
    private IReadOnlyList<RecordatorioVacunaDto> SeguimientoRecordatoriosDemo=>Registros("recordatorios").Where(r=>r.PacienteId>0&&(r.AvisoTutor||r.Categoria=="Vacuna"||r.Categoria=="Desparasitación")).Select(r=>new RecordatorioVacunaDto{Nhcl=r.PacienteId,Paciente=PacienteNombre(r.PacienteId),Propietario=TutorNombre(r.PacienteId),QuienManda=r.Responsable,Especialidad="Medicina general",FechaEnvio=DateTime.Today,ProximaRevision=r.Fecha,CorreoEnviado=Pacientes.FirstOrDefault(p=>p.Id==r.PacienteId)?.Email??"",Telefono=Pacientes.FirstOrDefault(p=>p.Id==r.PacienteId)?.Telefono??"",Direccion=Pacientes.FirstOrDefault(p=>p.Id==r.PacienteId)?.Direccion??""}).ToList();
    private IReadOnlyList<AlertaClinicaDto> SeguimientoAlertasDemo=>Ordenes.Where(o=>o.RequiereCirugia).Select(o=>new AlertaClinicaDto{Orden=o.Id,Nhcl=o.PacienteId,FechaEnvio=o.Fecha,Medico=o.Medico,Cliente=TutorNombre(o.PacienteId),Paciente=PacienteNombre(o.PacienteId),Especialidad=o.Especialidad,Pronostico=o.Pronostico,Estado=Registros("cirugias").Any(r=>r.OrdenId==o.Id&&r.Estado=="Finalizada")?"Realizado":Registros("cirugias").Any(r=>r.OrdenId==o.Id&&r.Estado=="En cirugía")?"En Proceso":"Pendiente",Telefono=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Telefono??"",Email=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Email??"",Especie=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Especie??""}).ToList();
    private IReadOnlyList<PacienteFallecidoDto> SeguimientoFallecidosDemo=>Pacientes.Where(p=>p.FechaFallecido.HasValue).Select(p=>new PacienteFallecidoDto{Nhcl=p.Id,Paciente=p.Nombre,Propietario=p.Tutor,Fecha=p.FechaFallecido!.Value,Motivo=p.MotivoFallecido}).ToList();
}
