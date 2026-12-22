namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private string BusquedaRecepcionDemo = "";
    private DateTime FechaRecepcionDemo = DateTime.Today;
    private string EtapaRecepcionDemo = "";
    private DateTime RecetaDesdeDemo = DateTime.Today.AddDays(-30), RecetaHastaDemo = DateTime.Today;
    private string RecetaIndicacionesDemo = "";
    private IEnumerable<OrdenDemo> OrdenesRecepcionDemo => OrdenesVisibles.Where(o=>o.Fecha.Date==FechaRecepcionDemo.Date && (EtapaRecepcionDemo=="" || o.Estado==EtapaRecepcionDemo));
    private IEnumerable<OrdenDemo> HistorialRecetasDemo => Ordenes.Where(o=>Registros("recetas").Any(r=>r.OrdenId==o.Id&&r.Fecha.Date>=RecetaDesdeDemo.Date&&r.Fecha.Date<=RecetaHastaDemo.Date)).OrderByDescending(o=>o.Fecha);
    private OrdenDemo? OrdenRecetaDemo => Ordenes.FirstOrDefault(o=>o.Id==FiltroOrdenModulo);
    private IEnumerable<Registro> ItemsRecetaDemo => Registros("recetas").Where(r=>FiltroOrdenModulo>0&&r.OrdenId==FiltroOrdenModulo);
    private void SeleccionarOrdenRecetaDemo(int id,bool navegar=true)
    {
        var o=Ordenes.FirstOrDefault(o=>o.Id==id);
        FiltroOrdenModulo=o?.Id??0;PacienteOrdenModulo=o?.PacienteId??0;
        RecetaIndicacionesDemo=o?.Indicaciones??"";MedicamentoDemo=PosologiaDemo="";CantidadRecetaDemo=1;
        if(navegar)NavegarDemo("recetas",o?.Id);
    }
    private void AgregarItemRecetarioDemo()
    {
        if(OrdenRecetaDemo is not { Estado:"Consulta" } o){Error="Seleccione una orden clínica editable.";return;}
        if(!Productos.Any(p=>p.Nombre==MedicamentoDemo)){Error="Seleccione un medicamento del catálogo.";return;}
        RegistrarRecetaFlujoDemo(o);
    }
    private void EliminarItemRecetarioDemo(Registro r)
    {
        if(OrdenRecetaDemo is not { Estado:"Consulta" } o)return;
        var detalle=o.Detalles.FirstOrDefault(d=>d.Tipo=="Receta"&&d.RegistroId==r.Id);
        if(detalle is null){Error="Esta receta no se puede modificar.";return;}
        QuitarDetalleFlujoDemo(o,detalle);
    }
    private void GuardarIndicacionesRecetaDemo()
    {
        if(OrdenRecetaDemo is not { Estado:"Consulta" } o)return;
        o.Indicaciones=RecetaIndicacionesDemo;Aviso("Indicaciones generales guardadas.");
    }
    private void CambiarProcedimientoRecepcionDemo()
    {
        if(EditOrden.Procedimiento){EditOrden.ControlRevision=false;EditOrden.TipoConsulta="Procedimiento";}
        else EditOrden.TipoConsulta="Consulta general";
    }
    private void CambiarControlRecepcionDemo()
    {
        if(EditOrden.ControlRevision){EditOrden.Procedimiento=false;EditOrden.TriajeMedico=true;EditOrden.TipoConsulta="Control / Revisión";}
        else EditOrden.TipoConsulta="Consulta general";
    }
    private async Task AccionRecepcionDemo(OrdenDemo o, Microsoft.AspNetCore.Components.ChangeEventArgs e)
    {
        switch(e.Value?.ToString())
        {
            case "triaje": if(o.Estado=="Triaje")AbrirDesdeCola(o.Id);break;
            case "soap": if(o.Estado=="Triaje"){Error="Finaliza el triaje antes de abrir la anamnesis.";return;}AbrirDesdeCola(o.Id);break;
            case "hosp": AbrirModuloOrdenDemo("monitoreo",o);break;
            case "kardex": AbrirModuloOrdenDemo("signos",o);break;
            case "quir": AbrirModuloOrdenDemo("anestesia",o);break;
            case "proforma": AbrirModuloOrdenDemo("prefactura",o);break;
            case "espera": if(o.Estado=="Finalizada"){Error="Una orden finalizada no se puede reabrir desde la demo.";return;}OrdenEnEsperaDemo(o.Id);break;
            case "anular": await AnularOrdenDemo(o.Id);break;
        }
    }
    private string BuscarDiagnosticoDemo="";
    private bool VerPrefacturaAnamnesisDemo;
    private void ElegirDiagnosticoDemo(OrdenDemo o,Registro d)
    {
        o.CodigoDiagnostico=d.Responsable;o.Diagnostico=d.Detalle;BuscarDiagnosticoDemo="";
    }
    private void AgregarDiagnosticoListaDemo(OrdenDemo o)
    {
        if(string.IsNullOrWhiteSpace(o.Diagnostico)){Error="Registre el detalle del diagnóstico.";return;}
        o.DiagnosticosRegistrados.Add((o.CodigoDiagnostico,o.DiagnosticoTipo,o.Diagnostico));o.CodigoDiagnostico=o.Diagnostico="";Error="";
    }
    private void AgregarAntecedenteListaDemo(OrdenDemo o)
    {
        if(string.IsNullOrWhiteSpace(o.Antecedentes)){Error="Registre la descripción del antecedente.";return;}
        o.AntecedentesRegistrados.Add((o.Alimentacion,o.Convivencia,o.Antecedentes));o.Alimentacion=o.Convivencia=o.Antecedentes="";Error="";
    }
}