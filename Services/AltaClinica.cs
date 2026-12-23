namespace HosvetKardex.Web.Services;

/// <summary>
/// Regla de facturación: una orden hospitalizada o de cirugía solo se factura después de "Dar de Alta".
/// Los fragmentos SQL suponen que la orden (vt_ordenAtencion) tiene el alias "o".
/// </summary>
internal static class AltaClinica
{
    internal const string BitacoraAlta = "Alta médica registrada Orden #";
    internal const string BitacoraDefuncion = "Defunción y alta registrada Orden #";

    /// <summary>
    /// La orden pasó por hospitalización o cirugía. Que el médico solo sugiera una cirugía, sin programarla, no cuenta.
    /// </summary>
    internal const string RequiereAlta = """
        (
            EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ia WHERE ia.idOrden = o.ordenAten_id
                    AND (ISNULL(ia.reqHospitalizacionOverride, 1) = 1 OR ia.reqCirugiaOverride = 1))
            OR (NOT EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ia WHERE ia.idOrden = o.ordenAten_id)
                AND (SELECT TOP (1) CAST(ISNULL(fa.med_requiereHospitalizacion, 0) AS int) FROM dbo.vt_fichamedica fa
                     WHERE fa.med_orden = o.ordenAten_id ORDER BY fa.sec DESC) = 1)
            OR (NOT EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ia WHERE ia.idOrden = o.ordenAten_id AND ia.reqCirugiaOverride IS NOT NULL)
                AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                     OR ISNULL(o.ordenAten_Despacho, 0) = 4
                     OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                     OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias qa WHERE qa.id_orden = o.ordenAten_id AND qa.estado = 'A')))
        )
        """;

    /// <summary>
    /// "Dar de Alta" cierra la orden, guarda el formulario y desactiva el ingreso. Cerrar solo la ficha
    /// de 24 horas o guardar solo el plan de alta no es un alta.
    /// </summary>
    internal const string TieneAlta = """
        (
            ISNULL(o.cierrehospi, 'N') = 'S'
            AND EXISTS (SELECT 1 FROM dbo.qvt_formulario_alta al WHERE al.idOrden = o.ordenAten_id)
            AND NOT EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ia WHERE ia.idOrden = o.ordenAten_id AND ia.estado = 'A')
        )
        """;

    internal const string PendienteDeAlta = "(" + RequiereAlta + " AND NOT " + TieneAlta + ")";
}
