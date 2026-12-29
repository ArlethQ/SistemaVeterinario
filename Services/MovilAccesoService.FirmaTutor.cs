using System.Security.Cryptography;
using Dapper;
using UglyToad.PdfPig;
using SkiaSharp;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private static readonly SemaphoreSlim FirmaTutorSchemaLock = new(1, 1);
    private static bool firmaTutorSchema;
    public sealed record ArchivoEscaneoTutor(string NombreArchivo, string Base64);
    public sealed class SolicitudFirmaTutor
    {
        public Guid VersionDocumento { get; set; }
        public int IdOrden { get; set; }
        public int IdDocumento { get; set; }
        public int IdPublicador { get; set; }
        public string Tipo { get; set; } = "";
        public bool RequiereFirmaTutor { get; set; }
        public bool RequiereFirmaMedico { get; set; } = true;
        public string EstadoFirmaTutor { get; set; } = "";
        public string ObservacionRevision { get; set; } = "";
        public int Intento { get; set; }
        public int Paginas { get; set; }
        public string HashOriginal { get; set; } = "";
        public string? MetodoFirmaTutor { get; set; }
    }
    public sealed class AdjuntoFirmaTutor
    {
        public int Numero { get; set; }
        public string Nombre { get; set; } = "";
        public string ContentType { get; set; } = "";
        public byte[] Bytes { get; set; } = [];
        public string HashArchivo { get; set; } = "";
    }
    private async Task AsegurarFirmaTutorAsync()
    {
        if (firmaTutorSchema) return;
        await FirmaTutorSchemaLock.WaitAsync();
        try
        {
            if (firmaTutorSchema) return;
            await db.ExecuteAsync("""
                SET XACT_ABORT ON;
                BEGIN TRAN;
                DECLARE @lock int;
                EXEC @lock=sys.sp_getapplock @Resource='Vet.FirmaTutor.v2', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
                IF @lock<0 THROW 50001,'No se pudo preparar solicitudes de firma.',1;
                IF OBJECT_ID('dbo.vt_movil_firma_solicitud','U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_movil_firma_solicitud(
                        VersionDocumento uniqueidentifier NOT NULL PRIMARY KEY, IdEmpresa int NOT NULL, IdLocalidad int NOT NULL,
                        IdOrden int NOT NULL, Nhcl int NOT NULL, IdVinculo int NOT NULL, IdAcceso int NOT NULL, PaCodigo int NOT NULL,
                        Tipo varchar(20) NOT NULL CHECK(Tipo IN ('alta','consentimiento')), IdDocumento int NOT NULL,
                        RequiereFirmaTutor bit NOT NULL, RequiereFirmaMedico bit NOT NULL CONSTRAINT DF_movil_firma_medico DEFAULT (1), EstadoFirmaTutor varchar(20) NOT NULL CHECK(EstadoFirmaTutor IN ('no_requerida','pendiente','en_revision','firmado','rechazado')),
                        Original varbinary(max) NOT NULL, HashOriginal char(64) NOT NULL, Paginas int NOT NULL,
                        Vigente bit NOT NULL DEFAULT 1, Intento int NOT NULL DEFAULT 0, ObservacionRevision nvarchar(500) NOT NULL DEFAULT '',
                        IdPublicador int NOT NULL, FechaPublicacion datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
                    CREATE UNIQUE INDEX UX_movil_firma_vigente ON dbo.vt_movil_firma_solicitud(IdEmpresa,Nhcl,Tipo,IdDocumento,IdVinculo) WHERE Vigente=1;
                    CREATE TABLE dbo.vt_movil_firma_adjunto(
                        VersionDocumento uniqueidentifier NOT NULL REFERENCES dbo.vt_movil_firma_solicitud(VersionDocumento),
                        Intento int NOT NULL, Numero int NOT NULL, Nombre nvarchar(100) NOT NULL, ContentType varchar(30) NOT NULL, Bytes varbinary(max) NOT NULL,
                        HashArchivo char(64) NOT NULL, FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), PRIMARY KEY(VersionDocumento,Intento,Numero));
                    CREATE TABLE dbo.vt_movil_firma_evento(
                        Id bigint IDENTITY PRIMARY KEY, VersionDocumento uniqueidentifier NOT NULL REFERENCES dbo.vt_movil_firma_solicitud(VersionDocumento),
                        Intento int NOT NULL, Estado varchar(20) NOT NULL, IdUsuario int NULL, IdAcceso int NULL,
                        Observacion nvarchar(500) NOT NULL DEFAULT '', FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
                END;
                IF COL_LENGTH('dbo.vt_movil_firma_solicitud','RequiereFirmaMedico') IS NULL
                    ALTER TABLE dbo.vt_movil_firma_solicitud ADD RequiereFirmaMedico bit NOT NULL CONSTRAINT DF_movil_firma_medico DEFAULT (1) WITH VALUES;
                IF COL_LENGTH('dbo.vt_movil_firma_solicitud','MetodoFirmaTutor') IS NULL
                    ALTER TABLE dbo.vt_movil_firma_solicitud ADD MetodoFirmaTutor varchar(20) NULL;
                COMMIT;
                """);
            firmaTutorSchema = true;
        }
        finally { FirmaTutorSchemaLock.Release(); }
    }

    private const string CamposSolicitud = "VersionDocumento,IdOrden,IdDocumento,Tipo,RequiereFirmaTutor,RequiereFirmaMedico,EstadoFirmaTutor,ObservacionRevision,Intento,Paginas,HashOriginal,MetodoFirmaTutor,IdPublicador";
    private const string AlcanceSolicitud = """
        IdEmpresa=@IdEmpresa AND Nhcl=@Nhcl AND IdVinculo=@IdVinculo AND IdAcceso=@IdAcceso AND PaCodigo=@PaCodigo AND Vigente=1
        AND EXISTS(SELECT 1 FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad
          WHERE o.ordenAten_id=vt_movil_firma_solicitud.IdOrden AND o.ordenAten_nhcl=@Nhcl AND l.idEmpresa=@IdEmpresa
            AND l.loc_id=vt_movil_firma_solicitud.IdLocalidad AND (o.idEmpresa=@IdEmpresa OR o.idEmpresa IS NULL))
        """;
    private static bool TipoFirmaValido(string tipo) => tipo is "alta" or "consentimiento";
    private async Task<List<SolicitudFirmaTutor>> SolicitudesMovilAsync(AlcanceMovil a, int nhcl)
    {
        await AsegurarFirmaTutorAsync();
        return (await db.QueryAsync<SolicitudFirmaTutor>($"SELECT {CamposSolicitud} FROM dbo.vt_movil_firma_solicitud WHERE {AlcanceSolicitud} AND {VinculoVigenteSql}", ParametrosMovil(a, nhcl))).ToList();
    }
    private async Task<SolicitudFirmaTutor?> SolicitudMovilAsync(AlcanceMovil a,int nhcl,string tipo,int id,Guid version)
    {
        if (!TipoFirmaValido(tipo) || version == Guid.Empty) return null;
        return (await SolicitudesMovilAsync(a,nhcl)).SingleOrDefault(s => s.Tipo==tipo && s.IdDocumento==id && s.VersionDocumento==version);
    }
    public async Task<byte[]?> PdfFirmaTutorAsync(AlcanceMovil a,int nhcl,string tipo,int id,Guid version, bool soloOriginal=false)
    {
        if (await SolicitudMovilAsync(a,nhcl,tipo,id,version) is not { } solicitud) return null;
        if (!soloOriginal && solicitud.EstadoFirmaTutor=="firmado" && solicitud.MetodoFirmaTutor=="electronica")
        {
            var final=await db.QueryFirstOrDefaultAsync<AdjuntoFirmaTutor>($"""
                SELECT d.Bytes,d.HashArchivo FROM dbo.vt_movil_firma_adjunto d
                WHERE d.VersionDocumento=@version AND d.Intento=@Intento AND d.Numero=1
                AND EXISTS(SELECT 1 FROM dbo.vt_movil_firma_solicitud WHERE VersionDocumento=d.VersionDocumento
                AND EstadoFirmaTutor='firmado' AND MetodoFirmaTutor='electronica' AND Intento=d.Intento
                AND {AlcanceSolicitud} AND {VinculoVigenteSql})
                """,new{version,solicitud.Intento,a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=nhcl});
            return final is not null && Convert.ToHexString(SHA256.HashData(final.Bytes))==final.HashArchivo ? final.Bytes : null;
        }
        var pdf = await db.QueryFirstOrDefaultAsync<byte[]>($"SELECT Original FROM dbo.vt_movil_firma_solicitud WHERE VersionDocumento=@version AND {AlcanceSolicitud} AND {VinculoVigenteSql}",
            new { version,a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=nhcl });
        return pdf is not null && Convert.ToHexString(SHA256.HashData(pdf))==solicitud.HashOriginal ? pdf : null;
    }
    private static int ContarPaginasPdf(byte[] bytes)
    {
        if (bytes.Length<5 || !bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8)) throw new InvalidOperationException("El archivo no es un PDF válido.");
        using var pdf=PdfDocument.Open(bytes);
        if (pdf.NumberOfPages is < 1 or > 100) throw new InvalidOperationException("El PDF debe tener entre 1 y 100 páginas.");
        return pdf.NumberOfPages;
    }
    private static List<AdjuntoFirmaTutor> ValidarEscaneo(IReadOnlyList<ArchivoEscaneoTutor>? archivos,int paginas)
    {
        if (archivos is null || archivos.Count is < 1 or > 20) throw new InvalidOperationException("Selecciona hasta 20 archivos.");
        const int max=15*1024*1024;
        int total=0;
        var resultado=new List<AdjuntoFirmaTutor>();
        foreach(var archivo in archivos)
        {
            if (archivo is null || string.IsNullOrWhiteSpace(archivo.Base64) || archivo.Base64.Length>max*4/3+4) throw new InvalidOperationException("Archivo demasiado grande o inválido.");
            byte[] bytes=Convert.FromBase64String(archivo.Base64);
            total+=bytes.Length;
            if (bytes.Length==0 || total>max) throw new InvalidOperationException("Los archivos deben pesar hasta 15 MB en total.");
            string ext=Path.GetExtension(archivo.NombreArchivo ?? "").ToLowerInvariant();
            string ct;
            if(ext==".pdf")
            {
                if(archivos.Count!=1 || ContarPaginasPdf(bytes)!=paginas) throw new InvalidOperationException("Sube un PDF completo con todas las páginas del original.");
                ct="application/pdf";
            }
            else
            {
                if(ext is not (".jpg" or ".jpeg" or ".png") || archivos.Count!=paginas) throw new InvalidOperationException("Adjunta una foto JPG o PNG por cada página del original.");
                using var codec=SKCodec.Create(new SKMemoryStream(bytes));
                if(codec is null || codec.Info.Width<1 || codec.Info.Height<1 || (long)codec.Info.Width*codec.Info.Height>25_000_000 ||
                    (ext==".png" ? codec.EncodedFormat!=SKEncodedImageFormat.Png : codec.EncodedFormat!=SKEncodedImageFormat.Jpeg)) throw new InvalidOperationException("Imagen inválida o demasiado grande.");
                using var bitmap=SKBitmap.Decode(codec);
                if(bitmap is null) throw new InvalidOperationException("No se pudo leer una de las imágenes.");
                ct=ext==".png" ? "image/png" : "image/jpeg";
            }
            resultado.Add(new(){Numero=resultado.Count+1,Nombre=$"pagina-{resultado.Count+1}{ext}",ContentType=ct,Bytes=bytes});
        }
        return resultado;
    }
    public async Task<bool> EnviarEscaneoFirmaTutorAsync(AlcanceMovil a,int nhcl,string tipo,int id,Guid version,IReadOnlyList<ArchivoEscaneoTutor>? archivos,bool aceptado)
    {
        var solicitud=await SolicitudMovilAsync(a,nhcl,tipo,id,version);
        if(!aceptado || solicitud is null || !solicitud.RequiereFirmaTutor || solicitud.EstadoFirmaTutor is not ("pendiente" or "rechazado")) return false;
        List<AdjuntoFirmaTutor> adjuntos;
        try { adjuntos=ValidarEscaneo(archivos,solicitud.Paginas); }
        catch(Exception ex) when(ex is not OutOfMemoryException) { return false; }
        await using var con=await db.OpenConnectionAsync();
        await using var tx=await con.BeginTransactionAsync();
        int intento=await con.ExecuteScalarAsync<int>($"""
            UPDATE dbo.vt_movil_firma_solicitud SET Intento=Intento+1,EstadoFirmaTutor='en_revision',MetodoFirmaTutor='escaneado',ObservacionRevision=''
            OUTPUT INSERTED.Intento WHERE VersionDocumento=@version AND {AlcanceSolicitud} AND {VinculoVigenteSql}
            AND RequiereFirmaTutor=1 AND EstadoFirmaTutor IN ('pendiente','rechazado') AND Intento=@Intento
            """,new {version,a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=nhcl,solicitud.Intento},tx);
        if(intento<=0) return false;
        foreach(var f in adjuntos)
            await con.ExecuteAsync("""
                INSERT dbo.vt_movil_firma_adjunto(VersionDocumento,Intento,Numero,Nombre,ContentType,Bytes,HashArchivo)
                VALUES(@version,@intento,@Numero,@Nombre,@ContentType,@Bytes,@hash)
                """,new{version,intento,f.Numero,f.Nombre,f.ContentType,f.Bytes,hash=Convert.ToHexString(SHA256.HashData(f.Bytes))},tx);
        await con.ExecuteAsync("INSERT dbo.vt_movil_firma_evento(VersionDocumento,Intento,Estado,IdAcceso) VALUES(@version,@intento,'en_revision',@IdAcceso)",new{version,intento,a.IdAcceso},tx);
        await tx.CommitAsync();
        if (solicitud.IdPublicador>0) notificacionHub.NotificarCambio(solicitud.IdPublicador);
        return true;
    }
}
