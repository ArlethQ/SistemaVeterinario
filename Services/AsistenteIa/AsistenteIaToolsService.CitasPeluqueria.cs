using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Agendar una cita de peluquería, con las mismas reglas de su pantalla y siempre con tarjeta de confirmación.</summary>
public sealed partial class AsistenteIaToolsService
{
    internal const string AgendarPeluqueria = "proponer_agendar_peluqueria";
    private const int MaxServiciosEnLista = 8, MinutosPorDefecto = 60;

    private static OpenAiToolDefinition ToolAgendarPeluqueria => new()
    {
        Name = AgendarPeluqueria,
        Description = "Agenda una cita de PELUQUERÍA (baño, corte de pelo, uñas, spa) en la sucursal activa: prepara una tarjeta de confirmación y NO guarda nada hasta que el usuario la confirme. Llámala DIRECTAMENTE en cuanto la pidan, aunque falte casi todo: responde qué preguntar, con opciones reales. No sirve para cambiar ni cancelar una que ya existe.",
        ParametersSchema = OpenAiClientService.ParseSchema("""
            {
              "type": "object",
              "properties": {
                "paciente": { "type": "string", "description": "Nombre de la mascota, SOLO si se dijo en la conversación; si no, omítelo. Si hay varias con ese nombre, añade el tutor o el NHCL que indicó el usuario." },
                "servicios": { "type": "string", "description": "Lo que se le hará, con las palabras del usuario y separado por comas ('baño, corte de uñas'). 'ninguno' solo si dijo que no quiere indicar un servicio." },
                "fecha": { "type": "string", "description": "YYYY-MM-DD, solo si el usuario dijo el día." },
                "hora": { "type": "string", "description": "HH:mm, solo si el usuario dijo la hora. Si dijo mañana, tarde, am o pm, añádelo ('3 de la tarde')." },
                "responsable": { "type": "string", "description": "Quién la atenderá, solo si el usuario lo dijo: no elijas uno." },
                "duracionMinutos": { "type": "integer", "description": "Solo si el usuario dijo cuánto dura." },
                "observaciones": { "type": "string", "description": "Tipo de corte, nudos, cuidados especiales… solo si el usuario lo dijo." }
              }
            }
            """)
    };

    private sealed class PropuestaPeluqueriaPayload
    {
        public int Nhcl { get; set; }
        public string Mascota { get; set; } = string.Empty;
        public int IdLocalidad { get; set; }
        public int IdResponsable { get; set; }
        public string NombreResponsable { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string Hora { get; set; } = string.Empty;
        public int Duracion { get; set; }
        public List<int> Servicios { get; set; } = [];
        public string? Observaciones { get; set; }
    }

    // =========================== Servicios ===========================

    [GeneratedRegex(@"\([^)]*\)?")]
    private static partial Regex RegexParentesis();

    [GeneratedRegex(@"uña(?!s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegexUna();

    private static readonly HashSet<string> SinValorEnServicio = ["de", "del", "la", "el", "los", "las", "un", "una", "con", "para", "por", "y", "e", "o", "a", "en", "al", "su", "le",
        "servicio", "servicios", "peluqueria", "grooming", "cita", "turno", "quiero", "hacerle", "hacer", "solo", "mas"];

    /// <summary>Palabras que distinguen un servicio. "Bañarlo" es "baño" y "perrito" es "perro".</summary>
    internal static List<string> PalabrasServicio(string? texto) => PalabrasNombre(RegexUna().Replace(texto ?? string.Empty, "uñas"))
        .Where(p => !SinValorEnServicio.Contains(p))
        .Select(p => p.StartsWith("bana", StringComparison.Ordinal) || p.StartsWith("banit", StringComparison.Ordinal) ? "bano"
            : p.StartsWith("cortar", StringComparison.Ordinal) || p.StartsWith("cortec", StringComparison.Ordinal) ? "corte"
            : p.StartsWith("perr", StringComparison.Ordinal) ? "perro" : p.StartsWith("gat", StringComparison.Ordinal) ? "gato" : p)
        .Distinct().ToList();

    internal static bool MismaPalabra(string a, string b)
    {
        if (a == b) return true;
        const int minima = 4, raiz = 5;
        if (Math.Min(a.Length, b.Length) < minima) return false;
        return a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal)
            || (Math.Min(a.Length, b.Length) > raiz && a[..raiz] == b[..raiz]);
    }

    internal static bool ContieneTodas(List<string> donde, List<string> palabras) => palabras.TrueForAll(p => donde.Exists(d => MismaPalabra(d, p)));

    [GeneratedRegex(@"[,;+\n](?![^(]*\))")]
    private static partial Regex RegexSeparaServicios();

    /// <summary>No separa por lo que va entre paréntesis: "PAQUETE COMPLETO (BAÑO + CORTE)" es uno solo.</summary>
    internal static List<string> PartirServicios(string? texto) => RegexSeparaServicios().Split(texto ?? string.Empty).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    internal static string SinParentesis(string? texto) => RegexParentesis().Replace(texto ?? string.Empty, " ").Trim();

    /// <summary>Servicios que pueden ser ese texto. Se compara primero con el nombre, después con su grupo ("spa") y al final con lo más parecido.</summary>
    private static (List<PeluqueriaServicioDto> Servicios, bool Seguro) BuscarServicio(string texto, List<PeluqueriaServicioDto> todos, string especie)
    {
        if (todos.FindAll(s => MismoTexto(s.Nombre, texto)) is { Count: > 0 } exactos) return (exactos, true);
        var palabras = PalabrasServicio(texto);
        if (palabras.Count == 0) return ([], false);
        static List<string> Base(PeluqueriaServicioDto s) => PalabrasServicio(SinParentesis(s.Nombre));
        var raiz = RaizEspecie(especie);
        string ajena = raiz.StartsWith("felin", StringComparison.Ordinal) ? "perro" : raiz.StartsWith("canin", StringComparison.Ordinal) ? "gato" : string.Empty;
        // A un gato no se le ofrece "BAÑO PERRO GRANDE", salvo que no haya otra cosa.
        List<PeluqueriaServicioDto> DeSuEspecie(List<PeluqueriaServicioDto> lista) =>
            palabras.Contains(ajena) || lista.FindAll(s => !Base(s).Contains(ajena)) is not { Count: > 0 } suyos ? lista : suyos;

        var igual = todos.FindAll(s => Base(s) is var b && b.Count == palabras.Count && ContieneTodas(b, palabras));
        if (igual.Count > 0) return (igual, true);
        foreach (var donde in (Func<PeluqueriaServicioDto, List<string>>[])[Base, s => PalabrasServicio(s.Subcategoria), s => PalabrasServicio(s.Nombre)])
            if (todos.FindAll(s => ContieneTodas(donde(s), palabras)) is { Count: > 0 } hallados) return (DeSuEspecie(hallados), true);
        int Puntos(PeluqueriaServicioDto s) => palabras.Count(p => PalabrasServicio(s.Nombre).Exists(b => MismaPalabra(b, p)));
        int mejor = todos.Select(Puntos).DefaultIfEmpty(0).Max();
        return (mejor == 0 ? [] : DeSuEspecie(todos.FindAll(s => Puntos(s) == mejor)), false);
    }

    /// <param name="Elegidos">Los que ya están claros.</param>
    /// <param name="Dudoso">El primero que puede ser varios o que no existe, con lo que podría ser en <paramref name="Opciones"/>.</param>
    /// <param name="Texto">Todo lo pedido, con el nombre exacto de los que ya están claros: es lo que se recuerda para el siguiente mensaje.</param>
    internal sealed record ServiciosPedidos(List<PeluqueriaServicioDto> Elegidos, string? Dudoso, List<PeluqueriaServicioDto> Opciones, string Texto);

    internal static ServiciosPedidos ResolverServicios(string texto, List<PeluqueriaServicioDto> todos, string especie)
    {
        var elegidos = new List<PeluqueriaServicioDto>();
        var opciones = new List<PeluqueriaServicioDto>();
        var recordar = new List<string>();
        string? dudoso = null;
        // "Corte y limado de uñas" es un servicio; "baño y corte", dos.
        var partes = PartirServicios(texto).SelectMany(p => BuscarServicio(p, todos, especie).Seguro ? [p]
            : p.Split(" y ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        foreach (var parte in partes.Where(p => PalabrasServicio(p).Count > 0))
        {
            var (hallados, seguro) = BuscarServicio(parte, todos, especie);
            if (hallados.Count == 1 && seguro)
            {
                if (elegidos.Exists(e => e.CodigoProducto == hallados[0].CodigoProducto)) continue;
                elegidos.Add(hallados[0]);
                recordar.Add(hallados[0].Nombre);
                continue;
            }
            recordar.Add(parte);
            if (dudoso is not null) continue;
            (dudoso, opciones) = (parte, hallados);
        }
        return new(elegidos, dudoso, opciones, string.Join(", ", recordar));
    }

    private static string PreguntarServicio(ServiciosPedidos pedidos, List<PeluqueriaServicioDto> todos)
    {
        static string Precio(PeluqueriaServicioDto s) => $"${ConIva(s.PrecioUnitario, s.TarifaIva).ToString("F2", CultureInfo.InvariantCulture)}";
        if (pedidos.Opciones.Count > 0)
            return ConOpciones($"¿Qué servicio de «{pedidos.Dudoso}» es?", pedidos.Opciones.Take(MaxServiciosEnLista).Select(s => $"**{s.Nombre}**: {Precio(s)}"),
                "Precios con IVA." + (pedidos.Opciones.Count > MaxServiciosEnLista ? $" Son {MaxServiciosEnLista} de {pedidos.Opciones.Count}: dime algo más del nombre si es otro." : string.Empty));
        var grupos = todos.GroupBy(s => s.Subcategoria).Select(g => $"**{g.Key}**: desde {Precio(g.MinBy(s => ConIva(s.PrecioUnitario, s.TarifaIva))!)}");
        return ConOpciones($"{(pedidos.Dudoso is null ? string.Empty : $"No hay ningún servicio llamado «{pedidos.Dudoso}». ")}¿Qué servicio se le hará?", grupos.Take(MaxServiciosEnLista),
            "Precios con IVA. Pueden ser varios: «baño y corte de uñas».");
    }

    // =========================== Horarios ===========================

    /// <summary>Horas libres de cada persona. Sin fecha busca los primeros días con turnos, para no leer dos semanas enteras de todos.</summary>
    private async Task<List<AgendaMedico>> LeerAgendasPeluqueriaAsync(int idEmpresa, List<PeluqueriaPersonalDto> personal, DateTime desde, bool soloEseDia, int duracion, int? nhcl)
    {
        const int maxPersonas = 6;
        int porVez = soloEseDia ? 1 : personal.Count <= 2 ? 3 : 1, dias = soloEseDia ? 1 : DiasAgenda;
        List<AgendaMedico> agendas = [];
        for (int d = 0; d < dias && agendas.All(a => a.Libres.Count == 0); d += porVez)
        {
            int inicio = d;
            agendas = (await Task.WhenAll(personal.Take(maxPersonas).Select(async p =>
            {
                var libres = new List<(DateTime Fecha, List<string> Horas)>();
                bool conHorario = false;
                for (int i = 0; i < porVez; i++)
                {
                    var fecha = desde.Date.AddDays(inicio + i);
                    var slots = await peluqueriaService.ObtenerSlotsPeluqueriaAsync(idEmpresa, session.Localidad, p.IdUsuario, fecha, duracion, nhcl);
                    conHorario |= slots.Count > 0;
                    if (slots.Where(s => s.Disponible).Select(s => s.HoraInicio).ToList() is { Count: > 0 } horas) libres.Add((fecha, horas));
                }
                return new AgendaMedico(new CatalogoItemGenericoDto { Id = p.IdUsuario, Descripcion = p.Nombre }, conHorario, libres);
            }))).ToList();
        }
        return agendas;
    }

    // =========================== Propuesta ===========================

    /// <summary>La IA la pidió como cita médica: se sigue con los datos que ya se dieron, sin volver a preguntarlos.</summary>
    private async Task<ResultadoEjecucionToolIa> SeguirComoPeluqueriaAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        var datos = new Dictionary<string, string>();
        void Pasa(string destino, string valor) { if (valor.Length > 0) datos[destino] = valor; }
        Pasa("paciente", LeerTexto(args, "paciente"));
        var motivo = LeerTexto(args, "motivo");
        if (PalabrasServicio(motivo).Count > 0) Pasa("servicios", motivo);
        Pasa("fecha", LeerTexto(args, "fecha"));
        Pasa("hora", LeerTexto(args, "hora"));
        Pasa("responsable", LeerTexto(args, "medico"));
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(datos, JsonOptions));
        return await ProponerAgendarPeluqueriaAsync(doc.RootElement, idEmpresa, permisos);
    }

    private async Task<ResultadoEjecucionToolIa> ProponerAgendarPeluqueriaAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        if (!TieneAlgunPermiso(permisos, "peluqueria/citas")) return RespuestaSinPermiso("Tu usuario no tiene acceso a la agenda de peluquería.");
        if (session.Localidad <= 0) return RespuestaError("No hay una sucursal activa seleccionada en la sesión.");
        if (!await peluqueriaService.TieneModuloPeluqueriaActivoEmpresaAsync(idEmpresa))
            return RespuestaAviso("Esta veterinaria no tiene activo el módulo de Peluquería.");
        var enlaces = EnlaceA("peluqueria/citas", permisos);

        var tareaPaciente = ResolverPacienteTramiteAsync(args, "¿Para qué mascota es la cita de peluquería?", permisos);
        var tareaPersonal = peluqueriaService.ObtenerPersonalHabilitadoAsync(idEmpresa, session.Localidad);
        var tareaServicios = peluqueriaService.ObtenerServiciosPeluqueriaEmpresaAsync(idEmpresa);
        await Task.WhenAll(tareaPaciente, tareaPersonal, tareaServicios);
        var (paciente, preguntaPaciente) = await tareaPaciente;
        if (paciente is { Fallecido: true })
            return RespuestaAviso($"{paciente.Mascota} consta como fallecido en el sistema: no se puede agendar una cita.");
        var personal = await tareaPersonal;
        if (personal.Count == 0)
            return RespuestaAviso($"No hay nadie habilitado para peluquería en {session.LocalidadDescripcion}. Un administrador lo habilita en Usuarios.", enlaces);

        // Servicios: la pantalla deja guardar sin ninguno, así que "ninguno" vale si lo dice.
        var todos = await tareaServicios;
        var textoServicios = LeerTexto(args, "servicios");
        bool sinServicio = todos.Count == 0 || EsNinguno(textoServicios);
        var pedidos = ResolverServicios(sinServicio ? string.Empty : textoServicios, todos, paciente?.Especie ?? string.Empty);
        string? preguntaServicio = !sinServicio && (pedidos.Dudoso is not null || pedidos.Elegidos.Count == 0) ? PreguntarServicio(pedidos, todos) : null;

        const int minimo = 15, maximo = 240; // Los mismos límites con los que se guarda.
        int duracion = LeerInt(args, "duracionMinutos") is > 0 and var minutos ? Math.Clamp(minutos, minimo, maximo) : MinutosPorDefecto;

        var responsable = LeerTexto(args, "responsable");
        var candidatos = CoincidenPorNombre(personal, p => p.Nombre, responsable);
        string? preguntaResponsable = null;
        if (candidatos.Count == 0)
        {
            preguntaResponsable = ConOpciones($"Nadie de peluquería se llama «{responsable}» en {session.LocalidadDescripcion}. ¿Quién la atenderá?", personal.Select(p => p.Nombre));
            candidatos = personal;
        }

        // Día y hora, siempre con turnos reales.
        var ahora = DateTime.UtcNow.AddHours(-5);
        var fecha = ParsearFecha(LeerTexto(args, "fecha"))?.Date;
        bool yaPaso = fecha < ahora.Date;
        if (yaPaso) fecha = null;
        var hora = LeerHora(LeerTexto(args, "hora"), out var conFranja);
        var franja = LeerFranja(LeerTexto(args, "hora"));
        string? horaCita = hora is { } dada ? HoraTexto(dada) : null, preguntaTurno = null;
        CatalogoItemGenericoDto? quien = null;
        Task<List<AgendaMedico>> LeerAsync(DateTime desde, bool soloEseDia) => LeerAgendasPeluqueriaAsync(idEmpresa, candidatos, desde, soloEseDia, duracion, paciente?.Id);
        async Task<string> ProximosAsync(string pregunta, DateTime desde)
        {
            var proximas = OpcionesDias(await LeerAsync(desde, false)).ToList();
            return proximas.Count > 0 ? ConOpciones($"{pregunta} Próximas horas libres:", proximas)
                : $"No hay horas libres en peluquería en los próximos {DiasAgenda} días. ¿Para qué otro día la quieres?";
        }
        if (fecha is not { } dia)
            preguntaTurno = await ProximosAsync($"{(yaPaso ? "Ese día ya pasó. " : string.Empty)}{(hora is null ? "¿Qué día y a qué hora?" : "¿Qué día?")}", ahora.Date);
        else
        {
            var libres = (await LeerAsync(dia, true)).Select(a => (a.Medico, Horas: a.HorasDe(dia))).Where(l => l.Horas.Count > 0).ToList();
            if (libres.Count == 0)
            {
                preguntaTurno = await ProximosAsync($"El {FechaLarga(dia)} no hay horas libres en peluquería. ¿Qué otro día y a qué hora?", dia.AddDays(1));
                (fecha, horaCita) = (null, null);
            }
            else if (hora is null)
            {
                var deLaFranja = franja is null ? [] : libres.Select(l => (l.Medico, Horas: franja.De(l.Horas))).Where(l => l.Horas.Count > 0).ToList();
                preguntaTurno = deLaFranja.Count > 0
                    ? ConOpciones($"¿A qué hora el {FechaLarga(dia)}? Horas libres {franja!.Nombre}:", OpcionesTurno(deLaFranja))
                    : ConOpciones(franja is null ? $"¿A qué hora el {FechaLarga(dia)}? Horas libres:"
                        : $"El {FechaLarga(dia)} no hay horas libres {franja.Nombre}. ¿A qué otra hora? Ese día hay:", OpcionesTurno(libres));
            }
            else
            {
                horaCita = HoraDeAtencion(hora.Value, conFranja, libres.SelectMany(l => l.Horas).ToHashSet());
                var disponibles = libres.Where(l => l.Horas.Contains(horaCita)).Select(l => l.Medico).ToList();
                if (disponibles.Count == 0)
                {
                    preguntaTurno = ConOpciones($"El {FechaLarga(dia)} a las {horaCita} no está libre. ¿A qué otra hora? Libres ese día:", OpcionesTurno(libres));
                    horaCita = null;
                }
                // Nunca se elige a alguien en silencio.
                else if (disponibles.Count > 1) preguntaResponsable ??= ConOpciones($"El {FechaLarga(dia)} a las {horaCita} hay varias personas libres. ¿Quién la atenderá?", disponibles.Select(m => m.Descripcion));
                else if (preguntaResponsable is null) quien = disponibles[0];
            }
        }

        // Se recuerda con los nombres exactos: así "el mediano" del siguiente mensaje solo cambia lo que se preguntó.
        var recordados = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args.GetRawText()) ?? [];
        recordados.Remove("servicioPendiente");
        if (!sinServicio && pedidos.Texto.Length > 0) recordados["servicios"] = JsonSerializer.SerializeToElement(pedidos.Texto);
        else if (!sinServicio) recordados.Remove("servicios");
        if (pedidos is { Dudoso: { } dudoso, Opciones.Count: > 0 }) recordados["servicioPendiente"] = JsonSerializer.SerializeToElement(dudoso);
        var tramite = (AgendarPeluqueria, JsonSerializer.Serialize(recordados, JsonOptions));

        var observaciones = LeerTexto(args, "observaciones");
        List<string> preguntas = [.. new[] { preguntaPaciente, preguntaServicio, preguntaTurno, preguntaResponsable }.OfType<string>()];
        if (preguntas.Count > 0)
        {
            var reunido = string.Join(" · ", new[]
            {
                paciente is null ? null : $"**{paciente.Mascota}** (tutor {paciente.Tutor})",
                pedidos.Elegidos.Count > 0 ? string.Join(", ", pedidos.Elegidos.Select(s => s.Nombre.ToLowerInvariant())) : null,
                fecha is null ? franja?.Nombre : FechaLarga(fecha.Value) + (horaCita is not null ? $", {horaCita}" : franja is null ? string.Empty : $" {franja.Nombre}"),
                quien?.Descripcion
            }.Where(t => !string.IsNullOrWhiteSpace(t)));
            return RespuestaFaltanDatos(preguntas,
                reunido.Length == 0 ? "Para agendar la cita de peluquería necesito:"
                    : $"Cita de peluquería: {reunido}.{(preguntas.Count == 1 ? "\n\nSolo falta un dato:" : "\n\nFalta:")}",
                paciente is null ? EnlaceClientes(permisos) : [], faltaElegir: paciente is null) with { Tramite = tramite };
        }

        var otras = (await peluqueriaService.ObtenerCitasAsync(session.Localidad, ahora.Date, ahora.Date.AddYears(1)))
            .Where(c => c.Nhcl == paciente!.Id && c.Estado is not ("CANCELADA" or "COMPLETADA"))
            .Select(c => $"{FechaLarga(c.FechaCita)} {c.HoraInicio} ({c.FolioTexto})").Take(3).ToList();
        var fin = HoraTexto(TimeSpan.Parse(horaCita!, CultureInfo.InvariantCulture) + TimeSpan.FromMinutes(duracion));
        var total = pedidos.Elegidos.Sum(s => ConIva(s.PrecioUnitario, s.TarifaIva));
        var campos = new List<CampoAccionIaDto>
        {
            new() { Etiqueta = "Mascota", Valor = NombreConNhcl(paciente!.Mascota, paciente.Folio) },
            new() { Etiqueta = "Tutor", Valor = paciente.Tutor },
            new() { Etiqueta = "Fecha y hora", Valor = $"{FechaLarga(fecha!.Value)}, {horaCita} a {fin}" },
            new() { Etiqueta = "Responsable", Valor = quien!.Descripcion },
            new() { Etiqueta = "Servicios", Valor = pedidos.Elegidos.Count > 0 ? string.Join("; ", pedidos.Elegidos.Select(s => $"{s.Nombre}: {PrecioEscrito(s.PrecioUnitario, s.TarifaIva, breve: true)}")) : "Sin indicar" }
        };
        if (pedidos.Elegidos.Count > 1) campos.Add(new() { Etiqueta = "Total estimado", Valor = $"${total.ToString("F2", CultureInfo.InvariantCulture)}" });
        if (observaciones.Length > 0) campos.Add(new() { Etiqueta = "Observaciones", Valor = observaciones });
        if (otras.Count > 0) campos.Add(new() { Etiqueta = "Ya tiene cita", Valor = string.Join("; ", otras) });
        campos.Add(new() { Etiqueta = "Aviso al tutor", Valor = "No se le envía correo: hay que avisarle" });

        return RespuestaTarjeta(new AccionPendienteIaDto
        {
            ToolName = AgendarPeluqueria,
            Clave = $"peluqueria-nueva:{paciente.Id}",
            Titulo = "Confirmar cita de peluquería",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos = campos,
            PayloadJson = JsonSerializer.Serialize(new PropuestaPeluqueriaPayload
            {
                Nhcl = paciente.Id,
                Mascota = paciente.Mascota,
                IdLocalidad = session.Localidad,
                IdResponsable = quien.Id,
                NombreResponsable = quien.Descripcion,
                Fecha = fecha.Value,
                Hora = horaCita!,
                Duracion = duracion,
                Servicios = pedidos.Elegidos.ConvertAll(s => s.CodigoProducto),
                Observaciones = observaciones.Length > 0 ? observaciones : null
            }, JsonOptions)
        }, $"Preparé la cita de peluquería de **{paciente.Mascota}** para el {FechaLarga(fecha.Value)} a las {horaCita} con {quien.Descripcion}. Todavía no está guardada: revisa los datos y pulsa **Confirmar y guardar**.",
            "peluqueria/citas", permisos) with { Tramite = tramite };
    }

    private async Task<ResultadoAccionIaDto> ConfirmarAgendarPeluqueriaAsync(string payloadJson, int idEmpresa, PermisosNavegacion permisos)
    {
        if (!TieneAlgunPermiso(permisos, "peluqueria/citas")) return ErrorCita("Tu usuario ya no tiene acceso a la agenda de peluquería.");
        if (JsonSerializer.Deserialize<PropuestaPeluqueriaPayload>(payloadJson, JsonOptions) is not { Nhcl: > 0, IdResponsable: > 0 } p)
            return ErrorCita("Los datos de la cita no son válidos.");
        if (p.IdLocalidad != session.Localidad)
            return ErrorCita("Cambiaste de sucursal después de preparar la tarjeta. Vuelve a esa sucursal o pide la cita otra vez.");
        if ((await peluqueriaService.ObtenerPersonalHabilitadoAsync(idEmpresa, p.IdLocalidad)).All(x => x.IdUsuario != p.IdResponsable))
            return ErrorCita($"{p.NombreResponsable} ya no está habilitado para peluquería. No se guardó nada: pide la cita otra vez.");
        var vigentes = (await peluqueriaService.ObtenerServiciosPeluqueriaEmpresaAsync(idEmpresa)).Select(s => s.CodigoProducto).ToHashSet();
        if (!p.Servicios.TrueForAll(vigentes.Contains)) return ErrorCita("Uno de los servicios ya no está disponible. No se guardó nada: pide la cita otra vez.");

        // El horario, la mascota y el módulo los vuelve a comprobar el mismo método que usa la pantalla.
        var res = await peluqueriaService.CrearCitaAsync(idEmpresa, new PeluqueriaCrearCitaRequest
        {
            IdLocalidad = p.IdLocalidad,
            Nhcl = p.Nhcl,
            IdResponsable = p.IdResponsable,
            FechaCita = p.Fecha,
            HoraInicio = p.Hora,
            DuracionMinutos = p.Duracion,
            ServiciosIds = p.Servicios,
            Observaciones = p.Observaciones
        }, session.IdUser);
        if (!res.Exito) return ErrorCita($"{res.Mensaje} No se guardó nada.");

        await sql.RegistrarBitacoraAsync($"Asistente IA: Cita de peluquería {res.FolioTexto} agendada para '{p.Mascota}' (NHCL {p.Nhcl}) el {p.Fecha:yyyy-MM-dd} {p.Hora}", session.IdUser);
        return new ResultadoAccionIaDto
        {
            Exito = true,
            Estado = "CONFIRMADA",
            Mensaje = $"Listo: la cita de peluquería {res.FolioTexto} de {p.Mascota} quedó agendada para el {FechaLarga(p.Fecha)} a las {p.Hora} con {p.NombreResponsable.Trim()}.",
            Enlace = EnlaceA("peluqueria/citas", permisos).FirstOrDefault()
        };
    }
}
