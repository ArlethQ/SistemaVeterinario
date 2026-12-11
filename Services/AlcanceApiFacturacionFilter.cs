using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Controllers;
using System.Security.Claims;

namespace HosvetKardex.Web.Services;

// Los controladores de la facturación migrada sólo pueden actuar en las cuentas
// calculadas a partir de la sesión clínica, nunca en las indicadas por el cliente.
public sealed class AlcanceApiFacturacionFilter : IAsyncActionFilter
{
    private static readonly HashSet<string> Cuentas = new(StringComparer.OrdinalIgnoreCase)
        { "userId", "idUsuario", "usuarioId", "idUsuarioFacturacion" };
    private static readonly HashSet<string> Empresas = new(StringComparer.OrdinalIgnoreCase)
        { "idEmpresa", "empresaId" };
    private static readonly HashSet<string> AdministracionObsoleta = new(StringComparer.Ordinal)
        { "RolesPermisos", "UsuariosAdmin", "LogsInicio" };
    private static readonly HashSet<string> CatalogosGlobales = new(StringComparer.Ordinal)
        { "FormasPago", "Identificaciones", "Impuestos" };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor descriptor ||
            descriptor.ControllerTypeInfo.Namespace?.StartsWith("Simetric.Controllers", StringComparison.Ordinal) != true ||
            context.HttpContext.User.Identity?.AuthenticationType != InternalApiAuthenticationHandler.SchemeName)
        {
            await next();
            return;
        }

        var user = context.HttpContext.User;
        var empresa = Empresa(user);
        var cuentas = user.FindAll("CuentaPermitida").Select(c => int.Parse(c.Value)).ToHashSet();
        if (empresa <= 0 || cuentas.Count == 0 || AdministracionObsoleta.Contains(descriptor.ControllerName) ||
            (CatalogosGlobales.Contains(descriptor.ControllerName) &&
            !HttpMethods.IsGet(context.HttpContext.Request.Method)))
        {
            context.Result = new ForbidResult();
            return;
        }

        bool Permitido(string nombre, object? valor)
        {
            if (valor is int id && id != 0)
            {
                if (Cuentas.Contains(nombre)) return cuentas.Contains(id);
                if (Empresas.Contains(nombre)) return id == empresa;
            }
            return true;
        }

        foreach (var (nombre, valor) in context.ActionArguments)
        {
            if (!Permitido(nombre, valor) ||
                (valor is not null && valor.GetType().IsClass && valor is not string &&
                 valor.GetType().GetProperties().Any(p => p.GetIndexParameters().Length == 0 &&
                     (Cuentas.Contains(p.Name) || Empresas.Contains(p.Name)) &&
                     !Permitido(p.Name, p.GetValue(valor)))))
            {
                context.Result = new ForbidResult();
                return;
            }
        }
        await next();
    }

    internal static int Empresa(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirst("IdEmpresa")?.Value, out var id) ? id : 0;
}
