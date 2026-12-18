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
                    CREATE UNIQUE INDEX UQ_vt_clientes_acceso_movil_PaCodigo ON dbo.vt_clientes_acceso_movil (PaCodigo);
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

    public async Task<ResultadoAprovisionamientoMovil> AprovisionarYEnviarCredencialesAsync(
        int paCodigo,
        string nombreCliente,
        string correo,
        int? idEmpresa,
        bool forzarNuevaClave = false,
        CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync();

        string correoNormalizado = correo.Trim().ToLowerInvariant();
        if (!EsCorreoValido(correoNormalizado))
            return new ResultadoAprovisionamientoMovil(false, false, "El correo electrónico no tiene un formato válido.");

        var existente = await db.QueryFirstOrDefaultAsync<AccesoMovilRegistro>(
            """
            SELECT TOP 1 IdAcceso, PaCodigo, IdEmpresa, Correo, ClaveHash, DebeCambiarClave, Activo
            FROM dbo.vt_clientes_acceso_movil
            WHERE PaCodigo = @PaCodigo;
            """,
            new { PaCodigo = paCodigo });

        if (existente is not null && !forzarNuevaClave)
        {
            if (!string.Equals(existente.Correo, correoNormalizado, StringComparison.OrdinalIgnoreCase))
            {
                await db.ExecuteAsync(
                    """
                    UPDATE dbo.vt_clientes_acceso_movil
                    SET Correo = @Correo
                    WHERE IdAcceso = @IdAcceso;
                    """,
                    new { Correo = correoNormalizado, existente.IdAcceso });
            }
            if (idEmpresa is > 0)
                await AsegurarVinculoClinicaAsync(paCodigo, idEmpresa.Value);
            return new ResultadoAprovisionamientoMovil(false, false, "El propietario ya cuenta con acceso móvil activo.");
        }

        string claveTemporal = GenerarClaveTemporal();
        string claveHash = Hasher.HashPassword(correoNormalizado, claveTemporal);

        if (existente is null)
        {
            await db.ExecuteAsync(
                """
                INSERT INTO dbo.vt_clientes_acceso_movil
                    (PaCodigo, IdEmpresa, Correo, ClaveHash, DebeCambiarClave, Activo, FechaCreacion)
                VALUES
                    (@PaCodigo, @IdEmpresa, @Correo, @ClaveHash, 1, 1, GETDATE());
                """,
                new
                {
                    PaCodigo = paCodigo,
                    IdEmpresa = idEmpresa,
                    Correo = correoNormalizado,
                    ClaveHash = claveHash
                });
        }
        else
        {
            await db.ExecuteAsync(
                """
                UPDATE dbo.vt_clientes_acceso_movil
                SET Correo = @Correo,
                    ClaveHash = @ClaveHash,
                    DebeCambiarClave = 1,
                    Activo = 1,
                    FechaUltimoCambio = NULL
                WHERE IdAcceso = @IdAcceso;
                """,
                new
                {
                    existente.IdAcceso,
                    Correo = correoNormalizado,
                    ClaveHash = claveHash
                });
        }

        string nombreMostrar = string.IsNullOrWhiteSpace(nombreCliente) ? "Tutor" : nombreCliente.Trim();
        if (idEmpresa is > 0)
            await AsegurarVinculoClinicaAsync(paCodigo, idEmpresa.Value);
        string asunto = "Tus credenciales de acceso a e-ForPets";
        string cuerpoHtml = ConstruirCorreoCredenciales(nombreMostrar, correoNormalizado, claveTemporal);

        try
        {
            await emailService.EnviarAsync(correoNormalizado, asunto, cuerpoHtml, cancellationToken);
            return new ResultadoAprovisionamientoMovil(
                true,
                true,
                $"Se enviaron las credenciales de acceso móvil a {correoNormalizado}.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Se creó el acceso móvil para PaCodigo={PaCodigo}, pero falló el envío SMTP a {Correo}.", paCodigo, correoNormalizado);
            return new ResultadoAprovisionamientoMovil(
                true,
                false,
                $"Se generó el acceso móvil, pero no se pudo enviar el correo a {correoNormalizado}: {ex.Message}");
        }
    }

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
                m.PaCodigo,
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
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = m.PaCodigo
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

    public SesionMovilToken? ValidarTokenBearer(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader) ||
            !authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;

        var payload = ValidarToken(authorizationHeader["Bearer ".Length..].Trim());
        return payload is null ? null : new SesionMovilToken(payload.IdAcceso, payload.PaCodigo, payload.Correo);
    }

    public async Task<List<ClinicaMovilDto>> ObtenerClinicasMovilAsync(int paCodigo, string correo)
    {
        await EnsureSchemaAsync();
        await SincronizarVinculosDesdeClientesAsync(paCodigo, correo);

        const string sql = """
            SELECT
                v.IdVinculo,
                RTRIM(ISNULL(e.nombre, 'Clínica Veterinaria')) AS Nombre,
                v.Aceptada
            FROM dbo.vt_clientes_clinica_vinculo v
            INNER JOIN dbo.EMPRESA e ON e.idEmpresa = v.IdEmpresa
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo
            WHERE v.Rechazada = 0
              AND ISNULL(e.estado, 1) = 1
              AND (v.PaCodigo = @PaCodigo OR LOWER(RTRIM(ISNULL(c.pa_email, ''))) = @Correo)
            ORDER BY v.Aceptada DESC, e.nombre ASC;
            """;

        return (await db.QueryAsync<ClinicaMovilDto>(sql, new
        {
            PaCodigo = paCodigo,
            Correo = (correo ?? string.Empty).Trim().ToLowerInvariant()
        })).ToList();
    }

    public async Task<(bool Exito, string Mensaje)> ResponderVinculoClinicaAsync(
        int paCodigo,
        string correo,
        int idVinculo,
        bool aceptar)
    {
        await EnsureSchemaAsync();

        var vinculo = await ObtenerVinculoAutorizadoAsync(paCodigo, correo, idVinculo);
        if (vinculo is null)
            return (false, "No se encontró el vínculo con la clínica.");

        await db.ExecuteAsync(
            """
            UPDATE dbo.vt_clientes_clinica_vinculo
            SET Aceptada = @Aceptada,
                Rechazada = @Rechazada,
                FechaRespuesta = GETDATE()
            WHERE IdVinculo = @IdVinculo;
            """,
            new
            {
                IdVinculo = idVinculo,
                Aceptada = aceptar ? 1 : 0,
                Rechazada = aceptar ? 0 : 1
            });

        return (true, aceptar ? "Clínica vinculada correctamente." : "Invitación rechazada.");
    }

    public async Task<ResultadoMascotasClinica> ObtenerMascotasPorVinculoAsync(
        int paCodigo,
        string correo,
        int idVinculo)
    {
        await EnsureSchemaAsync();

        var vinculo = await ObtenerVinculoAutorizadoAsync(paCodigo, correo, idVinculo);
        if (vinculo is null || vinculo.Rechazada)
            return new ResultadoMascotasClinica(false, "No tienes acceso a esta clínica.", null, []);

        if (!vinculo.Aceptada)
            return new ResultadoMascotasClinica(false, "Debes aceptar primero la invitación de esta clínica.", null, []);

        var propietario = await db.QueryFirstOrDefaultAsync<PropietarioClinicaDto>(
            """
            SELECT TOP 1
                RTRIM(LTRIM(RTRIM(ISNULL(pa_nombres, '')) + ' ' + RTRIM(ISNULL(pa_apellidos, '')))) AS Nombre,
                RTRIM(ISNULL(pa_cedula, '')) AS Cedula,
                RTRIM(ISNULL(pa_movil, '')) AS Movil,
                RTRIM(ISNULL(pa_email, '')) AS Correo,
                RTRIM(ISNULL(pa_direccion, '')) AS Direccion
            FROM dbo.vt_clientes
            WHERE pa_codigo = @PaCodigo;
            """,
            new { vinculo.PaCodigo });

        var mascotas = (await db.QueryAsync<MascotaClinicaDto>(
            """
            SELECT
                p.mas_nhcl AS Id,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Nombre,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                RTRIM(ISNULL(s.sexo, CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra' WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho' ELSE '' END)) AS Sexo,
                RTRIM(ISNULL(p.mas_otros, '')) AS Color,
                RTRIM(ISNULL(p.mas_microchip, '')) AS Microchip,
                CASE WHEN p.mas_fechanace IS NULL THEN '' ELSE CONVERT(VARCHAR(10), p.mas_fechanace, 23) END AS FechaNacimiento,
                CAST('' AS NVARCHAR(300)) AS FotoPath
            FROM dbo.vt_pacientes p
            LEFT JOIN dbo.vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN dbo.vt_razas r ON p.mas_raza = r.id_raza
            LEFT JOIN dbo.vt_sexo s ON RTRIM(p.mas_sexo) = RTRIM(s.id)
            WHERE p.mas_idcliente = @PaCodigo
              AND ISNULL(p.mas_estado, 'A') = 'A'
            ORDER BY p.mas_nhcl DESC;
            """,
            new { vinculo.PaCodigo })).ToList();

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

        return new ResultadoMascotasClinica(true, "OK", propietario, mascotas);
    }

    public async Task<ResultadoVacunasMascota> ObtenerVacunasMascotaPorVinculoAsync(
        int paCodigo,
        string correo,
        int idVinculo,
        int nhcl)
    {
        await EnsureSchemaAsync();

        var vinculo = await ObtenerVinculoAutorizadoAsync(paCodigo, correo, idVinculo);
        if (vinculo is null || vinculo.Rechazada || !vinculo.Aceptada)
            return new ResultadoVacunasMascota(false, "No tienes acceso a esta clínica.", []);

        int pertenece = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM dbo.vt_pacientes
            WHERE mas_nhcl = @Nhcl
              AND mas_idcliente = @PaCodigo
              AND ISNULL(mas_estado, 'A') = 'A';
            """,
            new { Nhcl = nhcl, vinculo.PaCodigo });

        if (pertenece == 0)
            return new ResultadoVacunasMascota(false, "Mascota no encontrada para este propietario.", []);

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

        return new ResultadoVacunasMascota(true, "OK", vacunas);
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

    private async Task AsegurarVinculoClinicaAsync(int paCodigo, int idEmpresa)
    {
        await db.ExecuteAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.vt_clientes_clinica_vinculo WHERE PaCodigo = @PaCodigo AND IdEmpresa = @IdEmpresa)
            BEGIN
                INSERT INTO dbo.vt_clientes_clinica_vinculo (PaCodigo, IdEmpresa, Aceptada, Rechazada, FechaCreacion)
                VALUES (@PaCodigo, @IdEmpresa, 0, 0, GETDATE());
            END;
            """,
            new { PaCodigo = paCodigo, IdEmpresa = idEmpresa });
    }

    private async Task SincronizarVinculosDesdeClientesAsync(int paCodigo, string correo)
    {
        await db.ExecuteAsync(
            """
            INSERT INTO dbo.vt_clientes_clinica_vinculo (PaCodigo, IdEmpresa, Aceptada, Rechazada, FechaCreacion)
            SELECT c.pa_codigo, c.idEmpresa, 0, 0, GETDATE()
            FROM dbo.vt_clientes c
            INNER JOIN dbo.EMPRESA e ON e.idEmpresa = c.idEmpresa AND ISNULL(e.estado, 1) = 1
            WHERE c.idEmpresa IS NOT NULL
              AND (c.pa_codigo = @PaCodigo OR LOWER(RTRIM(ISNULL(c.pa_email, ''))) = @Correo)
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.vt_clientes_clinica_vinculo v
                  WHERE v.PaCodigo = c.pa_codigo AND v.IdEmpresa = c.idEmpresa
              );
            """,
            new
            {
                PaCodigo = paCodigo,
                Correo = (correo ?? string.Empty).Trim().ToLowerInvariant()
            });
    }

    private Task<VinculoClinicaRegistro?> ObtenerVinculoAutorizadoAsync(int paCodigo, string correo, int idVinculo) =>
        db.QueryFirstOrDefaultAsync<VinculoClinicaRegistro>(
            """
            SELECT TOP 1 v.IdVinculo, v.PaCodigo, v.IdEmpresa, v.Aceptada, v.Rechazada
            FROM dbo.vt_clientes_clinica_vinculo v
            INNER JOIN dbo.vt_clientes c ON c.pa_codigo = v.PaCodigo
            WHERE v.IdVinculo = @IdVinculo
              AND (v.PaCodigo = @PaCodigo OR LOWER(RTRIM(ISNULL(c.pa_email, ''))) = @Correo);
            """,
            new
            {
                IdVinculo = idVinculo,
                PaCodigo = paCodigo,
                Correo = (correo ?? string.Empty).Trim().ToLowerInvariant()
            });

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

    private static string ConstruirCorreoCredenciales(string nombre, string correo, string claveTemporal)
    {
        string nombreSeguro = System.Net.WebUtility.HtmlEncode(nombre);
        string correoSeguro = System.Net.WebUtility.HtmlEncode(correo);
        string claveSegura = System.Net.WebUtility.HtmlEncode(claveTemporal);

        return $"""
            <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:0 auto;padding:24px;border:1px solid #e5e7eb;border-radius:12px;color:#1f2937;">
              <h2 style="margin:0 0 12px;color:#0f2942;">Bienvenido a e-ForPets</h2>
              <p style="margin:0 0 12px;">Hola <strong>{nombreSeguro}</strong>,</p>
              <p style="margin:0 0 16px;">Tu clínica veterinaria ha creado tu acceso para consultar la información de tus mascotas desde la aplicación móvil <strong>e-ForPets</strong>.</p>
              <div style="background:#f8fafc;border:1px solid #dbeafe;border-radius:10px;padding:16px;margin:16px 0;">
                <p style="margin:0 0 8px;"><strong>Correo de acceso:</strong> {correoSeguro}</p>
                <p style="margin:0;"><strong>Clave temporal:</strong> <code style="font-size:16px;background:#e0f2fe;padding:3px 8px;border-radius:6px;color:#0c4a6e;">{claveSegura}</code></p>
              </div>
              <p style="margin:0 0 10px;">Al ingresar por primera vez en la aplicación, el sistema te solicitará cambiar esta clave temporal por una contraseña personal.</p>
              <p style="margin:0;color:#6b7280;font-size:12px;">Si no esperabas este correo, comunícate con tu clínica veterinaria.</p>
            </div>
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

public sealed record ResultadoAprovisionamientoMovil(bool CredencialGenerada, bool CorreoEnviado, string Mensaje);
public sealed record ClienteMovilDto(int PaCodigo, string Nombre, string Correo, string Cedula, string Movil);
public sealed record ResultadoLoginMovil(bool Exito, string Mensaje, string? Token, bool RequiereCambioClave, ClienteMovilDto? Cliente);
public sealed record SesionMovilToken(int IdAcceso, int PaCodigo, string Correo);
public sealed record ClinicaMovilDto(int IdVinculo, string Nombre, bool Aceptada);
public sealed record PropietarioClinicaDto(string Nombre, string Cedula, string Movil, string Correo, string Direccion);
public sealed record MascotaClinicaDto(int Id, string Nombre, string Especie, string Raza, string Sexo, string Color, string Microchip, string FechaNacimiento, string FotoPath);
public sealed record ResultadoMascotasClinica(bool Exito, string Mensaje, PropietarioClinicaDto? Propietario, List<MascotaClinicaDto> Mascotas);
public sealed record VacunaMovilDto(int Id, string Nombre, string Tipo, string Fecha, string FechaRevacunacion, string Medico, string Observacion);
public sealed record ResultadoVacunasMascota(bool Exito, string Mensaje, List<VacunaMovilDto> Vacunas);
