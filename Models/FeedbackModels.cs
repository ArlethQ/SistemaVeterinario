namespace HosvetKardex.Web.Models;

public sealed class FeedbackContextoUsuarioDto
{
    public int IdEmpresa { get; set; }
    public string NombreEmpresa { get; set; } = string.Empty;
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdUsuario { get; set; }
    public string UsuarioLogin { get; set; } = string.Empty;
    public string UsuarioNombre { get; set; } = string.Empty;
    public string UsuarioRol { get; set; } = string.Empty;
    public string? UsuarioCorreo { get; set; }
}

public sealed class FeedbackCrearRequest
{
    public string Categoria { get; set; } = "SUGERENCIA";
    public string Prioridad { get; set; } = "NORMAL";
    public string? ModuloRelacionado { get; set; }
    public string Asunto { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
}

public sealed class FeedbackItemDto
{
    public int IdFeedback { get; set; }
    public int IdEmpresa { get; set; }
    public string NombreEmpresa { get; set; } = string.Empty;
    public int IdLocalidad { get; set; }
    public string NombreSucursal { get; set; } = string.Empty;
    public int IdUsuario { get; set; }
    public string UsuarioLogin { get; set; } = string.Empty;
    public string UsuarioNombre { get; set; } = string.Empty;
    public string UsuarioRol { get; set; } = string.Empty;
    public string? UsuarioCorreo { get; set; }
    public string Categoria { get; set; } = "SUGERENCIA";
    public string Prioridad { get; set; } = "NORMAL";
    public string? ModuloRelacionado { get; set; }
    public string Asunto { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    public string Estado { get; set; } = "NUEVO";
    public string? NotaSuperadmin { get; set; }
    public int? IdSuperadminAtendio { get; set; }
    public string? NombreSuperadminAtendio { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaActualizacion { get; set; }
    public DateTime? FechaAtencion { get; set; }
}

public sealed class FeedbackFiltroSuperadminDto
{
    public int? IdEmpresa { get; set; }
    public string? Estado { get; set; }
    public string? Categoria { get; set; }
    public string? Busqueda { get; set; }
}

public sealed class FeedbackEmpresaFiltroDto
{
    public int IdEmpresa { get; set; }
    public string Nombre { get; set; } = string.Empty;
}

public sealed class FeedbackBandejaSuperadminDto
{
    public int Total { get; set; }
    public int Nuevos { get; set; }
    public int EnRevision { get; set; }
    public int Resueltos { get; set; }
    public int Descartados { get; set; }
    public List<FeedbackItemDto> Items { get; set; } = [];
}

public sealed record FeedbackResultadoDto(bool Exito, string Mensaje, int? IdFeedback = null);
