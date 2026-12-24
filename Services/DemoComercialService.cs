using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Simetric.Services.EContax;
using Simetric.DTOs.EContax;

namespace HosvetKardex.Web.Services;

public sealed class SolicitudDemo
{
    public Guid Id { get; set; }
    public string Nombre { get; set; } = "";
    public string Correo { get; set; } = "";
    public string Veterinaria { get; set; } = "";
    public string Estado { get; set; } = "";
    public int Dias { get; set; }
    public int? DuracionMinutos { get; set; }
    public string? VistasJson { get; set; }
    public int Minutos => DuracionMinutos ?? Dias*1440;
    private HashSet<string>? _vistasPermitidas;
    public HashSet<string> VistasPermitidas => _vistasPermitidas ??= DemoCatalogoVistas.Resolver(this);
    public bool Facturacion { get; set; }
    public bool Contabilidad { get; set; }
    public string? Usuario { get; set; }
    public DateTimeOffset? VenceUtc { get; set; }
    public DateTimeOffset? InvitacionVenceUtc { get; set; }
    public bool InvitacionRecuperable { get; set; }
    public int? IdUsuario { get; set; }
}

public sealed class DemoComercialService(ISqlDataService sql, SessionStateService sesion,
    DemoComercialEntorno entorno, EContaxOrganizacionService organizacion, IConfiguration config,
    ILogger<EmailService> correoLogger)
{
    private void ValidarEntorno()
    {
        if (!entorno.Activo) throw new InvalidOperationException("La instalación demo no está habilitada.");
    }
    private async Task AutorizarAsync()
    {
        ValidarEntorno();
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
    }
    public async Task SolicitarAsync(string nombre, string correo, string veterinaria)
    {
        ValidarEntorno();
        nombre=nombre.Trim(); correo=correo.Trim().ToLowerInvariant(); veterinaria=veterinaria.Trim();
        if (nombre.Length is < 2 or > 100 || veterinaria.Length is < 2 or > 120 || correo.Length>150 ||
            !MailAddress.TryCreate(correo,out var email) || email.Address!=correo)
            throw new InvalidOperationException("Completa los datos con un correo válido.");
        // Only one open request per email, even on concurrent submissions.
        await sql.ExecuteAsync("""
            SET XACT_ABORT ON; BEGIN TRAN;
            IF NOT EXISTS (SELECT 1 FROM dbo.VT_DEMO_SOLICITUD WITH(UPDLOCK,HOLDLOCK)
                WHERE Correo=@Correo AND (Estado='PENDIENTE' OR (Estado='INVITADA' AND InvitacionVenceUtc>SYSUTCDATETIME())
                    OR (Estado='ACTIVA' AND VenceUtc>SYSUTCDATETIME())))
                INSERT dbo.VT_DEMO_SOLICITUD(Id,Nombre,Correo,Veterinaria,Estado)
                VALUES(NEWID(),@Nombre,@Correo,@Veterinaria,'PENDIENTE');
            COMMIT;
            """,new { Nombre=nombre, Correo=correo, Veterinaria=veterinaria });
    }
    public async Task<IReadOnlyList<SolicitudDemo>> ListarAsync()
    {
        await AutorizarAsync();
        return (await sql.QueryAsync<SolicitudDemo>("""
            SELECT Id,Nombre,Correo,Veterinaria,Dias,Facturacion,Contabilidad,Usuario,IdUsuario,VenceUtc,
                CASE WHEN Estado='ACTIVA' AND VenceUtc<=SYSUTCDATETIME() THEN 'VENCIDA'
                     WHEN Estado='INVITADA' AND InvitacionVenceUtc<=SYSUTCDATETIME() THEN 'INVITACIÓN VENCIDA'
                     ELSE Estado END Estado
            FROM dbo.VT_DEMO_SOLICITUD ORDER BY CreadaUtc DESC
            """)).ToList();
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public async Task<string> AprobarAsync(Guid id,int dias,bool facturacion,bool contabilidad)
    {
        await AutorizarAsync();
        if (dias is not (3 or 7 or 15)) throw new InvalidOperationException("Selecciona 3, 7 o 15 días.");
        if (contabilidad) facturacion=true;
        var solicitud=await sql.QueryFirstOrDefaultAsync<SolicitudDemo>(
            "SELECT Id,Nombre,Correo,Veterinaria,Estado FROM dbo.VT_DEMO_SOLICITUD WHERE Id=@Id",new {Id=id});
        if(solicitud?.Estado!="PENDIENTE") throw new InvalidOperationException("La solicitud ya no está pendiente.");
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var usuario="demo-"+id.ToString("N")[..16];
        var hashBloqueado=SuperadministracionService.CrearHashClave(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        // Reuse existing transactional company/matrix provisioning. All rows are synthetic.
        await organizacion.CrearEmpresaAsync(new EContaxEmpresaCreateDto { Nombre="Clínica Demo "+id.ToString("N")[..8].ToUpperInvariant() },
            async (context,empresa) =>
            {
                await context.Database.ExecuteSqlRawAsync(AltaSql,
                    new SqlParameter("@id",id),new SqlParameter("@empresa",empresa),new SqlParameter("@dias",dias),
                    new SqlParameter("@facturacion",facturacion),new SqlParameter("@contabilidad",contabilidad),
                    new SqlParameter("@usuario",usuario),new SqlParameter("@hash",hashBloqueado),new SqlParameter("@token",Hash(token)));
            });
        return entorno.Enlace("activar-demo?token="+token)!;
    }

    public async Task<string> RenovarInvitacionAsync(Guid id)
    {
        await AutorizarAsync();
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var n=await sql.ExecuteAsync("""
            UPDATE dbo.VT_DEMO_SOLICITUD SET TokenHash=@Hash,InvitacionVenceUtc=DATEADD(hour,48,SYSUTCDATETIME())
            WHERE Id=@Id AND Estado='INVITADA';
            """,new {Id=id,Hash=Hash(token)});
        if(n!=1) throw new InvalidOperationException("Solo se puede renovar una invitación sin activar.");
        return entorno.Enlace("activar-demo?token="+token)!;
    }

    // Only the administrator's explicit invitation action may send mail. It uses a
    // separate SMTP section; the ordinary patient/document email senders are blocked.
    public async Task EnviarInvitacionAsync(Guid id,string url)
    {
        await AutorizarAsync();
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || entorno.Url is null ||
            uri.GetLeftPart(UriPartial.Authority)!=entorno.Url.GetLeftPart(UriPartial.Authority) ||
            uri.AbsolutePath!="/activar-demo" || !uri.Query.StartsWith("?token=",StringComparison.Ordinal))
            throw new InvalidOperationException("Enlace de invitación inválido.");
        var token=Uri.UnescapeDataString(uri.Query["?token=".Length..]);
        var solicitud=await sql.QueryFirstOrDefaultAsync<SolicitudDemo>("""
            SELECT Id,Nombre,Correo,Veterinaria FROM dbo.VT_DEMO_SOLICITUD
            WHERE Id=@Id AND Estado='INVITADA' AND TokenHash=@Hash AND InvitacionVenceUtc>SYSUTCDATETIME()
            """,new {Id=id,Hash=Hash(token)});
        if(solicitud is null) throw new InvalidOperationException("Invitación no válida.");
        var opciones=config.GetSection("DemoComercial:InvitacionesSmtp").Get<SmtpOptions>();
        if(opciones is null || string.IsNullOrWhiteSpace(opciones.Usuario) || string.IsNullOrWhiteSpace(opciones.Password))
            throw new InvalidOperationException("Configura el SMTP exclusivo de invitaciones o comparte el enlace manualmente.");
        var remitente=new EmailService(Options.Create(opciones),correoLogger);
        await remitente.EnviarAsync(solicitud.Correo,"Tu demostración de e-ForVets",
            "<p>Tu acceso de prueba está listo. Activa tu cuenta y establece tu contraseña:</p><p><a href='"+System.Net.WebUtility.HtmlEncode(url)+"'>Activar demo</a></p><p>El enlace vence en 48 horas y solo se puede utilizar una vez.</p>");
    }

    public async Task<string?> ActivarAsync(string token,string clave)
    {
        ValidarEntorno();
        if(token.Length!=64 || !token.All(Uri.IsHexDigit) || clave.Length is < 12 or > 128)
            throw new InvalidOperationException("El enlace o contraseña no son válidos. Usa al menos 12 caracteres.");
        var hash=new PasswordHasher<string>().HashPassword("",clave);
        return await sql.ExecuteScalarAsync<string>("""
            SET XACT_ABORT ON; BEGIN TRAN;
            DECLARE @usuario int,@login varchar(50);
            SELECT @usuario=IdUsuario,@login=Usuario FROM dbo.VT_DEMO_SOLICITUD WITH(UPDLOCK,HOLDLOCK)
            WHERE Estado='INVITADA' AND TokenHash=@Token AND InvitacionVenceUtc>SYSUTCDATETIME();
            IF @usuario IS NULL BEGIN ROLLBACK; SELECT CAST(NULL AS varchar(50)); RETURN; END;
            UPDATE dbo.vt_usuarios SET user_estado='A',user_clave_segura=@Hash WHERE user_numero=@usuario;
            IF @@ROWCOUNT<>1 THROW 51000,'Cuenta demo no disponible.',1;
            UPDATE dbo.VT_DEMO_SOLICITUD SET Estado='ACTIVA',VenceUtc=DATEADD(day,Dias,SYSUTCDATETIME()),TokenHash=NULL WHERE IdUsuario=@usuario;
            COMMIT; SELECT @login;
            """,new {Token=Hash(token),Hash=hash});
    }

    public async Task DesactivarAsync(Guid id)
    {
        await AutorizarAsync();
        var usuario=await sql.ExecuteScalarAsync<int?>("""
            SET XACT_ABORT ON; BEGIN TRAN;
            DECLARE @u int;
            SELECT @u=IdUsuario FROM dbo.VT_DEMO_SOLICITUD WITH(UPDLOCK,HOLDLOCK) WHERE Id=@Id;
            UPDATE dbo.VT_DEMO_SOLICITUD SET Estado='DESACTIVADA',TokenHash=NULL WHERE Id=@Id;
            UPDATE dbo.vt_usuarios SET user_estado='I' WHERE user_numero=@u;
            COMMIT; SELECT @u;
            """, new {Id=id});
        if(usuario.HasValue) sesion.RevokeUser(usuario.Value);
    }

    // Run only inside isolated demo database and the organization service's transaction.
    private const string AltaSql = """
        IF NOT EXISTS(SELECT 1 FROM dbo.VT_DEMO_SOLICITUD WITH(UPDLOCK,HOLDLOCK) WHERE Id=@id AND Estado='PENDIENTE')
            THROW 51000,'Solicitud no disponible.',1;
        DECLARE @localidad int,@titular int;
        SELECT @localidad=CONVERT(int,l.loc_id),@titular=e.IdTitular FROM dbo.vt_localidades l JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa
        WHERE l.idEmpresa=@empresa AND l.idSucursal=1 AND e.estado=1;
        IF @localidad IS NULL OR @titular IS NULL THROW 51000,'No se pudo aprovisionar la matriz.',1;
        INSERT dbo.vt_usuarios(user_nombre,user_login,user_clave,user_clave_segura,user_iniciales,user_email,
            user_celular,user_convensional,user_cedula,user_tipouser_numero,user_esp_numero,user_tipomedico,
            user_observaciones,user_estado,user_fechacambio,idEmpresa,idUsuarioFacturacion,user_login_solo)
        VALUES('Administrador Demo',@usuario,'',@hash,'DM',CONCAT(@usuario,'@demo.invalid'),'','','',1,0,'N','','I',GETDATE(),@empresa,@titular,1);
        DECLARE @u int=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_usuarioLocalidades(ul_idUsuario,ul_idLocalidad,ul_estado) VALUES(@u,@localidad,'A');

        INSERT dbo.vt_clientes(pa_nombres,pa_apellidos,pa_cedula,pa_email,pa_direccion,pa_fechaingreso,pa_estado,pa_folioEmpresa,idEmpresa,pa_tipopersona)
          VALUES('Ana','Ejemplo',CONCAT('DEMO-',@empresa,'-1'),'tutor1@demo.invalid','Dirección ficticia',GETDATE(),'A',1,@empresa,'NATURAL');
        DECLARE @tutor int=CONVERT(int,SCOPE_IDENTITY());
        DECLARE @especie int,@raza int,@color int;
        INSERT dbo.vt_especie(especie_descripcion,especie_estado,idEmpresa) VALUES('Canino','A',@empresa);
        SET @especie=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_razas(des_raza,id_especie,estado,idEmpresa) VALUES('Mestizo',@especie,'A',@empresa);
        SET @raza=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_color(color,estado,idEmpresa) VALUES('Marrón','A',@empresa);
        SET @color=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_pacientes(mas_idcliente,mas_nombre,mas_sexo,mas_castrado,mas_especie,mas_raza,mas_color,mas_estado,
            mas_fechaingreso,mas_fechanace,mas_origen,mas_observacion,mas_folioEmpresa,idEmpresa,fallecido,mas_colortriaje)
        VALUES(@tutor,'Luna','H','N',@especie,@raza,@color,'A',GETDATE(),DATEADD(year,-3,GETDATE()),'M',
            'Paciente ficticio de demostración',1,@empresa,0,'green');
        DECLARE @nhcl int=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_especialidades(es_descripcion,es_estado,idEmpresa) VALUES('Medicina general','A',@empresa);
        DECLARE @especialidad int=CONVERT(int,SCOPE_IDENTITY());
        UPDATE dbo.vt_usuarios SET user_esp_numero=@especialidad WHERE user_numero=@u;
        INSERT dbo.vt_ordenAtencion(ordenAten_nombre,ordenAten_idcliente,ordenAten_nhcl,ordenAten_idMedico,
            ordenAten_estado,ordenAten_fecha,ordenAten_esp_numero,ordenAten_idlocalidad,ordenAten_hora,ordenAten_IdUsuario,
            ordenAten_etapa,ordenAten_tipoConsulta,ordenAten_modalidad,idEmpresa,ordenAten_folioEmpresa)
        VALUES('Ana Ejemplo',@tutor,@nhcl,@u,'A',DATEADD(day,-7,GETDATE()),@especialidad,@localidad,'09:00',@u,
            'PROCESADO',1,'PRESENCIAL',@empresa,1);
        DECLARE @orden int=CONVERT(int,SCOPE_IDENTITY());
        INSERT dbo.vt_fichamedica(med_nhcl,med_orden,med_fecha,med_iduser,med_cliente,med_localidad,med_motivo,
            med_anamnesis,peso,temperatura,med_estado,idEmpresa)
        VALUES(@nhcl,@orden,DATEADD(day,-7,GETDATE()),@u,@tutor,@localidad,'Control preventivo de ejemplo',
            'Paciente ficticio. Registro de demostración.',12.5,38.5,'A',@empresa);
        INSERT dbo.vt_citas(ci_nombre,ci_nombremas,ci_fecha,ci_hora,ci_localidad,ci_nhcl,ci_usuario,ci_cli_id,
            ci_estado,ci_estadocita,ci_tipoConsulta,ci_observacion,idEmpresa,ci_folioEmpresa)
        VALUES('Ana Ejemplo','Luna',DATEADD(day,1,CONVERT(date,GETDATE())),'10:00',@localidad,@nhcl,@u,@tutor,'A','N','1','Cita ficticia',@empresa,1);

        IF @facturacion=1
        BEGIN
            INSERT dbo.EMISOR(razonSocial,RUC,nomComercial,dirEstablecimiento,codEstablecimiento,codPuntoEmision,
                llevaContabilidad,tipoEmision,TIPO_AMBIENTE,DIRECCION_MATRIZ,idEmpresa,idSucursal,id_usuario,ESTADO,es_emisor_sistema)
            VALUES('CLINICA DEMO - NO VALIDO','0000000000000','Clínica Demo','Dirección ficticia','001','001',
                'SI','1','1','Dirección ficticia',@empresa,1,@titular,1,0);
            INSERT dbo.CAJA(numCaja,nombreCaja,idUsuario,idEmpresa,idSucursal,serieFactura,serieGuia,serieNotasCred,estado,
                secuenciaFacturaInicializada,ultimoSecuencialFactura)
            VALUES(1,'Caja Demo',@titular,@empresa,1,'001-001','001-001','001-001',1,1,0);
            INSERT dbo.PRODUCTOTIPO(DESCRIPCION,ESTADO,IDEMPRESA,IDUSUARIO) VALUES('Servicios',1,@empresa,@titular);
            DECLARE @tipoServicio int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.PRODUCTO(CODIGO_PRINCIPAL,NOMBRE,VALOR_UNITARIO,TIPO_PRODUCTO,CODIGOIMPUESTO,PORCENTAJEIMPUESTO,
                IDUSUARIO,IDEMPRESA,IDSUCURSAL,ESTADO,FACTURABLE,INVENTARIO)
            VALUES('DEMO-CONSULTA','Consulta veterinaria demo',25,@tipoServicio,'2','0',@titular,@empresa,1,1,1,0),
                  ('DEMO-CONTROL','Control veterinario demo',15,@tipoServicio,'2','0',@titular,@empresa,1,1,1,0);
            IF NOT EXISTS(SELECT 1 FROM dbo.EMPRESA_CUENTA_DOCUMENTOS WHERE IdEmpresa=@empresa)
                INSERT dbo.EMPRESA_CUENTA_DOCUMENTOS(IdEmpresa,SaldoDocumentos,HistorialComprasDocumentosJson) VALUES(@empresa,100,'[]');
        END;
        UPDATE dbo.VT_DEMO_SOLICITUD SET Estado='INVITADA',IdEmpresa=@empresa,IdUsuario=@u,Usuario=@usuario,
            Dias=@dias,Facturacion=@facturacion,Contabilidad=@contabilidad,TokenHash=@token,
            InvitacionVenceUtc=DATEADD(hour,48,SYSUTCDATETIME()) WHERE Id=@id;
        """;
}
