namespace HosvetKardex.Web.Services;

// Estado efímero por circuito para alimentar MainLayout y NavMenu cuando
// se muestra la demostración sin tocar sesión, permisos ni servicios reales.
public sealed class DemoLayoutState
{
    public bool Activo { get; private set; }
    public string Veterinaria { get; private set; } = "Veterinaria Demo";
    public IReadOnlyList<string> Sucursales { get; private set; } = [];
    public string Sucursal { get; private set; } = "";
    public string UsuarioNombre { get; private set; } = "Administrador Demo";
    public string UsuarioRol { get; private set; } = "Administrador";
    public string Iniciales { get; private set; } = "AD";
    public bool EnUsuarioPrueba { get; private set; }
    public DateTimeOffset? VenceUtc { get; private set; }
    public int RecordatoriosPendientes { get; private set; }
    public bool PuedeRecordatorios { get; private set; }
    public bool PuedeAgenda { get; private set; }
    public bool PuedePerfil { get; private set; }
    public IReadOnlyList<(string Nombre, string Ruta)> DestinosBusqueda { get; private set; } = [];
    public Func<string, bool>? PermiteRuta { get; private set; }
    public Func<string, Task>? OnCambiarSucursal { get; private set; }
    public Action? OnVolverAdmin { get; private set; }
    public Action? OnSolicitarReinicio { get; private set; }
    public Func<Task>? OnSalir { get; private set; }

    public event Action? OnStateChanged;

    public void Actualizar(
        string veterinaria,
        IReadOnlyList<string> sucursales,
        string sucursal,
        string usuarioNombre,
        string usuarioRol,
        string iniciales,
        bool enUsuarioPrueba,
        DateTimeOffset? venceUtc,
        int recordatoriosPendientes,
        bool puedeRecordatorios,
        bool puedeAgenda,
        bool puedePerfil,
        IReadOnlyList<(string Nombre, string Ruta)> destinosBusqueda,
        Func<string, bool> permiteRuta,
        Func<string, Task> onCambiarSucursal,
        Action onVolverAdmin,
        Action onSolicitarReinicio,
        Func<Task> onSalir)
    {
        Activo = true;
        Veterinaria = veterinaria;
        Sucursales = sucursales;
        Sucursal = sucursal;
        UsuarioNombre = usuarioNombre;
        UsuarioRol = usuarioRol;
        Iniciales = iniciales;
        EnUsuarioPrueba = enUsuarioPrueba;
        VenceUtc = venceUtc;
        RecordatoriosPendientes = recordatoriosPendientes;
        PuedeRecordatorios = puedeRecordatorios;
        PuedeAgenda = puedeAgenda;
        PuedePerfil = puedePerfil;
        DestinosBusqueda = destinosBusqueda;
        PermiteRuta = permiteRuta;
        OnCambiarSucursal = onCambiarSucursal;
        OnVolverAdmin = onVolverAdmin;
        OnSolicitarReinicio = onSolicitarReinicio;
        OnSalir = onSalir;
        OnStateChanged?.Invoke();
    }

    public void Reset()
    {
        Activo = false;
        Veterinaria = "Veterinaria Demo";
        Sucursales = [];
        Sucursal = "";
        UsuarioNombre = "Administrador Demo";
        UsuarioRol = "Administrador";
        Iniciales = "AD";
        EnUsuarioPrueba = false;
        VenceUtc = null;
        RecordatoriosPendientes = 0;
        PuedeRecordatorios = false;
        PuedeAgenda = false;
        PuedePerfil = false;
        DestinosBusqueda = [];
        PermiteRuta = null;
        OnCambiarSucursal = null;
        OnVolverAdmin = null;
        OnSolicitarReinicio = null;
        OnSalir = null;
        OnStateChanged?.Invoke();
    }
}
