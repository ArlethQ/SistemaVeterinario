using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AlcanceFacturacionVeterinaria
{
    internal const int BaseUsuario = 1_000_000;

    internal static Task<int?> ObtenerTitularVinculadoAsync(ISqlDataService db, SessionStateService session) =>
        db.QueryFirstOrDefaultAsync<int?>("""
            SELECT e.IdTitular
            FROM dbo.vt_usuarios u
            JOIN dbo.vt_localidades l ON l.loc_id = @Localidad AND l.idEmpresa = u.idEmpresa
            JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa AND e.IdTitular = u.idUsuarioFacturacion
            JOIN dbo.Usuarios titular ON titular.IdUsuario = e.IdTitular AND titular.Estado = 1
            JOIN dbo.ECONTAX_USUARIO_CONTEXTO a ON a.id_usuario = e.IdTitular AND a.id_empresa = e.idEmpresa
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND u.user_tipouser_numero = 1
              AND ISNULL(l.loc_estado, 'A') = 'A' AND e.estado = 1 AND a.estado = 1 AND a.Suspendido = 0
            """, new { Localidad = session.Localidad, Usuario = session.IdUser });

    internal static async Task<int[]> ObtenerTitularesAsync(ISqlDataService db, SessionStateService session)
    {
        if (!session.IsAuthenticated || session.Localidad <= 0)
            return [];

        return (await db.QueryAsync<int>("""
            SELECT CONVERT(int, @BaseUsuario + s.loc_id)
            FROM dbo.vt_usuarios u
            JOIN dbo.vt_localidades actual ON actual.loc_id = @Localidad
            LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = actual.idEmpresa
            JOIN dbo.vt_localidades s ON s.idEmpresa = actual.idEmpresa
                OR (actual.idEmpresa IS NULL AND s.loc_id = actual.loc_id)
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
              AND ISNULL(actual.loc_estado, 'A') = 'A'
              AND ISNULL(s.loc_estado, 'A') = 'A'
              AND ((actual.idEmpresa = u.idEmpresa AND e.estado = 1)
                   OR (actual.idEmpresa IS NULL AND u.idEmpresa IS NULL))
            """, new { BaseUsuario, Localidad = session.Localidad, Usuario = session.IdUser })).ToArray();
    }
}
