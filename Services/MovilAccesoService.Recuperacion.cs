using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public const int RecuperacionMaxIntentos = 5;
    public const int RecuperacionMinutosVigencia = 15;
    private const string MensajeEnvioRecuperacion =
        "Te enviamos un código de verificación a tu correo.";
    private const string MensajeCorreoNoRegistrado =
        "Este correo no está registrado en tu veterinaria.";

    private static bool _recuperacionSchemaListo;
    private static readonly SemaphoreSlim RecuperacionSchemaLock = new(1, 1);

    private async Task EnsureRecuperacionSchemaAsync()
    {
        await EnsurePinSchemaAsync();
        if (_recuperacionSchemaListo) return;

        await RecuperacionSchemaLock.WaitAsync();
        try
        {
            if (_recuperacionSchemaListo) return;
            const string sql = """
                IF OBJECT_ID('dbo.vt_clientes_movil_recuperacion', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_movil_recuperacion (
                        IdRecuperacion UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                        IdAcceso INT NOT NULL REFERENCES dbo.vt_clientes_acceso_movil(IdAcceso),
                        CodigoHash NVARCHAR(500) NOT NULL,
                        IntentosFallidos INT NOT NULL CONSTRAINT DF_vt_clientes_movil_rec_Intentos DEFAULT (0),
                        MaxIntentos INT NOT NULL CONSTRAINT DF_vt_clientes_movil_rec_MaxIntentos DEFAULT (5),
                        Usado BIT NOT NULL CONSTRAINT DF_vt_clientes_movil_rec_Usado DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_movil_rec_FechaCreacion DEFAULT (GETDATE()),
                        FechaExpiracion DATETIME2 NOT NULL,
                        FechaUso DATETIME2 NULL
                    );
                    CREATE INDEX IX_vt_clientes_movil_rec_IdAcceso
                        ON dbo.vt_clientes_movil_recuperacion (IdAcceso, Usado, FechaExpiracion);
                END;
                """;
            await db.ExecuteAsync(sql);
            _recuperacionSchemaListo = true;
        }
        finally
        {
            RecuperacionSchemaLock.Release();
        }
    }

    public async Task<(bool Exito, string Mensaje)> SolicitarRecuperacionMovilAsync(
        string? correo,
        CancellationToken cancellationToken = default)
    {
        string correoNormalizado = (correo ?? string.Empty).Trim().ToLowerInvariant();
        if (!EsCorreoValido(correoNormalizado))
            return (false, "Ingresa un correo electrónico válido.");

        await EnsureRecuperacionSchemaAsync();

        var cuenta = await db.QueryFirstOrDefaultAsync<CuentaRecuperacionDto>(
            """
            SELECT TOP 1 IdAcceso, Correo, Activo
            FROM dbo.vt_clientes_acceso_movil
            WHERE LOWER(RTRIM(Correo)) = @Correo;
            """,
            new { Correo = correoNormalizado });

        if (cuenta is null || !cuenta.Activo)
            return (false, MensajeCorreoNoRegistrado);

        int recientes = await db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM dbo.vt_clientes_movil_recuperacion
            WHERE IdAcceso = @IdAcceso
              AND FechaCreacion >= DATEADD(SECOND, -15, GETDATE());
            """,
            new { cuenta.IdAcceso });

        if (recientes > 0)
            return (true, "Ya enviamos un código hace un momento. Revisa tu bandeja o spam.");

        Guid idRecuperacion = Guid.NewGuid();
        string idTexto = idRecuperacion.ToString("D");
        string codigo = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        string codigoHash = Hasher.HashPassword($"recuperacion:{idTexto}", codigo);

        await db.ExecuteAsync(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE dbo.vt_clientes_movil_recuperacion
            SET Usado = 1,
                FechaUso = GETDATE()
            WHERE IdAcceso = @IdAcceso AND Usado = 0;

            INSERT INTO dbo.vt_clientes_movil_recuperacion (
                IdRecuperacion,
                IdAcceso,
                CodigoHash,
                IntentosFallidos,
                MaxIntentos,
                Usado,
                FechaExpiracion
            )
            VALUES (
                @IdRecuperacion,
                @IdAcceso,
                @CodigoHash,
                0,
                @MaxIntentos,
                0,
                DATEADD(MINUTE, @Minutos, GETDATE())
            );

            COMMIT TRANSACTION;
            """,
            new
            {
                IdRecuperacion = idRecuperacion,
                cuenta.IdAcceso,
                CodigoHash = codigoHash,
                MaxIntentos = RecuperacionMaxIntentos,
                Minutos = RecuperacionMinutosVigencia
            });

        string correoDestino = cuenta.Correo;
        int idAccesoLog = cuenta.IdAcceso;
        var clinicaInfo = await db.QueryFirstOrDefaultAsync<ClinicaCorreoRecuperacion>(
            """
            SELECT TOP 1 RTRIM(e.nombre) AS Clinica, e.LogoDocumentos AS Logo
            FROM dbo.vt_clientes_movil_vinculo v
            JOIN dbo.EMPRESA e ON e.idEmpresa = v.IdEmpresa AND e.estado = 1
            WHERE v.IdAcceso = @IdAcceso AND v.Estado = 'A'
            ORDER BY v.IdVinculo DESC;
            """,
            new { cuenta.IdAcceso });
        byte[]? logoClinica = clinicaInfo?.Logo;
        string nombreClinica = string.IsNullOrWhiteSpace(clinicaInfo?.Clinica) ? "e-ForVets" : clinicaInfo!.Clinica;
        string htmlCorreo = ConstruirCorreoRecuperacion(codigo, nombreClinica, logoClinica is { Length: > 0 });

        // Dispatch SMTP send in the background using a fresh DI scope so the
        // HTTP response returns immediately and avoids timing differences
        // between existing and non-existing emails.
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var scopedEmail = scope.ServiceProvider.GetRequiredService<IEmailService>();
                await scopedEmail.EnviarAsync(
                    correoDestino,
                    $"Código para recuperar tu contraseña - {nombreClinica}",
                    htmlCorreo,
                    CancellationToken.None,
                    logoInline: logoClinica);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "No se pudo enviar el correo de recuperación móvil para IdAcceso {IdAcceso}.", idAccesoLog);
            }
        }, CancellationToken.None);

        return (true, MensajeEnvioRecuperacion);
    }

    public async Task<(bool Exito, string Mensaje, int StatusHttp)> ConfirmarRecuperacionMovilAsync(
        string? correo,
        string? codigo,
        string? nuevaClave)
    {
        string correoNormalizado = (correo ?? string.Empty).Trim().ToLowerInvariant();
        string codigoLimpio = (codigo ?? string.Empty).Trim();

        if (!EsCorreoValido(correoNormalizado))
            return (false, "Ingresa un correo electrónico válido.", 400);

        if (codigoLimpio.Length != 6 || !codigoLimpio.All(char.IsAsciiDigit))
            return (false, "Ingresa el código de 6 dígitos que enviamos a tu correo.", 400);

        if (string.IsNullOrWhiteSpace(nuevaClave))
            return (false, "Ingresa tu nueva contraseña.", 400);

        string? errorPolitica = ValidarPoliticaClave(nuevaClave);
        if (errorPolitica is not null)
            return (false, errorPolitica, 400);

        await EnsureRecuperacionSchemaAsync();

        // Atomically consume an attempt BEFORE verifying the code so
        // concurrent or repeated guesses cannot bypass the 5-attempt limit.
        var solicitud = await db.QueryFirstOrDefaultAsync<SolicitudRecuperacionRegistro>(
            """
            ;WITH Ultima AS (
                SELECT TOP 1 r.*
                FROM dbo.vt_clientes_movil_recuperacion r
                JOIN dbo.vt_clientes_acceso_movil m ON m.IdAcceso = r.IdAcceso
                WHERE LOWER(RTRIM(m.Correo)) = @Correo
                  AND m.Activo = 1
                  AND r.Usado = 0
                  AND r.FechaExpiracion >= GETDATE()
                  AND r.IntentosFallidos < r.MaxIntentos
                ORDER BY r.FechaCreacion DESC
            )
            UPDATE Ultima
            SET IntentosFallidos = IntentosFallidos + 1,
                Usado = CASE WHEN IntentosFallidos + 1 >= MaxIntentos THEN 1 ELSE Usado END,
                FechaUso = CASE WHEN IntentosFallidos + 1 >= MaxIntentos THEN GETDATE() ELSE FechaUso END
            OUTPUT
                inserted.IdRecuperacion,
                inserted.IdAcceso,
                inserted.CodigoHash,
                inserted.IntentosFallidos,
                inserted.MaxIntentos,
                inserted.Usado;
            """,
            new { Correo = correoNormalizado });

        if (solicitud is null)
            return (false, "El código no es válido o ya venció. Solicita uno nuevo.", 400);

        string idTexto = solicitud.IdRecuperacion.ToString("D");
        var check = Hasher.VerifyHashedPassword($"recuperacion:{idTexto}", solicitud.CodigoHash, codigoLimpio);
        if (check == PasswordVerificationResult.Failed)
        {
            int restantes = Math.Max(0, solicitud.MaxIntentos - solicitud.IntentosFallidos);
            string msg = restantes == 0
                ? "El código venció por demasiados intentos. Solicita uno nuevo."
                : "El código no es correcto. Revisa tu correo e intenta nuevamente.";
            return (false, msg, 400);
        }

        string nuevoHash = Hasher.HashPassword(correoNormalizado, nuevaClave);
        await db.ExecuteAsync(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE dbo.vt_clientes_acceso_movil
            SET ClaveHash = @NuevoHash,
                DebeCambiarClave = 0,
                FechaUltimoCambio = GETDATE()
            WHERE IdAcceso = @IdAcceso;

            UPDATE dbo.vt_clientes_movil_recuperacion
            SET Usado = 1,
                FechaUso = GETDATE()
            WHERE IdAcceso = @IdAcceso AND Usado = 0;

            UPDATE dbo.vt_clientes_movil_pin
            SET Revocada = 1,
                FechaRevocacion = GETDATE()
            WHERE IdAcceso = @IdAcceso AND Revocada = 0;

            IF OBJECT_ID('dbo.vt_clientes_movil_biometria', 'U') IS NOT NULL
                UPDATE dbo.vt_clientes_movil_biometria
                SET Revocada = 1,
                    FechaRevocacion = GETDATE()
                WHERE IdAcceso = @IdAcceso AND Revocada = 0;

            COMMIT TRANSACTION;
            """,
            new { solicitud.IdAcceso, NuevoHash = nuevoHash });

        return (true, "Tu contraseña quedó actualizada. Ya puedes iniciar sesión.", 200);
    }

    private static string ConstruirCorreoRecuperacion(string codigo, string clinica, bool tieneLogo)
    {
        var cuerpoHtml = $"""
            <p style="margin:0 0 16px;">
              Usa este código de verificación para crear una nueva contraseña. Es válido por <strong>{RecuperacionMinutosVigencia} minutos</strong> y solo puede usarse una vez.
            </p>
            <div style="background:#fff7ed;border:1px solid #fed7aa;border-radius:12px;padding:20px;text-align:center;margin:18px 0;">
              <div style="font-size:11px;font-weight:700;text-transform:uppercase;letter-spacing:0.8px;color:#c2410c;margin-bottom:8px;">
                Tu código de verificación
              </div>
              <span style="font-family:Consolas,Monaco,monospace;font-size:32px;font-weight:800;letter-spacing:8px;color:#ea580c;">{codigo}</span>
            </div>
            """;

        return PlantillaCorreoEmpresarial.Construir(
            nombreEmpresa: clinica,
            subtitulo: "Seguridad de tu cuenta",
            badge: "RECUPERACIÓN DE CONTRASEÑA",
            titulo: "Recupera tu contraseña",
            contenidoHtml: cuerpoHtml,
            notaPie: "Si no solicitaste este cambio, puedes ignorar este correo. Tu cuenta seguirá protegida.",
            tieneLogo: tieneLogo,
            colorBadgeFondo: "#ffedd5",
            colorBadgeTexto: "#c2410c");
    }

    private sealed class ClinicaCorreoRecuperacion
    {
        public string Clinica { get; set; } = string.Empty;
        public byte[]? Logo { get; set; }
    }

    private sealed class CuentaRecuperacionDto
    {
        public int IdAcceso { get; set; }
        public string Correo { get; set; } = string.Empty;
        public bool Activo { get; set; }
    }

    private sealed class SolicitudRecuperacionRegistro
    {
        public Guid IdRecuperacion { get; set; }
        public int IdAcceso { get; set; }
        public string CodigoHash { get; set; } = string.Empty;
        public int IntentosFallidos { get; set; }
        public int MaxIntentos { get; set; }
        public bool Usado { get; set; }
    }
}
