using System.Collections.Concurrent;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

public sealed class NotificacionClinicaHub
{
    private readonly ConcurrentDictionary<int, string> _prioridadesRecientes = new();

    public event Action<int?>? OnNuevaActividad;
    public event Action<int, int, string>? OnProcedimientoTomado;

    public void NotificarProcedimientoTomado(int idOrden, int idUsuarioTomador, string nombreTomador)
    {
        try
        {
            OnProcedimientoTomado?.Invoke(idOrden, idUsuarioTomador, nombreTomador);
        }
        catch
        {
            // Evitar que un suscriptor desconectado interrumpa el flujo principal.
        }
    }

    public void RegistrarPrioridadOrden(int idOrden, string? colorTriaje)
    {
        if (idOrden > 0 && !string.IsNullOrWhiteSpace(colorTriaje))
            _prioridadesRecientes[idOrden] = colorTriaje.Trim().ToLowerInvariant();
    }

    public string? ObtenerPrioridadReciente(int idOrden) =>
        _prioridadesRecientes.TryGetValue(idOrden, out var color) ? color : null;

    public void NotificarCambio(int? idUsuarioDestino = null)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(250);
                OnNuevaActividad?.Invoke(idUsuarioDestino);
            }
            catch
            {
                // Evitar que un suscriptor desconectado interrumpa el guardado principal.
            }
        });
    }
}

public sealed class NotificacionClinicaItemDto
{
    public string Clave { get; set; } = string.Empty;
    public string Tipo { get; set; } = "ORDEN"; // ORDEN | CITA
    public int IdReferencia { get; set; }
    public int Nhcl { get; set; }
    public bool EsEmergencia { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string Paciente { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string Detalle { get; set; } = string.Empty;
    public string HoraTexto { get; set; } = string.Empty;
    public DateTime FechaEvento { get; set; }
    public string RutaDestino { get; set; } = "/dashboard";
    public string TextoAccion { get; set; } = "Abrir";
    public bool EsOtraSede { get; set; }
    public string NombreSede { get; set; } = string.Empty;
    public bool Leida { get; set; }
}

public sealed class NotificacionClinicaEstadoDto
{
    public bool Habilitado { get; set; }
    public bool EsMedico { get; set; }
    public bool EsEnfermero { get; set; }
    public List<NotificacionClinicaItemDto> Items { get; set; } = [];
    public int TotalNoLeidas => Items.Count(i => !i.Leida);
    public int TotalEmergenciasNoLeidas => Items.Count(i => !i.Leida && i.EsEmergencia);
}

public interface INotificacionClinicaService
{
    Task<NotificacionClinicaEstadoDto> ObtenerNotificacionesActivasAsync();
}

public sealed class NotificacionClinicaService : INotificacionClinicaService
{
    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly NotificacionClinicaHub _hub;
    private readonly ILogger<NotificacionClinicaService> _logger;
    private readonly RecordatorioService _recordatorios;

    public NotificacionClinicaService(
        ISqlDataService db,
        SessionStateService session,
        NotificacionClinicaHub hub,
        ILogger<NotificacionClinicaService> logger, RecordatorioService recordatorios)
    {
        _db = db;
        _session = session;
        _hub = hub;
        _logger = logger;
        _recordatorios = recordatorios;
    }

    private sealed class PerfilUsuarioRow
    {
        public int TipoUser { get; set; }
        public string RolDescripcion { get; set; } = string.Empty;
    }

    private sealed class OrdenNotifRow
    {
        public int IdOrden { get; set; }
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public string Propietario { get; set; } = string.Empty;
        public string Especialidad { get; set; } = string.Empty;
        public string Etapa { get; set; } = string.Empty;
        public string Turno { get; set; } = string.Empty;
        public string Hora { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string ColorTriaje { get; set; } = string.Empty;
        public bool EsProcedimiento { get; set; }
        public int IdMedico { get; set; }
        public int IdEnfermero { get; set; }
        public int IdLocalidad { get; set; }
        public string Localidad { get; set; } = string.Empty;
    }

    private sealed class CitaNotifRow
    {
        public int IdCita { get; set; }
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public string Propietario { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string Hora { get; set; } = string.Empty;
        public int TipoConsulta { get; set; }
        public string Observacion { get; set; } = string.Empty;
        public string EstadoCita { get; set; } = string.Empty;
        public int IdLocalidad { get; set; }
        public string Localidad { get; set; } = string.Empty;
    }

    public async Task<NotificacionClinicaEstadoDto> ObtenerNotificacionesActivasAsync()
    {
        var estado = new NotificacionClinicaEstadoDto();
        if (!_session.IsAuthenticated || _session.IdUser <= 0)
            return estado;

        try
        {
            var perfil = await _db.QueryFirstOrDefaultAsync<PerfilUsuarioRow>("""
                SELECT ISNULL(u.user_tipouser_numero, 0) AS TipoUser,
                       ISNULL(t.tipuser_descripcion, '') AS RolDescripcion
                FROM vt_usuarios u WITH (NOLOCK)
                LEFT JOIN vt_tipos_usuarios t WITH (NOLOCK) ON u.user_tipouser_numero = t.tipuser_numero
                WHERE u.user_numero = @IdUser AND ISNULL(u.user_estado, 'A') = 'A';
                """, new { IdUser = _session.IdUser });

            var rolDesc = (perfil?.RolDescripcion ?? string.Empty).ToUpperInvariant();
            var tipoUser = perfil?.TipoUser ?? _session.TipoUser;

            bool esMedico = tipoUser == 2 || rolDesc.Contains("MEDIC") || rolDesc.Contains("VETERIN");
            bool esEnfermero = tipoUser == 11 || rolDesc.Contains("AUXILIAR") || rolDesc.Contains("ENFERMER");

            estado.EsMedico = esMedico;
            estado.EsEnfermero = esEnfermero;
            estado.Habilitado = esMedico || esEnfermero;

            if (!estado.Habilitado)
            {
                await AgregarRecordatoriosAsync(estado);
                return estado;
            }

            var hoy = DateTime.Today;
            var items = new List<NotificacionClinicaItemDto>();

            // 1. Órdenes asignadas de hoy (activas o en atención)
            try
            {
                const string sqlOrdenes = $"""
                    SELECT TOP 25
                        o.ordenAten_id AS IdOrden,
                        ISNULL(o.ordenAten_nhcl, 0) AS Nhcl,
                        ISNULL(p.mas_nombre, '') AS Mascota,
                        ISNULL(o.ordenAten_nombre, '') AS Propietario,
                        ISNULL(es.es_descripcion, '') AS Especialidad,
                        ISNULL(o.ordenAten_etapa, 'Consulta') AS Etapa,
                        ISNULL(NULLIF(RTRIM(o.ordenAten_turno), ''), '') AS Turno,
                        ISNULL(RTRIM(o.ordenAten_hora), '') AS Hora,
                        o.ordenAten_fecha AS Fecha,
                        RTRIM(ISNULL(p.mas_colortriaje, 'green')) AS ColorTriaje,
                        CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS BIT) AS EsProcedimiento,
                        ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                        ISNULL(o.ordenAten_idEnfermero, 0) AS IdEnfermero,
                        ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad,
                        RTRIM(ISNULL(loc.loc_descripcion, '')) AS Localidad
                    FROM vt_ordenAtencion o WITH (NOLOCK)
                    LEFT JOIN vt_pacientes p WITH (NOLOCK) ON o.ordenAten_nhcl = p.mas_nhcl
                    LEFT JOIN vt_especialidades es WITH (NOLOCK) ON o.ordenAten_esp_numero = es.es_id
                    LEFT JOIN vt_localidades loc WITH (NOLOCK) ON o.ordenAten_idlocalidad = loc.loc_id
                    WHERE o.ordenAten_fecha >= DATEADD(day, -7, @Hoy)
                      AND o.ordenAten_fecha < DATEADD(day, 1, @Hoy)
                      AND (@Localidad <= 0 OR o.ordenAten_idlocalidad = @Localidad)
                      AND o.ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes})
                      AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                      AND (
                          (o.ordenAten_idMedico = @IdUser AND ISNULL(o.ordenAten_esProcedimiento, 0) = 0)
                          OR o.ordenAten_idEnfermero = @IdUser
                          OR (
                              @EsEnfermero = 1
                              AND ISNULL(o.ordenAten_idEnfermero, 0) = 0
                              AND (ISNULL(o.ordenAten_esProcedimiento, 0) = 1 OR ISNULL(o.ordenAten_triajeMedico, 0) = 0)
                          )
                      )
                    ORDER BY o.ordenAten_id DESC;
                    """;

                var ordenes = await _db.QueryAsync<OrdenNotifRow>(sqlOrdenes, new
                {
                    Hoy = hoy,
                    IdUser = _session.IdUser,
                    UsuarioEmpresa = _session.IdUser,
                    EsEnfermero = esEnfermero ? 1 : 0,
                    Localidad = _session.Localidad
                });

                foreach (var o in ordenes)
                {
                    var colorEfectivo = _hub.ObtenerPrioridadReciente(o.IdOrden) ?? o.ColorTriaje;
                    bool esEmergencia =
                        string.Equals(colorEfectivo?.Trim(), "red", StringComparison.OrdinalIgnoreCase) ||
                        (o.Etapa?.Contains("EMERGENCIA", StringComparison.OrdinalIgnoreCase) == true) ||
                        (o.Especialidad?.Contains("EMERGENCIA", StringComparison.OrdinalIgnoreCase) == true);

                    var nombreSede = LimpiarNombreSede(o.Localidad);
                    bool esOtraSede = o.IdLocalidad > 0 && _session.Localidad > 0 && o.IdLocalidad != _session.Localidad;

                    var partesDetalle = new List<string>();
                    if (!string.IsNullOrWhiteSpace(o.Especialidad)) partesDetalle.Add(o.Especialidad.Trim());
                    else if (!string.IsNullOrWhiteSpace(o.Etapa)) partesDetalle.Add(o.Etapa.Trim());
                    if (!string.IsNullOrWhiteSpace(o.Turno)) partesDetalle.Add($"Turno {o.Turno}");
                    var fechaHoraOrden = o.Fecha.Date == hoy
                        ? (string.IsNullOrWhiteSpace(o.Hora) ? "Hoy" : $"Hoy {o.Hora}")
                        : (string.IsNullOrWhiteSpace(o.Hora) ? o.Fecha.ToString("dd/MM/yyyy") : $"{o.Fecha:dd/MM/yyyy} {o.Hora}");
                    partesDetalle.Add(fechaHoraOrden);
                    if (esOtraSede && !string.IsNullOrWhiteSpace(nombreSede))
                        partesDetalle.Add($"Sede {nombreSede}");

                    string ruta;
                    string textoAccion;
                    if (esOtraSede)
                    {
                        ruta = string.Empty;
                        textoAccion = string.IsNullOrWhiteSpace(nombreSede) ? "Otra sede" : $"Otra sede ({nombreSede})";
                    }
                    else if (esEnfermero && o.IdMedico != _session.IdUser)
                    {
                        ruta = o.IdOrden > 0 && o.Nhcl > 0 ? $"/admision/triaje/{o.IdOrden}/{o.Nhcl}" : "/admision/triaje";
                        textoAccion = "Ir a Triaje";
                    }
                    else if (o.Etapa?.Contains("Hosp", StringComparison.OrdinalIgnoreCase) == true && o.IdOrden > 0 && o.Nhcl > 0)
                    {
                        ruta = $"/hospitalizacion/ficha/{o.IdOrden}/{o.Nhcl}";
                        textoAccion = "Ir a Ficha 24h";
                    }
                    else
                    {
                        ruta = o.IdOrden > 0 && o.Nhcl > 0 ? $"/consulta/fichamedica/{o.IdOrden}/{o.Nhcl}" : "/consulta/fichamedica";
                        textoAccion = "Ir a la anamnesis";
                    }

                    items.Add(new NotificacionClinicaItemDto
                    {
                        Clave = $"ORD-{o.IdOrden}",
                        Tipo = "ORDEN",
                        IdReferencia = o.IdOrden,
                        Nhcl = o.Nhcl,
                        EsEmergencia = esEmergencia,
                        EsOtraSede = esOtraSede,
                        NombreSede = nombreSede,
                        Titulo = esEmergencia
                            ? $"EMERGENCIA · Orden #{o.IdOrden}"
                            : (o.EsProcedimiento ? $"Procedimiento · Orden #{o.IdOrden}" : $"Orden #{o.IdOrden}"),
                        Paciente = string.IsNullOrWhiteSpace(o.Mascota) ? $"NHCL #{o.Nhcl}" : o.Mascota.Trim(),
                        Propietario = o.Propietario?.Trim() ?? string.Empty,
                        Detalle = string.Join(" · ", partesDetalle),
                        HoraTexto = string.IsNullOrWhiteSpace(o.Hora) ? o.Fecha.ToString("dd/MM") : o.Hora,
                        FechaEvento = CombinarFechaHora(o.Fecha, o.Hora),
                        RutaDestino = ruta,
                        TextoAccion = textoAccion
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error consultando órdenes para notificaciones clínicas.");
            }

            // 2. Citas asignadas de hoy y próximas (no canceladas ni atendidas)
            try
            {
                const string sqlCitas = $"""
                    SELECT TOP 20
                        c.ci_id AS IdCita,
                        ISNULL(c.ci_nhcl, 0) AS Nhcl,
                        ISNULL(c.ci_nombremas, '') AS Mascota,
                        ISNULL(c.ci_nombre, '') AS Propietario,
                        c.ci_fecha AS Fecha,
                        ISNULL(RTRIM(c.ci_hora), '') AS Hora,
                        ISNULL(c.ci_tipoConsulta, 1) AS TipoConsulta,
                        ISNULL(c.ci_observacion, '') AS Observacion,
                        ISNULL(c.ci_estadocita, 'N') AS EstadoCita,
                        ISNULL(c.ci_localidad, 0) AS IdLocalidad,
                        RTRIM(ISNULL(loc.loc_descripcion, '')) AS Localidad
                    FROM vt_citas c WITH (NOLOCK)
                    LEFT JOIN vt_localidades loc WITH (NOLOCK) ON c.ci_localidad = loc.loc_id
                    WHERE c.ci_usuario = @IdUser
                      AND c.ci_localidad IN ({AlcanceEmpresaClinica.Localidades})
                      AND (c.idEmpresa IS NULL OR c.idEmpresa = loc.idEmpresa)
                      AND CAST(c.ci_fecha AS DATE) >= @Hoy
                      AND ISNULL(c.ci_estado, 'A') = 'A'
                      AND ISNULL(c.ci_estadocita, 'N') NOT IN ('X', 'A', 'CANCELADA')
                    ORDER BY c.ci_id DESC;
                    """;

                var citas = await _db.QueryAsync<CitaNotifRow>(sqlCitas, new
                {
                    IdUser = _session.IdUser,
                    UsuarioEmpresa = _session.IdUser,
                    Hoy = hoy
                });

                foreach (var c in citas)
                {
                    bool esEmergencia = c.Observacion?.Contains("EMERGENCIA", StringComparison.OrdinalIgnoreCase) == true;
                    var nombreSede = LimpiarNombreSede(c.Localidad);
                    bool esOtraSede = c.IdLocalidad > 0 && _session.Localidad > 0 && c.IdLocalidad != _session.Localidad;

                    string tipoLabel = c.TipoConsulta switch
                    {
                        2 => "Especialidad",
                        3 => "Cirugía",
                        4 => "Control",
                        5 => "Imagen",
                        _ => "Consulta"
                    };

                    string fechaHora = c.Fecha.Date == hoy
                        ? $"Hoy {c.Hora}"
                        : $"{c.Fecha:dd/MM} {c.Hora}";

                    string detalle = string.IsNullOrWhiteSpace(c.Observacion)
                        ? tipoLabel
                        : $"{tipoLabel} · {c.Observacion.Trim()}";
                    if (esOtraSede && !string.IsNullOrWhiteSpace(nombreSede))
                        detalle = $"{detalle} · Sede {nombreSede}";

                    items.Add(new NotificacionClinicaItemDto
                    {
                        Clave = $"CITA-{c.IdCita}",
                        Tipo = "CITA",
                        IdReferencia = c.IdCita,
                        Nhcl = c.Nhcl,
                        EsEmergencia = esEmergencia,
                        EsOtraSede = esOtraSede,
                        NombreSede = nombreSede,
                        Titulo = esEmergencia ? $"EMERGENCIA · Cita {fechaHora}" : $"Nueva cita · {fechaHora}",
                        Paciente = string.IsNullOrWhiteSpace(c.Mascota) ? "Paciente" : c.Mascota.Trim(),
                        Propietario = c.Propietario?.Trim() ?? string.Empty,
                        Detalle = detalle,
                        HoraTexto = fechaHora.Trim(),
                        FechaEvento = CombinarFechaHora(c.Fecha, c.Hora),
                        RutaDestino = esOtraSede ? string.Empty : "/admision/citas",
                        TextoAccion = esOtraSede
                            ? (string.IsNullOrWhiteSpace(nombreSede) ? "Otra sede" : $"Otra sede ({nombreSede})")
                            : "Ver agenda"
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error consultando citas para notificaciones clínicas.");
            }

            estado.Items = items
                .OrderByDescending(i => i.EsEmergencia)
                .ThenByDescending(i => i.IdReferencia)
                .Take(25)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron consultar las notificaciones clínicas.");
        }
        await AgregarRecordatoriosAsync(estado);
        return estado;
    }

    private async Task AgregarRecordatoriosAsync(NotificacionClinicaEstadoDto estado)
    {
        if (!_session.IsAuthenticated || _session.EmpresaId is not > 0) return;
        estado.Habilitado = true;
        try
        {
            var datos = await _recordatorios.ObtenerAsync();
            var citasExistentes = estado.Items.Where(x=>x.Tipo=="CITA").Select(x=>x.IdReferencia).ToHashSet();
            var avisos = datos.Items.Where(x=>!x.Completado && x.Fecha<=RecordatorioService.Ahora.AddDays(1))
                .Where(x=>!x.Clave.StartsWith("REC:C:",StringComparison.Ordinal) ||
                    !int.TryParse(x.Clave.Split(':').ElementAtOrDefault(2),out var id) || !citasExistentes.Contains(id))
                .OrderBy(x=>x.Leido).ThenBy(x=>x.Fecha).Take(25)
                .Select(x=>new NotificacionClinicaItemDto
                {
                    Clave=x.Clave, Tipo="RECORDATORIO", IdReferencia=x.Id, Titulo=x.Titulo, Detalle=$"{x.Fecha.ToString(x.TieneHora?"dd/MM HH:mm":"dd/MM")} · {x.Detalle}",
                    Paciente=x.Categoria, HoraTexto=x.Fecha.ToString("dd/MM HH:mm"), FechaEvento=x.Fecha,
                    RutaDestino="/gestion/recordatorios", TextoAccion="Ver recordatorios", Leida=x.Leido
                });
            estado.Items.AddRange(avisos);
            estado.Items = estado.Items.OrderByDescending(x=>x.EsEmergencia).ThenBy(x=>x.Leida).ToList();
        }
        catch(Exception ex) { _logger.LogWarning(ex,"No se pudieron consultar los recordatorios de la campana."); }
    }

    private static string LimpiarNombreSede(string? nombre) =>
        (nombre ?? string.Empty)
            .Replace(" USFQ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("USFQ", "", StringComparison.OrdinalIgnoreCase)
            .Trim();

    private static DateTime CombinarFechaHora(DateTime fecha, string? hora)
    {
        if (!string.IsNullOrWhiteSpace(hora) && TimeSpan.TryParse(hora.Trim(), out var ts))
            return fecha.Date.Add(ts);
        return fecha;
    }
}
