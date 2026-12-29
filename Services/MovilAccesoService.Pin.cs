using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public const int PinMaxIntentos = 5;

    private static bool _pinSchemaListo;
    private static readonly SemaphoreSlim PinSchemaLock = new(1, 1);

    private async Task EnsurePinSchemaAsync()
    {
        await EnsureSchemaAsync();
        if (_pinSchemaListo) return;

        await PinSchemaLock.WaitAsync();
        try
        {
            if (_pinSchemaListo) return;
            const string sql = """
                IF OBJECT_ID('dbo.vt_clientes_movil_pin', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_movil_pin (
                        CredencialId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                        IdAcceso INT NOT NULL REFERENCES dbo.vt_clientes_acceso_movil(IdAcceso),
                        SecretoHash NVARCHAR(500) NOT NULL,
                        PinHash NVARCHAR(500) NOT NULL,
                        DispositivoNombre NVARCHAR(120) NULL,
                        IntentosFallidos INT NOT NULL CONSTRAINT DF_vt_clientes_movil_pin_Intentos DEFAULT (0),
                        MaxIntentos INT NOT NULL CONSTRAINT DF_vt_clientes_movil_pin_MaxIntentos DEFAULT (5),
                        Revocada BIT NOT NULL CONSTRAINT DF_vt_clientes_movil_pin_Revocada DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_movil_pin_FechaCreacion DEFAULT (GETDATE()),
                        FechaUltimoUso DATETIME2 NULL,
                        FechaRevocacion DATETIME2 NULL
                    );
                    CREATE INDEX IX_vt_clientes_movil_pin_IdAcceso
                        ON dbo.vt_clientes_movil_pin (IdAcceso, Revocada);
                END;
                """;
            await db.ExecuteAsync(sql);
            _pinSchemaListo = true;
        }
        finally
        {
            PinSchemaLock.Release();
        }
    }

    private static string? ValidarPoliticaPin(string? pin)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length != 6 || !pin.All(char.IsAsciiDigit))
            return "El PIN debe tener exactamente 6 números.";

        if (pin.All(c => c == pin[0]))
            return "Evita repetir el mismo número 6 veces.";

        bool asc = true;
        bool desc = true;
        for (int i = 1; i < pin.Length; i++)
        {
            int diff = pin[i] - pin[i - 1];
            if (diff != 1) asc = false;
            if (diff != -1) desc = false;
        }
        if (asc || desc)
            return "Evita usar números seguidos como 123456 o 654321.";

        bool paresRepetidos = pin[0] == pin[2] && pin[2] == pin[4] && pin[1] == pin[3] && pin[3] == pin[5];
        bool tercioRepetido = pin[..3] == pin[3..];
        if (paresRepetidos || tercioRepetido)
            return "Elige una combinación menos fácil de adivinar.";

        return null;
    }

    private static string GenerarSecretoDispositivo()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public async Task<ResultadoConfigurarPinMovil> ConfigurarPinMovilAsync(
        string token,
        string pin,
        string? dispositivoNombre)
    {
        await EnsurePinSchemaAsync();

        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso)
            return new ResultadoConfigurarPinMovil(false, "Tu sesión ha expirado. Inicia sesión nuevamente.", null, null, PinMaxIntentos, 401);

        string? errorPolitica = ValidarPoliticaPin(pin);
        if (errorPolitica is not null)
            return new ResultadoConfigurarPinMovil(false, errorPolitica, null, null, PinMaxIntentos, 400);

        Guid credencialId = Guid.NewGuid();
        string idTexto = credencialId.ToString("D");
        string secretoDispositivo = GenerarSecretoDispositivo();
        string nombreLimpio = string.IsNullOrWhiteSpace(dispositivoNombre)
            ? "Teléfono móvil"
            : dispositivoNombre.Trim()[..Math.Min(dispositivoNombre.Trim().Length, 120)];

        string secretoHash = Hasher.HashPassword($"pin-secret:{idTexto}", secretoDispositivo);
        string pinHash = Hasher.HashPassword($"pin-value:{idTexto}", pin);

        await db.ExecuteAsync(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE dbo.vt_clientes_movil_pin
            SET Revocada = 1,
                FechaRevocacion = GETDATE()
            WHERE IdAcceso = @IdAcceso AND Revocada = 0;

            INSERT INTO dbo.vt_clientes_movil_pin (
                CredencialId,
                IdAcceso,
                SecretoHash,
                PinHash,
                DispositivoNombre,
                IntentosFallidos,
                MaxIntentos,
                Revocada
            )
            VALUES (
                @CredencialId,
                @IdAcceso,
                @SecretoHash,
                @PinHash,
                @DispositivoNombre,
                0,
                @MaxIntentos,
                0
            );

            COMMIT TRANSACTION;
            """,
            new
            {
                CredencialId = credencialId,
                IdAcceso = idAcceso,
                SecretoHash = secretoHash,
                PinHash = pinHash,
                DispositivoNombre = nombreLimpio,
                MaxIntentos = PinMaxIntentos
            });

        return new ResultadoConfigurarPinMovil(
            true,
            "PIN activado correctamente.",
            idTexto,
            secretoDispositivo,
            PinMaxIntentos,
            200);
    }

    public async Task<ResultadoLoginPinMovil> LoginPinMovilAsync(
        string? credencialIdTexto,
        string? secretoDispositivo,
        string? pin)
    {
        await EnsurePinSchemaAsync();

        if (!Guid.TryParse(credencialIdTexto, out Guid credencialId) ||
            string.IsNullOrWhiteSpace(secretoDispositivo) ||
            string.IsNullOrWhiteSpace(pin) ||
            pin.Length != 6 ||
            !pin.All(char.IsAsciiDigit))
        {
            return new ResultadoLoginPinMovil(
                false,
                "Tu acceso con PIN ya no es válido. Ingresa con tu correo y contraseña.",
                null,
                null,
                false,
                false,
                401);
        }

        // Increment attempt count atomically BEFORE verifying the secret or PIN
        // so force-closing or concurrent calls cannot bypass the 5-attempt limit.
        var credencial = await db.QueryFirstOrDefaultAsync<CredencialPinRegistro>(
            """
            UPDATE dbo.vt_clientes_movil_pin
            SET IntentosFallidos = IntentosFallidos + 1,
                Revocada = CASE WHEN IntentosFallidos + 1 >= MaxIntentos THEN 1 ELSE Revocada END,
                FechaRevocacion = CASE WHEN IntentosFallidos + 1 >= MaxIntentos THEN GETDATE() ELSE FechaRevocacion END
            OUTPUT
                inserted.CredencialId,
                inserted.IdAcceso,
                inserted.SecretoHash,
                inserted.PinHash,
                inserted.IntentosFallidos,
                inserted.MaxIntentos,
                inserted.Revocada
            WHERE CredencialId = @CredencialId
              AND Revocada = 0
              AND IntentosFallidos < MaxIntentos;
            """,
            new { CredencialId = credencialId });

        if (credencial is null)
        {
            return new ResultadoLoginPinMovil(
                false,
                "Tu acceso con PIN ya no es válido. Ingresa con tu correo y contraseña.",
                null,
                0,
                true,
                false,
                401);
        }

        string idTexto = credencial.CredencialId.ToString("D");
        int restantes = Math.Max(0, credencial.MaxIntentos - credencial.IntentosFallidos);

        var secretoOk = Hasher.VerifyHashedPassword($"pin-secret:{idTexto}", credencial.SecretoHash, secretoDispositivo);
        if (secretoOk == PasswordVerificationResult.Failed)
        {
            return new ResultadoLoginPinMovil(
                false,
                credencial.Revocada
                    ? "Superaste los 5 intentos. Ingresa con tu correo y contraseña."
                    : "No se pudo validar tu PIN. Ingresa con tu correo y contraseña.",
                null,
                credencial.Revocada ? 0 : restantes,
                credencial.Revocada,
                false,
                401);
        }

        var pinOk = Hasher.VerifyHashedPassword($"pin-value:{idTexto}", credencial.PinHash, pin);
        if (pinOk == PasswordVerificationResult.Failed)
        {
            if (credencial.Revocada || restantes == 0)
            {
                return new ResultadoLoginPinMovil(
                    false,
                    "Superaste los 5 intentos. Ingresa con tu correo y contraseña.",
                    null,
                    0,
                    true,
                    false,
                    401);
            }

            return new ResultadoLoginPinMovil(
                false,
                $"PIN incorrecto. Te {(restantes == 1 ? "queda 1 intento" : $"quedan {restantes} intentos")}.",
                null,
                restantes,
                false,
                false,
                401);
        }

        var cuenta = await db.QueryFirstOrDefaultAsync<CuentaPinDto>(
            """
            SELECT TOP 1
                m.IdAcceso,
                ISNULL(c.pa_codigo, 0) AS PaCodigo,
                m.Correo,
                m.DebeCambiarClave,
                m.Activo
            FROM dbo.vt_clientes_acceso_movil m
            OUTER APPLY (
                SELECT TOP 1 f.pa_codigo
                FROM dbo.vt_clientes_movil_vinculo v
                JOIN dbo.vt_clientes f ON f.pa_codigo = v.PaCodigo AND f.idEmpresa = v.IdEmpresa AND f.pa_estado = 'A'
                    AND LOWER(LTRIM(RTRIM(f.pa_email))) = LOWER(RTRIM(m.Correo))
                WHERE v.IdAcceso = m.IdAcceso AND v.Estado = 'A'
                ORDER BY v.IdVinculo
            ) c
            WHERE m.IdAcceso = @IdAcceso;
            """,
            new { credencial.IdAcceso });

        if (cuenta is null || !cuenta.Activo || cuenta.DebeCambiarClave)
        {
            await db.ExecuteAsync(
                "UPDATE dbo.vt_clientes_movil_pin SET Revocada = 1, FechaRevocacion = GETDATE() WHERE CredencialId = @CredencialId;",
                new { credencial.CredencialId });

            return new ResultadoLoginPinMovil(
                false,
                cuenta is { DebeCambiarClave: true }
                    ? "Debes cambiar tu clave temporal antes de usar el PIN."
                    : "Tu acceso con PIN ya no es válido. Ingresa con tu correo y contraseña.",
                null,
                0,
                true,
                cuenta is { DebeCambiarClave: true },
                401);
        }

        await db.ExecuteAsync(
            """
            UPDATE dbo.vt_clientes_movil_pin
            SET IntentosFallidos = 0,
                Revocada = 0,
                FechaRevocacion = NULL,
                FechaUltimoUso = GETDATE()
            WHERE CredencialId = @CredencialId;

            UPDATE dbo.vt_clientes_acceso_movil
            SET FechaUltimoIngreso = GETDATE()
            WHERE IdAcceso = @IdAcceso;
            """,
            new { credencial.CredencialId, cuenta.IdAcceso });

        string token = CrearToken(cuenta.IdAcceso, cuenta.PaCodigo, cuenta.Correo);
        return new ResultadoLoginPinMovil(
            true,
            "Inicio de sesión exitoso.",
            token,
            credencial.MaxIntentos,
            false,
            false,
            200);
    }

    public async Task<(bool Exito, string Mensaje)> RevocarPinMovilAsync(
        string? credencialIdTexto,
        string? secretoDispositivo,
        string? token)
    {
        await EnsurePinSchemaAsync();

        if (!Guid.TryParse(credencialIdTexto, out Guid credencialId))
            return (true, "PIN desactivado.");

        var actual = await db.QueryFirstOrDefaultAsync<CredencialPinRevocacionDto>(
            """
            SELECT TOP 1 CredencialId, IdAcceso, SecretoHash, Revocada
            FROM dbo.vt_clientes_movil_pin
            WHERE CredencialId = @CredencialId;
            """,
            new { CredencialId = credencialId });

        if (actual is null || actual.Revocada)
            return (true, "PIN desactivado.");

        bool autorizado = false;
        if (!string.IsNullOrWhiteSpace(token))
        {
            var payload = ValidarToken(token);
            if (payload is not null && payload.IdAcceso == actual.IdAcceso)
                autorizado = true;
        }

        if (!autorizado && !string.IsNullOrWhiteSpace(secretoDispositivo))
        {
            string idTexto = actual.CredencialId.ToString("D");
            var check = Hasher.VerifyHashedPassword($"pin-secret:{idTexto}", actual.SecretoHash, secretoDispositivo);
            autorizado = check != PasswordVerificationResult.Failed;
        }

        if (!autorizado)
            return (false, "No autorizado para revocar este PIN.");

        await db.ExecuteAsync(
            "UPDATE dbo.vt_clientes_movil_pin SET Revocada = 1, FechaRevocacion = GETDATE() WHERE CredencialId = @CredencialId;",
            new { actual.CredencialId });

        return (true, "PIN desactivado correctamente.");
    }

    public sealed record ResultadoConfigurarPinMovil(
        bool Exito,
        string Mensaje,
        string? CredencialId,
        string? SecretoDispositivo,
        int MaxIntentos,
        int StatusHttp);

    public sealed record ResultadoLoginPinMovil(
        bool Exito,
        string Mensaje,
        string? Token,
        int? IntentosRestantes,
        bool Bloqueado,
        bool RequiereCambioClave,
        int StatusHttp);

    private sealed class CredencialPinRegistro
    {
        public Guid CredencialId { get; set; }
        public int IdAcceso { get; set; }
        public string SecretoHash { get; set; } = string.Empty;
        public string PinHash { get; set; } = string.Empty;
        public int IntentosFallidos { get; set; }
        public int MaxIntentos { get; set; }
        public bool Revocada { get; set; }
    }

    private sealed class CredencialPinRevocacionDto
    {
        public Guid CredencialId { get; set; }
        public int IdAcceso { get; set; }
        public string SecretoHash { get; set; } = string.Empty;
        public bool Revocada { get; set; }
    }

    private sealed class CuentaPinDto
    {
        public int IdAcceso { get; set; }
        public int PaCodigo { get; set; }
        public string Correo { get; set; } = string.Empty;
        public bool DebeCambiarClave { get; set; }
        public bool Activo { get; set; }
    }
}
