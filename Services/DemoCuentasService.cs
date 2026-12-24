using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace HosvetKardex.Web.Services;

// Las cuentas de demostración pertenecen a esta misma instalación; no son usuarios
// de las tablas clínicas ni tienen empresa, sucursal, token de API o emisor real.
public sealed class DemoCuentasService(DemoCuentaData sql, SessionStateService sesion, IEmailService correo, IDataProtectionProvider proteccion)
{
    internal const string Esquema = """
        SET XACT_ABORT ON; BEGIN TRAN;
        DECLARE @lock int;
        EXEC @lock=sp_getapplock @Resource='EForVets.DemoCuentas.V1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
        IF @lock<0 THROW 51000,'No se pudo preparar cuentas demo.',1;
        IF OBJECT_ID(N'dbo.VT_DEMO_CUENTA',N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.VT_DEMO_CUENTA(
                Id uniqueidentifier NOT NULL PRIMARY KEY,
                Nombre nvarchar(100) NOT NULL, Correo nvarchar(150) NOT NULL,
                Veterinaria nvarchar(120) NOT NULL, CreadaUtc datetimeoffset NOT NULL DEFAULT SYSDATETIMEOFFSET(),
                Estado varchar(16) NOT NULL CHECK(Estado IN ('PENDIENTE','INVITADA','ACTIVA','DESACTIVADA')),
                Dias int NOT NULL DEFAULT 7 CHECK(Dias IN (3,7,15)),
                Facturacion bit NOT NULL DEFAULT 1, Contabilidad bit NOT NULL DEFAULT 1,
                Usuario varchar(50) NULL, ClaveHash nvarchar(512) NULL,
                TokenHash char(64) NULL, TokenProtegido nvarchar(max) NULL, InvitacionVenceUtc datetimeoffset NULL, VenceUtc datetimeoffset NULL,
                SesionHash char(64) NULL, Fallos int NOT NULL DEFAULT 0, BloqueadaHastaUtc datetimeoffset NULL
            );
            CREATE INDEX IX_DEMO_CUENTA_CORREO ON dbo.VT_DEMO_CUENTA(Correo);
            CREATE UNIQUE INDEX UX_DEMO_CUENTA_USUARIO ON dbo.VT_DEMO_CUENTA(Usuario) WHERE Usuario IS NOT NULL;
            CREATE UNIQUE INDEX UX_DEMO_CUENTA_TOKEN ON dbo.VT_DEMO_CUENTA(TokenHash) WHERE TokenHash IS NOT NULL;
            CREATE UNIQUE INDEX UX_DEMO_CUENTA_SESION ON dbo.VT_DEMO_CUENTA(SesionHash) WHERE SesionHash IS NOT NULL;
        END;
        IF COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'DuracionMinutos') IS NULL
            ALTER TABLE dbo.VT_DEMO_CUENTA ADD DuracionMinutos int NULL CONSTRAINT CK_DEMO_DURACION_MINUTOS CHECK(DuracionMinutos BETWEEN 1 AND 44639);
        IF COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'VistasJson') IS NULL
            ALTER TABLE dbo.VT_DEMO_CUENTA ADD VistasJson nvarchar(max) NULL CONSTRAINT CK_DEMO_VISTAS_JSON CHECK(VistasJson IS NULL OR ISJSON(VistasJson)=1);
        IF COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'TokenProtegido') IS NULL
            ALTER TABLE dbo.VT_DEMO_CUENTA ADD TokenProtegido nvarchar(max) NULL;
        COMMIT;
        """;
    private async Task AsegurarAsync()
    {
        if (await sql.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.VT_DEMO_CUENTA',N'U') IS NULL OR COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'DuracionMinutos') IS NULL OR COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'VistasJson') IS NULL OR COL_LENGTH(N'dbo.VT_DEMO_CUENTA',N'TokenProtegido') IS NULL THEN 0 ELSE 1 END") == 0)
            await sql.ExecuteAsync(Esquema);
    }
    private async Task AutorizarAsync()
    {
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
        await AsegurarAsync();
    }
    private IDataProtector Protector(Guid id) => proteccion.CreateProtector("EForVets.DemoInvitacion.v1", id.ToString("N"));
    private static string Token()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static bool TokenValido(string token)=>token.Length==64 && token.All(Uri.IsHexDigit);
    private static void ValidarDatos(ref string nombre,ref string email,ref string veterinaria)
    {
        nombre=nombre.Trim();email=email.Trim().ToLowerInvariant();veterinaria=veterinaria.Trim();
        if(nombre.Length is <2 or >100 || veterinaria.Length is <2 or >120 || email.Length>150 ||
            !MailAddress.TryCreate(email,out var direccion) || direccion.Address!=email)
            throw new InvalidOperationException("Completa los datos con un correo válido.");
    }
    public async Task SolicitarAsync(string nombre,string correo,string veterinaria)
    {
        ValidarDatos(ref nombre,ref correo,ref veterinaria);
        await AsegurarAsync();
        await sql.ExecuteAsync("""
            SET XACT_ABORT ON; BEGIN TRAN;
            IF NOT EXISTS(SELECT 1 FROM dbo.VT_DEMO_CUENTA WITH(UPDLOCK,HOLDLOCK)
                WHERE Correo=@Correo AND (Estado='PENDIENTE' OR (Estado='INVITADA' AND InvitacionVenceUtc>SYSUTCDATETIME()) OR (Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME())))
                INSERT dbo.VT_DEMO_CUENTA(Id,Nombre,Correo,Veterinaria,Estado) VALUES(NEWID(),@Nombre,@Correo,@Veterinaria,'PENDIENTE');
            COMMIT;
            """,new{Nombre=nombre,Correo=correo,Veterinaria=veterinaria});
    }
    public async Task<IReadOnlyList<SolicitudDemo>> ListarAsync()
    {
        await AutorizarAsync();
        return (await sql.QueryAsync<SolicitudDemo>("""
            SELECT Id,Nombre,Correo,Veterinaria,Dias,DuracionMinutos,VistasJson,Facturacion,Contabilidad,Usuario,VenceUtc,InvitacionVenceUtc,
                CASE WHEN Estado='INVITADA' AND TokenProtegido IS NOT NULL AND InvitacionVenceUtc>SYSUTCDATETIME() THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END InvitacionRecuperable,
                CASE WHEN Estado='ACTIVA' AND VenceUtc<=SYSUTCDATETIME() THEN 'VENCIDA'
                     WHEN Estado='INVITADA' AND InvitacionVenceUtc<=SYSUTCDATETIME() THEN 'INVITACIÓN VENCIDA' ELSE Estado END Estado
            FROM dbo.VT_DEMO_CUENTA ORDER BY CreadaUtc DESC
            """)).ToList();
    }
    private static void ValidarDuracion(int minutos)
    {if(minutos is <1 or >44639) throw new InvalidOperationException("Selecciona una duración entre 1 minuto y 30 días, 23 horas y 59 minutos.");}
    private static string? NormalizarUsuario(string? usuario)
    {
        if(string.IsNullOrWhiteSpace(usuario)) return null;
        usuario=usuario.Trim().ToLowerInvariant();
        if(usuario.Length is <3 or >50 || usuario.StartsWith("demo-") || usuario.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '.' or '_' or '-')))
            throw new InvalidOperationException("El nombre de usuario debe tener 3 a 50 caracteres: letras, números, punto, guion o guion bajo (sin el prefijo demo-).");
        return usuario;
    }
    public async Task<(Guid Id,string Token)> CrearAsync(string nombre,string correo,string veterinaria,int minutos,IEnumerable<string> vistas,IEnumerable<string>? excluidas=null,string? nombreUsuario=null)
    {
        await AutorizarAsync();ValidarDatos(ref nombre,ref correo,ref veterinaria);ValidarDuracion(minutos);var vistasJson=DemoCatalogoVistas.SerializarSeleccion(vistas,excluidas);
        var id=Guid.NewGuid();var token=Token();var usuario=NormalizarUsuario(nombreUsuario);
        await sql.ExecuteAsync("""
            SET XACT_ABORT ON; BEGIN TRAN;
            IF EXISTS(SELECT 1 FROM dbo.VT_DEMO_CUENTA WITH(UPDLOCK,HOLDLOCK)
                WHERE Correo=@Correo AND (Estado='PENDIENTE' OR (Estado='INVITADA' AND InvitacionVenceUtc>SYSUTCDATETIME()) OR (Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME())))
                THROW 51000,'Ya existe una cuenta o solicitud vigente para este correo.',1;
            IF @Usuario IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.VT_DEMO_CUENTA WITH(UPDLOCK,HOLDLOCK) WHERE Usuario=@Usuario)
                THROW 51000,'Ese nombre de usuario ya está registrado en otra cuenta demo.',1;
            INSERT dbo.VT_DEMO_CUENTA(Id,Nombre,Correo,Veterinaria,Estado,Dias,DuracionMinutos,VistasJson,Facturacion,Contabilidad,Usuario,TokenHash,TokenProtegido,InvitacionVenceUtc)
                VALUES(@Id,@Nombre,@Correo,@Veterinaria,'INVITADA',7,@Minutos,@VistasJson,0,0,@Usuario,@Hash,@Protegido,DATEADD(hour,48,SYSUTCDATETIME()));
            COMMIT;
            """,new{Id=id,Nombre=nombre,Correo=correo,Veterinaria=veterinaria,Minutos=minutos,VistasJson=vistasJson,Usuario=usuario,Hash=Hash(token),Protegido=Protector(id).Protect(token)});
        return (id,token);
    }
    public async Task<string> AprobarAsync(Guid id,int minutos,IEnumerable<string> vistas,IEnumerable<string>? excluidas=null)
    {
        await AutorizarAsync();ValidarDuracion(minutos);var vistasJson=DemoCatalogoVistas.SerializarSeleccion(vistas,excluidas);
        var token=Token();
        var n=await sql.ExecuteAsync("""
            UPDATE dbo.VT_DEMO_CUENTA SET Estado='INVITADA',DuracionMinutos=@Minutos,VistasJson=@VistasJson,Facturacion=0,Contabilidad=0,
            Usuario=NULL,TokenHash=@Hash,TokenProtegido=@Protegido,InvitacionVenceUtc=DATEADD(hour,48,SYSUTCDATETIME()) WHERE Id=@Id AND Estado='PENDIENTE';
            """,new{Id=id,Minutos=minutos,VistasJson=vistasJson,Hash=Hash(token),Protegido=Protector(id).Protect(token)});
        if(n!=1)throw new InvalidOperationException("La solicitud ya no está pendiente.");return token;
    }
    public async Task ActualizarAsync(Guid id,int minutos,IEnumerable<string> vistas,IEnumerable<string>? excluidas=null)
    {
        await AutorizarAsync();ValidarDuracion(minutos);
        var vistasJson=DemoCatalogoVistas.SerializarSeleccion(vistas,excluidas);
        var n=await sql.ExecuteAsync("""
            UPDATE dbo.VT_DEMO_CUENTA
            SET VenceUtc=CASE WHEN Estado='ACTIVA' AND VenceUtc IS NOT NULL THEN DATEADD(minute,@Minutos-COALESCE(DuracionMinutos,Dias*1440),VenceUtc) ELSE VenceUtc END,
                DuracionMinutos=@Minutos,VistasJson=@VistasJson,Facturacion=0,Contabilidad=0
            WHERE Id=@Id AND (Estado='INVITADA' OR (Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME()))
            """,new{Id=id,Minutos=minutos,VistasJson=vistasJson});
        if(n!=1)throw new InvalidOperationException("Solo se pueden configurar invitaciones y cuentas activas.");
    }
    private sealed class InvitacionGuardada
    {
        public string TokenProtegido { get; set; } = "";
        public string TokenHash { get; set; } = "";
    }

    public async Task<string> ObtenerInvitacionAsync(Guid id)
    {
        await AutorizarAsync();
        var invitacion = await sql.QueryFirstOrDefaultAsync<InvitacionGuardada>("""
            SELECT TokenProtegido,TokenHash FROM dbo.VT_DEMO_CUENTA
            WHERE Id=@Id AND Estado='INVITADA' AND InvitacionVenceUtc>SYSUTCDATETIME()
              AND TokenProtegido IS NOT NULL AND TokenHash IS NOT NULL
            """, new { Id=id });
        if (invitacion is null) throw new InvalidOperationException("Esta invitación no se puede recuperar. Si aún no se ha activado, puedes generar una nueva desde la tabla.");
        string token;
        try { token = Protector(id).Unprotect(invitacion.TokenProtegido); }
        catch (CryptographicException) { throw new InvalidOperationException("No se pudo recuperar el enlace guardado. Puedes renovar la invitación desde la tabla."); }
        if (!TokenValido(token) || !string.Equals(Hash(token), invitacion.TokenHash.Trim(), StringComparison.Ordinal))
            throw new InvalidOperationException("La invitación ya no coincide con el enlace guardado. Puedes renovarla desde la tabla.");
        return token;
    }
    public async Task<string> RenovarInvitacionAsync(Guid id)
    {
        await AutorizarAsync();var token=Token();
        var n=await sql.ExecuteAsync("""
            UPDATE dbo.VT_DEMO_CUENTA SET TokenHash=@Hash,TokenProtegido=@Protegido,InvitacionVenceUtc=DATEADD(hour,48,SYSUTCDATETIME()) WHERE Id=@Id AND Estado='INVITADA'
            """,new{Id=id,Hash=Hash(token),Protegido=Protector(id).Protect(token)});
        if(n!=1)throw new InvalidOperationException("Solo se puede renovar una invitación sin activar.");return token;
    }
    public async Task DesactivarAsync(Guid id)
    {
        await AutorizarAsync();
        await sql.ExecuteAsync("UPDATE dbo.VT_DEMO_CUENTA SET Estado='DESACTIVADA',TokenHash=NULL,TokenProtegido=NULL,SesionHash=NULL WHERE Id=@Id",new{Id=id});
    }
    public async Task EnviarInvitacionAsync(Guid id,string token,string url)
    {
        await AutorizarAsync();
        if(!TokenValido(token))throw new InvalidOperationException("Invitación inválida.");
        var d=await sql.QueryFirstOrDefaultAsync<SolicitudDemo>("""
            SELECT Id,Nombre,Correo,Veterinaria FROM dbo.VT_DEMO_CUENTA WHERE Id=@Id AND TokenHash=@Hash AND Estado='INVITADA' AND InvitacionVenceUtc>SYSUTCDATETIME()
            """,new{Id=id,Hash=Hash(token)});
        if(d is null)throw new InvalidOperationException("Invitación vencida.");
        var enlace = System.Net.WebUtility.HtmlEncode(url);
        await correo.EnviarAsync(d.Correo,"Tu demostración de e-ForVets",
            $"""
            <div style="background:#edf5ff;padding:24px;font-family:Arial,sans-serif;color:#082858">
              <div style="max-width:560px;margin:auto;background:#fff;border-radius:16px;overflow:hidden;border:1px solid #dce8f4">
                <div style="background:#06437f;color:white;padding:24px"><strong style="font-size:24px">e-ForVets</strong><br>Gestión veterinaria</div>
                <div style="padding:28px"><h2 style="margin-top:0">Tu demo está lista</h2>
                  <p>Activa tu cuenta y crea una contraseña para explorar las funciones habilitadas con datos de prueba.</p>
                  <p style="margin:28px 0"><a href="{enlace}" style="display:inline-block;background:#006d98;color:white;padding:14px 24px;border-radius:10px;text-decoration:none;font-weight:bold">Activar mi demo</a></p>
                  <p style="font-size:14px;color:#64728b">El enlace vence en 48 horas y solo se puede utilizar una vez. Si no solicitaste este acceso, puedes ignorar este mensaje.</p>
                </div>
              </div>
            </div>
            """);
    }
    public async Task<string?> ActivarAsync(string token,string clave)
    {
        if(!TokenValido(token)||clave.Length is <12 or >128)throw new InvalidOperationException("Enlace inválido o contraseña menor de 12 caracteres.");
        await AsegurarAsync();
        var hash=new PasswordHasher<string>().HashPassword("",clave);
        return await sql.ExecuteScalarAsync<string>("""
            SET XACT_ABORT ON;
            UPDATE dbo.VT_DEMO_CUENTA SET Estado='ACTIVA',ClaveHash=@Clave,VenceUtc=DATEADD(minute,COALESCE(DuracionMinutos,Dias*1440),SYSUTCDATETIME()),TokenHash=NULL,TokenProtegido=NULL
            OUTPUT CASE WHEN INSERTED.Usuario IS NULL OR INSERTED.Usuario LIKE 'demo-%' THEN INSERTED.Correo ELSE INSERTED.Usuario END WHERE Estado='INVITADA' AND TokenHash=@Token AND InvitacionVenceUtc>SYSUTCDATETIME();
            """,new{Token=Hash(token),Clave=hash});
    }
    private sealed class ClaveCuenta {public Guid Id{get;set;} public string ClaveHash{get;set;}="";}
    public async Task<string?> IngresarAsync(string usuario,string clave,Guid? cuenta=null)
    {
        usuario=usuario.Trim().ToLowerInvariant();
        if(usuario.Length is <1 or >150||clave.Length is <12 or >128)return null;
        await AsegurarAsync();
        var coincidencias=(await sql.QueryAsync<ClaveCuenta>("""
            SELECT TOP(2) Id,ClaveHash FROM dbo.VT_DEMO_CUENTA WHERE ((@EsCorreo=1 AND Correo=@Usuario) OR (@EsCorreo=0 AND Usuario=@Usuario)) AND Estado='ACTIVA'
            AND VenceUtc>SYSUTCDATETIME() AND (BloqueadaHastaUtc IS NULL OR BloqueadaHastaUtc<=SYSUTCDATETIME())
            AND (@Cuenta IS NULL OR Id=@Cuenta)
            """,new{Usuario=usuario,EsCorreo=usuario.Contains('@'),Cuenta=cuenta})).ToList();
        if(coincidencias.Count!=1)return null;
        var d=coincidencias[0];
        var valido=new PasswordHasher<string>().VerifyHashedPassword("",d.ClaveHash,clave)!=PasswordVerificationResult.Failed;
        if(!valido)
        {
            await sql.ExecuteAsync("""
                UPDATE dbo.VT_DEMO_CUENTA SET Fallos=CASE WHEN Fallos>=4 THEN 0 ELSE Fallos+1 END,
                BloqueadaHastaUtc=CASE WHEN Fallos>=4 THEN DATEADD(minute,15,SYSUTCDATETIME()) ELSE BloqueadaHastaUtc END
                WHERE Id=@Id AND Estado='ACTIVA'
                """,new{d.Id});return null;
        }
        var token=Token();
        return await sql.ExecuteAsync("""
            UPDATE dbo.VT_DEMO_CUENTA SET SesionHash=@Hash,Fallos=0,BloqueadaHastaUtc=NULL
            WHERE Id=@Id AND Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME() AND (BloqueadaHastaUtc IS NULL OR BloqueadaHastaUtc<=SYSUTCDATETIME())
            """,new{d.Id,Hash=Hash(token)})==1?token:null;
    }
    internal async Task<SolicitudDemo?> SesionAsync(string token)
    {
        if(!TokenValido(token))return null;
        await AsegurarAsync();
        return await sql.QueryFirstOrDefaultAsync<SolicitudDemo>("""
            SELECT Id,Nombre,Correo,Veterinaria,Dias,DuracionMinutos,VistasJson,Facturacion,Contabilidad,Usuario,VenceUtc FROM dbo.VT_DEMO_CUENTA
            WHERE SesionHash=@Hash AND Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME()
            """,new{Hash=Hash(token)});
    }
    internal async Task SalirAsync(string token)
    {if(TokenValido(token))await sql.ExecuteAsync("UPDATE dbo.VT_DEMO_CUENTA SET SesionHash=NULL WHERE SesionHash=@Hash",new{Hash=Hash(token)});}
}

public sealed class DemoSesionService(DemoCuentasService cuentas,ProtectedSessionStorage storage)
{
    private const string Key="eforvets.demo.cuenta";
    private string? _token;
    private readonly SemaphoreSlim _restauracion = new(1,1);
    public SolicitudDemo? Cuenta {get;private set;}
    public bool TieneSesion=>_token is not null;
    public async Task<bool> IngresarAsync(string usuario,string clave,Guid? cuenta=null)
    {
        _token=await cuentas.IngresarAsync(usuario,clave,cuenta);
        if(_token is null)return false;
        Cuenta=await cuentas.SesionAsync(_token);
        if(Cuenta is null)return false;
        await storage.SetAsync(Key,_token);return true;
    }
    public async Task<bool> RestaurarAsync()
    {
        await _restauracion.WaitAsync();
        try
        {
            if(_token is null){var r=await storage.GetAsync<string>(Key);_token=r.Success?r.Value:null;}
            var token=_token;
            var cuenta=token is null?null:await cuentas.SesionAsync(token);
            if(_token!=token)return false;
            Cuenta=cuenta;
            return Cuenta is not null;
        }
        catch(System.Security.Cryptography.CryptographicException){_token=null;Cuenta=null;return false;}
        catch{Cuenta=null;return false;}
        finally{_restauracion.Release();}
    }
    public async Task SalirAsync()
    {
        if(_token is not null)await cuentas.SalirAsync(_token);
        _token=null;Cuenta=null;await storage.DeleteAsync(Key);
    }
}

public sealed class DemoCuentaCircuitHandler(DemoSesionService sesion,NavigationManager nav,DemoAislamiento aislamiento):CircuitHandler
{
    public override Func<CircuitInboundActivityContext,Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext,Task> next)
        => async context =>
        {
            var path=new Uri(nav.Uri).AbsolutePath;
            if(sesion.TieneSesion && (path.Equals("/demo",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/demo/",StringComparison.OrdinalIgnoreCase)) &&
                !await sesion.RestaurarAsync())
            {nav.NavigateTo("/demo-finalizada",forceLoad:true);return;}
            if(sesion.TieneSesion && (path.Equals("/demo",StringComparison.OrdinalIgnoreCase)||path.StartsWith("/demo/",StringComparison.OrdinalIgnoreCase)) &&
                (DemoCatalogoVistas.IdRuta(path) is not { } id || sesion.Cuenta?.VistasPermitidas.Contains(id)!=true))
            {nav.NavigateTo("/demo/dashboard",replace:true);return;}
            if (aislamiento.Activo || DemoAislamiento.EsRuta(path))
                await aislamiento.EjecutarAsync(() => next(context));
            else await next(context);
        };
}

