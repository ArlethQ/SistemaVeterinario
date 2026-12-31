using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Microsoft.Extensions.Options;
using Simetric.Services;

namespace HosvetKardex.Web.Services.AsistenteIa;

public sealed partial class AsistenteIaService(
    ISqlDataService sql,
    IEmpresaVeterinariaActual empresaActual,
    SessionStateService session,
    OpenAiClientService openAi,
    AsistenteIaKnowledgeCatalog knowledgeCatalog,
    AsistenteIaToolsService toolsService,
    FoliosEmpresaService folios,
    DosisMedicamentosService dosisMedicamentos,
    IOptionsMonitor<OpenAiOptions> optionsMonitor,
    ILogger<AsistenteIaService> logger)
{
    private const int MaxIteracionesTools = 4;
    private const string HistorialPaciente = "resumir_historial_paciente";
    private const string BuscarModulo = "buscar_modulo_sistema";
    private const int MaxAreasExtra = 2;
    private const int MaxCaracteresPregunta = 2000;
    private const int MaxEnlacesRespuesta = 10;
    /// <summary>Estado del mensaje que explica por qué no se pudo guardar una tarjeta.</summary>
    private const string NoGuardada = "NO_GUARDADA";
    private static volatile bool _esquemaVerificado;
    private static readonly SemaphoreSlim EsquemaLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>Conserva las tildes: estos textos los lee la IA.</summary>
    private static readonly JsonSerializerOptions JsonLegible = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [GeneratedRegex(@"(?<![A-Za-z0-9:/])(/[a-z0-9][a-z0-9\-/]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexRutasInternas();

    // Línea que solo contiene un enlace markdown (opcionalmente como viñeta): "- [Ver expediente](https://...)".
    [GeneratedRegex(@"^[ \t]*(?:[-*•]|\d+\.)?[ \t]*\[[^\]\n]+\]\([^)\n]+\)[ \t]*\r?(?:\n|$)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RegexLineaSoloEnlace();

    [GeneratedRegex(@"\[([^\]\n]+)\]\([^)\n]+\)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexEnlaceMarkdown();

    [GeneratedRegex(@"\d\s*(?:mg|mcg|µg|μg|ug|g|ml|cc|ui|u\.i\.|mui|meq|miligramos?|microgramos?|mililitros?|unidades|iu|milligrams?|micrograms?|milliliters?|units?)\s*(?:/|por\s+(?:cada\s+)?|per\s+)\s*(?:kg|kilos?|kilogramos?|kilograms?|lbs?|pounds?|m2|m²)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDosisPorPeso();

    [GeneratedRegex(@"\d\s*(?:mg|mcg|µg|μg|ug|ml|cc|ui|meq|miligramos?|microgramos?|mililitros?|gotas?|tabletas?|comprimidos?|c[áa]psulas?|iu|milligrams?|micrograms?|milliliters?|drops?|tablets?|pills?|capsules?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCantidadFarmaco();

    [GeneratedRegex(@"\bcada\s+\d+\s*(?:-|a|o)?\s*\d*\s*(?:h\b|hs\b|hrs?\b|horas?|d[íi]as?)|\b(?:al|por|veces|vez)\s+(?:al\s+)?d[íi]a\b|\bdiari[oa]s?\b|\bpor\s+(?:toma|dosis)\b|\bdosis\b|\bdosific|\badmin[ií]str(?:ar(?:se|l[oae]s?)?|e(?:n|se|l[oae]s?)?|a|an|ad[oa]s?|ando)\b|\bevery\s+(?:\d+|other|\w+)\s*(?:-|to|or)?\s*\d*\s*(?:h\b|hrs?\b|hours?|days?)|\b(?:once|twice|times)\s+(?:a|per|daily)\b|\b(?:a|per)\s+day\b|\bdaily\b|\bdos(?:e|es|age|ing)\b|\bgive\b|\b(?:sid|bid|tid|qid|q\d+h)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPautaAdministracion();

    /// <summary>
    /// Indica si el texto contiene una dosis, para que la interfaz muestre el aviso de "dosis no verificada".
    /// Lo decide el código y no el modelo. Ante la duda avisa: un aviso de más es preferible a uno de menos.
    /// </summary>
    public static bool ContieneDosis(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var limpio = texto.Replace("*", string.Empty);
        return RegexDosisPorPeso().IsMatch(limpio) ||
            (RegexCantidadFarmaco().IsMatch(limpio) && RegexPautaAdministracion().IsMatch(limpio));
    }

    [GeneratedRegex(@"\(?https?://[^\s)]+\)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexUrlAbsoluta();

    [GeneratedRegex(@"\b([oó]rden(es)?|citas?|nhcl|turnos?|cirug[ií]as?|horarios?|ag[eé]nd\w*|stock|existencias?|expedientes?|historial(es)?|peluquer[ií]as?|petshop|pedidos?|(le|les|se le) (recet|mand|prescrib|aplic)(aron|ó|aste|ieron|ió)|precios?|tarifas?|en\s+cu[aá]nto\s+est[aá]n?|cu[aá]nto\s+(?:vale|valen|sale|salen)|cuestan?|cobr(?:a|an|amos|as)|valor\s+(?:de|del)|orders?|appointments?|(qu[eé]|cu[aá]l(es)?|cu[aá]nt[oa]s|mis|lista de|list of|which|how many|my) (pacientes|mascotas|nombres|m[eé]dic[oa]s|doctor(?:es|as)|veterinari[oa]s|especialistas|cirujan[oa]s|patients|pets)|qui[eé]n(?:es)?\s+atienden?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPreguntaPorDatos();

    // Todo el mensaje es un cierre o un saludo. "No, mejor el martes" no lo es: trae un dato.
    [GeneratedRegex(@"^\W*(?:(?:ya no(?: l[oa])?(?: quiero| necesito)?|no,? gracias|(?:muchas )?gracias|listo|hola|buenos d[ií]as|buenas(?: tardes| noches)?|chao|adi[oó]s|nada(?: m[aá]s)?|d[eé]jal[oa]|olv[ií]dal[oa]|cancela(?:r|l[oa])?)\W*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCierreOCortesia();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex RegexSaltosMultiples();

    [GeneratedRegex(@"\bno (?:tengo|hay|encuentro|encontr[eé]|existe|dispongo|cuento|tienes?|puedo|est[aá])\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoLoSabe();

    public async Task<ConversacionIaActualDto> ObtenerConversacionActivaAsync()
    {
        var options = optionsMonitor.CurrentValue;
        // Sin clave se abre un chat limpio en el que no se puede escribir, en vez de fallar con cada pregunta.
        bool disponible = openAi.EstaDisponible();
        var ctx = await ResolverContextoAsync();
        if (ctx is null)
        {
            return new ConversacionIaActualDto
            {
                AsistenteHabilitado = disponible,
                CuotaRestanteHoy = 0
            };
        }

        await AsegurarEsquemaAsync();
        var tareaCuota = CalcularCuotaRestanteAsync(ctx.Value.IdEmpresa, options.DailyLimitPerCompany);
        var tareaPermisos = knowledgeCatalog.ObtenerPermisosActualesAsync();
        var tareaConversacion = sql.QueryFirstOrDefaultAsync<ConversacionRow>("""
            SELECT TOP (1) IdConversacion, ISNULL(Titulo, '') AS Titulo
            FROM dbo.vt_ia_conversaciones
            WHERE IdEmpresa = @IdEmpresa
              AND IdUsuario = @IdUsuario
              AND Activa = 1
            ORDER BY FechaUltimaAct DESC, IdConversacion DESC;
            """, new { ctx.Value.IdEmpresa, ctx.Value.IdUsuario });
        await Task.WhenAll(tareaCuota, tareaPermisos, tareaConversacion);
        int cuotaRestante = await tareaCuota;
        var permisos = await tareaPermisos;
        var conv = await tareaConversacion;

        var chatNuevo = new ConversacionIaActualDto { AsistenteHabilitado = disponible, CuotaRestanteHoy = cuotaRestante };
        if (conv is null || !disponible) return chatNuevo;

        var filas = SinFallosIa((await sql.QueryAsync<MensajeRow>("""
            SELECT TOP (30)
                IdMensaje, IdConversacion, Rol, Contenido, ToolName, ToolPayloadJson, AccionEstado, Modelo, FechaCreacion
            FROM dbo.vt_ia_mensajes
            WHERE IdConversacion = @IdConversacion
              AND IdEmpresa = @IdEmpresa
              AND Rol IN ('user', 'assistant')
            ORDER BY IdMensaje DESC;
            """, new { conv.IdConversacion, ctx.Value.IdEmpresa }))
            .Reverse());
        if (filas.Count == 0) return chatNuevo;

        var mensajes = filas.Select(f =>
        {
            var accion = LeerTarjeta(f);
            var contenido = f.Contenido ?? string.Empty;
            List<EnlaceNavegacionIaDto> enlaces = [];
            if (f.Rol == "assistant")
            {
                contenido = LimpiarEnlacesTexto(contenido);
                // Los mensajes antiguos no guardaban sus botones: se sacan de las rutas del texto.
                enlaces = (accion?.Enlaces ?? LeerEnlaces(f)).Concat(ExtraerEnlacesPermitidosDesdeTexto(contenido, permisos))
                    .Where(e => knowledgeCatalog.PermiteRuta(permisos, e.Ruta))
                    .DistinctBy(e => e.Ruta, StringComparer.OrdinalIgnoreCase).Take(MaxEnlacesRespuesta).ToList();
                contenido = OcultarRutas(contenido, permisos);
            }
            return new MensajeChatIaDto
            {
                IdMensaje = f.IdMensaje,
                IdConversacion = f.IdConversacion,
                Rol = f.Rol,
                Contenido = contenido,
                FechaCreacion = f.FechaCreacion,
                Modelo = f.Modelo,
                Enlaces = enlaces,
                AccionPendiente = accion,
                DosisRegistrada = LeerPayload(f)?["dosis"]?.ToString(),
                EsError = accion is null && f.AccionEstado is "ERROR" or NoGuardada
            };
        }).ToList();

        return new ConversacionIaActualDto
        {
            IdConversacion = conv.IdConversacion,
            Titulo = conv.Titulo,
            Mensajes = mensajes,
            CuotaRestanteHoy = cuotaRestante,
            AsistenteHabilitado = disponible
        };
    }

    /// <summary>
    /// Quita los turnos en los que la IA no respondió (sin clave, sin conexión, límite…): al volver a abrir el chat, ese aviso
    /// de otro momento parecía actual.
    /// </summary>
    /// <param name="conservarPreguntasDesde">Las preguntas fallidas posteriores se quedan: el usuario puede decir "otra vez".</param>
    private static List<MensajeRow> SinFallosIa(IEnumerable<MensajeRow> filas, DateTime? conservarPreguntasDesde = null)
    {
        var quedan = new List<MensajeRow>();
        // Sin respuesta también es un fallo, salvo la que se está contestando ahora.
        bool fallo = conservarPreguntasDesde is null;
        foreach (var f in filas.Reverse())
        {
            if (f.Rol == "assistant") fallo = f.AccionEstado == "ERROR" && string.IsNullOrEmpty(f.ToolName);
            if (!fallo || (f.Rol == "user" && f.FechaCreacion >= conservarPreguntasDesde)) quedan.Add(f);
            if (f.Rol == "user") fallo = true;
        }
        quedan.Reverse();
        return quedan;
    }

    public async Task IniciarNuevaConversacionAsync()
    {
        var ctx = await ResolverContextoAsync();
        if (ctx is null) return;

        await AsegurarEsquemaAsync();
        await sql.ExecuteAsync("""
            UPDATE dbo.vt_ia_conversaciones
            SET Activa = 0, FechaUltimaAct = SYSUTCDATETIME()
            WHERE IdEmpresa = @IdEmpresa
              AND IdUsuario = @IdUsuario
              AND Activa = 1;
            """, new { ctx.Value.IdEmpresa, ctx.Value.IdUsuario });
    }

    public async Task<RespuestaAsistenteIaDto> EnviarMensajeAsync(
        string pregunta,
        long? idConversacion,
        string? rutaActual,
        CancellationToken cancellationToken = default)
    {
        var options = optionsMonitor.CurrentValue;
        if (!options.Enabled)
        {
            return ErrorRespuesta(0, "El asistente de IA está deshabilitado en la configuración actual.", 0);
        }

        var preguntaLimpia = (pregunta ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(preguntaLimpia))
        {
            return ErrorRespuesta(idConversacion ?? 0, "Escribe una consulta para continuar.", 0);
        }

        if (preguntaLimpia.Length > MaxCaracteresPregunta)
        {
            preguntaLimpia = preguntaLimpia[..MaxCaracteresPregunta];
        }

        var ctx = await ResolverContextoAsync();
        if (ctx is null)
        {
            return ErrorRespuesta(0, "Debes iniciar sesión en una empresa y sucursal activas para usar el asistente.", 0);
        }

        await AsegurarEsquemaAsync();

        // Lecturas independientes a la vez: cada viaje a la base suma espera al usuario.
        var tareaCuota = CalcularCuotaRestanteAsync(ctx.Value.IdEmpresa, options.DailyLimitPerCompany);
        var tareaPermisos = knowledgeCatalog.ObtenerPermisosActualesAsync();
        var idAbierto = AsistenteIaExpedienteService.NhclDesdeRuta(rutaActual);
        var tareaNhcl = folios.ObtenerAsync("NHCL", idAbierto);
        var tareaOrden = folios.ObtenerAsync("ORDEN", AsistenteIaExpedienteService.OrdenDesdeRuta(rutaActual));
        var tareaDosis = dosisMedicamentos.ObtenerAsync(ctx.Value.IdEmpresa);
        await Task.WhenAll(tareaCuota, tareaPermisos, tareaNhcl, tareaOrden, tareaDosis);

        int cuotaRestante = await tareaCuota;
        if (options.DailyLimitPerCompany > 0 && cuotaRestante <= 0)
        {
            return ErrorRespuesta(idConversacion ?? 0,
                $"Se alcanzó el límite diario de {options.DailyLimitPerCompany} consultas de IA para esta empresa. Podrás continuar mañana.",
                0);
        }

        // Antes de guardar la pregunta: así no queda un error en la conversación ni se descuenta una consulta.
        if (!openAi.EstaDisponible()) return ErrorRespuesta(idConversacion ?? 0, OpenAiClientService.NoDisponible, cuotaRestante);

        var permisos = await tareaPermisos;
        // Sin la tabla (script 012), el asistente da dosis de su conocimiento general con el aviso de no verificada.
        var tablaDosis = await tareaDosis;
        bool conDosis = tablaDosis.Count > 0;
        var rutaLimpia = LimpiarRutaRelativa(rutaActual);
        var (convId, filas) = await RegistrarPreguntaAsync(ctx.Value.IdEmpresa, ctx.Value.IdSucursal, ctx.Value.IdUsuario,
            idConversacion, preguntaLimpia, rutaLimpia);
        cuotaRestante = Math.Max(0, cuotaRestante - 1);

        int maxContexto = options.MaxMessagesInContext > 0 ? options.MaxMessagesInContext : 16;
        var historial = SinFallosIa(filas, conservarPreguntasDesde: DateTime.UtcNow.AddMinutes(-10))
            .Where(f => f.Rol is "user" or "assistant" && !string.IsNullOrWhiteSpace(f.Contenido))
            .TakeLast(maxContexto).ToList();
        var ultimaRespuesta = historial.LastOrDefault(m => m.Rol == "assistant");

        var mensajesOpenAi = new List<OpenAiChatMessage> { Sistema(string.Empty) }; // Las instrucciones, cuando se sepa de qué trata.
        var antiguas = historial.Where(m => m.Rol == "assistant").SkipLast(2).Select(m => m.IdMensaje).ToHashSet();
        foreach (var item in historial)
        {
            mensajesOpenAi.Add(new OpenAiChatMessage { Role = item.Rol, Content = antiguas.Contains(item.IdMensaje) ? RecortarAntigua(item.Contenido) : item.Contenido });
            if (item.Rol == "assistant" && LeerTarjeta(item) is { } tarjeta)
                mensajesOpenAi.Add(Sistema(DescribirTarjeta(tarjeta)));
        }

        var tramite = ObtenerTramiteEnCurso(filas);
        // "Actívalo" o "sí" tras avisar de que está desactivado: repetía el aviso porque la IA volvía a intentar crearlo.
        var (pideActivar, codigoPorActivar) = PideActivar(preguntaLimpia, ultimaRespuesta?.Contenido);
        // "¿Cómo cancelo una cita?" pide que se lo expliquen, no que se haga.
        bool comoSeHace = TemasIa.PideComoSeHace(preguntaLimpia), pideAccion = pideActivar || (!comoSeHace && RegexPideAccion().IsMatch(preguntaLimpia));
        bool otroIdioma = EscribeEnOtroIdioma(preguntaLimpia);
        var (contenidoFinal, abandona) = ResponderSinIa(tramite, preguntaLimpia, ultimaRespuesta?.Contenido);
        contenidoFinal ??= ResponderFuente(preguntaLimpia, ultimaRespuesta is null ? null : LeerPayload(ultimaRespuesta)?["fuentes"]?.ToString(), tablaDosis);
        contenidoFinal ??= ResponderSobreElAsistente(preguntaLimpia, permisos);
        if (tramite is null) contenidoFinal ??= ResponderCortesia(preguntaLimpia, ultimaRespuesta?.Contenido);
        EnlaceNavegacionIaDto? botonFrecuente = null;
        if (contenidoFinal is null) (contenidoFinal, botonFrecuente) = ResponderFrecuente(preguntaLimpia, permisos);
        var dosisConsultadas = new List<DosisConsultada>();
        if (contenidoFinal is null && conDosis && !pideAccion && !otroIdioma && tramite is null)
            (contenidoFinal, dosisConsultadas) = ResponderDosis(historial.Where(m => m.Rol == "user").Select(m => m.Contenido ?? string.Empty), tablaDosis);
        // "¿Qué otras categorías hay?" al crear un producto: la IA elegía una en vez de enseñarlas.
        if (contenidoFinal is null && PideCategorias(tramite, preguntaLimpia, ultimaRespuesta?.Contenido))
            contenidoFinal = await toolsService.ListarCategoriasAsync(tramite!.Herramienta == "proponer_crear_servicio",
                soloLasQueFaltan: ultimaRespuesta?.Contenido?.Contains(AsistenteIaToolsService.HayMasCategorias, StringComparison.Ordinal) == true,
                faltaPrecio: ultimaRespuesta?.Contenido?.Contains(AsistenteIaToolsService.PreguntaPrecio, StringComparison.Ordinal) == true);
        // "Mejor cancélala" mientras se cambiaba una cita: es esa cita, no otra.
        bool cancelaEsaCita = tramite?.Herramienta == "proponer_modificar_cita" && !tramite.Interrumpido
            && RegexCancela().IsMatch(preguntaLimpia) && !RegexNoCancela().IsMatch(preguntaLimpia);
        // Pide otra acción: puede ser la misma u otra distinta, así que lo anterior solo se le recuerda.
        if (tramite is { ConTarjeta: false } && pideAccion && !cancelaEsaCita) tramite = tramite with { Interrumpido = true };
        var farmacosNombrados = conDosis ? DosisMedicamentosService.Nombrados(preguntaLimpia, tablaDosis).ConvertAll(f => f.Farmaco) : [];
        bool nombraFarmaco = farmacosNombrados.Count > 0;
        var (temas, clinica) = otroIdioma ? default : TemasDe(preguntaLimpia, filas, tramite, pideAccion, nombraFarmaco);
        // "¿Cómo registro una vacuna?" con un expediente abierto no es por ese paciente.
        bool pideAyuda = comoSeHace && !clinica && !pideAccion;
        // "¿Cuánto pesa?" con un expediente en pantalla es por ese paciente; si acaba de abrir otro, por el nuevo. La IA preguntaba de quién.
        var (nhclAbierto, ordenAbierta) = (await tareaNhcl, await tareaOrden);
        bool porElPaciente = !pideAyuda && PreguntaPorElPaciente(preguntaLimpia);
        bool sobreElAbierto = nhclAbierto is > 0 && porElPaciente;
        bool acabaDeAbrirlo = sobreElAbierto && nhclAbierto != nhclAlConsultar;
        // En plena cita o cirugía el expediente no hace falta y solo retrasa la respuesta.
        ExpedienteAdjunto? expedienteAdjunto = null;
        List<string> otros = [];
        var preguntasAnteriores = historial.Where(m => m.Rol == "user").Select(m => m.Contenido ?? string.Empty).SkipLast(1).ToList();
        var preguntaAnterior = preguntasAnteriores.LastOrDefault();
        // De "¿le doy meloxicam?", "¿y cuánto sería?" y "pesa 4 kg", la primera.
        var preguntaDelFarmaco = preguntasAnteriores.FindLast(p => !SigueDelFarmaco(p) || DosisMedicamentosService.Nombrados(p, tablaDosis).Count > 0);
        bool deOtraCosa = EsDeOtraCosa(preguntaLimpia) || (RegexSigue().IsMatch(preguntaLimpia) && !porElPaciente && EsDeOtraCosa(preguntaAnterior));
        if (contenidoFinal is null && !pideAccion && !pideAyuda && !deOtraCosa && !otroIdioma && (tramite is null || tramite.Interrumpido || tramite.Herramienta == HistorialPaciente) && !RegexCierreOCortesia().IsMatch(preguntaLimpia))
            (expedienteAdjunto, otros) = await AdjuntarExpedienteAsync(mensajesOpenAi, filas, preguntaLimpia, historial.Count > 0 ? historial[0].IdMensaje : 0,
                idAbierto, nhclAbierto, acabaDeAbrirlo, permisos, cancellationToken);
        // Ya dijo de qué mascota era: no queda nada por preguntar.
        if (expedienteAdjunto is not null && tramite?.Herramienta == HistorialPaciente) tramite = null;

        bool enEspanol = EscribeEnEspanol(preguntaLimpia), extensa = TemasIa.PideExtenso(preguntaLimpia);
        mensajesOpenAi.Add(Sistema(Recordatorio(enEspanol, extensa)));
        if (tramite is not null) mensajesOpenAi.Add(Sistema(InstruccionTramite(tramite)));
        if (expedienteAdjunto is { Nuevo: true })
            mensajesOpenAi.Add(Sistema($"El último expediente consultado es el de {expedienteAdjunto.Datos.Enlaces[0].Titulo}. Si la pregunta es por un paciente, es por ese, aunque antes se hablara de otro: responde con sus datos."));

        // Lo que consta de verdad: lo dicho por el usuario y los datos consultados.
        var dichoUsuario = string.Join('\n', historial.Where(m => m.Rol == "user").Select(m => m.Contenido));
        var expediente = expedienteAdjunto?.Datos.JsonParaModelo;
        var consta = new StringBuilder(dichoUsuario).AppendLine().AppendLine(expediente);
        bool buscaDosis = conDosis && contenidoFinal is null && !pideAccion && tramite is null && !otroIdioma && PreguntaPorDosis(preguntaLimpia, preguntaDelFarmaco, nombraFarmaco);
        bool porUnFarmaco = buscaDosis || (contenidoFinal is null && !pideAccion && tramite is null && PreguntaPorUnFarmaco(preguntaLimpia, preguntaDelFarmaco));
        // "¿Y cuánto sería?" después de "¿le doy meloxicam?" sigue siendo del meloxicam.
        // "¿Qué le doy para el dolor?" y "¿y si le doy Traumeel?" ya no: si es otro antiinflamatorio, hay que avisar otra vez.
        bool nombraAlguno = nombraFarmaco || TemasIa.NombraFarmaco(preguntaLimpia) || EsAntiinflamatorio(preguntaLimpia) || NombraOtroFarmaco(preguntaLimpia, expedienteAdjunto?.Datos.Enlaces[0].Titulo);
        bool siguePorLaDosis = !nombraAlguno && SigueDelFarmaco(preguntaLimpia), sigueConElMismo = siguePorLaDosis || (!nombraAlguno && !RegexPideOtro().IsMatch(preguntaLimpia));
        var loQueSeDa = DosisMedicamentosService.ConGenericos(sigueConElMismo ? $"{preguntaDelFarmaco} {preguntaLimpia}" : preguntaLimpia, tablaDosis);
        if (buscaDosis && siguePorLaDosis) farmacosNombrados = DosisMedicamentosService.Nombrados(preguntaDelFarmaco ?? string.Empty, tablaDosis).ConvertAll(f => f.Farmaco);
        bool sabeElFarmaco = farmacosNombrados.Count > 0;
        bool pideAine = porUnFarmaco && EsAntiinflamatorio(loQueSeDa) && !RegexSoloEnElSitio().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(loQueSeDa));
        var riesgosDichos = RiesgosConAine(dichoUsuario);
        // Ya lo nombra en la pregunta o se le acaba de decir y sigue preguntando por lo mismo.
        bool YaLoSabe(Hallazgo h) => h.Patron.IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(preguntaLimpia))
            || (sigueConElMismo && expedienteAdjunto is not { Nuevo: true } && Cita(ultimaRespuesta?.Contenido, h));
        string AvisoHallazgos()
        {
            var suyos = HallazgosPara(loQueSeDa, expediente, pideAine, tablaDosis);
            return InstruccionHallazgos(suyos.FindAll(h => !YaLoSabe(h)), suyos.FindAll(YaLoSabe), pideAine);
        }
        (decimal Kilos, DateTime? Fecha)? PesoSuyo() => RegexCasoGeneral().IsMatch(preguntaLimpia) ? null : PesoDelPaciente(expediente, DichoDelCaso(filas, expediente));
        if (porUnFarmaco)
        {
            mensajesOpenAi.Add(Sistema(InstruccionFarmaco(pideAine ? riesgosDichos : []) + AvisoHallazgos() + (conDosis ? InstruccionDosis : string.Empty)
                + (PesoImposible(expediente) is { } imposible ? $" El último peso registrado es de {imposible}: dilo y no calcules con él." : string.Empty)
                + (PesoSuyo() is { } peso ? $" Su peso es {PesoEscrito(peso.Kilos, peso.Fecha)}: dilo junto a la dosis." : string.Empty)));
            if (pideAine) riesgosDichos = []; // Ya está avisada.
        }

        var enlacesAcumulados = new List<EnlaceNavegacionIaDto>();
        var sugeridos = new List<EnlaceNavegacionIaDto>(); // Pantallas que encontró la búsqueda: solo llevan botón las que se nombren.
        if (botonFrecuente is not null) enlacesAcumulados.Add(botonFrecuente);
        AccionPendienteIaDto? accionPendiente = null;
        // Una pregunta puede usar el modelo pequeño para buscar y el grande para redactar, y cada uno tiene su precio.
        var consumo = new Dictionary<string, (int Entrada, int Salida)>(StringComparer.Ordinal);
        int? maxTokens = expedienteAdjunto is null ? null : MaxTokensExpediente;
        bool enTramite = tramite is { ConTarjeta: false, Interrumpido: false };
        // La IA llegó a decir que una orden no existía sin haberla buscado, y a contestar "cuáles hay" de memoria: si preguntan
        // por datos, piden una acción o están contestando a un trámite, la primera respuesta tiene que pasar por una herramienta.
        bool esDato = RespondeConUnDato(preguntaLimpia);
        // "Mejor en la mañana" con la tarjeta delante es cambiarla. Si elegía la IA, contestaba de memoria con horas inventadas o
        // buscaba una cita ya guardada.
        bool corrigeTarjeta = tramite is { ConTarjeta: true, Interrumpido: false } && tramite.Herramienta != "proponer_cancelar_cita" && esDato && !pideAccion
            && (RegexCorreccion().IsMatch(preguntaLimpia) || RegexFranja().IsMatch(preguntaLimpia) || RegexDiaUHora().IsMatch(preguntaLimpia));
        bool faltaElPaciente = expedienteAdjunto is null && (otros.Count > 0 || sobreElAbierto || (porElPaciente && RegexDeAlguien().IsMatch(preguntaLimpia)));
        bool cortesia = otroIdioma || RegexCierreOCortesia().IsMatch(preguntaLimpia);
        if (buscaDosis) (temas, clinica) = (temas | TemaIa.Clinica, true);
        if (expedienteAdjunto is not null || faltaElPaciente) temas |= TemaIa.Pacientes;
        if (pideActivar) temas |= TemaIa.CambiarCatalogo;
        // El modelo grande solo para lo clínico y los expedientes: cuesta unas 17 veces más.
        bool complejo = expedienteAdjunto is not null || (clinica && !pideAccion && !enTramite);
        int areasAbiertas = 0;
        bool masAreas = true;
        void PonerInstrucciones() => mensajesOpenAi[0] = Sistema(ConstruirSystemPrompt(temas, permisos, rutaLimpia, nhclAbierto, ordenAbierta, conDosis, enEspanol));
        void Abrir(TemaIa nuevos)
        {
            if ((nuevos & ~temas) == TemaIa.Ninguno) return;
            temas |= nuevos;
            PonerInstrucciones();
        }
        string eleccion = cancelaEsaCita ? "proponer_cancelar_cita"
            : codigoPorActivar is not null && !otroIdioma ? "proponer_activar_producto"
            : cortesia ? "auto"
            : (enTramite && esDato) || corrigeTarjeta ? tramite!.Herramienta
            : buscaDosis && sabeElFarmaco && !faltaElPaciente ? AsistenteIaToolsService.ConsultarDosis
            : pideAyuda && !enTramite ? BuscarModulo // De memoria inventaba botones y menús.
            : enTramite || pideAccion || buscaDosis || faltaElPaciente || (esDato && tramite is not null)
                || (RegexPreguntaPorDatos().IsMatch(preguntaLimpia) && !(expedienteAdjunto is not null && (otros.Count > 0 || porElPaciente)))
                || CorrigeUnaBusqueda(filas, preguntaLimpia)
                || (expedienteAdjunto is null && SigueUnaConsulta(filas, preguntaLimpia)) ? "required" : "auto";
        bool unaHerramienta = enTramite || pideAccion || corrigeTarjeta;
        // Lo que se ha dicho hasta ahora: un nombre o un número que no esté aquí se lo inventó la IA.
        var dicho = new StringBuilder($"NHCL {nhclAbierto}\n{ordenAbierta}\n");
        foreach (var item in historial) dicho.AppendLine(item.Contenido);
        if (tramite is not null) dicho.AppendLine(tramite.Argumentos);
        dicho.AppendLine(expediente);
        string? modeloUsado = null;
        bool redactadoPorHerramienta = contenidoFinal is not null, cortada = false, revisada = false, dosisPedida = false, dosisRevisada = false;
        // Pacientes cuyo expediente tiene delante la IA en esta respuesta y de cuáles se habló antes.
        var consultados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? idConsultado = null;
        void Consultado(EnlaceNavegacionIaDto paciente) { consultados.Add(paciente.Titulo); idConsultado = AsistenteIaExpedienteService.NhclDesdeRuta(paciente.Ruta); }
        if (expedienteAdjunto is not null) Consultado(expedienteAdjunto.Datos.Enlaces[0]);
        List<string> PacientesAnteriores() => PacientesEnlazados(filas).Select(e => e.Titulo).Where(n => !consultados.Contains(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var herramientasUsadas = new List<string>();
        (decimal Kilos, DateTime? Fecha)? pesoUsado = null;
        string? alergiasDelAlta = null;
        // El fármaco, la especie y el peso los pone el código.
        string ConsultaDeDosis(string argumentos)
        {
            var suyo = PesoSuyo();
            argumentos = AjustarConsultaDeDosis(argumentos, preguntaLimpia, dichoUsuario, dicho.ToString(), expediente, suyo?.Kilos);
            if (expediente is not null && decimal.TryParse(LeerDato(argumentos, "peso"), NumberStyles.Number, CultureInfo.InvariantCulture, out var kilos))
                pesoUsado = kilos == suyo?.Kilos ? suyo : (kilos, null);
            return argumentos;
        }
        // Lo que consta en el expediente y la respuesta tiene que decir. "¿Qué le doy para el dolor?" también cuenta si contesta con un antiinflamatorio.
        List<Hallazgo> PorDecir(string texto)
        {
            if (expediente is null || !(porUnFarmaco || herramientasUsadas.Contains(AsistenteIaToolsService.ConsultarDosis))) return [];
            bool aine = pideAine || DaUnAine(texto);
            return HallazgosPara(loQueSeDa, expediente, aine, tablaDosis).FindAll(h => (aine || h.Impide) && !YaLoSabe(h));
        }
        RespaldoDosis RespaldoDeDosis() => RespaldarDosis(preguntaLimpia, consta.ToString(), dosisConsultadas, tablaDosis, buscaDosis || herramientasUsadas.Contains(AsistenteIaToolsService.ConsultarDosis));
        bool NoVaUnAine() => expediente is not null && HallazgosPara(loQueSeDa, expediente, aine: true, tablaDosis).Exists(h => h.Impide);
        var guardado = !abandona ? Task.CompletedTask : GuardarHerramientasAsync(Task.CompletedTask,
            [new { IdConversacion = convId, ctx.Value.IdEmpresa, Contenido = "{}", ToolName = TramiteAbandonado, ToolPayloadJson = (string?)null }]);
        if (expedienteAdjunto is { Nuevo: true })
        {
            // Queda como si lo hubiera pedido la IA: así las preguntas siguientes son sobre él.
            enlacesAcumulados.AddRange(expedienteAdjunto.Datos.Enlaces.Where(e => knowledgeCatalog.PermiteRuta(permisos, e.Ruta)));
            guardado = GuardarHerramientasAsync(guardado, [new
            {
                IdConversacion = convId, ctx.Value.IdEmpresa, Contenido = expedienteAdjunto.Datos.JsonParaModelo, ToolName = HistorialPaciente,
                ToolPayloadJson = JsonSerializer.Serialize(new { toolCallId = LlamadaExpediente, arguments = expedienteAdjunto.Argumentos }, JsonOptions)
            }]);
        }

        // Con el expediente delante ya se sabe qué fármaco, qué especie y qué peso: se consulta antes y la IA solo redacta. Eran dos llamadas al
        // modelo caro, cada una con el expediente entero.
        if (buscaDosis && sabeElFarmaco && expediente is not null && !faltaElPaciente)
        {
            var argumentos = ConsultaDeDosis(PedirNombrados("{}", farmacosNombrados));
            var exec = await toolsService.EjecutarToolAsync(AsistenteIaToolsService.ConsultarDosis, argumentos, permisos, cancellationToken);
            mensajesOpenAi.Add(new OpenAiChatMessage
            {
                Role = "assistant",
                ToolCalls = [new OpenAiToolCall { Id = LlamadaDosis, Function = new OpenAiFunctionCall { Name = AsistenteIaToolsService.ConsultarDosis, Arguments = argumentos } }]
            });
            mensajesOpenAi.Add(new OpenAiChatMessage { Role = "tool", ToolCallId = LlamadaDosis, Content = exec.JsonParaModelo });
            dicho.AppendLine(exec.JsonParaModelo);
            dosisConsultadas.AddRange(exec.Dosis ?? []);
            herramientasUsadas.Add(AsistenteIaToolsService.ConsultarDosis);
            eleccion = "auto";
            guardado = GuardarHerramientasAsync(guardado, [new
            {
                IdConversacion = convId, ctx.Value.IdEmpresa, Contenido = exec.JsonParaModelo, ToolName = AsistenteIaToolsService.ConsultarDosis,
                ToolPayloadJson = JsonSerializer.Serialize(new { toolCallId = LlamadaDosis, arguments = argumentos }, JsonOptions)
            }]);
        }

        if (contenidoFinal is null) PonerInstrucciones();
        for (int iteracion = 0; iteracion <= MaxIteracionesTools && contenidoFinal is null; iteracion++)
        {
            // Con los datos delante se le recuerda que sea breve: lo que mejor cumple es lo último que lee.
            var enviados = !extensa && mensajesOpenAi.FindLast(m => m.Role != "system")?.Role == "tool" ? [.. mensajesOpenAi, Sistema(AlRedactar)] : mensajesOpenAi;
            // Buscar la dosis de un fármaco nombrado es copiar su nombre: lo hace el modelo pequeño y redacta el grande.
            bool pideNombrados = iteracion == 0 && sabeElFarmaco && eleccion == AsistenteIaToolsService.ConsultarDosis;
            // La última vuelta es para redactar con lo ya consultado.
            var respuesta = await openAi.CompletarChatAsync(enviados, AsistenteIaToolsService.ObtenerDefiniciones(temas, conDosis, cortesia, masAreas, eleccion),
                modelOverride: complejo && !pideNombrados ? options.ComplexModel : null, maxTokens: maxTokens,
                eleccionHerramienta: iteracion == MaxIteracionesTools ? "none" : eleccion, unaHerramienta: unaHerramienta,
                cancellationToken: cancellationToken);
            modeloUsado = respuesta.Modelo ?? modeloUsado;
            if (respuesta.Modelo is { } modelo && respuesta.PromptTokens is > 0)
            {
                var (entrada, salida) = consumo.GetValueOrDefault(modelo);
                consumo[modelo] = (entrada + respuesta.PromptTokens.Value, salida + (respuesta.CompletionTokens ?? 0));
            }
            if (!respuesta.Exito)
            {
                await guardado;
                var errorMsg = respuesta.MensajeErrorUsuario ?? "No se pudo obtener respuesta del asistente de IA.";
                await GuardarMensajeAsistenteAsync(convId, ctx.Value.IdEmpresa, errorMsg, modeloUsado, consumo, "ERROR");
                return ErrorRespuesta(convId, errorMsg, cuotaRestante);
            }

            eleccion = "auto";

            if (respuesta.ToolCalls.Count == 0)
            {
                contenidoFinal = respuesta.Content ?? string.Empty;
                cortada = respuesta.Cortada;
                if (!revisada && herramientasUsadas.Count == 0 && PrecioInventado(contenidoFinal, dicho.ToString()))
                {
                    logger.LogWarning("El Asistente IA dio un precio sin consultarlo: se le obliga a buscarlo.");
                    (contenidoFinal, revisada, eleccion) = (null, true, "consultar_catalogo_productos_servicios");
                    continue;
                }
                bool consultoDosis = dosisPedida || herramientasUsadas.Contains(AsistenteIaToolsService.ConsultarDosis);
                if (conDosis && !dosisRevisada && iteracion < MaxIteracionesTools && DaDosisSinRegistrar(contenidoFinal, RespaldoDeDosis()))
                {
                    logger.LogWarning("El Asistente IA dio una dosis que no está registrada: {Accion}.", consultoDosis ? "la reescribe" : "se le obliga a consultarlas");
                    mensajesOpenAi.Add(new OpenAiChatMessage { Role = "assistant", Content = contenidoFinal });
                    mensajesOpenAi.Add(Sistema(consultoDosis
                        ? "Diste una cifra que no está en lo que devolvió `consultar_dosis`. Escribe de nuevo la respuesta completa solo con las cifras registradas, tal cual; si de un fármaco no hay, dilo y no des ninguna. No menciones este aviso."
                        : "Diste una dosis sin consultarla. Llama a `consultar_dosis` con todos los fármacos que nombraste."));
                    (contenidoFinal, dosisPedida, dosisRevisada, complejo, eleccion) = (null, true, consultoDosis, true, consultoDosis ? "none" : AsistenteIaToolsService.ConsultarDosis);
                    Abrir(TemaIa.Clinica);
                    continue;
                }
                if (revisada || iteracion == MaxIteracionesTools) break;
                var fallos = PorCorregir(contenidoFinal, consultados, PacientesAnteriores(), consta.ToString(), riesgosDichos, PorDecir(contenidoFinal), preguntaLimpia, loQueSeDa, NoVaUnAine(), enEspanol);
                if (fallos is not null) complejo = true;
                // Abreviar solo lo que no es clínico: ahí se podría perder una precaución.
                else if (!extensa && !complejo && EsLarga(contenidoFinal)) fallos = Abreviar;
                if (fallos is null) break;
                logger.LogWarning("El Asistente IA reescribe una respuesta: {Fallos}", fallos);
                mensajesOpenAi.Add(new OpenAiChatMessage { Role = "assistant", Content = contenidoFinal });
                mensajesOpenAi.Add(Sistema(fallos));
                (contenidoFinal, revisada, eleccion) = (null, true, "none");
                continue;
            }
            // Obligado a usar una herramienta, avisa de que el mensaje no la necesita: responde en la siguiente vuelta.
            if (respuesta.ToolCalls.All(t => t.Function.Name == AsistenteIaToolsService.SinHerramienta))
            {
                eleccion = "none"; // Si no, a veces volvía a avisar en cada vuelta.
                continue;
            }

            // Le faltan las herramientas de otra área: se le dan y lo vuelve a intentar.
            if (respuesta.ToolCalls.FindAll(t => t.Function.Name == TemasIa.AbrirArea) is { Count: > 0 } pedidas)
            {
                var nuevos = pedidas.Aggregate(TemaIa.Ninguno, (suma, t) => suma | TemasIa.DeArea(LeerDato(t.Function.Arguments, "area")));
                bool amplia = (nuevos & ~temas) != TemaIa.Ninguno;
                masAreas = amplia && ++areasAbiertas < MaxAreasExtra; // Si ya la tenía, la pedía en cada vuelta.
                if (nuevos.HasFlag(TemaIa.Clinica)) complejo = true;
                Abrir(nuevos);
                respuesta.ToolCalls.RemoveAll(pedidas.Contains);
                if (respuesta.ToolCalls.Count == 0)
                {
                    eleccion = amplia ? "required" : "auto";
                    continue;
                }
            }

            mensajesOpenAi.Add(new OpenAiChatMessage
            {
                Role = "assistant",
                Content = respuesta.Content,
                ToolCalls = respuesta.ToolCalls
            });

            string? textoDirecto = null;
            bool abreExpediente = false;
            var filasTool = new List<object>();
            // Si pide a la vez el expediente y la dosis, el peso sale del expediente.
            foreach (var toolCall in respuesta.ToolCalls.OrderBy(t => t.Function.Name == AsistenteIaToolsService.ConsultarDosis))
            {
                var herramienta = toolCall.Function.Name;
                if (herramienta == AsistenteIaToolsService.ConsultarDosis)
                    toolCall.Function.Arguments = ConsultaDeDosis(pideNombrados ? PedirNombrados(toolCall.Function.Arguments, farmacosNombrados) : toolCall.Function.Arguments);
                else toolCall.Function.Arguments = CompletarArgumentos(herramienta, QuitarNoDichos(herramienta, toolCall.Function.Arguments,
                    dicho.ToString(), dichoUsuario, preguntaLimpia, ultimaRespuesta?.Contenido, tramite), tramite, preguntaLimpia);
                if (herramienta == "proponer_activar_producto" && codigoPorActivar is not null)
                    toolCall.Function.Arguments = $"{{\"idProducto\":{codigoPorActivar}}}";
                if (herramienta == HistorialPaciente)
                    toolCall.Function.Arguments = DelPacienteDeLaPregunta(toolCall.Function.Arguments, preguntaLimpia,
                        otros.Count == 1 ? otros[0] : acabaDeAbrirlo ? $"{nhclAbierto}" : null, nhclAbierto);
                // Una epicrisis completa no cabe en el límite de una respuesta normal y quedaría cortada.
                if (herramienta == "preparar_borrador_alta") (maxTokens, extensa) = (2000, true);
                else if (herramienta == HistorialPaciente) maxTokens = Math.Max(maxTokens ?? 0, MaxTokensExpediente);
                if (herramienta is "preparar_borrador_alta" or HistorialPaciente) complejo = true;
                // Al usar una herramienta recibe también las instrucciones de su tema. Buscar a quién es una cita no lo cambia.
                if (herramienta != "buscar_paciente_o_tutor" || temas == TemaIa.Ninguno) Abrir(TemasIa.DeHerramienta(herramienta));
                // Solo una acción de escritura por turno: la tarjeta muestra una única propuesta,
                // así que las siguientes se rechazan y el modelo lo sabe (no se pierden en silencio).
                bool esPropuesta = herramienta.StartsWith("proponer_", StringComparison.Ordinal);
                var exec = esPropuesta && accionPendiente is not null
                    ? new ResultadoEjecucionToolIa(
                        JsonSerializer.Serialize(new
                        {
                            estado = "NO_GENERADA",
                            mensaje = "Ya se preparó otra acción en este turno. Solo se permite una tarjeta de confirmación a la vez: indica al usuario que confirme o cancele la actual y luego vuelva a pedir esta."
                        }, JsonOptions),
                        [])
                    : await toolsService.EjecutarToolAsync(herramienta, herramienta == BuscarModulo ? ConPregunta(toolCall.Function.Arguments, preguntaLimpia) : toolCall.Function.Arguments,
                        permisos, cancellationToken);

                foreach (var enlace in exec.Enlaces)
                {
                    var lista = herramienta == BuscarModulo ? sugeridos : enlacesAcumulados;
                    if (knowledgeCatalog.PermiteRuta(permisos, enlace.Ruta) &&
                        lista.All(e => !string.Equals(e.Ruta, enlace.Ruta, StringComparison.OrdinalIgnoreCase)))
                    {
                        lista.Add(enlace);
                    }
                }

                accionPendiente = exec.AccionPendiente ?? accionPendiente;
                // Con una tarjeta sin guardar, "no hay ninguna cita" suele ser que la IA buscó donde no era: puede corregirse.
                textoDirecto = exec.EsAviso && tramite is { ConTarjeta: true } ? null
                    : exec.TextoDirecto ?? (tramite is null && (herramienta == TemasIa.OrdenesActivas ? RegexCuantasOrdenes().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(preguntaLimpia))
                        : SoloPreguntaPorUnProducto(preguntaLimpia)) ? exec.TextoSiSoloPreguntaPorEl : null);
                dicho.AppendLine(exec.JsonParaModelo);
                // Las dosis registradas no son datos del paciente: "para prevenir el vómito" no es que haya vomitado.
                if (exec.Dosis is { } registradas) dosisConsultadas.AddRange(registradas);
                else consta.AppendLine(exec.JsonParaModelo);
                if (herramienta == "preparar_borrador_alta") alergiasDelAlta = LeerDato(LeerDato(exec.JsonParaModelo, "registrado") ?? "{}", "alergiasYObservacionesDelPaciente");
                if (herramienta == HistorialPaciente && exec is { TextoDirecto: null, Enlaces.Count: > 0 })
                {
                    Consultado(exec.Enlaces[0]);
                    (expediente, abreExpediente) = (exec.JsonParaModelo, true);
                }
                filasTool.Add(new
                {
                    IdConversacion = convId,
                    ctx.Value.IdEmpresa,
                    Contenido = exec.JsonParaModelo,
                    ToolName = Truncar(exec.Tramite?.Herramienta ?? herramienta, 100),
                    ToolPayloadJson = JsonSerializer.Serialize(new { toolCallId = toolCall.Id, arguments = exec.Tramite?.Argumentos ?? toolCall.Function.Arguments }, JsonOptions)
                });
                mensajesOpenAi.Add(new OpenAiChatMessage { Role = "tool", ToolCallId = toolCall.Id, Content = exec.JsonParaModelo });
            }
            if (abreExpediente && porUnFarmaco && AvisoHallazgos() is { Length: > 0 } avisoHallazgos) mensajesOpenAi.Add(Sistema(avisoHallazgos.TrimStart()));
            // Mientras el modelo redacta; se espera antes de guardar la respuesta para conservar el orden.
            guardado = GuardarHerramientasAsync(guardado, filasTool);

            // El texto de la herramienta va tal cual: llega antes y sin que la IA cambie u omita opciones. Pasa por el modelo si hubo
            // otra consulta que contar, si escriben en otro idioma o si sería repetir la pregunta anterior.
            if (respuesta.ToolCalls.Count == 1 && !string.IsNullOrWhiteSpace(textoDirecto) && !otroIdioma
                && herramientasUsadas.All(ConsultasDeApoyo.Contains) && (accionPendiente is not null || textoDirecto != ultimaRespuesta?.Contenido))
            {
                contenidoFinal = textoDirecto;
                redactadoPorHerramienta = true;
                // Una consulta en medio del trámite: se recuerda qué se estaba preguntando.
                if (enTramite) contenidoFinal += (tramite!.Herramienta, respuesta.ToolCalls[0].Function.Name) switch
                {
                    ("proponer_programar_cirugia", "listar_cirugias") => "\n\n¿Cuál se le hará?",
                    ("proponer_agendar_cita", "consultar_disponibilidad_citas") => "\n\nDime el médico, el día y la hora, y sigo con la cita.",
                    ("proponer_modificar_cita", "consultar_disponibilidad_citas") => "\n\nDime a qué médico, día y hora la cambio.",
                    _ => string.Empty
                };
            }
            herramientasUsadas.AddRange(respuesta.ToolCalls.Select(t => t.Function.Name));
        }

        if (consultados.Count > 0) nhclAlConsultar = nhclAbierto;
        var textoFinal = redactadoPorHerramienta ? contenidoFinal! : LimpiarEnlacesTexto(contenidoFinal);
        if (!redactadoPorHerramienta) textoFinal = AvisarAlergiaEnBorrador(CompletarBorrador(QuitarRelleno(QuitarDerivaciones(textoFinal))), alergiasDelAlta);
        // El botón ya lleva ahí. Si preguntó dónde o cómo se hace, no se quita: es la respuesta.
        if (!redactadoPorHerramienta && !herramientasUsadas.Contains(BuscarModulo) && !TemasIa.PideComoSeHace(preguntaLimpia) && RegexVerMasEnPantalla().Replace(textoFinal, string.Empty).TrimEnd() is { Length: > 0 } sinVerMas) textoFinal = sinVerMas;
        if (conDosis && !redactadoPorHerramienta && RespaldoDeDosis() is var respaldo && DaDosisSinRegistrar(textoFinal, respaldo))
        {
            logger.LogWarning("El Asistente IA insistió en una dosis que no está registrada: se quita.");
            textoFinal = QuitarDosisSinRegistrar(textoFinal, respaldo, dosisConsultadas);
        }
        if (!redactadoPorHerramienta && textoFinal.Length > 0)
        {
            if (pesoUsado is { } usado && dosisConsultadas.Exists(d => d.Dosis.Unidad.Contains("/kg", StringComparison.Ordinal))) textoFinal = DecirPeso(textoFinal, usado.Kilos, usado.Fecha);
            if (!porUnFarmaco && DiagnosticosOmitidos(textoFinal, preguntaLimpia, expediente) is { } omitidos) textoFinal += $"\n\n{omitidos}";
        }
        if (!redactadoPorHerramienta && consultados.Count == 1 && textoFinal.Length > 0)
            textoFinal = NombrarPaciente(textoFinal, consultados.First(), PacientesAnteriores(),
                siempre: otros.Count > 0 || (porElPaciente && (acabaDeAbrirlo || (idAbierto is > 0 && idConsultado != idAbierto))));
        if (!redactadoPorHerramienta && textoFinal.Length > 0 && NoVaUnAine()) textoFinal = QuitarAlternativaIgual(textoFinal, loQueSeDa);
        if (!redactadoPorHerramienta && textoFinal.Length > 0 && Callados(textoFinal, PorDecir(textoFinal)) is { Count: > 0 } callados)
        {
            logger.LogWarning("El Asistente IA no dijo lo que consta en el expediente: se añade.");
            textoFinal = DecirHallazgos(textoFinal, callados);
        }
        if (string.IsNullOrWhiteSpace(textoFinal))
            textoFinal = accionPendiente is not null
                ? "Preparé la tarjeta. Revisa los datos y confírmala si son correctos."
                : "No pude completar la respuesta. ¿Me lo preguntas de otra forma?";
        // Lo decide el código: la IA a veces contestaba en español a quien escribe en inglés sin avisarle.
        if (!otroIdioma && EscribeEnIngles(preguntaLimpia) && !textoFinal.Contains(AvisoIngles, StringComparison.OrdinalIgnoreCase)
            && !historial.Any(m => m.Rol == "assistant" && (m.Contenido ?? string.Empty).Contains(AvisoIngles, StringComparison.OrdinalIgnoreCase)))
            textoFinal = $"{AvisoIngles}\n\n{textoFinal}";
        if (cortada) textoFinal += "\n\nLa respuesta era muy larga y se cortó aquí. Escribe «continúa» para ver el resto.";

        foreach (var enlaceTexto in ExtraerEnlacesPermitidosDesdeTexto(textoFinal, permisos))
        {
            if (enlacesAcumulados.All(e => !string.Equals(e.Ruta, enlaceTexto.Ruta, StringComparison.OrdinalIgnoreCase)))
                enlacesAcumulados.Add(enlaceTexto);
        }
        textoFinal = FechasLegibles(OcultarRutas(textoFinal, permisos));
        // La búsqueda devuelve tres pantallas y salían las tres, aunque la respuesta fuera sobre una o dijera que no lo sabe.
        var nombradas = sugeridos.FindAll(e => textoFinal.Contains(e.NombreModulo, StringComparison.OrdinalIgnoreCase));
        foreach (var e in nombradas.Count > 0 ? nombradas : enlacesAcumulados.Count == 0 && !RegexNoLoSabe().IsMatch(textoFinal) ? sugeridos.Take(1) : [])
            if (enlacesAcumulados.All(x => !string.Equals(x.Ruta, e.Ruta, StringComparison.OrdinalIgnoreCase))) enlacesAcumulados.Add(e);

        // Doble filtro de seguridad sobre los enlaces salientes.
        var enlacesFinales = enlacesAcumulados
            .Where(e => knowledgeCatalog.PermiteRuta(permisos, e.Ruta))
            .Take(MaxEnlacesRespuesta)
            .ToList();
        if (accionPendiente is not null) accionPendiente.Enlaces = enlacesFinales;
        var (dosisRegistrada, fuentesDosis) = accionPendiente is null ? OrigenDeLasDosis(textoFinal, dosisConsultadas) : default;

        await guardado;
        long idMensajeAsistente = await GuardarMensajeAsistenteAsync(
            convId,
            ctx.Value.IdEmpresa,
            textoFinal,
            modeloUsado,
            consumo,
            accionPendiente is not null ? "PENDIENTE" : null,
            accionPendiente?.ToolName,
            accionPendiente is not null ? JsonSerializer.Serialize(accionPendiente, JsonOptions) : GuardarEnlaces(enlacesFinales, dosisRegistrada, fuentesDosis),
            accionPendiente is null ? [] : filas
                .Where(f => f.AccionEstado == "PENDIENTE" && LeerTarjeta(f) is { Clave.Length: > 0 } anterior && anterior.Clave == accionPendiente.Clave)
                .Select(f => f.IdMensaje).ToArray());

        if (accionPendiente is not null)
            accionPendiente.IdMensaje = idMensajeAsistente;

        return new RespuestaAsistenteIaDto
        {
            Exito = true,
            IdConversacion = convId,
            IdMensaje = idMensajeAsistente,
            Respuesta = textoFinal,
            Enlaces = enlacesFinales,
            AccionPendiente = accionPendiente,
            DosisRegistrada = dosisRegistrada,
            CuotaRestanteHoy = cuotaRestante
        };
    }

    public async Task<ResultadoAccionIaDto> ConfirmarAccionAsync(long idMensaje)
    {
        var ctx = await ResolverContextoAsync();
        if (ctx is null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Sesión no autenticada." };

        await AsegurarEsquemaAsync();
        // Reclamo atómico PENDIENTE -> PROCESANDO: evita que dos clics, dos pestañas o un
        // Cancelar concurrente ejecuten la misma escritura dos veces.
        var mensaje = await sql.QueryFirstOrDefaultAsync<AccionMensajeRow>("""
            UPDATE m
            SET m.AccionEstado = 'PROCESANDO'
            OUTPUT inserted.IdMensaje, inserted.IdConversacion, inserted.ToolName, inserted.ToolPayloadJson, deleted.AccionEstado
            FROM dbo.vt_ia_mensajes m
            INNER JOIN dbo.vt_ia_conversaciones c ON c.IdConversacion = m.IdConversacion
            WHERE m.IdMensaje = @IdMensaje
              AND m.IdEmpresa = @IdEmpresa
              AND m.Rol = 'assistant'
              AND c.IdEmpresa = @IdEmpresa
              AND c.IdUsuario = @IdUsuario
              AND m.AccionEstado = 'PENDIENTE';
            """, new { IdMensaje = idMensaje, ctx.Value.IdEmpresa, ctx.Value.IdUsuario });

        if (mensaje is null)
        {
            var estadoActual = await sql.ExecuteScalarAsync<string>("""
                SELECT m.AccionEstado
                FROM dbo.vt_ia_mensajes m
                INNER JOIN dbo.vt_ia_conversaciones c ON c.IdConversacion = m.IdConversacion
                WHERE m.IdMensaje = @IdMensaje
                  AND m.IdEmpresa = @IdEmpresa
                  AND c.IdEmpresa = @IdEmpresa
                  AND c.IdUsuario = @IdUsuario;
                """, new { IdMensaje = idMensaje, ctx.Value.IdEmpresa, ctx.Value.IdUsuario });
            return estadoActual is null
                ? new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Acción no encontrada para esta sesión." }
                : new ResultadoAccionIaDto { Exito = false, Estado = estadoActual, Mensaje = "Esta acción ya fue procesada." };
        }

        if (string.IsNullOrWhiteSpace(mensaje.ToolName) || string.IsNullOrWhiteSpace(mensaje.ToolPayloadJson))
        {
            await MarcarEstadoAccionProcesadaAsync(idMensaje, "ERROR", ctx.Value.IdEmpresa, ctx.Value.IdUsuario);
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "La propuesta no contiene datos válidos para ejecutar." };
        }

        AccionPendienteIaDto? accion;
        try
        {
            accion = JsonSerializer.Deserialize<AccionPendienteIaDto>(mensaje.ToolPayloadJson, JsonOptions);
        }
        catch (JsonException)
        {
            accion = null;
        }

        if (accion is null || string.IsNullOrWhiteSpace(accion.PayloadJson))
        {
            await MarcarEstadoAccionProcesadaAsync(idMensaje, "ERROR", ctx.Value.IdEmpresa, ctx.Value.IdUsuario);
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "No se pudo leer el detalle de la acción propuesta." };
        }

        ResultadoAccionIaDto resultado;
        try
        {
            var permisos = await knowledgeCatalog.ObtenerPermisosActualesAsync();
            resultado = await toolsService.EjecutarAccionConfirmadaAsync(mensaje.ToolName, accion.PayloadJson, permisos);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error confirmando la acción IA {IdMensaje}.", idMensaje);
            resultado = new ResultadoAccionIaDto { Exito = false, Mensaje = "Ocurrió un error al guardar la acción confirmada." };
        }

        resultado.Estado = resultado.Exito ? "CONFIRMADA" : "ERROR";
        try
        {
            await MarcarEstadoAccionProcesadaAsync(idMensaje, resultado.Estado, ctx.Value.IdEmpresa, ctx.Value.IdUsuario);
            // Queda en la conversación: al recargar se sigue viendo y la IA sabe si se guardó.
            await GuardarMensajeAsistenteAsync(mensaje.IdConversacion, ctx.Value.IdEmpresa, resultado.Mensaje, null, [],
                resultado.Exito ? null : NoGuardada, null, GuardarEnlaces(resultado.Enlace is null ? [] : [resultado.Enlace]));
        }
        catch (Exception ex)
        {
            // Lo importante ya se guardó (o no): el usuario debe ver ese resultado aunque falle el registro del chat.
            logger.LogError(ex, "No se pudo registrar en el chat el resultado de la acción IA {IdMensaje}.", idMensaje);
        }
        return resultado;
    }

    private Task<int> MarcarEstadoAccionProcesadaAsync(long idMensaje, string estado, int idEmpresa, int idUsuario) =>
        sql.ExecuteAsync("""
            UPDATE m
            SET m.AccionEstado = @Estado
            FROM dbo.vt_ia_mensajes m
            INNER JOIN dbo.vt_ia_conversaciones c ON c.IdConversacion = m.IdConversacion
            WHERE m.IdMensaje = @IdMensaje
              AND m.IdEmpresa = @IdEmpresa
              AND c.IdEmpresa = @IdEmpresa
              AND c.IdUsuario = @IdUsuario
              AND m.AccionEstado = 'PROCESANDO';
            """, new { Estado = estado, IdMensaje = idMensaje, IdEmpresa = idEmpresa, IdUsuario = idUsuario });

    public async Task<ResultadoAccionIaDto> CancelarAccionAsync(long idMensaje)
    {
        var ctx = await ResolverContextoAsync();
        if (ctx is null)
            return new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "Sesión no autenticada." };

        await AsegurarEsquemaAsync();
        const string mensaje = "Descartado: no se guardó ningún cambio.";
        int filas = await sql.ExecuteScalarAsync<int>("""
            DECLARE @Descartadas TABLE (IdConversacion BIGINT);
            UPDATE m
            SET m.AccionEstado = 'CANCELADA'
            OUTPUT inserted.IdConversacion INTO @Descartadas
            FROM dbo.vt_ia_mensajes m
            INNER JOIN dbo.vt_ia_conversaciones c ON c.IdConversacion = m.IdConversacion
            WHERE m.IdMensaje = @IdMensaje
              AND m.IdEmpresa = @IdEmpresa
              AND c.IdEmpresa = @IdEmpresa
              AND c.IdUsuario = @IdUsuario
              AND m.AccionEstado = 'PENDIENTE';
            INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Contenido)
            SELECT IdConversacion, @IdEmpresa, 'assistant', @Mensaje FROM @Descartadas;
            SELECT COUNT(1) FROM @Descartadas;
            """, new { IdMensaje = idMensaje, ctx.Value.IdEmpresa, ctx.Value.IdUsuario, Mensaje = mensaje });

        return filas > 0
            ? new ResultadoAccionIaDto { Exito = true, Estado = "CANCELADA", Mensaje = mensaje }
            : new ResultadoAccionIaDto { Exito = false, Estado = "ERROR", Mensaje = "No se encontró una acción pendiente para cancelar." };
    }

    private static OpenAiChatMessage Sistema(string texto) => new() { Role = "system", Content = texto };

    /// <summary>
    /// Lo que quedó a medias: la herramienta que hizo una pregunta (o cuya tarjeta sigue sin guardarse) y los datos que ya recibió.
    /// </summary>
    /// <param name="FaltaElegir">Aún no se sabe de qué paciente, cita o producto se trata.</param>
    /// <param name="Interrumpido">Después se habló de otra cosa: solo se retoma si el usuario vuelve a ello.</param>
    private sealed record TramiteEnCurso(string Herramienta, string Argumentos, bool FaltaElegir, bool ConTarjeta, bool Fallo, bool Interrumpido);

    /// <summary>Consultas que se hacen en medio de un trámite sin que este termine.</summary>
    private static readonly HashSet<string> ConsultasDeApoyo =
        ["buscar_paciente_o_tutor", "listar_cirugias", "consultar_disponibilidad_citas", "consultar_citas_agenda", "consultar_peluqueria", "buscar_modulo_sistema"];

    private static TramiteEnCurso? ObtenerTramiteEnCurso(List<MensajeRow> filas)
    {
        const int maxMensajes = 10, maxAjenos = 2; // Con más mensajes de por medio, ya se está hablando de otra cosa.
        int ajenos = 0;
        int fin = filas.FindLastIndex(f => f.Rol == "user"); // Lo posterior a la última pregunta aún no existe.
        for (int turno = 0; turno < maxMensajes && fin > 0; turno++)
        {
            int inicio = filas.FindLastIndex(fin - 1, f => f.Rol == "user");
            var delTurno = filas.GetRange(Math.Max(0, inicio), fin - Math.Max(0, inicio));
            fin = inicio;
            var herramientas = delTurno.Where(f => f.Rol == "tool" && f.ToolName != AsistenteIaToolsService.SinHerramienta).ToList();
            if (herramientas.Any(f => f.ToolName == TramiteAbandonado)) return null;
            bool Falta(MensajeRow f) => (f.Contenido ?? string.Empty).Contains("\"FALTAN_DATOS\"", StringComparison.Ordinal);
            bool Elegir(MensajeRow f) => (f.Contenido ?? string.Empty).Contains("\"faltaElegir\":true", StringComparison.Ordinal);

            var propuesta = herramientas.LastOrDefault(f => (f.ToolName ?? string.Empty).StartsWith("proponer_", StringComparison.Ordinal)
                && !(f.Contenido ?? string.Empty).Contains("\"NO_GENERADA\"", StringComparison.Ordinal));
            if (propuesta is not null)
            {
                if ((propuesta.Contenido ?? string.Empty).Contains($"\"{AsistenteIaToolsService.EsOtraAgenda}\"", StringComparison.Ordinal)) return null;
                // Con tarjeta: todavía se pueden corregir sus datos mientras no se haya guardado ni descartado.
                if (delTurno.FirstOrDefault(f => f.Rol == "assistant" && f.ToolName == propuesta.ToolName) is { } tarjeta)
                    return tarjeta.AccionEstado is "PENDIENTE" or "ERROR"
                        ? new(propuesta.ToolName!, LeerArgumentos(propuesta), false, true, tarjeta.AccionEstado == "ERROR", ajenos > 0)
                        : null;
                // Sin tarjeta ni pregunta es un aviso (ya existe, sin permiso…): solo se retoma si el usuario da otro dato.
                return new(propuesta.ToolName!, LeerArgumentos(propuesta), Elegir(propuesta), false, false, ajenos > 0 || !Falta(propuesta));
            }
            // "¿De qué mascota quieres ver el historial?": solo vale para la respuesta inmediata.
            if (turno == 0 && herramientas.LastOrDefault(Falta) is { } consulta)
                return new(consulta.ToolName!, LeerArgumentos(consulta), Elegir(consulta), false, false, false);
            // Lo que contesta el servidor sin la IA ("no", "¿qué puedes hacer?") o un fallo no es cambiar de tema.
            var respuestas = delTurno.Where(f => f.Rol == "assistant").ToList();
            bool sinIa = herramientas.Count == 0 && respuestas.Count > 0 && respuestas.All(f => string.IsNullOrEmpty(f.Modelo));
            if (!sinIa && (herramientas.Count == 0 || herramientas.Any(f => !ConsultasDeApoyo.Contains(f.ToolName ?? string.Empty)))) ajenos++;
            if (ajenos > maxAjenos) return null;
        }
        return null;
    }

    private const string TramiteAbandonado = "tramite_abandonado";

    private const string Cortesias = @"(?:\W+(?:por favor|porfa|pls|gracias|mejor|ya|todo|todo (?:bien|correcto)|as[ií]|eso|dale|entonces|la (?:cita|cirug[ií]a|tarjeta)|el (?:tr[aá]mite|cambio|producto|servicio)))*\W*$";

    [GeneratedRegex(@"^\W*(?:(?:no|mejor|ya|bueno|ok|entonces|pero|s[ií]|dale|claro|listo)\W+)*(?:ya no(?: l[oa])?(?: quiero| necesito| hagas)?(?: nada)?|olv[ií]da(?:l[oa]|te)|d[eé]ja(?:l[oa]|r)?|desc[aá]rta(?:r|l[oa])?|canc[eé]l(?:a|ar|al[oa]|arl[oa])|an[uú]la(?:r|l[oa])?|no (?:quiero|hagas|guardes) nada)" + Cortesias, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAbandona();

    [GeneratedRegex(@"\b(?:canc[eé]l(?:a|ar|al[oa]|arl[oa]|es)|an[uú]l(?:a|ar|al[oa]|arl[oa])|elim[ií]n(?:a|ar|al[oa]|arl[oa])|b[oó]rr(?:a|ar|al[oa]|arl[oa]))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCancela();

    /// <summary>"No la canceles", "no quiero cancelarla". "No, cancélala" es lo contrario y no coincide.</summary>
    [GeneratedRegex(@"\bno(?:\s+(?:me|se|la|lo|las|los|quiero|quer[ií]a|quise|vayas a|voy a|hace falta|hay que|es necesario))*\s+(?:cancel|anul|elimin|borr)(?:e[sn]?|emos|ar(?:l[oa]s?)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoCancela();

    [GeneratedRegex(@"^\W*(?:no|nop|nel)(?:\W+(?:gracias|por ahora|todav[ií]a|a[uú]n))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSoloNo();

    [GeneratedRegex(@"^\W*(?:(?:perd[oó]n|disculpa|pero|y|no|es que)\W+)*(?:no (?:te |le |lo |la )?(?:entiendo|entend[ií]|comprendo)|c[oó]mo as[ií]|a qu[eé] te refieres|expl[ií]ca(?:me|te)|qu[eé] (?:hago|pongo|escribo|respondo|contesto))(?:\W+(?:nada|bien|la pregunta|eso|esto|ah[ií]|aqu[ií]|mejor|por favor|ahora|qu[eé] (?:hago|pongo|debo (?:hacer|poner|escribir))))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoEntiende();

    [GeneratedRegex(@"^\W*(?:(?:s[ií]|ok(?:ey|ay)?|dale|listo|claro|correcto|perfecto|(?:as[ií] )?est[aá] bien|d[eé]ja(?:l[oa])? as[ií]|de acuerdo|conf[ií]rma(?:r|l[oa]|d[oa])?|gu[aá]rda(?:r|l[oa])?|h[aá]zl[oa]|procede|adelante|acepto)\W*)+" + Cortesias, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAcepta();

    [GeneratedRegex(@"^\W*(?:no\W+)?(?:(?:es|quiero)\s+)?ningun[oa](?:\s+de\s+(?:es[ao]s|est[ao]s|ell[ao]s|las?\s+(?:anteriores|opciones|cirug[ií]as|mascotas)))?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNingunaOpcion();

    private const string FaltaElegir = "Todavía falta elegir: escribe el nombre o su lugar en la lista («la segunda»).";
    private const string FaltaHora = "Dime la hora exacta, por favor.";

    /// <summary>
    /// "Sí, guárdala" con la tarjeta delante o "mejor olvídalo": no hace falta la IA, que además a veces confundía descartar una
    /// cita nueva con cancelar una ya registrada. Guardar siempre es con el botón.
    /// </summary>
    private static (string? Texto, bool Abandona) ResponderSinIa(TramiteEnCurso? t, string pregunta, string? ultimaRespuesta)
    {
        if (t is null or { Interrumpido: true } or { Fallo: true }) return (null, false);
        bool abandona = RegexAbandona().IsMatch(pregunta), cancela = RegexCancela().IsMatch(pregunta);
        bool cancelando = t.Herramienta == "proponer_cancelar_cita";
        bool noCancelar = cancelando && (RegexNoCancela().IsMatch(pregunta) || (abandona && !cancela));
        if (t.ConTarjeta)
        {
            var (guardar, descartar) = t.Herramienta switch
            {
                "proponer_cancelar_cita" => ("Sí, cancelar la cita", "No, mantenerla"),
                "proponer_desactivar_producto" => ("Sí, desactivar", "Cancelar"),
                "proponer_activar_producto" => ("Sí, activar", "Cancelar"),
                _ => ("Confirmar y guardar", "Cancelar")
            };
            // Con la tarjeta de cancelar delante, "déjala así" o "no" es conservar la cita.
            if (noCancelar || (cancelando && RegexSoloNo().IsMatch(pregunta)))
                return ($"La cita se queda como está. Para cerrar la tarjeta, pulsa **{descartar}**.", false);
            if (RegexAcepta().IsMatch(pregunta) || (cancelando && abandona))
                return ($"Falta un paso: revisa los datos y pulsa **{guardar}** en la tarjeta. Por seguridad, desde el chat no puedo confirmarla por ti.", false);
            if (RegexNoEntiende().IsMatch(pregunta))
                return ($"La tarjeta reúne lo que me dijiste. Si todo está bien, pulsa **{guardar}**; hasta entonces no se hace nada. Si algo está mal, escríbeme el cambio. Si ya no la quieres, pulsa **{descartar}**.", false);
            if (RegexSoloNo().IsMatch(pregunta))
                return ($"No se ha guardado nada. Si quieres cambiar algún dato, dime cuál; para descartarla, pulsa **{descartar}** en la tarjeta.", false);
            // Al cambiar una cita, "cancélala" se refiere a la cita y no a la tarjeta.
            return abandona && !(cancela && t.Herramienta == "proponer_modificar_cita")
                ? ($"No se ha guardado nada. Para descartarla, pulsa **{descartar}** en la tarjeta.", false) : (null, false);
        }
        // En la cirugía, "no" también contesta si habrá anestesiólogo o circulante.
        bool seNiega = RegexSoloNo().IsMatch(pregunta) && ultimaRespuesta?.Contains("«ninguno»", StringComparison.Ordinal) != true;
        abandona |= seNiega && (pregunta.Contains("gracias", StringComparison.OrdinalIgnoreCase) || pregunta.Contains("por ahora", StringComparison.OrdinalIgnoreCase));
        noCancelar |= cancelando && seNiega;
        if (!abandona && !noCancelar && t.Herramienta.StartsWith("proponer_", StringComparison.Ordinal) && ultimaRespuesta?.Contains('¿') == true)
        {
            // Se repite la pregunta, sin el aviso que ya llevara delante.
            string[] avisos = [FaltaElegir, FaltaHora, "Solo necesito lo que aparece abajo", "Si ya no quieres seguir"];
            var pendiente = avisos.Any(a => ultimaRespuesta.StartsWith(a, StringComparison.Ordinal)) ? ultimaRespuesta[(ultimaRespuesta.IndexOf("\n\n", StringComparison.Ordinal) + 2)..] : ultimaRespuesta;
            var listas = ListasDe(pendiente);
            // Un "sí" no elige entre varias opciones ni una hora entre las 08:00 y las 16:30.
            if ((RegexAcepta().IsMatch(pregunta) || RegexSenala().IsMatch(pregunta)) && listas.Count > 0
                && listas.All(l => l.Pregunta.Contains('¿') && (l.Opciones.Count > 1 || AsistenteIaKnowledgeCatalog.Normalizar(l.Pregunta).Contains("que hora", StringComparison.Ordinal))))
                return ($"{(listas.Any(l => l.Opciones.Count > 1) ? FaltaElegir : FaltaHora)}\n\n{pendiente}", false);
            if (RegexNoEntiende().IsMatch(pregunta))
            {
                var ejemplo = listas.Count == 0 ? null : listas[0].Opciones[0].Split([':', ',', '('])[0].Trim();
                return ($"Solo necesito lo que aparece abajo. Contéstame con tus palabras, un dato a la vez o todos juntos; de una lista puedes escribir el nombre o su lugar («la segunda»).{(ejemplo is null ? string.Empty : $" Por ejemplo: «{ejemplo}».")}\n\n{pendiente}", false);
            }
            // "Ninguna de esas" repetía la misma lista.
            bool ninguna = RegexNingunaOpcion().IsMatch(pregunta) && !ultimaRespuesta.Contains("«ninguno»", StringComparison.Ordinal);
            if (ninguna && listas is [var lista] && AsistenteIaKnowledgeCatalog.Normalizar(lista.Pregunta).Contains("mascota", StringComparison.Ordinal))
                return ("Entonces escribe el nombre de la mascota, el de su tutor o su NHCL, como está registrado.", false);
            bool sobreCirugias = t.Herramienta == "proponer_programar_cirugia" && listas is [var opciones]
                && AsistenteIaKnowledgeCatalog.Normalizar(opciones.Pregunta).Contains("cirugia", StringComparison.Ordinal);
            if (seNiega || (ninguna && sobreCirugias))
                return (sobreCirugias && (ninguna || listas[0].Opciones.Count == 1)
                    ? "Entonces dime el nombre de la cirugía, o escribe «qué cirugías hay» para ver las del catálogo."
                    : $"Si ya no quieres seguir, escribe «olvídalo» y lo dejo. Para terminar me falta esto:\n\n{pendiente}", false);
        }
        if (!noCancelar && (!abandona || (cancela && (cancelando || t.Herramienta == "proponer_modificar_cita")))) return (null, false);
        return (t.Herramienta switch
        {
            "proponer_agendar_cita" => $"De acuerdo, no agendo la cita.{(cancela ? " Si lo que quieres es cancelar una que ya existe, dime de qué mascota es." : string.Empty)}",
            AsistenteIaToolsService.AgendarPeluqueria => "De acuerdo, no agendo la cita de peluquería.",
            "proponer_programar_cirugia" => "De acuerdo, no programo la cirugía.",
            "proponer_modificar_cita" or "proponer_cancelar_cita" => "De acuerdo, la cita se queda como está.",
            _ => "De acuerdo, lo dejo así."
        } + " No se guardó nada.", true);
    }

    [GeneratedRegex(@"^\W*(?:(?:hola|buenas|buenos d[ií]as|oye|y|dime|a ver|por favor|puedes decirme)\W+)*(?:(?:a|en)\s+)?(?:(?:qu[eé]|cu[aá]les|cu[aá]nt[oa]s|son|lista|l[ií]stame|mu[eé]strame|dame|ver|tod[oa]s|los|las|mis|lista de|la lista de|una lista de)\s+)*(?:m[oó]dulos|pantallas|permisos|accesos)(?:\s+(?:tengo|hay|tiene|en|existen|puedo|ver|usar|abrir|el|este|sistema|del|de|mi|rol|usuario|acceso|disponibles?|permitid[oa]s|para|a|los|las|que|me|aparecen|salen|ahora|veterinaria))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideModulos();

    [GeneratedRegex(@"^\W*(?:(?:hola|buenas|buenos d[ií]as|oye|y|dime|a ver)\W+)*(?:qu[eé] (?:m[aá]s |cosas |otras cosas )?(?:puedes|sabes) hacer(?: por m[ií])?|qu[eé] haces|en qu[eé] (?:me )?(?:puedes ayudar(?:me)?|ayudas|sirves)|para qu[eé] sirves|c[oó]mo (?:funcionas|me (?:puedes ayudar|ayudas))|ayuda)\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideCapacidades();

    [GeneratedRegex(@"\b(?:olvid\w+|no (?:me |se |la )*(?:recuerd\w+|acuerd\w+|sabe|se)|recuper\w+|perdi\w*)\b.*\b(?:contrasena|clave|password)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexOlvidoContrasena();

    /// <summary>
    /// "¿Qué puedes hacer?" y "¿qué módulos tengo?" salen de los permisos del usuario: la IA tardaba más, añadía cosas y
    /// escribía una lista larguísima.
    /// </summary>
    private string? ResponderSobreElAsistente(string pregunta, PermisosNavegacion permisos)
    {
        if (RegexPideModulos().IsMatch(pregunta))
        {
            const int porArea = 4;
            var areas = knowledgeCatalog.ObtenerModulosPermitidos(permisos).GroupBy(m => m.Categoria).ToList();
            static string Nombres(IEnumerable<ModuloSistemaIaItem> modulos, int total) =>
                string.Join(", ", modulos.Take(total <= porArea + 1 ? total : porArea).Select(m => m.Nombre)) + (total > porArea + 1 ? $" y {total - porArea} más" : string.Empty);
            return areas.Count == 0 ? "Tu usuario todavía no tiene módulos asignados: debe asignarlos el administrador."
                : $"Tu usuario tiene acceso a {areas.Sum(a => a.Count())} pantallas, por área:\n\n{string.Join('\n', areas.Select(a => $"- **{a.Key}**: {Nombres(a, a.Count())}."))}\n\nEscribe un área para ver todas sus pantallas o pregúntame para qué sirve alguna.";
        }
        if (RegexOlvidoContrasena().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(pregunta)))
            return "No puedo ver ni cambiar contraseñas. La cambia un administrador en Seguridad → Usuarios, con **Cambiar contraseña**.";
        if (!RegexPideCapacidades().IsMatch(pregunta)) return null;
        // Sin nombres de mascotas en el ejemplo: lo que se escribe aquí la IA lo toma después como dicho en la conversación.
        var ejemplos = new List<string>();
        if (knowledgeCatalog.PermiteRuta(permisos, "admision/citas")) ejemplos.Add("«Quiero agendar una cita»");
        if (toolsService.PuedeVerOrdenes(permisos)) ejemplos.Add("«¿Qué órdenes están activas?»");
        if (toolsService.PuedeVerCatalogo(permisos)) ejemplos.Add("«¿Cuánto stock hay de amoxicilina?»");
        ejemplos.Add("«¿Qué módulos tengo?»");
        return $"Puedo ayudarte con esto:\n\n{string.Join('\n', Capacidades(permisos).Select(c => $"- {c}"))}\n\nPor ejemplo, escribe {string.Join(" o ", ejemplos.Take(2))}.";
    }

    [GeneratedRegex(@"^\W*(?:hola|holi|hey|saludos|buenas|buen(?:os)? d[ií]as?|qu[eé] tal)(?:\W+(?:hola|numi|asistente|buenas|buen(?:os)?|d[ií]as?|tardes?|noches?|qu[eé] tal|todo bien|c[oó]mo (?:est[aá]s?|vas|te va|and[aá]s)))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSaluda();

    [GeneratedRegex(@"^\W*(?<acepta>(?:(?:ok(?:ey|ay)?|listo|perfecto|genial|excelente|vale|bien|muy bien|bueno|dale|entendido|s[ií]|claro)\W+)+)?(?:(?:muchas|much[ií]simas|mil)\W+)?(?:gracias|te agradezco)(?:\W+(?:numi|por (?:la|tu) (?:ayuda|informaci[oó]n)|por todo|muy amable|eso (?:es|era) todo))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAgradece();

    [GeneratedRegex(@"^\W*(?:(?:chao|chau|adi[oó]s|bye|hasta (?:luego|ma[ñn]ana|pronto)|nos vemos)\W*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSeDespide();

    [GeneratedRegex(@"^\W*(?:(?:no,? gracias|ya no(?: l[oa])?(?: quiero| necesito)?|nada(?: m[aá]s)?|d[eé]jal[oa](?: as[ií])?|olv[ií]dal[oa]|eso (?:es|era) todo)\W*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexTermina();

    [GeneratedRegex(@"^\W*(?:(?:ok(?:ey|ay)?|listo|entendido|perfecto|genial|excelente|vale|de acuerdo|est[aá] bien|muy bien)\W*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAsiente();

    /// <summary>Un saludo, un "gracias" o un "ok" no necesitan a la IA. Si se le había preguntado algo, "ok" puede ser que sí.</summary>
    private static string? ResponderCortesia(string pregunta, string? ultimaRespuesta)
    {
        bool preguntaba = ultimaRespuesta?.Contains('?') == true;
        if (RegexSaluda().IsMatch(pregunta)) return "Hola, ¿en qué te ayudo?";
        if (RegexTermina().IsMatch(pregunta)) return "De acuerdo.";
        if (RegexAgradece().Match(pregunta) is { Success: true } m) return preguntaba && m.Groups["acepta"].Success ? null : "De nada.";
        if (RegexSeDespide().IsMatch(pregunta)) return "Hasta luego.";
        return !preguntaba && RegexAsiente().IsMatch(pregunta) ? "De acuerdo." : null;
    }

    /// <summary>Una pregunta frecuente se contesta con su respuesta ya revisada: es gratis y la IA no la cambia.</summary>
    private (string? Texto, EnlaceNavegacionIaDto? Boton) ResponderFrecuente(string pregunta, PermisosNavegacion permisos)
    {
        // "Con un usuario médico: ¿cómo creo un rol?" pregunta lo del final.
        if ((PreguntasFrecuentes.LaMisma(pregunta) ?? PreguntasFrecuentes.LaMisma(TemasIa.UltimaPregunta(pregunta))) is not { } frecuente) return (null, null);
        if (frecuente.Ruta is not null && !knowledgeCatalog.PermiteRuta(permisos, frecuente.Ruta))
            return ($"Tu usuario no tiene acceso a esa pantalla: pídeselo al administrador. Se hace así: {(char.IsUpper(frecuente.Respuesta[0]) && char.IsLower(frecuente.Respuesta[1]) ? $"{char.ToLowerInvariant(frecuente.Respuesta[0])}{frecuente.Respuesta[1..]}" : frecuente.Respuesta)}", null);
        return ($"{frecuente.Respuesta} {frecuente.EnElChat}".Trim(), knowledgeCatalog.ObtenerPorRutaPermitida(frecuente.Ruta, permisos) is { } modulo ? AsistenteIaKnowledgeCatalog.CrearEnlace(modulo) : null);
    }

    private static string InstruccionTramite(TramiteEnCurso t)
    {
        var datos = $"Datos ya enviados a `{t.Herramienta}`: {t.Argumentos}. Se conservan solos: envía únicamente los nuevos y los que cambien.";
        if (t.ConTarjeta)
            return $"{(t.Fallo ? "La última tarjeta NO se pudo guardar." : "Hay una tarjeta preparada y sin confirmar.")} {datos} Si el usuario corrige o cambia un dato, llama a `{t.Herramienta}` con él. " +
                "Si solo dice que sí, que está bien o que la guardes, dile que pulse el botón de la tarjeta: tú no puedes confirmarla desde el chat. " +
                "Para descartarla, que pulse el otro botón: `proponer_cancelar_cita` es solo para citas ya guardadas. Si pide otra cosa, atiéndela.";
        if (t.Interrumpido)
            return $"Antes quedó un trámite sin terminar. {datos} Si el último mensaje lo retoma o da uno de los datos que faltaban, llama a `{t.Herramienta}`. Si habla de otra cosa, atiende eso y no menciones el trámite.";
        return $"ESTÁS EN MEDIO DE UN TRÁMITE y el último mensaje suele contestar a tu pregunta. {datos} " +
            $"1) Si el mensaje trae CUALQUIER dato (un nombre, un tipo de consulta, un día, una hora, un motivo, 'presencial', 'sí', 'el primero'), llama a `{t.Herramienta}`, aunque el dato te parezca raro: ella lo valida. No uses otra herramienta para eso. Si contesta a varias preguntas en una frase, reparte cada dato en su parámetro. " +
            $"2) Solo si PREGUNTA qué opciones hay: `listar_cirugias` (cirugías), `buscar_paciente_o_tutor` (pacientes), {(t.Herramienta == "proponer_programar_cirugia" ? "`proponer_programar_cirugia` otra vez (quién opera, horas, salas)" : t.Herramienta == AsistenteIaToolsService.AgendarPeluqueria ? "`consultar_peluqueria` (servicios y horas)" : "`consultar_disponibilidad_citas` (médicos y horas)")}. " +
            $"3) Si cambió de tema o ya no lo quiere, atiende eso (`{AsistenteIaToolsService.SinHerramienta}` si no necesitas datos del sistema).";
    }

    private static string LeerArgumentos(MensajeRow fila)
    {
        try
        {
            using var doc = JsonDocument.Parse(fila.ToolPayloadJson ?? "{}");
            return doc.RootElement.TryGetProperty("arguments", out var valor) && valor.GetString() is { Length: > 0 } texto ? texto : "{}";
        }
        catch (JsonException)
        {
            return "{}";
        }
    }

    /// <summary>Datos de una llamada. La IA a veces repite uno ("procedimiento" dos veces) y JsonNode falla: vale el último.</summary>
    private static JsonObject? LeerObjeto(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
        var datos = new JsonObject();
        foreach (var dato in doc.RootElement.EnumerateObject()) datos[dato.Name] = JsonNode.Parse(dato.Value.GetRawText());
        return datos;
    }

    private static string? LeerDato(string argumentos, string dato)
    {
        try { return LeerObjeto(argumentos)?[dato]?.ToString(); }
        catch (JsonException) { return null; }
    }

    /// <summary>La búsqueda recibe también lo que escribió el usuario: con las dos palabras que envía la IA no encontraba la pregunta frecuente.</summary>
    private static string ConPregunta(string argumentos, string pregunta)
    {
        try
        {
            if (LeerObjeto(argumentos) is not { } datos) return argumentos;
            datos["pregunta"] = pregunta;
            return datos.ToJsonString(JsonLegible);
        }
        catch (JsonException) { return argumentos; }
    }

    // "No, es para Bruno", "perdón, el martes": corrige lo que ya se había dicho.
    [GeneratedRegex(@"^\W*(?:no\b|perd[oó]n|mejor|me equivoqu|corrig|corrij|era\b|en realidad|quise decir)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCorreccion();

    [GeneratedRegex(@"\b(?:otr[ao]|ahora|nuev[ao]|tambi[eé]n|adem[aá]s)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexOtroTramite();

    /// <summary>
    /// Añade a la llamada los datos que el usuario ya dio en el mismo trámite. La IA a veces enviaba solo el último y se le
    /// volvía a preguntar todo. "Ahora una para Bruno" es otro trámite: no hereda nada del anterior.
    /// </summary>
    private static string CompletarArgumentos(string herramienta, string argumentos, TramiteEnCurso? tramite, string pregunta)
    {
        bool cancelaLaMisma = herramienta == "proponer_cancelar_cita" && tramite is { Herramienta: "proponer_modificar_cita", Interrumpido: false };
        if (tramite is null || (tramite.Herramienta != herramienta && !cancelaLaMisma)) return argumentos;
        try
        {
            if (LeerObjeto(argumentos) is not { } nuevos || LeerObjeto(tramite.Argumentos) is not { } previos) return argumentos;
            static string Texto(JsonNode? valor) => AsistenteIaKnowledgeCatalog.Normalizar(valor?.ToString());
            static bool SonDistintos(string a, string b) => a.Length > 0 && b.Length > 0
                && !a.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Intersect(b.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)).Any();
            string[] identifican = herramienta is "proponer_crear_producto" or "proponer_crear_servicio" ? ["descripcion"] : ["paciente", "numeroCita", "idProducto", "buscar"];
            bool cambiaDe = !tramite.FaltaElegir && identifican.Any(clave => SonDistintos(Texto(nuevos[clave]), Texto(previos[clave])));
            if (cambiaDe && !RegexCorreccion().IsMatch(pregunta)
                && (tramite.ConTarjeta || tramite.Interrumpido || RegexOtroTramite().IsMatch(pregunta) || RegexPideAccion().IsMatch(pregunta))) return argumentos;

            // Datos que dicen lo mismo de dos maneras: el nuevo sustituye al otro.
            var descartar = new HashSet<string>();
            // La IA suele repetir el tipo anterior: solo cuenta como nuevo si es distinto.
            bool cambiaTipo = new[] { "atencion", "especialidad" }.Any(clave => Texto(nuevos[clave]) is { Length: > 0 } tipo && tipo != Texto(previos[clave]));
            if (cambiaTipo) descartar.UnionWith(["atencion", "especialidad", "tipoAnterior"]);
            if (nuevos.ContainsKey("paciente") || nuevos.ContainsKey("buscar")) descartar.UnionWith(["numeroCita", "idProducto"]);
            // La subcategoría era de la categoría anterior.
            if (Texto(nuevos["categoria"]) is { Length: > 0 } categoria && categoria != Texto(previos["categoria"])) descartar.Add("subcategoria");
            // El médico se elige sabiendo lo que atiende; el tipo que se pidió antes puede no ser el suyo.
            if (nuevos.ContainsKey("medico") && !cambiaTipo && (previos.ContainsKey("atencion") || previos.ContainsKey("especialidad"))) nuevos["tipoAnterior"] = true;
            foreach (var (clave, valor) in previos)
                if (!nuevos.ContainsKey(clave) && !descartar.Contains(clave) && (!cancelaLaMisma || clave is "paciente" or "numeroCita" or "fechaCita"))
                    nuevos[clave] = valor?.DeepClone();
            return nuevos.ToJsonString(JsonLegible);
        }
        catch (JsonException)
        {
            return argumentos;
        }
    }

    private static readonly string[] DatosConNombre = ["paciente", "medico", "nuevoMedico", "responsable", "cirujano", "ayudante", "anestesiologo", "circulante", "categoria", "subcategoria"];
    private static readonly string[] DatosConNumero = ["numeroCita", "numeroOrden", "idProducto"];

    private static readonly string[] DatosConHora = ["hora", "nuevaHora", "horaInicio"];
    private static readonly string[] PalabrasDeRelleno = ["cancel", "solicit", "usuario", "cliente", "cita", "consulta", "general", "motivo", "especific", "indicad", "pedid", "peticion", "ningun"];
    private static readonly string[] HorasEnLetras = ["doce", "una", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "once"];

    // Delega la hora: "la primera", "a la misma hora", "lo antes posible".
    [GeneratedRegex(@"\b(?:cualquier\w*|primer\w*|segund\w*|tercer\w*|[uú]ltim\w*|siguiente|tempran\w*|antes posible|cuanto antes|mism\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDelegaHora();

    // Acepta la que se le propuso: "sí, a esa hora".
    [GeneratedRegex(@"\b(?:es[aeo]|s[ií]|ok|dale|bien|perfecto|de acuerdo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexAceptaHora();

    /// <summary>Horas propuestas en un mensaje, sin contar los tramos libres: "08:00 a 16:30" no propone ninguna.</summary>
    private static IEnumerable<int> HorasPropuestas(string? texto) =>
        Regex.Matches(Regex.Replace(texto ?? string.Empty, @"\d{1,2}:\d{2} a \d{1,2}:\d{2}", " "), @"(?<!\d)(\d{1,2}):\d{2}")
            .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));

    private static bool DijoLaHora(string valor, string dichoUsuario, string pregunta, string? ultimaRespuesta)
    {
        var m = Regex.Match(valor, @"^\D*(\d{1,2})");
        if (!m.Success || RegexDelegaHora().IsMatch(pregunta)) return true;
        int h = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), en12 = h % 12 == 0 ? 12 : h % 12;
        if (RegexAceptaHora().IsMatch(pregunta) && HorasPropuestas(ultimaRespuesta).Any(p => p % 12 == h % 12)) return true;
        return Regex.IsMatch(dichoUsuario, $@"(?<!\d)0?(?:{h}|{en12})(?!\d)", RegexOptions.CultureInvariant)
            || Regex.IsMatch(dichoUsuario, $@"\b{HorasEnLetras[h % 12]}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            || (h == 12 && dichoUsuario.Contains("mediod", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Quita nombres y números que nadie dijo: la IA llegó a pedir la cita de una mascota que solo aparecía en un ejemplo de
    /// sus instrucciones. Sin ese dato, la herramienta pregunta.
    /// </summary>
    /// <param name="dicho">Mensajes de la conversación, resultados de este turno y lo que hay abierto en pantalla.</param>
    /// <param name="dichoUsuario">Solo lo que escribió el usuario.</param>
    /// <param name="ultimaRespuesta">Último mensaje de la IA: las opciones que el usuario tenía delante.</param>
    private static string QuitarNoDichos(string herramienta, string argumentos, string dicho, string dichoUsuario, string pregunta,
        string? ultimaRespuesta, TramiteEnCurso? tramite)
    {
        try
        {
            if (LeerObjeto(argumentos) is not { } datos) return argumentos;
            var listas = ListasDe(ultimaRespuesta);
            var palabras = AsistenteIaToolsService.PalabrasNombre(dicho).ToHashSet();
            bool Numero(string n) => Regex.IsMatch(dicho, $@"(?<!\d)0*{Regex.Escape(n.TrimStart('0', '#'))}(?!\d)", RegexOptions.CultureInvariant);
            bool cambio = false;
            foreach (var clave in DatosConNombre)
            {
                if (datos[clave]?.ToString() is not { Length: > 0 } valor) continue;
                if (AsistenteIaToolsService.EsNinguno(valor))
                {
                    // El ayudante es obligatorio: "ninguno" solo si lo dijo.
                    if (clave == "ayudante" && !RegexNiega().IsMatch(pregunta)) cambio |= datos.Remove(clave);
                    continue;
                }
                var propias = AsistenteIaToolsService.PalabrasUtiles(valor);
                bool dijo = propias.Count > 0 && (propias.All(p => p.All(char.IsDigit))
                    // Un número suelto solo es un paciente si se habló de su NHCL: «1» aparece en cualquier conversación.
                    ? propias.All(p => Regex.IsMatch(dicho, $@"nhcl\W{{0,4}}0*{p}(?!\d)|^\W*0*{p}\W*$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant))
                    : propias.Any(p => palabras.Contains(p) || (p.Length >= 4 && palabras.Any(d => AsistenteIaToolsService.Parecido(p, d) > 0))));
                if (!dijo) cambio |= datos.Remove(clave);
            }
            foreach (var clave in DatosConNumero)
                if (datos[clave]?.ToString() is { Length: > 0 } valor && !Numero(valor)) cambio |= datos.Remove(clave);
            // "El lunes en la tarde" no es una hora: la IA ponía las 15:00.
            foreach (var clave in DatosConHora)
                if (datos[clave]?.ToString() is { Length: > 0 } valor && !DijoLaHora(valor, dichoUsuario, pregunta, ultimaRespuesta)
                    && tramite?.Argumentos.Contains($"\"{valor}\"", StringComparison.Ordinal) != true) cambio |= datos.Remove(clave);
            // La franja se conserva para ofrecer solo esos turnos.
            var claveHora = herramienta switch
            {
                "proponer_agendar_cita" or AsistenteIaToolsService.AgendarPeluqueria => "hora",
                "proponer_modificar_cita" => "nuevaHora",
                "proponer_programar_cirugia" => "horaInicio",
                _ => null
            };
            // Con la hora ya elegida, "vomitó en la mañana" es el motivo: solo cambia el turno si lo está corrigiendo.
            bool horaElegida = claveHora is not null && tramite?.Herramienta == herramienta && Regex.IsMatch(tramite.Argumentos, $"\"{claveHora}\"\\s*:\\s*\"[^\"]*\\d");
            if (claveHora is not null && !datos.ContainsKey(claveHora) && RegexFranja().Match(pregunta) is { Success: true } franja && !RegexConHora().IsMatch(pregunta)
                && (!horaElegida || RegexCorreccion().IsMatch(pregunta) || RegexPideAccion().IsMatch(pregunta)))
            {
                datos[claveHora] = franja.Value.Trim();
                cambio = true;
            }
            // Un "sí" no elige entre varias opciones: la IA tomaba la que le parecía.
            // "¿Qué otros hay?" tampoco: pide verlas.
            if (RegexAcepta().IsMatch(pregunta) || RegexSenala().IsMatch(pregunta) || PideOpciones(pregunta))
                foreach (var clave in datos.Select(d => d.Key).ToList())
                    if (datos[clave]?.ToString() is { Length: > 0 } valor && !YaEnviado(tramite, herramienta, clave, valor)
                        && listas.Any(l => l.Opciones.Count > 1 && l.Opciones.Any(o => EsLaOpcion(o, valor)))) cambio |= datos.Remove(clave);
            // Tampoco "resume su historial" después de una lista de mascotas.
            if (herramienta == HistorialPaciente && PosicionElegida(pregunta) is null && datos["paciente"]?.ToString() is { Length: > 0 } elegido)
            {
                var dichas = AsistenteIaToolsService.PalabrasNombre(pregunta);
                var suyas = listas.Where(l => l.Opciones.Count > 1).SelectMany(l => l.Opciones).Where(o => EsLaOpcion(o, elegido)).ToList();
                if (suyas.Count > 0 && !suyas.SelectMany(AsistenteIaToolsService.PalabrasUtiles).Any(p => dichas.Any(d => d == p || (p.Length >= 4 && AsistenteIaToolsService.Parecido(p, d) > 0))))
                    cambio |= datos.Remove("paciente");
            }
            if (herramienta == "proponer_programar_cirugia")
            {
                cambio |= RevisarCirugia(datos, dichoUsuario, pregunta, listas, tramite);
                cambio |= RevisarHoraFin(datos, dichoUsuario, pregunta, ultimaRespuesta, tramite);
            }
            if (herramienta == AsistenteIaToolsService.AgendarPeluqueria)
            {
                cambio |= RevisarServicios(datos, dichoUsuario, pregunta, listas, tramite);
                if (datos.ContainsKey("duracionMinutos") && !RegexDuracion().IsMatch(dichoUsuario)) cambio |= datos.Remove("duracionMinutos");
                if (datos["observaciones"]?.ToString() is { Length: > 0 } nota && !AsistenteIaToolsService.PalabrasUtiles(nota).Any(palabras.Contains)) cambio |= datos.Remove("observaciones");
            }
            // "Cancelación solicitada por el usuario" no es un motivo.
            if (datos["motivo"]?.ToString() is { Length: > 0 } motivo && AsistenteIaToolsService.PalabrasUtiles(motivo) is var delMotivo
                && (RegexSoloNo().IsMatch(motivo) || RegexAcepta().IsMatch(motivo)
                    || (delMotivo.All(p => PalabrasDeRelleno.Any(r => p.StartsWith(r, StringComparison.Ordinal))) && !delMotivo.All(palabras.Contains))))
                cambio |= datos.Remove("motivo");
            return cambio ? datos.ToJsonString(JsonLegible) : argumentos;
        }
        catch (JsonException)
        {
            return argumentos;
        }
    }

    [GeneratedRegex(@"\b(?:no|ning[uú]n[oa]?|nadie|sin|nada|tampoco)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNiega();

    [GeneratedRegex(@"\b(?:en|por|de|a) la (?:ma[ñn]ana|tarde|noche)\b|\btempran(?:o|ito)\b|\ba primera hora\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexFranja();

    [GeneratedRegex(@"\d|\ba las? (?:una|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexConHora();

    [GeneratedRegex(@"\ba las? \w+|\b\d{1,2}:\d{2}\b|\b(?:lunes|martes|mi[eé]rcoles|jueves|viernes|s[aá]bado|domingo|hoy|ma[ñn]ana)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDiaUHora();

    [GeneratedRegex(@"^\W*(?:es[aeo]|est[aeo]|as[ií])(?:\W+(?:mism[oa]|por favor|est[aá] bien))*\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSenala();

    // "La tercera", "la 2", "opción 4", "la última". "El 2" y "a primera hora" son del día y la hora.
    [GeneratedRegex(@"\b(?:(?<uno>primer[oa]?)|(?<dos>segund[oa])|(?<tres>tercer[oa]?)|(?<cuatro>cuart[oa])|(?<cinco>quint[oa])|(?<seis>sext[oa])|(?<siete>s[eé]ptim[oa])|(?<ocho>octav[oa])|(?<ultimo>[uú]ltim[oa]))\b(?!\s+(?:hora|d[ií]a|turno|cita|consulta|vez|semana|de (?:enero|febrero|marzo|abril|mayo|junio|julio|agosto|sep|octubre|noviembre|diciembre)))|(?:^\W*|\b(?:la|opci[oó]n|n[uú]mero)\s+)(?<n>\d{1,2})\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPosicion();

    // Solo palabras de preguntar, para no confundir "¿qué tal farmacia?" con pedir la lista. Se compara sin tildes; "ay" es "hay".
    private const string PalabrasDeOpciones = @"(?:(?:son|las?|los?|el|de|que|me|se|en|tipos?|otr[oa]s?|mas|demas|resto|todas|todos|h?ay|existen?|tienes?|tengo|faltan?|puedo|puede|poner|usar|elegir|escoger|disponibles?|categorias?|subcategorias?|opciones|medic[oa]s|doctor[ae]?s|cirujan[oa]s|ayudantes|salas|horas|horarios|cirugias|ahi|aqui|por favor|porfa|pls|\d{1,2})\W*)+$";

    [GeneratedRegex(@"^\W*(?:y\W+)?(?:q|k|que|cual|cuales|cuant[oa]s)\s+" + PalabrasDeOpciones, RegexOptions.CultureInvariant)]
    private static partial Regex RegexPreguntaOpciones();

    [GeneratedRegex(@"^\W*(?=.*\b(?:otras|mas|demas|resto|todas|faltan)\b)(?:y\W+)?(?:(?:dime|dame|ver|muestrame|muestra|ensename|lista|listame|quiero ver|quiero saber)\W+)?" + PalabrasDeOpciones, RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideVerMas();

    /// <summary>"¿Qué otras hay?", "muéstrame las demás": quiere ver las opciones, no elegir una.</summary>
    private static bool PideOpciones(string pregunta)
    {
        var texto = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        return RegexPreguntaOpciones().IsMatch(texto) || RegexPideVerMas().IsMatch(texto);
    }

    /// <summary>Mientras crea un producto o servicio, pide ver las categorías: porque se las acaban de preguntar o porque las nombra.</summary>
    private static bool PideCategorias(TramiteEnCurso? tramite, string pregunta, string? ultimaRespuesta) =>
        tramite is { Interrumpido: false, Herramienta: "proponer_crear_producto" or "proponer_crear_servicio" } && PideOpciones(pregunta)
        && (ultimaRespuesta?.Contains(AsistenteIaToolsService.PreguntaCategoria, StringComparison.Ordinal) == true
            || AsistenteIaKnowledgeCatalog.Normalizar(pregunta).Contains("categoria", StringComparison.Ordinal));

    [GeneratedRegex(@"^\W*(?:(?:hola|oye|y|dime|buenas|por favor)\W+)*(?:(?:a )?(?:cuanto|cuantos|cuantas|que precio|precio|a como|hay|tenemos|tienes|tienen|existe|busca|buscame|stock)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPreguntaPrecioOStock();

    [GeneratedRegex(@"\b(?:dosis|sirven?|pued[oe]n?|dar(?:le)?|recet\w*|recomiend\w*|trata\w*|para (?:un|una|el|la|que|mi)|si no|mejor|usar)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPreguntaAlgoMas();

    /// <summary>"¿Cuántas órdenes hay activas?": la IA añadía el desglose por estado. "¿Cuántas hay en espera?" sí lo pide.</summary>
    [GeneratedRegex(@"^\W*(?:(?:hola|oye|y|dime|buenas|por favor|porfa)\W+)*cuantas\s+ordenes(?:\s+(?:de atencion|medicas|activas?|abiertas|hay|tenemos|tengo|estan|siguen|son|quedan|en total|en curso|ahora|ahorita|actualmente|en este momento|en la sucursal|en (?!(?:espera|triaje|consulta|pre|recuperacion|hospital|quirofano|cirugia|alta|proceso)\w*)\w+(?:\s+\w+)?))+\W*$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCuantasOrdenes();

    /// <summary>"¿Cuánto cuesta la gasa?", sin nada clínico que contestar además.</summary>
    private static bool SoloPreguntaPorUnProducto(string pregunta)
    {
        var texto = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        return RegexPreguntaPrecioOStock().IsMatch(texto) && !RegexPreguntaAlgoMas().IsMatch(texto);
    }

    [GeneratedRegex(@"\b(?:(?:re)?activ(?:ar(?:l[oa]s?)?|al[oa]s?|ame|el[oa]s?|en?l[oa]s?)|reactiv[ae]|habilit(?:ar(?:l[oa]s?)?|al[oa]s?|a))\b|^\W*(?:(?:si|ok|dale|bueno|entonces|por favor|porfa)\W+)*activa\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexActiva();

    // "Actívalo", "sí, reactívalo por favor": no nombra otro producto.
    [GeneratedRegex(@"^\W*(?:(?:si|ok|dale|bueno|entonces|por favor|porfa|pls|puedes|quiero|lo|la|de nuevo|otra vez|ese|esa|el|producto|servicio|ya|gracias|(?:re)?activ(?:a|ar(?:l[oa])?|al[oa]|ame|el[oa])|habilit(?:a|ar(?:l[oa])?|al[oa]))\W*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexActivaEse();

    [GeneratedRegex(@"\bc[oó]digo (?:interno )?(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCodigoMencionado();

    /// <summary>Si pide volver a activar un producto y, cuando se refiere al único desactivado del mensaje anterior, su código.</summary>
    private static (bool Pide, int? Codigo) PideActivar(string pregunta, string? ultimaRespuesta)
    {
        var texto = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        bool pide = RegexActiva().IsMatch(texto) && !Regex.IsMatch(texto, @"\bno\b");
        bool acepta = ultimaRespuesta?.Contains(AsistenteIaToolsService.OfertaActivar, StringComparison.Ordinal) == true && RegexAcepta().IsMatch(pregunta);
        if (!(pide && RegexActivaEse().IsMatch(texto)) && !acepta) return (pide, null);
        if (ultimaRespuesta?.Contains("desactivado", StringComparison.Ordinal) != true) return (pide, null);
        var codigos = RegexCodigoMencionado().Matches(ultimaRespuesta).Select(m => m.Groups[1].Value).Distinct().ToList();
        return codigos.Count == 1 && int.TryParse(codigos[0], out var codigo) ? (true, codigo) : (pide, null);
    }

    /// <summary>Opción de una lista que el usuario señala por su lugar, desde 1. Cero es la última; null, que no señala ninguna.</summary>
    private static int? PosicionElegida(string pregunta)
    {
        if (RegexPosicion().Match(pregunta) is not { Success: true } m) return null;
        if (m.Groups["n"] is { Success: true } numero) return int.Parse(numero.Value, System.Globalization.CultureInfo.InvariantCulture);
        string[] lugares = ["ultimo", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho"];
        return Array.FindIndex(lugares, l => m.Groups[l].Success);
    }

    /// <summary>Listas de un mensaje de la IA, cada una con la pregunta que la precede.</summary>
    private static List<(string Pregunta, List<string> Opciones)> ListasDe(string? mensaje)
    {
        var listas = new List<(string Pregunta, List<string> Opciones)>();
        string anterior = string.Empty;
        bool enLista = false;
        foreach (var linea in (mensaje ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (linea.StartsWith("- ", StringComparison.Ordinal))
            {
                if (!enLista) listas.Add((anterior, []));
                listas[^1].Opciones.Add(linea[2..].Replace("**", string.Empty).Trim());
                enLista = true;
            }
            else (anterior, enLista) = (linea, false);
        }
        return listas;
    }

    /// <summary>Las opciones llevan más datos que el valor: "LUNA, canino, tutor…", "Cardiologo: libre 08:00 a 16:30".</summary>
    private static bool EsLaOpcion(string opcion, string valor)
    {
        var (o, v) = (AsistenteIaKnowledgeCatalog.Normalizar(opcion), AsistenteIaKnowledgeCatalog.Normalizar(valor));
        return v.Length > 0 && o.StartsWith(v, StringComparison.Ordinal) && (o.Length == v.Length || !char.IsLetterOrDigit(o[v.Length]));
    }

    /// <summary>Valor que ya tenía el mismo trámite para ese dato, o vacío.</summary>
    private static string ValorPrevio(TramiteEnCurso? tramite, string herramienta, string clave)
    {
        if (tramite is null || tramite.Herramienta != herramienta) return string.Empty;
        try
        {
            return LeerObjeto(tramite.Argumentos)?[clave]?.ToString() ?? string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private static bool YaEnviado(TramiteEnCurso? tramite, string herramienta, string clave, string valor) =>
        ValorPrevio(tramite, herramienta, clave) is { Length: > 0 } previo
        && AsistenteIaKnowledgeCatalog.Normalizar(previo) == AsistenteIaKnowledgeCatalog.Normalizar(valor);

    [GeneratedRegex(@"\b(?:\d+|una?|dos|tres|cuatro|cinco|seis|media)\s*(?:h|hrs?|horas?|min|minutos?)\b|\bhora y media\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDuracion();

    /// <summary>
    /// Cuándo termina la cirugía lo dice el usuario: con "el martes en la tarde" la IA ponía las 18:00. Si después solo cambia la
    /// hora de inicio, se conserva la duración que ya había.
    /// </summary>
    private static bool RevisarHoraFin(JsonObject datos, string dichoUsuario, string pregunta, string? ultimaRespuesta, TramiteEnCurso? tramite)
    {
        const string herramienta = "proponer_programar_cirugia";
        string inicio = datos["horaInicio"]?.ToString() ?? string.Empty, fin = datos["horaFin"]?.ToString() ?? string.Empty;
        // "Que dure dos horas": la suma la hace la IA. "De 11 a 12": lo dijo ahora.
        if (RegexDuracion().IsMatch(pregunta) || (fin.Length > 0 && DijoLaHora(fin, pregunta, pregunta, ultimaRespuesta))) return false;

        string inicioPrevio = ValorPrevio(tramite, herramienta, "horaInicio"), finPrevio = ValorPrevio(tramite, herramienta, "horaFin");
        if (inicio.Length > 0 && !YaEnviado(tramite, herramienta, "horaInicio", inicio)
            && AsistenteIaToolsService.LeerHora(inicio, out _) is { } nuevo && AsistenteIaToolsService.LeerHora(inicioPrevio, out _) is { } desde
            && AsistenteIaToolsService.LeerHora(finPrevio, out _) is { } hasta && hasta > desde && nuevo + (hasta - desde) < TimeSpan.FromDays(1))
        {
            datos["horaFin"] = AsistenteIaToolsService.HoraTexto(nuevo + (hasta - desde));
            return true;
        }
        return fin.Length > 0 && !YaEnviado(tramite, herramienta, "horaFin", fin)
            && !DijoLaHora(fin, dichoUsuario, pregunta, ultimaRespuesta) && datos.Remove("horaFin");
    }

    private static readonly HashSet<string> PalabrasSueltas = ["de", "del", "la", "el", "los", "las", "un", "una", "con", "para", "por", "y", "o", "a", "en", "al",
        "cirugia", "cirugias", "operacion", "operar", "procedimiento", "quiero", "necesito", "programa", "programar", "cita", "esta", "este", "esa", "ese"];

    /// <summary>
    /// La cirugía solo puede salir de lo que escribió el usuario: con "castración" a secas, la IA elegía una de las seis del
    /// catálogo. Si propone una por su cuenta ("sacarle el bazo" → esplenectomía), se pregunta en lugar de darla por elegida.
    /// </summary>
    private static bool RevisarCirugia(JsonObject datos, string dichoUsuario, string pregunta, List<(string Pregunta, List<string> Opciones)> listas, TramiteEnCurso? tramite)
    {
        const string clave = "procedimiento", sugerida = "procedimientoSugerido";
        bool cambio = datos.Remove(sugerida); // La pone este método; de la IA no se acepta.
        var valor = datos[clave]?.ToString() ?? string.Empty;
        var lista = listas.FirstOrDefault(l => AsistenteIaKnowledgeCatalog.Normalizar(l.Pregunta).Contains("cirug", StringComparison.Ordinal)).Opciones;
        // "¿Es esta la cirugía?" · "Sí": la IA volvía a enviar "sacarle el bazo" y se preguntaba otra vez lo mismo.
        if (lista is { Count: 1 } && (RegexAcepta().IsMatch(pregunta) || RegexSenala().IsMatch(pregunta)))
        {
            datos[clave] = lista[0];
            return true;
        }
        bool enLista = lista?.Any(o => EsLaOpcion(o, valor)) == true;
        if (lista is not null && PosicionElegida(pregunta) is { } n)
        {
            // Una sola lista delante: se cuenta aquí, porque la IA a veces se equivoca de línea.
            if (listas.Count == 1 && n <= lista.Count)
            {
                datos[clave] = lista[n == 0 ? ^1 : n - 1];
                return true;
            }
            if (enLista) return cambio;
        }
        if (valor.Length == 0 || YaEnviado(tramite, "proponer_programar_cirugia", clave, valor)) return cambio;

        // "Ahora una para Bruno" es otra cirugía: no vale lo que se dijo para la anterior, salvo que diga que es la misma.
        var fuente = RegexOtroTramite().IsMatch(pregunta) && !pregunta.Contains("mism", StringComparison.OrdinalIgnoreCase) ? pregunta : dichoUsuario;
        var usuario = AsistenteIaToolsService.PalabrasNombre(fuente).Where(p => !PalabrasSueltas.Contains(p)).ToHashSet();
        bool Dijo(string palabra) => usuario.Contains(palabra) || usuario.Any(u => u.Length >= 4 && palabra.Length >= 3
            && (u.StartsWith(palabra, StringComparison.Ordinal) || palabra.StartsWith(u, StringComparison.Ordinal)
                || (palabra.Length >= 5 && u.Length >= 5 && u[..5] == palabra[..5]) || (palabra.Length >= 4 && AsistenteIaToolsService.Parecido(u, palabra) > 0)));
        var palabras = AsistenteIaToolsService.PalabrasNombre(valor).Where(p => !PalabrasSueltas.Contains(p)).ToList();
        var dichas = palabras.Where(Dijo).ToList();
        if (palabras.Count > 0 && dichas.Count == palabras.Count) return cambio;
        datos.Remove(clave);
        if (dichas.Count > 0) datos[clave] = string.Join(' ', dichas);
        else if (palabras.Count > 0) datos[sugerida] = valor;
        return true;
    }

    [GeneratedRegex(@"\b(?:qu[ií]ta\w*|saca(?:le|l[oa])?|sin|elim[ií]na\w*|ya no)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexQuitaServicio();

    /// <summary>
    /// Los servicios de peluquería salen de lo que escribió el usuario: con "baño" a secas la IA elegía un tamaño. "El mediano" contesta
    /// solo a lo que se preguntó y no borra lo demás que ya se había pedido.
    /// </summary>
    private static bool RevisarServicios(JsonObject datos, string dichoUsuario, string pregunta, List<(string Pregunta, List<string> Opciones)> listas, TramiteEnCurso? tramite)
    {
        const string herramienta = AsistenteIaToolsService.AgendarPeluqueria, clave = "servicios", pendiente = "servicioPendiente";
        static List<string> Palabras(string texto) => AsistenteIaToolsService.PalabrasServicio(AsistenteIaToolsService.SinParentesis(texto));
        static bool Incluye(string texto, string otro) => AsistenteIaToolsService.ContieneTodas(Palabras(texto), Palabras(otro));
        bool cambio = datos.Remove(pendiente); // La pone la herramienta; de la IA no se acepta.
        var valor = datos[clave]?.ToString() ?? string.Empty;
        string previo = ValorPrevio(tramite, herramienta, clave), dudoso = ValorPrevio(tramite, herramienta, pendiente);
        // "Ahora un baño para Bruno" no hereda los servicios de Luna.
        var (pacienteNuevo, pacientePrevio) = (datos["paciente"]?.ToString() ?? string.Empty, ValorPrevio(tramite, herramienta, "paciente"));
        bool otroPaciente = pacienteNuevo.Length > 0 && pacientePrevio.Length > 0 && tramite is { FaltaElegir: false }
            && !AsistenteIaToolsService.PalabrasNombre(pacienteNuevo).Intersect(AsistenteIaToolsService.PalabrasNombre(pacientePrevio)).Any() && !RegexCorreccion().IsMatch(pregunta);
        if (otroPaciente || AsistenteIaToolsService.EsNinguno(previo)) (previo, dudoso) = (string.Empty, string.Empty);
        var resultado = AsistenteIaToolsService.PartirServicios(previo);
        var ahora = Palabras(pregunta);
        bool Dice(List<string> donde, string palabra) => donde.Exists(d => AsistenteIaToolsService.MismaPalabra(d, palabra));
        bool Guardar(List<string> servicios)
        {
            datos[clave] = servicios.Count > 0 ? string.Join(", ", servicios) : "ninguno";
            return true;
        }

        if (resultado.Count > 0 && RegexQuitaServicio().IsMatch(pregunta) && resultado.RemoveAll(s => Palabras(s).Exists(p => Dice(ahora, p))) > 0) return Guardar(resultado);

        var lista = listas.FirstOrDefault(l => AsistenteIaKnowledgeCatalog.Normalizar(l.Pregunta).Contains("servicio", StringComparison.Ordinal)).Opciones;
        if (lista is not null && !otroPaciente)
        {
            static string Nombre(string opcion) => opcion.Split(": ")[0].Trim();
            string? elegida = null;
            if (PosicionElegida(pregunta) is { } n)
            {
                if (listas.Count(l => l.Opciones.Count > 1) == 1 && n <= lista.Count) elegida = Nombre(lista[n == 0 ? ^1 : n - 1]);
            }
            else if (lista.Count == 1 && (RegexAcepta().IsMatch(pregunta) || RegexSenala().IsMatch(pregunta))) elegida = Nombre(lista[0]);
            else if (dudoso.Length > 0)
            {
                var puntos = lista.ConvertAll(o => (Opcion: Nombre(o), Puntos: ahora.Count(p => Dice(Palabras(Nombre(o)), p))));
                int mejor = puntos.Max(p => p.Puntos);
                if (mejor > 0 && puntos.FindAll(p => p.Puntos == mejor) is [var unica]) elegida = unica.Opcion;
            }
            if (elegida is not null)
            {
                int donde = dudoso.Length == 0 ? -1 : resultado.FindIndex(s => s == dudoso);
                if (donde >= 0) resultado[donde] = elegida;
                else resultado.Add(elegida);
                // "El mediano y también corte de uñas".
                resultado.AddRange(AsistenteIaToolsService.PartirServicios(valor).Where(s => Palabras(s) is { Count: > 0 } suyas
                    && suyas.TrueForAll(p => Dice(ahora, p)) && !resultado.Exists(r => Incluye(r, s))).ToList());
                return Guardar(resultado);
            }
        }

        if (valor.Length == 0) return cambio;
        if (AsistenteIaToolsService.EsNinguno(valor)) return RegexNiega().IsMatch(pregunta) ? cambio : datos.Remove(clave);

        var dichas = Palabras(dichoUsuario);
        var nuevos = new List<string>();
        foreach (var parte in AsistenteIaToolsService.PartirServicios(valor).SelectMany(p => Palabras(p).TrueForAll(x => Dice(dichas, x)) ? [p] : p.Split(" y ", StringSplitOptions.TrimEntries)))
        {
            var suyas = Palabras(parte);
            var propias = suyas.FindAll(p => Dice(dichas, p));
            if (propias.Count == 0 || (resultado.Count > 0 && !propias.Exists(p => Dice(ahora, p)))) continue;
            nuevos.Add(propias.Count == suyas.Count ? parte
                : string.Join(' ', AsistenteIaToolsService.SinParentesis(parte).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => Palabras(w).Exists(propias.Contains))).ToLowerInvariant());
        }
        bool corrige = RegexCorreccion().IsMatch(pregunta), sustituye = false;
        var previos = resultado.ToList();
        foreach (var nuevo in nuevos)
        {
            int igual = resultado.FindIndex(s => Incluye(nuevo, s));
            // "Mejor el baño grande": cambia el baño, no las uñas.
            if (igual < 0 && corrige) igual = resultado.FindIndex(s => previos.Contains(s) && Palabras(s)[0] == Palabras(nuevo)[0]);
            if (igual >= 0) (resultado[igual], sustituye) = (nuevo, true);
            else if (corrige || !resultado.Exists(s => Incluye(s, nuevo))) resultado.Add(nuevo);
        }
        if (corrige && !sustituye && nuevos.Count > 0) resultado = nuevos;
        return resultado.Count > 0 ? Guardar(resultado) : datos.Remove(clave);
    }

    /// <summary>"No, Sandra Ipiales" después de una búsqueda: hay que volver a buscar, no contestar de memoria.</summary>
    private static bool CorrigeUnaBusqueda(List<MensajeRow> filas, string pregunta)
    {
        const int maxPalabras = 6;
        var anterior = filas.LastOrDefault(f => f.Rol == "tool");
        return anterior?.ToolName == "buscar_paciente_o_tutor"
            && ((anterior.Contenido ?? string.Empty).Contains("sinCoincidencias", StringComparison.Ordinal) || RegexCorreccion().IsMatch(pregunta))
            && filas.Count(f => f.Rol == "user" && f.IdMensaje > anterior.IdMensaje) <= 1
            && pregunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= maxPalabras;
    }

    /// <summary>Paciente que había en pantalla cuando se consultó el último expediente: si ahora hay otro, se pregunta por el nuevo.</summary>
    private long? nhclAlConsultar;

    private const int MaxTokensExpediente = 1400;

    [GeneratedRegex(@"\b(?:pesa|peso|edad|a[ñn]os|al[eé]rgi\w*|vacun\w*|desparasit\w*|recet\w*|mandaron|toma|tomando|ex[aá]men(?:es)?|diagn[oó]stic\w*|antecedentes?|esterilizad[oa]|castrad[oa]|raza|temperatura|hospitalizad[oa]|operad[oa]|operaron|historial|tutor|tutora|due[ñn][oa]|[uú]ltima\s+(?:consulta|atenci[oó]n|vez|orden)|dosis|(?:dar|poner|recetar|mandar|aplicar|administrar)le|le\s+(?:(?:puedo|puede|podr[ií]a|debo|conviene)\s+)?(?:doy|dar|pongo|poner|receto|mando|mandar|aplico|aplicar|administro|administrar))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDatoDelPaciente();

    // "Vacunas para un cachorro", "cuánto cuesta la vacuna" "qué mandé en la orden 53526" y "la mascota de Juan" no son por el paciente abierto.
    [GeneratedRegex(@"\b(?:un|una|unos|unas|los|las|en|para|de)\s+(?:perr|gat|cachorr|conej|canin|felin|aves?\b|loro|hur[oó]n|h[aá]mster)|\b(?:precios?|costos?|cuesta\w*|vale|valen|cobr\w+|stock|inventario|cat[aá]logo|bodega|pacientes|mascotas)\b|\borden\D{0,10}\d|\b(?:mascota|paciente|perr(?:it)?[oa]|gat(?:it)?[oa])\s+de\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCasoGeneral();

    [GeneratedRegex(@"\bdosis\b|\bdosific\w*|\b(?:dar|poner|recetar|aplicar|administrar)le\b|\ble\s+(?:(?:puedo|puede|podr[ií]a|debo|conviene)\s+)?(?:doy|dar|pongo|poner|receto|aplico|aplicar|administro|administrar)\b|\b(?:puedo|se\s+puede)\s+(?:dar|usar|administrar|combinar)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexFarmaco();

    // "¿Y cuánto sería por el peso?" sigue hablando del fármaco: ese peso no es un dato que se pregunte.
    [GeneratedRegex(@"^\W*(?:(?:y|o|entonces|ok|ya|bueno)\W+)*(?:cu[aá]nt[oa]s?\s+(?:ser[ií]an?|(?:(?:se\s+)?l[aeo]s?\s+)*(?:toca|tocar[ií]a|corresponde|doy|dar[ií]a|pongo|aplico|administro)|(?:veces|d[ií]as|tomas)(?=\W*$|\s+(?:al|a\s+la|se|l[aeo]s?|por|m[aá]s|seguid\w*)\b)|ml|mg|cc|gotas?|tabletas?|pastillas?|miligramos|mililitros|(?:es|son)(?=\W*$|\s+(?:para|por|en|cada)\b))|cada\s+cu[aá]nto|(?:por|durante)\s+cu[aá]nt[oa]s?\s+(?:tiempo|d[ií]as)|(?:a\s+)?qu[eé]\s+(?:dosis|cantidad)|(?:cu[aá]l\s+(?:es|ser[ií]a)\s+)?(?:(?:la|su)\s+)?dosis(?=\W*$|\s+(?:para|por|seg[uú]n|exacta|correcta)\b))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexCuantoSeria();

    /// <summary>"¿Y cuánto sería?" o "pesa 4 kg", después de preguntar por un fármaco.</summary>
    private static bool SigueDelFarmaco(string pregunta)
    {
        const int maxPalabras = 6;
        return RegexCuantoSeria().IsMatch(pregunta)
            || (DosisMedicamentosService.LeerPesos(pregunta).Count == 1 && pregunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= maxPalabras && !TemasIa.NombraFarmaco(pregunta));
    }

    // "¿Qué le doy para el dolor?", "¿hay otra opción?" "¿Por qué no?" y "¿a qué hora?" siguen siendo del mismo.
    [GeneratedRegex(@"\b(?:qu[eé]\s+(?:(?:se\s+)?(?:le|me)\s+)?(?:otr[oa]s?|m[aá]s|medic\w+|f[aá]rmaco|analg[eé]sico|antibi[oó]tico|doy|dar|puedo|pongo|poner|podr[ií]a|recomiend\w*|sugier\w*|aconsej\w*|us[oa]r?|receto|mando|aplico|conviene|sirve|hago|hay)|cu[aá]l(?:es)?|otr[oa]s?|alternativ\w*|algo|alg[uú]n[oa]?|opci[oó]n\w*|en\s+(?:su\s+lugar|vez\s+de))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideOtro();

    // "¿Y si le doy Traumeel?" o "¿y Zyrtec?": una marca que no está en la tabla también es otro fármaco.
    [GeneratedRegex(@"\b(?:doy|dar(?:le)?|pongo|poner(?:le)?|us[oa]r?|receto|recetar(?:le)?|aplico|aplicar(?:le)?|administro|administrar(?:le)?|mando|mandar(?:le)?|mejor|cambi[oa]r?\s+(?:a|por))\s+(?:(?:el|la|un|una)\s+)?(?<que>\p{L}{4,})|\bdel?\s+(?:(?:el|la|un|una)\s+)?(?<que>\p{L}{4,})|^\W*(?:(?:y|o)\s+)?(?:(?:el|la)\s+)?(?<que>\p{L}{4,})\W*$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexTrasDar();

    private static readonly HashSet<string> SiguenDelMismo =
    [
        "mitad", "doble", "triple", "menos", "solo", "solamente", "media", "medio", "cuarto", "cuarta", "poco", "poca", "mucho", "mucha", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "diez", "cada", "esta", "este", "esto", "esos",
        "misma", "mismo", "dosis", "tableta", "tabletas", "pastilla", "pastillas", "jarabe", "gotas", "inyeccion", "inyectado", "inyectada", "inyectable", "suspension", "ampolla", "comprimido", "comprimidos", "capsula", "capsulas", "oral", "comida",
        "alimento", "antes", "despues", "luego", "ahora", "manana", "frasco", "noche", "tarde", "igual", "entonces", "tambien", "tampoco", "nomas", "diario", "diaria", "diariamente", "cuando", "cuanto", "cuantos", "cuanta", "cuantas", "como", "porque",
        "hasta", "desde", "durante", "para", "pero", "medicamento", "medicina", "tratamiento", "farmaco", "siempre", "todo", "todos", "toda", "todas", "unos", "unas", "seguro", "segura", "dieta", "junto", "junta", "aunque", "seguido", "sigue",
        "paciente", "animal", "mascota", "cachorro", "cachorra", "perro", "perra", "gato", "gata", "perrito", "perrita", "gatito", "gatita"
    ];

    /// <param name="paciente">"¿Y Luna?" pregunta por ella, no por un fármaco.</param>
    private static bool NombraOtroFarmaco(string pregunta, string? paciente) =>
        RegexTrasDar().Matches(AsistenteIaKnowledgeCatalog.Normalizar(pregunta)).Select(m => m.Groups["que"].Value).Except(SiguenDelMismo).Except(AsistenteIaToolsService.PalabrasNombre(paciente)).Any();

    /// <summary>"¿Le puedo dar ketoprofeno?" y, justo después, "¿y tramadol?" o "¿y cuánto sería?".</summary>
    private static bool PreguntaPorUnFarmaco(string pregunta, string? anterior)
    {
        const int maxPalabras = 4;
        return RegexFarmaco().IsMatch(pregunta)
            || (RegexFarmaco().IsMatch(anterior ?? string.Empty) && !RegexPreguntaPorDatos().IsMatch(pregunta) && !RegexCierreOCortesia().IsMatch(pregunta)
                && (SigueDelFarmaco(pregunta)
                    || (!RegexDatoDelPaciente().IsMatch(pregunta) && pregunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= maxPalabras)));
    }

    // "¿Tiene alergias?" es de un paciente aunque no se sepa cuál; "vacunas obligatorias", de ninguno.
    [GeneratedRegex(@"\b(?:tiene|ten[ií]a|pesa|pesaba|toma|tomaba|su|sus|es\s+al[eé]rgic[oa]|est[aá]\s+(?:castrad|esterilizad|vacunad|desparasitad|hospitalizad)[oa]|le\s+(?:recetaron|mandaron|dieron|pusieron|aplicaron|toca))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexDeAlguien();

    [GeneratedRegex(@"\b(?:ordenes|citas|cirugias|turnos|horarios?|medicos|pacientes|activas|agenda|precios?|cuest\w*|vale|stock|existencias?|costos?|tarifas?|iva|inventarios?|catalogo|productos?|servicios?|agotad\w*|cobr\w*|pedidos?|petshop|peluquer\w*|banos?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexDeTodos();

    // "¿Cómo creo un rol?" con el expediente de LUNA delante costó como un resumen.
    [GeneratedRegex(@"\b(?:rol(?:es)?|permisos?|usuarios?|contrasenas?|claves?|pantallas?|modulos?|menus?|factur(?:a|as|o|ar|acion)|sri|cajas?|arqueo|compras?|proveedor\w*|bodegas?|suscripci\w*|soporte|tickets?|reportes?|sucursal(?:es)?|ventas?|vend\w*|tutorial\w*|contab\w*|configur\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexDelSistema();

    // "¿Qué es el moquillo?", "¿para qué sirve el maropitant?", "vacunas para un cachorro": con el expediente contestaba sobre el paciente.
    [GeneratedRegex(@"^\W*(?:y\s+)?(?:que (?:es|son|significa)|para que (?:es|son|sirven?|se usan?))\s+(?:(?:el|la|los|las|un|una)\s+)?(?!(?:es[aeo]s?|est[aeo]s?|aquell\w+|lo|la|el|mi)\b)\w+|\b(?:un|una|unos|unas|los|las|en|para|de)\s+(?:perr|gat|cachorr|conej|canin|felin|aves?\b|loro|huron|hamster)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexEnGeneral();

    /// <summary>
    /// "¿Cuántas órdenes hay activas?" después de ver un expediente no es por ese paciente. Se seguía enviando con cada pregunta: hasta
    /// 8.000 tokens y siempre con el modelo caro.
    /// </summary>
    private static bool EsDeOtraCosa(string? pregunta)
    {
        if (string.IsNullOrWhiteSpace(pregunta) || PreguntaPorElPaciente(pregunta) || RegexDeAlguien().IsMatch(pregunta)) return false;
        var texto = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        var temas = TemasIa.Detectar(pregunta) & ~TemaIa.Sistema;
        // El borrador de alta de una orden trae sus propios datos.
        if (RegexEnGeneral().IsMatch(texto) || (temas.HasFlag(TemaIa.Alta) && TemasIa.NombraOrden(pregunta))) return true;
        bool delPaciente = (temas & (TemaIa.Pacientes | TemaIa.Clinica | TemaIa.Alta)) != TemaIa.Ninguno;
        if (!delPaciente && RegexDelSistema().IsMatch(texto)) return true;
        if (temas == TemaIa.Ninguno || delPaciente
            || (TemasIa.NombraFarmaco(pregunta) && !SoloPreguntaPorUnProducto(pregunta))) return false;
        return RegexDeTodos().IsMatch(texto) || (temas.HasFlag(TemaIa.Catalogo) && SoloPreguntaPorUnProducto(pregunta));
    }

    private static bool PreguntaPorElPaciente(string pregunta)
    {
        const int maxPalabras = 8;
        return RegexDatoDelPaciente().IsMatch(pregunta) && !RegexCasoGeneral().IsMatch(pregunta)
            && pregunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= maxPalabras;
    }

    /// <summary>De qué trata el mensaje. También cuenta de qué se venía hablando: "¿y mañana?" sigue siendo de las citas.</summary>
    /// <returns>Los temas y si es una pregunta clínica.</returns>
    private static (TemaIa Temas, bool Clinica) TemasDe(string pregunta, List<MensajeRow> filas, TramiteEnCurso? tramite, bool pideAccion, bool nombraFarmaco)
    {
        const int maxAnteriores = 4;
        var temas = TemasIa.Detectar(pregunta);
        bool soloProducto = SoloPreguntaPorUnProducto(pregunta);
        if ((nombraFarmaco || TemasIa.NombraFarmaco(pregunta)) && !pideAccion && !soloProducto && !RegexPreguntaPorDatos().IsMatch(pregunta)) temas |= TemaIa.Clinica;
        // "Cita para Luna, que vomitó" y "¿cuánto cuesta la vacuna de la rabia?" no preguntan nada clínico. "¿Cuánto suero le pongo?", sí.
        if ((pideAccion && (temas & ConAcciones) != TemaIa.Ninguno) || (soloProducto && temas.HasFlag(TemaIa.Catalogo))) temas &= ~TemaIa.Clinica;
        // "¿Y cuántos días?": lo que se dijo antes es lo que dice de qué trata.
        if (temas == TemaIa.Ninguno)
            temas = filas.Where(f => f.Rol == "user").SkipLast(1).TakeLast(maxAnteriores).Reverse().Select(f => TemasIa.Detectar(f.Contenido ?? string.Empty)).FirstOrDefault(t => t != TemaIa.Ninguno);
        bool clinica = temas.HasFlag(TemaIa.Clinica);

        int fin = filas.FindLastIndex(f => f.Rol == "user"), inicio = fin > 0 ? Math.Max(0, filas.FindLastIndex(fin - 1, f => f.Rol == "user")) : 0;
        foreach (var f in filas.Take(Math.Max(0, fin)).Skip(inicio).Where(f => f.Rol == "tool")) temas |= TemasIa.DeHerramienta(f.ToolName);
        if (tramite is not null) temas |= TemasIa.DeHerramienta(tramite.Herramienta);
        return (temas, clinica);
    }

    [GeneratedRegex(@"^\W*(?:y|e)\s+\S+(?:\s+\S+){0,5}\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexSigue();

    /// <summary>"¿Y mañana?", "¿y en Cumbayá?" después de una consulta: es la misma pregunta con otro dato, no se contesta de memoria.</summary>
    private static bool SigueUnaConsulta(List<MensajeRow> filas, string pregunta) =>
        RegexSigue().IsMatch(pregunta)
        && filas.LastOrDefault(f => f.Rol == "tool") is { ToolName: not (null or TramiteAbandonado or AsistenteIaToolsService.SinHerramienta) } anterior
        && !anterior.ToolName.StartsWith("proponer_", StringComparison.Ordinal)
        && filas.Count(f => f.Rol == "user" && f.IdMensaje > anterior.IdMensaje) <= 1;

    /// <summary>Pide que se haga algo: nunca se contesta de memoria ("crea el producto X" se respondió sin mirar si existía).</summary>
    [GeneratedRegex(@"\b(?:cr[eé]a(?:r|me|l[oae]s?)?|agr[eé]ga(?:r|me|l[oae]s?)?|a[ñn]ad(?:e|ir)|reg[ií]stra(?:r|me|l[oa])?|c[aá]mbia(?:r|me|l[oae]s?)?|modif[ií]ca(?:r|l[oae])?|ed[ií]ta(?:r|l[oa])?|corr[ií]ge|corregir|actual[ií]za(?:r|l[oa])?|el[ií]mina(?:r|l[oa]s?)?|b[oó]rra(?:r|l[oa]s?)?|qu[ií]ta(?:r|l[oa]s?)?|desact[ií]va(?:r|l[oa]s?)?|ag[eé]nda(?:r|me|l[oae]s?)?|reag[eé]nda(?:r|me|l[oa]s?)?|reprogr[aá]ma(?:r|l[oa])?|progr[aá]ma(?:r|me|l[oae]s?)?|canc[eé]la(?:r|me|l[oa]s?)|an[uú]la(?:r|l[oa]s?)?|mu[eé]ve(?:l[oa])?|mover(?:l[oa])?|p[aá]sa(?:r)?l[oa]|(?:quiero|necesito|dame|hazme|s[aá]ca(?:r|me)?) (?:hacer |sacar )?(?:un turno|una (?:cita|consulta|cirug[ií]a|operaci[oó]n))|(?:hay que|quiero|queremos|necesit[oa]|vamos a|toca|debemos|tenemos que) (?:oper|castr|esteriliz|sacarl|quitarl|extirp|interven|amput)\w*|(?:oper|castr|esteriliz)ar(?:l[oa]s?)? a)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexPideAccion();

    // Pregunta, pide otra cosa o se despide: puede que no sea la respuesta a lo que se preguntó en el trámite.
    [GeneratedRegex(@"[?¿]|^\W*(?:y\s+|pero\s+)*(?:que|cual(?:es)?|cuant[oa]s?|quien(?:es)?|donde|como|cuando)\b|\b(?:qu[eé]|cu[aá]l(?:es)?|cu[aá]nt[oa]s?|qui[eé]n(?:es)?|d[oó]nde|c[oó]mo|cu[aá]ndo) (?:hay|son|es|est[aá]n?|tiene[ns]?|cuesta|puede[ns]?|horas?|d[ií]as?|m[eé]dicos?)\b|\b(?:hay|lista\w*|mu[eé]str\w*|dime|busca\w*|ayuda\w*|expl[ií]ca\w*|no (?:s[eé]|entiendo)|cancel\w*|elim[ií]n\w*|b[oó]rr\w*|cr[eé]a\w*|olv[ií]d\w*|d[eé]ja\w*|gracias|hola|opciones|ver|cuesta|precios?|stock|inventario|productos?|servicios?|[oó]rden(?:es)?|historial(?:es)?|expedientes?|facturas?|m[oó]dulos?|pantallas?|reportes?|citas)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexNoEsUnDato();

    /// <summary>Respuesta corta a una pregunta del trámite ("presencial", "para luna", "de 10 a 12"): va directa a su herramienta.</summary>
    private static bool RespondeConUnDato(string pregunta)
    {
        const int maxPalabras = 8;
        return pregunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= maxPalabras && !RegexNoEsUnDato().IsMatch(pregunta);
    }

    [GeneratedRegex(@"\b(the|what|how|is|are|my|for|please|you|an|appointment|schedule|show|list|need|want|to|of|and|tomorrow|today|hello|hi|surgery|patient|dog|cat|with|book)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexIngles();

    private static bool EscribeEnIngles(string texto) => RegexIngles().Count(texto) >= 2;

    private const string AvisoIngles = "I can only reply in Spanish.";

    [GeneratedRegex(@"[\p{IsHiragana}\p{IsKatakana}\p{IsCJKUnifiedIdeographs}\p{IsHangulSyllables}\p{IsCyrillic}\p{IsArabic}\p{IsGreek}\p{IsHebrew}\p{IsThai}]")]
    private static partial Regex RegexOtroAlfabeto();

    [GeneratedRegex(@"\b(?:ich|bin|und|nicht|bitte|danke|hallo|guten|eine[nr]?|brauche|möchte|f[üu]r|eu|uma|você|não|obrigad[oa]|olá|meu|minha|gostaria|cachorro|je|suis|bonjour|merci|vous|pour|avec|voudrais|rendez|ciao|grazie|sono|vorrei|buongiorno|appuntamento|konnichiwa|arigat[oō]|watashi)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexOtroIdioma();

    /// <summary>Ni español ni inglés: solo se contesta el aviso de idioma, sin consultar nada.</summary>
    private static bool EscribeEnOtroIdioma(string texto) => RegexOtroAlfabeto().IsMatch(texto) || RegexOtroIdioma().Count(texto) >= 2;

    private static AccionPendienteIaDto? LeerTarjeta(MensajeRow fila)
    {
        if (fila.Rol != "assistant" || string.IsNullOrWhiteSpace(fila.ToolName) || string.IsNullOrWhiteSpace(fila.ToolPayloadJson)) return null;
        try
        {
            var accion = JsonSerializer.Deserialize<AccionPendienteIaDto>(fila.ToolPayloadJson, JsonOptions);
            if (accion is null) return null;
            accion.IdMensaje = fila.IdMensaje;
            accion.Estado = string.IsNullOrWhiteSpace(fila.AccionEstado) ? "PENDIENTE" : fila.AccionEstado;
            return accion;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>La IA no ve las tarjetas: sin esto no sabía qué datos tenían ni si el usuario las confirmó.</summary>
    private static string DescribirTarjeta(AccionPendienteIaDto a) => $"Tarjeta «{a.Titulo}», " + a.Estado switch
    {
        "CONFIRMADA" => "CONFIRMADA por el usuario: ya está guardada.",
        "CANCELADA" => "DESCARTADA por el usuario: no se guardó nada.",
        "REEMPLAZADA" => "reemplazada por una más reciente: no se guardó.",
        "ERROR" => "NO se pudo guardar.",
        _ => "PENDIENTE: el usuario todavía no ha pulsado el botón."
    } + $" Datos: {string.Join("; ", a.Campos.Select(c => $"{c.Etiqueta}: {c.Valor}"))}";

    /// <summary>Los botones de un mensaje sin tarjeta y el origen de sus dosis también se guardan, para que sigan ahí al recargar la página.</summary>
    private static string? GuardarEnlaces(List<EnlaceNavegacionIaDto> enlaces, string? dosis = null, string? fuentes = null) =>
        enlaces.Count > 0 || dosis is not null ? JsonSerializer.Serialize(new { enlaces, dosis, fuentes }, JsonOptions) : null;

    private static JsonObject? LeerPayload(MensajeRow fila)
    {
        if (fila.Rol != "assistant" || !string.IsNullOrEmpty(fila.ToolName) || string.IsNullOrWhiteSpace(fila.ToolPayloadJson)) return null;
        try { return JsonNode.Parse(fila.ToolPayloadJson) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private static List<EnlaceNavegacionIaDto> LeerEnlaces(MensajeRow fila)
    {
        try { return LeerPayload(fila)?["enlaces"].Deserialize<List<EnlaceNavegacionIaDto>>(JsonOptions) ?? []; }
        catch (JsonException) { return []; }
    }

    private async Task<(int IdEmpresa, int? IdSucursal, int IdUsuario)?> ResolverContextoAsync()
    {
        if (!session.IsAuthenticated || session.IdUser <= 0)
            return null;

        int idEmpresa = await empresaActual.ObtenerAsync();
        if (idEmpresa <= 0)
            return null;

        if (session.EmpresaId.HasValue && session.EmpresaId.Value > 0 && session.EmpresaId.Value != idEmpresa)
            return null;

        int? idSucursal = session.Localidad > 0 ? session.Localidad : null;
        return (idEmpresa, idSucursal, session.IdUser);
    }

    /// <summary>
    /// Guarda la pregunta en la conversación activa (o en una nueva) y devuelve los últimos mensajes, incluida ella, en orden.
    /// De las herramientas solo se lee el inicio: basta para saber cómo terminaron y un expediente completo pesa mucho.
    /// </summary>
    private async Task<(long IdConversacion, List<MensajeRow> Filas)> RegistrarPreguntaAsync(
        int idEmpresa, int? idSucursal, int idUsuario, long? idConversacionSolicitada, string pregunta, string rutaOrigen)
    {
        if (idConversacionSolicitada is > 0)
        {
            var filas = (await sql.QueryAsync<MensajeRow>("""
                UPDATE dbo.vt_ia_conversaciones
                SET FechaUltimaAct = SYSUTCDATETIME(), IdSucursal = @IdSucursal
                WHERE IdConversacion = @IdConversacion AND IdEmpresa = @IdEmpresa AND IdUsuario = @IdUsuario AND Activa = 1;
                IF @@ROWCOUNT > 0
                BEGIN
                    INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Contenido)
                    VALUES (@IdConversacion, @IdEmpresa, 'user', @Contenido);

                    SELECT TOP (60) IdMensaje, IdConversacion, Rol, ToolName, ToolPayloadJson, AccionEstado, Modelo, FechaCreacion,
                        CASE WHEN Rol = 'tool' THEN LEFT(Contenido, 600) ELSE Contenido END AS Contenido
                    FROM dbo.vt_ia_mensajes
                    WHERE IdConversacion = @IdConversacion AND IdEmpresa = @IdEmpresa AND Rol <> 'consumo'
                    ORDER BY IdMensaje DESC;
                END;
                """, new { IdConversacion = idConversacionSolicitada.Value, IdEmpresa = idEmpresa, IdSucursal = idSucursal, IdUsuario = idUsuario, Contenido = pregunta }))
                .Reverse().ToList();
            if (filas.Count > 0) return (idConversacionSolicitada.Value, filas);
        }

        // Una sola conversación activa por usuario y empresa.
        var idNueva = await sql.ExecuteScalarAsync<long>("""
            DECLARE @Id BIGINT;
            UPDATE dbo.vt_ia_conversaciones
            SET Activa = 0
            WHERE IdEmpresa = @IdEmpresa AND IdUsuario = @IdUsuario AND Activa = 1;

            INSERT INTO dbo.vt_ia_conversaciones (IdEmpresa, IdSucursal, IdUsuario, Titulo, RutaOrigen, Activa)
            VALUES (@IdEmpresa, @IdSucursal, @IdUsuario, @Titulo, @RutaOrigen, 1);
            SET @Id = SCOPE_IDENTITY();

            INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Contenido)
            VALUES (@Id, @IdEmpresa, 'user', @Contenido);
            SELECT @Id;
            """, new
        {
            IdEmpresa = idEmpresa,
            IdSucursal = idSucursal,
            IdUsuario = idUsuario,
            Titulo = Truncar(pregunta, 150),
            RutaOrigen = Truncar(rutaOrigen, 200),
            Contenido = pregunta
        });
        return (idNueva, [new MensajeRow { IdConversacion = idNueva, Rol = "user", Contenido = pregunta }]);
    }

    /// <summary>Registro de lo que consultó la IA. Si falla, se pierde ese detalle pero no la respuesta al usuario.</summary>
    private async Task GuardarHerramientasAsync(Task anterior, List<object> filas)
    {
        await anterior;
        try
        {
            foreach (var fila in filas)
                await sql.ExecuteAsync("""
                    INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Contenido, ToolName, ToolPayloadJson)
                    VALUES (@IdConversacion, @IdEmpresa, 'tool', @Contenido, @ToolName, @ToolPayloadJson);
                    """, fila);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar el registro de herramientas del Asistente IA.");
        }
    }

    private async Task<long> GuardarMensajeAsistenteAsync(
        long idConversacion,
        int idEmpresa,
        string contenido,
        string? modelo,
        Dictionary<string, (int Entrada, int Salida)> consumo,
        string? accionEstado,
        string? toolName = null,
        string? toolPayloadJson = null,
        long[]? tarjetasReemplazadas = null)
    {
        if (tarjetasReemplazadas is { Length: > 0 })
            await sql.ExecuteAsync("""
                UPDATE dbo.vt_ia_mensajes
                SET AccionEstado = 'REEMPLAZADA'
                WHERE IdConversacion = @IdConversacion AND IdEmpresa = @IdEmpresa AND AccionEstado = 'PENDIENTE' AND IdMensaje IN @Ids;
                """, new { IdConversacion = idConversacion, IdEmpresa = idEmpresa, Ids = tarjetasReemplazadas });

        foreach (var (otro, tokens) in consumo.Where(c => c.Key != modelo))
            await GuardarConsumoAsync(idConversacion, idEmpresa, otro, tokens);
        (int Entrada, int Salida)? suyos = modelo is not null && consumo.TryGetValue(modelo, out var gastado) ? gastado : null;

        return await sql.ExecuteScalarAsync<long>("""
            INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Contenido, ToolName, ToolPayloadJson, AccionEstado, Modelo, PromptTokens, CompletionTokens)
            VALUES (@IdConversacion, @IdEmpresa, 'assistant', @Contenido, @ToolName, @ToolPayloadJson, @AccionEstado, @Modelo, @PromptTokens, @CompletionTokens);
            UPDATE dbo.vt_ia_conversaciones
            SET FechaUltimaAct = SYSUTCDATETIME()
            WHERE IdConversacion = @IdConversacion AND IdEmpresa = @IdEmpresa;
            SELECT CAST(SCOPE_IDENTITY() AS BIGINT);
            """, new
        {
            IdConversacion = idConversacion,
            IdEmpresa = idEmpresa,
            Contenido = contenido,
            ToolName = Truncar(toolName, 100),
            ToolPayloadJson = toolPayloadJson,
            AccionEstado = accionEstado,
            Modelo = Truncar(modelo, 60),
            PromptTokens = suyos?.Entrada,
            CompletionTokens = suyos?.Salida
        });
    }

    /// <summary>
    /// Lo que gastó otro modelo en la misma pregunta, en una fila aparte: la del mensaje solo admite uno y el costo salía mal.
    /// La pantalla Consumo de IA la suma; el chat no la lee.
    /// </summary>
    private async Task GuardarConsumoAsync(long idConversacion, int idEmpresa, string modelo, (int Entrada, int Salida) tokens)
    {
        try
        {
            await sql.ExecuteAsync("""
                INSERT INTO dbo.vt_ia_mensajes (IdConversacion, IdEmpresa, Rol, Modelo, PromptTokens, CompletionTokens)
                VALUES (@IdConversacion, @IdEmpresa, 'consumo', @Modelo, @Entrada, @Salida);
                """, new { IdConversacion = idConversacion, IdEmpresa = idEmpresa, Modelo = Truncar(modelo, 60), tokens.Entrada, tokens.Salida });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar el consumo de {Modelo} del Asistente IA.", modelo);
        }
    }

    private async Task<int> CalcularCuotaRestanteAsync(int idEmpresa, int limiteDiario)
    {
        if (limiteDiario <= 0) return int.MaxValue;

        var inicioDiaLocal = DateTime.UtcNow.AddHours(-5).Date;
        var inicioDiaUtc = inicioDiaLocal.AddHours(5);

        int usados = await sql.ExecuteScalarAsync<int>("""
            SELECT COUNT(1)
            FROM dbo.vt_ia_mensajes
            WHERE IdEmpresa = @IdEmpresa
              AND Rol = 'user'
              AND FechaCreacion >= @InicioDiaUtc;
            """, new { IdEmpresa = idEmpresa, InicioDiaUtc = inicioDiaUtc });

        return Math.Max(0, limiteDiario - usados);
    }

    /// <summary>
    /// El historial solo guarda los textos del chat, no los datos de las herramientas. Sin esto, tras analizar un
    /// expediente la IA respondía "no hay registro" a las preguntas siguientes sin volver a consultarlo.
    /// Se consulta otra vez (o se usa la lectura de hace un momento) y se coloca justo antes de la última pregunta.
    /// Es el del paciente que nombra la pregunta; si no nombra a otro, el del que se venía hablando o el que está en pantalla. Lo decide el
    /// código: a "¿y a Luna?" la IA contestó dos veces con el de Bruno, y así tampoco se espera a que lo pida.
    /// </summary>
    /// <returns>El expediente adjunto y los pacientes nombrados que no son el de la consulta anterior.</returns>
    private async Task<(ExpedienteAdjunto? Expediente, List<string> Otros)> AdjuntarExpedienteAsync(
        List<OpenAiChatMessage> mensajes, List<MensajeRow> filas, string pregunta, long desdeIdMensaje, int? idAbierto, long? nhclAbierto,
        bool acabaDeAbrirlo, PermisosNavegacion permisos, CancellationToken cancellationToken)
    {
        if (mensajes.Count == 0 || mensajes[^1].Role != "user") return (null, []);
        bool porElPaciente = PreguntaPorElPaciente(pregunta);
        var anterior = acabaDeAbrirlo ? null : filas.LastOrDefault(f => f.Rol == "tool" && f.ToolName == HistorialPaciente && f.IdMensaje >= desdeIdMensaje);
        if (anterior is null && !porElPaciente) return (null, []);
        bool sinElegir = (anterior?.Contenido ?? string.Empty).Contains("\"FALTAN_DATOS\"", StringComparison.Ordinal);
        var argumentos = anterior is not null ? LeerArgumentos(anterior)
            : nhclAbierto is > 0 ? JsonSerializer.Serialize(new { paciente = $"{nhclAbierto}" }, JsonOptions) : null;
        var idActual = anterior is null ? idAbierto
            : AsistenteIaExpedienteService.NhclDesdeRuta(PacientesEnlazados(filas.SkipWhile(f => f != anterior).Where(f => f.Rol == "assistant").Take(1)).FirstOrDefault()?.Ruta);

        var otros = await toolsService.OtrosPacientesNombradosAsync(pregunta, porElPaciente, sinElegir ? null : argumentos, idActual);
        if (otros.Count > 0)
        {
            // "¿Y bruno tiene cita mañana?" no es por el expediente: se nombra a otro, pero lo busca la IA donde corresponda.
            bool suExpediente = porElPaciente || (filas.LastOrDefault(f => f.Rol == "tool")?.ToolName == HistorialPaciente && AsistenteIaToolsService.SoloNombra(pregunta, otros[0]));
            if (otros.Count > 1 || !suExpediente) return (null, otros);
            (anterior, argumentos) = (null, JsonSerializer.Serialize(new { paciente = otros[0] }, JsonOptions));
        }
        else if (sinElegir || argumentos is null) return (null, []);

        var expediente = await toolsService.ExpedienteEnCursoAsync(argumentos, permisos, cancellationToken);
        if (expediente.Enlaces.Count == 0 || expediente.TextoDirecto is not null) return (null, otros); // Sin permiso, varios con ese nombre o error.

        mensajes.InsertRange(mensajes.Count - 1,
        [
            new OpenAiChatMessage
            {
                Role = "assistant",
                ToolCalls = [new OpenAiToolCall { Id = LlamadaExpediente, Function = new OpenAiFunctionCall { Name = HistorialPaciente, Arguments = argumentos } }]
            },
            new OpenAiChatMessage { Role = "tool", ToolCallId = LlamadaExpediente, Content = expediente.JsonParaModelo }
        ]);
        return (new ExpedienteAdjunto(expediente, argumentos, Nuevo: anterior is null), otros);
    }

    /// <summary>Enlaces a expedientes en las respuestas: de qué pacientes se ha hablado.</summary>
    private static IEnumerable<EnlaceNavegacionIaDto> PacientesEnlazados(IEnumerable<MensajeRow> filas) =>
        filas.SelectMany(LeerEnlaces).Where(e => AsistenteIaExpedienteService.NhclDesdeRuta(e.Ruta) is > 0);

    private const string LlamadaExpediente = "call_expediente_en_curso", LlamadaDosis = "call_dosis_en_curso";

    /// <param name="Nuevo">No venía de una pregunta anterior.</param>
    private sealed record ExpedienteAdjunto(ResultadoEjecucionToolIa Datos, string Argumentos, bool Nuevo);

    // Los números de la ruta son internos y no coinciden con los de pantalla: la IA no debe verlos.
    [GeneratedRegex(@"/\d+(?=/|$)")]
    private static partial Regex RegexNumeroRuta();

    private List<EnlaceNavegacionIaDto> ExtraerEnlacesPermitidosDesdeTexto(string texto, PermisosNavegacion permisos)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];

        var enlaces = new List<EnlaceNavegacionIaDto>();
        foreach (Match match in RegexRutasInternas().Matches(texto))
        {
            var rutaCandidata = match.Groups[1].Value.TrimEnd('.', ',', ';', ':', ')', ']', '"', '\'');
            var mod = knowledgeCatalog.ObtenerPorRutaPermitida(rutaCandidata, permisos);
            if (mod is not null && enlaces.All(e => !string.Equals(e.Ruta, mod.Ruta, StringComparison.OrdinalIgnoreCase)))
            {
                enlaces.Add(AsistenteIaKnowledgeCatalog.CrearEnlace(mod));
            }
            else if (rutaCandidata.StartsWith("/consulta/historial/", StringComparison.OrdinalIgnoreCase) &&
                     knowledgeCatalog.PermiteRuta(permisos, "consulta/historial") &&
                     enlaces.All(e => !string.Equals(e.Ruta, rutaCandidata, StringComparison.OrdinalIgnoreCase)))
            {
                enlaces.Add(new EnlaceNavegacionIaDto
                {
                    Titulo = "Abrir expediente clínico",
                    NombreModulo = "Expediente clínico",
                    Ruta = rutaCandidata,
                    Icono = "bi-journal-medical"
                });
            }
        }
        return enlaces;
    }

    // " (/admision/ordenes)", con o sin comillas invertidas.
    [GeneratedRegex(@"[ \t]*\([`*\s]*(?:ruta:?\s*)?(/[a-z0-9][a-z0-9\-/]*)[`*\s]*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexRutaEntreParentesis();

    [GeneratedRegex(@"(?<union>[ \t]*(?:\b(?:en|a|desde|ruta)\b:?|[:\-–—→])?[ \t]*)[`*]*(?<![A-Za-z0-9:/])(?<ruta>/[a-z0-9][a-z0-9\-/]*)[`*]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexRutaSuelta();

    /// <summary>El botón de abajo ya lleva a la pantalla: en el texto queda su nombre, no la ruta técnica.</summary>
    private string OcultarRutas(string texto, PermisosNavegacion permisos)
    {
        if (!texto.Contains('/')) return texto;
        texto = RegexRutaEntreParentesis().Replace(texto, m =>
            knowledgeCatalog.ObtenerPorRutaPermitida(m.Groups[1].Value, permisos) is null ? m.Value : string.Empty);
        return RegexRutaSuelta().Replace(texto, m =>
        {
            if (knowledgeCatalog.ObtenerPorRutaPermitida(m.Groups["ruta"].Value, permisos) is not { } modulo) return m.Value;
            var linea = texto[(m.Index == 0 ? 0 : texto.LastIndexOf('\n', m.Index - 1) + 1)..m.Index];
            return linea.Contains(modulo.Nombre, StringComparison.OrdinalIgnoreCase) ? string.Empty : $"{m.Groups["union"].Value}**{modulo.Nombre}**";
        });
    }

    private async Task AsegurarEsquemaAsync()
    {
        if (_esquemaVerificado) return;
        await EsquemaLock.WaitAsync();
        try
        {
            if (_esquemaVerificado) return;
            await sql.ExecuteAsync("""
                IF OBJECT_ID('dbo.vt_ia_conversaciones', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_ia_conversaciones (
                        IdConversacion     BIGINT IDENTITY(1,1) PRIMARY KEY,
                        IdEmpresa          INT NOT NULL,
                        IdSucursal         INT NULL,
                        IdUsuario          INT NOT NULL,
                        Titulo             NVARCHAR(160) NULL,
                        RutaOrigen         NVARCHAR(200) NULL,
                        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        FechaUltimaAct     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        Activa             BIT NOT NULL DEFAULT 1
                    );
                    CREATE INDEX IX_vt_ia_conv_empresa_usuario
                        ON dbo.vt_ia_conversaciones (IdEmpresa, IdUsuario, Activa, FechaUltimaAct DESC);
                END;

                IF OBJECT_ID('dbo.vt_ia_mensajes', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.vt_ia_mensajes (
                        IdMensaje          BIGINT IDENTITY(1,1) PRIMARY KEY,
                        IdConversacion     BIGINT NOT NULL FOREIGN KEY REFERENCES dbo.vt_ia_conversaciones(IdConversacion),
                        IdEmpresa          INT NOT NULL,
                        Rol                VARCHAR(20) NOT NULL,
                        Contenido          NVARCHAR(MAX) NULL,
                        ToolName           NVARCHAR(100) NULL,
                        ToolPayloadJson    NVARCHAR(MAX) NULL,
                        AccionEstado       VARCHAR(20) NULL,
                        Modelo             NVARCHAR(60) NULL,
                        PromptTokens       INT NULL,
                        CompletionTokens   INT NULL,
                        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
                    );
                    CREATE INDEX IX_vt_ia_msg_conv
                        ON dbo.vt_ia_mensajes (IdConversacion, IdMensaje);
                    CREATE INDEX IX_vt_ia_msg_empresa_fecha
                        ON dbo.vt_ia_mensajes (IdEmpresa, FechaCreacion DESC);
                END;
                """);
            _esquemaVerificado = true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo verificar automáticamente el esquema de tablas del Asistente IA.");
        }
        finally
        {
            EsquemaLock.Release();
        }
    }

    /// <summary>
    /// Quita enlaces markdown y URLs absolutas que el modelo pueda inventar: los botones
    /// de navegación se generan en el servidor solo para rutas permitidas.
    /// </summary>
    internal static string LimpiarEnlacesTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var limpio = texto.Replace("\r\n", "\n");
        limpio = RegexLineaSoloEnlace().Replace(limpio, string.Empty);
        limpio = RegexEnlaceMarkdown().Replace(limpio, "$1");
        limpio = RegexUrlAbsoluta().Replace(limpio, string.Empty);
        return RegexSaltosMultiples().Replace(limpio, "\n\n").Trim();
    }

    private static RespuestaAsistenteIaDto ErrorRespuesta(long idConversacion, string mensaje, int cuotaRestante) => new()
    {
        Exito = false,
        IdConversacion = idConversacion,
        MensajeError = mensaje,
        Respuesta = mensaje,
        CuotaRestanteHoy = cuotaRestante
    };

    private static string LimpiarRutaRelativa(string? rutaActual)
    {
        if (string.IsNullOrWhiteSpace(rutaActual)) return "dashboard";
        return PermisosNavegacion.Normalizar(rutaActual);
    }

    private static string? Truncar(string? texto, int max)
    {
        if (string.IsNullOrEmpty(texto)) return texto;
        return texto.Length <= max ? texto : texto[..max];
    }

    private sealed class ConversacionRow
    {
        public long IdConversacion { get; set; }
        public string Titulo { get; set; } = string.Empty;
    }

    private sealed class MensajeRow
    {
        public long IdMensaje { get; set; }
        public long IdConversacion { get; set; }
        public string Rol { get; set; } = string.Empty;
        public string? Contenido { get; set; }
        public string? ToolName { get; set; }
        public string? ToolPayloadJson { get; set; }
        public string? AccionEstado { get; set; }
        public string? Modelo { get; set; }
        public DateTime FechaCreacion { get; set; }
    }

    private sealed class AccionMensajeRow
    {
        public long IdMensaje { get; set; }
        public long IdConversacion { get; set; }
        public string? ToolName { get; set; }
        public string? ToolPayloadJson { get; set; }
        public string? AccionEstado { get; set; }
    }
}
