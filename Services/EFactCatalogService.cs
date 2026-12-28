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
    Task<List<ServicioCompartidoDto>> ObtenerConsultasDefaultAsync();
    Task<List<ServicioCompartidoDto>> ObtenerHospitalizacionDefaultAsync();
    Task GuardarTarifaCompartidaAsync(int codigo, decimal? precio);
    Task OcultarServicioCompartidoAsync(int codigo);
    Task<List<CatalogoOperativoDto>> ObtenerCategoriasAsync();
    Task<List<CatalogoOperativoDto>> ObtenerSubcategoriasAsync();
    Task<List<CatalogoOperativoDto>> ObtenerProductosAsync();
    Task<List<string>> ObtenerProductosTransfusionAsync();
    Task<List<TarifaIvaDto>> ObtenerTarifasIvaAsync();
    Task<bool> GuardarCategoriaAsync(CatalogoOperativoDto item);
    Task<bool> GuardarSubcategoriaAsync(CatalogoOperativoDto item);
    Task<(bool ok, string mensaje)> EliminarCategoriaAsync(int id);
    Task<(bool ok, string mensaje)> EliminarSubcategoriaAsync(int id);
    Task<bool> GuardarProductoAsync(CatalogoOperativoDto item);
    Task<bool> EliminarProductoAsync(int codigo);
    /// <summary>Registro activo de la empresa con exactamente el mismo nombre (excluyendo <paramref name="idExcluir"/>), o null.</summary>
    Task<CatalogoOperativoDto?> ObtenerProductoConMismoNombreAsync(string descripcion, int idExcluir = 0);
}

public sealed record ServicioCompartidoDto(int Codigo, string Nombre, string? CodigoPrincipal, decimal? Precio,
    string? CodigoImpuesto, string? PorcentajeImpuesto, int? IdGrupo, string? Grupo, int? IdSubgrupo, string? Subgrupo);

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
        var servicios = TarifasServicio.CatalogoGeneral(db).Where(p => p.Estado != false &&
            (p.Idempresa == null || p.Idempresa != empresa) &&
            !db.ServiciosPreciosEmpresa.Any(t => t.IdEmpresa == empresa && t.CodigoProducto == p.Codigo && t.Oculto));
        return (empresa, servicios);
    }

    private static readonly (int Codigo, string Nombre, decimal PrecioDefault)[] ConsultasPredeterminadas =
    [
        (-1001, "CONSULTA DE PLANTA", 30.00m),
        (-1002, "CONSULTA ESPECIALISTA DE LLAMADA", 50.00m),
        (-1003, "PROCEDIMIENTO", 5.00m),
        (-1004, "CONSULTA EN LINEA", 5.00m),
        (-1005, "CONSULTA A DOMICILIO", 10.00m),
        (CodigoControlRevisionDefault, NombreControlRevisionDefault, PrecioControlRevisionDefault)
    ];

    public const int CodigoControlRevisionDefault = -1008;
    public const string NombreControlRevisionDefault = "CONTROL / REVISION";
    public const decimal PrecioControlRevisionDefault = 0.00m;

    public const int CodigoHospitalizacionDefault = -1006;
    public const string NombreHospitalizacionDefault = "HOSPITALIZACION (POR DIA)";
    public const decimal PrecioHospitalizacionDefault = 10.00m;

    public const int CodigoRecuperacionDefault = -1007;
    public const string NombreRecuperacionDefault = "RECUPERACION (POR HORA)";
    public const decimal PrecioRecuperacionDefault = 0.00m;

    /// <summary>Precio que rige cuando la empresa no configuró uno propio.</summary>
    public static decimal PrecioInicial(int codigo) => codigo switch
    {
        CodigoHospitalizacionDefault => PrecioHospitalizacionDefault,
        CodigoRecuperacionDefault => PrecioRecuperacionDefault,
        _ => ConsultasPredeterminadas.FirstOrDefault(c => c.Codigo == codigo).PrecioDefault
    };

    public async Task<List<ServicioCompartidoDto>> ObtenerHospitalizacionDefaultAsync()
    {
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];

        var precios = (await clinica.QueryAsync<(string Nombre, decimal Precio)>(
            """
            SELECT NombreConsulta AS Nombre, Precio
            FROM dbo.CONSULTA_PRECIO_EMPRESA
            WHERE IdEmpresa = @Empresa
              AND UPPER(LTRIM(RTRIM(NombreConsulta))) IN (@NombreHosp, @NombreRec);
            """,
            new
            {
                Empresa = empresa,
                NombreHosp = NombreHospitalizacionDefault,
                NombreRec = NombreRecuperacionDefault
            }))
            .ToDictionary(x => x.Nombre.Trim(), x => x.Precio, StringComparer.OrdinalIgnoreCase);

        var precioHosp = precios.TryGetValue(NombreHospitalizacionDefault, out var ph) ? ph : PrecioHospitalizacionDefault;
        var precioRec = precios.TryGetValue(NombreRecuperacionDefault, out var pr) ? pr : PrecioRecuperacionDefault;
        return
        [
            new ServicioCompartidoDto(
                CodigoHospitalizacionDefault,
                NombreHospitalizacionDefault,
                "HOSP-DIA",
                precioHosp,
                "2",
                "0",
                null,
                "Hospitalización",
                null,
                "Por día"),
            new ServicioCompartidoDto(
                CodigoRecuperacionDefault,
                NombreRecuperacionDefault,
                "RECUP-HR",
                precioRec,
                "2",
                "0",
                null,
                "Recuperación",
                null,
                "Por hora")
        ];
    }

    public Task<List<ServicioCompartidoDto>> ObtenerServiciosCompartidosAsync()
        => Task.FromResult(new List<ServicioCompartidoDto>());

    public async Task<List<ServicioCompartidoDto>> ObtenerConsultasDefaultAsync()
    {
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];
        await using var db = await dbFactory.CreateDbContextAsync();

        var propios = await db.Productos.AsNoTracking()
            .Where(p => p.Idempresa == empresa && p.Estado != false && p.Nombre != null &&
                (p.Tipocompravena == "S" || p.Tipocompravena == "SERVICIO"))
            .Select(p => p.Nombre!.Trim().ToUpper())
            .ToListAsync();
        var propiosSet = new HashSet<string>(propios, StringComparer.OrdinalIgnoreCase);

        var preciosEmpresa = (await clinica.QueryAsync<(string Nombre, decimal Precio)>(
            "SELECT NombreConsulta AS Nombre, Precio FROM dbo.CONSULTA_PRECIO_EMPRESA WHERE IdEmpresa = @Empresa;",
            new { Empresa = empresa }))
            .ToDictionary(x => x.Nombre.Trim(), x => x.Precio, StringComparer.OrdinalIgnoreCase);

        var catServicios = await db.Productotipos.AsNoTracking()
            .Where(c => c.Estado != false && c.Descripcion == "Servicios")
            .Select(c => new { c.Idtipoproducto, c.Descripcion })
            .FirstOrDefaultAsync();
        var subConsultas = catServicios is null ? null : await db.Productosubtipos.AsNoTracking()
            .Where(s => s.Estado != "I" && s.Idtipoproducto == catServicios.Idtipoproducto &&
                (s.Descripcion != null && (s.Descripcion == "Consultas" || s.Descripcion.StartsWith("CONSULTA"))))
            .Select(s => new { s.Idsubtipo, s.Descripcion })
            .FirstOrDefaultAsync();

        var lista = new List<ServicioCompartidoDto>();
        foreach (var c in ConsultasPredeterminadas)
        {
            var precio = preciosEmpresa.TryGetValue(c.Nombre, out var pEmp) ? pEmp : c.PrecioDefault;
            lista.Add(new ServicioCompartidoDto(
                c.Codigo, c.Nombre, "CONS", precio, "2", "15",
                catServicios?.Idtipoproducto, catServicios?.Descripcion ?? "Servicios",
                subConsultas?.Idsubtipo, subConsultas?.Descripcion ?? "Consultas"));
        }
        return lista;
    }

    public async Task OcultarServicioCompartidoAsync(int codigo)
    {
        if (session.TipoUser != 1)
            throw new InvalidOperationException("Se requiere permiso para ocultar servicios de la empresa.");
        await using var db = await dbFactory.CreateDbContextAsync();
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0)
            throw new InvalidOperationException("Se requiere acceso al catálogo de la empresa.");
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            MERGE dbo.SERVICIO_PRECIO_EMPRESA WITH (HOLDLOCK) AS destino
            USING (SELECT {empresa} AS empresa, {codigo} AS producto) AS origen
            ON destino.IdEmpresa = origen.empresa AND destino.CodigoProducto = origen.producto
            WHEN MATCHED THEN UPDATE SET Oculto = 1
            WHEN NOT MATCHED THEN INSERT (IdEmpresa, CodigoProducto, Precio, Oculto)
                VALUES (origen.empresa, origen.producto, 0, 1);
            """);
    }

    public async Task GuardarTarifaCompartidaAsync(int codigo, decimal? precio)
    {
        if (session.TipoUser != 1)
            throw new InvalidOperationException("Se requiere permiso para editar el precio de la empresa.");
        if (precio is < 0 or > 99999999.99m || (precio.HasValue && decimal.Round(precio.Value, 2) != precio))
            throw new InvalidOperationException("Ingrese un precio válido con hasta dos decimales.");
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0)
            throw new InvalidOperationException("Se requiere acceso al catálogo de la empresa.");

        string nombreConsulta;
        if (codigo == CodigoHospitalizacionDefault)
        {
            nombreConsulta = NombreHospitalizacionDefault;
        }
        else if (codigo == CodigoRecuperacionDefault)
        {
            nombreConsulta = NombreRecuperacionDefault;
        }
        else
        {
            var consulta = ConsultasPredeterminadas.FirstOrDefault(c => c.Codigo == codigo);
            nombreConsulta = consulta.Nombre;
        }
        await using var db = await dbFactory.CreateDbContextAsync();
        if (string.IsNullOrWhiteSpace(nombreConsulta))
        {
            var prod = await db.Productos.FirstOrDefaultAsync(p => p.Codigo == codigo && p.Idempresa == empresa)
                ?? throw new InvalidOperationException("El servicio de consulta seleccionado no es válido.");
            nombreConsulta = (prod.Nombre ?? string.Empty).Trim().ToUpperInvariant();
            if (precio is decimal valorProd)
            {
                prod.ValorUnitario = valorProd;
                await db.SaveChangesAsync();
            }
        }

        if (precio is decimal valor)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                MERGE dbo.CONSULTA_PRECIO_EMPRESA WITH (HOLDLOCK) AS destino
                USING (SELECT {empresa} AS empresa, {nombreConsulta} AS nombre, {valor} AS precio) AS origen
                ON destino.IdEmpresa = origen.empresa AND destino.NombreConsulta = origen.nombre
                WHEN MATCHED THEN UPDATE SET Precio = origen.precio, FechaActualizacion = GETUTCDATE()
                WHEN NOT MATCHED THEN INSERT (IdEmpresa, NombreConsulta, Precio)
                    VALUES (origen.empresa, origen.nombre, origen.precio);
                """);
        }
        else
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM dbo.CONSULTA_PRECIO_EMPRESA
                WHERE IdEmpresa = {empresa} AND NombreConsulta = {nombreConsulta};
                """);
        }
    }

    private Task<int> ObtenerEmpresaAsync() => clinica.QueryFirstOrDefaultAsync<int>(
        AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = session.IdUser });

    public static readonly HashSet<string> TiposConsultaPredeterminados = new(StringComparer.OrdinalIgnoreCase)
    {
        "CONSULTA DE PLANTA",
        "CONSULTA ESPECIALISTA DE LLAMADA",
        "PROCEDIMIENTO",
        "CONSULTA EN LINEA",
        "CONSULTA A DOMICILIO",
        "CONTROL / REVISION"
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
        await AsegurarCategoriaCirugiasAsync(db, (int)empresa, (int)usuario);
        await AsegurarCategoriaPeluqueriaAsync(db, (int)empresa, (int)usuario);
        var categorias = await db.Productotipos.AsNoTracking()
            .Where(x => x.Estado != false &&
                x.Idempresa == empresa &&
                (x.Descripcion != CategoriaTransfusiones || x.Idusuario == usuario))
            .OrderBy(x => x.Descripcion)
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Idtipoproducto,
                PuedeEditar = true,
                Descripcion = x.Descripcion ?? string.Empty,
                Tipo = x.Perecible == false ? "S" : "B",
                Estado = x.Estado == false ? "I" : "A"
            })
            .ToListAsync();

        // Cirugías y Peluquería se crean arriba, así que contar categorías no dice si la empresa es nueva.
        // Laboratorio solo llega con la copia y no se puede eliminar: si falta, aún no tiene las del sistema.
        if (!categorias.Any(c => EsCategoriaLaboratorio(c.Descripcion)) && empresa != 1000001 && !await db.Productotipos.AnyAsync(x => x.Idempresa == empresa && x.Estado == false))
        {
            await ClonarCategoriasBaseAsync(db, (int)empresa, (int)usuario);
            categorias = await db.Productotipos.AsNoTracking()
                .Where(x => x.Estado != false &&
                    x.Idempresa == empresa &&
                    (x.Descripcion != CategoriaTransfusiones || x.Idusuario == usuario))
                .OrderBy(x => x.Descripcion)
                .Select(x => new CatalogoOperativoDto
                {
                    Id = x.Idtipoproducto,
                    PuedeEditar = true,
                    Descripcion = x.Descripcion ?? string.Empty,
                    Tipo = x.Perecible == false ? "S" : "B",
                    Estado = x.Estado == false ? "I" : "A"
                })
                .ToListAsync();
        }

        return categorias
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Id,
                PuedeEditar = !CategoriasSistema.EsCategoria(x.Descripcion),
                Descripcion = FormatearNombreCatalogo(x.Descripcion),
                Tipo = x.Tipo,
                Estado = x.Estado
            })
            .ToList();
    }

    private static bool EsCategoriaCirugias(string? descripcion)
    {
        var d = (descripcion ?? string.Empty).Trim();
        return d.Equals("Cirugías", StringComparison.OrdinalIgnoreCase)
            || d.Equals("Cirugias", StringComparison.OrdinalIgnoreCase)
            || d.Equals("Cirugía", StringComparison.OrdinalIgnoreCase)
            || d.Equals("Cirugia", StringComparison.OrdinalIgnoreCase);
    }

    private async Task AsegurarCategoriaCirugiasAsync(AppDbContext db, int empresa, int usuario)
    {
        if (empresa <= 0) return;
        var catCirugia = await db.Productotipos
            .FirstOrDefaultAsync(t => t.Idempresa == empresa
                && t.Descripcion != null
                && (t.Descripcion == "Cirugías" || t.Descripcion == "Cirugias"
                    || t.Descripcion == "Cirugía y Quirófano" || t.Descripcion == "Cirugia y Quirofano"));

        bool cambios = false;
        if (catCirugia is null)
        {
            catCirugia = new Productotipo
            {
                Descripcion = "Cirugías",
                Perecible = false,
                Estado = true,
                Idempresa = empresa,
                Idusuario = usuario > 0 ? usuario : null
            };
            db.Productotipos.Add(catCirugia);
            await db.SaveChangesAsync();
        }
        else
        {
            if (!EsCategoriaCirugias(catCirugia.Descripcion))
            {
                catCirugia.Descripcion = "Cirugías";
                cambios = true;
            }
            if (catCirugia.Perecible != false)
            {
                catCirugia.Perecible = false;
                cambios = true;
            }
            if (catCirugia.Estado == false)
            {
                catCirugia.Estado = true;
                cambios = true;
            }
            if (cambios)
                await db.SaveChangesAsync();
        }

        var tieneSub = await db.Productosubtipos
            .AnyAsync(s => s.Idtipoproducto == catCirugia.Idtipoproducto && s.Estado != "I");
        if (!tieneSub)
        {
            db.Productosubtipos.Add(new Productosubtipo
            {
                Idtipoproducto = catCirugia.Idtipoproducto,
                Descripcion = "Cirugías Generales",
                Estado = "A",
                Idusuario = catCirugia.Idusuario ?? (usuario > 0 ? usuario : null)
            });
            await db.SaveChangesAsync();
        }
    }

    private static readonly string[] SubcategoriasPeluqueriaProtegidas =
    [
        "Baño",
        "Corte",
        "Uñas y oídos",
        "Deslanado y cepillado",
        "Spa e higiene",
        "Paquetes completos",
        "Extras y adicionales"
    ];

    public static bool EsCategoriaPeluqueria(string? descripcion)
    {
        var d = (descripcion ?? string.Empty).Trim();
        return d.Equals("Peluquería", StringComparison.OrdinalIgnoreCase)
            || d.Equals("Peluqueria", StringComparison.OrdinalIgnoreCase);
    }

    private async Task AsegurarCategoriaPeluqueriaAsync(AppDbContext db, int empresa, int usuario)
    {
        if (empresa <= 0) return;
        var catPel = await db.Productotipos
            .FirstOrDefaultAsync(t => t.Idempresa == empresa
                && t.Descripcion != null
                && (t.Descripcion == "Peluquería" || t.Descripcion == "Peluqueria"));

        if (catPel is null)
        {
            catPel = new Productotipo
            {
                Descripcion = "Peluquería",
                Perecible = false,
                Estado = true,
                Idempresa = empresa,
                Idusuario = usuario > 0 ? usuario : null
            };
            db.Productotipos.Add(catPel);
            await db.SaveChangesAsync();
        }
        else
        {
            bool cambios = false;
            if (catPel.Perecible != false)
            {
                catPel.Perecible = false;
                cambios = true;
            }
            if (catPel.Estado == false)
            {
                catPel.Estado = true;
                cambios = true;
            }
            if (cambios)
                await db.SaveChangesAsync();
        }

        var existentes = await db.Productosubtipos
            .Where(s => s.Idtipoproducto == catPel.Idtipoproducto)
            .ToListAsync();

        bool cambiosSub = false;
        foreach (var nombre in SubcategoriasPeluqueriaProtegidas)
        {
            var match = existentes.FirstOrDefault(e => CategoriasSistema.MismoNombre(e.Descripcion, nombre));
            if (match is null)
            {
                db.Productosubtipos.Add(new Productosubtipo
                {
                    Idtipoproducto = catPel.Idtipoproducto,
                    Descripcion = nombre,
                    Estado = "A",
                    Idusuario = catPel.Idusuario ?? (usuario > 0 ? usuario : null)
                });
                cambiosSub = true;
            }
            else if (match.Estado == "I")
            {
                match.Estado = "A";
                cambiosSub = true;
            }
        }
        if (cambiosSub)
            await db.SaveChangesAsync();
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
        var subcategorias = await db.Productosubtipos.AsNoTracking()
            .Where(x => x.Estado != "I" &&
                x.IdtipoproductoNavigation.Estado != false &&
                x.IdtipoproductoNavigation.Idempresa == empresa)
            .OrderBy(x => x.Descripcion)
            .Select(x => new CatalogoOperativoDto
            {
                Id = x.Idsubtipo,
                PuedeEditar = true,
                Descripcion = x.Descripcion ?? string.Empty,
                IdGrupo = x.Idtipoproducto,
                Grupo = x.IdtipoproductoNavigation.Descripcion ?? string.Empty,
                Estado = x.Estado == "I" ? "I" : "A"
            })
            .ToListAsync();

        foreach (var s in subcategorias)
        {
            s.PuedeEditar = !CategoriasSistema.EsSubcategoria(s.Grupo, s.Descripcion);
            s.Descripcion = FormatearNombreCatalogo(s.Descripcion);
            s.Grupo = FormatearNombreCatalogo(s.Grupo);
        }

        return subcategorias;
    }

    private static string FormatearNombreCatalogo(string? texto)
    {
        var t = (texto ?? string.Empty).Trim();
        if (t.Length == 0) return string.Empty;
        bool tieneMayus = t.Any(char.IsUpper);
        bool tieneMinus = t.Any(char.IsLower);
        if (tieneMayus && tieneMinus) return t;
        return char.ToUpperInvariant(t[0]) + t[1..].ToLowerInvariant();
    }

    private static async Task ClonarCategoriasBaseAsync(AppDbContext db, int empresa, int usuario)
    {
        // Solo se copian las del sistema: las que cree la empresa base son suyas y no pasan a las demás.
        var baseTipos = (await db.Productotipos.AsNoTracking()
            .Where(x => x.Estado != false && x.Idempresa == 1000001 && x.Descripcion != CategoriaTransfusiones)
            .ToListAsync()).Where(x => CategoriasSistema.EsCategoria(x.Descripcion)).ToList();
        if (baseTipos.Count == 0) return;

        var baseIds = baseTipos.Select(x => x.Idtipoproducto).ToList();
        var baseSubs = await db.Productosubtipos.AsNoTracking()
            .Where(x => x.Estado != "I" && baseIds.Contains(x.Idtipoproducto))
            .ToListAsync();

        var existentes = await db.Productotipos.AsNoTracking()
            .Where(x => x.Idempresa == empresa && x.Descripcion != null)
            .Select(x => x.Descripcion!.Trim().ToUpper())
            .ToListAsync();
        var existentesSet = new HashSet<string>(existentes, StringComparer.OrdinalIgnoreCase);

        var mapaTipos = new Dictionary<int, Productotipo>();
        foreach (var src in baseTipos)
        {
            var descNorm = (src.Descripcion ?? string.Empty).Trim().ToUpperInvariant();
            if (existentesSet.Contains(descNorm)) continue;

            var nuevo = new Productotipo
            {
                Descripcion = src.Descripcion,
                Perecible = src.Perecible,
                Estado = src.Estado,
                Idempresa = empresa,
                Idusuario = usuario
            };
            db.Productotipos.Add(nuevo);
            mapaTipos[src.Idtipoproducto] = nuevo;
        }
        await db.SaveChangesAsync();

        foreach (var sub in baseSubs)
        {
            if (!mapaTipos.TryGetValue(sub.Idtipoproducto, out var parent)) continue;
            if (!CategoriasSistema.EsSubcategoria(parent.Descripcion, sub.Descripcion)) continue;
            db.Productosubtipos.Add(new Productosubtipo
            {
                Idtipoproducto = parent.Idtipoproducto,
                Descripcion = sub.Descripcion,
                Estado = sub.Estado,
                Idusuario = usuario
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Categorías cuyos servicios se pueden mandar a un laboratorio externo.</summary>
    public static bool EsCategoriaExamen(string? categoria) =>
        EsCategoriaLaboratorio(categoria) || EsCategoriaImagen(categoria);
    public static bool EsCategoriaLaboratorio(string? categoria) =>
        (categoria ?? "").Trim().Equals("LABORATORIO", StringComparison.OrdinalIgnoreCase);
    public static bool EsCategoriaImagen(string? categoria) =>
        (categoria ?? "").Trim().StartsWith("IMAGENOLOG", StringComparison.OrdinalIgnoreCase);

    public async Task<List<CatalogoOperativoDto>> ObtenerProductosAsync()
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion)) return [];
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return [];
        var usuario = UsuarioFacturacion;
        await using var db = await dbFactory.CreateDbContextAsync();
        var categorias = db.Productotipos.Where(c => c.Estado != false);
        var subcategorias = db.Productosubtipos.Where(s => s.Estado != "I" && categorias.Any(c => c.Idtipoproducto == s.Idtipoproducto));
        var existenciasEmpresa = await db.EContaxInventarioExistencias.AsNoTracking()
            .Where(e => e.IdEmpresa == empresa && (e.StockActual > 0 || e.CostoPromedio > 0))
            .Select(e => new { e.CodigoProducto, e.StockActual, e.CostoPromedio })
            .ToListAsync();
        var costoPorProducto = existenciasEmpresa
            .GroupBy(e => e.CodigoProducto)
            .ToDictionary(g => g.Key, g =>
            {
                var conStock = g.Where(x => x.StockActual > 0).ToList();
                if (conStock.Count > 0)
                {
                    var totalStk = conStock.Sum(x => x.StockActual);
                    return totalStk > 0 ? Math.Round(conStock.Sum(x => x.StockActual * x.CostoPromedio) / totalStk, 4) : 0m;
                }
                return g.Max(x => x.CostoPromedio);
            });

        var lista = await db.Productos.AsNoTracking()
                .Where(x => (x.Idempresa == empresa ||
                (x.Idempresa == null && x.Idusuario != null && titulares.Contains(x.Idusuario.Value))) &&
                (x.Nombre == null || !TiposConsultaPredeterminados.Contains(x.Nombre.Trim())) &&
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
                PrecioAutomatico = x.PrecioAutomatico,
                PorcentajeGanancia = x.PorcentajeGanancia,
                CostoServicio = x.CostoServicio,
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

        foreach (var item in lista)
        {
            if (item.EsServicio)
                item.CostoPromedio = EsCategoriaExamen(item.Grupo) ? item.CostoServicio ?? 0m : 0m;
            else if (costoPorProducto.TryGetValue(item.Id, out var costoBase) && costoBase > 0)
            {
                var factor = item.FactorConversion > 0 ? item.FactorConversion : 1m;
                item.CostoPromedio = Math.Round(costoBase * factor, 4);
            }
        }
        return lista;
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

            // Evita una segunda "Laboratorio", "Vacunación"…: los módulos no sabrían cuál usar.
            if (CategoriasSistema.EsCategoria(descripcion) &&
                (await db.Productotipos.AsNoTracking().Where(x => x.Idempresa == empresa && x.Idtipoproducto != item.Id && x.Estado != false)
                    .Select(x => x.Descripcion).ToListAsync()).Any(x => CategoriasSistema.MismoNombre(x, descripcion)))
                throw new InvalidOperationException("Ya existe esa categoría del sistema.");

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

    public async Task<(bool ok, string mensaje)> EliminarCategoriaAsync(int id)
    {
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return (false, "No se pudo identificar la empresa.");
        await using var db = await dbFactory.CreateDbContextAsync();

        var cat = await db.Productotipos.FirstOrDefaultAsync(x => x.Idtipoproducto == id && x.Idempresa == empresa);
        if (cat == null)
            return (false, "Categoría no encontrada.");

        if (CategoriasSistema.EsCategoria(cat.Descripcion))
            return (false, "No se pueden eliminar las categorías predeterminadas del sistema.");

        var tieneProductos = await db.Productos.AsNoTracking()
            .AnyAsync(p => p.Estado != false && p.IdsubtipoNavigation != null && p.IdsubtipoNavigation.Idtipoproducto == id);
        if (tieneProductos)
            return (false, "No se puede eliminar la categoría porque tiene productos o servicios asociados.");

        var subs = await db.Productosubtipos.Where(s => s.Idtipoproducto == id).ToListAsync();
        if (subs.Count > 0)
            db.Productosubtipos.RemoveRange(subs);

        db.Productotipos.Remove(cat);
        await db.SaveChangesAsync();
        return (true, "Categoría eliminada.");
    }

    public async Task<(bool ok, string mensaje)> EliminarSubcategoriaAsync(int id)
    {
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return (false, "No se pudo identificar la empresa.");
        await using var db = await dbFactory.CreateDbContextAsync();

        var sub = await db.Productosubtipos
            .Include(x => x.IdtipoproductoNavigation)
            .FirstOrDefaultAsync(x => x.Idsubtipo == id && x.IdtipoproductoNavigation.Idempresa == empresa);
        if (sub == null)
            return (false, "Subcategoría no encontrada.");
        if (CategoriasSistema.EsSubcategoria(sub.IdtipoproductoNavigation.Descripcion, sub.Descripcion))
            return (false, "No se pueden eliminar las subcategorías predeterminadas del sistema.");

        var tieneProductos = await db.Productos.AsNoTracking()
            .AnyAsync(p => p.Estado != false && p.Idsubtipo == id);
        if (tieneProductos)
            return (false, "No se puede eliminar la subcategoría porque tiene productos o servicios asociados.");

        db.Productosubtipos.Remove(sub);
        await db.SaveChangesAsync();
        return (true, "Subcategoría eliminada.");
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

            var nombreCategoria = await db.Productotipos.AsNoTracking().Where(x => x.Idtipoproducto == item.IdGrupo.Value)
                .Select(x => x.Descripcion).FirstOrDefaultAsync();
            if (CategoriasSistema.EsSubcategoria(nombreCategoria, item.Descripcion) &&
                (await db.Productosubtipos.AsNoTracking().Where(x => x.Idtipoproducto == item.IdGrupo.Value && x.Idsubtipo != item.Id && x.Estado != "I")
                    .Select(x => x.Descripcion).ToListAsync()).Any(x => CategoriasSistema.MismoNombre(x, item.Descripcion)))
                throw new InvalidOperationException("Ya existe esa subcategoría del sistema.");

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
            int? codigoCompartidoAClonar = null;
            if (item.Id > 0)
            {
                var propio = await db.Productos.FirstOrDefaultAsync(x =>
                    x.Codigo == item.Id && titulares.Contains(x.Idusuario ?? 0)
                    && (x.Idempresa == null || x.Idempresa == empresa));
                if (propio is not null)
                {
                    entity = propio;
                    esConsultaPredeterminada = await EsEntidadConsultaPredeterminadaAsync(db, entity);
                }
                else if (await TarifasServicio.CatalogoGeneral(db).AnyAsync(s => s.Codigo == item.Id && (s.Idempresa == null || s.Idempresa != empresa)))
                {
                    codigoCompartidoAClonar = item.Id;
                    entity = new Producto { Idusuario = UsuarioFacturacion, Idempresa = empresa, ServicioPredeterminado = false };
                    db.Productos.Add(entity);
                }
                else
                {
                    throw new InvalidOperationException("El producto no pertenece a esta veterinaria.");
                }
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
            bool esServicio = esConsultaPredeterminada
                || item.Tipo == "S"
                || string.Equals(item.Tipo, "SERVICIO", StringComparison.OrdinalIgnoreCase);

            bool esSubcategoriaSoloProducto = false;
            if (!esConsultaPredeterminada && item.IdSubgrupo is > 0)
            {
                var sub = await db.Productosubtipos.AsNoTracking().FirstOrDefaultAsync(s =>
                    s.Idsubtipo == item.IdSubgrupo && s.Idtipoproducto == item.IdGrupo);
                if (sub is null)
                    throw new InvalidOperationException("La subcategoría no pertenece a la categoría seleccionada.");
                esSubcategoriaSoloProducto = EsSubcategoriaProtegida(sub.Descripcion);
                if (esSubcategoriaSoloProducto)
                    esServicio = false;
            }

            // Laboratorio e imagenología pueden enviarse a terceros: tienen costo propio, sin inventario.
            var admiteCosto = esServicio && item.IdGrupo is > 0 && EsCategoriaExamen(await db.Productotipos.AsNoTracking()
                .Where(c => c.Idtipoproducto == item.IdGrupo.Value).Select(c => c.Descripcion).FirstOrDefaultAsync());
            if (admiteCosto && item.CostoServicio is < 0m or > 99999999.99m)
                throw new InvalidOperationException("Ingrese un costo válido.");
            entity.CostoServicio = !admiteCosto ? 0m
                : item.CostoServicio is decimal costoIngresado ? Math.Round(costoIngresado, 2, MidpointRounding.AwayFromZero)
                : entity.CostoServicio;

            entity.PrecioAutomatico = (!esServicio || admiteCosto) && item.PrecioAutomatico;
            entity.PorcentajeGanancia = entity.PrecioAutomatico
                ? Math.Max(0m, Math.Round(item.PorcentajeGanancia ?? 0m, 4))
                : null;

            decimal? precioFinal = item.Precio;
            if (entity.PrecioAutomatico && admiteCosto && entity.CostoServicio > 0m)
            {
                precioFinal = Math.Round(entity.CostoServicio * (1m + (entity.PorcentajeGanancia ?? 0m) / 100m), 2, MidpointRounding.AwayFromZero);
                item.Precio = precioFinal;
            }
            else if (entity.PrecioAutomatico && !esServicio && entity.Codigo > 0)
            {
                var existencias = await db.EContaxInventarioExistencias.AsNoTracking()
                    .Where(e => e.IdEmpresa == empresa && e.CodigoProducto == entity.Codigo && (e.StockActual > 0 || e.CostoPromedio > 0))
                    .Select(e => new { e.StockActual, e.CostoPromedio })
                    .ToListAsync();
                decimal costoBase = 0m;
                var conStock = existencias.Where(e => e.StockActual > 0).ToList();
                if (conStock.Count > 0)
                {
                    var totalStk = conStock.Sum(e => e.StockActual);
                    if (totalStk > 0) costoBase = conStock.Sum(e => e.StockActual * e.CostoPromedio) / totalStk;
                }
                else if (existencias.Count > 0)
                {
                    costoBase = existencias.Max(e => e.CostoPromedio);
                }

                if (costoBase > 0)
                {
                    var factor = item.FactorConversion > 0 ? item.FactorConversion : 1m;
                    var costoVenta = costoBase * factor;
                    item.CostoPromedio = Math.Round(costoVenta, 4);
                    precioFinal = Math.Round(costoVenta * (1m + (entity.PorcentajeGanancia ?? 0m) / 100m), 2, MidpointRounding.AwayFromZero);
                    item.Precio = precioFinal;
                }
            }

            entity.ValorUnitario = precioFinal;
            entity.Precio2 = item.Precio2;
            entity.Precio3 = item.Precio3;

            if (!esConsultaPredeterminada)
            {
                if (item.IdGrupo.HasValue && item.IdGrupo.Value > 0)
                {
                    var cat = await db.Productotipos.AsNoTracking().FirstOrDefaultAsync(c =>
                        c.Idtipoproducto == item.IdGrupo.Value && c.Estado != false);
                    if (cat is null)
                        throw new InvalidOperationException("La categoría seleccionada no existe o está inactiva.");
                    bool catEsServicio = cat.Perecible == false;
                    if (catEsServicio != esServicio && !esSubcategoriaSoloProducto)
                    {
                        item.IdGrupo = null;
                        item.IdSubgrupo = null;
                    }
                }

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

            // Nombres únicos: no puede haber dos productos/servicios activos de la empresa con el mismo nombre.
            if (!esConsultaPredeterminada && entity.Estado == true && !string.IsNullOrWhiteSpace(entity.Nombre))
            {
                var repetido = await BuscarMismoNombreAsync(db, entity.Nombre, empresa, titulares,
                    entity.Codigo, codigoCompartidoAClonar ?? 0);
                if (repetido is not null)
                {
                    logger.LogWarning("Se rechazó guardar '{Nombre}': ya existe el producto {Codigo} con el mismo nombre.", entity.Nombre, repetido.Codigo);
                    return false;
                }
            }

            await db.SaveChangesAsync();
            if (codigoCompartidoAClonar.HasValue)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    MERGE dbo.SERVICIO_PRECIO_EMPRESA WITH (HOLDLOCK) AS destino
                    USING (SELECT {empresa} AS empresa, {codigoCompartidoAClonar.Value} AS producto) AS origen
                    ON destino.IdEmpresa = origen.empresa AND destino.CodigoProducto = origen.producto
                    WHEN MATCHED THEN UPDATE SET Oculto = 1
                    WHEN NOT MATCHED THEN INSERT (IdEmpresa, CodigoProducto, Precio, Oculto)
                        VALUES (origen.empresa, origen.producto, 0, 1);
                    """);
            }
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

    public async Task<CatalogoOperativoDto?> ObtenerProductoConMismoNombreAsync(string descripcion, int idExcluir = 0)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(clinica, session);
        if (!titulares.Contains(UsuarioFacturacion) || string.IsNullOrWhiteSpace(descripcion)) return null;
        var empresa = await ObtenerEmpresaAsync();
        if (empresa <= 0) return null;
        var nombre = NormalizarNombreProducto(descripcion);
        await using var db = await dbFactory.CreateDbContextAsync();
        var repetido = await BuscarMismoNombreAsync(db, nombre, empresa, titulares, idExcluir, 0);
        return repetido is null ? null : new CatalogoOperativoDto
        {
            Id = repetido.Codigo,
            Descripcion = repetido.Nombre ?? string.Empty,
            Codigo = repetido.CodigoPrincipal ?? string.Empty,
            Tipo = (repetido.Tipocompravena == "S" || repetido.Tipocompravena == "SERVICIO") ? "S" : "B"
        };
    }

    /// <summary>Mismo formato con el que GuardarProductoAsync guarda el nombre (espacios simples, mayúsculas es-EC).</summary>
    private static string NormalizarNombreProducto(string descripcion) =>
        string.Join(" ", descripcion.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToUpper(System.Globalization.CultureInfo.GetCultureInfo("es-EC"));

    // Misma visibilidad que ObtenerProductosAsync: los productos de "Transfusiones sanguíneas" son
    // copias por sucursal (cada cuenta de facturación ve solo los suyos), así que solo chocan con
    // los de la propia sucursal.
    private Task<Producto?> BuscarMismoNombreAsync(AppDbContext db, string nombre, int empresa, int[] titulares,
        int codigoExcluir, int codigoCompartidoExcluir)
    {
        var usuario = UsuarioFacturacion;
        return db.Productos.AsNoTracking()
            .Where(x => x.Estado != false && x.Nombre == nombre &&
                x.Codigo != codigoExcluir && x.Codigo != codigoCompartidoExcluir &&
                (x.Idempresa == empresa ||
                 (x.Idempresa == null && x.Idusuario != null && titulares.Contains(x.Idusuario.Value))) &&
                (x.TipoProductoNavigation == null ||
                 x.TipoProductoNavigation.Descripcion != CategoriaTransfusiones || x.Idusuario == usuario))
            .FirstOrDefaultAsync();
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
