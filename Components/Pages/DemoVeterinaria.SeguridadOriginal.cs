using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private Registro? EditorUsuarioOriginalDemo, UsuarioClaveDemo, EditorRolDemo, RegistroAuditoriaDemo;
    private string ClaveUsuarioDemo="",FiltroModuloRolDemo="";
    private readonly Dictionary<string,HashSet<string>> PermisosRolesDemo=new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> PermisosRolBorradorDemo=new(StringComparer.OrdinalIgnoreCase), ExclusionesRolBorradorDemo=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,HashSet<string>> ExclusionesRolesDemo=new(StringComparer.OrdinalIgnoreCase);
    private IEnumerable<string> ExclusionesRolDemo(string? rol)=>rol is not null&&ExclusionesRolesDemo.TryGetValue(rol,out var ids)?ids:[];
    private string LoginUsuarioDemo(Registro r)=>string.IsNullOrWhiteSpace(r.LoginUsuario)?"demo-"+r.Id:r.LoginUsuario;
    private void AbrirUsuarioOriginalDemo(Registro? usuario=null){if(!PuedeAccederDemo("usuarios"))return;EditorUsuarioOriginalDemo=usuario is null?new(){Estado="Activo"}:usuario with{LoginUsuario=LoginUsuarioDemo(usuario)};Error="";}
    private void GuardarUsuarioOriginalDemo()
    {
        if(!PuedeAccederDemo("usuarios")||EditorUsuarioOriginalDemo is not { } u)return;
        if(string.IsNullOrWhiteSpace(u.Detalle)||string.IsNullOrWhiteSpace(u.LoginUsuario)||!Registros("roles").Any(r=>r.Detalle==u.Responsable&&r.Estado=="Activo")){Error="Completa nombre, usuario y rol activo.";return;}
        var lista=Registros("usuarios");
        if(lista.Any(x=>x.Id!=u.Id&&LoginUsuarioDemo(x).Equals(u.LoginUsuario,StringComparison.OrdinalIgnoreCase))){Error="El usuario de acceso ya existe en la demo.";return;}
        if(u.Responsable=="Médico"&&u.Estado=="Activo"&&lista.Count(x=>x.Id!=u.Id&&x.Responsable=="Médico"&&x.Estado=="Activo")>=PlanGratuitoDemo.Veterinarios){Error="El plan Gratuito incluye un veterinario.";return;}
        var anterior=lista.FindIndex(x=>x.Id==u.Id);if(anterior<0){u.Id=Siguiente(lista.Select(x=>x.Id));lista.Add(u);}else{if(lista[anterior].Responsable!=u.Responsable){PermisosPorUsuarioDemo.Remove(u.Id);BorradorPermisosDemo.Remove(u.Id);ExclusionesUsuarioDemo.Remove(u.Id);BorradorExclusionesUsuarioDemo.Remove(u.Id);}lista[anterior]=u;}
        EditorUsuarioOriginalDemo=null;Registrar("Usuario guardado: "+u.Detalle);Aviso("Usuario de prueba guardado.");
    }
    private void AlternarUsuarioOriginalDemo(Registro u){if(!PuedeAccederDemo("usuarios")||u.Id==1)return;if(u.Estado!="Activo"&&u.Responsable=="Médico"&&Registros("usuarios").Any(x=>x.Id!=u.Id&&x.Estado=="Activo"&&x.Responsable=="Médico")){Error="El plan Gratuito incluye un veterinario.";return;}u.Estado=u.Estado=="Activo"?"Inactivo":"Activo";Registrar("Estado de usuario actualizado: "+u.Detalle);Aviso("Estado actualizado.");}
    private void AbrirPermisosUsuarioOriginalDemo(Registro u){if(!PuedeAccederDemo("permisos"))return;CambiarVista("permisos");UsuarioPermisosId=u.Id;}
    private void AbrirClaveUsuarioDemo(Registro u){if(!PuedeAccederDemo("usuarios"))return;UsuarioClaveDemo=u;ClaveUsuarioDemo=Error="";}
    private void GuardarClaveUsuarioDemo(){if(!PuedeAccederDemo("usuarios")||UsuarioClaveDemo is null)return;if(ClaveUsuarioDemo.Length<8){Error="La contraseña de prueba debe tener al menos 8 caracteres.";return;}Registrar("Cambio de contraseña simulado: "+UsuarioClaveDemo.Detalle);UsuarioClaveDemo=null;ClaveUsuarioDemo="";Aviso("Cambio simulado, sin modificar las credenciales de acceso.");}
    private IEnumerable<string> PermisosRolPredeterminadoDemo(string? rol)=>rol=="Administrador"?Menu.Where(m=>VistaCuentaDemo(m.Id)).Select(m=>m.Id):rol is not null&&PermisosRolesDemo.TryGetValue(rol,out var p)?p:new[]{"pacientes","agenda","anamnesis"};
    private void AbrirRolOriginalDemo(Registro? rol=null){if(!PuedeAccederDemo("roles"))return;EditorRolDemo=rol is null?new(){Estado="Activo",Responsable="Personalizado"}:rol with{};PermisosRolBorradorDemo=rol is null?new(StringComparer.OrdinalIgnoreCase):PermisosRolPredeterminadoDemo(rol.Detalle).Where(VistaCuentaDemo).ToHashSet(StringComparer.OrdinalIgnoreCase);ExclusionesRolBorradorDemo=new HashSet<string>(ExclusionesRolDemo(rol?.Detalle),StringComparer.OrdinalIgnoreCase);FiltroModuloRolDemo=Error="";}
    private HashSet<int> PermisosRolEfectivosEditorDemo=>DemoCatalogoVistas.Expandir(PermisosRolBorradorDemo,ExclusionesRolBorradorDemo,Menu.Where(v=>VistaCuentaDemo(v.Id)).Select(v=>v.Id)).Select(DemoCatalogoVistas.IdEditor).ToHashSet();
    private HashSet<int> PermisosRolExcluidosEditorDemo=>ExclusionesRolBorradorDemo.Select(DemoCatalogoVistas.IdEditor).ToHashSet();
    private HashSet<int> PermisosRolEditorDemo=>PermisosRolBorradorDemo.Select(DemoCatalogoVistas.IdEditor).ToHashSet();
    private void CambiarPermisoRolEditorDemo((int Id,bool Marcado) p){if(EditorRolDemo is null||EditorRolDemo.Detalle=="Administrador"||DemoCatalogoVistas.ClaveEditor(p.Id) is not { } id||!VistaCuentaDemo(id))return;if(p.Marcado){PermisosRolBorradorDemo.Add(id);ExclusionesRolBorradorDemo.Remove(id);}else{PermisosRolBorradorDemo.Remove(id);ExclusionesRolBorradorDemo.Add(id);}}
    private void CambiarGrupoRolEditorDemo((int[] Ids,bool Marcado) p){foreach(var id in p.Ids)CambiarPermisoRolEditorDemo((id,p.Marcado));}
    private void GuardarRolOriginalDemo(){if(!PuedeAccederDemo("roles")||EditorRolDemo is not { } r||r.Detalle=="Administrador")return;var lista=Registros("roles");if(string.IsNullOrWhiteSpace(r.Detalle)||lista.Any(x=>x.Id!=r.Id&&x.Detalle.Equals(r.Detalle,StringComparison.OrdinalIgnoreCase))){Error="Registra un nombre de rol único.";return;}var idx=lista.FindIndex(x=>x.Id==r.Id);if(idx<0){r.Id=Siguiente(lista.Select(x=>x.Id));lista.Add(r with{});}else{var anterior=lista[idx].Detalle;if(anterior!=r.Detalle){PermisosRolesDemo.Remove(anterior);ExclusionesRolesDemo.Remove(anterior);foreach(var u in Registros("usuarios").Where(u=>u.Responsable==anterior))u.Responsable=r.Detalle;}lista[idx]=r with{};}PermisosRolesDemo[r.Detalle]=PermisosRolBorradorDemo.Where(VistaCuentaDemo).ToHashSet(StringComparer.OrdinalIgnoreCase);ExclusionesRolesDemo[r.Detalle]=new HashSet<string>(ExclusionesRolBorradorDemo,StringComparer.OrdinalIgnoreCase);BorradorPermisosDemo.Clear();BorradorExclusionesUsuarioDemo.Clear();Registrar("Rol guardado: "+r.Detalle);Aviso("Rol y permisos guardados en la demo.");}
    private DateTime DesdeAuditoriaDemo=DateTime.Today.AddDays(-30),HastaAuditoriaDemo=DateTime.Today;
    private string TipoAuditoriaDemo="";
    private static string TipoActividadDemo(Registro r)=>r.Detalle.Contains("Inicio",StringComparison.OrdinalIgnoreCase)?"Inicio":r.Detalle.Contains("guardad",StringComparison.OrdinalIgnoreCase)||r.Detalle.Contains("registrad",StringComparison.OrdinalIgnoreCase)?"Guardado":"Otro";
    private IEnumerable<Registro> AuditoriaFiltradaDemo=>Registros("auditoria").Where(r=>r.Fecha.Date>=DesdeAuditoriaDemo.Date&&r.Fecha.Date<=HastaAuditoriaDemo.Date&&Coincide(r.Responsable+" "+r.Detalle,Filtro)&&(TipoAuditoriaDemo==""||TipoActividadDemo(r)==TipoAuditoriaDemo)).OrderByDescending(r=>r.Id);
    private void LimpiarAuditoriaDemo(){DesdeAuditoriaDemo=DateTime.Today.AddDays(-30);HastaAuditoriaDemo=DateTime.Today;TipoAuditoriaDemo=Filtro="";}
    private int ProductoCargoProformaDemo,CantidadCargoProformaDemo=1;
    private void SeleccionarProformaOriginalDemo(int orden,int paciente){if(!PuedeAccederDemo("prefactura"))return;FiltroOrdenModulo=orden;PacienteOrdenModulo=paciente;NavegarDemo("prefactura",orden);}
    private void AgregarCargoProformaOriginalDemo(int orden,int paciente){if(!PuedeAccederDemo("prefactura"))return;if(CantidadCargoProformaDemo<1||Productos.FirstOrDefault(x=>x.Id==ProductoCargoProformaDemo&&x.Estado=="Activo") is not { } p){Error="Selecciona un producto y cantidad válida.";return;}var r=AgregarRegistro("prefactura",paciente,p.Nombre,"Administrador Demo",p.Precio*CantidadCargoProformaDemo);r.OrdenId=orden;r.Cantidad=CantidadCargoProformaDemo;r.Categoria="Consulta";r.Notas="Cargo manual de prueba";ProductoCargoProformaDemo=0;CantidadCargoProformaDemo=1;Aviso("Cargo agregado a la proforma.");}
    private void QuitarCargoProformaOriginalDemo(Registro r){if(VistaPermitidaDemo("prefactura")&&r.Estado=="Pendiente"&&r.Notas=="Cargo manual de prueba")Registros("prefactura").Remove(r);}
    private void EmitirProformaOriginalDemo(int orden){if(!PuedeAccederDemo("prefactura")||!Registros("prefactura").Any(r=>r.OrdenId==orden&&r.Estado=="Pendiente")){Error="La orden no tiene cargos pendientes.";return;}Registrar("Proforma de prueba emitida: "+Folio(orden));Aviso("Proforma de prueba guardada. Aún no es una factura electrónica.");}
    private List<BitacoraDto> AuditoriaCompartidaDemo()=>Registros("auditoria").Select(r=>new BitacoraDto
    {
        Id=r.Id,Fecha=r.Fecha,Usuario=r.Responsable,Sucursal=Sucursal,Detalle=r.Detalle,
        Accion=TipoActividadDemo(r) switch {"Inicio"=>AccionBitacora.InicioSesion,"Guardado"=>AccionBitacora.Actualizacion,_=>AccionBitacora.OtraActividad}
    }).ToList();
    private int DepurarAuditoriaCompartidaDemo(DateTime fecha)
    {
        if(!VistaPermitidaDemo("auditoria"))return 0;
        return Registros("auditoria").RemoveAll(r=>r.Fecha.Date<fecha.Date&&r.Fecha.Date<DateTime.Today&&!r.Detalle.Contains("orden",StringComparison.OrdinalIgnoreCase));
    }
}
