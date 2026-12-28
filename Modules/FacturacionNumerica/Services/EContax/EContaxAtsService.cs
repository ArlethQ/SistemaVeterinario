using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;

namespace Simetric.Services.EContax;

public sealed class AtsCompraDetalleDto
{
    public int IdCompra { get; set; }
    public string CodSustento { get; set; } = "01";
    public string TpIdProv { get; set; } = "01";
    public string IdProv { get; set; } = string.Empty;
    public string NombreProveedor { get; set; } = string.Empty;
    public string TipoComprobante { get; set; } = "01";
    public DateTime FechaEmision { get; set; }
    public DateTime FechaRegistro { get; set; }
    public string Establecimiento { get; set; } = "001";
    public string PuntoEmision { get; set; } = "001";
    public string Secuencial { get; set; } = "000000001";
    public string Autorizacion { get; set; } = string.Empty;
    public decimal BaseNoGraIva { get; set; }
    public decimal BaseImponible { get; set; }
    public decimal BaseImpGrav { get; set; }
    public decimal BaseImpExe { get; set; }
    public decimal MontoIce { get; set; }
    public decimal MontoIva { get; set; }
    public decimal ValRetBien10 { get; set; }
    public decimal ValRetServ20 { get; set; }
    public decimal ValorRetBienes30 { get; set; }
    public decimal ValRetServ50 { get; set; }
    public decimal ValorRetServicios70 { get; set; }
    public decimal ValRetServ100 { get; set; }
    public string FormaPago { get; set; } = "20";
    public decimal TotalCompra => Math.Round(BaseNoGraIva + BaseImponible + BaseImpGrav + BaseImpExe + MontoIce + MontoIva, 2);
    public List<AtsAirDetalleDto> RetencionesFuente { get; set; } = [];
    public string? EstabRetencion { get; set; }
    public string? PtoEmiRetencion { get; set; }
    public string? SecRetencion { get; set; }
    public string? AutRetencion { get; set; }
    public DateTime? FechaEmiRet { get; set; }
}

public sealed class AtsAirDetalleDto
{
    public string CodRetAir { get; set; } = "332";
    public decimal BaseImpAir { get; set; }
    public decimal PorcentajeAir { get; set; }
    public decimal ValRetAir { get; set; }
}

public sealed class AtsVentaDetalleDto
{
    public string TpIdCliente { get; set; } = "07";
    public string IdCliente { get; set; } = "9999999999999";
    public string NombreCliente { get; set; } = "CONSUMIDOR FINAL";
    public string TipoComprobante { get; set; } = "18";
    public string TipoEmision { get; set; } = "E";
    public int NumeroComprobantes { get; set; }
    public decimal BaseNoGraIva { get; set; }
    public decimal BaseImponible { get; set; }
    public decimal BaseImpGrav { get; set; }
    public decimal MontoIva { get; set; }
    public decimal MontoIce { get; set; }
    public decimal ValorRetIva { get; set; }
    public decimal ValorRetRenta { get; set; }
    public List<string> FormasPago { get; set; } = ["01"];
    public decimal TotalVenta => Math.Round(BaseNoGraIva + BaseImponible + BaseImpGrav + MontoIva + MontoIce, 2);
}

public sealed class AtsEstablecimientoDto
{
    public string CodEstab { get; set; } = "001";
    public decimal VentasEstab { get; set; }
    public decimal IvaComp { get; set; }
}

public sealed class AtsAnuladoDto
{
    public string TipoComprobante { get; set; } = "01";
    public string Establecimiento { get; set; } = "001";
    public string PuntoEmision { get; set; } = "001";
    public string SecuencialInicio { get; set; } = "000000001";
    public string SecuencialFin { get; set; } = "000000001";
    public string Autorizacion { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}

public sealed class AtsResultadoDto
{
    public string RucInformante { get; set; } = string.Empty;
    public string RazonSocial { get; set; } = string.Empty;
    public int Anio { get; set; }
    public int Mes { get; set; }
    public string PeriodoEtiqueta { get; set; } = string.Empty;
    public string NumEstabRuc { get; set; } = "001";
    public decimal TotalVentasReportadas { get; set; }
    public decimal TotalVentasFisicas { get; set; }
    public bool EsSemestral { get; set; }
    public bool IncluyeVentasElectronicas { get; set; }
    public bool EstablecimientosVerificados { get; set; }
    public List<string> ErroresExportacion { get; set; } = [];
    public decimal TotalCompras { get; set; }
    public decimal TotalIvaCompras { get; set; }
    public decimal TotalIvaVentas { get; set; }
    public decimal TotalRetencionesFuente { get; set; }
    public decimal TotalRetencionesIva { get; set; }
    public List<AtsCompraDetalleDto> Compras { get; set; } = [];
    public List<AtsVentaDetalleDto> Ventas { get; set; } = [];
    public List<AtsEstablecimientoDto> Establecimientos { get; set; } = [];
    public List<AtsAnuladoDto> Anulados { get; set; } = [];
    public List<string> Alertas { get; set; } = [];
}

public sealed class EContaxAtsService
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;

    public EContaxAtsService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
    }

    public async Task<AtsResultadoDto> GenerarResumenAsync(
        int userId,
        int anio,
        int mes,
        bool incluirVentasElectronicas = false,
        bool esSemestral = false,
        int semestre = 1)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);

        DateTime inicio, fin;
        int mesXml;
        string etiqueta;
        if (esSemestral)
        {
            var mesInicio = semestre == 2 ? 7 : 1;
            var mesFin = semestre == 2 ? 12 : 6;
            inicio = new DateTime(anio, mesInicio, 1);
            fin = new DateTime(anio, mesFin, 1).AddMonths(1);
            mesXml = mesFin;
            etiqueta = semestre == 2 ? $"Semestre 2 ({anio}: Jul–Dic)" : $"Semestre 1 ({anio}: Ene–Jun)";
        }
        else
        {
            mes = Math.Clamp(mes, 1, 12);
            inicio = new DateTime(anio, mes, 1);
            fin = inicio.AddMonths(1);
            mesXml = mes;
            etiqueta = $"{anio}-{mes:00}";
        }

        // 1. Emisor informante
        // Un ATS corresponde a un único contribuyente. Nunca buscar emisores de otra empresa
        // ni reutilizar un RUC coincidente de otro tenant.
        var emisores = await db.Emisores.AsNoTracking()
            .Where(e => e.IdEmpresa == actor.IdEmpresa && e.Estado && !e.EsEmisorSistema)
            .OrderBy(e => e.Codigo)
            .Select(e => new { e.Codigo, e.Ruc, e.RazonSocial, e.CodEstablecimiento })
            .ToListAsync();
        var emisor = emisores.FirstOrDefault();
        var rucsActivos = emisores.Select(e => SoloDigitos(e.Ruc)).Distinct().ToList();
        if (rucsActivos.Count != 1 || emisor is null || SoloDigitos(emisor.Ruc).Length != 13)
            throw new InvalidOperationException("Configura un único RUC informante activo de esta empresa antes de generar el ATS.");

        // Una localidad clínica no equivale a un establecimiento de RUC. Se usan
        // los códigos fiscales del emisor y las series de emisión de cajas activas,
        // sin contar un punto de emisión o una sucursal interna como otro establecimiento.
        var cajasActivas = await db.Caja.AsNoTracking()
            .Where(c => c.IdEmpresa == actor.IdEmpresa && c.Estado == true && c.EsCajaSistema != true)
            .Select(c => new { c.SerieFactura, c.SerieNotasCred, c.SerieDebitos, c.SerieGuia, c.SerieCompras })
            .ToListAsync();
        var codigosFiscales = emisores.Select(e => NormalizarCodigoEstablecimiento(e.CodEstablecimiento))
            .Concat(cajasActivas.SelectMany(c => new[] { c.SerieFactura, c.SerieNotasCred, c.SerieDebitos, c.SerieGuia, c.SerieCompras })
                               .Select(ExtraerEstablecimientoFiscal))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var resultado = new AtsResultadoDto
        {
            RucInformante = SoloDigitos(emisor?.Ruc),
            RazonSocial = LimpiarTextoSri(emisor?.RazonSocial ?? "RAZON SOCIAL NO CONFIGURADA"),
            Anio = anio,
            Mes = mesXml,
            PeriodoEtiqueta = etiqueta,
            EsSemestral = esSemestral,
            IncluyeVentasElectronicas = incluirVentasElectronicas
        };

        if (resultado.RucInformante.Length != 13)
            resultado.Alertas.Add("El RUC del Emisor no tiene 13 dígitos válidos. Verifica la configuración del Emisor.");

        var clientesMap = await db.Clientes.AsNoTracking()
            .Where(c => c.Idempresa == actor.IdEmpresa || (c.Idempresa == null && c.Usuario == userId))
            .ToDictionaryAsync(c => c.Codcliente);

        // 2. COMPRAS (Facturas de compra + Liquidaciones de compra activas)
        var comprasDb = await db.ComprasFacturas.AsNoTracking()
            .Where(c => (c.IdEmpresa == actor.IdEmpresa || (c.IdEmpresa == null && c.Usuario == userId))
                        && c.Estado == true
                        && ((c.FchAutorizacion != null && c.FchAutorizacion >= inicio && c.FchAutorizacion < fin)
                            || (c.FchAutorizacion == null && c.FechaRegistro != null && c.FechaRegistro >= inicio && c.FechaRegistro < fin)))
            .OrderBy(c => c.FchAutorizacion ?? c.FechaRegistro)
            .ToListAsync();

        var idsCompras = comprasDb.Select(c => c.CodFactura).ToList();
        var retsDb = idsCompras.Count == 0
            ? []
            : await db.ComprasRetValor.AsNoTracking()
                .Where(r => r.IdCompra != null && idsCompras.Contains(r.IdCompra.Value) && (r.Estado == null || r.Estado == true))
                .ToListAsync();

        var retInfoIds = retsDb.Where(r => r.IdRetencionInfo is > 0).Select(r => r.IdRetencionInfo!.Value).Distinct().ToList();
        var retInfoMap = retInfoIds.Count == 0
            ? new Dictionary<int, Simetric.Models.RetencionInfo>()
            : await db.RetencionInfo.AsNoTracking()
                .Where(ri => retInfoIds.Contains(ri.Sec))
                .ToDictionaryAsync(ri => ri.Sec);

        var retRentaCatalogo = await db.RetencionRenta.AsNoTracking().ToListAsync();

        foreach (var c in comprasDb)
        {
            clientesMap.TryGetValue(c.CodClientes ?? 0, out var prov);
            var idProv = SoloDigitos(prov?.Numeroidentificacion);
            if (string.IsNullOrWhiteSpace(idProv))
            {
                idProv = "9999999999999";
                resultado.Alertas.Add($"Compra #{c.CodFactura} ({c.NumFactura}): proveedor sin identificación válida.");
            }

            var (estab, pto) = ExtraerSerie(c.Serie);
            var sec = SoloDigitos(c.NumFactura).PadLeft(9, '0');
            if (sec.Length > 9) sec = sec[^9..];

            var aut = SoloDigitos(!string.IsNullOrWhiteSpace(c.NumAutorizacion) ? c.NumAutorizacion : c.CodClave);
            if (aut.Length is not (10 or 37 or 49))
                resultado.Alertas.Add($"Compra {estab}-{pto}-{sec}: número de autorización incompleto ({aut.Length} dígitos).");

            var base0 = Math.Round(c.Subtotal0 ?? c.SubCeroTotal ?? 0m, 2);
            var baseGrav = Math.Round(c.Subtotal12 ?? c.SubDoceTotal ?? 0m, 2);
            var baseNoObj = Math.Round(c.NoImp ?? 0m, 2);
            var baseEx = Math.Round(c.ExIva ?? 0m, 2);
            var iva = Math.Round(c.Iva ?? 0m, 2);
            var ice = Math.Round(c.ValorICE ?? 0m, 2);

            if (base0 == 0m && baseGrav == 0m && (c.Subtotal ?? 0m) > 0m)
            {
                if (iva > 0m) baseGrav = Math.Round(c.Subtotal!.Value, 2);
                else base0 = Math.Round(c.Subtotal!.Value, 2);
            }

            var tipoComp = string.Equals(c.CodDocumento, "03", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(c.TipoDocumento, "LIQ", StringComparison.OrdinalIgnoreCase)
                ? "03"
                : "01";

            var item = new AtsCompraDetalleDto
            {
                IdCompra = c.CodFactura,
                CodSustento = iva > 0m ? "01" : "02",
                TpIdProv = ResolverTipoIdProveedor(idProv),
                IdProv = idProv,
                NombreProveedor = LimpiarTextoSri(prov?.Nombrerazonsocial ?? $"{prov?.Nombres} {prov?.Apellidos}".Trim()),
                TipoComprobante = tipoComp,
                FechaEmision = (c.FchAutorizacion ?? c.FechaRegistro ?? inicio).Date,
                FechaRegistro = (c.FechaRegistro ?? c.FchAutorizacion ?? inicio).Date,
                Establecimiento = estab,
                PuntoEmision = pto,
                Secuencial = sec,
                Autorizacion = string.IsNullOrWhiteSpace(aut) ? "9999999999" : aut,
                BaseNoGraIva = baseNoObj,
                BaseImponible = base0,
                BaseImpGrav = baseGrav,
                BaseImpExe = baseEx,
                MontoIce = ice,
                MontoIva = iva,
                FormaPago = NormalizarFormaPagoSri(c.TipoPago)
            };

            // Retenciones asociadas a esta compra
            var retsCompra = retsDb.Where(r => r.IdCompra == c.CodFactura).ToList();
            foreach (var r in retsCompra)
            {
                var tipoRet = (r.Tipo ?? string.Empty).Trim().ToUpperInvariant();
                var pct = Math.Round(r.PorcentajeRetencion ?? 0m, 2);
                var valRet = Math.Round(r.ValorRetenido ?? r.Valor ?? 0m, 2);
                var baseRet = Math.Round(r.Base ?? 0m, 2);

                if (tipoRet.Contains("IVA") || tipoRet == "2")
                {
                    if (pct == 10m) item.ValRetBien10 += valRet;
                    else if (pct == 20m) item.ValRetServ20 += valRet;
                    else if (pct == 30m) item.ValorRetBienes30 += valRet;
                    else if (pct == 50m) item.ValRetServ50 += valRet;
                    else if (pct == 70m) item.ValorRetServicios70 += valRet;
                    else if (pct == 100m) item.ValRetServ100 += valRet;
                    else item.ValorRetServicios70 += valRet;
                }
                else
                {
                    var codAir = ResolverCodigoAir(r.IdRet, pct, retRentaCatalogo);
                    item.RetencionesFuente.Add(new AtsAirDetalleDto
                    {
                        CodRetAir = codAir,
                        BaseImpAir = baseRet > 0 ? baseRet : Math.Round(base0 + baseGrav + baseNoObj + baseEx, 2),
                        PorcentajeAir = pct,
                        ValRetAir = valRet
                    });
                }

                if (string.IsNullOrWhiteSpace(item.SecRetencion))
                {
                    Simetric.Models.RetencionInfo? ri = null;
                    if (r.IdRetencionInfo is > 0) retInfoMap.TryGetValue(r.IdRetencionInfo.Value, out ri);
                    var (rEst, rPto) = ExtraerSerie(ri?.Serie ?? r.Serie);
                    var rSec = SoloDigitos(ri?.NumRetencion ?? r.NumSri?.ToString()).PadLeft(9, '0');
                    if (rSec.Length > 9) rSec = rSec[^9..];
                    var rAut = SoloDigitos(ri?.NumAutorizacion ?? ri?.Clave ?? r.Autorizacion);
                    if (rSec != "000000000")
                    {
                        item.EstabRetencion = rEst;
                        item.PtoEmiRetencion = rPto;
                        item.SecRetencion = rSec;
                        item.AutRetencion = string.IsNullOrWhiteSpace(rAut) ? "9999999999" : rAut;
                        item.FechaEmiRet = (ri?.Fecha ?? item.FechaEmision).Date;
                    }
                }
            }

            if (item.RetencionesFuente.Count == 0 && (base0 + baseGrav + baseNoObj + baseEx) > 0m)
            {
                // El SRI exige al menos un registro AIR (código 332 con 0%) cuando no hubo retención en fuente
                item.RetencionesFuente.Add(new AtsAirDetalleDto
                {
                    CodRetAir = "332",
                    BaseImpAir = Math.Round(base0 + baseGrav + baseNoObj + baseEx, 2),
                    PorcentajeAir = 0m,
                    ValRetAir = 0m
                });
            }

            resultado.Compras.Add(item);
        }

        // 3. VENTAS (Facturas + Notas de Crédito + Notas de Débito activas)
        var facturasDb = await db.Facturas.AsNoTracking()
            .Where(f => (f.Idempresa == actor.IdEmpresa || (f.Idempresa == null && f.Idusuario == userId))
                        && f.Estado == true
                        && ((f.Fchautorizacion != null && f.Fchautorizacion >= inicio && f.Fchautorizacion < fin)
                            || (f.Fchautorizacion == null && f.Fechaentrega != null && f.Fechaentrega >= inicio && f.Fechaentrega < fin)))
            .ToListAsync();

        var ncsDb = await db.NotaCreditos.AsNoTracking()
            .Where(n => (n.IdEmpresa == actor.IdEmpresa || (n.IdEmpresa == null && n.Usuario == userId))
                        && n.Estado == true
                        && n.FchAutorizacion != null && n.FchAutorizacion >= inicio && n.FchAutorizacion < fin)
            .ToListAsync();

        var ndsDb = await db.NotaDebitos.AsNoTracking()
            .Where(n => (n.IdEmpresa == actor.IdEmpresa || (n.IdEmpresa == null && n.Usuario == userId))
                        && (n.Estado == null || (n.Estado != "0" && n.Estado != "false" && n.Estado != "ANULADO"))
                        && n.FchAutorizacion != null && n.FchAutorizacion >= inicio && n.FchAutorizacion < fin)
            .ToListAsync();

        var ventasAgrupadas = new Dictionary<string, AtsVentaDetalleDto>(StringComparer.OrdinalIgnoreCase);
        var estabsDict = codigosFiscales.ToDictionary(c => c, _ => 0m, StringComparer.Ordinal);

        void AgregarVenta(int? codCli, string tipoComp, string? serie, decimal bNoObj, decimal b0, decimal bGrav, decimal iva, string? formaPago)
        {
            clientesMap.TryGetValue(codCli ?? 0, out var cli);
            var idCli = SoloDigitos(cli?.Numeroidentificacion);
            var (tpCli, idNorm) = ResolverTipoIdCliente(idCli);
            var nombre = tpCli == "07"
                ? "CONSUMIDOR FINAL"
                : LimpiarTextoSri(cli?.Nombrerazonsocial ?? $"{cli?.Nombres} {cli?.Apellidos}".Trim());

            var key = $"{tpCli}|{idNorm}|{tipoComp}|E";
            if (!ventasAgrupadas.TryGetValue(key, out var agg))
            {
                agg = new AtsVentaDetalleDto
                {
                    TpIdCliente = tpCli,
                    IdCliente = idNorm,
                    NombreCliente = nombre,
                    TipoComprobante = tipoComp,
                    TipoEmision = "E",
                    FormasPago = []
                };
                ventasAgrupadas[key] = agg;
            }

            agg.NumeroComprobantes++;
            agg.BaseNoGraIva += Math.Round(bNoObj, 2);
            agg.BaseImponible += Math.Round(b0, 2);
            agg.BaseImpGrav += Math.Round(bGrav, 2);
            agg.MontoIva += Math.Round(iva, 2);

            var fp = NormalizarFormaPagoSri(formaPago);
            if (!agg.FormasPago.Contains(fp)) agg.FormasPago.Add(fp);

            var estab = ExtraerEstablecimientoFiscal(serie);
            if (estab is null || !estabsDict.ContainsKey(estab))
            {
                var error = estab is null
                    ? "Hay ventas con serie fiscal inválida o faltante."
                    : $"Hay ventas del establecimiento {estab}, que no figura en la configuración fiscal activa de esta empresa.";
                if (!resultado.ErroresExportacion.Contains(error))
                    resultado.ErroresExportacion.Add(error);
                return;
            }
            var signo = tipoComp == "04" ? -1m : 1m;
            // Usar los mismos tres importes redondeados que se agregan al detalle de ventas.
            estabsDict[estab] += signo * (Math.Round(bNoObj, 2) + Math.Round(b0, 2) + Math.Round(bGrav, 2));
        }

        if (incluirVentasElectronicas)
        {
            foreach (var f in facturasDb)
            {
                var b0 = f.Subtotal0 ?? f.Subcerototal ?? 0m;
                var bGrav = f.Subtotal12 ?? f.Subdocetotal ?? 0m;
                var bNoObj = f.Subnoimptotal ?? 0m;
                var iva = f.Iva ?? 0m;
                if (b0 == 0m && bGrav == 0m && (f.Subtotal ?? 0m) > 0m)
                {
                    if (iva > 0m) bGrav = f.Subtotal!.Value;
                    else b0 = f.Subtotal!.Value;
                }
                AgregarVenta(f.Codclientes, "18", f.Serie, bNoObj, b0, bGrav, iva, f.Tipopago);
            }

            foreach (var nc in ncsDb)
            {
                var sub = nc.Subtotal ?? 0m;
                var iva = nc.Iva ?? 0m;
                AgregarVenta(nc.CodClientes, "04", nc.Serie, 0m, iva > 0 ? 0m : sub, iva > 0 ? sub : 0m, iva, "20");
            }

            foreach (var nd in ndsDb)
            {
                var b0 = nd.Subtotal0 ?? 0m;
                var bGrav = nd.Subtotal12 ?? (nd.Iva > 0 ? nd.Subtotal ?? 0m : 0m);
                if (b0 == 0m && bGrav == 0m) b0 = nd.Subtotal ?? 0m;
                AgregarVenta(nd.CodClientes, "05", nd.Serie, 0m, b0, bGrav, nd.Iva ?? 0m, "20");
            }
        }

        resultado.Ventas = ventasAgrupadas.Values.OrderBy(v => v.TipoComprobante).ThenBy(v => v.IdCliente).ToList();
        if (estabsDict.Count == 0)
            resultado.ErroresExportacion.Add("No hay establecimientos fiscales activos configurados para este RUC.");
        resultado.Establecimientos = estabsDict
            .OrderBy(x => x.Key)
            .Select(x => new AtsEstablecimientoDto { CodEstab = x.Key, VentasEstab = Math.Round(x.Value, 2), IvaComp = 0m })
            .ToList();
        resultado.NumEstabRuc = resultado.Establecimientos.Count.ToString("000", Inv);

        // 4. ANULADOS
        var facAnuladas = await db.Facturas.AsNoTracking()
            .Where(f => (f.Idempresa == actor.IdEmpresa || (f.Idempresa == null && f.Idusuario == userId))
                        && f.Estado == false
                        && ((f.Fchautorizacion != null && f.Fchautorizacion >= inicio && f.Fchautorizacion < fin)
                            || (f.Fchautorizacion == null && f.Fechaentrega != null && f.Fechaentrega >= inicio && f.Fechaentrega < fin)))
            .ToListAsync();

        foreach (var f in facAnuladas)
        {
            var (est, pto) = ExtraerSerie(f.Serie);
            var sec = SoloDigitos(f.Numfactura).PadLeft(9, '0');
            if (sec.Length > 9) sec = sec[^9..];
            var aut = SoloDigitos(!string.IsNullOrWhiteSpace(f.Numautorizacion) ? f.Numautorizacion : f.Codclave);
            resultado.Anulados.Add(new AtsAnuladoDto
            {
                TipoComprobante = "01",
                Establecimiento = est,
                PuntoEmision = pto,
                SecuencialInicio = sec,
                SecuencialFin = sec,
                Autorizacion = string.IsNullOrWhiteSpace(aut) ? "9999999999" : aut,
                Fecha = (f.Fchautorizacion ?? f.Fechaentrega ?? inicio).Date
            });
        }

        // Totales resumen
        resultado.TotalCompras = Math.Round(resultado.Compras.Sum(x => x.TotalCompra), 2);
        resultado.TotalIvaCompras = Math.Round(resultado.Compras.Sum(x => x.MontoIva), 2);
        resultado.TotalRetencionesFuente = Math.Round(resultado.Compras.SelectMany(x => x.RetencionesFuente).Sum(r => r.ValRetAir), 2);
        resultado.TotalRetencionesIva = Math.Round(resultado.Compras.Sum(x =>
            x.ValRetBien10 + x.ValRetServ20 + x.ValorRetBienes30 + x.ValRetServ50 + x.ValorRetServicios70 + x.ValRetServ100), 2);
        resultado.TotalVentasReportadas = Math.Round(resultado.Ventas.Sum(v => (v.TipoComprobante == "04" ? -1m : 1m) * (v.BaseNoGraIva + v.BaseImponible + v.BaseImpGrav)), 2);
        resultado.TotalIvaVentas = Math.Round(resultado.Ventas.Sum(v => (v.TipoComprobante == "04" ? -1m : 1m) * v.MontoIva), 2);
        resultado.TotalVentasFisicas = 0m; // El módulo no importa ventas físicas.
        if (!incluirVentasElectronicas)
            resultado.Alertas.Add("No se reportan las ventas electrónicas en este anexo. Confirma con contabilidad si cumplen la excepción de la ficha técnica del SRI y si existen ventas físicas que deban incorporarse.");
        resultado.Alertas.Add("Los establecimientos se deducen de la configuración fiscal local. Contrasta esta lista con el RUC activo del SRI; el sistema no consulta su catastro.");
        if (resultado.TotalVentasReportadas != resultado.Establecimientos.Sum(e => e.VentasEstab))
            resultado.ErroresExportacion.Add("El total de ventas reportado no concuerda con los establecimientos configurados.");

        return resultado;
    }

    public string ConstruirXmlAts(AtsResultadoDto ats)
    {
        static string F(decimal v) => Math.Round(v, 2).ToString("0.00", Inv);
        static string D(DateTime d) => d.ToString("dd/MM/yyyy", Inv);

        ValidarExportacionVentas(ats);
        var root = new XElement("iva",
            new XElement("TipoIDInformante", "R"),
            new XElement("IdInformante", ats.RucInformante),
            new XElement("razonSocial", LimpiarTextoSri(ats.RazonSocial)),
            new XElement("Anio", ats.Anio.ToString("0000", Inv)),
            new XElement("Mes", ats.Mes.ToString("00", Inv)),
            ats.EsSemestral ? new XElement("regimenMicroempresa", "SI") : null,
            new XElement("numEstabRuc", ats.NumEstabRuc),
            new XElement("totalVentas", F(ats.TotalVentasReportadas)),
            new XElement("codigoOperativo", "IVA")
        );

        if (ats.Compras.Count > 0)
        {
            var comprasEl = new XElement("compras");
            foreach (var c in ats.Compras)
            {
                var det = new XElement("detalleCompras",
                    new XElement("codSustento", c.CodSustento),
                    new XElement("tpIdProv", c.TpIdProv),
                    new XElement("idProv", c.IdProv),
                    new XElement("tipoComprobante", c.TipoComprobante),
                    new XElement("parteRel", "NO"),
                    new XElement("fechaRegistro", D(c.FechaRegistro)),
                    new XElement("establecimiento", c.Establecimiento),
                    new XElement("puntoEmision", c.PuntoEmision),
                    new XElement("secuencial", c.Secuencial),
                    new XElement("fechaEmision", D(c.FechaEmision)),
                    new XElement("autorizacion", c.Autorizacion),
                    new XElement("baseNoGraIva", F(c.BaseNoGraIva)),
                    new XElement("baseImponible", F(c.BaseImponible)),
                    new XElement("baseImpGrav", F(c.BaseImpGrav)),
                    new XElement("baseImpExe", F(c.BaseImpExe)),
                    new XElement("montoIce", F(c.MontoIce)),
                    new XElement("montoIva", F(c.MontoIva)),
                    new XElement("valRetBien10", F(c.ValRetBien10)),
                    new XElement("valRetServ20", F(c.ValRetServ20)),
                    new XElement("valorRetBienes", F(c.ValorRetBienes30)),
                    new XElement("valRetServ50", F(c.ValRetServ50)),
                    new XElement("valorRetServicios", F(c.ValorRetServicios70)),
                    new XElement("valRetServ100", F(c.ValRetServ100)),
                    new XElement("totbasesImpReemb", "0.00"),
                    new XElement("pagoExterior",
                        new XElement("pagoLocExt", "01"),
                        new XElement("paisEfecPago", "NA"),
                        new XElement("aplicConvDobTrib", "NA"),
                        new XElement("pagExtSujRetNorLeg", "NA")
                    )
                );

                if (c.TotalCompra >= 500m || !string.IsNullOrWhiteSpace(c.FormaPago))
                {
                    det.Add(new XElement("formasDePago",
                        new XElement("formaPago", NormalizarFormaPagoSri(c.FormaPago))));
                }

                if (c.RetencionesFuente.Count > 0)
                {
                    var airEl = new XElement("air");
                    foreach (var r in c.RetencionesFuente)
                    {
                        airEl.Add(new XElement("detalleAir",
                            new XElement("codRetAir", r.CodRetAir),
                            new XElement("baseImpAir", F(r.BaseImpAir)),
                            new XElement("porcentajeAir", F(r.PorcentajeAir)),
                            new XElement("valRetAir", F(r.ValRetAir))
                        ));
                    }
                    det.Add(airEl);
                }

                if (!string.IsNullOrWhiteSpace(c.SecRetencion))
                {
                    det.Add(new XElement("estabRetencion1", c.EstabRetencion ?? "001"));
                    det.Add(new XElement("ptoEmiRetencion1", c.PtoEmiRetencion ?? "001"));
                    det.Add(new XElement("secRetencion1", c.SecRetencion));
                    det.Add(new XElement("autRetencion1", c.AutRetencion ?? "9999999999"));
                    det.Add(new XElement("fechaEmiRet1", D(c.FechaEmiRet ?? c.FechaEmision)));
                }

                comprasEl.Add(det);
            }
            root.Add(comprasEl);
        }

        if (ats.Ventas.Count > 0)
        {
            var ventasEl = new XElement("ventas");
            foreach (var v in ats.Ventas)
            {
                var detV = new XElement("detalleVentas",
                    new XElement("tpIdCliente", v.TpIdCliente),
                    new XElement("idCliente", v.IdCliente),
                    v.TpIdCliente != "07" ? new XElement("parteRelVtas", "NO") : null,
                    new XElement("tipoComprobante", v.TipoComprobante),
                    new XElement("tipoEmision", v.TipoEmision),
                    new XElement("numeroComprobantes", v.NumeroComprobantes.ToString(Inv)),
                    new XElement("baseNoGraIva", F(v.BaseNoGraIva)),
                    new XElement("baseImponible", F(v.BaseImponible)),
                    new XElement("baseImpGrav", F(v.BaseImpGrav)),
                    new XElement("montoIva", F(v.MontoIva)),
                    new XElement("montoIce", F(v.MontoIce)),
                    new XElement("valorRetIva", F(v.ValorRetIva)),
                    new XElement("valorRetRenta", F(v.ValorRetRenta))
                );

                if (v.TipoComprobante != "04" && v.FormasPago.Count > 0)
                {
                    var fps = new XElement("formasDePago");
                    foreach (var fp in v.FormasPago)
                        fps.Add(new XElement("formaPago", fp));
                    detV.Add(fps);
                }

                ventasEl.Add(detV);
            }
            root.Add(ventasEl);
        }

        if (ats.Establecimientos.Count > 0)
        {
            var estEl = new XElement("ventasEstablecimiento");
            foreach (var e in ats.Establecimientos)
            {
                estEl.Add(new XElement("ventaEst",
                    new XElement("codEstab", e.CodEstab),
                    new XElement("ventasEstab", F(e.VentasEstab)),
                    new XElement("ivaComp", F(e.IvaComp))
                ));
            }
            root.Add(estEl);
        }

        if (ats.Anulados.Count > 0)
        {
            var anulEl = new XElement("anulados");
            foreach (var a in ats.Anulados)
            {
                anulEl.Add(new XElement("detalleAnulados",
                    new XElement("tipoComprobante", a.TipoComprobante),
                    new XElement("establecimiento", a.Establecimiento),
                    new XElement("puntoEmision", a.PuntoEmision),
                    new XElement("secuencialInicio", a.SecuencialInicio),
                    new XElement("secuencialFin", a.SecuencialFin),
                    new XElement("autorizacion", a.Autorizacion)
                ));
            }
            root.Add(anulEl);
        }

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        using var sw = new Utf8StringWriter();
        doc.Save(sw);
        return sw.ToString();
    }

    public byte[] ConstruirZipAts(AtsResultadoDto ats, out string nombreZip)
    {
        var xml = ConstruirXmlAts(ats);
        var baseName = $"AT{ats.Mes:00}{ats.Anio:0000}";
        nombreZip = $"{baseName}.zip";

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry($"{baseName}.xml", CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(xml);
            entryStream.Write(bytes, 0, bytes.Length);
        }
        return ms.ToArray();
    }

    private static void ValidarExportacionVentas(AtsResultadoDto ats)
    {
        if (ats.ErroresExportacion.Count > 0)
            throw new InvalidOperationException(string.Join(" ", ats.ErroresExportacion));
        if (!Regex.IsMatch(ats.RucInformante, @"^[0-9]{10}001$"))
            throw new InvalidOperationException("El RUC informante no es válido para el formato ATS.");
        if (!ats.EstablecimientosVerificados)
            throw new InvalidOperationException("Confirma los establecimientos fiscales activos del RUC y el alcance del anexo antes de exportar.");
        if (ats.EsSemestral && ats.Mes is not (6 or 12))
            throw new InvalidOperationException("El período semestral debe corresponder a junio o diciembre.");
        if (ats.Establecimientos.Count is < 1 or > 999 ||
            ats.NumEstabRuc != ats.Establecimientos.Count.ToString("000", Inv) ||
            ats.Establecimientos.Any(e => NormalizarCodigoEstablecimiento(e.CodEstab) != e.CodEstab) ||
            ats.Establecimientos.Select(e => e.CodEstab).Distinct(StringComparer.Ordinal).Count() != ats.Establecimientos.Count)
            throw new InvalidOperationException("La cantidad o los códigos de establecimientos fiscales no son válidos.");
        var totalDetalle = Math.Round(ats.Ventas.Sum(v => (v.TipoComprobante == "04" ? -1m : 1m) *
            (v.BaseNoGraIva + v.BaseImponible + v.BaseImpGrav)), 2);
        if (ats.TotalVentasReportadas != totalDetalle ||
            ats.TotalVentasReportadas != ats.Establecimientos.Sum(e => e.VentasEstab))
            throw new InvalidOperationException("El total de ventas, el detalle y los establecimientos no cuadran.");
    }

    private static string? NormalizarCodigoEstablecimiento(string? codigo)
    {
        codigo = codigo?.Trim();
        return codigo is not null && Regex.IsMatch(codigo, @"^[0-9]{1,3}$") &&
               int.TryParse(codigo, out var valor) && valor is >= 1 and <= 999
            ? valor.ToString("000", Inv)
            : null;
    }

    private static string? ExtraerEstablecimientoFiscal(string? serie)
    {
        serie = serie?.Trim();
        if (serie is null || !Regex.IsMatch(serie, @"^[0-9]{3}-?[0-9]{3}$"))
            return null;
        return NormalizarCodigoEstablecimiento(serie[..3]);
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }

    private static string SoloDigitos(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto, @"[^\d]", "");

    private static string LimpiarTextoSri(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "SIN NOMBRE";
        var limpio = Regex.Replace(texto.Trim(), @"[^A-Za-z0-9ÁÉÍÓÚáéíóúÑñ\s\.\-&]", " ");
        limpio = Regex.Replace(limpio, @"\s+", " ").Trim();
        return limpio.Length > 300 ? limpio[..300] : limpio;
    }

    private static (string Estab, string Pto) ExtraerSerie(string? serie)
    {
        var d = SoloDigitos(serie);
        if (d.Length >= 6) return (d[..3], d[3..6]);
        if (d.Length >= 3) return (d[..3], "001");
        return ("001", "001");
    }

    private static string ResolverTipoIdProveedor(string id) => id.Length switch
    {
        13 => "01",
        10 => "02",
        _ => "03"
    };

    private static (string Tipo, string Id) ResolverTipoIdCliente(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id == "9999999999999")
            return ("07", "9999999999999");
        if (id.Length == 13) return ("04", id);
        if (id.Length == 10) return ("05", id);
        return ("06", id);
    }

    private static string NormalizarFormaPagoSri(string? fp)
    {
        var d = SoloDigitos(fp);
        return d is "01" or "15" or "16" or "17" or "18" or "19" or "20" or "21" ? d : "20";
    }

    private static string ResolverCodigoAir(int? idRet, decimal porcentaje, List<Simetric.Models.RetencionRenta> catalogo)
    {
        if (idRet is > 0)
        {
            var idStr = idRet.Value.ToString(Inv);
            var exact = catalogo.FirstOrDefault(x => string.Equals(x.Codigo?.Trim(), idStr, StringComparison.OrdinalIgnoreCase));
            if (exact != null && !string.IsNullOrWhiteSpace(exact.Codigo)) return exact.Codigo.Trim();
        }
        if (porcentaje == 0m) return "332";
        var byPct = catalogo.FirstOrDefault(x => x.Valor == porcentaje);
        return !string.IsNullOrWhiteSpace(byPct?.Codigo) ? byPct.Codigo.Trim() : "312";
    }
}
