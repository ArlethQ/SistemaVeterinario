using ClosedXML.Excel;
using HosvetKardex.Web.Models;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HosvetKardex.Web.Services;

public sealed class FichaMedicaPdfExtras
{
    public string? Sucursal { get; set; }
    public List<AntecedenteClinicoDto>? Antecedentes { get; set; }
    public List<VacunaPacienteDto>? Vacunas { get; set; }
    public List<OrdenLaboratorioItemDto>? OrdenesLab { get; set; }
    public List<OrdenImagenItemDto>? OrdenesImagen { get; set; }
    public List<FisioterapiaOrdenDto>? OrdenesFisio { get; set; }
    public List<ProcedimientoTriajeDto>? ProcedimientosTriaje { get; set; }
}

public interface IReportExportService
{
    byte[] GenerarBitacoraExcel(IReadOnlyList<string[]> filas);
    Task<byte[]> GenerarBitacoraPdfAsync(IReadOnlyList<string[]> filas, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarKardexPdfAsync(PacienteHeaderDto paciente, List<KardexSabanaItemDto> sabana, List<ProductoUtilizadoDto> detalleRegistros);
    Task<byte[]> GenerarKardexExcel(PacienteHeaderDto paciente, List<KardexSabanaItemDto> sabana, List<ProductoUtilizadoDto> detalleRegistros);
    Task<byte[]> GenerarSignosVitalesPdfAsync(PacienteHeaderDto paciente, FormularioSignosEnfermeriaDto form);
    Task<byte[]> GenerarSignosVitalesExcel(PacienteHeaderDto paciente, FormularioSignosEnfermeriaDto form);
    Task<byte[]> GenerarFichaHospitalizacionPdfAsync(PacienteHeaderDto paciente, FichaHospitalizacionSheetDto sheet, List<ViaAdministracionDto> vias, List<RitmoHorarioDto> ritmos);
    Task<byte[]> GenerarFichaHospitalizacionExcel(PacienteHeaderDto paciente, FichaHospitalizacionSheetDto sheet, List<ViaAdministracionDto> vias, List<RitmoHorarioDto> ritmos);
    Task<byte[]> GenerarMonitoreoHospitalarioPdfAsync(PacienteHeaderDto paciente, MonitoreoHospitalarioSheetDto sheet);
    Task<byte[]> GenerarMonitoreoHospitalarioExcel(PacienteHeaderDto paciente, MonitoreoHospitalarioSheetDto sheet);
    Task<byte[]> GenerarPreAnestesiaPdfAsync(PacienteHeaderDto paciente, PreAnestesiaDto pre, List<ProductoQuirofanoDto> premedicacion);
    Task<byte[]> GenerarHojaAnestesiaPdfAsync(PacienteHeaderDto paciente, HojaAnestesiaCompletaDto hoja);
    Task<byte[]> GenerarHojaAnestesiaExcel(PacienteHeaderDto paciente, HojaAnestesiaCompletaDto hoja);
    Task<byte[]> GenerarProtocoloQuirurgicoPdfAsync(PacienteHeaderDto paciente, ProtocoloQuirurgicoCompletoDto prot);
    Task<byte[]> GenerarRecuperacionPdfAsync(PacienteHeaderDto paciente, List<RecuperacionSignoVitalDto> signos, PostOperatorioChecklistDto post, List<LiquidoRecuperacionDto> ing, List<LiquidoRecuperacionDto> egr, List<ObservacionRecuperacionDto> obs);
    Task<byte[]> GenerarFichaMedicaPdfAsync(PacienteHeaderDto paciente, FichaMedicaCompletaDto ficha, List<DiagnosticoCie10Dto> diagnosticos, List<RecetaMedicamentoItemDto> receta, FichaMedicaPdfExtras? extras = null);
    Task<byte[]> GenerarRecetaMedicaPdfAsync(PacienteHeaderDto paciente, List<RecetaMedicamentoItemDto> items, List<DiagnosticoCie10Dto> diagnosticos, string indicacionesGenerales, string? identificador = null, DateTime? fechaEmision = null, ReferenciaRecetaMovil? referenciaMovil = null);
    Task<byte[]> GenerarEvolucionesPdfAsync(PacienteHeaderDto paciente, List<EvolucionMedicaDto> evoluciones);
    Task<byte[]> GenerarAltaMedicaPdfAsync(PacienteHeaderDto paciente, FormularioAltaMedicaDto alta);
    Task<byte[]> GenerarOrdenLaboratorioPdfAsync(PacienteHeaderDto paciente, List<OrdenLaboratorioItemDto> ordenes, List<DiagnosticoCie10Dto> diagnosticos);
    Task<byte[]> GenerarOrdenImagenPdfAsync(PacienteHeaderDto paciente, List<OrdenImagenItemDto> ordenes, List<DiagnosticoCie10Dto> diagnosticos);
    Task<byte[]> GenerarOrdenFisioterapiaPdfAsync(PacienteHeaderDto paciente, List<FisioterapiaOrdenDto> ordenes, List<DiagnosticoCie10Dto> diagnosticos);
    Task<byte[]> GenerarOrdenCirugiaPdfAsync(PacienteHeaderDto paciente, List<OrdenCirugiaItemDto> ordenes, List<DiagnosticoCie10Dto> diagnosticos);
    Task<byte[]> GenerarInformeDiagnosticoPdfAsync(PacienteHeaderDto paciente, InformeDiagnosticoDto informe);
    Task<byte[]> GenerarBandejaLaboratorioExcel(List<BandejaTrabajoDiagnosticoDto> bandeja, DateTime desde, DateTime hasta, int? idOrden = null);
    Task<byte[]> GenerarProformaConsolidadaPdfAsync(OrdenProformaResumenDto proforma);
    Task<byte[]> GenerarProformaConsolidadaExcel(OrdenProformaResumenDto proforma);
    Task<byte[]> GenerarAgendaCitasPdfAsync(List<CitaMedicaDto> citas, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarPartesOperatoriosPdfAsync(List<ParteOperatorioResumenDto> partes, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarOrdenesAtencionPdfAsync(List<OrdenAtencionResumenDto> ordenes, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarOrdenesAtencionExcel(List<OrdenAtencionResumenDto> ordenes, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarReporteAtencionesPdfAsync(List<ReporteAtencionDto> atenciones, DateTime desde, DateTime hasta, bool condensado);
    Task<byte[]> GenerarReporteAtencionesExcel(List<ReporteAtencionDto> atenciones, DateTime desde, DateTime hasta, bool condensado);
    Task<byte[]> GenerarReporteDiagnosticosPdfAsync(List<ReporteDiagnosticoDto> diagnosticos, DateTime desde, DateTime hasta, bool condensado);
    Task<byte[]> GenerarReporteDiagnosticosExcel(List<ReporteDiagnosticoDto> diagnosticos, DateTime desde, DateTime hasta, bool condensado);
    Task<byte[]> GenerarRecordatoriosSeguimientoPdfAsync(List<RecordatorioVacunaDto> recordatorios, DateTime desde, DateTime hasta, bool porRevision);
    Task<byte[]> GenerarRecordatoriosSeguimientoExcel(List<RecordatorioVacunaDto> recordatorios, DateTime desde, DateTime hasta, bool porRevision);
    Task<byte[]> GenerarAlertasSeguimientoPdfAsync(List<AlertaClinicaDto> alertas, DateTime desde, DateTime hasta, string estado);
    Task<byte[]> GenerarAlertasSeguimientoExcel(List<AlertaClinicaDto> alertas, DateTime desde, DateTime hasta, string estado);
    Task<byte[]> GenerarFallecidosPdfAsync(List<PacienteFallecidoDto> fallecidos, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarFallecidosExcel(List<PacienteFallecidoDto> fallecidos, DateTime desde, DateTime hasta);
    Task<byte[]> GenerarIStatPdfAsync(PacienteHeaderDto paciente, IStatDto istat, string? nombreMedico = null);
    Task<byte[]> GenerarFichasMedicasLotePdfAsync(PacienteHeaderDto paciente, List<FichaLoteItemDto> lote);
    Task<byte[]> GenerarEpicrisisPdfAsync(EpicrisisResumenCompletoDto data);
    byte[] GenerarCodigoQrPng(string texto);
    Task<byte[]> GenerarReporteTiemposResumenPdfAsync(ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto, string? profesionalTexto = null);
    Task<byte[]> GenerarReporteTiemposSeccionPdfAsync(ResumenEtapaDto seccion, IReadOnlyList<(OrdenTiempoInternoDto Orden, DateTime? Inicio, DateTime? Fin, TimeSpan Duracion, bool EnCurso, string Responsable)> filas, DateTime desde, DateTime hasta, string sucursalTexto);
    Task<byte[]> GenerarReporteTiemposProfesionalPdfAsync(ResumenProfesionalDto profesional, IReadOnlyList<OrdenTiempoInternoDto> ordenes, DateTime desde, DateTime hasta, string sucursalTexto);
    Task<byte[]> GenerarReporteRendimientoGlobalPdfAsync(ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto, bool excluirAtipicas);
    Task<byte[]> GenerarReporteRendimientoProfesionalPdfAsync(RendimientoProfesionalExtensoDto profesional, ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto);
    Task<byte[]> GenerarReporteTiemposOrdenPdfAsync(OrdenTiempoInternoDto orden);
}

public class ReportExportService : IReportExportService
{
    private readonly IdentidadDocumentosService _identidad;
    private readonly FoliosEmpresaService _folios;
    private static readonly string[] EncabezadosBitacora = ["Fecha y hora", "Usuario", "Sucursal", "Actividad", "Detalle", "IP", "Equipo"];

    public ReportExportService(IdentidadDocumentosService identidad, FoliosEmpresaService folios)
    {
        _identidad = identidad;
        _folios = folios;
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    private async Task<Func<string, int?, string>> ResolverFoliosAsync(IEnumerable<(string Entidad, int? Id)> solicitudes)
    {
        var claves = solicitudes.Distinct().ToArray();
        var valores = await Task.WhenAll(claves.Select(x => _folios.ObtenerAsync(x.Entidad, x.Id)));
        var mapa = claves.Select((clave, i) => (clave, valor: valores[i])).ToDictionary(x => x.clave, x => x.valor);
        return (entidad, id) => mapa.TryGetValue((entidad, id), out var folio) && folio.HasValue ? folio.Value.ToString() : "—";
    }

    public byte[] GenerarBitacoraExcel(IReadOnlyList<string[]> filas)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add("Bitácora");
        for (int columna = 0; columna < EncabezadosBitacora.Length; columna++)
            hoja.Cell(1, columna + 1).Value = EncabezadosBitacora[columna];

        hoja.Cell(2, 1).InsertData(filas);
        var cabecera = hoja.Range(1, 1, 1, EncabezadosBitacora.Length);
        cabecera.Style.Font.Bold = true;
        cabecera.Style.Fill.BackgroundColor = XLColor.LightBlue;
        hoja.Range(1, 1, filas.Count + 1, EncabezadosBitacora.Length).SetAutoFilter();
        hoja.SheetView.FreezeRows(1);
        int[] anchos = [23, 26, 26, 22, 75, 28, 24];
        for (int columna = 0; columna < anchos.Length; columna++)
            hoja.Column(columna + 1).Width = anchos[columna];
        hoja.Column(5).Style.Alignment.WrapText = true;
        using var stream = new MemoryStream();
        libro.SaveAs(stream);
        return stream.ToArray();
    }

    public async Task<byte[]> GenerarBitacoraPdfAsync(IReadOnlyList<string[]> filas, DateTime desde, DateTime hasta)
    {
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(documento => documento.Page(pagina =>
        {
            pagina.Size(PageSizes.A4.Landscape());
            pagina.Margin(24);
            pagina.DefaultTextStyle(estilo => estilo.FontSize(9));
            pagina.Header().PaddingBottom(12).Column(contenido =>
            {
                AgregarIdentidad(contenido, identidad);
                contenido.Item().Text("Bitácora de auditoría").FontSize(18).Bold().FontColor(Colors.Blue.Darken4);
                contenido.Item().Text($"{desde:dd/MM/yyyy} – {hasta:dd/MM/yyyy} | {filas.Count:N0} registros");
            });
            pagina.Content().Table(tabla =>
            {
                tabla.ColumnsDefinition(columnas =>
                {
                    foreach (var ancho in new[] { 1.20f, 1.15f, 1.15f, 1.05f, 3.20f, 1.10f, 1.10f })
                        columnas.RelativeColumn(ancho);
                });
                tabla.Header(encabezado =>
                {
                    foreach (var columna in EncabezadosBitacora)
                        encabezado.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(columna).Bold();
                });
                foreach (var fila in filas)
                    foreach (var valor in fila)
                        tabla.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(valor);
            });
            pagina.Footer().AlignRight().Text(texto =>
            {
                texto.Span("Página ");
                texto.CurrentPageNumber();
                texto.Span(" de ");
                texto.TotalPages();
            });
        })).GeneratePdf();
    }

    internal static void AgregarIdentidad(ColumnDescriptor columna, IdentidadDocumento identidad, bool mostrarLogo = true)
    {
        if (string.IsNullOrWhiteSpace(identidad.Nombre) && (!mostrarLogo || identidad.Logo is null))
            return;

        columna.Item().PaddingBottom(5).Row(fila =>
        {
            if (mostrarLogo && identidad.Logo is { } logo)
                fila.ConstantItem(64).PaddingRight(8).Height(30).Image(logo).FitArea();

            fila.RelativeItem().AlignMiddle().Text(identidad.Nombre).Bold().FontSize(11).FontColor(Colors.Blue.Darken3);
        });
    }

    public byte[] GenerarCodigoQrPng(string texto)
    {
        using var qrGenerator = new QRCodeGenerator();
        using var qrData = qrGenerator.CreateQrCode(texto, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrData);
        return qrCode.GetGraphic(8);
    }

    public async Task<byte[]> GenerarOrdenesAtencionPdfAsync(List<OrdenAtencionResumenDto> ordenes, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(ordenes.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.IdOrden), ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape()); page.Margin(24); page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text($"Órdenes de atención · {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}").Bold().FontSize(15);
            });
            page.Content().PaddingTop(10).Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(55); c.ConstantColumn(60); c.RelativeColumn(1.4f); c.RelativeColumn(1.4f); c.RelativeColumn(1.3f); c.RelativeColumn(1.3f); c.RelativeColumn(1); });
                t.Header(h => { foreach (var x in new[] { "Orden", "Fecha", "Paciente", "Propietario", "Médico", "Especialidad", "Etapa" }) h.Cell().Background(Colors.Grey.Lighten2).Padding(4).Text(x).Bold(); });
                foreach (var o in ordenes) foreach (var x in new[] { Numero("ORDEN", o.IdOrden).ToString(), o.Fecha.ToString("dd/MM/yyyy"), $"{o.Mascota} ({Numero("NHCL", o.Nhcl)})", o.Propietario, o.Medico, o.Especialidad, o.Etapa }) t.Cell().BorderBottom(.5f).Padding(3).Text(x ?? "");
            });
            page.Footer().AlignCenter().Text(x => { x.Span("Generado "); x.Span(DateTime.Now.ToString("dd/MM/yyyy HH:mm")); });
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarOrdenesAtencionExcel(List<OrdenAtencionResumenDto> ordenes, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(ordenes.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.IdOrden), ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Órdenes");
        string[] headers = ["Orden", "Fecha", "Hora", "NHCL", "Paciente", "Propietario", "Médico", "Especialidad", "Etapa", "Estado", "Despacho"];
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true; ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.LightBlue;
        int row = 2; foreach (var o in ordenes) { object[] values = [Numero("ORDEN", o.IdOrden), o.Fecha, o.Hora, Numero("NHCL", o.Nhcl), o.Mascota, o.Propietario, o.Medico, o.Especialidad, o.Etapa, o.Estado, o.DespachoDescripcion]; for (int i = 0; i < values.Length; i++) ws.Cell(row, i + 1).Value = XLCellValue.FromObject(values[i]); row++; }
        ws.Column(2).Style.DateFormat.Format = "dd/mm/yyyy"; ws.Columns().AdjustToContents(); ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter();
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    public async Task<byte[]> GenerarReporteAtencionesPdfAsync(
        List<ReporteAtencionDto> atenciones, DateTime desde, DateTime hasta, bool condensado)
    {
        var Numero = await ResolverFoliosAsync(atenciones.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        var resumen = atenciones
            .GroupBy(x => new { x.IdMedico, x.Medico, x.IdEspecialidad, x.Especialidad, x.IdLocalidad, x.Localidad })
            .Select(g => new
            {
                g.Key.Medico,
                g.Key.Especialidad,
                g.Key.Localidad,
                Total = g.Select(x => x.Orden).Distinct().Count()
            })
            .OrderBy(x => x.Medico).ThenBy(x => x.Especialidad).ThenBy(x => x.Localidad)
            .ToList();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(condensado ? 9 : 7.5f));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text(condensado ? "REPORTE CONDENSADO DE ATENCIONES" : "LISTA DETALLADA DE ATENCIONES POR MÉDICO")
                    .Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · {atenciones.Select(x => x.Orden).Distinct().Count()} atención(es)")
                    .FontColor(Colors.Grey.Darken2);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                if (condensado)
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(1.6f); c.RelativeColumn(1.6f); c.ConstantColumn(70); });
                    table.Header(h => { foreach (var texto in new[] { "Médico", "Especialidad", "Localidad", "Atenciones" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(texto).Bold(); });
                    foreach (var item in resumen)
                    {
                        foreach (var valor in new[] { item.Medico, item.Especialidad, item.Localidad, item.Total.ToString() })
                            table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(valor);
                    }
                }
                else
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(55); c.ConstantColumn(70); c.RelativeColumn(1.3f); c.RelativeColumn(1.5f); c.RelativeColumn(1.4f); c.RelativeColumn(1.5f); c.RelativeColumn(1.1f); });
                    table.Header(h => { foreach (var texto in new[] { "Fecha", "Orden/NHCL", "Paciente", "Propietario", "Médico", "Diagnóstico", "Sede / Especialidad" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(4).Text(texto).Bold(); });
                    foreach (var item in atenciones)
                    {
                        var diagnostico = item.CodigoDiagnostico == "0" ? item.OtrosDiagnostico : $"{item.CodigoDiagnostico} · {item.Diagnostico}";
                        foreach (var valor in new[]
                        {
                            item.Fecha.ToString("dd/MM/yyyy"), $"{Numero("ORDEN", item.Orden)} / {Numero("NHCL", item.Nhcl)}", item.Paciente,
                            item.Cliente, item.Medico, diagnostico, $"{item.Localidad}\n{item.Especialidad}"
                        }) table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor ?? string.Empty);
                    }
                }
            });
            page.Footer().AlignCenter().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}");
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteAtencionesExcel(
        List<ReporteAtencionDto> atenciones, DateTime desde, DateTime hasta, bool condensado)
    {
        var Numero = await ResolverFoliosAsync(atenciones.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(condensado ? "Atenciones condensadas" : "Atenciones");
        if (condensado)
        {
            string[] headers = ["Médico", "Especialidad", "Localidad", "Total atenciones"];
            for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
            var grupos = atenciones
                .GroupBy(x => new { x.IdMedico, x.Medico, x.IdEspecialidad, x.Especialidad, x.IdLocalidad, x.Localidad })
                .Select(g => new { g.Key.Medico, g.Key.Especialidad, g.Key.Localidad, Total = g.Select(x => x.Orden).Distinct().Count() })
                .OrderBy(x => x.Medico).ThenBy(x => x.Especialidad).ThenBy(x => x.Localidad);
            var fila = 2;
            foreach (var g in grupos)
            {
                ws.Cell(fila, 1).Value = g.Medico; ws.Cell(fila, 2).Value = g.Especialidad;
                ws.Cell(fila, 3).Value = g.Localidad; ws.Cell(fila, 4).Value = g.Total; fila++;
            }
        }
        else
        {
            string[] headers = ["Fecha", "Orden", "NHCL", "Paciente", "Propietario", "Dirección", "Médico", "Especialidad", "Código diagnóstico", "Diagnóstico", "Localidad", "Registrado por"];
            for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
            var fila = 2;
            foreach (var x in atenciones)
            {
                object[] valores = [x.Fecha, Numero("ORDEN", x.Orden), Numero("NHCL", x.Nhcl), x.Paciente, x.Cliente, x.Direccion, x.Medico, x.Especialidad, x.CodigoDiagnostico, x.CodigoDiagnostico == "0" ? x.OtrosDiagnostico : x.Diagnostico, x.Localidad, x.RegistradoPor];
                for (var i = 0; i < valores.Length; i++) ws.Cell(fila, i + 1).Value = XLCellValue.FromObject(valores[i]);
                fila++;
            }
            ws.Column(1).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        }
        var ultimaColumna = condensado ? 4 : 12;
        ws.Range(1, 1, 1, ultimaColumna).Style.Font.Bold = true;
        ws.Range(1, 1, 1, ultimaColumna).Style.Fill.BackgroundColor = XLColor.LightBlue;
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents();
        ws.Cell(ws.LastRowUsed()?.RowNumber() + 2 ?? 3, 1).Value = $"Período: {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}";
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    public async Task<byte[]> GenerarReporteDiagnosticosPdfAsync(
        List<ReporteDiagnosticoDto> diagnosticos, DateTime desde, DateTime hasta, bool condensado)
    {
        var Numero = await ResolverFoliosAsync(diagnosticos.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        var resumen = diagnosticos
            .GroupBy(x => new { x.CodigoDiagnostico, x.Diagnostico })
            .Select(g => new { g.Key.CodigoDiagnostico, g.Key.Diagnostico, Total = g.Count() })
            .OrderBy(x => x.Diagnostico)
            .ToList();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(condensado ? 9 : 7.5f));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text(condensado ? "REPORTE CONDENSADO DE DIAGNÓSTICOS" : "REPORTE DETALLADO DE DIAGNÓSTICOS")
                    .Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · {diagnosticos.Count} diagnóstico(s)")
                    .FontColor(Colors.Grey.Darken2);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                if (condensado)
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(95); c.RelativeColumn(4); c.ConstantColumn(80); });
                    table.Header(h => { foreach (var texto in new[] { "Código", "Diagnóstico", "Cantidad" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(texto).Bold(); });
                    foreach (var item in resumen)
                    {
                        foreach (var valor in new[] { item.CodigoDiagnostico, item.Diagnostico, item.Total.ToString() })
                            table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(valor);
                    }
                }
                else
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(52); c.ConstantColumn(72); c.RelativeColumn(1.2f); c.RelativeColumn(1.3f); c.RelativeColumn(1.2f); c.RelativeColumn(1.6f); c.ConstantColumn(62); c.ConstantColumn(72); });
                    table.Header(h => { foreach (var texto in new[] { "Fecha", "Orden/NHCL", "Paciente", "Propietario", "Médico", "Diagnóstico", "Tipo", "Edad / Sexo" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(4).Text(texto).Bold(); });
                    foreach (var item in diagnosticos)
                    {
                        foreach (var valor in new[]
                        {
                            item.Fecha.ToString("dd/MM/yyyy"), $"{Numero("ORDEN", item.Orden)} / {Numero("NHCL", item.Nhcl)}", item.Paciente,
                            item.Cliente, item.Medico, $"{item.CodigoDiagnostico} · {item.Diagnostico}", item.Tipo,
                            $"{item.EdadAnios}a {item.EdadMeses}m · {item.Sexo}"
                        }) table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor ?? string.Empty);
                    }
                }
            });
            page.Footer().AlignCenter().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}");
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteDiagnosticosExcel(
        List<ReporteDiagnosticoDto> diagnosticos, DateTime desde, DateTime hasta, bool condensado)
    {
        var Numero = await ResolverFoliosAsync(diagnosticos.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(condensado ? "Diagnósticos condensados" : "Diagnósticos");
        if (condensado)
        {
            string[] headers = ["Código", "Diagnóstico", "Cantidad"];
            for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
            var grupos = diagnosticos.GroupBy(x => new { x.CodigoDiagnostico, x.Diagnostico })
                .Select(g => new { g.Key.CodigoDiagnostico, g.Key.Diagnostico, Total = g.Count() })
                .OrderBy(x => x.Diagnostico);
            var fila = 2;
            foreach (var g in grupos)
            {
                ws.Cell(fila, 1).Value = g.CodigoDiagnostico; ws.Cell(fila, 2).Value = g.Diagnostico;
                ws.Cell(fila, 3).Value = g.Total; fila++;
            }
        }
        else
        {
            string[] headers = ["Fecha", "Orden", "NHCL", "Paciente", "Propietario", "Médico", "Código diagnóstico", "Diagnóstico", "Tipo", "Edad años", "Edad meses", "Sexo"];
            for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
            var fila = 2;
            foreach (var x in diagnosticos)
            {
                object[] valores = [x.Fecha, Numero("ORDEN", x.Orden), Numero("NHCL", x.Nhcl), x.Paciente, x.Cliente, x.Medico, x.CodigoDiagnostico, x.Diagnostico, x.Tipo, x.EdadAnios, x.EdadMeses, x.Sexo];
                for (var i = 0; i < valores.Length; i++) ws.Cell(fila, i + 1).Value = XLCellValue.FromObject(valores[i]);
                fila++;
            }
            ws.Column(1).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        }
        var ultimaColumna = condensado ? 3 : 12;
        ws.Range(1, 1, 1, ultimaColumna).Style.Font.Bold = true;
        ws.Range(1, 1, 1, ultimaColumna).Style.Fill.BackgroundColor = XLColor.LightBlue;
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents();
        ws.Cell(ws.LastRowUsed()?.RowNumber() + 2 ?? 3, 1).Value = $"Período: {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}";
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    public async Task<byte[]> GenerarRecordatoriosSeguimientoPdfAsync(
        List<RecordatorioVacunaDto> recordatorios, DateTime desde, DateTime hasta, bool porRevision)
    {
        var Numero = await ResolverFoliosAsync(recordatorios.SelectMany(x => new (string, int?)[] { ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape()); page.Margin(22); page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text("REPORTE DE RECORDATORIOS DE VACUNAS A PACIENTES").Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Fecha de referencia: {(porRevision ? "próxima revisión" : "envío")} · {recordatorios.Count} registro(s)").FontColor(Colors.Grey.Darken2);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(60); c.RelativeColumn(1.2f); c.RelativeColumn(1.4f); c.RelativeColumn(1.3f); c.ConstantColumn(65); c.ConstantColumn(65); c.RelativeColumn(1.4f); });
                table.Header(h => { foreach (var texto in new[] { "NHCL", "Paciente", "Propietario", "Enviado por", "Envío", "Revisión", "Contacto" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(4).Text(texto).Bold(); });
                foreach (var item in recordatorios)
                {
                    foreach (var valor in new[]
                    {
                        Numero("NHCL", item.Nhcl).ToString(), item.Paciente, item.Propietario, $"{item.QuienManda}\n{item.Especialidad}",
                        item.FechaEnvio.ToString("dd/MM/yyyy"), item.ProximaRevision?.ToString("dd/MM/yyyy") ?? "",
                        $"{item.Telefono} / {item.Movil}\n{item.CorreoEnviado}"
                    }) table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor ?? string.Empty);
                }
            });
            page.Footer().AlignCenter().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}");
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarRecordatoriosSeguimientoExcel(
        List<RecordatorioVacunaDto> recordatorios, DateTime desde, DateTime hasta, bool porRevision)
    {
        var Numero = await ResolverFoliosAsync(recordatorios.SelectMany(x => new (string, int?)[] { ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Recordatorios");
        string[] headers = ["NHCL", "Paciente", "Propietario", "Enviado por", "Especialidad", "Correo enviado", "Fecha envío", "Próxima revisión", "Teléfono", "Móvil", "Dirección"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        var fila = 2;
        foreach (var x in recordatorios)
        {
            object[] valores = [Numero("NHCL", x.Nhcl), x.Paciente, x.Propietario, x.QuienManda, x.Especialidad, x.CorreoEnviado, x.FechaEnvio, x.ProximaRevision.HasValue ? x.ProximaRevision.Value : string.Empty, x.Telefono, x.Movil, x.Direccion];
            for (var i = 0; i < valores.Length; i++) ws.Cell(fila, i + 1).Value = XLCellValue.FromObject(valores[i]);
            fila++;
        }
        ws.Columns(7, 8).Style.DateFormat.Format = "dd/mm/yyyy";
        ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true; ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.LightBlue;
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents();
        ws.Cell(ws.LastRowUsed()?.RowNumber() + 2 ?? 3, 1).Value = $"Período: {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}; referencia: {(porRevision ? "próxima revisión" : "envío")}";
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    public async Task<byte[]> GenerarAlertasSeguimientoPdfAsync(
        List<AlertaClinicaDto> alertas, DateTime desde, DateTime hasta, string estado)
    {
        var Numero = await ResolverFoliosAsync(alertas.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape()); page.Margin(22); page.DefaultTextStyle(x => x.FontSize(7.5f));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text("LISTA DE PROCEDIMIENTOS QUIRÚRGICOS POR ESTADO").Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Estado: {(string.IsNullOrWhiteSpace(estado) ? "Todos" : estado)} · {alertas.Count} registro(s)").FontColor(Colors.Grey.Darken2);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(62); c.ConstantColumn(58); c.RelativeColumn(1.2f); c.RelativeColumn(1.4f); c.RelativeColumn(1.3f); c.RelativeColumn(1.1f); c.RelativeColumn(1.2f); c.ConstantColumn(65); });
                table.Header(h => { foreach (var texto in new[] { "Orden/NHCL", "Fecha", "Paciente", "Propietario", "Médico", "Especie/Edad", "Pronóstico", "Estado" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(4).Text(texto).Bold(); });
                foreach (var item in alertas)
                {
                    foreach (var valor in new[]
                    {
                        $"{Numero("ORDEN", item.Orden)} / {Numero("NHCL", item.Nhcl)}", item.FechaEnvio.ToString("dd/MM/yyyy"), item.Paciente, item.Cliente,
                        $"{item.Medico}\n{item.Especialidad}", $"{item.Especie}\n{item.Anios} año(s)", item.Pronostico, item.Estado
                    }) table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(valor ?? string.Empty);
                }
            });
            page.Footer().AlignCenter().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}");
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarAlertasSeguimientoExcel(
        List<AlertaClinicaDto> alertas, DateTime desde, DateTime hasta, string estado)
    {
        var Numero = await ResolverFoliosAsync(alertas.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Alertas quirúrgicas");
        string[] headers = ["Orden", "NHCL", "Fecha", "Paciente", "Propietario", "Médico", "Especialidad", "Especie", "Edad años", "Pronóstico", "Estado", "Teléfono", "Móvil", "Correo"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        var fila = 2;
        foreach (var x in alertas)
        {
            object[] valores = [Numero("ORDEN", x.Orden), Numero("NHCL", x.Nhcl), x.FechaEnvio, x.Paciente, x.Cliente, x.Medico, x.Especialidad, x.Especie, x.Anios, x.Pronostico, x.Estado, x.Telefono, x.Movil, x.Email];
            for (var i = 0; i < valores.Length; i++) ws.Cell(fila, i + 1).Value = XLCellValue.FromObject(valores[i]);
            fila++;
        }
        ws.Column(3).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true; ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.LightBlue;
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents();
        ws.Cell(ws.LastRowUsed()?.RowNumber() + 2 ?? 3, 1).Value = $"Período: {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}; estado: {(string.IsNullOrWhiteSpace(estado) ? "Todos" : estado)}";
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    public async Task<byte[]> GenerarFallecidosPdfAsync(
        List<PacienteFallecidoDto> fallecidos, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(fallecidos.SelectMany(x => new (string, int?)[] { ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4); page.Margin(28); page.DefaultTextStyle(x => x.FontSize(9));
            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text("REPORTE DE PACIENTES FALLECIDOS").Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · {fallecidos.Count} registro(s)").FontColor(Colors.Grey.Darken2);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(70); c.ConstantColumn(60); c.RelativeColumn(1.2f); c.RelativeColumn(1.5f); c.RelativeColumn(1.8f); });
                table.Header(h => { foreach (var texto in new[] { "Fecha", "NHCL", "Paciente", "Propietario", "Motivo" }) h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(texto).Bold(); });
                foreach (var item in fallecidos)
                {
                    foreach (var valor in new[] { item.Fecha.ToString("dd/MM/yyyy"), Numero("NHCL", item.Nhcl).ToString(), item.Paciente, item.Propietario, item.Motivo })
                        table.Cell().BorderBottom(.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(valor ?? string.Empty);
                }
            });
            page.Footer().AlignCenter().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}");
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarFallecidosExcel(
        List<PacienteFallecidoDto> fallecidos, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(fallecidos.SelectMany(x => new (string, int?)[] { ("NHCL", (int?)x.Nhcl) }));
        using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Pacientes fallecidos");
        string[] headers = ["Fecha", "NHCL", "Paciente", "Propietario", "Motivo"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        var fila = 2;
        foreach (var x in fallecidos)
        {
            object[] valores = [x.Fecha, Numero("NHCL", x.Nhcl), x.Paciente, x.Propietario, x.Motivo];
            for (var i = 0; i < valores.Length; i++) ws.Cell(fila, i + 1).Value = XLCellValue.FromObject(valores[i]);
            fila++;
        }
        ws.Column(1).Style.DateFormat.Format = "dd/mm/yyyy";
        ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true; ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.LightBlue;
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents();
        ws.Cell(ws.LastRowUsed()?.RowNumber() + 2 ?? 3, 1).Value = $"Período: {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}";
        using var stream = new MemoryStream(); wb.SaveAs(stream); return stream.ToArray();
    }

    // ========================================================================
    // 1. KARDEX DE ENFERMERÍA (PDF & EXCEL)
    // ========================================================================

    public async Task<byte[]> GenerarKardexPdfAsync(
        PacienteHeaderDto paciente,
        List<KardexSabanaItemDto> sabana,
        List<ProductoUtilizadoDto> detalleRegistros)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var fechas = sabana.FirstOrDefault()?.FechasColumnas
                     ?? Enumerable.Range(0, 5).Select(i => DateTime.Today.AddDays(i)).ToList();

        var qrBytes = GenerarCodigoQrPng($"EFORVETS-ORDEN:{Numero("ORDEN", paciente.OrdenAtencionId)}|NHCL:{Numero("NHCL", paciente.Nhcl)}|PAC:{paciente.PacienteNombre}|EMPRESA:{identidad.Nombre}");

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(18);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("HOJA DE KARDEX DE ENFERMERÍA — ADMINISTRACIÓN DE MEDICAMENTOS").Bold().FontSize(10).FontColor(Colors.Grey.Darken3);
                            c.Item().Text($"Fecha de Emisión: {DateTime.Now:yyyy-MM-dd HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                        row.ConstantItem(52).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).LineHorizontal(1).LineColor(Colors.Blue.Darken2);

                    col.Item().Background(Colors.Blue.Lighten5).Border(1).BorderColor(Colors.Blue.Lighten3).Padding(6).Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("N° Orden: ").Bold();
                            t.Span($"{Numero("ORDEN", paciente.OrdenAtencionId)}    ");
                            t.Span("N° Historia (NHCL): ").Bold();
                            t.Span($"{Numero("NHCL", paciente.Nhcl)}").FontColor(Colors.Red.Darken2).Bold();
                        });
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("Paciente: ").Bold();
                            t.Span($"{paciente.PacienteNombre} ({paciente.Especie} - {paciente.Sexo})");
                        });
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("Propietario: ").Bold();
                            t.Span($"{paciente.ClienteNombre}");
                        });
                    });

                    col.Item().PaddingBottom(6);
                });

                page.Content().Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2.6f);
                            for (int d = 0; d < 5; d++)
                                columns.RelativeColumn(1.48f);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Border(1).BorderColor(Colors.Grey.Medium).Background(Colors.Indigo.Lighten4).Padding(4).Column(c =>
                            {
                                c.Item().AlignCenter().Text("1.- MEDICAMENTO").Bold().FontSize(8.5f);
                                c.Item().AlignCenter().Text("PRESENTACIÓN, VÍA, DOSIS UNITARIA, FRECUENCIA").FontSize(7);
                            });

                            foreach (var fec in fechas)
                            {
                                header.Cell().Border(1).BorderColor(Colors.Grey.Medium).Column(c =>
                                {
                                    c.Item().Background(Colors.Green.Lighten4).Padding(2).AlignCenter().Text($"DÍA: {fec:yyyy-MM-dd}").Bold().FontSize(8);
                                    c.Item().Background(Colors.Yellow.Lighten3).Row(r =>
                                    {
                                        r.RelativeItem(4).BorderRight(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(1).AlignCenter().Text("HORA").Bold().FontSize(7);
                                        r.RelativeItem(3).BorderRight(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(1).AlignCenter().Text("INI").Bold().FontSize(7);
                                        r.RelativeItem(3).Padding(1).AlignCenter().Text("FUN").Bold().FontSize(7);
                                    });
                                });
                            }
                        });

                        if (sabana.Count == 0)
                        {
                            table.Cell().ColumnSpan(6).Border(1).BorderColor(Colors.Grey.Lighten1).Padding(12).AlignCenter()
                                .Text("No existen medicamentos registrados en el Kardex para esta orden.").Italic();
                        }
                        else
                        {
                            foreach (var med in sabana)
                            {
                                table.Cell().Border(1).BorderColor(Colors.Grey.Medium).Padding(4).AlignMiddle().Column(c =>
                                {
                                    c.Item().Text(med.DescripcionCompleta).Bold().FontSize(8);
                                    c.Item().Text($"Cant: {med.Cantidad:N2} | Código: {med.IdProd}").FontSize(7).FontColor(Colors.Grey.Darken2);
                                });

                                for (int diaIdx = 0; diaIdx < 5; diaIdx++)
                                {
                                    var tomas = diaIdx < med.AdministracionesPorDia.Count
                                        ? med.AdministracionesPorDia[diaIdx]
                                        : [];

                                    table.Cell().Border(1).BorderColor(Colors.Grey.Medium).Column(c =>
                                    {
                                        foreach (var toma in tomas)
                                        {
                                            var colorTexto = toma.EsTurnoNocturno ? Colors.Red.Darken2 : Colors.Blue.Darken2;
                                            c.Item().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Row(r =>
                                            {
                                                r.RelativeItem(4).BorderRight(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(1).AlignCenter()
                                                    .Text(string.IsNullOrWhiteSpace(toma.Hora) ? " " : toma.Hora).FontColor(colorTexto).FontSize(7.5f);
                                                r.RelativeItem(3).BorderRight(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(1).AlignCenter()
                                                    .Text(string.IsNullOrWhiteSpace(toma.Iniciales) ? " " : toma.Iniciales).FontColor(colorTexto).FontSize(7.5f);
                                                r.RelativeItem(3).PaddingVertical(1).AlignCenter()
                                                    .Text(string.IsNullOrWhiteSpace(toma.Funcion) ? " " : toma.Funcion).FontColor(colorTexto).FontSize(7.5f);
                                            });
                                        }
                                    });
                                }
                            }
                        }
                    });

                    col.Item().PaddingTop(6).Text("Nota: Turno Diurno (00:00 - 17:59) en Azul | Turno Nocturno (18:00 - 23:59) en Rojo.")
                        .FontSize(7.5f).Italic().FontColor(Colors.Grey.Darken2);
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("e-ForVets Kardex — Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        });

        return document.GeneratePdf();
    }

    public async Task<byte[]> GenerarKardexExcel(
        PacienteHeaderDto paciente,
        List<KardexSabanaItemDto> sabana,
        List<ProductoUtilizadoDto> detalleRegistros)
    {
        var CodigoVisible = await _folios.CodigosProductosAsync(detalleRegistros.Select(x => x.Codigo));
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) }.Concat(detalleRegistros.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.Orden), ("NHCL", (int?)x.Nhcl) })));
        using var workbook = new XLWorkbook();

        var wsSabana = workbook.Worksheets.Add("Sabana Kardex 5 Dias");
        wsSabana.Cell(1, 1).Value = "HOSPITAL DE ESPECIALIDADES VETERINARIAS - KARDEX DE ENFERMERÍA";
        wsSabana.Range(1, 1, 1, 16).Merge().Style
            .Font.SetBold(true).Font.SetFontSize(13)
            .Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A"))
            .Font.SetFontColor(XLColor.White);

        wsSabana.Cell(2, 1).Value = $"Orden: {Numero("ORDEN", paciente.OrdenAtencionId)} | NHCL: {Numero("NHCL", paciente.Nhcl)} | Paciente: {paciente.PacienteNombre} ({paciente.Sexo}) | Cliente: {paciente.ClienteNombre}";
        wsSabana.Range(2, 1, 2, 16).Merge().Style
            .Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        var fechas = sabana.FirstOrDefault()?.FechasColumnas
                     ?? Enumerable.Range(0, 5).Select(i => DateTime.Today.AddDays(i)).ToList();

        wsSabana.Cell(4, 1).Value = "MEDICAMENTO / PRESENTACIÓN / VÍA / FRECUENCIA";
        wsSabana.Range(4, 1, 5, 1).Merge().Style
            .Font.SetBold(true).Alignment.SetVertical(XLAlignmentVerticalValues.Center)
            .Fill.SetBackgroundColor(XLColor.FromHtml("#C7D2FE"));

        int colBase = 2;
        foreach (var fec in fechas)
        {
            wsSabana.Cell(4, colBase).Value = fec.ToString("yyyy-MM-dd");
            wsSabana.Range(4, colBase, 4, colBase + 2).Merge().Style
                .Font.SetBold(true).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                .Fill.SetBackgroundColor(XLColor.FromHtml("#BBF7D0"));

            wsSabana.Cell(5, colBase).Value = "HORA";
            wsSabana.Cell(5, colBase + 1).Value = "INI";
            wsSabana.Cell(5, colBase + 2).Value = "FUN";
            wsSabana.Range(5, colBase, 5, colBase + 2).Style
                .Font.SetBold(true).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                .Fill.SetBackgroundColor(XLColor.FromHtml("#FEF08A"));

            colBase += 3;
        }

        int currentRow = 6;
        foreach (var med in sabana)
        {
            int startRow = currentRow;
            int endRow = currentRow + 5;
            wsSabana.Cell(startRow, 1).Value = med.DescripcionCompleta;
            wsSabana.Range(startRow, 1, endRow, 1).Merge().Style
                .Alignment.SetVertical(XLAlignmentVerticalValues.Center)
                .Alignment.SetWrapText(true)
                .Font.SetBold(true);

            for (int d = 0; d < 5; d++)
            {
                int c = 2 + (d * 3);
                var tomas = d < med.AdministracionesPorDia.Count ? med.AdministracionesPorDia[d] : [];
                for (int t = 0; t < 6; t++)
                {
                    var toma = t < tomas.Count ? tomas[t] : new HoraInicialesFuncionDto();
                    var fontColor = toma.EsTurnoNocturno ? XLColor.Red : XLColor.DarkBlue;

                    wsSabana.Cell(startRow + t, c).Value = toma.Hora;
                    wsSabana.Cell(startRow + t, c + 1).Value = toma.Iniciales;
                    wsSabana.Cell(startRow + t, c + 2).Value = toma.Funcion;

                    wsSabana.Range(startRow + t, c, startRow + t, c + 2).Style
                        .Font.SetFontColor(fontColor)
                        .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                }
            }

            wsSabana.Range(startRow, 1, endRow, 16).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin)
                .Border.SetInsideBorder(XLBorderStyleValues.Hair);

            currentRow += 6;
        }

        wsSabana.Column(1).Width = 42;
        for (int c = 2; c <= 16; c++) wsSabana.Column(c).Width = 9;

        var wsDetalle = workbook.Worksheets.Add("Detalle Administraciones");
        string[] headers = ["N°", "Orden", "NHCL", "Código", "Producto", "Cantidad", "Precio Unit.", "Vía", "Fecha", "Hora", "Iniciales", "Función", "Funcionario", "Bodega", "Indicaciones"];
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = wsDetalle.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);
        }

        int rowDet = 2;
        foreach (var item in detalleRegistros)
        {
            wsDetalle.Cell(rowDet, 1).Value = rowDet - 1;
            wsDetalle.Cell(rowDet, 2).Value = Numero("ORDEN", item.Orden);
            wsDetalle.Cell(rowDet, 3).Value = Numero("NHCL", item.Nhcl);
            wsDetalle.Cell(rowDet, 4).Value = CodigoVisible(item.Codigo);
            wsDetalle.Cell(rowDet, 5).Value = item.Producto;
            wsDetalle.Cell(rowDet, 6).Value = item.Cantidad;
            wsDetalle.Cell(rowDet, 7).Value = item.Precio;
            wsDetalle.Cell(rowDet, 8).Value = item.Via;
            wsDetalle.Cell(rowDet, 9).Value = item.Fecha;
            wsDetalle.Cell(rowDet, 10).Value = item.Hora;
            wsDetalle.Cell(rowDet, 11).Value = item.Iniciales;
            wsDetalle.Cell(rowDet, 12).Value = item.Funcion;
            wsDetalle.Cell(rowDet, 13).Value = item.Funcionario;
            wsDetalle.Cell(rowDet, 14).Value = item.Bodega;
            wsDetalle.Cell(rowDet, 15).Value = item.Indicaciones;
            rowDet++;
        }

        wsDetalle.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 2. SIGNOS VITALES Y BALANCE HÍDRICO (PDF & EXCEL)
    // ========================================================================

    public async Task<byte[]> GenerarSignosVitalesPdfAsync(PacienteHeaderDto paciente, FormularioSignosEnfermeriaDto form)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-SIGNOS|ORDEN:{Numero("ORDEN", paciente.OrdenAtencionId)}|NHCL:{Numero("NHCL", paciente.Nhcl)}|FORM:{form.NumFormulario}|EMPRESA:{identidad.Nombre}");

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(14);
                page.DefaultTextStyle(x => x.FontSize(7.2f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"SIGNOS VITALES, BALANCE HÍDRICO Y CUIDADOS DE ENFERMERÍA — HOJA #{form.NumFormulario}").Bold().FontSize(9.5f);
                        });
                        row.ConstantItem(44).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(2).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", paciente.OrdenAtencionId)} | NHCL: {Numero("NHCL", paciente.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie} - {paciente.Sexo})");
                        r.RelativeItem().Text($"Cliente: {paciente.ClienteNombre}");
                    });
                });

                page.Content().Column(col =>
                {
                    // 1. SIGNOS VITALES
                    col.Item().PaddingTop(3).PaddingBottom(2).Text($"1. SIGNOS VITALES — HOJA #{form.NumFormulario} (9 DÍAS — TURNOS AM / PM)").Bold().FontSize(8f).FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.5f);
                            for (int i = 0; i < 18; i++) c.RelativeColumn(1f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(1.5f).Text("Parámetro").Bold();
                            for (int d = 1; d <= 9; d++)
                            {
                                var fec = form.Fechas.FirstOrDefault(x => x.Orden == d)?.Fecha?.ToString("dd/MM") ?? $"Día {d}";
                                h.Cell().ColumnSpan(2).Border(0.5f).Background(Colors.Blue.Lighten4).Padding(1.5f).AlignCenter().Text(fec).Bold();
                            }

                            h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).Text("Turno").Bold();
                            for (int s = 1; s <= 18; s++)
                            {
                                h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).AlignCenter().Text(s % 2 == 1 ? "AM" : "PM").Bold();
                            }
                        });

                        void AddSignoRow(string label, Func<SignoVitalSlotDto, string> selector)
                        {
                            t.Cell().Border(0.5f).Padding(1.5f).Text(label).Bold();
                            foreach (var slot in form.SignosVitales.OrderBy(x => x.Orden))
                            {
                                t.Cell().Border(0.5f).Padding(1.5f).AlignCenter().Text(selector(slot));
                            }
                        }

                        AddSignoRow("Pulso (lpm)", s => s.Pulso?.ToString() ?? "");
                        AddSignoRow("Temperatura (°C)", s => s.Temperatura?.ToString("N1") ?? "");
                        AddSignoRow("Frec. Resp. (rpm)", s => s.FrecuenciaRespiratoria?.ToString() ?? "");
                        AddSignoRow("P. Sistólica", s => s.PresionSistolica?.ToString() ?? "");
                        AddSignoRow("P. Diastólica", s => s.PresionDiastolica?.ToString() ?? "");
                    });

                    // 2. BALANCE HÍDRICO
                    col.Item().PaddingTop(5).PaddingBottom(2).Text($"2. BALANCE HÍDRICO DIARIO — HOJA #{form.NumFormulario} (cc / ml)").Bold().FontSize(8f).FontColor(Colors.Green.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.5f);
                            for (int i = 0; i < 9; i++) c.RelativeColumn(1f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(1.5f).Text("Concepto (cc / ml)").Bold();
                            for (int d = 1; d <= 9; d++)
                            {
                                var fec = form.Fechas.FirstOrDefault(x => x.Orden == d)?.Fecha?.ToString("yyyy-MM-dd") ?? $"Día {d}";
                                h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(1.5f).AlignCenter().Text(fec).Bold();
                            }
                        });

                        void AddBalanceRow(string label, Func<EnfBalanceHidricoDiaDto, string> selector, bool bold = false)
                        {
                            var c0 = t.Cell().Border(0.5f).Padding(1.5f).Text(label);
                            if (bold) c0.Bold();
                            foreach (var b in form.BalanceHidrico.OrderBy(x => x.Orden))
                            {
                                var cell = t.Cell().Border(0.5f).Padding(1.5f).AlignCenter().Text(selector(b));
                                if (bold) cell.Bold();
                            }
                        }

                        AddBalanceRow("Ingreso Parenteral", b => b.Parenteral?.ToString("N1") ?? "");
                        AddBalanceRow("Ingreso Vía Oral", b => b.ViaOral?.ToString("N1") ?? "");
                        AddBalanceRow("TOTAL INGRESOS", b => b.TotalIngresos.ToString("N1"), true);
                        AddBalanceRow("Eliminación Orina", b => b.Orina?.ToString("N1") ?? "");
                        AddBalanceRow("Eliminación Drenaje", b => b.Drenaje?.ToString("N1") ?? "");
                        AddBalanceRow("Eliminación Otros", b => b.Otros?.ToString("N1") ?? "");
                        AddBalanceRow("TOTAL ELIMINACIONES", b => b.TotalEliminaciones.ToString("N1"), true);
                        AddBalanceRow("BALANCE NETO", b => b.BalanceNeto.ToString("N1"), true);
                    });

                    // 3. MEDICIONES Y CUIDADOS DIARIOS
                    col.Item().PaddingTop(5).PaddingBottom(2).Text($"3. MEDICIONES Y CUIDADOS DIARIOS — HOJA #{form.NumFormulario} (9 DÍAS)").Bold().FontSize(8f).FontColor(Colors.Teal.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.5f);
                            for (int i = 0; i < 9; i++) c.RelativeColumn(1f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(1.5f).Text("Actividad / Medición").Bold();
                            for (int d = 1; d <= 9; d++)
                            {
                                var fec = form.Fechas.FirstOrDefault(x => x.Orden == d)?.Fecha?.ToString("yyyy-MM-dd") ?? $"Día {d}";
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(1.5f).AlignCenter().Text(fec).Bold();
                            }
                        });

                        void AddMedicionRow(string label, Func<EnfMedicionDiaDto, string> selector)
                        {
                            t.Cell().Border(0.5f).Padding(1.5f).Text(label).Bold();
                            for (int d = 1; d <= 9; d++)
                            {
                                var m = form.Mediciones.FirstOrDefault(x => x.Orden == d);
                                var val = m is not null ? selector(m) : "";
                                t.Cell().Border(0.5f).Padding(1.5f).AlignCenter().Text(val);
                            }
                        }

                        AddMedicionRow("Peso (kg)", m => m.Peso?.ToString("N2") ?? "");
                        AddMedicionRow("Dieta Indicada", m => m.DietaIndicada ?? "");
                        AddMedicionRow("N° Comidas", m => m.NumeroComidas ?? "");
                        AddMedicionRow("Baño / Aseo", m => (!string.IsNullOrWhiteSpace(m.Banio) ? m.Banio : m.Aseo) ?? "");
                        AddMedicionRow("Movilización", m => m.Movilizacion ?? "");
                        AddMedicionRow("Vendajes / Curación", m => m.Vendajes ?? "");
                        AddMedicionRow("Cambio de Sonda", m => m.CambioSonda ?? "");
                        AddMedicionRow("Responsable (Inic.)", m => m.Responsable ?? "");
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("e-ForVets Signos Vitales — Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]> GenerarSignosVitalesExcel(PacienteHeaderDto paciente, FormularioSignosEnfermeriaDto form)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Signos Hoja {form.NumFormulario}");

        ws.Cell(1, 1).Value = $"e-ForVets - SIGNOS VITALES, BALANCE HÍDRICO Y MEDICIONES (HOJA #{form.NumFormulario})";
        ws.Range(1, 1, 1, 19).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);
        ws.Cell(2, 1).Value = $"Orden: {Numero("ORDEN", paciente.OrdenAtencionId)} | NHCL: {Numero("NHCL", paciente.Nhcl)} | Paciente: {paciente.PacienteNombre} | Cliente: {paciente.ClienteNombre}";
        ws.Range(2, 1, 2, 19).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        // 1. SIGNOS VITALES
        ws.Cell(4, 1).Value = "Parámetro";
        for (int s = 1; s <= 18; s++)
        {
            int dia = ((s - 1) / 2) + 1;
            ws.Cell(4, s + 1).Value = $"D{dia} {(s % 2 == 1 ? "AM" : "PM")}";
        }
        ws.Range(4, 1, 4, 19).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#E2E8F0"));

        ws.Cell(5, 1).Value = "Pulso (lpm)";
        ws.Cell(6, 1).Value = "Temperatura (°C)";
        ws.Cell(7, 1).Value = "Frec. Respiratoria (rpm)";
        ws.Cell(8, 1).Value = "Presión Sistólica";
        ws.Cell(9, 1).Value = "Presión Diastólica";

        for (int i = 0; i < form.SignosVitales.Count && i < 18; i++)
        {
            var s = form.SignosVitales[i];
            int col = i + 2;
            ws.Cell(5, col).Value = s.Pulso;
            ws.Cell(6, col).Value = s.Temperatura;
            ws.Cell(7, col).Value = s.FrecuenciaRespiratoria;
            ws.Cell(8, col).Value = s.PresionSistolica;
            ws.Cell(9, col).Value = s.PresionDiastolica;
        }

        // 2. BALANCE HÍDRICO
        ws.Cell(11, 1).Value = $"2. Balance Hídrico Diario — Hoja #{form.NumFormulario} (9 Días)";
        for (int d = 1; d <= 9; d++)
        {
            var fec = form.Fechas.FirstOrDefault(x => x.Orden == d)?.Fecha?.ToString("yyyy-MM-dd") ?? $"Día {d}";
            ws.Cell(11, d + 1).Value = fec;
        }
        ws.Range(11, 1, 11, 10).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#BBF7D0"));

        string[] labelsBal = ["Parenteral", "Vía Oral", "Total Ingresos", "Orina", "Drenaje", "Otros", "Total Eliminaciones", "Balance Neto"];
        for (int r = 0; r < labelsBal.Length; r++) ws.Cell(12 + r, 1).Value = labelsBal[r];

        for (int d = 0; d < form.BalanceHidrico.Count && d < 9; d++)
        {
            var b = form.BalanceHidrico[d];
            int col = d + 2;
            ws.Cell(12, col).Value = b.Parenteral;
            ws.Cell(13, col).Value = b.ViaOral;
            ws.Cell(14, col).Value = b.TotalIngresos;
            ws.Cell(15, col).Value = b.Orina;
            ws.Cell(16, col).Value = b.Drenaje;
            ws.Cell(17, col).Value = b.Otros;
            ws.Cell(18, col).Value = b.TotalEliminaciones;
            ws.Cell(19, col).Value = b.BalanceNeto;
        }

        // 3. MEDICIONES Y CUIDADOS DIARIOS
        ws.Cell(21, 1).Value = $"3. Mediciones y Cuidados Diarios — Hoja #{form.NumFormulario} (9 Días)";
        for (int d = 1; d <= 9; d++)
        {
            var fec = form.Fechas.FirstOrDefault(x => x.Orden == d)?.Fecha?.ToString("yyyy-MM-dd") ?? $"Día {d}";
            ws.Cell(21, d + 1).Value = fec;
        }
        ws.Range(21, 1, 21, 10).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#BAE6FD"));

        string[] labelsMed = ["Peso (kg)", "Dieta Indicada", "N° Comidas", "Baño / Aseo", "Movilización", "Vendajes / Curación", "Cambio de Sonda", "Responsable (Inic.)"];
        for (int r = 0; r < labelsMed.Length; r++) ws.Cell(22 + r, 1).Value = labelsMed[r];

        for (int d = 1; d <= 9; d++)
        {
            var m = form.Mediciones.FirstOrDefault(x => x.Orden == d);
            int col = d + 1;
            if (m is not null)
            {
                if (m.Peso.HasValue) ws.Cell(22, col).Value = m.Peso.Value;
                ws.Cell(23, col).Value = m.DietaIndicada ?? "";
                ws.Cell(24, col).Value = m.NumeroComidas ?? "";
                ws.Cell(25, col).Value = (!string.IsNullOrWhiteSpace(m.Banio) ? m.Banio : m.Aseo) ?? "";
                ws.Cell(26, col).Value = m.Movilizacion ?? "";
                ws.Cell(27, col).Value = m.Vendajes ?? "";
                ws.Cell(28, col).Value = m.CambioSonda ?? "";
                ws.Cell(29, col).Value = m.Responsable ?? "";
            }
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 3. FICHA DE HOSPITALIZACIÓN 24 HORAS (PDF & EXCEL)
    // ========================================================================

    public async Task<byte[]> GenerarFichaHospitalizacionPdfAsync(
        PacienteHeaderDto paciente,
        FichaHospitalizacionSheetDto sheet,
        List<ViaAdministracionDto> vias,
        List<RitmoHorarioDto> ritmos)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)sheet.IdOrden), ("NHCL", (int?)sheet.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var horas = Matriz24HorasBaseDto.HorasOrden;
        string titulo = sheet.DetalleActualizado is null ? "FICHA DE HOSPITALIZACIÓN 24 HORAS" : "FICHA DE HOSPITALIZACIÓN ACTUALIZADA";
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-FICHA|ORDEN:{Numero("ORDEN", sheet.IdOrden)}|NHCL:{Numero("NHCL", sheet.Nhcl)}|HOJA:{sheet.Hoja}|EMPRESA:{identidad.Nombre}");
        var viasMap = vias.ToDictionary(v => v.Id, v => v.Via);
        var ritmosMap = ritmos.ToDictionary(r => r.Id, r => r.Des_Ritmo);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(14);
                page.DefaultTextStyle(x => x.FontSize(7f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"{titulo} — HOJA #{sheet.Hoja} | FECHA: {sheet.Fecha:yyyy-MM-dd}").Bold().FontSize(9);
                        });
                        row.ConstantItem(42).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(3).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", sheet.IdOrden)} | NHCL: {Numero("NHCL", sheet.Nhcl)} | Día Hosp: {sheet.DiasHospitalizacion}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie}) | Peso: {sheet.Peso ?? 0:N2} kg");
                        r.RelativeItem().Text($"Médico Tratante: {sheet.MedicoResponsable}");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(2).Text(sheet.DetalleActualizado is null ? "BLOQUE 1: MEDICACIÓN INTRAHOSPITALARIA (24 HORAS: 07:00 A 06:00)" : "BLOQUE 1: MEDICACIÓN INTRAHOSPITALARIA").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.2f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            for (int h = 0; h < horas.Length; h++) c.RelativeColumn(0.75f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).Text("Principio Activo").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("mg/kg").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("ml").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("Vía").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("Ritmo").Bold();
                            foreach (var hr in horas)
                                h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).AlignCenter().Text(sheet.DetalleActualizado is null ? $"{hr}h" : hr.ToString()).Bold();
                        });

                        foreach (var r in sheet.Bloque1Medicacion.Where(x => !string.IsNullOrWhiteSpace(x.Medicacion)))
                        {
                            t.Cell().Border(0.5f).Padding(2).Text(r.Medicacion ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.MgKg?.ToString("N2") ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Ml?.ToString("N2") ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Via.HasValue && viasMap.TryGetValue(r.Via.Value, out var v) ? v : "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Ritmo.HasValue && ritmosMap.TryGetValue(r.Ritmo.Value, out var rt) ? rt : "");
                            foreach (var hr in horas)
                                t.Cell().Border(0.5f).Padding(1).AlignCenter().Text(r.GetValorHora(hr) ?? "");
                        }
                    });

                    col.Item().PaddingTop(5).PaddingBottom(2).Text(sheet.DetalleActualizado is null ? "BLOQUE 2: ALIMENTACIÓN (24 HORAS)" : "BLOQUE 2: ALIMENTACIÓN").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.2f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            for (int h = 0; h < horas.Length; h++) c.RelativeColumn(0.75f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(2).Text("Alimentación").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(2).AlignCenter().Text("Kcal/d").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(2).AlignCenter().Text("Kcal/v").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(2).AlignCenter().Text("gr").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Green.Lighten4).Padding(2).AlignCenter().Text("Ritmo").Bold();
                            foreach (var hr in horas)
                                h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).AlignCenter().Text(sheet.DetalleActualizado is null ? $"{hr}h" : hr.ToString()).Bold();
                        });

                        foreach (var r in sheet.Bloque2Alimentacion.Where(x => !string.IsNullOrWhiteSpace(x.Alimentacion)))
                        {
                            t.Cell().Border(0.5f).Padding(2).Text(r.Alimentacion ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Cald?.ToString("N1") ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Calv?.ToString("N1") ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Gr ?? "");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Ritmo.HasValue && ritmosMap.TryGetValue(r.Ritmo.Value, out var rt) ? rt : "");
                            foreach (var hr in horas)
                                t.Cell().Border(0.5f).Padding(1).AlignCenter().Text(r.GetValorHora(hr) ?? "");
                        }
                    });

                    if (sheet.DetalleActualizado is null)
                    {
                        col.Item().PaddingTop(5).PaddingBottom(2).Text("BLOQUE 3: FLUIDOTERAPIA (24 HORAS)").Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(3.2f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.2f);
                                for (int h = 0; h < horas.Length; h++) c.RelativeColumn(0.75f);
                            });

                            t.Header(h =>
                            {
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(2).Text("Fluido").Bold();
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(2).AlignCenter().Text("M+P+D").Bold();
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(2).AlignCenter().Text("ml/día").Bold();
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(2).AlignCenter().Text("ml/h").Bold();
                                h.Cell().Border(0.5f).Background(Colors.Cyan.Lighten4).Padding(2).AlignCenter().Text("gotas").Bold();
                                foreach (var hr in horas)
                                    h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).AlignCenter().Text(sheet.DetalleActualizado is null ? $"{hr}h" : hr.ToString()).Bold();
                            });

                            foreach (var r in sheet.Bloque3Fluidoterapia.Where(x => !string.IsNullOrWhiteSpace(x.Fluidoterapia)))
                            {
                                t.Cell().Border(0.5f).Padding(2).Text(r.Fluidoterapia ?? "");
                                t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Mpd ?? "");
                                t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.MlDia ?? "");
                                t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.MlH ?? "");
                                t.Cell().Border(0.5f).Padding(2).AlignCenter().Text(r.Gotas ?? "");
                                foreach (var hr in horas)
                                    t.Cell().Border(0.5f).Padding(1).AlignCenter().Text(r.GetValorHora(hr) ?? "");
                            }
                        });
                    }

                    if (sheet.DetalleActualizado is { } detalle)
                    {
                        foreach (var seccion in DetalleFichaHospitalizacion.Secciones)
                        {
                            var filas = detalle.ObtenerFilas(seccion).ToArray();
                            if (filas.Length == 0) continue;

                            var encabezados = seccion.Encabezados;
                            col.Item().PaddingTop(5).PaddingBottom(2).Text(seccion.Titulo).Bold().FontColor(Colors.Blue.Darken3);
                            col.Item().Table(tabla =>
                            {
                                tabla.ColumnsDefinition(columnas =>
                                {
                                    for (int columna = 0; columna < encabezados.Length; columna++)
                                        columnas.RelativeColumn(columna < seccion.Campos.Length ? 2 : 1);
                                });
                                tabla.Header(cabecera =>
                                {
                                    foreach (var encabezado in encabezados)
                                        cabecera.Cell().Background(Colors.Blue.Lighten4).Padding(2).Text(encabezado).Bold();
                                });
                                foreach (var fila in filas)
                                    foreach (var valor in fila)
                                        tabla.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2).Text(valor);
                            });
                        }
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("e-ForVets Ficha de Hospitalización — Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]> GenerarFichaHospitalizacionExcel(
        PacienteHeaderDto paciente,
        FichaHospitalizacionSheetDto sheet,
        List<ViaAdministracionDto> vias,
        List<RitmoHorarioDto> ritmos)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)sheet.IdOrden), ("NHCL", (int?)sheet.Nhcl) });
        var horas = Matriz24HorasBaseDto.HorasOrden;
        int ultimaColumna = 5 + horas.Length;
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Ficha Hoja {sheet.Hoja}");

        ws.Cell(1, 1).Value = $"e-ForVets - FICHA DE HOSPITALIZACIÓN (Hoja #{sheet.Hoja} - Fecha: {sheet.Fecha:yyyy-MM-dd})";
        ws.Range(1, 1, 1, ultimaColumna).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);
        ws.Cell(2, 1).Value = $"Orden: {Numero("ORDEN", sheet.IdOrden)} | NHCL: {Numero("NHCL", sheet.Nhcl)} | Paciente: {paciente.PacienteNombre} | Peso: {sheet.Peso ?? 0:N2} kg | Médico: {sheet.MedicoResponsable}";
        ws.Range(2, 1, 2, ultimaColumna).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        int row = 4;
        ws.Cell(row, 1).Value = "MEDICACIÓN";
        ws.Cell(row, 2).Value = "mg/kg";
        ws.Cell(row, 3).Value = "ml";
        ws.Cell(row, 4).Value = "Vía";
        ws.Cell(row, 5).Value = "Ritmo";
        for (int i = 0; i < horas.Length; i++)
            ws.Cell(row, 6 + i).Value = sheet.DetalleActualizado is null ? $"{horas[i]}h" : horas[i].ToString();
        ws.Range(row, 1, row, ultimaColumna).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#C7D2FE"));
        row++;

        foreach (var r in sheet.Bloque1Medicacion)
        {
            ws.Cell(row, 1).Value = r.Medicacion;
            ws.Cell(row, 2).Value = r.MgKg;
            ws.Cell(row, 3).Value = r.Ml;
            ws.Cell(row, 4).Value = vias.FirstOrDefault(v => v.Id == r.Via)?.Via ?? "";
            ws.Cell(row, 5).Value = ritmos.FirstOrDefault(rt => rt.Id == r.Ritmo)?.Des_Ritmo ?? "";
            for (int i = 0; i < horas.Length; i++)
                ws.Cell(row, 6 + i).Value = r.GetValorHora(horas[i]);
            row++;
        }

        row++;
        ws.Cell(row, 1).Value = "ALIMENTACIÓN";
        ws.Cell(row, 2).Value = "Kcal/d";
        ws.Cell(row, 3).Value = "Kcal/v";
        ws.Cell(row, 4).Value = "gr";
        ws.Cell(row, 5).Value = "Ritmo";
        for (int i = 0; i < horas.Length; i++)
            ws.Cell(row, 6 + i).Value = sheet.DetalleActualizado is null ? $"{horas[i]}h" : horas[i].ToString();
        ws.Range(row, 1, row, ultimaColumna).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#BBF7D0"));
        row++;

        foreach (var r in sheet.Bloque2Alimentacion)
        {
            ws.Cell(row, 1).Value = r.Alimentacion;
            ws.Cell(row, 2).Value = r.Cald;
            ws.Cell(row, 3).Value = r.Calv;
            ws.Cell(row, 4).Value = r.Gr;
            ws.Cell(row, 5).Value = ritmos.FirstOrDefault(rt => rt.Id == r.Ritmo)?.Des_Ritmo ?? "";
            for (int i = 0; i < horas.Length; i++)
                ws.Cell(row, 6 + i).Value = r.GetValorHora(horas[i]);
            row++;
        }

        if (sheet.DetalleActualizado is null)
        {
            row++;
            ws.Cell(row, 1).Value = "FLUIDOTERAPIA";
            ws.Cell(row, 2).Value = "M+P+D";
            ws.Cell(row, 3).Value = "ml/día";
            ws.Cell(row, 4).Value = "ml/h";
            ws.Cell(row, 5).Value = "gotas";
            for (int i = 0; i < horas.Length; i++)
                ws.Cell(row, 6 + i).Value = sheet.DetalleActualizado is null ? $"{horas[i]}h" : horas[i].ToString();
            ws.Range(row, 1, row, ultimaColumna).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#A5F3FC"));
            row++;

            foreach (var r in sheet.Bloque3Fluidoterapia)
            {
                ws.Cell(row, 1).Value = r.Fluidoterapia;
                ws.Cell(row, 2).Value = r.Mpd;
                ws.Cell(row, 3).Value = r.MlDia;
                ws.Cell(row, 4).Value = r.MlH;
                ws.Cell(row, 5).Value = r.Gotas;
                for (int i = 0; i < horas.Length; i++)
                    ws.Cell(row, 6 + i).Value = r.GetValorHora(horas[i]);
                row++;
            }
        }

        ws.Columns().AdjustToContents();
        if (sheet.DetalleActualizado is { } detalle)
        {
            var detalleWs = wb.Worksheets.Add("Detalle actualizado");
            int filaExcel = 1;
            foreach (var seccion in DetalleFichaHospitalizacion.Secciones)
            {
                var encabezados = seccion.Encabezados;
                detalleWs.Cell(filaExcel++, 1).Value = seccion.Titulo;
                for (int columna = 0; columna < encabezados.Length; columna++)
                    detalleWs.Cell(filaExcel, columna + 1).Value = encabezados[columna];
                detalleWs.Range(filaExcel, 1, filaExcel, encabezados.Length).Style.Font.SetBold(true)
                    .Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));
                filaExcel++;
                foreach (var fila in detalle.ObtenerFilas(seccion))
                {
                    for (int columna = 0; columna < fila.Length; columna++)
                        detalleWs.Cell(filaExcel, columna + 1).Value = fila[columna];
                    filaExcel++;
                }
                filaExcel++;
            }
            detalleWs.ColumnsUsed().AdjustToContents(12, 40);
            detalleWs.CellsUsed().Style.Alignment.WrapText = true;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 4. MONITOREO HOSPITALARIO 24 HORAS (PDF & EXCEL)
    // ========================================================================

    public async Task<byte[]> GenerarMonitoreoHospitalarioPdfAsync(PacienteHeaderDto paciente, MonitoreoHospitalarioSheetDto sheet)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)sheet.IdOrden), ("NHCL", (int?)sheet.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-MONITOREO|ORDEN:{Numero("ORDEN", sheet.IdOrden)}|NHCL:{Numero("NHCL", sheet.Nhcl)}|HOJA:{sheet.Hoja}|EMPRESA:{identidad.Nombre}");

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(14);
                page.DefaultTextStyle(x => x.FontSize(7f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"MONITOREO PACIENTE HOSPITALIZADO 24 HORAS — HOJA #{sheet.Hoja} | FECHA: {sheet.Fecha:yyyy-MM-dd}").Bold().FontSize(9);
                        });
                        row.ConstantItem(42).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(3).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", sheet.IdOrden)} | NHCL: {Numero("NHCL", sheet.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie} - {paciente.Sexo})");
                        r.RelativeItem().Text($"Médico Tratante: {sheet.MedicoResponsable}");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.5f);
                            c.RelativeColumn(1.2f);
                            for (int h = 0; h < 24; h++) c.RelativeColumn(0.75f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(2).Text("Parámetro Clínico").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(2).AlignCenter().Text("Unidad").Bold();
                            foreach (var hr in Matriz24HorasBaseDto.HorasOrden)
                                h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(1).AlignCenter().Text($"{hr}h").Bold();
                        });

                        foreach (var f in sheet.FilasMonitoreo.Where(x => x.Fila <= 22 || !string.IsNullOrWhiteSpace(x.Item)))
                        {
                            var nombreParam = f.EsParametroPersonalizado && !string.IsNullOrWhiteSpace(f.Item) ? f.Item : f.ParametroLabel;
                            t.Cell().Border(0.5f).Padding(1.5f).Text(nombreParam).Bold();
                            t.Cell().Border(0.5f).Padding(1.5f).AlignCenter().Text(f.UnidadLabel);
                            foreach (var hr in Matriz24HorasBaseDto.HorasOrden)
                                t.Cell().Border(0.5f).Padding(1.5f).AlignCenter().Text(f.GetValorHora(hr) ?? "");
                        }
                    });
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("e-ForVets Monitoreo Hospitalario 24h — Página ");
                    x.CurrentPageNumber();
                    x.Span(" de ");
                    x.TotalPages();
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]> GenerarMonitoreoHospitalarioExcel(PacienteHeaderDto paciente, MonitoreoHospitalarioSheetDto sheet)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)sheet.IdOrden), ("NHCL", (int?)sheet.Nhcl) });
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Monitoreo Hoja {sheet.Hoja}");

        ws.Cell(1, 1).Value = $"e-ForVets - MONITOREO PACIENTE HOSPITALIZADO 24H (Hoja #{sheet.Hoja} - Fecha: {sheet.Fecha:yyyy-MM-dd})";
        ws.Range(1, 1, 1, 26).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);
        ws.Cell(2, 1).Value = $"Orden: {Numero("ORDEN", sheet.IdOrden)} | NHCL: {Numero("NHCL", sheet.Nhcl)} | Paciente: {paciente.PacienteNombre} | Médico: {sheet.MedicoResponsable}";
        ws.Range(2, 1, 2, 26).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        ws.Cell(4, 1).Value = "Parámetro";
        ws.Cell(4, 2).Value = "Unidad";
        for (int i = 0; i < 24; i++)
            ws.Cell(4, 3 + i).Value = $"{Matriz24HorasBaseDto.HorasOrden[i]}:00";
        ws.Range(4, 1, 4, 26).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#E2E8F0"));

        int row = 5;
        foreach (var f in sheet.FilasMonitoreo)
        {
            ws.Cell(row, 1).Value = f.EsParametroPersonalizado && !string.IsNullOrWhiteSpace(f.Item) ? f.Item : f.ParametroLabel;
            ws.Cell(row, 2).Value = f.UnidadLabel;
            for (int i = 0; i < 24; i++)
                ws.Cell(row, 3 + i).Value = f.GetValorHora(Matriz24HorasBaseDto.HorasOrden[i]);
            row++;
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 5. EVALUACIÓN PRE-ANESTÉSICA (PDF - Reemplaza vt_reportepreanestesia.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarPreAnestesiaPdfAsync(PacienteHeaderDto paciente, PreAnestesiaDto pre, List<ProductoQuirofanoDto> premedicacion)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)pre.Orden), ("NHCL", (int?)pre.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-PREANESTESIA|ORDEN:{Numero("ORDEN", pre.Orden)}|NHCL:{Numero("NHCL", pre.Nhcl)}|ASA:{pre.Riesgo}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"EVALUACIÓN PRE-ANESTÉSICA — RIESGO ASA {pre.Riesgo} | FECHA: {pre.FechaIngreso:yyyy-MM-dd HH:mm}").Bold().FontSize(9.5f);
                        });
                        row.ConstantItem(45).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", pre.Orden)} | NHCL: {Numero("NHCL", pre.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie} - {paciente.Raza})");
                        r.RelativeItem().Text($"Propietario: {paciente.PropietarioNombre}");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(4).Text("1. CLASIFICACIÓN ASA Y ESTADO CLÍNICO").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Border(0.5f).Padding(5).Column(c =>
                    {
                        c.Item().Text($"Clasificación ASA: ASA {pre.Riesgo} | Grupo Sanguíneo: {pre.GrupoSanguineo} | Última Ingestión: {pre.UltimaIngestion:yyyy-MM-dd HH:mm}");
                        c.Item().Text($"Información Especial / Alertas: {pre.InformacionEspecial}");
                    });

                    col.Item().PaddingTop(6).PaddingBottom(4).Text("2. EVALUACIÓN POR SISTEMAS Y LABORATORIO").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(1); c.RelativeColumn(2.5f); });
                        void AddRow(string label, string val)
                        {
                            t.Cell().Border(0.5f).Background(Colors.Grey.Lighten4).Padding(3).Text(label).Bold();
                            t.Cell().Border(0.5f).Padding(3).Text(val ?? "");
                        }
                        AddRow("Hematológico", pre.Hematologico);
                        AddRow("Química Sanguínea", pre.QuimicaSanguinea);
                        AddRow("Uroanálisis", pre.Uroanalisis);
                        AddRow("Sistema Respiratorio", pre.SistemaRespiratorio);
                        AddRow("Sistema Circulatorio", pre.SistemaCirculatorio);
                        AddRow("Sistema Nervioso", pre.SistemaNervioso);
                        AddRow("Otros Sistemas", pre.SistemasOtros);
                        AddRow("Anestesias Anteriores", pre.AnestesiasAnteriores);
                        AddRow("Terapia Farmacológica Previa", pre.TerapiaAnterior);
                    });

                    col.Item().PaddingTop(8).PaddingBottom(4).Text("3. MEDICACIÓN PRE-ANESTÉSICA").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(2.5f);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(3).Text("Fármaco / Insumo").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(3).AlignCenter().Text("Cant.").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(3).AlignCenter().Text("Vía").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(3).Text("Observaciones / Indicaciones").Bold();
                        });
                        foreach (var m in premedicacion)
                        {
                            t.Cell().Border(0.5f).Padding(2.5f).Text(m.ProdDescripcion);
                            t.Cell().Border(0.5f).Padding(2.5f).AlignCenter().Text($"{m.CantProd:N2}");
                            t.Cell().Border(0.5f).Padding(2.5f).AlignCenter().Text(m.Via);
                            t.Cell().Border(0.5f).Padding(2.5f).Text(m.IndicacionesProd);
                        }
                    });

                    col.Item().PaddingTop(14).Text($"Anestesiólogo / Responsable: {pre.Firma}").Bold();
                });

                page.Footer().AlignCenter().Text("e-ForVets — Evaluación Pre-Anestésica");
            });
        }).GeneratePdf();
    }

    // ========================================================================
    // 6. HOJA DE ANESTESIA INTRAOPERATORIA (PDF & EXCEL - Reemplaza vt_reporteAnestesia.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarHojaAnestesiaPdfAsync(PacienteHeaderDto paciente, HojaAnestesiaCompletaDto hoja)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)hoja.IdOrden), ("NHCL", (int?)hoja.Nhcl), ("ANESTESIA", (int?)hoja.IdRegistro) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-ANESTESIA|ORDEN:{Numero("ORDEN", hoja.IdOrden)}|NHCL:{Numero("NHCL", hoja.Nhcl)}|REG:{Numero("ANESTESIA", hoja.IdRegistro)}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(14);
                page.DefaultTextStyle(x => x.FontSize(7f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"REGISTRO INTRAOPERATORIO DE ANESTESIA — ASA {hoja.Asa} | FECHA: {hoja.Fecha:yyyy-MM-dd} ({hoja.HoraInicio} - {hoja.HoraFin})").Bold().FontSize(9);
                        });
                        row.ConstantItem(42).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(3).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", hoja.IdOrden)} | NHCL: {Numero("NHCL", hoja.Nhcl)} | Paciente: {paciente.PacienteNombre} ({paciente.Especie})").Bold();
                        r.RelativeItem().Text($"Vía Aérea: Tubo #{hoja.NumTubo} | O2: {hoja.O2}% | Vol Tidal: {hoja.VolTidal} ml | FR: {hoja.FR}");
                        r.RelativeItem().Text($"Balance Hídrico: Ingresos {hoja.TotalIngresos:N0} ml | Egresos {hoja.TotalEgresos:N0} ml | Balance: {hoja.BalanceTotal:N0} ml");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(2).Text("MONITORIZACIÓN HEMODINÁMICA Y AGENTES ANESTÉSICOS (16 INTERVALOS)").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.6f);
                            for (int i = 0; i < 16; i++) c.RelativeColumn(1f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).Text("Parámetro / Agente").Bold();
                            foreach (var s in hoja.SlotsTiempo)
                                h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text(s.HoraLabel).Bold();
                        });

                        void AddMetricRow(string nombre, Func<SlotGraficaAnestesiaDto, string> selector, string bgColor = "#FFFFFF")
                        {
                            t.Cell().Border(0.5f).Background(bgColor).Padding(1.5f).Text(nombre).Bold();
                            foreach (var s in hoja.SlotsTiempo)
                                t.Cell().Border(0.5f).Background(bgColor).Padding(1.5f).AlignCenter().Text(selector(s));
                        }

                        AddMetricRow("Frec. Cardíaca (lpm)", s => s.FrecuenciaCardiaca?.ToString() ?? "", "#FEF2F2");
                        AddMetricRow("P. Sistólica (mmHg)", s => s.PresionSistolica?.ToString() ?? "", "#EFF6FF");
                        AddMetricRow("P. Diastólica (mmHg)", s => s.PresionDiastolica?.ToString() ?? "", "#EFF6FF");
                        AddMetricRow("P. Media TAM (mmHg)", s => s.TensionArterialMedia ?? "", "#EFF6FF");
                        AddMetricRow("SpO2 (%)", s => s.O2L?.ToString() ?? "", "#F0FDF4");
                        AddMetricRow("EtCO2 (mmHg)", s => s.EtCO2?.ToString() ?? "", "#FEFCE8");
                        AddMetricRow("Temperatura (°C)", s => s.Temperatura?.ToString() ?? "");

                        for (int a = 0; a < 15; a++)
                        {
                            int idx = a;
                            if (string.IsNullOrWhiteSpace(hoja.NombresAgentes[idx]) && hoja.SlotsTiempo.All(s => string.IsNullOrWhiteSpace(s.ValoresAgentes[idx])))
                                continue;
                            AddMetricRow(hoja.NombresAgentes[idx], s => s.ValoresAgentes[idx]);
                        }
                    });

                    col.Item().PaddingTop(4).Text($"Observaciones / Incidentes Intraoperatorios: {hoja.Comentarios} | Anestesiólogo: {hoja.Firma}");
                });

                page.Footer().AlignCenter().Text("e-ForVets — Hoja de Anestesia Intraoperatoria");
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerarHojaAnestesiaExcel(PacienteHeaderDto paciente, HojaAnestesiaCompletaDto hoja)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)hoja.IdOrden), ("NHCL", (int?)hoja.Nhcl), ("ANESTESIA", (int?)hoja.IdRegistro) });
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Hoja Anestesia");

        ws.Cell(1, 1).Value = $"e-ForVets - HOJA DE ANESTESIA INTRAOPERATORIA (Orden #{Numero("ORDEN", hoja.IdOrden)} - {hoja.Fecha:yyyy-MM-dd})";
        ws.Range(1, 1, 1, 17).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);
        ws.Cell(2, 1).Value = $"Paciente: {paciente.PacienteNombre} | ASA: {hoja.Asa} | Inicio: {hoja.HoraInicio} | Fin: {hoja.HoraFin} | Balance: {hoja.BalanceTotal:N0} ml";
        ws.Range(2, 1, 2, 17).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        ws.Cell(4, 1).Value = "Parámetro / Agente";
        for (int i = 0; i < 16; i++)
            ws.Cell(4, 2 + i).Value = hoja.SlotsTiempo[i].HoraLabel;
        ws.Range(4, 1, 4, 17).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#E2E8F0"));

        int row = 5;
        void WriteRow(string label, Func<SlotGraficaAnestesiaDto, object?> getter)
        {
            ws.Cell(row, 1).Value = label;
            for (int i = 0; i < 16; i++)
                ws.Cell(row, 2 + i).Value = getter(hoja.SlotsTiempo[i])?.ToString() ?? "";
            row++;
        }

        WriteRow("Frecuencia Cardíaca (lpm)", s => s.FrecuenciaCardiaca);
        WriteRow("Presión Sistólica (mmHg)", s => s.PresionSistolica);
        WriteRow("Presión Diastólica (mmHg)", s => s.PresionDiastolica);
        WriteRow("TAM (mmHg)", s => s.TensionArterialMedia);
        WriteRow("SpO2 (%)", s => s.O2L);
        WriteRow("EtCO2 (mmHg)", s => s.EtCO2);
        WriteRow("Temperatura (°C)", s => s.Temperatura);

        for (int a = 0; a < 15; a++)
        {
            int idx = a;
            WriteRow(hoja.NombresAgentes[idx], s => s.ValoresAgentes[idx]);
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 7. PROTOCOLO QUIRÚRGICO (PDF - Reemplaza vt_reporteProtocolo.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarProtocoloQuirurgicoPdfAsync(PacienteHeaderDto paciente, ProtocoloQuirurgicoCompletoDto prot)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)prot.IdOrden), ("NHCL", (int?)prot.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-PROTOCOLO|ORDEN:{Numero("ORDEN", prot.IdOrden)}|NHCL:{Numero("NHCL", prot.Nhcl)}|FECHA:{prot.Fecha:yyyyMMdd}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"PROTOCOLO OPERATORIO Y CHEQUEO DE CIRUGÍA | FECHA: {prot.Fecha:yyyy-MM-dd}").Bold().FontSize(10);
                        });
                        row.ConstantItem(46).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", prot.IdOrden)} | NHCL: {Numero("NHCL", prot.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie} - {paciente.Raza})");
                        r.RelativeItem().Text($"Tipo Cirugía: {prot.TipoCirugia} | Sala #{prot.Sala}");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(3).Text("1. EQUIPO QUIRÚRGICO INTERVINIENTE").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(2.5f); c.RelativeColumn(2f); c.RelativeColumn(1f); });
                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(3).Text("Profesional").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(3).Text("Función Quirúrgica").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(3).AlignCenter().Text("Principal").Bold();
                        });
                        foreach (var m in prot.Equipo)
                        {
                            string profesional = m.NombreProfesional;
                            if (m.EsExterno)
                            {
                                profesional += " (Externo";
                                if (!string.IsNullOrWhiteSpace(m.Cedula))
                                {
                                    profesional += $" - C.I.: {m.Cedula}";
                                }
                                profesional += ")";
                            }
                            t.Cell().Border(0.5f).Padding(3).Text(profesional);
                            t.Cell().Border(0.5f).Padding(3).Text(m.RolFuncion);
                            t.Cell().Border(0.5f).Padding(3).AlignCenter().Text(m.Principal ? "SÍ" : "NO");
                        }
                    });

                    col.Item().PaddingTop(8).PaddingBottom(3).Text("2. DESCRIPCIÓN DEL ACTO QUIRÚRGICO").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(1.2f); c.RelativeColumn(3.5f); });
                        void RowProt(string k, string v)
                        {
                            t.Cell().Border(0.5f).Background(Colors.Grey.Lighten4).Padding(4).Text(k).Bold();
                            t.Cell().Border(0.5f).Padding(4).Text(v ?? "");
                        }
                        string horarioStr = "No registrado";
                        if (!string.IsNullOrWhiteSpace(prot.HoraInicio) || !string.IsNullOrWhiteSpace(prot.HoraFin))
                        {
                            horarioStr = $"Inicio: {(string.IsNullOrWhiteSpace(prot.HoraInicio) ? "--:--" : prot.HoraInicio)} | Fin: {(string.IsNullOrWhiteSpace(prot.HoraFin) ? "--:--" : prot.HoraFin)}";
                            if (prot.DuracionMinutos > 0)
                            {
                                int durH = prot.DuracionMinutos / 60;
                                int durM = prot.DuracionMinutos % 60;
                                horarioStr += $" (Duración: {durH}h {durM}m)";
                            }
                        }
                        RowProt("Horario y Duración", horarioStr);
                        RowProt("Procedimiento Principal", prot.Principal);
                        RowProt("Diéresis / Incisión", prot.Incision);
                        RowProt("Hallazgos Quirúrgicos", prot.Hallazgos);
                        RowProt("Técnica / Procedimiento", prot.ProcedimientoQuir);
                        RowProt("Síntesis / Cierre", prot.Sintesis);
                        RowProt("Complicaciones", prot.Complicaciones);
                        RowProt("Sangrado Estimado /uestras", $"Sangrado: {prot.Sangrado} ml | Muestra Histopatológica: {prot.Muestra} | Drenajes: {prot.Drenaje}");
                    });

                    col.Item().PaddingTop(8).PaddingBottom(3).Text("3. CHEQUEO DE ENFERMERÍA QUIRÚRGICA Y CONTEO DE TEXTILES").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Border(0.5f).Padding(5).Column(c =>
                    {
                        c.Item().Text($"Posición: {prot.Posicion} | Piel: {prot.CondicionPiel} | Antisepsia: {prot.Lavado} | Electrobisturí: {prot.UnidadElectro}");
                        c.Item().Text($"Gasas Iniciales: {prot.GasasIniciales} | Gasas Adicionales: {prot.GasasAdicionales} | Recuento Final: {prot.GasasRecuentoFinal} | Compresas: {prot.Compresas}").Bold();
                        c.Item().Text($"Clasificación Herida: {prot.CasoContaminado} | Transferido a: {prot.TransferidoA}");
                    });
                });

                page.Footer().AlignCenter().Text("e-ForVets — Protocolo Operatorio");
            });
        }).GeneratePdf();
    }

    // ========================================================================
    // 8. SALA DE RECUPERACIÓN POST-ANESTÉSICA (PDF - Reemplaza vt_reporteRecuperacion.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarRecuperacionPdfAsync(
        PacienteHeaderDto paciente,
        List<RecuperacionSignoVitalDto> signos,
        PostOperatorioChecklistDto post,
        List<LiquidoRecuperacionDto> ing,
        List<LiquidoRecuperacionDto> egr,
        List<ObservacionRecuperacionDto> obs)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-RECUPERACION|ORDEN:{Numero("ORDEN", paciente.OrdenAtencionId)}|NHCL:{Numero("NHCL", paciente.Nhcl)}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(18);
                page.DefaultTextStyle(x => x.FontSize(8f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"SALA DE RECUPERACIÓN POST-ANESTÉSICA Y ENTREGA DE PACIENTE").Bold().FontSize(9.5f);
                        });
                        row.ConstantItem(42).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(3).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(4).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: {Numero("ORDEN", paciente.OrdenAtencionId)} | NHCL: {Numero("NHCL", paciente.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie})");
                        r.RelativeItem().Text($"Destino Alta Recup.: {post.Destino} ({post.FechaHoraSalida:yyyy-MM-dd HH:mm})");
                    });
                });

                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(2).Text("1. MONITORIZACIÓN DE SIGNOS VITALES EN RECUPERACIÓN").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(2f);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).Text("Hora").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("Pulso").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("PA (S/D)").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("PAM").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("FR").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("Temp °C").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).AlignCenter().Text("SpO2 %").Bold();
                            h.Cell().Border(0.5f).Background(Colors.Indigo.Lighten4).Padding(2).Text("Responsable").Bold();
                        });
                        foreach (var s in signos)
                        {
                            t.Cell().Border(0.5f).Padding(2).Text($"{s.Fecha:dd/MM} {s.Hora}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.Pulso}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.Sistolica}/{s.Diastolica}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.PresionMedia}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.Respiracion}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.Temperatura:N1}");
                            t.Cell().Border(0.5f).Padding(2).AlignCenter().Text($"{s.Saturacion}%");
                            t.Cell().Border(0.5f).Padding(2).Text(s.NombreUsuario);
                        }
                    });

                    col.Item().PaddingTop(6).PaddingBottom(2).Text("2. CHECKLIST DE ENTREGA POST-OPERATORIA").Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Border(0.5f).Padding(4).Column(c =>
                    {
                        c.Item().Text($"Indicaciones Médicas: {post.Ind} ({post.ObsInd}) | Signos Vitales Estables: {post.Sig} ({post.ObsSig})");
                        c.Item().Text($"Apósitos / Herida: {post.Apo} ({post.ObsApo}) | Líquidos Parenterales: {post.Liq} ({post.ObsLiq})");
                        c.Item().Text($"Sonda Vesical: {post.Son} ({post.ObsSon}) | Drenajes: {post.Drenes} ({post.ObsDrenes}) | SNG: {post.Sng} ({post.ObsSng})");
                    });

                    col.Item().PaddingTop(6).PaddingBottom(2).Text("3. NOTAS DE EVOLUCIÓN EN RECUPERACIÓN").Bold().FontColor(Colors.Blue.Darken3);
                    foreach (var n in obs)
                    {
                        col.Item().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2)
                            .Text($"[{n.Fecha:dd/MM/yyyy} {n.Hora}] ({n.NombreUsuario}): {n.Observacion}");
                    }
                });

                page.Footer().AlignCenter().Text("e-ForVets — Sala de Recuperación Post-Anestésica");
            });
        }).GeneratePdf();
    }
    // ========================================================================
    // 9. FICHA MÉDICA / HISTORIA CLÍNICA SOAP (PDF - Estándar Ecuador / AGROCALIDAD)
    // ========================================================================
    public async Task<byte[]> GenerarFichaMedicaPdfAsync(
        PacienteHeaderDto paciente,
        FichaMedicaCompletaDto ficha,
        List<DiagnosticoCie10Dto> diagnosticos,
        List<RecetaMedicamentoItemDto> receta,
        FichaMedicaPdfExtras? extras = null)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)ficha.MedOrden), ("NHCL", (int?)ficha.MedNhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-FICHAMEDICA|ORDEN:{Numero("ORDEN", ficha.MedOrden)}|NHCL:{Numero("NHCL", ficha.MedNhcl)}|FECHA:{ficha.MedFecha:yyyyMMdd}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                ComponerPaginaFichaMedica(page, identidad, paciente, ficha, diagnosticos, receta, qrBytes, Numero, "HISTORIA CLÍNICA VETERINARIA — ANAMNESIS", extras);
            });
        }).GeneratePdf();
    }

    private static void ComponerPaginaFichaMedica(
        PageDescriptor page,
        IdentidadDocumento identidad,
        PacienteHeaderDto paciente,
        FichaMedicaCompletaDto ficha,
        List<DiagnosticoCie10Dto> diagnosticos,
        List<RecetaMedicamentoItemDto> receta,
        byte[] qrBytes,
        Func<string, int?, string> Numero,
        string? etiquetaDocumento = null,
        FichaMedicaPdfExtras? extras = null)
    {
        page.Size(PageSizes.A4);
        page.Margin(18);
        page.DefaultTextStyle(x => x.FontSize(8f).FontFamily("Lato"));

        const string azulPrimario = "#0F3D75";
        const string azulSuave = "#EEF4FB";
        const string azulBorde = "#BFD4EC";
        const string grisFondo = "#F7F9FC";
        const string grisBorde = "#D7DFEA";

        var medicoNombre = !string.IsNullOrWhiteSpace(ficha.UserNombre)
            ? ficha.UserNombre
            : (!string.IsNullOrWhiteSpace(ficha.NombreMedico) ? ficha.NombreMedico : paciente.MedicoResponsable);
        if (string.IsNullOrWhiteSpace(medicoNombre)) medicoNombre = "Médico Veterinario Tratante";

        var especialidad = !string.IsNullOrWhiteSpace(ficha.Especialidad)
            ? ficha.Especialidad
            : paciente.MedicoEspecialidad;

        var esterilizadoTexto = string.Equals(ficha.Esterilizado?.Trim(), "S", StringComparison.OrdinalIgnoreCase)
            ? "Sí"
            : "No";

        static void AddSectionHeader(ColumnDescriptor col, string titulo, string? subtitulo = null)
        {
            col.Item().PaddingTop(6).PaddingBottom(2).BorderBottom(1.2f).BorderColor(azulPrimario).PaddingBottom(2).Row(r =>
            {
                r.RelativeItem().Text(titulo).Bold().FontSize(8.6f).FontColor(azulPrimario);
                if (!string.IsNullOrWhiteSpace(subtitulo))
                {
                    r.AutoItem().AlignBottom().Text(subtitulo).FontSize(6.8f).FontColor(Colors.Grey.Darken1);
                }
            });
        }

        page.Header().Column(header =>
        {
            AgregarIdentidad(header, identidad);
            // Barra superior institucional con acento lateral
            header.Item().BorderLeft(3.5f).BorderColor(azulPrimario).PaddingLeft(8).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("HISTORIA CLÍNICA VETERINARIA ELECTRÓNICA · TRAZABILIDAD CLÍNICA Y SANITARIA (ECUADOR)")
                        .FontSize(7.2f).FontColor(Colors.Grey.Darken1);

                    c.Item().PaddingTop(3).Row(badgeRow =>
                    {
                        badgeRow.AutoItem().Background(azulPrimario).PaddingHorizontal(6).PaddingVertical(2)
                            .Text(etiquetaDocumento ?? "HISTORIA CLÍNICA VETERINARIA — ANAMNESIS")
                            .Bold().FontSize(7.5f).FontColor(Colors.White);

                        var modalidad = string.IsNullOrWhiteSpace(ficha.MedTipoConsulta) ? "CONSULTA EXTERNA" : ficha.MedTipoConsulta.Trim().ToUpper();
                        badgeRow.AutoItem().PaddingLeft(5).Background(azulSuave).Border(0.5f).BorderColor(azulBorde).PaddingHorizontal(6).PaddingVertical(2)
                            .Text($"MODALIDAD: {modalidad}")
                            .Bold().FontSize(7.2f).FontColor(azulPrimario);

                        if (!string.IsNullOrWhiteSpace(extras?.Sucursal))
                        {
                            badgeRow.AutoItem().PaddingLeft(5).Background(grisFondo).Border(0.5f).BorderColor(grisBorde).PaddingHorizontal(6).PaddingVertical(2)
                                .Text($"SUCURSAL: {extras.Sucursal.Trim().ToUpper()}")
                                .Bold().FontSize(7.2f).FontColor(Colors.Grey.Darken3);
                        }
                    });
                });

                row.ConstantItem(52).AlignRight().Column(colQr =>
                {
                    colQr.Item().Border(0.5f).BorderColor(grisBorde).Padding(2).Image(qrBytes);
                    colQr.Item().AlignCenter().Text($"ORDEN #{Numero("ORDEN", ficha.MedOrden)}").Bold().FontSize(6.4f).FontColor(Colors.Grey.Darken2);
                });
            });

            // Tarjeta de Identificación Completa (Estándar Ecuador / AGROCALIDAD)
            header.Item().PaddingTop(4).Background(azulSuave).Border(0.6f).BorderColor(azulBorde).Padding(5).Row(r =>
            {
                // Columna 1: Identificación del Paciente
                r.RelativeItem(2.3f).PaddingRight(6).Column(c =>
                {
                    c.Item().Text("IDENTIFICACIÓN DEL PACIENTE").Bold().FontSize(7.2f).FontColor(azulPrimario);
                    c.Item().Text(t =>
                    {
                        t.Span(paciente.PacienteNombre).Bold().FontSize(8.8f).FontColor(Colors.Grey.Darken4);
                        t.Span($"  (NHCL #{Numero("NHCL", paciente.Nhcl)})").Bold().FontSize(7.6f).FontColor(azulPrimario);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Especie / Raza: ").Bold().FontSize(7.3f);
                        t.Span($"{paciente.Especie} / {paciente.Raza}").FontSize(7.3f);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Sexo / Edad: ").Bold().FontSize(7.3f);
                        var fecNac = paciente.FechaNacimiento.HasValue ? $" (Nac. {paciente.FechaNacimiento:dd/MM/yyyy})" : "";
                        t.Span($"{paciente.Sexo} / {paciente.EdadTexto}{fecNac}").FontSize(7.3f);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Esterilizado: ").Bold().FontSize(7.3f);
                        t.Span(esterilizadoTexto).FontSize(7.3f);
                        t.Span("  |  Temperamento: ").Bold().FontSize(7.3f);
                        t.Span(string.IsNullOrWhiteSpace(ficha.Temperamento) ? "Tranquilo" : ficha.Temperamento).FontSize(7.3f);
                    });
                });

                // Columna 2: Tutor / Propietario
                r.RelativeItem(1.9f).BorderLeft(0.5f).BorderColor(azulBorde).PaddingHorizontal(6).Column(c =>
                {
                    c.Item().Text("TUTOR / PROPIETARIO").Bold().FontSize(7.2f).FontColor(azulPrimario);
                    c.Item().Text(string.IsNullOrWhiteSpace(paciente.ClienteNombre) ? paciente.PropietarioNombre : paciente.ClienteNombre)
                        .Bold().FontSize(8f).FontColor(Colors.Grey.Darken4);
                    c.Item().Text(t =>
                    {
                        t.Span("Cédula / RUC: ").Bold().FontSize(7.3f);
                        t.Span(string.IsNullOrWhiteSpace(paciente.ClienteCedula) ? "Sin registrar" : paciente.ClienteCedula).FontSize(7.3f);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Origen / Procedencia: ").Bold().FontSize(7.3f);
                        t.Span(string.IsNullOrWhiteSpace(paciente.Origen) ? "Doméstico" : paciente.Origen).FontSize(7.3f);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Orden de Atención: ").Bold().FontSize(7.3f);
                        t.Span($"#{Numero("ORDEN", ficha.MedOrden)}").Bold().FontSize(7.3f);
                    });
                });

                // Columna 3: Médico Responsable & Atención
                r.RelativeItem(1.9f).BorderLeft(0.5f).BorderColor(azulBorde).PaddingLeft(6).Column(c =>
                {
                    c.Item().Text("MÉDICO VETERINARIO TRATANTE").Bold().FontSize(7.2f).FontColor(azulPrimario);
                    c.Item().Text(medicoNombre).Bold().FontSize(8f).FontColor(Colors.Grey.Darken4);
                    if (!string.IsNullOrWhiteSpace(especialidad))
                    {
                        c.Item().Text(t =>
                        {
                            t.Span("Especialidad: ").Bold().FontSize(7.3f);
                            t.Span(especialidad).FontSize(7.3f);
                        });
                    }
                    c.Item().Text(t =>
                    {
                        t.Span("Fecha Atención: ").Bold().FontSize(7.3f);
                        t.Span($"{ficha.MedFecha:dd/MM/yyyy HH:mm}").FontSize(7.3f);
                    });
                    c.Item().Text(t =>
                    {
                        t.Span("Pronóstico: ").Bold().FontSize(7.3f);
                        t.Span(string.IsNullOrWhiteSpace(ficha.MedPronostico) ? "Favorable" : ficha.MedPronostico)
                            .Bold().FontSize(7.3f).FontColor(Colors.Green.Darken3);
                    });
                });
            });
        });

        page.Content().PaddingTop(3).Column(col =>
        {
            // ====================================================================
            // 1. CONSTANTES FISIOLÓGICAS Y EXAMEN FÍSICO SEGMENTARIO
            // ====================================================================
            AddSectionHeader(col, "1. CONSTANTES FISIOLÓGICAS Y EXAMEN FÍSICO SEGMENTARIO", "Triaje y valoración clínica");

            col.Item().PaddingTop(2).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                    c.RelativeColumn();
                });

                void AddVitalTile(string label, string valor, string unidad)
                {
                    t.Cell().Background(grisFondo).Border(0.5f).BorderColor(azulBorde).Padding(3).Column(cell =>
                    {
                        cell.Item().AlignCenter().Text(label).Bold().FontSize(6f).FontColor(Colors.Grey.Darken2);
                        cell.Item().AlignCenter().Text(tText =>
                        {
                            tText.Span(valor).Bold().FontSize(8.5f).FontColor(azulPrimario);
                            if (!string.IsNullOrWhiteSpace(unidad))
                            {
                                tText.Span($" {unidad}").FontSize(6.4f).FontColor(Colors.Grey.Darken2);
                            }
                        });
                    });
                }

                AddVitalTile("PESO", ficha.Peso > 0 ? ficha.Peso.ToString("N2") : "---", "kg");
                AddVitalTile("TEMPERATURA", ficha.Temperatura > 0 ? ficha.Temperatura.ToString("N1") : "---", "°C");
                AddVitalTile("F. CARDÍACA", ficha.FrecuenciaCardiaca > 0 ? ficha.FrecuenciaCardiaca.ToString("N0") : "---", "lpm");
                AddVitalTile("F. RESPIRAT.", ficha.FrecuenciaRespiratoria > 0 ? ficha.FrecuenciaRespiratoria.ToString("N0") : "---", "rpm");
                AddVitalTile("T.LL. CAPILAR", ficha.TiempoLlenadoCapilar > 0 ? ficha.TiempoLlenadoCapilar.ToString() : "---", "seg");
                AddVitalTile("DESHIDRAT.", $"{ficha.Deshidratacion}", "%");
                AddVitalTile("COND. CORP.", $"{ficha.IndiceCondicionCorporal}", "/9");
            });

            // Examen Físico Segmentario
            col.Item().PaddingTop(3).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(86);
                    c.RelativeColumn();
                    c.ConstantColumn(90);
                    c.RelativeColumn();
                });

                void AddExamRow(string k1, string v1, string k2, string v2)
                {
                    t.Cell().Background(grisFondo).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(k1).Bold().FontSize(7f).FontColor(Colors.Grey.Darken3);
                    t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(string.IsNullOrWhiteSpace(v1) ? "Normal / Sin hallazgos" : v1).FontSize(7.2f);
                    t.Cell().Background(grisFondo).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(k2).Bold().FontSize(7f).FontColor(Colors.Grey.Darken3);
                    t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(string.IsNullOrWhiteSpace(v2) ? "Normal / Sin hallazgos" : v2).FontSize(7.2f);
                }

                AddExamRow("Mucosas:", ficha.Mucosas, "Reflejo Tusígeno:", ficha.ReflejoTusigeno);
                AddExamRow("Auscultación:", ficha.Auscultacion, "Palpación Abdominal:", ficha.PalpacionAbdominal);
                AddExamRow("Linfonodos:", ficha.Linfonodos, "Cavidad Oral:", ficha.CavidadOral);
                var detalleTiroides = string.IsNullOrWhiteSpace(ficha.Otros)
                    ? $"{ficha.PalpacionTiroides} · {ficha.Cp}"
                    : $"{ficha.PalpacionTiroides} · {ficha.Cp} · {ficha.Otros}";
                AddExamRow("Piel y Anexos:", ficha.PielYAnexos, "Tiroides / CP / Otros:", detalleTiroides);
            });

            // ====================================================================
            // 2. ANAMNESIS Y EVALUACIÓN CLÍNICA SOAP
            // ====================================================================
            AddSectionHeader(col, "2. ANAMNESIS Y EVALUACIÓN CLÍNICA ORIENTADA A PROBLEMAS");

            // Caja destacada de Motivo de Consulta
            col.Item().PaddingTop(2).Background(azulSuave).Border(0.6f).BorderColor(azulBorde).Padding(4).Row(r =>
            {
                r.AutoItem().Text("MOTIVO DE LA CONSULTA: ").Bold().FontSize(7.5f).FontColor(azulPrimario);
                r.RelativeItem().Text(string.IsNullOrWhiteSpace(ficha.MedMotivo) ? "Consulta médica veterinaria" : ficha.MedMotivo)
                    .Bold().FontSize(8f).FontColor(Colors.Grey.Darken4);
            });

            // Tabla SOAP
            col.Item().PaddingTop(2).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(118);
                    c.RelativeColumn();
                });

                void AddSoapRow(string label, string valor, bool isSoapMain = false)
                {
                    var bgHeader = isSoapMain ? azulSuave : grisFondo;
                    var textHeaderColor = isSoapMain ? azulPrimario : "#374151";

                    t.Cell().Background(bgHeader).Border(0.5f).BorderColor(grisBorde).Padding(3)
                        .Text(label).Bold().FontSize(7.1f).FontColor(textHeaderColor);

                    t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(3)
                        .Text(string.IsNullOrWhiteSpace(valor) ? "—" : valor).FontSize(7.4f);
                }

                AddSoapRow("[S] SUBJETIVO / ANAMNESIS", ficha.MedAnamnesis, true);
                if (!string.IsNullOrWhiteSpace(ficha.MedAntecedente))
                    AddSoapRow("ANTECEDENTES (FICHA)", ficha.MedAntecedente);
                AddSoapRow("[O] OBJETIVO / HALLAZGOS", ficha.MedObjetivo, true);
                AddSoapRow("[A] ANÁLISIS / EVALUACIÓN", ficha.MedAnalisis, true);
                AddSoapRow("[P] PLAN DIAGNÓSTICO", ficha.MedPlan, true);
                AddSoapRow("PLAN TERAPÉUTICO", ficha.Tratamiento);
                if (!string.IsNullOrWhiteSpace(ficha.MedApuntes))
                    AddSoapRow("APUNTES CLÍNICOS", ficha.MedApuntes);

                var recomendaciones = string.IsNullOrWhiteSpace(ficha.ObservacionesYRecomendaciones)
                    ? "—"
                    : ficha.ObservacionesYRecomendaciones;
                var flags = new List<string>();
                if (string.Equals(ficha.RequiereCirugia?.Trim(), "S", StringComparison.OrdinalIgnoreCase))
                    flags.Add("Requiere Cirugía");
                if (ficha.RequiereHospitalizacion)
                    flags.Add("Requiere Hospitalización");
                if (ficha.MedFechaControl.HasValue)
                    flags.Add($"Próx. Control Sugerido: {ficha.MedFechaControl:dd/MM/yyyy}");
                if (flags.Count > 0)
                    recomendaciones = $"{recomendaciones}\n• {string.Join("  |  ", flags)}";

                AddSoapRow("RECOMENDACIONES / ALTA", recomendaciones);
            });

            // ====================================================================
            // 3. DIAGNÓSTICOS CLÍNICOS CODIFICADOS (CIE-10)
            // ====================================================================
            AddSectionHeader(col, "3. DIAGNÓSTICOS CLÍNICOS CODIFICADOS");

            if (diagnosticos != null && diagnosticos.Any())
            {
                col.Item().PaddingTop(2).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(55);
                        c.RelativeColumn(3f);
                        c.ConstantColumn(75);
                        c.RelativeColumn(3.5f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).AlignCenter().Text("CÓDIGO").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).Text("DIAGNÓSTICO").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).AlignCenter().Text("TIPO").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).Text("OBSERVACIONES / HALLAZGOS").Bold().FontSize(6.9f).FontColor(Colors.White);
                    });

                    int idx = 0;
                    foreach (var d in diagnosticos)
                    {
                        var rowBg = idx++ % 2 == 1 ? grisFondo : "#FFFFFF";
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).AlignCenter().Text($"[{d.CodigoDiag}]").Bold().FontSize(7.2f).FontColor(azulPrimario);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(d.NombreCie10).Bold().FontSize(7.4f);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).AlignCenter().Text(d.TipoDiag).FontSize(7.1f);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(string.IsNullOrWhiteSpace(d.DescripcionObservacion) ? "—" : d.DescripcionObservacion).FontSize(7.1f);
                    }
                });
            }
            else
            {
                col.Item().PaddingTop(2).Border(0.5f).BorderColor(grisBorde).Padding(3).Text("Sin diagnósticos codificados registrados en esta atención.").Italic().FontSize(7.2f).FontColor(Colors.Grey.Darken1);
            }

            // ====================================================================
            // 4. PLAN FARMACOLÓGICO / RECETA MÉDICA
            // ====================================================================
            AddSectionHeader(col, "4. PLAN FARMACOLÓGICO / PRESCRIPCIÓN MÉDICA");

            if (receta != null && receta.Any())
            {
                col.Item().PaddingTop(2).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(3f);
                        c.ConstantColumn(45);
                        c.ConstantColumn(42);
                        c.RelativeColumn(4.2f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).Text("MEDICAMENTO / INSUMO").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).AlignCenter().Text("TIPO").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).AlignCenter().Text("CANT.").Bold().FontSize(6.9f).FontColor(Colors.White);
                        h.Cell().Background(azulPrimario).Border(0.5f).BorderColor(azulPrimario).Padding(3).Text("INDICACIONES / POSOLOGÍA / DURACIÓN").Bold().FontSize(6.9f).FontColor(Colors.White);
                    });

                    int idx = 0;
                    foreach (var m in receta)
                    {
                        var rowBg = idx++ % 2 == 1 ? grisFondo : "#FFFFFF";
                        var tipoLabel = string.Equals(m.Tipo?.Trim(), "I", StringComparison.OrdinalIgnoreCase) ? "Insumo" : "Receta";
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(m.Descripcionamento).Bold().FontSize(7.4f);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).AlignCenter().Text(tipoLabel).FontSize(7f);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).AlignCenter().Text($"{m.Cantidad:N0}").Bold().FontSize(7.4f);
                        t.Cell().Background(rowBg).Border(0.5f).BorderColor(grisBorde).Padding(2.5f).Text(string.IsNullOrWhiteSpace(m.Indicaciones) ? "Según prescripción médica" : m.Indicaciones).FontSize(7.1f);
                    }
                });
            }
            else
            {
                col.Item().PaddingTop(2).Border(0.5f).BorderColor(grisBorde).Padding(3).Text("No se registraron medicamentos ambulatorios prescritos en esta atención.").Italic().FontSize(7.2f).FontColor(Colors.Grey.Darken1);
            }

            if (!string.IsNullOrWhiteSpace(ficha.IndicacionesGeneralesReceta))
            {
                col.Item().PaddingTop(2).Background(grisFondo).Border(0.5f).BorderColor(grisBorde).Padding(3.5f).Text(t =>
                {
                    t.Span("Indicaciones Generales de Receta: ").Bold().FontSize(7.2f).FontColor(azulPrimario);
                    t.Span(ficha.IndicacionesGeneralesReceta).FontSize(7.2f);
                });
            }

            // ====================================================================
            // 5. SERVICIOS MÉDICOS Y PROCEDIMIENTOS ORDENADOS (SI EXISTEN)
            // ====================================================================
            bool tieneLab = extras?.OrdenesLab is { Count: > 0 };
            bool tieneImg = extras?.OrdenesImagen is { Count: > 0 };
            bool tieneFisio = extras?.OrdenesFisio is { Count: > 0 };
            bool tieneProc = extras?.ProcedimientosTriaje is { Count: > 0 };

            if (tieneLab || tieneImg || tieneFisio || tieneProc)
            {
                AddSectionHeader(col, "5. EXÁMENES COMPLEMENTARIOS, SERVICIOS Y PROCEDIMIENTOS");

                if (tieneProc)
                {
                    col.Item().PaddingTop(2).Text("Procedimientos de Atención / Triaje").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.5f);
                            c.ConstantColumn(40);
                            c.RelativeColumn(3f);
                            c.ConstantColumn(70);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("PROCEDIMIENTO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("CANT.").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("OBSERVACIONES").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("ESTADO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var p in extras!.ProcedimientosTriaje!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(p.Descripcion).FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{p.Cantidad}").FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(p.Observaciones) ? "—" : p.Observaciones).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(string.IsNullOrWhiteSpace(p.Estado) ? "Registrado" : p.Estado).FontSize(7f);
                        }
                    });
                }

                if (tieneLab)
                {
                    col.Item().PaddingTop(3).Text("Órdenes de Laboratorio Clínico").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.3f);
                            c.ConstantColumn(60);
                            c.ConstantColumn(40);
                            c.RelativeColumn(2.7f);
                            c.ConstantColumn(70);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("PRUEBA / EXAMEN").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("PRIORIDAD").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("CANT.").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("OBSERVACIONES").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("ESTADO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var lab in extras!.OrdenesLab!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(lab.DescripcionExamen).FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(lab.Prioridad).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{lab.Cantidad}").FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(lab.Observaciones) ? "—" : lab.Observaciones).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(lab.Estado).FontSize(7f);
                        }
                    });
                }

                if (tieneImg)
                {
                    col.Item().PaddingTop(3).Text("Órdenes de Imagenología (RX / Ecografía)").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.5f);
                            c.ConstantColumn(40);
                            c.RelativeColumn(3f);
                            c.ConstantColumn(70);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("ESTUDIO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("CANT.").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("PROYECCIONES / OBS.").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("ESTADO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var img in extras!.OrdenesImagen!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(img.DescripcionEstudio).FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{img.Cantidad}").FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(img.Observaciones) ? "—" : img.Observaciones).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(img.Estado).FontSize(7f);
                        }
                    });
                }

                if (tieneFisio)
                {
                    col.Item().PaddingTop(3).Text("Órdenes de Fisioterapia y Rehabilitación").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3.5f);
                            c.ConstantColumn(45);
                            c.RelativeColumn(3.5f);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("SERVICIO DE FISIOTERAPIA").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("CANT.").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("OBSERVACIONES DEL TRATAMIENTO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var fis in extras!.OrdenesFisio!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(fis.Descripcion).FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{fis.Cantidad:N0}").FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(fis.Observaciones) ? "—" : fis.Observaciones).FontSize(7f);
                        }
                    });
                }
            }

            // ====================================================================
            // 6. ANTECEDENTES CLÍNICOS Y CARNET DE VACUNACIÓN (CONTROL SANITARIO)
            // ====================================================================
            bool tieneAnt = extras?.Antecedentes is { Count: > 0 };
            bool tieneVac = extras?.Vacunas is { Count: > 0 };

            if (tieneAnt || tieneVac)
            {
                AddSectionHeader(col, "6. ANTECEDENTES CLÍNICOS Y CARNET DE VACUNACIÓN", "Control sanitario y epidemiológico");

                if (tieneAnt)
                {
                    col.Item().PaddingTop(2).Text("Antecedentes Patológicos, Quirúrgicos y Hábitos").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(58);
                            c.RelativeColumn(3.4f);
                            c.RelativeColumn(1.8f);
                            c.RelativeColumn(1.8f);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("FECHA").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("DESCRIPCIÓN").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("ALIMENTACIÓN").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("CONTACTO / HÁBITAT").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var ant in extras!.Antecedentes!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{ant.Fecha:dd/MM/yyyy}").FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(ant.Descripcion).FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(ant.Alimentacion) ? "—" : ant.Alimentacion).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(ant.ContactoMascotas) ? "—" : ant.ContactoMascotas).FontSize(7f);
                        }
                    });
                }

                if (tieneVac)
                {
                    col.Item().PaddingTop(3).Text("Carnet de Vacunación e Inmunizaciones").Bold().FontSize(7.5f).FontColor(azulPrimario);
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(58);
                            c.RelativeColumn(2.6f);
                            c.ConstantColumn(75);
                            c.ConstantColumn(65);
                            c.RelativeColumn(2.4f);
                        });
                        t.Header(h =>
                        {
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("APLICACIÓN").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("BIOLÓGICO / VACUNA").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("TIPO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).AlignCenter().Text("PRÓX. REFUERZO").Bold().FontSize(6.8f).FontColor(azulPrimario);
                            h.Cell().Background(azulSuave).Border(0.5f).BorderColor(azulBorde).Padding(2).Text("OBSERVACIONES").Bold().FontSize(6.8f).FontColor(azulPrimario);
                        });
                        foreach (var vac in extras!.Vacunas!)
                        {
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text($"{vac.Fecha:dd/MM/yyyy}").FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(vac.NombreVacuna).Bold().FontSize(7.1f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(string.IsNullOrWhiteSpace(vac.Tipo) ? "Vacunación" : vac.Tipo).FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).AlignCenter().Text(vac.FechaRevacunacion.HasValue ? $"{vac.FechaRevacunacion:dd/MM/yyyy}" : "—").FontSize(7f);
                            t.Cell().Border(0.5f).BorderColor(grisBorde).Padding(2).Text(string.IsNullOrWhiteSpace(vac.ObservacionVacuna) ? "—" : vac.ObservacionVacuna).FontSize(7f);
                        }
                    });
                }
            }

            // ====================================================================
            // 7. VALIDACIÓN Y FIRMA DEL MÉDICO VETERINARIO (NORMATIVA ECUADOR)
            // ====================================================================
            col.Item().ShowEntire().PaddingTop(10).Row(r =>
            {
                r.RelativeItem(1.4f).Background(grisFondo).Border(0.5f).BorderColor(grisBorde).Padding(5).Column(c =>
                {
                    c.Item().Text("VALIDEZ CLÍNICA, SANITARIA Y LEGAL:").Bold().FontSize(6.8f).FontColor(azulPrimario);
                    c.Item().Text("Expediente clínico electrónico emitido en cumplimiento de las normas de control sanitario veterinario en Ecuador (AGROCALIDAD) y trazabilidad médica. Documento válido para auditorías sanitarias, coberturas de seguros y peritajes.").FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(2).Text($"VERIFICACIÓN: ORDEN #{Numero("ORDEN", ficha.MedOrden)} | NHCL #{Numero("NHCL", ficha.MedNhcl)} | e-ForVets").Bold().FontSize(6.2f).FontColor(Colors.Grey.Darken2);
                });

                r.ConstantItem(25);

                r.RelativeItem(1f).Column(c =>
                {
                    c.Item().Height(26);
                    c.Item().BorderTop(0.9f).BorderColor(Colors.Grey.Darken2).PaddingTop(2).AlignCenter().Text(medicoNombre).Bold().FontSize(7.8f).FontColor(Colors.Grey.Darken4);
                    c.Item().AlignCenter().Text("Médico Veterinario Tratante").FontSize(7f).FontColor(Colors.Grey.Darken2);
                    var regInfo = !string.IsNullOrWhiteSpace(paciente.MedicoCedula)
                        ? $"C.I. / Reg. SENESCYT: {paciente.MedicoCedula} · Firma y Sello"
                        : "Reg. SENESCYT / Firma y Sello Profesional";
                    c.Item().AlignCenter().Text(regInfo).Italic().FontSize(6.4f).FontColor(Colors.Grey.Darken1);
                });
            });
        });

        page.Footer().BorderTop(0.5f).BorderColor(grisBorde).PaddingTop(3).Row(r =>
        {
            r.RelativeItem().Text($"e-ForVets · Historia Clínica Veterinaria | Orden #{Numero("ORDEN", ficha.MedOrden)} | NHCL #{Numero("NHCL", paciente.Nhcl)} | Emitido: {DateTime.Now:dd/MM/yyyy HH:mm}")
                .FontSize(6.8f).FontColor(Colors.Grey.Darken1);
            r.AutoItem().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(6.8f).FontColor(Colors.Grey.Darken1));
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    }

    // ========================================================================
    // 10. RECETA MÉDICA e-ForVets (PDF - Reemplaza RptrecetaHDEV.rpt)
    // ========================================================================
    private byte[] GenerarDocumentoClinicoOrdenPdf(
        IdentidadDocumento identidad,
        Func<string, int?, string> Numero,
        PacienteHeaderDto paciente,
        string tituloDocumento,
        string? subtituloReferencia,
        string colorAcentoHex,
        List<DiagnosticoCie10Dto> diagnosticos,
        DateTime? fechaEmision,
        Action<ColumnDescriptor> renderContenido,
        bool reservarEspacioFirmaDigital = false,
        string entidadReferencia = "ORDEN")
    {
        var qrBytes = GenerarCodigoQrPng($"NUMERICA-{Numero("NHCL", paciente.Nhcl)}-{Numero(entidadReferencia, paciente.OrdenAtencionId)}|EMPRESA:{identidad.Nombre}");
        var referencia = string.IsNullOrWhiteSpace(subtituloReferencia) ? $"ORDEN #{Numero("ORDEN", paciente.OrdenAtencionId)}" : subtituloReferencia;
        var fecha = fechaEmision ?? DateTime.Now;
        var medicoNombre = string.IsNullOrWhiteSpace(paciente.MedicoResponsable) ? "Médico de Turno" : paciente.MedicoResponsable;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    col.Item().BorderBottom(1.2f).BorderColor(colorAcentoHex).PaddingBottom(6).Row(row =>
                    {
                        if (identidad.Logo is { } logo)
                            row.ConstantItem(57).AlignMiddle().PaddingRight(9).Height(45).Image(logo).FitArea();

                        row.RelativeItem().AlignMiddle().Column(c =>
                        {
                            if (!string.IsNullOrWhiteSpace(identidad.Nombre))
                                c.Item().Text(identidad.Nombre).Bold().FontSize(12).FontColor(colorAcentoHex);

                            c.Item().PaddingTop(2).Background(colorAcentoHex).PaddingHorizontal(6).PaddingVertical(2)
                                .Text($"{tituloDocumento} — {referencia}").Bold().FontSize(9).FontColor(Colors.White);
                            c.Item().PaddingTop(2).Text($"Fecha de Emisión: {fecha:yyyy-MM-dd HH:mm}").FontSize(7.8f).FontColor(Colors.Grey.Darken1);
                        });

                        row.ConstantItem(54).PaddingLeft(5).AlignRight().Column(colQr =>
                        {
                            colQr.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2).Image(qrBytes);
                            colQr.Item().AlignCenter().Text($"#{Numero(entidadReferencia, paciente.OrdenAtencionId)}").Bold().FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                        });
                    });

                    // Tarjeta unificada de Paciente, Tutor y Médico que atendió
                    col.Item().PaddingTop(6).PaddingBottom(4).Background(Colors.Blue.Lighten5).Border(0.6f).BorderColor(Colors.Blue.Lighten3).Padding(6).Row(r =>
                    {
                        r.RelativeItem(1.2f).PaddingRight(8).Column(c =>
                        {
                            c.Item().Text("DATOS DEL PACIENTE Y PROPIETARIO").Bold().FontSize(7.5f).FontColor(colorAcentoHex);
                            c.Item().Text(t =>
                            {
                                t.Span("Paciente: ").Bold();
                                t.Span($"{paciente.PacienteNombre} ({paciente.Especie} · {paciente.Sexo}) | NHCL: #{Numero("NHCL", paciente.Nhcl)}");
                            });
                            c.Item().Text(t =>
                            {
                                t.Span("Raza / Edad: ").Bold();
                                t.Span($"{paciente.Raza} · {paciente.EdadTexto}");
                            });
                            c.Item().Text(t =>
                            {
                                t.Span("Propietario: ").Bold();
                                t.Span($"{paciente.ClienteNombre} (C.I./RUC: {paciente.ClienteCedula})");
                            });
                        });

                        r.RelativeItem(1f).BorderLeft(0.5f).BorderColor(Colors.Blue.Lighten3).PaddingLeft(8).Column(c =>
                        {
                            c.Item().Text("MÉDICO QUE ATENDIÓ").Bold().FontSize(7.5f).FontColor(colorAcentoHex);
                            c.Item().Text(t =>
                            {
                                t.Span("Doctor(a): ").Bold();
                                t.Span(medicoNombre);
                            });
                            if (!string.IsNullOrWhiteSpace(paciente.MedicoEspecialidad))
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("Especialidad: ").Bold();
                                    t.Span(paciente.MedicoEspecialidad);
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(paciente.MedicoCedula))
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("C.I. / Registro: ").Bold();
                                    t.Span(paciente.MedicoCedula);
                                });
                            }
                            var contacto = new List<string>();
                            if (!string.IsNullOrWhiteSpace(paciente.MedicoTelefono)) contacto.Add($"Tel: {paciente.MedicoTelefono}");
                            if (!string.IsNullOrWhiteSpace(paciente.MedicoEmail)) contacto.Add(paciente.MedicoEmail);
                            if (contacto.Count > 0)
                            {
                                c.Item().Text(string.Join("  |  ", contacto)).FontSize(7.8f);
                            }
                            if (!string.IsNullOrWhiteSpace(paciente.MedicoObservaciones))
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("Reg. Prof. / Obs.: ").Bold();
                                    t.Span(paciente.MedicoObservaciones);
                                });
                            }
                        });
                    });
                });

                page.Content().PaddingTop(4).Column(col =>
                {
                    if (diagnosticos.Any())
                    {
                        col.Item().PaddingBottom(3).Text("DIAGNÓSTICOS:").Bold().FontSize(8.5f).FontColor(colorAcentoHex);
                        col.Item().PaddingBottom(6).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(5).Column(c =>
                        {
                            foreach (var d in diagnosticos)
                            {
                                c.Item().Text($"• [{d.CodigoDiag}] {d.NombreCie10} ({d.TipoDiag})" +
                                    (string.IsNullOrWhiteSpace(d.DescripcionObservacion) ? "" : $" — {d.DescripcionObservacion}"));
                            }
                        });
                    }

                    renderContenido(col);

                    // Bloque de firma del médico tratante al pie del documento
                    col.Item().PaddingTop(24).AlignCenter().Width(280).Column(firma =>
                    {
                        if (reservarEspacioFirmaDigital)
                        {
                            firma.Item().PaddingBottom(3).AlignCenter().Text("ESPACIO PARA FIRMA ELECTRÓNICA")
                                .Bold().FontSize(6.8f).FontColor(Colors.Grey.Darken1);
                            firma.Item().AlignCenter().Width(250).Height(82)
                                .Border(0.7f).BorderColor(Colors.Blue.Lighten2);
                        }
                        else
                        {
                            firma.Item().Height(26);
                            firma.Item().BorderBottom(0.8f).BorderColor(Colors.Grey.Darken2).PaddingBottom(2).Text("");
                        }
                        firma.Item().PaddingTop(3).AlignCenter().Text($"Dr(a). {medicoNombre}").Bold().FontSize(8.5f);
                        if (!string.IsNullOrWhiteSpace(paciente.MedicoEspecialidad))
                        {
                            firma.Item().AlignCenter().Text(paciente.MedicoEspecialidad).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                        }
                        var credenciales = new List<string>();
                        if (!string.IsNullOrWhiteSpace(paciente.MedicoCedula)) credenciales.Add($"C.I./Reg: {paciente.MedicoCedula}");
                        if (!string.IsNullOrWhiteSpace(paciente.MedicoTelefono)) credenciales.Add($"Tel: {paciente.MedicoTelefono}");
                        if (!string.IsNullOrWhiteSpace(paciente.MedicoEmail)) credenciales.Add(paciente.MedicoEmail);
                        if (credenciales.Count > 0)
                        {
                            firma.Item().AlignCenter().Text(string.Join("  ·  ", credenciales)).FontSize(7.2f).FontColor(Colors.Grey.Darken1);
                        }
                        if (!string.IsNullOrWhiteSpace(paciente.MedicoObservaciones))
                        {
                            firma.Item().AlignCenter().Text(paciente.MedicoObservaciones).FontSize(7.2f).FontColor(Colors.Grey.Darken1);
                        }
                    });
                });

                page.Footer().Row(f =>
                {
                    f.RelativeItem().Text($"e-ForVets · {tituloDocumento} · Paciente #{Numero("NHCL", paciente.Nhcl)}").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                    f.AutoItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerarRecetaMedicaPdfAsync(
        PacienteHeaderDto paciente,
        List<RecetaMedicamentoItemDto> items,
        List<DiagnosticoCie10Dto> diagnosticos,
        string indicacionesGenerales,
        string? identificador = null,
        DateTime? fechaEmision = null,
        ReferenciaRecetaMovil? referenciaMovil = null)
    {
        var entidadReferencia = identificador?.StartsWith("RECETA EXTERNA", StringComparison.OrdinalIgnoreCase) == true ? "RECETA" : "ORDEN";
        Func<string, int?, string> Numero = referenciaMovil is null
            ? await ResolverFoliosAsync(new (string, int?)[] { (entidadReferencia, (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) })
            : (entidad, id) => entidad == "ORDEN" && id == paciente.OrdenAtencionId ? referenciaMovil.FolioOrden ?? "-" : entidad == "NHCL" && id == paciente.Nhcl ? referenciaMovil.FolioNhcl ?? "-" : "-";
        if (entidadReferencia == "RECETA") identificador = $"RECETA EXTERNA #{Numero("RECETA", paciente.OrdenAtencionId)}";
        var identidad = referenciaMovil is null ? await _identidad.ObtenerAsync() : new IdentidadDocumento
        {
            IdEmpresa = referenciaMovil.IdEmpresa,
            Nombre = string.IsNullOrWhiteSpace(referenciaMovil.Sucursal) ? referenciaMovil.Empresa : $"{referenciaMovil.Empresa} · {referenciaMovil.Sucursal}",
            Logo = referenciaMovil.Logo
        };
        return GenerarDocumentoClinicoOrdenPdf(identidad, Numero,
            paciente,
            "RECETA MÉDICA VETERINARIA",
            identificador,
            "#1E40AF",
            diagnosticos,
            fechaEmision ?? DateTime.Now,
            col =>
            {
                col.Item().PaddingBottom(3).Text("Rp. / MEDICAMENTOS E INSUMOS PRESCRITOS E INDICACIONES POSOLÓGICAS:").Bold().FontColor("#1E40AF");
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(2.6f);
                        c.RelativeColumn(0.7f);
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(3.5f);
                    });
                    t.Header(h =>
                    {
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Medicamento / Presentación").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Cant.").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("En Letras").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Indicaciones Posológicas").Bold();
                    });

                    if (!items.Any())
                    {
                        t.Cell().ColumnSpan(4).Border(0.5f).Padding(6).AlignCenter().Text("Sin medicamentos prescritos en esta orden.");
                    }
                    else
                    {
                        foreach (var m in items)
                        {
                            t.Cell().Border(0.5f).Padding(4).Text(m.Descripcionamento).Bold();
                            t.Cell().Border(0.5f).Padding(4).AlignCenter().Text($"{m.Cantidad:N0}");
                            t.Cell().Border(0.5f).Padding(4).Text(m.CantidadLetras);
                            t.Cell().Border(0.5f).Padding(4).Text(m.Indicaciones);
                        }
                    }
                });

                if (!string.IsNullOrWhiteSpace(indicacionesGenerales))
                {
                    col.Item().PaddingTop(8).Background(Colors.Yellow.Lighten5).Border(0.5f).BorderColor(Colors.Yellow.Darken2).Padding(6).Column(c =>
                    {
                        c.Item().Text("INDICACIONES GENERALES Y SIGNOS DE ALARMA:").Bold().FontSize(8.2f);
                        c.Item().PaddingTop(2).Text(indicacionesGenerales);
                    });
                }
            },
            reservarEspacioFirmaDigital: true, entidadReferencia: entidadReferencia);
    }

    // ========================================================================
    // 11. REPORTE DE EVOLUCIONES MÉDICAS (PDF - Reemplaza vt_EvolucionImp.aspx)
    // ========================================================================
    public async Task<byte[]> GenerarEvolucionesPdfAsync(PacienteHeaderDto paciente, List<EvolucionMedicaDto> evoluciones)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) }.Concat(evoluciones.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.IdOrden), ("EVOLUCION", (int?)x.IdEvolucion) })));
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-EVOLUCION|ORDEN:{Numero("ORDEN", paciente.OrdenAtencionId)}|NHCL:{Numero("NHCL", paciente.Nhcl)}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"HOJA DE EVOLUCIÓN MÉDICA Y ÓRDENES COMPLEMENTARIAS").Bold().FontSize(10);
                        });
                        row.ConstantItem(45).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: #{Numero("ORDEN", paciente.OrdenAtencionId)} | NHCL: {Numero("NHCL", paciente.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie})");
                        r.RelativeItem().Text($"Propietario: {paciente.ClienteNombre}");
                    });
                });

                page.Content().Column(col =>
                {
                    foreach (var ev in evoluciones)
                    {
                        col.Item().PaddingBottom(6).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(6).Column(c =>
                        {
                            c.Item().Background(Colors.Indigo.Lighten5).Padding(3).Row(r =>
                            {
                                r.RelativeItem().Text($"Evolución #{Numero("EVOLUCION", ev.IdEvolucion)} — Fecha: {ev.Fecha:yyyy-MM-dd} {ev.Hora} (Orden #{Numero("ORDEN", ev.IdOrden)})").Bold();
                                r.RelativeItem().AlignRight().Text($"Médico: {ev.NombreMedico}").Bold();
                            });
                            c.Item().PaddingTop(4).Text(ev.Descripcion);

                            if (ev.ExamenesLabAsociados.Any() || ev.ExamenesImagenAsociados.Any())
                            {
                                c.Item().PaddingTop(4).Text("Exámenes Solicitados en esta Evolución:").Bold().FontSize(8f).FontColor(Colors.Blue.Darken2);
                                foreach (var ex in ev.ExamenesLabAsociados.Concat(ev.ExamenesImagenAsociados))
                                {
                                    c.Item().Text($"  • [{ex.TipoCategoria}] {ex.DescripcionExamen} ({ex.Observaciones})").FontSize(8f);
                                }
                            }
                        });
                    }
                });

                page.Footer().AlignCenter().Text("e-ForVets — Registro de Evoluciones Médicas");
            });
        }).GeneratePdf();
    }

    // ========================================================================
    // 12. CERTIFICADO DE ALTA MÉDICA E INSTRUCCIONES (PDF - qvt_formulario_alta)
    // ========================================================================
    public async Task<byte[]> GenerarAltaMedicaPdfAsync(PacienteHeaderDto paciente, FormularioAltaMedicaDto alta)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("ORDEN", (int?)alta.IdOrden), ("NHCL", (int?)alta.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-ALTA|ORDEN:{Numero("ORDEN", alta.IdOrden)}|NHCL:{Numero("NHCL", alta.Nhcl)}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"PLAN DE ALTA HOSPITALARIA Y CUIDADOS EN CASA | FECHA: {alta.FechaIng:yyyy-MM-dd}").Bold().FontSize(10);
                        });
                        row.ConstantItem(45).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem().Text($"Orden: #{Numero("ORDEN", alta.IdOrden)} | NHCL: {Numero("NHCL", alta.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie})");
                        r.RelativeItem().Text($"Propietario: {paciente.ClienteNombre}");
                    });
                });

                page.Content().Column(col =>
                {
                    void AddBlock(string title, string content)
                    {
                        col.Item().PaddingTop(6).PaddingBottom(2).Text(title).Bold().FontColor(Colors.Blue.Darken3);
                        col.Item().Border(0.5f).Padding(6).Text(string.IsNullOrWhiteSpace(content) ? "Sin observaciones." : content);
                    }

                    AddBlock("1. CUIDADOS GENERALES EN DOMICILIO", alta.CuidadosGenerales);
                    AddBlock("2. ACTIVIDADES PERMITIDAS", alta.Permitido);
                    AddBlock("3. ACTIVIDADES RESTRINGIDAS / NO PERMITIDAS", alta.NoPermitido);
                    AddBlock("4. MANEJO NUTRICIONAL Y DIETA", alta.Dieta);
                    AddBlock("5. ESQUEMA DE MEDICACIÓN EN CASA", alta.Medicacion);
                });

                page.Footer().AlignCenter().Text($"Médico responsable del alta: {paciente.MedicoResponsable} — e-ForVets");
            });
        }).GeneratePdf();
    }

    // ========================================================================
    // 13. PEDIDO DE LABORATORIO CLÍNICO (PDF - Reemplaza rptLaboratorio.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarOrdenLaboratorioPdfAsync(
        PacienteHeaderDto paciente,
        List<OrdenLaboratorioItemDto> ordenes,
        List<DiagnosticoCie10Dto> diagnosticos)
    {
        var CodigoVisible = await _folios.CodigosProductosAsync(ordenes.Select(x => x.CodigoProd));
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        return GenerarDocumentoClinicoOrdenPdf(identidad, Numero,
            paciente,
            "ORDEN DE PRUEBAS DE LABORATORIO CLÍNICO",
            null,
            "#1E40AF",
            diagnosticos,
            DateTime.Now,
            col =>
            {
                col.Item().PaddingBottom(3).Text("PRUEBAS DE LABORATORIO SOLICITADAS:").Bold().FontColor("#1E40AF");
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(3.2f);
                        c.RelativeColumn(1f);
                        c.RelativeColumn(0.8f);
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(2.2f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Código").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Prueba / Perfil de Laboratorio").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Prioridad").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Cant.").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Estado").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Observación / Muestra").Bold();
                    });

                    foreach (var item in ordenes)
                    {
                        string bg = item.Prioridad == "Emergente" ? "#FEF2F2" : "#FFFFFF";
                        t.Cell().Border(0.5f).Background(bg).Padding(4).Text(CodigoVisible(item.CodigoProd));
                        t.Cell().Border(0.5f).Background(bg).Padding(4).Text(item.DescripcionExamen).Bold();
                        t.Cell().Border(0.5f).Background(bg).Padding(4).AlignCenter().Text(item.Prioridad);
                        t.Cell().Border(0.5f).Background(bg).Padding(4).AlignCenter().Text($"{item.Cantidad}");
                        t.Cell().Border(0.5f).Background(bg).Padding(4).AlignCenter().Text(item.Estado);
                        t.Cell().Border(0.5f).Background(bg).Padding(4).Text(item.Observaciones);
                    }
                });
            });
    }

    // ========================================================================
    // 14. PEDIDO DE IMAGENOLOGÍA RX / ECOGRAFÍA (PDF - Reemplaza rptRxImagen.rpt)
    // ========================================================================
    public async Task<byte[]> GenerarOrdenImagenPdfAsync(
        PacienteHeaderDto paciente,
        List<OrdenImagenItemDto> ordenes,
        List<DiagnosticoCie10Dto> diagnosticos)
    {
        var CodigoVisible = await _folios.CodigosProductosAsync(ordenes.Select(x => x.CodigoProd));
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        return GenerarDocumentoClinicoOrdenPdf(identidad, Numero,
            paciente,
            "ORDEN DE ESTUDIOS DE IMAGENOLOGÍA (RAYOS X / ECOGRAFÍA)",
            null,
            "#1E40AF",
            diagnosticos,
            DateTime.Now,
            col =>
            {
                col.Item().PaddingBottom(3).Text("ESTUDIOS RADIOLÓGICOS / ECOGRÁFICOS SOLICITADOS:").Bold().FontColor("#1E40AF");
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(3.5f);
                        c.RelativeColumn(0.9f);
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(2.6f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Código").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Estudio de Imagenología").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Cant.").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Estado").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Proyecciones / Región Anatómica / Obs.").Bold();
                    });

                    foreach (var item in ordenes)
                    {
                        t.Cell().Border(0.5f).Padding(4).Text(CodigoVisible(item.CodigoProd));
                        t.Cell().Border(0.5f).Padding(4).Text(item.DescripcionEstudio).Bold();
                        t.Cell().Border(0.5f).Padding(4).AlignCenter().Text($"{item.Cantidad}");
                        t.Cell().Border(0.5f).Padding(4).AlignCenter().Text(item.Estado);
                        t.Cell().Border(0.5f).Padding(4).Text(item.Observaciones);
                    }
                });
            });
    }

    // ========================================================================
    // 14B. ORDEN DE FISIOTERAPIA Y REHABILITACIÓN (PDF)
    // ========================================================================
    public async Task<byte[]> GenerarOrdenFisioterapiaPdfAsync(
        PacienteHeaderDto paciente,
        List<FisioterapiaOrdenDto> ordenes,
        List<DiagnosticoCie10Dto> diagnosticos)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        return GenerarDocumentoClinicoOrdenPdf(identidad, Numero,
            paciente,
            "ORDEN DE SERVICIOS DE FISIOTERAPIA Y REHABILITACIÓN",
            null,
            "#1E40AF",
            diagnosticos,
            DateTime.Now,
            col =>
            {
                col.Item().PaddingBottom(3).Text("SESIONES / SERVICIOS DE FISIOTERAPIA SOLICITADOS:").Bold().FontColor("#1E40AF");
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.2f);
                        c.RelativeColumn(3.6f);
                        c.RelativeColumn(1f);
                        c.RelativeColumn(3.6f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Código").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Servicio de Fisioterapia").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).AlignCenter().Text("Cant.").Bold();
                        h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(4).Text("Indicaciones / Observaciones del Tratamiento").Bold();
                    });

                    foreach (var item in ordenes)
                    {
                        t.Cell().Border(0.5f).Padding(4).Text($"{item.IdProducto}");
                        t.Cell().Border(0.5f).Padding(4).Text(item.Descripcion).Bold();
                        t.Cell().Border(0.5f).Padding(4).AlignCenter().Text($"{item.Cantidad:0.##}");
                        t.Cell().Border(0.5f).Padding(4).Text(item.Observaciones);
                    }
                });
            });
    }

    public async Task<byte[]> GenerarOrdenCirugiaPdfAsync(
        PacienteHeaderDto paciente,
        List<OrdenCirugiaItemDto> ordenes,
        List<DiagnosticoCie10Dto> diagnosticos)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        return GenerarDocumentoClinicoOrdenPdf(identidad, Numero,
            paciente,
            "ORDEN DE CIRUGÍA / PROCEDIMIENTO QUIRÚRGICO",
            null,
            "#6D28D9",
            diagnosticos,
            DateTime.Now,
            col =>
            {
                col.Item().PaddingBottom(6).Background(Colors.DeepPurple.Lighten5).Border(0.5f).BorderColor(Colors.DeepPurple.Lighten3).Padding(5)
                    .Text("Presente esta orden en recepción o caja para agendar la cita quirúrgica.").FontSize(8.2f).FontColor("#4C1D95");
                col.Item().PaddingBottom(3).Text("PROCEDIMIENTOS QUIRÚRGICOS SOLICITADOS:").Bold().FontColor("#6D28D9");
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(3.8f);
                        c.RelativeColumn(3.4f);
                        c.RelativeColumn(1.2f);
                    });

                    t.Header(h =>
                    {
                        h.Cell().Border(0.5f).Background(Colors.DeepPurple.Lighten4).Padding(4).Text("Código").Bold();
                        h.Cell().Border(0.5f).Background(Colors.DeepPurple.Lighten4).Padding(4).Text("Cirugía / Operación").Bold();
                        h.Cell().Border(0.5f).Background(Colors.DeepPurple.Lighten4).Padding(4).Text("Indicaciones / Observaciones").Bold();
                        h.Cell().Border(0.5f).Background(Colors.DeepPurple.Lighten4).Padding(4).AlignRight().Text("Valor Ref.").Bold();
                    });

                    foreach (var item in ordenes)
                    {
                        var cod = string.IsNullOrWhiteSpace(item.CodigoPrincipal) ? "—" : item.CodigoPrincipal;
                        t.Cell().Border(0.5f).Padding(4).Text(cod);
                        t.Cell().Border(0.5f).Padding(4).Text(item.DescripcionCirugia).Bold();
                        t.Cell().Border(0.5f).Padding(4).Text(string.IsNullOrWhiteSpace(item.Observaciones) ? "—" : item.Observaciones);
                        t.Cell().Border(0.5f).Padding(4).AlignRight().Text($"${item.Precio:N2}");
                    }
                });
            });
    }

    // ========================================================================
    // 15. INFORME DE RESULTADOS DIAGNÓSTICOS (PDF - Laboratorio / RX / Eco / Endo)
    // ========================================================================
    public async Task<byte[]> GenerarInformeDiagnosticoPdfAsync(PacienteHeaderDto paciente, InformeDiagnosticoDto informe)
    {
        var tipoFolioInforme = informe.TipoInforme switch { "Laboratorio" => "INFORME_LAB", "Imagen" => "INFORME_RX", "Ecografia" => "INFORME_ECO", "Endoscopia" => "INFORME_ENDO", _ => "INFORME_MED" };
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("NHCL", (int?)informe.Nhcl), (tipoFolioInforme, (int?)informe.IdInforme) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-INFORME:{informe.TipoInforme}|ID:{Numero(tipoFolioInforme, informe.IdInforme)}|NHCL:{Numero("NHCL", informe.Nhcl)}|EMPRESA:{identidad.Nombre}");
        var fragmentos = (informe.ContenidoHtml ?? "").Split(IdentidadDocumento.CampoLogo, StringSplitOptions.None);
        var tieneCampoLogo = fragmentos.Length > 1;
        var textos = fragmentos.Select(fragmento => System.Net.WebUtility.HtmlDecode(
            System.Text.RegularExpressions.Regex.Replace(
                fragmento.Replace("<br>", "\n").Replace("<br/>", "\n").Replace("</p>", "\n\n").Replace("</h4>", "\n").Replace("</h5>", "\n"),
                "<.*?>", string.Empty))).ToArray();
        textos[0] = textos[0].TrimStart();
        textos[^1] = textos[^1].TrimEnd();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad, mostrarLogo: !tieneCampoLogo);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"INFORME OFICIAL DE {informe.TipoInforme.ToUpper()} — {informe.NombreFormato}").Bold().FontSize(10);
                            c.Item().Text($"Fecha de Emisión: {informe.FechaMod:yyyy-MM-dd HH:mm}").FontSize(8);
                        });
                        row.ConstantItem(46).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem().Text($"Paciente: {paciente.PacienteNombre} ({paciente.Especie}) | NHCL: #{Numero("NHCL", informe.Nhcl)}").Bold();
                        r.RelativeItem().Text($"Propietario: {paciente.PropietarioNombre}");
                        r.RelativeItem().Text($"Especialista: {informe.NombreUsuario}");
                    });
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    if (!string.IsNullOrWhiteSpace(informe.RutaArchivo))
                    {
                        col.Item().PaddingBottom(6).Background(Colors.Grey.Lighten4).Padding(4)
                            .Text($"Archivo Adjunto Vinculado: {informe.RutaArchivo}").FontSize(8.5f).Italic();
                    }

                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(10).Text(texto =>
                    {
                        if (textos.All(string.IsNullOrWhiteSpace) && (!tieneCampoLogo || identidad.Logo is null))
                        {
                            texto.Span("Ver documento adjunto asociado al informe.");
                            return;
                        }

                        for (var i = 0; i < textos.Length; i++)
                        {
                            if (i > 0 && identidad.Logo is { } logo)
                                texto.Element(elemento => elemento.Width(78).Height(36).Image(logo).FitArea(),
                                    TextInjectedElementAlignment.Middle);

                            texto.Span(textos[i]);
                        }
                    });
                });

                page.Footer().AlignCenter().Text($"Validado por: {informe.NombreUsuario} — e-ForVets");
            });
        }).GeneratePdf();
    }

    // ========================================================================
    // 16. EXPORTACIÓN EXCEL DE BANDEJA DE LABORATORIO E IMAGENOLOGÍA
    // ========================================================================
    public async Task<byte[]> GenerarBandejaLaboratorioExcel(List<BandejaTrabajoDiagnosticoDto> bandeja, DateTime desde, DateTime hasta, int? idOrden = null)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", idOrden) }.Concat(bandeja.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.IdOrden), ("NHCL", (int?)x.Nhcl), (x.AreaOrigen == "LAB" ? "LABORATORIO" : "IMAGENOLOGIA", (int?)x.Secuencial) })));
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Bandeja Diagnóstica");

        ws.Cell(1, 1).Value = idOrden is int orden ? $"e-ForVets - BANDEJA DIAGNÓSTICA (Orden #{Numero("ORDEN", orden)})" : $"e-ForVets - BANDEJA CENTRAL DE LABORATORIO E IMAGENOLOGÍA ({desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd})";
        ws.Range(1, 1, 1, 10).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);

        string[] headers = ["Sec", "Área", "Fecha", "Orden", "NHCL", "Paciente", "Propietario", "Examen / Estudio", "Prioridad", "Estado", "Médico Solicitante", "Observaciones"];
        for (int i = 0; i < headers.Length; i++)
            ws.Cell(3, i + 1).Value = headers[i];
        ws.Range(3, 1, 3, headers.Length).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        int row = 4;
        foreach (var item in bandeja)
        {
            ws.Cell(row, 1).Value = Numero(item.AreaOrigen == "LAB" ? "LABORATORIO" : "IMAGENOLOGIA", item.Secuencial);
            ws.Cell(row, 2).Value = item.AreaOrigen;
            ws.Cell(row, 3).Value = item.FechaTexto;
            ws.Cell(row, 4).Value = Numero("ORDEN", item.IdOrden);
            ws.Cell(row, 5).Value = Numero("NHCL", item.Nhcl);
            ws.Cell(row, 6).Value = item.Paciente;
            ws.Cell(row, 7).Value = item.Cliente;
            ws.Cell(row, 8).Value = item.Examen;
            ws.Cell(row, 9).Value = item.Prioridad;
            ws.Cell(row, 10).Value = item.Estado;
            ws.Cell(row, 11).Value = item.Medico;
            ws.Cell(row, 12).Value = item.Observaciones;
            row++;
        }

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 17. PROFORMA CONSOLIDADA MULTI-MÓDULO (PDF & EXCEL)
    // ========================================================================
    public async Task<byte[]> GenerarProformaConsolidadaPdfAsync(OrdenProformaResumenDto proforma)
    {
        var CodigoVisible = await _folios.CodigosProductosAsync(proforma.Items.Select(x => x.CodigoItemBc));
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)proforma.IdOrden), ("NHCL", (int?)proforma.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-PROFORMA:{proforma.NumeroFacturaBc}|ORDEN:{Numero("ORDEN", proforma.IdOrden)}|NHCL:{Numero("NHCL", proforma.Nhcl)}|TOTAL:{proforma.TotalGeneral:F2}|EMPRESA:{identidad.Nombre}");
        var itemsActivos = proforma.Items.Where(i => i.Seleccionado).ToList();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"ESTADO DE CUENTA / PROFORMA CONSOLIDADA — {proforma.NumeroFacturaBc}").Bold().FontSize(10);
                            c.Item().Text($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken2);
                        });
                        row.ConstantItem(48).Image(qrBytes);
                    });

                    col.Item().PaddingVertical(4).Background(Colors.Blue.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(6).Column(info =>
                    {
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Orden Atención: #{Numero("ORDEN", proforma.IdOrden)} | NHCL: #{Numero("NHCL", proforma.Nhcl)}").Bold();
                            r.RelativeItem().Text($"Paciente: {proforma.MascotaNombre} ({proforma.Especie})").Bold();
                        });
                        info.Item().PaddingTop(2).Row(r =>
                        {
                            r.RelativeItem().Text($"Cliente / Razón Social: {proforma.ClienteNombre}");
                            r.RelativeItem().Text($"Cédula / RUC: {proforma.ClienteCedula} | Tel: {proforma.ClienteTelefono}");
                        });
                    });
                });

                page.Content().PaddingTop(8).Column(col =>
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(1.3f);
                            c.RelativeColumn(3.6f);
                            c.RelativeColumn(0.9f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).Text("Módulo Origen").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).Text("Código").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).Text("Descripción del Servicio / Insumo").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).AlignRight().Text("Cant.").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).AlignRight().Text("P. Unit.").Bold();
                            h.Cell().Border(0.5f).Background(Colors.BlueGrey.Lighten4).Padding(3).AlignRight().Text("Subtotal").Bold();
                        });

                        foreach (var item in itemsActivos)
                        {
                            t.Cell().Border(0.5f).Padding(3).Text(item.OrigenModulo).FontSize(8);
                            t.Cell().Border(0.5f).Padding(3).Text(CodigoVisible(item.CodigoItemBc)).FontSize(8);
                            t.Cell().Border(0.5f).Padding(3).Text(item.DescripcionItem);
                            t.Cell().Border(0.5f).Padding(3).AlignRight().Text($"{item.Cantidad:N2}");
                            t.Cell().Border(0.5f).Padding(3).AlignRight().Text($"${item.PrecioUnitario:N2}");
                            t.Cell().Border(0.5f).Padding(3).AlignRight().Text($"${item.Subtotal:N2}").Bold();
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Width(240).Border(1).BorderColor(Colors.Blue.Darken2).Background(Colors.Grey.Lighten5).Padding(8).Column(res =>
                    {
                        res.Item().Row(r => { r.RelativeItem().Text("Subtotal Hospitalización:"); r.ConstantItem(80).AlignRight().Text($"${proforma.TotalHospitalizacion:N2}"); });
                        res.Item().Row(r => { r.RelativeItem().Text("Subtotal Quirófano / Anestesia:"); r.ConstantItem(80).AlignRight().Text($"${proforma.TotalQuirofano:N2}"); });
                        res.Item().Row(r => { r.RelativeItem().Text("Subtotal Laboratorio Clínico:"); r.ConstantItem(80).AlignRight().Text($"${proforma.TotalLaboratorio:N2}"); });
                        res.Item().Row(r => { r.RelativeItem().Text("Subtotal Imagenología:"); r.ConstantItem(80).AlignRight().Text($"${proforma.TotalImagen:N2}"); });
                        res.Item().PaddingVertical(3).LineHorizontal(0.5f);
                        res.Item().Row(r =>
                        {
                            r.RelativeItem().Text("TOTAL PROFORMA USD:").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                            r.ConstantItem(80).AlignRight().Text($"${proforma.TotalGeneral:N2}").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                        });
                    });
                });

                page.Footer().AlignCenter().Text($"e-ForVets — Documento de pre-facturación ({proforma.NumeroFacturaBc})");
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerarProformaConsolidadaExcel(OrdenProformaResumenDto proforma)
    {
        var CodigoVisible = await _folios.CodigosProductosAsync(proforma.Items.Select(x => x.CodigoItemBc));
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)proforma.IdOrden), ("NHCL", (int?)proforma.Nhcl) });
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Proforma_{Numero("ORDEN", proforma.IdOrden)}");

        ws.Cell(1, 1).Value = $"e-ForVets - PROFORMA CONSOLIDADA ({proforma.NumeroFacturaBc})";
        ws.Range(1, 1, 1, 6).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A")).Font.SetFontColor(XLColor.White);

        ws.Cell(2, 1).Value = $"Orden: #{Numero("ORDEN", proforma.IdOrden)} | NHCL: #{Numero("NHCL", proforma.Nhcl)} | Paciente: {proforma.MascotaNombre} | Cliente: {proforma.ClienteNombre} ({proforma.ClienteCedula})";
        ws.Range(2, 1, 2, 6).Merge().Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#DBEAFE"));

        string[] headers = ["Módulo Origen", "Código", "Descripción Servicio / Insumo", "Cantidad", "Precio Unitario", "Subtotal USD"];
        for (int i = 0; i < headers.Length; i++)
            ws.Cell(4, i + 1).Value = headers[i];
        ws.Range(4, 1, 4, 6).Style.Font.SetBold(true).Fill.SetBackgroundColor(XLColor.FromHtml("#E2E8F0"));

        int row = 5;
        foreach (var item in proforma.Items.Where(i => i.Seleccionado))
        {
            ws.Cell(row, 1).Value = item.OrigenModulo;
            ws.Cell(row, 2).Value = CodigoVisible(item.CodigoItemBc);
            ws.Cell(row, 3).Value = item.DescripcionItem;
            ws.Cell(row, 4).Value = item.Cantidad;
            ws.Cell(row, 5).Value = item.PrecioUnitario;
            ws.Cell(row, 6).Value = item.Subtotal;
            row++;
        }

        ws.Cell(row + 1, 5).Value = "TOTAL USD:";
        ws.Cell(row + 1, 5).Style.Font.SetBold(true);
        ws.Cell(row + 1, 6).Value = proforma.TotalGeneral;
        ws.Cell(row + 1, 6).Style.Font.SetBold(true);

        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ========================================================================
    // 18. AGENDA DE CITAS MÉDICAS (PDF)
    // ========================================================================
    public async Task<byte[]> GenerarAgendaCitasPdfAsync(List<CitaMedicaDto> citas, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(citas.Select(x => ("NHCL", (int?)x.CiNhcl)));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Text($"REPORTE DE AGENDA DE CITAS MÉDICAS ({desde:yyyy-MM-dd} al {hasta:yyyy-MM-dd})").Bold().FontSize(10);
                    col.Item().PaddingVertical(3).LineHorizontal(1).LineColor(Colors.Blue.Darken2);
                });

                page.Content().PaddingTop(6).Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.1f);
                        c.RelativeColumn(0.8f);
                        c.RelativeColumn(1.5f);
                        c.RelativeColumn(2.2f);
                        c.RelativeColumn(1.3f);
                        c.RelativeColumn(2.0f);
                        c.RelativeColumn(2.5f);
                        c.RelativeColumn(1.0f);
                    });

                    t.Header(h =>
                    {
                        string[] cols = ["Fecha", "Hora", "Mascota (NHCL)", "Propietario", "Teléfono", "Médico Asignado", "Motivo / Observación", "Estado"];
                        foreach (var colName in cols)
                            h.Cell().Border(0.5f).Background(Colors.Blue.Lighten4).Padding(3).Text(colName).Bold();
                    });

                    foreach (var c in citas)
                    {
                        t.Cell().Border(0.5f).Padding(3).Text($"{c.CiFecha:yyyy-MM-dd}");
                        t.Cell().Border(0.5f).Padding(3).AlignCenter().Text(c.CiHora).Bold();
                        t.Cell().Border(0.5f).Padding(3).Text($"{c.CiNombreMas} (#{Numero("NHCL", c.CiNhcl)})");
                        t.Cell().Border(0.5f).Padding(3).Text(c.CiNombre);
                        t.Cell().Border(0.5f).Padding(3).Text(c.CiTelefono);
                        t.Cell().Border(0.5f).Padding(3).Text(c.NombreMedico);
                        t.Cell().Border(0.5f).Padding(3).Text(c.CiObservacion);
                        t.Cell().Border(0.5f).Padding(3).AlignCenter().Text(c.CiEstadoCita switch
                        {
                            "C" => "Confirmada",
                            "A" => "Atendida",
                            "X" => "Cancelada",
                            _ => "Agendada"
                        });
                    }
                });

                page.Footer().AlignCenter().Text("e-ForVets — Agenda médica institucional");
            });
        }).GeneratePdf();
    }

    public async Task<byte[]> GenerarPartesOperatoriosPdfAsync(List<ParteOperatorioResumenDto> partes, DateTime desde, DateTime hasta)
    {
        var Numero = await ResolverFoliosAsync(partes.SelectMany(x => new (string, int?)[] { ("ORDEN", (int?)x.IdOrden), ("NHCL", (int?)x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(8));
            page.Header().Column(column =>
            {
                AgregarIdentidad(column, identidad);
                column.Item().Text($"PARTE OPERATORIO CONSOLIDADO · {desde:dd/MM/yyyy} - {hasta:dd/MM/yyyy}").Bold().FontSize(14);
                column.Item().Text($"Registros: {partes.Count}").FontColor(Colors.Grey.Darken1);
            });
            page.Content().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(65);
                    columns.ConstantColumn(52);
                    columns.RelativeColumn(1.2f);
                    columns.RelativeColumn(1.4f);
                    columns.RelativeColumn(2.2f);
                    columns.RelativeColumn(2.2f);
                });
                table.Header(header =>
                {
                    foreach (var title in new[] { "Fecha", "Orden / NHCL", "Paciente", "Propietario", "Procedimiento", "Diagnóstico / hallazgos" })
                        header.Cell().Background(Colors.Blue.Lighten4).Border(.5f).Padding(4).Text(title).Bold();
                });
                foreach (var parte in partes)
                {
                    foreach (var value in new[]
                    {
                        parte.Fecha.ToString("dd/MM/yyyy HH:mm"), $"{Numero("ORDEN", parte.IdOrden)} / {Numero("NHCL", parte.Nhcl)}", parte.Paciente,
                        parte.Propietario, parte.Procedimiento, parte.Diagnostico
                    })
                        table.Cell().Border(.5f).Padding(4).Text(value ?? string.Empty);
                }
            });
            page.Footer().AlignCenter().Text(text =>
            {
                text.Span("e-ForVets · Generado ");
                text.Span(DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            });
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarIStatPdfAsync(PacienteHeaderDto paciente, IStatDto istat, string? nombreMedico = null)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl), ("NHCL", (int?)istat.Nhcl), ("ISTAT", (int?)istat.Id) });
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-ISTAT|NHCL:{Numero("NHCL", istat.Nhcl)}|ID:{Numero("ISTAT", istat.Id)}|FECHA:{istat.Fecha:yyyyMMddHHmm}|EMPRESA:{identidad.Nombre}");
        var medicoTratante = !string.IsNullOrWhiteSpace(nombreMedico) 
            ? nombreMedico 
            : (!string.IsNullOrWhiteSpace(istat.QuienIngresa) ? istat.QuienIngresa : "Médico Veterinario Tratante");
        var especialidad = !string.IsNullOrWhiteSpace(istat.Especialidad) ? istat.Especialidad : "Medicina Veterinaria / Laboratorio";

        var panelGases = new List<(string Param, string Abbr, string Val, string Unit, string RefCan, string RefFel)>
        {
            ("Potencial de Hidrógeno", "pH", istat.Ph, "pH", "7.35 - 7.45", "7.35 - 7.45"),
            ("Presión Parcial CO2", "pCO2", istat.Pressure, "mmHg", "35.0 - 45.0", "35.0 - 45.0"),
            ("Presión Parcial O2", "pO2", istat.Oxygen, "mmHg", "80.0 - 100.0", "80.0 - 100.0"),
            ("Bicarbonato Actual", "HCO3", istat.Bicarbonato, "mmol/L", "18.0 - 24.0", "18.0 - 24.0"),
            ("Dióxido de Carbono Total", "TCO2", istat.Carbon, "mmol/L", "19.0 - 25.0", "19.0 - 25.0"),
            ("Exceso de Base en LEC", "BE ecf", istat.Base, "mmol/L", "-4.0 a +4.0", "-4.0 a +4.0"),
            ("Saturación de Oxígeno", "sO2", istat.Saturation, "%", "95.0 - 100.0", "95.0 - 100.0"),
            ("Lactato", "Lac", istat.Lactato, "mmol/L", "< 2.50", "< 2.50")
        };

        var panelElectrolitos = new List<(string Param, string Abbr, string Val, string Unit, string RefCan, string RefFel)>
        {
            ("Sodio Sérico", "Na+", istat.Sodio, "mmol/L", "140.0 - 154.0", "146.0 - 158.0"),
            ("Potasio Sérico", "K+", istat.Potasio, "mmol/L", "3.8 - 5.3", "3.7 - 5.3"),
            ("Cloruro", "Cl-", istat.Chloride, "mmol/L", "105.0 - 120.0", "112.0 - 126.0"),
            ("Calcio Ionizado", "iCa", istat.Ionized, "mmol/L", "1.12 - 1.40", "1.12 - 1.40"),
            ("Anión Gap", "AnGap", istat.Gap, "mmol/L", "12.0 - 24.0", "13.0 - 27.0")
        };

        var panelBioquimica = new List<(string Param, string Abbr, string Val, string Unit, string RefCan, string RefFel)>
        {
            ("Hematocrito Estimado", "Hto", istat.Hematocrito, "%", "37.0 - 55.0", "30.0 - 45.0"),
            ("Hemoglobina Calculada", "Hb", istat.Hemoglobina, "g/dL", "12.0 - 18.0", "8.0 - 15.0"),
            ("Glucosa Sanguínea", "Glu", istat.Glucosa, "mg/dL", "70.0 - 140.0", "75.0 - 150.0"),
            ("Nitrógeno Ureico / Urea", "BUN", istat.Urea, "mg/dL", "7.0 - 27.0", "15.0 - 34.0"),
            ("Creatinina Sérica", "Crea", istat.Creatinina, "mg/dL", "0.5 - 1.5", "0.6 - 1.8")
        };

        bool esFelino = (paciente.Especie ?? "").IndexOf("Fel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (paciente.Especie ?? "").IndexOf("Gato", StringComparison.OrdinalIgnoreCase) >= 0;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("REPORTE OFICIAL DE GASOMETRÍA Y ELECTROLITOS CLÍNICOS").Bold().FontSize(10.5f).FontColor(Colors.Grey.Darken3);
                            c.Item().Text($"Fecha / Hora del Análisis: {istat.Fecha:dd/MM/yyyy HH:mm}   |   Registro #{Numero("ISTAT", istat.Id)}").FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                        });
                        row.ConstantItem(50).Image(qrBytes);
                    });

                    col.Item().PaddingTop(4).Background(Colors.Blue.Lighten5).Border(0.6f).BorderColor(Colors.Blue.Lighten3).Padding(6).Row(r =>
                    {
                        r.RelativeItem(2.2f).Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Paciente: ").Bold(); t.Span(paciente.PacienteNombre); });
                            c.Item().Text(t => { t.Span("Especie / Raza: ").Bold(); t.Span($"{paciente.Especie} / {paciente.Raza}"); });
                            c.Item().Text(t => { t.Span("NHCL: ").Bold(); t.Span(Numero("NHCL", paciente.Nhcl).ToString()); });
                        });
                        r.RelativeItem(2.2f).Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Propietario: ").Bold(); t.Span(paciente.PropietarioNombre); });
                            c.Item().Text(t => { t.Span("Sexo / Edad: ").Bold(); t.Span($"{paciente.Sexo} / {paciente.EdadTexto}"); });
                            c.Item().Text(t => { t.Span("Orden de Atención: ").Bold(); t.Span(paciente.OrdenAtencionId > 0 ? $"#{Numero("ORDEN", paciente.OrdenAtencionId)}" : "Ambulatorio / Consulta"); });
                        });
                        r.RelativeItem(2f).Column(c =>
                        {
                            c.Item().Text(t => { t.Span("Responsable: ").Bold(); t.Span(medicoTratante); });
                            c.Item().Text(t => { t.Span("Especialidad: ").Bold(); t.Span(especialidad); });
                            c.Item().Text(t => { t.Span("Tipo Muestra: ").Bold(); t.Span("Sangre Total Heparinizada"); });
                        });
                    });
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    void RenderPanel(string titulo, List<(string Param, string Abbr, string Val, string Unit, string RefCan, string RefFel)> items, string colorHex)
                    {
                        col.Item().PaddingTop(6).Background(Colors.Grey.Lighten3).PaddingVertical(3).PaddingHorizontal(6).Text(titulo).Bold().FontSize(9f).FontColor(Colors.Blue.Darken4);
                        
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.6f);
                                c.ConstantColumn(46);
                                c.ConstantColumn(70);
                                c.ConstantColumn(55);
                                c.RelativeColumn(1.8f);
                                c.RelativeColumn(1.8f);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Background(Colors.Grey.Lighten4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).Text("Parámetro / Analito").Bold().FontSize(8f);
                                h.Cell().Background(Colors.Grey.Lighten4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).AlignCenter().Text("Abrev.").Bold().FontSize(8f);
                                h.Cell().Background(Colors.Grey.Lighten4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).AlignCenter().Text("Resultado").Bold().FontSize(8f);
                                h.Cell().Background(Colors.Grey.Lighten4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).AlignCenter().Text("Unidades").Bold().FontSize(8f);
                                h.Cell().Background(esFelino ? Colors.Grey.Lighten4 : Colors.Blue.Lighten5).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).AlignCenter().Text("Ref. Canino").Bold().FontSize(8f);
                                h.Cell().Background(esFelino ? Colors.Blue.Lighten5 : Colors.Grey.Lighten4).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3).AlignCenter().Text("Ref. Felino").Bold().FontSize(8f);
                            });

                            foreach (var it in items)
                            {
                                bool tieneValor = !string.IsNullOrWhiteSpace(it.Val);
                                var bgRow = tieneValor ? Colors.White : Colors.Grey.Lighten5;

                                table.Cell().Background(bgRow).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(it.Param).FontSize(8f);
                                table.Cell().Background(bgRow).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignCenter().Text(it.Abbr).Bold().FontSize(8f);
                                table.Cell().Background(bgRow).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignCenter().Text(tieneValor ? it.Val : "---").Bold().FontSize(9f).FontColor(tieneValor ? Colors.Blue.Darken3 : Colors.Grey.Medium);
                                table.Cell().Background(bgRow).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignCenter().Text(it.Unit).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                                table.Cell().Background(esFelino ? bgRow : Colors.Blue.Lighten5).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignCenter().Text(it.RefCan).FontSize(7.5f);
                                table.Cell().Background(esFelino ? Colors.Blue.Lighten5 : bgRow).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).AlignCenter().Text(it.RefFel).FontSize(7.5f);
                            }
                        });
                    }

                    RenderPanel("1. GASES SANGUÍNEOS Y ESTADO ÁCIDO - BASE", panelGases, "#0284c7");
                    RenderPanel("2. ELECTROLITOS Y MINERALES", panelElectrolitos, "#059669");
                    RenderPanel("3. PARÁMETROS HEMATOLÓGICOS Y BIOQUÍMICOS", panelBioquimica, "#d97706");

                    col.Item().PaddingTop(12).Row(r =>
                    {
                        r.RelativeItem(1.4f).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Column(c =>
                        {
                            c.Item().Text("NOTAS METODOLÓGICAS:").Bold().FontSize(7.5f);
                            c.Item().Text("• Análisis realizado en analizador de gasometría point-of-care.").FontSize(7f).FontColor(Colors.Grey.Darken2);
                            c.Item().Text("• Los rangos fisiológicos de referencia aplican a pacientes caninos y felinos en reposo normotérmico a nivel de mar/moderada altitud.").FontSize(7f).FontColor(Colors.Grey.Darken2);
                            c.Item().Text("• Todo valor anómalo debe interpretarse en conjunción con el cuadro clínico y signos vitales del paciente.").FontSize(7f).FontColor(Colors.Grey.Darken2);
                        });

                        r.ConstantItem(25);

                        r.RelativeItem(1f).Column(c =>
                        {
                            c.Item().Height(30);
                            c.Item().BorderTop(0.8f).BorderColor(Colors.Grey.Darken2).AlignCenter().Text(medicoTratante).Bold().FontSize(8.5f);
                            c.Item().AlignCenter().Text(especialidad).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                            c.Item().AlignCenter().Text("Firma y Sello Responsable").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                        });
                    });
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text("Sistema de Gestión e-ForVets • Reporte Oficial de Gasometría").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                    r.RelativeItem().AlignRight().Text(t =>
                    {
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            });
        }).GeneratePdf();
    }
    // ========================================================================
    // IMPRESIÓN MASIVA DE FICHAS MÉDICAS POR LOTES / SEGUROS (vt_imprimirfichas.aspx)
    // ========================================================================
    public async Task<byte[]> GenerarFichasMedicasLotePdfAsync(PacienteHeaderDto paciente, List<FichaLoteItemDto> lote)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", (int?)paciente.OrdenAtencionId), ("NHCL", (int?)paciente.Nhcl) }.Concat(lote.SelectMany(x => new (string,int?)[] { ("ORDEN", x.Ficha.MedOrden), ("NHCL", x.Ficha.MedNhcl) })));
        var identidad = await _identidad.ObtenerAsync();
        var qrBytes = GenerarCodigoQrPng($"EFORVETS-LOTE-FICHAS|NHCL:{Numero("NHCL", paciente.Nhcl)}|TOTAL:{lote.Count}|FECHA:{DateTime.Now:yyyyMMdd}|EMPRESA:{identidad.Nombre}");

        return Document.Create(container =>
        {
            // 1. PÁGINA DE RESUMEN EJECUTIVO (PORTADA PARA AUDITORÍA Y SEGUROS)
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(18);
                page.DefaultTextStyle(x => x.FontSize(8f).FontFamily("Lato"));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("EXPEDIENTE CLÍNICO CONSOLIDADO — AUDITORÍA Y RECLAMO DE SEGUROS")
                                .Bold().FontSize(10f).FontColor(Colors.Blue.Darken2);
                            c.Item().Text($"Fecha de Emisión: {DateTime.Now:dd/MM/yyyy HH:mm}   |   Expediente Paciente NHCL #{Numero("NHCL", paciente.Nhcl)}")
                                .FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                        });
                        row.ConstantItem(50).AlignRight().Column(colQr =>
                        {
                            colQr.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2).Image(qrBytes);
                            colQr.Item().AlignCenter().Text($"EXP #{Numero("NHCL", paciente.Nhcl)}").Bold().FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                        });
                    });

                    // Ficha del Paciente y Tutor
                    col.Item().PaddingTop(4).Background(Colors.Blue.Lighten5).Border(0.6f).BorderColor(Colors.Blue.Lighten3).Padding(5).Row(r =>
                    {
                        r.RelativeItem(2.2f).Column(c =>
                        {
                            c.Item().Text(t => { t.Span("PACIENTE: ").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4); t.Span(paciente.PacienteNombre).Bold().FontSize(8.5f); });
                            c.Item().Text(t => { t.Span("NHCL: ").Bold().FontSize(7.5f); t.Span($"#{Numero("NHCL", paciente.Nhcl)}").Bold().FontColor(Colors.Blue.Darken3); });
                            c.Item().Text(t => { t.Span("Especie / Raza: ").Bold().FontSize(7.5f); t.Span($"{paciente.Especie} / {paciente.Raza}").FontSize(7.5f); });
                            c.Item().Text(t => { t.Span("Sexo / Edad: ").Bold().FontSize(7.5f); t.Span($"{paciente.Sexo} / {paciente.EdadTexto}").FontSize(7.5f); });
                        });

                        r.RelativeItem(2.2f).Column(c =>
                        {
                            c.Item().Text("TUTOR / ASEGURADO:").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                            c.Item().Text(string.IsNullOrWhiteSpace(paciente.ClienteNombre) ? paciente.PropietarioNombre : paciente.ClienteNombre).Bold().FontSize(8f);
                            c.Item().Text(t => { t.Span("Cédula / RUC: ").Bold().FontSize(7.5f); t.Span(string.IsNullOrWhiteSpace(paciente.ClienteCedula) ? "Sin registrar" : paciente.ClienteCedula).FontSize(7.5f); });
                            c.Item().Text(t => { t.Span("Origen: ").Bold().FontSize(7.5f); t.Span(paciente.Origen).FontSize(7.5f); });
                        });

                        r.RelativeItem(2f).Column(c =>
                        {
                            c.Item().Text("DATOS DEL EXPEDIENTE:").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                            c.Item().Text(t => { t.Span("Atenciones Seleccionadas: ").Bold().FontSize(7.5f); t.Span($"{lote.Count} consulta(s)").Bold().FontColor(Colors.Blue.Darken3); });
                            c.Item().Text(t => { t.Span("Uso del Documento: ").Bold().FontSize(7.5f); t.Span("Auditoría / Seguros").FontSize(7.5f); });
                            c.Item().Text(t => { t.Span("Estado: ").Bold().FontSize(7.5f); t.Span("Certificado y Auditado").Bold().FontSize(7.5f).FontColor(Colors.Green.Darken3); });
                        });
                    });
                });

                page.Content().PaddingTop(6).Column(col =>
                {
                    // Métricas resumidas KPI
                    col.Item().PaddingBottom(4).Row(r =>
                    {
                        var minFec = lote.Any() ? lote.Min(x => x.Ficha.MedFecha) : DateTime.Now;
                        var maxFec = lote.Any() ? lote.Max(x => x.Ficha.MedFecha) : DateTime.Now;
                        var totalDiags = lote.Sum(x => x.Diagnosticos.Count);
                        var totalMedicamentos = lote.Sum(x => x.Receta.Count);

                        void AddKpi(string tit, string val)
                        {
                            r.RelativeItem().Background(Colors.Grey.Lighten5).Border(0.5f).BorderColor(Colors.Blue.Lighten3).Padding(3.5f).Column(c =>
                            {
                                c.Item().AlignCenter().Text(tit).Bold().FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                                c.Item().AlignCenter().Text(val).Bold().FontSize(9f).FontColor(Colors.Blue.Darken4);
                            });
                        }

                        AddKpi("TOTAL CONSULTAS", $"{lote.Count}");
                        AddKpi("DESDE", minFec.ToString("dd/MM/yyyy"));
                        AddKpi("HASTA", maxFec.ToString("dd/MM/yyyy"));
                        AddKpi("DIAGNÓSTICOS", $"{totalDiags}");
                        AddKpi("MEDICAMENTOS", $"{totalMedicamentos}");
                    });

                    col.Item().PaddingTop(4).PaddingBottom(2).Text("RESUMEN CRONOLÓGICO DE ATENCIONES SELECCIONADAS").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(20);    // #
                            c.ConstantColumn(75);    // Fecha
                            c.ConstantColumn(45);    // Orden
                            c.RelativeColumn(1.8f);  // Médico
                            c.RelativeColumn(2.5f);  // Motivo
                            c.RelativeColumn(3f);    // Diagnósticos CIE-10
                            c.ConstantColumn(65);    // Constantes (Peso/Temp)
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).AlignCenter().Text("#").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).Text("FECHA").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).AlignCenter().Text("ORDEN").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).Text("MÉDICO").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).Text("MOTIVO DE CONSULTA").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).Text("DIAGNÓSTICOS").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            h.Cell().Background(Colors.Blue.Lighten4).Border(0.5f).BorderColor(Colors.Blue.Lighten2).Padding(2.5f).AlignCenter().Text("CONSTANTES").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                        });

                        int index = 1;
                        foreach (var it in lote.OrderBy(x => x.Ficha.MedFecha))
                        {
                            var bg = index % 2 == 0 ? Colors.Grey.Lighten5 : Colors.White;
                            var diags = it.Diagnosticos.Any()
                                ? string.Join("; ", it.Diagnosticos.Select(d => $"[{d.CodigoDiag}] {d.NombreCie10}"))
                                : "Sin diagnósticos registrados";
                            var vit = $"{(it.Ficha.Peso > 0 ? it.Ficha.Peso.ToString("N1") + "kg" : "-")} | {(it.Ficha.Temperatura > 0 ? it.Ficha.Temperatura.ToString("N1") + "°C" : "-")}";

                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).AlignCenter().Text(index.ToString()).FontSize(7f);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).Text(it.Ficha.MedFecha.ToString("dd/MM/yyyy HH:mm")).FontSize(7f);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).AlignCenter().Text($"#{Numero("ORDEN", it.Ficha.MedOrden)}").Bold().FontSize(7f).FontColor(Colors.Blue.Darken3);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).Text(string.IsNullOrWhiteSpace(it.Ficha.UserNombre) ? "Médico Tratante" : it.Ficha.UserNombre).FontSize(7f);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).Text(it.Ficha.MedMotivo ?? "—").FontSize(7f);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).Text(diags).FontSize(6.8f);
                            table.Cell().Background(bg).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(2.5f).AlignCenter().Text(vit).FontSize(6.8f);
                            index++;
                        }
                    });

                    // Bloque de certificación institucional
                    col.Item().PaddingTop(10).Row(r =>
                    {
                        r.RelativeItem(1.4f).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Column(c =>
                        {
                            c.Item().Text("CERTIFICACIÓN CLÍNICA INSTITUCIONAL PARA AUDITORÍAS Y SEGUROS:").Bold().FontSize(7f).FontColor(Colors.Blue.Darken4);
                            c.Item().Text("Se certifica que la información constante en el presente expediente consolidado corresponde fielmente a los registros médicos electrónicos archivados en el sistema de gestión veterinaria. El presente reporte es válido para trámites de cobertura ante compañías aseguradoras, peritajes y auditorías clínicas.").FontSize(6.8f).FontColor(Colors.Grey.Darken2);
                        });

                        r.ConstantItem(25);

                        r.RelativeItem(0.9f).Column(c =>
                        {
                            c.Item().Height(30);
                            c.Item().BorderTop(0.8f).BorderColor(Colors.Grey.Darken2).AlignCenter().Text("Dirección Médica / Auditoría").Bold().FontSize(7.5f);
                            c.Item().AlignCenter().Text(identidad.Nombre).FontSize(7f).FontColor(Colors.Grey.Darken1);
                            c.Item().AlignCenter().Text("Firma y Sello Institucional").Italic().FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                        });
                    });
                });

                page.Footer().Row(r =>
                {
                    r.RelativeItem().Text($"e-ForVets — Expediente Clínico Consolidado | NHCL: {Numero("NHCL", paciente.Nhcl)}").FontSize(7f).FontColor(Colors.Grey.Darken1);
                    r.RelativeItem().AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7f).FontColor(Colors.Grey.Darken1));
                        t.Span("Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            });

            // 2. PÁGINAS DE DETALLE COMPLETO SOAP PARA CADA ATENCIÓN
            foreach (var item in lote.OrderBy(x => x.Ficha.MedFecha))
            {
                var f = item.Ficha;
                var qrItem = GenerarCodigoQrPng($"EFORVETS-FICHAMEDICA|ORDEN:{Numero("ORDEN", f.MedOrden)}|NHCL:{Numero("NHCL", f.MedNhcl)}|FECHA:{f.MedFecha:yyyyMMdd}|EMPRESA:{identidad.Nombre}");

                container.Page(page =>
                {
                    ComponerPaginaFichaMedica(page, identidad, paciente, f, item.Diagnosticos, item.Receta, qrItem, Numero, $"EXPEDIENTE CLÍNICO — ATENCIÓN #{Numero("ORDEN", f.MedOrden)}");
                });
            }
        }).GeneratePdf();
    }

    private static string FormatearDuracionPdf(TimeSpan d)
    {
        if (d <= TimeSpan.Zero) return "0s";
        if (d.TotalDays >= 1) return $"{(int)d.TotalDays}d {d.Hours}h {d.Minutes}m";
        if (d.TotalHours >= 1) return $"{(int)d.TotalHours}h {d.Minutes}m";
        if (d.TotalMinutes >= 1) return $"{(int)d.TotalMinutes}m {d.Seconds}s";
        return $"{d.Seconds}s";
    }

    private static void ComponerFooterTiempos(PageDescriptor page)
    {
        page.Footer().Row(row =>
        {
            row.RelativeItem().Text($"Generado por e-ForVets · {DateTime.Now:dd/MM/yyyy HH:mm}")
                .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
            row.RelativeItem().AlignRight().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    }

    public async Task<byte[]> GenerarReporteTiemposResumenPdfAsync(
        ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto, string? profesionalTexto = null)
    {
        var identidad = await _identidad.ObtenerAsync();
        var filtroProf = string.IsNullOrWhiteSpace(profesionalTexto) ? "Todos" : profesionalTexto;

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(8.5f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text("REPORTE INTERNO DE TIEMPOS POR SECCIÓN Y ATENCIÓN")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Sucursal: {sucursalTexto} · Profesional: {filtroProf}")
                    .FontSize(8.5f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(10);

                // KPIs
                col.Item().Row(row =>
                {
                    row.Spacing(8);
                    void Kpi(string titulo, string valor, string detalle, string bgHex, string borderHex)
                    {
                        row.RelativeItem().Background(bgHex).Border(0.75f).BorderColor(borderHex).Padding(7).Column(k =>
                        {
                            k.Item().Text(titulo).FontSize(7).Bold().FontColor(Colors.Grey.Darken2);
                            k.Item().PaddingTop(2).Text(valor).FontSize(12).Bold().FontColor(Colors.Blue.Darken4);
                            k.Item().Text(detalle).FontSize(7).FontColor(Colors.Grey.Darken1);
                        });
                    }

                    Kpi("ÓRDENES ANALIZADAS", datos.TotalOrdenes.ToString(), $"{datos.OrdenesFinalizadas} finalizadas · {datos.OrdenesEnCurso} en curso", "#EFF6FF", "#BFDBFE");
                    Kpi("SECCIÓN CON MAYOR DEMORA", datos.CuelloDeBotella, $"Promedio: {FormatearDuracionPdf(datos.PromedioCuelloDeBotella)}", "#FFFBEB", "#FDE68A");
                    Kpi("TIEMPO PROMEDIO POR ORDEN", FormatearDuracionPdf(datos.PromedioTotal), "Desde creación hasta cierre / actual", "#ECFDF5", "#A7F3D0");
                    Kpi("MAYOR VOLUMEN DE ATENCIÓN", datos.ProfesionalDestacado, $"{datos.OrdenesProfesionalDestacado} órdenes atendidas", "#F8FAFC", "#CBD5E1");
                });

                // Tabla por sección
                col.Item().Text("Resumen de permanencia por sección").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(2.2f);
                        c.ConstantColumn(52);
                        c.ConstantColumn(52);
                        c.ConstantColumn(70);
                        c.ConstantColumn(65);
                        c.ConstantColumn(65);
                        c.ConstantColumn(75);
                        c.ConstantColumn(55);
                    });
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Sección / Etapa", "Órdenes", "En curso", "Promedio", "Mínimo", "Máximo", "Acumulado", "Peso %" })
                            h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(titulo).Bold().FontSize(8);
                    });

                    var idx = 0;
                    foreach (var s in datos.ResumenEtapas)
                    {
                        var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        var valores = new[]
                        {
                            s.Etapa,
                            s.CantidadOrdenes.ToString(),
                            s.OrdenesEnCurso.ToString(),
                            FormatearDuracionPdf(s.Promedio),
                            FormatearDuracionPdf(s.Minimo),
                            FormatearDuracionPdf(s.Maximo),
                            FormatearDuracionPdf(s.Acumulado),
                            $"{s.PorcentajeDelTotal:0.0}%"
                        };
                        foreach (var val in valores)
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4.5f).Text(val);
                    }
                });

                // Resumen por profesional
                if (datos.ResumenProfesionales.Count > 0)
                {
                    col.Item().PaddingTop(4).Text("Resumen de tiempos por profesional").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(2.2f);
                            c.RelativeColumn(1.5f);
                            c.ConstantColumn(58);
                            c.ConstantColumn(65);
                            c.ConstantColumn(80);
                            c.ConstantColumn(80);
                            c.ConstantColumn(75);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Profesional", "Especialidad", "Órdenes", "Finalizadas", "Prom. etapa", "Prom. orden", "Máx. etapa" })
                                h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(titulo).Bold().FontSize(8);
                        });

                        var idx = 0;
                        foreach (var p in datos.ResumenProfesionales)
                        {
                            var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            var valores = new[]
                            {
                                p.Profesional,
                                p.Especialidad,
                                p.OrdenesAtendidas.ToString(),
                                p.OrdenesFinalizadas.ToString(),
                                FormatearDuracionPdf(p.PromedioAtencion),
                                FormatearDuracionPdf(p.PromedioTotalOrden),
                                FormatearDuracionPdf(p.MaximoAtencion)
                            };
                            foreach (var val in valores)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4.5f).Text(val);
                        }
                    });
                }
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteTiemposSeccionPdfAsync(
        ResumenEtapaDto seccion,
        IReadOnlyList<(OrdenTiempoInternoDto Orden, DateTime? Inicio, DateTime? Fin, TimeSpan Duracion, bool EnCurso, string Responsable)> filas,
        DateTime desde, DateTime hasta, string sucursalTexto)
    {
        var Numero = await ResolverFoliosAsync(filas.SelectMany(x => new (string, int?)[] { ("ORDEN", x.Orden.IdOrden), ("NHCL", x.Orden.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(8f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text($"DETALLE DE SECCIÓN — {seccion.Etapa.ToUpperInvariant()}")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Sucursal: {sucursalTexto} · {filas.Count} orden(es)")
                    .FontSize(8.5f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(8);

                col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(7).Row(row =>
                {
                    row.RelativeItem().Text(t => { t.Span("Órdenes: ").Bold(); t.Span(seccion.CantidadOrdenes.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("En curso: ").Bold(); t.Span(seccion.OrdenesEnCurso.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Promedio: ").Bold(); t.Span(FormatearDuracionPdf(seccion.Promedio)); });
                    row.RelativeItem().Text(t => { t.Span("Mínimo: ").Bold(); t.Span(FormatearDuracionPdf(seccion.Minimo)); });
                    row.RelativeItem().Text(t => { t.Span("Máximo: ").Bold(); t.Span(FormatearDuracionPdf(seccion.Maximo)); });
                    row.RelativeItem().Text(t => { t.Span("Acumulado: ").Bold(); t.Span(FormatearDuracionPdf(seccion.Acumulado)); });
                });

                if (filas.Count == 0)
                {
                    col.Item().PaddingTop(12).Text("No hay órdenes registradas en esta sección para los filtros seleccionados.")
                        .Italic().FontColor(Colors.Grey.Darken1);
                }
                else
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(72);
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(1.5f);
                            c.RelativeColumn(1.3f);
                            c.ConstantColumn(78);
                            c.ConstantColumn(78);
                            c.ConstantColumn(65);
                            c.RelativeColumn(1.1f);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Orden / NHCL", "Paciente", "Propietario", "Responsable", "Inicio", "Fin / Estado", "Duración", "Estado actual" })
                                h.Cell().Background(Colors.Blue.Lighten4).Padding(4.5f).Text(titulo).Bold().FontSize(7.8f);
                        });

                        var idx = 0;
                        foreach (var item in filas)
                        {
                            var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                            var valores = new[]
                            {
                                $"#{Numero("ORDEN", item.Orden.IdOrden)}\nNHCL {Numero("NHCL", item.Orden.Nhcl)}",
                                $"{item.Orden.Paciente}\n{item.Orden.Especie}",
                                item.Orden.Propietario,
                                string.IsNullOrWhiteSpace(item.Responsable) ? "Sin asignar" : item.Responsable,
                                item.Inicio.HasValue ? item.Inicio.Value.ToString("dd/MM/yyyy HH:mm") : "—",
                                item.EnCurso ? "En curso" : (item.Fin.HasValue ? item.Fin.Value.ToString("dd/MM/yyyy HH:mm") : "—"),
                                FormatearDuracionPdf(item.Duracion),
                                item.Orden.SeccionActual
                            };
                            foreach (var val in valores)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(val ?? "—");
                        }
                    });
                }
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteTiemposProfesionalPdfAsync(
        ResumenProfesionalDto profesional,
        IReadOnlyList<OrdenTiempoInternoDto> ordenes,
        DateTime desde, DateTime hasta, string sucursalTexto)
    {
        var Numero = await ResolverFoliosAsync(ordenes.SelectMany(x => new (string, int?)[] { ("ORDEN", x.IdOrden), ("NHCL", x.Nhcl) }));
        var identidad = await _identidad.ObtenerAsync();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(8f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text($"REPORTE DE ATENCIÓN — {profesional.Profesional.ToUpperInvariant()}")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Especialidad: {profesional.Especialidad} · Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Sucursal: {sucursalTexto}")
                    .FontSize(8.5f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(8);

                col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(7).Row(row =>
                {
                    row.RelativeItem().Text(t => { t.Span("Órdenes atendidas: ").Bold(); t.Span(profesional.OrdenesAtendidas.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Finalizadas: ").Bold(); t.Span(profesional.OrdenesFinalizadas.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Prom. etapa: ").Bold(); t.Span(FormatearDuracionPdf(profesional.PromedioAtencion)); });
                    row.RelativeItem().Text(t => { t.Span("Prom. total orden: ").Bold(); t.Span(FormatearDuracionPdf(profesional.PromedioTotalOrden)); });
                    row.RelativeItem().Text(t => { t.Span("Máx. etapa: ").Bold(); t.Span(FormatearDuracionPdf(profesional.MaximoAtencion)); });
                });

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(72);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(1f);
                        c.RelativeColumn(1.1f);
                        c.ConstantColumn(78);
                        c.ConstantColumn(68);
                        c.RelativeColumn(1.2f);
                    });
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Orden / NHCL", "Paciente", "Propietario", "Sede", "Sección actual", "Ingreso", "Tiempo total", "Mayor demora" })
                            h.Cell().Background(Colors.Blue.Lighten4).Padding(4.5f).Text(titulo).Bold().FontSize(7.8f);
                    });

                    var idx = 0;
                    foreach (var o in ordenes)
                    {
                        var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        var valores = new[]
                        {
                            $"#{Numero("ORDEN", o.IdOrden)}\nNHCL {Numero("NHCL", o.Nhcl)}",
                            $"{o.Paciente}\n{o.Especie}",
                            o.Propietario,
                            o.Localidad,
                            o.SeccionActual,
                            o.FechaCreacion?.ToString("dd/MM/yyyy HH:mm") ?? "—",
                            FormatearDuracionPdf(o.TiempoTotal),
                            $"{o.EtapaMayorDemora} ({FormatearDuracionPdf(o.DuracionMayorDemora)})"
                        };
                        foreach (var val in valores)
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(val ?? "—");
                    }
                });
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteRendimientoGlobalPdfAsync(
        ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto, bool excluirAtipicas)
    {
        var identidad = await _identidad.ObtenerAsync();
        var idsOrdenes = datos.IntervencionesTerceros.Select(x => ("ORDEN", (int?)x.IdOrden))
            .Concat(datos.DevolucionesAEspera.Select(x => ("ORDEN", (int?)x.IdOrden)));
        var Numero = await ResolverFoliosAsync(idsOrdenes);

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(7.6f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text("REPORTE EXTENSO DE RENDIMIENTO MÉDICO Y AUDITORÍA DE AUTORÍA")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Sucursal: {sucursalTexto} · Atípicas (>2h): {(excluirAtipicas ? "Excluidas del promedio" : "Incluidas")}")
                    .FontSize(8.2f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(8);

                var usarGlobalTerceros = datos.PromedioGlobalAnamnesisPropia == TimeSpan.Zero && datos.TotalAnamnesisAtendidas > 0;
                var promResumen = usarGlobalTerceros ? datos.PromedioGlobalAnamnesis : datos.PromedioGlobalAnamnesisPropia;
                var medResumen = usarGlobalTerceros ? datos.MedianaGlobalAnamnesis : datos.MedianaGlobalAnamnesisPropia;
                var etqResumen = usarGlobalTerceros ? "Prom. Anamnesis (por 3ros): " : "Prom. Anamnesis propia: ";

                col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(7).Row(row =>
                {
                    row.RelativeItem().Text(t => { t.Span(etqResumen).Bold(); t.Span(FormatearDuracionPdf(promResumen)); });
                    row.RelativeItem().Text(t => { t.Span("Mediana: ").Bold(); t.Span(FormatearDuracionPdf(medResumen)); });
                    row.RelativeItem().Text(t => { t.Span("Cirugías individuales: ").Bold(); t.Span(datos.TotalCirugiasIndividuales.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Interv. 3ros/admins: ").Bold(); t.Span(datos.TotalIntervencionesTerceros.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Dev. a espera: ").Bold(); t.Span(datos.TotalDevolucionesAEspera.ToString()); });
                });

                col.Item().Text("Resumen por Profesional").Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3);
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.6f);
                        c.RelativeColumn(0.9f);
                        c.ConstantColumn(44);
                        c.ConstantColumn(44);
                        c.ConstantColumn(44);
                        c.ConstantColumn(62);
                        c.ConstantColumn(48);
                        c.ConstantColumn(44);
                        c.ConstantColumn(50);
                        c.ConstantColumn(42);
                        c.ConstantColumn(50);
                    });
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Profesional", "Rol", "Propias", "Interv.", "Ajenas", "Prom. Anam.", "Mediana", "Cirugías", "Prom. Cir.", "Procs.", "Ap./Dev." })
                            h.Cell().Background(Colors.Blue.Lighten4).Padding(3.5f).Text(titulo).Bold().FontSize(7.0f);
                    });
                    var idx = 0;
                    foreach (var p in datos.RendimientoMedicos)
                    {
                        var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        var usaAjenas = p.AnamnesisPropias == 0 && p.AnamnesisEjecutadas > 0;
                        var prom = usaAjenas
                            ? (excluirAtipicas ? p.PromedioAnamnesisEjecutadaSinAtipicas : p.PromedioAnamnesisEjecutada)
                            : (excluirAtipicas ? p.PromedioAnamnesisSinAtipicas : p.PromedioAnamnesisPropia);
                        var med = usaAjenas ? p.MedianaAnamnesisEjecutada : p.MedianaAnamnesisPropia;
                        var vals = new[]
                        {
                            $"{p.Profesional}\n{p.Especialidad}",
                            p.Rol,
                            p.AnamnesisPropias.ToString(),
                            p.AnamnesisIntervenidasPorTercero.ToString(),
                            p.AnamnesisDeOtrosAtendidas.ToString(),
                            usaAjenas ? $"{FormatearDuracionPdf(prom)} (aj.)" : FormatearDuracionPdf(prom),
                            FormatearDuracionPdf(med),
                            p.CirugiasComoPrincipal.ToString(),
                            FormatearDuracionPdf(p.PromedioCirugia),
                            p.ProcedimientosAtendidos.ToString(),
                            $"{p.VecesAbrioConsultas}/{p.VecesDevolvioAEspera}"
                        };
                        foreach (var v in vals)
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3.5f).Text(v);
                    }
                });

                if (datos.IntervencionesTerceros.Count > 0)
                {
                    col.Item().PaddingTop(6).Text($"Intervenciones de Administradores / Terceros ({datos.IntervencionesTerceros.Count})").Bold().FontSize(9.5f).FontColor(Colors.Orange.Darken3);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(62);
                            c.ConstantColumn(52);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.3f);
                            c.ConstantColumn(68);
                            c.ConstantColumn(55);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Módulo", "Orden", "Paciente", "Asignado a", "Intervino (Rol)", "Acción", "Duración" })
                                h.Cell().Background(Colors.Orange.Lighten4).Padding(3.5f).Text(titulo).Bold().FontSize(7.2f);
                        });
                        var idx = 0;
                        foreach (var it in datos.IntervencionesTerceros.Take(100))
                        {
                            var bg = idx++ % 2 == 1 ? "#FFFBEB" : "#FFFFFF";
                            var vals = new[]
                            {
                                it.Modulo,
                                it.IdCirugia is > 0 ? $"#{Numero("ORDEN", it.IdOrden)}\n(Cir #{it.IdCirugia})" : $"#{Numero("ORDEN", it.IdOrden)}",
                                it.Paciente,
                                it.ProfesionalAsignado,
                                $"{it.UsuarioInterviniente} ({it.RolInterviniente})",
                                it.Accion,
                                FormatearDuracionPdf(it.Duracion)
                            };
                            foreach (var v in vals)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3f).Text(v);
                        }
                    });
                }

                if (datos.DevolucionesAEspera.Count > 0)
                {
                    col.Item().PaddingTop(6).Text($"Devoluciones a espera ({datos.DevolucionesAEspera.Count})").Bold().FontSize(9.5f).FontColor(Colors.Red.Darken3);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(50);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                            c.ConstantColumn(80);
                            c.ConstantColumn(55);
                            c.ConstantColumn(78);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Orden", "Paciente", "Asignado", "Devolvió (Rol)", "Origen", "Abierta", "Fecha" })
                                h.Cell().Background(Colors.Red.Lighten4).Padding(3.5f).Text(titulo).Bold().FontSize(7.2f);
                        });
                        var idx = 0;
                        foreach (var d in datos.DevolucionesAEspera.Take(80))
                        {
                            var bg = idx++ % 2 == 1 ? "#FEF2F2" : "#FFFFFF";
                            var vals = new[]
                            {
                                $"#{Numero("ORDEN", d.IdOrden)}",
                                d.Paciente,
                                d.MedicoAsignado,
                                $"{d.Usuario} ({d.RolUsuario})",
                                d.Origen,
                                FormatearDuracionPdf(d.DuracionAntesDeDevolver),
                                d.Fecha?.ToString("dd/MM/yyyy HH:mm") ?? "—"
                            };
                            foreach (var v in vals)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3f).Text(v);
                        }
                    });
                }
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteRendimientoProfesionalPdfAsync(
        RendimientoProfesionalExtensoDto p, ReporteTiemposResultadoDto datos, DateTime desde, DateTime hasta, string sucursalTexto)
    {
        var identidad = await _identidad.ObtenerAsync();
        var anam = datos.DetalleAnamnesis.Where(a => a.IdMedicoAsignado == p.IdUsuario || a.IdUsuarioAbrio == p.IdUsuario || a.IdUsuarioCerro == p.IdUsuario).ToList();
        var cirs = datos.DetalleCirugias.Where(c => c.IdCirujanoPrincipal == p.IdUsuario || c.IdAnestesiologo == p.IdUsuario || c.IdUsuarioInicio == p.IdUsuario || c.IdUsuarioFin == p.IdUsuario).ToList();
        var Numero = await ResolverFoliosAsync(
            anam.Select(x => ("ORDEN", (int?)x.IdOrden))
                .Concat(cirs.Select(x => ("ORDEN", (int?)x.IdOrden))));
        var usaAjenas = p.AnamnesisPropias == 0 && p.AnamnesisEjecutadas > 0;
        var promPdf = usaAjenas ? p.PromedioAnamnesisEjecutadaSinAtipicas : p.PromedioAnamnesisSinAtipicas;
        var medPdf = usaAjenas ? p.MedianaAnamnesisEjecutada : p.MedianaAnamnesisPropia;

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontSize(7.6f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text($"EXPEDIENTE DE RENDIMIENTO — {p.Profesional.ToUpperInvariant()} ({p.Rol})")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"Especialidad: {p.Especialidad} · Período: {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy} · Sucursal: {sucursalTexto}")
                    .FontSize(8.2f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(8);
                col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(7).Row(row =>
                {
                    row.RelativeItem().Text(t => { t.Span("Atendidas: ").Bold(); t.Span($"{p.AnamnesisEjecutadas} ({p.AnamnesisPropias} prop. · {p.AnamnesisDeOtrosAtendidas} aj.)"); });
                    row.RelativeItem().Text(t => { t.Span("Prom. (sin atípicas): ").Bold(); t.Span(usaAjenas ? $"{FormatearDuracionPdf(promPdf)} (aj.)" : FormatearDuracionPdf(promPdf)); });
                    row.RelativeItem().Text(t => { t.Span("Mediana: ").Bold(); t.Span(FormatearDuracionPdf(medPdf)); });
                    row.RelativeItem().Text(t => { t.Span("Interv. por 3ro: ").Bold(); t.Span(p.AnamnesisIntervenidasPorTercero.ToString()); });
                    row.RelativeItem().Text(t => { t.Span("Ap. / Dev. espera: ").Bold(); t.Span($"{p.VecesAbrioConsultas} / {p.VecesDevolvioAEspera}"); });
                    row.RelativeItem().Text(t => { t.Span("Cirugías: ").Bold(); t.Span($"{p.CirugiasComoPrincipal} (Prom. {FormatearDuracionPdf(p.PromedioCirugia)})"); });
                });

                if (anam.Count > 0)
                {
                    col.Item().Text($"Anamnesis / Consultas ({anam.Count})").Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(50);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.ConstantColumn(78);
                            c.ConstantColumn(48);
                            c.ConstantColumn(42);
                            c.RelativeColumn(1.1f);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Orden", "Paciente", "Asignado a", "Abrió (Rol)", "Guardó (Rol)", "Inicio → Fin", "Duración", "Ap./Dv.", "Autoría" })
                                h.Cell().Background(Colors.Blue.Lighten4).Padding(3.5f).Text(titulo).Bold().FontSize(7.0f);
                        });
                        var idx = 0;
                        foreach (var a in anam.Take(120))
                        {
                            var bg = a.TipoAutoria == "Propia" ? (idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF") : "#FFFBEB";
                            var rango = $"{a.InicioApertura?.ToString("dd/MM HH:mm") ?? "—"} → {(a.EnCurso ? "En curso" : (a.FinGuardado?.ToString("HH:mm") ?? "—"))}";
                            var vals = new[]
                            {
                                $"#{Numero("ORDEN", a.IdOrden)}",
                                a.Paciente,
                                a.MedicoAsignado,
                                string.IsNullOrWhiteSpace(a.UsuarioAbrio) ? "—" : $"{a.UsuarioAbrio} ({a.RolUsuarioAbrio})",
                                string.IsNullOrWhiteSpace(a.UsuarioCerro) ? "—" : $"{a.UsuarioCerro} ({a.RolUsuarioCerro})",
                                rango,
                                FormatearDuracionPdf(a.DuracionReal),
                                $"{a.VecesAbierta}/{a.VecesDevueltaAEspera}",
                                a.EsAtipica ? $"{a.TipoAutoria} [>2h]" : a.TipoAutoria
                            };
                            foreach (var v in vals)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3f).Text(v);
                        }
                    });
                }

                if (cirs.Count > 0)
                {
                    col.Item().PaddingTop(6).Text($"Cirugías individuales ({cirs.Count})").Bold().FontSize(9.5f).FontColor(Colors.Blue.Darken3);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(58);
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1f);
                            c.RelativeColumn(1.2f);
                            c.ConstantColumn(55);
                        });
                        table.Header(h =>
                        {
                            foreach (var titulo in new[] { "Orden / Cir.", "Procedimiento", "Paciente", "Cirujano", "Inició / Finalizó", "Duración" })
                                h.Cell().Background(Colors.Blue.Lighten4).Padding(3.5f).Text(titulo).Bold().FontSize(7.1f);
                        });
                        var idx = 0;
                        foreach (var cItem in cirs.Take(80))
                        {
                            var bg = cItem.IntervenidaPorTercero ? "#FFFBEB" : (idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF");
                            var ctrl = $"{(string.IsNullOrWhiteSpace(cItem.UsuarioInicio) ? "—" : cItem.UsuarioInicio)} / {(string.IsNullOrWhiteSpace(cItem.UsuarioFin) ? "—" : cItem.UsuarioFin)}";
                            var vals = new[]
                            {
                                $"#{Numero("ORDEN", cItem.IdOrden)}\nCir #{cItem.IdCirugia}",
                                cItem.Procedimiento,
                                cItem.Paciente,
                                cItem.CirujanoPrincipal,
                                ctrl,
                                FormatearDuracionPdf(cItem.Duracion)
                            };
                            foreach (var v in vals)
                                table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3f).Text(v);
                        }
                    });
                }
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarReporteTiemposOrdenPdfAsync(OrdenTiempoInternoDto orden)
    {
        var Numero = await ResolverFoliosAsync(new (string, int?)[] { ("ORDEN", orden.IdOrden), ("NHCL", orden.Nhcl) });
        var identidad = await _identidad.ObtenerAsync();

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(8.5f));

            page.Header().Column(col =>
            {
                AgregarIdentidad(col, identidad);
                col.Item().Text($"TRAZABILIDAD DE TIEMPOS — ORDEN #{Numero("ORDEN", orden.IdOrden)}")
                    .Bold().FontSize(13).FontColor(Colors.Blue.Darken3);
                col.Item().Text($"NHCL: {Numero("NHCL", orden.Nhcl)} · Ingreso: {orden.FechaCreacion?.ToString("dd/MM/yyyy HH:mm") ?? "—"} · Sede: {orden.Localidad}")
                    .FontSize(8.5f).FontColor(Colors.Grey.Darken2);
            });

            page.Content().PaddingTop(12).Column(col =>
            {
                col.Spacing(10);

                col.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(8).Column(info =>
                {
                    info.Spacing(4);
                    info.Item().Row(r =>
                    {
                        r.RelativeItem().Text(t => { t.Span("Paciente: ").Bold(); t.Span($"{orden.Paciente} ({orden.Especie})"); });
                        r.RelativeItem().Text(t => { t.Span("Propietario: ").Bold(); t.Span(orden.Propietario); });
                    });
                    info.Item().Row(r =>
                    {
                        r.RelativeItem().Text(t => { t.Span("Médico: ").Bold(); t.Span($"{orden.Medico} · {orden.Especialidad}"); });
                        r.RelativeItem().Text(t => { t.Span("Estado actual: ").Bold(); t.Span(orden.SeccionActual); });
                    });
                    info.Item().Row(r =>
                    {
                        r.RelativeItem().Text(t => { t.Span("Tiempo total: ").Bold(); t.Span(FormatearDuracionPdf(orden.TiempoTotal)); });
                        r.RelativeItem().Text(t => { t.Span("Mayor demora: ").Bold(); t.Span($"{orden.EtapaMayorDemora} ({FormatearDuracionPdf(orden.DuracionMayorDemora)})"); });
                    });
                    info.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor("#CBD5E1");
                    info.Item().PaddingTop(3).Text("Cadena de responsables y auditoría").Bold().FontSize(8.2f).FontColor(Colors.Blue.Darken3);
                    info.Item().Row(r =>
                    {
                        r.RelativeItem().Text(t => { t.Span("Creó cita: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioCreoCita) ? "Sin cita vinculada" : $"{orden.UsuarioCreoCita} ({orden.RolUsuarioCreoCita})"); });
                        r.RelativeItem().Text(t => { t.Span("Creó orden: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioCreoOrden) ? "—" : $"{orden.UsuarioCreoOrden} ({orden.RolUsuarioCreoOrden})"); });
                    });
                    if (!orden.EsProcedimiento)
                    {
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t => { t.Span("Abrió anamnesis: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioAbrioConsulta) ? "—" : $"{orden.UsuarioAbrioConsulta} ({orden.RolUsuarioAbrioConsulta})"); });
                            r.RelativeItem().Text(t => { t.Span("Guardó anamnesis: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioCerroConsulta) ? "—" : $"{orden.UsuarioCerroConsulta} ({orden.RolUsuarioCerroConsulta})"); });
                        });
                        info.Item().Text(t => { t.Span("Aperturas consulta: ").Bold(); t.Span($"{orden.VecesAbiertaConsulta} · Devuelta a espera: {orden.VecesDevueltaAEspera}"); });
                        var devsOrd = orden.EventosEspera.Where(e => e.Tipo == "Devuelta a espera").ToList();
                        if (devsOrd.Count > 0)
                        {
                            foreach (var dv in devsOrd.Take(5))
                            {
                                info.Item().Text($"• Devuelta ({dv.Origen}) por {dv.Usuario} ({dv.RolUsuario}) el {dv.Fecha:dd/MM HH:mm} tras {FormatearDuracionPdf(dv.DuracionAntesDeDevolver)}")
                                    .FontSize(7.6f).FontColor(Colors.Red.Darken2);
                            }
                        }
                        if (orden.TipoAutoriaConsulta is "AbiertaPorTercero" or "CerradaPorTercero" or "AtendidaPorTercero")
                        {
                            info.Item().Text(t => { t.Span("Aviso de autoría: ").Bold().FontColor(Colors.Orange.Darken3); t.Span(orden.DetalleAutoriaConsulta).FontColor(Colors.Orange.Darken3); });
                        }
                    }
                    else
                    {
                        info.Item().Text(t => { t.Span("Tomó procedimiento: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioTomoProcedimiento) ? "—" : $"{orden.UsuarioTomoProcedimiento} ({orden.RolUsuarioTomoProcedimiento})"); });
                    }
                    if (!string.IsNullOrWhiteSpace(orden.UsuarioIngresoHosp) || !string.IsNullOrWhiteSpace(orden.UsuarioAlta))
                    {
                        info.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t => { t.Span("Ingresó hospitalización: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioIngresoHosp) ? "—" : orden.UsuarioIngresoHosp); });
                            r.RelativeItem().Text(t => { t.Span("Emitió alta: ").Bold(); t.Span(string.IsNullOrWhiteSpace(orden.UsuarioAlta) ? "—" : orden.UsuarioAlta); });
                        });
                    }
                });

                col.Item().Text("Detalle de secciones recorridas").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.8f);
                        c.RelativeColumn(1.6f);
                        c.ConstantColumn(85);
                        c.ConstantColumn(85);
                        c.ConstantColumn(70);
                    });
                    table.Header(h =>
                    {
                        foreach (var titulo in new[] { "Sección / Etapa", "Responsable", "Inicio", "Fin / Estado", "Duración" })
                            h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(titulo).Bold().FontSize(8);
                    });

                    var idx = 0;
                    foreach (var e in orden.Etapas)
                    {
                        var bg = idx++ % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
                        var valores = new[]
                        {
                            e.Etapa,
                            string.IsNullOrWhiteSpace(e.Responsable) ? "Sin asignar" : e.Responsable,
                            e.Inicio.HasValue ? e.Inicio.Value.ToString("dd/MM/yyyy HH:mm") : "—",
                            e.EnCurso ? "En curso" : (e.Fin.HasValue ? e.Fin.Value.ToString("dd/MM/yyyy HH:mm") : "—"),
                            FormatearDuracionPdf(e.Duracion)
                        };
                        foreach (var val in valores)
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4.5f).Text(val);
                    }
                });
            });

            ComponerFooterTiempos(page);
        })).GeneratePdf();
    }

    public async Task<byte[]> GenerarEpicrisisPdfAsync(EpicrisisResumenCompletoDto data)
    {
        var empresaNombre = "e-ForVets · Gestión Veterinaria";
        var folioOrden = await _folios.MostrarAsync("ORDEN", data.IdOrden);
        var folioNhcl = await _folios.MostrarAsync("NHCL", data.Nhcl);

        return Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor("#1E293B"));

            page.Header().Column(h =>
            {
                h.Item().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(empresaNombre).Bold().FontSize(13).FontColor("#0F172A");
                        c.Item().Text("EPICRISIS CLÍNICA DE HOSPITALIZACIÓN").Bold().FontSize(10).FontColor("#0369A1");
                    });
                    r.ConstantItem(170).AlignRight().Column(c =>
                    {
                        c.Item().Text($"Orden #{folioOrden} · NHCL #{folioNhcl}").Bold().FontSize(9);
                        c.Item().Text($"Emisión: {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor("#64748B");
                    });
                });
                h.Item().PaddingTop(4).LineHorizontal(1).LineColor("#CBD5E1");
            });

            page.Content().PaddingTop(8).Column(col =>
            {
                col.Spacing(8);

                void SeccionTitulo(string titulo)
                {
                    col.Item().Background("#E0F2FE").PaddingVertical(3).PaddingHorizontal(6)
                        .Text(titulo).Bold().FontSize(9).FontColor("#0369A1");
                }

                // 1. Paciente y Propietario
                SeccionTitulo("1. IDENTIFICACIÓN DEL PACIENTE Y PROPIETARIO");
                col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Column(c =>
                {
                    c.Item().Text($"Paciente: {data.PacienteNombre}   |   Especie/Raza: {data.Especie} / {data.Raza}   |   Sexo: {data.Sexo}");
                    c.Item().Text($"Propietario: {data.PropietarioNombre}   |   Cédula/RUC: {data.PropietarioCedula}   |   Teléfono: {data.PropietarioTelefono}");
                    var fechaIng = (data.Ingreso?.FechaIngreso is DateTime fi ? fi.ToString("dd/MM/yyyy HH:mm") : null)
                        ?? data.FechaOrden?.ToString("dd/MM/yyyy HH:mm") ?? "—";
                    var fechaEgr = data.Epicrisis.FechaEgreso?.ToString("dd/MM/yyyy HH:mm") ?? "En curso / Alta actual";
                    c.Item().Text($"Ingreso: {fechaIng}   |   Egreso: {fechaEgr}   |   Condición de egreso: {data.Epicrisis.CondicionEgreso}");
                    c.Item().Text($"Días de estancia: {data.DiasEstancia?.ToString() ?? "—"}   |   Jaula: {(string.IsNullOrWhiteSpace(data.Ingreso?.UbicacionJaula) ? "—" : data.Ingreso!.UbicacionJaula)}   |   Médico tratante: {(string.IsNullOrWhiteSpace(data.MedicoTratante) ? "—" : data.MedicoTratante)}");
                    if (!string.IsNullOrWhiteSpace(data.Ingreso?.Indicaciones))
                        c.Item().Text($"Indicaciones de ingreso: {data.Ingreso!.Indicaciones}");
                    if (!string.IsNullOrWhiteSpace(data.Ingreso?.HidratacionFluidoterapia))
                        c.Item().Text($"Hidratación / fluidoterapia de ingreso: {data.Ingreso!.HidratacionFluidoterapia}");
                    if (!string.IsNullOrWhiteSpace(data.Ingreso?.DietaCuidados))
                        c.Item().Text($"Dieta y cuidados de ingreso: {data.Ingreso!.DietaCuidados}");
                });

                // 2. Anamnesis e Ingreso
                if (data.Anamnesis is not null || !string.IsNullOrWhiteSpace(data.Epicrisis.ResumenIngreso))
                {
                    SeccionTitulo("2. MOTIVO DE INGRESO Y ANAMNESIS INICIAL");
                    col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Column(c =>
                    {
                        c.Spacing(2);
                        if (!string.IsNullOrWhiteSpace(data.Epicrisis.ResumenIngreso))
                            c.Item().Text($"Nota del médico: {data.Epicrisis.ResumenIngreso}");
                        if (data.Anamnesis is not null)
                        {
                            if (!string.IsNullOrWhiteSpace(data.Anamnesis.Motivo)) c.Item().Text($"Motivo principal: {data.Anamnesis.Motivo}");
                            if (!string.IsNullOrWhiteSpace(data.Anamnesis.Anamnesis)) c.Item().Text($"Subjetivo (S): {data.Anamnesis.Anamnesis}");
                            if (!string.IsNullOrWhiteSpace(data.Anamnesis.Objetivo)) c.Item().Text($"Objetivo (O): {data.Anamnesis.Objetivo}");
                            if (!string.IsNullOrWhiteSpace(data.Anamnesis.Analisis)) c.Item().Text($"Análisis (A): {data.Anamnesis.Analisis}");
                            if (!string.IsNullOrWhiteSpace(data.Anamnesis.Plan)) c.Item().Text($"Plan (P): {data.Anamnesis.Plan}");
                            c.Item().Text($"Constantes de ingreso: Peso {data.Anamnesis.Peso} kg | T° {data.Anamnesis.Temperatura} °C | FC {data.Anamnesis.FrecuenciaCardiaca} lpm | FR {data.Anamnesis.FrecuenciaRespiratoria} rpm | Pronóstico: {data.Anamnesis.Pronostico}");
                        }
                    });
                }

                // 3. Diagnósticos
                if (data.Diagnosticos.Count > 0)
                {
                    SeccionTitulo($"3. DIAGNÓSTICOS ({data.Diagnosticos.Count})");
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.ConstantColumn(65); c.RelativeColumn(); c.ConstantColumn(80); });
                        t.Header(h =>
                        {
                            h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Código").Bold();
                            h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Descripción").Bold();
                            h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Tipo").Bold();
                        });
                        foreach (var d in data.Diagnosticos)
                        {
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(string.IsNullOrWhiteSpace(d.Codigo) ? "—" : d.Codigo);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(d.Descripcion);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(d.Tipo);
                        }
                    });
                }

                // 4. Evoluciones médicas
                if (data.Evoluciones.Count > 0 || !string.IsNullOrWhiteSpace(data.Epicrisis.EvolucionHospitalaria))
                {
                    SeccionTitulo($"4. EVOLUCIÓN HOSPITALARIA ({data.Evoluciones.Count})");
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.EvolucionHospitalaria))
                        col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Text($"Nota del médico: {data.Epicrisis.EvolucionHospitalaria}");
                    if (data.Evoluciones.Count > 0)
                    {
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.ConstantColumn(85); c.ConstantColumn(95); c.RelativeColumn(); });
                            t.Header(h =>
                            {
                                h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Fecha").Bold();
                                h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Médico").Bold();
                                h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text("Detalle clínico").Bold();
                            });
                            foreach (var ev in data.Evoluciones)
                            {
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"{ev.Fecha:dd/MM/yyyy HH:mm}");
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(ev.Medico);
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(ev.Descripcion);
                            }
                        });
                    }
                }

                // 5. Signos Vitales
                if (data.SignosVitales.Count > 0)
                {
                    SeccionTitulo($"5. MONITOREO DE SIGNOS VITALES ({data.SignosVitales.Count})");
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(80); c.ConstantColumn(45); c.ConstantColumn(40);
                            c.ConstantColumn(40); c.ConstantColumn(55); c.ConstantColumn(45); c.RelativeColumn();
                        });
                        t.Header(h =>
                        {
                            foreach (var lbl in new[] { "Fecha/Hora", "T°", "FC", "FR", "PAS", "Peso", "Observación" })
                                h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(lbl).Bold().FontSize(7.5f);
                        });
                        foreach (var s in data.SignosVitales)
                        {
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"{s.FechaHora:dd/MM HH:mm}").FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.Temperatura).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.FrecuenciaCardiaca).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.FrecuenciaRespiratoria).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.Presion).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.Peso).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(s.Observacion).FontSize(7.5f);
                        }
                    });
                }

                // 6. Medicación y Tratamiento Aplicado
                if (data.Medicaciones.Count > 0 || !string.IsNullOrWhiteSpace(data.Epicrisis.TratamientoIntrahospitalario))
                {
                    SeccionTitulo($"6. MEDICACIÓN Y TRATAMIENTO INTRAHOSPITALARIO ({data.Medicaciones.Count})");
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.TratamientoIntrahospitalario))
                        col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Text($"Nota del médico: {data.Epicrisis.TratamientoIntrahospitalario}");
                    if (data.Medicaciones.Count > 0)
                    {
                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c => { c.ConstantColumn(75); c.RelativeColumn(2f); c.ConstantColumn(65); c.ConstantColumn(45); c.RelativeColumn(1.5f); });
                            t.Header(h =>
                            {
                                foreach (var lbl in new[] { "Fecha/Hora", "Medicamento / Insumo", "Cantidad", "Vía", "Indicaciones / Responsable" })
                                    h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(lbl).Bold().FontSize(7.5f);
                            });
                            foreach (var m in data.Medicaciones)
                            {
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"{m.FechaHora:dd/MM} {m.HoraAplicacion}").FontSize(7.5f);
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(m.NombreProducto).FontSize(7.5f);
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"{m.Cantidad:0.##} {m.UnidadMedida}").FontSize(7.5f);
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(m.Via).FontSize(7.5f);
                                t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"{m.Indicaciones} ({m.Responsable})").FontSize(7.5f);
                            }
                        });
                    }
                }

                // 6.1 Ficha de hospitalización (medicación, alimentación y fluidoterapia indicadas)
                if (data.FichaHospitalizacion.Count > 0)
                {
                    SeccionTitulo($"FICHA DE HOSPITALIZACIÓN — INDICACIONES POR HOJA ({data.FichaHospitalizacion.Count})");
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.ConstantColumn(62); c.ConstantColumn(58); c.RelativeColumn(2f); c.RelativeColumn(1.3f); c.ConstantColumn(45); c.ConstantColumn(50); c.ConstantColumn(32); });
                        t.Header(h =>
                        {
                            foreach (var lbl in new[] { "Hoja / día", "Tipo", "Indicación", "Dosis / volumen", "Vía", "Frecuencia", "Horas" })
                                h.Cell().Background("#F1F5F9").Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(lbl).Bold().FontSize(7.5f);
                        });
                        foreach (var f in data.FichaHospitalizacion)
                        {
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text($"H{f.Hoja} · D{f.Dia} {(f.Fecha is DateTime fd ? fd.ToString("dd/MM") : "")}").FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(f.Bloque).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(f.Descripcion).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(f.Detalle).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(f.Via).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).Text(f.Ritmo).FontSize(7.5f);
                            t.Cell().Border(0.5f).BorderColor("#CBD5E1").Padding(3).AlignCenter().Text(f.HorasMarcadas.ToString()).FontSize(7.5f);
                        }
                    });
                }

                // 6.2 Notas y observaciones del personal
                if (data.Notas.Count > 0)
                {
                    SeccionTitulo($"NOTAS Y OBSERVACIONES DEL PERSONAL ({data.Notas.Count})");
                    foreach (var n in data.Notas)
                        col.Item().Text($"• {n.Fecha:dd/MM/yyyy} {n.Hora} [{n.Tipo}] {n.Texto}{(string.IsNullOrWhiteSpace(n.Responsable) ? "" : $" ({n.Responsable})")}").FontSize(8);
                }

                // 6.3 Balance hídrico
                if (data.BalanceHidrico.Count > 0)
                {
                    SeccionTitulo($"BALANCE HÍDRICO ({data.BalanceHidrico.Count})");
                    foreach (var b in data.BalanceHidrico)
                        col.Item().Text($"• {b.Fecha:dd/MM/yyyy} — Ingresos: {b.Ingresos} | Egresos: {b.Egresos} {b.Tipo}").FontSize(8);
                }

                // 7. Exámenes y Cirugías
                if (data.Examenes.Count > 0 || data.Cirugias.Count > 0 || data.Protocolos.Count > 0 || !string.IsNullOrWhiteSpace(data.Epicrisis.ProcedimientosRealizados))
                {
                    SeccionTitulo("7. EXÁMENES COMPLEMENTARIOS Y PROCEDIMIENTOS / CIRUGÍAS");
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.ProcedimientosRealizados))
                        col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Text($"Nota del médico: {data.Epicrisis.ProcedimientosRealizados}");
                    foreach (var ex in data.Examenes)
                        col.Item().Text($"• [{ex.Area}] {ex.Fecha:dd/MM/yyyy} — {ex.Nombre} ({ex.Estado}) {ex.Observacion}").FontSize(8);
                    foreach (var cir in data.Cirugias)
                        col.Item().Text($"• [Cirugía] {cir.Fecha:dd/MM/yyyy} — {cir.Procedimiento} | Cirujano: {cir.Cirujano} | Anestesiólogo: {cir.Anestesiologo}").FontSize(8);
                    foreach (var pq in data.Protocolos)
                    {
                        col.Item().Text($"• [Protocolo] {pq.Fecha:dd/MM/yyyy} — {pq.TipoCirugia} {pq.Procedimiento}{(pq.DuracionMinutos is int min ? $" ({min} min)" : "")}").FontSize(8);
                        if (!string.IsNullOrWhiteSpace(pq.Hallazgos)) col.Item().PaddingLeft(10).Text($"Hallazgos: {pq.Hallazgos}").FontSize(8);
                        if (!string.IsNullOrWhiteSpace(pq.Complicaciones)) col.Item().PaddingLeft(10).Text($"Complicaciones: {pq.Complicaciones}").FontSize(8);
                    }
                }

                // 8. Indicaciones de Alta y Egreso
                SeccionTitulo("8. CONDICIÓN DE EGRESO, INDICACIONES DE ALTA Y FIRMA");
                col.Item().Border(0.5f).BorderColor("#CBD5E1").Padding(6).Column(c =>
                {
                    c.Spacing(3);
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.Complicaciones))
                        c.Item().Text($"Complicaciones (nota del médico): {data.Epicrisis.Complicaciones}");
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.IndicacionesAlta))
                        c.Item().Text($"Indicaciones al alta (nota del médico): {data.Epicrisis.IndicacionesAlta}");
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.RecomendacionesDieta))
                        c.Item().Text($"Dieta y cuidados en casa (nota del médico): {data.Epicrisis.RecomendacionesDieta}");
                    if (data.Alta is { } alta)
                    {
                        if (alta.Fallecio)
                            c.Item().Text($"Fallecimiento: {alta.FechaFallecimiento:dd/MM/yyyy HH:mm} {(string.IsNullOrWhiteSpace(alta.CausaFallecimiento) ? "" : $"— Causa: {alta.CausaFallecimiento}")}").Bold();
                        if (!string.IsNullOrWhiteSpace(alta.CuidadosGenerales)) c.Item().Text($"Cuidados generales (formulario de alta): {alta.CuidadosGenerales}");
                        if (!string.IsNullOrWhiteSpace(alta.Permitido)) c.Item().Text($"Permitido: {alta.Permitido}");
                        if (!string.IsNullOrWhiteSpace(alta.NoPermitido)) c.Item().Text($"No permitido: {alta.NoPermitido}");
                        if (!string.IsNullOrWhiteSpace(alta.Dieta)) c.Item().Text($"Dieta (formulario de alta): {alta.Dieta}");
                        if (!string.IsNullOrWhiteSpace(alta.Medicacion)) c.Item().Text($"Medicación al alta (formulario): {alta.Medicacion}");
                    }
                    if (data.Epicrisis.ProximoControl.HasValue)
                        c.Item().Text($"Próximo control sugerido: {data.Epicrisis.ProximoControl.Value:dd/MM/yyyy HH:mm}");
                    if (data.RecetaAlta.Count > 0)
                    {
                        c.Item().PaddingTop(2).Text("Medicación prescrita al alta:").Bold();
                        foreach (var r in data.RecetaAlta)
                            c.Item().Text($"  - {r}").FontSize(8);
                    }
                    if (!string.IsNullOrWhiteSpace(data.Epicrisis.ObservacionesAdicionales))
                        c.Item().Text($"Observaciones adicionales: {data.Epicrisis.ObservacionesAdicionales}");
                    c.Item().PaddingTop(14).Text($"Médico responsable: {data.Epicrisis.MedicoResponsable}     |     Firma: _____________________________");
                });
            });

            page.Footer().AlignCenter().Text(t =>
            {
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }
}
