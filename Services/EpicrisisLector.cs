using System.Globalization;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Fila de una tabla clínica, leída por nombre de columna. Las tablas heredadas guardan números, horas y
/// marcas como texto libre: lo que no se entiende queda vacío en lugar de dar error.
/// </summary>
internal sealed class FilaClinica
{
    private readonly Dictionary<string, object?> _datos;

    /// <summary>
    /// Lo que la base fechó con su reloj se consulta como «FechaServidor» (día y hora) o «DiaServidor» (solo el
    /// día, junto a una Hora de la clínica) y aquí queda como Fecha, en hora de Ecuador.
    /// </summary>
    public FilaClinica(IEnumerable<KeyValuePair<string, object>> datos, RelojServidor reloj)
    {
        _datos = datos.ToDictionary(x => x.Key, x => (object?)x.Value, StringComparer.OrdinalIgnoreCase);
        if (_datos.Remove("FechaServidor", out var marca) && (marca is DateTime || !TieneColumna("Fecha")))
            _datos["Fecha"] = marca is DateTime fecha ? reloj.HoraClinica(fecha) : null;
        if (_datos.Remove("DiaServidor", out var valor))
            _datos["Fecha"] = valor is DateTime dia && EpicrisisDocumento.Hora(Texto("Hora")) is TimeSpan hora
                ? reloj.DiaClinico(dia, hora) : valor;
    }

    public bool TieneColumna(string columna) => _datos.ContainsKey(columna);

    public string Texto(string columna) => _datos[columna] switch
    {
        null => string.Empty,
        string texto => texto.Trim(),
        bool marcado => marcado ? "Sí" : string.Empty,
        decimal numero => numero.ToString("0.##", CultureInfo.InvariantCulture),
        double numero => numero.ToString("0.##", CultureInfo.InvariantCulture),
        DateTime fecha => EpicrisisDocumento.Fecha(fecha),
        IFormattable otro => otro.ToString(null, CultureInfo.InvariantCulture),
        var otro => otro.ToString() ?? string.Empty
    };

    public decimal? Numero(string columna) => _datos[columna] switch
    {
        null => null,
        string texto => EpicrisisDocumento.Numero(texto),
        var valor => Convert.ToDecimal(valor, CultureInfo.InvariantCulture)
    };

    public int Entero(string columna) => (int)(Numero(columna) ?? 0);

    /// <summary>Las tablas antiguas usan el año 1900 para decir «sin fecha».</summary>
    public DateTime? Fecha(string columna) => _datos[columna] is DateTime { Year: > 1950 } fecha ? fecha : null;

    /// <summary>Casilla marcada: bit en 1, «S» o un número distinto de cero.</summary>
    public bool Marcado(string columna) => _datos[columna] switch
    {
        bool marcado => marcado,
        string texto => texto.Trim().ToUpperInvariant() is "S" or "SI" or "SÍ" or "1",
        null => false,
        _ => Numero(columna) is not (null or 0)
    };
}

/// <summary>Lo leído de cada módulo para armar la epicrisis de una orden.</summary>
internal sealed class EpicrisisDatos
{
    // Paciente y orden
    public string ObservacionPaciente { get; init; } = string.Empty;
    public string TipoSangre { get; init; } = string.Empty;
    public DateTime? InicioRecuperacion { get; init; }
    public DateTime? FinRecuperacion { get; init; }

    // Consulta e ingreso
    public List<FilaClinica> FichaMedica { get; set; } = [];
    public List<FilaClinica> Antecedentes { get; set; } = [];
    public List<FilaClinica> Diagnosticos { get; set; } = [];

    // Hospitalización
    public List<FilaClinica> Evoluciones { get; set; } = [];
    public List<FilaClinica> MedicinasEvolucion { get; set; } = [];
    public List<FilaClinica> Notas { get; set; } = [];
    public List<FilaClinica> ObservacionesPorHora { get; set; } = [];
    public List<FilaClinica> Apuntes { get; set; } = [];
    public List<FilaClinica> Turnos { get; set; } = [];
    public List<FilaClinica> Interconsultas { get; set; } = [];
    public List<FilaClinica> SignosVitales { get; set; } = [];
    public List<FilaClinica> BalanceHidrico { get; set; } = [];
    public List<FilaClinica> Mediciones { get; set; } = [];
    public List<FilaClinica> Monitoreo { get; set; } = [];
    public List<FilaClinica> MedicacionFicha { get; set; } = [];
    public List<FilaClinica> AlimentacionFicha { get; set; } = [];
    public List<FilaClinica> FluidosFicha { get; set; } = [];
    public List<FilaClinica> DetallesFicha { get; set; } = [];
    public List<FilaClinica> ArchivosSeguimiento { get; set; } = [];

    // Quirófano
    public List<FilaClinica> Cirugias { get; set; } = [];
    public List<FilaClinica> CirugiasSolicitadas { get; set; } = [];
    public List<FilaClinica> Preanestesias { get; set; } = [];
    public List<FilaClinica> Preoperatorios { get; set; } = [];
    public List<FilaClinica> Pausas { get; set; } = [];
    public List<FilaClinica> IngresosQuirofano { get; set; } = [];
    public List<FilaClinica> Monitorizaciones { get; set; } = [];
    public List<FilaClinica> RegistrosAnestesia { get; set; } = [];
    public List<FilaClinica> GraficaAnestesia { get; set; } = [];
    public List<FilaClinica> AgentesAnestesia { get; set; } = [];
    public List<FilaClinica> HorasAnestesia { get; set; } = [];
    public List<FilaClinica> Protocolos { get; set; } = [];
    public List<FilaClinica> Equipo { get; set; } = [];
    public List<FilaClinica> Recuperacion { get; set; } = [];
    public List<FilaClinica> LiquidosRecuperacion { get; set; } = [];
    public List<FilaClinica> ObservacionesRecuperacion { get; set; } = [];
    public List<FilaClinica> SalidasRecuperacion { get; set; } = [];

    // Procedimientos, exámenes y tratamiento
    public List<FilaClinica> Procedimientos { get; set; } = [];
    public List<FilaClinica> Examenes { get; set; } = [];
    public List<FilaClinica> Informes { get; set; } = [];
    public List<FilaClinica> Istat { get; set; } = [];
    public List<FilaClinica> Vacunas { get; set; } = [];
    public List<FilaClinica> Fisioterapia { get; set; } = [];
    public List<FilaClinica> Autorizaciones { get; set; } = [];
    public List<FilaClinica> Productos { get; set; } = [];
    public List<FilaClinica> Transfusiones { get; set; } = [];
    public List<FilaClinica> MonitoreoTransfusiones { get; set; } = [];

    // Alta
    public List<FilaClinica> Receta { get; set; } = [];
    public List<FilaClinica> IndicacionesGenerales { get; set; } = [];
}

/// <summary>
/// Lee (solo SELECT) lo registrado en una orden por hospitalización, quirófano, exámenes y alta. Cada parte
/// se consulta por separado: un dato con formato inesperado no impide ver el resto.
/// </summary>
internal sealed class EpicrisisLector(ISqlDataService db, ILogger? logger, int idOrden, List<string> advertencias,
    object parametros, RelojServidor reloj)
{
    // La base es remota: varias lecturas a la vez evitan esperar una por una, sin acaparar conexiones.
    private readonly SemaphoreSlim _turno = new(6);

    public Task LeerAsync(EpicrisisDatos d) => Task.WhenAll(
        LeerIngresoAsync(d), LeerHospitalizacionAsync(d), LeerQuirofanoAsync(d), LeerAnestesiaAsync(d),
        LeerExamenesAsync(d), LeerTratamientoAsync(d));

    private Task LeerParteAsync(string parte, string sql, Action<List<FilaClinica>> asignar) => LeerAsync(parte, async () =>
    {
        var filas = await db.QueryAsync<dynamic>(sql, parametros);
        asignar(filas.Select(x => new FilaClinica((IDictionary<string, object>)x, reloj)).ToList());
    });

    /// <summary>Ejecuta una lectura; si falla, se avisa cuál fue y las demás siguen.</summary>
    public async Task LeerAsync(string parte, Func<Task> leer)
    {
        await _turno.WaitAsync();
        try { await leer(); }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Epicrisis orden {IdOrden}: no se pudo leer {Parte}.", idOrden, parte);
            lock (advertencias)
                if (!advertencias.Contains(parte)) advertencias.Add(parte);
        }
        finally { _turno.Release(); }
    }

    private static string Horas(string alias) =>
        string.Join(", ", Enumerable.Range(1, 24).Select(h => $"{alias}.txt{h} AS h{h}"));

    /// <summary>Condición SQL: alguna de las 24 casillas de la hoja tiene algo escrito.</summary>
    internal static string TieneHoras(string alias) =>
        $"LTRIM(CONCAT({string.Join(", ", Enumerable.Range(1, 24).Select(h => $"{alias}.txt{h}"))})) <> ''";

    private Task LeerIngresoAsync(EpicrisisDatos d) => Task.WhenAll(
        LeerParteAsync("Ficha médica de ingreso", """
            SELECT TOP 1 f.med_fecha AS FechaServidor, u.user_nombre AS Medico, f.med_tipoconsulta AS TipoConsulta,
                   f.med_motivo AS Motivo, f.med_anamnesis AS Anamnesis, f.med_antecedente AS Antecedente,
                   f.med_objetivo AS Objetivo, f.med_analisis AS Analisis, f.med_plan AS PlanClinico,
                   f.tratamiento AS Tratamiento, f.alimentacion AS Alimentacion, f.med_apuntes AS Apuntes,
                   f.observacionesyrecomendaciones AS Recomendaciones, f.pronosticotueri AS Pronostico,
                   f.peso AS Peso, f.temperatura AS Temperatura, f.frecuenciacardiaca AS FrecuenciaCardiaca,
                   f.frecuenciarespiratoria AS FrecuenciaRespiratoria, f.tiempollenadocapilar AS LlenadoCapilar,
                   f.deshidratacion AS Deshidratacion, f.indicecondicioncorporal AS CondicionCorporal, f.cp AS Pulso,
                   f.mucosas AS Mucosas, f.reflejotusigeno AS ReflejoTusigeno, f.auscultacion AS Auscultacion,
                   f.palpaciontiroides AS Tiroides, f.linfonodos AS Linfonodos, f.palpacionabdominal AS Abdomen,
                   f.pielyanexos AS Piel, f.cavidadoral AS CavidadOral, f.temperamento AS Temperamento, f.otros AS Otros
            FROM dbo.vt_fichamedica f
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = f.med_iduser
            WHERE f.med_orden = @IdOrden
            ORDER BY f.sec DESC
            """, x => d.FichaMedica = x),
        // Los números de orden antiguos no corresponden a los actuales: por eso también se exige el paciente.
        LeerParteAsync("Antecedentes", """
            SELECT a.antecedente_fecha AS Fecha, a.antecedente_descripcion AS Descripcion
            FROM dbo.vt_antecedentes a
            WHERE a.antecedente_orden = @IdOrden AND a.antecedente_nhcl = @Nhcl
              AND ISNULL(a.antecedente_estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(a.antecedente_descripcion)), '') IS NOT NULL
            ORDER BY a.antecedente_fecha, a.antecedente_id
            """, x => d.Antecedentes = x),
        LeerParteAsync("Diagnósticos", """
            SELECT CASE WHEN RTRIM(ISNULL(d.dig_tipo, 'D')) = 'P' THEN N'Presuntivo' ELSE N'Definitivo' END AS Tipo,
                   d.dig_codigoDiag AS Codigo, c.cie_diagnostico AS Nombre,
                   CAST(d.dig_descripcion AS varchar(max)) AS Descripcion
            FROM dbo.vt_diagnosticos d
            LEFT JOIN dbo.vt_cie10 c ON CAST(c.cie_codigo AS varchar(20)) = RTRIM(d.dig_codigoDiag)
            WHERE d.dig_id_orden = @IdOrden
            UNION ALL
            SELECT DISTINCT N'Quirúrgico', '', CAST(q.proddescripcion AS varchar(300)), ''
            FROM dbo.qvt_productosUtilizados q
            WHERE q.ordenId = @IdOrden AND q.tipo = 'D' AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
              AND NULLIF(LTRIM(RTRIM(q.proddescripcion)), '') IS NOT NULL
            """, x => d.Diagnosticos = x));

    private Task LeerHospitalizacionAsync(EpicrisisDatos d) => Task.WhenAll(
        LeerParteAsync("Evoluciones médicas", """
            SELECT e.idEvolucion AS Id, e.fecha AS Fecha, CASE WHEN e.fecha IS NULL THEN e.fechaRegistro END AS FechaServidor,
                   e.hora AS Hora, u.user_nombre AS Medico, e.descripcion AS Descripcion
            FROM dbo.vt_EvolucionMedico e
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = e.idUser
            WHERE e.idOrden = @IdOrden AND ISNULL(NULLIF(e.estadoEvolucion, ''), 'A') = 'A'
            ORDER BY e.fecha, e.idEvolucion
            """, x => d.Evoluciones = x),
        LeerParteAsync("Medicación de las evoluciones", """
            IF OBJECT_ID('dbo.vt_evolucion_medicinas', 'U') IS NOT NULL
                SELECT m.id_evolucion AS IdEvolucion, m.descripcion AS Producto, m.cantidad AS Cantidad,
                       pr.UNIDAD_MEDIDA AS Unidad, m.indicaciones AS Indicaciones
                FROM dbo.vt_evolucion_medicinas m
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr
                    ON pr.CODIGO = TRY_CAST(m.cod_producto AS int) AND pr.IDEMPRESA = @IdEmpresa
                WHERE m.id_orden = @IdOrden
                ORDER BY m.id
            """, x => d.MedicinasEvolucion = x),
        LeerParteAsync("Notas del personal", """
            SELECT i.fecha AS DiaServidor, i.hora AS Hora, i.observacion AS Texto, u.user_nombre AS Responsable,
                   CASE ISNULL(i.tipo, 'I') WHEN 'I' THEN N'Importante' WHEN 'O' THEN N'Observación' ELSE N'Nota' END AS Tipo
            FROM dbo.hvt_importante i
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = i.usuario
            WHERE i.idOrden = @IdOrden AND ISNULL(i.estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(i.observacion)), '') IS NOT NULL
            ORDER BY i.fecha, i.id
            """, x => d.Notas = x),
        LeerParteAsync("Observaciones por hora", """
            SELECT h.hora AS Fecha, CONVERT(varchar(5), h.hora, 108) AS Hora, h.observacion AS Texto,
                   u.user_nombre AS Responsable, N'Por hora' AS Tipo
            FROM dbo.hvt_observacioneshoras h
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = h.responsable
            WHERE h.idOrden = @IdOrden AND ISNULL(h.estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(h.observacion)), '') IS NOT NULL
            ORDER BY h.hora, h.id
            """, x => d.ObservacionesPorHora = x),
        // Los apuntes de la historia son del paciente, sin orden: después se toman los de la estancia.
        LeerParteAsync("Apuntes de la historia", """
            SELECT n.not_fecha AS Fecha, CAST(NULL AS varchar(5)) AS Hora, CAST(n.not_observacion AS varchar(max)) AS Texto,
                   u.user_nombre AS Responsable, N'Apunte' AS Tipo
            FROM dbo.vt_notas n
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = n.not_iduser
            WHERE n.not_nhcl = @Nhcl AND ISNULL(n.not_estado, 'A') = 'A' AND n.not_fecha >= @Desde
              AND LTRIM(CAST(n.not_observacion AS varchar(max))) <> ''
            ORDER BY n.not_fecha, n.not_id
            """, x => d.Apuntes = x),
        LeerParteAsync("Entregas de turno", """
            IF OBJECT_ID('dbo.clin_paso_turno', 'U') IS NOT NULL
                SELECT fecha AS Fecha, turno AS Turno, subjetivo AS Subjetivo, objetivo AS Objetivo, analisis AS Analisis,
                       plan_clinico AS PlanClinico, examenes_realizados AS Examenes, pendientes AS Pendientes,
                       alertas AS Alertas, entrega AS Entrega, recibe AS Recibe
                FROM dbo.clin_paso_turno WHERE id_orden = @IdOrden ORDER BY fecha, id
            """, x => d.Turnos = x),
        LeerParteAsync("Interconsultas", """
            IF OBJECT_ID('dbo.clin_interconsulta', 'U') IS NOT NULL
                SELECT fecha_solicitud AS Fecha, fecha_agendada AS FechaAgendada, tipo AS Tipo, detalle AS Detalle,
                       equipo_laboratorio AS Equipo, especialista AS Especialista, medico_solicitante AS Solicitante,
                       estado AS Estado, resultado_resumen AS Resultado
                FROM dbo.clin_interconsulta WHERE id_orden = @IdOrden ORDER BY fecha_solicitud, id
            """, x => d.Interconsultas = x),
        // El formulario de enfermería crea filas vacías para los nueve días: solo interesan las que tienen datos.
        LeerParteAsync("Signos vitales", """
            SELECT s.numFormulario AS Hoja, s.orden AS Casilla, COALESCE(s.fecha, f.fecha) AS Fecha, s.hora AS Hora,
                   s.temp AS Temperatura, s.pulso AS Pulso, s.resp AS Respiracion,
                   s.sistolica AS Sistolica, s.diastolica AS Diastolica
            FROM dbo.qvt_enfSignosVitales s
            OUTER APPLY (SELECT TOP 1 x.fecha FROM dbo.qvt_enfFechas x
                         WHERE x.idOrdenAtencion = s.idOrdenAtencion AND x.numFormulario = s.numFormulario
                           AND x.tipo = 'SIGNOS' AND x.orden = (s.orden + 1) / 2 ORDER BY x.sec DESC) f
            WHERE s.idOrdenAtencion = @IdOrden
              AND (ISNULL(s.temp, 0) > 0 OR ISNULL(s.pulso, 0) > 0
                   OR LTRIM(CONCAT(s.resp, s.sistolica, s.diastolica)) <> '')
            ORDER BY s.numFormulario, s.orden, s.sec
            """, x => d.SignosVitales = x),
        LeerParteAsync("Balance hídrico", """
            SELECT b.numFormulario AS Hoja, b.orden AS Dia, COALESCE(b.fecha, f.fecha) AS Fecha, b.parental AS Parenteral,
                   b.oral AS Oral, b.totalIng AS TotalIngresos, b.orina AS Orina, b.drenaje AS Drenaje, b.otros AS Otros,
                   b.totalElm AS TotalEgresos
            FROM dbo.qvt_enfBalanceHidrico b
            OUTER APPLY (SELECT TOP 1 x.fecha FROM dbo.qvt_enfFechas x
                         WHERE x.idOrdenAtencion = b.idOrdenAtencion AND x.numFormulario = b.numFormulario
                           AND x.tipo = 'SIGNOS' AND x.orden = b.orden ORDER BY x.sec DESC) f
            WHERE b.idOrdenAtencion = @IdOrden
            ORDER BY b.numFormulario, b.orden, b.sec
            """, x => d.BalanceHidrico = x),
        LeerParteAsync("Mediciones y cuidados diarios", """
            SELECT m.numFormulario AS Hoja, m.orden AS Dia, COALESCE(m.fecha, f.fecha) AS Fecha, m.peso AS Peso,
                   m.dieta AS Dieta, m.numComidas AS Comidas,
                   m.numDeposiciones AS Deposiciones, m.aseo AS Aseo, m.actividadFisica AS Movilizacion,
                   m.recanalizacion AS Vendajes, m.cambioSonda AS CambioSonda, m.responsable AS Responsable
            FROM dbo.qvt_enfMediciones m
            OUTER APPLY (SELECT TOP 1 x.fecha FROM dbo.qvt_enfFechas x
                         WHERE x.idOrdenAtencion = m.idOrdenAtencion AND x.numFormulario = m.numFormulario
                           AND x.tipo = 'SIGNOS' AND x.orden = m.orden ORDER BY x.sec DESC) f
            WHERE m.idOrdenAtencion = @IdOrden
              AND LTRIM(CONCAT(m.peso, m.dieta, m.numComidas, m.numDeposiciones, m.aseo, m.actividadFisica,
                               m.recanalizacion, m.cambioSonda)) <> ''
            ORDER BY m.numFormulario, m.orden, m.sec
            """, x => d.Mediciones = x),
        LeerParteAsync("Monitoreo de 24 horas", $"""
            SELECT b.hoja AS Hoja, b.fecha AS Fecha, b.fila AS Fila, b.item AS Parametro, {Horas("b")}
            FROM dbo.hvt_bloqueMonitoreo b
            WHERE b.idorden = @IdOrden AND {TieneHoras("b")}
            ORDER BY b.hoja, b.fila, b.id
            """, x => d.Monitoreo = x),
        LeerParteAsync("Medicación de la ficha", $"""
            SELECT b.hoja AS Hoja, b.dia AS Dia, b.fecha AS Fecha, b.medicacion AS Nombre, b.mgkg AS MgKg, b.ml AS Ml,
                   v.via AS Via, r.des_ritmo AS Ritmo, c.condicion AS Condicion, b.peso AS Peso,
                   u.user_nombre AS Responsable, {Horas("b")}
            FROM dbo.hvt_bloque1ficha b
            LEFT JOIN dbo.qvt_via v ON v.id = b.via
            LEFT JOIN dbo.hvt_ritmo r ON r.id = b.ritmo
            LEFT JOIN dbo.hvt_condicion c ON c.id = b.condicion
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden
            ORDER BY b.hoja, b.fila, b.id
            """, x => d.MedicacionFicha = x),
        LeerParteAsync("Alimentación de la ficha", $"""
            SELECT b.hoja AS Hoja, b.dia AS Dia, b.fecha AS Fecha, b.alimentacion AS Nombre, b.cald AS KcalDia,
                   b.calv AS KcalVez, b.gr AS Gramos, r.des_ritmo AS Ritmo, c.condicion AS Condicion, b.peso AS Peso,
                   u.user_nombre AS Responsable, {Horas("b")}
            FROM dbo.hvt_bloque2ficha b
            LEFT JOIN dbo.hvt_ritmo r ON r.id = b.ritmo
            LEFT JOIN dbo.hvt_condicion c ON c.id = b.condicion
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden
            ORDER BY b.hoja, b.fila, b.id
            """, x => d.AlimentacionFicha = x),
        LeerParteAsync("Fluidoterapia de la ficha", $"""
            SELECT b.hoja AS Hoja, b.dia AS Dia, b.fecha AS Fecha, b.fluidoterapia AS Nombre, b.mpd AS Mpd,
                   b.mldia AS MlDia, b.mlh AS MlHora, b.gotas AS Gotas, c.condicion AS Condicion, b.peso AS Peso,
                   u.user_nombre AS Responsable, {Horas("b")}
            FROM dbo.hvt_bloque3ficha b
            LEFT JOIN dbo.hvt_condicion c ON c.id = b.condicion
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden
            ORDER BY b.hoja, b.fila, b.id
            """, x => d.FluidosFicha = x),
        LeerParteAsync("Detalle de la ficha de hospitalización", """
            IF OBJECT_ID('dbo.hvt_ficha_hospitalizacion_detalle', 'U') IS NOT NULL
                SELECT hoja AS Hoja, datos AS Datos
                FROM dbo.hvt_ficha_hospitalizacion_detalle WHERE idorden = @IdOrden ORDER BY hoja
            """, x => d.DetallesFicha = x),
        LeerParteAsync("Fotos y archivos de seguimiento", """
            IF OBJECT_ID('dbo.vt_archivoSeguimientoClinico', 'U') IS NOT NULL
                SELECT DATEADD(hour, -5, a.FechaUtc) AS Fecha, a.Origen, a.Momento, a.Seguimiento, a.Estado,
                       a.Observacion, a.Nombre
                FROM dbo.vt_archivoSeguimientoClinico a
                WHERE a.IdOrden = @IdOrden AND a.Nhcl = @Nhcl
                ORDER BY a.FechaUtc, a.Id
            """, x => d.ArchivosSeguimiento = x));

    private Task LeerQuirofanoAsync(EpicrisisDatos d) => Task.WhenAll(
        // Además de las agendadas en esta orden, las que tienen aquí sus registros de quirófano.
        LeerParteAsync("Cirugías", """
            SELECT c.sec AS IdCirugia, c.fechacirugia AS Fecha, c.horainicio AS HoraInicio, c.horafinalizacion AS HoraFin,
                   c.codprocedimiento AS IdProcedimiento, c.nomprocedimiento AS Procedimiento, c.nommedico AS Cirujano,
                   c.cirujanos_adicionales_nombres AS OtrosCirujanos, c.nomanestesiologo AS Anestesiologo,
                   c.nomayudante AS Ayudante, c.nomcirculante AS Circulante, c.intermitentes AS Intermitentes,
                   c.estado AS Estado,
                   RTRIM(ISNULL(s.codigo, '')) + ISNULL(' (' + NULLIF(RTRIM(p.piso_nombre), '') + ')', '') AS Sala
            FROM dbo.qvt_calendario_cirugias c
            LEFT JOIN dbo.qvt_salas_quirofano s ON s.id = c.id_sala
            LEFT JOIN dbo.vt_pisos p ON p.piso_id = s.id_piso
            WHERE c.id_orden = @IdOrden
               OR c.sec IN (
                    SELECT id_cirugia FROM dbo.qvt_Protocolo WHERE idOrden = @IdOrden AND id_cirugia > 0
                    UNION SELECT id_cirugia FROM dbo.qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden AND id_cirugia > 0
                    UNION SELECT id_cirugia FROM dbo.qvt_verificacion WHERE fichamedr = @IdOrden AND id_cirugia > 0)
            ORDER BY c.fechacirugia, c.horainicio, c.sec
            """, x => d.Cirugias = x),
        LeerParteAsync("Cirugías solicitadas", """
            IF OBJECT_ID('dbo.vt_cirugia_ordenes', 'U') IS NOT NULL
                SELECT cirO_fecha AS FechaServidor, cirO_idProdu AS IdProcedimiento, cirO_descripcion AS Nombre,
                       cirO_estado AS Estado, cirO_observaciones AS Observacion
                FROM dbo.vt_cirugia_ordenes
                WHERE cirO_id_orden = @IdOrden AND cirO_nhcl = @Nhcl AND ISNULL(cirO_estado, '') <> 'ANULADA'
                ORDER BY sec
            """, x => d.CirugiasSolicitadas = x),
        LeerParteAsync("Protocolo quirúrgico", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, fecha AS Fecha, tipoCirugia AS Caracter, principal AS Principal,
                   incision AS Incision, hallazgos AS Hallazgos, procedimientoQuir AS Tecnica, sintesis AS Sintesis,
                   complicaciones AS Complicaciones, sangrado AS Sangrado, drenaje AS Drenaje, muestra AS Muestra,
                   fechaMuestra AS FechaMuestra, congelacion AS Congelacion, fechaConge AS FechaCongelacion,
                   horaInicio AS HoraInicio, horaFin AS HoraFin, duracionMinutos AS Duracion,
                   fechaInicioReal AS InicioReal, fechaFinReal AS FinReal
            FROM dbo.qvt_Protocolo WHERE idOrden = @IdOrden ORDER BY id
            """, x => d.Protocolos = x),
        LeerParteAsync("Enfermería de quirófano", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, fecha AS FechaServidor, posicion AS Posicion, observaciones1 AS Observaciones,
                   condicionpiel AS Piel, localizacionplaca AS Placa, materialdejado AS MaterialDejado,
                   casocontaminado AS Herida, transferidoa AS Traslado, complicaciones AS Complicaciones,
                   drenajes AS Drenajes, aposito AS Aposito, tapones AS Tapones
            FROM dbo.qvt_ingresocirugia WHERE id_orden = @IdOrden ORDER BY sec
            """, x => d.IngresosQuirofano = x),
        LeerParteAsync("Pausa de seguridad", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, fechar AS FechaServidor, horar AS Hora,
                   rpta1, rpta3, rpta4, rpta5, rpta6, rpta7, rpta8, rpta9, rpta10, rpta14, rpta15, rpta16,
                   rpta18, rpta19, rpta20, rpta21,
                   eventosCriticos AS EventosCriticos, tiempoOperacion AS TiempoOperacion, perdidaSangre AS PerdidaSangre,
                   problemaEspecifico AS ProblemaEspecifico, problemasInstrumental AS ProblemasInstrumental,
                   aspectosRecuperacion AS AspectosRecuperacion
            FROM dbo.qvt_verificacion WHERE fichamedr = @IdOrden ORDER BY id
            """, x => d.Pausas = x),
        LeerParteAsync("Lista de verificación preoperatoria", """
            SELECT fechar AS Fecha, preparado AS PreparadoPor, rpta1 AS Formularios, rpta2 AS Consentimiento,
                   rpta3 AS Laboratorio, rpta4 AS RayosX, rpta5 AS Ekg, rpta6 AS ViaEndovenosa, alergias AS Alergias,
                   presion AS Presion, pulso AS Pulso, saturacion AS Saturacion, peso AS Peso, talla AS Talla,
                   miccion AS Miccion, obsintravenosa AS DetalleVia, premedicacion AS Premedicacion,
                   protesis AS Protesis, observaciones AS Observaciones
            FROM dbo.qvt_checkpreoperatorio WHERE fichamedr = @IdOrden ORDER BY id
            """, x => d.Preoperatorios = x),
        LeerParteAsync("Equipo quirúrgico", """
            SELECT COALESCE(NULLIF(LTRIM(RTRIM(t.tipo)), ''), t.observacion) AS Funcion,
                   CASE WHEN ISNULL(t.esExterno, 0) = 1 OR ISNULL(t.idUsuario, 0) <= 0
                        THEN t.nombreExterno ELSE u.user_nombre END AS Nombre
            FROM dbo.qvt_team t
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = t.idUsuario
            WHERE t.idOrden = @IdOrden AND ISNULL(t.estado, 'A') = 'A'
            ORDER BY t.principal DESC, t.sec
            """, x => d.Equipo = x),
        LeerParteAsync("Signos en recuperación", """
            SELECT r.fechar AS Fecha, r.horar AS Hora, r.pulso AS Pulso, r.sistolica AS Sistolica, r.diastolica AS Diastolica,
                   r.presionm AS Media, r.respiracion AS Respiracion, r.temperatura AS Temperatura, r.oxigeno AS Oxigeno,
                   r.saturacion AS Saturacion, u.user_nombre AS Responsable
            FROM dbo.qvt_recuperacion r
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = r.usuario
            WHERE r.idOrden = @IdOrden AND ISNULL(r.estado, 'A') = 'A'
            ORDER BY r.fechar, r.id
            """, x => d.Recuperacion = x),
        LeerParteAsync("Líquidos en recuperación", """
            SELECT l.fecha AS Fecha, l.hora AS Hora, l.descripcion AS Descripcion, l.observaciones AS Observaciones,
                   CASE WHEN l.tipo = 'E' THEN N'Eliminado' ELSE N'Administrado' END AS Tipo
            FROM dbo.qvt_ingliqadm l
            WHERE l.idOrden = @IdOrden AND ISNULL(l.estado, 'A') = 'A'
            ORDER BY l.fecha, l.id
            """, x => d.LiquidosRecuperacion = x),
        LeerParteAsync("Observaciones en recuperación", """
            SELECT o.fecha AS FechaServidor, CASE WHEN CAST(o.fecha AS time) = '00:00' THEN o.hora END AS Hora,
                   o.observacion AS Texto, u.user_nombre AS Responsable
            FROM dbo.qvt_observaciones_recuperacion o
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.usuario
            WHERE o.idOrden = @IdOrden AND ISNULL(o.estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(o.observacion)), '') IS NOT NULL
            ORDER BY o.fecha, o.id
            """, x => d.ObservacionesRecuperacion = x),
        LeerParteAsync("Salida de recuperación", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, fechahorasal AS Fecha, destino AS Destino,
                   ind, obsind, sig, obssig, apo, obsapo, liq, obsliq, son, obsson, drenes, obsdrenes,
                   drena, obsdrena, sng, obssng, otros, obsotros
            FROM dbo.qvt_post_operatorio WHERE idOrden = @IdOrden ORDER BY id
            """, x => d.SalidasRecuperacion = x));

    private Task LeerAnestesiaAsync(EpicrisisDatos d) => Task.WhenAll(
        LeerParteAsync("Evaluación preanestésica", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, fechaingreso AS FechaServidor, riesgo AS Asa, Ebueno, Edeprimido, Einsuficiente,
                   InformacionEspecial, GrupoSanguineo, hematologico, quimicasanguinea, uroanalisis,
                   sistemarespiratorio, sistemacirculatorio, sistemanervioso, sistemasotros, anestesiasanteriores,
                   terapiaanterior, ultimaingestion, horadolor, firma AS Responsable
            FROM dbo.qvt_preanestesia WHERE orden = @IdOrden ORDER BY idPreAnestesico
            """, x => d.Preanestesias = x),
        LeerParteAsync("Monitorización de la operación", """
            SELECT ISNULL(id_cirugia, 0) AS IdCirugia, procedimiento AS Procedimiento, datos_json AS Datos
            FROM dbo.qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden ORDER BY id
            """, x => d.Monitorizaciones = x),
        LeerParteAsync("Hoja de anestesia", """
            SELECT r.idRegistro AS IdRegistro, ISNULL(r.id_cirugia, 0) AS IdCirugia, r.fecha AS Fecha, r.asa AS Asa,
                   r.horaInicio AS HoraInicio, r.horaFin AS HoraFin, r.firma AS Responsable,
                   v.mascaraFacial, v.cateterNasal, v.M_laringea, v.numMascaralaringea, v.Traqueotomo, v.intubOral,
                   v.intubNasal, v.NumTubo, v.intubBalon, v.nIntentos, v.volTidal, v.FR, v.o2,
                   m.EKG, m.SPO2, m.CO2ET, m.PVC, m.S_Vesical, m.SNG, m.T AS Temp, m.OTRA, m.PANI, m.Analizador_gases, m.gasometria,
                   t.general, t.regional, t.epidural, t.sedacion, t.local, t.induccion, t.mantenimiento, t.bloqueo_nervio, t.bloqueo_plexo,
                   e.espontanea, e.mecanica, e.asistida, e.peep,
                   i.dextrosa, i.s_salina_09, i.l_ringer, i.sangre, i.plasma, i.expansor, i.manitol, i.otros AS otrosIngresos,
                   g.sangrado, g.diuresis, g.p_insensibles, g.otros AS otrosEgresos,
                   u.duracionAnestesiaHoras, u.duracionAnestesiaMinutos, u.duracionCirugiaHoras, u.duracionCirugiaMin, u.comentarios
            FROM dbo.qvt_RegistroAnestesia r
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_ManejoViaAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) v
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_MonitoreoAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) m
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_tecnicaAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) t
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_ventilacionAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) e
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_IngresosAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) i
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_egresosAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) g
            OUTER APPLY (SELECT TOP 1 * FROM dbo.qvt_duracionAnestesia x WHERE x.idRegistro = r.idRegistro ORDER BY x.id DESC) u
            WHERE r.idOrden = @IdOrden
            ORDER BY r.idRegistro
            """, x => d.RegistrosAnestesia = x),
        LeerParteAsync("Gráfica de anestesia", $"""
            SELECT g.idRegistro AS IdRegistro, ISNULL(g.numFormulario, 1) AS Hoja, g.orden AS Casilla,
                   g.presionSistolica AS Sistolica, g.presionDiastolica AS Diastolica, g.tesionArterialMedia AS Media,
                   g.frecuenciaCardiaca AS FrecuenciaCardiaca, g.temperatura AS Temperatura, g.O2L AS Saturacion, g.etco2 AS Etco2,
                   {string.Join(", ", Enumerable.Range(1, 15).Select(n => $"g.valorDescripcion{n} AS agente{n}"))}
            FROM dbo.qvt_graficaAnestesia g
            WHERE g.idRegistro IN (SELECT idRegistro FROM dbo.qvt_RegistroAnestesia WHERE idOrden = @IdOrden)
            ORDER BY g.idRegistro, Hoja, g.orden, g.id
            """, x => d.GraficaAnestesia = x),
        LeerParteAsync("Gráfica de anestesia", $"""
            SELECT ISNULL(numFormulario, 1) AS Hoja,
                   {string.Join(", ", Enumerable.Range(1, 15).Select(n => $"descripcion{n} AS agente{n}"))}
            FROM dbo.qvt_graficaDescripcion WHERE idOrden = @IdOrden ORDER BY sec
            """, x => d.AgentesAnestesia = x),
        LeerParteAsync("Gráfica de anestesia", $"""
            SELECT TOP 1 {string.Join(", ", Enumerable.Range(1, 16).Select(n => $"tiempo{n}"))}
            FROM dbo.qvt_graficaAnestesiaTiempo WHERE idOrden = @IdOrden ORDER BY sec DESC
            """, x => d.HorasAnestesia = x));

    private Task LeerExamenesAsync(EpicrisisDatos d) => Task.WhenAll(
        LeerParteAsync("Procedimientos", """
            SELECT p.proc_fecha AS FechaServidor, CAST(NULL AS datetime) AS Fecha, pr.NOMBRE AS Nombre,
                   p.proc_cantidad AS Cantidad, p.proc_observaciones AS Observacion
            FROM dbo.vt_procedimientos p
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = p.proc_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE p.proc_idOrden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(p.proc_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            UNION ALL
            SELECT NULL, q.fecha, q.proddescripcion, NULL, N'Realizado en quirófano'
            FROM dbo.qvt_productosUtilizados q
            WHERE q.ordenId = @IdOrden AND q.tipo = 'P' AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
            """, x => d.Procedimientos = [.. x.OrderBy(p => p.Fecha("Fecha") ?? DateTime.MaxValue)]),
        LeerParteAsync("Exámenes", """
            SELECT l.sec AS Id, N'Laboratorio' AS Area, l.labO_fecha AS FechaServidor, pr.NOMBRE AS Nombre,
                   l.labO_estado AS Estado, l.labO_observaciones AS Observacion
            FROM dbo.vt_labOrdenes l
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = l.labO_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE l.labO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(l.labO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            UNION ALL
            SELECT r.sec, N'Imagen', r.rxO_fecha, pr.NOMBRE, r.rxO_estado, r.rxO_observaciones
            FROM dbo.vt_rxOrdenes r
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = r.rxO_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE r.rxO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(r.rxO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            ORDER BY FechaServidor
            """, x => d.Examenes = x),
        // Solo los informes enlazados a esta orden; los antiguos no indican de qué atención son.
        LeerParteAsync("Informes de exámenes", $"""
            SELECT i.*, f.form_nombre AS Formato
            FROM ({string.Join(" UNION ALL ", new[]
            {
                InformesDe("vt_labInformes", "labI", "Laboratorio", conExamen: true),
                InformesDe("vt_rxInformes", "rxI", "Imagen", conExamen: true),
                InformesDe("vt_ecoInformes", "ecoI", "Ecografía", conExamen: true),
                InformesDe("vt_endoInformes", "endoI", "Endoscopia", conExamen: false),
                InformesDe("vt_medInformes", "medI", "Informe médico", conExamen: false)
            })}) i
            LEFT JOIN dbo.vt_formatos f ON f.form_id = i.IdFormato
            ORDER BY i.FechaServidor
            """, x => d.Informes = x),
        // Las gasometrías i-STAT se guardan por paciente, sin orden: después se toman las de la estancia.
        LeerParteAsync("Exámenes i-STAT", """
            SELECT is_fecha AS Fecha, ph, pressure, oxygen, bicarbonato, carbon, base, saturation, lactato, sodio, potasio,
                   chloride, ionized, gap, hematocrito, hemoglobina, glucosa, urea, creatinina
            FROM dbo.vt_istat
            WHERE is_nhcl = @Nhcl AND ISNULL(is_estado, 'A') = 'A' AND is_fecha >= @Desde
            ORDER BY is_fecha, sec
            """, x => d.Istat = x),
        LeerParteAsync("Vacunas y desparasitación", """
            SELECT v.vacuna_fecha AS Fecha, v.vacuna_tipo AS Tipo, pr.NOMBRE AS Nombre,
                   v.vacuna_revacunacion AS Proxima, v.vacuna_observacion AS Observacion
            FROM dbo.vt_vacunas v
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = v.vacuna_idprod AND pr.IDEMPRESA = @IdEmpresa
            WHERE v.vacuna_orden = @IdOrden AND v.vacuna_nhcl = @Nhcl AND ISNULL(v.vacuna_estado, 'A') = 'A'
            ORDER BY v.vacuna_fecha, v.vacuna_id
            """, x => d.Vacunas = x),
        LeerParteAsync("Fisioterapia", """
            SELECT o.fisioO_fecha AS Fecha, pr.NOMBRE AS Nombre, o.fisioO_cantidad AS Cantidad,
                   o.fisioO_estado AS Estado, o.fisoO_observaciones AS Observacion
            FROM dbo.vt_fisioterapia_ordenes o
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = o.fisioO_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE o.fisioO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(o.fisioO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO', 'I')
            ORDER BY o.fisioO_fecha, o.sec
            """, x => d.Fisioterapia = x),
        LeerParteAsync("Consentimientos y autorizaciones", """
            SELECT a.autorizacion_fecha AS FechaServidor, a.autorizacion_archivo_nombre AS Archivo,
                   COALESCE(NULLIF(LTRIM(RTRIM(a.autorizacion_documento)), ''), a.autorizacion_tipo) AS Documento
            FROM dbo.vt_autorizaciones a
            WHERE a.autorizacion_orden = @IdOrden AND a.autorizacion_nhcl = @Nhcl
            ORDER BY a.autorizacion_fecha, a.autorizacion_id
            """, x => d.Autorizaciones = x));

    private static string InformesDe(string tabla, string prefijo, string area, bool conExamen) => $"""
        SELECT N'{area}' AS Area, {prefijo}_fecha AS FechaServidor, blazor_titulo AS Titulo, {prefijo}_html AS Html,
               CAST({prefijo}_informe AS varchar(max)) AS Archivo, {prefijo}_idFormato AS IdFormato,
               {(conExamen ? "blazor_sec_examen" : "CAST(NULL AS int)")} AS IdExamen
        FROM dbo.{tabla} WHERE blazor_id_orden = @IdOrden AND ISNULL(estado, 'A') = 'A'
        """;

    private Task LeerTratamientoAsync(EpicrisisDatos d) => Task.WhenAll(
        // Cantidad neta: lo entregado menos devoluciones y mermas, igual que en la prefactura.
        LeerParteAsync("Medicación e insumos aplicados", """
            WITH Salidas AS (
                SELECT Origen, IdRegistro,
                       SUM(CASE WHEN Cantidad - ISNULL(Devuelto, 0) - ISNULL(Merma, 0) > 0
                                THEN Cantidad - ISNULL(Devuelto, 0) - ISNULL(Merma, 0) ELSE 0 END) AS Neta
                FROM dbo.vt_salidaClinicaLote WHERE IdOrden = @IdOrden GROUP BY Origen, IdRegistro
            ),
            Consumos AS (
                SELECT q.id AS Id, CAST(NULL AS datetime) AS FechaServidor, q.fecha AS Fecha, CAST(q.hora AS varchar(50)) AS Hora,
                       RTRIM(ISNULL(q.modulo, '')) AS Modulo,
                       RTRIM(ISNULL(q.codigoprod, '')) AS Codigo, CAST(q.proddescripcion AS varchar(max)) AS Producto,
                       CAST(COALESCE(s.Neta, q.cantprod, 0) AS decimal(18,4)) AS Cantidad, CAST(NULL AS varchar(50)) AS Unidad,
                       CAST(q.via AS varchar(80)) AS Via, CAST(q.indicacionesprod AS varchar(max)) AS Indicaciones,
                       CAST(q.funcionario AS varchar(80)) AS Responsable
                FROM dbo.qvt_productosUtilizados q
                LEFT JOIN Salidas s ON s.Origen = 'QUI' AND s.IdRegistro = q.id
                WHERE q.ordenId = @IdOrden AND ISNULL(NULLIF(q.tipo, ''), 'M') = 'M'
                  AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
                UNION ALL
                SELECT m.id, v.Marca, m.fecha, CASE WHEN v.Marca IS NULL THEN m.hora END, RTRIM(ISNULL(m.modulo, '')),
                       RTRIM(ISNULL(m.codigoprod, '')), m.proddescripcion, CAST(COALESCE(s.Neta, m.cantprod, 0) AS decimal(18,4)),
                       NULLIF(LTRIM(RTRIM(m.med_medida)), ''), m.via, m.indicacionesprod, m.funcionario
                FROM dbo.hvt_cabMonitoreoMedBC m
                -- El despacho en mostrador es lo único de esta tabla que se fecha con el reloj de la base.
                CROSS APPLY (SELECT CASE WHEN m.via = 'MOSTRADOR' THEN TRY_CAST(CONCAT(CONVERT(varchar(10), m.fecha, 23), 'T', m.hora) AS datetime) END AS Marca) v
                LEFT JOIN Salidas s ON s.Origen = 'MON' AND s.IdRegistro = m.id
                WHERE m.ordenId = @IdOrden AND ISNULL(m.estado, 'A') = 'A' AND ISNULL(m.grupo, '') <> 'PENDIENTE'
                UNION ALL
                SELECT v.sec, v.med_fecha, NULL, NULL, 'Consulta', CAST(v.med_idProdu AS varchar(50)), v.med_otroMedicamento,
                       CAST(ISNULL(v.med_cantidad, 0) AS decimal(18,4)), NULL, NULL, v.med_indicaciones, NULL
                FROM dbo.vt_medicinas v
                WHERE v.med_id_orden = @IdOrden AND LTRIM(RTRIM(ISNULL(v.med_tipo, ''))) = 'C'
                  AND LTRIM(RTRIM(ISNULL(v.med_estado, ''))) IN ('Descargado', 'Administrado', 'Entregado')
            ),
            Catalogo AS (
                SELECT c.Codigo, p.NOMBRE, p.UNIDAD_MEDIDA
                FROM (SELECT DISTINCT Codigo FROM Consumos WHERE Codigo <> '') c
                CROSS APPLY (
                    SELECT TOP 1 x.NOMBRE, x.UNIDAD_MEDIDA
                    FROM VeterinariaFacturacion.dbo.PRODUCTO x
                    WHERE x.IDEMPRESA = @IdEmpresa
                      AND (x.CODIGO_PRINCIPAL = c.Codigo OR CAST(x.CODIGO AS varchar(50)) = c.Codigo)
                    ORDER BY CASE WHEN x.CODIGO_PRINCIPAL = c.Codigo THEN 0 ELSE 1 END
                ) p
            )
            SELECT c.Id, c.FechaServidor, c.Fecha, c.Hora, c.Modulo, c.Cantidad, c.Via, c.Indicaciones, c.Responsable,
                   COALESCE(NULLIF(LTRIM(RTRIM(c.Producto)), ''), k.NOMBRE, N'Producto') AS Producto,
                   COALESCE(c.Unidad, NULLIF(LTRIM(RTRIM(k.UNIDAD_MEDIDA)), '')) AS Unidad
            FROM Consumos c
            LEFT JOIN Catalogo k ON k.Codigo = c.Codigo
            WHERE c.Cantidad > 0
            """, x => d.Productos = x),
        LeerParteAsync("Transfusiones", """
            IF OBJECT_ID('dbo.clin_transfusion', 'U') IS NOT NULL
                SELECT id AS Id, fecha AS Fecha, producto AS Producto, conservacion AS Conservacion,
                       identificador_unidad AS Unidad, estado AS Estado, crossmatching AS Crossmatching,
                       grupo_receptor AS GrupoReceptor, grupo_donante AS GrupoDonante,
                       volumen_prescrito_ml AS Prescrito, volumen_administrado_ml AS Administrado,
                       velocidad_ml_hora AS Velocidad, hora_inicio AS Inicio, hora_fin AS Fin,
                       diagnostico_indicacion AS Indicacion, medico_responsable AS Medico,
                       doble_verificacion AS DobleVerificacion, observaciones AS Observaciones,
                       vga_inicio AS VgaInicio, vga_final AS VgaFinal, proteinas_inicio AS ProteinasInicio,
                       proteinas_final AS ProteinasFinal, albumina_inicio AS AlbuminaInicio, albumina_final AS AlbuminaFinal
                FROM dbo.clin_transfusion WHERE id_orden = @IdOrden ORDER BY fecha, id
            """, x => d.Transfusiones = x),
        LeerParteAsync("Transfusiones", """
            IF OBJECT_ID('dbo.clin_transfusion_monitoreo', 'U') IS NOT NULL
                SELECT m.id_transfusion AS IdTransfusion, m.fecha_hora AS Fecha, m.momento AS Momento, m.temperatura AS Temperatura,
                       m.frecuencia_cardiaca AS FrecuenciaCardiaca, m.frecuencia_respiratoria AS FrecuenciaRespiratoria,
                       m.pas AS Pas, m.pad AS Pad, m.pam AS Pam, m.tllc AS LlenadoCapilar, m.mucosas AS Mucosas,
                       m.estado_conciencia AS Conciencia, m.reacciones_adversas AS Reacciones, m.accion_tomada AS Accion,
                       m.otros AS Otros, m.responsable AS Responsable
                FROM dbo.clin_transfusion_monitoreo m
                JOIN dbo.clin_transfusion t ON t.id = m.id_transfusion
                WHERE t.id_orden = @IdOrden
                ORDER BY m.fecha_hora, m.id
            """, x => d.MonitoreoTransfusiones = x),
        // med_cantidad es lo recetado; med_cantidad1 y las observaciones son de la cola de Farmacia.
        LeerParteAsync("Receta", """
            SELECT COALESCE(NULLIF(LTRIM(RTRIM(p.NOMBRE)), ''), NULLIF(LTRIM(RTRIM(m.med_otroMedicamento)), ''), N'Medicamento') AS Medicamento,
                   m.med_cantidad AS Cantidad, p.UNIDAD_MEDIDA AS Unidad, m.med_indicaciones AS Indicaciones
            FROM dbo.vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = m.med_idProdu AND p.IDEMPRESA = @IdEmpresa
            WHERE m.med_id_orden = @IdOrden AND ISNULL(m.med_tipo, 'M') IN ('M', 'I')
            ORDER BY m.sec
            """, x => d.Receta = x),
        LeerParteAsync("Indicaciones generales", """
            SELECT CAST(indicag_detalle AS varchar(max)) AS Texto
            FROM dbo.vt_IndicacionesGenerales
            WHERE indicag_id_orden = @IdOrden AND indicag_nhcl = @Nhcl
            ORDER BY sec
            """, x => d.IndicacionesGenerales = x));
}
