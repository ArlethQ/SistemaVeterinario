using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public async Task<List<Dictionary<string, object?>>> RecetasMovilAsync(AlcanceMovil a, int nhcl)
    {
        var filas = await FilasMovilAsync($"""
            SELECT
                o.ordenAten_id AS idOrden,
                ISNULL(CONVERT(varchar(10), MAX(m.med_fecha), 23), ISNULL(CONVERT(varchar(10), o.ordenAten_fecha, 23), '')) AS fecha,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS medico,
                COUNT(*) AS cantidadMedicamentos
            FROM dbo.vt_medicinas m
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = m.med_id_orden AND o.ordenAten_nhcl = m.med_nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico AND u.idEmpresa = @IdEmpresa
            WHERE {OrdenMovilSql}
              AND ISNULL(NULLIF(RTRIM(CAST(m.med_tipo AS NVARCHAR(20))), ''), 'M') IN ('M', 'I')
              AND UPPER(ISNULL(CAST(m.med_estado AS NVARCHAR(20)), '')) NOT IN ('I', 'ANULADO', 'CANCELADO')
            GROUP BY o.ordenAten_id, o.ordenAten_fecha, u.user_nombre
            ORDER BY MAX(m.med_fecha) DESC, o.ordenAten_id DESC
            """, ParametrosMovil(a, nhcl));

        foreach (var f in filas)
        {
            int idOrden = Convert.ToInt32(f["idOrden"] ?? 0);
            var firmada = BuscarUltimoPdfFirmado(a.IdEmpresa, "Recetas", idOrden);
            f["firmada"] = firmada is not null;
            f["nombreArchivo"] = $"Receta_Orden_{idOrden}.pdf";
        }
        return filas;
    }

    public async Task<(byte[] Pdf, string NombreArchivo)?> ObtenerRecetaPdfAsync(AlcanceMovil a, int nhcl, int idOrden)
    {
        if (idOrden <= 0 || !await OrdenDocumentoMovilValidaAsync(a, nhcl, idOrden)) return null;

        var firmada = BuscarUltimoPdfFirmado(a.IdEmpresa, "Recetas", idOrden);
        if (firmada is not null && File.Exists(firmada))
        {
            return (await File.ReadAllBytesAsync(firmada), $"Receta_Orden_{idOrden}.pdf");
        }

        var paciente = await ObtenerPacienteHeaderMovilAsync(a, nhcl, idOrden);
        if (paciente is null) return null;

        var items = (await db.QueryAsync<RecetaMedicamentoItemDto>(
            """
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                CAST(ISNULL(m.med_idProdu, '') AS VARCHAR(50)) AS CodigoProd,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(CAST(m.med_otroMedicamento AS NVARCHAR(MAX)), '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    'Medicamento'
                ) AS Descripcionamento,
                ISNULL(m.med_cantidad, 1) AS Cantidad,
                ISNULL(m.med_cantidadLetras, '') AS CantidadLetras,
                ISNULL(CAST(m.med_indicaciones AS NVARCHAR(MAX)), '') AS Indicaciones,
                ISNULL(CAST(m.med_observaciones AS NVARCHAR(MAX)), '') AS Observaciones,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                ISNULL(CAST(m.med_tipo AS NVARCHAR(10)), 'M') AS Tipo
            FROM dbo.vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            WHERE m.med_id_orden = @IdOrden
              AND m.med_nhcl = @Nhcl
              AND ISNULL(NULLIF(LTRIM(RTRIM(CAST(m.med_tipo AS NVARCHAR(20)))), ''), 'M') IN ('M', 'I')
              AND UPPER(ISNULL(CAST(m.med_estado AS NVARCHAR(20)), '')) NOT IN ('I', 'ANULADO', 'CANCELADO')
            ORDER BY m.sec ASC;
            """,
            new { IdOrden = idOrden, Nhcl = nhcl })).ToList();

        if (items.Count == 0) return null;

        var diagnosticos = (await db.QueryAsync<DiagnosticoCie10Dto>(
            """
            SELECT d.sec AS Sec, d.dig_id_orden AS IdOrden, d.dig_nhcl AS Nhcl,
                   ISNULL(d.dig_codigoDiag, '') AS CodigoCie10,
                   ISNULL(dg.cie_diagnostico, '') AS Descripcion,
                   ISNULL(d.dig_tipo, 'P') AS Tipo
            FROM dbo.vt_diagnosticos d
            LEFT JOIN dbo.vt_cie10 dg ON dg.cie_codigo = d.dig_codigoDiag
            WHERE d.dig_id_orden = @IdOrden AND d.dig_nhcl = @Nhcl;
            """,
            new { IdOrden = idOrden, Nhcl = nhcl })).ToList();

        string indicacionesGen = await db.ExecuteScalarAsync<string?>(
            """
            SELECT TOP (1) ISNULL(CAST(indicag_detalle AS NVARCHAR(MAX)), '')
            FROM dbo.vt_IndicacionesGenerales
            WHERE indicag_id_orden = @IdOrden
            ORDER BY sec DESC;
            """,
            new { IdOrden = idOrden }) ?? string.Empty;

        var pdfBytes = await reportExport.GenerarRecetaMedicaPdfAsync(paciente, items, diagnosticos, indicacionesGen);
        return (pdfBytes, $"Receta_Orden_{idOrden}.pdf");
    }

    public async Task<object> AutorizacionesMovilAsync(AlcanceMovil a, int nhcl, bool firmaElectronica = false)
    {
        var tutor = await db.QueryFirstOrDefaultAsync<(string Nombre, string Cedula, string Correo)?>(
            """
            SELECT
                LTRIM(RTRIM(CONCAT(RTRIM(ISNULL(c.pa_nombres, '')), ' ', RTRIM(ISNULL(c.pa_apellidos, ''))))) AS Nombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Cedula,
                RTRIM(ISNULL(c.pa_email, '')) AS Correo
            FROM dbo.vt_clientes c
            WHERE c.pa_codigo = @PaCodigo AND c.idEmpresa = @IdEmpresa;
            """,
            new { a.PaCodigo, a.IdEmpresa });

        var consentimientos = (await db.QueryAsync<AutorizacionRow>(
            """
            SELECT
                CAST(a.autorizacion_id AS INT) AS Id,
                ISNULL(CAST(a.autorizacion_orden AS INT), 0) AS IdOrden,
                RTRIM(ISNULL(a.autorizacion_documento, 'Consentimiento informado')) AS Titulo,
                RTRIM(ISNULL(a.autorizacion_tipo, 'CONSENTIMIENTO')) AS Subtipo,
                ISNULL(CONVERT(varchar(10), a.autorizacion_fecha, 23), '') AS Fecha,
                ISNULL(CAST(a.autorizacion_detalle AS NVARCHAR(MAX)), '') AS DetalleHtml,
                ISNULL(CAST(a.autorizacion_archivo_url AS NVARCHAR(500)), '') AS ArchivoUrl,
                ISNULL(CAST(a.autorizacion_archivo_nombre AS NVARCHAR(260)), '') AS ArchivoNombre,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico
            FROM dbo.vt_autorizaciones a
            LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = a.autorizacion_orden AND o.ordenAten_nhcl = a.autorizacion_nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = a.autorizacion_iduser AND u.idEmpresa = @IdEmpresa
            WHERE a.autorizacion_nhcl = @Nhcl
              AND (o.idEmpresa = @IdEmpresa OR (o.idEmpresa IS NULL AND EXISTS(SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id=o.ordenAten_idlocalidad AND l.idEmpresa=@IdEmpresa)))
            ORDER BY a.autorizacion_fecha DESC, a.autorizacion_id DESC;
            """,
            new { Nhcl = nhcl, a.IdEmpresa })).ToList();

        var documentos = new List<Dictionary<string, object?>>();

        foreach (var c in consentimientos)
        {
            string? firmaDigital = BuscarUltimoPdfMedicoConsentimiento(a.IdEmpresa, c.IdOrden, c.Id) ?? BuscarUltimoPdfFirmado(a.IdEmpresa, "Consentimientos", c.IdOrden, c.Id);
            bool tieneArchivo = !string.IsNullOrWhiteSpace(c.ArchivoUrl);
            bool firmado = firmaDigital is not null || tieneArchivo;

            documentos.Add(new Dictionary<string, object?>
            {
                ["id"] = c.Id,
                ["idOrden"] = c.IdOrden,
                ["tipo"] = "consentimiento",
                ["titulo"] = c.Titulo,
                ["subtitulo"] = c.Medico,
                ["fecha"] = c.Fecha,
                ["firmado"] = firmado,
                ["estadoTexto"] = firmado ? "Firmado" : "Pendiente",
                ["metodoFirma"] = firmaDigital is not null ? "electronica" : (tieneArchivo ? "escaneado" : ""),
                ["archivoNombre"] = string.IsNullOrWhiteSpace(c.ArchivoNombre) ? $"Consentimiento_{c.Id}.pdf" : c.ArchivoNombre
            });
        }

        var altas = (await db.QueryAsync<(int Id, int IdOrden, string Fecha, string Medico)>(
            """
            SELECT
                CAST(fa.id AS INT) AS Id,
                CAST(fa.idOrden AS INT) AS IdOrden,
                ISNULL(CONVERT(varchar(10), fa.fecha_ing, 23), '') AS Fecha,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico
            FROM dbo.qvt_formulario_alta fa
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = fa.idOrden AND o.ordenAten_nhcl = fa.nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico AND u.idEmpresa=@IdEmpresa
            WHERE fa.nhcl = @Nhcl
              AND (o.idEmpresa = @IdEmpresa OR (o.idEmpresa IS NULL AND EXISTS(SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id=o.ordenAten_idlocalidad AND l.idEmpresa=@IdEmpresa)))
            ORDER BY fa.fecha_ing DESC, fa.id DESC;
            """,
            new { Nhcl = nhcl, a.IdEmpresa })).ToList();

        foreach (var al in altas.GroupBy(x => x.IdOrden).Select(g => g.First()))
        {
            string? firmaDigital = BuscarUltimoPdfFirmado(a.IdEmpresa, "Altas", al.IdOrden);
            bool firmado = firmaDigital is not null;
            documentos.Add(new Dictionary<string, object?>
            {
                ["id"] = al.IdOrden,
                ["idOrden"] = al.IdOrden,
                ["tipo"] = "alta",
                ["titulo"] = $"Plan de Alta · Orden #{al.IdOrden}",
                ["subtitulo"] = al.Medico,
                ["fecha"] = al.Fecha,
                ["firmado"] = firmado,
                ["estadoTexto"] = firmado ? "Firmado" : "Pendiente",
                ["metodoFirma"] = firmado ? "electronica" : "",
                ["archivoNombre"] = $"PlanAlta_Orden_{al.IdOrden}.pdf"
            });
        }

        var solicitudes = await SolicitudesMovilAsync(a, nhcl);
        foreach (var solicitud in solicitudes)
        {
            var doc = documentos.FirstOrDefault(d => Equals(d["tipo"], solicitud.Tipo) && Convert.ToInt32(d["id"]) == solicitud.IdDocumento);
            if (doc is null) continue;
            doc["flujoFirmaVersion"] = 2;
            doc["versionDocumento"] = solicitud.VersionDocumento.ToString();
            doc["requiereFirmaMedico"] = solicitud.RequiereFirmaMedico;
            // A physician signature is verified at publication when that mode requires it.
            doc["firmadoMedico"] = solicitud.RequiereFirmaMedico;
            doc["requiereFirmaTutor"] = solicitud.RequiereFirmaTutor;
            doc["estadoFirmaTutor"] = solicitud.EstadoFirmaTutor;
            doc["metodosFirmaPermitidos"] = solicitud.RequiereFirmaTutor ? (firmaElectronica ? new[] { "escaneado", "electronica" } : new[] { "escaneado" }) : Array.Empty<string>();
            doc["puedeFirmarElectronicamente"] = firmaElectronica && solicitud.RequiereFirmaTutor && solicitud.EstadoFirmaTutor is ("pendiente" or "rechazado");
            doc["firmaConCertificadoVersion"] = firmaElectronica ? 1 : 0;
            doc["metodoFirmaTutor"] = solicitud.MetodoFirmaTutor;
            doc["observacionRevision"] = solicitud.ObservacionRevision;
            doc["firmado"] = solicitud.RequiereFirmaMedico || solicitud.EstadoFirmaTutor=="firmado";
            doc["estadoTexto"] = solicitud.EstadoFirmaTutor switch { "pendiente" => "Pendiente de firma del tutor", "en_revision" => "En revisión", "rechazado" => "Rechazado", "firmado" => "Firmas completas", _ => "Informativo" };
        }

        return new
        {
            documentos,
            tutor = new
            {
                nombre = tutor?.Nombre ?? string.Empty,
                cedula = tutor?.Cedula ?? string.Empty,
                correo = tutor?.Correo ?? string.Empty,
                tieneFirmaElectronica = false
            }
        };
    }

    public async Task<(byte[] Bytes, string ContentType, string NombreArchivo)?> ObtenerAutorizacionArchivoAsync(
        AlcanceMovil a, int nhcl, string tipo, int id)
    {
        if (!TipoFirmaValido(tipo)) return null;
        bool esAlta = tipo == "alta";
        if (esAlta && !await OrdenDocumentoMovilValidaAsync(a, nhcl, id)) return null;

        if (esAlta)
        {
            string? firma = BuscarUltimoPdfFirmado(a.IdEmpresa, "Altas", id);
            if (firma is not null && File.Exists(firma))
                return (await File.ReadAllBytesAsync(firma), "application/pdf", $"PlanAlta_Orden_{id}_firmado.pdf");

            var pdfAlta = await GenerarAltaPdfMovilAsync(a, nhcl, id);
            return pdfAlta is null ? null : (pdfAlta, "application/pdf", $"PlanAlta_Orden_{id}.pdf");
        }

        var row = await ObtenerAutorizacionRowAsync(a, nhcl, id);
        if (row is null) return null;

        string? firmaCons = BuscarUltimoPdfMedicoConsentimiento(a.IdEmpresa, row.IdOrden, row.Id) ?? BuscarUltimoPdfFirmado(a.IdEmpresa, "Consentimientos", row.IdOrden, row.Id);
        if (firmaCons is not null && File.Exists(firmaCons))
            return (await File.ReadAllBytesAsync(firmaCons), "application/pdf", $"Consentimiento_{row.Id}_firmado.pdf");

        if (!string.IsNullOrWhiteSpace(row.ArchivoUrl))
        {
            var fisico = ResolverArchivoAutorizacion(row.ArchivoUrl);
            if (fisico is not null && File.Exists(fisico))
            {
                string ext = Path.GetExtension(fisico).ToLowerInvariant();
                string ct = ext switch
                {
                    ".png" => "image/png",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    _ => "application/pdf"
                };
                string nombre = string.IsNullOrWhiteSpace(row.ArchivoNombre) ? Path.GetFileName(fisico) : row.ArchivoNombre;
                return (await File.ReadAllBytesAsync(fisico), ct, nombre);
            }
        }

        var pdf = await GenerarConsentimientoPdfMovilAsync(a, nhcl, row);
        return (pdf, "application/pdf", $"Consentimiento_{row.Id}.pdf");
    }

    public async Task<object?> ObtenerAutorizacionPreviewAsync(AlcanceMovil a, int nhcl, string tipo, int id)
    {
        if (!TipoFirmaValido(tipo)) return null;
        bool esAlta = tipo == "alta";
        if (esAlta && !await OrdenDocumentoMovilValidaAsync(a, nhcl, id)) return null;
        if (esAlta)
        {
            var pdfAlta = await GenerarAltaPdfMovilAsync(a, nhcl, id);
            if (pdfAlta is null) return null;

            string? firma = BuscarUltimoPdfFirmado(a.IdEmpresa, "Altas", id);
            if (firma is not null && File.Exists(firma))
            {
                return new { paginas = Array.Empty<string>(), totalPaginas = 1, firmado = true, esImagen = false };
            }

            // Para Alta generamos vista previa estructurada en QuestPDF como imágenes PNG
            var docAlta = await CrearDocumentoPreviewAltaAsync(a, nhcl, id);
            if (docAlta is null) return null;
            var imgsAlta = RenderizarPaginasPngBase64(docAlta);
            return new { paginas = imgsAlta, totalPaginas = imgsAlta.Count, firmado = false, esImagen = false };
        }

        var row = await ObtenerAutorizacionRowAsync(a, nhcl, id);
        if (row is null) return null;

        string? firmaCons = BuscarUltimoPdfMedicoConsentimiento(a.IdEmpresa, row.IdOrden, row.Id) ?? BuscarUltimoPdfFirmado(a.IdEmpresa, "Consentimientos", row.IdOrden, row.Id);
        if (firmaCons is not null || !string.IsNullOrWhiteSpace(row.ArchivoUrl))
        {
            var archivo = await ObtenerAutorizacionArchivoAsync(a, nhcl, tipo, id);
            if (archivo is not null && archivo.Value.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                string b64 = $"data:{archivo.Value.ContentType};base64,{Convert.ToBase64String(archivo.Value.Bytes)}";
                return new { paginas = new[] { b64 }, totalPaginas = 1, firmado = true, esImagen = true };
            }
        }

        var doc = await CrearDocumentoConsentimientoAsync(a, nhcl, row);
        var imgs = RenderizarPaginasPngBase64(doc);
        return new
        {
            paginas = imgs,
            totalPaginas = imgs.Count,
            firmado = firmaCons is not null || !string.IsNullOrWhiteSpace(row.ArchivoUrl),
            esImagen = false
        };
    }

    private async Task<PacienteHeaderDto?> ObtenerPacienteHeaderMovilAsync(AlcanceMovil a, int nhcl, int idOrden)
    {
        return await db.QueryFirstOrDefaultAsync<PacienteHeaderDto>(
            """
            SELECT TOP (1)
                p.mas_nhcl AS Nhcl,
                @IdOrden AS OrdenAtencionId,
                RTRIM(ISNULL(p.mas_nombre, '')) AS PacienteNombre,
                LTRIM(RTRIM(CONCAT(RTRIM(ISNULL(c.pa_nombres, '')), ' ', RTRIM(ISNULL(c.pa_apellidos, ''))))) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_movil, '')) AS ClienteTelefono,
                RTRIM(ISNULL(c.pa_email, '')) AS ClienteEmail,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                CAST(c.pa_codigo AS INT) AS ClienteCodigo,
                RTRIM(ISNULL(p.mas_sexo, '')) AS Sexo,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS MedicoResponsable
            FROM dbo.vt_pacientes p
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r ON r.id_raza = p.mas_raza
            LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = p.mas_nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            WHERE p.mas_nhcl = @Nhcl AND p.mas_idcliente = @PaCodigo;
            """,
            new { Nhcl = nhcl, a.PaCodigo, IdOrden = idOrden });
    }

    private async Task<AutorizacionRow?> ObtenerAutorizacionRowAsync(AlcanceMovil a, int nhcl, int id)
    {
        return await db.QueryFirstOrDefaultAsync<AutorizacionRow>(
            """
            SELECT TOP (1)
                CAST(a.autorizacion_id AS INT) AS Id,
                ISNULL(CAST(a.autorizacion_orden AS INT), 0) AS IdOrden,
                RTRIM(ISNULL(a.autorizacion_documento, 'Consentimiento informado')) AS Titulo,
                RTRIM(ISNULL(a.autorizacion_tipo, 'CONSENTIMIENTO')) AS Subtipo,
                ISNULL(CONVERT(varchar(10), a.autorizacion_fecha, 23), '') AS Fecha,
                ISNULL(CAST(a.autorizacion_detalle AS NVARCHAR(MAX)), '') AS DetalleHtml,
                ISNULL(CAST(a.autorizacion_archivo_url AS NVARCHAR(500)), '') AS ArchivoUrl,
                ISNULL(CAST(a.autorizacion_archivo_nombre AS NVARCHAR(260)), '') AS ArchivoNombre,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico
            FROM dbo.vt_autorizaciones a
            LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = a.autorizacion_orden AND o.ordenAten_nhcl = a.autorizacion_nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = a.autorizacion_iduser AND u.idEmpresa = @IdEmpresa
            WHERE a.autorizacion_id = @Id
              AND a.autorizacion_nhcl = @Nhcl
              AND (o.idEmpresa = @IdEmpresa OR (o.idEmpresa IS NULL AND EXISTS(SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id=o.ordenAten_idlocalidad AND l.idEmpresa=@IdEmpresa)));
            """,
            new { Id = id, Nhcl = nhcl, a.IdEmpresa });
    }

    private async Task<byte[]?> GenerarAltaPdfMovilAsync(AlcanceMovil a, int nhcl, int idOrden)
    {
        var pac = await ObtenerPacienteHeaderMovilAsync(a, nhcl, idOrden);
        if (pac is null) return null;

        var alta = await db.QueryFirstOrDefaultAsync<FormularioAltaMedicaDto>(
            """
            SELECT TOP (1)
                id AS Id,
                idOrden AS IdOrden,
                nhcl AS Nhcl,
                ISNULL(fecha_ing, GETDATE()) AS FechaIngreso,
                ISNULL(CAST(diagnostico_definitivo AS NVARCHAR(MAX)), '') AS DiagnosticoDefinitivo,
                ISNULL(CAST(resumen_hospitalizacion AS NVARCHAR(MAX)), '') AS ResumenHospitalizacion,
                ISNULL(CAST(indicaciones_casa AS NVARCHAR(MAX)), '') AS IndicacionesCasa,
                ISNULL(CAST(medicacion_alta AS NVARCHAR(MAX)), '') AS MedicacionAlta,
                ISNULL(CAST(signos_alarma AS NVARCHAR(MAX)), '') AS SignosAlarma,
                ISNULL(CAST(proxima_cita AS NVARCHAR(200)), '') AS ProximaCita
            FROM dbo.qvt_formulario_alta
            WHERE idOrden = @IdOrden AND nhcl = @Nhcl
            ORDER BY id DESC;
            """,
            new { IdOrden = idOrden, Nhcl = nhcl });

        if (alta is null) return null;
        return await reportExport.GenerarAltaMedicaPdfAsync(pac, alta);
    }

    private async Task<IDocument?> CrearDocumentoPreviewAltaAsync(AlcanceMovil a, int nhcl, int idOrden)
    {
        var pac = await ObtenerPacienteHeaderMovilAsync(a, nhcl, idOrden);
        if (pac is null) return null;

        var alta = await db.QueryFirstOrDefaultAsync<(string Diag, string Resumen, string Indicaciones, string Medicacion, string Alarmas, string Proxima)?>(
            """
            SELECT TOP (1)
                ISNULL(CAST(diagnostico_definitivo AS NVARCHAR(MAX)), '') AS Diag,
                ISNULL(CAST(resumen_hospitalizacion AS NVARCHAR(MAX)), '') AS Resumen,
                ISNULL(CAST(indicaciones_casa AS NVARCHAR(MAX)), '') AS Indicaciones,
                ISNULL(CAST(medicacion_alta AS NVARCHAR(MAX)), '') AS Medicacion,
                ISNULL(CAST(signos_alarma AS NVARCHAR(MAX)), '') AS Alarmas,
                ISNULL(CAST(proxima_cita AS NVARCHAR(200)), '') AS Proxima
            FROM dbo.qvt_formulario_alta
            WHERE idOrden = @IdOrden AND nhcl = @Nhcl
            ORDER BY id DESC;
            """,
            new { IdOrden = idOrden, Nhcl = nhcl });

        if (alta is null) return null;

        string cuerpo = string.Join("\n\n", new[]
        {
            string.IsNullOrWhiteSpace(alta.Value.Diag) ? "" : $"Diagnóstico definitivo:\n{alta.Value.Diag}",
            string.IsNullOrWhiteSpace(alta.Value.Resumen) ? "" : $"Resumen de hospitalización:\n{alta.Value.Resumen}",
            string.IsNullOrWhiteSpace(alta.Value.Indicaciones) ? "" : $"Indicaciones para el hogar:\n{alta.Value.Indicaciones}",
            string.IsNullOrWhiteSpace(alta.Value.Medicacion) ? "" : $"Medicación al alta:\n{alta.Value.Medicacion}",
            string.IsNullOrWhiteSpace(alta.Value.Alarmas) ? "" : $"Signos de alarma:\n{alta.Value.Alarmas}",
            string.IsNullOrWhiteSpace(alta.Value.Proxima) ? "" : $"Próxima cita:\n{alta.Value.Proxima}"
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return ConstruirDocumentoQuestPdf(
            $"Plan de Alta Médica · Orden #{idOrden}",
            pac,
            DateTime.UtcNow.AddHours(-5).ToString("dd/MM/yyyy"),
            cuerpo);
    }

    private async Task<IDocument> CrearDocumentoConsentimientoAsync(AlcanceMovil a, int nhcl, AutorizacionRow row)
    {
        var pac = await ObtenerPacienteHeaderMovilAsync(a, nhcl, row.IdOrden);
        string texto = LimpiarHtml(row.DetalleHtml);
        if (string.IsNullOrWhiteSpace(texto))
        {
            texto = $"Yo, {pac?.ClienteNombre ?? "el responsable"} (C.I. {pac?.ClienteCedula ?? "S/N"}), autorizo al equipo veterinario a realizar el procedimiento '{row.Titulo}' para mi mascota {pac?.PacienteNombre ?? ""}.";
        }
        return ConstruirDocumentoQuestPdf(row.Titulo, pac, row.Fecha, texto);
    }

    private async Task<byte[]> GenerarConsentimientoPdfMovilAsync(AlcanceMovil a, int nhcl, AutorizacionRow row)
    {
        var doc = await CrearDocumentoConsentimientoAsync(a, nhcl, row);
        return doc.GeneratePdf();
    }

    private static IDocument ConstruirDocumentoQuestPdf(
        string titulo,
        PacienteHeaderDto? pac,
        string fecha,
        string contenido)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(x => x.FontSize(10.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("HOSPITAL VETERINARIO · e-ForVets").Bold().FontSize(12).FontColor("#0A2D6B");
                            c.Item().Text(titulo).Bold().FontSize(15).FontColor("#FF3B87");
                        });
                        row.ConstantItem(110).AlignRight().Text(fecha).FontSize(10).FontColor("#64748B");
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#E2E8F0");
                });

                page.Content().PaddingVertical(14).Column(col =>
                {
                    if (pac is not null)
                    {
                        col.Item().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(10).Column(info =>
                        {
                            info.Item().Text($"Paciente: {pac.PacienteNombre} ({pac.Especie} · {pac.Raza})").Bold().FontSize(10);
                            info.Item().Text($"Tutor responsable: {pac.ClienteNombre} · C.I.: {pac.ClienteCedula}").FontSize(10);
                        });
                        col.Item().Height(14);
                    }

                    foreach (var parrafo in contenido.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        col.Item().PaddingBottom(8).Text(parrafo.Trim()).LineHeight(1.4f);
                    }

                    col.Item().PaddingTop(32).Column(sig =>
                    {
                        sig.Item().Width(220).LineHorizontal(1).LineColor("#64748B");
                        sig.Item().PaddingTop(4).Text("Firma del tutor responsable").FontSize(9.5f).FontColor("#64748B");
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Documento generado por e-ForVets / e-ForPets · Página ").FontSize(8.5f).FontColor("#94A3B8");
                    x.CurrentPageNumber().FontSize(8.5f).FontColor("#94A3B8");
                    x.Span(" de ").FontSize(8.5f).FontColor("#94A3B8");
                    x.TotalPages().FontSize(8.5f).FontColor("#94A3B8");
                });
            });
        });
    }

    private static List<string> RenderizarPaginasPngBase64(IDocument doc)
    {
        var imgs = doc.GenerateImages(new ImageGenerationSettings
        {
            ImageFormat = ImageFormat.Png,
            RasterDpi = 130
        });
        return imgs.Select(b => $"data:image/png;base64,{Convert.ToBase64String(b)}").ToList();
    }

    private async Task<bool> OrdenDocumentoMovilValidaAsync(AlcanceMovil a, int nhcl, int idOrden) =>
        await db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM dbo.vt_ordenAtencion o WHERE o.ordenAten_id=@idOrden AND {OrdenMovilSql}", new { a.IdEmpresa, Nhcl=nhcl, idOrden }) == 1;

    private string? BuscarUltimoPdfMedicoConsentimiento(int empresa,int orden,int id)
    {
        var ruta=Path.Combine(directorioFirmaClinica.Ruta,empresa.ToString(),"Documentos",orden.ToString(),"Consentimiento",id.ToString());
        return Directory.Exists(ruta) ? Directory.EnumerateFiles(ruta,"*.pdf").OrderDescending(StringComparer.Ordinal).FirstOrDefault() : null;
    }

    private string? BuscarUltimoPdfFirmado(int idEmpresa, string carpeta, int idOrden, int documentoId = 0)
    {
        string ruta = documentoId > 0
            ? Path.Combine(directorioFirmaClinica.Ruta, idEmpresa.ToString(), carpeta, idOrden.ToString(), documentoId.ToString())
            : Path.Combine(directorioFirmaClinica.Ruta, idEmpresa.ToString(), carpeta, idOrden.ToString());
        if (!Directory.Exists(ruta)) return null;
        return Directory.EnumerateFiles(ruta, "*.pdf").OrderDescending(StringComparer.Ordinal).FirstOrDefault();
    }

    private string? ResolverArchivoAutorizacion(string url)
    {
        var raiz = AlmacenClinicoPrivado.Raiz(env);
        var (dir, nombre) = ArchivoComentarioHelper.ResolverRutaFisica(raiz, url);
        if (dir is not null && nombre is not null)
        {
            string path = Path.Combine(dir, nombre);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string LimpiarHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        string conSaltos = Regex.Replace(html, @"<\s*(br|p|div|li|tr|h[1-6])[^>]*>", "\n", RegexOptions.IgnoreCase);
        string sinTags = Regex.Replace(conSaltos, "<[^>]+>", " ");
        string decodificado = WebUtility.HtmlDecode(sinTags);
        return Regex.Replace(decodificado, @"[ \t]+", " ").Trim();
    }

    private static string SanitizarNombre(string texto) =>
        Regex.Replace(texto ?? "documento", @"[^a-zA-Z0-9_-]+", "_").Trim('_');

    private sealed class AutorizacionRow
    {
        public int Id { get; set; }
        public int IdOrden { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Subtipo { get; set; } = string.Empty;
        public string Fecha { get; set; } = string.Empty;
        public string DetalleHtml { get; set; } = string.Empty;
        public string ArchivoUrl { get; set; } = string.Empty;
        public string ArchivoNombre { get; set; } = string.Empty;
        public string Medico { get; set; } = string.Empty;
    }


    public async Task<object?> CarnetDigitalMovilAsync(AlcanceMovil a, int nhcl)
    {
        var fila = await db.QueryFirstOrDefaultAsync<dynamic>(
            """
            SELECT TOP (1)
                p.mas_nhcl AS Nhcl,
                ISNULL(p.mas_folioEmpresa, p.mas_nhcl) AS Folio,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Nombre,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                CASE RTRIM(ISNULL(p.mas_sexo, '')) WHEN 'H' THEN 'Hembra' WHEN 'M' THEN 'Macho' ELSE 'Indeterminado' END AS Sexo,
                RTRIM(ISNULL(k.color, '')) AS Color,
                RTRIM(ISNULL(p.mas_microchip, '')) AS Microchip,
                ISNULL(CONVERT(varchar(10), p.mas_fechanace, 23), '') AS FechaNacimiento,
                CAST(CASE WHEN RTRIM(ISNULL(p.mas_castrado, 'N')) = 'S' THEN 1 ELSE 0 END AS bit) AS Castrado,
                RTRIM(ISNULL(p.mas_tipo_sangre, '')) AS TipoSangre,
                CASE RTRIM(ISNULL(p.mas_colortriaje, 'green'))
                    WHEN 'red' THEN 'Agresivo'
                    WHEN 'yellow' THEN 'Defensivo'
                    WHEN 'nervous' THEN 'Tímido'
                    ELSE 'Sociable'
                END AS Temperamento,
                LTRIM(RTRIM(CONCAT(RTRIM(ISNULL(c.pa_nombres, '')), ' ', RTRIM(ISNULL(c.pa_apellidos, ''))))) AS TutorNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS TutorCedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS TutorTelefono,
                RTRIM(ISNULL(c.pa_email, '')) AS TutorCorreo,
                RTRIM(ISNULL(emp.nombre, 'Clínica veterinaria')) AS HospitalNombre,
                RTRIM(ISNULL(emp.ruc, '')) AS HospitalRuc
            FROM dbo.vt_pacientes p
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente AND c.idEmpresa = @IdEmpresa
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r ON r.id_raza = p.mas_raza
            LEFT JOIN dbo.vt_color k ON k.id = p.mas_color
            LEFT JOIN dbo.EMPRESA emp ON emp.idEmpresa = @IdEmpresa
            WHERE p.mas_nhcl = @Nhcl
              AND p.mas_idcliente = @PaCodigo
              AND (p.idEmpresa = @IdEmpresa OR (p.idEmpresa IS NULL AND @IdEmpresa = 1000001))
              AND p.mas_estado = 'A'
              AND ISNULL(p.fallecido, 0) = 0;
            """,
            new { Nhcl = nhcl, a.PaCodigo, a.IdEmpresa });

        if (fila is null) return null;

        var vacunas = await FilasMovilAsync($"""
            SELECT ISNULL(CONVERT(varchar(10), v.vacuna_fecha, 23), '') AS fecha
            {VacunasConsultaSql}
            WHERE {OrdenMovilSql} AND ISNULL(v.vacuna_estado, 'A') = 'A' AND NOT {TipoDesparasitacion}
            ORDER BY v.vacuna_fecha DESC, v.vacuna_id DESC
            """, ParametrosMovil(a, nhcl));
        var desparasitaciones = await DesparasitacionesAsync(a, nhcl);
        var recordatorios = await RecordatoriosMovilAsync(a, nhcl);

        string ultimaVacuna = vacunas.FirstOrDefault()?["fecha"]?.ToString() ?? string.Empty;
        string ultimaDesparasitacion = desparasitaciones.FirstOrDefault()?["fecha"]?.ToString() ?? string.Empty;

        string estadoVacunas = vacunas.Count == 0
            ? "Sin vacunas registradas"
            : (recordatorios.Count > 0 ? $"Al día · Próx: {recordatorios.First()["fecha"]}" : $"Al día ({ultimaVacuna})");

        string estadoDesparasitacion = desparasitaciones.Count == 0
            ? "Sin registros"
            : $"Registrada ({ultimaDesparasitacion})";

        long folio = Convert.ToInt64(fila.Folio ?? nhcl);
        string nombre = (string)(fila.Nombre ?? string.Empty);
        string especie = (string)(fila.Especie ?? string.Empty);
        string raza = (string)(fila.Raza ?? string.Empty);
        string microchip = (string)(fila.Microchip ?? string.Empty);
        string hospital = (string)(fila.HospitalNombre ?? string.Empty);
        string tutorNombre = (string)(fila.TutorNombre ?? string.Empty);
        string tutorTel = (string)(fila.TutorTelefono ?? string.Empty);

        string textoQr =
            $"e-ForPets Carné Digital\n" +
            $"Mascota: {nombre} ({especie} - {raza})\n" +
            $"NHCL/Folio: #{folio}\n" +
            $"Microchip: {(string.IsNullOrWhiteSpace(microchip) ? "Sin registro" : microchip)}\n" +
            $"Clínica: {hospital}\n" +
            $"Tutor: {tutorNombre} · Tel: {tutorTel}";

        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(textoQr, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(qrData);
        string qrBase64 = "data:image/png;base64," + Convert.ToBase64String(qrCode.GetGraphic(6));

        return new
        {
            nhcl,
            folio,
            nombre,
            especie,
            raza,
            sexo = (string)(fila.Sexo ?? string.Empty),
            color = (string)(fila.Color ?? string.Empty),
            microchip,
            fechaNacimiento = (string)(fila.FechaNacimiento ?? string.Empty),
            castrado = Convert.ToBoolean(fila.Castrado ?? false),
            tipoSangre = (string)(fila.TipoSangre ?? string.Empty),
            temperamento = (string)(fila.Temperamento ?? string.Empty),
            estadoVacunas,
            estadoDesparasitacion,
            totalVacunas = vacunas.Count,
            totalDesparasitaciones = desparasitaciones.Count,
            tutorNombre,
            tutorCedula = (string)(fila.TutorCedula ?? string.Empty),
            tutorTelefono = tutorTel,
            tutorCorreo = (string)(fila.TutorCorreo ?? string.Empty),
            hospitalNombre = hospital,
            hospitalRuc = (string)(fila.HospitalRuc ?? string.Empty),
            qrBase64
        };
    }
}
