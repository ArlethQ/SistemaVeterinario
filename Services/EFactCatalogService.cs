using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

public interface IEFactCatalogService
{
    Task<List<ServicioCompartidoDto>> ObtenerServiciosCompartidosAsync();
    Task GuardarTarifaCompartidaAsync(int codigo, decimal? precio);
    Task<List<CatalogoOperativoDto>> ObtenerCategoriasAsync();
    Task<List<CatalogoOperativoDto>> ObtenerSubcategoriasAsync();
    Task<List<CatalogoOperativoDto>> ObtenerProductosAsync();
    Task<List<string>> ObtenerProductosTransfusionAsync();
    Task<List<TarifaIvaDto>> ObtenerTarifasIvaAsync();
    Task<bool> GuardarCategoriaAsync(CatalogoOperativoDto item);
    Task<bool> GuardarSubcategoriaAsync(CatalogoOperativoDto item);
    Task<bool> GuardarProductoAsync(CatalogoOperativoDto item);
    Task<bool> EliminarProductoAsync(int codigo);
}

public sealed record ServicioCompartidoDto(int Codigo, string Nombre, string? CodigoPrincipal, decimal? Precio,
    string? CodigoImpuesto, string? PorcentajeImpuesto);

/// <summary>
/// Catálogo local de productos y servicios. Usa exclusivamente la base integrada
/// VeterinariaFacturacion y separa la información por localidad veterinaria.
/// </summary>
public sealed class EFactCatalogService(
    IDbContextFactory<AppDbContext> dbFactory,
    ISqlDataService clinica,
    SessionStateService session,
    ILogger<EFactCatalogService> logger) : IEFactCatalogService
{
    private int UsuarioFacturacion => 1_000_000 + (session.Localidad > 0 ? session.Localidad : 1);
    private const string CategoriaTransfusiones = "Transfusiones sanguíneas";

    private async Task<(int Empresa, IQueryable<Producto> Servicios)> ServiciosDeOtrasEmpresasAsync(AppDbContext db)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0 || !titulares.Contains(UsuarioFacturacion))
            throw new InvalidOperationException("Se requiere acceso al catálogo de la empresa.");
        var servicios = TarifasServicio.CatalogoGeneral(db).Where(p => p.Estado != false);
        return (empresa, servicios);
    }

    public async Task<List<ServicioCompartidoDto>> ObtenerServiciosCompartidosAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var (empresa, servicios) = await ServiciosDeOtrasEmpresasAsync(db);
        return await servicios.OrderBy(p => p.Nombre).ThenBy(p => p.Codigo)
            .Select(p => new ServicioCompartidoDto(p.Codigo, p.Nombre ?? "", p.CodigoPrincipal,
                db.ServiciosPreciosEmpresa.Where(t => t.IdEmpresa == empresa && t.CodigoProducto == p.Codigo)
                    .Select(t => (decimal?)t.Precio).SingleOrDefault(),
                p.Codigoimpuesto, p.Porcentajeimpuesto)).ToListAsync();
    }

    public async Task GuardarTarifaCompartidaAsync(int codigo, decimal? precio)
    {
        if (session.TipoUser != 1)
            throw new InvalidOperationException("Se requiere permiso para editar el precio de la empresa.");
        if (precio is < 0 or > 99999999.99m || (precio.HasValue && decimal.Round(precio.Value, 2) != precio))
            throw new InvalidOperationException("Ingrese un precio válido con hasta dos decimales.");
        await using var db = await dbFactory.CreateDbContextAsync();
        var (empresa, servicios) = await ServiciosDeOtrasEmpresasAsync(db);
        if (!await servicios.AnyAsync(p => p.Codigo == codigo))
            throw new InvalidOperationException("El servicio seleccionado ya no está disponible.");
        if (precio is decimal valor)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                MERGE dbo.SERVICIO_PRECIO_EMPRESA WITH (HOLDLOCK) AS destino
                USING (SELECT {empresa} AS empresa, {codigo} AS producto, {valor} AS precio) AS origen
                ON destino.IdEmpresa = origen.empresa AND destino.CodigoProducto = origen.producto
                WHEN MATCHED THEN UPDATE SET Precio = origen.precio
                WHEN NOT MATCHED THEN INSERT (IdEmpresa, CodigoProducto, Precio)
                    VALUES (origen.empresa, origen.producto, origen.precio);
                """);
        }
        else await db.ServiciosPreciosEmpresa.Where(t => t.IdEmpresa == empresa && t.CodigoProducto == codigo)
            .ExecuteDeleteAsync();
    }

    private Task<int> ObtenerEmpresaAsync() => clinica.QueryFirstOrDefaultAsync<int>(
        AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = session.IdUser });

    public static readonly HashSet<string> TiposConsultaPredeterminados = new(StringComparer.OrdinalIgnoreCase)
    {
        "CONSULTA DE PLANTA",
        "CONSULTA ESPECIALISTA DE LLAMADA",
        "PROCEDIMIENTO"
    };

    public static bool EsTipoConsultaPredeterminado(string? nombre, string? subcategoria = null)
    {
        var n = (nombre ?? string.Empty).Trim();
        if (!TiposConsultaPredeterminados.Contains(n)) return false;
        if (string.IsNullOrWhiteSpace(subcategoria)) return true;
        return subcategoria.Trim().StartsWith("CONSULTA", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> EsEntidadConsultaPredeterminadaAsync(AppDbContext db, Producto entity)
    {
        var nombre = (entity.Nombre ?? string.Empty).Trim();
        if (!TiposConsultaPredeterminados.Contains(nombre)) return false;
        if (!entity.Idsubtipo.HasValue || entity.Idsubtipo.Value <= 0) return false;

        var subDesc = await db.Productosubtipos.AsNoTracking()
            .Where(s => s.Idsubtipo == entity.Idsubtipo.Value)
            .Select(s => s.Descripcion)
            .FirstOrDefaultAsync();

        return !string.IsNullOrWhiteSpace(subDesc)
            && subDesc.Trim().StartsWith("CONSULTA", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<List<string>> ObtenerProductosTransfusionAsync()
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return [];
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];

        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Productos.AsNoTracking()
            .Where(p => titulares.Contains(p.Idusuario ?? 0) && p.Estado != false &&
                (p.Idempresa == null || p.Idempresa == empresa) &&
                p.TipoProductoNavigation != null &&
                titulares.Contains(p.TipoProductoNavigation.Idusuario ?? 0) &&
                (p.TipoProductoNavigation.Idempresa == null || p.TipoProductoNavigation.Idempresa == empresa) &&
                p.TipoProductoNavigation.Descripcion == CategoriaTransfusiones &&
                p.Nombre != null && p.Nombre.Trim().Length > 0 && p.Nombre.Trim().Length <= 60)
            .Select(p => p.Nombre!.Trim())
            .Distinct()
            .OrderBy(nombre => nombre)
            .ToListAsync();
    }

    public async Task<List<CatalogoOperativoDto>> ObtenerCategoriasAsync()
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return [];
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];
        var usuario = UsuarioFacturacion;
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Productotipos.AsNoTracking()
            .Where(x => (x.Idempresa == empresa ||
                (x.Idempresa == null && (x.Idusuario == null || titulares.Contains(x.Idusuario.Value)))) &&
                (x.Descripcion != CategoriaTransfusiones || x.Idusuario == usuario))
            .OrderBy(x => x.Descripcion)
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Idtipoproducto,
                PuedeEditar = x.Idempresa != null || x.Idusuario != null,
                Descripcion = x.Descripcion ?? string.Empty,
                Tipo = x.Perecible == false ? "S" : "B",
                Estado = x.Estado == false ? "I" : "A"
            })
            .ToListAsync();
    }

    private static readonly string[] SubcategoriasProcedimientosProtegidas =
    [
        "Vacunación",
        "Desparasitación",
        "Antiparasitario externo"
    ];

    private static bool EsSubcategoriaProtegida(string? descripcion)
    {
        var texto = (descripcion ?? string.Empty).Trim();
        return SubcategoriasProcedimientosProtegidas.Any(p =>
            p.Equals(texto, StringComparison.OrdinalIgnoreCase)
            || (p == "Vacunación" && texto.Equals("Vacunacion", StringComparison.OrdinalIgnoreCase))
            || (p == "Desparasitación" && texto.Equals("Desparasitacion", StringComparison.OrdinalIgnoreCase)));
    }

    private async Task AsegurarSubcategoriasProcedimientosProtegidasAsync(AppDbContext db, int[] titulares, int empresa)
    {
        var tipoProcedimientos = await db.Productotipos
            .FirstOrDefaultAsync(t => titulares.Contains(t.Idusuario ?? 0)
                && (t.Idempresa == null || t.Idempresa == empresa)
                && t.Estado != false
                && (t.Descripcion == "Procedimientos" || t.Descripcion == "Procedimiento"));
        if (tipoProcedimientos is null) return;

        var existentes = await db.Productosubtipos
            .Where(s => s.Idtipoproducto == tipoProcedimientos.Idtipoproducto && titulares.Contains(s.Idusuario ?? 0))
            .ToListAsync();

        bool cambios = false;
        foreach (var nombre in SubcategoriasProcedimientosProtegidas)
        {
            var match = existentes.FirstOrDefault(e => EsSubcategoriaProtegida(e.Descripcion) &&
                (string.Equals(e.Descripcion?.Trim(), nombre, StringComparison.OrdinalIgnoreCase)
                 || (nombre == "Vacunación" && string.Equals(e.Descripcion?.Trim(), "Vacunacion", StringComparison.OrdinalIgnoreCase))
                 || (nombre == "Desparasitación" && string.Equals(e.Descripcion?.Trim(), "Desparasitacion", StringComparison.OrdinalIgnoreCase))));
            if (match is null)
            {
                db.Productosubtipos.Add(new Productosubtipo
                {
                    Idtipoproducto = tipoProcedimientos.Idtipoproducto,
                    Idusuario = tipoProcedimientos.Idusuario > 0 ? tipoProcedimientos.Idusuario : UsuarioFacturacion,
                    Descripcion = nombre,
                    Estado = "A"
                });
                cambios = true;
            }
            else if (match.Estado == "I")
            {
                match.Estado = "A";
                cambios = true;
            }
        }

        if (cambios)
            await db.SaveChangesAsync();

        // Unificar productos que estaban en la categoría antigua "Vacunas" hacia Procedimientos -> subcategoría Vacunación
        var subcatVacunacion = await db.Productosubtipos
            .FirstOrDefaultAsync(s => s.Idtipoproducto == tipoProcedimientos.Idtipoproducto
                && titulares.Contains(s.Idusuario ?? 0)
                && (s.Descripcion == "Vacunación" || s.Descripcion == "Vacunacion"));
        if (subcatVacunacion is not null)
        {
            var tiposVacunasLegacy = await db.Productotipos
                .Where(t => titulares.Contains(t.Idusuario ?? 0)
                    && (t.Idempresa == null || t.Idempresa == empresa)
                    && t.Idtipoproducto != tipoProcedimientos.Idtipoproducto
                    && t.Descripcion != null
                    && (t.Descripcion.ToUpper().Contains("VACUN")))
                .Select(t => t.Idtipoproducto)
                .ToListAsync();

            if (tiposVacunasLegacy.Count > 0)
            {
                var productosLegacy = await db.Productos
                    .Where(p => titulares.Contains(p.Idusuario ?? 0)
                        && (p.Idempresa == null || p.Idempresa == empresa)
                        && p.TipoProducto.HasValue && tiposVacunasLegacy.Contains(p.TipoProducto.Value))
                    .ToListAsync();
                if (productosLegacy.Count > 0)
                {
                    foreach (var prod in productosLegacy)
                    {
                        prod.TipoProducto = tipoProcedimientos.Idtipoproducto;
                        prod.Idsubtipo = subcatVacunacion.Idsubtipo;
                    }
                    await db.SaveChangesAsync();
                }
            }
        }
    }

    public async Task<List<CatalogoOperativoDto>> ObtenerSubcategoriasAsync()
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return [];
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync();
        if (session.TipoUser == 1)
            await AsegurarSubcategoriasProcedimientosProtegidasAsync(db, titulares, empresa);
        return await db.Productosubtipos.AsNoTracking()
            .Where(x => (x.Idusuario == null || titulares.Contains(x.Idusuario.Value))
                && (x.IdtipoproductoNavigation.Idempresa == empresa ||
                    (x.IdtipoproductoNavigation.Idempresa == null && (x.IdtipoproductoNavigation.Idusuario == null ||
                        titulares.Contains(x.IdtipoproductoNavigation.Idusuario.Value)))))
            .OrderBy(x => x.Descripcion)
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Idsubtipo,
                PuedeEditar = x.Idusuario != null,
                Descripcion = x.Descripcion ?? string.Empty,
                IdGrupo = x.Idtipoproducto,
                Grupo = x.IdtipoproductoNavigation.Descripcion ?? string.Empty,
                Estado = x.Estado == "I" ? "I" : "A"
            })
            .ToListAsync();
    }

    public async Task<List<CatalogoOperativoDto>> ObtenerProductosAsync()
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return [];
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];
        var usuario = UsuarioFacturacion;
        await using var db = await dbFactory.CreateDbContextAsync();
        var categorias = db.Productotipos.Where(c => c.Idempresa == empresa ||
            (c.Idempresa == null && (c.Idusuario == null || titulares.Contains(c.Idusuario.Value))));
        var subcategorias = db.Productosubtipos.Where(s => (s.Idusuario == null || titulares.Contains(s.Idusuario.Value))
            && categorias.Any(c => c.Idtipoproducto == s.Idtipoproducto));
        return await db.Productos.AsNoTracking()
                .Where(x => (x.Idempresa == empresa ||
                (x.Idempresa == null && x.Idusuario != null && titulares.Contains(x.Idusuario.Value))) &&
                (x.TipoProductoNavigation == null ||
                 x.TipoProductoNavigation.Descripcion != CategoriaTransfusiones || x.Idusuario == usuario))
            .OrderBy(x => x.Nombre)
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Codigo,
                Descripcion = x.Nombre ?? string.Empty,
                Codigo = x.CodigoPrincipal ?? string.Empty,
                Precio = x.ValorUnitario,
                Precio2 = x.Precio2,
                Precio3 = x.Precio3,
                IdGrupo = categorias.Any(c => c.Idtipoproducto == x.TipoProducto) ? x.TipoProducto : null,
                Grupo = categorias.Where(c => c.Idtipoproducto == x.TipoProducto).Select(c => c.Descripcion).FirstOrDefault() ?? string.Empty,
                IdSubgrupo = subcategorias.Any(s => s.Idsubtipo == x.Idsubtipo) ? x.Idsubtipo : null,
                Subgrupo = subcategorias.Where(s => s.Idsubtipo == x.Idsubtipo).Select(s => s.Descripcion).FirstOrDefault() ?? string.Empty,
                Tipo = (x.Tipocompravena == "S" || x.Tipocompravena == "SERVICIO") ? "S" : "B",
                Inventario = x.Inventario ?? true,
                SujetoFiscalizacion = x.SujetoFiscalizacion,
                UnidadMedida = string.IsNullOrWhiteSpace(x.UnidadMedida) ? "UNIDAD" : x.UnidadMedida.Trim().ToUpper(),
                FactorConversion = x.FactorConversionInventario <= 0 ? 1m : x.FactorConversionInventario,
                CodigoImpuesto = x.Codigoimpuesto ?? string.Empty,
                PorcentajeImpuesto = x.Porcentajeimpuesto ?? string.Empty,
                Estado = x.Estado == false ? "I" : "A"
            })
            .ToListAsync();
    }

    public async Task<List<TarifaIvaDto>> ObtenerTarifasIvaAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Porcentajeivas.AsNoTracking()
            .Where(x => x.Estado == "A" || x.Estado == "1")
            .OrderBy(x => x.Codigo)
            .Select(x => new TarifaIvaDto
            {
                Codigo = x.Codigo,
                Descripcion = x.Descripcion ?? string.Empty,
                Valor = x.Valor ?? string.Empty
            })
            .ToListAsync();
    }

    public async Task<bool> GuardarCategoriaAsync(CatalogoOperativoDto item)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return false;
        if (string.IsNullOrWhiteSpace(item.Descripcion)) return false;
        try
        {
            var empresa = await ObtenerEmpresaAsync();
            if (empresa <= 0) return false;
            await using var db = await dbFactory.CreateDbContextAsync();
            var descripcion = item.Descripcion.Trim();
            Productotipo entity;
            if (item.Id > 0)
            {
                entity = await db.Productotipos.FirstOrDefaultAsync(x =>
                    x.Idtipoproducto == item.Id && titulares.Contains(x.Idusuario ?? 0)
                    && (x.Idempresa == null || x.Idempresa == empresa))
                    ?? throw new InvalidOperationException("La categoría no pertenece a esta veterinaria.");
            }
            else
            {
                entity = new Productotipo { Idusuario = UsuarioFacturacion, Idempresa = empresa };
                db.Productotipos.Add(entity);
            }

            entity.Descripcion = descripcion;
            if (item.Id <= 0)
            {
                entity.Perecible = item.Tipo != "S";
            }
            entity.Estado = item.Estado != "I";
            await db.SaveChangesAsync();
            item.Id = entity.Idtipoproducto;
            item.Descripcion = entity.Descripcion ?? descripcion;
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar la categoría local de la veterinaria {Localidad}.", session.Localidad);
            return false;
        }
    }

    public async Task<bool> GuardarSubcategoriaAsync(CatalogoOperativoDto item)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return false;
        if (string.IsNullOrWhiteSpace(item.Descripcion) || item.IdGrupo is null or <= 0) return false;
        try
        {
            var empresa = await ObtenerEmpresaAsync();
            if (empresa <= 0) return false;
            await using var db = await dbFactory.CreateDbContextAsync();
            var categoriaValida = await db.Productotipos.AnyAsync(x =>
                x.Idtipoproducto == item.IdGrupo && (x.Idempresa == empresa ||
                (x.Idempresa == null && (x.Idusuario == null || titulares.Contains(x.Idusuario.Value)))));
            if (!categoriaValida) return false;

            Productosubtipo entity;
            if (item.Id > 0)
            {
                entity = await db.Productosubtipos.FirstOrDefaultAsync(x =>
                    x.Idsubtipo == item.Id && titulares.Contains(x.Idusuario ?? 0)
                    && (x.IdtipoproductoNavigation.Idempresa == empresa ||
                        (x.IdtipoproductoNavigation.Idempresa == null && (x.IdtipoproductoNavigation.Idusuario == null ||
                            titulares.Contains(x.IdtipoproductoNavigation.Idusuario.Value)))))
                    ?? throw new InvalidOperationException("La subcategoría no pertenece a esta veterinaria.");
                if (EsSubcategoriaProtegida(entity.Descripcion) && (item.Estado == "I" || !string.Equals(entity.Descripcion?.Trim(), item.Descripcion.Trim(), StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Esta subcategoría es obligatoria del sistema y no se puede eliminar ni renombrar.");
            }
            else
            {
                entity = new Productosubtipo { Idusuario = UsuarioFacturacion };
                db.Productosubtipos.Add(entity);
            }

            entity.Descripcion = item.Descripcion.Trim();
            entity.Idtipoproducto = item.IdGrupo.Value;
            entity.Estado = item.Estado == "I" ? "I" : "A";
            await db.SaveChangesAsync();
            item.Id = entity.Idsubtipo;
            item.Descripcion = entity.Descripcion ?? item.Descripcion.Trim();
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar la subcategoría local de la veterinaria {Localidad}.", session.Localidad);
            return false;
        }
    }

    public async Task<bool> GuardarProductoAsync(CatalogoOperativoDto item)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return false;
        if (string.IsNullOrWhiteSpace(item.Descripcion) || item.Precio is null) return false;
        try
        {
            var empresa = await ObtenerEmpresaAsync();
            if (empresa <= 0) return false;
            await using var db = await dbFactory.CreateDbContextAsync();
            Producto entity;
            bool esConsultaPredeterminada = false;
            if (item.Id > 0)
            {
                entity = await db.Productos.FirstOrDefaultAsync(x =>
                    x.Codigo == item.Id && titulares.Contains(x.Idusuario ?? 0)
                    && (x.Idempresa == null || x.Idempresa == empresa))
                    ?? throw new InvalidOperationException("El producto no pertenece a esta veterinaria.");
                esConsultaPredeterminada = await EsEntidadConsultaPredeterminadaAsync(db, entity);
            }
            else
            {
                entity = new Producto { Idusuario = UsuarioFacturacion, Idempresa = empresa };
                db.Productos.Add(entity);
            }

            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-EC");
            if (!esConsultaPredeterminada)
            {
                entity.Nombre = string.Join(" ", item.Descripcion
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .ToUpper(cultura);
            }
            entity.CodigoPrincipal = string.IsNullOrWhiteSpace(item.Codigo) ? null : item.Codigo.Trim();
            entity.ValorUnitario = item.Precio;
            entity.Precio2 = item.Precio2;
            entity.Precio3 = item.Precio3;
            bool esServicio = esConsultaPredeterminada
                || item.Tipo == "S"
                || string.Equals(item.Tipo, "SERVICIO", StringComparison.OrdinalIgnoreCase);

            if (!esConsultaPredeterminada)
            {
                if (item.IdGrupo.HasValue && item.IdGrupo.Value > 0)
                {
                    var cat = await db.Productotipos.AsNoTracking().FirstOrDefaultAsync(c =>
                        c.Idtipoproducto == item.IdGrupo.Value && (c.Idempresa == empresa ||
                        (c.Idempresa == null && (c.Idusuario == null || titulares.Contains(c.Idusuario.Value)))));
                    if (cat is null)
                        throw new InvalidOperationException("La categoría no pertenece a esta empresa.");
                    bool catEsServicio = cat.Perecible == false;
                    if (catEsServicio != esServicio)
                    {
                        item.IdGrupo = null;
                        item.IdSubgrupo = null;
                    }
                }

                if (item.IdSubgrupo is > 0 && !await db.Productosubtipos.AnyAsync(s =>
                    s.Idsubtipo == item.IdSubgrupo && s.Idtipoproducto == item.IdGrupo &&
                    (s.Idusuario == null || titulares.Contains(s.Idusuario.Value))))
                    throw new InvalidOperationException("La subcategoría no pertenece a la categoría de esta empresa.");

                entity.TipoProducto = item.IdGrupo;
                entity.Idsubtipo = item.IdSubgrupo;
            }
            entity.Tipocompravena = esServicio ? "S" : "B";
            entity.Inventario = esServicio ? false : item.Inventario;
            entity.SujetoFiscalizacion = esServicio ? false : item.SujetoFiscalizacion;
            entity.UnidadMedida = esServicio
                ? "UNIDAD"
                : (string.IsNullOrWhiteSpace(item.UnidadMedida) ? "UNIDAD" : item.UnidadMedida.Trim().ToUpperInvariant());
            entity.FactorConversionInventario = esServicio || item.FactorConversion <= 0
                ? 1m
                : Math.Round(item.FactorConversion, 4);
            entity.Codigoimpuesto = item.CodigoImpuesto == "2" ? "2" : null;
            entity.Porcentajeimpuesto = entity.Codigoimpuesto == "2" ? item.PorcentajeImpuesto : null;
            entity.Estado = esConsultaPredeterminada || item.Estado != "I";
            await db.SaveChangesAsync();
            item.Id = entity.Codigo;
            item.Descripcion = entity.Nombre ?? item.Descripcion.Trim();
            item.Codigo = entity.CodigoPrincipal ?? string.Empty;
            InventarioService.InvalidarCache();
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar el producto local de la veterinaria {Localidad}.", session.Localidad);
            return false;
        }
    }

    public async Task<bool> EliminarProductoAsync(int codigo)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return false;
        if (codigo <= 0) return false;
        try
        {
            var empresa = await ObtenerEmpresaAsync();
            if (empresa <= 0) return false;
            await using var db = await dbFactory.CreateDbContextAsync();
            var entity = await db.Productos.FirstOrDefaultAsync(x =>
                x.Codigo == codigo && titulares.Contains(x.Idusuario ?? 0)
                && (x.Idempresa == null || x.Idempresa == empresa));
            if (entity is null) return false;
            if (await EsEntidadConsultaPredeterminadaAsync(db, entity))
                return false;

            entity.Estado = false;
            await db.SaveChangesAsync();
            InventarioService.InvalidarCache();
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo desactivar el producto local {Producto}.", codigo);
            return false;
        }
    }
}
