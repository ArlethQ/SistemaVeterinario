using System.Globalization;
using System.Text;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

/// <summary>Una línea de producto de una compra activa (factura o liquidación de compra).</summary>
public sealed class CompraProductoLinea
{
    public int IdCompra { get; set; }
    public DateTime? Fecha { get; set; }
    public string Documento { get; set; } = string.Empty;
    public string TipoDocumento { get; set; } = string.Empty;
    public int IdSucursal { get; set; }
    public string Sucursal { get; set; } = string.Empty;
    public int IdProveedor { get; set; }
    public string Proveedor { get; set; } = string.Empty;
    public string RucProveedor { get; set; } = string.Empty;
    public string CodigoProveedor { get; set; } = string.Empty;
    /// <summary>Texto tal como vino en la factura del proveedor.</summary>
    public string Descripcion { get; set; } = string.Empty;
    /// <summary>Producto propio con el que se homologó la línea al ingresarla a inventario (0 si no se homologó).</summary>
    public int CodigoProducto { get; set; }
    public string NombreProducto { get; set; } = string.Empty;
    public bool Homologado => CodigoProducto > 0 && NombreProducto.Length > 0;
    /// <summary>Nombre con el que se muestra: el del producto homologado o, si no hay, el de la factura.</summary>
    public string NombreReporte => Homologado ? NombreProducto : Descripcion;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Descuento { get; set; }
    public decimal Subtotal { get; set; }

    /// <summary>Precio por unidad después del descuento de la línea.</summary>
    public decimal PrecioNeto => Cantidad > 0 ? Math.Round(Subtotal / Cantidad, 4) : PrecioUnitario;

    /// <summary>Clave para reconocer el mismo producto entre compras y proveedores.</summary>
    public string ClaveProducto { get; set; } = string.Empty;
}

public sealed class ProductoCompradoResumen
{
    public string Clave { get; init; } = string.Empty;
    public string Producto { get; init; } = string.Empty;
    public bool Homologado { get; init; }
    public List<CompraProductoLinea> Compras { get; init; } = [];
    public int VecesComprado => Compras.Select(c => c.IdCompra).Distinct().Count();
    public int Proveedores => Compras.Select(c => c.IdProveedor).Distinct().Count();
    public decimal CantidadTotal => Compras.Sum(c => c.Cantidad);
    public decimal TotalGastado => Compras.Sum(c => c.Subtotal);
    public CompraProductoLinea Ultima => Compras[0];
    public CompraProductoLinea Primera => Compras[^1];
    public decimal PrecioMinimo => Compras.Min(c => c.PrecioNeto);
    public decimal PrecioMaximo => Compras.Max(c => c.PrecioNeto);
    public decimal PrecioPromedio => CantidadTotal > 0 ? Math.Round(TotalGastado / CantidadTotal, 4) : Compras.Average(c => c.PrecioNeto);

    /// <summary>Variación del último precio frente al primero, en porcentaje.</summary>
    public decimal? Variacion => Compras.Count < 2 || Primera.PrecioNeto == 0 ? null
        : Math.Round((Ultima.PrecioNeto - Primera.PrecioNeto) / Primera.PrecioNeto * 100m, 1);
}

public sealed class ProveedorPrecioComparado
{
    public int IdProveedor { get; init; }
    public string Proveedor { get; init; } = string.Empty;
    public string Ruc { get; init; } = string.Empty;
    public int VecesComprado { get; init; }
    public decimal CantidadTotal { get; init; }
    public decimal UltimoPrecio { get; init; }
    public DateTime? UltimaFecha { get; init; }
    public decimal PrecioMinimo { get; init; }
    public decimal PrecioPromedio { get; init; }
    /// <summary>Diferencia del último precio frente al mejor último precio, en porcentaje.</summary>
    public decimal DiferenciaVsMejor { get; set; }
    public bool EsMejorPrecio { get; set; }
}

public sealed class ComparativaProducto
{
    public string Clave { get; init; } = string.Empty;
    public string Producto { get; init; } = string.Empty;
    public bool Homologado { get; init; }
    public List<ProveedorPrecioComparado> Proveedores { get; init; } = [];
    public ProveedorPrecioComparado Mejor => Proveedores[0];
    public ProveedorPrecioComparado Peor => Proveedores[^1];
    public decimal AhorroPorUnidad => Peor.UltimoPrecio - Mejor.UltimoPrecio;
    public decimal AhorroPorcentaje => Peor.UltimoPrecio == 0 ? 0 : Math.Round(AhorroPorUnidad / Peor.UltimoPrecio * 100m, 1);
}

public sealed record SucursalCompras(int Id, string Nombre);

/// <summary>
/// Reportes de compras a proveedores: historial de precios por producto y comparativa entre proveedores.
/// Solo lectura. Usa las cuentas de facturación de las sucursales a las que el usuario tiene acceso,
/// igual que la consulta de compras.
/// </summary>
public sealed class ReportesProveedoresService(ISqlDataService db, SessionStateService session)
{
    private const int MaxLineas = 20000;

    public async Task<List<SucursalCompras>> ObtenerSucursalesAsync()
    {
        var cuentas = await CuentasAsync();
        if (cuentas.Length == 0) return [];
        var ids = cuentas.Select(c => c - AlcanceFacturacionVeterinaria.BaseUsuario).Where(id => id > 0).ToArray();
        return (await db.QueryAsync<SucursalCompras>(
            "SELECT loc_id AS Id, RTRIM(ISNULL(loc_descripcion, '')) AS Nombre FROM dbo.vt_localidades WHERE loc_id IN @Ids ORDER BY loc_descripcion",
            new { Ids = ids })).ToList();
    }

    public async Task<List<CompraProductoLinea>> ObtenerLineasAsync(DateTime? desde, DateTime? hasta, int? idSucursal)
    {
        var cuentas = await CuentasAsync();
        if (idSucursal is > 0)
            cuentas = cuentas.Where(c => c == AlcanceFacturacionVeterinaria.BaseUsuario + idSucursal.Value).ToArray();
        if (cuentas.Length == 0) return [];

        var lineas = (await db.QueryAsync<CompraProductoLinea>($"""
            SELECT TOP ({MaxLineas})
                f.codFactura AS IdCompra,
                f.fchAutorizacion AS Fecha,
                CASE WHEN REPLACE(ISNULL(f.serie, ''), '-', '') LIKE '[0-9][0-9][0-9][0-9][0-9][0-9]'
                     THEN CONCAT(STUFF(REPLACE(f.serie, '-', ''), 4, 0, '-'), '-', RIGHT(REPLICATE('0', 9) + ISNULL(f.numFactura, ''), 9))
                     ELSE CONCAT(N'Registro interno #', f.codFactura) END AS Documento,
                CASE f.codDocumento WHEN '03' THEN N'Liquidación' ELSE N'Factura' END AS TipoDocumento,
                CASE WHEN f.usuario > @Base THEN f.usuario - @Base ELSE 0 END AS IdSucursal,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS Sucursal,
                ISNULL(f.codClientes, 0) AS IdProveedor,
                COALESCE(NULLIF(LTRIM(RTRIM(c.NOMBRERAZONSOCIAL)), ''), NULLIF(LTRIM(RTRIM(c.NOMBRECOMERCIAL)), ''),
                         NULLIF(LTRIM(RTRIM(CONCAT(c.NOMBRES, ' ', c.APELLIDOS))), ''), N'Proveedor sin nombre') AS Proveedor,
                LTRIM(RTRIM(ISNULL(c.NUMEROIDENTIFICACION, ''))) AS RucProveedor,
                LTRIM(RTRIM(ISNULL(d.codPrincipal, ''))) AS CodigoProveedor,
                LTRIM(RTRIM(ISNULL(d.descripProducto, ''))) AS Descripcion,
                CASE WHEN p.CODIGO IS NULL THEN 0 ELSE d.codProducto END AS CodigoProducto,
                LTRIM(RTRIM(ISNULL(p.NOMBRE, ''))) AS NombreProducto,
                CAST(ISNULL(d.cantProducto, 0) AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(d.precioProducto, 0) AS decimal(18,4)) AS PrecioUnitario,
                CAST(ISNULL(d.descuento, 0) AS decimal(18,4)) AS Descuento,
                CAST(ISNULL(d.valorTProducto, ISNULL(d.cantProducto, 0) * ISNULL(d.precioProducto, 0) - ISNULL(d.descuento, 0)) AS decimal(18,4)) AS Subtotal
            FROM dbo.COMPRASFACTURA f
            JOIN dbo.COMPRASDETALLEFAC d ON d.codFactura = f.codFactura
            LEFT JOIN dbo.CLIENTES c ON c.CODCLIENTE = f.codClientes
            LEFT JOIN dbo.PRODUCTO p ON d.codProducto > 0 AND p.CODIGO = d.codProducto
            LEFT JOIN dbo.vt_localidades l ON f.usuario > @Base AND l.loc_id = f.usuario - @Base
            WHERE f.usuario IN @Cuentas
              AND f.estado = 1
              AND f.codDocumento IN ('01', '03')
              AND NULLIF(LTRIM(RTRIM(d.descripProducto)), '') IS NOT NULL
              AND (@Desde IS NULL OR f.fchAutorizacion >= @Desde)
              AND (@Hasta IS NULL OR f.fchAutorizacion < @Hasta)
            ORDER BY f.fchAutorizacion DESC, f.codFactura DESC, d.codLinea
            """, new
        {
            Cuentas = cuentas,
            Base = AlcanceFacturacionVeterinaria.BaseUsuario,
            Desde = desde?.Date,
            Hasta = hasta?.Date.AddDays(1)
        })).ToList();

        // El mismo proveedor puede estar registrado una vez por sucursal: se une por su RUC.
        var idPorRuc = lineas.Where(l => l.RucProveedor.Length > 0)
            .GroupBy(l => l.RucProveedor)
            .ToDictionary(g => g.Key, g => g.Min(l => l.IdProveedor));
        foreach (var linea in lineas)
        {
            if (idPorRuc.TryGetValue(linea.RucProveedor, out var idUnico))
                linea.IdProveedor = idUnico;
        }

        // Una línea sin homologar toma el producto con el que ya se homologó ese mismo texto del mismo proveedor.
        var homologaciones = lineas.Where(l => l.Homologado)
            .GroupBy(l => (l.IdProveedor, Texto: NormalizarProducto(l.Descripcion)))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Fecha).ThenByDescending(l => l.IdCompra).First());
        foreach (var linea in lineas.Where(l => !l.Homologado))
        {
            if (homologaciones.TryGetValue((linea.IdProveedor, NormalizarProducto(linea.Descripcion)), out var h))
            {
                linea.CodigoProducto = h.CodigoProducto;
                linea.NombreProducto = h.NombreProducto;
            }
        }

        // El producto homologado manda: todas sus compras se agrupan con su nombre, sin importar cómo lo escribió cada proveedor.
        foreach (var linea in lineas)
            linea.ClaveProducto = linea.Homologado ? $"P:{linea.CodigoProducto}" : $"T:{NormalizarProducto(linea.Descripcion)}";
        return lineas;
    }

    /// <summary>Productos comprados, con cada compra ordenada de la más reciente a la más antigua.</summary>
    public static List<ProductoCompradoResumen> AgruparPorProducto(IEnumerable<CompraProductoLinea> lineas) =>
        lineas.GroupBy(l => l.ClaveProducto)
            .Select(g =>
            {
                var compras = g.OrderByDescending(l => l.Fecha).ThenByDescending(l => l.IdCompra).ToList();
                return new ProductoCompradoResumen { Clave = g.Key, Producto = compras[0].NombreReporte, Homologado = compras[0].Homologado, Compras = compras };
            })
            .OrderByDescending(p => p.Ultima.Fecha)
            .ThenBy(p => p.Producto)
            .ToList();

    /// <summary>Productos que se compraron a más de un proveedor, con los proveedores ordenados por su último precio.</summary>
    public static List<ComparativaProducto> CompararProveedores(IEnumerable<CompraProductoLinea> lineas, int minimoProveedores = 2)
    {
        var resultado = new List<ComparativaProducto>();
        foreach (var producto in lineas.GroupBy(l => l.ClaveProducto))
        {
            var proveedores = producto.GroupBy(l => l.IdProveedor)
                .Select(g =>
                {
                    var compras = g.OrderByDescending(l => l.Fecha).ThenByDescending(l => l.IdCompra).ToList();
                    var cantidad = compras.Sum(c => c.Cantidad);
                    return new ProveedorPrecioComparado
                    {
                        IdProveedor = g.Key,
                        Proveedor = compras[0].Proveedor,
                        Ruc = compras[0].RucProveedor,
                        VecesComprado = compras.Select(c => c.IdCompra).Distinct().Count(),
                        CantidadTotal = cantidad,
                        UltimoPrecio = compras[0].PrecioNeto,
                        UltimaFecha = compras[0].Fecha,
                        PrecioMinimo = compras.Min(c => c.PrecioNeto),
                        PrecioPromedio = cantidad > 0 ? Math.Round(compras.Sum(c => c.Subtotal) / cantidad, 4) : compras.Average(c => c.PrecioNeto)
                    };
                })
                .OrderBy(p => p.UltimoPrecio)
                .ThenByDescending(p => p.UltimaFecha)
                .ToList();

            if (proveedores.Count < minimoProveedores) continue;

            var mejor = proveedores[0].UltimoPrecio;
            foreach (var p in proveedores)
            {
                p.EsMejorPrecio = p.UltimoPrecio == mejor;
                p.DiferenciaVsMejor = mejor == 0 ? 0 : Math.Round((p.UltimoPrecio - mejor) / mejor * 100m, 1);
            }

            var reciente = producto.OrderByDescending(l => l.Fecha).First();
            resultado.Add(new ComparativaProducto { Clave = producto.Key, Producto = reciente.NombreReporte, Homologado = reciente.Homologado, Proveedores = proveedores });
        }

        return resultado.OrderByDescending(c => c.AhorroPorcentaje).ThenBy(c => c.Producto).ToList();
    }

    /// <summary>
    /// Para líneas sin homologar: el texto de la factura sin tildes, en mayúsculas y con los espacios
    /// y signos de puntuación unificados.
    /// </summary>
    public static string NormalizarProducto(string descripcion)
    {
        var sinTildes = new StringBuilder();
        foreach (var ch in (descripcion ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sinTildes.Append(char.IsLetterOrDigit(ch) || ch == '.' ? char.ToUpperInvariant(ch) : ' ');
        }
        return string.Join(' ', sinTildes.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task<int[]> CuentasAsync() =>
        session.IsAuthenticated && session.Localidad > 0
            ? await AlcanceFacturacionVeterinaria.ObtenerCuentasPermitidasAsync(db, session.IdUser, session.Localidad)
            : [];
}
