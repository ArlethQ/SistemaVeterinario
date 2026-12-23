using System.Data;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services;

public sealed class ExamenExternoVM
{
    public int CodLinea { get; init; }
    public DateTime? Fecha { get; init; }
    public string Factura { get; init; } = "";
    public string Examen { get; init; } = "";
    public decimal Cantidad { get; init; }
    public decimal Vendido { get; init; }
    public decimal CostoEstimado { get; init; }
    public bool Seleccionado { get; set; }
}

public sealed record ExamenesCompraVM(decimal Subtotal, decimal? CostoReal, List<ExamenExternoVM> Examenes);
public sealed record ResumenExamenesCompra(int Cantidad, decimal Vendido, decimal CostoEstimado, decimal CostoReal, decimal SubtotalCompra)
{
    /// <summary>La factura no trae nada más que exámenes, así que no queda mercadería por ingresar a bodega.</summary>
    public bool CubreTodaLaCompra => Cantidad > 0 && CostoReal >= SubtotalCompra;
}

/// <summary>
/// Relaciona las facturas de compra de laboratorios externos con los exámenes vendidos que cubren,
/// para conocer el costo real frente al estimado. No genera asientos contables.
/// </summary>
public sealed class ExamenesExternosService(IDbContextFactory<AppDbContext> dbFactory)
{
    public async Task<ExamenesCompraVM> ObtenerAsync(int idUsuario, int codCompra)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var (compra, empresa) = await ObtenerCompraAsync(db, idUsuario, codCompra);
        var filas = await ConsultarDisponibles(db, empresa, codCompra)
            .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.CodLinea)
            .Take(1000)
            .ToListAsync();
        // Los ya guardados en esta compra se muestran siempre, aunque sean antiguos.
        var vinculos = await db.ComprasExamenesExternos.AsNoTracking()
            .Where(x => x.CodCompra == codCompra).ToDictionaryAsync(x => x.CodLinea);
        var faltantes = vinculos.Keys.Except(filas.Select(x => x.CodLinea)).ToList();
        if (faltantes.Count > 0)
            filas.AddRange(await ConsultarDisponibles(db, empresa, codCompra)
                .Where(x => faltantes.Contains(x.CodLinea)).ToListAsync());

        return new ExamenesCompraVM(
            compra.Subtotal ?? 0m,
            vinculos.Count > 0 ? vinculos.Values.Sum(x => x.CostoReal) : null,
            filas.Select(x => new ExamenExternoVM
            {
                CodLinea = x.CodLinea,
                Fecha = x.Fecha,
                Factura = FormatearFactura(x.Serie, x.Numero, x.CodFactura),
                Examen = x.Examen ?? "Examen",
                Cantidad = x.Cantidad,
                Vendido = x.Vendido,
                CostoEstimado = Math.Round(x.Costo * x.Cantidad, 2, MidpointRounding.AwayFromZero),
                Seleccionado = vinculos.ContainsKey(x.CodLinea)
            }).OrderByDescending(x => x.Seleccionado).ThenByDescending(x => x.Fecha).ToList());
    }

    public async Task GuardarAsync(int idUsuario, int codCompra, IReadOnlyCollection<int> lineas, decimal costoReal)
    {
        var ids = lineas.Distinct().ToList();
        if (ids.Count > 0 && (costoReal < 0m || decimal.Round(costoReal, 2) != costoReal))
            throw new InvalidOperationException("Ingresa un valor cobrado válido, con hasta dos decimales.");

        await using var contexto = await dbFactory.CreateDbContextAsync();
        await contexto.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var (compra, empresa) = await ObtenerCompraAsync(db, idUsuario, codCompra);
            if (ids.Count > 0 && costoReal > (compra.Subtotal ?? 0m))
                throw new InvalidOperationException("El valor de los exámenes no puede superar el subtotal de la factura.");

            var examenes = await ConsultarDisponibles(db, empresa, codCompra)
                .Where(x => ids.Contains(x.CodLinea)).OrderBy(x => x.CodLinea).ToListAsync();
            if (examenes.Count != ids.Count)
                throw new InvalidOperationException("Algún examen ya fue asignado a otra compra. Vuelve a abrir la lista.");

            // Incluye vínculos de compras anuladas: esos exámenes quedaron libres y se reasignan.
            var anteriores = await db.ComprasExamenesExternos
                .Where(x => x.CodCompra == codCompra || ids.Contains(x.CodLinea)).ToListAsync();
            db.ComprasExamenesExternos.RemoveRange(anteriores);
            await db.SaveChangesAsync();

            var estimados = examenes
                .Select(x => Math.Round(x.Costo * x.Cantidad, 2, MidpointRounding.AwayFromZero)).ToList();
            var reales = Repartir(costoReal, estimados);
            for (var i = 0; i < examenes.Count; i++)
            {
                db.ComprasExamenesExternos.Add(new CompraExamenExterno
                {
                    CodLinea = examenes[i].CodLinea,
                    CodCompra = codCompra,
                    IdEmpresa = empresa,
                    CostoEstimado = estimados[i],
                    CostoReal = reales[i],
                    IdUsuario = idUsuario,
                    Fecha = DateTime.Now
                });
            }
            await db.SaveChangesAsync();
            await transaccion.CommitAsync();
        });
    }

    public async Task<Dictionary<int, ResumenExamenesCompra>> ResumirAsync(IReadOnlyCollection<int> compras)
    {
        if (compras.Count == 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync();
        var subtotales = await db.ComprasFacturas.AsNoTracking()
            .Where(x => compras.Contains(x.CodFactura) && db.ComprasExamenesExternos.Any(v => v.CodCompra == x.CodFactura))
            .ToDictionaryAsync(x => x.CodFactura, x => x.Subtotal ?? 0m);
        return await (
            from v in db.ComprasExamenesExternos.AsNoTracking()
            join d in db.Detallefacturas.AsNoTracking() on v.CodLinea equals d.Codlinea
            where compras.Contains(v.CodCompra)
            group new { d.Valortproducto, v.CostoEstimado, v.CostoReal } by v.CodCompra into g
            select new
            {
                g.Key,
                Cantidad = g.Count(),
                Vendido = g.Sum(x => x.Valortproducto),
                Estimado = g.Sum(x => x.CostoEstimado),
                Real = g.Sum(x => x.CostoReal)
            }).ToDictionaryAsync(x => x.Key, x => new ResumenExamenesCompra(
                x.Cantidad, x.Vendido, x.Estimado, x.Real, subtotales.GetValueOrDefault(x.Key)));
    }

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

    private static async Task<(ComprasFactura Compra, int Empresa)> ObtenerCompraAsync(AppDbContext db, int idUsuario, int codCompra)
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
        return (compra, empresa);
    }

    private static IQueryable<FilaExamen> ConsultarDisponibles(AppDbContext db, int empresa, int codCompra) =>
        from d in db.Detallefacturas.AsNoTracking()
        join f in db.Facturas.AsNoTracking() on d.Codfactura equals f.Codfactura
        join p in db.Productos.AsNoTracking() on d.Codproducto equals p.Codigo
        where f.Idempresa == empresa && f.Estado != false && d.Costo > 0 &&
              (p.Tipocompravena == "S" || p.Tipocompravena == "SERVICIO") &&
              // Libre, o de esta compra, o de una compra anulada.
              !db.ComprasExamenesExternos.Any(v => v.CodLinea == d.Codlinea && v.CodCompra != codCompra &&
                  db.ComprasFacturas.Any(c => c.CodFactura == v.CodCompra && c.Estado == true))
        select new FilaExamen
        {
            CodLinea = d.Codlinea,
            CodFactura = f.Codfactura,
            Fecha = f.Fchautorizacion,
            Serie = f.Serie,
            Numero = f.Numfactura,
            Examen = d.Descripproducto ?? p.Nombre,
            Cantidad = d.Cantproducto,
            Vendido = d.Valortproducto,
            Costo = d.Costo ?? 0m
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
        public string? Examen { get; init; }
        public decimal Cantidad { get; init; }
        public decimal Vendido { get; init; }
        public decimal Costo { get; init; }
    }
}
