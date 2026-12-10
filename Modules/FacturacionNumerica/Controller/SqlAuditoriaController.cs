using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models.EContax;
using Simetric.Services.EContax;

namespace Simetric.Controllers;

[ApiController]
[Authorize]
[Route("api/sql-auditoria")]
public class SqlAuditoriaController(AppDbContext context, EContaxTenantService tenant, EContaxSeguridadService seguridad) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? search = null, [FromQuery] DateTime? desde = null, [FromQuery] DateTime? hasta = null)
    {
        var idEmpresa = await ObtenerEmpresaAutorizadaAsync(EContaxAccion.Ver);
        if (!idEmpresa.HasValue) return Forbid();

        var term = Clean(search).ToLower();
        var query = context.Auditorias
            .AsNoTracking()
            .Where(x => x.IdEmpresa == idEmpresa.Value)
            .Include(x => x.Usuario)
            .AsQueryable();

        if (desde.HasValue) query = query.Where(x => x.Fecha >= desde.Value);
        if (hasta.HasValue) query = query.Where(x => x.Fecha < hasta.Value.AddDays(1));
        if (term != "")
        {
            query = query.Where(x =>
                (x.Accion ?? "").ToLower().Contains(term) ||
                (x.Detalles ?? "").ToLower().Contains(term) ||
                (x.ValoresPrevios ?? "").ToLower().Contains(term) ||
                (x.ValorNuevo ?? "").ToLower().Contains(term) ||
                (x.Usuario != null && ((x.Usuario.Nombres + " " + x.Usuario.Apellidos).ToLower().Contains(term) || x.Usuario.Email.ToLower().Contains(term))));
        }

        var data = await query
            .OrderByDescending(x => x.Fecha)
            .Take(300)
            .Select(x => new
            {
                id = x.IdAuditoria,
                fecha = x.Fecha,
                usuario = x.Usuario == null ? "Sistema / proceso" : (x.Usuario.Nombres + " " + x.Usuario.Apellidos).Trim(),
                correo = x.Usuario == null ? null : x.Usuario.Email,
                accion = x.Accion,
                valoresPrevios = x.ValoresPrevios,
                valorNuevo = x.ValorNuevo,
                detalles = x.Detalles
            })
            .ToListAsync();

        return Ok(data);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var idEmpresa = await ObtenerEmpresaAutorizadaAsync(EContaxAccion.Eliminar);
        if (!idEmpresa.HasValue) return Forbid();

        var eliminadas = await context.Auditorias
            .Where(x => x.IdAuditoria == id && x.IdEmpresa == idEmpresa.Value)
            .ExecuteDeleteAsync(HttpContext.RequestAborted);
        return eliminadas == 0 ? NotFound() : Ok();
    }

    private async Task<int?> ObtenerEmpresaAutorizadaAsync(EContaxAccion accion)
    {
        if (!int.TryParse(User.FindFirstValue("IdUsuario") ?? User.FindFirstValue(ClaimTypes.NameIdentifier), out var idUsuario)
            || idUsuario <= 0
            || !await seguridad.PuedeAccederRutaAsync(idUsuario, EContaxRoutes.AdministracionAuditoriaSql, accion))
            return null;

        try
        {
            return (await tenant.GetContextAsync(context, idUsuario)).IdEmpresa;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static string Clean(string? value) => (value ?? string.Empty).Trim();
}
