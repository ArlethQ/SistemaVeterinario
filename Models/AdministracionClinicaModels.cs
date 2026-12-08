namespace HosvetKardex.Web.Models;

public sealed class CatalogoAdministrativoDto
{
    public int Id { get; set; }
    public int? IdEmpresa { get; set; }
    public string Descripcion { get; set; } = string.Empty;
    public string Estado { get; set; } = "A";
    public int? IdPadre { get; set; }
    public string PadreDescripcion { get; set; } = string.Empty;
    public bool EsPredeterminado { get; set; }
}

public sealed record TipoCatalogoAdministrativo(string Clave, string Nombre, bool RequierePadre = false);

public sealed class RecordatorioVacunaDto
{
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string QuienManda { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public string CorreoEnviado { get; set; } = string.Empty;
    public DateTime FechaEnvio { get; set; }
    public DateTime? ProximaRevision { get; set; }
    public string Telefono { get; set; } = string.Empty;
    public string Movil { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
}

public sealed class AlertaClinicaDto
{
    public int Orden { get; set; }
    public int Nhcl { get; set; }
    public DateTime FechaEnvio { get; set; }
    public string Medico { get; set; } = string.Empty;
    public string Cliente { get; set; } = string.Empty;
    public string Paciente { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public string Pronostico { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Movil { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public int Anios { get; set; }
    public string Especie { get; set; } = string.Empty;
}

public sealed class PacienteFallecidoDto
{
    public DateTime Fecha { get; set; }
    public int Nhcl { get; set; }
    public string Paciente { get; set; } = string.Empty;
    public string Propietario { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
}

public sealed class HistorialPacienteItemDto
{
    public string Categoria { get; set; } = string.Empty;
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public int NumeroVeces { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public int IdOrden { get; set; }
}

public sealed class MedicionCrecimientoDto
{
    public int IdOrden { get; set; }
    public DateTime Fecha { get; set; }
    public decimal? Peso { get; set; }
    public decimal? FrecuenciaCardiaca { get; set; }
    public decimal? FrecuenciaRespiratoria { get; set; }
    public int EdadMeses { get; set; }
}

public sealed class PacienteResumenCrecimientoDto
{
    public int Nhcl { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Raza { get; set; } = string.Empty;
    public string Sexo { get; set; } = string.Empty;
    public DateTime? FechaNacimiento { get; set; }
    public string Cliente { get; set; } = string.Empty;
}

public sealed class LocalidadAdministrativaDto
{
    public int? IdEmpresa { get; set; }
    public int Id { get; set; }
    public string Localidad { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Ruc { get; set; } = string.Empty;
    public string Administrador { get; set; } = string.Empty;
    public string Estado { get; set; } = "A";
    public string Empresa { get; set; } = string.Empty;
    public string Prefijo { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public int IdCiudad { get; set; }
    public string Ciudad { get; set; } = string.Empty;
    public int IdProvincia { get; set; }
    public string Provincia { get; set; } = string.Empty;
}

public sealed class EspecialidadLocalidadDto
{
    public int Id { get; set; }
    public int IdEspecialidad { get; set; }
    public string Especialidad { get; set; } = string.Empty;
    public int IdLocalidad { get; set; }
    public string Localidad { get; set; } = string.Empty;
    public string Estado { get; set; } = "A";
}

public sealed class IngresoCirugiaDto { public int Sec { get; set; } public int Nhcl { get; set; } public int IdOrden { get; set; } public DateTime Fecha { get; set; }=DateTime.Now; public string Sala { get; set; }=""; public string Entra { get; set; }=""; public string Sale { get; set; }=""; public string Transporte { get; set; }=""; public string Posicion { get; set; }=""; public string Observaciones { get; set; }=""; }
public sealed class DespachoClinicoDto { public int IdOrden { get; set; } public int Nhcl { get; set; } public string Paciente { get; set; }=""; public string Propietario { get; set; }=""; public DateTime Fecha { get; set; } public int TipoDespacho { get; set; } public string Etapa { get; set; }=""; public string Tipo => TipoDespacho==1?"Imagenología":"Laboratorio"; }
public sealed class FisioterapiaOrdenDto { public int Sec { get; set; } public int Nhcl { get; set; } public int IdOrden { get; set; } public int IdProducto { get; set; } public string Descripcion { get; set; }=""; public string Observaciones { get; set; }=""; public decimal Cantidad { get; set; }=1; public decimal Precio { get; set; } public DateTime Fecha { get; set; }=DateTime.Today; }
public sealed class IStatDto
{
    public int Id { get; set; }
    public int Nhcl { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public int IdUser { get; set; }
    public string QuienIngresa { get; set; } = "";
    public string Especialidad { get; set; } = "";

    // Panel Gases y Ácido-Base
    public string Ph { get; set; } = "";
    public string Pressure { get; set; } = ""; // pCO2
    public string Oxygen { get; set; } = ""; // pO2
    public string Bicarbonato { get; set; } = ""; // HCO3
    public string Carbon { get; set; } = ""; // TCO2
    public string Base { get; set; } = ""; // BE
    public string Saturation { get; set; } = ""; // sO2
    public string Lactato { get; set; } = ""; // Lac

    // Panel Electrolitos y Minerales
    public string Sodio { get; set; } = ""; // Na+
    public string Potasio { get; set; } = ""; // K+
    public string Chloride { get; set; } = ""; // Cl-
    public string Ionized { get; set; } = ""; // iCa
    public string Gap { get; set; } = ""; // Anion Gap

    // Panel Bioquímica y Hematología
    public string Hematocrito { get; set; } = ""; // Hto
    public string Hemoglobina { get; set; } = ""; // Hb
    public string Glucosa { get; set; } = ""; // Glu
    public string Urea { get; set; } = ""; // BUN / Urea
    public string Creatinina { get; set; } = ""; // Crea
}

public sealed class EspecialidadAdministrativaDto
{
    public int Id { get; set; }
    public int? IdEmpresa { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Estado { get; set; } = "A";
    public bool RequiereTriaje { get; set; }
}

public sealed class OrdenHistorialClinicoResumenDto
{
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public DateTime Fecha { get; set; }
    public string Hora { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public string Etapa { get; set; } = string.Empty;
    public bool EsProcedimiento { get; set; }
    public string Medico { get; set; } = string.Empty;
    public string Especialidad { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
    public string Diagnosticos { get; set; } = string.Empty;
    public bool TieneSoap { get; set; }
    public bool TieneTriaje { get; set; }
    public bool TieneVacunas { get; set; }
    public bool TieneEvoluciones { get; set; }
    public bool TieneReceta { get; set; }
    public bool TieneDiagnosticosComplementarios { get; set; }
    public bool TieneHospitalizacion { get; set; }
    public bool TieneCirugia { get; set; }
    public bool TieneConsentimientos { get; set; }
    public int? IdOrdenOrigenCirugia { get; set; }

    public bool TieneAlgunModulo =>
        TieneSoap || TieneTriaje || TieneVacunas || TieneEvoluciones || TieneReceta
        || TieneDiagnosticosComplementarios || TieneHospitalizacion || TieneCirugia || TieneConsentimientos;

    public string ModalidadAtencion => (TieneCirugia, TieneHospitalizacion, TieneSoap, EsProcedimiento, TieneTriaje, TieneVacunas, TieneDiagnosticosComplementarios) switch
    {
        (true, true, _, _, _, _, _) => "Cirugía + Hospitalización",
        (true, false, false, _, _, _, _) => "Cirugía ambulatoria",
        (true, false, true, _, _, _, _) => "Consulta + Cirugía",
        (false, true, _, _, _, _, _) => "Hospitalización",
        (false, false, true, _, _, _, _) => "Anamnesis",
        (false, false, false, true, true, _, _) => "Procedimiento con triaje",
        (false, false, false, true, false, _, _) => "Procedimiento",
        (false, false, false, false, true, _, _) => "Triaje / Atención directa",
        (false, false, false, false, false, true, _) => "Vacunación",
        (false, false, false, false, false, false, true) => "Diagnóstico / Procedimientos",
        _ => "Atención clínica"
    };
}

public sealed class ProcedimientoOrdenResumenDto
{
    public int IdProducto { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; } = 1;
    public string Observaciones { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public DateTime Fecha { get; set; }
}

