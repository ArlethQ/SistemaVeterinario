using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AlcanceEmpresaClinica
{
    internal const string Empresa = """
        SELECT actor.idEmpresa
        FROM dbo.vt_usuarios actor
        INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = actor.idEmpresa AND empresa.estado = 1
        WHERE actor.user_numero = @UsuarioEmpresa AND actor.user_estado = 'A'
        """;

    // @UsuarioEmpresa se obtiene de la sesión autenticada, nunca de la pantalla.
    internal const string Localidades = """
        SELECT sede.loc_id
        FROM dbo.vt_localidades sede
        INNER JOIN dbo.vt_usuarios actor ON actor.idEmpresa = sede.idEmpresa
        INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = sede.idEmpresa AND empresa.estado = 1
        WHERE actor.user_numero = @UsuarioEmpresa AND actor.user_estado = 'A'
        """;

    internal const string Ordenes = """
        SELECT orden.ordenAten_id
        FROM dbo.vt_ordenAtencion orden
        WHERE orden.ordenAten_idlocalidad IN (
        """ + Localidades + ")";

    internal static async Task ExigirOrdenAsync(ISqlDataService db, SessionStateService sesion, int idOrden, int? nhcl = null)
    {
        if (!sesion.IsAuthenticated || idOrden <= 0 ||
            await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @Id AND ordenAten_id IN (" + Ordenes +
                ") AND (@Nhcl IS NULL OR ordenAten_nhcl = @Nhcl)",
                new { Id = idOrden, Nhcl = nhcl, UsuarioEmpresa = sesion.IdUser }) == 0)
            throw new UnauthorizedAccessException("La orden no está disponible para la empresa de la sesión.");
    }
}
