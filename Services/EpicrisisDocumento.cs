using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Ordena lo leído de cada módulo en los ocho apartados de la epicrisis. La pantalla y el PDF muestran esta
/// misma estructura, así que lo que se agrega aquí aparece en los dos. Los datos vacíos o en cero no se listan.
/// </summary>
internal sealed partial class EpicrisisDocumento
{
    /// <summary>Con más filas que estas, una tabla se considera detalle extenso y va como anexo.</summary>
    private const int FilasEnCuerpo = 25;
    /// <summary>Tomas que entran en una tabla del detalle por hora sin que se amontonen.</summary>
    private const int TomasPorTabla = 16;

    private readonly EpicrisisResumenCompletoDto _r;
    private readonly EpicrisisDatos _d;
    private readonly ILogger? _logger;
    private readonly List<(int Hoja, DetalleFichaHospitalizacion Detalle)> _fichas = [];
    private readonly Dictionary<int, DateTime> _fechasHoja;
    private readonly List<GrupoQuirurgico> _cirugias;
    private readonly List<FilaClinica> _aplicados;
    /// <summary>Lo que Farmacia despachó al tutor: es para la casa, no se aplicó en la clínica.</summary>
    private readonly List<FilaClinica> _entregadosFarmacia;

    public EpicrisisDocumento(EpicrisisResumenCompletoDto resumen, EpicrisisDatos datos, ILogger? logger)
    {
        _r = resumen;
        _d = datos;
        _logger = logger;
        _fechasHoja = _d.MedicacionFicha.Concat(_d.AlimentacionFicha).Concat(_d.FluidosFicha).Concat(_d.Monitoreo)
            .Where(x => x.Fecha("Fecha") is not null)
            .GroupBy(x => x.Entero("Hoja"))
            .ToDictionary(g => g.Key, g => g.First().Fecha("Fecha")!.Value.Date);
        foreach (var fila in _d.DetallesFicha)
            Intentar("Detalle de la ficha de hospitalización", () =>
            {
                if (JsonSerializer.Deserialize<DetalleFichaHospitalizacion>(fila.Texto("Datos")) is { } detalle)
                    _fichas.Add((fila.Entero("Hoja"), detalle));
            });
        _cirugias = AgruparCirugias(_d);
        var porDestino = _d.Productos.ToLookup(p => p.Texto("Modulo") == "VentaFarmacia");
        (_aplicados, _entregadosFarmacia) = ([.. porDestino[false]], [.. porDestino[true]]);
    }

    public void Construir()
    {
        _r.TieneCirugia = _cirugias.Any(c => c.TieneRegistros) || _d.Recuperacion.Count > 0;
        _r.TieneHospitalizacion = _r.Ingreso?.Id > 0 || _fechasHoja.Count > 0 || _fichas.Count > 0
            || _d.SignosVitales.Count > 0 || _d.Mediciones.Count > 0 || _d.Turnos.Count > 0;

        _r.Secciones =
        [
            Seccion(CampoEpicrisis.ResumenIngreso, "Resumen de ingreso", "Ingreso",
                "Estado clínico al ingresar, hallazgos que no constan arriba...",
                ("Ficha médica de ingreso", ValoracionInicial), ("Antecedentes", Antecedentes),
                ("Diagnósticos", Diagnosticos), ("Ingreso a hospitalización", IngresoHospitalizacion),
                ("Datos de la ficha de hospitalización", DatosComplementariosFicha)),
            Seccion(CampoEpicrisis.EvolucionHospitalaria, "Evolución hospitalaria", "Evolución",
                "Síntesis de la respuesta clínica durante la estancia...",
                ("Evoluciones médicas", Evoluciones), ("Notas del personal", NotasDelPersonal),
                ("Entregas de turno", EntregasDeTurno), ("Interconsultas", Interconsultas),
                ("Hojas de hospitalización", HojasHospitalizacion), ("Signos vitales", SignosVitales),
                ("Monitoreo de 24 horas", Monitoreo24Horas), ("Monitoreo clínico de la ficha", MonitoreoFicha),
                ("Balance hídrico", BalanceHidrico), ("Mediciones y cuidados diarios", MedicionesDiarias),
                ("Exámenes de la ficha", ExamenesFicha), ("Fotos y archivos de seguimiento", ArchivosSeguimiento)),
            Seccion(CampoEpicrisis.ProcedimientosRealizados, "Cirugías, procedimientos y exámenes", "Cirugías y exámenes",
                "Cateterismo, sondajes, curaciones u otros procedimientos...",
                ("Cirugías", Cirugias), ("Cirugías solicitadas", CirugiasSolicitadas), ("Procedimientos", Procedimientos), ("Exámenes", Examenes),
                ("Informes de exámenes", InformesExamenes), ("Exámenes i-STAT", ExamenesIstat),
                ("Vacunas y desparasitación", Vacunas), ("Fisioterapia", Fisioterapia),
                ("Consentimientos y autorizaciones", Consentimientos)),
            Seccion(CampoEpicrisis.TratamientoIntrahospitalario, "Tratamiento intrahospitalario", "Tratamiento",
                "Resumen terapéutico o ajustes de dosis...",
                ("Medicación e insumos aplicados", ProductosAplicados), ("Medicación de la ficha", MedicacionFicha),
                ("Infusiones", Infusiones), ("Fluidoterapia", Fluidoterapia), ("Alimentación", Alimentacion),
                ("Vías, sondas y paseos", ViasSondasPaseos), ("Transfusiones", Transfusiones)),
            Seccion(CampoEpicrisis.Complicaciones, "Complicaciones y eventos", "Complicaciones",
                "Ninguna / detalle de complicaciones durante la estancia...",
                ("Fallecimiento", Fallecimiento), ("Complicaciones", Complicaciones)),
            Seccion(CampoEpicrisis.IndicacionesAlta, "Indicaciones al alta", "Alta",
                "Reposo, cuidados de herida, signos de alarma...",
                ("Indicaciones al alta", IndicacionesAlta), ("Receta", Receta), ("Entregas de Farmacia", EntregasFarmacia)),
            Seccion(CampoEpicrisis.RecomendacionesDieta, "Dieta y cuidados en casa", "Dieta",
                "Tipo de alimento, cantidades, restricciones...", ("Dieta al alta", DietaAlta)),
            Seccion(CampoEpicrisis.ObservacionesAdicionales, "Observaciones adicionales", "Observaciones",
                "Cualquier otra información para el tutor o el próximo control...")
        ];
        Intentar("Resumen para el asistente", () => _r.Registrado = Registrado());
    }

    private EpicrisisSeccionDto Seccion(CampoEpicrisis campo, string titulo, string corto, string ayuda,
        params (string Parte, Func<IEnumerable<EpicrisisBloqueDto>> Crear)[] partes)
    {
        var seccion = new EpicrisisSeccionDto { Campo = campo, Titulo = titulo, TituloCorto = corto, Ayuda = ayuda };
        // Un dato inesperado en una parte no debe ocultar las demás.
        foreach (var (parte, crear) in partes)
            Intentar(parte, () => seccion.Bloques.AddRange(crear().Where(b => b.TieneContenido).ToList()));
        return seccion;
    }

    private void Intentar(string parte, Action accion)
    {
        try { accion(); }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Epicrisis orden {IdOrden}: no se pudo mostrar {Parte}.", _r.IdOrden, parte);
            if (!_r.Advertencias.Contains(parte)) _r.Advertencias.Add(parte);
        }
    }

    // ====================================================================
    // 1. Resumen de ingreso
    // ====================================================================
    private IEnumerable<EpicrisisBloqueDto> ValoracionInicial()
    {
        if (_d.FichaMedica.FirstOrDefault() is not { } f) yield break;
        yield return new()
        {
            Titulo = "Valoración inicial",
            Detalle = Unir(Fecha(f.Fecha("Fecha")), f.Texto("Medico"), f.Texto("TipoConsulta")),
            Valores = Valores(
                ("Motivo de consulta", f.Texto("Motivo")), ("Anamnesis", f.Texto("Anamnesis")),
                ("Antecedentes", f.Texto("Antecedente")), ("Alimentación habitual", f.Texto("Alimentacion")),
                ("Examen objetivo", f.Texto("Objetivo")), ("Análisis", f.Texto("Analisis")),
                ("Plan", f.Texto("PlanClinico")), ("Tratamiento indicado", f.Texto("Tratamiento")),
                ("Recomendaciones", f.Texto("Recomendaciones")), ("Apuntes clínicos", f.Texto("Apuntes")),
                ("Pronóstico", f.Texto("Pronostico")))
        };
        yield return new()
        {
            Titulo = "Constantes al ingreso",
            Mosaico = true,
            Valores = Valores(
                ("Peso", Medida(f, "Peso", "kg")), ("Temperatura", Medida(f, "Temperatura", "°C")),
                ("F. cardíaca", Medida(f, "FrecuenciaCardiaca", "lpm")),
                ("F. respiratoria", Medida(f, "FrecuenciaRespiratoria", "rpm")),
                ("Llenado capilar", Medida(f, "LlenadoCapilar", "s")), ("Deshidratación", Medida(f, "Deshidratacion", "%")),
                ("Condición corporal", Medida(f, "CondicionCorporal", "/9")), ("Pulso", f.Texto("Pulso")))
        };
        yield return new()
        {
            Titulo = "Examen físico",
            Valores = Valores(
                ("Mucosas", f.Texto("Mucosas")), ("Reflejo tusígeno", f.Texto("ReflejoTusigeno")),
                ("Auscultación", f.Texto("Auscultacion")), ("Palpación de tiroides", f.Texto("Tiroides")),
                ("Linfonodos", f.Texto("Linfonodos")), ("Palpación abdominal", f.Texto("Abdomen")),
                ("Piel y anexos", f.Texto("Piel")), ("Cavidad oral", f.Texto("CavidadOral")),
                ("Temperamento", f.Texto("Temperamento")), ("Otros hallazgos", f.Texto("Otros")))
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Antecedentes()
    {
        yield return new()
        {
            Titulo = "Antecedentes y alertas del paciente",
            Valores = Valores([
                ("Alergias y observaciones", _d.ObservacionPaciente),
                ("Tipo de sangre", _d.TipoSangre),
                .. _d.Antecedentes.Select(a => ("Antecedente", (string?)a.Texto("Descripcion")))])
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Diagnosticos()
    {
        yield return Tabla("Diagnósticos", [("Tipo", 1.1f), ("Código", .8f), ("Diagnóstico", 5)],
            _d.Diagnosticos.Select(x => new[] { x.Texto("Tipo"), SinCero(x.Texto("Codigo")), NombreDiagnostico(x) }));
    }

    private static string NombreDiagnostico(FilaClinica x)
    {
        var (nombre, descripcion) = (x.Texto("Nombre"), x.Texto("Descripcion"));
        if (nombre.Length == 0) return descripcion.Length > 0 ? descripcion : "Diagnóstico registrado";
        return descripcion.Length == 0 || Iguales(nombre, descripcion) ? nombre : $"{nombre} — {descripcion}";
    }

    private IEnumerable<EpicrisisBloqueDto> IngresoHospitalizacion()
    {
        if (_r.Ingreso is not { Id: > 0 } ingreso) yield break;
        yield return new()
        {
            Titulo = "Ingreso a hospitalización",
            Detalle = Unir(Fecha(ingreso.FechaIngreso),
                Prefijo(ingreso.UbicacionJaula.TrimStart().StartsWith("jaula", StringComparison.OrdinalIgnoreCase) ? "" : "Jaula ", ingreso.UbicacionJaula)),
            Valores = Valores(("Indicaciones", ingreso.Indicaciones),
                ("Hidratación y fluidoterapia", ingreso.HidratacionFluidoterapia), ("Dieta y cuidados", ingreso.DietaCuidados))
        };
    }

    private IEnumerable<EpicrisisBloqueDto> DatosComplementariosFicha()
    {
        yield return ValoresDeFicha("Datos complementarios de la ficha", "Datos complementarios del paciente");
        yield return ValoresDeFicha("Prediagnósticos de la ficha", "Diagnóstico y prediagnósticos");
    }

    // ====================================================================
    // 2. Evolución hospitalaria
    // ====================================================================
    private IEnumerable<EpicrisisBloqueDto> Evoluciones()
    {
        var medicinas = _d.MedicinasEvolucion.ToLookup(m => m.Entero("IdEvolucion"));
        var evoluciones = _d.Evoluciones
            .Select(e => (Fila: e, Momento: Momento(e.Fecha("Fecha"), e.Texto("Hora"))))
            .OrderBy(e => e.Momento ?? DateTime.MaxValue).ThenBy(e => e.Fila.Entero("Id"))
            .Select((e, i) => new EpicrisisBloqueDto
            {
                Titulo = Unir($"Evolución {i + 1}", TextoMomento(e.Fila)),
                Detalle = e.Fila.Texto("Medico"),
                Texto = e.Fila.Texto("Descripcion"),
                Valores = Valores(("Medicación indicada", Lineas(medicinas[e.Fila.Entero("Id")]
                    .Select(m => Unir(m.Texto("Producto"), Cantidad(m), m.Texto("Indicaciones"))))))
            })
            .Where(e => e.TieneContenido).ToList();
        yield return new() { Titulo = Contar("Evoluciones médicas", evoluciones.Count), Partes = evoluciones };
    }

    private IEnumerable<EpicrisisBloqueDto> NotasDelPersonal()
    {
        var notas = _d.Notas.Concat(_d.ObservacionesPorHora).Concat(DuranteLaEstancia(_d.Apuntes))
            .OrderBy(n => Momento(n.Fecha("Fecha"), n.Texto("Hora")) ?? DateTime.MaxValue).ThenBy(n => n.Texto("Hora"))
            .Select(n => new[] { TextoMomento(n), n.Texto("Tipo"), n.Texto("Texto"), n.Texto("Responsable") }).ToList();
        yield return Tabla(Contar("Notas y observaciones del personal", notas.Count),
            [("Fecha", 1.3f), ("Tipo", .9f), ("Nota", 5), ("Responsable", 1.4f)], notas);
    }

    /// <summary>De lo que se guarda por paciente, sin orden, solo cuenta lo hecho durante la hospitalización.</summary>
    private IEnumerable<FilaClinica> DuranteLaEstancia(List<FilaClinica> filas)
    {
        if (!_r.TieneHospitalizacion || _r.FechaIngreso is not DateTime desde) return [];
        var hasta = _r.Epicrisis.FechaEgreso ?? _r.Alta?.Fecha ?? DateTime.MaxValue;
        return filas.Where(x => x.Fecha("Fecha") is DateTime f && f >= desde.Date && f <= hasta);
    }

    private IEnumerable<EpicrisisBloqueDto> EntregasDeTurno()
    {
        yield return new()
        {
            Titulo = Contar("Entregas de turno", _d.Turnos.Count),
            Partes = _d.Turnos.Select(t => new EpicrisisBloqueDto
            {
                Titulo = Unir(t.Texto("Turno"), Fecha(t.Fecha("Fecha"))),
                Detalle = Unir(Prefijo("Entrega: ", t.Texto("Entrega")), Prefijo("Recibe: ", t.Texto("Recibe"))),
                Valores = Valores(("Subjetivo", t.Texto("Subjetivo")), ("Objetivo", t.Texto("Objetivo")),
                    ("Análisis", t.Texto("Analisis")), ("Plan", t.Texto("PlanClinico")),
                    ("Exámenes realizados", t.Texto("Examenes")), ("Pendientes", t.Texto("Pendientes")),
                    ("Alertas", t.Texto("Alertas")))
            }).ToList()
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Interconsultas()
    {
        yield return new()
        {
            Titulo = Contar("Interconsultas", _d.Interconsultas.Count),
            Partes = _d.Interconsultas.Select(i => new EpicrisisBloqueDto
            {
                Titulo = Unir(i.Texto("Tipo"), Fecha(i.Fecha("Fecha"))),
                Estado = i.Texto("Estado"),
                Valores = Valores(("Detalle", i.Texto("Detalle")), ("Especialista", i.Texto("Especialista")),
                    ("Equipo o laboratorio", i.Texto("Equipo")), ("Solicitante", i.Texto("Solicitante")),
                    ("Agendada", Fecha(i.Fecha("FechaAgendada"))), ("Resultado", i.Texto("Resultado")))
            }).ToList()
        };
    }

    private IEnumerable<EpicrisisBloqueDto> HojasHospitalizacion()
    {
        var hojas = _d.MedicacionFicha.Concat(_d.AlimentacionFicha).Concat(_d.FluidosFicha)
            .GroupBy(x => x.Entero("Hoja")).OrderBy(g => g.Key)
            .Select(g => new[]
            {
                g.Key.ToString(), _fechasHoja.TryGetValue(g.Key, out var fecha) ? Fecha(fecha) : "",
                Primero(g, "Condicion"), Primero(g, "Peso") is { Length: > 0 } peso && peso != "0" ? $"{peso} kg" : "",
                string.Join(", ", g.Select(x => x.Texto("Responsable")).Where(x => x.Length > 0).Distinct())
            }).ToList();
        if (hojas.Any(h => h[2..].Any(x => x.Length > 0)))
            yield return Tabla(Contar("Hojas de hospitalización", hojas.Count),
                [("Hoja", .6f), ("Fecha", 1.2f), ("Condición", 1.4f), ("Peso", 1), ("Responsable", 2.4f)], hojas);
        else if (hojas.Count > 0)
            yield return new()
            {
                Titulo = "Hojas de hospitalización",
                Valores = Valores((hojas.Count == 1 ? "1 hoja" : $"{hojas.Count} hojas", EntreFechas(hojas[0][1], hojas[^1][1])))
            };
    }

    private IEnumerable<EpicrisisBloqueDto> SignosVitales()
    {
        var tomas = _d.SignosVitales.Select(s =>
        {
            var casilla = s.Entero("Casilla");
            return new[]
            {
                DiaEnfermeria(s, (casilla + 1) / 2),
                s.Texto("Hora") is { Length: > 0 } hora ? hora : casilla <= 0 ? "" : casilla % 2 == 1 ? "AM" : "PM",
                SinCero(s.Texto("Temperatura")), SinCero(s.Texto("Pulso")), SinCero(s.Texto("Respiracion")),
                Presion(s.Texto("Sistolica"), s.Texto("Diastolica"))
            };
        }).ToList();
        yield return Tabla(Contar("Signos vitales de enfermería", tomas.Count),
            [("Día", 1.6f), ("Turno", .8f), ("Temp. (°C)", 1), ("Pulso (lpm)", 1), ("F. resp. (rpm)", 1.1f), ("Presión (mmHg)", 1.2f)], tomas, claves: 2);
    }

    private IEnumerable<EpicrisisBloqueDto> BalanceHidrico()
    {
        var dias = _d.BalanceHidrico.Select(b =>
        {
            var (parenteral, oral) = (CantidadLibre(b.Texto("Parenteral")), CantidadLibre(b.Texto("Oral")));
            var (orina, drenaje, otros) = (CantidadLibre(b.Texto("Orina")), CantidadLibre(b.Texto("Drenaje")), CantidadLibre(b.Texto("Otros")));
            var ingresos = CantidadLibre(b.Texto("TotalIngresos")) is > 0 and var i ? i : (parenteral ?? 0) + (oral ?? 0);
            var egresos = CantidadLibre(b.Texto("TotalEgresos")) is > 0 and var e ? e : (orina ?? 0) + (drenaje ?? 0) + (otros ?? 0);
            return (Fila: b, ingresos, egresos);
        }).Where(x => x.ingresos != 0 || x.egresos != 0).Select(x => new[]
        {
            DiaEnfermeria(x.Fila, x.Fila.Entero("Dia")), SinCero(x.Fila.Texto("Parenteral")), SinCero(x.Fila.Texto("Oral")),
            Formato(x.ingresos), SinCero(x.Fila.Texto("Orina")), SinCero(x.Fila.Texto("Drenaje")), SinCero(x.Fila.Texto("Otros")),
            Formato(x.egresos), (x.ingresos - x.egresos).ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture)
        }).ToList();
        yield return Tabla(Contar("Balance hídrico (ml)", dias.Count),
            [("Día", 1.5f), ("Parenteral", 1), ("Vía oral", 1), ("Ingresos", 1), ("Orina", 1), ("Drenaje", 1), ("Otros", 1), ("Egresos", 1), ("Balance", 1)], dias);
    }

    private IEnumerable<EpicrisisBloqueDto> MedicionesDiarias()
    {
        yield return Tabla("Mediciones y cuidados diarios",
            [("Día", 1.4f), ("Peso (kg)", .8f), ("Dieta", 1.6f), ("Comidas", .8f), ("Deposiciones", 1), ("Aseo", 1), ("Movilización", 1.1f), ("Vendajes", 1), ("Cambio de sonda", 1), ("Responsable", 1.1f)],
            _d.Mediciones.Select(m => new[]
            {
                DiaEnfermeria(m, m.Entero("Dia")), SinCero(m.Texto("Peso")), m.Texto("Dieta"), m.Texto("Comidas"), m.Texto("Deposiciones"),
                m.Texto("Aseo"), m.Texto("Movilizacion"), m.Texto("Vendajes"), m.Texto("CambioSonda"), m.Texto("Responsable")
            }), claves: 1);
    }

    private IEnumerable<EpicrisisBloqueDto> Monitoreo24Horas()
    {
        var catalogo = MonitoreoHospitalarioSheetDto.CatalogoParametros.ToDictionary(p => p.Fila);
        return MonitoreoPorHora("Monitoreo de 24 horas", _d.Monitoreo.Select(m =>
        {
            var fila = m.Entero("Fila");
            var conocido = catalogo.TryGetValue(fila, out var p);
            // Desde la fila 22 el personal puede escribir su propio parámetro.
            var nombre = fila >= 22 && m.Texto("Parametro").Length > 0 ? m.Texto("Parametro")
                : conocido ? NombreConUnidad(p.Parametro, p.Unidad) : m.Texto("Parametro");
            return (m.Entero("Hoja"), fila, nombre, Horas(m));
        }));

        static string NombreConUnidad(string parametro, string unidad) =>
            unidad.Length == 0 || unidad.Contains(',') || unidad.EndsWith('.') ? parametro : $"{parametro} ({unidad})";
    }

    private IEnumerable<EpicrisisBloqueDto> MonitoreoFicha() =>
        MonitoreoPorHora("Monitoreo clínico de la ficha",
            FilasDeFicha("Monitoreo clínico").Select((f, i) => (f.Hoja, i, f.Campos[0], f.Horas)));

    /// <summary>
    /// Un resumen por parámetro (primera y última toma, mínimo y máximo) y, como anexo, cada hoja hora por hora.
    /// </summary>
    private IEnumerable<EpicrisisBloqueDto> MonitoreoPorHora(string titulo, IEnumerable<(int Hoja, int Fila, string Parametro, string[] Horas)> filas)
    {
        var lista = filas.Where(f => f.Horas.Any(h => h.Length > 0)).OrderBy(f => f.Hoja).ThenBy(f => f.Fila).ToList();
        if (lista.Count == 0) yield break;

        var resumen = lista.GroupBy(f => f.Parametro).OrderBy(g => g.Min(f => f.Fila)).Select(g =>
        {
            var tomas = g.SelectMany(f => f.Horas.Select((valor, i) => (f.Hoja, Hora: Matriz24HorasBaseDto.HorasOrden[i], Valor: valor)))
                .Where(t => t.Valor.Length > 0).ToList();
            var numeros = tomas.Select(t => Numero(t.Valor)).OfType<decimal>().ToList();
            // En un parámetro que se mide, la «x» solo marca la hora en que tocaba el control.
            if (numeros.Count > 0) tomas.RemoveAll(t => Iguales(t.Valor, "x"));
            return new[] { g.Key, tomas.Count.ToString(), Toma(tomas[0]), RangoDeTomas(tomas.Select(t => t.Valor).ToList(), numeros), tomas.Count > 1 ? Toma(tomas[^1]) : "" };
        }).ToList();
        yield return Tabla(titulo, [("Parámetro", 2), ("Tomas", .6f), ("Primera", 1.7f), ("Rango o valores", 1.9f), ("Última", 1.7f)], resumen);

        // Los días con pocas tomas comparten tabla: una por hoja gastaría media página en cada día.
        var tablas = new List<List<(int Hoja, int Casilla)>>();
        foreach (var hoja in lista.GroupBy(f => f.Hoja))
        {
            var casillas = Enumerable.Range(0, 24).Where(i => hoja.Any(f => f.Horas[i].Length > 0)).Select(i => (hoja.Key, i)).ToList();
            if (tablas.Count > 0 && tablas[^1].Count + casillas.Count <= TomasPorTabla && EsDiaPosterior(hoja.Key, tablas[^1][^1].Hoja))
                tablas[^1].AddRange(casillas);
            else tablas.Add(casillas);
        }
        yield return new() { Titulo = $"{titulo}: detalle por hora", Anexo = true, Partes = tablas.Select(DetallePorHora).ToList() };

        string Toma((int Hoja, int Hora, string Valor) t) => $"{t.Valor} ({MomentoDeHoja(t.Hoja, t.Hora)})";

        EpicrisisBloqueDto DetallePorHora(List<(int Hoja, int Casilla)> tomas)
        {
            var hojas = tomas.Select(x => x.Hoja).Distinct().ToList();
            var valores = lista.Where(f => hojas.Contains(f.Hoja)).GroupBy(f => f.Parametro).OrderBy(g => g.Min(f => f.Fila));
            return Tabla(hojas.Count == 1 ? NombreHoja(hojas[0]) : $"Hojas {Rangos(hojas)}",
                [("Parámetro", 4.2f), .. tomas.Select(x => (hojas.Count == 1
                    ? $"{Matriz24HorasBaseDto.HorasOrden[x.Casilla]:00}" : MomentoDeHoja(x.Hoja, Matriz24HorasBaseDto.HorasOrden[x.Casilla]), 1f))],
                valores.Select(g => tomas.Select(x => string.Join(" / ", g.Where(f => f.Hoja == x.Hoja)
                    .Select(f => f.Horas[x.Casilla]).Where(v => v.Length > 0))).Prepend(g.Key).ToArray()));
        }
    }

    /// <summary>Mínimo y máximo de lo que se mide; de lo que se describe, los valores más repetidos.</summary>
    private static string RangoDeTomas(List<string> tomas, List<decimal> numeros)
    {
        if (numeros.Count * 2 > tomas.Count) return Rango(numeros);
        var presiones = tomas.Select(t => PresionEscrita().Match(t)).Where(m => m.Success).ToList();
        if (presiones.Count * 2 > tomas.Count)
            return $"{Rango(presiones.Select(m => decimal.Parse(m.Groups[1].Value)))} / {Rango(presiones.Select(m => decimal.Parse(m.Groups[2].Value)))}";
        var valores = tomas.GroupBy(t => t, StringComparer.OrdinalIgnoreCase).OrderByDescending(v => v.Count())
            .Select(v => v.Count() > 1 ? $"{v.Key} ×{v.Count()}" : v.Key).ToList();
        return string.Join(", ", valores.Take(4)) + (valores.Count > 4 ? "…" : "");

        static string Rango(IEnumerable<decimal> n) => n.Min() == n.Max() ? Formato(n.Min()) : $"{Formato(n.Min())} – {Formato(n.Max())}";
    }

    private IEnumerable<EpicrisisBloqueDto> ExamenesFicha()
    {
        yield return ValoresDeFicha("Examen clínico de la ficha", "Examen clínico");
        yield return ValoresDeFicha("Control ecográfico", "Control ecográfico y observaciones");
        foreach (var bloque in TablasDeFicha("Control ecográfico torácico", [("Zona", 2)],
                     FilasDeFicha("Control ecográfico torácico"))) yield return bloque;
    }

    private IEnumerable<EpicrisisBloqueDto> ArchivosSeguimiento()
    {
        yield return Tabla(Contar("Fotos y archivos de seguimiento", _d.ArchivosSeguimiento.Count),
            [("Fecha", 1.3f), ("Origen", 1.2f), ("Seguimiento", 2), ("Estado", 1), ("Observación", 2), ("Archivo", 2)],
            _d.ArchivosSeguimiento.Select(a => new[]
            {
                Fecha(a.Fecha("Fecha")), Unir(a.Texto("Origen"), a.Texto("Momento")), a.Texto("Seguimiento"),
                a.Texto("Estado"), a.Texto("Observacion"), a.Texto("Nombre")
            }), aclaracion: "Los archivos se abren desde la evolución o la cirugía donde se adjuntaron.");
    }

    // ====================================================================
    // 3. Procedimientos y exámenes (las cirugías están en EpicrisisDocumento.Cirugias.cs)
    // ====================================================================
    private IEnumerable<EpicrisisBloqueDto> Procedimientos()
    {
        yield return Tabla(Contar("Procedimientos", _d.Procedimientos.Count),
            [("Fecha", 1.2f), ("Procedimiento", 3), ("Cantidad", .8f), ("Observación", 2.6f)],
            _d.Procedimientos.Select(p => new[]
            {
                Fecha(p.Fecha("Fecha")), NombreEstudio(p, "Procedimiento"), p.Entero("Cantidad") > 1 ? p.Texto("Cantidad") : "", ObservacionEstudio(p)
            }));
    }

    private IEnumerable<EpicrisisBloqueDto> Examenes()
    {
        var conInforme = _d.Informes.Where(i => i.Entero("IdExamen") > 0).Select(i => (i.Texto("Area") == "Laboratorio", i.Entero("IdExamen"))).ToHashSet();
        yield return Tabla(Contar("Exámenes de laboratorio e imagen", _d.Examenes.Count),
            [("Fecha", 1.2f), ("Área", 1), ("Examen", 3), ("Estado", 1.2f), ("Observación", 2)],
            _d.Examenes.Select(x => new[]
            {
                Fecha(x.Fecha("Fecha")), x.Texto("Area"), NombreEstudio(x, "Examen"),
                conInforme.Contains((x.Texto("Area") == "Laboratorio", x.Entero("Id"))) ? "Con informe" : EstadoExamen(x.Texto("Estado")),
                ObservacionEstudio(x)
            }));
    }

    private IEnumerable<EpicrisisBloqueDto> InformesExamenes()
    {
        var examenes = _d.Examenes.ToLookup(x => (x.Texto("Area") == "Laboratorio", x.Entero("Id")), x => NombreEstudio(x, ""));
        yield return new()
        {
            Titulo = Contar("Informes de resultados", _d.Informes.Count),
            Partes = _d.Informes.Select(i =>
            {
                var texto = TextoInforme(i.Texto("Html"));
                var examen = examenes[(i.Texto("Area") == "Laboratorio", i.Entero("IdExamen"))].FirstOrDefault();
                return new EpicrisisBloqueDto
                {
                    Titulo = new[] { i.Texto("Titulo"), examen, i.Texto("Formato") }.FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "Informe",
                    Detalle = Unir(i.Texto("Area"), Fecha(i.Fecha("Fecha"))),
                    Texto = texto.Length > 0 ? texto
                        : i.Texto("Archivo").Length > 0 ? "El resultado está en el archivo adjunto del informe."
                        : "Informe creado, todavía sin resultados escritos."
                };
            }).ToList()
        };
    }

    private IEnumerable<EpicrisisBloqueDto> ExamenesIstat()
    {
        var tomas = DuranteLaEstancia(_d.Istat).ToList();
        if (tomas.Count == 0) yield break;

        (string Nombre, string Columna)[] parametros =
        [
            ("pH", "ph"), ("pCO2", "pressure"), ("pO2", "oxygen"), ("HCO3", "bicarbonato"), ("TCO2", "carbon"), ("Exceso de base", "base"),
            ("sO2", "saturation"), ("Lactato", "lactato"), ("Sodio", "sodio"), ("Potasio", "potasio"), ("Cloro", "chloride"),
            ("Calcio iónico", "ionized"), ("Brecha aniónica", "gap"), ("Hematocrito", "hematocrito"), ("Hemoglobina", "hemoglobina"),
            ("Glucosa", "glucosa"), ("Urea", "urea"), ("Creatinina", "creatinina")
        ];
        yield return new()
        {
            Titulo = Contar("Exámenes i-STAT durante la estancia", tomas.Count),
            Partes = tomas.Chunk(6).Select(grupo => Tabla("",
                [("Parámetro", 1.5f), .. grupo.Select(t => (Fecha(t.Fecha("Fecha")), 1f))],
                parametros.Select(p => grupo.Select(t => t.Texto(p.Columna)).Prepend(p.Nombre).ToArray())
                    .Where(f => f.Skip(1).Any(v => v.Length > 0)))).ToList()
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Vacunas()
    {
        yield return Tabla(Contar("Vacunas y desparasitación", _d.Vacunas.Count),
            [("Fecha", 1.2f), ("Tipo", 1.2f), ("Producto", 3), ("Próxima dosis", 1.2f), ("Observación", 2)],
            _d.Vacunas.Select(v => new[]
            {
                Fecha(v.Fecha("Fecha")), v.Texto("Tipo"), NombreEstudio(v, "Vacuna"), Fecha(v.Fecha("Proxima")), ObservacionEstudio(v)
            }));
    }

    private IEnumerable<EpicrisisBloqueDto> Fisioterapia()
    {
        yield return Tabla(Contar("Fisioterapia", _d.Fisioterapia.Count),
            [("Fecha", 1.2f), ("Sesión", 3), ("Cantidad", .8f), ("Estado", 1.2f), ("Observación", 2)],
            _d.Fisioterapia.Select(f => new[]
            {
                Fecha(f.Fecha("Fecha")), NombreEstudio(f, "Fisioterapia"), f.Entero("Cantidad") > 1 ? f.Texto("Cantidad") : "",
                f.Texto("Estado").Length > 1 ? EstadoExamen(f.Texto("Estado")) : "", ObservacionEstudio(f)
            }));
    }

    private IEnumerable<EpicrisisBloqueDto> Consentimientos()
    {
        yield return Tabla(Contar("Consentimientos y autorizaciones", _d.Autorizaciones.Count),
            [("Fecha", 1.2f), ("Documento", 5), ("Documento firmado", 1.6f)],
            _d.Autorizaciones.Select(a => new[] { Fecha(a.Fecha("Fecha")), a.Texto("Documento"), a.Texto("Archivo").Length > 0 ? "Adjunto" : "Sin adjuntar" }));
    }

    // ====================================================================
    // 4. Tratamiento intrahospitalario
    // ====================================================================
    private IEnumerable<EpicrisisBloqueDto> ProductosAplicados()
    {
        var aplicados = _aplicados
            .Select(p => (Fila: p, Momento: Momento(p.Fecha("Fecha"), p.Texto("Hora")), Lugar: LugarDeUso(p.Texto("Modulo"))))
            .OrderBy(p => p.Momento ?? DateTime.MaxValue).ThenBy(p => p.Fila.Entero("Id")).ToList();
        var productos = aplicados.GroupBy(p => (Nombre: p.Fila.Texto("Producto"), Unidad: p.Fila.Texto("Unidad"))).ToList();

        // Si cada producto se aplicó una sola vez, el detalle ya lo dice todo.
        if (productos.Count < aplicados.Count)
            yield return Tabla(Contar("Medicación e insumos aplicados, por producto", productos.Count),
                [("Producto", 2.7f), ("Cantidad total", 1.1f), ("Aplicaciones", .9f), ("Dónde", 2), ("Primera y última", 2.4f)],
                productos.Select(g => new[]
                {
                    g.Key.Nombre, $"{Formato(g.Sum(p => p.Fila.Numero("Cantidad") ?? 0))} {g.Key.Unidad}", g.Count().ToString(),
                    string.Join(", ", g.GroupBy(p => p.Lugar.Area).Select(l => l.Count() > 1 ? $"{l.Key} ×{l.Count()}" : l.Key)),
                    string.Join(" – ", new[] { g.First().Fila, g.Last().Fila }.Select(TextoMomento).Distinct())
                }));

        yield return Tabla(Contar("Aplicaciones registradas", aplicados.Count),
            [("Fecha", 1.4f), ("Producto", 2.6f), ("Cantidad", .9f), ("Vía", .9f), ("Dónde", 1.6f), ("Indicaciones", 2.2f), ("Responsable", 1.2f)],
            aplicados.Select(p => new[]
            {
                TextoMomento(p.Fila), p.Fila.Texto("Producto"), Cantidad(p.Fila), SinGuion(p.Fila.Texto("Via")),
                p.Lugar.Uso.Length > 0 ? $"{p.Lugar.Area} ({p.Lugar.Uso})" : p.Lugar.Area,
                IndicacionAplicada(p.Fila.Texto("Indicaciones")), p.Fila.Texto("Responsable")
            }), anexo: aplicados.Count > FilasEnCuerpo);
    }

    private IEnumerable<EpicrisisBloqueDto> MedicacionFicha() =>
        TablasDeFicha("Medicación indicada en la ficha", [("Medicamento", 2.6f), ("Dosis", 1.3f), ("Vía", 1), ("Frecuencia", .9f)],
            _d.MedicacionFicha.Where(m => m.Texto("Nombre").Length > 0).Select(m => (m.Entero("Hoja"), new[]
            {
                m.Texto("Nombre"), Unir(Medida(m, "MgKg", "mg/kg"), Medida(m, "Ml", "ml")), m.Texto("Via"), m.Texto("Ritmo")
            }, Horas(m))));

    private IEnumerable<EpicrisisBloqueDto> Infusiones() =>
        TablasDeFicha("Infusiones", [("Infusión", 2.2f), ("Dosis", 1), ("Dosis (ml/h)", 1), ("Bureta (ml)", .9f), ("Velocidad", 1.1f)],
            FilasDeFicha("Infusiones"));

    private IEnumerable<EpicrisisBloqueDto> Fluidoterapia()
    {
        // La ficha nueva ya incorpora los fluidos de la anterior: en esas hojas no se vuelven a listar.
        var integradas = _fichas.Where(f => f.Detalle.FluidoterapiaIntegrada).Select(f => f.Hoja).ToHashSet();
        var anteriores = _d.FluidosFicha.Where(f => f.Texto("Nombre").Length > 0 && !integradas.Contains(f.Entero("Hoja")))
            .Select(f => (f.Entero("Hoja"), new[]
            {
                f.Texto("Nombre"), "", "", SinCero(f.Texto("Mpd")), SinCero(f.Texto("MlDia")), SinCero(f.Texto("MlHora")), SinCero(f.Texto("Gotas"))
            }, Horas(f)));
        var plan = FilasDeFicha("Plan de fluidoterapia")
            .Select(f => (f.Hoja, new[] { f.Campos[0], f.Campos[1], f.Campos[2], "", f.Campos[3], f.Campos[4], "" }, f.Horas));
        return TablasDeFicha("Fluidoterapia",
            [("Fluido", 2.2f), ("Mantenimiento o bolos", 1.3f), ("Reposición (%)", 1), ("M+P+D", .8f), ("ml/día", .8f), ("ml/h", .7f), ("Gotas/min", .8f)],
            anteriores.Concat(plan).OrderBy(f => f.Item1));
    }

    private IEnumerable<EpicrisisBloqueDto> Alimentacion()
    {
        foreach (var bloque in TablasDeFicha("Alimentación", [("Alimento", 2.6f), ("Cantidad (g)", 1), ("Kcal/día", .9f), ("Kcal/vez", .9f), ("Frecuencia", 1)],
                     _d.AlimentacionFicha.Where(a => a.Texto("Nombre").Length > 0).Select(a => (a.Entero("Hoja"), new[]
                     {
                         a.Texto("Nombre"), SinCero(a.Texto("Gramos")), SinCero(a.Texto("KcalDia")), SinCero(a.Texto("KcalVez")), a.Texto("Ritmo")
                     }, Horas(a))))) yield return bloque;

        // Son catorce datos por alimento: en columnas no se leerían.
        var campos = CamposDeFicha("Plan nutricional");
        yield return Tabla("Plan nutricional", [("Hoja", 1), ("Alimento", 2), ("Detalle", 5)],
            FilasDeFicha("Plan nutricional").Select(f => new[]
            {
                CortoHoja(f.Hoja), f.Campos[0],
                Unir(campos.Skip(1).Select((campo, i) => Prefijo($"{campo}: ", f.Campos[i + 1])).ToArray())
            }));
        foreach (var bloque in TablasDeFicha("Agua", [("Agua", 2), ("ml", 1), ("Frecuencia", 1)], FilasDeFicha("Administración de agua")))
            yield return bloque;
    }

    private IEnumerable<EpicrisisBloqueDto> ViasSondasPaseos()
    {
        foreach (var bloque in TablasDeFicha("Colocación de vía", [("Vía", 1.6f), ("Fecha y hora", 1.4f), ("Médico", 1.6f), ("Ubicación", 1.6f)],
                     FilasDeFicha("Colocación de vía"))) yield return bloque;
        foreach (var bloque in TablasDeFicha("Sonda nasoesofágica o nasofaríngea", [("Sonda", 1.6f), ("Hora", .8f), ("Médico", 1.6f), ("Calibre y ubicación", 2)],
                     FilasDeFicha("Colocación de sonda nasoesofágica / nasofaríngea"))) yield return bloque;
        foreach (var bloque in TablasDeFicha("Paseos", [("Paseo", 2)], FilasDeFicha("Paseos"))) yield return bloque;
    }

    private IEnumerable<EpicrisisBloqueDto> Transfusiones()
    {
        var controles = _d.MonitoreoTransfusiones.ToLookup(m => m.Entero("IdTransfusion"));
        yield return new()
        {
            Titulo = Contar("Transfusiones", _d.Transfusiones.Count),
            Partes = _d.Transfusiones.Select(t => new EpicrisisBloqueDto
            {
                Titulo = Unir(t.Texto("Producto"), Fecha(t.Fecha("Fecha"))),
                Detalle = t.Texto("Medico"),
                Estado = t.Texto("Estado"),
                Valores = Valores(
                    ("Indicación", t.Texto("Indicacion")), ("Unidad", Unir(t.Texto("Unidad"), t.Texto("Conservacion"))),
                    ("Grupo receptor / donante", string.Join(" / ", new[] { t.Texto("GrupoReceptor"), t.Texto("GrupoDonante") }.Where(x => x.Length > 0))),
                    ("Prueba cruzada", t.Texto("Crossmatching")),
                    ("Volumen", Unir(Prefijo("prescrito ", Medida(t, "Prescrito", "ml")), Prefijo("administrado ", Medida(t, "Administrado", "ml")), Medida(t, "Velocidad", "ml/h"))),
                    ("Inicio y fin", string.Join(" – ", new[] { Fecha(t.Fecha("Inicio")), Fecha(t.Fecha("Fin")) }.Where(x => x.Length > 0))),
                    ("VGA inicio / final", AntesDespues(t, "VgaInicio", "VgaFinal")),
                    ("Proteínas inicio / final", AntesDespues(t, "ProteinasInicio", "ProteinasFinal")),
                    ("Albúmina inicio / final", AntesDespues(t, "AlbuminaInicio", "AlbuminaFinal")),
                    ("Doble verificación", t.Texto("DobleVerificacion")), ("Observaciones", t.Texto("Observaciones"))),
                Partes = Partes(Tabla("Controles durante la transfusión",
                    [("Hora", 1.3f), ("Momento", 1.1f), ("T° (°C)", .7f), ("FC", .6f), ("FR", .6f), ("PAS/PAD/PAM", 1.1f), ("TLLC", .6f), ("Mucosas", 1), ("Conciencia", 1), ("Reacciones y acción", 2), ("Otros", 1), ("Responsable", 1.1f)],
                    controles[t.Entero("Id")].Select(m => new[]
                    {
                        Fecha(m.Fecha("Fecha")), m.Texto("Momento"), SinCero(m.Texto("Temperatura")), SinCero(m.Texto("FrecuenciaCardiaca")),
                        SinCero(m.Texto("FrecuenciaRespiratoria")),
                        string.Join("/", new[] { m.Texto("Pas"), m.Texto("Pad"), m.Texto("Pam") }.Where(x => x.Length > 0)),
                        SinCero(m.Texto("LlenadoCapilar")), m.Texto("Mucosas"), m.Texto("Conciencia"),
                        Unir(m.Texto("Reacciones"), Prefijo("Acción: ", m.Texto("Accion"))), m.Texto("Otros"), m.Texto("Responsable")
                    })))
            }).ToList()
        };

        static string AntesDespues(FilaClinica t, string inicio, string final) =>
            t.Numero(inicio) is null && t.Numero(final) is null ? "" : $"{(t.Texto(inicio) is { Length: > 0 } a ? a : "—")} / {(t.Texto(final) is { Length: > 0 } b ? b : "—")}";
    }

    // ====================================================================
    // 5 a 7. Complicaciones, alta y dieta
    // ====================================================================
    private IEnumerable<EpicrisisBloqueDto> Fallecimiento()
    {
        if (_r.Alta is not { Fallecio: true } alta) yield break;
        yield return new()
        {
            Titulo = "Fallecimiento del paciente",
            Valores = Valores(
                ("Fecha", Fecha(_r.FechaAlta)), ("Tipo", alta.TipoFallecimiento), ("Causa", alta.CausaFallecimiento),
                ("Circunstancias", alta.CircunstanciasFallecimiento), ("Disposición del cuerpo", alta.DisposicionCuerpo),
                ("Observaciones", alta.ObservacionesFallecimiento))
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Complicaciones()
    {
        var eventos = new List<(string, string?)>();
        foreach (var c in _cirugias)
        {
            eventos.AddRange(c.Protocolos.Select(p => (c.Nombre, (string?)p.Texto("Complicaciones"))));
            eventos.AddRange(c.Ingresos.Select(i => ($"{c.Nombre} (enfermería)", (string?)i.Texto("Complicaciones"))));
        }
        eventos.AddRange(_d.Transfusiones.Where(t => t.Texto("Estado") is "Suspendida" or "Reacción adversa")
            .Select(t => (Unir("Transfusión", t.Texto("Producto")), (string?)t.Texto("Estado"))));
        eventos.AddRange(_d.MonitoreoTransfusiones.Where(m => m.Texto("Reacciones").Length > 0)
            .Select(m => (Unir("Transfusión", Fecha(m.Fecha("Fecha"))), (string?)Unir(m.Texto("Reacciones"), Prefijo("Acción: ", m.Texto("Accion"))))));
        eventos.AddRange(_d.Turnos.Select(t => (Unir("Alerta de turno", Fecha(t.Fecha("Fecha"))), (string?)t.Texto("Alertas"))));
        yield return new() { Titulo = "Complicaciones y alertas registradas", Valores = Valores([.. eventos.Distinct()]) };
    }

    private IEnumerable<EpicrisisBloqueDto> IndicacionesAlta()
    {
        yield return new()
        {
            Titulo = "Indicaciones para la casa",
            Detalle = _r.Alta is null ? "" : $"Formulario de alta del {Fecha(_r.Alta.Fecha)}",
            Valores = Valores([
                ("Cuidados generales", _r.Alta?.CuidadosGenerales), ("Permitido", _r.Alta?.Permitido), ("No permitido", _r.Alta?.NoPermitido),
                ("Medicación al alta", _r.Alta?.Medicacion),
                .. _d.IndicacionesGenerales.Select(i => ("Indicaciones de la receta", (string?)i.Texto("Texto")))])
        };
    }

    private IEnumerable<EpicrisisBloqueDto> Receta()
    {
        yield return Tabla(Contar("Medicación recetada", _d.Receta.Count),
            [("Medicamento", 2.8f), ("Cantidad", 1), ("Indicaciones", 4.6f)],
            _d.Receta.Select(m => new[] { m.Texto("Medicamento"), Cantidad(m), m.Texto("Indicaciones") }));
    }

    private IEnumerable<EpicrisisBloqueDto> EntregasFarmacia()
    {
        yield return Tabla(Contar("Medicación entregada al tutor en Farmacia", _entregadosFarmacia.Count),
            [("Fecha", 1.3f), ("Producto", 2.8f), ("Cantidad", 1), ("Indicaciones", 3), ("Entregó", 1.4f)],
            _entregadosFarmacia.OrderBy(p => Momento(p.Fecha("Fecha"), p.Texto("Hora")) ?? DateTime.MaxValue).Select(p => new[]
            {
                TextoMomento(p), p.Texto("Producto"), Cantidad(p), p.Texto("Indicaciones"), p.Texto("Responsable")
            }));
    }

    private IEnumerable<EpicrisisBloqueDto> DietaAlta()
    {
        yield return new() { Titulo = "Dieta indicada al alta", Valores = Valores(("Dieta", _r.Alta?.Dieta)) };
    }

    // ====================================================================
    // Versión corta para el asistente de IA: una línea por dato
    // ====================================================================
    private EpicrisisRegistradoDto Registrado()
    {
        var reg = new EpicrisisRegistradoDto();
        if (_r.Anamnesis is { } a)
        {
            Anotar(reg.ResumenIngreso, "Motivo de consulta", a.Motivo);
            Anotar(reg.ResumenIngreso, "Anamnesis", a.Anamnesis);
            Anotar(reg.ResumenIngreso, "Examen objetivo", a.Objetivo);
            Anotar(reg.ResumenIngreso, "Análisis", a.Analisis);
            Anotar(reg.ResumenIngreso, "Plan", a.Plan);
            Anotar(reg.ResumenIngreso, "Constantes de ingreso", Unir(
                a.Peso > 0 ? $"Peso {Formato(a.Peso)} kg" : null, a.Temperatura > 0 ? $"T° {Formato(a.Temperatura)} °C" : null,
                a.FrecuenciaCardiaca > 0 ? $"FC {a.FrecuenciaCardiaca} lpm" : null,
                a.FrecuenciaRespiratoria > 0 ? $"FR {a.FrecuenciaRespiratoria} rpm" : null, Prefijo("Pronóstico ", a.Pronostico)));
        }
        foreach (var x in _d.Antecedentes) Anotar(reg.ResumenIngreso, "Antecedente", x.Texto("Descripcion"));
        foreach (var x in _d.Diagnosticos)
            Anotar(reg.ResumenIngreso, $"Diagnóstico {x.Texto("Tipo").ToLowerInvariant()}", Unir(SinCero(x.Texto("Codigo")), NombreDiagnostico(x)));
        Anotar(reg.ResumenIngreso, "Indicaciones de ingreso", _r.Ingreso?.Indicaciones);

        foreach (var e in _d.Evoluciones)
            Anotar(reg.EvolucionHospitalaria, Unir("Evolución", TextoMomento(e), e.Texto("Medico")), e.Texto("Descripcion"));
        foreach (var n in _d.Notas.Where(n => n.Texto("Tipo") == "Importante"))
            Anotar(reg.EvolucionHospitalaria, Unir("Nota importante", TextoMomento(n), n.Texto("Responsable")), n.Texto("Texto"));

        foreach (var c in _cirugias)
        {
            Anotar(reg.ProcedimientosRealizados, Unir("Cirugía", c.Estado, Fecha(c.Fecha)), Unir(c.Nombre,
                Prefijo("Cirujano: ", c.Agenda?.Texto("Cirujano")), Prefijo("Anestesiólogo: ", c.Agenda?.Texto("Anestesiologo")),
                c.Duracion > 0 ? $"{c.Duracion} min" : null, Prefijo("Hallazgos: ", c.Protocolos.FirstOrDefault()?.Texto("Hallazgos"))));
            foreach (var p in c.Protocolos) Anotar(reg.Complicaciones, Unir("Protocolo quirúrgico", c.Nombre), p.Texto("Complicaciones"));
        }
        foreach (var fila in CirugiasSolicitadas().SelectMany(b => b.Filas))
            Anotar(reg.ProcedimientosRealizados, "Cirugía solicitada", Unir(fila));
        foreach (var p in _d.Procedimientos)
            Anotar(reg.ProcedimientosRealizados, Unir("Procedimiento", Fecha(p.Fecha("Fecha"))), Unir(NombreEstudio(p, "Procedimiento"), ObservacionEstudio(p)));
        foreach (var x in _d.Examenes)
            Anotar(reg.ProcedimientosRealizados, Unir(x.Texto("Area"), Fecha(x.Fecha("Fecha"))), Unir(NombreEstudio(x, "Examen"), EstadoExamen(x.Texto("Estado"))));

        foreach (var g in _d.MedicacionFicha.Where(m => m.Texto("Nombre").Length > 0)
                     .GroupBy(m => Unir(m.Texto("Nombre"), Medida(m, "MgKg", "mg/kg"), Medida(m, "Ml", "ml"), m.Texto("Via"), m.Texto("Ritmo"))))
            Anotar(reg.TratamientoIntrahospitalario, $"Medicación de la ficha, hoja {Rangos(g.Select(m => m.Entero("Hoja")))}", g.Key);
        foreach (var b in Fluidoterapia().Where(b => !b.Anexo))
            foreach (var fila in b.Filas)
                Anotar(reg.TratamientoIntrahospitalario, "Fluidoterapia de la ficha",
                    Unir(b.Columnas.Select((c, i) => Prefijo($"{c.Titulo}: ", fila[i])).ToArray()));
        Anotar(reg.TratamientoIntrahospitalario, "Fluidoterapia de ingreso", _r.Ingreso?.HidratacionFluidoterapia);
        foreach (var t in _d.Transfusiones)
            Anotar(reg.TratamientoIntrahospitalario, Unir("Transfusión", Fecha(t.Fecha("Fecha"))), Unir(t.Texto("Producto"), Medida(t, "Administrado", "ml"), t.Texto("Estado")));
        foreach (var g in _aplicados.GroupBy(p => (Nombre: p.Texto("Producto"), Unidad: p.Texto("Unidad"))))
            Anotar(reg.TratamientoIntrahospitalario, "Aplicado",
                $"{g.Key.Nombre} — {Unir($"{Formato(g.Sum(p => p.Numero("Cantidad") ?? 0))} {g.Key.Unidad}".Trim(), $"{g.Count()} aplicación(es)")}");

        if (_r.Alta is { } alta)
        {
            if (alta.Fallecio)
                Anotar(reg.IndicacionesAlta, "Fallecimiento", Unir(Fecha(_r.FechaAlta), alta.CausaFallecimiento, alta.ObservacionesFallecimiento));
            Anotar(reg.IndicacionesAlta, "Cuidados generales", alta.CuidadosGenerales);
            Anotar(reg.IndicacionesAlta, "Permitido", alta.Permitido);
            Anotar(reg.IndicacionesAlta, "No permitido", alta.NoPermitido);
            Anotar(reg.IndicacionesAlta, "Medicación al alta", alta.Medicacion);
            Anotar(reg.RecomendacionesDieta, "Formulario de alta", alta.Dieta);
        }
        foreach (var i in _d.IndicacionesGenerales) Anotar(reg.IndicacionesAlta, "Indicaciones generales", i.Texto("Texto"));
        foreach (var m in _d.Receta)
            Anotar(reg.IndicacionesAlta, "Receta", Unir(m.Texto("Medicamento"), Cantidad(m), m.Texto("Indicaciones")));
        foreach (var p in _entregadosFarmacia)
            Anotar(reg.IndicacionesAlta, Unir("Entregado en Farmacia", TextoMomento(p)), Unir(p.Texto("Producto"), Cantidad(p)));

        Anotar(reg.RecomendacionesDieta, "Dieta de ingreso", _r.Ingreso?.DietaCuidados);
        foreach (var g in _d.AlimentacionFicha.Where(x => x.Texto("Nombre").Length > 0)
                     .GroupBy(x => Unir(x.Texto("Nombre"), Medida(x, "Gramos", "g"), Medida(x, "KcalDia", "kcal/día"), x.Texto("Ritmo"))))
            Anotar(reg.RecomendacionesDieta, $"Alimentación en la ficha, hoja {Rangos(g.Select(x => x.Entero("Hoja")))}", g.Key);
        return reg;

        static void Anotar(List<EpicrisisDatoRegistradoDto> lista, string fuente, string? texto)
        {
            texto = texto?.Trim();
            if (string.IsNullOrEmpty(texto) || lista.Any(x => x.Fuente == fuente && Iguales(x.Texto, texto))) return;
            lista.Add(new() { Fuente = fuente, Texto = texto });
        }
    }

    // ====================================================================
    // Ficha de hospitalización: secciones por hoja y horas marcadas
    // ====================================================================
    private static SeccionFichaHospitalizacion SeccionDeFicha(string titulo) =>
        DetalleFichaHospitalizacion.Secciones.First(s => s.Titulo == titulo);

    private static string[] CamposDeFicha(string titulo) => SeccionDeFicha(titulo).Campos;

    private IEnumerable<(int Hoja, string[] Campos, string[] Horas)> FilasDeFicha(string titulo)
    {
        var seccion = SeccionDeFicha(titulo);
        foreach (var (hoja, detalle) in _fichas.OrderBy(f => f.Hoja))
            foreach (var fila in detalle.ObtenerFilas(seccion))
                yield return (hoja, fila[..seccion.Campos.Length], fila[seccion.Campos.Length..]);
    }

    private EpicrisisBloqueDto ValoresDeFicha(string titulo, string seccion)
    {
        var campos = CamposDeFicha(seccion);
        var filas = FilasDeFicha(seccion).ToList();
        var variasHojas = filas.Select(f => f.Hoja).Distinct().Count() > 1;
        return new()
        {
            Titulo = titulo,
            Detalle = variasHojas || filas.Count == 0 ? "" : NombreHoja(filas[0].Hoja),
            // El mismo dato repetido en varias hojas se muestra una vez, con las hojas donde está.
            Valores = campos.SelectMany((campo, i) => filas.Where(f => f.Campos[i].Length > 0).GroupBy(f => f.Campos[i])
                .Select(g => new EpicrisisValorDto(variasHojas ? $"{campo} (hoja {Rangos(g.Select(f => f.Hoja))})" : campo, g.Key))).ToList()
        };
    }

    /// <summary>
    /// Tabla con una fila por hoja y las horas marcadas en una sola columna. En estancias largas se agrupa lo
    /// repetido y el detalle de cada hoja pasa a un anexo.
    /// </summary>
    private IEnumerable<EpicrisisBloqueDto> TablasDeFicha(string titulo, (string Titulo, float Ancho)[] campos,
        IEnumerable<(int Hoja, string[] Campos, string[] Horas)> filas)
    {
        var lista = filas.ToList();
        var extensa = lista.Count > FilasEnCuerpo;
        if (extensa)
            yield return Tabla(titulo, [.. campos, ("Hojas", 1.4f), ("Horas marcadas", 1)],
                lista.GroupBy(f => string.Join('\u001f', f.Campos)).Select(g => g.First().Campos
                    .Append(Rangos(g.Select(f => f.Hoja)))
                    .Append(g.Sum(f => f.Horas.Count(h => h.Length > 0)) is > 0 and var n ? n.ToString() : "").ToArray()));
        yield return Tabla(extensa ? $"{titulo}: detalle por hoja" : Contar(titulo, lista.Count),
            [("Hoja", 1), .. campos, ("Horas", 2.2f)],
            lista.Select(f => f.Campos.Prepend(CortoHoja(f.Hoja)).Append(HorasMarcadas(f.Horas)).ToArray()), anexo: extensa);
    }

    /// <summary>
    /// Marcas de una fila en el orden de la hoja: de las 7 de la mañana a las 6 del día siguiente. El guion que se
    /// escribe cuando no se hizo la toma queda como casilla vacía.
    /// </summary>
    private static string[] Horas(FilaClinica fila) =>
        Matriz24HorasBaseDto.HorasOrden.Select(h => fila.Texto($"h{h}")).Select(x => x.All(c => c is '-' or '.' or '_') ? "" : x).ToArray();

    /// <summary>«8, 14 (SUSP), 20»: la marca solo se escribe cuando dice algo más que una cruz o unas iniciales.</summary>
    private static string HorasMarcadas(string[] horas) => string.Join(", ", horas
        .Select((marca, i) => (Hora: Matriz24HorasBaseDto.HorasOrden[i], Marca: marca)).Where(x => x.Marca.Length > 0)
        .Select(x => x.Marca.Length > 3 || x.Marca.Any(char.IsDigit) ? $"{x.Hora} ({x.Marca})" : x.Hora.ToString()));

    private string NombreHoja(int hoja) => _fechasHoja.TryGetValue(hoja, out var fecha) ? $"Hoja {hoja} · {Fecha(fecha)}" : $"Hoja {hoja}";

    /// <summary>Dos hojas del mismo día repetirían las horas en una misma tabla.</summary>
    private bool EsDiaPosterior(int hoja, int anterior) =>
        _fechasHoja.TryGetValue(hoja, out var dia) && _fechasHoja.TryGetValue(anterior, out var diaAnterior) && dia > diaAnterior;

    private static string EntreFechas(string desde, string hasta) =>
        desde == hasta ? desde : string.Join(" ", Prefijo("del ", desde), Prefijo("al ", hasta)).Trim();

    private string CortoHoja(int hoja) => _fechasHoja.TryGetValue(hoja, out var fecha)
        ? $"{hoja} ({fecha.ToString("dd/MM", CultureInfo.InvariantCulture)})" : hoja.ToString();

    /// <summary>La hoja empieza a las 7: las horas 24 y 1 a 6 son del día siguiente.</summary>
    private string MomentoDeHoja(int hoja, int hora) => _fechasHoja.TryGetValue(hoja, out var fecha)
        ? fecha.AddHours(hora < 7 ? hora + 24 : hora).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)
        : $"hoja {hoja}, {hora % 24:00}:00";

    private static string DiaEnfermeria(FilaClinica fila, int dia) => fila.Fecha("Fecha") is DateTime fecha
        ? Fecha(fecha) : $"Hoja {Math.Max(1, fila.Entero("Hoja"))}, día {dia}";

    // ====================================================================
    // Nombres y textos
    // ====================================================================
    private static (string Area, string Uso) LugarDeUso(string modulo)
    {
        var partes = modulo.Split('-', 2);
        var area = partes[0] switch
        {
            "FichaHospital" or "EnfermeriaIng" or "Kardex" or "Monitoreo" => "Hospitalización",
            "MonAnestesia" or "Preanestesico" or "PreAnestesia" => "Anestesia",
            "Protocolo" or "EnCirugia" or "Quirofano" => "Quirófano",
            "Recuperacion" or "EnRecuperacion" or "SalaRecuperacion" or "PostOperatorio" => "Recuperación",
            "EvolucionPre" => "Evolución médica",
            "Consulta" or "FichaMedica" => "Consulta",
            "Triaje" or "TriajeIngreso" => "Triaje",
            "Vacunacion" or "Desparasitacion" or "Antiparasitario" => "Vacunas y desparasitación",
            "VentaFarmacia" or "Recetario" or "Receta" or "Farmacia" => "Farmacia",
            _ => "Otros registros"
        };
        return (area, partes.Length < 2 ? "" : partes[1] switch
        {
            "Premed" => "premedicación",
            "Induc" => "inducción",
            "Inh" => "inhalatoria",
            "Fluidos" or "Fluido" => "fluidos",
            "Antibiotico" => "antibiótico",
            "AINE" => "antiinflamatorio",
            "Bloqueo" => "bloqueo locorregional",
            "Antagonista" => "antagonista",
            "TuboEndotraqueal" => "tubo endotraqueal",
            "OtroInsumo" => "otro insumo",
            "Gasas" => "gasas",
            "Compresas" => "compresas",
            "Antisepsia" => "antisepsia",
            "Sutura" => "sutura",
            "Drenaje" => "drenaje",
            _ => ""
        });
    }

    /// <summary>La ficha guarda «Ficha de hospitalización #1, Medicacion/1/17»: al médico solo le sirve la hoja.</summary>
    private static string IndicacionAplicada(string texto)
    {
        var ficha = IndicacionInterna().Match(texto);
        if (ficha.Success) return $"Ficha, hoja {ficha.Groups[1].Value}";
        // Las etiquetas que quedaron sin dato («Dosis: ·») tampoco dicen nada.
        return texto is "Reserva intraoperatoria (QX)" ? ""
            : SinGuion(Unir(texto.Split('·', StringSplitOptions.TrimEntries).Where(x => !x.EndsWith(':')).ToArray()));
    }

    private static string NombreEstudio(FilaClinica fila, string alternativa) =>
        fila.Texto("Nombre") is { Length: > 0 } nombre ? nombre
        : fila.Texto("Observacion") is { Length: > 0 } observacion ? observacion : alternativa;

    /// <summary>Sin producto en el catálogo, la observación ya se usó como nombre.</summary>
    private static string ObservacionEstudio(FilaClinica fila) =>
        fila.Texto("Nombre") is { Length: > 0 } nombre && !Iguales(nombre, fila.Texto("Observacion")) ? fila.Texto("Observacion") : "";

    private static string EstadoExamen(string estado) => estado.Trim().ToUpperInvariant() switch
    {
        "" => "",
        "REALIZADO" or "REALIZADA" => "Realizado",
        "POR REALIZAR" or "PENDIENTE" => "Por realizar",
        // El estado de cobro no dice si el examen se hizo.
        "POR FACTURAR" => "Solicitado",
        var otro => otro[0] + otro[1..].ToLowerInvariant()
    };

    /// <summary>Texto del informe sin el encabezado ni los ejemplos de la plantilla. Vacío si nadie escribió nada.</summary>
    private static string TextoInforme(string html)
    {
        if (html.Length == 0) return "";
        var texto = Espacios().Replace(WebUtility.HtmlDecode(Etiqueta().Replace(SaltoHtml().Replace(html, "\n"), " ")), " ");
        foreach (var ejemplo in EjemplosPlantilla) texto = texto.Replace(ejemplo, "", StringComparison.OrdinalIgnoreCase);
        var lineas = texto.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !DatosPlantilla().IsMatch(l)).ToList();
        // Un título suelto («Hallazgos:») sin nada escrito debajo no es un resultado.
        for (var i = lineas.Count - 1; i >= 0; i--)
            if (TituloSuelto().IsMatch(lineas[i]) && (i == lineas.Count - 1 || TituloSuelto().IsMatch(lineas[i + 1])))
                lineas.RemoveAt(i);
        return string.Join("\n", lineas);
    }

    /// <summary>Textos con los que se abre un informe nuevo (LaboratorioImagenService).</summary>
    private static readonly string[] EjemplosPlantilla =
        ["Describa aquí los hallazgos cuantitativos/cualitativos del estudio...", "Conclusión e interpretación clínica..."];

    // ====================================================================
    // Formato
    // ====================================================================
    internal static string Fecha(DateTime? fecha) => fecha is not DateTime f ? ""
        : f.ToString(f.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    internal static decimal? Numero(string? texto) => decimal.TryParse(texto?.Trim().Replace(',', '.'),
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Número al inicio de un texto libre, como «200 ML».</summary>
    private static decimal? CantidadLibre(string texto) => Numero(NumeroInicial().Match(texto.Trim()).Value);

    private static string Formato(decimal numero) => numero.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Medida(FilaClinica fila, string columna, string unidad) =>
        fila.Numero(columna) is > 0 and var n ? Formato(n) + (unidad[0] == '/' ? "" : " ") + unidad : "";

    private static string Cantidad(FilaClinica fila) =>
        fila.Numero("Cantidad") is > 0 and var n ? $"{Formato(n)} {fila.Texto("Unidad")}".Trim() : "";

    private static string SinCero(string texto) => Numero(texto) == 0 ? "" : texto;

    private static string SinGuion(string texto) => texto is "-" or "." or "—" ? "" : texto;

    private static string Presion(string sistolica, string diastolica) =>
        (SinCero(sistolica), SinCero(diastolica)) switch
        {
            ("", "") => "",
            var (s, d) => $"{(s.Length > 0 ? s : "—")}/{(d.Length > 0 ? d : "—")}"
        };

    private static string Contar(string titulo, int cantidad) => cantidad > 1 ? $"{titulo} ({cantidad})" : titulo;

    private static string Prefijo(string prefijo, string? texto) => string.IsNullOrWhiteSpace(texto) ? "" : prefijo + texto.Trim();

    private static bool Iguales(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string Unir(params string?[] partes) =>
        string.Join(" · ", partes.Select(x => x?.Trim()).Where(x => !string.IsNullOrEmpty(x)));

    /// <summary>Varios nombres escritos uno por línea, para un título o un detalle de una sola línea.</summary>
    private static string EnLinea(string texto) =>
        string.Join(", ", texto.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    private static string Lineas(IEnumerable<string> lineas) => string.Join("\n", lineas.Where(x => x.Length > 0));

    private static string Primero(IEnumerable<FilaClinica> filas, string columna) =>
        filas.Select(x => x.Texto(columna)).FirstOrDefault(x => x.Length > 0) ?? "";

    /// <summary>«1–3, 5» en lugar de «1, 2, 3, 5».</summary>
    private static string Rangos(IEnumerable<int> numeros)
    {
        var lista = numeros.Distinct().Order().ToList();
        return string.Join(", ", lista.Select((n, i) => (n, Grupo: n - i)).GroupBy(x => x.Grupo)
            .Select(g => (Desde: g.First().n, Hasta: g.Last().n))
            .Select(g => g.Desde == g.Hasta ? $"{g.Desde}" : g.Hasta - g.Desde == 1 ? $"{g.Desde}, {g.Hasta}" : $"{g.Desde}–{g.Hasta}"));
    }

    /// <summary>A diferencia de Fecha, escribe «00:00» si la medianoche está registrada como hora.</summary>
    private static string TextoMomento(FilaClinica fila)
    {
        if (fila.Fecha("Fecha") is not DateTime fecha) return fila.Texto("Hora");
        return Hora(fila.Texto("Hora")) is TimeSpan hora ? $"{Fecha(fecha.Date)} {hora:hh\\:mm}" : Fecha(fecha);
    }

    /// <summary>Une el día con la hora escrita aparte: «8:05», «16:11:00» o «0934».</summary>
    private static DateTime? Momento(DateTime? fecha, string hora) =>
        fecha is DateTime dia && Hora(hora) is TimeSpan h ? dia.Date + h : fecha;

    internal static TimeSpan? Hora(string texto)
    {
        texto = texto.Trim();
        if (texto.Length is 3 or 4 && texto.All(char.IsAsciiDigit)) texto = texto.PadLeft(4, '0').Insert(2, ":");
        return texto.Contains(':') && TimeSpan.TryParse(texto, CultureInfo.InvariantCulture, out var h)
            && h >= TimeSpan.Zero && h < TimeSpan.FromDays(1) ? h : null;
    }

    private static List<EpicrisisValorDto> Valores(params (string Etiqueta, string? Texto)[] datos) =>
        datos.Where(x => !string.IsNullOrWhiteSpace(x.Texto)).Select(x => new EpicrisisValorDto(x.Etiqueta, x.Texto!.Trim())).ToList();

    private static List<EpicrisisBloqueDto> Partes(params EpicrisisBloqueDto?[] partes) =>
        partes.OfType<EpicrisisBloqueDto>().Where(p => p.TieneContenido).ToList();

    /// <summary>Arma la tabla sin las columnas en las que nadie registró nada.</summary>
    /// <param name="claves">Primeras columnas (hora, día) que por sí solas no cuentan como dato.</param>
    private static EpicrisisBloqueDto Tabla(string titulo, (string Titulo, float Ancho)[] columnas, IEnumerable<string[]> filas,
        string aclaracion = "", bool anexo = false, int claves = 0)
    {
        var lista = filas.Where(f => f.Skip(claves).Any(x => x.Trim().Length > 0)).ToList();
        var usadas = Enumerable.Range(0, columnas.Length).Where(i => lista.Any(f => f[i].Trim().Length > 0)).ToArray();
        return new()
        {
            Titulo = titulo,
            Aclaracion = lista.Count > 0 ? aclaracion : "",
            Anexo = anexo,
            Columnas = usadas.Select(i => new EpicrisisColumnaDto(columnas[i].Titulo, columnas[i].Ancho)).ToList(),
            Filas = lista.Select(f => usadas.Select(i => f[i].Trim()).ToArray()).ToList()
        };
    }

    [GeneratedRegex(@"^Ficha de hospitalización #(\d+), \w+/", RegexOptions.CultureInvariant)]
    private static partial Regex IndicacionInterna();

    [GeneratedRegex(@"^[+-]?\d+(?:[.,]\d+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NumeroInicial();

    /// <summary>«116/96(92)»: sistólica, diastólica y media escritas en la misma casilla.</summary>
    [GeneratedRegex(@"^(\d{2,3})\s*/\s*(\d{2,3})", RegexOptions.CultureInvariant)]
    private static partial Regex PresionEscrita();

    [GeneratedRegex(@"<\s*/?\s*(br|p|div|li|tr|h[1-6])\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SaltoHtml();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Etiqueta();

    [GeneratedRegex(@"[ \t\u00A0]+")]
    private static partial Regex Espacios();

    /// <summary>
    /// Encabezado, campos por reemplazar («[FECHALETRAS]») y despedida de los formatos de informe. Lo que solo
    /// empieza igual («Edad gestacional», «Especie aislada») es un resultado y se conserva.
    /// </summary>
    [GeneratedRegex(@"^INFORME (DE |RADIOGR|ECOGR|ENDOSC|M[EÉ]DICO|CL[IÍ]NICO)[^:]{0,60}:?$"
        + @"|^(Paciente|Propietario|Tutor|Cliente|Nombre|Fecha|Orden|NHCL|H\.? ?C\.?|Especie|Raza|Sexo|Edad|M[eé]dico)"
        + @"( del (propietario|paciente|tutor|cliente)| de (emisi[oó]n|exploraci[oó]n)| (tratante|veterinario|solicitante|responsable))?( ?/ ?\w+)? ?(:|$)"
        + @"|^Atentamente\b|^\W*\[\w+\]\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DatosPlantilla();

    [GeneratedRegex(@"^[^:]{2,60}:$")]
    private static partial Regex TituloSuelto();
}
