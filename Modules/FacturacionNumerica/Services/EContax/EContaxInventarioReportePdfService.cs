using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Simetric.DTOs.EContax;

namespace Simetric.Services.EContax;

public interface IEContaxInventarioReportePdfService
{
    byte[] Generar(EContaxInventarioReporteDto reporte);
    byte[] GenerarComprobanteMovimiento(EContaxInventarioReporteMovimientoDto movimiento, int? idEmpresa = null);
}

public sealed class EContaxInventarioReportePdfService(IIdentidadComprobantes? identidadComprobantes = null) : IEContaxInventarioReportePdfService
{
    private static readonly CultureInfo Cultura = new("es-EC");

    public byte[] Generar(EContaxInventarioReporteDto reporte)
    {
        if (reporte.Movimientos.Count == 0)
            throw new InvalidOperationException("No hay movimientos filtrados para exportar.");

        var identidad = identidadComprobantes?.Obtener(reporte.IdEmpresa);
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1.1f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(7).FontColor(Colors.Grey.Darken4));
                page.Header().Column(column =>
                {
                    AgregarIdentidad(column, identidad);
                    column.Item().Text("REPORTE DE INVENTARIO").FontSize(18).SemiBold().FontColor("#0B5B97");
                    column.Item().PaddingTop(3).Text($"Generado: {reporte.GeneradoEn:dd/MM/yyyy HH:mm}");
                });
                page.Content().PaddingTop(10).Column(column =>
                {
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Background("#EEF6FC").Padding(8).Text($"Entradas: {reporte.TotalEntradas.ToString("N2", Cultura)} ({reporte.ValorEntradas.ToString("C2", Cultura)})");
                        row.RelativeItem().Background("#FFF4EC").Padding(8).Text($"Salidas: {reporte.TotalSalidas.ToString("N2", Cultura)} ({reporte.ValorSalidas.ToString("C2", Cultura)})");
                        row.RelativeItem().Background("#F3F4F6").Padding(8).Text($"Movimientos: {reporte.Movimientos.Count:N0}");
                    });
                    column.Item().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(58);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.2f);
                            columns.ConstantColumn(52);
                            columns.ConstantColumn(62);
                            columns.ConstantColumn(62);
                            columns.RelativeColumn(1.3f);
                        });
                        table.Header(header =>
                        {
                            foreach (var titulo in new[] { "Fecha", "Producto", "Sucursal", "Movimiento", "Cantidad", "Costo unit.", "Costo total", "Lote / referencia" })
                                header.Cell().Background("#0B5B97").Padding(4).Text(titulo).FontColor(Colors.White).SemiBold();
                        });
                        foreach (var item in reporte.Movimientos)
                        {
                            table.Cell().Padding(3).Text(item.FechaMovimiento.ToLocalTime().ToString("dd/MM/yy HH:mm"));
                            table.Cell().Padding(3).Text($"{item.NombreProducto ?? $"#{item.CodigoProducto}"}\n{item.CodigoPrincipal}");
                            table.Cell().Padding(3).Text(item.NombreSucursal ?? string.Empty);
                            table.Cell().Padding(3).Text(item.TipoMovimiento);
                            table.Cell().Padding(3).AlignRight().Text(item.Cantidad.ToString("N2", Cultura));
                            table.Cell().Padding(3).AlignRight().Text(item.CostoUnitario.ToString("C2", Cultura));
                            table.Cell().Padding(3).AlignRight().Text(item.CostoTotal.ToString("C2", Cultura));
                            table.Cell().Padding(3).Text($"{item.NumeroLote ?? "-"}\n{item.Referencia ?? item.Observacion ?? "-"}");
                        }
                    });
                });
                page.Footer().AlignRight().Text("e-ForVets · Inventarios");
            });
        }).GeneratePdf();
    }

    public byte[] GenerarComprobanteMovimiento(EContaxInventarioReporteMovimientoDto m, int? idEmpresa = null)
    {
        var identidad = identidadComprobantes?.Obtener(idEmpresa);
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.6f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    AgregarIdentidad(col, identidad);
                    col.Item().Text($"COMPROBANTE DE {m.TipoMovimiento}").FontSize(16).SemiBold().FontColor("#0B5B97");
                    col.Item().PaddingTop(3).Text($"Referencia: {m.Referencia ?? "-"}  ·  Fecha: {m.FechaMovimiento.ToLocalTime():dd/MM/yyyy HH:mm}").FontSize(9).FontColor(Colors.Grey.Darken2);
                });

                page.Content().PaddingTop(16).Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Border(1).BorderColor("#D8E0EB").Padding(12).Column(box =>
                    {
                        box.Spacing(5);
                        box.Item().Text($"Producto: {m.NombreProducto ?? $"#{m.CodigoProducto}"} ({m.CodigoPrincipal ?? $"#{m.CodigoProducto}"})").SemiBold();
                        box.Item().Text($"Sucursal: {m.NombreSucursal ?? "-"}");
                        box.Item().Text($"Usuario: {m.NombreUsuario ?? $"Usuario #{m.IdUsuario}"}");
                        box.Item().Text($"Lote / Vencimiento: {(m.NumeroLote ?? "-")}{(m.FechaVencimiento.HasValue ? $" · {m.FechaVencimiento:dd/MM/yyyy}" : "")}");
                        box.Item().Text($"Cantidad: {m.Cantidad.ToString("N2", Cultura)}  ·  Costo unitario: {m.CostoUnitario.ToString("C2", Cultura)}  ·  Total: {m.CostoTotal.ToString("C2", Cultura)}");
                    });

                    col.Item().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(12).Column(box =>
                    {
                        box.Item().Text("Justificación / Observación:").SemiBold().FontSize(9).FontColor("#475569");
                        box.Item().PaddingTop(4).Text(!string.IsNullOrWhiteSpace(m.Observacion) ? m.Observacion : "Sin observación.");
                    });

                    if (!string.IsNullOrWhiteSpace(m.EvidenciaRuta))
                    {
                        var rutaRelativa = m.EvidenciaRuta.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
                        var raiz = Directory.GetCurrentDirectory();
                        var rutaFisica = ArchivosComprobantes.Existente(raiz, Path.Combine(raiz, "wwwroot"), rutaRelativa);
                        if (File.Exists(rutaFisica))
                        {
                            var imgBytes = File.ReadAllBytes(rutaFisica);
                            col.Item().PaddingTop(8).Column(imgBox =>
                            {
                                imgBox.Item().Text("Evidencia fotográfica:").SemiBold().FontSize(9).FontColor("#475569");
                                imgBox.Item().PaddingTop(6).MaxHeight(260).Image(imgBytes).FitArea();
                            });
                        }
                    }

                    col.Item().PaddingTop(28).Row(row =>
                    {
                        row.RelativeItem().Column(f =>
                        {
                            f.Item().LineHorizontal(1).LineColor("#94A3B8");
                            f.Item().PaddingTop(4).AlignCenter().Text("Responsable").FontSize(9);
                        });
                        row.ConstantItem(40);
                        row.RelativeItem().Column(f =>
                        {
                            f.Item().LineHorizontal(1).LineColor("#94A3B8");
                            f.Item().PaddingTop(4).AlignCenter().Text("Autorizado por").FontSize(9);
                        });
                    });
                });

                page.Footer().AlignRight().Text($"e-ForVets · Generado {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor(Colors.Grey.Darken1);
            });
        }).GeneratePdf();
    }

    private static void AgregarIdentidad(ColumnDescriptor columna, IdentidadComprobante? identidad)
    {
        if (identidad?.Logo is { } logo)
            columna.Item().Width(90).Height(38).Image(logo).FitArea();
        if (!string.IsNullOrWhiteSpace(identidad?.Nombre))
            columna.Item().Text(identidad.Nombre).Bold().FontSize(11);
    }
}
