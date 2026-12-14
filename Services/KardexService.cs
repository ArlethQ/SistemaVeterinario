using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IKardexService
{
    Task<List<OrdenActivaResumenDto>> ObtenerOrdenesActivasAsync(string? filtro = null, int top = 40);
    Task<List<OrdenActivaResumenDto>> ObtenerOrdenesPendientesAtencionAsync(string? filtro = null, int? idLocalidad = null);
    Task<List<OrdenActivaResumenDto>> ObtenerOrdenesHospitalizacionCirugiaAsync(string? filtro = null, int top = 60, string? modalidad = null);
    Task<bool> OrdenEsSoloLecturaHospitalizacionAsync(int idOrden);
    void InvalidarCacheOrdenesActivas();
    Task<PacienteHeaderDto?> ObtenerCabeceraPacienteAsync(int ordenId, int nhcl);
    Task<PacienteHeaderDto?> ObtenerEncabezadoPacienteAsync(int ordenId, int nhcl) => ObtenerCabeceraPacienteAsync(ordenId, nhcl);
    Task<List<ViaAdministracionDto>> ObtenerViasAdministracionAsync();
    Task<List<FuncionarioDto>> ObtenerFuncionariosEnfermeriaAsync();
    Task<List<FuncionarioDto>> ObtenerProfesionalesQuirurgicosAsync();
    Task<List<FuncionEnfermeriaDto>> ObtenerFuncionesEnfermeriaAsync();
    Task<List<ProductoUtilizadoDto>> ObtenerProductosUtilizadosAsync(int ordenId, string modulo = "EnCirugia");
    Task<(bool Exito, string Mensaje)> RegistrarAdministracionMedicamentoAsync(
        int ordenId, int nhcl, KardexRegistroInputModel input, int idUsuarioSesion, int idLocalidad, string modulo = "EnCirugia");
    Task<(bool Exito, string Mensaje)> EliminarAdministracionMedicamentoAsync(int idRegistro, string codigoProd, int ordenId);
    Task<List<KardexSabanaItemDto>> ConstruirSabanaKardex5DiasAsync(int ordenId, int nhcl, DateTime? fechaInicioFiltro = null, string modulo = "EnCirugia");
}

public class KardexService : IKardexService
{
    private readonly ISqlDataService _sql;
    private readonly IInventarioService _inventarioService;
    private readonly IFarmaciaService? _farmaciaService;
    private readonly ILogger<KardexService> _logger;


    private readonly SessionStateService _session;

    public KardexService(ISqlDataService sql, IInventarioService inventarioService, ILogger<KardexService> logger, SessionStateService session, IFarmaciaService? farmaciaService = null)
    {
        _session = session;
        _sql = sql;
        _inventarioService = inventarioService;
        _logger = logger;
        _farmaciaService = farmaciaService;
    }

    public async Task<List<OrdenActivaResumenDto>> ObtenerOrdenesActivasAsync(string? filtro = null, int top = 40)
    {
        bool sinFiltro = string.IsNullOrWhiteSpace(filtro);
        if (!_session.IsAuthenticated) return [];

        try
        {
            string whereClause = sinFiltro
                ? ""
                : "AND (p.mas_nombre LIKE @Filtro OR c.pa_apellidos LIKE @Filtro OR c.pa_nombres LIKE @Filtro OR CAST(o.ordenAten_folioEmpresa AS VARCHAR(20)) LIKE @Filtro OR CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE @Filtro)";

            string sql = $@"
                SELECT TOP ({top})
                    o.ordenAten_id AS OrdenAtencionId,
                    p.mas_nhcl AS Nhcl,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(e.especie_descripcion, 'No Definida')) AS Especie,
                    CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra'
                         WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho'
                         ELSE RTRIM(ISNULL(p.mas_sexo, 'Indefinido')) END AS Sexo,
                    RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                    ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                    CAST(ISNULL(o.ordenAten_triajeMedico,0) AS BIT) AS TriajeMedico,
                    CAST(ISNULL(o.ordenAten_esProcedimiento,0) AS BIT) AS EsProcedimiento,
                    o.ordenAten_idEnfermero AS IdEnfermero,
                    CASE WHEN ISNULL(o.ordenAten_esProcedimiento,0) = 1 THEN 'Procedimiento' ELSE RTRIM(ISNULL(esp.es_descripcion, '')) END AS Especialidad,
                    COALESCE(
                        TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                        o.ordenAten_fecha,
                        GETDATE()
                    ) AS FechaOrden,
                    RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                    RTRIM(ISNULL(o.ordenAten_etapa, 'Consulta')) AS Etapa
                FROM vt_ordenAtencion o
                INNER JOIN vt_pacientes p ON o.ordenAten_nhcl = p.mas_nhcl
                INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
                LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN vt_especialidades esp ON o.ordenAten_esp_numero = esp.es_id
                WHERE EXISTS (
                    SELECT 1 FROM dbo.vt_localidades l
                    JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Actor AND actor.user_estado = 'A'
                    WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = actor.idEmpresa
                ) {whereClause}
                ORDER BY o.ordenAten_id DESC";

            var lista = (await _sql.QueryAsync<OrdenActivaResumenDto>(sql, new { Filtro = $"%{filtro?.Trim()}%", Actor = _session.IdUser })).ToList();

            return lista;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando las órdenes activas en SQL Server.");
            throw;
        }
    }

    public async Task<List<OrdenActivaResumenDto>> ObtenerOrdenesPendientesAtencionAsync(string? filtro = null, int? idLocalidad = null)
    {
        if (!_session.IsAuthenticated) return [];
        bool sinFiltro = string.IsNullOrWhiteSpace(filtro);
        try
        {
            string whereFiltro = sinFiltro
                ? ""
                : "AND (p.mas_nombre LIKE @Filtro OR c.pa_apellidos LIKE @Filtro OR c.pa_nombres LIKE @Filtro OR CAST(o.ordenAten_folioEmpresa AS VARCHAR(20)) LIKE @Filtro OR CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE @Filtro)";

            string sql = $@"
                SELECT
                    o.ordenAten_id AS OrdenAtencionId,
                    p.mas_nhcl AS Nhcl,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(e.especie_descripcion, 'No Definida')) AS Especie,
                    CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra'
                         WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho'
                         ELSE RTRIM(ISNULL(p.mas_sexo, 'Indefinido')) END AS Sexo,
                    RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                    ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                    CAST(ISNULL(o.ordenAten_triajeMedico,0) AS BIT) AS TriajeMedico,
                    CAST(ISNULL(o.ordenAten_esProcedimiento,0) AS BIT) AS EsProcedimiento,
                    o.ordenAten_idEnfermero AS IdEnfermero,
                    CASE WHEN ISNULL(o.ordenAten_esProcedimiento,0) = 1 THEN 'Procedimiento' ELSE RTRIM(ISNULL(esp.es_descripcion, '')) END AS Especialidad,
                    COALESCE(
                        TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                        o.ordenAten_fecha,
                        GETDATE()
                    ) AS FechaOrden,
                    RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                    RTRIM(ISNULL(o.ordenAten_etapa, 'Consulta')) AS Etapa
                FROM vt_ordenAtencion o WITH (NOLOCK)
                INNER JOIN vt_pacientes p WITH (NOLOCK) ON o.ordenAten_nhcl = p.mas_nhcl
                INNER JOIN vt_clientes c WITH (NOLOCK) ON p.mas_idcliente = c.pa_codigo
                LEFT JOIN vt_especie e WITH (NOLOCK) ON p.mas_especie = e.especie_id
                LEFT JOIN vt_usuarios u WITH (NOLOCK) ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN vt_especialidades esp WITH (NOLOCK) ON o.ordenAten_esp_numero = esp.es_id
                WHERE RTRIM(ISNULL(o.ordenAten_estado, 'A')) IN ('A', 'E')
                  AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR o.ordenAten_idlocalidad = @IdLocalidad)
                  AND EXISTS (
                      SELECT 1 FROM dbo.vt_localidades l
                      JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Actor AND actor.user_estado = 'A'
                      WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = actor.idEmpresa
                  ) {whereFiltro}
                ORDER BY o.ordenAten_id ASC";

            return (await _sql.QueryAsync<OrdenActivaResumenDto>(sql, new
            {
                Filtro = $"%{filtro?.Trim()}%",
                IdLocalidad = idLocalidad,
                Actor = _session.IdUser
            })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al consultar órdenes pendientes de atención en KardexService");
            return new List<OrdenActivaResumenDto>();
        }
    }

    public async Task<List<OrdenActivaResumenDto>> ObtenerOrdenesHospitalizacionCirugiaAsync(string? filtro = null, int top = 60, string? modalidad = null)
    {
        bool sinFiltro = string.IsNullOrWhiteSpace(filtro);
        if (!_session.IsAuthenticated) return [];

        try
        {
            string whereClause = sinFiltro
                ? ""
                : "AND (p.mas_nombre LIKE @Filtro OR c.pa_apellidos LIKE @Filtro OR c.pa_nombres LIKE @Filtro OR CAST(o.ordenAten_folioEmpresa AS VARCHAR(20)) LIKE @Filtro OR CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE @Filtro)";

            string modalidadNorm = (modalidad ?? string.Empty).Trim().ToUpperInvariant();
            string reqHospExpr = "CAST(COALESCE(ing.reqHospitalizacionOverride, CAST(ISNULL(fm.med_requiereHospitalizacion, 0) AS BIT), 0) AS BIT)";
            string reqCirExpr = """
                CAST(COALESCE(
                    ing.reqCirugiaOverride,
                    CASE WHEN fm.sec IS NOT NULL
                         THEN CAST(CASE WHEN UPPER(RTRIM(ISNULL(fm.med_pregunta, 'N'))) = 'S' THEN 1 ELSE 0 END AS BIT)
                         ELSE NULL END,
                    CASE WHEN fm.sec IS NULL
                              AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                                   OR ISNULL(o.ordenAten_Despacho, 0) = 4
                                   OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                                   OR (OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL
                                       AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NOT NULL
                                       AND EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')))
                         THEN 1 ELSE 0 END
                ) AS BIT)
                """;

            string modalidadWhere = modalidadNorm switch
            {
                "HOSPITALIZACION" => $"AND {reqHospExpr} = 1",
                "CIRUGIA" => $"AND {reqCirExpr} = 1",
                _ => ""
            };

            string sql = $@"
                SELECT TOP ({top})
                    o.ordenAten_id AS OrdenAtencionId,
                    p.mas_nhcl AS Nhcl,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(e.especie_descripcion, 'No Definida')) AS Especie,
                    CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra'
                         WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho'
                         ELSE RTRIM(ISNULL(p.mas_sexo, 'Indefinido')) END AS Sexo,
                    RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                    ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                    CAST(ISNULL(o.ordenAten_triajeMedico,0) AS BIT) AS TriajeMedico,
                    CAST(ISNULL(o.ordenAten_esProcedimiento,0) AS BIT) AS EsProcedimiento,
                    o.ordenAten_idEnfermero AS IdEnfermero,
                    CASE WHEN ISNULL(o.ordenAten_esProcedimiento,0) = 1 THEN 'Procedimiento' ELSE RTRIM(ISNULL(esp.es_descripcion, '')) END AS Especialidad,
                    COALESCE(
                        TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                        o.ordenAten_fecha,
                        GETDATE()
                    ) AS FechaOrden,
                    RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                    RTRIM(ISNULL(o.ordenAten_etapa, 'Consulta')) AS Etapa,
                    CAST(CASE
                        WHEN ing.id IS NOT NULL AND ing.estado = 'A'
                         AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
                         AND ISNULL(o.cierrehospi, 'N') <> 'S'
                         AND NOT (ISNULL(o.ordenaten_factura, 'N') = 'S' AND ISNULL(o.ordenaten_numfacBC, '') NOT LIKE 'PROF-%')
                        THEN 1 ELSE 0 END AS BIT) AS EnHospitalizacionActiva,
                    CAST(CASE
                        WHEN ing.id IS NOT NULL AND ing.estado = 'A'
                         AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
                         AND ISNULL(o.cierrehospi, 'N') <> 'S'
                         AND NOT (ISNULL(o.ordenaten_factura, 'N') = 'S' AND ISNULL(o.ordenaten_numfacBC, '') NOT LIKE 'PROF-%')
                        THEN 0 ELSE 1 END AS BIT) AS EsAltaOCerrada
                FROM dbo.vt_ordenAtencion o
                INNER JOIN dbo.vt_pacientes p ON o.ordenAten_nhcl = p.mas_nhcl
                INNER JOIN dbo.vt_clientes c ON p.mas_idcliente = c.pa_codigo
                LEFT JOIN dbo.vt_especie e ON p.mas_especie = e.especie_id
                LEFT JOIN dbo.vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN dbo.vt_especialidades esp ON o.ordenAten_esp_numero = esp.es_id
                OUTER APPLY (
                    SELECT TOP (1) i.id, i.estado, i.reqHospitalizacionOverride, i.reqCirugiaOverride
                    FROM dbo.hvt_ingresoHospitalizacion i
                    WHERE i.idOrden = o.ordenAten_id
                    ORDER BY CASE WHEN i.estado = 'A' THEN 0 ELSE 1 END, i.id DESC
                ) ing
                OUTER APPLY (
                    SELECT TOP (1) fmTop.sec, fmTop.med_requiereHospitalizacion, fmTop.med_pregunta
                    FROM dbo.vt_fichamedica fmTop
                    WHERE fmTop.med_orden = o.ordenAten_id
                    ORDER BY fmTop.sec DESC
                ) fm
                WHERE EXISTS (
                    SELECT 1 FROM dbo.vt_localidades l
                    JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @Actor AND actor.user_estado = 'A'
                    WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = actor.idEmpresa
                )
                  AND (@Localidad <= 0 OR o.ordenAten_idlocalidad = @Localidad)
                  AND (ing.id IS NOT NULL OR ISNULL(o.cierrehospi, 'N') = 'S')
                  {modalidadWhere}
                  {whereClause}
                ORDER BY
                    CASE
                        WHEN ing.id IS NOT NULL AND ing.estado = 'A'
                         AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
                         AND ISNULL(o.cierrehospi, 'N') <> 'S'
                         AND NOT (ISNULL(o.ordenaten_factura, 'N') = 'S' AND ISNULL(o.ordenaten_numfacBC, '') NOT LIKE 'PROF-%')
                        THEN 0 ELSE 1 END,
                    o.ordenAten_id DESC";

            return (await _sql.QueryAsync<OrdenActivaResumenDto>(sql, new
            {
                Filtro = $"%{filtro?.Trim()}%",
                Actor = _session.IdUser,
                Localidad = _session.Localidad
            })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando las órdenes de hospitalización y cirugía.");
            throw;
        }
    }

    public async Task<bool> OrdenEsSoloLecturaHospitalizacionAsync(int idOrden)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return false;
        try
        {
            await AlcanceEmpresaClinica.ExigirOrdenAsync(_sql, _session, idOrden);
            const string sql = @"
                SELECT CAST(CASE
                    WHEN EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion ingA WHERE ingA.idOrden = o.ordenAten_id AND ingA.estado = 'A')
                     AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
                     AND ISNULL(o.cierrehospi, 'N') <> 'S'
                     AND NOT (ISNULL(o.ordenaten_factura, 'N') = 'S' AND ISNULL(o.ordenaten_numfacBC, '') NOT LIKE 'PROF-%')
                    THEN 0 ELSE 1 END AS BIT)
                FROM dbo.vt_ordenAtencion o
                WHERE o.ordenAten_id = @IdOrden";

            return await _sql.ExecuteScalarAsync<bool>(sql, new { IdOrden = idOrden });
        }
        catch
        {
            return false;
        }
    }

    public void InvalidarCacheOrdenesActivas()
    {

    }

    public async Task<PacienteHeaderDto?> ObtenerCabeceraPacienteAsync(int ordenId, int nhcl)
    {
        if (ordenId <= 0 && nhcl <= 0)
        {
            var activas = await ObtenerOrdenesActivasAsync();
            if (activas.Count > 0)
            {
                ordenId = activas[0].OrdenAtencionId;
                nhcl = activas[0].Nhcl;
            }
        }

        if (!_session.IsAuthenticated) return null;

        try
        {
            const string sql = @"
                SELECT TOP 1
                    ISNULL(p.mas_nhcl, ISNULL(o.ordenAten_nhcl, @Nhcl)) AS Nhcl,
                    ISNULL(o.ordenAten_id, @OrdenId) AS OrdenAtencionId,
                    RTRIM(ISNULL(NULLIF(p.mas_nombre, ''), ISNULL(NULLIF(o.ordenAten_nombre, ''), 'PACIENTE'))) AS PacienteNombre,
                    CASE 
                        WHEN c.pa_nombres IS NOT NULL OR c.pa_apellidos IS NOT NULL 
                            THEN RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, ''))
                        ELSE 'Cliente #' + CAST(ISNULL(o.ordenAten_idcliente, ISNULL(p.mas_idcliente, 0)) AS VARCHAR(20))
                    END AS ClienteNombre,
                    RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), ISNULL(c.pa_telefono, ''))) AS ClienteTelefono,
                    RTRIM(ISNULL(tutor.pa_email, '')) AS ClienteEmail,
                    COALESCE(NULLIF(RTRIM(empresa.nombre), ''), NULLIF(RTRIM(sede.loc_nom_empresa), ''), '') AS EmpresaEmisora,
                    RTRIM(ISNULL(sede.loc_descripcion, '')) AS SucursalEmisora,
                    RTRIM(ISNULL(sede.loc_telefono, '')) AS TelefonoEmisor,
                    RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                    ISNULL(c.pa_codigo, ISNULL(o.ordenAten_idcliente, 0)) AS ClienteCodigo,
                    CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra'
                         WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho'
                         ELSE RTRIM(ISNULL(p.mas_sexo, 'Indefinido')) END AS Sexo,
                    RTRIM(ISNULL(e.especie_descripcion, 'Canino')) AS Especie,
                    RTRIM(ISNULL(r.des_raza, 'Mestizo')) AS Raza,
                    CASE WHEN RTRIM(ISNULL(p.mas_origen, 'M')) = 'M' THEN 'Doméstico' ELSE 'Silvestre' END AS Origen,
                    p.mas_fechanace AS FechaNacimiento,
                    RTRIM(ISNULL(u.user_nombre, 'Médico de Turno')) AS MedicoResponsable,
                    RTRIM(ISNULL(u.user_cedula, '')) AS MedicoCedula,
                    RTRIM(ISNULL(esp_m.es_descripcion, '')) AS MedicoEspecialidad,
                    RTRIM(ISNULL(NULLIF(LTRIM(RTRIM(u.user_celular)), ''), ISNULL(u.user_convensional, ''))) AS MedicoTelefono,
                    RTRIM(ISNULL(u.user_email, '')) AS MedicoEmail,
                    RTRIM(ISNULL(CONVERT(nvarchar(500), u.user_observaciones), '')) AS MedicoObservaciones,
                    RTRIM(ISNULL(o.cierre, 'N')) AS Cierre,
                    CAST(CASE WHEN ISNULL(p.fallecido, 'False') = 'True' OR ISNULL(p.fallecido, '0') = '1' THEN 1 ELSE 0 END AS BIT) AS Fallecido,
                    p.fechafallecido AS FechaFallecido,
                    p.motivofallece AS MotivoFallece
                FROM vt_pacientes p
                LEFT JOIN vt_ordenAtencion o ON p.mas_nhcl = o.ordenAten_nhcl AND (@OrdenId <= 0 OR o.ordenAten_id = @OrdenId)
                LEFT JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo OR o.ordenAten_idcliente = c.pa_codigo
                LEFT JOIN vt_clientes tutor ON tutor.pa_codigo = p.mas_idcliente
                    AND tutor.idEmpresa = (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @Actor)
                LEFT JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                LEFT JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = sede.idEmpresa
                LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
                LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN vt_especialidades esp_m ON u.user_esp_numero = esp_m.es_id
                WHERE ((@OrdenId > 0 AND o.ordenAten_id = @OrdenId)
                   OR (@OrdenId <= 0 AND @Nhcl > 0 AND p.mas_nhcl = @Nhcl))
                  AND EXISTS (
                    SELECT 1 FROM dbo.vt_usuarioContexto actor
                    WHERE actor.user_numero = @Actor AND actor.user_estado = 'A'
                      AND ((o.ordenAten_id IS NULL AND c.idEmpresa = actor.idEmpresa)
                           OR EXISTS (SELECT 1 FROM dbo.vt_localidades l
                               WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = actor.idEmpresa))
                  )
                ORDER BY ISNULL(o.ordenAten_id, 0) DESC";

            var header = await _sql.QueryFirstOrDefaultAsync<PacienteHeaderDto>(sql, new { OrdenId = ordenId, Nhcl = nhcl, Actor = _session.IdUser });
            if (header is not null)
            {
                var (anios, meses) = _sql.CalcularEdad(header.FechaNacimiento);
                header.EdadAnios = anios;
                header.EdadMeses = meses;
                return header;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en ObtenerCabeceraPacienteAsync Orden={OrdenId} NHCL={Nhcl}", ordenId, nhcl);
            throw;
        }
        return null;
    }

    public async Task<List<ViaAdministracionDto>> ObtenerViasAdministracionAsync()
    {

        try
        {
            if (!_session.IsAuthenticated) return [];
            var sql = $"SELECT id AS Id, RTRIM(via) AS Via FROM qvt_via WHERE estado = 'A' AND (idEmpresa IS NULL OR idEmpresa IN ({AlcanceEmpresaClinica.Empresa})) ORDER BY via";
            var lista = (await _sql.QueryAsync<ViaAdministracionDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
            if (lista.Count > 0)
            {
                return lista;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron consultar las vías de administración.");
            throw;
        }

        return [];
    }

    public async Task<List<FuncionarioDto>> ObtenerProfesionalesQuirurgicosAsync()
    {
        if (!_session.IsAuthenticated) return [];

        var sql = $"""
            SELECT user_numero AS UserNumero, RTRIM(user_nombre) AS UserNombre,
                   CAST(CASE WHEN user_tipouser_numero = 2 AND user_tipomedico = 'E' THEN 1 ELSE 0 END AS BIT) AS EsExterno
            FROM vt_usuarios
            WHERE user_tipouser_numero IN (2, 3) AND user_estado = 'A'
              AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            ORDER BY user_nombre
            """;
        return (await _sql.QueryAsync<FuncionarioDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
    }

    public async Task<List<FuncionarioDto>> ObtenerFuncionariosEnfermeriaAsync()
    {
        if (!_session.IsAuthenticated) return [];

        try
        {
            var sql = $"""
                SELECT 
                    user_numero AS UserNumero,
                    RTRIM(user_nombre) AS UserNombre,
                    RTRIM(user_iniciales) AS UserIniciales
                FROM vt_usuarios
                WHERE user_tipouser_numero IN (2, 3)
                  AND user_estado = 'A'
                  AND user_iniciales IS NOT NULL
                  AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                ORDER BY user_nombre
                """;
            return (await _sql.QueryAsync<FuncionarioDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo consultar el personal de enfermería.");
            throw;
        }
    }

    public async Task<List<FuncionEnfermeriaDto>> ObtenerFuncionesEnfermeriaAsync()
    {

        try
        {
            if (!_session.IsAuthenticated) return [];
            var sql = $@"
                SELECT 
                    tipuser_numero AS TipUserNumero,
                    RTRIM(tipuser_descripcion) AS TipUserDescripcion
                FROM vt_tipos_usuarios
                WHERE tip_enfermeria = 'S' AND ISNULL(tipuser_estado, 'A') = 'A'
                  AND (idEmpresa IN ({AlcanceEmpresaClinica.Empresa}) OR (idEmpresa IS NULL AND
                       (tipuser_numero IN (1, 2, 4, 11, 12) OR UPPER(tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(tipuser_descripcion) LIKE '%ENFERMER%' OR 1000001 IN ({AlcanceEmpresaClinica.Empresa}))))
                ORDER BY tipuser_descripcion";
            var lista = (await _sql.QueryAsync<FuncionEnfermeriaDto>(sql, new { UsuarioEmpresa = _session.IdUser })).ToList();
            if (lista.Count > 0)
            {
                return lista;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron consultar las funciones de enfermería.");
            throw;
        }

        return [];
    }

    public async Task<List<ProductoUtilizadoDto>> ObtenerProductosUtilizadosAsync(int ordenId, string modulo = "EnCirugia")
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_sql, _session, ordenId);
        try
        {
            const string sql = @"
                SELECT 
                    id AS Id,
                    ordenId AS Orden,
                    ISNULL(nhcl, 0) AS Nhcl,
                    RTRIM(CONVERT(VARCHAR(50), ISNULL(codigoprod, ''))) AS Codigo,
                    RTRIM(ISNULL(proddescripcion, '')) AS Producto,
                    CAST(ISNULL(cantprod, 0) AS DECIMAL(18,2)) AS Cantidad,
                    CAST(ISNULL(precioprod, 0) AS DECIMAL(18,2)) AS Precio,
                    RTRIM(ISNULL(indicacionesprod, '')) AS Indicaciones,
                    RTRIM(ISNULL(via, '')) AS Via,
                    CONVERT(VARCHAR(10), fecha, 120) AS Fecha,
                    ISNULL(fecha, GETDATE()) AS FechaRaw,
                    RTRIM(ISNULL(hora, '')) AS Hora,
                    RTRIM(ISNULL(iniciales, '')) AS Iniciales,
                    RTRIM(ISNULL(funcion, '')) AS Funcion,
                    RTRIM(ISNULL(funcionario, '')) AS Funcionario,
                    'FARMA-HDEV' AS Bodega
                FROM qvt_productosUtilizados
                WHERE ordenId = @OrdenId AND (modulo = @Modulo OR modulo = 'EnfermeriaIng' OR @Modulo = '' OR @Modulo IS NULL)
                ORDER BY fecha DESC, hora DESC, proddescripcion";

            return (await _sql.QueryAsync<ProductoUtilizadoDto>(sql, new { OrdenId = ordenId, Modulo = modulo })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en ObtenerProductosUtilizadosAsync de la orden {OrdenId}", ordenId);
            throw;
        }
    }

    public async Task<(bool Exito, string Mensaje)> RegistrarAdministracionMedicamentoAsync(
        int ordenId, int nhcl, KardexRegistroInputModel input, int idUsuarioSesion, int idLocalidad, string modulo = "EnCirugia")
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_sql, _session, ordenId, nhcl);
        if (input.CantProd <= 0)
            return (false, "La cantidad debe ser mayor a 0.");

        if (input.StockDisponible > 0 && input.CantProd > input.StockDisponible)
            return (false, $"La cantidad no debe superar el stock disponible ({input.StockDisponible:N2} uds).");

        if (ordenId <= 0 || nhcl <= 0 || idUsuarioSesion != _session.IdUser || input.FuncionarioId <= 0 ||
            string.IsNullOrWhiteSpace(input.CodigoProd) || string.IsNullOrWhiteSpace(input.ProdDescripcion) ||
            string.IsNullOrWhiteSpace(input.IndicacionesProd) || string.IsNullOrWhiteSpace(input.Via))
            return (false, "Faltan datos reales de la orden, el producto o el responsable.");

        if (string.IsNullOrWhiteSpace(input.CodigoProd) && string.IsNullOrWhiteSpace(input.IdDinamics))
            return (false, "Seleccione un producto valido del catalogo.");

        string horaStr = input.Hora.ToString("HH:mm");

        try
        {
            var func = await _sql.QueryFirstOrDefaultAsync<FuncionarioDto>(
                $"""
                SELECT user_numero AS UserNumero, RTRIM(user_nombre) AS UserNombre,
                       RTRIM(ISNULL(user_iniciales, 'HV')) AS UserIniciales
                FROM dbo.vt_usuarios
                WHERE user_numero = @Id AND user_estado = 'A' AND user_tipouser_numero IN (2, 3)
                  AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa});
                """, new { Id = input.FuncionarioId, UsuarioEmpresa = _session.IdUser });

            if (func is null)
                return (false, "El funcionario responsable no está disponible para esta empresa.");

            string iniciales = func.UserIniciales;
            string nombreFuncionario = func.UserNombre;

            const string insertSql = @"
                INSERT INTO qvt_productosUtilizados (
                    ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod,
                    cantprod, usuario, localidad, proddescripcion, via, origen, iniciales, funcion,
                    funcionario, estado, grupo, modulo, tipo
                ) VALUES (
                    @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProd, @PrecioProd, 0, @IndicacionesProd,
                    @CantProd, @Usuario, @Localidad, @ProdDescripcion, @Via, 'E', @Iniciales, @Funcion,
                    @Funcionario, 'Vigente', 1, @Modulo, 'M'
                );";

            int? idCreado = await _sql.ExecuteScalarAsync<int?>(FarmaciaService.GuardarSalidaClinica(insertSql, "QUI"), new
            {
                OrdenId = ordenId,
                Nhcl = nhcl,
                Hora = horaStr,
                Fecha = input.Fecha.Date,
                CodigoProd = !string.IsNullOrWhiteSpace(input.CodigoProd) ? input.CodigoProd.Trim() : (input.IdDinamics ?? "0"),
                PrecioProd = input.PrecioProd,
                IndicacionesProd = input.IndicacionesProd.Trim(),
                CantProd = input.CantProd,
                Usuario = idUsuarioSesion,
                Localidad = idLocalidad,
                ProdDescripcion = input.ProdDescripcion.Trim(),
                Via = input.Via.Trim(),
                Iniciales = iniciales,
                Funcion = input.Funcion.Trim(),
                Funcionario = nombreFuncionario,
                Modulo = modulo
            });

            if (idCreado > 0)
            {
                _inventarioService.InvalidarCacheCatalogo();
                return (true, "Administración registrada y producto descargado del inventario.");
            }

            return (false, "No se pudo descargar el producto. Verifique el stock libre de la sucursal.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al registrar medicamento en Kardex para la orden {OrdenId}", ordenId);
        }

        return (false, "No se pudo guardar la administración del medicamento en la base de datos.");
    }

    public async Task<(bool Exito, string Mensaje)> EliminarAdministracionMedicamentoAsync(int idRegistro, string codigoProd, int ordenId)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_sql, _session, ordenId);
        try
        {
            if (_farmaciaService is not null)
            {
                var okRev = await _farmaciaService.RevertirSalidaClinicaDirectaAsync(
                    "QUI", idRegistro, ordenId, 0, _session.IdUser, "Eliminación de registro en Kardex de Enfermería");
                if (okRev)
                {
                    return (true, "Registro eliminado y unidades reintegradas al inventario.");
                }
            }

            const string deleteSql = "DELETE FROM qvt_productosUtilizados WHERE id = @Id AND ordenId = @OrdenId AND ISNULL(observaciones, '') NOT LIKE '%[[]FARMACIA:ENTREGADO]%'";
            int res = await _sql.ExecuteAsync(deleteSql, new { Id = idRegistro, OrdenId = ordenId });
            if (res > 0)
            {
                await _inventarioService.EliminarReservaStockAsync(codigoProd, ordenId, idRegistro, "QUI");
                return (true, "Registro eliminado y reserva de stock liberada con éxito.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error eliminando el registro de Kardex {IdRegistro}", idRegistro);
        }

        return (false, "No se pudo eliminar el registro del Kardex (verifique que la orden no esté facturada).");
    }

    public async Task<List<KardexSabanaItemDto>> ConstruirSabanaKardex5DiasAsync(
        int ordenId, int nhcl, DateTime? fechaInicioFiltro = null, string modulo = "EnCirugia")
    {
        var sabana = new List<KardexSabanaItemDto>();
        var registros = await ObtenerProductosUtilizadosAsync(ordenId, modulo);
        if (registros.Count == 0)
            return sabana;

        DateTime minFecha = registros.Min(r => r.FechaRaw.Date);
        if (fechaInicioFiltro.HasValue && fechaInicioFiltro.Value.Date > minFecha)
        {
            minFecha = fechaInicioFiltro.Value.Date;
        }

        var fechas5Dias = Enumerable.Range(0, 5).Select(d => minFecha.AddDays(d)).ToList();

        // Agrupar medicamentos únicos dentro del rango de 5 días como lo hace CargaLista + CargaSiguientesDias
        var medicamentosUnicos = registros
            .Where(r => r.FechaRaw.Date >= minFecha && r.FechaRaw.Date <= minFecha.AddDays(5))
            .GroupBy(r => r.Codigo)
            .Select(g => g.OrderBy(x => x.FechaRaw).ThenBy(x => x.Hora).First())
            .ToList();

        int contador = 1;
        foreach (var med in medicamentosUnicos)
        {
            var itemSabana = new KardexSabanaItemDto
            {
                NumeroFila = contador,
                IdProd = med.Codigo,
                NombreProducto = med.Producto,
                Via = med.Via,
                Indicacion = med.Indicaciones,
                Cantidad = med.Cantidad,
                FechaInicio = minFecha,
                DescripcionCompleta = $"{contador} - {med.Producto} ({med.Via}) - {med.Indicaciones}",
                FechasColumnas = fechas5Dias
            };

            foreach (var dia in fechas5Dias)
            {
                var tomasDia = registros
                    .Where(r => r.Codigo == med.Codigo && r.FechaRaw.Date == dia.Date)
                    .OrderBy(r => r.Hora)
                    .Select(r =>
                    {
                        int horaNum = 8;
                        if (r.Hora.Length >= 2 && int.TryParse(r.Hora[..2], out int hParsed))
                        {
                            horaNum = hParsed;
                        }
                        string funcAbrev = string.IsNullOrWhiteSpace(r.Funcion) ? "" : r.Funcion[..1].ToUpperInvariant();
                        return new HoraInicialesFuncionDto
                        {
                            Hora = r.Hora,
                            Iniciales = r.Iniciales,
                            Funcion = funcAbrev,
                            EsTurnoNocturno = horaNum >= 18
                        };
                    })
                    .ToList();

                // Completar hasta 6 casillas por día como en ListaAdmin() de vt_EnfermeriaKardex.aspx.vb
                while (tomasDia.Count < 6)
                {
                    tomasDia.Add(new HoraInicialesFuncionDto());
                }

                itemSabana.AdministracionesPorDia.Add(tomasDia);
            }

            sabana.Add(itemSabana);
            contador++;
        }

        return sabana;
    }
}
