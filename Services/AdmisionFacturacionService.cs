using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IAdmisionFacturacionService
{
    // 1. Clientes y Pacientes (vt_personales)
    Task<List<ClienteDto>> BuscarClientesAsync(string filtro);
    Task<ClienteDto?> ObtenerClientePorIdAsync(int idCliente);
    Task<int> GuardarClienteAsync(ClienteDto cliente, int idUsuario);
    Task<bool> GuardarUbicacionClienteAsync(int idCliente, decimal? latitud, decimal? longitud, string? direccionMapa, string? nuevaDireccionTexto, int idUsuario, string? numeroCasa = null, string? referencia = null);
    Task<int> BuscarDuplicadoClienteAsync(string campo, string valor, int codigoExcluir);
    Task<List<PacienteMascotaDto>> ObtenerMascotasPorClienteAsync(int idCliente);
    Task<List<PacienteMascotaDto>> BuscarMascotasAsync(string filtro, string origen = "", bool soloNombreNhcl = false);
    Task<int> GuardarMascotaAsync(PacienteMascotaDto mascota, int idUsuario);
    Task<string?> ObtenerTipoSangreMascotaAsync(int idOrden, int nhcl);
    Task<List<string>> ObtenerTiposSangrePorEspecieAsync(int especie);
    Task<List<CatalogoItemGenericoDto>> ObtenerEspeciesAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerRazasPorEspecieAsync(int idEspecie);
    Task<List<CatalogoItemGenericoDto>> ObtenerColoresAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerSexosAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerClasesTueriAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerCategoriasIngresoTueriAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerFormasObtencionTueriAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerNombresCientificosAsync(int? idClase = null);
    Task<List<CatalogoItemGenericoDto>> ObtenerMotivosMuerteAsync();

    // 2. Recepción y Órdenes de Atención (vt_OrdenesMenu)
    Task<List<CatalogoItemGenericoDto>> ObtenerEspecialidadesAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerMedicosPorEspecialidadAsync(int idEspecialidad, int? idLocalidad = null);
    Task<List<CatalogoItemGenericoDto>> ObtenerEnfermerosAsync(int? idLocalidad = null);
    Task<List<ConteoMedicoEsperaDto>> ObtenerConteoMedicosEsperaAsync(DateTime fecha, int idLocalidad);
    Task<bool> TieneOrdenActivaHoyAsync(int nhcl, int idEspecialidad, DateTime fecha);
    Task<int> CrearOrdenAtencionAsync(NuevaOrdenAtencionDto orden, int idUsuario, string ipOrigen);
    Task<List<OrdenAtencionResumenDto>> ObtenerOrdenesDelDiaAsync(DateTime fecha, string filtro = "", string etapa = "", bool todasSucursales = false);
    Task<List<OrdenPacienteResumenDto>> ObtenerOrdenesPacienteAsync(int nhcl);
    Task<bool> PuedeConsultarOrdenAsync(int idOrden, int nhcl);
    Task<DateTime?> IniciarAtencionClinicaAsync(int idOrden, int nhcl, bool triaje);
    Task<(int IdUsuario, string Nombre)?> ObtenerTomadorProcedimientoAsync(int idOrden);
    Task<List<ProcedimientoTriajeDto>> ObtenerProcedimientosTriajeAsync(int idOrden, int nhcl);
    Task<List<CatalogoOperativoDto>> ObtenerCatalogoProcedimientosTriajeAsync(int idOrden, int nhcl, int? idProducto = null);
    Task<bool> AgregarProcedimientoTriajeAsync(int idOrden, int nhcl, int idProducto, int cantidad, string observaciones, bool desdeHistorial, bool desdeSoap);
    Task<List<SelectorClinicoDto>> BuscarMascotasConOrdenesVisiblesAsync(string filtro);
    Task<List<OrdenAtencionResumenDto>> ObtenerColaClinicaAsync(bool triaje, int? idOrden = null, int diasAtras = 7);
    Task<bool> PasarOrdenAEsperaAsync(int idOrden, string origen = "cola");
    Task<bool> CambiarEstadoOrdenAsync(int idOrden, string nuevoEstado, string nuevaEtapa);
    Task<bool> CambiarAsignacionOrdenAsync(int idOrden, int idMedico, int idEspecialidad, int idUsuario);
    Task<bool> AnularOrdenAsync(int idOrden, int idUsuario);

    // 3. Agenda de Citas Médicas (vt_administracionCitasnew)
    Task<bool> PuedeVerAgendaCompletaAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesAgendaAsync();
    Task<List<CatalogoItemGenericoDto>> ObtenerMedicosAgendaAsync(int? idLocalidad = null);
    Task<Dictionary<DateTime, List<SlotHorarioMedicoDto>>> ObtenerSlotsHorarioMedicoPorRangoAsync(int idMedico, DateTime desde, DateTime hasta, int idLocalidad);
    Task<List<SlotHorarioMedicoDto>> ObtenerSlotsHorarioMedicoAsync(int idMedico, DateTime fecha, int idLocalidad);
    Task<List<CitaMedicaDto>> ObtenerCitasPorFechaAsync(DateTime fechaDesde, DateTime fechaHasta, int idMedico = 0, int? idLocalidad = null);
    Task<int> AgendarCitaAsync(CitaMedicaDto cita, int idUsuario);
    Task<bool> ActualizarEstadoCitaAsync(int idCita, string nuevoEstado);
    Task<bool> ReagendarCitaAsync(int idCita, DateTime fecha, string hora, int idMedico, int idLocalidad, int idUsuario, string? observacion = null, string? modalidad = null);
    Task<bool> ActualizarDatosCitaAsync(int idCita, string? observacion, string? modalidad);
    Task<bool> CancelarCitaAsync(int idCita, string motivo, int idUsuario);
    Task<bool> BloquearHorarioMedicoAsync(int idMedico, DateTime fecha, string horaDesde, string horaHasta, int idLocalidad);

    // 4. Facturación consolidada / proformas
    Task<List<OrdenProformaResumenDto>> BuscarOrdenesParaProformaAsync(DateTime desde, DateTime hasta, string filtro = "");
    Task<OrdenProformaResumenDto?> ObtenerDetalleProformaOrdenAsync(int idOrden);
    Task<List<OrdenProformaResumenDto>> ObtenerOrdenesProformaMovilAsync(int idEmpresa, int idCliente, int? nhcl = null);
    Task<OrdenProformaResumenDto?> ObtenerDetalleProformaMovilAsync(int idEmpresa, int idCliente, int idOrden);
    Task<List<OrdenProformaResumenDto>> BuscarOrdenesParaFacturaAsync(string filtro, int? idOrden = null, string? periodo = null);
    Task<List<ItemOrdenParaFacturaDto>> ObtenerItemsParaFacturaOrdenAsync(int idOrden, int idLocalidad);
    Task<string?> ValidarCierreParaFacturarAsync(OrdenProformaResumenDto orden);
    Task<bool> MarcarOrdenFacturadaAsync(int idOrden, string numeroFactura);
    Task<bool> CerrarOrdenSinFacturarAsync(int idOrden, string motivo = "SIN-FACTURA");
    Task<decimal> ObtenerPrecioControlRevisionAsync();
    Task<(ItemFacturableProformaDto? Cargo, string Mensaje)> AgregarCargoProformaManualAsync(ItemFacturableProformaDto cargo);
    Task<(bool Exito, string NumeroProforma, string Mensaje)> EmitirProformaAsync(int idOrden, List<ItemFacturableProformaDto> itemsSeleccionados, int idUsuario);

    // 5. Usuarios y Bitácora (vt_usuarios, vt_vitacora)
    Task<List<UsuarioSistemaDto>> ObtenerUsuariosAsync(string filtro = "");
    Task<bool> GuardarUsuarioAsync(UsuarioSistemaDto usuario);
    Task<List<BitacoraAuditoriaDto>> ObtenerBitacoraAsync(DateTime desde, DateTime hasta, string filtro = "");
}

public class AdmisionFacturacionService : IAdmisionFacturacionService
{
    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private static bool EsRolSinRestriccionSucursal(int rol) => rol is 1 or 4 or 12;
    private const string PrefijoRecepcion = "Recepción confirmada Orden #";
    private const string ConsultaRecepcionOrden = """
        OUTER APPLY (
            SELECT TOP (1) v.vit_idFechaMod AS FechaRecepcion,
                COALESCE(NULLIF(RTRIM(actor.user_nombre), ''), CONCAT('Usuario #', v.vit_idUser)) AS RecibidaPor
            FROM vt_vitacora v
            LEFT JOIN vt_usuarios actor ON actor.user_numero = v.vit_idUser
            WHERE v.vit_detalle = CONCAT(@PrefijoRecepcion, o.ordenAten_id)
            ORDER BY v.vit_idFechaMod, v.vit_idUser
        ) recepcion
        """;

    private const string PrefijoPrioridad = "Prioridad inicial Orden #";
    private const string ConsultaPrioridadOrden = """
        OUTER APPLY (
            SELECT TOP (1) RIGHT(RTRIM(v.vit_detalle), CHARINDEX(' ', REVERSE(RTRIM(v.vit_detalle))) - 1) AS Color
            FROM vt_vitacora v
            WHERE v.vit_detalle IN (
                CONCAT(@PrefijoPrioridad, o.ordenAten_id, ' red'),
                CONCAT(@PrefijoPrioridad, o.ordenAten_id, ' yellow'),
                CONCAT(@PrefijoPrioridad, o.ordenAten_id, ' green'))
            ORDER BY v.vit_idFechaMod
        ) prioridad
        """;

    private const string PrefijoAsignacion = "Asignación de orden #";
    private const string SucursalesAsignadas = @"SELECT ul_idLocalidad
        FROM vt_usuarioLocalidades
        WHERE ul_idUsuario = @UsuarioSesion AND ISNULL(ul_estado, 'A') = 'A'";
    private const string LocalidadesEmpresaSesion = """
        SELECT destino.loc_id FROM vt_localidades destino
        JOIN dbo.vt_usuarioContexto usuario ON usuario.user_numero = @UsuarioSesion AND usuario.user_estado = 'A'
        WHERE (usuario.idEmpresa = destino.idEmpresa AND EXISTS (
               SELECT 1 FROM EMPRESA e WHERE e.idEmpresa = usuario.idEmpresa AND e.estado = 1))
           OR (usuario.idEmpresa IS NULL AND destino.idEmpresa IS NULL)
        """;
    private const string AlcanceOrden = "o.ordenAten_idlocalidad IN (" + LocalidadesEmpresaSesion + @")
        AND (o.idEmpresa IS NULL OR EXISTS (SELECT 1 FROM dbo.vt_localidades sedeOrden
            WHERE sedeOrden.loc_id = o.ordenAten_idlocalidad AND sedeOrden.idEmpresa = o.idEmpresa))
        AND (@VeTodasSucursales = 1 OR (
        o.ordenAten_idlocalidad = @LocalidadSesion
        AND o.ordenAten_idlocalidad IN (" + SucursalesAsignadas + @")
        AND (@Rol <> 2 OR o.ordenAten_idMedico = @UsuarioSesion OR ISNULL(o.ordenAten_esProcedimiento, 0) = 1)))";
    internal const string ResponsableTriaje = """
        (u.user_tipouser_numero = 1
         OR (u.user_tipouser_numero = 2 AND (
                (ISNULL(o.ordenAten_esProcedimiento, 0) = 0 AND ISNULL(o.ordenAten_triajeMedico, 0) = 1 AND o.ordenAten_idMedico = u.user_numero)
                OR ISNULL(o.ordenAten_esProcedimiento, 0) = 1))
         OR ((u.user_tipouser_numero = 11 OR UPPER(t.tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(t.tipuser_descripcion) LIKE '%ENFERMER%')
            AND (ISNULL(o.ordenAten_esProcedimiento, 0) = 1 OR ISNULL(o.ordenAten_triajeMedico, 0) = 0)
            AND (ISNULL(o.ordenAten_idEnfermero, 0) = 0 OR o.ordenAten_idEnfermero = u.user_numero)))
        """;
    private const string PermisoEditarCita = @" AND EXISTS (
        SELECT 1 FROM vt_usuarios actor
        WHERE actor.user_numero = @UsuarioSesion AND actor.user_estado = 'A'
          AND (@AgendaCompleta = 1 OR (vt_citas.ci_usuario = @UsuarioSesion
               AND (@MedicoDestino IS NULL OR @MedicoDestino = @UsuarioSesion))))
        AND ISNULL(vt_citas.ci_localidad, 1) IN (" + LocalidadesEmpresaSesion + @")
        AND (vt_citas.idEmpresa IS NULL OR EXISTS (SELECT 1 FROM dbo.vt_localidades sedeCita
            WHERE sedeCita.loc_id = ISNULL(vt_citas.ci_localidad, 1) AND sedeCita.idEmpresa = vt_citas.idEmpresa))
        AND (@EsAdmin = 1 OR ISNULL(vt_citas.ci_localidad, 1) IN (" + SucursalesAsignadas + "))";
    private readonly ILogger<AdmisionFacturacionService> _logger;
    private readonly FoliosEmpresaService _folios;
    private readonly NotificacionClinicaHub? _notificacionHub;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, HashSet<string>> _columnCache = new(StringComparer.OrdinalIgnoreCase);

    public AdmisionFacturacionService(ISqlDataService db, ILogger<AdmisionFacturacionService> logger, SessionStateService session, FoliosEmpresaService folios, NotificacionClinicaHub? notificacionHub = null)
    {
        _db = db;
        _logger = logger;
        _session = session;
        _folios = folios;
        _notificacionHub = notificacionHub;
    }

    private async Task<HashSet<string>> ObtenerColumnasTablaAsync(string tableName)
    {
        if (_columnCache.TryGetValue(tableName, out var cached)) return cached;

        var columns = (await _db.QueryAsync<string>(@"
            SELECT c.name
            FROM sys.columns c
            WHERE c.object_id = OBJECT_ID(@TableName)", new { TableName = tableName }))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _columnCache[tableName] = columns;
        return columns;
    }

    // =========================================================================
    // 1. CLIENTES Y PACIENTES (vt_personales)
    // =========================================================================

    private int UsuarioPadron => _session.IsAuthenticated
        ? _session.IdUser
        : throw new InvalidOperationException("Debe iniciar sesión para acceder al padrón clínico.");

    private const string EmpresaPadron = """
        (SELECT u.idEmpresa
         FROM dbo.vt_usuarioContexto u
         JOIN dbo.EMPRESA e ON e.idEmpresa = u.idEmpresa AND e.estado = 1
         WHERE u.user_numero = @UsuarioPadron AND u.user_estado = 'A')
        """;

    private const string AlcancePadron = """
        (idEmpresa =
        """ + EmpresaPadron + """
        OR (idEmpresa IS NULL AND EXISTS (
            SELECT 1 FROM dbo.vt_usuarios u WHERE u.user_numero = @UsuarioPadron
            AND u.user_estado = 'A' AND u.user_tipouser_numero = 1 AND LOWER(RTRIM(u.user_login)) = 'admin'
            AND NOT EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = @LocalidadPadron
                AND l.idEmpresa IS NOT NULL AND (u.idEmpresa IS NULL OR l.idEmpresa <> u.idEmpresa)))))
        """;

    private static volatile bool _tablaUbicacionVerificada;

    private async Task EnsureTablaUbicacionClientesAsync()
    {
        if (_tablaUbicacionVerificada) return;
        await _db.ExecuteAsync("""
            IF OBJECT_ID(N'dbo.vt_clientes_ubicacion', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_clientes_ubicacion (
                    IdCliente           INT            NOT NULL CONSTRAINT PK_vt_clientes_ubicacion PRIMARY KEY,
                    IdEmpresa           INT            NULL,
                    Latitud             DECIMAL(10, 7) NOT NULL,
                    Longitud            DECIMAL(10, 7) NOT NULL,
                    DireccionMapa       NVARCHAR(300)  NULL,
                    NumeroCasa          NVARCHAR(60)   NULL,
                    Referencia          NVARCHAR(250)  NULL,
                    FechaActualizacion  DATETIME2      NOT NULL CONSTRAINT DF_vt_cli_ubi_Fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
                    IdUsuarioActualiza  INT            NULL
                );
                CREATE INDEX IX_vt_clientes_ubicacion_Empresa ON dbo.vt_clientes_ubicacion (IdEmpresa, IdCliente);
            END
            ELSE
            BEGIN
                IF COL_LENGTH(N'dbo.vt_clientes_ubicacion', N'NumeroCasa') IS NULL
                    ALTER TABLE dbo.vt_clientes_ubicacion ADD NumeroCasa NVARCHAR(60) NULL;
                IF COL_LENGTH(N'dbo.vt_clientes_ubicacion', N'Referencia') IS NULL
                    ALTER TABLE dbo.vt_clientes_ubicacion ADD Referencia NVARCHAR(250) NULL;
            END
            """);
        _tablaUbicacionVerificada = true;
    }

    public async Task<List<ClienteDto>> BuscarClientesAsync(string filtro)
    {
        await EnsureTablaUbicacionClientesAsync();
        var columns = await ObtenerColumnasTablaAsync("vt_clientes");
        string[] expectedOptionalColumns =
        [
            "pa_emailfactura", "pa_grupocliente", "pa_terminospago", "pa_tipopersona",
            "pa_genero", "pa_formapago", "pa_estadocivil"
        ];
        var missingColumns = expectedOptionalColumns.Where(x => !columns.Contains(x)).ToArray();
        if (missingColumns.Length > 0)
        {
            _logger.LogWarning("La tabla vt_clientes no contiene columnas opcionales de paridad: {MissingColumns}", string.Join(", ", missingColumns));
        }
        string Optional(string column, string expression, string fallback) => columns.Contains(column) ? expression : fallback;
        string sql = $@"
            SELECT TOP 100
                pa_codigo AS PaCodigo,
                RTRIM(ISNULL(pa_nombres, '')) AS PaNombres,
                RTRIM(ISNULL(pa_apellidos, '')) AS PaApellidos,
                RTRIM(ISNULL(pa_cedula, '')) AS PaCedula,
                RTRIM(ISNULL(pa_telefono, '')) AS PaTelefono,
                RTRIM(ISNULL(pa_movil, '')) AS PaMovil,
                RTRIM(ISNULL(pa_email, '')) AS PaEmail,
                {Optional("pa_emailfactura", "RTRIM(ISNULL(pa_emailfactura, ''))", "CAST('' AS VARCHAR(150))")} AS PaEmailFactura,
                RTRIM(ISNULL(pa_direccion, '')) AS PaDireccion,
                ub.Latitud AS PaLatitud,
                ub.Longitud AS PaLongitud,
                ISNULL(ub.DireccionMapa, '') AS PaDireccionMapa,
                ISNULL(ub.NumeroCasa, '') AS PaNumeroCasa,
                ISNULL(ub.Referencia, '') AS PaReferencia,
                RTRIM(ISNULL(pa_observaciones, '')) AS PaObservaciones,
                ISNULL(pa_fechaingreso, GETDATE()) AS PaFechaIngreso,
                RTRIM(ISNULL(pa_estado, 'A')) AS PaEstado,
                RTRIM(ISNULL(pa_tipocli, '1')) AS PaTipoCli,
                CASE RTRIM(ISNULL(pa_documento, '05'))
                    WHEN '04' THEN 'RUC'
                    WHEN 'R' THEN 'RUC'
                    WHEN '06' THEN 'PASAPORTE'
                    WHEN 'P' THEN 'PASAPORTE'
                    ELSE 'CEDULA'
                END AS PaDocumento,
                RTRIM(ISNULL(pa_notas, '')) AS PaNotas,
                {Optional("pa_grupocliente", "RTRIM(ISNULL(pa_grupocliente, ''))", "CAST('' AS VARCHAR(50))")} AS PaGrupoCliente,
                {Optional("pa_terminospago", "RTRIM(ISNULL(pa_terminospago, ''))", "CAST('' AS VARCHAR(50))")} AS PaTerminosPago,
                {Optional("pa_tipopersona", "RTRIM(ISNULL(pa_tipopersona, ''))", "CAST('' AS VARCHAR(50))")} AS PaTipoPersona,
                {Optional("pa_obligadocontabilidad", "pa_obligadocontabilidad", "CAST(NULL AS BIT)")} AS PaObligadoContabilidad,
                {Optional("pa_genero", "CONVERT(VARCHAR(10), ISNULL(pa_genero, 1))", "CAST('1' AS VARCHAR(10))")} AS PaGenero,
                {Optional("pa_formapago", "RTRIM(ISNULL(pa_formapago, ''))", "CAST('' AS VARCHAR(50))")} AS PaFormaPago,
                {Optional("pa_estadocivil", "CONVERT(VARCHAR(10), ISNULL(pa_estadocivil, 1))", "CAST('1' AS VARCHAR(10))")} AS PaEstadoCivil
            FROM vt_clientes
            OUTER APPLY (
                SELECT TOP 1 u.Latitud, u.Longitud, u.DireccionMapa, u.NumeroCasa, u.Referencia
                FROM dbo.vt_clientes_ubicacion u WITH (NOLOCK)
                WHERE u.IdCliente = vt_clientes.pa_codigo
            ) ub
            WHERE pa_estado = 'A' AND {AlcancePadron}
              AND (@Filtro = ''
                OR (RTRIM(ISNULL(pa_apellidos, '')) + ' ' + RTRIM(ISNULL(pa_nombres, ''))) COLLATE Latin1_General_CI_AI LIKE '%' + @Filtro + '%'
                OR (RTRIM(ISNULL(pa_nombres, '')) + ' ' + RTRIM(ISNULL(pa_apellidos, ''))) COLLATE Latin1_General_CI_AI LIKE '%' + @Filtro + '%'
                OR pa_cedula LIKE '%' + @Filtro + '%')
            ORDER BY pa_apellidos, pa_nombres;";

        try
        {
            var result = (await _db.QueryAsync<ClienteDto>(sql, new { Filtro = filtro?.Trim() ?? string.Empty, UsuarioPadron, LocalidadPadron = _session.Localidad })).ToList();
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando clientes en SQL Server");
            throw;
        }
    }

    public async Task<ClienteDto?> ObtenerClientePorIdAsync(int idCliente)
    {
        var lista = await BuscarClientesAsync(string.Empty);
        return lista.FirstOrDefault(c => c.PaCodigo == idCliente);
    }

    public async Task<int> BuscarDuplicadoClienteAsync(string campo, string valor, int codigoExcluir)
    {
        valor = valor?.Trim() ?? string.Empty;
        if (valor.Length == 0) return 0;

        string sql = campo switch
        {
            "DOCUMENTO" => "SELECT TOP 1 pa_codigo FROM vt_clientes WHERE RTRIM(pa_cedula) = @Valor AND pa_codigo <> @Codigo AND " + AlcancePadron + ";",
            "MOVIL" => "SELECT TOP 1 pa_codigo FROM vt_clientes WHERE LEFT(RTRIM(pa_movil), 10) = @Valor AND pa_codigo <> @Codigo AND " + AlcancePadron + ";",
            "EMAIL" => "SELECT TOP 1 pa_codigo FROM vt_clientes WHERE LOWER(RTRIM(pa_email)) = LOWER(@Valor) AND pa_codigo <> @Codigo AND " + AlcancePadron + ";",
            _ => string.Empty
        };
        if (sql.Length == 0) return 0;

        try
        {
            return await _db.ExecuteScalarAsync<int>(sql, new { Valor = valor, Codigo = codigoExcluir, UsuarioPadron, LocalidadPadron = _session.Localidad });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo verificar duplicado ({Campo})", campo);
            return 0;
        }
    }

    public async Task<int> GuardarClienteAsync(ClienteDto cliente, int idUsuario)
    {
        var valDoc = EcuadorDocumentoValidador.Validar(cliente.PaDocumento, cliente.PaCedula);
        if (valDoc.EsValido)
        {
            cliente.PaCedula = valDoc.ValorLimpio;
        }
        cliente.PaApellidos = NombreValidador.Sanitizar(cliente.PaApellidos);
        cliente.PaNombres = NombreValidador.Sanitizar(cliente.PaNombres);

        string documentoCodigo = cliente.PaDocumento?.Trim().ToUpperInvariant() switch
        {
            "RUC" or "R" or "04" => "04",
            "PASAPORTE" or "P" or "06" => "06",
            _ => "05"
        };

        try
        {
            const string dupSql = @"
                SELECT TOP 1 pa_codigo FROM vt_clientes
                WHERE RTRIM(pa_cedula) = @Cedula AND pa_codigo <> @Codigo AND " + AlcancePadron + ";";
            int existente = await _db.ExecuteScalarAsync<int>(dupSql, new { Cedula = cliente.PaCedula?.Trim() ?? string.Empty, Codigo = cliente.PaCodigo, UsuarioPadron, LocalidadPadron = _session.Localidad });
            if (existente > 0)
                throw new DocumentoDuplicadoException($"El documento {cliente.PaCedula} ya está registrado en otro propietario.", "DOCUMENTO");

            string movilDup = cliente.PaMovil?.Trim() ?? string.Empty;
            if (movilDup.Length > 0)
            {
                int idMovil = await _db.ExecuteScalarAsync<int>(
                    "SELECT TOP 1 pa_codigo FROM vt_clientes WHERE LEFT(RTRIM(pa_movil), 10) = @Movil AND pa_codigo <> @Codigo AND " + AlcancePadron + ";",
                    new { Movil = movilDup, Codigo = cliente.PaCodigo, UsuarioPadron, LocalidadPadron = _session.Localidad });
                if (idMovil > 0)
                    throw new DocumentoDuplicadoException($"El celular {movilDup} ya está registrado en otro propietario.", "MOVIL");
            }

            string emailDup = cliente.PaEmail?.Trim() ?? string.Empty;
            if (!MovilAccesoService.EsCorreoValido(emailDup))
                throw new DocumentoDuplicadoException("El correo electrónico es obligatorio y debe tener un formato válido.", "EMAIL");

            cliente.PaEmail = emailDup;
            int idEmail = await _db.ExecuteScalarAsync<int>(
                "SELECT TOP 1 pa_codigo FROM vt_clientes WHERE LOWER(RTRIM(pa_email)) = LOWER(@Email) AND pa_codigo <> @Codigo AND " + AlcancePadron + ";",
                new { Email = emailDup, Codigo = cliente.PaCodigo, UsuarioPadron, LocalidadPadron = _session.Localidad });
            if (idEmail > 0)
                throw new DocumentoDuplicadoException($"El correo {emailDup} ya está registrado en otro propietario.", "EMAIL");

            var columns = await ObtenerColumnasTablaAsync("vt_clientes");
            if (cliente.PaObligadoContabilidad.HasValue && !columns.Contains("pa_obligadocontabilidad"))
                throw new InvalidOperationException("Falta actualizar la base veterinaria para guardar la obligación de llevar contabilidad.");

            var optionalValues = new (string Column, string Parameter)[]
            {
                ("pa_emailfactura", "@PaEmailFactura"),
                ("pa_grupocliente", "@PaGrupoCliente"),
                ("pa_terminospago", "@PaTerminosPago"),
                ("pa_tipopersona", "@PaTipoPersona"),
                ("pa_obligadocontabilidad", "@PaObligadoContabilidad"),
                ("pa_genero", "@PaGenero"),
                ("pa_formapago", "@PaFormaPago"),
                ("pa_estadocivil", "@PaEstadoCivil")
            };

            if (cliente.PaCodigo == 0)
            {
                var insertColumns = new List<string>
                {
                    "pa_nombres", "pa_apellidos", "pa_cedula", "pa_telefono", "pa_movil",
                    "pa_email", "pa_direccion", "pa_observaciones", "pa_fechaingreso", "pa_fechaMod",
                    "pa_estado", "pa_usuarioModifico", "pa_tipocli", "pa_documento", "pa_notas", "idEmpresa"
                };
                var insertValues = new List<string>
                {
                    "@PaNombres", "@PaApellidos", "@PaCedula", "@PaTelefono", "@PaMovil",
                    "@PaEmail", "@PaDireccion", "@PaObservaciones", "GETDATE()", "GETDATE()",
                    "'A'", "@IdUsuario", "@PaTipoCli", "@DocumentoCodigo", "@PaNotas", EmpresaPadron
                };
                foreach (var optional in optionalValues.Where(x => columns.Contains(x.Column)))
                {
                    insertColumns.Add(optional.Column);
                    insertValues.Add(optional.Parameter);
                }
                string insertSql = $"IF {EmpresaPadron} IS NULL AND NOT EXISTS (SELECT 1 FROM dbo.vt_usuarios WHERE user_numero = @UsuarioPadron AND user_estado = 'A' AND user_tipouser_numero = 1 AND LOWER(RTRIM(user_login)) = 'admin') THROW 51005, 'El usuario no tiene una empresa asignada.', 1; INSERT INTO vt_clientes ({string.Join(",", insertColumns)}) VALUES ({string.Join(",", insertValues)}); SELECT CAST(SCOPE_IDENTITY() AS INT);";

                int nuevoId = await _db.ExecuteScalarAsync<int>(insertSql, new
                {
                    cliente.PaNombres,
                    cliente.PaApellidos,
                    cliente.PaCedula,
                    cliente.PaTelefono,
                    cliente.PaMovil,
                    cliente.PaEmail,
                    cliente.PaDireccion,
                    cliente.PaObservaciones,
                    IdUsuario = UsuarioPadron.ToString(), UsuarioPadron, LocalidadPadron = _session.Localidad,
                    PaTipoCli = string.IsNullOrWhiteSpace(cliente.PaTipoCli) ? "1" : (cliente.PaTipoCli.Length > 3 ? cliente.PaTipoCli[..3] : cliente.PaTipoCli),
                    DocumentoCodigo = documentoCodigo,
                    PaNotas = string.IsNullOrWhiteSpace(cliente.PaNotas) ? "1" : (cliente.PaNotas.Length > 1 ? cliente.PaNotas[..1] : cliente.PaNotas),
                    PaGrupoCliente = cliente.PaGrupoCliente?.Trim() ?? string.Empty,
                    PaTerminosPago = cliente.PaTerminosPago?.Trim() ?? string.Empty,
                    PaTipoPersona = cliente.PaTipoPersona?.Trim() ?? string.Empty,
                    cliente.PaObligadoContabilidad,
                    PaGenero = int.TryParse(cliente.PaGenero, out int genero) ? genero : 1,
                    PaFormaPago = cliente.PaFormaPago?.Trim() ?? string.Empty,
                    PaEstadoCivil = int.TryParse(cliente.PaEstadoCivil, out int estadoCivil) ? estadoCivil : 1,
                    PaEmailFactura = cliente.PaEmailFactura?.Trim() ?? string.Empty
                });
                if (nuevoId > 0)
                {
                    if (cliente.TieneUbicacionMaps)
                        await UpsertUbicacionInternaAsync(nuevoId, cliente.PaLatitud, cliente.PaLongitud, cliente.PaDireccionMapa, cliente.PaNumeroCasa, cliente.PaReferencia, idUsuario);
                    return nuevoId;
                }
            }
            else
            {
                var updates = new List<string>
                {
                    "pa_nombres=@PaNombres", "pa_apellidos=@PaApellidos", "pa_cedula=@PaCedula",
                    "pa_telefono=@PaTelefono", "pa_movil=@PaMovil", "pa_email=@PaEmail",
                    "pa_direccion=@PaDireccion", "pa_observaciones=@PaObservaciones", "pa_fechaMod=GETDATE()",
                    "pa_usuarioModifico=@IdUsuario", "pa_tipocli=@PaTipoCli", "pa_documento=@DocumentoCodigo",
                    "pa_notas=@PaNotas", "pa_estado=@PaEstado"
                };
                updates.AddRange(optionalValues.Where(x => columns.Contains(x.Column)).Select(x => $"{x.Column}={x.Parameter}"));
                string updateSql = $"UPDATE vt_clientes SET {string.Join(",", updates)} WHERE pa_codigo=@PaCodigo AND {AlcancePadron};";

                int rows = await _db.ExecuteAsync(updateSql, new
                {
                    cliente.PaCodigo,
                    cliente.PaNombres,
                    cliente.PaApellidos,
                    cliente.PaCedula,
                    cliente.PaTelefono,
                    cliente.PaMovil,
                    cliente.PaEmail,
                    PaEmailFactura = cliente.PaEmailFactura?.Trim() ?? string.Empty,
                    cliente.PaDireccion,
                    cliente.PaObservaciones,
                    IdUsuario = UsuarioPadron.ToString(), UsuarioPadron, LocalidadPadron = _session.Localidad,
                    PaTipoCli = string.IsNullOrWhiteSpace(cliente.PaTipoCli) ? "1" : (cliente.PaTipoCli.Length > 3 ? cliente.PaTipoCli[..3] : cliente.PaTipoCli),
                    DocumentoCodigo = documentoCodigo,
                    PaNotas = string.IsNullOrWhiteSpace(cliente.PaNotas) ? "1" : (cliente.PaNotas.Length > 1 ? cliente.PaNotas[..1] : cliente.PaNotas),
                    PaGrupoCliente = cliente.PaGrupoCliente?.Trim() ?? string.Empty,
                    PaTerminosPago = cliente.PaTerminosPago?.Trim() ?? string.Empty,
                    PaTipoPersona = cliente.PaTipoPersona?.Trim() ?? string.Empty,
                    cliente.PaObligadoContabilidad,
                    PaGenero = int.TryParse(cliente.PaGenero, out int genero) ? genero : 1,
                    PaFormaPago = cliente.PaFormaPago?.Trim() ?? string.Empty,
                    PaEstadoCivil = int.TryParse(cliente.PaEstadoCivil, out int estadoCivil) ? estadoCivil : 1,
                    PaEstado = string.Equals(cliente.PaEstado, "I", StringComparison.OrdinalIgnoreCase) ? "I" : "A"
                });
                if (rows > 0)
                {
                    if (cliente.TieneUbicacionMaps)
                        await UpsertUbicacionInternaAsync(cliente.PaCodigo, cliente.PaLatitud, cliente.PaLongitud, cliente.PaDireccionMapa, cliente.PaNumeroCasa, cliente.PaReferencia, idUsuario);
                    else if (cliente.LimpiarUbicacionMaps)
                        await UpsertUbicacionInternaAsync(cliente.PaCodigo, null, null, null, null, null, idUsuario);
                    return cliente.PaCodigo;
                }
            }
        }
        catch (DocumentoDuplicadoException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar cliente en SQL Server");
            throw;
        }

        throw new InvalidOperationException("SQL Server no confirmó el guardado del propietario.");
    }

    private async Task UpsertUbicacionInternaAsync(int idCliente, decimal? latitud, decimal? longitud, string? direccionMapa, string? numeroCasa, string? referencia, int idUsuario)
    {
        await EnsureTablaUbicacionClientesAsync();
        if (!latitud.HasValue || !longitud.HasValue)
        {
            await _db.ExecuteAsync("DELETE FROM dbo.vt_clientes_ubicacion WHERE IdCliente = @IdCliente;", new { IdCliente = idCliente });
            return;
        }

        var dir = string.IsNullOrWhiteSpace(direccionMapa) ? null : direccionMapa.Trim();
        if (dir is { Length: > 300 }) dir = dir[..300];
        var casa = string.IsNullOrWhiteSpace(numeroCasa) ? null : numeroCasa.Trim();
        if (casa is { Length: > 60 }) casa = casa[..60];
        var refTxt = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (refTxt is { Length: > 250 }) refTxt = refTxt[..250];

        await _db.ExecuteAsync("""
            DECLARE @IdEmp INT = (SELECT idEmpresa FROM dbo.vt_clientes WHERE pa_codigo = @IdCliente);
            IF EXISTS (SELECT 1 FROM dbo.vt_clientes_ubicacion WHERE IdCliente = @IdCliente)
                UPDATE dbo.vt_clientes_ubicacion
                SET IdEmpresa = @IdEmp,
                    Latitud = @Lat,
                    Longitud = @Lng,
                    DireccionMapa = @DirMapa,
                    NumeroCasa = @NumeroCasa,
                    Referencia = @Referencia,
                    FechaActualizacion = DATEADD(hour, -5, SYSUTCDATETIME()),
                    IdUsuarioActualiza = @IdUsuario
                WHERE IdCliente = @IdCliente;
            ELSE
                INSERT INTO dbo.vt_clientes_ubicacion (IdCliente, IdEmpresa, Latitud, Longitud, DireccionMapa, NumeroCasa, Referencia, IdUsuarioActualiza)
                VALUES (@IdCliente, @IdEmp, @Lat, @Lng, @DirMapa, @NumeroCasa, @Referencia, @IdUsuario);
            """,
            new
            {
                IdCliente = idCliente,
                Lat = Math.Round(latitud.Value, 7),
                Lng = Math.Round(longitud.Value, 7),
                DirMapa = dir,
                NumeroCasa = casa,
                Referencia = refTxt,
                IdUsuario = idUsuario > 0 ? idUsuario : (int?)null
            });
    }

    public async Task<bool> GuardarUbicacionClienteAsync(
        int idCliente, decimal? latitud, decimal? longitud, string? direccionMapa, string? nuevaDireccionTexto, int idUsuario,
        string? numeroCasa = null, string? referencia = null)
    {
        if (idCliente <= 0) return false;
        await EnsureTablaUbicacionClientesAsync();

        var autorizado = await _db.ExecuteScalarAsync<int>(
            $"SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.vt_clientes WHERE pa_codigo = @IdCliente AND {AlcancePadron}) THEN 1 ELSE 0 END;",
            new { IdCliente = idCliente, UsuarioPadron, LocalidadPadron = _session.Localidad });
        if (autorizado != 1) return false;

        await UpsertUbicacionInternaAsync(idCliente, latitud, longitud, direccionMapa, numeroCasa, referencia, idUsuario);

        if (!string.IsNullOrWhiteSpace(nuevaDireccionTexto))
        {
            var texto = nuevaDireccionTexto.Trim();
            if (texto.Length > 250) texto = texto[..250];
            await _db.ExecuteAsync(
                $"UPDATE dbo.vt_clientes SET pa_direccion = @Dir, pa_fechaMod = GETDATE(), pa_usuarioModifico = @IdUsuario WHERE pa_codigo = @IdCliente AND {AlcancePadron};",
                new { IdCliente = idCliente, Dir = texto, IdUsuario = UsuarioPadron.ToString(), UsuarioPadron, LocalidadPadron = _session.Localidad });
        }

        return true;
    }

    private bool _tipoSangrePreparado;

    private async Task PrepararTipoSangreAsync()
    {
        if (_tipoSangrePreparado) return;

        await _db.ExecuteAsync("""
            IF COL_LENGTH('dbo.vt_pacientes', 'mas_tipo_sangre') IS NULL
                OR OBJECT_ID('dbo.vt_tipos_sangre_especie', 'U') IS NULL
            BEGIN
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @Resultado int;
                EXEC @Resultado = sys.sp_getapplock @Resource = 'vt_pacientes.mas_tipo_sangre',
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @Resultado < 0
                    THROW 50001, 'No se pudo preparar el campo de tipo de sangre.', 1;
                IF COL_LENGTH('dbo.vt_pacientes', 'mas_tipo_sangre') IS NULL
                    ALTER TABLE dbo.vt_pacientes ADD mas_tipo_sangre nvarchar(50) NULL;
                IF OBJECT_ID('dbo.vt_tipos_sangre_especie', 'U') IS NULL
                    CREATE TABLE dbo.vt_tipos_sangre_especie (
                        id int IDENTITY(1,1) NOT NULL,
                        especie_id int NOT NULL,
                        tipo_sangre nvarchar(50) COLLATE Latin1_General_100_CI_AS NOT NULL,
                        estado char(1) NOT NULL CONSTRAINT DF_vt_tipos_sangre_estado DEFAULT ('A'),
                        es_predeterminado bit NOT NULL CONSTRAINT DF_vt_tipos_sangre_pred DEFAULT (0),
                        idEmpresa int NULL,
                        CONSTRAINT PK_vt_tipos_sangre_especie PRIMARY KEY (id)
                    );
                ELSE
                BEGIN
                    IF COL_LENGTH('dbo.vt_tipos_sangre_especie', 'id') IS NULL
                        ALTER TABLE dbo.vt_tipos_sangre_especie ADD id int IDENTITY(1,1) NOT NULL;
                    IF COL_LENGTH('dbo.vt_tipos_sangre_especie', 'estado') IS NULL
                        ALTER TABLE dbo.vt_tipos_sangre_especie ADD estado char(1) NOT NULL CONSTRAINT DF_vt_tipos_sangre_estado DEFAULT ('A');
                    IF COL_LENGTH('dbo.vt_tipos_sangre_especie', 'es_predeterminado') IS NULL
                        ALTER TABLE dbo.vt_tipos_sangre_especie ADD es_predeterminado bit NOT NULL CONSTRAINT DF_vt_tipos_sangre_pred DEFAULT (0);
                    IF COL_LENGTH('dbo.vt_tipos_sangre_especie', 'idEmpresa') IS NULL
                        ALTER TABLE dbo.vt_tipos_sangre_especie ADD idEmpresa int NULL;
                END;
                COMMIT TRANSACTION;
            END;
            """);
        _tipoSangrePreparado = true;
    }

    public async Task<List<string>> ObtenerTiposSangrePorEspecieAsync(int especie)
    {
        if (especie <= 0) return [];
        await PrepararTipoSangreAsync();
        var empresa = await _db.ExecuteScalarAsync<int?>(
            AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser }) ?? AlcanceEmpresaClinica.EmpresaHistorica;
        var filtroEmpresaTs = await AlcanceEmpresaClinica.FiltroCatalogoAsync(_db, "vt_tipos_sangre_especie", "ts");
        var filtroEmpresaPac = await AlcanceEmpresaClinica.FiltroCatalogoAsync(_db, "vt_pacientes", "p");
        // Manual Veterinario Merck: sistema AB felino y tipificación DEA 1 canina.
        return (await _db.QueryAsync<string>($"""
            SELECT ts.tipo_sangre COLLATE DATABASE_DEFAULT
            FROM dbo.vt_tipos_sangre_especie ts
            WHERE ts.especie_id = @Especie
              AND ISNULL(ts.estado, 'A') = 'A'
              AND ({filtroEmpresaTs})
            UNION
            SELECT TRIM(p.mas_tipo_sangre) COLLATE DATABASE_DEFAULT
            FROM dbo.vt_pacientes p
            WHERE p.mas_especie = @Especie
              AND NULLIF(TRIM(p.mas_tipo_sangre), '') IS NOT NULL
              AND ({filtroEmpresaPac})
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.vt_tipos_sangre_especie ts
                  WHERE ts.especie_id = @Especie
                    AND ts.tipo_sangre COLLATE DATABASE_DEFAULT = TRIM(p.mas_tipo_sangre) COLLATE DATABASE_DEFAULT
                    AND ({filtroEmpresaTs})
                    AND ISNULL(ts.estado, 'A') = 'I'
              )
            UNION
            SELECT tipos.tipo_sangre COLLATE DATABASE_DEFAULT
            FROM dbo.vt_especie e
            CROSS APPLY (VALUES
                (N'canino', N'DEA 1 positivo'),
                (N'canino', N'DEA 1 positivo débil'),
                (N'canino', N'DEA 1 negativo'),
                (N'felino', N'A'),
                (N'felino', N'B'),
                (N'felino', N'AB')
            ) tipos(grupo, tipo_sangre)
            WHERE e.especie_id = @Especie
                AND tipos.grupo = CASE
                    WHEN LOWER(TRIM(e.especie_descripcion)) IN
                        (N'canino', N'caninos', N'perro', N'perros', N'canis lupus familiaris', N'canis familiaris') THEN N'canino'
                    WHEN LOWER(TRIM(e.especie_descripcion)) IN
                        (N'felino', N'felinos', N'gato', N'gatos', N'felis catus') THEN N'felino'
                END
                AND NOT EXISTS (
                    SELECT 1 FROM dbo.vt_tipos_sangre_especie ts
                    WHERE ts.especie_id = e.especie_id
                      AND ts.tipo_sangre COLLATE DATABASE_DEFAULT = tipos.tipo_sangre COLLATE DATABASE_DEFAULT
                      AND ({filtroEmpresaTs})
                )
            ORDER BY 1
            """, new { Especie = especie, Empresa = empresa })).ToList();
    }

    private const string RegistrarTipoSangreSql = """

        IF @Guardado > 0 AND (@TipoSangre IS NOT NULL OR @LimpiarTipoSangre = 1) AND NOT EXISTS (
            SELECT 1
            FROM dbo.vt_pacientes
            WHERE mas_nhcl = @PacienteGuardado
              AND ISNULL(mas_tipo_sangre, N'') COLLATE Latin1_General_100_BIN2 =
                  ISNULL(@TipoSangre, N'') COLLATE Latin1_General_100_BIN2
        )
            THROW 50002, 'El tipo de sangre no quedó guardado en la ficha del paciente.', 1;

        IF @Guardado > 0 AND @MasEspecie > 0 AND NULLIF(@TipoSangre, '') IS NOT NULL
            INSERT INTO dbo.vt_tipos_sangre_especie (especie_id, tipo_sangre, idEmpresa)
            SELECT @MasEspecie, @TipoSangre, @EmpresaRegistro
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.vt_tipos_sangre_especie WITH (UPDLOCK, HOLDLOCK)
                WHERE especie_id = @MasEspecie
                  AND tipo_sangre COLLATE DATABASE_DEFAULT = @TipoSangre COLLATE DATABASE_DEFAULT
                  AND (idEmpresa = @EmpresaRegistro OR (idEmpresa IS NULL AND @EmpresaRegistro = 1))
            );
        COMMIT TRANSACTION;
        SELECT @Guardado;
        """;

    public async Task<string?> ObtenerTipoSangreMascotaAsync(int idOrden, int nhcl)
    {
        await PrepararTipoSangreAsync();
        return await _db.ExecuteScalarAsync<string?>("""
            SELECT p.mas_tipo_sangre
            FROM dbo.vt_pacientes p
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_nhcl = p.mas_nhcl
            WHERE o.ordenAten_id = @IdOrden AND p.mas_nhcl = @Nhcl
            """, new { IdOrden = idOrden, Nhcl = nhcl });
    }

    public async Task<List<PacienteMascotaDto>> ObtenerMascotasPorClienteAsync(int idCliente)
    {
        await PrepararTipoSangreAsync();
        const string sql = @"
            SELECT
                p.mas_nhcl AS MasNhcl,
                ISNULL(p.mas_folioEmpresa,0) AS MasFolioEmpresa,
                ISNULL(p.mas_idcliente, 0) AS MasIdCliente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS ClienteTelefono,
                RTRIM(ISNULL(p.mas_nombre, '')) AS MasNombre,
                p.mas_tipo_sangre AS MasTipoSangre,
                RTRIM(ISNULL(p.mas_origen, 'M')) AS MasOrigen,
                CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 2 WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 1 ELSE 3 END AS MasSexo,
                RTRIM(ISNULL(s.sexo, CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra' WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho' ELSE 'Indeterminado' END)) AS SexoDescripcion,
                CASE WHEN RTRIM(ISNULL(p.mas_castrado, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS MasCastrado,
                ISNULL(p.mas_especie, 1) AS MasEspecie,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS EspecieDescripcion,
                ISNULL(p.mas_raza, 1) AS MasRaza,
                RTRIM(ISNULL(r.des_raza, '')) AS RazaDescripcion,
                RTRIM(ISNULL(p.mas_otros, '')) AS MasOtros,
                RTRIM(ISNULL(p.mas_microchip, '')) AS MasMicrochip,
                ISNULL(p.mas_fechanace, GETDATE()) AS MasFechaNace,
                RTRIM(ISNULL(p.mas_observacion, '')) AS MasObservacion,
                RTRIM(ISNULL(p.mas_estado, 'A')) AS MasEstado,
                RTRIM(ISNULL(p.mas_colortriaje, 'green')) AS MasColorTriaje,
                CAST(CASE WHEN CONVERT(VARCHAR(10), ISNULL(p.fallecido, 0)) IN ('1','True','TRUE') THEN 1 ELSE 0 END AS BIT) AS Fallecido,
                p.fechafallecido AS FechaFallecido,
                p.motivofallece AS MotivoFallece,
                p.tue_clase AS TueClase,
                RTRIM(ISNULL(p.tue_otraclase, '')) AS TueOtraClase,
                CAST(ISNULL(p.tue_peso, 0) AS VARCHAR(30)) AS TuePeso,
                CAST(ISNULL(p.tue_cientifico, 0) AS VARCHAR(50)) AS TueCientifico,
                p.tue_categoria AS TueCategoria,
                RTRIM(ISNULL(p.tue_otracategoria, '')) AS TueOtraCategoria,
                p.tue_formaobtension AS TueFormaObtencion,
                RTRIM(ISNULL(p.tue_otraobtension, '')) AS TueOtraObtencion,
                RTRIM(ISNULL(p.tue_region, '')) AS TueRegion,
                p.tue_provincia AS TueProvincia,
                p.tue_ciudad AS TueCiudad,
                RTRIM(ISNULL(p.tue_sectorbarrio, '')) AS TueSectorBarrio
            FROM vt_pacientes p
            LEFT JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_sexo s ON RTRIM(p.mas_sexo) = RTRIM(s.id)
            LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
            WHERE p.mas_idcliente = @IdCliente AND p.mas_estado = 'A' AND c.pa_codigo IN (SELECT pa_codigo FROM dbo.vt_clientes WHERE " + AlcancePadron + @")
              AND (p.idEmpresa IS NULL OR p.idEmpresa = " + EmpresaPadron + @")
            ORDER BY p.mas_nhcl DESC;";

        try
        {
            var result = (await _db.QueryAsync<PacienteMascotaDto>(sql, new { IdCliente = idCliente, UsuarioPadron, LocalidadPadron = _session.Localidad })).ToList();
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando pacientes del propietario en SQL Server");
            throw;
        }
    }

    public async Task<List<PacienteMascotaDto>> BuscarMascotasAsync(string filtro, string origen = "", bool soloNombreNhcl = false)
    {
        await PrepararTipoSangreAsync();
        var filtroLimpio = filtro?.Trim() ?? string.Empty;
        var origenLimpio = origen?.Trim() ?? string.Empty;
        var filtroWhere = string.IsNullOrEmpty(filtroLimpio)
            ? string.Empty
            : soloNombreNhcl
                ? "AND (p.mas_nombre LIKE '%' + @Filtro + '%' OR c.pa_apellidos LIKE '%' + @Filtro + '%' OR c.pa_nombres LIKE '%' + @Filtro + '%' OR CAST(p.mas_folioEmpresa AS VARCHAR) = @Filtro)"
                : "AND (p.mas_nombre LIKE '%' + @Filtro + '%' OR c.pa_apellidos LIKE '%' + @Filtro + '%' OR c.pa_cedula LIKE '%' + @Filtro + '%' OR CAST(p.mas_folioEmpresa AS VARCHAR) = @Filtro)";
        var origenWhere = string.IsNullOrEmpty(origenLimpio)
            ? string.Empty
            : "AND p.mas_origen = @Origen";

        string sql = $@"
            DECLARE @EmpresaPadron INT = (
                SELECT TOP 1 u.idEmpresa
                FROM dbo.vt_usuarioContexto u
                JOIN dbo.EMPRESA e ON e.idEmpresa = u.idEmpresa AND e.estado = 1
                WHERE u.user_numero = @UsuarioPadron AND u.user_estado = 'A'
            );
            DECLARE @PermiteNull BIT = CASE WHEN EXISTS (
                SELECT 1 FROM dbo.vt_usuarios u WHERE u.user_numero = @UsuarioPadron
                AND u.user_estado = 'A' AND u.user_tipouser_numero = 1 AND LOWER(RTRIM(u.user_login)) = 'admin'
                AND NOT EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = @LocalidadPadron
                    AND l.idEmpresa IS NOT NULL AND (u.idEmpresa IS NULL OR l.idEmpresa <> u.idEmpresa))
            ) THEN 1 ELSE 0 END;

            SELECT TOP 100
                p.mas_nhcl AS MasNhcl,
                ISNULL(p.mas_folioEmpresa,0) AS MasFolioEmpresa,
                ISNULL(p.mas_idcliente, 0) AS MasIdCliente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS ClienteTelefono,
                RTRIM(ISNULL(p.mas_nombre, '')) AS MasNombre,
                p.mas_tipo_sangre AS MasTipoSangre,
                RTRIM(ISNULL(p.mas_origen, 'M')) AS MasOrigen,
                CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 2 WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 1 ELSE 3 END AS MasSexo,
                RTRIM(ISNULL(s.sexo, CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra' WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho' ELSE 'Indeterminado' END)) AS SexoDescripcion,
                CASE WHEN RTRIM(ISNULL(p.mas_castrado, 'N')) = 'S' THEN 'SI' ELSE 'NO' END AS MasCastrado,
                ISNULL(p.mas_especie, 1) AS MasEspecie,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS EspecieDescripcion,
                ISNULL(p.mas_raza, 1) AS MasRaza,
                RTRIM(ISNULL(r.des_raza, '')) AS RazaDescripcion,
                RTRIM(ISNULL(p.mas_otros, '')) AS MasOtros,
                RTRIM(ISNULL(p.mas_microchip, '')) AS MasMicrochip,
                ISNULL(p.mas_fechanace, GETDATE()) AS MasFechaNace,
                RTRIM(ISNULL(p.mas_observacion, '')) AS MasObservacion,
                RTRIM(ISNULL(p.mas_estado, 'A')) AS MasEstado,
                RTRIM(ISNULL(p.mas_colortriaje, 'green')) AS MasColorTriaje,
                CAST(CASE WHEN CONVERT(VARCHAR(10), ISNULL(p.fallecido, 0)) IN ('1','True','TRUE') THEN 1 ELSE 0 END AS BIT) AS Fallecido,
                p.fechafallecido AS FechaFallecido,
                p.motivofallece AS MotivoFallece,
                p.tue_clase AS TueClase,
                RTRIM(ISNULL(p.tue_otraclase, '')) AS TueOtraClase,
                CAST(ISNULL(p.tue_peso, 0) AS VARCHAR(30)) AS TuePeso,
                CAST(ISNULL(p.tue_cientifico, 0) AS VARCHAR(50)) AS TueCientifico,
                p.tue_categoria AS TueCategoria,
                RTRIM(ISNULL(p.tue_otracategoria, '')) AS TueOtraCategoria,
                p.tue_formaobtension AS TueFormaObtencion,
                RTRIM(ISNULL(p.tue_otraobtension, '')) AS TueOtraObtencion,
                RTRIM(ISNULL(p.tue_region, '')) AS TueRegion,
                p.tue_provincia AS TueProvincia,
                p.tue_ciudad AS TueCiudad,
                RTRIM(ISNULL(p.tue_sectorbarrio, '')) AS TueSectorBarrio
            FROM vt_pacientes p
            INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_sexo s ON RTRIM(p.mas_sexo) = RTRIM(s.id)
            LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
            WHERE p.mas_estado = 'A'
              AND (c.idEmpresa = @EmpresaPadron OR (@PermiteNull = 1 AND c.idEmpresa IS NULL))
              AND (p.idEmpresa IS NULL OR p.idEmpresa = @EmpresaPadron)
              {origenWhere}
              {filtroWhere}
            ORDER BY p.mas_nhcl DESC;";

        try
        {
            var result = (await _db.QueryAsync<PacienteMascotaDto>(sql, new
            {
                Filtro = filtroLimpio,
                Origen = origenLimpio, UsuarioPadron, LocalidadPadron = _session.Localidad
            })).ToList();
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando pacientes en SQL Server");
            throw;
        }
    }

    public async Task<int> GuardarMascotaAsync(PacienteMascotaDto mascota, int idUsuario)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            throw new UnauthorizedAccessException("El usuario no corresponde a la sesión clínica.");
        if (mascota.MasNhcl == 0 && await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.vt_clientes WHERE pa_codigo = @IdCliente AND pa_estado = 'A' AND " + AlcancePadron,
            new { IdCliente = mascota.MasIdCliente, UsuarioPadron, LocalidadPadron = _session.Localidad }) == 0)
            throw new InvalidOperationException("El propietario no pertenece a la empresa de la sesión.");

        var empresaRegistro = await AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(_db, _session.IdUser, _session.Localidad);
        if (empresaRegistro <= 0) throw new UnauthorizedAccessException("Empresa no válida.");

        var tipoSangre = mascota.MasTipoSangre is { } valor && !string.IsNullOrWhiteSpace(valor)
            ? string.Join(" ", valor.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            : null;
        if (mascota.CapturaManualTipoSangre && string.IsNullOrWhiteSpace(tipoSangre))
            throw new InvalidOperationException("Escribe el tipo de sangre antes de guardar, o selecciona Sin registrar.");
        if (tipoSangre?.Length > 50)
            throw new InvalidOperationException("El tipo de sangre admite hasta 50 caracteres.");

        await PrepararTipoSangreAsync();
        try
        {
            if (mascota.Fallecido && mascota.MotivoFallece == -1)
            {
                string motivoOtro = mascota.MotivoFalleceOtro.Trim();
                if (string.IsNullOrWhiteSpace(motivoOtro))
                    throw new InvalidOperationException("Debe ingresar el motivo de muerte.");

                mascota.MotivoFallece = await _db.ExecuteScalarAsync<int>(@"
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;

                    DECLARE @Sec INT;
                    SELECT TOP (1) @Sec=sec
                    FROM vt_motivomuerte WITH (TABLOCKX, HOLDLOCK)
                    WHERE idEmpresa = @Empresa AND UPPER(LTRIM(RTRIM(motivo)))=UPPER(@Motivo);

                    IF @Sec IS NULL
                    BEGIN
                        SELECT @Sec=ISNULL(MAX(sec), 0) + 1 FROM vt_motivomuerte;
                        INSERT INTO vt_motivomuerte (sec, motivo, estado, idEmpresa)
                        VALUES (@Sec, @Motivo, 'A', @Empresa);
                    END
                    ELSE
                        UPDATE vt_motivomuerte SET estado='A' WHERE sec=@Sec AND idEmpresa = @Empresa;

                    COMMIT TRANSACTION;
                    SELECT @Sec;", new { Motivo = motivoOtro, Empresa = empresaRegistro });
            }

            if (!string.IsNullOrWhiteSpace(mascota.MasNombre))
            {
                mascota.MasNombre = mascota.MasNombre.Trim().ToUpperInvariant();
            }
            if (mascota.MasFechaNace.Date > DateTime.Today)
            {
                mascota.MasFechaNace = DateTime.Today;
            }
            string sexoChar = mascota.MasSexo == 2 ? "H" : (mascota.MasSexo == 1 ? "M" : "I");
            string castradoChar = mascota.MasCastrado?.Trim().ToUpperInvariant().StartsWith("S") == true ? "S" : "N";
            decimal? tuePesoVal = decimal.TryParse(mascota.TuePeso, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : null;
            int? tueCientificoVal = int.TryParse(mascota.TueCientifico, out var c) ? c : null;

            if (mascota.MasNhcl == 0)
            {
                const string insertSql = @"
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;
                    IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                    BEGIN
                        DECLARE @EmpresaLimite int = " + EmpresaPadron + @";
                        EXEC sys.sp_executesql N'
                            IF EXISTS (SELECT 1 FROM dbo.VT_SUSCRIPCION_COMPRA WITH (UPDLOCK,HOLDLOCK)
                                WHERE IdEmpresa=@Empresa AND [Plan]=''gratuito'')
                               AND (SELECT COUNT(*) FROM dbo.vt_pacientes WHERE idEmpresa=@Empresa) >= 20
                                THROW 51000, ''El plan Gratuito permite hasta 20 pacientes. Mejora tu suscripción.'', 1;',
                            N'@Empresa int', @Empresa=@EmpresaLimite;
                    END;
                    INSERT INTO vt_pacientes (
                        mas_idcliente, mas_nombre, mas_sexo, mas_castrado, mas_especie, mas_tipo_sangre,
                        mas_raza, mas_otros, mas_fechanace, mas_observacion, mas_estado,
                        mas_fechaingreso, mas_ultimamodi, mas_usuariomodi, mas_origen, mas_colortriaje,
                        mas_microchip, fallecido, fechafallecido, motivofallece,
                        tue_clase, tue_otraclase, tue_peso, tue_cientifico, tue_categoria,
                        tue_otracategoria, tue_formaobtension, tue_otraobtension, tue_region,
                        tue_sectorbarrio, tue_provincia, tue_ciudad, idEmpresa
                    )
                    VALUES (
                        @MasIdCliente, @MasNombre, @MasSexo, @MasCastrado, @MasEspecie, NULLIF(@TipoSangre, ''),
                        @MasRaza, @MasOtros, @MasFechaNace, @MasObservacion, 'A',
                        GETDATE(), GETDATE(), @IdUsuario, @MasOrigen, @MasColorTriaje,
                        @MasMicrochip, @Fallecido, @FechaFallecido, @MotivoFallece,
                        @TueClase, @TueOtraClase, @TuePeso, @TueCientifico, @TueCategoria,
                        @TueOtraCategoria, @TueFormaObtencion, @TueOtraObtencion, @TueRegion,
                        @TueSectorBarrio, @TueProvincia, @TueCiudad, " + EmpresaPadron + @"
                    );
                    DECLARE @Guardado int = CAST(SCOPE_IDENTITY() AS int);
                    DECLARE @PacienteGuardado int = @Guardado;
                    DECLARE @EmpresaRegistro int = " + EmpresaPadron + @";
                    " + RegistrarTipoSangreSql;

                int nuevoNhcl = await _db.ExecuteScalarAsync<int>(insertSql, new
                {
                    mascota.MasIdCliente,
                    mascota.MasNombre,
                    TipoSangre = tipoSangre,
                    mascota.LimpiarTipoSangre,
                    MasSexo = sexoChar,
                    MasCastrado = castradoChar,
                    mascota.MasEspecie,
                    mascota.MasRaza,
                    mascota.MasOtros,
                    mascota.MasMicrochip,
                    mascota.MasFechaNace,
                    mascota.MasObservacion,
                    IdUsuario = UsuarioPadron.ToString(), UsuarioPadron, LocalidadPadron = _session.Localidad,
                    mascota.MasOrigen,
                    mascota.MasColorTriaje,
                    mascota.Fallecido,
                    FechaFallecido = mascota.Fallecido ? mascota.FechaFallecido : null,
                    MotivoFallece = mascota.Fallecido ? mascota.MotivoFallece : null,
                    mascota.TueClase,
                    mascota.TueOtraClase,
                    TuePeso = tuePesoVal,
                    TueCientifico = tueCientificoVal,
                    mascota.TueCategoria,
                    mascota.TueOtraCategoria,
                    mascota.TueFormaObtencion,
                    mascota.TueOtraObtencion,
                    mascota.TueRegion,
                    mascota.TueSectorBarrio,
                    mascota.TueProvincia,
                    mascota.TueCiudad
                });
                if (nuevoNhcl > 0) return nuevoNhcl;
            }
            else
            {
                const string updateSql = @"
                    SET XACT_ABORT ON;
                    BEGIN TRANSACTION;
                    UPDATE vt_pacientes SET
                        mas_nombre = @MasNombre,
                        mas_tipo_sangre = CASE
                            WHEN @LimpiarTipoSangre = 1 THEN NULL
                            ELSE COALESCE(NULLIF(@TipoSangre, ''), mas_tipo_sangre)
                        END,
                        mas_sexo = @MasSexo,
                        mas_castrado = @MasCastrado,
                        mas_especie = @MasEspecie,
                        mas_raza = @MasRaza,
                        mas_otros = @MasOtros,
                        mas_fechanace = @MasFechaNace,
                        mas_observacion = @MasObservacion,
                        mas_ultimamodi = GETDATE(),
                        mas_usuariomodi = @IdUsuario,
                        mas_origen = @MasOrigen,
                        mas_colortriaje = @MasColorTriaje,
                        mas_microchip = @MasMicrochip,
                        fallecido = @Fallecido,
                        fechafallecido = @FechaFallecido,
                        motivofallece = @MotivoFallece,
                        tue_clase = @TueClase,
                        tue_otraclase = @TueOtraClase,
                        tue_peso = @TuePeso,
                        tue_cientifico = @TueCientifico,
                        tue_categoria = @TueCategoria,
                        tue_otracategoria = @TueOtraCategoria,
                        tue_formaobtension = @TueFormaObtencion,
                        tue_otraobtension = @TueOtraObtencion,
                        tue_region = @TueRegion,
                        tue_sectorbarrio = @TueSectorBarrio,
                        tue_provincia = @TueProvincia,
                        tue_ciudad = @TueCiudad
                    WHERE mas_nhcl = @MasNhcl AND mas_idcliente IN (SELECT pa_codigo FROM dbo.vt_clientes WHERE " + AlcancePadron + @")
                      AND (idEmpresa IS NULL OR idEmpresa = " + EmpresaPadron + @");
                    DECLARE @Guardado int = @@ROWCOUNT;
                    DECLARE @PacienteGuardado int = @MasNhcl;
                    DECLARE @EmpresaRegistro int = " + EmpresaPadron + @";" + RegistrarTipoSangreSql;

                int rows = await _db.ExecuteScalarAsync<int>(updateSql, new
                {
                    mascota.MasNhcl,
                    mascota.MasNombre,
                    TipoSangre = tipoSangre,
                    mascota.LimpiarTipoSangre,
                    MasSexo = sexoChar,
                    MasCastrado = castradoChar,
                    mascota.MasEspecie,
                    mascota.MasRaza,
                    mascota.MasOtros,
                    mascota.MasMicrochip,
                    mascota.MasFechaNace,
                    mascota.MasObservacion,
                    IdUsuario = UsuarioPadron.ToString(), UsuarioPadron, LocalidadPadron = _session.Localidad,
                    mascota.MasOrigen,
                    mascota.MasColorTriaje,
                    mascota.Fallecido,
                    FechaFallecido = mascota.Fallecido ? mascota.FechaFallecido : null,
                    MotivoFallece = mascota.Fallecido ? mascota.MotivoFallece : null,
                    mascota.TueClase,
                    mascota.TueOtraClase,
                    TuePeso = tuePesoVal,
                    TueCientifico = tueCientificoVal,
                    mascota.TueCategoria,
                    mascota.TueOtraCategoria,
                    mascota.TueFormaObtencion,
                    mascota.TueOtraObtencion,
                    mascota.TueRegion,
                    mascota.TueSectorBarrio,
                    mascota.TueProvincia,
                    mascota.TueCiudad
                });
                if (rows > 0) return mascota.MasNhcl;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar paciente/mascota en SQL Server");
            throw;
        }

        throw new InvalidOperationException("SQL Server no confirmó el guardado del paciente.");
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerEspeciesAsync()
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>(
                $"SELECT especie_id AS Id, especie_descripcion AS Descripcion FROM vt_especie e CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa WHERE especie_estado = 'A' AND {FiltroCatalogoClinico("especies", "e", "especie_id")} ORDER BY especie_descripcion",
                new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando especies en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerRazasPorEspecieAsync(int idEspecie)
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>(
                $"""
                SELECT r.id_raza AS Id, UPPER(r.des_raza) AS Descripcion, r.id_especie AS IdPadre
                FROM vt_razas r JOIN vt_especie e ON e.especie_id = r.id_especie
                CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                WHERE r.id_especie = @IdEspecie AND r.estado = 'A'
                  AND {FiltroCatalogoClinico("razas", "r", "id_raza")}
                  AND {FiltroCatalogoClinico("especies", "e", "especie_id")}
                ORDER BY r.des_raza
                """, new { IdEspecie = idEspecie, UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando razas en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerColoresAsync()
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>(
                $"SELECT id AS Id, color AS Descripcion FROM vt_color WHERE (idEmpresa IS NULL OR idEmpresa IN ({AlcanceEmpresaClinica.Empresa})) ORDER BY color", new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando colores en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerSexosAsync()
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>(
                "SELECT CASE WHEN RTRIM(id) = 'M' THEN 1 WHEN RTRIM(id) = 'H' THEN 2 ELSE 3 END AS Id, RTRIM(sexo) AS Descripcion FROM vt_sexo ORDER BY id DESC")).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando sexos en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerClasesTueriAsync()
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>(
                $"SELECT id_clas AS Id, des_clas AS Descripcion FROM vt_clase c CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa WHERE {FiltroCatalogoClinico("clases", "c", "id_clas")} ORDER BY des_clas",
                new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando clases TUERI en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerCategoriasIngresoTueriAsync() =>
        (await _db.QueryAsync<CatalogoItemGenericoDto>(
            $"SELECT id AS Id, RTRIM(ingreso) AS Descripcion FROM vt_ingreso i CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa WHERE estado='A' AND {FiltroCatalogoClinico("categorias-ingreso", "i", "id")} ORDER BY ingreso",
            new { UsuarioEmpresa = _session.IdUser })).ToList();

    private static string FiltroCatalogoClinico(string tipo, string alias, string columna) =>
        AlcanceEmpresaClinica.FiltroCatalogo(alias, "empresa.idEmpresa",
            AdministracionClinicaService.FiltroPredeterminado(tipo, $"{alias}.{columna}"));

    public async Task<List<CatalogoItemGenericoDto>> ObtenerFormasObtencionTueriAsync() =>
        (await _db.QueryAsync<CatalogoItemGenericoDto>(
            $"SELECT id AS Id, RTRIM(obtension) AS Descripcion FROM vt_obtension WHERE estado='A' AND (idEmpresa IS NULL OR idEmpresa IN ({AlcanceEmpresaClinica.Empresa})) ORDER BY obtension", new { UsuarioEmpresa = _session.IdUser })).ToList();

    public async Task<List<CatalogoItemGenericoDto>> ObtenerNombresCientificosAsync(int? idClase = null) =>
        (await _db.QueryAsync<CatalogoItemGenericoDto>($@"
            SELECT id AS Id, RTRIM(nombre_cientifico) +
                CASE WHEN NULLIF(RTRIM(ISNULL(nombre_comun,'')), '') IS NULL THEN '' ELSE ' / ' + RTRIM(nombre_comun) END AS Descripcion
            FROM vt_nombres_cientificos n
            WHERE estado_cientifico='A' AND (@IdClase IS NULL OR clas_id=@IdClase)
              AND (n.idEmpresa IS NULL OR n.idEmpresa IN ({AlcanceEmpresaClinica.Empresa}))
              AND EXISTS (SELECT 1 FROM vt_clase c CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                WHERE c.id_clas = n.clas_id AND {FiltroCatalogoClinico("clases", "c", "id_clas")})
            ORDER BY nombre_cientifico", new { IdClase = idClase, UsuarioEmpresa = _session.IdUser })).ToList();

    public async Task<List<CatalogoItemGenericoDto>> ObtenerMotivosMuerteAsync()
    {
        if (!_session.IsAuthenticated) return [];
        var empresa = await AlcanceFacturacionVeterinaria.ObtenerEmpresaAsync(_db, _session.IdUser, _session.Localidad);
        if (empresa <= 0) return [];
        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @Motivos TABLE (motivo VARCHAR(200));
            INSERT INTO @Motivos (motivo) VALUES
                ('Accidente'),
                ('Causa desconocida'),
                ('Complicaciones posoperatorias'),
                ('Enfermedad crónica'),
                ('Enfermedad infecciosa'),
                ('Enfermedad terminal'),
                ('Envenenamiento o intoxicación'),
                ('Eutanasia humanitaria'),
                ('Falla multiorgánica'),
                ('Muerte natural por edad avanzada'),
                ('Paro cardiorrespiratorio'),
                ('Traumatismo grave');

            UPDATE existente
            SET estado='A'
            FROM vt_motivomuerte existente
            INNER JOIN @Motivos requerido
                ON UPPER(LTRIM(RTRIM(existente.motivo)))=UPPER(requerido.motivo)
            WHERE existente.idEmpresa IS NULL AND ISNULL(existente.estado, 'I')<>'A';

            DECLARE @MaxSec INT;
            SELECT @MaxSec=ISNULL(MAX(sec), 0)
            FROM vt_motivomuerte WITH (TABLOCKX, HOLDLOCK);

            ;WITH Faltantes AS
            (
                SELECT requerido.motivo
                FROM @Motivos requerido
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM vt_motivomuerte existente
                    WHERE existente.idEmpresa IS NULL AND UPPER(LTRIM(RTRIM(existente.motivo)))=UPPER(requerido.motivo))
            )
            INSERT INTO vt_motivomuerte (sec, motivo, estado)
            SELECT @MaxSec + ROW_NUMBER() OVER (ORDER BY motivo), motivo, 'A'
            FROM Faltantes;

            COMMIT TRANSACTION;

            SELECT sec AS Id, RTRIM(motivo) AS Descripcion
            FROM vt_motivomuerte
            WHERE estado='A' AND (idEmpresa = @Empresa OR (idEmpresa IS NULL AND (EXISTS (SELECT 1 FROM @Motivos base WHERE UPPER(LTRIM(RTRIM(vt_motivomuerte.motivo)))=UPPER(base.motivo)) OR EXISTS (SELECT 1 FROM dbo.vt_pacientes p WHERE p.motivofallece = vt_motivomuerte.sec AND p.idEmpresa = @Empresa))))
            ORDER BY motivo;";

        return (await _db.QueryAsync<CatalogoItemGenericoDto>(sql, new { Empresa = empresa })).ToList();
    }

    // =========================================================================
    // 2. RECEPCIÓN Y ÓRDENES DE ATENCIÓN (vt_OrdenesMenu)
    // =========================================================================

    public async Task<List<CatalogoItemGenericoDto>> ObtenerEspecialidadesAsync()
    {
        try
        {
            return (await _db.QueryAsync<CatalogoItemGenericoDto>($@"
                SELECT 
                    es_id AS Id, 
                    RTRIM(ISNULL(es_codigo, '')) AS Codigo,
                    RTRIM(es_descripcion) AS Descripcion,
                    CASE WHEN UPPER(RTRIM(ISNULL(es_servicio, ''))) = 'S' THEN 1 ELSE 0 END AS RequiereTriaje
                FROM vt_especialidades e
                CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                WHERE ISNULL(es_estado, 'A') = 'A' AND {FiltroCatalogoClinico("especialidades", "e", "es_id")}
                ORDER BY es_descripcion", new { UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando especialidades en SQL Server");
            throw;
        }
    }

    private int ResolverLocalidadActiva(int? idLocalidad = null) =>
        idLocalidad.GetValueOrDefault() > 0
            ? idLocalidad!.Value
            : (_session.Localidad > 0 ? _session.Localidad : 1);

    private async Task<bool> MedicoAtiendeEnLocalidadAsync(int idMedico, int idLocalidad)
    {
        if (idMedico <= 0 || idLocalidad <= 0) return false;
        if (_session.EsAdministrador && idMedico == _session.IdUser &&
            await PuedeUsarSucursalAgendaAsync(idLocalidad)) return true;

        return await _db.ExecuteScalarAsync<int>(@"
            SELECT COUNT(1)
            FROM vt_usuarios u
            JOIN vt_localidades l ON l.loc_id = @IdLocalidad AND l.idEmpresa = u.idEmpresa
            WHERE u.user_numero = @IdMedico
              AND u.user_estado = 'A'
              AND (
                  EXISTS (
                      SELECT 1 FROM vt_horariosMedicos h
                      WHERE h.hr_iduser = u.user_numero
                        AND h.hr_localidad = @IdLocalidad
                  )
                  OR (
                      NOT EXISTS (
                          SELECT 1 FROM vt_horariosMedicos programado
                          WHERE programado.hr_iduser = u.user_numero
                            AND programado.hr_localidad > 0
                      )
                      AND EXISTS (
                          SELECT 1 FROM vt_usuarioLocalidades ul
                          WHERE ul.ul_idUsuario = u.user_numero
                            AND ul.ul_idLocalidad = @IdLocalidad
                            AND ISNULL(ul.ul_estado, 'A') = 'A'
                      )
                  )
              )", new { IdMedico = idMedico, IdLocalidad = idLocalidad }) > 0;
    }

    private async Task<bool> EnfermeroAtiendeEnLocalidadAsync(int idEnfermero, int idLocalidad)
    {
        if (idEnfermero <= 0 || idLocalidad <= 0) return false;

        return await _db.ExecuteScalarAsync<int>(@"
            SELECT COUNT(1)
            FROM vt_usuarios u
            JOIN vt_localidades l ON l.loc_id = @IdLocalidad AND l.idEmpresa = u.idEmpresa
            WHERE u.user_numero = @IdEnfermero
              AND u.user_estado = 'A'
              AND EXISTS (
                  SELECT 1 FROM vt_usuarioLocalidades ul
                  WHERE ul.ul_idUsuario = u.user_numero
                    AND ul.ul_idLocalidad = @IdLocalidad
                    AND ISNULL(ul.ul_estado, 'A') = 'A'
              )", new { IdEnfermero = idEnfermero, IdLocalidad = idLocalidad }) > 0;
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerMedicosPorEspecialidadAsync(int idEspecialidad, int? idLocalidad = null)
    {
        int localidadObjetivo = ResolverLocalidadActiva(idLocalidad);
        if (!await PuedeUsarSucursalAgendaAsync(localidadObjetivo)) return [];
        try
        {
            var medicos = (await _db.QueryAsync<CatalogoItemGenericoDto>(@"
                SELECT DISTINCT u.user_numero AS Id, RTRIM(u.user_nombre) AS Descripcion, ISNULL(u.user_esp_numero, 0) AS IdPadre
                FROM vt_usuarios u
                JOIN vt_localidades sede ON sede.loc_id = @IdLocalidad AND sede.idEmpresa = u.idEmpresa
                LEFT JOIN vt_usuarioEspecialidades ue ON ue.ue_idUsuario = u.user_numero AND ISNULL(ue.ue_estado, 'A') = 'A'
                WHERE u.user_estado = 'A'
                  AND (u.user_tipouser_numero = 2 OR UPPER(LTRIM(RTRIM(ISNULL(u.user_tipomedico, '')))) IN ('P', 'L', 'E'))
                  AND (@EsAdministrador = 0 OR u.user_numero <> @UsuarioSesion)
                  AND (
                      @IdEsp = 0 
                      OR ue.ue_idEspecialidad = @IdEsp 
                      OR u.user_esp_numero = @IdEsp
                  )
                  AND (
                      EXISTS (
                          SELECT 1 FROM vt_horariosMedicos h
                          WHERE h.hr_iduser = u.user_numero
                            AND h.hr_localidad = @IdLocalidad
                      )
                      OR (
                          NOT EXISTS (
                              SELECT 1 FROM vt_horariosMedicos programado
                              WHERE programado.hr_iduser = u.user_numero
                                AND programado.hr_localidad > 0
                          )
                          AND EXISTS (
                              SELECT 1 FROM vt_usuarioLocalidades ul
                              WHERE ul.ul_idUsuario = u.user_numero
                                AND ul.ul_idLocalidad = @IdLocalidad
                                AND ISNULL(ul.ul_estado, 'A') = 'A'
                          )
                      )
                  )
                ORDER BY RTRIM(u.user_nombre)", new { IdEsp = idEspecialidad, IdLocalidad = localidadObjetivo, EsAdministrador = _session.EsAdministrador, UsuarioSesion = _session.IdUser })).ToList();

            var tieneTablaCirugias = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL THEN 1 ELSE 0 END");
            if (tieneTablaCirugias == 1 && medicos.Count > 0)
            {
                var tieneColAnest = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('dbo.qvt_calendario_cirugias', 'codanestesiologo') IS NOT NULL THEN 1 ELSE 0 END");
                var sqlOcupados = tieneColAnest == 1
                    ? @"SELECT codmed AS Id FROM qvt_calendario_cirugias
                        WHERE ISNULL(estado, 'A') = 'A'
                          AND CAST(fechacirugia AS date) = CAST(GETDATE() AS date)
                          AND TRY_CONVERT(time, horainicio) <= CAST(GETDATE() AS time)
                          AND TRY_CONVERT(time, horafinalizacion) > CAST(GETDATE() AS time)
                        UNION
                        SELECT codanestesiologo AS Id FROM qvt_calendario_cirugias
                        WHERE ISNULL(estado, 'A') = 'A'
                          AND codanestesiologo IS NOT NULL
                          AND CAST(fechacirugia AS date) = CAST(GETDATE() AS date)
                          AND TRY_CONVERT(time, horainicio) <= CAST(GETDATE() AS time)
                          AND TRY_CONVERT(time, horafinalizacion) > CAST(GETDATE() AS time)"
                    : @"SELECT codmed AS Id FROM qvt_calendario_cirugias
                        WHERE ISNULL(estado, 'A') = 'A'
                          AND CAST(fechacirugia AS date) = CAST(GETDATE() AS date)
                          AND TRY_CONVERT(time, horainicio) <= CAST(GETDATE() AS time)
                          AND TRY_CONVERT(time, horafinalizacion) > CAST(GETDATE() AS time)";
                var ocupados = (await _db.QueryAsync<int>(sqlOcupados)).ToHashSet();
                foreach (var med in medicos)
                {
                    if (ocupados.Contains(med.Id))
                        med.Descripcion = $"{med.Descripcion} (Ocupado - en cirugía)";
                }
            }

            // Igual que en agenda: el administrador conectado puede atender sin tener un turno medico.
            if (_session.EsAdministrador)
            {
                var nombre = await _db.ExecuteScalarAsync<string>(
                    """
                    SELECT RTRIM(u.user_nombre)
                    FROM vt_usuarios u
                    JOIN vt_localidades sede ON sede.loc_id = @Localidad AND sede.idEmpresa = u.idEmpresa
                    WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND u.user_tipouser_numero = 1
                    """, new { Usuario = _session.IdUser, Localidad = localidadObjetivo });
                if (!string.IsNullOrWhiteSpace(nombre))
                    medicos.Add(new() { Id = _session.IdUser, Descripcion = $"{nombre} (Administrador)", IdPadre = idEspecialidad });
            }

            return medicos;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando médicos en SQL Server");
            throw;
        }
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerEnfermerosAsync(int? idLocalidad = null)
    {
        int localidadObjetivo = ResolverLocalidadActiva(idLocalidad);
        if (!await PuedeUsarSucursalAgendaAsync(localidadObjetivo)) return [];
        return (await _db.QueryAsync<CatalogoItemGenericoDto>(@"
            SELECT u.user_numero AS Id, RTRIM(u.user_nombre) AS Descripcion
            FROM vt_usuarios u
            JOIN vt_localidades sede ON sede.loc_id = @IdLocalidad AND sede.idEmpresa = u.idEmpresa
            INNER JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
            WHERE u.user_estado = 'A'
              AND (t.tipuser_numero = 11 OR UPPER(t.tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(t.tipuser_descripcion) LIKE '%ENFERMER%')
              AND EXISTS (
                  SELECT 1 FROM vt_usuarioLocalidades ul
                  WHERE ul.ul_idUsuario = u.user_numero
                    AND ul.ul_idLocalidad = @IdLocalidad
                    AND ISNULL(ul.ul_estado, 'A') = 'A'
              )
            ORDER BY u.user_nombre", new { IdLocalidad = localidadObjetivo })).ToList();
    }

    public async Task<List<ConteoMedicoEsperaDto>> ObtenerConteoMedicosEsperaAsync(DateTime fecha, int idLocalidad)
    {
        if (!_session.IsAuthenticated) return [];
        string sql = $@"
            SELECT
                u.user_numero AS IdMedico,
                u.user_nombre AS Medico,
                ISNULL(e.es_descripcion, 'General') AS Especialidad,
                COUNT(o.ordenAten_id) AS EnEspera
            FROM vt_ordenAtencion o WITH (NOLOCK)
            INNER JOIN vt_usuarios u WITH (NOLOCK) ON o.ordenAten_idMedico = u.user_numero
            LEFT JOIN vt_especialidades e WITH (NOLOCK) ON o.ordenAten_esp_numero = e.es_id
            WHERE o.ordenAten_fecha = @Fecha
              AND o.ordenAten_estado = 'A'
              AND (@IdLocalidad = 0 OR o.ordenAten_idlocalidad = @IdLocalidad)
              AND {AlcanceOrden}
            GROUP BY u.user_numero, u.user_nombre, e.es_descripcion
            ORDER BY EnEspera DESC;";

        try
        {
            return (await _db.QueryAsync<ConteoMedicoEsperaDto>(sql, new
            {
                Fecha = fecha.Date,
                IdLocalidad = idLocalidad,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser,
                Rol = _session.TipoUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser)
            })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando la espera por médico en SQL Server");
            throw;
        }
    }

    public async Task<bool> TieneOrdenActivaHoyAsync(int nhcl, int idEspecialidad, DateTime fecha)
    {
        if (!_session.IsAuthenticated) return false;
        string sql = $@"
            SELECT COUNT(1)
            FROM vt_ordenAtencion o
            WHERE o.ordenAten_nhcl = @Nhcl
              AND o.ordenAten_esp_numero = @IdEsp
              AND o.ordenAten_fecha = @Fecha
              AND o.ordenAten_estado IN ('A', 'T')
              AND {AlcanceOrden};";

        try
        {
            int count = await _db.ExecuteScalarAsync<int>(sql, new
            {
                Nhcl = nhcl,
                IdEsp = idEspecialidad,
                Fecha = fecha.Date,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser,
                Rol = _session.TipoUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser)
            });
            return count > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validando órdenes activas en SQL Server");
            throw;
        }
    }

    public async Task<int> CrearOrdenAtencionAsync(NuevaOrdenAtencionDto orden, int idUsuario, string ipOrigen)
    {
        if (!_session.IsAuthenticated || idUsuario != _session.IdUser ||
            !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, orden.Nhcl, orden.IdCliente))
            throw new InvalidOperationException("El paciente y su cliente deben pertenecer a la empresa de la sesión.");
        if (_session.Localidad > 0)
        {
            orden.IdLocalidad = _session.Localidad;
        }
        if (orden.IdLocalidad <= 0) throw new InvalidOperationException("La localidad de la orden es obligatoria.");
        if (!await PuedeUsarSucursalAgendaAsync(orden.IdLocalidad))
            throw new InvalidOperationException("No tiene acceso a la sucursal de la orden.");
        if (orden.TipoDespacho is < 0 or > 4) throw new InvalidOperationException("El tipo de despacho seleccionado no es válido.");
        if (orden.EsProcedimiento)
        {
            if (orden.IdEnfermero is > 0 && !await EnfermeroAtiendeEnLocalidadAsync(orden.IdEnfermero.Value, orden.IdLocalidad))
                throw new InvalidOperationException("El auxiliar seleccionado no pertenece a la sucursal conectada.");

            if (orden.IdMedico > 0)
            {
                if (orden.IdEnfermero is > 0)
                    throw new InvalidOperationException("Seleccione un solo responsable para el procedimiento.");
                var profesionales = await ObtenerMedicosPorEspecialidadAsync(0, orden.IdLocalidad);
                if (!profesionales.Any(m => m.Id == orden.IdMedico))
                    throw new InvalidOperationException("El profesional seleccionado no pertenece a la sucursal conectada.");
            }
            orden.TriajeMedico = false;
            orden.IdEspecialidad = 0;
            orden.TipoDespacho = 0;
        }
        else if (orden.IdMedico <= 0)
        {
            throw new InvalidOperationException("La consulta requiere un médico tratante.");
        }
        else if (!await MedicoAtiendeEnLocalidadAsync(orden.IdMedico, orden.IdLocalidad))
        {
            throw new InvalidOperationException("El médico seleccionado no atiende en la sucursal conectada.");
        }

        var filtroEspecialidad = FiltroCatalogoClinico("especialidades", "e", "es_id");
        // Cirugía (3) y Control / Revisión (4) los elige recepción: la especialidad no los reemplaza.
        if (!orden.EsProcedimiento && orden.TipoConsulta is not (3 or 4) && orden.IdEspecialidad > 0)
        {
            var especialidad = await _db.QueryFirstOrDefaultAsync<(string Codigo, string Descripcion)?>($"""
                SELECT RTRIM(ISNULL(e.es_codigo, '')), RTRIM(ISNULL(e.es_descripcion, ''))
                FROM dbo.vt_especialidades e
                CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                WHERE e.es_id = @IdEspecialidad AND ISNULL(e.es_estado, 'A') = 'A' AND {filtroEspecialidad}
                """, new { orden.IdEspecialidad, UsuarioEmpresa = _session.IdUser });

            if (especialidad.HasValue)
            {
                bool esMedicinaGeneral = string.Equals(especialidad.Value.Codigo, "MG", StringComparison.OrdinalIgnoreCase)
                    || especialidad.Value.Descripcion.Contains("MEDICINA GENERAL", StringComparison.OrdinalIgnoreCase);
                orden.TipoConsulta = esMedicinaGeneral ? 1 : 2;
            }
        }

        string etapaInicial = orden.EsProcedimiento ? "Consulta" : orden.TipoDespacho switch
        {
            1 => "Imagenología",
            2 => "Laboratorio",
            3 => "Hospitalización",
            4 => "Quirófano",
            _ => "Consulta"
        };

        try
        {
            string insertSql = $@"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                DECLARE @Prefijo VARCHAR(10);
                DECLARE @TurnoCodigo VARCHAR(20);
                DECLARE @SiguienteNum INT;

                IF @EsProcedimiento = 1
                BEGIN
                    SET @Prefijo = 'PROC';
                    SELECT @SiguienteNum = COUNT(1) + 1
                    FROM vt_ordenAtencion
                    WHERE ordenAten_fecha >= CAST(@FechaOrden AS DATE) AND ordenAten_fecha < DATEADD(day, 1, CAST(@FechaOrden AS DATE))
                      AND ISNULL(ordenAten_esProcedimiento, 0) = 1
                      AND ordenAten_idlocalidad IN ({LocalidadesEmpresaSesion});

                    SET @TurnoCodigo = @Prefijo + '-' + RIGHT('00' + CAST(@SiguienteNum AS VARCHAR(10)), CASE WHEN @SiguienteNum < 100 THEN 2 ELSE LEN(CAST(@SiguienteNum AS VARCHAR(10))) END);
                END
                ELSE
                BEGIN
                    SELECT @Prefijo = ISNULL(NULLIF(RTRIM(e.es_codigo), ''), LEFT(UPPER(LTRIM(RTRIM(ISNULL(e.es_descripcion, 'GEN')))), 3))
                    FROM dbo.vt_especialidades e
                    CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
                    WHERE e.es_id = @IdEspecialidad AND ISNULL(e.es_estado, 'A') = 'A'
                      AND {filtroEspecialidad};
                    IF @IdEspecialidad > 0 AND @@ROWCOUNT = 0
                        THROW 51005, 'La especialidad no está disponible para esta empresa.', 1;
                    IF @Prefijo IS NULL OR @Prefijo = '' SET @Prefijo = 'GEN';

                    SELECT @SiguienteNum = COUNT(1) + 1
                    FROM vt_ordenAtencion
                    WHERE ordenAten_fecha >= CAST(@FechaOrden AS DATE) AND ordenAten_fecha < DATEADD(day, 1, CAST(@FechaOrden AS DATE))
                      AND ordenAten_esp_numero = @IdEspecialidad
                      AND ordenAten_idlocalidad IN ({LocalidadesEmpresaSesion});

                    SET @TurnoCodigo = @Prefijo + '-' + RIGHT('00' + CAST(@SiguienteNum AS VARCHAR(10)), CASE WHEN @SiguienteNum < 100 THEN 2 ELSE LEN(CAST(@SiguienteNum AS VARCHAR(10))) END);
                END

                DECLARE @Consultorio NVARCHAR(100);
                IF @EsProcedimiento = 0
                BEGIN
                    SELECT TOP 1 @Consultorio = CONCAT('Piso ', NULLIF(RTRIM(hr_piso), ''), ' · ', RTRIM(hr_consultorio))
                    FROM vt_horariosMedicos
                    WHERE hr_iduser=@IdMedico AND hr_localidad=@IdLocalidad
                      AND UPPER(RTRIM(hr_dia2)) IN (UPPER(@DiaIngles), UPPER(@DiaEspanol))
                      AND CAST(hr_desde AS time)<=CAST(@HoraOrden AS time) AND CAST(hr_hasta AS time)>CAST(@HoraOrden AS time)
                      AND (hr_vigencia_desde IS NULL OR hr_vigencia_desde<=@FechaOrden)
                      AND (hr_vigencia_hasta IS NULL OR hr_vigencia_hasta>=@FechaOrden);
                END

                INSERT INTO vt_ordenAtencion (
                    ordenAten_nombre, ordenAten_idcliente, ordenAten_nhcl, ordenAten_idMedico,
                    ordenAten_estado, ordenAten_fecha, ordenAten_esp_numero, ordenAten_idlocalidad,
                    ordenAten_hora, ordenAten_IdUsuario, ordenaten_IPOrigen, ordenAten_etapa,
                    ordenAten_Tipo, ordenAten_Despacho, ordenAten_turno, ordenAten_consultorio,
                    ordenAten_esProcedimiento, ordenAten_idEnfermero, ordenAten_triajeMedico,
                    ordenAten_tipoConsulta, ordenAten_modalidad, ordenAten_idCita, idEmpresa
                )
                VALUES (
                    @NombrePropietario, @IdCliente, @Nhcl, @IdMedico,
                    'A', @FechaOrden, @IdEspecialidad, @IdLocalidad,
                    @HoraOrden, @IdUsuario, @IpOrigen, @Etapa,
                    @TipoOrigen, @TipoDespacho, @TurnoCodigo, @Consultorio,
                    @EsProcedimiento, @IdEnfermero, @TriajeMedico,
                    @TipoConsulta, @Modalidad, @IdCitaOrigen, (SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id = @IdLocalidad)
                );
                DECLARE @NuevaOrden INT = CAST(SCOPE_IDENTITY() AS INT);
                IF @IdCitaOrigen IS NOT NULL AND @IdCitaOrigen > 0
                BEGIN
                    UPDATE dbo.vt_citas
                    SET ci_estadocita = 'E'
                    WHERE ci_id = @IdCitaOrigen
                      AND ISNULL(ci_estadocita, 'N') NOT IN ('X', 'CANCELADA');
                END
                INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                SELECT marca.Detalle, @IdUsuario, DATEADD(hour, -5, SYSUTCDATETIME()), @IpOrigen, 'BlazorClient', o.idEmpresa, o.ordenAten_idlocalidad
                FROM dbo.vt_ordenAtencion o
                CROSS APPLY (VALUES (CONCAT(@PrefijoAsignacion, @NuevaOrden)),
                    (CONCAT(@PrefijoPrioridad, @NuevaOrden, ' ', @ColorTriaje))) marca(Detalle)
                WHERE o.ordenAten_id = @NuevaOrden;
                COMMIT TRANSACTION;
                SELECT @NuevaOrden;";

            int idNueva = await _db.ExecuteScalarAsync<int>(insertSql, new
            {
                PrefijoAsignacion,
                PrefijoPrioridad,
                ColorTriaje = orden.ColorTriaje?.Trim().ToLowerInvariant() switch
                {
                    "red" => "red",
                    "yellow" => "yellow",
                    _ => "green"
                },
                orden.Nhcl,
                orden.NombrePropietario,
                orden.IdCliente,
                orden.IdMedico,
                Modalidad = string.IsNullOrWhiteSpace(orden.Modalidad) ? "PRESENCIAL" : orden.Modalidad.Trim().ToUpperInvariant(),
                FechaOrden = orden.FechaOrden.Date,
                orden.IdEspecialidad,
                orden.IdLocalidad,
                orden.HoraOrden,
                DiaIngles = orden.FechaOrden.DayOfWeek.ToString(),
                DiaEspanol = DiaSemanaEspanol(orden.FechaOrden.DayOfWeek),
                IdUsuario = idUsuario,
                UsuarioSesion = _session.IdUser,
                UsuarioEmpresa = _session.IdUser,
                IpOrigen = ipOrigen,
                Etapa = etapaInicial,
                orden.TipoOrigen,
                orden.TipoDespacho,
                orden.EsProcedimiento,
                orden.IdEnfermero,
                orden.TriajeMedico,
                orden.TipoConsulta,
                IdCitaOrigen = orden.IdCitaOrigen is > 0 ? orden.IdCitaOrigen : null
            });

            if (idNueva > 0)
            {
                _notificacionHub?.RegistrarPrioridadOrden(idNueva, orden.ColorTriaje);
                if (orden.IdMedico > 0) _notificacionHub?.NotificarCambio(orden.IdMedico);
                if (orden.IdEnfermero > 0) _notificacionHub?.NotificarCambio(orden.IdEnfermero);
                else if (orden.EsProcedimiento || !orden.TriajeMedico) _notificacionHub?.NotificarCambio(null);
                return idNueva;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creando orden de atención en SQL Server");
            throw;
        }
        throw new InvalidOperationException("SQL Server no confirmó la creación de la orden de atención.");
    }

    public async Task<List<OrdenAtencionResumenDto>> ObtenerOrdenesDelDiaAsync(DateTime fecha, string filtro = "", string etapa = "", bool todasSucursales = false)
    {
        if (!_session.IsAuthenticated) return [];

        string sql = $@"
            SELECT TOP 150
                o.ordenAten_id AS IdOrden,
                ISNULL(o.ordenAten_folioEmpresa,0) AS FolioEmpresa,
                ISNULL(NULLIF(RTRIM(o.ordenAten_turno), ''), ISNULL(NULLIF(RTRIM(es.es_codigo), ''), 'GEN') + '-01') AS Turno,
                ISNULL(RTRIM(o.ordenAten_consultorio), '') AS Consultorio,
                o.ordenAten_nhcl AS Nhcl,
                ISNULL(p.mas_folioEmpresa,0) AS NhclFolio,
                o.ordenAten_idcliente AS IdCliente,
                ISNULL(o.ordenAten_nombre, '') AS Propietario,
                ISNULL(c.pa_cedula, '') AS Cedula,
                ISNULL(p.mas_nombre, '') AS Mascota,
                ISNULL(esp.especie_descripcion, '') AS Especie,
                ISNULL(o.ordenAten_esp_numero, 0) AS IdEspecialidad,
                CASE WHEN ISNULL(o.ordenAten_esProcedimiento,0) = 1 THEN 'PROC' ELSE ISNULL(NULLIF(RTRIM(es.es_codigo), ''), 'GEN') END AS CodigoEspecialidad,
                CASE WHEN ISNULL(o.ordenAten_esProcedimiento,0) = 1 THEN 'Procedimiento' ELSE ISNULL(es.es_descripcion, '') END AS Especialidad,
                o.ordenAten_idMedico AS IdMedico,
                ISNULL(u.user_nombre, '') AS Medico,
                CAST(ISNULL(o.ordenAten_triajeMedico, CASE WHEN o.ordenAten_esp_numero > 0 THEN 1 ELSE 0 END) AS BIT) AS TriajeMedico,
                CAST(ISNULL(o.ordenAten_esProcedimiento,0) AS BIT) AS EsProcedimiento,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                o.ordenAten_idEnfermero AS IdEnfermero,
                ISNULL(enf.user_nombre,'') AS Enfermero,
                o.ordenAten_fecha AS Fecha,
                ISNULL(o.ordenAten_hora, '') AS Hora,
                ISNULL(o.ordenAten_estado, 'A') AS Estado,
                recepcion.FechaRecepcion,
                ISNULL(recepcion.RecibidaPor, '') AS RecibidaPor,
                triaje.InicioTriaje,
                triajeFinalizado.FinTriaje,
                consulta.InicioConsulta,
                CASE WHEN o.ordenAten_estado = 'T' THEN o.ordenAten_fechaProcesado END AS FinConsulta,
                ISNULL(o.ordenAten_etapa, 'Consulta') AS Etapa,
                ISNULL(o.ordenAten_Tipo, 'M') AS TipoOrigen,
                ISNULL(o.ordenAten_Despacho, 0) AS TipoDespacho,
                RTRIM(COALESCE(prioridad.Color, p.mas_colortriaje, 'green')) AS ColorTriaje,
                'N' AS Facturado,
                '' AS NumFacturaBc,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM hvt_cabFicha hf WITH (NOLOCK)
                    WHERE hf.idOrden = o.ordenAten_id AND ISNULL(hf.estado, 'A') = 'A'
                ) OR EXISTS (
                    SELECT 1 FROM hvt_cabMonitoreo hm WITH (NOLOCK)
                    WHERE hm.idOrden = o.ordenAten_id AND ISNULL(hm.cierre, 'N') = 'N'
                ) THEN 1 ELSE 0 END AS BIT) AS TieneHospitalizacionActiva,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_ingresocirugia ic WITH (NOLOCK)
                    WHERE ic.id_orden = o.ordenAten_id
                ) THEN 1 ELSE 0 END AS BIT) AS TienePreanestesia,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_Protocolo qp WITH (NOLOCK)
                    WHERE qp.idOrden = o.ordenAten_id
                ) THEN 1 ELSE 0 END AS BIT) AS TieneProtocoloQuirurgico,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_formulario_alta fa WITH (NOLOCK)
                    WHERE fa.idOrden = o.ordenAten_id
                ) THEN 1 ELSE 0 END AS BIT) AS TieneAlta
            FROM vt_ordenAtencion o WITH (NOLOCK)
            LEFT JOIN vt_pacientes p WITH (NOLOCK) ON o.ordenAten_nhcl = p.mas_nhcl
            LEFT JOIN vt_clientes c WITH (NOLOCK) ON o.ordenAten_idcliente = c.pa_codigo
            LEFT JOIN vt_especie esp WITH (NOLOCK) ON p.mas_especie = esp.especie_id
            LEFT JOIN vt_especialidades es WITH (NOLOCK) ON o.ordenAten_esp_numero = es.es_id
            LEFT JOIN vt_usuarios u WITH (NOLOCK) ON o.ordenAten_idMedico = u.user_numero
            LEFT JOIN vt_usuarios enf WITH (NOLOCK) ON o.ordenAten_idEnfermero = enf.user_numero
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS InicioTriaje
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de triaje Orden #', o.ordenAten_id)
            ) triaje
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS FinTriaje
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id)
            ) triajeFinalizado
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS InicioConsulta
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', o.ordenAten_id)
            ) consulta
            {ConsultaRecepcionOrden}
            {ConsultaPrioridadOrden}
            WHERE o.ordenAten_fecha = @Fecha
              AND {AlcanceOrden}
              AND (@TodasSucursales = 1 OR @LocalidadSesion <= 0 OR o.ordenAten_idlocalidad = @LocalidadSesion)
              AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
              AND (@Etapa = '' OR o.ordenAten_etapa = @Etapa)
              AND (@Filtro = '' OR o.ordenAten_nombre LIKE '%' + @Filtro + '%' OR p.mas_nombre LIKE '%' + @Filtro + '%' OR ISNULL(o.ordenAten_turno, '') LIKE '%' + @Filtro + '%' OR CAST(o.ordenAten_folioEmpresa AS VARCHAR) = @Filtro)
            ORDER BY o.ordenAten_id DESC;";

        try
        {
            var res = (await _db.QueryAsync<OrdenAtencionResumenDto>(sql, new
            {
                Fecha = fecha.Date,
                Filtro = filtro?.Trim() ?? string.Empty,
                Etapa = etapa?.Trim() ?? string.Empty,
                Rol = _session.TipoUser,
                PrefijoRecepcion,
                PrefijoPrioridad,
                TodasSucursales = todasSucursales && EsRolSinRestriccionSucursal(_session.TipoUser),
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser
            })).ToList();
            return res;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando órdenes de atención en SQL Server");
            throw;
        }
    }

    public async Task<List<OrdenPacienteResumenDto>> ObtenerOrdenesPacienteAsync(int nhcl)
    {
        if (!_session.IsAuthenticated || nhcl <= 0) return [];
        var ordenes = await _db.QueryAsync<OrdenPacienteResumenDto>($@"
            DECLARE @AhoraLocal datetime = DATEADD(hour, -5, SYSUTCDATETIME());
            SELECT o.ordenAten_id AS IdOrden,
                   ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                   ISNULL(o.ordenAten_fecha, @AhoraLocal) AS Fecha,
                   ISNULL(o.ordenAten_hora, '') AS Hora,
                   ISNULL(esp.es_descripcion, 'Consulta General') AS Especialidad,
                   ISNULL(u.user_nombre, 'Médico') AS Medico,
                   ISNULL(o.ordenAten_estado, 'A') AS Estado,
                   CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS bit) AS EsProcedimiento,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                   CAST(CASE
                       WHEN ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E') THEN 1
                       WHEN ISNULL(o.ordenAten_estado, 'A') = 'T'
                            AND DATEADD(hour, 24, COALESCE(o.ordenAten_fechaProcesado, TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(RTRIM(o.ordenAten_hora), '')) AS datetime), CAST(o.ordenAten_fecha AS datetime))) >= GETDATE()
                           THEN 1
                       ELSE 0
                   END AS bit) AS EnVentanaEdicion24h,
                   DATEADD(hour, 5, tiempos.InicioEsperaLocal) AS InicioEsperaUtc,
                   CASE WHEN tiempos.FinEsperaLocal IS NOT NULL
                       THEN DATEADD(hour, 5,
                           CASE WHEN tiempos.FinEsperaLocal < tiempos.InicioEsperaLocal THEN tiempos.InicioEsperaLocal ELSE tiempos.FinEsperaLocal END)
                   END AS FinEsperaUtc,
                   CASE WHEN tiempos.InicioConsultaLocal IS NOT NULL
                       THEN DATEADD(hour, 5, tiempos.InicioConsultaLocal)
                   END AS InicioConsultaUtc,
                   CASE WHEN ISNULL(o.ordenAten_estado, 'A') = 'T' AND o.ordenAten_fechaProcesado IS NOT NULL
                       THEN DATEADD(hour, 5, o.ordenAten_fechaProcesado)
                   END AS FinConsultaUtc
            FROM vt_ordenAtencion o
            LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
            LEFT JOIN vt_especialidades esp ON o.ordenAten_esp_numero = esp.es_id
            OUTER APPLY (
                SELECT MAX(v.vit_idFechaMod) AS FechaAsignacion
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT(@PrefijoAsignacion, o.ordenAten_id)
            ) bitAsig
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS FechaRecepcion
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT(@PrefijoRecepcion, o.ordenAten_id)
            ) bitRec
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS InicioConsulta
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', o.ordenAten_id)
            ) bitCons
            CROSS APPLY (
                SELECT COALESCE(
                           bitAsig.FechaAsignacion,
                           TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(RTRIM(o.ordenAten_hora), '')) AS datetime),
                           CAST(o.ordenAten_fecha AS datetime),
                           @AhoraLocal
                       ) AS InicioEsperaLocal
            ) espIni
            CROSS APPLY (
                SELECT CASE
                           WHEN bitCons.InicioConsulta IS NOT NULL AND bitCons.InicioConsulta >= espIni.InicioEsperaLocal THEN bitCons.InicioConsulta
                           WHEN bitRec.FechaRecepcion IS NOT NULL AND bitRec.FechaRecepcion >= espIni.InicioEsperaLocal THEN bitRec.FechaRecepcion
                           WHEN o.ordenAten_fechaenAtencion IS NOT NULL AND o.ordenAten_fechaenAtencion >= espIni.InicioEsperaLocal THEN o.ordenAten_fechaenAtencion
                           ELSE COALESCE(bitRec.FechaRecepcion, bitCons.InicioConsulta, o.ordenAten_fechaenAtencion)
                       END AS InicioConsultaResuelto
            ) consIni
            CROSS APPLY (
                SELECT espIni.InicioEsperaLocal,
                       COALESCE(
                           consIni.InicioConsultaResuelto,
                           CASE WHEN ISNULL(o.ordenAten_estado, 'A') = 'T' THEN o.ordenAten_fechaProcesado END
                       ) AS FinEsperaLocal,
                       consIni.InicioConsultaResuelto AS InicioConsultaLocal
            ) tiempos
            WHERE o.ordenAten_nhcl = @Nhcl AND {AlcanceOrden}
            ORDER BY o.ordenAten_id DESC", new
            {
                Nhcl = nhcl,
                PrefijoAsignacion,
                PrefijoRecepcion,
                Rol = _session.TipoUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser
            });
        return ordenes.ToList();
    }

    public async Task<List<SelectorClinicoDto>> BuscarMascotasConOrdenesVisiblesAsync(string filtro)
    {
        if (!_session.IsAuthenticated || string.IsNullOrWhiteSpace(filtro))
            return [];

        var pacientes = await _db.QueryAsync<SelectorClinicoDto>($@"
            SELECT TOP 100 p.mas_nhcl AS Id,
                   RTRIM(p.mas_nombre) + ' · NHCL ' + CAST(p.mas_folioEmpresa AS varchar(20)) AS Descripcion
            FROM vt_pacientes p
            WHERE p.mas_estado = 'A'
              AND (p.mas_nombre LIKE '%' + @Filtro + '%' OR CONVERT(varchar(20), p.mas_nhcl) = @Filtro)
              AND p.mas_idcliente IN (SELECT pa_codigo FROM dbo.vt_clientes WHERE {AlcancePadron})
              AND (@VeTodasSucursales = 1 OR EXISTS (
                    SELECT 1 FROM vt_ordenAtencion o
                    WHERE o.ordenAten_nhcl = p.mas_nhcl AND {AlcanceOrden}))
            ORDER BY p.mas_nombre, p.mas_nhcl",
            new
            {
                Filtro = filtro.Trim(),
                UsuarioPadron,
                LocalidadPadron = _session.Localidad,
                Rol = _session.TipoUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser
            });
        return pacientes.ToList();
    }

    public async Task<bool> PuedeConsultarOrdenAsync(int idOrden, int nhcl)
    {
        if (!_session.IsAuthenticated || idOrden <= 0)
            return false;

        return await _db.ExecuteScalarAsync<int>($@"
            SELECT COUNT(*) FROM vt_ordenAtencion o
            WHERE o.ordenAten_id = @IdOrden AND (@Nhcl <= 0 OR o.ordenAten_nhcl = @Nhcl)
              AND {AlcanceOrden}",
            new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Rol = _session.TipoUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
                LocalidadSesion = _session.Localidad,
                UsuarioSesion = _session.IdUser
            }) > 0;
    }

    public async Task<(int IdUsuario, string Nombre)?> ObtenerTomadorProcedimientoAsync(int idOrden)
    {
        if (!_session.IsAuthenticated || idOrden <= 0) return null;
        var row = await _db.QueryFirstOrDefaultAsync<(int IdUsuario, string Nombre)>($"""
            SELECT TOP (1)
                ISNULL(o.ordenAten_usuarioTomadoProcedimiento, 0) AS IdUsuario,
                RTRIM(ISNULL(u.user_nombre, 'Otro usuario')) AS Nombre
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            LEFT JOIN dbo.vt_usuarios u WITH (NOLOCK) ON u.user_numero = o.ordenAten_usuarioTomadoProcedimiento
            WHERE o.ordenAten_id = @IdOrden
              AND o.ordenAten_usuarioTomadoProcedimiento IS NOT NULL
              AND {AlcanceOrden};
            """, new
        {
            IdOrden = idOrden,
            Rol = _session.TipoUser,
            VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
            LocalidadSesion = _session.Localidad,
            UsuarioSesion = _session.IdUser
        });
        return row.IdUsuario > 0 ? row : null;
    }

    public async Task<DateTime?> IniciarAtencionClinicaAsync(int idOrden, int nhcl, bool triaje)
    {
        if (!_session.IsAuthenticated || idOrden <= 0 || nhcl <= 0)
            return null;

        bool esProcTomado = false;
        var inicio = await _db.ExecuteScalarAsync<DateTime?>($"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @Inicio datetime, @Ahora datetime = DATEADD(hour, -5, SYSUTCDATETIME());
            UPDATE o SET ordenAten_estado = CASE WHEN o.ordenAten_estado = 'T' THEN 'T' ELSE 'E' END,
                ordenAten_idEnfermero = CASE WHEN @Triaje = 1 AND @Rol NOT IN (1, 2) THEN @UsuarioSesion ELSE o.ordenAten_idEnfermero END,
                ordenAten_usuarioTomadoProcedimiento = CASE
                    WHEN @Triaje = 1 AND ISNULL(o.ordenAten_esProcedimiento, 0) = 1 AND o.ordenAten_usuarioTomadoProcedimiento IS NULL
                        THEN @UsuarioSesion
                    ELSE o.ordenAten_usuarioTomadoProcedimiento
                END,
                ordenAten_fechaTomadoProcedimiento = CASE
                    WHEN @Triaje = 1 AND ISNULL(o.ordenAten_esProcedimiento, 0) = 1 AND o.ordenAten_fechaTomadoProcedimiento IS NULL
                        THEN @Ahora
                    ELSE o.ordenAten_fechaTomadoProcedimiento
                END,
                ordenAten_fechaenAtencion = CASE
                    WHEN ISNULL(o.ordenAten_estado, 'A') = 'A' OR o.ordenAten_fechaenAtencion IS NULL THEN @Ahora
                    WHEN @Triaje = 0 AND NOT EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = @Marca) THEN @Ahora
                    ELSE o.ordenAten_fechaenAtencion
                END
            FROM vt_ordenAtencion o WITH (UPDLOCK, HOLDLOCK)
            WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl
              AND (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                OR (@Triaje = 1 AND o.ordenAten_estado = 'T' AND EXISTS (
                    SELECT 1 FROM vt_vitacora v
                    WHERE v.vit_detalle = CONCAT('Ficha Médica SOAP guardada Orden #', o.ordenAten_id, ' NHCL #', o.ordenAten_nhcl))))
              AND {AlcanceOrden}
              AND (
                  @Triaje = 0
                  OR ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                  OR o.ordenAten_usuarioTomadoProcedimiento IS NULL
                  OR o.ordenAten_usuarioTomadoProcedimiento = @UsuarioSesion
              )
              AND EXISTS (
                  SELECT 1 FROM vt_usuarios u
                  LEFT JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                  WHERE u.user_numero = @UsuarioSesion AND u.user_estado = 'A'
                    AND ((@Triaje = 0 AND u.user_tipouser_numero IN (1, 2)) OR (@Triaje = 1 AND {ResponsableTriaje})))
              AND ((@Triaje = 1 AND NOT EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = @FinTriaje))
                OR (@Triaje = 0 AND ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                    AND (@Rol = 1
                        OR (@Rol = 2 AND o.ordenAten_idMedico = @UsuarioSesion)
                        OR EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = @FinTriaje))));
            IF @@ROWCOUNT = 1
            BEGIN
                IF @Triaje = 0
                BEGIN
                    DECLARE @MedicoOrden int = 0, @LocalidadOrden int = 0;
                    SELECT @MedicoOrden = ISNULL(ordenAten_idMedico, 0),
                           @LocalidadOrden = ISNULL(ordenAten_idlocalidad, 0)
                    FROM vt_ordenAtencion
                    WHERE ordenAten_id = @IdOrden;

                    IF @MedicoOrden > 0
                    BEGIN
                        DECLARE @OtrasAbiertas TABLE (IdOrden int, IdLocalidad int, InicioPrevio datetime);
                        INSERT INTO @OtrasAbiertas (IdOrden, IdLocalidad, InicioPrevio)
                        SELECT otra.ordenAten_id,
                               ISNULL(otra.ordenAten_idlocalidad, 0),
                               (SELECT MIN(v.vit_idFechaMod) FROM vt_vitacora v WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', otra.ordenAten_id))
                        FROM vt_ordenAtencion otra
                        WHERE otra.ordenAten_id <> @IdOrden
                          AND otra.ordenAten_idMedico = @MedicoOrden
                          AND (@LocalidadOrden <= 0 OR otra.ordenAten_idlocalidad = @LocalidadOrden)
                          AND ISNULL(otra.ordenAten_esProcedimiento, 0) = 0
                          AND ISNULL(otra.ordenAten_estado, 'A') = 'E';

                        IF EXISTS (SELECT 1 FROM @OtrasAbiertas)
                        BEGIN
                            UPDATE otra
                            SET ordenAten_estado = 'A',
                                ordenAten_fechaenAtencion = NULL
                            FROM vt_ordenAtencion otra
                            INNER JOIN @OtrasAbiertas oa ON oa.IdOrden = otra.ordenAten_id;

                            INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                            SELECT CONCAT('Orden devuelta a espera Orden #', oa.IdOrden, ' (auto al abrir otra, abierta ',
                                          CASE WHEN oa.InicioPrevio IS NOT NULL AND @Ahora >= oa.InicioPrevio THEN DATEDIFF(second, oa.InicioPrevio, @Ahora) ELSE 0 END, 's)'),
                                   @UsuarioSesion, @Ahora, '127.0.0.1', 'BlazorClient',
                                   (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                                   oa.IdLocalidad
                            FROM @OtrasAbiertas oa;

                            DELETE v
                            FROM vt_vitacora v
                            INNER JOIN @OtrasAbiertas oa
                                ON v.vit_detalle = CONCAT('Inicio de consulta Orden #', oa.IdOrden)
                                OR v.vit_detalle = CONCAT(@PrefijoRecepcion, oa.IdOrden)
                                OR v.vit_detalle LIKE CONCAT('Tiempo en espera Orden #', oa.IdOrden, ':%');
                        END
                    END
                END

                IF NOT EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = @MarcaRecepcion)
                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    VALUES (@MarcaRecepcion, @UsuarioSesion, @Ahora, '127.0.0.1', 'BlazorClient',
                        (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                        (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));

                SELECT @Inicio = MIN(vit_idFechaMod) FROM vt_vitacora WITH (UPDLOCK, HOLDLOCK) WHERE vit_detalle = @Marca;
                IF @Inicio IS NULL
                BEGIN
                    SET @Inicio = @Ahora;
                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    VALUES (@Marca, @UsuarioSesion, @Inicio, '127.0.0.1', 'BlazorClient',
                        (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                        (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));

                    IF @Triaje = 0
                        INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                        VALUES (CONCAT('Apertura de consulta Orden #', @IdOrden), @UsuarioSesion, @Inicio, '127.0.0.1', 'BlazorClient',
                            (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                            (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));
                END

                IF @Triaje = 0 AND NOT EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle LIKE CONCAT('Tiempo en espera Orden #', @IdOrden, ':%'))
                BEGIN
                    DECLARE @InicioEspera datetime;
                    SELECT @InicioEspera = COALESCE(
                        (SELECT MAX(v.vit_idFechaMod) FROM vt_vitacora v WHERE v.vit_detalle = CONCAT(@PrefijoAsignacion, @IdOrden)),
                        TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(RTRIM(o.ordenAten_hora), '')) AS datetime),
                        CAST(o.ordenAten_fecha AS datetime)
                    )
                    FROM vt_ordenAtencion o
                    WHERE o.ordenAten_id = @IdOrden;

                    IF @InicioEspera IS NOT NULL
                    BEGIN
                        IF @Inicio < @InicioEspera
                        BEGIN
                            SET @Inicio = @Ahora;
                            UPDATE vt_vitacora SET vit_idFechaMod = @Inicio WHERE vit_detalle = @Marca;
                        END
                        DECLARE @SegEspera int = CASE WHEN @Inicio > @InicioEspera THEN DATEDIFF(second, @InicioEspera, @Inicio) ELSE 0 END;
                        DECLARE @HorasEsp int = @SegEspera / 3600;
                        DECLARE @MinEsp int = (@SegEspera % 3600) / 60;
                        DECLARE @RemSegEsp int = @SegEspera % 60;
                        DECLARE @TextoEspera varchar(120) = CONCAT(
                            'Tiempo en espera Orden #', @IdOrden, ': ',
                            RIGHT('00' + CAST(@HorasEsp AS varchar(10)), CASE WHEN @HorasEsp < 100 THEN 2 ELSE LEN(CAST(@HorasEsp AS varchar(10))) END), ':',
                            RIGHT('00' + CAST(@MinEsp AS varchar(2)), 2), ':',
                            RIGHT('00' + CAST(@RemSegEsp AS varchar(2)), 2),
                            ' (', @SegEspera, 's)'
                        );
                        INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                        VALUES (@TextoEspera, @UsuarioSesion, @Inicio, '127.0.0.1', 'BlazorClient',
                            (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                            (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden));
                    END
                END
            END;
            COMMIT TRANSACTION;
            SELECT CASE WHEN @Inicio IS NOT NULL THEN DATEADD(hour, 5, @Inicio) END;
            """, new
        {
            IdOrden = idOrden,
            Nhcl = nhcl,
            Triaje = triaje,
            PrefijoAsignacion,
            PrefijoRecepcion,
            MarcaRecepcion = $"{PrefijoRecepcion}{idOrden}",
            Marca = triaje ? $"Inicio de triaje Orden #{idOrden}" : $"Inicio de consulta Orden #{idOrden}",
            FinTriaje = $"Triaje de ingreso completado Orden #{idOrden}",
            Rol = _session.TipoUser,
            VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
            LocalidadSesion = _session.Localidad,
            UsuarioSesion = _session.IdUser
        });

        if (inicio.HasValue && triaje)
        {
            esProcTomado = await _db.ExecuteScalarAsync<bool>(
                "SELECT CAST(CASE WHEN ISNULL(ordenAten_esProcedimiento, 0) = 1 AND ordenAten_usuarioTomadoProcedimiento = @U THEN 1 ELSE 0 END AS bit) FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden;",
                new { IdOrden = idOrden, U = _session.IdUser });
            if (esProcTomado)
            {
                var nombreTomador = _session.CurrentUser?.NombreCompleto ?? _session.NombreUsuario ?? "Otro usuario";
                _notificacionHub?.NotificarProcedimientoTomado(idOrden, _session.IdUser, nombreTomador);
                _notificacionHub?.NotificarCambio(null);
            }
        }
        return inicio;
    }

    public async Task<List<CatalogoOperativoDto>> ObtenerCatalogoProcedimientosTriajeAsync(int idOrden, int nhcl, int? idProducto = null)
    {
        if (nhcl <= 0 || !await PuedeConsultarOrdenAsync(idOrden, nhcl))
            return [];

        return (await _db.QueryAsync<CatalogoOperativoDto>("""
            DECLARE @IdLocalidad int, @IdUsuario int, @IdEmpresa int;
            SELECT @IdLocalidad = ordenAten_idlocalidad
            FROM vt_ordenAtencion
            WHERE ordenAten_id = @IdOrden AND ordenAten_nhcl = @Nhcl;

            SET @IdUsuario = 1000000 + @IdLocalidad;
            IF COL_LENGTH('dbo.vt_localidades', 'idEmpresa') IS NOT NULL
                EXEC sys.sp_executesql
                    N'SELECT @Empresa = idEmpresa FROM dbo.vt_localidades WHERE loc_id = @Localidad',
                    N'@Localidad int, @Empresa int OUTPUT',
                    @Localidad = @IdLocalidad, @Empresa = @IdEmpresa OUTPUT;

            IF OBJECT_ID('dbo.VeterinariaFacturacionTenant', 'U') IS NOT NULL
                EXEC sys.sp_executesql
                    N'SELECT @Usuario = COALESCE(MAX(IdUsuarioFacturacion), @Usuario)
                      FROM dbo.VeterinariaFacturacionTenant
                      WHERE IdLocalidad = @Localidad AND Estado = 1',
                    N'@Localidad int, @Usuario int OUTPUT',
                    @Localidad = @IdLocalidad, @Usuario = @IdUsuario OUTPUT;

            DECLARE @Titulares TABLE (IdUsuario int);
            IF @IdEmpresa IS NOT NULL
                INSERT INTO @Titulares (IdUsuario)
                EXEC sys.sp_executesql
                    N'SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = @Empresa',
                    N'@Empresa int', @Empresa = @IdEmpresa;

            IF @IdEmpresa IS NOT NULL AND OBJECT_ID('dbo.VeterinariaFacturacionTenant', 'U') IS NOT NULL
                INSERT INTO @Titulares (IdUsuario)
                EXEC sys.sp_executesql
                    N'SELECT t.IdUsuarioFacturacion FROM dbo.VeterinariaFacturacionTenant t
                      JOIN dbo.vt_localidades l ON l.loc_id = t.IdLocalidad
                      WHERE l.idEmpresa = @Empresa AND t.Estado = 1',
                    N'@Empresa int', @Empresa = @IdEmpresa;

            IF @IdEmpresa IS NOT NULL AND COL_LENGTH('dbo.vt_usuarios', 'idUsuarioFacturacion') IS NOT NULL
                AND COL_LENGTH('dbo.vt_usuarios', 'idEmpresa') IS NOT NULL
                INSERT INTO @Titulares (IdUsuario)
                EXEC sys.sp_executesql
                    N'SELECT DISTINCT idUsuarioFacturacion FROM dbo.vt_usuarios
                      WHERE idEmpresa = @Empresa AND idUsuarioFacturacion IS NOT NULL',
                    N'@Empresa int', @Empresa = @IdEmpresa;

            SELECT p.CODIGO AS Id, COALESCE(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), CAST(p.CODIGO AS varchar(30))) AS Codigo,
                RTRIM(ISNULL(p.NOMBRE, '')) AS Descripcion, p.IDSUBTIPO AS IdSubgrupo,
                RTRIM(ISNULL(s.DESCRIPCION, '')) AS Subgrupo, p.VALOR_UNITARIO AS Precio
            FROM VeterinariaFacturacion.dbo.PRODUCTO p
            JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
            WHERE ((@IdEmpresa IS NULL AND p.IDUSUARIO = @IdUsuario) OR p.IDEMPRESA = @IdEmpresa
                OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (SELECT IdUsuario FROM @Titulares)))
                AND (p.IDEMPRESA IS NULL OR @IdEmpresa IS NULL OR p.IDEMPRESA = @IdEmpresa)
                AND ISNULL(p.ESTADO, 1) = 1
                AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) IN ('PROCEDIMIENTO', 'PROCEDIMIENTOS', 'SERVICIOS', N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA')
                AND UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) NOT IN ('CONSULTA', 'CONSULTAS')
                AND (@IdProducto IS NULL OR p.CODIGO = @IdProducto)
            ORDER BY Descripcion
            """, new { IdOrden = idOrden, Nhcl = nhcl, IdProducto = idProducto })).ToList();
    }

    public async Task<List<ProcedimientoTriajeDto>> ObtenerProcedimientosTriajeAsync(int idOrden, int nhcl)
    {
        if (nhcl <= 0 || !await PuedeConsultarOrdenAsync(idOrden, nhcl))
            return [];

        var columnas = await ObtenerColumnasTablaAsync("vt_procedimientos");
        var cantidad = columnas.Contains("proc_cantidad") ? "ISNULL(p.proc_cantidad, 1)" : "1";
        var observaciones = columnas.Contains("proc_observaciones") ? "ISNULL(CONVERT(nvarchar(250), p.proc_observaciones), '')" : "''";
        var estado = columnas.Contains("proc_estado") ? "ISNULL(CONVERT(nvarchar(30), p.proc_estado), '')" : "''";
        var precio = columnas.Contains("proc_precio") ? "COALESCE(NULLIF(p.proc_precio, 0), producto.VALOR_UNITARIO)" : "producto.VALOR_UNITARIO";
        return (await _db.QueryAsync<ProcedimientoTriajeDto>($"""
            SELECT p.proc_idProdu AS Id, ISNULL(producto.CODIGO_PRINCIPAL, '') AS Codigo,
                COALESCE(producto.NOMBRE, CONCAT('Procedimiento #', p.proc_idProdu)) AS Descripcion,
                ISNULL(subtipo.DESCRIPCION, '') AS Subgrupo, {cantidad} AS Cantidad,
                {observaciones} AS Observaciones, {estado} AS Estado, {precio} AS Precio,
                p.proc_fecha AS OrdenFecha, ISNULL(actor.user_nombre, '') AS RealizadoPor
            FROM vt_procedimientos p
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO producto ON producto.CODIGO = p.proc_idProdu
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO subtipo ON subtipo.IDSUBTIPO = producto.IDSUBTIPO
            OUTER APPLY (
                SELECT TOP 1 u.user_nombre
                FROM dbo.vt_vitacora v
                JOIN dbo.vt_usuarios u ON u.user_numero = v.vit_idUser
                JOIN dbo.vt_usuarioContexto sesion ON sesion.user_numero = @UsuarioSesion AND sesion.idEmpresa = v.idEmpresa
                WHERE v.vit_detalle = CONCAT('Procedimiento registrado Orden #', p.proc_idOrden, ' NHCL #', p.proc_nhcl, ' Producto #', p.proc_idProdu)
                ORDER BY v.vit_idFechaMod DESC
            ) actor
            WHERE p.proc_idOrden = @IdOrden AND p.proc_nhcl = @Nhcl
            UNION ALL
            SELECT ISNULL(v.vacuna_idprod, 0) AS Id, ISNULL(producto.CODIGO_PRINCIPAL, '') AS Codigo,
                COALESCE(NULLIF(RTRIM(producto.NOMBRE), ''), NULLIF(RTRIM(v.vacuna_tipo), ''), 'Aplicación clínica') AS Descripcion,
                COALESCE(NULLIF(RTRIM(v.vacuna_tipo), ''), ISNULL(subtipo.DESCRIPCION, ''), 'Vacunación') AS Subgrupo,
                1 AS Cantidad,
                ISNULL(CONVERT(nvarchar(250), v.vacuna_observacion), '') AS Observaciones,
                'Registrado' AS Estado,
                producto.VALOR_UNITARIO AS Precio,
                v.vacuna_fecha AS OrdenFecha, ISNULL(vacunador.user_nombre, '') AS RealizadoPor
            FROM vt_vacunas v WITH (NOLOCK)
            LEFT JOIN dbo.vt_usuarios vacunador ON vacunador.user_numero = v.vacuna_iduser
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO producto WITH (NOLOCK) ON producto.CODIGO = v.vacuna_idprod
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO subtipo WITH (NOLOCK) ON subtipo.IDSUBTIPO = producto.IDSUBTIPO
            WHERE v.vacuna_orden = @IdOrden
              AND v.vacuna_nhcl = @Nhcl
              AND ISNULL(v.vacuna_estado, 'A') = 'A'
            ORDER BY OrdenFecha, Id
            """, new { IdOrden = idOrden, Nhcl = nhcl, UsuarioSesion = _session.IdUser })).ToList();
    }

    public async Task<bool> AgregarProcedimientoTriajeAsync(int idOrden, int nhcl, int idProducto, int cantidad, string observaciones, bool desdeHistorial, bool desdeSoap)
    {
        if (!_session.IsAuthenticated || nhcl <= 0 || idProducto <= 0 || cantidad <= 0 || observaciones.Length > 250)
            return false;

        var procedimiento = (await ObtenerCatalogoProcedimientosTriajeAsync(idOrden, nhcl, idProducto)).SingleOrDefault();
        if (procedimiento is null)
            return false;

        var columnas = await ObtenerColumnasTablaAsync("vt_procedimientos");
        if ((cantidad != 1 && !columnas.Contains("proc_cantidad")) ||
            (observaciones.Length > 0 && !columnas.Contains("proc_observaciones")))
            return false;
        (string Columna, string Valor)[] opcionales =
        [
            ("proc_descripcion", "LEFT(@Descripcion, 250)"),
            ("proc_cantidad", "@Cantidad"),
            ("proc_estado", "'Por Entregar'"),
            ("proc_observaciones", "@Observaciones"),
            ("proc_precio", "@Precio")
        ];
        var camposDisponibles = opcionales.Where(campo => columnas.Contains(campo.Columna)).ToArray();
        var columnasOpcionales = string.Concat(camposDisponibles.Select(campo => ", " + campo.Columna));
        var valoresOpcionales = string.Concat(camposDisponibles.Select(campo => ", " + campo.Valor));

        return await _db.ExecuteScalarAsync<int>($"""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            INSERT INTO vt_procedimientos (proc_idOrden, proc_nhcl, proc_idProdu, proc_fecha{columnasOpcionales})
            SELECT o.ordenAten_id, o.ordenAten_nhcl, @IdProducto, GETDATE(){valoresOpcionales}
            FROM vt_ordenAtencion o WITH (UPDLOCK, HOLDLOCK)
            WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl
              AND {AlcanceOrden}
              AND (
                  (@DesdeSoap = 1 AND @Rol IN (1, 2) AND (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E') OR (@Rol = 1 AND o.ordenAten_estado = 'T')))
                  OR (@DesdeSoap = 0 AND ISNULL(o.ordenAten_esProcedimiento, 0) = 1
                      AND (@Rol IN (1, 2) OR ISNULL(o.ordenAten_idEnfermero, 0) = 0 OR o.ordenAten_idEnfermero = @UsuarioSesion)
                      AND EXISTS (
                  SELECT 1 FROM vt_usuarios u
                  JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                  WHERE u.user_numero = @UsuarioSesion AND u.user_estado = 'A'
                      AND (t.tipuser_numero IN (1, 2, 11) OR UPPER(t.tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(t.tipuser_descripcion) LIKE '%ENFERMER%')
              )
              AND (
                  (@DesdeHistorial = 0
                      AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                      AND NOT EXISTS (SELECT 1 FROM vt_vitacora v
                          WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id)))
                  OR (@DesdeHistorial = 1
                      AND (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E') OR (@Rol = 1 AND o.ordenAten_estado = 'T'))
                      AND EXISTS (SELECT 1 FROM vt_fichamedica f
                          WHERE f.med_orden = o.ordenAten_id AND f.med_nhcl = o.ordenAten_nhcl
                              AND f.sec = (SELECT MAX(actual.sec) FROM vt_fichamedica actual
                                  WHERE actual.med_orden = f.med_orden AND actual.med_nhcl = f.med_nhcl)
                              AND NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(max), f.med_anamnesis))), '') IS NULL))
              )
                  ))
              AND NOT EXISTS (SELECT 1 FROM vt_procedimientos p WITH (UPDLOCK, HOLDLOCK)
                  WHERE p.proc_idOrden = @IdOrden AND p.proc_nhcl = @Nhcl AND p.proc_idProdu = @IdProducto);
            DECLARE @Insertado int = @@ROWCOUNT;
            IF @Insertado = 1
                INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                SELECT CONCAT('Procedimiento registrado Orden #', @IdOrden, ' NHCL #', @Nhcl, ' Producto #', @IdProducto),
                    @UsuarioSesion, GETDATE(), '127.0.0.1', 'BlazorClient', sede.idEmpresa, o.ordenAten_idlocalidad
                FROM dbo.vt_ordenAtencion o
                JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_nhcl = @Nhcl;
            COMMIT TRANSACTION;
            SELECT @Insertado;
            """, new
        {
            IdOrden = idOrden, Nhcl = nhcl, IdProducto = idProducto, DesdeHistorial = desdeHistorial, DesdeSoap = desdeSoap,
            procedimiento.Descripcion, Precio = procedimiento.Precio ?? 0m, Cantidad = cantidad, Observaciones = observaciones,
            Rol = _session.TipoUser, UsuarioSesion = _session.IdUser,
            LocalidadSesion = _session.Localidad,
            VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0
        }) > 0;
    }

    public async Task<List<OrdenAtencionResumenDto>> ObtenerColaClinicaAsync(bool triaje, int? idOrden = null, int diasAtras = 7)
    {
        if (!_session.IsAuthenticated) return [];

        string sql = $@"
            ;WITH Candidatas AS (
                SELECT TOP (100)
                       o.ordenAten_id, o.ordenAten_nhcl, o.ordenAten_turno,
                       o.ordenAten_esp_numero, o.ordenAten_idMedico, o.ordenAten_idEnfermero,
                       o.ordenAten_triajeMedico, o.ordenAten_estado, o.ordenAten_esProcedimiento,
                       o.ordenAten_hora, o.ordenAten_fecha, o.ordenAten_idlocalidad,
                       o.ordenAten_tipoConsulta
                FROM vt_ordenAtencion o
                WHERE ((@IdOrden IS NOT NULL AND o.ordenAten_id = @IdOrden)
                    OR (@IdOrden IS NULL
                        AND (@DiasAtras < 0 OR o.ordenAten_fecha >= DATEADD(day, -@DiasAtras, @Hoy))
                        AND o.ordenAten_fecha < DATEADD(day, 1, @Hoy)
                        AND ((@LocalidadSesion <= 0 AND NOT (@Rol = 1 AND @Triaje = 1))
                             OR o.ordenAten_idlocalidad = @LocalidadSesion)
                        AND (
                             (@Triaje = 0 AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                                  AND ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                                  AND (@Rol <> 2 OR o.ordenAten_idMedico = @Usuario))
                             OR (@Triaje = 1 AND (
                                  ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                                  OR (o.ordenAten_estado = 'T' AND o.ordenAten_fecha >= @Hoy))
                                  AND (ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                                       OR o.ordenAten_usuarioTomadoProcedimiento IS NULL
                                       OR o.ordenAten_usuarioTomadoProcedimiento = @Usuario))
                        )))
                  AND {AlcanceOrden}
                ORDER BY o.ordenAten_id DESC
            )
            SELECT o.ordenAten_id AS IdOrden,
                   o.ordenAten_nhcl AS Nhcl,
                   ISNULL(o.ordenAten_turno, '') AS Turno,
                   RTRIM(COALESCE(prioridad.Color, p.mas_colortriaje, 'green')) AS ColorTriaje,
                   ISNULL(p.mas_nombre, '') AS Mascota,
                   o.ordenAten_esp_numero AS IdEspecialidad,
                   ISNULL(e.es_descripcion, '') AS Especialidad,
                   ISNULL(es.especie_descripcion, '') AS Especie,
                   ISNULL(u.user_nombre, '') AS Medico,
                   ISNULL(enf.user_nombre, '') AS Enfermero,
                   CAST(ISNULL(o.ordenAten_triajeMedico, 0) AS bit) AS TriajeMedico,
                   CAST(CASE WHEN @Triaje = 0 OR EXISTS (
                       SELECT 1 FROM vt_usuarios u
                       JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                       WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND {ResponsableTriaje}
                   ) THEN 1 ELSE 0 END AS bit) AS PuedeAbrirCola,
                   ISNULL(o.ordenAten_estado, 'A') AS Estado,
                   CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS bit) AS EsProcedimiento,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                   fases.InicioTriaje,
                   fases.FinTriaje,
                   CASE
                       WHEN fases.InicioConsulta IS NOT NULL AND recepcion.FechaRecepcion IS NOT NULL AND fases.InicioConsulta < recepcion.FechaRecepcion
                           THEN recepcion.FechaRecepcion
                       ELSE fases.InicioConsulta
                   END AS InicioConsulta,
                   recepcion.FechaRecepcion,
                   ISNULL(recepcion.RecibidaPor, '') AS RecibidaPor,
                   TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ',
                       NULLIF(RTRIM(o.ordenAten_hora), '')) AS datetime) AS FechaLlegada,
                   COALESCE(asignacion.Fecha, historica.Fecha,
                       DATEADD(second, DATEDIFF(second, CAST('00:00' AS time),
                           COALESCE(TRY_CONVERT(time, o.ordenAten_hora), CAST('00:00' AS time))),
                           CAST(CAST(o.ordenAten_fecha AS date) AS datetime))) AS FechaAsignacion
            FROM Candidatas o
            LEFT JOIN vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN vt_especialidades e ON e.es_id = o.ordenAten_esp_numero
            LEFT JOIN vt_especie es ON es.especie_id = p.mas_especie
            LEFT JOIN vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            LEFT JOIN vt_usuarios enf ON enf.user_numero = o.ordenAten_idEnfermero
            OUTER APPLY (
                SELECT MAX(v.vit_idFechaMod) AS Fecha
                FROM vt_vitacora v
                WHERE v.vit_detalle LIKE CONCAT(@PrefijoAsignacion, o.ordenAten_id)
            ) asignacion
            OUTER APPLY (
                SELECT MAX(v.vit_idFechaMod) AS Fecha
                FROM vt_vitacora v
                WHERE asignacion.Fecha IS NULL
                  AND v.vit_detalle LIKE CONCAT('Cambio de médico/especialidad en orden #', o.ordenAten_id, ': médico %, especialidad %')
            ) historica
            OUTER APPLY (
                SELECT MIN(CASE WHEN v.vit_detalle = marcas.Triaje THEN v.vit_idFechaMod END) AS InicioTriaje,
                       MIN(CASE WHEN v.vit_detalle = marcas.FinTriaje THEN v.vit_idFechaMod END) AS FinTriaje,
                       MIN(CASE WHEN v.vit_detalle = marcas.Consulta THEN v.vit_idFechaMod END) AS InicioConsulta
                FROM (VALUES (
                    CONCAT('Inicio de triaje Orden #', o.ordenAten_id),
                    CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id),
                    CONCAT('Inicio de consulta Orden #', o.ordenAten_id)
                )) marcas(Triaje, FinTriaje, Consulta)
                JOIN vt_vitacora v ON v.vit_detalle IN (marcas.Triaje, marcas.FinTriaje, marcas.Consulta)
            ) fases
            {ConsultaRecepcionOrden}
            {ConsultaPrioridadOrden}
            WHERE (
                   (@Triaje = 0 AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                        AND ISNULL(o.ordenAten_esProcedimiento, 0) = 0
                        AND (@Rol <> 2 OR o.ordenAten_idMedico = @Usuario)
                        AND (@Rol IN (1, 2) OR fases.FinTriaje IS NOT NULL))
                   OR (@Triaje = 1 AND (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                        OR (o.ordenAten_estado = 'T' AND EXISTS (
                            SELECT 1 FROM vt_vitacora v
                            WHERE v.vit_idFechaMod >= @Hoy
                              AND v.vit_detalle = CONCAT('Ficha Médica SOAP guardada Orden #', o.ordenAten_id, ' NHCL #', o.ordenAten_nhcl))))
                        AND (@IdOrden IS NOT NULL OR @Rol = 2 OR ISNULL(o.ordenAten_esProcedimiento, 0) = 1 OR ISNULL(o.ordenAten_triajeMedico, 0) = 0)
                        AND ((@Rol = 1 AND @IdOrden IS NULL AND o.ordenAten_idlocalidad = @LocalidadSesion)
                            OR EXISTS (SELECT 1 FROM vt_usuarios u
                                JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                                WHERE u.user_numero = @Usuario AND u.user_estado = 'A' AND {ResponsableTriaje}))
                        AND fases.FinTriaje IS NULL)
              )
            ORDER BY FechaAsignacion, o.ordenAten_id;";

        return (await _db.QueryAsync<OrdenAtencionResumenDto>(sql, new
        {
            Hoy = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5)).Date,
            Triaje = triaje,
            IdOrden = idOrden,
            DiasAtras = diasAtras,
            Rol = _session.TipoUser,
            VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0,
            LocalidadSesion = _session.Localidad,
            Usuario = _session.IdUser,
            UsuarioSesion = _session.IdUser,
            PrefijoRecepcion,
            PrefijoPrioridad,
            PrefijoAsignacion
        })).ToList();
    }

    public async Task<bool> PasarOrdenAEsperaAsync(int idOrden, string origen = "cola")
    {
        if (!await PuedeConsultarOrdenAsync(idOrden, 0)) return false;

        bool esRecepcion = string.Equals(origen, "recepcion", StringComparison.OrdinalIgnoreCase);
        int rows = await _db.ExecuteAsync(@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @EstadoPrevio varchar(5) = '', @IdLocalidad int = 0, @EsProc bit = 0;
            DECLARE @InicioPrevio datetime = NULL, @Ahora datetime = DATEADD(hour, -5, SYSUTCDATETIME());

            SELECT @EstadoPrevio = ISNULL(NULLIF(RTRIM(ordenAten_estado), ''), 'A'),
                   @IdLocalidad = ISNULL(ordenAten_idlocalidad, 0),
                   @EsProc = CAST(ISNULL(ordenAten_esProcedimiento, 0) AS bit)
            FROM vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
            WHERE ordenAten_id = @IdOrden;

            SELECT @InicioPrevio = MIN(vit_idFechaMod)
            FROM vt_vitacora
            WHERE vit_detalle = CONCAT('Inicio de consulta Orden #', @IdOrden);

            UPDATE vt_ordenAtencion
            SET ordenAten_estado = 'A',
                ordenAten_fechaenAtencion = NULL,
                ordenAten_usuarioTomadoProcedimiento = CASE WHEN ISNULL(ordenAten_esProcedimiento, 0) = 1 THEN NULL ELSE ordenAten_usuarioTomadoProcedimiento END,
                ordenAten_fechaTomadoProcedimiento = CASE WHEN ISNULL(ordenAten_esProcedimiento, 0) = 1 THEN NULL ELSE ordenAten_fechaTomadoProcedimiento END
            WHERE ordenAten_id = @IdOrden
              AND ISNULL(ordenAten_estado, 'A') NOT IN ('I', 'X', 'N');

            DECLARE @Actualizadas int = @@ROWCOUNT;
            IF @Actualizadas > 0 AND (@EstadoPrevio IN ('E', 'T') OR @InicioPrevio IS NOT NULL)
            BEGIN
                DECLARE @SegAbierta int = CASE WHEN @InicioPrevio IS NOT NULL AND @Ahora >= @InicioPrevio THEN DATEDIFF(second, @InicioPrevio, @Ahora) ELSE 0 END;
                DECLARE @MotivoFinal varchar(40) = CASE
                    WHEN @EsRecepcion = 1 AND @EstadoPrevio = 'T' THEN 'reapertura'
                    WHEN @EsRecepcion = 1 THEN 'recepción'
                    ELSE 'manual'
                END;

                INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                VALUES (
                    CONCAT('Orden devuelta a espera Orden #', @IdOrden, ' (', @MotivoFinal, ', abierta ', @SegAbierta, 's)'),
                    @UsuarioSesion, @Ahora, '127.0.0.1', 'BlazorClient',
                    (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                    @IdLocalidad
                );
            END

            DELETE FROM vt_vitacora
            WHERE vit_detalle = CONCAT('Inicio de consulta Orden #', @IdOrden)
               OR vit_detalle = CONCAT(@PrefijoRecepcion, @IdOrden)
               OR vit_detalle LIKE CONCAT('Tiempo en espera Orden #', @IdOrden, ':%');
            COMMIT TRANSACTION;",
            new { IdOrden = idOrden, PrefijoRecepcion, EsRecepcion = esRecepcion ? 1 : 0, UsuarioSesion = _session.IdUser });

        if (rows > 0)
            _notificacionHub?.NotificarCambio(null);

        return rows > 0;
    }

    public async Task<bool> CambiarEstadoOrdenAsync(int idOrden, string nuevoEstado, string nuevaEtapa)
    {
        if (!await PuedeConsultarOrdenAsync(idOrden, 0)) return false;

        try
        {
            const string sql = @"
                UPDATE vt_ordenAtencion 
                SET ordenAten_estado = @Estado, 
                    ordenAten_etapa = @Etapa,
                    ordenAten_fechaenAtencion = CASE WHEN @Estado = 'E' THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE ordenAten_fechaenAtencion END,
                    ordenAten_fechaProcesado = CASE WHEN @Estado = 'T' THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE ordenAten_fechaProcesado END
                WHERE ordenAten_id = @IdOrden
                  AND (@Estado <> 'T' OR (
                      ISNULL(ordenAten_estado, 'A') IN ('A', 'E')
                      AND (NOT EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = CONCAT('Inicio de triaje Orden #', @IdOrden))
                           OR EXISTS (SELECT 1 FROM vt_vitacora WHERE vit_detalle = CONCAT('Triaje de ingreso completado Orden #', @IdOrden)))))";
            int rows = await _db.ExecuteAsync(sql, new { IdOrden = idOrden, Estado = nuevoEstado, Etapa = nuevaEtapa });
            if (rows > 0) return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cambiando el estado de la orden en SQL Server");
            throw;
        }
        throw new InvalidOperationException("SQL Server no confirmó la actualización de la orden.");
    }

    public async Task<bool> CambiarAsignacionOrdenAsync(int idOrden, int idMedico, int idEspecialidad, int idUsuario)
    {
        if (!_session.IsAuthenticated || idUsuario != _session.IdUser || !await PuedeConsultarOrdenAsync(idOrden, 0)) return false;
        var orden = await _db.QueryFirstOrDefaultAsync<(int Localidad, bool Procedimiento)>(
            "SELECT ISNULL(ordenAten_idlocalidad, 0) AS Localidad, CAST(ISNULL(ordenAten_esProcedimiento, 0) AS bit) AS Procedimiento FROM vt_ordenAtencion WHERE ordenAten_id = @IdOrden",
            new { IdOrden = idOrden });
        int localidadValidar = orden.Localidad > 0 ? orden.Localidad : ResolverLocalidadActiva();
        if (orden.Procedimiento)
        {
            if (idMedico < 0) return false;
            int medico = 0;
            int? auxiliar = null;
            if (idMedico > 0)
            {
                var profesionales = await ObtenerMedicosPorEspecialidadAsync(0, localidadValidar);
                if (profesionales.Any(m => m.Id == idMedico)) medico = idMedico;
                else if ((await ObtenerEnfermerosAsync(localidadValidar)).Any(a => a.Id == idMedico)) auxiliar = idMedico;
                else return false;
            }
            if (!await PuedeUsarSucursalAgendaAsync(localidadValidar)) return false;
            int cambios = await _db.ExecuteScalarAsync<int>($"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                UPDATE o SET ordenAten_idMedico = @Medico, ordenAten_idEnfermero = @Auxiliar
                FROM dbo.vt_ordenAtencion o
                WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_idlocalidad = @Localidad
                  AND ISNULL(o.ordenAten_esProcedimiento, 0) = 1 AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                  AND {AlcanceOrden};
                DECLARE @Cambios int = @@ROWCOUNT;
                IF @Cambios > 0
                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    SELECT CONCAT('Cambio de responsable de procedimiento Orden #', @IdOrden, ' Usuario #', @Responsable),
                        @UsuarioSesion, GETDATE(), '127.0.0.1', 'BlazorClient', sede.idEmpresa, sede.loc_id
                    FROM dbo.vt_localidades sede WHERE sede.loc_id = @Localidad;
                COMMIT TRANSACTION;
                SELECT @Cambios;
                """, new { IdOrden = idOrden, Localidad = localidadValidar, Medico = medico, Auxiliar = auxiliar, Responsable = idMedico,
                    UsuarioSesion = _session.IdUser, Rol = _session.TipoUser, LocalidadSesion = _session.Localidad,
                    VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser) ? 1 : 0 });
            if (cambios > 0) _notificacionHub?.NotificarCambio(idMedico > 0 ? idMedico : null);
            return cambios > 0;
        }
        if (idMedico <= 0 || idEspecialidad <= 0 || !await MedicoAtiendeEnLocalidadAsync(idMedico, localidadValidar)) return false;
        var columnas = await ObtenerColumnasTablaAsync("vt_ordenAtencion");
        string anterior = columnas.Contains("ordenaten_anteriorIdMed") ? "ordenaten_anteriorIdMed=ordenAten_idMedico," : string.Empty;
        string updateTurnoSql = $@"
            DECLARE @EspActual INT, @FechaOrd DATE, @NuevoTurno VARCHAR(20), @Pref VARCHAR(10);
            SELECT @EspActual = ordenAten_esp_numero, @FechaOrd = CAST(ordenAten_fecha AS DATE), @NuevoTurno = ordenAten_turno
            FROM vt_ordenAtencion WHERE ordenAten_id = @IdOrden;

            SELECT @Pref = ISNULL(NULLIF(RTRIM(e.es_codigo), ''), LEFT(UPPER(LTRIM(RTRIM(ISNULL(e.es_descripcion, 'GEN')))), 3))
            FROM dbo.vt_especialidades e
            CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
            WHERE e.es_id = @IdEspecialidad AND ISNULL(e.es_estado, 'A') = 'A'
              AND {FiltroCatalogoClinico("especialidades", "e", "es_id")};
            IF @@ROWCOUNT = 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END;

            IF @EspActual IS NULL OR @EspActual <> @IdEspecialidad OR @NuevoTurno IS NULL OR RTRIM(@NuevoTurno) = ''
            BEGIN
                IF @Pref IS NULL OR @Pref = '' SET @Pref = 'GEN';

                DECLARE @Sig INT;
                SELECT @Sig = COUNT(1) + 1
                FROM vt_ordenAtencion
                WHERE CAST(ordenAten_fecha AS DATE) = @FechaOrd
                  AND ordenAten_esp_numero = @IdEspecialidad
                  AND ordenAten_idlocalidad IN ({LocalidadesEmpresaSesion})
                  AND ordenAten_id <> @IdOrden;

                SET @NuevoTurno = @Pref + '-' + RIGHT('00' + CAST(@Sig AS VARCHAR(10)), CASE WHEN @Sig < 100 THEN 2 ELSE LEN(CAST(@Sig AS VARCHAR(10))) END);
            END
        ";
        int rows = await _db.ExecuteScalarAsync<int>($@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            {updateTurnoSql}
            DECLARE @Cambios TABLE (MedicoAnterior INT);
            UPDATE vt_ordenAtencion SET {anterior}
                ordenAten_idMedico=@IdMedico, ordenAten_esp_numero=@IdEspecialidad, ordenAten_turno=@NuevoTurno
            OUTPUT deleted.ordenAten_idMedico INTO @Cambios
            WHERE ordenAten_id=@IdOrden;

            INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
            SELECT CONCAT(@PrefijoAsignacion, @IdOrden), @UsuarioSesion, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient',
                (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @UsuarioSesion),
                (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden)
            FROM @Cambios WHERE ISNULL(MedicoAnterior, 0) <> @IdMedico;
            COMMIT TRANSACTION;
            SELECT COUNT(*) FROM @Cambios;", new
            {
                IdOrden = idOrden, IdMedico = idMedico, IdEspecialidad = idEspecialidad, IdUsuario = idUsuario,
                UsuarioEmpresa = _session.IdUser, UsuarioSesion = _session.IdUser, PrefijoAsignacion
            });
        if (rows > 0) await _db.RegistrarBitacoraAsync($"Cambio de médico/especialidad en orden #{idOrden}: médico {idMedico}, especialidad {idEspecialidad}", idUsuario);
        return rows > 0;
    }

    public async Task<bool> AnularOrdenAsync(int idOrden, int idUsuario)
    {
        if (!await PuedeConsultarOrdenAsync(idOrden, 0)) return false;

        var columnas = await ObtenerColumnasTablaAsync("vt_ordenAtencion");
        string auditoria = columnas.Contains("ordenAten_borra") ? ", ordenAten_borra=@IdUsuario" : string.Empty;
        int rows = await _db.ExecuteAsync($"UPDATE vt_ordenAtencion SET ordenAten_estado='I'{auditoria} WHERE ordenAten_id=@IdOrden AND ISNULL(ordenAten_estado,'A')<>'I'", new { IdOrden = idOrden, IdUsuario = idUsuario });
        if (rows > 0) await _db.RegistrarBitacoraAsync($"Anulación de orden #{idOrden}", idUsuario);
        return rows > 0;
    }

    // =========================================================================
    // 3. AGENDA DE CITAS MÉDICAS (vt_administracionCitasnew)
    // =========================================================================

    public async Task<bool> PuedeVerAgendaCompletaAsync()
    {
        if (!_session.IsAuthenticated || (_session.TipoUser == 2 && !_session.EsAdministrador))
            return false;
        if (EsRolSinRestriccionSucursal(_session.TipoUser))
            return true;

        var rol = await _db.ExecuteScalarAsync<string>(@"
            SELECT tipuser_descripcion
            FROM vt_tipos_usuarios
            WHERE tipuser_numero = @Rol", new { Rol = _session.TipoUser });

        return rol?.Contains("recepci", StringComparison.OrdinalIgnoreCase) == true;
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerSucursalesAgendaAsync()
    {
        if (!_session.IsAuthenticated)
            return [];

        var sucursales = await _db.QueryAsync<CatalogoItemGenericoDto>($@"
            SELECT loc_id AS Id, RTRIM(ISNULL(loc_descripcion, '')) AS Descripcion
            FROM vt_localidades
            WHERE ISNULL(loc_estado, 'A') = 'A'
              AND loc_id IN ({LocalidadesEmpresaSesion})
              AND (@EsAdmin = 1 OR loc_id IN ({SucursalesAsignadas}))
            ORDER BY loc_descripcion", new { EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser), UsuarioSesion = _session.IdUser });
        return sucursales.ToList();
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerMedicosAgendaAsync(int? idLocalidad = null)
    {
        if (!_session.IsAuthenticated ||
            (idLocalidad.HasValue && !await PuedeUsarSucursalAgendaAsync(idLocalidad.Value)))
            return [];

        var medicos = await _db.QueryAsync<CatalogoItemGenericoDto>($@"
            SELECT u.user_numero AS Id, RTRIM(u.user_nombre) AS Descripcion,
                   ISNULL(u.user_esp_numero, 0) AS IdPadre
            FROM vt_usuarios u
            WHERE u.user_estado = 'A'
              AND u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
              AND (@AgendaCompleta = 1 OR u.user_numero = @UsuarioSesion)
              AND (
                    ((u.user_tipouser_numero = 2 OR UPPER(LTRIM(RTRIM(ISNULL(u.user_tipomedico, '')))) IN ('P', 'L', 'E'))
                     AND (@IdLocalidad IS NULL OR NOT EXISTS (
                         SELECT 1 FROM vt_horariosMedicos programado
                         WHERE programado.hr_iduser = u.user_numero
                           AND programado.hr_localidad > 0))
                     AND ((@IdLocalidad IS NULL AND @EsAdmin = 1) OR EXISTS (
                         SELECT 1 FROM vt_usuarioLocalidades ul
                         WHERE ul.ul_idUsuario = u.user_numero AND ISNULL(ul.ul_estado, 'A') = 'A'
                           AND (@IdLocalidad IS NULL OR ul.ul_idLocalidad = @IdLocalidad)
                           AND (@EsAdmin = 1 OR ul.ul_idLocalidad IN ({SucursalesAsignadas})))))
                    OR EXISTS (
                         SELECT 1 FROM vt_horariosMedicos h
                         WHERE h.hr_iduser = u.user_numero
                           AND (@IdLocalidad IS NULL OR h.hr_localidad = @IdLocalidad)
                           AND (@EsAdmin = 1 OR h.hr_localidad IN ({SucursalesAsignadas})))
                  )
            ORDER BY u.user_nombre", new
        {
            IdLocalidad = idLocalidad,
            AgendaCompleta = await PuedeVerAgendaCompletaAsync(),
            EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser),
            UsuarioSesion = _session.IdUser,
            UsuarioEmpresa = _session.IdUser
        });
        var lista = medicos.ToList();
        // El administrador puede gestionar citas sin estar registrado como médico.
        if (_session.EsAdministrador && idLocalidad is > 0 &&
            await PuedeUsarSucursalAgendaAsync(idLocalidad.Value) && !lista.Any(m => m.Id == _session.IdUser))
        {
            var nombre = await _db.ExecuteScalarAsync<string>(
                "SELECT RTRIM(user_nombre) FROM vt_usuarios WHERE user_numero=@Id AND user_estado='A' AND idEmpresa=(SELECT idEmpresa FROM vt_localidades WHERE loc_id=@Localidad)",
                new { Id = _session.IdUser, Localidad = idLocalidad.Value });
            if (!string.IsNullOrWhiteSpace(nombre))
                lista.Add(new() { Id = _session.IdUser, Descripcion = nombre });
        }
        if (lista.Count > 0)
        {
            var esps = (await _db.QueryAsync<(int IdUsuario, int IdEspecialidad)>(@"
                SELECT ue_idUsuario AS IdUsuario, ue_idEspecialidad AS IdEspecialidad
                FROM vt_usuarioEspecialidades
                WHERE ISNULL(ue_estado, 'A') = 'A'
                  AND ue_idEspecialidad > 0")).ToLookup(x => x.IdUsuario, x => x.IdEspecialidad);

            foreach (var m in lista)
            {
                var ids = new HashSet<int>();
                if (m.IdPadre.GetValueOrDefault() > 0)
                    ids.Add(m.IdPadre!.Value);
                foreach (var espId in esps[m.Id])
                    ids.Add(espId);

                if (m.IdPadre.GetValueOrDefault() <= 0 && ids.Count > 0)
                    m.IdPadre = ids.First();

                m.Codigo = string.Join(",", ids);
            }
        }
        return lista;
    }

    private async Task<bool> PuedeUsarSucursalAgendaAsync(int idLocalidad)
    {
        if (!_session.IsAuthenticated || idLocalidad <= 0)
            return false;

        return await _db.ExecuteScalarAsync<int>($@"
            SELECT COUNT(*) FROM vt_localidades
            WHERE loc_id = @IdLocalidad AND ISNULL(loc_estado, 'A') = 'A'
              AND loc_id IN ({LocalidadesEmpresaSesion})
              AND (@EsAdmin = 1 OR loc_id IN ({SucursalesAsignadas}))",
            new { IdLocalidad = idLocalidad, EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser), UsuarioSesion = _session.IdUser }) > 0;
    }

    public async Task<List<SlotHorarioMedicoDto>> ObtenerSlotsHorarioMedicoAsync(int idMedico, DateTime fecha, int idLocalidad)
    {
        var dias = await ObtenerSlotsHorarioMedicoPorRangoAsync(idMedico, fecha, fecha, idLocalidad);
        return dias.GetValueOrDefault(fecha.Date) ?? [];
    }

    public async Task<Dictionary<DateTime, List<SlotHorarioMedicoDto>>> ObtenerSlotsHorarioMedicoPorRangoAsync(
        int idMedico, DateTime desde, DateTime hasta, int idLocalidad)
    {
        Dictionary<DateTime, List<SlotHorarioMedicoDto>> dias = [];
        if (!_session.IsAuthenticated || idMedico <= 0 || (idMedico != _session.IdUser && !await PuedeVerAgendaCompletaAsync()) ||
            hasta.Date < desde.Date || (hasta.Date - desde.Date).Days >= 42 || !await PuedeUsarSucursalAgendaAsync(idLocalidad))
            return dias;

        var columnas = await ObtenerColumnasTablaAsync("vt_horariosMedicos");
        string[] requeridas = ["hr_iduser", "hr_localidad", "hr_dia", "hr_desde", "hr_hasta", "hr_intervalo"];
        if (requeridas.Any(c => !columnas.Contains(c)))
            return dias;

        var parametros = new { IdMedico = idMedico, IdLocalidad = idLocalidad, Desde = desde.Date, Hasta = hasta.Date };
        string dia = columnas.Contains("hr_dia2") ? "COALESCE(NULLIF(LTRIM(RTRIM(hr_dia2)), ''), hr_dia)" : "hr_dia";
        string inicio = columnas.Contains("hr_vigencia_desde") ? "hr_vigencia_desde" : "CAST(NULL AS date)";
        string fin = columnas.Contains("hr_vigencia_hasta") ? "hr_vigencia_hasta" : "CAST(NULL AS date)";
        var bloques = (await _db.QueryAsync<(string Dia, string Desde, string Hasta, int Intervalo, DateTime? Inicio, DateTime? Fin)>($@"
            SELECT RTRIM({dia}), RTRIM(hr_desde), RTRIM(hr_hasta), ISNULL(hr_intervalo, 30), {inicio}, {fin}
            FROM vt_horariosMedicos
            WHERE hr_iduser=@IdMedico AND hr_localidad=@IdLocalidad", parametros)).ToList();

        var excepciones = await ObtenerColumnasTablaAsync("vt_calendarizacionHorariosMedicos");
        string[] requeridasExcepcion = ["cal_idmedico", "cal_fecha", "cal_desde", "cal_hasta", "cal_localidad"];
        var bloqueos = new List<(DateTime Fecha, string Desde, string Hasta)>();
        if (requeridasExcepcion.All(excepciones.Contains))
        {
            string estado = excepciones.Contains("cal_estado") ? "AND ISNULL(cal_estado, 'A')='A'" : "";
            bloqueos = (await _db.QueryAsync<(DateTime Fecha, string Desde, string Hasta)>($@"
                SELECT CAST(cal_fecha AS date), RTRIM(cal_desde), RTRIM(cal_hasta)
                FROM vt_calendarizacionHorariosMedicos
                WHERE cal_idmedico=@IdMedico AND cal_localidad=@IdLocalidad
                  AND cal_fecha>=@Desde AND cal_fecha<DATEADD(day, 1, @Hasta) {estado}", parametros)).ToList();
        }

        var citas = (await ObtenerCitasPorFechaAsync(desde, hasta, idMedico, idLocalidad))
            .Where(c => c.CiLocalidad == idLocalidad && c.CiEstado != "I" && c.CiEstadoCita != "X")
            .ToLookup(c => c.CiFecha.Date);

        var cirugias = new List<(DateTime Fecha, string Inicio, string Fin, int Id, string Paciente, string Detalle)>();
        var tieneTablaCirugias = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL THEN 1 ELSE 0 END");
        if (tieneTablaCirugias == 1)
        {
            var tieneColAnest = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('dbo.qvt_calendario_cirugias', 'codanestesiologo') IS NOT NULL THEN 1 ELSE 0 END");
            var tieneColAdic = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('dbo.qvt_calendario_cirugias', 'cirujanos_adicionales_ids') IS NOT NULL THEN 1 ELSE 0 END");
            var tieneColAyud = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('dbo.qvt_calendario_cirugias', 'codayudante') IS NOT NULL THEN 1 ELSE 0 END");
            var tieneColCirc = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN COL_LENGTH('dbo.qvt_calendario_cirugias', 'codcirculante') IS NOT NULL THEN 1 ELSE 0 END");
            var filtroAnest = tieneColAnest == 1 ? " OR ISNULL(q.codanestesiologo, 0) = @IdMedico" : "";
            var filtroAdic = tieneColAdic == 1 ? " OR (',' + ISNULL(q.cirujanos_adicionales_ids, '') + ',' LIKE '%,' + CAST(@IdMedico AS VARCHAR(20)) + ',%')" : "";
            var filtroAyud = tieneColAyud == 1 ? " OR ISNULL(q.codayudante, 0) = @IdMedico" : "";
            var filtroCirc = tieneColCirc == 1 ? " OR ISNULL(q.codcirculante, 0) = @IdMedico" : "";
            cirugias = (await _db.QueryAsync<(DateTime Fecha, string Inicio, string Fin, int Id, string Paciente, string Detalle)>($@"
                SELECT CAST(q.fechacirugia AS date), RTRIM(q.horainicio), RTRIM(q.horafinalizacion),
                       CAST(q.sec AS int), RTRIM(ISNULL(q.nompaciente, '')),
                       RTRIM(CONCAT(
                           ISNULL(q.nomprocedimiento, ''),
                           CASE
                               WHEN EXISTS (SELECT 1 FROM dbo.qvt_post_operatorio po WITH (NOLOCK) WHERE po.id_cirugia = q.sec)
                                    AND UPPER(ISNULL(o.ordenaten_factura, 'N')) <> 'S' THEN ' · En recuperación'
                               WHEN EXISTS (SELECT 1 FROM dbo.qvt_Protocolo pr WITH (NOLOCK) WHERE pr.id_cirugia = q.sec)
                                    AND UPPER(ISNULL(o.ordenaten_factura, 'N')) <> 'S' THEN ' · Por facturar'
                               WHEN (EXISTS (SELECT 1 FROM dbo.qvt_RegistroAnestesia ra WITH (NOLOCK) WHERE ra.id_cirugia = q.sec)
                                     OR EXISTS (SELECT 1 FROM dbo.qvt_monitorizacion_anestesia ma WITH (NOLOCK) WHERE ma.id_cirugia = q.sec))
                                    AND UPPER(ISNULL(o.ordenaten_factura, 'N')) <> 'S' THEN ' · En quirófano'
                               WHEN (EXISTS (SELECT 1 FROM dbo.qvt_verificacion v WITH (NOLOCK) WHERE v.id_cirugia = q.sec)
                                     OR EXISTS (SELECT 1 FROM dbo.qvt_ingresocirugia ic WITH (NOLOCK) WHERE ic.id_cirugia = q.sec))
                                    AND UPPER(ISNULL(o.ordenaten_factura, 'N')) <> 'S' THEN ' · En pre-cirugía'
                               ELSE ''
                           END))
                FROM qvt_calendario_cirugias q WITH (NOLOCK)
                LEFT JOIN dbo.vt_ordenAtencion o WITH (NOLOCK) ON o.ordenAten_id = q.id_orden
                WHERE ISNULL(q.estado, 'A') = 'A'
                  AND (q.codmed = @IdMedico{filtroAnest}{filtroAdic}{filtroAyud}{filtroCirc})
                  AND q.fechacirugia >= @Desde AND q.fechacirugia < DATEADD(day, 1, @Hasta)", parametros)).ToList();
        }
        var cirugiasPorDia = cirugias.ToLookup(c => c.Fecha);

        var peluquerias = new List<(DateTime Fecha, string Inicio, string Fin, int Id, string Paciente, string Detalle)>();
        var tieneTablaPel = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_cita', 'U') IS NOT NULL THEN 1 ELSE 0 END");
        if (tieneTablaPel == 1)
        {
            peluquerias = (await _db.QueryAsync<(DateTime Fecha, string Inicio, string Fin, int Id, string Paciente, string Detalle)>(@"
                SELECT pc.FechaCita, pc.HoraInicio, pc.HoraFin, pc.IdCita, RTRIM(ISNULL(pc.MascotaNombre, '')),
                       RTRIM(CONCAT(
                           ISNULL(pc.ServiciosResumen, ''),
                           CASE
                               WHEN o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO' THEN
                                   CASE o.Estado
                                       WHEN 'EN_ESPERA' THEN ' · En espera'
                                       WHEN 'PREPARANDO' THEN ' · Preparando'
                                       WHEN 'EN_SERVICIO' THEN ' · En servicio'
                                       WHEN 'EN_BANO' THEN ' · En servicio'
                                       WHEN 'EN_CORTE' THEN ' · En servicio'
                                       WHEN 'LISTO_RETIRO' THEN ' · Listo p/ retiro'
                                       WHEN 'ENTREGADO' THEN ' · Por facturar'
                                       ELSE ' · En atención'
                                   END
                               WHEN pc.Estado = 'EN_ATENCION' THEN ' · En atención'
                               ELSE ''
                           END))
                FROM dbo.vt_peluqueria_cita pc WITH (NOLOCK)
                LEFT JOIN dbo.vt_peluqueria_orden o WITH (NOLOCK) ON o.IdOrden = pc.IdOrdenGenerada
                WHERE pc.IdResponsable = @IdMedico
                  AND pc.Estado <> 'CANCELADA'
                  AND (pc.Estado <> 'COMPLETADA' OR (o.IdOrden IS NOT NULL AND o.Facturado = 0 AND o.Estado <> 'CANCELADO'))
                  AND pc.FechaCita >= @Desde AND pc.FechaCita <= @Hasta", parametros)).ToList();
        }
        var peluqueriasPorDia = peluquerias.ToLookup(c => c.Fecha);

        var bloqueosPorDia = bloqueos.ToLookup(b => b.Fecha);
        for (var fecha = desde.Date; fecha <= hasta.Date; fecha = fecha.AddDays(1))
        {
            var slots = new SortedDictionary<string, SlotHorarioMedicoDto>(StringComparer.Ordinal);
            foreach (var bloque in bloques.Where(b => (b.Inicio == null || b.Inicio.Value.Date <= fecha) &&
                (b.Fin == null || b.Fin.Value.Date >= fecha) &&
                (string.Equals(b.Dia, fecha.DayOfWeek.ToString(), StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(b.Dia, DiaSemanaEspanol(fecha.DayOfWeek), StringComparison.OrdinalIgnoreCase))))
            {
                if (!TimeSpan.TryParse(bloque.Desde, out var hora) ||
                    !(TimeSpan.TryParse(bloque.Hasta, out var limite) || bloque.Hasta == "24:00"))
                    continue;

                if (bloque.Hasta == "24:00")
                    limite = TimeSpan.FromDays(1);

                var intervalo = TimeSpan.FromMinutes(bloque.Intervalo is >= 5 and <= 240 ? bloque.Intervalo : 30);
                for (; hora < limite; hora += intervalo)
                {
                    var horaFinSlot = hora.Add(intervalo);
                    string textoHora = $"{hora.Hours:D2}:{hora.Minutes:D2}";
                    var cita = citas[fecha].FirstOrDefault(c => TimeSpan.TryParse(c.CiHora, out var horaCita) &&
                        horaCita >= hora && horaCita < horaFinSlot);
                    bool bloqueado = bloqueosPorDia[fecha].Any(b => RangosSeCruzan(hora, horaFinSlot, b.Desde, b.Hasta));
                    var cirugia = cirugiasPorDia[fecha].FirstOrDefault(c => RangosSeCruzan(hora, horaFinSlot, c.Inicio, c.Fin));
                    var peluqueria = peluqueriasPorDia[fecha].FirstOrDefault(c => RangosSeCruzan(hora, horaFinSlot, c.Inicio, c.Fin));
                    bool enCirugia = cirugia.Id > 0;
                    bool enPeluqueria = peluqueria.Id > 0;
                    slots.TryAdd(textoHora, new SlotHorarioMedicoDto
                    {
                        Hora = textoHora,
                        Bloqueado = bloqueado || enCirugia || enPeluqueria,
                        Disponible = !bloqueado && !enCirugia && !enPeluqueria && cita == null,
                        CitaExistente = cita,
                        Ocupacion = enCirugia ? new OcupacionTurnoDto(cirugia.Id, "Cirugía", cirugia.Paciente, cirugia.Detalle, cirugia.Inicio, cirugia.Fin) : enPeluqueria ? new OcupacionTurnoDto(peluqueria.Id, "Peluquería", peluqueria.Paciente, peluqueria.Detalle, peluqueria.Inicio, peluqueria.Fin) : null,
                        MotivoEstado = bloqueado ? "Bloqueo / excepción" : enCirugia ? "Cirugía programada" : enPeluqueria ? "Peluquería programada" : cita != null ? "Reservado" : "Disponible"
                    });
                }
            }
            dias[fecha] = slots.Values.ToList();
        }

        return dias;
    }

    private static string DiaSemanaEspanol(DayOfWeek dia) => dia switch
    {
        DayOfWeek.Monday => "Lunes", DayOfWeek.Tuesday => "Martes", DayOfWeek.Wednesday => "Miércoles",
        DayOfWeek.Thursday => "Jueves", DayOfWeek.Friday => "Viernes", DayOfWeek.Saturday => "Sábado",
        _ => "Domingo"
    };

    private static bool EstaEnRango(TimeSpan hora, string desde, string hasta)
    {
        if (!TimeSpan.TryParse(desde, out var inicio)) return false;
        if (hasta == "24:00") return hora >= inicio;
        return TimeSpan.TryParse(hasta, out var fin) && hora >= inicio && hora < fin;
    }

    private static bool RangosSeCruzan(TimeSpan inicioA, TimeSpan finA, string desdeB, string hastaB)
    {
        if (!TimeSpan.TryParse(desdeB, out var inicioB)) return false;
        TimeSpan finB;
        if (hastaB == "24:00") finB = TimeSpan.FromDays(1);
        else if (!TimeSpan.TryParse(hastaB, out finB)) return false;
        return inicioA < finB && finA > inicioB;
    }

    private async Task<HashSet<string>> AsegurarColumnaEspecialidadCitasAsync()
    {
        var columnas = await ObtenerColumnasTablaAsync("vt_citas");
        if (!columnas.Contains("ci_especialidad"))
        {
            try
            {
                await _db.ExecuteAsync(@"
                    IF COL_LENGTH('vt_citas', 'ci_especialidad') IS NULL
                        ALTER TABLE vt_citas ADD ci_especialidad INT NULL;");
                columnas.Add("ci_especialidad");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo agregar automáticamente la columna ci_especialidad en vt_citas");
            }
        }
        return columnas;
    }

    public async Task<List<CitaMedicaDto>> ObtenerCitasPorFechaAsync(DateTime fechaDesde, DateTime fechaHasta, int idMedico = 0, int? idLocalidad = null)
    {
        if (!_session.IsAuthenticated)
            return [];
        if (!await PuedeVerAgendaCompletaAsync())
        {
            if (idMedico != 0 && idMedico != _session.IdUser)
                return [];
            idMedico = _session.IdUser;
        }

        var columnas = await AsegurarColumnaEspecialidadCitasAsync();
        string motivoCancelacion = columnas.Contains("ci_refeliminacion") ? "ISNULL(c.ci_refeliminacion, '')" : "CAST('' AS VARCHAR(250))";
        string colEspExpr = columnas.Contains("ci_especialidad")
            ? "ISNULL(NULLIF(c.ci_especialidad, 0), ISNULL(u.user_esp_numero, 0))"
            : "ISNULL(u.user_esp_numero, 0)";
        string sql = $@"
            SELECT
                c.ci_id AS CiId,
                ISNULL(c.ci_folioEmpresa,0) AS CiFolioEmpresa,
                ISNULL(c.ci_nombre, '') AS CiNombre,
                ISNULL(c.ci_nombremas, '') AS CiNombreMas,
                ISNULL(c.ci_nhcl, 0) AS CiNhcl,
                ISNULL(p.mas_folioEmpresa,0) AS CiNhclFolio,
                c.ci_fecha AS CiFecha,
                ISNULL(c.ci_hora, '08:00') AS CiHora,
                CASE WHEN ISNULL(c.ci_estado,'A')='I' THEN 'X'
                     WHEN UPPER(ISNULL(c.ci_estadocita,'')) LIKE 'CANCEL%' OR UPPER(ISNULL(c.ci_estadocita,'')) = 'X' THEN 'X'
                     WHEN ord.ordenAten_id IS NOT NULL AND UPPER(ISNULL(ord.ordenaten_factura,'N')) = 'S' THEN 'A'
                     WHEN ord.ordenAten_id IS NOT NULL OR UPPER(ISNULL(c.ci_estadocita,'')) = 'E' THEN 'E'
                     WHEN UPPER(ISNULL(c.ci_estadocita,'')) LIKE 'CONFIRM%' THEN 'C'
                     WHEN UPPER(ISNULL(c.ci_estadocita,'')) LIKE 'ATEND%' THEN 'A'
                     ELSE ISNULL(c.ci_estadocita, 'N') END AS CiEstadoCita,
                ord.ordenAten_id AS IdOrdenVinculada,
                ISNULL(ord.ordenAten_folioEmpresa, 0) AS OrdenFolioEmpresa,
                RTRIM(ISNULL(ord.ordenAten_estado, '')) AS OrdenEstado,
                RTRIM(ISNULL(ord.ordenAten_etapa, '')) AS OrdenEtapa,
                CAST(CASE WHEN UPPER(ISNULL(ord.ordenaten_factura,'N')) = 'S' THEN 1 ELSE 0 END AS bit) AS OrdenFacturada,
                ISNULL(c.ci_telefono, '') AS CiTelefono,
                ISNULL(c.ci_email, '') AS CiEmail,
                ISNULL(c.ci_observacion, '') AS CiObservacion,
                {motivoCancelacion} AS CiMotivoCancelacion,
                ISNULL(c.ci_localidad, 1) AS CiLocalidad,
                ISNULL(c.ci_usuario, 0) AS CiUsuario,
                ISNULL(u.user_nombre, '') AS NombreMedico,
                {colEspExpr} AS CiEspecialidad,
                ISNULL(RTRIM(e.es_codigo), '') AS CodigoEspecialidad,
                ISNULL(RTRIM(e.es_descripcion), '') AS Especialidad,
                ISNULL(c.ci_estado, 'A') AS CiEstado,
                ISNULL(c.ci_tipoConsulta, 1) AS CiTipoConsulta,
                ISNULL(NULLIF(LTRIM(RTRIM(c.ci_modalidad)), ''), 'PRESENCIAL') AS CiModalidad,
                ISNULL(c.ci_tipo, 'M') AS CiTipo
            FROM vt_citas c
            OUTER APPLY (
                SELECT TOP (1) o.ordenAten_id, o.ordenAten_folioEmpresa, o.ordenAten_estado,
                       o.ordenAten_etapa, o.ordenaten_factura
                FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
                WHERE o.ordenAten_idCita = c.ci_id
                  AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
                ORDER BY o.ordenAten_id DESC
            ) ord
            LEFT JOIN vt_pacientes p ON p.mas_nhcl=c.ci_nhcl
            LEFT JOIN vt_usuarios u ON c.ci_usuario = u.user_numero
            LEFT JOIN vt_especialidades e ON {colEspExpr} = e.es_id
            WHERE c.ci_fecha >= @Desde AND c.ci_fecha < DATEADD(day, 1, @Hasta)
              AND (@IdMedico = 0 OR c.ci_usuario = @IdMedico)
              AND (@IdLocalidad IS NULL OR ISNULL(c.ci_localidad, 1) = @IdLocalidad)
              AND ISNULL(c.ci_localidad, 1) IN ({LocalidadesEmpresaSesion})
              AND (c.idEmpresa IS NULL OR EXISTS (SELECT 1 FROM dbo.vt_localidades sedeCita
                  WHERE sedeCita.loc_id = ISNULL(c.ci_localidad, 1) AND sedeCita.idEmpresa = c.idEmpresa))
              AND (@EsAdmin = 1 OR ISNULL(c.ci_localidad, 1) IN ({SucursalesAsignadas}))
            ORDER BY c.ci_fecha, c.ci_hora;";

        try
        {
            var res = (await _db.QueryAsync<CitaMedicaDto>(sql, new
            {
                Desde = fechaDesde.Date,
                Hasta = fechaHasta.Date,
                IdMedico = idMedico, IdLocalidad = idLocalidad, EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser), UsuarioSesion = _session.IdUser
            })).ToList();
            return res;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando citas en SQL Server");
            throw;
        }
    }

    public async Task<int> AgendarCitaAsync(CitaMedicaDto cita, int idUsuario)
    {
        if (!_session.IsAuthenticated || idUsuario != _session.IdUser ||
            (cita.CiUsuario != _session.IdUser && !await PuedeVerAgendaCompletaAsync()))
            throw new InvalidOperationException("No tiene permiso para agendar una cita para ese médico.");
        if (!await PuedeUsarSucursalAgendaAsync(cita.CiLocalidad))
            throw new InvalidOperationException("No tiene acceso a la sucursal seleccionada.");
        if (cita.CiNhcl > 0 && !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, cita.CiNhcl))
            throw new InvalidOperationException("El paciente no pertenece a la empresa de la sesión.");
        bool administradorSinMedico = _session.EsAdministrador && cita.CiUsuario == _session.IdUser &&
            await PuedeUsarSucursalAgendaAsync(cita.CiLocalidad);
        if (!administradorSinMedico && !await MedicoAtiendeEnLocalidadAsync(cita.CiUsuario, cita.CiLocalidad))
            throw new InvalidOperationException("El médico no atiende en la sucursal seleccionada.");

        try
        {
            if (TimeSpan.TryParse(cita.CiHora, out var tsHora))
            {
                cita.CiHora = $"{tsHora.Hours:D2}:{tsHora.Minutes:D2}";
            }

            var ahoraClinica = DateTime.UtcNow.AddHours(-5);
            if (cita.CiFecha.Date >= ahoraClinica.Date)
            {
                var slots = await ObtenerSlotsHorarioMedicoAsync(cita.CiUsuario, cita.CiFecha, cita.CiLocalidad);
                if (!administradorSinMedico && !slots.Any(slot => slot.Disponible && slot.Hora == cita.CiHora &&
                    TimeSpan.TryParse(slot.Hora, out var hora) && cita.CiFecha.Date.Add(hora) >= ahoraClinica))
                    throw new InvalidOperationException("Ese turno ya no está disponible para el médico y la fecha seleccionados.");
            }

            int superpuestas = await _db.ExecuteScalarAsync<int>(@"
                SELECT COUNT(1) FROM vt_citas
                WHERE ci_usuario=@CiUsuario AND ci_localidad=@CiLocalidad
                  AND CAST(ci_fecha AS date)=@CiFecha 
                  AND ISNULL(ci_estado,'A')='A'
                  AND ISNULL(ci_estadocita,'N') NOT IN ('X', 'CANCELADA')
                  AND (LEFT(RTRIM(ci_hora),5)=@CiHora 
                       OR RTRIM(ci_hora)=@CiHora 
                       OR TRY_CONVERT(time, RTRIM(ci_hora))=TRY_CONVERT(time, @CiHora))", new
            {
                cita.CiUsuario,
                cita.CiLocalidad,
                CiFecha = cita.CiFecha.Date,
                cita.CiHora
            });
            if (superpuestas > 0)
                throw new InvalidOperationException($"El médico ya tiene una cita activa agendada a las {cita.CiHora} en esta fecha.");

            var columnas = await AsegurarColumnaEspecialidadCitasAsync();
            string colEspInsert = columnas.Contains("ci_especialidad") ? ", ci_especialidad" : "";
            string valEspInsert = columnas.Contains("ci_especialidad") ? ", @CiEspecialidad" : "";

            await CitaCorreoAutomatico.AsegurarEsquemaAsync(_db);
            string insertSql = $@"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                INSERT INTO vt_citas (
                    ci_nombre, ci_nombremas, ci_fecha, ci_hora, ci_estadocita,
                    ci_telefono, ci_observacion, ci_localidad, ci_usuario,
                    ci_usuarioEjecuta, ci_nhcl, ci_estado, ci_tipoConsulta, ci_modalidad, ci_email, ci_tipo, idEmpresa{colEspInsert}
                )
                VALUES (
                    @CiNombre, @CiNombreMas, @CiFecha, @CiHora, @CiEstadoCita,
                    @CiTelefono, @CiObservacion, @CiLocalidad, @CiUsuario,
                    @IdUsuario, @CiNhcl, 'A', @CiTipoConsulta, @CiModalidad, @CiEmail, @CiTipo,
                    (SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id = @CiLocalidad){valEspInsert}
                );
                DECLARE @IdCita int = CAST(SCOPE_IDENTITY() AS INT);
                {CitaCorreoAutomatico.ProgramarSql}
                COMMIT TRANSACTION;
                SELECT @IdCita;";

            int idNueva = await _db.ExecuteScalarAsync<int>(insertSql, new
            {
                cita.CiNombre,
                cita.CiNombreMas,
                CiFecha = cita.CiFecha.Date,
                cita.CiHora,
                cita.CiEstadoCita,
                cita.CiTelefono,
                cita.CiObservacion,
                cita.CiLocalidad,
                cita.CiUsuario,
                IdUsuario = idUsuario,
                cita.CiNhcl,
                cita.CiTipoConsulta,
                CiModalidad = string.IsNullOrWhiteSpace(cita.CiModalidad) ? "PRESENCIAL" : cita.CiModalidad.Trim().ToUpperInvariant(),
                cita.CiEmail,
                cita.CiTipo,
                CiEspecialidad = cita.CiEspecialidad > 0 ? (int?)cita.CiEspecialidad : null
            });

            if (idNueva > 0)
            {
                _notificacionHub?.NotificarCambio(cita.CiUsuario > 0 ? cita.CiUsuario : null);
                return idNueva;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error registrando cita en SQL Server");
            throw;
        }
        throw new InvalidOperationException("SQL Server no confirmó el registro de la cita.");
    }

    public async Task<bool> ActualizarEstadoCitaAsync(int idCita, string nuevoEstado)
    {
        if (!_session.IsAuthenticated) return false;
        try
        {
            var columnas = await ObtenerColumnasTablaAsync("vt_citas");
            var cambios = new List<string> { "ci_estadocita = @Estado" };
            if (nuevoEstado == "X")
            {
                cambios.Add("ci_estado = 'I'");
            }
            else if (nuevoEstado == "C" || nuevoEstado == "N" || nuevoEstado == "A")
            {
                cambios.Add("ci_estado = 'A'");
            }
            if (columnas.Contains("ci_HoraModificacion"))
            {
                cambios.Add("ci_HoraModificacion = GETDATE()");
            }

            int rows = await _db.ExecuteAsync(
                $"UPDATE vt_citas SET {string.Join(", ", cambios)} WHERE ci_id = @IdCita{PermisoEditarCita}",
                new { IdCita = idCita, Estado = nuevoEstado, MedicoDestino = (int?)null, UsuarioSesion = _session.IdUser, AgendaCompleta = await PuedeVerAgendaCompletaAsync(), EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser) });
            return rows > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando el estado de la cita #{IdCita} a {Estado} en SQL Server", idCita, nuevoEstado);
            throw;
        }
    }

    /// <summary>Cambia el motivo o la modalidad sin mover el turno ni su estado. Los valores nulos no se tocan.</summary>
    public async Task<bool> ActualizarDatosCitaAsync(int idCita, string? observacion, string? modalidad)
    {
        if (!_session.IsAuthenticated || idCita <= 0 || (observacion is null && modalidad is null)) return false;
        var columnas = await ObtenerColumnasTablaAsync("vt_citas");
        var cambios = new List<string>();
        if (observacion is not null) cambios.Add("ci_observacion=@Observacion");
        if (modalidad is not null) cambios.Add("ci_modalidad=@Modalidad");
        if (columnas.Contains("ci_HoraModificacion")) cambios.Add("ci_HoraModificacion=GETDATE()");
        return await _db.ExecuteAsync($@"
            UPDATE vt_citas SET {string.Join(',', cambios)}
            WHERE ci_id=@IdCita AND ISNULL(ci_estado,'A')='A'
              AND ISNULL(ci_estadocita,'N') NOT IN ('A','X')
              AND ISNULL(ci_estadocita,'N') NOT LIKE 'ATEND%' AND ISNULL(ci_estadocita,'N') NOT LIKE 'CANCEL%'{PermisoEditarCita}",
            new { IdCita = idCita, Observacion = observacion, Modalidad = modalidad, MedicoDestino = (int?)null, UsuarioSesion = _session.IdUser, AgendaCompleta = await PuedeVerAgendaCompletaAsync(), EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser) }) > 0;
    }

    public async Task<bool> ReagendarCitaAsync(int idCita, DateTime fecha, string hora, int idMedico, int idLocalidad, int idUsuario, string? observacion = null, string? modalidad = null)
    {
        if (_session.IdUser != idUsuario || !await PuedeUsarSucursalAgendaAsync(idLocalidad) ||
            (idMedico != _session.IdUser && !await PuedeVerAgendaCompletaAsync()))
            return false;
        if (idCita <= 0 || idMedico <= 0 || idLocalidad <= 0 || !TimeSpan.TryParse(hora, out var horaNueva)) return false;
        if (!await MedicoAtiendeEnLocalidadAsync(idMedico, idLocalidad)) return false;
        string horaNormalizada = $"{horaNueva.Hours:D2}:{horaNueva.Minutes:D2}";
        int cruces = await _db.ExecuteScalarAsync<int>(@"SELECT COUNT(1) FROM vt_citas
            WHERE ci_id<>@IdCita AND ci_usuario=@IdMedico AND ci_localidad=@IdLocalidad
              AND CAST(ci_fecha AS date)=@Fecha AND LEFT(RTRIM(ci_hora),5)=LEFT(@Hora,5) AND ISNULL(ci_estado,'A')='A'",
            new { IdCita = idCita, IdMedico = idMedico, IdLocalidad = idLocalidad, Fecha = fecha.Date, Hora = horaNormalizada });
        if (cruces > 0) return false;
        var columnas = await ObtenerColumnasTablaAsync("vt_citas");
        var adicionales = new List<string> { "ci_estadocita='N'" };
        if (columnas.Contains("ci_HoraModificacion")) adicionales.Add("ci_HoraModificacion=GETDATE()");
        if (columnas.Contains("ci_usuarioPrincipal")) adicionales.Add("ci_usuarioPrincipal=@IdUsuario");
        if (observacion is not null) adicionales.Add("ci_observacion=@Observacion");
        if (modalidad is not null) adicionales.Add("ci_modalidad=@Modalidad");
        string extra = "," + string.Join(',', adicionales);
        await CitaCorreoAutomatico.AsegurarEsquemaAsync(_db);
        int rows = await _db.ExecuteScalarAsync<int>($@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            UPDATE vt_citas SET ci_fecha=@Fecha,ci_hora=@Hora,ci_usuario=@IdMedico,
            ci_localidad=@IdLocalidad,idEmpresa=(SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id=@IdLocalidad),
            ci_estado='A'{extra} WHERE ci_id=@IdCita AND ISNULL(ci_estado,'A')='A'
              AND ISNULL(ci_estadocita,'N') NOT IN ('A','E','X'){PermisoEditarCita};
            DECLARE @Filas int=@@ROWCOUNT;
            IF @Filas>0
            BEGIN
                {CitaCorreoAutomatico.ProgramarSql}
            END;
            COMMIT TRANSACTION;
            SELECT @Filas;",
            new { IdCita = idCita, Fecha = fecha.Date, Hora = horaNormalizada, IdMedico = idMedico, IdLocalidad = idLocalidad, IdUsuario = idUsuario, Observacion = observacion, Modalidad = modalidad, MedicoDestino = idMedico, UsuarioSesion = _session.IdUser, AgendaCompleta = await PuedeVerAgendaCompletaAsync(), EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser) });
        if (rows <= 0) return false;

        var confirmacion = await _db.QueryFirstOrDefaultAsync<CitaMedicaDto>(@"
            SELECT ci_id AS CiId, ci_fecha AS CiFecha, LEFT(RTRIM(ci_hora), 5) AS CiHora,
                   ci_usuario AS CiUsuario, ci_localidad AS CiLocalidad, ci_estado AS CiEstado
            FROM vt_citas
            WHERE ci_id = @IdCita;", new { IdCita = idCita });
        bool confirmado = confirmacion is not null &&
                         confirmacion.CiFecha.Date == fecha.Date &&
                         string.Equals(confirmacion.CiHora, horaNormalizada, StringComparison.Ordinal) &&
                         confirmacion.CiUsuario == idMedico &&
                         confirmacion.CiLocalidad == idLocalidad &&
                         string.Equals(confirmacion.CiEstado, "A", StringComparison.OrdinalIgnoreCase);
        if (!confirmado)
        {
            _logger.LogError("La actualización de reagendamiento de la cita {IdCita} no pudo verificarse.", idCita);
            return false;
        }

        await _db.RegistrarBitacoraAsync($"Reagendamiento de cita #{idCita} para {fecha:yyyy-MM-dd} {horaNormalizada}", idUsuario);
        return true;
    }

    public async Task<bool> CancelarCitaAsync(int idCita, string motivo, int idUsuario)
    {
        if (!_session.IsAuthenticated || idCita <= 0) return false;
        string motivoNormalizado = string.IsNullOrWhiteSpace(motivo) ? "Cancelada por el usuario" : motivo.Trim();
        int usuarioAuditoria = idUsuario > 0 ? idUsuario : 1;
        try
        {
            var columnas = await ObtenerColumnasTablaAsync("vt_citas");
            var cambios = new List<string> { "ci_estado='I'", "ci_estadocita='X'" };
            if (columnas.Contains("ci_refeliminacion")) cambios.Add("ci_refeliminacion=@Motivo");
            if (columnas.Contains("ci_delete")) cambios.Add("ci_delete=@IdUsuario");
            if (columnas.Contains("ci_HoraModificacion")) cambios.Add("ci_HoraModificacion=GETDATE()");
            await CitaCorreoAutomatico.AsegurarEsquemaAsync(_db);
            int rows = await _db.ExecuteScalarAsync<int>($@"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                {CitaCorreoAutomatico.ActivaSql}
                UPDATE vt_citas SET {string.Join(',', cambios)} WHERE ci_id=@IdCita{PermisoEditarCita};
                DECLARE @Filas int=@@ROWCOUNT;
                IF @Filas>0
                BEGIN
                    {CitaCorreoAutomatico.CancelarSql}
                END;
                COMMIT TRANSACTION;
                SELECT @Filas;", new { IdCita = idCita, Motivo = motivoNormalizado, IdUsuario = usuarioAuditoria, MedicoDestino = (int?)null, UsuarioSesion = _session.IdUser, AgendaCompleta = await PuedeVerAgendaCompletaAsync(), EsAdmin = EsRolSinRestriccionSucursal(_session.TipoUser) });
            if (rows > 0)
            {
                try
                {
                    await _db.RegistrarBitacoraAsync($"Cancelación de cita #{idCita}: {motivoNormalizado}", usuarioAuditoria);
                }
                catch
                {
                    // No bloquear la cancelación si falla la bitácora
                }
            }
            return rows > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cancelando cita #{IdCita} en SQL Server", idCita);
            throw;
        }
    }

    public async Task<bool> BloquearHorarioMedicoAsync(int idMedico, DateTime fecha, string horaDesde, string horaHasta, int idLocalidad)
    {
        try
        {
            int rows = await _db.ExecuteAsync(@"
                INSERT INTO vt_calendarizacionHorariosMedicos (cal_idmedico, cal_fecha, cal_desde, cal_hasta, cal_localidad, cal_estado)
                VALUES (@IdMedico, @Fecha, @Desde, @Hasta, @IdLocalidad, 'A')",
                new { IdMedico = idMedico, Fecha = fecha.Date, Desde = horaDesde, Hasta = horaHasta, IdLocalidad = idLocalidad });
            if (rows > 0) return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error bloqueando el horario médico en SQL Server");
            throw;
        }
        throw new InvalidOperationException("SQL Server no confirmó el bloqueo del horario.");
    }

    // =========================================================================
    // 4. FACTURACIÓN CONSOLIDADA / PROFORMAS
    // =========================================================================

    public Task<List<OrdenProformaResumenDto>> BuscarOrdenesParaProformaAsync(DateTime desde, DateTime hasta, string filtro = "") =>
        ConsultarOrdenesCerradasAsync(filtro, soloProcesos: false,
            desde: string.IsNullOrWhiteSpace(filtro) ? desde.Date : null,
            hasta: hasta.Date.AddDays(1));

    public Task<List<OrdenProformaResumenDto>> BuscarOrdenesParaFacturaAsync(string filtro, int? idOrden = null, string? periodo = null)
    {
        DateTime? desde = null;
        DateTime? hasta = null;
        bool modoCola = idOrden is null && string.IsNullOrWhiteSpace(filtro);
        if (modoCola && !string.IsNullOrWhiteSpace(periodo))
        {
            var hoy = DateTime.UtcNow.AddHours(-5).Date;
            switch (periodo.Trim().ToUpperInvariant())
            {
                case "DIARIA":
                    desde = hoy;
                    hasta = hoy.AddDays(1);
                    break;
                case "SEMANAL":
                    var offset = ((int)hoy.DayOfWeek + 6) % 7;
                    desde = hoy.AddDays(-offset);
                    hasta = hoy.AddDays(1);
                    break;
                case "MENSUAL":
                    desde = new DateTime(hoy.Year, hoy.Month, 1);
                    hasta = hoy.AddDays(1);
                    break;
                case "TOTAL":
                    break;
            }
        }
        return ConsultarOrdenesCerradasAsync(filtro, soloProcesos: false, idOrden: idOrden, desde: desde, hasta: hasta, modoColaFactura: modoCola);
    }

    private async Task<List<OrdenProformaResumenDto>> ConsultarOrdenesCerradasAsync(
        string filtro, bool soloProcesos, int? idOrden = null, DateTime? desde = null, DateTime? hasta = null, bool modoColaFactura = false)
    {
        if (_session.IdUser <= 0)
            return [];

        await Task.WhenAll(new[] { "vt_ordenAtencion", "hvt_ingresoHospitalizacion", "qvt_calendario_cirugias" }
            .Select(ObtenerColumnasTablaAsync));
        var cols = await ObtenerColumnasTablaAsync("vt_ordenAtencion");
        var colsIng = await ObtenerColumnasTablaAsync("hvt_ingresoHospitalizacion");
        var colsCir = await ObtenerColumnasTablaAsync("qvt_calendario_cirugias");
        string ingApplySql = colsIng.Contains("reqHospitalizacionOverride") && colsIng.Contains("reqCirugiaOverride")
            ? @"OUTER APPLY (
                    SELECT TOP (1) h.reqHospitalizacionOverride AS ReqHospOverride, h.reqCirugiaOverride AS ReqCirOverride
                    FROM dbo.hvt_ingresoHospitalizacion h
                    WHERE h.idOrden = o.ordenAten_id AND h.estado = 'A'
                ) ing"
            : "OUTER APPLY (SELECT CAST(NULL AS bit) AS ReqHospOverride, CAST(NULL AS bit) AS ReqCirOverride) ing";
        string cirOrdCondSql = colsCir.Contains("id_orden")
            ? "OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')"
            : string.Empty;
        string colFactura = cols.Contains("ordenaten_factura") && cols.Contains("ordenaten_numfacbc") ? "CASE WHEN o.ordenaten_numfacBC LIKE 'PROF-%' THEN 'N' ELSE RTRIM(ISNULL(o.ordenaten_factura, 'N')) END" : cols.Contains("ordenaten_factura") ? "RTRIM(ISNULL(o.ordenaten_factura, 'N'))" : "'N'";
        string colNumFac = cols.Contains("ordenaten_numfacBC") ? "RTRIM(ISNULL(o.ordenaten_numfacBC, ''))" : "''";
        string exprNoFacturada = $"CASE WHEN {colFactura} = 'S' THEN 1 ELSE 0 END";
        var texto = filtro.Trim().TrimStart('#').Trim();
        bool esColaFactura = !soloProcesos && idOrden is null && texto.Length == 0
            && (modoColaFactura || (desde is null && hasta is null));
        const string ordenColaFactura = """
            CASE WHEN o.ordenAten_idlocalidad = @LocalidadSesion THEN 0 ELSE 1 END,
            CASE WHEN o.ordenAten_fechaProcesado IS NOT NULL THEN 0 ELSE 1 END,
            ISNULL(o.ordenAten_fechaProcesado, o.ordenAten_fecha) DESC,
            o.ordenAten_id DESC
            """;
        string columnasOrden = $@"
                o.ordenAten_id AS IdOrden,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                CAST(COALESCE(ing.ReqHospOverride, CAST(ISNULL(f.med_requiereHospitalizacion, 0) AS bit), 0) AS bit) AS RequiereHospitalizacion,
                CAST(COALESCE(
                    ing.ReqCirOverride,
                    CASE WHEN f.med_pregunta IS NOT NULL
                         THEN CAST(CASE WHEN f.med_pregunta = 'S' THEN 1 ELSE 0 END AS bit)
                         ELSE NULL END,
                    CASE WHEN f.med_pregunta IS NULL
                              AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                                   OR ISNULL(o.ordenAten_Despacho, 0) = 4
                                   OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                                   {cirOrdCondSql})
                         THEN 1 ELSE 0 END
                ) AS bit) AS RequiereCirugia,
                o.ordenAten_nhcl AS Nhcl,
                o.ordenAten_idcliente AS IdCliente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                RTRIM(ISNULL(c.pa_email, '')) AS ClienteEmail,
                RTRIM(ISNULL(c.pa_movil, ISNULL(c.pa_telefono, ''))) AS ClienteTelefono,
                RTRIM(ISNULL(c.pa_direccion, '')) AS ClienteDireccion,
                RTRIM(ISNULL(p.mas_nombre, '')) AS MascotaNombre,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad,
                ISNULL(u.user_esp_numero, 0) AS IdEspecialidadMedico,
                RTRIM(ISNULL(u.user_nombre, '')) AS MedicoTratante,
                TRY_CONVERT(datetime, NULLIF(LTRIM(RTRIM(f.contmtiempo)), '')) AS ProximaCitaSugerida,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    o.ordenAten_fecha,
                    GETDATE()
                ) AS FechaOrden,
                RTRIM(ISNULL(o.ordenAten_etapa, '')) AS EtapaActual,
                {colFactura} AS FacturadoBc,
                {colNumFac} AS NumeroFacturaBc,
                CAST(CASE WHEN {exprNoFacturada} = 0 AND {AltaClinica.PendienteDeAlta} THEN 1 ELSE 0 END AS bit) AS PendienteAlta";
        string detalleOrden = $@"
            LEFT JOIN vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN vt_clientes c ON c.pa_codigo = o.ordenAten_idcliente
            LEFT JOIN vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            OUTER APPLY (
                SELECT TOP (1) f.med_requiereHospitalizacion, f.med_pregunta, f.contmtiempo
                FROM vt_fichamedica f
                WHERE f.med_orden = o.ordenAten_id AND f.med_nhcl = o.ordenAten_nhcl
                ORDER BY f.sec DESC
            ) f
            {ingApplySql}";
        string filtroControlConCargos = $@"
                  AND (
                      ISNULL(o.ordenAten_tipoConsulta, 0) <> 4
                      OR EXISTS (SELECT 1 FROM dbo.vt_procedimientos p WHERE p.proc_idOrden = o.ordenAten_id AND UPPER(LTRIM(RTRIM(ISNULL(p.proc_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO'))
                      OR EXISTS (SELECT 1 FROM dbo.vt_vacunas v WHERE v.vacuna_orden = o.ordenAten_id AND ISNULL(v.vacuna_estado, 'A') = 'A' AND ISNULL(v.vacuna_idprod, 0) > 0)
                      OR EXISTS (SELECT 1 FROM dbo.vt_medicinas m WHERE m.med_id_orden = o.ordenAten_id AND (
                            (LTRIM(RTRIM(ISNULL(m.med_tipo, ''))) = 'C' AND CAST(ISNULL(m.med_cantidad, 0) AS decimal(18,4)) > 0)
                            OR (ISNULL(NULLIF(LTRIM(RTRIM(m.med_tipo)), ''), 'M') <> 'C'
                                AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
                                AND (CAST(ISNULL(m.med_cantidad1, 0) AS decimal(18,4)) > 0 OR CAST(ISNULL(m.med_cantidad, 0) AS decimal(18,4)) > 0))))
                      OR EXISTS (SELECT 1 FROM dbo.vt_labOrdenes l WHERE l.labO_id_orden = o.ordenAten_id AND UPPER(LTRIM(RTRIM(ISNULL(l.labO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO'))
                      OR EXISTS (SELECT 1 FROM dbo.vt_rxOrdenes r WHERE r.rxO_id_orden = o.ordenAten_id AND UPPER(LTRIM(RTRIM(ISNULL(r.rxO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO'))
                      OR EXISTS (SELECT 1 FROM dbo.vt_fisioterapia_ordenes fi WHERE fi.fisioO_id_orden = o.ordenAten_id AND ISNULL(fi.fisioO_estado, 'A') = 'A')
                      OR EXISTS (SELECT 1 FROM dbo.hvt_cabMonitoreoMedBC hm WHERE hm.ordenId = o.ordenAten_id AND hm.modulo = 'Monitoreo' AND ISNULL(hm.estado, 'A') = 'A' AND hm.grupo IN ('ENTREGADO', 'PENDIENTE'))
                      OR EXISTS (SELECT 1 FROM dbo.vt_proformaCargosManuales cm WHERE cm.IdOrden = o.ordenAten_id)
                      OR EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = o.ordenAten_id AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
                      OR EXISTS (SELECT 1 FROM dbo.hvt_ingresoHospitalizacion hi WHERE hi.idOrden = o.ordenAten_id AND ISNULL(hi.estado, 'A') = 'A')
                      OR EXISTS (SELECT 1 FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WHERE cpe.IdEmpresa = COALESCE(o.idEmpresa, (SELECT TOP 1 l.idEmpresa FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad)) AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = N'CONTROL / REVISION' AND ISNULL(cpe.Precio, 0) > 0)
                      {(colsCir.Contains("id_orden") ? "OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')" : string.Empty)}
                  )";
        string sqlOrden = esColaFactura
            ? $@"
            WITH Cola AS (
                SELECT TOP (200) o.ordenAten_id
                FROM vt_ordenAtencion o
                WHERE (o.ordenAten_estado IN ('A', 'E', 'T') OR o.ordenAten_estado IS NULL)
                  AND {AlcanceOrden}
                  AND {exprNoFacturada} = 0
                  AND NOT {AltaClinica.PendienteDeAlta}
                  AND (@Desde IS NULL OR o.ordenAten_fecha >= @Desde)
                  AND (@Hasta IS NULL OR o.ordenAten_fecha < @Hasta)
                  {filtroControlConCargos}
                ORDER BY {ordenColaFactura}
            )
            SELECT {columnasOrden}
            FROM Cola
            INNER JOIN vt_ordenAtencion o ON o.ordenAten_id = Cola.ordenAten_id
            {detalleOrden}
            ORDER BY {ordenColaFactura};"
            : $@"
            SELECT TOP (30) {columnasOrden}
            FROM vt_ordenAtencion o
            {detalleOrden}
            WHERE ((@SoloProcesos = 1 AND o.ordenAten_estado IN ('A', 'E', 'T'))
                   OR (@SoloProcesos = 0 AND ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E', 'T')))
              AND {AlcanceOrden}
              AND (@SoloProcesos = 0
                   OR COALESCE(ing.ReqHospOverride, CAST(ISNULL(f.med_requiereHospitalizacion, 0) AS bit), 0) = 1
                   OR f.med_pregunta = 'S'
                   OR (f.med_pregunta IS NULL AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3 OR ISNULL(o.ordenAten_Despacho, 0) = 4 OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano' {cirOrdCondSql})))
              AND (@IdOrden IS NULL OR o.ordenAten_id = @IdOrden)
              AND (@SoloProcesos = 1 OR @IdOrden IS NOT NULL OR @Filtro <> '' OR {exprNoFacturada} = 0)
              AND (@Desde IS NULL OR o.ordenAten_fecha >= @Desde)
              AND (@Hasta IS NULL OR o.ordenAten_fecha < @Hasta)
              AND (@Filtro = ''
                   OR LTRIM(RTRIM(ISNULL(c.pa_cedula, ''))) = @Filtro
                   OR (LEN(@Filtro) >= 6 AND LTRIM(RTRIM(ISNULL(c.pa_cedula, ''))) LIKE @Filtro + '%')
                   OR (LEN(@Filtro) = 13 AND RIGHT(@Filtro, 3) = '001'
                       AND LTRIM(RTRIM(ISNULL(c.pa_cedula, ''))) = LEFT(@Filtro, 10))
                   OR (@Numero IS NOT NULL AND (
                       (o.ordenAten_folioEmpresa = @Numero OR (o.ordenAten_folioEmpresa IS NULL AND o.ordenAten_id = @Numero))
                       OR (p.mas_folioEmpresa = @Numero OR (p.mas_folioEmpresa IS NULL AND o.ordenAten_nhcl = @Numero))))
                   OR (@Numero IS NULL AND (
                       p.mas_nombre LIKE '%' + @Filtro + '%'
                       OR CONCAT(RTRIM(c.pa_apellidos), ' ', RTRIM(c.pa_nombres)) LIKE '%' + @Filtro + '%'
                       OR CONCAT(RTRIM(c.pa_nombres), ' ', RTRIM(c.pa_apellidos)) LIKE '%' + @Filtro + '%')))
            ORDER BY CASE WHEN @SoloProcesos = 0 AND o.ordenAten_id = @Numero THEN 0 ELSE 1 END,
                     CASE WHEN @SoloProcesos = 0 THEN (CASE WHEN o.ordenAten_idlocalidad = @LocalidadSesion THEN 0 ELSE 1 END) ELSE 0 END,
                     CASE WHEN @SoloProcesos = 0 THEN {exprNoFacturada} ELSE 0 END,
                     CASE WHEN @SoloProcesos = 0 THEN (CASE WHEN o.ordenAten_fechaProcesado IS NOT NULL THEN 0 ELSE 1 END) ELSE 0 END,
                     ISNULL(o.ordenAten_fechaProcesado, o.ordenAten_fecha) DESC,
                     o.ordenAten_id DESC;";

        return (await _db.QueryAsync<OrdenProformaResumenDto>(sqlOrden, new
        {
            IdOrden = idOrden,
            SoloProcesos = soloProcesos,
            Desde = desde,
            Hasta = hasta,
            Filtro = texto,
            Numero = int.TryParse(texto, out var numero) ? (int?)numero : null,
            Rol = _session.TipoUser,
            LocalidadSesion = ResolverLocalidadActiva(),
            UsuarioSesion = _session.IdUser,
            VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser)
        })).ToList();
    }

    private const string ConsumosClinicosSql = """
        WITH Salidas AS (
            SELECT Origen, IdRegistro, CodigoProducto, SUM(Cantidad - Devuelto) AS Cantidad
            FROM dbo.vt_salidaClinicaLote
            WHERE IdOrden = @IdOrden
            GROUP BY Origen, IdRegistro, CodigoProducto
        ),
        ConsumosRegistrados AS (
            SELECT m.id AS IdRegistro, m.ordenId AS IdOrden, 'HOSPITALIZACION' AS OrigenModulo,
                   ISNULL(d.CodigoProducto, TRY_CONVERT(int, m.med_iddinamics)) AS CodigoProducto, RTRIM(CONVERT(varchar(50), m.codigoprod)) AS CodigoItemBc,
                   ISNULL(m.proddescripcion, '') AS DescripcionItem, ISNULL(d.Cantidad, m.cantprod) AS Cantidad,
                   ISNULL(m.precioprod, 0) AS PrecioUnitario, ISNULL(m.fecha, GETDATE()) AS FechaCargo, 'MON' AS OrigenRegistro, 0 AS Agrupar
            FROM dbo.hvt_cabMonitoreoMedBC m
            LEFT JOIN Salidas d ON d.Origen = 'MON' AND d.IdRegistro = m.id
            WHERE m.ordenId = @IdOrden AND m.modulo = 'Monitoreo' AND ISNULL(m.estado, 'A') = 'A'
              AND (d.IdRegistro IS NOT NULL OR m.grupo = 'ENTREGADO')
            UNION ALL
            SELECT q.id, q.ordenId,
                   CASE WHEN q.modulo IN ('EnfermeriaIng', 'FichaHospital') OR
                             (q.modulo = 'EnCirugia' AND @RequiereCirugia = 0 AND @RequiereHospitalizacion = 1)
                        THEN 'HOSPITALIZACION' ELSE 'QUIROFANO' END,
                   d.CodigoProducto, RTRIM(CONVERT(varchar(50), q.codigoprod)),
                   ISNULL(q.proddescripcion, ''), ISNULL(d.Cantidad, q.cantprod), ISNULL(q.precioprod, 0), ISNULL(q.fecha, GETDATE()), 'QUI', CASE WHEN q.modulo = 'FichaHospital' THEN 1 ELSE 0 END
            FROM dbo.qvt_productosUtilizados q
            LEFT JOIN Salidas d ON d.Origen = 'QUI' AND d.IdRegistro = q.id
            WHERE q.ordenId = @IdOrden AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
              AND (ISNULL(q.modulo, '') <> 'FichaHospital' OR d.Cantidad > 0 OR ISNULL(q.observaciones, '') LIKE '%[[]SIN_INV]%')
              AND (d.IdRegistro IS NOT NULL OR ISNULL(q.observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%' OR ISNULL(q.observaciones, '') LIKE '%[[]SIN_INV]%')
        ),
        ConsumosClinicos AS (
            SELECT IdRegistro, IdOrden, OrigenModulo, CodigoProducto, CodigoItemBc, DescripcionItem,
                   Cantidad, PrecioUnitario, FechaCargo, OrigenRegistro
            FROM ConsumosRegistrados WHERE Agrupar = 0
            UNION ALL
            SELECT MIN(IdRegistro), IdOrden, OrigenModulo, CodigoProducto, CodigoItemBc, DescripcionItem,
                   SUM(Cantidad), PrecioUnitario, MIN(FechaCargo), OrigenRegistro
            FROM ConsumosRegistrados WHERE Agrupar = 1
            GROUP BY IdOrden, OrigenModulo, CodigoProducto, CodigoItemBc, DescripcionItem, PrecioUnitario, OrigenRegistro
        )
        """;

    public async Task<OrdenProformaResumenDto?> ObtenerDetalleProformaOrdenAsync(int idOrden)
    {
        var orden = (await ConsultarOrdenesCerradasAsync("", soloProcesos: false, idOrden: idOrden)).SingleOrDefault();
        if (orden is null)
            return null;
        return await ObtenerDetalleProformaInternoAsync(orden, idEmpresaForzada: null);
    }

    public async Task<List<OrdenProformaResumenDto>> ObtenerOrdenesProformaMovilAsync(int idEmpresa, int idCliente, int? nhcl = null)
    {
        if (idEmpresa <= 0 || idCliente <= 0)
            return [];

        await Task.WhenAll(new[] { "vt_ordenAtencion", "hvt_ingresoHospitalizacion", "qvt_calendario_cirugias" }
            .Select(ObtenerColumnasTablaAsync));
        var cols = await ObtenerColumnasTablaAsync("vt_ordenAtencion");
        var colsIng = await ObtenerColumnasTablaAsync("hvt_ingresoHospitalizacion");
        var colsCir = await ObtenerColumnasTablaAsync("qvt_calendario_cirugias");
        string ingApplySql = colsIng.Contains("reqHospitalizacionOverride") && colsIng.Contains("reqCirugiaOverride")
            ? @"OUTER APPLY (
                    SELECT TOP (1) h.reqHospitalizacionOverride AS ReqHospOverride, h.reqCirugiaOverride AS ReqCirOverride
                    FROM dbo.hvt_ingresoHospitalizacion h WITH (NOLOCK)
                    WHERE h.idOrden = o.ordenAten_id AND h.estado = 'A'
                ) ing"
            : "OUTER APPLY (SELECT CAST(NULL AS bit) AS ReqHospOverride, CAST(NULL AS bit) AS ReqCirOverride) ing";
        string cirOrdCondSql = colsCir.Contains("id_orden")
            ? "OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q WITH (NOLOCK) WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')"
            : string.Empty;
        string colFactura = cols.Contains("ordenaten_factura") && cols.Contains("ordenaten_numfacbc")
            ? "CASE WHEN o.ordenaten_numfacBC LIKE 'PROF-%' THEN 'N' ELSE RTRIM(ISNULL(o.ordenaten_factura, 'N')) END"
            : cols.Contains("ordenaten_factura") ? "RTRIM(ISNULL(o.ordenaten_factura, 'N'))" : "'N'";
        string colNumFac = cols.Contains("ordenaten_numfacBC") ? "RTRIM(ISNULL(o.ordenaten_numfacBC, ''))" : "''";

        string sql = $"""
            SELECT TOP (40)
                o.ordenAten_id AS IdOrden,
                CONVERT(varchar(20),CASE WHEN o.ordenAten_folioEmpresa>0 THEN o.ordenAten_folioEmpresa END) AS FolioOrden,RTRIM(ISNULL(lm.loc_descripcion,'')) AS SucursalOrden,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                CAST(COALESCE(ing.ReqHospOverride, CAST(ISNULL(f.med_requiereHospitalizacion, 0) AS bit), 0) AS bit) AS RequiereHospitalizacion,
                CAST(COALESCE(
                    ing.ReqCirOverride,
                    CASE WHEN f.med_pregunta IS NOT NULL
                         THEN CAST(CASE WHEN f.med_pregunta = 'S' THEN 1 ELSE 0 END AS bit)
                         ELSE NULL END,
                    CASE WHEN f.med_pregunta IS NULL
                              AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                                   OR ISNULL(o.ordenAten_Despacho, 0) = 4
                                   OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                                   {cirOrdCondSql})
                         THEN 1 ELSE 0 END
                ) AS bit) AS RequiereCirugia,
                o.ordenAten_nhcl AS Nhcl,
                o.ordenAten_idcliente AS IdCliente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS ClienteNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS ClienteCedula,
                RTRIM(ISNULL(c.pa_email, '')) AS ClienteEmail,
                RTRIM(ISNULL(c.pa_movil, ISNULL(c.pa_telefono, ''))) AS ClienteTelefono,
                RTRIM(ISNULL(c.pa_direccion, '')) AS ClienteDireccion,
                RTRIM(ISNULL(p.mas_nombre, '')) AS MascotaNombre,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                ISNULL(o.ordenAten_idMedico, 0) AS IdMedico,
                ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad,
                ISNULL(u.user_esp_numero, 0) AS IdEspecialidadMedico,
                RTRIM(ISNULL(u.user_nombre, '')) AS MedicoTratante,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    o.ordenAten_fecha,
                    GETDATE()
                ) AS FechaOrden,
                RTRIM(ISNULL(o.ordenAten_etapa, '')) AS EtapaActual,
                {colFactura} AS FacturadoBc,
                {colNumFac} AS NumeroFacturaBc,
                CAST(CASE WHEN {AltaClinica.PendienteDeAlta} THEN 1 ELSE 0 END AS bit) AS PendienteAlta
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            JOIN dbo.vt_localidades lm ON lm.loc_id=o.ordenAten_idlocalidad AND lm.idEmpresa=@IdEmpresa
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=o.ordenAten_nhcl AND p.mas_idcliente=@IdCliente
                AND (p.idEmpresa=@IdEmpresa OR (p.idEmpresa IS NULL AND @IdEmpresa=1000001))
                AND p.mas_estado='A' AND ISNULL(p.fallecido,0)=0
            JOIN dbo.vt_clientes c ON c.pa_codigo=o.ordenAten_idcliente AND c.idEmpresa=@IdEmpresa AND ISNULL(c.pa_estado,'A')='A'
            LEFT JOIN dbo.vt_especie e WITH (NOLOCK) ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_usuarios u WITH (NOLOCK) ON u.user_numero = o.ordenAten_idMedico
            OUTER APPLY (
                SELECT TOP (1) f.med_requiereHospitalizacion, f.med_pregunta
                FROM dbo.vt_fichamedica f WITH (NOLOCK)
                WHERE f.med_orden = o.ordenAten_id AND f.med_nhcl = o.ordenAten_nhcl
                ORDER BY f.sec DESC
            ) f
            {ingApplySql}
            WHERE ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E', 'T')
              AND o.ordenAten_idcliente = @IdCliente
              AND (o.idEmpresa=@IdEmpresa OR o.idEmpresa IS NULL)
              AND (@Nhcl IS NULL OR o.ordenAten_nhcl = @Nhcl)
              AND ({colFactura}) <> 'S'
            ORDER BY ISNULL(o.ordenAten_fechaProcesado, o.ordenAten_fecha) DESC, o.ordenAten_id DESC;
            """;

        return (await _db.QueryAsync<OrdenProformaResumenDto>(sql, new { IdEmpresa = idEmpresa, IdCliente = idCliente, Nhcl = nhcl })).ToList();
    }

    public async Task<OrdenProformaResumenDto?> ObtenerDetalleProformaMovilAsync(int idEmpresa, int idCliente, int idOrden)
    {
        if (idEmpresa <= 0 || idCliente <= 0 || idOrden <= 0)
            return null;

        var ordenes = await ObtenerOrdenesProformaMovilAsync(idEmpresa, idCliente);
        var orden = ordenes.FirstOrDefault(x => x.IdOrden == idOrden);
        if (orden is null)
            return null;

        return await ObtenerDetalleProformaInternoAsync(orden, idEmpresaForzada: idEmpresa);
    }

    private async Task<OrdenProformaResumenDto> ObtenerDetalleProformaInternoAsync(OrdenProformaResumenDto orden, int? idEmpresaForzada)
    {
        int idOrden = orden.IdOrden;
        // La base es remota: cada consulta cuesta un viaje. Las que no dependen entre sí se lanzan a la vez.
        var itemsOrdenTask = ObtenerItemsParaFacturaOrdenInternoAsync(idOrden, 0, idEmpresaForzada, incluirEstadias: false); // 0 = usa la sucursal de la orden
        var estadiasTask = CalcularEstadiasAsync();

        const string sqlConsumos = """
            SELECT id AS IdRegistro, ordenId AS IdOrden, 'HOSPITALIZACION' AS OrigenModulo,
                   RTRIM(ISNULL(CONVERT(varchar(50), codigoprod), '')) AS CodigoItemBc, RTRIM(ISNULL(proddescripcion, '')) AS DescripcionItem,
                   ISNULL(cantprod, 0) AS Cantidad, ISNULL(precioprod, 0) AS PrecioUnitario, ISNULL(fecha, GETDATE()) AS FechaCargo
            FROM hvt_cabMonitoreoMedBC m
            WHERE NOT EXISTS (SELECT 1 FROM dbo.vt_salidaClinicaLote d WHERE d.Origen = 'MON' AND d.IdRegistro = m.id)
              AND ISNULL(m.grupo, '') NOT IN ('PENDIENTE', 'ENTREGADO')
              AND ordenId = @IdOrden AND modulo = 'Monitoreo' AND ISNULL(estado, 'A') = 'A'
              AND ISNULL(cantprod, 0) > 0
            UNION ALL
            SELECT id, ordenId,
                   CASE WHEN modulo = 'EnfermeriaIng' OR
                             (modulo = 'EnCirugia' AND @RequiereCirugia = 0 AND @RequiereHospitalizacion = 1)
                        THEN 'HOSPITALIZACION' ELSE 'QUIROFANO' END,
                   RTRIM(ISNULL(CONVERT(varchar(50), codigoprod), '')), RTRIM(ISNULL(proddescripcion, '')),
                   ISNULL(cantprod, 0), ISNULL(precioprod, 0), ISNULL(fecha, GETDATE())
            FROM qvt_productosUtilizados q
            WHERE NOT EXISTS (SELECT 1 FROM dbo.vt_salidaClinicaLote d WHERE d.Origen = 'QUI' AND d.IdRegistro = q.id)
              AND ISNULL(q.observaciones, '') NOT LIKE '%[[]FARMACIA:ENTREGADO]%'
              AND ISNULL(q.observaciones, '') NOT LIKE '%[[]SIN_INV]%'
              AND ordenId = @IdOrden AND modulo IN ('EnfermeriaIng', 'EnCirugia', 'PreAnestesia')
              AND ISNULL(estado, 'Vigente') IN ('Vigente', 'A') AND ISNULL(cantprod, 0) > 0;
            """;

        var parametros = new { IdOrden = idOrden, orden.RequiereCirugia, orden.RequiereHospitalizacion };
        var clinicosTask = _db.QueryAsync<ItemFacturableProformaDto>(ConsumosClinicosSql + "\nSELECT * FROM ConsumosClinicos;", parametros);
        var consumosTask = _db.QueryAsync<ItemFacturableProformaDto>(sqlConsumos, parametros);
        var hospitalTask = ObtenerCargosHistoricosAsync(idOrden, "HOSPITALIZACION", "vt_facturasBChospi");
        var cirugiaTask = ObtenerCargosHistoricosAsync(idOrden, "QUIROFANO", "vt_facturasBCquirofano");
        var protocoloTask = ObtenerColumnasTablaAsync("qvt_Protocolo");
        var manualesTask = _db.QueryAsync<ItemFacturableProformaDto>("""
            IF OBJECT_ID(N'dbo.vt_proformaCargosManuales', N'U') IS NOT NULL
                SELECT IdRegistro, IdOrden, OrigenModulo, CodigoItemBc, DescripcionItem,
                       Cantidad, PrecioUnitario, FechaCargo
                FROM dbo.vt_proformaCargosManuales
                WHERE IdOrden = @IdOrden
                ORDER BY IdRegistro;
            """, new { IdOrden = idOrden });
        var items = (await clinicosTask).ToList();
        items.AddRange(await consumosTask);
        var cargosHospital = await hospitalTask;
        var cargosCirugia = await cirugiaTask;
        foreach (var cargos in new[] { cargosHospital, cargosCirugia })
        {
            if (cargos.Count > 0 && !items.Any(item => item.OrigenModulo == cargos[0].OrigenModulo))
                items.AddRange(cargos);
        }

        items.AddRange(await manualesTask);

        var colsCirProf = await ObtenerColumnasTablaAsync("qvt_calendario_cirugias");
        if (colsCirProf.Contains("id_orden"))
        {
            var tieneIdCirProt = (await protocoloTask).Contains("id_cirugia");
            var filtroCirProt = tieneIdCirProt
                ? "AND (qp.id_cirugia = q.sec OR (ISNULL(qp.id_cirugia, 0) = 0 AND q.id_orden = @IdOrden))"
                : "AND q.id_orden = @IdOrden";

            items.AddRange(await _db.QueryAsync<ItemFacturableProformaDto>($"""
                DECLARE @IdEmpresaOrden INT = (
                    SELECT TOP (1) NULLIF(ISNULL(NULLIF(o.idEmpresa, 0), l.idEmpresa), 0)
                    FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
                    LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON l.loc_id = o.ordenAten_idlocalidad
                    WHERE o.ordenAten_id = @IdOrden
                );

                SELECT
                    q.sec AS IdRegistro,
                    @IdOrden AS IdOrden,
                    'QUIROFANO' AS OrigenModulo,
                    COALESCE(NULLIF(RTRIM(pr.CODIGO_PRINCIPAL), ''), NULLIF(RTRIM(CONVERT(varchar(50), q.codprocedimiento)), ''), 'CIR-' + CONVERT(varchar(20), q.sec)) AS CodigoItemBc,
                    COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(RTRIM(q.nomprocedimiento), ''), 'Procedimiento quirúrgico') AS DescripcionItem,
                    CAST(1 AS decimal(18,4)) AS Cantidad,
                    CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                    COALESCE(q.fechacirugia, GETDATE()) AS FechaCargo
                FROM dbo.qvt_calendario_cirugias q WITH (NOLOCK)
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr WITH (NOLOCK)
                    ON pr.CODIGO = q.codprocedimiento
                   AND (@IdEmpresaOrden IS NULL OR pr.IDEMPRESA = @IdEmpresaOrden)
                WHERE q.estado = 'A'
                  AND EXISTS (
                      SELECT 1
                      FROM dbo.qvt_Protocolo qp WITH (NOLOCK)
                      WHERE qp.idOrden = @IdOrden
                        {filtroCirProt}
                        AND NULLIF(LTRIM(RTRIM(ISNULL(qp.horaFin, ''))), '') IS NOT NULL
                  )
                ORDER BY q.sec;
                """, new { IdOrden = idOrden }));
        }

        var itemsOrden = await itemsOrdenTask;
        foreach (var itemOrden in itemsOrden)
        {
            if (itemOrden.Cantidad <= 0 || itemOrden.PrecioUnitario <= 0)
                continue;
            var origenUpper = (itemOrden.Origen ?? string.Empty).Trim().ToUpperInvariant();
            if (origenUpper is "HOSPITALIZACION_DIAS" or "RECUPERACION_HORAS" or "CARGO_CLINICO" ||
                origenUpper.StartsWith("CONSUMO_", StringComparison.Ordinal))
            {
                continue;
            }
            if (origenUpper == "CIRUGIA_PROGRAMADA" && items.Any(x =>
                string.Equals(x.OrigenModulo, "QUIROFANO", StringComparison.OrdinalIgnoreCase) &&
                ((!string.IsNullOrWhiteSpace(itemOrden.CodPrincipal) &&
                  string.Equals(x.CodigoItemBc?.Trim(), itemOrden.CodPrincipal.Trim(), StringComparison.OrdinalIgnoreCase)) ||
                 (!string.IsNullOrWhiteSpace(itemOrden.Descripcion) &&
                  string.Equals(x.DescripcionItem?.Trim(), itemOrden.Descripcion.Trim(), StringComparison.OrdinalIgnoreCase)))))
            {
                continue;
            }

            var moduloMapeado = origenUpper switch
            {
                "CONSULTA" or "CONSULTA_MODALIDAD" => "CONSULTA",
                "PROCEDIMIENTO" => "PROCEDIMIENTO",
                "VACUNACION" => "VACUNACION",
                "CONSULTA_INSUMO" or "FARMACIA" => "FARMACIA",
                "LABORATORIO" => "LABORATORIO",
                "IMAGEN" => "IMAGEN",
                "FISIOTERAPIA" => "FISIOTERAPIA",
                "CIRUGIA_PROGRAMADA" => "QUIROFANO",
                _ => "CONSULTA"
            };

            items.Add(new ItemFacturableProformaDto
            {
                IdRegistro = itemOrden.SecOrigen,
                IdOrden = idOrden,
                OrigenModulo = moduloMapeado,
                CodigoItemBc = !string.IsNullOrWhiteSpace(itemOrden.CodPrincipal)
                    ? itemOrden.CodPrincipal
                    : (itemOrden.CodProducto > 0 ? itemOrden.CodProducto.ToString() : string.Empty),
                DescripcionItem = itemOrden.Descripcion,
                UnidadMedida = itemOrden.UnidadMedida ?? string.Empty,
                Cantidad = itemOrden.Cantidad,
                PrecioUnitario = itemOrden.PrecioUnitario,
                FechaCargo = orden.FechaOrden,
                EstadoFacturacion = "PENDIENTE",
                Seleccionado = true
            });
        }

        var agrupados = items
            .Where(item => item.Cantidad > 0 && item.PrecioUnitario > 0)
            .GroupBy(item => new
            {
                Modulo = (item.OrigenModulo ?? string.Empty).Trim().ToUpperInvariant(),
                Codigo = (item.CodigoItemBc ?? string.Empty).Trim().ToUpperInvariant(),
                Desc = (item.DescripcionItem ?? string.Empty).Trim().ToUpperInvariant(),
                item.PrecioUnitario
            })
            .Select(g =>
            {
                var primero = g.First();
                return new ItemFacturableProformaDto
                {
                    IdRegistro = primero.IdRegistro,
                    IdOrden = primero.IdOrden,
                    OrigenModulo = primero.OrigenModulo,
                    CodigoItemBc = primero.CodigoItemBc,
                    DescripcionItem = primero.DescripcionItem,
                    UnidadMedida = primero.UnidadMedida,
                    Cantidad = g.Sum(x => x.Cantidad),
                    PrecioUnitario = primero.PrecioUnitario,
                    FechaCargo = g.Max(x => x.FechaCargo),
                    EstadoFacturacion = primero.EstadoFacturacion,
                    Seleccionado = true
                };
            })
            .ToList();

        var codigos = agrupados
            .Select(x => x.CodigoItemBc?.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (codigos.Length > 0)
        {
            var unidades = await _db.QueryAsync<(string Codigo, string Unidad)>("""
                SELECT DISTINCT
                    RTRIM(CAST(p.CODIGO AS varchar(50))) AS Codigo,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS Unidad
                FROM dbo.PRODUCTO p
                WHERE CAST(p.CODIGO AS varchar(50)) IN @Codigos
                   OR RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')) IN @Codigos
                UNION
                SELECT DISTINCT
                    RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')) AS Codigo,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS Unidad
                FROM dbo.PRODUCTO p
                WHERE RTRIM(ISNULL(p.CODIGO_PRINCIPAL, '')) IN @Codigos;
                """, new { Codigos = codigos });

            var mapaUnidades = unidades
                .Where(u => !string.IsNullOrWhiteSpace(u.Codigo))
                .GroupBy(u => u.Codigo.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Unidad, StringComparer.OrdinalIgnoreCase);

            foreach (var item in agrupados)
            {
                if (!string.IsNullOrWhiteSpace(item.CodigoItemBc) &&
                    mapaUnidades.TryGetValue(item.CodigoItemBc.Trim(), out var unidad))
                {
                    item.UnidadMedida = unidad;
                }
            }
        }

        var (estadiaProforma, recProforma) = await estadiasTask;
        if (estadiaProforma.Aplica)
        {
            agrupados.Insert(0, new ItemFacturableProformaDto
            {
                IdRegistro = -idOrden,
                IdOrden = idOrden,
                OrigenModulo = "HOSPITALIZACION",
                CodigoItemBc = "HOSP-DIA",
                DescripcionItem = $"Hospitalización ({estadiaProforma.EtiquetaDuracion})",
                UnidadMedida = "DIA",
                Cantidad = estadiaProforma.DiasProporcionales,
                PrecioUnitario = estadiaProforma.PrecioDia,
                FechaCargo = estadiaProforma.FechaInicio,
                EstadoFacturacion = "PENDIENTE",
                Seleccionado = true
            });
        }

        if (recProforma.Aplica)
        {
            agrupados.Insert(estadiaProforma.Aplica ? 1 : 0, new ItemFacturableProformaDto
            {
                IdRegistro = -(idOrden + 1000000),
                IdOrden = idOrden,
                OrigenModulo = "QUIROFANO",
                CodigoItemBc = "RECUP-HR",
                DescripcionItem = $"Recuperación ({recProforma.EtiquetaDuracion})",
                UnidadMedida = "HORA",
                Cantidad = recProforma.HorasCobrables,
                PrecioUnitario = recProforma.PrecioHora,
                FechaCargo = recProforma.FechaInicio,
                EstadoFacturacion = "PENDIENTE",
                Seleccionado = true
            });
        }

        orden.Items = agrupados;
        orden.ConsumoHospitalizacion = orden.TotalHospitalizacion;
        orden.ConsumoCirugia = orden.TotalQuirofano;
        return orden;

        async Task<((bool Aplica, decimal DiasProporcionales, decimal HorasTotales, decimal PrecioDia, DateTime FechaInicio, DateTime FechaFin, string EtiquetaDuracion) Estadia,
            (bool Aplica, decimal HorasCobrables, decimal PrecioHora, DateTime FechaInicio, DateTime FechaFin, string EtiquetaDuracion) Recuperacion)> CalcularEstadiasAsync()
        {
            var idEmpresa = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP (1) idEmpresa FROM dbo.vt_ordenAtencion WITH (NOLOCK) WHERE ordenAten_id = @IdOrden;",
                new { IdOrden = idOrden }) ?? 0;
            var estadia = CalcularEstadiaHospitalizacionAsync(_db, idOrden, idEmpresa);
            var recuperacion = CalcularRecuperacionAsync(_db, idOrden, idEmpresa);
            return (await estadia, await recuperacion);
        }
    }

    public static async Task<(bool Aplica, decimal DiasProporcionales, decimal HorasTotales, decimal PrecioDia, DateTime FechaInicio, DateTime FechaFin, string EtiquetaDuracion)> CalcularEstadiaHospitalizacionAsync(
        ISqlDataService db, int idOrden, int idEmpresaOrden)
    {
        // Abrir la ficha o el monitoreo crea filas vacías: solo cuentan como hospitalización si tienen datos.
        // Las fechas guardadas con GETDATE() se pasan a hora de Ecuador para restarlas con un mismo reloj.
        var hospEstadia = await db.QueryFirstOrDefaultAsync<(bool TieneHospitalizacion, DateTime? FechaInicio, DateTime? FechaFin, DateTime Ahora)>(
            $"""
            SELECT
                CAST(CASE WHEN COALESCE(ing.ReqHosp, CASE WHEN ing.FechaIngreso IS NOT NULL OR ficha.FechaIndicacion IS NOT NULL THEN 1 ELSE 0 END) = 1
                            OR datos.TieneDatos = 1
                     THEN 1 ELSE 0 END AS bit) AS TieneHospitalizacion,
                COALESCE(
                    DATEADD(minute, reloj.Ajuste, ing.FechaIngreso),
                    DATEADD(minute, reloj.Ajuste, ficha.FechaIndicacion),
                    (SELECT MAX(x.Fecha) FROM (VALUES
                        (COALESCE(
                            (SELECT MIN(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK)
                             WHERE v.vit_detalle IN (CONCAT('Guardó Ficha Hospitalización Orden=', o.ordenAten_id, ' Hoja=1'),
                                                     CONCAT('Guardó Monitoreo Hospitalario Orden=', o.ordenAten_id, ' Hoja=1'))),
                            (SELECT MIN(f.fecha) FROM (
                                SELECT b1.fecha FROM dbo.hvt_bloque1ficha b1 WITH (NOLOCK) WHERE b1.idorden = o.ordenAten_id
                                UNION ALL
                                SELECT bm.fecha FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id) f))),
                        (COALESCE(
                            TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                            o.ordenAten_fecha))) x(Fecha))
                ) AS FechaInicio,
                -- El formulario puede guardarse antes como plan de alta: solo termina la estadía con la orden cerrada.
                CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(o.cierrehospi, 'N')))) = 'S' THEN COALESCE(
                        (SELECT MAX(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK)
                         WHERE v.vit_detalle LIKE CONCAT('{AltaClinica.BitacoraAlta}', o.ordenAten_id, ' (%')
                            OR v.vit_detalle LIKE CONCAT('{AltaClinica.BitacoraDefuncion}', o.ordenAten_id, ' (%')),
                        (SELECT MIN(v.vit_idFechaMod) FROM dbo.vt_vitacora v WITH (NOLOCK) WHERE v.vit_detalle = CONCAT('{HospitalizacionService.BitacoraCierreFicha}', o.ordenAten_id)),
                        DATEADD(minute, reloj.Ajuste, (SELECT MAX(fa.fecha_ing) FROM dbo.qvt_formulario_alta fa WITH (NOLOCK) WHERE fa.idOrden = o.ordenAten_id)),
                        o.ordenAten_fechaProcesado) END AS FechaFin,
                DATEADD(hour, -5, SYSUTCDATETIME()) AS Ahora
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            CROSS JOIN (SELECT -300 - DATEPART(TZOFFSET, SYSDATETIMEOFFSET()) AS Ajuste) reloj
            OUTER APPLY (
                -- El alta deja el ingreso en estado 'I', pero la estadía igual se cobra.
                SELECT MIN(i.fechaIngreso) AS FechaIngreso, MAX(CAST(i.reqHospitalizacionOverride AS int)) AS ReqHosp
                FROM dbo.hvt_ingresoHospitalizacion i WITH (NOLOCK)
                WHERE i.idOrden = o.ordenAten_id
            ) ing
            OUTER APPLY (
                SELECT MIN(fm.med_fecha) AS FechaIndicacion
                FROM dbo.vt_fichamedica fm WITH (NOLOCK)
                WHERE fm.med_orden = o.ordenAten_id AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1
            ) ficha
            CROSS APPLY (
                SELECT CASE WHEN
                    EXISTS (SELECT 1 FROM dbo.hvt_ficha_hospitalizacion_detalle d WITH (NOLOCK) WHERE d.idorden = o.ordenAten_id)
                    OR EXISTS (SELECT 1 FROM dbo.hvt_bloque1ficha b1 WITH (NOLOCK) WHERE b1.idorden = o.ordenAten_id AND LTRIM(ISNULL(b1.medicacion, '')) <> '')
                    OR EXISTS (SELECT 1 FROM dbo.hvt_bloque2ficha b2 WITH (NOLOCK) WHERE b2.idorden = o.ordenAten_id AND LTRIM(ISNULL(b2.alimentacion, '')) <> '')
                    OR EXISTS (SELECT 1 FROM dbo.hvt_bloque3ficha b3 WITH (NOLOCK) WHERE b3.idorden = o.ordenAten_id AND LTRIM(ISNULL(b3.fluidoterapia, '')) <> '')
                    OR EXISTS (SELECT 1 FROM dbo.hvt_bloqueMonitoreo bm WITH (NOLOCK) WHERE bm.idorden = o.ordenAten_id AND LTRIM(CONCAT(
                        bm.txt1, bm.txt2, bm.txt3, bm.txt4, bm.txt5, bm.txt6, bm.txt7, bm.txt8, bm.txt9, bm.txt10, bm.txt11, bm.txt12,
                        bm.txt13, bm.txt14, bm.txt15, bm.txt16, bm.txt17, bm.txt18, bm.txt19, bm.txt20, bm.txt21, bm.txt22, bm.txt23, bm.txt24)) <> '')
                THEN 1 ELSE 0 END AS TieneDatos
            ) datos
            WHERE o.ordenAten_id = @IdOrden;
            """,
            new { IdOrden = idOrden });

        if (!hospEstadia.TieneHospitalizacion || !hospEstadia.FechaInicio.HasValue)
            return (false, 0m, 0m, 0m, default, default, string.Empty);

        var fechaIni = hospEstadia.FechaInicio.Value;
        var fechaFin = hospEstadia.FechaFin ?? hospEstadia.Ahora;
        if (fechaFin < fechaIni) fechaFin = fechaIni;

        var horasReales = (decimal)(fechaFin - fechaIni).TotalHours;
        var horasCobrables = Math.Max(1m, Math.Round(horasReales, 2, MidpointRounding.AwayFromZero));
        var diasProporcionales = Math.Round(horasCobrables / 24m, 4, MidpointRounding.AwayFromZero);

        int diasEnteros = (int)Math.Floor(horasCobrables / 24m);
        decimal horasRestantes = Math.Round(horasCobrables - (diasEnteros * 24m), 1);
        string etiqueta = diasEnteros > 0
            ? (horasRestantes > 0m ? $"{diasEnteros}d {horasRestantes:0.#}h" : $"{diasEnteros} {(diasEnteros == 1 ? "día" : "días")}")
            : $"{horasCobrables:0.#}h";

        var precioDia = await db.QueryFirstOrDefaultAsync<decimal?>(
            """
            SELECT TOP (1) cpe.Precio
            FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK)
            WHERE cpe.IdEmpresa = @IdEmpresaOrden
              AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = @NombreHosp;
            """,
            new { IdEmpresaOrden = idEmpresaOrden, NombreHosp = EFactCatalogService.NombreHospitalizacionDefault })
            ?? EFactCatalogService.PrecioHospitalizacionDefault;

        return (precioDia > 0m, diasProporcionales, horasCobrables, precioDia, fechaIni, fechaFin, etiqueta);
    }

    public static async Task<(bool Aplica, decimal HorasCobrables, decimal PrecioHora, DateTime FechaInicio, DateTime FechaFin, string EtiquetaDuracion)> CalcularRecuperacionAsync(
        ISqlDataService db, int idOrden, int idEmpresaOrden)
    {
        var rec = await db.QueryFirstOrDefaultAsync<(DateTime? Inicio, DateTime Fin)>(
            """
            SELECT TOP (1)
                o.ordenAten_fechaInicioRecuperacion AS Inicio,
                ISNULL(o.ordenAten_fechaFinRecuperacion, DATEADD(hour, -5, SYSUTCDATETIME())) AS Fin
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            WHERE o.ordenAten_id = @IdOrden;
            """,
            new { IdOrden = idOrden });

        if (!rec.Inicio.HasValue)
            return (false, 0m, 0m, default, default, string.Empty);

        var precioHora = await db.QueryFirstOrDefaultAsync<decimal?>(
            """
            SELECT TOP (1) cpe.Precio
            FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK)
            WHERE cpe.IdEmpresa = @IdEmpresaOrden
              AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = @NombreRec;
            """,
            new { IdEmpresaOrden = idEmpresaOrden, NombreRec = EFactCatalogService.NombreRecuperacionDefault })
            ?? EFactCatalogService.PrecioRecuperacionDefault;

        if (precioHora <= 0m)
            return (false, 0m, 0m, default, default, string.Empty);

        var fechaIni = rec.Inicio.Value;
        var fechaFin = rec.Fin;
        if (fechaFin < fechaIni) fechaFin = fechaIni;

        var horasReales = (decimal)(fechaFin - fechaIni).TotalHours;
        var horasCobrables = Math.Max(1m, Math.Round(horasReales, 2, MidpointRounding.AwayFromZero));

        int diasEnteros = (int)Math.Floor(horasCobrables / 24m);
        decimal horasRestantes = Math.Round(horasCobrables - (diasEnteros * 24m), 1);
        string etiqueta = diasEnteros > 0
            ? (horasRestantes > 0m ? $"{diasEnteros}d {horasRestantes:0.#}h" : $"{diasEnteros} {(diasEnteros == 1 ? "día" : "días")}")
            : $"{horasCobrables:0.#}h";

        return (true, horasCobrables, precioHora, fechaIni, fechaFin, etiqueta);
    }

    private async Task<List<ItemFacturableProformaDto>> ObtenerCargosHistoricosAsync(int idOrden, string modulo, string tabla)
    {
        var columnas = await ObtenerColumnasTablaAsync(tabla);
        if (!new[] { "fac_id", "fac_idorden", "fac_itemBC", "fac_descripcion", "fac_cantidad", "fac_precio", "fac_fecha" }.All(columnas.Contains))
            return [];

        return (await _db.QueryAsync<ItemFacturableProformaDto>($"""
            SELECT fac_id AS IdRegistro, fac_idorden AS IdOrden, @Modulo AS OrigenModulo,
                   ISNULL(fac_itemBC, '') AS CodigoItemBc, ISNULL(fac_descripcion, '') AS DescripcionItem,
                   ISNULL(fac_cantidad, 0) AS Cantidad, ISNULL(fac_precio, 0) AS PrecioUnitario,
                   ISNULL(fac_fecha, GETDATE()) AS FechaCargo
            FROM {tabla} WHERE fac_idorden = @IdOrden AND ISNULL(fac_cantidad, 0) > 0;
            """, new { IdOrden = idOrden, Modulo = modulo })).ToList();
    }

    public async Task<(ItemFacturableProformaDto? Cargo, string Mensaje)> AgregarCargoProformaManualAsync(ItemFacturableProformaDto cargo)
    {
        var descripcion = cargo.DescripcionItem.Trim();
        var codigo = cargo.CodigoItemBc.Trim();
        if (descripcion.Length is 0 or > 1000 || codigo.Length > 50)
            return (null, "Ingrese una descripción de hasta 1000 caracteres y un código de hasta 50.");

        if (cargo.Cantidad <= 0 || cargo.PrecioUnitario < 0 ||
            cargo.Cantidad >= 100_000_000_000_000m || cargo.PrecioUnitario >= 100_000_000_000_000m ||
            decimal.Round(cargo.Cantidad, 4) != cargo.Cantidad || decimal.Round(cargo.PrecioUnitario, 4) != cargo.PrecioUnitario)
            return (null, "Ingrese una cantidad mayor a cero y un precio no negativo, con hasta cuatro decimales.");

        if (cargo.OrigenModulo is not ("HOSPITALIZACION" or "QUIROFANO" or "LABORATORIO" or "IMAGEN"))
            return (null, "Seleccione un módulo válido para el cargo.");

        try
        {
            var orden = (await ConsultarOrdenesCerradasAsync("", soloProcesos: false, idOrden: cargo.IdOrden)).SingleOrDefault();
            if (orden is null)
                return (null, "La orden ya no está disponible para prefacturación.");

            var registrado = await _db.QueryFirstOrDefaultAsync<ItemFacturableProformaDto>($"""
                INSERT INTO dbo.vt_proformaCargosManuales
                    (IdOrden, OrigenModulo, CodigoItemBc, DescripcionItem, Cantidad, PrecioUnitario, IdUsuario)
                OUTPUT inserted.IdRegistro, inserted.IdOrden, inserted.OrigenModulo, inserted.CodigoItemBc,
                       inserted.DescripcionItem, inserted.Cantidad, inserted.PrecioUnitario, inserted.FechaCargo
                SELECT o.ordenAten_id, @OrigenModulo, @Codigo, @Descripcion, @Cantidad, @PrecioUnitario, @UsuarioSesion
                FROM vt_ordenAtencion o
                WHERE o.ordenAten_id = @IdOrden AND o.ordenAten_estado = 'T' AND {AlcanceOrden};
                """, new
            {
                cargo.IdOrden,
                cargo.OrigenModulo,
                Codigo = codigo,
                Descripcion = descripcion,
                cargo.Cantidad,
                cargo.PrecioUnitario,
                Rol = _session.TipoUser,
                LocalidadSesion = ResolverLocalidadActiva(),
                UsuarioSesion = _session.IdUser,
                VeTodasSucursales = EsRolSinRestriccionSucursal(_session.TipoUser)
            });

            return registrado is null
                ? (null, "La orden ya no está disponible para prefacturación.")
                : (registrado, "Cargo registrado correctamente.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo registrar el cargo manual de la orden {IdOrden}.", cargo.IdOrden);
            return (null, "No se pudo guardar el cargo en la base veterinaria. Actualice los consumos antes de reintentar.");
        }
    }

    public async Task<(bool Exito, string NumeroProforma, string Mensaje)> EmitirProformaAsync(
        int idOrden, List<ItemFacturableProformaDto> itemsSeleccionados, int idUsuario)
    {
        if ((await ConsultarOrdenesCerradasAsync("", soloProcesos: false, idOrden: idOrden)).Count == 0)
            return (false, string.Empty, "La orden seleccionada no está disponible para emitir proforma.");

        string numeroGenerado = $"PROF-{DateTime.Now:yyyyMMdd}-{idOrden}";

        try
        {
            int actualizados = await _db.ExecuteAsync("""
                UPDATE dbo.vt_ordenAtencion SET ordenAten_etapa = 'PROFORMA'
                WHERE ordenAten_id = @IdOrden
                  AND (ISNULL(ordenaten_factura, 'N') <> 'S' OR ordenaten_numfacBC LIKE 'PROF-%');
                """, new { IdOrden = idOrden });
            if (actualizados == 0)
                return (false, string.Empty, "La orden ya está facturada o ya no está disponible.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error actualizando la proforma de la orden {IdOrden}", idOrden);
            return (false, string.Empty, "No se pudo emitir la proforma en la base de datos.");
        }

        decimal total = itemsSeleccionados.Where(i => i.Seleccionado).Sum(i => i.Subtotal);
        return (true, numeroGenerado, $"Proforma consolidada {numeroGenerado} emitida por ${total:F2}.");
    }

    // =========================================================================
    // 5. USUARIOS Y BITÁCORA (vt_usuarios, vt_vitacora)
    // =========================================================================

    public async Task<List<UsuarioSistemaDto>> ObtenerUsuariosAsync(string filtro = "")
    {
        if (!_session.IsAuthenticated) return [];

        string sql = $@"
            SELECT
                u.user_numero AS UserNumero,
                ISNULL(u.user_nombre, '') AS UserNombre,
                ISNULL(u.user_login, '') AS UserLogin,
                ISNULL(u.user_estado, 'A') AS UserEstado,
                ISNULL(u.user_tipouser_numero, 2) AS UserTipoUserNumero,
                ISNULL(tu.tipuser_descripcion, 'Médico') AS TipoDescripcion,
                ISNULL(u.user_esp_numero, 1) AS UserEspNumero,
                ISNULL(e.es_descripcion, 'General') AS EspecialidadDescripcion,
                ISNULL(u.user_observaciones, '') AS UserObservaciones,
                ISNULL(u.user_tipomedico, 'P') AS UserTipoMedico,
                ISNULL(u.user_cedula, '') AS UserCedula,
                ISNULL(u.user_email, '') AS UserEmail,
                ISNULL(u.user_celular, '') AS UserCelular,
                ISNULL(u.user_iniciales, '') AS UserIniciales
            FROM vt_usuarios u
            LEFT JOIN vt_tipos_usuarios tu ON u.user_tipouser_numero = tu.tipuser_numero
            LEFT JOIN vt_especialidades e ON u.user_esp_numero = e.es_id
            WHERE u.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
              AND (@Filtro = '' OR u.user_nombre LIKE '%' + @Filtro + '%' OR u.user_login LIKE '%' + @Filtro + '%')
            ORDER BY u.user_nombre;";

        try
        {
            return (await _db.QueryAsync<UsuarioSistemaDto>(sql, new { Filtro = filtro?.Trim() ?? string.Empty, UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron consultar los usuarios del sistema.");
            throw;
        }
    }

    public async Task<bool> GuardarUsuarioAsync(UsuarioSistemaDto usuario)
    {
        if (!_session.IsAuthenticated) return false;
        int idEmpresa = await _db.ExecuteScalarAsync<int>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser });
        if (idEmpresa <= 0) return false;

        if (string.IsNullOrWhiteSpace(usuario.UserNombre) ||
            string.IsNullOrWhiteSpace(usuario.UserLogin) ||
            usuario.UserTipoUserNumero <= 0 ||
            usuario.UserEspNumero <= 0)
        {
            return false;
        }

        string login = usuario.UserLogin.Trim();
        int duplicados = await _db.ExecuteScalarAsync<int>(@"
            SELECT COUNT(1)
            FROM vt_usuarios
            WHERE user_login = @Login
              AND idEmpresa = @IdEmpresa
              AND user_numero <> @IdUsuario;", new { Login = login, IdEmpresa = idEmpresa, IdUsuario = usuario.UserNumero });
        if (duplicados > 0)
        {
            return false;
        }

        bool esNuevo = usuario.UserNumero <= 0;
        if (esNuevo && string.IsNullOrWhiteSpace(usuario.UserClave))
        {
            return false;
        }

        var parametros = new
        {
            IdUsuario = usuario.UserNumero,
            IdEmpresa = idEmpresa,
            Nombre = usuario.UserNombre.Trim(),
            Login = login,
            Iniciales = usuario.UserIniciales.Trim(),
            Email = usuario.UserEmail.Trim(),
            Celular = usuario.UserCelular.Trim(),
            Convencional = usuario.UserConvencional.Trim(),
            Cedula = usuario.UserCedula.Trim(),
            TipoUsuario = usuario.UserTipoUserNumero,
            Especialidad = usuario.UserEspNumero,
            TipoMedico = usuario.UserTipoMedico.Trim(),
            Observaciones = usuario.UserObservaciones.Trim(),
            Estado = usuario.UserEstado == "I" ? "I" : "A",
            Clave = _db.HashPasswordSha1(usuario.UserClave),
            ClaveSegura = string.IsNullOrWhiteSpace(usuario.UserClave) ? null : SuperadministracionService.CrearHashClave(usuario.UserClave)
        };

        int filas;
        if (esNuevo)
        {
            filas = await _db.ExecuteAsync(@"
                INSERT INTO vt_usuarios
                    (user_nombre, user_login, user_clave, user_iniciales, user_email,
                     user_celular, user_convensional, user_cedula, user_tipouser_numero,
                     user_esp_numero, user_tipomedico, user_observaciones, user_estado,
                     user_fechacambio, idEmpresa)
                VALUES
                    (@Nombre, @Login, @Clave, @Iniciales, @Email,
                     @Celular, @Convencional, @Cedula, @TipoUsuario,
                     @Especialidad, @TipoMedico, @Observaciones, @Estado,
                     GETDATE(), @IdEmpresa);", parametros);

            if (filas <= 0) return false;
            usuario.UserNumero = await _db.ExecuteScalarAsync<int>(
                "SELECT user_numero FROM vt_usuarios WHERE user_login = @Login AND idEmpresa = @IdEmpresa;", new { Login = login, IdEmpresa = idEmpresa });
        }
        else
        {
            string sql = string.IsNullOrWhiteSpace(usuario.UserClave)
                ? @"
                    UPDATE vt_usuarios
                    SET user_nombre = @Nombre, user_login = @Login, user_iniciales = @Iniciales,
                        user_email = @Email, user_celular = @Celular, user_convensional = @Convencional,
                        user_cedula = @Cedula, user_tipouser_numero = @TipoUsuario,
                        user_esp_numero = @Especialidad, user_tipomedico = @TipoMedico,
                        user_observaciones = @Observaciones, user_estado = @Estado,
                        user_fechacambio = GETDATE()
                    WHERE user_numero = @IdUsuario AND idEmpresa = @IdEmpresa;"
                : @"
                    UPDATE vt_usuarios
                    SET user_nombre = @Nombre, user_login = @Login,
                        user_clave = CASE WHEN NULLIF(RTRIM(user_clave_segura),'') IS NULL THEN @Clave ELSE '' END,
                        user_clave_segura = CASE WHEN NULLIF(RTRIM(user_clave_segura),'') IS NULL THEN user_clave_segura ELSE @ClaveSegura END,
                        user_iniciales = @Iniciales, user_email = @Email, user_celular = @Celular,
                        user_convensional = @Convencional, user_cedula = @Cedula,
                        user_tipouser_numero = @TipoUsuario, user_esp_numero = @Especialidad,
                        user_tipomedico = @TipoMedico, user_observaciones = @Observaciones,
                        user_estado = @Estado, user_fechacambio = GETDATE()
                    WHERE user_numero = @IdUsuario AND idEmpresa = @IdEmpresa;";
            filas = await _db.ExecuteAsync(sql, parametros);
            if (filas <= 0) return false;
        }

        await _db.RegistrarBitacoraAsync(
            $"{(esNuevo ? "Crea" : "Actualiza")} usuario: {login}",
            usuario.UserNumero);
        return true;
    }

    public async Task<List<BitacoraAuditoriaDto>> ObtenerBitacoraAsync(DateTime desde, DateTime hasta, string filtro = "")
    {
        if (!_session.IsAuthenticated)
            return [];

        const string sql = """
            SELECT TOP 200
                v.vit_id AS VitId,
                ISNULL(v.vit_detalle, '') AS VitDetalle,
                ISNULL(u.user_login, 'sistema') AS UserLogin,
                ISNULL(v.vit_idFechaMod, GETDATE()) AS VitFechaMod,
                ISNULL(v.ip, '127.0.0.1') AS Ip,
                ISNULL(v.hostname, 'HDEV-SRV') AS Hostname
            FROM dbo.vt_vitacora v
            LEFT JOIN dbo.vt_usuarios u ON v.vit_idUser = u.user_numero
            WHERE v.vit_idFechaMod BETWEEN @Desde AND @Hasta
              AND
            """ + " " + AlcanceEmpresaClinica.EmpresaBitacora + """

            ORDER BY v.vit_idFechaMod DESC;
            """;

        try
        {
            return (await _db.QueryAsync<BitacoraAuditoriaDto>(sql, new
            {
                Desde = desde.Date, Hasta = hasta.Date.AddDays(1).AddSeconds(-1), UsuarioEmpresa = _session.IdUser
            })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo consultar la bitácora de auditoría.");
            throw;
        }
    }

    public Task<List<ItemOrdenParaFacturaDto>> ObtenerItemsParaFacturaOrdenAsync(int idOrden, int idLocalidad) =>
        ObtenerItemsParaFacturaOrdenInternoAsync(idOrden, idLocalidad, idEmpresaForzada: null);

    private async Task<List<ItemOrdenParaFacturaDto>> ObtenerItemsParaFacturaOrdenInternoAsync(int idOrden, int idLocalidad, int? idEmpresaForzada, bool incluirEstadias = true)
    {
        if (idOrden <= 0 || (!idEmpresaForzada.HasValue && !_session.IsAuthenticated))
            return [];

        int idEmpresaOrden = idEmpresaForzada is > 0
            ? idEmpresaForzada.Value
            : await _db.ExecuteScalarAsync<int>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser });
        if (idEmpresaOrden <= 0)
            return [];

        var header = await _db.QueryFirstOrDefaultAsync<OrdenFacturaHeaderRow>($"""
            SELECT TOP (1)
                o.ordenAten_id AS IdOrden,
                o.ordenAten_nhcl AS Nhcl,
                ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), 1) AS IdLocalidad,
                CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS bit) AS EsProcedimiento,
                ISNULL(o.ordenAten_tipoConsulta, 0) AS TipoConsulta,
                ISNULL(o.ordenAten_esp_numero, 0) AS IdEspecialidad,
                RTRIM(ISNULL(e.es_codigo, '')) AS CodigoEspecialidad,
                RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad,
                ISNULL((
                    SELECT TOP (1) LTRIM(RTRIM(ISNULL(f.med_tipoconsulta, '')))
                    FROM dbo.vt_fichamedica f
                    WHERE f.med_orden = o.ordenAten_id
                    ORDER BY f.sec DESC
                ), '') AS TipoConsultaSoap
            FROM vt_ordenAtencion o
            LEFT JOIN vt_especialidades e ON e.es_id = o.ordenAten_esp_numero
            WHERE o.ordenAten_id = @IdOrden
              AND (o.idEmpresa = @IdEmpresaOrden
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = @IdEmpresaOrden))
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        if (header is null)
            return [];

        var resultado = new List<ItemOrdenParaFacturaDto>();
        int idUsuarioCatalogo = 1_000_000 + (idLocalidad > 0 ? idLocalidad : header.IdLocalidad);
        // La base es remota: lo que no depende entre sí se consulta a la vez.
        var cargosTask = ObtenerCargosClinicosOrdenAsync(idOrden, idEmpresaOrden, idUsuarioCatalogo);
        var estadiaTask = incluirEstadias
            ? CalcularEstadiaHospitalizacionAsync(_db, idOrden, idEmpresaOrden)
            : Task.FromResult((Aplica: false, DiasProporcionales: 0m, HorasTotales: 0m, PrecioDia: 0m, FechaInicio: default(DateTime), FechaFin: default(DateTime), EtiquetaDuracion: string.Empty));
        var recuperacionTask = incluirEstadias
            ? CalcularRecuperacionAsync(_db, idOrden, idEmpresaOrden)
            : Task.FromResult((Aplica: false, HorasCobrables: 0m, PrecioHora: 0m, FechaInicio: default(DateTime), FechaFin: default(DateTime), EtiquetaDuracion: string.Empty));
        var folioTask = idEmpresaForzada.HasValue
            ? Task.FromResult(idOrden.ToString())
            : _folios.MostrarAsync("ORDEN", idOrden);
        var modalidadTask = _db.ExecuteScalarAsync<string?>(
            "SELECT TOP (1) NULLIF(LTRIM(RTRIM(ordenAten_modalidad)), '') FROM dbo.vt_ordenAtencion WITH (NOLOCK) WHERE ordenAten_id = @IdOrden;",
            new { IdOrden = idOrden });
        var colsCirFact = await ObtenerColumnasTablaAsync("qvt_calendario_cirugias");
        bool esCitaCirugiaSinSoap = await _db.ExecuteScalarAsync<bool>($"""
            SELECT CAST(CASE WHEN NOT EXISTS (SELECT 1 FROM dbo.vt_fichamedica WHERE med_orden = @IdOrden)
                              AND EXISTS (
                                  SELECT 1 FROM dbo.vt_ordenAtencion o
                                  WHERE o.ordenAten_id = @IdOrden
                                    AND (ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                                         OR ISNULL(o.ordenAten_Despacho, 0) = 4
                                         OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                                         {(colsCirFact.Contains("id_orden") ? "OR EXISTS (SELECT 1 FROM dbo.qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')" : string.Empty)})
                              )
                        THEN 1 ELSE 0 END AS bit)
            """, new { IdOrden = idOrden });

        if (!esCitaCirugiaSinSoap && header.TipoConsulta == 4)
        {
            var precioControl = await _db.QueryFirstOrDefaultAsync<decimal?>(
                """
                SELECT TOP (1) cpe.Precio
                FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK)
                WHERE cpe.IdEmpresa = @IdEmpresaOrden
                  AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = @NombreControl;
                """,
                new { IdEmpresaOrden = idEmpresaOrden, NombreControl = EFactCatalogService.NombreControlRevisionDefault })
                ?? EFactCatalogService.PrecioControlRevisionDefault;

            if (precioControl > 0m)
            {
                var folioOrdenCtrl = await folioTask;
                resultado.Add(new ItemOrdenParaFacturaDto
                {
                    Origen = "CONSULTA",
                    SecOrigen = idOrden,
                    CodProducto = 0,
                    CodPrincipal = "CTRL",
                    CodAuxiliar = string.Empty,
                    Descripcion = EFactCatalogService.NombreControlRevisionDefault,
                    Detalle = $"Orden #{folioOrdenCtrl} · Control / Revisión",
                    Cantidad = 1m,
                    PrecioUnitario = precioControl,
                    TarifaIva = 0m,
                    CodigoImpuestoSri = "2"
                });
            }
        }
        else if (!esCitaCirugiaSinSoap)
        {
            string tipoConsultaObjetivo;
            decimal precioFallback;
            if (header.EsProcedimiento)
            {
                tipoConsultaObjetivo = "PROCEDIMIENTO";
                precioFallback = 5.00m;
            }
            else if (!string.IsNullOrWhiteSpace(header.TipoConsultaSoap)
                     && !string.Equals(header.TipoConsultaSoap, "Consulta Externa", StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(header.TipoConsultaSoap, "PROCEDIMIENTO", StringComparison.OrdinalIgnoreCase))
            {
                tipoConsultaObjetivo = header.TipoConsultaSoap.Trim();
                precioFallback = tipoConsultaObjetivo.Contains("ESPECIALISTA", StringComparison.OrdinalIgnoreCase) ? 50.00m : 30.00m;
            }
            else
            {
                bool esMedGeneral = header.IdEspecialidad <= 0
                    || string.Equals(header.CodigoEspecialidad, "MG", StringComparison.OrdinalIgnoreCase)
                    || header.Especialidad.Contains("MEDICINA GENERAL", StringComparison.OrdinalIgnoreCase);
                tipoConsultaObjetivo = esMedGeneral ? "CONSULTA DE PLANTA" : "CONSULTA ESPECIALISTA DE LLAMADA";
                precioFallback = esMedGeneral ? 30.00m : 50.00m;
            }

            var precioEmpresaTask = _db.QueryFirstOrDefaultAsync<decimal?>(
                """
                SELECT TOP (1) cpe.Precio
                FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK)
                WHERE cpe.IdEmpresa = @IdEmpresaOrden
                  AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = UPPER(LTRIM(RTRIM(@NombreConsulta)));
                """,
                new { IdEmpresaOrden = idEmpresaOrden, NombreConsulta = tipoConsultaObjetivo });
            var prodConsulta = await _db.QueryFirstOrDefaultAsync<OrdenProductoQueryRow>("""
                SELECT TOP (1)
                    p.CODIGO AS CodProducto,
                    ISNULL(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), 'CONS') AS CodPrincipal,
                    ISNULL(RTRIM(p.COD_AUXILIAR), '') AS CodAuxiliar,
                    RTRIM(ISNULL(p.NOMBRE, '')) AS Descripcion,
                    CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                    ISNULL(RTRIM(p.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                    ISNULL(RTRIM(p.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                    p.TIPO_PRODUCTO AS TipoProducto,
                    p.IDSUBTIPO AS SubtipoProducto
                FROM VeterinariaFacturacion.dbo.PRODUCTO p
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
                WHERE ISNULL(p.ESTADO, 1) = 1
                  AND p.IDEMPRESA = @IdEmpresaOrden
                  AND UPPER(LTRIM(RTRIM(ISNULL(p.NOMBRE, '')))) = UPPER(@TipoConsulta)
                ORDER BY
                    CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) LIKE 'CONSULTA%' THEN 0 ELSE 1 END,
                    CASE WHEN p.IDUSUARIO = @IdUsuario THEN 0 ELSE 1 END,
                    p.CODIGO;
                """, new { IdUsuario = idUsuarioCatalogo, TipoConsulta = tipoConsultaObjetivo, IdEmpresaOrden = idEmpresaOrden });

            if (prodConsulta is null && !header.EsProcedimiento)
            {
                prodConsulta = await _db.QueryFirstOrDefaultAsync<OrdenProductoQueryRow>("""
                    SELECT TOP (1)
                        p.CODIGO AS CodProducto,
                        ISNULL(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), 'CONS') AS CodPrincipal,
                        ISNULL(RTRIM(p.COD_AUXILIAR), '') AS CodAuxiliar,
                        RTRIM(ISNULL(p.NOMBRE, '')) AS Descripcion,
                        CAST(ISNULL(p.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                        ISNULL(RTRIM(p.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                        ISNULL(RTRIM(p.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                        p.TIPO_PRODUCTO AS TipoProducto,
                        p.IDSUBTIPO AS SubtipoProducto
                    FROM VeterinariaFacturacion.dbo.PRODUCTO p
                    LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
                    LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
                    WHERE ISNULL(p.ESTADO, 1) = 1
                      AND p.IDEMPRESA = @IdEmpresaOrden
                      AND (UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) IN ('CONSULTA', 'CONSULTAS')
                           OR UPPER(LTRIM(RTRIM(ISNULL(p.NOMBRE, '')))) LIKE 'CONSULTA%')
                    ORDER BY CASE WHEN p.IDUSUARIO = @IdUsuario THEN 0 ELSE 1 END, p.CODIGO;
                    """, new { IdUsuario = idUsuarioCatalogo, IdEmpresaOrden = idEmpresaOrden });
            }

            var precioEmpresa = await precioEmpresaTask;
            if (precioEmpresa.HasValue)
            {
                if (prodConsulta is not null)
                    prodConsulta.PrecioUnitario = precioEmpresa.Value;
                precioFallback = precioEmpresa.Value;
            }

            var descConsulta = !string.IsNullOrWhiteSpace(prodConsulta?.Descripcion)
                ? prodConsulta.Descripcion
                : tipoConsultaObjetivo;
            var folioOrden = await folioTask;
            var detalleConsulta = !header.EsProcedimiento && !string.IsNullOrWhiteSpace(header.Especialidad)
                ? $"Orden #{folioOrden} · {header.Especialidad}"
                : $"Orden #{folioOrden}";
            var precioConsulta = prodConsulta is not null && prodConsulta.PrecioUnitario >= 0m
                ? prodConsulta.PrecioUnitario
                : precioFallback;

            if (precioConsulta > 0m)
            {
                resultado.Add(new ItemOrdenParaFacturaDto
                {
                    Origen = "CONSULTA",
                    SecOrigen = idOrden,
                    CodProducto = prodConsulta?.CodProducto ?? 0,
                    CodPrincipal = !string.IsNullOrWhiteSpace(prodConsulta?.CodPrincipal) ? prodConsulta.CodPrincipal : "CONS",
                    CodAuxiliar = prodConsulta?.CodAuxiliar ?? string.Empty,
                    Descripcion = descConsulta,
                    Detalle = detalleConsulta,
                    Cantidad = 1m,
                    PrecioUnitario = precioConsulta,
                    TarifaIva = NormalizarTarifaIvaProducto(prodConsulta?.PorcentajeImpuestoRaw),
                    CodigoImpuestoSri = !string.IsNullOrWhiteSpace(prodConsulta?.CodigoImpuestoSri) ? prodConsulta.CodigoImpuestoSri : "2",
                    TipoProducto = prodConsulta?.TipoProducto,
                    SubtipoProducto = prodConsulta?.SubtipoProducto
                });
            }

            var modalidadOrden = (await modalidadTask)?.Trim().ToUpperInvariant();

            if (modalidadOrden is "ONLINE" or "DOMICILIO")
            {
                var nombreExtra = modalidadOrden == "ONLINE" ? "CONSULTA EN LINEA" : "CONSULTA A DOMICILIO";
                var defaultExtra = modalidadOrden == "ONLINE" ? 5.00m : 10.00m;
                var precioExtra = await _db.QueryFirstOrDefaultAsync<decimal?>(
                    """
                    SELECT TOP (1) cpe.Precio
                    FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK)
                    WHERE cpe.IdEmpresa = @IdEmpresaOrden
                      AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = @NombreExtra;
                    """,
                    new { IdEmpresaOrden = idEmpresaOrden, NombreExtra = nombreExtra }) ?? defaultExtra;

                if (precioExtra > 0m)
                {
                    resultado.Add(new ItemOrdenParaFacturaDto
                    {
                        Origen = "CONSULTA_MODALIDAD",
                        SecOrigen = idOrden,
                        CodProducto = 0,
                        CodPrincipal = modalidadOrden == "ONLINE" ? "CONS-ONL" : "CONS-DOM",
                        CodAuxiliar = string.Empty,
                        Descripcion = modalidadOrden == "ONLINE" ? "Recargo Consulta en Línea" : "Recargo Consulta a Domicilio",
                        Detalle = $"Orden #{folioOrden} · {(modalidadOrden == "ONLINE" ? "Modalidad Online" : "Modalidad Domicilio")}",
                        Cantidad = 1m,
                        PrecioUnitario = precioExtra,
                        TarifaIva = NormalizarTarifaIvaProducto(prodConsulta?.PorcentajeImpuestoRaw),
                        CodigoImpuestoSri = !string.IsNullOrWhiteSpace(prodConsulta?.CodigoImpuestoSri) ? prodConsulta.CodigoImpuestoSri : "2",
                        TipoProducto = prodConsulta?.TipoProducto,
                        SubtipoProducto = prodConsulta?.SubtipoProducto
                    });
                }
            }
        }

        // Cobro automático proporcional por horas de hospitalización (hospitalización sola o cirugía con hospitalización)
        var estadiaHosp = await estadiaTask;
        if (estadiaHosp.Aplica)
        {
            var folioOrdenHosp = await folioTask;
            resultado.Add(new ItemOrdenParaFacturaDto
            {
                Origen = "HOSPITALIZACION_DIAS",
                SecOrigen = idOrden,
                CodProducto = 0,
                CodPrincipal = "HOSP-DIA",
                CodAuxiliar = string.Empty,
                Descripcion = $"Hospitalización ({estadiaHosp.EtiquetaDuracion})",
                Detalle = $"Del {estadiaHosp.FechaInicio:dd/MM/yyyy HH:mm} al {estadiaHosp.FechaFin:dd/MM/yyyy HH:mm} · Orden #{folioOrdenHosp}",
                Cantidad = estadiaHosp.DiasProporcionales,
                PrecioUnitario = estadiaHosp.PrecioDia,
                TarifaIva = 0m,
                CodigoImpuestoSri = "2"
            });
        }

        // Cobro automático de recuperación (solo si la clínica configuró un precio > $0.00)
        var recFactura = await recuperacionTask;
        if (recFactura.Aplica)
        {
            var folioOrdenRec = await folioTask;
            resultado.Add(new ItemOrdenParaFacturaDto
            {
                Origen = "RECUPERACION_HORAS",
                SecOrigen = idOrden,
                CodProducto = 0,
                CodPrincipal = "RECUP-HR",
                CodAuxiliar = string.Empty,
                Descripcion = $"Recuperación ({recFactura.EtiquetaDuracion})",
                Detalle = $"Del {recFactura.FechaInicio:dd/MM/yyyy HH:mm} al {recFactura.FechaFin:dd/MM/yyyy HH:mm} · Orden #{folioOrdenRec}",
                Cantidad = recFactura.HorasCobrables,
                PrecioUnitario = recFactura.PrecioHora,
                TarifaIva = 0m,
                CodigoImpuestoSri = "2"
            });
        }

        foreach (var row in await cargosTask)
        {
            resultado.Add(new ItemOrdenParaFacturaDto
            {
                Origen = row.Origen,
                SecOrigen = row.SecOrigen,
                CodProducto = row.CodProducto,
                CodPrincipal = row.CodPrincipal,
                CodAuxiliar = row.CodAuxiliar,
                Descripcion = row.Descripcion,
                Detalle = row.Detalle,
                Cantidad = row.Cantidad > 0 ? row.Cantidad : 1m,
                PrecioUnitario = row.PrecioUnitario,
                TarifaIva = NormalizarTarifaIvaProducto(row.PorcentajeImpuestoRaw),
                CodigoImpuestoSri = !string.IsNullOrWhiteSpace(row.CodigoImpuestoSri) ? row.CodigoImpuestoSri : "2",
                TipoProducto = row.TipoProducto,
                SubtipoProducto = row.SubtipoProducto,
                EsBien = row.EsBien,
                UnidadMedida = string.IsNullOrWhiteSpace(row.UnidadMedida) ? "UNIDAD" : row.UnidadMedida.Trim().ToUpperInvariant(),
                FactorConversion = row.FactorConversion > 0m ? row.FactorConversion : 1m
            });
        }

        resultado.RemoveAll(i => i.PrecioUnitario <= 0m);
        return resultado;
    }

    /// <summary>Procedimientos, vacunas, insumos, exámenes, recetas y consumos clínicos de la orden, en el orden en que se facturan.</summary>
    private async Task<List<OrdenProductoQueryRow>> ObtenerCargosClinicosOrdenAsync(int idOrden, int idEmpresaOrden, int idUsuarioCatalogo)
    {
        var colsProc = await ObtenerColumnasTablaAsync("vt_procedimientos");
        string secProcCol = colsProc.Contains("sec") ? "p.sec" : "0";
        string cantProcCol = colsProc.Contains("proc_cantidad") ? "CAST(ISNULL(NULLIF(p.proc_cantidad, 0), 1) AS decimal(18,4))" : "CAST(1 AS decimal(18,4))";
        string precioProcCol = colsProc.Contains("proc_precio") ? "CAST(COALESCE(NULLIF(p.proc_precio, 0), pr.VALOR_UNITARIO, 0) AS decimal(18,4))" : "CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4))";
        string obsProcCol = colsProc.Contains("proc_observaciones") ? "ISNULL(CONVERT(nvarchar(250), p.proc_observaciones), '')" : "''";
        string descProcExpr = colsProc.Contains("proc_descripcion")
            ? "COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(250), p.proc_descripcion))), ''), CONCAT('Procedimiento #', p.proc_idProdu))"
            : "COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), CONCAT('Procedimiento #', p.proc_idProdu))";
        string estadoProcFilter = colsProc.Contains("proc_estado")
            ? "AND UPPER(LTRIM(RTRIM(ISNULL(p.proc_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')"
            : string.Empty;

        var procedimientosTask = _db.QueryAsync<OrdenProductoQueryRow>($"""
            SELECT
                'PROCEDIMIENTO' AS Origen,
                {secProcCol} AS SecOrigen,
                ISNULL(pr.CODIGO, ISNULL(p.proc_idProdu, 0)) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                {descProcExpr} AS Descripcion,
                {obsProcCol} AS Detalle,
                {cantProcCol} AS Cantidad,
                {precioProcCol} AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto
            FROM vt_procedimientos p
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = p.proc_idProdu AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE p.proc_idOrden = @IdOrden
              {estadoProcFilter}
            ORDER BY p.proc_fecha, p.proc_idProdu;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var vacunasTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'VACUNACION' AS Origen,
                v.vacuna_id AS SecOrigen,
                ISNULL(pr.CODIGO, ISNULL(v.vacuna_idprod, 0)) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(RTRIM(v.vacuna_tipo), ''), 'Vacunación / Desparasitación') AS Descripcion,
                COALESCE(NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(250), v.vacuna_observacion))), ''), RTRIM(ISNULL(v.vacuna_tipo, 'Aplicación clínica'))) AS Detalle,
                CAST(1 AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto
            FROM dbo.vt_vacunas v WITH (NOLOCK)
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr WITH (NOLOCK) ON pr.CODIGO = v.vacuna_idprod AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE v.vacuna_orden = @IdOrden
              AND ISNULL(v.vacuna_estado, 'A') = 'A'
              AND ISNULL(v.vacuna_idprod, 0) > 0
            ORDER BY v.vacuna_id;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var colsCirProf = await ObtenerColumnasTablaAsync("qvt_calendario_cirugias");
        Task<IEnumerable<OrdenProductoQueryRow>>? cirugiasTask = null;
        if (colsCirProf.Contains("id_orden"))
        {
            cirugiasTask = _db.QueryAsync<OrdenProductoQueryRow>("""
                SELECT
                    'CIRUGIA_PROGRAMADA' AS Origen,
                    q.sec AS SecOrigen,
                    ISNULL(pr.CODIGO, ISNULL(q.codprocedimiento, 0)) AS CodProducto,
                    ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                    ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                    COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(RTRIM(q.nomprocedimiento), ''), 'Procedimiento quirúrgico') AS Descripcion,
                    CONCAT('Cirugía programada ', CONVERT(varchar(10), q.fechacirugia, 103), ' ', RTRIM(ISNULL(q.horainicio, ''))) AS Detalle,
                    CAST(1 AS decimal(18,4)) AS Cantidad,
                    CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                    ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                    ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                    pr.TIPO_PRODUCTO AS TipoProducto,
                    pr.IDSUBTIPO AS SubtipoProducto
                FROM dbo.qvt_calendario_cirugias q
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = q.codprocedimiento AND pr.IDEMPRESA = @IdEmpresaOrden
                WHERE q.id_orden = @IdOrden AND q.estado = 'A'
                ORDER BY q.sec;
                """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });
        }

        var laboratoriosTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'LABORATORIO' AS Origen,
                l.sec AS SecOrigen,
                ISNULL(pr.CODIGO, ISNULL(l.labO_idProdu, 0)) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), CONCAT('Examen Laboratorio #', l.labO_idProdu)) AS Descripcion,
                ISNULL(CONVERT(nvarchar(250), l.labO_observaciones), '') AS Detalle,
                CAST(ISNULL(NULLIF(l.labO_cantidad, 0), 1) AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto
            FROM vt_labOrdenes l
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = l.labO_idProdu AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE l.labO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(l.labO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            ORDER BY l.sec;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var imagenesTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'IMAGEN' AS Origen,
                r.sec AS SecOrigen,
                ISNULL(pr.CODIGO, ISNULL(r.rxO_idProdu, 0)) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), CONCAT('Estudio Imagen #', r.rxO_idProdu)) AS Descripcion,
                ISNULL(CONVERT(nvarchar(250), r.rxO_observaciones), '') AS Detalle,
                CAST(ISNULL(NULLIF(r.rxO_cantidad, 0), 1) AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto
            FROM vt_rxOrdenes r
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = r.rxO_idProdu AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE r.rxO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(r.rxO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            ORDER BY r.sec;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var fisioterapiasTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'FISIOTERAPIA' AS Origen,
                f.sec AS SecOrigen,
                ISNULL(pr.CODIGO, ISNULL(f.fisioO_idProdu, 0)) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), CONCAT('Fisioterapia #', f.fisioO_idProdu)) AS Descripcion,
                ISNULL(CONVERT(nvarchar(250), f.fisoO_observaciones), '') AS Detalle,
                CAST(ISNULL(NULLIF(f.fisioO_cantidad, 0), 1) AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto
            FROM vt_fisioterapia_ordenes f
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = f.fisioO_idProdu AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE f.fisioO_id_orden = @IdOrden
              AND ISNULL(f.fisioO_estado, 'A') = 'A'
            ORDER BY f.sec;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var medicinasTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'FARMACIA' AS Origen,
                m.sec AS SecOrigen,
                ISNULL(pr.CODIGO, 0) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(LTRIM(RTRIM(m.med_otroMedicamento)), ''), 'Medicamento Receta') AS Descripcion,
                ISNULL(CONVERT(nvarchar(250), m.med_indicaciones), '') AS Detalle,
                CAST(CASE WHEN ISNULL(pr.INVENTARIO, 1) = 0 AND ISNULL(m.med_cantidad1, 0) <= 0 THEN ISNULL(m.med_cantidad, 0) ELSE ISNULL(m.med_cantidad1, 0) END AS decimal(18,4)) AS Cantidad,
                CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4)) AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(pr.TIPOCOMPRAVENA, 'PRODUCTO')))) LIKE '%SERV%' THEN 0 ELSE 1 END AS bit) AS EsBien,
                ISNULL(NULLIF(LTRIM(RTRIM(pr.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) > 0 THEN ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END AS decimal(18,4)) AS FactorConversion
            FROM dbo.vt_medicinas m
            OUTER APPLY (
                SELECT TOP 1 pm.CODIGO
                FROM VeterinariaFacturacion.dbo.PRODUCTO pm
                WHERE ISNULL(m.med_idProdu, 0) <= 0
                  AND pm.IDEMPRESA = @IdEmpresaOrden
                  AND LTRIM(RTRIM(ISNULL(m.med_otroMedicamento, ''))) <> ''
                  AND (pm.NOMBRE = LTRIM(RTRIM(m.med_otroMedicamento))
                       OR pm.CODIGO_PRINCIPAL = LTRIM(RTRIM(m.med_otroMedicamento)))
            ) pMatch
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr
                ON pr.CODIGO = COALESCE(NULLIF(m.med_idProdu, 0), pMatch.CODIGO)
               AND pr.IDEMPRESA = @IdEmpresaOrden
            WHERE m.med_id_orden = @IdOrden
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_tipo)), ''), 'M') <> 'C'
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.vt_fichamedica fm
                  WHERE fm.med_orden = @IdOrden
                    AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1
              )
              AND (CAST(ISNULL(m.med_cantidad1, 0) AS decimal(18,4)) > 0
                   OR (ISNULL(pr.INVENTARIO, 1) = 0 AND CAST(ISNULL(m.med_cantidad, 0) AS decimal(18,4)) > 0))
              AND ISNULL(pr.CODIGO, 0) > 0
            ORDER BY m.sec;
            """, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden });

        var aplicadosConsultaTask = _db.QueryAsync<OrdenProductoQueryRow>("""
            SELECT
                'CONSULTA_INSUMO' AS Origen,
                m.sec AS SecOrigen,
                ISNULL(pr.CODIGO, 0) AS CodProducto,
                ISNULL(RTRIM(pr.CODIGO_PRINCIPAL), '') AS CodPrincipal,
                ISNULL(RTRIM(pr.COD_AUXILIAR), '') AS CodAuxiliar,
                COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(LTRIM(RTRIM(m.med_otroMedicamento)), ''), 'Medicamento aplicado en consulta') AS Descripcion,
                COALESCE(NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(250), m.med_indicaciones))), ''), 'Administrado en consulta') AS Detalle,
                CAST(ISNULL(m.med_cantidad, 0) AS decimal(18,4)) AS Cantidad,
                CASE WHEN ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) > 1
                     THEN CAST(ROUND(ISNULL(pr.VALOR_UNITARIO, 0) / pr.FACTOR_CONVERSION_INVENTARIO, 2) AS decimal(18,4))
                     ELSE CAST(ISNULL(pr.VALOR_UNITARIO, 0) AS decimal(18,4))
                END AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw,
                pr.TIPO_PRODUCTO AS TipoProducto,
                pr.IDSUBTIPO AS SubtipoProducto,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(pr.TIPOCOMPRAVENA, 'PRODUCTO')))) LIKE '%SERV%' THEN 0 ELSE 1 END AS bit) AS EsBien,
                ISNULL(NULLIF(LTRIM(RTRIM(pr.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) > 0 THEN ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END AS decimal(18,4)) AS FactorConversion
            FROM dbo.vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = m.med_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE m.med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(m.med_tipo, ''))) = 'C'
              AND CAST(ISNULL(m.med_cantidad, 0) AS decimal(18,4)) > 0
              AND ISNULL(pr.CODIGO, 0) > 0
            ORDER BY m.sec;
            """, new { IdOrden = idOrden, IdEmpresa = idEmpresaOrden });

        var clinicosTask = ObtenerClinicosAsync();

        var procedimientos = (await procedimientosTask).ToList();
        foreach (var cir in cirugiasTask is null ? [] : await cirugiasTask)
        {
            if (!procedimientos.Any(p => p.CodProducto > 0 && p.CodProducto == cir.CodProducto))
                procedimientos.Add(cir);
        }

        return [.. procedimientos, .. await vacunasTask, .. await aplicadosConsultaTask, .. await laboratoriosTask,
            .. await imagenesTask, .. await fisioterapiasTask, .. await medicinasTask, .. await clinicosTask];

        async Task<IEnumerable<OrdenProductoQueryRow>> ObtenerClinicosAsync()
        {
            var proceso = (await ConsultarOrdenesCerradasAsync("", soloProcesos: true, idOrden: idOrden)).SingleOrDefault();
            return proceso is null ? [] : await _db.QueryAsync<OrdenProductoQueryRow>(ConsumosClinicosSql + """

            SELECT CASE WHEN c.OrigenModulo = 'HOSPITALIZACION' AND c.OrigenRegistro = 'QUI' THEN 'CONSUMO_FICHA_HOSPITAL'
                        ELSE CONCAT('CONSUMO_', c.OrigenModulo) END AS Origen, c.IdRegistro AS SecOrigen,
                   ISNULL(p.CODIGO, 0) AS CodProducto, c.CodigoItemBc AS CodPrincipal,
                   c.DescripcionItem AS Descripcion, c.Cantidad, c.PrecioUnitario,
                   ISNULL(p.CODIGOIMPUESTO, '2') AS CodigoImpuestoSri,
                   p.PORCENTAJEIMPUESTO AS PorcentajeImpuestoRaw, p.TIPO_PRODUCTO AS TipoProducto,
                   p.IDSUBTIPO AS SubtipoProducto, p.UNIDAD_MEDIDA AS UnidadMedida
            FROM ConsumosClinicos c
            OUTER APPLY (
                SELECT TOP (1) p.* FROM VeterinariaFacturacion.dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa
                  AND (p.CODIGO = c.CodigoProducto OR (c.CodigoProducto IS NULL AND
                      (p.CODIGO_PRINCIPAL = c.CodigoItemBc OR CONVERT(varchar(50), p.CODIGO) = c.CodigoItemBc)))
                ORDER BY CASE WHEN p.IDUSUARIO = @IdUsuario THEN 0 ELSE 1 END, p.CODIGO
            ) p
            WHERE c.Cantidad > 0
            UNION ALL
            SELECT 'CARGO_CLINICO', c.IdRegistro, ISNULL(p.CODIGO, 0), c.CodigoItemBc,
                   c.DescripcionItem, c.Cantidad, c.PrecioUnitario, ISNULL(p.CODIGOIMPUESTO, '2'),
                   p.PORCENTAJEIMPUESTO, p.TIPO_PRODUCTO, p.IDSUBTIPO, p.UNIDAD_MEDIDA
            FROM dbo.vt_proformaCargosManuales c
            OUTER APPLY (
                SELECT TOP (1) p.* FROM VeterinariaFacturacion.dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @IdEmpresa
                  AND (p.CODIGO_PRINCIPAL = c.CodigoItemBc OR CONVERT(varchar(50), p.CODIGO) = c.CodigoItemBc)
                ORDER BY CASE WHEN p.IDUSUARIO = @IdUsuario THEN 0 ELSE 1 END, p.CODIGO
            ) p
            WHERE c.IdOrden = @IdOrden;
            """, new { IdOrden = idOrden, proceso.RequiereHospitalizacion, proceso.RequiereCirugia, IdUsuario = idUsuarioCatalogo, IdEmpresa = idEmpresaOrden });
        }
    }

    public async Task<string?> ValidarCierreParaFacturarAsync(OrdenProformaResumenDto orden)
    {
        // Al dar de alta ya se cierran el monitoreo y la verificación de recuperación.
        var pendiente = await _db.ExecuteScalarAsync<int>($"""
            SELECT CASE
                WHEN {AltaClinica.PendienteDeAlta} THEN 1
                WHEN @EsHospitalOCirugia = 1 AND (EXISTS (
                    SELECT 1 FROM dbo.hvt_cabMonitoreoMedBC
                    WHERE ordenId = @IdOrden AND modulo = 'Monitoreo' AND ISNULL(estado, 'A') = 'A'
                      AND grupo = 'PENDIENTE' AND cantprod > 0
                ) OR EXISTS (
                    SELECT 1 FROM dbo.qvt_productosUtilizados
                    WHERE ordenId = @IdOrden AND ISNULL(estado, 'Vigente') IN ('Vigente', 'A')
                      AND ISNULL(observaciones, '') NOT LIKE '%[[]FARMACIA:ENTREGADO]%' AND cantprod > 0
                )) THEN 3 ELSE 0 END
            FROM dbo.vt_ordenAtencion o WHERE o.ordenAten_id = @IdOrden;
            """, new { orden.IdOrden, EsHospitalOCirugia = orden.RequiereHospitalizacion || orden.RequiereCirugia });

        return pendiente switch
        {
            1 => "El paciente sigue hospitalizado o en cirugía. Dale de alta antes de emitir la factura.",
            3 => "Resuelva las salidas pendientes en Farmacia antes de emitir la factura.",
            _ => null
        };
    }

    public async Task<decimal> ObtenerPrecioControlRevisionAsync()
    {
        if (!_session.IsAuthenticated || _session.IdUser <= 0)
            return 0m;

        var sql = "SELECT TOP (1) cpe.Precio FROM dbo.CONSULTA_PRECIO_EMPRESA cpe WITH (NOLOCK) WHERE cpe.IdEmpresa IN (" +
            AlcanceEmpresaClinica.Empresa +
            ") AND UPPER(LTRIM(RTRIM(cpe.NombreConsulta))) = N'CONTROL / REVISION';";
        return await _db.QueryFirstOrDefaultAsync<decimal?>(sql, new { UsuarioEmpresa = _session.IdUser }) ?? 0m;
    }

    public async Task<bool> CerrarOrdenSinFacturarAsync(int idOrden, string motivo = "SIN-FACTURA")
    {
        var etiqueta = string.IsNullOrWhiteSpace(motivo) ? "SIN-FACTURA" : motivo.Trim();
        return await MarcarOrdenFacturadaAsync(idOrden, etiqueta);
    }

    public async Task<bool> MarcarOrdenFacturadaAsync(int idOrden, string numeroFactura)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated)
            return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);

        try
        {
            var cols = await ObtenerColumnasTablaAsync("vt_ordenAtencion");
            var updates = new List<string>();
            if (cols.Contains("ordenaten_factura"))
                updates.Add("ordenaten_factura = 'S'");
            if (cols.Contains("ordenaten_numfacBC"))
                updates.Add("ordenaten_numfacBC = LEFT(@NumeroFactura, 50)");

            if (updates.Count == 0)
                return false;

            var whereNoFacturada = cols.Contains("ordenaten_factura")
                ? " AND ISNULL(ordenaten_factura, 'N') <> 'S'"
                : string.Empty;
            var sql = $"UPDATE vt_ordenAtencion SET {string.Join(", ", updates)} WHERE ordenAten_id = @IdOrden{whereNoFacturada};";
            var rows = await _db.ExecuteAsync(sql, new
            {
                IdOrden = idOrden,
                NumeroFactura = (numeroFactura ?? string.Empty).Trim()
            });
            if (rows > 0 && cols.Contains("ordenAten_idCita"))
            {
                await _db.ExecuteAsync("""
                    UPDATE c
                    SET c.ci_estadocita = 'A'
                    FROM dbo.vt_citas c
                    INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_idCita = c.ci_id
                    WHERE o.ordenAten_id = @IdOrden
                      AND ISNULL(c.ci_estadocita, 'N') NOT IN ('X', 'CANCELADA');
                    """, new { IdOrden = idOrden });
            }
            return rows > 0;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo marcar la orden #{IdOrden} como facturada.", idOrden);
            return false;
        }
    }

    private static decimal NormalizarTarifaIvaProducto(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return 0m;

        var soloNumero = new string(raw.Trim().Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray())
            .Replace(',', '.');
        if (!decimal.TryParse(soloNumero, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var valor))
            return 0m;

        if (valor > 0m && valor <= 1m)
            valor *= 100m;

        var codigo = (int)Math.Round(valor, 0, MidpointRounding.AwayFromZero);
        return codigo switch
        {
            0 => 0m,
            2 => 12m,
            3 => 14m,
            4 => 15m,
            5 => 5m,
            6 => 0m,
            7 => 0m,
            8 => 8m,
            10 => 13m,
            13 => 10m,
            14 => 3m,
            15 => 15m,
            _ => Math.Max(0m, decimal.Round(valor, 0, MidpointRounding.AwayFromZero))
        };
    }

    private sealed class OrdenFacturaHeaderRow
    {
        public int IdOrden { get; set; }
        public int Nhcl { get; set; }
        public int IdLocalidad { get; set; }
        public bool EsProcedimiento { get; set; }
        public int TipoConsulta { get; set; }
        public int IdEspecialidad { get; set; }
        public string CodigoEspecialidad { get; set; } = string.Empty;
        public string Especialidad { get; set; } = string.Empty;
        public string TipoConsultaSoap { get; set; } = string.Empty;
    }

    private sealed class OrdenProductoQueryRow
    {
        public string Origen { get; set; } = string.Empty;
        public int SecOrigen { get; set; }
        public int CodProducto { get; set; }
        public string CodPrincipal { get; set; } = string.Empty;
        public string CodAuxiliar { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public string Detalle { get; set; } = string.Empty;
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public string CodigoImpuestoSri { get; set; } = string.Empty;
        public string PorcentajeImpuestoRaw { get; set; } = string.Empty;
        public int? TipoProducto { get; set; }
        public int? SubtipoProducto { get; set; }
        public bool EsBien { get; set; }
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal FactorConversion { get; set; } = 1m;
    }
}

public class DocumentoDuplicadoException : Exception
{
    public string Campo { get; }
    public DocumentoDuplicadoException(string message, string campo = "DOCUMENTO") : base(message) { Campo = campo; }
}
