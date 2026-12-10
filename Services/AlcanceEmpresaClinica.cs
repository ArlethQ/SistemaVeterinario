using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

internal static class AlcanceEmpresaClinica
{
    internal const int EmpresaHistorica = 1_000_001;

    internal static string FiltroCatalogo(string referencia, string empresa, string? predeterminado = null, bool tieneEmpresa = true)
    {
        var alcanceBase = predeterminado is null
            ? $"{empresa} = {EmpresaHistorica}"
            : $"({empresa} = {EmpresaHistorica} OR {predeterminado})";
        return tieneEmpresa
            ? $"({referencia}.idEmpresa = {empresa} OR ({referencia}.idEmpresa IS NULL AND {alcanceBase}))"
            : alcanceBase;
    }

    internal static async Task<string> FiltroCatalogoAsync(ISqlDataService db, string tabla, string referencia, string? predeterminado = null)
    {
        var tieneEmpresa = await db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN COL_LENGTH(@Tabla, 'idEmpresa') IS NULL THEN 0 ELSE 1 END",
            new { Tabla = "dbo." + tabla }) == 1;
        return FiltroCatalogo(referencia, "@Empresa", predeterminado, tieneEmpresa);
    }

    internal static string SeleccionarEspecialidadCirugia(string idMedico) => $"""
        SELECT TOP (1) @IdEsp = e.es_id,
            @Prefijo = CASE WHEN opcion.Prioridad < 2 THEN ISNULL(NULLIF(RTRIM(e.es_codigo), ''), 'CIR') ELSE 'CIR' END
        FROM dbo.vt_especialidades e
        LEFT JOIN dbo.vt_usuarios medico ON medico.user_numero = {idMedico} AND medico.idEmpresa = @EmpresaCirugia
        CROSS APPLY (VALUES (CASE
            WHEN UPPER(RTRIM(e.es_codigo)) = 'CIR' THEN 0
            WHEN UPPER(e.es_descripcion) LIKE '%CIRUG%' THEN 1
            WHEN e.es_id = medico.user_esp_numero THEN 2
            WHEN e.es_id = 1 THEN 3
        END)) opcion(Prioridad)
        WHERE opcion.Prioridad IS NOT NULL AND ISNULL(e.es_estado, 'A') = 'A'
          AND {FiltroCatalogo("e", "@EmpresaCirugia", AdministracionClinicaService.FiltroPredeterminado("especialidades", "e.es_id"))}
        ORDER BY CASE WHEN opcion.Prioridad < 2 AND e.idEmpresa = @EmpresaCirugia THEN 0 ELSE 1 END,
                 opcion.Prioridad, e.es_id;
        """;

    internal const string Empresa = """
        SELECT actor.idEmpresa
        FROM dbo.vt_usuarioContexto actor
        INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = actor.idEmpresa AND empresa.estado = 1
        WHERE actor.user_numero = @UsuarioEmpresa AND actor.user_estado = 'A'
        """;

    internal const string EmpresaBitacora = "v.idEmpresa IN (" + Empresa + ")";

    internal const string EmpresaBitacoraAdministrador = "v.idEmpresa IN (" + Empresa +
        " AND actor.user_tipouser_numero = 1)";

    internal const string PlantillaVisible = """
        EXISTS (
            SELECT 1 FROM (
        """ + Empresa + """
            ) alcance(idEmpresa)
            WHERE f.idEmpresa = alcance.idEmpresa
               OR (f.idEmpresa IS NULL AND
                   (alcance.idEmpresa = 1000001 OR ISNULL(f.form_es_sistema, CASE WHEN f.form_id <= 8 THEN 1 ELSE 0 END) = 1))
        )
        """;

    // @UsuarioEmpresa se obtiene de la sesión autenticada, nunca de la pantalla.
    internal const string Localidades = """
        SELECT l.loc_id
        FROM dbo.vt_localidades l
        INNER JOIN dbo.vt_usuarioContexto u ON u.idEmpresa = l.idEmpresa
        WHERE u.user_numero = @UsuarioEmpresa AND u.user_estado = 'A'
          AND ISNULL(l.loc_estado, 'A') = 'A' AND
        """ + " " + AuthService.AlcanceLocalidadUsuario;

    internal const string Pacientes = """
        SELECT p.mas_nhcl
        FROM dbo.vt_pacientes p
        INNER JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
        INNER JOIN dbo.vt_usuarioContexto actor ON actor.user_numero = @UsuarioEmpresa AND actor.user_estado = 'A'
        INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = actor.idEmpresa AND empresa.estado = 1
        WHERE (p.idEmpresa IS NULL OR p.idEmpresa = empresa.idEmpresa)
          AND (c.idEmpresa = empresa.idEmpresa
               OR (c.idEmpresa IS NULL AND actor.user_tipouser_numero = 1
                   AND LOWER(RTRIM(actor.user_login)) = 'admin'))
        """;

    internal static async Task<bool> PuedeConsultarPacienteAsync(
        ISqlDataService db, SessionStateService sesion, int nhcl, int? idCliente = null)
        => sesion.IsAuthenticated && nhcl > 0 &&
            await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.vt_pacientes WHERE mas_nhcl = @Nhcl AND mas_nhcl IN (" + Pacientes +
                ") AND (@IdCliente IS NULL OR mas_idcliente = @IdCliente)",
                new { Nhcl = nhcl, IdCliente = idCliente, UsuarioEmpresa = sesion.IdUser }) > 0;

    internal const string Ordenes = """
        SELECT orden.ordenAten_id
        FROM dbo.vt_ordenAtencion orden
        INNER JOIN dbo.vt_localidades sedeOrden ON sedeOrden.loc_id = orden.ordenAten_idlocalidad
            AND (orden.idEmpresa IS NULL OR orden.idEmpresa = sedeOrden.idEmpresa)
        WHERE orden.ordenAten_idlocalidad IN (
        """ + Localidades + ")";

    internal const string Pisos = """
        SELECT p.piso_id FROM dbo.vt_pisos p
        JOIN dbo.vt_localidades l ON l.loc_id = p.piso_localidad AND l.idEmpresa = p.idEmpresa
        WHERE p.piso_localidad IN (
        """ + Localidades + ")";

    internal const string Consultorios = """
        SELECT c.cons_id FROM dbo.vt_consultorios c
        JOIN dbo.vt_pisos p ON p.piso_id = c.cons_piso AND p.idEmpresa = c.idEmpresa
        WHERE p.piso_id IN (
        """ + Pisos + ")";

    internal const string Jaulas = """
        SELECT j.jau_id FROM dbo.vt_jaulas j
        JOIN dbo.vt_pisos p ON p.piso_id = j.jau_piso AND p.piso_localidad = j.jau_localidad AND p.idEmpresa = j.idEmpresa
        JOIN dbo.vt_consultorios c ON c.cons_id = j.jau_consultorio AND c.cons_piso = p.piso_id AND c.idEmpresa = j.idEmpresa
        WHERE p.piso_id IN (
        """ + Pisos + ")";

    internal static async Task ExigirOrdenAsync(ISqlDataService db, SessionStateService sesion, int idOrden, int? nhcl = null)
    {
        if (!sesion.IsAuthenticated || idOrden <= 0 ||
            await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @Id AND ordenAten_id IN (" + Ordenes +
                ") AND (@Nhcl IS NULL OR ordenAten_nhcl = @Nhcl)",
                new { Id = idOrden, Nhcl = nhcl, UsuarioEmpresa = sesion.IdUser }) == 0)
            throw new UnauthorizedAccessException("La orden no está disponible para la empresa de la sesión.");
    }
}
