using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dapper;
using Microsoft.AspNetCore.DataProtection;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public sealed record ArchivoCertificadoTutor(string NombreArchivo,string Base64);
    public sealed record CredencialCertificadoTutor(string Origen,ArchivoCertificadoTutor? Archivo,string Clave,bool Guardar,Guid? ReemplazarCertificadoId,Guid? CertificadoId=null);
    public sealed class ErrorCertificadoTutor(string codigo,string mensaje) : Exception(mensaje) { public string Codigo {get;}=codigo; }
    private sealed class CertificadoTutorGuardado
    {
        public Guid Id {get;set;}
        public byte[] Publico {get;set;}=[];
        public byte[] Contenedor {get;set;}=[];
        public string Identificacion {get;set;}="";
    }
    public Task<int?> CuentaFirmaTutorAsync(string token) => ObtenerCuentaAutorizadaAsync(token);
    private static readonly SemaphoreSlim CertTutorSchemaLock=new(1,1);
    private static bool certTutorSchema;
    private async Task AsegurarCertificadoTutorAsync()
    {
        if(certTutorSchema)return;
        await CertTutorSchemaLock.WaitAsync();
        try {
            if(certTutorSchema)return;
            await db.ExecuteAsync("""
                SET XACT_ABORT ON; BEGIN TRAN;
                DECLARE @lock int;
                EXEC @lock=sys.sp_getapplock @Resource='Vet.CertificadoTutor.v2',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
                IF @lock<0 THROW 50001,'No se pudo preparar certificados.',1;
                IF OBJECT_ID('dbo.vt_movil_certificado_tutor','U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_movil_certificado_tutor(IdAcceso int NOT NULL PRIMARY KEY,Id uniqueidentifier NOT NULL UNIQUE,
                        Contenedor varbinary(max) NOT NULL,Publico varbinary(max) NOT NULL,Identificacion nvarchar(20) NOT NULL,FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
                    CREATE TABLE dbo.vt_movil_certificado_evento(Id bigint IDENTITY PRIMARY KEY,IdAcceso int NOT NULL,IdCertificado uniqueidentifier NULL,
                        Accion varchar(20) NOT NULL,FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
                    CREATE INDEX IX_movil_cert_evento ON dbo.vt_movil_certificado_evento(IdAcceso,FechaUtc);
                END;
                COMMIT;
                """);
            certTutorSchema=true;
        } finally {CertTutorSchemaLock.Release();}
    }
    private async Task<string> IdentificacionTutorAsync(int cuenta)
    {
        var ids=(await db.QueryAsync<string>($"""
            SELECT DISTINCT LTRIM(RTRIM(ISNULL(c.pa_cedula,''))) {TutorMovilSql}
            WHERE v.IdAcceso=@cuenta AND v.Estado='A'
            """,new{cuenta})).ToList();
        if(ids.Count!=1 || ids[0].Length!=10 || !ids[0].All(char.IsAsciiDigit) || !db.ValidarCedulaRuc(ids[0]))
            throw new ErrorCertificadoTutor("MOVIL_TUTOR_IDENTIFICACION","No se pudo confirmar una cédula válida y única en las veterinarias vinculadas a tu cuenta. Solicita a la clínica verificar tus datos.");
        return ids[0];
    }
    private static string? IdentificacionCertificado(X509Certificate2 cert)
    {
        // ARCOTEL-2024-0176, perfiles X.509: OID 2.5.4.5 del sujeto.
        // Admitir la cédula histórica sin prefijo y el formato oficial IDCEC-.
        // Nunca extraer dígitos del CN, del RUC de la organización ni del serial del certificado.
        try
        {
            var reader=new AsnReader(cert.SubjectName.RawData,AsnEncodingRules.DER);
            var sec=reader.ReadSequence();
            reader.ThrowIfNotEmpty();
            string? cedula=null;
            while(sec.HasData)
            {
                var set=sec.ReadSetOf();
                while(set.HasData)
                {
                    var attr=set.ReadSequence();
                    if(attr.ReadObjectIdentifier()!="2.5.4.5")continue;
                    if(cedula is not null || !attr.HasData)return null;
                    var tag=attr.PeekTag();
                    if(tag.TagClass!=TagClass.Universal || tag.TagValue is not ((int)UniversalTagNumber.PrintableString or (int)UniversalTagNumber.UTF8String or (int)UniversalTagNumber.IA5String))return null;
                    var valor=attr.ReadCharacterString((UniversalTagNumber)tag.TagValue).Trim();
                    attr.ThrowIfNotEmpty();
                    if(valor.StartsWith("IDCEC-",StringComparison.OrdinalIgnoreCase))valor=valor[6..];
                    if(valor.Length!=10 || !valor.All(char.IsAsciiDigit))return null;
                    cedula=valor;
                }
            }
            return cedula;
        }
        catch(AsnContentException){return null;}
    }

    private static void ValidarIdentificacionCertificadoTutor(X509Certificate2 cert,string identificacion)
    {
        var cedula=IdentificacionCertificado(cert);
        if(cedula is null)
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_IDENTIFICACION_NO_RECONOCIDA","El certificado no contiene una cédula ecuatoriana reconocible en el campo de identidad del titular.");
        if(!string.Equals(cedula,identificacion,StringComparison.Ordinal))
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_TITULAR_DISTINTO","La cédula del titular del certificado no coincide con la registrada para esta cuenta.");
    }
    // Mismo criterio de compatibilidad del firmador web. No se usa PersistKeySet:
    // se dispone toda la colección al finalizar la operación.
    private static X509Certificate2Collection AbrirColeccionCertificadoTutor(byte[] bytes,string clave,ILogger log)
    {
        try
        {
            try
            {
                return X509CertificateLoader.LoadPkcs12Collection(bytes,clave,X509KeyStorageFlags.EphemeralKeySet);
            }
            catch(CryptographicException ex) when(ex is not Pkcs12LoadLimitExceededException && OperatingSystem.IsWindows() &&
                unchecked((uint)ex.HResult) is 0x80070002 or 0x80090005 or 0x80090016 or 0x80090017 or 0x80090014 or 0x80090029)
            {
                log.LogInformation("Importación efímera de certificado móvil no disponible (HRESULT {HResult:X8}); se aplica compatibilidad de firma web.",unchecked((uint)ex.HResult));
                return X509CertificateLoader.LoadPkcs12Collection(bytes,clave,X509KeyStorageFlags.MachineKeySet);
            }
        }
        catch(Pkcs12LoadLimitExceededException)
        {
            log.LogWarning("El contenedor PKCS12 móvil excede los límites de seguridad de importación.");
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_LIMITE_IMPORTACION","El certificado supera los límites seguros de importación. Solicita al proveedor el archivo original.");
        }
        catch(CryptographicException ex)
        {
            uint hr=unchecked((uint)ex.HResult);
            log.LogWarning("No se pudo importar el contenedor PKCS12 móvil (HRESULT {HResult:X8}).",hr);
            throw hr switch
            {
                0x80070056 => new ErrorCertificadoTutor("MOVIL_CERTIFICADO_CLAVE_INVALIDA","La contraseña no coincide con la del certificado seleccionado."),
                0x80070005 or 0x80090010 => new ErrorCertificadoTutor("MOVIL_CERTIFICADO_PERMISOS_SERVIDOR","El servidor no tiene permisos para abrir la clave privada del certificado."),
                _ => new ErrorCertificadoTutor("MOVIL_CERTIFICADO_IMPORTACION","No se pudo abrir el certificado. Verifica el archivo original .p12 o .pfx y su contraseña.")
            };
        }
    }

    private sealed record ResultadoConfianzaTutor(string Estado,string Codigo,string Mensaje);

    private static ResultadoConfianzaTutor ClasificarCertificadoApi(string? codigo) => codigo switch
    {
        "CERTIFICADO_VALIDO" => new("vigente","",""),
        "CERTIFICADO_VENCIDO" => new("vencido","MOVIL_CERTIFICADO_VENCIDO","El certificado ha vencido."),
        "CERTIFICADO_AUN_NO_VIGENTE" => new("no_vigente","MOVIL_CERTIFICADO_AUN_NO_VIGENTE","La fecha de inicio de vigencia del certificado todavía no ha llegado."),
        "CERTIFICADO_REVOCADO" => new("no_vigente","MOVIL_CERTIFICADO_REVOCADO","La autoridad certificadora revocó el certificado o su cadena."),
        "CADENA_NO_CONFIABLE" => new("no_verificado","MOVIL_CERTIFICADO_CADENA_NO_CONFIABLE","API Firma no pudo verificar la cadena de confianza de la autoridad emisora."),
        "REVOCACION_NO_COMPROBADA" => new("no_verificado","MOVIL_CERTIFICADO_REVOCACION_NO_COMPROBADA","API Firma no pudo consultar el estado de revocación. Intenta más tarde o contacta con soporte."),
        "CERTIFICADO_INVALIDO" => new("no_verificado","MOVIL_CERTIFICADO_INVALIDO","El certificado no está destinado a la firma personal de documentos."),
        _ => new("no_verificado","MOVIL_CERTIFICADO_API_NO_DISPONIBLE","No se pudo completar la validación en API Firma. Intenta más tarde o contacta con soporte.")
    };

    private async Task<ResultadoConfianzaTutor> ComprobarConfianzaTutorAsync(
        FirmaAltaService firma,X509Certificate2 cert,X509Certificate2Collection? extra=null)
    {
        try
        {
            var resultado=await firma.ValidarCertificadoTutorApiAsync(cert,extra);
            return ClasificarCertificadoApi(resultado.Valido?"CERTIFICADO_VALIDO":resultado.Codigo);
        }
        catch(Exception ex) when(ex is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Text.Json.JsonException or CryptographicException or NotSupportedException)
        {
            logger.LogWarning("No se pudo consultar API Firma para certificado móvil: {TipoError}",ex.GetType().Name);
            return ClasificarCertificadoApi(null);
        }
    }
    public async Task<object> EstadoCertificadoTutorAsync(int cuenta,bool seguro,FirmaAltaService firma,bool firmaHabilitada=false,Guid? certificadoRecienValidado=null)
    {
        if(!seguro)return new{version=1,gestionHabilitada=false,firmaHabilitada=false,certificado=(object?)null};
        await AsegurarCertificadoTutorAsync();
        var registro=await db.QueryFirstOrDefaultAsync<CertificadoTutorGuardado>("SELECT Id,Publico,Identificacion FROM dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta",new{cuenta});
        object? metadata=null;
        if(registro is not null)
        {
            using var cert=X509CertificateLoader.LoadCertificate(registro.Publico);
            metadata=new{id=registro.Id,titular=cert.GetNameInfo(X509NameType.SimpleName,false),identificacionEnmascarada=registro.Identificacion[..2]+"•••••••"+registro.Identificacion[^1],validoHasta=cert.NotAfter.ToUniversalTime(),estado=registro.Id==certificadoRecienValidado?"vigente":(await ComprobarConfianzaTutorAsync(firma,cert)).Estado};
        }
        return new{version=1,gestionHabilitada=true,firmaHabilitada,certificado=metadata};
    }
    private async Task ReservarIntentoCertificadoTutorAsync(int cuenta)
    {
        // El límite se reserva en SQL antes de importar el PKCS#12, incluso si falla la clave.
        var permitido=await db.ExecuteScalarAsync<int>("""
            SET XACT_ABORT ON; BEGIN TRAN;
            DECLARE @lock int,@resource nvarchar(100)=CONCAT('Vet.CertTutor.',@cuenta);
            EXEC @lock=sys.sp_getapplock @Resource=@resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
            IF @lock<0 THROW 50001,'No se pudo reservar intento.',1;
            DECLARE @ok int=0;
            IF (SELECT COUNT(*) FROM dbo.vt_movil_certificado_evento WHERE IdAcceso=@cuenta AND Accion='intento' AND FechaUtc>DATEADD(minute,-15,SYSUTCDATETIME()))<5
            BEGIN INSERT dbo.vt_movil_certificado_evento(IdAcceso,Accion) VALUES(@cuenta,'intento'); SET @ok=1; END;
            COMMIT; SELECT @ok;
            """,new{cuenta});
        if(permitido!=1)throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_LIMITE","Demasiados intentos. Espera 15 minutos.");
    }
    private async Task<X509Certificate2> ValidarCertificadoPersonalTutorAsync(FirmaAltaService firma,X509Certificate2Collection coleccion,string identificacion)
    {
        var titulares=coleccion.Cast<X509Certificate2>().Where(c=>c.HasPrivateKey).ToList();
        if(titulares.Count!=1)throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","El archivo debe contener un único certificado personal y su clave privada.");
        var cert=titulares[0];
        if(cert.Extensions.OfType<X509BasicConstraintsExtension>().Any(e=>e.CertificateAuthority) ||
            cert.Extensions.OfType<X509KeyUsageExtension>().Any(e=>(e.KeyUsages & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation))==0))
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","El certificado no está destinado a la firma personal de documentos.");
        ValidarIdentificacionCertificadoTutor(cert,identificacion);
        var confianza=await ComprobarConfianzaTutorAsync(firma,cert,coleccion);
        if(confianza.Estado!="vigente")
        {
            logger.LogWarning("Certificado móvil no verificable por API Firma: {Codigo}",confianza.Codigo);
            throw new ErrorCertificadoTutor(confianza.Codigo,confianza.Mensaje);
        }
        return cert;
    }
    public sealed record ValidacionCertificadoTutorRequest(CredencialCertificadoTutor? Credencial,bool ParaFirmar);
    public async Task<object> ValidarCertificadoTutorAsync(int cuenta,ValidacionCertificadoTutorRequest req,AlmacenCertificadosClinicos almacen,FirmaAltaService firma)
    {
        var cred=req.Credencial;
        int max=(req.ParaFirmar?1:2)*1024*1024;
        if(cred is null || string.IsNullOrEmpty(cred.Clave) || cred.Clave.Length>1024 ||
            cred.Origen is not ("nuevo" or "guardado") || cred.Guardar || cred.ReemplazarCertificadoId is not null)
            throw CertInvalido();
        await AsegurarCertificadoTutorAsync();
        await ReservarIntentoCertificadoTutorAsync(cuenta);
        var identificacion=await IdentificacionTutorAsync(cuenta);
        byte[] bytes;
        if(cred.Origen=="guardado")
        {
            if(cred.CertificadoId is null || cred.Archivo is not null)throw CertInvalido();
            var registro=await db.QueryFirstOrDefaultAsync<CertificadoTutorGuardado>("SELECT Id,Contenedor,Publico,Identificacion FROM dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta AND Id=@id",new{cuenta,id=cred.CertificadoId});
            if(registro is null || registro.Identificacion!=identificacion)throw CertCambio();
            try{bytes=almacen.Proteccion.CreateProtector("Movil.Tutor.PKCS12.v2",cuenta.ToString(),registro.Id.ToString("N")).Unprotect(registro.Contenedor);}
            catch(CryptographicException){throw CertCambio();}
        }
        else
        {
            if(cred.CertificadoId is not null || cred.Archivo is null || string.IsNullOrWhiteSpace(cred.Archivo.Base64) || cred.Archivo.Base64.Length>max*4/3+4 ||
                Path.GetExtension(cred.Archivo.NombreArchivo??"").ToLowerInvariant() is not (".p12" or ".pfx"))throw CertInvalido();
            try{bytes=Convert.FromBase64String(cred.Archivo.Base64);}catch(FormatException){throw CertInvalido();}
        }
        try
        {
            if(bytes.Length==0 || bytes.Length>max || X509Certificate2.GetCertContentType(bytes)!=X509ContentType.Pkcs12)throw CertInvalido();
            var coleccion=AbrirColeccionCertificadoTutor(bytes,cred.Clave,logger);
            try
            {
                var cert=await ValidarCertificadoPersonalTutorAsync(firma,coleccion,identificacion);
                // Solo se verifica la credencial. No firmar, guardar ni devolver clave o identificación.
                return new{estado="vigente",validoHasta=cert.NotAfter.ToUniversalTime()};
            }
            finally{foreach(var c in coleccion)c.Dispose();}
        }
        catch(CryptographicException){throw CertInvalido();}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public async Task<Guid> GuardarCertificadoTutorAsync(int cuenta,CredencialCertificadoTutor req,AlmacenCertificadosClinicos almacen,FirmaAltaService firma)
    {
        await AsegurarCertificadoTutorAsync();
        await ReservarIntentoCertificadoTutorAsync(cuenta);
        const int max=2*1024*1024;
        if(req.Origen!="nuevo" || !req.Guardar || req.Archivo is null || string.IsNullOrEmpty(req.Clave) || req.Clave.Length>1024 ||
            string.IsNullOrWhiteSpace(req.Archivo.Base64) || req.Archivo.Base64.Length>max*4/3+4 ||
            Path.GetExtension(req.Archivo.NombreArchivo??"").ToLowerInvariant() is not (".p12" or ".pfx"))
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","Selecciona un certificado .p12 o .pfx de hasta 2 MB y confirma que deseas guardarlo.");
        byte[] bytes;
        try{bytes=Convert.FromBase64String(req.Archivo.Base64);}catch(FormatException){throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","El archivo no es válido.");}
        try
        {
            if(bytes.Length is 0 or >max)throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","El archivo excede el límite permitido.");
            var identificacion=await IdentificacionTutorAsync(cuenta);
            if(X509Certificate2.GetCertContentType(bytes)!=X509ContentType.Pkcs12)throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","El archivo no es PKCS#12.");
            var coleccion=AbrirColeccionCertificadoTutor(bytes,req.Clave,logger);
            try
            {
                var cert=await ValidarCertificadoPersonalTutorAsync(firma,coleccion,identificacion);
                var id=Guid.NewGuid();
                var protegido=almacen.Proteccion.CreateProtector("Movil.Tutor.PKCS12.v2",cuenta.ToString(),id.ToString("N")).Protect(bytes);
                var publico=cert.Export(X509ContentType.Cert);
                await using var con=await db.OpenConnectionAsync();await using var tx=await con.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                var anterior=await con.QueryFirstOrDefaultAsync<Guid?>("SELECT Id FROM dbo.vt_movil_certificado_tutor WITH(UPDLOCK,HOLDLOCK) WHERE IdAcceso=@cuenta",new{cuenta},tx);
                if(anterior!=req.ReemplazarCertificadoId)throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_CAMBIO","El certificado guardado cambió. Actualiza la información.");
                await con.ExecuteAsync("""
                    DELETE dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta;
                    INSERT dbo.vt_movil_certificado_tutor(IdAcceso,Id,Contenedor,Publico,Identificacion) VALUES(@cuenta,@id,@protegido,@publico,@identificacion);
                    INSERT dbo.vt_movil_certificado_evento(IdAcceso,IdCertificado,Accion) VALUES(@cuenta,@id,'guardar');
                    """,new{cuenta,id,protegido,publico,identificacion},tx);
                await tx.CommitAsync();
                return id;
            } finally {foreach(var c in coleccion)c.Dispose();}
        } catch(CryptographicException){throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_INVALIDO","No se pudo validar o proteger el certificado.");}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public async Task<bool> EliminarCertificadoTutorAsync(int cuenta,Guid id,string token,bool confirmar)
    {
        if(!confirmar || id==Guid.Empty)return false;
        // Los tokens móviles tienen duración de siete días: requiere un login reciente para eliminar la clave.
        try{_tokenProtector.Unprotect(token,out var vence);if(vence-DateTimeOffset.UtcNow<TimeSpan.FromDays(7)-TimeSpan.FromMinutes(15))
            throw new ErrorCertificadoTutor("MOVIL_CERTIFICADO_REAUTENTICAR","Vuelve a iniciar sesión para eliminar el certificado.");}
        catch(CryptographicException){return false;}
        await AsegurarCertificadoTutorAsync();
        return await db.ExecuteScalarAsync<int>("""
            SET XACT_ABORT ON; BEGIN TRAN;
            DELETE dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta AND Id=@id;
            DECLARE @n int=@@ROWCOUNT;
            IF @n=1 INSERT dbo.vt_movil_certificado_evento(IdAcceso,IdCertificado,Accion) VALUES(@cuenta,@id,'eliminar');
            COMMIT; SELECT @n;
            """,new{cuenta,id})==1;
    }
}
