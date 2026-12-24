using Simetric.Models.EContax;
using HosvetKardex.Web.Services;
using Simetric.Services.EContax;
using Cont = Simetric.Services.EContax.EContaxContabilidadService;

namespace HosvetKardex.Web.Components.Pages;

public partial class DemoVeterinaria
{
    private List<EContaxCuentaContable> CuentasOriginalDemo => Extra.Cuentas.Select((c,i)=>new EContaxCuentaContable
    {
        IdCuenta=i+1,Codigo=c.Codigo,Nombre=c.Nombre,TipoCuenta=c.Grupo.ToUpperInvariant(),
        Naturaleza=c.Naturaleza ?? (c.Grupo is "Activo" or "Gasto" or "Costo" ? "DEUDORA":"ACREEDORA"), CodigoPadre=c.Padre, Nivel=c.Nivel, EsMovimiento=c.Movimiento, AceptaAuxiliar=c.Auxiliar, ClasificacionFlujo=c.Flujo, Activa=c.Activa
    }).ToList();
    private IEnumerable<AsientoPrueba> PeriodoContableDemo(DateTime desde,DateTime hasta) =>
        Extra.Libro.Where(a=>a.Fecha.Date>=desde.Date&&a.Fecha.Date<=hasta.Date);
    private List<EContaxAsientoContable> LibroDiarioOriginalDemo(DateTime desde,DateTime hasta)
    {
        var cuentas=CuentasOriginalDemo.ToDictionary(c=>c.Codigo);
        EContaxAsientoDetalle Detalle(string codigo,decimal debe,decimal haber,int linea,string concepto)
        {
            cuentas.TryGetValue(codigo,out var c);
            return new(){IdCuenta=c?.IdCuenta??0,CodigoCuenta=codigo,NombreCuenta=c?.Nombre??codigo,Linea=linea,Detalle=concepto,Debe=debe,Haber=haber};
        }
        return Extra.Libro.Select((a,i)=>(a,i)).Where(x=>x.a.Fecha.Date>=desde.Date&&x.a.Fecha.Date<=hasta.Date)
            .OrderBy(x=>x.a.Fecha).ThenBy(x=>x.i).Select(x=>new EContaxAsientoContable
            {
                IdAsiento=x.i+1,NumeroAsiento=$"DEMO-{x.i+1:0000}",Fecha=x.a.Fecha,Glosa=x.a.Concepto,ModuloOrigen="DEMO",
                TotalDebe=x.a.Valor,TotalHaber=x.a.Valor,Detalles=[Detalle(x.a.Debe,x.a.Valor,0,1,x.a.Concepto),Detalle(x.a.Haber,0,x.a.Valor,2,x.a.Concepto)]
            }).ToList();
    }
    private static decimal NetoCuentaDemo(EContaxCuentaContable c,IEnumerable<AsientoPrueba> datos)
    {
        var neto=datos.Sum(a=>(a.Debe==c.Codigo?a.Valor:0)-(a.Haber==c.Codigo?a.Valor:0));
        return c.Naturaleza=="DEUDORA"?neto:-neto;
    }
    private List<Cont.LibroMayorResultDto> LibroMayorOriginalDemo(DateTime desde,DateTime hasta)
    {
        var previos=Extra.Libro.Where(a=>a.Fecha.Date<desde.Date).ToList();
        var asientos=LibroDiarioOriginalDemo(desde,hasta);
        return CuentasOriginalDemo.Select(c=>{
            var inicial=NetoCuentaDemo(c,previos);var saldo=inicial;
            var movimientos=asientos.SelectMany(a=>a.Detalles.Where(d=>d.CodigoCuenta==c.Codigo).Select(d=>{
                saldo+=c.Naturaleza=="DEUDORA"?d.Debe-d.Haber:d.Haber-d.Debe;
                return new Cont.LibroMayorMovimientoDto(a.Fecha,a.NumeroAsiento,a.Glosa,d.Detalle,d.Debe,d.Haber,saldo);
            })).ToList();
            return new Cont.LibroMayorResultDto(c,inicial,movimientos,movimientos.Sum(m=>m.Debe),movimientos.Sum(m=>m.Haber),saldo);
        }).ToList();
    }
    private List<Cont.BalanceComprobacionRowDto> BalanceComprobacionOriginalDemo(DateTime desde,DateTime hasta) =>
        LibroMayorOriginalDemo(desde,hasta).Where(x=>x.TotalDebe!=0||x.TotalHaber!=0).Select(x=>new Cont.BalanceComprobacionRowDto(
            x.Cuenta.IdCuenta,x.Cuenta.Codigo,x.Cuenta.Nombre,x.Cuenta.TipoCuenta,x.TotalDebe,x.TotalHaber,
            Math.Max(0,x.TotalDebe-x.TotalHaber),Math.Max(0,x.TotalHaber-x.TotalDebe))).ToList();
    private List<Cont.EstadoFinancieroRowDto> FilasFinancierasDemo(IEnumerable<AsientoPrueba> datos) =>
        CuentasOriginalDemo.Select(c=>new Cont.EstadoFinancieroRowDto(c.Codigo,c.Nombre,c.TipoCuenta,NetoCuentaDemo(c,datos))).Where(x=>x.Saldo!=0).ToList();
    private Cont.BalanceGeneralResultDto BalanceGeneralOriginalDemo(DateTime corte)
    {
        var filas=FilasFinancierasDemo(Extra.Libro.Where(a=>a.Fecha.Date<=corte.Date).ToList());
        var activo=filas.Where(x=>x.TipoCuenta=="ACTIVO").ToList();var pasivo=filas.Where(x=>x.TipoCuenta=="PASIVO").ToList();var patrimonio=filas.Where(x=>x.TipoCuenta=="PATRIMONIO").ToList();
        var resultado=filas.Where(x=>x.TipoCuenta=="INGRESO").Sum(x=>x.Saldo)-filas.Where(x=>x.TipoCuenta is "GASTO" or "COSTO").Sum(x=>x.Saldo);
        return new(activo,pasivo,patrimonio,resultado,activo.Sum(x=>x.Saldo),pasivo.Sum(x=>x.Saldo),patrimonio.Sum(x=>x.Saldo)+resultado);
    }
    private Cont.EstadoResultadosResultDto EstadoResultadosOriginalDemo(DateTime desde,DateTime hasta)
    {
        var filas=FilasFinancierasDemo(PeriodoContableDemo(desde,hasta).ToList());
        var ingresos=filas.Where(x=>x.TipoCuenta=="INGRESO").ToList();var costos=filas.Where(x=>x.TipoCuenta=="COSTO").ToList();var gastos=filas.Where(x=>x.TipoCuenta=="GASTO").ToList();
        var i=ingresos.Sum(x=>x.Saldo);var c=costos.Sum(x=>x.Saldo);var g=gastos.Sum(x=>x.Saldo);
        return new(ingresos,costos,gastos,i,c,i-c,g,i-c-g);
    }
    private Cont.EstadoResultadosMensualResultDto EstadoMensualOriginalDemo(int anio)
    {
        var datos=Extra.Libro.Where(a=>a.Fecha.Year==anio).ToList();
        var filas=CuentasOriginalDemo.Where(c=>c.TipoCuenta is "INGRESO" or "GASTO" or "COSTO").Select(c=>{
            var meses=Enumerable.Range(1,12).Select(m=>NetoCuentaDemo(c,datos.Where(a=>a.Fecha.Month==m))).ToArray();
            return new Cont.EstadoResultadosMensualRowDto(c.Codigo,c.Nombre,c.TipoCuenta,meses,meses.Sum());
        }).Where(x=>x.Meses.Any(m=>m!=0)).ToList();
        var ingresos=filas.Where(x=>x.Tipo=="INGRESO").ToList();var costos=filas.Where(x=>x.Tipo=="COSTO").ToList();var gastos=filas.Where(x=>x.Tipo=="GASTO").ToList();
        decimal[] Totales(List<Cont.EstadoResultadosMensualRowDto> xs)=>Enumerable.Range(0,12).Select(m=>xs.Sum(x=>x.Meses[m])).ToArray();
        var i=Totales(ingresos);var c=Totales(costos);var g=Totales(gastos);var n=Enumerable.Range(0,12).Select(m=>i[m]-c[m]-g[m]).ToArray();
        return new(anio,ingresos,costos,gastos,i,c,g,n,i.Sum(),c.Sum(),g.Sum(),n.Sum());
    }
    private Cont.FlujoEfectivoResultDto FlujoEfectivoOriginalDemo(DateTime desde,DateTime hasta)
    {
        static bool Efectivo(string codigo)=>codigo is "1.01.01" or "1.01.02";
        static decimal Movimiento(AsientoPrueba a)=>(Efectivo(a.Debe)?a.Valor:0)-(Efectivo(a.Haber)?a.Valor:0);
        var inicial=Extra.Libro.Where(a=>a.Fecha.Date<desde.Date).Sum(Movimiento);
        var filas=PeriodoContableDemo(desde,hasta).Where(a=>Movimiento(a)!=0).Select(a=>{
            var otra=Efectivo(a.Debe)?a.Haber:a.Debe;
            var grupo=Extra.Cuentas.FirstOrDefault(c=>c.Codigo==otra)?.Grupo;
            var categoria=grupo=="Patrimonio"?"FINANCIAMIENTO":"OPERACION";
            return new Cont.FlujoEfectivoItemDto(a.Concepto,categoria,Movimiento(a));
        }).ToList();
        var op=filas.Where(x=>x.Categoria=="OPERACION").ToList();var fin=filas.Where(x=>x.Categoria=="FINANCIAMIENTO").ToList();
        var o=op.Sum(x=>x.Monto);var f=fin.Sum(x=>x.Monto);
        return new(inicial,op,[],fin,o,0,f,o+f,inicial+o+f);
    }
    private List<EContaxAfCategoria> CategoriasBienOriginalDemo()=>Extra.CategoriasBien.Select((c,i)=>(c,i)).Where(x=>x.c.Tipo==TipoBien).Select(x=>new EContaxAfCategoria
    {
        Id=x.i+1,Nombre=x.c.Nombre,VidaUtilMeses=x.c.Meses,IdCuentaActivo=x.c.CuentaActivo,
        IdCuentaAcumulada=x.c.CuentaAcumulada,IdCuentaGasto=x.c.CuentaGasto
    }).ToList();
    private string? GuardarCategoriaBienOriginalDemo(EContaxAfCategoria modelo)
    {
        var nombre=modelo.Nombre.Trim();
        if(nombre.Length==0||modelo.VidaUtilMeses<(TipoBien=="Activo"?0:1)||modelo.VidaUtilMeses>1200)return "Ingresa el nombre y la vida útil válida.";
        var cuentas=CuentasOriginalDemo;
        if(!cuentas.Any(c=>c.IdCuenta==modelo.IdCuentaActivo&&c.TipoCuenta=="ACTIVO"))return "Selecciona una cuenta de activo.";
        if(modelo.VidaUtilMeses>0&&(!cuentas.Any(c=>c.IdCuenta==modelo.IdCuentaAcumulada&&c.TipoCuenta=="ACTIVO")||modelo.IdCuentaActivo==modelo.IdCuentaAcumulada||!cuentas.Any(c=>c.IdCuenta==modelo.IdCuentaGasto&&c.TipoCuenta is "GASTO" or "COSTO")))return "Selecciona cuentas diferentes de activo, acumulada y gasto o costo.";
        if(Extra.CategoriasBien.Select((c,i)=>(c,i)).Any(x=>x.i+1!=modelo.Id&&x.c.Tipo==TipoBien&&string.Equals(x.c.Nombre,nombre,StringComparison.OrdinalIgnoreCase)))return "Ya existe una categoría con ese nombre.";
        var categoria=new CategoriaBien(nombre,TipoBien,modelo.VidaUtilMeses,modelo.IdCuentaActivo,modelo.VidaUtilMeses==0?0:modelo.IdCuentaAcumulada,modelo.VidaUtilMeses==0?0:modelo.IdCuentaGasto);
        if(modelo.Id==0)Extra.CategoriasBien.Add(categoria);
        else if(modelo.Id<=Extra.CategoriasBien.Count&&modelo.Id>0&&Extra.CategoriasBien[modelo.Id-1].Tipo==TipoBien)
        {
            var anterior=Extra.CategoriasBien[modelo.Id-1];Extra.CategoriasBien[modelo.Id-1]=categoria;
            foreach(var b in BienesVista.Where(b=>b.Categoria==anterior.Nombre))b.Categoria=nombre;
        }
        else return "No se encontró la categoría.";
        return null;
    }
    private void RegistrarHistorialBienDemo(BienDemo b,DateTime fecha,string tipo,decimal costo,decimal depreciacion,string motivo)
    {
        Extra.BienesHistorial.Add(new(){Id=Extra.BienesHistorial.Count+1,IdActivo=b.Id,Fecha=fecha,Tipo=tipo,CambioCosto=costo,CambioDepreciacion=depreciacion,Ubicacion=b.Ubicacion,Responsable=b.Responsable,Motivo=motivo});
    }
    private List<EContaxAfMovimiento> HistorialBienOriginalDemo(DateTime corte,int id)=>Extra.BienesHistorial.Where(m=>m.IdActivo==id&&m.Fecha.Date<=corte.Date).OrderBy(m=>m.Fecha).ThenBy(m=>m.Id).ToList();
    private List<EContaxAfSaldo> SaldosBienOriginalDemo(DateTime corte)
    {
        return BienesVista.Where(b=>b.Fecha.Date<=corte.Date).Select(b=>{
            var h=HistorialBienOriginalDemo(corte,b.Id);var ultimo=h.LastOrDefault();var categoria=Extra.CategoriasBien.FirstOrDefault(c=>c.Tipo==TipoBien&&c.Nombre==b.Categoria);
            return new EContaxAfSaldo(new EContaxAfActivo{Id=b.Id,Codigo=b.Codigo,Nombre=b.Nombre,PuestaEnServicio=b.Fecha,ValorResidual=b.Residual,VidaUtilMeses=categoria?.Meses??0, IdCategoria=categoria is null ? 0 : Extra.CategoriasBien.IndexOf(categoria)+1, Referencia=b.Referencia},
                h.Sum(m=>m.CambioCosto),h.Sum(m=>m.CambioDepreciacion),ultimo?.Ubicacion??b.Ubicacion,ultimo?.Responsable??b.Responsable,h.Any(m=>m.Tipo=="BAJA"));
        }).ToList();
    }
    private DemoBienesAdaptador BienesOriginalDemo => new()
    {
        Categorias = CategoriasBienOriginalDemo,
        Saldos = SaldosBienOriginalDemo,
        Historial = HistorialBienOriginalDemo,
        Crear = CrearBienOriginalDemo,
        Mover = MoverBienOriginalDemo
    };
    private void CrearBienOriginalDemo(EContaxAfActivo modelo, DateTime alta, decimal costo, decimal acumulada, bool saldoInicial, string ubicacion, string responsable)
    {
        if (!VistaPermitidaDemo(Vista) || Vista is not ("activosregistro" or "intangiblesregistro")) throw new UnauthorizedAccessException("Vista no autorizada.");
        var cat = CategoriasBienOriginalDemo().FirstOrDefault(c => c.Id == modelo.IdCategoria);
        if (cat is null || string.IsNullOrWhiteSpace(modelo.Codigo) || string.IsNullOrWhiteSpace(modelo.Nombre) || costo <= 0
            || modelo.ValorResidual < 0 || modelo.ValorResidual > costo || acumulada < 0 || acumulada > costo - modelo.ValorResidual
            || alta.Date < modelo.PuestaEnServicio.Date || alta.Date > DateTime.Today || BienesVista.Any(b => b.Codigo.Equals(modelo.Codigo.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Revisa categoría, fechas, código, costo y saldo inicial.");
        if (!saldoInicial && acumulada != 0) throw new InvalidOperationException("Marca saldo inicial para registrar depreciación acumulada.");
        var b = new BienDemo { Id = Siguiente(Extra.Bienes.Select(x => x.Id)), Tipo = TipoBien, Codigo = modelo.Codigo.Trim(), Nombre = modelo.Nombre.Trim(),
            Categoria = cat.Nombre, Fecha = modelo.PuestaEnServicio.Date, Costo = costo, Residual = modelo.ValorResidual, Acumulado = acumulada,
            Ubicacion = ubicacion, Responsable = responsable, Referencia = modelo.Referencia ?? "" };
        Extra.Bienes.Add(b);
        RegistrarHistorialBienDemo(b, alta.Date, "ALTA", costo, acumulada, "Registro demo");
        Registrar("Registro demo " + b.Codigo);
    }
    private void MoverBienOriginalDemo(int id, EContaxAfMovimiento m)
    {
        if (!VistaPermitidaDemo(Vista) || Vista is not ("activosmovimientos" or "intangiblesmovimientos")) throw new UnauthorizedAccessException("Vista no autorizada.");
        var b = BienesVista.FirstOrDefault(x => x.Id == id);
        if (b is null || b.Baja || string.IsNullOrWhiteSpace(m.Motivo) || m.Tipo is not ("AJUSTE" or "TRASLADO" or "BAJA")
            || m.Fecha.Date > DateTime.Today || m.Fecha.Date < b.Fecha.Date || Extra.BienesHistorial.Any(h => h.IdActivo == id && h.Fecha.Date > m.Fecha.Date)
            || (m.Tipo == "AJUSTE" && b.Costo + m.CambioCosto < b.Acumulado + b.Residual))
            throw new InvalidOperationException("Verifica el bien, fecha, movimiento y motivo.");
        if (m.Tipo == "TRASLADO") { b.Ubicacion = m.Ubicacion ?? ""; b.Responsable = m.Responsable ?? ""; }
        if (m.Tipo == "AJUSTE") b.Costo += m.CambioCosto;
        if (m.Tipo == "BAJA") b.Baja = true;
        RegistrarHistorialBienDemo(b, m.Fecha, m.Tipo, m.Tipo == "AJUSTE" ? m.CambioCosto : 0, 0, m.Motivo);
        Registrar("Movimiento demo " + b.Codigo);
    }
}
