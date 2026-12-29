namespace HosvetKardex.Web.Services;

/// <summary>
/// El stock_actual incluye las unidades de lotes ya vencidos, que no se pueden aplicar, reservar ni vender.
/// Los productos sin lotes no tienen nada que restar y siguen funcionando igual.
/// </summary>
internal static class LotesVencidos
{
    /// <summary>
    /// Unidades en lotes vencidos (fecha de Ecuador) de la existencia (ECONTAX_INVENTARIO_EXISTENCIA) con alias "e".
    /// </summary>
    internal const string DeExistencia =
        "ISNULL((SELECT SUM(lv.cantidad_disponible) FROM dbo.ECONTAX_INVENTARIO_LOTE lv" +
        " WHERE lv.codigo_producto = e.codigo_producto AND lv.id_empresa = e.id_empresa AND lv.id_sucursal = e.id_sucursal" +
        " AND lv.cantidad_disponible > 0" +
        " AND lv.fecha_vencimiento < CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE)), 0)";
}
