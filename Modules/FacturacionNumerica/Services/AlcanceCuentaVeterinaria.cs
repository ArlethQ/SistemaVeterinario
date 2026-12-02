using Microsoft.EntityFrameworkCore;
using Simetric.Data;


namespace Simetric.Services;

public static class AlcanceCuentaVeterinaria
{
    private const int BaseUsuario = 1_000_000;

    public static async Task<int> ValidarTitularAsync(AppDbContext context, int usuario, int titular)
    {
        if (usuario < BaseUsuario || usuario == titular)
            return titular;

        var titulares = await ObtenerTitularesAsync(context, usuario);
        return titulares.Contains(titular) ? titular : usuario;
    }

    internal static async Task<List<int>> ObtenerUsuariosAsync(AppDbContext context, int usuario, int titular)
    {
        var cuentas = context.Usuarios.AsNoTracking();
        if (usuario < BaseUsuario)
            return await cuentas.Where(c => c.IdUsuario == titular || (c.idJefe == titular && c.estadoAsociado == true))
                .Select(c => c.IdUsuario).ToListAsync();

        var titulares = await ObtenerTitularesAsync(context, usuario);
        if (!titulares.Contains(titular))
            titular = usuario;
        return await cuentas.Where(c => titulares.Contains(c.IdUsuario) &&
                (c.IdUsuario == titular || (c.idJefe == titular && c.estadoAsociado == true)))
            .Select(c => c.IdUsuario).ToListAsync();
    }

    internal static Task<List<int>> ObtenerTitularesAsync(AppDbContext context, int usuario)
    {
        var sede = usuario - BaseUsuario;
        return context.Database.SqlQuery<int>($"""
            SELECT CONVERT(int, {BaseUsuario} + destino.loc_id) AS [Value]
            FROM dbo.vt_localidades origen
            JOIN dbo.vt_localidades destino ON destino.idEmpresa = origen.idEmpresa
                OR (origen.idEmpresa IS NULL AND destino.loc_id = origen.loc_id)
            WHERE origen.loc_id = {sede}
              AND ISNULL(origen.loc_estado, 'A') = 'A'
              AND ISNULL(destino.loc_estado, 'A') = 'A'
            """).ToListAsync();
    }
}
