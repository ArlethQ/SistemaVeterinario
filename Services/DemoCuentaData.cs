using Dapper;
using Microsoft.Data.SqlClient;

namespace HosvetKardex.Web.Services;

// Dedicated connection for the demo account registry. No clinical schema
// compatibility checks, production actor or SQL session context are applied.
public sealed class DemoCuentaData(IConfiguration configuration)
{
    private SqlConnection Crear() => new(new SqlConnectionStringBuilder(
        configuration.GetConnectionString("DemoCuentasConnection")
        ?? configuration.GetConnectionString("VeterinariaConnection")
        ?? throw new InvalidOperationException("No se configuró el registro de demos."))
        { ConnectTimeout = 15, ApplicationName = "ForVets.DemoCuentas" }.ConnectionString);

    internal async Task<T?> ExecuteScalarAsync<T>(string comando, object? parametros = null)
    {
        await using var cn = Crear();
        return await cn.ExecuteScalarAsync<T>(comando, parametros);
    }
    internal async Task<int> ExecuteAsync(string comando, object? parametros = null)
    {
        await using var cn = Crear();
        return await cn.ExecuteAsync(comando, parametros);
    }
    internal async Task<IEnumerable<T>> QueryAsync<T>(string comando, object? parametros = null)
    {
        await using var cn = Crear();
        return await cn.QueryAsync<T>(comando, parametros);
    }
    internal async Task<T?> QueryFirstOrDefaultAsync<T>(string comando, object? parametros = null)
    {
        await using var cn = Crear();
        return await cn.QueryFirstOrDefaultAsync<T>(comando, parametros);
    }
}
