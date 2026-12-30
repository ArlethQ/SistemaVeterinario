using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

/// <summary>Parte quirúrgica de la epicrisis: un bloque por cirugía con todo lo que se registró de ella.</summary>
internal sealed partial class EpicrisisDocumento
{
    private sealed class GrupoQuirurgico
    {
        public int Id { get; init; }
        /// <summary>Fila de la agenda. Falta cuando el registro de quirófano no se enlazó con ninguna cirugía.</summary>
        public FilaClinica? Agenda { get; init; }
        public List<FilaClinica> Preanestesias { get; init; } = [];
        public List<FilaClinica> Pausas { get; init; } = [];
        public List<FilaClinica> Ingresos { get; init; } = [];
        public List<FilaClinica> Monitorizaciones { get; init; } = [];
        public List<FilaClinica> Anestesias { get; init; } = [];
        public List<FilaClinica> Protocolos { get; init; } = [];
        public List<FilaClinica> Salidas { get; init; } = [];

        private IEnumerable<FilaClinica> Registros =>
            [.. Protocolos, .. Anestesias, .. Monitorizaciones, .. Ingresos, .. Pausas, .. Preanestesias, .. Salidas];

        public bool TieneRegistros => Registros.Any();

        public string Nombre => new[]
        {
            Agenda?.Texto("Procedimiento"), Protocolos.FirstOrDefault()?.Texto("Principal"), Monitorizaciones.FirstOrDefault()?.Texto("Procedimiento")
        }.FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? (Agenda is null ? "Registros de quirófano sin cirugía agendada" : "Cirugía");

        private FilaClinica? Protocolo => Protocolos.FirstOrDefault();
        public DateTime? Inicio => Protocolo is not { } p ? null : p.Fecha("InicioReal") ?? Momento(p.Fecha("Fecha"), p.Texto("HoraInicio"));
        public DateTime? Fin => Protocolo is not { } p ? null
            : p.Fecha("FinReal") ?? (Hora(p.Texto("HoraFin")) is null ? null : Momento(p.Fecha("Fecha"), p.Texto("HoraFin")));
        public DateTime? Programada => Agenda is not { } a ? null : Momento(a.Fecha("Fecha"), a.Texto("HoraInicio"));
        public DateTime? Fecha => Inicio ?? Programada
            ?? Registros.Select(r => r.TieneColumna("Fecha") ? r.Fecha("Fecha") : null).FirstOrDefault(f => f is not null);

        public int Duracion
        {
            get
            {
                if (Protocolo?.Entero("Duracion") is > 0 and var minutos) return minutos;
                var calculada = (int)Math.Round((Fin - Inicio)?.TotalMinutes ?? 0);
                return calculada is > 0 and < 1440 ? calculada : 0;
            }
        }

        public string Estado =>
            Agenda?.Texto("Estado") is { Length: > 0 } estado && estado != "A" ? "Cancelada"
            : Protocolo is { } p ? p.Fecha("InicioReal") is not null && Fin is null ? "En curso" : "Realizada"
            : TieneRegistros ? "Con registros, sin protocolo" : "Programada";
    }

    private static List<GrupoQuirurgico> AgruparCirugias(EpicrisisDatos d)
    {
        var agenda = d.Cirugias.DistinctBy(c => c.Entero("IdCirugia")).ToDictionary(c => c.Entero("IdCirugia"));
        return agenda.Keys
            .Concat(new[] { d.Preanestesias, d.Pausas, d.IngresosQuirofano, d.Monitorizaciones, d.RegistrosAnestesia, d.Protocolos, d.SalidasRecuperacion }
                .SelectMany(filas => filas).Select(f => f.Entero("IdCirugia")))
            .Distinct()
            .Select(id => new GrupoQuirurgico
            {
                Id = id,
                Agenda = agenda.GetValueOrDefault(id),
                Preanestesias = De(d.Preanestesias, id),
                Pausas = De(d.Pausas, id),
                Ingresos = De(d.IngresosQuirofano, id),
                Monitorizaciones = De(d.Monitorizaciones, id),
                Anestesias = De(d.RegistrosAnestesia, id),
                Protocolos = De(d.Protocolos, id),
                Salidas = De(d.SalidasRecuperacion, id)
            })
            // Una cirugía cancelada solo cuenta si llegó a registrarse algo de ella.
            .Where(c => c.TieneRegistros || c.Estado != "Cancelada")
            .OrderBy(c => c.Fecha ?? DateTime.MaxValue).ThenBy(c => c.Id).ToList();

        static List<FilaClinica> De(List<FilaClinica> filas, int id) => filas.Where(f => f.Entero("IdCirugia") == id).ToList();
    }

    private IEnumerable<EpicrisisBloqueDto> Cirugias()
    {
        // El equipo, la lista preoperatoria y la recuperación se registran por orden, no por cirugía.
        var unica = _cirugias.Count == 1;
        foreach (var c in _cirugias)
        {
            var bloque = new EpicrisisBloqueDto
            {
                Titulo = c.Nombre,
                Detalle = Fecha(c.Fecha),
                Estado = c.Estado,
                Valores = DatosCirugia(c, unica ? _d.Equipo : [])
            };
            AgregarPartes(bloque, "Protocolo quirúrgico", c.Protocolos, p => Protocolo(p, c.Nombre));
            if (unica) AgregarPartes(bloque, "Lista de verificación preoperatoria", _d.Preoperatorios, Preoperatorio);
            AgregarPartes(bloque, "Evaluación preanestésica", c.Preanestesias, Preanestesia);
            AgregarPartes(bloque, "Pausa de seguridad", c.Pausas, Pausa);
            AgregarPartes(bloque, "Enfermería de quirófano", c.Ingresos, IngresoQuirofano);
            AgregarPartes(bloque, "Monitorización de la operación", c.Monitorizaciones, Monitorizacion);
            AgregarPartes(bloque, "Hoja de anestesia", c.Anestesias, HojaAnestesia);
            if (unica) AgregarPartes(bloque, "Recuperación", [0], _ => Recuperacion());
            AgregarPartes(bloque, "Salida de recuperación", c.Salidas, SalidaRecuperacion);
            yield return bloque;
        }
        if (unica) yield break;

        var orden = new EpicrisisBloqueDto
        {
            Titulo = _cirugias.Count > 0 ? "Quirófano: registros comunes a todas las cirugías" : "Registros de quirófano y recuperación",
            Valores = Valores([.. _d.Equipo.Select(e => (FuncionEquipo(e), (string?)e.Texto("Nombre"))).Distinct()])
        };
        AgregarPartes(orden, "Lista de verificación preoperatoria", _d.Preoperatorios, Preoperatorio);
        AgregarPartes(orden, "Recuperación", [0], _ => Recuperacion());
        yield return orden;
    }

    /// <summary>Las que se pidieron en la ficha médica y no están arriba: sin cita, o con la cita en otra orden.</summary>
    private IEnumerable<EpicrisisBloqueDto> CirugiasSolicitadas()
    {
        var agendadas = _cirugias.Select(c => c.Agenda).OfType<FilaClinica>().ToList();
        yield return Tabla("Cirugías solicitadas", [("Fecha", 1.2f), ("Cirugía", 3), ("Estado", 1.3f), ("Observación", 2.4f)],
            _d.CirugiasSolicitadas
                .Where(s => !agendadas.Any(a => Iguales(a.Texto("Procedimiento"), s.Texto("Nombre"))
                    || s.Entero("IdProcedimiento") > 0 && a.Entero("IdProcedimiento") == s.Entero("IdProcedimiento")))
                .Select(s => new[]
                {
                    Fecha(s.Fecha("Fecha")), s.Texto("Nombre"), s.Texto("Estado") == "AGENDADA" ? "Agendada" : "Pendiente de agendar", s.Texto("Observacion")
                }));
    }

    private void AgregarPartes<T>(EpicrisisBloqueDto bloque, string parte, IEnumerable<T> filas, Func<T, EpicrisisBloqueDto> crear)
    {
        foreach (var fila in filas)
            Intentar(parte, () => { if (crear(fila) is { TieneContenido: true } nueva) bloque.Partes.Add(nueva); });
    }

    private static List<EpicrisisValorDto> DatosCirugia(GrupoQuirurgico c, List<FilaClinica> equipo)
    {
        var a = c.Agenda;
        var agenda = new (string Funcion, string? Nombre)[]
        {
            ("Cirujano", a?.Texto("Cirujano")), ("Otros cirujanos", a?.Texto("OtrosCirujanos")), ("Anestesiólogo", a?.Texto("Anestesiologo")),
            ("Ayudante", a?.Texto("Ayudante")), ("Circulante", a?.Texto("Circulante")), ("Personal intermitente", a?.Texto("Intermitentes"))
        };
        var realizada = c.Inicio is null ? "" : string.Join(" – ",
            new[] { Fecha(c.Inicio), c.Fin?.Date == c.Inicio?.Date ? c.Fin?.ToString("HH:mm") : Fecha(c.Fin) }.Where(x => !string.IsNullOrEmpty(x)));
        var horaFin = a?.Texto("HoraFin") is { Length: > 0 } fin && Hora(fin) is TimeSpan h ? h.ToString(@"hh\:mm") : "";
        return Valores([
            (c.Fin is null && c.Inicio?.TimeOfDay == TimeSpan.Zero ? "Fecha" : "Inicio y fin",
                c.Duracion > 0 && realizada.Length > 0 ? $"{realizada} ({c.Duracion} min)" : realizada),
            ("Programada para", c.Inicio?.Date == c.Programada?.Date ? "" : string.Join(" – ", new[] { Fecha(c.Programada), horaFin }.Where(x => x.Length > 0))),
            ("Quirófano", a?.Texto("Sala")),
            .. agenda,
            // Del equipo registrado solo se agrega a quien no está ya en la agenda con la misma función.
            .. equipo.Select(e => (Funcion: FuncionEquipo(e), Nombre: (string?)e.Texto("Nombre"))).Distinct()
                .Where(e => !agenda.Any(x => Iguales(x.Nombre ?? "", e.Nombre ?? "") && e.Funcion.Contains(x.Funcion, StringComparison.OrdinalIgnoreCase)))
        ]);
    }

    private static string FuncionEquipo(FilaClinica e) => e.Texto("Funcion") switch
    {
        "MedTratante" => "Médico tratante",
        "Anestesiologo" => "Anestesiólogo",
        "" => "Equipo",
        var funcion => funcion
    };

    private static EpicrisisBloqueDto Protocolo(FilaClinica p, string cirugia) => new()
    {
        Titulo = "Protocolo quirúrgico",
        Valores = Valores(
            ("Cirugía realizada", Iguales(p.Texto("Principal"), cirugia) ? "" : p.Texto("Principal")), ("Tipo", p.Texto("Caracter")),
            ("Incisión", p.Texto("Incision")), ("Hallazgos", p.Texto("Hallazgos")), ("Técnica", p.Texto("Tecnica")),
            ("Síntesis", p.Texto("Sintesis")), ("Complicaciones", p.Texto("Complicaciones")), ("Sangrado", Medida(p, "Sangrado", "ml")),
            ("Drenaje", p.Entero("Drenaje") switch { 0 => "", 1 => "Penrose / pasivo", 2 => "Activo / cerrado", var otro => otro.ToString() }),
            ("Muestras", p.Texto("Muestra").ToUpperInvariant() switch { "S" => Unir("Sí", Fecha(p.Fecha("FechaMuestra"))), "C" => Unir("Cultivo", Fecha(p.Fecha("FechaMuestra"))), _ => "" }),
            ("Congelación", p.Marcado("Congelacion") ? Unir("Sí", Fecha(p.Fecha("FechaCongelacion"))) : ""))
    };

    private static EpicrisisBloqueDto Preoperatorio(FilaClinica p) => new()
    {
        Titulo = "Lista de verificación preoperatoria",
        Detalle = Unir(Fecha(p.Fecha("Fecha")), Prefijo("Preparado por ", EnLinea(p.Texto("PreparadoPor")))),
        Valores = Valores(
            ("Verificado", Marcados(p, ("Formularios", "formularios"), ("Consentimiento", "consentimiento firmado"), ("Laboratorio", "laboratorio"),
                ("RayosX", "rayos X"), ("Ekg", "electrocardiograma"), ("ViaEndovenosa", "vía endovenosa"))),
            ("Constantes", Unir(p.Texto("Presion") is "0/0" or "/" or "" ? "" : $"PA {p.Texto("Presion")} mmHg", Prefijo("pulso ", Medida(p, "Pulso", "lpm")),
                Prefijo("SpO2 ", Medida(p, "Saturacion", "%")), Medida(p, "Peso", "kg"), Prefijo("talla ", Medida(p, "Talla", "cm")))),
            ("Vía endovenosa", p.Texto("DetalleVia")), ("Micción", p.Entero("Miccion") > 0 ? $"{p.Entero("Miccion")} veces" : ""),
            ("Alergias", p.Texto("Alergias")), ("Premedicación", p.Texto("Premedicacion")), ("Prótesis", p.Texto("Protesis")),
            ("Observaciones", p.Texto("Observaciones")))
    };

    private static EpicrisisBloqueDto Preanestesia(FilaClinica p) => new()
    {
        Titulo = "Evaluación preanestésica",
        Detalle = Unir(Fecha(p.Fecha("Fecha")), EnLinea(p.Texto("Responsable"))),
        Valores = Valores(
            ("Clasificación ASA", Asa(p.Entero("Asa"))),
            ("Estado general", Marcados(p, ("Ebueno", "bueno"), ("Edeprimido", "deprimido"), ("Einsuficiente", "insuficiente"))),
            ("Información especial", p.Texto("InformacionEspecial")), ("Grupo sanguíneo", p.Texto("GrupoSanguineo")),
            ("Hematológico", p.Texto("hematologico")), ("Química sanguínea", p.Texto("quimicasanguinea")), ("Uroanálisis", p.Texto("uroanalisis")),
            ("Sistema respiratorio", p.Texto("sistemarespiratorio")), ("Sistema circulatorio", p.Texto("sistemacirculatorio")),
            ("Sistema nervioso", p.Texto("sistemanervioso")), ("Otros sistemas", p.Texto("sistemasotros")),
            ("Anestesias anteriores", p.Texto("anestesiasanteriores")), ("Terapia previa", p.Texto("terapiaanterior")),
            // El formulario llena las dos horas con el momento de abrirlo: iguales significa que nadie las cambió.
            ("Última ingestión", p.Fecha("ultimaingestion") == p.Fecha("horadolor") ? "" : Fecha(p.Fecha("ultimaingestion"))))
    };

    private static EpicrisisBloqueDto Pausa(FilaClinica p)
    {
        // Faltan la 2 y la 17: en ellas la otra respuesta es «no procede», no «sin confirmar».
        (string Columna, string Texto)[] confirmaciones =
        [
            ("rpta1", "identidad, sitio y consentimiento"), ("rpta3", "aparatos y medicación anestésica"), ("rpta4", "pulsioxímetro"),
            ("rpta8", "presentación del equipo"), ("rpta9", "identidad, sitio y procedimiento antes de la incisión"), ("rpta15", "esterilidad"),
            ("rpta18", "nombre del procedimiento"), ("rpta19", "recuento de instrumental, gasas y agujas"), ("rpta20", "etiquetado de muestras")
        ];
        var respondidas = confirmaciones.Where(c => p.Texto(c.Columna).Length > 0).ToList();
        var faltan = respondidas.Where(c => !p.Marcado(c.Columna)).Select(c => c.Texto).ToList();
        return new()
        {
            Titulo = "Pausa de seguridad quirúrgica",
            Detalle = TextoMomento(p),
            Valores = Valores(
                ("Confirmaciones", respondidas.Count > 0 ? $"{respondidas.Count - faltan.Count} de {respondidas.Count}" : ""),
                ("Sin confirmar", string.Join(", ", faltan)),
                ("Riesgos señalados", Marcados(p, ("rpta5", "alergias conocidas"), ("rpta6", "vía aérea difícil o riesgo de aspiración"),
                    ("rpta7", "riesgo de hemorragia mayor"), ("rpta14", "problema específico del paciente"),
                    ("rpta16", "dudas con el instrumental"), ("rpta21", "problemas de instrumental por resolver"))),
                ("Problema específico", p.Texto("ProblemaEspecifico")), ("Problemas de instrumental", p.Texto("ProblemasInstrumental")),
                ("Profilaxis antibiótica", p.Marcado("rpta10") ? "Sí, en la última hora" : ""),
                ("Eventos críticos previstos", p.Texto("EventosCriticos")), ("Tiempo previsto", p.Texto("TiempoOperacion")),
                ("Pérdida de sangre prevista", p.Texto("PerdidaSangre")), ("Aspectos para la recuperación", p.Texto("AspectosRecuperacion")))
        };
    }

    private static EpicrisisBloqueDto IngresoQuirofano(FilaClinica i)
    {
        // Cada guardado antepone el conteo de gasas a la observación: el primero es el vigente.
        var observaciones = i.Texto("Observaciones");
        var conteo = ConteoGasas().Match(observaciones);
        return new()
        {
            Titulo = "Enfermería de quirófano",
            Detalle = Fecha(i.Fecha("Fecha")),
            Valores = Valores(
                ("Posición", i.Texto("Posicion").ToUpperInvariant() switch
                {
                    "S" => "Decúbito dorsal", "P" => "Decúbito ventral (prona)", "L" or "A" => "Decúbito lateral", "O" => "Otra", _ => ""
                }),
                ("Condición de la piel", i.Texto("Piel")), ("Placa de electrobisturí", i.Texto("Placa")),
                ("Tipo de herida", i.Texto("Herida").ToUpperInvariant() switch { "S" => "Contaminada", "N" => "Limpia", _ => "" }),
                ("Conteo de gasas", conteo.Success ? $"inicial {conteo.Groups[1].Value}, adicionales {conteo.Groups[2].Value}, final {conteo.Groups[3].Value}" : ""),
                ("Material dejado", i.Texto("MaterialDejado")), ("Drenajes", i.Texto("Drenajes")), ("Apósito", i.Texto("Aposito")),
                ("Tapones", i.Texto("Tapones")), ("Complicaciones", i.Texto("Complicaciones")),
                ("Trasladado a", i.Texto("Traslado").ToUpperInvariant() switch
                {
                    "R" => "Sala de recuperación", "U" => "Cuidados intensivos", "P" => "Hospitalización", _ => ""
                }),
                ("Observaciones", ConteoGasas().Replace(observaciones, "").Trim()))
        };
    }

    // ====================================================================
    // Anestesia
    // ====================================================================
    private static EpicrisisBloqueDto Monitorizacion(FilaClinica fila)
    {
        var m = JsonSerializer.Deserialize<MonitorizacionAnestesiaDto>(fila.Texto("Datos"));
        if (m is null) return new();
        var verificado = new (bool Listo, string Texto)[]
        {
            (m.CheckMaquinaAnestesia, "máquina de anestesia"), (m.CheckO2Listo, "oxígeno"), (m.CheckPruebaFugas, "prueba de fugas"),
            (m.CheckValvulaApl, "válvula APL"), (m.CheckMonitorizacion, "monitores"), (m.CheckCalentamiento, "calentamiento"),
            (m.CheckIntubacion, "intubación"), (m.CheckEmergencia, "medicación de emergencia")
        }.Where(x => x.Listo).Select(x => x.Texto);

        return new()
        {
            Titulo = "Monitorización de la operación",
            Detalle = Prefijo("Anestesista: ", m.Anestesista),
            Partes = Partes(
                new()
                {
                    Titulo = "Evaluación antes de la anestesia",
                    Valores = Valores(
                        ("Veterinario responsable", m.VeterinarioResponsable), ("Procedimientos adicionales", m.ProcedimientosAdicionales),
                        ("Clasificación ASA", Prefijo("ASA ", m.ClasificacionAsa) + (m.EsEmergenciaAsa ? " E (emergencia)" : "")),
                        ("Riesgos críticos", m.RiesgosCriticos), ("Historia o problema actual", m.HistoriaProblemaActual),
                        ("Paciente", Unir(m.PesoKg > 0 ? $"{Formato(m.PesoKg.Value)} kg" : "", m.TallaCm > 0 ? $"{Formato(m.TallaCm.Value)} cm" : "",
                            m.CondicionCorporal > 0 ? $"condición corporal {m.CondicionCorporal}/9" : "", Prefijo("temperamento ", m.Temperamento))),
                        ("Constantes", Constantes(m.ExamenTemp, m.ExamenPulso, m.ExamenResp, m.ExamenSistolica, m.ExamenDiastolica, m.ExamenSaturacion)),
                        ("Examen clínico", m.ExamenClinicoNotas), ("Alergias o reacciones", m.AlergiasReacciones),
                        ("Prótesis o implantes", m.ProtesisImplantes), ("Medicación actual", m.MedicacionActual),
                        ("Pruebas de diagnóstico", Unir(m.CheckExamenesLaboratorio ? "laboratorio" : "", m.CheckRayosX ? "rayos X" : "", m.CheckEkg ? "electrocardiograma" : "", m.PruebasDiagnostico)),
                        ("Vía endovenosa", Unir(m.ViaEndovenosaLista ? "lista" : "", m.TallaUbicacionCateter)),
                        ("Micción", Unir(m.MiccionVeces > 0 ? $"{m.MiccionVeces} veces" : "", m.HoraMiccion)),
                        ("Consentimiento", m.ConsentimientoFirmado ? Unir("firmado", Fecha(m.FechaConsentimiento?.Date)) : ""),
                        ("Verificado antes de inducir", string.Join(", ", verificado)))
                },
                Tabla("Premedicación e inducción",
                    [("Etapa", 1.2f), ("Fármaco", 2.6f), ("Dosis", 1.3f), ("Vía", 1), ("Hora", .8f), ("Cantidad", 1), ("Efecto", 1.6f)],
                    [
                        .. m.Premedicacion.Where(f => !string.IsNullOrWhiteSpace(f.Farmaco)).Select(f => new[]
                            { "Premedicación", f.Farmaco, f.Dosis, f.Ruta, f.Hora, Descarga(f.CantidadDescarga, f.UnidadMedida), f.Efecto }),
                        .. m.Induccion.Where(f => !string.IsNullOrWhiteSpace(f.Farmaco)).Select(f => new[]
                            { "Inducción", f.Farmaco, f.Dosis, f.Ruta, f.Hora, Descarga(f.CantidadDescarga, f.UnidadMedida), "" })
                    ]),
                new()
                {
                    Titulo = "Durante la operación",
                    Valores = Valores(
                        ("Posición del paciente", m.PosicionPaciente),
                        ("Tubo endotraqueal", Unir(m.TamanoTuboEndotraqueal, m.BalonInflado switch { "Y" => "balón inflado", "N" => "sin inflar el balón", _ => "" })),
                        ("Anestesia inhalatoria", m.UsaAnestesiaInhalatoria ? Texto(m.NombreProductoAnestesia, "Sí") : ""),
                        ("Antibióticos", m.UsaAntibioticos ? Texto(m.DetalleAntibioticos, "Sí") : ""),
                        ("Antiinflamatorios", m.UsaAines ? Texto(m.DetalleAines, "Sí") : ""), ("Bloqueo locorregional", m.BloqueoLocoregional),
                        ("Fluidos", Lineas(m.Fluidos.Where(f => !string.IsNullOrWhiteSpace(f.TipoFluido))
                            .Select(f => Unir(f.TipoFluido, Prefijo("", f.VelocidadMlKgH) is { Length: > 0 } v ? $"{v} ml/kg/h" : "", Descarga(f.CantidadDescarga, f.UnidadMedida))))),
                        ("Pérdida de sangre", m.PerdidasSanguineasMl > 0 ? $"{Formato(m.PerdidasSanguineasMl.Value)} ml" : ""),
                        ("Recuento (dentro / fuera)", Unir(Recuento("gasas", m.GasasDentro, m.GasasFuera),
                            Recuento("punzantes", m.PunzantesDentro, m.PunzantesFuera), Recuento("gasas en faringe", m.GasasFaringeDentro, m.GasasFaringeFuera))),
                        ("Otros insumos", Lineas(m.OtrosInsumos.Where(o => !string.IsNullOrWhiteSpace(o.Farmaco))
                            .Select(o => Unir(o.Farmaco, o.DosisHora, Descarga(o.CantidadDescarga, o.UnidadMedida))))),
                        ("Notas", m.Notas))
                },
                Tabla("Controles durante la operación",
                    [("Hora", 1), ("FC (lpm)", 1), ("FR (rpm)", 1), ("Vent. mec. (rpm)", 1.1f), ("PAS", .8f), ("PAM", .8f), ("PAD", .8f), ("Doppler", 1), ("EtCO2", .9f), ("Agente (%)", 1), ("O2 (L/min)", 1), ("SpO2 (%)", 1), ("T° (°C)", .9f), ("Lubricación ocular", 1.1f), ("Fluido (ml/kg/h)", 1.1f)],
                    m.Intervalos.Select(i => new[]
                    {
                        i.Hora ?? "", Medida(i.Fc), Medida(i.Fr), Medida(i.VentilacionMecanica), Medida(i.Pas), Medida(i.Pam), Medida(i.Pad), Medida(i.Doppler),
                        Medida(i.Etco2), i.AgenteVolatilPct ?? "", i.O2AireLmin ?? "", Medida(i.Spo2), Medida(i.Temperatura), i.LubricacionOcular ? "Sí" : "", i.FluidoMlKgH ?? ""
                    }), claves: 1),
                new()
                {
                    Titulo = "Al terminar la operación",
                    Valores = Valores(("Constantes", Constantes(m.PostTemp, m.PostPulso, m.PostResp, null, null, null)),
                        ("Observaciones", m.PostoperatorioNotas), ("Fármacos antagonistas", m.FarmacosAntagonistas),
                        ("Muestras de laboratorio", m.MuestrasLaboratorio))
                })
        };

        static string Medida(decimal? n) => n is > 0 ? Formato(n.Value) : "";
        static string Descarga(decimal? cantidad, string? unidad) => cantidad > 0 ? $"{Formato(cantidad.Value)} {unidad}".Trim() : "";
        static string Texto(string? texto, string alternativa) => string.IsNullOrWhiteSpace(texto) ? alternativa : texto;
        static string Recuento(string nombre, int? dentro, int? fuera) => dentro > 0 || fuera > 0 ? $"{nombre} {dentro ?? 0}/{fuera ?? 0}" : "";
        static string Constantes(string? temperatura, string? pulso, string? respiracion, int? sistolica, int? diastolica, int? saturacion) => Unir(
            Con("T° ", temperatura, " °C"), Con("pulso ", pulso, " lpm"), Con("resp. ", respiracion, " rpm"),
            Presion(sistolica?.ToString() ?? "", diastolica?.ToString() ?? "") is { Length: > 0 } presion ? $"PA {presion} mmHg" : "",
            Con("SpO2 ", saturacion?.ToString(), " %"));
        static string Con(string antes, string? valor, string despues) => SinCero(valor?.Trim() ?? "") is { Length: > 0 } v
            ? antes + (Numero(v) is decimal n ? Formato(n) + despues : v) : "";
    }

    private EpicrisisBloqueDto HojaAnestesia(FilaClinica r)
    {
        return new()
        {
            Titulo = "Hoja de anestesia",
            Detalle = Unir(Fecha(r.Fecha("Fecha")), string.Join(" – ", new[] { r.Texto("HoraInicio"), r.Texto("HoraFin") }.Where(x => x.Length > 0)), r.Texto("Responsable")),
            Valores = Valores(
                ("Clasificación ASA", Asa(r.Entero("Asa"))),
                ("Técnica", Unir(Marcados(r, ("general", "general"), ("regional", "regional"), ("epidural", "epidural"), ("sedacion", "sedación"), ("local", "local")),
                    Prefijo("Inducción: ", r.Texto("induccion")), Prefijo("Mantenimiento: ", r.Texto("mantenimiento")),
                    Prefijo("Bloqueo de nervio: ", TextoBloqueo(r.Texto("bloqueo_nervio"))), Prefijo("Bloqueo de plexo: ", TextoBloqueo(r.Texto("bloqueo_plexo"))))),
                ("Vía aérea", Unir(Marcados(r, ("mascaraFacial", "mascarilla facial"), ("cateterNasal", "catéter nasal"), ("M_laringea", "máscara laríngea"),
                        ("Traqueotomo", "traqueostomía"), ("intubOral", "intubación oral"), ("intubNasal", "intubación nasal"), ("intubBalon", "con balón")),
                    Prefijo("Tubo n.º ", SinCero(r.Texto("NumTubo"))), Prefijo("Máscara n.º ", SinCero(r.Texto("numMascaralaringea"))),
                    Prefijo("Intentos: ", SinCero(r.Texto("nIntentos"))))),
                ("Ventilación", Unir(Marcados(r, ("espontanea", "espontánea"), ("asistida", "asistida"), ("mecanica", "mecánica")),
                    Prefijo("Volumen tidal ", SinCero(r.Texto("volTidal"))), Prefijo("FR ", SinCero(r.Texto("FR"))), Prefijo("O2 ", SinCero(r.Texto("o2"))), Prefijo("PEEP ", SinCero(r.Texto("peep"))))),
                ("Monitoreo", Unir(Marcados(r, ("EKG", "electrocardiograma"), ("SPO2", "SpO2"), ("CO2ET", "EtCO2"), ("PANI", "presión no invasiva"), ("PVC", "presión venosa central"),
                    ("Temp", "temperatura"), ("Analizador_gases", "analizador de gases"), ("gasometria", "gasometría"), ("S_Vesical", "sonda vesical"), ("SNG", "sonda nasogástrica")), r.Texto("OTRA"))),
                ("Líquidos administrados", Unir(Volumen("Dextrosa", "dextrosa"), Volumen("Salina 0,9 %", "s_salina_09"), Volumen("Ringer lactato", "l_ringer"), Volumen("Sangre", "sangre"),
                    Volumen("Plasma", "plasma"), Volumen("Expansor", "expansor"), Volumen("Manitol", "manitol"), Volumen("Otros", "otrosIngresos"))),
                ("Líquidos perdidos", Unir(Volumen("Sangrado", "sangrado"), Volumen("Diuresis", "diuresis"), Volumen("Pérdidas insensibles", "p_insensibles"), Volumen("Otros", "otrosEgresos"))),
                ("Duración", Unir(Prefijo("Anestesia: ", Duracion("duracionAnestesiaHoras", "duracionAnestesiaMinutos")), Prefijo("Cirugía: ", Duracion("duracionCirugiaHoras", "duracionCirugiaMin")))),
                ("Incidentes y observaciones", r.Texto("comentarios"))),
            Partes = _d.GraficaAnestesia.Where(g => g.Entero("IdRegistro") == r.Entero("IdRegistro")).GroupBy(g => g.Entero("Hoja")).Select(hoja =>
            {
                var horas = _d.HorasAnestesia.FirstOrDefault();
                var agentes = _d.AgentesAnestesia.LastOrDefault(a => a.Entero("Hoja") == hoja.Key);
                return Tabla(hoja.Key > 1 ? $"Controles de anestesia, hoja {hoja.Key}" : "Controles de anestesia",
                    [("Hora", 1), ("FC (lpm)", 1), ("PAS/PAD", 1.2f), ("PAM", .8f), ("SpO2 (%)", 1), ("EtCO2", .9f), ("T° (°C)", 1), ("Fármacos y fluidos", 5)],
                    hoja.Select(g =>
                    {
                        var casilla = g.Entero("Casilla");
                        var hora = casilla is >= 1 and <= 16 ? horas?.Texto($"tiempo{casilla}") ?? "" : "";
                        return new[]
                        {
                            Hora(hora) is TimeSpan h ? h.ToString(@"hh\:mm") : hora.Length > 0 ? hora : $"Toma {casilla}",
                            SinCero(g.Texto("FrecuenciaCardiaca")), Presion(g.Texto("Sistolica"), g.Texto("Diastolica")), SinCero(g.Texto("Media")),
                            SinCero(g.Texto("Saturacion")), SinCero(g.Texto("Etco2")), SinCero(g.Texto("Temperatura")),
                            Unir(Enumerable.Range(1, 15).Select(n => Prefijo($"{NombreAgente(agentes, n)}: ", SinCero(g.Texto($"agente{n}")))).ToArray())
                        };
                    }), claves: 1);
            }).Where(t => t.TieneContenido).ToList()
        };

        string Volumen(string nombre, string columna) => Prefijo($"{nombre} ", Medida(r, columna, "ml"));
        string Duracion(string horas, string minutos) => (r.Entero(horas), r.Entero(minutos)) switch
        {
            (0, 0) => "",
            (0, var m) => $"{m} min",
            var (h, m) => $"{h} h {m:00} min"
        };
        static string TextoBloqueo(string texto) => texto.ToUpperInvariant() is "N" or "NO" or "0" ? "" : texto;
    }

    private static string NombreAgente(FilaClinica? agentes, int numero) =>
        agentes?.Texto($"agente{numero}") is { Length: > 0 } propio ? propio : AgentesHabituales[numero - 1];

    /// <summary>Nombres con los que se abre la hoja de anestesia mientras nadie los cambie.</summary>
    private static readonly string[] AgentesHabituales = new HojaAnestesiaCompletaDto().NombresAgentes;

    // ====================================================================
    // Recuperación
    // ====================================================================
    private EpicrisisBloqueDto Recuperacion() => new()
    {
        Titulo = "Sala de recuperación",
        Detalle = string.Join(" – ", new[] { Fecha(_d.InicioRecuperacion), Fecha(_d.FinRecuperacion) }.Where(x => x.Length > 0)),
        Partes = Partes(
            Tabla(Contar("Signos en recuperación", _d.Recuperacion.Count),
                [("Hora", 1.4f), ("Pulso (lpm)", 1), ("SpO2 (%)", .9f), ("PAS/PAD", 1), ("PAM", .8f), ("Resp. (rpm)", 1), ("T° (°C)", .9f), ("O2 (L/min)", 1), ("Responsable", 1.5f)],
                _d.Recuperacion.Select(s => new[]
                {
                    TextoMomento(s), SinCero(s.Texto("Pulso")), SinCero(s.Texto("Saturacion")), Presion(s.Texto("Sistolica"), s.Texto("Diastolica")),
                    SinCero(s.Texto("Media")), SinCero(s.Texto("Respiracion")), SinCero(s.Texto("Temperatura")), SinCero(s.Texto("Oxigeno")), s.Texto("Responsable")
                })),
            Tabla("Líquidos en recuperación", [("Hora", 1.4f), ("Tipo", 1.1f), ("Líquido", 2.4f), ("Observaciones", 3)],
                _d.LiquidosRecuperacion.Select(l => new[] { TextoMomento(l), l.Texto("Tipo"), l.Texto("Descripcion"), l.Texto("Observaciones") })),
            Tabla("Observaciones en recuperación", [("Hora", 1.4f), ("Observación", 5), ("Responsable", 1.5f)],
                _d.ObservacionesRecuperacion.Select(o => new[] { TextoMomento(o), o.Texto("Texto"), o.Texto("Responsable") })))
    };

    private static readonly (string Etiqueta, string Columna)[] AntesDeSalir =
    [
        ("Indicaciones médicas escritas", "ind"), ("Signos vitales estables", "sig"),
        ("Apósitos y herida limpia", "apo"), ("Líquidos parenterales permeables", "liq")
    ];

    private static readonly (string Etiqueta, string Columna)[] SaleCon =
    [
        ("Sonda vesical", "son"), ("Drenes quirúrgicos", "drenes"), ("Drenaje", "drena"),
        ("Sonda nasogástrica o esofágica", "sng"), ("Collar isabelino u otros", "otros")
    ];

    private static EpicrisisBloqueDto SalidaRecuperacion(FilaClinica s) => new()
    {
        Titulo = "Salida de recuperación",
        Detalle = Unir(Fecha(s.Fecha("Fecha")), Prefijo("a ", s.Texto("Destino"))),
        Valores = Valores(
        [
            // Lo primero debería cumplirse siempre, así que un «No» también es información.
            .. AntesDeSalir.Select(x => (x.Etiqueta, (string?)Unir(s.Texto(x.Columna).Length == 0 ? "" : s.Marcado(x.Columna) ? "Sí" : "No", s.Texto("obs" + x.Columna)))),
            .. SaleCon.Select(x => (x.Etiqueta, (string?)Unir(s.Marcado(x.Columna) ? "Sí" : "", s.Texto("obs" + x.Columna))))
        ])
    };

    private static string Asa(int clase) => clase switch { 1 => "ASA I", 2 => "ASA II", 3 => "ASA III", 4 => "ASA IV", 5 => "ASA V", _ => "" };

    private static string Marcados(FilaClinica fila, params (string Columna, string Texto)[] casillas) =>
        string.Join(", ", casillas.Where(c => fila.Marcado(c.Columna)).Select(c => c.Texto));

    [GeneratedRegex(@"Gasas Ini:(\S*) Adic:(\S*) Fin:(.*?) Comp:[^.]*(?:\.\s*|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ConteoGasas();
}
