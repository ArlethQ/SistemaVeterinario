using Dapper;
using Microsoft.Data.SqlClient;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IGestionMigradaService
{
    Task<List<ReporteAtencionDto>> ObtenerAtencionesAsync(DateTime desde, DateTime hasta, int? idLocalidad = null, int? idMedico = null, int? idEspecialidad = null, string? codigoDiagnostico = null);
    Task<List<ReporteDiagnosticoDto>> ObtenerDiagnosticosAsync(DateTime desde, DateTime hasta, int? idLocalidad = null, string? codigoDiagnostico = null);
    Task<List<ParteOperatorioResumenDto>> ObtenerPartesOperatoriosAsync(DateTime desde, DateTime hasta);
    Task<List<HorarioMedicoDto>> ObtenerHorariosAsync();
    Task<(bool Exito, string Mensaje)> GuardarHorarioAsync(HorarioMedicoDto item, int idUsuario);
    Task<bool> EliminarHorarioAsync(int id, int idUsuario);
    Task<List<PisoClinicoDto>> ObtenerPisosAsync(bool soloActivos = false);
    Task<bool> GuardarPisoAsync(PisoClinicoDto item, int idUsuario);
    Task<bool> CambiarEstadoPisoAsync(int id, string estado, int idUsuario);
    Task<List<ConsultorioClinicoDto>> ObtenerConsultoriosAsync(bool soloActivos = false);
    Task<bool> GuardarConsultorioAsync(ConsultorioClinicoDto item, int idUsuario);
    Task<bool> CambiarEstadoConsultorioAsync(int id, string estado, int idUsuario);
    Task<List<JaulaClinicaDto>> ObtenerJaulasAsync(bool soloActivas = false, int? idLocalidad = null);
    Task<bool> GuardarJaulaAsync(JaulaClinicaDto item, int idUsuario);
    Task<(int Creadas, int Omitidas)> GuardarJaulasLoteAsync(int idLocalidad, int idPiso, int idConsultorio, string prefijo, int desde, int hasta, string? observacion, int idUsuario);
    Task<bool> CambiarEstadoJaulaAsync(int id, string estado, int idUsuario);
    Task<bool> CambiarOcupacionJaulaAsync(int id, bool ocupada, int? nhcl, int? idOrden, int idUsuario);
    Task<List<ExcepcionHorarioDto>> ObtenerExcepcionesAsync(DateTime desde, DateTime hasta);
    Task<bool> GuardarExcepcionAsync(ExcepcionHorarioDto item, int idUsuario);
    Task<bool> DesactivarExcepcionAsync(int id, int idUsuario);
    Task<List<SalaQuirofanoDto>> ObtenerSalasQuirofanoAsync(bool limitarASucursal = false);
    Task<bool> GuardarSalaQuirofanoAsync(SalaQuirofanoDto sala, int idUsuario);
    Task<List<CirugiaProgramadaDto>> ObtenerCirugiasAsync(DateTime desde, DateTime hasta, bool limitarASucursal = false);
    Task<bool> GuardarCirugiaAsync(CirugiaProgramadaDto item, int idUsuario);
    Task<bool> CancelarCirugiaAsync(int id, int idUsuario);
    Task<List<SelectorClinicoDto>> ObtenerMedicosAsync();
    Task<List<SelectorClinicoDto>> ObtenerLocalidadesSelectorAsync();
    Task<List<UsuarioLocalidadAsignadaDto>> ObtenerLocalidadesAsignadasMedicosAsync();
    Task<List<SelectorClinicoDto>> ObtenerEspecialidadesSelectorAsync();
    Task<List<SelectorClinicoDto>> BuscarPacientesAsync(string filtro);
    Task<List<SelectorClinicoDto>> BuscarProcedimientosAsync(string filtro);
    Task<List<CatalogoOperativoDto>> ObtenerCatalogoAsync(string tipo);
    Task<bool> GuardarCatalogoAsync(string tipo, CatalogoOperativoDto item, int idUsuario);
    Task<bool> CambiarVisibilidadDiagnosticoAsync(int id, bool oculto);
    Task<List<BitacoraDto>> ObtenerBitacoraAsync(DateTime desde, DateTime hasta, string filtro);
    Task<(List<BitacoraDto> Items, ResumenBitacora Resumen, int Pagina)> ObtenerBitacoraPaginadaAsync(FiltrosBitacora filtros, int pagina, int tamanoPagina);
    Task<List<BitacoraDto>> ObtenerBitacoraParaExportarAsync(FiltrosBitacora filtros);
    Task<(int Eliminables, int Protegidos)> PrevisualizarDepuracionBitacoraAsync(DateTime fechaCorte);
    Task<int> DepurarBitacoraAsync(DateTime fechaCorte, string etiquetaPeriodo, int idUsuario);
}

public sealed class GestionMigradaService(ISqlDataService db, IEFactCatalogService eFactCatalog, SessionStateService session, IAuthService auth) : IGestionMigradaService
{
    private int UsuarioFacturacion => 1_000_000 + (session.Localidad > 0 ? session.Localidad : 1);
    private async Task VerificarColumnasAsync(string tabla, params string[] requeridas)
    {
        var disponibles = (await db.QueryAsync<string>("SELECT name FROM sys.columns WHERE object_id=OBJECT_ID(@Tabla)", new { Tabla = tabla })).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var faltantes = requeridas.Where(c => !disponibles.Contains(c)).ToArray();
        if (faltantes.Length > 0) throw new InvalidOperationException($"{tabla} no contiene las columnas requeridas: {string.Join(", ", faltantes)}.");
    }
    public async Task<List<ReporteAtencionDto>> ObtenerAtencionesAsync(
        DateTime desde, DateTime hasta, int? idLocalidad = null, int? idMedico = null,
        int? idEspecialidad = null, string? codigoDiagnostico = null) =>
        (await db.QueryAsync<ReporteAtencionDto>(@"
        SELECT
            o.ordenAten_id AS Orden,
            ISNULL(f.med_nhcl, 0) AS Nhcl,
            ISNULL(f.med_fecha, o.ordenAten_fecha) AS Fecha,
            ISNULL(f.med_iduser, 0) AS IdMedico,
            RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
            RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
            RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, '')) AS Cliente,
            RTRIM(COALESCE(NULLIF(ci.cie_diagnostico, ''), CONVERT(VARCHAR(MAX), d.dig_descripcion), '')) AS Diagnostico,
            RTRIM(ISNULL(CAST(d.dig_codigoDiag AS VARCHAR(20)), '')) AS CodigoDiagnostico,
            CASE WHEN ISNULL(CAST(d.dig_codigoDiag AS VARCHAR(20)), '0') = '0' THEN RTRIM(ISNULL(CONVERT(VARCHAR(MAX), d.dig_descripcion), '')) ELSE '' END AS OtrosDiagnostico,
            ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad,
            RTRIM(ISNULL(l.loc_descripcion, '')) AS Localidad,
            ISNULL(f.med_especialidad, 0) AS IdEspecialidad,
            RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad,
            RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion,
            RTRIM(ISNULL(ur.user_nombre, '')) AS RegistradoPor
        FROM vt_fichamedica f
        INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = f.med_orden
        INNER JOIN vt_pacientes p ON p.mas_nhcl = f.med_nhcl
        INNER JOIN vt_clientes c ON c.pa_codigo = f.med_cliente
        INNER JOIN vt_usuarios u ON u.user_numero = f.med_iduser
        LEFT JOIN vt_usuarios ur ON ur.user_numero = o.ordenAten_IdUsuario
        LEFT JOIN vt_diagnosticos d ON d.dig_id_orden = f.med_orden
        LEFT JOIN vt_cie10 ci ON ci.cie_codigo = d.dig_codigoDiag
        INNER JOIN vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
        INNER JOIN vt_especialidades e ON e.es_id = f.med_especialidad
        WHERE o.ordenAten_etapa = 'PROCESADO'
          AND c.pa_estado = 'A'
          AND f.med_fecha >= @Desde AND f.med_fecha < DATEADD(DAY, 1, @Hasta)
          AND o.ordenAten_idlocalidad IN (" + AlcanceEmpresaClinica.Localidades + @")
          AND (@IdLocalidad IS NULL OR o.ordenAten_idlocalidad = @IdLocalidad)
          AND (@IdMedico IS NULL OR f.med_iduser = @IdMedico)
          AND (@IdEspecialidad IS NULL OR f.med_especialidad = @IdEspecialidad)
          AND (@CodigoDiagnostico = '' OR d.dig_codigoDiag = @CodigoDiagnostico)
        ORDER BY o.ordenAten_id", new
        {
            Desde = desde.Date,
            Hasta = hasta.Date,
            IdLocalidad = idLocalidad,
            UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0,
            IdMedico = idMedico,
            IdEspecialidad = idEspecialidad,
            CodigoDiagnostico = codigoDiagnostico?.Trim() ?? string.Empty
        })).ToList();

    public async Task<List<ReporteDiagnosticoDto>> ObtenerDiagnosticosAsync(
        DateTime desde, DateTime hasta, int? idLocalidad = null, string? codigoDiagnostico = null) =>
        (await db.QueryAsync<ReporteDiagnosticoDto>(@"
        SELECT
            f.med_orden AS Orden,
            f.med_nhcl AS Nhcl,
            f.med_fecha AS Fecha,
            RTRIM(p.mas_nombre) AS Paciente,
            RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, '')) AS Cliente,
            RTRIM(u.user_nombre) AS Medico,
            RTRIM(CAST(d.dig_codigoDiag AS VARCHAR(20))) AS CodigoDiagnostico,
            RTRIM(ci.cie_diagnostico) AS Diagnostico,
            CASE WHEN d.dig_tipo = 'P' THEN 'Presuntivo' ELSE 'Definitivo' END AS Tipo,
            CASE WHEN ISNULL(f.med_edadanios, 0) = 0 THEN 1 ELSE f.med_edadanios END AS EdadAnios,
            ISNULL(f.med_edadmeses, 0) AS EdadMeses,
            CASE WHEN p.mas_sexo = 'H' THEN 'Hembra' WHEN p.mas_sexo = 'M' THEN 'Macho' ELSE 'Indefinido' END AS Sexo,
            ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad
        FROM vt_fichamedica f
        INNER JOIN vt_ordenAtencion o ON f.med_orden = o.ordenAten_id
        INNER JOIN vt_clientes c ON f.med_cliente = c.pa_codigo
        INNER JOIN vt_pacientes p ON f.med_nhcl = p.mas_nhcl
        INNER JOIN vt_usuarios u ON f.med_iduser = u.user_numero
        INNER JOIN vt_diagnosticos d ON f.med_orden = d.dig_id_orden
        INNER JOIN vt_cie10 ci ON d.dig_codigoDiag = ci.cie_codigo
        WHERE f.med_orden > 0
          AND f.med_fecha >= @Desde AND f.med_fecha < DATEADD(DAY, 1, @Hasta)
          AND o.ordenAten_idlocalidad IN (" + AlcanceEmpresaClinica.Localidades + @")
          AND (@IdLocalidad IS NULL OR o.ordenAten_idlocalidad = @IdLocalidad)
          AND (@CodigoDiagnostico = '' OR d.dig_codigoDiag = @CodigoDiagnostico)
        ORDER BY f.med_orden", new
        {
            Desde = desde.Date,
            Hasta = hasta.Date,
            IdLocalidad = idLocalidad,
            UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0,
            CodigoDiagnostico = codigoDiagnostico?.Trim() ?? string.Empty
        })).ToList();

    public async Task<List<ParteOperatorioResumenDto>> ObtenerPartesOperatoriosAsync(DateTime desde, DateTime hasta) => (await db.QueryAsync<ParteOperatorioResumenDto>(@"
        SELECT q.id Id,q.idOrden IdOrden,q.fecha Fecha,q.nhcl Nhcl,RTRIM(ISNULL(p.mas_nombre,'')) Paciente,
        RTRIM(ISNULL(c.pa_apellidos+' '+c.pa_nombres,'')) Propietario,
        RTRIM(ISNULL(q.procedimientoQuir,'')) Procedimiento,RTRIM(ISNULL(q.hallazgos,'')) Diagnostico
        FROM qvt_Protocolo q LEFT JOIN vt_pacientes p ON p.mas_nhcl=q.nhcl
        LEFT JOIN vt_clientes c ON c.pa_codigo=p.mas_idcliente
        WHERE q.fecha>=@Desde AND q.fecha<DATEADD(day,1,@Hasta)
          AND q.idOrden IN (" + AlcanceEmpresaClinica.Ordenes + @")
        ORDER BY q.fecha DESC",new{Desde=desde.Date,Hasta=hasta.Date,UsuarioEmpresa=session.IsAuthenticated ? session.IdUser : 0})).ToList();

    public async Task<List<HorarioMedicoDto>> ObtenerHorariosAsync()
    {
        await VerificarColumnasAsync("vt_horariosMedicos", "hr_id", "hr_iduser", "hr_dia", "hr_dia2", "hr_desde", "hr_hasta", "hr_intervalo", "hr_localidad", "hr_piso", "hr_consultorio", "hr_vigencia_desde", "hr_vigencia_hasta");
        return (await db.QueryAsync<HorarioMedicoDto>(@"
        SELECT h.hr_id Id,h.hr_iduser IdMedico,RTRIM(ISNULL(u.user_nombre,'')) Medico,RTRIM(h.hr_dia) Dia,RTRIM(ISNULL(h.hr_dia2,'')) DiaIngles,
        RTRIM(h.hr_desde) Desde,RTRIM(h.hr_hasta) Hasta,h.hr_intervalo Intervalo,h.hr_localidad IdLocalidad,RTRIM(ISNULL(l.loc_descripcion,'')) Localidad,
        RTRIM(ISNULL(h.hr_piso,'')) Piso,RTRIM(ISNULL(h.hr_consultorio,'')) Consultorio,h.hr_vigencia_desde VigenciaDesde,h.hr_vigencia_hasta VigenciaHasta
        FROM vt_horariosMedicos h LEFT JOIN vt_usuarios u ON u.user_numero=h.hr_iduser LEFT JOIN vt_localidades l ON l.loc_id=h.hr_localidad WHERE (h.idEmpresa IS NULL OR h.idEmpresa=l.idEmpresa) AND h.hr_localidad IN (" + AlcanceEmpresaClinica.Localidades + @") AND (h.hr_iduser=@UsuarioEmpresa OR " + AdministradorTurnosSql + @") ORDER BY u.user_nombre,h.hr_id", new { UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0 })).ToList();
    }

    public async Task<(bool Exito, string Mensaje)> GuardarHorarioAsync(HorarioMedicoDto x, int idUsuario)
    {
        if (!await PuedeAdministrarTurnosAsync(idUsuario))
            return (false, "Solo el administrador puede asignar turnos.");
        if (!await PuedeProgramarMedicoAsync(idUsuario, x.IdMedico, x.IdLocalidad))
            return (false, "El profesional o la sucursal no están habilitados para esta empresa.");

        await VerificarColumnasAsync("vt_horariosMedicos", "hr_id", "hr_iduser", "hr_dia", "hr_dia2", "hr_desde", "hr_hasta", "hr_intervalo", "hr_localidad", "hr_piso", "hr_consultorio", "hr_vigencia_desde", "hr_vigencia_hasta", "idEmpresa");

        var rolEspecial = await db.QueryFirstOrDefaultAsync<string?>(@"
            SELECT TOP 1 CASE
                WHEN ISNULL(u.user_tipouser_numero,0)=15 OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%PELUQUER%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%GROOM%' THEN 'PELUQUERO'
                WHEN ISNULL(u.user_tipouser_numero,0)=11 OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%AUXILIAR%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%ENFERMER%' THEN 'ENFERMERO'
                ELSE NULL
            END
            FROM vt_usuarios u
            LEFT JOIN vt_tipos_usuarios t ON t.tipuser_numero=u.user_tipouser_numero
            WHERE u.user_numero=@IdMedico",
            new { x.IdMedico });
        bool esEnfermero = rolEspecial is "ENFERMERO" or "PELUQUERO";

        if (rolEspecial == "PELUQUERO")
        {
            x.Piso = "General";
            x.Consultorio = "Área de Peluquería";
        }
        else if (rolEspecial == "ENFERMERO")
        {
            x.Piso = "General";
            x.Consultorio = "Área General";
        }

        if (x.Id == 0 && x.VigenciaDesde is null)
            x.VigenciaDesde = DateTime.Today;
        if (x.IdMedico <= 0 || x.IdLocalidad <= 0 ||
            string.IsNullOrWhiteSpace(x.Piso) || string.IsNullOrWhiteSpace(x.Consultorio) ||
            !HoraValida(x.Desde, x.Hasta) || x.Intervalo is < 5 or > 240 ||
            x.VigenciaHasta < x.VigenciaDesde ||
            !TimeSpan.TryParse(x.Desde, out var desde) || !TimeSpan.TryParse(x.Hasta, out var hasta))
            return (false, "Revisa el horario, intervalo, consultorio y fechas de vigencia.");

        var parametros = new
        {
            x.Id, x.IdMedico, x.IdLocalidad, x.Dia, x.DiaIngles,
            Desde = desde, Hasta = hasta, x.Intervalo, x.Piso, x.Consultorio,
            VigenciaDesde = x.VigenciaDesde?.Date, VigenciaHasta = x.VigenciaHasta?.Date,
            UsuarioEmpresa = idUsuario
        };

        // Un turno pertenece al profesional. Solo sus propios cruces de hora y
        // vigencia en la misma empresa (incluidas otras sucursales) lo impiden.
        const string franjaSolapada = """
              AND h.hr_id<>@Id
              AND UPPER(COALESCE(NULLIF(LTRIM(RTRIM(h.hr_dia2)),''),LTRIM(RTRIM(h.hr_dia)))) IN (UPPER(@DiaIngles),UPPER(@Dia))
              AND TRY_CONVERT(time(0),h.hr_desde)<@Hasta
              AND TRY_CONVERT(time(0),h.hr_hasta)>@Desde
              AND (h.hr_vigencia_hasta IS NULL OR @VigenciaDesde IS NULL OR h.hr_vigencia_hasta>=@VigenciaDesde)
              AND (@VigenciaHasta IS NULL OR h.hr_vigencia_desde IS NULL OR h.hr_vigencia_desde<=@VigenciaHasta)
            """;
        string alcanceHorario = """
            FROM dbo.vt_horariosMedicos h
            JOIN dbo.vt_localidades l ON l.loc_id=h.hr_localidad AND (h.idEmpresa IS NULL OR h.idEmpresa=l.idEmpresa)
            WHERE l.idEmpresa IN (
            """ + AlcanceEmpresaClinica.Empresa + ")";

        var repetido = await db.QueryFirstOrDefaultAsync<int>(
            "SELECT COUNT(1) " + alcanceHorario + " AND h.hr_iduser=@IdMedico " + franjaSolapada, parametros);
        if (repetido > 0)
            return (false, "Este profesional ya tiene un turno que se cruza en ese día, horario y vigencia. Revisa sus turnos de todas las sucursales.");

        // Las asignaciones de otros profesionales no bloquean un horario semanal.
        // Advertir si comparten un consultorio físico, sin ocultar el posible uso simultáneo.
        var consultorioCompartido = !esEnfermero && await db.QueryFirstOrDefaultAsync<int>(
            "SELECT COUNT(1) " + alcanceHorario + """
             AND h.hr_iduser<>@IdMedico AND h.hr_localidad=@IdLocalidad
             AND UPPER(LTRIM(RTRIM(ISNULL(h.hr_piso,''))))=UPPER(LTRIM(RTRIM(@Piso)))
             AND UPPER(LTRIM(RTRIM(ISNULL(h.hr_consultorio,''))))=UPPER(LTRIM(RTRIM(@Consultorio)))
            """ + franjaSolapada, parametros) > 0;

        var sql = x.Id > 0
            ? "UPDATE vt_horariosMedicos SET hr_iduser=@IdMedico,hr_dia=@Dia,hr_dia2=@DiaIngles,hr_desde=@Desde,hr_hasta=@Hasta,hr_intervalo=@Intervalo,hr_localidad=@IdLocalidad,hr_piso=@Piso,hr_consultorio=@Consultorio,hr_vigencia_desde=@VigenciaDesde,hr_vigencia_hasta=@VigenciaHasta,idEmpresa=(SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id=@IdLocalidad) WHERE hr_id=@Id AND hr_localidad IN (" + AlcanceEmpresaClinica.Localidades + ")"
            : "INSERT INTO vt_horariosMedicos(hr_iduser,hr_dia,hr_dia2,hr_desde,hr_hasta,hr_intervalo,hr_localidad,hr_piso,hr_consultorio,hr_vigencia_desde,hr_vigencia_hasta,idEmpresa) SELECT @IdMedico,@Dia,@DiaIngles,@Desde,@Hasta,@Intervalo,@IdLocalidad,@Piso,@Consultorio,@VigenciaDesde,@VigenciaHasta,idEmpresa FROM dbo.vt_localidades WHERE loc_id=@IdLocalidad AND loc_id IN (" + AlcanceEmpresaClinica.Localidades + ")";
        var ok = await db.ExecuteAsync(sql, parametros) > 0;
        if (!ok) return (false, "No se pudo guardar el horario en la sucursal seleccionada.");
        await db.RegistrarBitacoraAsync($"Horario médico: {x.IdMedico} {x.Dia}", idUsuario);
        return (true, consultorioCompartido
            ? "Horario guardado. Ten en cuenta que el consultorio también está asignado a otro profesional en esta franja."
            : "Horario guardado.");
    }
    public async Task<bool> EliminarHorarioAsync(int id,int idUsuario){if (!await PuedeAdministrarTurnosAsync(idUsuario)) return false;var ok=await db.ExecuteAsync("DELETE FROM vt_horariosMedicos WHERE hr_id=@Id AND hr_localidad IN (" + AlcanceEmpresaClinica.Localidades + ")",new{Id=id,UsuarioEmpresa=session.IsAuthenticated && session.IdUser == idUsuario ? idUsuario : 0})>0;if(ok)await db.RegistrarBitacoraAsync($"Elimina horario médico {id}",idUsuario);return ok;}

    public async Task<List<PisoClinicoDto>> ObtenerPisosAsync(bool soloActivos = false) =>
        (await db.QueryAsync<PisoClinicoDto>($@"
            SELECT p.piso_id Id,RTRIM(p.piso_nombre) Nombre,p.piso_localidad IdLocalidad,
                   RTRIM(ISNULL(l.loc_descripcion,'')) Localidad,ISNULL(p.piso_estado,'A') Estado
            FROM vt_pisos p LEFT JOIN vt_localidades l ON l.loc_id=p.piso_localidad
            WHERE p.piso_id IN ({AlcanceEmpresaClinica.Pisos}) AND (@SoloActivos=0 OR ISNULL(p.piso_estado,'A')='A')
            ORDER BY l.loc_descripcion,p.piso_nombre", new { SoloActivos = soloActivos, UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0 })).ToList();

    public async Task<bool> GuardarPisoAsync(PisoClinicoDto item, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario || item.IdLocalidad <= 0 || string.IsNullOrWhiteSpace(item.Nombre)) return false;
        var sql = $"""
            IF @IdLocalidad IN ({AlcanceEmpresaClinica.Localidades})
               AND NOT EXISTS (SELECT 1 FROM dbo.vt_pisos WHERE piso_localidad = @IdLocalidad
                   AND UPPER(LTRIM(RTRIM(piso_nombre))) = UPPER(@Nombre) AND piso_id <> @Id)
            BEGIN
                IF @Id > 0
                    UPDATE dbo.vt_pisos SET piso_nombre = @Nombre, piso_localidad = @IdLocalidad, piso_estado = @Estado
                    WHERE piso_id = @Id AND piso_id IN ({AlcanceEmpresaClinica.Pisos})
                      AND (piso_localidad = @IdLocalidad OR NOT EXISTS (
                          SELECT 1 FROM dbo.vt_jaulas WHERE jau_piso = @Id));
                ELSE
                    INSERT dbo.vt_pisos (piso_nombre, piso_localidad, piso_estado, idEmpresa)
                    SELECT @Nombre, loc_id, 'A', idEmpresa FROM dbo.vt_localidades WHERE loc_id = @IdLocalidad;
            END;
            """;
        await AsegurarTablaJaulasAsync();
        var ok = await db.ExecuteAsync(sql, new { item.Id, Nombre = item.Nombre.Trim(), item.IdLocalidad, Estado = item.Estado == "I" ? "I" : "A", UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Piso clínico: {item.Nombre}", idUsuario);
        return ok;
    }

    public async Task<bool> CambiarEstadoPisoAsync(int id, string estado, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        var ok = await db.ExecuteAsync($"UPDATE dbo.vt_pisos SET piso_estado = @Estado WHERE piso_id = @Id AND piso_id IN ({AlcanceEmpresaClinica.Pisos})",
            new { Id = id, Estado = estado == "I" ? "I" : "A", UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Cambio de estado de piso clínico {id}", idUsuario);
        return ok;
    }

    public async Task<List<ConsultorioClinicoDto>> ObtenerConsultoriosAsync(bool soloActivos = false) =>
        (await db.QueryAsync<ConsultorioClinicoDto>($@"
            SELECT c.cons_id Id,c.cons_piso IdPiso,RTRIM(p.piso_nombre) Piso,RTRIM(c.cons_nombre) Nombre,ISNULL(c.cons_estado,'A') Estado
            FROM vt_consultorios c INNER JOIN vt_pisos p ON p.piso_id=c.cons_piso
            WHERE c.cons_id IN ({AlcanceEmpresaClinica.Consultorios}) AND (@SoloActivos=0 OR (ISNULL(c.cons_estado,'A')='A' AND ISNULL(p.piso_estado,'A')='A'))
            ORDER BY p.piso_nombre,c.cons_nombre", new { SoloActivos = soloActivos, UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0 })).ToList();

    public async Task<bool> GuardarConsultorioAsync(ConsultorioClinicoDto item, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario || item.IdPiso <= 0 || string.IsNullOrWhiteSpace(item.Nombre)) return false;
        var sql = $"""
            IF @IdPiso IN ({AlcanceEmpresaClinica.Pisos})
               AND NOT EXISTS (SELECT 1 FROM dbo.vt_consultorios WHERE cons_piso = @IdPiso
                   AND UPPER(LTRIM(RTRIM(cons_nombre))) = UPPER(@Nombre) AND cons_id <> @Id)
            BEGIN
                IF @Id > 0
                    UPDATE dbo.vt_consultorios SET cons_nombre = @Nombre, cons_piso = @IdPiso, cons_estado = @Estado
                    WHERE cons_id = @Id AND cons_id IN ({AlcanceEmpresaClinica.Consultorios})
                      AND (cons_piso = @IdPiso OR NOT EXISTS (
                          SELECT 1 FROM dbo.vt_jaulas WHERE jau_consultorio = @Id));
                ELSE
                    INSERT dbo.vt_consultorios (cons_nombre, cons_piso, cons_estado, idEmpresa)
                    SELECT @Nombre, piso_id, 'A', idEmpresa FROM dbo.vt_pisos WHERE piso_id = @IdPiso;
            END;
            """;
        await AsegurarTablaJaulasAsync();
        var ok = await db.ExecuteAsync(sql, new { item.Id, Nombre = item.Nombre.Trim(), item.IdPiso, Estado = item.Estado == "I" ? "I" : "A", UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Consultorio clínico: {item.Nombre}", idUsuario);
        return ok;
    }

    public async Task<bool> CambiarEstadoConsultorioAsync(int id, string estado, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        var ok = await db.ExecuteAsync($"UPDATE dbo.vt_consultorios SET cons_estado = @Estado WHERE cons_id = @Id AND cons_id IN ({AlcanceEmpresaClinica.Consultorios})",
            new { Id = id, Estado = estado == "I" ? "I" : "A", UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Cambio de estado de consultorio clínico {id}", idUsuario);
        return ok;
    }

    private async Task AsegurarTablaJaulasAsync()
    {
        await db.ExecuteAsync(@"
            IF OBJECT_ID('dbo.vt_jaulas', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_jaulas (
                    jau_id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    idEmpresa INT NOT NULL,
                    jau_codigo NVARCHAR(50) NOT NULL,
                    jau_localidad INT NOT NULL,
                    jau_piso INT NOT NULL,
                    jau_consultorio INT NOT NULL,
                    jau_observacion NVARCHAR(200) NULL,
                    jau_ocupada BIT NOT NULL CONSTRAINT DF_vt_jaulas_ocupada DEFAULT(0),
                    jau_nhcl_actual INT NULL,
                    jau_orden_actual INT NULL,
                    jau_estado CHAR(1) NOT NULL CONSTRAINT DF_vt_jaulas_estado DEFAULT('A'),
                    CONSTRAINT FK_vt_jaulas_piso FOREIGN KEY (jau_piso) REFERENCES dbo.vt_pisos(piso_id),
                    CONSTRAINT FK_vt_jaulas_consultorio FOREIGN KEY (jau_consultorio) REFERENCES dbo.vt_consultorios(cons_id),
                    CONSTRAINT UQ_vt_jaulas_consultorio_codigo UNIQUE (jau_consultorio, jau_codigo)
                );
            END;");
    }

    public async Task<List<JaulaClinicaDto>> ObtenerJaulasAsync(bool soloActivas = false, int? idLocalidad = null)
    {
        if (!session.IsAuthenticated) return [];
        await AsegurarTablaJaulasAsync();
        return (await db.QueryAsync<JaulaClinicaDto>($@"
            SELECT j.jau_id AS Id,
                   RTRIM(j.jau_codigo) AS Codigo,
                   j.jau_localidad AS IdLocalidad,
                   RTRIM(ISNULL(l.loc_descripcion, '')) AS Localidad,
                   j.jau_piso AS IdPiso,
                   RTRIM(ISNULL(p.piso_nombre, '')) AS Piso,
                   j.jau_consultorio AS IdConsultorio,
                   RTRIM(ISNULL(c.cons_nombre, '')) AS Consultorio,
                   RTRIM(ISNULL(j.jau_observacion, '')) AS Observacion,
                   CAST(ISNULL(j.jau_ocupada, 0) AS BIT) AS Ocupada,
                   j.jau_nhcl_actual AS NhclActual,
                   j.jau_orden_actual AS OrdenActual,
                   RTRIM(ISNULL(pac.mas_nombre, '')) AS PacienteActual,
                   ISNULL(j.jau_estado, 'A') AS Estado
            FROM vt_jaulas j
            INNER JOIN vt_pisos p ON p.piso_id = j.jau_piso
            INNER JOIN vt_consultorios c ON c.cons_id = j.jau_consultorio
            LEFT JOIN vt_localidades l ON l.loc_id = j.jau_localidad
            LEFT JOIN vt_pacientes pac ON pac.mas_nhcl = j.jau_nhcl_actual AND pac.mas_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
            WHERE j.jau_id IN ({AlcanceEmpresaClinica.Jaulas})
              AND (@SoloActivas = 0 OR (ISNULL(j.jau_estado, 'A') = 'A' AND ISNULL(c.cons_estado, 'A') = 'A' AND ISNULL(p.piso_estado, 'A') = 'A'))
              AND (@IdLocalidad IS NULL OR @IdLocalidad = 0 OR j.jau_localidad = @IdLocalidad)
            ORDER BY l.loc_descripcion, p.piso_nombre, c.cons_nombre, j.jau_codigo",
            new { SoloActivas = soloActivas, IdLocalidad = idLocalidad, UsuarioEmpresa = session.IdUser })).ToList();
    }

    public async Task<bool> GuardarJaulaAsync(JaulaClinicaDto item, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario || item.IdLocalidad <= 0 || item.IdPiso <= 0 || item.IdConsultorio <= 0 || string.IsNullOrWhiteSpace(item.Codigo))
            return false;
        await AsegurarTablaJaulasAsync();

        string codigo = item.Codigo.Trim();
        var sql = $"""
            IF EXISTS (SELECT 1 FROM dbo.vt_consultorios c JOIN dbo.vt_pisos p ON p.piso_id = c.cons_piso
                       WHERE c.cons_id = @IdConsultorio AND c.cons_id IN ({AlcanceEmpresaClinica.Consultorios})
                         AND p.piso_id = @IdPiso AND p.piso_localidad = @IdLocalidad)
               AND NOT EXISTS (SELECT 1 FROM dbo.vt_jaulas WHERE jau_consultorio = @IdConsultorio
                   AND UPPER(LTRIM(RTRIM(jau_codigo))) = UPPER(@Codigo) AND jau_id <> @Id)
            BEGIN
                IF @Id > 0
                    UPDATE dbo.vt_jaulas
                    SET jau_codigo = @Codigo,
                        jau_localidad = @IdLocalidad,
                        jau_piso = @IdPiso,
                        jau_consultorio = @IdConsultorio,
                        jau_observacion = @Observacion,
                        jau_estado = @Estado
                    WHERE jau_id = @Id AND jau_id IN ({AlcanceEmpresaClinica.Jaulas})
                      AND (jau_localidad = @IdLocalidad OR (jau_ocupada = 0 AND jau_orden_actual IS NULL));
                ELSE
                    INSERT dbo.vt_jaulas (jau_codigo, jau_localidad, jau_piso, jau_consultorio, jau_observacion, jau_ocupada, jau_estado, idEmpresa)
                    SELECT @Codigo, @IdLocalidad, @IdPiso, cons_id, @Observacion, 0, 'A', idEmpresa
                    FROM dbo.vt_consultorios WHERE cons_id = @IdConsultorio;
            END;
            """;

        var ok = await db.ExecuteAsync(sql, new
        {
            item.Id,
            Codigo = codigo,
            item.IdLocalidad,
            item.IdPiso,
            item.IdConsultorio,
            Observacion = string.IsNullOrWhiteSpace(item.Observacion) ? null : item.Observacion.Trim(),
            Estado = item.Estado == "I" ? "I" : "A",
            UsuarioEmpresa = idUsuario
        }) > 0;

        if (ok) await db.RegistrarBitacoraAsync($"Jaula clínica: {codigo}", idUsuario);
        return ok;
    }

    public async Task<(int Creadas, int Omitidas)> GuardarJaulasLoteAsync(
        int idLocalidad, int idPiso, int idConsultorio, string prefijo, int desde, int hasta, string? observacion, int idUsuario)
    {
        await AsegurarTablaJaulasAsync();
        if (idLocalidad <= 0 || idPiso <= 0 || idConsultorio <= 0 || desde <= 0 || hasta < desde || hasta - desde > 100)
            return (0, 0);

        int creadas = 0;
        int omitidas = 0;
        string pref = (prefijo ?? string.Empty).Trim();

        for (int n = desde; n <= hasta; n++)
        {
            string codigo = string.IsNullOrEmpty(pref) ? n.ToString("D2") : $"{pref}{n:D2}";
            bool ok = await GuardarJaulaAsync(new JaulaClinicaDto
            {
                IdLocalidad = idLocalidad,
                IdPiso = idPiso,
                IdConsultorio = idConsultorio,
                Codigo = codigo,
                Observacion = observacion ?? string.Empty,
                Estado = "A"
            }, idUsuario);

            if (ok) creadas++;
            else omitidas++;
        }

        return (creadas, omitidas);
    }

    public async Task<bool> CambiarEstadoJaulaAsync(int id, string estado, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        await AsegurarTablaJaulasAsync();
        var ok = await db.ExecuteAsync(
            $"UPDATE dbo.vt_jaulas SET jau_estado = @Estado WHERE jau_id = @Id AND jau_id IN ({AlcanceEmpresaClinica.Jaulas})",
            new { Id = id, Estado = estado == "I" ? "I" : "A", UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Cambio de estado de jaula {id}", idUsuario);
        return ok;
    }

    public async Task<bool> CambiarOcupacionJaulaAsync(int id, bool ocupada, int? nhcl, int? idOrden, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        await AsegurarTablaJaulasAsync();
        var ok = await db.ExecuteAsync($@"
            UPDATE vt_jaulas
            SET jau_ocupada = @Ocupada,
                jau_nhcl_actual = CASE WHEN @Ocupada = 1 THEN @Nhcl ELSE NULL END,
                jau_orden_actual = CASE WHEN @Ocupada = 1 THEN @IdOrden ELSE NULL END
            WHERE jau_id = @Id AND jau_id IN ({AlcanceEmpresaClinica.Jaulas})
              AND (@Ocupada = 0 OR ((@Nhcl IS NULL OR @Nhcl IN ({AlcanceEmpresaClinica.Pacientes}))
                   AND (@IdOrden IS NULL OR EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion o
                       WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes})
                         AND o.ordenAten_idlocalidad = jau_localidad AND (@Nhcl IS NULL OR o.ordenAten_nhcl = @Nhcl)))))",
            new { Id = id, Ocupada = ocupada, Nhcl = nhcl, IdOrden = idOrden, UsuarioEmpresa = idUsuario }) > 0;
        if (ok) await db.RegistrarBitacoraAsync($"Jaula {id} marcada como {(ocupada ? "ocupada" : "libre")}", idUsuario);
        return ok;
    }

    public async Task<List<ExcepcionHorarioDto>> ObtenerExcepcionesAsync(DateTime desde,DateTime hasta)
    {
        await VerificarColumnasAsync("vt_calendarizacionHorariosMedicos", "cal_id", "cal_idMedico", "cal_detalle", "cal_fecha", "cal_desde", "cal_hasta", "cal_localidad", "cal_estado");
        return (await db.QueryAsync<ExcepcionHorarioDto>(@"
        SELECT c.cal_id Id,c.cal_idMedico IdMedico,RTRIM(ISNULL(u.user_nombre,'')) Medico,RTRIM(ISNULL(c.cal_detalle,'')) Motivo,
        c.cal_fecha Fecha,RTRIM(ISNULL(c.cal_desde,'')) Desde,RTRIM(ISNULL(c.cal_hasta,'')) Hasta,c.cal_localidad IdLocalidad,
        RTRIM(ISNULL(l.loc_descripcion,'')) Localidad,ISNULL(c.cal_estado,'A') Estado
        FROM vt_calendarizacionHorariosMedicos c LEFT JOIN vt_usuarios u ON u.user_numero=c.cal_idMedico
        LEFT JOIN vt_localidades l ON l.loc_id=c.cal_localidad WHERE c.cal_fecha>=@Desde AND c.cal_fecha<DATEADD(day,1,@Hasta)
        AND c.cal_localidad IN (" + AlcanceEmpresaClinica.Localidades + @") AND (c.cal_idMedico=@UsuarioEmpresa OR " + AdministradorTurnosSql + @") ORDER BY c.cal_fecha,c.cal_desde",new{Desde=desde.Date,Hasta=hasta.Date,UsuarioEmpresa=session.IsAuthenticated ? session.IdUser : 0})).ToList();
    }

    public async Task<bool> GuardarExcepcionAsync(ExcepcionHorarioDto x,int idUsuario)
    {
        if (!await PuedeAdministrarTurnosAsync(idUsuario) || !await PuedeProgramarMedicoAsync(idUsuario, x.IdMedico, x.IdLocalidad)) return false;
        await VerificarColumnasAsync("vt_calendarizacionHorariosMedicos", "cal_id", "cal_idMedico", "cal_detalle", "cal_fecha", "cal_idUsuario", "cal_fechaIng", "cal_desde", "cal_hasta", "cal_localidad", "cal_estado");
        if(x.IdMedico<=0||x.IdLocalidad<=0||x.Fecha.Date<DateTime.Today||string.IsNullOrWhiteSpace(x.Motivo)||!HoraValida(x.Desde,x.Hasta,true))return false;
        var repetido=await db.QueryFirstOrDefaultAsync<int>("SELECT COUNT(1) FROM vt_calendarizacionHorariosMedicos WHERE cal_estado='A' AND cal_idMedico=@IdMedico AND cal_localidad=@IdLocalidad AND CAST(cal_fecha AS date)=CAST(@Fecha AS date) AND cal_id<>@Id AND TRY_CONVERT(time,cal_desde)<TRY_CONVERT(time,CASE WHEN @Hasta='24:00' THEN '23:59:59' ELSE @Hasta END) AND TRY_CONVERT(time,CASE WHEN cal_hasta='24:00' THEN '23:59:59' ELSE cal_hasta END)>TRY_CONVERT(time,@Desde)",x);
        if(repetido>0)return false;
        var sql=x.Id>0?"UPDATE vt_calendarizacionHorariosMedicos SET cal_idMedico=@IdMedico,cal_detalle=@Motivo,cal_fecha=@Fecha,cal_localidad=@IdLocalidad,cal_desde=@Desde,cal_hasta=@Hasta,cal_estado='A' WHERE cal_id=@Id AND cal_localidad IN (" + AlcanceEmpresaClinica.Localidades + ")":"INSERT INTO vt_calendarizacionHorariosMedicos(cal_idMedico,cal_detalle,cal_fecha,cal_idUsuario,cal_fechaIng,cal_localidad,cal_desde,cal_hasta,cal_estado) VALUES(@IdMedico,@Motivo,@Fecha,@Usuario,GETDATE(),@IdLocalidad,@Desde,@Hasta,'A')";
        var ok=await db.ExecuteAsync(sql,new{x.Id,x.IdMedico,x.Motivo,Fecha=x.Fecha.Date,x.IdLocalidad,x.Desde,x.Hasta,Usuario=idUsuario,UsuarioEmpresa=idUsuario})>0;if(ok)await db.RegistrarBitacoraAsync($"Excepción de horario {x.Fecha:yyyy-MM-dd}: {x.Motivo}",idUsuario);return ok;
    }
    public async Task<bool> DesactivarExcepcionAsync(int id,int idUsuario){if (!await PuedeAdministrarTurnosAsync(idUsuario)) return false;var ok=await db.ExecuteAsync("UPDATE vt_calendarizacionHorariosMedicos SET cal_estado='I' WHERE cal_id=@Id AND cal_localidad IN (" + AlcanceEmpresaClinica.Localidades + ")",new{Id=id,UsuarioEmpresa=session.IsAuthenticated && session.IdUser == idUsuario ? idUsuario : 0})>0;if(ok)await db.RegistrarBitacoraAsync($"Desactiva excepción de horario {id}",idUsuario);return ok;}

    // El permiso de navegación a Programación clínica no concede permiso de edición de turnos.
    private const string AdministradorTurnosSql = "EXISTS (" + AlcanceEmpresaClinica.Empresa +
        " AND actor.user_tipouser_numero = 1)";

    private async Task<bool> PuedeAdministrarTurnosAsync(int idUsuario) =>
        session.IsAuthenticated && session.IdUser == idUsuario && session.EsAdministrador &&
        await db.ExecuteScalarAsync<int>("SELECT CASE WHEN " + AdministradorTurnosSql +
            " THEN 1 ELSE 0 END", new { UsuarioEmpresa = idUsuario }) == 1;
    private async Task<bool> PuedeProgramarMedicoAsync(int usuario, int medico, int localidad) =>
        session.IsAuthenticated && session.IdUser == usuario &&
        await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_usuarios u JOIN dbo.vt_localidades l ON l.idEmpresa=u.idEmpresa " +
            "WHERE u.user_numero=@Medico AND u.user_estado='A' AND l.loc_id=@Localidad " +
            "AND l.loc_id IN (" + AlcanceEmpresaClinica.Localidades + ") " +
            "AND (@EsAdmin=1 OR EXISTS (SELECT 1 FROM dbo.vt_usuarioLocalidades ul WHERE ul.ul_idUsuario=@Medico AND ul.ul_idLocalidad=@Localidad AND ISNULL(ul.ul_estado,'A')='A'))",
            new { UsuarioEmpresa = usuario, Medico = medico, Localidad = localidad, EsAdmin = session.EsAdministrador && medico == usuario ? 1 : 0 }) > 0;
    private async Task AsegurarColumnasAnestesiologoCirugiaAsync()
    {
        const string ddl = @"
            IF OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'codanestesiologo') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD codanestesiologo INT NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'nomanestesiologo') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD nomanestesiologo NVARCHAR(150) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD id_orden INT NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'cirujanos_adicionales_ids') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD cirujanos_adicionales_ids NVARCHAR(200) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'cirujanos_adicionales_nombres') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD cirujanos_adicionales_nombres NVARCHAR(500) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'codayudante') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD codayudante INT NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'nomayudante') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD nomayudante NVARCHAR(150) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'codcirculante') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD codcirculante INT NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'nomcirculante') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD nomcirculante NVARCHAR(150) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'intermitentes') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD intermitentes NVARCHAR(250) NULL;
            END";
        await db.ExecuteAsync(ddl);
    }

    private Task AsegurarSalasQuirofanoAsync() => db.ExecuteAsync("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @Resultado int;
        EXEC @Resultado = sys.sp_getapplock @Resource='ForVets.SalasQuirofano.Esquema',
            @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;
        IF @Resultado < 0 THROW 50001, 'No se pudo preparar el catalogo de quirofanos.', 1;

        IF OBJECT_ID('dbo.qvt_salas_quirofano', 'U') IS NULL
            CREATE TABLE dbo.qvt_salas_quirofano (
                id int IDENTITY PRIMARY KEY,
                id_piso int NOT NULL REFERENCES dbo.vt_pisos(piso_id),
                codigo nvarchar(50) NOT NULL,
                observacion nvarchar(200) NOT NULL,
                activa bit NOT NULL,
                CONSTRAINT UQ_qvt_salas_piso_codigo UNIQUE (id_piso, codigo)
            );
        IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_sala') IS NULL
            ALTER TABLE dbo.qvt_calendario_cirugias ADD id_sala int NULL
                REFERENCES dbo.qvt_salas_quirofano(id);
        COMMIT TRANSACTION;
        """);

    public async Task<List<SalaQuirofanoDto>> ObtenerSalasQuirofanoAsync(bool limitarASucursal = false)
    {
        await AsegurarSalasQuirofanoAsync();
        return (await db.QueryAsync<SalaQuirofanoDto>($"""
            SELECT s.id Id, s.id_piso IdPiso, s.codigo Codigo, s.observacion Observacion,
                   CAST(CASE WHEN s.activa=1 AND ISNULL(p.piso_estado,'A')='A' THEN 1 ELSE 0 END AS bit) Activa,
                   p.piso_localidad IdLocalidad, RTRIM(p.piso_nombre) Piso,
                   RTRIM(ISNULL(l.loc_descripcion,'')) Localidad
            FROM dbo.qvt_salas_quirofano s
            JOIN dbo.vt_pisos p ON p.piso_id=s.id_piso
            LEFT JOIN dbo.vt_localidades l ON l.loc_id=p.piso_localidad
            WHERE p.piso_id IN ({AlcanceEmpresaClinica.Pisos}) AND (@Sucursal IS NULL OR p.piso_localidad=@Sucursal)
            ORDER BY Localidad, Piso, Codigo
            """, new { Sucursal = limitarASucursal && !session.EsAdministrador ? (int?)session.Localidad : null,
                UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0 })).ToList();
    }

    public async Task<bool> GuardarSalaQuirofanoAsync(SalaQuirofanoDto sala, int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        var permisos = await auth.ObtenerPermisosNavegacionAsync("programacion/salas-quirofano");
        if (!permisos.Permite("programacion/salas-quirofano")) return false;

        var codigo = sala.Codigo.Trim();
        var observacion = sala.Observacion.Trim();
        if (codigo.Length is 0 or > 50 || observacion.Length > 200 || sala.IdPiso <= 0) return false;

        await AsegurarSalasQuirofanoAsync();
        var guardada = await db.ExecuteScalarAsync<int>($"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @Resultado int;
            EXEC @Resultado = sys.sp_getapplock @Resource='ForVets.AgendaQuirofano',
                @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;
            IF @Resultado < 0 THROW 50002, 'La agenda de quirofano esta ocupada.', 1;

            DECLARE @Guardada int=0;
            IF EXISTS (SELECT 1 FROM dbo.vt_pisos WHERE piso_id=@IdPiso AND ISNULL(piso_estado,'A')='A'
                       AND piso_id IN ({AlcanceEmpresaClinica.Pisos})
                       AND (@Sucursal IS NULL OR piso_localidad=@Sucursal))
               AND NOT EXISTS (SELECT 1 FROM dbo.qvt_salas_quirofano WHERE id_piso=@IdPiso AND codigo=@Codigo AND id<>@Id)
            BEGIN
                IF @Id=0
                BEGIN
                    INSERT dbo.qvt_salas_quirofano (id_piso,codigo,observacion,activa)
                    VALUES (@IdPiso,@Codigo,@Observacion,@Activa);
                    SET @Guardada=@@ROWCOUNT;
                END
                ELSE
                BEGIN
                    UPDATE dbo.qvt_salas_quirofano
                    SET codigo=@Codigo,observacion=@Observacion,activa=@Activa
                    WHERE id=@Id AND id_piso=@IdPiso
                      AND (@Activa=1 OR NOT EXISTS (
                          SELECT 1 FROM dbo.qvt_calendario_cirugias
                          WHERE id_sala=@Id AND estado='A'
                            AND (CAST(fechacirugia AS date)>CAST(@Ahora AS date)
                              OR (CAST(fechacirugia AS date)=CAST(@Ahora AS date)
                                AND TRY_CONVERT(time,horafinalizacion)>CAST(@Ahora AS time)))));
                    SET @Guardada=@@ROWCOUNT;
                END
            END
            COMMIT TRANSACTION;
            SELECT @Guardada;
            """, new { sala.Id, sala.IdPiso, Codigo = codigo, Observacion = observacion, sala.Activa,
                Sucursal = session.EsAdministrador ? (int?)null : session.Localidad,
                Ahora = DateTime.UtcNow.AddHours(-5), UsuarioEmpresa = idUsuario });
        if (guardada > 0) await db.RegistrarBitacoraAsync($"Sala de quirófano: {codigo}", idUsuario);
        return guardada > 0;
    }

    private const string CirugiaRealizadaCondicionSql = """
        EXISTS (SELECT 1 FROM dbo.qvt_Protocolo p WHERE p.id_cirugia = c.sec OR (ISNULL(p.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND p.idOrden = c.id_orden))
        OR EXISTS (SELECT 1 FROM dbo.qvt_RegistroAnestesia a WHERE a.id_cirugia = c.sec OR (ISNULL(a.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND a.idOrden = c.id_orden))
        OR EXISTS (SELECT 1 FROM dbo.qvt_monitorizacion_anestesia ma WHERE ma.id_cirugia = c.sec)
        OR EXISTS (SELECT 1 FROM dbo.qvt_ingresocirugia ic WHERE ic.id_cirugia = c.sec)
        OR EXISTS (SELECT 1 FROM dbo.qvt_preanestesia pa WHERE pa.id_cirugia = c.sec)
        OR EXISTS (SELECT 1 FROM dbo.qvt_post_operatorio po WHERE po.id_cirugia = c.sec)
        OR EXISTS (SELECT 1 FROM dbo.qvt_verificacion v WHERE v.id_cirugia = c.sec OR (ISNULL(v.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND v.fichamedr = c.id_orden))
        """;

    public async Task<List<CirugiaProgramadaDto>> ObtenerCirugiasAsync(DateTime desde, DateTime hasta, bool limitarASucursal = false)
    {
        await VerificarColumnasAsync("qvt_calendario_cirugias", "sec", "codmed", "nhcl", "codprocedimiento", "fechacirugia", "horainicio", "horafinalizacion", "localidad", "estado");
        await AsegurarColumnasAnestesiologoCirugiaAsync();
        await AsegurarSalasQuirofanoAsync();
        return (await db.QueryAsync<CirugiaProgramadaDto>(@"
        SELECT c.sec Id,c.id_orden IdOrden,c.id_sala IdSala,ISNULL(s.codigo,'') Sala,c.codmed IdMedico,RTRIM(ISNULL(c.nommedico,'')) Medico,
        c.codanestesiologo IdAnestesiologo,RTRIM(ISNULL(c.nomanestesiologo,'')) Anestesiologo,
        RTRIM(ISNULL(c.cirujanos_adicionales_ids,'')) CirujanosAdicionalesIds,
        RTRIM(ISNULL(c.cirujanos_adicionales_nombres,'')) CirujanosAdicionalesNombres,
        ISNULL(c.codayudante,0) IdAyudante,RTRIM(ISNULL(c.nomayudante,'')) Ayudante,
        c.codcirculante IdCirculante,RTRIM(ISNULL(c.nomcirculante,'')) Circulante,
        RTRIM(ISNULL(c.intermitentes,'')) Intermitentes,
        c.nhcl Nhcl,RTRIM(ISNULL(c.nompaciente,'')) Paciente,
        c.codprocedimiento IdProcedimiento,RTRIM(ISNULL(c.nomprocedimiento,'')) Procedimiento,c.fechacirugia Fecha,RTRIM(c.horainicio) HoraInicio,
        RTRIM(c.horafinalizacion) HoraFin,c.localidad IdLocalidad,c.estado Estado,
        CAST(CASE WHEN UPPER(ISNULL(o.ordenaten_factura, 'N')) = 'S' THEN 1 ELSE 0 END AS bit) OrdenFacturada,
        CAST(CASE WHEN (" + CirugiaRealizadaCondicionSql + @") AND UPPER(ISNULL(o.ordenaten_factura, 'N')) = 'S' THEN 1 ELSE 0 END AS bit) Realizada,
        CAST(CASE WHEN c.estado = 'A' AND (" + CirugiaRealizadaCondicionSql + @") AND UPPER(ISNULL(o.ordenaten_factura, 'N')) <> 'S' THEN 1 ELSE 0 END AS bit) EnProceso,
        CASE
            WHEN c.estado <> 'A' THEN 'Cancelada'
            WHEN (" + CirugiaRealizadaCondicionSql + @") AND UPPER(ISNULL(o.ordenaten_factura, 'N')) = 'S' THEN 'Realizada'
            WHEN (EXISTS (SELECT 1 FROM dbo.qvt_post_operatorio po WITH (NOLOCK) WHERE po.id_cirugia = c.sec)
                  OR ISNULL(o.ordenAten_etapa, '') LIKE '%Recupera%') THEN 'En recuperación'
            WHEN EXISTS (SELECT 1 FROM dbo.qvt_Protocolo p WITH (NOLOCK) WHERE p.id_cirugia = c.sec OR (ISNULL(p.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND p.idOrden = c.id_orden))
                THEN 'Por facturar'
            WHEN (EXISTS (SELECT 1 FROM dbo.qvt_RegistroAnestesia a WITH (NOLOCK) WHERE a.id_cirugia = c.sec OR (ISNULL(a.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND a.idOrden = c.id_orden))
                  OR EXISTS (SELECT 1 FROM dbo.qvt_monitorizacion_anestesia ma WITH (NOLOCK) WHERE ma.id_cirugia = c.sec))
                THEN 'En quirófano'
            WHEN (EXISTS (SELECT 1 FROM dbo.qvt_verificacion v WITH (NOLOCK) WHERE v.id_cirugia = c.sec OR (ISNULL(v.id_cirugia, 0) = 0 AND c.id_orden IS NOT NULL AND v.fichamedr = c.id_orden))
                  OR EXISTS (SELECT 1 FROM dbo.qvt_ingresocirugia ic WITH (NOLOCK) WHERE ic.id_cirugia = c.sec)
                  OR EXISTS (SELECT 1 FROM dbo.qvt_preanestesia pa WITH (NOLOCK) WHERE pa.id_cirugia = c.sec))
                THEN 'En pre-cirugía'
            ELSE 'Programada'
        END EtapaProceso
        FROM qvt_calendario_cirugias c
        LEFT JOIN dbo.qvt_salas_quirofano s ON s.id=c.id_sala
        LEFT JOIN dbo.vt_ordenAtencion o WITH (NOLOCK) ON o.ordenAten_id = c.id_orden
        WHERE c.fechacirugia>=@Desde AND c.fechacirugia<DATEADD(day,1,@Hasta)
          AND c.localidad IN (" + AlcanceEmpresaClinica.Localidades + @")
          AND (@Sucursal IS NULL OR c.localidad=@Sucursal)
        ORDER BY c.fechacirugia,c.horainicio", new { Desde = desde.Date, Hasta = hasta.Date,
            UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0,
            Sucursal = limitarASucursal && !session.EsAdministrador ? (int?)session.Localidad : null })).ToList();
    }

    public async Task<bool> GuardarCirugiaAsync(CirugiaProgramadaDto x,int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        await VerificarColumnasAsync("qvt_calendario_cirugias", "sec", "codmed", "nhcl", "codprocedimiento", "idcliente", "fechacirugia", "horainicio", "horafinalizacion", "usering", "localidad", "nommedico", "nompaciente", "nomprocedimiento", "estado");
        await AsegurarColumnasAnestesiologoCirugiaAsync();
        await AsegurarSalasQuirofanoAsync();
        if(x.IdMedico<=0||x.IdAyudante<=0||x.IdAyudante==x.IdMedico||x.Nhcl<=0||x.IdProcedimiento<=0||x.IdLocalidad<=0||x.Fecha.Date<DateTime.Today||!HoraValida(x.HoraInicio,x.HoraFin))return false;
        if(x.Fecha.Date==DateTime.Today&&TimeSpan.TryParse(x.HoraInicio,out var horaInicioTs)&&horaInicioTs<DateTime.Now.TimeOfDay)return false;
        var titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(db, session);
        var equipo = new int?[] { x.IdMedico, x.IdAyudante, x.IdAnestesiologo, x.IdCirculante }
            .Concat((x.IdsCirujanosAdicionales ?? []).Select(id => (int?)id))
            .Where(id => id > 0).Select(id => id.GetValueOrDefault()).Distinct().ToArray();
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var bloqueoAgenda = await connection.ExecuteScalarAsync<int>("""
            DECLARE @Resultado int;
            EXEC @Resultado = sys.sp_getapplock @Resource='ForVets.AgendaQuirofano',
                @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000;
            SELECT @Resultado;
            """, transaction: transaction);
        if (bloqueoAgenda < 0) return false;

        var permitido = await connection.ExecuteScalarAsync<int>(
            $"""
            SELECT CASE WHEN @IdLocalidad IN ({AlcanceEmpresaClinica.Localidades})
              AND @Nhcl IN ({AlcanceEmpresaClinica.Pacientes})
              AND (SELECT COUNT(*) FROM dbo.vt_usuarios u JOIN dbo.vt_localidades l ON l.idEmpresa=u.idEmpresa
                   WHERE u.user_numero IN @Equipo AND l.loc_id=@IdLocalidad AND u.user_estado='A')=@CantidadEquipo
              AND EXISTS (SELECT 1 FROM VeterinariaFacturacion.dbo.PRODUCTO
                          WHERE CODIGO=@IdProcedimiento AND IDUSUARIO IN @Titulares)
              AND (@Id <= 0 OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q
                  WHERE q.sec=@Id AND q.localidad IN ({AlcanceEmpresaClinica.Localidades})))
              AND (@IdOrden IS NULL OR @IdOrden <= 0 OR EXISTS (
                  SELECT 1 FROM dbo.vt_ordenAtencion WHERE ordenAten_id=@IdOrden
                    AND ordenAten_nhcl=@Nhcl AND ordenAten_idlocalidad=@IdLocalidad
                    AND ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes})))
              THEN 1 ELSE 0 END
            """,
            new { x.Id, x.IdOrden, x.IdLocalidad, x.Nhcl, x.IdProcedimiento, Equipo = equipo,
                CantidadEquipo = equipo.Length, Titulares = titulares, UsuarioEmpresa = session.IdUser }, transaction);
        if (permitido == 0) return false;

        if (x.IdSala.HasValue)
        {
            var salaValida = await connection.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.qvt_salas_quirofano s
                JOIN dbo.vt_pisos p ON p.piso_id=s.id_piso
                WHERE s.id=@IdSala AND s.activa=1 AND p.piso_localidad=@IdLocalidad
                  AND ISNULL(p.piso_estado,'A')='A';
                """, new { x.IdSala, x.IdLocalidad }, transaction);
            if (salaValida == 0) return false;
        }
        else if (await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.qvt_salas_quirofano s
            JOIN dbo.vt_pisos p ON p.piso_id=s.id_piso
            WHERE s.activa=1 AND p.piso_localidad=@IdLocalidad AND ISNULL(p.piso_estado,'A')='A';
            """, new { x.IdLocalidad }, transaction) > 0) return false;

        int? idAnest = x.IdAnestesiologo is > 0 ? x.IdAnestesiologo : null;
        if (idAnest == x.IdMedico) idAnest = null;
        var idsAdicionales = (x.IdsCirujanosAdicionales ?? [])
            .Where(id => id > 0 && id != x.IdMedico && id != idAnest)
            .Distinct()
            .ToList();

        var tieneTablaPel = await connection.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_cita', 'U') IS NOT NULL THEN 1 ELSE 0 END",
            transaction: transaction) == 1;

        var idEmpresaCir = await connection.ExecuteScalarAsync<int>(
            "SELECT ISNULL(idEmpresa, 0) FROM dbo.vt_localidades WHERE loc_id = @IdLocalidad",
            new { x.IdLocalidad }, transaction);

        foreach (var idMedCheck in equipo)
        {
            var pCheck = new { x.Id, IdMedico = idMedCheck, x.IdLocalidad, x.IdSala, x.Fecha, x.HoraInicio, x.HoraFin, IdEmpresa = idEmpresaCir };
            var conflicto = await connection.QueryFirstOrDefaultAsync<int>(@"
                SELECT COUNT(1) FROM qvt_calendario_cirugias
                WHERE estado='A' AND sec<>@Id AND CAST(fechacirugia AS date)=CAST(@Fecha AS date)
                  AND (
                      codmed=@IdMedico
                      OR ISNULL(codanestesiologo,0)=@IdMedico
                      OR ISNULL(codayudante,0)=@IdMedico
                      OR ISNULL(codcirculante,0)=@IdMedico
                      OR (',' + ISNULL(cirujanos_adicionales_ids,'') + ',' LIKE '%,' + CAST(@IdMedico AS VARCHAR(20)) + ',%')
                      OR (localidad=@IdLocalidad AND (id_sala=@IdSala OR id_sala IS NULL OR @IdSala IS NULL))
                  )
                  AND CAST(horainicio AS time)<CAST(@HoraFin AS time)
                  AND CAST(horafinalizacion AS time)>CAST(@HoraInicio AS time)", pCheck, transaction);
            var bloqueo = await connection.QueryFirstOrDefaultAsync<int>(@"
                SELECT COUNT(1) FROM vt_calendarizacionHorariosMedicos
                WHERE cal_estado='A'
                  AND cal_idMedico=@IdMedico
                  AND cal_localidad=@IdLocalidad
                  AND CAST(cal_fecha AS date)=CAST(@Fecha AS date)
                  AND TRY_CONVERT(time,cal_desde)<TRY_CONVERT(time,@HoraFin)
                  AND TRY_CONVERT(time,CASE WHEN cal_hasta='24:00' THEN '23:59:59' ELSE cal_hasta END)>TRY_CONVERT(time,@HoraInicio)", pCheck, transaction);
            var citaConflicto = await connection.QueryFirstOrDefaultAsync<int>(@"
                SELECT COUNT(1) FROM vt_citas
                WHERE ISNULL(ci_estado,'A')<>'I' AND ISNULL(ci_estadocita,'') NOT IN ('X','CANCELADA')
                  AND UPPER(ISNULL(ci_estadocita,'')) NOT LIKE 'CANCEL%'
                  AND ci_usuario=@IdMedico
                  AND ci_localidad=@IdLocalidad
                  AND CAST(ci_fecha AS date)=CAST(@Fecha AS date)
                  AND TRY_CONVERT(time,ci_hora) IS NOT NULL
                  AND DATEADD(minute,30,TRY_CONVERT(time,ci_hora))>TRY_CONVERT(time,@HoraInicio)
                  AND TRY_CONVERT(time,ci_hora)<TRY_CONVERT(time,@HoraFin)", pCheck, transaction);
            var pelConflicto = tieneTablaPel
                ? await connection.QueryFirstOrDefaultAsync<int>(@"
                    SELECT COUNT(1)
                    FROM dbo.vt_peluqueria_cita pc WITH (NOLOCK)
                    LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = pc.IdOrdenGenerada
                    WHERE pc.IdEmpresa = @IdEmpresa
                      AND pc.IdResponsable = @IdMedico
                      AND pc.FechaCita = CAST(@Fecha AS date)
                      AND pc.Estado <> 'CANCELADA'
                      AND (pc.Estado <> 'COMPLETADA' OR (o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO'))
                      AND TRY_CONVERT(time, pc.HoraInicio) < TRY_CONVERT(time, @HoraFin)
                      AND TRY_CONVERT(time, pc.HoraFin) > TRY_CONVERT(time, @HoraInicio)", pCheck, transaction)
                : 0;
            if (conflicto > 0 || bloqueo > 0 || citaConflicto > 0 || pelConflicto > 0) return false;
        }

        // Validar que el mismo paciente no tenga cirugía, cita médica ni peluquería activa/sin facturar en la misma franja horaria.
        var pPac = new { x.Id, x.Nhcl, x.Fecha, x.HoraInicio, x.HoraFin, IdEmpresa = idEmpresaCir };
        var pacCirConflicto = await connection.QueryFirstOrDefaultAsync<int>(@"
            SELECT COUNT(1) FROM qvt_calendario_cirugias
            WHERE estado='A' AND sec<>@Id AND nhcl=@Nhcl AND CAST(fechacirugia AS date)=CAST(@Fecha AS date)
              AND CAST(horainicio AS time)<CAST(@HoraFin AS time)
              AND CAST(horafinalizacion AS time)>CAST(@HoraInicio AS time)", pPac, transaction);
        var pacCitaConflicto = await connection.QueryFirstOrDefaultAsync<int>(@"
            SELECT COUNT(1) FROM vt_citas
            WHERE ISNULL(ci_estado,'A')<>'I' AND ISNULL(ci_estadocita,'') NOT IN ('X','CANCELADA')
              AND UPPER(ISNULL(ci_estadocita,'')) NOT LIKE 'CANCEL%'
              AND ci_nhcl=@Nhcl
              AND CAST(ci_fecha AS date)=CAST(@Fecha AS date)
              AND TRY_CONVERT(time,ci_hora) IS NOT NULL
              AND DATEADD(minute,30,TRY_CONVERT(time,ci_hora))>TRY_CONVERT(time,@HoraInicio)
              AND TRY_CONVERT(time,ci_hora)<TRY_CONVERT(time,@HoraFin)", pPac, transaction);
        var pacPelConflicto = tieneTablaPel
            ? await connection.QueryFirstOrDefaultAsync<int>(@"
                SELECT COUNT(1)
                FROM dbo.vt_peluqueria_cita pc WITH (NOLOCK)
                LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = pc.IdOrdenGenerada
                WHERE pc.IdEmpresa = @IdEmpresa
                  AND pc.Nhcl = @Nhcl
                  AND pc.FechaCita = CAST(@Fecha AS date)
                  AND pc.Estado <> 'CANCELADA'
                  AND (pc.Estado <> 'COMPLETADA' OR (o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO'))
                  AND TRY_CONVERT(time, pc.HoraInicio) < TRY_CONVERT(time, @HoraFin)
                  AND TRY_CONVERT(time, pc.HoraFin) > TRY_CONVERT(time, @HoraInicio)", pPac, transaction)
            : 0;
        if (pacCirConflicto > 0 || pacCitaConflicto > 0 || pacPelConflicto > 0) return false;

        string? nomAnest = null;
        if (idAnest.HasValue)
            nomAnest = await db.QueryFirstOrDefaultAsync<string>("SELECT RTRIM(ISNULL(user_nombre,'')) FROM vt_usuarios WHERE user_numero=@Id", new { Id = idAnest.Value });

        string? nomAyudante = await db.QueryFirstOrDefaultAsync<string>("SELECT RTRIM(ISNULL(user_nombre,'')) FROM vt_usuarios WHERE user_numero=@Id", new { Id = x.IdAyudante });

        int? idCirculante = x.IdCirculante is > 0 && x.IdCirculante != x.IdMedico && x.IdCirculante != x.IdAyudante ? x.IdCirculante : null;
        string? nomCirculante = null;
        if (idCirculante.HasValue)
            nomCirculante = await db.QueryFirstOrDefaultAsync<string>("SELECT RTRIM(ISNULL(user_nombre,'')) FROM vt_usuarios WHERE user_numero=@Id", new { Id = idCirculante.Value });

        string? intermitentes = string.IsNullOrWhiteSpace(x.Intermitentes) ? null : x.Intermitentes.Trim();
        if (intermitentes is { Length: > 250 }) intermitentes = intermitentes[..250];

        string? cirujanosAdicIds = null;
        string? cirujanosAdicNombres = null;
        if (idsAdicionales.Count > 0)
        {
            cirujanosAdicIds = string.Join(",", idsAdicionales);
            var nombres = (await db.QueryAsync<string>(
                "SELECT RTRIM(ISNULL(user_nombre,'')) FROM vt_usuarios WHERE user_numero IN @Ids ORDER BY user_nombre",
                new { Ids = idsAdicionales })).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (nombres.Count > 0)
                cirujanosAdicNombres = string.Join(", ", nombres);
        }

        int? idOrdenVinculada = x.IdOrden is > 0 ? x.IdOrden : null;
        if (x.Id <= 0 && idOrdenVinculada is > 0)
        {
            // Las cirugías ambulatorias (sin hospitalización) deben generar su propio número de orden
            // para no mezclarse con la orden de consulta/anamnesis al momento de facturar.
            var mantenerMismaOrden = await connection.ExecuteScalarAsync<int>(@"
                SELECT CASE WHEN
                    (OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NOT NULL
                     AND EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden AND estado = 'A'))
                    OR EXISTS (SELECT 1 FROM dbo.vt_fichamedica WHERE med_orden = @IdOrden AND ISNULL(med_requiereHospitalizacion, 0) = 1)
                    OR (NOT EXISTS (SELECT 1 FROM dbo.vt_fichamedica WHERE med_orden = @IdOrden)
                        AND EXISTS (SELECT 1 FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden AND (ISNULL(ordenAten_tipoConsulta, 0) = 3 OR ISNULL(ordenAten_Despacho, 0) = 4)))
                THEN 1 ELSE 0 END",
                new { IdOrden = idOrdenVinculada.Value }, transaction);

            if (mantenerMismaOrden == 0)
                idOrdenVinculada = null;
        }
        if (x.Id <= 0 && idOrdenVinculada is null)
        {
            idOrdenVinculada = await connection.QueryFirstOrDefaultAsync<int?>($@"
                DECLARE @IdCliente INT = 0;
                DECLARE @NombreProp NVARCHAR(200) = '';
                DECLARE @TipoOrigen VARCHAR(5) = 'M';
                DECLARE @IdEsp INT = 0;
                DECLARE @Prefijo VARCHAR(10) = 'CIR';
                DECLARE @SigNum INT = 1;
                DECLARE @EmpresaCirugia INT = (SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id = @IdLocalidad);

                SELECT TOP 1
                    @IdCliente = ISNULL(p.mas_idcliente, 0),
                    @NombreProp = LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))),
                    @TipoOrigen = ISNULL(NULLIF(RTRIM(p.mas_origen), ''), 'M')
                FROM vt_pacientes p
                LEFT JOIN vt_clientes c ON c.pa_codigo = p.mas_idcliente
                WHERE p.mas_nhcl = @Nhcl;

                {AlcanceEmpresaClinica.SeleccionarEspecialidadCirugia("@IdMedico")}

                SELECT @SigNum = COUNT(1) + 1
                FROM vt_ordenAtencion
                WHERE CAST(ordenAten_fecha AS DATE) = CAST(@Fecha AS DATE)
                  AND ordenAten_esp_numero = @IdEsp
                  AND ordenAten_idlocalidad IN (SELECT l.loc_id FROM dbo.vt_localidades l
                      WHERE l.idEmpresa = @EmpresaCirugia);

                DECLARE @TurnoCodigo VARCHAR(20) = @Prefijo + '-' + RIGHT('00' + CAST(@SigNum AS VARCHAR(10)), CASE WHEN @SigNum < 100 THEN 2 ELSE LEN(CAST(@SigNum AS VARCHAR(10))) END);

                INSERT INTO vt_ordenAtencion (
                    ordenAten_nombre, ordenAten_idcliente, ordenAten_nhcl, ordenAten_idMedico,
                    ordenAten_estado, ordenAten_fecha, ordenAten_esp_numero, ordenAten_idlocalidad,
                    ordenAten_hora, ordenAten_IdUsuario, ordenaten_IPOrigen, ordenAten_etapa,
                    ordenAten_Tipo, ordenAten_Despacho, ordenAten_turno,
                    ordenAten_esProcedimiento, ordenAten_triajeMedico, ordenAten_tipoConsulta, idEmpresa
                ) VALUES (
                    @NombreProp, @IdCliente, @Nhcl, @IdMedico,
                    'A', CAST(@Fecha AS DATE), @IdEsp, @IdLocalidad,
                    @HoraInicio, @Usuario, 'AgendaCirugia', 'Quirófano',
                    @TipoOrigen, 4, @TurnoCodigo,
                    0, 0, 3, @EmpresaCirugia
                );
                SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new { x.Nhcl, x.IdMedico, x.Fecha, x.IdLocalidad, x.HoraInicio, Usuario = idUsuario }, transaction);
        }

        var sql=x.Id>0?@"UPDATE q SET id_orden=@IdOrden,id_sala=@IdSala,codmed=@IdMedico,codanestesiologo=@IdAnestesiologo,nomanestesiologo=@NomAnestesiologo,cirujanos_adicionales_ids=@CirujanosAdicIds,cirujanos_adicionales_nombres=@CirujanosAdicNombres,codayudante=@IdAyudante,nomayudante=@NomAyudante,codcirculante=@IdCirculante,nomcirculante=@NomCirculante,intermitentes=@Intermitentes,nhcl=@Nhcl,codprocedimiento=@IdProcedimiento,fechacirugia=@Fecha,horainicio=@HoraInicio,horafinalizacion=@HoraFin,localidad=@IdLocalidad,nommedico=u.user_nombre,nompaciente=p.mas_nombre,nomprocedimiento=RTRIM(ISNULL(pr.NOMBRE,'')),idcliente=p.mas_idcliente FROM qvt_calendario_cirugias q INNER JOIN vt_usuarios u ON u.user_numero=@IdMedico INNER JOIN vt_pacientes p ON p.mas_nhcl=@Nhcl INNER JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO=@IdProcedimiento WHERE q.sec=@Id":@"INSERT INTO qvt_calendario_cirugias(id_orden,id_sala,codmed,codanestesiologo,nomanestesiologo,cirujanos_adicionales_ids,cirujanos_adicionales_nombres,codayudante,nomayudante,codcirculante,nomcirculante,intermitentes,nhcl,codprocedimiento,idcliente,fechacirugia,horainicio,horafinalizacion,usering,localidad,nommedico,nompaciente,nomprocedimiento,estado) SELECT @IdOrden,@IdSala,@IdMedico,@IdAnestesiologo,@NomAnestesiologo,@CirujanosAdicIds,@CirujanosAdicNombres,@IdAyudante,@NomAyudante,@IdCirculante,@NomCirculante,@Intermitentes,@Nhcl,@IdProcedimiento,p.mas_idcliente,@Fecha,@HoraInicio,@HoraFin,@Usuario,@IdLocalidad,u.user_nombre,p.mas_nombre,RTRIM(ISNULL(pr.NOMBRE,'')),'A' FROM vt_pacientes p CROSS JOIN vt_usuarios u CROSS JOIN VeterinariaFacturacion.dbo.PRODUCTO pr WHERE p.mas_nhcl=@Nhcl AND u.user_numero=@IdMedico AND pr.CODIGO=@IdProcedimiento";
        var ok=await connection.ExecuteAsync(sql,new{x.Id,x.IdSala,IdOrden=idOrdenVinculada,x.IdMedico,IdAnestesiologo=idAnest,NomAnestesiologo=nomAnest,CirujanosAdicIds=cirujanosAdicIds,CirujanosAdicNombres=cirujanosAdicNombres,x.IdAyudante,NomAyudante=nomAyudante,IdCirculante=idCirculante,NomCirculante=nomCirculante,Intermitentes=intermitentes,x.Nhcl,x.IdProcedimiento,x.Fecha,x.HoraInicio,x.HoraFin,x.IdLocalidad,Usuario=idUsuario}, transaction)>0;
        if(ok)
        {
            await connection.ExecuteAsync(@"
                IF OBJECT_ID('dbo.vt_cirugia_ordenes', 'U') IS NOT NULL
                BEGIN
                    UPDATE TOP (1) dbo.vt_cirugia_ordenes
                    SET cirO_estado = 'AGENDADA'
                    WHERE cirO_nhcl = @Nhcl
                      AND cirO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + @")
                      AND cirO_estado = 'PENDIENTE_CITA'
                      AND (cirO_idProdu = @IdProcedimiento OR cirO_idProdu = 0);
                END", new { x.Nhcl, x.IdProcedimiento, UsuarioEmpresa = session.IdUser }, transaction);
            await transaction.CommitAsync();
            x.IdOrden = idOrdenVinculada;
            await db.RegistrarBitacoraAsync($"Programación de cirugía NHCL {x.Nhcl} Orden #{idOrdenVinculada}",idUsuario);
        }
        return ok;
    }
    public async Task<bool> CancelarCirugiaAsync(int id,int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario) return false;
        await AsegurarColumnasAnestesiologoCirugiaAsync();
        const string filtro = " WHERE c.sec=@Id AND c.estado='A' AND c.localidad IN (" + AlcanceEmpresaClinica.Localidades + ") AND NOT (" + CirugiaRealizadaCondicionSql + ")";
        var parametros = new { Id = id, Usuario = idUsuario, UsuarioEmpresa = session.IdUser };
        var info = await db.QueryFirstOrDefaultAsync<(int? IdOrden, int Nhcl, int IdProcedimiento)?>(
            "SELECT c.id_orden AS IdOrden, c.nhcl AS Nhcl, c.codprocedimiento AS IdProcedimiento FROM qvt_calendario_cirugias c" + filtro,
            parametros);
        var ok=await db.ExecuteAsync("UPDATE c SET c.estado='I',c.fechaelimina=GETDATE(),c.quienelimina=@Usuario FROM qvt_calendario_cirugias c" + filtro, parametros)>0;
        if(ok)
        {
            if (info is { IdOrden: > 0 } reg)
            {
                await db.ExecuteAsync(@"
                    IF NOT EXISTS (SELECT 1 FROM vt_fichamedica WHERE med_orden = @IdOrden)
                       AND (OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NULL OR NOT EXISTS (SELECT 1 FROM hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden AND estado = 'A'))
                       AND NOT EXISTS (SELECT 1 FROM qvt_calendario_cirugias WHERE id_orden = @IdOrden AND estado = 'A')
                    BEGIN
                        UPDATE vt_ordenAtencion SET ordenAten_estado = 'I'
                        WHERE ordenAten_id = @IdOrden AND ordenAten_nhcl = @Nhcl
                          AND ordenAten_id IN (" + AlcanceEmpresaClinica.Ordenes + @");
                    END
                    IF OBJECT_ID('dbo.vt_cirugia_ordenes', 'U') IS NOT NULL
                    BEGIN
                        UPDATE TOP (1) dbo.vt_cirugia_ordenes
                        SET cirO_estado = 'PENDIENTE_CITA'
                        WHERE cirO_nhcl = @Nhcl AND cirO_idProdu = @IdProcedimiento AND cirO_estado = 'AGENDADA'
                          AND cirO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + @");
                    END", new { IdOrden = reg.IdOrden.Value, reg.Nhcl, reg.IdProcedimiento, UsuarioEmpresa = session.IdUser });
            }
            await db.RegistrarBitacoraAsync($"Cancela cirugía programada {id}",idUsuario);
        }
        return ok;
    }

    public async Task<List<SelectorClinicoDto>> ObtenerMedicosAsync()=>(await db.QueryAsync<SelectorClinicoDto>(@"
        SELECT CONVERT(int,u.user_numero) Id,
               RTRIM(u.user_nombre) + CASE 
                   WHEN UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%AUXILIAR%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%ENFERMER%' OR ISNULL(u.user_tipouser_numero,0)=11 
                       THEN ' (Auxiliar)' 
                   WHEN UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%PELUQUER%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%GROOM%' OR ISNULL(u.user_tipouser_numero,0)=15
                       THEN ' (Peluquero)'
                   ELSE ' (Médico)' 
               END Descripcion,
               CONVERT(int,ISNULL(u.user_esp_numero,0)) IdRelacionado,
               CASE 
                   WHEN UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%AUXILIAR%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%ENFERMER%' OR ISNULL(u.user_tipouser_numero,0)=11 
                       THEN 'Auxiliar' 
                   WHEN UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%PELUQUER%' OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%GROOM%' OR ISNULL(u.user_tipouser_numero,0)=15
                       THEN 'Peluquero'
                   ELSE 'Medico' 
               END Rol
        FROM vt_usuarios u
        LEFT JOIN vt_tipos_usuarios t ON t.tipuser_numero=u.user_tipouser_numero
        WHERE u.user_estado='A'
          AND u.idEmpresa IN (" + AlcanceEmpresaClinica.Empresa + @")
          AND (
              u.user_numero = @UsuarioSesion
              OR ISNULL(u.user_tipouser_numero,0) IN (2, 11, 15)
              OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%AUXILIAR%'
              OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%ENFERMER%'
              OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%PELUQUER%'
              OR UPPER(ISNULL(t.tipuser_descripcion,'')) LIKE '%GROOM%'
              OR ISNULL(u.user_esp_numero,0)>0
              OR UPPER(LTRIM(RTRIM(ISNULL(u.user_tipomedico,'')))) IN ('P','L','E')
          )
        ORDER BY u.user_nombre", new { UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0, UsuarioSesion = session.IsAuthenticated ? session.IdUser : 0 })).ToList();
    public async Task<List<SelectorClinicoDto>> ObtenerLocalidadesSelectorAsync() =>
        (await auth.ObtenerLocalidadesUsuarioAsync(soloEmpresa: true))
            .Select(sede => new SelectorClinicoDto { Id = sede.Id, Descripcion = sede.Descripcion })
            .ToList();
    public async Task<List<UsuarioLocalidadAsignadaDto>> ObtenerLocalidadesAsignadasMedicosAsync() =>
        (await db.QueryAsync<UsuarioLocalidadAsignadaDto>(@"
            SELECT CONVERT(int, ul.ul_idUsuario) AS IdUsuario, CONVERT(int, ul.ul_idLocalidad) AS IdLocalidad
            FROM vt_usuarioLocalidades ul
            INNER JOIN vt_localidades l ON l.loc_id = ul.ul_idLocalidad
            INNER JOIN vt_usuarios u ON u.user_numero = ul.ul_idUsuario AND u.idEmpresa = l.idEmpresa
            WHERE ISNULL(ul.ul_estado, 'A') = 'A'
              AND ISNULL(l.loc_estado, 'A') = 'A'
              AND u.user_estado = 'A'
              AND l.idEmpresa IN (" + AlcanceEmpresaClinica.Empresa + ")",
            new { UsuarioEmpresa = session.IsAuthenticated ? session.IdUser : 0 })).ToList();
    public async Task<List<SelectorClinicoDto>> ObtenerEspecialidadesSelectorAsync()
    {
        var filtro = AlcanceEmpresaClinica.FiltroCatalogo("e", "empresa.idEmpresa",
            AdministracionClinicaService.FiltroPredeterminado("especialidades", "e.es_id"));
        string sql = $"""
            SELECT CONVERT(int, e.es_id) Id, RTRIM(e.es_descripcion) Descripcion
            FROM vt_especialidades e CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
            WHERE {filtro}
            ORDER BY e.es_descripcion
            """;
        return (await db.QueryAsync<SelectorClinicoDto>(sql, new { UsuarioEmpresa = session.IdUser })).ToList();
    }
    public async Task<List<SelectorClinicoDto>> BuscarPacientesAsync(string filtro)=>(await db.QueryAsync<SelectorClinicoDto>("SELECT TOP 100 mas_nhcl Id,RTRIM(mas_nombre)+' · NHCL '+CAST(mas_folioEmpresa AS varchar(20)) Descripcion,mas_idcliente IdRelacionado FROM vt_pacientes WHERE mas_estado='A' AND EXISTS (SELECT 1 FROM dbo.vt_clientes c JOIN dbo.vt_usuarioContexto actor ON actor.idEmpresa=c.idEmpresa JOIN dbo.EMPRESA empresa ON empresa.idEmpresa=actor.idEmpresa AND empresa.estado=1 WHERE c.pa_codigo=vt_pacientes.mas_idcliente AND actor.user_numero=@UsuarioEmpresa AND actor.user_estado='A') AND (@Filtro='' OR mas_nombre LIKE '%'+@Filtro+'%' OR CAST(mas_folioEmpresa AS varchar(20)) LIKE '%'+@Filtro+'%') ORDER BY mas_nombre",new{Filtro=filtro?.Trim()??"", UsuarioEmpresa=session.IsAuthenticated ? session.IdUser : 0})).ToList();
    public async Task<List<SelectorClinicoDto>> BuscarProcedimientosAsync(string filtro) =>
        (await db.QueryAsync<SelectorClinicoDto>(@"
            DECLARE @TieneCatCirugias BIT = CASE WHEN EXISTS (
                SELECT 1
                FROM VeterinariaFacturacion.dbo.PRODUCTO p0
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t0 ON t0.IDTIPOPRODUCTO = p0.TIPO_PRODUCTO
                WHERE ISNULL(p0.ESTADO, 1) = 1
                  AND p0.IDUSUARIO IN @Titulares
                  AND UPPER(LTRIM(RTRIM(ISNULL(t0.DESCRIPCION, '')))) IN (N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA')
            ) THEN 1 ELSE 0 END;

            SELECT TOP 100
                p.CODIGO AS Id,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Descripcion,
                ISNULL(p.IDSUBTIPO, 0) AS IdRelacionado
            FROM VeterinariaFacturacion.dbo.PRODUCTO p
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND p.IDUSUARIO IN @Titulares
              AND (
                    (@TieneCatCirugias = 1 AND UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) IN (N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA'))
                    OR
                    (@TieneCatCirugias = 0 AND UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) IN ('SERVICIOS', N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA'))
                  )
              AND (@Filtro = '' OR p.NOMBRE LIKE '%' + @Filtro + '%' OR CAST(p.CODIGO AS VARCHAR(20)) LIKE '%' + @Filtro + '%' OR ISNULL(p.CODIGO_PRINCIPAL, '') LIKE '%' + @Filtro + '%')
            ORDER BY p.NOMBRE", new { Filtro = filtro?.Trim() ?? "", Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(db, session) })).ToList();

    private static bool HoraValida(string desde,string hasta,bool admiteFinDia=false)
    {
        if(admiteFinDia&&hasta=="24:00")hasta="23:59:59";
        return TimeSpan.TryParse(desde,out var d)&&TimeSpan.TryParse(hasta,out var h)&&d<h;
    }

    private static (string Select,string Insert,string Update,string Existe) SqlCatalogo(string tipo)=>tipo switch{
        "diagnosticos"=>("SELECT c.cie_codigo Id,RTRIM(c.cie_diagnostico) Descripcion,c.cie_grupodiag IdGrupo,RTRIM(ISNULL(g.vt_grupodes,'')) Grupo,RTRIM(ISNULL(c.cie_tipo,'')) Tipo,'A' Estado FROM vt_cie10 c LEFT JOIN vt_grupos_diagnosticos g ON g.vt_grupodiag=c.cie_grupodiag ORDER BY c.cie_diagnostico","INSERT INTO vt_cie10(cie_diagnostico,cie_grupodiag,cie_tipo,idEmpresa) VALUES(@Descripcion,@IdGrupo,@Tipo,@Empresa)","UPDATE vt_cie10 SET cie_diagnostico=@Descripcion,cie_grupodiag=@IdGrupo,cie_tipo=@Tipo WHERE cie_codigo=@Id","SELECT COUNT(1) FROM vt_cie10 WHERE UPPER(LTRIM(RTRIM(cie_diagnostico)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND cie_codigo<>@Id"),
        "productos"=>("SELECT p.prod_id Id,RTRIM(p.prod_descripcion) Descripcion,p.prod_grupo IdGrupo,RTRIM(ISNULL(g.des_grupoprod,'')) Grupo,RTRIM(ISNULL(p.prod_tipo,'')) Tipo,p.prod_estado Estado FROM vt_productos p LEFT JOIN vt_grupos_productos g ON g.id_grupoprod=p.prod_grupo ORDER BY p.prod_descripcion","INSERT INTO vt_productos(prod_descripcion,prod_grupo,prod_estado,prod_tipo) VALUES(@Descripcion,@IdGrupo,@Estado,@Tipo)","UPDATE vt_productos SET prod_descripcion=@Descripcion,prod_grupo=@IdGrupo,prod_estado=@Estado,prod_tipo=@Tipo WHERE prod_id=@Id","SELECT COUNT(1) FROM vt_productos WHERE UPPER(LTRIM(RTRIM(prod_descripcion)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND prod_id<>@Id"),
        "laboratorio"=>("SELECT p.lab_id Id,RTRIM(p.lab_descripcion) Descripcion,p.lab_grupo IdGrupo,RTRIM(ISNULL(g.grupo_descripcion,'')) Grupo,'' Tipo,ISNULL(p.estado,'A') Estado FROM vt_pruebas_laboratorio p LEFT JOIN vt_grupos_laboratorio g ON g.grupo_id=p.lab_grupo ORDER BY p.lab_descripcion","INSERT INTO vt_pruebas_laboratorio(lab_descripcion,lab_grupo,estado,idEmpresa) VALUES(@Descripcion,@IdGrupo,@Estado,@Empresa)","UPDATE vt_pruebas_laboratorio SET lab_descripcion=@Descripcion,lab_grupo=@IdGrupo,estado=@Estado WHERE lab_id=@Id","SELECT COUNT(1) FROM vt_pruebas_laboratorio WHERE UPPER(LTRIM(RTRIM(lab_descripcion)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND lab_id<>@Id"),
        "grupos-diagnosticos"=>("SELECT vt_grupodiag Id,RTRIM(vt_grupodes) Descripcion,'A' Estado FROM vt_grupos_diagnosticos ORDER BY vt_grupodes","INSERT INTO vt_grupos_diagnosticos(vt_grupodes,idEmpresa) VALUES(@Descripcion,@Empresa)","UPDATE vt_grupos_diagnosticos SET vt_grupodes=@Descripcion WHERE vt_grupodiag=@Id","SELECT COUNT(1) FROM vt_grupos_diagnosticos WHERE UPPER(LTRIM(RTRIM(vt_grupodes)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND vt_grupodiag<>@Id"),
        "grupos-productos"=>("SELECT id_grupoprod Id,RTRIM(des_grupoprod) Descripcion,grupoprod_estado Estado FROM vt_grupos_productos ORDER BY des_grupoprod","INSERT INTO vt_grupos_productos(des_grupoprod,grupoprod_estado) VALUES(@Descripcion,@Estado)","UPDATE vt_grupos_productos SET des_grupoprod=@Descripcion,grupoprod_estado=@Estado WHERE id_grupoprod=@Id","SELECT COUNT(1) FROM vt_grupos_productos WHERE UPPER(LTRIM(RTRIM(des_grupoprod)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND id_grupoprod<>@Id"),
        "grupos-laboratorio"=>("SELECT grupo_id Id,RTRIM(grupo_descripcion) Descripcion,estado Estado FROM vt_grupos_laboratorio ORDER BY grupo_descripcion","INSERT INTO vt_grupos_laboratorio(grupo_descripcion,estado,idEmpresa) VALUES(@Descripcion,@Estado,@Empresa)","UPDATE vt_grupos_laboratorio SET grupo_descripcion=@Descripcion,estado=@Estado WHERE grupo_id=@Id","SELECT COUNT(1) FROM vt_grupos_laboratorio WHERE UPPER(LTRIM(RTRIM(grupo_descripcion)))=UPPER(LTRIM(RTRIM(@Descripcion))) AND grupo_id<>@Id"),
        _=>throw new ArgumentException("Catálogo no soportado.",nameof(tipo))};
    public async Task<List<CatalogoOperativoDto>> ObtenerCatalogoAsync(string tipo)
    {
        if (tipo == "productos") return await eFactCatalog.ObtenerProductosAsync();
        if (tipo == "grupos-productos") return await eFactCatalog.ObtenerCategoriasAsync();
        if (tipo == "subgrupos-productos") return await eFactCatalog.ObtenerSubcategoriasAsync();
        if (!session.IsAuthenticated) return [];
        var empresa = await db.ExecuteScalarAsync<int?>(
            AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = session.IdUser });
        if (!empresa.HasValue) return [];
        var q = SqlCatalogo(tipo);
        if (tipo == "diagnosticos")
        {
            return (await db.QueryAsync<CatalogoOperativoDto>("""
                SELECT c.cie_codigo Id, RTRIM(COALESCE(e.descripcion, c.cie_diagnostico)) Descripcion,
                       COALESCE(e.idGrupo, c.cie_grupodiag) IdGrupo, RTRIM(ISNULL(g.vt_grupodes, '')) Grupo,
                       RTRIM(COALESCE(e.tipo, c.cie_tipo, '')) Tipo,
                       CASE WHEN e.oculto = 1 THEN 'I' ELSE 'A' END Estado
                FROM dbo.vt_cie10 c
                LEFT JOIN dbo.vt_cie10_empresa e ON e.cie_codigo = c.cie_codigo AND e.idEmpresa = @Empresa
                LEFT JOIN dbo.vt_grupos_diagnosticos g ON g.vt_grupodiag = COALESCE(e.idGrupo, c.cie_grupodiag)
                    AND (g.idEmpresa IS NULL OR g.idEmpresa = @Empresa)
                WHERE (c.idEmpresa IS NULL OR c.idEmpresa = @Empresa) AND ISNULL(g.archivado, 0) = 0
                ORDER BY Descripcion, Id
                """, new { Empresa = empresa })).ToList();
        }
        if (EsCatalogoDiagnostico(tipo))
        {
            var sqlCompartido = q.Select.Insert(q.Select.LastIndexOf(" ORDER BY ", StringComparison.OrdinalIgnoreCase),
                " WHERE (idEmpresa IS NULL OR idEmpresa = @Empresa) AND archivado = 0");
            sqlCompartido = sqlCompartido.Insert(sqlCompartido.IndexOf(" FROM ", StringComparison.OrdinalIgnoreCase),
                ", CAST(CASE WHEN idEmpresa = @Empresa THEN 1 ELSE 0 END AS bit) PuedeEditar");
            return (await db.QueryAsync<CatalogoOperativoDto>(sqlCompartido, new { Empresa = empresa })).ToList();
        }
        var (tabla, referencia, grupo, idGrupo) = TablasCatalogoOperativo(tipo);
        var filtro = await AlcanceEmpresaClinica.FiltroCatalogoAsync(db, tabla, referencia);
        if (grupo is not null)
        {
            var filtroGrupo = await AlcanceEmpresaClinica.FiltroCatalogoAsync(db, grupo, "g");
            filtro += $" AND ({filtroGrupo} OR g.{idGrupo} IS NULL)";
        }
        var orden = q.Select.LastIndexOf(" ORDER BY ", StringComparison.OrdinalIgnoreCase);
        var sql = q.Select.Insert(orden, $" WHERE {filtro}");
        return (await db.QueryAsync<CatalogoOperativoDto>(sql, new { Empresa = empresa })).ToList();
    }
    public async Task<bool> GuardarCatalogoAsync(string tipo,CatalogoOperativoDto x,int idUsuario)
    {
        if (!session.IsAuthenticated || session.IdUser != idUsuario || session.TipoUser != 1) return false;
        if (tipo == "productos") return await eFactCatalog.GuardarProductoAsync(x);
        if (tipo == "grupos-productos") return await eFactCatalog.GuardarCategoriaAsync(x);
        if (tipo == "subgrupos-productos") return await eFactCatalog.GuardarSubcategoriaAsync(x);
        if (string.IsNullOrWhiteSpace(x.Descripcion)) return false;
        var empresa = await db.ExecuteScalarAsync<int?>(
            AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = idUsuario });
        if (!empresa.HasValue) return false;
        x.Descripcion = x.Descripcion.Trim();
        var (tabla, _, grupo, idGrupo) = TablasCatalogoOperativo(tipo);
        var args = new
        {
            x.Id, x.IdGrupo, x.Descripcion, x.Tipo, x.Estado, Empresa = empresa,
            Plataforma = session.EsAdministradorPlataforma, Historica = AlcanceEmpresaClinica.EmpresaHistorica
        };
        if (grupo is not null)
        {
            var alcanceGrupo = EsCatalogoDiagnostico(tipo) ? " AND (g.idEmpresa IS NULL OR g.idEmpresa = @Empresa) AND g.archivado = 0" :
                " AND " + AlcanceEmpresaClinica.FiltroCatalogo("g", "@Empresa");
            if (!(tipo == "diagnosticos" && x.Id > 0 && x.IdGrupo is null) &&
                (x.IdGrupo is not > 0 || await db.ExecuteScalarAsync<int>(
                $"SELECT COUNT(*) FROM dbo.{grupo} g WHERE g.{idGrupo} = @IdGrupo{alcanceGrupo}", args) == 0))
                return false;
        }

        var q = SqlCatalogo(tipo);
        if (tipo == "diagnosticos")
        {
            if (x.Descripcion.Length > 300 || x.Tipo.Length > 1) return false;
            if (await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.vt_cie10 c
                LEFT JOIN dbo.vt_cie10_empresa e ON e.cie_codigo = c.cie_codigo AND e.idEmpresa = @Empresa
                WHERE (c.idEmpresa IS NULL OR c.idEmpresa = @Empresa)
                  AND c.cie_codigo <> @Id AND UPPER(TRIM(COALESCE(e.descripcion, c.cie_diagnostico))) = UPPER(@Descripcion)
                """, args) > 0) return false;
            var editar = x.Id > 0;
            var sqlDiagnostico = editar ? """
                MERGE dbo.vt_cie10_empresa WITH (HOLDLOCK) AS destino
                USING (SELECT cie_codigo FROM dbo.vt_cie10 WHERE cie_codigo = @Id
                    AND (idEmpresa IS NULL OR idEmpresa = @Empresa)) AS origen
                ON destino.idEmpresa = @Empresa AND destino.cie_codigo = origen.cie_codigo
                WHEN MATCHED THEN UPDATE SET descripcion = @Descripcion, idGrupo = @IdGrupo, tipo = @Tipo
                WHEN NOT MATCHED THEN INSERT (idEmpresa, cie_codigo, descripcion, idGrupo, tipo)
                    VALUES (@Empresa, @Id, @Descripcion, @IdGrupo, @Tipo);
                """ : q.Insert;
            var cambiado = await db.ExecuteAsync(sqlDiagnostico, args) > 0;
            if (cambiado) await db.RegistrarBitacoraAsync($"Catálogo diagnósticos: {x.Descripcion}", idUsuario);
            return cambiado;
        }
        var alcance = EsCatalogoDiagnostico(tipo) ? " AND (idEmpresa IS NULL OR idEmpresa = @Empresa)" :
            " AND " + AlcanceEmpresaClinica.FiltroCatalogo(tabla, "@Empresa");
        if (await db.QueryFirstOrDefaultAsync<int>(q.Existe + alcance, args) > 0)
            return false;
        string sql = x.Id > 0
            ? q.Update + (tipo == "grupos-diagnosticos" ? " AND idEmpresa = @Empresa" :
                " AND (idEmpresa = @Empresa OR (idEmpresa IS NULL AND @Plataforma = 1 AND @Empresa = @Historica))")
            : q.Insert;
        var guardado = await db.ExecuteAsync(sql, args) > 0;
        if (guardado) await db.RegistrarBitacoraAsync($"Catálogo {tipo}: {x.Descripcion}", idUsuario);
        return guardado;
    }

    public async Task<bool> CambiarVisibilidadDiagnosticoAsync(int id, bool oculto)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1 || id <= 0) return false;
        var empresa = await db.ExecuteScalarAsync<int?>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = session.IdUser });
        if (!empresa.HasValue) return false;
        var cambiado = await db.ExecuteAsync("""
            MERGE dbo.vt_cie10_empresa WITH (HOLDLOCK) AS destino
            USING (SELECT cie_codigo FROM dbo.vt_cie10 WHERE cie_codigo = @Id
                AND (idEmpresa IS NULL OR idEmpresa = @Empresa)) AS origen
            ON destino.idEmpresa = @Empresa AND destino.cie_codigo = origen.cie_codigo
            WHEN MATCHED THEN UPDATE SET oculto = @Oculto
            WHEN NOT MATCHED THEN INSERT (idEmpresa, cie_codigo, oculto) VALUES (@Empresa, @Id, @Oculto);
            """, new { Empresa = empresa, Id = id, Oculto = oculto }) > 0;
        if (cambiado)
            await db.RegistrarBitacoraAsync(oculto ? $"Diagnóstico ocultado: {id}" : $"Diagnóstico restaurado: {id}", session.IdUser);
        return cambiado;
    }

    private static bool EsCatalogoDiagnostico(string tipo) => tipo is "diagnosticos" or "grupos-diagnosticos";

    private static (string Tabla, string Referencia, string? Grupo, string? IdGrupo) TablasCatalogoOperativo(string tipo) =>
        tipo switch
        {
            "diagnosticos" => ("vt_cie10", "c", "vt_grupos_diagnosticos", "vt_grupodiag"),
            "grupos-diagnosticos" => ("vt_grupos_diagnosticos", "vt_grupos_diagnosticos", null, null),
            "laboratorio" => ("vt_pruebas_laboratorio", "p", "vt_grupos_laboratorio", "grupo_id"),
            "grupos-laboratorio" => ("vt_grupos_laboratorio", "vt_grupos_laboratorio", null, null),
            _ => throw new ArgumentException("Catálogo no soportado.", nameof(tipo))
        };
    private const string ColumnasBitacora = """
        v.vit_id Id, v.vit_idFechaMod Fecha, ISNULL(v.vit_idUser, 0) IdUsuario,
        RTRIM(ISNULL(u.user_nombre, '')) Usuario, RTRIM(ISNULL(v.vit_detalle, '')) Detalle,
        RTRIM(ISNULL(v.ip, '')) Ip, RTRIM(ISNULL(v.hostname, '')) Equipo
        """;

    private const string FiltroBitacora = """
        FROM dbo.vt_vitacora v
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero = v.vit_idUser
        WHERE v.vit_idFechaMod >= @Desde
          AND v.vit_idFechaMod < DATEADD(day, 1, @Hasta)
          AND (@Filtro = '' OR v.vit_detalle LIKE '%' + @Filtro + '%' OR u.user_nombre LIKE '%' + @Filtro + '%')
          AND
        """ + " " + AlcanceEmpresaClinica.EmpresaBitacoraAdministrador;

    public async Task<List<BitacoraDto>> ObtenerBitacoraAsync(DateTime desde, DateTime hasta, string filtro)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1)
            return [];

        return (await db.QueryAsync<BitacoraDto>($"""
            SELECT TOP (500) {ColumnasBitacora}
            {FiltroBitacora}
            ORDER BY v.vit_idFechaMod DESC, v.vit_id DESC;
            """, new { Desde = desde.Date, Hasta = hasta.Date, Filtro = filtro ?? string.Empty, UsuarioEmpresa = session.IdUser })).ToList();
    }

    private const string ConsultaActividadBitacora = """
        FROM dbo.vt_vitacora v
        LEFT JOIN dbo.vt_usuarios u ON u.user_numero = v.vit_idUser
        LEFT JOIN dbo.vt_localidades sede ON sede.loc_id = v.idLocalidad AND sede.idEmpresa = v.idEmpresa
        CROSS APPLY (VALUES (LTRIM(ISNULL(v.vit_detalle, '')) COLLATE Latin1_General_CI_AI)) detalle(Texto)
        CROSS APPLY (VALUES (CASE
            WHEN detalle.Texto LIKE 'Ingresa al Sistema:%' THEN 1
            WHEN detalle.Texto LIKE 'Crea%' OR detalle.Texto LIKE 'Nuev%'
              OR detalle.Texto LIKE 'Registra%' OR detalle.Texto LIKE '% agregado %' THEN 2
            WHEN detalle.Texto LIKE 'Actualiza%' OR detalle.Texto LIKE 'Modifica%'
              OR detalle.Texto LIKE 'Cambio %' OR detalle.Texto LIKE '% actualizad%' THEN 3
            WHEN detalle.Texto LIKE 'Elimin%' OR detalle.Texto LIKE 'Depuraci_n segura%' THEN 4
            WHEN detalle.Texto LIKE 'Acceso denegado%' OR detalle.Texto LIKE 'Acceso rechazado%'
              OR detalle.Texto LIKE 'Inicio de sesi_n bloqueado%' THEN 5
            ELSE 0
        END)) actividad(Accion)
        WHERE v.vit_idFechaMod >= @Desde
          AND v.vit_idFechaMod < DATEADD(day, 1, @Hasta)
          AND (@Filtro = '' OR CHARINDEX(@Filtro, detalle.Texto) > 0 OR CHARINDEX(@Filtro, u.user_nombre) > 0)
          AND (@IdLocalidad = 0 OR sede.loc_id = @IdLocalidad)
          AND (@Accion IS NULL OR actividad.Accion = @Accion)
          AND
        """ + " " + AlcanceEmpresaClinica.EmpresaBitacoraAdministrador;

    private const string SeleccionarActividadBitacora = "SELECT " + ColumnasBitacora +
        ", RTRIM(ISNULL(sede.loc_descripcion, '')) Sucursal, actividad.Accion " + ConsultaActividadBitacora;

    private object ParametrosActividadBitacora(FiltrosBitacora filtros) => new
    {
        Desde = filtros.Desde.Date, Hasta = filtros.Hasta.Date, Filtro = filtros.Texto.Trim(),
        filtros.IdLocalidad, Accion = (int?)filtros.Accion, UsuarioEmpresa = session.IdUser
    };

    private static string OrdenarActividadBitacora(FiltrosBitacora filtros)
    {
        string columna = filtros.Orden switch
        {
            ColumnaBitacora.Usuario => "u.user_nombre",
            ColumnaBitacora.Sucursal => "sede.loc_descripcion",
            ColumnaBitacora.Actividad => "actividad.Accion",
            _ => "v.vit_idFechaMod"
        };
        string direccion = filtros.Descendente ? "DESC" : "ASC";
        return $"ORDER BY {columna} {direccion}, v.vit_id DESC";
    }

    public async Task<(List<BitacoraDto> Items, ResumenBitacora Resumen, int Pagina)> ObtenerBitacoraPaginadaAsync(
        FiltrosBitacora filtros, int pagina, int tamanoPagina)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1)
            return ([], new(0, 0, 0), 1);

        var args = new DynamicParameters(ParametrosActividadBitacora(filtros));
        var resumen = (await db.QueryFirstOrDefaultAsync<(int Total, int IniciosSesion, int UsuariosActivos)>($"""
            SELECT COUNT(*) AS Total, COUNT(CASE WHEN actividad.Accion = 1 THEN 1 END) AS IniciosSesion,
                   COUNT(DISTINCT CASE WHEN v.vit_idUser > 0 THEN v.vit_idUser END) AS UsuariosActivos
            {ConsultaActividadBitacora};
            """, args));

        tamanoPagina = Math.Clamp(tamanoPagina, 10, 200);
        pagina = Math.Clamp(pagina, 1, Math.Max(1, (int)Math.Ceiling(resumen.Total / (double)tamanoPagina)));
        args.Add("Offset", (long)(pagina - 1) * tamanoPagina);
        args.Add("Tamano", tamanoPagina);
        var items = (await db.QueryAsync<BitacoraDto>($"""
            {SeleccionarActividadBitacora}
            {OrdenarActividadBitacora(filtros)}
            OFFSET @Offset ROWS FETCH NEXT @Tamano ROWS ONLY;
            """, args)).ToList();

        return (items, new(resumen.Total, resumen.IniciosSesion, resumen.UsuariosActivos), pagina);
    }

    public async Task<List<BitacoraDto>> ObtenerBitacoraParaExportarAsync(FiltrosBitacora filtros)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1)
            return [];

        return (await db.QueryAsync<BitacoraDto>($"""
            {SeleccionarActividadBitacora}
            {OrdenarActividadBitacora(filtros)};
            """, ParametrosActividadBitacora(filtros))).ToList();
    }

    private const string SqlOrdenesProtegidasBitacora = """
        DECLARE @OrdenesProtegidas TABLE (IdOrden INT PRIMARY KEY);
        INSERT INTO @OrdenesProtegidas (IdOrden)
        SELECT DISTINCT o.ordenAten_id
        FROM vt_ordenAtencion o WITH (NOLOCK)
        WHERE (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E') AND o.ordenAten_fecha >= DATEADD(day, -30, @Hoy))
           OR (o.ordenAten_estado = 'T' AND (
                o.ordenAten_fecha >= DATEADD(day, -2, @Hoy)
                OR o.ordenAten_fechaProcesado >= DATEADD(day, -2, @Hoy)
           ));
        """;

    private const string CondicionProtegidaBitacora = """
        (
            v.vit_detalle LIKE '%Orden #%'
            AND EXISTS (
                SELECT 1
                FROM @OrdenesProtegidas p
                WHERE v.vit_detalle = CONCAT('Recepción confirmada Orden #', p.IdOrden)
                   OR v.vit_detalle = CONCAT('Inicio de triaje Orden #', p.IdOrden)
                   OR v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', p.IdOrden)
                   OR v.vit_detalle = CONCAT('Inicio de consulta Orden #', p.IdOrden)
                   OR v.vit_detalle = CONCAT('Asignación de orden #', p.IdOrden)
                   OR v.vit_detalle LIKE CONCAT('Prioridad inicial Orden #', p.IdOrden, ' %')
                   OR v.vit_detalle LIKE CONCAT('Ficha Médica SOAP guardada Orden #', p.IdOrden, ' %')
                   OR v.vit_detalle LIKE CONCAT('Tiempo en espera Orden #', p.IdOrden, ':%')
                   OR v.vit_detalle LIKE CONCAT('Cambio de médico/especialidad en orden #', p.IdOrden, ':%')
            )
        )
        """;

    private sealed class PreviewDepuracionRow
    {
        public int Eliminables { get; set; }
        public int Protegidos { get; set; }
    }

    public async Task<(int Eliminables, int Protegidos)> PrevisualizarDepuracionBitacoraAsync(DateTime fechaCorte)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1)
            return (0, 0);

        var hoy = DateTime.Today;
        var corteSeguro = fechaCorte.Date > hoy ? hoy : fechaCorte.Date;

        var sql = $@"
            {SqlOrdenesProtegidasBitacora}
            ;WITH Evaluado AS (
                SELECT
                    v.vit_idFechaMod,
                    CASE
                        WHEN v.vit_idFechaMod < @Corte AND {CondicionProtegidaBitacora} THEN 1
                        ELSE 0
                    END AS EsProtegidoOrden
                FROM dbo.vt_vitacora v
                WHERE {AlcanceEmpresaClinica.EmpresaBitacoraAdministrador}
            )
            SELECT
                ISNULL(SUM(CASE WHEN vit_idFechaMod < @Corte AND EsProtegidoOrden = 0 THEN 1 ELSE 0 END), 0) AS Eliminables,
                ISNULL(SUM(CASE WHEN vit_idFechaMod >= @Corte OR EsProtegidoOrden = 1 THEN 1 ELSE 0 END), 0) AS Protegidos
            FROM Evaluado;";

        var res = await db.QueryFirstOrDefaultAsync<PreviewDepuracionRow>(sql, new { Hoy = hoy, Corte = corteSeguro, UsuarioEmpresa = session.IdUser });
        return (res?.Eliminables ?? 0, res?.Protegidos ?? 0);
    }

    public async Task<int> DepurarBitacoraAsync(DateTime fechaCorte, string etiquetaPeriodo, int idUsuario)
    {
        if (!session.IsAuthenticated || session.TipoUser != 1 || idUsuario != session.IdUser)
            throw new UnauthorizedAccessException("Solo el administrador puede depurar la bitácora.");

        var hoy = DateTime.Today;
        var corteSeguro = fechaCorte.Date > hoy ? hoy : fechaCorte.Date;

        var sqlLote = $@"
            SET NOCOUNT ON;
            {SqlOrdenesProtegidasBitacora}
            DELETE TOP (5000) v
            FROM dbo.vt_vitacora v
            WHERE v.vit_idFechaMod < @Corte
              AND {AlcanceEmpresaClinica.EmpresaBitacoraAdministrador}
              AND NOT {CondicionProtegidaBitacora};
            SELECT @@ROWCOUNT;";

        int totalEliminados = 0;
        for (int iter = 0; iter < 200; iter++)
        {
            int eliminados = await db.ExecuteScalarAsync<int>(sqlLote, new { Hoy = hoy, Corte = corteSeguro, UsuarioEmpresa = idUsuario });
            if (eliminados <= 0) break;
            totalEliminados += eliminados;
            if (eliminados < 5000) break;
        }

        if (totalEliminados > 0)
        {
            await db.RegistrarBitacoraAsync(
                $"Depuración segura de bitácora ({etiquetaPeriodo}): {totalEliminados:N0} registro(s) eliminado(s) anteriores al {corteSeguro:dd/MM/yyyy}",
                idUsuario);
        }

        return totalEliminados;
    }
}
