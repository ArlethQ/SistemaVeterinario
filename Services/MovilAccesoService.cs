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
    ILogger<MovilAccesoService> logger, SessionStateService session, IAuthService auth)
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

    /// <summary>
    /// Vincula la ficha del propietario con su cuenta de e-ForPets. Un correo sin cuenta recibe una
    /// clave temporal; uno que ya la tiene recibe solo la invitación de esta clínica. La clínica ve el
    /// mismo mensaje en ambos casos para no revelar que el propietario ya usa otra.
    /// No lanza excepciones: cuando se llama, el propietario ya quedó guardado.
    /// </summary>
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

    // Si la clínica cambia el correo de la ficha, esta se desvincula de la cuenta anterior: pudo ser un
    // error de digitación y esa cuenta sería de otra persona. La cuenta en sí nunca la modifica la clínica.
    // IdVinculo = 0 indica que la ficha ya estaba vinculada a ese correo y no hay nada que enviar.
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
            perfil);
    }

    public async Task<(bool Exito, string Mensaje)> CambiarClaveMovilAsync(
        string token,
        string claveActual,
        string nuevaClave)
    {
        await EnsureSchemaAsync();

        var payload = ValidarToken(token);
        if (payload is null)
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
            LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = v.IdEmpresa
            WHERE v.IdAcceso = @IdAcceso AND v.Estado IN ('A', 'P')
            ORDER BY v.Estado DESC, e.nombre, v.IdVinculo;
            """,
            new { IdAcceso = idAcceso })).ToList();
    }

    /// <summary>Acepta o rechaza una invitación pendiente de la propia cuenta. Null si la sesión no es válida.</summary>
    public async Task<bool?> ResponderInvitacionAsync(string token, int idVinculo, bool aceptar)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;

        return await db.ExecuteAsync(
            """
            UPDATE dbo.vt_clientes_movil_vinculo
            SET Estado = @Estado, FechaRespuesta = GETDATE()
            WHERE IdVinculo = @IdVinculo AND IdAcceso = @IdAcceso AND Estado = 'P';
            """,
            new { Estado = aceptar ? "A" : "R", IdVinculo = idVinculo, IdAcceso = idAcceso }) == 1;
    }

    /// <summary>
    /// Propietario y mascotas de un hospital aceptado por la propia cuenta. Ficha es null si el vínculo
    /// no es de esta cuenta o no está aceptado.
    /// </summary>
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
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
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
                   ISNULL(p.mas_folioEmpresa, p.mas_nhcl) AS Folio,
                   CASE RTRIM(ISNULL(p.mas_origen, 'M')) WHEN 'T' THEN 'Fauna silvestre' ELSE 'Mascota doméstica' END AS Origen,
                   CAST(CASE WHEN RTRIM(ISNULL(p.mas_castrado, 'N')) = 'S' THEN 1 ELSE 0 END AS bit) AS Castrado,
                   RTRIM(ISNULL(p.mas_tipo_sangre, '')) AS TipoSangre,
                   CASE RTRIM(ISNULL(p.mas_colortriaje, 'green')) WHEN 'red' THEN 'Agresivo' WHEN 'yellow' THEN 'Defensivo'
                        WHEN 'nervous' THEN 'Tímido' ELSE 'Sociable' END AS Temperamento,
                   RTRIM(ISNULL(p.mas_observacion, '')) AS Observaciones,
                   CAST('' AS NVARCHAR(300)) AS FotoPath
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND c.pa_estado='A'
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
            JOIN dbo.vt_pacientes p ON p.mas_idcliente = v.PaCodigo AND (p.idEmpresa IS NULL OR p.idEmpresa = v.IdEmpresa)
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
        var permitido = await PuedeVerMascotaAsync(token, idVinculo, nhcl);
        if (permitido is null) return (false, null);
        if (permitido == false) return (true, null);

        var vacunas = (await db.QueryAsync<VacunaMovilDto>(
            """
            SELECT
                v.vacuna_id AS Id,
                UPPER(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), '')) AS Nombre,
                RTRIM(ISNULL(v.vacuna_tipo, 'Vacunación')) AS Tipo,
                CASE WHEN v.vacuna_fecha IS NULL THEN '' ELSE CONVERT(VARCHAR(10), v.vacuna_fecha, 23) END AS Fecha,
                CASE WHEN v.vacuna_revacunacion IS NULL THEN '' ELSE CONVERT(VARCHAR(10), v.vacuna_revacunacion, 23) END AS FechaRevacunacion,
                RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                RTRIM(ISNULL(v.vacuna_observacion, '')) AS Observacion
            FROM dbo.vt_vacunas v
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON v.vacuna_idprod = p.CODIGO
            LEFT JOIN dbo.vt_usuarios u ON v.vacuna_iduser = u.user_numero
            WHERE v.vacuna_nhcl = @Nhcl
              AND ISNULL(v.vacuna_estado, 'A') = 'A'
            ORDER BY v.vacuna_fecha DESC, v.vacuna_id DESC;
            """,
            new { Nhcl = nhcl })).ToList();

        return (true, vacunas);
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
                JOIN dbo.vt_pacientes p ON p.mas_idcliente=v.PaCodigo AND (p.idEmpresa IS NULL OR p.idEmpresa=v.IdEmpresa)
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
        if (string.IsNullOrWhiteSpace(env.WebRootPath)) return null;
        string directorio = Path.Combine(env.WebRootPath, "PacientesFotos");
        if (!Directory.Exists(directorio)) return null;
        return Directory.EnumerateFiles(directorio, $"{nhcl}.*").FirstOrDefault();
    }

    private string CrearTokenFoto(int idVinculo, int nhcl)
    {
        string json = JsonSerializer.Serialize(new TokenFotoPayload(idVinculo, nhcl));
        return _fotoProtector.Protect(json, TimeSpan.FromHours(12));
    }

    /// <summary>Si la mascota pertenece a un hospital aceptado por la propia cuenta. Null si la sesión no es válida.</summary>
    public async Task<bool?> PuedeVerMascotaAsync(string token, int idVinculo, int idMascota)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return null;
        return await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*)
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado, 'A') = 'A'
            JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
            JOIN dbo.vt_pacientes p ON p.mas_idcliente = v.PaCodigo AND (p.idEmpresa IS NULL OR p.idEmpresa = v.IdEmpresa)
            WHERE v.IdVinculo = @IdVinculo AND v.IdAcceso = @IdAcceso AND v.Estado = 'A'
              AND p.mas_nhcl = @IdMascota AND p.mas_estado = 'A' AND ISNULL(p.fallecido, 0) = 0;
            """,
            new { IdVinculo = idVinculo, IdAcceso = idAcceso, IdMascota = idMascota }) > 0;
    }

    // Mientras siga vigente la clave temporal, la sesión solo sirve para cambiarla.
    private async Task<int?> ObtenerCuentaAutorizadaAsync(string token)
    {
        if (ValidarToken(token) is not { } payload) return null;
        int id = await db.ExecuteScalarAsync<int>(
            "SELECT IdAcceso FROM dbo.vt_clientes_acceso_movil WHERE IdAcceso = @IdAcceso AND Activo = 1 AND DebeCambiarClave = 0;",
            new { payload.IdAcceso });
        return id > 0 ? id : null;
    }
    private string CrearToken(int idAcceso, int paCodigo, string correo)
    {
        var payload = new TokenMovilPayload(idAcceso, paCodigo, correo);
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

    private sealed record TokenMovilPayload(int IdAcceso, int PaCodigo, string Correo);
    private sealed record TokenFotoPayload(int IdVinculo, int Nhcl);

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
public sealed record ResultadoLoginMovil(bool Exito, string Mensaje, string? Token, bool RequiereCambioClave, ClienteMovilDto? Cliente);
public sealed record VacunaMovilDto(int Id, string Nombre, string Tipo, string Fecha, string FechaRevacunacion, string Medico, string Observacion);
