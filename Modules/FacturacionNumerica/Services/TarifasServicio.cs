using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services;

public static class TarifasServicio
{
    internal static async Task<int> EmpresaUsuarioAsync(AppDbContext db, int usuario)
    {
        if (usuario > 1000000)
            return await AlcanceCuentaVeterinaria.ObtenerEmpresaDocumentosAsync(db, usuario);
        var asignacion = await db.EContaxUsuariosContexto.AsNoTracking().Where(x => x.IdUsuario == usuario)
            .Select(x => new { x.Estado, x.Suspendido, x.IdEmpresa }).SingleOrDefaultAsync();
        if (asignacion != null) return asignacion.Estado && !asignacion.Suspendido ? asignacion.IdEmpresa : 0;
        return await AlcanceCuentaVeterinaria.ObtenerEmpresaDocumentosAsync(db, usuario);
    }

    public static IQueryable<Producto> Catalogo(AppDbContext db) =>
        db.Productos.Where(p => p.CatalogoEmisorId == null &&
            (p.Tipocompravena == "S" || p.Tipocompravena == "SERVICIO"));

    public static IQueryable<Producto> CatalogoGeneral(AppDbContext db) =>
        Catalogo(db).Where(p => p.ServicioPredeterminado || (p.Idempresa == null && p.Idusuario == null));

    internal static IQueryable<Producto> ParaFacturar(AppDbContext db, IQueryable<Producto> habituales,
        int empresa, IReadOnlyCollection<int> titulares)
    {
        var catalogo = Catalogo(db).Select(p => p.Codigo);
        var generales = CatalogoGeneral(db).Select(p => p.Codigo);
        var tarifas = db.ServiciosPreciosEmpresa.Where(t => t.IdEmpresa == empresa && !t.Oculto).Select(t => t.CodigoProducto);
        var otros = habituales.Where(p => !catalogo.Contains(p.Codigo)).Select(p => p.Codigo);
        return db.Productos.Where(p => otros.Contains(p.Codigo) || (catalogo.Contains(p.Codigo) &&
            ((p.ValorUnitario != null && (p.Idempresa == empresa ||
                (p.Idempresa == null && p.Idusuario.HasValue && titulares.Contains(p.Idusuario.Value)))) ||
             (generales.Contains(p.Codigo) && tarifas.Contains(p.Codigo)))));
    }

    internal static async Task AplicarAsync(AppDbContext db, int empresa, List<Producto> productos)
    {
        if (productos.Count == 0) return;

        var ids = productos.Select(p => p.Codigo).ToArray();
        var generales = CatalogoGeneral(db).Select(p => p.Codigo);
        var precios = await db.ServiciosPreciosEmpresa.Where(t => t.IdEmpresa == empresa && !t.Oculto &&
                ids.Contains(t.CodigoProducto) && generales.Contains(t.CodigoProducto) &&
                db.Productos.Any(p => p.Codigo == t.CodigoProducto && (p.Idempresa == null || p.Idempresa != empresa)))
            .ToDictionaryAsync(t => t.CodigoProducto, t => t.Precio);

        var preciosConsultaDb = await db.Database
            .SqlQuery<ConsultaPrecioEmpresaRow>($"SELECT NombreConsulta, Precio FROM dbo.CONSULTA_PRECIO_EMPRESA WHERE IdEmpresa = {empresa}")
            .ToListAsync();
        var preciosConsulta = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var pc in preciosConsultaDb)
        {
            if (!string.IsNullOrWhiteSpace(pc.NombreConsulta))
                preciosConsulta[pc.NombreConsulta.Trim()] = pc.Precio;
        }

        foreach (var p in productos)
        {
            if (precios.TryGetValue(p.Codigo, out var precio))
                p.ValorUnitario = precio;
            if (p.Tipocompravena is "S" or "SERVICIO" &&
                !string.IsNullOrWhiteSpace(p.Nombre) &&
                preciosConsulta.TryGetValue(p.Nombre.Trim(), out var precioConsulta))
            {
                p.ValorUnitario = precioConsulta;
            }
        }
    }

    private sealed class ConsultaPrecioEmpresaRow
    {
        public string? NombreConsulta { get; set; }
        public decimal Precio { get; set; }
    }
}
