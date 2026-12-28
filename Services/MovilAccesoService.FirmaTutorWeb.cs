using System.Security.Cryptography;
using Dapper;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private sealed class ContextoFirmaWeb
    {
        public int IdEmpresa { get; set; }
        public int IdLocalidad { get; set; }
        public int IdVinculo { get; set; }
        public int IdAcceso { get; set; }
        public int PaCodigo { get; set; }
        public int IdUsuario { get; set; }
        public bool DocumentoGuardado { get; set; }
        public string EstadoVinculo { get; set; } = "";
        public bool CuentaActiva { get; set; }
        public bool DebeCambiarClave { get; set; }
        public bool CorreoCoincide { get; set; }
    }
    private async Task<ContextoFirmaWeb> ContextoFirmaWebAsync(int orden,int nhcl,string tipo,int id)
    {
        if (!TipoFirmaValido(tipo) || (tipo=="alta" && id!=orden) || !session.IsAuthenticated || session.AccesoDemo is not null || session.EmpresaId is not >0 || session.Localidad<=0)
            throw new InvalidOperationException("Selecciona un documento y una sucursal autorizada.");
        var ctx=await db.QueryFirstOrDefaultAsync<ContextoFirmaWeb>($"""
            SELECT l.idEmpresa IdEmpresa,l.loc_id IdLocalidad,ISNULL(v.IdVinculo,0) IdVinculo,ISNULL(v.IdAcceso,0) IdAcceso,ISNULL(c.pa_codigo,0) PaCodigo,u.user_numero IdUsuario,
                   CAST(CASE WHEN (@tipo='alta' AND EXISTS(SELECT 1 FROM dbo.qvt_formulario_alta WHERE idOrden=@orden AND nhcl=@nhcl))
                     OR (@tipo='consentimiento' AND EXISTS(SELECT 1 FROM dbo.vt_autorizaciones WHERE autorizacion_id=@id AND autorizacion_nhcl=@nhcl AND autorizacion_orden=@orden))
                     THEN 1 ELSE 0 END AS bit) DocumentoGuardado,
                   ISNULL(v.Estado,'') EstadoVinculo, ISNULL(m.Activo,0) CuentaActiva,
                   ISNULL(m.DebeCambiarClave,0) DebeCambiarClave,
                   CAST(CASE WHEN LOWER(RTRIM(m.Correo))=LOWER(LTRIM(RTRIM(c.pa_email))) THEN 1 ELSE 0 END AS bit) CorreoCoincide
            FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad
            JOIN dbo.vt_usuarios u ON u.user_numero=@usuario AND u.user_estado='A'
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=o.ordenAten_nhcl AND (p.idEmpresa=l.idEmpresa OR (p.idEmpresa IS NULL AND l.idEmpresa=1000001))
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo=p.mas_idcliente AND c.idEmpresa=l.idEmpresa AND ISNULL(c.pa_estado,'A')='A'
            LEFT JOIN dbo.vt_clientes_movil_vinculo v ON v.PaCodigo=c.pa_codigo AND v.IdEmpresa=c.idEmpresa
            LEFT JOIN dbo.vt_clientes_acceso_movil m ON m.IdAcceso=v.IdAcceso
            WHERE o.ordenAten_id=@orden AND o.ordenAten_nhcl=@nhcl AND l.loc_id=@localidad AND l.idEmpresa=@empresa AND ISNULL(l.loc_estado,'A')='A'
            AND (o.idEmpresa=l.idEmpresa OR o.idEmpresa IS NULL) AND {AuthService.AlcanceLocalidadUsuario}
            AND (u.user_tipouser_numero IN (1,2) OR UPPER(RTRIM(ISNULL(u.user_tipomedico,''))) IN ('P','L','E'))
            """,new{orden,nhcl,tipo,id,usuario=session.IdUser,localidad=session.Localidad,empresa=session.EmpresaId});
        if(ctx is null || !session.IsAuthenticated || session.IdUser!=ctx.IdUsuario || session.EmpresaId!=ctx.IdEmpresa || session.Localidad!=ctx.IdLocalidad)
            throw new InvalidOperationException("No tienes acceso a esta orden en la empresa y sucursal seleccionadas.");
        if(ctx.PaCodigo<=0)
            throw new InvalidOperationException("El tutor no está registrado o activo en esta empresa. Revisa su registro de clientes.");
        if(!ctx.DocumentoGuardado)
            throw new InvalidOperationException(tipo=="alta"
                ? "Guarda primero el plan de alta de esta orden antes de enviarlo al tutor."
                : "Guarda primero el consentimiento en la orden antes de enviarlo al tutor.");
        if(ctx.IdVinculo<=0 || ctx.IdAcceso<=0)
            throw new InvalidOperationException("El tutor todavía no tiene una cuenta vinculada a esta veterinaria en e-ForPets. Invítalo desde el registro de clientes.");
        if(ctx.EstadoVinculo=="P")
            throw new InvalidOperationException("La invitación de esta veterinaria está pendiente. El tutor debe aceptarla en e-ForPets.");
        if(ctx.EstadoVinculo!="A")
            throw new InvalidOperationException("El vínculo móvil del tutor no está activo. Revisa su acceso en el registro de clientes.");
        if(!ctx.CuentaActiva)
            throw new InvalidOperationException("La cuenta móvil del tutor está desactivada.");
        if(!ctx.CorreoCoincide)
            throw new InvalidOperationException("El correo del tutor no coincide con el de su cuenta móvil. Verifica sus datos y el vínculo.");
        if(ctx.DebeCambiarClave)
            throw new InvalidOperationException("El tutor debe activar su cuenta cambiando la contraseña temporal en e-ForPets.");
        return ctx;
    }
    private static object ParametrosFirmaWeb(ContextoFirmaWeb c,int orden,int nhcl,string tipo,int id) => new {c.IdEmpresa,c.IdLocalidad,c.IdVinculo,c.IdAcceso,c.PaCodigo,c.IdUsuario,orden,nhcl,tipo,id};
    private const string FiltroFirmaWeb="IdEmpresa=@IdEmpresa AND IdLocalidad=@IdLocalidad AND IdOrden=@orden AND Nhcl=@nhcl AND Tipo=@tipo AND IdDocumento=@id AND IdVinculo=@IdVinculo AND IdAcceso=@IdAcceso AND PaCodigo=@PaCodigo AND Vigente=1";
    public async Task<SolicitudFirmaTutor?> EstadoFirmaWebAsync(int orden,int nhcl,string tipo,int id)
    {
        await EnsureSchemaAsync();
        var ctx=await ContextoFirmaWebAsync(orden,nhcl,tipo,id);
        await AsegurarFirmaTutorAsync();
        return await db.QueryFirstOrDefaultAsync<SolicitudFirmaTutor>($"SELECT {CamposSolicitud} FROM dbo.vt_movil_firma_solicitud WHERE {FiltroFirmaWeb}",ParametrosFirmaWeb(ctx,orden,nhcl,tipo,id));
    }
    public async Task PublicarFirmaTutorAsync(FirmaAltaService firma,int orden,int nhcl,string tipo,int id,bool requiere,bool requiereMedico,Func<Task<byte[]>>? prepararOriginal=null)
    {
        if(!requiere && !requiereMedico)
            throw new InvalidOperationException("Selecciona al menos una firma requerida.");
        await EnsureSchemaAsync();
        var ctx=await ContextoFirmaWebAsync(orden,nhcl,tipo,id);
        var tipoDocumento=tipo=="alta" ? TipoDocumentoFirma.Alta : TipoDocumentoFirma.Consentimiento;
        byte[] pdf;
        if(requiereMedico)
            pdf=await firma.ObtenerPdfMedicoParaTutorAsync(orden,nhcl,tipoDocumento,tipo=="alta" ? 0 : id);
        else
        {
            if(prepararOriginal is null || tipo!="consentimiento")
                throw new InvalidOperationException("Abre el consentimiento original guardado en el editor para solicitar solo la firma del tutor.");
            // Same company/order/document authorization as the signing flow; no physician signature required in this mode.
            var vista=await firma.PrepararAsync(orden,nhcl,prepararOriginal,TipoDocumentoFirma.ConsentimientoEditor,id);
            pdf=vista.Pdf;
            if(pdf.Length is 0 or > 10*1024*1024)
                throw new InvalidOperationException("El PDF original supera el tamaño permitido.");
        }
        int paginas=ContarPaginasPdf(pdf);
        var hash=Convert.ToHexString(SHA256.HashData(pdf));
        var actual=await ContextoFirmaWebAsync(orden,nhcl,tipo,id);
        if(actual.IdVinculo!=ctx.IdVinculo || actual.IdUsuario!=ctx.IdUsuario || actual.IdEmpresa!=ctx.IdEmpresa || actual.IdLocalidad!=ctx.IdLocalidad) throw new InvalidOperationException("El contexto del documento cambió.");
        await AsegurarFirmaTutorAsync();
        var version=Guid.NewGuid();
        string estado=requiere?"pendiente":"no_requerida";
        await using var con=await db.OpenConnectionAsync();
        await using var tx=await con.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var p=new{ctx.IdEmpresa,ctx.IdLocalidad,ctx.IdVinculo,ctx.IdAcceso,ctx.PaCodigo,ctx.IdUsuario,orden,nhcl,tipo,id,version,requiere,requiereMedico,estado,pdf,hash,paginas};
        var anterior=await con.QueryFirstOrDefaultAsync<SolicitudFirmaTutor>($"SELECT {CamposSolicitud} FROM dbo.vt_movil_firma_solicitud WITH(UPDLOCK,HOLDLOCK) WHERE {FiltroFirmaWeb}",p,tx);
        if(anterior is not null && anterior.HashOriginal==hash && anterior.RequiereFirmaTutor==requiere && anterior.RequiereFirmaMedico==requiereMedico) return;
        await con.ExecuteAsync($"UPDATE dbo.vt_movil_firma_solicitud SET Vigente=0 WHERE {FiltroFirmaWeb}",p,tx);
        await con.ExecuteAsync("""
            INSERT dbo.vt_movil_firma_solicitud(VersionDocumento,IdEmpresa,IdLocalidad,IdOrden,Nhcl,IdVinculo,IdAcceso,PaCodigo,Tipo,IdDocumento,RequiereFirmaTutor,RequiereFirmaMedico,EstadoFirmaTutor,Original,HashOriginal,Paginas,IdPublicador)
            VALUES(@version,@IdEmpresa,@IdLocalidad,@orden,@nhcl,@IdVinculo,@IdAcceso,@PaCodigo,@tipo,@id,@requiere,@requiereMedico,@estado,@pdf,@hash,@paginas,@IdUsuario);
            INSERT dbo.vt_movil_firma_evento(VersionDocumento,Intento,Estado,IdUsuario) VALUES(@version,0,@estado,@IdUsuario);
            """,p,tx);
        await tx.CommitAsync();
    }
    public async Task<List<AdjuntoFirmaTutor>> AdjuntosFirmaWebAsync(int orden,int nhcl,string tipo,int id,Guid version,int intento)
    {
        var ctx=await ContextoFirmaWebAsync(orden,nhcl,tipo,id);
        return (await db.QueryAsync<AdjuntoFirmaTutor>($"""
            SELECT Numero,Nombre,ContentType,Bytes FROM dbo.vt_movil_firma_adjunto WHERE VersionDocumento=@version AND Intento=@intento
            AND EXISTS(SELECT 1 FROM dbo.vt_movil_firma_solicitud WHERE VersionDocumento=@version AND {FiltroFirmaWeb} AND Intento=@intento)
            ORDER BY Numero
            """,new{ctx.IdEmpresa,ctx.IdLocalidad,ctx.IdVinculo,ctx.IdAcceso,ctx.PaCodigo,orden,nhcl,tipo,id,version,intento})).ToList();
    }
    public async Task<bool> RevisarFirmaTutorAsync(int orden,int nhcl,string tipo,int id,Guid version,int intento,bool aprobar,string? motivo)
    {
        var ctx=await ContextoFirmaWebAsync(orden,nhcl,tipo,id);
        motivo=(motivo??"").Trim();
        if(motivo.Length>500 || (!aprobar && motivo.Length==0)) throw new InvalidOperationException("Indica el motivo del rechazo (máximo 500 caracteres).");
        string estado=aprobar?"firmado":"rechazado";
        return await db.ExecuteScalarAsync<int>($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            UPDATE dbo.vt_movil_firma_solicitud SET EstadoFirmaTutor=@estado,ObservacionRevision=@motivo
            WHERE VersionDocumento=@version AND Intento=@intento AND EstadoFirmaTutor='en_revision' AND {FiltroFirmaWeb};
            DECLARE @n int=@@ROWCOUNT;
            IF @n=1 INSERT dbo.vt_movil_firma_evento(VersionDocumento,Intento,Estado,IdUsuario,Observacion) VALUES(@version,@intento,@estado,@IdUsuario,@motivo);
            COMMIT;
            SELECT @n;
            """,new{ctx.IdEmpresa,ctx.IdLocalidad,ctx.IdVinculo,ctx.IdAcceso,ctx.PaCodigo,ctx.IdUsuario,orden,nhcl,tipo,id,version,intento,estado,motivo})==1;
    }
}
