using System.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Simetric.Data;
using Simetric.DTOs.EContax;
using Simetric.Models;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed class EContaxInventarioService
{
    private static readonly string[] Metodos = ["FIFO", "LIFO", "PROMEDIO"];
    private sealed record LoteSalida(long IdLote, decimal Cantidad, decimal CostoUnitario, string? NumeroLote, DateTime? FechaVencimiento);
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenant;
    private readonly EContaxSeguridadService _seguridad;

    public EContaxInventarioService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenant,
        EContaxSeguridadService seguridad)
    {
        _dbFactory = dbFactory;
        _tenant = tenant;
        _seguridad = seguridad;
    }

    private static Task<List<int>> ObtenerUsuariosLocalidadesAsync(AppDbContext context, int empresaId) =>
        context.Database.SqlQuery<int>($"""
            SELECT CONVERT(int, 1000000 + loc_id) AS [Value]
            FROM dbo.vt_localidades
            WHERE idEmpresa = {empresaId} AND ISNULL(loc_estado, 'A') = 'A'
            """).ToListAsync();

    public static IReadOnlyList<string> MetodosValoracion => Metodos;

    public async Task<EContaxInventarioDashboardDto> GetDashboardAsync(int userId, int? sucursalId, string? filtro)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Ver);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
        var sucursalesConsulta = ResolverSucursalesConsulta(userContext, sucursales, sucursalId);
        var idsSucursal = sucursalesConsulta.Select(x => x.IdSucursal).ToList();
        var productosQuery = context.Productos
            .AsNoTracking()
            .Where(p => p.Estado != false &&
                        p.Inventario != false &&
                        (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
                        ((p.Idempresa == userContext.IdEmpresa && p.Idsucursal.HasValue && idsSucursal.Contains(p.Idsucursal.Value)) ||
                         context.EContaxProductosSucursales.Any(a => a.CodigoProducto == p.Codigo &&
                             a.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(a.IdSucursal)) ||
                         context.EContaxInventarioExistencias.Any(e => e.CodigoProducto == p.Codigo &&
                             e.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(e.IdSucursal))));

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            var texto = filtro.Trim().ToLowerInvariant();
            productosQuery = productosQuery.Where(p =>
                (p.Nombre ?? string.Empty).ToLower().Contains(texto) ||
                (p.CodigoPrincipal ?? string.Empty).ToLower().Contains(texto) ||
                p.Codigo.ToString().Contains(texto));
        }

        var productos = await productosQuery
            .OrderBy(p => p.Nombre)
            .Select(p => new { p.Codigo, p.CodigoPrincipal, p.Nombre, p.Idsucursal, p.UnidadMedida, p.FactorConversionInventario })
            .ToListAsync();
        var codigos = productos.Select(x => x.Codigo).ToList();
        var asignaciones = await context.EContaxProductosSucursales.AsNoTracking()
            .Where(x => x.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(x.IdSucursal) && codigos.Contains(x.CodigoProducto))
            .Select(x => new { x.CodigoProducto, x.IdSucursal })
            .ToListAsync();
        var existencias = await context.EContaxInventarioExistencias
            .AsNoTracking()
            .Where(x => x.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(x.IdSucursal) && codigos.Contains(x.CodigoProducto))
            .ToListAsync();
        var bodegas = await context.EContaxBodegas
            .AsNoTracking()
            .Where(b => b.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(b.IdSucursal))
            .OrderBy(b => b.Nombre)
            .ToListAsync();
        var bodegasPorId = bodegas.ToDictionary(b => b.IdBodega);
        var ultimosMovimientosBodega = await context.EContaxInventarioMovimientos
            .AsNoTracking()
            .Where(m => m.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(m.IdSucursal) && codigos.Contains(m.CodigoProducto) &&
                        m.Observacion != null && m.Observacion.Contains("Bodega:"))
            .OrderByDescending(m => m.IdMovimiento)
            .Select(m => new { m.CodigoProducto, m.IdSucursal, m.Observacion })
            .ToListAsync();
        var bodegaPorMovimiento = ultimosMovimientosBodega
            .GroupBy(m => (m.CodigoProducto, m.IdSucursal))
            .ToDictionary(g => g.Key, g => ExtraerTextoBodega(g.First().Observacion));
        var nombresSucursal = sucursales.ToDictionary(x => x.IdSucursal, x => x.Nombre);
        var fechaHoy = Simetric.Services.RelojEcuador.Hoy;
        var fechaLimite7Dias = fechaHoy.AddDays(7);
        var fechaLimiteVencimiento = fechaHoy.AddDays(30);
        var lotesReporte = await context.EContaxInventarioLotes.AsNoTracking()
            .Where(x => x.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(x.IdSucursal) && codigos.Contains(x.CodigoProducto) && x.CantidadDisponible > 0)
            .Select(x => new { x.CodigoProducto, x.IdSucursal, x.CantidadDisponible, x.CostoUnitario, x.FechaVencimiento })
            .ToListAsync();
        var items = productos
            .SelectMany(producto => sucursalesConsulta
                .Where(sucursal => producto.Idsucursal == sucursal.IdSucursal ||
                    asignaciones.Any(x => x.CodigoProducto == producto.Codigo && x.IdSucursal == sucursal.IdSucursal) ||
                    existencias.Any(x => x.CodigoProducto == producto.Codigo && x.IdSucursal == sucursal.IdSucursal))
                .Select(sucursal =>
                {
                    var existencia = existencias.FirstOrDefault(x =>
                        x.CodigoProducto == producto.Codigo && x.IdSucursal == sucursal.IdSucursal);
                    var stock = existencia?.StockActual ?? 0;
                    var minimo = existencia?.StockMinimo ?? 0;
                    var maximo = existencia?.StockMaximo ?? 0;
                    var lotesProducto = lotesReporte.Where(x => x.CodigoProducto == producto.Codigo && x.IdSucursal == sucursal.IdSucursal).ToList();
                    var stockLotesVigentes = lotesProducto.Count == 0
                        ? stock
                        : lotesProducto.Where(x => !x.FechaVencimiento.HasValue || x.FechaVencimiento.Value.Date > fechaHoy).Sum(x => x.CantidadDisponible);
                    var stockDisponibleVigente = Math.Max(0, Math.Min(stock, stockLotesVigentes) - (existencia?.StockReservado ?? 0));
                    var cantidadVencida = lotesProducto.Where(x => x.FechaVencimiento?.Date <= fechaHoy)
                        .Sum(x => x.CantidadDisponible);
                    var proximaFecha = lotesProducto.Where(x => x.FechaVencimiento?.Date > fechaHoy)
                        .Min(x => x.FechaVencimiento?.Date);
                    var cantidadProxima = proximaFecha.HasValue
                        ? lotesProducto.Where(x => x.FechaVencimiento?.Date == proximaFecha).Sum(x => x.CantidadDisponible)
                        : 0m;
                    var alertaVencimiento = cantidadVencida > 0 ? "VENCIDO"
                        : proximaFecha <= fechaLimite7Dias ? "VENCE_7"
                        : proximaFecha <= fechaLimiteVencimiento ? "VENCE_30" : null;
                    int? idBodegaEfectivo = existencia?.IdBodega;
                    string? nombreBodega = null;
                    if (idBodegaEfectivo is int idBod && bodegasPorId.TryGetValue(idBod, out var bodInfo) && bodInfo.IdSucursal == sucursal.IdSucursal)
                    {
                        nombreBodega = string.IsNullOrWhiteSpace(bodInfo.Codigo) ? bodInfo.Nombre : $"{bodInfo.Nombre} ({bodInfo.Codigo})";
                    }
                    else if (idBodegaEfectivo is null && bodegaPorMovimiento.TryGetValue((producto.Codigo, sucursal.IdSucursal), out var bodMov) &&
                             !string.IsNullOrWhiteSpace(bodMov))
                    {
                        var bodMatch = BuscarBodegaHistorica(bodegas, sucursal.IdSucursal, bodMov);
                        if (bodMatch is not null)
                        {
                            idBodegaEfectivo = bodMatch.IdBodega;
                            nombreBodega = string.IsNullOrWhiteSpace(bodMatch.Codigo) ? bodMatch.Nombre : $"{bodMatch.Nombre} ({bodMatch.Codigo})";
                        }
                    }

                    return new EContaxInventarioItemDto
                    {
                        CodigoProducto = producto.Codigo,
                        CodigoPrincipal = producto.CodigoPrincipal,
                        NombreProducto = producto.Nombre,
                        IdSucursal = sucursal.IdSucursal,
                        NombreSucursal = nombresSucursal.GetValueOrDefault(sucursal.IdSucursal),
                        IdBodega = nombreBodega is null ? null : idBodegaEfectivo,
                        NombreBodega = nombreBodega,
                        UnidadMedida = string.IsNullOrWhiteSpace(producto.UnidadMedida) ? "UNIDAD" : producto.UnidadMedida.Trim().ToUpperInvariant(),
                        FactorConversion = producto.FactorConversionInventario <= 0 ? 1m : producto.FactorConversionInventario,
                        StockActual = stock,
                         StockReservado = existencia?.StockReservado ?? 0,
                        StockDisponibleVigente = stockDisponibleVigente,
                        StockMinimo = minimo,
                        StockMaximo = maximo,
                        CostoPromedio = existencia?.CostoPromedio ?? 0,
                        Alerta = ObtenerAlerta(stock, minimo, maximo),
                        AlertaVencimiento = alertaVencimiento,
                        TieneLotePorVencer = alertaVencimiento is "VENCE_7" or "VENCE_30",
                        ProximoVencimiento = proximaFecha,
                        CantidadProximoVencimiento = cantidadProxima,
                        CantidadVencida = cantidadVencida
                    };
                }))
            .ToList();

        var empresaInfo = await context.EContaxEmpresas.AsNoTracking()
            .Where(e => e.IdEmpresa == userContext.IdEmpresa)
            .Select(e => new { e.Nombre, e.Ruc })
            .FirstOrDefaultAsync();

        return new EContaxInventarioDashboardDto
        {
            EmpresaNombre = empresaInfo?.Nombre,
            EmpresaRuc = empresaInfo?.Ruc,
            MetodoValoracion = await ObtenerMetodoAsync(context, userContext.IdEmpresa),
            PuedeEditar = userContext.EsJefeEmpresa && await _seguridad.PuedeAccederRutaAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar),
            PuedeConsultarTodasSucursales = userContext.EsJefeEmpresa,
            TotalProductos = items.Select(x => x.CodigoProducto).Distinct().Count(),
            StockTotal = items.Sum(x => x.StockDisponibleVigente),
            ProductosBajoMinimo = items.Count(x => x.Alerta == "MINIMO"),
            ProductosSobreMaximo = items.Count(x => x.Alerta == "MAXIMO"),
            LotesVencidos = lotesReporte.Count(x => x.FechaVencimiento.HasValue && x.FechaVencimiento.Value.Date <= fechaHoy),
            LotesPorVencer7Dias = lotesReporte.Count(x => x.FechaVencimiento.HasValue && x.FechaVencimiento.Value.Date > fechaHoy && x.FechaVencimiento.Value.Date <= fechaLimite7Dias),
            LotesPorVencer = lotesReporte.Count(x => x.FechaVencimiento.HasValue && x.FechaVencimiento.Value.Date > fechaHoy && x.FechaVencimiento.Value.Date <= fechaLimiteVencimiento),
            ValorInventario = Math.Round(lotesReporte.Sum(x => x.CantidadDisponible * x.CostoUnitario), 4),
            Sucursales = userContext.EsJefeEmpresa ? sucursales : sucursalesConsulta,
            Bodegas = bodegas.Where(b => b.Estado).Select(b => new EContaxBodegaDto
            {
                IdBodega = b.IdBodega,
                IdEmpresa = b.IdEmpresa,
                IdSucursal = b.IdSucursal,
                Nombre = b.Nombre,
                Codigo = b.Codigo,
                Direccion = b.Direccion,
                Observacion = b.Observacion,
                NombreSucursal = nombresSucursal.GetValueOrDefault(b.IdSucursal) ?? string.Empty,
                Estado = b.Estado
            }).ToList(),
            Items = items
        };
    }

    public async Task<EContaxInventarioKardexDto> GetKardexAsync(int userId, int codigoProducto, int? sucursalId)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
        var producto = await context.Productos.AsNoTracking().FirstOrDefaultAsync(p =>
            p.Codigo == codigoProducto && p.Estado != false &&
            (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
            (p.Idempresa == userContext.IdEmpresa ||
             context.EContaxProductosSucursales.Any(a => a.CodigoProducto == p.Codigo && a.IdEmpresa == userContext.IdEmpresa) ||
             context.EContaxInventarioExistencias.Any(e => e.CodigoProducto == p.Codigo && e.IdEmpresa == userContext.IdEmpresa)));
        if (producto is null)
            throw new InvalidOperationException("El producto no existe o no pertenece a la empresa.");

        if (!sucursalId.HasValue && userContext.EsJefeEmpresa)
        {
            var idsSucursal = sucursales.Select(x => x.IdSucursal).ToHashSet();
            sucursalId = producto.Idsucursal is > 0 && idsSucursal.Contains(producto.Idsucursal.Value)
                ? producto.Idsucursal
                : await context.EContaxProductosSucursales.AsNoTracking()
                    .Where(x => x.CodigoProducto == codigoProducto && x.IdEmpresa == userContext.IdEmpresa && idsSucursal.Contains(x.IdSucursal))
                    .OrderBy(x => x.IdSucursal)
                    .Select(x => (int?)x.IdSucursal)
                    .FirstOrDefaultAsync();
            sucursalId ??= userContext.IdSucursal is > 0 && idsSucursal.Contains(userContext.IdSucursal.Value)
                ? userContext.IdSucursal
                : sucursales.FirstOrDefault()?.IdSucursal;
        }

        var sucursal = ResolverSucursalUnica(userContext, sucursales, sucursalId);
        var perteneceASucursal = producto.Idsucursal == sucursal.IdSucursal ||
            await context.EContaxProductosSucursales.AnyAsync(x =>
                x.CodigoProducto == codigoProducto && x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal) ||
            await context.EContaxInventarioExistencias.AnyAsync(x =>
                x.CodigoProducto == codigoProducto && x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal);
        if (!perteneceASucursal)
            throw new InvalidOperationException("El producto no está asignado a la sucursal seleccionada.");

        var existencia = await context.EContaxInventarioExistencias.AsNoTracking().FirstOrDefaultAsync(x =>
            x.CodigoProducto == codigoProducto && x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal);
        var movimientos = await (from movimiento in context.EContaxInventarioMovimientos.AsNoTracking()
            join usuario in context.Usuarios.AsNoTracking() on movimiento.IdUsuario equals usuario.IdUsuario into usuarios
            from usuario in usuarios.DefaultIfEmpty()
            where movimiento.CodigoProducto == codigoProducto && movimiento.IdEmpresa == userContext.IdEmpresa && movimiento.IdSucursal == sucursal.IdSucursal
            orderby movimiento.FechaMovimiento descending, movimiento.IdMovimiento descending
            select new EContaxInventarioMovimientoDto
            {
                IdMovimiento = movimiento.IdMovimiento,
                UnidadMedida = producto.UnidadMedida,
                IdUsuario = movimiento.IdUsuario,
                NombreUsuario = usuario == null ? null : (usuario.Nombres + " " + usuario.Apellidos),
                FechaMovimiento = movimiento.FechaMovimiento,
                TipoMovimiento = movimiento.TipoMovimiento,
                Cantidad = movimiento.Cantidad,
                CostoUnitario = movimiento.CostoUnitario,
                CostoTotal = movimiento.CostoTotal,
                SaldoCantidad = movimiento.SaldoCantidad,
                SaldoCosto = movimiento.SaldoCosto,
                NumeroLote = movimiento.NumeroLote,
                FechaVencimiento = movimiento.FechaVencimiento,
                MetodoValoracion = movimiento.MetodoValoracion,
                Referencia = movimiento.Referencia,
                Observacion = movimiento.Observacion,
                EvidenciaRuta = movimiento.EvidenciaRuta,
                PdfRuta = movimiento.PdfRuta
            }).ToListAsync();

        var lotesDescontados = await ConsultarLotesDescontadosAsync(context, userContext.IdEmpresa,
            movimientos.Where(x => x.TipoMovimiento is "MERMA" or "AUTOCONSUMO").Select(x => x.IdMovimiento).ToArray());
        foreach (var movimiento in movimientos)
            if (lotesDescontados.TryGetValue(movimiento.IdMovimiento, out var lotes))
                movimiento.LotesDescontados = lotes;

        string? nombreBodegaKardex = null;
        int? idBodegaKardex = null;
        if (existencia?.IdBodega is int idBodKardex)
        {
            var bodKardex = await context.EContaxBodegas.AsNoTracking()
                .FirstOrDefaultAsync(b => b.IdBodega == idBodKardex && b.IdEmpresa == userContext.IdEmpresa && b.IdSucursal == sucursal.IdSucursal);
            if (bodKardex is not null)
            {
                idBodegaKardex = bodKardex.IdBodega;
                nombreBodegaKardex = string.IsNullOrWhiteSpace(bodKardex.Codigo) ? bodKardex.Nombre : $"{bodKardex.Nombre} ({bodKardex.Codigo})";
            }
        }
        if (existencia?.IdBodega is null)
        {
            var obsConBodega = movimientos.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m.Observacion) && m.Observacion.Contains("Bodega:", StringComparison.OrdinalIgnoreCase))?.Observacion;
            var bodTexto = ExtraerTextoBodega(obsConBodega);
            if (!string.IsNullOrWhiteSpace(bodTexto))
            {
                var locales = await context.EContaxBodegas.AsNoTracking()
                    .Where(b => b.IdEmpresa == userContext.IdEmpresa && b.IdSucursal == sucursal.IdSucursal)
                    .ToListAsync();
                var historica = BuscarBodegaHistorica(locales, sucursal.IdSucursal, bodTexto);
                if (historica is not null)
                {
                    idBodegaKardex = historica.IdBodega;
                    nombreBodegaKardex = string.IsNullOrWhiteSpace(historica.Codigo) ? historica.Nombre : $"{historica.Nombre} ({historica.Codigo})";
                }
            }
        }

        return new EContaxInventarioKardexDto
        {
            CodigoProducto = codigoProducto,
            IdSucursal = sucursal.IdSucursal,
            NombreProducto = producto.Nombre,
            CodigoPrincipal = producto.CodigoPrincipal,
            NombreSucursal = sucursal.Nombre,
            IdBodega = idBodegaKardex,
            NombreBodega = nombreBodegaKardex,
            UnidadMedida = string.IsNullOrWhiteSpace(producto.UnidadMedida) ? "UNIDAD" : producto.UnidadMedida.Trim().ToUpperInvariant(),
            FactorConversion = producto.FactorConversionInventario <= 0 ? 1m : producto.FactorConversionInventario,
            StockActual = existencia?.StockActual ?? 0,
             StockReservado = existencia?.StockReservado ?? 0,
            CostoPromedio = existencia?.CostoPromedio ?? 0,
            MetodoValoracion = await ObtenerMetodoAsync(context, userContext.IdEmpresa),
            PuedeEditar = userContext.EsJefeEmpresa && await _seguridad.PuedeAccederRutaAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar),
            PuedeConsultarTodasSucursales = userContext.EsJefeEmpresa,
            Sucursales = userContext.EsJefeEmpresa ? sucursales : [sucursal],
            Movimientos = movimientos
        };
    }

    public async Task GuardarConfiguracionAsync(int userId, EContaxInventarioConfiguracionDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(userContext);
        var metodo = NormalizarMetodo(dto.MetodoValoracion);
        var config = await context.EContaxInventarioConfiguraciones.FindAsync(userContext.IdEmpresa);
        var metodoAnterior = config is null ? "PROMEDIO" : NormalizarMetodo(config.MetodoValoracion);
        if (config is null)
        {
            context.EContaxInventarioConfiguraciones.Add(new EContaxInventarioConfiguracion
            {
                IdEmpresa = userContext.IdEmpresa,
                MetodoValoracion = metodo,
                IdUsuarioActualizacion = userId,
                FechaActualizacion = DateTime.UtcNow
            });
        }
        else
        {
            config.MetodoValoracion = metodo;
            config.IdUsuarioActualizacion = userId;
            config.FechaActualizacion = DateTime.UtcNow;
        }
        if (!string.Equals(metodoAnterior, metodo, StringComparison.Ordinal))
            context.EContaxInventarioValoracionesHistorial.Add(new EContaxInventarioValoracionHistorial
            {
                IdEmpresa = userContext.IdEmpresa,
                MetodoAnterior = metodoAnterior,
                MetodoNuevo = metodo,
                IdUsuario = userId,
                Fecha = DateTime.UtcNow,
                Observacion = "Cambio de método de valoración"
            });
        RegistrarAuditoria(context, userId, userContext.IdEmpresa, "Configuración de valoración", new { Metodo = metodoAnterior }, new { Metodo = metodo }, new { Modulo = "Inventarios", Empresa = userContext.IdEmpresa });
        await context.SaveChangesAsync();
    }

    public async Task AplicarAjusteAsync(int userId, EContaxInventarioAjusteDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var userContext = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(userContext);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
        var sucursal = ResolverSucursalUnica(userContext, sucursales, dto.IdSucursal);
        var producto = await ObtenerProductoInventariableAsync(context, userContext.IdEmpresa, sucursal.IdSucursal, dto.CodigoProducto);
        if (producto is null)
            throw new InvalidOperationException("El producto no existe, no está asignado a la sucursal o es un servicio.");
        var tipo = (dto.TipoMovimiento ?? string.Empty).Trim().ToUpperInvariant();
        if (dto.Cantidad < 0 || (dto.Cantidad == 0 && tipo != "AJUSTE"))
            throw new InvalidOperationException("La cantidad debe ser mayor que cero, salvo para fijar el stock en cero.");

        var metodo = await ObtenerMetodoAsync(context, userContext.IdEmpresa);
        var existencia = await ObtenerExistenciaAsync(context, userContext.IdEmpresa, sucursal.IdSucursal, dto.CodigoProducto);
        if (dto.IdBodega.HasValue)
        {
            if (dto.IdBodega.Value > 0)
            {
                var bodegaValida = await context.EContaxBodegas.AsNoTracking().AnyAsync(b =>
                    b.IdBodega == dto.IdBodega.Value && b.IdEmpresa == userContext.IdEmpresa && b.IdSucursal == sucursal.IdSucursal && b.Estado);
                if (!bodegaValida)
                    throw new InvalidOperationException("La bodega seleccionada no pertenece a la sucursal o está inactiva.");
                existencia.IdBodega = dto.IdBodega.Value;
            }
            else
            {
                existencia.IdBodega = null;
            }
        }
        var stockAnterior = existencia.StockActual;
        var costoAnterior = existencia.CostoPromedio;
        if (dto.StockMinimo is < 0 || dto.StockMaximo is < 0)
            throw new InvalidOperationException("Los stocks mínimo y máximo no pueden ser negativos.");
        if (dto.StockMinimo.HasValue) existencia.StockMinimo = Math.Max(0, dto.StockMinimo.Value);
        if (dto.StockMaximo.HasValue) existencia.StockMaximo = Math.Max(0, dto.StockMaximo.Value);
        if (existencia.StockMaximo > 0 && existencia.StockMinimo > existencia.StockMaximo)
            throw new InvalidOperationException("El stock mínimo no puede ser mayor que el stock máximo.");

        var huboMovimiento = false;
        var tipoMovimientoLog = tipo;
        var cantidadMovimiento = dto.Cantidad;
        decimal? costoMovimiento = null;
        List<LoteSalida>? lotesSalidaMovimiento = null;
        if (tipo == "BAJA_VENCIDO")
        {
            lotesSalidaMovimiento = new();
            costoMovimiento = await AplicarSalidaAsync(context, existencia, dto.Cantidad, metodo, lotesSalidaMovimiento, soloVencidos: true);
            huboMovimiento = true;
        }
        else if (tipo == "ENTRADA")
        {
            var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
            if (dto.Cantidad != decimal.Truncate(dto.Cantidad))
                throw new InvalidOperationException("Ingresa una cantidad entera de presentaciones.");
            cantidadMovimiento = dto.Cantidad * factor;
            var costo = dto.CostoUnitario.HasValue ? dto.CostoUnitario.Value / factor : existencia.CostoPromedio;
            if (costo < 0) throw new InvalidOperationException("El costo unitario no puede ser negativo.");
            await ValidarEntradaConLoteAsync(context, existencia, cantidadMovimiento, dto.NumeroLote, dto.FechaVencimiento);
            await AgregarEntradaAsync(context, existencia, cantidadMovimiento, costo, metodo, dto.NumeroLote, dto.FechaVencimiento);
            costoMovimiento = costo;
            huboMovimiento = true;
        }
        else if (tipo == "SALIDA")
        {
            costoMovimiento = await AplicarSalidaAsync(context, existencia, dto.Cantidad, metodo);
            huboMovimiento = true;
        }
        else if (tipo == "AJUSTE")
        {
            var diferencia = dto.Cantidad - existencia.StockActual;
            if (diferencia > 0)
            {
                var costo = dto.CostoUnitario ?? existencia.CostoPromedio;
                if (costo < 0) throw new InvalidOperationException("El costo unitario no puede ser negativo.");
                await ValidarEntradaConLoteAsync(context, existencia, diferencia, dto.NumeroLote, dto.FechaVencimiento);
                await AgregarEntradaAsync(context, existencia, diferencia, costo, metodo, dto.NumeroLote, dto.FechaVencimiento);
                tipoMovimientoLog = "AJUSTE_ENTRADA";
                cantidadMovimiento = diferencia;
                costoMovimiento = costo;
                huboMovimiento = true;
            }
            else if (diferencia < 0)
            {
                tipoMovimientoLog = "AJUSTE_SALIDA";
                cantidadMovimiento = Math.Abs(diferencia);
                costoMovimiento = await AplicarSalidaAsync(context, existencia, cantidadMovimiento, metodo);
                huboMovimiento = true;
            }
            else
                existencia.FechaActualizacion = DateTime.UtcNow;
        }
        else
        {
            throw new InvalidOperationException("Tipo de movimiento no válido.");
        }

        if (huboMovimiento)
        {
            var lote = lotesSalidaMovimiento?.Count == 1 ? lotesSalidaMovimiento[0] : null;
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                existencia, userId, metodo, tipo == "BAJA_VENCIDO" ? "BAJA_VENCIDO" : tipoMovimientoLog,
                cantidadMovimiento, dto.Observacion, "AJUSTE", costoMovimiento, null,
                lote?.NumeroLote ?? dto.NumeroLote, lote?.FechaVencimiento ?? dto.FechaVencimiento));
        }
        RegistrarAuditoria(context, userId, userContext.IdEmpresa, "Ajuste de inventario", new { Stock = stockAnterior, Costo = costoAnterior }, new { Stock = existencia.StockActual, Costo = existencia.CostoPromedio }, new { Modulo = "Inventarios", Tipo = tipoMovimientoLog, Producto = dto.CodigoProducto, Sucursal = sucursal.IdSucursal, Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        });
    }

    public async Task PrepararSalidaVentaAsync(
        AppDbContext context,
        int userId,
        int idEmpresa,
        int idSucursal,
        IReadOnlyCollection<Detallefactura> detalles,
        string? referencia,
        IReadOnlySet<Detallefactura>? detallesPorUnidadBase = null,
        List<EContaxInventarioMovimiento>? movimientosRegistrados = null)
    {
        var codigos = detalles.Where(x => x.Codproducto > 0 && x.Cantproducto > 0)
            .Select(x => x.Codproducto).Distinct().ToList();
        if (codigos.Count == 0)
            return;

        var productos = await context.Productos
            .Where(x => codigos.Contains(x.Codigo) && x.Estado == true)
            .ToDictionaryAsync(x => x.Codigo);
        var metodo = await ObtenerMetodoAsync(context, idEmpresa);
        var movimientosConLotes = new List<(EContaxInventarioMovimiento Movimiento, List<LoteSalida> Lotes)>();
        foreach (var grupo in detalles.Where(x => x.Codproducto > 0 && x.Cantproducto > 0).GroupBy(x => x.Codproducto).OrderBy(x => x.Key))
        {
            if (!productos.TryGetValue(grupo.Key, out var producto) ||
                string.Equals(producto.Tipocompravena, "SERVICIO", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(producto.Tipocompravena, "S", StringComparison.OrdinalIgnoreCase) ||
                producto.Inventario == false)
                continue;

            var empresaProducto = producto.Idempresa is > 0 ? producto.Idempresa.Value : idEmpresa;
            var existencia = await ObtenerExistenciaAsync(context, empresaProducto, idSucursal, grupo.Key);
            var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
            var cantidadBase = grupo.Sum(x => detallesPorUnidadBase?.Contains(x) == true ? x.Cantproducto : x.Cantproducto * factor);
            var lotesSalida = new List<LoteSalida>();
            var costo = await AplicarSalidaAsync(context, existencia, cantidadBase, metodo, lotesSalida);
            foreach (var detalle in grupo)
            {
                var factorCosto = detallesPorUnidadBase?.Contains(detalle) == true ? 1m : factor;
                detalle.Costo = Math.Round(costo * factorCosto, 2, MidpointRounding.AwayFromZero);
            }
            var movimiento = CrearMovimiento(
                existencia, userId, metodo, "SALIDA", cantidadBase, "Venta de producto", "FACTURA", costo, referencia);
            context.EContaxInventarioMovimientos.Add(movimiento);
            movimientosConLotes.Add((movimiento, lotesSalida));
            movimientosRegistrados?.Add(movimiento);
        }
        await context.SaveChangesAsync();
        foreach (var asignacion in movimientosConLotes)
        {
            foreach (var lote in asignacion.Lotes.Where(x => x.IdLote > 0 && x.Cantidad > 0))
            {
                context.EContaxInventarioMovimientosLotes.Add(new EContaxInventarioMovimientoLote
                {
                    IdMovimiento = asignacion.Movimiento.IdMovimiento,
                    IdLote = lote.IdLote,
                    Cantidad = lote.Cantidad,
                    CostoUnitario = lote.CostoUnitario
                });
            }
        }
        if (movimientosConLotes.Any(x => x.Lotes.Any(y => y.IdLote > 0)))
            await context.SaveChangesAsync();
    }

    public Task RegistrarEntradaCompraAsync(
        AppDbContext context,
        int userId,
        int idEmpresa,
        int idSucursal,
        IReadOnlyCollection<(int CodigoProducto, decimal Cantidad, decimal CostoUnitarioSinImpuestos, string? NumeroLote, DateTime? FechaVencimiento)> items,
        string? referencia) =>
        RegistrarEntradaCompraAsync(
            context,
            userId,
            idEmpresa,
            idSucursal,
            items.Select(x => (x.CodigoProducto, x.Cantidad, x.CostoUnitarioSinImpuestos, x.NumeroLote, x.FechaVencimiento, Observacion: (string?)null)).ToList(),
            referencia);

    public async Task RegistrarEntradaCompraAsync(
        AppDbContext context,
        int userId,
        int idEmpresa,
        int idSucursal,
        IReadOnlyCollection<(int CodigoProducto, decimal Cantidad, decimal CostoUnitarioSinImpuestos, string? NumeroLote, DateTime? FechaVencimiento, string? Observacion)> items,
        string? referencia)
    {
        if (items.Any(x => x.CodigoProducto <= 0 || x.Cantidad < 0 || x.CostoUnitarioSinImpuestos < 0))
            throw new InvalidOperationException("La recepción contiene productos, cantidades o costos no válidos.");
        if (items.Any(x => x.Cantidad > 0 && x.FechaVencimiento is { } fecha && fecha.Date <= Simetric.Services.RelojEcuador.Hoy))
            throw new InvalidOperationException("No se puede ingresar inventario con lotes vencidos o que vencen hoy.");

        var metodo = await ObtenerMetodoAsync(context, idEmpresa);
        var bodegasSucursal = await context.EContaxBodegas.AsNoTracking()
            .Where(b => b.IdEmpresa == idEmpresa && b.IdSucursal == idSucursal && b.Estado)
            .OrderBy(b => b.IdBodega)
            .ToListAsync();

        foreach (var grupo in items.Where(x => x.CodigoProducto > 0 && x.Cantidad > 0).GroupBy(x => x.CodigoProducto))
        {
            var producto = await context.Productos.FirstOrDefaultAsync(x =>
                x.Codigo == grupo.Key && x.Estado != false);
            if (producto is null)
                throw new InvalidOperationException($"El producto {grupo.Key} no existe o está inactivo en la empresa.");
            if (string.Equals(producto.Tipocompravena, "SERVICIO", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(producto.Tipocompravena, "S", StringComparison.OrdinalIgnoreCase) ||
                producto.Inventario == false)
                continue;

            producto.Idempresa ??= idEmpresa;
            producto.Idsucursal ??= idSucursal;
            producto.Estado ??= true;
            producto.Inventario = true;

            if (producto.Idsucursal != idSucursal && !await context.EContaxProductosSucursales.AnyAsync(x =>
                    x.CodigoProducto == grupo.Key && x.IdEmpresa == idEmpresa && x.IdSucursal == idSucursal))
            {
                context.EContaxProductosSucursales.Add(new EContaxProductoSucursal
                {
                    CodigoProducto = grupo.Key,
                    IdEmpresa = idEmpresa,
                    IdSucursal = idSucursal
                });
            }

            var existencia = await ObtenerExistenciaAsync(context, idEmpresa, idSucursal, grupo.Key);
            var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
            foreach (var item in grupo.Where(x => x.Cantidad > 0))
            {
                if (item.Cantidad != decimal.Truncate(item.Cantidad))
                    throw new InvalidOperationException("La recepción requiere una cantidad entera de presentaciones.");
                var bodTexto = ExtraerTextoBodega(item.Observacion);
                var bodegaSeleccionada = !string.IsNullOrWhiteSpace(bodTexto)
                    ? bodegasSucursal.FirstOrDefault(b =>
                        string.Equals($"{b.Nombre} ({b.Codigo})", bodTexto, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(b.Nombre, bodTexto, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(b.Codigo) && bodTexto.Contains($"({b.Codigo})", StringComparison.OrdinalIgnoreCase)))
                    : null;
                bodegaSeleccionada ??= bodegasSucursal.FirstOrDefault();

                if (bodegaSeleccionada is not null)
                    existencia.IdBodega = bodegaSeleccionada.IdBodega;

                var etiquetaBodega = bodegaSeleccionada is not null
                    ? $"Bodega: {bodegaSeleccionada.Nombre} ({bodegaSeleccionada.Codigo})"
                    : (!string.IsNullOrWhiteSpace(bodTexto) ? $"Bodega: {bodTexto}" : null);

                var observacionMovimiento = etiquetaBodega is not null
                    ? $"Recepción de compra {referencia} · {etiquetaBodega}".Trim()
                    : "Recepción de compra";

                var cantidadBase = item.Cantidad * factor;
                var costoBase = item.CostoUnitarioSinImpuestos / factor;
                await ValidarEntradaConLoteAsync(context, existencia, cantidadBase, item.NumeroLote, item.FechaVencimiento);
                await AgregarEntradaAsync(context, existencia, cantidadBase, costoBase, metodo, item.NumeroLote, item.FechaVencimiento);
                context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                    existencia, userId, metodo, "ENTRADA", cantidadBase, observacionMovimiento, "RECEPCION", costoBase, referencia,
                    item.NumeroLote, item.FechaVencimiento));
            }
        }
    }

    public async Task ReintegrarNotaCreditoVentaAsync(int userId, int secNotaCredito)
    {
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var nota = await context.NotaCreditos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Sec == secNotaCredito && x.Estado == true);
        if (nota is null || !Simetric.Services.DocumentoAutorizacionHelper.EstaAutorizado(nota.Autorizado) || nota.IdDocModificado is not > 0)
            return;

        var factura = await context.Facturas.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codfactura == nota.IdDocModificado.Value && x.Estado == true);
        if (factura?.Idempresa is not > 0)
            return;

        if (!await context.EContaxEmpresas.AnyAsync(x => x.IdEmpresa == factura.Idempresa.Value && x.Estado))
            return;

        var actor = await _tenant.GetContextAsync(context, userId);
        if (actor.IdEmpresa != factura.Idempresa.Value)
            throw new InvalidOperationException("La nota de crédito no pertenece a la empresa activa del módulo contable.");

        var idSucursal = factura.Idsucursal ?? actor.IdSucursal;
        if (idSucursal is not > 0)
            throw new InvalidOperationException("La factura no tiene una sucursal de inventario asociada.");

        var referencia = $"NC:{secNotaCredito}";
        if (await context.EContaxInventarioMovimientos.AnyAsync(x =>
                x.IdEmpresa == actor.IdEmpresa && x.ReferenciaTipo == "NOTA_CREDITO" && x.Referencia == referencia))
        {
            await transaction.CommitAsync();
            return;
        }

        var detalles = await context.DetallesNotaCredito.AsNoTracking()
            .Where(x => x.CodNotaCredito == secNotaCredito && x.CantProducto > 0)
            .ToListAsync();
        var originales = await context.Detallefacturas.AsNoTracking()
            .Where(x => x.Codfactura == factura.Codfactura && x.Costo > 0)
            .ToListAsync();
        var referenciaFactura = factura.Codfactura.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var lotesVenta = await (
            from asignacion in context.EContaxInventarioMovimientosLotes.AsNoTracking()
            join movimiento in context.EContaxInventarioMovimientos.AsNoTracking()
                on asignacion.IdMovimiento equals movimiento.IdMovimiento
            join lote in context.EContaxInventarioLotes.AsNoTracking()
                on asignacion.IdLote equals lote.IdLote
            where movimiento.IdEmpresa == actor.IdEmpresa &&
                  movimiento.IdSucursal == idSucursal.Value &&
                  movimiento.ReferenciaTipo == "FACTURA" &&
                  movimiento.Referencia == referenciaFactura &&
                  movimiento.TipoMovimiento == "SALIDA"
            select new
            {
                movimiento.CodigoProducto,
                asignacion.Cantidad,
                asignacion.CostoUnitario,
                lote.NumeroLote,
                lote.FechaVencimiento
            }).ToListAsync();
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);

        foreach (var grupo in detalles.GroupBy(x => x.CodProducto))
        {
            var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, idSucursal.Value, grupo.Key);
            if (producto is null)
                continue;

            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, idSucursal.Value, grupo.Key);
            var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
            var cantidadBase = grupo.Sum(x => x.CantProducto ?? 0m) * factor;
            if (cantidadBase <= 0)
                continue;

            var restante = cantidadBase;
            foreach (var loteVenta in lotesVenta.Where(x => x.CodigoProducto == grupo.Key))
            {
                if (restante <= 0)
                    break;

                var cantidadLote = Math.Min(restante, loteVenta.Cantidad);
                if (cantidadLote <= 0)
                    continue;

                await AgregarEntradaAsync(context, existencia, cantidadLote, loteVenta.CostoUnitario, metodo, loteVenta.NumeroLote, loteVenta.FechaVencimiento);
                context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                    existencia,
                    userId,
                    metodo,
                    "DEVOLUCION_VENTA",
                    cantidadLote,
                    "Reintegro por nota de crédito autorizada",
                    "NOTA_CREDITO",
                    loteVenta.CostoUnitario,
                    referencia,
                    loteVenta.NumeroLote,
                    loteVenta.FechaVencimiento));
                restante -= cantidadLote;
            }

            if (restante > 0)
            {
                var detallesProd = originales.Where(x => x.Codproducto == grupo.Key && x.Cantproducto > 0).ToList();
                var cantidadOriginal = detallesProd.Sum(x => x.Cantproducto);
                var costoComercial = cantidadOriginal > 0
                    ? detallesProd.Sum(x => (x.Costo ?? 0m) * x.Cantproducto) / cantidadOriginal
                    : 0m;
                if (costoComercial <= 0)
                    costoComercial = existencia.CostoPromedio * factor;

                var costoBase = Math.Max(0, costoComercial / factor);
                await AgregarEntradaAsync(context, existencia, restante, costoBase, metodo);
                context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                    existencia,
                    userId,
                    metodo,
                    "DEVOLUCION_VENTA",
                    restante,
                    "Reintegro por nota de crédito autorizada",
                    "NOTA_CREDITO",
                    costoBase,
                    referencia));
            }
        }

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        });
    }

    public async Task RevertirNotaCreditoVentaAsync(int userId, int secNotaCredito)
    {
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var nota = await context.NotaCreditos.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Sec == secNotaCredito);
        if (nota?.IdDocModificado is not > 0)
            return;

        var factura = await context.Facturas.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Codfactura == nota.IdDocModificado.Value);
        if (factura?.Idempresa is not > 0 || !await context.EContaxEmpresas.AnyAsync(x => x.IdEmpresa == factura.Idempresa.Value && x.Estado))
            return;

        var actor = await _tenant.GetContextAsync(context, userId);
        if (actor.IdEmpresa != factura.Idempresa.Value)
            throw new InvalidOperationException("La nota de crédito no pertenece a la empresa activa del módulo contable.");

        var referencia = $"NC:{secNotaCredito}";
        if (!await context.EContaxInventarioMovimientos.AnyAsync(x =>
                x.IdEmpresa == actor.IdEmpresa && x.ReferenciaTipo == "NOTA_CREDITO" && x.Referencia == referencia))
        {
            await transaction.CommitAsync();
            return;
        }

        var referenciaReversa = $"NC_REVERSA:{secNotaCredito}";
        if (await context.EContaxInventarioMovimientos.AnyAsync(x =>
                x.IdEmpresa == actor.IdEmpresa && x.ReferenciaTipo == "NOTA_CREDITO_REVERSA" && x.Referencia == referenciaReversa))
        {
            await transaction.CommitAsync();
            return;
        }

        var idSucursal = factura.Idsucursal ?? actor.IdSucursal;
        if (idSucursal is not > 0)
            throw new InvalidOperationException("La factura no tiene una sucursal de inventario asociada.");

        var movimientos = await context.EContaxInventarioMovimientos.AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == idSucursal.Value &&
                        x.ReferenciaTipo == "NOTA_CREDITO" && x.Referencia == referencia)
            .GroupBy(x => x.CodigoProducto)
            .Select(x => new { CodigoProducto = x.Key, Cantidad = x.Sum(y => y.Cantidad) })
            .ToListAsync();
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);

        foreach (var movimiento in movimientos)
        {
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, idSucursal.Value, movimiento.CodigoProducto);
            var costo = await AplicarSalidaAsync(context, existencia, movimiento.Cantidad, metodo);
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                existencia,
                userId,
                metodo,
                "DEVOLUCION_VENTA_REVERSA",
                movimiento.Cantidad,
                "Reverso de nota de crédito anulada",
                "NOTA_CREDITO_REVERSA",
                costo,
                referenciaReversa));
        }

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        });
    }

    public async Task<EContaxInventarioReporteDto> GetReporteAsync(int userId, EContaxInventarioReporteFiltroDto filtro)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenant.GetContextAsync(context, userId);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);

        var query = from movimiento in context.EContaxInventarioMovimientos.AsNoTracking()
                    join producto in context.Productos.AsNoTracking() on movimiento.CodigoProducto equals producto.Codigo
                    join sucursal in context.EContaxSucursales.AsNoTracking() on movimiento.IdSucursal equals sucursal.IdSucursal
                    join usuario in context.Usuarios.AsNoTracking() on movimiento.IdUsuario equals usuario.IdUsuario into usuarios
                    from usuario in usuarios.DefaultIfEmpty()
                    where movimiento.IdEmpresa == actor.IdEmpresa && producto.Idempresa == actor.IdEmpresa &&
                          sucursal.IdEmpresa == actor.IdEmpresa
                    select new { movimiento, producto, sucursal, usuario };

        if (!actor.EsJefeEmpresa)
            query = query.Where(x => x.movimiento.IdSucursal == actor.IdSucursal);
        else if (filtro.IdSucursal is > 0)
            query = query.Where(x => x.movimiento.IdSucursal == filtro.IdSucursal.Value);
        if (filtro.FechaDesde.HasValue)
            query = query.Where(x => x.movimiento.FechaMovimiento >= filtro.FechaDesde.Value.Date);
        if (filtro.FechaHasta.HasValue)
            query = query.Where(x => x.movimiento.FechaMovimiento < filtro.FechaHasta.Value.Date.AddDays(1));
        if (filtro.CodigoProducto is > 0)
            query = query.Where(x => x.movimiento.CodigoProducto == filtro.CodigoProducto.Value);
        if (!string.IsNullOrWhiteSpace(filtro.Producto))
        {
            var productoFiltro = filtro.Producto.Trim();
            query = query.Where(x => (x.producto.Nombre ?? "").Contains(productoFiltro) ||
                                     (x.producto.CodigoPrincipal ?? "").Contains(productoFiltro));
        }
        if (!string.IsNullOrWhiteSpace(filtro.TipoMovimiento))
            query = query.Where(x => x.movimiento.TipoMovimiento == filtro.TipoMovimiento.Trim().ToUpper());

        var movimientos = await query
            .OrderByDescending(x => x.movimiento.FechaMovimiento)
            .ThenByDescending(x => x.movimiento.IdMovimiento)
            .Take(10000)
            .Select(x => new EContaxInventarioReporteMovimientoDto
            {
                IdMovimiento = x.movimiento.IdMovimiento,
                UnidadMedida = x.producto.UnidadMedida,
                FechaMovimiento = x.movimiento.FechaMovimiento,
                IdUsuario = x.movimiento.IdUsuario,
                NombreUsuario = x.usuario == null ? null : (x.usuario.Nombres + " " + x.usuario.Apellidos),
                CodigoProducto = x.movimiento.CodigoProducto,
                CodigoPrincipal = x.producto.CodigoPrincipal,
                NombreProducto = x.producto.Nombre,
                IdSucursal = x.movimiento.IdSucursal,
                NombreSucursal = x.sucursal.Nombre,
                TipoMovimiento = x.movimiento.TipoMovimiento,
                Cantidad = x.movimiento.Cantidad,
                CostoUnitario = x.movimiento.CostoUnitario,
                CostoTotal = x.movimiento.CostoTotal,
                SaldoCantidad = x.movimiento.SaldoCantidad,
                SaldoCosto = x.movimiento.SaldoCosto,
                NumeroLote = x.movimiento.NumeroLote,
                FechaVencimiento = x.movimiento.FechaVencimiento,
                Referencia = x.movimiento.Referencia,
                Observacion = x.movimiento.Observacion,
                EvidenciaRuta = x.movimiento.EvidenciaRuta,
                PdfRuta = x.movimiento.PdfRuta
            })
            .ToListAsync();

        var lotesDescontados = await ConsultarLotesDescontadosAsync(context, actor.IdEmpresa,
            movimientos.Where(x => x.TipoMovimiento is "MERMA" or "AUTOCONSUMO").Select(x => x.IdMovimiento).ToArray());
        foreach (var movimiento in movimientos)
            if (lotesDescontados.TryGetValue(movimiento.IdMovimiento, out var lotes))
                movimiento.LotesDescontados = lotes;

        return new EContaxInventarioReporteDto
        {
            IdEmpresa = actor.IdEmpresa,
            Sucursales = actor.EsJefeEmpresa ? sucursales : sucursales.Where(x => x.IdSucursal == actor.IdSucursal).ToList(),
            Movimientos = movimientos,
            TotalEntradas = movimientos.Where(x => EsEntradaReporte(x.TipoMovimiento)).Sum(x => x.Cantidad),
            TotalSalidas = movimientos.Where(x => EsSalidaReporte(x.TipoMovimiento)).Sum(x => x.Cantidad),
            ValorEntradas = movimientos.Where(x => EsEntradaReporte(x.TipoMovimiento)).Sum(x => x.CostoTotal),
            ValorSalidas = movimientos.Where(x => EsSalidaReporte(x.TipoMovimiento)).Sum(x => x.CostoTotal)
        };
    }

    public async Task<EContaxInventarioOperacionResultadoDto> CrearTransferenciaAsync(int userId, EContaxInventarioTransferenciaDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var actor = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(actor);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
        var origen = ResolverSucursalUnica(actor, sucursales, dto.IdSucursalOrigen ?? actor.IdSucursal);
        var destino = sucursales.FirstOrDefault(x => x.IdSucursal == dto.IdSucursalDestino);
        if (destino is null || destino.IdSucursal == origen.IdSucursal)
            throw new InvalidOperationException("La sucursal destino no es válida.");
        ValidarDetallesOperacion(dto.Detalles);

        var transferencia = new EContaxInventarioTransferencia
        {
            IdEmpresa = actor.IdEmpresa,
            IdSucursalOrigen = origen.IdSucursal,
            IdSucursalDestino = destino.IdSucursal,
            FechaTransferencia = DateTime.UtcNow,
            IdUsuario = userId,
            Observacion = Normalizar(dto.Observacion)
        };
        context.EContaxInventarioTransferencias.Add(transferencia);
        await context.SaveChangesAsync();
        transferencia.NumeroTransferencia = $"TR-{transferencia.IdTransferencia:D6}";
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);

        foreach (var grupo in dto.Detalles.GroupBy(x => x.CodigoProducto))
        {
            var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, origen.IdSucursal, grupo.Key);
            if (producto is null)
                throw new InvalidOperationException($"El producto {grupo.Key} no está disponible en la sucursal de origen.");
            var cantidad = grupo.Sum(x => x.Cantidad);
            var existenciaOrigen = await ObtenerExistenciaAsync(context, actor.IdEmpresa, origen.IdSucursal, grupo.Key);
            var lotesSalida = new List<LoteSalida>();
            var costo = await AplicarSalidaAsync(context, existenciaOrigen, cantidad, metodo, lotesSalida);
            var existenciaDestino = await ObtenerExistenciaAsync(context, actor.IdEmpresa, destino.IdSucursal, grupo.Key);
            foreach (var lote in lotesSalida)
                await AgregarEntradaAsync(context, existenciaDestino, lote.Cantidad, lote.CostoUnitario, metodo, lote.NumeroLote, lote.FechaVencimiento);
            transferencia.Detalles.Add(new EContaxInventarioTransferenciaDetalle { CodigoProducto = grupo.Key, Cantidad = cantidad, CostoUnitario = costo });
            var loteMovimiento = lotesSalida.Count == 1 ? lotesSalida[0] : null;
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(existenciaOrigen, userId, metodo, "TRANSFER_SALIDA", cantidad, dto.Observacion, "TRANSFERENCIA", costo, transferencia.NumeroTransferencia, loteMovimiento?.NumeroLote, loteMovimiento?.FechaVencimiento));
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(existenciaDestino, userId, metodo, "TRANSFER_ENTRADA", cantidad, dto.Observacion, "TRANSFERENCIA", costo, transferencia.NumeroTransferencia, loteMovimiento?.NumeroLote, loteMovimiento?.FechaVencimiento));
        }
        RegistrarAuditoria(context, userId, actor.IdEmpresa, "Transferencia de inventario", null, new { Numero = transferencia.NumeroTransferencia, Origen = origen.IdSucursal, Destino = destino.IdSucursal }, new { Modulo = "Inventarios", Productos = dto.Detalles.Select(x => new { x.CodigoProducto, x.Cantidad }), Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return new EContaxInventarioOperacionResultadoDto { Numero = transferencia.NumeroTransferencia, Mensaje = "Transferencia aplicada correctamente." };
        });
    }

    public async Task<EContaxInventarioOperacionResultadoDto> RegistrarDevolucionCompraAsync(int userId, EContaxInventarioDevolucionDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.ComprasRecepciones, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var actor = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(actor);
        var recepcion = await context.EContaxRecepcionesCompra.Include(x => x.Detalles)
            .FirstOrDefaultAsync(x => x.IdRecepcion == dto.IdRecepcion && x.IdEmpresa == actor.IdEmpresa && x.Estado.StartsWith("RECIBIDA"));
        if (recepcion is null)
            throw new InvalidOperationException("La recepción no existe o no está confirmada.");
        ValidarDetallesOperacion(dto.Detalles);
        var cantidadesDevueltas = await context.EContaxInventarioDevolucionesDetalles.AsNoTracking()
            .Where(x => x.Devolucion!.IdRecepcion == dto.IdRecepcion && x.Devolucion.Estado != "ANULADA")
            .GroupBy(x => x.CodigoProducto).Select(x => new { x.Key, Cantidad = x.Sum(y => y.Cantidad) }).ToDictionaryAsync(x => x.Key, x => x.Cantidad);
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
        var devolucion = new EContaxInventarioDevolucion { IdEmpresa = actor.IdEmpresa, IdSucursal = recepcion.IdSucursal, IdRecepcion = recepcion.IdRecepcion, FechaDevolucion = DateTime.UtcNow, IdUsuario = userId, Observacion = Normalizar(dto.Observacion) };
        context.EContaxInventarioDevoluciones.Add(devolucion);
        await context.SaveChangesAsync();
        devolucion.NumeroDevolucion = $"DV-{devolucion.IdDevolucion:D6}";
        foreach (var grupo in dto.Detalles.GroupBy(x => x.CodigoProducto))
        {
            var recibido = recepcion.Detalles.Where(x => x.CodigoProducto == grupo.Key).Sum(x => x.CantidadRecibida);
            var cantidad = grupo.Sum(x => x.Cantidad);
            if (cantidad > recibido - cantidadesDevueltas.GetValueOrDefault(grupo.Key))
                throw new InvalidOperationException($"La devolución del producto {grupo.Key} supera la cantidad recibida disponible.");
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, recepcion.IdSucursal, grupo.Key);
            var costo = await AplicarSalidaAsync(context, existencia, cantidad, metodo);
            devolucion.Detalles.Add(new EContaxInventarioDevolucionDetalle { CodigoProducto = grupo.Key, Cantidad = cantidad, CostoUnitario = costo });
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(existencia, userId, metodo, "DEVOLUCION_COMPRA", cantidad, dto.Observacion, "DEVOLUCION_COMPRA", costo, devolucion.NumeroDevolucion));
        }
        RegistrarAuditoria(context, userId, actor.IdEmpresa, "Devolución de compra", null, new { Numero = devolucion.NumeroDevolucion }, new { Modulo = "Inventarios", Recepcion = dto.IdRecepcion, Productos = dto.Detalles.Select(x => new { x.CodigoProducto, x.Cantidad }), Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return new EContaxInventarioOperacionResultadoDto { Numero = devolucion.NumeroDevolucion, Mensaje = "Devolución aplicada correctamente." };
        });
    }

    public async Task<EContaxInventarioOperacionResultadoDto> AplicarTomaFisicaAsync(int userId, EContaxInventarioTomaFisicaDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var actor = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(actor);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
        var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
        if (dto.Detalles.Count == 0 || dto.Detalles.Any(x => x.CodigoProducto <= 0 || x.StockContado < 0))
            throw new InvalidOperationException("La toma física debe contener productos con cantidades válidas.");
        var toma = new EContaxInventarioTomaFisica { IdEmpresa = actor.IdEmpresa, IdSucursal = sucursal.IdSucursal, FechaToma = DateTime.UtcNow, IdUsuario = userId, Observacion = Normalizar(dto.Observacion) };
        context.EContaxInventarioTomasFisicas.Add(toma);
        await context.SaveChangesAsync();
        toma.NumeroToma = $"TF-{toma.IdToma:D6}";
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
        foreach (var item in dto.Detalles.GroupBy(x => x.CodigoProducto).Select(x => new { x.Key, Stock = x.Last().StockContado }))
        {
            var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, sucursal.IdSucursal, item.Key);
            if (producto is null) throw new InvalidOperationException($"El producto {item.Key} no está asignado a la sucursal.");
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, item.Key);
            var sistema = existencia.StockActual;
            var diferencia = item.Stock - sistema;
            var costo = existencia.CostoPromedio;
            var detalle = dto.Detalles.Last(x => x.CodigoProducto == item.Key);
            if (diferencia > 0)
            {
                await ValidarEntradaConLoteAsync(context, existencia, diferencia, detalle.NumeroLote, detalle.FechaVencimiento);
                await AgregarEntradaAsync(context, existencia, diferencia, costo, metodo, detalle.NumeroLote, detalle.FechaVencimiento);
            }
            else if (diferencia < 0) costo = await AplicarSalidaAsync(context, existencia, Math.Abs(diferencia), metodo);
            toma.Detalles.Add(new EContaxInventarioTomaFisicaDetalle { CodigoProducto = item.Key, StockSistema = sistema, StockContado = item.Stock, Diferencia = diferencia, CostoUnitario = costo });
            if (diferencia != 0) context.EContaxInventarioMovimientos.Add(CrearMovimiento(existencia, userId, metodo, diferencia > 0 ? "TOMA_FISICA_ENTRADA" : "TOMA_FISICA_SALIDA", Math.Abs(diferencia), dto.Observacion, "TOMA_FISICA", costo, toma.NumeroToma));
        }
        RegistrarAuditoria(context, userId, actor.IdEmpresa, "Toma física de inventario", null, new { Numero = toma.NumeroToma }, new { Modulo = "Inventarios", Sucursal = sucursal.IdSucursal, Productos = dto.Detalles.Select(x => new { x.CodigoProducto, x.StockContado }), Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return new EContaxInventarioOperacionResultadoDto { Numero = toma.NumeroToma, Mensaje = "Toma física aplicada correctamente." };
        });
    }

    public async Task<List<EContaxConteoLoteDto>> ConsultarLotesTomaAsync(int userId, int sucursalId, int codigoProducto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(actor);
        var sucursal = ResolverSucursalUnica(actor, await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa), sucursalId);
        return await LotesParaConteo(context, actor.IdEmpresa, sucursal.IdSucursal, codigoProducto).AsNoTracking()
            .OrderBy(x => x.FechaVencimiento ?? DateTime.MaxValue).ThenBy(x => x.FechaIngreso).ThenBy(x => x.IdLote)
            .Select(x => new EContaxConteoLoteDto(x.IdLote, x.NumeroLote, x.FechaVencimiento, x.CantidadDisponible))
            .ToListAsync();
    }

    public async Task<EContaxInventarioOperacionResultadoDto> RedistribuirLotesTomaAsync(
        int userId, int sucursalId, int codigoProducto, List<EContaxConteoLoteDto> conteos)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        if (conteos.Count == 0 || conteos.Select(x => x.IdLote).Distinct().Count() != conteos.Count ||
            conteos.Any(x => x.StockContado < 0 || decimal.Round(x.StockContado, 4) != x.StockContado))
            throw new InvalidOperationException("Los conteos por lote deben ser únicos, no negativos y tener como máximo cuatro decimales.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        return await strategyContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var actor = await _tenant.GetContextAsync(context, userId);
            ExigirAdminEmpresa(actor);
            var sucursal = ResolverSucursalUnica(actor, await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa), sucursalId);
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, codigoProducto);
            var lotes = await LotesParaConteo(context, actor.IdEmpresa, sucursal.IdSucursal, codigoProducto).ToDictionaryAsync(x => x.IdLote);
            if (lotes.Count != conteos.Count || conteos.Any(x => !lotes.TryGetValue(x.IdLote, out var lote) ||
                    lote.CantidadDisponible != x.StockSistema || lote.FechaVencimiento != x.FechaVencimiento))
                throw new InvalidOperationException("El saldo o vencimiento de los lotes cambió. Vuelve a consultar el producto.");
            if (lotes.Values.Sum(x => x.CantidadDisponible) != existencia.StockActual ||
                conteos.Sum(x => x.StockContado) != existencia.StockActual)
                throw new InvalidOperationException("La suma de los lotes debe coincidir con el stock actual del producto.");

            var cambios = conteos.Where(x => x.StockContado != x.StockSistema ||
                x.FechaVencimientoEditada?.Date != x.FechaVencimiento?.Date).ToList();
            if (cambios.Count > 0)
            {
                foreach (var cambio in cambios)
                {
                    lotes[cambio.IdLote].CantidadDisponible = cambio.StockContado;
                    if (cambio.FechaVencimientoEditada?.Date != cambio.FechaVencimiento?.Date)
                        lotes[cambio.IdLote].FechaVencimiento = cambio.FechaVencimientoEditada?.Date;
                }
                RegistrarAuditoria(context, userId, actor.IdEmpresa, "Corrección de lotes de inventario",
                    cambios.Select(x => new { x.IdLote, Cantidad = x.StockSistema, x.FechaVencimiento }),
                    cambios.Select(x => new { x.IdLote, Cantidad = x.StockContado, FechaVencimiento = x.FechaVencimientoEditada?.Date }),
                    new { Modulo = "Inventarios", Sucursal = sucursal.IdSucursal, Producto = codigoProducto, StockTotal = existencia.StockActual });
                await context.SaveChangesAsync();
            }
            await transaction.CommitAsync();
            return new EContaxInventarioOperacionResultadoDto { Mensaje = "Conteo por lote guardado. Se conservó el stock total." };
        });
    }

    private static IQueryable<EContaxInventarioLote> LotesParaConteo(AppDbContext context, int empresa, int sucursal, int producto)
        => context.EContaxInventarioLotes.Where(x => x.IdEmpresa == empresa && x.IdSucursal == sucursal &&
            x.CodigoProducto == producto && x.CantidadDisponible > 0);

    public async Task ReservarAsync(int userId, EContaxInventarioReservaDto dto, bool liberar = false)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var actor = await _tenant.GetContextAsync(context, userId);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
        var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
        var detalles = dto.Detalles.Count > 0
            ? dto.Detalles
            : [new EContaxInventarioOperacionDetalleDto { CodigoProducto = dto.CodigoProducto, Cantidad = dto.Cantidad }];
        ValidarDetallesOperacion(detalles);
        var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
        foreach (var grupo in detalles.GroupBy(x => x.CodigoProducto))
        {
            var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key);
            if (producto is null)
                throw new InvalidOperationException($"El producto {grupo.Key} no está asignado a la sucursal.");

            var cantidad = grupo.Sum(x => x.Cantidad);
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key);
            var fechaHoy = Simetric.Services.RelojEcuador.Hoy;
            var lotesVigentes = await context.EContaxInventarioLotes
                .Where(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == sucursal.IdSucursal &&
                            x.CodigoProducto == grupo.Key && x.CantidadDisponible > 0 &&
                            (!x.FechaVencimiento.HasValue || x.FechaVencimiento.Value.Date > fechaHoy))
                .Select(x => x.CantidadDisponible)
                .ToListAsync();
            var stockVigente = lotesVigentes.Count == 0
                ? existencia.StockActual
                : Math.Min(existencia.StockActual, lotesVigentes.Sum());
            var disponible = Math.Max(0, stockVigente - existencia.StockReservado);
            if (!liberar && cantidad > disponible) throw new InvalidOperationException($"La cantidad de '{producto.Nombre}' supera el stock disponible para reservar.");
            if (liberar && cantidad > existencia.StockReservado) throw new InvalidOperationException($"La cantidad de '{producto.Nombre}' supera el stock reservado.");
            existencia.StockReservado = Math.Round(existencia.StockReservado + (liberar ? -cantidad : cantidad), 4);
            existencia.FechaActualizacion = DateTime.UtcNow;
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(existencia, userId, metodo, liberar ? "RESERVA_LIBERADA" : "RESERVA", cantidad, dto.Observacion, "RESERVA", existencia.CostoPromedio, dto.Referencia));
        }
        RegistrarAuditoria(context, userId, actor.IdEmpresa, liberar ? "Liberación de reserva" : "Reserva de inventario", null, new { Liberada = liberar }, new { Modulo = "Inventarios", Sucursal = sucursal.IdSucursal, Productos = detalles.Select(x => new { x.CodigoProducto, x.Cantidad }), Referencia = dto.Referencia, Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        });
    }

    public async Task RevalorizarAsync(int userId, EContaxInventarioRevalorizacionDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var actor = await _tenant.GetContextAsync(context, userId);
        ExigirAdminEmpresa(actor);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
        var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
        if (dto.CostoUnitario < 0) throw new InvalidOperationException("El costo no puede ser negativo.");
        var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, dto.CodigoProducto);
        var costoAnterior = existencia.CostoPromedio;
        existencia.CostoPromedio = Math.Round(dto.CostoUnitario, 4);
        await ActualizarPrecioAutomaticoProductoAsync(context, existencia);
        var lotes = await context.EContaxInventarioLotes.Where(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == sucursal.IdSucursal && x.CodigoProducto == dto.CodigoProducto && x.CantidadDisponible > 0).ToListAsync();
        foreach (var lote in lotes) lote.CostoUnitario = existencia.CostoPromedio;
        context.EContaxInventarioMovimientos.Add(CrearMovimiento(existencia, userId, await ObtenerMetodoAsync(context, actor.IdEmpresa), "REVALORIZACION", 0, dto.Observacion, "REVALORIZACION", existencia.CostoPromedio));
        RegistrarAuditoria(context, userId, actor.IdEmpresa, "Revalorización de inventario", new { Costo = costoAnterior }, new { Costo = existencia.CostoPromedio }, new { Modulo = "Inventarios", Producto = dto.CodigoProducto, Sucursal = sucursal.IdSucursal, Observacion = dto.Observacion });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        });
    }

    public async Task<EContaxInventarioOperacionResultadoDto> RegistrarAutoconsumoAsync(int userId, EContaxInventarioAutoconsumoDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        if (dto.Descuento < 0) throw new InvalidOperationException("El descuento no puede ser negativo.");
        if (dto.TipoDescuento == "PORCENTAJE" && dto.Descuento > 100) throw new InvalidOperationException("El porcentaje de descuento no puede superar 100%.");
        if (dto.Detalles is null || dto.Detalles.Count == 0 || dto.Detalles.Any(x => x.CodigoProducto <= 0 || x.Cantidad <= 0))
            throw new InvalidOperationException("Debe agregar al menos un producto con cantidad mayor a cero.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var actor = await _tenant.GetContextAsync(context, userId);
            ExigirAdminEmpresa(actor);
            var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
            var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
            var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
            string? nombreBodega = null;
            if (dto.IdBodega is > 0)
            {
                var bodega = await context.EContaxBodegas.AsNoTracking().FirstOrDefaultAsync(b =>
                    b.IdBodega == dto.IdBodega.Value && b.IdEmpresa == actor.IdEmpresa && b.IdSucursal == sucursal.IdSucursal && b.Estado);
                if (bodega is null) throw new InvalidOperationException("La bodega seleccionada no pertenece a la sucursal o está inactiva.");
                nombreBodega = bodega.Nombre;
            }
            var numero = $"AC-{DateTime.UtcNow:yyyyMMddHHmmss}";
            var tipoUsoTexto = dto.TipoUso == "USO_PERSONAL" ? "Uso personal" : "Uso interno del negocio";
            decimal totalBruto = 0;
            var movimientosConLotes = new List<(EContaxInventarioMovimiento Movimiento, List<LoteSalida> Lotes)>();

            foreach (var grupo in dto.Detalles.GroupBy(x => x.CodigoProducto))
            {
                var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key);
                if (producto is null)
                    throw new InvalidOperationException($"El producto {grupo.Key} no está disponible en la sucursal seleccionada.");
                var cantidad = grupo.Sum(x => x.Cantidad);
                var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key);
                if (dto.IdBodega is > 0 && existencia.IdBodega is > 0 && existencia.IdBodega != dto.IdBodega.Value)
                    throw new InvalidOperationException($"El producto {grupo.Key} pertenece a otra bodega.");
                var lotesSalida = new List<LoteSalida>();
                var costo = await AplicarSalidaAsync(context, existencia, cantidad, metodo, lotesSalida);
                totalBruto += Math.Round(cantidad * costo, 4);
                var loteMovimiento = lotesSalida.Count == 1 ? lotesSalida[0] : null;
                var obs = string.IsNullOrWhiteSpace(dto.Observacion) ? tipoUsoTexto : $"{tipoUsoTexto} · {dto.Observacion.Trim()}";
                if (!string.IsNullOrWhiteSpace(nombreBodega)) obs = $"Bodega: {nombreBodega} · {obs}";
                var movimiento = CrearMovimiento(existencia, userId, metodo, "AUTOCONSUMO", cantidad, obs, "AUTOCONSUMO", costo, numero, loteMovimiento?.NumeroLote, loteMovimiento?.FechaVencimiento);
                context.EContaxInventarioMovimientos.Add(movimiento);
                movimientosConLotes.Add((movimiento, lotesSalida));
            }

            var totalFinal = dto.TipoDescuento == "PORCENTAJE"
                ? Math.Max(0, Math.Round(totalBruto * (1 - dto.Descuento / 100m), 4))
                : Math.Max(0, Math.Round(totalBruto - dto.Descuento, 4));

            RegistrarAuditoria(context, userId, actor.IdEmpresa, "Autoconsumo de inventario", null,
                new { Numero = numero, Sucursal = sucursal.IdSucursal, TipoUso = tipoUsoTexto, TotalBruto = totalBruto, Descuento = dto.Descuento, TipoDescuento = dto.TipoDescuento, TotalFinal = totalFinal },
                new { Modulo = "Inventarios", Productos = dto.Detalles.Select(x => new { x.CodigoProducto, x.Cantidad }), Observacion = dto.Observacion });
            await context.SaveChangesAsync();
            foreach (var salida in movimientosConLotes)
                AgregarLotesDescontados(context, salida.Movimiento.IdMovimiento, salida.Lotes);
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new EContaxInventarioOperacionResultadoDto { Numero = numero, Mensaje = $"Autoconsumo {numero} registrado ({tipoUsoTexto}, total {totalFinal:C2})." };
        });
    }

    public async Task<EContaxInventarioOperacionResultadoDto> RegistrarMermaAsync(int userId, EContaxInventarioMermaDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        if (dto.CodigoProducto <= 0) throw new InvalidOperationException("Debe seleccionar un producto.");
        if (dto.Cantidad <= 0) throw new InvalidOperationException("La cantidad perdida o dañada debe ser mayor a cero.");
        if (string.IsNullOrWhiteSpace(dto.Justificacion)) throw new InvalidOperationException("La justificación es obligatoria.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var actor = await _tenant.GetContextAsync(context, userId);
            ExigirAdminEmpresa(actor);
            var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
            var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
            var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, sucursal.IdSucursal, dto.CodigoProducto);
            if (producto is null)
                throw new InvalidOperationException("El producto no está disponible en la sucursal seleccionada.");

            var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
            string? nombreBodega = null;
            if (dto.IdBodega is > 0)
            {
                var bodega = await context.EContaxBodegas.AsNoTracking().FirstOrDefaultAsync(b =>
                    b.IdBodega == dto.IdBodega.Value && b.IdEmpresa == actor.IdEmpresa && b.IdSucursal == sucursal.IdSucursal && b.Estado);
                if (bodega is null) throw new InvalidOperationException("La bodega seleccionada no pertenece a la sucursal o está inactiva.");
                nombreBodega = bodega.Nombre;
            }
            var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, dto.CodigoProducto);
            if (dto.IdBodega is > 0 && existencia.IdBodega is > 0 && existencia.IdBodega != dto.IdBodega.Value)
                throw new InvalidOperationException("El producto seleccionado pertenece a otra bodega.");
            var lotesSalida = new List<LoteSalida>();
            var costo = await AplicarSalidaAsync(context, existencia, dto.Cantidad, metodo, lotesSalida);
            var numero = $"MR-{DateTime.UtcNow:yyyyMMddHHmmss}";
            var loteTexto = string.IsNullOrWhiteSpace(dto.NumeroLote) ? (lotesSalida.Count == 1 ? lotesSalida[0].NumeroLote : null) : dto.NumeroLote.Trim();
            var vencimiento = dto.FechaVencimiento?.Date ?? (lotesSalida.Count == 1 ? lotesSalida[0].FechaVencimiento : null);
            var evidenciaRuta = GuardarFotoMerma(actor.IdEmpresa, numero, dto.EvidenciaBase64, dto.EvidenciaNombre);
            var pdfRuta = GuardarPdfMerma(actor.IdEmpresa, numero, dto.PdfBase64);
            var obsMerma = string.IsNullOrWhiteSpace(nombreBodega) ? dto.Justificacion.Trim() : $"Bodega: {nombreBodega} · {dto.Justificacion.Trim()}";

            var mov = CrearMovimiento(existencia, userId, metodo, "MERMA", dto.Cantidad, obsMerma, "MERMA", costo, numero, loteTexto, vencimiento);
            mov.EvidenciaRuta = evidenciaRuta;
            mov.PdfRuta = pdfRuta;
            context.EContaxInventarioMovimientos.Add(mov);
            RegistrarAuditoria(context, userId, actor.IdEmpresa, "Merma de inventario", null,
                new { Numero = numero, Sucursal = sucursal.IdSucursal, Producto = dto.CodigoProducto, Cantidad = dto.Cantidad, Lote = loteTexto, Evidencia = evidenciaRuta },
                new { Modulo = "Inventarios", Justificacion = dto.Justificacion.Trim() });
            await context.SaveChangesAsync();
            AgregarLotesDescontados(context, mov.IdMovimiento, lotesSalida);
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new EContaxInventarioOperacionResultadoDto { Numero = numero, Mensaje = $"Merma {numero} registrada correctamente." };
        });
    }

    private static void AgregarLotesDescontados(AppDbContext context, long idMovimiento, IEnumerable<LoteSalida> lotes)
    {
        context.EContaxInventarioMovimientosLotes.AddRange(lotes.Select(lote => new EContaxInventarioMovimientoLote
        {
            IdMovimiento = idMovimiento,
            IdLote = lote.IdLote,
            Cantidad = lote.Cantidad,
            CostoUnitario = lote.CostoUnitario
        }));
    }

    private static async Task<Dictionary<long, List<EContaxLoteDescontadoDto>>> ConsultarLotesDescontadosAsync(
        AppDbContext context, int idEmpresa, long[] idsMovimientos)
    {
        if (idsMovimientos.Length == 0) return new();
        var filas = await (from salida in context.EContaxInventarioMovimientosLotes.AsNoTracking()
            where idsMovimientos.Contains(salida.IdMovimiento)
            join lote in context.EContaxInventarioLotes.AsNoTracking().Where(x => x.IdEmpresa == idEmpresa)
                on salida.IdLote equals lote.IdLote into lotes
            from lote in lotes.DefaultIfEmpty()
            orderby salida.IdMovimientoLote
            select new { salida.IdMovimiento, salida.IdLote, NumeroLote = lote == null ? null : lote.NumeroLote, salida.Cantidad })
            .ToListAsync();
        return filas.GroupBy(x => x.IdMovimiento).ToDictionary(g => g.Key,
            g => g.Select(x => new EContaxLoteDescontadoDto(x.IdLote, x.NumeroLote, x.Cantidad)).ToList());
    }

    private static string? GuardarFotoMerma(int idEmpresa, string numero, string? base64, string? nombreOriginal)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        var payload = base64.Contains(',', StringComparison.Ordinal) ? base64[(base64.IndexOf(',') + 1)..] : base64;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(payload); }
        catch (FormatException) { throw new InvalidOperationException("La imagen adjunta no tiene un formato válido."); }
        if (bytes.Length == 0 || bytes.Length > 5 * 1024 * 1024)
            throw new InvalidOperationException("La foto de merma debe pesar máximo 5 MB.");

        var ext = Path.GetExtension(nombreOriginal ?? string.Empty).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp")) ext = ".jpg";

        var carpeta = ArchivosComprobantes.Privado(Directory.GetCurrentDirectory(), "uploads", "mermas", idEmpresa.ToString());
        Directory.CreateDirectory(carpeta);
        var archivo = $"{numero}_{Guid.NewGuid():N}{ext}";
        File.WriteAllBytes(Path.Combine(carpeta, archivo), bytes);
        return $"/uploads/mermas/{idEmpresa}/{archivo}";
    }

    private static string? GuardarPdfMerma(int idEmpresa, string numero, string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        var payload = base64.Contains(',', StringComparison.Ordinal) ? base64[(base64.IndexOf(',') + 1)..] : base64;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(payload); }
        catch (FormatException) { throw new InvalidOperationException("El PDF adjunto no tiene un formato válido."); }
        if (bytes.Length == 0 || bytes.Length > 10 * 1024 * 1024)
            throw new InvalidOperationException("El PDF de justificación debe pesar máximo 10 MB.");

        var carpeta = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "mermas", idEmpresa.ToString());
        Directory.CreateDirectory(carpeta);
        var archivo = $"{numero}_{Guid.NewGuid():N}.pdf";
        File.WriteAllBytes(Path.Combine(carpeta, archivo), bytes);
        return $"/uploads/mermas/{idEmpresa}/{archivo}";
    }

    public async Task<EContaxInventarioOperacionResultadoDto> RegistrarIngresoExternoAsync(int userId, EContaxInventarioIngresoExternoDto dto)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        if (dto.Detalles is null || dto.Detalles.Count == 0 || dto.Detalles.Any(x => x.CodigoProducto <= 0 || x.Cantidad <= 0 || x.CostoReferencial < 0))
            throw new InvalidOperationException("Debe agregar al menos un producto con cantidad mayor a cero y costo referencial válido.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var actor = await _tenant.GetContextAsync(context, userId);
            ExigirAdminEmpresa(actor);
            var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, actor.IdEmpresa);
            var sucursal = ResolverSucursalUnica(actor, sucursales, dto.IdSucursal);
            var metodo = await ObtenerMetodoAsync(context, actor.IdEmpresa);
            string? nombreBodega = null;
            if (dto.IdBodega is > 0)
            {
                var bodega = await context.EContaxBodegas.AsNoTracking().FirstOrDefaultAsync(b =>
                    b.IdBodega == dto.IdBodega.Value && b.IdEmpresa == actor.IdEmpresa && b.IdSucursal == sucursal.IdSucursal && b.Estado);
                if (bodega is null) throw new InvalidOperationException("La bodega seleccionada no pertenece a la sucursal o está inactiva.");
                nombreBodega = bodega.Nombre;
            }
            var numero = $"IE-{DateTime.UtcNow:yyyyMMddHHmmss}";

            foreach (var grupo in dto.Detalles.GroupBy(x => new { x.CodigoProducto, Lote = Normalizar(x.NumeroLote), x.FechaVencimiento, x.UsarCostoReferencial, x.CostoReferencial }))
            {
                var producto = await ObtenerProductoInventariableAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key.CodigoProducto);
                if (producto is null)
                    throw new InvalidOperationException($"El producto {grupo.Key.CodigoProducto} no está disponible en la sucursal seleccionada.");
                var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
                if (grupo.Any(x => !x.PorUnidadBase && x.Cantidad % factor != 0))
                    throw new InvalidOperationException($"El producto {grupo.Key.CodigoProducto} debe ingresarse en presentaciones completas.");
                var cantidad = grupo.Sum(x => x.Cantidad);
                var detalle = grupo.First();
                var existencia = await ObtenerExistenciaAsync(context, actor.IdEmpresa, sucursal.IdSucursal, grupo.Key.CodigoProducto);
                if (dto.IdBodega is > 0) existencia.IdBodega = dto.IdBodega.Value;
                var costo = detalle.UsarCostoReferencial ? detalle.CostoReferencial : existencia.CostoPromedio;
                await AgregarEntradaAsync(context, existencia, cantidad, costo, metodo, detalle.NumeroLote, detalle.FechaVencimiento);
                var obs = string.IsNullOrWhiteSpace(dto.Observacion)
                    ? "Ingreso externo sin factura ($0 crédito IVA)"
                    : $"Ingreso externo sin factura ($0 crédito IVA) · {dto.Observacion.Trim()}";
                if (!string.IsNullOrWhiteSpace(nombreBodega)) obs = $"Bodega: {nombreBodega} · {obs}";
                var mov = CrearMovimiento(existencia, userId, metodo, "INGRESO_EXTERNO", cantidad, obs, "INGRESO_EXTERNO", costo, numero, detalle.NumeroLote, detalle.FechaVencimiento);
                mov.SinCreditoIva = true;
                mov.EsIngresoExterno = true;
                context.EContaxInventarioMovimientos.Add(mov);
            }

            RegistrarAuditoria(context, userId, actor.IdEmpresa, "Ingreso externo sin factura", null,
                new { Numero = numero, Sucursal = sucursal.IdSucursal, SinCreditoIva = true, EsIngresoExterno = true },
                new { Modulo = "Inventarios", Productos = dto.Detalles.Select(x => new { x.CodigoProducto, x.Cantidad, x.CostoReferencial }), Observacion = dto.Observacion });
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return new EContaxInventarioOperacionResultadoDto { Numero = numero, Mensaje = $"Ingreso externo {numero} registrado (sin crédito de IVA)." };
        });
    }

    public async Task AnularEntradaCompraAsync(
        AppDbContext context,
        int userId,
        int idEmpresa,
        int idSucursal,
        IReadOnlyCollection<(int CodigoProducto, decimal Cantidad)> items,
        string? referencia)
    {
        var metodo = await ObtenerMetodoAsync(context, idEmpresa);
        foreach (var grupo in items.Where(x => x.CodigoProducto > 0 && x.Cantidad > 0).GroupBy(x => x.CodigoProducto))
        {
            var producto = await context.Productos.FirstOrDefaultAsync(x =>
                x.Codigo == grupo.Key && x.Idempresa == idEmpresa);
            if (producto is null)
                throw new InvalidOperationException($"No se puede anular la recepción: el producto {grupo.Key} ya no existe en la empresa.");
            if (string.Equals(producto.Tipocompravena, "SERVICIO", StringComparison.OrdinalIgnoreCase))
                continue;

            var existencia = await context.EContaxInventarioExistencias.FirstOrDefaultAsync(x =>
                x.IdEmpresa == idEmpresa && x.IdSucursal == idSucursal && x.CodigoProducto == grupo.Key);
            if (existencia is null)
                throw new InvalidOperationException($"No se puede anular la recepción: no existe inventario para '{producto.Nombre}'.");

            var cantidad = grupo.Sum(x => x.Cantidad) * ObtenerFactorConversion(producto.FactorConversionInventario);
            var costo = await AplicarSalidaAsync(context, existencia, cantidad, metodo);
            context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                existencia, userId, metodo, "ANULACION_RECEPCION", cantidad,
                "Anulación de recepción de compra", "ANULACION_RECEPCION", costo, referencia));
        }
    }

    private static async Task<EContaxInventarioExistencia> ObtenerExistenciaAsync(AppDbContext context, int empresa, int sucursal, int producto)
    {
        var existencia = await context.EContaxInventarioExistencias
            .FromSqlInterpolated($@"
                SELECT [codigo_producto], [id_empresa], [id_sucursal], [id_bodega], [stock_actual],
                       [stock_reservado], [stock_minimo], [stock_maximo], [costo_promedio], [fecha_actualizacion]
                FROM [dbo].[ECONTAX_INVENTARIO_EXISTENCIA] WITH (UPDLOCK, HOLDLOCK)
                WHERE [id_empresa] = {empresa}
                  AND [id_sucursal] = {sucursal}
                  AND [codigo_producto] = {producto}")
            .AsTracking()
            .FirstOrDefaultAsync();
        if (existencia is not null)
            return existencia;

        existencia = new EContaxInventarioExistencia { CodigoProducto = producto, IdEmpresa = empresa, IdSucursal = sucursal };
        context.EContaxInventarioExistencias.Add(existencia);
        return existencia;
    }

    private async Task<decimal> AplicarSalidaAsync(
        AppDbContext context,
        EContaxInventarioExistencia existencia,
        decimal cantidad,
        string metodo,
        List<LoteSalida>? lotesSalida = null,
        bool soloVencidos = false)
    {
        var fechaHoy = Simetric.Services.RelojEcuador.Hoy;

        var lotesQuery = context.EContaxInventarioLotes
            .FromSqlInterpolated($@"
                SELECT [id_lote], [codigo_producto], [id_empresa], [id_sucursal],
                       [cantidad_original], [cantidad_disponible], [costo_unitario],
                       [numero_lote], [fecha_vencimiento], [fecha_ingreso], [id_movimiento_entrada],
                       [EsIngresoExterno], [SinCreditoIva]
                FROM [dbo].[ECONTAX_INVENTARIO_LOTE] WITH (UPDLOCK, HOLDLOCK)
                WHERE [id_empresa] = {existencia.IdEmpresa}
                  AND [id_sucursal] = {existencia.IdSucursal}
                  AND [codigo_producto] = {existencia.CodigoProducto}")
            .Where(x => x.CantidadDisponible > 0 &&
                        (soloVencidos
                            ? x.FechaVencimiento.HasValue && x.FechaVencimiento.Value.Date <= fechaHoy
                            : !x.FechaVencimiento.HasValue || x.FechaVencimiento.Value.Date > fechaHoy));
        var lotesDisponibles = await lotesQuery.ToListAsync();
        var stockLotesDisponible = lotesDisponibles.Sum(x => x.CantidadDisponible);
        var stockDisponible = Math.Max(0, Math.Min(existencia.StockActual, stockLotesDisponible) - existencia.StockReservado);
        if (cantidad > stockDisponible)
            throw new InvalidOperationException($"No se puede retirar el producto: stock disponible no vencido: {stockDisponible:N2}.");

        var lotes = lotesDisponibles.OrderBy(x => x.FechaVencimiento?.Date ?? DateTime.MaxValue)
            .ThenBy(x => x.FechaIngreso).ThenBy(x => x.IdLote);
        var costoPromedioSalida = existencia.CostoPromedio;
        var costo = metodo == "PROMEDIO" ? costoPromedioSalida : 0m;
        var restante = cantidad;
        foreach (var lote in lotes)
        {
            if (restante <= 0) break;
            var tomado = Math.Min(restante, lote.CantidadDisponible);
            if (metodo != "PROMEDIO") costo += tomado * lote.CostoUnitario;
            lotesSalida?.Add(new LoteSalida(lote.IdLote, tomado, lote.CostoUnitario, lote.NumeroLote, lote.FechaVencimiento));
            lote.CantidadDisponible -= tomado;
            restante -= tomado;
        }
        if (restante > 0)
            throw new InvalidOperationException("El inventario no tiene lotes suficientes para completar la salida.");

        existencia.StockActual = Math.Round(existencia.StockActual - cantidad, 4);
        if (existencia.StockActual <= 0)
        {
            existencia.StockActual = 0;
            existencia.CostoPromedio = 0;
        }
        else if (metodo != "PROMEDIO")
        {
            existencia.CostoPromedio = await CalcularCostoPromedioLotesAsync(context, existencia);
        }
        else
        {
            costo = existencia.CostoPromedio;
        }

        existencia.FechaActualizacion = DateTime.UtcNow;
        return cantidad == 0 ? 0 : metodo == "PROMEDIO" ? costoPromedioSalida : costo / cantidad;
    }

    private static async Task ValidarEntradaConLoteAsync(
        AppDbContext context,
        EContaxInventarioExistencia existencia,
        decimal cantidad,
        string? numeroLote,
        DateTime? fechaVencimiento)
    {
        if (cantidad <= 0)
            return;
        if (numeroLote?.Length > 80)
            throw new InvalidOperationException("El número de lote no puede superar 80 caracteres.");
        if (fechaVencimiento is { } fecha && fecha.Date <= DateTime.UtcNow.Date)
            throw new InvalidOperationException("No se puede ingresar stock vencido o que vence hoy.");

        var requiereLote = await context.EContaxInventarioLotes.AnyAsync(x =>
            x.IdEmpresa == existencia.IdEmpresa && x.IdSucursal == existencia.IdSucursal &&
            x.CodigoProducto == existencia.CodigoProducto && x.CantidadDisponible > 0 &&
            (!string.IsNullOrWhiteSpace(x.NumeroLote) || x.FechaVencimiento.HasValue));
        if (requiereLote && string.IsNullOrWhiteSpace(numeroLote))
            throw new InvalidOperationException("Este producto se maneja por lote. Indica el número de lote.");
    }

    private static async Task AgregarEntradaAsync(AppDbContext context, EContaxInventarioExistencia existencia, decimal cantidad, decimal costo, string metodo, string? numeroLote = null, DateTime? fechaVencimiento = null)
    {
        var valorAnterior = existencia.StockActual * existencia.CostoPromedio;
        existencia.StockActual = Math.Round(existencia.StockActual + cantidad, 4);
        existencia.CostoPromedio = existencia.StockActual <= 0
            ? 0
            : Math.Round((valorAnterior + cantidad * costo) / existencia.StockActual, 4);
        existencia.FechaActualizacion = DateTime.UtcNow;
        context.EContaxInventarioLotes.Add(new EContaxInventarioLote
        {
            CodigoProducto = existencia.CodigoProducto,
            IdEmpresa = existencia.IdEmpresa,
            IdSucursal = existencia.IdSucursal,
            CantidadOriginal = cantidad,
            CantidadDisponible = cantidad,
            CostoUnitario = costo,
            FechaIngreso = DateTime.UtcNow,
            NumeroLote = string.IsNullOrWhiteSpace(numeroLote) ? null : numeroLote.Trim(),
            FechaVencimiento = fechaVencimiento?.Date
        });
        await ActualizarPrecioAutomaticoProductoAsync(context, existencia);
    }

    private static async Task ActualizarPrecioAutomaticoProductoAsync(AppDbContext context, EContaxInventarioExistencia existenciaActualizada)
    {
        if (existenciaActualizada.IdEmpresa <= 0 || existenciaActualizada.CodigoProducto <= 0)
            return;

        var prod = await context.Productos.FirstOrDefaultAsync(p =>
            p.Codigo == existenciaActualizada.CodigoProducto && p.Idempresa == existenciaActualizada.IdEmpresa);
        if (prod is null || !prod.PrecioAutomatico || prod.PorcentajeGanancia is null)
            return;
        if (string.Equals(prod.Tipocompravena, "S", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(prod.Tipocompravena, "SERVICIO", StringComparison.OrdinalIgnoreCase))
            return;

        var otrasSucursales = await context.EContaxInventarioExistencias.AsNoTracking()
            .Where(e => e.IdEmpresa == existenciaActualizada.IdEmpresa
                     && e.CodigoProducto == existenciaActualizada.CodigoProducto
                     && e.IdSucursal != existenciaActualizada.IdSucursal
                     && e.StockActual > 0)
            .Select(e => new { e.StockActual, e.CostoPromedio })
            .ToListAsync();

        var totalStock = (existenciaActualizada.StockActual > 0 ? existenciaActualizada.StockActual : 0m)
            + otrasSucursales.Sum(x => x.StockActual);
        decimal costoPromedioBase;
        if (totalStock > 0)
        {
            var valorTotal = (existenciaActualizada.StockActual > 0 ? existenciaActualizada.StockActual * existenciaActualizada.CostoPromedio : 0m)
                + otrasSucursales.Sum(x => x.StockActual * x.CostoPromedio);
            costoPromedioBase = valorTotal / totalStock;
        }
        else
        {
            costoPromedioBase = existenciaActualizada.CostoPromedio;
        }

        if (costoPromedioBase <= 0)
            return;

        var factor = prod.FactorConversionInventario > 0 ? prod.FactorConversionInventario : 1m;
        var costoUnidadVenta = costoPromedioBase * factor;
        prod.ValorUnitario = Math.Round(costoUnidadVenta * (1m + prod.PorcentajeGanancia.Value / 100m), 2, MidpointRounding.AwayFromZero);
    }

    private static async Task ConsolidarLotesPromedioAsync(AppDbContext context, EContaxInventarioExistencia existencia)
    {
        var lotes = await context.EContaxInventarioLotes.Where(x =>
            x.IdEmpresa == existencia.IdEmpresa && x.IdSucursal == existencia.IdSucursal && x.CodigoProducto == existencia.CodigoProducto).ToListAsync();
        context.EContaxInventarioLotes.RemoveRange(lotes);
        if (existencia.StockActual > 0)
            context.EContaxInventarioLotes.Add(new EContaxInventarioLote
            {
                CodigoProducto = existencia.CodigoProducto,
                IdEmpresa = existencia.IdEmpresa,
                IdSucursal = existencia.IdSucursal,
                CantidadOriginal = existencia.StockActual,
                CantidadDisponible = existencia.StockActual,
                CostoUnitario = existencia.CostoPromedio,
                FechaIngreso = DateTime.UtcNow
            });
    }

    private static async Task<decimal> CalcularCostoPromedioLotesAsync(AppDbContext context, EContaxInventarioExistencia existencia)
    {
        var lotes = await context.EContaxInventarioLotes.Where(x =>
            x.IdEmpresa == existencia.IdEmpresa && x.IdSucursal == existencia.IdSucursal &&
            x.CodigoProducto == existencia.CodigoProducto && x.CantidadDisponible > 0).ToListAsync();
        var cantidad = lotes.Sum(x => x.CantidadDisponible);
        return cantidad <= 0 ? 0 : lotes.Sum(x => x.CantidadDisponible * x.CostoUnitario) / cantidad;
    }

    private static EContaxInventarioMovimiento CrearMovimiento(
        EContaxInventarioExistencia existencia,
        int userId,
        string metodo,
        string tipo,
        decimal cantidad,
        string? observacion,
        string referenciaTipo,
        decimal? costoUnitario = null,
        string? referencia = null,
        string? numeroLote = null,
        DateTime? fechaVencimiento = null) => new()
        {
            CodigoProducto = existencia.CodigoProducto,
            IdEmpresa = existencia.IdEmpresa,
            IdSucursal = existencia.IdSucursal,
            TipoMovimiento = tipo,
            Cantidad = cantidad,
            CostoUnitario = costoUnitario ?? existencia.CostoPromedio,
            CostoTotal = Math.Round(cantidad * (costoUnitario ?? existencia.CostoPromedio), 4),
            NumeroLote = numeroLote,
            FechaVencimiento = fechaVencimiento,
            SaldoCantidad = existencia.StockActual,
            SaldoCosto = Math.Round(existencia.StockActual * existencia.CostoPromedio, 4),
            MetodoValoracion = metodo,
            ReferenciaTipo = referenciaTipo,
            Referencia = referencia,
            IdUsuario = userId,
            FechaMovimiento = DateTime.UtcNow,
            Observacion = observacion
        };

    private async Task<Producto?> ObtenerProductoInventariableAsync(AppDbContext context, int empresa, int sucursal, int codigo)
    {
        return await context.Productos.FirstOrDefaultAsync(p => p.Codigo == codigo && p.Estado != false &&
            (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
            ((p.Idempresa == empresa && p.Idsucursal == sucursal) || context.EContaxProductosSucursales.Any(x =>
                x.CodigoProducto == codigo && x.IdEmpresa == empresa && x.IdSucursal == sucursal)));
    }

    public async Task<EContaxProductosParaStockRespuestaDto> GetProductosParaStockAsync(int userId, int? sucursalId, string? filtro)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);
        var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
        var sucursal = ResolverSucursalUnica(userContext, sucursales, sucursalId);

        var usuariosEmpresa = await context.EContaxUsuariosContexto
            .AsNoTracking()
            .Where(x => x.IdEmpresa == userContext.IdEmpresa && x.Estado)
            .Select(x => x.IdUsuario)
            .ToListAsync();
        if (!usuariosEmpresa.Contains(userId)) usuariosEmpresa.Add(userId);
        if (!usuariosEmpresa.Contains(userContext.IdUsuarioTitular)) usuariosEmpresa.Add(userContext.IdUsuarioTitular);
        var usuariosLocalidades = await ObtenerUsuariosLocalidadesAsync(context, userContext.IdEmpresa);

        var query = context.Productos
            .AsNoTracking()
            .Where(p => p.Estado != false &&
                        (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
                        (p.Idempresa == userContext.IdEmpresa ||
                         (p.Idempresa == null && p.Idusuario.HasValue &&
                          (usuariosLocalidades.Contains(p.Idusuario.Value) ||
                           (p.Idusuario < 1_000_000 && usuariosEmpresa.Contains(p.Idusuario.Value))))));

        if (!string.IsNullOrWhiteSpace(filtro))
        {
            var texto = filtro.Trim().ToLowerInvariant();
            query = query.Where(p =>
                (p.Nombre ?? string.Empty).ToLower().Contains(texto) ||
                (p.CodigoPrincipal ?? string.Empty).ToLower().Contains(texto) ||
                p.Codigo.ToString().Contains(texto));
        }

        var productos = await query
            .OrderBy(p => p.Nombre)
            .Select(p => new
            {
                p.Codigo,
                p.CodigoPrincipal,
                p.Nombre,
                p.ValorUnitario,
                p.UnidadMedida,
                p.FactorConversionInventario,
                Categoria = p.TipoProductoNavigation != null ? p.TipoProductoNavigation.Descripcion : null
            })
            .ToListAsync();

        var codigos = productos.Select(x => x.Codigo).ToList();
        var existencias = await context.EContaxInventarioExistencias
            .AsNoTracking()
            .Where(x => x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal && codigos.Contains(x.CodigoProducto))
            .ToDictionaryAsync(x => x.CodigoProducto);

        return new EContaxProductosParaStockRespuestaDto
        {
            PuedeEditar = userContext.EsJefeEmpresa && await _seguridad.PuedeAccederRutaAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar),
            IdSucursalActiva = sucursal.IdSucursal,
            Sucursales = userContext.EsJefeEmpresa ? sucursales : sucursales.Where(s => s.IdSucursal == sucursal.IdSucursal).ToList(),
            Productos = productos.Select(p =>
            {
                existencias.TryGetValue(p.Codigo, out var ex);
                return new EContaxProductoParaStockDto
                {
                    CodigoProducto = p.Codigo,
                    CodigoPrincipal = p.CodigoPrincipal,
                    NombreProducto = p.Nombre,
                    Categoria = string.IsNullOrWhiteSpace(p.Categoria) ? "General" : p.Categoria.Trim(),
                    UnidadMedida = string.IsNullOrWhiteSpace(p.UnidadMedida) ? "UNIDAD" : p.UnidadMedida.Trim().ToUpperInvariant(),
                    FactorConversion = p.FactorConversionInventario <= 0 ? 1m : p.FactorConversionInventario,
                    CostoReferencia = p.ValorUnitario ?? 0m,
                    StockActual = ex?.StockActual ?? 0m,
                    StockMinimo = ex?.StockMinimo ?? 0m,
                    StockMaximo = ex?.StockMaximo ?? 0m,
                    TieneExistencia = ex is not null
                };
            }).ToList()
        };
    }

    public async Task<int> InicializarStockLoteAsync(int userId, List<EContaxInicializarStockItemDto> items)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Inventarios, EContaxAccion.Editar);
        if (items is null || items.Count == 0)
            throw new InvalidOperationException("Seleccione al menos un producto para asignar stock.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var userContext = await _tenant.GetContextAsync(context, userId);
            ExigirAdminEmpresa(userContext);
            var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
            var metodo = await ObtenerMetodoAsync(context, userContext.IdEmpresa);

            var usuariosEmpresa = await context.EContaxUsuariosContexto
                .AsNoTracking()
                .Where(x => x.IdEmpresa == userContext.IdEmpresa && x.Estado)
                .Select(x => x.IdUsuario)
                .ToListAsync();
            if (!usuariosEmpresa.Contains(userId)) usuariosEmpresa.Add(userId);
            if (!usuariosEmpresa.Contains(userContext.IdUsuarioTitular)) usuariosEmpresa.Add(userContext.IdUsuarioTitular);
            var usuariosLocalidades = await ObtenerUsuariosLocalidadesAsync(context, userContext.IdEmpresa);

            int procesados = 0;
            foreach (var item in items)
            {
                if (item.Cantidad < 0)
                    throw new InvalidOperationException("La cantidad no puede ser negativa.");
                if (item.StockMinimo is < 0 || item.StockMaximo is < 0)
                    throw new InvalidOperationException("Los stocks mínimo y máximo no pueden ser negativos.");
                if (item.StockMaximo is > 0 && (item.StockMinimo ?? 0) > item.StockMaximo.Value)
                    throw new InvalidOperationException("El stock mínimo no puede ser mayor que el stock máximo.");

                var sucursal = ResolverSucursalUnica(userContext, sucursales, item.IdSucursal);
                var producto = await context.Productos.FirstOrDefaultAsync(p =>
                    p.Codigo == item.CodigoProducto &&
                    p.Estado != false &&
                    (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
                    (p.Idempresa == userContext.IdEmpresa ||
                     (p.Idempresa == null && p.Idusuario.HasValue &&
                          (usuariosLocalidades.Contains(p.Idusuario.Value) ||
                           (p.Idusuario < 1_000_000 && usuariosEmpresa.Contains(p.Idusuario.Value))))));

                if (producto is null)
                    throw new InvalidOperationException($"El producto #{item.CodigoProducto} no existe, está inactivo o es un servicio.");

                if (producto.Idempresa is null)
                    producto.Idempresa = userContext.IdEmpresa;
                if (producto.Idsucursal is null)
                    producto.Idsucursal = sucursal.IdSucursal;
                producto.Estado ??= true;
                producto.Inventario = true;

                bool yaAsignado = await context.EContaxProductosSucursales.AnyAsync(x =>
                    x.CodigoProducto == producto.Codigo && x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal);
                if (!yaAsignado && (producto.Idempresa != userContext.IdEmpresa || producto.Idsucursal != sucursal.IdSucursal))
                {
                    context.EContaxProductosSucursales.Add(new EContaxProductoSucursal
                    {
                        CodigoProducto = producto.Codigo,
                        IdEmpresa = userContext.IdEmpresa,
                        IdSucursal = sucursal.IdSucursal
                    });
                }

                var existencia = await ObtenerExistenciaAsync(context, userContext.IdEmpresa, sucursal.IdSucursal, producto.Codigo);
                if (item.StockMinimo.HasValue) existencia.StockMinimo = Math.Max(0, item.StockMinimo.Value);
                if (item.StockMaximo.HasValue) existencia.StockMaximo = Math.Max(0, item.StockMaximo.Value);

                if (item.Cantidad > 0)
                {
                    var costo = item.CostoUnitario ?? (existencia.CostoPromedio > 0 ? existencia.CostoPromedio : (producto.ValorUnitario ?? 0m));
                    if (costo < 0) throw new InvalidOperationException("El costo unitario no puede ser negativo.");
                    await ValidarEntradaConLoteAsync(context, existencia, item.Cantidad, item.NumeroLote, item.FechaVencimiento);
                    await AgregarEntradaAsync(context, existencia, item.Cantidad, costo, metodo, item.NumeroLote, item.FechaVencimiento);
                    context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                        existencia, userId, metodo, "ENTRADA",
                        item.Cantidad, string.IsNullOrWhiteSpace(item.Observacion) ? "Carga inicial de stock" : item.Observacion.Trim(),
                        "INICIAL", costo, null, item.NumeroLote, item.FechaVencimiento));
                }
                else
                {
                    existencia.FechaActualizacion = DateTime.UtcNow;
                }

                procesados++;
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return procesados;
        });
    }

    private async Task<string> ObtenerMetodoAsync(AppDbContext context, int empresa) =>
        NormalizarMetodo(await context.EContaxInventarioConfiguraciones.AsNoTracking()
            .Where(x => x.IdEmpresa == empresa).Select(x => x.MetodoValoracion).FirstOrDefaultAsync());

    private static string NormalizarMetodo(string? metodo)
    {
        var value = (metodo ?? string.Empty).Trim().ToUpperInvariant();
        return Metodos.Contains(value) ? value : "PROMEDIO";
    }

    private static bool EsEntradaReporte(string tipo) => tipo is
        "ENTRADA" or "INGRESO_EXTERNO" or "TRANSFER_ENTRADA" or "TOMA_FISICA_ENTRADA" or "DEVOLUCION_VENTA";

    private static bool EsSalidaReporte(string tipo) => tipo is
        "SALIDA" or "AUTOCONSUMO" or "MERMA" or "BAJA_VENCIDO" or "TRANSFER_SALIDA" or "TOMA_FISICA_SALIDA" or "DEVOLUCION_COMPRA" or "DEVOLUCION_VENTA_REVERSA";

    private static void RegistrarAuditoria(AppDbContext context, int userId, int idEmpresa, string accion, object? valoresPrevios, object? valorNuevo, object detalles)
    {
        context.Auditorias.Add(new Auditoria
        {
            IdUsuario = userId,
            IdEmpresa = idEmpresa,
            Fecha = DateTime.Now,
            Accion = $"Inventarios: {accion}",
            ValoresPrevios = valoresPrevios is null ? null : JsonSerializer.Serialize(valoresPrevios),
            ValorNuevo = valorNuevo is null ? null : JsonSerializer.Serialize(valorNuevo),
            Detalles = JsonSerializer.Serialize(detalles)
        });
    }

    private static void ExigirAdminEmpresa(EContaxUserContext context)
    {
        if (!context.EsJefeEmpresa)
            throw new InvalidOperationException("Solo el administrador de la empresa puede modificar el inventario.");
    }

    private static string? ObtenerAlerta(decimal stock, decimal minimo, decimal maximo) =>
        minimo > 0 && stock <= minimo ? "MINIMO" : maximo > 0 && stock > maximo ? "MAXIMO" : null;

    private static void ValidarDetallesOperacion(IReadOnlyCollection<EContaxInventarioOperacionDetalleDto> detalles)
    {
        if (detalles.Count == 0 || detalles.Any(x => x.CodigoProducto <= 0 || x.Cantidad <= 0))
            throw new InvalidOperationException("La operación debe contener productos con cantidades mayores que cero.");
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static decimal ObtenerFactorConversion(decimal factor) => factor <= 0 ? 1m : factor;

    private static List<EContaxSucursalDto> ResolverSucursalesConsulta(
        EContaxUserContext userContext,
        List<EContaxSucursalDto> sucursales,
        int? sucursalId)
    {
        if (sucursalId is > 0)
        {
            var explicita = sucursales.FirstOrDefault(x => x.IdSucursal == sucursalId.Value);
            if (explicita is not null)
                return [explicita];
        }
        if (!userContext.EsJefeEmpresa)
        {
            var propia = sucursales.FirstOrDefault(x => x.IdSucursal == userContext.IdSucursal);
            return propia is null ? throw new InvalidOperationException("El usuario no tiene una sucursal activa.") : [propia];
        }
        if (!sucursalId.HasValue || sucursalId == 0)
            return sucursales;
        var seleccionada = sucursales.FirstOrDefault(x => x.IdSucursal == (sucursalId ?? userContext.IdSucursal));
        return seleccionada is null
            ? throw new InvalidOperationException("La sucursal seleccionada no es válida.")
            : [seleccionada];
    }

    private static EContaxSucursalDto ResolverSucursalUnica(
        EContaxUserContext userContext,
        List<EContaxSucursalDto> sucursales,
        int? sucursalId)
    {
        var objetivoId = sucursalId is > 0 ? sucursalId.Value : userContext.IdSucursal;
        var sucursal = sucursales.FirstOrDefault(x => x.IdSucursal == objetivoId);
        return sucursal ?? throw new InvalidOperationException("La sucursal seleccionada no es válida.");
    }

    internal static IQueryable<ComprasFactura> ComprasDeEmpresa(AppDbContext context, int empresa) =>
        context.ComprasFacturas.Where(compra => compra.IdEmpresa == empresa ||
            (compra.IdEmpresa == null && context.Emisores.Any(emisor =>
                emisor.Codigo == compra.CodEmisor && emisor.IdEmpresa == empresa)));

    internal static IQueryable<ComprasFactura> ComprasConOrden(AppDbContext context, int empresa, int? sucursal, int? ordenId = null)
    {
        var ordenes = context.EContaxOrdenesCompra.Where(o => o.IdEmpresa == empresa && o.Estado != "CANCELADA" &&
            (!sucursal.HasValue || o.IdSucursal == sucursal.Value) &&
            (!ordenId.HasValue || o.IdOrdenCompra == ordenId.Value));

        var referencias = ordenes.Select(o => new
        {
            o.IdProveedorCliente,
            o.IdSucursal,
            Numero = o.NumeroFacturaProveedor,
            Clave = o.ClaveAccesoProveedor
        }).Concat(
            from orden in ordenes
            join recepcion in context.EContaxRecepcionesCompra on orden.IdOrdenCompra equals recepcion.IdOrdenCompra
            where recepcion.IdEmpresa == empresa && recepcion.Estado != "ANULADA"
            select new
            {
                orden.IdProveedorCliente,
                orden.IdSucursal,
                Numero = recepcion.NumeroFacturaProveedor,
                Clave = recepcion.ClaveAccesoProveedor
            });

        return ComprasDeEmpresa(context, empresa).Where(compra => compra.Estado == true &&
            referencias.Any(r => (compra.IdSucursal == null || compra.IdSucursal == r.IdSucursal) &&
                ((r.Clave != null && r.Clave != "" && (r.Clave == compra.CodClave || r.Clave == compra.NumAutorizacion)) ||
                 (compra.CodClientes == r.IdProveedorCliente && r.Numero != null && r.Numero != "" &&
                  r.Numero.Replace("-", "") == ((compra.Serie ?? "") + (compra.NumFactura ?? "")).Replace("-", "")))));
    }

    public async Task<List<CompraPendienteRecepcionDto>> ListarComprasPendientesRecepcionAsync(int userId, int? sucursalId = null)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.ComprasRecepciones, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);

        var query = ComprasDeEmpresa(context, userContext.IdEmpresa).AsNoTracking()
            .Where(c => c.Estado == true &&
                        (c.Inventario == null || c.Inventario == false) &&
                        (c.CodDocumento == "01" || c.CodDocumento == "03") &&
                        (c.TipoDocumento == null || c.TipoDocumento == "COM" || c.TipoDocumento == "COMPRA" || c.TipoDocumento == "LIQ"));

        if (!userContext.EsJefeEmpresa && userContext.IdSucursal is > 0)
            query = query.Where(c => c.IdSucursal == userContext.IdSucursal.Value || c.IdSucursal == null);
        else if (sucursalId is > 0)
            query = query.Where(c => c.IdSucursal == sucursalId.Value || c.IdSucursal == null);

        var vinculadas = ComprasConOrden(context, userContext.IdEmpresa,
            userContext.EsJefeEmpresa ? sucursalId : userContext.IdSucursal ?? sucursalId);
        query = query.Where(c => !vinculadas.Any(v => v.CodFactura == c.CodFactura));

        var cabeceras = await (
            from c in query
            join cl in context.Clientes.AsNoTracking().Where(x => x.Idempresa == userContext.IdEmpresa)
                on c.CodClientes equals cl.Codcliente into cls
            from cl in cls.DefaultIfEmpty()
            orderby c.FechaRegistro descending, c.CodFactura descending
            select new
            {
                c.CodFactura,
                c.Serie,
                c.NumFactura,
                c.FchAutorizacion,
                c.ValorTotal,
                Proveedor = cl == null
                    ? "Proveedor sin nombre"
                    : (cl.Nombrerazonsocial ?? cl.Nombrecomercial ?? ((cl.Nombres ?? "") + " " + (cl.Apellidos ?? "")).Trim()),
                RucProveedor = cl == null ? "" : (cl.Numeroidentificacion ?? "")
            }).ToListAsync();

        if (cabeceras.Count == 0)
            return [];

        var ids = cabeceras.Select(x => x.CodFactura).ToList();
        var detalles = await context.ComprasDetalleFac.AsNoTracking()
            .Where(d => ids.Contains(d.CodFactura))
            .OrderBy(d => d.CodLinea)
            .Select(d => new
            {
                d.CodFactura,
                d.CodLinea,
                d.CodPrincipal,
                d.DescripProducto,
                d.CantProducto,
                d.PrecioProducto,
                d.ValorTotal,
                d.CodProducto
            })
            .ToListAsync();

        var detallesPorFactura = detalles.GroupBy(d => d.CodFactura).ToDictionary(g => g.Key, g => g.ToList());

        return cabeceras.Select(c =>
        {
            var serie = c.Serie ?? "";
            var numeroDoc = serie.Length == 6
                ? $"{serie[..3]}-{serie[3..]}-{c.NumFactura}"
                : $"{serie}-{c.NumFactura}".Trim('-');
            var lines = detallesPorFactura.TryGetValue(c.CodFactura, out var list)
                ? list.Select(d => new CompraPendienteDetalleDto
                {
                    CodLinea = d.CodLinea,
                    CodPrincipal = d.CodPrincipal ?? "",
                    Descripcion = d.DescripProducto ?? "Item",
                    Cantidad = d.CantProducto ?? 0m,
                    PrecioUnitario = d.PrecioProducto ?? 0m,
                    ValorTotal = d.ValorTotal ?? 0m,
                    CodProductoActual = d.CodProducto
                }).ToList()
                : [];

            return new CompraPendienteRecepcionDto
            {
                CodFactura = c.CodFactura,
                NumeroDocumento = numeroDoc,
                Proveedor = c.Proveedor,
                RucProveedor = c.RucProveedor,
                FechaEmision = c.FchAutorizacion,
                ValorTotal = c.ValorTotal ?? 0m,
                Detalles = lines
            };
        }).ToList();
    }

    public async Task<List<CompraIngresadaRecepcionDto>> ListarComprasIngresadasRecepcionAsync(int userId, int? sucursalId = null)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.ComprasRecepciones, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);

        var query = ComprasDeEmpresa(context, userContext.IdEmpresa).AsNoTracking()
            .Where(c => c.Estado == true &&
                        c.Inventario == true &&
                        (c.CodDocumento == "01" || c.CodDocumento == "03") &&
                        (c.TipoDocumento == null || c.TipoDocumento == "COM" || c.TipoDocumento == "COMPRA" || c.TipoDocumento == "LIQ"));

        if (!userContext.EsJefeEmpresa && userContext.IdSucursal is > 0)
            query = query.Where(c => c.IdSucursal == userContext.IdSucursal.Value || c.IdSucursal == null);
        else if (sucursalId is > 0)
            query = query.Where(c => c.IdSucursal == sucursalId.Value || c.IdSucursal == null);

        var cabeceras = await (
            from c in query
            join cl in context.Clientes.AsNoTracking().Where(x => x.Idempresa == userContext.IdEmpresa)
                on c.CodClientes equals cl.Codcliente into cls
            from cl in cls.DefaultIfEmpty()
            orderby c.FechaRegistro descending, c.CodFactura descending
            select new
            {
                c.CodFactura,
                c.Serie,
                c.NumFactura,
                c.FchAutorizacion,
                c.FechaRegistro,
                c.ValorTotal,
                Proveedor = cl == null
                    ? "Proveedor sin nombre"
                    : (cl.Nombrerazonsocial ?? cl.Nombrecomercial ?? ((cl.Nombres ?? "") + " " + (cl.Apellidos ?? "")).Trim()),
                RucProveedor = cl == null ? "" : (cl.Numeroidentificacion ?? "")
            }).ToListAsync();

        if (cabeceras.Count == 0)
            return [];

        var ids = cabeceras.Select(x => x.CodFactura).ToList();
        var detalles = await (
            from d in context.ComprasDetalleFac.AsNoTracking()
            join p in context.Productos.AsNoTracking().Where(x => x.Idempresa == userContext.IdEmpresa ||
                    (x.Idempresa == null && x.Idusuario == userContext.IdUsuarioTitular))
                on d.CodProducto equals p.Codigo into prods
            from p in prods.DefaultIfEmpty()
            where ids.Contains(d.CodFactura)
            orderby d.CodLinea
            select new
            {
                d.CodFactura,
                d.CodLinea,
                d.CodProducto,
                d.CodPrincipal,
                d.DescripProducto,
                d.CantProducto,
                d.PrecioProducto,
                d.ValorTotal,
                d.Observacion,
                NombreProductoInventario = p == null ? null : p.Nombre
            }).ToListAsync();

        var detallesPorFactura = detalles.GroupBy(d => d.CodFactura).ToDictionary(g => g.Key, g => g.ToList());

        return cabeceras.Select(c =>
        {
            var serie = c.Serie ?? "";
            var numeroDoc = serie.Length == 6
                ? $"{serie[..3]}-{serie[3..]}-{c.NumFactura}"
                : $"{serie}-{c.NumFactura}".Trim('-');

            var lines = detallesPorFactura.TryGetValue(c.CodFactura, out var list)
                ? list.Select(d => new CompraIngresadaDetalleDto
                {
                    CodLinea = d.CodLinea,
                    CodigoProducto = d.CodProducto,
                    ProductoInventario = d.CodProducto > 0
                        ? (string.IsNullOrWhiteSpace(d.NombreProductoInventario) ? $"Producto #{d.CodProducto}" : d.NombreProductoInventario)
                        : "Omitido (no inventariar)",
                    DescripcionFactura = d.DescripProducto ?? "Item",
                    Cantidad = d.CantProducto ?? 0m,
                    PrecioUnitario = d.PrecioProducto ?? 0m,
                    ValorTotal = d.ValorTotal ?? 0m,
                    Bodega = ExtraerTextoBodega(d.Observacion)
                }).ToList()
                : [];

            var bodegas = lines
                .Select(x => x.Bodega)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new CompraIngresadaRecepcionDto
            {
                CodFactura = c.CodFactura,
                NumeroDocumento = numeroDoc,
                Proveedor = c.Proveedor,
                RucProveedor = c.RucProveedor,
                FechaEmision = c.FchAutorizacion ?? c.FechaRegistro,
                ValorTotal = c.ValorTotal ?? 0m,
                TotalCantidad = lines.Where(x => x.CodigoProducto > 0).Sum(x => x.Cantidad),
                BodegaResumen = bodegas.Count > 0 ? string.Join(", ", bodegas) : "Sucursal sin bodega",
                Detalles = lines
            };
        }).ToList();
    }

    private static EContaxBodega? BuscarBodegaHistorica(IEnumerable<EContaxBodega> bodegas, int sucursal, string texto)
        => bodegas.FirstOrDefault(b => b.IdSucursal == sucursal &&
            (string.Equals(b.Nombre, texto, StringComparison.OrdinalIgnoreCase) ||
             string.Equals($"{b.Nombre} ({b.Codigo})", texto, StringComparison.OrdinalIgnoreCase)));

    private static string ExtraerTextoBodega(string? observacion)
    {
        if (string.IsNullOrWhiteSpace(observacion))
            return string.Empty;

        const string marcador = "Bodega:";
        var idx = observacion.IndexOf(marcador, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return string.Empty;

        var texto = observacion[(idx + marcador.Length)..].Trim();
        var fin = texto.IndexOf(']');
        if (fin >= 0)
            texto = texto[..fin].Trim();
        return texto;
    }

    public async Task<int> HomologarEIngresarCompraAsync(
        int userId,
        int codFactura,
        int? sucursalId,
        IReadOnlyCollection<HomologacionCompraLineaDto> lineas)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.ComprasRecepciones, EContaxAccion.Crear);

        var ingresadas = 0;
        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            ingresadas = 0;
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var userContext = await _tenant.GetContextAsync(context, userId);
            var sucursales = await _tenant.GetSucursalesEmpresaAsync(context, userContext.IdEmpresa);
            var sucursal = ResolverSucursalUnica(userContext, sucursales, sucursalId);

            var usuariosEmpresa = await context.EContaxUsuariosContexto
                .Where(x => x.IdEmpresa == userContext.IdEmpresa && x.Estado && !x.Suspendido)
                .Select(x => x.IdUsuario)
                .ToListAsync();
            var usuariosLocalidades = await ObtenerUsuariosLocalidadesAsync(context, userContext.IdEmpresa);

            var compra = await ComprasDeEmpresa(context, userContext.IdEmpresa).FirstOrDefaultAsync(x =>
                x.CodFactura == codFactura &&
                x.Estado == true &&
                (x.CodDocumento == "01" || x.CodDocumento == "03") &&
                (x.TipoDocumento == null || x.TipoDocumento == "COM" || x.TipoDocumento == "COMPRA" || x.TipoDocumento == "LIQ") &&
                (x.IdSucursal == null || x.IdSucursal == sucursal.IdSucursal));

            if (compra is null)
                throw new InvalidOperationException("No se encontró la compra registrada.");
            if (compra.Inventario == true)
                throw new InvalidOperationException("Esta compra ya fue ingresada a recepción/inventario.");

            if (await ComprasConOrden(context, userContext.IdEmpresa, sucursal.IdSucursal).AnyAsync(c => c.CodFactura == codFactura))
                throw new InvalidOperationException("La factura está vinculada a una orden de compra. Registra el ingreso desde la orden.");

            var detallesDb = await context.ComprasDetalleFac
                .Where(x => x.CodFactura == codFactura)
                .ToListAsync();

            var metodo = await ObtenerMetodoAsync(context, userContext.IdEmpresa);
            var bodegasActivas = await context.EContaxBodegas
                .AsNoTracking()
                .Where(b => b.IdEmpresa == userContext.IdEmpresa && b.IdSucursal == sucursal.IdSucursal && b.Estado)
                .ToDictionaryAsync(b => b.IdBodega);
            var serie = compra.Serie ?? "";
            var numeroDoc = serie.Length == 6
                ? $"{serie[..3]}-{serie[3..]}-{compra.NumFactura}"
                : $"{serie}-{compra.NumFactura}".Trim('-');
            var referencia = $"COMPRA:{compra.CodFactura}";

            foreach (var linea in lineas)
            {
                var detalleDb = detallesDb.FirstOrDefault(d => d.CodLinea == linea.CodLinea);
                var codigoProductoDestino = linea.CodigoProducto;

                if (!linea.CrearNuevoProducto && codigoProductoDestino <= 0)
                {
                    if (detalleDb is not null)
                        detalleDb.Inventariado = true;
                    continue;
                }

                EContaxBodega? bodegaSeleccionada = null;
                if (bodegasActivas.Count > 0)
                {
                    if (linea.IdBodega is not > 0 || !bodegasActivas.TryGetValue(linea.IdBodega.Value, out bodegaSeleccionada))
                        throw new InvalidOperationException("Selecciona una bodega válida de la sucursal actual para cada producto.");
                }
                var bodegaTexto = bodegaSeleccionada is not null
                    ? $"Bodega: {bodegaSeleccionada.Nombre} ({bodegaSeleccionada.Codigo})"
                    : null;

                if (linea.CantidadIngreso <= 0)
                    throw new InvalidOperationException("La cantidad a ingresar debe ser mayor a cero.");
                if (linea.CostoUnitario < 0)
                    throw new InvalidOperationException("El costo unitario no puede ser negativo.");
                if (linea.FechaVencimiento is { } fv && fv.Date <= DateTime.UtcNow.Date)
                    throw new InvalidOperationException("La fecha de vencimiento debe ser posterior a hoy.");

                Producto? producto;
                if (linea.CrearNuevoProducto)
                {
                    if (string.IsNullOrWhiteSpace(linea.NuevoNombreProducto))
                        throw new InvalidOperationException("Indica el nombre del nuevo producto a crear.");

                    producto = new Producto
                    {
                        Nombre = string.Join(" ", linea.NuevoNombreProducto.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant(),
                        CodigoPrincipal = string.IsNullOrWhiteSpace(linea.NuevoCodigoPrincipal) ? null : linea.NuevoCodigoPrincipal.Trim(),
                        ValorUnitario = linea.CostoUnitario > 0 ? linea.CostoUnitario : 0m,
                        Tipocompravena = "B",
                        Inventario = true,
                        UnidadMedida = string.IsNullOrWhiteSpace(linea.NuevaUnidadMedida) ? "UNIDAD" : linea.NuevaUnidadMedida.Trim().ToUpperInvariant(),
                        FactorConversionInventario = linea.NuevoFactorConversion > 0 ? Math.Round(linea.NuevoFactorConversion, 4) : 1m,
                        Idempresa = userContext.IdEmpresa,
                        Idsucursal = sucursal.IdSucursal,
                        Idusuario = userContext.IdUsuarioTitular > 0 ? userContext.IdUsuarioTitular : userId,
                        Estado = true
                    };
                    context.Productos.Add(producto);
                    await context.SaveChangesAsync();
                    codigoProductoDestino = producto.Codigo;
                }
                else
                {
                    producto = await context.Productos.FirstOrDefaultAsync(p =>
                        p.Codigo == codigoProductoDestino &&
                        p.Estado != false &&
                        (p.Tipocompravena == null || (p.Tipocompravena.ToUpper() != "SERVICIO" && p.Tipocompravena.ToUpper() != "S")) &&
                        (p.Idempresa == userContext.IdEmpresa ||
                         (p.Idempresa == null && p.Idusuario.HasValue &&
                          (usuariosLocalidades.Contains(p.Idusuario.Value) ||
                           (p.Idusuario < 1_000_000 && usuariosEmpresa.Contains(p.Idusuario.Value))))));

                    if (producto is null)
                        throw new InvalidOperationException($"El producto #{codigoProductoDestino} no existe, está inactivo o es un servicio.");
                }

                if (producto.Idempresa is null)
                    producto.Idempresa = userContext.IdEmpresa;
                if (producto.Idsucursal is null)
                    producto.Idsucursal = sucursal.IdSucursal;
                producto.Estado ??= true;
                producto.Inventario = true;

                bool yaAsignado = await context.EContaxProductosSucursales.AnyAsync(x =>
                    x.CodigoProducto == producto.Codigo && x.IdEmpresa == userContext.IdEmpresa && x.IdSucursal == sucursal.IdSucursal);
                if (!yaAsignado && (producto.Idempresa != userContext.IdEmpresa || producto.Idsucursal != sucursal.IdSucursal))
                {
                    context.EContaxProductosSucursales.Add(new EContaxProductoSucursal
                    {
                        CodigoProducto = producto.Codigo,
                        IdEmpresa = userContext.IdEmpresa,
                        IdSucursal = sucursal.IdSucursal
                    });
                }

                var existencia = await ObtenerExistenciaAsync(context, userContext.IdEmpresa, sucursal.IdSucursal, producto.Codigo);
                if (bodegaSeleccionada is not null)
                    existencia.IdBodega = bodegaSeleccionada.IdBodega;
                var factor = ObtenerFactorConversion(producto.FactorConversionInventario);
                if ((factor > 1m && !linea.PorEnvase) || linea.CantidadIngreso != decimal.Truncate(linea.CantidadIngreso))
                    throw new InvalidOperationException("La recepción requiere una cantidad entera de presentaciones. Selecciona Envases si el producto tiene factor de conversión.");
                var cantidadBase = linea.PorEnvase ? linea.CantidadIngreso * factor : linea.CantidadIngreso;
                var costoBase = linea.PorEnvase && factor > 0 ? linea.CostoUnitario / factor : linea.CostoUnitario;

                await ValidarEntradaConLoteAsync(context, existencia, cantidadBase, linea.NumeroLote, linea.FechaVencimiento);
                await AgregarEntradaAsync(context, existencia, cantidadBase, costoBase, metodo, linea.NumeroLote, linea.FechaVencimiento);
                var observacionMovimiento = bodegaTexto is not null
                    ? $"Recepción de compra {numeroDoc} · {bodegaTexto}"
                    : $"Recepción de compra {numeroDoc}";
                context.EContaxInventarioMovimientos.Add(CrearMovimiento(
                    existencia, userId, metodo, "ENTRADA",
                    cantidadBase, observacionMovimiento, "RECEPCION",
                    costoBase, referencia, linea.NumeroLote, linea.FechaVencimiento));

                if (detalleDb is not null)
                {
                    detalleDb.CodProducto = producto.Codigo;
                    detalleDb.Inventariado = true;
                    if (!string.IsNullOrWhiteSpace(bodegaTexto))
                        detalleDb.Observacion = bodegaTexto;
                }

                ingresadas++;
            }

            compra.IdEmpresa ??= userContext.IdEmpresa;
            compra.IdSucursal ??= sucursal.IdSucursal;
            compra.Inventario = true;
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        });

        return ingresadas;
    }

    public sealed class CompraPendienteRecepcionDto
    {
        public int CodFactura { get; set; }
        public string NumeroDocumento { get; set; } = "";
        public string Proveedor { get; set; } = "";
        public string RucProveedor { get; set; } = "";
        public DateTime? FechaEmision { get; set; }
        public decimal ValorTotal { get; set; }
        public List<CompraPendienteDetalleDto> Detalles { get; set; } = [];
    }

    public sealed class CompraPendienteDetalleDto
    {
        public int CodLinea { get; set; }
        public string CodPrincipal { get; set; } = "";
        public string Descripcion { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal ValorTotal { get; set; }
        public int CodProductoActual { get; set; }
    }

    public sealed class HomologacionCompraLineaDto
    {
        public int CodLinea { get; set; }
        public int CodigoProducto { get; set; }
        public int? IdBodega { get; set; }
        public bool CrearNuevoProducto { get; set; }
        public string? NuevoNombreProducto { get; set; }
        public string? NuevoCodigoPrincipal { get; set; }
        public string? NuevaUnidadMedida { get; set; }
        public decimal NuevoFactorConversion { get; set; } = 1m;
        public decimal CantidadIngreso { get; set; }
        public decimal CostoUnitario { get; set; }
        public bool PorEnvase { get; set; }
        public string? NumeroLote { get; set; }
        public DateTime? FechaVencimiento { get; set; }
    }

    public sealed class CompraIngresadaRecepcionDto
    {
        public int CodFactura { get; set; }
        public string NumeroDocumento { get; set; } = "";
        public string Proveedor { get; set; } = "";
        public string RucProveedor { get; set; } = "";
        public DateTime? FechaEmision { get; set; }
        public decimal ValorTotal { get; set; }
        public decimal TotalCantidad { get; set; }
        public string BodegaResumen { get; set; } = "";
        public List<CompraIngresadaDetalleDto> Detalles { get; set; } = [];
    }

    public sealed class CompraIngresadaDetalleDto
    {
        public int CodLinea { get; set; }
        public int CodigoProducto { get; set; }
        public string ProductoInventario { get; set; } = "";
        public string DescripcionFactura { get; set; } = "";
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal ValorTotal { get; set; }
        public string Bodega { get; set; } = "";
    }

    public async Task<HistorialComprasProveedorDto> ObtenerHistorialComprasProveedorAsync(
        int userId,
        string? rucProveedor,
        string? nombreProveedor)
    {
        await _seguridad.ExigirAccionAsync(userId, EContaxRoutes.Clientes, EContaxAccion.Ver);
        await using var context = await _dbFactory.CreateDbContextAsync();
        var userContext = await _tenant.GetContextAsync(context, userId);

        var ruc = (rucProveedor ?? string.Empty).Trim();
        var nombre = (nombreProveedor ?? string.Empty).Trim();

        var resultado = new HistorialComprasProveedorDto
        {
            NombreProveedor = string.IsNullOrWhiteSpace(nombre) ? "Proveedor" : nombre,
            RucProveedor = ruc
        };

        if (string.IsNullOrWhiteSpace(ruc) && string.IsNullOrWhiteSpace(nombre))
            return resultado;

        // Resolver IDs de cliente/proveedor por RUC o nombre
        var clientesQuery = context.Clientes.AsNoTracking().Where(c => c.Idempresa == userContext.IdEmpresa);
        List<Cliente> clientesMatch;
        if (!string.IsNullOrWhiteSpace(ruc))
        {
            clientesMatch = await clientesQuery
                .Where(c => c.Numeroidentificacion == ruc)
                .ToListAsync();
        }
        else
        {
            var nombreLower = nombre.ToLowerInvariant();
            clientesMatch = await clientesQuery
                .Where(c =>
                    (c.Nombrerazonsocial != null && c.Nombrerazonsocial.ToLower() == nombreLower) ||
                    (c.Nombrecomercial != null && c.Nombrecomercial.ToLower() == nombreLower))
                .ToListAsync();
        }

        var clienteIds = clientesMatch.Select(c => c.Codcliente).Distinct().ToList();
        var primerCliente = clientesMatch.FirstOrDefault();
        if (primerCliente is not null)
        {
            if (string.IsNullOrWhiteSpace(resultado.RucProveedor))
                resultado.RucProveedor = primerCliente.Numeroidentificacion ?? string.Empty;
            if (string.IsNullOrWhiteSpace(nombre))
            {
                resultado.NombreProveedor = primerCliente.Nombrerazonsocial
                    ?? primerCliente.Nombrecomercial
                    ?? $"{primerCliente.Nombres} {primerCliente.Apellidos}".Trim();
            }
        }

        var comprasDocs = new List<HistorialCompraDocumentoDto>();
        var registrosProducto = new List<(int CodigoProducto, string CodigoPrincipal, string NombreInventario, string UnidadMedida, decimal Cantidad, decimal PrecioUnitario, DateTime Fecha, string Documento, string ClaveDocumento)>();

        // 1. Facturas de compra (ComprasFacturas + ComprasDetalleFac)
        if (clienteIds.Count > 0)
        {
            var facturas = await ComprasDeEmpresa(context, userContext.IdEmpresa).AsNoTracking()
                .Where(c => c.Estado == true &&
                            c.CodClientes.HasValue && clienteIds.Contains(c.CodClientes.Value) &&
                            (c.CodDocumento == "01" || c.CodDocumento == "03") &&
                            (c.TipoDocumento == null || c.TipoDocumento == "COM" || c.TipoDocumento == "COMPRA" || c.TipoDocumento == "LIQ") &&
                            (userContext.EsJefeEmpresa || c.IdSucursal == userContext.IdSucursal))
                .OrderByDescending(c => c.FchAutorizacion ?? c.FechaRegistro)
                .ThenByDescending(c => c.CodFactura)
                .Select(c => new
                {
                    c.CodFactura,
                    c.Serie,
                    c.NumFactura,
                    Fecha = c.FchAutorizacion ?? c.FechaRegistro,
                    ValorTotal = c.ValorTotal ?? 0m,
                    Ingresada = c.Inventario == true
                })
                .ToListAsync();

            if (facturas.Count > 0)
            {
                var facIds = facturas.Select(f => f.CodFactura).ToList();
                var detsFac = await (
                    from d in context.ComprasDetalleFac.AsNoTracking()
                    join p in context.Productos.AsNoTracking().Where(x => x.Idempresa == userContext.IdEmpresa ||
                            (x.Idempresa == null && x.Idusuario == userContext.IdUsuarioTitular))
                        on d.CodProducto equals p.Codigo into prods
                    from p in prods.DefaultIfEmpty()
                    where facIds.Contains(d.CodFactura)
                    orderby d.CodLinea
                    select new
                    {
                        d.CodFactura,
                        d.CodProducto,
                        d.CodPrincipal,
                        d.DescripProducto,
                        Cantidad = d.CantProducto ?? 0m,
                        PrecioUnitario = d.PrecioProducto ?? 0m,
                        ValorTotal = d.ValorTotal ?? 0m,
                        NombreInventario = p == null ? null : p.Nombre,
                        CodigoPrincipalInv = p == null ? null : p.CodigoPrincipal,
                        UnidadMedida = p == null ? null : p.UnidadMedida
                    }).ToListAsync();

                var detsPorFac = detsFac.GroupBy(d => d.CodFactura).ToDictionary(g => g.Key, g => g.ToList());

                foreach (var f in facturas)
                {
                    var serie = f.Serie ?? string.Empty;
                    var numeroDoc = serie.Length == 6
                        ? $"{serie[..3]}-{serie[3..]}-{f.NumFactura}"
                        : $"{serie}-{f.NumFactura}".Trim('-');
                    var fecha = f.Fecha ?? DateTime.MinValue;

                    var lineas = detsPorFac.TryGetValue(f.CodFactura, out var list)
                        ? list.Select(d =>
                        {
                            var tieneInv = d.CodProducto > 0;
                            var nombreInv = tieneInv
                                ? (string.IsNullOrWhiteSpace(d.NombreInventario) ? $"Producto #{d.CodProducto}" : d.NombreInventario.Trim())
                                : (d.DescripProducto ?? "Sin homologar");
                            var codPrinc = tieneInv
                                ? (!string.IsNullOrWhiteSpace(d.CodigoPrincipalInv) ? d.CodigoPrincipalInv.Trim() : d.CodProducto.ToString())
                                : (d.CodPrincipal ?? string.Empty);
                            var unidad = string.IsNullOrWhiteSpace(d.UnidadMedida) ? "UNIDAD" : d.UnidadMedida.Trim().ToUpperInvariant();

                            if (tieneInv && d.Cantidad > 0)
                            {
                                registrosProducto.Add((d.CodProducto, codPrinc, nombreInv, unidad, d.Cantidad, d.PrecioUnitario, fecha, numeroDoc, $"FAC-{f.CodFactura}"));
                            }

                            return new HistorialCompraLineaDto
                            {
                                CodigoProducto = d.CodProducto,
                                CodigoPrincipal = codPrinc,
                                NombreProductoInventario = nombreInv,
                                UnidadMedida = unidad,
                                Cantidad = d.Cantidad,
                                PrecioUnitario = d.PrecioUnitario,
                                ValorTotal = d.ValorTotal > 0 ? d.ValorTotal : Math.Round(d.Cantidad * d.PrecioUnitario, 2, MidpointRounding.AwayFromZero)
                            };
                        }).ToList()
                        : [];

                    comprasDocs.Add(new HistorialCompraDocumentoDto
                    {
                        Clave = $"FAC-{f.CodFactura}",
                        Origen = "Factura",
                        NumeroDocumento = numeroDoc,
                        Fecha = f.Fecha,
                        ValorTotal = f.ValorTotal,
                        IngresadaInventario = f.Ingresada,
                        Detalles = lineas
                    });
                }
            }
        }

        // 2. Recepciones confirmadas de órdenes de compra
        var recepcionesQuery = from r in context.EContaxRecepcionesCompra.AsNoTracking()
                               join o in context.EContaxOrdenesCompra.AsNoTracking() on r.IdOrdenCompra equals o.IdOrdenCompra
                               where r.IdEmpresa == userContext.IdEmpresa
                                     && o.IdEmpresa == userContext.IdEmpresa
                                     && (userContext.EsJefeEmpresa || r.IdSucursal == userContext.IdSucursal)
                                     && (r.Estado == "RECIBIDA_PARCIAL" || r.Estado == "RECIBIDA_COMPLETA")
                                     && ((clienteIds.Count > 0 && clienteIds.Contains(o.IdProveedorCliente))
                                         || (!string.IsNullOrWhiteSpace(nombre) && o.NombreProveedor.ToLower() == nombre.ToLower()))
                               orderby r.FechaRecepcion descending, r.IdRecepcion descending
                               select new
                               {
                                   r.IdRecepcion,
                                   r.NumeroRecepcion,
                                   r.FechaRecepcion,
                                   r.NumeroFacturaProveedor,
                                   o.NumeroOrden,
                                   r.IdOrdenCompra
                               };

        var recepciones = await recepcionesQuery.ToListAsync();
        if (recepciones.Count > 0)
        {
            var recIds = recepciones.Select(r => r.IdRecepcion).ToList();
            var ocIds = recepciones.Select(r => r.IdOrdenCompra).Distinct().ToList();

            var costosOc = await context.EContaxOrdenesCompraDetalles.AsNoTracking()
                .Where(d => ocIds.Contains(d.IdOrdenCompra))
                .ToDictionaryAsync(d => d.IdDetalle, d => d.PrecioUnitario);

            var detsRec = await (
                from d in context.EContaxRecepcionesCompraDetalles.AsNoTracking()
                join p in context.Productos.AsNoTracking().Where(x => x.Idempresa == userContext.IdEmpresa ||
                        (x.Idempresa == null && x.Idusuario == userContext.IdUsuarioTitular))
                    on d.CodigoProducto equals p.Codigo into prods
                from p in prods.DefaultIfEmpty()
                where recIds.Contains(d.IdRecepcion) && d.CantidadRecibida > 0
                select new
                {
                    d.IdRecepcion,
                    d.IdDetalleOrdenCompra,
                    d.CodigoProducto,
                    d.CantidadRecibida,
                    d.CostoUnitario,
                    NombreInventario = p == null ? null : p.Nombre,
                    CodigoPrincipalInv = p == null ? null : p.CodigoPrincipal,
                    UnidadMedida = p == null ? null : p.UnidadMedida
                }).ToListAsync();

            var detsPorRec = detsRec.GroupBy(d => d.IdRecepcion).ToDictionary(g => g.Key, g => g.ToList());

            foreach (var r in recepciones)
            {
                var docLabel = string.IsNullOrWhiteSpace(r.NumeroFacturaProveedor)
                    ? $"{r.NumeroRecepcion} ({r.NumeroOrden})"
                    : $"{r.NumeroRecepcion} · Fac {r.NumeroFacturaProveedor}";

                var lineas = detsPorRec.TryGetValue(r.IdRecepcion, out var list)
                    ? list.Select(d =>
                    {
                        var costo = d.CostoUnitario ?? costosOc.GetValueOrDefault(d.IdDetalleOrdenCompra);
                        var nombreInv = string.IsNullOrWhiteSpace(d.NombreInventario) ? $"Producto #{d.CodigoProducto}" : d.NombreInventario.Trim();
                        var codPrinc = !string.IsNullOrWhiteSpace(d.CodigoPrincipalInv) ? d.CodigoPrincipalInv.Trim() : d.CodigoProducto.ToString();
                        var unidad = string.IsNullOrWhiteSpace(d.UnidadMedida) ? "UNIDAD" : d.UnidadMedida.Trim().ToUpperInvariant();
                        var totalLinea = Math.Round(d.CantidadRecibida * costo, 2, MidpointRounding.AwayFromZero);

                        if (d.CodigoProducto > 0)
                        {
                            registrosProducto.Add((d.CodigoProducto, codPrinc, nombreInv, unidad, d.CantidadRecibida, costo, r.FechaRecepcion, docLabel, $"REC-{r.IdRecepcion}"));
                        }

                        return new HistorialCompraLineaDto
                        {
                            CodigoProducto = d.CodigoProducto,
                            CodigoPrincipal = codPrinc,
                            NombreProductoInventario = nombreInv,
                            UnidadMedida = unidad,
                            Cantidad = d.CantidadRecibida,
                            PrecioUnitario = costo,
                            ValorTotal = totalLinea
                        };
                    }).ToList()
                    : [];

                comprasDocs.Add(new HistorialCompraDocumentoDto
                {
                    Clave = $"REC-{r.IdRecepcion}",
                    Origen = "Recepción OC",
                    NumeroDocumento = docLabel,
                    Fecha = r.FechaRecepcion,
                    ValorTotal = lineas.Sum(x => x.ValorTotal),
                    IngresadaInventario = true,
                    Detalles = lineas
                });
            }
        }

        resultado.Compras = comprasDocs
            .OrderByDescending(c => c.Fecha ?? DateTime.MinValue)
            .ThenByDescending(c => c.Clave)
            .ToList();

        resultado.Productos = registrosProducto
            .GroupBy(x => x.CodigoProducto)
            .Select(g =>
            {
                var ordenado = g.OrderByDescending(x => x.Fecha).ToList();
                var ultimo = ordenado[0];
                var totalCant = g.Sum(x => x.Cantidad);
                var promedioPonderado = totalCant > 0
                    ? Math.Round(g.Sum(x => x.Cantidad * x.PrecioUnitario) / totalCant, 4, MidpointRounding.AwayFromZero)
                    : Math.Round(g.Average(x => x.PrecioUnitario), 4, MidpointRounding.AwayFromZero);

                return new HistorialProductoProveedorDto
                {
                    CodigoProducto = g.Key,
                    CodigoPrincipal = ultimo.CodigoPrincipal,
                    NombreProducto = ultimo.NombreInventario,
                    UnidadMedida = ultimo.UnidadMedida,
                    UltimoPrecioCompra = ultimo.PrecioUnitario,
                    UltimaFechaCompra = ultimo.Fecha == DateTime.MinValue ? null : ultimo.Fecha,
                    UltimoDocumento = ultimo.Documento,
                    PrecioPromedio = promedioPonderado,
                    PrecioMinimo = g.Min(x => x.PrecioUnitario),
                    PrecioMaximo = g.Max(x => x.PrecioUnitario),
                    CantidadTotal = totalCant,
                    VecesComprado = g.Select(x => x.ClaveDocumento).Distinct().Count()
                };
            })
            .OrderByDescending(x => x.UltimaFechaCompra ?? DateTime.MinValue)
            .ThenBy(x => x.NombreProducto, StringComparer.OrdinalIgnoreCase)
            .ToList();

        resultado.TotalComprado = resultado.Compras.Sum(c => c.ValorTotal);
        resultado.UltimaFechaCompra = resultado.Compras.Select(c => c.Fecha).Where(f => f.HasValue).DefaultIfEmpty(null).Max();
        return resultado;
    }

    public sealed class HistorialComprasProveedorDto
    {
        public string NombreProveedor { get; set; } = "";
        public string RucProveedor { get; set; } = "";
        public decimal TotalComprado { get; set; }
        public DateTime? UltimaFechaCompra { get; set; }
        public List<HistorialCompraDocumentoDto> Compras { get; set; } = [];
        public List<HistorialProductoProveedorDto> Productos { get; set; } = [];
    }

    public sealed class HistorialCompraDocumentoDto
    {
        public string Clave { get; set; } = "";
        public string Origen { get; set; } = "";
        public string NumeroDocumento { get; set; } = "";
        public DateTime? Fecha { get; set; }
        public decimal ValorTotal { get; set; }
        public bool IngresadaInventario { get; set; }
        public List<HistorialCompraLineaDto> Detalles { get; set; } = [];
    }

    public sealed class HistorialCompraLineaDto
    {
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = "";
        public string NombreProductoInventario { get; set; } = "";
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal ValorTotal { get; set; }
    }

    public sealed class HistorialProductoProveedorDto
    {
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = "";
        public string NombreProducto { get; set; } = "";
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal UltimoPrecioCompra { get; set; }
        public DateTime? UltimaFechaCompra { get; set; }
        public string UltimoDocumento { get; set; } = "";
        public decimal PrecioPromedio { get; set; }
        public decimal PrecioMinimo { get; set; }
        public decimal PrecioMaximo { get; set; }
        public decimal CantidadTotal { get; set; }
        public int VecesComprado { get; set; }
    }
}
