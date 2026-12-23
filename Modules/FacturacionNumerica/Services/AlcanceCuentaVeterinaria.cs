using Microsoft.EntityFrameworkCore;
using Simetric.Data;


namespace Simetric.Services;

public static class AlcanceCuentaVeterinaria
{
    internal const int BaseUsuario = 1_000_000;

    internal static async Task<int> ObtenerEmpresaDocumentosAsync(AppDbContext context, int usuario)
    {
        if (usuario > BaseUsuario)
            return await context.Database.SqlQuery<int>($"""
                SELECT e.idEmpresa AS [Value] FROM dbo.vt_localidades l
                JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa AND e.estado = 1
                WHERE l.loc_id = {usuario - BaseUsuario} AND ISNULL(l.loc_estado, 'A') = 'A'
                """).FirstOrDefaultAsync();

        var empresas = await context.EContaxEmpresas.AsNoTracking()
            .Where(e => e.Estado && e.IdTitular == usuario).Select(e => e.IdEmpresa).Take(2).ToArrayAsync();
        return empresas.Length == 1 ? empresas[0] : 0;
    }

    internal static Task<int> ObtenerTitularDeSaldoAsync(AppDbContext context, int usuario) => usuario <= BaseUsuario
        ? Task.FromResult(0)
        : context.Database.SqlQuery<int>($"""
            SELECT CASE WHEN e.estado = 1 AND titular.Estado = 1 THEN e.IdTitular ELSE -1 END AS [Value]
            FROM dbo.vt_localidades sede
            JOIN dbo.EMPRESA e ON e.idEmpresa = sede.idEmpresa
            LEFT JOIN dbo.Usuarios titular ON titular.IdUsuario = e.IdTitular
            WHERE sede.loc_id = {usuario - BaseUsuario} AND ISNULL(sede.loc_estado, 'A') = 'A'
            """).FirstOrDefaultAsync();

    public static async Task<int> ValidarTitularAsync(AppDbContext context, int usuario, int titular)
    {
        if (usuario == titular) return titular;
        if (usuario < BaseUsuario)
        {
            var empresa = await ObtenerEmpresaDocumentosAsync(context, usuario);
            if (empresa <= 0) return usuario;
            var valida = await context.EContaxUsuariosContexto.AsNoTracking()
                .AnyAsync(x => x.IdUsuario == titular && x.IdEmpresa == empresa && x.Estado && !x.Suspendido);
            return valida ? titular : usuario;
        }

        var titulares = await ObtenerTitularesAsync(context, usuario);
        return titulares.Contains(titular) ? titular : usuario;
    }

    internal static async Task<List<int>> ObtenerUsuariosAsync(AppDbContext context, int usuario, int titular)
    {
        var cuentas = context.Usuarios.AsNoTracking();
        if (usuario < BaseUsuario)
        {
            var empresa = await ObtenerEmpresaDocumentosAsync(context, usuario);
            if (empresa <= 0) return [];
            titular = await ValidarTitularAsync(context, usuario, titular);
            return await cuentas.Where(c => (c.IdUsuario == titular || (c.idJefe == titular && c.estadoAsociado == true)) &&
                context.EContaxUsuariosContexto.Any(x => x.IdUsuario == c.IdUsuario && x.IdEmpresa == empresa && x.Estado && !x.Suspendido))
                .Select(c => c.IdUsuario).ToListAsync();
        }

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
