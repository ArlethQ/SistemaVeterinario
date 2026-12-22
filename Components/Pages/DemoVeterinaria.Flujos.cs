namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    // El identificador de origen vincula cada línea con su receta, informe o consumo.
    private int FacturaOrdenDemo;
    private Registro? FacturaCobroDemo;
    private Registro? FacturaDetalleDemo;
    private Registro? RecetaDetalleDemo;
    private Registro? ResultadoAbiertoDemo;
    private Registro? ResultadoConsultaDemo;
    private Registro? IngresoAbiertoDemo;
    private int JaulaIngresoDemo;
    private int FiltroOrdenModulo;
    private int PacienteOrdenModulo;
    private string IndicacionesIngresoDemo="";
    private string InformeDemo="", MedioCobroDemo="Efectivo", ReferenciaCobroDemo="";
    private decimal ImporteCobroDemo;
    private List<(string Medio,decimal Importe,string Referencia)> PagosCobroDemo=[];
    private int TabFarmaciaDemo;
    private string TabProgramacionDemo="horarios";
    private sealed record TurnoDemo(string Medico,DayOfWeek Dia,TimeSpan Desde,TimeSpan Hasta,string Consultorio);
    private sealed record BloqueoDemo(string Medico,DateTime Fecha,TimeSpan Desde,TimeSpan Hasta,string Motivo);
    private string ProfesionalTurnoDemo="Dra. Demo", ConsultorioTurnoDemo="", MotivoBloqueoDemo="";
    private DayOfWeek DiaTurnoDemo=DayOfWeek.Monday;
    private DateTime DesdeTurnoDemo=DateTime.Today.AddHours(9), HastaTurnoDemo=DateTime.Today.AddHours(17), FechaBloqueoDemo=DateTime.Today;
    private Registro? CirugiaProgramadaDemo;
    private string SalaCirugiaDemo="", CirujanoDemo="Dra. Demo", AyudanteCirugiaDemo="", AnestesiologoDemo="";
    private DateTime FechaCirugiaDemo=DateTime.Today.AddHours(10);
    private string AreaDiagnosticoDemo="";
    private decimal ReservadoDemo(Producto producto)=>Registros("farmacia").Where(r=>r.Estado=="Pendiente"&&r.Detalle==producto.Nombre).Sum(r=>r.Cantidad)+Ordenes.Where(o=>o.Estado=="Consulta").SelectMany(o=>o.Detalles).Where(d=>d.Tipo=="Aplicado"&&d.ProductoId==producto.Id&&!d.Confirmado).Sum(d=>(decimal)d.Cantidad);
    private decimal LibreDemo(Producto producto)=>Math.Max(0,producto.Stock-ReservadoDemo(producto));
    private decimal SaldoFacturaDemo(Registro factura)=>Math.Max(0,factura.Valor-factura.Cobrado);
    private IEnumerable<Registro> CargosFacturaDemo=>FacturaOrdenDemo>0?Registros("prefactura").Where(r=>r.OrdenId==FacturaOrdenDemo&&r.PacienteId==PacienteFactura&&r.Estado=="Pendiente"):Enumerable.Empty<Registro>();
    private void ReiniciarFlujosDemo()
    {
        FacturaOrdenDemo=0;LineasFactura.Clear();FacturaCobroDemo=FacturaDetalleDemo=RecetaDetalleDemo=null;PagosCobroDemo.Clear();ResultadoAbiertoDemo=ResultadoConsultaDemo=IngresoAbiertoDemo=CirugiaProgramadaDemo=null;InformeDemo="";TabFarmaciaDemo=0;AreaDiagnosticoDemo="";FiltroOrdenModulo=PacienteOrdenModulo=0;TabProgramacionDemo="horarios";
    }
    private void AbrirFacturaOrdenDemo(int orden,int paciente)
    {
        if(orden<=0||!Registros("prefactura").Any(r=>r.OrdenId==orden&&r.PacienteId==paciente&&r.Estado=="Pendiente")){Error="Selecciona una orden con cargos pendientes.";return;}
        CambiarVista("nuevafactura",false);FacturaOrdenDemo=orden;PacienteFactura=paciente;NavegarDemo("nuevafactura",orden);
    }
    private void EmitirFacturaFlujoDemo()
    {
        var cargos=CargosFacturaDemo.ToList();
        if(cargos.Count==0&&LineasFactura.Count==0||!Pacientes.Any(p=>p.Id==PacienteFactura)){Error="Selecciona un cliente y agrega al menos un cargo o producto.";return;}
        foreach(var grupo in LineasFactura.GroupBy(l=>l.ProductoId))
        {
            var p=Productos.FirstOrDefault(x=>x.Id==grupo.Key);
            if(p is null||grupo.Sum(l=>l.Cantidad)>LibreDemo(p)){Error="No hay existencias libres suficientes para la factura.";return;}
        }
        var total=TotalFactura;
        var factura=AgregarRegistro("facturas",PacienteFactura,FacturaOrdenDemo>0?"Orden "+Folio(FacturaOrdenDemo):"Factura de productos","Caja Demo",total);
        factura.OrdenId=FacturaOrdenDemo;
        foreach(var r in cargos){r.Estado="Facturada";r.OrigenId=factura.Id;}
        foreach(var l in LineasFactura)
        {
            var p=Productos.First(x=>x.Id==l.ProductoId);p.Stock-=l.Cantidad;
            var m=AgregarRegistro("movimientos",0,p.Nombre,"Salida",p.Precio,l.Cantidad);m.Estado="Aplicado";m.Notas="Venta "+Folio(factura.Id);
        }
        Extra.Libro.Add(new(DateTime.Today,"Factura "+Folio(factura.Id),"1.01.03","4.01.01",total));
        CambiarVista("facturas");Aviso("Factura guardada. Registra el cobro ahora o más tarde desde Mis facturas.");
        AbrirCobroFacturaDemo(factura);
    }
    private void AbrirCobroFacturaDemo(Registro factura)
    {
        if(SaldoFacturaDemo(factura)<=0)return;
        FacturaCobroDemo=factura;PagosCobroDemo.Clear();ImporteCobroDemo=SaldoFacturaDemo(factura);MedioCobroDemo="Efectivo";ReferenciaCobroDemo="";Error="";
    }
    private void AgregarMedioCobroDemo()
    {
        if(FacturaCobroDemo is null||ImporteCobroDemo<=0||ImporteCobroDemo+PagosCobroDemo.Sum(p=>p.Importe)>SaldoFacturaDemo(FacturaCobroDemo)){Error="El importe debe ser positivo y no superar el saldo de la factura.";return;}
        PagosCobroDemo.Add((MedioCobroDemo,ImporteCobroDemo,ReferenciaCobroDemo));ImporteCobroDemo=SaldoFacturaDemo(FacturaCobroDemo)-PagosCobroDemo.Sum(p=>p.Importe);ReferenciaCobroDemo="";Error="";
    }
    private void ConfirmarCobroFacturaDemo()
    {
        if(FacturaCobroDemo is not { } factura)return;
        if(PagosCobroDemo.Count==0){AgregarMedioCobroDemo();if(PagosCobroDemo.Count==0)return;}
        decimal total=PagosCobroDemo.Sum(p=>p.Importe);
        if(total<=0||total>SaldoFacturaDemo(factura)){Error="Revisa el valor del cobro.";return;}
        if(!Registros("caja").Any(r=>r.Estado=="Abierto")){Error="Abre una caja de demostración antes de registrar el cobro.";return;}
        foreach(var pago in PagosCobroDemo)
        {
            var caja=AgregarRegistro("caja",factura.PacienteId,"Cobro "+Folio(factura.Id),"Caja Demo",pago.Importe);caja.Categoria=pago.Medio;caja.OrigenId=factura.Id;caja.Estado="Registrado";caja.Notas=pago.Referencia;caja.Fecha=DateTime.Now;
            Extra.Libro.Add(new(DateTime.Today,"Cobro "+Folio(factura.Id),pago.Medio=="Efectivo"?"1.01.01":"1.01.02","1.01.03",pago.Importe));
        }
        factura.Cobrado+=total;factura.Estado=SaldoFacturaDemo(factura)==0?"Pagada (demo)":"Parcial";
        FacturaCobroDemo=null;PagosCobroDemo.Clear();Registrar("Cobro registrado "+Folio(factura.Id));Aviso("Cobro registrado. Disponible en arqueo de caja.");
    }
    private void RegistrarRecetaFlujoDemo(OrdenDemo o)
    {
        if(string.IsNullOrWhiteSpace(MedicamentoDemo)||string.IsNullOrWhiteSpace(PosologiaDemo)||CantidadRecetaDemo<=0){Error="Registra el medicamento, la cantidad y sus indicaciones posológicas.";return;}
        var prod=Productos.FirstOrDefault(p=>p.Nombre.Equals(MedicamentoDemo.Trim(),StringComparison.OrdinalIgnoreCase));
        var receta=AgregarRegistro("recetas",o.PacienteId,prod?.Nombre??MedicamentoDemo.Trim(),o.Medico,cantidad:CantidadRecetaDemo);receta.OrdenId=o.Id;receta.Notas=PosologiaDemo;
        receta.Estado=prod is null?"Solo receta":"En farmacia";
        if(prod is not null)
        {
            var despacho=AgregarRegistro("farmacia",o.PacienteId,prod.Nombre,"Auxiliar Demo",cantidad:CantidadRecetaDemo);despacho.OrdenId=o.Id;despacho.OrigenId=receta.Id;despacho.Notas=PosologiaDemo;
            despacho.Categoria="Receta";
        }
        o.Detalles.Add(new("Receta",receta.Detalle,CantidadRecetaDemo,PosologiaDemo){RegistroId=receta.Id,ProductoId=prod?.Id??0});MedicamentoDemo=PosologiaDemo="";CantidadRecetaDemo=1;Error="";
    }
    private void RegistrarServicioFlujoDemo(OrdenDemo o)
    {
        var servicio=Registros("servicios").FirstOrDefault(s=>s.Detalle==ServicioDemo&&s.Responsable==CategoriaServicioDemo&&s.Estado=="Activo");
        if(servicio is null){Error="Selecciona un servicio activo del catálogo.";return;}
        var r=AgregarRegistro("laboratorio",o.PacienteId,servicio.Detalle,o.Medico,servicio.Valor,CantidadServicioDemo);r.OrdenId=o.Id;r.Categoria=CategoriaServicioDemo;r.Prioridad=PrioridadServicioDemo;r.Notas=ObservacionServicioDemo;
        if(CategoriaServicioDemo is "Laboratorio" or "Imagenología")
        {
            var informe=AgregarRegistro("resultados",o.PacienteId,r.Detalle,o.Medico);informe.OrdenId=o.Id;informe.OrigenId=r.Id;informe.Categoria=r.Categoria;informe.Prioridad=r.Prioridad;
        }
        var cargo=AgregarRegistro("prefactura",o.PacienteId,r.Detalle,o.Medico,r.Valor*r.Cantidad,r.Cantidad);cargo.OrdenId=o.Id;cargo.OrigenId=r.Id;cargo.Categoria="Servicio";
        o.Detalles.Add(new(CategoriaServicioDemo,r.Detalle,CantidadServicioDemo,ObservacionServicioDemo){RegistroId=r.Id});ServicioDemo=ObservacionServicioDemo="";CantidadServicioDemo=1;Error="";
    }
    private int CantidadServicioDemo=1;
    private void RegistrarAplicadoFlujoDemo(OrdenDemo o)
    {
        if(!int.TryParse(InsumoDemo,out int id)||CantidadInsumoDemo<=0){Error="Selecciona un insumo y cantidad.";return;}
        var producto=Productos.FirstOrDefault(p=>p.Id==id);
        if(producto is null||LibreDemo(producto)<CantidadInsumoDemo){Error="Existencias libres insuficientes.";return;}
        o.Detalles.Add(new("Aplicado",producto.Nombre,CantidadInsumoDemo,ViaDemo){ProductoId=producto.Id});InsumoDemo=ViaDemo="";CantidadInsumoDemo=1;Error="";
    }
    private bool ConfirmarAplicadosFlujoDemo(OrdenDemo o)
    {
        var aplicados=o.Detalles.Where(d=>d.Tipo=="Aplicado"&&!d.Confirmado).ToList();
        foreach(var g in aplicados.GroupBy(d=>d.ProductoId))
        {
            var prod=Productos.FirstOrDefault(p=>p.Id==g.Key);
            if(prod is null||prod.Stock<g.Sum(d=>d.Cantidad)){Error="No hay stock suficiente para confirmar los insumos aplicados.";return false;}
        }
        foreach(var d in aplicados)
        {
            var p=Productos.First(x=>x.Id==d.ProductoId);p.Stock-=d.Cantidad;d.Confirmado=true;
            var mov=AgregarRegistro("movimientos",0,p.Nombre,"Salida",p.Precio,d.Cantidad);mov.Estado="Aplicado";mov.Notas=Folio(o.Id);
            var pre=AgregarRegistro("prefactura",o.PacienteId,p.Nombre,"Consulta",p.Precio*d.Cantidad,d.Cantidad);pre.OrdenId=o.Id;pre.Categoria="Aplicado";
        }
        return true;
    }
    private void QuitarDetalleFlujoDemo(OrdenDemo o,DetalleClinico d)
    {
        if(o.Estado!="Consulta"||d.Confirmado)return;
        if(d.Tipo=="Receta")
        {
            if(Registros("farmacia").Any(r=>r.OrigenId==d.RegistroId&&r.Estado=="Despachado")){Error="El medicamento ya fue despachado. Realiza la devolución desde Farmacia.";return;}
            Registros("farmacia").RemoveAll(r=>r.OrigenId==d.RegistroId);Registros("recetas").RemoveAll(r=>r.Id==d.RegistroId);
        }
        else if(d.Tipo!="Aplicado")
        {
            if(Registros("resultados").Any(r=>r.OrigenId==d.RegistroId&&r.Estado=="REALIZADO")||Registros("prefactura").Any(r=>r.Categoria=="Servicio"&&r.OrigenId==d.RegistroId&&r.Estado=="Facturada")){Error="El servicio ya tiene resultado o está facturado.";return;}
            Registros("resultados").RemoveAll(r=>r.OrigenId==d.RegistroId);Registros("laboratorio").RemoveAll(r=>r.Id==d.RegistroId);Registros("prefactura").RemoveAll(r=>r.Categoria=="Servicio"&&r.OrigenId==d.RegistroId);
        }
        o.Detalles.Remove(d);Error="";
    }
    private void DespacharFlujoDemo(Registro r)
    {
        if(r.Estado!="Pendiente")return;
        var p=Productos.FirstOrDefault(p=>p.Nombre==r.Detalle);
        if(p is null||p.Stock<r.Cantidad){Error="No hay existencias suficientes para el despacho.";return;}
        p.Stock-=r.Cantidad;r.Estado="Despachado";
        var mov=AgregarRegistro("movimientos",0,p.Nombre,"Salida",p.Precio,r.Cantidad);mov.Estado="Aplicado";mov.Notas=Folio(r.OrdenId);
        var pre=AgregarRegistro("prefactura",r.PacienteId,p.Nombre,"Farmacia",p.Precio*r.Cantidad,r.Cantidad);pre.OrdenId=r.OrdenId;pre.OrigenId=r.Id;pre.Categoria="Farmacia";
        var receta=Registros("recetas").FirstOrDefault(x=>x.Id==r.OrigenId);if(receta is not null)receta.Estado="Despachada";
        Aviso("Despacho registrado; el consumo pasó a pre-facturación.");
    }
    private void DevolverFlujoDemo(Registro r)
    {
        if(r.Estado=="Pendiente"){r.Estado="Devuelto";var receta=Registros("recetas").FirstOrDefault(x=>x.Id==r.OrigenId);if(receta is not null)receta.Estado="Devuelta";Aviso("Reserva liberada.");return;}
        if(r.Estado!="Despachado")return;
        var cargo=Registros("prefactura").FirstOrDefault(p=>p.Categoria=="Farmacia"&&p.OrigenId==r.Id);
        if(cargo?.Estado=="Facturada"){Error="El despacho ya está facturado; no se puede devolver desde este flujo.";return;}
        var producto=Productos.FirstOrDefault(p=>p.Nombre==r.Detalle);if(producto is null)return;
        producto.Stock+=r.Cantidad;r.Estado="Devuelto";if(cargo is not null)Registros("prefactura").Remove(cargo);
        var mov=AgregarRegistro("movimientos",0,producto.Nombre,"Entrada",producto.Precio,r.Cantidad);mov.Estado="Aplicado";mov.Notas="Devolución";
        var rec=Registros("recetas").FirstOrDefault(x=>x.Id==r.OrigenId);if(rec is not null)rec.Estado="Devuelta";Aviso("Devolución registrada; stock y cargos actualizados.");
    }
    private void AbrirResultadoFlujoDemo(Registro r)
    {
        ResultadoAbiertoDemo=r;InformeDemo=r.Notas;Error="";
    }
    private void GuardarResultadoFlujoDemo()
    {
        if(ResultadoAbiertoDemo is not { } r||string.IsNullOrWhiteSpace(InformeDemo)){Error="Registra el informe del resultado.";return;}
        r.Notas=InformeDemo;r.Estado="REALIZADO";
        var orden=Registros("laboratorio").FirstOrDefault(x=>x.Id==r.OrigenId);if(orden is not null)orden.Estado="REALIZADO";
        ResultadoAbiertoDemo=null;Aviso("Resultado guardado y disponible para consulta.");
    }
    private void VerRecetaFlujoDemo(Registro r)=>RecetaDetalleDemo=r;
    private void AbrirModuloOrdenDemo(string vista,OrdenDemo orden)
    {
        CambiarVista(vista,false);FiltroOrdenModulo=orden.Id;PacienteOrdenModulo=orden.PacienteId;Filtro=PacienteNombre(orden.PacienteId);if(vista=="recetas")SeleccionarOrdenRecetaDemo(orden.Id);else NavegarDemo(vista,orden.Id);
    }
    private void VolverAnamnesisFlujoDemo()
    {
        var o=Ordenes.FirstOrDefault(o=>o.Id==FiltroOrdenModulo);
        if(o is not null)Abrir(o);
    }
    private void GuardarTurnoFlujoDemo()
    {
        var d=DesdeTurnoDemo.TimeOfDay;var h=HastaTurnoDemo.TimeOfDay;
        if(d>=h||string.IsNullOrWhiteSpace(ConsultorioTurnoDemo)){Error="Selecciona consultorio y una franja horaria válida.";return;}
        if(Datos.Turnos.Any(t=>t.Dia==DiaTurnoDemo&&(t.Medico==ProfesionalTurnoDemo||t.Consultorio==ConsultorioTurnoDemo)&&t.Desde<h&&d<t.Hasta)){Error="El profesional o consultorio ya tiene un turno en ese horario.";return;}
        Datos.Turnos.Add(new(ProfesionalTurnoDemo,DiaTurnoDemo,d,h,ConsultorioTurnoDemo));Aviso("Turno asignado en la demo.");
    }
    private void GuardarBloqueoFlujoDemo()
    {
        var d=DesdeTurnoDemo.TimeOfDay;var h=HastaTurnoDemo.TimeOfDay;
        if(d>=h||string.IsNullOrWhiteSpace(MotivoBloqueoDemo)){Error="Ingresa un horario y un motivo válidos.";return;}
        if(Citas.Any(c=>c.Fecha.Date==FechaBloqueoDemo.Date&&c.Medico==ProfesionalTurnoDemo&&c.Estado!="Cancelada"&&c.Hora.TimeOfDay<h&&c.Hora.TimeOfDay.Add(TimeSpan.FromMinutes(30))>d)){Error="Existe una cita en la franja que deseas bloquear.";return;}
        Datos.Bloqueos.Add(new(ProfesionalTurnoDemo,FechaBloqueoDemo.Date,d,h,MotivoBloqueoDemo));MotivoBloqueoDemo="";Aviso("Bloqueo registrado.");
    }
    private IEnumerable<DateTime> HorariosProgramadosDemo(CitaDemo c)
    {
        var turnos=Datos.Turnos.Where(t=>t.Medico==c.Medico&&t.Dia==c.Fecha.DayOfWeek).ToList();
        return turnos.SelectMany(t=>Enumerable.Range(0,Math.Max(0,(int)(t.Hasta-t.Desde).TotalMinutes/30)).Select(i=>c.Fecha.Date+t.Desde.Add(TimeSpan.FromMinutes(i*30))))
            .Distinct().Where(h=>!Datos.Bloqueos.Any(b=>b.Medico==c.Medico&&b.Fecha.Date==c.Fecha.Date&&b.Desde<h.TimeOfDay.Add(TimeSpan.FromMinutes(30))&&h.TimeOfDay<b.Hasta))
            .Where(h=>!Citas.Any(x=>x.Id!=c.Id&&x.Medico==c.Medico&&x.Fecha.Date==c.Fecha.Date&&x.Estado!="Cancelada"&&x.Hora.TimeOfDay==h.TimeOfDay)).OrderBy(h=>h);
    }
    private void AbrirProgramacionCirugiaDemo(Registro r)
    {
        CirugiaProgramadaDemo=r;SalaCirugiaDemo="";CirujanoDemo=r.Responsable;AyudanteCirugiaDemo=AnestesiologoDemo="";FechaCirugiaDemo=DateTime.Today.AddHours(10);Error="";
    }
    private void GuardarProgramacionCirugiaDemo()
    {
        if(CirugiaProgramadaDemo is not { } r)return;
        if(string.IsNullOrWhiteSpace(SalaCirugiaDemo)||string.IsNullOrWhiteSpace(CirujanoDemo)||string.IsNullOrWhiteSpace(AyudanteCirugiaDemo)||string.IsNullOrWhiteSpace(AnestesiologoDemo)){Error="Selecciona sala, cirujano, ayudante y anestesiólogo.";return;}
        if(Registros("cirugias").Any(x=>x.Id!=r.Id&&x.Estado=="Programada"&&x.Fecha==FechaCirugiaDemo&&(x.Categoria==SalaCirugiaDemo||x.Responsable==CirujanoDemo))){Error="La sala o el cirujano ya están asignados a esa hora.";return;}
        r.Estado="Programada";r.Fecha=FechaCirugiaDemo;r.Categoria=SalaCirugiaDemo;r.Responsable=CirujanoDemo;r.Notas="Ayudante: "+AyudanteCirugiaDemo+" · Anestesiólogo: "+AnestesiologoDemo;CirugiaProgramadaDemo=null;Aviso("Cirugía programada.");
    }
    private void IniciarCirugiaFlujoDemo(Registro r)
    {
        if(r.Estado!="Programada")return;
        r.Estado="En cirugía";
        foreach(var modulo in new[]{"pausa","anestesia","protocolo"})
        {
            if(!Registros(modulo).Any(x=>x.OrdenId==r.OrdenId&&x.PacienteId==r.PacienteId)){var f=AgregarRegistro(modulo,r.PacienteId,r.Detalle,r.Responsable);f.OrdenId=r.OrdenId;f.OrigenId=r.Id;f.Notas=r.Notas;}
        }
        AbrirFichaHospitalFlujoDemo("pausa",r);Aviso("Cirugía iniciada. Completa la pausa de seguridad.");
    }
    private void AbrirIngresoFlujoDemo(Registro r)
    {
        IngresoAbiertoDemo=r;JaulaIngresoDemo=0;IndicacionesIngresoDemo=r.Notas;Error="";
    }
    private void ConfirmarIngresoFlujoDemo()
    {
        if(IngresoAbiertoDemo is not { } r)return;
        var jaula=Registros("jaulas").FirstOrDefault(j=>j.Id==JaulaIngresoDemo&&j.Estado=="Disponible");
        if(jaula is null||string.IsNullOrWhiteSpace(IndicacionesIngresoDemo)){Error="Asigna una jaula disponible e indicaciones de ingreso.";return;}
        r.Estado="Hospitalizado";r.Detalle=jaula.Detalle;r.OrigenId=jaula.Id;r.Notas=IndicacionesIngresoDemo;r.Fecha=DateTime.Now;
        jaula.Estado="Ocupada";jaula.OrdenId=r.OrdenId;jaula.PacienteId=r.PacienteId;
        IngresoAbiertoDemo=null;Registrar("Ingreso hospitalario "+Folio(r.OrdenId));Aviso("Ingreso confirmado. La ficha de hospitalización está disponible.");
    }
    private void AbrirFichaHospitalFlujoDemo(string vista,Registro r)
    {
        CambiarVista(vista,false);FiltroOrdenModulo=r.OrdenId;PacienteOrdenModulo=r.PacienteId;IdCirugiaClinicaDemo=CirugiasClinicasDemo.FirstOrDefault(c=>c.OrdenId==r.OrdenId)?.Id??0;NavegarDemo(vista,r.OrdenId);
        Filtro=PacienteNombre(r.PacienteId);
    }
    private void AltaHospitalFlujoDemo(Registro r)
    {
        if(r.Estado!="Hospitalizado")return;
        var documento=Registros("documentos").FirstOrDefault(d=>d.OrdenId==r.OrdenId&&d.Categoria=="Alta"&&d.Estado=="Firmado (demo)");
        if(documento is null)
        {
            var alta=Registros("documentos").FirstOrDefault(d=>d.OrdenId==r.OrdenId&&d.Categoria=="Alta");
            if(alta is null){alta=AgregarRegistro("documentos",r.PacienteId,"Alta hospitalaria",r.Responsable);alta.OrdenId=r.OrdenId;alta.Categoria="Alta";}
            AbrirFichaHospitalFlujoDemo("documentos",r);Aviso("Completa y firma el documento de alta de demostración.");return;
        }
        r.Estado="Alta";var jaula=Registros("jaulas").FirstOrDefault(j=>j.Id==r.OrigenId&&j.OrdenId==r.OrdenId);
        if(jaula is not null){jaula.Estado="Disponible";jaula.OrdenId=jaula.PacienteId=0;}
        Registrar("Alta hospitalaria "+Folio(r.OrdenId));Aviso("Alta registrada. Jaula liberada.");
    }
}
