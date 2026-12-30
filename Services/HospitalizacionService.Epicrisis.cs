using HosvetKardex.Web.Models;
using Microsoft.Extensions.Logging;

namespace HosvetKardex.Web.Services;

public partial class HospitalizacionService
{
    /// <summary>
    /// Órdenes de la sucursal con hospitalización o cirugía, también las que tienen hojas o registros de quirófano
    /// sin que nadie llenara el ingreso o el protocolo. Con <paramref name="busqueda"/> se busca en todas, no solo
    /// en las 150 más recientes.
    /// </summary>
    public async Task<List<OrdenHospitalizacionColaDto>> ObtenerOrdenesParaEpicrisisAsync(int? idLocalidad = null, string? busqueda = null)
    {
        if (!_session.IsAuthenticated) return [];
        await AsegurarTablaIngresoHospitalizacionAsync();
        var loc = idLocalidad is > 0 ? idLocalidad.Value : (_session.Localidad > 0 ? _session.Localidad : 1);
        busqueda = busqueda?.Trim().TrimStart('#');

        // Las hojas no tienen índice por orden: se recorren una sola vez, y solo desde la primera orden que existe.
        // Abrir una hoja ya crea sus filas vacías, así que cuentan únicamente las que tienen algo escrito.
        var sql = $"""
            DECLARE @Primera int = (SELECT MIN(ordenAten_id) FROM dbo.vt_ordenAtencion);
            WITH Hojas AS (
                SELECT idorden AS Id FROM dbo.hvt_bloque1ficha WHERE idorden >= @Primera AND LTRIM(ISNULL(medicacion, '')) <> ''
                UNION SELECT idorden FROM dbo.hvt_bloque2ficha WHERE idorden >= @Primera AND LTRIM(ISNULL(alimentacion, '')) <> ''
                UNION SELECT idorden FROM dbo.hvt_bloque3ficha WHERE idorden >= @Primera AND LTRIM(ISNULL(fluidoterapia, '')) <> ''
                UNION SELECT idorden FROM dbo.hvt_ficha_hospitalizacion_detalle
                UNION SELECT b.idorden FROM dbo.hvt_bloqueMonitoreo b WHERE b.idorden >= @Primera AND {EpicrisisLector.TieneHoras("b")}
                UNION SELECT idOrdenAtencion FROM dbo.qvt_enfSignosVitales WHERE idOrdenAtencion >= @Primera AND (temp > 0 OR pulso > 0)
                UNION SELECT id_orden FROM dbo.clin_paso_turno
            ),
            Quirofano AS (
                SELECT idOrden AS Id FROM dbo.qvt_Protocolo
                UNION SELECT orden FROM dbo.qvt_preanestesia
                UNION SELECT idOrden FROM dbo.qvt_RegistroAnestesia
                UNION SELECT id_orden FROM dbo.qvt_monitorizacion_anestesia
                UNION SELECT id_orden FROM dbo.qvt_ingresocirugia
                UNION SELECT idOrden FROM dbo.qvt_recuperacion
                UNION SELECT idOrden FROM dbo.qvt_post_operatorio
            )
            SELECT TOP (150)
                o.ordenAten_id AS OrdenAtencionId,
                p.mas_nhcl AS Nhcl,
                ISNULL(NULLIF(o.ordenAten_folioEmpresa, 0), o.ordenAten_id) AS FolioOrden,
                ISNULL(NULLIF(p.mas_folioEmpresa, 0), p.mas_nhcl) AS FolioNhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) AS Cliente,
                RTRIM(ISNULL(e.especie_descripcion, 'No definida')) AS Especie,
                RTRIM(ISNULL(p.mas_sexo, '')) AS Sexo,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                COALESCE(ing.fechaIngreso, o.ordenAten_fecha) AS FechaOrden,
                RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                RTRIM(ISNULL(o.ordenAten_etapa, 'Hospitalización')) AS Etapa,
                ing.idJaula AS JaulaId,
                ISNULL(ing.ubicacionJaula, '') AS JaulaCodigo,
                CAST(CASE WHEN ing.id IS NOT NULL THEN 1 ELSE 0 END AS bit) AS YaIngresado,
                caso.Hospitalizacion AS RequiereHospitalizacion,
                caso.Cirugia AS RequiereCirugia,
                caso.Alta AS TieneAlta
            FROM dbo.vt_ordenAtencion o
            INNER JOIN dbo.vt_localidades loc ON loc.loc_id = o.ordenAten_idlocalidad
                AND loc.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            LEFT JOIN Hojas hoja ON hoja.Id = o.ordenAten_id
            LEFT JOIN Quirofano quirofano ON quirofano.Id = o.ordenAten_id
            OUTER APPLY (
                SELECT TOP 1 h.id, h.idJaula, h.ubicacionJaula, h.fechaIngreso
                FROM dbo.hvt_ingresoHospitalizacion h
                WHERE h.idOrden = o.ordenAten_id
                ORDER BY h.id DESC
            ) ing
            CROSS APPLY (
                SELECT
                    CAST(CASE WHEN ing.id IS NOT NULL OR hoja.Id IS NOT NULL
                               OR EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = o.ordenAten_id AND fm.med_requiereHospitalizacion = 1)
                              THEN 1 ELSE 0 END AS bit) AS Hospitalizacion,
                    CAST(CASE WHEN quirofano.Id IS NOT NULL
                               OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias a WHERE a.id_orden = o.ordenAten_id AND a.estado = 'A')
                              THEN 1 ELSE 0 END AS bit) AS Cirugia,
                    CAST(CASE WHEN ISNULL(o.cierrehospi, 'N') = 'S'
                               OR EXISTS (SELECT 1 FROM dbo.qvt_formulario_alta fa WHERE fa.idOrden = o.ordenAten_id)
                               OR EXISTS (SELECT 1 FROM dbo.vt_epicrisis ep WHERE ep.IdOrden = o.ordenAten_id AND ep.FechaEgreso IS NOT NULL)
                              THEN 1 ELSE 0 END AS bit) AS Alta
            ) caso
            WHERE o.ordenAten_idlocalidad = @Loc
              AND (caso.Hospitalizacion = 1 OR caso.Cirugia = 1
                   OR EXISTS (SELECT 1 FROM dbo.vt_epicrisis ep WHERE ep.IdOrden = o.ordenAten_id))
              AND (@Busqueda = ''
                   OR p.mas_nombre LIKE @Patron
                   OR LTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, '')) LIKE @Patron
                   OR LTRIM(ISNULL(c.pa_nombres, '') + ' ' + ISNULL(c.pa_apellidos, '')) LIKE @Patron
                   OR CAST(ISNULL(NULLIF(o.ordenAten_folioEmpresa, 0), o.ordenAten_id) AS varchar(20)) = @Busqueda
                   OR CAST(ISNULL(NULLIF(p.mas_folioEmpresa, 0), p.mas_nhcl) AS varchar(20)) = @Busqueda)
            ORDER BY caso.Alta, COALESCE(ing.fechaIngreso, o.ordenAten_fecha) DESC, o.ordenAten_id DESC
            """;

        var lectura = _db.QueryAsync<OrdenHospitalizacionColaDto>(sql, new
        {
            Loc = loc,
            UsuarioEmpresa = _session.IdUser,
            Busqueda = busqueda ?? string.Empty,
            Patron = $"%{busqueda?.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]")}%"
        });
        var reloj = await RelojServidor.LeerAsync(_db);
        var ordenes = (await lectura).ToList();
        foreach (var orden in ordenes) orden.FechaOrden = reloj.HoraClinica(orden.FechaOrden);
        return ordenes;
    }

    /// <summary>
    /// Reúne en solo lectura todo lo que la orden tiene registrado en hospitalización, quirófano, exámenes y
    /// alta, junto con las notas de la epicrisis.
    /// </summary>
    public async Task<EpicrisisResumenCompletoDto> ObtenerEpicrisisCompletaAsync(int idOrden, int nhcl)
    {
        // Ecuador no cambia de hora; el servidor donde se publica puede estar en otra zona.
        var resumen = new EpicrisisResumenCompletoDto { IdOrden = idOrden, Nhcl = nhcl, LeidoEl = DateTime.UtcNow.AddHours(-5) };
        if (idOrden <= 0) return resumen;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);

        var empresa = _db.ExecuteScalarAsync<int>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser });
        var reloj = await RelojServidor.LeerAsync(_db);
        var cabecera = await LeerCabeceraEpicrisisAsync(resumen, reloj);

        var lector = new EpicrisisLector(_db, _logger, idOrden, resumen.Advertencias, new
        {
            IdOrden = idOrden,
            resumen.Nhcl,
            IdEmpresa = await empresa,
            Desde = resumen.FechaOrden?.Date ?? resumen.LeidoEl.Date
        }, reloj);
        var datos = new EpicrisisDatos
        {
            ObservacionPaciente = cabecera?.Texto("Observacion") ?? "",
            TipoSangre = cabecera?.Texto("TipoSangre") ?? "",
            InicioRecuperacion = cabecera?.Fecha("InicioRecuperacion"),
            FinRecuperacion = cabecera?.Fecha("FinRecuperacion")
        };
        EpicrisisDto? guardada = null;
        await Task.WhenAll(
            lector.LeerAsync(datos),
            lector.LeerAsync("Ingreso a hospitalización", async () => resumen.Ingreso = await _db.QueryFirstOrDefaultAsync<IngresoHospitalizacionDto>("""
                IF OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NOT NULL
                    SELECT TOP 1 id AS Id, idOrden AS IdOrden, nhcl AS Nhcl, idJaula AS IdJaula, fechaIngreso AS FechaIngreso,
                           ISNULL(ubicacionJaula, '') AS UbicacionJaula, ISNULL(indicaciones, '') AS Indicaciones,
                           ISNULL(hidratacionFluidoterapia, '') AS HidratacionFluidoterapia, ISNULL(dietaCuidados, '') AS DietaCuidados
                    FROM dbo.hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden ORDER BY id DESC
                """, new { IdOrden = idOrden })),
            lector.LeerAsync("Formulario de alta", async () => resumen.Alta = await _db.QueryFirstOrDefaultAsync<EpicrisisAltaDto>("""
                SELECT TOP 1 a.fecha_ing AS Fecha, ISNULL(a.cuidadosgenerales, '') AS CuidadosGenerales,
                       ISNULL(a.permitido, '') AS Permitido, ISNULL(a.nopermitido, '') AS NoPermitido,
                       ISNULL(a.dieta, '') AS Dieta, ISNULL(a.medicacion, '') AS Medicacion,
                       CAST(ISNULL(a.fallecio, 0) AS bit) AS Fallecio, a.fecha_fallecimiento AS FechaFallecimiento,
                       ISNULL(a.tipo_fallecimiento, '') AS TipoFallecimiento, ISNULL(a.causa_fallecimiento, '') AS CausaFallecimiento,
                       ISNULL(a.circunstancias_fallecimiento, '') AS CircunstanciasFallecimiento,
                       ISNULL(a.disposicion_cuerpo, '') AS DisposicionCuerpo,
                       ISNULL(a.observaciones_fallecimiento, '') AS ObservacionesFallecimiento
                FROM dbo.qvt_formulario_alta a WHERE a.idOrden = @IdOrden ORDER BY a.id DESC
                """, new { IdOrden = idOrden })),
            lector.LeerAsync("Epicrisis guardada", async () => guardada = await LeerEpicrisisGuardadaAsync(idOrden)));
        if (resumen.Ingreso is { FechaIngreso: DateTime ingreso }) resumen.Ingreso.FechaIngreso = reloj.HoraClinica(ingreso);
        if (resumen.Alta is { Fecha: DateTime alta }) resumen.Alta.Fecha = reloj.HoraClinica(alta);

        resumen.Anamnesis = datos.FichaMedica.Select(f => new EpicrisisAnamnesisResumenDto
        {
            Motivo = f.Texto("Motivo"),
            Anamnesis = f.Texto("Anamnesis"),
            Objetivo = f.Texto("Objetivo"),
            Analisis = f.Texto("Analisis"),
            Plan = f.Texto("PlanClinico"),
            Tratamiento = f.Texto("Tratamiento"),
            Recomendaciones = f.Texto("Recomendaciones"),
            Pronostico = f.Texto("Pronostico"),
            Peso = f.Numero("Peso") ?? 0,
            Temperatura = f.Numero("Temperatura") ?? 0,
            FrecuenciaCardiaca = f.Entero("FrecuenciaCardiaca"),
            FrecuenciaRespiratoria = f.Entero("FrecuenciaRespiratoria")
        }).FirstOrDefault();

        resumen.Epicrisis = guardada ?? new EpicrisisDto
        {
            IdOrden = idOrden,
            Nhcl = resumen.Nhcl,
            CondicionEgreso = resumen.Alta?.Fallecio == true ? "Fallecido" : "Estable",
            MedicoResponsable = resumen.MedicoTratante.Length > 0 ? resumen.MedicoTratante : _session.NombreUsuario,
            // Sin formulario de alta el paciente sigue hospitalizado: no se propone fecha de egreso, porque
            // guardarla lo movería a la lista de egresados.
            FechaEgreso = resumen.FechaAlta
        };

        new EpicrisisDocumento(resumen, datos, _logger).Construir();
        return resumen;
    }

    /// <summary>
    /// Guarda solo lo que cambió desde que se abrió la epicrisis, sobre lo que haya en ese momento: si otra
    /// persona guardó notas entretanto, no se pierden. Devuelve el registro como quedó.
    /// </summary>
    public async Task<EpicrisisDto> GuardarEpicrisisAsync(EpicrisisDto editada, EpicrisisDto leida, int idUsuario)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, editada.IdOrden);
        var dto = await LeerEpicrisisGuardadaAsync(editada.IdOrden);
        if (dto is null) dto = editada.Copiar();
        else dto.AplicarCambios(leida, editada);

        await _db.ExecuteAsync("""
            MERGE dbo.vt_epicrisis WITH (HOLDLOCK) AS destino
            USING (SELECT @IdOrden AS IdOrden) AS origen
            ON destino.IdOrden = origen.IdOrden
            WHEN MATCHED THEN
                UPDATE SET
                    Nhcl = @Nhcl,
                    IdEmpresa = @IdEmpresa,
                    ResumenIngreso = @ResumenIngreso,
                    EvolucionHospitalaria = @EvolucionHospitalaria,
                    ProcedimientosRealizados = @ProcedimientosRealizados,
                    TratamientoIntrahospitalario = @TratamientoIntrahospitalario,
                    Complicaciones = @Complicaciones,
                    CondicionEgreso = @CondicionEgreso,
                    IndicacionesAlta = @IndicacionesAlta,
                    RecomendacionesDieta = @RecomendacionesDieta,
                    ProximoControl = @ProximoControl,
                    MedicoResponsable = @MedicoResponsable,
                    FechaEgreso = @FechaEgreso,
                    ObservacionesAdicionales = @ObservacionesAdicionales,
                    IdUsuario = @IdUsuario,
                    FechaActualizacion = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN
                INSERT (
                    IdOrden, Nhcl, IdEmpresa, ResumenIngreso, EvolucionHospitalaria,
                    ProcedimientosRealizados, TratamientoIntrahospitalario, Complicaciones,
                    CondicionEgreso, IndicacionesAlta, RecomendacionesDieta, ProximoControl,
                    MedicoResponsable, FechaEgreso, ObservacionesAdicionales, IdUsuario
                ) VALUES (
                    @IdOrden, @Nhcl, @IdEmpresa, @ResumenIngreso, @EvolucionHospitalaria,
                    @ProcedimientosRealizados, @TratamientoIntrahospitalario, @Complicaciones,
                    @CondicionEgreso, @IndicacionesAlta, @RecomendacionesDieta, @ProximoControl,
                    @MedicoResponsable, @FechaEgreso, @ObservacionesAdicionales, @IdUsuario
                );
            """, new
        {
            dto.IdOrden,
            dto.Nhcl,
            IdEmpresa = _session.EmpresaId,
            dto.ResumenIngreso,
            dto.EvolucionHospitalaria,
            dto.ProcedimientosRealizados,
            dto.TratamientoIntrahospitalario,
            dto.Complicaciones,
            dto.CondicionEgreso,
            dto.IndicacionesAlta,
            dto.RecomendacionesDieta,
            dto.ProximoControl,
            dto.MedicoResponsable,
            dto.FechaEgreso,
            dto.ObservacionesAdicionales,
            IdUsuario = idUsuario
        });
        return dto;
    }

    private Task<EpicrisisDto?> LeerEpicrisisGuardadaAsync(int idOrden) => _db.QueryFirstOrDefaultAsync<EpicrisisDto>("""
        SELECT IdOrden, Nhcl,
               ISNULL(ResumenIngreso, '') AS ResumenIngreso, ISNULL(EvolucionHospitalaria, '') AS EvolucionHospitalaria,
               ISNULL(ProcedimientosRealizados, '') AS ProcedimientosRealizados,
               ISNULL(TratamientoIntrahospitalario, '') AS TratamientoIntrahospitalario,
               ISNULL(Complicaciones, '') AS Complicaciones, ISNULL(CondicionEgreso, 'Estable') AS CondicionEgreso,
               ISNULL(IndicacionesAlta, '') AS IndicacionesAlta, ISNULL(RecomendacionesDieta, '') AS RecomendacionesDieta,
               ProximoControl, ISNULL(MedicoResponsable, '') AS MedicoResponsable, FechaEgreso,
               ISNULL(ObservacionesAdicionales, '') AS ObservacionesAdicionales
        FROM dbo.vt_epicrisis WHERE IdOrden = @IdOrden
        """, new { IdOrden = idOrden });

    private async Task<FilaClinica?> LeerCabeceraEpicrisisAsync(EpicrisisResumenCompletoDto resumen, RelojServidor reloj)
    {
        var filas = await _db.QueryAsync<dynamic>("""
            SELECT TOP 1
                o.ordenAten_nhcl AS Nhcl, o.ordenAten_fecha AS FechaOrden, l.loc_descripcion AS Sucursal,
                o.ordenAten_fechaInicioRecuperacion AS InicioRecuperacion, o.ordenAten_fechaFinRecuperacion AS FinRecuperacion,
                p.mas_nombre AS Paciente, p.mas_fechanace AS Nacimiento, p.mas_microchip AS Microchip,
                p.mas_tipo_sangre AS TipoSangre, p.mas_observacion AS Observacion, p.mas_castrado AS Castrado,
                CASE RTRIM(ISNULL(p.mas_sexo, '')) WHEN 'M' THEN N'Macho' WHEN 'H' THEN N'Hembra' WHEN 'I' THEN N'Sexo indeterminado' ELSE p.mas_sexo END AS Sexo,
                e.especie_descripcion AS Especie, r.des_raza AS Raza,
                LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) AS Propietario, c.pa_cedula AS Cedula,
                COALESCE(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), c.pa_telefono) AS Telefono,
                u.user_nombre AS Medico
            FROM dbo.vt_ordenAtencion o
            LEFT JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
            LEFT JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r ON r.id_raza = p.mas_raza
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            WHERE o.ordenAten_id = @IdOrden
            """, new { resumen.IdOrden });
        if (filas.FirstOrDefault() is not IDictionary<string, object> datos) return null;

        var fila = new FilaClinica(datos, reloj);
        if (fila.Entero("Nhcl") > 0) resumen.Nhcl = fila.Entero("Nhcl");
        resumen.FechaOrden = fila.Fecha("FechaOrden");
        resumen.Sucursal = fila.Texto("Sucursal");
        resumen.PacienteNombre = fila.Texto("Paciente");
        resumen.Especie = fila.Texto("Especie");
        resumen.Raza = fila.Texto("Raza");
        resumen.Sexo = (fila.Texto("Sexo"), fila.Marcado("Castrado")) switch
        {
            ("Hembra", true) => "Hembra (esterilizada)",
            ({ Length: > 0 } sexo, true) => $"{sexo} (esterilizado)",
            var (sexo, _) => sexo
        };
        resumen.Edad = EdadEn(fila.Fecha("Nacimiento"), resumen.FechaOrden);
        resumen.Microchip = fila.Texto("Microchip");
        resumen.PropietarioNombre = fila.Texto("Propietario");
        resumen.PropietarioCedula = fila.Texto("Cedula");
        resumen.PropietarioTelefono = fila.Texto("Telefono");
        resumen.MedicoTratante = fila.Texto("Medico");
        return fila;
    }

    /// <summary>Edad que tenía el paciente en la atención, no la de hoy.</summary>
    private static string EdadEn(DateTime? nacimiento, DateTime? fecha)
    {
        if (nacimiento is not DateTime n || fecha is not DateTime f || n.Date > f.Date) return "";
        var meses = (f.Year - n.Year) * 12 + f.Month - n.Month - (f.Day < n.Day ? 1 : 0);
        if (meses < 1) return (f.Date - n.Date).Days is 1 ? "1 día" : $"{(f.Date - n.Date).Days} días";
        var (anios, resto) = (meses / 12, meses % 12);
        return string.Join(" y ", new[]
        {
            anios == 0 ? "" : anios == 1 ? "1 año" : $"{anios} años",
            resto == 0 ? "" : resto == 1 ? "1 mes" : $"{resto} meses"
        }.Where(x => x.Length > 0));
    }
}
