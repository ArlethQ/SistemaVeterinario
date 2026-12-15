namespace Simetric.Models.EContax;

public sealed class EContaxNominaEmpleado
{
    public int IdEmpleado { get; set; }
    public int IdEmpresa { get; set; }
    public int? IdSucursal { get; set; }
    public string Identificacion { get; set; } = string.Empty;
    public string Nombres { get; set; } = string.Empty;
    public string Apellidos { get; set; } = string.Empty;
    public string Cargo { get; set; } = string.Empty;
    public string? Departamento { get; set; }
    public string? Correo { get; set; }
    public string? Telefono { get; set; }
    public DateTime FechaIngreso { get; set; } = DateTime.Today;
    public DateTime? FechaSalida { get; set; }
    public string TipoContrato { get; set; } = "INDEFINIDO";
    public decimal SueldoBase { get; set; } = 470m;
    public bool AfiliadoIess { get; set; } = true;
    public bool MensualizaDecimoTercero { get; set; } = true;
    public bool MensualizaDecimoCuarto { get; set; } = true;
    public bool AplicaFondoReserva { get; set; } = false;
    public bool MensualizaFondoReserva { get; set; } = true;
    public string? Banco { get; set; }
    public string? NumeroCuenta { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public string NombreCompleto => $"{Nombres} {Apellidos}".Trim();
}

public sealed class EContaxNominaRubro
{
    public int IdRubro { get; set; }
    public int IdEmpresa { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Tipo { get; set; } = "INGRESO"; // INGRESO | DESCUENTO
    public bool AportaIess { get; set; }
    public bool EsFijo { get; set; }
    public decimal ValorDefault { get; set; }
    public bool Activo { get; set; } = true;
}

public sealed class EContaxNominaAnticipo
{
    public int IdAnticipo { get; set; }
    public int IdEmpresa { get; set; }
    public int IdEmpleado { get; set; }
    public string? NombreEmpleado { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public decimal Monto { get; set; }
    public decimal SaldoPendiente { get; set; }
    public int NumeroCuotas { get; set; } = 1;
    public decimal ValorCuota { get; set; }
    public string? Motivo { get; set; }
    public string Estado { get; set; } = "ACTIVO"; // ACTIVO | PAGADO | ANULADO
}

public sealed class EContaxNominaRol
{
    public int IdRol { get; set; }
    public int IdEmpresa { get; set; }
    public int? IdSucursal { get; set; }
    public string Periodo { get; set; } = DateTime.Today.ToString("yyyy-MM");
    public int Anio { get; set; } = DateTime.Today.Year;
    public int Mes { get; set; } = DateTime.Today.Month;
    public DateTime FechaGeneracion { get; set; } = DateTime.Today;
    public decimal SbuVigente { get; set; } = 470m;
    public decimal TotalIngresos { get; set; }
    public decimal TotalDescuentos { get; set; }
    public decimal TotalAportePatronal { get; set; }
    public decimal TotalProvisiones { get; set; }
    public decimal TotalNetoPagar { get; set; }
    public string Estado { get; set; } = "BORRADOR"; // BORRADOR | APROBADO | CONTABILIZADO | ANULADO
    public int? IdAsientoContable { get; set; }
    public string? NumeroAsiento { get; set; }
    public string? Observacion { get; set; }
    public int CreadoPor { get; set; }
    public List<EContaxNominaRolDetalle> Detalles { get; set; } = [];
}

public sealed class EContaxNominaRolDetalle
{
    public int IdDetalle { get; set; }
    public int IdRol { get; set; }
    public int IdEmpleado { get; set; }
    public string Identificacion { get; set; } = string.Empty;
    public string NombreEmpleado { get; set; } = string.Empty;
    public string Cargo { get; set; } = string.Empty;
    public int DiasTrabajados { get; set; } = 30;
    public decimal SueldoBase { get; set; }
    public decimal SueldoGanado { get; set; }
    public decimal HorasExtras { get; set; }
    public decimal OtrosIngresosGravables { get; set; }
    public decimal OtrosIngresosNoGravables { get; set; }
    public decimal DecimoTerceroMensual { get; set; }
    public decimal DecimoCuartoMensual { get; set; }
    public decimal FondoReservaMensual { get; set; }
    public decimal TotalIngresos { get; set; }
    public decimal AportePersonalIess { get; set; }
    public decimal AnticiposDescontados { get; set; }
    public decimal OtrosDescuentos { get; set; }
    public decimal TotalDescuentos { get; set; }
    public decimal NetoPagar { get; set; }
    public decimal AportePatronalIess { get; set; }
    public decimal DecimoTerceroProv { get; set; }
    public decimal DecimoCuartoProv { get; set; }
    public decimal FondoReservaProv { get; set; }
    public bool AfiliadoIess { get; set; } = true;
    public bool MensualizaDecimoTercero { get; set; } = true;
    public bool MensualizaDecimoCuarto { get; set; } = true;
    public bool AplicaFondoReserva { get; set; }
    public bool MensualizaFondoReserva { get; set; } = true;
    public string? Observacion { get; set; }
}
