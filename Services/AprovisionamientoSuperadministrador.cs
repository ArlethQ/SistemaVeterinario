using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AprovisionamientoSuperadministrador
{
    internal static async Task<int> EjecutarAsync(IConfiguration configuracion, string correo, string nombre)
    {
        var clave = configuracion["Superadministracion:ClaveInicial"];
        if (string.IsNullOrEmpty(clave))
        {
            if (Console.IsInputRedirected)
            {
                Console.Error.WriteLine("Configura Superadministracion__ClaveInicial como secreto del proceso.");
                return 1;
            }
            Console.Write("Contraseña inicial: ");
            var entrada = new System.Text.StringBuilder();
            while (true)
            {
                var tecla = Console.ReadKey(intercept: true);
                if (tecla.Key == ConsoleKey.Enter) break;
                if (tecla.Key == ConsoleKey.Backspace && entrada.Length > 0) entrada.Length--;
                if (!char.IsControl(tecla.KeyChar)) entrada.Append(tecla.KeyChar);
            }
            Console.WriteLine();
            clave = entrada.ToString();
        }

        var servicios = new ServiceCollection();
        servicios.AddSingleton(configuracion);
        servicios.AddLogging();
        servicios.AddScoped<ISqlDataService, SqlDataService>();
        await using var proveedor = servicios.BuildServiceProvider();
        await using var alcance = proveedor.CreateAsyncScope();
        try
        {
            var resultado = await SuperadministracionService.CrearAsync(
                alcance.ServiceProvider.GetRequiredService<ISqlDataService>(), nombre, correo, clave, actor: null);
            if (resultado.Error is not null)
            {
                Console.Error.WriteLine(resultado.Error);
                return 1;
            }
            Console.WriteLine($"Superadministrador creado en la base de datos (usuario #{resultado.Id}).");
            return 0;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            Console.Error.WriteLine($"SQL Server rechazó el aprovisionamiento (error {ex.Number}). Verifica la conexión y la migración de superadministradores.");
            return 1;
        }
    }
}
