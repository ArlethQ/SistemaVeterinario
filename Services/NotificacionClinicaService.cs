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
    Task MarcarAvisosFirmaLeidosAsync(IEnumerable<string> claves);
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
                await AgregarAvisosFirmaTutorAsync(estado);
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
        await AgregarAvisosFirmaTutorAsync(estado);
        await AgregarRecordatoriosAsync(estado);
        return estado;
    }

    // Usar el evento persistido del envío, no el estado en memoria del hub.
    // Coincide con el alcance de consulta/descarga del documento en FirmaTutorWeb.
    private static readonly string FuenteAvisoFirmaTutor = $"""
        FROM dbo.vt_movil_firma_solicitud s
        JOIN dbo.vt_localidades l ON l.loc_id=s.IdLocalidad AND l.idEmpresa=s.IdEmpresa AND ISNULL(l.loc_estado,'A')='A'
        JOIN dbo.vt_usuarios u ON u.user_numero=s.IdPublicador AND u.user_numero=@Usuario AND u.user_estado='A'
        JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=s.IdOrden AND o.ordenAten_nhcl=s.Nhcl AND o.ordenAten_idlocalidad=l.loc_id
            AND (o.idEmpresa=l.idEmpresa OR o.idEmpresa IS NULL)
        JOIN dbo.vt_pacientes p ON p.mas_nhcl=s.Nhcl AND p.mas_idcliente=s.PaCodigo
            AND (p.idEmpresa=l.idEmpresa OR (p.idEmpresa IS NULL AND l.idEmpresa=1000001))
        JOIN dbo.vt_clientes c ON c.pa_codigo=s.PaCodigo AND c.idEmpresa=s.IdEmpresa AND ISNULL(c.pa_estado,'A')='A'
        JOIN dbo.vt_clientes_movil_vinculo v ON v.IdVinculo=s.IdVinculo AND v.IdAcceso=s.IdAcceso
            AND v.IdEmpresa=s.IdEmpresa AND v.PaCodigo=s.PaCodigo AND v.Estado='A'
        JOIN dbo.vt_clientes_acceso_movil m ON m.IdAcceso=v.IdAcceso AND m.Activo=1 AND m.DebeCambiarClave=0
            AND LOWER(RTRIM(m.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
        CROSS APPLY (SELECT TOP (1) e.FechaUtc FROM dbo.vt_movil_firma_evento e
            WHERE e.VersionDocumento=s.VersionDocumento AND e.Intento=s.Intento AND e.IdAcceso=s.IdAcceso
            AND ((s.MetodoFirmaTutor='electronica' AND e.Estado='firmado') OR (s.MetodoFirmaTutor='escaneado' AND e.Estado='en_revision'))
            ORDER BY e.Id DESC) entrega
        WHERE s.IdEmpresa=@Empresa AND s.IdLocalidad=@Localidad AND s.IdPublicador=@Usuario
            AND s.Vigente=1 AND s.RequiereFirmaTutor=1 AND s.Intento>0
            AND (u.user_tipouser_numero IN (1,2) OR UPPER(RTRIM(ISNULL(u.user_tipomedico,''))) IN ('P','L','E'))
            AND {AuthService.AlcanceLocalidadUsuario}
            AND ((s.MetodoFirmaTutor='electronica' AND s.EstadoFirmaTutor='firmado')
                OR (s.MetodoFirmaTutor='escaneado' AND s.EstadoFirmaTutor IN ('en_revision','firmado')))
            AND ((s.Tipo='alta' AND s.IdDocumento=s.IdOrden AND EXISTS(SELECT 1 FROM dbo.qvt_formulario_alta a WHERE a.idOrden=s.IdOrden AND a.nhcl=s.Nhcl))
                OR (s.Tipo='consentimiento' AND EXISTS(SELECT 1 FROM dbo.vt_autorizaciones a WHERE a.autorizacion_id=s.IdDocumento AND a.autorizacion_nhcl=s.Nhcl AND a.autorizacion_orden=s.IdOrden)))
            AND EXISTS(SELECT 1 FROM dbo.vt_movil_firma_adjunto d WHERE d.VersionDocumento=s.VersionDocumento AND d.Intento=s.Intento)
        """;

    private const string LecturaAvisoFirma = """
        EXISTS(SELECT 1 FROM dbo.vt_movil_firma_evento leido WHERE leido.VersionDocumento=s.VersionDocumento
            AND leido.Intento=s.Intento AND leido.Estado='aviso_leido' AND leido.IdUsuario=@Usuario)
        """;

    private sealed class AvisoFirmaTutorRow
    {
        public Guid VersionDocumento { get; set; }
        public int Intento { get; set; }
        public int IdOrden { get; set; }
        public int IdDocumento { get; set; }
        public int Nhcl { get; set; }
        public string Tipo { get; set; } = "";
        public string Metodo { get; set; } = "";
        public string Estado { get; set; } = "";
        public string Paciente { get; set; } = "";
        public DateTime FechaUtc { get; set; }
        public bool Leida { get; set; }
    }

    private (int Usuario, int Empresa, int Localidad)? AlcanceAvisoFirma() =>
        _session.IsAuthenticated && _session.AccesoDemo is null && _session.IdUser>0 && _session.EmpresaId is >0 && _session.Localidad>0
            ? (_session.IdUser, _session.EmpresaId.Value, _session.Localidad) : null;

    private async Task<bool> ExisteEsquemaAvisosFirmaAsync() => await _db.ExecuteScalarAsync<int>("""
        SELECT CASE WHEN OBJECT_ID('dbo.vt_movil_firma_solicitud','U') IS NOT NULL
            AND COL_LENGTH('dbo.vt_movil_firma_solicitud','MetodoFirmaTutor') IS NOT NULL
            AND OBJECT_ID('dbo.vt_movil_firma_evento','U') IS NOT NULL
            AND OBJECT_ID('dbo.vt_movil_firma_adjunto','U') IS NOT NULL THEN 1 ELSE 0 END;
        """)==1;

    private async Task AgregarAvisosFirmaTutorAsync(NotificacionClinicaEstadoDto estado)
    {
        if (AlcanceAvisoFirma() is not { } a) return;
        try
        {
            if (!await ExisteEsquemaAvisosFirmaAsync()) return;
            var avisos=await _db.QueryAsync<AvisoFirmaTutorRow>($"""
                SELECT TOP (50) s.VersionDocumento,s.Intento,s.IdOrden,s.IdDocumento,s.Nhcl,s.Tipo,
                    s.MetodoFirmaTutor Metodo,s.EstadoFirmaTutor Estado,ISNULL(p.mas_nombre,'') Paciente,entrega.FechaUtc,
                    CAST(CASE WHEN {LecturaAvisoFirma} THEN 1 ELSE 0 END AS bit) Leida
                {FuenteAvisoFirmaTutor}
                ORDER BY Leida,entrega.FechaUtc DESC,s.VersionDocumento;
                """,new {a.Usuario,a.Empresa,a.Localidad});
            if (AlcanceAvisoFirma()!=a) return;
            estado.Habilitado=true;
            estado.Items.AddRange(avisos.Select(x=>new NotificacionClinicaItemDto
            {
                Clave=$"FIRMA-TUTOR:{x.VersionDocumento:N}:{x.Intento}",Tipo="FIRMA_TUTOR",
                IdReferencia=x.IdDocumento,Nhcl=x.Nhcl,Paciente=x.Paciente.Trim(),
                Titulo=x.Metodo=="electronica" ? "Documento firmado electrónicamente" : x.Estado=="firmado" ? "Documento del tutor aprobado" : "Documento del tutor por revisar",
                Detalle=x.Tipo=="alta" ? "Plan de alta" : "Consentimiento o autorización",
                FechaEvento=x.FechaUtc.AddHours(-5),HoraTexto=x.FechaUtc.AddHours(-5).ToString("dd/MM HH:mm"),
                RutaDestino=x.Tipo=="alta" ? $"/consulta/autorizaciones/{x.IdOrden}/{x.Nhcl}" : $"/consulta/autorizaciones/{x.IdOrden}/{x.Nhcl}?historial=true&documento={x.IdDocumento}#entrega-tutor-{x.IdDocumento}",
                TextoAccion=x.Metodo=="escaneado" && x.Estado=="en_revision" ? "Revisar archivos" : "Ver documento",Leida=x.Leida
            }));
        }
        catch(Exception ex){_logger.LogWarning(ex,"No se pudieron consultar los avisos de firma del tutor.");}
    }

    public async Task MarcarAvisosFirmaLeidosAsync(IEnumerable<string> claves)
    {
        if (AlcanceAvisoFirma() is not { } a || !await ExisteEsquemaAvisosFirmaAsync()) return;
        foreach(var clave in claves.Distinct(StringComparer.Ordinal).Take(100))
        {
            var partes=clave.Split(':');
            if(partes.Length!=3 || partes[0]!="FIRMA-TUTOR" || !Guid.TryParseExact(partes[1],"N",out var version) || version==Guid.Empty || !int.TryParse(partes[2],out var intento) || intento<=0) continue;
            if(AlcanceAvisoFirma()!=a) return;
            // Registrar una lectura por usuario/versión/intento sin borrar el evento de entrega.
            await _db.ExecuteAsync($"""
                SET XACT_ABORT ON; BEGIN TRAN;
                DECLARE @lock int;
                DECLARE @recurso nvarchar(255)=CONCAT('Vet.AvisoFirmaTutor.',@Usuario,'.',CONVERT(varchar(36),@version),'.',@intento);
                EXEC @lock=sys.sp_getapplock @Resource=@recurso,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
                IF @lock<0 THROW 50001,'No se pudo registrar la lectura.',1;
                INSERT dbo.vt_movil_firma_evento(VersionDocumento,Intento,Estado,IdUsuario)
                SELECT s.VersionDocumento,s.Intento,'aviso_leido',@Usuario
                {FuenteAvisoFirmaTutor}
                AND s.VersionDocumento=@version AND s.Intento=@intento AND NOT ({LecturaAvisoFirma});
                COMMIT;
                """,new {a.Usuario,a.Empresa,a.Localidad,version,intento});
        }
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
