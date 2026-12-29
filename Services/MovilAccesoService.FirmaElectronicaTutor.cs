using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dapper;
using Microsoft.AspNetCore.DataProtection;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public sealed record FirmaElectronicaTutorRequest(Guid VersionDocumento,bool Aceptado,int Pagina,double XNorm,double YNorm,CredencialCertificadoTutor? Credencial);
    private static ErrorCertificadoTutor DocumentoCambio() => new("MOVIL_DOCUMENTO_VERSION","El documento cambió o ya no requiere tu firma. Actualiza antes de continuar.");
    private static ErrorCertificadoTutor CertCambio() => new("MOVIL_CERTIFICADO_CAMBIO","El certificado guardado cambió. Actualiza antes de continuar.");
    private static ErrorCertificadoTutor CertInvalido() => new("MOVIL_CERTIFICADO_INVALIDO","Selecciona un certificado personal .p12 o .pfx de hasta 1 MB y escribe su contraseña.");

    public async Task FirmarElectronicaTutorAsync(AlcanceMovil a,int nhcl,string tipo,int id,FirmaElectronicaTutorRequest req,FirmaAltaService firma,AlmacenCertificadosClinicos almacen,string? traceId=null)
    {
        string etapa="SOLICITUD";
        try { await FirmarElectronicaTutorCoreAsync(a,nhcl,tipo,id,req,firma,almacen,e=>etapa=e); }
        catch(ErrorCertificadoTutor e)
        {
            logger.LogWarning("Firma tutor rechazada. Etapa {Etapa}; código {Codigo}; solicitud {TraceId}",etapa,e.Codigo,traceId);
            throw;
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            var sql=ex as Microsoft.Data.SqlClient.SqlException;
            // No registrar ex.Message, datos del tutor, el PDF, el PFX ni su clave.
            logger.LogError("Error interno firma tutor. Etapa {Etapa}; tipo {Tipo}; HRESULT {HResult}; SQL {SqlNumero}; solicitud {TraceId}; pila {Pila}",
                etapa,ex.GetType().FullName,ex.HResult,sql?.Number,traceId,ex.StackTrace);
            throw new ErrorCertificadoTutor("MOVIL_FIRMA_INTERNA_"+etapa,"No se pudo completar la firma electrónica. Consulta el identificador de diagnóstico.");
        }
    }

    private async Task FirmarElectronicaTutorCoreAsync(AlcanceMovil a,int nhcl,string tipo,int id,FirmaElectronicaTutorRequest req,FirmaAltaService firma,AlmacenCertificadosClinicos almacen,Action<string> marcar)
    {
        var solicitud=await SolicitudMovilAsync(a,nhcl,tipo,id,req.VersionDocumento);
        if(!req.Aceptado || solicitud is null || !solicitud.RequiereFirmaTutor || solicitud.EstadoFirmaTutor is not ("pendiente" or "rechazado"))
            throw DocumentoCambio();
        marcar("PDF_ORIGINAL");
        var original=await PdfFirmaTutorAsync(a,nhcl,tipo,id,req.VersionDocumento,true) ?? throw DocumentoCambio();
        marcar("CREDENCIAL");
        var cred=req.Credencial;
        if(cred is null || string.IsNullOrEmpty(cred.Clave) || cred.Clave.Length>1024 || cred.Origen is not ("nuevo" or "guardado"))throw CertInvalido();
        int cuenta=a.IdAcceso;
        await AsegurarCertificadoTutorAsync();
        await ReservarIntentoCertificadoTutorAsync(cuenta);
        var identificacion=await IdentificacionTutorAsync(cuenta);
        const int max=1024*1024;
        byte[] bytes;
        bool guardado=cred.Origen=="guardado";
        if(guardado)
        {
            if(cred.CertificadoId is null || cred.Archivo is not null || cred.Guardar || cred.ReemplazarCertificadoId is not null)throw CertInvalido();
            var registro=await db.QueryFirstOrDefaultAsync<CertificadoTutorGuardado>("SELECT Id,Contenedor,Publico,Identificacion FROM dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta AND Id=@id",new{cuenta,id=cred.CertificadoId});
            if(registro is null || registro.Identificacion!=identificacion)throw CertCambio();
            try{bytes=almacen.Proteccion.CreateProtector("Movil.Tutor.PKCS12.v2",cuenta.ToString(),registro.Id.ToString("N")).Unprotect(registro.Contenedor);}
            catch(CryptographicException){throw CertCambio();}
        }
        else
        {
            if(cred.CertificadoId is not null || (!cred.Guardar && cred.ReemplazarCertificadoId is not null) ||
                cred.Archivo is null || string.IsNullOrWhiteSpace(cred.Archivo.Base64) || cred.Archivo.Base64.Length>max*4/3+4 ||
                Path.GetExtension(cred.Archivo.NombreArchivo??"").ToLowerInvariant() is not (".p12" or ".pfx"))throw CertInvalido();
            try{bytes=Convert.FromBase64String(cred.Archivo.Base64);}catch(FormatException){throw CertInvalido();}
        }
        try
        {
            if(bytes.Length is 0 or >max || X509Certificate2.GetCertContentType(bytes)!=X509ContentType.Pkcs12)throw CertInvalido();
            var coleccion=AbrirColeccionCertificadoTutor(bytes,cred.Clave,logger);
            try
            {
                var cert=ValidarCertificadoPersonalTutor(coleccion,identificacion);
                byte[] firmado;
                try { firmado=await firma.FirmarPdfTutorSeguroAsync(original,bytes,cred.Clave,cert,solicitud.RequiereFirmaMedico,req.Pagina,req.XNorm,req.YNorm,marcar); }
                catch(FirmaAltaService.ErrorFirmaTutor ex)
                { throw new ErrorCertificadoTutor(ex.Codigo,ex.Message); }
                catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException)
                { throw new ErrorCertificadoTutor("MOVIL_FIRMA_API_CONEXION","No se pudo conectar con API Firma. El documento no se guardó."); }
                catch(Exception ex) when(ex is InvalidOperationException or System.Text.Json.JsonException)
                { throw new ErrorCertificadoTutor("MOVIL_FIRMA_VALIDACION","No se pudo completar o validar la firma electrónica. No se guardó el documento."); }
                marcar("REGISTRO");
                if(await IdentificacionTutorAsync(cuenta)!=identificacion)throw CertCambio();
                var version=req.VersionDocumento;
                await using var con=await db.OpenConnectionAsync();
                await using var tx=await con.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
                if(guardado || cred.Guardar)
                {
                    var actual=await con.QueryFirstOrDefaultAsync<Guid?>("SELECT Id FROM dbo.vt_movil_certificado_tutor WITH(UPDLOCK,HOLDLOCK) WHERE IdAcceso=@cuenta",new{cuenta},tx);
                    if(actual!=(guardado?cred.CertificadoId:cred.ReemplazarCertificadoId))throw CertCambio();
                }
                var intento=await con.ExecuteScalarAsync<int>($"""
                    UPDATE dbo.vt_movil_firma_solicitud SET Intento=Intento+1,EstadoFirmaTutor='firmado',MetodoFirmaTutor='electronica',ObservacionRevision=''
                    OUTPUT INSERTED.Intento WHERE VersionDocumento=@version AND {AlcanceSolicitud} AND {VinculoVigenteSql}
                    AND RequiereFirmaTutor=1 AND EstadoFirmaTutor IN ('pendiente','rechazado') AND Intento=@Intento AND HashOriginal=@HashOriginal
                    """,new{version,a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=nhcl,solicitud.Intento,solicitud.HashOriginal},tx);
                if(intento<=0)throw DocumentoCambio();
                await con.ExecuteAsync("""
                    INSERT dbo.vt_movil_firma_adjunto(VersionDocumento,Intento,Numero,Nombre,ContentType,Bytes,HashArchivo)
                    VALUES(@version,@intento,1,'Documento_firmado.pdf','application/pdf',@firmado,@hash);
                    INSERT dbo.vt_movil_firma_evento(VersionDocumento,Intento,Estado,IdAcceso,Observacion)
                    VALUES(@version,@intento,'firmado',@cuenta,'Firma electrónica validada');
                    """,new{version,intento,firmado,hash=Convert.ToHexString(SHA256.HashData(firmado)),cuenta},tx);
                if(!guardado && cred.Guardar)
                {
                    var nuevo=Guid.NewGuid();
                    var protegido=almacen.Proteccion.CreateProtector("Movil.Tutor.PKCS12.v2",cuenta.ToString(),nuevo.ToString("N")).Protect(bytes);
                    var publico=cert.Export(X509ContentType.Cert);
                    await con.ExecuteAsync("""
                        DELETE dbo.vt_movil_certificado_tutor WHERE IdAcceso=@cuenta;
                        INSERT dbo.vt_movil_certificado_tutor(IdAcceso,Id,Contenedor,Publico,Identificacion) VALUES(@cuenta,@nuevo,@protegido,@publico,@identificacion);
                        INSERT dbo.vt_movil_certificado_evento(IdAcceso,IdCertificado,Accion) VALUES(@cuenta,@nuevo,'guardar');
                        """,new{cuenta,nuevo,protegido,publico,identificacion},tx);
                }
                await tx.CommitAsync();
                if (solicitud.IdPublicador>0) notificacionHub.NotificarCambio(solicitud.IdPublicador);
            }finally{foreach(var c in coleccion)c.Dispose();}
        }catch(CryptographicException){throw CertInvalido();}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}