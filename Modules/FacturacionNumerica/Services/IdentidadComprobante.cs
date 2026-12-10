using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Simetric.Services;

public interface IIdentidadComprobantes
{
    IdentidadComprobante? Obtener(int? idEmpresa);
}

public sealed record IdentidadComprobante(string Nombre, byte[]? Logo)
{
    internal static void ComponerEncabezado(IContainer contenedor, IdentidadComprobante? identidad, string? razonSocial,
        Action<IContainer> componerDocumento)
    {
        if (string.IsNullOrWhiteSpace(identidad?.Nombre) ||
            string.Equals(identidad.Nombre, razonSocial?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            componerDocumento(contenedor);
            return;
        }

        contenedor.Column(columna =>
        {
            columna.Item().PaddingBottom(4).Text(identidad.Nombre).Bold().FontSize(11);
            columna.Item().Element(componerDocumento);
        });
    }
}
