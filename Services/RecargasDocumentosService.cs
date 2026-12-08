using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.DTOs;
using Simetric.Models;

namespace HosvetKardex.Web.Services;

public sealed class RecargasDocumentosService(IDbContextFactory<AppDbContext> dbFactory)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static List<CompraDocumentosHistorialItem> LeerHistorial(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<CompraDocumentosHistorialItem>>(json, JsonOptions) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static void GuardarHistorial(Usuario titular, List<CompraDocumentosHistorialItem> historial) =>
        titular.HistorialComprasDocumentosJson = JsonSerializer.Serialize(historial, JsonOptions);

    internal async Task<T> ActualizarCuentaAsync<T>(int idTitular, Func<AppDbContext, Usuario?, Task<T>> actualizar,
        CancellationToken cancellationToken = default)
    {
        await using var dbEstrategia = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await dbEstrategia.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var titular = await db.Usuarios.FromSqlInterpolated($"""
                SELECT * FROM dbo.Usuarios WITH (UPDLOCK, HOLDLOCK) WHERE IdUsuario = {idTitular}
                """).FirstOrDefaultAsync(cancellationToken);
            var resultado = await actualizar(db, titular);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return resultado;
        });
    }
}
