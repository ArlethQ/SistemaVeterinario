using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AlcanceFacturacionVeterinaria
{
    internal const int BaseUsuario = 1_000_000;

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