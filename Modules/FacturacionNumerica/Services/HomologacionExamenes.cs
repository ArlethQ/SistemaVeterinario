using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Simetric.Services;

/// <param name="Perfil">Propone el mismo grupo de exámenes para cada paciente.</param>
/// <param name="Recordada">Sale de lo unido antes con ese laboratorio, no del parecido del nombre.</param>
public sealed record SugerenciaExamenes(List<ExamenExternoVM> Examenes, bool Perfil, bool Recordada);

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
    private readonly Dictionary<int, (List<string> Claves, bool EsPerfil)> _recuerdos = new();
    private readonly HashSet<int> _perfiles = new();

    public HomologacionExamenes(ExamenesCompraVM datos)
    {
        Datos = datos;
        _examenes = datos.Examenes.ToDictionary(x => x.CodLinea);
        _nombres = datos.Examenes.ToDictionary(x => x.CodLinea, x => (Normalizar(x.Examen), Normalizar(NombreBase(x.Examen)),
            Normalizar($"{x.Examen} {x.Mascota} {x.Cliente} {x.Factura}"), Normalizar(x.Mascota)));
        _nombresLinea = datos.Lineas.ToDictionary(x => x.CodLinea, x => Normalizar(x.Descripcion));
        foreach (var u in datos.Uniones) _uniones[(u.CodLineaCompra, u.CodLinea)] = u.Cantidad;

        var recuerdos = Recordar(datos.Anteriores);
        var mascotas = datos.Examenes.Select(x => x.Mascota).Distinct().ToList();
        foreach (var linea in datos.Lineas)
        {
            var hayRecuerdo = recuerdos.TryGetValue(NombreProducto(linea.Descripcion, mascotas), out var recuerdo);
            if (hayRecuerdo) _recuerdos[linea.CodLinea] = recuerdo;
            // "Es un perfil" no se guarda: se deduce de lo unido, de lo recordado o del nombre.
            if (UnidosA(linea.CodLinea).GroupBy(x => x.Examen.CodFactura).Any(g => g.Select(x => Clave(x.Examen)).Distinct().Count() > 1) ||
                (hayRecuerdo ? recuerdo.EsPerfil : Regex.IsMatch(_nombresLinea[linea.CodLinea], @"\b(perfil|panel|combo|paquete)")))
                _perfiles.Add(linea.CodLinea);
        }
    }

    public ExamenesCompraVM Datos { get; }
    public int Total => _uniones.Count;
    public List<UnionExamen> Uniones => _uniones.Select(x => new UnionExamen(x.Key.Linea, x.Key.Examen, x.Value)).ToList();

    public List<(ExamenExternoVM Examen, decimal Cantidad)> UnidosA(int linea) =>
        _uniones.Where(x => x.Key.Linea == linea).Select(x => (_examenes[x.Key.Examen], x.Value)).ToList();
    public decimal Unido(int linea, int examen) => _uniones.GetValueOrDefault((linea, examen));
    public decimal UnidoALinea(int linea) => _uniones.Where(x => x.Key.Linea == linea).Sum(x => x.Value);
    public decimal Restante(ExamenExternoVM x) => x.Disponible - _uniones.Where(u => u.Key.Examen == x.CodLinea).Sum(u => u.Value);

    /// <summary>La línea cobra varios perfiles: se cuentan pacientes y no exámenes. Con cantidad 1 no hace falta distinguirlo.</summary>
    public bool EsPerfil(LineaCompraVM linea) => linea.Cantidad > 1m && _perfiles.Contains(linea.CodLinea);
    public void CambiarPerfil(LineaCompraVM linea, bool esPerfil)
    {
        if (esPerfil) _perfiles.Add(linea.CodLinea);
        else _perfiles.Remove(linea.CodLinea);
    }

    /// <summary>Lo unido en la misma unidad que cobra la factura: perfiles o exámenes.</summary>
    public decimal Progreso(LineaCompraVM linea) => EsPerfil(linea)
        ? UnidosA(linea.CodLinea).GroupBy(x => x.Examen.CodFactura).Sum(PerfilesDe)
        : UnidoALinea(linea.CodLinea);

    // Si a un paciente se le hizo dos veces el perfil, cada examen está dos veces en su factura.
    private decimal PerfilesDe(IEnumerable<(ExamenExternoVM Examen, decimal Cantidad)> venta) =>
        venta.GroupBy(x => Clave(x.Examen)).Select(g => g.Sum(x => x.Cantidad)).DefaultIfEmpty().Max();

    /// <summary>Lo que la factura cobra en esa línea y aún no se une. Un perfil suelto (cantidad 1) queda cubierto con el primer examen.</summary>
    public decimal Falta(LineaCompraVM linea) => Math.Max(0m, Math.Max(1m, linea.Cantidad) - Progreso(linea));
    /// <summary>Con cantidad 1 puede ser un perfil con varios exámenes; con más, la cantidad debe coincidir.</summary>
    public bool Cuadra(LineaCompraVM linea) => Progreso(linea) is > 0m and var unido &&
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
    public void Unir(LineaCompraVM linea, ExamenExternoVM x) => Unir(linea, x, Math.Max(1m, Tope(linea, x)));

    private void Unir(LineaCompraVM linea, ExamenExternoVM x, decimal tope)
    {
        if (_uniones.ContainsKey((linea.CodLinea, x.CodLinea))) return;
        var cantidad = Math.Min(Restante(x), tope);
        if (cantidad > 0m) _uniones[(linea.CodLinea, x.CodLinea)] = cantidad;
    }

    /// <summary>Cuánto de ese examen cabe sin pasarse. En un perfil, los demás exámenes del mismo paciente no suman otro perfil.</summary>
    private decimal Tope(LineaCompraVM linea, ExamenExternoVM x)
    {
        if (!EsPerfil(linea)) return Falta(linea);
        var delPaciente = UnidosA(linea.CodLinea).Where(u => u.Examen.CodFactura == x.CodFactura).ToList();
        return Falta(linea) + PerfilesDe(delPaciente) - delPaciente.Where(u => Clave(u.Examen) == Clave(x)).Sum(u => u.Cantidad);
    }

    public void Quitar(int linea, int examen) => _uniones.Remove((linea, examen));

    /// <summary>Une un grupo sin pasarse de la cantidad que cobra la línea. Con cantidad 1 une todo: es un perfil.</summary>
    public void UnirGrupo(LineaCompraVM linea, IEnumerable<ExamenExternoVM> grupo)
    {
        var limitar = linea.Cantidad > 1m && Falta(linea) > 0m;
        foreach (var x in Ordenar(linea, grupo))
        {
            if (limitar) Unir(linea, x, Tope(linea, x));
            else Unir(linea, x);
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

    /// <summary>
    /// Une todas las líneas que se llaman igual que exámenes pendientes y luego las que ya se unieron antes
    /// con ese laboratorio. Devuelve cuántos exámenes unió.
    /// </summary>
    public decimal UnirPorNombre()
    {
        var antes = _uniones.Values.Sum();
        foreach (var linea in Datos.Lineas)
            foreach (var x in PorNombre(linea, exacto: true)) Unir(linea, x);
        foreach (var linea in Datos.Lineas)
            if (Sugerir(linea) is { Recordada: true } sugerencia) UnirGrupo(linea, sugerencia.Examenes);
        return _uniones.Values.Sum() - antes;
    }

    /// <summary>
    /// Exámenes pendientes que completan la línea: el mismo perfil para otros pacientes, los que se llaman igual,
    /// los que se unieron antes con ese laboratorio o, al final, los de nombre parecido.
    /// </summary>
    public SugerenciaExamenes? Sugerir(LineaCompraVM linea)
    {
        if (Falta(linea) <= 0m) return null;
        var hayRecuerdo = _recuerdos.TryGetValue(linea.CodLinea, out var recuerdo);
        var recordarPerfil = hayRecuerdo && recuerdo.EsPerfil;

        if (EsPerfil(linea) || (linea.Cantidad <= 1m && recordarPerfil))
        {
            var yaUnido = UnidosA(linea.CodLinea).GroupBy(x => x.Examen.CodFactura)
                .Select(g => g.Select(x => Clave(x.Examen)).Distinct().ToList()).MaxBy(x => x.Count);
            var claves = yaUnido ?? (recordarPerfil ? recuerdo.Claves : null);
            if (claves is not null)
                return MismoPerfil(linea, claves) is { Count: > 0 } perfil ? new(perfil, true, yaUnido is null) : null;
        }

        if (PorNombre(linea, exacto: true) is { Count: > 0 } iguales) return new(iguales, false, false);
        if (hayRecuerdo && !recuerdo.EsPerfil &&
            Completar(linea, Libres(linea).Where(x => recuerdo.Claves.Contains(Clave(x)))) is { Count: > 0 } recordados)
            return new(recordados, false, true);
        return PorNombre(linea, exacto: false) is { Count: > 0 } parecidos ? new(parecidos, false, false) : null;
    }

    private List<ExamenExternoVM> Libres(LineaCompraVM linea) =>
        Datos.Examenes.Where(x => Restante(x) > 0m && Unido(linea.CodLinea, x.CodLinea) == 0m).ToList();

    private List<ExamenExternoVM> PorNombre(LineaCompraVM linea, bool exacto)
    {
        if (Falta(linea) <= 0m) return [];
        var libres = Libres(linea).Where(x => Coincide(linea, x, exacto)).ToList();
        // Solo parecidos: se propone un único tipo de examen, no una mezcla.
        if (!exacto && Ordenar(linea, libres).FirstOrDefault() is { } primero)
            libres = libres.Where(x => Clave(x) == Clave(primero)).ToList();
        return Completar(linea, libres);
    }

    private List<ExamenExternoVM> Completar(LineaCompraVM linea, IEnumerable<ExamenExternoVM> examenes)
    {
        var falta = Falta(linea);
        var elegidos = new List<ExamenExternoVM>();
        foreach (var x in Ordenar(linea, examenes))
        {
            if (falta <= 0m) break;
            elegidos.Add(x);
            falta -= Restante(x);
        }
        return elegidos;
    }

    /// <summary>Pacientes que tienen pendientes todos los exámenes del perfil y todavía no están en la línea.</summary>
    private List<ExamenExternoVM> MismoPerfil(LineaCompraVM linea, List<string> claves)
    {
        var enLinea = UnidosA(linea.CodLinea).Select(x => x.Examen.CodFactura).ToHashSet();
        var falta = Falta(linea);
        var elegidos = new List<ExamenExternoVM>();
        foreach (var venta in Ordenar(linea, Libres(linea).Where(x => !enLinea.Contains(x.CodFactura) && claves.Contains(Clave(x))))
                     .GroupBy(x => x.CodFactura))
        {
            if (falta <= 0m) break;
            var porExamen = venta.GroupBy(Clave).Select(g => g.Sum(Restante)).ToList();
            if (porExamen.Count < claves.Count) continue;
            elegidos.AddRange(venta);
            falta -= porExamen.Max();
        }
        return elegidos;
    }

    /// <summary>Con qué se unió cada producto la última vez. En un perfil se recuerda el grupo de exámenes de un paciente.</summary>
    private static Dictionary<string, (List<string> Claves, bool EsPerfil)> Recordar(List<UnionAnterior> anteriores)
    {
        var recuerdos = new Dictionary<string, (List<string>, bool)>();
        foreach (var linea in anteriores.GroupBy(x => (x.CodCompra, x.CodLineaCompra)).OrderByDescending(g => g.Key.CodCompra))
        {
            var producto = NombreProducto(linea.First().Producto, linea.Select(x => x.Mascota));
            var porPaciente = linea.GroupBy(x => x.CodFactura)
                .Select(g => g.Select(x => Normalizar(NombreBase(x.Examen))).Distinct().ToList()).ToList();
            var completo = porPaciente.MaxBy(x => x.Count)!;
            if (producto.Length > 0)
                recuerdos.TryAdd(producto, completo.Count > 1 ? (completo, true) : (porPaciente.SelectMany(x => x).Distinct().ToList(), false));
        }
        return recuerdos;
    }

    // "PERFIL RENAL LUNA" y "Perfil renal - Rocky" son el mismo producto para pacientes distintos.
    private static string NombreProducto(string descripcion, IEnumerable<string> mascotas)
    {
        var nombre = Palabras(descripcion);
        foreach (var mascota in mascotas.Select(Palabras).Where(x => x.Length >= 5).Distinct())
            nombre = nombre.Replace(mascota, " ");
        return nombre.Trim();
    }

    private static string Palabras(string texto) => $" {Regex.Replace(Normalizar(texto), @"[\W_]+", " ").Trim()} ";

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
