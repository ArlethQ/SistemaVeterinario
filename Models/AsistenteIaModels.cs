namespace HosvetKardex.Web.Models;

public sealed class OpenAiOptions
{
    public const string SectionName = "OpenAI";

    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.openai.com/v1/";
    public string DefaultModel { get; set; } = "gpt-4o-mini";
    public string ComplexModel { get; set; } = "gpt-4o";
    public int MaxTokensPerResponse { get; set; } = 900;
    public int MaxMessagesInContext { get; set; } = 16;
    public int DailyLimitPerCompany { get; set; } = 300;
    public bool Enabled { get; set; } = true;
}

public sealed class EnlaceNavegacionIaDto
{
    public string Titulo { get; set; } = string.Empty;
    public string NombreModulo { get; set; } = string.Empty;
    public string Ruta { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    /// <summary>Subtítulo corto visible en el botón (ej. "Caninos · NHCL 15900").</summary>
    public string Detalle { get; set; } = string.Empty;
    public string Icono { get; set; } = "bi-arrow-right-circle";
}

public sealed class CampoAccionIaDto
{
    public string Etiqueta { get; set; } = string.Empty;
    public string Valor { get; set; } = string.Empty;
}

public sealed class AccionPendienteIaDto
{
    public long IdMensaje { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public string Titulo { get; set; } = string.Empty;
    public string Resumen { get; set; } = string.Empty;
    public List<CampoAccionIaDto> Campos { get; set; } = [];
    public string PayloadJson { get; set; } = string.Empty;
    public string Estado { get; set; } = "PENDIENTE"; // PENDIENTE | PROCESANDO | CONFIRMADA | CANCELADA | REEMPLAZADA | ERROR
    /// <summary>Identifica qué se va a cambiar. Una tarjeta nueva con la misma clave reemplaza a la anterior sin confirmar.</summary>
    public string Clave { get; set; } = string.Empty;
    /// <summary>Botones del mensaje, para que sigan ahí al recargar la página.</summary>
    public List<EnlaceNavegacionIaDto> Enlaces { get; set; } = [];
}

public sealed class ResultadoAccionIaDto
{
    public bool Exito { get; set; }
    public string Mensaje { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public EnlaceNavegacionIaDto? Enlace { get; set; }
}

public sealed class MensajeChatIaDto
{
    public long IdMensaje { get; set; }
    public long IdConversacion { get; set; }
    public string Rol { get; set; } = "assistant"; // user | assistant
    public string Contenido { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
    public string? Modelo { get; set; }
    public List<EnlaceNavegacionIaDto> Enlaces { get; set; } = [];
    public AccionPendienteIaDto? AccionPendiente { get; set; }
    /// <summary>Quién aprobó las dosis del mensaje y de dónde salen. Null si no da ninguna de las aprobadas.</summary>
    public string? DosisAprobada { get; set; }
    public bool EsError { get; set; }
}

public sealed class ConversacionIaActualDto
{
    public long IdConversacion { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public List<MensajeChatIaDto> Mensajes { get; set; } = [];
    public int CuotaRestanteHoy { get; set; }
    public bool AsistenteHabilitado { get; set; } = true;
}

public sealed class RespuestaAsistenteIaDto
{
    public bool Exito { get; set; }
    public long IdConversacion { get; set; }
    public long IdMensaje { get; set; }
    public string Respuesta { get; set; } = string.Empty;
    public List<EnlaceNavegacionIaDto> Enlaces { get; set; } = [];
    public AccionPendienteIaDto? AccionPendiente { get; set; }
    /// <inheritdoc cref="MensajeChatIaDto.DosisAprobada"/>
    public string? DosisAprobada { get; set; }
    public string? MensajeError { get; set; }
    public int CuotaRestanteHoy { get; set; }
}
