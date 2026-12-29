using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IQuirofanoService
{
    // 1. Pre-Anestesia (qvt_preanestesia + qvt_productosUtilizados)
    Task<PreAnestesiaDto> ObtenerPreAnestesiaAsync(int idOrden, int nhcl, int idCirugia = 0);
    Task<bool> GuardarPreAnestesiaAsync(PreAnestesiaDto dto, int idUsuario, string nombreUsuario);
    Task<List<ProductoQuirofanoDto>> ObtenerProductosQuirofanoAsync(int idOrden, string modulo);
    Task<bool> AgregarProductoQuirofanoAsync(ProductoQuirofanoDto prod, int idUsuario, int idLocalidad, string origReserva = "QUI");
    Task<bool> RegistrarConsumoSinInventarioAsync(ProductoQuirofanoDto prod, int idUsuario, int idLocalidad);
    Task<bool> EliminarProductoQuirofanoAsync(int idProducto, string codigoProd, int idOrden, string origReserva = "QUI");
    Task<(bool Ok, string Mensaje, decimal LibreDisponible)> SincronizarReservaConsumoQuirofanoAsync(
        int idOrden, int nhcl, string claveReserva, int codigoProducto, string codigoPrincipal,
        string nombreProducto, string unidad, string bodega, decimal precioUnitario, decimal cantidad,
        int idUsuario, int idLocalidad, string funcionario);
    Task<int> LiberarTodasReservasQuirofanoOrdenAsync(int idOrden);

    // 2. Hoja de Anestesia Intraoperatoria (qvt_RegistroAnestesia + 10 tablas vinculadas)
    Task<HojaAnestesiaCompletaDto> ObtenerHojaAnestesiaAsync(int idOrden, int nhcl, int numFormulario = 1, int idCirugia = 0);
    Task<bool> GuardarHojaAnestesiaAsync(HojaAnestesiaCompletaDto dto, int idUsuario, string nombreUsuario);

    // 3. Protocolo Quirúrgico, Equipo y Chequeo de Cirugía (qvt_Protocolo + qvt_ingresocirugia + qvt_team)
    Task<ProtocoloQuirurgicoCompletoDto> ObtenerProtocoloQuirurgicoAsync(int idOrden, int nhcl, int idCirugia = 0);
    Task<(bool Ok, string? Mensaje)> GuardarProtocoloQuirurgicoAsync(ProtocoloQuirurgicoCompletoDto dto, int idUsuario, string nombreUsuario);
    Task<bool> AgregarMiembroEquipoAsync(MiembroEquipoQuirurgicoDto miembro);
    Task<bool> EliminarMiembroEquipoAsync(int sec);

    // 3.1 Recepcion y checklist preoperatorio (qvt_checkpreoperatorio + vt_antecedentes)
    Task<ChecklistPreoperatorioDto> ObtenerChecklistPreoperatorioAsync(int idOrden, int nhcl);
    Task<(bool Ok, string? Mensaje)> GuardarChecklistPreoperatorioAsync(
        ChecklistPreoperatorioDto dto, int idUsuario, int idCliente);

    // 4. Sala de Recuperación y Post-Operatorio (qvt_recuperacion + qvt_post_operatorio + qvt_ingliqadm + qvt_observaciones_recuperacion)
    // 5. Pausa de Seguridad / Lista de Chequeo Quirúrgico OMS (vt_ControlIngreso + qvt_verificacion)
    Task<PausaSeguridadDto> ObtenerPausaSeguridadAsync(int idOrden, int nhcl, int idCirugia = 0);
    Task<(bool Ok, string? Mensaje)> GuardarPausaSeguridadAsync(PausaSeguridadDto dto, int idUsuario, int idLocalidad);

    // 6. Hoja de Monitorización de Operación Unificada (Modelo AVA - qvt_monitorizacion_anestesia)
    Task<MonitorizacionAnestesiaDto> ObtenerMonitorizacionAnestesiaAsync(int idOrden, int nhcl, int idCirugia = 0);
    Task<(bool Ok, string? Mensaje)> GuardarMonitorizacionAnestesiaAsync(MonitorizacionAnestesiaDto dto, int idUsuario, int idLocalidad);
    Task<List<ProductoAnestesiaInhalatoriaDto>> ObtenerProductosAnestesiaInhalatoriaAsync();

    // 7. Resumen de cirugías programadas vinculadas a una orden/paciente (soporte multi-cirugía por orden)
    Task<List<CirugiaOperacionResumenDto>> ObtenerResumenCirugiasOrdenAsync(int idOrden, int nhcl);
    Task<bool> ActualizarProcedimientoCirugiaAsync(int idOrden, int idCirugia, int? idProcedimiento, string nuevoProcedimiento, int idUsuario);

    Task<List<RecuperacionSignoVitalDto>> ObtenerSignosRecuperacionAsync(int idOrden);
    Task<bool> GuardarSignoRecuperacionAsync(RecuperacionSignoVitalDto signo, int idLocalidad);
    Task<bool> EliminarSignoRecuperacionAsync(int id);
    Task<PostOperatorioChecklistDto> ObtenerPostOperatorioChecklistAsync(int idOrden, int nhcl, int idCirugia = 0);
    Task<bool> GuardarPostOperatorioChecklistAsync(PostOperatorioChecklistDto dto, int idUsuario, int idLocalidad);
    Task<List<LiquidoRecuperacionDto>> ObtenerLiquidosRecuperacionAsync(int idOrden, string tipo);
    Task<bool> AgregarLiquidoRecuperacionAsync(LiquidoRecuperacionDto dto, int idUsuario, int idLocalidad);
    Task<bool> EliminarLiquidoRecuperacionAsync(int id, string codigoProd, int idOrden, int nhcl);
    Task<List<ObservacionRecuperacionDto>> ObtenerObservacionesRecuperacionAsync(int idOrden);
    Task<bool> AgregarObservacionRecuperacionAsync(int idOrden, int nhcl, string observacion, int idUsuario, int idLocalidad);
    Task<bool> EliminarObservacionRecuperacionAsync(int id);
    Task<(DateTime? Inicio, DateTime? Fin, string Etapa)> ObtenerEstadoRecuperacionAsync(int idOrden);
    Task<(bool Exito, string Mensaje)> IniciarRecuperacionAsync(int idOrden, int idUsuario = 0);
    Task<(bool Exito, string Mensaje)> FinalizarRecuperacionAsync(int idOrden, string destino = "Hospitalizacion", int idUsuario = 0);
    Task RegistrarInicioCirugiaTrazabilidadAsync(int idOrden, int idCirugia, int idUsuario);
    Task RegistrarFinCirugiaTrazabilidadAsync(int idOrden, int idCirugia, int idUsuario);
}

public class QuirofanoService : IQuirofanoService
{
    private readonly ISqlDataService _db;
    private readonly IInventarioService _inventarioService;
    private readonly IFarmaciaService? _farmaciaService;
    private readonly NotificacionClinicaHub? _notificacionHub;
    private readonly ILogger<QuirofanoService> _logger;

    private readonly SessionStateService _session;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _columnasCirugiaVerificadas = new(StringComparer.OrdinalIgnoreCase);
    private static volatile bool _schemaQuirofanoVerificado;
    private static readonly SemaphoreSlim _schemaQuirofanoLock = new(1, 1);
    private static volatile bool _tablaMonitorizacionVerificada;
    private static readonly SemaphoreSlim _tablaMonitorizacionLock = new(1, 1);

    public QuirofanoService(
        ISqlDataService db,
        IInventarioService inventarioService,
        ILogger<QuirofanoService> logger,
        SessionStateService session,
        IFarmaciaService? farmaciaService = null,
        NotificacionClinicaHub? notificacionHub = null)
    {
        _session = session;
        _db = db;
        _inventarioService = inventarioService;
        _farmaciaService = farmaciaService;
        _notificacionHub = notificacionHub;
        _logger = logger;
    }

    private async Task AsegurarColumnaCirugiaAsync(string tabla)
    {
        if (_columnasCirugiaVerificadas.ContainsKey(tabla)) return;
        var ddl = $@"
            IF OBJECT_ID('dbo.{tabla}', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.{tabla}', 'id_cirugia') IS NULL
                ALTER TABLE dbo.{tabla} ADD id_cirugia INT NOT NULL CONSTRAINT DF_{tabla}_id_cirugia DEFAULT (0);";
        await _db.ExecuteAsync(ddl);
        _columnasCirugiaVerificadas.TryAdd(tabla, true);
    }

    private async Task EnsureQuirofanoSchemaAsync()
    {
        if (_schemaQuirofanoVerificado) return;
        await _schemaQuirofanoLock.WaitAsync();
        try
        {
            if (_schemaQuirofanoVerificado) return;
            await _db.ExecuteAsync(@"
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'codanestesiologo') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD codanestesiologo INT NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'nomanestesiologo') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD nomanestesiologo NVARCHAR(150) NULL;
                IF COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NULL
                    ALTER TABLE dbo.qvt_calendario_cirugias ADD id_orden INT NULL;");

            await AsegurarTablaMonitorizacionAnestesiaAsync();
            await AsegurarColumnaCirugiaAsync("qvt_verificacion");
            await AsegurarColumnaCirugiaAsync("qvt_Protocolo");
            await AsegurarColumnaCirugiaAsync("qvt_preanestesia");
            await AsegurarColumnaCirugiaAsync("qvt_RegistroAnestesia");
            await AsegurarColumnaCirugiaAsync("qvt_post_operatorio");
            _schemaQuirofanoVerificado = true;
        }
        finally
        {
            _schemaQuirofanoLock.Release();
        }
    }

    public async Task<List<CirugiaOperacionResumenDto>> ObtenerResumenCirugiasOrdenAsync(int idOrden, int nhcl)
    {
        var lista = new List<CirugiaOperacionResumenDto>();
        if ((idOrden <= 0 && nhcl <= 0) || !_session.IsAuthenticated) return lista;
        if (idOrden > 0)
            await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        else if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl))
            throw new UnauthorizedAccessException("Paciente fuera de la empresa autorizada.");
        try
        {
            var tieneTabla = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL THEN 1 ELSE 0 END");
            if (tieneTabla == 0) return lista;

            await EnsureQuirofanoSchemaAsync();

            var tieneSalas = await _db.ExecuteScalarAsync<int>(
                "SELECT CASE WHEN OBJECT_ID('dbo.qvt_salas_quirofano', 'U') IS NOT NULL AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_sala') IS NOT NULL THEN 1 ELSE 0 END");

            var colsSala = tieneSalas == 1
                ? @"c.id_sala AS IdSala,
                    CASE WHEN sq.id IS NOT NULL
                         THEN RTRIM(ISNULL(sq.codigo, '')) + CASE WHEN NULLIF(RTRIM(ISNULL(vp.piso_nombre, '')), '') IS NOT NULL THEN ' (' + RTRIM(vp.piso_nombre) + ')' ELSE '' END
                         ELSE '' END AS SalaNombre,"
                : "CAST(NULL AS INT) AS IdSala, CAST('' AS NVARCHAR(150)) AS SalaNombre,";

            var joinSala = tieneSalas == 1
                ? @"LEFT JOIN dbo.qvt_salas_quirofano sq ON sq.id = c.id_sala
                    LEFT JOIN dbo.vt_pisos vp ON vp.piso_id = sq.id_piso"
                : string.Empty;

            var sql = $@"
                SELECT
                    c.sec AS IdCirugia,
                    c.id_orden AS IdOrden,
                    c.nhcl AS Nhcl,
                    RTRIM(ISNULL(c.nomprocedimiento, '')) AS Procedimiento,
                    c.fechacirugia AS Fecha,
                    RTRIM(ISNULL(c.horainicio, '')) AS HoraInicio,
                    RTRIM(ISNULL(c.horafinalizacion, '')) AS HoraFin,
                    RTRIM(ISNULL(c.nommedico, '')) AS Medico,
                    RTRIM(ISNULL(c.nomanestesiologo, '')) AS Anestesiologo,
                    {colsSala}
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_monitorizacion_anestesia m WHERE m.id_orden = @IdOrden AND ISNULL(m.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TieneMonAnestesia,
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_verificacion v WHERE v.fichamedr = @IdOrden AND ISNULL(v.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TienePausa,
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_Protocolo p WHERE p.idOrden = @IdOrden AND ISNULL(p.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TieneProtocolo,
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_preanestesia pr WHERE pr.orden = @IdOrden AND ISNULL(pr.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TienePreAnestesia,
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_RegistroAnestesia a WHERE a.idOrden = @IdOrden AND ISNULL(a.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TieneAnestesia,
                    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.qvt_post_operatorio po WHERE po.idOrden = @IdOrden AND ISNULL(po.id_cirugia, 0) = c.sec) THEN 1 ELSE 0 END AS BIT) AS TieneRecuperacion
                FROM dbo.qvt_calendario_cirugias c
                {joinSala}
                WHERE ISNULL(c.estado, 'A') = 'A'
                  AND (
                      (@IdOrden > 0 AND c.id_orden = @IdOrden)
                      OR (c.nhcl = @Nhcl AND (c.id_orden IS NULL OR c.id_orden = 0 OR @IdOrden = 0))
                  )
                ORDER BY c.fechacirugia ASC, c.horainicio ASC, c.sec ASC";

            lista = (await _db.QueryAsync<CirugiaOperacionResumenDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al obtener resumen de cirugías para Orden {IdOrden}", idOrden);
        }
        return lista;
    }

    public async Task<bool> ActualizarProcedimientoCirugiaAsync(
        int idOrden, int idCirugia, int? idProcedimiento, string nuevoProcedimiento, int idUsuario)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var proc = (nuevoProcedimiento ?? string.Empty).Trim();
        if (idCirugia <= 0 || string.IsNullOrWhiteSpace(proc)) return false;

        try
        {
            var sqlCal = idProcedimiento is > 0
                ? "UPDATE dbo.qvt_calendario_cirugias SET nomprocedimiento = @Proc, codprocedimiento = @IdProc WHERE sec = @IdCirugia"
                : "UPDATE dbo.qvt_calendario_cirugias SET nomprocedimiento = @Proc WHERE sec = @IdCirugia";

            await _db.ExecuteAsync(sqlCal, new
            {
                Proc = Truncate(proc, 250),
                IdProc = idProcedimiento ?? 0,
                IdCirugia = idCirugia
            });

            if (idOrden > 0)
            {
                await AsegurarColumnaCirugiaAsync("qvt_Protocolo");
                await _db.ExecuteAsync(
                    "UPDATE dbo.qvt_Protocolo SET principal = @Proc WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia",
                    new { Proc = Truncate(proc, 250), IdOrden = idOrden, IdCirugia = idCirugia });

                await AsegurarTablaMonitorizacionAnestesiaAsync();
                var row = await _db.QueryFirstOrDefaultAsync<(int Id, string DatosJson)?>(
                    "SELECT TOP 1 id, datos_json FROM dbo.qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia",
                    new { IdOrden = idOrden, IdCirugia = idCirugia });
                if (row.HasValue && !string.IsNullOrWhiteSpace(row.Value.DatosJson))
                {
                    var loaded = System.Text.Json.JsonSerializer.Deserialize<MonitorizacionAnestesiaDto>(row.Value.DatosJson);
                    if (loaded != null)
                    {
                        loaded.Procedimiento = proc;
                        var jsonActualizado = System.Text.Json.JsonSerializer.Serialize(loaded);
                        await _db.ExecuteAsync(
                            "UPDATE dbo.qvt_monitorizacion_anestesia SET procedimiento = @Proc, datos_json = @Json, fecha_actualizacion = GETDATE() WHERE id = @Id",
                            new { Proc = Truncate(proc, 300), Json = jsonActualizado, Id = row.Value.Id });
                    }
                }
            }

            try
            {
                await _db.RegistrarBitacoraAsync($"Procedimiento de cirugía #{idCirugia} actualizado a '{Truncate(proc, 120)}'", idUsuario);
            }
            catch { }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al actualizar procedimiento de cirugía {IdCirugia}", idCirugia);
            return false;
        }
    }

    // ========================================================================
    // 1. EVALUACIÓN PRE-ANESTÉSICA (Reemplaza vt_PreAnestesia.aspx.vb)
    // ========================================================================
    public async Task<PreAnestesiaDto> ObtenerPreAnestesiaAsync(int idOrden, int nhcl, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await AsegurarColumnaCirugiaAsync("qvt_preanestesia");
        const string sql = @"
            SELECT TOP 1
                idPreAnestesico AS IdPreAnestesico,
                ISNULL(orden, @IdOrden) AS Orden,
                ISNULL(id_cirugia, @IdCirugia) AS IdCirugia,
                ISNULL(nhcl, @Nhcl) AS Nhcl,
                ISNULL(iduser, 0) AS IdUser,
                ISNULL(fechaingreso, GETDATE()) AS FechaIngreso,
                ISNULL(riesgo, 1) AS Riesgo,
                ISNULL(Ebueno, 0) AS Ebueno,
                ISNULL(Edeprimido, 0) AS Edeprimido,
                ISNULL(Einsuficiente, 0) AS Einsuficiente,
                ISNULL(InformacionEspecial, '') AS InformacionEspecial,
                ISNULL(GrupoSanguineo, '') AS GrupoSanguineo,
                ISNULL(uroanalisis, '') AS Uroanalisis,
                ISNULL(hematologico, '') AS Hematologico,
                ISNULL(quimicasanguinea, '') AS QuimicaSanguinea,
                ISNULL(sistemarespiratorio, '') AS SistemaRespiratorio,
                ISNULL(sistemacirculatorio, '') AS SistemaCirculatorio,
                ISNULL(sistemanervioso, '') AS SistemaNervioso,
                ISNULL(sistemasotros, '') AS SistemasOtros,
                ISNULL(anestesiasanteriores, '') AS AnestesiasAnteriores,
                ISNULL(terapiaanterior, '') AS TerapiaAnterior,
                ultimaingestion AS UltimaIngestion,
                horadolor AS HoraDolor,
                ISNULL(rcabeza, 0) AS Rcabeza,
                ISNULL(rsentidos, 0) AS Rsentidos,
                ISNULL(rendoscopias, 0) AS Rendoscopias,
                ISNULL(rintradural, 0) AS Rintradural,
                ISNULL(rextradural, 0) AS Rextradural,
                ISNULL(rcuello, 0) AS Rcuello,
                ISNULL(rextratoraxica, 0) AS Rextratoraxica,
                ISNULL(rintratoraxica, 0) AS Rintratoraxica,
                ISNULL(rabdomen, 0) AS Rabdomen,
                ISNULL(rextremidades, 0) AS Rextremidades,
                ISNULL(robstetricas, 0) AS Robstetricas,
                ISNULL(rperiniales, 0) AS Rperiniales,
                ISNULL(firma, '') AS Firma
            FROM qvt_preanestesia
            WHERE orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia
            ORDER BY idPreAnestesico DESC";

        try
        {
            var dto = await _db.QueryFirstOrDefaultAsync<PreAnestesiaDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia });
            return dto ?? new PreAnestesiaDto { Orden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia };
        }
        catch
        {
            return new PreAnestesiaDto { Orden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia };
        }
    }

    public async Task<bool> GuardarPreAnestesiaAsync(PreAnestesiaDto dto, int idUsuario, string nombreUsuario)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.Orden, dto.Nhcl);
        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_preanestesia");
            dto.IdUser = idUsuario;
            if (string.IsNullOrWhiteSpace(dto.Firma))
                dto.Firma = nombreUsuario;

            var existeId = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 idPreAnestesico FROM qvt_preanestesia WHERE orden = @Orden AND ISNULL(id_cirugia, 0) = @IdCirugia",
                new { dto.Orden, dto.IdCirugia });

            if (existeId.HasValue && existeId.Value > 0)
            {
                const string sqlUpdate = @"
                    UPDATE qvt_preanestesia SET
                        riesgo = @Riesgo, Ebueno = @Ebueno, Edeprimido = @Edeprimido, Einsuficiente = @Einsuficiente,
                        InformacionEspecial = @InformacionEspecial, GrupoSanguineo = @GrupoSanguineo,
                        uroanalisis = @Uroanalisis, hematologico = @Hematologico, quimicasanguinea = @QuimicaSanguinea,
                        sistemarespiratorio = @SistemaRespiratorio, sistemacirculatorio = @SistemaCirculatorio,
                        sistemanervioso = @SistemaNervioso, sistemasotros = @SistemasOtros,
                        anestesiasanteriores = @AnestesiasAnteriores, terapiaanterior = @TerapiaAnterior,
                        ultimaingestion = @UltimaIngestion, horadolor = @HoraDolor,
                        rcabeza = @Rcabeza, rsentidos = @Rsentidos, rendoscopias = @Rendoscopias,
                        rintradural = @Rintradural, rextradural = @Rextradural, rcuello = @Rcuello,
                        rextratoraxica = @Rextratoraxica, rintratoraxica = @Rintratoraxica, rabdomen = @Rabdomen,
                        rextremidades = @Rextremidades, robstetricas = @Robstetricas, rperiniales = @Rperiniales,
                        firma = @Firma, iduser = @IdUser, id_cirugia = @IdCirugia
                    WHERE idPreAnestesico = @IdPreAnestesico";

                dto.IdPreAnestesico = existeId.Value;
                await _db.ExecuteAsync(sqlUpdate, dto);
            }
            else
            {
                const string sqlInsert = @"
                    INSERT INTO qvt_preanestesia (
                        orden, id_cirugia, nhcl, iduser, fechaingreso, riesgo, Ebueno, Edeprimido, Einsuficiente,
                        InformacionEspecial, GrupoSanguineo, uroanalisis, hematologico, quimicasanguinea,
                        sistemarespiratorio, sistemacirculatorio, sistemanervioso, sistemasotros,
                        anestesiasanteriores, terapiaanterior, ultimaingestion, horadolor,
                        rcabeza, rsentidos, rendoscopias, rintradural, rextradural, rcuello,
                        rextratoraxica, rintratoraxica, rabdomen, rextremidades, robstetricas, rperiniales, firma
                    ) VALUES (
                        @Orden, @IdCirugia, @Nhcl, @IdUser, GETDATE(), @Riesgo, @Ebueno, @Edeprimido, @Einsuficiente,
                        @InformacionEspecial, @GrupoSanguineo, @Uroanalisis, @Hematologico, @QuimicaSanguinea,
                        @SistemaRespiratorio, @SistemaCirculatorio, @SistemaNervioso, @SistemasOtros,
                        @AnestesiasAnteriores, @TerapiaAnterior, @UltimaIngestion, @HoraDolor,
                        @Rcabeza, @Rsentidos, @Rendoscopias, @Rintradural, @Rextradural, @Rcuello,
                        @Rextratoraxica, @Rintratoraxica, @Rabdomen, @Rextremidades, @Robstetricas, @Rperiniales, @Firma
                    )";
                await _db.ExecuteAsync(sqlInsert, dto);
            }

            await _db.RegistrarBitacoraAsync(
                $"Pre-Anestesia guardada Orden {dto.Orden} (ASA {dto.Riesgo})",
                idUsuario);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Pre-Anestesia Orden {Orden}", dto.Orden);
            return false;
        }
    }

    public async Task<List<ProductoQuirofanoDto>> ObtenerProductosQuirofanoAsync(int idOrden, string modulo)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                id AS Id,
                ISNULL(ordenId, 0) AS OrdenId,
                ISNULL(nhcl, 0) AS Nhcl,
                ISNULL(hora, '') AS Hora,
                ISNULL(fecha, GETDATE()) AS Fecha,
                CONVERT(VARCHAR(50), ISNULL(codigoprod, '')) AS CodigoProd,
                ISNULL(proddescripcion, '') AS ProdDescripcion,
                ISNULL(precioprod, 0) AS PrecioProd,
                ISNULL(stockprod, 0) AS StockProd,
                ISNULL(indicacionesprod, '') AS IndicacionesProd,
                CAST(ISNULL(cantprod, 1) AS DECIMAL(18,2)) AS CantProd,
                ISNULL(via, '') AS Via,
                ISNULL(iniciales, '') AS Iniciales,
                ISNULL(funcion, '') AS Funcion,
                ISNULL(funcionario, '') AS Funcionario,
                ISNULL(estado, 'Vigente') AS Estado,
                ISNULL(modulo, '') AS Modulo,
                'FARMA-HDEV' AS MedBodega,
                'UND' AS MedMedida
            FROM qvt_productosUtilizados
            WHERE ordenId = @IdOrden
              AND (@Modulo = '' OR modulo = @Modulo)
            ORDER BY id DESC";

        try
        {
            var lista = await _db.QueryAsync<ProductoQuirofanoDto>(sql, new { IdOrden = idOrden, Modulo = modulo });
            return lista.ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<bool> AgregarProductoQuirofanoAsync(ProductoQuirofanoDto prod, int idUsuario, int idLocalidad, string origReserva = "QUI")
    {
        if (prod.OrdenId <= 0 || prod.Nhcl <= 0 || string.IsNullOrWhiteSpace(prod.CodigoProd) || string.IsNullOrWhiteSpace(prod.ProdDescripcion))
            return false;
        if (prod.CantProd <= 0 || (prod.StockProd > 0 && prod.CantProd > prod.StockProd))
            return false;

        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, prod.OrdenId, prod.Nhcl);
        try
        {
            const string sqlInsert = @"
                INSERT INTO qvt_productosUtilizados (
                    ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod,
                    cantprod, usuario, localidad, proddescripcion, via, origen, iniciales, funcion,
                    funcionario, estado, modulo, tipo, claveConsumoFicha
                ) VALUES (
                    @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProd, @PrecioProd, @StockProd, @IndicacionesProd,
                    @CantProd, @Usuario, @Localidad, @ProdDescripcion, @Via, 'E', @Iniciales, @Funcion,
                    @Funcionario, 'Vigente', @Modulo, 'M', @ClaveConsumoFicha
                );";

            const string verificarConsumo = """
                IF @ClaveConsumoFicha IS NOT NULL
                BEGIN
                    DECLARE @ConsumoRegistrado int;
                    SELECT @ConsumoRegistrado = id FROM dbo.qvt_productosUtilizados WITH (UPDLOCK, HOLDLOCK)
                    WHERE ordenId = @OrdenId AND claveConsumoFicha = @ClaveConsumoFicha;
                    IF @ConsumoRegistrado IS NOT NULL
                    BEGIN
                        DECLARE @ConsumoValido bit = CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.qvt_productosUtilizados q
                            JOIN dbo.vt_salidaClinicaLote s ON s.Origen = 'QUI' AND s.IdRegistro = q.id
                            WHERE q.id = @ConsumoRegistrado AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
                              AND RTRIM(q.codigoprod) = @CodigoProd AND q.cantprod = @CantProd
                              AND s.Cantidad > s.Devuelto
                        ) THEN 1 ELSE 0 END;
                        IF @TransaccionClinicaPropia = 1 COMMIT TRANSACTION;
                        SELECT CASE WHEN @ConsumoValido = 1 THEN @ConsumoRegistrado ELSE -1 END;
                        RETURN;
                    END;
                END;
                """;
            int idCreado = await _db.ExecuteScalarAsync<int>(FarmaciaService.GuardarSalidaClinica(sqlInsert, "QUI", verificarConsumo), new
            {
                prod.OrdenId,
                prod.Nhcl,
                Hora = string.IsNullOrWhiteSpace(prod.Hora) ? DateTime.Now.ToString("HH:mm") : prod.Hora,
                Fecha = prod.Fecha == default ? DateTime.Today : prod.Fecha,
                CodigoProd = !string.IsNullOrWhiteSpace(prod.CodigoProd) ? prod.CodigoProd.Trim() : (prod.MedIdDinamics ?? "0"),
                prod.PrecioProd,
                prod.StockProd,
                IndicacionesProd = prod.IndicacionesProd ?? string.Empty,
                prod.CantProd,
                Usuario = idUsuario,
                Localidad = idLocalidad,
                prod.ProdDescripcion,
                Via = string.IsNullOrWhiteSpace(prod.Via) ? "IV" : prod.Via,
                Iniciales = string.IsNullOrWhiteSpace(prod.Iniciales) ? "AN" : prod.Iniciales,
                Funcion = string.IsNullOrWhiteSpace(prod.Funcion) ? "Anestesiólogo" : prod.Funcion,
                Funcionario = string.IsNullOrWhiteSpace(prod.Funcionario) ? "Anestesiólogo" : prod.Funcionario,
                prod.Modulo,
                prod.ClaveConsumoFicha
            });

            if (idCreado > 0)
            {
                _inventarioService.InvalidarCacheCatalogo();
                _notificacionHub?.NotificarCambio();
            }
            return idCreado > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al agregar producto de quirófano en Orden {OrdenId}", prod.OrdenId);
            return false;
        }
    }

    public async Task<bool> RegistrarConsumoSinInventarioAsync(ProductoQuirofanoDto prod, int idUsuario, int idLocalidad)
    {
        if (prod.OrdenId <= 0 || prod.Nhcl <= 0 || string.IsNullOrWhiteSpace(prod.ProdDescripcion) || prod.CantProd <= 0)
            return false;

        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, prod.OrdenId, prod.Nhcl);
        try
        {
            const string sql = @"
                IF @ClaveConsumoFicha IS NOT NULL AND EXISTS (
                    SELECT 1 FROM dbo.qvt_productosUtilizados
                    WHERE ordenId = @OrdenId AND claveConsumoFicha = @ClaveConsumoFicha
                )
                BEGIN
                    UPDATE dbo.qvt_productosUtilizados
                    SET codigoprod = @CodigoProd,
                        precioprod = @PrecioProd,
                        cantprod = @CantProd,
                        proddescripcion = @ProdDescripcion,
                        indicacionesprod = @IndicacionesProd,
                        via = @Via,
                        hora = @Hora,
                        estado = 'Vigente',
                        modulo = @Modulo,
                        observaciones = '[SIN_INV]'
                    WHERE ordenId = @OrdenId AND claveConsumoFicha = @ClaveConsumoFicha;
                    SELECT TOP 1 id FROM dbo.qvt_productosUtilizados
                    WHERE ordenId = @OrdenId AND claveConsumoFicha = @ClaveConsumoFicha;
                END
                ELSE
                BEGIN
                    INSERT INTO dbo.qvt_productosUtilizados (
                        ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod,
                        cantprod, usuario, localidad, proddescripcion, via, origen, iniciales, funcion,
                        funcionario, estado, modulo, tipo, claveConsumoFicha, observaciones
                    ) VALUES (
                        @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProd, @PrecioProd, 0, @IndicacionesProd,
                        @CantProd, @Usuario, @Localidad, @ProdDescripcion, @Via, 'E', @Iniciales, @Funcion,
                        @Funcionario, 'Vigente', @Modulo, 'M', @ClaveConsumoFicha, '[SIN_INV]'
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);
                END;";

            int idRegistro = await _db.ExecuteScalarAsync<int>(sql, new
            {
                prod.OrdenId,
                prod.Nhcl,
                Hora = string.IsNullOrWhiteSpace(prod.Hora) ? DateTime.Now.ToString("HH:mm") : prod.Hora,
                Fecha = prod.Fecha == default ? DateTime.Today : prod.Fecha,
                CodigoProd = !string.IsNullOrWhiteSpace(prod.CodigoProd) ? prod.CodigoProd.Trim() : (prod.MedIdDinamics ?? "0"),
                prod.PrecioProd,
                IndicacionesProd = prod.IndicacionesProd ?? string.Empty,
                prod.CantProd,
                Usuario = idUsuario > 0 ? idUsuario : _session.IdUser,
                Localidad = idLocalidad > 0 ? idLocalidad : (_session.Localidad > 0 ? _session.Localidad : 1),
                prod.ProdDescripcion,
                Via = string.IsNullOrWhiteSpace(prod.Via) ? "Oral / Uso" : prod.Via,
                Iniciales = string.IsNullOrWhiteSpace(prod.Iniciales) ? "CL" : prod.Iniciales,
                Funcion = string.IsNullOrWhiteSpace(prod.Funcion) ? "Clínica" : prod.Funcion,
                Funcionario = string.IsNullOrWhiteSpace(prod.Funcionario) ? (_session.CurrentUser?.NombreCompleto ?? "Clínica") : prod.Funcionario,
                Modulo = string.IsNullOrWhiteSpace(prod.Modulo) ? "Clinica" : prod.Modulo,
                prod.ClaveConsumoFicha
            });

            if (idRegistro > 0)
                _notificacionHub?.NotificarCambio();
            return idRegistro > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al registrar consumo sin inventario en Orden {OrdenId}", prod.OrdenId);
            return false;
        }
    }

    public async Task<bool> EliminarProductoQuirofanoAsync(int idProducto, string codigoProd, int idOrden, string origReserva = "QUI")
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        try
        {
            if (_farmaciaService is not null)
            {
                return await _farmaciaService.RevertirSalidaClinicaDirectaAsync("QUI", idProducto, idOrden, 0, _session.IdUser, "Retiro de insumo en quirófano");
            }

            return await _db.ExecuteAsync("DELETE FROM qvt_productosUtilizados WHERE id = @Id AND ordenId = @OrdenId AND ISNULL(observaciones, '') NOT LIKE '%[[]FARMACIA:ENTREGADO]%'", new { Id = idProducto, OrdenId = idOrden }) > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al eliminar producto de quirófano {Id}", idProducto);
            return false;
        }
    }

    public async Task<(bool Ok, string Mensaje, decimal LibreDisponible)> SincronizarReservaConsumoQuirofanoAsync(
        int idOrden, int nhcl, string claveReserva, int codigoProducto, string codigoPrincipal,
        string nombreProducto, string unidad, string bodega, decimal precioUnitario, decimal cantidad,
        int idUsuario, int idLocalidad, string funcionario)
    {
        if (idOrden <= 0 || string.IsNullOrWhiteSpace(claveReserva))
            return (false, "Orden o clave de reserva inválida.", 0m);
        if (!_session.IsAuthenticated)
            return (false, "Sesión no autenticada.", 0m);
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);

        var sede = idLocalidad > 0 ? idLocalidad : 1;
        var tag = $"[RES-QUI:{claveReserva.Trim()}]";
        var cantFinal = cantidad > 0 ? Math.Round(cantidad, 4) : 0m;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @EmpresaOrden INT = NULL;
            DECLARE @SucursalInventario INT = @Localidad;
            SELECT TOP 1
                @EmpresaOrden = NULLIF(ISNULL(NULLIF(o.idEmpresa, 0), l.idEmpresa), 0),
                @SucursalInventario = ISNULL(NULLIF(l.idSucursal, 0), @Localidad)
            FROM dbo.vt_ordenAtencion o
            LEFT JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
            WHERE o.ordenAten_id = @IdOrden;

            DECLARE @OldId INT = NULL;
            DECLARE @OldCodProd INT = 0;
            DECLARE @OldCant DECIMAL(18,4) = 0;
            DECLARE @OldLoc INT = @SucursalInventario;

            SELECT TOP 1
                @OldId = m.id,
                @OldCodProd = ISNULL(TRY_CAST(m.med_iddinamics AS INT), 0),
                @OldCant = CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4)),
                @OldLoc = ISNULL(NULLIF(m.localidad, 0), @SucursalInventario)
            FROM dbo.hvt_cabMonitoreoMedBC m WITH (UPDLOCK, HOLDLOCK)
            WHERE m.ordenId = @IdOrden
              AND m.modulo = 'Monitoreo'
              AND ISNULL(m.estado, 'A') = 'A'
              AND ISNULL(m.grupo, '') = 'PENDIENTE'
              AND ISNULL(m.observaciones, '') = LEFT(@Tag, 40)
            ORDER BY m.id DESC;

            IF @OldId IS NOT NULL AND @OldCant > 0 AND @OldCodProd > 0
            BEGIN
                DECLARE @OldSucursal INT = ISNULL(NULLIF((SELECT TOP 1 l2.idSucursal FROM dbo.vt_localidades l2 WHERE l2.loc_id = @OldLoc), 0), @SucursalInventario);
                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = CASE WHEN ISNULL(stock_reservado, 0) <= @OldCant THEN 0 ELSE ISNULL(stock_reservado, 0) - @OldCant END,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @OldCodProd AND id_empresa = @EmpresaOrden AND id_sucursal = @OldSucursal;

                UPDATE dbo.hvt_cabMonitoreoMedBC
                SET estado = 'I', cantprod = 0
                WHERE id = @OldId;
            END

            IF @Cantidad <= 0 OR @CodigoProducto <= 0
            BEGIN
                COMMIT TRANSACTION;
                SELECT CAST(1 AS INT) AS Estado, CAST(0 AS DECIMAL(18,4)) AS Libre;
                RETURN;
            END

            DECLARE @ExisteRow INT = NULL;
            DECLARE @StockActual DECIMAL(18,4) = 0;
            DECLARE @StockReservado DECIMAL(18,4) = 0;

            DECLARE @StockVencido DECIMAL(18,4) = 0;
            SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                @ExisteRow = 1,
                @StockActual = CAST(ISNULL(e.stock_actual, 0) AS DECIMAL(18,4)),
                @StockReservado = CAST(ISNULL(e.stock_reservado, 0) AS DECIMAL(18,4))
            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
            WHERE e.codigo_producto = @CodigoProducto AND e.id_empresa = @EmpresaOrden AND e.id_sucursal = @SucursalInventario
            ORDER BY e.stock_actual DESC;

            DECLARE @Libre DECIMAL(18,4) = CASE WHEN @StockActual - @StockReservado - @StockVencido > 0 THEN @StockActual - @StockReservado - @StockVencido ELSE 0 END;

            IF @ExisteRow IS NULL OR @Libre < @Cantidad
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT CAST(0 AS INT) AS Estado, @Libre AS Libre;
                RETURN;
            END

            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
            SET stock_reservado = ISNULL(stock_reservado, 0) + @Cantidad,
                fecha_actualizacion = SYSUTCDATETIME()
            WHERE codigo_producto = @CodigoProducto AND id_empresa = @EmpresaOrden AND id_sucursal = @SucursalInventario;

            INSERT INTO dbo.hvt_cabMonitoreoMedBC (
                ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                via, origen, iniciales, funcion, funcionario, estado, grupo, modulo,
                med_iva, med_iddinamics, med_medida, med_bodega, observaciones
            ) VALUES (
                @IdOrden, @Nhcl, CONVERT(VARCHAR(5), DATEADD(HOUR, -5, SYSUTCDATETIME()), 108),
                CAST(DATEADD(HOUR, -5, SYSUTCDATETIME()) AS date), LEFT(@CodigoPrincipal, 50), @PrecioUnitario,
                CAST(CASE WHEN @StockActual > 2147483647 THEN 2147483647 ELSE @StockActual END AS INT),
                'Reserva intraoperatoria (QX)', @Cantidad, @IdUsuario,
                @Localidad, LEFT(@NombreProducto, 100), 'IV', 'Q', 'QX', 'Quirófano', LEFT(@Funcionario, 50),
                'A', 'PENDIENTE', 'Monitoreo', 'IVA0', CAST(@CodigoProducto AS VARCHAR(50)),
                LEFT(@Unidad, 20), LEFT(@Bodega, 50), LEFT(@Tag, 40)
            );

            COMMIT TRANSACTION;
            SELECT CAST(1 AS INT) AS Estado, CAST(@Libre - @Cantidad AS DECIMAL(18,4)) AS Libre;";

        try
        {
            var res = await _db.QueryFirstOrDefaultAsync<ReservaQuirofanoResult>(sql, new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Tag = tag,
                CodigoProducto = codigoProducto,
                CodigoPrincipal = string.IsNullOrWhiteSpace(codigoPrincipal) ? codigoProducto.ToString() : codigoPrincipal,
                NombreProducto = nombreProducto ?? string.Empty,
                Unidad = string.IsNullOrWhiteSpace(unidad) ? "UNIDAD" : unidad,
                Bodega = bodega ?? string.Empty,
                PrecioUnitario = precioUnitario,
                Cantidad = cantFinal,
                IdUsuario = idUsuario > 0 ? idUsuario : 1,
                Localidad = sede,
                Funcionario = string.IsNullOrWhiteSpace(funcionario) ? "Quirófano" : funcionario
            });

            if (res is not null && res.Estado == 1)
                return (true, cantFinal > 0 ? "Reservado correctamente." : "Reserva liberada.", res.Libre);

            var libre = res?.Libre ?? 0m;
            return (false, $"Stock insuficiente para {nombreProducto}. Disponible libre: {libre:0.##} {unidad}.", libre);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sincronizando reserva quirúrgica {Clave} en Orden {OrdenId}", claveReserva, idOrden);
            return (false, $"Error al reservar inventario: {ex.Message}", 0m);
        }
    }

    private sealed class ReservaQuirofanoResult
    {
        public int Estado { get; set; }
        public decimal Libre { get; set; }
    }

    public async Task<int> LiberarTodasReservasQuirofanoOrdenAsync(int idOrden)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return 0;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @EmpresaOrden INT = NULL;
            DECLARE @SucursalDefault INT = 1;
            SELECT TOP 1
                @EmpresaOrden = NULLIF(ISNULL(NULLIF(o.idEmpresa, 0), l.idEmpresa), 0),
                @SucursalDefault = ISNULL(NULLIF(l.idSucursal, 0), 1)
            FROM dbo.vt_ordenAtencion o
            LEFT JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
            WHERE o.ordenAten_id = @IdOrden;

            DECLARE @Liberar TABLE (
                id INT,
                cod_prod INT,
                id_sucursal INT,
                cant DECIMAL(18,4)
            );

            INSERT INTO @Liberar (id, cod_prod, id_sucursal, cant)
            SELECT
                m.id,
                ISNULL(TRY_CAST(m.med_iddinamics AS INT), 0),
                ISNULL(NULLIF(l2.idSucursal, 0), @SucursalDefault),
                CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4))
            FROM dbo.hvt_cabMonitoreoMedBC m WITH (UPDLOCK, HOLDLOCK)
            LEFT JOIN dbo.vt_localidades l2 ON l2.loc_id = m.localidad
            WHERE m.ordenId = @IdOrden
              AND m.modulo = 'Monitoreo'
              AND ISNULL(m.estado, 'A') = 'A'
              AND ISNULL(m.grupo, '') = 'PENDIENTE'
              AND ISNULL(m.observaciones, '') LIKE '[[]RES-QUI:%';

            ;WITH Totales AS (
                SELECT cod_prod, id_sucursal, SUM(cant) AS TotalCant
                FROM @Liberar
                WHERE cod_prod > 0 AND cant > 0
                GROUP BY cod_prod, id_sucursal
            )
            UPDATE e
            SET stock_reservado = CASE WHEN ISNULL(e.stock_reservado, 0) <= t.TotalCant THEN 0 ELSE ISNULL(e.stock_reservado, 0) - t.TotalCant END,
                fecha_actualizacion = SYSUTCDATETIME()
            FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e
            INNER JOIN Totales t ON t.cod_prod = e.codigo_producto AND t.id_sucursal = e.id_sucursal
            WHERE e.id_empresa = @EmpresaOrden;

            UPDATE m
            SET estado = 'I', cantprod = 0
            FROM dbo.hvt_cabMonitoreoMedBC m
            INNER JOIN @Liberar x ON x.id = m.id;

            DECLARE @Count INT = (SELECT COUNT(*) FROM @Liberar);
            COMMIT TRANSACTION;
            SELECT @Count;";

        try
        {
            return await _db.ExecuteScalarAsync<int>(sql, new { IdOrden = idOrden });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error liberando reservas de quirófano al descartar borrador en Orden {OrdenId}", idOrden);
            return 0;
        }
    }

    // ========================================================================
    // 2. HOJA DE ANESTESIA INTRAOPERATORIA (Reemplaza vt_hojaanestesia.aspx.vb)
    // ========================================================================
    public async Task<HojaAnestesiaCompletaDto> ObtenerHojaAnestesiaAsync(int idOrden, int nhcl, int numFormulario = 1, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var hoja = new HojaAnestesiaCompletaDto
        {
            IdOrden = idOrden,
            IdCirugia = idCirugia,
            Nhcl = nhcl,
            NumFormulario = numFormulario
        };

        // Asegurar los 16 intervalos de la plantilla clínica (cada 15 minutos).
        if (hoja.SlotsTiempo.Count < 16)
        {
            hoja.SlotsTiempo.Clear();
            for (int i = 1; i <= 16; i++)
            {
                hoja.SlotsTiempo.Add(new SlotGraficaAnestesiaDto
                {
                    Orden = i,
                    HoraLabel = DateTime.Today.AddHours(8).AddMinutes((i - 1) * 15).ToString("HH:mm")
                });
            }
        }

        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_RegistroAnestesia");
            // 1. Cabecera qvt_RegistroAnestesia
            var reg = await _db.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT TOP 1 * FROM qvt_RegistroAnestesia WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia ORDER BY idRegistro DESC",
                new { IdOrden = idOrden, IdCirugia = idCirugia });

            if (reg != null)
            {
                hoja.IdRegistro = (int)reg.idRegistro;
                hoja.Fecha = reg.fecha != null ? (DateTime)reg.fecha : DateTime.Today;
                hoja.Sexo = reg.sexo?.ToString() ?? "";
                hoja.Asa = reg.asa?.ToString() ?? "I";
                hoja.HoraInicio = reg.horaInicio?.ToString() ?? "08:00";
                hoja.HoraFin = reg.horaFin?.ToString() ?? "";
                hoja.TipoAnestesia = reg.tipoAnestesia != null ? (int)reg.tipoAnestesia : 1;
                hoja.Firma = reg.firma?.ToString() ?? "";

                int idReg = hoja.IdRegistro;

                // 2. Manejo de Vía Aérea
                var via = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_ManejoViaAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (via != null)
                {
                    hoja.MascaraFacial = via.mascaraFacial == true;
                    hoja.CateterNasal = via.cateterNasal == true;
                    hoja.MascaraLaringea = via.M_laringea == true;
                    hoja.NumMascaraLaringea = via.numMascaralaringea?.ToString() ?? "";
                    hoja.Traqueotomo = via.Traqueotomo == true;
                    hoja.IntubOral = via.intubOral == true;
                    hoja.IntubNasal = via.intubNasal == true;
                    hoja.NumTubo = via.NumTubo?.ToString() ?? "";
                    hoja.IntubBalon = via.intubBalon == true;
                    hoja.DifCormack = via.difCormack != null ? (int)via.difCormack : 1;
                    hoja.NIntentos = via.nIntentos != null ? (int)via.nIntentos : 1;
                    hoja.VolTidal = via.volTidal != null ? (int)via.volTidal : 0;
                    hoja.FR = via.FR?.ToString() ?? "";
                    hoja.O2 = via.o2 != null ? (int)via.o2 : 100;
                }

                // 3. Monitoreo Anestésico
                var mon = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_MonitoreoAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (mon != null)
                {
                    hoja.EKG = mon.EKG == true;
                    hoja.SPO2 = mon.SPO2 == true;
                    hoja.CO2ET = mon.CO2ET == true;
                    hoja.PANI = mon.PANI == true;
                    hoja.TempMonitoreo = mon.T == true;
                    hoja.PVC = mon.PVC == true;
                    hoja.SondaVesical = mon.S_Vesical == true;
                    hoja.SNG = mon.SNG == true;
                    hoja.AnalizadorGases = mon.Analizador_gases == true;
                    hoja.Gasometria = mon.gasometria == true;
                    hoja.OtraMonitorizacion = mon.OTRA?.ToString() ?? "";
                }

                // 4. Técnica y Ventilación
                var tec = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_tecnicaAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (tec != null)
                {
                    hoja.TecnicaGeneral = tec.general == true;
                    hoja.TecnicaRegional = tec.regional == true;
                    hoja.TecnicaEpidural = tec.epidural == true;
                    hoja.TecnicaSedacion = tec.sedacion == true;
                    hoja.TecnicaLocal = tec.local == true;
                    hoja.Induccion = tec.induccion?.ToString() ?? "";
                    hoja.Mantenimiento = tec.mantenimiento?.ToString() ?? "";
                    hoja.BloqueoRegional = tec.bloqueo_nervio?.ToString() ?? "";
                }

                var vent = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_ventilacionAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (vent != null)
                {
                    hoja.VentEspontanea = vent.espontanea == true;
                    hoja.VentMecanica = vent.mecanica == true;
                    hoja.VentAsistida = vent.asistida == true;
                    hoja.PEEP = vent.peep?.ToString() ?? "";
                }

                // 5. Ingresos y Egresos Anestesia
                var ing = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_IngresosAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (ing != null)
                {
                    hoja.IngDextrosa = ing.dextrosa != null ? Convert.ToDouble(ing.dextrosa) : 0;
                    hoja.IngSalina09 = ing.s_salina_09 != null ? Convert.ToDouble(ing.s_salina_09) : 0;
                    hoja.IngLactatoRinger = ing.l_ringer != null ? Convert.ToDouble(ing.l_ringer) : 0;
                    hoja.IngSangre = ing.sangre != null ? Convert.ToDouble(ing.sangre) : 0;
                    hoja.IngPlasma = ing.plasma != null ? Convert.ToDouble(ing.plasma) : 0;
                    hoja.IngExpansor = ing.expansor != null ? Convert.ToDouble(ing.expansor) : 0;
                    hoja.IngManitol = ing.manitol != null ? Convert.ToDouble(ing.manitol) : 0;
                    hoja.IngOtros = ing.otros != null ? Convert.ToDouble(ing.otros) : 0;
                }

                var egr = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_egresosAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (egr != null)
                {
                    hoja.EgrSangrado = egr.sangrado != null ? Convert.ToDouble(egr.sangrado) : 0;
                    hoja.EgrDiuresis = egr.diuresis != null ? Convert.ToDouble(egr.diuresis) : 0;
                    hoja.EgrPerdidasInsensibles = egr.p_insensibles != null ? Convert.ToDouble(egr.p_insensibles) : 0;
                    hoja.EgrOtros = egr.otros != null ? Convert.ToDouble(egr.otros) : 0;
                }

                var dur = await _db.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM qvt_duracionAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
                if (dur != null)
                {
                    hoja.DuracionAnestesiaHoras = dur.duracionAnestesiaHoras != null ? (int)dur.duracionAnestesiaHoras : 0;
                    hoja.DuracionAnestesiaMinutos = dur.duracionAnestesiaMinutos != null ? (int)dur.duracionAnestesiaMinutos : 0;
                    hoja.DuracionCirugiaHoras = dur.duracionCirugiaHoras != null ? (int)dur.duracionCirugiaHoras : 0;
                    hoja.DuracionCirugiaMin = dur.duracionCirugiaMin != null ? (int)dur.duracionCirugiaMin : 0;
                    hoja.Comentarios = dur.comentarios?.ToString() ?? "";
                }
            }

            // 6. Descripciones de los 15 agentes (qvt_graficaDescripcion)
            var desc = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT TOP 1 * FROM qvt_graficaDescripcion WHERE idOrden = @IdOrden AND ISNULL(numFormulario, 1) = @NumForm",
                new { IdOrden = idOrden, NumForm = numFormulario });
            if (desc != null)
            {
                string[] dbDescs = new string[]
                {
                    desc.descripcion1?.ToString() ?? "", desc.descripcion2?.ToString() ?? "", desc.descripcion3?.ToString() ?? "",
                    desc.descripcion4?.ToString() ?? "", desc.descripcion5?.ToString() ?? "", desc.descripcion6?.ToString() ?? "",
                    desc.descripcion7?.ToString() ?? "", desc.descripcion8?.ToString() ?? "", desc.descripcion9?.ToString() ?? "",
                    desc.descripcion10?.ToString() ?? "", desc.descripcion11?.ToString() ?? "", desc.descripcion12?.ToString() ?? "",
                    desc.descripcion13?.ToString() ?? "", desc.descripcion14?.ToString() ?? "", desc.descripcion15?.ToString() ?? ""
                };
                for (int i = 0; i < 15; i++)
                {
                    if (!string.IsNullOrWhiteSpace(dbDescs[i]))
                        hoja.NombresAgentes[i] = dbDescs[i];
                }
            }

            // 7. Etiquetas de Tiempo (qvt_graficaAnestesiaTiempo)
            var tiempos = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT TOP 1 * FROM qvt_graficaAnestesiaTiempo WHERE idOrden = @IdOrden ORDER BY sec DESC",
                new { IdOrden = idOrden });
            if (tiempos != null)
            {
                string?[] tLabels = new string?[]
                {
                    tiempos.tiempo1?.ToString(), tiempos.tiempo2?.ToString(), tiempos.tiempo3?.ToString(), tiempos.tiempo4?.ToString(),
                    tiempos.tiempo5?.ToString(), tiempos.tiempo6?.ToString(), tiempos.tiempo7?.ToString(), tiempos.tiempo8?.ToString(),
                    tiempos.tiempo9?.ToString(), tiempos.tiempo10?.ToString(), tiempos.tiempo11?.ToString(), tiempos.tiempo12?.ToString(),
                    tiempos.tiempo13?.ToString(), tiempos.tiempo14?.ToString(), tiempos.tiempo15?.ToString(), tiempos.tiempo16?.ToString()
                };
                for (int i = 0; i < 16; i++)
                {
                    if (!string.IsNullOrWhiteSpace(tLabels[i]))
                        hoja.SlotsTiempo[i].HoraLabel = tLabels[i]!;
                }
            }

            // 8. 16 Puntos de la Gráfica de Anestesia (qvt_graficaAnestesia)
            if (hoja.IdRegistro > 0)
            {
                var puntos = await _db.QueryAsync<dynamic>(
                    @"SELECT * FROM qvt_graficaAnestesia
                      WHERE idRegistro = @IdReg AND ISNULL(numFormulario, 1) = @NumForm
                      ORDER BY orden ASC",
                    new { IdReg = hoja.IdRegistro, NumForm = numFormulario });

                foreach (var p in puntos)
                {
                    int ord = p.orden != null ? (int)p.orden : 0;
                    if (ord >= 1 && ord <= 16)
                    {
                        var slot = hoja.SlotsTiempo[ord - 1];
                        slot.Id = (int)p.id;
                        slot.PresionSistolica = p.presionSistolica != null ? (int?)p.presionSistolica : null;
                        slot.PresionDiastolica = p.presionDiastolica != null ? (int?)p.presionDiastolica : null;
                        slot.TensionArterialMedia = p.tesionArterialMedia?.ToString() ?? "";
                        slot.FrecuenciaCardiaca = p.frecuenciaCardiaca != null ? (int?)p.frecuenciaCardiaca : null;
                        slot.Temperatura = p.temperatura != null ? (int?)p.temperatura : null;
                        slot.O2L = p.O2L != null ? (int?)p.O2L : null;
                        slot.EtCO2 = p.etco2 != null ? (int?)p.etco2 : null;
                        slot.Induccion = p.induccion?.ToString() ?? "";
                        slot.FinAnestesia = p.finAnestesia?.ToString() ?? "";
                        slot.RespEspontanea = p.respEspontanea?.ToString() ?? "";
                        slot.RespAsistida = p.respAsistida?.ToString() ?? "";
                        slot.RespControlada = p.respControlada?.ToString() ?? "";

                        slot.ValoresAgentes[0] = p.valorDescripcion1?.ToString() ?? "";
                        slot.ValoresAgentes[1] = p.valorDescripcion2?.ToString() ?? "";
                        slot.ValoresAgentes[2] = p.valorDescripcion3?.ToString() ?? "";
                        slot.ValoresAgentes[3] = p.valorDescripcion4?.ToString() ?? "";
                        slot.ValoresAgentes[4] = p.valorDescripcion5?.ToString() ?? "";
                        slot.ValoresAgentes[5] = p.valorDescripcion6?.ToString() ?? "";
                        slot.ValoresAgentes[6] = p.valorDescripcion7?.ToString() ?? "";
                        slot.ValoresAgentes[7] = p.valorDescripcion8?.ToString() ?? "";
                        slot.ValoresAgentes[8] = p.valorDescripcion9?.ToString() ?? "";
                        slot.ValoresAgentes[9] = p.valorDescripcion10?.ToString() ?? "";
                        slot.ValoresAgentes[10] = p.valorDescripcion11?.ToString() ?? "";
                        slot.ValoresAgentes[11] = p.valorDescripcion12?.ToString() ?? "";
                        slot.ValoresAgentes[12] = p.valorDescripcion13?.ToString() ?? "";
                        slot.ValoresAgentes[13] = p.valorDescripcion14?.ToString() ?? "";
                        slot.ValoresAgentes[14] = p.valorDescripcion15?.ToString() ?? "";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Aviso al cargar Hoja de Anestesia para Orden {IdOrden}", idOrden);
        }

        return hoja;
    }

    public async Task<bool> GuardarHojaAnestesiaAsync(HojaAnestesiaCompletaDto dto, int idUsuario, string nombreUsuario)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        if (!ValoresAnestesiaValidos(dto))
        {
            _logger.LogWarning("Se rechazó Hoja de Anestesia con valores negativos o duración inválida. Orden {OrdenId}", dto.IdOrden);
            return false;
        }

        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_RegistroAnestesia");
            if (string.IsNullOrWhiteSpace(dto.Firma))
                dto.Firma = nombreUsuario;

            // 1. Upsert en qvt_RegistroAnestesia
            var regId = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 idRegistro FROM qvt_RegistroAnestesia WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia",
                new { dto.IdOrden, dto.IdCirugia });

            if (regId.HasValue && regId.Value > 0)
            {
                dto.IdRegistro = regId.Value;
                await _db.ExecuteAsync(@"
                    UPDATE qvt_RegistroAnestesia SET
                        fecha = @Fecha, asa = @Asa, horaInicio = @HoraInicio, horaFin = @HoraFin,
                        tipoAnestesia = @TipoAnestesia, firma = @Firma, atendido = 1, id_cirugia = @IdCirugia
                    WHERE idRegistro = @IdRegistro", dto);
            }
            else
            {
                dto.IdRegistro = await _db.ExecuteScalarAsync<int>(@"
                    INSERT INTO qvt_RegistroAnestesia (
                        fecha, sexo, asa, idOrden, id_cirugia, nhcl, atendido, fechaRegistro, horaInicio, horaFin, tipoAnestesia, firma
                    ) VALUES (
                        @Fecha, @Sexo, @Asa, @IdOrden, @IdCirugia, @Nhcl, 1, GETDATE(), @HoraInicio, @HoraFin, @TipoAnestesia, @Firma
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", dto);
            }

            int idReg = dto.IdRegistro;

            // 2. Upsert Manejo Vía Aérea
            await _db.ExecuteAsync("DELETE FROM qvt_ManejoViaAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_ManejoViaAnestesia (
                    idRegistro, mascaraFacial, cateterNasal, M_laringea, numMascaralaringea, Traqueotomo,
                    intubOral, intubNasal, NumTubo, intubBalon, difCormack, nIntentos, volTidal, FR, o2
                ) VALUES (
                    @IdRegistro, @MascaraFacial, @CateterNasal, @MascaraLaringea, @NumMascaraLaringea, @Traqueotomo,
                    @IntubOral, @IntubNasal, @NumTubo, @IntubBalon, @DifCormack, @NIntentos, @VolTidal, @FR, @O2
                )", dto);

            // 3. Upsert Monitoreo Anestesia
            await _db.ExecuteAsync("DELETE FROM qvt_MonitoreoAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_MonitoreoAnestesia (
                    idRegistro, EKG, SPO2, CO2ET, PANI, T, PVC, S_Vesical, SNG, Analizador_gases, gasometria, OTRA
                ) VALUES (
                    @IdRegistro, @EKG, @SPO2, @CO2ET, @PANI, @TempMonitoreo, @PVC, @SondaVesical, @SNG, @AnalizadorGases, @Gasometria, @OtraMonitorizacion
                )", dto);

            // 4. Upsert Técnica y Ventilación
            await _db.ExecuteAsync("DELETE FROM qvt_tecnicaAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_tecnicaAnestesia (
                    idRegistro, general, regional, epidural, sedacion, local, induccion, mantenimiento, bloqueo_nervio
                ) VALUES (
                    @IdRegistro, @TecnicaGeneral, @TecnicaRegional, @TecnicaEpidural, @TecnicaSedacion, @TecnicaLocal, @Induccion, @Mantenimiento, @BloqueoRegional
                )", dto);

            await _db.ExecuteAsync("DELETE FROM qvt_ventilacionAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_ventilacionAnestesia (idRegistro, espontanea, mecanica, asistida, peep)
                VALUES (@IdRegistro, @VentEspontanea, @VentMecanica, @VentAsistida, @PEEP)", dto);

            // 5. Upsert Ingresos, Egresos y Duración
            await _db.ExecuteAsync("DELETE FROM qvt_IngresosAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_IngresosAnestesia (
                    idRegistro, dextrosa, s_salina_09, l_ringer, sangre, plasma, expansor, manitol, otros, total
                ) VALUES (
                    @IdRegistro, @IngDextrosa, @IngSalina09, @IngLactatoRinger, @IngSangre, @IngPlasma, @IngExpansor, @IngManitol, @IngOtros, @TotalIngresos
                )", dto);

            await _db.ExecuteAsync("DELETE FROM qvt_egresosAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_egresosAnestesia (
                    idRegistro, sangrado, diuresis, p_insensibles, otros, total, balance
                ) VALUES (
                    @IdRegistro, @EgrSangrado, @EgrDiuresis, @EgrPerdidasInsensibles, @EgrOtros, @TotalEgresos, @BalanceTotal
                )", dto);

            await _db.ExecuteAsync("DELETE FROM qvt_duracionAnestesia WHERE idRegistro = @IdReg", new { IdReg = idReg });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_duracionAnestesia (
                    idRegistro, duracionAnestesiaHoras, duracionAnestesiaMinutos, duracionCirugiaHoras, duracionCirugiaMin,
                    comentarios, fecha, horaInicio, horaFinal, tipoAnestesia
                ) VALUES (
                    @IdRegistro, @DuracionAnestesiaHoras, @DuracionAnestesiaMinutos, @DuracionCirugiaHoras, @DuracionCirugiaMin,
                    @Comentarios, @Fecha, @HoraInicio, @HoraFin, @TipoAnestesia
                )", dto);

            // 6. Guardar Nombres de los 15 Agentes (qvt_graficaDescripcion)
            await _db.ExecuteAsync(
                "DELETE FROM qvt_graficaDescripcion WHERE idOrden = @IdOrden AND ISNULL(numFormulario, 1) = @NumFormulario",
                new { dto.IdOrden, dto.NumFormulario });

            await _db.ExecuteAsync(@"
                INSERT INTO qvt_graficaDescripcion (
                    idOrden, numFormulario,
                    descripcion1, descripcion2, descripcion3, descripcion4, descripcion5,
                    descripcion6, descripcion7, descripcion8, descripcion9, descripcion10,
                    descripcion11, descripcion12, descripcion13, descripcion14, descripcion15
                ) VALUES (
                    @IdOrden, @NumFormulario,
                    @D1, @D2, @D3, @D4, @D5, @D6, @D7, @D8, @D9, @D10, @D11, @D12, @D13, @D14, @D15
                )", new
            {
                dto.IdOrden,
                dto.NumFormulario,
                D1 = dto.NombresAgentes[0], D2 = dto.NombresAgentes[1], D3 = dto.NombresAgentes[2],
                D4 = dto.NombresAgentes[3], D5 = dto.NombresAgentes[4], D6 = dto.NombresAgentes[5],
                D7 = dto.NombresAgentes[6], D8 = dto.NombresAgentes[7], D9 = dto.NombresAgentes[8],
                D10 = dto.NombresAgentes[9], D11 = dto.NombresAgentes[10], D12 = dto.NombresAgentes[11],
                D13 = dto.NombresAgentes[12], D14 = dto.NombresAgentes[13], D15 = dto.NombresAgentes[14]
            });

            // 7. Guardar Etiquetas de Tiempo (qvt_graficaAnestesiaTiempo)
            await _db.ExecuteAsync("DELETE FROM qvt_graficaAnestesiaTiempo WHERE idOrden = @IdOrden", new { dto.IdOrden });
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_graficaAnestesiaTiempo (
                    idOrden, nhcl,
                    tiempo1, tiempo2, tiempo3, tiempo4, tiempo5, tiempo6, tiempo7, tiempo8,
                    tiempo9, tiempo10, tiempo11, tiempo12, tiempo13, tiempo14, tiempo15, tiempo16
                ) VALUES (
                    @IdOrden, @Nhcl,
                    @T1, @T2, @T3, @T4, @T5, @T6, @T7, @T8, @T9, @T10, @T11, @T12, @T13, @T14, @T15, @T16
                )", new
            {
                dto.IdOrden,
                dto.Nhcl,
                T1 = dto.SlotsTiempo[0].HoraLabel, T2 = dto.SlotsTiempo[1].HoraLabel,
                T3 = dto.SlotsTiempo[2].HoraLabel, T4 = dto.SlotsTiempo[3].HoraLabel,
                T5 = dto.SlotsTiempo[4].HoraLabel, T6 = dto.SlotsTiempo[5].HoraLabel,
                T7 = dto.SlotsTiempo[6].HoraLabel, T8 = dto.SlotsTiempo[7].HoraLabel,
                T9 = dto.SlotsTiempo[8].HoraLabel, T10 = dto.SlotsTiempo[9].HoraLabel,
                T11 = dto.SlotsTiempo[10].HoraLabel, T12 = dto.SlotsTiempo[11].HoraLabel,
                T13 = dto.SlotsTiempo[12].HoraLabel, T14 = dto.SlotsTiempo[13].HoraLabel,
                T15 = dto.SlotsTiempo[14].HoraLabel, T16 = dto.SlotsTiempo[15].HoraLabel
            });

            // 8. Guardar los 16 Puntos de la Gráfica de Anestesia (qvt_graficaAnestesia)
            await _db.ExecuteAsync(
                "DELETE FROM qvt_graficaAnestesia WHERE idRegistro = @IdReg AND ISNULL(numFormulario, 1) = @NumForm",
                new { IdReg = idReg, NumForm = dto.NumFormulario });

            const string sqlSlot = @"
                INSERT INTO qvt_graficaAnestesia (
                    idRegistro, numFormulario, orden,
                    presionSistolica, presionDiastolica, tesionArterialMedia,
                    frecuenciaCardiaca, temperatura, O2L, etco2,
                    induccion, finAnestesia, respEspontanea, respAsistida, respControlada,
                    valorDescripcion1, valorDescripcion2, valorDescripcion3, valorDescripcion4, valorDescripcion5,
                    valorDescripcion6, valorDescripcion7, valorDescripcion8, valorDescripcion9, valorDescripcion10,
                    valorDescripcion11, valorDescripcion12, valorDescripcion13, valorDescripcion14, valorDescripcion15
                ) VALUES (
                    @IdReg, @NumForm, @Orden,
                    @PAS, @PAD, @TAM, @FC, @Temp, @O2L, @EtCO2,
                    @Induccion, @FinAnestesia, @RespEsp, @RespAsist, @RespCtrl,
                    @V1, @V2, @V3, @V4, @V5, @V6, @V7, @V8, @V9, @V10, @V11, @V12, @V13, @V14, @V15
                )";

            foreach (var slot in dto.SlotsTiempo)
            {
                if (slot.PresionSistolica.HasValue && slot.PresionDiastolica.HasValue && string.IsNullOrWhiteSpace(slot.TensionArterialMedia))
                {
                    int tam = (slot.PresionSistolica.Value + (2 * slot.PresionDiastolica.Value)) / 3;
                    slot.TensionArterialMedia = tam.ToString();
                }

                await _db.ExecuteAsync(sqlSlot, new
                {
                    IdReg = idReg,
                    NumForm = dto.NumFormulario,
                    slot.Orden,
                    PAS = slot.PresionSistolica,
                    PAD = slot.PresionDiastolica,
                    TAM = slot.TensionArterialMedia,
                    FC = slot.FrecuenciaCardiaca,
                    Temp = slot.Temperatura,
                    slot.O2L,
                    slot.EtCO2,
                    slot.Induccion,
                    slot.FinAnestesia,
                    RespEsp = slot.RespEspontanea,
                    RespAsist = slot.RespAsistida,
                    RespCtrl = slot.RespControlada,
                    V1 = slot.ValoresAgentes[0], V2 = slot.ValoresAgentes[1], V3 = slot.ValoresAgentes[2],
                    V4 = slot.ValoresAgentes[3], V5 = slot.ValoresAgentes[4], V6 = slot.ValoresAgentes[5],
                    V7 = slot.ValoresAgentes[6], V8 = slot.ValoresAgentes[7], V9 = slot.ValoresAgentes[8],
                    V10 = slot.ValoresAgentes[9], V11 = slot.ValoresAgentes[10], V12 = slot.ValoresAgentes[11],
                    V13 = slot.ValoresAgentes[12], V14 = slot.ValoresAgentes[13], V15 = slot.ValoresAgentes[14]
                });
            }

            await _db.RegistrarBitacoraAsync(
                $"Hoja de Anestesia guardada Orden {dto.IdOrden} (Registro #{dto.IdRegistro})",
                idUsuario);

            int completa = await _db.ExecuteScalarAsync<int>(@"
                SELECT CASE WHEN
                    EXISTS (SELECT 1 FROM qvt_RegistroAnestesia WHERE idRegistro=@IdReg AND idOrden=@IdOrden)
                    AND EXISTS (SELECT 1 FROM qvt_ManejoViaAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_MonitoreoAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_tecnicaAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_ventilacionAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_IngresosAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_egresosAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_duracionAnestesia WHERE idRegistro=@IdReg)
                    AND EXISTS (SELECT 1 FROM qvt_graficaDescripcion WHERE idOrden=@IdOrden AND ISNULL(numFormulario,1)=@NumForm)
                    AND (SELECT COUNT(*) FROM qvt_graficaAnestesia WHERE idRegistro=@IdReg AND ISNULL(numFormulario,1)=@NumForm)=@Slots
                    THEN 1 ELSE 0 END",
                new { IdReg = idReg, dto.IdOrden, NumForm = dto.NumFormulario, Slots = dto.SlotsTiempo.Count });

            return completa == 1;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Hoja de Anestesia para Orden {IdOrden}", dto.IdOrden);
            return false;
        }
    }

    private static bool ValoresAnestesiaValidos(HojaAnestesiaCompletaDto dto)
    {
        if (dto.IdOrden <= 0 || dto.Nhcl <= 0 || dto.NIntentos < 0 || dto.VolTidal < 0 || dto.O2 < 0 ||
            dto.IngDextrosa < 0 || dto.IngSalina09 < 0 || dto.IngLactatoRinger < 0 || dto.IngSangre < 0 ||
            dto.IngPlasma < 0 || dto.IngExpansor < 0 || dto.IngManitol < 0 || dto.IngOtros < 0 ||
            dto.EgrSangrado < 0 || dto.EgrDiuresis < 0 || dto.EgrPerdidasInsensibles < 0 || dto.EgrOtros < 0 ||
            dto.DuracionAnestesiaHoras < 0 || dto.DuracionAnestesiaMinutos is < 0 or > 59 ||
            dto.DuracionCirugiaHoras < 0 || dto.DuracionCirugiaMin is < 0 or > 59)
            return false;

        foreach (var slot in dto.SlotsTiempo)
        {
            if (slot.PresionSistolica < 0 || slot.PresionDiastolica < 0 || slot.FrecuenciaCardiaca < 0 ||
                slot.Temperatura < 0 || slot.O2L < 0 || slot.EtCO2 < 0)
                return false;

            foreach (var valor in slot.ValoresAgentes)
            {
                if (decimal.TryParse(valor, System.Globalization.NumberStyles.Number,
                        System.Globalization.CultureInfo.CurrentCulture, out var numero) && numero < 0)
                    return false;
            }
        }

        return true;
    }

    // ========================================================================
    // 3. PROTOCOLO OPERATORIO, EQUIPO Y CHEQUEO (vt_protocolo + vt_quirTeam + vt_QuirofanoIngreso)
    // ========================================================================
    public async Task<ProtocoloQuirurgicoCompletoDto> ObtenerProtocoloQuirurgicoAsync(int idOrden, int nhcl, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var dto = new ProtocoloQuirurgicoCompletoDto { IdOrden = idOrden, IdCirugia = idCirugia, Nhcl = nhcl };

        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_Protocolo");
            await AsegurarColumnaCirugiaAsync("qvt_ingresocirugia");
            // 1. qvt_Protocolo
            var prot = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT TOP 1 * FROM qvt_Protocolo WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia ORDER BY id DESC",
                new { IdOrden = idOrden, IdCirugia = idCirugia });

            if (prot != null)
            {
                dto.IdProtocolo = (int)prot.id;
                dto.Fecha = prot.fecha != null ? (DateTime)prot.fecha : DateTime.Today;
                dto.TipoCirugia = prot.tipoCirugia?.ToString() ?? "Electiva";
                dto.Principal = prot.principal?.ToString() ?? "";
                dto.Incision = prot.incision?.ToString() ?? "";
                dto.Hallazgos = prot.hallazgos?.ToString() ?? "";
                dto.ProcedimientoQuir = prot.procedimientoQuir?.ToString() ?? "";
                dto.Sintesis = prot.sintesis?.ToString() ?? "";
                dto.Complicaciones = prot.complicaciones?.ToString() ?? "Ninguna";
                dto.Sangrado = prot.sangrado != null ? (int)prot.sangrado : 0;
                dto.Disposicion = prot.disposicion != null ? (int)prot.disposicion : 1;
                dto.Drenaje = prot.drenaje != null ? (int)prot.drenaje : 0;
                var mRaw = prot.muestra?.ToString()?.Trim().ToUpperInvariant();
                dto.Muestra = mRaw switch { "S" or "SI" or "1" => "SI", "C" or "CULTIVO" => "CULTIVO", _ => "NO" };
                dto.FechaMuestra = prot.fechaMuestra != null ? (DateTime?)prot.fechaMuestra : null;
                var cRaw = prot.congelacion?.ToString()?.Trim().ToUpperInvariant();
                dto.Congelacion = cRaw switch { "S" or "SI" or "1" => "SI", _ => "NO" };
                dto.FechaConge = prot.fechaConge != null ? (DateTime?)prot.fechaConge : null;
                dto.HoraInicio = prot.horaInicio?.ToString() ?? "";
                dto.HoraFin = prot.horaFin?.ToString() ?? "";
                dto.DuracionMinutos = prot.duracionMinutos != null ? (int)prot.duracionMinutos : 0;
            }

            // 2. qvt_ingresocirugia (Chequeo de Enfermería / Conteo de Gasas)
            var ing = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT TOP 1 * FROM qvt_ingresocirugia WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia ORDER BY sec DESC",
                new { IdOrden = idOrden, IdCirugia = idCirugia });

            if (ing != null)
            {
                dto.SecIngresoCirugia = (int)ing.sec;
                dto.Sala = ing.sala != null ? (int)ing.sala : 1;
                var posRaw = ing.posicion?.ToString()?.Trim().ToUpperInvariant();
                dto.Posicion = posRaw switch
                {
                    "S" => "Decúbito Dorsal",
                    "P" => "Decúbito Ventral / Prona",
                    "L" or "A" => "Decúbito Lateral",
                    _ => !string.IsNullOrEmpty(posRaw) ? posRaw! : "Decúbito Dorsal"
                };
                dto.CondicionPiel = ing.condicionpiel?.ToString() ?? "Íntegra";
                dto.Lavado = ing.lavado?.ToString() ?? "Clorhexidina";
                dto.UnidadElectro = ing.unidadelectro?.ToString() ?? "Bipolar / Monopolar";
                dto.LocalizacionPlaca = ing.localizacionplaca?.ToString() ?? "";
                dto.GasasIniciales = ing.gasasl?.ToString() ?? "10";
                dto.GasasAdicionales = ing.gasas?.ToString() ?? "0";
                dto.GasasRecuentoFinal = ing.gasasr?.ToString() ?? "10 (Completo)";
                dto.Compresas = ing.compresas?.ToString() ?? "Completas";
                dto.MaterialDejado = ing.materialdejado?.ToString() ?? "Ninguno";
                var casoRaw = ing.casocontaminado?.ToString()?.Trim().ToUpperInvariant();
                dto.CasoContaminado = casoRaw switch
                {
                    "S" => "Contaminada",
                    _ => "Limpia"
                };
                var transRaw = ing.transferidoa?.ToString()?.Trim().ToUpperInvariant();
                dto.TransferidoA = transRaw switch
                {
                    "R" => "Sala de Recuperación",
                    "U" => "UCI / Cuidados Intensivos",
                    "P" => "Hospitalización General",
                    _ => !string.IsNullOrEmpty(transRaw) ? transRaw! : "Sala de Recuperación"
                };
                dto.ObservacionesEnfermeria = ing.observaciones1?.ToString() ?? "";
            }

            // 3. qvt_team (Equipo Quirúrgico)
            const string sqlTeam = @"
                SELECT
                    t.sec AS Sec,
                    ISNULL(t.idOrden, 0) AS IdOrden,
                    ISNULL(t.idUsuario, 0) AS IdUsuario,
                    CASE
                        WHEN ISNULL(t.esExterno, 0) = 1 OR ISNULL(t.idUsuario, 0) <= 0
                            THEN ISNULL(t.nombreExterno, 'Profesional Externo')
                        ELSE ISNULL(u.user_nombre, 'Profesional')
                    END AS NombreProfesional,
                    ISNULL(t.observacion, ISNULL(t.tipo, 'Cirujano')) AS RolFuncion,
                    ISNULL(t.principal, 0) AS Principal,
                    ISNULL(t.fecha, GETDATE()) AS Fecha,
                    ISNULL(t.esExterno, 0) AS EsExterno,
                    ISNULL(t.cedula, '') AS Cedula
                FROM qvt_team t
                LEFT JOIN vt_usuarios u ON t.idUsuario = u.user_numero
                WHERE t.idOrden = @IdOrden AND ISNULL(t.estado, 'A') = 'A'
                ORDER BY t.principal DESC, t.sec ASC";

            var team = await _db.QueryAsync<MiembroEquipoQuirurgicoDto>(sqlTeam, new { IdOrden = idOrden });
            dto.Equipo = team.ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Aviso al cargar Protocolo Quirúrgico para Orden {IdOrden}", idOrden);
        }

        return dto;
    }

    public async Task<(bool Ok, string? Mensaje)> GuardarProtocoloQuirurgicoAsync(ProtocoloQuirurgicoCompletoDto dto, int idUsuario, string nombreUsuario)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_Protocolo");
            await AsegurarColumnaCirugiaAsync("qvt_ingresocirugia");
            // 1. Upsert qvt_Protocolo
            var existeProt = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 id FROM qvt_Protocolo WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia", new { dto.IdOrden, dto.IdCirugia });

            string muestraChar = dto.Muestra?.Trim().ToUpperInvariant() switch
            {
                "SI" or "S" or "1" => "S",
                "CULTIVO" or "C" => "C",
                _ => "N"
            };

            string congelacionChar = dto.Congelacion?.Trim().ToUpperInvariant() switch
            {
                "SI" or "S" or "1" => "S",
                _ => "N"
            };

            var protParams = new
            {
                dto.IdOrden,
                dto.IdCirugia,
                dto.Nhcl,
                dto.Fecha,
                TipoCirugia = Truncate(dto.TipoCirugia, 200),
                Principal = Truncate(dto.Principal, 250),
                dto.Incision,
                dto.Hallazgos,
                dto.ProcedimientoQuir,
                dto.Sintesis,
                dto.Complicaciones,
                dto.Sangrado,
                dto.Disposicion,
                dto.Drenaje,
                Muestra = muestraChar,
                dto.FechaMuestra,
                Congelacion = congelacionChar,
                dto.FechaConge,
                HoraInicio = Truncate(dto.HoraInicio?.Trim(), 10),
                HoraFin = Truncate(dto.HoraFin?.Trim(), 10),
                dto.DuracionMinutos,
                IdProtocolo = existeProt ?? 0
            };

            if (existeProt.HasValue && existeProt.Value > 0)
            {
                await _db.ExecuteAsync(@"
                    UPDATE qvt_Protocolo SET
                        fecha = @Fecha, tipoCirugia = @TipoCirugia, principal = @Principal,
                        incision = @Incision, hallazgos = @Hallazgos, procedimientoQuir = @ProcedimientoQuir,
                        sintesis = @Sintesis, complicaciones = @Complicaciones, sangrado = @Sangrado,
                        disposicion = @Disposicion, drenaje = @Drenaje, muestra = @Muestra,
                        fechaMuestra = @FechaMuestra, congelacion = @Congelacion, fechaConge = @FechaConge,
                        horaInicio = @HoraInicio, horaFin = @HoraFin, duracionMinutos = @DuracionMinutos,
                        id_cirugia = @IdCirugia
                    WHERE id = @IdProtocolo", protParams);
            }
            else
            {
                await _db.ExecuteAsync(@"
                    INSERT INTO qvt_Protocolo (
                        idOrden, id_cirugia, nhcl, fecha, tipoCirugia, principal, incision, hallazgos,
                        procedimientoQuir, sintesis, complicaciones, sangrado, disposicion,
                        drenaje, muestra, fechaMuestra, congelacion, fechaConge,
                        horaInicio, horaFin, duracionMinutos
                    ) VALUES (
                        @IdOrden, @IdCirugia, @Nhcl, @Fecha, @TipoCirugia, @Principal, @Incision, @Hallazgos,
                        @ProcedimientoQuir, @Sintesis, @Complicaciones, @Sangrado, @Disposicion,
                        @Drenaje, @Muestra, @FechaMuestra, @Congelacion, @FechaConge,
                        @HoraInicio, @HoraFin, @DuracionMinutos
                    )", protParams);
            }

            // 2. Upsert qvt_ingresocirugia
            var existeIng = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 sec FROM qvt_ingresocirugia WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia", new { dto.IdOrden, dto.IdCirugia });

            string posChar = (dto.Posicion ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                var s when s.Contains("DORSAL") || s.Contains("SUPINA") || s == "S" => "S",
                var s when s.Contains("PRONA") || s.Contains("VENTRAL") || s == "P" => "P",
                var s when s.Contains("LATERAL") || s == "L" || s == "A" => "L",
                _ => "O"
            };

            string casoChar = (dto.CasoContaminado ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                var s when s.Contains("CONTAMINADA") || s.Contains("SUCIA") || s == "S" => "S",
                _ => "N"
            };

            string transfChar = (dto.TransferidoA ?? string.Empty).Trim().ToUpperInvariant() switch
            {
                var s when s.Contains("RECUPERA") || s == "R" => "R",
                var s when s.Contains("UCI") || s == "U" => "U",
                var s when s.Contains("HOSP") || s.Contains("PIEZA") || s == "P" => "P",
                _ => "O"
            };

            string obsDetalle = $"Gasas Ini:{dto.GasasIniciales} Adic:{dto.GasasAdicionales} Fin:{dto.GasasRecuentoFinal} Comp:{dto.Compresas}. {dto.ObservacionesEnfermeria}".Trim();

            var ingParams = new
            {
                dto.Nhcl,
                dto.IdOrden,
                dto.IdCirugia,
                dto.Sala,
                Posicion = posChar,
                CondicionPiel = Truncate(dto.CondicionPiel, 150),
                Lavado = Char1(dto.Lavado, "S"),
                UnidadElectro = Char1(dto.UnidadElectro, "S"),
                LocalizacionPlaca = Truncate(dto.LocalizacionPlaca, 150),
                GasasIniciales = Char1(dto.GasasIniciales, "S"),
                GasasAdicionales = Char1(dto.GasasAdicionales, "N"),
                GasasRecuentoFinal = Char1(dto.GasasRecuentoFinal, "S"),
                Compresas = Char1(dto.Compresas, "S"),
                MaterialDejado = Truncate(dto.MaterialDejado, 250),
                CasoContaminado = casoChar,
                TransferidoA = transfChar,
                ObservacionesEnfermeria = Truncate(obsDetalle, 150),
                IdUser = idUsuario,
                Sec = existeIng ?? 0
            };

            if (existeIng.HasValue && existeIng.Value > 0)
            {
                await _db.ExecuteAsync(@"
                    UPDATE qvt_ingresocirugia SET
                        sala = @Sala, posicion = @Posicion, condicionpiel = @CondicionPiel,
                        lavado = @Lavado, unidadelectro = @UnidadElectro, localizacionplaca = @LocalizacionPlaca,
                        gasasl = @GasasIniciales, gasas = @GasasAdicionales, gasasr = @GasasRecuentoFinal,
                        compresas = @Compresas, materialdejado = @MaterialDejado, casocontaminado = @CasoContaminado,
                        transferidoa = @TransferidoA, observaciones1 = @ObservacionesEnfermeria, iduser = @IdUser,
                        id_cirugia = @IdCirugia
                    WHERE sec = @Sec", ingParams);
            }
            else
            {
                await _db.ExecuteAsync(@"
                    INSERT INTO qvt_ingresocirugia (
                        nhcl, id_orden, id_cirugia, fecha, sala, posicion, condicionpiel, lavado,
                        unidadelectro, localizacionplaca, gasasl, gasas, gasasr, compresas,
                        materialdejado, casocontaminado, transferidoa, observaciones1, iduser
                    ) VALUES (
                        @Nhcl, @IdOrden, @IdCirugia, GETDATE(), @Sala, @Posicion, @CondicionPiel, @Lavado,
                        @UnidadElectro, @LocalizacionPlaca, @GasasIniciales, @GasasAdicionales, @GasasRecuentoFinal, @Compresas,
                        @MaterialDejado, @CasoContaminado, @TransferidoA, @ObservacionesEnfermeria, @IdUser
                    )", ingParams);
            }

            try
            {
                await _db.RegistrarBitacoraAsync(
                    $"Protocolo Quirúrgico guardado Orden {dto.IdOrden}",
                    idUsuario);
            }
            catch
            {
                // Bitácora no bloqueante
            }

            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Protocolo Quirúrgico Orden {IdOrden}", dto.IdOrden);
            return (false, ex.Message);
        }
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    private static string Char1(string? value, string defaultValue = "S")
    {
        if (string.IsNullOrWhiteSpace(value)) return defaultValue;
        var trimmed = value.Trim();
        return trimmed.Length >= 1 ? trimmed[..1].ToUpperInvariant() : defaultValue;
    }

    public async Task<bool> AgregarMiembroEquipoAsync(MiembroEquipoQuirurgicoDto miembro)
    {
        if (!_session.IsAuthenticated || miembro.IdOrden <= 0) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, miembro.IdOrden);
        try
        {
            string sql = $"""
                INSERT INTO qvt_team (
                    idOrden, idUsuario, fecha, estado, principal, observacion, tipo,
                    esExterno, nombreExterno, cedula
                )
                SELECT @IdOrden, u.user_numero, GETDATE(), 'A', @Principal, @RolFuncion, @RolFuncion,
                       @EsExterno, CASE WHEN @EsExterno = 1 THEN u.user_nombre ELSE '' END,
                       CASE WHEN @EsExterno = 1 THEN u.user_cedula ELSE '' END
                FROM vt_usuarios u
                WHERE u.user_numero = @IdUsuario AND u.user_estado = 'A'
                  AND u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                  AND u.user_tipouser_numero IN (2, 3)
                  AND @EsExterno = CASE WHEN u.user_tipouser_numero = 2 AND u.user_tipomedico = 'E' THEN 1 ELSE 0 END
                  AND (@EsExterno = 0 OR NULLIF(LTRIM(RTRIM(u.user_cedula)), '') IS NOT NULL)
                """;
            return await _db.ExecuteAsync(sql, new
            {
                miembro.IdOrden,
                miembro.IdUsuario,
                miembro.Principal,
                miembro.RolFuncion,
                miembro.EsExterno,
                UsuarioEmpresa = _session.IdUser
            }) > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al agregar miembro al equipo quirúrgico en Orden {IdOrden}", miembro.IdOrden);
            return false;
        }
    }

    public async Task<bool> EliminarMiembroEquipoAsync(int sec)
    {
        if (!_session.IsAuthenticated) return false;
        return await _db.ExecuteAsync($@"
            UPDATE t SET t.estado = 'I'
            FROM qvt_team t
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = t.idOrden
            WHERE t.sec = @Sec
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 4. SALA DE RECUPERACIÓN Y POST-OPERATORIO (Reemplaza vt_Recuperacion.aspx.vb)
    // ========================================================================
    public async Task<List<RecuperacionSignoVitalDto>> ObtenerSignosRecuperacionAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                r.id AS Id,
                ISNULL(r.idOrden, 0) AS IdOrden,
                ISNULL(r.nhclr, 0) AS Nhcl,
                ISNULL(r.horar, '') AS Hora,
                ISNULL(r.fechar, GETDATE()) AS Fecha,
                ISNULL(r.pulso, 0) AS Pulso,
                ISNULL(r.sistolica, 0) AS Sistolica,
                ISNULL(r.diastolica, 0) AS Diastolica,
                ISNULL(r.presionm, 0) AS PresionMedia,
                ISNULL(r.respiracion, 0) AS Respiracion,
                ISNULL(r.temperatura, 0) AS Temperatura,
                ISNULL(r.oxigeno, 0) AS Oxigeno,
                ISNULL(r.saturacion, 0) AS Saturacion,
                ISNULL(r.usuario, 0) AS Usuario,
                ISNULL(u.user_nombre, 'Enfermería') AS NombreUsuario
            FROM qvt_recuperacion r
            LEFT JOIN vt_usuarios u ON r.usuario = u.user_numero
            WHERE r.idOrden = @IdOrden AND ISNULL(r.estado, 'A') = 'A'
            ORDER BY r.id ASC";

        try
        {
            var lista = await _db.QueryAsync<RecuperacionSignoVitalDto>(sql, new { IdOrden = idOrden });
            return lista.ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<bool> GuardarSignoRecuperacionAsync(RecuperacionSignoVitalDto signo, int idLocalidad)
    {
        if (!_session.IsAuthenticated || signo.IdOrden <= 0 || signo.Nhcl <= 0) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, signo.IdOrden, signo.Nhcl);
        try
        {
            if (signo.IdOrden <= 0 || signo.Nhcl <= 0 ||
                signo.Pulso < 0 || signo.Sistolica < 0 || signo.Diastolica < 0 ||
                signo.PresionMedia < 0 || signo.Respiracion < 0 || signo.Temperatura < 0 ||
                signo.Oxigeno < 0 || signo.Saturacion < 0)
                return false;

            if (signo.PresionMedia <= 0 && signo.Sistolica > 0 && signo.Diastolica > 0)
            {
                signo.PresionMedia = (signo.Sistolica + (2 * signo.Diastolica)) / 3;
            }

            if (signo.Id > 0)
            {
                const string sqlUpdate = @"
                    UPDATE qvt_recuperacion SET
                        pulso = @Pulso, sistolica = @Sistolica, diastolica = @Diastolica, presionm = @PresionMedia,
                        respiracion = @Respiracion, temperatura = @Temperatura, oxigeno = @Oxigeno,
                        saturacion = @Saturacion, usuario = @Usuario
                    WHERE id = @Id";
                return await _db.ExecuteAsync(sqlUpdate, signo) > 0;
            }
            else
            {
                const string sqlInsert = @"
                    INSERT INTO qvt_recuperacion (
                        idOrden, nhclr, horar, fechar, pulso, sistolica, diastolica, presionm,
                        respiracion, temperatura, oxigeno, saturacion, usuario, estado, dia, mes, anio, localidadr
                    ) VALUES (
                        @IdOrden, @Nhcl, @Hora, @Fecha, @Pulso, @Sistolica, @Diastolica, @PresionMedia,
                        @Respiracion, @Temperatura, @Oxigeno, @Saturacion, @Usuario, 'A',
                        DAY(@Fecha), MONTH(@Fecha), YEAR(@Fecha), @Localidad
                    )";
                return await _db.ExecuteAsync(sqlInsert, new
                {
                    signo.IdOrden,
                    signo.Nhcl,
                    signo.Hora,
                    signo.Fecha,
                    signo.Pulso,
                    signo.Sistolica,
                    signo.Diastolica,
                    signo.PresionMedia,
                    signo.Respiracion,
                    signo.Temperatura,
                    signo.Oxigeno,
                    signo.Saturacion,
                    signo.Usuario,
                    Localidad = idLocalidad
                }) > 0;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar signo vital en recuperación Orden {IdOrden}", signo.IdOrden);
            return false;
        }
    }

    public async Task<bool> EliminarSignoRecuperacionAsync(int id)
    {
        if (!_session.IsAuthenticated) return false;
        return await _db.ExecuteAsync($@"
            UPDATE r SET r.estado = 'I'
            FROM qvt_recuperacion r
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = r.idOrden
            WHERE r.id = @Id
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))",
            new { Id = id, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    public async Task<PostOperatorioChecklistDto> ObtenerPostOperatorioChecklistAsync(int idOrden, int nhcl, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await AsegurarColumnaCirugiaAsync("qvt_post_operatorio");
        const string sql = @"
            SELECT TOP 1
                id AS Id,
                ISNULL(idOrden, @IdOrden) AS IdOrden,
                ISNULL(id_cirugia, @IdCirugia) AS IdCirugia,
                ISNULL(nhcl, @Nhcl) AS Nhcl,
                fechahorasal AS FechaHoraSalida,
                ISNULL(destino, 'Hospitalización') AS Destino,
                CASE WHEN UPPER(ISNULL(ind, 'S')) = 'S' THEN 'SI' ELSE 'NO' END AS Ind, ISNULL(obsind, '') AS ObsInd,
                CASE WHEN UPPER(ISNULL(sig, 'S')) = 'S' THEN 'SI' ELSE 'NO' END AS Sig, ISNULL(obssig, '') AS ObsSig,
                CASE WHEN UPPER(ISNULL(apo, 'S')) = 'S' THEN 'SI' ELSE 'NO' END AS Apo, ISNULL(obsapo, '') AS ObsApo,
                CASE WHEN UPPER(ISNULL(liq, 'S')) = 'S' THEN 'SI' ELSE 'NO' END AS Liq, ISNULL(obsliq, '') AS ObsLiq,
                CASE WHEN UPPER(ISNULL(son, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS Son, ISNULL(obsson, '') AS ObsSon,
                CASE WHEN UPPER(ISNULL(drenes, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS Drenes, ISNULL(obsdrenes, '') AS ObsDrenes,
                CASE WHEN UPPER(ISNULL(drena, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS Drena, ISNULL(obsdrena, '') AS ObsDrena,
                CASE WHEN UPPER(ISNULL(sng, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS Sng, ISNULL(obssng, '') AS ObsSng,
                CASE WHEN UPPER(ISNULL(otros, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS Otros, ISNULL(obsotros, '') AS ObsOtros
            FROM qvt_post_operatorio
            WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia
            ORDER BY id DESC";

        try
        {
            var dto = await _db.QueryFirstOrDefaultAsync<PostOperatorioChecklistDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia });
            return dto ?? new PostOperatorioChecklistDto { IdOrden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia };
        }
        catch
        {
            return new PostOperatorioChecklistDto { IdOrden = idOrden, Nhcl = nhcl, IdCirugia = idCirugia };
        }
    }

    public async Task<bool> GuardarPostOperatorioChecklistAsync(PostOperatorioChecklistDto dto, int idUsuario, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        try
        {
            if (dto.IdOrden <= 0 || dto.Nhcl <= 0)
                return false;

            await AsegurarColumnaCirugiaAsync("qvt_post_operatorio");
            int filasAfectadas;
            var existeId = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 id FROM qvt_post_operatorio WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia", new { dto.IdOrden, dto.IdCirugia });

            if (existeId.HasValue && existeId.Value > 0)
            {
                filasAfectadas = await _db.ExecuteAsync(@"
                    UPDATE qvt_post_operatorio SET
                        fechahorasal = @FechaHoraSalida, destino = @Destino,
                        ind = LEFT(@Ind, 1), obsind = @ObsInd, sig = LEFT(@Sig, 1), obssig = @ObsSig,
                        apo = LEFT(@Apo, 1), obsapo = @ObsApo, liq = LEFT(@Liq, 1), obsliq = @ObsLiq,
                        son = LEFT(@Son, 1), obsson = @ObsSon, drenes = LEFT(@Drenes, 1), obsdrenes = @ObsDrenes,
                        drena = LEFT(@Drena, 1), obsdrena = @ObsDrena, sng = LEFT(@Sng, 1), obssng = @ObsSng,
                        otros = LEFT(@Otros, 1), obsotros = @ObsOtros, usuario = @Usuario, localidad = @Localidad,
                        id_cirugia = @IdCirugia
                    WHERE id = @Id",
                    new
                    {
                        dto.FechaHoraSalida, dto.Destino, dto.IdCirugia,
                        dto.Ind, dto.ObsInd, dto.Sig, dto.ObsSig,
                        dto.Apo, dto.ObsApo, dto.Liq, dto.ObsLiq,
                        dto.Son, dto.ObsSon, dto.Drenes, dto.ObsDrenes,
                        dto.Drena, dto.ObsDrena, dto.Sng, dto.ObsSng,
                        dto.Otros, dto.ObsOtros,
                        Usuario = idUsuario, Localidad = idLocalidad, Id = existeId.Value
                    });
            }
            else
            {
                filasAfectadas = await _db.ExecuteAsync(@"
                    INSERT INTO qvt_post_operatorio (
                        idOrden, id_cirugia, nhcl, hora, fecha, fechahorasal, destino,
                        ind, obsind, sig, obssig, apo, obsapo, liq, obsliq,
                        son, obsson, drenes, obsdrenes, drena, obsdrena, sng, obssng,
                        otros, obsotros, usuario, localidad
                    ) VALUES (
                        @IdOrden, @IdCirugia, @Nhcl, CONVERT(VARCHAR(5), GETDATE(), 108), GETDATE(), @FechaHoraSalida, @Destino,
                        LEFT(@Ind, 1), @ObsInd, LEFT(@Sig, 1), @ObsSig, LEFT(@Apo, 1), @ObsApo, LEFT(@Liq, 1), @ObsLiq,
                        LEFT(@Son, 1), @ObsSon, LEFT(@Drenes, 1), @ObsDrenes, LEFT(@Drena, 1), @ObsDrena, LEFT(@Sng, 1), @ObsSng,
                        LEFT(@Otros, 1), @ObsOtros, @Usuario, @Localidad
                    )",
                    new
                    {
                        dto.IdOrden, dto.IdCirugia, dto.Nhcl, dto.FechaHoraSalida, dto.Destino,
                        dto.Ind, dto.ObsInd, dto.Sig, dto.ObsSig,
                        dto.Apo, dto.ObsApo, dto.Liq, dto.ObsLiq,
                        dto.Son, dto.ObsSon, dto.Drenes, dto.ObsDrenes,
                        dto.Drena, dto.ObsDrena, dto.Sng, dto.ObsSng,
                        dto.Otros, dto.ObsOtros,
                        Usuario = idUsuario, Localidad = idLocalidad
                    });
            }
            return filasAfectadas > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar checklist post-operatorio Orden {IdOrden}", dto.IdOrden);
            return false;
        }
    }

    public async Task<List<LiquidoRecuperacionDto>> ObtenerLiquidosRecuperacionAsync(int idOrden, string tipo)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                id AS Id,
                ISNULL(idOrden, 0) AS IdOrden,
                ISNULL(nhcl, 0) AS Nhcl,
                ISNULL(hora, '') AS Hora,
                ISNULL(fecha, GETDATE()) AS Fecha,
                ISNULL(descripcion, '') AS Descripcion,
                ISNULL(observaciones, '') AS Observaciones,
                ISNULL(tipo, 'I') AS Tipo,
                '' AS MedIdProdu,
                CAST(1 AS DECIMAL(18,2)) AS MedCantidad,
                '' AS MedBodega
            FROM qvt_ingliqadm
            WHERE idOrden = @IdOrden AND tipo = @Tipo AND ISNULL(estado, 'A') = 'A'
            ORDER BY id DESC";

        try
        {
            var lista = await _db.QueryAsync<LiquidoRecuperacionDto>(sql, new { IdOrden = idOrden, Tipo = tipo });
            return lista.ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<bool> AgregarLiquidoRecuperacionAsync(LiquidoRecuperacionDto dto, int idUsuario, int idLocalidad)
    {
        if (!_session.IsAuthenticated || dto.IdOrden <= 0 || dto.Nhcl <= 0) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        try
        {
            if (dto.IdOrden <= 0 || dto.Nhcl <= 0 || string.IsNullOrWhiteSpace(dto.Descripcion))
                return false;

            const string sqlInsert = @"
                INSERT INTO qvt_ingliqadm (
                    idOrden, nhcl, hora, fecha, descripcion, observaciones, estado, usuario, localidad, tipo
                ) VALUES (
                    @IdOrden, @Nhcl, @Hora, @Fecha, @Descripcion, @Observaciones, 'A', @Usuario, @Localidad, @Tipo
                );
                SELECT CAST(SCOPE_IDENTITY() AS INT);";

            int idCreado = await _db.ExecuteScalarAsync<int>(sqlInsert, new
            {
                dto.IdOrden,
                dto.Nhcl,
                dto.Hora,
                dto.Fecha,
                dto.Descripcion,
                dto.Observaciones,
                Usuario = idUsuario,
                Localidad = idLocalidad,
                dto.Tipo
            });
            return idCreado > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al insertar líquido de recuperación en Orden {IdOrden}", dto.IdOrden);
            return false;
        }
    }

    public async Task<bool> EliminarLiquidoRecuperacionAsync(int id, string codigoProd, int idOrden, int nhcl)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var filasAfectadas = await _db.ExecuteAsync(
            "UPDATE qvt_ingliqadm SET estado = 'I' WHERE id = @Id AND idOrden = @IdOrden AND nhcl = @Nhcl",
            new { Id = id, IdOrden = idOrden, Nhcl = nhcl });
        if (filasAfectadas <= 0)
            return false;

        if (!string.IsNullOrWhiteSpace(codigoProd))
        {
            await _inventarioService.EliminarReservaStockAsync(codigoProd, idOrden, id, "LIQ");
        }
        return true;
    }

    public async Task<List<ObservacionRecuperacionDto>> ObtenerObservacionesRecuperacionAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                o.id AS Id,
                o.idOrden AS IdOrden,
                ISNULL(o.nhcl, 0) AS Nhcl,
                ISNULL(o.hora, '') AS Hora,
                ISNULL(o.fecha, GETDATE()) AS Fecha,
                ISNULL(o.observacion, '') AS Observacion,
                ISNULL(o.usuario, 0) AS Usuario,
                ISNULL(u.user_nombre, 'Enfermería') AS NombreUsuario
            FROM qvt_observaciones_recuperacion o
            LEFT JOIN vt_usuarios u ON o.usuario = u.user_numero
            WHERE o.idOrden = @IdOrden AND ISNULL(o.estado, 'A') = 'A'
            ORDER BY o.id DESC";

        try
        {
            var lista = await _db.QueryAsync<ObservacionRecuperacionDto>(sql, new { IdOrden = idOrden });
            return lista.ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<bool> AgregarObservacionRecuperacionAsync(int idOrden, int nhcl, string observacion, int idUsuario, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        if (idOrden <= 0 || nhcl <= 0 || string.IsNullOrWhiteSpace(observacion)) return false;

        const string sql = @"
            INSERT INTO qvt_observaciones_recuperacion (idOrden, nhcl, hora, fecha, observacion, estado, usuario, localidad)
            VALUES (@IdOrden, @Nhcl, CONVERT(VARCHAR(5), GETDATE(), 108), GETDATE(), @Observacion, 'A', @Usuario, @Localidad)";

        try
        {
            var filasAfectadas = await _db.ExecuteAsync(sql, new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Observacion = observacion.Trim(),
                Usuario = idUsuario,
                Localidad = idLocalidad
            });
            return filasAfectadas > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar observación de recuperación Orden {IdOrden}", idOrden);
            return false;
        }
    }

    public async Task<bool> EliminarObservacionRecuperacionAsync(int id)
    {
        if (!_session.IsAuthenticated) return false;
        return await _db.ExecuteAsync($@"
            UPDATE r SET r.estado = 'I'
            FROM qvt_observaciones_recuperacion r
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = r.idOrden
            WHERE r.id = @Id
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))",
            new { Id = id, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 5. PAUSA DE SEGURIDAD / LISTA DE CHEQUEO QUIRÚRGICO OMS (vt_ControlIngreso)
    // ========================================================================
    public async Task<PausaSeguridadDto> ObtenerPausaSeguridadAsync(int idOrden, int nhcl, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var dto = new PausaSeguridadDto { IdOrden = idOrden, IdCirugia = idCirugia, Nhcl = nhcl };
        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_verificacion");
            var row = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT TOP 1 * FROM qvt_verificacion WHERE fichamedr = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia ORDER BY id DESC",
                new { IdOrden = idOrden, IdCirugia = idCirugia });

            if (row != null)
            {
                dto.Id = (int)row.id;
                dto.Fecha = row.fechar != null ? (DateTime)row.fechar : DateTime.Today;
                dto.Hora = row.horar?.ToString() ?? DateTime.Now.ToString("HH:mm:ss");
                dto.Rpta1 = Char1(row.rpta1?.ToString(), "S");
                dto.Rpta2 = Char1(row.rpta2?.ToString(), "S");
                dto.Rpta3 = Char1(row.rpta3?.ToString(), "S");
                dto.Rpta4 = Char1(row.rpta4?.ToString(), "S");
                dto.Rpta5 = Char1(row.rpta5?.ToString(), "N");
                dto.Rpta6 = Char1(row.rpta6?.ToString(), "N");
                dto.Rpta7 = Char1(row.rpta7?.ToString(), "N");
                dto.Rpta8 = Char1(row.rpta8?.ToString(), "S");
                dto.Rpta9 = Char1(row.rpta9?.ToString(), "S");
                dto.Rpta10 = Char1(row.rpta10?.ToString(), "S");
                dto.EventosCriticos = row.eventosCriticos?.ToString() ?? string.Empty;
                dto.TiempoOperacion = row.tiempoOperacion?.ToString() ?? string.Empty;
                dto.PerdidaSangre = row.perdidaSangre?.ToString() ?? string.Empty;
                dto.Rpta14 = Char1(row.rpta14?.ToString(), "N");
                dto.ProblemaEspecifico = row.problemaEspecifico?.ToString() ?? string.Empty;
                dto.Rpta15 = Char1(row.rpta15?.ToString(), "S");
                dto.Rpta16 = Char1(row.rpta16?.ToString(), "N");
                dto.ProblemasInstrumental = row.problemasInstrumental?.ToString() ?? string.Empty;
                dto.Rpta17 = Char1(row.rpta17?.ToString(), "S");
                dto.Rpta18 = Char1(row.rpta18?.ToString(), "S");
                dto.Rpta19 = Char1(row.rpta19?.ToString(), "S");
                dto.Rpta20 = Char1(row.rpta20?.ToString(), "S");
                dto.Rpta21 = Char1(row.rpta21?.ToString(), "N");
                dto.AspectosRecuperacion = row.aspectosRecuperacion?.ToString() ?? string.Empty;
                dto.Cerrado = Char1(row.cerrado?.ToString(), "S");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al obtener Pausa de Seguridad para Orden {IdOrden}", idOrden);
        }

        return dto;
    }

    public async Task<(bool Ok, string? Mensaje)> GuardarPausaSeguridadAsync(PausaSeguridadDto dto, int idUsuario, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        try
        {
            await AsegurarColumnaCirugiaAsync("qvt_verificacion");
            var existe = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 id FROM qvt_verificacion WHERE fichamedr = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia",
                new { dto.IdOrden, dto.IdCirugia });

            var p = new
            {
                dto.IdOrden,
                dto.IdCirugia,
                dto.Nhcl,
                Hora = Truncate(dto.Hora, 50),
                Fecha = dto.Fecha,
                Rpta1 = Char1(dto.Rpta1, "S"),
                Rpta2 = Char1(dto.Rpta2, "S"),
                Rpta3 = Char1(dto.Rpta3, "S"),
                Rpta4 = Char1(dto.Rpta4, "S"),
                Rpta5 = Char1(dto.Rpta5, "N"),
                Rpta6 = Char1(dto.Rpta6, "N"),
                Rpta7 = Char1(dto.Rpta7, "N"),
                Rpta8 = Char1(dto.Rpta8, "S"),
                Rpta9 = Char1(dto.Rpta9, "S"),
                Rpta10 = Char1(dto.Rpta10, "S"),
                EventosCriticos = Truncate(dto.EventosCriticos, 150),
                TiempoOperacion = Truncate(dto.TiempoOperacion, 150),
                PerdidaSangre = Truncate(dto.PerdidaSangre, 150),
                Rpta14 = Char1(dto.Rpta14, "N"),
                ProblemaEspecifico = Truncate(dto.ProblemaEspecifico, 150),
                Rpta15 = Char1(dto.Rpta15, "S"),
                Rpta16 = Char1(dto.Rpta16, "N"),
                ProblemasInstrumental = Truncate(dto.ProblemasInstrumental, 150),
                Rpta17 = Char1(dto.Rpta17, "S"),
                Rpta18 = Char1(dto.Rpta18, "S"),
                Rpta19 = Char1(dto.Rpta19, "S"),
                Rpta20 = Char1(dto.Rpta20, "S"),
                Rpta21 = Char1(dto.Rpta21, "N"),
                AspectosRecuperacion = Truncate(dto.AspectosRecuperacion, 150),
                Cerrado = "S",
                IdUsuario = idUsuario,
                IdLocalidad = idLocalidad,
                Id = existe ?? 0
            };

            if (existe.HasValue && existe.Value > 0)
            {
                await _db.ExecuteAsync(@"
                    UPDATE qvt_verificacion SET
                        rpta1 = @Rpta1, rpta2 = @Rpta2, rpta3 = @Rpta3, rpta4 = @Rpta4, rpta5 = @Rpta5,
                        rpta6 = @Rpta6, rpta7 = @Rpta7, rpta8 = @Rpta8, rpta9 = @Rpta9, rpta10 = @Rpta10,
                        rpta14 = @Rpta14, rpta15 = @Rpta15, rpta16 = @Rpta16, rpta17 = @Rpta17,
                        eventosCriticos = @EventosCriticos, tiempoOperacion = @TiempoOperacion,
                        perdidaSangre = @PerdidaSangre, problemaEspecifico = @ProblemaEspecifico,
                        problemasInstrumental = @ProblemasInstrumental, aspectosRecuperacion = @AspectosRecuperacion,
                        rpta18 = @Rpta18, rpta19 = @Rpta19, rpta20 = @Rpta20, rpta21 = @Rpta21,
                        cerrado = @Cerrado, id_cirugia = @IdCirugia
                    WHERE id = @Id", p);
            }
            else
            {
                await _db.ExecuteAsync(@"
                    INSERT INTO qvt_verificacion (
                        fichamedr, id_cirugia, nhclr, horar, fechar,
                        rpta1, rpta2, rpta3, rpta4, rpta5, rpta6, rpta7,
                        rpta8, rpta9, rpta10, rpta14, rpta15, rpta16, rpta17,
                        eventosCriticos, tiempoOperacion, perdidaSangre, problemaEspecifico,
                        problemasInstrumental, aspectosRecuperacion,
                        rpta18, rpta19, rpta20, rpta21,
                        usuarior, localidadr, cerrado
                    ) VALUES (
                        @IdOrden, @IdCirugia, @Nhcl, @Hora, GETDATE(),
                        @Rpta1, @Rpta2, @Rpta3, @Rpta4, @Rpta5, @Rpta6, @Rpta7,
                        @Rpta8, @Rpta9, @Rpta10, @Rpta14, @Rpta15, @Rpta16, @Rpta17,
                        @EventosCriticos, @TiempoOperacion, @PerdidaSangre, @ProblemaEspecifico,
                        @ProblemasInstrumental, @AspectosRecuperacion,
                        @Rpta18, @Rpta19, @Rpta20, @Rpta21,
                        @IdUsuario, @IdLocalidad, @Cerrado
                    )", p);
            }

            if (_farmaciaService is not null && dto.IdOrden > 0)
            {
                var sigueHospitalizado = await _db.ExecuteScalarAsync<int>(@"
                    SELECT CASE
                        WHEN EXISTS (
                            SELECT 1 FROM dbo.vt_fichamedica
                            WHERE med_orden = @IdOrden AND ISNULL(med_requiereHospitalizacion, 0) = 1
                        ) AND NOT EXISTS (
                            SELECT 1 FROM dbo.hvt_cabMonitoreo
                            WHERE idOrden = @IdOrden AND cierre = 'S'
                        ) THEN 1
                        WHEN EXISTS (
                            SELECT 1 FROM dbo.hvt_ingresoHospitalizacion
                            WHERE idOrden = @IdOrden AND ISNULL(estado, 'A') = 'A'
                        ) THEN 1
                        ELSE 0
                    END", new { dto.IdOrden }) > 0;

                if (!sigueHospitalizado)
                {
                    await _farmaciaService.LiberarReservasSobrantesOrdenAsync(
                        dto.IdOrden,
                        idLocalidad,
                        idUsuario,
                        "Liberación automática al cerrar verificación quirúrgica");
                }
            }

            try
            {
                await _db.RegistrarBitacoraAsync($"Pausa de Seguridad quirúrgica guardada Orden {dto.IdOrden}", idUsuario);
            }
            catch
            {
                // Bitácora no bloqueante
            }

            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Pausa de Seguridad Orden {IdOrden}", dto.IdOrden);
            return (false, ex.Message);
        }
    }

    // ========================================================================
    // 6. RECEPCION / CHECKLIST PREOPERATORIO (vt_RecepcionPaciente)
    // ========================================================================
    public async Task<ChecklistPreoperatorioDto> ObtenerChecklistPreoperatorioAsync(int idOrden, int nhcl)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var dto = new ChecklistPreoperatorioDto { IdOrden = idOrden, Nhcl = nhcl };
        try
        {
            const string sql = @"
                SELECT TOP 1
                    id AS Id,
                    ISNULL(fichamedr, @IdOrden) AS IdOrden,
                    ISNULL(nhclr, @Nhcl) AS Nhcl,
                    ISNULL(usuarior, 0) AS IdUsuario,
                    ISNULL(fechar, GETDATE()) AS Fecha,
                    RTRIM(ISNULL(horar, '')) AS HoraRegistro,
                    ISNULL(rpta1, 'N') AS FormulariosConsentimiento,
                    ISNULL(rpta2, 'N') AS ConsentimientoFirmado,
                    RTRIM(ISNULL(preparado, '')) AS PreparadoPor,
                    ISNULL(rpta3, 'N') AS ExamenesLaboratorio,
                    ISNULL(rpta4, 'N') AS RayosX,
                    ISNULL(rpta5, 'N') AS Ekg,
                    RTRIM(ISNULL(alergias, '')) AS Alergias,
                    TRY_CONVERT(INT, LEFT(ISNULL(presion, '0'), CHARINDEX('/', ISNULL(presion, '0') + '/') - 1)) AS PresionSistolica,
                    TRY_CONVERT(INT, NULLIF(SUBSTRING(ISNULL(presion, ''), CHARINDEX('/', ISNULL(presion, '')) + 1, 20), '')) AS PresionDiastolica,
                    ISNULL(pulso, 0) AS Pulso,
                    ISNULL(saturacion, 0) AS Saturacion,
                    ISNULL(peso, 0) AS Peso,
                    ISNULL(talla, 0) AS Talla,
                    ISNULL(miccion, 0) AS Miccion,
                    RTRIM(ISNULL(hora, '')) AS HoraMiccion,
                    ISNULL(rpta6, 'N') AS ViaEndovenosa,
                    RTRIM(ISNULL(obsintravenosa, '')) AS ObservacionEndovenosa,
                    RTRIM(ISNULL(premedicacion, '')) AS Premedicacion,
                    RTRIM(ISNULL(horapre, '')) AS HoraPremedicacion,
                    ISNULL(protesis, '') AS Protesis,
                    ISNULL(observaciones, '') AS Observaciones,
                    ISNULL(imc, 0) AS Imc
                FROM qvt_checkpreoperatorio
                WHERE fichamedr = @IdOrden
                ORDER BY id DESC";

            var existente = await _db.QueryFirstOrDefaultAsync<ChecklistPreoperatorioDto>(
                sql, new { IdOrden = idOrden, Nhcl = nhcl });
            if (existente is not null)
            {
                dto = existente;
            }

            var alergia = await _db.QueryFirstOrDefaultAsync<string>(@"
                SELECT TOP 1 RTRIM(ISNULL(antecedente_descripcion, ''))
                FROM vt_antecedentes
                WHERE antecedente_nhcl = @Nhcl AND ISNULL(antecedente_estado, 'A') = 'A'
                ORDER BY antecedente_fecha DESC", new { Nhcl = nhcl });
            if (!string.IsNullOrWhiteSpace(alergia)) dto.Alergias = alergia;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cargar checklist preoperatorio Orden {IdOrden}", idOrden);
            throw;
        }

        dto.FormulariosConsentimiento = Char1(dto.FormulariosConsentimiento, "N");
        dto.ConsentimientoFirmado = Char1(dto.ConsentimientoFirmado, "N");
        dto.ExamenesLaboratorio = Char1(dto.ExamenesLaboratorio, "N");
        dto.RayosX = Char1(dto.RayosX, "N");
        dto.Ekg = Char1(dto.Ekg, "N");
        dto.ViaEndovenosa = Char1(dto.ViaEndovenosa, "N");
        dto.HoraMiccion = NormalizarHora(dto.HoraMiccion);
        dto.HoraPremedicacion = NormalizarHora(dto.HoraPremedicacion);
        return dto;
    }

    public async Task<(bool Ok, string? Mensaje)> GuardarChecklistPreoperatorioAsync(
        ChecklistPreoperatorioDto dto, int idUsuario, int idCliente)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        if (dto.IdOrden <= 0 || dto.Nhcl <= 0)
            return (false, "Seleccione una orden y un paciente válidos.");
        if (string.IsNullOrWhiteSpace(dto.PreparadoPor))
            return (false, "El campo Preparado por es obligatorio.");
        if (string.IsNullOrWhiteSpace(dto.Observaciones))
            return (false, "El campo Observaciones es obligatorio.");
        if (dto.PresionSistolica is < 0 or > 300 || dto.PresionDiastolica is < 0 or > 300 ||
            dto.Pulso is < 0 or > 300 || dto.Saturacion is < 0 or > 100 ||
            dto.Peso is < 0 or > 300 || dto.Talla is < 0 or > 250 || dto.Miccion is < 0 or > 300)
            return (false, "Revise los rangos de signos vitales, peso, talla y micción.");

        dto.Imc = dto.Peso > 0 && dto.Talla > 0
            ? Math.Round(dto.Peso / ((dto.Talla / 100m) * (dto.Talla / 100m)), 2, MidpointRounding.AwayFromZero)
            : 0;

        var p = new
        {
            dto.IdOrden,
            dto.Nhcl,
            IdUsuario = idUsuario,
            Fecha = dto.Fecha.Date,
            HoraRegistro = DateTime.Now.ToString("HH:mm:ss"),
            Formularios = Char1(dto.FormulariosConsentimiento, "N"),
            Consentimiento = Char1(dto.ConsentimientoFirmado, "N"),
            Preparado = Truncate(dto.PreparadoPor.Trim(), 50),
            Laboratorio = Char1(dto.ExamenesLaboratorio, "N"),
            RayosX = Char1(dto.RayosX, "N"),
            Ekg = Char1(dto.Ekg, "N"),
            Alergias = Truncate(dto.Alergias.Trim(), 50),
            Presion = $"{dto.PresionSistolica}/{dto.PresionDiastolica}",
            dto.Pulso,
            dto.Saturacion,
            dto.Peso,
            dto.Talla,
            dto.Miccion,
            HoraMiccion = NormalizarHora(dto.HoraMiccion),
            Via = Char1(dto.ViaEndovenosa, "N"),
            ObservacionVia = Truncate(dto.ObservacionEndovenosa.Trim(), 250),
            Premedicacion = Truncate(dto.Premedicacion.Trim(), 250),
            HoraPremedicacion = NormalizarHora(dto.HoraPremedicacion),
            Protesis = dto.Protesis.Trim(),
            Observaciones = dto.Observaciones.Trim(),
            dto.Imc,
            IdCliente = idCliente
        };

        const string upsertChecklist = @"
            IF EXISTS (SELECT 1 FROM qvt_checkpreoperatorio WHERE fichamedr = @IdOrden)
            BEGIN
                UPDATE qvt_checkpreoperatorio SET
                    nhclr=@Nhcl, usuarior=@IdUsuario, fechar=@Fecha, horar=@HoraRegistro,
                    rpta1=@Formularios, rpta2=@Consentimiento, preparado=@Preparado,
                    rpta3=@Laboratorio, rpta4=@RayosX, rpta5=@Ekg, alergias=@Alergias,
                    presion=@Presion, pulso=@Pulso, saturacion=@Saturacion, peso=@Peso,
                    talla=@Talla, miccion=@Miccion, hora=@HoraMiccion, rpta6=@Via,
                    obsintravenosa=@ObservacionVia, premedicacion=@Premedicacion,
                    horapre=@HoraPremedicacion, protesis=@Protesis,
                    observaciones=@Observaciones, imc=@Imc
                WHERE fichamedr=@IdOrden;
            END
            ELSE
            BEGIN
                INSERT INTO qvt_checkpreoperatorio (
                    fichamedr,nhclr,usuarior,fechar,horar,rpta1,rpta2,preparado,rpta3,rpta4,rpta5,
                    alergias,presion,pulso,saturacion,peso,talla,miccion,hora,rpta6,obsintravenosa,
                    premedicacion,horapre,protesis,observaciones,imc)
                VALUES (
                    @IdOrden,@Nhcl,@IdUsuario,@Fecha,@HoraRegistro,@Formularios,@Consentimiento,@Preparado,
                    @Laboratorio,@RayosX,@Ekg,@Alergias,@Presion,@Pulso,@Saturacion,@Peso,@Talla,@Miccion,
                    @HoraMiccion,@Via,@ObservacionVia,@Premedicacion,@HoraPremedicacion,@Protesis,@Observaciones,@Imc);
            END";

        const string upsertAlergia = @"
            IF EXISTS (SELECT 1 FROM vt_antecedentes WHERE antecedente_nhcl=@Nhcl AND ISNULL(antecedente_estado,'A')='A')
                UPDATE vt_antecedentes SET antecedente_fecha=GETDATE(), antecedente_iduser=@IdUsuario,
                    antecedente_cliente=@IdCliente, antecedente_descripcion=@Alergias
                WHERE antecedente_nhcl=@Nhcl AND ISNULL(antecedente_estado,'A')='A';
            ELSE
                INSERT INTO vt_antecedentes (antecedente_nhcl,antecedente_fecha,antecedente_iduser,
                    antecedente_cliente,antecedente_estado,antecedente_descripcion)
                VALUES (@Nhcl,GETDATE(),@IdUsuario,@IdCliente,'A',@Alergias);";

        try
        {
            await _db.ExecuteBatchAsync([(upsertChecklist, p), (upsertAlergia, p)]);
            try
            {
                await _db.RegistrarBitacoraAsync($"Checklist preoperatorio guardado Orden {dto.IdOrden}", idUsuario);
            }
            catch
            {
                // La bitacora es no bloqueante para el registro clinico.
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar checklist preoperatorio Orden {IdOrden}", dto.IdOrden);
            return (false, "No se pudo guardar el checklist preoperatorio.");
        }
    }

    private async Task AsegurarTablaMonitorizacionAnestesiaAsync()
    {
        if (_tablaMonitorizacionVerificada) return;
        await _tablaMonitorizacionLock.WaitAsync();
        try
        {
            if (_tablaMonitorizacionVerificada) return;
            const string ddl = @"
            IF OBJECT_ID('dbo.qvt_monitorizacion_anestesia', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.qvt_monitorizacion_anestesia (
                    id INT IDENTITY(1,1) PRIMARY KEY,
                    id_orden INT NOT NULL,
                    id_cirugia INT NOT NULL DEFAULT 0,
                    nhcl INT NOT NULL,
                    procedimiento NVARCHAR(300) NULL,
                    clasificacion_asa VARCHAR(10) NULL,
                    datos_json NVARCHAR(MAX) NOT NULL,
                    id_usuario INT NOT NULL,
                    id_localidad INT NOT NULL DEFAULT 1,
                    fecha_creacion DATETIME NOT NULL DEFAULT GETDATE(),
                    fecha_actualizacion DATETIME NOT NULL DEFAULT GETDATE()
                );
                CREATE UNIQUE INDEX IX_qvt_monitorizacion_anestesia_orden_cirugia ON dbo.qvt_monitorizacion_anestesia (id_orden, id_cirugia);
            END
            ELSE
            BEGIN
                IF COL_LENGTH('dbo.qvt_monitorizacion_anestesia', 'id_cirugia') IS NULL
                    ALTER TABLE dbo.qvt_monitorizacion_anestesia ADD id_cirugia INT NOT NULL CONSTRAINT DF_qvt_mon_anest_id_cirugia DEFAULT (0);
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_qvt_monitorizacion_anestesia_orden' AND object_id = OBJECT_ID('dbo.qvt_monitorizacion_anestesia'))
                    DROP INDEX IX_qvt_monitorizacion_anestesia_orden ON dbo.qvt_monitorizacion_anestesia;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_qvt_monitorizacion_anestesia_orden_cirugia' AND object_id = OBJECT_ID('dbo.qvt_monitorizacion_anestesia'))
                    CREATE UNIQUE INDEX IX_qvt_monitorizacion_anestesia_orden_cirugia ON dbo.qvt_monitorizacion_anestesia (id_orden, id_cirugia);
            END";
            await _db.ExecuteAsync(ddl);
            _tablaMonitorizacionVerificada = true;
        }
        finally
        {
            _tablaMonitorizacionLock.Release();
        }
    }

    public async Task<MonitorizacionAnestesiaDto> ObtenerMonitorizacionAnestesiaAsync(int idOrden, int nhcl, int idCirugia = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        var dto = new MonitorizacionAnestesiaDto { IdOrden = idOrden, IdCirugia = idCirugia, Nhcl = nhcl };
        if (idOrden <= 0) return dto;

        try
        {
            await AsegurarTablaMonitorizacionAnestesiaAsync();
            var row = await _db.QueryFirstOrDefaultAsync<(int Id, string DatosJson, DateTime? FechaActualizacion)?>(
                "SELECT TOP 1 id, datos_json, fecha_actualizacion FROM dbo.qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia ORDER BY id DESC",
                new { IdOrden = idOrden, IdCirugia = idCirugia });

            DateTime? fechaMonActualizacion = null;
            if (row.HasValue && !string.IsNullOrWhiteSpace(row.Value.DatosJson))
            {
                var loaded = System.Text.Json.JsonSerializer.Deserialize<MonitorizacionAnestesiaDto>(row.Value.DatosJson);
                if (loaded != null)
                {
                    loaded.Id = row.Value.Id;
                    loaded.IdOrden = idOrden;
                    loaded.IdCirugia = idCirugia;
                    fechaMonActualizacion = row.Value.FechaActualizacion;
                    if (nhcl > 0) loaded.Nhcl = nhcl;
                    if (loaded.Premedicacion.Count == 0) loaded.Premedicacion = [new(), new(), new()];
                    if (loaded.Induccion.Count == 0) loaded.Induccion = [new(), new()];
                    if (loaded.Fluidos.Count == 0) loaded.Fluidos = [new(), new()];
                    if (loaded.Intervalos.Count == 0) loaded.Intervalos = MonitorizacionAnestesiaDto.CrearIntervalosIniciales();
                    dto = loaded;
                }
            }

            if (nhcl > 0)
            {
                // Herencia bidireccional desde Antecedentes (vt_antecedentes):
                // prioriza el antecedente de Alergias más reciente; si el campo está vacío o el antecedente es más nuevo, lo hereda.
                var antRow = await _db.QueryFirstOrDefaultAsync<(string Descripcion, DateTime Fecha)?>(@"
                    SELECT TOP 1
                        RTRIM(ISNULL(antecedente_descripcion, '')) AS Descripcion,
                        ISNULL(antecedente_fecha, '1900-01-01') AS Fecha
                    FROM vt_antecedentes
                    WHERE antecedente_nhcl = @Nhcl
                      AND ISNULL(antecedente_estado, 'A') = 'A'
                      AND LTRIM(RTRIM(ISNULL(antecedente_descripcion, ''))) <> ''
                    ORDER BY
                        CASE WHEN UPPER(LTRIM(ISNULL(antecedente_descripcion, ''))) LIKE 'ALERG%' THEN 0 ELSE 1 END,
                        antecedente_fecha DESC,
                        antecedente_id DESC", new { Nhcl = nhcl });

                if (antRow is { } ant && !string.IsNullOrWhiteSpace(ant.Descripcion))
                {
                    var textoLimpio = ant.Descripcion.StartsWith("Alergias:", StringComparison.OrdinalIgnoreCase)
                        ? ant.Descripcion[9..].Trim()
                        : ant.Descripcion.Trim();

                    if (string.IsNullOrWhiteSpace(dto.AlergiasReacciones)
                        || (fechaMonActualizacion.HasValue && ant.Fecha > fechaMonActualizacion.Value))
                    {
                        dto.AlergiasReacciones = textoLimpio;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al obtener Monitorización de Operación para Orden {IdOrden} Cirugía {IdCirugia}", idOrden, idCirugia);
        }

        return dto;
    }

    public async Task<(bool Ok, string? Mensaje)> GuardarMonitorizacionAnestesiaAsync(
        MonitorizacionAnestesiaDto dto, int idUsuario, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        try
        {
            await AsegurarTablaMonitorizacionAnestesiaAsync();
            var json = System.Text.Json.JsonSerializer.Serialize(dto);
            var asa = string.IsNullOrWhiteSpace(dto.ClasificacionAsa)
                ? "I"
                : (dto.EsEmergenciaAsa ? $"{dto.ClasificacionAsa}E" : dto.ClasificacionAsa);

            const string sql = @"
                IF EXISTS (SELECT 1 FROM dbo.qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia)
                    UPDATE dbo.qvt_monitorizacion_anestesia
                    SET nhcl = @Nhcl,
                        procedimiento = @Procedimiento,
                        clasificacion_asa = @ClasificacionAsa,
                        datos_json = @DatosJson,
                        id_usuario = @IdUsuario,
                        id_localidad = @IdLocalidad,
                        fecha_actualizacion = GETDATE()
                    WHERE id_orden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia;
                ELSE
                    INSERT INTO dbo.qvt_monitorizacion_anestesia
                        (id_orden, id_cirugia, nhcl, procedimiento, clasificacion_asa, datos_json, id_usuario, id_localidad)
                    VALUES
                        (@IdOrden, @IdCirugia, @Nhcl, @Procedimiento, @ClasificacionAsa, @DatosJson, @IdUsuario, @IdLocalidad);";

            await _db.ExecuteAsync(sql, new
            {
                dto.IdOrden,
                dto.IdCirugia,
                dto.Nhcl,
                Procedimiento = Truncate(dto.Procedimiento, 300),
                ClasificacionAsa = Truncate(asa, 10),
                DatosJson = json,
                IdUsuario = idUsuario,
                IdLocalidad = idLocalidad > 0 ? idLocalidad : 1
            });

            if (!string.IsNullOrWhiteSpace(dto.AlergiasReacciones) && dto.Nhcl > 0)
            {
                try
                {
                    var idCliente = await _db.QueryFirstOrDefaultAsync<int>(
                        "SELECT TOP 1 ISNULL(mas_idcliente, 0) FROM vt_pacientes WHERE mas_nhcl = @Nhcl",
                        new { dto.Nhcl });
                    var textoAlergia = dto.AlergiasReacciones.Trim();
                    var descripcionAnt = textoAlergia.StartsWith("Alergias:", StringComparison.OrdinalIgnoreCase)
                        ? textoAlergia
                        : $"Alergias: {textoAlergia}";

                    // Actualiza solo el antecedente de alergias más reciente (sin sobrescribir otros antecedentes del paciente) o inserta uno nuevo.
                    const string upsertAlergia = @"
                        DECLARE @AntId INT = NULL;
                        SELECT TOP 1 @AntId = antecedente_id
                        FROM vt_antecedentes
                        WHERE antecedente_nhcl = @Nhcl
                          AND ISNULL(antecedente_estado, 'A') = 'A'
                          AND (UPPER(LTRIM(ISNULL(antecedente_descripcion, ''))) LIKE 'ALERG%'
                               OR (ISNULL(@IdOrden, 0) > 0 AND antecedente_orden = @IdOrden))
                        ORDER BY
                            CASE WHEN UPPER(LTRIM(ISNULL(antecedente_descripcion, ''))) LIKE 'ALERG%' THEN 0 ELSE 1 END,
                            antecedente_id DESC;

                        IF @AntId IS NOT NULL
                            UPDATE vt_antecedentes
                            SET antecedente_fecha = GETDATE(),
                                antecedente_iduser = @IdUsuario,
                                antecedente_cliente = @IdCliente,
                                antecedente_descripcion = @Alergias
                            WHERE antecedente_id = @AntId;
                        ELSE
                            INSERT INTO vt_antecedentes
                                (antecedente_nhcl, antecedente_fecha, antecedente_iduser, antecedente_cliente, antecedente_estado, antecedente_descripcion, antecedente_orden)
                            VALUES
                                (@Nhcl, GETDATE(), @IdUsuario, @IdCliente, 'A', @Alergias, @IdOrden);";
                    await _db.ExecuteAsync(upsertAlergia, new
                    {
                        dto.Nhcl,
                        dto.IdOrden,
                        IdUsuario = idUsuario,
                        IdCliente = idCliente,
                        Alergias = Truncate(descripcionAnt, 250)
                    });
                }
                catch { }
            }

            await SincronizarCargoAnestesiaInhalatoriaAsync(dto, idUsuario, idLocalidad);

            try
            {
                await _db.RegistrarBitacoraAsync($"Monitorización de Operación (AVA) guardada Orden {dto.IdOrden}", idUsuario);
            }
            catch { }

            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Monitorización de Operación Orden {IdOrden}", dto.IdOrden);
            return (false, "No se pudo guardar la Hoja de Monitorización de Operación.");
        }
    }

    public async Task<List<ProductoAnestesiaInhalatoriaDto>> ObtenerProductosAnestesiaInhalatoriaAsync()
    {
        if (!_session.IsAuthenticated) return [];
        try
        {
            string sql = $@"
                SELECT CODIGO AS Codigo,
                       ISNULL(NULLIF(LTRIM(RTRIM(CODIGO_PRINCIPAL)), ''), CAST(CODIGO AS VARCHAR(50))) AS CodigoPrincipal,
                       ISNULL(LTRIM(RTRIM(NOMBRE)), '') AS Nombre,
                       CAST(ISNULL(VALOR_UNITARIO, 0) AS decimal(18,2)) AS PrecioUnitario
                FROM VeterinariaFacturacion.dbo.PRODUCTO
                WHERE ISNULL(ESTADO, 1) <> 0
                  AND INVENTARIO = 0
                  AND IDEMPRESA IN ({AlcanceEmpresaClinica.Empresa})
                  AND (TIPOCOMPRAVENA IS NULL OR UPPER(LTRIM(RTRIM(TIPOCOMPRAVENA))) NOT IN ('S', 'SERVICIO'))
                ORDER BY CASE
                    WHEN UPPER(ISNULL(NOMBRE, '')) LIKE '%SEVOFLUR%'
                      OR UPPER(ISNULL(NOMBRE, '')) LIKE '%ISOFLUR%'
                      OR UPPER(ISNULL(NOMBRE, '')) LIKE '%DESFLUR%'
                      OR UPPER(ISNULL(NOMBRE, '')) LIKE '%INHALAT%'
                      OR UPPER(ISNULL(NOMBRE, '')) LIKE '%ANESTES%' THEN 0 ELSE 1 END, NOMBRE;";
            return (await _db.QueryAsync<ProductoAnestesiaInhalatoriaDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo cargar productos de anestesia inhalatoria sin inventario.");
            return [];
        }
    }

    private async Task SincronizarCargoAnestesiaInhalatoriaAsync(MonitorizacionAnestesiaDto dto, int idUsuario, int idLocalidad)
    {
        if (dto.IdOrden <= 0 || dto.Nhcl <= 0)
            return;

        const string moduloAnest = "MonAnestesia-Inh";
        var tagCirugia = dto.IdCirugia > 0 ? $"[CIR:{dto.IdCirugia}]" : string.Empty;
        var indicaciones = dto.IdCirugia > 0
            ? $"{tagCirugia} Uso de anestesia inhalatoria"
            : "Uso de anestesia inhalatoria";

        try
        {
            const string sqlDelete = @"
                DELETE FROM dbo.qvt_productosUtilizados
                WHERE ordenId = @IdOrden
                  AND modulo = @Modulo
                  AND (@TagCirugia = '' OR ISNULL(indicacionesprod, '') LIKE @TagPattern);";

            await _db.ExecuteAsync(sqlDelete, new
            {
                dto.IdOrden,
                Modulo = moduloAnest,
                TagCirugia = tagCirugia,
                TagPattern = $"{tagCirugia}%"
            });

            if (!dto.UsaAnestesiaInhalatoria)
                return;

            var productos = await ObtenerProductosAnestesiaInhalatoriaAsync();
            var prod = (dto.CodigoProductoAnestesia is > 0
                    ? productos.FirstOrDefault(p => p.Codigo == dto.CodigoProductoAnestesia.Value)
                    : null)
                ?? productos.FirstOrDefault();

            if (prod is null)
                return;

            dto.CodigoProductoAnestesia = prod.Codigo;
            dto.NombreProductoAnestesia = prod.Nombre;
            dto.PrecioAnestesiaInhalatoria = prod.PrecioUnitario;

            const string sqlInsert = @"
                INSERT INTO dbo.qvt_productosUtilizados (
                    ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod,
                    cantprod, usuario, localidad, proddescripcion, via, origen, iniciales, funcion,
                    funcionario, estado, modulo, tipo, observaciones
                ) VALUES (
                    @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProd, @PrecioProd, 0, @IndicacionesProd,
                    1, @Usuario, @Localidad, @ProdDescripcion, 'Inhalatoria', 'E', 'AN', 'Anestesiólogo',
                    @Funcionario, 'Vigente', @Modulo, 'M', '[FARMACIA:ENTREGADO] Anestesia inhalatoria (sin inventario)'
                );";

            await _db.ExecuteAsync(sqlInsert, new
            {
                OrdenId = dto.IdOrden,
                dto.Nhcl,
                Hora = DateTime.Now.ToString("HH:mm"),
                Fecha = DateTime.Today,
                CodigoProd = prod.CodigoPrincipal,
                PrecioProd = prod.PrecioUnitario,
                IndicacionesProd = indicaciones,
                Usuario = idUsuario,
                Localidad = idLocalidad > 0 ? idLocalidad : 1,
                ProdDescripcion = Truncate(prod.Nombre, 200),
                Funcionario = Truncate(string.IsNullOrWhiteSpace(dto.Anestesista) ? "Anestesiólogo" : dto.Anestesista, 100),
                Modulo = moduloAnest
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo sincronizar el cargo de anestesia inhalatoria en Orden {IdOrden}", dto.IdOrden);
        }
    }

    public async Task<(DateTime? Inicio, DateTime? Fin, string Etapa)> ObtenerEstadoRecuperacionAsync(int idOrden)
    {
        if (idOrden <= 0) return (null, null, string.Empty);
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var row = await _db.QueryFirstOrDefaultAsync<dynamic>(@"
            SELECT ordenAten_fechaInicioRecuperacion AS Inicio,
                   ordenAten_fechaFinRecuperacion AS Fin,
                   RTRIM(ISNULL(ordenAten_etapa, '')) AS Etapa
            FROM dbo.vt_ordenAtencion
            WHERE ordenAten_id = @IdOrden", new { IdOrden = idOrden });
        if (row is null) return (null, null, string.Empty);
        DateTime? inicio = row.Inicio is DateTime di ? di : null;
        DateTime? fin = row.Fin is DateTime df ? df : null;
        string etapa = Convert.ToString(row.Etapa) ?? string.Empty;
        return (inicio, fin, etapa);
    }

    private async Task AsegurarColumnasTrazabilidadProtocoloAsync()
    {
        await _db.ExecuteAsync(@"
            IF OBJECT_ID('dbo.qvt_Protocolo', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.qvt_Protocolo', 'idUsuarioInicio') IS NULL
                    ALTER TABLE dbo.qvt_Protocolo ADD idUsuarioInicio INT NULL;
                IF COL_LENGTH('dbo.qvt_Protocolo', 'idUsuarioFin') IS NULL
                    ALTER TABLE dbo.qvt_Protocolo ADD idUsuarioFin INT NULL;
                IF COL_LENGTH('dbo.qvt_Protocolo', 'fechaInicioReal') IS NULL
                    ALTER TABLE dbo.qvt_Protocolo ADD fechaInicioReal DATETIME NULL;
                IF COL_LENGTH('dbo.qvt_Protocolo', 'fechaFinReal') IS NULL
                    ALTER TABLE dbo.qvt_Protocolo ADD fechaFinReal DATETIME NULL;
            END");
    }

    public async Task RegistrarInicioCirugiaTrazabilidadAsync(int idOrden, int idCirugia, int idUsuario)
    {
        if (idOrden <= 0 || idUsuario <= 0) return;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        await AsegurarColumnasTrazabilidadProtocoloAsync();

        await _db.ExecuteAsync(@"
            UPDATE dbo.qvt_Protocolo
            SET idUsuarioInicio = COALESCE(idUsuarioInicio, @IdUsuario),
                fechaInicioReal = COALESCE(fechaInicioReal, DATEADD(hour, -5, SYSUTCDATETIME()))
            WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia;

            IF NOT EXISTS (SELECT 1 FROM dbo.vt_vitacora WHERE vit_detalle = CONCAT('Inicio de cirugía Orden #', @IdOrden, ' Cirugía #', @IdCirugia))
                INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                VALUES (CONCAT('Inicio de cirugía Orden #', @IdOrden, ' Cirugía #', @IdCirugia),
                    @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient',
                    (SELECT idEmpresa FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden),
                    (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));",
            new { IdOrden = idOrden, IdCirugia = idCirugia, IdUsuario = idUsuario });
    }

    public async Task RegistrarFinCirugiaTrazabilidadAsync(int idOrden, int idCirugia, int idUsuario)
    {
        if (idOrden <= 0 || idUsuario <= 0) return;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        await AsegurarColumnasTrazabilidadProtocoloAsync();

        await _db.ExecuteAsync(@"
            DECLARE @Ahora DATETIME = DATEADD(hour, -5, SYSUTCDATETIME());
            UPDATE dbo.qvt_Protocolo
            SET idUsuarioFin = @IdUsuario,
                fechaFinReal = @Ahora,
                duracionMinutos = CASE
                    WHEN fechaInicioReal IS NOT NULL AND @Ahora >= fechaInicioReal
                        THEN DATEDIFF(minute, fechaInicioReal, @Ahora)
                    ELSE duracionMinutos
                END
            WHERE idOrden = @IdOrden AND ISNULL(id_cirugia, 0) = @IdCirugia;

            INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
            VALUES (CONCAT('Fin de cirugía Orden #', @IdOrden, ' Cirugía #', @IdCirugia),
                @IdUsuario, @Ahora, '127.0.0.1', 'BlazorClient',
                (SELECT idEmpresa FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden),
                (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));",
            new { IdOrden = idOrden, IdCirugia = idCirugia, IdUsuario = idUsuario });
    }

    public async Task<(bool Exito, string Mensaje)> IniciarRecuperacionAsync(int idOrden, int idUsuario = 0)
    {
        if (idOrden <= 0) return (false, "Orden inválida.");
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var actualizado = await _db.ExecuteAsync(@"
            UPDATE dbo.vt_ordenAtencion
            SET ordenAten_etapa = 'Recuperacion',
                ordenAten_fechaInicioRecuperacion = COALESCE(ordenAten_fechaInicioRecuperacion, DATEADD(hour, -5, SYSUTCDATETIME())),
                ordenAten_fechaFinRecuperacion = NULL
            WHERE ordenAten_id = @IdOrden
              AND ISNULL(ordenAten_estado, 'A') <> 'I'", new { IdOrden = idOrden });
        if (actualizado <= 0) return (false, "No se pudo actualizar el estado de recuperación.");
        var userLog = idUsuario > 0 ? idUsuario : _session.IdUser;
        await _db.RegistrarBitacoraAsync($"Inicio de recuperación Orden #{idOrden}", userLog);
        _notificacionHub?.NotificarCambio();
        return (true, "Paciente marcado en estado Recuperación.");
    }

    public async Task<(bool Exito, string Mensaje)> FinalizarRecuperacionAsync(int idOrden, string destino = "Hospitalizacion", int idUsuario = 0)
    {
        if (idOrden <= 0) return (false, "Orden inválida.");
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var nuevaEtapa = string.Equals(destino, "Alta", StringComparison.OrdinalIgnoreCase)
            ? "Pre-alta"
            : "Hospitalizacion";
        var actualizado = await _db.ExecuteAsync(@"
            UPDATE dbo.vt_ordenAtencion
            SET ordenAten_etapa = @NuevaEtapa,
                ordenAten_fechaInicioRecuperacion = COALESCE(ordenAten_fechaInicioRecuperacion, DATEADD(hour, -5, SYSUTCDATETIME())),
                ordenAten_fechaFinRecuperacion = DATEADD(hour, -5, SYSUTCDATETIME())
            WHERE ordenAten_id = @IdOrden
              AND ISNULL(ordenAten_estado, 'A') <> 'I'", new { IdOrden = idOrden, NuevaEtapa = nuevaEtapa });
        if (actualizado <= 0) return (false, "No se pudo finalizar el estado de recuperación.");
        var userLog = idUsuario > 0 ? idUsuario : _session.IdUser;
        var etiquetaDestino = nuevaEtapa == "Pre-alta" ? "Alta / Egreso" : "Hospitalización 24h";
        await _db.RegistrarBitacoraAsync($"Salida de recuperación Orden #{idOrden} hacia {etiquetaDestino}", userLog);
        _notificacionHub?.NotificarCambio();
        return (true, $"Paciente retirado de Recuperación y enviado a {etiquetaDestino}.");
    }

    private static string NormalizarHora(string? hora)
    {
        return TimeSpan.TryParse(hora, out var valor)
            ? valor.ToString(@"hh\:mm\:ss")
            : DateTime.Now.ToString("HH:mm:ss");
    }
}
