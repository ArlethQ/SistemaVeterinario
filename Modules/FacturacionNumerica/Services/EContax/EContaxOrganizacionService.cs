using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.DTOs.EContax;
using Simetric.Models;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed class EContaxOrganizacionService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxTenantService _tenantService;
    private readonly Func<Task<bool>>? _autorizarCreacionEmpresa;
    private readonly IEmpresaVeterinariaActual? _empresaActual;

    public EContaxOrganizacionService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxTenantService tenantService,
        Func<Task<bool>>? autorizarCreacionEmpresa = null,
        IEmpresaVeterinariaActual? empresaActual = null)
    {
        _dbFactory = dbFactory;
        _tenantService = tenantService;
        _autorizarCreacionEmpresa = autorizarCreacionEmpresa;
        _empresaActual = empresaActual;
    }

    public async Task ProvisionarCuentaInicialAsync(int userId)
    {
        if (userId <= 0)
            return;

        await using var context = await _dbFactory.CreateDbContextAsync();
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(() => ProvisionarCuentaInicialCoreAsync(userId));
    }

    private async Task ProvisionarCuentaInicialCoreAsync(int userId)
    {
        if (userId <= 0)
            return;

        await using var context = await _dbFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var usuario = await context.Usuarios
            .FirstOrDefaultAsync(x => x.IdUsuario == userId && x.Estado == true);
        if (usuario is null)
            return;

        var asignacion = await context.EContaxUsuariosContexto
            .FirstOrDefaultAsync(x => x.IdUsuario == userId);
        var empresa = asignacion is not null
            ? await context.EContaxEmpresas.FirstOrDefaultAsync(x => x.IdEmpresa == asignacion.IdEmpresa)
            : await context.EContaxEmpresas.FirstOrDefaultAsync(x => x.IdTitular == userId);

        if (empresa is null)
        {
            _tenantService.ExigirEmpresaCreadaPorPlataforma();
            var emisor = await context.Emisores.AsNoTracking()
                .Where(x => x.IdUsuario == userId && x.Estado)
                .OrderBy(x => x.Codigo)
                .FirstOrDefaultAsync();
            var empresaId = emisor?.IdEmpresa is > 0 &&
                !await context.EContaxEmpresas.AnyAsync(x => x.IdEmpresa == emisor.IdEmpresa && x.IdTitular != userId)
                ? emisor.IdEmpresa!.Value
                : (await context.EContaxEmpresas.MaxAsync(x => (int?)x.IdEmpresa) ?? 0) + 1;

            empresa = new EContaxEmpresa
            {
                IdEmpresa = empresaId,
                IdTitular = userId,
                Nombre = string.IsNullOrWhiteSpace(usuario.NombreEmpresa)
                    ? $"Empresa de {usuario.NombreCompleto}"
                    : usuario.NombreEmpresa.Trim(),
                Ruc = usuario.Identificacion,
                Estado = true,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxEmpresas.Add(empresa);
        }
        else
        {
            empresa.IdTitular ??= userId;
            empresa.Estado = true;
            empresa.FechaActualizacion = DateTime.UtcNow;
        }

        var sucursal = await context.EContaxSucursales
            .FirstOrDefaultAsync(x => x.IdEmpresa == empresa.IdEmpresa);
        if (sucursal is null)
        {
            sucursal = new EContaxSucursal
            {
                IdEmpresa = empresa.IdEmpresa,
                IdSucursal = 1,
                Nombre = "Matriz",
                Codigo = "001",
                Estado = true,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxSucursales.Add(sucursal);
        }

        if (asignacion is null)
        {
            asignacion = new EContaxUsuarioContexto
            {
                IdUsuario = userId,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxUsuariosContexto.Add(asignacion);
        }

        asignacion.IdEmpresa = empresa.IdEmpresa;
        asignacion.IdSucursal = sucursal.IdSucursal;
        asignacion.Estado = true;
        asignacion.Suspendido = false;
        asignacion.FechaActualizacion = DateTime.UtcNow;

        // La configuracion fiscal creada desde Veterinaria es tambien el punto
        // de emision de E-Contax. Se enlaza aqui para no exigir una segunda
        // configuracion de empresa/sucursal al mismo propietario.
        var emisores = await context.Emisores
            .Where(x => x.IdUsuario == userId && x.Estado)
            .ToListAsync();
        foreach (var emisor in emisores)
        {
            emisor.IdEmpresa = empresa.IdEmpresa;
            emisor.IdSucursal = sucursal.IdSucursal;
        }

        var cajas = await context.Caja
            .Where(x => x.IdUsuario == userId && x.Estado == true && x.EsCajaSistema != true)
            .ToListAsync();
        foreach (var caja in cajas)
        {
            caja.IdEmpresa = empresa.IdEmpresa;
            caja.IdSucursal = sucursal.IdSucursal;
        }

        await EContaxMenuCatalog.EnsureAsync(context);
        var rol = await context.EContaxRoles.FirstOrDefaultAsync(x =>
            x.EstadoRol == 1 && x.NombreRol != null &&
            x.NombreRol.Trim().ToUpper() == EContaxTenantService.RolJefeEmpresa);
        if (rol is null)
        {
            rol = new EContaxRol
            {
                IdRol = (await context.EContaxRoles.MaxAsync(x => (int?)x.IdRol) ?? 0) + 1,
                NombreRol = EContaxTenantService.RolJefeEmpresa,
                PermisoRol = 1001,
                EstadoRol = 1
            };
            context.EContaxRoles.Add(rol);
        }

        await context.SaveChangesAsync();

        await context.Database.ExecuteSqlInterpolatedAsync($@"
UPDATE [dbo].[ECONTAX_USUARIO_ROL]
SET [id_rol] = {rol.IdRol}, [estado] = 1, [fecha_actualizacion] = SYSUTCDATETIME()
WHERE [id_usuario] = {userId};
IF @@ROWCOUNT = 0
BEGIN
    INSERT INTO [dbo].[ECONTAX_USUARIO_ROL] ([id_usuario], [id_rol], [estado])
    VALUES ({userId}, {rol.IdRol}, 1);
END");

        await context.Database.ExecuteSqlInterpolatedAsync($@"
DELETE FROM [dbo].[ECONTAX_ROL_MENU] WHERE [id_rol] = {rol.IdRol};
INSERT INTO [dbo].[ECONTAX_ROL_MENU] ([id_rol], [id_menu])
SELECT {rol.IdRol}, [id_menu]
FROM [dbo].[menu]
WHERE [estado_menu] = 1;");

        await SincronizarSucursalVeterinariaAsync(context, usuario, empresa, sucursal);
        await transaction.CommitAsync();
    }

    private async Task<bool> PuedeGestionarTodasLasEmpresasAsync() =>
        _autorizarCreacionEmpresa is not null && await _autorizarCreacionEmpresa();

    public async Task<List<EContaxEmpresaDto>> GetEmpresasAsync(bool includeInactive = false)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var query = context.EContaxEmpresas.AsNoTracking();

        if (_empresaActual is not null && !await PuedeGestionarTodasLasEmpresasAsync())
        {
            var empresaSesion = await _empresaActual.ObtenerAsync();
            if (empresaSesion <= 0)
                return [];
            query = query.Where(x => x.IdEmpresa == empresaSesion);
        }

        if (!includeInactive)
            query = query.Where(x => x.Estado);

        return await query
            .OrderBy(x => x.Nombre)
            .Select(x => new EContaxEmpresaDto
            {
                IdEmpresa = x.IdEmpresa,
                Nombre = x.Nombre,
                Ruc = x.Ruc,
                Estado = x.Estado
            })
            .ToListAsync();
    }

    public Task ActualizarDatosEmpresaAsync(int idEmpresa, string nombre, string? ruc) =>
        GuardarCambiosEmpresaAsync(idEmpresa, nombre.Trim(), string.IsNullOrWhiteSpace(ruc) ? null : ruc.Trim(), null);

    public Task CambiarEstadoEmpresaAsync(int idEmpresa, bool activa) =>
        GuardarCambiosEmpresaAsync(idEmpresa, null, null, activa);

    private async Task GuardarCambiosEmpresaAsync(int idEmpresa, string? nombre, string? ruc, bool? activa)
    {
        if (_empresaActual is not null && !await PuedeGestionarTodasLasEmpresasAsync())
        {
            var empresaSesion = await _empresaActual.ObtenerAsync();
            if (empresaSesion <= 0 || idEmpresa != empresaSesion)
                throw new UnauthorizedAccessException("No tiene permiso para modificar otra empresa.");
        }

        if (nombre is { Length: 0 })
            throw new InvalidOperationException("El nombre de la empresa es obligatorio.");
        if (nombre is { Length: > 200 })
            throw new InvalidOperationException("El nombre de la empresa no puede superar los 200 caracteres.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        await strategyContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var empresa = await context.EContaxEmpresas.SingleOrDefaultAsync(x => x.IdEmpresa == idEmpresa)
                ?? throw new InvalidOperationException("No se encontró la empresa.");

            var nuevoRuc = nombre is null ? empresa.Ruc : ruc;
            var estado = activa ?? empresa.Estado;
            if (nombre is not null && nuevoRuc is not null && nuevoRuc != empresa.Ruc &&
                (nuevoRuc.Length != 13 || !nuevoRuc.All(char.IsAsciiDigit)))
                throw new InvalidOperationException("El RUC debe tener 13 dígitos.");

            if (estado && (activa == true || nuevoRuc != empresa.Ruc) && nuevoRuc is not null &&
                await context.EContaxEmpresas.AnyAsync(x => x.IdEmpresa != idEmpresa && x.Estado && x.Ruc == nuevoRuc))
                throw new InvalidOperationException("Ya existe una empresa activa con ese RUC.");

            empresa.Nombre = nombre ?? empresa.Nombre;
            empresa.Ruc = nuevoRuc;
            empresa.Estado = estado;
            empresa.FechaActualizacion = DateTime.UtcNow;
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        });
    }

    public async Task<int> CrearEmpresaAsync(EContaxEmpresaCreateDto dto, Func<AppDbContext, int, Task>? completarAlta = null)
    {
        if (_tenantService.EmpresasGestionadasPorPlataforma &&
            (_autorizarCreacionEmpresa is null || !await _autorizarCreacionEmpresa()))
            throw new InvalidOperationException("Solo un superadministrador puede crear empresas.");

        ArgumentNullException.ThrowIfNull(dto);
        dto.Nombre = dto.Nombre?.Trim() ?? string.Empty;
        dto.Ruc = string.IsNullOrWhiteSpace(dto.Ruc) ? null : dto.Ruc.Trim();

        if (string.IsNullOrWhiteSpace(dto.Nombre))
            throw new InvalidOperationException("El nombre de la empresa es obligatorio.");
        if (dto.Nombre.Length > 200)
            throw new InvalidOperationException("El nombre de la empresa no puede superar los 200 caracteres.");

        await using var strategyContext = await _dbFactory.CreateDbContextAsync();
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var context = await _dbFactory.CreateDbContextAsync();
            await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            if (dto.IdTitular > 0)
            {
                var titularExiste = await context.Usuarios.AnyAsync(x => x.IdUsuario == dto.IdTitular && x.Estado == true);
                if (!titularExiste)
                    throw new InvalidOperationException("El usuario titular no existe o está inactivo.");
                if (await context.EContaxEmpresas.AnyAsync(x => x.IdTitular == dto.IdTitular && x.Estado))
                    throw new InvalidOperationException("El usuario seleccionado ya es titular de una empresa.");
                if (await context.EContaxUsuariosContexto.AnyAsync(x => x.IdUsuario == dto.IdTitular && x.Estado))
                    throw new InvalidOperationException("El usuario seleccionado ya pertenece a una empresa.");
            }
            if (!string.IsNullOrWhiteSpace(dto.Ruc) &&
                await context.EContaxEmpresas.AnyAsync(x => x.Ruc == dto.Ruc && x.Estado))
                throw new InvalidOperationException("Ya existe una empresa activa con ese RUC.");

            var nuevoId = (await context.EContaxEmpresas.MaxAsync(x => (int?)x.IdEmpresa) ?? 0) + 1;
            context.EContaxEmpresas.Add(new EContaxEmpresa
            {
                IdEmpresa = nuevoId,
                IdTitular = dto.IdTitular > 0 ? dto.IdTitular : null,
                Nombre = dto.Nombre,
                Ruc = dto.Ruc,
                Estado = true,
                FechaCreacion = DateTime.UtcNow
            });
            context.EContaxSucursales.Add(new EContaxSucursal
            {
                IdEmpresa = nuevoId,
                IdSucursal = 1,
                Nombre = "Matriz",
                Codigo = "001",
                Estado = true,
                FechaCreacion = DateTime.UtcNow
            });
            if (dto.IdTitular > 0)
            {
                context.EContaxUsuariosContexto.Add(new EContaxUsuarioContexto
                {
                    IdUsuario = dto.IdTitular,
                    IdEmpresa = nuevoId,
                    IdSucursal = 1,
                    Estado = true,
                    FechaCreacion = DateTime.UtcNow
                });
            }

            await context.SaveChangesAsync();
            await context.Database.ExecuteSqlRawAsync(MatrizEmpresa.PrepararContabilidadSql,
                new Microsoft.Data.SqlClient.SqlParameter("@EmpresaMatriz", nuevoId));
            if (completarAlta is not null) await completarAlta(context, nuevoId);
            await transaction.CommitAsync();
            return nuevoId;
        });

    }

    public async Task<List<EContaxSucursalDto>> GetSucursalesAsync(int? empresaId = null, bool includeInactive = false)
    {
        if (_empresaActual is not null)
        {
            var empresaSesion = await _empresaActual.ObtenerAsync();
            if (empresaId is null or <= 0)
            {
                if (empresaSesion <= 0)
                    return [];
                empresaId = empresaSesion;
            }
            else if ((empresaSesion <= 0 || empresaId.Value != empresaSesion) && !await PuedeGestionarTodasLasEmpresasAsync())
            {
                return [];
            }
        }

        await using var context = await _dbFactory.CreateDbContextAsync();
        var query = context.EContaxSucursales.AsNoTracking();

        if (empresaId is > 0)
            query = query.Where(x => x.IdEmpresa == empresaId.Value);

        if (!includeInactive)
            query = query.Where(x => x.Estado);

        var sucursales = await query
            .OrderBy(x => x.Nombre)
            .ThenBy(x => x.IdSucursal)
            .Select(x => new EContaxSucursalDto
            {
                IdSucursal = x.IdSucursal,
                IdEmpresa = x.IdEmpresa,
                Nombre = x.Nombre,
                Codigo = x.Codigo,
                Direccion = x.Direccion,
                Estado = x.Estado
            })
            .ToListAsync();

        await AplicarPuntosEmisionAsync(context, sucursales);
        return sucursales;
    }

    public async Task<EContaxOrganizacionResumenDto> GetResumenAsync(int actorUserId)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);

        var empresa = await context.EContaxEmpresas
            .AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa)
            .Select(x => new EContaxEmpresaDto
            {
                IdEmpresa = x.IdEmpresa,
                Nombre = x.Nombre,
                Ruc = x.Ruc,
                Estado = x.Estado
            })
            .FirstOrDefaultAsync() ?? new EContaxEmpresaDto
            {
                IdEmpresa = actor.IdEmpresa,
                Nombre = $"Empresa {actor.IdEmpresa}",
                Estado = true
            };

        var sucursales = await context.EContaxSucursales
            .AsNoTracking()
            .Where(x => x.IdEmpresa == actor.IdEmpresa)
            .OrderBy(x => x.Nombre)
            .ThenBy(x => x.IdSucursal)
            .Select(x => new EContaxSucursalResumenDto
            {
                IdSucursal = x.IdSucursal,
                IdEmpresa = x.IdEmpresa,
                Nombre = x.Nombre,
                Codigo = x.Codigo,
                Direccion = x.Direccion,
                Estado = x.Estado,
                ProductosActivos = context.Productos.Count(p =>
                    p.Idempresa == actor.IdEmpresa &&
                    p.Idsucursal == x.IdSucursal &&
                    p.Estado == true)
            })
            .ToListAsync();

        await AplicarPuntosEmisionAsync(context, sucursales);

        var clientesActivos = await context.Clientes.CountAsync(c =>
            c.Idempresa == actor.IdEmpresa &&
            c.Estado == true &&
            c.Numeroidentificacion != "9999999999999");

        var productosActivos = await context.Productos.CountAsync(p =>
            p.Idempresa == actor.IdEmpresa &&
            p.Estado == true);

        return new EContaxOrganizacionResumenDto
        {
            Contexto = EContaxTenantService.ToScopeDto(actor),
            Empresa = empresa,
            Sucursales = sucursales,
            ClientesActivos = clientesActivos,
            ProductosActivos = productosActivos
        };
    }

    public async Task GuardarEmpresaActualAsync(int actorUserId, EContaxEmpresaUpsertDto dto)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);

        if (!actor.EsJefeEmpresa)
            throw new InvalidOperationException("Solo el jefe de empresa puede actualizar la empresa.");

        NormalizarEmpresa(dto);

        if (string.IsNullOrWhiteSpace(dto.Nombre))
            throw new InvalidOperationException("El nombre de la empresa es obligatorio.");

        var empresa = await context.EContaxEmpresas.FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa);
        if (empresa is null)
        {
            _tenantService.ExigirEmpresaCreadaPorPlataforma();
            empresa = new EContaxEmpresa
            {
                IdEmpresa = actor.IdEmpresa,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxEmpresas.Add(empresa);
        }

        empresa.Nombre = dto.Nombre;
        empresa.Ruc = dto.Ruc;
        empresa.Estado = true;
        empresa.FechaActualizacion = DateTime.UtcNow;

        await AsegurarContextoJefeAsync(context, actor);
        await context.SaveChangesAsync();
    }

    public async Task<int> GuardarSucursalAsync(int actorUserId, EContaxSucursalUpsertDto dto)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);

        if (!actor.EsJefeEmpresa)
            throw new InvalidOperationException("Solo el jefe de empresa puede administrar sucursales.");

        NormalizarSucursal(dto);

        if (string.IsNullOrWhiteSpace(dto.Nombre))
            throw new InvalidOperationException("El nombre de la sucursal es obligatorio.");

        await AsegurarEmpresaBaseAsync(context, actor);
        await AsegurarContextoJefeAsync(context, actor);

        var nombreExiste = await context.EContaxSucursales.AnyAsync(x =>
            x.IdEmpresa == actor.IdEmpresa &&
            x.IdSucursal != dto.IdSucursal &&
            x.Nombre == dto.Nombre &&
            x.Estado);

        if (nombreExiste)
            throw new InvalidOperationException("Ya existe una sucursal activa con ese nombre en la empresa.");

        if (!string.IsNullOrWhiteSpace(dto.Codigo))
        {
            var codigoExiste = await context.EContaxSucursales.AnyAsync(x =>
                x.IdEmpresa == actor.IdEmpresa &&
                x.IdSucursal != dto.IdSucursal &&
                x.Codigo == dto.Codigo &&
                x.Estado);

            if (codigoExiste)
                throw new InvalidOperationException("Ya existe una sucursal activa con ese codigo en la empresa.");
        }

        EContaxSucursal? sucursal = null;
        if (dto.IdSucursal > 0)
        {
            sucursal = await context.EContaxSucursales
                .FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == dto.IdSucursal);
        }

        if (sucursal is null)
        {
            var siguienteId = (await context.EContaxSucursales
                .Where(x => x.IdEmpresa == actor.IdEmpresa)
                .MaxAsync(x => (int?)x.IdSucursal) ?? 0) + 1;

            sucursal = new EContaxSucursal
            {
                IdEmpresa = actor.IdEmpresa,
                IdSucursal = siguienteId,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxSucursales.Add(sucursal);
        }

        sucursal.Nombre = dto.Nombre;
        sucursal.Codigo = dto.Codigo;
        sucursal.Direccion = dto.Direccion;
        sucursal.Estado = true;
        sucursal.FechaActualizacion = DateTime.UtcNow;

        await SincronizarPuntoEmisionAsync(context, actor, sucursal.IdSucursal, dto.PuntoEmision);

        await context.SaveChangesAsync();
        var titular = await context.Usuarios.FirstAsync(x => x.IdUsuario == actor.IdUsuarioTitular);
        var empresa = await context.EContaxEmpresas.FirstAsync(x => x.IdEmpresa == actor.IdEmpresa);
        await SincronizarSucursalVeterinariaAsync(context, titular, empresa, sucursal);
        return sucursal.IdSucursal;
    }

    public async Task CambiarEstadoSucursalAsync(int actorUserId, int sucursalId, bool estado)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);

        if (!actor.EsJefeEmpresa)
            throw new InvalidOperationException("Solo el jefe de empresa puede administrar sucursales.");

        var sucursal = await context.EContaxSucursales
            .FirstOrDefaultAsync(x => x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == sucursalId);

        if (sucursal is null)
            throw new InvalidOperationException("Sucursal no encontrada.");

        sucursal.Estado = estado;
        sucursal.FechaActualizacion = DateTime.UtcNow;
        await context.SaveChangesAsync();
    }

    public async Task<List<EContaxUserAssignmentDto>> GetUsuariosContextoAsync(int actorUserId)
    {
        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);
        var userIds = await context.Usuarios
            .AsNoTracking()
            .Where(u => u.IdUsuario == actor.IdUsuarioTitular || (u.idJefe == actor.IdUsuarioTitular && u.estadoAsociado == true))
            .Select(u => u.IdUsuario)
            .ToListAsync();

        return await context.EContaxUsuariosContexto
            .AsNoTracking()
            .Where(x => x.Estado && x.IdEmpresa == actor.IdEmpresa && userIds.Contains(x.IdUsuario))
            .Select(x => new EContaxUserAssignmentDto
            {
                IdUsuario = x.IdUsuario,
                IdEmpresa = x.IdEmpresa,
                NombreEmpresa = x.Empresa != null ? x.Empresa.Nombre : string.Empty,
                IdSucursal = x.IdSucursal,
                NombreSucursal = x.Sucursal != null ? x.Sucursal.Nombre : null
            })
            .ToListAsync();
    }

    public async Task AsignarUsuarioAsync(int actorUserId, int targetUserId, int empresaId, int? sucursalId)
    {
        if (targetUserId <= 0 || empresaId <= 0)
            throw new InvalidOperationException("Debe seleccionar empresa y usuario validos.");

        await using var context = await _dbFactory.CreateDbContextAsync();
        var actor = await _tenantService.GetContextAsync(context, actorUserId);

        if (!actor.EsJefeEmpresa && actor.IdUsuario != targetUserId)
            throw new InvalidOperationException("Solo el jefe de empresa puede asignar usuarios.");

        var target = await context.Usuarios.FirstOrDefaultAsync(u => u.IdUsuario == targetUserId);
        if (target is null)
            throw new InvalidOperationException("Usuario no encontrado.");

        var perteneceCuenta = target.IdUsuario == actor.IdUsuarioTitular ||
            target.idJefe == actor.IdUsuarioTitular ||
            target.IdUsuario == actor.IdUsuario;

        if (!perteneceCuenta)
            throw new InvalidOperationException("El usuario no pertenece a la empresa actual.");

        if (empresaId != actor.IdEmpresa)
            throw new InvalidOperationException("No puedes asignar usuarios a otra empresa.");

        if (sucursalId is > 0)
        {
            var sucursalOk = await context.EContaxSucursales
                .AsNoTracking()
                .AnyAsync(x => x.IdSucursal == sucursalId.Value && x.IdEmpresa == empresaId && x.Estado);

            if (!sucursalOk)
                throw new InvalidOperationException("La sucursal seleccionada no pertenece a la empresa.");
        }
        else if (targetUserId != actor.IdUsuarioTitular)
        {
            throw new InvalidOperationException("Los usuarios de sucursal deben tener una sucursal asignada.");
        }

        var asignacion = await context.EContaxUsuariosContexto
            .FirstOrDefaultAsync(x => x.IdUsuario == targetUserId);

        if (asignacion is null)
        {
            asignacion = new EContaxUsuarioContexto
            {
                IdUsuario = targetUserId,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxUsuariosContexto.Add(asignacion);
        }

        asignacion.IdEmpresa = empresaId;
        asignacion.IdSucursal = sucursalId is > 0 ? sucursalId : null;
        asignacion.Estado = true;
        asignacion.FechaActualizacion = DateTime.UtcNow;

        if (target.IdUsuario != actor.IdUsuarioTitular)
        {
            target.idJefe = actor.IdUsuarioTitular;
            target.estadoAsociado = true;
        }

        await context.SaveChangesAsync();
    }

    private static void NormalizarEmpresa(EContaxEmpresaUpsertDto dto)
    {
        dto.Nombre = (dto.Nombre ?? string.Empty).Trim();
        dto.Ruc = string.IsNullOrWhiteSpace(dto.Ruc) ? null : dto.Ruc.Trim();
    }

    private static void NormalizarSucursal(EContaxSucursalUpsertDto dto)
    {
        dto.Nombre = (dto.Nombre ?? string.Empty).Trim();
        dto.Codigo = string.IsNullOrWhiteSpace(dto.Codigo) ? null : dto.Codigo.Trim();
        dto.Direccion = string.IsNullOrWhiteSpace(dto.Direccion) ? null : dto.Direccion.Trim();
        dto.PuntoEmision = string.IsNullOrWhiteSpace(dto.PuntoEmision) ? null : dto.PuntoEmision.Trim();
    }

    private static Task SincronizarSucursalVeterinariaAsync(
        AppDbContext context,
        Usuario titular,
        EContaxEmpresa empresa,
        EContaxSucursal sucursal)
    {
        var direccion = string.IsNullOrWhiteSpace(sucursal.Direccion) ? "Por configurar" : sucursal.Direccion.Trim();

        return context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @IdLocalidad INT;
            DECLARE @IdUsuarioVeterinaria INT;
            DECLARE @Provincia INT = (SELECT TOP (1) prov_id FROM dbo.vt_provincias ORDER BY prov_id);
            DECLARE @Ciudad INT = (SELECT TOP (1) id_Ciudad FROM dbo.vt_ciudad WHERE id_provincia=@Provincia ORDER BY id_Ciudad);

            SELECT TOP (1) @IdUsuarioVeterinaria = user_numero
            FROM dbo.vt_usuarios
            WHERE NULLIF(LTRIM(RTRIM(user_email)), '') IS NOT NULL
              AND idEmpresa = {empresa.IdEmpresa} AND user_estado = 'A'
              AND UPPER(LTRIM(RTRIM(user_email))) = UPPER(LTRIM(RTRIM({titular.Email})));

            IF @IdUsuarioVeterinaria IS NOT NULL
            BEGIN
                UPDATE dbo.vt_usuarios
                SET idEmpresa={empresa.IdEmpresa}, idUsuarioFacturacion={titular.IdUsuario}
                WHERE user_numero=@IdUsuarioVeterinaria;

                SELECT TOP (1) @IdLocalidad=loc_id
                FROM dbo.vt_localidades
                WHERE idEmpresa={empresa.IdEmpresa} AND idSucursal={sucursal.IdSucursal};

                IF @IdLocalidad IS NULL AND @Provincia IS NOT NULL AND @Ciudad IS NOT NULL
                BEGIN
                    INSERT INTO dbo.vt_localidades
                        (loc_descripcion,loc_direccion,loc_telefono,loc_ruc,loc_administrador,
                         loc_estado,loc_nom_empresa,loc_prefijo,loc_region,idCiudad,prov_id,idEmpresa,idSucursal)
                    VALUES
                        ({sucursal.Nombre},{direccion},N'',{empresa.Ruc ?? string.Empty},{titular.NombreCompleto},
                         'A',{empresa.Nombre},NULL,N'',@Ciudad,@Provincia,{empresa.IdEmpresa},{sucursal.IdSucursal});
                    SET @IdLocalidad=CONVERT(INT,SCOPE_IDENTITY());
                END

                IF @IdLocalidad IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM dbo.vt_usuarioLocalidades
                    WHERE ul_idUsuario=@IdUsuarioVeterinaria AND ul_idLocalidad=@IdLocalidad)
                    INSERT INTO dbo.vt_usuarioLocalidades(ul_idUsuario,ul_idLocalidad,ul_estado)
                    VALUES(@IdUsuarioVeterinaria,@IdLocalidad,'A');
            END
            """);
    }

    private static async Task AplicarPuntosEmisionAsync(AppDbContext context, IEnumerable<EContaxSucursalDto> sucursales)
    {
        var idsEmpresa = sucursales.Select(x => x.IdEmpresa).Distinct().ToArray();
        if (idsEmpresa.Length == 0)
            return;

        var puntos = await context.Caja
            .AsNoTracking()
            .Where(x => x.Estado == true && x.EsCajaSistema != true && x.IdEmpresa.HasValue && idsEmpresa.Contains(x.IdEmpresa.Value) && x.IdSucursal.HasValue)
            .OrderBy(x => x.Sec)
            .Select(x => new { x.IdEmpresa, x.IdSucursal, x.SerieFactura })
            .ToListAsync();

        foreach (var sucursal in sucursales)
        {
            sucursal.PuntoEmision = puntos
                .FirstOrDefault(x => x.IdEmpresa == sucursal.IdEmpresa && x.IdSucursal == sucursal.IdSucursal)
                ?.SerieFactura;
        }
    }

    private static async Task SincronizarPuntoEmisionAsync(
        AppDbContext context,
        EContaxUserContext actor,
        int sucursalId,
        string? puntoEmision)
    {
        if (string.IsNullOrWhiteSpace(puntoEmision))
            return;

        var caja = await context.Caja.FirstOrDefaultAsync(x =>
            x.Estado == true && x.EsCajaSistema != true &&
            x.IdEmpresa == actor.IdEmpresa && x.SerieFactura == puntoEmision.Trim());
        if (caja is null)
            throw new InvalidOperationException("Selecciona un punto de emisión activo configurado en Puntos de emisión.");

        if (caja.IdSucursal is > 0 && caja.IdSucursal != sucursalId)
            throw new InvalidOperationException("El punto de emisión seleccionado ya está asignado a otra sucursal.");

        var puntoActual = await context.Caja.AnyAsync(x =>
            x.Estado == true && x.EsCajaSistema != true &&
            x.IdEmpresa == actor.IdEmpresa && x.IdSucursal == sucursalId && x.Sec != caja.Sec);
        if (puntoActual)
            throw new InvalidOperationException("La sucursal ya tiene un punto de emisión activo asignado.");

        caja.IdSucursal = sucursalId;
    }

    private async Task AsegurarEmpresaBaseAsync(AppDbContext context, EContaxUserContext actor)
    {
        var empresaExiste = await context.EContaxEmpresas.AnyAsync(x => x.IdEmpresa == actor.IdEmpresa);
        if (empresaExiste)
            return;

        _tenantService.ExigirEmpresaCreadaPorPlataforma();
        context.EContaxEmpresas.Add(new EContaxEmpresa
        {
            IdEmpresa = actor.IdEmpresa,
            Nombre = $"Empresa {actor.IdEmpresa}",
            Estado = true,
            FechaCreacion = DateTime.UtcNow
        });
    }

    private static async Task AsegurarContextoJefeAsync(AppDbContext context, EContaxUserContext actor)
    {
        var asignacion = await context.EContaxUsuariosContexto
            .FirstOrDefaultAsync(x => x.IdUsuario == actor.IdUsuarioTitular);

        if (asignacion is null)
        {
            asignacion = new EContaxUsuarioContexto
            {
                IdUsuario = actor.IdUsuarioTitular,
                FechaCreacion = DateTime.UtcNow
            };
            context.EContaxUsuariosContexto.Add(asignacion);
        }

        asignacion.IdEmpresa = actor.IdEmpresa;
        asignacion.IdSucursal = null;
        asignacion.Estado = true;
        asignacion.FechaActualizacion = DateTime.UtcNow;
    }
}
