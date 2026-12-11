using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services
{
    public class ProveedorService : IProveedorService
    {
        private readonly IDbContextFactory<AppDbContext> _factory;
        private readonly IEmpresaVeterinariaActual _empresaActual;

        public ProveedorService(IDbContextFactory<AppDbContext> factory, IEmpresaVeterinariaActual empresaActual)
        {
            _factory = factory;
            _empresaActual = empresaActual;
        }

        private async Task<int> EmpresaAsync()
        {
            var empresa = await _empresaActual.ObtenerAsync();
            if (empresa <= 0) throw new UnauthorizedAccessException("Empresa no válida.");
            return empresa;
        }

        public async Task<List<Proveedor>> GetAllAsync()
        {
            using var db = _factory.CreateDbContext();
            var empresa = await EmpresaAsync();
            return await db.Proveedores.AsNoTracking().Where(p => p.IdEmpresa == empresa)
                .OrderBy(x => x.nombre)
                .ToListAsync();
        }

        // Este es tu método original, cámbialo si prefieres usar UpsertAsync
        public Task<bool> SaveAsync(Proveedor proveedor) => UpsertAsync(proveedor);
        public async Task<List<Identificacion>> GetIdentificacionesAsync()
        {
            using var db = _factory.CreateDbContext();
            // Traemos solo las que estén activas para el Dropdown
            return await db.Identificacion
                .Where(x => x.Estado == true)
                .OrderBy(x => x.IdeDescripcion)
                .ToListAsync();
        }
        public async Task<bool> DeleteAsync(int id)
        {
            using var db = _factory.CreateDbContext();
            var empresa = await EmpresaAsync();
            var item = await db.Proveedores.FirstOrDefaultAsync(p => p.idProveedor == id && p.IdEmpresa == empresa);
            if (item == null) return false;
            db.Proveedores.Remove(item);
            return await db.SaveChangesAsync() > 0;
        }

        public async Task<Proveedor?> GetByIdAsync(int id)
        {
            // CORRECCIÓN: Usar _factory en lugar de _contextFactory
            using var db = _factory.CreateDbContext();
            var empresa = await EmpresaAsync();
            return await db.Proveedores.AsNoTracking().FirstOrDefaultAsync(p => p.idProveedor == id && p.IdEmpresa == empresa);
        }

        public async Task<bool> UpsertAsync(Proveedor proveedor)
        {
            using var db = _factory.CreateDbContext();

            var empresa = await EmpresaAsync();
            proveedor.IdEmpresa = empresa;
            if (proveedor.idProveedor == 0)
            {
                db.Proveedores.Add(proveedor);
            }
            else
            {
                var existente = await db.Proveedores.FirstOrDefaultAsync(p => p.idProveedor == proveedor.idProveedor && p.IdEmpresa == empresa);
                if (existente is null) return false;
                db.Entry(existente).CurrentValues.SetValues(proveedor);
            }

            // Guardamos los cambios y devolvemos true si se afectó al menos una fila
            var result = await db.SaveChangesAsync();
            return result > 0;
        }
    }
}
