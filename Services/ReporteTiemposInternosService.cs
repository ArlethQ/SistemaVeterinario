using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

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
    public DateTime? FechaCreacion { get; set; }
    public DateTime? FechaFin { get; set; }
    public TimeSpan TiempoTotal { get; set; }
    public string EtapaMayorDemora { get; set; } = "—";
    public TimeSpan DuracionMayorDemora { get; set; }
    public List<EtapaTiempoItemDto> Etapas { get; set; } = [];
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
}

public sealed class ReporteTiemposInternosService : IReporteTiemposInternosService
{
    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly IAuthService _auth;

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
            SELECT DISTINCT u.user_numero AS Id, RTRIM(u.user_nombre) AS Descripcion
            FROM dbo.vt_usuarios u
            WHERE u.user_estado = 'A'
              AND u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
              AND u.user_tipouser_numero IN (2, 3)
            ORDER BY Descripcion;";
        return (await _db.QueryAsync<CatalogoItemGenericoDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
    }

    private sealed class OrdenTiempoRaw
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
        public bool EsProcedimiento { get; set; }
        public bool RequiereHospitalizacion { get; set; }
        public bool RequiereCirugia { get; set; }
        public bool CierreHospi { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public DateTime? InicioTriaje { get; set; }
        public DateTime? FinTriaje { get; set; }
        public DateTime? InicioConsulta { get; set; }
        public DateTime? FinConsulta { get; set; }
        public DateTime? FechaIngresoHosp { get; set; }
        public DateTime? InicioCirugia { get; set; }
        public DateTime? FinCirugia { get; set; }
        public DateTime? InicioRecuperacion { get; set; }
        public DateTime? FinRecuperacion { get; set; }
        public DateTime? FechaAlta { get; set; }
        public DateTime? FechaFinOrden { get; set; }
    }

    public async Task<ReporteTiemposResultadoDto> ObtenerReporteAsync(DateTime desde, DateTime hasta, int? idLocalidad = null, int? idMedico = null)
    {
        var resultado = new ReporteTiemposResultadoDto();
        if (!_session.IsAuthenticated) return resultado;

        var fechaIni = desde.Date;
        var fechaFinExclusiva = hasta.Date.AddDays(1);

        string sql = $@"
            SELECT TOP (600)
                o.ordenAten_id AS IdOrden,
                ISNULL(o.ordenAten_nhcl, 0) AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, 'Paciente')) AS Paciente,
                RTRIM(ISNULL(esp.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(CONCAT(ISNULL(c.pa_nombres, ''), ' ', ISNULL(c.pa_apellidos, '')))), ''), ISNULL(o.ordenAten_nombre, ''))) AS Propietario,
                RTRIM(ISNULL(loc.loc_descripcion, '')) AS Localidad,
                RTRIM(ISNULL(med.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(es.es_descripcion, 'General')) AS Especialidad,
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
                (SELECT MIN(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK) WHERE v.vit_detalle = CONCAT('Inicio de triaje Orden #', o.ordenAten_id)) AS InicioTriaje,
                (SELECT MIN(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK) WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id)) AS FinTriaje,
                (SELECT MIN(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK) WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', o.ordenAten_id)) AS InicioConsulta,
                COALESCE(fm.med_fecha, CASE WHEN o.ordenAten_estado = 'T' THEN o.ordenAten_fechaProcesado END) AS FinConsulta,
                hosp.FechaIngresoHosp,
                prot.InicioCirugia,
                prot.FinCirugia,
                o.ordenAten_fechaInicioRecuperacion AS InicioRecuperacion,
                o.ordenAten_fechaFinRecuperacion AS FinRecuperacion,
                alta.FechaAlta,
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
                SELECT TOP (1) f.med_fecha, f.med_requiereHospitalizacion, f.med_pregunta
                FROM dbo.vt_fichamedica f WITH (NOLOCK)
                WHERE f.med_orden = o.ordenAten_id
                ORDER BY f.sec DESC
            ) fm
            OUTER APPLY (
                SELECT COALESCE(
                    (SELECT TOP (1) i.fechaIngreso
                     FROM dbo.hvt_ingresoHospitalizacion i WITH (NOLOCK)
                     WHERE i.idOrden = o.ordenAten_id AND ISNULL(i.estado, 'A') = 'A'
                     ORDER BY i.id ASC),
                    (SELECT MIN(b1.fecha) FROM dbo.hvt_bloque1ficha b1 WITH (NOLOCK) WHERE b1.idorden = o.ordenAten_id),
                    (SELECT MIN(bm.fecha) FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id)
                ) AS FechaIngresoHosp
            ) hosp
            OUTER APPLY (
                SELECT TOP (1)
                    TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaInicio)), '')) AS datetime) AS InicioCirugia,
                    TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaFin)), '')) AS datetime) AS FinCirugia,
                    TRY_CAST(qp.principal AS INT) AS IdCirujano
                FROM dbo.qvt_Protocolo qp WITH (NOLOCK)
                WHERE qp.idOrden = o.ordenAten_id
                ORDER BY qp.id DESC
            ) prot
            LEFT JOIN dbo.vt_usuarios cirU WITH (NOLOCK) ON cirU.user_numero = prot.IdCirujano
            OUTER APPLY (
                SELECT TOP (1) fa.fecha_ing AS FechaAlta
                FROM dbo.qvt_formulario_alta fa WITH (NOLOCK)
                WHERE fa.idOrden = o.ordenAten_id
                ORDER BY fa.id DESC
            ) alta
            WHERE o.ordenAten_fecha < @Hasta
              AND (
                  o.ordenAten_fecha >= @Desde
                  OR (hosp.FechaIngresoHosp IS NOT NULL AND ISNULL(o.cierrehospi, 'N') <> 'S' AND ISNULL(o.ordenAten_estado, 'A') <> 'T')
                  OR (ISNULL(fm.med_requiereHospitalizacion, 0) = 1 AND ISNULL(o.cierrehospi, 'N') <> 'S' AND ISNULL(o.ordenAten_estado, 'A') <> 'T')
                  OR (o.ordenAten_fechaProcesado >= @Desde AND o.ordenAten_fechaProcesado < @Hasta)
                  OR (alta.FechaAlta >= @Desde AND alta.FechaAlta < @Hasta)
                  OR EXISTS (SELECT 1 FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id AND bm.fecha >= @Desde AND bm.fecha < @Hasta)
              )
              AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR o.ordenAten_idlocalidad = @IdLocalidad)
              AND (@IdMedico IS NULL OR @IdMedico <= 0 OR o.ordenAten_idMedico = @IdMedico OR o.ordenAten_idEnfermero = @IdMedico)
            ORDER BY o.ordenAten_id DESC;";

        var rows = (await _db.QueryAsync<OrdenTiempoRaw>(sql, new
        {
            Desde = fechaIni,
            Hasta = fechaFinExclusiva,
            IdLocalidad = idLocalidad,
            IdMedico = idMedico,
            UsuarioEmpresa = _session.IdUser
        })).ToList();

        var ahora = DateTime.UtcNow.AddHours(-5);
        var ordenes = new List<OrdenTiempoInternoDto>(rows.Count);

        foreach (var r in rows)
        {
            var etapas = ConstruirEtapas(r, ahora);
            var enCurso = !string.Equals(r.EstadoOrden, "T", StringComparison.OrdinalIgnoreCase) && !r.FechaFinOrden.HasValue;
            var finOrden = r.FechaFinOrden ?? (enCurso ? ahora : (etapas.LastOrDefault()?.Fin ?? r.FechaCreacion));
            var total = (r.FechaCreacion.HasValue && finOrden.HasValue && finOrden.Value > r.FechaCreacion.Value)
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
                Medico = !string.IsNullOrWhiteSpace(r.Medico) ? r.Medico : (!string.IsNullOrWhiteSpace(r.Enfermero) ? r.Enfermero : "Sin asignar"),
                Especialidad = r.EsProcedimiento ? "Procedimiento" : r.Especialidad,
                Enfermero = r.Enfermero,
                Cirujano = r.Cirujano,
                EstadoOrden = r.EstadoOrden,
                EtapaSistema = r.EtapaSistema,
                SeccionActual = seccionActual,
                EnCurso = enCurso,
                FechaCreacion = r.FechaCreacion,
                FechaFin = r.FechaFinOrden,
                TiempoTotal = total,
                EtapaMayorDemora = mayor?.Etapa ?? "—",
                DuracionMayorDemora = mayor?.Duracion ?? TimeSpan.Zero,
                Etapas = etapas
            });
        }

        resultado.Ordenes = ordenes;
        resultado.TotalOrdenes = ordenes.Count;
        resultado.OrdenesFinalizadas = ordenes.Count(x => !x.EnCurso);
        resultado.OrdenesEnCurso = ordenes.Count(x => x.EnCurso);
        resultado.PromedioTotal = ordenes.Count > 0
            ? TimeSpan.FromTicks((long)ordenes.Average(x => x.TiempoTotal.Ticks))
            : TimeSpan.Zero;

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
                    var promFin = ordenesFinalizadas.Count > 0
                        ? TimeSpan.FromTicks((long)ordenesFinalizadas.Average(o => o.TiempoTotal.Ticks))
                        : TimeSpan.Zero;
                    var maxFin = ordenesFinalizadas.Count > 0
                        ? TimeSpan.FromTicks(ordenesFinalizadas.Max(o => o.TiempoTotal.Ticks))
                        : TimeSpan.Zero;
                    var minFin = ordenesFinalizadas.Count > 0
                        ? TimeSpan.FromTicks(ordenesFinalizadas.Min(o => o.TiempoTotal.Ticks))
                        : TimeSpan.Zero;
                    var acumFin = TimeSpan.FromTicks(ordenesFinalizadas.Sum(o => o.TiempoTotal.Ticks));
                    return new ResumenEtapaDto
                    {
                        Etapa = sec,
                        CantidadOrdenes = ordenesFinalizadas.Count,
                        OrdenesEnCurso = 0,
                        Promedio = promFin,
                        Maximo = maxFin,
                        Minimo = minFin,
                        Acumulado = acumFin,
                        PorcentajeDelTotal = 0
                    };
                }

                if (!porEtapa.TryGetValue(sec, out var items) || items.Count == 0)
                {
                    return new ResumenEtapaDto { Etapa = sec };
                }

                var ticksSum = items.Sum(x => x.Duracion.Ticks);
                return new ResumenEtapaDto
                {
                    Etapa = sec,
                    CantidadOrdenes = items.Count,
                    OrdenesEnCurso = items.Count(x => x.EnCurso),
                    Promedio = TimeSpan.FromTicks((long)items.Average(x => x.Duracion.Ticks)),
                    Maximo = TimeSpan.FromTicks(items.Max(x => x.Duracion.Ticks)),
                    Minimo = TimeSpan.FromTicks(items.Min(x => x.Duracion.Ticks)),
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
                    .Select(o => o.Etapas.FirstOrDefault(e => e.Etapa == "En consulta")?.Duracion ?? o.TiempoTotal)
                    .Where(d => d > TimeSpan.Zero)
                    .ToList();
                var promAtencion = tiemposConsulta.Count > 0
                    ? TimeSpan.FromTicks((long)tiemposConsulta.Average(d => d.Ticks))
                    : TimeSpan.Zero;
                var maxAtencion = tiemposConsulta.Count > 0
                    ? TimeSpan.FromTicks(tiemposConsulta.Max(d => d.Ticks))
                    : TimeSpan.Zero;
                return new ResumenProfesionalDto
                {
                    Profesional = g.Key,
                    Especialidad = g.Select(x => x.Especialidad).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e)) ?? "General",
                    OrdenesAtendidas = g.Count(),
                    OrdenesFinalizadas = g.Count(x => !x.EnCurso),
                    PromedioAtencion = promAtencion,
                    PromedioTotalOrden = TimeSpan.FromTicks((long)g.Average(x => x.TiempoTotal.Ticks)),
                    MaximoAtencion = maxAtencion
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

    private static List<EtapaTiempoItemDto> ConstruirEtapas(OrdenTiempoRaw r, DateTime ahora)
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
        var primerPaso = r.InicioTriaje ?? r.InicioConsulta ?? r.FinConsulta ?? r.FechaIngresoHosp;
        Agregar("En espera", r.FechaCreacion, primerPaso);

        // 2. En triaje
        if (r.InicioTriaje.HasValue)
            Agregar("En triaje", r.InicioTriaje, r.FinTriaje ?? r.InicioConsulta ?? r.FinConsulta, r.Enfermero);

        // 3. En espera de consulta (fin triaje -> inicio consulta)
        if (r.FinTriaje.HasValue)
            Agregar("En espera de consulta", r.FinTriaje, r.InicioConsulta ?? r.FinConsulta);

        // 4. En consulta
        var iniConsulta = r.InicioConsulta ?? (r.FinConsulta.HasValue ? (r.FinTriaje ?? r.FechaCreacion) : null);
        if (iniConsulta.HasValue)
            Agregar("En consulta", iniConsulta, r.FinConsulta ?? r.FechaIngresoHosp, medico);

        // 5 / 8. Para cirugía / Para hospitalización (fin consulta -> ingreso hosp)
        if ((r.RequiereHospitalizacion || r.RequiereCirugia || r.FechaIngresoHosp.HasValue) && (r.FinConsulta ?? iniConsulta).HasValue)
        {
            var iniEsperaIng = r.FinConsulta ?? iniConsulta;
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
