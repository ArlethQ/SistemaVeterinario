using HosvetKardex.Web.Services;
using Simetric.Models.EContax;
using Simetric.Services.EContax;
namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private sealed record DetalleLoteOriginal(int IdBien, decimal Importe, string CuentaGasto, string CuentaAcumulada);
    private sealed class LoteBienOriginal
    {
        public string Tipo = "";
        public EContaxAfDepreciacionLote Lote = new();
        public List<DetalleLoteOriginal> Detalles = [];
    }
    private IEnumerable<LoteBienOriginal> LotesTipoOriginal => Extra.LotesOriginales.Where(l => l.Tipo == TipoBien);
    private DemoLotesBienesAdaptador LotesOriginalDemo => new()
    {
        Lotes = () => LotesTipoOriginal.OrderByDescending(l => l.Lote.Periodo).ThenByDescending(l => l.Lote.Id).Select(l => new EContaxAfLoteResumen(l.Lote,l.Detalles.Count,l.Detalles.Sum(d=>d.Importe))).ToList(),
        Periodo = PeriodoLoteOriginalDemo, Simular = SimularLoteOriginalDemo, Operar = OperarLoteOriginalDemo,
        Detalle = id => LotesTipoOriginal.FirstOrDefault(l => l.Lote.Id == id)?.Detalles.Select(d =>
        { var b=Extra.Bienes.First(x=>x.Id==d.IdBien); return new EContaxAfDetalleResumen(b.Codigo,b.Nombre,d.Importe); }).ToList() ?? []
    };
    private DateTime? PeriodoLoteOriginalDemo()
    {
        var ultimo=LotesTipoOriginal.Where(l=>l.Lote.Estado=="CONTABILIZADO").Select(l=>(DateTime?)l.Lote.Periodo).Max();
        if(ultimo.HasValue)return ultimo.Value.AddMonths(1);
        var primera=BienesVista.Where(b=>!b.Baja&&b.Neto>b.Residual&&Extra.CategoriasBien.Any(c=>c.Tipo==TipoBien&&c.Nombre==b.Categoria&&c.Meses>0)).Select(b=>(DateTime?)b.Fecha).Min();
        return primera.HasValue?new DateTime(primera.Value.Year,primera.Value.Month,1):null;
    }
    private void ValidarLotePermiso()
    {
        if (!VistaPermitidaDemo(Vista) || Vista is not ("activosdepreciacion" or "intangiblesamortizacion")) throw new UnauthorizedAccessException("Vista no autorizada.");
    }
    private void SimularLoteOriginalDemo(DateTime periodo)
    {
        ValidarLotePermiso();
        if(PeriodoLoteOriginalDemo()!=periodo||periodo>DateTime.Today||LotesTipoOriginal.Any(l=>l.Lote.Estado is "SIMULADO" or "APROBADO"))throw new InvalidOperationException("Período no disponible.");
        var corte=periodo.AddMonths(1).AddDays(-1);
        var lote=new LoteBienOriginal{Tipo=TipoBien,Lote=new(){Id=Siguiente(Extra.LotesOriginales.Select(l=>l.Lote.Id)),Periodo=periodo,Estado="SIMULADO",CreadoUtc=DateTime.UtcNow}};
        foreach(var b in BienesVista.Where(b=>!b.Baja&&b.Fecha.Date<=corte&&b.Neto>b.Residual))
        {
            var cat=Extra.CategoriasBien.FirstOrDefault(c=>c.Tipo==TipoBien&&c.Nombre==b.Categoria);
            if(cat is null||cat.Meses<=0)continue;
            var gasto=CuentasOriginalDemo.FirstOrDefault(c=>c.IdCuenta==cat.CuentaGasto);
            var acum=CuentasOriginalDemo.FirstOrDefault(c=>c.IdCuenta==cat.CuentaAcumulada);
            if(gasto is null||acum is null||gasto.Codigo==acum.Codigo)throw new InvalidOperationException("Configura las cuentas de la categoría "+cat.Nombre+".");
            var importe=Math.Min(b.Neto-b.Residual,Math.Round((b.Costo-b.Residual)/cat.Meses,2));
            if(importe>0)lote.Detalles.Add(new(b.Id,importe,gasto.Codigo,acum.Codigo));
        }
        Extra.LotesOriginales.Add(lote);
    }
    private void OperarLoteOriginalDemo(string operacion,int id)
    {
        ValidarLotePermiso();
        var l=LotesTipoOriginal.FirstOrDefault(x=>x.Lote.Id==id)??throw new InvalidOperationException("Lote no encontrado.");
        switch(operacion)
        {
            case "Aprobar" when l.Lote.Estado=="SIMULADO":
                l.Lote.Estado="APROBADO";break;
            case "Descartar" when l.Lote.Estado is "SIMULADO" or "APROBADO":
                l.Lote.Estado="DESCARTADO";break;
            case "Contabilizar" when l.Lote.Estado=="APROBADO":
                if(!VistaPermitidaDemo("asientos"))throw new UnauthorizedAccessException("No tienes permiso para contabilizar.");
                if(l.Detalles.Any(d=>!BienesVista.Any(b=>b.Id==d.IdBien&&!b.Baja&&b.Neto-b.Residual>=d.Importe)))throw new InvalidOperationException("Los saldos cambiaron. Descarta y simula nuevamente.");
                l.Lote.IdAsiento=Extra.Libro.Count+1;
                foreach(var d in l.Detalles)
                {
                    var b=BienesVista.First(b=>b.Id==d.IdBien);b.Acumulado+=d.Importe;
                    RegistrarHistorialBienDemo(b,l.Lote.Periodo.AddMonths(1).AddDays(-1),TipoBien=="Activo"?"DEPRECIACION":"AMORTIZACION",0,d.Importe,"Lote DEMO-"+id);
                    Extra.Libro.Add(new(l.Lote.Periodo.AddMonths(1).AddDays(-1),"Lote DEMO-"+id+" "+b.Codigo,d.CuentaGasto,d.CuentaAcumulada,d.Importe));
                }
                l.Lote.Estado="CONTABILIZADO";break;
            case "Reversar" when l.Lote.Estado=="CONTABILIZADO" && !LotesTipoOriginal.Any(x=>x.Lote.Estado=="CONTABILIZADO"&&x.Lote.Periodo>l.Lote.Periodo):
                if(!VistaPermitidaDemo("asientos"))throw new UnauthorizedAccessException("No tienes permiso para revertir.");
                if(l.Detalles.Any(d=>!BienesVista.Any(b=>b.Id==d.IdBien&&b.Acumulado>=d.Importe)))throw new InvalidOperationException("El saldo no permite revertir.");
                l.Lote.IdAsientoReverso=Extra.Libro.Count+1;
                foreach(var d in l.Detalles)
                {
                    var b=BienesVista.First(b=>b.Id==d.IdBien);b.Acumulado-=d.Importe;
                    RegistrarHistorialBienDemo(b,l.Lote.Periodo.AddMonths(1).AddDays(-1),"REVERSO",0,-d.Importe,"Reverso DEMO-"+id);
                    Extra.Libro.Add(new(l.Lote.Periodo.AddMonths(1).AddDays(-1),"Reverso DEMO-"+id+" "+b.Codigo,d.CuentaAcumulada,d.CuentaGasto,d.Importe));
                }
                l.Lote.Estado="REVERSADO";break;
            default: throw new InvalidOperationException("Estado del lote incompatible con la operación.");
        }
    }
}
