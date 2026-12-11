using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AlcanceFacturacionVeterinaria
{
    internal const int BaseUsuario = 1_000_000;

    internal static Task<int?> ObtenerTitularVinculadoAsync(ISqlDataService db, SessionStateService session) =>
        session.IsAuthenticated ? ObtenerTitularVinculadoAsync(db, session.IdUser, session.Localidad) : Task.FromResult<int?>(null);

    internal static Task<int?> ObtenerTitularVinculadoAsync(ISqlDataService db, int usuario, int localidad) =>
        db.QueryFirstOrDefaultAsync<int?>("""
            SELECT e.IdTitular
            FROM dbo.vt_usuarioContexto u
            JOIN dbo.vt_localidades l ON l.loc_id = @Localidad AND l.idEmpresa = u.idEmpresa
            JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa
            JOIN dbo.Usuarios titular ON titular.IdUsuario = e.IdTitular AND titular.Estado = 1
            JOIN dbo.ECONTAX_USUARIO_CONTEXTO a ON a.id_usuario = e.IdTitular AND a.id_empresa = e.idEmpresa
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND u.user_tipouser_numero = 1
              AND ISNULL(l.loc_estado, 'A') = 'A' AND e.estado = 1 AND a.estado = 1 AND a.Suspendido = 0
              AND (
                  e.IdTitular = u.idUsuarioFacturacion
                  OR (u.idUsuarioFacturacion IS NULL AND (u.EsSuperadministrador = 1 OR LOWER(RTRIM(u.user_login)) = 'admin')
                      AND EXISTS (
                          SELECT 1 FROM dbo.ECONTAX_USUARIO_CONTEXTO contextoLocal
                          WHERE contextoLocal.id_usuario = @BaseUsuario + l.loc_id
                            AND contextoLocal.id_empresa <> e.idEmpresa
                      )
                      AND EXISTS (
                          SELECT 1 FROM dbo.vt_localidades matriz
                          WHERE matriz.loc_id = e.IdTitular - @BaseUsuario
                            AND matriz.idEmpresa = e.idEmpresa
                            AND ISNULL(matriz.loc_estado, 'A') = 'A'
                      ))
              )
            """, new { BaseUsuario, Localidad = localidad, Usuario = usuario });

    internal static async Task<int[]> ObtenerTitularesAsync(ISqlDataService db, SessionStateService session)
    {
        if (!session.IsAuthenticated || session.Localidad <= 0)
            return [];
        return await ObtenerTitularesAsync(db, session.IdUser, session.Localidad);
    }

    internal static async Task<int[]> ObtenerTitularesAsync(ISqlDataService db, int usuario, int localidad)
    {

        return (await db.QueryAsync<int>("""
            SELECT CONVERT(int, @BaseUsuario + s.loc_id)
            FROM dbo.vt_usuarioContexto u
            JOIN dbo.vt_localidades l ON l.loc_id = @Localidad AND l.idEmpresa = u.idEmpresa
            JOIN dbo.vt_localidades s ON s.idEmpresa = l.idEmpresa
                OR (l.idEmpresa IS NULL AND s.loc_id = l.loc_id)
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND ISNULL(s.loc_estado, 'A') = 'A'
              AND (
            """ + " " + AuthService.AlcanceLocalidadUsuario + ")", new { BaseUsuario, Localidad = localidad, Usuario = usuario })).ToArray();
    }

    internal static async Task<int[]> ObtenerCuentasPermitidasAsync(ISqlDataService db, int usuario, int localidad)
    {
        var cuentas = await ObtenerTitularesAsync(db, usuario, localidad);
        if (!cuentas.Contains(BaseUsuario + localidad)) return [];
        var titular = await ObtenerTitularVinculadoAsync(db, usuario, localidad);
        return titular.HasValue ? [.. cuentas.Append(titular.Value).Distinct()] : cuentas;
    }

    internal static Task<int> ObtenerEmpresaAsync(ISqlDataService db, int usuario, int localidad) =>
        db.ExecuteScalarAsync<int>("""
            SELECT u.idEmpresa FROM dbo.vt_usuarioContexto u
            JOIN dbo.vt_localidades l ON l.loc_id = @Localidad AND l.idEmpresa = u.idEmpresa
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND ISNULL(l.loc_estado, 'A') = 'A'
              AND
            """ + AuthService.AlcanceLocalidadUsuario, new { Usuario = usuario, Localidad = localidad });
}
