using System.Security.Claims;
using HosvetKardex.Web.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Services;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Impide inicializar una pantalla de emisión antes de que la veterinaria tenga
/// emisor y caja. Si una sucursal (ej. Quito) no tiene emisor/caja propios,
/// reutiliza la configuración fiscal activa principal de la veterinaria.
/// </summary>
public sealed class FacturacionPageAccessService
{
    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly EmisorOnboardingService _onboarding;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly NavigationManager _navigation;
    private readonly ISqlDataService _clinica;
    private readonly SessionStateService _session;

    public FacturacionPageAccessService(
        AuthenticationStateProvider authenticationStateProvider,
        EmisorOnboardingService onboarding,
        IDbContextFactory<AppDbContext> dbFactory,
        NavigationManager navigation, ISqlDataService clinica, SessionStateService session)
    {
        _authenticationStateProvider = authenticationStateProvider;
        _onboarding = onboarding;
        _dbFactory = dbFactory;
        _navigation = navigation;
        _clinica = clinica;
        _session = session;
    }

    public async Task<int> ResolveConfigurationUserIdAsync(int requestedUserId)
    {
        if (!_session.IsAuthenticated || _session.Localidad <= 0 || requestedUserId <= 0)
            return 0;

        var empresa = await AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(_clinica, _session.IdUser, _session.Localidad);
        var permitidos = await AlcanceFacturacionVeterinaria.ObtenerCuentasPermitidasAsync(_clinica, _session.IdUser, _session.Localidad);
        if (empresa <= 0 || !permitidos.Contains(requestedUserId))
            return 0;

        await using var context = await _dbFactory.CreateDbContextAsync();
        var cuentas = await context.EContaxUsuariosContexto.AsNoTracking()
            .Where(x => x.IdEmpresa == empresa && x.Estado && !x.Suspendido && permitidos.Contains(x.IdUsuario)
                && context.Usuarios.Any(u => u.IdUsuario == x.IdUsuario && u.Estado == true))
            .Select(x => x.IdUsuario).ToArrayAsync();

        // Emisor y firma pertenecen a la empresa, aunque se acceda desde otra sucursal.
        var conEmisor = await context.Emisores.AsNoTracking()
            .Where(e => e.IdEmpresa == empresa && e.Estado == true && !e.EsEmisorSistema
                && e.IdUsuario.HasValue && cuentas.Contains(e.IdUsuario.Value))
            .OrderByDescending(e => e.IdUsuario == requestedUserId)
            .ThenByDescending(e => e.Codigo)
            .Select(e => e.IdUsuario)
            .FirstOrDefaultAsync();
        if (conEmisor.HasValue)
            return conEmisor.Value;

        if (cuentas.Contains(requestedUserId))
            return requestedUserId;

        return cuentas.OrderBy(id => id).FirstOrDefault();
    }

    public async Task<int> ResolveBillingUserIdAsync(int requestedUserId)
    {
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_clinica, _session);
        var titularVinculado = await AlcanceFacturacionVeterinaria.ObtenerTitularVinculadoAsync(_clinica, _session);
        if (titularVinculado.HasValue && titulares.Contains(AlcanceFacturacionVeterinaria.BaseUsuario + _session.Localidad))
            titulares = [.. titulares, titularVinculado.Value];
        if (!titulares.Contains(requestedUserId))
            return 0;

        var empresa = await AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(_clinica, _session.IdUser, _session.Localidad);
        if (empresa <= 0)
            return 0;

        var pasoSolicitado = await _onboarding.RefreshRequirementAsync(requestedUserId);
        if (pasoSolicitado == InitialSetupStep.None)
            return requestedUserId;

        await using var context = await _dbFactory.CreateDbContextAsync();
        var candidatos = await context.Caja
            .AsNoTracking()
            .Where(c => c.IdEmpresa == empresa && c.IdUsuario.HasValue && titulares.Contains(c.IdUsuario.Value) && (c.Estado == true || c.Estado == null))
            .Select(c => c.IdUsuario!.Value)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync();

        foreach (var candidateId in candidatos)
        {
            if (await _onboarding.RefreshRequirementAsync(candidateId) == InitialSetupStep.None)
                return candidateId;
        }

        if (pasoSolicitado == InitialSetupStep.Emisor)
        {
            // Permite consultar el emisor compartido aunque su punto de emisión aún esté pendiente.
            var titularConEmisor = await context.Emisores
                .AsNoTracking()
                .Where(e => e.IdEmpresa == empresa && e.IdUsuario.HasValue && titulares.Contains(e.IdUsuario.Value)
                    && e.Estado == true && !e.EsEmisorSistema)
                .OrderBy(e => e.IdUsuario)
                .Select(e => e.IdUsuario)
                .FirstOrDefaultAsync();

            if (titularConEmisor.HasValue)
            {
                await _onboarding.RefreshRequirementAsync(titularConEmisor.Value);
                return titularConEmisor.Value;
            }
        }

        // Mantener el estado de onboarding acorde al usuario actual si nadie está configurado aún
        await _onboarding.RefreshRequirementAsync(requestedUserId);
        return requestedUserId;
    }

    public async Task<bool> EnsureConfiguredAsync()
    {
        var authenticationState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var rawId = authenticationState.User.FindFirst("IdUsuario")?.Value
                    ?? authenticationState.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!int.TryParse(rawId, out var userId))
        {
            _navigation.NavigateTo("/login", replace: true);
            return false;
        }

        var effectiveBillingUserId = await ResolveBillingUserIdAsync(userId);
        if (effectiveBillingUserId <= 0) return false;
        var requiredStep = await _onboarding.RefreshRequirementAsync(effectiveBillingUserId);
        if (requiredStep == InitialSetupStep.None)
            return true;

        var destination = requiredStep == InitialSetupStep.Emisor
            ? "/facturacion/configuracion/emisor"
            : "/facturacion/configuracion/caja";

        _navigation.NavigateTo(destination, replace: true);
        return false;
    }
}
