using System.Xml;
using System.Xml.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Simetric.Services;

/// <summary>Lee exclusivamente XML de autorización ya almacenados. Nunca genera, firma ni envía documentos.</summary>
public static class XmlComprobanteAutorizado
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private static bool Digitos(string? valor,int longitud) => valor is not null && valor.Length==longitud && valor.All(char.IsAsciiDigit);
    private static XDocument LeerXml(Stream stream)
    {
        using var reader=XmlReader.Create(stream,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxBytes });
        return XDocument.Load(reader);
    }

    public static bool Coincide(byte[] bytes,bool nota,string? clave,string? autorizacion,int ambiente)
    {
        clave=clave?.Trim(); autorizacion=autorizacion?.Trim();
        if(bytes.Length==0 || bytes.Length>MaxBytes || !Digitos(clave,49) || string.IsNullOrWhiteSpace(autorizacion) || ambiente is not (1 or 2)) return false;
        if(clave![8..10]!=(nota?"04":"01") || clave[23]-'0'!=ambiente)return false;
        try
        {
            using var stream=new MemoryStream(bytes,false);
            var xml=LeerXml(stream);
            var autorizaciones=xml.Root?.DescendantsAndSelf().Where(e=>e.Name.LocalName=="autorizacion").ToArray();
            if(autorizaciones is not { Length:1 }) return false;
            var a=autorizaciones[0];
            string? Campo(XElement el,string name) => el.Elements().SingleOrDefault(x=>x.Name.LocalName==name)?.Value.Trim();
            if(!string.Equals(Campo(a,"estado"),"AUTORIZADO",StringComparison.OrdinalIgnoreCase) || Campo(a,"numeroAutorizacion")!=autorizacion) return false;
            string? amb=Campo(a,"ambiente");
            if(amb is not null && !string.Equals(amb,ambiente==1?"PRUEBAS":"PRODUCCION",StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(amb,ambiente==1?"PRUEBAS":"PRODUCCIÓN",StringComparison.OrdinalIgnoreCase) && amb!=ambiente.ToString(CultureInfo.InvariantCulture)) return false;
            var comp=a.Elements().SingleOrDefault(x=>x.Name.LocalName=="comprobante");
            if(comp is null) return false;
            XElement? doc=comp.Elements().SingleOrDefault();
            if(doc is null)
            {
                using var inner=new MemoryStream(Encoding.UTF8.GetBytes(comp.Value),false);
                doc=LeerXml(inner).Root;
            }
            if(doc?.Name.LocalName!=(nota?"notaCredito":"factura"))return false;
            var tributaria=doc.Elements().SingleOrDefault(x=>x.Name.LocalName=="infoTributaria");
            if(tributaria is null || Campo(tributaria,"claveAcceso")!=clave || Campo(tributaria,"ambiente")!=ambiente.ToString(CultureInfo.InvariantCulture) ||
                Campo(tributaria,"codDoc")!=(nota?"04":"01") || Campo(tributaria,"ruc")!=clave![10..23] ||
                Campo(tributaria,"estab")!=clave[24..27] || Campo(tributaria,"ptoEmi")!=clave[27..30] || Campo(tributaria,"secuencial")!=clave[30..39])return false;
            // No reconstruir un XML sin firma ni tratar un comprobante no firmado como autorizado.
            XNamespace ds="http://www.w3.org/2000/09/xmldsig#";
            return doc.Descendants(ds+"Signature").Any(sig=>!string.IsNullOrWhiteSpace(sig.Element(ds+"SignatureValue")?.Value));
        }
        catch(Exception ex) when(ex is XmlException or InvalidOperationException or ArgumentException){return false;}
    }

    public static async Task<byte[]?> LeerAsync(IWebHostEnvironment env,bool nota,int id,string? ruc,string? serie,string? secuencial,string? clave,string? autorizacion,int ambiente)
    {
        ruc=ruc?.Trim();serie=serie?.Trim();secuencial=secuencial?.Trim();
        if(id<=0 || !Digitos(ruc,13) || serie is null || !Regex.IsMatch(serie,@"^\d{6}$|^\d{3}-\d{3}$") ||
            secuencial is null || !Regex.IsMatch(secuencial,@"^\d{1,9}$") || !Digitos(clave?.Trim(),49))return null;
        clave=clave!.Trim();
        if(ruc!=clave[10..23] || serie.Replace("-","")!=clave[24..30] || secuencial.PadLeft(9,'0')!=clave[30..39])return null;
        var paths=new List<string>();
        if(nota)
        {
            var nombre=$"{ruc}_04_{secuencial.PadLeft(9,'0')}.xml";
            paths.Add(Path.Combine(env.ContentRootPath,"App_Data","DocumentosPrivados","notas_de_credito",id.ToString(CultureInfo.InvariantCulture),"autorizado.xml"));
            paths.Add(Path.Combine(env.ContentRootPath,"App_Data","DocumentosPrivados","notas_de_credito",nombre));
            if(!string.IsNullOrWhiteSpace(env.WebRootPath))paths.Add(Path.Combine(env.WebRootPath,"notas_de_credito",nombre));
        }
        else
        {
            var nombre=$"{ruc}_{serie}_{secuencial}.xml";
            paths.Add(Path.Combine(AlmacenFacturas.Directorio(env,id),nombre));
            if(!string.IsNullOrWhiteSpace(env.WebRootPath))paths.Add(Path.Combine(env.WebRootPath,"FacturasGeneradas",nombre));
        }
        foreach(var path in paths)
        {
            try
            {
                var file=new FileInfo(path);
                if(!file.Exists || file.Length<=0 || file.Length>MaxBytes)continue;
                byte[] bytes=await File.ReadAllBytesAsync(path);
                if(Coincide(bytes,nota,clave,autorizacion,ambiente))return bytes;
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){ }
        }
        return null;
    }

    // Conserva la respuesta original en una carpeta por ID; nunca modifica el XML histórico ni la factura.
    public static async Task<bool> ConservarNotaAsync(IWebHostEnvironment env,int sec,string? clave,string? autorizacion,string? xml)
    {
        if(sec<=0 || !Digitos(clave?.Trim(),49) || string.IsNullOrWhiteSpace(xml))return false;
        clave=clave!.Trim();
        int ambiente=clave[23]-'0';
        var bytes=Encoding.UTF8.GetBytes(xml);
        if(!Coincide(bytes,true,clave,autorizacion,ambiente))return false;
        var folder=Path.Combine(env.ContentRootPath,"App_Data","DocumentosPrivados","notas_de_credito",sec.ToString(CultureInfo.InvariantCulture));
        var path=Path.Combine(folder,"autorizado.xml");
        try
        {
            Directory.CreateDirectory(folder);
            // CreateNew: no sobrescribir un XML autorizado anterior.
            await using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            await output.WriteAsync(bytes);
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
}
