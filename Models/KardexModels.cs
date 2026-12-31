using System.ComponentModel.DataAnnotations;

namespace HosvetKardex.Web.Models;

internal static class RotulosPersonal
{
    internal static string Normalizar(string texto) => texto.Trim().ToUpperInvariant() switch
    {
        "ENFERMERO" or "ENFERMERA" or "ENFERMEROS" or "ENFERMERAS" or "ENFERMERO/A" or "ENFERMERA/O"
            or "ENFERMERÍA" or "ENFERMERIA" or "AUXILIAR" or "ATENCIÓN AUXILIAR" => "Auxiliares",
        _ => texto
    };
}

public class UsuarioModel
{
    public bool EsSuperadministrador { get; set; }
    public string? ClaveSegura { get; set; }
    public bool TienePermisosIndividuales { get; set; }
    public int UserNumero { get; set; }
    public string UserLogin { get; set; } = string.Empty;
    public string UserClave { get; set; } = string.Empty;
    public string UserNombre { get; set; } = string.Empty;
    public string UserIniciales { get; set; } = string.Empty;
    public int UserTipoUserNumero { get; set; }
    public int UserEspNumero { get; set; }
    public string UserEstado { get; set; } = "A";
    public DateTime? UserFechaCambio { get; set; }
    public string? UserObservaciones { get; set; }
}

public class MenuItemModel
{
    public int Id { get; set; }
    public string SecNuevoMenu { get; set; } = string.Empty;
    private string _descripcion = string.Empty;
    public string Descripcion { get => RotulosPersonal.Normalizar(_descripcion); set => _descripcion = value; }
    public string? PadreNuevoMenu { get; set; }
    public bool Habilitado { get; set; }
    public int OrdenMenu { get; set; }
    public bool OrganizacionPersonalizada { get; set; }
    public string? Url { get; set; }
    public string? Icono { get; set; }
    public List<MenuItemModel> Children { get; set; } = [];
}

public class MenuPlantillaModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Descripcion { get; set; }
    public string ItemsJson { get; set; } = "[]";
    public bool EsActiva { get; set; }
    public bool EsPredeterminada { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime FechaActualizacion { get; set; }
}

public class MenuIconoEmpresaModel
{
    public int Id { get; set; }
    public int IdEmpresa { get; set; }
    public string Etiqueta { get; set; } = string.Empty;
    public string Tipo { get; set; } = "bi"; // "bi" o "img"
    public string Valor { get; set; } = string.Empty; // "bi-..." o "data:image/png;base64,..."
    public DateTime FechaCreacion { get; set; }
}

public class RolUsuarioModel
{
    public int Id { get; set; }
    public int? IdEmpresa { get; set; }
    private string _descripcion = string.Empty;
    public string Descripcion { get => RotulosPersonal.Normalizar(_descripcion); set => _descripcion = value; }
    public bool EsCajero => !string.IsNullOrWhiteSpace(Descripcion) && (Descripcion.Contains("Cajer", StringComparison.OrdinalIgnoreCase) || Descripcion.Trim().Equals("Caja", StringComparison.OrdinalIgnoreCase));
    public bool EsContador => Id == 14 || (!string.IsNullOrWhiteSpace(Descripcion) && Descripcion.Contains("Contador", StringComparison.OrdinalIgnoreCase));
    public bool EsRecepcionista => Id == 12 || (!string.IsNullOrWhiteSpace(Descripcion) && Descripcion.Contains("Recep", StringComparison.OrdinalIgnoreCase));
    public bool EsPeluquero => Id == 15 || (!string.IsNullOrWhiteSpace(Descripcion) && (Descripcion.Contains("Peluquer", StringComparison.OrdinalIgnoreCase) || Descripcion.Contains("Groom", StringComparison.OrdinalIgnoreCase)));
    public bool EsPredeterminado => Id is 1 or 2 or 4 or 11 or 12 or 14 or 15 || (IdEmpresa is null &&
        (EsCajero || EsContador || EsRecepcionista || EsPeluquero || Descripcion.Contains("Auxiliar", StringComparison.OrdinalIgnoreCase) ||
         Descripcion.Contains("Enfermer", StringComparison.OrdinalIgnoreCase)));
}

public class UsuarioAdministracionModel
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public string Iniciales { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Celular { get; set; } = string.Empty;
    public string Convencional { get; set; } = string.Empty;
    public string Cedula { get; set; } = string.Empty;
    public int RolId { get; set; } = 2;
    public int EspecialidadId { get; set; } = 1;
    public string Especialidad { get; set; } = string.Empty;
    public string TipoMedico { get; set; } = "P";
    public string Observaciones { get; set; } = string.Empty;
    public List<int> LocalidadesIds { get; set; } = [];
    public List<int> EspecialidadesIds { get; set; } = [];
    public string Estado { get; set; } = "A";
}

public class PacienteHeaderDto
{
    public int Nhcl { get; set; }
    public int OrdenAtencionId { get; set; }
    public string PacienteNombre { get; set; } = string.Empty;
    public string ClienteNombre { get; set; } = string.Empty;
    public string ClienteTelefono { get; set; } = string.Empty;
    public string ClienteEmail { get; set; } = string.Empty;
    public string EmpresaEmisora { get; set; } = string.Empty;
    public string SucursalEmisora { get; set; } = string.Empty;
    public string TelefonoEmisor { get; set; } = string.Empty;
    public string ClienteCedula { get; set; } = string.Empty;
    public int ClienteCodigo { get; set; }
    public string Sexo { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Origen { get; set; } = "Doméstico";
    public DateTime? FechaNacimiento { get; set; }
    public int EdadAnios { get; set; }
    public int EdadMeses { get; set; }
    public int Anios => EdadAnios;
    public int Meses => EdadMeses;
    public string EdadTexto => $"{EdadAnios}a {EdadMeses}m";
    public string Raza { get; set; } = "Mestizo";
    public string PropietarioNombre => ClienteNombre;
    public string TipoOrigen => Origen;
    public string MedicoResponsable { get; set; } = string.Empty;
    public string MedicoCedula { get; set; } = string.Empty;
    public string MedicoEspecialidad { get; set; } = string.Empty;
    public string MedicoTelefono { get; set; } = string.Empty;
    public string MedicoEmail { get; set; } = string.Empty;
    public string MedicoObservaciones { get; set; } = string.Empty;
    public string Cierre { get; set; } = "N";
    public bool Fallecido { get; set; }
    public DateTime? FechaFallecido { get; set; }
    public int? MotivoFallece { get; set; }
}

public class ViaAdministracionDto
{
    public int Id { get; set; }
    public string Via { get; set; } = string.Empty;
}

public class FuncionEnfermeriaDto
{
    public int TipUserNumero { get; set; }
    public string TipUserDescripcion { get; set; } = string.Empty;
}

public class FuncionarioDto
{
    public bool EsExterno { get; set; }
    public int UserNumero { get; set; }
    public string UserNombre { get; set; } = string.Empty;
    public string UserIniciales { get; set; } = string.Empty;
}

public class FarmacoStockDto
{
    public string Id { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string TaxGroupCode { get; set; } = string.Empty;
    public decimal Inventory { get; set; }
    public decimal Available { get; set; }
    public decimal ReservadoEnOrden { get; set; }
    public decimal DisponibleParaOrden => ReservadoEnOrden > 0m
        ? Math.Min(Inventory > 0m ? Inventory : Available + ReservadoEnOrden, Available + ReservadoEnOrden)
        : Available;
    public decimal UnitPrice { get; set; }
    public string BaseUnitOfMeasureCode { get; set; } = string.Empty;
    public decimal FactorConversion { get; set; } = 1m;
    public string Location { get; set; } = string.Empty;
    public bool ManejaInventario { get; set; } = true;
}

public class KardexRegistroInputModel
{
    [Required(ErrorMessage = "Debe seleccionar un producto del catálogo.")]
    public string CodigoProd { get; set; } = string.Empty;

    [Required(ErrorMessage = "La descripción del producto es obligatoria.")]
    public string ProdDescripcion { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ingrese las indicaciones o frecuencia.")]
    public string IndicacionesProd { get; set; } = string.Empty;

    [Range(0.01, 1000, ErrorMessage = "La cantidad debe ser mayor a 0.")]
    public decimal CantProd { get; set; } = 1;

    [Required(ErrorMessage = "Seleccione la vía de administración.")]
    public string Via { get; set; } = string.Empty;

    [Required(ErrorMessage = "Seleccione la fecha de administración.")]
    public DateTime Fecha { get; set; } = DateTime.Today;

    [Required(ErrorMessage = "Seleccione la hora de administración.")]
    public TimeOnly Hora { get; set; } = TimeOnly.FromDateTime(DateTime.Now);

    [Range(1, int.MaxValue, ErrorMessage = "Seleccione el funcionario responsable.")]
    public int FuncionarioId { get; set; }

    [Required(ErrorMessage = "Seleccione la función o cargo.")]
    public string Funcion { get; set; } = string.Empty;

    public decimal PrecioProd { get; set; }
    public decimal StockDisponible { get; set; }
    public string Iva { get; set; } = string.Empty;
    public string IdDinamics { get; set; } = string.Empty;
    public string UnidadMedida { get; set; } = string.Empty;
    public string Bodega { get; set; } = string.Empty;
    public string Tipo { get; set; } = "FARMACO";
}

public class ProductoUtilizadoDto
{
    public int Id { get; set; }
    public int Orden { get; set; }
    public int Nhcl { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Producto { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal Precio { get; set; }
    public string Indicaciones { get; set; } = string.Empty;
    public string Via { get; set; } = string.Empty;
    public string Fecha { get; set; } = string.Empty;
    public DateTime FechaRaw { get; set; }
    public string Hora { get; set; } = string.Empty;
    public string Iniciales { get; set; } = string.Empty;
    public string Funcion { get; set; } = string.Empty;
    public string Funcionario { get; set; } = string.Empty;
    public string Bodega { get; set; } = string.Empty;
}

public class HoraInicialesFuncionDto
{
    public string Hora { get; set; } = string.Empty;
    public string Iniciales { get; set; } = string.Empty;
    public string Funcion { get; set; } = string.Empty;
    public bool EsTurnoNocturno { get; set; }
}

public class KardexSabanaItemDto
{
    public int NumeroFila { get; set; }
    public string IdProd { get; set; } = string.Empty;
    public string DescripcionCompleta { get; set; } = string.Empty;
    public string NombreProducto { get; set; } = string.Empty;
    public string Via { get; set; } = string.Empty;
    public string Indicacion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public DateTime FechaInicio { get; set; }
    public List<DateTime> FechasColumnas { get; set; } = [];
    public List<List<HoraInicialesFuncionDto>> AdministracionesPorDia { get; set; } = [];
}

public class OrdenActivaResumenDto
{
    public int OrdenAtencionId { get; set; }
    public int IdOrdenAtencion => OrdenAtencionId;
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Cliente { get; set; } = string.Empty;
    public stringCedulaDto? Cedula { get; set; }
    public string Especie { get; set; } = string.Empty;
    public string Sexo { get; set; } = string.Empty;
    public string Medico { get; set; } = string.Empty;
    public int IdMedico { get; set; }
    public bool TriajeMedico { get; set; }
    public bool EsProcedimiento { get; set; }
    public int? IdEnfermero { get; set; }
    public string Especialidad { get; set; } = string.Empty;
    public DateTime FechaOrden { get; set; }
    public string Estado { get; set; } = string.Empty;
    public string Etapa { get; set; } = string.Empty;
    public bool EnHospitalizacionActiva { get; set; }
    public bool EsAltaOCerrada { get; set; }
    public string EtiquetaEstadoClinico => EsAltaOCerrada ? "Alta / Salió (solo lectura)" : "En clínica";
    public string IconoEstadoClinico => EsAltaOCerrada ? "🔒" : "🟢";
}

public record stringCedulaDto(string Valor);
