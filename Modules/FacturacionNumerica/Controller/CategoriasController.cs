using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;
using Simetric.Services;

namespace Simetric.Controllers;

[ApiController]
[Authorize]
[Route("api/categorias")]
public class CategoriasController : ControllerBase
{
    private readonly AppDbContext _db;
    private int EmpresaActual => int.TryParse(User.FindFirst("IdEmpresa")?.Value, out var empresa) ? empresa : 0;

    public CategoriasController(AppDbContext db) => _db = db;

    public sealed class CategoriaUpsertDto
    {
        public string? Descripcion { get; set; }
        public bool? Estado { get; set; }
    }

    private Task<int?> GetOwnerIdAsync(int userId, bool backOffice) =>
        EmpresaActual <= 0 || !UsuarioApiControllerBase.UsuarioPermitidoEnToken(User, userId, out var idPermitido)
            ? Task.FromResult<int?>(null)
            : ProductoCatalogoScope.ResolverAsync(_db, idPermitido, backOffice);

    [HttpGet]
    public async Task<ActionResult> GetAll([FromQuery] int userId, [FromQuery] bool incluirInactivos = false, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var query = _db.Productotipos.AsNoTracking().Where(x => x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual);
        if (!incluirInactivos)
            query = query.Where(x => x.Estado == true);

        var data = await query
            .OrderBy(x => x.Descripcion)
            .Select(x => new { IdCategoria = x.Idtipoproducto, x.Descripcion, x.Estado })
            .ToListAsync();

        return Ok(data);
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromQuery] int userId, [FromBody] CategoriaUpsertDto model, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var descripcion = (model.Descripcion ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(descripcion)) return BadRequest("La descripcion de la categoria es obligatoria.");

        var existente = await _db.Productotipos
            .FirstOrDefaultAsync(x => x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual && x.Descripcion != null && x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());

        if (existente is not null)
        {
            existente.Descripcion = descripcion;
            existente.Estado = model.Estado ?? true;
            await _db.SaveChangesAsync();
            return Ok(new { IdCategoria = existente.Idtipoproducto });
        }

        var entity = new Productotipo { Descripcion = descripcion, Estado = model.Estado ?? true, Idempresa = EmpresaActual, Idusuario = ownerId.Value };
        _db.Productotipos.Add(entity);
        await _db.SaveChangesAsync();
        return Ok(new { IdCategoria = entity.Idtipoproducto });
    }

    [HttpPut("{idCategoria:int}")]
    public async Task<ActionResult> Update(int idCategoria, [FromQuery] int userId, [FromBody] CategoriaUpsertDto model, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var descripcion = (model.Descripcion ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(descripcion)) return BadRequest("La descripcion de la categoria es obligatoria.");

        var entity = await _db.Productotipos.FirstOrDefaultAsync(x => x.Idtipoproducto == idCategoria && x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual);
        if (entity is null) return NotFound("La categoria no existe o no tiene permisos.");

        var duplicada = await _db.Productotipos.AnyAsync(x => x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual && x.Idtipoproducto != idCategoria && x.Descripcion != null && x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());
        if (duplicada) return BadRequest("Ya existe una categoria con esa descripcion.");

        entity.Descripcion = descripcion;
        entity.Estado = model.Estado ?? entity.Estado;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("{idCategoria:int}/desactivar")]
    public async Task<ActionResult> Desactivar(int idCategoria, [FromQuery] int userId, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var entity = await _db.Productotipos.FirstOrDefaultAsync(x => x.Idtipoproducto == idCategoria && x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual);
        if (entity is null) return NotFound("La categoria no existe o no tiene permisos.");

        entity.Estado = false;
        await _db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController]
[Authorize]
[Route("api/subcategorias")]
public class SubcategoriasController : ControllerBase
{
    private readonly AppDbContext _db;
    private int EmpresaActual => int.TryParse(User.FindFirst("IdEmpresa")?.Value, out var empresa) ? empresa : 0;

    public SubcategoriasController(AppDbContext db) => _db = db;

    public sealed class SubcategoriaUpsertDto
    {
        public string? Descripcion { get; set; }
        public int? IdCategoria { get; set; }
        public bool? Estado { get; set; }
    }

    private Task<int?> GetOwnerIdAsync(int userId, bool backOffice) =>
        EmpresaActual <= 0 || !UsuarioApiControllerBase.UsuarioPermitidoEnToken(User, userId, out var idPermitido)
            ? Task.FromResult<int?>(null)
            : ProductoCatalogoScope.ResolverAsync(_db, idPermitido, backOffice);

    [HttpGet]
    public async Task<ActionResult> GetAll([FromQuery] int userId, [FromQuery] bool incluirInactivos = false, [FromQuery] int? categoriaId = null, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var query = _db.Productosubtipos.AsNoTracking().Where(x => x.Idusuario == ownerId.Value && (x.IdtipoproductoNavigation.Idempresa == EmpresaActual || x.IdtipoproductoNavigation.Idempresa == null));
        if (!incluirInactivos)
            query = query.Where(x => x.Estado == "A");
        if (categoriaId.HasValue)
            query = query.Where(x => x.Idtipoproducto == categoriaId.Value);

        var data = await query
            .OrderBy(x => x.Descripcion)
            .Select(x => new
            {
                IdSubcategoria = x.Idsubtipo,
                IdCategoria = x.Idtipoproducto,
                CategoriaDescripcion = x.IdtipoproductoNavigation!.Descripcion,
                x.Descripcion,
                Estado = x.Estado == "A"
            })
            .ToListAsync();

        return Ok(data);
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromQuery] int userId, [FromBody] SubcategoriaUpsertDto model, [FromQuery] bool backOffice = false) =>
        await Save(null, userId, model, backOffice);

    [HttpPut("{idSubcategoria:int}")]
    public async Task<ActionResult> Update(int idSubcategoria, [FromQuery] int userId, [FromBody] SubcategoriaUpsertDto model, [FromQuery] bool backOffice = false) =>
        await Save(idSubcategoria, userId, model, backOffice);

    [HttpPut("{idSubcategoria:int}/desactivar")]
    public async Task<ActionResult> Desactivar(int idSubcategoria, [FromQuery] int userId, [FromQuery] bool backOffice = false)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var entity = await _db.Productosubtipos.FirstOrDefaultAsync(x => x.Idsubtipo == idSubcategoria && x.Idusuario == ownerId.Value && (x.IdtipoproductoNavigation.Idempresa == EmpresaActual || x.IdtipoproductoNavigation.Idempresa == null));
        if (entity is null) return NotFound("La subcategoria no existe o no tiene permisos.");

        entity.Estado = "I";
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<ActionResult> Save(int? idSubcategoria, int userId, SubcategoriaUpsertDto model, bool backOffice)
    {
        var ownerId = await GetOwnerIdAsync(userId, backOffice);
        if (ownerId is null) return Unauthorized("SesiÃ³n no vÃ¡lida.");

        var descripcion = (model.Descripcion ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(descripcion)) return BadRequest("La descripcion de la subcategoria es obligatoria.");
        if (!model.IdCategoria.HasValue || model.IdCategoria <= 0) return BadRequest("Debe seleccionar una categoria.");

        var categoriaValida = await _db.Productotipos.AnyAsync(x => x.Idtipoproducto == model.IdCategoria.Value && x.Idusuario == ownerId.Value && x.Idempresa == EmpresaActual && x.Estado == true);
        if (!categoriaValida) return BadRequest("La categoria seleccionada no pertenece a su grupo o estÃ¡ inactiva.");

        var duplicada = await _db.Productosubtipos.AnyAsync(x => x.Idusuario == ownerId.Value && (x.IdtipoproductoNavigation.Idempresa == EmpresaActual || x.IdtipoproductoNavigation.Idempresa == null) && x.Idsubtipo != (idSubcategoria ?? 0) && x.Idtipoproducto == model.IdCategoria.Value && x.Descripcion != null && x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());
        if (duplicada) return BadRequest("Ya existe una subcategoria con esa descripcion para la categoria seleccionada.");

        if (!idSubcategoria.HasValue)
        {
            var entity = new Productosubtipo { Descripcion = descripcion, Idtipoproducto = model.IdCategoria.Value, Estado = model.Estado == false ? "I" : "A", Idusuario = ownerId.Value };
            _db.Productosubtipos.Add(entity);
            await _db.SaveChangesAsync();
            return Ok(new { IdSubcategoria = entity.Idsubtipo });
        }

        var actual = await _db.Productosubtipos.FirstOrDefaultAsync(x => x.Idsubtipo == idSubcategoria.Value && x.Idusuario == ownerId.Value && (x.IdtipoproductoNavigation.Idempresa == EmpresaActual || x.IdtipoproductoNavigation.Idempresa == null));
        if (actual is null) return NotFound("La subcategoria no existe o no tiene permisos.");

        actual.Descripcion = descripcion;
        actual.Idtipoproducto = model.IdCategoria.Value;
        actual.Estado = model.Estado == false ? "I" : "A";
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
