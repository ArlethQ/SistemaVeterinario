using System.Text.Json;
using Simetric.Models.EContax;
using Simetric.Services.EContax;

namespace HosvetKardex.Web.Services;

// One instance per demo branch; never uses a repository, SQL connection or real identity.
public sealed class DemoNominaState
{
    public Func<string, bool> Permite { get; set; } = _ => false;
    private readonly List<EContaxNominaEmpleado> empleados = [];
    private readonly List<EContaxNominaRubro> rubros = [];
    private readonly List<EContaxNominaAnticipo> anticipos = [];
    private readonly List<EContaxNominaRol> roles = [];
    private static T Copia<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
    private void Exigir(string id)
    {
        if (!Permite(id)) throw new InvalidOperationException("Vista no habilitada para esta demo.");
    }
    public List<EContaxNominaEmpleado> Empleados(string vista, bool activos = false)
    {
        Exigir(vista);
        return Copia(empleados.Where(e => !activos || e.Activo).ToList());
    }
    public List<EContaxNominaRubro> Rubros() { Exigir("nominarubros"); return Copia(rubros); }
    public List<EContaxNominaAnticipo> Anticipos() { Exigir("nominarubros"); return Copia(anticipos); }
    public List<EContaxNominaRol> Roles() { Exigir("nominaroles"); return Copia(roles); }
    public EContaxNominaRol Rol(int id) { Exigir("nominaroles"); return Copia(roles.Single(r => r.IdRol == id)); }
    public void GuardarEmpleado(EContaxNominaEmpleado e)
    {
        Exigir("nominaempleados");
        if (string.IsNullOrWhiteSpace(e.Identificacion) || string.IsNullOrWhiteSpace(e.Nombres) || string.IsNullOrWhiteSpace(e.Apellidos) || string.IsNullOrWhiteSpace(e.Cargo) || e.SueldoBase <= 0)
            throw new InvalidOperationException("Completa la ficha y el sueldo de prueba.");
        if (empleados.Any(x => x.IdEmpleado != e.IdEmpleado && x.Identificacion == e.Identificacion))
            throw new InvalidOperationException("Identificación duplicada.");
        if (e.IdEmpleado == 0) e.IdEmpleado = empleados.Select(x => x.IdEmpleado).DefaultIfEmpty().Max() + 1;
        else if (!empleados.Any(x => x.IdEmpleado == e.IdEmpleado)) throw new InvalidOperationException("Empleado inexistente.");
        empleados.RemoveAll(x => x.IdEmpleado == e.IdEmpleado);
        empleados.Add(Copia(e));
    }
    public void GuardarRubro(EContaxNominaRubro r)
    {
        Exigir("nominarubros");
        if (string.IsNullOrWhiteSpace(r.Codigo) || string.IsNullOrWhiteSpace(r.Nombre) || r.ValorDefault < 0 || rubros.Any(x => x.IdRubro != r.IdRubro && x.Codigo.Equals(r.Codigo, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Revisa el código, nombre y valor del rubro.");
        if (r.IdRubro == 0) r.IdRubro = rubros.Select(x => x.IdRubro).DefaultIfEmpty().Max() + 1;
        else if (!rubros.Any(x => x.IdRubro == r.IdRubro)) throw new InvalidOperationException("Rubro inexistente.");
        rubros.RemoveAll(x => x.IdRubro == r.IdRubro);
        rubros.Add(Copia(r));
    }
    public void RegistrarAnticipo(EContaxNominaAnticipo a)
    {
        Exigir("nominarubros");
        var empleado = empleados.FirstOrDefault(x => x.IdEmpleado == a.IdEmpleado && x.Activo);
        if (empleado is null || a.Monto <= 0 || a.NumeroCuotas <= 0) throw new InvalidOperationException("Selecciona un empleado activo y un monto y cuotas válidos.");
        a.IdAnticipo = anticipos.Select(x => x.IdAnticipo).DefaultIfEmpty().Max() + 1;
        a.NombreEmpleado = empleado.NombreCompleto; a.SaldoPendiente = a.Monto; a.ValorCuota = Math.Round(a.Monto / a.NumeroCuotas, 2);
        anticipos.Add(Copia(a));
    }
    public void AnularAnticipo(int id)
    {
        Exigir("nominarubros");
        var a = anticipos.Single(x => x.IdAnticipo == id);
        a.Estado = "ANULADO"; a.SaldoPendiente = 0;
    }
    public EContaxNominaRol Generar(int anio, int mes, decimal sbu, string? observacion)
    {
        Exigir("nominaroles");
        if (anio is < 1900 or > 2100 || mes is < 1 or > 12 || sbu <= 0) throw new InvalidOperationException("Revisa el período y el SBU.");
        var periodo = new DateTime(anio, mes, 1);
        if (roles.Any(r => r.Anio == anio && r.Mes == mes && r.Estado != "ANULADO")) throw new InvalidOperationException("Ya existe un rol para ese período.");
        var rol = new EContaxNominaRol { IdRol = roles.Select(x => x.IdRol).DefaultIfEmpty().Max() + 1, Anio = anio, Mes = mes, Periodo = periodo.ToString("yyyy-MM"), SbuVigente = sbu, Observacion = observacion };
        foreach (var e in empleados.Where(e => e.Activo && e.FechaIngreso < periodo.AddMonths(1)))
        {
            var d = new EContaxNominaRolDetalle { IdDetalle = rol.Detalles.Count + 1, IdRol = rol.IdRol, IdEmpleado = e.IdEmpleado, Identificacion = e.Identificacion, NombreEmpleado = e.NombreCompleto, Cargo = e.Cargo, SueldoBase = e.SueldoBase, AfiliadoIess = e.AfiliadoIess, MensualizaDecimoTercero = e.MensualizaDecimoTercero, MensualizaDecimoCuarto = e.MensualizaDecimoCuarto, AplicaFondoReserva = e.AplicaFondoReserva, MensualizaFondoReserva = e.MensualizaFondoReserva,
                AnticiposDescontados = anticipos.Where(a => a.IdEmpleado == e.IdEmpleado && a.Estado == "ACTIVO" && a.Fecha < periodo.AddMonths(1) && periodo < new DateTime(a.Fecha.Year,a.Fecha.Month,1).AddMonths(a.NumeroCuotas)).Sum(a => a.ValorCuota) };
            d.OtrosIngresosGravables = rubros.Where(r => r.Activo && r.EsFijo && r.Tipo == "INGRESO" && r.AportaIess).Sum(r => r.ValorDefault);
            d.OtrosIngresosNoGravables = rubros.Where(r => r.Activo && r.EsFijo && r.Tipo == "INGRESO" && !r.AportaIess).Sum(r => r.ValorDefault);
            d.OtrosDescuentos = rubros.Where(r => r.Activo && r.EsFijo && r.Tipo == "DESCUENTO").Sum(r => r.ValorDefault);
            rol.Detalles.Add(d);
        }
        if (rol.Detalles.Count == 0) throw new InvalidOperationException("No hay empleados activos de prueba para el período.");
        Totales(rol); roles.Add(Copia(rol)); return rol;
    }
    private static void Totales(EContaxNominaRol r)
    {
        foreach (var d in r.Detalles) EContaxNominaService.RecalcularDetalle(d, r.SbuVigente);
        r.TotalIngresos = r.Detalles.Sum(d => d.TotalIngresos);
        r.TotalDescuentos = r.Detalles.Sum(d => d.TotalDescuentos);
        r.TotalNetoPagar = r.Detalles.Sum(d => d.NetoPagar);
        r.TotalAportePatronal = r.Detalles.Sum(d => d.AportePatronalIess);
        r.TotalProvisiones = r.Detalles.Sum(d => d.DecimoTerceroProv + d.DecimoCuartoProv + d.FondoReservaProv);
    }
    public void GuardarRol(EContaxNominaRol rol)
    {
        Exigir("nominaroles");
        var i = roles.FindIndex(r => r.IdRol == rol.IdRol && r.Estado == "BORRADOR");
        if (i < 0) throw new InvalidOperationException("Solo se editan borradores.");
        Totales(rol); roles[i] = Copia(rol);
    }
    public void AnularRol(int id)
    {
        Exigir("nominaroles");
        roles.Single(r => r.IdRol == id).Estado = "ANULADO";
    }
}
