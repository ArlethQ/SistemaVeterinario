using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Simetric.Data;
using Simetric.DTOs.EContax;
using Simetric.Models;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed class EContaxTenantService
{
    public const string RolJefeEmpresa = "JEFE_EMPRESA";
    public const string RolAdminSucursal = "ADMIN_SUCURSAL";
    public const string RolUsuarioSucursal = "USUARIO_SUCURSAL";
    private static readonly ConcurrentDictionary<int, bool> _localidadesSincronizadas = new();

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IConfiguration? _configuration;

    internal bool EmpresasGestionadasPorPlataforma { get; }

    public EContaxTenantService(IDbContextFactory<AppDbContext> dbFactory, IConfiguration? configuration = null,
        bool empresasGestionadasPorPlataforma = false)
    {
        _dbFactory = dbFactory;
        _configuration = configuration;
        EmpresasGestionadasPorPlataforma = empresasGestionadasPorPlataforma;
    }

    internal void ExigirEmpresaCreadaPorPlataforma()
    {
        if (EmpresasGestionadasPorPlataforma)
            throw new InvalidOperationException("La empresa debe ser creada y vinculada por un superadministrador.");
    }

    public async Task<EContaxUserContext> GetContextAsync(int userId)
    {
        if (userId <= 0)
            throw new InvalidOperationException("Sesion no valida.");

        await using var context = await _dbFactory.CreateDbContextAsync();
        return await GetContextAsync(context, userId);
    }

    public async Task<EContaxUserContext> GetContextAsync(AppDbContext context, int userId)
    {
        var usuario = await context.Usuarios
            .AsNoTracking()
            .Where(u => u.IdUsuario == userId && u.Estado == true)
            .Select(u => new
            {
                u.IdUsuario,
                u.idJefe,
                u.estadoAsociado,
                u.NombreEmpresa,
                u.Email
            })
            .FirstOrDefaultAsync();

        if (usuario is null)
            throw new InvalidOperationException("Usuario no encontrado.");

        var empresaVeterinaria = await ObtenerEmpresaVeterinariaAsync(context, userId);
        if (empresaVeterinaria.HasValue && usuario.estadoAsociado == true && usuario.idJefe is > 0)
            await ExigirTitularVeterinarioAsync(context, usuario.idJefe.Value, empresaVeterinaria.Value);

        var asignacion = await context.EContaxUsuariosContexto
            .FirstOrDefaultAsync(x => x.IdUsuario == userId);
        if (asignacion is not null)
        {
            if (asignacion.Suspendido)
                throw new InvalidOperationException("Tu acceso a esta empresa del módulo contable está suspendido.");
            if (!asignacion.Estado)
                throw new InvalidOperationException("La cuenta no está vinculada a una empresa del módulo contable.");
            if (empresaVeterinaria.HasValue && asignacion.IdEmpresa != empresaVeterinaria.Value)
            {
                var localidadId = userId - 1_000_000;
                if (!string.Equals(usuario.Email, $"facturacion-localidad-{localidadId}@local.invalid",
                        StringComparison.OrdinalIgnoreCase) ||
                    !await CorregirAsignacionLocalidadAsync(context, asignacion, localidadId, empresaVeterinaria.Value))
                    throw new InvalidOperationException("El contexto contable corresponde a otra empresa.");
            }
            var empresa = await context.EContaxEmpresas
                .SingleAsync(x => x.IdEmpresa == asignacion.IdEmpresa);
            if (!empresa.Estado)
                throw new InvalidOperationException("La empresa no está habilitada.");
            var emisorActivo = await context.Emisores
                .AsNoTracking()
                .Where(x => (x.IdEmpresa == asignacion.IdEmpresa || x.IdUsuario == userId) && x.Estado && x.IdUsuario.HasValue)
                .OrderBy(x => x.Codigo)
                .FirstOrDefaultAsync();
            if (empresa.IdTitular is null && emisorActivo?.IdUsuario is > 0)
            {
                if (empresaVeterinaria.HasValue)
                    await ExigirTitularVeterinarioAsync(context, emisorActivo.IdUsuario.Value, empresaVeterinaria.Value);
                empresa.IdTitular = emisorActivo.IdUsuario;
                if (!await context.EContaxSucursales.AnyAsync(x => x.IdEmpresa == empresa.IdEmpresa))
                    context.EContaxSucursales.Add(new EContaxSucursal { IdEmpresa = empresa.IdEmpresa, IdSucursal = emisorActivo.IdSucursal ?? 1, Nombre = "Matriz", Codigo = "001" });
                await context.SaveChangesAsync();
            }
            var titular = empresa.IdTitular ?? emisorActivo?.IdUsuario ?? 0;
            if (empresaVeterinaria.HasValue)
                await ExigirTitularVeterinarioAsync(context, titular, empresaVeterinaria.Value);
            if (titular <= 0)
                throw new InvalidOperationException("La empresa no tiene un emisor activo con cuenta principal.");
            await SincronizarLocalidadesVeterinariaSiAplicaAsync(context, asignacion.IdEmpresa, _configuration);
            var jefe = titular == userId;
            if (jefe && asignacion.IdSucursal is not > 0)
            {
                var sucursalPredeterminada = await context.EContaxSucursales
                    .Where(x => x.IdEmpresa == asignacion.IdEmpresa && x.Estado)
                    .OrderBy(x => x.IdSucursal == 1 ? 0 : 1)
                    .ThenBy(x => x.IdSucursal)
                    .Select(x => (int?)x.IdSucursal)
                    .FirstOrDefaultAsync();
                if (sucursalPredeterminada is > 0)
                {
                    asignacion.IdSucursal = sucursalPredeterminada;
                    asignacion.FechaActualizacion = DateTime.UtcNow;
                    await context.SaveChangesAsync();
                }
            }
            if (!jefe && !await context.EContaxSucursales.AnyAsync(x => x.IdEmpresa == asignacion.IdEmpresa &&
                x.IdSucursal == asignacion.IdSucursal && x.Estado))
                throw new InvalidOperationException("La sucursal no está habilitada.");
            return new(userId, titular, asignacion.IdEmpresa, asignacion.IdSucursal,
                jefe ? RolJefeEmpresa : asignacion.EsAdminSucursal ? RolAdminSucursal : RolUsuarioSucursal, jefe);
        }

        var ownerId = usuario.estadoAsociado == true && usuario.idJefe is > 0
            ? usuario.idJefe.Value
            : usuario.IdUsuario;

        // La primera cuenta que entra con un emisor activo crea su propia empresa.
        // Nunca depende de una cuenta ajena para usar la licencia que adquirió.
        if (userId == ownerId)
        {
            var emisor = await context.Emisores
                .Where(x => x.IdUsuario == userId && x.Estado)
                .OrderBy(x => x.Codigo)
                .FirstOrDefaultAsync();
            if (emisor is not null)
            {
                var empresaIdInicial = emisor.IdEmpresa ?? empresaVeterinaria ?? userId;
                if (empresaVeterinaria.HasValue && empresaIdInicial != empresaVeterinaria.Value)
                    throw new InvalidOperationException("El emisor corresponde a otra empresa.");
                var sucursalIdInicial = emisor.IdSucursal ?? 1;
                emisor.IdEmpresa ??= empresaIdInicial;
                emisor.IdSucursal ??= sucursalIdInicial;
                var empresaInicial = await context.EContaxEmpresas.FindAsync(empresaIdInicial);
                if (empresaInicial is null)
                {
                    ExigirEmpresaCreadaPorPlataforma();
                    empresaInicial = new EContaxEmpresa { IdEmpresa = empresaIdInicial, Nombre = emisor.RazonSocial ?? $"Empresa {empresaIdInicial}", Ruc = emisor.Ruc, IdTitular = userId };
                    context.EContaxEmpresas.Add(empresaInicial);
                }
                else if (empresaInicial.IdTitular is null)
                    empresaInicial.IdTitular = userId;

                if (!await context.EContaxSucursales.AnyAsync(x => x.IdEmpresa == empresaIdInicial && x.IdSucursal == sucursalIdInicial))
                    context.EContaxSucursales.Add(new EContaxSucursal { IdEmpresa = empresaIdInicial, IdSucursal = sucursalIdInicial, Nombre = "Matriz", Codigo = "001" });

                context.EContaxUsuariosContexto.Add(new EContaxUsuarioContexto { IdUsuario = userId, IdEmpresa = empresaIdInicial, IdSucursal = sucursalIdInicial });
                await context.SaveChangesAsync();
                await SincronizarLocalidadesVeterinariaSiAplicaAsync(context, empresaIdInicial, _configuration);
                return new(userId, userId, empresaIdInicial, sucursalIdInicial, RolJefeEmpresa, true);
            }
        }

        var rol = await GetRolUsuarioAsync(context, userId, ownerId);
        var contexto = await context.EContaxUsuariosContexto
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdUsuario == userId && x.Estado);

        contexto ??= await context.EContaxUsuariosContexto
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdUsuario == ownerId && x.Estado);

        var empresaId = contexto?.IdEmpresa ?? await ResolveEmpresaFallbackAsync(context, ownerId);
        var sucursalId = contexto?.IdSucursal ?? await ResolveSucursalFallbackAsync(context, userId, ownerId, empresaId);

        if (empresaVeterinaria.HasValue && empresaId != empresaVeterinaria.Value)
            throw new InvalidOperationException("El contexto contable corresponde a otra empresa.");
        if (empresaId <= 0)
            throw new InvalidOperationException("El usuario no tiene empresa asignada para e-ForVets.");

        await SincronizarLocalidadesVeterinariaSiAplicaAsync(context, empresaId, _configuration);

        var esJefe = EsRolJefeEmpresa(rol) || userId == ownerId && string.IsNullOrWhiteSpace(rol);
        if (esJefe)
            rol = RolJefeEmpresa;

        return new EContaxUserContext(
            userId,
            ownerId,
            empresaId,
            sucursalId > 0 ? sucursalId : null,
            rol,
            esJefe);
    }

    private static async Task<bool> CorregirAsignacionLocalidadAsync(
        AppDbContext context, EContaxUsuarioContexto asignacion, int localidadId, int empresaId)
    {
        // La localidad del usuario técnico determina su sucursal. El titular de la
        // empresa destino también debe pertenecer a una localidad activa de esa empresa.
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE a
            SET a.id_empresa = e.idEmpresa, a.id_sucursal = s.idSucursal,
                a.IdPerfil = NULL, a.EsAdminSucursal = 0,
                a.MenusJson = NULL, a.AccionesJson = NULL, a.fecha_actualizacion = SYSUTCDATETIME()
            FROM dbo.vt_localidades l
            JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa
            JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal
            JOIN dbo.vt_localidades lt ON lt.loc_id = e.IdTitular - 1000000 AND lt.idEmpresa = e.idEmpresa
            JOIN dbo.ECONTAX_USUARIO_CONTEXTO a ON a.id_usuario = {asignacion.IdUsuario}
            WHERE l.loc_id = {localidadId} AND l.idEmpresa = {empresaId}
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND ISNULL(lt.loc_estado, 'A') = 'A' AND e.estado = 1
              AND s.estado = 1 AND s.idSucursal > 0
              AND a.id_empresa = {asignacion.IdEmpresa} AND a.estado = 1 AND a.Suspendido = 0
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.EMPRESA anterior
                  WHERE anterior.idEmpresa = a.id_empresa AND anterior.estado = 1
                    AND anterior.IdTitular = a.id_usuario AND e.IdTitular <> a.id_usuario
              )
            """);

        await context.Entry(asignacion).ReloadAsync();
        return context.Entry(asignacion).State != EntityState.Detached &&
            asignacion.IdEmpresa == empresaId && asignacion.Estado && !asignacion.Suspendido;
    }

    private static async Task<int?> ObtenerEmpresaVeterinariaAsync(AppDbContext context, int userId)
    {
        if (userId < 1_000_000)
            return null;

        var localidad = userId - 1_000_000;
        return await context.Database.SqlQuery<int?>($"""
            SELECT CONVERT(int, idEmpresa) AS [Value]
            FROM dbo.vt_localidades
            WHERE loc_id = {localidad} AND ISNULL(loc_estado, 'A') = 'A'
            """).SingleOrDefaultAsync();
    }

    private static async Task ExigirTitularVeterinarioAsync(AppDbContext context, int titular, int empresaId)
    {
        if (await ObtenerEmpresaVeterinariaAsync(context, titular) != empresaId)
            throw new InvalidOperationException("La cuenta titular no pertenece a la empresa veterinaria.");
    }

    public async Task<List<EContaxSucursalDto>> GetSucursalesEmpresaAsync(int empresaId, bool includeInactive = false)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        return await GetSucursalesEmpresaAsync(context, empresaId, includeInactive);
    }

    public async Task<List<EContaxSucursalDto>> GetSucursalesEmpresaAsync(AppDbContext context, int empresaId, bool includeInactive = false)
    {
        await SincronizarLocalidadesVeterinariaSiAplicaAsync(context, empresaId, _configuration);
        var query = context.EContaxSucursales
            .AsNoTracking()
            .Where(x => x.IdEmpresa == empresaId);

        if (!includeInactive)
            query = query.Where(x => x.Estado);

        return await query
            .OrderBy(x => x.Nombre)
            .ThenBy(x => x.IdSucursal)
            .Select(x => new EContaxSucursalDto
            {
                IdSucursal = x.IdSucursal,
                IdEmpresa = x.IdEmpresa,
                Nombre = x.Nombre,
                Codigo = x.Codigo,
                Direccion = x.Direccion,
                Estado = x.Estado
            })
            .ToListAsync();
    }

    public async Task<int> ResolveTargetSucursalAsync(EContaxUserContext userContext, int? requestedSucursalId)
    {
        if (!userContext.EsJefeEmpresa)
        {
            if (userContext.IdSucursal is not > 0)
                throw new InvalidOperationException("El usuario no tiene sucursal asignada.");

            return userContext.IdSucursal.Value;
        }

        if (requestedSucursalId is not > 0)
        {
            await using var defaultContext = await _dbFactory.CreateDbContextAsync();
            var sucursalPredeterminada = await defaultContext.EContaxSucursales
                .AsNoTracking()
                .Where(x => x.IdEmpresa == userContext.IdEmpresa && x.Estado)
                .OrderBy(x => x.IdSucursal == 1 ? 0 : 1)
                .ThenBy(x => x.IdSucursal)
                .Select(x => x.IdSucursal)
                .FirstOrDefaultAsync();

            if (sucursalPredeterminada > 0)
                return sucursalPredeterminada;

            throw new InvalidOperationException("La empresa no tiene una sucursal activa.");
        }

        await using var context = await _dbFactory.CreateDbContextAsync();
        var pertenece = await context.EContaxSucursales
            .AsNoTracking()
            .AnyAsync(x =>
                x.IdSucursal == requestedSucursalId.Value &&
                x.IdEmpresa == userContext.IdEmpresa &&
                x.Estado);

        if (!pertenece)
            throw new InvalidOperationException("La sucursal seleccionada no pertenece a la empresa.");

        return requestedSucursalId.Value;
    }

    public async Task CambiarSucursalJefeAsync(int userId, int sucursalId)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await GetContextAsync(context, userId);
        if (!actor.EsJefeEmpresa || !await context.EContaxSucursales.AnyAsync(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == sucursalId && x.Estado))
            throw new InvalidOperationException("La sucursal seleccionada no es válida.");
        var asignacion = await context.EContaxUsuariosContexto.SingleAsync(x => x.IdUsuario == userId);
        asignacion.IdSucursal = sucursalId;
        asignacion.FechaActualizacion = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    private static async Task SincronizarLocalidadesVeterinariaSiAplicaAsync(AppDbContext context, int empresaId, IConfiguration? configuration)
    {
        if (empresaId <= 0 || _localidadesSincronizadas.ContainsKey(empresaId))
            return;

        try
        {
            var existeEnContexto = await context.Database
                .SqlQuery<int>($"SELECT CASE WHEN OBJECT_ID(N'dbo.vt_localidades', N'U') IS NULL THEN 0 ELSE 1 END AS [Value]")
                .FirstOrDefaultAsync() == 1;

            List<LocalidadVeterinariaRow> localidades;
            if (existeEnContexto)
            {
                localidades = await context.Database
                    .SqlQuery<LocalidadVeterinariaRow>($@"
                        SELECT CAST(loc_id AS INT) AS LocId,
                               idSucursal AS IdSucursal,
                               CAST(RTRIM(ISNULL(loc_descripcion, '')) AS NVARCHAR(200)) AS Nombre,
                               CAST(RTRIM(ISNULL(loc_prefijo, '')) AS NVARCHAR(40)) AS Codigo,
                               CAST(RTRIM(ISNULL(loc_direccion, '')) AS NVARCHAR(300)) AS Direccion
                        FROM dbo.vt_localidades
                        WHERE idEmpresa = {empresaId} AND ISNULL(loc_estado, 'A') = 'A'
                          AND NULLIF(LTRIM(RTRIM(loc_descripcion)), '') IS NOT NULL
                        ORDER BY loc_id")
                    .ToListAsync();
            }
            else
            {
                var vetConn = configuration?.GetConnectionString("VeterinariaConnection");
                if (string.IsNullOrWhiteSpace(vetConn))
                {
                    _localidadesSincronizadas[empresaId] = true;
                    return;
                }

                localidades = await LeerLocalidadesDesdeVeterinariaAsync(vetConn, empresaId);
            }

            if (localidades.Count == 0)
            {
                _localidadesSincronizadas[empresaId] = true;
                return;
            }

            var sucursales = await context.EContaxSucursales
                .Where(x => x.IdEmpresa == empresaId)
                .ToListAsync();

            bool cambio = false;
            foreach (var loc in localidades)
            {
                var porNombre = sucursales.FirstOrDefault(s =>
                    loc.IdSucursal.HasValue ? s.IdSucursal == loc.IdSucursal.Value :
                    string.Equals(s.Nombre?.Trim(), loc.Nombre, StringComparison.OrdinalIgnoreCase));

                if (porNombre is not null)
                    continue;

                var placeholderMatriz = sucursales.FirstOrDefault(s =>
                    s.IdSucursal == loc.LocId &&
                    string.Equals(s.Nombre?.Trim(), "Matriz", StringComparison.OrdinalIgnoreCase));

                if (placeholderMatriz is not null)
                {
                    placeholderMatriz.Nombre = loc.Nombre;
                    placeholderMatriz.Codigo = placeholderMatriz.IdSucursal.ToString("000");
                    if (!string.IsNullOrWhiteSpace(loc.Direccion)) placeholderMatriz.Direccion = loc.Direccion;
                    placeholderMatriz.Estado = true;
                    placeholderMatriz.FechaActualizacion = DateTime.UtcNow;
                    cambio = true;
                    continue;
                }

                int idSucursal = loc.IdSucursal ?? (sucursales.Any(s => s.IdSucursal == loc.LocId)
                    ? (sucursales.Max(s => (int?)s.IdSucursal) ?? 0) + 1
                    : loc.LocId);

                var nueva = new EContaxSucursal
                {
                    IdEmpresa = empresaId,
                    IdSucursal = idSucursal,
                    Nombre = loc.Nombre,
                    Codigo = idSucursal.ToString("000"),
                    Direccion = string.IsNullOrWhiteSpace(loc.Direccion) ? null : loc.Direccion,
                    Estado = true,
                    FechaCreacion = DateTime.UtcNow
                };
                sucursales.Add(nueva);
                context.EContaxSucursales.Add(nueva);
                cambio = true;
            }

            if (localidades.Count > 0 &&
                !localidades.Any(l => string.Equals(l.Nombre?.Trim(), "Matriz", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var matrizHuerfana in sucursales.Where(s =>
                    s.Estado &&
                    string.Equals(s.Nombre?.Trim(), "Matriz", StringComparison.OrdinalIgnoreCase)))
                {
                    matrizHuerfana.Estado = false;
                    matrizHuerfana.FechaActualizacion = DateTime.UtcNow;
                    cambio = true;
                }
            }

            if (cambio)
                await context.SaveChangesAsync();

            if (existeEnContexto)
            {
                var tieneColsMapeo = await context.Database
                    .SqlQuery<int>($"SELECT CASE WHEN COL_LENGTH(N'dbo.vt_localidades', N'idEmpresa') IS NOT NULL AND COL_LENGTH(N'dbo.vt_localidades', N'idSucursal') IS NOT NULL THEN 1 ELSE 0 END AS [Value]")
                    .FirstOrDefaultAsync();

                if (tieneColsMapeo == 1)
                {
                    foreach (var loc in localidades)
                    {
                        var suc = sucursales.FirstOrDefault(s =>
                            string.Equals(s.Nombre?.Trim(), loc.Nombre, StringComparison.OrdinalIgnoreCase));
                        if (suc is not null)
                        {
                            await context.Database.ExecuteSqlInterpolatedAsync($@"
                                UPDATE dbo.vt_localidades
                                SET idEmpresa = {empresaId}, idSucursal = {suc.IdSucursal}
                                WHERE loc_id = {loc.LocId} AND idEmpresa = {empresaId} AND idSucursal IS NULL");
                        }
                    }
                }
            }

            _localidadesSincronizadas[empresaId] = true;
        }
        catch
        {
            // No bloquear la consulta de sucursales si el esquema veterinario difiere.
        }
    }

    private static async Task<List<LocalidadVeterinariaRow>> LeerLocalidadesDesdeVeterinariaAsync(string connectionString, int empresaId)
    {
        var resultado = new List<LocalidadVeterinariaRow>();
        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            IF OBJECT_ID(N'dbo.vt_localidades', N'U') IS NOT NULL
            SELECT CAST(loc_id AS INT) AS LocId,
                   RTRIM(ISNULL(loc_descripcion, '')) AS Nombre,
                   RTRIM(ISNULL(loc_prefijo, '')) AS Codigo,
                   RTRIM(ISNULL(loc_direccion, '')) AS Direccion,
                   idSucursal AS IdSucursal
            FROM dbo.vt_localidades
            WHERE idEmpresa = @Empresa AND ISNULL(loc_estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(loc_descripcion)), '') IS NOT NULL
            ORDER BY loc_id";
        cmd.Parameters.AddWithValue("@Empresa", empresaId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            resultado.Add(new LocalidadVeterinariaRow
            {
                LocId = reader.IsDBNull(0) ? 0 : Convert.ToInt32(reader.GetValue(0)),
                Nombre = reader.IsDBNull(1) ? string.Empty : reader.GetString(1).Trim(),
                Codigo = reader.IsDBNull(2) ? string.Empty : reader.GetString(2).Trim(),
                Direccion = reader.IsDBNull(3) ? string.Empty : reader.GetString(3).Trim(),
                IdSucursal = reader.IsDBNull(4) ? null : reader.GetInt32(4)
            });
        }
        return resultado;
    }

    private sealed class LocalidadVeterinariaRow
    {
        public int LocId { get; set; }
        public int? IdSucursal { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
        public string Direccion { get; set; } = string.Empty;
    }

    public static bool EsRolJefeEmpresa(string? rol)
    {
        var normalizado = NormalizarRol(rol);
        return normalizado is RolJefeEmpresa ||
            normalizado.Contains("JEFE", StringComparison.OrdinalIgnoreCase);
    }

    public static bool EsRolSucursal(string? rol) =>
        NormalizarRol(rol) is RolAdminSucursal or RolUsuarioSucursal ||
        NormalizarRol(rol).Contains("SUCURSAL", StringComparison.OrdinalIgnoreCase);

    public static string NormalizarRol(string? rol)
    {
        var limpio = (rol ?? string.Empty)
            .Trim()
            .ToUpperInvariant()
            .Replace('Á', 'A')
            .Replace('É', 'E')
            .Replace('Í', 'I')
            .Replace('Ó', 'O')
            .Replace('Ú', 'U')
            .Replace('Ñ', 'N')
            .Replace(' ', '_')
            .Replace('-', '_');

        return limpio switch
        {
            "JEFE" or "ADMINISTRADOR" or "ADMIN_EMPRESA" or "ADMINISTRADOR_EMPRESA" or "SUPERADMIN" or "SUPER_ADMIN" => RolJefeEmpresa,
            "ADMIN" or "ADMINISTRADOR_SUCURSAL" => RolAdminSucursal,
            "USUARIO" => RolUsuarioSucursal,
            _ => limpio
        };
    }

    public static EContaxUserScopeDto ToScopeDto(EContaxUserContext context) => new()
    {
        IdUsuario = context.IdUsuario,
        IdUsuarioTitular = context.IdUsuarioTitular,
        IdEmpresa = context.IdEmpresa,
        IdSucursal = context.IdSucursal,
        Rol = context.Rol,
        EsJefeEmpresa = context.EsJefeEmpresa,
        PuedeFiltrarSucursal = context.EsJefeEmpresa
    };

    private static async Task<string> GetRolUsuarioAsync(AppDbContext context, int userId, int ownerId)
    {
        var rol = await context.Database
            .SqlQuery<string>($"""
                SELECT TOP (1) r.[nombre_rol] AS [Value]
                FROM [dbo].[ECONTAX_USUARIO_ROL] ur
                INNER JOIN [dbo].[rol] r ON r.[id_rol] = ur.[id_rol]
                WHERE ur.[id_usuario] = {userId}
                  AND ISNULL(ur.[estado], 0) = 1
                  AND ISNULL(r.[estado_rol], 0) = 1
                ORDER BY ur.[id_rol]
                """)
            .FirstOrDefaultAsync();

        if (!string.IsNullOrWhiteSpace(rol))
            return NormalizarRol(rol);

        return userId == ownerId ? RolJefeEmpresa : RolUsuarioSucursal;
    }

    private static async Task<int> ResolveEmpresaFallbackAsync(AppDbContext context, int ownerId)
    {
        var fromEmisor = await context.Emisores
            .AsNoTracking()
            .Where(x => x.IdUsuario == ownerId && x.Estado && x.IdEmpresa.HasValue)
            .Select(x => x.IdEmpresa!.Value)
            .FirstOrDefaultAsync();

        if (fromEmisor > 0)
            return fromEmisor;

        var userIds = await GetCuentaUserIdsAsync(context, ownerId);
        var fromCaja = await context.Caja
            .AsNoTracking()
            .Where(x => x.Estado == true && x.IdUsuario.HasValue && userIds.Contains(x.IdUsuario.Value) && x.IdEmpresa.HasValue)
            .Select(x => x.IdEmpresa!.Value)
            .FirstOrDefaultAsync();

        if (fromCaja > 0)
            return fromCaja;

        return ownerId;
    }

    private static async Task<int?> ResolveSucursalFallbackAsync(AppDbContext context, int userId, int ownerId, int empresaId)
    {
        var fromCajaUsuario = await context.Caja
            .AsNoTracking()
            .Where(x =>
                x.Estado == true &&
                x.IdUsuario == userId &&
                x.IdEmpresa == empresaId &&
                x.IdSucursal.HasValue)
            .Select(x => x.IdSucursal!.Value)
            .FirstOrDefaultAsync();

        if (fromCajaUsuario > 0)
            return fromCajaUsuario;

        var userIds = await GetCuentaUserIdsAsync(context, ownerId);
        var fromCajaCuenta = await context.Caja
            .AsNoTracking()
            .Where(x =>
                x.Estado == true &&
                x.IdUsuario.HasValue &&
                userIds.Contains(x.IdUsuario.Value) &&
                x.IdEmpresa == empresaId &&
                x.IdSucursal.HasValue)
            .Select(x => x.IdSucursal!.Value)
            .FirstOrDefaultAsync();

        if (fromCajaCuenta > 0)
            return fromCajaCuenta;

        var fromSucursal = await context.EContaxSucursales
            .AsNoTracking()
            .Where(x => x.IdEmpresa == empresaId && x.Estado)
            .OrderBy(x => x.IdSucursal)
            .Select(x => x.IdSucursal)
            .FirstOrDefaultAsync();

        return fromSucursal > 0 ? fromSucursal : null;
    }

    private static async Task<List<int>> GetCuentaUserIdsAsync(AppDbContext context, int ownerId) =>
        await context.Usuarios
            .AsNoTracking()
            .Where(u => u.IdUsuario == ownerId || (u.idJefe == ownerId && u.estadoAsociado == true))
            .Select(u => u.IdUsuario)
            .ToListAsync();
}

public sealed record EContaxUserContext(
    int IdUsuario,
    int IdUsuarioTitular,
    int IdEmpresa,
    int? IdSucursal,
    string Rol,
    bool EsJefeEmpresa);
