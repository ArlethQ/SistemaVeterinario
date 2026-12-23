using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Simetric.Services;

/// <summary>
/// Uniones en edición entre los productos de una factura de laboratorio y los exámenes vendidos.
/// Un producto puede cobrar exámenes de varios pacientes, y un examen vendido se descuenta por cantidad.
/// </summary>
public sealed class HomologacionExamenes
{
    private readonly Dictionary<(int Linea, int Examen), decimal> _uniones = new();
    private readonly Dictionary<int, ExamenExternoVM> _examenes;
    private readonly Dictionary<int, (string Completo, string Base, string Busqueda, string Mascota)> _nombres;
    private readonly Dictionary<int, string> _nombresLinea;

    public HomologacionExamenes(ExamenesCompraVM datos)
    {
        Datos = datos;
        _examenes = datos.Examenes.ToDictionary(x => x.CodLinea);
        _nombres = datos.Examenes.ToDictionary(x => x.CodLinea, x => (Normalizar(x.Examen), Normalizar(NombreBase(x.Examen)),
            Normalizar($"{x.Examen} {x.Mascota} {x.Cliente} {x.Factura}"), Normalizar(x.Mascota)));
        _nombresLinea = datos.Lineas.ToDictionary(x => x.CodLinea, x => Normalizar(x.Descripcion));
        foreach (var u in datos.Uniones) _uniones[(u.CodLineaCompra, u.CodLinea)] = u.Cantidad;
    }

    public ExamenesCompraVM Datos { get; }
    public int Total => _uniones.Count;
    public List<UnionExamen> Uniones => _uniones.Select(x => new UnionExamen(x.Key.Linea, x.Key.Examen, x.Value)).ToList();

    public List<(ExamenExternoVM Examen, decimal Cantidad)> UnidosA(int linea) =>
        _uniones.Where(x => x.Key.Linea == linea).Select(x => (_examenes[x.Key.Examen], x.Value)).ToList();
    public decimal Unido(int linea, int examen) => _uniones.GetValueOrDefault((linea, examen));
    public decimal UnidoALinea(int linea) => _uniones.Where(x => x.Key.Linea == linea).Sum(x => x.Value);
    public decimal Restante(ExamenExternoVM x) => x.Disponible - _uniones.Where(u => u.Key.Examen == x.CodLinea).Sum(u => u.Value);

    /// <summary>Exámenes que la factura cobra en esa línea y aún no se unen. Un perfil (cantidad 1) queda cubierto con el primero.</summary>
    public decimal Falta(LineaCompraVM linea) => Math.Max(0m, Math.Max(1m, linea.Cantidad) - UnidoALinea(linea.CodLinea));
    /// <summary>Con cantidad 1 puede ser un perfil con varios exámenes; con más, la cantidad debe coincidir.</summary>
    public bool Cuadra(LineaCompraVM linea) => UnidoALinea(linea.CodLinea) is > 0m and var unido &&
        (linea.Cantidad <= 1m || unido == linea.Cantidad);

    public AvanceVenta Avance(int codFactura)
    {
        var guardado = Datos.Ventas[codFactura];
        return guardado with
        {
            Homologados = guardado.Homologados + _uniones.Where(u => _examenes[u.Key.Examen].CodFactura == codFactura).Sum(u => u.Value)
        };
    }

    public decimal Vendido => _uniones.Sum(u => Redondear(_examenes[u.Key.Examen].Vendido * u.Value / _examenes[u.Key.Examen].Cantidad));
    public decimal Estimado => _uniones.Sum(u => Redondear(_examenes[u.Key.Examen].CostoUnitario * u.Value));
    public decimal Real => Datos.Lineas.Where(l => _uniones.Keys.Any(k => k.Linea == l.CodLinea)).Sum(l => l.Valor);

    /// <summary>Une lo que falta en la línea: si vendiste "x3" y el laboratorio cobra 1, quedan 2 para otras facturas.</summary>
    public void Unir(LineaCompraVM linea, ExamenExternoVM x)
    {
        if (_uniones.ContainsKey((linea.CodLinea, x.CodLinea))) return;
        var cantidad = Math.Min(Restante(x), Math.Max(1m, Falta(linea)));
        if (cantidad > 0m) _uniones[(linea.CodLinea, x.CodLinea)] = cantidad;
    }

    public void Quitar(int linea, int examen) => _uniones.Remove((linea, examen));

    /// <summary>Une un grupo sin pasarse de la cantidad que cobra la línea. Con cantidad 1 une todo: es un perfil.</summary>
    public void UnirGrupo(LineaCompraVM linea, IEnumerable<ExamenExternoVM> grupo)
    {
        var limitar = linea.Cantidad > 1m && Falta(linea) > 0m;
        foreach (var x in Ordenar(linea, grupo))
        {
            if (limitar && Falta(linea) <= 0m) break;
            Unir(linea, x);
        }
    }

    /// <summary>Cambia la cantidad unida y devuelve el máximo permitido si se pidió de más.</summary>
    public decimal? CambiarCantidad(LineaCompraVM linea, ExamenExternoVM x, decimal cantidad)
    {
        var clave = (linea.CodLinea, x.CodLinea);
        var maximo = Restante(x) + _uniones.GetValueOrDefault(clave);
        var final = Math.Round(Math.Clamp(cantidad, 0m, maximo), 4);
        if (final == 0m) _uniones.Remove(clave);
        else _uniones[clave] = final;
        return cantidad > maximo ? maximo : null;
    }

    /// <summary>Une todas las líneas cuyo nombre es igual al de exámenes pendientes. Devuelve cuántos exámenes unió.</summary>
    public decimal UnirPorNombre()
    {
        var antes = _uniones.Values.Sum();
        foreach (var linea in Datos.Lineas)
            foreach (var x in Candidatos(linea, soloIguales: true)) Unir(linea, x);
        return _uniones.Values.Sum() - antes;
    }

    /// <summary>
    /// Exámenes pendientes que completan la línea por nombre: primero los de la mascota que menciona la factura
    /// y luego los más antiguos.
    /// </summary>
    public List<ExamenExternoVM> Candidatos(LineaCompraVM linea, bool soloIguales = false)
    {
        var falta = Falta(linea);
        if (falta <= 0m) return [];
        var libres = Datos.Examenes.Where(x => Restante(x) > 0m && Unido(linea.CodLinea, x.CodLinea) == 0m).ToList();
        var parecidos = libres.Where(x => Coincide(linea, x, exacto: true)).ToList();
        if (parecidos.Count == 0 && !soloIguales)
        {
            // Solo parecidos: se propone un único tipo de examen, no una mezcla.
            var primero = Ordenar(linea, libres.Where(x => Coincide(linea, x, exacto: false))).FirstOrDefault();
            if (primero is not null) parecidos = libres.Where(x => Clave(x) == Clave(primero)).ToList();
        }

        var elegidos = new List<ExamenExternoVM>();
        foreach (var x in Ordenar(linea, parecidos))
        {
            if (falta <= 0m) break;
            elegidos.Add(x);
            falta -= Restante(x);
        }
        return elegidos;
    }

    public bool Coincide(LineaCompraVM linea, ExamenExternoVM x, bool exacto)
    {
        var nombre = _nombresLinea[linea.CodLinea];
        var examen = _nombres[x.CodLinea];
        if (nombre.Length < 2) return false;
        if (nombre == examen.Completo || nombre == examen.Base) return true;
        return !exacto && Math.Min(nombre.Length, examen.Base.Length) >= 4 &&
            (nombre.Contains(examen.Base) || examen.Completo.Contains(nombre));
    }

    /// <summary>Agrupa el mismo examen de distintos pacientes, aunque la venta le agregue la categoría.</summary>
    public string Clave(ExamenExternoVM x) => _nombres[x.CodLinea].Base;
    public bool Contiene(ExamenExternoVM x, string textoNormalizado) => _nombres[x.CodLinea].Busqueda.Contains(textoNormalizado);

    private IEnumerable<ExamenExternoVM> Ordenar(LineaCompraVM linea, IEnumerable<ExamenExternoVM> examenes) => examenes
        .OrderByDescending(x => _nombres[x.CodLinea].Mascota is { Length: >= 3 } m &&
            // Palabra completa: "Nina" no debe coincidir con "creatinina".
            Regex.IsMatch(_nombresLinea[linea.CodLinea], $@"(?<!\w){Regex.Escape(m)}(?!\w)"))
        .ThenBy(x => x.Fecha).ThenBy(x => x.CodLinea).ToList();

    // La factura de venta guarda "ACIDO URICO - QUIMICA SANGUINEA": el nombre es lo que va antes del guion.
    public static string NombreBase(string examen) =>
        examen.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var corte ? examen[..corte].Trim() : examen.Trim();

    public static string Normalizar(string texto) => string.Concat(texto.Trim().ToLowerInvariant()
        .Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    private static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
