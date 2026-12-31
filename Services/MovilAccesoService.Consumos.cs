using System.Globalization;
using HosvetKardex.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public async Task<List<Dictionary<string, object?>>> EnriquecerResumenConsumosMovilAsync(
        AlcanceMovil a,
        List<OrdenProformaResumenDto> ordenes,
        IAdmisionFacturacionService admision)
    {
        if (ordenes.Count == 0) return [];

        var resultado = new List<Dictionary<string, object?>>();
        var detalles = await Task.WhenAll(
            ordenes.Select(o => admision.ObtenerDetalleProformaMovilAsync(a.IdEmpresa, a.PaCodigo, o.IdOrden)));

        for (int i = 0; i < ordenes.Count; i++)
        {
            var ord = ordenes[i];
            var det = detalles[i];
            if (det is null) continue;

            var items = det.Items.Where(x => x.Seleccionado && x.Cantidad > 0 && x.PrecioUnitario > 0).ToList();
            if (items.Count == 0 && !ord.PendienteAlta) continue;

            var tarifas = await ObtenerMapaTarifaIvaProductosAsync(a.IdEmpresa, items.Select(x => x.CodigoItemBc));
            decimal subCons = 0m, subHosp = 0m, subQuir = 0m, totalIva = 0m;
            foreach (var it in items)
            {
                var mod = (it.OrigenModulo ?? string.Empty).Trim().ToUpperInvariant();
                if (mod == "HOSPITALIZACION") subHosp += it.Subtotal;
                else if (mod == "QUIROFANO") subQuir += it.Subtotal;
                else subCons += it.Subtotal;

                decimal pct = ResolverTarifaIva(tarifas, it.CodigoItemBc);
                totalIva += Math.Round(it.Subtotal * pct / 100m, 2, MidpointRounding.AwayFromZero);
            }

            decimal subtotal = Math.Round(subCons + subHosp + subQuir, 2, MidpointRounding.AwayFromZero);
            totalIva = Math.Round(totalIva, 2, MidpointRounding.AwayFromZero);

            resultado.Add(new Dictionary<string, object?>
            {
                ["idOrden"] = ord.IdOrden,
                ["folioOrden"] = ord.FolioOrden,
                ["sucursalOrden"] = ord.SucursalOrden,
                ["nhcl"] = ord.Nhcl,
                ["mascotaNombre"] = ord.MascotaNombre,
                ["especie"] = ord.Especie,
                ["medicoTratante"] = ord.MedicoTratante,
                ["fechaOrden"] = ord.FechaOrden.ToString("yyyy-MM-dd"),
                ["etapaActual"] = EtiquetaEtapaConsumo(ord),
                ["pendienteAlta"] = ord.PendienteAlta,
                ["cantidadItems"] = items.Count,
                ["totalConsultaServiciosFarmacia"] = Math.Round(subCons, 2, MidpointRounding.AwayFromZero),
                ["totalHospitalizacion"] = Math.Round(subHosp, 2, MidpointRounding.AwayFromZero),
                ["totalQuirofano"] = Math.Round(subQuir, 2, MidpointRounding.AwayFromZero),
                ["subtotal"] = subtotal,
                ["iva"] = totalIva,
                ["total"] = Math.Round(subtotal + totalIva, 2, MidpointRounding.AwayFromZero)
            });
        }

        return resultado;
    }

    public async Task<Dictionary<string, object?>> ConstruirDetalleConsumoMovilAsync(
        AlcanceMovil a,
        OrdenProformaResumenDto proforma)
    {
        var items = proforma.Items.Where(x => x.Seleccionado && x.Cantidad > 0 && x.PrecioUnitario > 0).ToList();
        var tarifas = await ObtenerMapaTarifaIvaProductosAsync(a.IdEmpresa, items.Select(x => x.CodigoItemBc));

        decimal subCons = 0m, subHosp = 0m, subQuir = 0m, totalIva = 0m;
        var lineas = new List<Dictionary<string, object?>>();

        foreach (var it in items)
        {
            var mod = (it.OrigenModulo ?? string.Empty).Trim().ToUpperInvariant();
            if (mod == "HOSPITALIZACION") subHosp += it.Subtotal;
            else if (mod == "QUIROFANO") subQuir += it.Subtotal;
            else subCons += it.Subtotal;

            decimal pct = ResolverTarifaIva(tarifas, it.CodigoItemBc);
            decimal valIva = Math.Round(it.Subtotal * pct / 100m, 2, MidpointRounding.AwayFromZero);
            totalIva += valIva;

            lineas.Add(new Dictionary<string, object?>
            {
                ["idRegistro"] = it.IdRegistro,
                ["origenModulo"] = EtiquetaModuloConsumo(mod),
                ["moduloClave"] = mod,
                ["codigo"] = it.CodigoItemBc,
                ["descripcion"] = it.DescripcionItem,
                ["unidad"] = string.IsNullOrWhiteSpace(it.UnidadMedida) ? "UNIDAD" : it.UnidadMedida,
                ["cantidad"] = it.Cantidad,
                ["precioUnitario"] = it.PrecioUnitario,
                ["subtotal"] = it.Subtotal,
                ["tarifaIva"] = pct,
                ["valorIva"] = valIva,
                ["total"] = Math.Round(it.Subtotal + valIva, 2, MidpointRounding.AwayFromZero),
                ["fechaCargo"] = it.FechaCargo.ToString("yyyy-MM-dd")
            });
        }

        decimal subtotal = Math.Round(subCons + subHosp + subQuir, 2, MidpointRounding.AwayFromZero);
        totalIva = Math.Round(totalIva, 2, MidpointRounding.AwayFromZero);

        return new Dictionary<string, object?>
        {
            ["idOrden"] = proforma.IdOrden,
            ["folioOrden"] = proforma.FolioOrden,
            ["sucursalOrden"] = proforma.SucursalOrden,
            ["nhcl"] = proforma.Nhcl,
            ["mascotaNombre"] = proforma.MascotaNombre,
            ["especie"] = proforma.Especie,
            ["medicoTratante"] = proforma.MedicoTratante,
            ["fechaOrden"] = proforma.FechaOrden.ToString("yyyy-MM-dd"),
            ["etapaActual"] = EtiquetaEtapaConsumo(proforma),
            ["pendienteAlta"] = proforma.PendienteAlta,
            ["totalConsultaServiciosFarmacia"] = Math.Round(subCons, 2, MidpointRounding.AwayFromZero),
            ["totalHospitalizacion"] = Math.Round(subHosp, 2, MidpointRounding.AwayFromZero),
            ["totalQuirofano"] = Math.Round(subQuir, 2, MidpointRounding.AwayFromZero),
            ["subtotal"] = subtotal,
            ["iva"] = totalIva,
            ["total"] = Math.Round(subtotal + totalIva, 2, MidpointRounding.AwayFromZero),
            ["items"] = lineas
        };
    }

    public async Task<(byte[] Pdf, string NombreArchivo)> GenerarProformaMovilPdfAsync(
        AlcanceMovil a,
        OrdenProformaResumenDto proforma)
    {
        var detalle = await ConstruirDetalleConsumoMovilAsync(a, proforma);
        var items = (List<Dictionary<string, object?>>)detalle["items"]!;
        var empresaInfo = await db.QueryFirstOrDefaultAsync<(string Nombre, byte[]? Logo)>(
            """
            SELECT TOP (1)
                COALESCE(NULLIF(LTRIM(RTRIM(nombre)), ''), NULLIF(LTRIM(RTRIM(NOMBREEMPRESA)), ''), 'Clínica Veterinaria') AS Nombre,
                LogoDocumentos AS Logo
            FROM dbo.EMPRESA WITH (NOLOCK)
            WHERE idEmpresa = @IdEmpresa;
            """,
            new { a.IdEmpresa });
        string nombreClinica = string.IsNullOrWhiteSpace(empresaInfo.Nombre) ? "Clínica Veterinaria" : empresaInfo.Nombre.Trim();
        byte[]? logoClinica = empresaInfo.Logo is { Length: > 0 } ? empresaInfo.Logo : null;

        decimal subCons = Convert.ToDecimal(detalle["totalConsultaServiciosFarmacia"]);
        decimal subHosp = Convert.ToDecimal(detalle["totalHospitalizacion"]);
        decimal subQuir = Convert.ToDecimal(detalle["totalQuirofano"]);
        decimal subtotal = Convert.ToDecimal(detalle["subtotal"]);
        decimal iva = Convert.ToDecimal(detalle["iva"]);
        decimal total = Convert.ToDecimal(detalle["total"]);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor("#0A2540"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        if (logoClinica is not null)
                            row.ConstantItem(64).PaddingRight(10).Height(38).Image(logoClinica).FitArea();
                        row.RelativeItem().AlignMiddle().Column(c =>
                        {
                            c.Item().Text(nombreClinica).Bold().FontSize(13).FontColor("#0A2540");
                            c.Item().Text("RESUMEN DE CONSUMOS (PROFORMA)").Bold().FontSize(11).FontColor("#EF6C00");
                        });
                        row.ConstantItem(150).AlignRight().Column(c =>
                        {
                            c.Item().Text(string.IsNullOrWhiteSpace(proforma.FolioOrden) ? "Orden sin folio" : $"Orden #{proforma.FolioOrden}").Bold().FontSize(11);
                            c.Item().Text(proforma.SucursalOrden).FontSize(8.5f);
                            c.Item().Text($"Fecha: {proforma.FechaOrden:dd/MM/yyyy}").FontSize(8.5f).FontColor("#64748B");
                        });
                    });
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor("#FFE0B2");
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Background("#FFFDF8").Border(1).BorderColor("#FFE0B2").Padding(10).Row(r =>
                    {
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Mascota: {proforma.MascotaNombre} ({proforma.Especie})").Bold();
                            c.Item().Text($"Profesional: {proforma.MedicoTratante}").FontSize(8.5f);
                        });
                        r.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Tutor: {proforma.ClienteNombre}").Bold();
                            c.Item().Text($"C.I./RUC: {proforma.ClienteCedula}").FontSize(8.5f);
                        });
                    });

                    col.Item().Height(10);

                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(7).Column(c =>
                        {
                            c.Item().Text("Consulta / Farmacia").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"${subCons:0.00}").Bold().FontSize(10.5f);
                        });
                        r.ConstantItem(6);
                        r.RelativeItem().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(7).Column(c =>
                        {
                            c.Item().Text("Hospitalización").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"${subHosp:0.00}").Bold().FontSize(10.5f);
                        });
                        r.ConstantItem(6);
                        r.RelativeItem().Background("#F8FAFC").Border(1).BorderColor("#E2E8F0").Padding(7).Column(c =>
                        {
                            c.Item().Text("Cirugía / Quirófano").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"${subQuir:0.00}").Bold().FontSize(10.5f);
                        });
                    });

                    col.Item().Height(12);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(80);
                            cols.RelativeColumn();
                            cols.ConstantColumn(45);
                            cols.ConstantColumn(55);
                            cols.ConstantColumn(55);
                            cols.ConstantColumn(50);
                            cols.ConstantColumn(58);
                        });

                        table.Header(h =>
                        {
                            static IContainer Th(IContainer c) => c.Background("#FFF3E0").Padding(5).BorderBottom(1).BorderColor("#FFCC80");
                            h.Cell().Element(Th).Text("Área").Bold().FontSize(8);
                            h.Cell().Element(Th).Text("Descripción").Bold().FontSize(8);
                            h.Cell().Element(Th).AlignRight().Text("Cant.").Bold().FontSize(8);
                            h.Cell().Element(Th).AlignRight().Text("P. Unit.").Bold().FontSize(8);
                            h.Cell().Element(Th).AlignRight().Text("Subtotal").Bold().FontSize(8);
                            h.Cell().Element(Th).AlignRight().Text("IVA").Bold().FontSize(8);
                            h.Cell().Element(Th).AlignRight().Text("Total").Bold().FontSize(8);
                        });

                        foreach (var it in items)
                        {
                            static IContainer Td(IContainer c) => c.Padding(4.5f).BorderBottom(0.5f).BorderColor("#E2E8F0");
                            table.Cell().Element(Td).Text(Convert.ToString(it["origenModulo"]) ?? "").FontSize(8);
                            table.Cell().Element(Td).Text(Convert.ToString(it["descripcion"]) ?? "").FontSize(8);
                            table.Cell().Element(Td).AlignRight().Text(Convert.ToDecimal(it["cantidad"]).ToString("0.##", CultureInfo.InvariantCulture)).FontSize(8);
                            table.Cell().Element(Td).AlignRight().Text($"${Convert.ToDecimal(it["precioUnitario"]):0.00}").FontSize(8);
                            table.Cell().Element(Td).AlignRight().Text($"${Convert.ToDecimal(it["subtotal"]):0.00}").FontSize(8);
                            table.Cell().Element(Td).AlignRight().Text($"${Convert.ToDecimal(it["valorIva"]):0.00}").FontSize(8);
                            table.Cell().Element(Td).AlignRight().Text($"${Convert.ToDecimal(it["total"]):0.00}").Bold().FontSize(8);
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Width(210).Column(t =>
                    {
                        t.Item().Row(r =>
                        {
                            r.RelativeItem().Text("Subtotal:").FontColor("#64748B");
                            r.ConstantItem(80).AlignRight().Text($"${subtotal:0.00}").Bold();
                        });
                        t.Item().Row(r =>
                        {
                            r.RelativeItem().Text("IVA estimado:").FontColor("#64748B");
                            r.ConstantItem(80).AlignRight().Text($"${iva:0.00}").Bold();
                        });
                        t.Item().PaddingTop(4).BorderTop(1).BorderColor("#FFE0B2").Row(r =>
                        {
                            r.RelativeItem().Text("Total estimado:").Bold().FontSize(11);
                            r.ConstantItem(80).AlignRight().Text($"${total:0.00}").Bold().FontSize(11).FontColor("#EF6C00");
                        });
                    });

                    col.Item().PaddingTop(14).Text("Documento informativo · Los valores son referenciales y se liquidan y facturan en caja al finalizar la atención.")
                        .Italic().FontSize(8.5f).FontColor("#64748B");
                });

                page.Footer().AlignCenter().Text($"Generado por {nombreClinica}").FontSize(8).FontColor("#94A3B8");
            });
        });

        return (doc.GeneratePdf(), $"Resumen_Consumos_Orden_{proforma.IdOrden}.pdf");
    }

    private async Task<Dictionary<string, decimal>> ObtenerMapaTarifaIvaProductosAsync(int idEmpresa, IEnumerable<string?> codigos)
    {
        var lista = codigos
            .Select(c => (c ?? string.Empty).Trim())
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (lista.Length == 0)
            return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        var rows = await db.QueryAsync<(string Cod, string CodPrin, string? CodImp, string? Pct)>(
            """
            SELECT
                RTRIM(CAST(p.CODIGO AS varchar(50))) AS Cod,
                RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')) AS CodPrin,
                RTRIM(ISNULL(p.CODIGOIMPUESTO, '')) AS CodImp,
                RTRIM(ISNULL(p.PORCENTAJEIMPUESTO, '')) AS Pct
            FROM dbo.PRODUCTO p WITH (NOLOCK)
            WHERE p.IDEMPRESA = @IdEmpresa
              AND (CAST(p.CODIGO AS varchar(50)) IN @Codigos
                   OR RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')) IN @Codigos);
            """,
            new { IdEmpresa = idEmpresa, Codigos = lista });

        var mapa = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows)
        {
            decimal tarifa = NormalizarTarifaIvaSri(r.CodImp, r.Pct);
            if (!string.IsNullOrWhiteSpace(r.Cod)) mapa[r.Cod] = tarifa;
            if (!string.IsNullOrWhiteSpace(r.CodPrin)) mapa[r.CodPrin] = tarifa;
        }
        return mapa;
    }

    private static decimal ResolverTarifaIva(Dictionary<string, decimal> mapa, string? codigo)
    {
        var key = (codigo ?? string.Empty).Trim();
        return key.Length > 0 && mapa.TryGetValue(key, out var pct) ? pct : 0m;
    }

    private static decimal NormalizarTarifaIvaSri(string? codImp, string? pctRaw)
    {
        if (!string.Equals((codImp ?? string.Empty).Trim(), "2", StringComparison.OrdinalIgnoreCase))
            return 0m;
        if (string.IsNullOrWhiteSpace(pctRaw)) return 0m;
        var limpio = new string(pctRaw.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray()).Replace(',', '.');
        if (!decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var val))
            return 0m;
        if (val > 0m && val <= 1m) val *= 100m;

        var codigo = (int)Math.Round(val, 0, MidpointRounding.AwayFromZero);
        return codigo switch
        {
            0 => 0m,
            2 => 12m,
            3 => 14m,
            4 => 15m,
            5 => 5m,
            6 => 0m,
            7 => 0m,
            8 => 8m,
            10 => 13m,
            13 => 10m,
            14 => 3m,
            15 => 15m,
            _ => Math.Max(0m, decimal.Round(val, 0, MidpointRounding.AwayFromZero))
        };
    }

    private static string EtiquetaEtapaConsumo(OrdenProformaResumenDto ord)
    {
        if (ord.PendienteAlta) return "En atención";
        return string.IsNullOrWhiteSpace(ord.EtapaActual) ? "Por facturar" : ord.EtapaActual;
    }

    private static string EtiquetaModuloConsumo(string mod) => mod switch
    {
        "HOSPITALIZACION" => "Hospitalización",
        "QUIROFANO" => "Quirófano / Cirugía",
        "FARMACIA" => "Farmacia",
        "LABORATORIO" => "Laboratorio",
        "IMAGEN" => "Imagen",
        "FISIOTERAPIA" => "Fisioterapia",
        "VACUNACION" => "Vacunación",
        "PROCEDIMIENTO" => "Procedimiento",
        _ => "Consulta"
    };
}
