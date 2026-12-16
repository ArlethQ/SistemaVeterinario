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
    ILogger<MovilAccesoService> logger)
{
    private const string AlfabetoClaveTemporal = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly PasswordHasher<string> Hasher = new();
    private readonly ITimeLimitedDataProtector _tokenProtector =
        dataProtection.CreateProtector("HosvetKardex.MovilAuth.Token.v1").ToTimeLimitedDataProtector();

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
