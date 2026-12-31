using System.Text.RegularExpressions;
using Dapper;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.Data.SqlClient;
using Microsoft.JSInterop;
using SkiaSharp;

namespace HosvetKardex.Web.Services;

public class SessionStateService
{
    private const string StorageKey = "hosvet.session";
    private static readonly TimeSpan SessionTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan RememberMeTimeout = TimeSpan.FromDays(7);
    private bool _recordarme;
    private TimeSpan ActiveSessionTimeout => _recordarme ? RememberMeTimeout : SessionTimeout;
    private readonly ProtectedLocalStorage _storage;
    private readonly SessionControlService _control;
    private readonly ISqlDataService _sql;
    private readonly SesionesDocumentos _documentos;
    private readonly IJSRuntime _js;
    private Guid _sesionDocumentos;
    private DateTimeOffset? _lastActivityUtc;
    private DateTimeOffset _sessionIssuedUtc;
    private bool _esSuperadministrador;
    private readonly DemoComercialEntorno _entornoDemo;
    private readonly DemoAislamiento _aislamientoDemo;
    public DemoAcceso? AccesoDemo { get; private set; }
    internal bool EsEntornoDemo => _entornoDemo.Activo;

    public SessionStateService(ProtectedLocalStorage storage, SessionControlService control, ISqlDataService sql,
        SesionesDocumentos documentos, IJSRuntime js, DemoComercialEntorno entornoDemo, DemoAislamiento aislamientoDemo)
    {
        _storage = storage;
        _control = control;
        _sql = sql;
        _documentos = documentos;
        _js = js;
        _entornoDemo = entornoDemo;
        _aislamientoDemo = aislamientoDemo;
    }

    public int IdUser { get; private set; }
    public int TipoUser { get; private set; }
    public int EspUser { get; private set; }
    public int Localidad { get; private set; } = 1;
    public string LocalidadDescripcion { get; private set; } = string.Empty;
    public string Apostrofe { get; private set; } = string.Empty;
    public string LoginUser { get; private set; } = string.Empty;
    public string NombreUsuario { get; private set; } = string.Empty;
    public string Iniciales { get; private set; } = string.Empty;
    public int? EmpresaId { get; private set; }
    public List<FarmaciaVentaLineaInputDto>? VentaMostradorPendiente { get; set; }
    public bool IsAuthenticated =>
        !_aislamientoDemo.Activo && IdUser > 0 &&
        (!_entornoDemo.Activo || _esSuperadministrador || AccesoDemo?.VenceUtc > DateTimeOffset.UtcNow) &&
        _lastActivityUtc.HasValue &&
        DateTimeOffset.UtcNow - _lastActivityUtc.Value < ActiveSessionTimeout &&
        !_control.IsUserRevoked(IdUser, _sessionIssuedUtc);
    public bool EsAdministrador => TipoUser == 1 || (!string.IsNullOrWhiteSpace(LoginUser) && LoginUser.Equals("admin", StringComparison.OrdinalIgnoreCase));
    public bool EsSuperadministrador => IsAuthenticated && _esSuperadministrador;
    public bool EsAdministradorPlataforma => EsSuperadministrador ||
        (IsAuthenticated && TipoUser == 1 && LoginUser.Equals("admin", StringComparison.OrdinalIgnoreCase));
    public bool PuedeVerTodasLasSucursales => TipoUser is 1 or 4 or 12 || (!string.IsNullOrWhiteSpace(LoginUser) && LoginUser.Equals("admin", StringComparison.OrdinalIgnoreCase));
    public int? OrdenActiva { get; private set; }
    public int? NhclActivo { get; private set; }
    public string? PacienteActivo { get; private set; }

    public SessionUserProxy? CurrentUser => IsAuthenticated
        ? new(IdUser, NombreUsuario, Iniciales, Localidad, Apostrofe)
        : null;
    public SessionUserProxy? UsuarioActual => CurrentUser;

    public record SessionUserProxy(int IdUsuario, string NombreCompleto, string Iniciales, int IdLocalidad, string PrefijoLocalidad)
    {
        public int UserNumero => IdUsuario;
    }

    public void SeleccionarOrden(int idOrden, int nhcl, string? paciente = null)
    {
        OrdenActiva = idOrden;
        NhclActivo = nhcl;
        PacienteActivo = paciente;
        NotifyStateChanged();
    }

    public void LimpiarOrdenActiva()
    {
        OrdenActiva = null;
        NhclActivo = null;
        PacienteActivo = null;
        NotifyStateChanged();
    }

    public event Action? OnChange;
    public event Func<Task>? OnLocalidadesActualizadas;
    public event Func<Task>? OnMenusActualizados;

    public Task NotificarLocalidadesActualizadasAsync() =>
        OnLocalidadesActualizadas?.Invoke() ?? Task.CompletedTask;

    public Task NotificarMenusActualizadosAsync() =>
        OnMenusActualizados?.Invoke() ?? Task.CompletedTask;

    public async Task SetSessionAsync(UsuarioModel user, int localidad = 1, string localidadDesc = "HOSPITAL DE ESPECIALIDADES VETERINARIAS", bool recordarme = false)
    {
        var sedeUsuario = user.EsSuperadministrador ? null : await ObtenerSedeUsuarioAsync(user.UserNumero, localidad);
        if (!user.EsSuperadministrador && sedeUsuario is null)
            throw new UnauthorizedAccessException("El usuario no tiene acceso a la sucursal seleccionada.");

        AccesoDemo = _entornoDemo.Activo && !user.EsSuperadministrador
            ? await DemoComercialEntorno.ObtenerAccesoAsync(_sql, user.UserNumero) : null;
        if (_entornoDemo.Activo && !user.EsSuperadministrador && AccesoDemo is null)
            throw new UnauthorizedAccessException("Cuenta de demostración vencida o desactivada.");
        _recordarme = recordarme;
        IdUser = user.UserNumero;
        _esSuperadministrador = user.EsSuperadministrador;
        TipoUser = _esSuperadministrador ? 1 : user.UserTipoUserNumero;
        EmpresaId = sedeUsuario?.IdEmpresa;
        EspUser = user.UserEspNumero;
        LoginUser = user.UserLogin;
        NombreUsuario = user.UserNombre;
        Iniciales = string.IsNullOrWhiteSpace(user.UserIniciales) ? "HV" : user.UserIniciales.Trim();
        Localidad = localidad;
        if (!string.IsNullOrWhiteSpace(localidadDesc))
        {
            localidadDesc = System.Text.RegularExpressions.Regex.Replace(localidadDesc, @"\bUSFQ\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
        LocalidadDescripcion = localidadDesc;
        Apostrofe = localidad == 0 ? string.Empty : localidad == 2 ? "EQ" : "HV";
        OrdenActiva = null;
        NhclActivo = null;
        PacienteActivo = null;
        _lastActivityUtc = DateTimeOffset.UtcNow;
        _sessionIssuedUtc = _lastActivityUtc.Value;
        _permisosCache = null;
        await SaveAsync();
        NotifyStateChanged();
    }

    public async Task CambiarLocalidadAsync(int localidad, string localidadDesc)
    {
        if (!IsAuthenticated || localidad <= 0) return;
        if (EsSuperadministrador)
        {
            if (EmpresaId is int empresa) await SeleccionarContextoAsync(empresa, localidad);
            return;
        }
        var usuario = IdUser;
        var sede = await ObtenerSedeUsuarioAsync(usuario, localidad);
        if (sede is null || !IsAuthenticated || IdUser != usuario ||
            (EmpresaId is > 0 && EmpresaId != sede.IdEmpresa)) return;

        EmpresaId = sede.IdEmpresa;
        Localidad = localidad;
        if (!string.IsNullOrWhiteSpace(localidadDesc))
        {
            localidadDesc = System.Text.RegularExpressions.Regex.Replace(localidadDesc, @"\bUSFQ\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        }
        LocalidadDescripcion = localidadDesc;
        Apostrofe = localidad == 2 ? "EQ" : "HV";
        OrdenActiva = null;
        NhclActivo = null;
        PacienteActivo = null;
        _permisosCache = null;
        await SaveAsync();
        NotifyStateChanged();
    }

    internal async Task<bool> SeleccionarContextoAsync(int empresa, int localidad)
    {
        if (!EsSuperadministrador || empresa <= 0 || localidad <= 0) return false;
        var usuario = IdUser;
        var sede = await ObtenerContextoAsync(usuario, empresa, localidad);
        if (sede is null || !EsSuperadministrador || usuario != IdUser) return false;

        await _sql.RegistrarBitacoraAsync($"Selecciona empresa {empresa} y sucursal {localidad}: {NombreUsuario}",
            usuario, idLocalidad: localidad);
        EmpresaId = sede.IdEmpresa;
        Localidad = sede.Id;
        LocalidadDescripcion = sede.Nombre;
        Apostrofe = localidad == 2 ? "EQ" : "HV";
        OrdenActiva = null;
        NhclActivo = null;
        PacienteActivo = null;
        _permisosCache = null;
        await SaveAsync();
        NotifyStateChanged();
        return true;
    }

    private Task<SucursalSuperadministracion?> ObtenerContextoAsync(int usuario, int empresa, int localidad) =>
        _sql.QueryFirstOrDefaultAsync<SucursalSuperadministracion>(SuperadministracionService.SucursalesSql +
            " AND e.idEmpresa = @Empresa AND l.loc_id = @Localidad", new { Usuario = usuario, Empresa = empresa, Localidad = localidad });

    private sealed class SedeUsuarioSesion
    {
        public int IdLocalidad { get; set; }
        public int? IdEmpresa { get; set; }
    }

    // La empresa se resuelve desde la localidad autorizada del usuario, no desde
    // los valores enviados por la pantalla o guardados anteriormente en el navegador.
    private Task<SedeUsuarioSesion?> ObtenerSedeUsuarioAsync(int usuario, int localidad) =>
        _sql.QueryFirstOrDefaultAsync<SedeUsuarioSesion>("""
            SELECT l.loc_id AS IdLocalidad, l.idEmpresa AS IdEmpresa
            FROM dbo.vt_usuarios u
            JOIN dbo.vt_localidades l ON l.loc_id = @Localidad
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A' AND
            """ + " " + AuthService.AlcanceLocalidadUsuario, new { Usuario = usuario, Localidad = localidad });

    public async Task<bool> RestoreAsync()
    {
        if (_aislamientoDemo.Activo || DemoAislamiento.EnActividadDemo) return false;
        if (IsAuthenticated)
        {
            // Recupera también las sesiones normales abiertas antes de guardar EmpresaId.
            if (!EsSuperadministrador && EmpresaId is null && Localidad > 0)
            {
                var usuario = IdUser;
                var localidad = Localidad;
                var sede = await ObtenerSedeUsuarioAsync(usuario, localidad);
                if (sede is null || !IsAuthenticated || IdUser != usuario || Localidad != localidad)
                    return false;
                EmpresaId = sede.IdEmpresa;
            }
            return true;
        }

        try
        {
            var result = await _storage.GetAsync<PersistedSession>(StorageKey);
            if (!result.Success || result.Value is null || result.Value.ExpiresUtc <= DateTimeOffset.UtcNow)
            {
                await _storage.DeleteAsync(StorageKey);
                return false;
            }

            var saved = result.Value;
            if (!string.Equals(saved.ServerInstanceId, _control.ServerInstanceId, StringComparison.Ordinal))
            {
                await _storage.DeleteAsync(StorageKey);
                return false;
            }

            var sedeUsuario = saved.EsSuperadministrador ? null : await ObtenerSedeUsuarioAsync(saved.IdUser, saved.Localidad);
            if (saved.EsSuperadministrador
                ? !await EsSuperadministradorActivoAsync(saved.IdUser)
                : sedeUsuario is null || (saved.EmpresaId is > 0 && saved.EmpresaId != sedeUsuario.IdEmpresa))
            {
                await _storage.DeleteAsync(StorageKey);
                return false;
            }
            AccesoDemo = _entornoDemo.Activo && !saved.EsSuperadministrador
                ? await DemoComercialEntorno.ObtenerAccesoAsync(_sql, saved.IdUser) : null;
            if (_entornoDemo.Activo && !saved.EsSuperadministrador && AccesoDemo is null)
            {
                ClearSession(); await _storage.DeleteAsync(StorageKey); return false;
            }
            IdUser = saved.IdUser;
            _esSuperadministrador = saved.EsSuperadministrador;
            TipoUser = saved.TipoUser;
            EspUser = saved.EspUser;
            Localidad = saved.Localidad;
            LocalidadDescripcion = saved.LocalidadDescripcion;
            Apostrofe = saved.Apostrofe;
            LoginUser = saved.LoginUser;
            NombreUsuario = saved.NombreUsuario;
            Iniciales = saved.Iniciales;
            EmpresaId = sedeUsuario?.IdEmpresa;
            if (_esSuperadministrador)
            {
                var sede = saved.EmpresaId is int empresa ? await ObtenerContextoAsync(saved.IdUser, empresa, saved.Localidad) : null;
                EmpresaId = sede?.IdEmpresa;
                Localidad = sede?.Id ?? 0;
                LocalidadDescripcion = sede?.Nombre ?? string.Empty;
                if (sede is null) Apostrofe = string.Empty;
            }
            _recordarme = saved.Recordarme;
            _lastActivityUtc = saved.ExpiresUtc - ActiveSessionTimeout;
            _sessionIssuedUtc = saved.IssuedUtc ?? _lastActivityUtc.Value;
            _sesionDocumentos = saved.SesionDocumentos;
            if (_control.IsUserRevoked(IdUser, _sessionIssuedUtc))
            {
                ClearSession();
                await _storage.DeleteAsync(StorageKey);
                return false;
            }
            NotifyStateChanged();
            return true;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            await _storage.DeleteAsync(StorageKey);
            return false;
        }
    }

    internal async Task<bool> EsSuperadministradorActivoAsync(int usuario) =>
        await _sql.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.vt_usuarios u
            JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
            WHERE u.user_numero = @Usuario AND u.user_estado = 'A'
              AND r.tipuser_es_superadmin = 1 AND ISNULL(r.tipuser_estado, 'A') = 'A';
            """, new { Usuario = usuario }) == 1;

    internal async Task<bool> PuedeAdministrarEmpresasAsync()
    {
        var actor = IdUser;
        return EsSuperadministrador && await EsSuperadministradorActivoAsync(actor) &&
            EsSuperadministrador && IdUser == actor;
    }

    private DateTimeOffset? _lastPersistedUtc;
    private (int UserId, PermisosNavegacion Permisos, DateTimeOffset ExpiraUtc, long Version)? _permisosCache;

    internal PermisosNavegacion? ObtenerPermisosCache(int userId) =>
        _permisosCache is { } c &&
        c.UserId == userId &&
        c.Version == _control.PermisosVersion &&
        DateTimeOffset.UtcNow < c.ExpiraUtc
            ? c.Permisos
            : null;

    internal void GuardarPermisosCache(int userId, PermisosNavegacion permisos) =>
        _permisosCache = (userId, permisos, DateTimeOffset.UtcNow.AddSeconds(20), _control.PermisosVersion);

    internal void InvalidatePermissions() => _control.InvalidatePermissions();
    internal void RevokeUser(int idUser) => _control.RevokeUser(idUser);

    public void ClearFromBrowserWipe()
    {
        if (IdUser <= 0) return;
        ClearSession();
        NotifyStateChanged();
    }

    public async Task<bool> ValidateAndTouchAsync()
    {
        if (!IsAuthenticated)
        {
            await LogoutAsync();
            return false;
        }

        if (_entornoDemo.Activo && !EsSuperadministrador)
        {
            AccesoDemo = await DemoComercialEntorno.ObtenerAccesoAsync(_sql, IdUser);
            if (AccesoDemo is null) { await LogoutAsync(); return false; }
        }
        var ahora = DateTimeOffset.UtcNow;
        _lastActivityUtc = ahora;
        if (!_lastPersistedUtc.HasValue || (ahora - _lastPersistedUtc.Value) >= TimeSpan.FromSeconds(60))
        {
            await SaveAsync();
        }
        return true;
    }

    public async Task LogoutAsync()
    {
        ClearSession();
        await _storage.DeleteAsync(StorageKey);
        NotifyStateChanged();
    }

    private async Task SaveAsync()
    {
        if (_sesionDocumentos == Guid.Empty) _sesionDocumentos = Guid.NewGuid();
        var expiracion = _lastActivityUtc!.Value.Add(ActiveSessionTimeout);
        _documentos.Guardar(_sesionDocumentos,
            new SesionDocumento(IdUser, Localidad, EmpresaId, _esSuperadministrador, _sessionIssuedUtc), expiracion);
        _lastPersistedUtc = DateTimeOffset.UtcNow;
        await _storage.SetAsync(StorageKey, new PersistedSession(
            IdUser, TipoUser, EspUser, Localidad, LocalidadDescripcion, Apostrofe,
            LoginUser, NombreUsuario, Iniciales, expiracion, _sessionIssuedUtc,
            _control.ServerInstanceId, _esSuperadministrador, EmpresaId, _sesionDocumentos, _recordarme));
        await _js.InvokeVoidAsync("hosvetDocumentos.iniciarSesion", _sesionDocumentos.ToString("N"));
    }

    internal async Task<bool> RestaurarParaDocumentosAsync(SesionDocumento sesion)
    {
        if (sesion.Localidad <= 0 || _control.IsUserRevoked(sesion.Usuario, sesion.Inicio)) return false;
        if (sesion.Superadministrador)
        {
            if (sesion.Empresa is not int empresa || await ObtenerContextoAsync(sesion.Usuario, empresa, sesion.Localidad) is null)
                return false;
        }
        else
        {
            var sede = await ObtenerSedeUsuarioAsync(sesion.Usuario, sesion.Localidad);
            if (sede is null || (sesion.Empresa is > 0 && sesion.Empresa != sede.IdEmpresa)) return false;
            sesion = sesion with { Empresa = sede.IdEmpresa };
        }

        AccesoDemo = _entornoDemo.Activo && !sesion.Superadministrador
            ? await DemoComercialEntorno.ObtenerAccesoAsync(_sql, sesion.Usuario) : null;
        if (_entornoDemo.Activo && !sesion.Superadministrador && AccesoDemo is null) return false;
        IdUser = sesion.Usuario;
        Localidad = sesion.Localidad;
        EmpresaId = sesion.Empresa;
        _esSuperadministrador = sesion.Superadministrador;
        _sessionIssuedUtc = sesion.Inicio;
        _lastActivityUtc = DateTimeOffset.UtcNow;
        return true;
    }

    private void ClearSession()
    {
        _documentos.Cerrar(_sesionDocumentos);
        _sesionDocumentos = Guid.Empty;
        IdUser = 0;
        TipoUser = 0;
        Localidad = 0;
        EmpresaId = null;
        _esSuperadministrador = false;
        EspUser = 0;
        LoginUser = string.Empty;
        NombreUsuario = string.Empty;
        Iniciales = string.Empty;
        Apostrofe = string.Empty;
        LocalidadDescripcion = string.Empty;
        OrdenActiva = null;
        NhclActivo = null;
        PacienteActivo = null;
        _lastActivityUtc = null;
        _lastPersistedUtc = null;
        _sessionIssuedUtc = default;
        _permisosCache = null;
    }

    private void NotifyStateChanged() => OnChange?.Invoke();

    public sealed record PersistedSession(
        int IdUser, int TipoUser, int EspUser, int Localidad, string LocalidadDescripcion,
        string Apostrofe, string LoginUser, string NombreUsuario, string Iniciales,
        DateTimeOffset ExpiresUtc, DateTimeOffset? IssuedUtc = null, string? ServerInstanceId = null,
        bool EsSuperadministrador = false, int? EmpresaId = null, Guid SesionDocumentos = default,
        bool Recordarme = false);
}

public interface IAuthService
{
    Task<(bool Exito, string Mensaje, UsuarioModel? Usuario, IReadOnlyList<CatalogoItemGenericoDto>? Sucursales)> LoginAsync(string username, string password, int localidad, bool recordarme = false);
    Task<List<MenuItemModel>> ObtenerMenuUsuarioAsync(int idUser, int tipoUser);
    Task<List<RolUsuarioModel>> ObtenerRolesAsync();
    Task<List<UsuarioModel>> ObtenerUsuariosParaPermisosAsync();
    Task<List<MenuItemModel>> ObtenerMenusAdministracionAsync();
    Task<List<MenuItemModel>> ObtenerGruposMenuAsync();
    Task<HashSet<int>> ObtenerAccesosUsuarioAsync(int idUser);
    Task<HashSet<int>> ObtenerAccesosRolAsync(int idRol);
    Task<bool> GuardarRolConPermisosAsync(RolUsuarioModel rol, IReadOnlyCollection<int> menuIds, int adminId);
    Task<(bool Exito, string Mensaje)> EliminarRolAsync(int idRol, int adminId);
    Task<PermisosNavegacion> ObtenerPermisosNavegacionAsync(string? ruta);
    Task<(bool Puede, string Motivo)> ValidarCambioRolUsuarioAsync(int idUser, int nuevoRolId, IReadOnlyCollection<int>? nuevasEspecialidades = null);
    Task<(bool Exito, string Mensaje)> GuardarRolYAccesosAsync(int idUser, int tipoUser, IReadOnlyCollection<int> menuIds, int adminId, bool usarPermisosRol = false);
    Task<bool> GuardarRolAsync(RolUsuarioModel rol, int adminId);
    Task<bool> GuardarMenuAsync(MenuItemModel menu, int adminId);
    Task<bool> GuardarOrdenMenusAsync(IReadOnlyCollection<MenuItemModel> menus, int adminId);
    Task<(bool Exito, string Mensaje)> EliminarMenuAsync(int menuId, int adminId);
    Task<List<MenuItemModel>> ObtenerMenuLateralPersonalizadoAsync(int? localidadId = null, int? idUser = null);
    Task<List<MenuItemModel>> ObtenerMenusEmpresaAsync(int? localidadId = null, int? idUser = null);
    Task<List<MenuPlantillaModel>> ObtenerPlantillasMenuAsync(int? localidadId = null, int? idUser = null);
    Task<(bool Exito, string Mensaje, int? Id)> GuardarPlantillaMenuAsync(string nombre, string? descripcion, IReadOnlyCollection<MenuItemModel> items, int? idExistente, bool activar, int adminId, int? localidadId = null);
    Task<(bool Exito, string Mensaje)> ActivarPlantillaMenuAsync(int plantillaId, int adminId, int? localidadId = null);
    Task<(bool Exito, string Mensaje)> DesactivarPlantillaMenuAsync(int adminId, int? localidadId = null);
    Task<(bool Exito, string Mensaje)> EliminarPlantillaMenuAsync(int plantillaId, int adminId, int? localidadId = null);
    Task<List<MenuIconoEmpresaModel>> ObtenerIconosMenuEmpresaAsync(int? localidadId = null, int? idUser = null);
    Task<(bool Exito, string Mensaje, MenuIconoEmpresaModel? Icono)> GuardarIconoMenuEmpresaAsync(string etiqueta, string tipo, string? claseBi, byte[]? archivoImagen, int adminId, int? localidadId = null);
    Task<(bool Exito, string Mensaje)> EliminarIconoMenuEmpresaAsync(int iconoId, int adminId, int? localidadId = null);
    Task<List<UsuarioAdministracionModel>> ObtenerUsuariosAdministracionAsync();
    Task<(string? Correo, string? Rol)> ObtenerDatosMiPerfilAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerEspecialidadesUsuarioAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesUsuarioAsync(bool soloEmpresa = false, int usuarioAdministradoId = 0);
    Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesPorUsuarioAsync(string username, CancellationToken cancellationToken = default);
    Task<List<int>> ObtenerLocalidadesAsignadasAsync(int idUser);
    Task<List<int>> ObtenerEspecialidadesAsignadasAsync(int idUser);
    Task<(bool Exito, string Mensaje)> GuardarUsuarioAdministracionAsync(UsuarioAdministracionModel usuario, string? claveTemporal, int adminId);
    Task<(bool Exito, string Mensaje)> CrearAdministradorEmpresaAsync(int empresaId, string nombre, string login, string correo, string claveTemporal);
    Task<(bool Exito, string Mensaje)> CambiarEstadoUsuarioAsync(int idUser, bool activo, int adminId);
    Task<(bool Exito, string Mensaje)> RestablecerClaveUsuarioAsync(int idUser, string nuevaClave, int adminId);
}

public class AuthService : IAuthService
{
    private const int MaxLoginAttempts = 5;
    private static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(15);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LoginAttempt> LoginAttempts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISqlDataService _sql;
    private readonly SessionStateService _session;

    public AuthService(ISqlDataService sql, SessionStateService session)
    {
        _sql = sql;
        _session = session;
    }

    public async Task<(bool Exito, string Mensaje, UsuarioModel? Usuario, IReadOnlyList<CatalogoItemGenericoDto>? Sucursales)> LoginAsync(string username, string password, int localidad, bool recordarme = false)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return (false, "Los datos introducidos no son válidos.", null, null);

        string loginKey = username.Trim().ToUpperInvariant();
        if (LoginAttempts.TryGetValue(loginKey, out var attempt) &&
            attempt.WindowStartedUtc.Add(LoginWindow) > DateTimeOffset.UtcNow &&
            attempt.Count >= MaxLoginAttempts)
        {
            return (false, "No fue posible iniciar sesión. Inténtalo nuevamente más tarde.", null, null);
        }

        string claveHash = _sql.HashPasswordSha1(password);

        const string query = @"
            SELECT
                user_numero AS UserNumero,
                RTRIM(ISNULL(user_login, '')) AS UserLogin,
                RTRIM(ISNULL(user_nombre, '')) AS UserNombre,
                RTRIM(ISNULL(user_iniciales, '')) AS UserIniciales,
                ISNULL(user_tipouser_numero, 1) AS UserTipoUserNumero,
                ISNULL(user_esp_numero, 1) AS UserEspNumero,
                RTRIM(ISNULL(user_estado, 'A')) AS UserEstado,
                user_fechacambio AS UserFechaCambio,
                user_observaciones AS UserObservaciones,
                CONVERT(bit, ISNULL(r.tipuser_es_superadmin, 0)) AS EsSuperadministrador,
                NULLIF(RTRIM(u.user_clave_segura), '') AS ClaveSegura
            FROM vt_usuarios u
            LEFT JOIN vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
            WHERE user_estado = 'A'
              AND (user_login = @Login OR user_email = @Login)
              AND ((ISNULL(r.tipuser_es_superadmin, 0) = 0 AND (NULLIF(RTRIM(u.user_clave_segura), '') IS NOT NULL OR user_clave = @Clave))
                OR (r.tipuser_es_superadmin = 1 AND ISNULL(r.tipuser_estado, 'A') = 'A'))
            ORDER BY CASE WHEN user_login = @Login THEN 0 ELSE 1 END, user_numero";

        // Las cuentas de suscripción con un usuario personalizado no usan el correo
        // compartido como alias de inicio de sesión.
        var tieneLoginSolo = await _sql.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH(N'dbo.vt_usuarios', N'user_login_solo') IS NOT NULL THEN 1 ELSE 0 END") == 1;
        var consultaLogin = tieneLoginSolo
            ? query.Replace("user_email = @Login", "(user_email = @Login AND ISNULL(u.user_login_solo,0)=0)")
            : query;
        var candidatos = await _sql.QueryAsync<UsuarioModel>(consultaLogin, new { Login = username.Trim(), Clave = claveHash });
        var user = candidatos.FirstOrDefault(c =>
            (!c.EsSuperadministrador && string.IsNullOrEmpty(c.ClaveSegura)) ||
            SuperadministracionService.VerificarClave(c.UserLogin, c.ClaveSegura, password));
        if (user is null)
        {
            LoginAttempts.AddOrUpdate(
                loginKey,
                _ => new LoginAttempt(1, DateTimeOffset.UtcNow),
                (_, current) => current.WindowStartedUtc.Add(LoginWindow) <= DateTimeOffset.UtcNow
                    ? new LoginAttempt(1, DateTimeOffset.UtcNow)
                    : current with { Count = current.Count + 1 });
            await _sql.RegistrarBitacoraAsync($"Datos introducidos no válidos: {username}", 0);
            return (false, "Los datos introducidos no son válidos.", null, null);
        }

        user.ClaveSegura = null;
        if (_session.EsEntornoDemo && !user.EsSuperadministrador && await DemoComercialEntorno.ObtenerAccesoAsync(_sql, user.UserNumero) is null)
            return (false, "Tu cuenta de demostración no está activa o ha vencido. Solicita un nuevo acceso.", null, null);
        if (await _session.RestoreAsync() && _session.IsAuthenticated && _session.IdUser != user.UserNumero)
        {
            await _sql.RegistrarBitacoraAsync(
                $"Inicio de sesión bloqueado en mismo navegador (sesión activa: {_session.NombreUsuario}): {user.UserNombre}",
                user.UserNumero);
            return (false, $"Ya existe una sesión activa en este navegador ({_session.NombreUsuario}). Cierra esa sesión antes de iniciar con otra cuenta.", null, null);
        }

        if (user.EsSuperadministrador)
        {
            LoginAttempts.TryRemove(loginKey, out _);
            await _sql.RegistrarBitacoraAsync($"Ingresa como superadministrador: {user.UserNombre}", user.UserNumero);
            await _session.SetSessionAsync(user, 0, string.Empty, recordarme);
            return (true, "Bienvenido", user, null);
        }

        if (!user.UserLogin.Equals("admin", StringComparison.OrdinalIgnoreCase))
            await VincularEmpresaPorAsignacionesAsync(user.UserNumero);

        const string localidadQuery = @"
            SELECT l.loc_id AS Id, RTRIM(ISNULL(l.loc_descripcion, '')) AS Descripcion
            FROM vt_localidades l
            INNER JOIN vt_usuarios u ON u.user_numero = @IdUsuario
            WHERE u.user_estado = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND " + AlcanceLocalidadUsuario + @"
            ORDER BY l.loc_id";
        var localidadesAutorizadas = (await _sql.QueryAsync<CatalogoItemGenericoDto>(
            localidadQuery,
            new { IdUsuario = user.UserNumero })).ToList();
        if (localidad <= 0)
            return (false, "Selecciona una de tus sucursales para iniciar sesión.", null, localidadesAutorizadas);
        var localidadAutorizada = localidadesAutorizadas.FirstOrDefault(l => l.Id == localidad);
        if (localidadAutorizada is null || string.IsNullOrWhiteSpace(localidadAutorizada.Descripcion))
        {
            await _sql.RegistrarBitacoraAsync(
                $"Acceso rechazado a localidad {localidad}: {user.UserNombre}",
                user.UserNumero);
            return (false, "El usuario no tiene acceso a la sucursal seleccionada.", null, localidadesAutorizadas);
        }

        LoginAttempts.TryRemove(loginKey, out _);
        await _sql.RegistrarBitacoraAsync($"Ingresa al Sistema: {user.UserNombre}", user.UserNumero, idLocalidad: localidadAutorizada.Id);
        await _session.SetSessionAsync(user, localidadAutorizada.Id, localidadAutorizada.Descripcion, recordarme);

        return (true, "Bienvenido", user, null);
    }

    private sealed record LoginAttempt(int Count, DateTimeOffset WindowStartedUtc);

    private static bool _modulosSincronizados;
    private static bool _estructuraMenuAsegurada;
    private static volatile bool _tablaIconosMenuAsegurada;

    private async Task AsegurarTablaIconosMenuEmpresaAsync()
    {
        if (_tablaIconosMenuAsegurada) return;
        const string sql = @"
            IF OBJECT_ID('dbo.vt_menu_iconos_empresa', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_menu_iconos_empresa (
                    id INT IDENTITY(1,1) PRIMARY KEY,
                    idEmpresa INT NOT NULL,
                    etiqueta NVARCHAR(60) NOT NULL,
                    tipo VARCHAR(16) NOT NULL,
                    valor NVARCHAR(MAX) NOT NULL,
                    fecha_creacion DATETIME2 NOT NULL CONSTRAINT DF_vt_menu_iconos_emp_crea DEFAULT (SYSUTCDATETIME())
                );
                CREATE INDEX IX_vt_menu_iconos_empresa_emp ON dbo.vt_menu_iconos_empresa (idEmpresa);
            END;";
        await _sql.ExecuteAsync(sql);
        _tablaIconosMenuAsegurada = true;
    }

    private async Task AsegurarEstructuraMenuAsync()
    {
        if (_estructuraMenuAsegurada) return;
        const string crearColumnas = @"
            IF COL_LENGTH('vt_menuDinamico', 'organizacionPersonalizada') IS NULL
                ALTER TABLE vt_menuDinamico ADD organizacionPersonalizada BIT NOT NULL CONSTRAINT DF_vt_menuDinamico_organizacionPersonalizada DEFAULT (0);
            IF COL_LENGTH('vt_menuDinamico', 'ordenMenu') IS NULL
                ALTER TABLE vt_menuDinamico ADD ordenMenu INT NOT NULL CONSTRAINT DF_vt_menuDinamico_ordenMenu DEFAULT (0);
            IF OBJECT_ID('dbo.vt_menu_plantillas', 'U') IS NULL
                CREATE TABLE dbo.vt_menu_plantillas (
                    id INT IDENTITY(1,1) PRIMARY KEY,
                    idEmpresa INT NULL,
                    nombre NVARCHAR(120) NOT NULL,
                    descripcion NVARCHAR(250) NULL,
                    items_json NVARCHAR(MAX) NOT NULL,
                    es_activa BIT NOT NULL CONSTRAINT DF_vt_menu_plantillas_activa DEFAULT (0),
                    es_predeterminada BIT NOT NULL CONSTRAINT DF_vt_menu_plantillas_predet DEFAULT (0),
                    fecha_creacion DATETIME2 NOT NULL CONSTRAINT DF_vt_menu_plantillas_crea DEFAULT (SYSUTCDATETIME()),
                    fecha_actualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_menu_plantillas_act DEFAULT (SYSUTCDATETIME())
                );
            IF COL_LENGTH('dbo.vt_menu_plantillas', 'idEmpresa') IS NULL
                ALTER TABLE dbo.vt_menu_plantillas ADD idEmpresa INT NULL;";
        await _sql.ExecuteAsync(crearColumnas);
        await _sql.ExecuteAsync("UPDATE dbo.vt_menu_plantillas SET idEmpresa = 1 WHERE idEmpresa IS NULL;");
        _estructuraMenuAsegurada = true;
    }

    private async Task AsegurarCatalogoModulosCompletoAsync()
    {
        if (_modulosSincronizados) return;
        const string sql = @"
            DECLARE @Modulos TABLE (
                Sec INT,
                Descripcion VARCHAR(50),
                Padre INT,
                Url VARCHAR(150)
            );

            INSERT INTO vt_menuDinamico (secNuevoMenu, descripcion, padreNuevoMenu, habilitado, url)
            SELECT grupos.Sec, grupos.Descripcion, 0, 1, ''
            FROM (VALUES (1, 'General'), (2, 'Admisión'), (3, 'Kardex clínico'),
                         (4, 'Hospitalización 24h'), (5, 'Quirófano y anestesia'),
                         (6, 'Consulta e historia'), (8, 'Laboratorio e imagen'),
                         (9, 'Facturación'), (10, 'Contabilidad'),
                         (11, 'Configuración clínica'), (12, 'Seguridad'), (13, 'Enfermería'),
                         (14, 'Organización'), (16, 'Petshop'), (17, 'Peluquería'), (18, 'Feedback')) grupos(Sec, Descripcion)
            WHERE NOT EXISTS (SELECT 1 FROM vt_menuDinamico m
                              WHERE m.secNuevoMenu = grupos.Sec AND ISNULL(LTRIM(RTRIM(m.url)), '') = '');

            INSERT INTO @Modulos (Sec, Descripcion, Padre, Url) VALUES
                (101, 'Dashboard', 1, 'dashboard'),
                (102, 'Planes y suscripciones', 1, 'suscripciones'),
                (201, 'Clientes, tutores y mascotas', 2, 'admision/clientes-pacientes'),
                (202, 'Recepción de órdenes', 2, 'admision/ordenes'),
                (203, 'Agenda de citas', 2, 'admision/citas'),
                (204, 'Triaje de ingreso', 13, 'admision/triaje'),
                (205, 'Recordatorios', 2, 'gestion/recordatorios'),
                (301, 'Bandeja de órdenes', 4, 'kardex/ordenes'),
                (302, 'Kardex enfermería', 4, 'kardex/enfermeria'),
                (303, 'Signos y balance hídrico', 4, 'kardex/signos'),
                (401, 'Ficha de hospitalización', 4, 'hospitalizacion/ficha'),
                (403, 'Transfusiones sanguíneas', 4, 'hospitalizacion/fichas-complementarias'),
                (404, 'Epicrisis', 4, 'hospitalizacion/epicrisis'),
                (404, 'Calculadora de infusiones', 4, 'hospitalizacion/calculadora-infusiones'),
                (503, 'Pausa de seguridad', 5, 'quirofano/pausa-seguridad'),
                (504, 'Monitorización de operación', 5, 'quirofano/monitorizacion-anestesia'),
                (505, 'Protocolo quirúrgico', 5, 'quirofano/protocolo'),
                (506, 'Sala de recuperación', 5, 'quirofano/recuperacion'),
                (601, 'Anamnesis', 6, 'consulta/fichamedica'),
                (602, 'Apuntes a historias', 6, 'consulta/historial/apuntes'),
                (604, 'Evolución médica', 4, 'consulta/evoluciones'),
                (605, 'Recetario médico', 6, 'consulta/recetario'),
                (606, 'Recetas sin orden', 6, 'consulta/recetario/sin-orden'),
                (607, 'Consentimientos y alta', 4, 'consulta/autorizaciones'),
                (608, 'Seguimiento clínico', 6, 'seguimiento/clinico'),
                (609, 'Expediente / Lotes fichas', 6, 'consulta/imprimir-fichas'),
                (610, 'Historial del paciente', 6, 'consulta/historial'),
                (701, 'Operaciones clínicas', 7, 'operaciones/clinicas'),
                (702, 'Programación clínica', 7, 'programacion/clinica'),
                (801, 'Órdenes de laboratorio', 8, 'diagnostico/laboratorio'),
                (802, 'Rayos X y ecografía', 8, 'diagnostico/imagenologia'),
                (803, 'Bandeja de resultados', 8, 'diagnostico/bandeja'),
                (901, 'Pre-facturación veterinaria', 9, 'facturacion/proformas'),
                (902, 'Productos y servicios', 9, 'facturacion/productos'),
                (903, 'Nueva factura electrónica', 9, 'facturacion/nueva'),
                (904, 'Facturas emitidas', 9, 'facturas'),
                (905, 'Nota de crédito', 9, 'facturacion/nota-credito'),
                (906, 'Notas de crédito emitidas', 9, 'facturacion/notas-credito-generadas'),
                (907, 'Nota de débito', 9, 'facturacion/nota-debito'),
                (908, 'Notas de débito emitidas', 9, 'facturacion/notas-debito-generadas'),
                (909, 'Guía de remisión', 9, 'facturacion/guia-remision'),
                (910, 'Guías emitidas', 9, 'facturacion/guias-remision-generadas'),
                (911, 'Importar compra / retención', 9, 'compras/importar-xml'),
                (912, 'Retenciones', 9, 'facturacion/retenciones-generadas'),
                (913, 'Recargar documentos', 9, 'contabilidad/compra-documentos'),
                (1217, 'Consultar saldo en panel principal', 9, 'contabilidad/saldo-documentos'),
                (914, 'Liquidación de compra', 9, 'compras/nueva-liquidacion'),
                (915, 'Liquidaciones emitidas', 9, 'compras/liquidaciones-generadas'),
                (916, 'Configurar emisor', 9, 'facturacion/configuracion/emisor'),
                (917, 'Firma electrónica', 9, 'facturacion/configuracion/firma'),
                (918, 'Caja y secuenciales', 9, 'facturacion/configuracion/caja'),
                (1001, 'Inicio contable', 10, 'contabilidad'),
                (1002, 'Cuentas por cobrar y abonos', 10, 'contabilidad/cuentas-por-cobrar'),
                (1003, 'Clientes contables', 10, 'contabilidad/clientes'),
                (1004, 'Proveedores', 10, 'contabilidad/proveedores'),
                (1005, 'Importar compras', 10, 'contabilidad/compras/importar-xml'),
                (1006, 'Órdenes de compra', 10, 'contabilidad/compras/ordenes'),
                (1007, 'Recepciones de compra', 10, 'contabilidad/compras/recepciones'),
                (1008, 'Inventario y kardex', 10, 'contabilidad/inventarios'),
                (1009, 'Bodegas', 10, 'contabilidad/inventarios/bodegas'),
                (1010, 'Reportes contables', 10, 'contabilidad/reportes/documentos'),
                (1011, 'Parametrización', 10, 'contabilidad/parametrizacion'),
                (1012, 'Configuración contable', 10, 'contabilidad/configuracion/general'),
                (1013, 'Usuarios contables', 10, 'contabilidad/administracion/usuarios'),
                (1014, 'Roles y permisos contables', 10, 'contabilidad/administracion/roles'),
                (1016, 'Nueva factura contable', 10, 'contabilidad/facturacion/nueva'),
                (1017, 'Documentos contables', 10, 'contabilidad/facturacion/documentos'),
                (1018, 'Productos contables', 10, 'contabilidad/productos'),
                (1019, 'Categorías contables', 10, 'contabilidad/configuracion/categorias'),
                (1020, 'Emisor contable', 10, 'contabilidad/emisor'),
                (1021, 'Organización contable', 10, 'contabilidad/organizacion'),
                (1022, 'Perfil contable', 10, 'contabilidad/perfil'),
                (1023, 'Cotizaciones', 10, 'contabilidad/cotizaciones'),
                (1024, 'Auditoría SQL', 10, 'contabilidad/administracion/auditoria-sql'),
                (1025, 'Cajas y secuencias contables', 10, 'contabilidad/administracion/cajas-secuencias'),
                (1026, 'Formas de pago', 10, 'contabilidad/administracion/formas-pago'),
                (1027, 'Identificaciones', 10, 'contabilidad/administracion/identificaciones'),
                (1028, 'Impuestos', 10, 'contabilidad/administracion/impuestos'),
                (1029, 'Historial de compras', 10, 'contabilidad/historial-compras'),
                (1030, 'Operaciones de inventario', 10, 'contabilidad/inventarios/operaciones'),
                (1031, 'Reportes de inventario', 10, 'contabilidad/inventarios/reportes'),
                (1032, 'Historial de inicios de sesión', 10, 'contabilidad/administracion/logs-inicio'),
                (1033, 'Retenciones contables', 10, 'contabilidad/administracion/retenciones'),
                (1034, 'Roles internos contables', 10, 'contabilidad/administracion/roles-internos'),
                (1035, 'Estado de cuenta de clientes', 10, 'contabilidad/cuentas-por-cobrar/estado-cuenta'),
                (1036, 'Guías de remisión contables', 10, 'contabilidad/facturacion/guia-remision'),
                (1037, 'Guías de remisión emitidas', 10, 'contabilidad/facturacion/guias-remision-generadas'),
                (1038, 'Firma contable', 10, 'contabilidad/configuracion/firma'),
                (1039, 'Liquidación de compra contable', 10, 'contabilidad/compras/nueva-liquidacion'),
                (1040, 'Liquidaciones de compra emitidas', 10, 'contabilidad/compras/liquidaciones-generadas'),
                (1041, 'Reportes de actividad', 10, 'contabilidad/reportes/logs'),
                (1042, 'Nota de crédito contable', 10, 'contabilidad/facturacion/nota-credito'),
                (1043, 'Notas de crédito emitidas', 10, 'contabilidad/facturacion/notas-credito-generadas'),
                (1044, 'Nota de débito contable', 10, 'contabilidad/facturacion/nota-debito'),
                (1045, 'Notas de débito emitidas', 10, 'contabilidad/facturacion/notas-debito-generadas'),
                (1046, 'Puntos de emisión', 10, 'contabilidad/configuracion/puntos-emision'),
                (1047, 'Retenciones emitidas', 10, 'contabilidad/facturacion/retenciones-generadas'),
                (1049, 'Tipos de cliente', 10, 'contabilidad/configuracion/tipos-cliente'),
                (1050, 'Usuarios de la empresa', 10, 'contabilidad/usuarios'),
                (1051, 'Asignar stock a productos', 10, 'contabilidad/inventarios/asignar-stock'),
                (1060, 'Plan de cuentas', 10, 'contabilidad/libros/plan-cuentas'),
                (1080, 'Configuración de asientos', 10, 'contabilidad/libros/configuracion-asientos'),
                (1061, 'Asientos contables', 10, 'contabilidad/libros/asientos'),
                (1081, 'Asientos pendientes', 10, 'contabilidad/libros/asientos-pendientes'),
                (1062, 'Libro diario', 10, 'contabilidad/libros/libro-diario'),
                (1063, 'Libro mayor', 10, 'contabilidad/libros/libro-mayor'),
                (1064, 'Balance de comprobación', 10, 'contabilidad/libros/balance-comprobacion'),
                (1065, 'Balance general', 10, 'contabilidad/libros/balance-general'),
                (1066, 'Estado de resultados', 10, 'contabilidad/libros/estado-resultados'),
                (1067, 'Flujo de efectivo', 10, 'contabilidad/libros/flujo-efectivo'),
                (1085, 'Anexo Transaccional (ATS)', 10, 'contabilidad/libros/ats'),
                (1068, 'Bancos y conciliación', 10, 'contabilidad/bancos'),
                (1069, 'Anticipos', 10, 'contabilidad/anticipos'),
                (1070, 'Registro de activos', 10, 'contabilidad/activos-fijos/registro'),
                (1071, 'Categorías de activos', 10, 'contabilidad/activos-fijos/categorias'),
                (1072, 'Movimientos de activos', 10, 'contabilidad/activos-fijos/movimientos'),
                (1073, 'Depreciación mensual', 10, 'contabilidad/activos-fijos/depreciacion'),
                (1074, 'Reportes de activos', 10, 'contabilidad/activos-fijos/reportes'),
                (1075, 'Registro de intangibles', 10, 'contabilidad/activos-fijos/intangibles/registro'),
                (1076, 'Categorías de intangibles', 10, 'contabilidad/activos-fijos/intangibles/categorias'),
                (1077, 'Movimientos de intangibles', 10, 'contabilidad/activos-fijos/intangibles/movimientos'),
                (1078, 'Amortización mensual', 10, 'contabilidad/activos-fijos/intangibles/amortizacion'),
                (1079, 'Reportes de intangibles', 10, 'contabilidad/activos-fijos/intangibles/reportes'),
                (1082, 'Empleados y contratos', 10, 'contabilidad/nomina/empleados'),
                (1083, 'Rubros y anticipos', 10, 'contabilidad/nomina/rubros-anticipos'),
                (1084, 'Roles de pago', 10, 'contabilidad/nomina/roles'),
                (1052, 'Descargar compras SRI', 10, 'contabilidad/compras/descargar-sri'),
                (1015, 'Reportes clínicos', 10, 'reportes/clinicos'),
                (1101, 'Catálogos clínicos', 11, 'administracion/catalogos'),
                (1102, 'Diagnósticos y laboratorio', 11, 'administracion/catalogos-operativos'),
                (1103, 'Localidades y especialidades', 11, 'administracion/localidades'),
                (1104, 'Organización de menús', 11, 'administracion/menus'),
                (1105, 'Diagnósticos', 11, 'administracion/diagnosticos'),
                (1106, 'Productos de la veterinaria', 11, 'administracion/productos'),
                (1109, 'Servicios de la veterinaria', 11, 'administracion/servicios'),
                (1201, 'Usuarios', 12, 'administracion/usuarios'),
                (1202, 'Roles', 12, 'administracion/roles'),
                
                (1204, 'Asignar permisos', 12, 'administracion/roles-permisos'),
                (1205, 'Bitácora de auditoría', 12, 'administracion/bitacora'),
                (1206, 'Reportes internos', 12, 'reportes/tiempos-internos'),
                (1401, 'Pisos y consultorios', 14, 'programacion/consultorios'),
                (1402, 'Jaulas', 14, 'programacion/jaulas'),
                (1601, 'Pedidos Petshop', 16, 'petshop/pedidos'),
                (1602, 'Catálogo de productos', 16, 'petshop/catalogo'),
                (1603, 'Configuración de tienda', 16, 'petshop/configuracion'),
                (1701, 'Agenda de peluquería', 17, 'peluqueria/citas'),
                (1702, 'Órdenes de peluquería', 17, 'peluqueria/ordenes'),
                (1801, 'Feedback', 18, 'feedback'),
                (1802, 'Soporte técnico', 18, 'soporte');

            -- Migrar permiso heredado de Hoja de anestesia a Monitorización de operación y deshabilitar Pre-anestesia
            UPDATE vt_menuDinamico
            SET url = 'quirofano/monitorizacion-anestesia',
                descripcion = N'Monitorización de operación',
                habilitado = 1
            WHERE LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(url, ''))), '~/', ''), '/', '')) = 'quirofanoanestesia'
              AND NOT EXISTS (
                  SELECT 1 FROM vt_menuDinamico m2
                  WHERE LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(m2.url, ''))), '~/', ''), '/', '')) = 'quirofanomonitorizacion-anestesia'
              );

            UPDATE vt_menuDinamico
            SET habilitado = 0
            WHERE LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(url, ''))), '~/', ''), '/', '')) IN ('quirofanopreanestesia', 'quirofanopreanestesiachecklist', 'quirofanoanestesia');

            UPDATE dest
            SET dest.descripcion = CASE WHEN NULLIF(LTRIM(RTRIM(dest.descripcion)), '') IS NULL
                                         OR dest.descripcion LIKE '%Ã%'
                                         OR dest.descripcion LIKE '%Â%'
                                         OR (src.Url = 'consulta/fichamedica' AND LTRIM(RTRIM(dest.descripcion)) = N'Historia clínica SOAP')
                                         OR (src.Url = 'contabilidad/saldo-documentos' AND LTRIM(RTRIM(dest.descripcion)) = N'Ver saldo de documentos')
                                    THEN src.Descripcion ELSE dest.descripcion END,
                dest.secNuevoMenu = CASE WHEN ISNULL(dest.secNuevoMenu, 0) = 0 THEN src.Sec ELSE dest.secNuevoMenu END
            FROM vt_menuDinamico dest
            INNER JOIN @Modulos src
                ON LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(dest.url, ''))), '~/', ''), '/', '')) = LOWER(REPLACE(src.Url, '/', ''));

            UPDATE dest
            SET dest.padreNuevoMenu = src.Padre
            FROM vt_menuDinamico dest
            INNER JOIN @Modulos src
                ON LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(dest.url, ''))), '~/', ''), '/', '')) = LOWER(REPLACE(src.Url, '/', ''))
            WHERE ISNULL(dest.organizacionPersonalizada, 0) = 0;

            INSERT INTO vt_menuDinamico (secNuevoMenu, descripcion, padreNuevoMenu, habilitado, url)
            SELECT src.Sec, src.Descripcion, src.Padre, 1, src.Url
            FROM @Modulos src
            WHERE NOT EXISTS (
                SELECT 1 FROM vt_menuDinamico ex
                WHERE LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(ex.url, ''))), '~/', ''), '/', '')) = LOWER(REPLACE(src.Url, '/', ''))
            )
            ORDER BY src.Sec;

            IF OBJECT_ID(N'dbo.vt_feedback_seed_log', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_feedback_seed_log (
                    Clave VARCHAR(80) NOT NULL CONSTRAINT PK_vt_feedback_seed_log PRIMARY KEY,
                    FechaEjecucion DATETIME2 NOT NULL CONSTRAINT DF_vt_feedback_seed_log_Fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.vt_feedback_seed_log WHERE Clave = 'BACKFILL_FEEDBACK_PERMISOS_V1')
            BEGIN
                BEGIN TRY
                    BEGIN TRANSACTION;
                    DECLARE @lockFb INT;
                    EXEC @lockFb = sys.sp_getapplock @Resource = 'Vet.FeedbackSeedPermisosV1',
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @lockFb >= 0 AND NOT EXISTS (SELECT 1 FROM dbo.vt_feedback_seed_log WHERE Clave = 'BACKFILL_FEEDBACK_PERMISOS_V1')
                    BEGIN
                        DECLARE @IdMenuFeedback INT = (
                            SELECT TOP 1 id FROM dbo.vt_menuDinamico
                            WHERE LOWER(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL(url, ''))), '~/', ''), '/', '')) = 'feedback'
                              AND ISNULL(habilitado, 0) = 1
                            ORDER BY id
                        );

                        IF @IdMenuFeedback IS NOT NULL
                        BEGIN
                            IF OBJECT_ID(N'dbo.vt_roles_accesos', N'U') IS NOT NULL
                            BEGIN
                                INSERT INTO dbo.vt_roles_accesos (ra_idrol, ra_modulo, idEmpresa)
                                SELECT x.ra_idrol, @IdMenuFeedback, x.idEmpresa
                                FROM (
                                    SELECT DISTINCT ra.ra_idrol, ra.idEmpresa
                                    FROM dbo.vt_roles_accesos ra
                                    WHERE ra.ra_idrol > 1 AND ra.ra_modulo > 0
                                ) x
                                WHERE NOT EXISTS (
                                    SELECT 1 FROM dbo.vt_roles_accesos ex
                                    WHERE ex.ra_idrol = x.ra_idrol
                                      AND ex.ra_modulo = @IdMenuFeedback
                                      AND ((ex.idEmpresa IS NULL AND x.idEmpresa IS NULL) OR ex.idEmpresa = x.idEmpresa)
                                );
                            END;

                            IF OBJECT_ID(N'dbo.vt_accesos', N'U') IS NOT NULL
                            BEGIN
                                INSERT INTO dbo.vt_accesos (ac_idusuario, ac_modulo, idEmpresa)
                                SELECT u.user_numero, CAST(@IdMenuFeedback AS VARCHAR(50)), u.idEmpresa
                                FROM dbo.vt_usuarios u
                                LEFT JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                                WHERE u.user_estado = 'A'
                                  AND ISNULL(u.user_tipouser_numero, 0) > 1
                                  AND ISNULL(r.tipuser_es_superadmin, 0) = 0
                                  AND EXISTS (
                                      SELECT 1 FROM dbo.vt_accesos a
                                      WHERE a.ac_idusuario = u.user_numero
                                        AND TRY_CAST(a.ac_modulo AS INT) > 0
                                  )
                                  AND NOT EXISTS (
                                      SELECT 1 FROM dbo.vt_accesos ex
                                      WHERE ex.ac_idusuario = u.user_numero
                                        AND TRY_CAST(ex.ac_modulo AS INT) = @IdMenuFeedback
                                  );
                            END;

                            INSERT INTO dbo.vt_feedback_seed_log (Clave) VALUES ('BACKFILL_FEEDBACK_PERMISOS_V1');
                        END;
                    END;
                    COMMIT TRANSACTION;
                END TRY
                BEGIN CATCH
                    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    THROW;
                END CATCH
            END;";

        try
        {
            await _sql.ExecuteAsync(sql);
            _modulosSincronizados = true;
        }
        catch { }
    }

    public async Task<List<MenuItemModel>> ObtenerMenuUsuarioAsync(int idUser, int tipoUser)
    {
        try
        {
            await AsegurarCatalogoModulosCompletoAsync();
            await AsegurarTablaRolesAccesosAsync();
            string sql = tipoUser == 1
                ? @"SELECT id AS Id,
                           RTRIM(CAST(ISNULL(secNuevoMenu, 0) AS VARCHAR(50))) AS SecNuevoMenu,
                           RTRIM(ISNULL(descripcion, '')) AS Descripcion,
                           RTRIM(CAST(ISNULL(padreNuevoMenu, 0) AS VARCHAR(50))) AS PadreNuevoMenu,
                           CAST(CASE WHEN ISNULL(habilitado, 0) = 1 THEN 1 ELSE 0 END AS BIT) AS Habilitado,
                           RTRIM(ISNULL(url, '')) AS Url
                    FROM vt_menuDinamico
                    WHERE ISNULL(habilitado, 0) = 1 AND ISNULL(LTRIM(RTRIM(url)), '') <> ''
                    ORDER BY ISNULL(secNuevoMenu, 999999), id"
                : @"SELECT m.id AS Id,
                           RTRIM(CAST(ISNULL(m.secNuevoMenu, 0) AS VARCHAR(50))) AS SecNuevoMenu,
                           RTRIM(ISNULL(m.descripcion, '')) AS Descripcion,
                           RTRIM(CAST(ISNULL(m.padreNuevoMenu, 0) AS VARCHAR(50))) AS PadreNuevoMenu,
                           CAST(CASE WHEN ISNULL(m.habilitado, 0) = 1 THEN 1 ELSE 0 END AS BIT) AS Habilitado,
                           RTRIM(ISNULL(m.url, '')) AS Url
                    FROM vt_menuDinamico m
                    WHERE ISNULL(m.habilitado, 0) = 1
                      AND ISNULL(LTRIM(RTRIM(m.url)), '') <> ''
                      AND (
                          EXISTS (
                              SELECT 1 FROM vt_accesos a
                              WHERE a.ac_idusuario = @IdUser AND TRY_CAST(a.ac_modulo AS INT) = m.id
                          )
                          OR (
                              NOT EXISTS (SELECT 1 FROM vt_accesos a2 WHERE a2.ac_idusuario = @IdUser AND TRY_CAST(a2.ac_modulo AS INT) IS NOT NULL)
                              AND EXISTS (
                                  SELECT 1 FROM vt_usuarios u
                                  JOIN vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                                  WHERE u.user_numero = @IdUser AND u.idEmpresa IS NOT NULL
                                    AND ISNULL(r.tipuser_estado, 'A') = 'A'
                                    AND ISNULL(r.tipuser_es_superadmin, 0) = 0
                                    AND (r.idEmpresa = u.idEmpresa OR (r.idEmpresa IS NULL AND
                                        (u.idEmpresa = @EmpresaRolesHistoricos OR " + RolPredeterminadoSql + @")))
                                    AND " + PermisoRolSql("u.idEmpresa") + @"
                              )
                          )
                      )
                    ORDER BY ISNULL(m.secNuevoMenu, 999999), m.id";

            var items = (await _sql.QueryAsync<MenuItemModel>(sql, new { IdUser = idUser, EmpresaRolesHistoricos })).ToList();
            return items;
        }
        catch
        {
            return [];
        }
    }

    public async Task<List<RolUsuarioModel>> ObtenerRolesAsync()
    {
        if (!_session.IsAuthenticated || _session.TipoUser != 1) return [];
        const string sql = @"SELECT r.tipuser_numero AS Id, RTRIM(ISNULL(r.tipuser_descripcion, '')) AS Descripcion, r.idEmpresa AS IdEmpresa
                             FROM vt_tipos_usuarios r
                             CROSS JOIN dbo.vt_usuarioContexto actor
                             WHERE actor.user_numero = @Actor AND actor.user_estado = 'A'
                               AND actor.user_tipouser_numero = 1 AND " + RolDisponibleEmpresa + @"
                             ORDER BY CASE 
                                 WHEN tipuser_numero = 1 THEN 0 
                                 WHEN tipuser_numero = 2 THEN 1 
                                 WHEN tipuser_numero = 11 OR UPPER(tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(tipuser_descripcion) LIKE '%ENFERMER%' THEN 2 
                                 WHEN UPPER(tipuser_descripcion) LIKE '%CAJER%' OR UPPER(RTRIM(tipuser_descripcion)) = 'CAJA' THEN 3 
                                 WHEN tipuser_numero = 15 OR UPPER(tipuser_descripcion) LIKE '%PELUQUER%' OR UPPER(tipuser_descripcion) LIKE '%GROOM%' THEN 3
                                 ELSE 4 
                             END, tipuser_numero, tipuser_descripcion";
        try { return (await _sql.QueryAsync<RolUsuarioModel>(sql, new { Actor = _session.IdUser, EmpresaRolesHistoricos })).ToList(); }
        catch { return []; }
    }

    public async Task<List<UsuarioModel>> ObtenerUsuariosParaPermisosAsync()
    {
        if (!_session.IsAuthenticated || _session.TipoUser != 1) return [];
        const string sql = @"SELECT user_numero AS UserNumero,
                                    RTRIM(ISNULL(user_login, '')) AS UserLogin,
                                    RTRIM(ISNULL(user_nombre, '')) AS UserNombre,
                                    RTRIM(ISNULL(user_iniciales, '')) AS UserIniciales,
                                    ISNULL(user_tipouser_numero, 2) AS UserTipoUserNumero,
                                    RTRIM(ISNULL(user_estado, 'A')) AS UserEstado,
                                    CAST(CASE WHEN EXISTS (
                                        SELECT 1 FROM vt_accesos a WHERE a.ac_idusuario = u.user_numero
                                          AND TRY_CAST(a.ac_modulo AS int) IS NOT NULL
                                    ) THEN 1 ELSE 0 END AS bit) AS TienePermisosIndividuales
                             FROM vt_usuarios u
                             WHERE user_estado = 'A' AND " + AlcanceUsuarioAdministrado + @"
                             ORDER BY user_nombre";
        try { return (await _sql.QueryAsync<UsuarioModel>(sql, new { Actor = _session.IdUser })).ToList(); }
        catch { return []; }
    }

    public async Task<List<MenuItemModel>> ObtenerMenusAdministracionAsync()
    {
        await AsegurarEstructuraMenuAsync();
        await AsegurarCatalogoModulosCompletoAsync();
        const string sql = @"SELECT id AS Id,
                                    RTRIM(CAST(ISNULL(secNuevoMenu, 0) AS VARCHAR(50))) AS SecNuevoMenu,
                                    RTRIM(ISNULL(descripcion, '')) AS Descripcion,
                                    RTRIM(CAST(ISNULL(padreNuevoMenu, 0) AS VARCHAR(50))) AS PadreNuevoMenu,
                                    CAST(CASE WHEN ISNULL(habilitado, 0) = 1 THEN 1 ELSE 0 END AS BIT) AS Habilitado,
                                    ISNULL(ordenMenu, 0) AS OrdenMenu,
                                    RTRIM(ISNULL(url, '')) AS Url,
                                    CAST(ISNULL(organizacionPersonalizada, 0) AS BIT) AS OrganizacionPersonalizada
                             FROM vt_menuDinamico
                             ORDER BY CASE WHEN ISNULL(ordenMenu, 0) > 0 THEN ordenMenu ELSE ISNULL(secNuevoMenu, 999999) END, Descripcion";
        try
        {
            var menus = (await _sql.QueryAsync<MenuItemModel>(sql)).Where(MenuDisponible).ToList();
            foreach (var menu in menus.Where(m => !m.OrganizacionPersonalizada))
                menu.PadreNuevoMenu = PadrePredeterminado(menu);
            return menus;
        }
        catch { return []; }
    }

    private static string PadrePredeterminado(MenuItemModel menu)
    {
        if (string.IsNullOrWhiteSpace(menu.Url) || !int.TryParse(menu.SecNuevoMenu, out var seccion)) return "0";
        if (menu.Url.Equals("admision/triaje", StringComparison.OrdinalIgnoreCase)) return "13";
        if (menu.Url.Trim().TrimStart('~', '/').ToLowerInvariant() is "kardex/ordenes" or "kardex/enfermeria" or "kardex/signos" or "consulta/evoluciones") return "4";
        if (seccion is >= 700 and < 800) return "0";
        var padre = seccion / 100;
        return padre is >= 1 and <= 12 ? padre.ToString() : "0";
    }

    public async Task<List<MenuItemModel>> ObtenerGruposMenuAsync()
    {
        const string sql = @"SELECT id AS Id, RTRIM(CAST(secNuevoMenu AS VARCHAR(50))) AS SecNuevoMenu,
                                    RTRIM(descripcion) AS Descripcion,
                                    RTRIM(CAST(ISNULL(padreNuevoMenu, 0) AS VARCHAR(50))) AS PadreNuevoMenu,
                                    CAST(ISNULL(habilitado, 0) AS BIT) AS Habilitado, RTRIM(ISNULL(url, '')) AS Url
                             FROM vt_menuDinamico
                             WHERE ISNULL(habilitado, 0) = 1 AND ISNULL(LTRIM(RTRIM(url)), '') = ''
                             ORDER BY secNuevoMenu, id";
        return (await _sql.QueryAsync<MenuItemModel>(sql)).ToList();
    }

    private const int EmpresaRolesHistoricos = 1_000_001;

    private const string RolPredeterminadoSql = """
        (ISNULL(r.tipuser_es_superadmin, 0) = 1 OR r.tipuser_numero IN (1, 2, 4, 11, 12, 14, 15)
         OR (r.idEmpresa IS NULL AND (
         UPPER(r.tipuser_descripcion) LIKE '%CAJER%'
         OR UPPER(RTRIM(r.tipuser_descripcion)) = 'CAJA'
         OR UPPER(r.tipuser_descripcion) LIKE '%CONTADOR%'
         OR UPPER(r.tipuser_descripcion) LIKE '%AUXILIAR%'
         OR UPPER(r.tipuser_descripcion) LIKE '%ENFERMER%'
         OR UPPER(r.tipuser_descripcion) LIKE '%RECEP%'
         OR UPPER(r.tipuser_descripcion) LIKE '%PELUQUER%'
         OR UPPER(r.tipuser_descripcion) LIKE '%GROOM%')))
        """;

    private const string RolDisponibleEmpresa = """
        ISNULL(r.tipuser_estado, 'A') = 'A'
        AND ISNULL(r.tipuser_es_superadmin, 0) = 0
        AND (r.idEmpresa = actor.idEmpresa OR
            (r.idEmpresa IS NULL AND (actor.idEmpresa = @EmpresaRolesHistoricos OR
        """ + RolPredeterminadoSql + ")))";

    // La plantilla base nunca se copia de otra empresa. Los permisos guardados (incluida
    // una selección vacía marcada con 0) tienen prioridad sobre la plantilla.
    private static string PermisoRolSql(string empresa) => $"""
        (EXISTS (SELECT 1 FROM vt_roles_accesos ra
            WHERE ra.ra_idrol = r.tipuser_numero AND ra.ra_modulo = m.id
              AND COALESCE(ra.idEmpresa, @EmpresaRolesHistoricos) = {empresa})
         OR (NOT EXISTS (SELECT 1 FROM vt_roles_accesos ra
            WHERE ra.ra_idrol = r.tipuser_numero
              AND COALESCE(ra.idEmpresa, @EmpresaRolesHistoricos) = {empresa})
            AND {RolPredeterminadoSql}
            AND {PermisosRolesBase.CondicionSql}))
        """;
    private bool _rolesAccesosVerificados;

    private async Task AsegurarTablaRolesAccesosAsync()
    {
        if (_rolesAccesosVerificados) return;
        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @bloqueo int;
            EXEC @bloqueo = sys.sp_getapplock @Resource = 'Vet.RolesAccesosEmpresa',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            IF @bloqueo < 0 THROW 50001, 'No se pudo verificar la estructura de permisos.', 1;
            IF OBJECT_ID('dbo.vt_roles_accesos', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_roles_accesos (
                    ra_id INT IDENTITY(1,1) PRIMARY KEY,
                    ra_idrol INT NOT NULL,
                    ra_modulo INT NOT NULL,
                    idEmpresa INT NULL,
                    CONSTRAINT UQ_vt_roles_accesos_empresa UNIQUE (idEmpresa, ra_idrol, ra_modulo)
                );

                EXEC sys.sp_executesql N'
                INSERT INTO dbo.vt_roles_accesos (ra_idrol, ra_modulo, idEmpresa)
                SELECT DISTINCT u.user_tipouser_numero, TRY_CAST(a.ac_modulo AS INT), @EmpresaRolesHistoricos
                FROM dbo.vt_usuarios u
                INNER JOIN dbo.vt_accesos a ON a.ac_idusuario = u.user_numero
                WHERE ISNULL(u.user_tipouser_numero, 0) > 1
                  AND u.idEmpresa = @EmpresaRolesHistoricos
                  AND TRY_CAST(a.ac_modulo AS INT) > 0;', N'@EmpresaRolesHistoricos int', @EmpresaRolesHistoricos;
            END;
            IF COL_LENGTH('dbo.vt_roles_accesos', 'idEmpresa') IS NULL
                ALTER TABLE dbo.vt_roles_accesos ADD idEmpresa INT NULL;
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.vt_roles_accesos')
                AND name = 'UQ_vt_roles_accesos_empresa')
            BEGIN
                IF OBJECT_ID('dbo.UQ_vt_roles_accesos', 'UQ') IS NOT NULL
                    ALTER TABLE dbo.vt_roles_accesos DROP CONSTRAINT UQ_vt_roles_accesos;
                EXEC(N'CREATE UNIQUE INDEX UQ_vt_roles_accesos_empresa
                    ON dbo.vt_roles_accesos (idEmpresa, ra_idrol, ra_modulo)');
            END;
            COMMIT;";
        try
        {
            await _sql.ExecuteAsync(sql, new { EmpresaRolesHistoricos });
            _rolesAccesosVerificados = true;
        }
        catch { }
    }

    public async Task<HashSet<int>> ObtenerAccesosRolAsync(int idRol)
    {
        if (idRol <= 0 || !_session.IsAuthenticated) return [];
        await AsegurarCatalogoModulosCompletoAsync();
        await AsegurarTablaRolesAccesosAsync();
        if (idRol == 1)
        {
            const string sqlAdmin = "SELECT id FROM vt_menuDinamico WHERE ISNULL(habilitado, 0) = 1";
            try { return (await _sql.QueryAsync<int>(sqlAdmin)).ToHashSet(); }
            catch { return []; }
        }
        string sql = """
            SELECT m.id
            FROM vt_menuDinamico m
            CROSS JOIN vt_tipos_usuarios r
            CROSS JOIN dbo.vt_usuarioContexto actor
            WHERE r.tipuser_numero = @IdRol AND actor.user_numero = @UsuarioSesion AND actor.user_estado = 'A'
              AND actor.user_tipouser_numero = 1 AND actor.idEmpresa IS NOT NULL
              AND ISNULL(m.habilitado, 0) = 1 AND ISNULL(LTRIM(RTRIM(m.url)), '') <> ''
              AND
            """ + " " + RolDisponibleEmpresa + " AND " + PermisoRolSql("actor.idEmpresa");
        try { return (await _sql.QueryAsync<int>(sql, new { IdRol = idRol, UsuarioSesion = _session.IdUser, EmpresaRolesHistoricos })).ToHashSet(); }
        catch { return []; }
    }

    public async Task<bool> GuardarRolConPermisosAsync(RolUsuarioModel rol, IReadOnlyCollection<int> menuIds, int adminId)
    {
        if (!_session.IsAuthenticated || _session.IdUser != adminId || rol.Id == 1
            || string.IsNullOrWhiteSpace(rol.Descripcion))
            return false;

        try
        {
            await AsegurarTablaRolesAccesosAsync();
            var ids = menuIds.Distinct().ToArray();
            bool esEdicion = rol.Id > 0;
            string insertRoleAccess = ids.Length == 0
                ? string.Empty
                : "INSERT INTO vt_roles_accesos (ra_idrol, ra_modulo, idEmpresa) SELECT @RolId, id, @Empresa FROM vt_menuDinamico WHERE id IN @MenuIds AND habilitado = 1;";

            string sql = $@"
                BEGIN TRY
                    BEGIN TRANSACTION;
                    DECLARE @Empresa int = (
                        SELECT actor.idEmpresa FROM dbo.vt_usuarioContexto actor
                        JOIN EMPRESA e ON e.idEmpresa = actor.idEmpresa AND e.estado = 1
                        WHERE actor.user_numero = @Actor AND actor.user_estado = 'A'
                          AND actor.user_tipouser_numero = 1
                    );
                    IF @Empresa IS NULL THROW 50001, 'No autorizado.', 1;
                    SELECT @Empresa = idEmpresa FROM EMPRESA WITH (UPDLOCK, HOLDLOCK) WHERE idEmpresa = @Empresa;
                    DECLARE @RolId INT = @Id;
                    IF @RolId > 0
                    BEGIN
                        IF NOT EXISTS (
                            SELECT 1 FROM vt_tipos_usuarios r JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Actor
                            WHERE r.tipuser_numero = @RolId AND {RolDisponibleEmpresa}
                        )
                            THROW 50001, 'El rol no está disponible para esta empresa.', 1;
                        UPDATE r SET tipuser_descripcion = @Descripcion, idEmpresa = @Empresa
                        FROM vt_tipos_usuarios r
                        WHERE r.tipuser_numero = @RolId AND NOT {RolPredeterminadoSql}
                          AND (r.idEmpresa = @Empresa OR (r.idEmpresa IS NULL AND @Empresa = @EmpresaRolesHistoricos));
                    END
                    ELSE
                    BEGIN
                        INSERT INTO vt_tipos_usuarios (tipuser_descripcion, tipuser_estado, idEmpresa)
                        VALUES (@Descripcion, 'A', @Empresa);
                        SET @RolId = CAST(SCOPE_IDENTITY() AS INT);
                    END

                    IF @RolId <> 1
                    BEGIN
                        DECLARE @Anteriores TABLE (modulo INT);
                        INSERT INTO @Anteriores (modulo)
                        SELECT ra_modulo FROM vt_roles_accesos
                        WHERE ra_idrol = @RolId AND ra_modulo > 0 AND COALESCE(idEmpresa, @EmpresaRolesHistoricos) = @Empresa;

                        DECLARE @UsuariosConCopia TABLE (id int PRIMARY KEY);
                        INSERT INTO @UsuariosConCopia
                        SELECT u.user_numero FROM vt_usuarios u
                        WHERE u.user_tipouser_numero = @RolId AND u.idEmpresa = @Empresa
                          AND EXISTS (SELECT 1 FROM @Anteriores)
                          AND NOT EXISTS (
                            SELECT TRY_CAST(a.ac_modulo AS int) FROM vt_accesos a WHERE a.ac_idusuario = u.user_numero
                            EXCEPT SELECT modulo FROM @Anteriores
                          )
                          AND NOT EXISTS (
                            SELECT modulo FROM @Anteriores
                            EXCEPT SELECT TRY_CAST(a.ac_modulo AS int) FROM vt_accesos a WHERE a.ac_idusuario = u.user_numero
                          );
                        DELETE a FROM vt_accesos a JOIN @UsuariosConCopia u ON u.id = a.ac_idusuario;
                        DELETE FROM vt_roles_accesos WHERE ra_idrol = @RolId
                            AND COALESCE(idEmpresa, @EmpresaRolesHistoricos) = @Empresa;
                        {insertRoleAccess}
                        -- Conserva una configuración explícitamente vacía, sin reactivar la plantilla.
                        IF NOT EXISTS (SELECT 1 FROM vt_roles_accesos WHERE ra_idrol = @RolId AND idEmpresa = @Empresa)
                            INSERT INTO vt_roles_accesos (ra_idrol, ra_modulo, idEmpresa) VALUES (@RolId, 0, @Empresa);
                    END

                    COMMIT TRANSACTION;
                    SELECT @RolId;
                END TRY
                BEGIN CATCH
                    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    THROW;
                END CATCH";

            var nuevoId = await _sql.ExecuteScalarAsync<int>(sql, new { Actor = adminId, rol.Id, Descripcion = rol.Descripcion.Trim(), MenuIds = ids, EmpresaRolesHistoricos });
            if (nuevoId <= 0) return false;
            rol.Id = nuevoId;
            _session.InvalidatePermissions();
            await _sql.RegistrarBitacoraAsync($"{(esEdicion ? "Actualiza" : "Crea")} rol y permisos predeterminados: {rol.Descripcion.Trim()} ({ids.Length} módulos)", adminId);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(bool Exito, string Mensaje)> EliminarRolAsync(int idRol, int adminId)
    {
        if (!_session.IsAuthenticated || _session.IdUser != adminId)
            return (false, "No autorizado.");

        try
        {
            await AsegurarTablaRolesAccesosAsync();
            const string sql = $"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @Empresa int = (
                    SELECT actor.idEmpresa FROM dbo.vt_usuarioContexto actor
                    JOIN EMPRESA e ON e.idEmpresa = actor.idEmpresa AND e.estado = 1
                    WHERE actor.user_numero = @Actor AND actor.user_estado = 'A' AND actor.user_tipouser_numero = 1
                );
                SELECT @Empresa = idEmpresa FROM EMPRESA WITH (UPDLOCK, HOLDLOCK) WHERE idEmpresa = @Empresa;
                UPDATE r SET tipuser_estado = 'I', idEmpresa = @Empresa
                FROM vt_tipos_usuarios r
                WHERE r.tipuser_numero = @IdRol AND ISNULL(r.tipuser_estado, 'A') = 'A' AND NOT {RolPredeterminadoSql}
                  AND (r.idEmpresa = @Empresa OR (r.idEmpresa IS NULL AND @Empresa = @EmpresaRolesHistoricos))
                  AND NOT EXISTS (SELECT 1 FROM vt_usuarios WITH (UPDLOCK, HOLDLOCK) WHERE user_tipouser_numero = @IdRol);
                IF @@ROWCOUNT = 0
                    THROW 50001, 'El rol está asignado, es predeterminado o no pertenece a esta empresa.', 1;
                DELETE FROM vt_roles_accesos
                WHERE ra_idrol = @IdRol AND COALESCE(idEmpresa, @EmpresaRolesHistoricos) = @Empresa;
                COMMIT;
                """;
            await _sql.ExecuteAsync(sql, new { Actor = adminId, IdRol = idRol, EmpresaRolesHistoricos });
            await _sql.RegistrarBitacoraAsync($"Desactiva rol (ID {idRol})", adminId);
            return (true, "Rol eliminado correctamente.");
        }
        catch (Exception ex)
        {
            return (false, $"Error al eliminar el rol: {ex.Message}");
        }
    }

    public async Task<HashSet<int>> ObtenerAccesosUsuarioAsync(int idUser)
    {
        if (!await PuedeAdministrarUsuarioAsync(_session.IdUser, idUser)) return [];
        await AsegurarCatalogoModulosCompletoAsync();
        await AsegurarTablaRolesAccesosAsync();
        string sql = @"
            IF EXISTS (SELECT 1 FROM vt_accesos WHERE ac_idusuario = @IdUser AND TRY_CAST(ac_modulo AS INT) IS NOT NULL)
                SELECT TRY_CAST(ac_modulo AS INT) FROM vt_accesos WHERE ac_idusuario = @IdUser AND TRY_CAST(ac_modulo AS INT) > 0;
            ELSE
                SELECT m.id
                FROM vt_menuDinamico m
                CROSS JOIN vt_usuarios u
                JOIN vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                WHERE u.user_numero = @IdUser AND u.idEmpresa IS NOT NULL
                    AND ISNULL(r.tipuser_estado, 'A') = 'A' AND ISNULL(r.tipuser_es_superadmin, 0) = 0
                    AND (r.idEmpresa = u.idEmpresa OR (r.idEmpresa IS NULL AND
                        (u.idEmpresa = @EmpresaRolesHistoricos OR " + RolPredeterminadoSql + @")))
                    AND ISNULL(m.habilitado, 0) = 1 AND ISNULL(LTRIM(RTRIM(m.url)), '') <> ''
                    AND " + PermisoRolSql("u.idEmpresa") + ";";
        try { return (await _sql.QueryAsync<int>(sql, new { IdUser = idUser, EmpresaRolesHistoricos })).ToHashSet(); }
        catch { return []; }
    }

    public async Task<PermisosNavegacion> ObtenerPermisosNavegacionAsync(string? ruta)
    {
        if (!_session.IsAuthenticated) return new(0, []);

        int usuario = _session.IdUser;
        var cached = _session.ObtenerPermisosCache(usuario);
        // Una denegación almacenada puede ser anterior a una asignación reciente.
        // Verificar de nuevo contra la base antes de denegar el acceso.
        if (cached is not null && (ruta is null || cached.Permite(ruta)))
            return cached;

        int rol = await ObtenerRolActivoAsync(usuario);
        if (rol <= 0)
        {
            if (ruta is not null) await _session.LogoutAsync();
            return new(0, []);
        }
        var menus = rol > 1 ? await ObtenerMenuUsuarioAsync(usuario, rol) : [];
        bool esEnfermeria = rol > 0 && await _sql.ExecuteScalarAsync<int>(@"
            SELECT COUNT(*) FROM vt_tipos_usuarios
            WHERE tipuser_numero = @Rol AND (tipuser_numero = 11 OR UPPER(tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(tipuser_descripcion) LIKE '%ENFERMER%')", new { Rol = rol }) > 0;
        var permisos = new PermisosNavegacion(rol, menus, esEnfermeria);
        if (_session.AccesoDemo is { } accesoDemo) permisos = permisos.ConDemo(accesoDemo);
        _session.GuardarPermisosCache(usuario, permisos);
        if (ruta is not null && !permisos.Permite(ruta))
            await _sql.RegistrarBitacoraAsync($"Acceso denegado a ruta: {ruta}", usuario);
        return permisos;
    }

    public async Task<(bool Puede, string Motivo)> ValidarCambioRolUsuarioAsync(
        int idUser,
        int nuevoRolId,
        IReadOnlyCollection<int>? nuevasEspecialidades = null)
    {
        if (!await PuedeAdministrarUsuarioAsync(_session.IdUser, idUser))
            return (false, "No autorizado.");
        if (!await RolDisponibleParaUsuarioAsync(nuevoRolId, idUser))
            return (false, "El rol no está disponible para esta empresa.");

        var usuario = await _sql.QueryFirstOrDefaultAsync<dynamic>(
            "SELECT user_numero, RTRIM(user_login) AS Login, user_tipouser_numero AS RolActual FROM vt_usuarios WHERE user_numero=@IdUser",
            new { IdUser = idUser });
        if (usuario is null)
            return (false, "El usuario no existe.");

        string login = (string)usuario.Login ?? string.Empty;
        int rolActual = Convert.ToInt32(usuario.RolActual ?? 0);

        if (login.Equals("admin", StringComparison.OrdinalIgnoreCase) && nuevoRolId != 1)
        {
            return (false, "El usuario 'admin' es el administrador principal y su rol es intocable.");
        }

        bool cambiaRol = rolActual != nuevoRolId;

        if (rolActual == 2)
        {
            if (cambiaRol)
            {
                int citasFuturas = await _sql.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(1) FROM vt_citas
                    WHERE ci_usuario = @IdUser
                      AND CAST(ci_fecha AS DATE) >= CAST(GETDATE() AS DATE)
                      AND ISNULL(ci_estado, 'A') = 'A'
                      AND ISNULL(ci_estadocita, 'N') NOT IN ('X', 'A')",
                    new { IdUser = idUser });

                int ordenesActivas = await _sql.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(1) FROM vt_ordenAtencion
                    WHERE ordenAten_idMedico = @IdUser
                      AND ISNULL(ordenAten_estado, 'A') <> 'I'
                      AND ISNULL(ordenAten_borra, 0) = 0
                      AND ISNULL(ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                    new { IdUser = idUser });

                int cirugiasActivas = await _sql.ExecuteScalarAsync<int>(@"
                    SELECT COUNT(1) FROM qvt_team t
                    INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = t.idOrden
                    WHERE t.idUsuario = @IdUser
                      AND ISNULL(t.estado, 'A') = 'A'
                      AND ISNULL(o.ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                    new { IdUser = idUser });

                if (citasFuturas > 0 || ordenesActivas > 0 || cirugiasActivas > 0)
                {
                    var detalles = new List<string>();
                    if (citasFuturas > 0) detalles.Add($"{citasFuturas} cita(s) próxima(s)");
                    if (ordenesActivas > 0) detalles.Add($"{ordenesActivas} orden(es) de atención activa(s)");
                    if (cirugiasActivas > 0) detalles.Add($"{cirugiasActivas} cirugía(s) en curso");

                    return (false, $"No se puede cambiar el rol del médico porque tiene {string.Join(" y ", detalles)} asignadas. Debe reasignar o finalizar estas actividades antes de cambiar de rol.");
                }
            }
            else if (nuevasEspecialidades is not null)
            {
                var espsActuales = await ObtenerEspecialidadesAsignadasAsync(idUser);
                var espsARemover = espsActuales.Where(id => !nuevasEspecialidades.Contains(id)).ToList();

                foreach (var espId in espsARemover)
                {
                    int citasEsp = await _sql.ExecuteScalarAsync<int>(@"
                        SELECT COUNT(1) FROM vt_citas
                        WHERE ci_usuario = @IdUser
                          AND ISNULL(ci_especialidad, ci_esp_numero) = @EspId
                          AND CAST(ci_fecha AS DATE) >= CAST(GETDATE() AS DATE)
                          AND ISNULL(ci_estado, 'A') = 'A'
                          AND ISNULL(ci_estadocita, 'N') NOT IN ('X', 'A')",
                        new { IdUser = idUser, EspId = espId });

                    int ordenesEsp = await _sql.ExecuteScalarAsync<int>(@"
                        SELECT COUNT(1) FROM vt_ordenAtencion
                        WHERE ordenAten_idMedico = @IdUser
                          AND ordenAten_esp_numero = @EspId
                          AND ISNULL(ordenAten_estado, 'A') <> 'I'
                          AND ISNULL(ordenAten_borra, 0) = 0
                          AND ISNULL(ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                        new { IdUser = idUser, EspId = espId });

                    if (citasEsp > 0 || ordenesEsp > 0)
                    {
                        string nombreEsp = await _sql.ExecuteScalarAsync<string>(
                            "SELECT RTRIM(es_descripcion) FROM vt_especialidades WHERE es_id = @EspId",
                            new { EspId = espId }) ?? $"Especialidad #{espId}";

                        var detalles = new List<string>();
                        if (citasEsp > 0) detalles.Add($"{citasEsp} cita(s) próxima(s)");
                        if (ordenesEsp > 0) detalles.Add($"{ordenesEsp} orden(es) activa(s)");

                        return (false, $"No se puede retirar la especialidad '{nombreEsp}' porque el médico tiene {string.Join(" y ", detalles)} asignadas con esa rama. Reasigne esas actividades antes de retirar la especialidad.");
                    }
                }
            }
        }

        var descRolActual = await _sql.ExecuteScalarAsync<string>(
            "SELECT RTRIM(tipuser_descripcion) FROM vt_tipos_usuarios WHERE tipuser_numero=@RolId",
            new { RolId = rolActual }) ?? string.Empty;

        bool esEnfermero = rolActual == 11 || rolActual == 3 || descRolActual.Contains("Auxiliar", StringComparison.OrdinalIgnoreCase) || descRolActual.Contains("Enfermer", StringComparison.OrdinalIgnoreCase);
        if (esEnfermero && cambiaRol)
        {
            int monitoreosActivos = await _sql.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM hvt_cabMonitoreo m
                INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = m.idOrden
                WHERE m.responsable = @IdUser
                  AND ISNULL(m.cierre, 'N') = 'N'
                  AND ISNULL(o.ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                new { IdUser = idUser });

            int fichasActivas = await _sql.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM hvt_cabFicha f
                INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = f.idOrden
                WHERE f.responsable = @IdUser
                  AND ISNULL(f.estado, 'A') = 'A'
                  AND ISNULL(o.ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                new { IdUser = idUser });

            int cirugiasEquipo = await _sql.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM qvt_team t
                INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = t.idOrden
                WHERE t.idUsuario = @IdUser
                  AND ISNULL(t.estado, 'A') = 'A'
                  AND ISNULL(o.ordenAten_etapa, '') NOT IN ('PROCESADO', 'CANCELADO')",
                new { IdUser = idUser });

            if (monitoreosActivos > 0 || fichasActivas > 0 || cirugiasEquipo > 0)
            {
                var detalles = new List<string>();
                if (monitoreosActivos > 0) detalles.Add($"{monitoreosActivos} monitoreo(s) de hospitalización activo(s)");
                if (fichasActivas > 0) detalles.Add($"{fichasActivas} ficha(s) de hospitalización activa(s)");
                if (cirugiasEquipo > 0) detalles.Add($"{cirugiasEquipo} procedimiento(s) quirúrgico(s) activo(s)");

                return (false, $"No se puede cambiar el rol del auxiliar porque tiene {string.Join(" y ", detalles)} bajo su responsabilidad. Transfiera o finalice estas asignaciones antes de cambiar su rol.");
            }
        }

        return (true, string.Empty);
    }

    public async Task<(bool Exito, string Mensaje)> GuardarRolYAccesosAsync(int idUser, int tipoUser, IReadOnlyCollection<int> menuIds, int adminId, bool usarPermisosRol = false)
    {
        if (!await PuedeAdministrarUsuarioAsync(adminId, idUser))
            return (false, "No autorizado.");
        if (tipoUser == 1 && !_session.EsAdministradorPlataforma && idUser != adminId)
            return (false, "Solo el administrador de plataforma puede asignar este rol.");
        if (tipoUser != 1 && !await PuedeReducirAdministradoresAsync(idUser))
            return (false, "No se puede cambiar el rol del último administrador activo.");

        var val = await ValidarCambioRolUsuarioAsync(idUser, tipoUser);
        if (!val.Puede)
            return (false, val.Motivo);

        var ids = menuIds.Distinct().ToArray();
        // El módulo 0 conserva la asignación individual aunque coincida con el rol o esté vacía.
        const string marcaIndividual = """
            INSERT INTO vt_accesos (ac_idusuario, ac_modulo, idEmpresa)
            SELECT user_numero, '0', idEmpresa FROM vt_usuarios WHERE user_numero = @IdUser;
            """;
        var insert = tipoUser == 1 || usarPermisosRol ? string.Empty : marcaIndividual;
        if (insert.Length > 0 && ids.Length > 0)
            insert += """
                INSERT INTO vt_accesos (ac_idusuario, ac_modulo, idEmpresa)
                SELECT u.user_numero, CAST(m.id AS varchar(50)), u.idEmpresa
                FROM vt_menuDinamico m JOIN vt_usuarios u ON u.user_numero = @IdUser
                WHERE m.id IN @MenuIds AND m.habilitado = 1;
                """;
        var sql = $@"
            BEGIN TRY
                BEGIN TRANSACTION;
                UPDATE u SET user_tipouser_numero = @TipoUser
                FROM vt_usuarios u
                WHERE u.user_numero = @IdUser AND {AlcanceUsuarioAdministrado}
                  AND EXISTS (SELECT 1 FROM vt_tipos_usuarios r
                      JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Actor
                      WHERE r.tipuser_numero = @TipoUser AND {RolDisponibleEmpresa});
                IF @@ROWCOUNT = 0
                    THROW 50001, 'El usuario o el rol no está disponible.', 1;
                DELETE FROM vt_accesos WHERE ac_idusuario = @IdUser;
                {insert}
                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH";

        try
        {
            var result = await _sql.ExecuteAsync(sql, new { Actor = adminId, IdUser = idUser, TipoUser = tipoUser, MenuIds = ids, EmpresaRolesHistoricos });
            if (result < 0) return (false, "No se pudieron guardar los cambios en la base de datos.");

            _session.InvalidatePermissions();
            await _sql.RegistrarBitacoraAsync($"Actualiza rol ({tipoUser}) y accesos del usuario {idUser}", adminId);
            return (true, "Rol y permisos actualizados correctamente.");
        }
        catch (Exception ex)
        {
            return (false, $"Error al guardar permisos: {ex.Message}");
        }
    }

    public async Task<bool> GuardarRolAsync(RolUsuarioModel rol, int adminId) =>
        !rol.EsPredeterminado && await GuardarRolConPermisosAsync(rol, await ObtenerAccesosRolAsync(rol.Id), adminId);

    private async Task<bool> RolDisponibleParaUsuarioAsync(int rolId, int usuarioId)
    {
        const string sql = """
            SELECT COUNT(*) FROM vt_tipos_usuarios r
            JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Usuario
            WHERE r.tipuser_numero = @Rol AND
            """ + " " + RolDisponibleEmpresa;
        return await _sql.ExecuteScalarAsync<int>(sql, new { Rol = rolId, Usuario = usuarioId, EmpresaRolesHistoricos }) > 0;
    }

    public async Task<bool> GuardarMenuAsync(MenuItemModel menu, int adminId)
    {
        if (!await EsAdministradorValidoAsync(adminId) || string.IsNullOrWhiteSpace(menu.Descripcion)) return false;
        var sql = menu.Id > 0
            ? @"UPDATE vt_menuDinamico SET secNuevoMenu = TRY_CAST(@Seccion AS INT), descripcion = @Descripcion,
                    padreNuevoMenu = TRY_CAST(@Padre AS INT), habilitado = @Habilitado, url = @Url,
                    organizacionPersonalizada = 1 WHERE id = @Id"
            : @"INSERT INTO vt_menuDinamico (secNuevoMenu, descripcion, padreNuevoMenu, habilitado, url, organizacionPersonalizada)
                VALUES (TRY_CAST(@Seccion AS INT), @Descripcion, TRY_CAST(@Padre AS INT), @Habilitado, @Url, 1)";
        if (!int.TryParse(menu.SecNuevoMenu, out var seccion) || seccion <= 0 ||
            !int.TryParse(menu.PadreNuevoMenu, out var padre) || padre < 0 ||
            padre == seccion ||
            menu.Id > 0 && await _sql.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM vt_menuDinamico WHERE id <> @Id AND secNuevoMenu = @Seccion",
                new { menu.Id, Seccion = seccion }) > 0)
            return false;
        var existentes = await ObtenerMenusAdministracionAsync();
        var visitados = new HashSet<int> { seccion };
        var actual = padre;
        while (actual > 0)
        {
            if (!visitados.Add(actual)) return false;
            var siguiente = existentes.FirstOrDefault(m => m.SecNuevoMenu == actual.ToString());
            if (siguiente is null || !int.TryParse(siguiente.PadreNuevoMenu, out actual)) return false;
        }
        var result = await _sql.ExecuteAsync(sql, new { menu.Id, Seccion = seccion, Descripcion = menu.Descripcion.Trim(), Padre = padre, Habilitado = menu.Habilitado ? 1 : 0, Url = menu.Url?.Trim() ?? string.Empty });
        if (result < 0) return false;
        await _sql.RegistrarBitacoraAsync($"{(menu.Id > 0 ? "Actualiza" : "Crea")} menú: {menu.Descripcion.Trim()}", adminId);
        return true;
    }

    public async Task<bool> GuardarOrdenMenusAsync(IReadOnlyCollection<MenuItemModel> menus, int adminId)
    {
        if (!await EsAdministradorValidoAsync(adminId) || menus.Count == 0) return false;
        await AsegurarEstructuraMenuAsync();
        foreach (var menu in menus.Where(m => m.Id > 0))
        {
            await _sql.ExecuteAsync(
                "UPDATE vt_menuDinamico SET ordenMenu = @Orden, padreNuevoMenu = TRY_CAST(@Padre AS INT), organizacionPersonalizada = 1 WHERE id = @Id",
                new { menu.Id, Orden = menu.OrdenMenu, Padre = string.IsNullOrWhiteSpace(menu.PadreNuevoMenu) ? "0" : menu.PadreNuevoMenu });
        }
        await _sql.RegistrarBitacoraAsync("Actualiza orden de menús", adminId);
        return true;
    }

    private async Task<int> ResolverEmpresaMenuAsync(int? localidadId, int? idUser)
    {
        if (localidadId is > 0)
        {
            var empLoc = await _sql.QueryFirstOrDefaultAsync<int?>(
                "SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id = @Loc",
                new { Loc = localidadId.Value });
            if (empLoc is > 0) return empLoc.Value;
        }
        if (idUser is > 0)
        {
            var empUsr = await _sql.QueryFirstOrDefaultAsync<int?>(
                "SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @User",
                new { User = idUser.Value });
            if (empUsr is > 0) return empUsr.Value;
        }
        return EmpresaRolesHistoricos;
    }

    public async Task<List<MenuItemModel>> ObtenerMenuLateralPersonalizadoAsync(int? localidadId = null, int? idUser = null)
    {
        try
        {
            await AsegurarEstructuraMenuAsync();
            var empresa = await ResolverEmpresaMenuAsync(localidadId, idUser);
            var json = await _sql.QueryFirstOrDefaultAsync<string?>(
                "SELECT TOP 1 items_json FROM dbo.vt_menu_plantillas WHERE idEmpresa = @Empresa AND es_activa = 1 ORDER BY id DESC",
                new { Empresa = empresa });
            if (string.IsNullOrWhiteSpace(json))
                return [];

            var menus = (System.Text.Json.JsonSerializer.Deserialize<List<MenuItemModel>>(json) ?? []).Where(MenuVisibleEnNavegacion).ToList();
            AsegurarReportesInternosEnSeguridad(menus);
            AsegurarServiciosEnConfiguracionClinica(menus);
            AsegurarPetshopYPeluqueriaEnMenus(menus);
            AsegurarJerarquiaAdministracionYContabilidad(menus);
            UbicarArqueoEnFacturas(menus);
            AsegurarFeedbackEnMenus(menus);
            return NormalizarIdsMenu(menus)
                .Where(m => m.Habilitado || menus.Any(hijo => hijo.Habilitado && hijo.PadreNuevoMenu == m.SecNuevoMenu && hijo.Id != m.Id))
                .OrderBy(m => m.OrdenMenu > 0 ? m.OrdenMenu : int.TryParse(m.SecNuevoMenu, out var s) ? s : int.MaxValue)
                .ThenBy(m => m.Descripcion)
                .ToList();
        }
        catch { return []; }
    }

    public async Task<List<MenuItemModel>> ObtenerMenusEmpresaAsync(int? localidadId = null, int? idUser = null)
    {
        try
        {
            await AsegurarEstructuraMenuAsync();
            var empresa = await ResolverEmpresaMenuAsync(localidadId, idUser);
            await AsegurarPlantillaClasicaAsync(empresa);

            var json = await _sql.QueryFirstOrDefaultAsync<string?>(
                "SELECT TOP 1 items_json FROM dbo.vt_menu_plantillas WHERE idEmpresa = @Empresa AND es_activa = 1 ORDER BY id DESC",
                new { Empresa = empresa })
                ?? await _sql.QueryFirstOrDefaultAsync<string?>(
                    "SELECT TOP 1 items_json FROM dbo.vt_menu_plantillas WHERE idEmpresa = @Empresa AND es_predeterminada = 1 ORDER BY id ASC",
                    new { Empresa = empresa });

            var menus = string.IsNullOrWhiteSpace(json)
                ? ConstruirItemsPlantillaClasica()
                : (System.Text.Json.JsonSerializer.Deserialize<List<MenuItemModel>>(json) ?? ConstruirItemsPlantillaClasica());
            AsegurarReportesInternosEnSeguridad(menus);
            AsegurarServiciosEnConfiguracionClinica(menus);
            AsegurarPetshopYPeluqueriaEnMenus(menus);
            AsegurarJerarquiaAdministracionYContabilidad(menus);
            UbicarArqueoEnFacturas(menus);
            AsegurarFeedbackEnMenus(menus);
            return NormalizarIdsMenu(menus.Where(MenuVisibleEnNavegacion).ToList());
        }
        catch { return []; }
    }

    private static void AsegurarServiciosEnConfiguracionClinica(List<MenuItemModel> menus)
    {
        if (menus.Any(m => string.Equals(m.Url?.Trim().Trim('~', '/'), "administracion/servicios", StringComparison.OrdinalIgnoreCase)))
            return;

        var configPadre = menus.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Configuración clínica", StringComparison.OrdinalIgnoreCase));
        if (configPadre is null)
            return;

        var secPadre = string.IsNullOrWhiteSpace(configPadre.SecNuevoMenu) ? configPadre.Id.ToString() : configPadre.SecNuevoMenu;
        var hermanoProd = menus.FirstOrDefault(m =>
            string.Equals(m.Url?.Trim().Trim('~', '/'), "administracion/productos", StringComparison.OrdinalIgnoreCase));
        var orden = hermanoProd is not null ? hermanoProd.OrdenMenu : 0;

        var nuevo = new MenuItemModel
        {
            Id = 1109,
            Descripcion = "Servicios de la veterinaria",
            Url = "administracion/servicios",
            Habilitado = true,
            PadreNuevoMenu = secPadre,
            SecNuevoMenu = "1109",
            OrdenMenu = orden
        };

        var idxProd = hermanoProd is not null ? menus.IndexOf(hermanoProd) : -1;
        if (idxProd >= 0)
            menus.Insert(idxProd + 1, nuevo);
        else
            menus.Add(nuevo);
    }

    private static void AsegurarPetshopYPeluqueriaEnMenus(List<MenuItemModel> menus)
    {
        static string NormUrl(string? u) => (u ?? string.Empty).Trim().Trim('~', '/').ToLowerInvariant();
        static string NormDesc(string? d) => (d ?? string.Empty).Trim().ToUpperInvariant();
        bool ExisteUrlExacta(string url) => menus.Any(m => string.Equals(NormUrl(m.Url), url.ToLowerInvariant(), StringComparison.Ordinal));
        bool ExisteSeccion(string nombre) => menus.Any(m =>
            string.Equals(m.Url, "seccion", StringComparison.OrdinalIgnoreCase) &&
            (NormDesc(m.Descripcion) == nombre || NormDesc(m.Descripcion) == nombre.Replace("Í", "I")));

        var nextSec = Math.Max(9500, menus.Select(m => int.TryParse(m.SecNuevoMenu, out var n) ? n : 0).DefaultIfEmpty(0).Max()) + 1;
        var nextId = Math.Max(9500, menus.Select(m => m.Id).DefaultIfEmpty(0).Max()) + 1;

        MenuItemModel CrearItem(string descripcion, string url, string padreSec, int orden)
        {
            var sec = (nextSec++).ToString();
            return new MenuItemModel
            {
                Id = nextId++,
                SecNuevoMenu = sec,
                Descripcion = descripcion,
                Url = url,
                PadreNuevoMenu = padreSec,
                Habilitado = true,
                OrdenMenu = orden
            };
        }

        // Eliminar el acceso directo duplicado a Servicios y precios de peluquería si existía en plantillas guardadas.
        menus.RemoveAll(m => (m.Url ?? string.Empty).Contains("categoria=peluqueria", StringComparison.OrdinalIgnoreCase));

        var faltantes = new List<(string Descripcion, string Url)>();
        if (!ExisteSeccion("PETSHOP")) faltantes.Add(("PETSHOP", "seccion"));
        if (!ExisteUrlExacta("petshop/pedidos")) faltantes.Add(("Pedidos Petshop", "petshop/pedidos"));
        if (!ExisteUrlExacta("petshop/catalogo")) faltantes.Add(("Catálogo de productos", "petshop/catalogo"));
        if (!ExisteUrlExacta("petshop/configuracion")) faltantes.Add(("Configuración de tienda", "petshop/configuracion"));

        if (!ExisteSeccion("PELUQUERÍA")) faltantes.Add(("PELUQUERÍA", "seccion"));
        if (!ExisteUrlExacta("peluqueria/citas")) faltantes.Add(("Agenda de peluquería", "peluqueria/citas"));
        if (!ExisteUrlExacta("peluqueria/ordenes")) faltantes.Add(("Órdenes de peluquería", "peluqueria/ordenes"));

        if (faltantes.Count == 0)
            return;

        // Ordenar raíces actuales para ubicar la inserción justo antes de la sección ADMINISTRACIÓN.
        var raices = menus
            .Where(m => string.IsNullOrWhiteSpace(m.PadreNuevoMenu) || m.PadreNuevoMenu == "0")
            .OrderBy(m => m.OrdenMenu > 0 ? m.OrdenMenu : int.TryParse(m.SecNuevoMenu, out var s) ? s : int.MaxValue)
            .ToList();

        var secAdmin = raices.FirstOrDefault(m =>
            string.Equals(m.Url, "seccion", StringComparison.OrdinalIgnoreCase) &&
            (NormDesc(m.Descripcion) == "ADMINISTRACIÓN" || NormDesc(m.Descripcion) == "ADMINISTRACION"));

        var ordenInsercion = secAdmin is not null
            ? (secAdmin.OrdenMenu > 0 ? secAdmin.OrdenMenu : (raices.IndexOf(secAdmin) + 1))
            : (raices.Select(m => m.OrdenMenu).DefaultIfEmpty(0).Max() + 1);

        if (secAdmin is not null)
        {
            var desplazo = faltantes.Count;
            foreach (var raiz in raices.Where(r => (r.OrdenMenu > 0 ? r.OrdenMenu : (raices.IndexOf(r) + 1)) >= ordenInsercion))
            {
                if (raiz.OrdenMenu <= 0)
                    raiz.OrdenMenu = raices.IndexOf(raiz) + 1;
                raiz.OrdenMenu += desplazo;
            }
        }

        var cursor = ordenInsercion;
        var idxInsert = secAdmin is not null ? menus.IndexOf(secAdmin) : menus.Count;
        foreach (var (desc, url) in faltantes)
        {
            var nuevo = CrearItem(desc, url, "0", cursor++);
            if (idxInsert >= 0 && idxInsert <= menus.Count)
            {
                menus.Insert(idxInsert, nuevo);
                idxInsert++;
            }
            else
            {
                menus.Add(nuevo);
            }
        }
    }

    private static void AsegurarFeedbackEnMenus(List<MenuItemModel> menus)
    {
        bool tieneFeedback = menus.Any(m => string.Equals(PermisosNavegacion.Normalizar(m.Url ?? string.Empty), "feedback", StringComparison.OrdinalIgnoreCase));
        bool tieneSoporte = menus.Any(m => string.Equals(PermisosNavegacion.Normalizar(m.Url ?? string.Empty), "soporte", StringComparison.OrdinalIgnoreCase));
        if (tieneFeedback && tieneSoporte)
            return;

        var nextSec = Math.Max(9800, menus.Select(m => int.TryParse(m.SecNuevoMenu, out var n) ? n : 0).DefaultIfEmpty(0).Max()) + 1;
        var nextId = Math.Max(9800, menus.Select(m => m.Id).DefaultIfEmpty(0).Max()) + 1;
        var maxOrden = menus
            .Where(m => string.IsNullOrWhiteSpace(m.PadreNuevoMenu) || m.PadreNuevoMenu == "0")
            .Select(m => m.OrdenMenu)
            .DefaultIfEmpty(0)
            .Max();

        var seccion = menus.FirstOrDefault(m =>
            string.Equals(m.Url, "seccion", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals((m.Descripcion ?? string.Empty).Trim(), "SOPORTE Y FEEDBACK", StringComparison.OrdinalIgnoreCase) ||
             string.Equals((m.Descripcion ?? string.Empty).Trim(), "FEEDBACK", StringComparison.OrdinalIgnoreCase)));

        if (seccion is null)
        {
            var secSeccion = (nextSec++).ToString();
            seccion = new MenuItemModel
            {
                Id = nextId++,
                SecNuevoMenu = secSeccion,
                Descripcion = "SOPORTE Y FEEDBACK",
                Url = "seccion",
                PadreNuevoMenu = "0",
                Habilitado = true,
                OrdenMenu = ++maxOrden
            };
            menus.Add(seccion);
        }
        else if (!tieneSoporte && string.Equals((seccion.Descripcion ?? string.Empty).Trim(), "FEEDBACK", StringComparison.OrdinalIgnoreCase))
        {
            seccion.Descripcion = "SOPORTE Y FEEDBACK";
        }

        if (!tieneSoporte)
        {
            var secSoporte = (nextSec++).ToString();
            var itemSoporte = new MenuItemModel
            {
                Id = nextId++,
                SecNuevoMenu = secSoporte,
                Descripcion = "Soporte técnico",
                Url = "soporte",
                PadreNuevoMenu = "0",
                Habilitado = true,
                OrdenMenu = ++maxOrden
            };
            var idxFeedback = menus.FindIndex(m => string.Equals(PermisosNavegacion.Normalizar(m.Url ?? string.Empty), "feedback", StringComparison.OrdinalIgnoreCase));
            if (idxFeedback >= 0)
            {
                var fb = menus[idxFeedback];
                itemSoporte.PadreNuevoMenu = fb.PadreNuevoMenu;
                itemSoporte.OrdenMenu = fb.OrdenMenu > 0 ? fb.OrdenMenu : maxOrden;
                if (fb.OrdenMenu > 0) fb.OrdenMenu += 1;
                menus.Insert(idxFeedback, itemSoporte);
            }
            else
            {
                menus.Add(itemSoporte);
            }
        }

        if (!tieneFeedback)
        {
            var secItem = (nextSec++).ToString();
            menus.Add(new MenuItemModel
            {
                Id = nextId++,
                SecNuevoMenu = secItem,
                Descripcion = "Feedback",
                Url = "feedback",
                PadreNuevoMenu = "0",
                Habilitado = true,
                OrdenMenu = ++maxOrden
            });
        }
    }

    private static void AsegurarReportesInternosEnSeguridad(List<MenuItemModel> menus)
    {
        if (menus.Any(m => string.Equals(m.Url?.Trim().Trim('~', '/'), "reportes/tiempos-internos", StringComparison.OrdinalIgnoreCase)))
            return;

        var segPadre = menus.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Seguridad", StringComparison.OrdinalIgnoreCase));
        if (segPadre is null)
            return;

        var sec = (menus.Select(m => int.TryParse(m.SecNuevoMenu, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1).ToString();
        var orden = (menus.Where(m => m.PadreNuevoMenu == segPadre.SecNuevoMenu).Select(m => m.OrdenMenu).DefaultIfEmpty(0).Max()) + 1;
        menus.Add(new MenuItemModel
        {
            Id = int.TryParse(sec, out var idNum) ? idNum : 0,
            SecNuevoMenu = sec,
            PadreNuevoMenu = segPadre.SecNuevoMenu,
            Descripcion = "Reportes internos",
            Url = "reportes/tiempos-internos",
            OrdenMenu = orden,
            Habilitado = true
        });
    }

    private static void UbicarArqueoEnFacturas(List<MenuItemModel> menus)
    {
        var facturacion = menus.FirstOrDefault(m => string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Facturación", StringComparison.OrdinalIgnoreCase));
        if (facturacion is null) return;

        var facturas = menus.FirstOrDefault(m => m.PadreNuevoMenu == facturacion.SecNuevoMenu &&
            string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Facturas", StringComparison.OrdinalIgnoreCase));
        var padre = facturas ?? facturacion;
        var arqueo = menus.FirstOrDefault(m => PermisosNavegacion.Normalizar(m.Url ?? "") == "contabilidad/arqueo-caja");
        if (arqueo is not null && arqueo.PadreNuevoMenu == padre.SecNuevoMenu) return;

        var orden = menus.Where(m => m.PadreNuevoMenu == padre.SecNuevoMenu)
            .Select(m => m.OrdenMenu).DefaultIfEmpty(0).Max() + 1;
        if (arqueo is not null)
        {
            // Conservar el ID, la ruta y la asignación de permisos existentes.
            arqueo.PadreNuevoMenu = padre.SecNuevoMenu;
            arqueo.OrdenMenu = orden;
            return;
        }

        var id = menus.Select(m => int.TryParse(m.SecNuevoMenu, out var n) ? n : 0).DefaultIfEmpty(9500).Max() + 1;
        menus.Add(new MenuItemModel
        {
            Id = id,
            SecNuevoMenu = id.ToString(),
            PadreNuevoMenu = padre.SecNuevoMenu,
            Descripcion = "Arqueo de caja",
            Url = "contabilidad/arqueo-caja",
            OrdenMenu = orden,
            Habilitado = true
        });
    }

    private static void AsegurarJerarquiaAdministracionYContabilidad(List<MenuItemModel> menus)
    {
        var contabilidad = menus.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Contabilidad", StringComparison.OrdinalIgnoreCase));
        if (contabilidad is null)
            return;

        int NextSec() => menus.Select(m => int.TryParse(m.SecNuevoMenu, out var n) ? n : 0).DefaultIfEmpty(9500).Max() + 1;
        bool ExisteUrl(string url) => menus.Any(m => string.Equals(m.Url?.Trim().Trim('~', '/'), url, StringComparison.OrdinalIgnoreCase));

        // 1. Promover Compras, Abonos, Inventarios y Activos fijos e intangibles al mismo nivel que Facturación y Contabilidad
        var gruposPromover = new[] { "Compras", "Abonos", "Inventarios", "Activos fijos e intangibles" };
        var ordenBase = contabilidad.OrdenMenu > 0 ? contabilidad.OrdenMenu : 100;

        var compras = menus.FirstOrDefault(m => m.PadreNuevoMenu == contabilidad.SecNuevoMenu && string.Equals(m.Descripcion?.Trim(), "Compras", StringComparison.OrdinalIgnoreCase));
        var abonos = menus.FirstOrDefault(m =>
            (m.PadreNuevoMenu == contabilidad.SecNuevoMenu || m.PadreNuevoMenu == "0") &&
            (string.Equals(m.Descripcion?.Trim(), "Abonos", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(m.Descripcion?.Trim(), "Cartera", StringComparison.OrdinalIgnoreCase)));
        var inventarios = menus.FirstOrDefault(m => m.PadreNuevoMenu == contabilidad.SecNuevoMenu && string.Equals(m.Descripcion?.Trim(), "Inventarios", StringComparison.OrdinalIgnoreCase));
        var bancos = menus.FirstOrDefault(m => m.PadreNuevoMenu == contabilidad.SecNuevoMenu && string.Equals(m.Descripcion?.Trim(), "Bancos y anticipos", StringComparison.OrdinalIgnoreCase));
        var activos = menus.FirstOrDefault(m => m.PadreNuevoMenu == contabilidad.SecNuevoMenu && string.Equals(m.Descripcion?.Trim(), "Activos fijos e intangibles", StringComparison.OrdinalIgnoreCase));

        if (compras is not null) compras.PadreNuevoMenu = "0";
        if (abonos is not null)
        {
            abonos.PadreNuevoMenu = "0";
            abonos.Descripcion = "Cartera";
            if (!ExisteUrl("contabilidad/arqueo-caja"))
            {
                var secArq = NextSec().ToString();
                menus.Add(new MenuItemModel
                {
                    Id = int.Parse(secArq),
                    SecNuevoMenu = secArq,
                    PadreNuevoMenu = abonos.SecNuevoMenu,
                    Descripcion = "Arqueo de caja",
                    Url = "contabilidad/arqueo-caja",
                    OrdenMenu = 6,
                    Habilitado = true
                });
            }
        }
        if (inventarios is not null) inventarios.PadreNuevoMenu = "0";
        if (bancos is not null) bancos.PadreNuevoMenu = "0";
        if (activos is not null) activos.PadreNuevoMenu = "0";

        // 2. Asegurar Configuración de asientos y Asientos pendientes dentro de Libros y estados financieros
        var libros = menus.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.Url) &&
            string.Equals(m.Descripcion?.Trim(), "Libros y estados financieros", StringComparison.OrdinalIgnoreCase));
        if (libros is not null)
        {
            if (!ExisteUrl("contabilidad/libros/configuracion-asientos"))
            {
                var sec = NextSec().ToString();
                menus.Add(new MenuItemModel
                {
                    Id = int.Parse(sec),
                    SecNuevoMenu = sec,
                    PadreNuevoMenu = libros.SecNuevoMenu,
                    Descripcion = "Configuración de asientos",
                    Url = "contabilidad/libros/configuracion-asientos",
                    OrdenMenu = 2,
                    Habilitado = true
                });
            }
            if (!ExisteUrl("contabilidad/libros/asientos-pendientes"))
            {
                var sec = NextSec().ToString();
                menus.Add(new MenuItemModel
                {
                    Id = int.Parse(sec),
                    SecNuevoMenu = sec,
                    PadreNuevoMenu = libros.SecNuevoMenu,
                    Descripcion = "Asientos pendientes",
                    Url = "contabilidad/libros/asientos-pendientes",
                    OrdenMenu = 4,
                    Habilitado = true
                });
            }
        }

        // 3. Asegurar grupo Nómina en el nivel raíz bajo Administración
        var nomina = menus.FirstOrDefault(m =>
            string.IsNullOrWhiteSpace(m.Url) &&
            (string.Equals(m.Descripcion?.Trim(), "Nómina", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(m.Descripcion?.Trim(), "Nomina", StringComparison.OrdinalIgnoreCase)));
        if (nomina is null)
        {
            var secNom = NextSec().ToString();
            nomina = new MenuItemModel
            {
                Id = int.Parse(secNom),
                SecNuevoMenu = secNom,
                PadreNuevoMenu = "0",
                Descripcion = "Nómina",
                Url = "",
                OrdenMenu = ordenBase + 1,
                Habilitado = true
            };
            menus.Add(nomina);
        }
        else if (nomina.PadreNuevoMenu == contabilidad.SecNuevoMenu)
        {
            nomina.PadreNuevoMenu = "0";
        }

        if (!ExisteUrl("contabilidad/nomina/empleados"))
        {
            var sec = NextSec().ToString();
            menus.Add(new MenuItemModel { Id = int.Parse(sec), SecNuevoMenu = sec, PadreNuevoMenu = nomina.SecNuevoMenu, Descripcion = "Empleados y contratos", Url = "contabilidad/nomina/empleados", OrdenMenu = 1, Habilitado = true });
        }
        if (!ExisteUrl("contabilidad/nomina/rubros-anticipos"))
        {
            var sec = NextSec().ToString();
            menus.Add(new MenuItemModel { Id = int.Parse(sec), SecNuevoMenu = sec, PadreNuevoMenu = nomina.SecNuevoMenu, Descripcion = "Rubros y anticipos", Url = "contabilidad/nomina/rubros-anticipos", OrdenMenu = 2, Habilitado = true });
        }
        if (!ExisteUrl("contabilidad/nomina/roles"))
        {
            var sec = NextSec().ToString();
            menus.Add(new MenuItemModel { Id = int.Parse(sec), SecNuevoMenu = sec, PadreNuevoMenu = nomina.SecNuevoMenu, Descripcion = "Roles de pago", Url = "contabilidad/nomina/roles", OrdenMenu = 3, Habilitado = true });
        }

        // 4. Reordenar los módulos raíz de Administración para que aparezcan en orden limpio entre Facturación y Reportes clínicos / SISTEMA
        var facturacion = menus.FirstOrDefault(m => string.IsNullOrWhiteSpace(m.Url) && string.Equals(m.Descripcion?.Trim(), "Facturación", StringComparison.OrdinalIgnoreCase));
        if (facturacion is not null)
        {
            var ordenFact = facturacion.OrdenMenu;
            var ordenables = new List<MenuItemModel>();
            if (compras is not null) ordenables.Add(compras);
            if (abonos is not null) ordenables.Add(abonos);
            if (inventarios is not null) ordenables.Add(inventarios);
            ordenables.Add(contabilidad);
            if (bancos is not null) ordenables.Add(bancos);
            if (activos is not null) ordenables.Add(activos);
            ordenables.Add(nomina);

            // Desplazar los ítems raíz que venían después de Contabilidad (como Reportes clínicos y SISTEMA) para hacer espacio
            var desplazamiento = ordenables.Count + 2;
            var setOrdenables = ordenables.Select(x => x.SecNuevoMenu).ToHashSet();
            foreach (var raiz in menus.Where(m => m.PadreNuevoMenu == "0" && m.OrdenMenu > ordenFact && !setOrdenables.Contains(m.SecNuevoMenu)))
            {
                raiz.OrdenMenu += desplazamiento;
            }

            var cursor = ordenFact + 1;
            foreach (var mod in ordenables)
            {
                mod.OrdenMenu = cursor++;
            }
        }
        _ = gruposPromover;
    }

    private static bool MenuDisponible(MenuItemModel menu) =>
        !string.Equals(menu.Url?.Trim().Trim('~', '/'), "contabilidad/configuracion/seguridad", StringComparison.OrdinalIgnoreCase);

    // Conservar el permiso asignable para ver el saldo en el dashboard,
    // pero ya no mostrarlo como una vista independiente en las plantillas.
    private static bool MenuVisibleEnNavegacion(MenuItemModel menu) =>
        MenuDisponible(menu) && PermisosNavegacion.Normalizar(menu.Url ?? "") != "contabilidad/saldo-documentos";

    private static List<MenuItemModel> NormalizarIdsMenu(List<MenuItemModel> menus)
    {
        var nextId = menus.Select(m => m.Id).DefaultIfEmpty(0).Max() + 1;
        var usados = new HashSet<int>();
        foreach (var m in menus)
        {
            if (m.Id <= 0 || !usados.Add(m.Id))
            {
                m.Id = nextId++;
                usados.Add(m.Id);
            }
        }
        return menus;
    }

    public async Task<List<MenuPlantillaModel>> ObtenerPlantillasMenuAsync(int? localidadId = null, int? idUser = null)
    {
        try
        {
            await AsegurarEstructuraMenuAsync();
            var empresa = await ResolverEmpresaMenuAsync(localidadId, idUser);
            await AsegurarPlantillaClasicaAsync(empresa);
            const string sql = @"
                SELECT id AS Id,
                       nombre AS Nombre,
                       descripcion AS Descripcion,
                       items_json AS ItemsJson,
                       es_activa AS EsActiva,
                       es_predeterminada AS EsPredeterminada,
                       fecha_creacion AS FechaCreacion,
                       fecha_actualizacion AS FechaActualizacion
                FROM dbo.vt_menu_plantillas
                WHERE idEmpresa = @Empresa
                ORDER BY es_activa DESC, es_predeterminada DESC, nombre ASC";
            return (await _sql.QueryAsync<MenuPlantillaModel>(sql, new { Empresa = empresa })).ToList();
        }
        catch { return []; }
    }

    private async Task AsegurarPlantillaClasicaAsync(int empresaId)
    {
        await _sql.ExecuteAsync(@"
            ;WITH Dups AS (
                SELECT id, ROW_NUMBER() OVER (ORDER BY es_activa DESC, id ASC) AS rn
                FROM dbo.vt_menu_plantillas
                WHERE idEmpresa = @Empresa AND es_predeterminada = 1
            )
            DELETE FROM Dups WHERE rn > 1;",
            new { Empresa = empresaId });

        var json = System.Text.Json.JsonSerializer.Serialize(ConstruirItemsPlantillaClasica());
        var predet = await _sql.QueryFirstOrDefaultAsync<MenuPlantillaModel>(
            "SELECT TOP 1 id AS Id, items_json AS ItemsJson, es_activa AS EsActiva FROM dbo.vt_menu_plantillas WHERE idEmpresa = @Empresa AND es_predeterminada = 1",
            new { Empresa = empresaId });
        if (predet is not null)
        {
            if (!predet.EsActiva && (
                string.IsNullOrWhiteSpace(predet.ItemsJson)
                || !predet.ItemsJson.Contains("\"Url\":\"seccion\"", StringComparison.OrdinalIgnoreCase)
                || !predet.ItemsJson.Contains("petshop/pedidos", StringComparison.OrdinalIgnoreCase)
                || !predet.ItemsJson.Contains("peluqueria/ordenes", StringComparison.OrdinalIgnoreCase)
                || !predet.ItemsJson.Contains("\"Url\":\"feedback\"", StringComparison.OrdinalIgnoreCase)
                || !predet.ItemsJson.Contains("\"Url\":\"soporte\"", StringComparison.OrdinalIgnoreCase)
                || predet.ItemsJson.Contains("categoria=peluqueria", StringComparison.OrdinalIgnoreCase)))
            {
                await _sql.ExecuteAsync(
                    "UPDATE dbo.vt_menu_plantillas SET items_json = @ItemsJson, fecha_actualizacion = SYSUTCDATETIME() WHERE id = @Id",
                    new { predet.Id, ItemsJson = json });
            }
            return;
        }

        await _sql.ExecuteAsync(@"
            INSERT INTO dbo.vt_menu_plantillas (idEmpresa, nombre, descripcion, items_json, es_activa, es_predeterminada)
            VALUES (@Empresa, N'Diseño clásico del sistema', N'Organización original de menús y submenús de e-ForVets.', @ItemsJson, 0, 1)",
            new { Empresa = empresaId, ItemsJson = json });
    }

    private static List<MenuItemModel> ConstruirItemsPlantillaClasica()
    {
        var items = new List<MenuItemModel>();
        var orden = 1;
        var nextSec = 9001;

        string AddItem(string descripcion, string url, string padreSec)
        {
            var sec = (nextSec++).ToString();
            items.Add(new MenuItemModel
            {
                SecNuevoMenu = sec,
                Descripcion = descripcion,
                Url = url,
                PadreNuevoMenu = padreSec,
                Habilitado = true,
                OrdenMenu = orden++
            });
            return sec;
        }

        // General
        AddItem("GENERAL", "seccion", "0");
        AddItem("Dashboard", "dashboard", "0");
        AddItem("Planes y suscripciones", "suscripciones", "0");

        // Gestión
        AddItem("GESTIÓN", "seccion", "0");
        var admision = AddItem("Admisión", "", "0");
        AddItem("Clientes, tutores y mascotas", "admision/clientes-pacientes", admision);
        AddItem("Recepción de órdenes", "admision/ordenes", admision);
        AddItem("Agenda de citas", "admision/citas", admision);

        var auxiliares = AddItem("Auxiliares", "", "0");
        AddItem("Triaje de ingreso", "admision/triaje", auxiliares);

        AddItem("Seguimiento clínico", "seguimiento/clinico", "0");
        AddItem("Recordatorios", "gestion/recordatorios", "0");

        // Atención clínica
        AddItem("ATENCIÓN CLÍNICA", "seccion", "0");
        var consulta = AddItem("Consulta e historia", "", "0");
        AddItem("Anamnesis", "consulta/fichamedica", consulta);
        AddItem("Apuntes a historias", "consulta/historial/apuntes", consulta);
        AddItem("Recetario médico", "consulta/recetario", consulta);
        AddItem("Expediente / Lotes fichas", "consulta/imprimir-fichas", consulta);

        var hosp = AddItem("Hospitalización 24h", "", "0");
        AddItem("Bandeja de órdenes", "kardex/ordenes", hosp);
        AddItem("Signos y balance hídrico", "kardex/signos", hosp);
        AddItem("Evolución médica", "consulta/evoluciones", hosp);
        AddItem("Ficha de hospitalización y Monitoreo", "hospitalizacion/ficha-actualizada", hosp);
        AddItem("Transfusiones sanguíneas", "hospitalizacion/fichas-complementarias", hosp);
        AddItem("Epicrisis", "hospitalizacion/epicrisis", hosp);
        AddItem("Consentimientos y alta", "consulta/autorizaciones", hosp);

        var quirofano = AddItem("Quirófano y anestesia", "", "0");
        AddItem("Pausa de seguridad", "quirofano/pausa-seguridad", quirofano);
        AddItem("Monitorización de operación", "quirofano/monitorizacion-anestesia", quirofano);
        AddItem("Protocolo quirúrgico", "quirofano/protocolo", quirofano);
        AddItem("Recuperación postanestésica", "quirofano/recuperacion", quirofano);

        AddItem("Farmacia y despacho", "farmacia", "0");
        // AddItem("Operaciones clínicas", "operaciones/clinicas", "0");
        AddItem("Programación clínica", "programacion/clinica", "0");

        var lab = AddItem("Laboratorio e imagen", "", "0");
        AddItem("Órdenes de diagnóstico", "diagnostico/laboratorio", lab);
        AddItem("Bandeja de resultados", "diagnostico/bandeja", lab);

        // Petshop (módulo opcional)
        AddItem("PETSHOP", "seccion", "0");
        AddItem("Pedidos Petshop", "petshop/pedidos", "0");
        AddItem("Catálogo de productos", "petshop/catalogo", "0");
        AddItem("Configuración de tienda", "petshop/configuracion", "0");

        // Peluquería (módulo opcional)
        AddItem("PELUQUERÍA", "seccion", "0");
        AddItem("Agenda de peluquería", "peluqueria/citas", "0");
        AddItem("Órdenes de peluquería", "peluqueria/ordenes", "0");

        // Administración: Facturación
        AddItem("ADMINISTRACIÓN", "seccion", "0");
        var facturacion = AddItem("Facturación", "", "0");
        var factFacturas = AddItem("Facturas", "", facturacion);
        AddItem("Pre-facturación veterinaria", "facturacion/proformas", factFacturas);
        AddItem("Nueva Factura", "facturacion/nueva", factFacturas);
        AddItem("Mis Facturas", "facturas", factFacturas);

        var factOtros = AddItem("Emisión de otros Documentos", "", facturacion);
        AddItem("Guía de Remisión", "facturacion/guia-remision", factOtros);
        AddItem("Liquidación de Compra", "compras/nueva-liquidacion", factOtros);
        AddItem("Nota de Crédito", "facturacion/nota-credito", factOtros);
        AddItem("Nota de Débito", "facturacion/nota-debito", factOtros);

        var factGen = AddItem("Documentos Generados", "", facturacion);
        AddItem("Mis Notas de Crédito", "facturacion/notas-credito-generadas", factGen);
        AddItem("Mis Retenciones", "facturacion/retenciones-generadas", factGen);
        AddItem("Mis Guías de Remisión", "facturacion/guias-remision-generadas", factGen);
        AddItem("Mis Liquidaciones Compras", "compras/liquidaciones-generadas", factGen);
        AddItem("Mis Notas de Débito", "facturacion/notas-debito-generadas", factGen);

        var factRet = AddItem("Retención de compras", "", facturacion);
        AddItem("Retención de compra", "compras/importar-xml", factRet);

        var factConf = AddItem("Configuración", "", facturacion);
        AddItem("Emisor", "facturacion/configuracion/emisor", factConf);
        AddItem("Firma", "facturacion/configuracion/firma", factConf);
        AddItem("Cajas y secuencias", "facturacion/configuracion/caja", factConf);
        AddItem("Recargar documentos", "contabilidad/compra-documentos", factConf);

        // Administración: Compras, Abonos, Inventarios, Contabilidad, Activos Fijos y Nómina al mismo nivel
        var contCompras = AddItem("Compras", "", "0");
        AddItem("Proveedores", "contabilidad/proveedores", contCompras);
        AddItem("Órdenes de compra", "contabilidad/compras/ordenes", contCompras);
        AddItem("Registrar la compra", "contabilidad/compras/nueva-factura", contCompras);
        AddItem("Recepción de compra", "contabilidad/compras/recepciones", contCompras);
        AddItem("Mis compras", "contabilidad/mis-compras", contCompras);
        AddItem("Descargar compras SRI", "contabilidad/compras/descargar-sri", contCompras);
        AddItem("Retenciones de compra", "contabilidad/compras/importar-xml", contCompras);
        AddItem("Mis Retenciones", "contabilidad/facturacion/retenciones-generadas", contCompras);
        AddItem("Liquidación de Compra", "contabilidad/compras/nueva-liquidacion", contCompras);
        AddItem("Mis Liquidaciones Compras", "contabilidad/compras/liquidaciones-generadas", contCompras);

        var contAbonos = AddItem("Cartera", "", "0");
        AddItem("Cuentas Por Cobrar", "contabilidad/cuentas-por-cobrar", contAbonos);
        AddItem("Cuentas Por Pagar", "contabilidad/cuentas-por-pagar", contAbonos);
        AddItem("Registrar pago", "contabilidad/cuentas-por-pagar/registrar", contAbonos);
        AddItem("Estado de cuenta proveedores", "contabilidad/cuentas-por-pagar/estado-cuenta", contAbonos);
        AddItem("Clientes / Terceros", "contabilidad/clientes", contAbonos);
        AddItem("Arqueo de caja", "contabilidad/arqueo-caja", factFacturas);

        var contInv = AddItem("Inventarios", "", "0");
        AddItem("Inventarios / Kardex", "contabilidad/inventarios", contInv);
        AddItem("Asignar stock a productos", "contabilidad/inventarios/asignar-stock", contInv);
        AddItem("Bodegas", "contabilidad/inventarios/bodegas", contInv);
        AddItem("Operaciones de inventario", "contabilidad/inventarios/operaciones", contInv);
        AddItem("Reportes de inventario", "contabilidad/inventarios/reportes", contInv);
        AddItem("Productos sujetos a fiscalización", "contabilidad/inventarios/fiscalizacion", contInv);

        var contabilidad = AddItem("Contabilidad", "", "0");
        var contLibros = AddItem("Libros y estados financieros", "", contabilidad);
        AddItem("Plan de cuentas", "contabilidad/libros/plan-cuentas", contLibros);
        AddItem("Configuración de asientos", "contabilidad/libros/configuracion-asientos", contLibros);
        AddItem("Asientos contables", "contabilidad/libros/asientos", contLibros);
        AddItem("Asientos pendientes", "contabilidad/libros/asientos-pendientes", contLibros);
        AddItem("Libro diario", "contabilidad/libros/libro-diario", contLibros);
        AddItem("Libro mayor", "contabilidad/libros/libro-mayor", contLibros);
        AddItem("Balance de comprobación", "contabilidad/libros/balance-comprobacion", contLibros);
        AddItem("Balance general", "contabilidad/libros/balance-general", contLibros);
        AddItem("Estado de resultados", "contabilidad/libros/estado-resultados", contLibros);
        AddItem("Flujo de efectivo", "contabilidad/libros/flujo-efectivo", contLibros);
        AddItem("Anexo Transaccional (ATS)", "contabilidad/libros/ats", contLibros);

        var contBancos = AddItem("Bancos y anticipos", "", "0");
        AddItem("Bancos y conciliación", "contabilidad/bancos", contBancos);
        AddItem("Anticipos", "contabilidad/anticipos", contBancos);

        var contActivos = AddItem("Activos fijos e intangibles", "", "0");
        AddItem("Registro de activos", "contabilidad/activos-fijos/registro", contActivos);
        AddItem("Categorías de activos", "contabilidad/activos-fijos/categorias", contActivos);
        AddItem("Movimientos de activos", "contabilidad/activos-fijos/movimientos", contActivos);
        AddItem("Depreciación mensual", "contabilidad/activos-fijos/depreciacion", contActivos);
        AddItem("Reportes de activos", "contabilidad/activos-fijos/reportes", contActivos);
        AddItem("Registro de intangibles", "contabilidad/activos-fijos/intangibles/registro", contActivos);
        AddItem("Categorías de intangibles", "contabilidad/activos-fijos/intangibles/categorias", contActivos);
        AddItem("Movimientos de intangibles", "contabilidad/activos-fijos/intangibles/movimientos", contActivos);
        AddItem("Amortización mensual", "contabilidad/activos-fijos/intangibles/amortizacion", contActivos);
        AddItem("Reportes de intangibles", "contabilidad/activos-fijos/intangibles/reportes", contActivos);

        var contNomina = AddItem("Nómina", "", "0");
        AddItem("Empleados y contratos", "contabilidad/nomina/empleados", contNomina);
        AddItem("Rubros y anticipos", "contabilidad/nomina/rubros-anticipos", contNomina);
        AddItem("Roles de pago", "contabilidad/nomina/roles", contNomina);

        AddItem("Reportes clínicos", "reportes/clinicos", "0");

        // Sistema
        AddItem("SISTEMA", "seccion", "0");
        var sisConfig = AddItem("Configuración clínica", "", "0");
        AddItem("Empresas", "administracion/empresas", sisConfig);
        AddItem("Catálogos clínicos", "administracion/catalogos", sisConfig);
        AddItem("Diagnósticos", "administracion/diagnosticos", sisConfig);
        AddItem("Productos de la veterinaria", "administracion/productos", sisConfig);
        AddItem("Servicios de la veterinaria", "administracion/servicios", sisConfig);
        AddItem("Localidades y especialidades", "administracion/localidades", sisConfig);
        AddItem("Organización de menús", "administracion/menus", sisConfig);

        var sisOrg = AddItem("Organización", "", "0");
        AddItem("Pisos y consultorios", "programacion/consultorios", sisOrg);
        AddItem("Salas de quirófano", "programacion/salas-quirofano", sisOrg);
        AddItem("Jaulas", "programacion/jaulas", sisOrg);

        var sisSeg = AddItem("Seguridad", "", "0");
        AddItem("Usuarios", "administracion/usuarios", sisSeg);
        AddItem("Roles", "administracion/roles", sisSeg);
        AddItem("Asignar permisos", "administracion/roles-permisos", sisSeg);
        AddItem("Configuración contable", "contabilidad/configuracion/general", sisSeg);
        AddItem("Bitácora de auditoría", "administracion/bitacora", sisSeg);
        AddItem("Reportes internos", "reportes/tiempos-internos", sisSeg);

        // Soporte y Feedback (al fondo del menú)
        AddItem("SOPORTE Y FEEDBACK", "seccion", "0");
        AddItem("Soporte técnico", "soporte", "0");
        AddItem("Feedback", "feedback", "0");

        return items;
    }

    public async Task<(bool Exito, string Mensaje, int? Id)> GuardarPlantillaMenuAsync(
        string nombre,
        string? descripcion,
        IReadOnlyCollection<MenuItemModel> items,
        int? idExistente,
        bool activar,
        int adminId,
        int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.", null);
        if (string.IsNullOrWhiteSpace(nombre)) return (false, "Ingresa un nombre para la plantilla.", null);

        await AsegurarEstructuraMenuAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);

        if (idExistente is > 0)
        {
            var esPredet = await _sql.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.vt_menu_plantillas WHERE id = @Id AND idEmpresa = @Empresa AND es_predeterminada = 1",
                new { Id = idExistente.Value, Empresa = empresa });
            if (esPredet > 0)
                return (false, "La plantilla predeterminada del sistema no se puede modificar. Crea o usa una plantilla personalizada.", null);
        }

        var json = System.Text.Json.JsonSerializer.Serialize(items.Select(m => new MenuItemModel
        {
            Id = m.Id,
            SecNuevoMenu = m.SecNuevoMenu,
            Descripcion = m.Descripcion,
            PadreNuevoMenu = m.PadreNuevoMenu,
            Habilitado = m.Habilitado,
            OrdenMenu = m.OrdenMenu,
            Url = m.Url,
            Icono = m.Icono
        }));

        if (activar)
            await _sql.ExecuteAsync("UPDATE dbo.vt_menu_plantillas SET es_activa = 0 WHERE idEmpresa = @Empresa AND es_activa = 1", new { Empresa = empresa });

        int? idResultado = idExistente;
        if (idExistente is > 0)
        {
            var rows = await _sql.ExecuteAsync(@"
                UPDATE dbo.vt_menu_plantillas
                SET nombre = @Nombre,
                    descripcion = @Descripcion,
                    items_json = @ItemsJson,
                    es_activa = CASE WHEN @Activar = 1 THEN 1 ELSE es_activa END,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE id = @Id AND idEmpresa = @Empresa",
                new { Id = idExistente.Value, Empresa = empresa, Nombre = nombre.Trim(), Descripcion = descripcion?.Trim(), ItemsJson = json, Activar = activar ? 1 : 0 });
            if (rows <= 0) return (false, "No se encontró la plantilla para actualizar en esta empresa.", null);
        }
        else
        {
            idResultado = await _sql.ExecuteScalarAsync<int>(@"
                INSERT INTO dbo.vt_menu_plantillas (idEmpresa, nombre, descripcion, items_json, es_activa)
                VALUES (@Empresa, @Nombre, @Descripcion, @ItemsJson, @Activar);
                SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new { Empresa = empresa, Nombre = nombre.Trim(), Descripcion = descripcion?.Trim(), ItemsJson = json, Activar = activar ? 1 : 0 });
        }

        await _sql.RegistrarBitacoraAsync($"Guarda plantilla de menú ({empresa}): {nombre.Trim()}", adminId);
        return (true, "Plantilla guardada correctamente.", idResultado);
    }

    public async Task<(bool Exito, string Mensaje)> ActivarPlantillaMenuAsync(int plantillaId, int adminId, int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.");
        await AsegurarEstructuraMenuAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);

        var plantilla = await _sql.QueryFirstOrDefaultAsync<MenuPlantillaModel>(
            "SELECT id AS Id, nombre AS Nombre, items_json AS ItemsJson FROM dbo.vt_menu_plantillas WHERE id = @Id AND idEmpresa = @Empresa",
            new { Id = plantillaId, Empresa = empresa });
        if (plantilla is null) return (false, "La plantilla seleccionada no existe para esta empresa.");

        await _sql.ExecuteAsync("UPDATE dbo.vt_menu_plantillas SET es_activa = CASE WHEN id = @Id THEN 1 ELSE 0 END WHERE idEmpresa = @Empresa",
            new { Id = plantillaId, Empresa = empresa });
        await _sql.RegistrarBitacoraAsync($"Aplica plantilla de menú ({empresa}): {plantilla.Nombre}", adminId);
        return (true, $"Plantilla \"{plantilla.Nombre}\" aplicada al menú lateral de la empresa.");
    }

    public async Task<(bool Exito, string Mensaje)> DesactivarPlantillaMenuAsync(int adminId, int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.");
        await AsegurarEstructuraMenuAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);
        await AsegurarPlantillaClasicaAsync(empresa);
        var jsonOriginal = System.Text.Json.JsonSerializer.Serialize(ConstruirItemsPlantillaClasica());
        await _sql.ExecuteAsync(
            "UPDATE dbo.vt_menu_plantillas SET items_json = @ItemsJson, fecha_actualizacion = SYSUTCDATETIME() WHERE idEmpresa = @Empresa AND es_predeterminada = 1",
            new { Empresa = empresa, ItemsJson = jsonOriginal });
        await _sql.ExecuteAsync("UPDATE dbo.vt_menu_plantillas SET es_activa = 0 WHERE idEmpresa = @Empresa AND es_activa = 1",
            new { Empresa = empresa });
        await _sql.RegistrarBitacoraAsync($"Restaura menú lateral predeterminado ({empresa})", adminId);
        return (true, "Se restauró el menú lateral predeterminado del sistema tal como era al inicio.");
    }

    public async Task<(bool Exito, string Mensaje)> EliminarPlantillaMenuAsync(int plantillaId, int adminId, int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.");
        await AsegurarEstructuraMenuAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);
        var esPredet = await _sql.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.vt_menu_plantillas WHERE id = @Id AND idEmpresa = @Empresa AND es_predeterminada = 1",
            new { Id = plantillaId, Empresa = empresa });
        if (esPredet > 0) return (false, "No se puede eliminar la plantilla predeterminada del sistema.");
        var rows = await _sql.ExecuteAsync("DELETE FROM dbo.vt_menu_plantillas WHERE id = @Id AND idEmpresa = @Empresa",
            new { Id = plantillaId, Empresa = empresa });
        if (rows <= 0) return (false, "No se encontró la plantilla.");
        await _sql.RegistrarBitacoraAsync($"Elimina plantilla de menú #{plantillaId}", adminId);
        return (true, "Plantilla eliminada correctamente.");
    }

    public async Task<List<MenuIconoEmpresaModel>> ObtenerIconosMenuEmpresaAsync(int? localidadId = null, int? idUser = null)
    {
        try
        {
            await AsegurarTablaIconosMenuEmpresaAsync();
            var empresa = await ResolverEmpresaMenuAsync(localidadId, idUser);
            const string sql = @"
                SELECT id AS Id,
                       idEmpresa AS IdEmpresa,
                       etiqueta AS Etiqueta,
                       tipo AS Tipo,
                       valor AS Valor,
                       fecha_creacion AS FechaCreacion
                FROM dbo.vt_menu_iconos_empresa
                WHERE idEmpresa = @Empresa
                ORDER BY id DESC;";
            return (await _sql.QueryAsync<MenuIconoEmpresaModel>(sql, new { Empresa = empresa })).ToList();
        }
        catch { return []; }
    }

    public async Task<(bool Exito, string Mensaje, MenuIconoEmpresaModel? Icono)> GuardarIconoMenuEmpresaAsync(
        string etiqueta,
        string tipo,
        string? claseBi,
        byte[]? archivoImagen,
        int adminId,
        int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.", null);
        etiqueta = (etiqueta ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(etiqueta)) return (false, "Ingresa un nombre corto para el ícono.", null);
        if (etiqueta.Length > 60) etiqueta = etiqueta[..60];

        tipo = (tipo ?? "bi").Trim().ToLowerInvariant();
        string valor;

        if (tipo == "bi")
        {
            var clase = (claseBi ?? string.Empty).Trim().ToLowerInvariant();
            if (!Regex.IsMatch(clase, "^bi-[a-z0-9-]+$"))
                return (false, "Selecciona un ícono válido del catálogo.", null);
            valor = clase;
        }
        else if (tipo == "img")
        {
            if (archivoImagen is null || archivoImagen.Length == 0)
                return (false, "Selecciona una imagen PNG, JPG o WebP.", null);
            if (archivoImagen.Length > 512 * 1024)
                return (false, "La imagen no puede superar los 512 KB.", null);

            try
            {
                valor = OptimizarIconoMenuEmpresa(archivoImagen);
            }
            catch (InvalidDataException ex)
            {
                return (false, ex.Message, null);
            }
        }
        else
        {
            return (false, "Tipo de ícono no soportado.", null);
        }

        await AsegurarTablaIconosMenuEmpresaAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);

        if (tipo == "bi")
        {
            var existe = await _sql.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.vt_menu_iconos_empresa WHERE idEmpresa = @Empresa AND tipo = 'bi' AND valor = @Valor",
                new { Empresa = empresa, Valor = valor });
            if (existe > 0)
                return (false, "Ese ícono ya está agregado para tu empresa.", null);
        }

        var nuevoId = await _sql.ExecuteScalarAsync<int>(@"
            INSERT INTO dbo.vt_menu_iconos_empresa (idEmpresa, etiqueta, tipo, valor)
            VALUES (@Empresa, @Etiqueta, @Tipo, @Valor);
            SELECT CAST(SCOPE_IDENTITY() AS INT);",
            new { Empresa = empresa, Etiqueta = etiqueta, Tipo = tipo, Valor = valor });

        var creado = new MenuIconoEmpresaModel
        {
            Id = nuevoId,
            IdEmpresa = empresa,
            Etiqueta = etiqueta,
            Tipo = tipo,
            Valor = valor,
            FechaCreacion = DateTime.UtcNow
        };

        await _sql.RegistrarBitacoraAsync($"Agrega ícono personalizado de menú ({empresa}): {etiqueta} ({tipo})", adminId);
        return (true, "Ícono agregado solo para tu empresa.", creado);
    }

    public async Task<(bool Exito, string Mensaje)> EliminarIconoMenuEmpresaAsync(int iconoId, int adminId, int? localidadId = null)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.");
        await AsegurarTablaIconosMenuEmpresaAsync();
        await AsegurarEstructuraMenuAsync();
        var empresa = await ResolverEmpresaMenuAsync(localidadId, adminId);

        var icono = await _sql.QueryFirstOrDefaultAsync<MenuIconoEmpresaModel>(
            "SELECT id AS Id, etiqueta AS Etiqueta, valor AS Valor FROM dbo.vt_menu_iconos_empresa WHERE id = @Id AND idEmpresa = @Empresa",
            new { Id = iconoId, Empresa = empresa });
        if (icono is null) return (false, "No se encontró el ícono en esta empresa.");

        var plantillas = await _sql.QueryAsync<MenuPlantillaModel>(
            "SELECT nombre AS Nombre, items_json AS ItemsJson FROM dbo.vt_menu_plantillas WHERE idEmpresa = @Empresa",
            new { Empresa = empresa });
        var jsonOpts = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (var plantilla in plantillas)
        {
            if (string.IsNullOrWhiteSpace(plantilla.ItemsJson)) continue;
            List<MenuItemModel>? items;
            try
            {
                items = System.Text.Json.JsonSerializer.Deserialize<List<MenuItemModel>>(plantilla.ItemsJson, jsonOpts);
            }
            catch
            {
                continue;
            }
            var usado = items?.FirstOrDefault(m => string.Equals(m.Icono, icono.Valor, StringComparison.OrdinalIgnoreCase));
            if (usado is not null)
                return (false, $"No puedes eliminar el ícono \"{icono.Etiqueta}\" porque está en uso en \"{usado.Descripcion}\" (plantilla \"{plantilla.Nombre}\"). Cámbialo primero en ese menú antes de eliminarlo.");
        }

        var rows = await _sql.ExecuteAsync(
            "DELETE FROM dbo.vt_menu_iconos_empresa WHERE id = @Id AND idEmpresa = @Empresa",
            new { Id = iconoId, Empresa = empresa });
        if (rows <= 0) return (false, "No se encontró el ícono en esta empresa.");
        await _sql.RegistrarBitacoraAsync($"Elimina ícono personalizado de menú #{iconoId} ({empresa})", adminId);
        return (true, "Ícono eliminado de tu empresa.");
    }

    private static string OptimizarIconoMenuEmpresa(byte[] archivo)
    {
        const string error = "Selecciona una imagen PNG, WebP o JPG válida de hasta 512 KB y 2048 px por lado.";
        using var datos = SKData.CreateCopy(archivo);
        using var codec = SKCodec.Create(datos);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp or SKEncodedImageFormat.Jpeg) ||
            codec.Info.Width is < 1 or > 2048 || codec.Info.Height is < 1 or > 2048)
            throw new InvalidDataException(error);

        using var original = new SKBitmap(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        if (codec.GetPixels(original.Info, original.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(error);

        var escala = Math.Min(1d, 64d / Math.Max(original.Width, original.Height));
        var ancho = Math.Max(1, (int)Math.Round(original.Width * escala));
        var alto = Math.Max(1, (int)Math.Round(original.Height * escala));
        using var reducido = new SKBitmap(ancho, alto, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(reducido);
        canvas.Clear(SKColors.Transparent);
        using var pintura = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawBitmap(original, new SKRect(0, 0, ancho, alto), pintura);
        canvas.Flush();

        using var png = reducido.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png?.ToArray() ?? throw new InvalidDataException(error);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    public async Task<(bool Exito, string Mensaje)> EliminarMenuAsync(int menuId, int adminId)
    {
        if (!await EsAdministradorValidoAsync(adminId)) return (false, "No autorizado.");

        var menu = await _sql.QueryFirstOrDefaultAsync<MenuItemModel>(@"
            SELECT id AS Id, RTRIM(ISNULL(url, '')) AS Url,
                   RTRIM(CAST(ISNULL(secNuevoMenu, 0) AS VARCHAR(50))) AS SecNuevoMenu
            FROM vt_menuDinamico WHERE id = @MenuId", new { MenuId = menuId });
        if (menu is null) return (false, "El menú ya no existe.");
        if (!string.IsNullOrWhiteSpace(menu.Url) && !string.Equals(menu.Url, "seccion", StringComparison.OrdinalIgnoreCase))
            return (false, "Solo se pueden eliminar menús padre o títulos de sección creados desde esta sección.");

        var tieneHijos = await _sql.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM vt_menuDinamico WHERE padreNuevoMenu = TRY_CAST(@Seccion AS INT)",
            new { Seccion = menu.SecNuevoMenu });
        if (tieneHijos > 0) return (false, "Primero cambia o elimina los menús que pertenecen a este menú padre.");

        var eliminados = await _sql.ExecuteAsync("DELETE FROM vt_menuDinamico WHERE id = @MenuId", new { MenuId = menuId });
        if (eliminados <= 0) return (false, "No se pudo eliminar el menú.");
        await _sql.RegistrarBitacoraAsync($"Elimina menú padre: {menu.SecNuevoMenu}", adminId);
        return (true, "Menú eliminado correctamente.");
    }

    internal const string AlcanceLocalidadUsuario = """
        (
            (u.idEmpresa = l.idEmpresa AND EXISTS (
                SELECT 1 FROM EMPRESA e WHERE e.idEmpresa = u.idEmpresa AND e.estado = 1)
             OR (u.idEmpresa IS NULL AND l.idEmpresa IS NULL))
            AND (u.user_tipouser_numero IN (1, 4, 12) OR EXISTS (
                SELECT 1 FROM vt_usuarioLocalidades ul
                WHERE ul.ul_idUsuario = u.user_numero AND ul.ul_idLocalidad = l.loc_id
                  AND ISNULL(ul.ul_estado, 'A') = 'A'))
        )
        """;

    private const string AlcanceUsuarioAdministrado = """
        NOT EXISTS (SELECT 1 FROM dbo.vt_tipos_usuarios r
            WHERE r.tipuser_numero = u.user_tipouser_numero AND r.tipuser_es_superadmin = 1)
        AND EXISTS (SELECT 1 FROM dbo.vt_usuarioContexto actor
            WHERE actor.user_numero = @Actor AND actor.user_estado = 'A' AND actor.user_tipouser_numero = 1
              AND (LOWER(RTRIM(u.user_login)) <> 'admin' OR u.user_numero = actor.user_numero)
              AND ((u.idEmpresa = actor.idEmpresa AND EXISTS (
                    SELECT 1 FROM EMPRESA e WHERE e.idEmpresa = actor.idEmpresa AND e.estado = 1))
                   OR (u.idEmpresa IS NULL AND actor.idEmpresa IS NULL)))
        """;

    // Recupera el vínculo de usuarios antiguos solamente cuando todas sus asignaciones
    // vigentes identifican la misma empresa y la cuenta aún no tiene una.
    private Task VincularEmpresaPorAsignacionesAsync(int usuario, int administrador = 0) =>
        _sql.ExecuteAsync("""
            UPDATE u SET idEmpresa = asignaciones.Empresa
            FROM dbo.vt_usuarios u
            CROSS APPLY (
                SELECT MIN(l.idEmpresa) AS Empresa
                FROM dbo.vt_usuarioLocalidades ul
                LEFT JOIN dbo.vt_localidades l ON l.loc_id = ul.ul_idLocalidad
                WHERE ul.ul_idUsuario = u.user_numero AND ISNULL(ul.ul_estado, 'A') = 'A'
                HAVING COUNT(*) = COUNT(l.idEmpresa) AND MIN(l.idEmpresa) = MAX(l.idEmpresa)
            ) asignaciones
            JOIN dbo.EMPRESA e ON e.idEmpresa = asignaciones.Empresa AND e.estado = 1
            WHERE u.idEmpresa IS NULL AND LOWER(RTRIM(u.user_login)) <> 'admin'
              AND (@Usuario = 0 OR u.user_numero = @Usuario)
              AND (@Administrador = 0 OR EXISTS (
                  SELECT 1 FROM dbo.vt_usuarioContexto actor
                  WHERE actor.user_numero = @Administrador AND actor.user_estado = 'A'
                    AND actor.user_tipouser_numero = 1
                    AND actor.idEmpresa = e.idEmpresa
              ));
            """, new { Usuario = usuario, Administrador = administrador });

    private async Task<bool> PuedeAdministrarUsuarioAsync(int actor, int objetivo)
    {
        if (!_session.IsAuthenticated || _session.IdUser != actor) return false;
        if (objetivo == 0 && _session.EsSuperadministrador)
            return await _session.EsSuperadministradorActivoAsync(actor);
        return await _sql.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM vt_usuarios u WHERE u.user_numero=@Objetivo AND " + AlcanceUsuarioAdministrado,
            new { Actor = actor, Objetivo = objetivo == 0 ? actor : objetivo }) > 0;
    }

    public async Task<List<UsuarioAdministracionModel>> ObtenerUsuariosAdministracionAsync()
    {
        if (!_session.IsAuthenticated || _session.TipoUser != 1) return [];
        await VincularEmpresaPorAsignacionesAsync(0, _session.IdUser);
        const string sql = @"SELECT user_numero AS Id, RTRIM(ISNULL(user_nombre, '')) AS Nombre,
                                    RTRIM(ISNULL(user_login, '')) AS Login, RTRIM(ISNULL(user_iniciales, '')) AS Iniciales,
                                    RTRIM(ISNULL(user_email, '')) AS Email, RTRIM(ISNULL(user_celular, '')) AS Celular,
                                    RTRIM(ISNULL(user_convensional, '')) AS Convencional,
                                    RTRIM(ISNULL(user_cedula, '')) AS Cedula,
                                    ISNULL(user_tipouser_numero, 2) AS RolId, ISNULL(user_esp_numero, 1) AS EspecialidadId,
                                    COALESCE((SELECT STRING_AGG(RTRIM(esp.es_descripcion), ', ') FROM vt_usuarioEspecialidades ue INNER JOIN vt_especialidades esp ON esp.es_id = ue.ue_idEspecialidad WHERE ue.ue_idUsuario = u.user_numero AND ISNULL(ue.ue_estado, 'A') = 'A'), RTRIM(ISNULL(e.es_descripcion, ''))) AS Especialidad,
                                    RTRIM(ISNULL(user_tipomedico, 'N')) AS TipoMedico,
                                    LTRIM(RTRIM(ISNULL(CONVERT(nvarchar(max), user_observaciones), ''))) AS Observaciones,
                                    RTRIM(ISNULL(user_estado, 'A')) AS Estado
                             FROM vt_usuarios u
                             LEFT JOIN vt_especialidades e ON e.es_id=u.user_esp_numero
                             WHERE " + AlcanceUsuarioAdministrado + @"
                             ORDER BY user_nombre";
        try { return (await _sql.QueryAsync<UsuarioAdministracionModel>(sql, new { Actor = _session.IdUser })).ToList(); }
        catch { return []; }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerEspecialidadesUsuarioAsync()
    {
        if (!_session.IsAuthenticated) return [];
        try
        {
            var filtroEspecialidad = AlcanceEmpresaClinica.FiltroCatalogo("e", "empresa.idEmpresa",
                AdministracionClinicaService.FiltroPredeterminado("especialidades", "e.es_id"));
            string sql = $"""
                SELECT e.es_id AS Id, RTRIM(e.es_descripcion) AS Descripcion
                FROM vt_especialidades e
                CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                WHERE ISNULL(e.es_estado, 'A') = 'A' AND UPPER(RTRIM(e.es_descripcion)) <> 'NINGUNA'
                  AND {filtroEspecialidad}
                ORDER BY e.es_descripcion;
                """;
            return (await _sql.QueryAsync<CatalogoItemGenericoDto>(sql,
                new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch { return []; }
    }

    public async Task<(string? Correo, string? Rol)> ObtenerDatosMiPerfilAsync()
    {
        if (!_session.IsAuthenticated) return default;

        const string sql = """
            SELECT NULLIF(RTRIM(u.user_email), ''), NULLIF(RTRIM(r.tipuser_descripcion), '')
            FROM dbo.vt_usuarios u
            LEFT JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
                AND (r.idEmpresa IS NULL OR r.idEmpresa = u.idEmpresa)
            WHERE u.user_numero = @Actor AND u.user_estado = 'A'
            """;
        var datos = (await _sql.QueryAsync<(string? Correo, string? Rol)>(sql, new { Actor = _session.IdUser })).FirstOrDefault();
        return (datos.Correo, datos.Rol is null ? null : RotulosPersonal.Normalizar(datos.Rol));
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesUsuarioAsync(bool soloEmpresa = false, int usuarioAdministradoId = 0)
    {
        if (!_session.IsAuthenticated) return [];
        if (usuarioAdministradoId != 0 && !await PuedeAdministrarUsuarioAsync(_session.IdUser, usuarioAdministradoId)) return [];
        const string sql = """
            SELECT l.loc_id AS Id, RTRIM(l.loc_descripcion) AS Descripcion, COALESCE(NULLIF(RTRIM(e.nombre), ''), NULLIF(RTRIM(l.loc_nom_empresa), '')) AS NombreEmpresa
            FROM vt_localidades l JOIN dbo.vt_usuarioContexto u ON u.user_numero = @Actor
            LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa
            JOIN dbo.vt_usuarioContexto titular ON titular.user_numero = @Titular
            WHERE (@SoloEmpresa = 0 OR l.idEmpresa = titular.idEmpresa OR (l.idEmpresa IS NULL AND titular.idEmpresa IS NULL))
                AND (l.idEmpresa IS NULL OR e.estado = 1)
                AND u.user_estado = 'A' AND ISNULL(l.loc_estado, 'A') = 'A' AND
            """ + " " + AlcanceLocalidadUsuario + " ORDER BY l.loc_descripcion";
        try { return (await _sql.QueryAsync<CatalogoItemGenericoDto>(sql, new { Actor = _session.IdUser, SoloEmpresa = soloEmpresa || usuarioAdministradoId != 0, Titular = usuarioAdministradoId == 0 ? _session.IdUser : usuarioAdministradoId })).ToList(); }
        catch { return []; }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesPorUsuarioAsync(string username, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username)) return [];
        const string sql = @"
            WITH UsuariosCoincidentes AS (
                SELECT cuenta.user_numero, cuenta.user_estado, cuenta.user_tipouser_numero,
                       COALESCE(cuenta.idEmpresa, asignaciones.Empresa) AS idEmpresa
                FROM dbo.vt_usuarios cuenta
                OUTER APPLY (
                    SELECT MIN(sede.idEmpresa) AS Empresa
                    FROM dbo.vt_usuarioLocalidades ul
                    LEFT JOIN dbo.vt_localidades sede ON sede.loc_id = ul.ul_idLocalidad
                    WHERE cuenta.idEmpresa IS NULL AND LOWER(RTRIM(cuenta.user_login)) <> 'admin'
                      AND ul.ul_idUsuario = cuenta.user_numero AND ISNULL(ul.ul_estado, 'A') = 'A'
                    HAVING COUNT(*) = COUNT(sede.idEmpresa) AND MIN(sede.idEmpresa) = MAX(sede.idEmpresa)
                ) asignaciones
                WHERE cuenta.user_estado = 'A'
                  AND (cuenta.user_login = @Username OR cuenta.user_email = @Username)
            )
            SELECT DISTINCT
                l.loc_id AS Id,
                RTRIM(l.loc_descripcion) AS Descripcion
            FROM UsuariosCoincidentes u
            CROSS JOIN dbo.vt_localidades l
            WHERE u.user_estado = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND NOT EXISTS (SELECT 1 FROM dbo.vt_tipos_usuarios r
                  WHERE r.tipuser_numero = u.user_tipouser_numero AND r.tipuser_es_superadmin = 1)
              AND " + AlcanceLocalidadUsuario + @"
            UNION
            SELECT 0 AS Id, '' AS Descripcion
            FROM dbo.vt_usuarios u
            INNER JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
            WHERE u.user_estado = 'A'
              AND (u.user_login = @Username OR u.user_email = @Username)
              AND r.tipuser_es_superadmin = 1 AND ISNULL(r.tipuser_estado, 'A') = 'A'
            ORDER BY Descripcion";

        // Vista previa de solo lectura: no ejecuta migraciones ni modifica el contexto de sesión.
        // LoginAsync vuelve a validar las credenciales y la autorización de sucursal.
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TimeSpan.FromSeconds(8));
        await using var connection = new SqlConnection(_sql.GetConnectionString());
        await connection.OpenAsync(limite.Token);
        var tieneLoginSolo = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN COL_LENGTH(N'dbo.vt_usuarios', N'user_login_solo') IS NOT NULL THEN 1 ELSE 0 END",
            commandTimeout: 5, cancellationToken: limite.Token)) == 1;
        var consultaSucursales = tieneLoginSolo ? sql
            .Replace("cuenta.user_email = @Username", "(cuenta.user_email = @Username AND ISNULL(cuenta.user_login_solo,0)=0)")
            .Replace("u.user_email = @Username", "(u.user_email = @Username AND ISNULL(u.user_login_solo,0)=0)") : sql;
        var res = await connection.QueryAsync<CatalogoItemGenericoDto>(
            new CommandDefinition(consultaSucursales, new { Username = username.Trim() }, commandTimeout: 5, cancellationToken: limite.Token));
        return res.ToList();
    }

    public async Task<List<int>> ObtenerLocalidadesAsignadasAsync(int idUser)
    {
        if (!await PuedeAdministrarUsuarioAsync(_session.IdUser, idUser)) return [];
        const string sql = """
            SELECT ul.ul_idLocalidad FROM vt_usuarioLocalidades ul
            JOIN vt_usuarios u ON u.user_numero = ul.ul_idUsuario
            JOIN vt_localidades l ON l.loc_id = ul.ul_idLocalidad
            WHERE u.user_numero = @IdUser AND ISNULL(ul.ul_estado, 'A') = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND (l.idEmpresa = u.idEmpresa OR (l.idEmpresa IS NULL AND u.idEmpresa IS NULL))
            """;
        return (await _sql.QueryAsync<int>(sql, new { IdUser = idUser })).ToList();
    }

    private async Task AsegurarTablaUsuarioEspecialidadesAsync()
    {
        const string sql = @"
            IF OBJECT_ID('dbo.vt_usuarioEspecialidades', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_usuarioEspecialidades (
                    ue_id INT IDENTITY(1,1) PRIMARY KEY,
                    ue_idUsuario INT NOT NULL,
                    ue_idEspecialidad INT NOT NULL,
                    ue_estado CHAR(1) NOT NULL DEFAULT 'A',
                    CONSTRAINT UQ_vt_usuarioEspecialidades UNIQUE (ue_idUsuario, ue_idEspecialidad)
                );
                INSERT INTO dbo.vt_usuarioEspecialidades (ue_idUsuario, ue_idEspecialidad, ue_estado)
                SELECT user_numero, user_esp_numero, 'A'
                FROM dbo.vt_usuarios
                WHERE user_tipouser_numero = 2 AND ISNULL(user_esp_numero, 0) > 0;
            END";
        try { await _sql.ExecuteAsync(sql); }
        catch { }
    }

    public async Task<List<int>> ObtenerEspecialidadesAsignadasAsync(int idUser)
    {
        if (!await PuedeAdministrarUsuarioAsync(_session.IdUser, idUser)) return [];
        await AsegurarTablaUsuarioEspecialidadesAsync();
        const string sql = "SELECT ue_idEspecialidad FROM vt_usuarioEspecialidades WHERE ue_idUsuario=@IdUser AND ISNULL(ue_estado,'A')='A'";
        try
        {
            var list = (await _sql.QueryAsync<int>(sql, new { IdUser = idUser })).ToList();
            if (list.Count == 0)
            {
                var espPrimaria = await _sql.ExecuteScalarAsync<int>(
                    "SELECT ISNULL(user_esp_numero, 0) FROM vt_usuarios WHERE user_numero=@IdUser", new { IdUser = idUser });
                if (espPrimaria > 0 && espPrimaria != 1) list.Add(espPrimaria);
            }
            return list;
        }
        catch { return []; }
    }

    public async Task<(bool Exito, string Mensaje)> GuardarUsuarioAdministracionAsync(UsuarioAdministracionModel usuario, string? claveTemporal, int adminId) => await SafeGuardarUsuarioAdministracionAsync(usuario, claveTemporal, adminId);

    public async Task<(bool Exito, string Mensaje)> CrearAdministradorEmpresaAsync(int empresaId, string nombre, string login, string correo, string claveTemporal)
    {
        if (empresaId <= 0 || !await _session.PuedeAdministrarEmpresasAsync())
            return (false, "No autorizado.");

        return await SafeGuardarUsuarioAdministracionAsync(new UsuarioAdministracionModel
        {
            Nombre = nombre,
            Login = login,
            Email = correo,
            RolId = 1
        }, claveTemporal, _session.IdUser, empresaId);
    }

    private async Task<(bool Exito, string Mensaje)> SafeGuardarUsuarioAdministracionAsync(UsuarioAdministracionModel usuario, string? claveTemporal, int adminId, int? empresaAdministrada = null)
    {
        try { return await DoGuardarUsuarioAdministracionAsync(usuario, claveTemporal, adminId, empresaAdministrada); }
        catch (Exception ex) { return (false, $"Error al guardar el usuario: {ex.Message}"); }
    }
    private async Task<(bool Exito, string Mensaje)> DoGuardarUsuarioAdministracionAsync(UsuarioAdministracionModel usuario, string? claveTemporal, int adminId, int? empresaAdministrada)
    {
        if (!await PuedeAdministrarUsuarioAsync(adminId, usuario.Id)) return (false, "No autorizado.");
        if (empresaAdministrada is null && usuario.Id == 0 && usuario.RolId == 1)
            return (false, "Para crear un administrador, abre Empresas y elige Crear administrador.");
        if (empresaAdministrada.HasValue && string.Equals(usuario.Login?.Trim(), "admin", StringComparison.OrdinalIgnoreCase))
            return (false, "El nombre admin está reservado para la plataforma.");
        if (!_session.EsAdministradorPlataforma && usuario.RolId == 1 && usuario.Id != adminId)
            return (false, "Solo el administrador de plataforma puede asignar este rol.");
        if (!_session.EsAdministradorPlataforma && string.Equals(usuario.Login?.Trim(), "admin", StringComparison.OrdinalIgnoreCase))
            return (false, "El nombre admin está reservado para la administración de la plataforma.");
        if (string.IsNullOrWhiteSpace(usuario.Nombre) || string.IsNullOrWhiteSpace(usuario.Login) || usuario.RolId <= 0) return (false, "Nombre, usuario y rol son obligatorios.");
        if (usuario.RolId == 2 && usuario.TipoMedico.Trim() is not ("P" or "L" or "E"))
            return (false, "Seleccione si el médico es interno o externo.");
        if (usuario.RolId == 2 && usuario.TipoMedico.Trim() == "E" && string.IsNullOrWhiteSpace(usuario.Cedula))
            return (false, "La identificación del médico externo es obligatoria.");
        if (usuario.Login.Equals("admin", StringComparison.OrdinalIgnoreCase) && usuario.RolId != 1) return (false, "El rol del usuario admin principal está protegido y no se puede cambiar.");
        if (usuario.Id > 0)
        {
            var valRol = await ValidarCambioRolUsuarioAsync(usuario.Id, usuario.RolId, usuario.RolId == 2 ? usuario.EspecialidadesIds : null);
            if (!valRol.Puede) return (false, valRol.Motivo);
        }
        var localidadesPermitidas = (await ObtenerLocalidadesUsuarioAsync(soloEmpresa: true, usuarioAdministradoId: usuario.Id)).Select(l => l.Id).ToHashSet();
        if (usuario.LocalidadesIds.Any(id => !localidadesPermitidas.Contains(id)))
            return (false, "Selecciona únicamente sucursales autorizadas.");
        var empresas = usuario.LocalidadesIds.Count == 0
            ? new List<int?>()
            : (await _sql.QueryAsync<int?>(
                "SELECT DISTINCT idEmpresa FROM vt_localidades WHERE loc_id IN @Ids",
                new { Ids = usuario.LocalidadesIds.Distinct().ToArray() })).ToList();
        if (empresas.Count > 1) return (false, "Las sucursales deben pertenecer a la misma empresa.");
        var empresaUsuario = await _sql.ExecuteScalarAsync<int?>(
            "SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero=@Id", new { Id = usuario.Id > 0 ? usuario.Id : adminId });
        if (usuario.Id > 0 && empresas.Count > 0 && empresaUsuario != empresas[0])
            return (false, "Las sucursales deben pertenecer a la empresa del usuario.");
        if (usuario.Id == 0 && _session.EsAdministradorPlataforma && empresas.Count == 1)
            empresaUsuario = empresas[0];
        if (empresaAdministrada.HasValue)
            empresaUsuario = empresaAdministrada;
        if (usuario.Id == 0 && !empresaAdministrada.HasValue &&
            !await RolDisponibleParaUsuarioAsync(usuario.RolId, adminId))
            return (false, "El rol no está disponible para esta empresa.");
        if (!empresaAdministrada.HasValue && usuario.RolId is not (1 or 4 or 12) && usuario.LocalidadesIds.Count == 0)
            return (false, "Asigna al menos una sucursal para que el usuario pueda iniciar sesión.");
        var duplicado = await _sql.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM vt_usuarios WHERE user_login = @Login AND user_numero <> @Id", new { Login = usuario.Login.Trim(), usuario.Id });
        if (duplicado > 0) return (false, "El nombre de usuario ya está registrado.");
        if (usuario.Id == _session.IdUser && usuario.RolId != 1) return (false, "No puedes quitarte tu propio rol de administrador.");
        if (usuario.Id > 0 && usuario.RolId != 1 && !await PuedeReducirAdministradoresAsync(usuario.Id)) return (false, "No se puede cambiar el rol del último administrador activo.");

        if (usuario.Id == 0 && (string.IsNullOrWhiteSpace(claveTemporal) || claveTemporal.Length < 8)) return (false, "La contraseña temporal debe tener al menos 8 caracteres.");
        int rolAnterior = usuario.Id > 0 ? await _sql.ExecuteScalarAsync<int>("SELECT ISNULL(user_tipouser_numero, 0) FROM vt_usuarios WHERE user_numero=@Id", new { usuario.Id }) : 0;
        var sql = usuario.Id > 0
            ? @"UPDATE vt_usuarios SET user_nombre=@Nombre, user_login=@Login, user_iniciales=@Iniciales,
                    user_email=@Email, user_celular=@Celular, user_convensional=@Convencional, user_cedula=@Cedula,
                    user_tipouser_numero=@RolId, user_esp_numero=@EspecialidadId, user_tipomedico=@TipoMedico,
                    user_observaciones=@Observaciones WHERE user_numero=@Id"
            : @"INSERT INTO vt_usuarios (user_nombre,user_login,user_clave,user_iniciales,user_email,user_celular,user_convensional,user_cedula,user_tipouser_numero,user_esp_numero,user_tipomedico,user_observaciones,user_estado,user_fechacambio,idEmpresa)
                VALUES (@Nombre,@Login,@Clave,@Iniciales,@Email,@Celular,@Convencional,@Cedula,@RolId,@EspecialidadId,@TipoMedico,@Observaciones,'A',GETDATE(),@EmpresaUsuario)";
        int espPrimaria = (usuario.RolId == 2 && usuario.EspecialidadesIds.Count > 0)
            ? usuario.EspecialidadesIds.First()
            : (usuario.RolId == 2 ? usuario.EspecialidadId : 0);
        var args = new { usuario.Id, EmpresaUsuario = empresaUsuario, Nombre=usuario.Nombre.Trim(), Login=usuario.Login.Trim(), Iniciales=usuario.Iniciales.Trim(), Email=usuario.Email.Trim(), Celular=usuario.Celular.Trim(), Convencional=usuario.Convencional.Trim(), Cedula=usuario.Cedula.Trim(), usuario.RolId, EspecialidadId = espPrimaria, TipoMedico = usuario.RolId == 2 ? usuario.TipoMedico.Trim() : "N", Observaciones=usuario.Observaciones.Trim(), Clave=_sql.HashPasswordSha1(claveTemporal ?? string.Empty) };
        await AsegurarTablaRolesAccesosAsync();
        await AsegurarTablaUsuarioEspecialidadesAsync();
        var localidades = usuario.LocalidadesIds.Where(id => id > 0).Distinct().ToArray();
        var especialidades = usuario.RolId == 2
            ? (usuario.EspecialidadesIds.Count > 0 ? usuario.EspecialidadesIds : [espPrimaria])
                .Where(id => id > 0).Distinct().ToArray()
            : [];
        var cambios = new Dapper.DynamicParameters(args);
        cambios.Add("Localidades", localidades);
        cambios.Add("Especialidades", especialidades);
        cambios.Add("ActualizaRol", usuario.Id == 0 || rolAnterior != usuario.RolId);
        var asignaciones = """
            IF @ActualizaRol = 1
                DELETE FROM vt_accesos WHERE ac_idusuario=@UsuarioGuardado;

            DELETE FROM vt_usuarioLocalidades WHERE ul_idUsuario=@UsuarioGuardado;
            INSERT INTO vt_usuarioLocalidades (ul_idUsuario,ul_idLocalidad,ul_estado)
            SELECT @UsuarioGuardado,l.loc_id,'A' FROM vt_localidades l
            WHERE l.loc_id IN @Localidades
              AND (l.idEmpresa=@EmpresaUsuario OR (l.idEmpresa IS NULL AND @EmpresaUsuario IS NULL));

            DELETE FROM vt_usuarioEspecialidades WHERE ue_idUsuario=@UsuarioGuardado;
            INSERT INTO vt_usuarioEspecialidades (ue_idUsuario,ue_idEspecialidad,ue_estado)
            SELECT @UsuarioGuardado,e.es_id,'A' FROM vt_especialidades e WHERE e.es_id IN @Especialidades;
            """;
        var escritura = usuario.Id > 0
            ? sql + "; IF @@ROWCOUNT=0 THROW 51012, 'No se pudo guardar el usuario.', 1; SET @UsuarioGuardado=@Id;"
            : sql + "; SET @UsuarioGuardado=CONVERT(int,SCOPE_IDENTITY());";
        if (usuario.RolId == 2)
        {
            escritura = """
                IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                    EXEC sys.sp_executesql N'
                        DECLARE @Limite int;
                        SELECT @Limite = CASE [Plan] WHEN ''gratuito'' THEN 1 WHEN ''consultorio'' THEN 1
                            WHEN ''clinica'' THEN 3 WHEN ''hospital'' THEN 7 END + Extras
                        FROM dbo.VT_SUSCRIPCION_COMPRA WITH(UPDLOCK,HOLDLOCK) WHERE IdEmpresa=@Empresa;
                        IF @Limite IS NOT NULL AND (SELECT COUNT(*) FROM dbo.vt_usuarios
                           WHERE idEmpresa=@Empresa AND user_tipouser_numero=2 AND user_estado=''A'' AND user_numero<>@Usuario) >= @Limite
                           THROW 51000, ''Has alcanzado el límite de veterinarios de tu suscripción.'', 1;',
                        N'@Empresa int,@Usuario int', @Empresa=@EmpresaUsuario,@Usuario=@Id;
                """ + "\n" + escritura;
        }
        if (empresaAdministrada.HasValue)
        {
            escritura = """
                IF NOT EXISTS (SELECT 1 FROM dbo.EMPRESA WITH (UPDLOCK,HOLDLOCK) WHERE idEmpresa=@EmpresaUsuario AND estado=1)
                    THROW 51013, 'La empresa debe estar activa para crear su administrador.', 1;
                """ + "\n" + escritura;
            escritura += "\nDECLARE @EmpresaMatriz int=@EmpresaUsuario;\n" + Simetric.Services.EContax.MatrizEmpresa.PrepararContabilidadSql
                + "\n" + """
                UPDATE dbo.vt_usuarios SET idUsuarioFacturacion=@TitularContable
                WHERE user_numero=@UsuarioGuardado AND idEmpresa=@EmpresaUsuario;
                """;
            asignaciones += "\n" + """
                INSERT INTO dbo.vt_usuarioLocalidades (ul_idUsuario,ul_idLocalidad,ul_estado)
                VALUES (@UsuarioGuardado,@LocalidadMatriz,'A');
                """;
        }
        await _sql.ExecuteAsync(
            "SET XACT_ABORT ON; BEGIN TRY BEGIN TRAN; DECLARE @UsuarioGuardado int;" + escritura + "\n"
            + asignaciones + "\nCOMMIT; END TRY BEGIN CATCH IF @@TRANCOUNT>0 ROLLBACK; THROW; END CATCH;",
            cambios);
        await _sql.RegistrarBitacoraAsync($"{(usuario.Id > 0 ? "Actualiza" : "Crea")} usuario: {usuario.Login.Trim()}", adminId);
        return (true, "Usuario guardado correctamente.");
    }

    public async Task<(bool Exito, string Mensaje)> CambiarEstadoUsuarioAsync(int idUser, bool activo, int adminId) => await SafeCambiarEstadoUsuarioAsync(idUser, activo, adminId);
    private async Task<(bool Exito, string Mensaje)> SafeCambiarEstadoUsuarioAsync(int idUser, bool activo, int adminId)
    {
        try { return await DoCambiarEstadoUsuarioAsync(idUser, activo, adminId); }
        catch (Exception ex) { return (false, $"Error al cambiar estado: {ex.Message}"); }
    }
    private async Task<(bool Exito, string Mensaje)> DoCambiarEstadoUsuarioAsync(int idUser, bool activo, int adminId)
    {
        if (!await PuedeAdministrarUsuarioAsync(adminId, idUser)) return (false, "No autorizado.");
        if (idUser == _session.IdUser && !activo) return (false, "No puedes desactivar tu propia cuenta.");
        if (!activo)
        {
            var userLogin = await _sql.ExecuteScalarAsync<string>("SELECT RTRIM(user_login) FROM vt_usuarios WHERE user_numero=@IdUser", new { IdUser = idUser });
            if (userLogin != null && userLogin.Equals("admin", StringComparison.OrdinalIgnoreCase))
                return (false, "El usuario admin principal no puede ser desactivado.");
        }
        if (!activo && !await PuedeReducirAdministradoresAsync(idUser)) return (false, "No se puede desactivar al último administrador activo.");
        var result = await _sql.ExecuteAsync("UPDATE vt_usuarios SET user_estado=@Estado WHERE user_numero=@IdUser", new { Estado=activo?"A":"I", IdUser=idUser });
        if (result < 0) return (false, "No se pudo actualizar el estado.");
        if (!activo) _session.RevokeUser(idUser);
        await _sql.RegistrarBitacoraAsync($"{(activo ? "Activa" : "Desactiva")} usuario {idUser}", adminId);
        return (true, activo ? "Usuario activado." : "Usuario desactivado.");
    }

    public async Task<(bool Exito, string Mensaje)> RestablecerClaveUsuarioAsync(int idUser, string nuevaClave, int adminId) => await SafeRestablecerClaveUsuarioAsync(idUser, nuevaClave, adminId);
    private async Task<(bool Exito, string Mensaje)> SafeRestablecerClaveUsuarioAsync(int idUser, string nuevaClave, int adminId)
    {
        try { return await DoRestablecerClaveUsuarioAsync(idUser, nuevaClave, adminId); }
        catch (Exception ex) { return (false, $"Error al restablecer contraseña: {ex.Message}"); }
    }
    private async Task<(bool Exito, string Mensaje)> DoRestablecerClaveUsuarioAsync(int idUser, string nuevaClave, int adminId)
    {
        if (idUser <= 0 || !await PuedeAdministrarUsuarioAsync(adminId, idUser)) return (false, "No autorizado.");
        if (string.IsNullOrWhiteSpace(nuevaClave) || nuevaClave.Length < 8) return (false, "La contraseña debe tener al menos 8 caracteres.");
        var result = await _sql.ExecuteAsync("UPDATE u SET user_clave=CASE WHEN NULLIF(RTRIM(u.user_clave_segura),'') IS NULL THEN @Clave ELSE '' END,user_clave_segura=CASE WHEN NULLIF(RTRIM(u.user_clave_segura),'') IS NULL THEN u.user_clave_segura ELSE @ClaveSegura END,user_fechacambio=GETDATE() FROM vt_usuarios u WHERE u.user_numero=@IdUser AND " + AlcanceUsuarioAdministrado, new { Clave = _sql.HashPasswordSha1(nuevaClave), ClaveSegura = SuperadministracionService.CrearHashClave(nuevaClave), IdUser = idUser, Actor = adminId });
        if (result <= 0) return (false, "No se pudo actualizar la contraseña.");
        _session.RevokeUser(idUser);
        await _sql.RegistrarBitacoraAsync($"Restablece contraseña del usuario {idUser}", adminId);
        return (true, "Contraseña actualizada correctamente.");
    }

    private async Task<bool> EsAdministradorValidoAsync(int adminId) =>
        _session.EsAdministradorPlataforma && _session.IdUser == adminId && await ObtenerRolActivoAsync(adminId) == 1;

    private async Task<int> ObtenerRolActivoAsync(int usuario) =>
        _session.EsSuperadministrador && usuario == _session.IdUser
            ? (await _session.EsSuperadministradorActivoAsync(usuario) ? 1 : 0)
            : await _sql.ExecuteScalarAsync<int>(
            "SELECT ISNULL(user_tipouser_numero, 0) FROM vt_usuarios WHERE user_numero = @Usuario AND user_estado = 'A'",
            new { Usuario = usuario });
    private async Task<bool> PuedeReducirAdministradoresAsync(int idUser)
    {
        var objetivoEsAdmin = await _sql.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM vt_usuarios WHERE user_numero=@IdUser AND user_tipouser_numero=1 AND user_estado='A'", new { IdUser=idUser });
        if (objetivoEsAdmin == 0) return true;
        var total = await _sql.ExecuteScalarAsync<int>(@"SELECT COUNT(1) FROM vt_usuarios u
             JOIN vt_usuarios objetivo ON objetivo.user_numero=@IdUser
             WHERE u.user_tipouser_numero=1 AND u.user_estado='A'
               AND (u.idEmpresa=objetivo.idEmpresa OR (u.idEmpresa IS NULL AND objetivo.idEmpresa IS NULL))",
            new { IdUser = idUser });
        return total > 1;
    }
}
