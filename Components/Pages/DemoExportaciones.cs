using ClosedXML.Excel;
using Microsoft.JSInterop;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HosvetKardex.Web.Components.Pages;

// Exportaciones locales: nunca llaman a servicios clínicos ni escriben en producción.
internal static class DemoExportaciones
{
    internal static async Task DescargarAsync(IJSRuntime js,string nombre,string[] cabeceras,IEnumerable<string[]> filas,bool excel)
    {
        var datos=filas.ToList();
        byte[] bytes;
        if(excel)
        {
            using var libro=new XLWorkbook();
            var hoja=libro.Worksheets.Add("Demostración");
            hoja.Cell(1,1).Value="e-ForVets - DATOS FICTICIOS";
            for(int c=0;c<cabeceras.Length;c++)hoja.Cell(3,c+1).Value=cabeceras[c];
            hoja.Range(3,1,3,cabeceras.Length).Style.Font.Bold=true;
            for(int r=0;r<datos.Count;r++)for(int c=0;c<datos[r].Length;c++)hoja.Cell(r+4,c+1).Value=datos[r][c]??"";
            hoja.Columns().AdjustToContents();
            using var stream=new MemoryStream();libro.SaveAs(stream);bytes=stream.ToArray();
        }
        else
        {
            bytes=Document.Create(doc=>doc.Page(p=>{
                p.Size(PageSizes.A4.Landscape());p.Margin(28);p.DefaultTextStyle(t=>t.FontSize(9));
                p.Header().Column(col=>{col.Item().Text("e-ForVets - DEMOSTRACIÓN").Bold().FontSize(15);col.Item().Text(nombre.Replace('_',' ')).FontSize(12);});
                p.Content().PaddingTop(12).Table(table=>{
                    table.ColumnsDefinition(c=>{foreach(var _ in cabeceras)c.RelativeColumn();});
                    table.Header(h=>{foreach(var title in cabeceras)h.Cell().Background(Colors.Blue.Lighten4).Padding(5).Text(title).Bold();});
                    foreach(var row in datos)foreach(var cell in row)table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5).Text(cell??"");
                });
                p.Footer().AlignCenter().Text("Documento de prueba. Sin validez clínica, tributaria ni legal.");
            })).GeneratePdf();
        }
        await js.InvokeVoidAsync("descargarArchivoBase64","DEMO_"+nombre+(excel?".xlsx":".pdf"),excel?"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet":"application/pdf",Convert.ToBase64String(bytes));
    }
}
