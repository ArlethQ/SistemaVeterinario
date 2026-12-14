using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Simetric.Controllers;

[Authorize]
public abstract class UsuarioApiControllerBase : ControllerBase
{
    protected int ResolverIdUsuario(int? idUsuarioSolicitud)
    {
        return UsuarioPermitidoEnToken(User, idUsuarioSolicitud, out var resuelto)
            ? resuelto
            : 0;
    }

    internal static bool UsuarioPermitidoEnToken(ClaimsPrincipal user, int? idUsuarioSolicitud, out int idUsuarioResuelto)
    {
        idUsuarioResuelto = 0;
        var claim = user.FindFirst("IdUsuario")?.Value
            ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var cuentasPermitidas = user.FindAll("CuentaPermitida")
            .Select(c => int.TryParse(c.Value, out var id) ? id : 0)
            .Where(id => id > 0)
            .ToHashSet();

        if (int.TryParse(claim, out var idUsuarioClaim) && idUsuarioClaim > 0)
        {
            if (idUsuarioSolicitud is > 0 && idUsuarioSolicitud.Value != idUsuarioClaim && !cuentasPermitidas.Contains(idUsuarioSolicitud.Value))
                return false;

            idUsuarioResuelto = idUsuarioSolicitud is > 0 ? idUsuarioSolicitud.Value : idUsuarioClaim;
            return true;
        }

        if (idUsuarioSolicitud is > 0 && cuentasPermitidas.Contains(idUsuarioSolicitud.Value))
        {
            idUsuarioResuelto = idUsuarioSolicitud.Value;
            return true;
        }

        return false;
    }
}
