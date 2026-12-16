using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed record DocumentoPendienteAsientoDto(
    string ModuloOrigen,
    string TipoEtiqueta,
    int IdDocumento,
    string Referencia,
    DateTime Fecha,
    string? IdentificacionTercero,
    string NombreTercero,
    decimal Subtotal,
    decimal Descuento,
    decimal Iva,
    decimal Total,
    bool EsContado = true,
    decimal RetencionRenta = 0m,
    decimal RetencionIva = 0m,
    string? FormaPago = null);

public sealed record ResultadoGeneracionPendientesDto(
    int Generados,
    int Omitidos,
    List<string> Errores);

public sealed class EContaxAsientosPendientesService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxContabilidadService _contabilidad;

    public EContaxAsientosPendientesService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxContabilidadService contabilidad)
    {
        _dbFactory = dbFactory;
        _contabilidad = contabilidad;
    }

    public async Task<List<DocumentoPendienteAsientoDto>> ListarPendientesAsync(
        int userId,
        DateTime desde,
        DateTime hasta,
        string? moduloFiltro = null)
    {
        var actor = await _contabilidad.EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);
        var inicioDateOnly = DateOnly.FromDateTime(inicio);
        var finDateOnly = DateOnly.FromDateTime(hasta.Date);

        // Obtener IDs ya contabilizados por módulo en esta empresa (no reversados)
        var contabilizados = await db.EContaxAsientosContables.AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa && x.IdDocumentoOrigen != null && x.Estado != "REVERSADO")
            .Select(x => new { x.ModuloOrigen, IdDoc = x.IdDocumentoOrigen!.Value })
            .ToListAsync();

        var setContabilizados = new HashSet<(string Modulo, int Id)>(
            contabilizados.Select(x => (x.ModuloOrigen.ToUpperInvariant(), x.IdDoc)));

        // Emisores y usuarios pertenecientes a la empresa
        var emisoresEmpresa = await db.Emisores.AsNoTracking()
            .Where(e => e.IdEmpresa == actor.IdEmpresa)
            .Select(e => e.Codigo)
            .ToListAsync();

        var usuariosEmpresa = await db.EContaxUsuariosContexto.AsNoTracking()
            .Where(u => u.IdEmpresa == actor.IdEmpresa)
            .Select(u => u.IdUsuario)
            .Distinct()
            .ToListAsync();
        if (!usuariosEmpresa.Contains(actor.IdUsuario))
            usuariosEmpresa.Add(actor.IdUsuario);

        var clientesMap = await db.Clientes.AsNoTracking()
            .Where(c => c.Idempresa == actor.IdEmpresa || (c.Usuario != null && usuariosEmpresa.Contains(c.Usuario.Value)))
            .Select(c => new
            {
                c.Codcliente,
                c.Numeroidentificacion,
                Nombre = !string.IsNullOrWhiteSpace(c.Nombrerazonsocial)
                    ? c.Nombrerazonsocial
                    : ((c.Nombres ?? "") + " " + (c.Apellidos ?? "")).Trim()
            })
            .ToListAsync();
        var cliDict = clientesMap
            .GroupBy(c => c.Codcliente)
            .ToDictionary(g => g.Key, g => g.First());

        var pendientes = new List<DocumentoPendienteAsientoDto>();
        bool Incluir(string mod) =>
            string.IsNullOrWhiteSpace(moduloFiltro) ||
            string.Equals(moduloFiltro, "TODOS", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(moduloFiltro, mod, StringComparison.OrdinalIgnoreCase);

        // 1. FACTURAS DE VENTA
        if (Incluir("FACTURACION"))
        {
            var facturas = await db.Facturas.AsNoTracking()
                .Where(f => f.Estado == true
                    && f.Valortotal > 0
                    && f.Fchautorizacion >= inicio && f.Fchautorizacion < fin
                    && (f.Idempresa == actor.IdEmpresa
                        || (f.Codemisor != null && emisoresEmpresa.Contains(f.Codemisor.Value))
                        || (f.Idusuario != null && usuariosEmpresa.Contains(f.Idusuario.Value))))
                .OrderByDescending(f => f.Codfactura)
                .Take(500)
                .ToListAsync();

            foreach (var f in facturas)
            {
                if (setContabilizados.Contains(("FACTURACION", f.Codfactura))) continue;
                cliDict.TryGetValue(f.Codclientes ?? 0, out var cli);
                var esContado = !(f.Tiempocredito is > 0)
                    && !string.Equals(f.Estadopago, "PENDIENTE", StringComparison.OrdinalIgnoreCase);
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "FACTURACION",
                    "Factura de Venta",
                    f.Codfactura,
                    f.Numfactura ?? $"FAC-{f.Codfactura}",
                    f.Fchautorizacion ?? DateTime.Today,
                    cli?.Numeroidentificacion,
                    string.IsNullOrWhiteSpace(cli?.Nombre) ? "Consumidor Final" : cli!.Nombre,
                    f.Subtotal ?? ((f.Subtotal12 ?? 0m) + (f.Subtotal0 ?? 0m)),
                    f.Descuentos ?? 0m,
                    f.Iva ?? 0m,
                    f.Valortotal ?? 0m,
                    EsContado: esContado));
            }
        }

        // 2. NOTAS DE CRÉDITO
        if (Incluir("NOTA_CREDITO"))
        {
            var ncs = await db.NotaCreditos.AsNoTracking()
                .Where(n => n.Estado != false
                    && n.ValorTotal > 0
                    && n.FchAutorizacion >= inicio && n.FchAutorizacion < fin
                    && (n.IdEmpresa == actor.IdEmpresa
                        || (n.CodEmisor != null && emisoresEmpresa.Contains(n.CodEmisor.Value))
                        || (n.Usuario != null && usuariosEmpresa.Contains(n.Usuario.Value))))
                .OrderByDescending(n => n.Sec)
                .Take(300)
                .ToListAsync();

            foreach (var n in ncs)
            {
                if (setContabilizados.Contains(("NOTA_CREDITO", n.Sec))) continue;
                cliDict.TryGetValue(n.CodClientes ?? 0, out var cli);
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "NOTA_CREDITO",
                    "Nota de Crédito",
                    n.Sec,
                    n.NumNotaCredito ?? $"NC-{n.Sec}",
                    n.FchAutorizacion ?? DateTime.Today,
                    cli?.Numeroidentificacion,
                    string.IsNullOrWhiteSpace(cli?.Nombre) ? "Cliente" : cli!.Nombre,
                    n.Subtotal ?? 0m,
                    n.Descuentos ?? 0m,
                    n.Iva ?? 0m,
                    n.ValorTotal ?? 0m));
            }
        }

        // 3. NOTAS DE DÉBITO
        if (Incluir("NOTA_DEBITO"))
        {
            var nds = await db.NotaDebitos.AsNoTracking()
                .Where(n => n.Estado != "ANULADO" && n.Estado != "I"
                    && n.ValorTotal > 0
                    && n.FchAutorizacion >= inicio && n.FchAutorizacion < fin
                    && (n.IdEmpresa == actor.IdEmpresa
                        || (n.CodEmisor != null && emisoresEmpresa.Contains(n.CodEmisor.Value))
                        || (n.Usuario != null && usuariosEmpresa.Contains(n.Usuario.Value))))
                .OrderByDescending(n => n.Sec)
                .Take(300)
                .ToListAsync();

            foreach (var n in nds)
            {
                if (setContabilizados.Contains(("NOTA_DEBITO", n.Sec))) continue;
                cliDict.TryGetValue(n.CodClientes ?? 0, out var cli);
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "NOTA_DEBITO",
                    "Nota de Débito",
                    n.Sec,
                    n.NumNotaDebito ?? $"ND-{n.Sec}",
                    n.FchAutorizacion ?? DateTime.Today,
                    cli?.Numeroidentificacion,
                    string.IsNullOrWhiteSpace(cli?.Nombre) ? "Cliente" : cli!.Nombre,
                    n.Subtotal ?? ((n.Subtotal12 ?? 0m) + (n.Subtotal0 ?? 0m)),
                    n.Descuentos ?? 0m,
                    n.Iva ?? 0m,
                    n.ValorTotal ?? 0m));
            }
        }

        // 4. COMPRAS Y LIQUIDACIONES DE COMPRA
        if (Incluir("COMPRAS") || Incluir("LIQUIDACION_COMPRA"))
        {
            var compras = await db.ComprasFacturas.AsNoTracking()
                .Where(c => c.Estado == true
                    && c.ValorTotal > 0
                    && c.FchAutorizacion >= inicio && c.FchAutorizacion < fin
                    && (c.IdEmpresa == actor.IdEmpresa
                        || (c.CodEmisor != null && emisoresEmpresa.Contains(c.CodEmisor.Value))
                        || (c.Usuario != null && usuariosEmpresa.Contains(c.Usuario.Value))))
                .OrderByDescending(c => c.CodFactura)
                .Take(500)
                .ToListAsync();

            foreach (var c in compras)
            {
                var esLiq = string.Equals(c.CodDocumento, "03", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(c.TipoDocumento, "LIQ", StringComparison.OrdinalIgnoreCase);
                var mod = esLiq ? "LIQUIDACION_COMPRA" : "COMPRAS";
                if (!Incluir(mod)) continue;
                if (setContabilizados.Contains((mod, c.CodFactura))) continue;

                cliDict.TryGetValue(c.CodClientes ?? 0, out var prov);
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    mod,
                    esLiq ? "Liquidación de Compra" : "Factura de Compra",
                    c.CodFactura,
                    c.NumFactura ?? $"{(esLiq ? "LIQ" : "COMP")}-{c.CodFactura}",
                    c.FchAutorizacion ?? DateTime.Today,
                    prov?.Numeroidentificacion,
                    string.IsNullOrWhiteSpace(prov?.Nombre) ? "Proveedor" : prov!.Nombre,
                    c.Subtotal ?? ((c.Subtotal12 ?? 0m) + (c.Subtotal0 ?? 0m)),
                    c.Descuentos ?? 0m,
                    c.Iva ?? 0m,
                    c.ValorTotal ?? 0m));
            }
        }

        // 5. RETENCIONES
        if (Incluir("RETENCION"))
        {
            var rets = await db.RetencionInfo.AsNoTracking()
                .Where(r => r.Fecha >= inicio && r.Fecha < fin
                    && (r.IdEmpresa == actor.IdEmpresa
                        || (r.Usuario != null && usuariosEmpresa.Contains(r.Usuario.Value))))
                .OrderByDescending(r => r.Sec)
                .Take(300)
                .ToListAsync();

            var retIds = rets.Select(r => r.Sec).ToList();
            var retDetalles = retIds.Count == 0
                ? []
                : await db.ComprasRetValor.AsNoTracking()
                    .Where(d => d.IdRetencionInfo != null && retIds.Contains(d.IdRetencionInfo.Value))
                    .ToListAsync();

            foreach (var r in rets)
            {
                if (setContabilizados.Contains(("RETENCION", r.Sec))) continue;
                var dets = retDetalles.Where(d => d.IdRetencionInfo == r.Sec).ToList();
                var valRenta = dets.Where(d => string.Equals(d.Tipo, "RENTA", StringComparison.OrdinalIgnoreCase) || string.Equals(d.Tipo, "1", StringComparison.OrdinalIgnoreCase))
                    .Sum(d => d.ValorRetenido ?? 0m);
                var valIva = dets.Where(d => string.Equals(d.Tipo, "IVA", StringComparison.OrdinalIgnoreCase) || string.Equals(d.Tipo, "2", StringComparison.OrdinalIgnoreCase))
                    .Sum(d => d.ValorRetenido ?? 0m);
                if (valRenta + valIva <= 0m)
                {
                    valIva = r.ValorRetIva ?? 0m;
                }
                var totalRet = Math.Round(valRenta + valIva, 2);
                if (totalRet <= 0m) continue;

                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "RETENCION",
                    "Comprobante de Retención",
                    r.Sec,
                    r.NumRetencion ?? $"RET-{r.Sec}",
                    r.Fecha ?? DateTime.Today,
                    r.IdCliente,
                    string.IsNullOrWhiteSpace(r.IdCliente) ? "Proveedor" : $"Proveedor {r.IdCliente}",
                    0m,
                    0m,
                    0m,
                    totalRet,
                    RetencionRenta: valRenta,
                    RetencionIva: valIva));
            }
        }

        // 6. COBROS / ABONOS CxC
        if (Incluir("COBRO"))
        {
            var abonos = await db.AbonoMultiples.AsNoTracking()
                .Where(a => a.estado == true
                    && a.valor > 0
                    && a.fechaPago >= inicio && a.fechaPago < fin)
                .OrderByDescending(a => a.sec)
                .Take(300)
                .ToListAsync();

            foreach (var a in abonos)
            {
                if (setContabilizados.Contains(("COBRO", a.sec))) continue;
                if (a.idCliente is > 0 && !cliDict.ContainsKey(a.idCliente.Value)) continue;
                cliDict.TryGetValue(a.idCliente ?? 0, out var cli);
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "COBRO",
                    "Cobro / Abono CxC",
                    a.sec,
                    !string.IsNullOrWhiteSpace(a.numDocumento) ? a.numDocumento : $"ABONO-{a.sec}",
                    a.fechaPago ?? DateTime.Today,
                    cli?.Numeroidentificacion,
                    string.IsNullOrWhiteSpace(cli?.Nombre) ? $"Cliente #{a.idCliente}" : cli!.Nombre,
                    0m,
                    0m,
                    0m,
                    a.valor ?? 0m,
                    FormaPago: a.formaPago));
            }
        }

        // 7. PAGOS CxP
        if (Incluir("PAGO"))
        {
            var pagos = await db.CuentasPorPagarPagos.AsNoTracking()
                .Where(p => p.Estado
                    && p.Monto > 0
                    && p.FechaPago >= inicio && p.FechaPago < fin
                    && (p.IdUsuario != null && usuariosEmpresa.Contains(p.IdUsuario.Value)))
                .OrderByDescending(p => p.IdPago)
                .Take(300)
                .ToListAsync();

            foreach (var p in pagos)
            {
                if (setContabilizados.Contains(("PAGO", p.IdPago))) continue;
                pendientes.Add(new DocumentoPendienteAsientoDto(
                    "PAGO",
                    "Pago a Proveedor CxP",
                    p.IdPago,
                    !string.IsNullOrWhiteSpace(p.Referencia) ? p.Referencia : $"PAGO-{p.IdPago}",
                    p.FechaPago,
                    null,
                    $"Compra #{p.CodFactura}",
                    0m,
                    0m,
                    0m,
                    p.Monto,
                    FormaPago: p.FormaPago));
            }
        }

        return pendientes
            .OrderByDescending(x => x.Fecha)
            .ThenByDescending(x => x.IdDocumento)
            .ToList();
    }

    public async Task<ResultadoGeneracionPendientesDto> GenerarPendientesAsync(
        int userId,
        IReadOnlyList<DocumentoPendienteAsientoDto> documentos)
    {
        var generados = 0;
        var omitidos = 0;
        var errores = new List<string>();

        foreach (var doc in documentos)
        {
            try
            {
                EContaxAsientoContable? asiento = doc.ModuloOrigen switch
                {
                    "FACTURACION" => await _contabilidad.RegistrarAsientoFacturaVentaAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Subtotal, doc.Descuento, doc.Iva, doc.Total,
                        doc.EsContado, doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "NOTA_CREDITO" => await _contabilidad.RegistrarAsientoNotaCreditoAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Subtotal, doc.Iva, doc.Total,
                        doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "NOTA_DEBITO" => await _contabilidad.RegistrarAsientoNotaDebitoAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Subtotal, doc.Iva, doc.Total,
                        doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "COMPRAS" or "LIQUIDACION_COMPRA" => await _contabilidad.RegistrarAsientoCompraAsync(
                        userId, doc.ModuloOrigen, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Subtotal, doc.Iva, doc.Total,
                        esInventario: false, doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "RETENCION" => await _contabilidad.RegistrarAsientoRetencionAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.RetencionRenta, doc.RetencionIva,
                        doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "COBRO" => await _contabilidad.RegistrarAsientoCobroAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Total, null, doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    "PAGO" => await _contabilidad.RegistrarAsientoPagoAsync(
                        userId, doc.IdDocumento, doc.Referencia, doc.Fecha,
                        doc.Total,
                        string.Equals(doc.FormaPago, "EFECTIVO", StringComparison.OrdinalIgnoreCase) ? "1.1.1.1.1" : null,
                        doc.IdentificacionTercero, doc.NombreTercero, forzarGeneracion: true),

                    _ => null
                };

                if (asiento is not null)
                    generados++;
                else
                    omitidos++;
            }
            catch (Exception ex)
            {
                errores.Add($"{doc.TipoEtiqueta} {doc.Referencia}: {ex.Message}");
            }
        }

        return new ResultadoGeneracionPendientesDto(generados, omitidos, errores);
    }
}
