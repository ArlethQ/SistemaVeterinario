using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace HosvetKardex.Web.Services;

public sealed class DocumentosPrivadosMiddleware(RequestDelegate siguiente)
{
    private static readonly FileExtensionContentTypeProvider Tipos = new();
    private static readonly string[] RutasClinicas =
    [
        "/consulta/autorizaciones", "/consulta/historial", "/diagnostico/bandeja", "/kardex/ordenes",
        "/quirofano/protocolo", "/quirofano/monitorizacion-anestesia", "/hospitalizacion/ficha", "/consulta/fichamedica",
        "/hospitalizacion/fichas-complementarias", "/diagnostico/laboratorio", "/diagnostico/imagenologia"
    ];
    private static readonly string[] RutasFacturacion =
    [
        "/facturacion", "/facturacion/nueva", "/facturas", "/contabilidad/facturacion/nueva", "/contabilidad/facturacion/documentos",
        "/contabilidad/reportes/documentos", "/reportes/documentos", "/e-contax/reportes/documentos", "/contabilidad/compra-documentos"
    ];

    public async Task InvokeAsync(HttpContext context, IWebHostEnvironment entorno, SesionesDocumentos sesiones,
        SessionStateService session, ISqlDataService sql, IAuthService auth, IDbContextFactory<AppDbContext> dbFactory)
    {
        var ruta = context.Request.Path.Value ?? string.Empty;
        var partes = ruta.Split('/');
        var segmentos = ruta.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        var carpeta = segmentos.FirstOrDefault()?.TrimEnd(' ', '.').ToLowerInvariant();
        var subcarpeta = segmentos.ElementAtOrDefault(1)?.TrimEnd(' ', '.').ToLowerInvariant();
        if (carpeta is "proformasgeneradas" or "reportes_documentos" || carpeta == "imagenes" && subcarpeta == "documentos")
        {
            // Los reportes y proformas se entregan desde su flujo autenticado.
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        var esComprobante = carpeta is "notas_de_credito" or "notas_de_debito" or "retenciones" or "comprobantes" ||
            carpeta == "uploads" && subcarpeta == "mermas";
        if (!esComprobante && carpeta is not ("facturasgeneradas" or "archivospacientes" or "informesupload"))
        {
            await siguiente(context);
            return;
        }

        context.Response.Headers.CacheControl = "private, no-store";
        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            context.Response.Headers.Allow = "GET, HEAD";
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return;
        }

        var sesion = sesiones.Obtener(context.Request.Cookies[SesionesDocumentos.Cookie]);
        if (sesion is null || !await session.RestaurarParaDocumentosAsync(sesion))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        if (partes.Length < 3 || partes.Skip(1).Any(SegmentoInvalido)) return;

        var extension = Path.GetExtension(partes[^1]).ToLowerInvariant();
        if (extension is not (".pdf" or ".xml" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp"
            or ".xlsx" or ".xls" or ".docx" or ".doc" or ".txt" or ".zip" or ".dcm" or ".csv" or ".bmp" or ".tiff"))
            return;

        var permisos = await auth.ObtenerPermisosNavegacionAsync(ruta: null);
        var relativa = Path.Combine(partes.Skip(1).ToArray());
        var raizPrivada = AlmacenClinicoPrivado.Raiz(entorno);
        var archivo = Path.Combine(raizPrivada, relativa);
        if (carpeta == "facturasgeneradas")
        {
            if (extension is not (".pdf" or ".xml") || !RutasFacturacion.Any(permisos.Permite)) return;
            var idFactura = await ResolverFacturaAsync(partes, session, sql, dbFactory, context.RequestAborted);
            if (idFactura is not int id) return;
            archivo = Path.Combine(raizPrivada, "FacturasGeneradas", id.ToString(System.Globalization.CultureInfo.InvariantCulture), partes[^1]);
            if (partes.Length == 3 && !File.Exists(archivo)) archivo = Path.Combine(entorno.WebRootPath, relativa);
        }
        else if (esComprobante)
        {
            if (!await AccesoComprobantes.PuedeConsultarAsync(carpeta!, partes, permisos, session, sql, dbFactory, context.RequestAborted)) return;
            if (!File.Exists(archivo)) archivo = Path.Combine(entorno.WebRootPath, relativa);
        }
        else
        {
            if (!RutasClinicas.Any(permisos.Permite) || !(carpeta == "archivospacientes"
                ? await PuedeVerArchivoPacienteAsync(partes, session, sql)
                : await PuedeVerInformeAsync(partes, session, sql))) return;
            if (!File.Exists(archivo)) archivo = Path.Combine(entorno.WebRootPath, relativa);
        }
        if (!File.Exists(archivo)) return;

        Tipos.TryGetContentType(archivo, out var tipo);
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.Headers.XContentTypeOptions = "nosniff";
        if (extension is ".xml" or ".txt" or ".csv")
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        await Results.File(archivo, tipo ?? "application/octet-stream", enableRangeProcessing: true).ExecuteAsync(context);
    }

    private static bool SegmentoInvalido(string segmento) => string.IsNullOrWhiteSpace(segmento) ||
        segmento is "." or ".." || segmento.EndsWith('.') || segmento.EndsWith(' ') ||
        segmento.Any(c => char.IsControl(c) || c is '\\' or ':' or '%' or '"' or '<' or '>' or '|' or '?' or '*');

    private static async Task<bool> PuedeVerArchivoPacienteAsync(string[] partes, SessionStateService sesion, ISqlDataService sql)
    {
        if (partes.Length < 5 || !int.TryParse(partes[2], out var nhcl) ||
            !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, sesion, nhcl)) return false;

        if (!partes[3].Equals("prequirurgicos", StringComparison.OrdinalIgnoreCase)) return true;
        return partes.Length == 6 && int.TryParse(partes[4], out var orden) &&
            await sql.ExecuteScalarAsync<int>($"""
                SELECT COUNT(*) FROM dbo.vt_ordenAtencion
                WHERE ordenAten_id = @Orden AND ordenAten_nhcl = @Nhcl AND ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes});
                """, new { Orden = orden, Nhcl = nhcl, UsuarioEmpresa = sesion.IdUser }) > 0;
    }

    private static async Task<bool> PuedeVerInformeAsync(string[] partes, SessionStateService sesion, ISqlDataService sql)
    {
        if (partes.Length == 5 && int.TryParse(partes[3], out var nhclNuevo))
            return await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, sesion, nhclNuevo);
        if (partes.Length != 4) return false;

        var origen = partes[2].ToLowerInvariant() switch
        {
            "laboratorio" => ("vt_labInformes", "labI"),
            "imagen" => ("vt_rxInformes", "rxI"),
            "ecografia" => ("vt_ecoInformes", "ecoI"),
            "endoscopia" => ("vt_endoInformes", "endoI"),
            "medicos" => ("vt_medInformes", "medI"),
            _ => (string.Empty, string.Empty)
        };
        var (tabla, prefijo) = origen;
        if (tabla.Length == 0) return false;

        var ruta = $"InformesUpload/{partes[2]}/{partes[3]}";
        return await sql.ExecuteScalarAsync<int>($"""
            IF OBJECT_ID('dbo.{tabla}', 'U') IS NULL OR COL_LENGTH('dbo.{tabla}', 'blazor_id_orden') IS NULL
                SELECT 0;
            ELSE
                EXEC sp_executesql N'
                    WITH Informes AS (
                        SELECT DISTINCT i.{prefijo}_nhcl Nhcl, ISNULL(i.blazor_id_orden, 0) Orden,
                                        ISNULL(i.estado, ''A'') Estado
                        FROM dbo.{tabla} i
                        WHERE LTRIM(RTRIM(CAST(i.{prefijo}_informe AS nvarchar(max)))) IN (@Ruta, N''/'' + @Ruta)
                    )
                    SELECT COUNT(*) FROM Informes i WHERE i.Estado = ''A''
                      AND (SELECT COUNT(DISTINCT Nhcl) FROM Informes) = 1
                      AND i.Nhcl IN ({AlcanceEmpresaClinica.Pacientes.Replace("'", "''")})
                      AND (i.Orden = 0 OR i.Orden IN ({AlcanceEmpresaClinica.Ordenes.Replace("'", "''")}));',
                    N'@Ruta nvarchar(1024), @UsuarioEmpresa int', @Ruta, @UsuarioEmpresa;
            """, new { Ruta = ruta, UsuarioEmpresa = sesion.IdUser }) > 0;
    }

    private static async Task<int?> ResolverFacturaAsync(string[] partes, SessionStateService sesion,
        ISqlDataService sql, IDbContextFactory<AppDbContext> dbFactory, CancellationToken cancelacion)
    {
        var empresa = await sql.QueryFirstOrDefaultAsync<int?>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = sesion.IdUser });
        if (empresa is not > 0) return null;

        await using var db = await dbFactory.CreateDbContextAsync(cancelacion);
        var consulta = db.Facturas.AsNoTracking();
        if (partes.Length == 4 && int.TryParse(partes[2], out var idFactura) && idFactura > 0)
        {
            consulta = consulta.Where(f => f.Codfactura == idFactura);
        }
        else if (partes.Length == 3)
        {
            var nombre = Path.GetFileNameWithoutExtension(partes[2]);
            foreach (var sufijo in new[] { "_ticket_80mm", "_ticket_50mm" })
                if (nombre.EndsWith(sufijo, StringComparison.OrdinalIgnoreCase)) nombre = nombre[..^sufijo.Length];
            var segmentos = nombre.Split('_');
            if (segmentos.Length != 3 || segmentos.Any(x => x.Length == 0)) return null;
            consulta = consulta.Where(f => f.CodemisorNavigation != null && f.CodemisorNavigation.Ruc!.Trim() == segmentos[0]
                && f.Serie!.Trim() == segmentos[1] && f.Numfactura!.Trim() == segmentos[2]);
        }
        else return null;

        var facturas = await consulta
            .Select(f => new { f.Codfactura, f.Idempresa, f.Idusuario, Sistema = f.CodemisorNavigation!.EsEmisorSistema == true })
            .Take(2).ToListAsync(cancelacion);
        // El nombre de un archivo anterior no permite distinguir dos facturas con la misma numeración.
        if (facturas.Count != 1) return null;
        var factura = facturas[0];

        if (factura.Sistema)
        {
            var historial = await db.EContaxEmpresas.Where(e => e.IdEmpresa == empresa && e.Estado)
                .Join(db.Usuarios, e => e.IdTitular, u => (int?)u.IdUsuario, (_, u) => u.HistorialComprasDocumentosJson)
                .FirstOrDefaultAsync(cancelacion);
            return RecargasDocumentosService.LeerHistorial(historial).Any(c =>
                c.IdEmpresa == empresa && c.CodFactura == factura.Codfactura) ? factura.Codfactura : null;
        }

        if (factura.Idempresa > 0 && factura.Idempresa != empresa) return null;
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(sql, sesion);
        var vinculado = await AlcanceFacturacionVeterinaria.ObtenerTitularVinculadoAsync(sql, sesion);
        if (factura.Idusuario is not int titular || (!titulares.Contains(titular) && titular != vinculado)) return null;
        if (factura.Idempresa == empresa) return factura.Codfactura;
        var contextos = await db.EContaxUsuariosContexto.Where(c => c.IdUsuario == titular && c.Estado && !c.Suspendido)
            .Select(c => c.IdEmpresa).Distinct().Take(2).ToArrayAsync(cancelacion);
        return contextos.Length == 1 && contextos[0] == empresa ? factura.Codfactura : null;
    }
}
