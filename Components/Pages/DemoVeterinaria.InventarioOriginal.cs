using Simetric.DTOs.EContax;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private EContaxInventarioReporteDto ReporteInventarioOriginalDemo(EContaxInventarioReporteFiltroDto f)
    {
        var movimientos = Registros("movimientos").Where(r => r.Estado == "Aplicado")
            .Select(r =>
            {
                var p = Productos.FirstOrDefault(p => p.Nombre == r.Detalle);
                var tipo = r.Responsable.Contains("Salida", StringComparison.OrdinalIgnoreCase) ? "SALIDA" : "ENTRADA";
                var costo = r.Valor;
                return new EContaxInventarioReporteMovimientoDto { IdMovimiento = r.Id, FechaMovimiento = r.Fecha,
                    CodigoProducto = p?.Id ?? 0, CodigoPrincipal = p is null ? "" : Folio(p.Id), NombreProducto = r.Detalle,
                    NombreSucursal = Sucursal, IdSucursal = 1, TipoMovimiento = tipo, Cantidad = r.Cantidad,
                    CostoUnitario = costo, CostoTotal = costo * r.Cantidad, NombreUsuario = "Administrador Demo",
                    Referencia = Folio(r.Id), Observacion = r.Notas };
            }).Where(m => (!f.FechaDesde.HasValue || m.FechaMovimiento.Date >= f.FechaDesde.Value.Date)
                && (!f.FechaHasta.HasValue || m.FechaMovimiento.Date <= f.FechaHasta.Value.Date)
                && (!f.IdSucursal.HasValue || f.IdSucursal == 1) && (!f.CodigoProducto.HasValue || f.CodigoProducto == m.CodigoProducto)
                && (string.IsNullOrWhiteSpace(f.Producto) || Coincide(m.NombreProducto + " " + m.CodigoPrincipal, f.Producto))
                && (string.IsNullOrWhiteSpace(f.TipoMovimiento) || m.TipoMovimiento == f.TipoMovimiento))
            .OrderByDescending(m => m.FechaMovimiento).ThenByDescending(m => m.IdMovimiento).ToList();
        return new() { Sucursales = [new() { IdSucursal = 1, Nombre = Sucursal, Estado = true }], Movimientos = movimientos,
            TotalEntradas = movimientos.Where(m => m.TipoMovimiento == "ENTRADA").Sum(m => m.Cantidad),
            TotalSalidas = movimientos.Where(m => m.TipoMovimiento == "SALIDA").Sum(m => m.Cantidad),
            ValorEntradas = movimientos.Where(m => m.TipoMovimiento == "ENTRADA").Sum(m => m.CostoTotal),
            ValorSalidas = movimientos.Where(m => m.TipoMovimiento == "SALIDA").Sum(m => m.CostoTotal) };
    }
    private DemoBodegasAdaptador BodegasOriginalDemo => new()
    {
        Sucursal = Sucursal,
        Listar = () => Registros("bodegas").Select(r=>new EContaxBodegaDto{ IdBodega=r.Id, IdSucursal=1, NombreSucursal=Sucursal, Nombre=r.Detalle,
            Codigo=string.IsNullOrWhiteSpace(r.Categoria)||r.Categoria=="Control"?Folio(r.Id):r.Categoria, Direccion=r.Responsable, Observacion=r.Notas, Estado=r.Estado=="Activa"}).ToList(),
        Guardar = m =>
        {
            if(!VistaPermitidaDemo("bodegas"))throw new UnauthorizedAccessException("Vista no autorizada.");
            if(m.IdSucursal!=1||string.IsNullOrWhiteSpace(m.Nombre)||string.IsNullOrWhiteSpace(m.Codigo)||Registros("bodegas").Any(r=>r.Id!=m.IdBodega&&(r.Detalle.Equals(m.Nombre.Trim(),StringComparison.OrdinalIgnoreCase)||r.Categoria.Equals(m.Codigo.Trim(),StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Completa nombre y código de bodega sin duplicar registros.");
            var r=Registros("bodegas").FirstOrDefault(x=>x.Id==m.IdBodega);
            if(m.IdBodega>0&&r is null)throw new InvalidOperationException("Bodega no disponible.");
            r??=AgregarRegistro("bodegas",0,m.Nombre,m.Direccion??"");
            r.Detalle=m.Nombre.Trim();r.Categoria=m.Codigo.Trim();r.Responsable=m.Direccion??"";r.Notas=m.Observacion??"";
        },
        Estado = (id,activo) =>
        {
            if(!VistaPermitidaDemo("bodegas"))throw new UnauthorizedAccessException("Vista no autorizada.");
            var r=Registros("bodegas").FirstOrDefault(r=>r.Id==id)??throw new InvalidOperationException("Bodega no disponible.");
            r.Estado=activo?"Activa":"Inactiva";
        }
    };
}
