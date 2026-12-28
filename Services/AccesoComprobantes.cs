using HosvetKardex.Web.Data;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace HosvetKardex.Web.Services;

internal static class AccesoComprobantes
{
    private sealed record Propietario(int? Empresa, int? Usuario);
    private sealed record Documento(int? Empresa, int? Usuario, string? Serie, string? Numero, string? Ruc, string? Clave);

    internal static async Task<bool> PuedeConsultarAsync(string carpeta, string[] partes, PermisosNavegacion permisos,
        SessionStateService sesion, ISqlDataService sql, IDbContextFactory<AppDbContext> fabrica, CancellationToken ct)
    {
        var tipo = carpeta switch
        {
            "comprobantes" when partes.Length == 4 => partes[2].ToLowerInvariant(),
            "uploads" when partes.Length == 5 && partes[2].Equals("mermas", StringComparison.OrdinalIgnoreCase) => "mermas",
            "notas_de_credito" or "notas_de_debito" or "retenciones" when partes.Length == 3 => carpeta,
            _ => string.Empty
        };
        string[] rutas = tipo switch
        {
            "notas_de_credito" => ["/facturacion/nota-credito", "/facturacion/notas-credito-generadas", "/contabilidad/facturacion/nota-credito", "/contabilidad/facturacion/notas-credito-generadas"],
            "notas_de_debito" => ["/facturacion/nota-debito", "/facturacion/notas-debito-generadas", "/contabilidad/facturacion/nota-debito", "/contabilidad/facturacion/notas-debito-generadas"],
            "retenciones" or "generados" => ["/facturacion/retenciones-generadas", "/contabilidad/facturacion/retenciones-generadas", "/contabilidad/compras/importar-xml", "/compras/importar-xml"],
            "guias_remision" => ["/facturacion/guia-remision", "/facturacion/guias-remision-generadas", "/contabilidad/facturacion/guia-remision", "/contabilidad/facturacion/guias-remision-generadas"],
            "liquidaciones" => ["/contabilidad/compras/nueva-liquidacion", "/contabilidad/compras/liquidaciones-generadas", "/compras/nueva-liquidacion", "/compras/liquidaciones-generadas"],
            "mermas" => ["/contabilidad/inventarios", "/contabilidad/inventarios/mermas", "/contabilidad/inventarios/reportes"],
            _ => []
        };
        if (rutas.Length == 0 || !(rutas.Any(r => permisos.Permite(r) ||
                permisos.Permite("/e-contax" + r.Replace("/contabilidad/", "/", StringComparison.Ordinal))) ||
                tipo != "mermas" && (permisos.Permite("/contabilidad/reportes/documentos") || permisos.Permite("/reportes/documentos") || permisos.Permite("/e-contax/reportes/documentos"))))
            return false;

        var empresa = await sql.QueryFirstOrDefaultAsync<int?>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = sesion.IdUser });
        if (empresa is not > 0) return false;
        if (tipo == "mermas")
        {
            if (!int.TryParse(partes[3], out var empresaMermas) || empresaMermas != empresa) return false;
            var ruta = $"/uploads/mermas/{empresaMermas}/{partes[^1]}";
            await using var inventario = await fabrica.CreateDbContextAsync(ct);
            return await inventario.EContaxInventarioMovimientos.AnyAsync(x => x.IdEmpresa == empresa && x.EvidenciaRuta == ruta, ct);
        }

        var extension = Path.GetExtension(partes[^1]);
        if (!extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".xml", StringComparison.OrdinalIgnoreCase))
            return false;

        await using var db = await fabrica.CreateDbContextAsync(ct);
        var archivo = partes[^1];
        var nombre = Path.GetFileNameWithoutExtension(archivo);
        var propietario = tipo switch
        {
            "generados" => await BuscarRetencionXmlAsync(db, archivo, nombre, ct),
            "liquidaciones" => await BuscarLiquidacionAsync(db, SinSufijoImpresion(nombre), ct),
            _ => await BuscarComprobanteAsync(db, tipo, nombre, ct)
        };
        if (propietario is null || propietario.Empresa > 0 && propietario.Empresa != empresa) return false;
        if (propietario.Empresa == empresa) return true;
        if (propietario.Usuario is not > 0) return false;

        var empresas = await db.EContaxUsuariosContexto.Where(x => x.IdUsuario == propietario.Usuario && x.Estado && !x.Suspendido)
            .Select(x => x.IdEmpresa).Distinct().Take(2).ToArrayAsync(ct);
        return empresas.Length == 1 && empresas[0] == empresa;
    }

    private static async Task<Propietario?> BuscarRetencionXmlAsync(AppDbContext db, string archivo, string nombre, CancellationToken ct)
    {
        if (!Path.GetExtension(archivo).Equals(".xml", StringComparison.OrdinalIgnoreCase)) return null;
        var clave = nombre.StartsWith("RET_", StringComparison.OrdinalIgnoreCase) && EsNumero(nombre[4..], 49) ? nombre[4..] : null;
        var filas = await db.RetencionInfo.AsNoTracking().Where(x => x.NombreXml == archivo || (clave != null && x.Clave == clave))
            .Select(x => new Propietario(x.IdEmpresa, x.Usuario)).Take(2).ToListAsync(ct);
        return filas.Count == 1 ? filas[0] : null;
    }

    private static async Task<Propietario?> BuscarLiquidacionAsync(AppDbContext db, string nombre, CancellationToken ct)
    {
        if (!nombre.StartsWith("LIQ_", StringComparison.OrdinalIgnoreCase) || !EsNumero(nombre[4..], 49)) return null;
        var clave = nombre[4..];
        if (clave.Substring(8, 2) != "03") return null;
        var filas = await db.ComprasFacturas.AsNoTracking().Where(x => x.CodClave == clave)
            .Select(x => new Propietario(x.IdEmpresa, x.Usuario)).Take(2).ToListAsync(ct);
        return filas.Count == 1 ? filas[0] : null;
    }

    private static async Task<Propietario?> BuscarComprobanteAsync(AppDbContext db, string tipo, string nombre, CancellationToken ct)
    {
        var partes = SinSufijoImpresion(nombre).Split('_');
        var codigo = tipo switch { "notas_de_credito" => "04", "notas_de_debito" => "05", "guias_remision" => "06", _ => "07" };
        if (partes.Length != 3 || !EsNumero(partes[0], 13) || partes[1] != codigo ||
            partes[2].Length is not (9 or 15) || !partes[2].All(char.IsAsciiDigit) || (codigo == "06" && partes[2].Length != 15)) return null;

        var ruc = partes[0];
        var numero = partes[2];
        var secuencial = numero[^9..].TrimStart('0');
        if (secuencial.Length == 0) return null;

        var emisores = db.Emisores.AsNoTracking().Where(e => e.Ruc != null && e.Ruc.Trim() == ruc);
        IQueryable<Documento> consulta = tipo switch
        {
            "notas_de_credito" => from d in db.NotaCreditos.AsNoTracking()
                join e in emisores on d.CodEmisor equals (int?)e.Codigo
                where d.NumNotaCredito != null && d.NumNotaCredito.Trim().EndsWith(secuencial)
                select new Documento(d.IdEmpresa, d.Usuario, d.Serie, d.NumNotaCredito, ruc, d.CodClave),
            "notas_de_debito" => from d in db.NotaDebitos.AsNoTracking()
                join e in emisores on d.CodEmisor equals (int?)e.Codigo
                where d.NumNotaDebito != null && d.NumNotaDebito.Trim().EndsWith(secuencial)
                select new Documento(d.IdEmpresa, d.Usuario, d.Serie, d.NumNotaDebito, ruc, d.CodClave),
            "guias_remision" => from d in db.GuiasRemision.AsNoTracking()
                join e in emisores on d.CodEmisor equals (int?)e.Codigo
                where d.NumGuiaRemision != null && d.NumGuiaRemision.Trim().EndsWith(secuencial)
                select new Documento(d.IdEmpresa, d.IdUsuario, d.Serie, d.NumGuiaRemision, ruc, d.CodClave),
            _ => from d in db.RetencionInfo.AsNoTracking()
                join c in db.ComprasFacturas on d.IcCompra equals (int?)c.CodFactura into compras
                from c in compras.DefaultIfEmpty()
                join e in db.Emisores on (c == null ? (int?)null : c.CodEmisor) equals (int?)e.Codigo into registrados
                from e in registrados.DefaultIfEmpty()
                where (d.NumRetencion ?? string.Empty).Trim().EndsWith(secuencial) &&
                    (e != null && e.Ruc != null && e.Ruc.Trim() == ruc ||
                     (e == null || e.Ruc == null || e.Ruc.Trim() == "") && (d.Clave ?? string.Empty).Length == 49 && (d.Clave ?? string.Empty).Substring(10, 13) == ruc)
                select new Documento(d.IdEmpresa ?? (c == null ? null : c.IdEmpresa), d.Usuario ?? (c == null ? null : c.Usuario), d.Serie, d.NumRetencion, e == null ? null : e.Ruc, d.Clave)
        };

        var candidatos = await consulta.ToListAsync(ct);
        var coincidencias = candidatos.Where(d =>
        {
            var numeroRegistrado = (d.Numero ?? string.Empty).Trim().Replace("-", string.Empty).PadLeft(9, '0');
            var emisor = d.Ruc?.Trim();
            if (string.IsNullOrWhiteSpace(emisor) && d.Clave is { Length: 49 } clave) emisor = clave.Substring(10, 13);
            if (emisor != ruc) return false;
            return codigo == "06"
                ? (d.Serie ?? string.Empty).Trim().Replace("-", string.Empty).PadLeft(6, '0') + numeroRegistrado == numero
                : numeroRegistrado == numero;
        }).Take(2).ToList();
        return coincidencias.Count == 1 ? new Propietario(coincidencias[0].Empresa, coincidencias[0].Usuario) : null;
    }

    private static string SinSufijoImpresion(string nombre)
    {
        var separador = nombre.LastIndexOf('_');
        if (separador >= 0 && EsNumero(nombre[(separador + 1)..], 13))
            nombre = nombre[..separador];
        foreach (var sufijo in new[] { "_ticket_50mm", "_ticket_80mm" })
            if (nombre.EndsWith(sufijo, StringComparison.OrdinalIgnoreCase)) return nombre[..^sufijo.Length];
        return nombre;
    }

    private static bool EsNumero(string valor, int longitud) => valor.Length == longitud && valor.All(char.IsAsciiDigit);
}
