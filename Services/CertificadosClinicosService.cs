using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.DataProtection;

namespace HosvetKardex.Web.Services;

public sealed class CertificadosClinicosService(
    ISqlDataService db, AlmacenCertificadosClinicos almacen, DirectorioFirmaClinica directorioAnterior,
    [FromKeyedServices("FirmaClinica")] IDataProtectionProvider proteccionAnterior,
    IDataProtectionProvider proteccionOriginal, ILogger<CertificadosClinicosService> logger)
{
    public async Task<bool> ExisteAsync(int empresa, int usuario)
    {
        _ = almacen.Ruta;
        var registro = await ConsultarAsync(empresa, usuario);
        return registro is null ? File.Exists(RutaAnterior(empresa, usuario)) : registro.IdArchivo.HasValue;
    }

    public async Task GuardarAsync(int empresa, int usuario, byte[] archivo, string clave)
    {
        var idArchivo = await CrearArchivoAsync(empresa, usuario, archivo, clave, migrar: false);
        if (idArchivo.HasValue) EliminarCertificado(empresa, usuario, idArchivo.Value);
        EliminarArchivo(RutaAnterior(empresa, usuario));
    }

    public async Task QuitarAsync(int empresa, int usuario)
    {
        _ = almacen.Ruta;
        var anterior = await ActualizarRegistroAsync(empresa, usuario, null, null);
        if (anterior.HasValue) EliminarCertificado(empresa, usuario, anterior.Value);
        EliminarArchivo(RutaAnterior(empresa, usuario));
    }

    internal async Task<CertificadoPersonal?> LeerAsync(int empresa, int usuario)
    {
        var registro = await ConsultarAsync(empresa, usuario);
        if (registro is null)
        {
            var rutaAnterior = RutaAnterior(empresa, usuario);
            var anterior = await LeerAnteriorAsync(rutaAnterior, empresa, usuario);
            if (anterior is null)
                return await LeerRegistradoAsync(empresa, usuario, await ConsultarAsync(empresa, usuario));

            try { await CrearArchivoAsync(empresa, usuario, anterior.Archivo, anterior.Clave, migrar: true); }
            finally { CryptographicOperations.ZeroMemory(anterior.Archivo); }

            EliminarArchivo(rutaAnterior);
            registro = await ConsultarAsync(empresa, usuario);
        }

        return await LeerRegistradoAsync(empresa, usuario, registro);
    }

    private async Task<CertificadoPersonal?> LeerRegistradoAsync(int empresa, int usuario, Registro? registro)
    {
        if (registro?.IdArchivo is not Guid idArchivo) return null;

        try { return await AbrirAsync(empresa, usuario, idArchivo, registro.ClaveCifrada!); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Otra sesión pudo sustituir el archivo o retirar el certificado desde Mi perfil.
            var actual = await ConsultarAsync(empresa, usuario);
            if (actual?.IdArchivo is not Guid idActual) return null;
            if (idActual != idArchivo)
            {
                try { return await AbrirAsync(empresa, usuario, idActual, actual.ClaveCifrada!); }
                catch (IOException) { }
            }

            throw new InvalidOperationException("Este entorno no encuentra tu certificado clínico. Vuelve a cargarlo desde Mi perfil.", ex);
        }
    }

    private async Task<CertificadoPersonal> AbrirAsync(int empresa, int usuario, Guid id, byte[] claveCifrada)
    {
        byte[] clave;
        try { clave = Protector(empresa, usuario, id).Unprotect(claveCifrada); }
        catch (CryptographicException ex)
        {
            logger.LogWarning(ex, "No se pudo descifrar la contraseña de la firma clínica.");
            throw new CertificadoClinicoNoDescifrableException(ex);
        }

        try
        {
            var ruta = Ruta(empresa, usuario, id);
            almacen.ImportarCertificadoLocal(ruta);
            await using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, bufferSize: 4096, useAsync: true);
            if (archivo.Length is 0 or > FirmaAltaService.MaxCertificado)
                throw new InvalidOperationException("Vuelve a registrar tu certificado personal desde Mi perfil.");

            var contenido = new byte[(int)archivo.Length];
            await archivo.ReadExactlyAsync(contenido);
            return new CertificadoPersonal(contenido, Encoding.UTF8.GetString(clave));
        }
        finally { CryptographicOperations.ZeroMemory(clave); }
    }

    private async Task<Guid?> CrearArchivoAsync(int empresa, int usuario, byte[] archivo, string clave, bool migrar)
    {
        var idArchivo = Guid.NewGuid();
        var bytesClave = Encoding.UTF8.GetBytes(clave);
        byte[] claveCifrada;
        try { claveCifrada = Protector(empresa, usuario, idArchivo).Protect(bytesClave); }
        finally { CryptographicOperations.ZeroMemory(bytesClave); }

        var ruta = Ruta(empresa, usuario, idArchivo);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        try { await File.WriteAllBytesAsync(ruta, archivo); }
        catch
        {
            EliminarArchivo(ruta);
            throw;
        }

        // El archivo está completo antes de publicar su referencia. Una caída de conexión durante
        // la escritura SQL puede ocultar el resultado del commit, así que se conserva el archivo.
        if (!migrar) return await ActualizarRegistroAsync(empresa, usuario, idArchivo, claveCifrada);

        var insertados = await db.ExecuteAsync("""
            INSERT dbo.vt_certificadosClinicos (IdEmpresa, IdUsuario, Ambito, IdArchivo, ClaveCifrada)
            SELECT @empresa, @usuario, @ambito, @idArchivo, @claveCifrada
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.vt_certificadosClinicos WITH (UPDLOCK, HOLDLOCK)
                WHERE IdEmpresa = @empresa AND IdUsuario = @usuario AND Ambito = @ambito
            );
            """, new { empresa, usuario, ambito = almacen.Ambito, idArchivo, claveCifrada });
        if (insertados == 0) EliminarArchivo(ruta);
        return null;
    }

    private Task<Registro?> ConsultarAsync(int empresa, int usuario) => db.QueryFirstOrDefaultAsync<Registro>("""
        SELECT IdArchivo, ClaveCifrada FROM dbo.vt_certificadosClinicos
        WHERE IdEmpresa = @empresa AND IdUsuario = @usuario AND Ambito = @ambito;
        """, new { empresa, usuario, ambito = almacen.Ambito });

    // Una fila vacía impide que reaparezca una copia anterior después de retirar el certificado.
    private Task<Guid?> ActualizarRegistroAsync(int empresa, int usuario, Guid? idArchivo, byte[]? claveCifrada) =>
        db.QueryFirstOrDefaultAsync<Guid?>("""
            MERGE dbo.vt_certificadosClinicos WITH (HOLDLOCK) AS destino
            USING (SELECT @empresa AS IdEmpresa, @usuario AS IdUsuario, @ambito AS Ambito) AS origen
               ON destino.IdEmpresa = origen.IdEmpresa AND destino.IdUsuario = origen.IdUsuario AND destino.Ambito = origen.Ambito
            WHEN MATCHED THEN UPDATE SET IdArchivo = @idArchivo, ClaveCifrada = @claveCifrada
            WHEN NOT MATCHED THEN INSERT (IdEmpresa, IdUsuario, Ambito, IdArchivo, ClaveCifrada)
                VALUES (@empresa, @usuario, @ambito, @idArchivo, @claveCifrada)
            OUTPUT deleted.IdArchivo;
            """, new { empresa, usuario, ambito = almacen.Ambito, idArchivo, claveCifrada });

    private async Task<CertificadoPersonal?> LeerAnteriorAsync(string ruta, int empresa, int usuario)
    {
        byte[] cifrado;
        try { cifrado = await File.ReadAllBytesAsync(ruta); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }

        byte[] datos;
        try { datos = ProtectorAnterior(proteccionAnterior, empresa, usuario).Unprotect(cifrado); }
        catch (CryptographicException ex)
        {
            try { datos = ProtectorAnterior(proteccionOriginal, empresa, usuario).Unprotect(cifrado); }
            catch (CryptographicException anterior)
            {
                var errores = new AggregateException(ex, anterior);
                logger.LogWarning(errores, "No se pudo descifrar el certificado clínico anterior.");
                throw new CertificadoClinicoNoDescifrableException(errores);
            }
        }

        try
        {
            return JsonSerializer.Deserialize<CertificadoPersonal>(datos)
                ?? throw new InvalidOperationException("Vuelve a registrar tu certificado personal desde Mi perfil.");
        }
        finally { CryptographicOperations.ZeroMemory(datos); }
    }

    private IDataProtector Protector(int empresa, int usuario, Guid id) => almacen.Proteccion.CreateProtector(
        "FirmaClinica.Contrasena.v1", almacen.Ambito, empresa.ToString(CultureInfo.InvariantCulture),
        usuario.ToString(CultureInfo.InvariantCulture), id.ToString("N"));

    private static IDataProtector ProtectorAnterior(IDataProtectionProvider provider, int empresa, int usuario) =>
        provider.CreateProtector("FirmaClinica.Certificado.v1", empresa.ToString(), usuario.ToString());

    private string Ruta(int empresa, int usuario, Guid id) => Path.Combine(almacen.Ruta, "Certificados",
        empresa.ToString(CultureInfo.InvariantCulture), usuario.ToString(CultureInfo.InvariantCulture), $"{id:N}.p12");

    private string RutaAnterior(int empresa, int usuario) =>
        Path.Combine(directorioAnterior.Ruta, empresa.ToString(), "Certificados", $"{usuario}.bin");

    private void EliminarCertificado(int empresa, int usuario, Guid id)
    {
        var ruta = Ruta(empresa, usuario, id);
        EliminarArchivo(ruta);
        if (almacen.RutaLocalAnterior is { } anterior)
            EliminarArchivo(Path.Combine(anterior, Path.GetRelativePath(almacen.Ruta, ruta)));
    }

    private void EliminarArchivo(string ruta)
    {
        try { File.Delete(ruta); }
        catch (DirectoryNotFoundException) { }
        catch (IOException ex) { logger.LogWarning(ex, "No se pudo retirar un archivo de firma clínica anterior."); }
        catch (UnauthorizedAccessException ex) { logger.LogWarning(ex, "No se pudo retirar un archivo de firma clínica anterior."); }
    }

    private sealed record Registro(Guid? IdArchivo, byte[]? ClaveCifrada);
}

public sealed class AlmacenCertificadosClinicos
{
    private readonly Lazy<string> _ruta;
    private readonly Lazy<IDataProtectionProvider> _proteccion;

    public AlmacenCertificadosClinicos(string ambito, Func<string> resolverRuta, string? rutaLocalAnterior = null)
    {
        Ambito = ambito;
        RutaLocalAnterior = rutaLocalAnterior;
        _ruta = new(resolverRuta);
        _proteccion = new(() =>
        {
            var claves = Path.Combine(Ruta, "Claves");
            if (RutaLocalAnterior is { } anterior && Directory.Exists(Path.Combine(anterior, "Claves")))
            {
                foreach (var clave in Directory.EnumerateFiles(Path.Combine(anterior, "Claves"), "*.xml"))
                    CopiarSinReemplazar(clave, Path.Combine(claves, Path.GetFileName(clave)));
            }

            return DataProtectionProvider.Create(new DirectoryInfo(claves), opciones =>
            {
                opciones.SetApplicationName("HosvetKardex.CertificadosClinicos");
                if (OperatingSystem.IsWindows())
                    opciones.ProtectKeysWithDpapi(protectToLocalMachine: true);
            });
        });
    }

    public string Ambito { get; }
    public string? RutaLocalAnterior { get; }
    public string Ruta => _ruta.Value;
    public IDataProtectionProvider Proteccion => _proteccion.Value;

    internal void ImportarCertificadoLocal(string destino)
    {
        if (RutaLocalAnterior is { } anterior)
            CopiarSinReemplazar(Path.Combine(anterior, Path.GetRelativePath(Ruta, destino)), destino);
    }

    private static void CopiarSinReemplazar(string origen, string destino)
    {
        if (File.Exists(destino) || !File.Exists(origen)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        var temporal = $"{destino}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(origen, temporal);
            File.Move(temporal, destino);
        }
        catch (IOException) when (File.Exists(destino) || !File.Exists(origen)) { }
        finally { File.Delete(temporal); }
    }
}

public sealed class AlmacenCertificadosSinConfigurarException() : InvalidOperationException(
    "Falta configurar FirmaClinica:DirectorioCertificados con una carpeta privada y persistente en el servidor.");

internal sealed record CertificadoPersonal(byte[] Archivo, string Clave);
