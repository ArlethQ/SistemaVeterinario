using System.Text.RegularExpressions;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.Extensions.Logging;

namespace HosvetKardex.Web.Services;

public interface IFeedbackService
{
    Task<FeedbackContextoUsuarioDto?> ObtenerContextoUsuarioAsync();
    Task<FeedbackResultadoDto> EnviarFeedbackAsync(FeedbackCrearRequest request);
    Task<List<FeedbackItemDto>> ObtenerMisFeedbacksAsync();
    Task<List<FeedbackEmpresaFiltroDto>> ObtenerEmpresasFiltroSuperadminAsync();
    Task<FeedbackBandejaSuperadminDto> ObtenerBandejaSuperadminAsync(FeedbackFiltroSuperadminDto filtro);
    Task<FeedbackResultadoDto> ActualizarEstadoSuperadminAsync(int idFeedback, string nuevoEstado, string? notaSuperadmin);
}

public sealed class FeedbackService(
    ISqlDataService sql,
    SessionStateService session,
    IAuthService authService,
    ILogger<FeedbackService> logger) : IFeedbackService
{
    private static volatile bool _schemaAsegurado;
    private static readonly SemaphoreSlim _schemaLock = new(1, 1);

    private static readonly HashSet<string> CategoriasValidas = new(StringComparer.OrdinalIgnoreCase)
        { "SUGERENCIA", "OBSERVACION", "MEJORA", "PREGUNTA", "OTRO" };

    private static readonly HashSet<string> PrioridadesValidas = new(StringComparer.OrdinalIgnoreCase)
        { "BAJA", "NORMAL", "ALTA" };

    private static readonly HashSet<string> EstadosValidos = new(StringComparer.OrdinalIgnoreCase)
        { "NUEVO", "EN_REVISION", "RESUELTO", "DESCARTADO" };

    private async Task EnsureSchemaAsync()
    {
        if (_schemaAsegurado) return;
        await _schemaLock.WaitAsync();
        try
        {
            if (_schemaAsegurado) return;
            const string ddl = """
                IF OBJECT_ID(N'dbo.vt_feedback', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_feedback (
                        IdFeedback INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_feedback PRIMARY KEY,
                        IdEmpresa INT NOT NULL,
                        NombreEmpresa NVARCHAR(200) NOT NULL,
                        IdLocalidad INT NOT NULL,
                        NombreSucursal NVARCHAR(150) NOT NULL,
                        IdUsuario INT NOT NULL,
                        UsuarioLogin NVARCHAR(100) NOT NULL,
                        UsuarioNombre NVARCHAR(150) NOT NULL,
                        UsuarioRol NVARCHAR(100) NOT NULL,
                        UsuarioCorreo NVARCHAR(200) NULL,
                        Categoria VARCHAR(30) NOT NULL,
                        Prioridad VARCHAR(20) NOT NULL CONSTRAINT DF_vt_feedback_Prioridad DEFAULT ('NORMAL'),
                        ModuloRelacionado NVARCHAR(120) NULL,
                        Asunto NVARCHAR(160) NOT NULL,
                        Mensaje NVARCHAR(MAX) NOT NULL,
                        Estado VARCHAR(20) NOT NULL CONSTRAINT DF_vt_feedback_Estado DEFAULT ('NUEVO'),
                        NotaSuperadmin NVARCHAR(1000) NULL,
                        IdSuperadminAtendio INT NULL,
                        NombreSuperadminAtendio NVARCHAR(150) NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_feedback_FechaCreacion DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaActualizacion DATETIME2 NULL,
                        FechaAtencion DATETIME2 NULL
                    );
                END;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Fecha')
                    CREATE INDEX IX_vt_feedback_Fecha ON dbo.vt_feedback (FechaCreacion DESC, IdFeedback DESC);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Empresa_Usuario')
                    CREATE INDEX IX_vt_feedback_Empresa_Usuario ON dbo.vt_feedback (IdEmpresa, IdUsuario, FechaCreacion DESC);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Estado')
                    CREATE INDEX IX_vt_feedback_Estado ON dbo.vt_feedback (Estado, FechaCreacion DESC);

                IF OBJECT_ID(N'dbo.vt_feedback_seed_log', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_feedback_seed_log (
                        Clave VARCHAR(80) NOT NULL CONSTRAINT PK_vt_feedback_seed_log PRIMARY KEY,
                        FechaEjecucion DATETIME2 NOT NULL CONSTRAINT DF_vt_feedback_seed_log_Fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;
                """;
            await sql.ExecuteAsync(ddl);
            _schemaAsegurado = true;
        }
        finally
        {
            _schemaLock.Release();
        }
    }

    private static string NormalizarCategoria(string? valor)
    {
        var limpia = (valor ?? string.Empty).Trim().ToUpperInvariant();
        return CategoriasValidas.Contains(limpia) ? limpia : "SUGERENCIA";
    }

    private static string NormalizarPrioridad(string? valor)
    {
        var limpia = (valor ?? string.Empty).Trim().ToUpperInvariant();
        return PrioridadesValidas.Contains(limpia) ? limpia : "NORMAL";
    }

    private static bool TryNormalizarEstado(string? valor, out string estadoNormalizado)
    {
        estadoNormalizado = (valor ?? string.Empty).Trim().ToUpperInvariant();
        return EstadosValidos.Contains(estadoNormalizado);
    }

    private static string LimpiarNombreSucursal(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return string.Empty;
        return Regex.Replace(nombre, @"\bUSFQ\b", "", RegexOptions.IgnoreCase).Trim();
    }

    private sealed class UsuarioDbRow
    {
        public int IdUsuario { get; set; }
        public string Login { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Correo { get; set; }
        public int? IdEmpresa { get; set; }
        public string? RolDescripcion { get; set; }
    }

    private sealed class LocalidadDbRow
    {
        public int IdLocalidad { get; set; }
        public string? NombreSucursal { get; set; }
        public string? NombreEmpresaLocalidad { get; set; }
        public int? IdEmpresa { get; set; }
        public string? NombreEmpresa { get; set; }
    }

    public async Task<FeedbackContextoUsuarioDto?> ObtenerContextoUsuarioAsync()
    {
        if (!session.IsAuthenticated) return null;

        var usuario = await sql.QueryFirstOrDefaultAsync<UsuarioDbRow>("""
            SELECT CONVERT(int, u.user_numero) AS IdUsuario,
                   RTRIM(ISNULL(u.user_login, '')) AS Login,
                   RTRIM(ISNULL(u.user_nombre, '')) AS Nombre,
                   NULLIF(LTRIM(RTRIM(ISNULL(u.user_email, ''))), '') AS Correo,
                   u.idEmpresa AS IdEmpresa,
                   NULLIF(LTRIM(RTRIM(ISNULL(r.tipuser_descripcion, ''))), '') AS RolDescripcion
            FROM dbo.vt_usuarios u
            LEFT JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                AND (r.idEmpresa IS NULL OR r.idEmpresa = u.idEmpresa)
            WHERE u.user_numero = @IdUsuario;
            """, new { IdUsuario = session.IdUser });

        LocalidadDbRow? localidad = null;
        if (session.Localidad > 0)
        {
            localidad = await sql.QueryFirstOrDefaultAsync<LocalidadDbRow>("""
                SELECT CONVERT(int, l.loc_id) AS IdLocalidad,
                       NULLIF(LTRIM(RTRIM(ISNULL(l.loc_descripcion, ''))), '') AS NombreSucursal,
                       NULLIF(LTRIM(RTRIM(ISNULL(l.loc_nom_empresa, ''))), '') AS NombreEmpresaLocalidad,
                       l.idEmpresa AS IdEmpresa,
                       NULLIF(LTRIM(RTRIM(ISNULL(e.nombre, ''))), '') AS NombreEmpresa
                FROM dbo.vt_localidades l
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa
                WHERE l.loc_id = @IdLocalidad;
                """, new { IdLocalidad = session.Localidad });
        }

        var idEmpresa = localidad?.IdEmpresa ?? session.EmpresaId ?? usuario?.IdEmpresa ?? 0;
        var nombreEmpresa = localidad?.NombreEmpresa;

        if (string.IsNullOrWhiteSpace(nombreEmpresa) && idEmpresa > 0)
        {
            nombreEmpresa = await sql.QueryFirstOrDefaultAsync<string?>(
                "SELECT NULLIF(LTRIM(RTRIM(nombre)), '') FROM dbo.EMPRESA WHERE idEmpresa = @IdEmpresa;",
                new { IdEmpresa = idEmpresa });
        }

        if (string.IsNullOrWhiteSpace(nombreEmpresa))
            nombreEmpresa = localidad?.NombreEmpresaLocalidad ?? (idEmpresa > 0 ? $"Hospital #{idEmpresa}" : "Sin hospital seleccionado");

        var nombreSucursal = LimpiarNombreSucursal(localidad?.NombreSucursal ?? session.LocalidadDescripcion);
        if (string.IsNullOrWhiteSpace(nombreSucursal))
            nombreSucursal = session.Localidad > 0 ? $"Sucursal #{session.Localidad}" : "Sin sucursal";

        var rol = session.EsSuperadministrador
            ? "Superadministrador"
            : (!string.IsNullOrWhiteSpace(usuario?.RolDescripcion)
                ? RotulosPersonal.Normalizar(usuario.RolDescripcion)
                : "Usuario");

        var login = !string.IsNullOrWhiteSpace(usuario?.Login) ? usuario.Login : session.LoginUser;
        var nombre = !string.IsNullOrWhiteSpace(usuario?.Nombre) ? usuario.Nombre : session.NombreUsuario;

        return new FeedbackContextoUsuarioDto
        {
            IdEmpresa = idEmpresa,
            NombreEmpresa = nombreEmpresa.Trim(),
            IdLocalidad = localidad?.IdLocalidad ?? session.Localidad,
            NombreSucursal = nombreSucursal,
            IdUsuario = session.IdUser,
            UsuarioLogin = login.Trim(),
            UsuarioNombre = nombre.Trim(),
            UsuarioRol = rol.Trim(),
            UsuarioCorreo = usuario?.Correo
        };
    }

    public async Task<FeedbackResultadoDto> EnviarFeedbackAsync(FeedbackCrearRequest request)
    {
        if (!session.IsAuthenticated)
            return new(false, "Tu sesión no está activa. Inicia sesión nuevamente.");

        var permisos = await authService.ObtenerPermisosNavegacionAsync("feedback");
        if (!permisos.Permite("feedback"))
            return new(false, "No tienes permisos para enviar feedback.");

        var asunto = (request.Asunto ?? string.Empty).Trim();
        var mensaje = (request.Mensaje ?? string.Empty).Trim();
        var modulo = string.IsNullOrWhiteSpace(request.ModuloRelacionado)
            ? null
            : request.ModuloRelacionado.Trim();

        if (string.IsNullOrWhiteSpace(asunto))
            return new(false, "El asunto es obligatorio.");
        if (asunto.Length > 160)
            return new(false, "El asunto no puede superar los 160 caracteres.");
        if (string.IsNullOrWhiteSpace(mensaje))
            return new(false, "Escribe el detalle de tu comentario o sugerencia.");
        if (mensaje.Length > 3000)
            return new(false, "El mensaje no puede superar los 3000 caracteres.");
        if (modulo is not null && modulo.Length > 120)
            modulo = modulo[..120];

        var categoria = NormalizarCategoria(request.Categoria);
        var prioridad = NormalizarPrioridad(request.Prioridad);

        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoUsuarioAsync();
            if (ctx is null || ctx.IdEmpresa <= 0)
                return new(false, "Selecciona un hospital y sucursal activos antes de enviar feedback.");

            var id = await sql.ExecuteScalarAsync<int>("""
                INSERT INTO dbo.vt_feedback (
                    IdEmpresa, NombreEmpresa, IdLocalidad, NombreSucursal,
                    IdUsuario, UsuarioLogin, UsuarioNombre, UsuarioRol, UsuarioCorreo,
                    Categoria, Prioridad, ModuloRelacionado, Asunto, Mensaje,
                    Estado, FechaCreacion
                )
                VALUES (
                    @IdEmpresa, @NombreEmpresa, @IdLocalidad, @NombreSucursal,
                    @IdUsuario, @UsuarioLogin, @UsuarioNombre, @UsuarioRol, @UsuarioCorreo,
                    @Categoria, @Prioridad, @ModuloRelacionado, @Asunto, @Mensaje,
                    'NUEVO', DATEADD(hour, -5, SYSUTCDATETIME())
                );
                SELECT CONVERT(int, SCOPE_IDENTITY());
                """, new
            {
                ctx.IdEmpresa,
                ctx.NombreEmpresa,
                ctx.IdLocalidad,
                ctx.NombreSucursal,
                ctx.IdUsuario,
                ctx.UsuarioLogin,
                ctx.UsuarioNombre,
                ctx.UsuarioRol,
                ctx.UsuarioCorreo,
                Categoria = categoria,
                Prioridad = prioridad,
                ModuloRelacionado = modulo,
                Asunto = asunto,
                Mensaje = mensaje
            });

            if (id <= 0)
                return new(false, "No se pudo registrar el feedback. Intenta nuevamente.");

            try
            {
                await sql.RegistrarBitacoraAsync($"Envía feedback #{id}: {asunto}", session.IdUser, idLocalidad: ctx.IdLocalidad > 0 ? ctx.IdLocalidad : null);
            }
            catch { }

            return new(true, "¡Gracias! Tu mensaje fue enviado correctamente al equipo de e-ForVets.", id);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al guardar feedback del usuario {Usuario}", session.IdUser);
            return new(false, "No se pudo enviar tu feedback en este momento. Intenta de nuevo.");
        }
    }

    public async Task<List<FeedbackItemDto>> ObtenerMisFeedbacksAsync()
    {
        if (!session.IsAuthenticated) return [];
        var permisos = await authService.ObtenerPermisosNavegacionAsync("feedback");
        if (!permisos.Permite("feedback")) return [];

        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoUsuarioAsync();
            var idEmpresa = ctx?.IdEmpresa ?? session.EmpresaId ?? 0;
            if (idEmpresa <= 0) return [];

            // No se proyecta NotaSuperadmin ni datos del superadmin porque son notas internas.
            var items = await sql.QueryAsync<FeedbackItemDto>("""
                SELECT TOP (100)
                       IdFeedback, IdEmpresa, NombreEmpresa, IdLocalidad, NombreSucursal,
                       IdUsuario, UsuarioLogin, UsuarioNombre, UsuarioRol, UsuarioCorreo,
                       Categoria, Prioridad, ModuloRelacionado, Asunto, Mensaje, Estado,
                       FechaCreacion, FechaActualizacion, FechaAtencion
                FROM dbo.vt_feedback
                WHERE IdEmpresa = @IdEmpresa AND IdUsuario = @IdUsuario
                ORDER BY FechaCreacion DESC, IdFeedback DESC;
                """, new { IdEmpresa = idEmpresa, IdUsuario = session.IdUser });

            return items.ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar el historial de feedback del usuario {Usuario}", session.IdUser);
            return [];
        }
    }

    private async Task<bool> ValidarSuperadminAsync() =>
        session.IsAuthenticated &&
        session.EsSuperadministrador &&
        await session.EsSuperadministradorActivoAsync(session.IdUser);

    public async Task<List<FeedbackEmpresaFiltroDto>> ObtenerEmpresasFiltroSuperadminAsync()
    {
        if (!await ValidarSuperadminAsync()) return [];
        try
        {
            await EnsureSchemaAsync();
            var lista = await sql.QueryAsync<FeedbackEmpresaFiltroDto>("""
                SELECT DISTINCT
                       f.IdEmpresa,
                       COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), f.NombreEmpresa) AS Nombre
                FROM dbo.vt_feedback f
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = f.IdEmpresa
                ORDER BY Nombre;
                """);
            return lista.ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al obtener empresas para filtro de feedback.");
            return [];
        }
    }

    private sealed class KpiRow
    {
        public int Total { get; set; }
        public int Nuevos { get; set; }
        public int EnRevision { get; set; }
        public int Resueltos { get; set; }
        public int Descartados { get; set; }
    }

    public async Task<FeedbackBandejaSuperadminDto> ObtenerBandejaSuperadminAsync(FeedbackFiltroSuperadminDto filtro)
    {
        if (!await ValidarSuperadminAsync()) return new();

        try
        {
            await EnsureSchemaAsync();
            var kpi = await sql.QueryFirstOrDefaultAsync<KpiRow>("""
                SELECT COUNT(1) AS Total,
                       ISNULL(SUM(CASE WHEN Estado = 'NUEVO' THEN 1 ELSE 0 END), 0) AS Nuevos,
                       ISNULL(SUM(CASE WHEN Estado = 'EN_REVISION' THEN 1 ELSE 0 END), 0) AS EnRevision,
                       ISNULL(SUM(CASE WHEN Estado = 'RESUELTO' THEN 1 ELSE 0 END), 0) AS Resueltos,
                       ISNULL(SUM(CASE WHEN Estado = 'DESCARTADO' THEN 1 ELSE 0 END), 0) AS Descartados
                FROM dbo.vt_feedback;
                """) ?? new();

            var estado = !string.IsNullOrWhiteSpace(filtro.Estado) && TryNormalizarEstado(filtro.Estado, out var eNorm)
                ? eNorm
                : null;
            var categoria = !string.IsNullOrWhiteSpace(filtro.Categoria) && CategoriasValidas.Contains(filtro.Categoria.Trim())
                ? filtro.Categoria.Trim().ToUpperInvariant()
                : null;
            var busqueda = string.IsNullOrWhiteSpace(filtro.Busqueda) ? null : filtro.Busqueda.Trim();
            var busquedaLike = busqueda is null ? null : $"%{busqueda}%";

            var items = await sql.QueryAsync<FeedbackItemDto>("""
                SELECT TOP (300)
                       f.IdFeedback,
                       f.IdEmpresa,
                       COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), f.NombreEmpresa) AS NombreEmpresa,
                       f.IdLocalidad,
                       COALESCE(NULLIF(LTRIM(RTRIM(l.loc_descripcion)), ''), f.NombreSucursal) AS NombreSucursal,
                       f.IdUsuario,
                       f.UsuarioLogin,
                       f.UsuarioNombre,
                       f.UsuarioRol,
                       f.UsuarioCorreo,
                       f.Categoria,
                       f.Prioridad,
                       f.ModuloRelacionado,
                       f.Asunto,
                       f.Mensaje,
                       f.Estado,
                       f.NotaSuperadmin,
                       f.IdSuperadminAtendio,
                       f.NombreSuperadminAtendio,
                       f.FechaCreacion,
                       f.FechaActualizacion,
                       f.FechaAtencion
                FROM dbo.vt_feedback f
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = f.IdEmpresa
                LEFT JOIN dbo.vt_localidades l ON l.loc_id = f.IdLocalidad
                WHERE (@IdEmpresa IS NULL OR f.IdEmpresa = @IdEmpresa)
                  AND (@Estado IS NULL OR f.Estado = @Estado)
                  AND (@Categoria IS NULL OR f.Categoria = @Categoria)
                  AND (@BusquedaLike IS NULL
                       OR f.Asunto LIKE @BusquedaLike
                       OR f.Mensaje LIKE @BusquedaLike
                       OR f.UsuarioNombre LIKE @BusquedaLike
                       OR f.UsuarioLogin LIKE @BusquedaLike
                       OR f.NombreEmpresa LIKE @BusquedaLike
                       OR ISNULL(e.nombre, '') LIKE @BusquedaLike
                       OR f.NombreSucursal LIKE @BusquedaLike
                       OR ISNULL(l.loc_descripcion, '') LIKE @BusquedaLike
                       OR ISNULL(f.ModuloRelacionado, '') LIKE @BusquedaLike)
                ORDER BY CASE WHEN f.Estado = 'NUEVO' THEN 0
                              WHEN f.Estado = 'EN_REVISION' THEN 1
                              ELSE 2 END,
                         f.FechaCreacion DESC,
                         f.IdFeedback DESC;
                """, new
            {
                IdEmpresa = filtro.IdEmpresa is > 0 ? filtro.IdEmpresa : null,
                Estado = estado,
                Categoria = categoria,
                BusquedaLike = busquedaLike
            });

            return new FeedbackBandejaSuperadminDto
            {
                Total = kpi.Total,
                Nuevos = kpi.Nuevos,
                EnRevision = kpi.EnRevision,
                Resueltos = kpi.Resueltos,
                Descartados = kpi.Descartados,
                Items = items.ToList()
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar la bandeja de feedback de superadministración.");
            return new();
        }
    }

    public async Task<FeedbackResultadoDto> ActualizarEstadoSuperadminAsync(int idFeedback, string nuevoEstado, string? notaSuperadmin)
    {
        if (!await ValidarSuperadminAsync())
            return new(false, "No autorizado.");

        if (idFeedback <= 0)
            return new(false, "Registro de feedback inválido.");

        if (!TryNormalizarEstado(nuevoEstado, out var estado))
            return new(false, "El estado seleccionado no es válido.");

        var nota = string.IsNullOrWhiteSpace(notaSuperadmin) ? null : notaSuperadmin.Trim();
        if (nota is not null && nota.Length > 1000)
            return new(false, "La nota interna no puede superar los 1000 caracteres.");

        try
        {
            await EnsureSchemaAsync();
            var rows = await sql.ExecuteAsync("""
                UPDATE dbo.vt_feedback
                SET Estado = @Estado,
                    NotaSuperadmin = @Nota,
                    IdSuperadminAtendio = @IdSuperadmin,
                    NombreSuperadminAtendio = @NombreSuperadmin,
                    FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                    FechaAtencion = CASE
                        WHEN @Estado IN ('RESUELTO', 'DESCARTADO') THEN COALESCE(FechaAtencion, DATEADD(hour, -5, SYSUTCDATETIME()))
                        WHEN @Estado = 'NUEVO' THEN NULL
                        ELSE FechaAtencion
                    END
                WHERE IdFeedback = @IdFeedback;
                """, new
            {
                IdFeedback = idFeedback,
                Estado = estado,
                Nota = nota,
                IdSuperadmin = session.IdUser,
                NombreSuperadmin = string.IsNullOrWhiteSpace(session.NombreUsuario) ? session.LoginUser : session.NombreUsuario.Trim()
            });

            if (rows <= 0)
                return new(false, "No se encontró el feedback solicitado.");

            try
            {
                await sql.RegistrarBitacoraAsync($"Actualiza feedback #{idFeedback} a estado {estado}", session.IdUser);
            }
            catch { }

            return new(true, "Seguimiento actualizado correctamente.", idFeedback);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al actualizar feedback #{IdFeedback}", idFeedback);
            return new(false, "No se pudo guardar los cambios del seguimiento.");
        }
    }
}
