using Microsoft.EntityFrameworkCore;
using MiniExcelLibs;
using Simetric.Data;
using Simetric.Data.EContax;
using Simetric.Models.EContax;
using System.Text.RegularExpressions;

namespace Simetric.Services.EContax;

public sealed class EContaxContabilidadService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly EContaxErpSchemaService _schemaService;
    private readonly EContaxReglaAsientoService? _reglaService;
    private readonly EContaxConfigContribuyenteService? _configContribuyente;

    private static readonly (string Clave, string Descripcion, string CodigoDefault)[] ConfigDefaults =
    [
        ("CAJA_GENERAL", "Caja General", "1.1.1.1.1"),
        ("BANCOS_DEFAULT", "Bancos Principal", "1.1.1.3.1"),
        ("CLIENTES_CXC", "Cuentas por Cobrar Clientes", "1.1.2.5.1"),
        ("PROVEEDORES_CXP", "Cuentas por Pagar Proveedores", "2.1.3.1.1"),
        ("ANTICIPO_CLIENTES", "Anticipos de Clientes", "2.1.1.0"),
        ("ANTICIPO_PROVEEDORES", "Anticipo a Proveedores", "1.1.4.3"),
        ("INVENTARIO_MERCADERIA", "Inventario de Mercaderías", "1.1.3.6"),
        ("IVA_COMPRAS", "IVA sobre Compras", "1.1.5.1.1"),
        ("IVA_VENTAS", "IVA sobre Ventas", "2.1.7.4.1"),
        ("RET_RENTA_PAGAR", "Retenciones en la Fuente por Pagar", "2.1.7.2"),
        ("RET_IVA_PAGAR", "Retenciones de IVA por Pagar", "2.1.7.3"),
        ("RET_RENTA_COBRAR", "Retenciones en la Fuente por Cobrar", "1.1.5.3"),
        ("RET_IVA_COBRAR", "Retenciones de IVA por Cobrar", "1.1.5.2"),
        ("VENTAS_BIENES", "Venta de Bienes", "4.1.1"),
        ("VENTAS_SERVICIOS", "Venta / Prestación de Servicios", "4.1.2.1"),
        ("MERMAS_INVENTARIO", "Mermas y Bajas de Inventario", "5.2.1.2.73"),
        ("DEVOLUCIONES_VENTAS", "Devoluciones sobre Ventas", "4.1.12"),
        ("DESCUENTOS_VENTAS", "Descuentos sobre Ventas", "4.1.4"),
        ("COSTO_VENTAS", "Costo de Ventas", "5.1"),
        ("GASTOS_COMPRAS_DEFAULT", "Compras / Otros Gastos Operacionales", "5.2.1.2.73"),
        ("GASTOS_BANCARIOS", "Comisiones y Gastos Bancarios", "5.2.1.3.2"),
        ("SUELDOS_GASTO", "Gasto Sueldos y Salarios", "5.2.1.2.1"),
        ("APORTE_PATRONAL_GASTO", "Gasto Aporte Patronal IESS", "5.2.1.2.5"),
        ("DECIMO_TERCERO_GASTO", "Gasto Décimo Tercer Sueldo", "5.2.1.2.8"),
        ("DECIMO_CUARTO_GASTO", "Gasto Décimo Cuarto Sueldo", "5.2.1.2.9"),
        ("FONDO_RESERVA_GASTO", "Gasto Fondos de Reserva", "5.2.1.2.7"),
        ("SUELDOS_PAGAR", "Sueldos por Pagar", "2.1.7.7.1"),
        ("IESS_PAGAR", "Retenciones y Aportes IESS por Pagar", "2.1.7.1"),
        ("DECIMO_TERCERO_PAGAR", "Décimo Tercer Sueldo por Pagar", "2.1.7.6.1"),
        ("DECIMO_CUARTO_PAGAR", "Décimo Cuarto Sueldo por Pagar", "2.1.7.6.2"),
        ("FONDO_RESERVA_PAGAR", "Fondos de Reserva por Pagar", "2.1.7.6.6"),
        ("ANTICIPO_EMPLEADOS", "Anticipo de Empleados", "1.1.2.5.4.1")
    ];

    public EContaxContabilidadService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService,
        EContaxErpSchemaService schemaService,
        EContaxReglaAsientoService? reglaService = null,
        EContaxConfigContribuyenteService? configContribuyente = null)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _schemaService = schemaService;
        _reglaService = reglaService;
        _configContribuyente = configContribuyente;
    }

    public async Task<EContaxUserContext> EnsureInicializadoAsync(int userId)
    {
        await _schemaService.EnsureSchemaAsync();
        await using var db = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(db, userId);
        await EnsurePlanCuentasEmpresaAsync(db, actor.IdEmpresa);
        return actor;
    }

    public async Task EnsurePlanCuentasEmpresaAsync(AppDbContext db, int idEmpresa)
    {
        var tieneCuentas = await db.EContaxCuentasContables.AnyAsync(x => x.IdEmpresa == idEmpresa);
        if (!tieneCuentas)
        {
            var seed = EContaxPlanCuentasSeed.ObtenerCuentas();
            var now = DateTime.UtcNow;
            var entities = seed.Select(s => new EContaxCuentaContable
            {
                IdEmpresa = idEmpresa,
                Codigo = s.Codigo,
                Nombre = s.Nombre,
                CodigoPadre = s.CodigoPadre,
                Nivel = s.Nivel,
                TipoCuenta = s.TipoCuenta,
                Naturaleza = s.Naturaleza,
                EsMovimiento = s.EsMovimiento,
                AceptaAuxiliar = s.EsMovimiento,
                ClasificacionFlujo = s.ClasificacionFlujo,
                Activa = true,
                FechaCreacion = now
            }).ToList();

            db.EContaxCuentasContables.AddRange(entities);
            await db.SaveChangesAsync();
        }

        var existentes = await db.EContaxConfigCuentasContables
            .Where(x => x.IdEmpresa == idEmpresa)
            .Select(x => x.Clave)
            .ToListAsync();
        var set = existentes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = false;
        foreach (var (clave, desc, cod) in ConfigDefaults)
        {
            if (!set.Contains(clave))
            {
                db.EContaxConfigCuentasContables.Add(new EContaxConfigCuentaContable
                {
                    IdEmpresa = idEmpresa,
                    Clave = clave,
                    Descripcion = desc,
                    CodigoCuenta = cod,
                    FechaActualizacion = DateTime.UtcNow
                });
                added = true;
            }
        }
        if (added)
            await db.SaveChangesAsync();
    }

    // ==================== PLAN DE CUENTAS ====================

    public async Task<List<EContaxCuentaContable>> ListarPlanCuentasAsync(int userId, string? filtro = null, bool soloMovimiento = false, bool soloActivas = false)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var q = db.EContaxCuentasContables.AsNoTracking().Where(x => x.IdEmpresa == actor.IdEmpresa);

        if (soloMovimiento)
            q = q.Where(x => x.EsMovimiento);
        if (soloActivas)
            q = q.Where(x => x.Activa);
        if (!string.IsNullOrWhiteSpace(filtro))
        {
            var f = filtro.Trim();
            q = q.Where(x => x.Codigo.Contains(f) || x.Nombre.Contains(f));
        }

        return await q.OrderBy(x => x.Codigo).ToListAsync();
    }

    public async Task<EContaxCuentaContable> GuardarCuentaAsync(int userId, EContaxCuentaContable model)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var codigo = model.Codigo.Trim();
        var nombre = model.Nombre.Trim();
        if (string.IsNullOrWhiteSpace(codigo) || string.IsNullOrWhiteSpace(nombre))
            throw new InvalidOperationException("El código y el nombre de la cuenta son obligatorios.");

        var partes = codigo.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var nivel = partes.Length;
        var padre = nivel > 1 ? string.Join('.', partes[..^1]) : null;
        var top = partes[0];
        var tipo = string.IsNullOrWhiteSpace(model.TipoCuenta)
            ? top switch { "1" => "ACTIVO", "2" => "PASIVO", "3" => "PATRIMONIO", "4" => "INGRESO", _ => "GASTO" }
            : model.TipoCuenta.Trim().ToUpperInvariant();
        var nat = string.IsNullOrWhiteSpace(model.Naturaleza)
            ? (top is "1" or "5" ? "DEUDORA" : "ACREEDORA")
            : model.Naturaleza.Trim().ToUpperInvariant();

        if (model.IdCuenta == 0)
        {
            if (await db.EContaxCuentasContables.AnyAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Codigo == codigo))
                throw new InvalidOperationException($"Ya existe una cuenta con el código {codigo}.");

            var entity = new EContaxCuentaContable
            {
                IdEmpresa = actor.IdEmpresa,
                Codigo = codigo,
                Nombre = nombre,
                CodigoPadre = string.IsNullOrWhiteSpace(model.CodigoPadre) ? padre : model.CodigoPadre.Trim(),
                Nivel = nivel,
                TipoCuenta = tipo,
                Naturaleza = nat,
                EsMovimiento = model.EsMovimiento,
                AceptaAuxiliar = model.AceptaAuxiliar,
                ClasificacionFlujo = string.IsNullOrWhiteSpace(model.ClasificacionFlujo) ? "OPERACION" : model.ClasificacionFlujo.Trim().ToUpperInvariant(),
                Activa = model.Activa,
                FechaCreacion = DateTime.UtcNow
            };
            db.EContaxCuentasContables.Add(entity);

            if (!string.IsNullOrWhiteSpace(entity.CodigoPadre))
            {
                var ctaPadre = await db.EContaxCuentasContables.FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Codigo == entity.CodigoPadre);
                if (ctaPadre is not null && ctaPadre.EsMovimiento)
                {
                    ctaPadre.EsMovimiento = false;
                    ctaPadre.FechaActualizacion = DateTime.UtcNow;
                }
            }

            await db.SaveChangesAsync();
            return entity;
        }
        else
        {
            var entity = await db.EContaxCuentasContables.FirstOrDefaultAsync(x => x.IdCuenta == model.IdCuenta && x.IdEmpresa == actor.IdEmpresa)
                ?? throw new InvalidOperationException("Cuenta contable no encontrada.");

            entity.Nombre = nombre;
            entity.TipoCuenta = tipo;
            entity.Naturaleza = nat;
            entity.EsMovimiento = model.EsMovimiento;
            entity.AceptaAuxiliar = model.AceptaAuxiliar;
            entity.ClasificacionFlujo = string.IsNullOrWhiteSpace(model.ClasificacionFlujo) ? entity.ClasificacionFlujo : model.ClasificacionFlujo.Trim().ToUpperInvariant();
            entity.Activa = model.Activa;
            entity.FechaActualizacion = DateTime.UtcNow;

            await db.SaveChangesAsync();
            return entity;
        }
    }

    public async Task<(int Insertadas, int Actualizadas)> ImportarPlanCuentasExcelAsync(int userId, Stream excelStream)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var rows = MiniExcel.Query(excelStream, useHeaderRow: false).ToList();
        var pat = new Regex(@"^\s*(\d+(?:\.\d+)*)\s+(.+?)\s*$", RegexOptions.Compiled);
        var parsed = new List<(string Codigo, string Nombre)>();

        foreach (IDictionary<string, object> row in rows)
        {
            var firstVal = row.Values.FirstOrDefault(v => v != null && !string.IsNullOrWhiteSpace(v.ToString()))?.ToString();
            if (string.IsNullOrWhiteSpace(firstVal))
                continue;
            var m = pat.Match(firstVal);
            if (m.Success)
            {
                parsed.Add((m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim()));
            }
        }

        if (parsed.Count == 0)
            throw new InvalidOperationException("No se encontraron cuentas válidas en el archivo Excel (formato esperado: '1.1.1  Nombre de cuenta').");

        var codeSet = parsed.Select(x => x.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existentes = await db.EContaxCuentasContables
            .Where(x => x.IdEmpresa == actor.IdEmpresa)
            .ToDictionaryAsync(x => x.Codigo, StringComparer.OrdinalIgnoreCase);

        int ins = 0, upd = 0;
        foreach (var (codigo, nombre) in parsed.DistinctBy(x => x.Codigo))
        {
            var parts = codigo.Split('.');
            var nivel = parts.Length;
            var padre = nivel > 1 ? string.Join('.', parts[..^1]) : null;
            if (padre != null && !codeSet.Contains(padre) && !existentes.ContainsKey(padre))
                padre = null;
            var hasChild = codeSet.Any(c => c.StartsWith(codigo + ".", StringComparison.OrdinalIgnoreCase));
            var top = parts[0];
            var tipo = top switch { "1" => "ACTIVO", "2" => "PASIVO", "3" => "PATRIMONIO", "4" => "INGRESO", _ => "GASTO" };
            var nat = top is "1" or "5" ? "DEUDORA" : "ACREEDORA";
            var flujo = codigo.StartsWith("1.1.1") ? "EFECTIVO"
                : (codigo.StartsWith("1.2") || codigo.StartsWith("1.3")) ? "INVERSION"
                : (codigo.StartsWith("2.2") || codigo.StartsWith("3.")) ? "FINANCIAMIENTO"
                : "OPERACION";

            if (existentes.TryGetValue(codigo, out var ex))
            {
                ex.Nombre = nombre;
                ex.EsMovimiento = !hasChild;
                ex.FechaActualizacion = DateTime.UtcNow;
                upd++;
            }
            else
            {
                db.EContaxCuentasContables.Add(new EContaxCuentaContable
                {
                    IdEmpresa = actor.IdEmpresa,
                    Codigo = codigo,
                    Nombre = nombre,
                    CodigoPadre = padre,
                    Nivel = nivel,
                    TipoCuenta = tipo,
                    Naturaleza = nat,
                    EsMovimiento = !hasChild,
                    AceptaAuxiliar = !hasChild,
                    ClasificacionFlujo = flujo,
                    Activa = true,
                    FechaCreacion = DateTime.UtcNow
                });
                ins++;
            }
        }

        await db.SaveChangesAsync();
        return (ins, upd);
    }

    public async Task<List<EContaxConfigCuentaContable>> ListarConfigCuentasAsync(int userId)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.EContaxConfigCuentasContables.AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa)
            .OrderBy(x => x.Descripcion)
            .ToListAsync();
    }

    public async Task GuardarConfigCuentaAsync(int userId, string clave, string codigoCuenta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var cta = await db.EContaxCuentasContables.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Codigo == codigoCuenta.Trim())
            ?? throw new InvalidOperationException($"La cuenta contable '{codigoCuenta}' no existe en el plan de cuentas.");

        var cfg = await db.EContaxConfigCuentasContables
            .FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Clave == clave);
        if (cfg is null)
            throw new InvalidOperationException("Clave de configuración no encontrada.");

        cfg.CodigoCuenta = cta.Codigo;
        cfg.FechaActualizacion = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    // ==================== ASIENTOS CONTABLES (CRUD + REVERSO) ====================

    public async Task<List<EContaxAsientoContable>> ListarAsientosAsync(
        int userId,
        DateTime? desde = null,
        DateTime? hasta = null,
        string? moduloOrigen = null,
        string? estado = null,
        string? busqueda = null)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var q = db.EContaxAsientosContables.AsNoTracking()
            .Include(x => x.Detalles.OrderBy(d => d.Linea))
            .Where(x => x.IdEmpresa == actor.IdEmpresa);

        if (desde.HasValue) q = q.Where(x => x.Fecha >= desde.Value.Date);
        if (hasta.HasValue) q = q.Where(x => x.Fecha < hasta.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(moduloOrigen)) q = q.Where(x => x.ModuloOrigen == moduloOrigen.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(estado)) q = q.Where(x => x.Estado == estado.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(busqueda))
        {
            var f = busqueda.Trim();
            q = q.Where(x => x.NumeroAsiento.Contains(f) || x.Glosa.Contains(f) || (x.ReferenciaDocumento != null && x.ReferenciaDocumento.Contains(f)));
        }

        return await q.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.IdAsiento).ToListAsync();
    }

    public async Task<EContaxAsientoContable?> ObtenerAsientoPorIdAsync(int userId, int idAsiento)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.EContaxAsientosContables.AsNoTracking()
            .Include(x => x.Detalles.OrderBy(d => d.Linea))
            .FirstOrDefaultAsync(x => x.IdAsiento == idAsiento && x.IdEmpresa == actor.IdEmpresa);
    }

    public async Task<EContaxAsientoContable> CrearAsientoAsync(int userId, EContaxAsientoContable dto)
    {
        if (EContaxActivosFijosService.EsOrigenGestionado(dto.ModuloOrigen?.Trim()))
            throw new InvalidOperationException("Crea este asiento desde su módulo de origen.");

        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await CrearAsientoInternoAsync(db, actor, dto);
    }

    public async Task<EContaxAsientoContable> ActualizarAsientoAsync(int userId, EContaxAsientoContable dto)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var asiento = await db.EContaxAsientosContables
            .Include(x => x.Detalles)
            .FirstOrDefaultAsync(x => x.IdAsiento == dto.IdAsiento && x.IdEmpresa == actor.IdEmpresa)
            ?? throw new InvalidOperationException("Asiento contable no encontrado.");

        if (EContaxActivosFijosService.EsOrigenGestionado(asiento.ModuloOrigen))
            throw new InvalidOperationException("Gestiona este asiento desde su módulo de origen.");

        if (asiento.Estado is "REVERSADO" or "ANULADO")
            throw new InvalidOperationException("No se puede modificar un asiento reversado o anulado.");

        ValidarYResolverDetalles(db, actor.IdEmpresa, dto.Detalles, out var totalDebe, out var totalHaber);

        asiento.Fecha = dto.Fecha.Date;
        asiento.TipoAsiento = string.IsNullOrWhiteSpace(dto.TipoAsiento) ? "DIARIO" : dto.TipoAsiento.Trim().ToUpperInvariant();
        asiento.Glosa = dto.Glosa.Trim();
        asiento.ReferenciaDocumento = dto.ReferenciaDocumento?.Trim();
        asiento.TotalDebe = totalDebe;
        asiento.TotalHaber = totalHaber;
        asiento.Estado = string.IsNullOrWhiteSpace(dto.Estado) ? asiento.Estado : dto.Estado.Trim().ToUpperInvariant();
        asiento.ActualizadoPor = actor.IdUsuario;
        asiento.FechaActualizacion = DateTime.UtcNow;

        db.EContaxAsientosDetalles.RemoveRange(asiento.Detalles);
        var linea = 1;
        foreach (var d in dto.Detalles.Where(x => x.Debe > 0 || x.Haber > 0))
        {
            asiento.Detalles.Add(new EContaxAsientoDetalle
            {
                IdCuenta = d.IdCuenta,
                CodigoCuenta = d.CodigoCuenta,
                NombreCuenta = d.NombreCuenta,
                Linea = linea++,
                Detalle = d.Detalle,
                Debe = Math.Round(d.Debe, 2),
                Haber = Math.Round(d.Haber, 2),
                TipoTercero = d.TipoTercero,
                IdTercero = d.IdTercero,
                IdentificacionTercero = d.IdentificacionTercero,
                NombreTercero = d.NombreTercero,
                CentroCosto = d.CentroCosto
            });
        }

        await db.SaveChangesAsync();
        return asiento;
    }

    public async Task<EContaxAsientoContable> ReversarAsientoAsync(int userId, int idAsiento, string? motivo = null, DateTime? fechaReverso = null)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var contextoEstrategia = await _dbFactory.CreateDbContextAsync();
        var estrategia = contextoEstrategia.Database.CreateExecutionStrategy();
        return await estrategia.ExecuteAsync(async () =>
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await using var transaccion = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var original = await db.EContaxAsientosContables
                .Include(x => x.Detalles)
                .FirstOrDefaultAsync(x => x.IdAsiento == idAsiento && x.IdEmpresa == actor.IdEmpresa)
                ?? throw new InvalidOperationException("Asiento contable no encontrado.");

            if (EContaxActivosFijosService.EsOrigenGestionado(original.ModuloOrigen))
                throw new InvalidOperationException("Revierte este asiento desde su módulo de origen.");

            if (original.Estado == "REVERSADO")
                throw new InvalidOperationException("Este asiento ya fue reversado.");
            if (original.Estado == "ANULADO")
                throw new InvalidOperationException("No se puede reversar un asiento anulado.");

            var reverso = new EContaxAsientoContable
            {
                Fecha = (fechaReverso ?? DateTime.Today).Date,
                TipoAsiento = "REVERSO",
                IdSucursal = original.IdSucursal,
                ModuloOrigen = original.ModuloOrigen,
                IdDocumentoOrigen = original.IdDocumentoOrigen,
                ReferenciaDocumento = $"REV-{original.NumeroAsiento}",
                Glosa = string.IsNullOrWhiteSpace(motivo)
                    ? $"Reverso del asiento {original.NumeroAsiento}: {original.Glosa}"
                    : $"Reverso {original.NumeroAsiento} ({motivo.Trim()})",
                Estado = "CONTABILIZADO",
                Detalles = original.Detalles.OrderBy(d => d.Linea).Select(d => new EContaxAsientoDetalle
                {
                    IdCuenta = d.IdCuenta,
                    CodigoCuenta = d.CodigoCuenta,
                    NombreCuenta = d.NombreCuenta,
                    Detalle = $"Reverso: {d.Detalle}",
                    Debe = d.Haber,
                    Haber = d.Debe,
                    TipoTercero = d.TipoTercero,
                    IdTercero = d.IdTercero,
                    IdentificacionTercero = d.IdentificacionTercero,
                    NombreTercero = d.NombreTercero,
                    CentroCosto = d.CentroCosto
                }).ToList()
            };

            var creado = await CrearAsientoInternoAsync(db, actor, reverso);
            original.Estado = "REVERSADO";
            original.IdAsientoReverso = creado.IdAsiento;
            original.ActualizadoPor = actor.IdUsuario;
            original.FechaActualizacion = DateTime.UtcNow;
            await db.SaveChangesAsync();

            await transaccion.CommitAsync();
            return creado;
        });
    }

    internal async Task<EContaxAsientoContable> CrearAsientoInternoAsync(AppDbContext db, EContaxUserContext actor, EContaxAsientoContable dto)
    {
        await EnsurePlanCuentasEmpresaAsync(db, actor.IdEmpresa);

        var moduloNormalizado = string.IsNullOrWhiteSpace(dto.ModuloOrigen)
            ? "MANUAL"
            : dto.ModuloOrigen.Trim().ToUpperInvariant();

        if (dto.IdDocumentoOrigen is > 0 &&
            !string.Equals(moduloNormalizado, "MANUAL", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(moduloNormalizado, "REVERSO", StringComparison.OrdinalIgnoreCase))
        {
            var existente = await db.EContaxAsientosContables
                .Include(x => x.Detalles)
                .FirstOrDefaultAsync(x =>
                    x.IdEmpresa == actor.IdEmpresa &&
                    x.ModuloOrigen == moduloNormalizado &&
                    x.IdDocumentoOrigen == dto.IdDocumentoOrigen &&
                    x.Estado != "REVERSADO");

            if (existente is not null)
                return existente;
        }

        ValidarYResolverDetalles(db, actor.IdEmpresa, dto.Detalles, out var totalDebe, out var totalHaber);

        var prefijo = $"ASI-{dto.Fecha:yyyyMM}-";
        var ultimo = await db.EContaxAsientosContables.AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa && x.NumeroAsiento.StartsWith(prefijo))
            .OrderByDescending(x => x.NumeroAsiento)
            .Select(x => x.NumeroAsiento)
            .FirstOrDefaultAsync();

        var sec = 1;
        if (!string.IsNullOrWhiteSpace(ultimo) && int.TryParse(ultimo[prefijo.Length..], out var parsedSec))
            sec = parsedSec + 1;

        var entity = new EContaxAsientoContable
        {
            IdEmpresa = actor.IdEmpresa,
            IdSucursal = dto.IdSucursal ?? actor.IdSucursal,
            NumeroAsiento = $"{prefijo}{sec:D5}",
            Fecha = dto.Fecha == default ? DateTime.Today : dto.Fecha.Date,
            TipoAsiento = string.IsNullOrWhiteSpace(dto.TipoAsiento) ? "DIARIO" : dto.TipoAsiento.Trim().ToUpperInvariant(),
            ModuloOrigen = string.IsNullOrWhiteSpace(dto.ModuloOrigen) ? "MANUAL" : dto.ModuloOrigen.Trim().ToUpperInvariant(),
            IdDocumentoOrigen = dto.IdDocumentoOrigen,
            ReferenciaDocumento = dto.ReferenciaDocumento?.Trim(),
            Glosa = string.IsNullOrWhiteSpace(dto.Glosa) ? "Asiento contable" : dto.Glosa.Trim(),
            TotalDebe = totalDebe,
            TotalHaber = totalHaber,
            Estado = string.IsNullOrWhiteSpace(dto.Estado) ? "CONTABILIZADO" : dto.Estado.Trim().ToUpperInvariant(),
            CreadoPor = actor.IdUsuario,
            FechaCreacion = DateTime.UtcNow
        };

        var linea = 1;
        foreach (var d in dto.Detalles.Where(x => x.Debe > 0 || x.Haber > 0))
        {
            entity.Detalles.Add(new EContaxAsientoDetalle
            {
                IdCuenta = d.IdCuenta,
                CodigoCuenta = d.CodigoCuenta,
                NombreCuenta = d.NombreCuenta,
                Linea = linea++,
                Detalle = d.Detalle,
                Debe = Math.Round(d.Debe, 2),
                Haber = Math.Round(d.Haber, 2),
                TipoTercero = d.TipoTercero,
                IdTercero = d.IdTercero,
                IdentificacionTercero = d.IdentificacionTercero,
                NombreTercero = d.NombreTercero,
                CentroCosto = d.CentroCosto
            });
        }

        db.EContaxAsientosContables.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    private static void ValidarYResolverDetalles(
        AppDbContext db,
        int idEmpresa,
        List<EContaxAsientoDetalle> detalles,
        out decimal totalDebe,
        out decimal totalHaber)
    {
        var activos = detalles.Where(x => x.Debe > 0 || x.Haber > 0).ToList();
        if (activos.Count < 2)
            throw new InvalidOperationException("El asiento contable debe tener al menos dos líneas con valores.");

        var codigos = activos.Select(x => x.CodigoCuenta).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        var ids = activos.Where(x => x.IdCuenta > 0).Select(x => x.IdCuenta).Distinct().ToList();

        var cuentas = db.EContaxCuentasContables.AsNoTracking()
            .Where(x => x.IdEmpresa == idEmpresa && (ids.Contains(x.IdCuenta) || codigos.Contains(x.Codigo)))
            .ToList();

        foreach (var d in activos)
        {
            if (d.Debe < 0 || d.Haber < 0 || (d.Debe > 0 && d.Haber > 0))
                throw new InvalidOperationException("Cada línea debe tener valor únicamente en Debe o en Haber, y no valores negativos.");

            var cta = (d.IdCuenta > 0
                ? cuentas.FirstOrDefault(x => x.IdCuenta == d.IdCuenta)
                : cuentas.FirstOrDefault(x => string.Equals(x.Codigo, d.CodigoCuenta?.Trim(), StringComparison.OrdinalIgnoreCase)))
                ?? throw new InvalidOperationException($"Cuenta contable no válida: {d.CodigoCuenta} ({d.IdCuenta}).");

            d.IdCuenta = cta.IdCuenta;
            d.CodigoCuenta = cta.Codigo;
            d.NombreCuenta = cta.Nombre;
        }

        totalDebe = Math.Round(activos.Sum(x => x.Debe), 2);
        totalHaber = Math.Round(activos.Sum(x => x.Haber), 2);
        if (totalDebe <= 0 || totalDebe != totalHaber)
            throw new InvalidOperationException($"El asiento no cuadra: Debe = {totalDebe:N2}, Haber = {totalHaber:N2}.");
    }

    private async Task<EContaxCuentaContable> ResolverCuentaConfigAsync(AppDbContext db, int idEmpresa, string clave, string fallbackCodigo)
    {
        var cod = await db.EContaxConfigCuentasContables.AsNoTracking()
            .Where(x => x.IdEmpresa == idEmpresa && x.Clave == clave)
            .Select(x => x.CodigoCuenta)
            .FirstOrDefaultAsync() ?? fallbackCodigo;

        var cta = await db.EContaxCuentasContables.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdEmpresa == idEmpresa && x.Codigo == cod)
            ?? await db.EContaxCuentasContables.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdEmpresa == idEmpresa && x.Codigo == fallbackCodigo)
            ?? await db.EContaxCuentasContables.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdEmpresa == idEmpresa && x.EsMovimiento)
            ?? throw new InvalidOperationException($"No se encontró la cuenta contable configurada para '{clave}'.");

        return cta;
    }

    private async Task<EContaxCuentaContable> ResolverCuentaReglaAsync(
        AppDbContext db,
        int idEmpresa,
        string? codigoRegla,
        string claveConfig,
        string fallbackCodigo)
    {
        if (!string.IsNullOrWhiteSpace(codigoRegla))
        {
            var codTrim = codigoRegla.Trim();
            var exacta = await db.EContaxCuentasContables.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdEmpresa == idEmpresa && x.Codigo == codTrim);
            if (exacta is not null)
                return exacta;
        }
        return await ResolverCuentaConfigAsync(db, idEmpresa, claveConfig, fallbackCodigo);
    }

    private async Task<EContaxReglaAsiento?> ObtenerReglaAsync(int idEmpresa, string codigoEvento)
    {
        if (_reglaService is null) return null;
        try { return await _reglaService.ObtenerReglaEmpresaAsync(idEmpresa, codigoEvento); }
        catch { return null; }
    }

    // ==================== GENERADORES AUTOMÁTICOS DE ASIENTOS ====================

    private async Task<bool> DebeGenerarAsientosAsync(int idEmpresa, bool forzarGeneracion)
    {
        if (forzarGeneracion || _configContribuyente is null) return true;
        try
        {
            var cfg = await _configContribuyente.ObtenerPorEmpresaAsync(idEmpresa);
            return cfg.ModuloContableActivo;
        }
        catch
        {
            return true;
        }
    }

    private async Task<EContaxCuentaContable> ResolverCuentaEntidadOConfigAsync(
        AppDbContext db,
        int idEmpresa,
        string tipoEntidad,
        string? claveEntidad,
        string? codigoRegla,
        string claveConfig,
        string fallbackCodigo)
    {
        if (!string.IsNullOrWhiteSpace(claveEntidad) && _configContribuyente is not null)
        {
            try
            {
                var codigoRaiz = await _configContribuyente.ObtenerCuentaPorEmpresaAsync(idEmpresa, tipoEntidad, claveEntidad.Trim());
                if (!string.IsNullOrWhiteSpace(codigoRaiz))
                {
                    var ctaRaiz = await db.EContaxCuentasContables.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.IdEmpresa == idEmpresa && x.Codigo == codigoRaiz && x.Activa);
                    if (ctaRaiz is not null) return ctaRaiz;
                }
            }
            catch { }
        }
        return await ResolverCuentaReglaAsync(db, idEmpresa, codigoRegla, claveConfig, fallbackCodigo);
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoFacturaVentaAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal subtotal,
        decimal descuento,
        decimal iva,
        decimal total,
        bool esContado,
        string? identificacionCliente = null,
        string? nombreCliente = null,
        bool forzarGeneracion = false)
    {
        if (total <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;

        var regla = await ObtenerReglaAsync(actor.IdEmpresa, esContado ? "FACTURA_VENTA_CONTADO" : "FACTURA_VENTA_CREDITO");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaActivo = esContado
            ? await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, "CAJA_GENERAL", "1.1.1.1.1")
            : await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "CLIENTE", identificacionCliente, regla?.CuentaDebitoCodigo, "CLIENTES_CXC", "1.1.2.5.1");
        var ctaVentasBienes = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "VENTAS_BIENES", "4.1.1");
        var ctaVentasServicios = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoServiciosCodigo, "VENTAS_SERVICIOS", "4.1.2.6");
        var ctaIva = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "IVA_VENTAS", "2.1.7.4.1");

        var detalles = new List<EContaxAsientoDetalle>
        {
            new() { IdCuenta = ctaActivo.IdCuenta, CodigoCuenta = ctaActivo.Codigo, NombreCuenta = ctaActivo.Nombre, Detalle = $"Venta {referencia}", Debe = Math.Round(total, 2), TipoTercero = "CLIENTE", IdentificacionTercero = identificacionCliente, NombreTercero = nombreCliente },
        };

        var baseVenta = Math.Round(total - iva, 2);
        if (baseVenta > 0)
        {
            var montosPorCuenta = new Dictionary<int, (EContaxCuentaContable Cuenta, decimal Monto)>();
            if (idDocumento.HasValue && idDocumento.Value > 0)
            {
                var lineasDoc = await (from d in db.Detallefacturas.AsNoTracking()
                                       join p in db.Productos.AsNoTracking() on d.Codproducto equals p.Codigo into pj
                                       from prod in pj.DefaultIfEmpty()
                                       where d.Codfactura == idDocumento.Value
                                       select new
                                       {
                                           d.Codproducto,
                                           Neto = d.Valortproducto,
                                           Tipo = prod != null ? prod.Tipocompravena : null
                                       }).ToListAsync();

                var sumaLineas = lineasDoc.Sum(x => x.Neto);
                if (lineasDoc.Count > 0 && sumaLineas > 0)
                {
                    foreach (var l in lineasDoc)
                    {
                        var esServicio = string.Equals(l.Tipo?.Trim(), "SERVICIO", StringComparison.OrdinalIgnoreCase);
                        var fallbackCta = esServicio ? ctaVentasServicios : ctaVentasBienes;
                        var ctaLinea = await ResolverCuentaEntidadOConfigAsync(
                            db, actor.IdEmpresa, "PRODUCTO", l.Codproducto.ToString(),
                            fallbackCta.Codigo,
                            esServicio ? "VENTAS_SERVICIOS" : "VENTAS_BIENES",
                            esServicio ? "4.1.2.1" : "4.1.1");

                        var proporcion = Math.Round(baseVenta * (l.Neto / sumaLineas), 2);
                        if (montosPorCuenta.TryGetValue(ctaLinea.IdCuenta, out var existente))
                            montosPorCuenta[ctaLinea.IdCuenta] = (existente.Cuenta, existente.Monto + proporcion);
                        else
                            montosPorCuenta[ctaLinea.IdCuenta] = (ctaLinea, proporcion);
                    }
                    // Ajustar diferencia de redondeo en la primera cuenta
                    var diff = baseVenta - montosPorCuenta.Values.Sum(x => x.Monto);
                    if (diff != 0 && montosPorCuenta.Count > 0)
                    {
                        var firstKey = montosPorCuenta.Keys.First();
                        var cur = montosPorCuenta[firstKey];
                        montosPorCuenta[firstKey] = (cur.Cuenta, cur.Monto + diff);
                    }
                }
            }

            if (montosPorCuenta.Count > 0)
            {
                foreach (var item in montosPorCuenta.Values.Where(x => x.Monto > 0))
                {
                    detalles.Add(new() { IdCuenta = item.Cuenta.IdCuenta, CodigoCuenta = item.Cuenta.Codigo, NombreCuenta = item.Cuenta.Nombre, Detalle = $"Ingreso venta {referencia}", Haber = item.Monto });
                }
            }
            else
            {
                detalles.Add(new() { IdCuenta = ctaVentasBienes.IdCuenta, CodigoCuenta = ctaVentasBienes.Codigo, NombreCuenta = ctaVentasBienes.Nombre, Detalle = $"Ingreso venta {referencia}", Haber = baseVenta });
            }
        }
        if (iva > 0)
            detalles.Add(new() { IdCuenta = ctaIva.IdCuenta, CodigoCuenta = ctaIva.Codigo, NombreCuenta = ctaIva.Nombre, Detalle = $"IVA ventas {referencia}", Haber = Math.Round(iva, 2) });

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreCliente ?? "Consumidor Final")
            : $"Factura de venta {referencia} - {nombreCliente ?? "Consumidor Final"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? (esContado ? "INGRESO" : "DIARIO"),
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "FACTURACION",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoNotaCreditoAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal subtotal,
        decimal iva,
        decimal total,
        string? identificacionCliente = null,
        string? nombreCliente = null,
        bool forzarGeneracion = false)
    {
        if (total <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "NOTA_CREDITO");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaDev = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, "DEVOLUCIONES_VENTAS", "4.1.12");
        var ctaIva = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "IVA_VENTAS", "2.1.7.4.1");
        var ctaCxc = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "CLIENTE", identificacionCliente, regla?.CuentaCreditoCodigo, "CLIENTES_CXC", "1.1.2.5.1");

        var baseNc = Math.Round(total - iva, 2);
        var detalles = new List<EContaxAsientoDetalle>();
        if (baseNc > 0)
            detalles.Add(new() { IdCuenta = ctaDev.IdCuenta, CodigoCuenta = ctaDev.Codigo, NombreCuenta = ctaDev.Nombre, Detalle = $"NC {referencia}", Debe = baseNc });
        if (iva > 0)
            detalles.Add(new() { IdCuenta = ctaIva.IdCuenta, CodigoCuenta = ctaIva.Codigo, NombreCuenta = ctaIva.Nombre, Detalle = $"Reverso IVA NC {referencia}", Debe = Math.Round(iva, 2) });
        detalles.Add(new() { IdCuenta = ctaCxc.IdCuenta, CodigoCuenta = ctaCxc.Codigo, NombreCuenta = ctaCxc.Nombre, Detalle = $"Crédito cliente NC {referencia}", Haber = Math.Round(total, 2), TipoTercero = "CLIENTE", IdentificacionTercero = identificacionCliente, NombreTercero = nombreCliente });

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreCliente ?? "Cliente")
            : $"Nota de Crédito {referencia} - {nombreCliente ?? "Cliente"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "DIARIO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "NOTA_CREDITO",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoNotaDebitoAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal subtotal,
        decimal iva,
        decimal total,
        string? identificacionCliente = null,
        string? nombreCliente = null,
        bool forzarGeneracion = false)
    {
        if (total <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "NOTA_DEBITO");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaCxc = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "CLIENTE", identificacionCliente, regla?.CuentaDebitoCodigo, "CLIENTES_CXC", "1.1.2.5.1");
        var ctaIngreso = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "VENTAS_BIENES", "4.1.1");
        var ctaIva = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "IVA_VENTAS", "2.1.7.4.1");

        var baseNd = Math.Round(total - iva, 2);
        var detalles = new List<EContaxAsientoDetalle>
        {
            new() { IdCuenta = ctaCxc.IdCuenta, CodigoCuenta = ctaCxc.Codigo, NombreCuenta = ctaCxc.Nombre, Detalle = $"ND {referencia}", Debe = Math.Round(total, 2), TipoTercero = "CLIENTE", IdentificacionTercero = identificacionCliente, NombreTercero = nombreCliente }
        };
        if (baseNd > 0)
            detalles.Add(new() { IdCuenta = ctaIngreso.IdCuenta, CodigoCuenta = ctaIngreso.Codigo, NombreCuenta = ctaIngreso.Nombre, Detalle = $"Cargo ND {referencia}", Haber = baseNd });
        if (iva > 0)
            detalles.Add(new() { IdCuenta = ctaIva.IdCuenta, CodigoCuenta = ctaIva.Codigo, NombreCuenta = ctaIva.Nombre, Detalle = $"IVA ND {referencia}", Haber = Math.Round(iva, 2) });

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreCliente ?? "Cliente")
            : $"Nota de Débito {referencia} - {nombreCliente ?? "Cliente"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "DIARIO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "NOTA_DEBITO",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoCompraAsync(
        int userId,
        string moduloOrigen,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal subtotal,
        decimal iva,
        decimal total,
        bool esInventario = false,
        string? identificacionProveedor = null,
        string? nombreProveedor = null,
        bool forzarGeneracion = false)
    {
        if (total <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var codEvt = string.Equals(moduloOrigen, "LIQUIDACION_COMPRA", StringComparison.OrdinalIgnoreCase)
            ? "LIQUIDACION_COMPRA"
            : (esInventario ? "COMPRA_INVENTARIO" : "COMPRA_GASTO");
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, codEvt);
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaDebito = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, esInventario ? "INVENTARIO_MERCADERIA" : "GASTOS_COMPRAS_DEFAULT", esInventario ? "1.1.3.6" : "5.2.1.2.73");
        var ctaIva = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "IVA_COMPRAS", "1.1.5.1.1");
        var ctaCxp = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "PROVEEDOR", identificacionProveedor, regla?.CuentaCreditoCodigo, "PROVEEDORES_CXP", "2.1.3.1.1");

        var baseCompra = Math.Round(total - iva, 2);
        var detalles = new List<EContaxAsientoDetalle>();
        if (baseCompra > 0)
            detalles.Add(new() { IdCuenta = ctaDebito.IdCuenta, CodigoCuenta = ctaDebito.Codigo, NombreCuenta = ctaDebito.Nombre, Detalle = $"Compra {referencia}", Debe = baseCompra });
        if (iva > 0)
            detalles.Add(new() { IdCuenta = ctaIva.IdCuenta, CodigoCuenta = ctaIva.Codigo, NombreCuenta = ctaIva.Nombre, Detalle = $"IVA compra {referencia}", Debe = Math.Round(iva, 2) });
        detalles.Add(new() { IdCuenta = ctaCxp.IdCuenta, CodigoCuenta = ctaCxp.Codigo, NombreCuenta = ctaCxp.Nombre, Detalle = $"CxP {referencia}", Haber = Math.Round(total, 2), TipoTercero = "PROVEEDOR", IdentificacionTercero = identificacionProveedor, NombreTercero = nombreProveedor });

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreProveedor ?? "Proveedor")
            : $"{(moduloOrigen == "LIQUIDACION_COMPRA" ? "Liquidación de compra" : "Compra")} {referencia} - {nombreProveedor ?? "Proveedor"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "DIARIO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = moduloOrigen,
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoRetencionAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal valorRetencionRenta,
        decimal valorRetencionIva,
        string? identificacionProveedor = null,
        string? nombreProveedor = null,
        bool forzarGeneracion = false)
    {
        var total = Math.Round(valorRetencionRenta + valorRetencionIva, 2);
        if (total <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "RETENCION_COMPRA");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaCxp = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "PROVEEDOR", identificacionProveedor, regla?.CuentaDebitoCodigo, "PROVEEDORES_CXP", "2.1.3.1.1");
        var ctaRetRenta = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "RET_RENTA_PAGAR", "2.1.7.2");
        var ctaRetIva = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "RET_IVA_PAGAR", "2.1.7.3");

        var detalles = new List<EContaxAsientoDetalle>
        {
            new() { IdCuenta = ctaCxp.IdCuenta, CodigoCuenta = ctaCxp.Codigo, NombreCuenta = ctaCxp.Nombre, Detalle = $"Retención aplicada {referencia}", Debe = total, TipoTercero = "PROVEEDOR", IdentificacionTercero = identificacionProveedor, NombreTercero = nombreProveedor }
        };
        if (valorRetencionRenta > 0)
            detalles.Add(new() { IdCuenta = ctaRetRenta.IdCuenta, CodigoCuenta = ctaRetRenta.Codigo, NombreCuenta = ctaRetRenta.Nombre, Detalle = $"Ret. Fuente {referencia}", Haber = Math.Round(valorRetencionRenta, 2) });
        if (valorRetencionIva > 0)
            detalles.Add(new() { IdCuenta = ctaRetIva.IdCuenta, CodigoCuenta = ctaRetIva.Codigo, NombreCuenta = ctaRetIva.Nombre, Detalle = $"Ret. IVA {referencia}", Haber = Math.Round(valorRetencionIva, 2) });

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreProveedor ?? "Proveedor")
            : $"Comprobante de Retención {referencia} - {nombreProveedor ?? "Proveedor"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "DIARIO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "RETENCION",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoCobroAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal monto,
        string? codigoCuentaCajaOBanco = null,
        string? identificacionCliente = null,
        string? nombreCliente = null,
        bool forzarGeneracion = false)
    {
        if (monto <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "COBRO_CXC");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaCajaBanco = !string.IsNullOrWhiteSpace(codigoCuentaCajaOBanco)
            ? await db.EContaxCuentasContables.AsNoTracking().FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Codigo == codigoCuentaCajaOBanco)
              ?? await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, "CAJA_GENERAL", "1.1.1.1.1")
            : await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, "CAJA_GENERAL", "1.1.1.1.1");
        var ctaCxc = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "CLIENTE", identificacionCliente, regla?.CuentaCreditoCodigo, "CLIENTES_CXC", "1.1.2.5.1");

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreCliente ?? "Cliente")
            : $"Cobro / Abono {referencia} - {nombreCliente ?? "Cliente"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "INGRESO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "COBRO",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles =
            [
                new() { IdCuenta = ctaCajaBanco.IdCuenta, CodigoCuenta = ctaCajaBanco.Codigo, NombreCuenta = ctaCajaBanco.Nombre, Detalle = $"Ingreso cobro {referencia}", Debe = Math.Round(monto, 2) },
                new() { IdCuenta = ctaCxc.IdCuenta, CodigoCuenta = ctaCxc.Codigo, NombreCuenta = ctaCxc.Nombre, Detalle = $"Abono CxC {referencia}", Haber = Math.Round(monto, 2), TipoTercero = "CLIENTE", IdentificacionTercero = identificacionCliente, NombreTercero = nombreCliente }
            ]
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoPagoAsync(
        int userId,
        int? idDocumento,
        string referencia,
        DateTime fecha,
        decimal monto,
        string? codigoCuentaCajaOBanco = null,
        string? identificacionProveedor = null,
        string? nombreProveedor = null,
        bool forzarGeneracion = false)
    {
        if (monto <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (!await DebeGenerarAsientosAsync(actor.IdEmpresa, forzarGeneracion)) return null;
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "PAGO_CXP");
        if (!forzarGeneracion && regla is { GenerarAutomaticamente: false }) return null;

        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaCxp = await ResolverCuentaEntidadOConfigAsync(db, actor.IdEmpresa, "PROVEEDOR", identificacionProveedor, regla?.CuentaDebitoCodigo, "PROVEEDORES_CXP", "2.1.3.1.1");
        var ctaCajaBanco = !string.IsNullOrWhiteSpace(codigoCuentaCajaOBanco)
            ? await db.EContaxCuentasContables.AsNoTracking().FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.Codigo == codigoCuentaCajaOBanco)
              ?? await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "BANCOS_DEFAULT", "1.1.1.3.1")
            : await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "BANCOS_DEFAULT", "1.1.1.3.1");

        var glosa = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, referencia, nombreProveedor ?? "Proveedor")
            : $"Pago a proveedor {referencia} - {nombreProveedor ?? "Proveedor"}";

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "EGRESO",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "PAGO",
            IdDocumentoOrigen = idDocumento,
            ReferenciaDocumento = referencia,
            Glosa = glosa,
            Detalles =
            [
                new() { IdCuenta = ctaCxp.IdCuenta, CodigoCuenta = ctaCxp.Codigo, NombreCuenta = ctaCxp.Nombre, Detalle = $"Pago CxP {referencia}", Debe = Math.Round(monto, 2), TipoTercero = "PROVEEDOR", IdentificacionTercero = identificacionProveedor, NombreTercero = nombreProveedor },
                new() { IdCuenta = ctaCajaBanco.IdCuenta, CodigoCuenta = ctaCajaBanco.Codigo, NombreCuenta = ctaCajaBanco.Nombre, Detalle = $"Salida pago {referencia}", Haber = Math.Round(monto, 2) }
            ]
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoNominaAsync(
        int userId,
        int idRol,
        string periodo,
        DateTime fecha,
        decimal totalIngresosGravables,
        decimal totalAportePersonal,
        decimal totalAportePatronal,
        decimal totalDecimoTerceroMensual,
        decimal totalDecimoTerceroProv,
        decimal totalDecimoCuartoMensual,
        decimal totalDecimoCuartoProv,
        decimal totalFondoReservaMensual,
        decimal totalFondoReservaProv,
        decimal totalAnticipos,
        decimal totalOtrosDescuentos,
        decimal totalNetoPagar,
        string? observacion = null)
    {
        var gastoSueldos = Math.Round(totalIngresosGravables, 2);
        var gastoPatronal = Math.Round(totalAportePatronal, 2);
        var gastoD3 = Math.Round(totalDecimoTerceroMensual + totalDecimoTerceroProv, 2);
        var gastoD4 = Math.Round(totalDecimoCuartoMensual + totalDecimoCuartoProv, 2);
        var gastoFr = Math.Round(totalFondoReservaMensual + totalFondoReservaProv, 2);

        if (gastoSueldos + gastoPatronal + gastoD3 + gastoD4 + gastoFr <= 0)
            return null;

        var actor = await EnsureInicializadoAsync(userId);
        var regla = await ObtenerReglaAsync(actor.IdEmpresa, "NOMINA");
        await using var db = await _dbFactory.CreateDbContextAsync();

        var ctaSueldosGasto = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaDebitoCodigo, "SUELDOS_GASTO", "5.2.1.2.1");
        var ctaPatronalGasto = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "APORTE_PATRONAL_GASTO", "5.2.1.2.5");
        var ctaD3Gasto = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "DECIMO_TERCERO_GASTO", "5.2.1.2.8");
        var ctaD4Gasto = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "DECIMO_CUARTO_GASTO", "5.2.1.2.9");
        var ctaFrGasto = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "FONDO_RESERVA_GASTO", "5.2.1.2.7");

        var ctaSueldosPagar = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaCreditoCodigo, "SUELDOS_PAGAR", "2.1.7.7.1");
        var ctaIessPagar = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, regla?.CuentaImpuestoCodigo, "IESS_PAGAR", "2.1.7.1");
        var ctaD3Pagar = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "DECIMO_TERCERO_PAGAR", "2.1.7.6.1");
        var ctaD4Pagar = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "DECIMO_CUARTO_PAGAR", "2.1.7.6.2");
        var ctaFrPagar = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "FONDO_RESERVA_PAGAR", "2.1.7.6.6");
        var ctaAnticiposEmp = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "ANTICIPO_EMPLEADOS", "1.1.2.5.4.1");

        var detalles = new List<EContaxAsientoDetalle>();

        // DEBE (Gastos de personal y beneficios sociales)
        if (gastoSueldos > 0)
            detalles.Add(new() { IdCuenta = ctaSueldosGasto.IdCuenta, CodigoCuenta = ctaSueldosGasto.Codigo, NombreCuenta = ctaSueldosGasto.Nombre, Detalle = $"Sueldos y remuneraciones {periodo}", Debe = gastoSueldos });
        if (gastoPatronal > 0)
            detalles.Add(new() { IdCuenta = ctaPatronalGasto.IdCuenta, CodigoCuenta = ctaPatronalGasto.Codigo, NombreCuenta = ctaPatronalGasto.Nombre, Detalle = $"Aporte patronal IESS {periodo}", Debe = gastoPatronal });
        if (gastoD3 > 0)
            detalles.Add(new() { IdCuenta = ctaD3Gasto.IdCuenta, CodigoCuenta = ctaD3Gasto.Codigo, NombreCuenta = ctaD3Gasto.Nombre, Detalle = $"Décimo tercer sueldo {periodo}", Debe = gastoD3 });
        if (gastoD4 > 0)
            detalles.Add(new() { IdCuenta = ctaD4Gasto.IdCuenta, CodigoCuenta = ctaD4Gasto.Codigo, NombreCuenta = ctaD4Gasto.Nombre, Detalle = $"Décimo cuarto sueldo {periodo}", Debe = gastoD4 });
        if (gastoFr > 0)
            detalles.Add(new() { IdCuenta = ctaFrGasto.IdCuenta, CodigoCuenta = ctaFrGasto.Codigo, NombreCuenta = ctaFrGasto.Nombre, Detalle = $"Fondos de reserva {periodo}", Debe = gastoFr });

        // HABER (Obligaciones IESS, provisiones acumuladas, descuentos y neto a pagar)
        var iessTotal = Math.Round(totalAportePersonal + totalAportePatronal, 2);
        if (iessTotal > 0)
            detalles.Add(new() { IdCuenta = ctaIessPagar.IdCuenta, CodigoCuenta = ctaIessPagar.Codigo, NombreCuenta = ctaIessPagar.Nombre, Detalle = $"Aportes IESS por pagar (Pers.+Patr.) {periodo}", Haber = iessTotal });
        if (totalDecimoTerceroProv > 0)
            detalles.Add(new() { IdCuenta = ctaD3Pagar.IdCuenta, CodigoCuenta = ctaD3Pagar.Codigo, NombreCuenta = ctaD3Pagar.Nombre, Detalle = $"Provisión décimo tercero {periodo}", Haber = Math.Round(totalDecimoTerceroProv, 2) });
        if (totalDecimoCuartoProv > 0)
            detalles.Add(new() { IdCuenta = ctaD4Pagar.IdCuenta, CodigoCuenta = ctaD4Pagar.Codigo, NombreCuenta = ctaD4Pagar.Nombre, Detalle = $"Provisión décimo cuarto {periodo}", Haber = Math.Round(totalDecimoCuartoProv, 2) });
        if (totalFondoReservaProv > 0)
            detalles.Add(new() { IdCuenta = ctaFrPagar.IdCuenta, CodigoCuenta = ctaFrPagar.Codigo, NombreCuenta = ctaFrPagar.Nombre, Detalle = $"Provisión fondos de reserva {periodo}", Haber = Math.Round(totalFondoReservaProv, 2) });

        var descuentosEmp = Math.Round(totalAnticipos + totalOtrosDescuentos, 2);
        if (descuentosEmp > 0)
            detalles.Add(new() { IdCuenta = ctaAnticiposEmp.IdCuenta, CodigoCuenta = ctaAnticiposEmp.Codigo, NombreCuenta = ctaAnticiposEmp.Nombre, Detalle = $"Descuentos y anticipos empleados {periodo}", Haber = descuentosEmp });

        var totalDebe = Math.Round(detalles.Sum(x => x.Debe), 2);
        var haberParcial = Math.Round(detalles.Sum(x => x.Haber), 2);
        var netoAjustado = Math.Round(totalDebe - haberParcial, 2);
        if (netoAjustado <= 0)
            netoAjustado = Math.Round(totalNetoPagar, 2);

        if (netoAjustado > 0)
            detalles.Add(new() { IdCuenta = ctaSueldosPagar.IdCuenta, CodigoCuenta = ctaSueldosPagar.Codigo, NombreCuenta = ctaSueldosPagar.Nombre, Detalle = $"Sueldos netos por pagar {periodo}", Haber = netoAjustado });

        var glosaNom = regla is not null
            ? EContaxReglaAsientoService.FormatearGlosa(regla.PlantillaGlosa, periodo, observacion)
            : (string.IsNullOrWhiteSpace(observacion) ? $"Rol de pagos nómina {periodo}" : $"Rol de pagos nómina {periodo} - {observacion}");

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = regla?.TipoAsiento ?? "NOMINA",
            Estado = regla?.EstadoInicial ?? "CONTABILIZADO",
            ModuloOrigen = "NOMINA",
            IdDocumentoOrigen = idRol,
            ReferenciaDocumento = $"ROL-{periodo}",
            Glosa = glosaNom,
            Detalles = detalles
        });
    }

    public async Task<EContaxAsientoContable?> RegistrarAsientoMermaAsync(
        int userId,
        string referencia,
        DateTime fecha,
        decimal valorCosto,
        string? codigoCuentaMerma,
        string? justificacion = null)
    {
        var monto = Math.Round(valorCosto, 2);
        if (monto <= 0) return null;
        var actor = await EnsureInicializadoAsync(userId);
        if (_configContribuyente is not null)
        {
            var cfg = await _configContribuyente.ObtenerPorEmpresaAsync(actor.IdEmpresa);
            if (!cfg.ModuloContableActivo) return null;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var ctaMerma = await ResolverCuentaReglaAsync(db, actor.IdEmpresa, codigoCuentaMerma, "MERMAS_INVENTARIO", "5.2.1.2.73");
        var ctaInv = await ResolverCuentaConfigAsync(db, actor.IdEmpresa, "INVENTARIO_MERCADERIA", "1.1.3.6");

        return await CrearAsientoInternoAsync(db, actor, new EContaxAsientoContable
        {
            Fecha = fecha,
            TipoAsiento = "AJUSTE",
            ModuloOrigen = "INVENTARIO_MERMA",
            ReferenciaDocumento = referencia,
            Glosa = string.IsNullOrWhiteSpace(justificacion) ? $"Merma de inventario {referencia}" : $"Merma {referencia} - {justificacion}",
            Detalles =
            [
                new() { IdCuenta = ctaMerma.IdCuenta, CodigoCuenta = ctaMerma.Codigo, NombreCuenta = ctaMerma.Nombre, Detalle = $"Gasto merma {referencia}", Debe = monto },
                new() { IdCuenta = ctaInv.IdCuenta, CodigoCuenta = ctaInv.Codigo, NombreCuenta = ctaInv.Nombre, Detalle = $"Baja inventario {referencia}", Haber = monto }
            ]
        });
    }

    // ==================== REPORTES CONTABLES ====================

    public sealed record LibroMayorMovimientoDto(DateTime Fecha, string NumeroAsiento, string Glosa, string? Detalle, decimal Debe, decimal Haber, decimal SaldoAcumulado);
    public sealed record LibroMayorResultDto(EContaxCuentaContable Cuenta, decimal SaldoInicial, List<LibroMayorMovimientoDto> Movimientos, decimal TotalDebe, decimal TotalHaber, decimal SaldoFinal);

    public async Task<LibroMayorResultDto> ObtenerLibroMayorAsync(int userId, int idCuenta, DateTime desde, DateTime hasta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var cuenta = await db.EContaxCuentasContables.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdCuenta == idCuenta && x.IdEmpresa == actor.IdEmpresa)
            ?? throw new InvalidOperationException("Cuenta contable no encontrada.");

        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);

        var previos = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                             join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                             where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && d.IdCuenta == idCuenta && a.Fecha < inicio
                             select new { d.Debe, d.Haber }).ToListAsync();

        decimal saldoInicial = cuenta.Naturaleza == "DEUDORA"
            ? previos.Sum(x => x.Debe - x.Haber)
            : previos.Sum(x => x.Haber - x.Debe);

        var movsRaw = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                             join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                             where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && d.IdCuenta == idCuenta && a.Fecha >= inicio && a.Fecha < fin
                             orderby a.Fecha, a.IdAsiento, d.Linea
                             select new { a.Fecha, a.NumeroAsiento, a.Glosa, d.Detalle, d.Debe, d.Haber }).ToListAsync();

        var saldo = saldoInicial;
        var movs = new List<LibroMayorMovimientoDto>(movsRaw.Count);
        foreach (var m in movsRaw)
        {
            saldo += cuenta.Naturaleza == "DEUDORA" ? (m.Debe - m.Haber) : (m.Haber - m.Debe);
            movs.Add(new LibroMayorMovimientoDto(m.Fecha, m.NumeroAsiento, m.Glosa, m.Detalle, m.Debe, m.Haber, saldo));
        }

        return new LibroMayorResultDto(cuenta, saldoInicial, movs, movs.Sum(x => x.Debe), movs.Sum(x => x.Haber), saldo);
    }

    public async Task<List<LibroMayorResultDto>> ObtenerLibroMayorTodosAsync(int userId, DateTime desde, DateTime hasta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);

        var cuentas = await db.EContaxCuentasContables.AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa && x.EsMovimiento)
            .OrderBy(x => x.Codigo)
            .ToListAsync();

        var previosPorCuenta = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                                      join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                                      where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha < inicio
                                      group d by d.IdCuenta into g
                                      select new
                                      {
                                          IdCuenta = g.Key,
                                          Debe = g.Sum(x => x.Debe),
                                          Haber = g.Sum(x => x.Haber)
                                      }).ToDictionaryAsync(x => x.IdCuenta);

        var movsRaw = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                             join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                             where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha >= inicio && a.Fecha < fin
                             orderby d.IdCuenta, a.Fecha, a.IdAsiento, d.Linea
                             select new { d.IdCuenta, a.Fecha, a.NumeroAsiento, a.Glosa, d.Detalle, d.Debe, d.Haber }).ToListAsync();

        var movsPorCuenta = movsRaw
            .GroupBy(x => x.IdCuenta)
            .ToDictionary(g => g.Key, g => g.ToList());

        var resultados = new List<LibroMayorResultDto>();
        foreach (var cuenta in cuentas)
        {
            previosPorCuenta.TryGetValue(cuenta.IdCuenta, out var prev);
            movsPorCuenta.TryGetValue(cuenta.IdCuenta, out var listaRaw);

            decimal saldoInicial = prev is null
                ? 0m
                : (cuenta.Naturaleza == "DEUDORA" ? prev.Debe - prev.Haber : prev.Haber - prev.Debe);

            if (saldoInicial == 0m && (listaRaw is null || listaRaw.Count == 0))
                continue;

            var saldo = saldoInicial;
            var movs = new List<LibroMayorMovimientoDto>(listaRaw?.Count ?? 0);
            if (listaRaw is not null)
            {
                foreach (var m in listaRaw)
                {
                    saldo += cuenta.Naturaleza == "DEUDORA" ? (m.Debe - m.Haber) : (m.Haber - m.Debe);
                    movs.Add(new LibroMayorMovimientoDto(m.Fecha, m.NumeroAsiento, m.Glosa, m.Detalle, m.Debe, m.Haber, saldo));
                }
            }

            resultados.Add(new LibroMayorResultDto(
                cuenta,
                saldoInicial,
                movs,
                movs.Sum(x => x.Debe),
                movs.Sum(x => x.Haber),
                saldo));
        }

        return resultados;
    }

    public sealed record BalanceComprobacionRowDto(int IdCuenta, string Codigo, string Nombre, string TipoCuenta, decimal SumasDebe, decimal SumasHaber, decimal SaldoDeudor, decimal SaldoAcreedor);

    public async Task<List<BalanceComprobacionRowDto>> ObtenerBalanceComprobacionAsync(int userId, DateTime desde, DateTime hasta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();

        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);

        var rows = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                          join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                          join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                          where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha >= inicio && a.Fecha < fin
                          group new { d.Debe, d.Haber } by new { c.IdCuenta, c.Codigo, c.Nombre, c.TipoCuenta } into g
                          orderby g.Key.Codigo
                          select new
                          {
                              g.Key.IdCuenta,
                              g.Key.Codigo,
                              g.Key.Nombre,
                              g.Key.TipoCuenta,
                              Debe = g.Sum(x => x.Debe),
                              Haber = g.Sum(x => x.Haber)
                          }).ToListAsync();

        return rows.Select(r => new BalanceComprobacionRowDto(
            r.IdCuenta,
            r.Codigo,
            r.Nombre,
            r.TipoCuenta,
            r.Debe,
            r.Haber,
            r.Debe > r.Haber ? r.Debe - r.Haber : 0m,
            r.Haber > r.Debe ? r.Haber - r.Debe : 0m)).ToList();
    }

    public sealed record EstadoFinancieroRowDto(string Codigo, string Nombre, string TipoCuenta, decimal Saldo);
    public sealed record BalanceGeneralResultDto(List<EstadoFinancieroRowDto> Activos, List<EstadoFinancieroRowDto> Pasivos, List<EstadoFinancieroRowDto> Patrimonio, decimal ResultadoEjercicio, decimal TotalActivos, decimal TotalPasivos, decimal TotalPatrimonio);

    public async Task<BalanceGeneralResultDto> ObtenerBalanceGeneralAsync(int userId, DateTime fechaCorte)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var fin = fechaCorte.Date.AddDays(1);

        var saldos = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                            join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                            join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                            where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha < fin
                            group new { d.Debe, d.Haber } by new { c.Codigo, c.Nombre, c.TipoCuenta, c.Naturaleza } into g
                            orderby g.Key.Codigo
                            select new
                            {
                                g.Key.Codigo,
                                g.Key.Nombre,
                                g.Key.TipoCuenta,
                                g.Key.Naturaleza,
                                Debe = g.Sum(x => x.Debe),
                                Haber = g.Sum(x => x.Haber)
                            }).ToListAsync();

        var activos = new List<EstadoFinancieroRowDto>();
        var pasivos = new List<EstadoFinancieroRowDto>();
        var patrimonio = new List<EstadoFinancieroRowDto>();
        decimal ingresos = 0m, gastos = 0m;

        foreach (var s in saldos)
        {
            var neto = s.Naturaleza == "DEUDORA" ? (s.Debe - s.Haber) : (s.Haber - s.Debe);
            if (neto == 0) continue;

            switch (s.TipoCuenta)
            {
                case "ACTIVO": activos.Add(new(s.Codigo, s.Nombre, s.TipoCuenta, neto)); break;
                case "PASIVO": pasivos.Add(new(s.Codigo, s.Nombre, s.TipoCuenta, neto)); break;
                case "PATRIMONIO": patrimonio.Add(new(s.Codigo, s.Nombre, s.TipoCuenta, neto)); break;
                case "INGRESO": ingresos += neto; break;
                case "GASTO": gastos += neto; break;
            }
        }

        var resultado = ingresos - gastos;
        var totalActivos = activos.Sum(x => x.Saldo);
        var totalPasivos = pasivos.Sum(x => x.Saldo);
        var totalPatrimonio = patrimonio.Sum(x => x.Saldo) + resultado;

        return new BalanceGeneralResultDto(activos, pasivos, patrimonio, resultado, totalActivos, totalPasivos, totalPatrimonio);
    }

    public sealed record EstadoResultadosResultDto(List<EstadoFinancieroRowDto> Ingresos, List<EstadoFinancieroRowDto> Costos, List<EstadoFinancieroRowDto> Gastos, decimal TotalIngresos, decimal TotalCostos, decimal UtilidadBruta, decimal TotalGastos, decimal UtilidadNeta);

    public async Task<EstadoResultadosResultDto> ObtenerEstadoResultadosAsync(int userId, DateTime desde, DateTime hasta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);

        var saldos = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                            join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                            join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                            where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha >= inicio && a.Fecha < fin
                                  && (c.TipoCuenta == "INGRESO" || c.TipoCuenta == "GASTO")
                            group new { d.Debe, d.Haber } by new { c.Codigo, c.Nombre, c.TipoCuenta, c.Naturaleza } into g
                            orderby g.Key.Codigo
                            select new
                            {
                                g.Key.Codigo,
                                g.Key.Nombre,
                                g.Key.TipoCuenta,
                                g.Key.Naturaleza,
                                Debe = g.Sum(x => x.Debe),
                                Haber = g.Sum(x => x.Haber)
                            }).ToListAsync();

        var ingresos = new List<EstadoFinancieroRowDto>();
        var costos = new List<EstadoFinancieroRowDto>();
        var gastos = new List<EstadoFinancieroRowDto>();

        foreach (var s in saldos)
        {
            var neto = s.Naturaleza == "ACREEDORA" ? (s.Haber - s.Debe) : (s.Debe - s.Haber);
            if (neto == 0) continue;

            if (s.TipoCuenta == "INGRESO")
                ingresos.Add(new(s.Codigo, s.Nombre, s.TipoCuenta, neto));
            else if (s.Codigo.StartsWith("5.1"))
                costos.Add(new(s.Codigo, s.Nombre, "COSTO", neto));
            else
                gastos.Add(new(s.Codigo, s.Nombre, "GASTO", neto));
        }

        var totIng = ingresos.Sum(x => x.Saldo);
        var totCos = costos.Sum(x => x.Saldo);
        var totGas = gastos.Sum(x => x.Saldo);
        var utilBruta = totIng - totCos;
        return new EstadoResultadosResultDto(ingresos, costos, gastos, totIng, totCos, utilBruta, totGas, utilBruta - totGas);
    }

    public sealed record EstadoResultadosMensualRowDto(string Codigo, string Nombre, string Tipo, decimal[] Meses, decimal Total);
    public sealed record EstadoResultadosMensualResultDto(
        int Anio,
        List<EstadoResultadosMensualRowDto> Ingresos,
        List<EstadoResultadosMensualRowDto> Costos,
        List<EstadoResultadosMensualRowDto> Gastos,
        decimal[] TotalIngresosMes,
        decimal[] TotalCostosMes,
        decimal[] TotalGastosMes,
        decimal[] UtilidadNetaMes,
        decimal TotalIngresos,
        decimal TotalCostos,
        decimal TotalGastos,
        decimal UtilidadNeta);

    public async Task<EstadoResultadosMensualResultDto> ObtenerEstadoResultadosMensualAsync(int userId, int anio)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var inicio = new DateTime(anio, 1, 1);
        var fin = new DateTime(anio + 1, 1, 1);

        var movs = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                          join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                          join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                          where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha >= inicio && a.Fecha < fin
                                && (c.TipoCuenta == "INGRESO" || c.TipoCuenta == "GASTO")
                          group new { d.Debe, d.Haber } by new { c.Codigo, c.Nombre, c.TipoCuenta, c.Naturaleza, Mes = a.Fecha.Month } into g
                          orderby g.Key.Codigo, g.Key.Mes
                          select new
                          {
                              g.Key.Codigo,
                              g.Key.Nombre,
                              g.Key.TipoCuenta,
                              g.Key.Naturaleza,
                              g.Key.Mes,
                              Debe = g.Sum(x => x.Debe),
                              Haber = g.Sum(x => x.Haber)
                          }).ToListAsync();

        var ingresos = new List<EstadoResultadosMensualRowDto>();
        var costos = new List<EstadoResultadosMensualRowDto>();
        var gastos = new List<EstadoResultadosMensualRowDto>();

        var totIngMes = new decimal[12];
        var totCosMes = new decimal[12];
        var totGasMes = new decimal[12];

        foreach (var grp in movs.GroupBy(x => new { x.Codigo, x.Nombre, x.TipoCuenta, x.Naturaleza }).OrderBy(x => x.Key.Codigo))
        {
            var meses = new decimal[12];
            foreach (var item in grp)
            {
                var neto = grp.Key.Naturaleza == "ACREEDORA" ? (item.Haber - item.Debe) : (item.Debe - item.Haber);
                if (item.Mes is >= 1 and <= 12) meses[item.Mes - 1] += neto;
            }
            var total = meses.Sum();
            if (total == 0 && meses.All(m => m == 0)) continue;

            if (grp.Key.TipoCuenta == "INGRESO")
            {
                ingresos.Add(new(grp.Key.Codigo, grp.Key.Nombre, "INGRESO", meses, total));
                for (int i = 0; i < 12; i++) totIngMes[i] += meses[i];
            }
            else if (grp.Key.Codigo.StartsWith("5.1"))
            {
                costos.Add(new(grp.Key.Codigo, grp.Key.Nombre, "COSTO", meses, total));
                for (int i = 0; i < 12; i++) totCosMes[i] += meses[i];
            }
            else
            {
                gastos.Add(new(grp.Key.Codigo, grp.Key.Nombre, "GASTO", meses, total));
                for (int i = 0; i < 12; i++) totGasMes[i] += meses[i];
            }
        }

        var utilMes = new decimal[12];
        for (int i = 0; i < 12; i++) utilMes[i] = totIngMes[i] - totCosMes[i] - totGasMes[i];

        return new EstadoResultadosMensualResultDto(
            anio, ingresos, costos, gastos,
            totIngMes, totCosMes, totGasMes, utilMes,
            totIngMes.Sum(), totCosMes.Sum(), totGasMes.Sum(), utilMes.Sum());
    }

    public sealed record FlujoEfectivoItemDto(string Concepto, string Categoria, decimal Monto);
    public sealed record FlujoEfectivoResultDto(decimal EfectivoInicial, List<FlujoEfectivoItemDto> Operacion, List<FlujoEfectivoItemDto> Inversion, List<FlujoEfectivoItemDto> Financiamiento, decimal FlujoNetoOperacion, decimal FlujoNetoInversion, decimal FlujoNetoFinanciamiento, decimal VariacionNeta, decimal EfectivoFinal);

    public async Task<FlujoEfectivoResultDto> ObtenerFlujoEfectivoAsync(int userId, DateTime desde, DateTime hasta)
    {
        var actor = await EnsureInicializadoAsync(userId);
        await using var db = await _dbFactory.CreateDbContextAsync();
        var inicio = desde.Date;
        var fin = hasta.Date.AddDays(1);

        var efectivoInicial = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                                     join a in db.EContaxAsientosContables.AsNoTracking() on d.IdAsiento equals a.IdAsiento
                                     join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                                     where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha < inicio && c.ClasificacionFlujo == "EFECTIVO"
                                     select d.Debe - d.Haber).SumAsync();

        var asientosConEfectivo = await (from a in db.EContaxAsientosContables.AsNoTracking()
                                         where a.IdEmpresa == actor.IdEmpresa && a.Estado != "ANULADO" && a.Fecha >= inicio && a.Fecha < fin
                                         select a.IdAsiento).ToListAsync();

        var detalles = await (from d in db.EContaxAsientosDetalles.AsNoTracking()
                              join c in db.EContaxCuentasContables.AsNoTracking() on d.IdCuenta equals c.IdCuenta
                              where asientosConEfectivo.Contains(d.IdAsiento)
                              select new { d.IdAsiento, c.Codigo, c.Nombre, c.ClasificacionFlujo, d.Debe, d.Haber }).ToListAsync();

        var porAsiento = detalles.GroupBy(x => x.IdAsiento);
        var dictOp = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var dictInv = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var dictFin = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var grp in porAsiento)
        {
            var flujoEfectivo = grp.Where(x => x.ClasificacionFlujo == "EFECTIVO").Sum(x => x.Debe - x.Haber);
            if (flujoEfectivo == 0) continue;

            var contrapartida = grp.FirstOrDefault(x => x.ClasificacionFlujo != "EFECTIVO");
            var cat = contrapartida?.ClasificacionFlujo ?? "OPERACION";
            var label = contrapartida != null ? $"{contrapartida.Codigo} - {contrapartida.Nombre}" : "Movimientos varios de efectivo";

            var target = cat switch
            {
                "INVERSION" => dictInv,
                "FINANCIAMIENTO" => dictFin,
                _ => dictOp
            };
            target[label] = target.GetValueOrDefault(label) + flujoEfectivo;
        }

        var op = dictOp.Select(x => new FlujoEfectivoItemDto(x.Key, "OPERACION", x.Value)).OrderByDescending(x => Math.Abs(x.Monto)).ToList();
        var inv = dictInv.Select(x => new FlujoEfectivoItemDto(x.Key, "INVERSION", x.Value)).OrderByDescending(x => Math.Abs(x.Monto)).ToList();
        var finList = dictFin.Select(x => new FlujoEfectivoItemDto(x.Key, "FINANCIAMIENTO", x.Value)).OrderByDescending(x => Math.Abs(x.Monto)).ToList();

        var netOp = op.Sum(x => x.Monto);
        var netInv = inv.Sum(x => x.Monto);
        var netFin = finList.Sum(x => x.Monto);
        var variacion = netOp + netInv + netFin;

        return new FlujoEfectivoResultDto(efectivoInicial, op, inv, finList, netOp, netInv, netFin, variacion, efectivoInicial + variacion);
    }
}
