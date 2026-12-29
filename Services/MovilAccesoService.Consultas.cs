using System.Globalization;
using Dapper;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    public sealed class AlcanceMovil
    {
        public int IdVinculo { get; set; }
        public int IdAcceso { get; set; }
        public int IdEmpresa { get; set; }
        public int PaCodigo { get; set; }
    }

    private const string TutorMovilSql = """
        FROM dbo.vt_clientes_movil_vinculo v
        JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado,'A')='A'
        JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND a.DebeCambiarClave=0
          AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
        JOIN dbo.EMPRESA e ON e.idEmpresa=v.IdEmpresa AND e.estado=1
        """;
    private const string MascotaMovilSql = """
        p.mas_idcliente=v.PaCodigo AND (p.idEmpresa=v.IdEmpresa OR (p.idEmpresa IS NULL AND v.IdEmpresa=1000001))
        AND p.mas_estado='A' AND ISNULL(p.fallecido,0)=0
        """;
    private const string OrdenMovilSql = """
        o.ordenAten_nhcl=@Nhcl AND (o.idEmpresa=@IdEmpresa OR
          (o.idEmpresa IS NULL AND EXISTS(SELECT 1 FROM dbo.vt_localidades loc WHERE loc.loc_id=o.ordenAten_idlocalidad AND loc.idEmpresa=@IdEmpresa)))
        AND ISNULL(o.ordenAten_estado,'A')<>'I'
        """;

    public async Task<(bool Sesion, AlcanceMovil? Alcance)> AutorizarConsultaAsync(string token, int idVinculo, int? nhcl)
    {
        if (await ObtenerCuentaAutorizadaAsync(token) is not int idAcceso) return (false, null);
        var alcance = await db.QueryFirstOrDefaultAsync<AlcanceMovil>($"""
            SELECT v.IdVinculo,v.IdAcceso,v.IdEmpresa,v.PaCodigo
            {TutorMovilSql}
            WHERE v.IdVinculo=@IdVinculo AND v.IdAcceso=@IdAcceso AND v.Estado='A'
              AND (@Nhcl IS NULL OR EXISTS(SELECT 1 FROM dbo.vt_pacientes p WHERE p.mas_nhcl=@Nhcl AND {MascotaMovilSql}))
            """, new { IdVinculo=idVinculo, IdAcceso=idAcceso, Nhcl=nhcl });
        return (true, alcance);
    }

    private static object ParametrosMovil(AlcanceMovil a, int nhcl) => new { a.IdEmpresa, a.IdVinculo, a.IdAcceso, a.PaCodigo, Nhcl=nhcl };

    // Los alias son el contrato JSON de E-ForPets; materializar evita exponer detalles de Dapper.
    private async Task<List<Dictionary<string, object?>>> FilasMovilAsync(string sql, object parametros)
    {
        var filas = await db.QueryAsync<dynamic>(sql, parametros);
        return filas.Select(f => new Dictionary<string, object?>((IDictionary<string, object?>)f)).ToList();
    }

    private const string VacunasConsultaSql = """
        FROM dbo.vt_vacunas v
        LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=v.vacuna_orden AND o.ordenAten_nhcl=v.vacuna_nhcl
        LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO=v.vacuna_idprod AND (p.IDEMPRESA=@IdEmpresa OR p.IDEMPRESA IS NULL)
        LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO sub ON sub.IDSUBTIPO=p.IDSUBTIPO
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero=v.vacuna_iduser AND u.idEmpresa=@IdEmpresa
        """;
    // Tipo histórico HDEV identifica el origen, no el procedimiento; usar también el subtipo de catálogo autorizado.
    private const string TipoDesparasitacion = """
        (UPPER(ISNULL(v.vacuna_tipo,'')) LIKE '%DESPARASIT%' OR UPPER(ISNULL(v.vacuna_tipo,'')) LIKE '%ANTIPARASIT%' OR UPPER(ISNULL(v.vacuna_tipo,'')) LIKE '%EXTERN%'
         OR (UPPER(LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))) IN ('HDEV','TUERI','') AND
             (UPPER(ISNULL(sub.DESCRIPCION COLLATE DATABASE_DEFAULT,'')) LIKE '%DESPARASIT%' OR UPPER(ISNULL(sub.DESCRIPCION COLLATE DATABASE_DEFAULT,'')) LIKE '%ANTIPARASIT%')))
        """;
    private static readonly string TipoVacunacion = $"""
        (NOT {TipoDesparasitacion} AND
          (UPPER(LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))) LIKE 'VACUN%'
           OR (UPPER(LTRIM(RTRIM(ISNULL(v.vacuna_tipo,'')))) IN ('HDEV','TUERI','') AND UPPER(LTRIM(RTRIM(ISNULL(sub.DESCRIPCION COLLATE DATABASE_DEFAULT,'')))) LIKE 'VACUN%')))
        """;
    private static readonly string AlcanceAplicacionPreventivaSql = $"""
        v.vacuna_nhcl=@Nhcl AND (v.idEmpresa=@IdEmpresa OR v.idEmpresa IS NULL)
        AND ((o.ordenAten_id IS NOT NULL AND ({OrdenMovilSql})) OR (ISNULL(v.vacuna_orden,0)=0 AND v.idEmpresa=@IdEmpresa))
        AND ISNULL(v.vacuna_estado,'A')='A'
        AND v.vacuna_fecha<DATEADD(day,1,CONVERT(date,DATEADD(hour,-5,SYSUTCDATETIME())))
        """;

    public Task<List<Dictionary<string, object?>>> DesparasitacionesAsync(AlcanceMovil a, int nhcl) => FilasMovilAsync($"""
        SELECT v.vacuna_id AS id, COALESCE(NULLIF(RTRIM(p.NOMBRE COLLATE DATABASE_DEFAULT),''),RTRIM(ISNULL(v.vacuna_tipo,'Desparasitación'))) AS nombre,
          RTRIM(ISNULL(v.vacuna_tipo,'')) AS tipo, ISNULL(CONVERT(varchar(10),v.vacuna_fecha,23),'') AS fecha,
          ISNULL(CONVERT(varchar(10),v.vacuna_revacunacion,23),'') AS proximaFecha,
          RTRIM(ISNULL(u.user_nombre,'')) AS medico, RTRIM(ISNULL(CONVERT(nvarchar(max),v.vacuna_observacion),N'')) AS observacion
        {VacunasConsultaSql}
        WHERE {AlcanceAplicacionPreventivaSql} AND {TipoDesparasitacion}
        ORDER BY v.vacuna_fecha DESC,v.vacuna_id DESC
        """, ParametrosMovil(a,nhcl));

    public Task<List<Dictionary<string, object?>>> MedicamentosAsync(AlcanceMovil a, int nhcl) => FilasMovilAsync($"""
        SELECT m.sec AS id, COALESCE(NULLIF(RTRIM(CAST(m.med_otroMedicamento AS NVARCHAR(MAX))),''),NULLIF(RTRIM(p.NOMBRE COLLATE DATABASE_DEFAULT),''),'Medicamento') AS nombre,
          CAST(ISNULL(m.med_cantidad,0) AS decimal(18,4)) AS cantidad, ISNULL(CONVERT(nvarchar(max),m.med_indicaciones),'') AS indicaciones,
          ISNULL(CONVERT(nvarchar(max),m.med_observaciones),'') AS observaciones, ISNULL(CONVERT(varchar(10),m.med_fecha,23),'') AS fecha,
          RTRIM(ISNULL(u.user_nombre,'')) AS medico
        FROM dbo.vt_medicinas m JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=m.med_id_orden AND o.ordenAten_nhcl=m.med_nhcl
        LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO=m.med_idProdu AND p.IDEMPRESA=@IdEmpresa
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero=o.ordenAten_idMedico AND u.idEmpresa=@IdEmpresa
        WHERE {OrdenMovilSql} AND ISNULL(NULLIF(RTRIM(m.med_tipo),''),'M')='M'
          AND UPPER(ISNULL(m.med_estado,'')) NOT IN ('I','ANULADO','CANCELADO')
        ORDER BY m.med_fecha DESC,m.sec DESC
        """, ParametrosMovil(a,nhcl));

    public Task<List<Dictionary<string, object?>>> HistorialAsync(AlcanceMovil a, int nhcl) => FilasMovilAsync($"""
        SELECT o.ordenAten_id AS id,o.ordenAten_id AS idOrden,CONVERT(varchar(20),CASE WHEN l.loc_id IS NOT NULL AND o.ordenAten_folioEmpresa>0 THEN o.ordenAten_folioEmpresa END) AS folioOrden,
          RTRIM(ISNULL(l.loc_descripcion,'')) AS sucursalOrden,ISNULL(CONVERT(varchar(10),o.ordenAten_fecha,23),'') AS fecha,
          RTRIM(ISNULL(u.user_nombre,'')) AS medico,RTRIM(ISNULL(e.es_descripcion,'')) AS especialidad,
          ISNULL(CONVERT(nvarchar(max),f.med_motivo),'') AS motivo,
          ISNULL(STUFF((SELECT ', '+RTRIM(dg.cie_diagnostico) FROM dbo.vt_diagnosticos d
             JOIN dbo.vt_cie10 dg ON dg.cie_codigo=d.dig_codigoDiag
             WHERE d.dig_id_orden=o.ordenAten_id AND d.dig_nhcl=@Nhcl FOR XML PATH(''),TYPE).value('.','nvarchar(max)'),1,2,''),'') AS diagnosticos,
          ISNULL(CONVERT(varchar(30),f.peso),'') AS peso,ISNULL(CONVERT(varchar(30),f.temperatura),'') AS temperatura
        FROM dbo.vt_ordenAtencion o
        LEFT JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad AND l.idEmpresa=@IdEmpresa
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero=o.ordenAten_idMedico AND u.idEmpresa=@IdEmpresa
        LEFT JOIN dbo.vt_especialidades e ON e.es_id=o.ordenAten_esp_numero
        CROSS APPLY(SELECT TOP 1 med_motivo,peso,temperatura FROM dbo.vt_fichamedica f
           WHERE f.med_orden=o.ordenAten_id AND f.med_nhcl=@Nhcl AND ISNULL(f.med_estado,'A')='A' ORDER BY f.sec DESC) f
        WHERE {OrdenMovilSql}
        ORDER BY o.ordenAten_fecha DESC,o.ordenAten_id DESC
        """, ParametrosMovil(a,nhcl));

    private const string CitaEstadoSql = """
        CASE WHEN ISNULL(CAST(c.ci_estado AS NVARCHAR(20)),'A')='I' OR UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)),'')) LIKE 'CANCEL%' OR CAST(c.ci_estadocita AS NVARCHAR(50))='X' THEN 'X'
             WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)),'')) LIKE 'CONFIRM%' OR CAST(c.ci_estadocita AS NVARCHAR(50))='C' THEN 'C'
             WHEN UPPER(ISNULL(CAST(c.ci_estadocita AS NVARCHAR(50)),'')) LIKE 'ATEND%' OR CAST(c.ci_estadocita AS NVARCHAR(50))='A' THEN 'A' ELSE 'N' END
        """;

    public Task<List<Dictionary<string, object?>>> CitasMovilAsync(AlcanceMovil a,int nhcl) => FilasMovilAsync($"""
        SELECT c.ci_id AS id,CONVERT(varchar(20),CASE WHEN c.ci_folioEmpresa>0 THEN c.ci_folioEmpresa END) AS folio,CONVERT(varchar(10),c.ci_fecha,23) AS fecha,LEFT(RTRIM(ISNULL(CAST(c.ci_hora AS NVARCHAR(50)),'')),5) AS hora,
          estado.valor AS estado,CASE estado.valor WHEN 'X' THEN 'Cancelada' WHEN 'C' THEN 'Confirmada' WHEN 'A' THEN 'Atendida' ELSE 'Pendiente' END AS estadoTexto,
          CASE TRY_CONVERT(int,c.ci_tipoConsulta) WHEN 3 THEN 'Cirugía' WHEN 4 THEN 'Control' ELSE 'Consulta' END AS tipo,
          RTRIM(ISNULL(CONVERT(nvarchar(max),c.ci_observacion),N'')) AS observacion,RTRIM(ISNULL(u.user_nombre,'')) AS medico,
          RTRIM(ISNULL(e.es_descripcion,'')) AS especialidad,RTRIM(ISNULL(l.loc_descripcion,'')) AS localidad,
          c.ci_localidad AS idLocalidad,ISNULL(c.ci_usuario,0) AS idMedico
        FROM dbo.vt_citas c JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad AND l.idEmpresa=@IdEmpresa
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero=c.ci_usuario AND u.idEmpresa=@IdEmpresa
        LEFT JOIN dbo.vt_especialidades e ON e.es_id=u.user_esp_numero
        CROSS APPLY(VALUES({CitaEstadoSql})) estado(valor)
        WHERE c.ci_nhcl=@Nhcl AND (c.idEmpresa=@IdEmpresa OR c.idEmpresa IS NULL)
        ORDER BY c.ci_fecha DESC,c.ci_id DESC
        """,ParametrosMovil(a,nhcl));

    public Task<List<Dictionary<string, object?>>> RecordatoriosMovilAsync(AlcanceMovil a,int nhcl) => FilasMovilAsync($"""
        WITH preventivas AS (
          SELECT v.vacuna_id AS id,CAST(v.vacuna_revacunacion AS date) AS proxima,CAST(v.vacuna_fecha AS date) AS aplicada,
            COALESCE(NULLIF(RTRIM(p.NOMBRE COLLATE DATABASE_DEFAULT),''),CASE WHEN {TipoDesparasitacion} THEN N'Desparasitación' ELSE N'Vacunación' END) AS titulo,
            CASE WHEN {TipoDesparasitacion} THEN N'Desparasitación' ELSE N'Vacunación' END AS tipo,
            RTRIM(ISNULL(u.user_nombre,'')) AS medico,RTRIM(ISNULL(CONVERT(nvarchar(max),v.vacuna_observacion),N'')) AS observacion,
            ROW_NUMBER() OVER(PARTITION BY CASE WHEN {TipoDesparasitacion} THEN 'D' ELSE 'V' END,
              CASE WHEN ISNULL(v.vacuna_idprod,0)>0 THEN v.vacuna_idprod ELSE -v.vacuna_id END
              ORDER BY v.vacuna_fecha DESC,v.vacuna_id DESC) AS rn
          {VacunasConsultaSql}
          WHERE {AlcanceAplicacionPreventivaSql} AND ({TipoVacunacion} OR {TipoDesparasitacion})
        )
        SELECT id,CONVERT(varchar(10),proxima,23) AS fecha,titulo,tipo,medico,observacion
        FROM preventivas WHERE rn=1 AND proxima>=CAST(DATEADD(hour,-5,SYSUTCDATETIME()) AS date)
          AND proxima>aplicada
        ORDER BY proxima,id
        """,ParametrosMovil(a,nhcl));

    public Task<List<Dictionary<string, object?>>> LocalidadesMovilAsync(AlcanceMovil a) => FilasMovilAsync("""
        SELECT l.loc_id AS id,RTRIM(ISNULL(l.loc_descripcion,'')) AS nombre FROM dbo.vt_localidades l
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
        WHERE l.idEmpresa=@IdEmpresa AND ISNULL(l.loc_estado,'A')='A' ORDER BY l.loc_descripcion
        """,a);

    private const string MedicoHorarioSql = """
        u.idEmpresa=@IdEmpresa AND u.user_estado='A'
        AND (u.user_tipouser_numero=2 OR UPPER(RTRIM(ISNULL(u.user_tipomedico,''))) IN ('P','L','E'))
        AND EXISTS(SELECT 1 FROM dbo.vt_horariosMedicos h JOIN dbo.vt_localidades l ON l.loc_id=h.hr_localidad
           JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
           WHERE h.hr_iduser=u.user_numero AND l.idEmpresa=@IdEmpresa AND ISNULL(l.loc_estado,'A')='A'
             AND (@IdLocalidad IS NULL OR h.hr_localidad=@IdLocalidad))
        """;

    public Task<List<Dictionary<string, object?>>> MedicosMovilAsync(AlcanceMovil a,int? idLocalidad) => FilasMovilAsync($"""
        SELECT u.user_numero AS id,RTRIM(ISNULL(u.user_nombre,'')) AS nombre,
          RTRIM(ISNULL(e.es_descripcion,'')) AS especialidad,ISNULL(u.user_esp_numero,0) AS idEspecialidad
        FROM dbo.vt_usuarios u LEFT JOIN dbo.vt_especialidades e ON e.es_id=u.user_esp_numero
        WHERE {MedicoHorarioSql} ORDER BY u.user_nombre
        """,new { a.IdEmpresa,IdLocalidad=idLocalidad });

    private async Task<HashSet<string>> ColumnasMovilAsync(string tabla) => new(await db.QueryAsync<string>("SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(@Tabla)", new { Tabla="dbo."+tabla }), StringComparer.OrdinalIgnoreCase);

    private sealed class BloqueMovil
    {
        public string Dia { get; set; } = "";
        public string Desde { get; set; } = "";
        public string Hasta { get; set; } = "";
        public int Intervalo { get; set; }
    }

    public async Task<List<string>> SlotsMovilAsync(AlcanceMovil a,int idLocalidad,int idMedico,DateTime fecha)
    {
        var ahora=DateTime.UtcNow.AddHours(-5);
        if(fecha.Date<ahora.Date || fecha.Date>ahora.Date.AddDays(365)) return [];
        var args=new { a.IdEmpresa,IdLocalidad=idLocalidad,IdMedico=idMedico,Fecha=fecha.Date };
        var columnas=await ColumnasMovilAsync("vt_horariosMedicos");
        string diaHorario=columnas.Contains("hr_dia2")?"COALESCE(NULLIF(RTRIM(h.hr_dia2),''),h.hr_dia)":"h.hr_dia";
        string filtroInicio=columnas.Contains("hr_vigencia_desde")?"AND (h.hr_vigencia_desde IS NULL OR h.hr_vigencia_desde<=@Fecha)":"";
        string filtroFin=columnas.Contains("hr_vigencia_hasta")?"AND (h.hr_vigencia_hasta IS NULL OR h.hr_vigencia_hasta>=@Fecha)":"";
        var horarios=await db.QueryAsync<BloqueMovil>($"""
            SELECT RTRIM({diaHorario}) AS Dia,RTRIM(h.hr_desde) AS Desde,
              RTRIM(h.hr_hasta) AS Hasta,ISNULL(h.hr_intervalo,30) AS Intervalo
            FROM dbo.vt_horariosMedicos h JOIN dbo.vt_usuarios u ON u.user_numero=h.hr_iduser
            WHERE {MedicoHorarioSql} AND h.hr_iduser=@IdMedico AND h.hr_localidad=@IdLocalidad
              {filtroInicio} {filtroFin}
            """,args);
        var ocupados=await db.QueryAsync<string>($"""
            SELECT RTRIM(CAST(c.ci_hora AS NVARCHAR(50))) FROM dbo.vt_citas c JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad AND l.idEmpresa=@IdEmpresa
            WHERE c.ci_usuario=@IdMedico AND c.ci_fecha>=@Fecha AND c.ci_fecha<DATEADD(day,1,@Fecha) AND (c.idEmpresa=@IdEmpresa OR c.idEmpresa IS NULL)
              AND ({CitaEstadoSql})<>'X'
            """,args);
        var bloqueos=new List<BloqueMovil>();
        var colsEx=await ColumnasMovilAsync("vt_calendarizacionHorariosMedicos");
        if(new[]{"cal_idmedico","cal_localidad","cal_fecha","cal_desde","cal_hasta"}.All(colsEx.Contains))
        {
            string estadoEx=colsEx.Contains("cal_estado")?"AND ISNULL(cal_estado,'A')='A'":"";
            bloqueos.AddRange(await db.QueryAsync<BloqueMovil>($"""
                SELECT RTRIM(cal_desde) AS Desde,RTRIM(cal_hasta) AS Hasta FROM dbo.vt_calendarizacionHorariosMedicos
                WHERE cal_idmedico=@IdMedico AND cal_localidad=@IdLocalidad AND CAST(cal_fecha AS date)=@Fecha {estadoEx}
                """,args));
        }
        var colsCir=await ColumnasMovilAsync("qvt_calendario_cirugias");
        if(colsCir.Count>0)
        {
            string filtroAnest=colsCir.Contains("codanestesiologo")?" OR q.codanestesiologo=@IdMedico":"";
            string filtroAdic=colsCir.Contains("cirujanos_adicionales_ids")?" OR ','+ISNULL(q.cirujanos_adicionales_ids,'')+',' LIKE '%,'+CAST(@IdMedico AS varchar(20))+',%'":"";
            string filtroAyud=colsCir.Contains("codayudante")?" OR ISNULL(q.codayudante,0)=@IdMedico":"";
            string filtroCirc=colsCir.Contains("codcirculante")?" OR ISNULL(q.codcirculante,0)=@IdMedico":"";
            bloqueos.AddRange(await db.QueryAsync<BloqueMovil>($"""
                SELECT RTRIM(q.horainicio) AS Desde,RTRIM(q.horafinalizacion) AS Hasta FROM dbo.qvt_calendario_cirugias q
                JOIN dbo.vt_localidades l ON l.loc_id=q.localidad AND l.idEmpresa=@IdEmpresa
                WHERE CAST(q.fechacirugia AS date)=@Fecha AND ISNULL(q.estado,'A')='A'
                  AND (q.codmed=@IdMedico{filtroAnest}{filtroAdic}{filtroAyud}{filtroCirc})
                """,args));
        }
        var colsPel=await ColumnasMovilAsync("vt_peluqueria_cita");
        if(colsPel.Count>0)
        {
            bloqueos.AddRange(await db.QueryAsync<BloqueMovil>("""
                SELECT RTRIM(pc.HoraInicio) AS Desde,RTRIM(pc.HoraFin) AS Hasta
                FROM dbo.vt_peluqueria_cita pc WITH (NOLOCK)
                LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden=pc.IdOrdenGenerada
                WHERE pc.IdEmpresa=@IdEmpresa AND pc.IdResponsable=@IdMedico
                  AND pc.FechaCita=@Fecha AND pc.Estado<>'CANCELADA'
                  AND (pc.Estado<>'COMPLETADA' OR (o.IdOrden IS NOT NULL AND o.Facturado=0 AND o.Estado<>'CANCELADO'))
                """,args));
        }
        var slots=new SortedSet<string>(StringComparer.Ordinal);
        string dia=fecha.ToString("dddd",CultureInfo.GetCultureInfo("es-EC"));
        foreach(var h in horarios)
        {
            if(!string.Equals(h.Dia,dia,StringComparison.OrdinalIgnoreCase) && !string.Equals(h.Dia,fecha.DayOfWeek.ToString(),StringComparison.OrdinalIgnoreCase)) continue;
            if(!TimeSpan.TryParse(h.Desde,out var inicio) || !HoraFin(h.Hasta,out var fin) || inicio<TimeSpan.Zero || fin>TimeSpan.FromDays(1)) continue;
            var intervalo=TimeSpan.FromMinutes(h.Intervalo is >=5 and <=240?h.Intervalo:30);
            for(var t=inicio;t+intervalo<=fin;t+=intervalo)
                if(fecha.Date+t>ahora && !ocupados.Any(x=>TimeSpan.TryParse(x,out var hora) && hora>=t && hora<t+intervalo)
                   && !bloqueos.Any(b=>TimeSpan.TryParse(b.Desde,out var d)&&HoraFin(b.Hasta,out var f)&&t<f&&t+intervalo>d))
                    slots.Add(t.ToString(@"hh\:mm"));
        }
        return slots.ToList();
    }

    private static bool HoraFin(string valor,out TimeSpan hora)
    {
        if(valor=="24:00"){hora=TimeSpan.FromDays(1);return true;}
        return TimeSpan.TryParse(valor,out hora);
    }
}
