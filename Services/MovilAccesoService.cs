using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService(
    ISqlDataService db,
    IEmailService emailService,
    IDataProtectionProvider dataProtection,
    IWebHostEnvironment env,
    ILogger<MovilAccesoService> logger,
    NotificacionClinicaHub notificacionHub,
    SessionStateService session,
    IAuthService auth,
    IReportExportService reportExport,
    DirectorioFirmaClinica directorioFirmaClinica,
    IServiceScopeFactory scopeFactory)
{
    private const string AlfabetoClaveTemporal = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly PasswordHasher<string> Hasher = new();
    private readonly ITimeLimitedDataProtector _tokenProtector =
        dataProtection.CreateProtector("HosvetKardex.MovilAuth.Token.v1").ToTimeLimitedDataProtector();
    private readonly ITimeLimitedDataProtector _fotoProtector =
        dataProtection.CreateProtector("HosvetKardex.MovilFoto.Token.v1").ToTimeLimitedDataProtector();

    private static bool _schemaListo;
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);

    public async Task EnsureSchemaAsync()
    {
        if (_schemaListo) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (_schemaListo) return;
            const string sql = """
                IF OBJECT_ID('dbo.vt_clientes_acceso_movil', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_acceso_movil (
                        IdAcceso INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        PaCodigo INT NOT NULL,
                        IdEmpresa INT NULL,
                        Correo NVARCHAR(180) NOT NULL,
                        ClaveHash NVARCHAR(500) NOT NULL,
                        DebeCambiarClave BIT NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_DebeCambiar DEFAULT (1),
                        Activo BIT NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_Activo DEFAULT (1),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_FechaCreacion DEFAULT (GETDATE()),
                        FechaUltimoCambio DATETIME2 NULL,
                        FechaUltimoIngreso DATETIME2 NULL
                    );
                    CREATE UNIQUE INDEX UQ_vt_clientes_acceso_movil_Correo ON dbo.vt_clientes_acceso_movil (Correo);
                END;
                IF OBJECT_ID('dbo.vt_clientes_movil_vinculo', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_movil_vinculo (
                        IdVinculo INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdAcceso INT NOT NULL REFERENCES dbo.vt_clientes_acceso_movil(IdAcceso),
                        PaCodigo INT NOT NULL,
                        IdEmpresa INT NULL,
                        Estado CHAR(1) NOT NULL CHECK (Estado IN ('P', 'A', 'R')),
                        FechaCreacion DATETIME2 NOT NULL DEFAULT (GETDATE()),
                        FechaRespuesta DATETIME2 NULL
                    );
                    CREATE UNIQUE INDEX UQ_vt_clientes_movil_vinculo_PaCodigo ON dbo.vt_clientes_movil_vinculo(PaCodigo);
                    CREATE INDEX IX_vt_clientes_movil_vinculo_IdAcceso ON dbo.vt_clientes_movil_vinculo(IdAcceso, Estado);
                    EXEC sys.sp_executesql N'INSERT dbo.vt_clientes_movil_vinculo (IdAcceso,PaCodigo,IdEmpresa,Estado,FechaCreacion,FechaRespuesta)
                        SELECT a.IdAcceso,a.PaCodigo,c.idEmpresa,''A'',a.FechaCreacion,a.FechaCreacion
                        FROM dbo.vt_clientes_acceso_movil a JOIN dbo.vt_clientes c ON c.pa_codigo=a.PaCodigo
                        WHERE c.idEmpresa IS NOT NULL';
                END;
                IF OBJECT_ID('dbo.vt_clientes_movil_notificaciones', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_movil_notificaciones (
                        IdNotificacion INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        IdVinculo INT NOT NULL,
                        Nhcl INT NOT NULL,
                        IdReferencia INT NOT NULL,
                        ClaveEstado NVARCHAR(80) NOT NULL,
                        Titulo NVARCHAR(160) NOT NULL,
                        Mensaje NVARCHAR(400) NOT NULL,
                        Leida BIT NOT NULL CONSTRAINT DF_vt_clientes_movil_notif_Leida DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_movil_notif_Fecha DEFAULT (GETDATE())
                    );
                    CREATE UNIQUE INDEX UQ_vt_clientes_movil_notificaciones_Estado
                        ON dbo.vt_clientes_movil_notificaciones (IdVinculo, Nhcl, ClaveEstado);
                END;
                """;
            await db.ExecuteAsync(sql);
            _schemaListo = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }

    public static bool EsCorreoValido(string? correo)
    {
        if (string.IsNullOrWhiteSpace(correo)) return false;
        string limpio = correo.Trim();
        if (limpio.Length > 180) return false;
        try
        {
            var addr = new MailAddress(limpio);
            return string.Equals(addr.Address, limpio, StringComparison.OrdinalIgnoreCase) && limpio.Contains('.');
        }
        catch
        {
            return false;
        }
    }

    
    public async Task<ResultadoInvitacionMovil> InvitarPropietarioAsync(
        int paCodigo,
        string nombreCliente,
        string correo,
        CancellationToken cancellationToken = default, bool gestionGlobal = false)
    {
        string correoNormalizado = (correo ?? string.Empty).Trim().ToLowerInvariant();
        string mensajeFallo = $"No se pudo enviar la invitación a {correoNormalizado}. Vuelve a guardar el propietario para reintentar.";
        RegistroVinculo? registro = null;
        try
        {
            if (!EsCorreoValido(correoNormalizado))
                return new ResultadoInvitacionMovil(false, "El correo electrónico no tiene un formato válido.");

            var alcance = await AlcanceGestionAsync(gestionGlobal);
            await EnsureSchemaAsync();

            string claveTemporal = GenerarClaveTemporal();
            registro = await db.QueryFirstOrDefaultAsync<RegistroVinculo>(
                RegistrarVinculoSql,
                new
                {
                    PaCodigo = paCodigo,
                    Empresa = alcance,
                    Correo = correoNormalizado,
                    ClaveHash = Hasher.HashPassword(correoNormalizado, claveTemporal)
                });

            if (registro is null)
                return new ResultadoInvitacionMovil(false, mensajeFallo);
            if (registro.IdVinculo == 0)
                return new ResultadoInvitacionMovil(false, string.Empty);

            string nombreMostrar = string.IsNullOrWhiteSpace(nombreCliente) ? "Tutor" : nombreCliente.Trim();
            string clinica = string.IsNullOrWhiteSpace(registro.Clinica) ? "Tu clínica veterinaria" : registro.Clinica.Trim();
            if (registro.CuentaNueva)
                await emailService.EnviarAsync(correoNormalizado, "Tus credenciales de acceso a e-ForPets",
                    ConstruirCorreoCredenciales(nombreMostrar, clinica, correoNormalizado, claveTemporal), cancellationToken);
            else
                await emailService.EnviarAsync(correoNormalizado, $"{clinica} te invita a conectarte en e-ForPets",
                    ConstruirCorreoInvitacion(nombreMostrar, clinica), cancellationToken);

            return new ResultadoInvitacionMovil(true, $"Invitación enviada a {correoNormalizado}.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo invitar a e-ForPets al propietario {PaCodigo}.", paCodigo);
            if (registro is { IdVinculo: > 0 })
                await DeshacerVinculoAsync(registro);
            return new ResultadoInvitacionMovil(false, mensajeFallo);
        }
    }

    // Sin correo entregado no debe quedar el vínculo: así, al volver a guardar, se reintenta.
    private async Task DeshacerVinculoAsync(RegistroVinculo registro)
    {
        try
        {
            await db.ExecuteAsync(
                """
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DELETE FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo;
                IF @CuentaNueva = 1
                    DELETE a FROM dbo.vt_clientes_acceso_movil a
                    WHERE a.IdAcceso = @IdAcceso AND a.FechaUltimoIngreso IS NULL
                      AND NOT EXISTS (SELECT 1 FROM dbo.vt_clientes_movil_vinculo v WHERE v.IdAcceso = a.IdAcceso);
                COMMIT TRANSACTION;
                """,
                new { registro.IdVinculo, registro.IdAcceso, registro.CuentaNueva });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo deshacer el vínculo móvil {IdVinculo}.", registro.IdVinculo);
        }
    }
    private const string RegistrarVinculoSql = """
        SET NOCOUNT ON;
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;

        DECLARE @IdAcceso int, @IdVinculo int = 0, @CuentaNueva bit = 0, @CorreoActual nvarchar(180);
        DECLARE @IdEmpresa int = (SELECT idEmpresa FROM dbo.vt_clientes WHERE pa_codigo = @PaCodigo
            AND pa_estado = 'A' AND LOWER(LTRIM(RTRIM(pa_email))) = @Correo AND (@Empresa IS NULL OR idEmpresa = @Empresa));
        IF @IdEmpresa IS NULL
        BEGIN
            ROLLBACK TRANSACTION;
            RETURN;
        END;

        SELECT @IdAcceso = a.IdAcceso, @CorreoActual = a.Correo
        FROM dbo.vt_clientes_movil_vinculo v WITH (UPDLOCK, HOLDLOCK)
        JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso = v.IdAcceso
        WHERE v.PaCodigo = @PaCodigo;

        IF @CorreoActual IS NULL OR @CorreoActual <> @Correo
        BEGIN
            IF @CorreoActual IS NOT NULL
            BEGIN
                DELETE FROM dbo.vt_clientes_movil_vinculo WHERE PaCodigo = @PaCodigo;
                DELETE a FROM dbo.vt_clientes_acceso_movil a
                WHERE a.IdAcceso = @IdAcceso AND a.FechaUltimoIngreso IS NULL
                  AND NOT EXISTS (SELECT 1 FROM dbo.vt_clientes_movil_vinculo v WHERE v.IdAcceso = a.IdAcceso);
                SET @IdAcceso = NULL;
            END;

            SELECT @IdAcceso = IdAcceso
            FROM dbo.vt_clientes_acceso_movil WITH (UPDLOCK, HOLDLOCK)
            WHERE Correo = @Correo;

            IF @IdAcceso IS NULL
            BEGIN
                INSERT INTO dbo.vt_clientes_acceso_movil (PaCodigo, IdEmpresa, Correo, ClaveHash)
                VALUES (@PaCodigo, @IdEmpresa, @Correo, @ClaveHash);
                SELECT @IdAcceso = CAST(SCOPE_IDENTITY() AS int), @CuentaNueva = 1;
            END;

            INSERT INTO dbo.vt_clientes_movil_vinculo (IdAcceso, PaCodigo, IdEmpresa, Estado, FechaRespuesta)
            VALUES (@IdAcceso, @PaCodigo, @IdEmpresa,
                    CASE WHEN @CuentaNueva = 1 THEN 'A' ELSE 'P' END,
                    CASE WHEN @CuentaNueva = 1 THEN GETDATE() END);
            SET @IdVinculo = CAST(SCOPE_IDENTITY() AS int);
        END;

        COMMIT TRANSACTION;

        SELECT @IdVinculo AS IdVinculo, @IdAcceso AS IdAcceso, @CuentaNueva AS CuentaNueva,
               (SELECT nombre FROM dbo.EMPRESA WHERE idEmpresa = @IdEmpresa) AS Clinica;
        """;

    public async Task<ResultadoLoginMovil> LoginMovilAsync(string correo, string password)
    {
        await EnsureSchemaAsync();

        string correoNormalizado = (correo ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(correoNormalizado) || string.IsNullOrWhiteSpace(password))
            return new ResultadoLoginMovil(false, "Ingresa tu correo electrónico y contraseña.", null, false, null);

        var resultadoVet = await IntentarLoginVeterinarioAsync(correoNormalizado, password);
        if (resultadoVet is not null)
            return resultadoVet;

        var cuenta = await db.QueryFirstOrDefaultAsync<CuentaMovilConCliente>(
            """
            SELECT TOP 1
                m.IdAcceso,
                ISNULL(c.pa_codigo, 0) AS PaCodigo,
                m.IdEmpresa,
                m.Correo,
                m.ClaveHash,
                m.DebeCambiarClave,
                m.Activo,
                RTRIM(ISNULL(c.pa_nombres, '')) AS Nombres,
                RTRIM(ISNULL(c.pa_apellidos, '')) AS Apellidos,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Cedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS Movil
            FROM dbo.vt_clientes_acceso_movil m
            OUTER APPLY (
                SELECT TOP 1 f.pa_codigo, f.pa_nombres, f.pa_apellidos, f.pa_cedula, f.pa_movil
                FROM dbo.vt_clientes_movil_vinculo v
                JOIN dbo.vt_clientes f ON f.pa_codigo = v.PaCodigo AND f.idEmpresa=v.IdEmpresa AND f.pa_estado='A'
                    AND LOWER(LTRIM(RTRIM(f.pa_email)))=LOWER(RTRIM(m.Correo))
                WHERE v.IdAcceso = m.IdAcceso AND v.Estado = 'A'
                ORDER BY v.IdVinculo
            ) c
            WHERE LOWER(RTRIM(m.Correo)) = @Correo;
            """,
            new { Correo = correoNormalizado });

        if (cuenta is null || !cuenta.Activo)
            return new ResultadoLoginMovil(false, "Correo o contraseña incorrectos.", null, false, null);

        var verificacion = Hasher.VerifyHashedPassword(cuenta.Correo, cuenta.ClaveHash, password);
        if (verificacion == PasswordVerificationResult.Failed)
            return new ResultadoLoginMovil(false, "Correo o contraseña incorrectos.", null, false, null);

        await db.ExecuteAsync(
            "UPDATE dbo.vt_clientes_acceso_movil SET FechaUltimoIngreso = GETDATE() WHERE IdAcceso = @IdAcceso;",
            new { cuenta.IdAcceso });

        string token = CrearToken(cuenta.IdAcceso, cuenta.PaCodigo, cuenta.Correo);
        string nombreCompleto = $"{cuenta.Nombres} {cuenta.Apellidos}".Trim();
        var perfil = new ClienteMovilDto(
            cuenta.PaCodigo,
            string.IsNullOrWhiteSpace(nombreCompleto) ? cuenta.Correo : nombreCompleto,
            cuenta.Correo,
            cuenta.Cedula,
            cuenta.Movil);

        return new ResultadoLoginMovil(
            true,
            cuenta.DebeCambiarClave ? "Debes cambiar tu clave temporal para continuar." : "Inicio de sesión exitoso.",
            token,
            cuenta.DebeCambiarClave,
            perfil,
            TipoUsuario: "cliente");
    }

    private async Task<ResultadoLoginMovil?> IntentarLoginVeterinarioAsync(string correoNormalizado, string password)
    {
        bool tieneLoginSolo = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN COL_LENGTH(N'dbo.vt_usuarios', N'user_login_solo') IS NOT NULL THEN 1 ELSE 0 END") == 1;

        string filtroLoginSolo = tieneLoginSolo ? "AND ISNULL(u.user_login_solo, 0) = 0" : string.Empty;
        string sql = $"""
            SELECT
                u.user_numero AS IdUsuario,
                RTRIM(ISNULL(u.user_login, '')) AS Login,
                RTRIM(ISNULL(u.user_nombre, '')) AS Nombre,
                RTRIM(ISNULL(u.user_iniciales, '')) AS Iniciales,
                RTRIM(ISNULL(u.user_email, '')) AS Correo,
                ISNULL(u.user_tipouser_numero, 0) AS TipoUsuarioNumero,
                RTRIM(ISNULL(r.tipuser_descripcion, 'Veterinario')) AS RolNombre,
                ISNULL(u.user_esp_numero, 0) AS IdEspecialidad,
                RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad,
                RTRIM(ISNULL(u.user_clave, '')) AS ClaveLegacy,
                NULLIF(RTRIM(u.user_clave_segura), '') AS ClaveSegura
            FROM dbo.vt_usuarios u
            LEFT JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
            LEFT JOIN dbo.vt_especialidades e ON e.es_id = u.user_esp_numero
            WHERE u.user_estado = 'A'
              AND u.user_tipouser_numero = 2
              AND (
                  LOWER(LTRIM(RTRIM(ISNULL(u.user_login, '')))) = @Correo
                  OR (LOWER(LTRIM(RTRIM(ISNULL(u.user_email, '')))) = @Correo {filtroLoginSolo})
              )
              ORDER BY CASE WHEN LOWER(LTRIM(RTRIM(ISNULL(u.user_login, '')))) = @Correo THEN 0 ELSE 1 END, u.user_numero;
            """;

        string claveSha1 = db.HashPasswordSha1(password);
        var candidatos = await db.QueryAsync<CuentaVeterinarioRegistro>(sql, new { Correo = correoNormalizado });
        var vet = candidatos.FirstOrDefault(c =>
            !string.IsNullOrEmpty(c.ClaveSegura)
                ? SuperadministracionService.VerificarClave(c.Login, c.ClaveSegura, password)
                : !string.IsNullOrEmpty(c.ClaveLegacy) && string.Equals(c.ClaveLegacy, claveSha1, StringComparison.OrdinalIgnoreCase));

        if (vet is null)
            return null;

        var sucursales = await ConsultarSucursalesVeterinarioAsync(vet.IdUsuario);
        if (sucursales.Count == 0)
        {
            return new ResultadoLoginMovil(
                false,
                "Tu cuenta veterinaria no tiene sucursales activas asignadas.",
                null,
                false,
                null);
        }

        string iniciales = string.IsNullOrWhiteSpace(vet.Iniciales) ? "VT" : vet.Iniciales;
        string correoSalida = string.IsNullOrWhiteSpace(vet.Correo) ? correoNormalizado : vet.Correo.Trim().ToLowerInvariant();
        string token = CrearTokenVeterinario(vet.IdUsuario, vet.TipoUsuarioNumero, correoSalida);
        var dto = new VeterinarioMovilDto(
            vet.IdUsuario,
            string.IsNullOrWhiteSpace(vet.Nombre) ? vet.Login : vet.Nombre,
            iniciales,
            correoSalida,
            vet.Login,
            vet.TipoUsuarioNumero,
            string.IsNullOrWhiteSpace(vet.RolNombre) ? "Veterinario" : vet.RolNombre,
            vet.IdEspecialidad,
            vet.Especialidad);

        try
        {
            await db.RegistrarBitacoraAsync(
                $"Ingresa desde app móvil (veterinario): {dto.Nombre}",
                vet.IdUsuario,
                idLocalidad: sucursales[0].IdLocalidad);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo registrar en bitácora el acceso móvil del veterinario {IdUsuario}.", vet.IdUsuario);
        }

        return new ResultadoLoginMovil(
            true,
            "Inicio de sesión exitoso.",
            token,
            false,
            null,
            TipoUsuario: "veterinario",
            Veterinario: dto,
            Sucursales: sucursales);
    }

    private async Task<List<SucursalVeterinarioMovilDto>> ConsultarSucursalesVeterinarioAsync(int idUsuario)
    {
        const string sql = """
            SELECT
                CAST(l.loc_id AS INT) AS IdLocalidad,
                CAST(ISNULL(l.idEmpresa, 0) AS INT) AS IdEmpresa,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS NombreLocalidad,
                RTRIM(ISNULL(emp.nombre, 'Clínica veterinaria')) AS NombreEmpresa
            FROM dbo.vt_localidades l
            INNER JOIN dbo.vt_usuarios u ON u.user_numero = @IdUsuario
            LEFT JOIN dbo.EMPRESA emp ON emp.idEmpresa = l.idEmpresa
            WHERE u.user_estado = 'A'
              AND u.user_tipouser_numero = 2
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND 
            """ + AuthService.AlcanceLocalidadUsuario + " ORDER BY l.loc_id;";

        return (await db.QueryAsync<SucursalVeterinarioMovilDto>(sql, new { IdUsuario = idUsuario })).ToList();
    }

    public async Task<List<SucursalVeterinarioMovilDto>?> ObtenerSucursalesVeterinarioAsync(string token)
    {
        if (await ObtenerVeterinarioAutorizadoAsync(token) is not int idUsuario) return null;
        return await ConsultarSucursalesVeterinarioAsync(idUsuario);
    }

    public async Task<(bool Exito, string Mensaje)> CambiarClaveMovilAsync(
        string token,
        string claveActual,
        string nuevaClave)
    {
        await EnsureSchemaAsync();

        var payload = ValidarToken(token);
        if (payload is null || !string.Equals(payload.TipoUsuario ?? "cliente", "cliente", StringComparison.OrdinalIgnoreCase) || payload.IdAcceso <= 0)
            return (false, "Tu sesión ha expirado. Inicia sesión nuevamente.");

        if (string.IsNullOrWhiteSpace(claveActual) || string.IsNullOrWhiteSpace(nuevaClave))
            return (false, "Completa la clave actual y la nueva contraseña.");

        string? errorPolitica = ValidarPoliticaClave(nuevaClave);
        if (errorPolitica is not null)
            return (false, errorPolitica);

        if (string.Equals(claveActual, nuevaClave, StringComparison.Ordinal))
            return (false, "La nueva contraseña debe ser diferente a la clave temporal.");

        var cuenta = await db.QueryFirstOrDefaultAsync<AccesoMovilRegistro>(
            """
            SELECT TOP 1 IdAcceso, PaCodigo, IdEmpresa, Correo, ClaveHash, DebeCambiarClave, Activo
            FROM dbo.vt_clientes_acceso_movil
            WHERE IdAcceso = @IdAcceso AND Activo = 1;
            """,
            new { payload.IdAcceso });

        if (cuenta is null)
            return (false, "Cuenta móvil no encontrada o inactiva.");

        var verificacion = Hasher.VerifyHashedPassword(cuenta.Correo, cuenta.ClaveHash, claveActual);
        if (verificacion == PasswordVerificationResult.Failed)
            return (false, "La clave temporal o actual no es correcta.");

        string nuevoHash = Hasher.HashPassword(cuenta.Correo, nuevaClave);
        await db.ExecuteAsync(
            """
            UPDATE dbo.vt_clientes_acceso_movil
            SET ClaveHash = @NuevoHash,
                DebeCambiarClave = 0,
                FechaUltimoCambio = GETDATE()
            WHERE IdAcceso = @IdAcceso;
            """,
            new { cuenta.IdAcceso, NuevoHash = nuevoHash });

        return (true, "Contraseña actualizada correctamente.");
    }

    /// <summary>Clínicas aceptadas e invitaciones pendientes de la cuenta. Null si la sesión no es válida.</summary>
    public async Task<List<ClinicaMovilDto>?> ObtenerClinicasAsync(string token)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;

        return (await db.QueryAsync<ClinicaMovilDto>(
            """
            SELECT v.IdVinculo, RTRIM(ISNULL(e.nombre, 'Clínica veterinaria')) AS Nombre,
                   CAST(CASE WHEN v.Estado = 'A' THEN 1 ELSE 0 END AS bit) AS Aceptada
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado, 'A') = 'A'
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
            JOIN dbo.EMPRESA e ON e.idEmpresa = v.IdEmpresa AND e.estado=1
            WHERE v.IdAcceso = @IdAcceso AND v.Estado IN ('A', 'P')
            ORDER BY v.Estado DESC, e.nombre, v.IdVinculo;
            """,
            new { IdAcceso = idAcceso })).ToList();
    }

    public async Task<bool?> ResponderInvitacionAsync(string token, int idVinculo, bool aceptar)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;

        return await db.ExecuteAsync(
            $"""
            UPDATE v SET Estado = @Estado, FechaRespuesta = GETDATE()
            {TutorMovilSql}
            WHERE v.IdVinculo = @IdVinculo AND v.IdAcceso = @IdAcceso AND v.Estado = 'P';
            """,
            new { Estado = aceptar ? "A" : "R", IdVinculo = idVinculo, IdAcceso = idAcceso }) == 1;
    }


    public async Task<(bool SesionValida, FichaMovilDto? Ficha)> ObtenerFichaAsync(string token, int idVinculo)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return (false, null);

        var propietario = await db.QueryFirstOrDefaultAsync<PropietarioMovilDto>(
            """
            SELECT LTRIM(RTRIM(CONCAT(RTRIM(c.pa_nombres), ' ', RTRIM(c.pa_apellidos)))) AS Nombre,
                   RTRIM(ISNULL(c.pa_cedula, '')) AS Cedula, RTRIM(ISNULL(c.pa_movil, '')) AS Movil,
                   RTRIM(ISNULL(c.pa_email, '')) AS Correo, RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado, 'A') = 'A'
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND a.DebeCambiarClave=0 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
            JOIN dbo.EMPRESA emp ON emp.idEmpresa=v.IdEmpresa AND emp.estado=1
            WHERE v.IdVinculo = @IdVinculo AND v.IdAcceso = @IdAcceso AND v.Estado = 'A';
            """,
            new { IdVinculo = idVinculo, IdAcceso = idAcceso });
        if (propietario is null) return (true, null);

        var mascotas = (await db.QueryAsync<MascotaMovilDto>(
            """
            SELECT p.mas_nhcl AS Id, RTRIM(ISNULL(p.mas_nombre, '')) AS Nombre,
                   RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie, RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                   CASE RTRIM(ISNULL(p.mas_sexo, '')) WHEN 'H' THEN 'Hembra' WHEN 'M' THEN 'Macho' ELSE 'Indeterminado' END AS Sexo,
                   RTRIM(ISNULL(k.color, '')) AS Color, RTRIM(ISNULL(p.mas_microchip, '')) AS Microchip,
                   ISNULL(CONVERT(varchar(10), p.mas_fechanace, 23), '') AS FechaNacimiento,
                   ISNULL(CASE WHEN p.mas_folioEmpresa>0 THEN p.mas_folioEmpresa END,0) AS Folio,
                   CASE RTRIM(ISNULL(p.mas_origen, 'M')) WHEN 'T' THEN 'Fauna silvestre' ELSE 'Mascota doméstica' END AS Origen,
                   CAST(CASE WHEN RTRIM(ISNULL(p.mas_castrado, 'N')) = 'S' THEN 1 ELSE 0 END AS bit) AS Castrado,
                   RTRIM(ISNULL(p.mas_tipo_sangre, '')) AS TipoSangre,
                   CASE RTRIM(ISNULL(p.mas_colortriaje, 'green')) WHEN 'red' THEN 'Agresivo' WHEN 'yellow' THEN 'Defensivo'
                        WHEN 'nervous' THEN 'Tímido' ELSE 'Sociable' END AS Temperamento,
                   RTRIM(ISNULL(CAST(p.mas_observacion AS NVARCHAR(MAX)), '')) AS Observaciones,
                   CAST('' AS NVARCHAR(300)) AS FotoPath
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado,'A')='A'
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND a.DebeCambiarClave=0 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
            JOIN dbo.EMPRESA emp ON emp.idEmpresa=v.IdEmpresa AND emp.estado=1
            JOIN dbo.vt_pacientes p ON p.mas_idcliente = v.PaCodigo AND (p.idEmpresa = v.IdEmpresa OR (p.idEmpresa IS NULL AND v.IdEmpresa = 1000001))
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r ON r.id_raza = p.mas_raza
            LEFT JOIN dbo.vt_color k ON k.id = p.mas_color
            WHERE v.IdVinculo = @IdVinculo AND v.IdAcceso = @IdAcceso AND v.Estado = 'A'
              AND p.mas_estado = 'A' AND ISNULL(p.fallecido, 0) = 0
            ORDER BY p.mas_nombre, p.mas_nhcl;
            """,
            new { IdVinculo = idVinculo, IdAcceso = idAcceso })).ToList();

        for (int i = 0; i < mascotas.Count; i++)
        {
            var m = mascotas[i];
            if (BuscarArchivoFotoPaciente(m.Id) is not null)
            {
                string fotoToken = CrearTokenFoto(idVinculo, m.Id);
                mascotas[i] = m with
                {
                    FotoPath = $"/api/movil/clinicas/{idVinculo}/mascotas/{m.Id}/foto?t={Uri.EscapeDataString(fotoToken)}"
                };
            }
        }

        return (true, new FichaMovilDto(propietario, mascotas));
    }

    public async Task<(bool SesionValida, List<VacunaMovilDto>? Vacunas)> ObtenerVacunasMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var (sesionValida, alcance) = await AutorizarConsultaAsync(token, idVinculo, nhcl);
        if (!sesionValida) return (false, null);
        if (alcance is null) return (true, null);

        var vacunas = (await db.QueryAsync<VacunaMovilDto>($"""
            SELECT v.vacuna_id AS Id,
                COALESCE(NULLIF(RTRIM(p.NOMBRE COLLATE DATABASE_DEFAULT), ''), RTRIM(ISNULL(v.vacuna_tipo, 'Vacunación'))) AS Nombre,
                RTRIM(ISNULL(v.vacuna_tipo, 'Vacunación')) AS Tipo,
                ISNULL(CONVERT(varchar(10), v.vacuna_fecha, 23), '') AS Fecha,
                ISNULL(CONVERT(varchar(10), v.vacuna_revacunacion, 23), '') AS FechaRevacunacion,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(CAST(v.vacuna_observacion AS NVARCHAR(MAX)), '')) AS Observacion
            {VacunasConsultaSql}
            WHERE {AlcanceAplicacionPreventivaSql} AND {TipoVacunacion}
            ORDER BY v.vacuna_fecha DESC, v.vacuna_id DESC;
            """, ParametrosMovil(alcance, nhcl))).ToList();
        return (true, vacunas);
    }

    public async Task<(bool SesionValida, List<DesparasitacionMovilDto>? Desparasitaciones)> ObtenerDesparasitacionesMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        var items = (await db.QueryAsync<DesparasitacionMovilDto>(
            """
            SELECT
                v.vacuna_id AS Id,
                UPPER(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), '')) AS Nombre,
                RTRIM(ISNULL(v.vacuna_tipo, 'Desparasitación')) AS Tipo,
                CASE WHEN v.vacuna_fecha IS NULL THEN '' ELSE CONVERT(VARCHAR(10), v.vacuna_fecha, 23) END AS Fecha,
                CASE WHEN v.vacuna_revacunacion IS NULL THEN '' ELSE CONVERT(VARCHAR(10), v.vacuna_revacunacion, 23) END AS ProximaFecha,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                RTRIM(ISNULL(CAST(v.vacuna_observacion AS NVARCHAR(MAX)), '')) AS Observacion
            FROM dbo.vt_vacunas v
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON v.vacuna_idprod = p.CODIGO
            LEFT JOIN dbo.vt_usuarios u ON v.vacuna_iduser = u.user_numero
            WHERE v.vacuna_nhcl = @Nhcl
              AND ISNULL(v.vacuna_estado, 'A') = 'A'
              AND (
                  UPPER(ISNULL(CAST(v.vacuna_tipo AS NVARCHAR(100)), '')) LIKE '%DESPARASIT%'
                  OR UPPER(ISNULL(CAST(v.vacuna_tipo AS NVARCHAR(100)), '')) LIKE '%ANTIPARASIT%'
                  OR UPPER(ISNULL(CAST(v.vacuna_tipo AS NVARCHAR(100)), '')) LIKE '%EXTERNO%'
              )
            ORDER BY v.vacuna_fecha DESC, v.vacuna_id DESC;
            """,
            new { Nhcl = nhcl })).ToList();

        return (true, items);
    }

    public async Task<(bool SesionValida, CitasYRecordatoriosMovilDto? Datos)> ObtenerCitasMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        int idEmpresa = await db.ExecuteScalarAsync<int>(
            "SELECT ISNULL(IdEmpresa, 0) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND Estado = 'A';",
            new { IdVinculo = idVinculo });
        if (idEmpresa <= 0) return (true, null);

        var citas = (await db.QueryAsync<CitaMovilDto>(
            """
            SELECT
                CAST(c.ci_id AS INT) AS Id,
                CONVERT(VARCHAR(10), c.ci_fecha, 23) AS Fecha,
                ISNULL(LEFT(RTRIM(CAST(c.ci_hora AS NVARCHAR(50))), 5), '08:00') AS Hora,
                CASE WHEN ISNULL(CAST(c.ci_estado AS NVARCHAR(20)), 'A') = 'I' THEN 'X'
                     WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'CONFIRM%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'C' THEN 'C'
                     WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'ATEND%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'A' THEN 'A'
                     WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'CANCEL%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'X' THEN 'X'
                     ELSE 'N' END AS Estado,
                CASE WHEN ISNULL(CAST(c.ci_estado AS NVARCHAR(20)), 'A') = 'I' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'CANCEL%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'X' THEN 'Cancelada'
                     WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'CONFIRM%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'C' THEN 'Confirmada'
                     WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) LIKE 'ATEND%' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)), '')) = 'A' THEN 'Atendida'
                     ELSE 'Pendiente' END AS EstadoTexto,
                CASE WHEN ISNULL(c.ci_tipoConsulta, 1) = 3 THEN 'Cirugía' ELSE 'Cita veterinaria' END AS Tipo,
                RTRIM(ISNULL(CAST(c.ci_observacion AS NVARCHAR(MAX)), '')) AS Observacion,
                RTRIM(ISNULL(u.user_nombre, 'Médico por asignar')) AS Medico,
                RTRIM(ISNULL(e.es_descripcion, 'Medicina general')) AS Especialidad,
                RTRIM(ISNULL(l.loc_descripcion, '')) AS Localidad,
                ISNULL(CAST(c.ci_localidad AS INT), 0) AS IdLocalidad,
                ISNULL(CAST(c.ci_usuario AS INT), 0) AS IdMedico
            FROM dbo.vt_citas c
            LEFT JOIN dbo.vt_usuarios u ON c.ci_usuario = u.user_numero
            LEFT JOIN dbo.vt_especialidades e ON u.user_esp_numero = e.es_id
            LEFT JOIN dbo.vt_localidades l ON c.ci_localidad = l.loc_id
            WHERE c.ci_nhcl = @Nhcl
              AND (c.idEmpresa = @IdEmpresa OR l.idEmpresa = @IdEmpresa)
              AND ISNULL(CAST(c.ci_estado AS NVARCHAR(20)), 'A') <> 'I'
            ORDER BY c.ci_fecha DESC, c.ci_id DESC;
            """,
            new { Nhcl = nhcl, IdEmpresa = idEmpresa })).ToList();

        var recordatorios = (await db.QueryAsync<RecordatorioMovilDto>(
            """
            SELECT
                v.vacuna_id AS Id,
                CONVERT(VARCHAR(10), v.vacuna_revacunacion, 23) AS Fecha,
                UPPER(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, 'Control preventivo')), CHAR(13), ''), CHAR(10), '')) AS Titulo,
                RTRIM(ISNULL(v.vacuna_tipo, 'Preventivo')) AS Tipo,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                RTRIM(ISNULL(CAST(v.vacuna_observacion AS NVARCHAR(MAX)), '')) AS Observacion
            FROM dbo.vt_vacunas v
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON v.vacuna_idprod = p.CODIGO
            LEFT JOIN dbo.vt_usuarios u ON v.vacuna_iduser = u.user_numero
            WHERE v.vacuna_nhcl = @Nhcl
              AND ISNULL(v.vacuna_estado, 'A') = 'A'
              AND v.vacuna_revacunacion IS NOT NULL
              AND v.vacuna_revacunacion >= CAST(DATEADD(day, -7, GETDATE()) AS DATE)
            ORDER BY v.vacuna_revacunacion ASC;
            """,
            new { Nhcl = nhcl })).ToList();

        return (true, new CitasYRecordatoriosMovilDto(citas, recordatorios));
    }

    public async Task<(bool SesionValida, AgendaDisponibleMovilDto? Agenda)> ObtenerAgendaDisponibleAsync(
        string token,
        int idVinculo,
        int? idLocalidad,
        int? idMedico,
        string? fecha)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return (false, null);

        int idEmpresa = await db.ExecuteScalarAsync<int>(
            """
            SELECT ISNULL(v.IdEmpresa, 0)
            FROM dbo.vt_clientes_movil_vinculo v
            WHERE v.IdVinculo = @IdVinculo AND v.IdAcceso = @IdAcceso AND v.Estado = 'A';
            """,
            new { IdVinculo = idVinculo, IdAcceso = idAcceso });
        if (idEmpresa <= 0) return (true, null);

        var localidades = (await db.QueryAsync<LocalidadMovilDto>(
            """
            SELECT CAST(loc_id AS INT) AS Id, RTRIM(ISNULL(loc_descripcion, '')) AS Nombre
            FROM dbo.vt_localidades
            WHERE idEmpresa = @IdEmpresa AND ISNULL(loc_estado, 'A') = 'A'
            ORDER BY loc_descripcion;
            """,
            new { IdEmpresa = idEmpresa })).ToList();

        int locElegida = idLocalidad is > 0 && localidades.Any(l => l.Id == idLocalidad.Value)
            ? idLocalidad.Value
            : (localidades.FirstOrDefault()?.Id ?? 0);

        var medicos = (await db.QueryAsync<MedicoAgendaMovilDto>(
            """
            SELECT DISTINCT
                CAST(u.user_numero AS INT) AS Id,
                RTRIM(ISNULL(u.user_nombre, '')) AS Nombre,
                RTRIM(ISNULL(e.es_descripcion, 'Medicina general')) AS Especialidad,
                ISNULL(CAST(u.user_esp_numero AS INT), 0) AS IdEspecialidad
            FROM dbo.vt_usuarios u
            LEFT JOIN dbo.vt_especialidades e ON u.user_esp_numero = e.es_id
            WHERE u.user_estado = 'A'
              AND u.idEmpresa = @IdEmpresa
              AND (
                  EXISTS (
                      SELECT 1 FROM dbo.vt_horariosMedicos h
                      WHERE h.hr_iduser = u.user_numero
                        AND (@IdLocalidad <= 0 OR h.hr_localidad = @IdLocalidad)
                  )
                  OR (
                      (u.user_tipouser_numero = 2 OR UPPER(LTRIM(RTRIM(ISNULL(u.user_tipomedico, '')))) IN ('P', 'L', 'E'))
                      AND (
                          @IdLocalidad <= 0
                          OR EXISTS (
                              SELECT 1 FROM dbo.vt_usuarioLocalidades ul
                              WHERE ul.ul_idUsuario = u.user_numero
                                AND ul.ul_idLocalidad = @IdLocalidad
                                AND ISNULL(ul.ul_estado, 'A') = 'A'
                          )
                      )
                  )
              )
            ORDER BY Nombre;
            """,
            new { IdEmpresa = idEmpresa, IdLocalidad = locElegida })).ToList();

        List<string> slots = [];
        if (idMedico is > 0 && locElegida > 0 && DateTime.TryParseExact(
                fecha?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var fechaCita))
        {
            slots = await CalcularSlotsDisponiblesMedicoAsync(idMedico.Value, locElegida, fechaCita.Date);
        }

        return (true, new AgendaDisponibleMovilDto(localidades, medicos, slots));
    }

    public async Task<(bool SesionValida, bool Exito, string Mensaje, int IdCita)> AgendarCitaMovilAsync(
        string token,
        int idVinculo,
        int nhcl,
        AgendarCitaMovilRequest req)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, false, "Tu sesión ha expirado.", 0);
        if (permitido == false) return (true, false, "No tienes acceso a esta mascota.", 0);

        if (req.IdMedico <= 0 || req.IdLocalidad <= 0)
            return (true, false, "Selecciona una sucursal y un médico.", 0);

        if (!DateTime.TryParseExact(req.Fecha?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var fechaCita))
            return (true, false, "La fecha debe tener formato AAAA-MM-DD.", 0);

        if (!TimeSpan.TryParse(req.Hora?.Trim(), out var horaTs))
            return (true, false, "Selecciona un horario válido.", 0);

        string horaNorm = $"{horaTs.Hours:D2}:{horaTs.Minutes:D2}";
        var ahoraClinica = DateTime.UtcNow.AddHours(-5);
        if (fechaCita.Date.Add(horaTs) < ahoraClinica.AddMinutes(-5))
            return (true, false, "No puedes agendar una cita en un horario que ya pasó.", 0);

        string observacion = (req.Observacion ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(observacion))
            return (true, false, "Escribe el motivo u observación de la cita.", 0);

        int idEmpresa = await db.ExecuteScalarAsync<int>(
            "SELECT ISNULL(IdEmpresa, 0) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND Estado = 'A';",
            new { IdVinculo = idVinculo });
        if (idEmpresa <= 0) return (true, false, "Hospital no válido.", 0);

        bool locValida = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_localidades WHERE loc_id = @IdLocalidad AND idEmpresa = @IdEmpresa AND ISNULL(loc_estado, 'A') = 'A';",
            new { req.IdLocalidad, IdEmpresa = idEmpresa }) > 0;
        if (!locValida) return (true, false, "La sucursal seleccionada no pertenece a este hospital.", 0);

        var slotsDisponibles = await CalcularSlotsDisponiblesMedicoAsync(req.IdMedico, req.IdLocalidad, fechaCita.Date);
        if (!slotsDisponibles.Contains(horaNorm))
            return (true, false, "Ese horario ya no está disponible para el médico seleccionado.", 0);

        var info = await db.QueryFirstOrDefaultAsync<(string NombreCliente, string Telefono, string Email, string NombreMascota, int IdEspecialidad)?>(
            """
            SELECT
                LTRIM(RTRIM(CONCAT(RTRIM(ISNULL(c.pa_nombres, '')), ' ', RTRIM(ISNULL(c.pa_apellidos, ''))))) AS NombreCliente,
                RTRIM(ISNULL(c.pa_movil, '')) AS Telefono,
                RTRIM(ISNULL(c.pa_email, '')) AS Email,
                RTRIM(ISNULL(p.mas_nombre, '')) AS NombreMascota,
                ISNULL((SELECT TOP 1 u.user_esp_numero FROM dbo.vt_usuarios u WHERE u.user_numero = @IdMedico), 0) AS IdEspecialidad
            FROM dbo.vt_pacientes p
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            WHERE p.mas_nhcl = @Nhcl;
            """,
            new { Nhcl = nhcl, req.IdMedico });
        if (info is null) return (true, false, "No se encontraron los datos del paciente.", 0);

        int idCita = await db.ExecuteScalarAsync<int>(
            $"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            INSERT INTO dbo.vt_citas (
                ci_nombre, ci_nombremas, ci_fecha, ci_hora, ci_estadocita,
                ci_telefono, ci_observacion, ci_localidad, ci_usuario,
                ci_usuarioEjecuta, ci_nhcl, ci_estado, ci_tipoConsulta, ci_modalidad, ci_email, ci_tipo, idEmpresa
            )
            VALUES (
                @NombreCliente, @NombreMascota, @Fecha, @Hora, 'N',
                @Telefono, @Observacion, @IdLocalidad, @IdMedico,
                @IdMedico, @Nhcl, 'A', 1, 'PRESENCIAL', @Email, 'M', @IdEmpresa
            );
            DECLARE @IdCita INT = CAST(SCOPE_IDENTITY() AS INT);
            COMMIT TRANSACTION;
            SELECT @IdCita;
            """,
            new
            {
                NombreCliente = info.Value.NombreCliente.Length > 100 ? info.Value.NombreCliente[..100] : info.Value.NombreCliente,
                NombreMascota = info.Value.NombreMascota.Length > 100 ? info.Value.NombreMascota[..100] : info.Value.NombreMascota,
                Fecha = fechaCita.Date,
                Hora = horaNorm,
                Telefono = info.Value.Telefono.Length > 30 ? info.Value.Telefono[..30] : info.Value.Telefono,
                Observacion = observacion.Length > 300 ? observacion[..300] : observacion,
                req.IdLocalidad,
                req.IdMedico,
                Nhcl = nhcl,
                Email = info.Value.Email.Length > 120 ? info.Value.Email[..120] : info.Value.Email,
                IdEmpresa = idEmpresa
            });

        if (idCita <= 0)
            return (true, false, "No se pudo registrar la cita.", 0);

        notificacionHub.NotificarCambio(req.IdMedico);
        return (true, true, "Cita registrada correctamente.", idCita);
    }

    public async Task<(bool SesionValida, bool Exito, string Mensaje)> ActualizarEstadoCitaMovilAsync(
        string token,
        int idVinculo,
        int nhcl,
        int idCita,
        bool confirmar)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, false, "Tu sesión ha expirado.");
        if (permitido == false) return (true, false, "No tienes acceso a esta mascota.");

        int idEmpresa = await db.ExecuteScalarAsync<int>(
            "SELECT ISNULL(IdEmpresa, 0) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND Estado = 'A';",
            new { IdVinculo = idVinculo });
        if (idEmpresa <= 0) return (true, false, "Hospital no válido.");

        var idMedico = await db.QueryFirstOrDefaultAsync<int?>(
            """
            SELECT TOP (1) ci_usuario
            FROM dbo.vt_citas
            WHERE ci_id = @IdCita AND ci_nhcl = @Nhcl AND idEmpresa = @IdEmpresa AND ISNULL(ci_estado, 'A') = 'A';
            """,
            new { IdCita = idCita, Nhcl = nhcl, IdEmpresa = idEmpresa });
        if (!idMedico.HasValue)
            return (true, false, "La cita no existe o ya no está activa.");

        if (confirmar)
        {
            await db.ExecuteAsync(
                "UPDATE dbo.vt_citas SET ci_estadocita = 'C' WHERE ci_id = @IdCita;",
                new { IdCita = idCita });
        }
        else
        {
            await db.ExecuteAsync(
                "UPDATE dbo.vt_citas SET ci_estadocita = 'X', ci_estado = 'I' WHERE ci_id = @IdCita;",
                new { IdCita = idCita });
        }

        if (idMedico.Value > 0)
            notificacionHub.NotificarCambio(idMedico.Value);

        return (true, true, confirmar ? "Asistencia confirmada." : "Cita cancelada.");
    }

    private async Task<List<string>> CalcularSlotsDisponiblesMedicoAsync(int idMedico, int idLocalidad, DateTime fecha)
    {
        var ahoraClinica = DateTime.UtcNow.AddHours(-5);
        if (fecha.Date < ahoraClinica.Date) return [];

        string diaEs = fecha.DayOfWeek switch
        {
            DayOfWeek.Monday => "LUNES",
            DayOfWeek.Tuesday => "MARTES",
            DayOfWeek.Wednesday => "MIÉRCOLES",
            DayOfWeek.Thursday => "JUEVES",
            DayOfWeek.Friday => "VIERNES",
            DayOfWeek.Saturday => "SÁBADO",
            DayOfWeek.Sunday => "DOMINGO",
            _ => ""
        };
        string diaSinTilde = diaEs.Replace("É", "E").Replace("Á", "A");

        var bloques = (await db.QueryAsync<(string Dia, string Desde, string Hasta, int Intervalo, DateTime? Inicio, DateTime? Fin)>(
            """
            SELECT RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(hr_dia2)), ''), hr_dia)) AS Dia,
                   RTRIM(hr_desde) AS Desde,
                   RTRIM(hr_hasta) AS Hasta,
                   ISNULL(hr_intervalo, 30) AS Intervalo,
                   hr_vigencia_desde AS Inicio,
                   hr_vigencia_hasta AS Fin
            FROM dbo.vt_horariosMedicos
            WHERE hr_iduser = @IdMedico AND hr_localidad = @IdLocalidad;
            """,
            new { IdMedico = idMedico, IdLocalidad = idLocalidad })).ToList();

        var todosLosBloques = new List<(TimeSpan Desde, TimeSpan Hasta, int Intervalo)>();
        if (bloques.Count == 0)
        {
            todosLosBloques.Add((new TimeSpan(8, 0, 0), new TimeSpan(17, 0, 0), 30));
        }
        else
        {
            foreach (var b in bloques)
            {
                string dNorm = (b.Dia ?? string.Empty).Trim().ToUpperInvariant().Replace("É", "E").Replace("Á", "A");
                if (dNorm != diaSinTilde) continue;
                if (b.Inicio.HasValue && fecha.Date < b.Inicio.Value.Date) continue;
                if (b.Fin.HasValue && fecha.Date > b.Fin.Value.Date) continue;
                if (TimeSpan.TryParse(b.Desde, out var tIni) && TimeSpan.TryParse(b.Hasta, out var tFin) && tFin > tIni)
                {
                    todosLosBloques.Add((tIni, tFin, b.Intervalo > 0 ? b.Intervalo : 30));
                }
            }
        }

        if (todosLosBloques.Count == 0) return [];

        var ocupadas = (await db.QueryAsync<string>(
            """
            SELECT LEFT(RTRIM(CAST(ci_hora AS NVARCHAR(50))), 5)
            FROM dbo.vt_citas
            WHERE ci_usuario = @IdMedico
              AND ci_localidad = @IdLocalidad
              AND CAST(ci_fecha AS DATE) = @Fecha
              AND ISNULL(CAST(ci_estado AS NVARCHAR(20)), 'A') = 'A'
              AND ISNULL(CAST(ci_estadocita AS NVARCHAR(50)), 'N') NOT IN ('X', 'CANCELADA');
            """,
            new { IdMedico = idMedico, IdLocalidad = idLocalidad, Fecha = fecha.Date }))
            .Select(h => TimeSpan.TryParse(h, out var ts) ? $"{ts.Hours:D2}:{ts.Minutes:D2}" : h.Trim())
            .ToHashSet();

        var bloqueos = new List<(TimeSpan Desde, TimeSpan Hasta)>();
        try
        {
            var exRows = await db.QueryAsync<(string Desde, string Hasta)>(
                """
                SELECT RTRIM(cal_desde) AS Desde, RTRIM(cal_hasta) AS Hasta
                FROM dbo.vt_calendarizacionHorariosMedicos
                WHERE cal_idmedico = @IdMedico AND cal_localidad = @IdLocalidad
                  AND CAST(cal_fecha AS DATE) = @Fecha AND ISNULL(cal_estado, 'A') = 'A';
                """,
                new { IdMedico = idMedico, IdLocalidad = idLocalidad, Fecha = fecha.Date });
            foreach (var r in exRows)
            {
                if (TimeSpan.TryParse(r.Desde, out var d) && TimeSpan.TryParse(r.Hasta, out var h))
                    bloqueos.Add((d, h));
            }
        }
        catch { }

        try
        {
            var cirRows = await db.QueryAsync<(string Inicio, string Fin)>(
                """
                SELECT RTRIM(horainicio) AS Inicio, RTRIM(horafinalizacion) AS Fin
                FROM dbo.qvt_calendario_cirugias
                WHERE ISNULL(estado, 'A') = 'A'
                  AND codmed = @IdMedico
                  AND CAST(fechacirugia AS DATE) = @Fecha;
                """,
                new { IdMedico = idMedico, Fecha = fecha.Date });
            foreach (var r in cirRows)
            {
                if (TimeSpan.TryParse(r.Inicio, out var d) && TimeSpan.TryParse(r.Fin, out var h))
                    bloqueos.Add((d, h));
            }
        }
        catch { }

        var resultado = new SortedSet<string>();
        foreach (var (desde, hasta, intervalo) in todosLosBloques)
        {
            for (var t = desde; t < hasta; t = t.Add(TimeSpan.FromMinutes(intervalo)))
            {
                if (fecha.Date == ahoraClinica.Date && fecha.Date.Add(t) <= ahoraClinica)
                    continue;

                bool bloqueado = bloqueos.Any(b => t >= b.Desde && t < b.Hasta);
                if (bloqueado) continue;

                string horaTxt = $"{t.Hours:D2}:{t.Minutes:D2}";
                if (!ocupadas.Contains(horaTxt))
                    resultado.Add(horaTxt);
            }
        }

        return [.. resultado];
    }

    public async Task<(bool SesionValida, List<MedicamentoMovilDto>? Medicamentos)> ObtenerMedicamentosMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        var items = (await db.QueryAsync<MedicamentoMovilDto>(
            """
            SELECT
                m.sec AS Id,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(CAST(m.med_otroMedicamento AS NVARCHAR(MAX)), '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    'Medicamento'
                ) AS Nombre,
                CAST(ISNULL(m.med_cantidad, 1) AS DECIMAL(18,2)) AS Cantidad,
                RTRIM(ISNULL(CAST(m.med_indicaciones AS NVARCHAR(MAX)), '')) AS Indicaciones,
                RTRIM(ISNULL(CAST(m.med_observaciones AS NVARCHAR(MAX)), '')) AS Observaciones,
                CASE WHEN m.med_fecha IS NULL THEN '' ELSE CONVERT(VARCHAR(10), m.med_fecha, 23) END AS Fecha,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico
            FROM dbo.vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            LEFT JOIN dbo.vt_ordenAtencion o ON m.med_id_orden = o.ordenAten_id
            LEFT JOIN dbo.vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
            WHERE m.med_nhcl = @Nhcl
              AND ISNULL(NULLIF(LTRIM(RTRIM(CAST(m.med_tipo AS NVARCHAR(20)))), ''), 'M') IN ('M', 'I')
            ORDER BY m.med_fecha DESC, m.sec DESC;
            """,
            new { Nhcl = nhcl })).ToList();

        return (true, items);
    }

    public async Task<(bool SesionValida, List<HistorialClinicoMovilDto>? Historial)> ObtenerHistorialClinicoMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        var items = (await db.QueryAsync<HistorialClinicoMovilDto>(
            """
            SELECT
                f.sec AS Id,
                ISNULL(f.med_orden, 0) AS IdOrden,
                CASE WHEN f.med_fecha IS NULL THEN '' ELSE CONVERT(VARCHAR(10), f.med_fecha, 23) END AS Fecha,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                RTRIM(ISNULL(e.es_descripcion, 'Consulta general')) AS Especialidad,
                RTRIM(ISNULL(CAST(f.med_motivo AS NVARCHAR(MAX)), '')) AS Motivo,
                ISNULL((
                    SELECT STUFF((
                        SELECT ', ' + RTRIM(CAST(dig_descripcion AS nvarchar(max)))
                        FROM dbo.vt_diagnosticos
                        WHERE dig_id_orden = f.med_orden
                        FOR XML PATH ('')
                    ), 1, 2, '')
                ), '') AS Diagnosticos,
                RTRIM(ISNULL(CAST(f.peso AS NVARCHAR(30)), '')) AS Peso,
                RTRIM(ISNULL(CAST(f.temperatura AS NVARCHAR(30)), '')) AS Temperatura
            FROM dbo.vt_fichamedica f
            LEFT JOIN dbo.vt_usuarios u ON f.med_iduser = u.user_numero
            LEFT JOIN dbo.vt_especialidades e ON f.med_especialidad = e.es_id
            WHERE f.med_nhcl = @Nhcl
            ORDER BY f.med_fecha DESC, f.sec DESC;
            """,
            new { Nhcl = nhcl })).ToList();

        return (true, items);
    }

    public async Task<(bool SesionValida, CirugiaSeguimientoMovilDto? Cirugia)> ObtenerCirugiaActivaMascotaAsync(
        string token,
        int idVinculo,
        int nhcl)
    {
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        await EnsureSchemaAsync();

        int idEmpresa = await db.ExecuteScalarAsync<int>(
            "SELECT ISNULL(IdEmpresa, 0) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND Estado = 'A';",
            new { IdVinculo = idVinculo });
        if (idEmpresa <= 0) return (true, null);

        var row = await ConsultarCirugiaActivaAsync(nhcl, idEmpresa);
        if (row is null)
        {
            await RegistrarFinalizacionCirugiaSiAplicaAsync(idVinculo, nhcl, idEmpresa);
            return (true, null);
        }

        string estadoClave;
        string estadoEtiqueta;
        if (string.Equals(row.EtapaOrden, "Recuperacion", StringComparison.OrdinalIgnoreCase)
            || row.FechaEnRecuperacion.HasValue)
        {
            estadoClave = "EN_RECUPERACION";
            estadoEtiqueta = "En recuperación";
        }
        else if (row.FechaEnCirugia.HasValue)
        {
            estadoClave = "EN_CIRUGIA";
            estadoEtiqueta = "En cirugía";
        }
        else if (row.FechaPreCirugia.HasValue)
        {
            estadoClave = "PRE_CIRUGIA";
            estadoEtiqueta = "Pre cirugía";
        }
        else
        {
            estadoClave = "PARA_CIRUGIA";
            estadoEtiqueta = "Para cirugía";
        }

        var fechaPara = row.FechaParaCirugia ?? row.FechaCirugia;
        var fechaPre = row.FechaPreCirugia;
        var fechaEn = row.FechaEnCirugia;
        var fechaRec = row.FechaEnRecuperacion;

        var etapas = new List<EtapaCirugiaMovilDto>
        {
            new(
                "PARA_CIRUGIA",
                "Para cirugía",
                "Preparación y confirmación de la cirugía.",
                estadoClave == "PARA_CIRUGIA" ? "en_proceso" : "completado",
                FormatearFechaHoraCorta(fechaPara)),
            new(
                "PRE_CIRUGIA",
                "Pre cirugía",
                "Evaluación preoperatoria y alistamiento.",
                estadoClave == "PRE_CIRUGIA"
                    ? "en_proceso"
                    : (estadoClave is "EN_CIRUGIA" or "EN_RECUPERACION" ? "completado" : "pendiente"),
                estadoClave is "EN_CIRUGIA" or "EN_RECUPERACION" ? FormatearFechaHoraCorta(fechaPre ?? fechaPara) : FormatearFechaHoraCorta(fechaPre)),
            new(
                "EN_CIRUGIA",
                "En cirugía",
                "Procedimiento en curso.",
                estadoClave == "EN_CIRUGIA"
                    ? "en_proceso"
                    : (estadoClave == "EN_RECUPERACION" ? "completado" : "pendiente"),
                estadoClave == "EN_RECUPERACION" ? FormatearFechaHoraCorta(fechaEn ?? fechaPre ?? fechaPara) : FormatearFechaHoraCorta(fechaEn)),
            new(
                "EN_RECUPERACION",
                "En recuperación",
                "Cuidados postoperatorios y observación.",
                estadoClave == "EN_RECUPERACION" ? "en_proceso" : "pendiente",
                FormatearFechaHoraCorta(fechaRec))
        };

        int idRef = row.IdCirugia > 0 ? row.IdCirugia : row.IdOrden;
        string nombreMascota = string.IsNullOrWhiteSpace(row.NombreMascota) ? "Tu mascota" : row.NombreMascota.Trim();
        string procedimiento = string.IsNullOrWhiteSpace(row.Procedimiento) ? "Procedimiento quirúrgico" : row.Procedimiento.Trim();
        string medico = string.IsNullOrWhiteSpace(row.Medico) ? "Por asignar" : row.Medico.Trim();
        string tiempoEstimado = FormatearTiempoEstimado(row.HoraInicio, row.HoraFin, row.DuracionMinutos);
        string fechaCirugiaTexto = FormatearFechaCorta(row.FechaCirugia ?? fechaPara ?? DateTime.Today);

        await RegistrarNotificacionCirugiaAsync(
            idVinculo,
            nhcl,
            idRef,
            $"CIR_{idRef}_{estadoClave}",
            $"Cirugía · {estadoEtiqueta}",
            $"{nombreMascota} ({procedimiento}) se encuentra en estado: {estadoEtiqueta}.");

        var dto = new CirugiaSeguimientoMovilDto(
            row.IdCirugia,
            row.IdOrden,
            estadoClave,
            estadoEtiqueta,
            fechaCirugiaTexto,
            procedimiento,
            medico,
            tiempoEstimado,
            row.Observaciones.Trim(),
            etapas);

        return (true, dto);
    }

    public async Task<(bool SesionValida, List<NotificacionMovilDto>? Notificaciones)> ObtenerNotificacionesAsync(
        string token,
        int idVinculo)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return (false, null);
        await EnsureSchemaAsync();

        bool vinculoValido = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND IdAcceso = @IdAcceso AND Estado = 'A';",
            new { IdVinculo = idVinculo, IdAcceso = idAcceso }) > 0;
        if (!vinculoValido) return (true, null);

        var items = (await db.QueryAsync<NotificacionMovilDto>(
            """
            SELECT TOP (40)
                n.IdNotificacion AS Id,
                n.Nhcl,
                n.IdReferencia,
                n.ClaveEstado,
                n.Titulo,
                n.Mensaje,
                n.Leida,
                CONVERT(VARCHAR(16), n.FechaCreacion, 120) AS FechaTexto
            FROM dbo.vt_clientes_movil_notificaciones n
            WHERE n.IdVinculo = @IdVinculo
            ORDER BY n.FechaCreacion DESC, n.IdNotificacion DESC;
            """,
            new { IdVinculo = idVinculo })).ToList();

        return (true, items);
    }

    public async Task<bool?> MarcarNotificacionLeidaAsync(string token, int idVinculo, int idNotificacion)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;
        await EnsureSchemaAsync();

        bool vinculoValido = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND IdAcceso = @IdAcceso AND Estado = 'A';",
            new { IdVinculo = idVinculo, IdAcceso = idAcceso }) > 0;
        if (!vinculoValido) return false;

        await db.ExecuteAsync(
            "UPDATE dbo.vt_clientes_movil_notificaciones SET Leida = 1 WHERE IdNotificacion = @IdNotificacion AND IdVinculo = @IdVinculo;",
            new { IdNotificacion = idNotificacion, IdVinculo = idVinculo });
        return true;
    }

    public async Task<bool?> MarcarTodasNotificacionesLeidasAsync(string token, int idVinculo)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;
        await EnsureSchemaAsync();

        bool vinculoValido = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_clientes_movil_vinculo WHERE IdVinculo = @IdVinculo AND IdAcceso = @IdAcceso AND Estado = 'A';",
            new { IdVinculo = idVinculo, IdAcceso = idAcceso }) > 0;
        if (!vinculoValido) return false;

        await db.ExecuteAsync(
            "UPDATE dbo.vt_clientes_movil_notificaciones SET Leida = 1 WHERE IdVinculo = @IdVinculo AND Leida = 0;",
            new { IdVinculo = idVinculo });
        return true;
    }

    private async Task<CirugiaActivaRow?> ConsultarCirugiaActivaAsync(int nhcl, int idEmpresa)
    {
        bool tieneCalendario = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tienePreanestesia = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_preanestesia', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneCheckPre = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_checkpreoperatorio', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneVerif = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_verificacion', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneProtocolo = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_Protocolo', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneMonAnest = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_monitorizacion_anestesia', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneRegAnest = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_RegistroAnestesia', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneHosp = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneAlta = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_formulario_alta', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneObsRec = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.qvt_observaciones_recuperacion', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        bool tieneOrdenesCir = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.vt_cirugia_ordenes', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;

        string exprFechaPre = BuildCoalesce(
            tieneHosp ? "(SELECT TOP 1 i.fechaIngreso FROM dbo.hvt_ingresoHospitalizacion i WHERE i.idOrden = o.ordenAten_id AND ISNULL(i.estado, 'A') = 'A' ORDER BY i.id ASC)" : null,
            tienePreanestesia ? "(SELECT TOP 1 pr.fechaingreso FROM dbo.qvt_preanestesia pr WHERE pr.orden = o.ordenAten_id ORDER BY pr.idPreAnestesico DESC)" : null,
            tieneCheckPre ? "(SELECT TOP 1 cp.fechar FROM dbo.qvt_checkpreoperatorio cp WHERE cp.fichamedr = o.ordenAten_id ORDER BY cp.id DESC)" : null,
            tieneVerif ? "(SELECT TOP 1 v.fechar FROM dbo.qvt_verificacion v WHERE v.fichamedr = o.ordenAten_id ORDER BY v.id DESC)" : null
        );

        string exprFechaEnCir = BuildCoalesce(
            tieneProtocolo ? "(SELECT TOP 1 TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaInicio)), '')) AS datetime) FROM dbo.qvt_Protocolo qp WHERE qp.idOrden = o.ordenAten_id AND NULLIF(LTRIM(RTRIM(ISNULL(qp.horaInicio, ''))), '') IS NOT NULL ORDER BY qp.id DESC)" : null,
            tieneMonAnest ? "(SELECT TOP 1 m.fecha_actualizacion FROM dbo.qvt_monitorizacion_anestesia m WHERE m.id_orden = o.ordenAten_id ORDER BY m.id DESC)" : null,
            tieneRegAnest ? "(SELECT TOP 1 COALESCE(ra.fechaRegistro, ra.fecha) FROM dbo.qvt_RegistroAnestesia ra WHERE ra.idOrden = o.ordenAten_id ORDER BY ra.idRegistro DESC)" : null
        );

        string exprFechaRec = BuildCoalesce(
            "o.ordenAten_fechaInicioRecuperacion",
            tieneProtocolo ? "(SELECT TOP 1 TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaFin)), '')) AS datetime) FROM dbo.qvt_Protocolo qp WHERE qp.idOrden = o.ordenAten_id AND NULLIF(LTRIM(RTRIM(ISNULL(qp.horaFin, ''))), '') IS NOT NULL ORDER BY qp.id DESC)" : null
        );

        string exprDuracion = tieneProtocolo
            ? "(SELECT TOP 1 ISNULL(qp.duracionMinutos, 0) FROM dbo.qvt_Protocolo qp WHERE qp.idOrden = o.ordenAten_id ORDER BY qp.id DESC)"
            : "0";

        string exprObs = BuildCoalesce(
            tieneObsRec ? "(SELECT TOP 1 RTRIM(ISNULL(CAST(ob.observacion AS NVARCHAR(MAX)), '')) FROM dbo.qvt_observaciones_recuperacion ob WHERE ob.idOrden = o.ordenAten_id AND ISNULL(ob.estado, 'A') = 'A' AND NULLIF(LTRIM(RTRIM(CAST(ob.observacion AS NVARCHAR(MAX)))), '') IS NOT NULL ORDER BY ob.id DESC)" : null,
            tieneOrdenesCir ? "(SELECT TOP 1 RTRIM(ISNULL(CAST(co.cirO_observaciones AS NVARCHAR(MAX)), '')) FROM dbo.vt_cirugia_ordenes co WHERE co.cirO_id_orden = o.ordenAten_id AND ISNULL(co.cirO_estado, '') <> 'ANULADA' AND NULLIF(LTRIM(RTRIM(CAST(co.cirO_observaciones AS NVARCHAR(MAX)))), '') IS NOT NULL ORDER BY co.sec DESC)" : null,
            "''"
        );

        string filtroNoAlta = tieneAlta
            ? "AND NOT EXISTS (SELECT 1 FROM dbo.qvt_formulario_alta fa WHERE fa.idOrden = o.ordenAten_id)"
            : string.Empty;

        if (tieneCalendario)
        {
            string sqlCal = $"""
                SELECT TOP (1)
                    c.sec AS IdCirugia,
                    ISNULL(c.id_orden, 0) AS IdOrden,
                    RTRIM(ISNULL(p.mas_nombre, c.nompaciente)) AS NombreMascota,
                    RTRIM(ISNULL(c.nomprocedimiento, '')) AS Procedimiento,
                    RTRIM(ISNULL(NULLIF(c.nommedico, ''), ISNULL(u.user_nombre, ''))) AS Medico,
                    c.fechacirugia AS FechaCirugia,
                    RTRIM(ISNULL(c.horainicio, '')) AS HoraInicio,
                    RTRIM(ISNULL(c.horafinalizacion, '')) AS HoraFin,
                    ISNULL({exprDuracion}, 0) AS DuracionMinutos,
                    RTRIM(ISNULL(o.ordenAten_etapa, '')) AS EtapaOrden,
                    COALESCE(
                        TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                        o.ordenAten_fecha,
                        TRY_CAST(CONCAT(CONVERT(varchar(10), c.fechacirugia, 23), ' ', NULLIF(LTRIM(RTRIM(c.horainicio)), '')) AS datetime),
                        c.fechacirugia
                    ) AS FechaParaCirugia,
                    CASE WHEN ISNULL(c.id_orden, 0) > 0 THEN {exprFechaPre} ELSE NULL END AS FechaPreCirugia,
                    CASE WHEN ISNULL(c.id_orden, 0) > 0 THEN {exprFechaEnCir} ELSE NULL END AS FechaEnCirugia,
                    CASE WHEN ISNULL(c.id_orden, 0) > 0 THEN {exprFechaRec} ELSE NULL END AS FechaEnRecuperacion,
                    CASE WHEN ISNULL(c.id_orden, 0) > 0 THEN ISNULL({exprObs}, '') ELSE '' END AS Observaciones
                FROM dbo.qvt_calendario_cirugias c
                INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = c.nhcl
                LEFT JOIN dbo.vt_localidades loc ON loc.loc_id = c.localidad
                LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = c.id_orden
                LEFT JOIN dbo.vt_usuarios u ON u.user_numero = COALESCE(NULLIF(c.codmed, 0), o.ordenAten_idMedico)
                WHERE c.nhcl = @Nhcl
                  AND ISNULL(c.estado, 'A') = 'A'
                  AND (loc.idEmpresa = @IdEmpresa OR o.idEmpresa = @IdEmpresa OR (loc.idEmpresa IS NULL AND p.idEmpresa = @IdEmpresa))
                  AND (
                      (ISNULL(c.id_orden, 0) = 0 AND CAST(c.fechacirugia AS DATE) >= DATEADD(day, -7, CAST(GETDATE() AS DATE)))
                      OR (
                          ISNULL(c.id_orden, 0) > 0
                          AND ISNULL(o.ordenAten_estado, 'A') NOT IN ('I', 'T')
                          AND ISNULL(o.cierrehospi, 'N') <> 'S'
                          AND o.ordenAten_fechaFinRecuperacion IS NULL
                          {filtroNoAlta}
                      )
                  )
                ORDER BY c.fechacirugia DESC, c.sec DESC;
                """;

            var calRow = await db.QueryFirstOrDefaultAsync<CirugiaActivaRow>(sqlCal, new { Nhcl = nhcl, IdEmpresa = idEmpresa });
            if (calRow is not null) return calRow;
        }

        string condReqCirHosp = tieneHosp
            ? "OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ing WHERE ing.idOrden = o.ordenAten_id AND ISNULL(ing.estado, 'A') = 'A' AND ISNULL(ing.reqCirugiaOverride, 0) = 1)"
            : string.Empty;

        string exprProcOrden = tieneOrdenesCir
            ? "COALESCE((SELECT TOP 1 NULLIF(RTRIM(co.cirO_descripcion), '') FROM dbo.vt_cirugia_ordenes co WHERE co.cirO_id_orden = o.ordenAten_id AND ISNULL(co.cirO_estado, '') <> 'ANULADA' ORDER BY co.sec DESC), 'Procedimiento quirúrgico')"
            : "'Procedimiento quirúrgico'";

        string sqlOrden = $"""
            SELECT TOP (1)
                0 AS IdCirugia,
                o.ordenAten_id AS IdOrden,
                RTRIM(ISNULL(p.mas_nombre, '')) AS NombreMascota,
                {exprProcOrden} AS Procedimiento,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                o.ordenAten_fecha AS FechaCirugia,
                '' AS HoraInicio,
                '' AS HoraFin,
                ISNULL({exprDuracion}, 0) AS DuracionMinutos,
                RTRIM(ISNULL(o.ordenAten_etapa, '')) AS EtapaOrden,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    o.ordenAten_fecha
                ) AS FechaParaCirugia,
                {exprFechaPre} AS FechaPreCirugia,
                {exprFechaEnCir} AS FechaEnCirugia,
                {exprFechaRec} AS FechaEnRecuperacion,
                ISNULL({exprObs}, '') AS Observaciones
            FROM dbo.vt_ordenAtencion o
            INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            WHERE o.ordenAten_nhcl = @Nhcl
              AND ISNULL(o.ordenAten_estado, 'A') NOT IN ('I', 'T')
              AND ISNULL(o.cierrehospi, 'N') <> 'S'
              AND o.ordenAten_fechaFinRecuperacion IS NULL
              {filtroNoAlta}
              AND (o.idEmpresa = @IdEmpresa
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = @IdEmpresa))
              AND (
                  RTRIM(ISNULL(o.ordenAten_etapa, '')) IN ('Quirófano', 'Recuperacion')
                  OR ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                  OR ISNULL(o.ordenAten_Despacho, 0) = 4
                  OR EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = o.ordenAten_id AND UPPER(RTRIM(ISNULL(fm.med_pregunta, 'N'))) = 'S')
                  {condReqCirHosp}
              )
            ORDER BY o.ordenAten_id DESC;
            """;

        return await db.QueryFirstOrDefaultAsync<CirugiaActivaRow>(sqlOrden, new { Nhcl = nhcl, IdEmpresa = idEmpresa });
    }

    private async Task RegistrarNotificacionCirugiaAsync(
        int idVinculo,
        int nhcl,
        int idReferencia,
        string claveEstado,
        string titulo,
        string mensaje)
    {
        try
        {
            await db.ExecuteAsync(
                """
                IF NOT EXISTS (
                    SELECT 1 FROM dbo.vt_clientes_movil_notificaciones
                    WHERE IdVinculo = @IdVinculo AND Nhcl = @Nhcl AND ClaveEstado = @ClaveEstado
                )
                BEGIN
                    INSERT INTO dbo.vt_clientes_movil_notificaciones (IdVinculo, Nhcl, IdReferencia, ClaveEstado, Titulo, Mensaje)
                    VALUES (@IdVinculo, @Nhcl, @IdReferencia, @ClaveEstado, @Titulo, @Mensaje);
                END;
                """,
                new { IdVinculo = idVinculo, Nhcl = nhcl, IdReferencia = idReferencia, ClaveEstado = claveEstado, Titulo = titulo, Mensaje = mensaje });
        }
        catch
        {
            // No bloquear la consulta de seguimiento si falla el registro de notificación.
        }
    }

    private async Task RegistrarFinalizacionCirugiaSiAplicaAsync(int idVinculo, int nhcl, int idEmpresa)
    {
        try
        {
            var ultima = await db.QueryFirstOrDefaultAsync<(int IdOrden, string NombreMascota)?>(
                """
                SELECT TOP (1) o.ordenAten_id AS IdOrden, RTRIM(ISNULL(p.mas_nombre, 'Tu mascota')) AS NombreMascota
                FROM dbo.vt_ordenAtencion o
                INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
                WHERE o.ordenAten_nhcl = @Nhcl
                  AND (o.idEmpresa = @IdEmpresa
                       OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = @IdEmpresa))
                  AND (o.ordenAten_fechaFinRecuperacion >= DATEADD(day, -2, GETDATE())
                       OR o.ordenAten_fechaProcesado >= DATEADD(day, -2, GETDATE()))
                  AND EXISTS (
                      SELECT 1 FROM dbo.vt_clientes_movil_notificaciones n
                      WHERE n.IdVinculo = @IdVinculo AND n.Nhcl = @Nhcl
                        AND n.ClaveEstado LIKE 'CIR_%'
                  )
                ORDER BY o.ordenAten_id DESC;
                """,
                new { IdVinculo = idVinculo, Nhcl = nhcl, IdEmpresa = idEmpresa });

            if (ultima is { IdOrden: > 0 } fin)
            {
                await RegistrarNotificacionCirugiaAsync(
                    idVinculo,
                    nhcl,
                    fin.IdOrden,
                    $"CIR_{fin.IdOrden}_FINALIZADA",
                    "Cirugía · Proceso finalizado",
                    $"{fin.NombreMascota} finalizó su proceso quirúrgico y de recuperación.");
            }
        }
        catch { }
    }

    private static string BuildCoalesce(params string?[] candidates)
    {
        var valid = candidates.Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();
        return valid.Length switch
        {
            0 => "NULL",
            1 => valid[0]!,
            _ => $"COALESCE({string.Join(", ", valid)})"
        };
    }

    private static string FormatearFechaCorta(DateTime fecha)
    {
        string[] meses = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
        return $"{fecha.Day:00} {meses[fecha.Month - 1]} {fecha.Year}";
    }

    private static string FormatearFechaHoraCorta(DateTime? fecha)
    {
        if (!fecha.HasValue) return string.Empty;
        string[] meses = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
        return $"{fecha.Value.Day:00} {meses[fecha.Value.Month - 1]} · {fecha.Value:HH:mm}";
    }

    private static string FormatearTiempoEstimado(string? horaInicio, string? horaFin, int duracionMinutos)
    {
        int totalMin = duracionMinutos;
        if (totalMin <= 0
            && TimeSpan.TryParse(horaInicio, out var ini)
            && TimeSpan.TryParse(horaFin, out var fin)
            && fin > ini)
        {
            totalMin = (int)Math.Round((fin - ini).TotalMinutes);
        }

        if (totalMin <= 0) return "Por definir";
        int horas = totalMin / 60;
        int mins = totalMin % 60;
        if (horas > 0 && mins > 0)
            return $"{horas} {(horas == 1 ? "hora" : "horas")} {mins} minutos";
        if (horas > 0)
            return $"{horas} {(horas == 1 ? "hora" : "horas")}";
        return $"{mins} minutos";
    }

    public async Task<(string Ruta, string ContentType)?> ObtenerFotoMascotaAutorizadaAsync(int idVinculo, int nhcl, string? tokenFoto)
    {
        if (string.IsNullOrWhiteSpace(tokenFoto)) return null;
        try
        {
            string json = _fotoProtector.Unprotect(tokenFoto);
            var payload = JsonSerializer.Deserialize<TokenFotoPayload>(json);
            if (payload is null || payload.IdVinculo != idVinculo || payload.Nhcl != nhcl)
                return null;

            await EnsureSchemaAsync();
            if (await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.vt_clientes_movil_vinculo v
                JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND c.pa_estado='A'
                JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND a.DebeCambiarClave=0 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
                JOIN dbo.EMPRESA e ON e.idEmpresa=v.IdEmpresa AND e.estado=1
                JOIN dbo.vt_pacientes p ON p.mas_idcliente=v.PaCodigo AND (p.idEmpresa=v.IdEmpresa OR (p.idEmpresa IS NULL AND v.IdEmpresa=1000001))
                WHERE v.IdVinculo=@Vinculo AND v.Estado='A' AND p.mas_nhcl=@Nhcl AND p.mas_estado='A' AND ISNULL(p.fallecido,0)=0;
                """, new { Vinculo = idVinculo, Nhcl = nhcl }) == 0) return null;

            string? archivo = BuscarArchivoFotoPaciente(nhcl);
            if (archivo is null) return null;

            string contentType = Path.GetExtension(archivo).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            };
            return (archivo, contentType);
        }
        catch
        {
            return null;
        }
    }

    private string? BuscarArchivoFotoPaciente(int nhcl)
    {
        string?[] raices =
        [
            env.WebRootPath,
            Path.Combine(env.ContentRootPath, "wwwroot"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot"))
        ];

        foreach (string? raiz in raices.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(raiz)) continue;
            string directorio = Path.Combine(raiz, "PacientesFotos");
            if (!Directory.Exists(directorio)) continue;
            string? encontrado = Directory.EnumerateFiles(directorio, $"{nhcl}.*")
                .FirstOrDefault(f => new FileInfo(f).Length > 0);
            if (encontrado is not null) return encontrado;
        }

        return null;
    }

    private string CrearTokenFoto(int idVinculo, int nhcl)
    {
        string json = JsonSerializer.Serialize(new TokenFotoPayload(idVinculo, nhcl));
        return _fotoProtector.Protect(json, TimeSpan.FromHours(12));
    }

    private static readonly byte[] RecursoMovilHmacKey = RandomNumberGenerator.GetBytes(32);

    public string CrearTokenRecursoMovil(string tipo, int idVinculo, int idEmpresa, int idRecurso)
    {
        // Ventana determinista de 6 horas para no invalidar la caché ni provocar parpadeos de imágenes entre sondeos.
        long bucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 21600;
        string firma = CalcularFirmaRecursoMovil(tipo, idVinculo, idEmpresa, idRecurso, bucket);
        return $"{bucket}.{idEmpresa}.{firma}";
    }

    public bool ValidarTokenRecursoMovil(string? tokenFoto, string tipo, int idVinculo, int idRecurso, out int idEmpresa)
    {
        idEmpresa = 0;
        if (string.IsNullOrWhiteSpace(tokenFoto)) return false;
        var partes = tokenFoto.Trim().Split('.', 3);
        if (partes.Length != 3
            || !long.TryParse(partes[0], out long bucket)
            || !int.TryParse(partes[1], out int emp)
            || emp <= 0)
        {
            return false;
        }

        long actual = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 21600;
        if (bucket < actual - 1 || bucket > actual + 1)
            return false;

        string esperada = CalcularFirmaRecursoMovil(tipo, idVinculo, emp, idRecurso, bucket);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(esperada),
                Encoding.ASCII.GetBytes(partes[2])))
        {
            return false;
        }

        idEmpresa = emp;
        return true;
    }

    private static string CalcularFirmaRecursoMovil(string tipo, int idVinculo, int idEmpresa, int idRecurso, long bucket)
    {
        var payload = Encoding.UTF8.GetBytes($"{tipo}:{idVinculo}:{idEmpresa}:{idRecurso}:{bucket}");
        return Convert.ToHexString(HMACSHA256.HashData(RecursoMovilHmacKey, payload));
    }

    /// <summary>Si la mascota pertenece a un hospital aceptado por la propia cuenta. Null si la sesión no es válida.</summary>
    public async Task<bool?> PuedeVerMascotaAsync(string token, int idVinculo, int idMascota)
    {
        var (sesion, alcance) = await AutorizarConsultaAsync(token,idVinculo,idMascota);
        return sesion ? alcance is not null : null;
    }

    // Una URL firmada sigue necesitando un vínculo activo; la caducidad del enlace
    // no debe ser el único límite del permiso cuando se revoca el acceso al tutor.
    public async Task<bool> VinculoRecursoMovilVigenteAsync(int idVinculo,int idEmpresa,int? nhcl=null) =>
        await db.ExecuteScalarAsync<int>($"""
            SELECT COUNT(*) {TutorMovilSql}
            WHERE v.IdVinculo=@IdVinculo AND v.IdEmpresa=@IdEmpresa AND v.Estado='A'
              AND (@Nhcl IS NULL OR EXISTS(SELECT 1 FROM dbo.vt_pacientes p WHERE p.mas_nhcl=@Nhcl AND {MascotaMovilSql}))
            """,new{IdVinculo=idVinculo,IdEmpresa=idEmpresa,Nhcl=nhcl})>0;

    // Mientras siga vigente la clave temporal, la sesión solo sirve para cambiarla.
    private async Task<int?> ObtenerCuentaAutorizadaAsync(string token)
    {
        if (ValidarToken(token) is not { } payload) return null;
        if (!string.Equals(payload.TipoUsuario ?? "cliente", "cliente", StringComparison.OrdinalIgnoreCase) || payload.IdAcceso <= 0)
            return null;
        int id = await db.ExecuteScalarAsync<int>(
            "SELECT IdAcceso FROM dbo.vt_clientes_acceso_movil WHERE IdAcceso = @IdAcceso AND Activo = 1 AND DebeCambiarClave = 0;",
            new { payload.IdAcceso });
        return id > 0 ? id : null;
    }

    private async Task<int?> ObtenerVeterinarioAutorizadoAsync(string token)
    {
        if (ValidarToken(token) is not { } payload) return null;
        if (!string.Equals(payload.TipoUsuario, "veterinario", StringComparison.OrdinalIgnoreCase) || payload.IdUsuario <= 0)
            return null;
        int id = await db.ExecuteScalarAsync<int>(
            "SELECT user_numero FROM dbo.vt_usuarios WHERE user_numero = @IdUsuario AND user_estado = 'A' AND user_tipouser_numero = 2;",
            new { payload.IdUsuario });
        return id > 0 ? id : null;
    }

    private string CrearToken(int idAcceso, int paCodigo, string correo)
    {
        var payload = new TokenMovilPayload(idAcceso, paCodigo, correo, TipoUsuario: "cliente");
        string json = JsonSerializer.Serialize(payload);
        return _tokenProtector.Protect(json, TimeSpan.FromDays(7));
    }

    private string CrearTokenVeterinario(int idUsuario, int tipoUserNumero, string correo)
    {
        var payload = new TokenMovilPayload(0, 0, correo, TipoUsuario: "veterinario", IdUsuario: idUsuario, TipoUserNumero: tipoUserNumero);
        string json = JsonSerializer.Serialize(payload);
        return _tokenProtector.Protect(json, TimeSpan.FromDays(7));
    }

    private TokenMovilPayload? ValidarToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            string json = _tokenProtector.Unprotect(token);
            return JsonSerializer.Deserialize<TokenMovilPayload>(json);
        }
        catch
        {
            return null;
        }
    }

    private static string? ValidarPoliticaClave(string clave)
    {
        if (clave.Length < 8)
            return "La nueva contraseña debe tener al menos 8 caracteres.";
        if (!clave.Any(char.IsUpper) || !clave.Any(char.IsDigit))
            return "La nueva contraseña debe incluir al menos una letra mayúscula y un número.";
        return null;
    }

    private static string GenerarClaveTemporal()
    {
        Span<char> chars = stackalloc char[8];
        for (int i = 0; i < chars.Length; i++)
            chars[i] = AlfabetoClaveTemporal[RandomNumberGenerator.GetInt32(AlfabetoClaveTemporal.Length)];

        // Garantiza al menos una mayúscula y un dígito para cumplir la política.
        chars[0] = (char)('A' + RandomNumberGenerator.GetInt32(26));
        chars[1] = (char)('2' + RandomNumberGenerator.GetInt32(8));
        return new string(chars);
    }

    private static string ConstruirCorreoCredenciales(string nombre, string clinica, string correo, string claveTemporal)
    {
        string nombreSeguro = System.Net.WebUtility.HtmlEncode(nombre);
        string clinicaSegura = System.Net.WebUtility.HtmlEncode(clinica);
        string correoSeguro = System.Net.WebUtility.HtmlEncode(correo);
        string claveSegura = System.Net.WebUtility.HtmlEncode(claveTemporal);

        string contenido = $"""
            <p style="margin:0 0 14px;font-size:15px;line-height:1.6;">Hola <strong>{nombreSeguro}</strong>,</p>
            <p style="margin:0 0 18px;font-size:15px;line-height:1.6;">
                <strong>{clinicaSegura}</strong> ha creado tu cuenta en la aplicación móvil <strong>e-ForPets</strong> para que puedas consultar vacunas, historial clínico, citas y novedades de tus mascotas.
            </p>
            <div style="background:#f3f9fc;border:1px solid #cfe3f2;border-radius:10px;padding:18px 20px;margin:0 0 20px;">
                <div style="font-size:12px;font-weight:bold;text-transform:uppercase;letter-spacing:0.6px;color:#0b4f8c;margin-bottom:12px;">
                    Tus credenciales de acceso
                </div>
                <table role="presentation" style="width:100%;border-collapse:collapse;">
                    <tr>
                        <td style="padding:6px 0;font-size:14px;color:#52677d;width:140px;">Correo:</td>
                        <td style="padding:6px 0;font-size:14px;font-weight:bold;color:#082868;">{correoSeguro}</td>
                    </tr>
                    <tr>
                        <td style="padding:10px 0 4px;font-size:14px;color:#52677d;vertical-align:middle;">Clave temporal:</td>
                        <td style="padding:10px 0 4px;">
                            <span style="display:inline-block;font-family:Consolas,Monaco,monospace;font-size:18px;font-weight:bold;letter-spacing:1.5px;background:#082868;color:#ffffff;padding:7px 14px;border-radius:8px;">
                                {claveSegura}
                            </span>
                        </td>
                    </tr>
                </table>
            </div>
            <div style="background:#fffbeb;border-left:4px solid #f59e0b;border-radius:6px;padding:12px 14px;margin:0 0 12px;font-size:13px;line-height:1.5;color:#78350f;">
                <strong>Importante:</strong> Al iniciar sesión por primera vez en <strong>e-ForPets</strong>, el sistema te pedirá cambiar esta clave temporal por una contraseña personal.
            </div>
            """;

        return ConstruirPlantillaCorreo(
            badge: "ACCESO CREADO",
            titulo: "Bienvenido a e-ForPets",
            contenidoHtml: contenido,
            notaPie: "Si no esperabas este correo o tienes problemas para ingresar, comunícate directamente con tu clínica veterinaria.");
    }

    private static string ConstruirCorreoInvitacion(string nombre, string clinica)
    {
        string nombreSeguro = System.Net.WebUtility.HtmlEncode(nombre);
        string clinicaSegura = System.Net.WebUtility.HtmlEncode(clinica);

        string contenido = $"""
            <p style="margin:0 0 14px;font-size:15px;line-height:1.6;">Hola <strong>{nombreSeguro}</strong>,</p>
            <p style="margin:0 0 18px;font-size:15px;line-height:1.6;">
                <strong>{clinicaSegura}</strong> quiere conectarse contigo en la aplicación móvil <strong>e-ForPets</strong> para compartirte el historial, controles y recordatorios de tus mascotas.
            </p>
            <div style="background:#f3f9fc;border:1px solid #cfe3f2;border-radius:10px;padding:18px 20px;margin:0 0 20px;">
                <div style="font-size:12px;font-weight:bold;text-transform:uppercase;letter-spacing:0.6px;color:#0b4f8c;margin-bottom:10px;">
                    ¿Cómo aceptar la invitación?
                </div>
                <ol style="margin:0;padding-left:18px;font-size:14px;line-height:1.7;color:#253c53;">
                    <li>Abre la aplicación móvil <strong>e-ForPets</strong>.</li>
                    <li>Inicia sesión con tu correo y tu contraseña habitual (<strong>no ha cambiado</strong>).</li>
                    <li>Revisa la notificación pendiente y elige <strong>Aceptar</strong> o <strong>Rechazar</strong>.</li>
                </ol>
            </div>
            """;

        return ConstruirPlantillaCorreo(
            badge: "VINCULACIÓN DE CLÍNICA",
            titulo: "Nueva invitación en e-ForPets",
            contenidoHtml: contenido,
            notaPie: "Si no reconoces a esta clínica veterinaria, simplemente ignora este mensaje: no tendrá acceso a ningún dato de tu cuenta.");
    }

    private static string ConstruirPlantillaCorreo(string badge, string titulo, string contenidoHtml, string notaPie)
    {
        string badgeSeguro = System.Net.WebUtility.HtmlEncode(badge);
        string tituloSeguro = System.Net.WebUtility.HtmlEncode(titulo);
        string notaPieSegura = System.Net.WebUtility.HtmlEncode(notaPie);

        return $"""
            <!doctype html>
            <html lang="es">
            <body style="margin:0;padding:24px 12px;background:#f2f6fa;font-family:'Segoe UI',Arial,sans-serif;color:#253c53;">
              <div style="max-width:600px;margin:0 auto;background:#ffffff;border:1px solid #dce8ef;border-radius:14px;overflow:hidden;box-shadow:0 4px 16px rgba(8,40,104,0.06);">
                <div style="padding:24px 28px;background-color:#082868;background-image:linear-gradient(135deg,#082868 0%,#13509e 100%);color:#ffffff;">
                  <div style="font-size:24px;font-weight:bold;letter-spacing:-0.3px;">e-ForPets</div>
                  <div style="font-size:11px;letter-spacing:1.2px;text-transform:uppercase;color:#bfdbfe;margin-top:4px;">
                    Portal móvil de mascotas · e-ForVets
                  </div>
                </div>
                <div style="padding:28px;">
                  <span style="display:inline-block;background:#e0f2fe;color:#0369a1;font-size:11px;font-weight:bold;letter-spacing:0.7px;padding:4px 10px;border-radius:999px;margin-bottom:12px;">
                    {badgeSeguro}
                  </span>
                  <h1 style="margin:0 0 18px;font-size:22px;line-height:1.3;color:#082868;">
                    {tituloSeguro}
                  </h1>
                  {contenidoHtml}
                </div>
                <div style="padding:16px 28px;background:#f8fafc;border-top:1px solid #e2e8f0;font-size:12px;line-height:1.5;color:#64748b;">
                  {notaPieSegura}
                </div>
              </div>
            </body>
            </html>
            """;
    }

    private sealed record TokenMovilPayload(
        int IdAcceso,
        int PaCodigo,
        string Correo,
        string? TipoUsuario = null,
        int IdUsuario = 0,
        int TipoUserNumero = 0);
    private sealed record TokenFotoPayload(int IdVinculo, int Nhcl);

    private sealed class CuentaVeterinarioRegistro
    {
        public int IdUsuario { get; set; }
        public string Login { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string Iniciales { get; set; } = string.Empty;
        public string Correo { get; set; } = string.Empty;
        public int TipoUsuarioNumero { get; set; }
        public string RolNombre { get; set; } = string.Empty;
        public int IdEspecialidad { get; set; }
        public string Especialidad { get; set; } = string.Empty;
        public string ClaveLegacy { get; set; } = string.Empty;
        public string? ClaveSegura { get; set; }
    }

    private sealed class VinculoClinicaRegistro
    {
        public int IdVinculo { get; set; }
        public int PaCodigo { get; set; }
        public int IdEmpresa { get; set; }
        public bool Aceptada { get; set; }
        public bool Rechazada { get; set; }
    }

    private sealed class RegistroVinculo
    {
        public int IdVinculo { get; set; }
        public int IdAcceso { get; set; }
        public bool CuentaNueva { get; set; }
        public string? Clinica { get; set; }
    }

    private sealed class AccesoMovilRegistro
    {
        public int IdAcceso { get; set; }
        public int PaCodigo { get; set; }
        public int? IdEmpresa { get; set; }
        public string Correo { get; set; } = string.Empty;
        public string ClaveHash { get; set; } = string.Empty;
        public bool DebeCambiarClave { get; set; }
        public bool Activo { get; set; }
    }

    private sealed class CirugiaActivaRow
    {
        public int IdCirugia { get; set; }
        public int IdOrden { get; set; }
        public string NombreMascota { get; set; } = string.Empty;
        public string Procedimiento { get; set; } = string.Empty;
        public string Medico { get; set; } = string.Empty;
        public DateTime? FechaCirugia { get; set; }
        public string HoraInicio { get; set; } = string.Empty;
        public string HoraFin { get; set; } = string.Empty;
        public int DuracionMinutos { get; set; }
        public string EtapaOrden { get; set; } = string.Empty;
        public DateTime? FechaParaCirugia { get; set; }
        public DateTime? FechaPreCirugia { get; set; }
        public DateTime? FechaEnCirugia { get; set; }
        public DateTime? FechaEnRecuperacion { get; set; }
        public string Observaciones { get; set; } = string.Empty;
    }

    private sealed class CuentaMovilConCliente
    {
        public int IdAcceso { get; set; }
        public int PaCodigo { get; set; }
        public int? IdEmpresa { get; set; }
        public string Correo { get; set; } = string.Empty;
        public string ClaveHash { get; set; } = string.Empty;
        public bool DebeCambiarClave { get; set; }
        public bool Activo { get; set; }
        public string Nombres { get; set; } = string.Empty;
        public string Apellidos { get; set; } = string.Empty;
        public string Cedula { get; set; } = string.Empty;
        public string Movil { get; set; } = string.Empty;
    }
}

public sealed record ResultadoInvitacionMovil(bool Enviada, string Mensaje);
public sealed record ClinicaMovilDto(int IdVinculo, string Nombre, bool Aceptada);
public sealed record PropietarioMovilDto(string Nombre, string Cedula, string Movil, string Correo, string Direccion);
public sealed record MascotaMovilDto(int Id, string Nombre, string Especie, string Raza, string Sexo, string Color, string Microchip, string FechaNacimiento,
    long Folio, string Origen, bool Castrado, string TipoSangre, string Temperamento, string Observaciones, string FotoPath);
public sealed record FichaMovilDto(PropietarioMovilDto Propietario, List<MascotaMovilDto> Mascotas);
public sealed record ClienteMovilDto(int PaCodigo, string Nombre, string Correo, string Cedula, string Movil);
public sealed record VeterinarioMovilDto(
    int IdUsuario,
    string Nombre,
    string Iniciales,
    string Correo,
    string Login,
    int TipoUsuarioNumero,
    string RolNombre,
    int IdEspecialidad,
    string Especialidad);
public sealed record SucursalVeterinarioMovilDto(
    int IdLocalidad,
    int IdEmpresa,
    string NombreLocalidad,
    string NombreEmpresa);
public sealed record ResultadoLoginMovil(
    bool Exito,
    string Mensaje,
    string? Token,
    bool RequiereCambioClave,
    ClienteMovilDto? Cliente,
    string TipoUsuario = "cliente",
    VeterinarioMovilDto? Veterinario = null,
    List<SucursalVeterinarioMovilDto>? Sucursales = null);
public sealed record VacunaMovilDto(int Id, string Nombre, string Tipo, string Fecha, string FechaRevacunacion, string Medico, string Observacion);
public sealed record DesparasitacionMovilDto(int Id, string Nombre, string Tipo, string Fecha, string ProximaFecha, string Medico, string Observacion);
public sealed record MedicamentoMovilDto(int Id, string Nombre, decimal Cantidad, string Indicaciones, string Observaciones, string Fecha, string Medico);
public sealed record HistorialClinicoMovilDto(int Id, int IdOrden, string Fecha, string Medico, string Especialidad, string Motivo, string Diagnosticos, string Peso, string Temperatura);
public sealed record CitaMovilDto(
    int Id,
    string Fecha,
    string Hora,
    string Estado,
    string EstadoTexto,
    string Tipo,
    string Observacion,
    string Medico,
    string Especialidad,
    string Localidad,
    int IdLocalidad,
    int IdMedico);
public sealed record RecordatorioMovilDto(int Id, string Fecha, string Titulo, string Tipo, string Medico, string Observacion);
public sealed record CitasYRecordatoriosMovilDto(List<CitaMovilDto> Citas, List<RecordatorioMovilDto> Recordatorios);
public sealed record LocalidadMovilDto(int Id, string Nombre);
public sealed record MedicoAgendaMovilDto(int Id, string Nombre, string Especialidad, int IdEspecialidad);
public sealed record AgendaDisponibleMovilDto(List<LocalidadMovilDto> Localidades, List<MedicoAgendaMovilDto> Medicos, List<string> Slots);
public sealed record AgendarCitaMovilRequest(int IdLocalidad, int IdMedico, string Fecha, string Hora, string Observacion);
public sealed record EtapaCirugiaMovilDto(string Clave, string Titulo, string Descripcion, string Estado, string FechaHoraTexto);
public sealed record CirugiaSeguimientoMovilDto(
    int IdCirugia,
    int IdOrden,
    string EstadoClave,
    string EstadoEtiqueta,
    string FechaCirugia,
    string Procedimiento,
    string MedicoResponsable,
    string TiempoEstimado,
    string Observaciones,
    List<EtapaCirugiaMovilDto> Etapas);
public sealed record NotificacionMovilDto(
    int Id,
    int Nhcl,
    int IdReferencia,
    string ClaveEstado,
    string Titulo,
    string Mensaje,
    bool Leida,
    string FechaTexto);
