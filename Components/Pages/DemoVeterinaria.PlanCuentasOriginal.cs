using ClosedXML.Excel;
using HosvetKardex.Web.Services;
using Simetric.Models.EContax;
using System.Text.RegularExpressions;
namespace HosvetKardex.Web.Components.Pages;
public partial class DemoVeterinaria
{
    private DemoPlanCuentasAdaptador PlanCuentasOriginalDemo => new()
    {
        Cuentas = () => CuentasOriginalDemo,
        Configuraciones = () => !VistaPermitidaDemo("configasientos") ? [] : Extra.CuentasAutomaticas.Select((c,i) => new EContaxConfigCuentaContable { IdConfig = i+1, Clave = c.Key, Descripcion = c.Key, CodigoCuenta = c.Value }).ToList(),
        Guardar = GuardarCuentaOriginalDemo, Configurar = ConfigurarCuentaOriginalDemo, Importar = ImportarCuentasOriginalDemo
    };
    private void GuardarCuentaOriginalDemo(EContaxCuentaContable c)
    {
        if (!VistaPermitidaDemo("plancuentas")) throw new UnauthorizedAccessException("Vista no autorizada.");
        var codigo = c.Codigo.Trim(); var nombre = c.Nombre.Trim();
        if (codigo.Length == 0 || nombre.Length == 0 || c.Nivel < 1 || Extra.Cuentas.Select((x,i)=>(x,i)).Any(x=>x.i+1 != c.IdCuenta && x.x.Codigo.Equals(codigo,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Completa el código, nombre y nivel sin duplicar cuentas.");
        if (c.IdCuenta < 0 || c.IdCuenta > Extra.Cuentas.Count) throw new InvalidOperationException("Cuenta no encontrada.");
        if (c.IdCuenta > 0 && Extra.Cuentas[c.IdCuenta-1].Codigo != codigo) throw new InvalidOperationException("El código de una cuenta existente no se modifica en la demo.");
        var grupo = c.TipoCuenta switch { "ACTIVO"=>"Activo", "PASIVO"=>"Pasivo", "PATRIMONIO"=>"Patrimonio", "INGRESO"=>"Ingreso", "GASTO"=>"Gasto", "COSTO"=>"Costo", _=>throw new InvalidOperationException("Tipo de cuenta no válido.") };
        if (!string.IsNullOrWhiteSpace(c.CodigoPadre) && (c.CodigoPadre == codigo || !Extra.Cuentas.Any(x=>x.Codigo==c.CodigoPadre))) throw new InvalidOperationException("Selecciona una cuenta padre válida.");
        var modelo = new CuentaPrueba(codigo,nombre,grupo,c.CodigoPadre,c.Nivel,c.Naturaleza,c.EsMovimiento,c.AceptaAuxiliar,c.ClasificacionFlujo,c.Activa);
        if(c.IdCuenta == 0) Extra.Cuentas.Add(modelo); else Extra.Cuentas[c.IdCuenta-1] = modelo;
    }
    private void ConfigurarCuentaOriginalDemo(string clave, string codigo)
    {
        if (!VistaPermitidaDemo("plancuentas") || !VistaPermitidaDemo("configasientos")) throw new UnauthorizedAccessException("No tienes permiso para configurar asientos.");
        if (!Extra.CuentasAutomaticas.ContainsKey(clave) || !Extra.Cuentas.Any(c=>c.Codigo==codigo&&c.Activa&&c.Movimiento)) throw new InvalidOperationException("Cuenta de movimiento no disponible.");
        Extra.CuentasAutomaticas[clave] = codigo;
    }
    private (int, int) ImportarCuentasOriginalDemo(Stream stream)
    {
        if (!VistaPermitidaDemo("plancuentas")) throw new UnauthorizedAccessException("Vista no autorizada.");
        using var libro = new XLWorkbook(stream);
        var patron = new Regex(@"^\s*(\d+(?:\.\d+)*)\s+(.+?)\s*$");
        var filas = libro.Worksheets.First().RowsUsed().Take(10000).Select(f => patron.Match(f.CellsUsed().FirstOrDefault()?.GetString() ?? "")).Where(m=>m.Success)
            .Select(m=>(Codigo:m.Groups[1].Value.Trim(),Nombre:m.Groups[2].Value.Trim())).DistinctBy(x=>x.Codigo).Where(x=>x.Codigo.Length<=40&&x.Nombre.Length<=250).ToList();
        if(filas.Count==0) throw new InvalidOperationException("No hay cuentas válidas (formato: '1.1.1 Nombre de cuenta').");
        int ins=0,upd=0;
        var codigos=filas.Select(f=>f.Codigo).Concat(Extra.Cuentas.Select(c=>c.Codigo)).ToHashSet();
        foreach(var f in filas)
        {
            var idx=Extra.Cuentas.FindIndex(c=>c.Codigo==f.Codigo);
            bool movimiento=!codigos.Any(c=>c.StartsWith(f.Codigo+".",StringComparison.Ordinal));
            if(idx>=0){Extra.Cuentas[idx]=Extra.Cuentas[idx] with { Nombre=f.Nombre, Movimiento=movimiento };upd++;continue;}
            var partes=f.Codigo.Split('.');
            var padre=partes.Length>1?string.Join('.',partes[..^1]):null;
            if(padre is not null&&!codigos.Contains(padre))padre=null;
            var grupo=partes[0] switch {"1"=>"Activo","2"=>"Pasivo","3"=>"Patrimonio","4"=>"Ingreso",_=>"Gasto"};
            var flujo=f.Codigo.StartsWith("1.1.1")?"EFECTIVO":f.Codigo.StartsWith("1.2")||f.Codigo.StartsWith("1.3")?"INVERSION":f.Codigo.StartsWith("2.2")||f.Codigo.StartsWith("3.")?"FINANCIAMIENTO":"OPERACION";
            Extra.Cuentas.Add(new(f.Codigo,f.Nombre,grupo,padre,partes.Length,null,movimiento,movimiento,flujo));ins++;
        }
        return (ins,upd);
    }
}
