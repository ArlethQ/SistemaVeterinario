using System.Data;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services;

/// <summary>Examen vendido que todavía tiene cantidad por homologar con facturas de laboratorio.</summary>
public sealed class ExamenExternoVM
{
    public int CodLinea { get; init; }
    public int CodFactura { get; init; }
    public DateTime? Fecha { get; init; }
    public string Factura { get; init; } = "";
    public string Cliente { get; init; } = "";
    public string Mascota { get; init; } = "";
    public string Examen { get; init; } = "";
    public decimal Cantidad { get; init; }
    /// <summary>Cantidad que no han cobrado otras facturas de laboratorio.</summary>
    public decimal Disponible { get; init; }
    public decimal Vendido { get; init; }
    public decimal CostoUnitario { get; init; }
}

public sealed record LineaCompraVM(int CodLinea, string Descripcion, decimal Cantidad, decimal Valor);
public sealed record UnionExamen(int CodLineaCompra, int CodLinea, decimal Cantidad);
/// <summary>Avance de una venta: exámenes que tiene y los que ya cobraron otras facturas de laboratorio.</summary>
public sealed record AvanceVenta(decimal Total, decimal Homologados);

/// <summary>Examen que ya se unió con un producto de otra factura del mismo laboratorio.</summary>
public sealed record UnionAnterior(int CodCompra, int CodLineaCompra, string Producto, int CodFactura, string Examen, string Mascota);

public sealed record ExamenesCompraVM(
    List<LineaCompraVM> Lineas,
    List<ExamenExternoVM> Examenes,
    List<UnionExamen> Uniones,
    Dictionary<int, AvanceVenta> Ventas,
    List<UnionAnterior> Anteriores);

/// <param name="CubreTodaLaCompra">Todas las líneas son exámenes: no queda mercadería por ingresar a bodega.</param>
public sealed record ResumenExamenesCompra(
    decimal Cantidad, decimal Vendido, decimal CostoEstimado, decimal CostoReal,
    HashSet<int> LineasUnidas, bool CubreTodaLaCompra);

/// <summary>
/// Une cada línea de la factura de un laboratorio externo con los exámenes vendidos que cobra,
/// para conocer el costo real frente al estimado. No genera asientos contables.
/// </summary>
public sealed class ExamenesExternosService(IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<ExamenesCompraVM> ObtenerAsync(int idUsuario, int codCompra)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var empresa = await ObtenerEmpresaCompraAsync(db, idUsuario, codCompra);
        var lineas = await ObtenerLineasAsync(db, codCompra);
        var uniones = await db.ComprasExamenesLineas.AsNoTracking()
            .Where(x => x.CodCompra == codCompra)
            .Select(x => new UnionExamen(x.CodLineaCompra, x.CodLinea, x.Cantidad)).ToListAsync();

        var consulta = ConsultarExamenes(db, empresa, await ObtenerCuentasAsync(db, empresa), codCompra);
        var filas = await consulta.Where(x => x.Cantidad > x.Usado)
            .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.CodLinea)
            .Take(1000)
            .ToListAsync();
        // Los ya guardados en esta compra se muestran siempre, aunque sean antiguos.
        var faltantes = uniones.Select(x => x.CodLinea).Except(filas.Select(x => x.CodLinea)).ToList();
        if (faltantes.Count > 0)
            filas.AddRange(await consulta
                .Where(x => faltantes.Contains(x.CodLinea) && x.Cantidad > x.Usado).ToListAsync());

        var facturas = filas.Select(x => x.CodFactura).Distinct().ToList();
        var ventas = (await consulta.Where(x => facturas.Contains(x.CodFactura))
                .Select(x => new { x.CodFactura, x.Cantidad, x.Usado }).ToListAsync())
            .GroupBy(x => x.CodFactura)
            .ToDictionary(g => g.Key, g => new AvanceVenta(g.Sum(x => x.Cantidad), g.Sum(x => x.Usado)));

        var mascotas = await ObtenerMascotasAsync(db, facturas);

        // Si la venta se anuló después, su examen ya no existe para homologar.
        var visibles = filas.Select(x => x.CodLinea).ToHashSet();
        uniones.RemoveAll(x => !visibles.Contains(x.CodLinea) || lineas.All(l => l.CodLinea != x.CodLineaCompra));

        return new ExamenesCompraVM(
            lineas,
            filas.Select(x => new ExamenExternoVM
            {
                CodLinea = x.CodLinea,
                CodFactura = x.CodFactura,
                Fecha = x.Fecha,
                Factura = FormatearFactura(x.Serie, x.Numero, x.CodFactura),
                Cliente = x.Cliente?.Trim() ?? "",
                Mascota = mascotas.GetValueOrDefault(x.CodFactura, ""),
                Examen = x.Examen ?? "Examen",
                Cantidad = x.Cantidad,
                Disponible = x.Cantidad - x.Usado,
                Vendido = x.Vendido,
                CostoUnitario = x.Costo
            }).ToList(),
            uniones,
            ventas,
            await ObtenerAnterioresAsync(db, empresa, codCompra));
    }

    /// <summary>Lo unido en las últimas facturas del mismo laboratorio, para sugerirlo cuando repite el nombre del producto.</summary>
    private static async Task<List<UnionAnterior>> ObtenerAnterioresAsync(AppDbContext db, int empresa, int codCompra)
    {
        var ruc = await (
            from c in db.ComprasFacturas.AsNoTracking()
            join p in db.Clientes.AsNoTracking() on c.CodClientes equals p.Codcliente
            where c.CodFactura == codCompra
            select p.Numeroidentificacion).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(ruc)) return [];

        var filas = await (
            from v in db.ComprasExamenesLineas.AsNoTracking()
            join c in db.ComprasFacturas.AsNoTracking() on v.CodCompra equals c.CodFactura
            join p in db.Clientes.AsNoTracking() on c.CodClientes equals p.Codcliente
            join l in db.ComprasDetalleFac.AsNoTracking() on v.CodLineaCompra equals l.CodLinea
            join d in db.Detallefacturas.AsNoTracking() on v.CodLinea equals d.Codlinea
            where v.IdEmpresa == empresa && v.CodCompra != codCompra && c.Estado == true &&
                d.Descripproducto != null && p.Numeroidentificacion == ruc
            orderby v.CodCompra descending, v.Id
            select new { v.CodCompra, v.CodLineaCompra, l.DescripProducto, CodFactura = d.Codfactura, d.Descripproducto })
            .Take(500).ToListAsync();
        if (filas.Count == 0) return [];

        var mascotas = await ObtenerMascotasAsync(db, filas.Select(x => x.CodFactura).Distinct().ToList());
        return filas.Select(x => new UnionAnterior(x.CodCompra, x.CodLineaCompra, x.DescripProducto ?? "",
            x.CodFactura, x.Descripproducto ?? "", mascotas.GetValueOrDefault(x.CodFactura, ""))).ToList();
    }

    public async Task GuardarAsync(int idUsuario, int codCompra, IReadOnlyCollection<UnionExamen> uniones)
    {
        if (uniones.Any(x => x.Cantidad <= 0m || decimal.Round(x.Cantidad, 4) != x.Cantidad))
            throw new InvalidOperationException("Revisa las cantidades: deben ser mayores a cero.");
        if (uniones.DistinctBy(x => (x.CodLineaCompra, x.CodLinea)).Count() != uniones.Count)
            throw new InvalidOperationException("Un examen está repetido en el mismo producto de la factura.");

        await using var contexto = await dbFactory.CreateDbContextAsync();
        await contexto.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var empresa = await ObtenerEmpresaCompraAsync(db, idUsuario, codCompra);
            var lineas = (await ObtenerLineasAsync(db, codCompra)).ToDictionary(x => x.CodLinea);
            if (uniones.Any(x => !lineas.ContainsKey(x.CodLineaCompra)))
                throw new InvalidOperationException("Un producto ya no pertenece a esta factura. Vuelve a abrirla.");

            var ids = uniones.Select(x => x.CodLinea).Distinct().ToList();
            var cuentas = await ObtenerCuentasAsync(db, empresa);
            var examenes = await ConsultarExamenes(db, empresa, cuentas, codCompra)
                .Where(x => ids.Contains(x.CodLinea)).ToDictionaryAsync(x => x.CodLinea);
            foreach (var grupo in uniones.GroupBy(x => x.CodLinea))
            {
                if (!examenes.TryGetValue(grupo.Key, out var examen))
                    throw new InvalidOperationException("Algún examen ya no está disponible. Vuelve a abrir la lista.");
                if (grupo.Sum(x => x.Cantidad) > examen.Cantidad - examen.Usado)
                    throw new InvalidOperationException(
                        $"De \"{examen.Examen}\" solo quedan {examen.Cantidad - examen.Usado:0.##} por homologar. Vuelve a abrir la lista.");
            }

            db.ComprasExamenesLineas.RemoveRange(
                await db.ComprasExamenesLineas.Where(x => x.CodCompra == codCompra).ToListAsync());
            await db.SaveChangesAsync();

            foreach (var grupo in uniones.GroupBy(x => x.CodLineaCompra))
            {
                var unidos = grupo.OrderBy(x => x.CodLinea).ToList();
                var estimados = unidos.Select(x => Redondear(examenes[x.CodLinea].Costo * x.Cantidad)).ToList();
                var reales = Repartir(lineas[grupo.Key].Valor, estimados);
                for (var i = 0; i < unidos.Count; i++)
                {
                    db.ComprasExamenesLineas.Add(new CompraExamenLinea
                    {
                        CodCompra = codCompra,
                        CodLineaCompra = grupo.Key,
                        CodLinea = unidos[i].CodLinea,
                        IdEmpresa = empresa,
                        Cantidad = unidos[i].Cantidad,
                        CostoEstimado = estimados[i],
                        CostoReal = reales[i],
                        IdUsuario = idUsuario,
                        Fecha = DateTime.Now
                    });
                }
            }
            await db.SaveChangesAsync();
            await transaccion.CommitAsync();
        });
    }

    public async Task<Dictionary<int, ResumenExamenesCompra>> ResumirAsync(IReadOnlyCollection<int> compras)
    {
        if (compras.Count == 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync();
        var uniones = await (
            from v in db.ComprasExamenesLineas.AsNoTracking()
            join d in db.Detallefacturas.AsNoTracking() on v.CodLinea equals d.Codlinea
            where compras.Contains(v.CodCompra)
            select new
            {
                v.CodCompra, v.CodLineaCompra, v.Cantidad, v.CostoEstimado, v.CostoReal,
                Vendido = d.Valortproducto, Total = d.Cantproducto
            }).ToListAsync();
        if (uniones.Count == 0) return [];

        var conExamenes = uniones.Select(x => x.CodCompra).Distinct().ToList();
        var lineas = (await db.ComprasDetalleFac.AsNoTracking()
                .Where(x => conExamenes.Contains(x.CodFactura) && x.ValorTProducto > 0m)
                .Select(x => new { x.CodFactura, x.CodLinea }).ToListAsync())
            .ToLookup(x => x.CodFactura, x => x.CodLinea);
        return uniones.GroupBy(x => x.CodCompra).ToDictionary(g => g.Key, g =>
        {
            var unidas = g.Select(x => x.CodLineaCompra).ToHashSet();
            return new ResumenExamenesCompra(
                g.Sum(x => x.Cantidad),
                g.Sum(x => x.Total > 0m ? Redondear(x.Vendido * x.Cantidad / x.Total) : 0m),
                g.Sum(x => x.CostoEstimado),
                g.Sum(x => x.CostoReal),
                unidas,
                lineas[g.Key].All(unidas.Contains));
        });
    }

    private static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Reparte el total en proporción al costo estimado; los centavos sobrantes van a la última línea.</summary>
    internal static List<decimal> Repartir(decimal total, IReadOnlyList<decimal> estimados)
    {
        var resultado = new List<decimal>(estimados.Count);
        var restante = total;
        var pesoRestante = estimados.Sum();
        for (var i = 0; i < estimados.Count; i++)
        {
            var valor = i == estimados.Count - 1 || pesoRestante <= 0m
                ? (i == estimados.Count - 1 ? restante : 0m)
                : Math.Round(restante * estimados[i] / pesoRestante, 2, MidpointRounding.AwayFromZero);
            resultado.Add(valor);
            restante -= valor;
            pesoRestante -= estimados[i];
        }
        return resultado;
    }

    private static async Task<int> ObtenerEmpresaCompraAsync(AppDbContext db, int idUsuario, int codCompra)
    {
        // La compra pudo registrarla otra persona de la misma empresa.
        var empresaUsuario = await AlcanceCuentaVeterinaria.ObtenerEmpresaDocumentosAsync(db, idUsuario);
        var compra = await db.ComprasFacturas.AsNoTracking().FirstOrDefaultAsync(x =>
                x.CodFactura == codCompra && x.Estado == true &&
                (x.Usuario == idUsuario || (empresaUsuario > 0 && x.IdEmpresa == empresaUsuario)))
            ?? throw new InvalidOperationException("La factura de compra ya no está activa.");
        var empresa = compra.IdEmpresa is > 0
            ? compra.IdEmpresa.Value
            : empresaUsuario;
        if (empresa <= 0)
            throw new InvalidOperationException("No se pudo identificar la empresa de esta compra.");
        return empresa;
    }

    private static async Task<List<LineaCompraVM>> ObtenerLineasAsync(AppDbContext db, int codCompra) =>
        (await db.ComprasDetalleFac.AsNoTracking().Where(x => x.CodFactura == codCompra).OrderBy(x => x.CodLinea)
            .Select(x => new { x.CodLinea, x.DescripProducto, x.CantProducto, x.ValorTProducto }).ToListAsync())
        .Select(x => new LineaCompraVM(x.CodLinea, x.DescripProducto?.Trim() ?? "Producto", x.CantProducto ?? 0m,
            Redondear(x.ValorTProducto ?? 0m))).ToList();

    /// <summary>Mascota de cada factura de venta, tomada de la orden veterinaria de la que salió.</summary>
    private static async Task<Dictionary<int, string>> ObtenerMascotasAsync(AppDbContext db, List<int> facturas)
    {
        var ordenes = (await db.Facturas.AsNoTracking()
                .Where(x => facturas.Contains(x.Codfactura) && x.Detalleextra != null)
                .Select(x => new { x.Codfactura, x.Detalleextra }).ToListAsync())
            .Select(x => (x.Codfactura, Orden: Regex.Match(x.Detalleextra!, "\"IdOrdenVeterinaria\"\\s*:\\s*(\\d{1,9})")))
            .Where(x => x.Orden.Success)
            .ToDictionary(x => x.Codfactura, x => int.Parse(x.Orden.Groups[1].Value));
        if (ordenes.Count == 0) return [];

        var ids = ordenes.Values.Distinct().ToList();
        var nombres = await db.Database.SqlQuery<MascotaOrden>($"""
            SELECT o.ordenAten_id AS Orden, MAX(RTRIM(p.mas_nombre)) AS Mascota
            FROM dbo.vt_ordenAtencion o JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            GROUP BY o.ordenAten_id
            """).Where(x => ids.Contains(x.Orden)).ToDictionaryAsync(x => x.Orden, x => x.Mascota ?? "");
        return ordenes.ToDictionary(x => x.Key, x => nombres.GetValueOrDefault(x.Value, ""));
    }

    private sealed record MascotaOrden(int Orden, string? Mascota);

    /// <summary>
    /// Cuentas que facturan a nombre de la empresa. Hacen falta porque muchas facturas de venta se guardan sin empresa.
    /// Cada cuenta pertenece a una sola: las de sucursal (sobre BaseUsuario) según su sede y las demás según su titular.
    /// </summary>
    private static async Task<List<int>> ObtenerCuentasAsync(AppDbContext db, int empresa) =>
        await db.Database.SqlQuery<int>($"""
            SELECT CONVERT(int, {AlcanceCuentaVeterinaria.BaseUsuario} + l.loc_id) AS [Value]
            FROM dbo.vt_localidades l WHERE l.idEmpresa = {empresa}
            UNION
            SELECT e.IdTitular FROM dbo.EMPRESA e
            WHERE e.idEmpresa = {empresa} AND e.IdTitular <= {AlcanceCuentaVeterinaria.BaseUsuario}
              AND NOT EXISTS (SELECT 1 FROM dbo.EMPRESA otra WHERE otra.IdTitular = e.IdTitular AND otra.idEmpresa <> e.idEmpresa)
            """).ToListAsync();

    private static IQueryable<FilaExamen> ConsultarExamenes(
        AppDbContext db, int empresa, List<int> cuentas, int codCompra) =>
        from d in db.Detallefacturas.AsNoTracking()
        join f in db.Facturas.AsNoTracking() on d.Codfactura equals f.Codfactura
        join p in db.Productos.AsNoTracking() on d.Codproducto equals p.Codigo
        join c in db.Clientes.AsNoTracking() on f.Codclientes equals c.Codcliente into clientes
        from c in clientes.DefaultIfEmpty()
        where (f.Idempresa == empresa || (f.Idempresa == null && cuentas.Contains(f.Idusuario ?? 0))) &&
              f.Estado != false && d.Cantproducto > 0 &&
              // Si el costo se registró después de vender, se usa el actual del catálogo.
              (d.Costo > 0 || p.CostoServicio > 0) &&
              (p.Tipocompravena == "S" || p.Tipocompravena == "SERVICIO")
        select new FilaExamen
        {
            CodLinea = d.Codlinea,
            CodFactura = f.Codfactura,
            Fecha = f.Fchautorizacion,
            Serie = f.Serie,
            Numero = f.Numfactura,
            Cliente = c == null ? null : c.Nombrerazonsocial ?? ((c.Nombres ?? "") + " " + (c.Apellidos ?? "")),
            Examen = d.Descripproducto ?? p.Nombre,
            Cantidad = d.Cantproducto,
            Vendido = d.Valortproducto,
            Costo = (d.Costo ?? 0m) > 0 ? (d.Costo ?? 0m) : p.CostoServicio,
            // Lo cobrado por otras compras activas; las anuladas liberan sus exámenes.
            Usado = db.ComprasExamenesLineas
                .Where(v => v.CodLinea == d.Codlinea && v.CodCompra != codCompra &&
                    db.ComprasFacturas.Any(x => x.CodFactura == v.CodCompra && x.Estado == true))
                .Sum(v => (decimal?)v.Cantidad) ?? 0m
        };

    private static string FormatearFactura(string? serie, string? numero, int codigo)
    {
        if (string.IsNullOrWhiteSpace(numero)) return $"#{codigo}";
        var n = numero.Trim();
        var s = serie?.Trim() ?? "";
        return n.Contains('-') || s.Length != 6 ? n : $"{s[..3]}-{s[3..]}-{n}";
    }

    private sealed class FilaExamen
    {
        public int CodLinea { get; init; }
        public int CodFactura { get; init; }
        public DateTime? Fecha { get; init; }
        public string? Serie { get; init; }
        public string? Numero { get; init; }
        public string? Cliente { get; init; }
        public string? Examen { get; init; }
        public decimal Cantidad { get; init; }
        public decimal Vendido { get; init; }
        public decimal Costo { get; init; }
        public decimal Usado { get; init; }
    }
}
