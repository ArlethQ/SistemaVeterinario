using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private static bool _biometriaSchemaListo;
    private static readonly SemaphoreSlim BiometriaSchemaLock = new(1, 1);

    private async Task EnsureBiometriaSchemaAsync()
    {
        await EnsureSchemaAsync();
        if (_biometriaSchemaListo) return;

        await BiometriaSchemaLock.WaitAsync();
        try
        {
            if (_biometriaSchemaListo) return;
            const string sql = """
                IF OBJECT_ID('dbo.vt_clientes_movil_biometria', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_clientes_movil_biometria (
                        CredencialId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                        IdAcceso INT NOT NULL REFERENCES dbo.vt_clientes_acceso_movil(IdAcceso),
                        SecretoHash NVARCHAR(500) NOT NULL,
                        DispositivoNombre NVARCHAR(120) NULL,
                        Revocada BIT NOT NULL CONSTRAINT DF_vt_clientes_movil_bio_Revocada DEFAULT (0),
                        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_movil_bio_FechaCreacion DEFAULT (GETDATE()),
                        FechaUltimoUso DATETIME2 NULL,
                        FechaRevocacion DATETIME2 NULL
                    );
                    CREATE INDEX IX_vt_clientes_movil_bio_IdAcceso
                        ON dbo.vt_clientes_movil_biometria (IdAcceso, Revocada);
                END;
                """;
            await db.ExecuteAsync(sql);
            _biometriaSchemaListo = true;
        }
        finally
        {
            BiometriaSchemaLock.Release();
        }
    }

    public async Task<ResultadoConfigurarBiometriaMovil> ConfigurarBiometriaMovilAsync(
        string token,
        string? dispositivoNombre)
    {
        await EnsureBiometriaSchemaAsync();

        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso)
            return new ResultadoConfigurarBiometriaMovil(false, "Tu sesión ha expirado. Inicia sesión nuevamente.", null, null, 401);

        Guid credencialId = Guid.NewGuid();
        string idTexto = credencialId.ToString("D");
        string secretoDispositivo = GenerarSecretoDispositivo();
        string nombreLimpio = string.IsNullOrWhiteSpace(dispositivoNombre)
            ? "Teléfono móvil"
            : dispositivoNombre.Trim()[..Math.Min(dispositivoNombre.Trim().Length, 120)];

        string secretoHash = Hasher.HashPassword($"bio-secret:{idTexto}", secretoDispositivo);

        await db.ExecuteAsync(
            """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE dbo.vt_clientes_movil_biometria
            SET Revocada = 1,
                FechaRevocacion = GETDATE()
            WHERE IdAcceso = @IdAcceso AND Revocada = 0;

            INSERT INTO dbo.vt_clientes_movil_biometria (
                CredencialId,
                IdAcceso,
                SecretoHash,
                DispositivoNombre,
                Revocada
            )
            VALUES (
                @CredencialId,
                @IdAcceso,
                @SecretoHash,
                @DispositivoNombre,
                0
            );

            COMMIT TRANSACTION;
            """,
            new
            {
                CredencialId = credencialId,
                IdAcceso = idAcceso,
                SecretoHash = secretoHash,
                DispositivoNombre = nombreLimpio
            });

        return new ResultadoConfigurarBiometriaMovil(
            true,
            "Acceso biométrico activado correctamente.",
            idTexto,
            secretoDispositivo,
            200);
    }

    public async Task<ResultadoLoginBiometriaMovil> LoginBiometriaMovilAsync(
        string? credencialIdTexto,
        string? secretoDispositivo)
    {
        await EnsureBiometriaSchemaAsync();

        if (!Guid.TryParse(credencialIdTexto, out Guid credencialId) ||
            string.IsNullOrWhiteSpace(secretoDispositivo))
        {
            return new ResultadoLoginBiometriaMovil(
                false,
                "La sesión guardada ya no es válida. Inicia sesión con tu contraseña.",
                null,
                false,
                401);
        }

        var credencial = await db.QueryFirstOrDefaultAsync<CredencialBiometriaRegistro>(
            """
            SELECT TOP 1 CredencialId, IdAcceso, SecretoHash, Revocada
            FROM dbo.vt_clientes_movil_biometria
            WHERE CredencialId = @CredencialId AND Revocada = 0;
            """,
            new { CredencialId = credencialId });

        if (credencial is null)
        {
            return new ResultadoLoginBiometriaMovil(
                false,
                "La sesión guardada ya no es válida. Inicia sesión con tu contraseña.",
                null,
                false,
                401);
        }

        string idTexto = credencial.CredencialId.ToString("D");
        var secretoOk = Hasher.VerifyHashedPassword($"bio-secret:{idTexto}", credencial.SecretoHash, secretoDispositivo);
        if (secretoOk == PasswordVerificationResult.Failed)
        {
            return new ResultadoLoginBiometriaMovil(
                false,
                "La sesión guardada ya no es válida. Inicia sesión con tu contraseña.",
                null,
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
                "UPDATE dbo.vt_clientes_movil_biometria SET Revocada = 1, FechaRevocacion = GETDATE() WHERE CredencialId = @CredencialId;",
                new { credencial.CredencialId });

            return new ResultadoLoginBiometriaMovil(
                false,
                cuenta is { DebeCambiarClave: true }
                    ? "Debes cambiar tu clave temporal antes de usar este acceso."
                    : "La sesión guardada ya no es válida. Inicia sesión con tu contraseña.",
                null,
                cuenta is { DebeCambiarClave: true },
                401);
        }

        await db.ExecuteAsync(
            """
            UPDATE dbo.vt_clientes_movil_biometria
            SET FechaUltimoUso = GETDATE()
            WHERE CredencialId = @CredencialId;

            UPDATE dbo.vt_clientes_acceso_movil
            SET FechaUltimoIngreso = GETDATE()
            WHERE IdAcceso = @IdAcceso;
            """,
            new { credencial.CredencialId, cuenta.IdAcceso });

        string token = CrearToken(cuenta.IdAcceso, cuenta.PaCodigo, cuenta.Correo);
        return new ResultadoLoginBiometriaMovil(
            true,
            "Inicio de sesión exitoso.",
            token,
            false,
            200);
    }

    public async Task<(bool Exito, string Mensaje)> RevocarBiometriaMovilAsync(
        string? credencialIdTexto,
        string? secretoDispositivo,
        string? token)
    {
        await EnsureBiometriaSchemaAsync();

        if (!Guid.TryParse(credencialIdTexto, out Guid credencialId))
            return (true, "Acceso biométrico desactivado.");

        var actual = await db.QueryFirstOrDefaultAsync<CredencialBiometriaRegistro>(
            """
            SELECT TOP 1 CredencialId, IdAcceso, SecretoHash, Revocada
            FROM dbo.vt_clientes_movil_biometria
            WHERE CredencialId = @CredencialId;
            """,
            new { CredencialId = credencialId });

        if (actual is null || actual.Revocada)
            return (true, "Acceso biométrico desactivado.");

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
            var check = Hasher.VerifyHashedPassword($"bio-secret:{idTexto}", actual.SecretoHash, secretoDispositivo);
            autorizado = check != PasswordVerificationResult.Failed;
        }

        if (!autorizado)
            return (false, "No autorizado para revocar este acceso.");

        await db.ExecuteAsync(
            "UPDATE dbo.vt_clientes_movil_biometria SET Revocada = 1, FechaRevocacion = GETDATE() WHERE CredencialId = @CredencialId;",
            new { actual.CredencialId });

        return (true, "Acceso biométrico desactivado correctamente.");
    }

    public sealed record ResultadoConfigurarBiometriaMovil(
        bool Exito,
        string Mensaje,
        string? CredencialId,
        string? SecretoDispositivo,
        int StatusHttp);

    public sealed record ResultadoLoginBiometriaMovil(
        bool Exito,
        string Mensaje,
        string? Token,
        bool RequiereCambioClave,
        int StatusHttp);

    private sealed class CredencialBiometriaRegistro
    {
        public Guid CredencialId { get; set; }
        public int IdAcceso { get; set; }
        public string SecretoHash { get; set; } = string.Empty;
        public bool Revocada { get; set; }
    }
}
