using System.Net.Mail;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.Identity;

namespace HosvetKardex.Web.Services;

public sealed record SucursalSuperadministracion(int Id, int IdEmpresa, string Empresa, string Nombre);
public sealed record CuentaSuperadministrador(int Id, string Nombre, string Correo);

public sealed class SuperadministracionService(ISqlDataService sql, SessionStateService session)
{
    private static readonly PasswordHasher<string> Claves = new();

    internal static string CrearHashClave(string clave) => Claves.HashPassword(string.Empty, clave);

    internal static bool VerificarClave(string correo, string? hash, string clave) =>
        !string.IsNullOrEmpty(hash) && Claves.VerifyHashedPassword(correo, hash, clave) != PasswordVerificationResult.Failed;

    internal const string SucursalesSql = """
        SELECT CONVERT(int, l.loc_id) AS Id, e.idEmpresa AS IdEmpresa, RTRIM(e.nombre) AS Empresa,
               RTRIM(l.loc_descripcion) AS Nombre
        FROM dbo.vt_localidades l
        JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal AND s.estado = 1
        JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa AND e.estado = 1
        WHERE ISNULL(l.loc_estado, 'A') = 'A'
          AND EXISTS (
              SELECT 1 FROM dbo.vt_usuarios u
              JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
              WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
                AND r.tipuser_es_superadmin = 1 AND ISNULL(r.tipuser_estado, 'A') = 'A')
        """;

    public async Task<IReadOnlyList<SucursalSuperadministracion>> ObtenerSucursalesAsync() =>
        session.EsSuperadministrador
            ? (await sql.QueryAsync<SucursalSuperadministracion>(SucursalesSql + " ORDER BY Empresa, Nombre, Id",
                new { Usuario = session.IdUser })).ToList()
            : [];

    public async Task<IReadOnlyList<CuentaSuperadministrador>> ObtenerCuentasAsync() =>
        session.EsSuperadministrador
            ? (await sql.QueryAsync<CuentaSuperadministrador>("""
                SELECT CONVERT(int, u.user_numero) AS Id, RTRIM(u.user_nombre) AS Nombre, RTRIM(u.user_login) AS Correo
                FROM dbo.vt_usuarios u
                JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                WHERE r.tipuser_es_superadmin = 1 AND u.user_estado = 'A'
                  AND EXISTS (SELECT 1 FROM dbo.vt_usuarios actor WHERE actor.user_numero = @Actor
                      AND actor.user_estado = 'A' AND actor.user_tipouser_numero = r.tipuser_numero)
                ORDER BY Nombre, Correo;
                """, new { Actor = session.IdUser })).ToList()
            : [];

    public async Task<string?> CrearCuentaAsync(string nombre, string correo, string clave)
    {
        if (!session.EsSuperadministrador) return "No autorizado.";
        var actor = session.IdUser;
        var resultado = await CrearAsync(sql, nombre, correo, clave, actor);
        if (resultado.Error is null)
            await sql.RegistrarBitacoraAsync($"Crea superadministrador #{resultado.Id}: {correo.Trim()}", actor);
        return resultado.Error;
    }

    internal static async Task<(int Id, string? Error)> CrearAsync(
        ISqlDataService sql, string nombre, string correo, string clave, int? actor)
    {
        nombre = nombre.Trim();
        correo = correo.Trim().ToLowerInvariant();
        if (nombre.Length is 0 or > 100 || correo.Length > 50 ||
            !MailAddress.TryCreate(correo, out var direccion) || direccion.Address != correo)
            return (0, "Ingresa un nombre y un correo electrónico válidos.");
        if (clave.Length is < 12 or > 256 || string.IsNullOrWhiteSpace(clave))
            return (0, "La contraseña debe tener entre 12 y 256 caracteres.");

        int id = await sql.ExecuteScalarAsync<int>("""
            SET XACT_ABORT ON;
            SET NOCOUNT ON;
            BEGIN TRANSACTION;
            DECLARE @Rol int;
            SELECT @Rol = tipuser_numero FROM dbo.vt_tipos_usuarios WITH (UPDLOCK, HOLDLOCK)
            WHERE tipuser_es_superadmin = 1 AND ISNULL(tipuser_estado, 'A') = 'A';
            IF @Rol IS NULL OR (@Actor IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM dbo.vt_usuarios WHERE user_numero = @Actor
                  AND user_estado = 'A' AND user_tipouser_numero = @Rol))
            BEGIN
                ROLLBACK;
                SELECT -1;
                RETURN;
            END;

            IF EXISTS (SELECT 1 FROM dbo.vt_usuarios WITH (UPDLOCK, HOLDLOCK)
                WHERE LOWER(LTRIM(RTRIM(user_login))) = @Correo OR LOWER(LTRIM(RTRIM(user_email))) = @Correo)
            BEGIN
                ROLLBACK;
                SELECT 0;
                RETURN;
            END;

            INSERT dbo.vt_usuarios (user_nombre,user_login,user_clave,user_clave_segura,user_iniciales,user_email,
                user_celular,user_convensional,user_cedula,user_tipouser_numero,user_esp_numero,user_tipomedico,
                user_observaciones,user_estado,user_fechacambio,idEmpresa)
            VALUES (@Nombre,@Correo,'',@Hash,'SA',@Correo,'','','',@Rol,0,'N','','A',GETDATE(),NULL);
            DECLARE @Id int = CONVERT(int, SCOPE_IDENTITY());
            COMMIT;
            SELECT @Id;
            """, new { Nombre = nombre, Correo = correo, Hash = Claves.HashPassword(correo, clave), Actor = actor });
        return id switch
        {
            -1 => (0, "El rol de superadministrador no está activo o la operación no está autorizada."),
            0 => (0, "Ya existe una cuenta con ese correo o nombre de usuario."),
            _ => (id, null)
        };
    }
}
