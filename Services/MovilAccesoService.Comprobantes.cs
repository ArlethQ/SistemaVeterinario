using Simetric.Services;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    // Facturar desde la web usa la localidad fiscal (FACTURA.IDSUCURSAL), no
    // necesariamente el idSucursal contable/inventario. Históricos sin estos campos
    // solo se recuperan si coinciden emisor, usuario fiscal y titular.
    // La relación clínica es informativa para facturas a nombre del tutor; nunca se inventa.
    private static readonly string ComprobantesMascotaBaseSql = $$"""
        WITH TutorAutorizado AS (
            SELECT v.PaCodigo,LTRIM(RTRIM(c.pa_cedula)) Identificacion,
                CASE WHEN EXISTS(
                    SELECT 1 FROM dbo.vt_clientes otro
                    WHERE otro.idEmpresa=v.IdEmpresa AND otro.pa_codigo<>v.PaCodigo
                      AND ISNULL(otro.pa_estado,'A')='A'
                      AND LTRIM(RTRIM(otro.pa_cedula))=LTRIM(RTRIM(c.pa_cedula))
                      AND LOWER(LTRIM(RTRIM(ISNULL(otro.pa_email,''))))<>LOWER(LTRIM(RTRIM(ISNULL(c.pa_email,''))))
                ) THEN 1 ELSE 0 END IdentificacionAmbigua
            {{TutorMovilSql}}
            WHERE v.IdVinculo=@IdVinculo AND v.IdAcceso=@IdAcceso AND v.IdEmpresa=@IdEmpresa
              AND v.PaCodigo=@PaCodigo AND v.Estado='A'
        ), MascotasTutor AS (
            SELECT p.mas_nhcl Nhcl,p.mas_nombre Mascota,v.PaCodigo,c.pa_cedula Identificacion
            {{TutorMovilSql}}
            JOIN dbo.vt_pacientes p ON {{MascotaMovilSql}}
            WHERE v.IdVinculo=@IdVinculo AND v.IdAcceso=@IdAcceso AND v.IdEmpresa=@IdEmpresa
              AND v.PaCodigo=@PaCodigo AND v.Estado='A' AND (@Nhcl IS NULL OR p.mas_nhcl=@Nhcl)
        ), FacturaBase AS (
            SELECT f.*,emi.RUC RucEmisor,sede.loc_id LocalidadEmision,
                sede.idSucursal SucursalEmisionId,RTRIM(ISNULL(sede.loc_descripcion,'')) SucursalEmision,
                TRY_CONVERT(int,JSON_VALUE(CASE WHEN ISJSON(CONVERT(nvarchar(max),f.DETALLEEXTRA))=1
                    THEN CONVERT(nvarchar(max),f.DETALLEEXTRA) ELSE N'{}' END,'$.IdOrdenVeterinaria')) OrdenMetadata,
                REPLACE(RTRIM(ISNULL(f.SERIE,'')),'-','') + RIGHT('000000000'+RTRIM(ISNULL(CONVERT(varchar(20),f.NUMFACTURA),'')),9) NumeroNormalizado
            FROM dbo.FACTURA f
            JOIN dbo.EMISOR emi ON emi.codigo=f.CODEMISOR AND emi.idEmpresa=@IdEmpresa AND ISNULL(emi.es_emisor_sistema,0)=0
            JOIN dbo.vt_localidades sede ON sede.idEmpresa=@IdEmpresa
                AND ((f.IDSUCURSAL>0 AND sede.loc_id=f.IDSUCURSAL)
                    OR (ISNULL(f.IDSUCURSAL,0)=0 AND f.IDUSUARIO=1000000+sede.loc_id))
                AND (emi.idSucursal=sede.loc_id OR emi.idSucursal=sede.idSucursal)
            JOIN dbo.SUCURSAL suc ON suc.idEmpresa=sede.idEmpresa AND suc.idSucursal=sede.idSucursal
            WHERE (f.IDEMPRESA=@IdEmpresa OR f.IDEMPRESA IS NULL) AND f.CODDOCUMENTO=1
        ), RelacionesFactura AS (
            SELECT f.CODFACTURA, o.ordenAten_id IdOrden,o.ordenAten_nhcl Nhcl,o.ordenAten_idcliente IdTutor,
                l.loc_id LocalidadAtencion,RTRIM(ISNULL(l.loc_descripcion,'')) SucursalAtencion,'consulta' Origen,CONVERT(varchar(20),CASE WHEN o.ordenAten_folioEmpresa>0 THEN o.ordenAten_folioEmpresa END) FolioOrden
            FROM FacturaBase f
            JOIN dbo.vt_ordenAtencion o ON (o.ordenAten_id=f.OrdenMetadata
                OR (ISNULL(f.OrdenMetadata,0)=0 AND UPPER(ISNULL(o.ordenaten_factura,'N'))='S'
                    AND o.ordenAten_idlocalidad=f.LocalidadEmision AND LEN(f.NumeroNormalizado)=15
                    AND REPLACE(REPLACE(RTRIM(ISNULL(o.ordenaten_numfacBC,'')),'-',''),' ','')=f.NumeroNormalizado))
            JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad AND l.idEmpresa=@IdEmpresa
            WHERE (o.idEmpresa=@IdEmpresa OR o.idEmpresa IS NULL)
              AND o.ordenAten_nhcl>0 AND o.ordenAten_idcliente>0
            {PELUQUERIA}
        ), RelacionUnica AS (
            SELECT CODFACTURA FROM RelacionesFactura GROUP BY CODFACTURA HAVING COUNT(*)=1
        ), RelacionTutor AS (
            SELECT r.*,m.Mascota
            FROM RelacionUnica un
            JOIN RelacionesFactura r ON r.CODFACTURA=un.CODFACTURA
            JOIN MascotasTutor m ON m.Nhcl=r.Nhcl AND m.PaCodigo=r.IdTutor
        ), FacturasTutor AS (
            SELECT f.*,r.IdOrden,r.Nhcl,r.Origen,r.LocalidadAtencion,r.SucursalAtencion,r.Mascota,r.FolioOrden
            FROM FacturaBase f
            CROSS JOIN TutorAutorizado t
            JOIN dbo.CLIENTES cli ON cli.CODCLIENTE=f.CODCLIENTES AND cli.IDEMPRESA=@IdEmpresa
            LEFT JOIN RelacionTutor r ON r.CODFACTURA=f.CODFACTURA
            WHERE (
                -- Factura nominal: el receptor fiscal es este tutor dentro de la empresa.
                -- Una orden es opcional en el alcance por cliente.
                NULLIF(t.Identificacion,'') IS NOT NULL AND t.Identificacion<>'9999999999999'
                AND LTRIM(RTRIM(cli.NUMEROIDENTIFICACION))=t.Identificacion
                AND ISNULL(LTRIM(RTRIM(cli.TIPOIDENTIFICACION)),'') NOT IN ('07','7')
                AND ((@AlcanceCliente=1
                       AND (t.IdentificacionAmbigua=0 OR {MAP_PROPIO})
                       AND NOT ({MAP_AJENO})) OR r.CODFACTURA IS NOT NULL)
            ) OR (
                -- Consumidor final no identifica a una persona: solo permitir con evidencia clínica única.
                r.CODFACTURA IS NOT NULL AND LTRIM(RTRIM(cli.NUMEROIDENTIFICACION))='9999999999999'
                AND cli.TIPOIDENTIFICACION IN ('07','7')
            )
        )
        """;

    private async Task<string> FuenteComprobantesMascotaAsync()
    {
        var columnas=await ColumnasMovilAsync("vt_peluqueria_orden");
        var pel=new[]{"IdOrden","IdEmpresa","IdLocalidad","Nhcl","IdCliente","CodFactura","Facturado"}.All(columnas.Contains)
            ? """
                UNION ALL
                SELECT f.CODFACTURA,po.IdOrden,po.Nhcl,po.IdCliente,l.loc_id,RTRIM(ISNULL(l.loc_descripcion,'')),'peluqueria',{FOLIO_PEL}
                FROM FacturaBase f
                JOIN dbo.vt_peluqueria_orden po ON po.CodFactura=f.CODFACTURA AND po.IdEmpresa=@IdEmpresa
                JOIN dbo.vt_localidades l ON l.loc_id=po.IdLocalidad AND l.idEmpresa=po.IdEmpresa
                WHERE po.Facturado=1 AND po.Nhcl>0 AND po.IdCliente>0
                """ : "";
        // El enlace persistido de facturación tiene prioridad para distinguir clientes.
        // La identificación fiscal debe seguir coincidiendo y el ámbito de empresa no cambia.
        var columnasMapa=await ColumnasMovilAsync("ClienteVeterinariaMap");
        bool mapaDisponible=new[]{"PaCodigoVeterinaria","CodClienteFacturacion"}.All(columnasMapa.Contains);
        string mapaPropio=mapaDisponible ? "EXISTS(SELECT 1 FROM dbo.ClienteVeterinariaMap mp WHERE mp.PaCodigoVeterinaria=t.PaCodigo AND mp.CodClienteFacturacion=cli.CODCLIENTE)" : "1=0";
        string mapaAjeno=mapaDisponible ? "EXISTS(SELECT 1 FROM dbo.ClienteVeterinariaMap ma WHERE ma.PaCodigoVeterinaria<>t.PaCodigo AND ma.CodClienteFacturacion=cli.CODCLIENTE)" : "1=0";
        return ComprobantesMascotaBaseSql.Replace("{MAP_PROPIO}",mapaPropio,StringComparison.Ordinal).Replace("{MAP_AJENO}",mapaAjeno,StringComparison.Ordinal).Replace("{PELUQUERIA}",pel.Replace("{FOLIO_PEL}", columnas.Contains("FolioEmpresa") ? "CONVERT(varchar(20),CASE WHEN po.FolioEmpresa>0 THEN po.FolioEmpresa END)" : "CAST(NULL AS varchar(20))",StringComparison.Ordinal),StringComparison.Ordinal);
    }

    private const string NotaAutorizadaSql = """
        CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(nc.autorizado,'')))) COLLATE Latin1_General_100_CI_AI
                     IN ('AUTORIZADO','TRUE','1','S','SI','A') THEN 1 ELSE 0 END AS bit)
        """;
    private static readonly string FuenteNotaCreditoTutorSql = $"""
        FROM dbo.NOTASCREDITO nc
        JOIN FacturasTutor f ON f.CODFACTURA=nc.idDocModificado AND nc.codClientes=f.CODCLIENTES
        JOIN dbo.EMISOR emi ON emi.codigo=nc.codEmisor AND emi.idEmpresa=@IdEmpresa
            AND ISNULL(emi.es_emisor_sistema,0)=0 AND RTRIM(emi.RUC)=RTRIM(f.RucEmisor)
        JOIN dbo.vt_localidades sede ON sede.idEmpresa=@IdEmpresa
            AND ((nc.idSucursal>0 AND sede.loc_id=nc.idSucursal)
                OR (ISNULL(nc.idSucursal,0)=0 AND nc.usuario=1000000+sede.loc_id))
            AND (emi.idSucursal=sede.loc_id OR emi.idSucursal=sede.idSucursal)
        JOIN dbo.SUCURSAL suc ON suc.idEmpresa=sede.idEmpresa AND suc.idSucursal=sede.idSucursal
        WHERE (nc.idEmpresa=@IdEmpresa OR nc.idEmpresa IS NULL)
          AND (NULLIF(LTRIM(RTRIM(ISNULL(nc.codDocModificado,''))),'') IS NULL OR nc.codDocModificado IN ('1','01'))
        """;

    private static object ParametrosComprobantesMovil(AlcanceMovil a,int? nhcl,bool alcanceCliente) =>
        new {a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=alcanceCliente?null:nhcl,AlcanceCliente=alcanceCliente};

    public async Task<(List<Dictionary<string,object?>> Facturas,List<Dictionary<string,object?>> NotasCredito)>
        ObtenerComprobantesMovilAsync(AlcanceMovil a,int? nhcl,bool alcanceCliente=false)
    {
        var fuente=await FuenteComprobantesMascotaAsync();
        var args=ParametrosComprobantesMovil(a,nhcl,alcanceCliente);
        var facturas=await FilasMovilAsync(fuente+"""
            SELECT TOP(100) f.CODFACTURA AS id,
                CONCAT(SUBSTRING(f.NumeroNormalizado,1,3),'-',SUBSTRING(f.NumeroNormalizado,4,3),'-',RIGHT(f.NumeroNormalizado,9)) AS numero,
                ISNULL(CONVERT(varchar(10),f.FCHAUTORIZACION,23),'') AS fecha,
                CAST(ISNULL(f.SUBTOTAL,0) AS decimal(18,2)) AS subtotal,CAST(ISNULL(f.IVA,0) AS decimal(18,2)) AS iva,
                CAST(ISNULL(f.VALORTOTAL,0) AS decimal(18,2)) AS total,
                CAST(ISNULL(f.AUTORIZADO,0) AS bit) AS autorizado,CAST(ISNULL(f.ESTADO,1) AS bit) AS activa,
                RTRIM(ISNULL(f.ESTADOENVIOSRI,'')) AS estadoSri,RTRIM(ISNULL(f.ESTADOPAGO,'')) AS estadoPago,
                RTRIM(ISNULL(f.CODCLAVE,'')) AS claveAcceso,
                CAST(ISNULL(f.AMBIENTE,0) AS int) AS ambiente,f.Nhcl AS nhcl,f.Mascota AS mascota,
                f.IdOrden AS idOrden,f.FolioOrden AS folioOrden,f.Origen AS origen,f.LocalidadAtencion AS idLocalidadAtencion,
                f.SucursalAtencion AS sucursalAtencion,f.LocalidadEmision AS idLocalidadEmision,f.SucursalEmisionId AS idSucursalEmision,
                f.SucursalEmision AS sucursalEmision,
                CAST(1 AS bit) AS pdfDisponible,CAST(CASE WHEN (f.AUTORIZADO=1 OR UPPER(LTRIM(RTRIM(ISNULL(f.ESTADOENVIOSRI,''))))='AUTORIZADO')
                    AND (NULLIF(LTRIM(RTRIM(ISNULL(f.ESTADOENVIOSRI,''))),'') IS NULL OR UPPER(LTRIM(RTRIM(f.ESTADOENVIOSRI)))='AUTORIZADO')
                    AND f.AMBIENTE IN (1,2) AND LEN(RTRIM(ISNULL(f.CODCLAVE,'')))=49
                    AND NULLIF(RTRIM(ISNULL(f.NUMAUTORIZACION,'')),'') IS NOT NULL AND f.FCHAUTORIZACION IS NOT NULL THEN 1 ELSE 0 END AS bit) AS pdfAutorizado,
                f.RucEmisor AS __ruc,f.SERIE AS __serie,f.NUMFACTURA AS __secuencial,f.NUMAUTORIZACION AS __autorizacion
            FROM FacturasTutor f ORDER BY f.CODFACTURA DESC;
            """,args);
        var notas=await FilasMovilAsync(fuente+$"""
            SELECT TOP(100) nc.sec AS id,
                CONCAT(CASE WHEN LEN(RTRIM(ISNULL(nc.serie,'')))=6 THEN CONCAT(SUBSTRING(RTRIM(nc.serie),1,3),'-',SUBSTRING(RTRIM(nc.serie),4,3)) ELSE RTRIM(ISNULL(nc.serie,'')) END,'-',RIGHT('000000000'+RTRIM(ISNULL(CONVERT(varchar(20),nc.numNotaCredito),'')),9)) AS numero,
                ISNULL(CONVERT(varchar(10),nc.fchAutorizacion,23),'') AS fecha,
                CAST(ISNULL(nc.subtotal,0) AS decimal(18,2)) AS subtotal,CAST(ISNULL(nc.iva,0) AS decimal(18,2)) AS iva,CAST(ISNULL(nc.valorTotal,0) AS decimal(18,2)) AS total,
                {NotaAutorizadaSql} AS autorizado,CAST(ISNULL(nc.estado,1) AS bit) AS activa,
                RTRIM(ISNULL(CONVERT(nvarchar(max),nc.motivo),'')) AS motivo,
                CONCAT(SUBSTRING(f.NumeroNormalizado,1,3),'-',SUBSTRING(f.NumeroNormalizado,4,3),'-',RIGHT(f.NumeroNormalizado,9)) AS docModificado,
                RTRIM(ISNULL(nc.codClave,'')) AS claveAcceso,CAST(ISNULL(nc.ambiente,0) AS int) AS ambiente,
                f.Nhcl AS nhcl,f.Mascota AS mascota,f.IdOrden AS idOrden,f.FolioOrden AS folioOrden,f.Origen AS origen,f.LocalidadAtencion AS idLocalidadAtencion,
                f.SucursalAtencion AS sucursalAtencion,sede.loc_id AS idLocalidadEmision,sede.idSucursal AS idSucursalEmision,
                RTRIM(ISNULL(sede.loc_descripcion,'')) AS sucursalEmision,
                CAST(1 AS bit) AS pdfDisponible,CAST(CASE WHEN {NotaAutorizadaSql}=1 AND nc.ambiente IN (1,2) AND LEN(RTRIM(ISNULL(nc.codClave,'')))=49
                    AND NULLIF(RTRIM(ISNULL(nc.[numAutorización],'')),'') IS NOT NULL AND nc.fchAutorizacion IS NOT NULL THEN 1 ELSE 0 END AS bit) AS pdfAutorizado,
                emi.RUC AS __ruc,nc.serie AS __serie,nc.numNotaCredito AS __secuencial,nc.[numAutorización] AS __autorizacion
            {FuenteNotaCreditoTutorSql}
            ORDER BY nc.sec DESC;
            """,args);
        await MarcarXmlMovilAsync(facturas,false);
        await MarcarXmlMovilAsync(notas,true);
        return (facturas,notas);
    }

    private async Task MarcarXmlMovilAsync(List<Dictionary<string,object?>> filas,bool nota)
    {
        foreach(var f in filas)
        {
            bool autorizado=Convert.ToBoolean(f["pdfAutorizado"]);
            f["xmlDisponible"]=autorizado && await XmlComprobanteAutorizado.LeerAsync(env,nota,Convert.ToInt32(f["id"]),
                Convert.ToString(f["__ruc"]),Convert.ToString(f["__serie"]),Convert.ToString(f["__secuencial"]),
                Convert.ToString(f["claveAcceso"]),Convert.ToString(f["__autorizacion"]),Convert.ToInt32(f["ambiente"])) is not null;
            foreach(var k in new[]{"__ruc","__serie","__secuencial","__autorizacion"}) f.Remove(k);
        }
    }

    public sealed class ComprobanteMovilAcceso
    {
        public int Id { get; set; }
        public int IdUsuario { get; set; }
        public string Numero { get; set; }="";
        public bool PdfAutorizado { get; set; }
        public bool Activa { get; set; }
        public int Ambiente { get; set; }
        public string? Ruc { get; set; }
        public string? Serie { get; set; }
        public string? Secuencial { get; set; }
        public string? Clave { get; set; }
        public string? Autorizacion { get; set; }
    }

    public Task<byte[]?> LeerXmlComprobanteMovilAsync(ComprobanteMovilAcceso info,bool nota) =>
        info.PdfAutorizado ? XmlComprobanteAutorizado.LeerAsync(env,nota,info.Id,info.Ruc,info.Serie,info.Secuencial,info.Clave,info.Autorizacion,info.Ambiente)
            : Task.FromResult<byte[]?>(null);

    public async Task<ComprobanteMovilAcceso?> ObtenerFacturaAutorizadaMovilAsync(AlcanceMovil a,int codFactura,int? nhcl,bool alcanceCliente=false)
    {
        if(codFactura<=0)return null;
        var fuente=await FuenteComprobantesMascotaAsync();
        return await db.QueryFirstOrDefaultAsync<ComprobanteMovilAcceso>(fuente+"""
            SELECT f.CODFACTURA Id,ISNULL(f.IDUSUARIO,0) IdUsuario,f.NumeroNormalizado Numero,
                CAST(CASE WHEN (f.AUTORIZADO=1 OR UPPER(LTRIM(RTRIM(ISNULL(f.ESTADOENVIOSRI,''))))='AUTORIZADO')
                    AND (NULLIF(LTRIM(RTRIM(ISNULL(f.ESTADOENVIOSRI,''))),'') IS NULL OR UPPER(LTRIM(RTRIM(f.ESTADOENVIOSRI)))='AUTORIZADO')
                    AND f.AMBIENTE IN (1,2) AND LEN(RTRIM(ISNULL(f.CODCLAVE,'')))=49
                    AND NULLIF(RTRIM(ISNULL(f.NUMAUTORIZACION,'')),'') IS NOT NULL AND f.FCHAUTORIZACION IS NOT NULL THEN 1 ELSE 0 END AS bit) PdfAutorizado,
                CAST(ISNULL(f.ESTADO,1) AS bit) Activa,CAST(ISNULL(f.AMBIENTE,0) AS int) Ambiente,
                f.RucEmisor Ruc,f.SERIE Serie,f.NUMFACTURA Secuencial,f.CODCLAVE Clave,f.NUMAUTORIZACION Autorizacion
            FROM FacturasTutor f WHERE f.CODFACTURA=@CodFactura;
            """,new{a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=alcanceCliente?null:nhcl,AlcanceCliente=alcanceCliente,CodFactura=codFactura});
    }

    public async Task<ComprobanteMovilAcceso?> ObtenerNotaCreditoAutorizadaMovilAsync(AlcanceMovil a,int sec,int? nhcl,bool alcanceCliente=false)
    {
        if(sec<=0)return null;
        var fuente=await FuenteComprobantesMascotaAsync();
        return await db.QueryFirstOrDefaultAsync<ComprobanteMovilAcceso>(fuente+$"""
            SELECT nc.sec Id,ISNULL(nc.usuario,0) IdUsuario,
                CONCAT(RTRIM(ISNULL(nc.serie,'')),'-',RIGHT('000000000'+RTRIM(ISNULL(CONVERT(varchar(20),nc.numNotaCredito),'')),9)) Numero,
                CAST(CASE WHEN {NotaAutorizadaSql}=1 AND nc.ambiente IN (1,2) AND LEN(RTRIM(ISNULL(nc.codClave,'')))=49
                    AND NULLIF(RTRIM(ISNULL(nc.[numAutorización],'')),'') IS NOT NULL AND nc.fchAutorizacion IS NOT NULL THEN 1 ELSE 0 END AS bit) PdfAutorizado,
                CAST(ISNULL(nc.estado,1) AS bit) Activa,CAST(ISNULL(nc.ambiente,0) AS int) Ambiente,
                emi.RUC Ruc,nc.serie Serie,CONVERT(varchar(20),nc.numNotaCredito) Secuencial,nc.codClave Clave,nc.[numAutorización] Autorizacion
            {FuenteNotaCreditoTutorSql} AND nc.sec=@Sec;
            """,new{a.IdEmpresa,a.IdVinculo,a.IdAcceso,a.PaCodigo,Nhcl=alcanceCliente?null:nhcl,AlcanceCliente=alcanceCliente,Sec=sec});
    }
}
