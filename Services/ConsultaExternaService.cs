using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public interface IConsultaExternaService
{
    // 1. Ficha MÃ©dica / Historia ClÃ­nica SOAP (vt_fichamedica)
    Task<FichaMedicaCompletaDto> ObtenerFichaMedicaAsync(int idOrden, int nhcl, bool historica = false);
    Task<List<string>> ObtenerTiposConsultaCatalogoAsync(int idLocalidad = 0);
    Task<bool> GuardarFichaMedicaAsync(FichaMedicaCompletaDto dto, int idUsuario, bool triaje = false, bool editarTriaje = false, bool cerrarOrden = true);

    Task<List<TriajeHistorialDto>> ObtenerHistorialTriajeAsync(int nhcl);

    // 2. DiagnÃ³sticos CIE-10 (vt_diagnosticos + vt_cie10)
    Task<List<CatalogoCie10ItemDto>> BuscarCatalogoCie10Async(string filtro);
    Task<List<DiagnosticoCie10Dto>> ObtenerDiagnosticosOrdenAsync(int idOrden);
    Task<bool> AgregarDiagnosticoOrdenAsync(DiagnosticoCie10Dto diag);
    Task<bool> EliminarDiagnosticoOrdenAsync(int sec);

    // 3. Antecedentes y Vacunas (vt_antecedentes + vt_vacunas)
    Task<List<AntecedenteClinicoDto>> ObtenerAntecedentesPacienteAsync(int nhcl);
    Task<bool> AgregarAntecedenteAsync(AntecedenteClinicoDto dto, int idUsuario, int idCliente);
    Task<List<VacunaPacienteDto>> ObtenerVacunasPacienteAsync(int nhcl);
    Task<List<CatalogoItemGenericoDto>> ObtenerCatalogoVacunasAsync(int? idLocalidad = null);
    Task<List<CatalogoItemGenericoDto>> ObtenerCatalogoVacunasPorTipoAsync(string tipoProcedimiento, int? idLocalidad = null);
    Task<bool> AgregarVacunaAsync(VacunaPacienteDto dto, int idUsuario, int idCliente);
    Task<bool> EliminarVacunaAsync(int vacunaId, int idUsuario);

    // 4. EvoluciÃ³n MÃ©dica y Ã“rdenes Asociadas (vt_EvolucionMedico + vt_labOrdenes + vt_rxOrdenes)
    Task<List<EvolucionMedicaDto>> ObtenerEvolucionesPacienteAsync(int nhcl, int? idOrdenFiltro = null);
    Task<int> GuardarEvolucionMedicaAsync(EvolucionMedicaDto dto, int idUsuario);
    Task<bool> EliminarEvolucionMedicaAsync(int idEvolucion);
    Task<List<OrdenExamenEvolucionDto>> ObtenerOrdenesExamenAsync(int idOrden, int? idEvolucion = null);
    Task<bool> AgregarOrdenExamenAsync(OrdenExamenEvolucionDto orden);
    Task<bool> EliminarOrdenExamenAsync(int sec, string tipoCategoria);
    Task<List<OrdenCirugiaItemDto>> ObtenerCatalogoCirugiasAsync(string filtro = "");
    Task<List<OrdenCirugiaItemDto>> ObtenerOrdenesCirugiaAsync(int idOrden, int nhcl);
    Task<List<OrdenCirugiaItemDto>> ObtenerOrdenesCirugiaPendientesAsync(int? nhcl = null);
    Task<bool> AgregarOrdenCirugiaAsync(OrdenCirugiaItemDto item, int idUsuario, int idLocalidad);
    Task<bool> EliminarOrdenCirugiaAsync(int sec);

    // 5. Recetario MÃ©dico e Indicaciones Generales (vt_medicinas + vt_IndicacionesGenerales)
    Task<List<RecetaMedicamentoItemDto>> ObtenerRecetaOrdenAsync(int idOrden);
    Task<List<RecetaMedicamentoItemDto>> ObtenerRecetaPendienteOrdenAsync(int idOrden);
    Task<List<RecetaMedicamentoItemDto>> ObtenerMedicinasUltimaEvolucionAsync(int nhcl, int idOrdenActual = 0);
    Task<(bool Exito, string Mensaje, int Confirmados)> ConfirmarMedicinasEvolucionAsync(
        int idEvolucion, int idOrden, int nhcl, IReadOnlyCollection<RecetaMedicamentoItemDto> medicinas, int idUsuario, int idLocalidad, bool liberarReservasPrevias = false);
    Task<List<AdvertenciaMedicamentoDto>> ObtenerAdvertenciasMedicamentoAsync(int nhcl);
    Task<bool> RegistrarAdvertenciaMedicamentoAsync(int nhcl, int orden, int sec, string motivo, DateTime inicio, DateTime? fin, int usuario);
    Task<string> ObtenerIndicacionesGeneralesAsync(int idOrden);
    Task<bool> AgregarMedicamentoRecetaAsync(RecetaMedicamentoItemDto item, int idUsuario, int idLocalidad);
    Task<List<RecetaMedicamentoItemDto>> ObtenerAplicadosConsultaOrdenAsync(int idOrden);
    Task<(bool Exito, string Mensaje)> AgregarAplicadoConsultaAsync(RecetaMedicamentoItemDto item, int idUsuario, int idLocalidad);
    Task<(bool Exito, string Mensaje)> EliminarAplicadoConsultaAsync(int sec, int idOrden, int idUsuario, int idLocalidad);
    Task<(bool Exito, string Mensaje, int Descargados)> ConfirmarAplicadosConsultaAsync(int idOrden, int idUsuario, int idLocalidad);
    Task<bool> EliminarMedicamentoRecetaAsync(int sec);
    Task<bool> GuardarIndicacionesGeneralesAsync(int idOrden, int nhcl, string indicaciones);
    Task<List<RecetaResumenListadoDto>> BuscarRecetasPorFechasAsync(DateTime desde, DateTime hasta, int? nhcl = null);
    Task<RecetaExternaCabeceraDto?> ObtenerRecetaExternaAsync(int idFicha);
    Task<(bool Ok, int IdFicha, string? Mensaje)> GuardarCabeceraRecetaExternaAsync(RecetaExternaCabeceraDto dto, int idUsuario);
    Task<List<DiagnosticoCie10Dto>> ObtenerDiagnosticosRecetaExternaAsync(int idFicha);
    Task<(bool Ok, string? Mensaje)> AgregarDiagnosticoRecetaExternaAsync(int idFicha, DiagnosticoCie10Dto dto, string serial);
    Task<bool> EliminarDiagnosticoRecetaExternaAsync(int sec);
    Task<List<RecetaMedicamentoItemDto>> ObtenerMedicamentosRecetaExternaAsync(int idFicha);
    Task<(bool Ok, string? Mensaje)> AgregarMedicamentoRecetaExternaAsync(int idFicha, RecetaMedicamentoItemDto item, string serial);
    Task<bool> EliminarMedicamentoRecetaExternaAsync(int sec);

    // 6. Autorizaciones / Consentimientos y Alta MÃ©dica (vt_autorizaciones + vt_formatos + qvt_formulario_alta)
    Task<List<FormatoPlantillaDto>> ObtenerPlantillasFormatosAsync(string? tipo = null);
    Task<FormatoPlantillaDto?> ObtenerPlantillaHospitalizacionDefaultAsync();
    Task<FormatoPlantillaDto?> ObtenerPlantillaPorTipoONombreAsync(string tipo, string? nombreContiene = null);
    Task<Dictionary<string, string>> ObtenerCamposDocumentoAsync(int nhcl);
    Task<string> ProcesarPlantillaConDatosPacienteAsync(int formId, int nhcl, bool conservarCampos = false);
    Task<int> GuardarPlantillaFormatoAsync(int formId, string nombre, string html);
    Task<(bool Ok, string? Mensaje)> EliminarPlantillaFormatoAsync(int formId);
    Task<List<AutorizacionClinicaDto>> ObtenerAutorizacionesPacienteAsync(int nhcl);
    Task<bool> GuardarAutorizacionAsync(AutorizacionClinicaDto dto);
    Task<bool> ActualizarDetalleAutorizacionAsync(int autorizacionId, string documento, string detalleHtml);
    Task<bool> ActualizarArchivoAutorizacionAsync(int autorizacionId, string? archivoUrl, string? archivoNombre);
    Task<FormularioAltaMedicaDto> ObtenerFormularioAltaAsync(int idOrden, int nhcl);
    Task<bool> GuardarFormularioAltaAsync(FormularioAltaMedicaDto dto, int idUsuario);
    Task<(bool Ok, string Mensaje)> DarDeAltaOrdenAsync(FormularioAltaMedicaDto dto, int idUsuario);

    // 7. ImpresiÃ³n masiva de fichas mÃ©dicas por lotes (vt_imprimirfichas.aspx)
    Task<List<FichaMedicaResumenLoteDto>> ObtenerAtencionesParaImpresionLoteAsync(int nhcl);

    // 8. Apuntes longitudinales a historias clinicas (vt_apuntesahistorias / vt_notas)
    Task<List<PacienteApunteHistoriaDto>> BuscarPacientesParaApuntesAsync(string filtro, string criterio);
    Task<List<ApunteHistoriaClinicaDto>> ObtenerApuntesHistoriaAsync(int nhcl);
    Task<(bool Ok, string? Mensaje)> AgregarApunteHistoriaAsync(ApunteHistoriaClinicaDto dto, int idUsuario);
    Task<(bool Ok, string? Mensaje)> AnularApunteHistoriaAsync(int id, int idUsuario);
}

public class ConsultaExternaService : IConsultaExternaService
{
    private const string FiltroRegistroTriaje = """
        (marca.Fecha IS NOT NULL OR (
            LTRIM(RTRIM(CONVERT(nvarchar(max), f.med_motivo))) = 'Triaje y signos vitales'
            AND EXISTS (
                SELECT 1 FROM vt_usuarios autor
                JOIN vt_tipos_usuarios tipo ON tipo.tipuser_numero = autor.user_tipouser_numero
                WHERE autor.user_numero = f.med_iduser AND (tipo.tipuser_numero = 11 OR UPPER(tipo.tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(tipo.tipuser_descripcion) LIKE '%ENFERMER%')
            )
        ))
        """;

    private const string MarcaRegistroTriaje = """
        OUTER APPLY (
            SELECT TOP (1) v.vit_idFechaMod AS Fecha, v.vit_idUser AS Usuario
            FROM vt_vitacora v
            WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', f.med_orden)
            ORDER BY v.vit_idFechaMod DESC
        ) marca
        """;

    private readonly ISqlDataService _db;
    private readonly SessionStateService _session;
    private readonly ILogger<ConsultaExternaService> _logger;
    private readonly FoliosEmpresaService _folios;

    private int UsuarioFacturacion => 1_000_000 + (_session.Localidad > 0 ? _session.Localidad : 1);

    public ConsultaExternaService(
        ISqlDataService db,
        SessionStateService session,
        ILogger<ConsultaExternaService> logger, FoliosEmpresaService folios)
    {
        _db = db;
        _session = session;
        _logger = logger;
        _folios = folios;
    }

    // ========================================================================
    // 1. FICHA MÃ‰DICA / HISTORIA CLÃNICA SOAP (Reemplaza vt_hisDatMedicos.aspx)
    // ========================================================================
    public async Task<FichaMedicaCompletaDto> ObtenerFichaMedicaAsync(int idOrden, int nhcl, bool historica = false)
    {
        var dto = new FichaMedicaCompletaDto { MedOrden = idOrden, MedNhcl = nhcl };
        if (idOrden <= 0) return dto;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl > 0 ? nhcl : null);

        try
        {
            const string sql = @"
                SELECT TOP 1
                    sec AS Sec,
                    ISNULL(med_orden, @IdOrden) AS MedOrden,
                    ISNULL(med_nhcl, @Nhcl) AS MedNhcl,
                    ISNULL(med_iduser, 0) AS MedIdUser,
                    ISNULL(med_cliente, 0) AS MedCliente,
                    ISNULL(med_especialidad, 1) AS MedEspecialidad,
                    ISNULL(med_edadanios, 0) AS MedEdadAnios,
                    ISNULL(med_edadmeses, 0) AS MedEdadMeses,
                    ISNULL(med_localidad, 1) AS MedLocalidad,
                    ISNULL(med_fecha, GETDATE()) AS MedFecha,
                    ISNULL(med_tipo, 'HDEV') AS MedTipo,
                    ISNULL(med_especie, '') AS MedEspecie,
                    ISNULL(med_tipoconsulta, '') AS MedTipoConsulta,
                    ISNULL(med_motivo, '') AS MedMotivo,
                    ISNULL(med_anamnesis, '') AS MedAnamnesis,
                    ISNULL(med_antecedente, '') AS MedAntecedente,
                    ISNULL(med_objetivo, '') AS MedObjetivo,
                    ISNULL(med_analisis, '') AS MedAnalisis,
                    ISNULL(med_plan, '') AS MedPlan,
                    ISNULL(tratamiento, '') AS Tratamiento,
                    ISNULL(observacionesyrecomendaciones, '') AS ObservacionesYRecomendaciones,
                    ISNULL(med_apuntes, '') AS MedApuntes,
                    ISNULL(peso, 0) AS Peso,
                    ISNULL(temperatura, 38.5) AS Temperatura,
                    ISNULL(frecuenciacardiaca, 90) AS FrecuenciaCardiaca,
                    ISNULL(frecuenciarespiratoria, 24) AS FrecuenciaRespiratoria,
                    ISNULL(mucosas, 'Rosadas') AS Mucosas,
                    ISNULL(tiempollenadocapilar, 2) AS TiempoLlenadoCapilar,
                    ISNULL(deshidratacion, 0) AS Deshidratacion,
                    ISNULL(reflejotusigeno, 'Negativo') AS ReflejoTusigeno,
                    ISNULL(auscultacion, '') AS Auscultacion,
                    ISNULL(palpaciontiroides, '') AS PalpacionTiroides,
                    ISNULL(indicecondicioncorporal, 5) AS IndiceCondicionCorporal,
                    ISNULL(cp, 'Normal') AS Cp,
                    ISNULL(linfonodos, '') AS Linfonodos,
                    ISNULL(palpacionabdominal, '') AS PalpacionAbdominal,
                    ISNULL(pielyanexos, '') AS PielYAnexos,
                    ISNULL(cavidadoral, '') AS CavidadOral,
                    ISNULL(otros, '') AS Otros,
                    ISNULL(temperamento, 'TRANQUILO') AS Temperamento,
                    ISNULL(pronosticotueri, 'Bueno') AS MedPronostico,
                    TRY_CONVERT(DATETIME, contmtiempo) AS MedFechaControl,
                    ISNULL(med_pregunta, 'N') AS RequiereCirugia,
                    CAST(ISNULL(med_requiereHospitalizacion, 0) AS BIT) AS RequiereHospitalizacion,
                    ISNULL(estadoparte, 'PENDIENTE') AS EstadoParte,
                    RTRIM(ISNULL(u.user_nombre, '')) AS UserNombre,
                    RTRIM(ISNULL(u.user_nombre, '')) AS NombreMedico,
                    RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad
                FROM vt_fichamedica
                LEFT JOIN vt_usuarios u ON u.user_numero = med_iduser
                LEFT JOIN vt_especialidades e ON e.es_id = med_especialidad
                WHERE med_orden = @IdOrden AND (@Nhcl <= 0 OR med_nhcl = @Nhcl
                    OR (@Historica = 0 AND ISNULL(med_nhcl, 0) = 0))
                ORDER BY sec DESC";

            var existente = await _db.QueryFirstOrDefaultAsync<FichaMedicaCompletaDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl, Historica = historica });
            if (existente != null)
            {
                dto = existente;
            }

            if (historica) return dto;

            // Cargar triaje de temperamento, castrado, origen y antecedentes/observaciones desde vt_pacientes
            var pac = await _db.QueryFirstOrDefaultAsync<dynamic>(
                "SELECT mas_colortriaje, mas_castrado, mas_origen, mas_observacion FROM vt_pacientes WHERE mas_nhcl = @Nhcl", new { Nhcl = nhcl });
            if (pac != null)
            {
                string colStr = pac.mas_colortriaje?.ToString()?.Trim() ?? "green";
                string castradoRaw = (pac.mas_castrado?.ToString() ?? "N").Trim().ToUpperInvariant();
                dto.Esterilizado = (castradoRaw == "S" || castradoRaw == "SI" || castradoRaw == "SÃ" || castradoRaw == "1" || castradoRaw == "TRUE")
                    ? "S"
                    : "N";

                string origenRaw = (pac.mas_origen?.ToString() ?? "M").Trim().ToUpperInvariant();
                dto.MedTipo = origenRaw == "T" ? "TUERI" : "HDEV";

                dto.ColorTriaje = colStr;
                if (string.IsNullOrWhiteSpace(dto.MedAntecedente))
                {
                    dto.MedAntecedente = pac.mas_observacion?.ToString() ?? string.Empty;
                }

                // Si no hay temperamento en vt_fichamedica o estÃ¡ en blanco/tranquilo, sincronizar con el semÃ¡foro de vt_pacientes
                if (string.IsNullOrWhiteSpace(dto.Temperamento) || dto.Temperamento == "TRANQUILO")
                {
                    if (colStr.Equals("red", StringComparison.OrdinalIgnoreCase) || colStr.Contains("rojo"))
                        dto.Temperamento = "AGRESIVO";
                    else if (colStr.Equals("yellow", StringComparison.OrdinalIgnoreCase) || colStr.Contains("amarill"))
                        dto.Temperamento = "A LA DEFENSIVA";
                    else if (colStr.Equals("green", StringComparison.OrdinalIgnoreCase) || colStr.Contains("verd"))
                        dto.Temperamento = "TRANQUILO";
                }
            }

            // Si la consulta actual no tiene examen fÃ­sico guardado aÃºn (consulta nueva o en blanco),
            // verificar si el paciente ya tuvo una consulta registrada el MISMO DÃA para precargar
            // el examen fÃ­sico, constantes y temperamento.
            bool sinExamenFisico = existente == null || (existente.Peso <= 0 && string.IsNullOrWhiteSpace(existente.MedMotivo) && string.IsNullOrWhiteSpace(existente.MedObjetivo));

            if (!historica && nhcl > 0 && sinExamenFisico)
            {
                const string sqlMismoDia = $@"
                    SELECT TOP 1
                        ISNULL(f.med_tipo, 'HDEV') AS MedTipo,
                        ISNULL(f.peso, 0) AS Peso,
                        ISNULL(f.temperatura, 38.5) AS Temperatura,
                        ISNULL(f.frecuenciacardiaca, 90) AS FrecuenciaCardiaca,
                        ISNULL(f.frecuenciarespiratoria, 24) AS FrecuenciaRespiratoria,
                        ISNULL(f.mucosas, 'Rosadas y hÃºmedas') AS Mucosas,
                        ISNULL(f.tiempollenadocapilar, 2) AS TiempoLlenadoCapilar,
                        ISNULL(f.deshidratacion, 0) AS Deshidratacion,
                        ISNULL(f.reflejotusigeno, 'Negativo') AS ReflejoTusigeno,
                        ISNULL(f.auscultacion, 'Normal sin soplos ni ruidos agregados') AS Auscultacion,
                        ISNULL(f.palpaciontiroides, 'Sin alteraciones') AS PalpacionTiroides,
                        ISNULL(f.indicecondicioncorporal, 5) AS IndiceCondicionCorporal,
                        ISNULL(f.cp, 'Normal') AS Cp,
                        ISNULL(f.linfonodos, 'Normales / SimÃ©tricos') AS Linfonodos,
                        ISNULL(f.palpacionabdominal, 'Blando, no doloroso') AS PalpacionAbdominal,
                        ISNULL(f.pielyanexos, 'Ãntegra, pelaje normal') AS PielYAnexos,
                        ISNULL(f.cavidadoral, 'Sin alteraciones') AS CavidadOral,
                        ISNULL(f.otros, '') AS Otros,
                        ISNULL(f.temperamento, 'TRANQUILO') AS Temperamento,
                        ISNULL(f.med_apuntes, '') AS MedApuntes
                    FROM vt_fichamedica f
                    LEFT JOIN vt_ordenAtencion o ON o.ordenAten_id = f.med_orden
                    WHERE f.med_nhcl = @Nhcl
                      AND f.med_orden IN ({AlcanceEmpresaClinica.Ordenes})
                      AND f.med_orden <> @IdOrden
                      AND (
                          CONVERT(date, f.med_fecha) = @Hoy
                          OR CONVERT(date, f.med_fecha) = CONVERT(date, GETDATE())
                          OR CONVERT(date, o.ordenAten_fecha) = @Hoy
                          OR CONVERT(date, o.ordenAten_fecha) = CONVERT(date, GETDATE())
                      )
                      AND (ISNULL(f.peso, 0) > 0 OR ISNULL(f.temperamento, '') <> '' OR ISNULL(f.auscultacion, '') <> '' OR ISNULL(f.palpacionabdominal, '') <> '' OR ISNULL(f.med_apuntes, '') <> '')
                    ORDER BY f.sec DESC";

                var previaMismoDia = await _db.QueryFirstOrDefaultAsync<dynamic>(sqlMismoDia, new { IdOrden = idOrden, Nhcl = nhcl, Hoy = DateTime.Today, UsuarioEmpresa = _session.IdUser });
                if (previaMismoDia != null)
                {
                    dto.Peso = Convert.ToDecimal(previaMismoDia.Peso ?? 0);
                    dto.Temperatura = Convert.ToDecimal(previaMismoDia.Temperatura ?? 38.5m);
                    dto.FrecuenciaCardiaca = Convert.ToDecimal(previaMismoDia.FrecuenciaCardiaca ?? 90);
                    dto.FrecuenciaRespiratoria = Convert.ToDecimal(previaMismoDia.FrecuenciaRespiratoria ?? 24);
                    dto.Mucosas = previaMismoDia.Mucosas?.ToString() ?? dto.Mucosas;
                    dto.TiempoLlenadoCapilar = Convert.ToInt32(previaMismoDia.TiempoLlenadoCapilar ?? 2);
                    dto.Deshidratacion = Convert.ToInt32(previaMismoDia.Deshidratacion ?? 0);
                    dto.ReflejoTusigeno = previaMismoDia.ReflejoTusigeno?.ToString() ?? dto.ReflejoTusigeno;
                    dto.Auscultacion = previaMismoDia.Auscultacion?.ToString() ?? dto.Auscultacion;
                    dto.PalpacionTiroides = previaMismoDia.PalpacionTiroides?.ToString() ?? dto.PalpacionTiroides;
                    dto.IndiceCondicionCorporal = Convert.ToInt32(previaMismoDia.IndiceCondicionCorporal ?? 5);
                    dto.Cp = previaMismoDia.Cp?.ToString() ?? dto.Cp;
                    dto.Linfonodos = previaMismoDia.Linfonodos?.ToString() ?? dto.Linfonodos;
                    dto.PalpacionAbdominal = previaMismoDia.PalpacionAbdominal?.ToString() ?? dto.PalpacionAbdominal;
                    dto.PielYAnexos = previaMismoDia.PielYAnexos?.ToString() ?? dto.PielYAnexos;
                    dto.CavidadOral = previaMismoDia.CavidadOral?.ToString() ?? dto.CavidadOral;
                    dto.Otros = previaMismoDia.Otros?.ToString() ?? dto.Otros;
                    dto.Temperamento = previaMismoDia.Temperamento?.ToString() ?? dto.Temperamento;
                    dto.MedApuntes = previaMismoDia.MedApuntes?.ToString() ?? dto.MedApuntes;
                    dto.EsExamenFisicoPrecargadoDelDia = true;

                    if (dto.Temperamento == "AGRESIVO")
                        dto.ColorTriaje = "imagenes/temperamento/rojo.png";
                    else if (dto.Temperamento == "A LA DEFENSIVA")
                        dto.ColorTriaje = "imagenes/temperamento/amarillo.png";
                    else if (dto.Temperamento == "NERVIOSO")
                        dto.ColorTriaje = "imagenes/temperamento/verde.png";
                    else
                        dto.ColorTriaje = "imagenes/temperamento/blanco.png";
                }

                // Precargar el último peso conocido (comparando Peluquería, ficha médica y vt_pacientes.tue_peso)
                if (dto.Peso <= 0)
                {
                    var tieneTablaPel = await _db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_orden', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;
                    var pesoSql = tieneTablaPel
                        ? $"""
                            DECLARE @PesoPel DECIMAL(10,2) = NULL, @FecPel DATETIME2 = NULL, @TempPel DECIMAL(5,2) = NULL, @TempePel VARCHAR(30) = NULL;
                            DECLARE @PesoMed DECIMAL(10,2) = NULL, @FecMed DATETIME2 = NULL;
                            DECLARE @PesoPac DECIMAL(10,2) = NULL;

                            SELECT TOP (1) @PesoPel = CASE WHEN ISNULL(po.Peso, 0) > 0 THEN po.Peso ELSE NULL END,
                                           @FecPel = po.FechaActualizacion,
                                           @TempPel = CASE WHEN CAST(po.FechaActualizacion AS date) = @Hoy AND ISNULL(po.Temperatura, 0) > 0 THEN po.Temperatura ELSE NULL END,
                                           @TempePel = CASE WHEN CAST(po.FechaActualizacion AS date) = @Hoy THEN NULLIF(RTRIM(po.Temperamento), '') ELSE NULL END
                            FROM dbo.vt_peluqueria_orden po WITH (NOLOCK)
                            WHERE po.Nhcl = @Nhcl AND po.IdEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                              AND po.Estado <> 'CANCELADO' AND (ISNULL(po.Peso, 0) > 0 OR CAST(po.FechaActualizacion AS date) = @Hoy)
                            ORDER BY po.FechaActualizacion DESC, po.IdOrden DESC;

                            SELECT TOP (1) @PesoMed = TRY_CONVERT(decimal(10,2), f.peso), @FecMed = f.med_fecha
                            FROM dbo.vt_fichamedica f WITH (NOLOCK)
                            WHERE f.med_nhcl = @Nhcl AND f.med_orden IN ({AlcanceEmpresaClinica.Ordenes})
                              AND TRY_CONVERT(decimal(10,2), f.peso) > 0
                            ORDER BY f.med_fecha DESC, f.sec DESC;

                            SELECT TOP (1) @PesoPac = CASE WHEN TRY_CONVERT(decimal(10,2), tue_peso) > 0 THEN TRY_CONVERT(decimal(10,2), tue_peso) ELSE NULL END
                            FROM dbo.vt_pacientes WITH (NOLOCK)
                            WHERE mas_nhcl = @Nhcl;

                            SELECT
                                CASE
                                    WHEN @PesoPel IS NOT NULL AND (@PesoMed IS NULL OR @FecPel >= @FecMed) THEN @PesoPel
                                    WHEN @PesoMed IS NOT NULL THEN @PesoMed
                                    ELSE ISNULL(@PesoPac, 0)
                                END AS Peso,
                                @TempPel AS TemperaturaHoy,
                                @TempePel AS TemperamentoHoy;
                            """
                        : $"""
                            DECLARE @PesoMed DECIMAL(10,2) = NULL;
                            DECLARE @PesoPac DECIMAL(10,2) = NULL;
                            SELECT TOP (1) @PesoMed = TRY_CONVERT(decimal(10,2), f.peso)
                            FROM dbo.vt_fichamedica f WITH (NOLOCK)
                            WHERE f.med_nhcl = @Nhcl AND f.med_orden IN ({AlcanceEmpresaClinica.Ordenes})
                              AND TRY_CONVERT(decimal(10,2), f.peso) > 0
                            ORDER BY f.med_fecha DESC, f.sec DESC;
                            SELECT TOP (1) @PesoPac = CASE WHEN TRY_CONVERT(decimal(10,2), tue_peso) > 0 THEN TRY_CONVERT(decimal(10,2), tue_peso) ELSE NULL END
                            FROM dbo.vt_pacientes WITH (NOLOCK)
                            WHERE mas_nhcl = @Nhcl;
                            SELECT COALESCE(@PesoMed, @PesoPac, 0) AS Peso, CAST(NULL AS decimal(5,2)) AS TemperaturaHoy, CAST(NULL AS varchar(30)) AS TemperamentoHoy;
                            """;

                    var refPeso = await _db.QueryFirstOrDefaultAsync<(decimal Peso, decimal? TemperaturaHoy, string? TemperamentoHoy)?>(
                        pesoSql, new { Nhcl = nhcl, Hoy = DateTime.UtcNow.AddHours(-5).Date, UsuarioEmpresa = _session.IdUser });
                    if (refPeso is { } rp)
                    {
                        if (rp.Peso > 0) dto.Peso = rp.Peso;
                        if (previaMismoDia == null && rp.TemperaturaHoy is > 0)
                            dto.Temperatura = rp.TemperaturaHoy.Value;
                        if (previaMismoDia == null && !string.IsNullOrWhiteSpace(rp.TemperamentoHoy) &&
                            (string.IsNullOrWhiteSpace(dto.Temperamento) || dto.Temperamento == "TRANQUILO"))
                        {
                            var tUp = rp.TemperamentoHoy.ToUpperInvariant();
                            dto.Temperamento = tUp switch
                            {
                                var t when t.Contains("AGRESIV") => "AGRESIVO",
                                var t when t.Contains("DEFENSIV") => "A LA DEFENSIVA",
                                var t when t.Contains("TIMID") || t.Contains("TÍMID") => "NERVIOSO",
                                _ => "TRANQUILO"
                            };
                            dto.ColorTriaje = dto.Temperamento switch
                            {
                                "AGRESIVO" => "imagenes/temperamento/rojo.png",
                                "A LA DEFENSIVA" => "imagenes/temperamento/amarillo.png",
                                "NERVIOSO" => "imagenes/temperamento/verde.png",
                                _ => "imagenes/temperamento/blanco.png"
                            };
                        }
                    }
                }
            }

            dto.IndicacionesGeneralesReceta = await ObtenerIndicacionesGeneralesAsync(idOrden);

            if (await EsOrdenControlAsync(idOrden))
            {
                dto.MedTipoConsulta = EFactCatalogService.NombreControlRevisionDefault;
            }
            else if (string.IsNullOrWhiteSpace(dto.MedTipoConsulta) ||
                string.Equals(dto.MedTipoConsulta.Trim(), "Consulta Externa", StringComparison.OrdinalIgnoreCase))
            {
                dto.MedTipoConsulta = await ResolverTipoConsultaPredeterminadoOrdenAsync(idOrden);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Aviso al obtener Ficha MÃ©dica para Orden {IdOrden}", idOrden);
        }

        return dto;
    }

    public async Task<List<string>> ObtenerTiposConsultaCatalogoAsync(int idLocalidad = 0)
    {
        int idUsuarioFact = idLocalidad > 0 ? 1_000_000 + idLocalidad : 0;

        const string sqlPorSucursal = @"
            SELECT DISTINCT LTRIM(RTRIM(p.NOMBRE)) AS Nombre
            FROM VeterinariaFacturacion.dbo.PRODUCTO p
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND ISNULL(t.ESTADO, 1) = 1
              AND ISNULL(s.ESTADO, 'A') <> 'I'
              AND p.IDUSUARIO = @IdUsuarioFact AND p.IDUSUARIO IN @Titulares
              AND UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) LIKE 'SERVICIO%'
              AND UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) LIKE 'CONSULTA%'
              AND NULLIF(LTRIM(RTRIM(ISNULL(p.NOMBRE, ''))), '') IS NOT NULL
            ORDER BY LTRIM(RTRIM(p.NOMBRE)) ASC";

        const string sqlGeneral = @"
            SELECT DISTINCT LTRIM(RTRIM(p.NOMBRE)) AS Nombre
            FROM VeterinariaFacturacion.dbo.PRODUCTO p
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s ON s.IDSUBTIPO = p.IDSUBTIPO
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND ISNULL(t.ESTADO, 1) = 1
              AND ISNULL(s.ESTADO, 'A') <> 'I'
              AND p.IDUSUARIO IN @Titulares
              AND UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) LIKE 'SERVICIO%'
              AND UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) LIKE 'CONSULTA%'
              AND NULLIF(LTRIM(RTRIM(ISNULL(p.NOMBRE, ''))), '') IS NOT NULL
            ORDER BY LTRIM(RTRIM(p.NOMBRE)) ASC";

        try
        {
            if (idUsuarioFact > 0)
            {
                var locales = (await _db.QueryAsync<string>(sqlPorSucursal, new { IdUsuarioFact = idUsuarioFact, Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) })).ToList();
                if (locales.Count > 0) return locales;
            }

            return (await _db.QueryAsync<string>(sqlGeneral, new { Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo consultar el catÃ¡logo de consultas desde PRODUCTO.");
            return [];
        }
    }

    private async Task<bool> EsOrdenControlAsync(int idOrden) =>
        idOrden > 0 && await _db.ExecuteScalarAsync<int?>(
            "SELECT ordenAten_tipoConsulta FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden",
            new { IdOrden = idOrden }) == 4;

    private sealed class OrdenTipoConsultaInfo
    {
        public int? TipoConsultaOrden { get; set; }
        public bool EsProcedimiento { get; set; }
        public int IdEspecialidad { get; set; }
        public int IdLocalidad { get; set; }
        public string CodigoEspecialidad { get; set; } = string.Empty;
        public string DescripcionEspecialidad { get; set; } = string.Empty;
    }

    private async Task<string> ResolverTipoConsultaPredeterminadoOrdenAsync(int idOrden)
    {
        OrdenTipoConsultaInfo? ordenInfo = null;
        if (idOrden > 0)
        {
            try
            {
                const string sqlOrden = @"
                    SELECT TOP 1
                        o.ordenAten_tipoConsulta AS TipoConsultaOrden,
                        CAST(ISNULL(o.ordenAten_esProcedimiento, 0) AS bit) AS EsProcedimiento,
                        ISNULL(o.ordenAten_esp_numero, 0) AS IdEspecialidad,
                        ISNULL(o.ordenAten_idlocalidad, 0) AS IdLocalidad,
                        RTRIM(ISNULL(e.es_codigo, '')) AS CodigoEspecialidad,
                        RTRIM(ISNULL(e.es_descripcion, '')) AS DescripcionEspecialidad
                    FROM vt_ordenAtencion o
                    LEFT JOIN vt_especialidades e ON e.es_id = o.ordenAten_esp_numero
                    WHERE o.ordenAten_id = @IdOrden";
                ordenInfo = await _db.QueryFirstOrDefaultAsync<OrdenTipoConsultaInfo>(sqlOrden, new { IdOrden = idOrden });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo consultar el tipo de consulta de la orden {IdOrden}.", idOrden);
            }
        }

        var opciones = await ObtenerTiposConsultaCatalogoAsync(ordenInfo?.IdLocalidad ?? 0);

        if (ordenInfo?.EsProcedimiento == true)
        {
            return opciones.FirstOrDefault(x => string.Equals(x, "PROCEDIMIENTO", StringComparison.OrdinalIgnoreCase))
                ?? "PROCEDIMIENTO";
        }

        bool esEspecialista = false;
        if (ordenInfo != null)
        {
            if (ordenInfo.IdEspecialidad > 0)
            {
                bool esMedGeneral = string.Equals(ordenInfo.CodigoEspecialidad, "MG", StringComparison.OrdinalIgnoreCase)
                    || ordenInfo.DescripcionEspecialidad.Contains("MEDICINA GENERAL", StringComparison.OrdinalIgnoreCase);
                esEspecialista = !esMedGeneral;
            }
            else if (ordenInfo.TipoConsultaOrden == 2)
            {
                esEspecialista = true;
            }
        }

        if (esEspecialista)
        {
            return opciones.FirstOrDefault(x => string.Equals(x, "CONSULTA ESPECIALISTA DE LLAMADA", StringComparison.OrdinalIgnoreCase))
                ?? opciones.FirstOrDefault(x => x.Contains("ESPECIALISTA", StringComparison.OrdinalIgnoreCase))
                ?? "CONSULTA ESPECIALISTA DE LLAMADA";
        }

        return opciones.FirstOrDefault(x => string.Equals(x, "CONSULTA DE PLANTA", StringComparison.OrdinalIgnoreCase))
            ?? opciones.FirstOrDefault(x => x.Contains("PLANTA", StringComparison.OrdinalIgnoreCase) || x.Contains("GENERAL", StringComparison.OrdinalIgnoreCase))
            ?? "CONSULTA DE PLANTA";
    }

    public async Task<List<TriajeHistorialDto>> ObtenerHistorialTriajeAsync(int nhcl)
    {
        var tieneTablaPel = await _db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_orden', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1;

        var unionPel = tieneTablaPel
            ? $"""
              UNION ALL
              SELECT 0 AS Orden, po.FechaActualizacion AS Fecha,
                  CONCAT(ISNULL(NULLIF(RTRIM(up.user_nombre), ''), 'Peluquería'), ' (Peluquería)') AS RegistradoPor,
                  po.Peso AS Peso, po.Temperatura AS Temperatura, CAST(NULL AS int) AS FrecuenciaCardiaca,
                  CAST(0 AS bit) AS PuedeEditar
              FROM dbo.vt_peluqueria_orden po WITH (NOLOCK)
              LEFT JOIN dbo.vt_usuarios up WITH (NOLOCK) ON up.user_numero = COALESCE(po.IdUsuarioInicio, po.IdResponsableAsignado, po.IdUsuarioCreo)
              WHERE po.Nhcl = @Nhcl
                AND po.IdEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                AND po.Estado <> 'CANCELADO'
                AND (ISNULL(po.Peso, 0) > 0 OR ISNULL(po.Temperatura, 0) > 0)
              """
            : string.Empty;

        return (await _db.QueryAsync<TriajeHistorialDto>($"""
            SELECT * FROM (
                SELECT f.med_orden AS Orden, COALESCE(marca.Fecha, f.med_fecha) AS Fecha,
                    RTRIM(ISNULL(u.user_nombre, '')) AS RegistradoPor,
                    f.peso AS Peso, f.temperatura AS Temperatura, f.frecuenciacardiaca AS FrecuenciaCardiaca,
                    CASE WHEN NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(max), f.med_anamnesis))), '') IS NULL
                        AND (@EsAdmin = 1 OR ISNULL(o.ordenAten_estado, 'A') <> 'T')
                        THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS PuedeEditar
                FROM vt_fichamedica f
                LEFT JOIN vt_ordenAtencion o ON o.ordenAten_id = f.med_orden AND o.ordenAten_nhcl = f.med_nhcl
                {MarcaRegistroTriaje}
                LEFT JOIN vt_usuarios u ON u.user_numero = COALESCE(marca.Usuario, f.med_iduser)
                WHERE f.med_nhcl = @Nhcl AND f.med_orden > 0 AND {FiltroRegistroTriaje}
                    AND f.med_orden IN ({AlcanceEmpresaClinica.Ordenes})
                    AND f.sec = (SELECT MAX(actual.sec) FROM vt_fichamedica actual
                        WHERE actual.med_nhcl = f.med_nhcl AND actual.med_orden = f.med_orden)
                {unionPel}
            ) historial
            ORDER BY historial.Fecha DESC, historial.Orden DESC
            """, new { Nhcl = nhcl, EsAdmin = _session.TipoUser == 1, UsuarioEmpresa = _session.IdUser })).ToList();
    }

    public async Task<bool> GuardarFichaMedicaAsync(FichaMedicaCompletaDto dto, int idUsuario, bool triaje = false, bool editarTriaje = false, bool cerrarOrden = true)
    {
        try
        {
            if (!_session.IsAuthenticated || _session.IdUser != idUsuario || (!triaje && _session.TipoUser is not (1 or 2)))
                return false;
            await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.MedOrden, dto.MedNhcl);

            dto.MedIdUser = idUsuario;

            // Asegurar que MedNhcl, MedCliente, MedEspecie y MedTipo esten resueltos desde vt_pacientes
            if (dto.MedNhcl > 0)
            {
                var pacInfo = await _db.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT p.mas_idcliente, e.especie_descripcion AS mas_especie, p.masyear, p.masmeses, p.mas_origen
                    FROM vt_pacientes p
                    LEFT JOIN vt_especie e ON e.especie_id = p.mas_especie
                    WHERE p.mas_nhcl = @Nhcl", new { Nhcl = dto.MedNhcl });

                if (pacInfo != null)
                {
                    if (dto.MedCliente <= 0 && pacInfo.mas_idcliente != null)
                        dto.MedCliente = Convert.ToInt32(pacInfo.mas_idcliente);
                    if (string.IsNullOrEmpty(dto.MedEspecie) && pacInfo.mas_especie != null)
                        dto.MedEspecie = pacInfo.mas_especie.ToString();
                    string origenPac = (pacInfo.mas_origen?.ToString() ?? "M").Trim().ToUpperInvariant();
                    dto.MedTipo = origenPac == "T" ? "TUERI" : "HDEV";
                    string? strYear = pacInfo.masyear?.ToString();
                    if (dto.MedEdadAnios <= 0 && int.TryParse(strYear, out int anios))
                        dto.MedEdadAnios = anios;

                    string? strMeses = pacInfo.masmeses?.ToString();
                    if (dto.MedEdadMeses <= 0 && int.TryParse(strMeses, out int meses))
                        dto.MedEdadMeses = meses;
                }
            }

            if (triaje && string.IsNullOrWhiteSpace(dto.MedMotivo))
            {
                dto.MedMotivo = "Triaje y signos vitales";
            }

            var comandos = new List<(string Sql, object? Parameters)>();
            if (triaje && editarTriaje)
            {
                comandos.Add(($"""
                    IF EXISTS (
                        SELECT 1 FROM vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                        WHERE ordenAten_id = @MedOrden AND ordenAten_nhcl = @MedNhcl AND ordenAten_estado = 'T'
                    ) AND NOT EXISTS (
                        SELECT 1 FROM vt_usuarios
                        WHERE user_numero = @MedIdUser AND user_estado = 'A' AND user_tipouser_numero = 1
                    )
                        THROW 50001, 'La anamnesis finalizada es de solo lectura.', 1;

                    IF NOT EXISTS (
                        SELECT 1 FROM vt_fichamedica f WITH (UPDLOCK, HOLDLOCK)
                        {MarcaRegistroTriaje}
                        WHERE f.sec = @Sec AND f.med_orden = @MedOrden AND f.med_nhcl = @MedNhcl
                            AND {FiltroRegistroTriaje}
                            AND NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(max), f.med_anamnesis))), '') IS NULL
                    ) OR NOT EXISTS (
                        SELECT 1 FROM vt_usuarios u
                        JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                        WHERE u.user_numero = @MedIdUser AND u.user_estado = 'A'
                            AND (t.tipuser_numero IN (1, 2, 11) OR UPPER(t.tipuser_descripcion) LIKE '%AUXILIAR%' OR UPPER(t.tipuser_descripcion) LIKE '%ENFERMER%')
                    )
                        THROW 50001, 'El triaje ya no se puede editar.', 1;
                    """, dto));
            }
            else if (triaje)
            {
                comandos.Add(($@"
                    IF NOT EXISTS (
                        SELECT 1 FROM vt_ordenAtencion o WITH (UPDLOCK, HOLDLOCK)
                        WHERE o.ordenAten_id = @MedOrden AND o.ordenAten_nhcl = @MedNhcl
                          AND (ISNULL(o.ordenAten_estado, 'A') IN ('A', 'E')
                            OR (o.ordenAten_estado = 'T' AND EXISTS (
                                SELECT 1 FROM vt_vitacora v
                                WHERE v.vit_detalle = CONCAT('Ficha MÃ©dica SOAP guardada Orden #', @MedOrden, ' NHCL #', @MedNhcl))))
                          AND EXISTS (
                              SELECT 1 FROM vt_usuarios u
                              JOIN vt_tipos_usuarios t ON t.tipuser_numero = u.user_tipouser_numero
                              WHERE u.user_numero = @MedIdUser AND u.user_estado = 'A'
                                AND {AdmisionFacturacionService.ResponsableTriaje})
                    ) OR EXISTS (
                        SELECT 1 FROM vt_vitacora
                        WHERE vit_detalle = CONCAT('Triaje de ingreso completado Orden #', @MedOrden)
                    )
                        THROW 50001, 'La orden ya no estÃ¡ disponible para triaje.', 1;

                    UPDATE vt_ordenAtencion
                    SET ordenAten_idEnfermero = CASE WHEN EXISTS (SELECT 1 FROM vt_usuarios WHERE user_numero = @MedIdUser AND user_tipouser_numero IN (1, 2)) THEN ordenAten_idEnfermero ELSE @MedIdUser END,
                        ordenAten_estado = CASE WHEN ordenAten_esProcedimiento = 1 OR ordenAten_estado = 'T' THEN 'T' ELSE 'E' END,
                        ordenAten_etapa = CASE WHEN ordenAten_esProcedimiento = 1 THEN 'Procesado' ELSE ordenAten_etapa END,
                        ordenAten_fechaProcesado = CASE WHEN ordenAten_esProcedimiento = 1 THEN DATEADD(hour, -5, SYSUTCDATETIME()) ELSE ordenAten_fechaProcesado END
                    WHERE ordenAten_id = @MedOrden;

                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    VALUES (CONCAT('Triaje de ingreso completado Orden #', @MedOrden),
                        @MedIdUser, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient',
                        (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @MedIdUser),
                        (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @MedOrden));", dto));
            }

            if (!triaje)
            {
                comandos.Add(("""
                    IF NOT EXISTS (
                        SELECT 1 FROM vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                        WHERE ordenAten_id = @MedOrden AND ordenAten_nhcl = @MedNhcl
                          AND (
                              (@EsAdmin = 1 AND ISNULL(ordenAten_estado, 'A') IN ('A', 'E', 'T'))
                              OR (
                                  @EsAdmin = 0
                                  AND ISNULL(ordenAten_estado, 'A') IN ('A', 'E', 'T')
                                  AND ordenAten_idMedico = @IdUsuarioSesion
                                  AND (
                                      ISNULL(ordenAten_estado, 'A') IN ('A', 'E')
                                      OR DATEADD(hour, 24,
                                          COALESCE(ordenAten_fechaProcesado, TRY_CAST(CONCAT(CONVERT(varchar(10), ordenAten_fecha, 23), ' ', NULLIF(RTRIM(ordenAten_hora), '')) AS datetime), CAST(ordenAten_fecha AS datetime))
                                      ) >= GETDATE()
                                  )
                              )
                          )
                    )
                        THROW 50001, 'La orden ya no permite editar la anamnesis (fuera de las 24 horas posteriores al cierre o no asignada al mÃ©dico).', 1;
                    """, new { dto.MedOrden, dto.MedNhcl, EsAdmin = _session.TipoUser == 1 ? 1 : 0, IdUsuarioSesion = _session.IdUser }));
            }

            // En Control / Revisión el tipo lo define la orden: no se cambia desde la ficha.
            if (await EsOrdenControlAsync(dto.MedOrden))
                dto.MedTipoConsulta = EFactCatalogService.NombreControlRevisionDefault;

            var existeSec = await _db.ExecuteScalarAsync<int?>(
                "SELECT TOP 1 sec FROM vt_fichamedica WHERE med_orden = @MedOrden AND med_nhcl = @MedNhcl ORDER BY sec DESC",
                new { dto.MedOrden, dto.MedNhcl });

            if (editarTriaje && (!existeSec.HasValue || existeSec.Value <= 0)) return false;

            if (existeSec.HasValue && existeSec.Value > 0)
            {
                dto.Sec = existeSec.Value;
                const string sqlUpdate = @"
                    UPDATE vt_fichamedica SET
                        med_tipo = @MedTipo,
                        med_tipoconsulta = @MedTipoConsulta,
                        med_motivo = @MedMotivo,
                        med_anamnesis = @MedAnamnesis,
                        med_antecedente = @MedAntecedente,
                        med_objetivo = @MedObjetivo,
                        med_analisis = @MedAnalisis,
                        med_plan = @MedPlan,
                        peso = @Peso,
                        temperatura = @Temperatura,
                        frecuenciacardiaca = @FrecuenciaCardiaca,
                        frecuenciarespiratoria = @FrecuenciaRespiratoria,
                        mucosas = @Mucosas,
                        tiempollenadocapilar = @TiempoLlenadoCapilar,
                        deshidratacion = @Deshidratacion,
                        reflejotusigeno = @ReflejoTusigeno,
                        auscultacion = @Auscultacion,
                        palpaciontiroides = @PalpacionTiroides,
                        indicecondicioncorporal = @IndiceCondicionCorporal,
                        cp = @Cp,
                        linfonodos = @Linfonodos,
                        palpacionabdominal = @PalpacionAbdominal,
                        pielyanexos = @PielYAnexos,
                        cavidadoral = @CavidadOral,
                        otros = @Otros,
                        tratamiento = @Tratamiento,
                        observacionesyrecomendaciones = @ObservacionesYRecomendaciones,
                        med_apuntes = @MedApuntes,
                        temperamento = @Temperamento,
                        pronosticotueri = @MedPronostico,
                        contmtiempo = @MedFechaControlStr,
                        contpsi = @ContpSi,
                        contpno = @ContpNo,
                        med_pregunta = @RequiereCirugia,
                        med_requiereHospitalizacion = @RequiereHospitalizacion,
                        estadoparte = @EstadoParte,
                        med_idmodifica = @MedIdUser,
                        med_fechamodifica = GETDATE()
                    WHERE sec = @Sec";

                if (triaje)
                {
                    comandos.Add((@"
                        UPDATE vt_fichamedica SET med_tipo = @MedTipo, med_tipoconsulta = @MedTipoConsulta,
                            peso = @Peso, temperatura = @Temperatura,
                            frecuenciacardiaca = @FrecuenciaCardiaca, frecuenciarespiratoria = @FrecuenciaRespiratoria,
                            mucosas = @Mucosas, tiempollenadocapilar = @TiempoLlenadoCapilar,
                            deshidratacion = @Deshidratacion, indicecondicioncorporal = @IndiceCondicionCorporal,
                            cp = @Cp, med_apuntes = @MedApuntes,
                            temperamento = @Temperamento, med_idmodifica = @MedIdUser, med_fechamodifica = GETDATE()
                        WHERE sec = @Sec", dto));
                }
                else
                    comandos.Add((sqlUpdate, dto));
            }
            else
            {
                const string sqlInsert = @"
                    INSERT INTO vt_fichamedica (
                        med_nhcl, med_orden, med_fecha, med_iduser, med_tipo, med_cliente,
                        med_especialidad, med_edadanios, med_edadmeses, med_localidad, med_especie,
                        med_tipoconsulta, med_motivo, med_anamnesis, med_antecedente,
                        med_objetivo, med_analisis, med_plan,
                        peso, temperatura, frecuenciacardiaca, frecuenciarespiratoria,
                        mucosas, tiempollenadocapilar, deshidratacion, reflejotusigeno,
                        auscultacion, palpaciontiroides, indicecondicioncorporal, cp,
                        linfonodos, palpacionabdominal, pielyanexos, cavidadoral, otros,
                        tratamiento, observacionesyrecomendaciones, med_apuntes, temperamento, pronosticotueri, contmtiempo, contpsi, contpno, med_estado, med_pregunta, med_requiereHospitalizacion, estadoparte
                    ) VALUES (
                        @MedNhcl, @MedOrden, GETDATE(), @MedIdUser, @MedTipo, @MedCliente,
                        @MedEspecialidad, @MedEdadAnios, @MedEdadMeses, @MedLocalidad, @MedEspecie,
                        @MedTipoConsulta, @MedMotivo, @MedAnamnesis, @MedAntecedente,
                        @MedObjetivo, @MedAnalisis, @MedPlan,
                        @Peso, @Temperatura, @FrecuenciaCardiaca, @FrecuenciaRespiratoria,
                        @Mucosas, @TiempoLlenadoCapilar, @Deshidratacion, @ReflejoTusigeno,
                        @Auscultacion, @PalpacionTiroides, @IndiceCondicionCorporal, @Cp,
                        @Linfonodos, @PalpacionAbdominal, @PielYAnexos, @CavidadOral, @Otros,
                        @Tratamiento, @ObservacionesYRecomendaciones, @MedApuntes, @Temperamento, @MedPronostico, @MedFechaControlStr, @ContpSi, @ContpNo, 'A', @RequiereCirugia, @RequiereHospitalizacion, @EstadoParte
                    )";

                comandos.Add(("""
                    IF EXISTS (SELECT 1 FROM vt_fichamedica WHERE med_orden = @MedOrden AND med_nhcl = @MedNhcl)
                        THROW 50001, 'La anamnesis cambiÃ³ durante el guardado. Intente nuevamente.', 1;
                    """, dto));
                comandos.Add((sqlInsert, dto));
            }

            // Actualizar color de triaje y esterilizado en vt_pacientes
            if (dto.MedNhcl > 0)
            {
                string colorCode = "green";
                string temp = (dto.Temperamento ?? "").ToUpperInvariant();
                string col = (dto.ColorTriaje ?? "").ToLowerInvariant();

                if (temp.Contains("AGRESIV") || col.Contains("rojo") || col.Contains("red"))
                    colorCode = "red";
                else if (temp.Contains("DEFENSIV") || col.Contains("amarill") || col.Contains("yellow"))
                    colorCode = "yellow";
                else
                    colorCode = "green";

                if (!editarTriaje)
                    comandos.Add(("UPDATE vt_pacientes SET mas_castrado = @Esterilizado, mas_colortriaje = @ColorCode, mas_observacion = @MedAntecedente WHERE mas_nhcl = @MedNhcl",
                        new { dto.Esterilizado, ColorCode = colorCode, MedAntecedente = dto.MedAntecedente ?? string.Empty, dto.MedNhcl }));
            }

            if (editarTriaje || !triaje)
                comandos.Add(("""
                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    SELECT CONCAT(@Actividad, ' Orden #', @MedOrden, ' NHCL #', @MedNhcl),
                        @MedIdUser, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient', sede.idEmpresa, o.ordenAten_idlocalidad
                    FROM dbo.vt_ordenAtencion o
                    JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                    WHERE o.ordenAten_id = @MedOrden AND o.ordenAten_nhcl = @MedNhcl;
                    """, new { dto.MedOrden, dto.MedNhcl, dto.MedIdUser, Actividad = triaje ? "Triaje actualizado" : "Anamnesis guardada" }));
            if (triaje)
            {
                await _db.ExecuteBatchAsync(comandos);
                return true;
            }

            comandos.Add((@"
                DELETE FROM vt_IndicacionesGenerales WHERE indicag_id_orden = @MedOrden;
                IF NULLIF(LTRIM(RTRIM(@IndicacionesGeneralesReceta)), '') IS NOT NULL
                    INSERT INTO vt_IndicacionesGenerales (indicag_nhcl, indicag_detalle, indicag_id_orden)
                    VALUES (@MedNhcl, LTRIM(RTRIM(@IndicacionesGeneralesReceta)), @MedOrden);", dto));

            if (cerrarOrden)
            {
                comandos.Add((@"
                    UPDATE vt_ordenAtencion
                    SET ordenAten_estado = 'T',
                        ordenAten_etapa = 'Procesado',
                        ordenAten_fechaProcesado = ISNULL(ordenAten_fechaProcesado, DATEADD(hour, -5, SYSUTCDATETIME()))
                    WHERE ordenAten_id = @MedOrden
                      AND ISNULL(ordenAten_estado, 'A') IN ('A', 'E');", dto));

                comandos.Add((@"
                    IF NOT EXISTS (SELECT 1 FROM dbo.vt_vitacora WHERE vit_detalle = CONCAT('Fin de consulta Orden #', @MedOrden))
                        INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                        VALUES (CONCAT('Fin de consulta Orden #', @MedOrden),
                            @MedIdUser, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient',
                            (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @MedIdUser),
                            (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @MedOrden));

                    INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                    VALUES (CONCAT('Ficha MÃ©dica SOAP guardada Orden #', @MedOrden, ' NHCL #', @MedNhcl),
                        @MedIdUser, DATEADD(hour, -5, SYSUTCDATETIME()), '127.0.0.1', 'BlazorClient',
                        (SELECT idEmpresa FROM dbo.vt_usuarioContexto WHERE user_numero = @MedIdUser),
                        (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @MedOrden));", dto));
            }

            await _db.ExecuteBatchAsync(comandos);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar Ficha MÃ©dica para Orden {MedOrden}", dto.MedOrden);
            return false;
        }
    }

    // ========================================================================
    // 2. DIAGNÃ“STICOS CIE-10 (vt_diagnosticos + vt_cie10)
    // ========================================================================
    public async Task<List<CatalogoCie10ItemDto>> BuscarCatalogoCie10Async(string filtro)
    {
        string sql = $@"
            SELECT TOP 35
                c.cie_codigo AS CieCodigo,
                RTRIM(COALESCE(e.descripcion, c.cie_diagnostico, '')) AS CieDiagnostico,
                COALESCE(e.idGrupo, c.cie_grupodiag, 0) AS CieGrupoDiag,
                RTRIM(ISNULL(g.vt_grupodes, 'General')) AS GrupoDescripcion
            FROM vt_cie10 c
            CROSS JOIN ({AlcanceEmpresaClinica.Empresa}) empresa
            LEFT JOIN dbo.vt_cie10_empresa e ON e.cie_codigo = c.cie_codigo AND e.idEmpresa = empresa.idEmpresa
            LEFT JOIN vt_grupos_diagnosticos g ON COALESCE(e.idGrupo, c.cie_grupodiag) = g.vt_grupodiag
                AND (g.idEmpresa IS NULL OR g.idEmpresa = empresa.idEmpresa)
            WHERE (c.idEmpresa IS NULL OR c.idEmpresa = empresa.idEmpresa)
              AND ISNULL(e.oculto, 0) = 0 AND ISNULL(g.archivado, 0) = 0
              AND (@Filtro = '' OR COALESCE(e.descripcion, c.cie_diagnostico) LIKE '%' + @Filtro + '%' OR CAST(c.cie_codigo AS VARCHAR(20)) LIKE '%' + @Filtro + '%')
            ORDER BY CieDiagnostico, CieCodigo";

        var lista = await _db.QueryAsync<CatalogoCie10ItemDto>(sql,
            new { Filtro = filtro?.Trim() ?? "", UsuarioEmpresa = _session.IdUser });
        return lista.ToList();
    }

    public async Task<bool> ActualizarArchivoAutorizacionAsync(int autorizacionId, string? archivoUrl, string? archivoNombre)
    {
        if (!_session.IsAuthenticated) return false;
        try
        {
            const string sql = $@"
                UPDATE vt_autorizaciones
                SET autorizacion_archivo_url = @ArchivoUrl,
                    autorizacion_archivo_nombre = @ArchivoNombre
                WHERE autorizacion_id = @AutorizacionId AND autorizacion_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
                  AND (ISNULL(autorizacion_orden, 0) = 0 OR autorizacion_orden IN ({AlcanceEmpresaClinica.Ordenes}))";
            return await _db.ExecuteAsync(sql, new { AutorizacionId = autorizacionId, ArchivoUrl = archivoUrl,
                ArchivoNombre = archivoNombre, UsuarioEmpresa = _session.IdUser }) > 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al actualizar archivo adjunto de autorizacion {AutorizacionId}", autorizacionId);
            return false;
        }
    }

    public async Task<List<DiagnosticoCie10Dto>> ObtenerDiagnosticosOrdenAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                d.sec AS Sec,
                CAST(ISNULL(d.dig_nhcl, 0) AS INT) AS Nhcl,
                ISNULL(d.dig_id_orden, 0) AS IdOrden,
                RTRIM(ISNULL(d.dig_codigoDiag, '')) AS CodigoDiag,
                RTRIM(ISNULL(c.cie_diagnostico, ISNULL(CAST(d.dig_descripcion AS VARCHAR(MAX)), ''))) AS NombreCie10,
                RTRIM(ISNULL(CAST(d.dig_descripcion AS VARCHAR(MAX)), '')) AS DescripcionObservacion,
                CASE WHEN RTRIM(ISNULL(d.dig_tipo, 'D')) = 'P' THEN 'Presuntivo' ELSE 'Definitivo' END AS TipoDiag
            FROM vt_diagnosticos d
            LEFT JOIN vt_cie10 c ON CAST(c.cie_codigo AS VARCHAR(20)) = RTRIM(d.dig_codigoDiag)
            WHERE d.dig_id_orden = @IdOrden
            ORDER BY d.sec ASC";

        var lista = await _db.QueryAsync<DiagnosticoCie10Dto>(sql, new { IdOrden = idOrden });
        return lista.ToList();
    }

    public async Task<bool> AgregarDiagnosticoOrdenAsync(DiagnosticoCie10Dto diag)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, diag.IdOrden, diag.Nhcl);
        string tipoChar = (diag.TipoDiag?.Trim().ToUpper().StartsWith("P") == true) ? "P" : "D";
        string cod = diag.CodigoDiag?.Trim() ?? "";
        if (cod.Length > 10) cod = cod.Substring(0, 10);

        const string sql = @"
            INSERT INTO vt_diagnosticos (dig_nhcl, dig_codigoDiag, dig_id_orden, dig_descripcion, dig_tipo)
            VALUES (@Nhcl, @CodigoDiag, @IdOrden, @DescripcionObservacion, @TipoChar)";

        await _db.ExecuteAsync(sql, new
        {
            diag.Nhcl,
            CodigoDiag = cod,
            diag.IdOrden,
            DescripcionObservacion = diag.DescripcionObservacion?.Trim() ?? "",
            TipoChar = tipoChar
        });
        return true;
    }

    public async Task<bool> EliminarDiagnosticoOrdenAsync(int sec)
        => _session.IsAuthenticated && await _db.ExecuteAsync(
            $"DELETE FROM vt_diagnosticos WHERE sec = @Sec AND dig_id_orden IN ({AlcanceEmpresaClinica.Ordenes})",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;

    // ========================================================================
    // 3. ANTECEDENTES Y VACUNAS (vt_antecedentes + vt_vacunas)
    // ========================================================================
    public async Task<List<AntecedenteClinicoDto>> ObtenerAntecedentesPacienteAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        const string sql = @"
            SELECT
                a.antecedente_id AS AntecedenteId,
                ISNULL(a.antecedente_nhcl, 0) AS Nhcl,
                ISNULL(a.antecedente_orden, 0) AS Orden,
                ISNULL(a.antecedente_fecha, GETDATE()) AS Fecha,
                ISNULL(a.antecedente_descripcion, '') AS Descripcion,
                ISNULL(a.alimentacion, '') AS Alimentacion,
                ISNULL(a.cuales_mascotas, '') AS ContactoMascotas,
                ISNULL(u.user_nombre, 'MÃ©dico') AS NombreMedico
            FROM vt_antecedentes a
            LEFT JOIN vt_usuarios u ON a.antecedente_iduser = u.user_numero
            WHERE a.antecedente_nhcl = @Nhcl AND ISNULL(a.antecedente_estado, 'A') = 'A'
            ORDER BY a.antecedente_id DESC";

        var lista = await _db.QueryAsync<AntecedenteClinicoDto>(sql, new { Nhcl = nhcl });
        return lista.ToList();
    }

    public async Task<bool> AgregarAntecedenteAsync(AntecedenteClinicoDto dto, int idUsuario, int idCliente)
    {
        if (_session.IdUser != idUsuario || !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl, idCliente)) return false;
        if (dto.Orden > 0) await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.Orden, dto.Nhcl);
        const string sql = @"
            INSERT INTO vt_antecedentes (
                antecedente_nhcl, antecedente_fecha, antecedente_iduser, antecedente_cliente,
                antecedente_estado, antecedente_descripcion, antecedente_orden, alimentacion, cuales_mascotas
            ) VALUES (
                @Nhcl, GETDATE(), @IdUser, @IdCliente,
                'A', @Descripcion, @Orden, @Alimentacion, @ContactoMascotas
            )";

        await _db.ExecuteAsync(sql, new
        {
            dto.Nhcl,
            IdUser = idUsuario,
            IdCliente = idCliente,
            dto.Descripcion,
            dto.Orden,
            dto.Alimentacion,
            dto.ContactoMascotas
        });
        return true;
    }

    public async Task<List<VacunaPacienteDto>> ObtenerVacunasPacienteAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        const string sql = @"
            SELECT
                v.vacuna_id AS VacunaId,
                ISNULL(v.vacuna_nhcl, 0) AS Nhcl,
                ISNULL(v.vacuna_orden, 0) AS Orden,
                ISNULL(v.vacuna_fecha, GETDATE()) AS Fecha,
                v.vacuna_revacunacion AS FechaRevacunacion,
                ISNULL(v.vacuna_idprod, 0) AS IdProducto,
                UPPER(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), '')) AS NombreVacuna,
                ISNULL(v.vacuna_observacion, '') AS ObservacionVacuna,
                ISNULL(v.vacuna_tipo, 'VacunaciÃ³n') AS Tipo,
                ISNULL(u.user_nombre, 'MÃ©dico') AS NombreMedico
            FROM vt_vacunas v
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON v.vacuna_idprod = p.CODIGO
            LEFT JOIN vt_usuarios u ON v.vacuna_iduser = u.user_numero
            WHERE v.vacuna_nhcl = @Nhcl AND ISNULL(v.vacuna_estado, 'A') = 'A'
            ORDER BY v.vacuna_id DESC";

        var lista = await _db.QueryAsync<VacunaPacienteDto>(sql, new { Nhcl = nhcl });
        return lista.ToList();
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerCatalogoVacunasAsync(int? idLocalidad = null)
    {
        return await ObtenerCatalogoVacunasPorTipoAsync("Vacunación", idLocalidad);
    }

    public async Task<List<CatalogoItemGenericoDto>> ObtenerCatalogoVacunasPorTipoAsync(string tipoProcedimiento, int? idLocalidad = null)
    {
        int sedeId = idLocalidad is > 0 ? idLocalidad.Value : _session.Localidad;
        if (!_session.IsAuthenticated || sedeId <= 0) return [];
        var tipo = (tipoProcedimiento ?? string.Empty).Trim().ToUpperInvariant();
        string filtroSql;
        if (tipo.Contains("DESPARASIT"))
        {
            filtroSql = "UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) IN (N'DESPARASITACIÓN', N'DESPARASITACION')";
        }
        else if (tipo.Contains("ANTIPARASIT") || tipo.Contains("EXTERNO"))
        {
            filtroSql = "UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) = N'ANTIPARASITARIO EXTERNO'";
        }
        else
        {
            filtroSql = "UPPER(LTRIM(RTRIM(ISNULL(s.DESCRIPCION, '')))) IN (N'VACUNACIÓN', N'VACUNACION', N'VACUNAS')";
        }

        string sql = $@"
            WITH SedeAutorizada AS ({InventarioService.SedeAutorizada})
            SELECT
                p.CODIGO AS Id,
                CONCAT(
                    UPPER(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE, '')), CHAR(13), ''), CHAR(10), '')),
                    CASE WHEN ISNULL(p.VALOR_UNITARIO, 0) > 0 THEN CONCAT(' ($', FORMAT(p.VALOR_UNITARIO, 'N2'), ')') ELSE '' END
                ) AS Descripcion,
                CAST(ISNULL(inv.StockLibre, 0) AS DECIMAL(18,4)) AS StockDisponible,
                ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS UnidadMedida,
                CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 0 THEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END AS DECIMAL(18,4)) AS FactorConversion,
                CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS BIT) AS ControlaInventario
            FROM VeterinariaFacturacion.dbo.PRODUCTO p WITH (NOLOCK)
            CROSS JOIN SedeAutorizada sede
            INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t WITH (NOLOCK) ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOSUBTIPO s WITH (NOLOCK) ON s.IDSUBTIPO = p.IDSUBTIPO
            OUTER APPLY (
                SELECT SUM(CASE WHEN ISNULL(e.stock_actual, 0) - ISNULL(e.stock_reservado, 0) > 0
                                THEN ISNULL(e.stock_actual, 0) - ISNULL(e.stock_reservado, 0)
                                ELSE 0 END) AS StockLibre
                FROM VeterinariaFacturacion.dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                WHERE e.codigo_producto = p.CODIGO AND e.id_sucursal = sede.idSucursal AND e.id_empresa = sede.idEmpresa
            ) inv
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND ISNULL(t.ESTADO, 1) = 1
              AND ISNULL(s.ESTADO, 'A') <> 'I'
              AND p.IDUSUARIO IN @Titulares
              AND (p.IDEMPRESA IS NULL OR p.IDEMPRESA = sede.idEmpresa)
              AND {filtroSql}
            ORDER BY
                CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO')
                       OR ISNULL(p.INVENTARIO, 1) = 0
                       OR ISNULL(inv.StockLibre, 0) >= CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 1 THEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END
                     THEN 0 ELSE 1 END,
                p.NOMBRE;";

        return (await _db.QueryAsync<CatalogoItemGenericoDto>(sql, new
        {
            Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session),
            IdLocalidad = sedeId,
            UsuarioEmpresa = _session.IdUser
        })).ToList();
    }

    public async Task<bool> AgregarVacunaAsync(VacunaPacienteDto dto, int idUsuario, int idCliente)
    {
        if (_session.IdUser != idUsuario || !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl, idCliente)) return false;
        if (dto.Orden > 0) await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.Orden, dto.Nhcl);
        if (dto.IdProducto > 0)
        {
            int sedeId = _session.Localidad > 0 ? _session.Localidad : 1;
            if (dto.Orden > 0)
            {
                var locOrden = await _db.ExecuteScalarAsync<int?>(
                    "SELECT TOP 1 NULLIF(ordenAten_idlocalidad, 0) FROM dbo.vt_ordenAtencion WITH (NOLOCK) WHERE ordenAten_id = @Orden;",
                    new { dto.Orden });
                if (locOrden is > 0) sedeId = locOrden.Value;
            }

            var prodStock = await _db.QueryFirstOrDefaultAsync<(string Nombre, bool ControlaInv, decimal StockLibre, decimal Factor, string Unidad)>($@"
                SELECT TOP 1
                    RTRIM(ISNULL(p.NOMBRE, '')) AS Nombre,
                    CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS BIT) AS ControlaInv,
                    CAST(ISNULL(inv.StockLibre, 0) AS DECIMAL(18,4)) AS StockLibre,
                    CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 0 THEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END AS DECIMAL(18,4)) AS Factor,
                    ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD') AS Unidad
                FROM dbo.PRODUCTO p WITH (NOLOCK)
                OUTER APPLY (
                    SELECT TOP 1 ISNULL(e.stock_actual, 0) - ISNULL(e.stock_reservado, 0) - {LotesVencidos.DeExistencia} AS StockLibre
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (NOLOCK)
                    WHERE e.codigo_producto = p.CODIGO
                      AND e.id_empresa = p.IDEMPRESA
                      AND e.id_sucursal = ISNULL(NULLIF((SELECT TOP 1 l.idSucursal FROM dbo.vt_localidades l WHERE l.loc_id = @IdLocalidad), 0), @IdLocalidad)
                ) inv
                WHERE p.CODIGO = @IdProducto
                  AND p.IDEMPRESA IN ({AlcanceEmpresaClinica.Empresa});",
                new { dto.IdProducto, IdLocalidad = sedeId, UsuarioEmpresa = _session.IdUser });

            if (prodStock.ControlaInv)
            {
                var requerido = prodStock.Factor > 1m ? prodStock.Factor : 1m;
                if (prodStock.StockLibre < requerido)
                {
                    throw new InvalidOperationException(
                        $"No hay stock vigente de '{prodStock.Nombre}' en esta sucursal (disponible sin contar lotes vencidos: {Math.Max(prodStock.StockLibre, 0m):0.##} {prodStock.Unidad}).");
                }
            }
        }

        // Truncar cadenas para evitar "String or binary data would be truncated"
        var observacion = string.IsNullOrEmpty(dto.ObservacionVacuna)
            ? string.Empty
            : dto.ObservacionVacuna.Length > 500 ? dto.ObservacionVacuna.Substring(0, 500) : dto.ObservacionVacuna;
        var tipo = string.IsNullOrEmpty(dto.Tipo)
            ? "Vacunación"
            : dto.Tipo.Length > 50 ? dto.Tipo.Substring(0, 50) : dto.Tipo;

        var idProdInt = dto.IdProducto;
        if (idProdInt > 0)
        {
            var sedeDescarga = _session.Localidad > 0 ? _session.Localidad : 1;
            if (dto.Orden > 0)
            {
                var locOrden = await _db.ExecuteScalarAsync<int?>(
                    "SELECT TOP 1 NULLIF(ordenAten_idlocalidad, 0) FROM dbo.vt_ordenAtencion WITH (NOLOCK) WHERE ordenAten_id = @Orden;",
                    new { dto.Orden });
                if (locOrden is > 0) sedeDescarga = locOrden.Value;
            }

            string sqlConInventario = $@"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                DECLARE @IdEmpresa INT = NULL;
                DECLARE @ControlaInv BIT = 0;
                DECLARE @Requerido DECIMAL(18,4) = 1;
                SELECT TOP 1
                    @IdEmpresa = p.IDEMPRESA,
                    @ControlaInv = CAST(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, 'B')))) IN ('S', 'SERVICIO') OR ISNULL(p.INVENTARIO, 1) = 0 THEN 0 ELSE 1 END AS BIT),
                    @Requerido = CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 1 THEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) ELSE 1 END AS DECIMAL(18,4))
                FROM dbo.PRODUCTO p WITH (NOLOCK)
                WHERE p.CODIGO = @IdProducto
                  AND p.IDEMPRESA IN ({AlcanceEmpresaClinica.Empresa});

                IF @ControlaInv = 1 AND @IdEmpresa IS NOT NULL
                BEGIN
                    DECLARE @SucursalInv INT = ISNULL(NULLIF((SELECT TOP 1 l.idSucursal FROM dbo.vt_localidades l WHERE l.loc_id = @IdLocalidad), 0), @IdLocalidad);
                    DECLARE @StockActual DECIMAL(18,4) = 0;
                    DECLARE @StockReservado DECIMAL(18,4) = 0;
                    DECLARE @CostoProm DECIMAL(18,4) = 0;
                    DECLARE @ExisteInv BIT = 0;

                    DECLARE @StockVencido DECIMAL(18,4) = 0;
                    SELECT TOP 1 @StockVencido = {LotesVencidos.DeExistencia},
                        @ExisteInv = 1,
                        @StockActual = CAST(ISNULL(e.stock_actual, 0) AS DECIMAL(18,4)),
                        @StockReservado = CAST(ISNULL(e.stock_reservado, 0) AS DECIMAL(18,4)),
                        @CostoProm = CAST(ISNULL(e.costo_promedio, 0) AS DECIMAL(18,4))
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @IdProducto
                      AND e.id_empresa = @IdEmpresa
                      AND e.id_sucursal = @SucursalInv;

                    IF @ExisteInv = 0 OR (@StockActual - @StockReservado - @StockVencido) < @Requerido
                    BEGIN
                        ROLLBACK TRANSACTION;
                        SELECT -1;
                        RETURN;
                    END

                    DECLARE @NuevoSaldo DECIMAL(18,4) = @StockActual - @Requerido;
                    UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                    SET stock_actual = @NuevoSaldo,
                        fecha_actualizacion = SYSUTCDATETIME()
                    WHERE codigo_producto = @IdProducto
                      AND id_empresa = @IdEmpresa
                      AND id_sucursal = @SucursalInv;

                    DECLARE @VacLotes TABLE (IdLote BIGINT NOT NULL, Cantidad DECIMAL(18,4) NOT NULL);
                    DECLARE @RestanteLote DECIMAL(18,4) = @Requerido;
                    DECLARE @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);
                    DECLARE @HoyEc DATE = CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE);
                    WHILE @RestanteLote > 0
                    BEGIN
                        SET @IdLote = NULL;
                        SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                        FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                        WHERE l.codigo_producto = @IdProducto
                          AND l.id_empresa = @IdEmpresa
                          AND l.id_sucursal = @SucursalInv
                          AND l.cantidad_disponible > 0
                          AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= @HoyEc)
                        ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                        IF @IdLote IS NULL BREAK;
                        SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                        UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                        SET cantidad_disponible = cantidad_disponible - @TomarLote
                        WHERE id_lote = @IdLote;

                        INSERT INTO @VacLotes (IdLote, Cantidad) VALUES (@IdLote, @TomarLote);
                        SET @RestanteLote = @RestanteLote - @TomarLote;
                    END

                    IF @RestanteLote > 0
                        INSERT INTO @VacLotes (IdLote, Cantidad) VALUES (0, @RestanteLote);

                    INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                        codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                        cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                        metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                    ) VALUES (
                        @IdProducto, @IdEmpresa, @SucursalInv, 'SALIDA_CLINICA',
                        @Requerido, @CostoProm, ROUND(@Requerido * @CostoProm, 4), @NuevoSaldo, ROUND(@NuevoSaldo * @CostoProm, 4),
                        'PROMEDIO', 'VACUNACION',
                        CASE WHEN @Orden > 0 THEN 'ORDEN:' + CAST(@Orden AS VARCHAR(20)) ELSE 'NHCL:' + CAST(@Nhcl AS VARCHAR(20)) END,
                        @IdUser, SYSUTCDATETIME(),
                        LEFT('Aplicación en consulta (' + @Tipo + ')', 200)
                    );
                END

                DECLARE @IdEmpresaVac INT = COALESCE(@IdEmpresa, NULLIF(@IdEmpresaSesion, 0));
                INSERT INTO vt_vacunas (
                    vacuna_nhcl, vacuna_fecha, vacuna_revacunacion, vacuna_iduser,
                    vacuna_cliente, vacuna_estado, vacuna_observacion, vacuna_orden, vacuna_tipo, vacuna_idprod, idEmpresa
                ) VALUES (
                    @Nhcl, @Fecha, @FechaRevacunacion, @IdUser,
                    @IdCliente, 'A', @ObservacionVacuna, @Orden, @Tipo, @IdProducto, @IdEmpresaVac
                );

                DECLARE @VacunaId INT = CAST(SCOPE_IDENTITY() AS INT);
                IF @ControlaInv = 1 AND @IdEmpresa IS NOT NULL AND EXISTS (SELECT 1 FROM @VacLotes)
                BEGIN
                    INSERT INTO dbo.vt_salidaClinicaLote
                        (Origen, IdRegistro, IdLote, IdOrden, IdLocalidad, IdEmpresa, CodigoProducto, Cantidad)
                    SELECT 'VAC', @VacunaId, IdLote, @Orden, @IdLocalidad, @IdEmpresa, @IdProducto, Cantidad
                    FROM @VacLotes;
                END

                COMMIT TRANSACTION;
                SELECT 1;";

            var res = await _db.ExecuteScalarAsync<int>(sqlConInventario, new
            {
                dto.Nhcl,
                dto.Fecha,
                dto.FechaRevacunacion,
                IdUser = idUsuario,
                IdCliente = idCliente,
                ObservacionVacuna = observacion,
                dto.Orden,
                Tipo = tipo,
                IdProducto = idProdInt,
                IdLocalidad = sedeDescarga,
                UsuarioEmpresa = _session.IdUser,
                IdEmpresaSesion = _session.EmpresaId ?? 0
            });
            if (res == -1)
                throw new InvalidOperationException("No hay stock vigente para aplicar este producto en esta sucursal.");
            return true;
        }

        const string sql = @"
            INSERT INTO vt_vacunas (
                vacuna_nhcl, vacuna_fecha, vacuna_revacunacion, vacuna_iduser,
                vacuna_cliente, vacuna_estado, vacuna_observacion, vacuna_orden, vacuna_tipo,
                vacuna_idprod, idEmpresa
            ) VALUES (
                @Nhcl, @Fecha, @FechaRevacunacion, @IdUser,
                @IdCliente, 'A', @ObservacionVacuna, @Orden, @Tipo,
                @IdProducto, NULLIF(@IdEmpresa, 0)
            )";

        await _db.ExecuteAsync(sql, new
        {
            dto.Nhcl,
            dto.Fecha,
            dto.FechaRevacunacion,
            IdUser = idUsuario,
            IdCliente = idCliente,
            ObservacionVacuna = observacion,
            dto.Orden,
            Tipo = tipo,
            dto.IdProducto,
            IdEmpresa = _session.EmpresaId ?? 0
        });
        return true;
    }

    public async Task<bool> EliminarVacunaAsync(int vacunaId, int idUsuario)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || vacunaId <= 0)
            return false;

        var sql = $@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @IdProd INT = 0, @IdOrden INT = 0, @Nhcl INT = 0, @IdEmp INT = NULL, @Estado CHAR(1) = NULL;
            SELECT TOP 1
                @IdProd = ISNULL(v.vacuna_idprod, 0),
                @IdOrden = ISNULL(v.vacuna_orden, 0),
                @Nhcl = ISNULL(v.vacuna_nhcl, 0),
                @IdEmp = v.idEmpresa,
                @Estado = ISNULL(v.vacuna_estado, 'A')
            FROM dbo.vt_vacunas v WITH (UPDLOCK, HOLDLOCK)
            WHERE v.vacuna_id = @Id
              AND v.vacuna_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
              AND (ISNULL(v.vacuna_orden, 0) = 0 OR v.vacuna_orden IN ({AlcanceEmpresaClinica.Ordenes}));

            IF @Estado IS NULL OR @Estado <> 'A'
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            UPDATE dbo.vt_vacunas
            SET vacuna_estado = 'I', vacuna_elimina = @UsuarioEmpresa
            WHERE vacuna_id = @Id;

            IF @IdProd > 0
            BEGIN
                -- Solo se devuelve lo que esta vacuna descontó, y a la sucursal de donde salió.
                DECLARE @EmpReintegro INT = NULL, @SucReintegro INT = NULL, @CantReintegro DECIMAL(18,4) = NULL, @ConRastro BIT = 0;
                SELECT TOP 1
                    @ConRastro = 1,
                    @EmpReintegro = s.IdEmpresa,
                    @SucReintegro = ISNULL(NULLIF(l.idSucursal, 0), s.IdLocalidad)
                FROM dbo.vt_salidaClinicaLote s WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN dbo.vt_localidades l WITH (NOLOCK) ON l.loc_id = s.IdLocalidad
                WHERE s.Origen = 'VAC' AND s.IdRegistro = @Id;

                IF @ConRastro = 1
                    SELECT @CantReintegro = SUM(s.Cantidad - s.Devuelto - s.Merma)
                    FROM dbo.vt_salidaClinicaLote s
                    WHERE s.Origen = 'VAC' AND s.IdRegistro = @Id AND s.IdEmpresa = @EmpReintegro;
                ELSE
                BEGIN
                    -- Vacunas anteriores al registro por lotes: debe existir su salida en el Kardex, todavía sin devolver
                    -- y que no corresponda a otra vacuna de la misma orden o paciente.
                    DECLARE @RefVacuna VARCHAR(30) = CASE WHEN @IdOrden > 0 THEN 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)) ELSE 'NHCL:' + CAST(@Nhcl AS VARCHAR(20)) END;
                    DECLARE @Requerido DECIMAL(18,4) = 1;
                    SELECT TOP 1 @Requerido = CAST(CASE WHEN ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 1 THEN p.FACTOR_CONVERSION_INVENTARIO ELSE 1 END AS DECIMAL(18,4))
                    FROM dbo.PRODUCTO p WITH (NOLOCK)
                    WHERE p.CODIGO = @IdProd;

                    SELECT TOP 1
                        @EmpReintegro = kardex.id_empresa,
                        @SucReintegro = kardex.id_sucursal,
                        @CantReintegro = CASE WHEN kardex.Pendiente < @Requerido THEN kardex.Pendiente ELSE @Requerido END
                    FROM (
                        SELECT m.id_empresa, m.id_sucursal,
                               SUM(CASE WHEN m.referencia_tipo = 'VACUNACION' THEN m.cantidad ELSE -m.cantidad END)
                               - ISNULL((SELECT SUM(s.Cantidad - s.Devuelto - s.Merma)
                                         FROM dbo.vt_salidaClinicaLote s
                                         INNER JOIN dbo.vt_vacunas otra ON otra.vacuna_id = s.IdRegistro
                                         LEFT JOIN dbo.vt_localidades l ON l.loc_id = s.IdLocalidad
                                         WHERE s.Origen = 'VAC' AND s.CodigoProducto = @IdProd AND s.IdEmpresa = m.id_empresa
                                           AND ISNULL(NULLIF(l.idSucursal, 0), s.IdLocalidad) = m.id_sucursal
                                           AND ISNULL(otra.vacuna_orden, 0) = @IdOrden AND otra.vacuna_nhcl = @Nhcl), 0) AS Pendiente
                        FROM dbo.ECONTAX_INVENTARIO_MOVIMIENTO m
                        WHERE m.codigo_producto = @IdProd AND m.referencia = @RefVacuna
                          AND m.id_empresa IN ({AlcanceEmpresaClinica.Empresa})
                          AND ((m.referencia_tipo = 'VACUNACION' AND m.tipo_movimiento = 'SALIDA_CLINICA')
                               OR (m.referencia_tipo = 'VACUNACION_REVERSO' AND m.tipo_movimiento = 'ENTRADA'))
                        GROUP BY m.id_empresa, m.id_sucursal
                    ) kardex
                    WHERE kardex.Pendiente > 0
                    ORDER BY kardex.Pendiente DESC;
                END

                IF @CantReintegro > 0 AND @EmpReintegro IS NOT NULL AND @SucReintegro IS NOT NULL
                BEGIN
                    DECLARE @StkAct DECIMAL(18,4) = NULL, @CostoProm DECIMAL(18,4) = 0;
                    SELECT TOP 1 @StkAct = e.stock_actual, @CostoProm = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @IdProd AND e.id_empresa = @EmpReintegro AND e.id_sucursal = @SucReintegro;

                    IF @StkAct IS NOT NULL
                    BEGIN
                        DECLARE @NuevoStk DECIMAL(18,4) = @StkAct + @CantReintegro;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_actual = @NuevoStk, fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @IdProd AND id_empresa = @EmpReintegro AND id_sucursal = @SucReintegro;

                        IF @ConRastro = 1
                        BEGIN
                            UPDATE l
                            SET l.cantidad_disponible = l.cantidad_disponible + (s.Cantidad - s.Devuelto - s.Merma)
                            FROM dbo.ECONTAX_INVENTARIO_LOTE l
                            INNER JOIN dbo.vt_salidaClinicaLote s ON s.IdLote = l.id_lote
                            WHERE s.Origen = 'VAC' AND s.IdRegistro = @Id AND s.IdEmpresa = @EmpReintegro
                              AND l.id_empresa = @EmpReintegro AND l.id_sucursal = @SucReintegro
                              AND s.IdLote > 0 AND (s.Cantidad - s.Devuelto - s.Merma) > 0;

                            DELETE FROM dbo.vt_salidaClinicaLote
                            WHERE Origen = 'VAC' AND IdRegistro = @Id AND IdEmpresa = @EmpReintegro;
                        END
                        ELSE
                        BEGIN
                            DECLARE @IdLoteReciente BIGINT = NULL;
                            SELECT TOP 1 @IdLoteReciente = l.id_lote
                            FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                            WHERE l.codigo_producto = @IdProd AND l.id_empresa = @EmpReintegro AND l.id_sucursal = @SucReintegro
                            ORDER BY l.id_lote DESC;
                            IF @IdLoteReciente IS NOT NULL
                                UPDATE dbo.ECONTAX_INVENTARIO_LOTE SET cantidad_disponible = cantidad_disponible + @CantReintegro WHERE id_lote = @IdLoteReciente;
                        END

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @IdProd, @EmpReintegro, @SucReintegro, 'ENTRADA',
                            @CantReintegro, @CostoProm, ROUND(@CantReintegro * @CostoProm, 4), @NuevoStk, ROUND(@NuevoStk * @CostoProm, 4),
                            'PROMEDIO', 'VACUNACION_REVERSO',
                            CASE WHEN @IdOrden > 0 THEN 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)) ELSE 'NHCL:' + CAST(@Nhcl AS VARCHAR(20)) END,
                            @UsuarioEmpresa, SYSUTCDATETIME(),
                            'Reintegro por anulación de vacuna #' + CAST(@Id AS VARCHAR(20))
                        );
                    END
                END
            END

            COMMIT TRANSACTION;
            SELECT 1;";

        return await _db.ExecuteScalarAsync<int>(sql, new
        {
            Id = vacunaId,
            UsuarioEmpresa = _session.IdUser,
            IdLocalidadSesion = _session.Localidad
        }) > 0;
    }

    // ========================================================================
    // 4. EVOLUCIONES MÃ‰DICAS Y Ã“RDENES ASOCIADAS (vt_EvolucionMedico)
    // ========================================================================
    public async Task<List<EvolucionMedicaDto>> ObtenerEvolucionesPacienteAsync(int nhcl, int? idOrdenFiltro = null)
    {
        if (!_session.IsAuthenticated) return [];
        const string sql = $@"
            SELECT
                e.idEvolucion AS IdEvolucion,
                ISNULL(e.idOrden, 0) AS IdOrden,
                ISNULL(e.nhcl, 0) AS Nhcl,
                ISNULL(e.fechaRegistro, GETDATE()) AS FechaRegistro,
                ISNULL(e.fecha, GETDATE()) AS Fecha,
                ISNULL(e.hora, '') AS Hora,
                ISNULL(e.descripcion, '') AS Descripcion,
                ISNULL(e.idEscogido, 0) AS IdEscogido,
                ISNULL(e.idUser, 0) AS IdUser,
                ISNULL(u.user_nombre, 'MÃ©dico Tratante') AS NombreMedico,
                ISNULL(e.estadoEvolucion, 'A') AS EstadoEvolucion
            FROM vt_EvolucionMedico e
            LEFT JOIN vt_usuarios u ON ISNULL(e.idEscogido, e.idUser) = u.user_numero
            WHERE e.nhcl = @Nhcl
              AND ISNULL(e.estadoEvolucion, 'A') = 'A'
              AND (@IdOrden IS NULL OR e.idOrden = @IdOrden)
              AND e.idOrden IN ({AlcanceEmpresaClinica.Ordenes})
            ORDER BY e.idEvolucion DESC";

        var evoluciones = (await _db.QueryAsync<EvolucionMedicaDto>(sql,
            new { Nhcl = nhcl, IdOrden = idOrdenFiltro, UsuarioEmpresa = _session.IdUser })).ToList();

        foreach (var ev in evoluciones)
        {
            var examenes = await ObtenerOrdenesExamenAsync(ev.IdOrden, ev.IdEvolucion);
            ev.ExamenesLabAsociados = examenes.Where(x => x.TipoCategoria == "LAB").ToList();
            ev.ExamenesImagenAsociados = examenes.Where(x => x.TipoCategoria == "RX").ToList();
        }

        return evoluciones;
    }

    public async Task<int> GuardarEvolucionMedicaAsync(EvolucionMedicaDto dto, int idUsuario)
    {
        if (_session.IdUser != idUsuario) return 0;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        dto.IdUser = idUsuario;
        if (dto.IdEscogido <= 0) dto.IdEscogido = idUsuario;
        if (dto.IdEscogido != idUsuario && await _db.ExecuteScalarAsync<int>($"""
            SELECT COUNT(*) FROM dbo.vt_usuarios
            WHERE user_numero = @IdEscogido AND user_estado = 'A' AND idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            """, new { dto.IdEscogido, UsuarioEmpresa = _session.IdUser }) == 0)
            return 0;

        if (dto.IdEvolucion > 0)
        {
            const string sqlUpdate = @"
                UPDATE vt_EvolucionMedico SET
                    fecha = @Fecha, hora = @Hora, descripcion = @Descripcion,
                    idEscogido = @IdEscogido, idUser = @IdUser
                WHERE idEvolucion = @IdEvolucion AND idOrden = @IdOrden AND nhcl = @Nhcl";
            int filas = await _db.ExecuteAsync(sqlUpdate, dto);
            if (filas > 0)
            {
                await _db.RegistrarBitacoraAsync($"EvoluciÃ³n MÃ©dica #{dto.IdEvolucion} actualizada Orden #{dto.IdOrden}", idUsuario);
                return dto.IdEvolucion;
            }
            return 0;
        }
        else
        {
            const string sqlInsert = @"
                INSERT INTO vt_EvolucionMedico (
                    idOrden, nhcl, fechaRegistro, fecha, hora, descripcion, idEscogido, idUser, estadoEvolucion
                ) VALUES (
                    @IdOrden, @Nhcl, GETDATE(), @Fecha, @Hora, @Descripcion, @IdEscogido, @IdUser, 'A'
                );
                SELECT CAST(SCOPE_IDENTITY() AS INT);";

            int idCreado = await _db.ExecuteScalarAsync<int>(sqlInsert, dto);
            await _db.RegistrarBitacoraAsync($"Nueva EvoluciÃ³n MÃ©dica #{idCreado} Orden #{dto.IdOrden}", idUsuario);
            return idCreado;
        }
    }

    public async Task<bool> EliminarEvolucionMedicaAsync(int idEvolucion)
        => _session.IsAuthenticated && await _db.ExecuteAsync(
            $"UPDATE vt_EvolucionMedico SET estadoEvolucion = 'I' WHERE idEvolucion = @Id AND idOrden IN ({AlcanceEmpresaClinica.Ordenes})",
            new { Id = idEvolucion, UsuarioEmpresa = _session.IdUser }) > 0;

    public async Task<List<OrdenExamenEvolucionDto>> ObtenerOrdenesExamenAsync(int idOrden, int? idEvolucion = null)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var resultado = new List<OrdenExamenEvolucionDto>();

        const string sqlLab = @"
            SELECT
                l.sec AS Sec,
                ISNULL(l.labO_id_orden, 0) AS IdOrden,
                ISNULL(l.labO_nhcl, 0) AS Nhcl,
                ISNULL(l.labO_evolucion, 0) AS IdEvolucion,
                CAST(ISNULL(l.labO_idProdu, 0) AS VARCHAR(50)) AS CodigoProd,
                COALESCE(p.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(l.labO_observaciones), ''), 'Examen Laboratorio') AS DescripcionExamen,
                ISNULL(l.labO_observaciones, '') AS Observaciones,
                ISNULL(l.labO_cantidad, 1) AS Cantidad,
                CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS Precio,
                ISNULL(l.labO_estado, 'Por Facturar') AS Estado,
                ISNULL(l.labO_fecha, GETDATE()) AS Fecha,
                'LAB' AS TipoCategoria
            FROM vt_labOrdenes l
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = l.labO_idProdu
            WHERE l.labO_id_orden = @IdOrden
              AND (@IdEvolucion IS NULL OR ISNULL(l.labO_evolucion, 0) = @IdEvolucion)";

        const string sqlRx = @"
            SELECT
                r.sec AS Sec,
                ISNULL(r.rxO_id_orden, 0) AS IdOrden,
                CAST(ISNULL(r.rxO_nhcl, 0) AS INT) AS Nhcl,
                ISNULL(r.rxO_evolucion, 0) AS IdEvolucion,
                CAST(CAST(ISNULL(r.rxO_idProdu, 0) AS INT) AS VARCHAR(50)) AS CodigoProd,
                COALESCE(p.NOMBRE COLLATE DATABASE_DEFAULT, NULLIF(RTRIM(r.rxO_observaciones), ''), 'Estudio Imagen') AS DescripcionExamen,
                ISNULL(r.rxO_observaciones, '') AS Observaciones,
                ISNULL(r.rxO_cantidad, 1) AS Cantidad,
                CAST(ISNULL(p.VALOR_UNITARIO, 0.00) AS DECIMAL(18,2)) AS Precio,
                ISNULL(r.rxO_estado, 'Por Facturar') AS Estado,
                ISNULL(r.rxO_fecha, GETDATE()) AS Fecha,
                'RX' AS TipoCategoria
            FROM vt_rxOrdenes r
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = r.rxO_idProdu
            WHERE r.rxO_id_orden = @IdOrden
              AND (@IdEvolucion IS NULL OR ISNULL(r.rxO_evolucion, 0) = @IdEvolucion)";

        var labs = await _db.QueryAsync<OrdenExamenEvolucionDto>(sqlLab, new { IdOrden = idOrden, IdEvolucion = idEvolucion });
        resultado.AddRange(labs);

        var rxs = await _db.QueryAsync<OrdenExamenEvolucionDto>(sqlRx, new { IdOrden = idOrden, IdEvolucion = idEvolucion });
        resultado.AddRange(rxs);

        return resultado;
    }

    public async Task<bool> AgregarOrdenExamenAsync(OrdenExamenEvolucionDto orden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, orden.IdOrden, orden.Nhcl);
        if (orden.IdOrden <= 0 || orden.Nhcl <= 0 || orden.Cantidad <= 0 ||
            !int.TryParse(orden.CodigoProd, out int codigoProd) || codigoProd <= 0 ||
            orden.TipoCategoria is not ("LAB" or "RX")) return false;
        if (orden.IdEvolucion > 0 && await _db.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.vt_EvolucionMedico
            WHERE idEvolucion = @IdEvolucion AND idOrden = @IdOrden AND nhcl = @Nhcl
              AND ISNULL(estadoEvolucion, 'A') = 'A'
            """, new { orden.IdEvolucion, orden.IdOrden, orden.Nhcl }) == 0) return false;

        if (orden.TipoCategoria == "LAB")
        {
            const string sql = @"
                INSERT INTO vt_labOrdenes (
                    labO_nhcl, labO_idProdu, labO_observaciones, labO_cantidad,
                    labO_id_orden, labO_estado, labO_fecha, labO_evolucion
                ) VALUES (
                    @Nhcl, @CodigoProd, @Observaciones, @Cantidad,
                    @IdOrden, 'Por Facturar', GETDATE(), @IdEvolucion
                )";
            return await _db.ExecuteAsync(sql, new
            {
                orden.Nhcl,
                CodigoProd = codigoProd,
                Observaciones = $"{orden.DescripcionExamen} - {orden.Observaciones}".Trim(' ', '-'),
                orden.Cantidad,
                orden.IdOrden,
                orden.IdEvolucion
            }) > 0;
        }
        else
        {
            const string sql = @"
                INSERT INTO vt_rxOrdenes (
                    rxO_nhcl, rxO_idProdu, rxO_observaciones, rxO_cantidad,
                    rxO_id_orden, rxO_estado, rxO_fecha, rxO_evolucion
                ) VALUES (
                    @Nhcl, @CodigoProd, @Observaciones, @Cantidad,
                    @IdOrden, 'Por Facturar', GETDATE(), @IdEvolucion
                )";
            return await _db.ExecuteAsync(sql, new
            {
                orden.Nhcl,
                CodigoProd = codigoProd,
                Observaciones = $"{orden.DescripcionExamen} - {orden.Observaciones}".Trim(' ', '-'),
                orden.Cantidad,
                orden.IdOrden,
                orden.IdEvolucion
            }) > 0;
        }
    }

    public async Task<bool> EliminarOrdenExamenAsync(int sec, string tipoCategoria)
    {
        if (!_session.IsAuthenticated || tipoCategoria is not ("LAB" or "RX")) return false;
        string sql = tipoCategoria == "LAB"
            ? $"DELETE FROM vt_labOrdenes WHERE sec = @Sec AND labO_id_orden IN ({AlcanceEmpresaClinica.Ordenes})"
            : $"DELETE FROM vt_rxOrdenes WHERE sec = @Sec AND rxO_id_orden IN ({AlcanceEmpresaClinica.Ordenes})";
        return await _db.ExecuteAsync(sql, new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 5. RECETARIO MÃ‰DICO E INDICACIONES GENERALES (vt_medicinas + vt_IndicacionesGenerales)
    // ========================================================================
    public async Task<List<AdvertenciaMedicamentoDto>> ObtenerAdvertenciasMedicamentoAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        if (nhcl <= 0)
            return [];

        var advertencias = await _db.QueryAsync<AdvertenciaMedicamentoDto>(@"
            SELECT Id, CodigoProducto, Medicamento, Motivo, Inicio, Fin
            FROM dbo.vt_advertencias_medicamento
            WHERE Nhcl = @Nhcl
            ORDER BY Inicio DESC, Id DESC", new { Nhcl = nhcl });
        return advertencias.ToList();
    }

    public async Task<bool> RegistrarAdvertenciaMedicamentoAsync(
        int nhcl, int orden, int sec, string motivo, DateTime inicio, DateTime? fin, int usuario)
    {
        if (_session.IdUser != usuario) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, orden, nhcl);
        motivo = motivo.Trim();
        if (nhcl <= 0 || orden <= 0 || sec <= 0 || usuario <= 0 ||
            motivo.Length is 0 or > 500 || (fin.HasValue && fin.Value.Date < inicio.Date))
            return false;

        var filas = await _db.ExecuteAsync(@"
            INSERT INTO dbo.vt_advertencias_medicamento
                (Nhcl, CodigoProducto, Medicamento, Motivo, Inicio, Fin, UsuarioRegistro)
            SELECT @Nhcl, LTRIM(RTRIM(CAST(ISNULL(m.med_idProdu, '') AS varchar(50)))),
                   LEFT(nombre.Medicamento, 300), @Motivo, @Inicio, @Fin, @Usuario
            FROM vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            CROSS APPLY (SELECT COALESCE(
                NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(m.med_otroMedicamento, CHAR(13), ''), CHAR(10), ''))), ''),
                NULLIF(LTRIM(RTRIM(REPLACE(REPLACE(p.NOMBRE COLLATE DATABASE_DEFAULT, CHAR(13), ''), CHAR(10), ''))), '')
            ) AS Medicamento) nombre
            WHERE m.med_nhcl = @Nhcl AND m.med_id_orden = @Orden AND m.sec = @Sec
              AND ISNULL(m.med_tipo, 'M') = 'M' AND nombre.Medicamento IS NOT NULL",
            new { Nhcl = nhcl, Orden = orden, Sec = sec, Motivo = motivo, Inicio = inicio.Date, Fin = fin?.Date, Usuario = usuario });
        return filas > 0;
    }

    public async Task<List<RecetaMedicamentoItemDto>> ObtenerRecetaOrdenAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        const string sql = @"
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                CAST(ISNULL(m.med_idProdu, '') AS VARCHAR(50)) AS CodigoProd,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(m.med_otroMedicamento, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    ''
                ) AS Descripcionamento,
                ISNULL(m.med_cantidad, 1) AS Cantidad,
                ISNULL(m.med_cantidadLetras, '') AS CantidadLetras,
                ISNULL(m.med_indicaciones, '') AS Indicaciones,
                ISNULL(m.med_observaciones, '') AS Observaciones,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                ISNULL(m.med_tipo, 'M') AS Tipo
            FROM vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            WHERE m.med_id_orden = @IdOrden
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_tipo)), ''), 'M') IN ('M', 'I')
            ORDER BY m.sec ASC";

        var lista = await _db.QueryAsync<RecetaMedicamentoItemDto>(sql, new { IdOrden = idOrden });
        return lista.ToList();
    }

    public async Task<List<RecetaMedicamentoItemDto>> ObtenerRecetaPendienteOrdenAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        if (idOrden <= 0) return [];

        const string sql = @"
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                CAST(ISNULL(m.med_idProdu, '') AS VARCHAR(50)) AS CodigoProd,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(m.med_otroMedicamento, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    ''
                ) AS Descripcionamento,
                ISNULL(m.med_cantidad, 1) AS Cantidad,
                ISNULL(m.med_cantidadLetras, '') AS CantidadLetras,
                ISNULL(m.med_indicaciones, '') AS Indicaciones,
                ISNULL(m.med_observaciones, '') AS Observaciones,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                ISNULL(m.med_tipo, 'M') AS Tipo
            FROM vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            WHERE m.med_id_orden = @IdOrden
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_tipo)), ''), 'M') IN ('M', 'I')
              AND ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar')
            ORDER BY m.sec ASC";

        var lista = await _db.QueryAsync<RecetaMedicamentoItemDto>(sql, new { IdOrden = idOrden });
        return lista.ToList();
    }

    private async Task AsegurarTablaEvolucionMedicinasAsync()
    {
        const string sql = @"
            IF OBJECT_ID('dbo.vt_evolucion_medicinas', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_evolucion_medicinas (
                    id INT IDENTITY(1,1) PRIMARY KEY,
                    id_evolucion INT NOT NULL,
                    id_orden INT NOT NULL,
                    nhcl INT NOT NULL,
                    cod_producto VARCHAR(50) NULL,
                    descripcion NVARCHAR(250) NOT NULL,
                    cantidad DECIMAL(18,4) NOT NULL DEFAULT(1),
                    cantidad_letras NVARCHAR(150) NULL,
                    indicaciones NVARCHAR(500) NULL,
                    tipo VARCHAR(10) NOT NULL DEFAULT('M'),
                    fecha_registro DATETIME NOT NULL DEFAULT(GETDATE())
                );
                CREATE INDEX IX_vt_evolucion_medicinas_nhcl ON dbo.vt_evolucion_medicinas (nhcl, id_evolucion DESC);
                CREATE INDEX IX_vt_evolucion_medicinas_orden ON dbo.vt_evolucion_medicinas (id_orden, id_evolucion DESC);
            END";
        await _db.ExecuteAsync(sql);
    }

    public async Task<List<RecetaMedicamentoItemDto>> ObtenerMedicinasUltimaEvolucionAsync(int nhcl, int idOrdenActual = 0)
    {
        if (nhcl <= 0 || !_session.IsAuthenticated) return [];
        await AsegurarTablaEvolucionMedicinasAsync();

        const string sqlUltimoId = $@"
            SELECT TOP 1 em.id_evolucion
            FROM dbo.vt_evolucion_medicinas em
            INNER JOIN dbo.vt_EvolucionMedico ev ON ev.idEvolucion = em.id_evolucion
            WHERE em.nhcl = @Nhcl
              AND em.id_orden IN ({AlcanceEmpresaClinica.Ordenes})
              AND ev.idOrden = em.id_orden AND ev.nhcl = em.nhcl
              AND ISNULL(ev.estadoEvolucion, 'A') = 'A'
            ORDER BY CASE WHEN @IdOrden > 0 AND em.id_orden = @IdOrden THEN 0 ELSE 1 END,
                     em.id_evolucion DESC;";

        var ultimoId = await _db.ExecuteScalarAsync<int?>(sqlUltimoId,
            new { Nhcl = nhcl, IdOrden = idOrdenActual, UsuarioEmpresa = _session.IdUser });
        if (ultimoId is not > 0)
            return [];

        const string sqlItems = @"
            SELECT
                0 AS Sec,
                @IdOrden AS IdOrden,
                @Nhcl AS Nhcl,
                ISNULL(cod_producto, '') AS CodigoProd,
                ISNULL(descripcion, '') AS Descripcionamento,
                ISNULL(cantidad, 1) AS Cantidad,
                ISNULL(cantidad_letras, '') AS CantidadLetras,
                ISNULL(indicaciones, '') AS Indicaciones,
                ISNULL(tipo, 'M') AS Tipo,
                fecha_registro AS Fecha
            FROM dbo.vt_evolucion_medicinas
            WHERE id_evolucion = @IdEvolucion
            ORDER BY id ASC;";

        var items = await _db.QueryAsync<RecetaMedicamentoItemDto>(sqlItems, new
        {
            IdEvolucion = ultimoId.Value,
            IdOrden = idOrdenActual,
            Nhcl = nhcl
        });
        return items.ToList();
    }

    private const string ContextoInventarioOrden = """
        DECLARE @EmpresaOrden INT, @SucursalInventario INT, @LocalidadOrden INT;
        SELECT @EmpresaOrden = l.idEmpresa,
               @SucursalInventario = s.idSucursal,
               @LocalidadOrden = l.loc_id
        FROM dbo.vt_ordenAtencion o
        JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
        JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal AND s.estado = 1
        JOIN dbo.vt_usuarios u ON u.user_numero = @IdUsuario AND u.user_estado = 'A'
        WHERE o.ordenAten_id = @IdOrden AND ISNULL(l.loc_estado, 'A') = 'A' AND
        """ + " " + AuthService.AlcanceLocalidadUsuario + """
        ;
        IF @SucursalInventario IS NULL
            THROW 51020, 'La orden no tiene una sucursal de inventario autorizada para este usuario.', 1;
        """;

    public async Task<(bool Exito, string Mensaje, int Confirmados)> ConfirmarMedicinasEvolucionAsync(
        int idEvolucion,
        int idOrden,
        int nhcl,
        IReadOnlyCollection<RecetaMedicamentoItemDto> medicinas,
        int idUsuario,
        int idLocalidad,
        bool liberarReservasPrevias = false)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || idEvolucion <= 0 || idOrden <= 0 || nhcl <= 0)
            return (false, "Datos invÃ¡lidos para confirmar medicinas de la evoluciÃ³n.", 0);

        await AsegurarTablaEvolucionMedicinasAsync();

        var validas = (medicinas ?? [])
            .Where(m => m.Cantidad > 0 && !string.IsNullOrWhiteSpace(m.Descripcionamento))
            .ToList();

        // 1. Liberar reservas temporales pendientes de la receta de anamnesis (med_tipo IN ('M','I')) para esta orden
        const string sqlLiberarSoap = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

            IF NOT EXISTS (
                SELECT 1 FROM dbo.vt_EvolucionMedico WITH (UPDLOCK, HOLDLOCK)
                WHERE idEvolucion = @IdEvolucion AND idOrden = @IdOrden AND nhcl = @Nhcl
                  AND ISNULL(estadoEvolucion, 'A') = 'A'
            )
                THROW 51022, 'La evolución no corresponde a la orden y al paciente.', 1;

            DECLARE @Sec INT, @CodProd INT, @CantRes DECIMAL(18,4);
            DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
                SELECT sec, ISNULL(med_idProdu, 0), CAST(ISNULL(med_cantidad1, 0) AS DECIMAL(18,4))
                FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
                WHERE med_id_orden = @IdOrden
                  AND ISNULL(NULLIF(LTRIM(RTRIM(med_tipo)), ''), 'M') IN ('M', 'I')
                  AND ISNULL(NULLIF(LTRIM(RTRIM(med_estado)), ''), 'Por Entregar') IN ('Por Entregar', 'Por Facturar');

            OPEN cur;
            FETCH NEXT FROM cur INTO @Sec, @CodProd, @CantRes;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                IF @CodProd > 0 AND @CantRes > 0
                BEGIN
                    DECLARE @IdEmpresa INT = NULL, @SucRes INT = @SucursalInventario, @StockAct DECIMAL(18,4) = 0, @StockRes DECIMAL(18,4) = 0, @CostoProm DECIMAL(18,4) = 0;
                    SELECT TOP 1
                        @IdEmpresa = e.id_empresa,
                        @SucRes = e.id_sucursal,
                        @StockAct = e.stock_actual,
                        @StockRes = ISNULL(e.stock_reservado, 0),
                        @CostoProm = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProd
                      AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden;

                    IF @IdEmpresa IS NOT NULL
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = CASE WHEN @StockRes - @CantRes < 0 THEN 0 ELSE @StockRes - @CantRes END,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProd
                          AND id_sucursal = @SucRes
                          AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProd, @IdEmpresa, @SucRes, 'RESERVA_LIBERADA',
                            @CantRes, @CostoProm, ROUND(@CantRes * @CostoProm, 4), @StockAct, ROUND(@StockAct * @CostoProm, 4),
                            'PROMEDIO', 'EVOLUCION_MEDICA', 'EVOLUCION:' + CAST(@IdEvolucion AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'LiberaciÃ³n de reserva SOAP al confirmar EvoluciÃ³n MÃ©dica #' + CAST(@IdEvolucion AS VARCHAR(20)) + ' Orden #' + CAST(@IdOrden AS VARCHAR(20))
                        );
                    END
                END

                UPDATE dbo.vt_medicinas
                SET med_estado = 'Confirmado',
                    med_cantidad1 = 0,
                    med_observaciones = LEFT('Confirmado en EvoluciÃ³n MÃ©dica #' + CAST(@IdEvolucion AS VARCHAR(20)), 240)
                WHERE sec = @Sec;

                FETCH NEXT FROM cur INTO @Sec, @CodProd, @CantRes;
            END
            CLOSE cur;
            DEALLOCATE cur;

            DELETE FROM dbo.vt_evolucion_medicinas WHERE id_evolucion = @IdEvolucion;

            -- 1b. Si se está creando una nueva evolución médica, liberar reservas sobrantes de evoluciones anteriores de esta orden
            IF @LiberarReservasPrevias = 1
            BEGIN
                DECLARE @IdMon INT, @CodMon INT, @CodMonStr VARCHAR(50), @CantMon DECIMAL(18,4);
                DECLARE curMonPrev CURSOR LOCAL FAST_FORWARD FOR
                    SELECT
                        m.id,
                        ISNULL(TRY_CAST(m.med_iddinamics AS INT), 0),
                        ISNULL(RTRIM(m.codigoprod), ''),
                        CAST(ISNULL(m.cantprod, 0) AS DECIMAL(18,4))
                    FROM dbo.hvt_cabMonitoreoMedBC m WITH (UPDLOCK, HOLDLOCK)
                    WHERE m.ordenId = @IdOrden
                      AND m.modulo = 'Monitoreo'
                      AND ISNULL(m.estado, 'A') = 'A'
                      AND ISNULL(m.grupo, '') = 'PENDIENTE'
                      AND ISNULL(m.cantprod, 0) > 0;

                OPEN curMonPrev;
                FETCH NEXT FROM curMonPrev INTO @IdMon, @CodMon, @CodMonStr, @CantMon;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    IF @CodMon <= 0 AND @CodMonStr <> ''
                    BEGIN
                        SELECT TOP 1 @CodMon = p.CODIGO
                        FROM dbo.PRODUCTO p
                        WHERE p.IDEMPRESA = @EmpresaOrden
                          AND (p.CODIGO_PRINCIPAL = @CodMonStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodMonStr);
                    END

                    IF @CodMon > 0 AND @CantMon > 0
                    BEGIN
                        DECLARE @IdEmpMon INT = NULL, @SucMon INT = @SucursalInventario, @StkActMon DECIMAL(18,4) = 0, @StkResMon DECIMAL(18,4) = 0, @CostoMon DECIMAL(18,4) = 0;
                        SELECT TOP 1
                            @IdEmpMon = e.id_empresa,
                            @SucMon = e.id_sucursal,
                            @StkActMon = e.stock_actual,
                            @StkResMon = ISNULL(e.stock_reservado, 0),
                            @CostoMon = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodMon
                          AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden;

                        IF @IdEmpMon IS NOT NULL
                        BEGIN
                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_reservado = CASE WHEN @StkResMon - @CantMon < 0 THEN 0 ELSE @StkResMon - @CantMon END,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @CodMon
                              AND id_sucursal = @SucMon
                              AND id_empresa = @IdEmpMon;

                            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                            ) VALUES (
                                @CodMon, @IdEmpMon, @SucMon, 'RESERVA_LIBERADA',
                                @CantMon, @CostoMon, ROUND(@CantMon * @CostoMon, 4), @StkActMon, ROUND(@StkActMon * @CostoMon, 4),
                                'PROMEDIO', 'EVOLUCION_NUEVA', 'EVOLUCION:' + CAST(@IdEvolucion AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                                'Liberación automática de reserva anterior al crear Evolución Médica #' + CAST(@IdEvolucion AS VARCHAR(20)) + ' Orden #' + CAST(@IdOrden AS VARCHAR(20))
                            );
                        END
                    END

                    UPDATE dbo.hvt_cabMonitoreoMedBC
                    SET estado = 'C',
                        grupo = 'LIBERADO_EVOL',
                        cantprod = 0,
                        observaciones = LEFT(ISNULL(observaciones + ' · ', '') + 'Liberado al crear Evolución #' + CAST(@IdEvolucion AS VARCHAR(20)), 250)
                    WHERE id = @IdMon;

                    FETCH NEXT FROM curMonPrev INTO @IdMon, @CodMon, @CodMonStr, @CantMon;
                END
                CLOSE curMonPrev;
                DEALLOCATE curMonPrev;
            END

            COMMIT TRANSACTION;";

        try
        {
            await _db.ExecuteAsync(sqlLiberarSoap, new
            {
                IdOrden = idOrden,
                IdEvolucion = idEvolucion,
                Nhcl = nhcl,
                IdUsuario = idUsuario,
                LiberarReservasPrevias = liberarReservasPrevias ? 1 : 0
            });

            int confirmados = 0;
            var sinStock = new List<string>();

            const string sqlConfirmarLinea = @"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

                DECLARE @CodProdInt INT = CASE WHEN @CodigoNum > 0 THEN @CodigoNum ELSE NULL END;
                DECLARE @CodPrincipal VARCHAR(50) = '';
                DECLARE @Unidad VARCHAR(40) = 'UNIDAD';
                DECLARE @PrecioUnit DECIMAL(18,4) = 0;
                DECLARE @IvaStr VARCHAR(20) = 'IVA0';
                IF @CodProdInt IS NULL OR @CodProdInt <= 0
                BEGIN
                    SELECT TOP 1 @CodProdInt = p.CODIGO
                    FROM dbo.PRODUCTO p
                    WHERE p.IDEMPRESA = @EmpresaOrden
                      AND (p.NOMBRE = LTRIM(RTRIM(@Descripcion))
                           OR p.CODIGO_PRINCIPAL = LTRIM(RTRIM(@Descripcion)));
                END

                DECLARE @ControlaInv BIT = 1;
                IF @CodProdInt IS NOT NULL AND @CodProdInt > 0
                BEGIN
                    SELECT TOP 1
                        @ControlaInv = CAST(ISNULL(p.INVENTARIO, 1) AS BIT),
                        @CodPrincipal = ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS VARCHAR(50))),
                        @Unidad = ISNULL(NULLIF(LTRIM(RTRIM(p.UNIDAD_MEDIDA)), ''), 'UNIDAD'),
                        @PrecioUnit = ISNULL(p.VALOR_UNITARIO, 0),
                        @IvaStr = CASE WHEN ISNULL(p.CODIGOIMPUESTO, '') = '2' THEN 'IVA' + ISNULL(p.PORCENTAJEIMPUESTO, '15') ELSE 'IVA0' END
                    FROM dbo.PRODUCTO p
                    WHERE p.CODIGO = @CodProdInt AND p.IDEMPRESA = @EmpresaOrden;

                    IF @ControlaInv = 1
                    BEGIN
                        DECLARE @IdEmpresa INT = NULL;
                        DECLARE @StockActual DECIMAL(18,4) = 0;
                        DECLARE @StockReservado DECIMAL(18,4) = 0;
                        DECLARE @CostoPromedio DECIMAL(18,4) = 0;

                        DECLARE @StockVencido DECIMAL(18,4) = 0;
                        SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                            @IdEmpresa = e.id_empresa,
                            @StockActual = e.stock_actual,
                            @StockReservado = ISNULL(e.stock_reservado, 0),
                            @CostoPromedio = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodProdInt
                          AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden
                        ORDER BY e.stock_actual DESC;

                        DECLARE @Disponible DECIMAL(18,4) = CASE WHEN @StockActual - @StockReservado - @StockVencido > 0 THEN @StockActual - @StockReservado - @StockVencido ELSE 0 END;
                        IF @IdEmpresa IS NULL OR @Disponible < @Cantidad
                        BEGIN
                            ROLLBACK TRANSACTION;
                            SELECT -1;
                            RETURN;
                        END

                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = @StockReservado + @Cantidad,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt
                          AND id_sucursal = @SucursalInventario
                          AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA',
                            @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                            'PROMEDIO', 'EVOLUCION_RESERVA', 'EVOLUCION:' + CAST(@IdEvolucion AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Reserva por Evolución Médica #' + CAST(@IdEvolucion AS VARCHAR(20)) +
                            ' Orden #' + CAST(@IdOrden AS VARCHAR(20)) + ' NHCL #' + CAST(@Nhcl AS VARCHAR(20)) +
                            ' · Cantidad: ' + CAST(@Cantidad AS VARCHAR(20))
                        );
                    END
                END

                -- Guardar snapshot en historial de la evolución (para botón Cargar de evolución anterior)
                INSERT INTO dbo.vt_evolucion_medicinas (
                    id_evolucion, id_orden, nhcl, cod_producto, descripcion,
                    cantidad, cantidad_letras, indicaciones, tipo
                ) VALUES (
                    @IdEvolucion, @IdOrden, @Nhcl,
                    CASE WHEN @CodProdInt IS NOT NULL AND @CodProdInt > 0 THEN CAST(@CodProdInt AS VARCHAR(50)) ELSE '' END,
                    LEFT(@Descripcion, 250), @Cantidad, LEFT(ISNULL(@CantidadLetras, ''), 150),
                    LEFT(ISNULL(@Indicaciones, ''), 500), 'M'
                );

                -- Registrar en tabla de reservados de hospitalización/evolución (grupo = 'PENDIENTE', sin descontar ni facturar hasta aplicar al animal)
                IF @CodProdInt IS NOT NULL AND @CodProdInt > 0
                BEGIN
                    INSERT INTO dbo.hvt_cabMonitoreoMedBC (
                        ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                        indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                        via, origen, iniciales, funcion, funcionario, estado, modulo,
                        tipo, med_bodega, med_medida, med_iva, med_iddinamics, grupo, observaciones
                    ) VALUES (
                        @IdOrden, @Nhcl, CONVERT(VARCHAR(5), GETDATE(), 108), CAST(GETDATE() AS DATE),
                        @CodPrincipal, @PrecioUnit, 0,
                        LEFT(ISNULL(@Indicaciones, ''), 250), @Cantidad, @IdUsuario, @LocalidadOrden, LEFT(@Descripcion, 250),
                        'PO', 'E', 'MED', 'Médico', 'Evolución Médica', 'A', 'Monitoreo',
                        'M', '', @Unidad, @IvaStr, CAST(@CodProdInt AS VARCHAR(50)), 'PENDIENTE',
                        LEFT('Reservado en Evolución Médica #' + CAST(@IdEvolucion AS VARCHAR(20)), 250)
                    );
                END

                COMMIT TRANSACTION;
                SELECT 1;";

            foreach (var med in validas)
            {
                int codNum = int.TryParse(med.CodigoProd, out var c) ? c : 0;
                int res = await _db.ExecuteScalarAsync<int>(sqlConfirmarLinea, new
                {
                    IdEvolucion = idEvolucion,
                    IdOrden = idOrden,
                    Nhcl = nhcl,
                    CodigoNum = codNum,
                    Descripcion = med.Descripcionamento.Trim(),
                    med.Cantidad,
                    CantidadLetras = string.IsNullOrWhiteSpace(med.CantidadLetras) ? med.Cantidad.ToString("0.##") : med.CantidadLetras.Trim(),
                    Indicaciones = string.IsNullOrWhiteSpace(med.Indicaciones) ? $"Recetado en Evolución #{idEvolucion}" : med.Indicaciones.Trim(),
                    IdUsuario = idUsuario
                });

                if (res == -1)
                    sinStock.Add($"{med.Descripcionamento} (cant. {med.Cantidad:0.##})");
                else if (res > 0)
                    confirmados++;
            }

            if (sinStock.Count > 0)
            {
                return (confirmados > 0,
                    $"Se apartaron {confirmados} medicamento(s) en stock reservado. Stock insuficiente para: {string.Join(", ", sinStock)}.",
                    confirmados);
            }

            return (true,
                confirmados > 0
                    ? $"Se apartaron {confirmados} medicamento(s) en stock reservado (se descontarán solo al aplicarlos al paciente)."
                    : "Reservas temporales de receta actualizadas.",
                confirmados);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al confirmar medicinas de EvoluciÃ³n #{IdEvolucion} Orden #{IdOrden}", idEvolucion, idOrden);
            return (false, $"Error al descargar medicinas de evoluciÃ³n: {ex.Message}", 0);
        }
    }

    public async Task<string> ObtenerIndicacionesGeneralesAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var detalle = await _db.ExecuteScalarAsync<string?>(
            "SELECT TOP 1 CAST(indicag_detalle AS VARCHAR(MAX)) FROM vt_IndicacionesGenerales WHERE indicag_id_orden = @IdOrden ORDER BY sec DESC",
            new { IdOrden = idOrden });
        return detalle ?? string.Empty;
    }

    public async Task<bool> AgregarMedicamentoRecetaAsync(RecetaMedicamentoItemDto item, int idUsuario, int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || item.IdOrden <= 0 || item.Nhcl <= 0 || item.Cantidad <= 0 ||
            string.IsNullOrWhiteSpace(item.Descripcionamento) || string.IsNullOrWhiteSpace(item.Indicaciones))
            return false;

        int codInicial = int.TryParse(item.CodigoProd, out var cod) ? cod : 0;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

            DECLARE @CodProdInt INT = CASE WHEN @CodigoNum > 0 THEN @CodigoNum ELSE NULL END;
            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE p.IDEMPRESA = @EmpresaOrden
                  AND (p.NOMBRE = LTRIM(RTRIM(@Descripcionamento))
                       OR p.CODIGO_PRINCIPAL = LTRIM(RTRIM(@Descripcionamento)));
            END

            DECLARE @ReservadoLinea DECIMAL(18,4) = 0;
            DECLARE @ControlaInv BIT = 1;

            IF @CodProdInt IS NOT NULL AND @CodProdInt > 0
            BEGIN
                SELECT TOP 1 @ControlaInv = CAST(ISNULL(INVENTARIO, 1) AS BIT)
                FROM dbo.PRODUCTO
                WHERE CODIGO = @CodProdInt AND IDEMPRESA = @EmpresaOrden;

                IF @ControlaInv = 0
                BEGIN
                    SET @ReservadoLinea = @Cantidad;
                END
                ELSE
                BEGIN
                    DECLARE @IdEmpresa INT = NULL;
                    DECLARE @StockActual DECIMAL(18,4) = 0;
                    DECLARE @StockReservado DECIMAL(18,4) = 0;
                    DECLARE @CostoPromedio DECIMAL(18,4) = 0;

                    DECLARE @StockVencido DECIMAL(18,4) = 0;
                    SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                        @IdEmpresa = e.id_empresa,
                        @StockActual = e.stock_actual,
                        @StockReservado = ISNULL(e.stock_reservado, 0),
                        @CostoPromedio = ISNULL(e.costo_promedio, 0)
                    FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                    WHERE e.codigo_producto = @CodProdInt
                      AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden
                    ORDER BY e.stock_actual DESC;

                    DECLARE @Disponible DECIMAL(18,4) = CASE WHEN @StockActual - @StockReservado - @StockVencido > 0 THEN @StockActual - @StockReservado - @StockVencido ELSE 0 END;
                    SET @ReservadoLinea = CASE WHEN @Disponible >= @Cantidad THEN @Cantidad ELSE @Disponible END;

                    IF @IdEmpresa IS NOT NULL AND @ReservadoLinea > 0
                    BEGIN
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = @StockReservado + @ReservadoLinea,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt
                          AND id_sucursal = @SucursalInventario
                          AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA',
                            @ReservadoLinea, @CostoPromedio, ROUND(@ReservadoLinea * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                            'PROMEDIO', 'FARMACIA_RECETA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Reserva temporal en cola por Receta SOAP Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                            ' (Recetado: ' + CAST(@Cantidad AS VARCHAR(20)) + ', Reservado: ' + CAST(@ReservadoLinea AS VARCHAR(20)) + ')'
                        );
                    END
                END
            END

            INSERT INTO vt_medicinas (
                med_nhcl, med_idProdu, med_indicaciones, med_cantidad, med_id_orden,
                med_otroMedicamento, med_estado, med_cantidad1, med_cantidadLetras,
                med_fecha, med_tipo, med_observaciones, med_utilizado
            ) VALUES (
                @Nhcl, ISNULL(@CodProdInt, 0), @Indicaciones, @Cantidad, @IdOrden,
                @Descripcionamento, 'Por Entregar', @ReservadoLinea, @CantidadLetras,
                GETDATE(), @Tipo,
                CASE WHEN ISNULL(@Observaciones, '') <> '' THEN @Observaciones ELSE 'En cola de Farmacia' END,
                0
            );

            COMMIT TRANSACTION;";

        var filasAfectadas = await _db.ExecuteAsync(sql, new
        {
            item.Nhcl,
            CodigoNum = codInicial,
            item.Indicaciones,
            item.Cantidad,
            item.IdOrden,
            item.Descripcionamento,
            item.CantidadLetras,
            item.Tipo,
            item.Observaciones,
            IdUsuario = idUsuario
        });

        return filasAfectadas > 0;
    }

    public async Task<bool> EliminarMedicamentoRecetaAsync(int sec)
    {
        if (!_session.IsAuthenticated || sec <= 0) return false;

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @CodProdInt INT = 0;
            DECLARE @CantReservada DECIMAL(18,4) = 0;
            DECLARE @Estado VARCHAR(30) = '';
            DECLARE @IdOrden INT = 0;

            SELECT TOP 1
                @CodProdInt = ISNULL(m.med_idProdu, 0),
                @CantReservada = CAST(ISNULL(m.med_cantidad1, 0) AS DECIMAL(18,4)),
                @Estado = ISNULL(m.med_estado, 'Por Entregar'),
                @IdOrden = ISNULL(m.med_id_orden, 0)
            FROM dbo.vt_medicinas m WITH (UPDLOCK, HOLDLOCK)
            WHERE m.sec = @Sec;" + ContextoInventarioOrden + @"

            IF @Estado = 'Por Entregar' AND @CodProdInt > 0 AND @CantReservada > 0
            BEGIN
                DECLARE @IdEmpresa INT = NULL;
                DECLARE @StockActual DECIMAL(18,4) = 0;
                DECLARE @StockReservado DECIMAL(18,4) = 0;
                DECLARE @CostoPromedio DECIMAL(18,4) = 0;
                DECLARE @SucursalReserva INT = @SucursalInventario;

                SELECT TOP 1
                    @IdEmpresa = e.id_empresa,
                    @SucursalReserva = e.id_sucursal,
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt
                  AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden;

                IF @IdEmpresa IS NOT NULL
                BEGIN
                    UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                    SET stock_reservado = CASE WHEN @StockReservado - @CantReservada < 0 THEN 0 ELSE @StockReservado - @CantReservada END,
                        fecha_actualizacion = SYSUTCDATETIME()
                    WHERE codigo_producto = @CodProdInt
                      AND id_sucursal = @SucursalReserva
                      AND id_empresa = @IdEmpresa;

                    INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                        codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                        cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                        metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                    ) VALUES (
                        @CodProdInt, @IdEmpresa, @SucursalReserva, 'RESERVA_LIBERADA',
                        @CantReservada, @CostoPromedio, ROUND(@CantReservada * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                        'PROMEDIO', 'FARMACIA_RECETA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                        'LiberaciÃ³n de reserva por eliminaciÃ³n en Receta SOAP Orden #' + CAST(@IdOrden AS VARCHAR(20))
                    );
                END
            END

            DELETE FROM vt_medicinas WHERE sec = @Sec AND ISNULL(NULLIF(LTRIM(RTRIM(med_tipo)), ''), 'M') <> 'C';

            COMMIT TRANSACTION;";

        await _db.ExecuteAsync(sql, new { Sec = sec, IdUsuario = _session.IdUser });
        return true;
    }

    public async Task<List<RecetaMedicamentoItemDto>> ObtenerAplicadosConsultaOrdenAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        if (idOrden <= 0)
            return [];

        const string sql = @"
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_orden, 0) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                CAST(ISNULL(m.med_idProdu, '') AS VARCHAR(50)) AS CodigoProd,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(m.med_otroMedicamento, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    ''
                ) AS Descripcionamento,
                ISNULL(m.med_cantidad, 1) AS Cantidad,
                ISNULL(m.med_cantidadLetras, '') AS CantidadLetras,
                ISNULL(m.med_indicaciones, '') AS Indicaciones,
                ISNULL(m.med_observaciones, '') AS Observaciones,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                'C' AS Tipo,
                ISNULL(NULLIF(LTRIM(RTRIM(m.med_estado)), ''), 'Administrado') AS Estado
            FROM vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            WHERE m.med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(m.med_tipo, ''))) = 'C'
            ORDER BY m.sec ASC;";

        var lista = await _db.QueryAsync<RecetaMedicamentoItemDto>(sql, new { IdOrden = idOrden });
        return lista.ToList();
    }

    public async Task<(bool Exito, string Mensaje)> AgregarAplicadoConsultaAsync(RecetaMedicamentoItemDto item, int idUsuario, int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || item.IdOrden <= 0 || item.Nhcl <= 0 || item.Cantidad <= 0 ||
            !int.TryParse(item.CodigoProd, out var codProdInt) || codProdInt <= 0)
            return (false, "Selecciona un medicamento o insumo vÃ¡lido en stock de la sucursal.");


        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

            DECLARE @ControlaInv BIT = 1;
            SELECT TOP 1 @ControlaInv = CAST(ISNULL(INVENTARIO, 1) AS BIT)
            FROM dbo.PRODUCTO
            WHERE CODIGO = @CodProdInt AND IDEMPRESA = @EmpresaOrden;

            IF @ControlaInv = 1
            BEGIN
                DECLARE @IdEmpresa INT = NULL;
                DECLARE @StockActual DECIMAL(18,4) = 0;
                DECLARE @StockReservado DECIMAL(18,4) = 0;
                DECLARE @CostoPromedio DECIMAL(18,4) = 0;

                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                    @IdEmpresa = e.id_empresa,
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt
                  AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden
                ORDER BY e.stock_actual DESC;

                DECLARE @Disponible DECIMAL(18,4) = CASE WHEN @StockActual - @StockReservado - @StockVencido > 0 THEN @StockActual - @StockReservado - @StockVencido ELSE 0 END;
                IF @IdEmpresa IS NULL OR @Disponible < @Cantidad
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -1;
                    RETURN;
                END

                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = @StockReservado + @Cantidad,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodProdInt
                  AND id_sucursal = @SucursalInventario
                  AND id_empresa = @IdEmpresa;

                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                ) VALUES (
                    @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA',
                    @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                    'PROMEDIO', 'CONSULTA_APLICADA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                    'Reserva en consulta SOAP Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                    ' NHCL #' + CAST(@Nhcl AS VARCHAR(20)) + ' Â· Cantidad: ' + CAST(@Cantidad AS VARCHAR(20))
                );
            END

            INSERT INTO dbo.vt_medicinas (
                med_nhcl, med_idProdu, med_indicaciones, med_cantidad, med_id_orden,
                med_otroMedicamento, med_estado, med_cantidad1, med_cantidadLetras,
                med_fecha, med_tipo, med_observaciones, med_utilizado
            ) VALUES (
                @Nhcl, @CodProdInt, LEFT(ISNULL(@Indicaciones, ''), 250), @Cantidad, @IdOrden,
                LEFT(ISNULL(@Descripcionamento, ''), 250), 'Administrado', @Cantidad, LEFT(ISNULL(@CantidadLetras, ''), 120),
                GETDATE(), 'C', CASE WHEN @ControlaInv = 1 THEN 'Administrado en consulta (reservado hasta facturar)' ELSE 'Administrado en consulta (sin control de inventario)' END, 0
            );

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            int res = await _db.ExecuteScalarAsync<int>(sql, new
            {
                item.Nhcl,
                CodProdInt = codProdInt,
                item.Cantidad,
                item.IdOrden,
                item.Descripcionamento,
                Indicaciones = string.IsNullOrWhiteSpace(item.Indicaciones) ? "Aplicado en consulta" : item.Indicaciones.Trim(),
                item.CantidadLetras,
                IdUsuario = idUsuario
            });

            if (res == -1)
                return (false, "Stock libre insuficiente en la sucursal actual para aplicar esa cantidad.");

            return res > 0
                ? (true, "Medicamento / insumo registrado en consulta y reservado en stock hasta generar la factura.")
                : (false, "No se pudo registrar el medicamento administrado en consulta.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al registrar medicamento administrado en consulta Orden {IdOrden}", item.IdOrden);
            return (false, $"Error al registrar medicamento aplicado: {ex.Message}");
        }
    }

    public async Task<(bool Exito, string Mensaje)> EliminarAplicadoConsultaAsync(int sec, int idOrden, int idUsuario, int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario || sec <= 0 || idOrden <= 0)
            return (false, "Registro inválido.");


        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

            DECLARE @CodProd INT = 0, @Cant DECIMAL(18,4) = 0, @Estado VARCHAR(50) = '', @Utilizado BIT = 0;
            SELECT TOP 1
                @CodProd = ISNULL(med_idProdu, 0),
                @Cant = CAST(ISNULL(med_cantidad, 0) AS DECIMAL(18,4)),
                @Estado = ISNULL(LTRIM(RTRIM(med_estado)), ''),
                @Utilizado = CAST(ISNULL(med_utilizado, 0) AS BIT)
            FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
            WHERE sec = @Sec
              AND med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(med_tipo, ''))) = 'C';

            IF @Cant <= 0
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            IF @Utilizado = 1 OR UPPER(@Estado) = 'DESCARGADO'
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -2;
                RETURN;
            END

            IF @CodProd > 0
            BEGIN
                DECLARE @IdEmpresa INT = NULL, @SucRes INT = @SucursalInventario, @StockAct DECIMAL(18,4) = 0, @StockRes DECIMAL(18,4) = 0, @CostoProm DECIMAL(18,4) = 0;
                SELECT TOP 1
                    @IdEmpresa = e.id_empresa,
                    @SucRes = e.id_sucursal,
                    @StockAct = e.stock_actual,
                    @StockRes = ISNULL(e.stock_reservado, 0),
                    @CostoProm = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProd
                  AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden;

                IF @IdEmpresa IS NOT NULL
                BEGIN
                    UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                    SET stock_reservado = CASE WHEN @StockRes <= @Cant THEN 0 ELSE @StockRes - @Cant END,
                        fecha_actualizacion = SYSUTCDATETIME()
                    WHERE codigo_producto = @CodProd
                      AND id_sucursal = @SucRes
                      AND id_empresa = @IdEmpresa;

                    INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                        codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                        cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                        metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                    ) VALUES (
                        @CodProd, @IdEmpresa, @SucRes, 'RESERVA_LIBERADA',
                        @Cant, @CostoProm, ROUND(@Cant * @CostoProm, 4), @StockAct, ROUND(@StockAct * @CostoProm, 4),
                        'PROMEDIO', 'CONSULTA_APLICADA_RETIRO', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                        'Retiro de medicación administrada antes de guardar SOAP · Orden #' + CAST(@IdOrden AS VARCHAR(20))
                    );
                END
            END

            DELETE FROM dbo.vt_medicinas
            WHERE sec = @Sec
              AND med_id_orden = @IdOrden
              AND LTRIM(RTRIM(ISNULL(med_tipo, ''))) = 'C';

            COMMIT TRANSACTION;
            SELECT 1;";

        try
        {
            int res = await _db.ExecuteScalarAsync<int>(sql, new
            {
                Sec = sec,
                IdOrden = idOrden,
                IdUsuario = idUsuario
            });

            if (res == -2)
                return (false, "Este medicamento ya fue descargado al guardar el SOAP y no se puede eliminar.");

            return res > 0
                ? (true, "Medicamento retirado y stock reservado liberado.")
                : (false, "No se encontró el registro para retirar.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al eliminar medicamento administrado Sec {Sec} Orden {IdOrden}", sec, idOrden);
            return (false, $"Error al retirar medicamento: {ex.Message}");
        }
    }

    public async Task<(bool Exito, string Mensaje, int Descargados)> ConfirmarAplicadosConsultaAsync(int idOrden, int idUsuario, int idLocalidad)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return (false, "La sesión no está autorizada para descargar inventario.", 0);
        if (idOrden <= 0)
            return (true, string.Empty, 0);


        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;" + ContextoInventarioOrden + @"

            DECLARE @Descargados INT = 0;
            DECLARE @Sec INT, @CodProd INT, @Cant DECIMAL(18,4), @NhclRow INT;

            DECLARE curApl CURSOR LOCAL FAST_FORWARD FOR
                SELECT sec, ISNULL(med_idProdu, 0), CAST(ISNULL(med_cantidad, 0) AS DECIMAL(18,4)), ISNULL(med_nhcl, 0)
                FROM dbo.vt_medicinas WITH (UPDLOCK, HOLDLOCK)
                WHERE med_id_orden = @IdOrden
                  AND LTRIM(RTRIM(ISNULL(med_tipo, ''))) = 'C'
                  AND ISNULL(med_utilizado, 0) = 0
                  AND UPPER(ISNULL(LTRIM(RTRIM(med_estado)), 'ADMINISTRADO')) <> 'DESCARGADO'
                  AND CAST(ISNULL(med_cantidad, 0) AS DECIMAL(18,4)) > 0;

            OPEN curApl;
            FETCH NEXT FROM curApl INTO @Sec, @CodProd, @Cant, @NhclRow;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                DECLARE @ControlaInv BIT = 1;
                IF @CodProd > 0
                BEGIN
                    SELECT TOP 1 @ControlaInv = CAST(ISNULL(INVENTARIO, 1) AS BIT)
                    FROM dbo.PRODUCTO
                    WHERE CODIGO = @CodProd AND IDEMPRESA = @EmpresaOrden;

                    IF @ControlaInv = 1
                    BEGIN
                        DECLARE @IdEmpresa INT = NULL, @SucSalida INT = @SucursalInventario, @StockAct DECIMAL(18,4) = 0, @StockRes DECIMAL(18,4) = 0, @CostoProm DECIMAL(18,4) = 0;
                        SELECT TOP 1
                            @IdEmpresa = e.id_empresa,
                            @SucSalida = e.id_sucursal,
                            @StockAct = e.stock_actual,
                            @StockRes = ISNULL(e.stock_reservado, 0),
                            @CostoProm = ISNULL(e.costo_promedio, 0)
                        FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                        WHERE e.codigo_producto = @CodProd
                          AND e.id_sucursal = @SucursalInventario AND e.id_empresa = @EmpresaOrden;

                        IF @IdEmpresa IS NOT NULL AND @StockAct >= @Cant AND @StockRes >= @Cant
                        BEGIN
                            DECLARE @NuevoStock DECIMAL(18,4) = @StockAct - @Cant;
                            DECLARE @NuevoRes DECIMAL(18,4) = @StockRes - @Cant;

                            UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                            SET stock_actual = @NuevoStock,
                                stock_reservado = @NuevoRes,
                                fecha_actualizacion = SYSUTCDATETIME()
                            WHERE codigo_producto = @CodProd
                              AND id_sucursal = @SucSalida
                              AND id_empresa = @IdEmpresa;

                            -- Descarga FIFO en lotes
                            DECLARE @RestanteLote DECIMAL(18,4) = @Cant;
                            DECLARE @IdLote BIGINT, @DispLote DECIMAL(18,4), @TomarLote DECIMAL(18,4);
                            WHILE @RestanteLote > 0
                            BEGIN
                                SET @IdLote = NULL;
                                SELECT TOP 1 @IdLote = l.id_lote, @DispLote = l.cantidad_disponible
                                FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                                WHERE l.codigo_producto = @CodProd
                                  AND l.id_sucursal = @SucSalida
                                  AND l.id_empresa = @IdEmpresa
                                  AND l.cantidad_disponible > 0
                                  AND (l.fecha_vencimiento IS NULL OR l.fecha_vencimiento >= CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE))
                                ORDER BY ISNULL(l.fecha_vencimiento, '9999-12-31'), l.fecha_ingreso, l.id_lote;

                                IF @IdLote IS NULL BREAK;

                                SET @TomarLote = CASE WHEN @DispLote <= @RestanteLote THEN @DispLote ELSE @RestanteLote END;
                                UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                                SET cantidad_disponible = cantidad_disponible - @TomarLote
                                WHERE id_lote = @IdLote
                                  AND id_empresa = @EmpresaOrden
                                  AND id_sucursal = @SucursalInventario;

                                SET @RestanteLote = @RestanteLote - @TomarLote;
                            END

                            INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                                codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                                cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                                metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                            ) VALUES (
                                @CodProd, @IdEmpresa, @SucSalida, 'SALIDA',
                                @Cant, @CostoProm, ROUND(@Cant * @CostoProm, 4), @NuevoStock, ROUND(@NuevoStock * @CostoProm, 4),
                                'PROMEDIO', 'CONSULTA_SOAP', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                                'Salida de inventario por medicación administrada al guardar SOAP · Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                                ' NHCL #' + CAST(@NhclRow AS VARCHAR(20))
                            );
                        END
                        ELSE
                            THROW 51021, 'La sucursal de la orden no tiene stock reservado suficiente para confirmar el medicamento aplicado.', 1;
                    END
                END

                UPDATE dbo.vt_medicinas
                SET med_estado = 'Descargado',
                    med_utilizado = 1,
                    med_observaciones = CASE WHEN @ControlaInv = 1 THEN 'Administrado en consulta (descargado al guardar SOAP)' ELSE 'Administrado en consulta (sin control de inventario)' END
                WHERE sec = @Sec;

                SET @Descargados = @Descargados + 1;
                FETCH NEXT FROM curApl INTO @Sec, @CodProd, @Cant, @NhclRow;
            END
            CLOSE curApl;
            DEALLOCATE curApl;

            COMMIT TRANSACTION;
            SELECT @Descargados;";

        try
        {
            int descargados = await _db.ExecuteScalarAsync<int>(sql, new
            {
                IdOrden = idOrden,
                IdUsuario = idUsuario
            });

            return (true,
                descargados > 0
                    ? $"Se descargaron {descargados} insumo(s)/medicamento(s) administrados como salida de inventario."
                    : string.Empty,
                descargados);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al confirmar y descargar medicamentos administrados en SOAP Orden {IdOrden}", idOrden);
            return (false, $"Error al descargar medicamentos administrados: {ex.Message}", 0);
        }
    }

    public async Task<bool> GuardarIndicacionesGeneralesAsync(int idOrden, int nhcl, string indicaciones)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await _db.ExecuteAsync("DELETE FROM vt_IndicacionesGenerales WHERE indicag_id_orden = @IdOrden", new { IdOrden = idOrden });
        if (!string.IsNullOrWhiteSpace(indicaciones))
        {
            await _db.ExecuteAsync(@"
                INSERT INTO vt_IndicacionesGenerales (indicag_nhcl, indicag_detalle, indicag_id_orden)
                VALUES (@Nhcl, @Detalle, @IdOrden)",
                new { Nhcl = nhcl, Detalle = indicaciones.Trim(), IdOrden = idOrden });
        }
        return true;
    }

    public async Task<List<RecetaResumenListadoDto>> BuscarRecetasPorFechasAsync(DateTime desde, DateTime hasta, int? nhcl = null)
    {
        if (!_session.IsAuthenticated) return [];
        const string sql = $@"
            SELECT DISTINCT TOP 50
                f.med_orden AS IdOrdenOFicha,
                ISNULL(f.med_nhcl, 0) AS Nhcl,
                CONVERT(VARCHAR(10), f.med_fecha, 120) AS FechaIngreso,
                RTRIM(COALESCE(p.mas_nombre, o.ordenAten_nombre, '')) AS Paciente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad,
                RTRIM(ISNULL(c.pa_movil, '')) AS Telefono,
                RTRIM(ISNULL(c.pa_email, '')) AS Email,
                CAST(0 AS BIT) AS EsRecetaExterna
            FROM vt_ordenAtencion o
            INNER JOIN vt_fichamedica f ON o.ordenAten_id = f.med_orden
            INNER JOIN vt_medicinas m ON o.ordenAten_id = m.med_id_orden
            LEFT JOIN vt_pacientes p ON p.mas_nhcl = f.med_nhcl
            LEFT JOIN vt_especialidades e ON o.ordenAten_esp_numero = e.es_id
            LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
            LEFT JOIN vt_clientes c ON o.ordenAten_idcliente = c.pa_codigo
            WHERE f.med_fecha >= @Desde AND f.med_fecha <= @Hasta
              AND o.ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes})
              AND (@Nhcl IS NULL OR f.med_nhcl = @Nhcl)
            ORDER BY FechaIngreso DESC";

        var lista = await _db.QueryAsync<RecetaResumenListadoDto>(sql, new
        {
            Desde = desde.Date,
            Hasta = hasta.Date.AddDays(1).AddSeconds(-1),
            Nhcl = nhcl,
            UsuarioEmpresa = _session.IdUser
        });
        return lista.ToList();
    }

    private const string RecetasExternasAutorizadas = """
        SELECT idficha FROM dbo.vt_cabecerareceta WHERE nhcl IN (
        """ + AlcanceEmpresaClinica.Pacientes + ")";

    private async Task<bool> PuedeEditarRecetaExternaAsync(int idFicha, int nhcl)
        => _session.IsAuthenticated && await _db.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*) FROM dbo.vt_cabecerareceta WHERE idficha = @IdFicha AND nhcl = @Nhcl AND idficha IN ({RecetasExternasAutorizadas})",
            new { IdFicha = idFicha, Nhcl = nhcl, UsuarioEmpresa = _session.IdUser }) > 0;

    public async Task<RecetaExternaCabeceraDto?> ObtenerRecetaExternaAsync(int idFicha)
    {
        if (!_session.IsAuthenticated) return null;
        const string sql = $@"
            SELECT TOP 1
                h.idficha AS IdFicha,
                ISNULL(h.id_orden, 0) AS IdOrden,
                ISNULL(h.nhcl, 0) AS Nhcl,
                ISNULL(p.mas_idcliente, 0) AS IdCliente,
                RTRIM(ISNULL(h.paciente, ISNULL(p.mas_nombre, ''))) AS Paciente,
                RTRIM(ISNULL(h.cliente, LTRIM(RTRIM(ISNULL(c.pa_nombres, '') + ' ' + ISNULL(c.pa_apellidos, ''))))) AS Cliente,
                RTRIM(ISNULL(h.cedula, ISNULL(c.pa_cedula, ''))) AS Cedula,
                RTRIM(ISNULL(h.telefonos, ISNULL(c.pa_telefono, '') + '/' + ISNULL(c.pa_movil, ''))) AS Telefonos,
                RTRIM(ISNULL(h.correo, ISNULL(c.pa_email, ''))) AS Correo,
                RTRIM(ISNULL(h.motivo, '')) AS Motivo,
                ISNULL(h.userid, 0) AS IdUsuario,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(empresa.nombre, '')) AS EmpresaEmisora,
                ISNULL(CAST(h.indicag_detalle AS VARCHAR(MAX)), '') AS IndicacionesGenerales,
                ISNULL((SELECT MIN(m.med_fecha) FROM vt_medicinasexterno m WHERE m.med_id_ficha = h.idficha), GETDATE()) AS Fecha,
                '' AS Serial
            FROM vt_cabecerareceta h
            LEFT JOIN vt_pacientes p ON h.nhcl = p.mas_nhcl
            LEFT JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_usuarios u ON h.userid = u.user_numero
            LEFT JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = c.idEmpresa
            WHERE h.idficha = @IdFicha AND h.idficha IN ({RecetasExternasAutorizadas})";

        return await _db.QueryFirstOrDefaultAsync<RecetaExternaCabeceraDto>(sql, new { IdFicha = idFicha, UsuarioEmpresa = _session.IdUser });
    }

    public async Task<(bool Ok, int IdFicha, string? Mensaje)> GuardarCabeceraRecetaExternaAsync(
        RecetaExternaCabeceraDto dto, int idUsuario)
    {
        if (_session.IdUser != idUsuario ||
            !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl))
            return (false, 0, "El paciente no está disponible para esta sesión.");
        if (dto.Nhcl <= 0 || string.IsNullOrWhiteSpace(dto.Paciente) || string.IsNullOrWhiteSpace(dto.Cliente))
            return (false, 0, "Seleccione un paciente vÃ¡lido.");
        if (string.IsNullOrWhiteSpace(dto.Motivo))
            return (false, 0, "El motivo de la receta es obligatorio.");

        try
        {
            if (dto.IdFicha <= 0)
            {
                dto.IdFicha = await _db.ExecuteScalarAsync<int>(@"
                    INSERT INTO vt_cabecerareceta (
                        nhcl, paciente, cliente, cedula, telefonos, correo, motivo, userid, indicag_detalle
                    ) VALUES (
                        @Nhcl, @Paciente, @Cliente, @Cedula, @Telefonos, @Correo, @Motivo, @IdUsuario, @IndicacionesGenerales
                    );
                    SELECT CAST(SCOPE_IDENTITY() AS INT);", new
                {
                    dto.Nhcl,
                    Paciente = dto.Paciente.Trim(),
                    Cliente = dto.Cliente.Trim(),
                    Cedula = dto.Cedula.Trim(),
                    Telefonos = dto.Telefonos.Trim(),
                    Correo = dto.Correo.Trim(),
                    Motivo = dto.Motivo.Trim(),
                    IdUsuario = idUsuario,
                    IndicacionesGenerales = dto.IndicacionesGenerales.Trim()
                });
                dto.IdOrden = await AsegurarOrdenRecetaExternaAsync(dto.IdFicha, dto.Nhcl, idUsuario);
            }
            else
            {
                if (dto.IdOrden <= 0)
                    dto.IdOrden = await AsegurarOrdenRecetaExternaAsync(dto.IdFicha, dto.Nhcl, idUsuario);
                var filas = await _db.ExecuteAsync(@"
                    UPDATE vt_cabecerareceta SET
                        paciente=@Paciente, cliente=@Cliente, cedula=@Cedula, telefonos=@Telefonos,
                        correo=@Correo, motivo=@Motivo, userid=@IdUsuario, indicag_detalle=@IndicacionesGenerales
                    WHERE idficha=@IdFicha AND nhcl=@Nhcl", new
                {
                    dto.IdFicha,
                    dto.Nhcl,
                    Paciente = dto.Paciente.Trim(),
                    Cliente = dto.Cliente.Trim(),
                    Cedula = dto.Cedula.Trim(),
                    Telefonos = dto.Telefonos.Trim(),
                    Correo = dto.Correo.Trim(),
                    Motivo = dto.Motivo.Trim(),
                    IdUsuario = idUsuario,
                    IndicacionesGenerales = dto.IndicacionesGenerales.Trim()
                });
                if (filas <= 0) return (false, 0, "La receta externa no existe o pertenece a otro paciente.");
            }

            try
            {
                await _db.RegistrarBitacoraAsync($"Receta externa guardada #{dto.IdFicha} NHCL #{dto.Nhcl}", idUsuario);
            }
            catch
            {
                // La bitacora no debe impedir el registro clinico.
            }
            return (true, dto.IdFicha, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error guardando receta externa NHCL {Nhcl}", dto.Nhcl);
            return (false, 0, "No se pudo guardar la cabecera de la receta.");
        }
    }

    public async Task<List<DiagnosticoCie10Dto>> ObtenerDiagnosticosRecetaExternaAsync(int idFicha)
    {
        if (!_session.IsAuthenticated) return [];
        const string sql = $@"
            SELECT
                d.sec AS Sec,
                CAST(ISNULL(d.dig_nhcl, 0) AS INT) AS Nhcl,
                ISNULL(d.dig_id_ficha, @IdFicha) AS IdOrden,
                RTRIM(ISNULL(d.dig_codigoDiag, '')) AS CodigoDiag,
                RTRIM(ISNULL(c.cie_diagnostico, ISNULL(CAST(d.dig_descripcion AS VARCHAR(MAX)), ''))) AS NombreCie10,
                RTRIM(ISNULL(CAST(d.dig_descripcion AS VARCHAR(MAX)), '')) AS DescripcionObservacion,
                CASE WHEN RTRIM(ISNULL(d.dig_tipo, 'P')) = 'D' THEN 'Definitivo' ELSE 'Presuntivo' END AS TipoDiag
            FROM vt_diagnosticosexternos d
            LEFT JOIN vt_cie10 c ON CAST(c.cie_codigo AS VARCHAR(20)) = RTRIM(d.dig_codigoDiag)
            WHERE d.dig_id_ficha = @IdFicha AND d.dig_id_ficha IN ({RecetasExternasAutorizadas})
            ORDER BY d.sec";
        return (await _db.QueryAsync<DiagnosticoCie10Dto>(sql, new { IdFicha = idFicha, UsuarioEmpresa = _session.IdUser })).ToList();
    }

    public async Task<(bool Ok, string? Mensaje)> AgregarDiagnosticoRecetaExternaAsync(
        int idFicha, DiagnosticoCie10Dto dto, string serial)
    {
        if (idFicha <= 0 || dto.Nhcl <= 0) return (false, "Guarde primero la cabecera de la receta.");
        if (!await PuedeEditarRecetaExternaAsync(idFicha, dto.Nhcl))
            return (false, "La receta no está disponible para el paciente de esta sesión.");
        var descripcion = string.IsNullOrWhiteSpace(dto.DescripcionObservacion) ? dto.NombreCie10 : dto.DescripcionObservacion;
        if (string.IsNullOrWhiteSpace(descripcion)) return (false, "Ingrese o seleccione un diagnÃ³stico.");
        var codigo = string.IsNullOrWhiteSpace(dto.CodigoDiag) ? "0" : dto.CodigoDiag.Trim();
        if (codigo.Length > 10) codigo = codigo[..10];
        var tipo = dto.TipoDiag.StartsWith("D", StringComparison.OrdinalIgnoreCase) ? "D" : "P";

        try
        {
            await _db.ExecuteAsync(@"
                INSERT INTO vt_diagnosticosexternos (
                    dig_nhcl, dig_codigoDiag, dig_id_ficha, dig_descripcion, dig_tipo
                ) VALUES (
                    @Nhcl, @Codigo, @IdFicha, @Descripcion, @Tipo
                )", new { dto.Nhcl, Codigo = codigo, IdFicha = idFicha, Descripcion = descripcion.Trim(), Tipo = tipo });
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error agregando diagnostico a receta externa {IdFicha}", idFicha);
            return (false, "No se pudo agregar el diagnÃ³stico.");
        }
    }

    public async Task<bool> EliminarDiagnosticoRecetaExternaAsync(int sec)
        => _session.IsAuthenticated && await _db.ExecuteAsync(
            $"DELETE FROM vt_diagnosticosexternos WHERE sec=@Sec AND dig_id_ficha IN ({RecetasExternasAutorizadas})",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;

    public async Task<List<RecetaMedicamentoItemDto>> ObtenerMedicamentosRecetaExternaAsync(int idFicha)
    {
        if (!_session.IsAuthenticated) return [];
        const string sql = $@"
            SELECT
                m.sec AS Sec,
                ISNULL(m.med_id_ficha, @IdFicha) AS IdOrden,
                ISNULL(m.med_nhcl, 0) AS Nhcl,
                CAST(ISNULL(m.med_idProdu, 0) AS VARCHAR(50)) AS CodigoProd,
                COALESCE(
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(m.med_otroMedicamento, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    NULLIF(REPLACE(REPLACE(RTRIM(ISNULL(p.NOMBRE COLLATE DATABASE_DEFAULT, '')), CHAR(13), ''), CHAR(10), ''), ''),
                    ''
                ) AS Descripcionamento,
                CASE WHEN ISNULL(m.med_cantidad, 0) > 0 THEN m.med_cantidad ELSE ISNULL(m.med_cantidad1, 0) END AS Cantidad,
                RTRIM(ISNULL(m.med_indicaciones, '')) AS Indicaciones,
                ISNULL(m.med_fecha, GETDATE()) AS Fecha,
                RTRIM(ISNULL(m.med_tipo, 'M')) AS Tipo,
                CASE WHEN ISNULL(m.med_idProdu, 0) > 0 THEN 'F' ELSE 'O' END AS Origen
            FROM vt_medicinasexterno m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON m.med_idProdu = p.CODIGO
            WHERE m.med_id_ficha = @IdFicha AND ISNULL(m.med_tipo, 'M') = 'M'
              AND m.med_id_ficha IN ({RecetasExternasAutorizadas})
            ORDER BY m.sec";
        return (await _db.QueryAsync<RecetaMedicamentoItemDto>(sql, new { IdFicha = idFicha, UsuarioEmpresa = _session.IdUser })).ToList();
    }

    public async Task<(bool Ok, string? Mensaje)> AgregarMedicamentoRecetaExternaAsync(
        int idFicha, RecetaMedicamentoItemDto item, string serial)
    {
        if (idFicha <= 0 || item.Nhcl <= 0) return (false, "Guarde primero la cabecera de la receta.");
        if (!await PuedeEditarRecetaExternaAsync(idFicha, item.Nhcl))
            return (false, "La receta no está disponible para el paciente de esta sesión.");
        if (item.Cantidad <= 0) return (false, "La cantidad debe ser mayor a cero.");
        if (string.IsNullOrWhiteSpace(item.Descripcionamento)) return (false, "Ingrese un medicamento.");
        if (string.IsNullOrWhiteSpace(item.Indicaciones)) return (false, "Ingrese las indicaciones del medicamento.");

        var codigoProducto = !string.IsNullOrWhiteSpace(item.CodigoProd) && item.CodigoProd != "0" &&
                             int.TryParse(item.CodigoProd, out var codigoNumerico)
            ? codigoNumerico
            : 0;
        var esCatalogo = codigoProducto > 0;
        try
        {
            var idOrden = await AsegurarOrdenRecetaExternaAsync(idFicha, item.Nhcl, _session.IdUser);
            int? secMedicina = null;
            if (idOrden > 0)
            {
                item.IdOrden = idOrden;
                if (await AgregarMedicamentoRecetaAsync(item, _session.IdUser, _session.Localidad))
                {
                    secMedicina = await _db.QueryFirstOrDefaultAsync<int?>(
                        "SELECT TOP 1 sec FROM dbo.vt_medicinas WHERE med_id_orden = @IdOrden AND med_nhcl = @Nhcl ORDER BY sec DESC",
                        new { IdOrden = idOrden, item.Nhcl });
                }
            }

            await _db.ExecuteAsync(@"
                INSERT INTO vt_medicinasexterno (
                    med_nhcl, med_idProdu, med_indicaciones, med_cantidad, med_id_ficha,
                    med_otroMedicamento, med_cantidad1, med_estado, med_fecha, med_tipo, sec_medicina
                ) VALUES (
                    @Nhcl, @CodigoProd, @Indicaciones, @CantidadCatalogo, @IdFicha,
                    @OtroMedicamento, @CantidadOtro, 'Por Entregar', @Fecha, 'M', @SecMedicina
                )", new
            {
                item.Nhcl,
                CodigoProd = codigoProducto,
                Indicaciones = item.Indicaciones.Trim(),
                CantidadCatalogo = esCatalogo ? item.Cantidad : 0,
                IdFicha = idFicha,
                OtroMedicamento = item.Descripcionamento.Trim().ToUpperInvariant(),
                CantidadOtro = esCatalogo ? 0 : item.Cantidad,
                item.Fecha,
                SecMedicina = secMedicina
            });
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error agregando medicamento a receta externa {IdFicha}", idFicha);
            return (false, "No se pudo agregar el medicamento.");
        }
    }

    private async Task<int> AsegurarOrdenRecetaExternaAsync(int idFicha, int nhcl, int idUsuario)
    {
        if (idFicha <= 0 || nhcl <= 0 || idUsuario != _session.IdUser || _session.Localidad <= 0) return 0;
        if (!await PuedeEditarRecetaExternaAsync(idFicha, nhcl)) return 0;
        var existente = await _db.QueryFirstOrDefaultAsync<int?>(
            "SELECT id_orden FROM dbo.vt_cabecerareceta WHERE idficha = @IdFicha AND nhcl = @Nhcl",
            new { IdFicha = idFicha, Nhcl = nhcl });
        if (existente is > 0) return existente.Value;

        var idOrden = await _db.ExecuteScalarAsync<int>($@"
            INSERT INTO dbo.vt_ordenAtencion (
                ordenAten_nhcl, ordenAten_idlocalidad, ordenAten_fecha, ordenAten_hora,
                ordenAten_estado, ordenAten_fechaProcesado,
                ordenaten_factura, ordenAten_IdUsuario, idEmpresa
            )
            SELECT @Nhcl, sede.loc_id, CAST(DATEADD(hour, -5, SYSUTCDATETIME()) AS DATE), CONVERT(VARCHAR(5), DATEADD(hour, -5, SYSUTCDATETIME()), 108),
                'T', DATEADD(hour, -5, SYSUTCDATETIME()), 'N', @UsuarioEmpresa, sede.idEmpresa
            FROM dbo.vt_localidades sede
            WHERE sede.loc_id = @Localidad AND sede.loc_id IN ({AlcanceEmpresaClinica.Localidades});
            IF @@ROWCOUNT = 0
                THROW 51005, 'La sucursal no esta disponible para esta sesion.', 1;
            SELECT CAST(SCOPE_IDENTITY() AS INT);", new
        {
            Nhcl = nhcl,
            Localidad = _session.Localidad,
            UsuarioEmpresa = idUsuario
        });

        await _db.ExecuteAsync(
            "UPDATE dbo.vt_cabecerareceta SET id_orden = @IdOrden WHERE idficha = @IdFicha AND nhcl = @Nhcl",
            new { IdOrden = idOrden, IdFicha = idFicha, Nhcl = nhcl });

        return idOrden;
    }

    public async Task<bool> EliminarMedicamentoRecetaExternaAsync(int sec)
    {
        if (!_session.IsAuthenticated) return false;
        var secMed = await _db.QueryFirstOrDefaultAsync<int?>(
            $"SELECT sec_medicina FROM vt_medicinasexterno WHERE sec = @Sec AND med_id_ficha IN ({RecetasExternasAutorizadas})",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser });
        if (secMed is > 0)
        {
            await EliminarMedicamentoRecetaAsync(secMed.Value);
        }
        return await _db.ExecuteAsync(
            $"DELETE FROM vt_medicinasexterno WHERE sec=@Sec AND med_id_ficha IN ({RecetasExternasAutorizadas})",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser }) > 0;
    }

    // ========================================================================
    // 6. AUTORIZACIONES / CONSENTIMIENTOS Y ALTA MÃ‰DICA (vt_autorizaciones + qvt_formulario_alta)
    // ========================================================================
    private static bool _plantillaHospVerificada;

    private async Task AsegurarPlantillaHospitalizacionDefaultAsync()
    {
        if (_plantillaHospVerificada) return;

        const string htmlDefault = @"<h2 style=""text-align:center;"">CONSENTIMIENTO INFORMADO DE HOSPITALIZACIÃ“N VETERINARIA</h2>
<p>Yo, <strong>[NOMBRECLIENTE]</strong>, con cÃ©dula de identidad NÂ° <strong>[CEDULA]</strong>, en mi calidad de propietario/a o responsable legal del paciente <strong>[MASCOTA]</strong> (NHCL #[NHCL], Especie: <strong>[ESPECIE]</strong>, Raza: <strong>[RAZA]</strong>, Sexo: <strong>[SEXO]</strong>, Edad: <strong>[EDAD]</strong>), autorizo expresamente su ingreso y permanencia en el Ã¡rea de <strong>HospitalizaciÃ³n 24 Horas</strong> bajo la supervisiÃ³n del mÃ©dico veterinario responsable (<strong>[MEDICO]</strong>) y el equipo clÃ­nico de turno.</p>
<h3>1. Alcance de la atenciÃ³n hospitalaria</h3>
<p>Comprendo y autorizo la realizaciÃ³n de procedimientos de monitoreo de signos vitales, canalizaciÃ³n venosa, fluidoterapia, administraciÃ³n de medicaciÃ³n prescrita, toma de muestras de laboratorio, estudios de imagen y cuidados de enfermerÃ­a necesarios para la estabilizaciÃ³n y tratamiento del paciente.</p>
<h3>2. Riesgos y evoluciÃ³n clÃ­nica</h3>
<p>Se me ha informado de manera clara sobre el estado clÃ­nico actual del paciente, los posibles riesgos asociados a su patologÃ­a o a los procedimientos terapÃ©uticos y que la evoluciÃ³n clÃ­nica puede variar segÃºn la respuesta individual del animal. En caso de emergencia vital, autorizo las maniobras de estabilizaciÃ³n inmediata mientras se me contacta al telÃ©fono <strong>[TELEFONOPIE]</strong>.</p>
<h3>3. Compromiso administrativo</h3>
<p>Acepto los costos diarios de estancia hospitalaria, insumos, fÃ¡rmacos y exÃ¡menes complementarios generados durante la internaciÃ³n.</p>
<p>Fecha de emisiÃ³n: <strong>[FECHAPIE]</strong></p>
<br/>
<table style=""width:100%; border-collapse:collapse; margin-top:24px;"">
<tr>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>Firma del Propietario / Responsable</strong><br/>C.I.: [CEDULA]</td>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>MÃ©dico Veterinario / Responsable de Ingreso</strong><br/>[MEDICO]</td>
</tr>
</table>";

        const string htmlCirugiaDefault = @"<h2 style=""text-align:center;"">CONSENTIMIENTO INFORMADO DE CIRUGÃA VETERINARIA</h2>
<p>Yo, <strong>[NOMBRECLIENTE]</strong>, con cÃ©dula de identidad NÂ° <strong>[CEDULA]</strong>, propietario/a o responsable legal del paciente <strong>[MASCOTA]</strong> (NHCL #[NHCL], Especie: <strong>[ESPECIE]</strong>, Raza: <strong>[RAZA]</strong>, Sexo: <strong>[SEXO]</strong>, Edad: <strong>[EDAD]</strong>), autorizo al mÃ©dico veterinario <strong>[MEDICO]</strong> y al equipo quirÃºrgico a realizar el procedimiento quirÃºrgico indicado.</p>
<h3>1. InformaciÃ³n sobre el procedimiento y riesgos</h3>
<p>Declaro haber recibido explicaciÃ³n clara sobre la naturaleza del procedimiento quirÃºrgico, los beneficios esperados, las posibles complicaciones intraoperatorias o postoperatorias (hemorragia, infecciÃ³n, dehiscencia de sutura, reacciones adversas o riesgo vital inherente al cuadro clÃ­nico) y las alternativas disponibles.</p>
<h3>2. AutorizaciÃ³n ante imprevistos</h3>
<p>En caso de presentarse hallazgos o emergencias durante la cirugÃ­a, autorizo al equipo quirÃºrgico a tomar las decisiones mÃ©dicas necesarias para resguardar la vida y bienestar del paciente, comunicÃ¡ndose al telÃ©fono <strong>[TELEFONOPIE]</strong>.</p>
<p>Fecha de emisiÃ³n: <strong>[FECHAPIE]</strong></p>
<br/>
<table style=""width:100%; border-collapse:collapse; margin-top:24px;"">
<tr>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>Firma del Propietario / Responsable</strong><br/>C.I.: [CEDULA]</td>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>Cirujano / MÃ©dico Responsable</strong><br/>[MEDICO]</td>
</tr>
</table>";

        const string htmlAnestesiaDefault = @"<h2 style=""text-align:center;"">AUTORIZACIÃ“N DE ANESTESIA VETERINARIA</h2>
<p>Yo, <strong>[NOMBRECLIENTE]</strong>, con cÃ©dula de identidad NÂ° <strong>[CEDULA]</strong>, responsable del paciente <strong>[MASCOTA]</strong> (NHCL #[NHCL], Especie: <strong>[ESPECIE]</strong>, Raza: <strong>[RAZA]</strong>, Edad: <strong>[EDAD]</strong>), autorizo la administraciÃ³n de protocolos de sedaciÃ³n, analgesia y anestesia general o regional necesarios para el procedimiento indicado por <strong>[MEDICO]</strong>.</p>
<p>Comprendo que todo procedimiento anestÃ©sico conlleva riesgos fisiolÃ³gicos individuales y autorizo las maniobras de soporte vital en caso de requerirse. TelÃ©fono de contacto: <strong>[TELEFONOPIE]</strong>.</p>
<p>Fecha: <strong>[FECHAPIE]</strong></p>
<br/>
<table style=""width:100%; border-collapse:collapse; margin-top:24px;"">
<tr>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>Firma del Propietario / Responsable</strong><br/>C.I.: [CEDULA]</td>
<td style=""width:50%; text-align:center; padding-top:24px;"">________________________________________<br/><strong>MÃ©dico / Anestesista</strong><br/>[MEDICO]</td>
</tr>
</table>";

        await _db.ExecuteAsync(@"
            IF NOT EXISTS (SELECT 1 FROM vt_formatos WHERE form_tipo = 'HOSPITALIZACION')
            BEGIN
                INSERT INTO vt_formatos (form_nombre, form_tipo, form_archivoHtml, form_es_sistema)
                VALUES (N'Consentimiento Informado de HospitalizaciÃ³n', 'HOSPITALIZACION', @HtmlHosp, 1);
            END

            IF NOT EXISTS (SELECT 1 FROM vt_formatos WHERE form_tipo = 'CIRUGIA')
            BEGIN
                INSERT INTO vt_formatos (form_nombre, form_tipo, form_archivoHtml, form_es_sistema)
                VALUES (N'Consentimiento Informado de CirugÃ­a', 'CIRUGIA', @HtmlCir, 1);
            END

            IF NOT EXISTS (SELECT 1 FROM vt_formatos WHERE form_nombre LIKE '%Anestesia%')
            BEGIN
                INSERT INTO vt_formatos (form_nombre, form_tipo, form_archivoHtml, form_es_sistema)
                VALUES (N'Autorizacion de Anestesia', 'AUTORIZACION', @HtmlAnest, 1);
            END", new { HtmlHosp = htmlDefault, HtmlCir = htmlCirugiaDefault, HtmlAnest = htmlAnestesiaDefault });

        _plantillaHospVerificada = true;
    }

    private static readonly System.Text.RegularExpressions.Regex RegexLogoSistemaPlantilla =
        new(@"<img\b[^>]*\bsrc\s*=\s*[""']/?imagenes/(?:numerica_veterinaria_logo\.png|veterinaria\.jpg)[""'][^>]*/?>",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex RegexMarcaSistemaPlantilla =
        new(@"NUM[EÉ]RICA\s+SOFTWARE",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private async Task<string> ObtenerNombreEmpresaActivaAsync()
    {
        if (!_session.IsAuthenticated) return string.Empty;
        var sql = $"SELECT TOP (1) COALESCE(NULLIF(LTRIM(RTRIM(e.nombre)), ''), '') FROM dbo.EMPRESA e WITH (NOLOCK) WHERE e.idEmpresa IN ({AlcanceEmpresaClinica.Empresa});";
        var nombre = await _db.ExecuteScalarAsync<string?>(sql, new { UsuarioEmpresa = _session.IdUser });
        return string.IsNullOrWhiteSpace(nombre) ? string.Empty : nombre.Trim();
    }

    private static string ReemplazarMarcaSistemaPorEmpresa(string html, string? nombreEmpresa)
    {
        if (string.IsNullOrEmpty(html)) return string.Empty;
        var sinLogo = RegexLogoSistemaPlantilla.Replace(html, IdentidadDocumento.CampoLogo);
        if (string.IsNullOrWhiteSpace(nombreEmpresa)) return sinLogo;
        var nombreCodificado = System.Net.WebUtility.HtmlEncode(nombreEmpresa.Trim());
        return RegexMarcaSistemaPlantilla.Replace(sinLogo, match =>
            match.Value == match.Value.ToUpperInvariant()
                ? nombreCodificado.ToUpperInvariant()
                : nombreCodificado);
    }

    private static string ReemplazarLogoSistemaPorMetadato(string html) =>
        string.IsNullOrEmpty(html) ? string.Empty : RegexLogoSistemaPlantilla.Replace(html, IdentidadDocumento.CampoLogo);

    public async Task<List<FormatoPlantillaDto>> ObtenerPlantillasFormatosAsync(string? tipo = null)
    {
        if (!_session.IsAuthenticated) return [];
        await AsegurarPlantillaHospitalizacionDefaultAsync();
        const string sql = $@"
            SELECT
                CAST(form_id AS INT) AS FormId,
                RTRIM(ISNULL(form_nombre, '')) AS FormNombre,
                RTRIM(ISNULL(form_tipo, '')) AS FormTipo,
                ISNULL(CAST(form_archivoHtml AS VARCHAR(MAX)), '') AS FormArchivoHtml,
                CAST(ISNULL(form_es_sistema, CASE WHEN form_id <= 8 THEN 1 ELSE 0 END) AS BIT) AS EsSistema
            FROM vt_formatos f
            WHERE (@Tipo IS NULL OR form_tipo = @Tipo) AND {AlcanceEmpresaClinica.PlantillaVisible}
            ORDER BY form_nombre ASC";

        var lista = await _db.QueryAsync<FormatoPlantillaDto>(sql, new { Tipo = tipo, UsuarioEmpresa = _session.IdUser });
        var res = lista.ToList();
        var nombreEmpresa = await ObtenerNombreEmpresaActivaAsync();
        foreach (var item in res)
        {
            if (!string.IsNullOrEmpty(item.FormArchivoHtml))
            {
                item.FormArchivoHtml = ReemplazarMarcaSistemaPorEmpresa(
                    CorregirCaracteresEspeciales(
                        item.FormArchivoHtml
                            .Replace("src=\"imagenes/", "src=\"/imagenes/")
                            .Replace("src='imagenes/", "src='/imagenes/")),
                    nombreEmpresa);
            }
        }
        return res;
    }

    public async Task<FormatoPlantillaDto?> ObtenerPlantillaHospitalizacionDefaultAsync()
        => await ObtenerPlantillaPorTipoONombreAsync("HOSPITALIZACION");

    public async Task<FormatoPlantillaDto?> ObtenerPlantillaPorTipoONombreAsync(string tipo, string? nombreContiene = null)
    {
        if (!_session.IsAuthenticated) return null;
        await AsegurarPlantillaHospitalizacionDefaultAsync();
        const string sql = $@"
            SELECT TOP 1
                CAST(f.form_id AS INT) AS FormId,
                RTRIM(ISNULL(f.form_nombre, '')) AS FormNombre,
                RTRIM(ISNULL(f.form_tipo, '')) AS FormTipo,
                ISNULL(CAST(f.form_archivoHtml AS VARCHAR(MAX)), '') AS FormArchivoHtml,
                CAST(ISNULL(f.form_es_sistema, CASE WHEN f.form_id <= 8 THEN 1 ELSE 0 END) AS BIT) AS EsSistema
            FROM vt_formatos f
            LEFT JOIN vt_formatos origen ON origen.form_id = f.form_idOrigen
            WHERE ((@Nombre IS NOT NULL AND (f.form_nombre LIKE '%' + @Nombre + '%'
                       OR origen.form_nombre LIKE '%' + @Nombre + '%'))
               OR (@Nombre IS NULL AND UPPER(RTRIM(ISNULL(f.form_tipo, ''))) = UPPER(@Tipo)))
              AND {AlcanceEmpresaClinica.PlantillaVisible}
            ORDER BY CASE WHEN f.form_idOrigen IS NOT NULL THEN 0
                          WHEN ISNULL(f.form_es_sistema, 0) = 1 THEN 1 ELSE 2 END, f.form_id ASC";
        var item = await _db.QueryFirstOrDefaultAsync<FormatoPlantillaDto>(sql, new { Tipo = tipo, Nombre = nombreContiene, UsuarioEmpresa = _session.IdUser });
        if (item is not null && !string.IsNullOrEmpty(item.FormArchivoHtml))
        {
            var nombreEmpresa = await ObtenerNombreEmpresaActivaAsync();
            item.FormArchivoHtml = ReemplazarMarcaSistemaPorEmpresa(
                CorregirCaracteresEspeciales(
                    item.FormArchivoHtml
                        .Replace("src=\"imagenes/", "src=\"/imagenes/")
                        .Replace("src='imagenes/", "src='/imagenes/")),
                nombreEmpresa);
        }
        return item;
    }

    public async Task<int> GuardarPlantillaFormatoAsync(int formId, string nombre, string html)
    {
        if (!_session.IsAuthenticated || string.IsNullOrWhiteSpace(html)) return 0;
        try
        {
            const string sql = $"""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @Empresa int = ({AlcanceEmpresaClinica.Empresa});
                IF @Empresa IS NULL THROW 51001, 'No hay una empresa activa.', 1;
                SELECT @Empresa = idEmpresa FROM dbo.EMPRESA WITH (UPDLOCK, HOLDLOCK) WHERE idEmpresa = @Empresa;
                DECLARE @Guardado int, @Tipo varchar(50) = 'PERSONALIZADO';
                IF @FormId > 0
                BEGIN
                    UPDATE f SET form_archivoHtml = @Html, form_nombre = COALESCE(NULLIF(@Nombre, ''), f.form_nombre),
                                 idEmpresa = @Empresa
                    FROM dbo.vt_formatos f WHERE f.form_id = @FormId
                        AND ISNULL(f.form_es_sistema, CASE WHEN f.form_id <= 8 THEN 1 ELSE 0 END) = 0
                        AND {AlcanceEmpresaClinica.PlantillaVisible};
                    IF @@ROWCOUNT > 0 SET @Guardado = @FormId;
                    ELSE
                    BEGIN
                        SELECT @Tipo = ISNULL(f.form_tipo, 'PERSONALIZADO')
                        FROM dbo.vt_formatos f WHERE f.form_id = @FormId AND f.idEmpresa IS NULL
                            AND ISNULL(f.form_es_sistema, CASE WHEN f.form_id <= 8 THEN 1 ELSE 0 END) = 1;
                        IF @@ROWCOUNT = 0 THROW 51002, 'La plantilla no pertenece a esta empresa.', 1;
                        SELECT @Guardado = form_id FROM dbo.vt_formatos
                        WHERE idEmpresa = @Empresa AND form_idOrigen = @FormId;
                        IF @Guardado IS NOT NULL
                            UPDATE dbo.vt_formatos SET form_archivoHtml = @Html,
                                form_nombre = COALESCE(NULLIF(@Nombre, ''), form_nombre)
                            WHERE idEmpresa = @Empresa AND form_id = @Guardado;
                    END;
                END;
                IF @Guardado IS NULL
                BEGIN
                    INSERT INTO dbo.vt_formatos (form_nombre, form_tipo, form_archivoHtml, form_es_sistema, idEmpresa, form_idOrigen)
                    VALUES (COALESCE(NULLIF(@Nombre, ''), 'Nueva plantilla'), @Tipo, @Html, 0, @Empresa, NULLIF(@FormId, 0));
                    SET @Guardado = CONVERT(int, SCOPE_IDENTITY());
                END;
                COMMIT;
                SELECT @Guardado;
                """;
            return await _db.ExecuteScalarAsync<int>(sql, new { FormId = formId, Nombre = nombre.Trim(), Html = html, UsuarioEmpresa = _session.IdUser });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al guardar plantilla formato form_id={FormId}", formId);
            return 0;
        }
    }

    public async Task<(bool Ok, string? Mensaje)> EliminarPlantillaFormatoAsync(int formId)
    {
        try
        {
            if (!_session.IsAuthenticated || formId <= 0)
                return (false, "Identificador de plantilla no vÃ¡lido.");

            var esSistema = await _db.ExecuteScalarAsync<int?>(
                "SELECT ISNULL(form_es_sistema, CASE WHEN form_id <= 8 THEN 1 ELSE 0 END) FROM vt_formatos f WHERE form_id = @FormId AND " + AlcanceEmpresaClinica.PlantillaVisible,
                new { FormId = formId, UsuarioEmpresa = _session.IdUser });

            if (esSistema == 1 || formId <= 8)
            {
                return (false, "Esta es una plantilla oficial predeterminada del sistema y estÃ¡ protegida contra eliminaciÃ³n.");
            }

            var filas = await _db.ExecuteAsync(
                "DELETE f FROM vt_formatos f WHERE form_id = @FormId AND ISNULL(form_es_sistema, 0) = 0 AND " + AlcanceEmpresaClinica.PlantillaVisible,
                new { FormId = formId, UsuarioEmpresa = _session.IdUser });
            if (filas > 0)
            {
                return (true, null);
            }
            return (false, "No se encontrÃ³ la plantilla para eliminar.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al eliminar plantilla formato form_id={FormId}", formId);
            return (false, "OcurriÃ³ un error al intentar eliminar la plantilla.");
        }
    }

    public static string CorregirCaracteresEspeciales(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;

        return texto
            .Replace("Numrica", "NumÃ©rica")
            .Replace("NUMRICA", "NUMÃ‰RICA");
    }

    public async Task<string> ProcesarPlantillaConDatosPacienteAsync(int formId, int nhcl, bool conservarCampos = false)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return string.Empty;
        var plantilla = await _db.ExecuteScalarAsync<string?>(
            "SELECT CAST(form_archivoHtml AS VARCHAR(MAX)) FROM vt_formatos f WHERE form_id = @FormId AND " + AlcanceEmpresaClinica.PlantillaVisible,
            new { FormId = formId, UsuarioEmpresa = _session.IdUser });

        if (string.IsNullOrWhiteSpace(plantilla))
        {
            plantilla = @"<h4>CONSENTIMIENTO INFORMADO</h4>
<p>Yo, <strong>[NOMBRECLIENTE]</strong>, con cÃ©dula de identidad NÂ° <strong>[CEDULA]</strong>, en calidad de propietario/responsable del paciente <strong>[MASCOTA]</strong> (NHCL #[NHCL]), autorizo al equipo mÃ©dico del centro veterinario la realizaciÃ³n de los procedimientos diagnÃ³sticos, anestÃ©sicos, quirÃºrgicos o terapÃ©uticos explicados.</p>
<p>Fecha: [FECHAPIE] | TelÃ©fono: [TELEFONOPIE]</p>";
        }

        var campos = await ObtenerCamposDocumentoAsync(nhcl);
        var nombreEmpresa = await ObtenerNombreEmpresaActivaAsync();
        var contenido = ReemplazarMarcaSistemaPorEmpresa(
            CorregirCaracteresEspeciales(plantilla)
                .Replace("src=\"imagenes/", "src=\"/imagenes/")
                .Replace("src='imagenes/", "src='/imagenes/"),
            nombreEmpresa);
        return System.Text.RegularExpressions.Regex.Replace(contenido, @"\[[A-Z]+\]", match =>
        {
            if (!campos.TryGetValue(match.Value, out var valor)) return match.Value;
            var texto = System.Net.WebUtility.HtmlEncode(valor);
            return conservarCampos
                ? $"<span data-hosvet-token=\"{match.Value}\" contenteditable=\"false\">{(texto.Length == 0 ? "â€”" : texto)}</span>"
                : texto;
        });
    }

    public async Task<Dictionary<string, string>> ObtenerCamposDocumentoAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        var datos = await _db.QueryFirstOrDefaultAsync<dynamic>(@"
            SELECT TOP 1
                RTRIM(ISNULL(p.mas_nombre, '')) AS Mascota,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Cedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS Celular,
                RTRIM(ISNULL(c.pa_telefono, '')) AS Telefono,
                RTRIM(ISNULL(c.pa_direccion, '')) AS Direccion,
                RTRIM(ISNULL(e.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                CASE 
                    WHEN UPPER(RTRIM(ISNULL(p.mas_sexo, ''))) = 'M' THEN 'Macho'
                    WHEN UPPER(RTRIM(ISNULL(p.mas_sexo, ''))) = 'H' THEN 'Hembra'
                    ELSE RTRIM(ISNULL(p.mas_sexo, ''))
                END AS Sexo,
                p.mas_fechanace AS FechaNacimiento,
                RTRIM(ISNULL(u.user_nombre, 'MÃ©dico Veterinario')) AS Medico
            FROM vt_pacientes p
            INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
            LEFT JOIN vt_ordenAtencion o ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
            WHERE p.mas_nhcl = @Nhcl
            ORDER BY o.ordenAten_id DESC", new { Nhcl = nhcl });

        string cliente = datos?.Cliente ?? "";
        string cedula = datos?.Cedula ?? "";
        string mascota = datos?.Mascota ?? "";
        string celular = datos?.Celular ?? "";
        string telefono = datos?.Telefono ?? "";
        string direccion = datos?.Direccion ?? "";
        string especie = datos?.Especie ?? "";
        string raza = datos?.Raza ?? "";
        string sexo = datos?.Sexo ?? "";
        string medico = datos?.Medico ?? "MÃ©dico Veterinario";
        string hoy = DateTime.Today.ToString("yyyy-MM-dd");

        string edadTexto = "";
        if (datos?.FechaNacimiento != null)
        {
            var fn = (DateTime)datos.FechaNacimiento;
            var hoyDt = DateTime.Today;
            int anios = hoyDt.Year - fn.Year;
            if (hoyDt.Month < fn.Month || (hoyDt.Month == fn.Month && hoyDt.Day < fn.Day)) anios--;
            int meses = (hoyDt.Month - fn.Month + 12) % 12;
            edadTexto = anios > 0 ? $"{anios}a {meses}m" : $"{meses} meses";
        }

        return new Dictionary<string, string>
        {
            ["[NOMBRECLIENTE]"] = cliente,
            ["[CLIENTE]"] = cliente,
            ["[CEDULA]"] = cedula,
            ["[MASCOTA]"] = mascota,
            ["[NOMBREMASCOTA]"] = mascota,
            ["[ESPECIE]"] = especie,
            ["[RAZA]"] = raza,
            ["[SEXO]"] = sexo,
            ["[EDAD]"] = edadTexto,
            ["[USUARIO]"] = medico,
            ["[MEDICO]"] = medico,
            ["[NOMBREPIE]"] = cliente,
            ["[CEDULAPIE]"] = cedula,
            ["[TELEFONOPIE]"] = celular,
            ["[CONVENSIONALPIE]"] = telefono,
            ["[FECHAPIE]"] = hoy,
            ["[FECHADIA]"] = hoy,
            ["[FECHA]"] = hoy,
            ["[NHCL]"] = nhcl.ToString(),
            ["[DIRECCION]"] = direccion,
        };
    }

    public async Task<List<AutorizacionClinicaDto>> ObtenerAutorizacionesPacienteAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        const string sql = $@"
            SELECT
                a.autorizacion_id AS AutorizacionId,
                ISNULL(a.autorizacion_nhcl, 0) AS Nhcl,
                ISNULL(a.autorizacion_orden, 0) AS Orden,
                ISNULL(a.autorizacion_cliente, 0) AS Cliente,
                ISNULL(a.autorizacion_iduser, 0) AS IdUser,
                ISNULL(a.autorizacion_fecha, GETDATE()) AS Fecha,
                ISNULL(a.autorizacion_documento, 'Consentimiento Informado') AS Documento,
                ISNULL(a.autorizacion_tipo, 'HDEV') AS Tipo,
                ISNULL(a.autorizacion_detalle, '') AS DetalleHtml,
                ISNULL(u.user_nombre, 'MÃ©dico') AS NombreMedico,
                a.autorizacion_archivo_url AS ArchivoUrl,
                a.autorizacion_archivo_nombre AS ArchivoNombre
            FROM vt_autorizaciones a
            LEFT JOIN vt_usuarios u ON a.autorizacion_iduser = u.user_numero
            WHERE a.autorizacion_nhcl = @Nhcl
              AND (ISNULL(a.autorizacion_orden, 0) = 0 OR a.autorizacion_orden IN ({AlcanceEmpresaClinica.Ordenes}))
            ORDER BY a.autorizacion_id DESC";

        var lista = await _db.QueryAsync<AutorizacionClinicaDto>(sql, new { Nhcl = nhcl, UsuarioEmpresa = _session.IdUser });
        return lista.ToList();
    }

    public async Task<bool> GuardarAutorizacionAsync(AutorizacionClinicaDto dto)
    {
        if (_session.IdUser != dto.IdUser || !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl, dto.Cliente)) return false;
        if (dto.Orden > 0) await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.Orden, dto.Nhcl);
        const string sql = @"
            INSERT INTO vt_autorizaciones (
                autorizacion_nhcl, autorizacion_fecha, autorizacion_iduser, autorizacion_cliente,
                autorizacion_detalle, autorizacion_orden, autorizacion_tipo, autorizacion_documento
            ) VALUES (
                @Nhcl, GETDATE(), @IdUser, @Cliente,
                @DetalleHtml, @Orden, @Tipo, @Documento
            );
            SELECT CAST(SCOPE_IDENTITY() AS INT);";

        string tipo = string.IsNullOrWhiteSpace(dto.Tipo) ? "HDEV" : dto.Tipo.Trim();
        if (tipo.Length > 50) tipo = tipo.Substring(0, 50);

        string doc = string.IsNullOrWhiteSpace(dto.Documento) ? "Consentimiento Informado" : dto.Documento.Trim();
        if (doc.Length > 150) doc = doc.Substring(0, 150);

        dto.AutorizacionId = await _db.QueryFirstOrDefaultAsync<int>(sql, new
        {
            dto.Nhcl,
            dto.IdUser,
            dto.Cliente,
            dto.DetalleHtml,
            dto.Orden,
            Tipo = tipo,
            Documento = doc
        });
        return dto.AutorizacionId > 0;
    }

    public async Task<bool> ActualizarDetalleAutorizacionAsync(int autorizacionId, string documento, string detalleHtml)
    {
        if (!_session.IsAuthenticated || autorizacionId <= 0 || string.IsNullOrWhiteSpace(detalleHtml)) return false;

        var doc = string.IsNullOrWhiteSpace(documento) ? "Consentimiento Informado de HospitalizaciÃ³n" : documento.Trim();
        if (doc.Length > 150) doc = doc.Substring(0, 150);

        var filas = await _db.ExecuteAsync($@"
            UPDATE vt_autorizaciones
            SET autorizacion_documento = @Documento,
                autorizacion_detalle = @DetalleHtml
            WHERE autorizacion_id = @AutorizacionId AND autorizacion_nhcl IN ({AlcanceEmpresaClinica.Pacientes})
              AND (ISNULL(autorizacion_orden, 0) = 0 OR autorizacion_orden IN ({AlcanceEmpresaClinica.Ordenes}))",
            new { AutorizacionId = autorizacionId, Documento = doc, DetalleHtml = detalleHtml, UsuarioEmpresa = _session.IdUser });

        return filas > 0;
    }

    private async Task AsegurarColumnasFallecimientoAltaAsync()
    {
        const string sql = @"
            IF OBJECT_ID('dbo.qvt_formulario_alta', 'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'fallecio') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD fallecio BIT NOT NULL CONSTRAINT DF_qvt_formulario_alta_fallecio DEFAULT (0);
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'fecha_fallecimiento') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD fecha_fallecimiento DATETIME NULL;
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'tipo_fallecimiento') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD tipo_fallecimiento NVARCHAR(120) NULL;
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'causa_fallecimiento') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD causa_fallecimiento NVARCHAR(300) NULL;
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'circunstancias_fallecimiento') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD circunstancias_fallecimiento NVARCHAR(MAX) NULL;
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'disposicion_cuerpo') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD disposicion_cuerpo NVARCHAR(150) NULL;
                IF COL_LENGTH('dbo.qvt_formulario_alta', 'observaciones_fallecimiento') IS NULL
                    ALTER TABLE dbo.qvt_formulario_alta ADD observaciones_fallecimiento NVARCHAR(MAX) NULL;
            END";
        await _db.ExecuteAsync(sql);
    }

    public async Task<FormularioAltaMedicaDto> ObtenerFormularioAltaAsync(int idOrden, int nhcl)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await AsegurarColumnasFallecimientoAltaAsync();

        const string sql = @"
            SELECT TOP 1
                id AS Id,
                ISNULL(idOrden, @IdOrden) AS IdOrden,
                ISNULL(nhcl, @Nhcl) AS Nhcl,
                ISNULL(fecha_ing, GETDATE()) AS FechaIng,
                ISNULL(usering, 0) AS UserIng,
                ISNULL(cuidadosgenerales, '') AS CuidadosGenerales,
                ISNULL(permitido, '') AS Permitido,
                ISNULL(nopermitido, '') AS NoPermitido,
                ISNULL(dieta, '') AS Dieta,
                ISNULL(medicacion, '') AS Medicacion,
                ISNULL(fallecio, 0) AS Fallecio,
                fecha_fallecimiento AS FechaFallecimiento,
                ISNULL(NULLIF(LTRIM(RTRIM(tipo_fallecimiento)), ''), 'Muerte natural / Paro cardiorrespiratorio') AS TipoFallecimiento,
                ISNULL(causa_fallecimiento, '') AS CausaFallecimiento,
                ISNULL(circunstancias_fallecimiento, '') AS CircunstanciasFallecimiento,
                ISNULL(NULLIF(LTRIM(RTRIM(disposicion_cuerpo)), ''), 'Entrega al tutor') AS DisposicionCuerpo,
                ISNULL(observaciones_fallecimiento, '') AS ObservacionesFallecimiento
            FROM qvt_formulario_alta
            WHERE idOrden = @IdOrden
            ORDER BY id DESC";

        var dto = await _db.QueryFirstOrDefaultAsync<FormularioAltaMedicaDto>(sql, new { IdOrden = idOrden, Nhcl = nhcl });
        return dto ?? new FormularioAltaMedicaDto { IdOrden = idOrden, Nhcl = nhcl };
    }

    public async Task<bool> GuardarFormularioAltaAsync(FormularioAltaMedicaDto dto, int idUsuario)
    {
        if (_session.IdUser != idUsuario) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden, dto.Nhcl);
        await AsegurarColumnasFallecimientoAltaAsync();
        dto.UserIng = idUsuario;
        var existeId = await _db.ExecuteScalarAsync<int?>(
            "SELECT TOP 1 id FROM qvt_formulario_alta WHERE idOrden = @IdOrden", new { dto.IdOrden });

        if (existeId.HasValue && existeId.Value > 0)
        {
            dto.Id = existeId.Value;
            await _db.ExecuteAsync(@"
                UPDATE qvt_formulario_alta SET
                    cuidadosgenerales = @CuidadosGenerales, permitido = @Permitido,
                    nopermitido = @NoPermitido, dieta = @Dieta, medicacion = @Medicacion,
                    fallecio = @Fallecio,
                    fecha_fallecimiento = @FechaFallecimiento,
                    tipo_fallecimiento = @TipoFallecimiento,
                    causa_fallecimiento = @CausaFallecimiento,
                    circunstancias_fallecimiento = @CircunstanciasFallecimiento,
                    disposicion_cuerpo = @DisposicionCuerpo,
                    observaciones_fallecimiento = @ObservacionesFallecimiento,
                    usering = @UserIng
                WHERE id = @Id", dto);
        }
        else
        {
            await _db.ExecuteAsync(@"
                INSERT INTO qvt_formulario_alta (
                    idOrden, nhcl, fecha_ing, usering, cuidadosgenerales, permitido, nopermitido, dieta, medicacion,
                    fallecio, fecha_fallecimiento, tipo_fallecimiento, causa_fallecimiento,
                    circunstancias_fallecimiento, disposicion_cuerpo, observaciones_fallecimiento
                ) VALUES (
                    @IdOrden, @Nhcl, GETDATE(), @UserIng, @CuidadosGenerales, @Permitido, @NoPermitido, @Dieta, @Medicacion,
                    @Fallecio, @FechaFallecimiento, @TipoFallecimiento, @CausaFallecimiento,
                    @CircunstanciasFallecimiento, @DisposicionCuerpo, @ObservacionesFallecimiento
                )", dto);
        }
        return true;
    }

    public async Task<(bool Ok, string Mensaje)> DarDeAltaOrdenAsync(FormularioAltaMedicaDto dto, int idUsuario)
    {
        if (dto.IdOrden <= 0)
            return (false, "Debe seleccionar una orden clínica válida antes de dar de alta.");

        try
        {
            if (dto.Fallecio && !dto.FechaFallecimiento.HasValue)
                dto.FechaFallecimiento = DateTime.Now;

            if (!await GuardarFormularioAltaAsync(dto, idUsuario))
                return (false, "La orden no está disponible para esta sesión.");

            var etapaAlta = dto.Fallecio ? "Fallecido / Alta" : "Alta Médica";

            // 1. Marcar cierre hospitalario y estado listo para facturar en vt_ordenAtencion
            await _db.ExecuteAsync(@"
                UPDATE dbo.vt_ordenAtencion
                SET cierrehospi = 'S',
                    ordenAten_estado = CASE WHEN ISNULL(ordenAten_estado, 'A') IN ('A', 'E') THEN 'T' ELSE ordenAten_estado END,
                    ordenAten_fechaProcesado = COALESCE(ordenAten_fechaProcesado, DATEADD(hour, -5, SYSUTCDATETIME())),
                    ordenAten_etapa = @EtapaAlta
                WHERE ordenAten_id = @IdOrden",
                new { dto.IdOrden, EtapaAlta = etapaAlta });

            // 2. Cerrar ingreso hospitalario activo (libera jaula automáticamente)
            await _db.ExecuteAsync(@"
                IF OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NOT NULL
                    UPDATE dbo.hvt_ingresoHospitalizacion
                    SET estado = 'I'
                    WHERE idOrden = @IdOrden AND estado = 'A';",
                new { dto.IdOrden });

            // 3. Cerrar monitoreo y verificación quirúrgica abiertos si existieran para esta orden
            await _db.ExecuteAsync(@"
                IF OBJECT_ID('dbo.hvt_cabMonitoreo', 'U') IS NOT NULL AND COL_LENGTH('dbo.hvt_cabMonitoreo', 'cierre') IS NOT NULL
                    UPDATE dbo.hvt_cabMonitoreo SET cierre = 'S' WHERE idOrden = @IdOrden AND ISNULL(cierre, 'N') <> 'S';
                IF OBJECT_ID('dbo.qvt_verificacion', 'U') IS NOT NULL AND COL_LENGTH('dbo.qvt_verificacion', 'cerrado') IS NOT NULL
                    UPDATE dbo.qvt_verificacion SET cerrado = 'S' WHERE fichamedr = @IdOrden AND ISNULL(cerrado, 'N') <> 'S';",
                new { dto.IdOrden });

            var detalleBitacora = dto.Fallecio
                ? $"{AltaClinica.BitacoraDefuncion}{dto.IdOrden} (NHCL #{dto.Nhcl})"
                : $"{AltaClinica.BitacoraAlta}{dto.IdOrden} (NHCL #{dto.Nhcl})";
            await _db.RegistrarBitacoraAsync(detalleBitacora, idUsuario);

            var msg = dto.Fallecio
                ? $"Registro de defunción y alta completados para la Orden #{await _folios.MostrarAsync("ORDEN", dto.IdOrden)}. Todos los gastos quedaron listos en Facturación."
                : $"Paciente dado de alta correctamente (Orden #{await _folios.MostrarAsync("ORDEN", dto.IdOrden)}). Todos los gastos quedaron listos en Facturación.";
            return (true, msg);
        }
        catch (Exception ex)
        {
            return (false, $"Error al dar de alta la orden: {ex.Message}");
        }
    }

    // ========================================================================
    // 7. APUNTES LONGITUDINALES A HISTORIAS CLINICAS (vt_apuntesahistorias)
    // ========================================================================
    public async Task<List<PacienteApunteHistoriaDto>> BuscarPacientesParaApuntesAsync(
        string filtro, string criterio)
    {
        filtro = filtro?.Trim() ?? string.Empty;
        criterio = criterio?.Trim().ToLowerInvariant() ?? "apellidos";
        if (!_session.IsAuthenticated || filtro.Length < 1) return [];

        const string sql = @"
            SELECT TOP 100
                ISNULL(p.mas_nhcl, 0) AS Nhcl,
                ISNULL(p.mas_idcliente, 0) AS IdCliente,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                LTRIM(RTRIM(ISNULL(c.pa_nombres, '') + ' ' + ISNULL(c.pa_apellidos, ''))) AS Propietario,
                RTRIM(ISNULL(c.pa_cedula, '')) AS Cedula,
                RTRIM(ISNULL(c.pa_movil, '')) AS Celular,
                RTRIM(ISNULL(c.pa_email, '')) AS Email,
                RTRIM(ISNULL(s.sexo, ISNULL(p.mas_sexo, ''))) AS Sexo,
                RTRIM(COALESCE(NULLIF(e.especie_descripcion, ''), NULLIF(cl.des_clas, ''), '')) AS Especie,
                RTRIM(COALESCE(NULLIF(r.des_raza, ''), NULLIF(nc.nombre_cientifico, ''), NULLIF(p.mas_otros, ''), '')) AS Raza,
                CASE WHEN RTRIM(ISNULL(p.mas_origen, 'M')) = 'M' THEN 'HDEV' ELSE 'TUERI' END AS Tipo,
                p.mas_fechanace AS FechaNacimiento
            FROM vt_pacientes p
            INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_sexo s ON RTRIM(p.mas_sexo) = RTRIM(s.id)
            LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN vt_razas r ON p.mas_raza = r.id_raza
            LEFT JOIN vt_clase cl ON p.tue_clase = cl.id_clas
            LEFT JOIN vt_nombres_cientificos nc ON p.tue_cientifico = nc.id
            WHERE ISNULL(p.mas_estado, 'A') = 'A'
              AND c.idEmpresa IN (" + AlcanceEmpresaClinica.Empresa + @")
              AND (
                   (@Criterio = 'todos' AND (
                        c.pa_nombres LIKE '%' + @Filtro + '%'
                     OR c.pa_apellidos LIKE '%' + @Filtro + '%'
                     OR LTRIM(RTRIM(ISNULL(c.pa_nombres, '') + ' ' + ISNULL(c.pa_apellidos, ''))) LIKE '%' + @Filtro + '%'
                     OR LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) LIKE '%' + @Filtro + '%'
                     OR c.pa_cedula LIKE '%' + @Filtro + '%'
                     OR p.mas_nombre LIKE '%' + @Filtro + '%'
                     OR CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE '%' + @Filtro + '%'
                   ))
                OR (@Criterio = 'nombres' AND c.pa_nombres LIKE '%' + @Filtro + '%')
                OR (@Criterio = 'apellidos' AND c.pa_apellidos LIKE '%' + @Filtro + '%')
                OR (@Criterio = 'cedula' AND c.pa_cedula LIKE '%' + @Filtro + '%')
                OR (@Criterio = 'paciente' AND p.mas_nombre LIKE '%' + @Filtro + '%')
                OR (@Criterio = 'nhcl' AND CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE '%' + @Filtro + '%')
              )
            ORDER BY p.mas_nombre, c.pa_apellidos, c.pa_nombres";

        try
        {
            var lista = await _db.QueryAsync<PacienteApunteHistoriaDto>(sql, new
            {
                Filtro = filtro,
                Criterio = criterio,
                UsuarioEmpresa = _session.IdUser
            });
            return lista.ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error buscando pacientes para apuntes de historia");
            throw;
        }
    }

    public async Task<List<ApunteHistoriaClinicaDto>> ObtenerApuntesHistoriaAsync(int nhcl)
    {
        if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, nhcl)) return [];
        const string sql = @"
            SELECT
                n.not_id AS Id,
                ISNULL(n.not_nhcl, @Nhcl) AS Nhcl,
                ISNULL(n.not_cliente, 0) AS IdCliente,
                ISNULL(n.not_iduser, 0) AS IdUsuario,
                ISNULL(n.not_fecha, GETDATE()) AS Fecha,
                ISNULL(CAST(n.not_observacion AS VARCHAR(MAX)), '') AS Observacion,
                RTRIM(ISNULL(u.user_nombre, 'Usuario no disponible')) AS RegistradoPor,
                RTRIM(ISNULL(n.not_tipo, 'HDEV')) AS Tipo
            FROM vt_notas n
            LEFT JOIN vt_usuarios u ON n.not_iduser = u.user_numero
            WHERE n.not_nhcl = @Nhcl AND ISNULL(n.not_estado, 'A') = 'A'
            ORDER BY n.not_fecha DESC, n.not_id DESC";

        var lista = await _db.QueryAsync<ApunteHistoriaClinicaDto>(sql, new { Nhcl = nhcl });
        return lista.ToList();
    }

    public async Task<(bool Ok, string? Mensaje)> AgregarApunteHistoriaAsync(
        ApunteHistoriaClinicaDto dto, int idUsuario)
    {
        if (_session.IdUser != idUsuario || !await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(_db, _session, dto.Nhcl, dto.IdCliente))
            return (false, "El paciente no está disponible para esta sesión.");
        if (dto.Nhcl <= 0 || dto.IdCliente <= 0)
            return (false, "Seleccione un paciente vÃ¡lido.");
        if (dto.Fecha == default)
            return (false, "Ingrese una fecha vÃ¡lida.");
        if (string.IsNullOrWhiteSpace(dto.Observacion))
            return (false, "No se puede ingresar un apunte en blanco.");

        var observacion = dto.Observacion.Trim().ToUpperInvariant();
        var tipo = string.IsNullOrWhiteSpace(dto.Tipo) ? "HDEV" : dto.Tipo.Trim().ToUpperInvariant();
        if (tipo.Length > 10) tipo = tipo[..10];

        try
        {
            await _db.ExecuteAsync(@"
                INSERT INTO vt_notas (
                    not_nhcl, not_fecha, not_iduser, not_cliente, not_estado, not_observacion, not_tipo
                ) VALUES (
                    @Nhcl, @Fecha, @IdUsuario, @IdCliente, 'A', @Observacion, @Tipo
                )", new
            {
                dto.Nhcl,
                Fecha = dto.Fecha,
                IdUsuario = idUsuario,
                dto.IdCliente,
                Observacion = observacion,
                Tipo = tipo
            });

            try
            {
                await _db.RegistrarBitacoraAsync($"Apunte agregado a historia NHCL #{dto.Nhcl}", idUsuario);
            }
            catch
            {
                // La bitacora no debe impedir el registro clinico.
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error guardando apunte para NHCL {Nhcl}", dto.Nhcl);
            return (false, "No se pudo guardar el apunte clÃ­nico.");
        }
    }

    public async Task<(bool Ok, string? Mensaje)> AnularApunteHistoriaAsync(int id, int idUsuario)
    {
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario) return (false, "La sesión no está autorizada.");
        if (id <= 0) return (false, "El apunte seleccionado no es vÃ¡lido.");
        try
        {
            var filas = await _db.ExecuteAsync($@"
                UPDATE vt_notas
                SET not_estado = 'I', not_elimina = @IdUsuario, not_fechadelete = GETDATE()
                WHERE not_id = @Id AND ISNULL(not_estado, 'A') = 'A' AND not_nhcl IN ({AlcanceEmpresaClinica.Pacientes})",
                new { Id = id, IdUsuario = idUsuario, UsuarioEmpresa = _session.IdUser });
            if (filas <= 0) return (false, "El apunte ya fue anulado o no existe.");

            try
            {
                await _db.RegistrarBitacoraAsync($"Apunte de historia anulado #{id}", idUsuario);
            }
            catch
            {
                // La bitacora no debe impedir la anulacion.
            }
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error anulando apunte de historia {Id}", id);
            return (false, "No se pudo anular el apunte clÃ­nico.");
        }
    }

    public async Task<List<FichaMedicaResumenLoteDto>> ObtenerAtencionesParaImpresionLoteAsync(int nhcl)
    {
        if (nhcl <= 0 || !_session.IsAuthenticated) return [];
        const string sql = $@"
            SELECT
                f.sec AS Sec,
                f.med_orden AS Orden,
                f.med_nhcl AS Nhcl,
                f.med_fecha AS Fecha,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                RTRIM(ISNULL(c.pa_nombres, '') + ' ' + ISNULL(c.pa_apellidos, '')) AS Cliente,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                RTRIM(ISNULL(e.es_descripcion, '')) AS Especialidad,
                RTRIM(ISNULL(f.med_motivo, '')) AS Motivo,
                ISNULL((SELECT STUFF((SELECT ', ' + RTRIM(CAST(dig_descripcion AS nvarchar(max)))
                                      FROM vt_diagnosticos
                                      WHERE dig_id_orden = f.med_orden
                                      FOR XML PATH ('')), 1, 2, '')), '') AS Diagnosticos,
                TRY_CONVERT(decimal(10,2), f.peso) AS Peso,
                TRY_CONVERT(decimal(10,2), f.temperatura) AS Temperatura,
                TRY_CONVERT(int, f.frecuenciacardiaca) AS FrecuenciaCardiaca
            FROM vt_fichamedica f
            INNER JOIN vt_pacientes p ON f.med_nhcl = p.mas_nhcl
            LEFT JOIN vt_clientes c ON f.med_cliente = c.pa_codigo
            LEFT JOIN vt_usuarios u ON f.med_iduser = u.user_numero
            LEFT JOIN vt_especialidades e ON f.med_especialidad = e.es_id
            WHERE f.med_nhcl = @Nhcl AND f.med_orden IN ({AlcanceEmpresaClinica.Ordenes})
            ORDER BY f.med_fecha DESC";

        try
        {
            return (await _db.QueryAsync<FichaMedicaResumenLoteDto>(sql, new { Nhcl = nhcl, UsuarioEmpresa = _session.IdUser })).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error consultando atenciones para impresiÃ³n por lotes NHCL {Nhcl}", nhcl);
            return [];
        }
    }

    private async Task AsegurarTablaOrdenesCirugiaAsync()
    {
        const string sql = @"
            IF OBJECT_ID('dbo.vt_cirugia_ordenes', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.vt_cirugia_ordenes (
                    sec INT IDENTITY(1,1) PRIMARY KEY,
                    cirO_id_orden INT NOT NULL,
                    cirO_nhcl INT NOT NULL,
                    cirO_idProdu INT NOT NULL DEFAULT(0),
                    cirO_codigo_principal VARCHAR(50) NULL,
                    cirO_descripcion NVARCHAR(300) NOT NULL,
                    cirO_observaciones NVARCHAR(500) NULL,
                    cirO_precio DECIMAL(18,2) NOT NULL DEFAULT(0),
                    cirO_estado VARCHAR(30) NOT NULL DEFAULT('PENDIENTE_CITA'),
                    cirO_fecha DATETIME NOT NULL DEFAULT(GETDATE()),
                    cirO_id_usuario INT NULL,
                    cirO_id_localidad INT NULL
                );
                CREATE INDEX IX_vt_cirugia_ordenes_orden ON dbo.vt_cirugia_ordenes (cirO_id_orden, cirO_nhcl);
                CREATE INDEX IX_vt_cirugia_ordenes_nhcl ON dbo.vt_cirugia_ordenes (cirO_nhcl, cirO_estado);
            END";
        await _db.ExecuteAsync(sql);
    }

    public async Task<List<OrdenCirugiaItemDto>> ObtenerCatalogoCirugiasAsync(string filtro = "")
    {
        const string sql = @"
            DECLARE @TieneCatCirugias BIT = CASE WHEN EXISTS (
                SELECT 1
                FROM VeterinariaFacturacion.dbo.PRODUCTO p0
                INNER JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t0 ON t0.IDTIPOPRODUCTO = p0.TIPO_PRODUCTO
                WHERE ISNULL(p0.ESTADO, 1) = 1
                  AND p0.IDUSUARIO IN @Titulares
                  AND UPPER(LTRIM(RTRIM(ISNULL(t0.DESCRIPCION, '')))) IN (N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA')
            ) THEN 1 ELSE 0 END;

            SELECT TOP (100)
                p.CODIGO AS IdProducto,
                ISNULL(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS VARCHAR(50))) AS CodigoPrincipal,
                RTRIM(ISNULL(p.NOMBRE, '')) AS DescripcionCirugia,
                CAST(ISNULL(p.VALOR_UNITARIO, 0) AS DECIMAL(18,2)) AS Precio
            FROM VeterinariaFacturacion.dbo.PRODUCTO p
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTOTIPO t ON t.IDTIPOPRODUCTO = p.TIPO_PRODUCTO
            WHERE ISNULL(p.ESTADO, 1) = 1
              AND p.IDUSUARIO IN @Titulares
              AND (
                    (@TieneCatCirugias = 1 AND UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) IN (N'CIRUGÍAS', N'CIRUGIAS', N'CIRUGÍA', N'CIRUGIA'))
                    OR
                    (@TieneCatCirugias = 0 AND (
                        UPPER(LTRIM(RTRIM(ISNULL(p.TIPOCOMPRAVENA, '')))) IN ('S', 'SERVICIO')
                        OR UPPER(LTRIM(RTRIM(ISNULL(t.DESCRIPCION, '')))) IN ('SERVICIOS', 'PROCEDIMIENTOS', N'CIRUGÍAS', N'CIRUGIAS')
                    ))
                  )
              AND (@Filtro = '' OR p.NOMBRE LIKE '%' + @Filtro + '%' OR ISNULL(p.CODIGO_PRINCIPAL, '') LIKE '%' + @Filtro + '%' OR CAST(p.CODIGO AS VARCHAR(20)) LIKE '%' + @Filtro + '%')
            ORDER BY p.NOMBRE;";

        var lista = await _db.QueryAsync<OrdenCirugiaItemDto>(sql, new { Filtro = (filtro ?? string.Empty).Trim(), Titulares = await AlcanceFacturacionVeterinaria.ObtenerTitularesAsync(_db, _session) });
        return lista.ToList();
    }

    public async Task<List<OrdenCirugiaItemDto>> ObtenerOrdenesCirugiaAsync(int idOrden, int nhcl)
    {
        if (idOrden <= 0 && nhcl <= 0) return [];
        await AsegurarTablaOrdenesCirugiaAsync();

        const string sql = @"
            SELECT
                sec AS Sec,
                cirO_id_orden AS IdOrden,
                cirO_nhcl AS Nhcl,
                cirO_idProdu AS IdProducto,
                ISNULL(cirO_codigo_principal, '') AS CodigoPrincipal,
                ISNULL(cirO_descripcion, '') AS DescripcionCirugia,
                ISNULL(cirO_observaciones, '') AS Observaciones,
                ISNULL(cirO_precio, 0) AS Precio,
                ISNULL(cirO_estado, 'PENDIENTE_CITA') AS Estado,
                ISNULL(cirO_fecha, GETDATE()) AS Fecha
            FROM dbo.vt_cirugia_ordenes
            WHERE cirO_id_orden = @IdOrden
              AND cirO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + @")
              AND (@Nhcl <= 0 OR cirO_nhcl = @Nhcl)
              AND ISNULL(cirO_estado, 'PENDIENTE_CITA') <> 'ANULADA'
            ORDER BY sec ASC;";

        var lista = await _db.QueryAsync<OrdenCirugiaItemDto>(sql, new
        {
            IdOrden = idOrden, Nhcl = nhcl, UsuarioEmpresa = _session.IsAuthenticated ? _session.IdUser : 0
        });
        return lista.ToList();
    }

    public async Task<List<OrdenCirugiaItemDto>> ObtenerOrdenesCirugiaPendientesAsync(int? nhcl = null)
    {
        await AsegurarTablaOrdenesCirugiaAsync();

        const string sql = @"
            SELECT TOP (60)
                co.sec AS Sec,
                co.cirO_id_orden AS IdOrden,
                co.cirO_nhcl AS Nhcl,
                co.cirO_idProdu AS IdProducto,
                ISNULL(co.cirO_codigo_principal, '') AS CodigoPrincipal,
                ISNULL(co.cirO_descripcion, '') AS DescripcionCirugia,
                ISNULL(co.cirO_observaciones, '') AS Observaciones,
                ISNULL(co.cirO_precio, 0) AS Precio,
                ISNULL(co.cirO_estado, 'PENDIENTE_CITA') AS Estado,
                ISNULL(co.cirO_fecha, GETDATE()) AS Fecha,
                RTRIM(ISNULL(p.mas_nombre, '')) AS PacienteNombre,
                LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) AS ClienteNombre
            FROM dbo.vt_cirugia_ordenes co
            INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = co.cirO_nhcl
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            WHERE ISNULL(co.cirO_estado, 'PENDIENTE_CITA') = 'PENDIENTE_CITA'
              AND co.cirO_id_orden IN (" + AlcanceEmpresaClinica.Ordenes + @")
              AND c.idEmpresa IN (" + AlcanceEmpresaClinica.Empresa + @")
              AND (@Nhcl IS NULL OR @Nhcl <= 0 OR co.cirO_nhcl = @Nhcl)
            ORDER BY co.sec DESC;";

        var lista = await _db.QueryAsync<OrdenCirugiaItemDto>(sql, new
        {
            Nhcl = nhcl, UsuarioEmpresa = _session.IsAuthenticated ? _session.IdUser : 0
        });
        return lista.ToList();
    }

    public async Task<bool> AgregarOrdenCirugiaAsync(OrdenCirugiaItemDto item, int idUsuario, int idLocalidad)
    {
        if (_session.IdUser != idUsuario || item.IdOrden <= 0 || item.Nhcl <= 0 || string.IsNullOrWhiteSpace(item.DescripcionCirugia))
            return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, item.IdOrden, item.Nhcl);

        await AsegurarTablaOrdenesCirugiaAsync();

        const string sql = @"
            INSERT INTO dbo.vt_cirugia_ordenes (
                cirO_id_orden, cirO_nhcl, cirO_idProdu, cirO_codigo_principal,
                cirO_descripcion, cirO_observaciones, cirO_precio, cirO_estado,
                cirO_fecha, cirO_id_usuario, cirO_id_localidad
            ) VALUES (
                @IdOrden, @Nhcl, @IdProducto, LEFT(ISNULL(@CodigoPrincipal, ''), 50),
                LEFT(@DescripcionCirugia, 300), LEFT(ISNULL(@Observaciones, ''), 500), @Precio, 'PENDIENTE_CITA',
                GETDATE(), @IdUsuario, (SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden)
            );";

        var filas = await _db.ExecuteAsync(sql, new
        {
            item.IdOrden,
            item.Nhcl,
            item.IdProducto,
            item.CodigoPrincipal,
            DescripcionCirugia = item.DescripcionCirugia.Trim(),
            Observaciones = (item.Observaciones ?? string.Empty).Trim(),
            item.Precio,
            IdUsuario = idUsuario
        });
        return filas > 0;
    }

    public async Task<bool> EliminarOrdenCirugiaAsync(int sec)
    {
        if (!_session.IsAuthenticated || sec <= 0) return false;
        await AsegurarTablaOrdenesCirugiaAsync();
        var filas = await _db.ExecuteAsync(
            $"UPDATE dbo.vt_cirugia_ordenes SET cirO_estado = 'ANULADA' WHERE sec = @Sec AND cirO_id_orden IN ({AlcanceEmpresaClinica.Ordenes});",
            new { Sec = sec, UsuarioEmpresa = _session.IdUser });
        return filas > 0;
    }
}
