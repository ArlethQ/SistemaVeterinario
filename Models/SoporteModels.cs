namespace HosvetKardex.Web.Models;

public sealed class SoporteConfigDto
{
    public string WhatsappNumero { get; set; } = "593958617913";
    public string CorreoSoporte { get; set; } = "soporte@numericasoftware.com";
    public string HorarioAtencion { get; set; } = "Lunes a Viernes 09:00 - 18:00";
    public bool NotificarPorCorreo { get; set; } = true;
}

public sealed class SoporteContextoAdminDto
{
    public int IdEmpresa { get; set; }
    public string NombreEmpresa { get; set; } = string.Empty;
    public string? PlanEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdUsuario { get; set; }
    public string UsuarioLogin { get; set; } = string.Empty;
    public string UsuarioNombre { get; set; } = string.Empty;
    public string? UsuarioCorreo { get; set; }
    public string? UsuarioTelefono { get; set; }
}

public sealed class SoporteAdjuntoUploadDto
{
    public string NombreArchivo { get; set; } = string.Empty;
    public byte[] Contenido { get; set; } = [];
}

public sealed class SoporteAdjuntoMetaDto
{
    public int IdAdjunto { get; set; }
    public int IdTicket { get; set; }
    public int IdMensaje { get; set; }
    public string NombreArchivo { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public int TamanoBytes { get; set; }
    public bool EsImagen => MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}

public sealed class SoporteAdjuntoArchivoDto
{
    public string NombreArchivo { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public byte[] Contenido { get; set; } = [];
}

public sealed class SoporteCrearTicketRequest
{
    public string Categoria { get; set; } = "ERROR";
    public string Prioridad { get; set; } = "NORMAL";
    public string? ModuloRelacionado { get; set; }
    public string Asunto { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    public List<SoporteAdjuntoUploadDto> Adjuntos { get; set; } = [];
}

public sealed class SoporteTicketResumenDto
{
    public int IdTicket { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public int IdEmpresa { get; set; }
    public string NombreEmpresa { get; set; } = string.Empty;
    public string? PlanEmpresa { get; set; }
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdUsuarioCreador { get; set; }
    public string UsuarioLogin { get; set; } = string.Empty;
    public string UsuarioNombre { get; set; } = string.Empty;
    public string? UsuarioCorreo { get; set; }
    public string? UsuarioTelefono { get; set; }
    public string Categoria { get; set; } = "ERROR";
    public string Prioridad { get; set; } = "NORMAL";
    public string? ModuloRelacionado { get; set; }
    public string Asunto { get; set; } = string.Empty;
    public string Estado { get; set; } = "ABIERTO";
    public int? IdSuperadminAsignado { get; set; }
    public string? NombreSuperadminAsignado { get; set; }
    public bool SinLeerSuperadmin { get; set; }
    public bool SinLeerCliente { get; set; }
    public string? UltimoMensajeResumen { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime FechaUltimoMensaje { get; set; }
    public DateTime? FechaCierre { get; set; }
    public int TotalMensajes { get; set; }
    public bool EsCreadorActual { get; set; }
}

public sealed class SoporteMensajeDto
{
    public int IdMensaje { get; set; }
    public int IdTicket { get; set; }
    public bool EsSuperadmin { get; set; }
    public bool EsNotaInterna { get; set; }
    public int IdAutor { get; set; }
    public string AutorNombre { get; set; } = string.Empty;
    public string AutorLogin { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
    public List<SoporteAdjuntoMetaDto> Adjuntos { get; set; } = [];
}

public sealed class SoporteTicketDetalleDto
{
    public SoporteTicketResumenDto Ticket { get; set; } = new();
    public List<SoporteMensajeDto> Mensajes { get; set; } = [];
}

public sealed class SoporteFiltroSuperadminDto
{
    public int? IdEmpresa { get; set; }
    public string? Estado { get; set; }
    public string? Prioridad { get; set; }
    public bool SoloSinLeer { get; set; }
    public string? Busqueda { get; set; }
}

public sealed class SoporteEmpresaFiltroDto
{
    public int IdEmpresa { get; set; }
    public string Nombre { get; set; } = string.Empty;
}

public sealed class SoporteBandejaSuperadminDto
{
    public int Total { get; set; }
    public int Abiertos { get; set; }
    public int Urgentes { get; set; }
    public int SinLeer { get; set; }
    public int Resueltos { get; set; }
    public List<SoporteTicketResumenDto> Items { get; set; } = [];
}

public sealed record SoporteResultadoDto(bool Exito, string Mensaje, int? IdTicket = null, string? Codigo = null);
