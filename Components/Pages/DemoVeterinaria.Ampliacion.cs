using Simetric.Models.EContax;
using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;
using Microsoft.JSInterop;

namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private sealed class ComprobantePrueba
    {
        public int Id;
        public string Tipo="", Tercero="", Sustento="", Motivo="", Identificacion="", Placa="", Origen="", Destino="", Producto="", Metodo="Efectivo";
        public DateTime Fecha=DateTime.Today, Inicio=DateTime.Today, Fin=DateTime.Today;
        public decimal Cantidad=1, Precio, Impuesto, Porcentaje;
        public decimal Base=>Cantidad*Precio;
        public decimal Total=>Tipo=="retencion"?Base*Porcentaje/100:Base+Impuesto;
        public string Numero=>$"DEMO-{Id:000000000}";
    }
    private sealed class CompraPrueba
    {
        public int Id, ProductoId;
        public string Proveedor="", Numero="", Metodo="Crédito";
        public DateTime Fecha=DateTime.Today, Vencimiento=DateTime.Today.AddDays(30);
        public decimal Cantidad=1, Costo, Iva, Pagado;
        public bool Recibida;
        public decimal Total=>Cantidad*Costo+Iva;
        public decimal Saldo=>Math.Max(0,Total-Pagado);
    }
    private sealed record PagoPrueba(int CompraId, DateTime Fecha, decimal Valor, string Metodo, string Referencia);
    private sealed record PuntoPrueba(string Establecimiento,string Punto,string Nombre);
    private sealed record CuentaPrueba(string Codigo,string Nombre,string Grupo, string? Padre=null, int Nivel=1, string? Naturaleza=null, bool Movimiento=true, bool Auxiliar=true, string Flujo="OPERACION", bool Activa=true);
    private sealed record AsientoPrueba(DateTime Fecha,string Concepto,string Debe,string Haber,decimal Valor);
    private DemoNominaState NominaOriginalDemo { get { Extra.Nomina.Permite = VistaPermitidaDemo; return Extra.Nomina; } }
    private sealed class DatosDemoExtra
    {
        public List<ComprobantePrueba> Documentos=[];
        public List<CompraPrueba> Compras=[];
        public List<PagoPrueba> Pagos=[];
        public List<PuntoPrueba> Puntos=[new("001","001","Caja principal")];
        public List<CuentaPrueba> Cuentas=[new("1.01.01","Caja","Activo"),new("1.01.02","Bancos","Activo"),new("1.01.03","Cuentas por cobrar","Activo"),new("1.01.04","Inventario","Activo"),new("2.01.01","Cuentas por pagar","Pasivo"),new("3.01.01","Capital","Patrimonio"),new("4.01.01","Ingresos por servicios","Ingreso"),new("5.01.01","Gastos operativos","Gasto")];
        public List<AsientoPrueba> Libro=[new(DateTime.Today,"Apertura de demostración","1.01.01","3.01.01",50)];
        public Dictionary<string,string> CuentasAutomaticas=new() {["Ventas"]="4.01.01",["Compras"]="1.01.04",["Cobros"]="1.01.01",["Pagos"]="2.01.01"};
        public HashSet<string> Ocultos=[];
        public HashSet<int> Fiscalizados=[];
        public HashSet<int> Conciliados=[];
        public List<(DateTime Fecha,int Documentos,decimal Importe)> Recargas=[];
        public List<(string Tercero,decimal Valor,string Tipo,DateTime Fecha)> Anticipos=[];
        public List<CategoriaBien> CategoriasBien=[new("Equipos","Activo",60),new("Licencias","Intangible",36)];
        public List<BienDemo> Bienes=[];
        public List<MovimientoBien> MovimientosBien=[]; public List<EContaxAfMovimiento> BienesHistorial=[];
        public List<LoteBien> LotesBien=[]; public List<LoteBienOriginal> LotesOriginales=[];
        public DemoNominaState Nomina = new();
        public List<EmpleadoPrueba> Empleados=[];
        public List<AnticipoNomina> AnticiposNomina=[];
        public List<RolNomina> RolesNomina=[];
        public int DocumentosDisponibles=5, DiasAviso=7;
        public bool LlevaContabilidad=true;
        public string Contribuyente="Sociedad";
    }
    private DatosDemoExtra Extra=>Datos.Extra;
    private static readonly HashSet<string> VistasExtra=[
        "guia","liquidacion","notacredito","notadebito","notascredito","retenciones","guias","liquidaciones","notasdebito","retencion",
        "secuencias","recargas","registrarcompra","recepciones","miscompras","descargarsri","pagar","registrarpago","estadoproveedor","terceros",
        "asignarstock","reportesinventario","fiscalizacion","plancuentas","configasientos","asientospendientes","diario","mayor",
        "balancecomprobacion","balancegeneral","estadoresultados","flujoefectivo","bancos","anticipos","menus","configcontable","tiempos","infusiones",
        "activosregistro","activoscategorias","activosmovimientos","activosdepreciacion","activosreportes","intangiblesregistro","intangiblescategorias","intangiblesmovimientos","intangiblesamortizacion","intangiblesreportes","nominaempleados","nominarubros","nominaroles"];
    private bool EsVistaExtra=>VistasExtra.Contains(Vista);
    private static string SubgrupoFactura(string id)=>id switch
    {
        "prefactura" or "nuevafactura" or "facturas" or "caja"=>"Facturas",
        "guia" or "liquidacion" or "notacredito" or "notadebito"=>"Emisión de otros Documentos",
        "notascredito" or "retenciones" or "guias" or "liquidaciones" or "notasdebito"=>"Documentos Generados",
        "retencion"=>"Retención de compras",_=>"Configuración"
    };
    private static string ListaDocumento(string tipo)=>tipo switch {"guia"=>"guias","liquidacion"=>"liquidaciones","notacredito"=>"notascredito","notadebito"=>"notasdebito",_=>"retenciones"};
    private static string TipoDocumento(string lista)=>lista switch {"guias"=>"guia","liquidaciones"=>"liquidacion","notascredito"=>"notacredito","notasdebito"=>"notadebito",_=>"retencion"};
    private ComprobantePrueba DocumentoNuevo=new();
    private ComprobantePrueba? DocumentoAbierto;
    private CompraPrueba CompraNueva=new();
    private CompraPrueba? CompraAbierta;
    private int FacturaSustento, CompraSustento, StockProducto, PagoCompra, CantRecarga=10;
    private decimal StockCantidad, StockCosto, ValorPago, AnticipoValor;
    private string PagoMetodo="Efectivo", PagoReferencia="", ProveedorFiltro="", PuntoEst="001", PuntoCodigo="002", PuntoNombre="", CuentaCodigo="", CuentaNombre="", CuentaGrupo="Activo", CuentaFiltro="", AnticipoTercero="", AnticipoTipo="Proveedor";
    private DateTime FechaDesdeExtra=DateTime.Today.AddDays(-30), FechaHastaExtra=DateTime.Today;
    private bool FormularioPunto, FormularioCuenta;
    private sealed record CategoriaBien(string Nombre,string Tipo,int Meses,int CuentaActivo=0,int CuentaAcumulada=0,int CuentaGasto=0);
    private sealed class BienDemo
    {
        public int Id; public string Tipo="",Codigo="",Nombre="",Categoria="",Ubicacion="",Responsable="",Referencia="";public DateTime Fecha=DateTime.Today;
        public decimal Costo,Residual,Acumulado;public bool Baja;public decimal Neto=>Costo-Acumulado;
    }
    private sealed record MovimientoBien(int Id,DateTime Fecha,string Tipo,string Motivo,decimal Cambio);
    private sealed record LoteBien(string Tipo,DateTime Periodo,int Cantidad,decimal Valor);
    private sealed class EmpleadoPrueba
    {
        public int Id;public string Documento="",Nombre="",Apellido="",Cargo="",Departamento="",Contrato="Indefinido";public DateTime Ingreso=DateTime.Today;public decimal Sueldo;
    }
    private sealed record AnticipoNomina(int Empleado,DateTime Fecha,decimal Monto,int Cuotas,string Motivo);
    private sealed record RolNomina(DateTime Periodo,int Empleado,decimal Sueldo,decimal Anticipo,decimal Neto);
    private BienDemo BienNuevo=new();
    private EmpleadoPrueba EmpleadoNuevo=new();
    private string NombreCategoriaBien="",MovimientoTipo="Traslado",MovimientoMotivo="",NuevaUbicacion="",NuevoResponsable="";
    private int VidaBien=60,BienSeleccionado,EmpleadoSeleccionado,CuotasNomina=1;
    private decimal CambioBien,MontoNomina;
    private string MotivoNomina="";
    private bool ConfirmarBaja;
    private DateTime PeriodoExtra=DateTime.Today;
    private string TipoBien=>Vista.StartsWith("intangibles")?"Intangible":"Activo";
    private IEnumerable<BienDemo> BienesVista=>Extra.Bienes.Where(b=>b.Tipo==TipoBien);
    private void ReiniciarFormularioExtra()
    {
        DocumentoNuevo=new();DocumentoAbierto=null;CompraNueva=new();CompraAbierta=null;FacturaSustento=CompraSustento=StockProducto=PagoCompra=0;
        StockCantidad=StockCosto=ValorPago=AnticipoValor=0;PagoReferencia=ProveedorFiltro=CuentaFiltro=AnticipoTercero="";
        FormularioPunto=FormularioCuenta=false;FechaDesdeExtra=DateTime.Today.AddDays(-30);FechaHastaExtra=DateTime.Today;
        BienNuevo=new();EmpleadoNuevo=new();BienSeleccionado=EmpleadoSeleccionado=0;CambioBien=MontoNomina=0;NombreCategoriaBien=MovimientoMotivo=NuevaUbicacion=NuevoResponsable=MotivoNomina="";ConfirmarBaja=false;PeriodoExtra=DateTime.Today;
    }
    private void SeleccionarFacturaSustento()
    {
        var f=Registros("facturas").FirstOrDefault(f=>f.Id==FacturaSustento);
        if(f is null){DocumentoNuevo.Sustento=DocumentoNuevo.Tercero="";return;}
        DocumentoNuevo.Sustento=Folio(f.Id);DocumentoNuevo.Tercero=TutorNombre(f.PacienteId);DocumentoNuevo.Identificacion=Pacientes.FirstOrDefault(p=>p.Id==f.PacienteId)?.Documento??"";
        DocumentoNuevo.Precio=f.Valor;DocumentoNuevo.Cantidad=1;DocumentoNuevo.Producto=f.Detalle;
    }
    private void SeleccionarCompraSustento()
    {
        var c=Extra.Compras.FirstOrDefault(c=>c.Id==CompraSustento);
        if(c is null){DocumentoNuevo.Sustento=DocumentoNuevo.Tercero="";return;}
        DocumentoNuevo.Sustento=c.Numero;DocumentoNuevo.Tercero=c.Proveedor;DocumentoNuevo.Precio=c.Total;DocumentoNuevo.Cantidad=1;
    }
    private void GuardarDocumentoExtra()
    {
        if(!VistaPermitidaDemo(Vista)||!TieneSaldoDocumentoDemo())return;
        var d=DocumentoNuevo;
        if(string.IsNullOrWhiteSpace(d.Tercero)||string.IsNullOrWhiteSpace(d.Motivo)){Error="Completa el tercero y el motivo del documento.";return;}
        if(Vista is "notacredito" or "notadebito" && FacturaSustento<=0){Error="Selecciona la factura de sustento.";return;}
        if(Vista=="retencion" && CompraSustento<=0){Error="Selecciona una compra registrada en la demo.";return;}
        if(Vista=="guia" && (string.IsNullOrWhiteSpace(d.Placa)||string.IsNullOrWhiteSpace(d.Origen)||string.IsNullOrWhiteSpace(d.Destino)||d.Fin<d.Inicio)){Error="Completa el transportista, las direcciones y las fechas del traslado.";return;}
        if(d.Cantidad<=0||d.Precio<0||d.Impuesto<0||d.Porcentaje<0||d.Porcentaje>100){Error="Revisa los importes y cantidades.";return;}
        if(Vista=="notacredito" && Registros("facturas").FirstOrDefault(f=>f.Id==FacturaSustento) is { } f && d.Total>f.Valor){Error="El importe no puede superar la factura de sustento.";return;}
        d.Tipo=Vista;d.Id=Siguiente(Extra.Documentos.Select(x=>x.Id));Extra.Documentos.Add(d);Extra.DocumentosDisponibles--;Registrar("Documento de demostración "+d.Numero);
        var lista=ListaDocumento(Vista);CambiarVista(lista);Aviso("Documento guardado en la demo. No fue emitido al SRI.");
    }
    private IEnumerable<ComprobantePrueba> DocumentosExtra=>Extra.Documentos.Where(d=>d.Tipo==TipoDocumento(Vista)&&d.Fecha.Date>=FechaDesdeExtra.Date&&d.Fecha.Date<=FechaHastaExtra.Date&&Coincide(d.Numero+" "+d.Tercero+" "+d.Sustento,Filtro));
    private void GuardarCompraExtra()
    {
        var c=CompraNueva;
        if(string.IsNullOrWhiteSpace(c.Proveedor)||string.IsNullOrWhiteSpace(c.Numero)||!Productos.Any(p=>p.Id==c.ProductoId)||c.Cantidad<=0||c.Costo<0||c.Iva<0){Error="Completa proveedor, comprobante y producto con cantidades válidas.";return;}
        if(Extra.Compras.Any(x=>x.Numero==c.Numero&&x.Proveedor==c.Proveedor)){Error="La compra ya está registrada.";return;}
        c.Id=Siguiente(Extra.Compras.Select(x=>x.Id));Extra.Compras.Add(c);
        Extra.Libro.Add(new(c.Fecha,"Compra "+c.Numero,"1.01.04","2.01.01",c.Total));
        Registrar("Compra registrada "+c.Numero);CambiarVista("miscompras");Aviso("Compra registrada. Pendiente de recepción de inventario.");
    }
    private string ProductoCompra(int id)=>Productos.FirstOrDefault(p=>p.Id==id)?.Nombre??"Producto";
    private IEnumerable<CompraPrueba> ComprasExtra=>Extra.Compras.Where(c=>c.Fecha.Date>=FechaDesdeExtra.Date&&c.Fecha.Date<=FechaHastaExtra.Date&&Coincide(c.Numero+" "+c.Proveedor,Filtro));
    private void RecibirCompraExtra(CompraPrueba c)
    {
        if(c.Recibida)return;
        var p=Productos.FirstOrDefault(p=>p.Id==c.ProductoId);if(p is null){Error="Producto no disponible.";return;}
        p.Stock+=c.Cantidad;c.Recibida=true;var m=AgregarRegistro("movimientos",0,p.Nombre,"Entrada",c.Costo,c.Cantidad);m.Estado="Aplicado";m.Notas=c.Numero;Registrar("Recepción "+c.Numero);Aviso("Compra recibida; existencias actualizadas.");
    }
    private void RegistrarPagoExtra()
    {
        var c=Extra.Compras.FirstOrDefault(c=>c.Id==PagoCompra);
        if(c is null||ValorPago<=0||ValorPago>c.Saldo){Error="Selecciona un documento pendiente y un importe que no supere el saldo.";return;}
        c.Pagado+=ValorPago;Extra.Pagos.Add(new(c.Id,DateTime.Today,ValorPago,PagoMetodo,PagoReferencia));
        Extra.Libro.Add(new(DateTime.Today,"Pago "+c.Numero,"2.01.01",PagoMetodo=="Efectivo"?"1.01.01":"1.01.02",ValorPago));Registrar("Pago de compra "+c.Numero);ValorPago=0;PagoCompra=0;Aviso("Pago registrado en la demo; saldo actualizado.");
    }
    private void AsignarStockExtra()
    {
        var p=Productos.FirstOrDefault(p=>p.Id==StockProducto);
        if(p is null||StockCantidad<=0||StockCosto<0){Error="Selecciona el producto y una cantidad positiva.";return;}
        p.Stock+=StockCantidad;var m=AgregarRegistro("movimientos",0,p.Nombre,"Entrada",StockCosto,StockCantidad);m.Estado="Aplicado";m.Notas="Asignación de stock";StockCantidad=0;Registrar("Asignación de stock "+p.Nombre);Aviso("Stock actualizado en "+Sucursal+".");
    }
    private void GuardarPunto()
    {
        if(PuntoEst.Length!=3||PuntoCodigo.Length!=3||!PuntoEst.All(char.IsDigit)||!PuntoCodigo.All(char.IsDigit)||string.IsNullOrWhiteSpace(PuntoNombre)||Extra.Puntos.Any(p=>p.Establecimiento==PuntoEst&&p.Punto==PuntoCodigo)){Error="Ingresa códigos de tres dígitos y un punto de emisión no repetido.";return;}
        Extra.Puntos.Add(new(PuntoEst,PuntoCodigo,PuntoNombre));FormularioPunto=false;PuntoNombre="";Aviso("Punto de emisión de prueba registrado.");
    }
    private void RecargarDemo()
    {
        if(CantRecarga<=0||CantRecarga>10000){Error="Selecciona una cantidad válida.";return;}
        Extra.Recargas.Add((DateTime.Now,CantRecarga,CantRecarga*.46m));Extra.DocumentosDisponibles+=CantRecarga;Aviso("Recarga simulada. No se realizó ningún cobro.");
    }
    private void GuardarCuentaExtra()
    {
        if(string.IsNullOrWhiteSpace(CuentaCodigo)||string.IsNullOrWhiteSpace(CuentaNombre)||Extra.Cuentas.Any(c=>c.Codigo==CuentaCodigo)){Error="El código y nombre son obligatorios; el código no puede repetirse.";return;}
        Extra.Cuentas.Add(new(CuentaCodigo,CuentaNombre,CuentaGrupo));FormularioCuenta=false;CuentaCodigo=CuentaNombre="";Aviso("Cuenta creada en el plan de demostración.");
    }
    private IEnumerable<AsientoPrueba> LibroExtra=>Extra.Libro.Where(a=>a.Fecha.Date>=FechaDesdeExtra.Date&&a.Fecha.Date<=FechaHastaExtra.Date&&Coincide(a.Concepto+" "+a.Debe+" "+a.Haber,Filtro));
    private decimal Debitos(string cuenta)=>LibroExtra.Where(a=>a.Debe==cuenta).Sum(a=>a.Valor);
    private decimal Creditos(string cuenta)=>LibroExtra.Where(a=>a.Haber==cuenta).Sum(a=>a.Valor);
    private decimal SaldoCuenta(CuentaPrueba c)=>c.Grupo is "Pasivo" or "Patrimonio" or "Ingreso"?Creditos(c.Codigo)-Debitos(c.Codigo):Debitos(c.Codigo)-Creditos(c.Codigo);
    private void ContabilizarExtra(Registro r)
    {
        if(r.Estado=="Contabilizado")return;
        if(r.Valor<=0){Error="El asiento debe tener valor positivo.";return;}
        Extra.Libro.Add(new(r.Fecha,r.Detalle,"1.01.01","4.01.01",r.Valor));r.Estado="Contabilizado";Aviso("Asiento contabilizado en la demo.");
    }
    private void GuardarAnticipoExtra()
    {
        if(string.IsNullOrWhiteSpace(AnticipoTercero)||AnticipoValor<=0){Error="Selecciona tercero y valor.";return;}
        Extra.Anticipos.Add((AnticipoTercero,AnticipoValor,AnticipoTipo,DateTime.Today));AnticipoValor=0;Aviso("Anticipo registrado en la demo.");
    }
    private async Task ImprimirDemo()=>await JS.InvokeVoidAsync("print");
    private void GuardarCategoriaBien()
    {
        if(string.IsNullOrWhiteSpace(NombreCategoriaBien)||VidaBien<1||Extra.CategoriasBien.Any(c=>c.Tipo==TipoBien&&c.Nombre==NombreCategoriaBien)){Error="Ingresa nombre y vida útil válida sin repetir categorías.";return;}
        Extra.CategoriasBien.Add(new(NombreCategoriaBien,TipoBien,VidaBien));NombreCategoriaBien="";Aviso("Categoría registrada en demo.");
    }
    private void GuardarBien()
    {
        var b=BienNuevo;if(string.IsNullOrWhiteSpace(b.Codigo)||string.IsNullOrWhiteSpace(b.Nombre)||!Extra.CategoriasBien.Any(c=>c.Tipo==TipoBien&&c.Nombre==b.Categoria)||b.Costo<=0||b.Residual<0||b.Residual>b.Costo||b.Acumulado<0||b.Acumulado>b.Costo-b.Residual||BienesVista.Any(x=>x.Codigo==b.Codigo)){Error="Revisa código, categoría, costo y valor residual.";return;}
        b.Tipo=TipoBien;b.Id=Siguiente(Extra.Bienes.Select(x=>x.Id));Extra.Bienes.Add(b);RegistrarHistorialBienDemo(b,b.Fecha,"ALTA",b.Costo,b.Acumulado,"Registro inicial");BienNuevo=new();Aviso("Registro guardado en memoria.");
    }
    private void GuardarMovimientoBien()
    {
        var b=BienesVista.FirstOrDefault(x=>x.Id==BienSeleccionado);
        if(b is null||b.Baja||string.IsNullOrWhiteSpace(MovimientoMotivo)||MovimientoTipo=="Baja"&&!ConfirmarBaja||b.Costo+CambioBien<b.Acumulado+b.Residual){Error="Verifica el bien, el movimiento y su motivo.";return;}
        if(PeriodoExtra.Date<b.Fecha.Date||Extra.BienesHistorial.Any(m=>m.IdActivo==b.Id&&m.Fecha.Date>PeriodoExtra.Date)){Error="La fecha no puede ser anterior al último movimiento.";return;} if(MovimientoTipo=="Traslado"){b.Ubicacion=NuevaUbicacion;b.Responsable=NuevoResponsable;}
        if(MovimientoTipo=="Ajuste")b.Costo+=CambioBien;
        if(MovimientoTipo=="Baja")b.Baja=true;
        Extra.MovimientosBien.Add(new(b.Id,PeriodoExtra,MovimientoTipo,MovimientoMotivo,MovimientoTipo=="Ajuste"?CambioBien:0));RegistrarHistorialBienDemo(b,PeriodoExtra,MovimientoTipo.ToUpperInvariant(),MovimientoTipo=="Ajuste"?CambioBien:0,0,MovimientoMotivo);MovimientoMotivo="";CambioBien=0;Aviso("Movimiento registrado.");
    }
    private void GenerarLoteBien()
    {
        var periodo=new DateTime(PeriodoExtra.Year,PeriodoExtra.Month,1);
        if(Extra.LotesBien.Any(l=>l.Tipo==TipoBien&&l.Periodo==periodo)){Error="El período ya fue procesado.";return;}
        var activos=BienesVista.Where(b=>!b.Baja&&b.Fecha<periodo.AddMonths(1)&&b.Neto>b.Residual&&Extra.CategoriasBien.Any(c=>c.Tipo==TipoBien&&c.Nombre==b.Categoria&&c.Meses>0)).ToList();if(activos.Count==0){Error="No hay bienes disponibles para este período.";return;}
        decimal total=0;foreach(var b in activos){var c=Extra.CategoriasBien.First(x=>x.Tipo==TipoBien&&x.Nombre==b.Categoria);var importe=Math.Min(b.Neto-b.Residual,Math.Round((b.Costo-b.Residual)/c.Meses,2));b.Acumulado+=importe;total+=importe;RegistrarHistorialBienDemo(b,periodo.AddMonths(1).AddDays(-1),TipoBien=="Activo"?"DEPRECIACION":"AMORTIZACION",0,importe,"Proceso mensual");}
        Extra.LotesBien.Add(new(TipoBien,periodo,activos.Count,total));Aviso("Lote de prueba procesado; no genera asientos reales.");
    }
    private void GuardarEmpleado()
    {
        var e=EmpleadoNuevo;if(string.IsNullOrWhiteSpace(e.Documento)||string.IsNullOrWhiteSpace(e.Nombre)||string.IsNullOrWhiteSpace(e.Apellido)||string.IsNullOrWhiteSpace(e.Cargo)||e.Sueldo<=0||Extra.Empleados.Any(x=>x.Documento==e.Documento)){Error="Completa identificación, nombres, cargo y sueldo de prueba.";return;}
        e.Id=Siguiente(Extra.Empleados.Select(x=>x.Id));Extra.Empleados.Add(e);EmpleadoNuevo=new();Aviso("Empleado registrado en demo.");
    }
    private void GuardarAnticipoNomina()
    {
        if(!Extra.Empleados.Any(e=>e.Id==EmpleadoSeleccionado)||MontoNomina<=0||CuotasNomina<1||string.IsNullOrWhiteSpace(MotivoNomina)){Error="Completa empleado, monto, cuotas y motivo.";return;}
        Extra.AnticiposNomina.Add(new(EmpleadoSeleccionado,PeriodoExtra,MontoNomina,CuotasNomina,MotivoNomina));MontoNomina=0;MotivoNomina="";Aviso("Anticipo de nómina registrado.");
    }
    private string NombreEmpleado(int id)=>Extra.Empleados.FirstOrDefault(x=>x.Id==id) is { } e?e.Nombre+" "+e.Apellido:"Empleado";
    private void GenerarRolesNomina()
    {
        var periodo=new DateTime(PeriodoExtra.Year,PeriodoExtra.Month,1);
        if(Extra.RolesNomina.Any(r=>r.Periodo==periodo)){Error="Ya existe un rol de prueba para ese período.";return;}
        foreach(var e in Extra.Empleados.Where(e=>e.Ingreso<periodo.AddMonths(1))){var anticipo=Extra.AnticiposNomina.Where(a=>a.Empleado==e.Id&&periodo>=new DateTime(a.Fecha.Year,a.Fecha.Month,1)&&periodo<new DateTime(a.Fecha.Year,a.Fecha.Month,1).AddMonths(a.Cuotas)).Sum(a=>Math.Round(a.Monto/a.Cuotas,2));Extra.RolesNomina.Add(new(periodo,e.Id,e.Sueldo,anticipo,e.Sueldo-anticipo));}
        Aviso("Rol de demostración calculado solo con sueldo y anticipos; sin liquidación laboral real.");
    }
    private ReporteTiemposResultadoDto ObtenerTiemposDemo(DateTime desde,DateTime hasta,int sede,int profesional)
    {
        var datos=new ReporteTiemposResultadoDto();
        foreach(var o in Ordenes.Where(o=>o.Fecha.Date>=desde.Date&&o.Fecha.Date<=hasta.Date&&(profesional==0||o.Medico==(profesional==1?"Dra. Demo":"Dr. Demo"))))
        {
            var item=new OrdenTiempoInternoDto{IdOrden=o.Id,Nhcl=o.PacienteId,Paciente=PacienteNombre(o.PacienteId),Propietario=TutorNombre(o.PacienteId),Especie=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Especie??"",Localidad=Sucursal,Medico=o.Medico,Enfermero="Auxiliar Demo",Especialidad=o.Especialidad,FechaCreacion=o.Fecha,FechaFin=o.FinConsulta,EnCurso=o.Estado is "Triaje" or "Consulta",SeccionActual=o.Estado,EtapaSistema=o.Estado};
            void Etapa(string nombre,DateTime? inicio,DateTime? fin,string responsable)
            {
                if(inicio is not DateTime i)return;
                var dur=(fin??DateTime.Now)-i;
                item.Etapas.Add(new(){Etapa=nombre,Inicio=i,Fin=fin,Duracion=dur>TimeSpan.Zero?dur:TimeSpan.Zero,EnCurso=fin is null&&item.EnCurso,Responsable=responsable});
            }
            Etapa("Espera",o.Fecha,o.InicioTriaje??o.InicioConsulta??(item.EnCurso?null:o.Fecha),"Recepción Demo");
            Etapa("Triaje",o.InicioTriaje,o.FinTriaje,"Auxiliar Demo");
            Etapa("Consulta",o.InicioConsulta,o.FinConsulta,o.Medico);
            item.TiempoTotal=TimeSpan.FromTicks(item.Etapas.Sum(e=>e.Duracion.Ticks));
            var mayor=item.Etapas.OrderByDescending(e=>e.Duracion).FirstOrDefault();if(mayor is not null){item.EtapaMayorDemora=mayor.Etapa;item.DuracionMayorDemora=mayor.Duracion;}
            datos.Ordenes.Add(item);
        }
        datos.TotalOrdenes=datos.Ordenes.Count;datos.OrdenesEnCurso=datos.Ordenes.Count(o=>o.EnCurso);datos.OrdenesFinalizadas=datos.TotalOrdenes-datos.OrdenesEnCurso;
        static TimeSpan Promedio(IEnumerable<TimeSpan> tiempos){var l=tiempos.ToList();return l.Count==0?TimeSpan.Zero:TimeSpan.FromTicks((long)l.Average(t=>t.Ticks));}
        datos.PromedioTotal=Promedio(datos.Ordenes.Select(o=>o.TiempoTotal));
        var etapas=datos.Ordenes.SelectMany(o=>o.Etapas).ToList();var ticks=etapas.Sum(e=>e.Duracion.Ticks);
        datos.ResumenEtapas=etapas.GroupBy(e=>e.Etapa).Select(g=>new ResumenEtapaDto{Etapa=g.Key,CantidadOrdenes=g.Count(),OrdenesEnCurso=g.Count(e=>e.EnCurso),Promedio=Promedio(g.Select(e=>e.Duracion)),Maximo=g.Max(e=>e.Duracion),Minimo=g.Min(e=>e.Duracion),Acumulado=TimeSpan.FromTicks(g.Sum(e=>e.Duracion.Ticks)),PorcentajeDelTotal=ticks==0?0:100d*g.Sum(e=>e.Duracion.Ticks)/ticks}).ToList();
        var demora=datos.ResumenEtapas.OrderByDescending(e=>e.Promedio).FirstOrDefault();if(demora is not null){datos.CuelloDeBotella=demora.Etapa;datos.PromedioCuelloDeBotella=demora.Promedio;}
        datos.ResumenProfesionales=datos.Ordenes.GroupBy(o=>o.Medico).Select(g=>new ResumenProfesionalDto{Profesional=g.Key,Especialidad=g.First().Especialidad,OrdenesAtendidas=g.Count(),OrdenesFinalizadas=g.Count(o=>!o.EnCurso),PromedioAtencion=Promedio(g.SelectMany(o=>o.Etapas).Where(e=>e.Etapa=="Consulta").Select(e=>e.Duracion)),PromedioTotalOrden=Promedio(g.Select(o=>o.TiempoTotal)),MaximoAtencion=g.Max(o=>o.TiempoTotal)}).ToList();
        var destacado=datos.ResumenProfesionales.OrderByDescending(p=>p.OrdenesAtendidas).FirstOrDefault();if(destacado is not null){datos.ProfesionalDestacado=destacado.Profesional;datos.OrdenesProfesionalDestacado=destacado.OrdenesAtendidas;}
        return datos;
    }
}
