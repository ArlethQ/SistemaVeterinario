using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services
{
    public class ProductCategoryService
    {
        private readonly IDbContextFactory<AppDbContext> _dbFactory;

        public ProductCategoryService(IDbContextFactory<AppDbContext> dbFactory)
        {
            _dbFactory = dbFactory;
        }

        private static async Task<int> GetOwnerIdAsync(AppDbContext context, int idUsuario, bool backOffice) =>
            await ProductoCatalogoScope.ResolverAsync(context, idUsuario, backOffice)
            ?? throw new InvalidOperationException("No tiene acceso al catálogo solicitado o falta configurar el emisor maestro.");

        // Una misma cuenta puede haber trabajado en varias empresas: cada una ve y edita solo lo suyo.
        private static Task<int> GetEmpresaAsync(AppDbContext context, int idUsuario, bool backOffice) =>
            backOffice ? Task.FromResult(0) : TarifasServicio.EmpresaUsuarioAsync(context, idUsuario);

        #region Producto Tipo (Categorías)

        public async Task<List<Productotipo>> GetTiposAsync(int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);

            return await context.Productotipos
                .Where(x => x.Idusuario == idOwner && x.Estado == true &&
                    (empresa <= 0 || x.Idempresa == null || x.Idempresa == empresa))
                .OrderBy(x => x.Descripcion)
                .ToListAsync();
        }

        public async Task SaveTipoAsync(Productotipo model, int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);
            var descripcion = NormalizarDescripcion(model.Descripcion);

            if (string.IsNullOrWhiteSpace(descripcion))
                throw new InvalidOperationException("La descripcion de la categoria es obligatoria.");

            if (model.Idtipoproducto == 0)
            {
                var existente = await context.Productotipos
                    .FirstOrDefaultAsync(x =>
                        x.Idusuario == idOwner &&
                        (empresa <= 0 || x.Idempresa == null || x.Idempresa == empresa) &&
                        x.Descripcion != null &&
                        x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());

                if (existente is not null)
                {
                    existente.Descripcion = descripcion;
                    existente.Perecible = model.Perecible;
                    existente.Stockminimo = model.Stockminimo;
                    existente.Stockmaximo = model.Stockmaximo;
                    existente.Estado = true;
                }
                else
                {
                    model.Descripcion = descripcion;
                    model.Estado = true;
                    model.Idusuario = idOwner;
                    model.Idempresa = empresa > 0 ? empresa : null;
                    context.Productotipos.Add(model);
                }
            }
            else
            {
                var actual = await context.Productotipos
                    .FirstOrDefaultAsync(x => x.Idtipoproducto == model.Idtipoproducto && x.Idusuario == idOwner &&
                        (empresa <= 0 || x.Idempresa == null || x.Idempresa == empresa));

                if (actual == null)
                    throw new InvalidOperationException("No tiene permisos para editar esta categoría.");

                var duplicado = await context.Productotipos
                    .AnyAsync(x =>
                        x.Idusuario == idOwner &&
                        (empresa <= 0 || x.Idempresa == null || x.Idempresa == empresa) &&
                        x.Idtipoproducto != model.Idtipoproducto &&
                        x.Estado == true &&
                        x.Descripcion != null &&
                        x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());

                if (duplicado)
                    throw new InvalidOperationException("Ya existe una categoria activa con esa descripcion.");

                actual.Descripcion = descripcion;
                actual.Perecible = model.Perecible;
                actual.Stockminimo = model.Stockminimo;
                actual.Stockmaximo = model.Stockmaximo;
                actual.Estado = true;
            }

            await context.SaveChangesAsync();
        }

        public async Task SoftDeleteTipoAsync(int id, int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);

            var item = await context.Productotipos
                .FirstOrDefaultAsync(x => x.Idtipoproducto == id && x.Idusuario == idOwner &&
                    (empresa <= 0 || x.Idempresa == null || x.Idempresa == empresa));

            if (item == null)
                throw new InvalidOperationException("No tiene permisos para desactivar esta categoría.");

            item.Estado = false;
            await context.SaveChangesAsync();
        }

        #endregion

        #region Producto Subtipo

        public async Task<List<Productosubtipo>> GetSubtiposAsync(int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);

            return await context.Productosubtipos
                .Where(x => x.Idusuario == idOwner && x.Estado == "A" &&
                    (empresa <= 0 || x.IdtipoproductoNavigation.Idempresa == null || x.IdtipoproductoNavigation.Idempresa == empresa))
                .Include(x => x.IdtipoproductoNavigation)
                .OrderBy(x => x.Descripcion)
                .ToListAsync();
        }

        public async Task SaveSubtipoAsync(Productosubtipo model, int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);
            var descripcion = NormalizarDescripcion(model.Descripcion);

            if (string.IsNullOrWhiteSpace(descripcion))
                throw new InvalidOperationException("La descripcion de la subcategoria es obligatoria.");

            var tipoOk = await context.Productotipos
                .AnyAsync(t => t.Idtipoproducto == model.Idtipoproducto &&
                               t.Idusuario == idOwner &&
                               (empresa <= 0 || t.Idempresa == null || t.Idempresa == empresa) &&
                               t.Estado == true);

            if (!tipoOk)
                throw new InvalidOperationException("La categoria seleccionada no pertenece a su grupo.");

            if (model.Idsubtipo == 0)
            {
                var existente = await context.Productosubtipos
                    .FirstOrDefaultAsync(x =>
                        x.Idusuario == idOwner &&
                        x.Idtipoproducto == model.Idtipoproducto &&
                        x.Descripcion != null &&
                        x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());

                if (existente is not null)
                {
                    existente.Descripcion = descripcion;
                    existente.Idtipoproducto = model.Idtipoproducto;
                    existente.Estado = "A";
                }
                else
                {
                    model.Descripcion = descripcion;
                    model.Estado = "A";
                    model.Idusuario = idOwner;
                    context.Productosubtipos.Add(model);
                }
            }
            else
            {
                var actual = await context.Productosubtipos
                    .FirstOrDefaultAsync(x => x.Idsubtipo == model.Idsubtipo && x.Idusuario == idOwner &&
                        (empresa <= 0 || x.IdtipoproductoNavigation.Idempresa == null || x.IdtipoproductoNavigation.Idempresa == empresa));

                if (actual == null)
                    throw new InvalidOperationException("No tiene permisos para editar esta subcategoria.");

                var duplicado = await context.Productosubtipos
                    .AnyAsync(x =>
                        x.Idusuario == idOwner &&
                        x.Idsubtipo != model.Idsubtipo &&
                        x.Idtipoproducto == model.Idtipoproducto &&
                        x.Estado == "A" &&
                        x.Descripcion != null &&
                        x.Descripcion.Trim().ToUpper() == descripcion.ToUpper());

                if (duplicado)
                    throw new InvalidOperationException("Ya existe una subcategoria activa con esa descripcion para la categoria seleccionada.");

                actual.Descripcion = descripcion;
                actual.Idtipoproducto = model.Idtipoproducto;
                actual.Estado = "A";
            }

            await context.SaveChangesAsync();
        }

        public async Task SoftDeleteSubtipoAsync(int id, int idUsuario, bool backOffice = false)
        {
            using var context = await _dbFactory.CreateDbContextAsync();
            int idOwner = await GetOwnerIdAsync(context, idUsuario, backOffice);
            int empresa = await GetEmpresaAsync(context, idUsuario, backOffice);

            var item = await context.Productosubtipos
                .FirstOrDefaultAsync(x => x.Idsubtipo == id && x.Idusuario == idOwner &&
                    (empresa <= 0 || x.IdtipoproductoNavigation.Idempresa == null || x.IdtipoproductoNavigation.Idempresa == empresa));

            if (item == null)
                throw new InvalidOperationException("No tiene permisos para desactivar esta subcategoria.");

            var descNorm = NormalizarDescripcion(item.Descripcion);
            if (descNorm.Equals("Vacunación", StringComparison.OrdinalIgnoreCase)
                || descNorm.Equals("Vacunacion", StringComparison.OrdinalIgnoreCase)
                || descNorm.Equals("Desparasitación", StringComparison.OrdinalIgnoreCase)
                || descNorm.Equals("Desparasitacion", StringComparison.OrdinalIgnoreCase)
                || descNorm.Equals("Antiparasitario externo", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Esta subcategoría es obligatoria del sistema y no se puede eliminar.");
            }

            item.Estado = "I";
            await context.SaveChangesAsync();
        }

        #endregion

        private static string NormalizarDescripcion(string? descripcion) =>
            (descripcion ?? string.Empty).Trim();
    }
}
