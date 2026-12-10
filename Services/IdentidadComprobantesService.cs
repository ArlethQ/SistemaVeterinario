using Dapper;
using HosvetKardex.Web.Data;
using Microsoft.Data.SqlClient;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

public sealed class IdentidadComprobantesService(ISqlDataService db, ILogger<IdentidadComprobantesService> logger) : IIdentidadComprobantes
{
    public IdentidadComprobante? Obtener(int? idEmpresa)
    {
        if (idEmpresa is not > 0)
            return null;

        // El identificador pertenece al comprobante o a su emisor resuelto por facturación.
        // Los envíos automáticos pueden generar comprobantes sin una sesión interactiva.
        try
        {
            using var conexion = new SqlConnection(db.GetConnectionString());
            return conexion.QuerySingleOrDefault<IdentidadComprobante>("""
                SELECT TRIM(nombre) AS Nombre, LogoDocumentos AS Logo
                FROM dbo.EMPRESA WHERE idEmpresa = @IdEmpresa AND estado = 1
                """, new { IdEmpresa = idEmpresa });
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "No se pudo consultar la identidad de la empresa {IdEmpresa} para el comprobante.", idEmpresa);
            return null;
        }
    }
}
