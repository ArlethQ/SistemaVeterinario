using System.Net;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Dapper;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HosvetKardex.Web.Services;

public interface ISoporteService
{
    Task<SoporteConfigDto> ObtenerConfiguracionAsync();
    Task<SoporteResultadoDto> GuardarConfiguracionAsync(SoporteConfigDto config);
    Task<SoporteContextoAdminDto?> ObtenerContextoAdminAsync();
    Task<SoporteResultadoDto> CrearTicketAsync(SoporteCrearTicketRequest request);
    Task<List<SoporteTicketResumenDto>> ObtenerTicketsHospitalAsync();
    Task<SoporteTicketDetalleDto?> ObtenerDetalleTicketClinicaAsync(int idTicket);
    Task<SoporteResultadoDto> AgregarMensajeClinicaAsync(int idTicket, string mensaje, List<SoporteAdjuntoUploadDto>? adjuntos = null);
    Task<SoporteResultadoDto> CambiarEstadoPorCreadorAsync(int idTicket, string accion);
    Task<SoporteAdjuntoArchivoDto?> DescargarAdjuntoClinicaAsync(int idAdjunto);
    Task<int> ContarNoLeidosClinicaAsync();

    Task<int> ContarNoLeidosSuperadminAsync();
    Task<List<SoporteEmpresaFiltroDto>> ObtenerEmpresasFiltroSuperadminAsync();
    Task<SoporteBandejaSuperadminDto> ObtenerBandejaSuperadminAsync(SoporteFiltroSuperadminDto filtro);
    Task<SoporteTicketDetalleDto?> ObtenerDetalleTicketSuperadminAsync(int idTicket);
    Task<SoporteResultadoDto> ResponderSuperadminAsync(int idTicket, string mensaje, bool esNotaInterna, string? nuevoEstado, List<SoporteAdjuntoUploadDto>? adjuntos = null);
    Task<SoporteResultadoDto> ActualizarTicketSuperadminAsync(int idTicket, string nuevoEstado, bool asignarme);
    Task<SoporteAdjuntoArchivoDto?> DescargarAdjuntoSuperadminAsync(int idAdjunto);
}

public sealed class SoporteService(
    ISqlDataService sql,
    SessionStateService session,
    SoporteHub hub,
    IServiceScopeFactory scopeFactory,
    DemoAislamiento demoAislamiento,
    ILogger<SoporteService> logger) : ISoporteService
{
    public const int MaxAdjuntosPorMensaje = 3;
    public const int MaxTamanoAdjuntoBytes = 5 * 1024 * 1024;

    private static volatile bool _schemaAsegurado;
    private static readonly SemaphoreSlim _schemaLock = new(1, 1);

    private static readonly HashSet<string> CategoriasValidas = new(StringComparer.OrdinalIgnoreCase)
        { "ERROR", "FACTURACION_SRI", "INVENTARIO_CAJA", "CONFIGURACION", "SUSCRIPCION", "CONSULTA", "OTRO" };

    private static readonly HashSet<string> PrioridadesValidas = new(StringComparer.OrdinalIgnoreCase)
        { "NORMAL", "ALTA", "URGENTE" };

    private static readonly HashSet<string> EstadosValidos = new(StringComparer.OrdinalIgnoreCase)
        { "ABIERTO", "EN_ATENCION", "ESPERANDO_CLIENTE", "RESUELTO", "CERRADO" };

    private bool EsAdminClinicaValido() =>
        !demoAislamiento.Activo && session.IsAuthenticated && session.TipoUser == 1;

    private async Task<bool> ValidarSuperadminAsync() =>
        !demoAislamiento.Activo &&
        session.IsAuthenticated &&
        session.EsSuperadministrador &&
        await session.EsSuperadministradorActivoAsync(session.IdUser);

    private async Task EnsureSchemaAsync()
    {
        if (_schemaAsegurado) return;
        await _schemaLock.WaitAsync();
        try
        {
            if (_schemaAsegurado) return;
            const string ddl = """
                IF OBJECT_ID(N'dbo.vt_soporte_config', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_soporte_config (
                        IdConfig INT NOT NULL CONSTRAINT PK_vt_soporte_config PRIMARY KEY,
                        WhatsappNumero VARCHAR(25) NOT NULL CONSTRAINT DF_vt_soporte_cfg_wa DEFAULT ('593958617913'),
                        CorreoSoporte NVARCHAR(200) NOT NULL CONSTRAINT DF_vt_soporte_cfg_mail DEFAULT (N'soporte@numericasoftware.com'),
                        HorarioAtencion NVARCHAR(160) NOT NULL CONSTRAINT DF_vt_soporte_cfg_hor DEFAULT (N'Lunes a Viernes 09:00 - 18:00'),
                        NotificarPorCorreo BIT NOT NULL CONSTRAINT DF_vt_soporte_cfg_notif DEFAULT (1),
                        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_cfg_fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;

                IF NOT EXISTS (SELECT 1 FROM dbo.vt_soporte_config WHERE IdConfig = 1)
                BEGIN
                    INSERT INTO dbo.vt_soporte_config (IdConfig, WhatsappNumero, CorreoSoporte, HorarioAtencion, NotificarPorCorreo)
                    VALUES (1, '593958617913', N'soporte@numericasoftware.com', N'Lunes a Viernes 09:00 - 18:00', 1);
                END;

                IF OBJECT_ID(N'dbo.vt_soporte_ticket', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_soporte_ticket (
                        IdTicket INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_ticket PRIMARY KEY,
                        Codigo VARCHAR(20) NOT NULL,
                        IdEmpresa INT NOT NULL,
                        NombreEmpresa NVARCHAR(200) NOT NULL,
                        PlanEmpresa NVARCHAR(60) NULL,
                        IdLocalidad INT NOT NULL,
                        NombreSucursal NVARCHAR(150) NOT NULL,
                        IdUsuarioCreador INT NOT NULL,
                        UsuarioLogin NVARCHAR(100) NOT NULL,
                        UsuarioNombre NVARCHAR(150) NOT NULL,
                        UsuarioCorreo NVARCHAR(200) NULL,
                        UsuarioTelefono NVARCHAR(40) NULL,
                        Categoria VARCHAR(30) NOT NULL,
                        Prioridad VARCHAR(20) NOT NULL CONSTRAINT DF_vt_soporte_ticket_prio DEFAULT ('NORMAL'),
                        ModuloRelacionado NVARCHAR(120) NULL,
                        Asunto NVARCHAR(180) NOT NULL,
                        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_soporte_ticket_est DEFAULT ('ABIERTO'),
                        IdSuperadminAsignado INT NULL,
                        NombreSuperadminAsignado NVARCHAR(150) NULL,
                        SinLeerSuperadmin BIT NOT NULL CONSTRAINT DF_vt_soporte_ticket_ulsa DEFAULT (1),
                        SinLeerCliente BIT NOT NULL CONSTRAINT DF_vt_soporte_ticket_ulcl DEFAULT (0),
                        UltimoMensajeResumen NVARCHAR(220) NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_ticket_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaUltimoMensaje DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_ticket_fult DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                        FechaCierre DATETIME2 NULL
                    );
                END;

                IF OBJECT_ID(N'dbo.vt_soporte_mensaje', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_soporte_mensaje (
                        IdMensaje INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_mensaje PRIMARY KEY,
                        IdTicket INT NOT NULL CONSTRAINT FK_vt_soporte_mensaje_ticket FOREIGN KEY REFERENCES dbo.vt_soporte_ticket(IdTicket) ON DELETE CASCADE,
                        EsSuperadmin BIT NOT NULL CONSTRAINT DF_vt_soporte_msg_sa DEFAULT (0),
                        EsNotaInterna BIT NOT NULL CONSTRAINT DF_vt_soporte_msg_ni DEFAULT (0),
                        IdAutor INT NOT NULL,
                        AutorNombre NVARCHAR(150) NOT NULL,
                        AutorLogin NVARCHAR(100) NOT NULL,
                        Mensaje NVARCHAR(MAX) NOT NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_msg_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;

                IF OBJECT_ID(N'dbo.vt_soporte_adjunto', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_soporte_adjunto (
                        IdAdjunto INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_adjunto PRIMARY KEY,
                        IdTicket INT NOT NULL CONSTRAINT FK_vt_soporte_adj_ticket FOREIGN KEY REFERENCES dbo.vt_soporte_ticket(IdTicket),
                        IdMensaje INT NOT NULL CONSTRAINT FK_vt_soporte_adj_mensaje FOREIGN KEY REFERENCES dbo.vt_soporte_mensaje(IdMensaje) ON DELETE CASCADE,
                        IdEmpresa INT NOT NULL,
                        NombreArchivo NVARCHAR(255) NOT NULL,
                        MimeType VARCHAR(80) NOT NULL,
                        TamanoBytes INT NOT NULL,
                        Contenido VARBINARY(MAX) NOT NULL,
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_adj_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                    );
                END;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_Empresa')
                    CREATE INDEX IX_vt_soporte_ticket_Empresa ON dbo.vt_soporte_ticket (IdEmpresa, FechaUltimoMensaje DESC, IdTicket DESC);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_Estado')
                    CREATE INDEX IX_vt_soporte_ticket_Estado ON dbo.vt_soporte_ticket (Estado, Prioridad, FechaUltimoMensaje DESC);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_SinLeerSA')
                    CREATE INDEX IX_vt_soporte_ticket_SinLeerSA ON dbo.vt_soporte_ticket (SinLeerSuperadmin) WHERE SinLeerSuperadmin = 1;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_SinLeerCli')
                    CREATE INDEX IX_vt_soporte_ticket_SinLeerCli ON dbo.vt_soporte_ticket (IdEmpresa, IdUsuarioCreador, SinLeerCliente) WHERE SinLeerCliente = 1;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_mensaje') AND name = N'IX_vt_soporte_mensaje_Ticket')
                    CREATE INDEX IX_vt_soporte_mensaje_Ticket ON dbo.vt_soporte_mensaje (IdTicket, FechaCreacion ASC, IdMensaje ASC);

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_adjunto') AND name = N'IX_vt_soporte_adjunto_Mensaje')
                    CREATE INDEX IX_vt_soporte_adjunto_Mensaje ON dbo.vt_soporte_adjunto (IdMensaje, IdAdjunto ASC);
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
        return CategoriasValidas.Contains(limpia) ? limpia : "ERROR";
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

    private static string ResumenMensaje(string mensaje)
    {
        var unaLinea = Regex.Replace((mensaje ?? string.Empty).Trim(), @"\s+", " ");
        return unaLinea.Length <= 215 ? unaLinea : unaLinea[..215] + "…";
    }

    private static string LimpiarNombreSucursal(string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return string.Empty;
        return Regex.Replace(nombre, @"\bUSFQ\b", "", RegexOptions.IgnoreCase).Trim();
    }

    private static string LimpiarTelefonoWhatsapp(string? telefono)
    {
        if (string.IsNullOrWhiteSpace(telefono)) return string.Empty;
        return Regex.Replace(telefono, @"[^\d]", "");
    }

    private static string? DetectarMimeSeguro(string nombre, ReadOnlySpan<byte> datos)
    {
        var ext = Path.GetExtension(nombre ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".jpg" or ".jpeg" when datos.Length >= 3 && datos.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) => "image/jpeg",
            ".png" when datos.Length >= 8 && datos.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) => "image/png",
            ".webp" when datos.Length >= 12 && datos.StartsWith("RIFF"u8) && datos[8..].StartsWith("WEBP"u8) => "image/webp",
            ".pdf" when datos.Length >= 5 && datos.StartsWith("%PDF-"u8) => "application/pdf",
            _ => null
        };
    }

    private sealed record AdjuntoValidado(string NombreArchivo, string MimeType, byte[] Contenido);

    private static (bool Ok, string Error, List<AdjuntoValidado> Archivos) ValidarAdjuntos(List<SoporteAdjuntoUploadDto>? adjuntos)
    {
        var validados = new List<AdjuntoValidado>();
        if (adjuntos is null || adjuntos.Count == 0) return (true, string.Empty, validados);

        if (adjuntos.Count > MaxAdjuntosPorMensaje)
            return (false, $"Puedes adjuntar como máximo {MaxAdjuntosPorMensaje} archivos por mensaje.", validados);

        foreach (var a in adjuntos)
        {
            var nombre = Path.GetFileName((a.NombreArchivo ?? string.Empty).Trim());
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 255)
                return (false, "Uno de los archivos adjuntos tiene un nombre inválido.", validados);

            if (a.Contenido is null || a.Contenido.Length <= 0)
                return (false, $"El archivo '{nombre}' está vacío.", validados);

            if (a.Contenido.Length > MaxTamanoAdjuntoBytes)
                return (false, $"El archivo '{nombre}' supera el límite de 5 MB.", validados);

            var mime = DetectarMimeSeguro(nombre, a.Contenido);
            if (mime is null)
                return (false, $"Formato no permitido en '{nombre}'. Solo se aceptan imágenes (PNG, JPG, WEBP) o PDF.", validados);

            validados.Add(new AdjuntoValidado(nombre, mime, a.Contenido));
        }

        return (true, string.Empty, validados);
    }

    public async Task<SoporteConfigDto> ObtenerConfiguracionAsync()
    {
        if (demoAislamiento.Activo) return new SoporteConfigDto();
        try
        {
            await EnsureSchemaAsync();
            var cfg = await sql.QueryFirstOrDefaultAsync<SoporteConfigDto>("""
                SELECT WhatsappNumero, CorreoSoporte, HorarioAtencion, NotificarPorCorreo
                FROM dbo.vt_soporte_config
                WHERE IdConfig = 1;
                """);
            return cfg ?? new SoporteConfigDto();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer la configuración de soporte; se usa la predeterminada.");
            return new SoporteConfigDto();
        }
    }

    public async Task<SoporteResultadoDto> GuardarConfiguracionAsync(SoporteConfigDto config)
    {
        if (!await ValidarSuperadminAsync())
            return new(false, "No autorizado.");

        var numero = LimpiarTelefonoWhatsapp(config.WhatsappNumero);
        if (numero.Length is < 8 or > 20)
            return new(false, "Ingresa un número de WhatsApp válido (solo dígitos, entre 8 y 20 caracteres, con código de país).");

        var correo = (config.CorreoSoporte ?? string.Empty).Trim();
        if (correo.Length > 200 || !MailAddress.TryCreate(correo, out var mailValido) || mailValido.Address != correo)
            return new(false, "Ingresa un correo electrónico de soporte válido.");

        var horario = (config.HorarioAtencion ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(horario))
            horario = "Lunes a Viernes 09:00 - 18:00";
        if (horario.Length > 160)
            return new(false, "El horario de atención no puede superar los 160 caracteres.");

        try
        {
            await EnsureSchemaAsync();
            await sql.ExecuteAsync("""
                IF EXISTS (SELECT 1 FROM dbo.vt_soporte_config WHERE IdConfig = 1)
                    UPDATE dbo.vt_soporte_config
                    SET WhatsappNumero = @Numero,
                        CorreoSoporte = @Correo,
                        HorarioAtencion = @Horario,
                        NotificarPorCorreo = @Notificar,
                        FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME())
                    WHERE IdConfig = 1;
                ELSE
                    INSERT INTO dbo.vt_soporte_config (IdConfig, WhatsappNumero, CorreoSoporte, HorarioAtencion, NotificarPorCorreo, FechaActualizacion)
                    VALUES (1, @Numero, @Correo, @Horario, @Notificar, DATEADD(hour, -5, SYSUTCDATETIME()));
                """, new
            {
                Numero = numero,
                Correo = correo,
                Horario = horario,
                Notificar = config.NotificarPorCorreo
            });

            try
            {
                await sql.RegistrarBitacoraAsync($"Actualiza configuración de canales de soporte ({numero})", session.IdUser);
            }
            catch { }

            hub.NotificarCambio(null);
            return new(true, "Configuración de canales de soporte actualizada correctamente.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al guardar configuración de soporte.");
            return new(false, "No se pudo guardar la configuración.");
        }
    }

    private sealed class UsuarioDbRow
    {
        public int IdUsuario { get; set; }
        public string Login { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Correo { get; set; }
        public string? Telefono { get; set; }
        public int? IdEmpresa { get; set; }
    }

    private sealed class LocalidadDbRow
    {
        public int IdLocalidad { get; set; }
        public string? NombreSucursal { get; set; }
        public string? NombreEmpresaLocalidad { get; set; }
        public int? IdEmpresa { get; set; }
        public string? NombreEmpresa { get; set; }
    }

    public async Task<SoporteContextoAdminDto?> ObtenerContextoAdminAsync()
    {
        if (!EsAdminClinicaValido()) return null;

        var usuario = await sql.QueryFirstOrDefaultAsync<UsuarioDbRow>("""
            SELECT CONVERT(int, u.user_numero) AS IdUsuario,
                   RTRIM(ISNULL(u.user_login, '')) AS Login,
                   RTRIM(ISNULL(u.user_nombre, '')) AS Nombre,
                   NULLIF(LTRIM(RTRIM(ISNULL(u.user_email, ''))), '') AS Correo,
                   COALESCE(
                       NULLIF(LTRIM(RTRIM(ISNULL(u.user_celular, ''))), ''),
                       NULLIF(LTRIM(RTRIM(ISNULL(u.user_convensional, ''))), '')
                   ) AS Telefono,
                   u.idEmpresa AS IdEmpresa
            FROM dbo.vt_usuarios u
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

        string? planEmpresa = null;
        if (idEmpresa > 0)
        {
            try
            {
                planEmpresa = await sql.QueryFirstOrDefaultAsync<string?>("""
                    IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                        SELECT TOP 1 NULLIF(LTRIM(RTRIM([Plan])), '')
                        FROM dbo.VT_SUSCRIPCION_COMPRA
                        WHERE IdEmpresa = @IdEmpresa
                        ORDER BY Fecha DESC;
                    ELSE
                        SELECT CAST(NULL AS varchar(60));
                    """, new { IdEmpresa = idEmpresa });
            }
            catch { }
        }

        var nombreSucursal = LimpiarNombreSucursal(localidad?.NombreSucursal ?? session.LocalidadDescripcion);
        if (string.IsNullOrWhiteSpace(nombreSucursal))
            nombreSucursal = session.Localidad > 0 ? $"Sucursal #{session.Localidad}" : "Sin sucursal";

        return new SoporteContextoAdminDto
        {
            IdEmpresa = idEmpresa,
            NombreEmpresa = nombreEmpresa.Trim(),
            PlanEmpresa = planEmpresa,
            IdLocalidad = localidad?.IdLocalidad ?? session.Localidad,
            NombreSucursal = nombreSucursal,
            IdUsuario = session.IdUser,
            UsuarioLogin = (!string.IsNullOrWhiteSpace(usuario?.Login) ? usuario.Login : session.LoginUser).Trim(),
            UsuarioNombre = (!string.IsNullOrWhiteSpace(usuario?.Nombre) ? usuario.Nombre : session.NombreUsuario).Trim(),
            UsuarioCorreo = usuario?.Correo,
            UsuarioTelefono = usuario?.Telefono
        };
    }

    public async Task<SoporteResultadoDto> CrearTicketAsync(SoporteCrearTicketRequest request)
    {
        if (!EsAdminClinicaValido())
            return new(false, "Solo los administradores de clínica pueden abrir tickets de soporte técnico.");

        var asunto = (request.Asunto ?? string.Empty).Trim();
        var mensaje = (request.Mensaje ?? string.Empty).Trim();
        var modulo = string.IsNullOrWhiteSpace(request.ModuloRelacionado) ? null : request.ModuloRelacionado.Trim();
        if (modulo is not null && modulo.Length > 120) modulo = modulo[..120];

        if (string.IsNullOrWhiteSpace(asunto))
            return new(false, "El asunto del ticket es obligatorio.");
        if (asunto.Length > 180)
            return new(false, "El asunto no puede superar los 180 caracteres.");
        if (string.IsNullOrWhiteSpace(mensaje))
            return new(false, "Describe el problema o consulta para poder ayudarte.");
        if (mensaje.Length > 4000)
            return new(false, "El mensaje no puede superar los 4000 caracteres.");

        var (adjOk, adjErr, adjuntos) = ValidarAdjuntos(request.Adjuntos);
        if (!adjOk) return new(false, adjErr);

        var categoria = NormalizarCategoria(request.Categoria);
        var prioridad = NormalizarPrioridad(request.Prioridad);
        var resumen = ResumenMensaje(mensaje);

        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoAdminAsync();
            if (ctx is null || ctx.IdEmpresa <= 0)
                return new(false, "Selecciona un hospital y sucursal activos antes de abrir un ticket.");

            int idTicket;
            string codigo;

            await using (var conn = await sql.OpenConnectionAsync())
            await using (var tx = await conn.BeginTransactionAsync())
            {
                try
                {
                    idTicket = await conn.ExecuteScalarAsync<int>("""
                        DECLARE @Ahora DATETIME2 = DATEADD(hour, -5, SYSUTCDATETIME());
                        INSERT INTO dbo.vt_soporte_ticket (
                            Codigo, IdEmpresa, NombreEmpresa, PlanEmpresa, IdLocalidad, NombreSucursal,
                            IdUsuarioCreador, UsuarioLogin, UsuarioNombre, UsuarioCorreo, UsuarioTelefono,
                            Categoria, Prioridad, ModuloRelacionado, Asunto, Estado,
                            SinLeerSuperadmin, SinLeerCliente, UltimoMensajeResumen,
                            FechaCreacion, FechaUltimoMensaje
                        )
                        VALUES (
                            'TMP', @IdEmpresa, @NombreEmpresa, @PlanEmpresa, @IdLocalidad, @NombreSucursal,
                            @IdUsuario, @UsuarioLogin, @UsuarioNombre, @UsuarioCorreo, @UsuarioTelefono,
                            @Categoria, @Prioridad, @ModuloRelacionado, @Asunto, 'ABIERTO',
                            1, 0, @Resumen,
                            @Ahora, @Ahora
                        );
                        SELECT CONVERT(int, SCOPE_IDENTITY());
                        """, new
                    {
                        ctx.IdEmpresa,
                        ctx.NombreEmpresa,
                        ctx.PlanEmpresa,
                        ctx.IdLocalidad,
                        ctx.NombreSucursal,
                        ctx.IdUsuario,
                        ctx.UsuarioLogin,
                        ctx.UsuarioNombre,
                        ctx.UsuarioCorreo,
                        ctx.UsuarioTelefono,
                        Categoria = categoria,
                        Prioridad = prioridad,
                        ModuloRelacionado = modulo,
                        Asunto = asunto,
                        Resumen = resumen
                    }, tx);

                    codigo = idTicket >= 10000 ? $"SUP-{idTicket}" : $"SUP-{idTicket:0000}";

                    await conn.ExecuteAsync(
                        "UPDATE dbo.vt_soporte_ticket SET Codigo = @Codigo WHERE IdTicket = @IdTicket;",
                        new { Codigo = codigo, IdTicket = idTicket }, tx);

                    var idMensaje = await conn.ExecuteScalarAsync<int>("""
                        INSERT INTO dbo.vt_soporte_mensaje (
                            IdTicket, EsSuperadmin, EsNotaInterna, IdAutor, AutorNombre, AutorLogin, Mensaje, FechaCreacion
                        )
                        VALUES (
                            @IdTicket, 0, 0, @IdAutor, @AutorNombre, @AutorLogin, @Mensaje, DATEADD(hour, -5, SYSUTCDATETIME())
                        );
                        SELECT CONVERT(int, SCOPE_IDENTITY());
                        """, new
                    {
                        IdTicket = idTicket,
                        IdAutor = ctx.IdUsuario,
                        AutorNombre = ctx.UsuarioNombre,
                        AutorLogin = ctx.UsuarioLogin,
                        Mensaje = mensaje
                    }, tx);

                    foreach (var adj in adjuntos)
                    {
                        await conn.ExecuteAsync("""
                            INSERT INTO dbo.vt_soporte_adjunto (
                                IdTicket, IdMensaje, IdEmpresa, NombreArchivo, MimeType, TamanoBytes, Contenido, FechaCreacion
                            )
                            VALUES (
                                @IdTicket, @IdMensaje, @IdEmpresa, @NombreArchivo, @MimeType, @TamanoBytes, @Contenido, DATEADD(hour, -5, SYSUTCDATETIME())
                            );
                            """, new
                        {
                            IdTicket = idTicket,
                            IdMensaje = idMensaje,
                            ctx.IdEmpresa,
                            adj.NombreArchivo,
                            adj.MimeType,
                            TamanoBytes = adj.Contenido.Length,
                            adj.Contenido
                        }, tx);
                    }

                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }

            try
            {
                await sql.RegistrarBitacoraAsync($"Abre ticket de soporte {codigo}: {asunto}", session.IdUser, idLocalidad: ctx.IdLocalidad > 0 ? ctx.IdLocalidad : null);
            }
            catch { }

            hub.NotificarCambio(ctx.IdEmpresa);

            _ = Task.Run(() => NotificarSuperadminsPorCorreoAsync(codigo, ctx.NombreEmpresa, ctx.NombreSucursal, ctx.UsuarioNombre, prioridad, asunto, mensaje, esNuevo: true));

            return new(true, $"Ticket {codigo} creado correctamente. Nuestro equipo te responderá pronto.", idTicket, codigo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al crear ticket de soporte del usuario {Usuario}", session.IdUser);
            return new(false, "No se pudo crear el ticket en este momento. Intenta nuevamente.");
        }
    }

    public async Task<List<SoporteTicketResumenDto>> ObtenerTicketsHospitalAsync()
    {
        if (!EsAdminClinicaValido()) return [];
        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoAdminAsync();
            var idEmpresa = ctx?.IdEmpresa ?? session.EmpresaId ?? 0;
            if (idEmpresa <= 0) return [];

            var lista = (await sql.QueryAsync<SoporteTicketResumenDto>("""
                SELECT TOP (200)
                       t.IdTicket, t.Codigo, t.IdEmpresa, t.NombreEmpresa, t.PlanEmpresa,
                       t.IdLocalidad, t.NombreSucursal,
                       t.IdUsuarioCreador, t.UsuarioLogin, t.UsuarioNombre, t.UsuarioCorreo, t.UsuarioTelefono,
                       t.Categoria, t.Prioridad, t.ModuloRelacionado, t.Asunto, t.Estado,
                       t.IdSuperadminAsignado, t.NombreSuperadminAsignado,
                       t.SinLeerSuperadmin, t.SinLeerCliente, t.UltimoMensajeResumen,
                       t.FechaCreacion, t.FechaUltimoMensaje, t.FechaCierre,
                       (SELECT COUNT(1) FROM dbo.vt_soporte_mensaje m WHERE m.IdTicket = t.IdTicket AND m.EsNotaInterna = 0) AS TotalMensajes
                FROM dbo.vt_soporte_ticket t
                WHERE t.IdEmpresa = @IdEmpresa
                ORDER BY CASE WHEN t.IdUsuarioCreador = @IdUsuario AND t.SinLeerCliente = 1 THEN 0
                              WHEN t.Estado IN ('ABIERTO', 'EN_ATENCION', 'ESPERANDO_CLIENTE') THEN 1
                              ELSE 2 END,
                         t.FechaUltimoMensaje DESC,
                         t.IdTicket DESC;
                """, new { IdEmpresa = idEmpresa, IdUsuario = session.IdUser })).ToList();

            foreach (var item in lista)
            {
                item.EsCreadorActual = item.IdUsuarioCreador == session.IdUser;
                // Solo el creador ve el badge de "nueva respuesta" porque solo él puede responder.
                if (!item.EsCreadorActual) item.SinLeerCliente = false;
            }

            return lista;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar tickets de soporte de la empresa {Empresa}", session.EmpresaId);
            return [];
        }
    }

    public async Task<SoporteTicketDetalleDto?> ObtenerDetalleTicketClinicaAsync(int idTicket)
    {
        if (!EsAdminClinicaValido() || idTicket <= 0) return null;
        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoAdminAsync();
            var idEmpresa = ctx?.IdEmpresa ?? session.EmpresaId ?? 0;
            if (idEmpresa <= 0) return null;

            var ticket = await sql.QueryFirstOrDefaultAsync<SoporteTicketResumenDto>("""
                SELECT t.IdTicket, t.Codigo, t.IdEmpresa, t.NombreEmpresa, t.PlanEmpresa,
                       t.IdLocalidad, t.NombreSucursal,
                       t.IdUsuarioCreador, t.UsuarioLogin, t.UsuarioNombre, t.UsuarioCorreo, t.UsuarioTelefono,
                       t.Categoria, t.Prioridad, t.ModuloRelacionado, t.Asunto, t.Estado,
                       t.IdSuperadminAsignado, t.NombreSuperadminAsignado,
                       t.SinLeerSuperadmin, t.SinLeerCliente, t.UltimoMensajeResumen,
                       t.FechaCreacion, t.FechaUltimoMensaje, t.FechaCierre,
                       (SELECT COUNT(1) FROM dbo.vt_soporte_mensaje m WHERE m.IdTicket = t.IdTicket AND m.EsNotaInterna = 0) AS TotalMensajes
                FROM dbo.vt_soporte_ticket t
                WHERE t.IdTicket = @IdTicket AND t.IdEmpresa = @IdEmpresa;
                """, new { IdTicket = idTicket, IdEmpresa = idEmpresa });

            if (ticket is null) return null;

            var mensajes = (await sql.QueryAsync<SoporteMensajeDto>("""
                SELECT IdMensaje, IdTicket, EsSuperadmin, EsNotaInterna,
                       IdAutor, AutorNombre, AutorLogin, Mensaje, FechaCreacion
                FROM dbo.vt_soporte_mensaje
                WHERE IdTicket = @IdTicket AND EsNotaInterna = 0
                ORDER BY FechaCreacion ASC, IdMensaje ASC;
                """, new { IdTicket = idTicket })).ToList();

            var adjuntos = (await sql.QueryAsync<SoporteAdjuntoMetaDto>("""
                SELECT a.IdAdjunto, a.IdTicket, a.IdMensaje, a.NombreArchivo, a.MimeType, a.TamanoBytes
                FROM dbo.vt_soporte_adjunto a
                INNER JOIN dbo.vt_soporte_mensaje m ON m.IdMensaje = a.IdMensaje
                WHERE a.IdTicket = @IdTicket AND a.IdEmpresa = @IdEmpresa AND m.EsNotaInterna = 0
                ORDER BY a.IdAdjunto ASC;
                """, new { IdTicket = idTicket, IdEmpresa = idEmpresa })).ToList();

            var adjPorMensaje = adjuntos.GroupBy(a => a.IdMensaje).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var msg in mensajes)
            {
                if (adjPorMensaje.TryGetValue(msg.IdMensaje, out var list))
                    msg.Adjuntos = list;
            }

            ticket.EsCreadorActual = ticket.IdUsuarioCreador == session.IdUser;

            // Solo limpia el badge de no leído si lo abre el administrador que creó el ticket.
            if (ticket.EsCreadorActual && ticket.SinLeerCliente)
            {
                await sql.ExecuteAsync(
                    "UPDATE dbo.vt_soporte_ticket SET SinLeerCliente = 0 WHERE IdTicket = @IdTicket AND IdEmpresa = @IdEmpresa;",
                    new { IdTicket = idTicket, IdEmpresa = idEmpresa });
                ticket.SinLeerCliente = false;
                hub.NotificarCambio(idEmpresa);
            }
            else if (!ticket.EsCreadorActual)
            {
                ticket.SinLeerCliente = false;
            }

            return new SoporteTicketDetalleDto { Ticket = ticket, Mensajes = mensajes };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar detalle del ticket #{IdTicket}", idTicket);
            return null;
        }
    }

    public async Task<SoporteResultadoDto> AgregarMensajeClinicaAsync(int idTicket, string mensaje, List<SoporteAdjuntoUploadDto>? adjuntos = null)
    {
        if (!EsAdminClinicaValido())
            return new(false, "Solo los administradores de clínica pueden responder tickets de soporte.");

        if (idTicket <= 0)
            return new(false, "Ticket inválido.");

        var texto = (mensaje ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(texto))
            return new(false, "Escribe un mensaje antes de enviar.");
        if (texto.Length > 4000)
            return new(false, "El mensaje no puede superar los 4000 caracteres.");

        var (adjOk, adjErr, adjValidados) = ValidarAdjuntos(adjuntos);
        if (!adjOk) return new(false, adjErr);

        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoAdminAsync();
            if (ctx is null || ctx.IdEmpresa <= 0)
                return new(false, "Contexto de hospital inválido.");

            var ticket = await sql.QueryFirstOrDefaultAsync<SoporteTicketResumenDto>("""
                SELECT IdTicket, Codigo, IdEmpresa, NombreEmpresa, NombreSucursal,
                       IdUsuarioCreador, Prioridad, Asunto, Estado
                FROM dbo.vt_soporte_ticket
                WHERE IdTicket = @IdTicket AND IdEmpresa = @IdEmpresa;
                """, new { IdTicket = idTicket, IdEmpresa = ctx.IdEmpresa });

            if (ticket is null)
                return new(false, "No se encontró el ticket en tu hospital.");

            if (ticket.IdUsuarioCreador != session.IdUser)
                return new(false, "Solo el administrador que abrió este ticket puede enviar respuestas.");

            if (string.Equals(ticket.Estado, "CERRADO", StringComparison.OrdinalIgnoreCase))
                return new(false, "El ticket está cerrado. Reábrelo si necesitas continuar la conversación.");

            var resumen = ResumenMensaje(texto);

            await using (var conn = await sql.OpenConnectionAsync())
            await using (var tx = await conn.BeginTransactionAsync())
            {
                try
                {
                    var idMensaje = await conn.ExecuteScalarAsync<int>("""
                        INSERT INTO dbo.vt_soporte_mensaje (
                            IdTicket, EsSuperadmin, EsNotaInterna, IdAutor, AutorNombre, AutorLogin, Mensaje, FechaCreacion
                        )
                        VALUES (
                            @IdTicket, 0, 0, @IdAutor, @AutorNombre, @AutorLogin, @Mensaje, DATEADD(hour, -5, SYSUTCDATETIME())
                        );
                        SELECT CONVERT(int, SCOPE_IDENTITY());
                        """, new
                    {
                        IdTicket = idTicket,
                        IdAutor = ctx.IdUsuario,
                        AutorNombre = ctx.UsuarioNombre,
                        AutorLogin = ctx.UsuarioLogin,
                        Mensaje = texto
                    }, tx);

                    foreach (var adj in adjValidados)
                    {
                        await conn.ExecuteAsync("""
                            INSERT INTO dbo.vt_soporte_adjunto (
                                IdTicket, IdMensaje, IdEmpresa, NombreArchivo, MimeType, TamanoBytes, Contenido, FechaCreacion
                            )
                            VALUES (
                                @IdTicket, @IdMensaje, @IdEmpresa, @NombreArchivo, @MimeType, @TamanoBytes, @Contenido, DATEADD(hour, -5, SYSUTCDATETIME())
                            );
                            """, new
                        {
                            IdTicket = idTicket,
                            IdMensaje = idMensaje,
                            ctx.IdEmpresa,
                            adj.NombreArchivo,
                            adj.MimeType,
                            TamanoBytes = adj.Contenido.Length,
                            adj.Contenido
                        }, tx);
                    }

                    await conn.ExecuteAsync("""
                        UPDATE dbo.vt_soporte_ticket
                        SET SinLeerSuperadmin = 1,
                            SinLeerCliente = 0,
                            Estado = CASE WHEN Estado IN ('ESPERANDO_CLIENTE', 'RESUELTO') THEN 'ABIERTO' ELSE Estado END,
                            FechaCierre = CASE WHEN Estado IN ('ESPERANDO_CLIENTE', 'RESUELTO') THEN NULL ELSE FechaCierre END,
                            UltimoMensajeResumen = @Resumen,
                            FechaUltimoMensaje = DATEADD(hour, -5, SYSUTCDATETIME())
                        WHERE IdTicket = @IdTicket AND IdEmpresa = @IdEmpresa AND IdUsuarioCreador = @IdUsuario;
                        """, new
                    {
                        IdTicket = idTicket,
                        ctx.IdEmpresa,
                        IdUsuario = session.IdUser,
                        Resumen = resumen
                    }, tx);

                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }

            hub.NotificarCambio(ctx.IdEmpresa);
            _ = Task.Run(() => NotificarSuperadminsPorCorreoAsync(ticket.Codigo, ticket.NombreEmpresa, ticket.NombreSucursal, ctx.UsuarioNombre, ticket.Prioridad, ticket.Asunto, texto, esNuevo: false));

            return new(true, "Respuesta enviada correctamente.", idTicket, ticket.Codigo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al enviar respuesta clínica en ticket #{IdTicket}", idTicket);
            return new(false, "No se pudo enviar tu respuesta. Intenta nuevamente.");
        }
    }

    public async Task<SoporteResultadoDto> CambiarEstadoPorCreadorAsync(int idTicket, string accion)
    {
        if (!EsAdminClinicaValido())
            return new(false, "No autorizado.");

        var idEmpresa = session.EmpresaId ?? 0;
        if (idEmpresa <= 0)
        {
            var ctx = await ObtenerContextoAdminAsync();
            idEmpresa = ctx?.IdEmpresa ?? 0;
        }
        if (idEmpresa <= 0 || idTicket <= 0)
            return new(false, "Ticket inválido.");

        var accionNorm = (accion ?? string.Empty).Trim().ToUpperInvariant();
        if (accionNorm is not ("RESOLVER" or "REABRIR"))
            return new(false, "Acción inválida.");

        try
        {
            await EnsureSchemaAsync();
            var rows = accionNorm == "RESOLVER"
                ? await sql.ExecuteAsync("""
                    UPDATE dbo.vt_soporte_ticket
                    SET Estado = 'RESUELTO',
                        FechaCierre = DATEADD(hour, -5, SYSUTCDATETIME()),
                        SinLeerCliente = 0
                    WHERE IdTicket = @IdTicket AND IdEmpresa = @IdEmpresa AND IdUsuarioCreador = @IdUsuario;
                    """, new { IdTicket = idTicket, IdEmpresa = idEmpresa, IdUsuario = session.IdUser })
                : await sql.ExecuteAsync("""
                    UPDATE dbo.vt_soporte_ticket
                    SET Estado = 'ABIERTO',
                        FechaCierre = NULL,
                        SinLeerSuperadmin = 1,
                        FechaUltimoMensaje = DATEADD(hour, -5, SYSUTCDATETIME())
                    WHERE IdTicket = @IdTicket AND IdEmpresa = @IdEmpresa AND IdUsuarioCreador = @IdUsuario;
                    """, new { IdTicket = idTicket, IdEmpresa = idEmpresa, IdUsuario = session.IdUser });

            if (rows <= 0)
                return new(false, "Solo el administrador que abrió este ticket puede cambiar su estado.");

            hub.NotificarCambio(idEmpresa);
            return new(true, accionNorm == "RESOLVER" ? "Ticket marcado como resuelto." : "Ticket reabierto correctamente.", idTicket);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cambiar estado de ticket #{IdTicket}", idTicket);
            return new(false, "No se pudo actualizar el estado del ticket.");
        }
    }

    public async Task<SoporteAdjuntoArchivoDto?> DescargarAdjuntoClinicaAsync(int idAdjunto)
    {
        if (!EsAdminClinicaValido() || idAdjunto <= 0) return null;
        try
        {
            await EnsureSchemaAsync();
            var ctx = await ObtenerContextoAdminAsync();
            var idEmpresa = ctx?.IdEmpresa ?? session.EmpresaId ?? 0;
            if (idEmpresa <= 0) return null;

            return await sql.QueryFirstOrDefaultAsync<SoporteAdjuntoArchivoDto>("""
                SELECT a.NombreArchivo, a.MimeType, a.Contenido
                FROM dbo.vt_soporte_adjunto a
                INNER JOIN dbo.vt_soporte_mensaje m ON m.IdMensaje = a.IdMensaje
                WHERE a.IdAdjunto = @IdAdjunto AND a.IdEmpresa = @IdEmpresa AND m.EsNotaInterna = 0;
                """, new { IdAdjunto = idAdjunto, IdEmpresa = idEmpresa });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al descargar adjunto #{IdAdjunto}", idAdjunto);
            return null;
        }
    }

    public async Task<int> ContarNoLeidosClinicaAsync()
    {
        if (!EsAdminClinicaValido()) return 0;
        try
        {
            await EnsureSchemaAsync();
            var idEmpresa = session.EmpresaId ?? 0;
            if (idEmpresa <= 0)
            {
                var ctx = await ObtenerContextoAdminAsync();
                idEmpresa = ctx?.IdEmpresa ?? 0;
            }
            if (idEmpresa <= 0) return 0;

            return await sql.ExecuteScalarAsync<int>("""
                SELECT COUNT(1)
                FROM dbo.vt_soporte_ticket
                WHERE IdEmpresa = @IdEmpresa AND IdUsuarioCreador = @IdUsuario AND SinLeerCliente = 1;
                """, new { IdEmpresa = idEmpresa, IdUsuario = session.IdUser });
        }
        catch
        {
            return 0;
        }
    }

    public async Task<int> ContarNoLeidosSuperadminAsync()
    {
        if (!await ValidarSuperadminAsync()) return 0;
        try
        {
            await EnsureSchemaAsync();
            return await sql.ExecuteScalarAsync<int>("""
                SELECT COUNT(1)
                FROM dbo.vt_soporte_ticket
                WHERE SinLeerSuperadmin = 1 AND Estado <> 'CERRADO';
                """);
        }
        catch
        {
            return 0;
        }
    }

    public async Task<List<SoporteEmpresaFiltroDto>> ObtenerEmpresasFiltroSuperadminAsync()
    {
        if (!await ValidarSuperadminAsync()) return [];
        try
        {
            await EnsureSchemaAsync();
            return (await sql.QueryAsync<SoporteEmpresaFiltroDto>("""
                SELECT DISTINCT
                       t.IdEmpresa,
                       COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), t.NombreEmpresa) AS Nombre
                FROM dbo.vt_soporte_ticket t
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = t.IdEmpresa
                ORDER BY Nombre;
                """)).ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar empresas de soporte.");
            return [];
        }
    }

    private sealed class KpiRow
    {
        public int Total { get; set; }
        public int Abiertos { get; set; }
        public int Urgentes { get; set; }
        public int SinLeer { get; set; }
        public int Resueltos { get; set; }
    }

    public async Task<SoporteBandejaSuperadminDto> ObtenerBandejaSuperadminAsync(SoporteFiltroSuperadminDto filtro)
    {
        if (!await ValidarSuperadminAsync()) return new();

        try
        {
            await EnsureSchemaAsync();
            var kpi = await sql.QueryFirstOrDefaultAsync<KpiRow>("""
                SELECT COUNT(1) AS Total,
                       ISNULL(SUM(CASE WHEN Estado IN ('ABIERTO', 'EN_ATENCION', 'ESPERANDO_CLIENTE') THEN 1 ELSE 0 END), 0) AS Abiertos,
                       ISNULL(SUM(CASE WHEN Prioridad = 'URGENTE' AND Estado NOT IN ('RESUELTO', 'CERRADO') THEN 1 ELSE 0 END), 0) AS Urgentes,
                       ISNULL(SUM(CASE WHEN SinLeerSuperadmin = 1 AND Estado <> 'CERRADO' THEN 1 ELSE 0 END), 0) AS SinLeer,
                       ISNULL(SUM(CASE WHEN Estado IN ('RESUELTO', 'CERRADO') THEN 1 ELSE 0 END), 0) AS Resueltos
                FROM dbo.vt_soporte_ticket;
                """) ?? new();

            var estadoRaw = (filtro.Estado ?? string.Empty).Trim().ToUpperInvariant();
            string? estadoGrupo = estadoRaw is "ACTIVOS" or "CERRADOS" ? estadoRaw : null;
            var estado = estadoGrupo is null && !string.IsNullOrWhiteSpace(estadoRaw) && TryNormalizarEstado(estadoRaw, out var eNorm) ? eNorm : null;
            var prioridad = !string.IsNullOrWhiteSpace(filtro.Prioridad) && PrioridadesValidas.Contains(filtro.Prioridad.Trim())
                ? filtro.Prioridad.Trim().ToUpperInvariant()
                : null;
            var busqueda = string.IsNullOrWhiteSpace(filtro.Busqueda) ? null : filtro.Busqueda.Trim();
            var busquedaLike = busqueda is null ? null : $"%{busqueda}%";

            var items = (await sql.QueryAsync<SoporteTicketResumenDto>("""
                SELECT TOP (300)
                       t.IdTicket, t.Codigo, t.IdEmpresa,
                       COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), t.NombreEmpresa) AS NombreEmpresa,
                       t.PlanEmpresa, t.IdLocalidad,
                       COALESCE(NULLIF(LTRIM(RTRIM(l.loc_descripcion)), ''), t.NombreSucursal) AS NombreSucursal,
                       t.IdUsuarioCreador, t.UsuarioLogin, t.UsuarioNombre, t.UsuarioCorreo, t.UsuarioTelefono,
                       t.Categoria, t.Prioridad, t.ModuloRelacionado, t.Asunto, t.Estado,
                       t.IdSuperadminAsignado, t.NombreSuperadminAsignado,
                       t.SinLeerSuperadmin, t.SinLeerCliente, t.UltimoMensajeResumen,
                       t.FechaCreacion, t.FechaUltimoMensaje, t.FechaCierre,
                       (SELECT COUNT(1) FROM dbo.vt_soporte_mensaje m WHERE m.IdTicket = t.IdTicket) AS TotalMensajes
                FROM dbo.vt_soporte_ticket t
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = t.IdEmpresa
                LEFT JOIN dbo.vt_localidades l ON l.loc_id = t.IdLocalidad
                WHERE (@IdEmpresa IS NULL OR t.IdEmpresa = @IdEmpresa)
                  AND (
                        (@EstadoGrupo = 'ACTIVOS' AND t.Estado IN ('ABIERTO', 'EN_ATENCION', 'ESPERANDO_CLIENTE'))
                     OR (@EstadoGrupo = 'CERRADOS' AND t.Estado IN ('RESUELTO', 'CERRADO'))
                     OR (@EstadoGrupo IS NULL AND (@Estado IS NULL OR t.Estado = @Estado))
                  )
                  AND (@Prioridad IS NULL OR t.Prioridad = @Prioridad)
                  AND (@SoloSinLeer = 0 OR (t.SinLeerSuperadmin = 1 AND t.Estado <> 'CERRADO'))
                  AND (@BusquedaLike IS NULL
                       OR t.Codigo LIKE @BusquedaLike
                       OR t.Asunto LIKE @BusquedaLike
                       OR ISNULL(t.UltimoMensajeResumen, '') LIKE @BusquedaLike
                       OR t.NombreEmpresa LIKE @BusquedaLike
                       OR ISNULL(e.nombre, '') LIKE @BusquedaLike
                       OR t.NombreSucursal LIKE @BusquedaLike
                       OR ISNULL(l.loc_descripcion, '') LIKE @BusquedaLike
                       OR t.UsuarioNombre LIKE @BusquedaLike
                       OR t.UsuarioLogin LIKE @BusquedaLike)
                ORDER BY CASE WHEN t.Estado IN ('RESUELTO', 'CERRADO') THEN 4
                              WHEN t.SinLeerSuperadmin = 1 THEN 0
                              WHEN t.Prioridad = 'URGENTE' THEN 1
                              WHEN t.Estado IN ('ABIERTO', 'EN_ATENCION') THEN 2
                              ELSE 3 END,
                         t.FechaUltimoMensaje DESC,
                         t.IdTicket DESC;
                """, new
            {
                IdEmpresa = filtro.IdEmpresa is > 0 ? filtro.IdEmpresa : null,
                EstadoGrupo = estadoGrupo,
                Estado = estado,
                Prioridad = prioridad,
                SoloSinLeer = filtro.SoloSinLeer ? 1 : 0,
                BusquedaLike = busquedaLike
            })).ToList();

            return new SoporteBandejaSuperadminDto
            {
                Total = kpi.Total,
                Abiertos = kpi.Abiertos,
                Urgentes = kpi.Urgentes,
                SinLeer = kpi.SinLeer,
                Resueltos = kpi.Resueltos,
                Items = items
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar bandeja de soporte superadmin.");
            return new();
        }
    }

    public async Task<SoporteTicketDetalleDto?> ObtenerDetalleTicketSuperadminAsync(int idTicket)
    {
        if (!await ValidarSuperadminAsync() || idTicket <= 0) return null;
        try
        {
            await EnsureSchemaAsync();
            var ticket = await sql.QueryFirstOrDefaultAsync<SoporteTicketResumenDto>("""
                SELECT t.IdTicket, t.Codigo, t.IdEmpresa,
                       COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), t.NombreEmpresa) AS NombreEmpresa,
                       t.PlanEmpresa, t.IdLocalidad,
                       COALESCE(NULLIF(LTRIM(RTRIM(l.loc_descripcion)), ''), t.NombreSucursal) AS NombreSucursal,
                       t.IdUsuarioCreador, t.UsuarioLogin, t.UsuarioNombre, t.UsuarioCorreo, t.UsuarioTelefono,
                       t.Categoria, t.Prioridad, t.ModuloRelacionado, t.Asunto, t.Estado,
                       t.IdSuperadminAsignado, t.NombreSuperadminAsignado,
                       t.SinLeerSuperadmin, t.SinLeerCliente, t.UltimoMensajeResumen,
                       t.FechaCreacion, t.FechaUltimoMensaje, t.FechaCierre,
                       (SELECT COUNT(1) FROM dbo.vt_soporte_mensaje m WHERE m.IdTicket = t.IdTicket) AS TotalMensajes
                FROM dbo.vt_soporte_ticket t
                LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = t.IdEmpresa
                LEFT JOIN dbo.vt_localidades l ON l.loc_id = t.IdLocalidad
                WHERE t.IdTicket = @IdTicket;
                """, new { IdTicket = idTicket });

            if (ticket is null) return null;

            var mensajes = (await sql.QueryAsync<SoporteMensajeDto>("""
                SELECT IdMensaje, IdTicket, EsSuperadmin, EsNotaInterna,
                       IdAutor, AutorNombre, AutorLogin, Mensaje, FechaCreacion
                FROM dbo.vt_soporte_mensaje
                WHERE IdTicket = @IdTicket
                ORDER BY FechaCreacion ASC, IdMensaje ASC;
                """, new { IdTicket = idTicket })).ToList();

            var adjuntos = (await sql.QueryAsync<SoporteAdjuntoMetaDto>("""
                SELECT IdAdjunto, IdTicket, IdMensaje, NombreArchivo, MimeType, TamanoBytes
                FROM dbo.vt_soporte_adjunto
                WHERE IdTicket = @IdTicket
                ORDER BY IdAdjunto ASC;
                """, new { IdTicket = idTicket })).ToList();

            var adjPorMensaje = adjuntos.GroupBy(a => a.IdMensaje).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var msg in mensajes)
            {
                if (adjPorMensaje.TryGetValue(msg.IdMensaje, out var list))
                    msg.Adjuntos = list;
            }

            if (ticket.SinLeerSuperadmin)
            {
                await sql.ExecuteAsync("UPDATE dbo.vt_soporte_ticket SET SinLeerSuperadmin = 0 WHERE IdTicket = @IdTicket;", new { IdTicket = idTicket });
                ticket.SinLeerSuperadmin = false;
                hub.NotificarCambio(ticket.IdEmpresa);
            }

            return new SoporteTicketDetalleDto { Ticket = ticket, Mensajes = mensajes };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al cargar detalle superadmin del ticket #{IdTicket}", idTicket);
            return null;
        }
    }

    public async Task<SoporteResultadoDto> ResponderSuperadminAsync(int idTicket, string mensaje, bool esNotaInterna, string? nuevoEstado, List<SoporteAdjuntoUploadDto>? adjuntos = null)
    {
        if (!await ValidarSuperadminAsync())
            return new(false, "No autorizado.");

        if (idTicket <= 0)
            return new(false, "Ticket inválido.");

        var texto = (mensaje ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(texto))
            return new(false, "Escribe el mensaje o nota interna.");
        if (texto.Length > 4000)
            return new(false, "El mensaje no puede superar los 4000 caracteres.");

        string? estadoFinal = null;
        if (!string.IsNullOrWhiteSpace(nuevoEstado))
        {
            if (!TryNormalizarEstado(nuevoEstado, out var eNorm))
                return new(false, "El estado seleccionado no es válido.");
            estadoFinal = eNorm;
        }

        var (adjOk, adjErr, adjValidados) = ValidarAdjuntos(adjuntos);
        if (!adjOk) return new(false, adjErr);

        try
        {
            await EnsureSchemaAsync();
            var ticket = await sql.QueryFirstOrDefaultAsync<SoporteTicketResumenDto>("""
                SELECT IdTicket, Codigo, IdEmpresa, NombreEmpresa, Asunto, Estado, UsuarioNombre, UsuarioCorreo
                FROM dbo.vt_soporte_ticket
                WHERE IdTicket = @IdTicket;
                """, new { IdTicket = idTicket });

            if (ticket is null)
                return new(false, "No se encontró el ticket.");

            var autorNombre = string.IsNullOrWhiteSpace(session.NombreUsuario) ? session.LoginUser : session.NombreUsuario.Trim();
            var autorLogin = session.LoginUser.Trim();
            var resumen = ResumenMensaje(texto);
            var estadoCalculado = estadoFinal
                ?? (esNotaInterna ? ticket.Estado : (ticket.Estado == "ABIERTO" ? "ESPERANDO_CLIENTE" : ticket.Estado));

            await using (var conn = await sql.OpenConnectionAsync())
            await using (var tx = await conn.BeginTransactionAsync())
            {
                try
                {
                    var idMensaje = await conn.ExecuteScalarAsync<int>("""
                        INSERT INTO dbo.vt_soporte_mensaje (
                            IdTicket, EsSuperadmin, EsNotaInterna, IdAutor, AutorNombre, AutorLogin, Mensaje, FechaCreacion
                        )
                        VALUES (
                            @IdTicket, 1, @EsNotaInterna, @IdAutor, @AutorNombre, @AutorLogin, @Mensaje, DATEADD(hour, -5, SYSUTCDATETIME())
                        );
                        SELECT CONVERT(int, SCOPE_IDENTITY());
                        """, new
                    {
                        IdTicket = idTicket,
                        EsNotaInterna = esNotaInterna ? 1 : 0,
                        IdAutor = session.IdUser,
                        AutorNombre = autorNombre,
                        AutorLogin = autorLogin,
                        Mensaje = texto
                    }, tx);

                    foreach (var adj in adjValidados)
                    {
                        await conn.ExecuteAsync("""
                            INSERT INTO dbo.vt_soporte_adjunto (
                                IdTicket, IdMensaje, IdEmpresa, NombreArchivo, MimeType, TamanoBytes, Contenido, FechaCreacion
                            )
                            VALUES (
                                @IdTicket, @IdMensaje, @IdEmpresa, @NombreArchivo, @MimeType, @TamanoBytes, @Contenido, DATEADD(hour, -5, SYSUTCDATETIME())
                            );
                            """, new
                        {
                            IdTicket = idTicket,
                            IdMensaje = idMensaje,
                            ticket.IdEmpresa,
                            adj.NombreArchivo,
                            adj.MimeType,
                            TamanoBytes = adj.Contenido.Length,
                            adj.Contenido
                        }, tx);
                    }

                    if (esNotaInterna)
                    {
                        await conn.ExecuteAsync("""
                            UPDATE dbo.vt_soporte_ticket
                            SET SinLeerSuperadmin = 0,
                                Estado = @Estado,
                                FechaCierre = CASE WHEN @Estado IN ('RESUELTO', 'CERRADO') THEN COALESCE(FechaCierre, DATEADD(hour, -5, SYSUTCDATETIME())) ELSE NULL END
                            WHERE IdTicket = @IdTicket;
                            """, new { IdTicket = idTicket, Estado = estadoCalculado }, tx);
                    }
                    else
                    {
                        await conn.ExecuteAsync("""
                            UPDATE dbo.vt_soporte_ticket
                            SET SinLeerCliente = 1,
                                SinLeerSuperadmin = 0,
                                Estado = @Estado,
                                IdSuperadminAsignado = COALESCE(IdSuperadminAsignado, @IdSuperadmin),
                                NombreSuperadminAsignado = COALESCE(NombreSuperadminAsignado, @NombreSuperadmin),
                                UltimoMensajeResumen = @Resumen,
                                FechaUltimoMensaje = DATEADD(hour, -5, SYSUTCDATETIME()),
                                FechaCierre = CASE WHEN @Estado IN ('RESUELTO', 'CERRADO') THEN COALESCE(FechaCierre, DATEADD(hour, -5, SYSUTCDATETIME())) ELSE NULL END
                            WHERE IdTicket = @IdTicket;
                            """, new
                        {
                            IdTicket = idTicket,
                            Estado = estadoCalculado,
                            IdSuperadmin = session.IdUser,
                            NombreSuperadmin = autorNombre,
                            Resumen = resumen
                        }, tx);
                    }

                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }

            try
            {
                await sql.RegistrarBitacoraAsync(
                    esNotaInterna ? $"Agrega nota interna al ticket {ticket.Codigo}" : $"Responde ticket de soporte {ticket.Codigo}",
                    session.IdUser);
            }
            catch { }

            hub.NotificarCambio(ticket.IdEmpresa);

            if (!esNotaInterna && !string.IsNullOrWhiteSpace(ticket.UsuarioCorreo))
            {
                _ = Task.Run(() => NotificarClientePorCorreoAsync(ticket.UsuarioCorreo, ticket.UsuarioNombre, ticket.Codigo, ticket.Asunto, texto, estadoCalculado));
            }

            return new(true, esNotaInterna ? "Nota interna guardada." : "Respuesta enviada al administrador.", idTicket, ticket.Codigo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al responder ticket #{IdTicket}", idTicket);
            return new(false, "No se pudo guardar la respuesta.");
        }
    }

    public async Task<SoporteResultadoDto> ActualizarTicketSuperadminAsync(int idTicket, string nuevoEstado, bool asignarme)
    {
        if (!await ValidarSuperadminAsync())
            return new(false, "No autorizado.");

        if (idTicket <= 0 || !TryNormalizarEstado(nuevoEstado, out var estado))
            return new(false, "Estado inválido.");

        try
        {
            await EnsureSchemaAsync();
            var ticket = await sql.QueryFirstOrDefaultAsync<SoporteTicketResumenDto>(
                "SELECT IdTicket, Codigo, IdEmpresa FROM dbo.vt_soporte_ticket WHERE IdTicket = @IdTicket;",
                new { IdTicket = idTicket });
            if (ticket is null) return new(false, "No se encontró el ticket.");

            var nombre = string.IsNullOrWhiteSpace(session.NombreUsuario) ? session.LoginUser : session.NombreUsuario.Trim();
            await sql.ExecuteAsync("""
                UPDATE dbo.vt_soporte_ticket
                SET Estado = @Estado,
                    IdSuperadminAsignado = CASE WHEN @Asignarme = 1 THEN @IdSuperadmin ELSE IdSuperadminAsignado END,
                    NombreSuperadminAsignado = CASE WHEN @Asignarme = 1 THEN @Nombre ELSE NombreSuperadminAsignado END,
                    FechaCierre = CASE WHEN @Estado IN ('RESUELTO', 'CERRADO') THEN COALESCE(FechaCierre, DATEADD(hour, -5, SYSUTCDATETIME())) ELSE NULL END
                WHERE IdTicket = @IdTicket;
                """, new
            {
                IdTicket = idTicket,
                Estado = estado,
                Asignarme = asignarme ? 1 : 0,
                IdSuperadmin = session.IdUser,
                Nombre = nombre
            });

            hub.NotificarCambio(ticket.IdEmpresa);
            return new(true, "Ticket actualizado correctamente.", idTicket, ticket.Codigo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al actualizar ticket #{IdTicket}", idTicket);
            return new(false, "No se pudo actualizar el ticket.");
        }
    }

    public async Task<SoporteAdjuntoArchivoDto?> DescargarAdjuntoSuperadminAsync(int idAdjunto)
    {
        if (!await ValidarSuperadminAsync() || idAdjunto <= 0) return null;
        try
        {
            await EnsureSchemaAsync();
            return await sql.QueryFirstOrDefaultAsync<SoporteAdjuntoArchivoDto>("""
                SELECT NombreArchivo, MimeType, Contenido
                FROM dbo.vt_soporte_adjunto
                WHERE IdAdjunto = @IdAdjunto;
                """, new { IdAdjunto = idAdjunto });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error al descargar adjunto superadmin #{IdAdjunto}", idAdjunto);
            return null;
        }
    }

    private async Task NotificarSuperadminsPorCorreoAsync(
        string codigo, string hospital, string sucursal, string adminNombre,
        string prioridad, string asunto, string mensaje, bool esNuevo)
    {
        if (demoAislamiento.Activo) return;
        try
        {
            var cfg = await ObtenerConfiguracionAsync();
            if (!cfg.NotificarPorCorreo) return;

            var correos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(cfg.CorreoSoporte) && MailAddress.TryCreate(cfg.CorreoSoporte.Trim(), out var mailCfg))
                correos.Add(mailCfg.Address);

            using var scope = scopeFactory.CreateScope();
            var scopedSql = scope.ServiceProvider.GetRequiredService<ISqlDataService>();
            var correosSa = await scopedSql.QueryAsync<string>("""
                SELECT DISTINCT LTRIM(RTRIM(ISNULL(u.user_email, '')))
                FROM dbo.vt_usuarios u
                INNER JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                WHERE u.user_estado = 'A' AND r.tipuser_es_superadmin = 1
                  AND ISNULL(LTRIM(RTRIM(u.user_email)), '') <> '';
                """);
            foreach (var c in correosSa)
            {
                if (MailAddress.TryCreate(c, out var m)) correos.Add(m.Address);
            }

            if (correos.Count == 0) return;

            var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailService>();
            var titulo = esNuevo ? $"Nuevo ticket de soporte {codigo}" : $"Nueva respuesta en ticket {codigo}";
            var asuntoMail = $"[e-ForVets Soporte] {codigo} ({prioridad}) — {asunto}";
            var html = $"""
                <div style="font-family:Arial,sans-serif;max-width:600px;margin:auto;color:#18354f">
                  <div style="background:#07568c;color:#fff;padding:20px;border-radius:10px 10px 0 0">
                    <strong>e-ForVets · Soporte Técnico</strong>
                    <h2 style="margin:8px 0 0;font-size:18px">{WebUtility.HtmlEncode(titulo)}</h2>
                  </div>
                  <div style="border:1px solid #dce8ef;padding:20px;border-radius:0 0 10px 10px">
                    <p><strong>Hospital:</strong> {WebUtility.HtmlEncode(hospital)} ({WebUtility.HtmlEncode(sucursal)})</p>
                    <p><strong>Administrador:</strong> {WebUtility.HtmlEncode(adminNombre)}</p>
                    <p><strong>Prioridad:</strong> {WebUtility.HtmlEncode(prioridad)}</p>
                    <p><strong>Asunto:</strong> {WebUtility.HtmlEncode(asunto)}</p>
                    <div style="background:#f4f8fb;padding:12px;border-radius:8px;white-space:pre-wrap;margin-top:12px">{WebUtility.HtmlEncode(ResumenMensaje(mensaje))}</div>
                    <p style="margin-top:16px;font-size:13px;color:#516f86">Ingresa a <strong>Superadministración &rarr; Soporte técnico</strong> para atender este caso.</p>
                  </div>
                </div>
                """;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            foreach (var dest in correos)
            {
                try
                {
                    await emailSvc.EnviarAsync(dest, asuntoMail, html, cts.Token);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "No se pudo enviar aviso de soporte {Codigo} a un destinatario.", codigo);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo procesar notificación por correo para soporte {Codigo}.", codigo);
        }
    }

    private async Task NotificarClientePorCorreoAsync(
        string destinatario, string nombreCliente, string codigo, string asunto, string mensaje, string estado)
    {
        if (demoAislamiento.Activo) return;
        try
        {
            var cfg = await ObtenerConfiguracionAsync();
            if (!cfg.NotificarPorCorreo) return;
            if (!MailAddress.TryCreate(destinatario.Trim(), out var mailDest)) return;

            using var scope = scopeFactory.CreateScope();
            var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailService>();
            var asuntoMail = $"[e-ForVets Soporte] Respuesta en ticket {codigo}: {asunto}";
            var html = $"""
                <div style="font-family:Arial,sans-serif;max-width:600px;margin:auto;color:#18354f">
                  <div style="background:#07568c;color:#fff;padding:20px;border-radius:10px 10px 0 0">
                    <strong>e-ForVets · Soporte Técnico</strong>
                    <h2 style="margin:8px 0 0;font-size:18px">Tienes una nueva respuesta ({WebUtility.HtmlEncode(codigo)})</h2>
                  </div>
                  <div style="border:1px solid #dce8ef;padding:20px;border-radius:0 0 10px 10px">
                    <p>Hola {WebUtility.HtmlEncode(nombreCliente)},</p>
                    <p>Nuestro equipo ha respondido tu solicitud <strong>{WebUtility.HtmlEncode(asunto)}</strong> (estado: <strong>{WebUtility.HtmlEncode(estado)}</strong>):</p>
                    <div style="background:#f4f8fb;padding:12px;border-radius:8px;white-space:pre-wrap;margin-top:12px">{WebUtility.HtmlEncode(ResumenMensaje(mensaje))}</div>
                    <p style="margin-top:16px;font-size:13px;color:#516f86">Ingresa a <strong>e-ForVets &rarr; Soporte técnico</strong> para ver el hilo completo y responder.</p>
                  </div>
                </div>
                """;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await emailSvc.EnviarAsync(mailDest.Address, asuntoMail, html, cts.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo enviar correo al cliente por respuesta en ticket {Codigo}.", codigo);
        }
    }
}
