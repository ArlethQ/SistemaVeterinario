using HosvetKardex.Web.Models;
using Microsoft.AspNetCore.Components;

namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private static readonly HashSet<string> ModulosClinicaDemo=["signos","monitoreo","evoluciones","transfusion","epicrisis","documentos","pausa","anestesia","protocolo","recuperacion"];
    private static readonly HashSet<string> ModulosQuirofanoDemo=["pausa","anestesia","protocolo","recuperacion"];
    private string TabClinicoDemo="";private DateTime FechaHojaDemo=DateTime.Today;
    private string FiltroClinicoDemo="";private string SeleccionProductoFichaDemo="";
    private bool VerSoloEvolucionOrdenDemo=true;
    private string TextoEvolucionDemo="";private DateTime FechaEvolucionDemo=DateTime.Now;
    private string DocumentoTituloDemo="",DocumentoTextoDemo="";
    private string CondicionEgresoDemo="Estable";
    private int IdCirugiaClinicaDemo;
    private sealed class HojaClinicaDemo
    {
        public Dictionary<string,string> Texto=new();
        public Dictionary<string,decimal> Valores=new();
        public Dictionary<string,decimal> Constantes=new();
        public List<LineaHojaDemo> Medicacion=[];
        public List<(DateTime Fecha,string Texto,string Tipo)> Notas=[];
        public List<(DateTime Fecha,string Tipo,string Descripcion,decimal Ml)> Fluidos=[];
        public List<(string Rol,string Profesional)> Equipo=[];
        public List<(string Nombre,string Comentario)> Archivos=[];
        public PausaSeguridadDto Pausa=new();
        public bool Guardada;
    }
    private sealed class LineaHojaDemo
    {
        public int ProductoId;public string Seccion="",Nombre="",Via="",Ritmo="";public decimal Cantidad=1,Dosis;public HashSet<int> Horas=[];public HashSet<int> Confirmadas=[];
    }
    private OrdenDemo? OrdenClinicaActualDemo=>Ordenes.FirstOrDefault(o=>o.Id==FiltroOrdenModulo);
    private IEnumerable<Registro> HospitalesClinicosDemo=>Registros("hospital").Where(r=>r.OrdenId>0&&r.Estado is "Hospitalizado" or "Alta");
    private IEnumerable<Registro> CirugiasClinicasDemo=>Registros("cirugias").Where(r=>r.OrdenId>0&&r.Estado is "Programada" or "En cirugía" or "Finalizada");
    private IEnumerable<OrdenDemo> OrdenesClinicaDemo=>Ordenes.Where(o=>(ModulosQuirofanoDemo.Contains(Vista)?CirugiasClinicasDemo.Any(r=>r.OrdenId==o.Id):HospitalesClinicosDemo.Any(r=>r.OrdenId==o.Id)));
    private IReadOnlyList<OrdenActivaResumenDto> OrdenesPausaDemo=>Ordenes.Where(o=>CirugiasClinicasDemo.Any(r=>r.OrdenId==o.Id)).Select(o=>new OrdenActivaResumenDto{OrdenAtencionId=o.Id,Nhcl=o.PacienteId,Paciente=PacienteNombre(o.PacienteId),Cliente=TutorNombre(o.PacienteId),Medico=o.Medico,FechaOrden=o.Fecha}).ToList();
    private List<CirugiaOperacionResumenDto> CirugiasPausaDemo(int id)=>CirugiasClinicasDemo.Where(r=>r.OrdenId==id).Select(r=>new CirugiaOperacionResumenDto{IdCirugia=r.Id,IdOrden=id,Nhcl=r.PacienteId,Procedimiento=r.Detalle,Fecha=r.Fecha,Medico=r.Responsable,Anestesiologo="Equipo Demo",TienePausa=Datos.Hojas.TryGetValue($"pausa/{id}/{r.Id}",out var hoja)&&hoja.Guardada}).ToList();
    private HojaClinicaDemo ObtenerHojaClinicaDemo(string modulo,int orden,int cirugia=0)
    {
        var k=$"{modulo}/{orden}/{cirugia}";
        if(modulo is "signos" or "monitoreo")k+=$"/{FechaHojaDemo:yyyyMMdd}";
        if(!Datos.Hojas.TryGetValue(k,out var h))Datos.Hojas[k]=h=new();
        return h;
    }
    private PausaSeguridadDto CargarPausaDemo(int orden,int cirugia)=>ObtenerHojaClinicaDemo("pausa",orden,cirugia).Pausa;
    private void GuardarPausaDemo(PausaSeguridadDto p)
    {
        if(!CirugiasClinicasDemo.Any(r=>r.OrdenId==p.IdOrden))return;
        var h=ObtenerHojaClinicaDemo("pausa",p.IdOrden,p.IdCirugia);h.Pausa=p;h.Guardada=true;
        if(Registros("pausa").FirstOrDefault(r=>r.OrdenId==p.IdOrden) is { } r)r.Estado="Completa";
        Registrar("Pausa de seguridad guardada "+Folio(p.IdOrden));
    }
    private void SeleccionarOrdenClinicaDemo(int orden)
    {
        var o=Ordenes.FirstOrDefault(o=>o.Id==orden);
        if(o is null){FiltroOrdenModulo=PacienteOrdenModulo=0;NavegarDemo(Vista);return;}
        if(!OrdenesClinicaDemo.Any(x=>x.Id==orden)){Error="La orden no pertenece al módulo clínico seleccionado.";return;}
        FiltroOrdenModulo=orden;PacienteOrdenModulo=o.PacienteId;IdCirugiaClinicaDemo=CirugiasClinicasDemo.FirstOrDefault(r=>r.OrdenId==orden)?.Id??0;
        Error="";NavegarDemo(Vista,orden);
    }
    private HojaClinicaDemo HojaActualClinicaDemo=>ObtenerHojaClinicaDemo(Vista,FiltroOrdenModulo,ModulosQuirofanoDemo.Contains(Vista)?IdCirugiaClinicaDemo:0);
    private bool ClinicaSoloLecturaDemo=>!ModulosQuirofanoDemo.Contains(Vista)&&Vista!="epicrisis"&&Vista!="documentos"&&HospitalesClinicosDemo.Any(r=>r.OrdenId==FiltroOrdenModulo&&r.Estado=="Alta");
    private static string TextoHoja(HojaClinicaDemo h,string c)=>h.Texto.GetValueOrDefault(c,"");
    private static decimal ValorHoja(HojaClinicaDemo h,string c)=>h.Valores.GetValueOrDefault(c,0);
    private static void TextoHoja(HojaClinicaDemo h,string c,ChangeEventArgs e)=>h.Texto[c]=e.Value?.ToString()??"";
    private static void ValorHoja(HojaClinicaDemo h,string c,ChangeEventArgs e){if(decimal.TryParse(e.Value?.ToString(),out var v))h.Valores[c]=v;}
    private void GuardarHojaClinicaDemo()
    {
        if(OrdenClinicaActualDemo is not { } o||ClinicaSoloLecturaDemo)return;
        var h=HojaActualClinicaDemo;
        if(Vista=="monitoreo")
        {
            var agrupadas=h.Medicacion.GroupBy(l=>l.ProductoId).Select(g=>(Id:g.Key,Cantidad:g.Sum(l=>l.Horas.Except(l.Confirmadas).Count()*l.Cantidad))).Where(g=>g.Cantidad>0).ToList();
            if(agrupadas.Any(g=>Productos.FirstOrDefault(p=>p.Id==g.Id) is not { } p||LibreDemo(p)<g.Cantidad)){Error="Existencias insuficientes para confirmar los consumos marcados.";return;}
            foreach(var l in h.Medicacion)
            {
                var horas=l.Horas.Except(l.Confirmadas).ToList();if(horas.Count==0)continue;
                var p=Productos.First(x=>x.Id==l.ProductoId);var cantidad=horas.Count*l.Cantidad;p.Stock-=cantidad;
                var mov=AgregarRegistro("movimientos",0,p.Nombre,"Salida",cantidad:cantidad);mov.Estado="Aplicado";mov.OrdenId=o.Id;
                var cargo=AgregarRegistro("prefactura",o.PacienteId,p.Nombre,"Hospitalización",p.Precio*cantidad,cantidad);cargo.OrdenId=o.Id;cargo.Categoria="Hospitalización";
                l.Confirmadas.UnionWith(horas);
            }
        }
        h.Guardada=true;Registrar(Actual.Nombre+" guardado "+Folio(o.Id));Error="";Aviso("Registro guardado correctamente.");
    }
    private void AgregarLineaFichaDemo(string seccion)
    {
        if(!int.TryParse(SeleccionProductoFichaDemo,out int id)||Productos.FirstOrDefault(p=>p.Id==id) is not { } p){Error="Selecciona un producto del inventario.";return;}
        HojaActualClinicaDemo.Medicacion.Add(new(){ProductoId=p.Id,Nombre=p.Nombre,Seccion=seccion});SeleccionProductoFichaDemo="";Error="";
    }
    private void MarcarHoraFichaDemo(LineaHojaDemo l,int hr,bool marcar){if(l.Confirmadas.Contains(hr))return;if(marcar)l.Horas.Add(hr);else l.Horas.Remove(hr);}
    private void GuardarEvolucionClinicaDemo()
    {
        if(OrdenClinicaActualDemo is not { } o||string.IsNullOrWhiteSpace(TextoEvolucionDemo)||ClinicaSoloLecturaDemo){Error="Registra una nota de evolución.";return;}
        var r=AgregarRegistro("evoluciones",o.PacienteId,"Evolución médica",o.Medico);r.OrdenId=o.Id;r.Fecha=FechaEvolucionDemo;r.Notas=TextoEvolucionDemo;r.Estado="Registrada";TextoEvolucionDemo="";Aviso("Evolución médica guardada.");
    }
    private void GuardarDocumentoClinicoDemo()
    {
        if(OrdenClinicaActualDemo is not { } o||string.IsNullOrWhiteSpace(DocumentoTextoDemo)){Error="Completa el contenido del documento.";return;}
        var tipo=TabClinicoDemo is "alta"?"Alta":TabClinicoDemo is "fallecimiento"?"Fallecimiento":"Consentimiento";
        var r=Registros("documentos").FirstOrDefault(x=>x.OrdenId==o.Id&&x.Categoria==tipo&&x.Estado!="Firmado (demo)")??AgregarRegistro("documentos",o.PacienteId,tipo,o.Medico);
        r.OrdenId=o.Id;r.Categoria=tipo;r.Detalle=string.IsNullOrWhiteSpace(DocumentoTituloDemo)?tipo:DocumentoTituloDemo;r.Notas=DocumentoTextoDemo;r.Estado="Borrador";DocumentoTextoDemo=DocumentoTituloDemo="";Aviso("Documento guardado para firmar.");
    }
    private void FirmarDocumentoClinicoDemo(Registro r)
    {
        r.Estado="Firmado (demo)";Registrar("Firma simulada "+Folio(r.Id));
        if(r.Categoria is "Alta" or "Fallecimiento"&&Registros("hospital").FirstOrDefault(x=>x.OrdenId==r.OrdenId&&x.Estado=="Hospitalizado") is { } h)
        {
            if(r.Categoria=="Fallecimiento"&&Pacientes.FirstOrDefault(p=>p.Id==r.PacienteId) is { } p){p.FechaFallecido=DateTime.Now;p.MotivoFallecido=r.Notas;}
            h.Estado="Alta";var j=Registros("jaulas").FirstOrDefault(x=>x.Id==h.OrigenId&&x.OrdenId==h.OrdenId);if(j is not null){j.Estado="Disponible";j.PacienteId=j.OrdenId=0;}
        }
        Aviso("Documento firmado en la demo. No se usó una firma electrónica real.");
    }
    private void FinalizarProtocoloClinicoDemo()
    {
        GuardarHojaClinicaDemo();if(OrdenClinicaActualDemo is not { } o)return;
        if(!Registros("recuperacion").Any(r=>r.OrdenId==o.Id&&r.OrigenId==IdCirugiaClinicaDemo)){var r=AgregarRegistro("recuperacion",o.PacienteId,"Recuperación quirúrgica",o.Medico);r.OrdenId=o.Id;r.OrigenId=IdCirugiaClinicaDemo;}
        if(Registros("protocolo").FirstOrDefault(r=>r.OrdenId==o.Id) is { } protocolo)protocolo.Estado="Finalizado";
        AbrirModuloOrdenDemo("recuperacion",o);
    }
    private void AltaRecuperacionClinicoDemo()
    {
        GuardarHojaClinicaDemo();if(Registros("recuperacion").FirstOrDefault(r=>r.OrdenId==FiltroOrdenModulo) is { } r)r.Estado="Alta";
        if(CirugiasClinicasDemo.FirstOrDefault(r=>r.Id==IdCirugiaClinicaDemo) is { } c)c.Estado="Finalizada";Aviso("Salida de recuperación registrada.");
    }
    private string NuevoRolEquipoDemo="Cirujano",NuevoProfesionalEquipoDemo="Dra. Demo";
    private string TipoFluidoDemo="Ingreso",DescripcionFluidoDemo="";private decimal MlFluidoDemo;
    private void AgregarFluidoClinicoDemo(){if(MlFluidoDemo<=0||string.IsNullOrWhiteSpace(DescripcionFluidoDemo)){Error="Completa el fluido y volumen.";return;}HojaActualClinicaDemo.Fluidos.Add((DateTime.Now,TipoFluidoDemo,DescripcionFluidoDemo,MlFluidoDemo));MlFluidoDemo=0;DescripcionFluidoDemo="";}
    private async Task ArchivoClinicoDemo(Microsoft.AspNetCore.Components.Forms.InputFileChangeEventArgs e)
    {
        foreach(var f in e.GetMultipleFiles(5)){if(f.Size>15*1024*1024){Error="El tamaño máximo es 15 MB.";continue;}HojaActualClinicaDemo.Archivos.Add((f.Name,"Archivo de demostración (solo nombre; no se guarda en servidor)"));}
        await Task.CompletedTask;
    }
}
