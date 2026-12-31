using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface ILaboratorioImagenService
{
    // 1. Catálogos de Pruebas de Laboratorio e Imagenología
    Task<List<GrupoLaboratorioCatalogoDto>> ObtenerSubcategoriasLaboratorioAsync();
    Task<List<GrupoLaboratorioCatalogoDto>> ObtenerSubcategoriasImagenologiaAsync();
    Task<List<PruebaCatalogoDto>> ObtenerCatalogoLaboratorioAsync(int grupoId, string? filtroTexto = null, string prefijoLocalidad = "HV");
    Task<List<PruebaCatalogoDto>> ObtenerCatalogoImagenologiaAsync(string modalidad = "TODOS", string? filtroTexto = null, string prefijoLocalidad = "HV");

    // 2. Gestión de Órdenes de Laboratorio (vt_labOrdenes)
    Task<List<OrdenLaboratorioItemDto>> ObtenerOrdenesLaboratorioAsync(int idOrden, int nhcl);
    Task<bool> AgregarOrdenLaboratorioAsync(OrdenLaboratorioItemDto item);
    Task<bool> ActualizarOrdenesLaboratorioAsync(int idOrden, List<OrdenLaboratorioItemDto> items, int idUsuario);
    Task<bool> EliminarOrdenLaboratorioAsync(int sec);

    // 2.1 Combos / Perfiles de Laboratorio (vt_lab_perfiles + vt_lab_perfil_detalle)
    Task<List<PerfilLaboratorioDto>> ObtenerPerfilesLaboratorioAsync();
    Task<(bool Ok, string Mensaje, int IdPerfil)> GuardarPerfilLaboratorioAsync(
        int idPerfil, string nombre, string? descripcion, List<string> codigosPruebas, int idUsuario);
    Task<bool> EliminarPerfilLaboratorioAsync(int idPerfil);

    // 3. Gestión de Órdenes de Imagenología RX / Ecografía (vt_rxOrdenes)
    Task<List<OrdenImagenItemDto>> ObtenerOrdenesImagenAsync(int idOrden, int nhcl);
    Task<bool> AgregarOrdenImagenAsync(OrdenImagenItemDto item);
    Task<bool> ActualizarOrdenesImagenAsync(int idOrden, List<OrdenImagenItemDto> items, int idUsuario);
    Task<bool> EliminarOrdenImagenAsync(int sec);

    // 4. Bandeja Central de Trabajo de Laboratorio e Imagenología (vt_labmedicospre.aspx)
    Task<List<BandejaTrabajoDiagnosticoDto>> ObtenerBandejaTrabajoAsync(
        DateTime desde,
        DateTime hasta,
        string area = "TODOS",
        string criterioBusqueda = "",
        string valorBusqueda = "",
        int? nhcl = null,
        int? idOrden = null);
    Task<bool> MarcarExamenRealizadoAsync(int sec, int idOrden, string codigoProd, string area, int idUsuario);

    // 5. Informes y Resultados Diagnósticos (vt_labInformes, vt_rxInformes, vt_ecoInformes, vt_endoInformes, vt_medInformes)
    Task<List<InformeDiagnosticoDto>> ObtenerInformesPacienteAsync(int nhcl, string? tipoInforme = null, int? idOrden = null);
    Task<string> ProcesarPlantillaInformeAsync(int idFormato, int nhcl, string nombreUsuario);
    Task<bool> GuardarInformeDiagnosticoAsync(InformeDiagnosticoDto dto);
    Task<bool> AnularInformeDiagnosticoAsync(int idInforme, string tipoInforme);
}

public class LaboratorioImagenService : ILaboratorioImagenService
{
    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly ILogger<LaboratorioImagenService> _logger;

    private int UsuarioFacturacion => 1_000_000 + (_session.Localidad > 0 ? _session.Localidad : 1);

    public LaboratorioImagenService(
        ISqlDataService db,
        SessionStateService session,
        ILogger<LaboratorioImagenService> logger)
    {
        _db = db;
        _session = session;
        _logger = logger;
    }

    // ========================================================================
    // 1. CATÁLOGOS DE PRUEBAS DE LABORATORIO E IMAGENOLOGÍA (DESDE PRODUCTO)
    // ========================================================================
    public async Task<List<GrupoLaboratorioCatalogoDto>> ObtenerSubcategoriasLaboratorioAsync()
    {
        var lista = new List<GrupoLaboratorioCatalogoDto>();
        try
        {
            var sql = $@"
                SELECT
                    CAST(s.IDSUBTIPO AS INT) AS GrupoId,
                    RTRIM(ISNULL(s.DESCRIPCION, '')) AS NombreGrupo,
                    'bi-eyedropper' AS Icono
                FROM VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = s.IDTIPOPRODUCTO
                WHERE ISNULL(s.ESTADO, 'A') = 'A'
                  AND ISNULL(t.ESTADO, 1) = 1
                  AND s.IDUSUARIO IN @Titulares
                  AND (t.IDEMPRESA IS NULL OR t.IDEMPRESA IN ({AlcanceEmpresaClinica.Empresa}))
                  AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) = 'LABORATORIO'
                ORDER BY s.IDSUBTIPO ASC";

            var filas = await _db.QueryAsync<GrupoLaboratorioCatalogoDto>(sql, new { UsuarioEmpresa = _session.IdUser, Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) });
            int idx = 1;
            foreach (var f in filas)
            {
                f.NombreGrupo = $"{idx}. {f.NombreGrupo}";
                idx++;
                lista.Add(f);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron cargar las subcategorías de Laboratorio desde PRODUCTOSUBTIPO.");
        }

        lista.Add(new GrupoLaboratorioCatalogoDto
        {
            GrupoId = 0,
            NombreGrupo = "Todos los Exámenes",
            Icono = "bi-list-check"
        });

        return lista;
    }

    public async Task<List<GrupoLaboratorioCatalogoDto>> ObtenerSubcategoriasImagenologiaAsync()
    {
        var lista = new List<GrupoLaboratorioCatalogoDto>();
        try
        {
            var sql = $@"
                SELECT
                    CAST(s.IDSUBTIPO AS INT) AS GrupoId,
                    RTRIM(ISNULL(s.DESCRIPCION, '')) AS NombreGrupo,
                    CASE WHEN UPPER(ISNULL(s.DESCRIPCION, '')) LIKE '%ECO%' THEN 'bi-soundwave' ELSE 'bi-radioactive' END AS Icono
                FROM VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = s.IDTIPOPRODUCTO
                WHERE ISNULL(s.ESTADO, 'A') = 'A'
                  AND ISNULL(t.ESTADO, 1) = 1
                  AND s.IDUSUARIO IN @Titulares
                  AND (t.IDEMPRESA IS NULL OR t.IDEMPRESA IN ({AlcanceEmpresaClinica.Empresa}))
                  AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) LIKE 'IMAGENOLOG%'
                ORDER BY s.IDSUBTIPO ASC";

            var filas = await _db.QueryAsync<GrupoLaboratorioCatalogoDto>(sql, new { UsuarioEmpresa = _session.IdUser, Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) });
            lista.AddRange(filas);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron cargar las subcategorías de Imagenología desde PRODUCTOSUBTIPO.");
        }

        lista.Add(new GrupoLaboratorioCatalogoDto
        {
            GrupoId = 0,
            NombreGrupo = "Todos los Estudios",
            Icono = "bi-list-check"
        });

        return lista;
    }

    public async Task<List<PruebaCatalogoDto>> ObtenerCatalogoLaboratorioAsync(int grupoId, string? filtroTexto = null, string prefijoLocalidad = "HV")
    {
        var resultado = new List<PruebaCatalogoDto>();

        try
        {
            const string sql = @"
                SELECT
                    CAST(p.CODIGO AS VARCHAR(30)) AS CodigoProd,
                    RTRIM(ISNULL(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), CAST(p.CODIGO AS VARCHAR(30)))) AS IdEfact,
                    RTRIM(ISNULL(p.NOMBRE, 'Prueba de Laboratorio')) AS Descripcion,
                    CAST(ISNULL(p.IDSUBTIPO, 0) AS INT) AS GrupoId,
                    'LAB' AS Categoria,
                    'UND' AS UnidadMedida,
                    CASE WHEN p.CODIGOIMPUESTO = '2' THEN 'IVA' ELSE 'IVA0' END AS GrupoIva,
                    CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS PrecioUnitario
                FROM VeterinariaFacturacion.dbo.PRODUCTO p
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
                WHERE ISNULL(p.ESTADO, 1) = 1
                  AND p.IDUSUARIO IN @Titulares
                  AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) = 'LABORATORIO'
                  AND (@GrupoId = 0 OR CAST(ISNULL(p.IDSUBTIPO, 0) AS INT) = @GrupoId)
                  AND (@Filtro = '' OR p.NOMBRE LIKE '%' + @Filtro + '%' OR CAST(p.CODIGO AS VARCHAR(30)) LIKE '%' + @Filtro + '%' OR ISNULL(p.CODIGO_PRINCIPAL, '') LIKE '%' + @Filtro + '%')
                ORDER BY p.NOMBRE ASC";

            var locales = await _db.QueryAsync<PruebaCatalogoDto>(sql, new
            {
                Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session),
                GrupoId = grupoId,
                Filtro = filtroTexto?.Trim() ?? ""
            });
            resultado.AddRange(locales);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo consultar el catálogo real de laboratorio.");
            throw;
        }

        return resultado;
    }

    public async Task<List<PruebaCatalogoDto>> ObtenerCatalogoImagenologiaAsync(string modalidad = "TODOS", string? filtroTexto = null, string prefijoLocalidad = "HV")
    {
        var resultado = new List<PruebaCatalogoDto>();

        try
        {
            const string sql = @"
                SELECT
                    CAST(p.CODIGO AS VARCHAR(50)) AS CodigoProd,
                    RTRIM(ISNULL(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), CAST(p.CODIGO AS VARCHAR(50)))) AS IdEfact,
                    RTRIM(ISNULL(p.NOMBRE, 'Estudio de Imagen')) AS Descripcion,
                    CAST(ISNULL(p.IDSUBTIPO, 0) AS INT) AS GrupoId,
                    CASE WHEN UPPER(ISNULL(s.DESCRIPCION, '')) LIKE '%ECO%' OR UPPER(ISNULL(p.NOMBRE, '')) LIKE '%ECO%' THEN 'ECOS' ELSE 'RX' END AS Categoria,
                    'UND' AS UnidadMedida,
                    CASE WHEN p.CODIGOIMPUESTO = '2' THEN 'IVA' ELSE 'IVA0' END AS GrupoIva,
                    CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS PrecioUnitario
                FROM VeterinariaFacturacion.dbo.PRODUCTO p
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
                WHERE ISNULL(p.ESTADO, 1) = 1
                  AND p.IDUSUARIO IN @Titulares
                  AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) LIKE 'IMAGENOLOG%'
                  AND (@Filtro = '' OR p.NOMBRE LIKE '%' + @Filtro + '%' OR CAST(p.CODIGO AS VARCHAR(50)) LIKE '%' + @Filtro + '%' OR ISNULL(p.CODIGO_PRINCIPAL, '') LIKE '%' + @Filtro + '%')
                ORDER BY p.NOMBRE ASC";

            var locales = await _db.QueryAsync<PruebaCatalogoDto>(sql, new
            {
                Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session),
                Filtro = filtroTexto?.Trim() ?? ""
            });

            if (int.TryParse(modalidad, out int idSubtipo) && idSubtipo > 0)
            {
                locales = locales.Where(x => x.GrupoId == idSubtipo);
            }
            else if (modalidad == "RX")
            {
                locales = locales.Where(x => x.Categoria == "RX");
            }
            else if (modalidad == "ECOS")
            {
                locales = locales.Where(x => x.Categoria == "ECOS");
            }

            resultado.AddRange(locales);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo consultar el catálogo real de imagenología.");
            throw;
        }

        return resultado;
    }

    // ========================================================================
    // 2. GESTIÓN DE ÓRDENES DE LABORATORIO (vt_labOrdenes)
    // ========================================================================
    private static int ExtraerIdNumerico(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return 0;
        if (int.TryParse(codigo.Trim(), out int val)) return val;
        var digits = new string(codigo.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out int dVal) ? dVal : 0;
    }

    public async Task<List<OrdenLaboratorioItemDto>> ObtenerOrdenesLaboratorioAsync(int idOrden, int nhcl)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return [];
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl > 0 ? nhcl : null);
        const string sql = @"
            SELECT
                l.sec AS Sec,
                ISNULL(l.labO_id_orden, @IdOrden) AS IdOrden,
                ISNULL(l.labO_nhcl, @Nhcl) AS Nhcl,
                RTRIM(CAST(ISNULL(l.labO_idProdu, 0) AS VARCHAR(50))) AS CodigoProd,
                RTRIM(COALESCE(p.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(l.labO_observaciones), ''), 'Examen de laboratorio')) AS DescripcionExamen,
                RTRIM(ISNULL(l.labO_observaciones, '')) AS Observaciones,
                ISNULL(l.labO_cantidad, 1) AS Cantidad,
                RTRIM(ISNULL(l.labO_estado, 'POR REALIZAR')) AS Estado,
                RTRIM(ISNULL(l.labO_tipo, 'Rutina')) AS Prioridad,
                ISNULL(l.labO_fecha, GETDATE()) AS Fecha,
                CASE WHEN p.CODIGOIMPUESTO = '2' THEN 'IVA' ELSE 'IVA0' END AS Iva,
                RTRIM(COALESCE(p.CODIGO_PRINCIPAL COLLATE DATABASE_DEFAULT, CAST(ISNULL(l.labO_idProdu, 0) AS VARCHAR(50)))) AS IdEfact,
                'UND' AS Medida,
                CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS Precio,
                l.labO_evolucion AS IdEvolucion
            FROM vt_labOrdenes l
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = l.labO_idProdu
            WHERE l.labO_id_orden = @IdOrden AND (@Nhcl <= 0 OR l.labO_nhcl = @Nhcl)
            ORDER BY l.sec ASC";

        var lista = await _db.QueryAsync<OrdenLaboratorioItemDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl });
        return lista.ToList();
    }

    public async Task<bool> AgregarOrdenLaboratorioAsync(OrdenLaboratorioItemDto item)
    {
        if (item.IdOrden <= 0 || !_session.IsAuthenticated) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, item.IdOrden, item.Nhcl);
        int idProdNum = ExtraerIdNumerico(item.CodigoProd);
        var existe = await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM vt_labOrdenes WHERE labO_idProdu = @IdProd AND labO_id_orden = @IdOrden AND labO_nhcl = @Nhcl",
            new { IdProd = idProdNum, item.IdOrden, item.Nhcl });

        if (existe > 0) return true;

        string obs = string.IsNullOrWhiteSpace(item.Observaciones)
            ? item.DescripcionExamen
            : item.Observaciones;

        const string sql = @"
            INSERT INTO vt_labOrdenes (
                labO_nhcl, labO_idProdu, labO_observaciones, labO_cantidad, labO_id_orden,
                labO_estado, labO_fecha, labO_tipo, labO_evolucion
            ) VALUES (
                @Nhcl, @IdProd, @Observaciones, @Cantidad, @IdOrden,
                @Estado, @Fecha, @Prioridad, @IdEvolucion
            )";

        return await _db.ExecuteAsync(sql, new
        {
            item.Nhcl,
            IdProd = idProdNum,
            Observaciones = obs,
            item.Cantidad,
            item.IdOrden,
            item.Estado,
            item.Fecha,
            item.Prioridad,
            item.IdEvolucion
        }) > 0;
    }

    public async Task<bool> ActualizarOrdenesLaboratorioAsync(int idOrden, List<OrdenLaboratorioItemDto> items, int idUsuario)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        foreach (var item in items)
        {
            const string sql = @"
                UPDATE vt_labOrdenes SET
                    labO_observaciones = @Observaciones,
                    labO_tipo = @Prioridad,
                    labO_cantidad = @Cantidad,
                    labO_estado = @Estado
                WHERE sec = @Sec AND labO_id_orden = @IdOrden";

            await _db.ExecuteAsync(sql, item);
        }

        // Replica BajaOrden() de vt_despacholab.aspx.vb
        await _db.ExecuteAsync(
            "UPDATE vt_ordenAtencion SET ordenaten_etapa = 'Procesado', ordenAten_fechaProcesado = DATEADD(hour, -5, SYSUTCDATETIME()) WHERE ordenaten_id = @IdOrden",
            new { IdOrden = idOrden });

        await _db.RegistrarBitacoraAsync($"Graba Orden Laboratorio #{idOrden} ({items.Count} pruebas)", idUsuario);
        return true;
    }

    public async Task<bool> EliminarOrdenLaboratorioAsync(int sec)
    {
        return _session.IsAuthenticated && await _db.ExecuteAsync("DELETE FROM vt_labOrdenes WHERE sec = @Sec AND labO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + ")", new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 3. GESTIÓN DE ÓRDENES DE IMAGENOLOGÍA RX / ECOGRAFÍA (vt_rxOrdenes)
    // ========================================================================
    public async Task<List<OrdenImagenItemDto>> ObtenerOrdenesImagenAsync(int idOrden, int nhcl)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return [];
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl > 0 ? nhcl : null);
        const string sql = @"
            SELECT
                r.sec AS Sec,
                ISNULL(r.rxO_id_orden, @IdOrden) AS IdOrden,
                CAST(ISNULL(r.rxO_nhcl, @Nhcl) AS INT) AS Nhcl,
                RTRIM(CAST(CAST(ISNULL(r.rxO_idProdu, 0) AS INT) AS VARCHAR(50))) AS CodigoProd,
                RTRIM(COALESCE(p.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(r.rxO_observaciones), ''), 'Estudio de imagen')) AS DescripcionEstudio,
                RTRIM(ISNULL(r.rxO_observaciones, '')) AS Observaciones,
                ISNULL(r.rxO_cantidad, 1) AS Cantidad,
                RTRIM(ISNULL(r.rxO_estado, 'Por Facturar')) AS Estado,
                ISNULL(r.rxO_fecha, GETDATE()) AS Fecha,
                CASE WHEN p.CODIGOIMPUESTO = '2' THEN 'IVA' ELSE 'IVA0' END AS Iva,
                RTRIM(COALESCE(p.CODIGO_PRINCIPAL COLLATE DATABASE_DEFAULT, CAST(CAST(ISNULL(r.rxO_idProdu, 0) AS INT) AS VARCHAR(50)))) AS IdEfact,
                'UND' AS Medida,
                CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS Precio,
                r.rxO_evolucion AS IdEvolucion
            FROM vt_rxOrdenes r
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = r.rxO_idProdu
            WHERE r.rxO_id_orden = @IdOrden AND (@Nhcl <= 0 OR r.rxO_nhcl = @Nhcl)
            ORDER BY r.sec ASC";

        var lista = await _db.QueryAsync<OrdenImagenItemDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl });
        return lista.ToList();
    }

    public async Task<bool> AgregarOrdenImagenAsync(OrdenImagenItemDto item)
    {
        if (item.IdOrden <= 0 || !_session.IsAuthenticated) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, item.IdOrden, item.Nhcl);
        int idProdNum = ExtraerIdNumerico(item.CodigoProd);
        var existe = await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM vt_rxOrdenes WHERE rxO_idProdu = @IdProd AND rxO_id_orden = @IdOrden AND rxO_nhcl = @Nhcl",
            new { IdProd = idProdNum, item.IdOrden, item.Nhcl });

        if (existe > 0) return true;

        string obs = string.IsNullOrWhiteSpace(item.Observaciones)
            ? item.DescripcionEstudio
            : item.Observaciones;

        const string sql = @"
            INSERT INTO vt_rxOrdenes (
                rxO_nhcl, rxO_idProdu, rxO_observaciones, rxO_cantidad, rxO_id_orden,
                rxO_estado, rxO_fecha, rxO_evolucion
            ) VALUES (
                @Nhcl, @IdProd, @Observaciones, @Cantidad, @IdOrden,
                @Estado, @Fecha, @IdEvolucion
            )";

        return await _db.ExecuteAsync(sql, new
        {
            item.Nhcl,
            IdProd = idProdNum,
            Observaciones = obs,
            item.Cantidad,
            item.IdOrden,
            item.Estado,
            item.Fecha,
            item.IdEvolucion
        }) > 0;
    }

    public async Task<bool> ActualizarOrdenesImagenAsync(int idOrden, List<OrdenImagenItemDto> items, int idUsuario)
    {
        if (idOrden <= 0 || !_session.IsAuthenticated) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        foreach (var item in items)
        {
            const string sql = @"
                UPDATE vt_rxOrdenes SET
                    rxO_observaciones = @Observaciones,
                    rxO_cantidad = @Cantidad,
                    rxO_estado = @Estado
                WHERE sec = @Sec AND rxO_id_orden = @IdOrden";

            await _db.ExecuteAsync(sql, item);
        }

        await _db.ExecuteAsync(
            "UPDATE vt_ordenAtencion SET ordenaten_etapa = 'Procesado', ordenAten_fechaProcesado = DATEADD(hour, -5, SYSUTCDATETIME()) WHERE ordenaten_id = @IdOrden",
            new { IdOrden = idOrden });

        await _db.RegistrarBitacoraAsync($"Graba Orden Imagenología #{idOrden} ({items.Count} estudios)", idUsuario);
        return true;
    }

    public async Task<bool> EliminarOrdenImagenAsync(int sec)
    {
        return _session.IsAuthenticated && await _db.ExecuteAsync("DELETE FROM vt_rxOrdenes WHERE sec = @Sec AND rxO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + ")", new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 4. BANDEJA CENTRAL DE TRABAJO (Reemplaza vt_labmedicospre.aspx)
    // ========================================================================
    public async Task<List<BandejaTrabajoDiagnosticoDto>> ObtenerBandejaTrabajoAsync(
        DateTime desde,
        DateTime hasta,
        string area = "TODOS",
        string criterioBusqueda = "",
        string valorBusqueda = "",
        int? nhcl = null,
        int? idOrden = null)
    {
        var resultado = new List<BandejaTrabajoDiagnosticoDto>();
        if (!_session.IsAuthenticated || nhcl is <= 0 || idOrden is <= 0) return resultado;

        DateTime ini = desde.Date;
        DateTime fin = hasta.Date.AddDays(1).AddSeconds(-1);
        string val = valorBusqueda?.Trim() ?? "";

        if (area == "TODOS" || area == "LAB")
        {
            const string sqlLab = @"
                SELECT
                    l.sec AS Secuencial,
                    RTRIM(CAST(ISNULL(l.labO_idProdu, 0) AS VARCHAR(50))) AS CodigoProd,
                    ISNULL(l.labO_id_orden, 0) AS IdOrden,
                    ISNULL(l.labO_nhcl, 0) AS Nhcl,
                    RTRIM(COALESCE(pr.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(l.labO_observaciones), ''), 'Examen Laboratorio')) AS Examen,
                    RTRIM(ISNULL(l.labO_tipo, 'Rutina')) AS Prioridad,
                    RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                    RTRIM(ISNULL(u.user_email, '')) AS EmailMedico,
                    RTRIM(ISNULL(e.es_descripcion, 'General')) AS Especialidad,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(l.labO_estado, 'POR REALIZAR')) AS Estado,
                    RTRIM(ISNULL(l.labO_observaciones, '')) AS Observaciones,
                    CONVERT(VARCHAR(10), ISNULL(l.labO_fecha, GETDATE()), 120) AS FechaTexto,
                    'LAB' AS AreaOrigen
                FROM vt_labOrdenes l
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = l.labO_idProdu
                INNER JOIN vt_ordenAtencion o ON l.labO_id_orden = o.ordenAten_id
                INNER JOIN vt_pacientes p ON l.labO_nhcl = p.mas_nhcl
                INNER JOIN vt_clientes c ON o.ordenAten_idcliente = c.pa_codigo
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN vt_especialidades e ON o.ordenAten_esp_numero = e.es_id
                WHERE ((@IdOrden IS NULL AND l.labO_fecha >= @Desde AND l.labO_fecha <= @Hasta)
                       OR l.labO_id_orden = @IdOrden)
                  AND (@Nhcl IS NULL OR l.labO_nhcl = @Nhcl) AND o.ordenAten_idlocalidad IN (" + AlcanceEmpresaClinica.Localidades + ")";

            try
            {
                var labs = await _db.QueryAsync<BandejaTrabajoDiagnosticoDto>(sqlLab, new { Desde = ini, Hasta = fin, Nhcl = nhcl, IdOrden = idOrden, UsuarioEmpresa = _session.IdUser });
                resultado.AddRange(labs);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso al consultar bandeja LAB");
            }
        }

        if (area == "TODOS" || area == "RX")
        {
            const string sqlRx = @"
                SELECT
                    r.sec AS Secuencial,
                    RTRIM(CAST(CAST(ISNULL(r.rxO_idProdu, 0) AS INT) AS VARCHAR(50))) AS CodigoProd,
                    ISNULL(r.rxO_id_orden, 0) AS IdOrden,
                    CAST(ISNULL(r.rxO_nhcl, 0) AS INT) AS Nhcl,
                    RTRIM(COALESCE(pr.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(r.rxO_observaciones), ''), 'Estudio Imagenología')) AS Examen,
                    'Rutina' AS Prioridad,
                    RTRIM(ISNULL(u.user_nombre, 'Médico')) AS Medico,
                    RTRIM(ISNULL(u.user_email, '')) AS EmailMedico,
                    RTRIM(ISNULL(e.es_descripcion, 'General')) AS Especialidad,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(r.rxO_estado, 'POR REALIZAR')) AS Estado,
                    RTRIM(ISNULL(r.rxO_observaciones, '')) AS Observaciones,
                    CONVERT(VARCHAR(10), ISNULL(r.rxO_fecha, GETDATE()), 120) AS FechaTexto,
                    'RX' AS AreaOrigen
                FROM vt_rxOrdenes r
                LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = r.rxO_idProdu
                INNER JOIN vt_ordenAtencion o ON r.rxO_id_orden = o.ordenAten_id
                INNER JOIN vt_pacientes p ON r.rxO_nhcl = p.mas_nhcl
                INNER JOIN vt_clientes c ON o.ordenAten_idcliente = c.pa_codigo
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                LEFT JOIN vt_especialidades e ON o.ordenAten_esp_numero = e.es_id
                WHERE ((@IdOrden IS NULL AND r.rxO_fecha >= @Desde AND r.rxO_fecha <= @Hasta)
                       OR r.rxO_id_orden = @IdOrden)
                  AND (@Nhcl IS NULL OR r.rxO_nhcl = @Nhcl) AND o.ordenAten_idlocalidad IN (" + AlcanceEmpresaClinica.Localidades + ")";

            try
            {
                var rxs = await _db.QueryAsync<BandejaTrabajoDiagnosticoDto>(sqlRx, new { Desde = ini, Hasta = fin, Nhcl = nhcl, IdOrden = idOrden, UsuarioEmpresa = _session.IdUser });
                resultado.AddRange(rxs);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso al consultar bandeja RX");
            }
        }

        if (!string.IsNullOrWhiteSpace(val))
        {
            resultado = criterioBusqueda switch
            {
                "CLIENTE" => resultado.Where(x => x.Cliente.Contains(val, StringComparison.OrdinalIgnoreCase)).ToList(),
                "PACIENTE" => resultado.Where(x => x.Paciente.Contains(val, StringComparison.OrdinalIgnoreCase)).ToList(),
                "MEDICO" => resultado.Where(x => x.Medico.Contains(val, StringComparison.OrdinalIgnoreCase)).ToList(),
                "ORDEN" => resultado.Where(x => x.IdOrden.ToString() == val).ToList(),
                "NHCL" => resultado.Where(x => x.Nhcl.ToString() == val).ToList(),
                _ => resultado.Where(x =>
                    x.Paciente.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                    x.Cliente.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                    x.Examen.Contains(val, StringComparison.OrdinalIgnoreCase) ||
                    x.IdOrden.ToString() == val ||
                    x.Nhcl.ToString() == val).ToList()
            };
        }

        return resultado
            .OrderByDescending(x => x.Prioridad == "Emergente")
            .ThenByDescending(x => x.FechaTexto)
            .ThenBy(x => x.Estado)
            .ToList();
    }

    public async Task<bool> MarcarExamenRealizadoAsync(int sec, int idOrden, string codigoProd, string area, int idUsuario)
    {
        if (!_session.IsAuthenticated || idOrden <= 0) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        if (area == "LAB")
        {
            await _db.ExecuteAsync(
                "UPDATE vt_labOrdenes SET labO_estado = 'REALIZADO' WHERE sec = @Sec AND labO_id_orden = @IdOrden",
                new { Sec = sec, IdOrden = idOrden });
        }
        else
        {
            await _db.ExecuteAsync(
                "UPDATE vt_rxOrdenes SET rxO_estado = 'REALIZADO' WHERE sec = @Sec AND rxO_id_orden = @IdOrden",
                new { Sec = sec, IdOrden = idOrden });
        }

        await _db.RegistrarBitacoraAsync($"Examen {area} #{sec} (Orden #{idOrden}) marcado como REALIZADO", idUsuario);
        return true;
    }

    // ========================================================================
    // 5. INFORMES Y RESULTADOS DIAGNÓSTICOS (vt_labInformes, vt_rxInformes, etc.)
    // ========================================================================
    private bool _ordenInformesInicializada;

    private async Task InicializarOrdenInformesAsync()
    {
        if (_ordenInformesInicializada) return;

        await _db.ExecuteAsync(@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @Resultado int;
            EXEC @Resultado = sys.sp_getapplock @Resource = 'BlazorOrdenInformes',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            IF @Resultado < 0 THROW 50001, 'No se pudo preparar el vínculo entre informes y órdenes.', 1;

            IF OBJECT_ID('dbo.vt_labInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_labInformes', 'blazor_id_orden') IS NULL
                ALTER TABLE dbo.vt_labInformes ADD blazor_id_orden int NULL;
            IF OBJECT_ID('dbo.vt_labInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_labInformes', 'blazor_titulo') IS NULL
                ALTER TABLE dbo.vt_labInformes ADD blazor_titulo nvarchar(250) NULL;
            IF OBJECT_ID('dbo.vt_labInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_labInformes', 'blazor_sec_examen') IS NULL
                ALTER TABLE dbo.vt_labInformes ADD blazor_sec_examen int NULL;
            IF OBJECT_ID('dbo.vt_rxInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_rxInformes', 'blazor_id_orden') IS NULL
                ALTER TABLE dbo.vt_rxInformes ADD blazor_id_orden int NULL;
            IF OBJECT_ID('dbo.vt_rxInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_rxInformes', 'blazor_titulo') IS NULL
                ALTER TABLE dbo.vt_rxInformes ADD blazor_titulo nvarchar(250) NULL;
            IF OBJECT_ID('dbo.vt_rxInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_rxInformes', 'blazor_sec_examen') IS NULL
                ALTER TABLE dbo.vt_rxInformes ADD blazor_sec_examen int NULL;
            IF OBJECT_ID('dbo.vt_ecoInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_ecoInformes', 'blazor_id_orden') IS NULL
                ALTER TABLE dbo.vt_ecoInformes ADD blazor_id_orden int NULL;
            IF OBJECT_ID('dbo.vt_ecoInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_ecoInformes', 'blazor_titulo') IS NULL
                ALTER TABLE dbo.vt_ecoInformes ADD blazor_titulo nvarchar(250) NULL;
            IF OBJECT_ID('dbo.vt_ecoInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_ecoInformes', 'blazor_sec_examen') IS NULL
                ALTER TABLE dbo.vt_ecoInformes ADD blazor_sec_examen int NULL;
            IF OBJECT_ID('dbo.vt_endoInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_endoInformes', 'blazor_id_orden') IS NULL
                ALTER TABLE dbo.vt_endoInformes ADD blazor_id_orden int NULL;
            IF OBJECT_ID('dbo.vt_endoInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_endoInformes', 'blazor_titulo') IS NULL
                ALTER TABLE dbo.vt_endoInformes ADD blazor_titulo nvarchar(250) NULL;
            IF OBJECT_ID('dbo.vt_medInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_medInformes', 'blazor_id_orden') IS NULL
                ALTER TABLE dbo.vt_medInformes ADD blazor_id_orden int NULL;
            IF OBJECT_ID('dbo.vt_medInformes', 'U') IS NOT NULL AND COL_LENGTH('dbo.vt_medInformes', 'blazor_titulo') IS NULL
                ALTER TABLE dbo.vt_medInformes ADD blazor_titulo nvarchar(250) NULL;
            COMMIT TRANSACTION;");

        _ordenInformesInicializada = true;
    }

    public async Task<List<InformeDiagnosticoDto>> ObtenerInformesPacienteAsync(int nhcl, string? tipoInforme = null, int? idOrden = null)
    {
        var lista = new List<InformeDiagnosticoDto>();

        if (!_session.IsAuthenticated || idOrden is <= 0) return lista;
        await InicializarOrdenInformesAsync();

        async Task CargarTablaAsync(string tipo, string tabla, string prefijo)
        {
            if (!string.IsNullOrWhiteSpace(tipoInforme) && !string.Equals(tipoInforme, "TODOS", StringComparison.OrdinalIgnoreCase) && !string.Equals(tipoInforme, tipo, StringComparison.OrdinalIgnoreCase))
                return;

            var filtroOrden = idOrden.HasValue ? "AND i.blazor_id_orden = @IdOrden" : "";
            var columnaExamen = tipo is "Laboratorio" or "Imagen" or "Ecografia"
                ? "ISNULL(i.blazor_sec_examen, 0)"
                : "0";
            string sql = $@"
                SELECT
                    ISNULL(i.blazor_id_orden, 0) AS IdOrden,
                    {columnaExamen} AS SecOrden,
                    CAST(i.{prefijo}_id AS INT) AS IdInforme,
                    '{tipo}' AS TipoInforme,
                    CAST(ISNULL(i.{prefijo}_nhcl, 0) AS INT) AS Nhcl,
                    ISNULL(i.{prefijo}_edadanios, 0) AS EdadAnios,
                    ISNULL(i.{prefijo}_edadmeses, 0) AS EdadMeses,
                    CAST(ISNULL(i.{prefijo}_idFormato, 0) AS INT) AS IdFormato,
                    COALESCE(NULLIF(LTRIM(RTRIM(i.blazor_titulo)), ''), RTRIM(f.form_nombre), '{tipo}') AS NombreFormato,
                    ISNULL(CAST(i.{prefijo}_informe AS VARCHAR(MAX)), '') AS RutaArchivo,
                    ISNULL(i.{prefijo}_html, '') AS ContenidoHtml,
                    ISNULL(i.{prefijo}_fecha, GETDATE()) AS Fecha,
                    ISNULL(i.{prefijo}_fechaMod, GETDATE()) AS FechaMod,
                    ISNULL(i.{prefijo}_idUser, 0) AS IdUser,
                    RTRIM(ISNULL(u.user_nombre, 'Especialista')) AS NombreUsuario
                FROM {tabla} i
                LEFT JOIN vt_formatos f ON i.{prefijo}_idFormato = f.form_id AND {AlcanceEmpresaClinica.PlantillaVisible}
                LEFT JOIN vt_usuarios u ON i.{prefijo}_idUser = u.user_numero
                WHERE i.{prefijo}_nhcl = @Nhcl AND ISNULL(i.estado, 'A') = 'A' {filtroOrden}
                  AND (i.blazor_id_orden IN ({AlcanceEmpresaClinica.Ordenes})
                       OR (ISNULL(i.blazor_id_orden, 0) = 0 AND EXISTS (
                           SELECT 1 FROM dbo.vt_pacientes paciente
                           JOIN dbo.vt_clientes propietario ON propietario.pa_codigo = paciente.mas_idcliente
                           JOIN dbo.vt_usuarioContexto actor ON actor.idEmpresa = propietario.idEmpresa
                           JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = actor.idEmpresa AND empresa.estado = 1
                           WHERE paciente.mas_nhcl = @Nhcl AND actor.user_numero = @UsuarioEmpresa AND actor.user_estado = 'A'
                       )))
                ORDER BY i.{prefijo}_fechaMod DESC";

            try
            {
                var filas = await _db.QueryAsync<InformeDiagnosticoDto>(sql, new { Nhcl = nhcl, IdOrden = idOrden, UsuarioEmpresa = _session.IdUser });
                lista.AddRange(filas);
            }
            catch { }
        }

        await CargarTablaAsync("Laboratorio", "vt_labInformes", "labI");
        await CargarTablaAsync("Imagen", "vt_rxInformes", "rxI");
        await CargarTablaAsync("Ecografia", "vt_ecoInformes", "ecoI");
        await CargarTablaAsync("Endoscopia", "vt_endoInformes", "endoI");
        await CargarTablaAsync("Medicos", "vt_medInformes", "medI");

        return lista.OrderByDescending(x => x.FechaMod).ToList();
    }

    public async Task<string> ProcesarPlantillaInformeAsync(int idFormato, int nhcl, string nombreUsuario)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return string.Empty;
        var html = await _db.ExecuteScalarAsync<string?>(
            "SELECT CAST(form_archivoHtml AS VARCHAR(MAX)) FROM vt_formatos f WHERE form_id = @IdFormato AND " + AlcanceEmpresaClinica.PlantillaVisible,
            new { IdFormato = idFormato, UsuarioEmpresa = _session.IdUser });

        if (string.IsNullOrWhiteSpace(html))
        {
            html = @"<h4>INFORME DE RESULTADOS DIAGNÓSTICOS</h4>
<p><strong>Paciente:</strong> [NOMBREMASCOTA] (NHCL #[NHCL]) | <strong>Especie/Raza:</strong> [ESPECIE] / [RAZA] | <strong>Sexo:</strong> [SEXO]</p>
<p><strong>Propietario:</strong> [NOMBRECLIENTE] | <strong>Fecha:</strong> [FECHADIA] | <strong>Especialista:</strong> [USUARIO]</p>
<hr/>
<h5>HALLAZGOS Y RESULTADOS:</h5>
<p>Describa aquí los hallazgos cuantitativos/cualitativos del estudio...</p>
<h5>CONCLUSIÓN DIAGNÓSTICA:</h5>
<p>Conclusión e interpretación clínica...</p>";
        }

        try
        {
            var pac = await _db.QueryFirstOrDefaultAsync<dynamic>(@"
                SELECT TOP 1
                    CONVERT(varchar(20), p.mas_folioEmpresa) AS Folio,
                    RTRIM(ISNULL(p.mas_nombre, '')) AS Mascota,
                    RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                    RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion,
                    CONVERT(VARCHAR(10), ISNULL(p.mas_fechanace, GETDATE()), 120) AS FechaNac,
                    RTRIM(ISNULL(e.especie_descripcion, 'Canino')) AS Especie,
                    RTRIM(ISNULL(r.des_raza, 'Mestizo')) AS Raza,
                    RTRIM(ISNULL(s.sexo, CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra' WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho' ELSE 'Indeterminado' END)) AS Sexo
                FROM vt_pacientes p
                INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
                LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
                LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
                LEFT JOIN vt_sexo s ON RTRIM(p.mas_sexo) = RTRIM(s.id)
                WHERE p.mas_nhcl = @Nhcl", new { Nhcl = nhcl });

            string cliente = pac != null ? (string)(pac.Cliente ?? "") : "";
            string mascota = pac != null ? (string)(pac.Mascota ?? "") : "";
            string raza = pac != null ? (string)(pac.Raza ?? "") : "";
            string sexo = pac != null ? (string)(pac.Sexo ?? "") : "";
            string fechaNac = pac != null ? (string)(pac.FechaNac ?? "") : "";
            string especie = pac != null ? (string)(pac.Especie ?? "") : "";
            string direccion = pac != null ? (string)(pac.Direccion ?? "") : "";

            var nombreEmpresa = await _db.ExecuteScalarAsync<string?>(
                $"SELECT TOP (1) COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), '') FROM dbo.EMPRESA e WITH (NOLOCK) WHERE e.idEmpresa IN ({AlcanceEmpresaClinica.Empresa});",
                new { UsuarioEmpresa = _session.IdUser });
            var htmlProcesado = IdentidadDocumento.ReemplazarMarcaSistema(html, nombreEmpresa);

            return htmlProcesado
                .Replace("[FECHADIA]", DateTime.Today.ToString("yyyy-MM-dd"))
                .Replace("[FECHALETRAS]", DateTime.Now.ToString("D"))
                .Replace("[NOMBRECLIENTE]", cliente)
                .Replace("[USUARIO]", nombreUsuario ?? "")
                .Replace("[NOMBREMASCOTA]", mascota)
                .Replace("[RAZA]", raza)
                .Replace("[SEXO]", sexo)
                .Replace("[FECHANACIMIENTO]", fechaNac)
                .Replace("[ESPECIE]", especie)
                .Replace("[NHCL]", pac != null ? (string)(pac.Folio ?? "—") : "—")
                .Replace("[DIRECCION]", direccion);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error al procesar plantilla de informe");
            return IdentidadDocumento.ReemplazarMarcaSistema(html, null);
        }
    }

    public async Task<bool> GuardarInformeDiagnosticoAsync(InformeDiagnosticoDto dto)
    {
        if (!_session.IsAuthenticated) return false;
        if (dto.IdOrden > 0)
            await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        else if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl))
            throw new UnauthorizedAccessException("Paciente fuera de la empresa autorizada.");
        try
        {
            await InicializarOrdenInformesAsync();

            if (dto.TipoInforme.Equals("Laboratorio", StringComparison.OrdinalIgnoreCase))
            {
                const string sqlLab = @"
                    INSERT INTO vt_labInformes (
                        labI_nhcl, labI_edadanios, labI_edadmeses, labI_idFormato,
                        labI_informe, labI_fecha, labI_idUser, labI_fechaMod,
                        labI_html, labI_localidad, estado, blazor_id_orden, blazor_titulo, blazor_sec_examen
                    ) VALUES (
                        @Nhcl, @EdadAnios, @EdadMeses, @IdFormato,
                        @RutaArchivo, GETDATE(), @IdUser, GETDATE(),
                        @ContenidoHtml, @Localidad, 'A', NULLIF(@IdOrden, 0), NULLIF(LEFT(LTRIM(RTRIM(@NombreFormato)), 250), ''), NULLIF(@SecOrden, 0)
                    )";
                await _db.ExecuteAsync(sqlLab, dto);

                if (dto.SecOrden > 0)
                {
                    await _db.ExecuteAsync(
                        """
                        UPDATE vt_labOrdenes
                        SET labO_estado = 'REALIZADO'
                        WHERE sec = @SecOrden
                          AND labO_nhcl = @Nhcl
                          AND (@IdOrden <= 0 OR labO_id_orden = @IdOrden)
                          AND (@IdEmpresa <= 0 OR EXISTS (
                              SELECT 1 FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
                              WHERE o.ordenAten_id = labO_id_orden
                                AND (o.idEmpresa = @IdEmpresa OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WITH (NOLOCK) WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = @IdEmpresa))
                          ))
                        """,
                        new { dto.SecOrden, dto.Nhcl, dto.IdOrden, IdEmpresa = _session.EmpresaId ?? 0 });
                }
            }
            else
            {
                var (tabla, prefijo) = dto.TipoInforme switch
                {
                    "Imagen" => ("vt_rxInformes", "rxI"),
                    "Ecografia" => ("vt_ecoInformes", "ecoI"),
                    "Endoscopia" => ("vt_endoInformes", "endoI"),
                    _ => ("vt_medInformes", "medI")
                };

                var vincularExamen = dto.TipoInforme is "Imagen" or "Ecografia";
                var columnaExamen = vincularExamen ? ", blazor_sec_examen" : "";
                var valorExamen = vincularExamen ? ", NULLIF(@SecOrden, 0)" : "";
                string sqlGen = $@"
                    INSERT INTO {tabla} (
                        {prefijo}_nhcl, {prefijo}_edadanios, {prefijo}_edadmeses, {prefijo}_idFormato,
                        {prefijo}_informe, {prefijo}_fecha, {prefijo}_idUser, {prefijo}_fechaMod,
                        {prefijo}_html, {prefijo}_localidad, estado, blazor_id_orden, blazor_titulo{columnaExamen}
                    ) VALUES (
                        @Nhcl, @EdadAnios, @EdadMeses, @IdFormato,
                        @RutaArchivo, GETDATE(), @IdUser, GETDATE(),
                        @ContenidoHtml, @Localidad, 'A', NULLIF(@IdOrden, 0), NULLIF(LEFT(LTRIM(RTRIM(@NombreFormato)), 250), ''){valorExamen}
                    )";
                await _db.ExecuteAsync(sqlGen, dto);

                if (dto.SecOrden > 0 && (dto.TipoInforme == "Imagen" || dto.TipoInforme == "Ecografia"))
                {
                    await _db.ExecuteAsync(
                        """
                        UPDATE vt_rxOrdenes
                        SET rxO_estado = 'REALIZADO'
                        WHERE sec = @SecOrden
                          AND rxO_nhcl = @Nhcl
                          AND (@IdOrden <= 0 OR rxO_id_orden = @IdOrden)
                          AND (@IdEmpresa <= 0 OR EXISTS (
                              SELECT 1 FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
                              WHERE o.ordenAten_id = rxO_id_orden
                                AND (o.idEmpresa = @IdEmpresa OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WITH (NOLOCK) WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa = @IdEmpresa))
                          ))
                        """,
                        new { dto.SecOrden, dto.Nhcl, dto.IdOrden, IdEmpresa = _session.EmpresaId ?? 0 });
                }
            }

            await _db.RegistrarBitacoraAsync($"Informe {dto.TipoInforme} guardado para NHCL #{dto.Nhcl}", dto.IdUser);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Informe Diagnóstico {Tipo}", dto.TipoInforme);
            return false;
        }
    }

    public async Task<bool> AnularInformeDiagnosticoAsync(int idInforme, string tipoInforme)
    {
        if (!_session.IsAuthenticated) return false;
        var (tabla, prefijo) = tipoInforme switch
        {
            "Laboratorio" => ("vt_labInformes", "labI"),
            "Imagen" => ("vt_rxInformes", "rxI"),
            "Ecografia" => ("vt_ecoInformes", "ecoI"),
            "Endoscopia" => ("vt_endoInformes", "endoI"),
            _ => ("vt_medInformes", "medI")
        };

        string sql = $@"
            UPDATE t SET t.estado = 'I'
            FROM {tabla} t
            INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = t.{prefijo}_nhcl
            WHERE t.{prefijo}_id = @Id
              AND p.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})";

        return await _db.ExecuteAsync(sql, new { Id = idInforme, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ============================================================================
    // 2.1 COMBOS / PERFILES DE LABORATORIO
    // ============================================================================
    private async Task AsegurarTablasPerfilesLaboratorioAsync()
    {
        const string sql = @"
            IF OBJECT_ID('dbo.vt_lab_perfiles', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_lab_perfiles (
                    id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    nombre NVARCHAR(150) NOT NULL,
                    descripcion NVARCHAR(300) NULL,
                    idEmpresa INT NOT NULL,
                    activo BIT NOT NULL CONSTRAINT DF_vt_lab_perfiles_activo DEFAULT (1),
                    id_usuario INT NULL,
                    fecha_creacion DATETIME NOT NULL CONSTRAINT DF_vt_lab_perfiles_fecha DEFAULT (GETDATE())
                );
            END
            IF OBJECT_ID('dbo.vt_lab_perfil_detalle', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_lab_perfil_detalle (
                    id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    id_perfil INT NOT NULL,
                    idEmpresa INT NOT NULL,
                    codigo_prod VARCHAR(30) NOT NULL
                );
                CREATE INDEX IX_vt_lab_perfil_detalle_perfil ON dbo.vt_lab_perfil_detalle (id_perfil);
            END";
        await _db.ExecuteAsync(sql);
    }

    private sealed class PerfilCabeceraRow
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
    }

    private sealed class PerfilDetalleRow
    {
        public int IdPerfil { get; set; }
        public string CodigoProd { get; set; } = string.Empty;
        public string IdEfact { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public int GrupoId { get; set; }
        public string GrupoIva { get; set; } = "IVA0";
        public decimal PrecioUnitario { get; set; }
    }

    public async Task<List<PerfilLaboratorioDto>> ObtenerPerfilesLaboratorioAsync()
    {
        if (!_session.IsAuthenticated) return [];
        await AsegurarTablasPerfilesLaboratorioAsync();
        var args = new { UsuarioEmpresa = _session.IdUser, Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) };

        var cabeceras = (await _db.QueryAsync<PerfilCabeceraRow>($@"
            SELECT id AS Id, RTRIM(ISNULL(nombre, '')) AS Nombre, RTRIM(ISNULL(descripcion, '')) AS Descripcion
            FROM dbo.vt_lab_perfiles
            WHERE activo = 1 AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            ORDER BY nombre ASC", args)).ToList();

        if (cabeceras.Count == 0)
            return new List<PerfilLaboratorioDto>();

        var detalles = (await _db.QueryAsync<PerfilDetalleRow>($@"
            SELECT
                d.id_perfil AS IdPerfil,
                CAST(p.CODIGO AS VARCHAR(30)) AS CodigoProd,
                RTRIM(ISNULL(NULLIF(RTRIM(p.CODIGO_PRINCIPAL), ''), CAST(p.CODIGO AS VARCHAR(30)))) AS IdEfact,
                RTRIM(ISNULL(p.NOMBRE, 'Prueba de Laboratorio')) AS Descripcion,
                CAST(ISNULL(p.IDSUBTIPO, 0) AS INT) AS GrupoId,
                CASE WHEN p.CODIGOIMPUESTO = '2' THEN 'IVA' ELSE 'IVA0' END AS GrupoIva,
                CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS PrecioUnitario
            FROM dbo.vt_lab_perfil_detalle d
            INNER JOIN dbo.vt_lab_perfiles pf ON pf.id = d.id_perfil AND pf.idEmpresa = d.idEmpresa AND pf.activo = 1
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON CAST(p.CODIGO AS VARCHAR(30)) = d.codigo_prod
            WHERE ISNULL(p.ESTADO, 1) = 1 AND p.IDUSUARIO IN @Titulares
              AND pf.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            ORDER BY p.NOMBRE ASC", args)).ToList();

        var porPerfil = detalles
            .GroupBy(x => x.IdPerfil)
            .ToDictionary(g => g.Key, g => g.Select(x => new PruebaCatalogoDto
            {
                CodigoProd = x.CodigoProd,
                IdEfact = x.IdEfact,
                Descripcion = x.Descripcion,
                GrupoId = x.GrupoId,
                Categoria = "LAB",
                UnidadMedida = "UND",
                GrupoIva = x.GrupoIva,
                PrecioUnitario = x.PrecioUnitario
            }).ToList());

        return cabeceras.Select(c => new PerfilLaboratorioDto
        {
            Id = c.Id,
            Nombre = c.Nombre,
            Descripcion = c.Descripcion,
            Pruebas = porPerfil.TryGetValue(c.Id, out var lista) ? lista : new List<PruebaCatalogoDto>()
        }).ToList();
    }

    public async Task<(bool Ok, string Mensaje, int IdPerfil)> GuardarPerfilLaboratorioAsync(
        int idPerfil, string nombre, string? descripcion, List<string> codigosPruebas, int idUsuario)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return (false, "La sesión no está autorizada para guardar el perfil de laboratorio.", 0);

        var nom = (nombre ?? string.Empty).Trim();
        var desc = (descripcion ?? string.Empty).Trim();
        var codigos = (codigosPruebas ?? new List<string>())
            .Select(c => (c ?? string.Empty).Trim())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrWhiteSpace(nom))
            return (false, "Ingresa un nombre para el perfil de laboratorio.", 0);
        if (codigos.Count == 0)
            return (false, "Selecciona al menos un examen para el perfil de laboratorio.", 0);

        try
        {
            await AsegurarTablasPerfilesLaboratorioAsync();

            var idFinal = await _db.ExecuteScalarAsync<int>($"""
                SET XACT_ABORT ON;
                SET NOCOUNT ON;
                BEGIN TRANSACTION;

                DECLARE @Empresa int = ({AlcanceEmpresaClinica.Empresa});
                IF @Empresa IS NULL OR (@IdPerfil > 0 AND NOT EXISTS (
                    SELECT 1 FROM dbo.vt_lab_perfiles WITH (UPDLOCK, HOLDLOCK)
                    WHERE id = @IdPerfil AND idEmpresa = @Empresa AND activo = 1))
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT 0;
                    RETURN;
                END;

                IF EXISTS (SELECT 1 FROM dbo.vt_lab_perfiles WITH (UPDLOCK, HOLDLOCK)
                    WHERE activo = 1 AND idEmpresa = @Empresa AND id <> @IdPerfil
                      AND UPPER(LTRIM(RTRIM(nombre))) = UPPER(@Nombre))
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -1;
                    RETURN;
                END;

                IF EXISTS (SELECT 1 FROM OPENJSON(@Codigos) c WHERE NOT EXISTS (
                    SELECT 1 FROM VeterinariaFacturacion.dbo.PRODUCTO p
                    JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
                    WHERE CAST(p.CODIGO AS varchar(30)) = c.value AND p.IDUSUARIO IN @Titulares
                      AND ISNULL(p.ESTADO, 1) = 1 AND UPPER(LTRIM(RTRIM(t.DESCRIPCION))) = 'LABORATORIO'))
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -2;
                    RETURN;
                END;

                IF @IdPerfil <= 0
                BEGIN
                    INSERT dbo.vt_lab_perfiles (nombre, descripcion, activo, id_usuario, fecha_creacion, idEmpresa)
                    VALUES (@Nombre, NULLIF(@Descripcion, ''), 1, @UsuarioEmpresa, GETDATE(), @Empresa);
                    SET @IdPerfil = CONVERT(int, SCOPE_IDENTITY());
                END
                ELSE
                BEGIN
                    UPDATE dbo.vt_lab_perfiles SET nombre = @Nombre, descripcion = NULLIF(@Descripcion, '')
                    WHERE id = @IdPerfil AND idEmpresa = @Empresa;
                    DELETE FROM dbo.vt_lab_perfil_detalle WHERE id_perfil = @IdPerfil AND idEmpresa = @Empresa;
                END;

                INSERT dbo.vt_lab_perfil_detalle (id_perfil, codigo_prod, idEmpresa)
                SELECT @IdPerfil, c.value, @Empresa FROM OPENJSON(@Codigos) c;

                COMMIT TRANSACTION;
                SELECT @IdPerfil;
                """, new
            {
                IdPerfil = idPerfil, Nombre = nom, Descripcion = desc, UsuarioEmpresa = idUsuario,
                Codigos = System.Text.Json.JsonSerializer.Serialize(codigos),
                Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session)
            });

            if (idFinal <= 0)
            {
                return (false, idFinal switch
                {
                    -1 => $"Ya existe un perfil de laboratorio con el nombre «{nom}».",
                    -2 => "Selecciona pruebas activas del catálogo de tu empresa.",
                    _ => "El perfil de laboratorio no está disponible para tu empresa."
                }, 0);
            }

            await _db.RegistrarBitacoraAsync($"Perfil de laboratorio «{nom}» guardado ({codigos.Count} pruebas)", idUsuario);
            return (true, $"Perfil de laboratorio «{nom}» guardado ({codigos.Count} exámenes).", idFinal);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar combo de laboratorio '{Nombre}'.", nom);
            return (false, "No se pudo guardar el perfil de laboratorio.", 0);
        }
    }

    public async Task<bool> EliminarPerfilLaboratorioAsync(int idPerfil)
    {
        if (!_session.IsAuthenticated || idPerfil <= 0) return false;
        await AsegurarTablasPerfilesLaboratorioAsync();
        return await _db.ExecuteAsync($"""
            UPDATE dbo.vt_lab_perfiles SET activo = 0 WHERE id = @Id AND activo = 1
              AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa});
            """, new { Id = idPerfil, UsuarioEmpresa = _session.IdUser }) > 0;
    }
}
