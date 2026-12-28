using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services;

public interface IReporteTiemposInternosService
{
    Task<ReporteTiemposResultadoDto> ObtenerReporteAsync(DateTime desde, DateTime hasta, int? idLocalidad = null, int? idMedico = null);
    Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerProfesionalesAsync();
}

public sealed class EtapaTiempoItemDto
{
    public string Etapa { get; set; } = string.Empty;
    public DateTime? Inicio { get; set; }
    public DateTime? Fin { get; set; }
    public TimeSpan Duracion { get; set; }
    public bool EnCurso { get; set; }
    public string Responsable { get; set; } = string.Empty;
}

public sealed class EventoEsperaOrdenDto
{
    public int IdOrden { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public string MedicoAsignado { get; set; } = string.Empty;
    public int IdUsuario { get; set; }
    public string Usuario { get; set; } = string.Empty;
    public string RolUsuario { get; set; } = string.Empty;
    public DateTime? Fecha { get; set; }
    public string Tipo { get; set; } = string.Empty; // Apertura | Devuelta a espera
    public string Origen { get; set; } = string.Empty; // Manual (cola) | Auto al abrir otra | Recepción | Reapertura
    public TimeSpan DuracionAntesDeDevolver { get; set; }
    public string Detalle { get; set; } = string.Empty;
}

public sealed class OrdenTiempoInternoDto
{
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public string Medico { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public string Enfermero { get; set; } = string.Empty;
    public string Cirujano { get; set; } = string.Empty;
    public string EstadoOrden { get; set; } = "A";
    public string EtapaSistema { get; set; } = string.Empty;
    public string SeccionActual { get; set; } = string.Empty;
    public bool EnCurso { get; set; }
    public bool EsProcedimiento { get; set; }
    public DateTime? FechaCreacion { get; set; }
    public DateTime? FechaFin { get; set; }
    public TimeSpan TiempoTotal { get; set; }
    public string EtapaMayorDemora { get; set; } = "—";
    public TimeSpan DuracionMayorDemora { get; set; }
    public List<EtapaTiempoItemDto> Etapas { get; set; } = [];

    // Auditoría completa de responsables
    public int? IdCita { get; set; }
    public string UsuarioCreoCita { get; set; } = string.Empty;
    public string RolUsuarioCreoCita { get; set; } = string.Empty;
    public string UsuarioCreoOrden { get; set; } = string.Empty;
    public string RolUsuarioCreoOrden { get; set; } = string.Empty;
    public string UsuarioAbrioTriaje { get; set; } = string.Empty;
    public string RolUsuarioAbrioTriaje { get; set; } = string.Empty;
    public string UsuarioCerroTriaje { get; set; } = string.Empty;
    public string RolUsuarioCerroTriaje { get; set; } = string.Empty;
    public string UsuarioTomoProcedimiento { get; set; } = string.Empty;
    public string RolUsuarioTomoProcedimiento { get; set; } = string.Empty;
    public int IdMedicoAsignado { get; set; }
    public int IdUsuarioAbrioConsulta { get; set; }
    public string UsuarioAbrioConsulta { get; set; } = string.Empty;
    public string RolUsuarioAbrioConsulta { get; set; } = string.Empty;
    public int IdUsuarioCerroConsulta { get; set; }
    public string UsuarioCerroConsulta { get; set; } = string.Empty;
    public string RolUsuarioCerroConsulta { get; set; } = string.Empty;
    public string TipoAutoriaConsulta { get; set; } = "SinApertura"; // Propia | AbiertaPorTercero | CerradaPorTercero | AtendidaPorTercero | SinApertura
    public string DetalleAutoriaConsulta { get; set; } = string.Empty;
    public string UsuarioIngresoHosp { get; set; } = string.Empty;
    public string UsuarioAlta { get; set; } = string.Empty;
    public int VecesAbiertaConsulta { get; set; }
    public int VecesDevueltaAEspera { get; set; }
    public List<EventoEsperaOrdenDto> EventosEspera { get; set; } = [];
}

public sealed class ResumenEtapaDto
{
    public string Etapa { get; set; } = string.Empty;
    public int CantidadOrdenes { get; set; }
    public int OrdenesEnCurso { get; set; }
    public TimeSpan Promedio { get; set; }
    public TimeSpan Maximo { get; set; }
    public TimeSpan Minimo { get; set; }
    public TimeSpan Acumulado { get; set; }
    public double PorcentajeDelTotal { get; set; }
}

public sealed class ResumenProfesionalDto
{
    public string Profesional { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public int OrdenesAtendidas { get; set; }
    public int OrdenesFinalizadas { get; set; }
    public TimeSpan PromedioAtencion { get; set; }
    public TimeSpan PromedioTotalOrden { get; set; }
    public TimeSpan MaximoAtencion { get; set; }
}

public sealed class AtencionAnamnesisRendimientoDto
{
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public DateTime? FechaOrden { get; set; }
    public int IdMedicoAsignado { get; set; }
    public string MedicoAsignado { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public int IdUsuarioAbrio { get; set; }
    public string UsuarioAbrio { get; set; } = string.Empty;
    public string RolUsuarioAbrio { get; set; } = string.Empty;
    public bool AbrioEsAdmin { get; set; }
    public int IdUsuarioCerro { get; set; }
    public string UsuarioCerro { get; set; } = string.Empty;
    public string RolUsuarioCerro { get; set; } = string.Empty;
    public bool CerroEsAdmin { get; set; }
    public DateTime? InicioApertura { get; set; }
    public DateTime? FinGuardado { get; set; }
    public TimeSpan DuracionReal { get; set; }
    public TimeSpan TiempoEsperaAntesDeAbrir { get; set; }
    public bool EnCurso { get; set; }
    public bool EsAtipica { get; set; }
    public string TipoAutoria { get; set; } = "SinApertura"; // Propia | AbiertaPorTercero | CerradaPorTercero | AtendidaPorTercero | SinApertura
    public string DetalleAutoria { get; set; } = string.Empty;
    public bool SinMarcaApertura { get; set; }
    public int VecesAbierta { get; set; }
    public int VecesDevueltaAEspera { get; set; }
    public string ResumenDevoluciones { get; set; } = string.Empty;
}

public sealed class CirugiaRendimientoDto
{
    public int IdProtocolo { get; set; }
    public int IdCirugia { get; set; }
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public string Procedimiento { get; set; } = string.Empty;
    public string TipoCirugia { get; set; } = string.Empty;
    public int IdCirujanoPrincipal { get; set; }
    public string CirujanoPrincipal { get; set; } = string.Empty;
    public string Anestesiologo { get; set; } = string.Empty;
    public int IdAnestesiologo { get; set; }
    public string Ayudante { get; set; } = string.Empty;
    public string UsuarioProgramo { get; set; } = string.Empty;
    public string RolUsuarioProgramo { get; set; } = string.Empty;
    public int IdUsuarioInicio { get; set; }
    public string UsuarioInicio { get; set; } = string.Empty;
    public string RolUsuarioInicio { get; set; } = string.Empty;
    public int IdUsuarioFin { get; set; }
    public string UsuarioFin { get; set; } = string.Empty;
    public string RolUsuarioFin { get; set; } = string.Empty;
    public DateTime? FechaCirugia { get; set; }
    public DateTime? Inicio { get; set; }
    public DateTime? Fin { get; set; }
    public TimeSpan Duracion { get; set; }
    public bool EnCurso { get; set; }
    public bool EsAtipica { get; set; }
    public bool IntervenidaPorTercero { get; set; }
    public string DetalleAutoria { get; set; } = string.Empty;
    public string EstadoCirugia { get; set; } = "Programada"; // Realizada | En curso | Programada
    public bool SoloProgramada { get; set; }
    public TimeSpan DuracionProgramada { get; set; }
}

public sealed class ProcedimientoRendimientoDto
{
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public DateTime? FechaOrden { get; set; }
    public string UsuarioCreoOrden { get; set; } = string.Empty;
    public string RolUsuarioCreoOrden { get; set; } = string.Empty;
    public int IdResponsableAsignado { get; set; }
    public string ResponsableAsignado { get; set; } = string.Empty;
    public int IdUsuarioTomo { get; set; }
    public string UsuarioTomo { get; set; } = string.Empty;
    public string RolUsuarioTomo { get; set; } = string.Empty;
    public int IdUsuarioCerro { get; set; }
    public string UsuarioCerro { get; set; } = string.Empty;
    public string RolUsuarioCerro { get; set; } = string.Empty;
    public DateTime? Inicio { get; set; }
    public DateTime? Fin { get; set; }
    public TimeSpan Duracion { get; set; }
    public bool EnCurso { get; set; }
    public bool IntervenidaPorTercero { get; set; }
    public string DetalleAutoria { get; set; } = string.Empty;
}

public sealed class IntervencionTerceroDto
{
    public string Modulo { get; set; } = string.Empty; // Anamnesis | Cirugía | Procedimiento
    public int IdOrden { get; set; }
    public int? IdCirugia { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public string ProfesionalAsignado { get; set; } = string.Empty;
    public string UsuarioInterviniente { get; set; } = string.Empty;
    public string RolInterviniente { get; set; } = string.Empty;
    public string Accion { get; set; } = string.Empty; // Abrió | Cerró | Abrió y cerró | Inició | Finalizó | Tomó
    public DateTime? FechaEvento { get; set; }
    public TimeSpan Duracion { get; set; }
    public string Detalle { get; set; } = string.Empty;
}

public sealed class RendimientoProfesionalExtensoDto
{
    public int IdUsuario { get; set; }
    public string Profesional { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public bool EsAdmin { get; set; }

    // Anamnesis
    public int AnamnesisAsignadas { get; set; }
    public int AnamnesisPropias { get; set; }
    public int AnamnesisIntervenidasPorTercero { get; set; }
    public int AnamnesisDeOtrosAtendidas { get; set; }
    public int AnamnesisEjecutadas { get; set; }
    public int AnamnesisAtipicas { get; set; }
    public TimeSpan PromedioAnamnesisPropia { get; set; }
    public TimeSpan PromedioAnamnesisSinAtipicas { get; set; }
    public TimeSpan PromedioAnamnesisEjecutada { get; set; }
    public TimeSpan PromedioAnamnesisEjecutadaSinAtipicas { get; set; }
    public TimeSpan MedianaAnamnesisPropia { get; set; }
    public TimeSpan MedianaAnamnesisEjecutada { get; set; }
    public TimeSpan MinAnamnesisPropia { get; set; }
    public TimeSpan MaxAnamnesisPropia { get; set; }
    public TimeSpan PromedioRespuestaApertura { get; set; }
    public TimeSpan PromedioRespuestaAperturaEjecutada { get; set; }
    public int VecesAbrioConsultas { get; set; }
    public int VecesDevolvioAEspera { get; set; }

    // Cirugías (por cirugía individual)
    public int CirugiasComoPrincipal { get; set; }
    public int CirugiasComoAnestesiologo { get; set; }
    public int CirugiasIntervenidasPorTercero { get; set; }
    public TimeSpan PromedioCirugia { get; set; }
    public TimeSpan MedianaCirugia { get; set; }
    public TimeSpan MinCirugia { get; set; }
    public TimeSpan MaxCirugia { get; set; }
    public TimeSpan TiempoTotalQuirofano { get; set; }

    // Procedimientos y triaje
    public int ProcedimientosAtendidos { get; set; }
    public TimeSpan PromedioProcedimiento { get; set; }
    public int TriajesRealizados { get; set; }
    public int TriajesEnCurso { get; set; }
    public TimeSpan PromedioTriaje { get; set; }
    public int PeluqueriasAtendidas { get; set; }
    public TimeSpan PromedioPeluqueria { get; set; }

    // Auditoría administrativa
    public int CitasCreadas { get; set; }
    public int OrdenesCreadas { get; set; }
}

public sealed class ReporteTiemposResultadoDto
{
    public int TotalOrdenes { get; set; }
    public int OrdenesFinalizadas { get; set; }
    public int OrdenesEnCurso { get; set; }
    public TimeSpan PromedioTotal { get; set; }
    public string CuelloDeBotella { get; set; } = "Sin datos";
    public TimeSpan PromedioCuelloDeBotella { get; set; }
    public string ProfesionalDestacado { get; set; } = "Sin datos";
    public int OrdenesProfesionalDestacado { get; set; }
    public List<ResumenEtapaDto> ResumenEtapas { get; set; } = [];
    public List<ResumenProfesionalDto> ResumenProfesionales { get; set; } = [];
    public List<OrdenTiempoInternoDto> Ordenes { get; set; } = [];

    // Nuevas colecciones y KPIs extensos
    public int TotalAnamnesisAtendidas { get; set; }
    public int TotalAnamnesisPropias { get; set; }
    public int TotalAnamnesisPorTerceros { get; set; }
    public TimeSpan PromedioGlobalAnamnesis { get; set; }
    public TimeSpan MedianaGlobalAnamnesis { get; set; }
    public TimeSpan PromedioGlobalAnamnesisConAtipicas { get; set; }
    public TimeSpan MedianaGlobalAnamnesisConAtipicas { get; set; }
    public TimeSpan PromedioGlobalAnamnesisPropia { get; set; }
    public TimeSpan PromedioGlobalAnamnesisPropiaConAtipicas { get; set; }
    public TimeSpan MedianaGlobalAnamnesisPropia { get; set; }
    public TimeSpan PromedioGlobalCirugia { get; set; }
    public int TotalCirugiasIndividuales { get; set; }
    public int TotalCirugiasRealizadas { get; set; }
    public int TotalCirugiasProgramadas { get; set; }
    public int TotalProcedimientos { get; set; }
    public int TotalIntervencionesTerceros { get; set; }
    public int TotalDevolucionesAEspera { get; set; }
    public List<RendimientoProfesionalExtensoDto> RendimientoMedicos { get; set; } = [];
    public List<AtencionAnamnesisRendimientoDto> DetalleAnamnesis { get; set; } = [];
    public List<CirugiaRendimientoDto> DetalleCirugias { get; set; } = [];
    public List<ProcedimientoRendimientoDto> DetalleProcedimientos { get; set; } = [];
    public List<IntervencionTerceroDto> IntervencionesTerceros { get; set; } = [];
    public List<EventoEsperaOrdenDto> DevolucionesAEspera { get; set; } = [];
    public List<PeluqueriaTiempoOrdenDto> OrdenesPeluqueria { get; set; } = [];
    public List<PeluqueriaRendimientoProfesionalDto> RendimientoPeluqueria { get; set; } = [];
    public TimeSpan PromedioEsperaPeluqueria { get; set; }
    public TimeSpan PromedioPreparacionPeluqueria { get; set; }
    public TimeSpan PromedioServicioPeluqueria { get; set; }
    public TimeSpan PromedioTotalPeluqueria { get; set; }
}

public sealed class PeluqueriaTiempoOrdenDto
{
    public int IdOrden { get; set; }
    public long FolioEmpresa { get; set; }
    public string FolioTexto => $"PEL-{FolioEmpresa:0000}";
    public string Mascota { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string Localidad { get; set; } = string.Empty;
    public string Responsable { get; set; } = string.Empty;
    public int IdResponsable { get; set; }
    public int IdUsuarioAtendio { get; set; }
    public string UsuarioAtendio { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public bool EnCurso { get; set; }
    public DateTime FechaCreacion { get; set; }
    public TimeSpan TiempoEspera { get; set; }
    public TimeSpan TiempoPreparacion { get; set; }
    public TimeSpan TiempoEnServicio { get; set; }
    public TimeSpan TiempoTotal { get; set; }
    public TimeSpan TiempoTotalConEspera { get; set; }
    public int VecesDevuelta { get; set; }
    public decimal Total { get; set; }
    public bool Facturado { get; set; }
}

public sealed class PeluqueriaRendimientoProfesionalDto
{
    public string Profesional { get; set; } = string.Empty;
    public int Ordenes { get; set; }
    public int Finalizadas { get; set; }
    public TimeSpan PromedioTotal { get; set; }
    public int VecesDevuelta { get; set; }
    public decimal MontoTotal { get; set; }
}

public sealed class ReporteTiemposInternosService : IReporteTiemposInternosService
{
    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly IAuthService _auth;

    private static readonly TimeSpan UmbralAtipica = TimeSpan.FromHours(2);

    public ReporteTiemposInternosService(ISqlDataService db, SessionStateService session, IAuthService auth)
    {
        _db = db;
        _session = session;
        _auth = auth;
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerLocalidadesAsync()
    {
        if (!_session.IsAuthenticated) return [];
        return await _auth.ObtenerLocalidadesUsuarioAsync(soloEmpresa: true);
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerProfesionalesAsync()
    {
        if (!_session.IsAuthenticated) return [];
        string sql = $@"
            SELECT DISTINCT
                CAST(u.user_numero AS int) AS Id,
                CONCAT(RTRIM(u.user_nombre), CASE WHEN RTRIM(ISNULL(t.tipuser_descripcion, '')) <> '' THEN CONCAT(' (', RTRIM(t.tipuser_descripcion), ')') ELSE '' END) AS Descripcion
            FROM dbo.vt_usuarios u
            LEFT JOIN dbo.vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
            WHERE u.user_estado = 'A'
              AND u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            ORDER BY Descripcion;";
        return (await _db.QueryAsync<CatalogoItemGenericoDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
    }

    private sealed class UsuarioInfoRaw
    {
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public int TipoUsuario { get; set; }
        public string Rol { get; set; } = string.Empty;
        public string Especialidad { get; set; } = string.Empty;
    }

    private sealed class OrdenTiempoRaw
    {
        public int IdOrden { get; set; }
        public int Nhcl { get; set; }
        public string Paciente { get; set; } = string.Empty;
        public string Especie { get; set; } = string.Empty;
        public string Propietario { get; set; } = string.Empty;
        public string Localidad { get; set; } = string.Empty;
        public int IdMedicoAsignado { get; set; }
        public string Medico { get; set; } = string.Empty;
        public string Especialidad { get; set; } = string.Empty;
        public int IdEnfermero { get; set; }
        public string Enfermero { get; set; } = string.Empty;
        public string Cirujano { get; set; } = string.Empty;
        public string EstadoOrden { get; set; } = "A";
        public string EtapaSistema { get; set; } = string.Empty;
        public bool EsProcedimiento { get; set; }
        public bool RequiereHospitalizacion { get; set; }
        public bool RequiereCirugia { get; set; }
        public bool CierreHospi { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public int? IdCita { get; set; }
        public int IdUsuarioCreoCita { get; set; }
        public int IdUsuarioCreoOrden { get; set; }
        public int IdUsuarioTomoProc { get; set; }
        public DateTime? FechaTomadoProc { get; set; }
        public DateTime? InicioTriaje { get; set; }
        public int IdUsuarioAbrioTriaje { get; set; }
        public DateTime? FinTriaje { get; set; }
        public int IdUsuarioCerroTriaje { get; set; }
        public DateTime? InicioConsulta { get; set; }
        public int IdUsuarioAbrioConsulta { get; set; }
        public DateTime? FinConsultaMarca { get; set; }
        public int IdUsuarioCerroConsultaMarca { get; set; }
        public DateTime? SoapFinFecha { get; set; }
        public int IdUsuarioSoapFin { get; set; }
        public DateTime? MedFecha { get; set; }
        public DateTime? MedFechaModifica { get; set; }
        public int IdUsuarioCreoFicha { get; set; }
        public int IdUsuarioFicha { get; set; }
        public DateTime? FechaIngresoHosp { get; set; }
        public int IdUsuarioIngresoHosp { get; set; }
        public DateTime? InicioCirugia { get; set; }
        public DateTime? FinCirugia { get; set; }
        public DateTime? InicioRecuperacion { get; set; }
        public DateTime? FinRecuperacion { get; set; }
        public DateTime? FechaAlta { get; set; }
        public int IdUsuarioAlta { get; set; }
        public DateTime? FechaFinOrden { get; set; }
    }

    private sealed class CirugiaRaw
    {
        public int IdProtocolo { get; set; }
        public int IdCirugia { get; set; }
        public int IdOrden { get; set; }
        public int Nhcl { get; set; }
        public string Paciente { get; set; } = string.Empty;
        public string Localidad { get; set; } = string.Empty;
        public string Procedimiento { get; set; } = string.Empty;
        public string TipoCirugia { get; set; } = string.Empty;
        public string PrincipalRaw { get; set; } = string.Empty;
        public int CodMedCal { get; set; }
        public string NomMedCal { get; set; } = string.Empty;
        public int CodAnestesiologo { get; set; }
        public string NomAnestesiologo { get; set; } = string.Empty;
        public string NomAyudante { get; set; } = string.Empty;
        public int IdUsuarioProgramo { get; set; }
        public int IdUsuarioInicio { get; set; }
        public int IdUsuarioFin { get; set; }
        public DateTime? FechaInicioReal { get; set; }
        public DateTime? FechaFinReal { get; set; }
        public DateTime? FechaCirugia { get; set; }
        public string HoraInicio { get; set; } = string.Empty;
        public string HoraFin { get; set; } = string.Empty;
        public int DuracionMinutos { get; set; }
        public string EstadoOrden { get; set; } = "A";
    }

    private sealed class ConteoUsuarioRaw
    {
        public int IdUsuario { get; set; }
        public int Cantidad { get; set; }
    }

    private sealed class VitacoraEsperaRaw
    {
        public string Detalle { get; set; } = string.Empty;
        public int IdUsuario { get; set; }
        public DateTime? Fecha { get; set; }
    }

    private static readonly Regex RegexOrdenNum = new(@"Orden\s+#(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RegexMotivoEspera = new(@"\(([^,)]+),\s*abierta\s+(\d+)s\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<ReporteTiemposResultadoDto> ObtenerReporteAsync(DateTime desde, DateTime hasta, int? idLocalidad = null, int? idMedico = null)
    {
        var resultado = new ReporteTiemposResultadoDto();
        if (!_session.IsAuthenticated) return resultado;

        var fechaIni = desde.Date;
        var fechaFinExclusiva = hasta.Date.AddDays(1);
        var ahora = DateTime.UtcNow.AddHours(-5);

        // 1. Catálogo de usuarios de la empresa para resolver nombres y roles exactos (médicos, auxiliares y admins)
        var sqlUsuarios = $@"
            SELECT
                CAST(u.user_numero AS int) AS IdUsuario,
                RTRIM(ISNULL(u.user_nombre, 'Usuario')) AS Nombre,
                ISNULL(CAST(u.user_tipouser_numero AS int), 0) AS TipoUsuario,
                RTRIM(ISNULL(t.tipuser_descripcion, 'Sin rol')) AS Rol,
                RTRIM(ISNULL(es.es_descripcion, 'General')) AS Especialidad
            FROM dbo.vt_usuarios u WITH (NOLOCK)
            LEFT JOIN dbo.vt_tipos_usuarios t WITH (NOLOCK) ON t.tipuser_numero = u.user_tipouser_numero
            LEFT JOIN dbo.vt_especialidades es WITH (NOLOCK) ON es.es_id = u.user_esp_numero
            WHERE u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa});";

        var usuarios = (await _db.QueryAsync<UsuarioInfoRaw>(sqlUsuarios, new { UsuarioEmpresa = _session.IdUser }))
            .GroupBy(u => u.IdUsuario)
            .ToDictionary(g => g.Key, g => g.First());

        UsuarioInfoRaw? BuscarUsuario(int id) => id > 0 && usuarios.TryGetValue(id, out var u) ? u : null;
        string NombreUsuario(int id, string fallback = "") => BuscarUsuario(id)?.Nombre ?? fallback;
        string RolUsuario(int id) => BuscarUsuario(id)?.Rol ?? string.Empty;
        bool EsAdminUsuario(int id)
        {
            var u = BuscarUsuario(id);
            if (u is null) return false;
            return u.TipoUsuario == 1 || u.Rol.Contains("ADMIN", StringComparison.OrdinalIgnoreCase);
        }

        // 2. Consulta principal de órdenes con auditoría completa
        string sqlOrdenes = $@"
            SELECT TOP (600)
                o.ordenAten_id AS IdOrden,
                ISNULL(o.ordenAten_nhcl, 0) AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, 'Paciente')) AS Paciente,
                RTRIM(ISNULL(esp.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))), ''), ISNULL(o.ordenAten_nombre, ''))) AS Propietario,
                RTRIM(ISNULL(loc.loc_descripcion, '')) AS Localidad,
                ISNULL(o.ordenAten_idMedico, 0) AS IdMedicoAsignado,
                RTRIM(ISNULL(med.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(es.es_descripcion, 'General')) AS Especialidad,
                ISNULL(o.ordenAten_idEnfermero, 0) AS IdEnfermero,
                RTRIM(ISNULL(enf.user_nombre, '')) AS Enfermero,
                RTRIM(ISNULL(cirU.user_nombre, '')) AS Cirujano,
                ISNULL(NULLIF(RTRIM(o.ordenAten_estado), ''), 'A') AS EstadoOrden,
                RTRIM(ISNULL(o.ordenAten_etapa, '')) AS EtapaSistema,
                CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS bit) AS EsProcedimiento,
                CAST(ISNULL(fm.med_requiereHospitalizacion, 0) AS bit) AS RequiereHospitalizacion,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(CAST(fm.med_pregunta AS varchar(10)), '')))) IN ('1', 'S', 'SI') OR ISNULL(o.ordenAten_tipoConsulta, 0) = 3 OR ISNULL(o.ordenAten_Despacho, 0) = 4 THEN 1 ELSE 0 END AS bit) AS RequiereCirugia,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(o.cierrehospi, 'N')))) = 'S' THEN 1 ELSE 0 END AS bit) AS CierreHospi,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    o.ordenAten_fecha
                ) AS FechaCreacion,
                cita.IdCita,
                ISNULL(cita.IdUsuarioCreoCita, 0) AS IdUsuarioCreoCita,
                ISNULL(o.ordenAten_IdUsuario, 0) AS IdUsuarioCreoOrden,
                ISNULL(o.ordenAten_usuarioTomadoProcedimiento, 0) AS IdUsuarioTomoProc,
                o.ordenAten_fechaTomadoProcedimiento AS FechaTomadoProc,
                iniTri.Fecha AS InicioTriaje,
                ISNULL(iniTri.IdUsuario, 0) AS IdUsuarioAbrioTriaje,
                finTri.Fecha AS FinTriaje,
                ISNULL(finTri.IdUsuario, 0) AS IdUsuarioCerroTriaje,
                iniCon.Fecha AS InicioConsulta,
                ISNULL(iniCon.IdUsuario, 0) AS IdUsuarioAbrioConsulta,
                finCon.Fecha AS FinConsultaMarca,
                ISNULL(finCon.IdUsuario, 0) AS IdUsuarioCerroConsultaMarca,
                soapFin.Fecha AS SoapFinFecha,
                ISNULL(soapFin.IdUsuario, 0) AS IdUsuarioSoapFin,
                fm.med_fecha AS MedFecha,
                fm.med_fechamodifica AS MedFechaModifica,
                ISNULL(fm.med_iduser, 0) AS IdUsuarioCreoFicha,
                ISNULL(COALESCE(fm.med_idmodifica, fm.med_iduser), 0) AS IdUsuarioFicha,
                hosp.FechaIngresoHosp,
                ISNULL(hosp.IdUsuarioIngresoHosp, 0) AS IdUsuarioIngresoHosp,
                prot.InicioCirugia,
                prot.FinCirugia,
                o.ordenAten_fechaInicioRecuperacion AS InicioRecuperacion,
                o.ordenAten_fechaFinRecuperacion AS FinRecuperacion,
                alta.FechaAlta,
                ISNULL(alta.IdUsuarioAlta, 0) AS IdUsuarioAlta,
                CASE WHEN o.ordenAten_estado = 'T' THEN o.ordenAten_fechaProcesado END AS FechaFinOrden
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            LEFT JOIN dbo.vt_pacientes p WITH (NOLOCK) ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_especie esp WITH (NOLOCK) ON esp.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_clientes c WITH (NOLOCK) ON c.pa_codigo = o.ordenAten_idcliente
            LEFT JOIN dbo.vt_localidades loc WITH (NOLOCK) ON loc.loc_id = o.ordenAten_idlocalidad
            LEFT JOIN dbo.vt_usuarios med WITH (NOLOCK) ON med.user_numero = o.ordenAten_idMedico
            LEFT JOIN dbo.vt_especialidades es WITH (NOLOCK) ON es.es_id = o.ordenAten_esp_numero
            LEFT JOIN dbo.vt_usuarios enf WITH (NOLOCK) ON enf.user_numero = o.ordenAten_idEnfermero
            OUTER APPLY (
                SELECT TOP (1) ci.ci_id AS IdCita, ISNULL(ci.ci_usuarioEjecuta, 0) AS IdUsuarioCreoCita
                FROM dbo.vt_citas ci WITH (NOLOCK)
                WHERE (o.ordenAten_idCita IS NOT NULL AND ci.ci_id = o.ordenAten_idCita)
                   OR (o.ordenAten_idCita IS NULL AND ci.ci_nhcl = o.ordenAten_nhcl AND CAST(ci.ci_fecha AS date) = CAST(o.ordenAten_fecha AS date) AND ISNULL(ci.ci_delete, 0) = 0)
                ORDER BY CASE WHEN ci.ci_id = o.ordenAten_idCita THEN 0 ELSE 1 END, ci.ci_id DESC
            ) cita
            OUTER APPLY (
                SELECT TOP (1) v.vit_idFechaMod AS Fecha, ISNULL(v.vit_idUser, 0) AS IdUsuario
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de triaje Orden #', o.ordenAten_id)
                ORDER BY v.vit_idFechaMod ASC
            ) iniTri
            OUTER APPLY (
                SELECT TOP (1) v.vit_idFechaMod AS Fecha, ISNULL(v.vit_idUser, 0) AS IdUsuario
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id)
                ORDER BY v.vit_idFechaMod ASC
            ) finTri
            OUTER APPLY (
                SELECT TOP (1) v.vit_idFechaMod AS Fecha, ISNULL(v.vit_idUser, 0) AS IdUsuario
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', o.ordenAten_id)
                ORDER BY v.vit_idFechaMod ASC
            ) iniCon
            OUTER APPLY (
                SELECT TOP (1) v.vit_idFechaMod AS Fecha, ISNULL(v.vit_idUser, 0) AS IdUsuario
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Fin de consulta Orden #', o.ordenAten_id)
                ORDER BY v.vit_idFechaMod ASC
            ) finCon
            OUTER APPLY (
                SELECT TOP (1) v.vit_idFechaMod AS Fecha, ISNULL(v.vit_idUser, 0) AS IdUsuario
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle LIKE CONCAT('Ficha M%dica SOAP guardada Orden #', o.ordenAten_id, '%')
                ORDER BY v.vit_idFechaMod ASC
            ) soapFin
            OUTER APPLY (
                SELECT TOP (1) f.med_fecha, f.med_fechamodifica, f.med_iduser, f.med_idmodifica, f.med_requiereHospitalizacion, f.med_pregunta
                FROM dbo.vt_fichamedica f WITH (NOLOCK)
                WHERE f.med_orden = o.ordenAten_id
                ORDER BY f.sec DESC
            ) fm
            OUTER APPLY (
                SELECT
                    COALESCE(
                        (SELECT TOP (1) i.fechaIngreso
                         FROM dbo.hvt_ingresoHospitalizacion i WITH (NOLOCK)
                         WHERE i.idOrden = o.ordenAten_id AND ISNULL(i.estado, 'A') = 'A'
                         ORDER BY i.id ASC),
                        (SELECT MIN(b1.fecha) FROM dbo.hvt_bloque1ficha b1 WITH (NOLOCK) WHERE b1.idorden = o.ordenAten_id),
                        (SELECT MIN(bm.fecha) FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id)
                    ) AS FechaIngresoHosp,
                    (SELECT TOP (1) i.idUsuario
                     FROM dbo.hvt_ingresoHospitalizacion i WITH (NOLOCK)
                     WHERE i.idOrden = o.ordenAten_id AND ISNULL(i.estado, 'A') = 'A'
                     ORDER BY i.id ASC) AS IdUsuarioIngresoHosp
            ) hosp
            OUTER APPLY (
                SELECT TOP (1)
                    COALESCE(qp.fechaInicioReal, TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaInicio)), '')) AS datetime)) AS InicioCirugia,
                    COALESCE(qp.fechaFinReal, TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaFin)), '')) AS datetime)) AS FinCirugia,
                    TRY_CAST(qp.principal AS INT) AS IdCirujano
                FROM dbo.qvt_Protocolo qp WITH (NOLOCK)
                WHERE qp.idOrden = o.ordenAten_id
                ORDER BY qp.id DESC
            ) prot
            LEFT JOIN dbo.vt_usuarios cirU WITH (NOLOCK) ON cirU.user_numero = prot.IdCirujano
            OUTER APPLY (
                SELECT TOP (1) fa.fecha_ing AS FechaAlta, ISNULL(fa.usering, 0) AS IdUsuarioAlta
                FROM dbo.qvt_formulario_alta fa WITH (NOLOCK)
                WHERE fa.idOrden = o.ordenAten_id
                ORDER BY fa.id DESC
            ) alta
            WHERE o.ordenAten_fecha < @Hasta
              AND (
                  o.ordenAten_fecha >= @Desde
                  OR (o.ordenAten_fechaProcesado >= @Desde AND o.ordenAten_fechaProcesado < @Hasta)
                  OR (alta.FechaAlta >= @Desde AND alta.FechaAlta < @Hasta)
                  OR (iniCon.Fecha >= @Desde AND iniCon.Fecha < @Hasta)
                  OR (finCon.Fecha >= @Desde AND finCon.Fecha < @Hasta)
                  OR (iniTri.Fecha >= @Desde AND iniTri.Fecha < @Hasta)
                  OR (finTri.Fecha >= @Desde AND finTri.Fecha < @Hasta)
                  OR (hosp.FechaIngresoHosp >= @Desde AND hosp.FechaIngresoHosp < @Hasta)
                  OR EXISTS (SELECT 1 FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id AND bm.fecha >= @Desde AND bm.fecha < @Hasta)
                  OR EXISTS (
                      SELECT 1 FROM dbo.vt_vitacora ve WITH (NOLOCK)
                      WHERE (ve.vit_detalle = CONCAT('Apertura de consulta Orden #', o.ordenAten_id)
                             OR ve.vit_detalle LIKE CONCAT('Orden devuelta a espera Orden #', o.ordenAten_id, '%'))
                        AND ve.vit_idFechaMod >= @Desde AND ve.vit_idFechaMod < @Hasta
                  )
              )
              AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR o.ordenAten_idlocalidad = @IdLocalidad)
              AND (@IdMedico IS NULL OR @IdMedico <= 0
                   OR o.ordenAten_idMedico = @IdMedico
                   OR o.ordenAten_idEnfermero = @IdMedico
                   OR iniCon.IdUsuario = @IdMedico
                   OR finCon.IdUsuario = @IdMedico
                   OR o.ordenAten_usuarioTomadoProcedimiento = @IdMedico
                   OR iniTri.IdUsuario = @IdMedico
                   OR finTri.IdUsuario = @IdMedico
                   OR fm.med_iduser = @IdMedico
                   OR fm.med_idmodifica = @IdMedico
                   OR o.ordenAten_IdUsuario = @IdMedico
                   OR cita.IdUsuarioCreoCita = @IdMedico
                   OR hosp.IdUsuarioIngresoHosp = @IdMedico
                   OR alta.IdUsuarioAlta = @IdMedico)
            ORDER BY o.ordenAten_id DESC;";

        var rows = (await _db.QueryAsync<OrdenTiempoRaw>(sqlOrdenes, new
        {
            Desde = fechaIni,
            Hasta = fechaFinExclusiva,
            IdLocalidad = idLocalidad,
            IdMedico = idMedico,
            UsuarioEmpresa = _session.IdUser
        })).ToList();

        // 3. Consulta independiente de TODAS las cirugías individuales (no solo TOP 1 por orden)
        string sqlCirugias = $@"
            SELECT
                ISNULL(qp.id, 0) AS IdProtocolo,
                ISNULL(NULLIF(qp.id_cirugia, 0), ISNULL(cal.sec, 0)) AS IdCirugia,
                COALESCE(NULLIF(qp.idOrden, 0), cal.id_orden, 0) AS IdOrden,
                COALESCE(NULLIF(qp.nhcl, 0), cal.nhcl, o.ordenAten_nhcl, 0) AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, ISNULL(cal.nompaciente, 'Paciente'))) AS Paciente,
                RTRIM(ISNULL(loc.loc_descripcion, '')) AS Localidad,
                RTRIM(ISNULL(NULLIF(cal.nomprocedimiento, ''), ISNULL(qp.procedimientoQuir, 'Cirugía'))) AS Procedimiento,
                RTRIM(ISNULL(qp.tipoCirugia, '')) AS TipoCirugia,
                RTRIM(ISNULL(qp.principal, '')) AS PrincipalRaw,
                ISNULL(cal.codmed, 0) AS CodMedCal,
                RTRIM(ISNULL(cal.nommedico, '')) AS NomMedCal,
                ISNULL(cal.codanestesiologo, 0) AS CodAnestesiologo,
                RTRIM(ISNULL(cal.nomanestesiologo, '')) AS NomAnestesiologo,
                RTRIM(ISNULL(cal.nomayudante, '')) AS NomAyudante,
                ISNULL(cal.usering, 0) AS IdUsuarioProgramo,
                ISNULL(qp.idUsuarioInicio, 0) AS IdUsuarioInicio,
                ISNULL(qp.idUsuarioFin, 0) AS IdUsuarioFin,
                qp.fechaInicioReal AS FechaInicioReal,
                qp.fechaFinReal AS FechaFinReal,
                COALESCE(qp.fecha, cal.fechacirugia, o.ordenAten_fecha) AS FechaCirugia,
                RTRIM(ISNULL(qp.horaInicio, ISNULL(cal.horainicio, ''))) AS HoraInicio,
                RTRIM(ISNULL(qp.horaFin, ISNULL(cal.horafinalizacion, ''))) AS HoraFin,
                ISNULL(qp.duracionMinutos, 0) AS DuracionMinutos,
                ISNULL(NULLIF(RTRIM(o.ordenAten_estado), ''), 'A') AS EstadoOrden
            FROM dbo.qvt_Protocolo qp WITH (NOLOCK)
            FULL OUTER JOIN dbo.qvt_calendario_cirugias cal WITH (NOLOCK)
                ON cal.sec = qp.id_cirugia AND cal.id_orden = qp.idOrden AND ISNULL(cal.estado, 'A') NOT IN ('E', 'I', 'C')
            LEFT JOIN dbo.vt_ordenAtencion o WITH (NOLOCK)
                ON o.ordenAten_id = COALESCE(NULLIF(qp.idOrden, 0), cal.id_orden)
            LEFT JOIN dbo.vt_pacientes p WITH (NOLOCK)
                ON p.mas_nhcl = COALESCE(NULLIF(qp.nhcl, 0), cal.nhcl, o.ordenAten_nhcl)
            LEFT JOIN dbo.vt_localidades loc WITH (NOLOCK)
                ON loc.loc_id = COALESCE(o.ordenAten_idlocalidad, cal.localidad)
            WHERE (qp.id IS NOT NULL OR (cal.sec IS NOT NULL AND ISNULL(cal.estado, 'A') NOT IN ('E', 'I', 'C')))
              AND (o.ordenAten_id IS NULL OR ISNULL(o.ordenAten_estado, 'A') <> 'I')
              AND COALESCE(qp.fechaInicioReal, qp.fecha, cal.fechacirugia, o.ordenAten_fecha) >= @Desde
              AND COALESCE(qp.fechaInicioReal, qp.fecha, cal.fechacirugia, o.ordenAten_fecha) < @Hasta
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR cal.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = COALESCE(o.ordenAten_idlocalidad, cal.localidad) AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR COALESCE(o.ordenAten_idlocalidad, cal.localidad) = @IdLocalidad)
              AND (@IdMedico IS NULL OR @IdMedico <= 0
                   OR TRY_CAST(qp.principal AS int) = @IdMedico
                   OR cal.codmed = @IdMedico
                   OR cal.codanestesiologo = @IdMedico
                   OR qp.idUsuarioInicio = @IdMedico
                   OR qp.idUsuarioFin = @IdMedico
                   OR cal.usering = @IdMedico)
            ORDER BY COALESCE(qp.fechaInicioReal, qp.fecha, cal.fechacirugia, o.ordenAten_fecha) DESC, COALESCE(NULLIF(qp.idOrden, 0), cal.id_orden) DESC;";

        var cirugiasRaw = (await _db.QueryAsync<CirugiaRaw>(sqlCirugias, new
        {
            Desde = fechaIni,
            Hasta = fechaFinExclusiva,
            IdLocalidad = idLocalidad,
            IdMedico = idMedico,
            UsuarioEmpresa = _session.IdUser
        })).ToList();

        // 4. Conteo de citas creadas en el periodo por usuario
        string sqlCitasCount = $@"
            SELECT ISNULL(ci.ci_usuarioEjecuta, 0) AS IdUsuario, COUNT(*) AS Cantidad
            FROM dbo.vt_citas ci WITH (NOLOCK)
            WHERE ci.ci_fecha >= @Desde AND ci.ci_fecha < @Hasta
              AND ISNULL(ci.ci_delete, 0) = 0
              AND ISNULL(ci.ci_usuarioEjecuta, 0) > 0
              AND (ci.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = ci.ci_localidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR ci.ci_localidad = @IdLocalidad)
            GROUP BY ci.ci_usuarioEjecuta;";
        var citasPorUsuario = (await _db.QueryAsync<ConteoUsuarioRaw>(sqlCitasCount, new
        {
            Desde = fechaIni,
            Hasta = fechaFinExclusiva,
            IdLocalidad = idLocalidad,
            UsuarioEmpresa = _session.IdUser
        })).ToDictionary(x => x.IdUsuario, x => x.Cantidad);

        // 4b. Eventos inmutables de apertura y devolución a espera desde vt_vitacora
        var rowsById = rows.ToDictionary(x => x.IdOrden, x => x);
        var eventosPorOrden = new Dictionary<int, List<EventoEsperaOrdenDto>>();
        var devolucionesGlobales = new List<EventoEsperaOrdenDto>();

        if (rows.Count > 0)
        {
            var sqlEventos = $@"
                SELECT v.vit_detalle AS Detalle,
                       ISNULL(v.vit_idUser, 0) AS IdUsuario,
                       v.vit_idFechaMod AS Fecha
                FROM dbo.vt_vitacora v WITH (NOLOCK)
                WHERE (v.vit_detalle LIKE 'Apertura de consulta Orden #%'
                       OR v.vit_detalle LIKE 'Orden devuelta a espera Orden #%')
                  AND (v.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                       OR v.idEmpresa IS NULL)
                ORDER BY v.vit_idFechaMod ASC;";

            var eventosRaw = await _db.QueryAsync<VitacoraEsperaRaw>(sqlEventos, new { UsuarioEmpresa = _session.IdUser });
            var idsOrdenesSet = rowsById.Keys.ToHashSet();

            foreach (var ev in eventosRaw)
            {
                var mOrd = RegexOrdenNum.Match(ev.Detalle);
                if (!mOrd.Success || !int.TryParse(mOrd.Groups[1].Value, out var idOrd)) continue;
                if (!idsOrdenesSet.Contains(idOrd)) continue;
                var ord = rowsById[idOrd];

                bool esApertura = ev.Detalle.StartsWith("Apertura de consulta", StringComparison.OrdinalIgnoreCase);
                string origen = "Manual (cola)";
                TimeSpan durAntes = TimeSpan.Zero;

                if (!esApertura)
                {
                    var mMot = RegexMotivoEspera.Match(ev.Detalle);
                    if (mMot.Success)
                    {
                        var rawMot = mMot.Groups[1].Value.Trim().ToLowerInvariant();
                        origen = rawMot switch
                        {
                            var s when s.Contains("auto") => "Auto al abrir otra",
                            var s when s.Contains("reapertura") => "Reapertura",
                            var s when s.Contains("recep") => "Recepción",
                            _ => "Manual (cola)"
                        };
                        if (int.TryParse(mMot.Groups[2].Value, out var segs) && segs > 0)
                            durAntes = TimeSpan.FromSeconds(segs);
                    }
                }
                else
                {
                    origen = "Apertura";
                }

                var dtoEv = new EventoEsperaOrdenDto
                {
                    IdOrden = idOrd,
                    Paciente = ord.Paciente,
                    Localidad = ord.Localidad,
                    MedicoAsignado = string.IsNullOrWhiteSpace(ord.Medico) ? "Sin asignar" : ord.Medico,
                    IdUsuario = ev.IdUsuario,
                    Usuario = ev.IdUsuario > 0 ? NombreUsuario(ev.IdUsuario, $"Usuario #{ev.IdUsuario}") : "Sistema",
                    RolUsuario = ev.IdUsuario > 0 ? RolUsuario(ev.IdUsuario) : string.Empty,
                    Fecha = ev.Fecha,
                    Tipo = esApertura ? "Apertura" : "Devuelta a espera",
                    Origen = origen,
                    DuracionAntesDeDevolver = durAntes,
                    Detalle = ev.Detalle
                };

                if (!eventosPorOrden.TryGetValue(idOrd, out var listaEv))
                {
                    listaEv = [];
                    eventosPorOrden[idOrd] = listaEv;
                }
                listaEv.Add(dtoEv);

                if (!esApertura)
                    devolucionesGlobales.Add(dtoEv);
            }
        }

        // 5. Procesar órdenes, detalle de Anamnesis, Procedimientos e Intervenciones
        var ordenes = new List<OrdenTiempoInternoDto>(rows.Count);
        var detalleAnamnesis = new List<AtencionAnamnesisRendimientoDto>();
        var detalleProcedimientos = new List<ProcedimientoRendimientoDto>();
        var intervenciones = new List<IntervencionTerceroDto>();

        foreach (var r in rows)
        {
            var enCurso = !string.Equals(r.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase);
            var eventosOrden = eventosPorOrden.TryGetValue(r.IdOrden, out var evs) ? evs : [];
            var aperturasBitacora = eventosOrden.Count(e => e.Tipo == "Apertura");
            var devolucionesOrden = eventosOrden.Where(e => e.Tipo == "Devuelta a espera").ToList();
            var vecesDevuelta = devolucionesOrden.Count;

            // Fin real de triaje y consulta con compensación histórica de +3h (GETDATE() UTC-8 vs UTC-5)
            var finTriajeEfectivo = CompensarFechaRelativa(r.InicioTriaje, r.FinTriaje);
            var finConsultaEfectivo = ResolverFinConsultaConCompensacion(r);
            bool sinMarcaApertura = !r.EsProcedimiento && !r.InicioConsulta.HasValue && r.MedFecha.HasValue;
            DateTime? inicioConsultaEfectivo = r.InicioConsulta;
            int idUsuarioAbrioConsulta = r.IdUsuarioAbrioConsulta;
            int idUsuarioCerroConsulta = r.IdUsuarioCerroConsultaMarca > 0
                ? r.IdUsuarioCerroConsultaMarca
                : (r.IdUsuarioSoapFin > 0 ? r.IdUsuarioSoapFin : (r.IdUsuarioFicha > 0 ? r.IdUsuarioFicha : 0));

            if (sinMarcaApertura)
            {
                inicioConsultaEfectivo = r.MedFecha;
                if (r.FechaCreacion.HasValue && inicioConsultaEfectivo.HasValue)
                {
                    var diffIni = (inicioConsultaEfectivo.Value - r.FechaCreacion.Value).TotalMinutes;
                    if (diffIni >= -190 && diffIni <= -1)
                        inicioConsultaEfectivo = inicioConsultaEfectivo.Value.AddHours(3);
                }
                idUsuarioAbrioConsulta = r.IdUsuarioCreoFicha > 0 ? r.IdUsuarioCreoFicha : r.IdUsuarioFicha;
                if (idUsuarioCerroConsulta <= 0)
                    idUsuarioCerroConsulta = r.IdUsuarioFicha > 0 ? r.IdUsuarioFicha : r.IdUsuarioCreoFicha;
            }

            var vecesAbierta = Math.Max(aperturasBitacora, inicioConsultaEfectivo.HasValue ? 1 : 0);

            var medicoAsignadoTexto = string.IsNullOrWhiteSpace(r.Medico) ? "Sin asignar" : r.Medico;
            var usuarioAbrioConsulta = idUsuarioAbrioConsulta > 0 ? NombreUsuario(idUsuarioAbrioConsulta, $"Usuario #{idUsuarioAbrioConsulta}") : string.Empty;
            var rolAbrioConsulta = idUsuarioAbrioConsulta > 0 ? RolUsuario(idUsuarioAbrioConsulta) : string.Empty;
            var usuarioCerroConsulta = idUsuarioCerroConsulta > 0 ? NombreUsuario(idUsuarioCerroConsulta, $"Usuario #{idUsuarioCerroConsulta}") : string.Empty;
            var rolCerroConsulta = idUsuarioCerroConsulta > 0 ? RolUsuario(idUsuarioCerroConsulta) : string.Empty;

            // Clasificación de autoría de Anamnesis
            string tipoAutoria = "SinApertura";
            string detalleAutoria = "Sin apertura registrada";
            if (!r.EsProcedimiento && inicioConsultaEfectivo.HasValue)
            {
                bool abrioDistinto = r.IdMedicoAsignado > 0 && idUsuarioAbrioConsulta > 0 && idUsuarioAbrioConsulta != r.IdMedicoAsignado;
                bool cerroDistinto = r.IdMedicoAsignado > 0 && idUsuarioCerroConsulta > 0 && idUsuarioCerroConsulta != r.IdMedicoAsignado;

                if (!abrioDistinto && !cerroDistinto)
                {
                    tipoAutoria = "Propia";
                    detalleAutoria = $"Atendida por {medicoAsignadoTexto}";
                }
                else if (abrioDistinto && cerroDistinto)
                {
                    tipoAutoria = "AtendidaPorTercero";
                    detalleAutoria = idUsuarioAbrioConsulta == idUsuarioCerroConsulta
                        ? $"Asignada a {medicoAsignadoTexto} · Abierta y guardada por {usuarioAbrioConsulta} ({rolAbrioConsulta})"
                        : $"Asignada a {medicoAsignadoTexto} · Abierta por {usuarioAbrioConsulta} ({rolAbrioConsulta}) · Guardada por {usuarioCerroConsulta} ({rolCerroConsulta})";
                }
                else if (abrioDistinto)
                {
                    tipoAutoria = "AbiertaPorTercero";
                    detalleAutoria = $"Asignada a {medicoAsignadoTexto} · Abierta por {usuarioAbrioConsulta} ({rolAbrioConsulta})";
                }
                else
                {
                    tipoAutoria = "CerradaPorTercero";
                    detalleAutoria = $"Asignada a {medicoAsignadoTexto} · Guardada por {usuarioCerroConsulta} ({rolCerroConsulta})";
                }

                if (sinMarcaApertura)
                    detalleAutoria += " · sin marca de apertura (estimado por ficha)";
            }

            // Construir etapas del flujo general (compatibilidad completa)
            var etapas = ConstruirEtapas(r, finTriajeEfectivo, finConsultaEfectivo, ahora);
            var finOrden = r.FechaFinOrden ?? (enCurso ? ahora : (etapas.LastOrDefault()?.Fin ?? r.FechaCreacion));
            var tiempoTotal = r.FechaCreacion.HasValue && finOrden.HasValue && finOrden.Value >= r.FechaCreacion.Value
                ? finOrden.Value - r.FechaCreacion.Value
                : TimeSpan.FromTicks(etapas.Sum(e => e.Duracion.Ticks));
            var mayor = etapas.OrderByDescending(e => e.Duracion).FirstOrDefault();
            var seccionActual = ResolverSeccionActual(r, etapas, enCurso);

            ordenes.Add(new OrdenTiempoInternoDto
            {
                IdOrden = r.IdOrden,
                Nhcl = r.Nhcl,
                Paciente = r.Paciente,
                Especie = r.Especie,
                Propietario = r.Propietario,
                Localidad = r.Localidad,
                Medico = medicoAsignadoTexto,
                Especialidad = string.IsNullOrWhiteSpace(r.Especialidad) ? "General" : r.Especialidad,
                Enfermero = r.Enfermero,
                Cirujano = r.Cirujano,
                EstadoOrden = r.EstadoOrden,
                EtapaSistema = r.EtapaSistema,
                SeccionActual = seccionActual,
                EnCurso = enCurso,
                EsProcedimiento = r.EsProcedimiento,
                FechaCreacion = r.FechaCreacion,
                FechaFin = r.FechaFinOrden,
                TiempoTotal = tiempoTotal,
                EtapaMayorDemora = mayor?.Etapa ?? "—",
                DuracionMayorDemora = mayor?.Duracion ?? TimeSpan.Zero,
                Etapas = etapas,
                IdCita = r.IdCita,
                UsuarioCreoCita = r.IdUsuarioCreoCita > 0 ? NombreUsuario(r.IdUsuarioCreoCita) : string.Empty,
                RolUsuarioCreoCita = r.IdUsuarioCreoCita > 0 ? RolUsuario(r.IdUsuarioCreoCita) : string.Empty,
                UsuarioCreoOrden = r.IdUsuarioCreoOrden > 0 ? NombreUsuario(r.IdUsuarioCreoOrden) : string.Empty,
                RolUsuarioCreoOrden = r.IdUsuarioCreoOrden > 0 ? RolUsuario(r.IdUsuarioCreoOrden) : string.Empty,
                UsuarioAbrioTriaje = r.IdUsuarioAbrioTriaje > 0 ? NombreUsuario(r.IdUsuarioAbrioTriaje) : string.Empty,
                RolUsuarioAbrioTriaje = r.IdUsuarioAbrioTriaje > 0 ? RolUsuario(r.IdUsuarioAbrioTriaje) : string.Empty,
                UsuarioCerroTriaje = r.IdUsuarioCerroTriaje > 0 ? NombreUsuario(r.IdUsuarioCerroTriaje) : string.Empty,
                RolUsuarioCerroTriaje = r.IdUsuarioCerroTriaje > 0 ? RolUsuario(r.IdUsuarioCerroTriaje) : string.Empty,
                UsuarioTomoProcedimiento = r.IdUsuarioTomoProc > 0 ? NombreUsuario(r.IdUsuarioTomoProc) : string.Empty,
                RolUsuarioTomoProcedimiento = r.IdUsuarioTomoProc > 0 ? RolUsuario(r.IdUsuarioTomoProc) : string.Empty,
                IdMedicoAsignado = r.IdMedicoAsignado,
                IdUsuarioAbrioConsulta = idUsuarioAbrioConsulta,
                UsuarioAbrioConsulta = usuarioAbrioConsulta,
                RolUsuarioAbrioConsulta = rolAbrioConsulta,
                IdUsuarioCerroConsulta = idUsuarioCerroConsulta,
                UsuarioCerroConsulta = usuarioCerroConsulta,
                RolUsuarioCerroConsulta = rolCerroConsulta,
                TipoAutoriaConsulta = tipoAutoria,
                DetalleAutoriaConsulta = detalleAutoria,
                UsuarioIngresoHosp = r.IdUsuarioIngresoHosp > 0 ? NombreUsuario(r.IdUsuarioIngresoHosp) : string.Empty,
                UsuarioAlta = r.IdUsuarioAlta > 0 ? NombreUsuario(r.IdUsuarioAlta) : string.Empty,
                VecesAbiertaConsulta = vecesAbierta,
                VecesDevueltaAEspera = vecesDevuelta,
                EventosEspera = eventosOrden
            });

            // Registro para detalle de Anamnesis (apertura real o ficha médica guardada sin marca de apertura)
            if (!r.EsProcedimiento && inicioConsultaEfectivo.HasValue)
            {
                var finEfectivo = sinMarcaApertura
                    ? (r.MedFechaModifica ?? r.MedFecha ?? inicioConsultaEfectivo.Value)
                    : (finConsultaEfectivo ?? (enCurso ? ahora : r.FechaFinOrden ?? inicioConsultaEfectivo.Value));

                if (sinMarcaApertura && r.MedFecha.HasValue && finEfectivo < r.MedFecha.Value)
                    finEfectivo = r.MedFecha.Value;

                // Para el caso estimado por ficha, ambos tiempos vienen del reloj antiguo de BD (GETDATE UTC-8)
                TimeSpan duracion;
                if (sinMarcaApertura && r.MedFecha.HasValue)
                {
                    var finRaw = r.MedFechaModifica ?? r.MedFecha.Value;
                    duracion = finRaw >= r.MedFecha.Value ? finRaw - r.MedFecha.Value : TimeSpan.Zero;
                    finEfectivo = inicioConsultaEfectivo.Value + duracion;
                }
                else
                {
                    if (finEfectivo < inicioConsultaEfectivo.Value) finEfectivo = inicioConsultaEfectivo.Value;
                    duracion = finEfectivo - inicioConsultaEfectivo.Value;
                }

                var inicioEspera = finTriajeEfectivo ?? r.FechaCreacion;
                var espera = inicioEspera.HasValue && inicioConsultaEfectivo.Value >= inicioEspera.Value
                    ? inicioConsultaEfectivo.Value - inicioEspera.Value
                    : TimeSpan.Zero;
                var atipica = duracion > UmbralAtipica;
                var resumenDevs = devolucionesOrden.Count == 0
                    ? string.Empty
                    : string.Join(" · ", devolucionesOrden.Select(d => $"{d.Usuario} ({d.Origen})"));

                detalleAnamnesis.Add(new AtencionAnamnesisRendimientoDto
                {
                    IdOrden = r.IdOrden,
                    Nhcl = r.Nhcl,
                    Paciente = r.Paciente,
                    Especie = r.Especie,
                    Propietario = r.Propietario,
                    Localidad = r.Localidad,
                    FechaOrden = r.FechaCreacion,
                    IdMedicoAsignado = r.IdMedicoAsignado,
                    MedicoAsignado = medicoAsignadoTexto,
                    Especialidad = string.IsNullOrWhiteSpace(r.Especialidad) ? "General" : r.Especialidad,
                    IdUsuarioAbrio = idUsuarioAbrioConsulta,
                    UsuarioAbrio = usuarioAbrioConsulta,
                    RolUsuarioAbrio = rolAbrioConsulta,
                    AbrioEsAdmin = EsAdminUsuario(idUsuarioAbrioConsulta),
                    IdUsuarioCerro = idUsuarioCerroConsulta,
                    UsuarioCerro = usuarioCerroConsulta,
                    RolUsuarioCerro = rolCerroConsulta,
                    CerroEsAdmin = EsAdminUsuario(idUsuarioCerroConsulta),
                    InicioApertura = inicioConsultaEfectivo,
                    FinGuardado = sinMarcaApertura ? finEfectivo : finConsultaEfectivo,
                    DuracionReal = duracion,
                    TiempoEsperaAntesDeAbrir = espera,
                    EnCurso = !sinMarcaApertura && !finConsultaEfectivo.HasValue && enCurso,
                    EsAtipica = atipica,
                    TipoAutoria = tipoAutoria,
                    DetalleAutoria = detalleAutoria,
                    SinMarcaApertura = sinMarcaApertura,
                    VecesAbierta = vecesAbierta,
                    VecesDevueltaAEspera = vecesDevuelta,
                    ResumenDevoluciones = resumenDevs
                });

                if (tipoAutoria is "AbiertaPorTercero" or "CerradaPorTercero" or "AtendidaPorTercero")
                {
                    var idInterv = idUsuarioAbrioConsulta != r.IdMedicoAsignado ? idUsuarioAbrioConsulta : idUsuarioCerroConsulta;
                    var accion = tipoAutoria switch
                    {
                        "AtendidaPorTercero" when idUsuarioAbrioConsulta == idUsuarioCerroConsulta => "Abrió y guardó",
                        "AtendidaPorTercero" => "Abrió / Guardó (terceros)",
                        "AbiertaPorTercero" => "Abrió",
                        _ => "Guardó"
                    };
                    intervenciones.Add(new IntervencionTerceroDto
                    {
                        Modulo = "Anamnesis",
                        IdOrden = r.IdOrden,
                        Paciente = r.Paciente,
                        Localidad = r.Localidad,
                        ProfesionalAsignado = medicoAsignadoTexto,
                        UsuarioInterviniente = NombreUsuario(idInterv, $"Usuario #{idInterv}"),
                        RolInterviniente = RolUsuario(idInterv),
                        Accion = accion,
                        FechaEvento = inicioConsultaEfectivo,
                        Duracion = duracion,
                        Detalle = detalleAutoria
                    });
                }
            }

            // Registro para detalle de Procedimientos
            if (r.EsProcedimiento)
            {
                var iniProc = r.FechaTomadoProc ?? r.InicioTriaje;
                var finProc = finTriajeEfectivo ?? (r.EstadoOrden == "T" ? CompensarFechaRelativa(iniProc, r.FechaFinOrden) : null);
                var durProc = iniProc.HasValue && (finProc ?? (enCurso ? ahora : (DateTime?)null)) is DateTime fp && fp >= iniProc.Value
                    ? fp - iniProc.Value
                    : TimeSpan.Zero;
                var idRespAsig = r.IdEnfermero > 0 ? r.IdEnfermero : r.IdMedicoAsignado;
                var idTomo = r.IdUsuarioTomoProc > 0 ? r.IdUsuarioTomoProc : r.IdUsuarioAbrioTriaje;
                var idCerro = r.IdUsuarioCerroTriaje > 0 ? r.IdUsuarioCerroTriaje : 0;
                bool procTercero = idRespAsig > 0 && ((idTomo > 0 && idTomo != idRespAsig) || (idCerro > 0 && idCerro != idRespAsig));
                var respTexto = idRespAsig > 0 ? NombreUsuario(idRespAsig) : "Pool / Sin asignar";
                var tomoTexto = idTomo > 0 ? NombreUsuario(idTomo) : string.Empty;
                var cerroTexto = idCerro > 0 ? NombreUsuario(idCerro) : string.Empty;
                var detProc = procTercero
                    ? $"Asignado a {respTexto} · Tomado por {tomoTexto} ({RolUsuario(idTomo)})"
                    : (idTomo > 0 ? $"Tomado y atendido por {tomoTexto}" : "Pendiente de tomar");

                detalleProcedimientos.Add(new ProcedimientoRendimientoDto
                {
                    IdOrden = r.IdOrden,
                    Nhcl = r.Nhcl,
                    Paciente = r.Paciente,
                    Localidad = r.Localidad,
                    FechaOrden = r.FechaCreacion,
                    UsuarioCreoOrden = r.IdUsuarioCreoOrden > 0 ? NombreUsuario(r.IdUsuarioCreoOrden) : string.Empty,
                    RolUsuarioCreoOrden = r.IdUsuarioCreoOrden > 0 ? RolUsuario(r.IdUsuarioCreoOrden) : string.Empty,
                    IdResponsableAsignado = idRespAsig,
                    ResponsableAsignado = respTexto,
                    IdUsuarioTomo = idTomo,
                    UsuarioTomo = tomoTexto,
                    RolUsuarioTomo = idTomo > 0 ? RolUsuario(idTomo) : string.Empty,
                    IdUsuarioCerro = idCerro,
                    UsuarioCerro = cerroTexto,
                    RolUsuarioCerro = idCerro > 0 ? RolUsuario(idCerro) : string.Empty,
                    Inicio = iniProc,
                    Fin = finProc,
                    Duracion = durProc,
                    EnCurso = enCurso && !finProc.HasValue,
                    IntervenidaPorTercero = procTercero,
                    DetalleAutoria = detProc
                });

                if (procTercero)
                {
                    var idInterv = idTomo > 0 && idTomo != idRespAsig ? idTomo : idCerro;
                    intervenciones.Add(new IntervencionTerceroDto
                    {
                        Modulo = "Procedimiento",
                        IdOrden = r.IdOrden,
                        Paciente = r.Paciente,
                        Localidad = r.Localidad,
                        ProfesionalAsignado = respTexto,
                        UsuarioInterviniente = NombreUsuario(idInterv),
                        RolInterviniente = RolUsuario(idInterv),
                        Accion = "Tomó",
                        FechaEvento = iniProc,
                        Duracion = durProc,
                        Detalle = detProc
                    });
                }
            }
        }

        // 6. Procesar cirugías individuales
        var detalleCirugias = new List<CirugiaRendimientoDto>();
        foreach (var c in cirugiasRaw)
        {
            int idCirujano = 0;
            string nomCirujano = string.Empty;
            if (int.TryParse(c.PrincipalRaw, out var idParsed) && idParsed > 0)
            {
                idCirujano = idParsed;
                nomCirujano = NombreUsuario(idParsed, c.NomMedCal);
            }
            else if (c.CodMedCal > 0)
            {
                idCirujano = c.CodMedCal;
                nomCirujano = NombreUsuario(c.CodMedCal, c.NomMedCal);
            }
            else
            {
                nomCirujano = !string.IsNullOrWhiteSpace(c.PrincipalRaw) ? c.PrincipalRaw : c.NomMedCal;
            }
            if (string.IsNullOrWhiteSpace(nomCirujano)) nomCirujano = "Sin asignar";

            bool soloProgramada = c.IdProtocolo == 0 && !c.FechaInicioReal.HasValue && !c.FechaFinReal.HasValue;
            DateTime? inicioProg = ParsearFechaHora(c.FechaCirugia, c.HoraInicio);
            DateTime? finProg = ParsearFechaHora(c.FechaCirugia, c.HoraFin);
            TimeSpan duracionProgramada = TimeSpan.Zero;
            if (inicioProg.HasValue && finProg.HasValue)
            {
                var fProgAdj = finProg.Value < inicioProg.Value ? finProg.Value.AddDays(1) : finProg.Value;
                if (fProgAdj > inicioProg.Value) duracionProgramada = fProgAdj - inicioProg.Value;
            }

            DateTime? inicio = c.FechaInicioReal ?? inicioProg;
            DateTime? fin = c.FechaFinReal ?? finProg;
            TimeSpan duracion = TimeSpan.Zero;
            bool enCursoCir = false;
            string estadoCirugia = "Programada";

            if (!soloProgramada)
            {
                if (inicio.HasValue && fin.HasValue)
                {
                    // Manejar cirugías que cruzan medianoche
                    var fAdj = fin.Value < inicio.Value && c.FechaFinReal is null ? fin.Value.AddDays(1) : fin.Value;
                    if (fAdj >= inicio.Value) duracion = fAdj - inicio.Value;
                }
                else if (c.DuracionMinutos > 0)
                {
                    duracion = TimeSpan.FromMinutes(c.DuracionMinutos);
                }
                else if (inicio.HasValue && !string.Equals(c.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase))
                {
                    duracion = ahora > inicio.Value ? ahora - inicio.Value : TimeSpan.Zero;
                }

                enCursoCir = inicio.HasValue && !fin.HasValue && !string.Equals(c.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase);
                estadoCirugia = enCursoCir ? "En curso" : "Realizada";
            }

            bool iniDistinto = idCirujano > 0 && c.IdUsuarioInicio > 0 && c.IdUsuarioInicio != idCirujano;
            bool finDistinto = idCirujano > 0 && c.IdUsuarioFin > 0 && c.IdUsuarioFin != idCirujano;
            bool intervCir = iniDistinto || finDistinto;

            var nomIni = c.IdUsuarioInicio > 0 ? NombreUsuario(c.IdUsuarioInicio) : string.Empty;
            var rolIni = c.IdUsuarioInicio > 0 ? RolUsuario(c.IdUsuarioInicio) : string.Empty;
            var nomFin = c.IdUsuarioFin > 0 ? NombreUsuario(c.IdUsuarioFin) : string.Empty;
            var rolFin = c.IdUsuarioFin > 0 ? RolUsuario(c.IdUsuarioFin) : string.Empty;

            var detCir = intervCir
                ? $"Cirujano: {nomCirujano}" +
                  (iniDistinto ? $" · Inició: {nomIni} ({rolIni})" : "") +
                  (finDistinto ? $" · Finalizó: {nomFin} ({rolFin})" : "")
                : (c.IdUsuarioInicio > 0 ? $"Iniciada/registrada por {nomIni}" : $"Programada · Cirujano: {nomCirujano}");

            detalleCirugias.Add(new CirugiaRendimientoDto
            {
                IdProtocolo = c.IdProtocolo,
                IdCirugia = c.IdCirugia,
                IdOrden = c.IdOrden,
                Nhcl = c.Nhcl,
                Paciente = c.Paciente,
                Localidad = c.Localidad,
                Procedimiento = c.Procedimiento,
                TipoCirugia = c.TipoCirugia,
                IdCirujanoPrincipal = idCirujano,
                CirujanoPrincipal = nomCirujano,
                Anestesiologo = c.CodAnestesiologo > 0 ? NombreUsuario(c.CodAnestesiologo, c.NomAnestesiologo) : c.NomAnestesiologo,
                IdAnestesiologo = c.CodAnestesiologo,
                Ayudante = c.NomAyudante,
                UsuarioProgramo = c.IdUsuarioProgramo > 0 ? NombreUsuario(c.IdUsuarioProgramo) : string.Empty,
                RolUsuarioProgramo = c.IdUsuarioProgramo > 0 ? RolUsuario(c.IdUsuarioProgramo) : string.Empty,
                IdUsuarioInicio = c.IdUsuarioInicio,
                UsuarioInicio = nomIni,
                RolUsuarioInicio = rolIni,
                IdUsuarioFin = c.IdUsuarioFin,
                UsuarioFin = nomFin,
                RolUsuarioFin = rolFin,
                FechaCirugia = c.FechaCirugia,
                Inicio = inicio,
                Fin = fin,
                Duracion = duracion,
                EnCurso = enCursoCir,
                EsAtipica = !soloProgramada && duracion > TimeSpan.FromHours(8),
                IntervenidaPorTercero = intervCir,
                DetalleAutoria = detCir,
                EstadoCirugia = estadoCirugia,
                SoloProgramada = soloProgramada,
                DuracionProgramada = duracionProgramada
            });

            if (intervCir)
            {
                var idInterv = iniDistinto ? c.IdUsuarioInicio : c.IdUsuarioFin;
                var acc = iniDistinto && finDistinto ? "Inició y finalizó" : (iniDistinto ? "Inició" : "Finalizó");
                intervenciones.Add(new IntervencionTerceroDto
                {
                    Modulo = "Cirugía",
                    IdOrden = c.IdOrden,
                    IdCirugia = c.IdCirugia,
                    Paciente = c.Paciente,
                    Localidad = c.Localidad,
                    ProfesionalAsignado = nomCirujano,
                    UsuarioInterviniente = NombreUsuario(idInterv),
                    RolInterviniente = RolUsuario(idInterv),
                    Accion = acc,
                    FechaEvento = inicio ?? c.FechaCirugia,
                    Duracion = duracion,
                    Detalle = detCir
                });
            }
        }

        // 6b. Cargar tiempos y responsables de Peluquería desde eventos reales (si existe la tabla)
        var pelItems = new List<PeluqueriaTiempoOrdenDto>();
        try
        {
            if (await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_orden', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1)
            {
                var pelRows = (await _db.QueryAsync<(int IdOrden, long FolioEmpresa, string Mascota, string Propietario, string Localidad, int IdResp, string Responsable, int IdUsuarioInicio, int IdUsuarioFinalizo, string Estado, DateTime FechaCreacion, DateTime? FechaInicio, DateTime? FechaPreparando, DateTime? FechaEnServicio, DateTime? FechaInicioBano, DateTime? FechaInicioCorte, DateTime? FechaListoRetiro, DateTime? FechaEntrega, decimal Total, bool Facturado, int VecesDevuelta)>(
                    $"""
                    SELECT
                        o.IdOrden, o.FolioEmpresa,
                        RTRIM(ISNULL(o.MascotaNombre, '')) AS Mascota,
                        RTRIM(ISNULL(o.ClienteNombre, '')) AS Propietario,
                        RTRIM(ISNULL(l.loc_descripcion, '')) AS Localidad,
                        ISNULL(o.IdResponsableAsignado, 0) AS IdResp,
                        RTRIM(ISNULL(u.user_nombre, 'Sin asignar')) AS Responsable,
                        ISNULL(o.IdUsuarioInicio, 0) AS IdUsuarioInicio,
                        ISNULL(o.IdUsuarioFinalizo, 0) AS IdUsuarioFinalizo,
                        o.Estado, o.FechaCreacion, o.FechaInicio,
                        o.FechaPreparando, o.FechaEnServicio, o.FechaInicioBano, o.FechaInicioCorte,
                        o.FechaListoRetiro, o.FechaEntrega, o.Total, o.Facturado,
                        (SELECT COUNT(*) FROM dbo.vt_peluqueria_evento ev WITH (NOLOCK) WHERE ev.IdOrden = o.IdOrden AND ev.TipoEvento = 'DEVUELTA_ESPERA') AS VecesDevuelta
                    FROM dbo.vt_peluqueria_orden o WITH (NOLOCK)
                    LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON CAST(l.loc_id AS int) = o.IdLocalidad
                    LEFT JOIN dbo.vt_usuarios u WITH (NOLOCK) ON u.user_numero = o.IdResponsableAsignado
                    WHERE o.IdEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                      AND o.Estado <> 'CANCELADO'
                      AND o.FechaCreacion >= @Desde AND o.FechaCreacion < DATEADD(day, 1, @Hasta)
                      AND (@IdLocalidad = 0 OR o.IdLocalidad = @IdLocalidad)
                      AND (@IdMedico = 0 OR ISNULL(o.IdResponsableAsignado, 0) = @IdMedico OR ISNULL(o.IdUsuarioInicio, 0) = @IdMedico OR ISNULL(o.IdUsuarioFinalizo, 0) = @IdMedico)
                    ORDER BY o.FechaCreacion DESC;
                    """,
                    new { UsuarioEmpresa = _session.IdUser, Desde = desde.Date, Hasta = hasta.Date, IdLocalidad = idLocalidad ?? 0, IdMedico = idMedico ?? 0 })).ToList();

                var eventosPelPorOrden = new Dictionary<int, List<(int IdOrden, string TipoEvento, string EstadoAnterior, string EstadoNuevo, DateTime FechaEvento)>>();
                if (pelRows.Count > 0 && await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_evento', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1)
                {
                    var idsPel = pelRows.Select(x => x.IdOrden).ToArray();
                    var evsPel = await _db.QueryAsync<(int IdOrden, string TipoEvento, string EstadoAnterior, string EstadoNuevo, DateTime FechaEvento)>(
                        """
                        SELECT IdOrden,
                               ISNULL(TipoEvento, '') AS TipoEvento,
                               ISNULL(EstadoAnterior, '') AS EstadoAnterior,
                               ISNULL(EstadoNuevo, '') AS EstadoNuevo,
                               FechaEvento
                        FROM dbo.vt_peluqueria_evento WITH (NOLOCK)
                        WHERE IdOrden IN @Ids
                        ORDER BY IdOrden, FechaEvento ASC, IdEvento ASC;
                        """,
                        new { Ids = idsPel });
                    foreach (var ev in evsPel)
                    {
                        if (!eventosPelPorOrden.TryGetValue(ev.IdOrden, out var listEv))
                        {
                            listEv = [];
                            eventosPelPorOrden[ev.IdOrden] = listEv;
                        }
                        listEv.Add(ev);
                    }
                }

                pelItems = pelRows.Select(r =>
                {
                    var estadoNorm = PeluqueriaService.NormalizarEstadoOrden(r.Estado);
                    bool enCursoPel = estadoNorm is "EN_ESPERA" or "PREPARANDO" or "EN_SERVICIO";
                    TimeSpan espera = TimeSpan.Zero;
                    TimeSpan preparacion = TimeSpan.Zero;
                    TimeSpan enServicio = TimeSpan.Zero;

                    void AcumularEtapa(string est, TimeSpan delta)
                    {
                        if (delta <= TimeSpan.Zero) return;
                        switch (PeluqueriaService.NormalizarEstadoOrden(est))
                        {
                            case "EN_ESPERA": espera += delta; break;
                            case "PREPARANDO": preparacion += delta; break;
                            case "EN_SERVICIO": enServicio += delta; break;
                        }
                    }

                    var transiciones = eventosPelPorOrden.TryGetValue(r.IdOrden, out var listaEvs)
                        ? listaEvs.Where(e => e.TipoEvento is "CAMBIO_ESTADO" or "DEVUELTA_ESPERA").ToList()
                        : [];

                    if (transiciones.Count > 0)
                    {
                        var estadoActual = "EN_ESPERA";
                        var marcaActual = r.FechaCreacion;
                        foreach (var ev in transiciones)
                        {
                            var delta = ev.FechaEvento > marcaActual ? ev.FechaEvento - marcaActual : TimeSpan.Zero;
                            AcumularEtapa(estadoActual, delta);
                            estadoActual = PeluqueriaService.NormalizarEstadoOrden(ev.EstadoNuevo);
                            if (ev.FechaEvento > marcaActual) marcaActual = ev.FechaEvento;
                        }
                        if (enCursoPel && ahora > marcaActual)
                            AcumularEtapa(estadoActual, ahora - marcaActual);
                    }
                    else
                    {
                        var finTrabajo = r.FechaListoRetiro ?? r.FechaEntrega;
                        var iniServ = r.FechaEnServicio ?? r.FechaInicioBano ?? r.FechaInicioCorte;
                        var iniTrabajo = r.FechaInicio ?? r.FechaPreparando ?? iniServ;
                        if (iniTrabajo.HasValue && iniTrabajo.Value > r.FechaCreacion)
                            espera = iniTrabajo.Value - r.FechaCreacion;
                        else if (enCursoPel && estadoNorm == "EN_ESPERA" && ahora > r.FechaCreacion)
                            espera = ahora - r.FechaCreacion;

                        if (r.FechaPreparando.HasValue)
                        {
                            var fPrep = iniServ ?? finTrabajo ?? (enCursoPel && estadoNorm == "PREPARANDO" ? ahora : (DateTime?)null);
                            if (fPrep.HasValue && fPrep.Value > r.FechaPreparando.Value)
                                preparacion = fPrep.Value - r.FechaPreparando.Value;
                        }
                        if (iniServ.HasValue)
                        {
                            var fServ = finTrabajo ?? (enCursoPel && estadoNorm == "EN_SERVICIO" ? ahora : (DateTime?)null);
                            if (fServ.HasValue && fServ.Value > iniServ.Value)
                                enServicio = fServ.Value - iniServ.Value;
                        }
                    }

                    var totalAtencion = preparacion + enServicio;
                    if (totalAtencion == TimeSpan.Zero && !enCursoPel)
                    {
                        var finTrabajoFb = r.FechaListoRetiro ?? r.FechaEntrega;
                        var iniTrabajoFb = r.FechaInicio ?? r.FechaPreparando ?? r.FechaEnServicio ?? r.FechaInicioBano ?? r.FechaInicioCorte;
                        if (iniTrabajoFb.HasValue && finTrabajoFb.HasValue && finTrabajoFb.Value > iniTrabajoFb.Value)
                            totalAtencion = finTrabajoFb.Value - iniTrabajoFb.Value;
                    }

                    var idAtendio = r.IdUsuarioInicio > 0 ? r.IdUsuarioInicio : r.IdUsuarioFinalizo;
                    var nomAtendio = idAtendio > 0 ? NombreUsuario(idAtendio) : string.Empty;

                    return new PeluqueriaTiempoOrdenDto
                    {
                        IdOrden = r.IdOrden,
                        FolioEmpresa = r.FolioEmpresa,
                        Mascota = r.Mascota,
                        Propietario = r.Propietario,
                        Localidad = r.Localidad,
                        IdResponsable = r.IdResp,
                        Responsable = string.IsNullOrWhiteSpace(r.Responsable) ? "Sin asignar" : r.Responsable,
                        IdUsuarioAtendio = idAtendio,
                        UsuarioAtendio = nomAtendio,
                        Estado = r.Estado,
                        EnCurso = enCursoPel,
                        FechaCreacion = r.FechaCreacion,
                        TiempoEspera = espera,
                        TiempoPreparacion = preparacion,
                        TiempoEnServicio = enServicio,
                        TiempoTotal = totalAtencion,
                        TiempoTotalConEspera = espera + preparacion + enServicio,
                        VecesDevuelta = r.VecesDevuelta,
                        Total = r.Total,
                        Facturado = r.Facturado
                    };
                }).ToList();
            }
        }
        catch { }

        // 7. Construir resumen extenso por profesional (médicos, auxiliares, peluqueros y admins con actividad)
        var todosEventosLista = eventosPorOrden.Values.SelectMany(x => x).ToList();
        var idsActivos = new HashSet<int>();
        foreach (var o in rows)
        {
            if (o.IdMedicoAsignado > 0) idsActivos.Add(o.IdMedicoAsignado);
            if (o.IdEnfermero > 0) idsActivos.Add(o.IdEnfermero);
            if (o.IdUsuarioAbrioConsulta > 0) idsActivos.Add(o.IdUsuarioAbrioConsulta);
            if (o.IdUsuarioCerroConsultaMarca > 0) idsActivos.Add(o.IdUsuarioCerroConsultaMarca);
            if (o.IdUsuarioSoapFin > 0) idsActivos.Add(o.IdUsuarioSoapFin);
            if (o.IdUsuarioFicha > 0) idsActivos.Add(o.IdUsuarioFicha);
            if (o.IdUsuarioCreoFicha > 0) idsActivos.Add(o.IdUsuarioCreoFicha);
            if (o.IdUsuarioAbrioTriaje > 0) idsActivos.Add(o.IdUsuarioAbrioTriaje);
            if (o.IdUsuarioCerroTriaje > 0) idsActivos.Add(o.IdUsuarioCerroTriaje);
            if (o.IdUsuarioTomoProc > 0) idsActivos.Add(o.IdUsuarioTomoProc);
            if (o.IdUsuarioCreoOrden > 0) idsActivos.Add(o.IdUsuarioCreoOrden);
            if (o.IdUsuarioIngresoHosp > 0) idsActivos.Add(o.IdUsuarioIngresoHosp);
            if (o.IdUsuarioAlta > 0) idsActivos.Add(o.IdUsuarioAlta);
        }
        foreach (var c in detalleCirugias)
        {
            if (c.IdCirujanoPrincipal > 0) idsActivos.Add(c.IdCirujanoPrincipal);
            if (c.IdAnestesiologo > 0) idsActivos.Add(c.IdAnestesiologo);
            if (c.IdUsuarioInicio > 0) idsActivos.Add(c.IdUsuarioInicio);
            if (c.IdUsuarioFin > 0) idsActivos.Add(c.IdUsuarioFin);
        }
        foreach (var pel in pelItems)
        {
            if (pel.IdResponsable > 0) idsActivos.Add(pel.IdResponsable);
            if (pel.IdUsuarioAtendio > 0) idsActivos.Add(pel.IdUsuarioAtendio);
        }
        foreach (var ev in todosEventosLista)
        {
            if (ev.IdUsuario > 0) idsActivos.Add(ev.IdUsuario);
        }
        foreach (var kv in citasPorUsuario.Keys) idsActivos.Add(kv);

        var rendimientoMedicos = new List<RendimientoProfesionalExtensoDto>();
        foreach (var idUser in idsActivos)
        {
            if (idMedico.HasValue && idMedico.Value > 0 && idUser != idMedico.Value) continue;
            var info = BuscarUsuario(idUser);
            if (info is null) continue;

            var anamAsignadas = detalleAnamnesis.Where(a => a.IdMedicoAsignado == idUser).ToList();
            var anamPropias = anamAsignadas.Where(a => a.TipoAutoria == "Propia").ToList();
            var anamPropiasSinAtipicas = anamPropias.Where(a => !a.EsAtipica).ToList();
            var anamIntervenidas = anamAsignadas.Where(a => a.TipoAutoria is "AbiertaPorTercero" or "CerradaPorTercero" or "AtendidaPorTercero").ToList();
            var anamDeOtros = detalleAnamnesis.Where(a => a.IdMedicoAsignado != idUser && (a.IdUsuarioAbrio == idUser || a.IdUsuarioCerro == idUser)).ToList();
            var anamEjecutadas = detalleAnamnesis.Where(a => a.IdUsuarioAbrio == idUser || a.IdUsuarioCerro == idUser || (a.TipoAutoria == "Propia" && a.IdMedicoAsignado == idUser)).ToList();
            var anamEjecutadasSinAtipicas = anamEjecutadas.Where(a => !a.EsAtipica).ToList();

            var cirPrincipal = detalleCirugias.Where(c => c.IdCirujanoPrincipal == idUser).ToList();
            var cirTiempos = cirPrincipal.Where(c => !c.SoloProgramada && c.Duracion > TimeSpan.Zero).Select(c => c.Duracion).ToList();
            var cirAnest = detalleCirugias.Count(c => c.IdAnestesiologo == idUser);
            var cirInterv = cirPrincipal.Count(c => c.IntervenidaPorTercero);

            var procsAtendidos = detalleProcedimientos.Where(p =>
            {
                var idRespEfectivo = p.IdUsuarioTomo > 0 ? p.IdUsuarioTomo : (p.IdUsuarioCerro > 0 ? p.IdUsuarioCerro : p.IdResponsableAsignado);
                return idRespEfectivo == idUser;
            }).ToList();
            var procsTiempos = procsAtendidos.Where(p => p.Duracion > TimeSpan.Zero).Select(p => p.Duracion).ToList();

            var triajesOrdenes = rows.Where(r =>
            {
                if (r.EsProcedimiento) return false;
                var finTri = CompensarFechaRelativa(r.InicioTriaje, r.FinTriaje);
                bool usuarioMatch = r.IdUsuarioCerroTriaje == idUser || (r.IdUsuarioCerroTriaje == 0 && r.IdUsuarioAbrioTriaje == idUser);
                return usuarioMatch && finTri.HasValue;
            }).ToList();
            var triajeTiempos = triajesOrdenes
                .Select(t =>
                {
                    var finTri = CompensarFechaRelativa(t.InicioTriaje, t.FinTriaje);
                    return t.InicioTriaje.HasValue && finTri.HasValue && finTri.Value >= t.InicioTriaje.Value
                        ? finTri.Value - t.InicioTriaje.Value
                        : TimeSpan.Zero;
                })
                .Where(d => d > TimeSpan.Zero)
                .ToList();
            var triajesEnCurso = rows.Count(r =>
            {
                if (r.EsProcedimiento || !r.InicioTriaje.HasValue) return false;
                var finTri = CompensarFechaRelativa(r.InicioTriaje, r.FinTriaje);
                return !finTri.HasValue && !string.Equals(r.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase) && r.IdUsuarioAbrioTriaje == idUser;
            });

            var pelUser = pelItems.Where(p => p.IdResponsable == idUser || p.IdUsuarioAtendio == idUser).ToList();
            var pelTiempos = pelUser.Where(p => p.TiempoTotal > TimeSpan.Zero).Select(p => p.TiempoTotal).ToList();

            var citasCreadas = citasPorUsuario.TryGetValue(idUser, out var cc) ? cc : 0;
            var ordenesCreadas = rows.Count(r => r.IdUsuarioCreoOrden == idUser);
            var aperturasBit = todosEventosLista.Count(e => e.Tipo == "Apertura" && e.IdUsuario == idUser);
            var vecesAbrio = Math.Max(aperturasBit, anamEjecutadas.Count);
            var vecesDevolvio = devolucionesGlobales.Count(d => d.IdUsuario == idUser);

            // Omitir usuarios sin ninguna actividad clínica, de peluquería ni administrativa
            if (anamAsignadas.Count == 0 && anamEjecutadas.Count == 0 && cirPrincipal.Count == 0 && cirAnest == 0 && procsAtendidos.Count == 0 && triajesOrdenes.Count == 0 && triajesEnCurso == 0 && pelUser.Count == 0 && citasCreadas == 0 && ordenesCreadas == 0 && vecesDevolvio == 0)
                continue;

            var tiemposPropios = anamPropias.Select(a => a.DuracionReal).Where(d => d > TimeSpan.Zero).ToList();
            var tiemposPropiosLimpios = anamPropiasSinAtipicas.Select(a => a.DuracionReal).Where(d => d > TimeSpan.Zero).ToList();
            var tiemposResp = anamPropias.Select(a => a.TiempoEsperaAntesDeAbrir).Where(d => d > TimeSpan.Zero).ToList();

            var tiemposEjec = anamEjecutadas.Select(a => a.DuracionReal).Where(d => d > TimeSpan.Zero).ToList();
            var tiemposEjecLimpios = anamEjecutadasSinAtipicas.Select(a => a.DuracionReal).Where(d => d > TimeSpan.Zero).ToList();
            var tiemposRespEjec = anamEjecutadas.Select(a => a.TiempoEsperaAntesDeAbrir).Where(d => d > TimeSpan.Zero).ToList();

            rendimientoMedicos.Add(new RendimientoProfesionalExtensoDto
            {
                IdUsuario = idUser,
                Profesional = info.Nombre,
                Rol = info.Rol,
                Especialidad = string.IsNullOrWhiteSpace(info.Especialidad) ? "General" : info.Especialidad,
                EsAdmin = EsAdminUsuario(idUser),
                AnamnesisAsignadas = anamAsignadas.Count,
                AnamnesisPropias = anamPropias.Count,
                AnamnesisIntervenidasPorTercero = anamIntervenidas.Count,
                AnamnesisDeOtrosAtendidas = anamDeOtros.Count,
                AnamnesisEjecutadas = anamEjecutadas.Count,
                AnamnesisAtipicas = anamPropias.Count(a => a.EsAtipica),
                PromedioAnamnesisPropia = Promedio(tiemposPropios),
                PromedioAnamnesisSinAtipicas = Promedio(tiemposPropiosLimpios),
                PromedioAnamnesisEjecutada = Promedio(tiemposEjec),
                PromedioAnamnesisEjecutadaSinAtipicas = Promedio(tiemposEjecLimpios),
                MedianaAnamnesisPropia = Mediana(tiemposPropios),
                MedianaAnamnesisEjecutada = Mediana(tiemposEjec),
                MinAnamnesisPropia = tiemposPropios.Count > 0 ? tiemposPropios.Min() : TimeSpan.Zero,
                MaxAnamnesisPropia = tiemposPropios.Count > 0 ? tiemposPropios.Max() : TimeSpan.Zero,
                PromedioRespuestaApertura = Promedio(tiemposResp),
                PromedioRespuestaAperturaEjecutada = Promedio(tiemposRespEjec),
                VecesAbrioConsultas = vecesAbrio,
                VecesDevolvioAEspera = vecesDevolvio,
                CirugiasComoPrincipal = cirPrincipal.Count,
                CirugiasComoAnestesiologo = cirAnest,
                CirugiasIntervenidasPorTercero = cirInterv,
                PromedioCirugia = Promedio(cirTiempos),
                MedianaCirugia = Mediana(cirTiempos),
                MinCirugia = cirTiempos.Count > 0 ? cirTiempos.Min() : TimeSpan.Zero,
                MaxCirugia = cirTiempos.Count > 0 ? cirTiempos.Max() : TimeSpan.Zero,
                TiempoTotalQuirofano = TimeSpan.FromTicks(cirTiempos.Sum(t => t.Ticks)),
                ProcedimientosAtendidos = procsAtendidos.Count,
                PromedioProcedimiento = Promedio(procsTiempos),
                TriajesRealizados = triajesOrdenes.Count,
                TriajesEnCurso = triajesEnCurso,
                PromedioTriaje = Promedio(triajeTiempos),
                PeluqueriasAtendidas = pelUser.Count,
                PromedioPeluqueria = Promedio(pelTiempos),
                CitasCreadas = citasCreadas,
                OrdenesCreadas = ordenesCreadas
            });
        }

        rendimientoMedicos = rendimientoMedicos
            .OrderByDescending(x => x.AnamnesisEjecutadas + x.CirugiasComoPrincipal + x.ProcedimientosAtendidos + x.TriajesRealizados + x.PeluqueriasAtendidas + x.VecesDevolvioAEspera)
            .ThenBy(x => x.Profesional)
            .ToList();

        // 8. Poblar resultado global y compatibilidad con ResumenEtapas / ResumenProfesionales
        resultado.Ordenes = ordenes;
        resultado.TotalOrdenes = ordenes.Count;
        resultado.OrdenesEnCurso = ordenes.Count(o => o.EnCurso);
        resultado.OrdenesFinalizadas = resultado.TotalOrdenes - resultado.OrdenesEnCurso;
        resultado.PromedioTotal = Promedio(ordenes.Select(o => o.TiempoTotal).Where(t => t > TimeSpan.Zero));

        resultado.DetalleAnamnesis = detalleAnamnesis.OrderByDescending(x => x.InicioApertura ?? x.FechaOrden).ToList();
        resultado.DetalleCirugias = detalleCirugias.OrderByDescending(x => x.Inicio ?? x.FechaCirugia).ToList();
        resultado.DetalleProcedimientos = detalleProcedimientos.OrderByDescending(x => x.Inicio ?? x.FechaOrden).ToList();
        resultado.IntervencionesTerceros = intervenciones.OrderByDescending(x => x.FechaEvento).ToList();
        resultado.DevolucionesAEspera = devolucionesGlobales.OrderByDescending(x => x.Fecha).ToList();
        resultado.TotalDevolucionesAEspera = devolucionesGlobales.Count;
        resultado.RendimientoMedicos = rendimientoMedicos;

        var todasPropiasConAtip = detalleAnamnesis.Where(a => a.TipoAutoria == "Propia" && a.DuracionReal > TimeSpan.Zero).Select(a => a.DuracionReal).ToList();
        var todasPropiasSinAtip = detalleAnamnesis.Where(a => a.TipoAutoria == "Propia" && !a.EsAtipica && a.DuracionReal > TimeSpan.Zero).Select(a => a.DuracionReal).ToList();
        var todasAtendidasConAtip = detalleAnamnesis.Where(a => a.DuracionReal > TimeSpan.Zero).Select(a => a.DuracionReal).ToList();
        var todasAtendidasSinAtip = detalleAnamnesis.Where(a => !a.EsAtipica && a.DuracionReal > TimeSpan.Zero).Select(a => a.DuracionReal).ToList();

        resultado.TotalAnamnesisAtendidas = detalleAnamnesis.Count;
        resultado.TotalAnamnesisPropias = detalleAnamnesis.Count(a => a.TipoAutoria == "Propia");
        resultado.TotalAnamnesisPorTerceros = detalleAnamnesis.Count(a => a.TipoAutoria is "AbiertaPorTercero" or "CerradaPorTercero" or "AtendidaPorTercero");
        resultado.PromedioGlobalAnamnesis = Promedio(todasAtendidasSinAtip);
        resultado.MedianaGlobalAnamnesis = Mediana(todasAtendidasSinAtip);
        resultado.PromedioGlobalAnamnesisConAtipicas = Promedio(todasAtendidasConAtip);
        resultado.MedianaGlobalAnamnesisConAtipicas = Mediana(todasAtendidasConAtip);
        resultado.PromedioGlobalAnamnesisPropia = Promedio(todasPropiasSinAtip);
        resultado.PromedioGlobalAnamnesisPropiaConAtipicas = Promedio(todasPropiasConAtip);
        resultado.MedianaGlobalAnamnesisPropia = Mediana(todasPropiasSinAtip);

        resultado.TotalCirugiasIndividuales = detalleCirugias.Count;
        resultado.TotalCirugiasRealizadas = detalleCirugias.Count(c => !c.SoloProgramada);
        resultado.TotalCirugiasProgramadas = detalleCirugias.Count(c => c.SoloProgramada);
        resultado.PromedioGlobalCirugia = Promedio(detalleCirugias.Where(c => !c.SoloProgramada && c.Duracion > TimeSpan.Zero).Select(c => c.Duracion));
        resultado.TotalProcedimientos = detalleProcedimientos.Count;
        resultado.TotalIntervencionesTerceros = intervenciones.Count;

        // 8b. Resumen de Peluquería
        resultado.OrdenesPeluqueria = pelItems;
        resultado.PromedioEsperaPeluqueria = Promedio(pelItems.Select(x => x.TiempoEspera).Where(t => t > TimeSpan.Zero));
        resultado.PromedioPreparacionPeluqueria = Promedio(pelItems.Select(x => x.TiempoPreparacion).Where(t => t > TimeSpan.Zero));
        resultado.PromedioServicioPeluqueria = Promedio(pelItems.Select(x => x.TiempoEnServicio).Where(t => t > TimeSpan.Zero));
        resultado.PromedioTotalPeluqueria = Promedio(pelItems.Select(x => x.TiempoTotal).Where(t => t > TimeSpan.Zero));
        resultado.RendimientoPeluqueria = pelItems
            .GroupBy(x => string.IsNullOrWhiteSpace(x.Responsable) ? "Sin asignar" : x.Responsable)
            .Select(g => new PeluqueriaRendimientoProfesionalDto
            {
                Profesional = g.Key,
                Ordenes = g.Count(),
                Finalizadas = g.Count(x => x.Estado is "LISTO_RETIRO" or "ENTREGADO"),
                PromedioTotal = Promedio(g.Select(x => x.TiempoTotal).Where(t => t > TimeSpan.Zero)),
                VecesDevuelta = g.Sum(x => x.VecesDevuelta),
                MontoTotal = g.Sum(x => x.Total)
            })
            .OrderByDescending(x => x.Ordenes).ToList();

        var todasEtapas = ordenes.SelectMany(o => o.Etapas).Where(e => e.Duracion > TimeSpan.Zero).ToList();
        var totalAcumuladoTicks = todasEtapas.Sum(e => e.Duracion.Ticks);
        var seccionesFlujo = new[]
        {
            "En espera",
            "En triaje",
            "En espera de consulta",
            "En consulta",
            "Para cirugía",
            "Pre-cirugía",
            "En cirugía",
            "En recuperación",
            "Para hospitalización",
            "En hospitalización 24h",
            "Pre-alta / Alta",
            "Finalizado"
        };

        var porEtapa = todasEtapas.GroupBy(e => e.Etapa).ToDictionary(g => g.Key, g => g.ToList());
        var ordenesFinalizadas = ordenes.Where(o => !o.EnCurso).ToList();

        resultado.ResumenEtapas = seccionesFlujo
            .Select(sec =>
            {
                if (sec == "Finalizado")
                {
                    var promFin = Promedio(ordenesFinalizadas.Select(o => o.TiempoTotal));
                    return new ResumenEtapaDto
                    {
                        Etapa = sec,
                        CantidadOrdenes = ordenesFinalizadas.Count,
                        OrdenesEnCurso = 0,
                        Promedio = promFin,
                        Maximo = ordenesFinalizadas.Count > 0 ? ordenesFinalizadas.Max(o => o.TiempoTotal) : TimeSpan.Zero,
                        Minimo = ordenesFinalizadas.Count > 0 ? ordenesFinalizadas.Min(o => o.TiempoTotal) : TimeSpan.Zero,
                        Acumulado = TimeSpan.FromTicks(ordenesFinalizadas.Sum(o => o.TiempoTotal.Ticks)),
                        PorcentajeDelTotal = 0
                    };
                }

                if (!porEtapa.TryGetValue(sec, out var items) || items.Count == 0)
                    return new ResumenEtapaDto { Etapa = sec };

                var ticksSum = items.Sum(x => x.Duracion.Ticks);
                return new ResumenEtapaDto
                {
                    Etapa = sec,
                    CantidadOrdenes = items.Count,
                    OrdenesEnCurso = items.Count(x => x.EnCurso),
                    Promedio = Promedio(items.Select(x => x.Duracion)),
                    Maximo = items.Max(x => x.Duracion),
                    Minimo = items.Min(x => x.Duracion),
                    Acumulado = TimeSpan.FromTicks(ticksSum),
                    PorcentajeDelTotal = totalAcumuladoTicks > 0 ? Math.Round(ticksSum * 100.0 / totalAcumuladoTicks, 1) : 0
                };
            })
            .ToList();

        var cuello = resultado.ResumenEtapas
            .Where(x => x.Etapa != "Finalizado" && x.CantidadOrdenes > 0)
            .OrderByDescending(x => x.Promedio)
            .FirstOrDefault();
        if (cuello is not null)
        {
            resultado.CuelloDeBotella = cuello.Etapa;
            resultado.PromedioCuelloDeBotella = cuello.Promedio;
        }

        resultado.ResumenProfesionales = ordenes
            .Where(o => !string.IsNullOrWhiteSpace(o.Medico) && o.Medico != "Sin asignar")
            .GroupBy(o => o.Medico)
            .Select(g =>
            {
                var tiemposConsulta = g
                    .Select(o => o.Etapas.FirstOrDefault(e => e.Etapa == "En consulta")?.Duracion ?? TimeSpan.Zero)
                    .Where(d => d > TimeSpan.Zero)
                    .ToList();
                return new ResumenProfesionalDto
                {
                    Profesional = g.Key,
                    Especialidad = g.Select(x => x.Especialidad).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e)) ?? "General",
                    OrdenesAtendidas = g.Count(),
                    OrdenesFinalizadas = g.Count(x => !x.EnCurso),
                    PromedioAtencion = Promedio(tiemposConsulta),
                    PromedioTotalOrden = Promedio(g.Select(x => x.TiempoTotal)),
                    MaximoAtencion = tiemposConsulta.Count > 0 ? tiemposConsulta.Max() : TimeSpan.Zero
                };
            })
            .OrderByDescending(x => x.OrdenesAtendidas)
            .ThenByDescending(x => x.PromedioAtencion)
            .ToList();

        var topProf = resultado.ResumenProfesionales.FirstOrDefault();
        if (topProf is not null)
        {
            resultado.ProfesionalDestacado = topProf.Profesional;
            resultado.OrdenesProfesionalDestacado = topProf.OrdenesAtendidas;
        }

        return resultado;
    }

    private static DateTime? CompensarFechaRelativa(DateTime? referencia, DateTime? candidato)
    {
        if (!candidato.HasValue) return null;
        if (referencia.HasValue)
        {
            var diffMin = (candidato.Value - referencia.Value).TotalMinutes;
            if (diffMin >= -190 && diffMin <= -1)
                return candidato.Value.AddHours(3);
        }
        return candidato.Value;
    }

    private static DateTime? ResolverFinConsultaConCompensacion(OrdenTiempoRaw r)
    {
        if (r.FinConsultaMarca.HasValue) return r.FinConsultaMarca.Value;

        // Fallback para órdenes históricas: detectar desfase de GETDATE() (UTC-8 vs UTC-5 = -180 min)
        var candidato = r.SoapFinFecha ?? r.MedFechaModifica ?? r.MedFecha ?? (r.EstadoOrden == "T" ? r.FechaFinOrden : null);
        return CompensarFechaRelativa(r.InicioConsulta, candidato);
    }

    private static DateTime? ParsearFechaHora(DateTime? fecha, string? hora)
    {
        if (!fecha.HasValue || string.IsNullOrWhiteSpace(hora)) return null;
        if (TimeSpan.TryParse(hora.Trim(), out var ts))
            return fecha.Value.Date.Add(ts);
        return null;
    }

    private static TimeSpan Promedio(IEnumerable<TimeSpan> tiempos)
    {
        var list = tiempos.Where(t => t > TimeSpan.Zero).ToList();
        return list.Count == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)list.Average(t => t.Ticks));
    }

    private static TimeSpan Mediana(IEnumerable<TimeSpan> tiempos)
    {
        var list = tiempos.Where(t => t > TimeSpan.Zero).OrderBy(t => t.Ticks).ToList();
        if (list.Count == 0) return TimeSpan.Zero;
        int mid = list.Count / 2;
        return list.Count % 2 == 1
            ? list[mid]
            : TimeSpan.FromTicks((list[mid - 1].Ticks + list[mid].Ticks) / 2);
    }

    private static List<EtapaTiempoItemDto> ConstruirEtapas(OrdenTiempoRaw r, DateTime? finTriajeEfectivo, DateTime? finConsultaEfectivo, DateTime ahora)
    {
        var lista = new List<EtapaTiempoItemDto>();
        var finalizada = string.Equals(r.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase) || r.FechaFinOrden.HasValue;
        var limiteAbierto = r.FechaFinOrden ?? ahora;

        void Agregar(string nombre, DateTime? ini, DateTime? fin, string responsable = "")
        {
            if (!ini.HasValue) return;
            var finEfectivo = fin ?? (finalizada ? limiteAbierto : ahora);
            if (finEfectivo < ini.Value) finEfectivo = ini.Value;
            lista.Add(new EtapaTiempoItemDto
            {
                Etapa = nombre,
                Inicio = ini,
                Fin = fin,
                Duracion = finEfectivo - ini.Value,
                EnCurso = !fin.HasValue && !finalizada,
                Responsable = responsable
            });
        }

        var medico = !string.IsNullOrWhiteSpace(r.Medico) ? r.Medico : r.Enfermero;

        // 1. En espera (creación -> inicio triaje o inicio consulta)
        var primerPaso = r.InicioTriaje ?? r.InicioConsulta ?? finConsultaEfectivo ?? r.FechaIngresoHosp;
        Agregar("En espera", r.FechaCreacion, primerPaso);

        // 2. En triaje
        if (r.InicioTriaje.HasValue)
            Agregar("En triaje", r.InicioTriaje, finTriajeEfectivo ?? r.InicioConsulta ?? finConsultaEfectivo, r.Enfermero);

        // 3. En espera de consulta (fin triaje -> inicio consulta)
        if (finTriajeEfectivo.HasValue)
            Agregar("En espera de consulta", finTriajeEfectivo, r.InicioConsulta ?? finConsultaEfectivo);

        // 4. En consulta (SOLO si existe apertura real en Anamnesis)
        if (r.InicioConsulta.HasValue)
            Agregar("En consulta", r.InicioConsulta, finConsultaEfectivo ?? r.FechaIngresoHosp, medico);

        // 5 / 8. Para cirugía / Para hospitalización (fin consulta -> ingreso hosp)
        if ((r.RequiereHospitalizacion || r.RequiereCirugia || r.FechaIngresoHosp.HasValue) && (finConsultaEfectivo ?? r.InicioConsulta).HasValue)
        {
            var iniEsperaIng = finConsultaEfectivo ?? r.InicioConsulta;
            if (r.FechaIngresoHosp.HasValue || (!finalizada && r.EtapaSistema is not "Consulta" and not "Triaje"))
            {
                var etiquetaDestino = r.RequiereCirugia && !r.RequiereHospitalizacion
                    ? "Para cirugía"
                    : "Para hospitalización";
                Agregar(etiquetaDestino, iniEsperaIng, r.FechaIngresoHosp);
            }
        }

        // 6. Pre-cirugía (ingreso hosp -> inicio cirugía)
        if (r.FechaIngresoHosp.HasValue && (r.InicioCirugia.HasValue || r.RequiereCirugia))
            Agregar("Pre-cirugía", r.FechaIngresoHosp, r.InicioCirugia, r.Cirujano);

        // 7. En cirugía
        if (r.InicioCirugia.HasValue)
            Agregar("En cirugía", r.InicioCirugia, r.FinCirugia ?? r.InicioRecuperacion ?? r.FechaAlta, !string.IsNullOrWhiteSpace(r.Cirujano) ? r.Cirujano : medico);

        // 8. En recuperación (postoperatorio)
        if (r.InicioRecuperacion.HasValue)
            Agregar("En recuperación", r.InicioRecuperacion, r.FinRecuperacion ?? r.FechaAlta ?? r.FechaFinOrden, medico);

        // 9. En hospitalización 24h
        var iniHosp = r.FinRecuperacion ?? r.FinCirugia ?? r.FechaIngresoHosp;
        if (iniHosp.HasValue && (r.RequiereHospitalizacion || r.FechaIngresoHosp.HasValue))
        {
            var finHosp = r.FechaAlta ?? r.FechaFinOrden ?? (r.CierreHospi ? iniHosp : null);
            Agregar("En hospitalización 24h", iniHosp, finHosp, medico);
        }

        // 10. Pre-alta / Alta
        if (r.FechaAlta.HasValue)
            Agregar("Pre-alta / Alta", r.FechaAlta, r.FechaFinOrden);

        return lista;
    }

    private static string ResolverSeccionActual(OrdenTiempoRaw r, List<EtapaTiempoItemDto> etapas, bool enCurso)
    {
        if (!enCurso) return "Finalizado";
        var activa = etapas.LastOrDefault(e => e.EnCurso);
        if (activa is not null) return activa.Etapa;
        return string.IsNullOrWhiteSpace(r.EtapaSistema) ? "En espera" : r.EtapaSistema;
    }
}
