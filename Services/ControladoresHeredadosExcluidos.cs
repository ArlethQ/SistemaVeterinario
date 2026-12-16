using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace HosvetKardex.Web.Services;

/// <summary>
/// El módulo de facturación trae su propio inicio de sesión y registro públicos
/// (/api/auth y /api/register). La veterinaria autentica con su propia sesión y
/// no los usa, así que se retiran para que no queden expuestos sin autenticación.
/// </summary>
public sealed class ControladoresHeredadosExcluidos : IApplicationFeatureProvider<ControllerFeature>
{
    private static readonly HashSet<Type> Excluidos =
    [
        typeof(Simetric.Controllers.AuthController),
        typeof(Simetric.Controllers.RegisterController)
    ];

    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        foreach (var controlador in feature.Controllers.Where(c => Excluidos.Contains(c.AsType())).ToList())
            feature.Controllers.Remove(controlador);
    }
}
