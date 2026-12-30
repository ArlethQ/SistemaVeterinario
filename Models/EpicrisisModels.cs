namespace HosvetKardex.Web.Models;

/// <summary>Los ocho apartados de la epicrisis. En cada uno el médico puede agregar una nota.</summary>
public enum CampoEpicrisis
{
    ResumenIngreso = 1,
    EvolucionHospitalaria = 2,
    ProcedimientosRealizados = 3,
    TratamientoIntrahospitalario = 4,
    Complicaciones = 5,
    IndicacionesAlta = 6,
    RecomendacionesDieta = 7,
    ObservacionesAdicionales = 8
}

/// <summary>Lo único que se guarda en vt_epicrisis: los datos de egreso y las notas del médico.</summary>
public sealed class EpicrisisDto
{
    public int Id { get; set; }
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string ResumenIngreso { get; set; } = string.Empty;
    public string EvolucionHospitalaria { get; set; } = string.Empty;
    public string ProcedimientosRealizados { get; set; } = string.Empty;
    public string TratamientoIntrahospitalario { get; set; } = string.Empty;
    public string Complicaciones { get; set; } = string.Empty;
    public string CondicionEgreso { get; set; } = "Estable";
    public string IndicacionesAlta { get; set; } = string.Empty;
    public string RecomendacionesDieta { get; set; } = string.Empty;
    public DateTime? ProximoControl { get; set; }
    public string MedicoResponsable { get; set; } = string.Empty;
    public DateTime? FechaEgreso { get; set; }
    public string ObservacionesAdicionales { get; set; } = string.Empty;

    public string Nota(CampoEpicrisis campo) => campo switch
    {
        CampoEpicrisis.ResumenIngreso => ResumenIngreso,
        CampoEpicrisis.EvolucionHospitalaria => EvolucionHospitalaria,
        CampoEpicrisis.ProcedimientosRealizados => ProcedimientosRealizados,
        CampoEpicrisis.TratamientoIntrahospitalario => TratamientoIntrahospitalario,
        CampoEpicrisis.Complicaciones => Complicaciones,
        CampoEpicrisis.IndicacionesAlta => IndicacionesAlta,
        CampoEpicrisis.RecomendacionesDieta => RecomendacionesDieta,
        _ => ObservacionesAdicionales
    } ?? string.Empty;

    public void AsignarNota(CampoEpicrisis campo, string? texto)
    {
        texto ??= string.Empty;
        switch (campo)
        {
            case CampoEpicrisis.ResumenIngreso: ResumenIngreso = texto; break;
            case CampoEpicrisis.EvolucionHospitalaria: EvolucionHospitalaria = texto; break;
            case CampoEpicrisis.ProcedimientosRealizados: ProcedimientosRealizados = texto; break;
            case CampoEpicrisis.TratamientoIntrahospitalario: TratamientoIntrahospitalario = texto; break;
            case CampoEpicrisis.Complicaciones: Complicaciones = texto; break;
            case CampoEpicrisis.IndicacionesAlta: IndicacionesAlta = texto; break;
            case CampoEpicrisis.RecomendacionesDieta: RecomendacionesDieta = texto; break;
            default: ObservacionesAdicionales = texto; break;
        }
    }

    public EpicrisisDto Copiar() => (EpicrisisDto)MemberwiseClone();

    public bool TieneCambios(EpicrisisDto original) =>
        Enum.GetValues<CampoEpicrisis>().Any(campo => Nota(campo) != original.Nota(campo))
        || CondicionEgreso != original.CondicionEgreso
        || MedicoResponsable != original.MedicoResponsable
        || FechaEgreso != original.FechaEgreso
        || ProximoControl != original.ProximoControl;

    /// <summary>
    /// Trae a este registro solo lo que cambió entre <paramref name="leida"/> y <paramref name="editada"/>:
    /// así no se borra lo que otra persona guardó mientras la epicrisis estaba abierta.
    /// </summary>
    public void AplicarCambios(EpicrisisDto leida, EpicrisisDto editada)
    {
        foreach (var campo in Enum.GetValues<CampoEpicrisis>())
            if (editada.Nota(campo) != leida.Nota(campo))
                AsignarNota(campo, editada.Nota(campo));
        if (editada.CondicionEgreso != leida.CondicionEgreso) CondicionEgreso = editada.CondicionEgreso;
        if (editada.MedicoResponsable != leida.MedicoResponsable) MedicoResponsable = editada.MedicoResponsable;
        if (editada.FechaEgreso != leida.FechaEgreso) FechaEgreso = editada.FechaEgreso;
        if (editada.ProximoControl != leida.ProximoControl) ProximoControl = editada.ProximoControl;
    }
}

public sealed class EpicrisisAnamnesisResumenDto
{
    public string Motivo { get; set; } = string.Empty;
    public string Anamnesis { get; set; } = string.Empty;
    public string Objetivo { get; set; } = string.Empty;
    public string Analisis { get; set; } = string.Empty;
    public string Plan { get; set; } = string.Empty;
    public string Tratamiento { get; set; } = string.Empty;
    public string Recomendaciones { get; set; } = string.Empty;
    public decimal Peso { get; set; }
    public decimal Temperatura { get; set; }
    public int FrecuenciaCardiaca { get; set; }
    public int FrecuenciaRespiratoria { get; set; }
    public string Pronostico { get; set; } = string.Empty;
}

public sealed class EpicrisisAltaDto
{
    public DateTime? Fecha { get; set; }
    public string CuidadosGenerales { get; set; } = string.Empty;
    public string Permitido { get; set; } = string.Empty;
    public string NoPermitido { get; set; } = string.Empty;
    public string Dieta { get; set; } = string.Empty;
    public string Medicacion { get; set; } = string.Empty;
    public bool Fallecio { get; set; }
    public DateTime? FechaFallecimiento { get; set; }
    public string TipoFallecimiento { get; set; } = string.Empty;
    public string CausaFallecimiento { get; set; } = string.Empty;
    public string CircunstanciasFallecimiento { get; set; } = string.Empty;
    public string DisposicionCuerpo { get; set; } = string.Empty;
    public string ObservacionesFallecimiento { get; set; } = string.Empty;
}

public sealed class EpicrisisResumenCompletoDto
{
    public int IdOrden { get; set; }
    public int Nhcl { get; set; }
    public string PacienteNombre { get; set; } = string.Empty;
    public string Especie { get; set; } = string.Empty;
    public string Raza { get; set; } = string.Empty;
    public string Sexo { get; set; } = string.Empty;
    public string Edad { get; set; } = string.Empty;
    public string Microchip { get; set; } = string.Empty;
    public string PropietarioNombre { get; set; } = string.Empty;
    public string PropietarioCedula { get; set; } = string.Empty;
    public string PropietarioTelefono { get; set; } = string.Empty;
    public string MedicoTratante { get; set; } = string.Empty;
    public string Sucursal { get; set; } = string.Empty;
    public DateTime? FechaOrden { get; set; }
    public IngresoHospitalizacionDto? Ingreso { get; set; }
    public EpicrisisAnamnesisResumenDto? Anamnesis { get; set; }
    public EpicrisisAltaDto? Alta { get; set; }
    /// <summary>Hora de la clínica al reunir los datos. Mientras no hay egreso, la estancia se cuenta hasta aquí.</summary>
    public DateTime LeidoEl { get; set; }
    public bool TieneHospitalizacion { get; set; }
    /// <summary>Hay registros de quirófano; una cirugía solo programada no cuenta.</summary>
    public bool TieneCirugia { get; set; }
    /// <summary>Partes que no se pudieron leer; el resto de la epicrisis se muestra igual.</summary>
    public List<string> Advertencias { get; set; } = [];
    /// <summary>
    /// Lo registrado en los demás módulos, ordenado por apartado. La pantalla y el PDF muestran esta misma
    /// lista. Se arma en cada lectura y no se guarda en vt_epicrisis: si algo está mal, se corrige en su módulo.
    /// </summary>
    public List<EpicrisisSeccionDto> Secciones { get; set; } = [];
    /// <summary>Lo mismo en frases cortas, para el asistente de IA.</summary>
    public EpicrisisRegistradoDto Registrado { get; set; } = new();
    public EpicrisisDto Epicrisis { get; set; } = new();

    public DateTime? FechaIngreso => Ingreso?.FechaIngreso ?? FechaOrden;

    /// <summary>Salida según el formulario de alta; si el paciente falleció, la fecha del fallecimiento.</summary>
    public DateTime? FechaAlta => Alta is { Fallecio: true } ? Alta.FechaFallecimiento ?? Alta.Fecha : Alta?.Fecha;

    public int? DiasEstancia
    {
        get
        {
            var fin = Epicrisis.FechaEgreso ?? FechaAlta ?? LeidoEl;
            return FechaIngreso is DateTime inicio && fin.Date >= inicio.Date ? (fin.Date - inicio.Date).Days + 1 : null;
        }
    }

    public string Titulo => (TieneHospitalizacion, TieneCirugia) switch
    {
        (true, true) => "Epicrisis de hospitalización y cirugía",
        (false, true) => "Epicrisis de cirugía",
        (true, false) => "Epicrisis de hospitalización",
        _ => "Epicrisis"
    };
}

/// <summary>Apartado de la epicrisis con todo lo registrado en los demás módulos.</summary>
public sealed class EpicrisisSeccionDto
{
    public CampoEpicrisis Campo { get; init; }
    public int Numero => (int)Campo;
    public string Titulo { get; init; } = string.Empty;
    /// <summary>Nombre breve para el índice de la pantalla.</summary>
    public string TituloCorto { get; init; } = string.Empty;
    /// <summary>Ejemplo de lo que el médico puede anotar.</summary>
    public string Ayuda { get; init; } = string.Empty;
    public List<EpicrisisBloqueDto> Bloques { get; init; } = [];
}

/// <summary>
/// Parte de un apartado (una cirugía, los signos vitales, la receta...). Puede llevar un texto, datos con
/// etiqueta, una tabla y otras partes dentro.
/// </summary>
public sealed class EpicrisisBloqueDto
{
    public string Titulo { get; init; } = string.Empty;
    /// <summary>Fecha, responsable u otro dato corto que acompaña al título.</summary>
    public string Detalle { get; init; } = string.Empty;
    public string Estado { get; init; } = string.Empty;
    public string Texto { get; init; } = string.Empty;
    public List<EpicrisisValorDto> Valores { get; init; } = [];
    /// <summary>Muestra los datos como recuadros (constantes vitales) y no como lista.</summary>
    public bool Mosaico { get; init; }
    public List<EpicrisisColumnaDto> Columnas { get; init; } = [];
    public List<string[]> Filas { get; init; } = [];
    /// <summary>Ayuda para quien usa el sistema; no sale en el PDF.</summary>
    public string Aclaracion { get; init; } = string.Empty;
    /// <summary>Detalle extenso: en pantalla aparece plegado y en el PDF va como anexo al final.</summary>
    public bool Anexo { get; init; }
    public List<EpicrisisBloqueDto> Partes { get; init; } = [];

    public bool TieneContenido => Texto.Length > 0 || Valores.Count > 0 || Filas.Count > 0 || Partes.Count > 0;

    /// <summary>Hoja de 24 horas: letra más pequeña y columnas estrechas.</summary>
    public bool EsMatriz => Columnas.Count > 20;

    /// <summary>Color del estado, igual en la pantalla y en el PDF: ok, alerta, grave o neutro.</summary>
    public string Tono => Estado switch
    {
        "Realizada" or "Realizado" or "Completada" => "ok",
        "En curso" or "Con registros, sin protocolo" or "Pendiente" => "alerta",
        "Suspendida" or "Reacción adversa" => "grave",
        _ => "neutro"
    };
}

public sealed record EpicrisisValorDto(string Etiqueta, string Texto)
{
    /// <summary>No cabe junto a otro dato: ocupa todo el ancho.</summary>
    public bool Largo => Texto.Length > 60 || Texto.Contains('\n');
}

/// <param name="Ancho">Ancho relativo frente a las demás columnas de la tabla.</param>
public sealed record EpicrisisColumnaDto(string Titulo, float Ancho);

public sealed class EpicrisisDatoRegistradoDto
{
    public string Fuente { get; set; } = string.Empty;
    public string Texto { get; set; } = string.Empty;
}

public sealed class EpicrisisRegistradoDto
{
    public List<EpicrisisDatoRegistradoDto> ResumenIngreso { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> EvolucionHospitalaria { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> ProcedimientosRealizados { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> TratamientoIntrahospitalario { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> Complicaciones { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> IndicacionesAlta { get; set; } = [];
    public List<EpicrisisDatoRegistradoDto> RecomendacionesDieta { get; set; } = [];
}
