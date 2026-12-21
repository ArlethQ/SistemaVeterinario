using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed class MovilAccesoService(
    ISqlDataService db,
    IEmailService emailService,
    IDataProtectionProvider dataProtection,
    IWebHostEnvironment env,
    ILogger<MovilAccesoService> logger)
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
                IF OBJECT_ID('dbo.vt_clientes_clinica_vinculo', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_clinica_vinculo (
                        IdVinculo INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                        PaCodigo INT NOT NULL,
                        IdEmpresa INT NOT NULL,
                        Aceptada BIT NOT NULL CONSTRAINT DF_vt_clientes_clinica_vinculo_Aceptada DEFAULT (0),
                        Rechazada BIT NOT NULL CONSTRAINT DF_vt_clientes_clinica_vinculo_Rechazada DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_clinica_vinculo_FechaCreacion DEFAULT (GETDATE()),
                        FechaRespuesta DATETIME2 NULL
                    );
                    CREATE UNIQUE INDEX UQ_vt_clientes_clinica_vinculo_ClienteEmpresa
                        ON dbo.vt_clientes_clinica_vinculo (PaCodigo, IdEmpresa);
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
        CancellationToken cancellationToken = default)
    {
        string correoNormalizado = (correo ?? string.Empty).Trim().ToLowerInvariant();
        string mensajeFallo = $"No se pudo enviar la invitación a {correoNormalizado}. Vuelve a guardar el propietario para reintentar.";
        RegistroVinculo? registro = null;
        try
        {
            if (!EsCorreoValido(correoNormalizado))
                return new ResultadoInvitacionMovil(false, "El correo electrónico no tiene un formato válido.");

            await EnsureSchemaAsync();

            string claveTemporal = GenerarClaveTemporal();
            registro = await db.QueryFirstOrDefaultAsync<RegistroVinculo>(
                RegistrarVinculoSql,
                new
                {
                    PaCodigo = paCodigo,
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
        DECLARE @IdEmpresa int = (SELECT idEmpresa FROM dbo.vt_clientes WHERE pa_codigo = @PaCodigo);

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
                JOIN dbo.vt_clientes f ON f.pa_codigo = v.PaCodigo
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
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND ISNULL(c.pa_estado, 'A') = 'A'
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
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND ISNULL(c.pa_estado, 'A') = 'A'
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
            tieneObsRec ? "(SELECT TOP 1 RTRIM(ISNULL(ob.observacion, '')) FROM dbo.qvt_observaciones_recuperacion ob WHERE ob.idOrden = o.ordenAten_id AND ISNULL(ob.estado, 'A') = 'A' AND NULLIF(LTRIM(RTRIM(ob.observacion)), '') IS NOT NULL ORDER BY ob.id DESC)" : null,
            tieneOrdenesCir ? "(SELECT TOP 1 RTRIM(ISNULL(co.cirO_observaciones, '')) FROM dbo.vt_cirugia_ordenes co WHERE co.cirO_id_orden = o.ordenAten_id AND ISNULL(co.cirO_estado, '') <> 'ANULADA' AND NULLIF(LTRIM(RTRIM(co.cirO_observaciones)), '') IS NOT NULL ORDER BY co.sec DESC)" : null,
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

    public (string Ruta, string ContentType)? ObtenerFotoMascotaAutorizada(int idVinculo, int nhcl, string? tokenFoto)
    {
        if (string.IsNullOrWhiteSpace(tokenFoto)) return null;
        try
        {
            string json = _fotoProtector.Unprotect(tokenFoto);
            var payload = JsonSerializer.Deserialize<TokenFotoPayload>(json);
            if (payload is null || payload.IdVinculo != idVinculo || payload.Nhcl != nhcl)
                return null;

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
            JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo AND ISNULL(c.pa_estado, 'A') = 'A'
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
public sealed record ResultadoLoginMovil(bool Exito, string Mensaje, string? Token, bool RequiereCambioClave, ClienteMovilDto? Cliente);
public sealed record VacunaMovilDto(int Id, string Nombre, string Tipo, string Fecha, string FechaRevacunacion, string Medico, string Observacion);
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
