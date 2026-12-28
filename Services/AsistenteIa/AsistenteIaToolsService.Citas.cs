using System.Globalization;
using System.Text.Json;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>Modificar, reagendar y cancelar citas ya registradas, siempre con tarjeta de confirmación.</summary>
public sealed partial class AsistenteIaToolsService
{
    private static OpenAiToolDefinition[] DefinicionesCambiosCita =>
    [
        new OpenAiToolDefinition
        {
            Name = "proponer_modificar_cita",
            Description = "Prepara una tarjeta de confirmación para REAGENDAR o EDITAR una cita que YA EXISTE en la sucursal activa: fecha, hora, médico, motivo o modalidad. Úsala para mover, cambiar, reprogramar o corregir una cita; NUNCA agendes otra para eso. Envía solo lo que el usuario pidió cambiar. Llámala DIRECTAMENTE aunque falten datos, sin buscar antes la cita ni el paciente: ella la encuentra y responde qué preguntar. NO guarda nada hasta que el usuario confirme.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "numeroCita": { "type": "integer", "description": "Número de la cita (#). Solo si el usuario lo dijo o aparece en la conversación." },
                    "paciente": { "type": "string", "description": "Nombre de la mascota de la cita (o de su tutor), SOLO si se dijo en la conversación; si no, omítelo. No hace falta buscarla antes." },
                    "fechaCita": { "type": "string", "description": "YYYY-MM-DD en que está agendada AHORA la cita, no la fecha nueva. Solo si el usuario la dijo." },
                    "nuevaFecha": { "type": "string", "description": "YYYY-MM-DD. Nueva fecha, solo si la pidió cambiar." },
                    "nuevaHora": { "type": "string", "description": "HH:mm. Nueva hora, solo si el usuario la dijo o pidió mantener la misma. Si dijo mañana, tarde, madrugada, am o pm, añádelo ('3 de la tarde')." },
                    "nuevoMedico": { "type": "string", "description": "Nombre del nuevo médico, solo si pidió cambiarlo." },
                    "nuevoMotivo": { "type": "string", "description": "Texto completo que reemplaza al motivo actual, solo si pidió cambiarlo." },
                    "nuevaModalidad": { "type": "string", "enum": ["PRESENCIAL", "ONLINE", "DOMICILIO"], "description": "Solo si pidió cambiarla." }
                  },
                  "required": []
                }
                """)
        },
        new OpenAiToolDefinition
        {
            Name = "proponer_cancelar_cita",
            Description = "Prepara una tarjeta de confirmación para CANCELAR una cita de la sucursal activa. Úsala cuando pidan cancelar, eliminar, borrar o anular una cita: no se borra, queda como cancelada con su motivo. Una cita por llamada. Llámala DIRECTAMENTE aunque falten datos, sin buscar antes la cita: ella la encuentra y responde qué preguntar. NO cancela nada hasta que el usuario confirme.",
            ParametersSchema = OpenAiClientService.ParseSchema("""
                {
                  "type": "object",
                  "properties": {
                    "numeroCita": { "type": "integer", "description": "Número de la cita (#). Solo si el usuario lo dijo o aparece en la conversación." },
                    "paciente": { "type": "string", "description": "Nombre de la mascota de la cita (o de su tutor), SOLO si se dijo en la conversación; si no, omítelo. No hace falta buscarla antes." },
                    "fechaCita": { "type": "string", "description": "YYYY-MM-DD en que está agendada la cita, solo si el usuario la dijo." },
                    "motivo": { "type": "string", "description": "Motivo de la cancelación que dio el usuario. Omítelo si no lo dijo: no lo inventes." }
                  },
                  "required": []
                }
                """)
        }
    ];

    private static string NumeroCita(CitaMedicaDto cita) => cita.CiFolioEmpresa > 0 ? $"#{cita.CiFolioEmpresa}" : "sin número";

    private static string HoraCita(CitaMedicaDto cita) =>
        TimeSpan.TryParse(cita.CiHora, CultureInfo.InvariantCulture, out var h) ? $"{h.Hours:D2}:{h.Minutes:D2}" : cita.CiHora.Trim();

    private static string DescribirCita(CitaMedicaDto cita) =>
        $"{NumeroCita(cita)} **{cita.CiNombreMas.Trim()}**, {FechaLarga(cita.CiFecha)} {HoraCita(cita)}, {cita.NombreMedico.Trim()}" +
        (string.IsNullOrWhiteSpace(cita.CiObservacion) ? string.Empty : $" ({cita.CiObservacion.Trim()})");

    private static bool EsCitaModificable(CitaMedicaDto cita) => cita.CiEstado != "I" && cita.CiEstadoCita.Trim() is not ("X" or "A");

    /// <summary>
    /// Ubica una única cita activa de la sucursal por su número, la mascota o el día. Si no hay ninguna o hay varias, devuelve
    /// la pregunta con las citas reales: nunca se elige una en silencio. La consulta ya limita empresa, sucursal y, si
    /// corresponde, las citas del médico.
    /// </summary>
    private async Task<(CitaMedicaDto? Cita, ResultadoEjecucionToolIa? Respuesta)> BuscarCitaModificableAsync(
        JsonElement args, string pregunta, PermisosNavegacion permisos)
    {
        const int maxOpciones = 6;
        int numero = LeerInt(args, "numeroCita") ?? 0;
        var nombre = LeerTexto(args, "paciente");
        var palabras = PalabrasUtiles(nombre);
        if (!LeerFecha(LeerTexto(args, "fechaCita"), out var fechaCita))
            return (null, RespuestaError("La fecha de la cita debe tener el formato YYYY-MM-DD."));

        var hoy = DateTime.UtcNow.AddHours(-5).Date;
        var (desde, hasta) = numero > 0 ? (hoy.AddYears(-1), hoy.AddYears(2))
            : fechaCita is { } dia ? (dia, dia)
            : (hoy, hoy.AddYears(2));
        var delPeriodo = await admisionService.ObtenerCitasPorFechaAsync(desde, hasta, 0, session.Localidad);
        bool DelPaciente(CitaMedicaDto c)
        {
            var propias = PalabrasNombre($"{c.CiNombreMas} {c.CiNombre} {c.CiNhclFolio}");
            return palabras.All(p => propias.Any(x => Parecido(p, x) > 0));
        }

        // Si el número no es de la mascota nombrada, manda la mascota: la IA puede equivocarse de número.
        if (numero > 0 && palabras.Count > 0 && !delPeriodo.Any(c => c.CiFolioEmpresa == numero && DelPaciente(c)))
        {
            numero = 0;
            delPeriodo = delPeriodo.Where(c => fechaCita is { } f ? c.CiFecha.Date == f : c.CiFecha.Date >= hoy).ToList();
        }
        var encontradas = delPeriodo.Where(c => numero > 0 ? c.CiFolioEmpresa == numero : DelPaciente(c)).ToList();
        var activas = encontradas.Where(EsCitaModificable).ToList();
        // Con el nombre exacto de la mascota no hacen falta los parecidos ni los tutores que se llaman igual.
        var exactas = activas.Where(c => MismoTexto(c.CiNombreMas, nombre)).ToList();
        if (numero <= 0 && exactas.Count > 0) activas = exactas;
        bool identificada = numero > 0 || palabras.Count > 0 || fechaCita is not null;
        if (activas.Count == 1 && identificada) return (activas[0], null);

        var modulo = knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos);
        List<EnlaceNavegacionIaDto> enlaces = modulo is null ? [] : [AsistenteIaKnowledgeCatalog.CrearEnlace(modulo)];
        ResultadoEjecucionToolIa Preguntar(string texto, List<CitaMedicaDto> citas) => RespuestaFaltanDatos(
            [ConOpciones(texto, citas.Take(maxOpciones).Select(DescribirCita), citas.Count > maxOpciones ? $"Son {maxOpciones} de {citas.Count}: dime la mascota, el día o el número de la cita." : null)],
            enlaces: enlaces, faltaElegir: true);
        if (activas.Count > 0)
            return (null, Preguntar(identificada ? $"Hay {activas.Count} citas que coinciden. {pregunta}" : $"{pregunta} Próximas citas:", activas));

        var buscada = numero > 0 ? $"la cita #{numero}" : string.Join(" ", new[]
        {
            nombre.Length > 0 ? $"una cita activa de «{nombre}»" : "citas activas",
            fechaCita is { } pedida ? $"el {FechaLarga(pedida)}" : "desde hoy en adelante"
        });
        if (encontradas.Count > 0)
            return (null, RespuestaAviso($"Esa cita ya está atendida o cancelada, así que no se puede cambiar: {string.Join("; ", encontradas.Take(3).Select(c => $"{DescribirCita(c)}, {FormatearEstadoCita(c.CiEstado == "I" ? "X" : c.CiEstadoCita)}"))}.", enlaces));

        var proximas = (fechaCita is null && numero <= 0 ? delPeriodo
            : await admisionService.ObtenerCitasPorFechaAsync(hoy, hoy.AddYears(2), 0, session.Localidad)).Where(EsCitaModificable).ToList();
        return (null, proximas.Count > 0
            ? Preguntar($"No encontré {buscada} en {session.LocalidadDescripcion}. {pregunta} Próximas citas:", proximas)
            : RespuestaAviso(await admisionService.PuedeVerAgendaCompletaAsync()
                ? $"No hay {buscada} en {session.LocalidadDescripcion}, ni otras citas próximas. Si es de otra sucursal, cámbiate a ella y pídemelo otra vez."
                : $"No tienes {buscada} en {session.LocalidadDescripcion}, ni otras citas próximas. Con tu rol solo puedo ver tu propia agenda: las citas de otros médicos las cambia recepción o un administrador.", enlaces));
    }

    private ResultadoEjecucionToolIa? ValidarAccesoCitas(PermisosNavegacion permisos) =>
        !knowledgeCatalog.PermiteRuta(permisos, "admision/citas")
            ? RespuestaSinPermiso("Tu usuario no tiene permiso para modificar citas.")
            : session.Localidad <= 0
                ? RespuestaError("No hay una sucursal activa seleccionada en la sesión.")
                : null;

    private async Task<ResultadoEjecucionToolIa> ProponerModificarCitaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (ValidarAccesoCitas(permisos) is { } sinAcceso) return sinAcceso;
        var (encontrada, respuesta) = await BuscarCitaModificableAsync(args, "¿Cuál cita quieres cambiar?", permisos);
        if (encontrada is not { } cita) return respuesta!;

        if (!LeerFecha(LeerTexto(args, "nuevaFecha"), out var nuevaFecha))
            return RespuestaError("La nueva fecha debe tener el formato YYYY-MM-DD.");
        var horaTexto = LeerTexto(args, "nuevaHora");
        var horaPedida = LeerHora(horaTexto, out var conFranja);
        var medicoTexto = LeerTexto(args, "nuevoMedico");
        var motivoTexto = LeerTexto(args, "nuevoMotivo");
        var modalidadTexto = LeerTexto(args, "nuevaModalidad").ToUpperInvariant();
        if (modalidadTexto is not ("" or "PRESENCIAL" or "ONLINE" or "DOMICILIO"))
            return RespuestaError("La modalidad debe ser PRESENCIAL, ONLINE o DOMICILIO.");
        string laCita = $"Cita {DescribirCita(cita)}.";
        var franja = LeerFranja(horaTexto);
        if (nuevaFecha is null && horaTexto.Length == 0 && medicoTexto.Length == 0 && motivoTexto.Length == 0 && modalidadTexto.Length == 0)
            return RespuestaFaltanDatos(["¿Qué quieres cambiar: la fecha, la hora, el médico, el motivo o la modalidad? Escríbeme también el dato nuevo."], laCita);
        if (franja is not null) horaTexto = string.Empty; // "En la tarde": falta la hora exacta.
        if (horaTexto.Length > 0 && horaPedida is null)
            return RespuestaFaltanDatos([$"No entendí la hora «{horaTexto}». ¿A qué hora se cambia?"], laCita);

        var (idMedico, nombreMedico) = (cita.CiUsuario, cita.NombreMedico.Trim());
        if (medicoTexto.Length > 0)
        {
            var especialidades = await admisionService.ObtenerEspecialidadesAsync();
            var agenda = await admisionService.ObtenerMedicosAgendaAsync(session.Localidad);
            if (agenda.Count == 0) return await SinMedicosConAgendaAsync(permisos);
            var (medicos, pregunta) = FiltrarMedicosAgenda(agenda, especialidades, medicoTexto);
            if (pregunta is not null) return RespuestaFaltanDatos([pregunta], laCita);
            if (medicos.Count > 1)
                return RespuestaFaltanDatos([ConOpciones("¿Con cuál médico?", medicos.Select(m => DescribirMedico(m, especialidades)))], laCita);
            // La cita conserva su especialidad: Recepción la usa para crear la orden.
            if (medicos[0].Id != cita.CiUsuario && cita.CiEspecialidad > 0 && !EspecialidadesMedico(medicos[0]).Contains(cita.CiEspecialidad))
            {
                var otros = agenda.Where(m => m.Id != cita.CiUsuario && EspecialidadesMedico(m).Contains(cita.CiEspecialidad)).Select(m => m.Descripcion.Trim()).ToList();
                string noAtiende = $"{medicos[0].Descripcion.Trim()} no atiende {cita.Especialidad.Trim().ToLowerInvariant()}, que es la especialidad de esta cita.";
                return otros.Count > 0 ? RespuestaFaltanDatos([ConOpciones($"{noAtiende} ¿Con cuál de estos la cambio?", otros)], laCita)
                    : RespuestaAviso($"{noAtiende} Ningún otro médico de la sucursal la atiende. Para otro tipo de consulta hay que cancelar esta cita y agendar una nueva.");
            }
            (idMedico, nombreMedico) = (medicos[0].Id, medicos[0].Descripcion.Trim());
        }

        var ahora = DateTime.UtcNow.AddHours(-5);
        var fecha = nuevaFecha ?? cita.CiFecha.Date;
        var horaActual = HoraCita(cita);
        if (fecha < ahora.Date && (nuevaFecha is not null || horaTexto.Length > 0 || medicoTexto.Length > 0))
            return RespuestaFaltanDatos([$"El {FechaLarga(fecha)} ya pasó. ¿Para qué día se cambia?"], laCita);

        bool cambiaMotivo = motivoTexto.Length > 0 && motivoTexto != cita.CiObservacion.Trim();
        bool cambiaModalidad = modalidadTexto.Length > 0 && !modalidadTexto.Equals(cita.CiModalidad.Trim(), StringComparison.OrdinalIgnoreCase);
        bool otroDia = fecha != cita.CiFecha.Date, otroMedico = idMedico != cita.CiUsuario;
        var hora = horaPedida is { } dada ? HoraTexto(dada) : horaActual;
        if (otroDia || otroMedico || hora != horaActual || franja is not null)
        {
            var agendaCita = (await LeerAgendasAsync([new CatalogoItemGenericoDto { Id = idMedico, Descripcion = nombreMedico }], fecha, ahora))[0];
            var libres = agendaCita.HorasDe(fecha);
            if (horaPedida is { } pedida) hora = HoraDeAtencion(pedida, conFranja, libres);
            string libresDia = $"{nombreMedico} tiene libre: {ResumirHoras(libres)}.";
            if (libres.Count == 0 && agendaCita.Libres.Count > 0)
                return RespuestaFaltanDatos([$"{nombreMedico} no tiene turnos libres el {FechaLarga(fecha)}. ¿Qué otro día y a qué hora? Próximos turnos libres: {ResumirDias(agendaCita.Libres)}."], laCita);
            if (libres.Count == 0)
            {
                // Con ese médico no se puede: se ofrecen los que atienden la misma especialidad y sí tienen turnos.
                var otrosMedicos = (await admisionService.ObtenerMedicosAgendaAsync(session.Localidad))
                    .Where(m => m.Id != idMedico && (cita.CiEspecialidad <= 0 || EspecialidadesMedico(m).Contains(cita.CiEspecialidad)));
                var otros = OpcionesDias(await LeerAgendasAsync(otrosMedicos, fecha, ahora)).ToList();
                var explicacion = ExplicarSinTurnos([agendaCita], fecha);
                var especialidadCita = string.IsNullOrWhiteSpace(cita.Especialidad) ? "la misma especialidad" : cita.Especialidad.Trim().ToLowerInvariant();
                return RespuestaFaltanDatos([otros.Count > 0
                    ? ConOpciones($"{explicacion}\n\nTambién atienden {especialidadCita} y sí tienen turnos. ¿Con cuál, qué día y a qué hora?", otros)
                    : $"{explicacion} Tampoco hay turnos con otro médico que atienda {especialidadCita}. Puedo cancelar la cita, o cambiar su motivo o su modalidad."], laCita,
                    otros.Count > 0 ? [] : EnlaceA("programacion/clinica", permisos));
            }
            if (franja is not null)
                return RespuestaFaltanDatos([franja.De(libres) is { Count: > 0 } deLaFranja
                    ? $"¿A qué hora el {FechaLarga(fecha)}? {nombreMedico} tiene libre {franja.Nombre}: {ResumirHoras(deLaFranja)}."
                    : $"El {FechaLarga(fecha)} no hay turnos libres {franja.Nombre}. ¿A qué otra hora? {libresDia}"], laCita);
            if (otroDia && horaTexto.Length == 0)
                return RespuestaFaltanDatos([$"¿A qué hora el {FechaLarga(fecha)}? {libresDia} " + (libres.Contains(horaActual)
                    ? $"La hora actual de la cita ({horaActual}) también está libre." : $"La hora actual de la cita ({horaActual}) no está libre.")], laCita);
            if ((otroDia || otroMedico || hora != horaActual) && !libres.Contains(hora))
                return RespuestaFaltanDatos([$"El {FechaLarga(fecha)} a las {hora} no está libre. ¿A qué otra hora? {libresDia}"], laCita);
        }
        bool cambiaFechaHora = otroDia || hora != horaActual;
        bool cambiaTurno = cambiaFechaHora || otroMedico;
        if (!cambiaTurno && !cambiaMotivo && !cambiaModalidad)
            return RespuestaAviso($"La cita ya tiene esos datos, no hay nada que cambiar: {DescribirCita(cita)}, {FormatearModalidad(cita.CiModalidad)}.");

        var campos = new List<CampoAccionIaDto>
        {
            new() { Etiqueta = "Paciente", Valor = NombreConNhcl(cita.CiNombreMas, cita.CiNhclFolio) },
            new() { Etiqueta = "Tutor", Valor = cita.CiNombre.Trim() }
        };
        void Campo(string etiqueta, bool cambia, string antes, string despues) =>
            campos.Add(new() { Etiqueta = etiqueta, Valor = cambia ? $"{(antes.Length == 0 ? "(vacío)" : antes)} → {despues}" : antes.Length == 0 ? "(sin registrar)" : antes });
        Campo("Fecha y hora", cambiaFechaHora, $"{FechaLarga(cita.CiFecha)}, {horaActual}", $"{FechaLarga(fecha)}, {hora}");
        Campo("Médico", otroMedico, cita.NombreMedico.Trim(), nombreMedico);
        Campo("Motivo", cambiaMotivo, cita.CiObservacion.Trim(), motivoTexto);
        Campo("Modalidad", cambiaModalidad, FormatearModalidad(cita.CiModalidad), FormatearModalidad(modalidadTexto));
        if (cambiaTurno && cita.CiEstadoCita.Trim() == "C")
            campos.Add(new() { Etiqueta = "Estado", Valor = "Estaba confirmada: volverá a quedar como agendada" });
        if (cambiaFechaHora)
            campos.Add(new() { Etiqueta = "Correo al tutor", Valor = "Si tiene correo registrado, se programa un aviso con la nueva fecha" });

        return RespuestaTarjeta(new AccionPendienteIaDto
        {
            ToolName = "proponer_modificar_cita",
            Clave = $"cita:{cita.CiId}",
            Titulo = $"{(cambiaTurno ? "Reagendar" : "Editar")} cita {NumeroCita(cita)}",
            Resumen = $"Sucursal: {session.LocalidadDescripcion}",
            Campos = campos,
            PayloadJson = JsonSerializer.Serialize(new CambioCitaPayload
            {
                Original = OriginalCitaPayload.Desde(cita, session.Localidad),
                CambiaTurno = cambiaTurno,
                Fecha = fecha,
                Hora = hora,
                IdMedico = idMedico,
                Motivo = cambiaMotivo ? motivoTexto : null,
                Modalidad = cambiaModalidad ? modalidadTexto : null
            }, JsonOptions)
        }, $"Preparé el cambio de la cita {NumeroCita(cita)} de **{cita.CiNombreMas.Trim()}**. Todavía no está guardado: revísalo y pulsa **Confirmar y guardar**.", "admision/citas", permisos);
    }

    private async Task<ResultadoEjecucionToolIa> ProponerCancelarCitaAsync(JsonElement args, PermisosNavegacion permisos)
    {
        if (ValidarAccesoCitas(permisos) is { } sinAcceso) return sinAcceso;
        var (encontrada, respuesta) = await BuscarCitaModificableAsync(args, "¿Cuál cita quieres cancelar?", permisos);
        if (encontrada is not { } cita) return respuesta!;

        var motivo = LeerTexto(args, "motivo");
        if (motivo.Length == 0)
            return RespuestaFaltanDatos([ConOpciones("¿Por qué se cancela? Por ejemplo:",
                ["La canceló el cliente", "El paciente no puede asistir", "Está duplicada o se registró por error"],
                "Si lo que quieres es cambiar la fecha, dímelo y la reagendo sin cancelarla.")], $"Cita {DescribirCita(cita)}.");

        var correo = await CorreoParaAvisarAsync(cita);
        return RespuestaTarjeta(new AccionPendienteIaDto
        {
            ToolName = "proponer_cancelar_cita",
            Clave = $"cita:{cita.CiId}",
            Titulo = $"Cancelar cita {NumeroCita(cita)}",
            Resumen = "El turno quedará libre. La cita no se borra: queda como cancelada con su motivo.",
            Campos =
            [
                new() { Etiqueta = "Paciente", Valor = NombreConNhcl(cita.CiNombreMas, cita.CiNhclFolio) },
                new() { Etiqueta = "Tutor", Valor = cita.CiNombre.Trim() },
                new() { Etiqueta = "Fecha y hora", Valor = $"{FechaLarga(cita.CiFecha)}, {HoraCita(cita)}" },
                new() { Etiqueta = "Médico", Valor = cita.NombreMedico.Trim() },
                new() { Etiqueta = "Motivo de cancelación", Valor = motivo },
                new() { Etiqueta = "Correo al tutor", Valor = correo.Length > 0 ? $"Al cancelar se envía un aviso a {correo}" : "No se enviará: no hay un correo válido o la hora ya pasó. Hay que avisarle" }
            ],
            PayloadJson = JsonSerializer.Serialize(new CambioCitaPayload
            {
                Original = OriginalCitaPayload.Desde(cita, session.Localidad),
                Motivo = motivo
            }, JsonOptions)
        }, $"Voy a cancelar la cita {NumeroCita(cita)} de **{cita.CiNombreMas.Trim()}** del {FechaLarga(cita.CiFecha)} a las {HoraCita(cita)}. Todavía no está cancelada: si es correcto, pulsa **Sí, cancelar la cita**.{(correo.Length > 0 ? " Al cancelarla se avisa al tutor por correo." : " No se puede avisar al tutor por correo: habrá que llamarle.")}", "admision/citas", permisos);
    }

    /// <summary>Correo al que saldrá el aviso de cancelación, con las mismas condiciones de la cola; vacío si no se enviará.</summary>
    private async Task<string> CorreoParaAvisarAsync(CitaMedicaDto cita)
    {
        if (!TimeSpan.TryParse(HoraCita(cita), out var hora) || cita.CiFecha.Date.Add(hora) <= DateTime.UtcNow.AddHours(-5)) return "";
        var correo = await sql.ExecuteScalarAsync<string>("""
            SELECT TOP (1) RTRIM(ISNULL(t.pa_email, ''))
            FROM dbo.vt_citas c
            JOIN dbo.vt_localidades l ON l.loc_id = c.ci_localidad AND l.idEmpresa = c.idEmpresa
            JOIN dbo.vt_pacientes p ON p.mas_nhcl = c.ci_nhcl AND (p.idEmpresa = l.idEmpresa OR p.idEmpresa IS NULL)
            JOIN dbo.vt_clientes t ON t.pa_codigo = p.mas_idcliente AND t.idEmpresa = l.idEmpresa AND ISNULL(t.pa_estado, 'A') = 'A'
            WHERE c.ci_id = @IdCita AND UPPER(CONVERT(varchar(10), ISNULL(p.fallecido, 0))) NOT IN ('1', 'TRUE', 'S');
            """, new { IdCita = cita.CiId });
        return System.Net.Mail.MailAddress.TryCreate(correo, out var direccion) ? direccion.Address : "";
    }

    /// <summary>Vuelve a leer la cita al confirmar: si cambió desde que se mostró la tarjeta, no se toca.</summary>
    private async Task<(CitaMedicaDto? Cita, CambioCitaPayload? Payload, string? Error)> RevalidarCitaAsync(string payloadJson, PermisosNavegacion permisos)
    {
        if (!knowledgeCatalog.PermiteRuta(permisos, "admision/citas"))
            return (null, null, "Tu usuario ya no tiene permiso para modificar citas en /admision/citas.");
        var payload = JsonSerializer.Deserialize<CambioCitaPayload>(payloadJson, JsonOptions);
        if (payload is null || payload.Original.IdCita <= 0)
            return (null, null, "Los datos de la cita no son válidos.");
        if (payload.Original.IdLocalidad != session.Localidad)
            return (null, null, "Cambiaste de sucursal después de preparar la tarjeta. Vuelve a la sucursal de la cita y pide el cambio otra vez.");

        var cita = (await admisionService.ObtenerCitasPorFechaAsync(payload.Original.Fecha, payload.Original.Fecha, 0, session.Localidad))
            .FirstOrDefault(c => c.CiId == payload.Original.IdCita);
        return cita is null || !EsCitaModificable(cita) || OriginalCitaPayload.Desde(cita, session.Localidad) != payload.Original
            ? (null, null, "La cita cambió, se atendió o se canceló después de preparar la tarjeta. No se guardó nada: vuelve a pedir el cambio.")
            : (cita, payload, null);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarModificarCitaAsync(string payloadJson, PermisosNavegacion permisos)
    {
        var (cita, payload, error) = await RevalidarCitaAsync(payloadJson, permisos);
        if (cita is null || payload is null) return ErrorCita(error!);

        bool guardado;
        if (payload.CambiaTurno)
        {
            var libres = HorasLibres(await admisionService.ObtenerSlotsHorarioMedicoAsync(payload.IdMedico, payload.Fecha, session.Localidad),
                payload.Fecha, DateTime.UtcNow.AddHours(-5));
            if (!libres.Contains(payload.Hora))
                return ErrorCita("Ese turno ya no está libre. No se guardó nada: pide otro horario.");
            guardado = await admisionService.ReagendarCitaAsync(cita.CiId, payload.Fecha, payload.Hora, payload.IdMedico,
                session.Localidad, session.IdUser, payload.Motivo, payload.Modalidad);
        }
        else
        {
            guardado = await admisionService.ActualizarDatosCitaAsync(cita.CiId, payload.Motivo, payload.Modalidad);
        }
        if (!guardado)
            return ErrorCita("No se pudo guardar el cambio. El turno pudo ocuparse o la cita ya no está activa: revísala en la agenda.");

        await sql.RegistrarBitacoraAsync($"Asistente IA: Cita #{cita.CiId} modificada", session.IdUser);
        return ExitoCita(payload.CambiaTurno
            ? $"Listo: la cita {NumeroCita(cita)} de {cita.CiNombreMas.Trim()} quedó para el {FechaLarga(payload.Fecha)} a las {payload.Hora}."
            : $"Listo: se actualizaron los datos de la cita {NumeroCita(cita)} de {cita.CiNombreMas.Trim()}.", permisos);
    }

    private async Task<ResultadoAccionIaDto> ConfirmarCancelarCitaAsync(string payloadJson, PermisosNavegacion permisos)
    {
        var (cita, payload, error) = await RevalidarCitaAsync(payloadJson, permisos);
        if (cita is null || payload is null) return ErrorCita(error!);
        if (string.IsNullOrWhiteSpace(payload.Motivo)) return ErrorCita("Falta el motivo de la cancelación.");
        if (!await admisionService.CancelarCitaAsync(cita.CiId, payload.Motivo, session.IdUser))
            return ErrorCita("No se pudo cancelar la cita. Revísala en la agenda.");

        await sql.RegistrarBitacoraAsync($"Asistente IA: Cita #{cita.CiId} cancelada", session.IdUser);
        var aviso = (await CorreoParaAvisarAsync(cita)).Length > 0 ? "En un par de minutos sale el aviso al correo del tutor." : "Recuerda avisar al tutor: no se le envía correo.";
        return ExitoCita($"La cita {NumeroCita(cita)} de {cita.CiNombreMas.Trim()} del {FechaLarga(cita.CiFecha)} a las {HoraCita(cita)} quedó cancelada. {aviso}", permisos);
    }

    private static ResultadoAccionIaDto ErrorCita(string mensaje) => new() { Exito = false, Estado = "ERROR", Mensaje = mensaje };

    private ResultadoAccionIaDto ExitoCita(string mensaje, PermisosNavegacion permisos) => new()
    {
        Exito = true,
        Estado = "CONFIRMADA",
        Mensaje = mensaje,
        Enlace = knowledgeCatalog.ObtenerPorRutaPermitida("admision/citas", permisos) is { } modulo ? AsistenteIaKnowledgeCatalog.CrearEnlace(modulo) : null
    };

    /// <summary>Lo que el usuario vio en la tarjeta; se compara completo al confirmar.</summary>
    private sealed record OriginalCitaPayload(int IdCita, int IdLocalidad, DateTime Fecha, string Hora, int IdMedico, string Motivo, string Modalidad, string Estado)
    {
        public static OriginalCitaPayload Desde(CitaMedicaDto c, int idLocalidad) => new(
            c.CiId, idLocalidad, c.CiFecha.Date, HoraCita(c), c.CiUsuario, c.CiObservacion.Trim(), c.CiModalidad.Trim(), c.CiEstadoCita.Trim());
    }

    private sealed class CambioCitaPayload
    {
        public required OriginalCitaPayload Original { get; set; }
        public bool CambiaTurno { get; set; }
        public DateTime Fecha { get; set; }
        public string Hora { get; set; } = string.Empty;
        public int IdMedico { get; set; }
        public string? Motivo { get; set; }
        public string? Modalidad { get; set; }
    }
}
