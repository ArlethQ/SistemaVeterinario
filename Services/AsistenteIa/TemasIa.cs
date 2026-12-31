using System.Text.RegularExpressions;

namespace HosvetKardex.Web.Services.AsistenteIa;

/// <summary>De qué trata una pregunta. Decide qué instrucciones y qué herramientas se envían a la IA.</summary>
[Flags]
public enum TemaIa
{
    Ninguno = 0,
    Sistema = 1 << 0,
    Clinica = 1 << 1,
    Pacientes = 1 << 2,
    Ordenes = 1 << 3,
    Citas = 1 << 4,
    Cirugias = 1 << 5,
    Catalogo = 1 << 6,
    CambiarCatalogo = 1 << 7,
    Tienda = 1 << 8,
    Alta = 1 << 9
}

/// <summary>
/// Antes se enviaban todas las instrucciones y herramientas en cada mensaje: unos 17.000 tokens para contestar "gracias". Además del
/// costo, el modelo pequeño se confundía con tantas reglas. Ante la duda se incluye el tema de más; si aun así falta uno, la IA lo
/// pide con <see cref="AbrirArea"/>.
/// </summary>
public static partial class TemasIa
{
    public const string AbrirArea = "abrir_area", OrdenesActivas = "consultar_ordenes_activas";

    private const string Modulo = "buscar_modulo_sistema", Paciente = "buscar_paciente_o_tutor", Historial = "resumir_historial_paciente",
        Catalogo = "consultar_catalogo_productos_servicios", Agenda = "consultar_citas_agenda", Libres = "consultar_disponibilidad_citas",
        Activas = OrdenesActivas, BuscarOrdenes = "buscar_ordenes";

    /// <summary>Herramientas de cada tema. La primera vez que aparece una es la de su tema propio. Una nueva que no esté aquí no llega a la IA.</summary>
    private static readonly (TemaIa Tema, string Area, string[] Herramientas)[] Reparto =
    [
        (TemaIa.Pacientes, "pacientes", [Paciente, Historial]),
        (TemaIa.Ordenes, "ordenes", [Activas, BuscarOrdenes, Historial]),
        (TemaIa.Citas, "citas", [Agenda, Libres, "proponer_agendar_cita", "proponer_modificar_cita", "proponer_cancelar_cita", Paciente]),
        (TemaIa.Cirugias, "cirugias", ["proponer_programar_cirugia", "listar_cirugias", Paciente]),
        (TemaIa.Catalogo, "catalogo", [Catalogo]),
        (TemaIa.CambiarCatalogo, "cambiar_catalogo", ["proponer_crear_producto", "proponer_crear_servicio", "proponer_editar_producto",
            "proponer_desactivar_producto", "proponer_activar_producto", Catalogo]),
        (TemaIa.Tienda, "peluqueria_petshop", ["consultar_peluqueria", AsistenteIaToolsService.AgendarPeluqueria, "consultar_petshop", Paciente]),
        (TemaIa.Alta, "alta", ["preparar_borrador_alta", BuscarOrdenes, Historial]),
        (TemaIa.Clinica, "clinica", [AsistenteIaToolsService.ConsultarDosis, Historial, Catalogo])
    ];

    /// <summary>Consultas para una pregunta que no se sabe de qué trata: "muéstrame lo de Firulais".</summary>
    private static readonly string[] Generales = [Paciente, Historial, Catalogo, Agenda, Activas];

    public static IEnumerable<string> Areas => Reparto.Select(r => r.Area);

    /// <summary>Tema al que pertenece una herramienta: al usarla, la IA recibe también sus instrucciones.</summary>
    public static TemaIa DeHerramienta(string? herramienta) =>
        herramienta == Modulo ? TemaIa.Sistema : Array.Find(Reparto, r => r.Herramientas.Contains(herramienta)).Tema;

    public static TemaIa DeArea(string? area) => Array.Find(Reparto, r => r.Area == area?.Trim().ToLowerInvariant()).Tema;

    /// <summary>Herramientas que se envían. Con un saludo o un cierre no hace falta ninguna.</summary>
    /// <param name="cortesia">Solo saluda, agradece o se despide.</param>
    public static HashSet<string> Herramientas(TemaIa temas, bool cortesia)
    {
        if (cortesia && temas == TemaIa.Ninguno) return [];
        var nombres = new HashSet<string> { Modulo, AbrirArea, AsistenteIaToolsService.SinHerramienta };
        if ((temas & ~TemaIa.Sistema) == TemaIa.Ninguno) nombres.UnionWith(Generales);
        foreach (var (tema, _, herramientas) in Reparto)
            if (temas.HasFlag(tema)) nombres.UnionWith(herramientas);
        return nombres;
    }

    // Todas se comparan con el texto sin tildes ni mayúsculas.

    [GeneratedRegex(@"\b(?:donde|pantallas?|bot(?:on|ones)|modulos?|menus?|configur\w*|factur\w*|sri|comprobantes?|notas? de (?:credito|debito)|guias? de remision|retencion\w*|liquidacion\w*|proformas?|permisos?|rol(?:es)?|usuarios?|contrasenas?|claves?|tutorial\w*|reportes?|contab\w*|contador\w*|asientos?|cajas?|arqueo|compras?|proveedor\w*|bodegas?|kardex|jaulas?|consultorios?|salas?|plan(?:es)?|suscripci\w*|soporte|tickets?|recordatorio\w*|correos?|firma\w*|certificados?|app|aplicacion|sistema|programa|e-?forvets|e-?forpets|bitacora|sucursal(?:es)?|perfil|imprim\w*|descarg\w*|export\w*|pdf|excel|caduc\w*|vencimiento|lotes?|ingres(?:o|ar) stock|transfer\w*|mermas?|exame?n\w*|laboratorio|imagenologia|ecograf\w*|rayos|encuentro|aparece|no me (?:deja|sale|carga)|no puedo|sirve (?:para )?(?:el|la|este|esta) (?:boton|pantalla|opcion)|opcion(?:es)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexSistema();

    // "¿Cómo anulo una factura?", "dónde veo los reportes": pide que le expliquen cómo se hace. "¿Cómo está Luna?", "¿cómo se llama el
    // dueño?" y "¿dónde está Bruno?" preguntan por un dato.
    [GeneratedRegex(@"^\W*(?:(?:hola|buenas|buenos dias|oye|y|pero|disculpa|una pregunta|una consulta|por favor|porfa|ayuda|ayudame|dime|explicame|ensename|quiero saber|quisiera saber|necesito saber|no se)\W+)*(?:en este sistema\W+)?(?:(?:por|desde|a)\s+)?(?:"
        + @"(?:como|(?:en )?que (?:pantalla|parte|modulo|menu|opcion|seccion))\s+(?>(?:(?:lo|la|los|las|le|les|me|se|te|yo|es que)\s+)*)(?!(?:esta|estan|estas|estuvo|va|van|vas|sigue|siguen|fue|fueron|quedo|quedaron|salio|salieron|amanecio|anda|andan|evolucion\w*|llama\w*|siente\w*|encuentra\w*|es|son|era|eran|eres|ha|han|paso la noche|influye|afecta|actua|cura\w*|dije|dijo|comente|mencione)\b)(?:tengo que|hay que|doy|\w*(?:o|ar|er|ir|a|e|an|en|ia))\b"
        + @"|donde\s+(?>(?:(?:lo|la|los|las|le|les|me|se|yo)\s+)*)(?:(?:esta|estan|queda|quedan|encuentro|consigo|hay|sale|salen|aparece\w*)\s+(?=(?:el|la|los|las|un|una|mis?|sus?|tutorial\w*)\s+(?!(?:pacientes?|mascotas?|perr\w+|gat\w+|medic\w+|doctor\w*|dr|dra)\b))|(?!(?:esta|estan|queda|quedan|vive|viven|atiende\w*|trabaja\w*)\b)\w*(?:o|ar|er|ir|a|e|an|en|ia)\b)"
        + @"|(?:para que (?:me )?(?:sirve|es)|que (?:hace|es|significa)|que funcionalidad (?:\w+ ){0,5}tiene|que funcionalidad o para que me sirve)\s+(?:el|la|los|las|un|una|este|esta|ese|esa)\s+(?:boton|pantalla|modulo|menu|opcion|icono|campo|seccion|estado|app)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex RegexComoSeHace();

    [GeneratedRegex(@"\b(?:dosis|dosific\w*|farmacos?|antibiot\w*|antiinflam\w*|analges\w*|antiparasit\w*|antifung\w*|antimicot\w*|antiviral\w*|antiemet\w*|antihistam\w*|corticoid\w*|corticoster\w*|sedant\w*|sedar\w*|sedacion|tranquiliz\w*|trat(?:o|ar|arl[oa]|amientos?|arse)|enfermedad\w*|sintomas?|signos clinicos|diagnosticos? diferencial\w*|diferencial\w*|pronostic\w*|protocolos? (?:de|para)|terap\w*|toxic\w*|intoxic\w*|envenen\w*|veneno\w*|contraindic\w*|efectos? (?:secundarios?|adversos?)|interaccion\w*|parvo\w*|moquillo|distemper|leptospi\w*|erlich\w*|ehrlich\w*|giardi\w*|coccidi\w*|toxoplasm\w*|rabia|leucemia|panleucopenia|calicivirus|rinotraqueitis|vomit\w*|diarrea\w*|fiebre|convuls\w*|epilep\w*|tos|otitis|dermat\w*|sarna|pulgas?|garrapat\w*|acaros?|infecc\w*|infect\w*|fractur\w*|herid\w*|anemi\w*|renal(?:es)?|hepat\w*|diabet\w*|cancer|tumor\w*|absces\w*|gastr\w*|pancreat\w*|neumon\w*|fluidoterapia|sueros?|deshidrat\w*|gestacion|gestante|pren(?:ad|ez)\w*|lactan\w*|\d+\s*mg\s*/\s*kg|(?:le|lo|la) (?:doy|receto|pongo|aplico|administro|mando)|(?:puedo|se puede|puede|es bueno|es seguro|conviene) (?:dar|darle|usar|administrar|combinar|mezclar|recetar|tomar|comer)|(?:darle|ponerle|recetarle|aplicarle|administrarle)|que (?:le )?(?:doy|receto|recomiend\w*)|vacunas? (?:obligator\w*|necesita\w*|para|de un|a los)|calendario de vacun\w*|cuando (?:se )?vacun\w*|que es (?:el|la) (?!orden|cita|boton|pantalla|modulo|precio|stock)\w+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexClinica();

    // "¿A qué edad se castra una gata?", "temperatura normal de un gato", "cojea de la pata derecha": no nombran una enfermedad ni un fármaco.
    [GeneratedRegex(@"\b(?:(?:a (?:que|los cuantos) (?:edad|meses|semanas|anos)|desde que edad|cada cuant\w*|cuant[oa]s (?:veces|refuerzos|dosis)|cuando (?:se|hay que|toca|conviene|puedo|debo))\b.{0,30}\b(?:castra|esteriliza|vacuna|revacuna|desparasita|opera|bana|refuerza|desteta)(?:n|r|rl[oa]s?)?"
        + @"|(?:valor(?:es)?|rangos?|temperatura|frecuencia|presion|pulso|glucosa|peso|niveles) (?:de referencia|normal(?:es)?)|normal(?:es)? (?:de|en|para) (?:un|una|los|las|el|la|perr\w+|gat\w+)|creatinina|hematocrito|bilirrubina|transaminasas?|leucocit\w*|plaquetas|hemograma"
        + @"|coje(?:a|ando|ra)s?|coj[oa]|decaid[oa]|letarg\w*|jade[oa]\w*|estornud\w*|picazon|rasc[ao]\w*|sangr[ao]\w*|inflam\w*|hinchad[oa]|temblor\w*|tiembla|ictericia|icteric[oa]|mocos?|legan\w*|cuant[oa] (?:tiempo )?dura (?:la|el) (?:celo|gestacion|prenez|embarazo|anestesia|recuperacion|postoperatorio)"
        + @"|no (?:quiere )?(?:come|comer|orina|orinar|defeca|defecar|camina|caminar|respira bien|toma agua|tomar agua|reacciona|para de)|que (?:le |se le )?(?:hago|doy|pongo|mando|receto|aplico) (?:si|a|cuando|para)|que le (?:hago|puedo (?:dar|hacer|poner))|(?:que|cual) (?:puede|podria|sera?) (?:ser|tener|estar)|diagnostico probable|como (?:lo |la )?(?:trato|curo|manejo|estabilizo)|primeros auxilios|emergencia|rcp)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCasoClinico();

    // Por cómo termina el nombre: reconoce también los que no están en la tabla de dosis, como el ibuprofeno.
    [GeneratedRegex(@"\b(?:\w{2,}(?:cilina|ciclina|micina|floxacin[oa]?|conazol|nidazol|bendazol|prazol|mectina|oxicam|profeno|coxib|metasona|nisona|nisolona|caina|sartan|tidina|setron|zepam|zolam|barbital|semida|tiazida|dipino|triptilina|oxetina|parina)|cef(?:alexina|triaxona|azolina|ovecina|uroxima|ixima)|sulfa\w{4,}|enalapril|benazepril|aspirina|paracetamol|acetaminofen\w*|naproxeno|diclofenaco|ketorolaco|tramadol|metamizol|dipirona|metoclopramida|ketamina|xilacina|propofol|acepromacina|atropina|adrenalina|epinefrina|insulina|morfina|fentanil\w*|gabapentina|permetrina|fipronil|fluralaner|afoxolaner|oclacitinib|ciclosporina|carbon activado)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNombreFarmaco();

    [GeneratedRegex(@"\b(?:pacientes?|mascotas?|perr(?:it)?[oa]s?|gat(?:it)?[oa]s?|tutor(?:a|es|as)?|duen[oa]s?|propietari\w*|clientes?|nhcl|histor\w*|expedientes?|fichas?|alergi\w*|vacun\w*|desparasit\w*|pes[ao](?:ba)?|edad|raza|recet\w*|mandaron|(?:le|les|se le) (?:mand|di|dio|aplic|hic|pus)\w*|diagnostic\w*|antecedent\w*|esteriliz\w*|castrad\w*|operad\w*|operaron|temperatura|hospitaliz\w*|exame?n\w*|laboratorio|ecograf\w*|radiograf\w*|resultados?|evoluci\w*|ultima (?:consulta|vez|atencion|visita)|vez pasada|resum\w*|fallec\w*|murio|vinier?on|vino|patients?|pets?|(?:esta|este|del|al) (?:paciente|animal|caso))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexPacientes();

    [GeneratedRegex(@"\b(?:ord[e]?n(?:es)?|triaje|en espera|recepcion|pendientes?|atencion(?:es)?|atendi\w*|activas|hospitaliz\w*|internad\w*|ingresad\w*|turnos?|orders?|registre)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexOrdenes();

    [GeneratedRegex(@"\bord[e]?n\D{0,14}\d|#\s?\d{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex RegexNumeroOrden();

    [GeneratedRegex(@"\b(?:citas?|agend\w*|reagend\w*|reprogram\w*|turnos?|horarios?|disponib\w*|horas? (?:libres?|hay|tiene\w*)|consultas? (?:para|el|manana|hoy|de hoy|con)|(?:una|otra|la) consulta|medic[oa]s?|doctor(?:a|es|as)?|especialistas?|cardiolog\w*|dermatolog\w*|traumatolog\w*|oftalmolog\w*|quien(?:es)? (?:atiende\w*|esta\w*|trabaja\w*)|atienden?|control(?:es)?|chequeo|bloqueos?|appointments?|schedule|book)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCitas();

    [GeneratedRegex(@"\b(?:cirug\w*|cirujan\w*|quirof\w*|quirurg\w*|oper(?:ar\w*|ad\w*|a|en|emos|o|aron|acion(?:es)?)(?! (?:de|del) (?:inventario|caja))|castr\w*|esteriliz\w*|extirp\w*|amput\w*|\w{3,}(?:ectomia|otomia|ostomia)s?|ayudante|anestesiolog\w*|circulante|surger\w*|sacar(?:le|l[oa]) (?:el|la|los|las|un|una)|quitar(?:le) (?:el|la|los|las|un|una))\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCirugias();

    [GeneratedRegex(@"\b(?:precios?|cuest\w*|cuanto (?:vale|valen|sale|salen|cobr\w*|es|esta)|en cuanto (?:esta|sale)\w*|a como|costos?|tarifas?|cobr\w*|valor (?:de|del)|stock|existencias?|quedan?|tenemos|tienen|productos?|servicios?|catalogo|inventarios?|categorias?|insumos?|medicamentos?|medicinas?|farmacia|iva|agotad\w*|dolares|usd|unidades|presentacion|hay (?!cit|orden|medic|paciente|turno|cirug|que\b|algo\b)\w{4,})\b|\$", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCatalogo();

    [GeneratedRegex(@"\b(?:cre(?:a|ar|ame|arl[oa]|e)|agreg\w*|anad\w*|registr(?:a|ar|ame)|edit\w*|cambi\w*|modific\w*|actualic\w*|actualiz\w*|corr[ei]g\w*|sub(?:e|ir|ele)|baj(?:a|ar|ale)|pon(?:er|le|lo|la)?|elimin\w*|borr\w*|quit(?:a|ar|al[oa]|arl[oa])|desactiv\w*|(?:re)?activ(?:a|ar|al[oa]|arl[oa]|ame|e|el[oa])|habilit\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCambia();

    [GeneratedRegex(@"\b(?:cambi\w*|modific\w*|corr[ei]g\w*|edit\w*|elimin\w*|borr\w*|quit(?:a|ar|al[oa]|arl[oa])|cancel\w*|anul\w*|muev\w*|mover\w*|pas(?:a|ar)l[oa]|pas[ae] (?:la|el)|program\w*|adelant\w*|posterg\w*|aplaz\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexCambiaCita();

    [GeneratedRegex(@"\b(?:hoy|manana|ayer|lunes|martes|miercoles|jueves|viernes|sabado|domingo|semana|tarde|mediodia|a las? \d{1,2}|\d{1,2}:\d{2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexFecha();

    [GeneratedRegex(@"\b(?:peluquer\w*|grooming|groomer|spa|banos?|banar\w*|banaron|cort(?:e|ar\w*|es) (?:de |el |las )?(?:pelo|unas)|masajes?|paquetes? completos?|deslanad\w*|desenred\w*|cepillado(?! dental)|perfume|petshop|pet shop|tienda|pedidos?|publicad\w*|publicar|pel-?\s?\d+|pc-?\s?\d+|pet-?\s?\d+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexTienda();

    [GeneratedRegex(@"(?<!\b(?:dosis|fiebre|presion|temperatura|glucosa|muy|mas|tan) )\baltas?\b|\b(?:epicrisis|egreso|indicaciones|para la casa|en (?:la )?casa|borrador|que le digo al duen\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexAlta();

    // Lo que se pide largo a propósito: el resto se contesta en una a tres frases.
    [GeneratedRegex(@"\b(?:resum\w*|resumen|historial(?:es)?|expedientes?|analiz\w*|analisis|detall\w*|a detalle|explica\w*|paso a paso|complet[oa]s?|todo (?:lo|el|sobre)|mas (?:largo|informacion|info)|amplia\w*|profundiz\w*|desarroll\w*|informe|reporte|borrador|epicrisis|protocolo|tabla|continua|sigue|redact\w*)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RegexExtensa();

    public static bool PideComoSeHace(string pregunta) =>
        AsistenteIaKnowledgeCatalog.Normalizar(pregunta) is var t && (RegexComoSeHace().IsMatch(t) || RegexComoSeHace().IsMatch(UltimaPregunta(t))) && !RegexNumeroOrden().IsMatch(t); // "¿Dónde está la orden 53526?"

    /// <summary>De "Con un usuario médico: ¿cómo creo un rol?", "¿cómo creo un rol?". Si no hay nada antes, el texto entero.</summary>
    public static string UltimaPregunta(string pregunta)
    {
        const int minimoPalabras = 3;
        int desde = Math.Max(pregunta.LastIndexOf('¿'), pregunta.LastIndexOf(": ", StringComparison.Ordinal) + 1);
        return desde > 0 && pregunta[desde..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= minimoPalabras ? pregunta[desde..].Trim() : pregunta;
    }

    /// <summary>Da el número de una orden.</summary>
    public static bool NombraOrden(string pregunta) => RegexNumeroOrden().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(pregunta));

    /// <summary>Nombra un medicamento. No dice si pregunta por su uso o por su precio.</summary>
    public static bool NombraFarmaco(string pregunta) => RegexNombreFarmaco().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(pregunta));

    public static bool PideExtenso(string pregunta) => RegexExtensa().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(pregunta));

    /// <summary>Temas que nombra el texto, sin mirar la conversación.</summary>
    public static TemaIa Detectar(string pregunta)
    {
        var t = AsistenteIaKnowledgeCatalog.Normalizar(pregunta);
        var temas = TemaIa.Ninguno;
        void Si(bool coincide, TemaIa tema) { if (coincide) temas |= tema; }

        Si(RegexSistema().IsMatch(t) || PideComoSeHace(pregunta), TemaIa.Sistema);
        Si(RegexClinica().IsMatch(t) || RegexCasoClinico().IsMatch(t), TemaIa.Clinica);
        Si(RegexPacientes().IsMatch(t) || RegexNumeroOrden().IsMatch(t), TemaIa.Pacientes);
        Si(RegexOrdenes().IsMatch(t) || RegexNumeroOrden().IsMatch(t), TemaIa.Ordenes);
        Si(RegexCitas().IsMatch(t), TemaIa.Citas);
        Si(RegexCirugias().IsMatch(t), TemaIa.Cirugias);
        Si(RegexCatalogo().IsMatch(t), TemaIa.Catalogo);
        Si(RegexTienda().IsMatch(t), TemaIa.Tienda);
        Si(RegexAlta().IsMatch(t), TemaIa.Alta);

        // "Agenda" y "cancela" ya son de citas. "Cambia la gasa a $5" y "cámbialo al martes" se distinguen por lo que nombran.
        bool otraCosa = (temas & (TemaIa.Citas | TemaIa.Cirugias | TemaIa.Pacientes | TemaIa.Ordenes | TemaIa.Tienda)) != 0;
        Si(RegexCambia().IsMatch(t) && (temas.HasFlag(TemaIa.Catalogo) || !otraCosa), TemaIa.CambiarCatalogo);
        Si(RegexCambiaCita().IsMatch(t) && !temas.HasFlag(TemaIa.Catalogo), TemaIa.Citas);
        Si(RegexFecha().IsMatch(t) && (temas & ~TemaIa.Sistema) == TemaIa.Ninguno, TemaIa.Citas | TemaIa.Ordenes);
        return temas;
    }
}
