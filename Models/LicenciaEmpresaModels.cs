using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Models;

public sealed class LicenciaEmpresaConfigDto
{
    public int IdEmpresa { get; set; }
    public string ModoLicencia { get; set; } = "SUSCRIPCION"; // SUSCRIPCION | MANUAL | HEREDADO
    public string? PlanManual { get; set; } // gratuito | consultorio | clinica | hospital | completo
    public DateTime? VigenciaManualHasta { get; set; }
    public bool Suspendida { get; set; }
    public string? MotivoSuspension { get; set; }

    // 3 estados: null = Heredar del plan/suscripción, 0 = Bloquear manualmente, 1 = Permitir manualmente
    public byte? OverrideEBravus { get; set; }
    public byte? OverridePetshop { get; set; }
    public byte? OverridePeluqueria { get; set; }
    public byte? OverrideConsultorio { get; set; }
    public byte? OverrideClinica { get; set; }
    public byte? OverrideHospital { get; set; }
    public byte? OverrideAsistenteIa { get; set; }

    public int? CuotaIaMensualManual { get; set; }
    public string? NotasInternas { get; set; }
    public string? ActualizadoPor { get; set; }
    public DateTime FechaActualizacion { get; set; }

    public bool TieneOverridesManuales =>
        OverrideEBravus.HasValue || OverridePetshop.HasValue || OverridePeluqueria.HasValue ||
        OverrideConsultorio.HasValue || OverrideClinica.HasValue || OverrideHospital.HasValue ||
        OverrideAsistenteIa.HasValue || CuotaIaMensualManual.HasValue;

    public LicenciaEmpresaConfigDto Clonar() => new()
    {
        IdEmpresa = IdEmpresa,
        ModoLicencia = ModoLicencia,
        PlanManual = PlanManual,
        VigenciaManualHasta = VigenciaManualHasta,
        Suspendida = Suspendida,
        MotivoSuspension = MotivoSuspension,
        OverrideEBravus = OverrideEBravus,
        OverridePetshop = OverridePetshop,
        OverridePeluqueria = OverridePeluqueria,
        OverrideConsultorio = OverrideConsultorio,
        OverrideClinica = OverrideClinica,
        OverrideHospital = OverrideHospital,
        OverrideAsistenteIa = OverrideAsistenteIa,
        CuotaIaMensualManual = CuotaIaMensualManual,
        NotasInternas = NotasInternas,
        ActualizadoPor = ActualizadoPor,
        FechaActualizacion = FechaActualizacion
    };
}

public sealed class LicenciaEfectivaEmpresa
{
    public int IdEmpresa { get; set; }
    public string ModoLicencia { get; set; } = "HEREDADO"; // HEREDADO | SUSCRIPCION | MANUAL
    public string PlanEfectivo { get; set; } = "heredado"; // heredado | gratuito | consultorio | clinica | hospital | completo
    public string NombrePlanEfectivo { get; set; } = "Acceso heredado";
    public DateTime? VigenciaHasta { get; set; }
    public bool EstaVencida { get; set; }
    public bool EstaSuspendida { get; set; }
    public string? MotivoBloqueo { get; set; }
    public bool EsHeredadoSinRestriccion { get; set; }

    public bool PermiteConsultorio { get; set; } = true;
    public bool PermiteClinica { get; set; } = true;
    public bool PermiteHospital { get; set; } = true;
    public bool PermiteEBravus { get; set; } = true;
    public bool PermitePetshop { get; set; } = true;
    public bool PermitePeluqueria { get; set; } = true;
    public bool PermiteAsistenteIa { get; set; } = true;

    public int? CuotaIaMensualManual { get; set; }
    public CompraSuscripcion? SuscripcionComercial { get; set; }
    public LicenciaEmpresaConfigDto? ConfigManual { get; set; }

    public static LicenciaEfectivaEmpresa Heredado(int idEmpresa) => new()
    {
        IdEmpresa = idEmpresa,
        ModoLicencia = "HEREDADO",
        PlanEfectivo = "heredado",
        NombrePlanEfectivo = "Acceso heredado",
        EsHeredadoSinRestriccion = true,
        PermiteConsultorio = true,
        PermiteClinica = true,
        PermiteHospital = true,
        PermiteEBravus = true,
        PermitePetshop = true,
        PermitePeluqueria = true,
        PermiteAsistenteIa = true
    };

    public static LicenciaEfectivaEmpresa DesdeCompra(CompraSuscripcion compra)
    {
        var activa = string.Equals(compra.Estado, "Activa", StringComparison.OrdinalIgnoreCase);
        var vencida = !activa || (compra.VigenciaHasta.HasValue && compra.VigenciaHasta.Value <= DateTime.UtcNow);
        var plan = CatalogoSuscripciones.Planes.FirstOrDefault(p =>
            string.Equals(p.Codigo, compra.Plan, StringComparison.OrdinalIgnoreCase));
        var nivel = plan?.Nivel ?? 0;

        return new LicenciaEfectivaEmpresa
        {
            IdEmpresa = compra.IdEmpresa ?? 0,
            ModoLicencia = "SUSCRIPCION",
            PlanEfectivo = plan?.Codigo ?? compra.Plan,
            NombrePlanEfectivo = plan?.Nombre ?? compra.Plan,
            VigenciaHasta = compra.VigenciaHasta,
            EstaVencida = vencida,
            EstaSuspendida = false,
            EsHeredadoSinRestriccion = false,
            PermiteConsultorio = !vencida && nivel >= 1,
            PermiteClinica = !vencida && nivel >= 2,
            PermiteHospital = !vencida && nivel >= 3,
            PermiteEBravus = !vencida && (nivel >= 3 || compra.Contax),
            PermitePetshop = !vencida && (nivel >= 3 || compra.Petshop),
            PermitePeluqueria = !vencida && (nivel >= 3 || compra.Peluqueria),
            PermiteAsistenteIa = !vencida,
            SuscripcionComercial = compra
        };
    }
}

public sealed class LicenciaEmpresaResumenDto
{
    public int IdEmpresa { get; set; }
    public string ModoLicencia { get; set; } = "HEREDADO";
    public string PlanEfectivo { get; set; } = "heredado";
    public string NombrePlan { get; set; } = "Acceso heredado";
    public string EstadoVisual { get; set; } = "Heredado";
    public DateTime? VigenciaHasta { get; set; }
    public bool EstaVencida { get; set; }
    public bool EstaSuspendida { get; set; }
    public bool TieneOverridesManuales { get; set; }
    public bool PermiteEBravus { get; set; } = true;
    public bool PermitePetshop { get; set; } = true;
    public bool PermitePeluqueria { get; set; } = true;
    public bool PermiteAsistenteIa { get; set; } = true;
}

public sealed class LicenciaGuardarRequest
{
    public int IdEmpresa { get; set; }
    public string ModoLicencia { get; set; } = "SUSCRIPCION";
    public string? PlanManual { get; set; }
    public DateTime? VigenciaManualHasta { get; set; }
    public bool Suspendida { get; set; }
    public string? MotivoSuspension { get; set; }
    public byte? OverrideEBravus { get; set; }
    public byte? OverridePetshop { get; set; }
    public byte? OverridePeluqueria { get; set; }
    public byte? OverrideConsultorio { get; set; }
    public byte? OverrideClinica { get; set; }
    public byte? OverrideHospital { get; set; }
    public byte? OverrideAsistenteIa { get; set; }
    public int? CuotaIaMensualManual { get; set; }
    public string? NotasInternas { get; set; }
    public string? MotivoCambio { get; set; }
}

public sealed class LicenciaHistorialDto
{
    public int IdHistorial { get; set; }
    public int IdEmpresa { get; set; }
    public string Accion { get; set; } = string.Empty;
    public string? DetalleAnterior { get; set; }
    public string? DetalleNuevo { get; set; }
    public string? Motivo { get; set; }
    public string UsuarioSuperadmin { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}

public sealed class LicenciaConfiguracionAdminDto
{
    public LicenciaEmpresaConfigDto Config { get; set; } = new();
    public CompraSuscripcion? SuscripcionComercial { get; set; }
    public LicenciaEfectivaEmpresa Efectiva { get; set; } = new();
    public List<LicenciaHistorialDto> Historial { get; set; } = [];
    public bool TieneConfigGuardada { get; set; }
}
