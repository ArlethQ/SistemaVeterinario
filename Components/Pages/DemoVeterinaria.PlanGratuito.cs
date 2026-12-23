using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    // Esta suscripción es exclusivamente ficticia. No se obtiene de la sesión,
    // ni puede cambiarse desde la demo.
    private static PlanVeterinaria PlanGratuitoDemo => CatalogoSuscripciones.Obtener("gratuito");
    private bool VistaCuentaDemo(string id) => DemoSesion.Cuenta is { } cuenta && cuenta.VenceUtc>DateTimeOffset.UtcNow && cuenta.VistasPermitidas.Contains(id);
    private bool VistaPermitidaDemo(string id)=>VistaCuentaDemo(id)&&(UsuarioPruebaDemo is null||id=="inicio"||PermisosPorUsuarioDemo.TryGetValue(UsuarioPruebaDemo.Id,out var permisos)&&DemoCatalogoVistas.Expandir(permisos,ExclusionesUsuarioDemo.GetValueOrDefault(UsuarioPruebaDemo.Id),Menu.Where(v=>VistaCuentaDemo(v.Id)).Select(v=>v.Id)).Contains(id));
    private IEnumerable<DemoVista> MenuPlanDemo => Menu.Where(m => VistaPermitidaDemo(m.Id));
    private IEnumerable<DemoVista> MenuVisibleDemo => MenuPlanDemo.Where(m =>
        !Datos.Extra.Ocultos.Contains(m.Id));
    private bool PuedeAccederDemo(string vista)
    {
        if (VistaPermitidaDemo(vista)) return true;
        Error = "Esta sección no fue habilitada para tu cuenta demo.";
        return false;
    }

    // Solo se aceptan sufijos que representan identificadores de ejemplo de
    // las pantallas que tienen navegación por paciente u orden. No se permite
    // interpretar rutas arbitrarias como subrutas de una vista autorizada.
    private static bool ContextoRutaPermitidoDemo(string id, string sufijo)
    {
        if (sufijo.Length == 0) return true;
        var partes = sufijo.Split('/');
        if (partes.Any(p => !int.TryParse(p, out var n) || n <= 0)) return false;
        return id switch
        {
            "triaje" or "anamnesis" or "recetas" => partes.Length <= 2,
            "historial" or "apuntes" or "expediente" or "nuevafactura" or "prefactura" or "farmacia" => partes.Length == 1,
            _ when ModulosClinicaDemo.Contains(id) => partes.Length <= 2,
            _ => false
        };
    }

    private IReadOnlyList<CitaMedicaDto> CitasDashboardOriginalDemo => Citas.Select(c => new CitaMedicaDto
    {
        CiId=c.Id, CiNhcl=c.PacienteId, CiNombre=TutorNombre(c.PacienteId), CiNombreMas=PacienteNombre(c.PacienteId),
        CiFecha=c.Fecha, CiHora=c.Hora.ToString("HH:mm"), CiEstadoCita=c.Estado switch {"Confirmada"=>"C","Recibida"=>"A","Cancelada"=>"X",_=>"N"}
    }).ToList();

    private bool PermiteRutaDashboardDemo(string ruta)
    {
        var clave=ruta.Trim('/');
        if (clave=="contabilidad/saldo-documentos") return VistaPermitidaDemo("facturas");
        var destino=DemoCatalogoVistas.Rutas.FirstOrDefault(x=>x.Value.Equals(clave,StringComparison.OrdinalIgnoreCase)).Key;
        return destino is not null && VistaPermitidaDemo(destino);
    }
    private bool PersonalizarAccesosDemo;
    private readonly HashSet<string> AccesosOcultosDemo = [];
    private static readonly (string Id, string Nombre, string Icono)[] AccesosDashboardDemo =
    [
        ("ordenes", "Nueva Orden", "bi-plus-square-fill"),
        ("agenda", "Agenda de Citas", "bi-calendar2-check"),
        ("pacientes", "Pacientes", "bi-people"),
        ("nuevafactura", "Facturación", "bi-receipt")
    ];
    private void AlternarAccesoDashboardDemo(string id)
    {
        if (!VistaPermitidaDemo(id)) return;
        if (!AccesosOcultosDemo.Remove(id)) AccesosOcultosDemo.Add(id);
    }

    private const string ProfesionalDemo = "Dra. Demo";
    private IEnumerable<string> ProfesionalesDemo =>
        Registros("usuarios").Where(r => r.Estado == "Activo" && r.Responsable == "Médico").Select(r => r.Detalle);
    private bool TieneProfesionalDemo(string medico) =>
        ProfesionalesDemo.Contains(medico) || medico == "Administrador Demo";

    private bool TieneSaldoDocumentoDemo()
    {
        if (Extra.DocumentosDisponibles > 0) return true;
        Error = "No tienes documentos disponibles en la demo. Consulta la opción Recargar documentos.";
        return false;
    }

    private void InvitarTutorDemo(PacienteDemo p)
    {
        if (!Registros("movil").Any(r => r.PacienteId == p.Id))
            AgregarRegistro("movil", p.Id, "Invitación de prueba", "Administrador Demo").Estado = "Invitado (demo)";
        Aviso("Invitación a e-ForPets simulada. No se envió ningún correo.");
    }
    private static string IconoSubgrupoFacturaDemo(string grupo) => grupo switch
    {
        "Facturas" => "bi-receipt",
        "Emisión de otros Documentos" => "bi-file-earmark-plus",
        "Documentos Generados" => "bi-folder2-open",
        _ => "bi-gear"
    };
    private IReadOnlyList<UsuarioRecordatorio> UsuariosRecordatorioDemo =>
        Registros("usuarios").Where(r=>r.Estado=="Activo").Select(r=>new UsuarioRecordatorio{Id=r.Id,Nombre=r.Detalle}).ToList();
    private RecordatorioResumen RecordatoriosOriginalDemo()=>new()
    {
        Items=Registros("recordatorios").Select(r=>new RecordatorioItem{
            Clave=$"DEMO-{r.Id}",Id=r.Id,Categoria=r.Categoria switch {"Vacuna" or "Desparasitación"=>"Vacunación","Control"=>"Seguimiento","Cita"=>"Agenda",_=>r.Categoria},
            Titulo=r.Detalle,Detalle=(r.PacienteId>0?PacienteNombre(r.PacienteId)+" · ":"")+r.Notas,
            Fecha=r.Fecha,Prioridad=r.Prioridad,Responsable=r.Responsable,Completado=r.Estado=="Completado",Leido=r.LeidoDemo,
            CorreoEstado=r.AvisoTutor?"Simulado":"-"
        }).OrderBy(r=>r.Fecha).ToList()
    };
    private string? GuardarRecordatorioOriginalDemo(RecordatorioNuevo f)
    {
        if(string.IsNullOrWhiteSpace(f.Titulo)||f.Fecha==default)return "Completa título y fecha.";
        if(f.Categoria is not ("General" or "Agenda" or "Vacunación" or "Seguimiento" or "Facturación" or "Administración"))return "Selecciona una categoría del plan.";
        if(f.EnviarCorreo&&(f.Categoria is not ("Agenda" or "Vacunación" or "Seguimiento")||!Pacientes.Any(p=>p.Id==f.Nhcl)))return "Selecciona un paciente de prueba válido para simular el aviso.";
        var responsable=f.Responsable==0?"Administrador Demo":UsuariosRecordatorioDemo.FirstOrDefault(u=>u.Id==f.Responsable)?.Nombre;
        if(responsable is null)return "Selecciona un responsable válido.";
        var r=AgregarRegistro("recordatorios",f.EnviarCorreo?f.Nhcl:0,f.Titulo.Trim(),responsable);
        r.Categoria=f.Categoria;r.Fecha=f.Fecha;r.Prioridad=f.Prioridad;r.Notas=f.Detalle;r.AvisoTutor=f.EnviarCorreo;
        Registrar("Recordatorio registrado");return null;
    }
    private void CompletarRecordatorioDemo(int id)
    {
        if(Registros("recordatorios").FirstOrDefault(r=>r.Id==id) is { } r){r.Estado="Completado";r.LeidoDemo=true;Registrar("Recordatorio completado");}
    }
    private void LeerRecordatoriosDemo(IEnumerable<int> ids)
    {
        foreach(var r in Registros("recordatorios").Where(r=>ids.Contains(r.Id)))r.LeidoDemo=true;
    }

    private string TipoVacunaDemo="Vacunación",ProductoVacunaDemo="",ObservacionVacunaDemo="";
    private DateTime FechaVacunaDemo=DateTime.Today;
    private DateTime? ProximaVacunaDemo=DateTime.Today.AddYears(1);
    private IReadOnlyList<VacunaPacienteDto> VacunasOriginalDemo(int paciente)=>Registros("vacunas").Where(r=>r.PacienteId==paciente).Select(r=>new VacunaPacienteDto
    {
        VacunaId=r.Id,Nhcl=r.PacienteId,Orden=r.OrdenId,Fecha=r.Fecha,FechaRevacunacion=r.ProximaDemo,
        NombreVacuna=r.Detalle,ObservacionVacuna=r.Notas,Tipo=r.Categoria=="Control"?"Vacunación":r.Categoria,NombreMedico=r.Responsable
    }).ToList();
    private void RegistrarVacunaDemo(OrdenDemo orden)
    {
        if(Vista!="anamnesis"||orden.Estado!="Consulta"||Seleccionada?.Id!=orden.Id)return;
        if(string.IsNullOrWhiteSpace(ProductoVacunaDemo)||FechaVacunaDemo.Date>DateTime.Today||ProximaVacunaDemo?.Date<FechaVacunaDemo.Date){Error="Revisa el producto y las fechas de aplicación.";return;}
        var r=AgregarRegistro("vacunas",orden.PacienteId,ProductoVacunaDemo.Trim(),orden.Medico);
        r.OrdenId=orden.Id;r.Categoria=TipoVacunaDemo;r.Fecha=FechaVacunaDemo;r.ProximaDemo=ProximaVacunaDemo;r.Notas=ObservacionVacunaDemo;
        if(ProximaVacunaDemo is DateTime fecha)
        {
            var aviso=AgregarRegistro("recordatorios",orden.PacienteId,"Próxima aplicación: "+r.Detalle,orden.Medico);
            aviso.Categoria="Vacunación";aviso.Fecha=fecha;
        }
        ProductoVacunaDemo=ObservacionVacunaDemo="";Registrar("Aplicación preventiva registrada");Aviso("Aplicación registrada en el carnet de prueba.");
    }
    private string VistaAgendaDemo="semana", EspecialidadAgendaDemo="";
    private IEnumerable<CitaDemo> CitasAgendaFiltradasDemo=>Citas.Where(c=>(MedicoAgenda==""||c.Medico==MedicoAgenda)&&(EspecialidadAgendaDemo==""||c.Especialidad==EspecialidadAgendaDemo));
    private IEnumerable<CitaDemo> CitasDiaAgendaDemo=>CitasAgendaFiltradasDemo.Where(c=>c.Fecha.Date==FechaAgenda.Date);
    private DateTime[] SemanaAgendaDemo=>Enumerable.Range(0,7).Select(i=>FechaAgenda.Date.AddDays(-(((int)FechaAgenda.DayOfWeek+6)%7)+i)).ToArray();
    private void CambiarAgendaDemo(string vista){VistaAgendaDemo=vista;TodasFechas=vista=="historial";Filtro=EstadoFiltro="";}
    private string? MedicoCasillaAgendaDemo(DateTime dia,TimeSpan hora)=> (MedicoAgenda==""?ProfesionalesDemo.Append("Administrador Demo"):new[]{MedicoAgenda}).FirstOrDefault(m=>HorariosProgramadosDemo(new CitaDemo{Medico=m,Fecha=dia}).Any(h=>h.TimeOfDay==hora));
    private bool HorarioLibreAgendaDemo(DateTime dia,TimeSpan hora)=>MedicoCasillaAgendaDemo(dia,hora) is not null;
    private void AbrirCasillaAgendaDemo(DateTime dia,TimeSpan hora){var medico=MedicoCasillaAgendaDemo(dia,hora);if(medico is null)return;FechaAgenda=dia;NuevaCita();EditCita.Medico=medico;EditCita.Hora=dia+hora;EditCita.Especialidad=EspecialidadAgendaDemo==""?"Medicina general":EspecialidadAgendaDemo;}
    private string EstadoSriDemo="", EstadoCobroFiltroDemo="";
    private DateTime? FechaFacturaDesdeDemo, FechaFacturaHastaDemo;
    private IEnumerable<Registro> FacturasFiltradasDemo=>Registros("facturas").Where(r=>Coincide(Folio(r.Id)+" "+TutorNombre(r.PacienteId)+" "+Pacientes.FirstOrDefault(p=>p.Id==r.PacienteId)?.Documento+" "+r.Detalle,Filtro)
        && (FechaFacturaDesdeDemo is null||r.Fecha.Date>=FechaFacturaDesdeDemo.Value.Date)&&(FechaFacturaHastaDemo is null||r.Fecha.Date<=FechaFacturaHastaDemo.Value.Date)
        && (EstadoSriDemo is "" or "pendiente") &&(EstadoCobroFiltroDemo==""||(EstadoCobroFiltroDemo=="pendiente"?SaldoFacturaDemo(r)>0:SaldoFacturaDemo(r)<=0))).OrderByDescending(r=>r.Id);
    private void LimpiarFiltrosFacturasDemo(){Filtro=EstadoSriDemo=EstadoCobroFiltroDemo="";FechaFacturaDesdeDemo=FechaFacturaHastaDemo=null;}
    private Registro? UsuarioPruebaDemo;
    private string FiltroUsuarioPermisosDemo="",FiltroModuloPermisosDemo="";
    private static string InicialesUsuarioDemo(Registro u)=>string.Concat(u.Detalle.Split(' ',StringSplitOptions.RemoveEmptyEntries).Take(2).Select(s=>char.ToUpperInvariant(s[0])));
    private IReadOnlyCollection<MenuItemModel> MenusEditorDemo=>DemoCatalogoVistas.MenuEditor(Menu.Where(m=>VistaCuentaDemo(m.Id)));
    private HashSet<int> PermisosEditorDemo=>PermisosDemo.Select(DemoCatalogoVistas.IdEditor).ToHashSet();
    private void CambiarEditorDemo((int Id,bool Marcado) p){if(DemoCatalogoVistas.ClaveEditor(p.Id) is { } id)CambiarPermiso(id,p.Marcado);}
    private void CambiarGrupoEditorDemo((int[] Ids,bool Marcado) p){foreach(var id in p.Ids.Select(DemoCatalogoVistas.ClaveEditor).OfType<string>())CambiarPermiso(id,p.Marcado);}
    private void ProbarUsuarioDemo(){if(!VistaCuentaDemo("permisos")||EsAdministradorPermisosDemo||UsuarioPermisosActual is not {Estado:"Activo"} u)return;GuardarPermisosUsuarioDemo();UsuarioPruebaDemo=u;CambiarVista("inicio");Aviso("Estás probando los permisos del usuario ficticio. Puedes regresar desde el menú de cuenta.");}
    private void VolverAdministradorDemo(){UsuarioPruebaDemo=null;CambiarVista("inicio");Aviso("Volviste a los permisos de la cuenta demo.");}
}
