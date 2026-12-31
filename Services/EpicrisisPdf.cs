using System.Globalization;
using HosvetKardex.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HosvetKardex.Web.Services;

/// <summary>
/// PDF de la epicrisis. Muestra los mismos apartados que la pantalla y deja el detalle extenso (monitoreo hora
/// por hora, aplicaciones una por una) en anexos horizontales después de la firma.
/// </summary>
internal sealed class EpicrisisPdf(EpicrisisResumenCompletoDto data, IdentidadDocumento identidad, byte[] qr,
    string folioOrden, string folioNhcl, bool incluirAnexos)
{
    private const string Azul = "#0F3D75", AzulSuave = "#EEF4FB", AzulBorde = "#BFD4EC",
        Gris = "#F7F9FC", GrisBorde = "#D7DFEA", Tinta = "#1F2937", Apagado = "#5B6B7F";

    private readonly List<EpicrisisBloqueDto> _anexos =
        incluirAnexos ? data.Secciones.SelectMany(s => s.Bloques).Where(b => b.Anexo).ToList() : [];

    public IDocument Componer() => Document.Create(documento =>
    {
        documento.Page(page =>
        {
            Pagina(page, PageSizes.A4);
            page.Header().PaddingBottom(6).Column(h =>
            {
                h.Item().ShowOnce().Element(Encabezado);
                h.Item().SkipOnce().Element(EncabezadoCorto);
            });
            page.Content().Column(Cuerpo);
        });

        if (_anexos.Count > 0)
            documento.Page(page =>
            {
                Pagina(page, PageSizes.A4.Landscape());
                page.Header().PaddingBottom(6).Element(EncabezadoCorto);
                page.Content().Column(col =>
                {
                    col.Spacing(10);
                    for (var i = 0; i < _anexos.Count; i++)
                    {
                        TituloSeccion(col, $"Anexo {i + 1}.", _anexos[i].Titulo);
                        Contenido(col, _anexos[i]);
                    }
                });
            });
    });

    private void Pagina(PageDescriptor page, PageSize papel)
    {
        page.Size(papel);
        page.Margin(20);
        page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(7.6f).FontColor(Tinta));
        page.Footer().PaddingTop(5).BorderTop(.5f).BorderColor(GrisBorde).PaddingTop(3).DefaultTextStyle(x => x.FontSize(6.6f).FontColor(Apagado)).Row(r =>
        {
            r.RelativeItem().Text($"{(string.IsNullOrWhiteSpace(identidad.Nombre) ? "Epicrisis" : identidad.Nombre.Trim())} · {data.Titulo} · Emitido el {data.LeidoEl.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}");
            r.ConstantItem(90).AlignRight().Text(t => { t.Span("Página "); t.CurrentPageNumber(); t.Span(" de "); t.TotalPages(); });
        });
    }

    // ====================================================================
    // Encabezado
    // ====================================================================
    private void Encabezado(IContainer contenedor) => contenedor.Column(h =>
    {
        h.Item().Row(topRow =>
        {
            topRow.RelativeItem().PaddingRight(10).Column(izq =>
            {
                ReportExportService.AgregarIdentidad(izq, identidad);
                izq.Item().BorderLeft(3.5f).BorderColor(Azul).PaddingLeft(8).Column(c =>
                {
                    c.Item().Text(data.Titulo.ToUpperInvariant()).Bold().FontSize(13).FontColor(Azul);
                    c.Item().PaddingTop(1).Text(Unir(Prefijo("Sucursal ", data.Sucursal), $"Orden #{folioOrden}", $"NHCL #{folioNhcl}")).FontSize(8).FontColor(Apagado);
                });
            });
            topRow.ConstantItem(48).AlignMiddle().Border(.5f).BorderColor(GrisBorde).Padding(2).Image(qr);
        });
        h.Item().PaddingTop(6).Background(AzulSuave).Border(.6f).BorderColor(AzulBorde).Padding(6).Row(r =>
        {
            r.Spacing(8);
            Tarjeta(r.RelativeItem(2.1f), "Paciente", data.PacienteNombre,
                ("Especie y raza", Unir(data.Especie, data.Raza)), ("Sexo y edad", Unir(data.Sexo, data.Edad)), ("Microchip", data.Microchip));
            Tarjeta(r.RelativeItem(1.9f), "Propietario", data.PropietarioNombre,
                ("Cédula / RUC", data.PropietarioCedula), ("Teléfono", data.PropietarioTelefono));
            Tarjeta(r.RelativeItem(1.9f), "Médico tratante", data.MedicoTratante, ("Fecha de la orden", Fecha(data.FechaOrden)));
        });
    });

    private static void Tarjeta(IContainer contenedor, string titulo, string principal, params (string Etiqueta, string Texto)[] datos) =>
        contenedor.Column(c =>
        {
            c.Item().Text(titulo).Bold().FontSize(6.8f).FontColor(Azul);
            c.Item().Text(principal.Length > 0 ? principal : "Sin registrar").Bold().FontSize(9);
            foreach (var (etiqueta, texto) in datos.Where(d => d.Texto.Length > 0))
                c.Item().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7.3f));
                    t.Span($"{etiqueta}: ").FontColor(Apagado);
                    t.Span(texto);
                });
        });

    private void EncabezadoCorto(IContainer contenedor) =>
        contenedor.BorderBottom(1).BorderColor(Azul).PaddingBottom(3).Row(r =>
        {
            r.RelativeItem().Text(t =>
            {
                t.Span(data.Titulo).Bold().FontColor(Azul);
                t.Span($"   {data.PacienteNombre}");
            });
            r.ConstantItem(170).AlignRight().Text($"Orden #{folioOrden} · NHCL #{folioNhcl}").FontColor(Apagado);
        });

    // ====================================================================
    // Cuerpo
    // ====================================================================
    private void Cuerpo(ColumnDescriptor col)
    {
        col.Spacing(6);
        var ep = data.Epicrisis;
        col.Item().Element(c => Mosaico(c,
        [
            new("Ingreso", Fecha(data.FechaIngreso)),
            new("Egreso", ep.FechaEgreso is null ? "Pendiente" : Fecha(ep.FechaEgreso)),
            .. data.TieneHospitalizacion ? [new EpicrisisValorDto("Días de estancia", data.DiasEstancia?.ToString() ?? "—")] : Array.Empty<EpicrisisValorDto>(),
            new(ep.FechaEgreso is null ? "Condición" : "Condición de egreso", ep.CondicionEgreso == "Reservado" ? "Pronóstico reservado" : ep.CondicionEgreso),
            .. data.Ingreso?.UbicacionJaula is { Length: > 0 } jaula ? [new EpicrisisValorDto("Jaula", jaula)] : Array.Empty<EpicrisisValorDto>(),
            .. ep.ProximoControl is null ? [] : new EpicrisisValorDto[] { new("Próximo control", Fecha(ep.ProximoControl)) }
        ]));

        if (data.Advertencias.Count > 0)
            col.Item().Background("#FFF7E6").Border(.6f).BorderColor("#F0C36D").Padding(5)
                .Text($"Documento incompleto: no se pudo leer {string.Join(", ", data.Advertencias)}. Vuelve a generarlo antes de entregarlo.").FontColor("#8A5A00");

        var numero = 0;
        foreach (var s in data.Secciones)
        {
            var nota = ep.Nota(s.Campo).Trim();
            if (s.Bloques.Count == 0 && nota.Length == 0) continue;
            TituloSeccion(col, $"{++numero}.", s.Titulo);
            foreach (var bloque in s.Bloques)
            {
                if (!bloque.Anexo) Bloque(col, bloque, parte: false);
                else if (_anexos.IndexOf(bloque) is >= 0 and var i)
                    col.Item().Text($"{bloque.Titulo}: ver Anexo {i + 1}.").Italic().FontSize(7).FontColor(Apagado);
            }
            if (nota.Length > 0)
                col.Item().BorderLeft(2.5f).BorderColor(Azul).Background(AzulSuave).PaddingHorizontal(7).PaddingVertical(4).Column(n =>
                {
                    n.Item().Text("Nota del médico").Bold().FontSize(6.8f).FontColor(Azul);
                    n.Item().Text(nota).LineHeight(1.25f);
                });
        }

        if (numero == 0)
            col.Item().PaddingTop(8).AlignCenter().Text("La orden todavía no tiene registros clínicos.").Italic().FontColor(Apagado);

        col.Item().ShowEntire().PaddingTop(34).AlignCenter().Width(250).BorderTop(.8f).BorderColor(Tinta).PaddingTop(3).Column(f =>
        {
            f.Item().AlignCenter().Text(ep.MedicoResponsable.Trim() is { Length: > 0 } medico ? medico : data.MedicoTratante).Bold().FontSize(8.5f);
            f.Item().AlignCenter().Text("Médico veterinario responsable").FontSize(7.2f).FontColor(Apagado);
        });
    }

    private static void TituloSeccion(ColumnDescriptor col, string numero, string titulo) =>
        col.Item().EnsureSpace(70).PaddingTop(5).BorderBottom(1.2f).BorderColor(Azul).PaddingBottom(2).Text(t =>
        {
            t.DefaultTextStyle(x => x.Bold().FontSize(10).FontColor(Azul));
            t.Span($"{numero} {titulo}");
        });

    private static void Bloque(ColumnDescriptor col, EpicrisisBloqueDto b, bool parte) =>
        col.Item().EnsureSpace(42).Element(c => parte ? c.BorderLeft(1.6f).BorderColor(AzulBorde).PaddingLeft(7) : c).Column(x =>
        {
            x.Spacing(3);
            if (b.Titulo.Length > 0)
                x.Item().Row(r =>
                {
                    r.RelativeItem().Text(t =>
                    {
                        t.Span(b.Titulo).Bold().FontSize(parte ? 7.8f : 8.6f);
                        if (b.Detalle.Length > 0) t.Span($"   {b.Detalle}").FontSize(7).FontColor(Apagado);
                    });
                    if (b.Estado.Length > 0)
                    {
                        var (fondo, letra) = b.Tono switch
                        {
                            "ok" => ("#E3F5EA", "#17663A"), "alerta" => ("#FFF2D6", "#8A5A00"), "grave" => ("#FDE6E6", "#A12622"), _ => ("#E8EDF3", "#42526B")
                        };
                        r.ConstantItem(120).AlignRight().AlignTop().Background(fondo).PaddingHorizontal(6).PaddingVertical(1.5f)
                            .Text(b.Estado).Bold().FontSize(6.8f).FontColor(letra);
                    }
                });
            Contenido(x, b);
        });

    private static void Contenido(ColumnDescriptor col, EpicrisisBloqueDto b)
    {
        if (b.Texto.Length > 0) col.Item().Text(b.Texto).LineHeight(1.25f);
        if (b.Valores.Count > 0) col.Item().Element(c => { if (b.Mosaico) Mosaico(c, b.Valores); else Valores(c, b.Valores); });
        if (b.Filas.Count > 0) col.Item().Element(c => Tabla(c, b));
        foreach (var p in b.Partes) Bloque(col, p, parte: true);
    }

    private static void Mosaico(IContainer contenedor, List<EpicrisisValorDto> valores) => contenedor.Table(t =>
    {
        // De siete en adelante, dos filas parejas en lugar de una llena y otra casi vacía.
        var columnas = valores.Count > 6 ? (valores.Count + 1) / 2 : Math.Max(valores.Count, 3);
        t.ColumnsDefinition(d => { for (var i = 0; i < columnas; i++) d.RelativeColumn(); });
        foreach (var v in valores)
            t.Cell().Padding(1.5f).Background(Gris).Border(.5f).BorderColor(AzulBorde).PaddingHorizontal(5).PaddingVertical(3).Column(c =>
            {
                c.Item().Text(v.Etiqueta).FontSize(6.3f).FontColor(Apagado);
                c.Item().Text(v.Texto).Bold().FontSize(8.4f).FontColor(Azul);
            });
    });

    /// <summary>Los datos cortos van de dos en dos; los largos ocupan todo el ancho.</summary>
    private static void Valores(IContainer contenedor, List<EpicrisisValorDto> valores) =>
        contenedor.Border(.5f).BorderColor(GrisBorde).Table(t =>
        {
            t.ColumnsDefinition(d => { d.ConstantColumn(94); d.RelativeColumn(); d.ConstantColumn(94); d.RelativeColumn(); });
            for (var i = 0; i < valores.Count; i++)
            {
                var enPar = !valores[i].Largo && i + 1 < valores.Count && !valores[i + 1].Largo;
                Dato(t, valores[i], enPar ? 1u : 3u);
                if (enPar) Dato(t, valores[++i], 1);
            }
        });

    private static void Dato(TableDescriptor t, EpicrisisValorDto valor, uint columnas)
    {
        t.Cell().Background(Gris).BorderBottom(.4f).BorderColor(GrisBorde).PaddingHorizontal(5).PaddingVertical(2.5f).Text(valor.Etiqueta).FontSize(7).FontColor(Apagado);
        t.Cell().ColumnSpan(columnas).BorderBottom(.4f).BorderColor(GrisBorde).PaddingHorizontal(5).PaddingVertical(2.5f).Text(valor.Texto).LineHeight(1.2f);
    }

    private static void Tabla(IContainer contenedor, EpicrisisBloqueDto b) => contenedor.Border(.5f).BorderColor(GrisBorde).Table(t =>
    {
        var letra = b.EsMatriz ? 5.8f : b.Columnas.Count > 9 ? 6.4f : 7;
        t.ColumnsDefinition(d => { foreach (var c in b.Columnas) d.RelativeColumn(c.Ancho); });
        t.Header(h =>
        {
            for (var i = 0; i < b.Columnas.Count; i++)
                Celda(h.Cell().Background(AzulSuave).BorderBottom(.7f).BorderColor(AzulBorde), i).Text(b.Columnas[i].Titulo).Bold().FontSize(letra).FontColor(Azul);
        });
        for (var f = 0; f < b.Filas.Count; f++)
            for (var i = 0; i < b.Columnas.Count; i++)
                Celda(t.Cell().Background(f % 2 == 0 ? "#FFFFFF" : Gris).BorderBottom(.4f).BorderColor(GrisBorde), i).Text(b.Filas[f][i]).FontSize(letra);

        IContainer Celda(IContainer celda, int columna) =>
            b.EsMatriz ? (columna == 0 ? celda : celda.AlignCenter()).PaddingHorizontal(1.5f).PaddingVertical(2) : celda.PaddingHorizontal(3).PaddingVertical(2.5f);
    });

    private static string Fecha(DateTime? fecha) => EpicrisisDocumento.Fecha(fecha) is { Length: > 0 } texto ? texto : "—";

    private static string Prefijo(string prefijo, string texto) => texto.Length > 0 ? prefijo + texto : "";

    private static string Unir(params string[] partes) => string.Join(" · ", partes.Where(x => x.Length > 0));
}
