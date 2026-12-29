using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Text;
using System.Text.Json;
using System.Globalization;

namespace HosvetKardex.Web.Services;

public interface IHospitalizacionService
{
    // Catálogos Hospitalización
    Task<List<CondicionHospitalDto>> ObtenerCondicionesAsync();
    Task<List<RitmoHorarioDto>> ObtenerRitmosHorariosAsync();

    // 1. Enfermería Signos Vitales y Balance Hídrico (vt_EnfermeriaSignos.aspx)
    Task<FormularioSignosEnfermeriaDto> CargarSignosEnfermeriaAsync(int idOrdenAtencion, int nhcl, int numFormulario = 1);
    Task GuardarSignosEnfermeriaAsync(FormularioSignosEnfermeriaDto dto, int idUsuario);
    Task<int> CrearNuevoFormularioSignosAsync(int idOrdenAtencion, int nhcl, int idUsuario);

    // 2. Ficha de Hospitalización 24h (Hosp_FichaHospitalizacion.aspx)
    Task<FichaHospitalizacionSheetDto> CargarFichaHospitalizacionAsync(int idOrden, int nhcl, int hoja = 1, int idUsuario = 0, bool incluirDetalle = false);
    Task GuardarFichaHospitalizacionAsync(FichaHospitalizacionSheetDto sheet, int idUsuario);
    Task<(bool Exito, string Mensaje)> RegistrarInfusionCalculadoraAsync(
        int idOrden, int nhcl, int hoja,
        string nombreInfusion, decimal pesoKg,
        int? codigoFarmaco, string? nombreFarmaco, decimal volumenFarmacoMl,
        int? codigoDiluyente, string? nombreDiluyente, decimal volumenDiluyenteMl,
        decimal velocidadMlHora, decimal volumenFinalMl, string dosisTexto, decimal duracionHoras,
        int idUsuario);
    Task<int> CrearNuevaHojaFichaAsync(int idOrden, int nhcl, int idUsuario);
    Task CerrarFichaHospitalizacionAsync(int idOrden);

    // 3. Monitoreo Hospitalario 24h (Hosp_Monitoreo.aspx)
    Task<MonitoreoHospitalarioSheetDto> CargarMonitoreoHospitalarioAsync(int idOrden, int nhcl, int hoja = 1, int idUsuario = 0);
    Task GuardarMonitoreoHospitalarioAsync(MonitoreoHospitalarioSheetDto sheet, int idUsuario);
    Task<int> CrearNuevaHojaMonitoreoAsync(int idOrden, int nhcl, int idUsuario);
    Task CerrarMonitoreoHospitalarioAsync(int idOrden);
    Task<(bool Exito, string Mensaje)> RegistrarMedicamentoMonitoreoAsync(MonitoreoMedInputModel input, int idUsuario, int idLocalidad);
    Task<bool> ActualizarMedicamentoMonitoreoAsync(int idRegistro, int idOrden, int nhcl, int cantidad, string indicaciones, string via);
    Task<bool> EliminarMedicamentoMonitoreoAsync(int idRegistro, int idOrden, int nhcl);

    // Notas importantes y Observaciones por hora compartidas
    Task AgregarNotaImportanteAsync(int idOrden, int nhcl, string observacion, string tipo, int idUsuario, int idLocalidad);
    Task EliminarNotaImportanteAsync(int idNota);
    Task AgregarObservacionHoraAsync(int idOrden, int nhcl, string hora, string observacion, int responsable, int idLocalidad);
    Task EliminarObservacionHoraAsync(int idObs);

    // 4. Bandeja e Ingreso a Hospitalización
    Task<List<OrdenHospitalizacionColaDto>> ObtenerColaHospitalizacionAsync(string? filtro = null, int? idLocalidad = null);
    Task<Dictionary<int, TiemposEtapasOrdenDto>> ObtenerTiemposEtapasOrdenesAsync(IEnumerable<int> idsOrdenes);
    Task<PrefacturacionResumenDto> ObtenerPrefacturacionAcumuladaAsync(int idOrden);
    Task<IngresoHospitalizacionDto> ObtenerIngresoHospitalizacionAsync(int idOrden, int nhcl);
    Task GuardarIngresoHospitalizacionAsync(IngresoHospitalizacionDto dto, int idUsuario);
    Task<(bool TieneDatosCirugia, bool TieneDatosHospitalizacion)> VerificarDatosModulosOrdenAsync(int idOrden, int nhcl);
    Task<(bool TienePreanestesia, bool TienePausaSeguridad)> ObtenerEstadoFlujoCirugiaAsync(int idOrden);
    Task<bool> ActualizarIndicacionesModalAsync(int idOrden, int nhcl, bool requiereCirugia, bool requiereHospitalizacion, int idUsuario);
    Task<bool> OrdenRequiereCirugiaAsync(int idOrden);

    // 5. Epicrisis
    Task<List<OrdenHospitalizacionColaDto>> ObtenerOrdenesParaEpicrisisAsync(int? idLocalidad = null);
    Task<EpicrisisResumenCompletoDto> ObtenerEpicrisisCompletaAsync(int idOrden, int nhcl);
    Task<bool> GuardarEpicrisisAsync(EpicrisisDto dto, int idUsuario);
}

public partial class HospitalizacionService : IHospitalizacionService
{
    private readonly ISqlDataService _db;
    private readonly IInventarioService _inventarioService;
    private readonly IFarmaciaService? _farmaciaService;
    private readonly ILogger<HospitalizacionService>? _logger;

    private static readonly ConcurrentDictionary<string, FormularioSignosEnfermeriaDto> _cacheSignosMemoria = new();
    private static readonly ConcurrentDictionary<(int? Empresa, int Orden), SortedSet<int>> _hojasPorOrden = new();
    private static volatile bool _ingresoSchemaVerificado;
    private static readonly SemaphoreSlim _ingresoSchemaLock = new(1, 1);

    private readonly SessionStateService _session;

    public HospitalizacionService(ISqlDataService db, IInventarioService inventarioService, SessionStateService session, ILogger<HospitalizacionService>? logger = null, IFarmaciaService? farmaciaService = null)
    {
        _session = session;
        _db = db;
        _inventarioService = inventarioService;
        _logger = logger;
        _farmaciaService = farmaciaService;
    }

    private static FormularioSignosEnfermeriaDto ClonarSignos(FormularioSignosEnfermeriaDto src)
    {
        return new FormularioSignosEnfermeriaDto
        {
            IdOrdenAtencion = src.IdOrdenAtencion,
            Nhcl = src.Nhcl,
            NumFormulario = src.NumFormulario,
            FormulariosDisponibles = new List<int>(src.FormulariosDisponibles ?? [1]),
            Fechas = src.Fechas?.Select(f => new EnfFechaDiaDto
            {
                Id = f.Id,
                Orden = f.Orden,
                Fecha = f.Fecha,
                DiasInternacion = f.DiasInternacion,
                DiasPostQuirurgico = f.DiasPostQuirurgico
            }).ToList() ?? [],
            SignosVitales = src.SignosVitales?.Select(s => new SignoVitalSlotDto
            {
                Id = s.Id,
                Orden = s.Orden,
                Pulso = s.Pulso,
                Temperatura = s.Temperatura,
                FrecuenciaRespiratoria = s.FrecuenciaRespiratoria,
                PresionSistolica = s.PresionSistolica,
                PresionDiastolica = s.PresionDiastolica
            }).ToList() ?? [],
            BalanceHidrico = src.BalanceHidrico?.Select(b => new EnfBalanceHidricoDiaDto
            {
                Id = b.Id,
                Orden = b.Orden,
                Parenteral = b.Parenteral,
                ViaOral = b.ViaOral,
                Orina = b.Orina,
                Drenaje = b.Drenaje,
                Otros = b.Otros
            }).ToList() ?? [],
            Mediciones = src.Mediciones?.Select(m => new EnfMedicionDiaDto
            {
                Id = m.Id,
                Orden = m.Orden,
                Peso = m.Peso,
                Talla = m.Talla,
                PerimetroAbdominal = m.PerimetroAbdominal,
                DietaIndicada = m.DietaIndicada,
                NumeroComidas = m.NumeroComidas,
                Aseo = m.Aseo ?? m.Banio,
                Banio = m.Banio ?? m.Aseo,
                Movilizacion = m.Movilizacion,
                Vendajes = m.Vendajes,
                CambioSonda = m.CambioSonda,
                Responsable = m.Responsable
            }).ToList() ?? []
        };
    }

    public async Task<List<CondicionHospitalDto>> ObtenerCondicionesAsync()
    {

        if (!_session.IsAuthenticated) return [];
        var res = (await _db.QueryAsync<CondicionHospitalDto>(
            $"SELECT id AS Id, RTRIM(condicion) AS Condicion FROM hvt_condicion WHERE ISNULL(estado, 'A')='A' AND (idEmpresa IS NULL OR idEmpresa IN ({AlcanceEmpresaClinica.Empresa})) ORDER BY id", new { UsuarioEmpresa = _session.IdUser })).ToList();
        return res;
    }

    public async Task<List<RitmoHorarioDto>> ObtenerRitmosHorariosAsync()
    {

        if (!_session.IsAuthenticated) return [];
        var res = (await _db.QueryAsync<RitmoHorarioDto>(
            $"SELECT id AS Id, RTRIM(des_ritmo) AS Des_Ritmo FROM hvt_ritmo WHERE ISNULL(estado, 'A')='A' AND (idEmpresa IS NULL OR idEmpresa IN ({AlcanceEmpresaClinica.Empresa})) ORDER BY id", new { UsuarioEmpresa = _session.IdUser })).ToList();
        return res;
    }

    private Task ValidarOrdenPacienteAsync(int idOrden, int nhcl) =>
        AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);

    // ========================================================================
    // 1. ENFERMERÍA SIGNOS VITALES Y BALANCE HÍDRICO
    // ========================================================================

    public async Task<FormularioSignosEnfermeriaDto> CargarSignosEnfermeriaAsync(int idOrdenAtencion, int nhcl, int numFormulario = 1)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrdenAtencion, nhcl);
        await ValidarOrdenPacienteAsync(idOrdenAtencion, nhcl);
        if (numFormulario <= 0) numFormulario = 1;

        string cacheKey = $"{_session.EmpresaId}_{idOrdenAtencion}_{numFormulario}";
        if (_cacheSignosMemoria.TryGetValue(cacheKey, out var cache))
        {
            var dtoCache = ClonarSignos(cache);
            if (_hojasPorOrden.TryGetValue((_session.EmpresaId, idOrdenAtencion), out var hojasCache))
            {
                lock (hojasCache)
                    dtoCache.FormulariosDisponibles = hojasCache.ToList();
            }
            return dtoCache;
        }

        var forms = new List<int>();
        const string sqlForms = @"
                SELECT DISTINCT numFormulario 
                FROM qvt_enfSignosVitales 
                WHERE idOrdenAtencion = @IdOrden AND tipo = 'SIGNOS' AND numFormulario IS NOT NULL
                ORDER BY numFormulario";

        forms = (await _db.QueryAsync<int>(sqlForms, new { IdOrden = idOrdenAtencion })).ToList();

        // Incluir las hojas registradas en el almacén en memoria
        if (_hojasPorOrden.TryGetValue((_session.EmpresaId, idOrdenAtencion), out var setHojas))
        {
            lock (setHojas)
            {
                foreach (var h in setHojas)
                {
                    if (!forms.Contains(h)) forms.Add(h);
                }
            }
        }

        if (forms.Count == 0)
            forms.Add(1);

        if (!forms.Contains(numFormulario))
            forms.Add(numFormulario);

        forms.Sort();
        _hojasPorOrden.AddOrUpdate(
            (_session.EmpresaId, idOrdenAtencion),
            _ => new SortedSet<int>(forms),
            (_, existentes) =>
            {
                lock (existentes)
                    foreach (var form in forms) existentes.Add(form);
                return existentes;
            });

        // 1. Intentar cargar desde base de datos
        bool encontradoEnDb = false;
        var fechasDb = new Dictionary<int, EnfFechaDiaDto>();
        var signosDb = new Dictionary<int, SignoVitalSlotDto>();
        var balanceDb = new Dictionary<int, EnfBalanceHidricoDiaDto>();
        var medicionesDb = new Dictionary<int, EnfMedicionDiaDto>();

        try
        {
            var param = new { IdOrden = idOrdenAtencion, NumForm = numFormulario };

            var tFechas = _db.QueryAsync<EnfFechaDiaDto>(@"
                SELECT sec AS Id, ISNULL(orden, 1) AS Orden, fecha AS Fecha,
                       TRY_CAST(diaInternacion AS INT) AS DiasInternacion,
                       TRY_CAST(diaPostquirurgico AS INT) AS DiasPostQuirurgico
                FROM qvt_enfFechas
                WHERE idOrdenAtencion = @IdOrden AND numFormulario = @NumForm AND tipo = 'SIGNOS'
                ORDER BY orden", param);

            var tSignos = _db.QueryAsync<SignoVitalSlotDto>(@"
                SELECT sec AS Id, ISNULL(orden, 1) AS Orden,
                       pulso AS Pulso,
                       temp AS Temperatura,
                       TRY_CAST(resp AS INT) AS FrecuenciaRespiratoria,
                       TRY_CAST(sistolica AS INT) AS PresionSistolica,
                       TRY_CAST(diastolica AS INT) AS PresionDiastolica
                FROM qvt_enfSignosVitales
                WHERE idOrdenAtencion = @IdOrden AND numFormulario = @NumForm AND tipo = 'SIGNOS'
                ORDER BY orden", param);

            var tBalance = _db.QueryAsync<EnfBalanceHidricoDiaDto>(@"
                SELECT sec AS Id, ISNULL(orden, 1) AS Orden,
                       TRY_CAST(parental AS decimal(10,2)) AS Parenteral,
                       TRY_CAST(oral AS decimal(10,2)) AS ViaOral,
                       TRY_CAST(orina AS decimal(10,2)) AS Orina,
                       TRY_CAST(drenaje AS decimal(10,2)) AS Drenaje,
                       TRY_CAST(otros AS decimal(10,2)) AS Otros
                FROM qvt_enfBalanceHidrico
                WHERE idOrdenAtencion = @IdOrden AND numFormulario = @NumForm AND tipo = 'SIGNOS'
                ORDER BY orden", param);

            var tMediciones = _db.QueryAsync<EnfMedicionDiaDto>(@"
                SELECT sec AS Id, ISNULL(orden, 1) AS Orden,
                       TRY_CAST(REPLACE(peso, ',', '.') AS decimal(10,2)) AS Peso,
                       dieta AS DietaIndicada,
                       numComidas AS NumeroComidas,
                       aseo AS Aseo,
                       aseo AS Banio,
                       actividadFisica AS Movilizacion,
                       recanalizacion AS Vendajes,
                       cambioSonda AS CambioSonda,
                       responsable AS Responsable
                FROM qvt_enfMediciones
                WHERE idOrdenAtencion = @IdOrden AND numFormulario = @NumForm AND tipo = 'SIGNOS'
                ORDER BY orden", param);

            await Task.WhenAll(tFechas, tSignos, tBalance, tMediciones);

            var listFechas = (await tFechas).ToList();
            var listSignos = (await tSignos).ToList();
            var listBalance = (await tBalance).ToList();
            var listMediciones = (await tMediciones).ToList();

            if (listFechas.Count > 0 || listSignos.Count > 0 || listBalance.Count > 0 || listMediciones.Count > 0)
            {
                encontradoEnDb = true;
                fechasDb = listFechas.GroupBy(x => x.Orden).ToDictionary(g => g.Key, g => g.First());
                signosDb = listSignos.GroupBy(x => x.Orden).ToDictionary(g => g.Key, g => g.First());
                balanceDb = listBalance.GroupBy(x => x.Orden).ToDictionary(g => g.Key, g => g.First());
                medicionesDb = listMediciones.GroupBy(x => x.Orden).ToDictionary(g => g.Key, g => g.First());
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("No se pudieron cargar los signos vitales desde SQL Server.", ex);
        }

        if (encontradoEnDb)
        {
            var dto = new FormularioSignosEnfermeriaDto
            {
                IdOrdenAtencion = idOrdenAtencion,
                Nhcl = nhcl,
                NumFormulario = numFormulario,
                FormulariosDisponibles = forms
            };

            for (int dia = 1; dia <= 9; dia++)
            {
                dto.Fechas.Add(fechasDb.TryGetValue(dia, out var f)
                    ? f
                    : new EnfFechaDiaDto { Orden = dia, Fecha = dia == 1 ? DateTime.Today : null, DiasInternacion = dia });
            }

            for (int slot = 1; slot <= 18; slot++)
            {
                dto.SignosVitales.Add(signosDb.TryGetValue(slot, out var s)
                    ? s
                    : new SignoVitalSlotDto { Orden = slot });
            }

            for (int dia = 1; dia <= 9; dia++)
            {
                dto.BalanceHidrico.Add(balanceDb.TryGetValue(dia, out var b)
                    ? b
                    : new EnfBalanceHidricoDiaDto { Orden = dia });
            }

            for (int idx = 1; idx <= 18; idx++)
            {
                dto.Mediciones.Add(medicionesDb.TryGetValue(idx, out var m)
                    ? m
                    : new EnfMedicionDiaDto { Orden = idx });
            }

            _cacheSignosMemoria[cacheKey] = ClonarSignos(dto);
            return dto;
        }

        // 2. Si no está en BD, verificar si ya fue guardado en memoria
        if (_cacheSignosMemoria.TryGetValue(cacheKey, out var guardadoEnMemoria))
        {
            var dtoMem = ClonarSignos(guardadoEnMemoria);
            dtoMem.FormulariosDisponibles = forms;
            return dtoMem;
        }

        // 3. Si no existe ni en BD ni en memoria, inicializar plantilla limpia de 9 días y 18 turnos
        var nuevo = new FormularioSignosEnfermeriaDto
        {
            IdOrdenAtencion = idOrdenAtencion,
            Nhcl = nhcl,
            NumFormulario = numFormulario,
            FormulariosDisponibles = forms
        };

        for (int dia = 1; dia <= 9; dia++)
        {
            nuevo.Fechas.Add(new EnfFechaDiaDto { Orden = dia, Fecha = dia == 1 ? DateTime.Today : null, DiasInternacion = dia });
            nuevo.BalanceHidrico.Add(new EnfBalanceHidricoDiaDto { Orden = dia });
        }

        for (int slot = 1; slot <= 18; slot++)
        {
            nuevo.SignosVitales.Add(new SignoVitalSlotDto { Orden = slot });
            nuevo.Mediciones.Add(new EnfMedicionDiaDto { Orden = slot });
        }

        _cacheSignosMemoria[cacheKey] = ClonarSignos(nuevo);
        return nuevo;
    }

    private static string? Inv(decimal? valor, string formato) =>
        valor?.ToString(formato, System.Globalization.CultureInfo.InvariantCulture);

    public async Task GuardarSignosEnfermeriaAsync(FormularioSignosEnfermeriaDto dto, int idUsuario)
    {
        await ValidarOrdenPacienteAsync(dto.IdOrdenAtencion, dto.Nhcl);
        if (dto.NumFormulario <= 0) dto.NumFormulario = 1;

        // Persistir todo el formulario en un único viaje a SQL Server.
        var sql = new StringBuilder(@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DELETE FROM qvt_enfFechas WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS';
            DELETE FROM qvt_enfSignosVitales WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS';
            DELETE FROM qvt_enfBalanceHidrico WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS';
            DELETE FROM qvt_enfMediciones WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS';");
        var parametros = new DynamicParameters(new
        {
            IdOrden = dto.IdOrdenAtencion,
            NumForm = dto.NumFormulario,
            ExpectedFechas = dto.Fechas.Count,
            ExpectedSignos = dto.SignosVitales.Count,
            ExpectedBalance = dto.BalanceHidrico.Count,
            ExpectedMediciones = dto.Mediciones.Count
        });

        if (dto.Fechas.Count > 0)
        {
            sql.Append(" INSERT INTO qvt_enfFechas (idOrdenAtencion,fecha,diaInternacion,diaPostquirurgico,orden,numFormulario,tipo) VALUES ");
            for (int i = 0; i < dto.Fechas.Count; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append($"(@IdOrden,@F{i}Fecha,@F{i}Internacion,@F{i}Post,@F{i}Orden,@NumForm,'SIGNOS')");
                var f = dto.Fechas[i];
                parametros.Add($"F{i}Fecha", f.Fecha);
                parametros.Add($"F{i}Internacion", f.DiasInternacion?.ToString());
                parametros.Add($"F{i}Post", f.DiasPostQuirurgico?.ToString());
                parametros.Add($"F{i}Orden", f.Orden);
            }
            sql.Append(';');
        }

        if (dto.SignosVitales.Count > 0)
        {
            sql.Append(" INSERT INTO qvt_enfSignosVitales (idOrdenAtencion,pulso,temp,resp,sistolica,diastolica,orden,numFormulario,tipo) VALUES ");
            for (int i = 0; i < dto.SignosVitales.Count; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append($"(@IdOrden,@S{i}Pulso,@S{i}Temp,@S{i}Resp,@S{i}Sis,@S{i}Dia,@S{i}Orden,@NumForm,'SIGNOS')");
                var s = dto.SignosVitales[i];
                parametros.Add($"S{i}Pulso", s.Pulso);
                parametros.Add($"S{i}Temp", s.Temperatura);
                parametros.Add($"S{i}Resp", s.FrecuenciaRespiratoria?.ToString());
                parametros.Add($"S{i}Sis", s.PresionSistolica?.ToString());
                parametros.Add($"S{i}Dia", s.PresionDiastolica?.ToString());
                parametros.Add($"S{i}Orden", s.Orden);
            }
            sql.Append(';');
        }

        if (dto.BalanceHidrico.Count > 0)
        {
            sql.Append(" INSERT INTO qvt_enfBalanceHidrico (idOrdenAtencion,parental,oral,totalIng,orina,drenaje,otros,totalElm,orden,numFormulario,tipo) VALUES ");
            for (int i = 0; i < dto.BalanceHidrico.Count; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append($"(@IdOrden,@B{i}Par,@B{i}Oral,@B{i}Ing,@B{i}Orina,@B{i}Dren,@B{i}Otros,@B{i}Elm,@B{i}Orden,@NumForm,'SIGNOS')");
                var b = dto.BalanceHidrico[i];
                parametros.Add($"B{i}Par", Inv(b.Parenteral, "0.0"));
                parametros.Add($"B{i}Oral", Inv(b.ViaOral, "0.0"));
                parametros.Add($"B{i}Ing", Inv(b.TotalIngresos, "0.0"));
                parametros.Add($"B{i}Orina", Inv(b.Orina, "0.0"));
                parametros.Add($"B{i}Dren", Inv(b.Drenaje, "0.0"));
                parametros.Add($"B{i}Otros", Inv(b.Otros, "0.0"));
                parametros.Add($"B{i}Elm", Inv(b.TotalEliminaciones, "0.0"));
                parametros.Add($"B{i}Orden", b.Orden);
            }
            sql.Append(';');
        }

        if (dto.Mediciones.Count > 0)
        {
            sql.Append(" INSERT INTO qvt_enfMediciones (idOrdenAtencion,peso,dieta,numComidas,aseo,actividadFisica,recanalizacion,cambioSonda,responsable,orden,numFormulario,tipo) VALUES ");
            for (int i = 0; i < dto.Mediciones.Count; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append($"(@IdOrden,@M{i}Peso,@M{i}Dieta,@M{i}Comidas,@M{i}Aseo,@M{i}Mov,@M{i}Vend,@M{i}Sonda,@M{i}Resp,@M{i}Orden,@NumForm,'SIGNOS')");
                var m = dto.Mediciones[i];
                parametros.Add($"M{i}Peso", Inv(m.Peso, "0.00"));
                parametros.Add($"M{i}Dieta", m.DietaIndicada);
                parametros.Add($"M{i}Comidas", m.NumeroComidas);
                parametros.Add($"M{i}Aseo", string.IsNullOrWhiteSpace(m.Banio) ? m.Aseo : m.Banio);
                parametros.Add($"M{i}Mov", m.Movilizacion);
                parametros.Add($"M{i}Vend", m.Vendajes);
                parametros.Add($"M{i}Sonda", m.CambioSonda);
                parametros.Add($"M{i}Resp", m.Responsable);
                parametros.Add($"M{i}Orden", m.Orden);
            }
            sql.Append(';');
        }

        sql.Append(@"
            IF (SELECT COUNT(*) FROM qvt_enfFechas WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS') <> @ExpectedFechas
               OR (SELECT COUNT(*) FROM qvt_enfSignosVitales WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS') <> @ExpectedSignos
               OR (SELECT COUNT(*) FROM qvt_enfBalanceHidrico WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS') <> @ExpectedBalance
               OR (SELECT COUNT(*) FROM qvt_enfMediciones WHERE idOrdenAtencion=@IdOrden AND numFormulario=@NumForm AND tipo='SIGNOS') <> @ExpectedMediciones
            BEGIN
                ROLLBACK TRANSACTION;
                THROW 51000, 'La hoja no se guardó completa en la base de datos.', 1;
            END;
            COMMIT TRANSACTION;");
        await _db.ExecuteAsync(sql.ToString(), parametros);

        _hojasPorOrden.AddOrUpdate(
            (_session.EmpresaId, dto.IdOrdenAtencion),
            _ => new SortedSet<int> { dto.NumFormulario },
            (_, set) => { lock (set) { set.Add(dto.NumFormulario); } return set; });
        string key = $"{_session.EmpresaId}_{dto.IdOrdenAtencion}_{dto.NumFormulario}";
        _cacheSignosMemoria[key] = ClonarSignos(dto);

        try
        {
            await _db.RegistrarBitacoraAsync(
                $"Guardó Signos Vitales y Balance Hídrico Orden={dto.IdOrdenAtencion} Form={dto.NumFormulario}",
                idUsuario, "vt_EnfermeriaSignos");
        }
        catch { }
    }

    public async Task<int> CrearNuevoFormularioSignosAsync(int idOrdenAtencion, int nhcl, int idUsuario)
    {
        await ValidarOrdenPacienteAsync(idOrdenAtencion, nhcl);

        int maxForm = 0;
        maxForm = await _db.ExecuteScalarAsync<int?>(@"
                SELECT MAX(numFormulario) FROM qvt_enfSignosVitales 
                WHERE idOrdenAtencion = @IdOrden AND tipo = 'SIGNOS'",
                new { IdOrden = idOrdenAtencion }) ?? 0;

        if (_hojasPorOrden.TryGetValue((_session.EmpresaId, idOrdenAtencion), out var setHojas))
        {
            lock (setHojas)
            {
                if (setHojas.Count > 0)
                {
                    int maxMem = setHojas.Max();
                    if (maxMem > maxForm) maxForm = maxMem;
                }
            }
        }

        int nuevoNum = Math.Max(1, maxForm + 1);
        var nuevoDto = new FormularioSignosEnfermeriaDto
        {
            IdOrdenAtencion = idOrdenAtencion,
            Nhcl = nhcl,
            NumFormulario = nuevoNum
        };

        for (int i = 1; i <= 9; i++)
        {
            nuevoDto.Fechas.Add(new EnfFechaDiaDto { Orden = i, Fecha = i == 1 ? DateTime.Today : null, DiasInternacion = i });
            nuevoDto.BalanceHidrico.Add(new EnfBalanceHidricoDiaDto { Orden = i });
        }
        for (int i = 1; i <= 18; i++)
        {
            nuevoDto.SignosVitales.Add(new SignoVitalSlotDto { Orden = i });
            nuevoDto.Mediciones.Add(new EnfMedicionDiaDto { Orden = i });
        }

        await GuardarSignosEnfermeriaAsync(nuevoDto, idUsuario);
        return nuevoNum;
    }
// ========================================================================
    // 2. FICHA DE HOSPITALIZACIÓN 24 HORAS (Hosp_FichaHospitalizacion.aspx)
    // ========================================================================

    public async Task<FichaHospitalizacionSheetDto> CargarFichaHospitalizacionAsync(int idOrden, int nhcl, int hoja = 1, int idUsuario = 0, bool incluirDetalle = false)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await ValidarOrdenPacienteAsync(idOrden, nhcl);
        if (hoja <= 0) hoja = 1;

        var hojas = new List<int> { 1 };
        string medico = string.Empty;
        string cierre = "N";
        var b1 = new List<FichaBloque1MedicacionDto>();
        var b2 = new List<FichaBloque2AlimentacionDto>();
        var b3 = new List<FichaBloque3FluidoterapiaDto>();
        var notas = new List<NotaImportanteDto>();

        try
        {
            var countExist = await _db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM hvt_bloque1ficha WHERE idorden = @IdOrden AND nhcl = @Nhcl",
                new { IdOrden = idOrden, Nhcl = nhcl });

            if (countExist == 0)
            {
                await InicializarHojaFichaAsync(idOrden, nhcl, 1, idUsuario);
            }

            hojas = (await _db.QueryAsync<int>(@"
                SELECT DISTINCT ISNULL(hoja, 1) FROM hvt_bloque1ficha 
                WHERE idorden = @IdOrden AND nhcl = @Nhcl ORDER BY 1",
                new { IdOrden = idOrden, Nhcl = nhcl })).ToList();

            if (hojas.Count == 0) hojas.Add(1);
            if (!hojas.Contains(hoja)) hoja = hojas.First();

            var param = new { IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja };

            var tCab = _db.QueryFirstOrDefaultAsync<(string Medico, string Cierre)>(@"
                SELECT ISNULL(u.user_nombre, '') AS Medico, ISNULL(o.cierrehospi, 'N') AS Cierre
                FROM vt_ordenAtencion o
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                WHERE o.ordenAten_id = @IdOrden", new { IdOrden = idOrden });

            var tB1 = _db.QueryAsync<FichaBloque1MedicacionDto>(@"
                SELECT id AS Id, ISNULL(fila, 1) AS Fila, idorden AS IdOrden, nhcl AS Nhcl, ISNULL(hoja, 1) AS Hoja,
                       fecha AS Fecha, responsable AS Responsable, medicacion AS Medicacion,
                       TRY_CAST(mgkg AS decimal(18,2)) AS MgKg, TRY_CAST(ml AS decimal(18,2)) AS Ml,
                       via AS Via, ritmo AS Ritmo, condicion AS Condicion,
                       TRY_CAST(peso AS decimal(18,2)) AS Peso, dia AS Dia,
                       txt7 AS Txt7, txt8 AS Txt8, txt9 AS Txt9, txt10 AS Txt10, txt11 AS Txt11, txt12 AS Txt12,
                       txt13 AS Txt13, txt14 AS Txt14, txt15 AS Txt15, txt16 AS Txt16, txt17 AS Txt17, txt18 AS Txt18,
                       txt19 AS Txt19, txt20 AS Txt20, txt21 AS Txt21, txt22 AS Txt22, txt23 AS Txt23, txt24 AS Txt24,
                       txt1 AS Txt1, txt2 AS Txt2, txt3 AS Txt3, txt4 AS Txt4, txt5 AS Txt5, txt6 AS Txt6
                FROM hvt_bloque1ficha
                WHERE idorden = @IdOrden AND nhcl = @Nhcl AND hoja = @Hoja
                ORDER BY fila", param);

            var tB2 = _db.QueryAsync<FichaBloque2AlimentacionDto>(@"
                SELECT id AS Id, ISNULL(fila, 1) AS Fila, idorden AS IdOrden, nhcl AS Nhcl, ISNULL(hoja, 1) AS Hoja,
                       fecha AS Fecha, responsable AS Responsable, alimentacion AS Alimentacion,
                       TRY_CAST(cald AS decimal(18,2)) AS Cald, TRY_CAST(calv AS decimal(18,2)) AS Calv,
                       gr AS Gr, ritmo AS Ritmo, condicion AS Condicion,
                       TRY_CAST(peso AS decimal(18,2)) AS Peso, dia AS Dia,
                       txt7 AS Txt7, txt8 AS Txt8, txt9 AS Txt9, txt10 AS Txt10, txt11 AS Txt11, txt12 AS Txt12,
                       txt13 AS Txt13, txt14 AS Txt14, txt15 AS Txt15, txt16 AS Txt16, txt17 AS Txt17, txt18 AS Txt18,
                       txt19 AS Txt19, txt20 AS Txt20, txt21 AS Txt21, txt22 AS Txt22, txt23 AS Txt23, txt24 AS Txt24,
                       txt1 AS Txt1, txt2 AS Txt2, txt3 AS Txt3, txt4 AS Txt4, txt5 AS Txt5, txt6 AS Txt6
                FROM hvt_bloque2ficha
                WHERE idorden = @IdOrden AND nhcl = @Nhcl AND hoja = @Hoja
                ORDER BY fila", param);

            var tB3 = _db.QueryAsync<FichaBloque3FluidoterapiaDto>(@"
                SELECT id AS Id, ISNULL(fila, 1) AS Fila, idorden AS IdOrden, nhcl AS Nhcl, ISNULL(hoja, 1) AS Hoja,
                       fecha AS Fecha, responsable AS Responsable, fluidoterapia AS Fluidoterapia,
                       mpd AS Mpd, mldia AS MlDia, mlh AS MlH, gotas AS Gotas,
                       condicion AS Condicion, TRY_CAST(peso AS decimal(18,2)) AS Peso, dia AS Dia,
                       txt7 AS Txt7, txt8 AS Txt8, txt9 AS Txt9, txt10 AS Txt10, txt11 AS Txt11, txt12 AS Txt12,
                       txt13 AS Txt13, txt14 AS Txt14, txt15 AS Txt15, txt16 AS Txt16, txt17 AS Txt17, txt18 AS Txt18,
                       txt19 AS Txt19, txt20 AS Txt20, txt21 AS Txt21, txt22 AS Txt22, txt23 AS Txt23, txt24 AS Txt24,
                       txt1 AS Txt1, txt2 AS Txt2, txt3 AS Txt3, txt4 AS Txt4, txt5 AS Txt5, txt6 AS Txt6
                FROM hvt_bloque3ficha
                WHERE idorden = @IdOrden AND nhcl = @Nhcl AND hoja = @Hoja
                ORDER BY fila", param);

            var tNotas = _db.QueryAsync<NotaImportanteDto>(@"
                SELECT id AS Id, idOrden AS IdOrden, ISNULL(nhcl, 0) AS Nhcl, ISNULL(hora, '') AS Hora,
                       ISNULL(fecha, GETDATE()) AS Fecha, ISNULL(observacion, '') AS Observacion, ISNULL(tipo, 'I') AS Tipo
                FROM hvt_importante
                WHERE estado = 'A' AND idOrden = @IdOrden AND ISNULL(nhcl, 0) = @Nhcl AND tipo IN ('I', 'O')
                ORDER BY id DESC", new { IdOrden = idOrden, Nhcl = nhcl });

            await Task.WhenAll(tCab, tB1, tB2, tB3, tNotas);

            var cabOrden = await tCab;
            medico = cabOrden.Medico ?? string.Empty;
            cierre = cabOrden.Cierre ?? "N";
            b1 = (await tB1).ToList();
            b2 = (await tB2).ToList();
            b3 = (await tB3).ToList();
            notas = (await tNotas).ToList();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("No se pudo cargar la ficha de hospitalización desde SQL Server.", ex);
        }

        if (b1.Count == 0)
            b1 = Enumerable.Range(1, 12).Select(i => new FichaBloque1MedicacionDto { Fila = i, IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja }).ToList();
        if (b2.Count == 0)
            b2 = Enumerable.Range(1, 5).Select(i => new FichaBloque2AlimentacionDto { Fila = i, IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja }).ToList();
        if (b3.Count == 0)
            b3 = Enumerable.Range(1, 7).Select(i => new FichaBloque3FluidoterapiaDto { Fila = i, IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja }).ToList();

        DetalleFichaHospitalizacion? detalle = null;
        if (incluirDetalle)
        {
            var datos = await _db.QueryFirstOrDefaultAsync<string>(
                "SELECT datos FROM dbo.hvt_ficha_hospitalizacion_detalle WHERE idorden=@IdOrden AND nhcl=@Nhcl AND hoja=@Hoja",
                new { IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja });
            detalle = datos is null ? new() : JsonSerializer.Deserialize<DetalleFichaHospitalizacion>(datos) ?? new();
            detalle.IntegrarFluidoterapia(b3);
        }

        var primera = b1.FirstOrDefault();

        return new FichaHospitalizacionSheetDto
        {
            IdOrden = idOrden,
            Nhcl = nhcl,
            Hoja = hoja,
            Fecha = primera?.Fecha ?? DateTime.Today,
            CondicionId = primera?.Condicion,
            Peso = primera?.Peso,
            DiasHospitalizacion = primera?.Dia ?? hoja,
            MedicoResponsable = medico,
            Cerrada = string.Equals(cierre.Trim(), "S", StringComparison.OrdinalIgnoreCase),
            HojasDisponibles = hojas,
            DetalleActualizado = detalle,
            Bloque1Medicacion = b1,
            Bloque2Alimentacion = b2,
            Bloque3Fluidoterapia = b3,
            NotasImportantes = notas.Where(n => n.Tipo == "I").ToList(),
            ObservacionesGenerales = notas.Where(n => n.Tipo == "O").ToList()
        };
    }

    private async Task InicializarHojaFichaAsync(int idOrden, int nhcl, int hoja, int idUsuario)
    {
        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            INSERT INTO hvt_bloque1ficha (fila, idorden, nhcl, hoja, fecha, dia, responsable)
            SELECT v.fila, @IdOrden, @Nhcl, @Hoja, CAST(GETDATE() AS date), @Hoja, @Resp
            FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12)) v(fila)
            WHERE NOT EXISTS (
                SELECT 1 FROM hvt_bloque1ficha x
                WHERE x.idorden=@IdOrden AND x.nhcl=@Nhcl AND ISNULL(x.hoja,1)=@Hoja AND x.fila=v.fila);

            INSERT INTO hvt_bloque2ficha (fila, idorden, nhcl, hoja, fecha, dia, responsable)
            SELECT v.fila, @IdOrden, @Nhcl, @Hoja, CAST(GETDATE() AS date), @Hoja, @Resp
            FROM (VALUES (1),(2),(3),(4),(5)) v(fila)
            WHERE NOT EXISTS (
                SELECT 1 FROM hvt_bloque2ficha x
                WHERE x.idorden=@IdOrden AND x.nhcl=@Nhcl AND ISNULL(x.hoja,1)=@Hoja AND x.fila=v.fila);

            INSERT INTO hvt_bloque3ficha (fila, idorden, nhcl, hoja, fecha, dia, responsable)
            SELECT v.fila, @IdOrden, @Nhcl, @Hoja, CAST(GETDATE() AS date), @Hoja, @Resp
            FROM (VALUES (1),(2),(3),(4),(5),(6),(7)) v(fila)
            WHERE NOT EXISTS (
                SELECT 1 FROM hvt_bloque3ficha x
                WHERE x.idorden=@IdOrden AND x.nhcl=@Nhcl AND ISNULL(x.hoja,1)=@Hoja AND x.fila=v.fila);

            COMMIT TRANSACTION;";

        await _db.ExecuteAsync(sql, new { IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja, Resp = idUsuario });
    }

    public async Task<int> CrearNuevaHojaFichaAsync(int idOrden, int nhcl, int idUsuario)
    {
        await ValidarOrdenPacienteAsync(idOrden, nhcl);

        var maxHoja = await _db.ExecuteScalarAsync<int?>(
            "SELECT MAX(hoja) FROM hvt_bloque1ficha WHERE idorden = @IdOrden AND nhcl = @Nhcl",
            new { IdOrden = idOrden, Nhcl = nhcl }) ?? 0;

        int nuevaHoja = maxHoja + 1;
        await InicializarHojaFichaAsync(idOrden, nhcl, nuevaHoja, idUsuario);
        return nuevaHoja;
    }

    public async Task GuardarFichaHospitalizacionAsync(FichaHospitalizacionSheetDto sheet, int idUsuario)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (sheet.IdOrden <= 0 || sheet.Nhcl <= 0 || sheet.Hoja <= 0)
            throw new ArgumentException("La orden, NHCL y hoja son obligatorios para guardar la ficha.");
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, sheet.IdOrden, sheet.Nhcl);
        await ValidarOrdenPacienteAsync(sheet.IdOrden, sheet.Nhcl);
        if (sheet.DiasHospitalizacion <= 0)
            throw new ArgumentException("El día de hospitalización debe ser mayor que cero.");
        if (sheet.Peso is < 0)
            throw new ArgumentException("El peso no puede ser negativo.");
        if (sheet.Bloque1Medicacion.Any(x => x.MgKg is < 0 || x.Ml is < 0) ||
            sheet.Bloque2Alimentacion.Any(x => x.Cald is < 0 || x.Calv is < 0 || EsNumeroNegativo(x.Gr)) ||
            sheet.Bloque3Fluidoterapia.Any(x => EsNumeroNegativo(x.Mpd) || EsNumeroNegativo(x.MlDia) || EsNumeroNegativo(x.MlH) || EsNumeroNegativo(x.Gotas)))
            throw new ArgumentException("La ficha de hospitalización no admite cantidades negativas.");

        ValidarFilas(sheet.Bloque1Medicacion, 12, "medicación");
        ValidarFilas(sheet.Bloque2Alimentacion, 5, "alimentación");
        ValidarFilas(sheet.Bloque3Fluidoterapia, 7, "fluidoterapia");

        var sql = new StringBuilder();
        sql.Append("""
            IF EXISTS (SELECT 1 FROM vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                       WHERE ordenAten_id=@IdOrden AND cierrehospi='S')
                THROW 50002, 'La ficha de hospitalización está cerrada.', 1;
            """);
        var parametros = new DynamicParameters(new
        {
            sheet.IdOrden,
            sheet.Nhcl,
            sheet.Hoja,
            sheet.Fecha,
            sheet.CondicionId,
            sheet.Peso,
            sheet.DiasHospitalizacion,
            Resp = idUsuario
        });

        AgregarActualizacionBloque(sql, parametros, "hvt_bloque1ficha", "B1", sheet.Bloque1Medicacion,
        [
            ("medicacion", "Medicacion"), ("mgkg", "MgKg"), ("ml", "Ml"),
            ("via", "Via"), ("ritmo", "Ritmo")
        ]);
        AgregarActualizacionBloque(sql, parametros, "hvt_bloque2ficha", "B2", sheet.Bloque2Alimentacion,
        [
            ("alimentacion", "Alimentacion"), ("cald", "Cald"), ("calv", "Calv"),
            ("gr", "Gr"), ("ritmo", "Ritmo")
        ]);
        if (sheet.DetalleActualizado is null)
        {
            AgregarActualizacionBloque(sql, parametros, "hvt_bloque3ficha", "B3", sheet.Bloque3Fluidoterapia,
            [
                ("fluidoterapia", "Fluidoterapia"), ("mpd", "Mpd"), ("mldia", "MlDia"),
                ("mlh", "MlH"), ("gotas", "Gotas")
            ]);
        }
        await using var connection = await _db.OpenConnectionAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        var revision = await SincronizarConsumosFichaAsync(connection, transaction, sheet, idUsuario);

        if (sheet.DetalleActualizado is { } detalle)
        {
            parametros.Add("DetalleFicha", JsonSerializer.Serialize(new DetalleFichaHospitalizacion
            {
                Valores = detalle.Valores,
                ProductosCatalogo = detalle.ProductosCatalogo,
                InfusionesBloqueadas = detalle.InfusionesBloqueadas,
                FluidoterapiaIntegrada = detalle.FluidoterapiaIntegrada,
                FilasPlanFluidoterapia = detalle.FilasPlanFluidoterapia,
                FilasInfusiones = detalle.FilasInfusiones,
                Revision = revision
            }));
            sql.Append("""
                UPDATE dbo.hvt_ficha_hospitalizacion_detalle WITH (UPDLOCK, HOLDLOCK)
                SET datos=@DetalleFicha
                WHERE idorden=@IdOrden AND nhcl=@Nhcl AND hoja=@Hoja;
                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.hvt_ficha_hospitalizacion_detalle (idorden, nhcl, hoja, datos)
                    VALUES (@IdOrden, @Nhcl, @Hoja, @DetalleFicha);
                """);
        }

        await connection.ExecuteAsync(sql.ToString(), parametros, transaction, commandTimeout: 30);
        await transaction.CommitAsync();
        if (sheet.DetalleActualizado is { } detalleGuardado)
        {
            detalleGuardado.Revision = revision;
            _inventarioService.InvalidarCacheCatalogo();
        }

        await _db.RegistrarBitacoraAsync(
            $"Guardó Ficha Hospitalización Orden={sheet.IdOrden} Hoja={sheet.Hoja}",
            idUsuario, "Hosp_FichaHospitalizacion");
    }

    private static bool EsNumeroNegativo(string? valor) =>
        !string.IsNullOrWhiteSpace(valor) &&
        (decimal.TryParse(valor, NumberStyles.Number, CultureInfo.CurrentCulture, out var numero) ||
         decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out numero)) &&
        numero < 0;

    private static void ValidarFilas<T>(IReadOnlyCollection<T> filas, int cantidadEsperada, string bloque)
        where T : Matriz24HorasBaseDto
    {
        if (filas.Count != cantidadEsperada || filas.Select(x => x.Fila).Distinct().Count() != cantidadEsperada)
            throw new InvalidOperationException($"El bloque de {bloque} no contiene sus {cantidadEsperada} filas válidas.");
    }

    private static void AgregarActualizacionBloque<T>(
        StringBuilder sql,
        DynamicParameters parametros,
        string tabla,
        string prefijo,
        IReadOnlyList<T> filas,
        IReadOnlyList<(string Columna, string Propiedad)> columnasEspecificas)
        where T : Matriz24HorasBaseDto
    {
        var columnas = columnasEspecificas.Concat(
            Matriz24HorasBaseDto.HorasOrden.Select(h => ($"txt{h}", $"Txt{h}")));

        sql.Append(" UPDATE ").Append(tabla).Append(" SET ");
        bool primeraColumna = true;
        foreach (var (columna, propiedad) in columnas)
        {
            if (!primeraColumna) sql.Append(',');
            primeraColumna = false;
            sql.Append(columna).Append(" = CASE fila ");

            var propertyInfo = typeof(T).GetProperty(propiedad)
                ?? typeof(Matriz24HorasBaseDto).GetProperty(propiedad)
                ?? throw new InvalidOperationException($"No existe la propiedad {propiedad}.");

            foreach (var fila in filas)
            {
                string nombreParametro = $"{prefijo}_{fila.Fila}_{propiedad}";
                sql.Append("WHEN ").Append(fila.Fila).Append(" THEN @").Append(nombreParametro).Append(' ');
                parametros.Add(nombreParametro, propertyInfo.GetValue(fila));
            }
            sql.Append("ELSE ").Append(columna).Append(" END ");
        }

        sql.Append(@", fecha=@Fecha, condicion=@CondicionId, peso=@Peso, dia=@DiasHospitalizacion, responsable=@Resp
            WHERE idorden=@IdOrden AND nhcl=@Nhcl AND ISNULL(hoja,1)=@Hoja;")
            .Append(" IF @@ROWCOUNT <> ").Append(filas.Count)
            .Append(" THROW 50001, 'La ficha tiene filas incompletas en SQL Server.', 1;");
    }

    // Marca la hora de cierre de la ficha; el cobro de hospitalización la usa como fin de la estadía.
    internal const string BitacoraCierreFicha = "Cerró Ficha Hospitalización Orden=";

    public async Task CerrarFichaHospitalizacionAsync(int idOrden)
    {
        if (!_session.IsAuthenticated || await _db.ExecuteAsync($"""
            UPDATE vt_ordenAtencion SET cierrehospi = 'S' WHERE ordenAten_id = @IdOrden AND ordenAten_id IN ({AlcanceEmpresaClinica.Ordenes});
            IF @@ROWCOUNT > 0
                INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
                SELECT CONCAT('{BitacoraCierreFicha}', o.ordenAten_id), @UsuarioEmpresa, DATEADD(hour, -5, SYSUTCDATETIME()),
                       '127.0.0.1', 'BlazorClient', o.idEmpresa, o.ordenAten_idlocalidad
                FROM dbo.vt_ordenAtencion o WHERE o.ordenAten_id = @IdOrden;
            """,
            new { IdOrden = idOrden, UsuarioEmpresa = _session.IdUser }) == 0)
            throw new InvalidOperationException("La orden no está disponible para la empresa de la sesión.");

        if (_farmaciaService is not null)
        {
            await _farmaciaService.LiberarReservasSobrantesOrdenAsync(
                idOrden, 0, _session.IdUser, "Liberación automática de reserva no utilizada al cerrar Ficha 24h");
        }
    }

    // ========================================================================
    // 3. MONITOREO HOSPITALARIO 24 HORAS (Hosp_Monitoreo.aspx)
    // ========================================================================

    public async Task<MonitoreoHospitalarioSheetDto> CargarMonitoreoHospitalarioAsync(int idOrden, int nhcl, int hoja = 1, int idUsuario = 0)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await ValidarOrdenPacienteAsync(idOrden, nhcl);
        if (hoja <= 0) hoja = 1;

        var hojas = new List<int> { 1 };
        string? cabMedico = string.Empty;
        string? cierre = "N";
        var filas = new List<MonitoreoFilaDto>();
        var meds = new List<MonitoreoMedicamentoDto>();
        var notasChequeo = new List<NotaImportanteDto>();
        var obsHoras = new List<ObservacionHoraDto>();

        try
        {
            var countExist = await _db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM hvt_bloqueMonitoreo WHERE idorden = @IdOrden AND nhcl = @Nhcl",
                new { IdOrden = idOrden, Nhcl = nhcl });

            if (countExist == 0)
            {
                await InicializarHojaMonitoreoAsync(idOrden, nhcl, 1, idUsuario);
            }

            hojas = (await _db.QueryAsync<int>(@"
                SELECT DISTINCT ISNULL(hoja, 1) FROM hvt_bloqueMonitoreo 
                WHERE idorden = @IdOrden AND nhcl = @Nhcl ORDER BY 1",
                new { IdOrden = idOrden, Nhcl = nhcl })).ToList();

            if (hojas.Count == 0) hojas.Add(1);
            if (!hojas.Contains(hoja)) hoja = hojas.First();

            var tMedico = _db.ExecuteScalarAsync<string?>(@"
                SELECT ISNULL(u.user_nombre, '')
                FROM vt_ordenAtencion o
                LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
                WHERE o.ordenAten_id = @IdOrden", new { IdOrden = idOrden });

            var tCierre = _db.ExecuteScalarAsync<string?>(
                "SELECT TOP 1 cierre FROM hvt_cabMonitoreo WHERE idOrden = @IdOrden",
                new { IdOrden = idOrden });

            var tFilas = _db.QueryAsync<MonitoreoFilaDto>(@"
                SELECT id AS Id, ISNULL(fila, 1) AS Fila, idorden AS IdOrden, nhcl AS Nhcl, ISNULL(hoja, 1) AS Hoja,
                       fecha AS Fecha, responsable AS Responsable, item AS Item,
                       txt7 AS Txt7, txt8 AS Txt8, txt9 AS Txt9, txt10 AS Txt10, txt11 AS Txt11, txt12 AS Txt12,
                       txt13 AS Txt13, txt14 AS Txt14, txt15 AS Txt15, txt16 AS Txt16, txt17 AS Txt17, txt18 AS Txt18,
                       txt19 AS Txt19, txt20 AS Txt20, txt21 AS Txt21, txt22 AS Txt22, txt23 AS Txt23, txt24 AS Txt24,
                       txt1 AS Txt1, txt2 AS Txt2, txt3 AS Txt3, txt4 AS Txt4, txt5 AS Txt5, txt6 AS Txt6
                FROM hvt_bloqueMonitoreo
                WHERE idorden = @IdOrden AND nhcl = @Nhcl AND hoja = @Hoja
                ORDER BY fila", new { IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja });

            var tMeds = _db.QueryAsync<MonitoreoMedicamentoDto>(@"
                SELECT id AS Id, ISNULL(ordenId, 0) AS OrdenId, ISNULL(nhcl, 0) AS Nhcl,
                       ISNULL(proddescripcion, '') AS Producto, CAST(ISNULL(cantprod, 0) AS INT) AS Cantidad,
                       ISNULL(indicacionesprod, '') AS Indicaciones, ISNULL(via, '') AS Via,
                       CONVERT(varchar(10), fecha, 120) AS Fecha, ISNULL(hora, '') AS Hora,
                       ISNULL(RTRIM(codigoprod), '') AS Codigo,
                       ISNULL(med_bodega, '') AS Bodega, ISNULL(med_medida, '') AS Medida,
                       CAST(ISNULL(precioprod, 0) AS DECIMAL(18,4)) AS PrecioUnitario,
                       ISNULL(med_iddinamics, '') AS IdBC, ISNULL(med_iva, '') AS Iva,
                       CASE WHEN ISNULL(grupo, '') = 'ENTREGADO' THEN 'ENTREGADO' ELSE 'PENDIENTE' END AS EstadoFarmacia,
                       ISNULL(observaciones, '') AS DetalleFarmacia,
                       iniciales AS Iniciales, funcion AS Funcion
                FROM hvt_cabMonitoreoMedBC
                WHERE ordenId = @IdOrden AND ISNULL(nhcl, 0) IN (0, @Nhcl) AND modulo = 'Monitoreo'
                  AND ISNULL(estado, 'A') = 'A' AND ISNULL(cantprod, 0) > 0
                ORDER BY fecha, id, proddescripcion", new { IdOrden = idOrden, Nhcl = nhcl });

            var tNotas = _db.QueryAsync<NotaImportanteDto>(@"
                SELECT id AS Id, idOrden AS IdOrden, ISNULL(nhcl, 0) AS Nhcl, ISNULL(hora, '') AS Hora,
                       ISNULL(fecha, GETDATE()) AS Fecha, ISNULL(observacion, '') AS Observacion, 'N' AS Tipo
                FROM hvt_importante
                WHERE estado = 'A' AND tipo = 'N' AND idOrden = @IdOrden
                ORDER BY id DESC", new { IdOrden = idOrden });

            var tObs = _db.QueryAsync<ObservacionHoraDto>(@"
                SELECT id AS Id, ISNULL(idOrden, 0) AS IdOrden, ISNULL(nhcl, 0) AS Nhcl,
                       ISNULL(hora, '') AS Hora, ISNULL(observacion, '') AS Observacion, responsable AS Responsable
                FROM hvt_observacioneshoras
                WHERE estado = 'A' AND idOrden = @IdOrden
                ORDER BY id DESC", new { IdOrden = idOrden });

            await Task.WhenAll(tMedico, tCierre, tFilas, tMeds, tNotas, tObs);

            cabMedico = await tMedico;
            cierre = await tCierre;
            filas = (await tFilas).ToList();
            meds = (await tMeds).ToList();
            notasChequeo = (await tNotas).ToList();
            obsHoras = (await tObs).ToList();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("No se pudo cargar el monitoreo hospitalario desde SQL Server.", ex);
        }

        if (filas.Count == 0)
            filas = Enumerable.Range(1, 24).Select(i => new MonitoreoFilaDto { Fila = i, IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja }).ToList();

        var catalogoMap = MonitoreoHospitalarioSheetDto.CatalogoParametros.ToDictionary(c => c.Fila);
        foreach (var f in filas)
        {
            if (catalogoMap.TryGetValue(f.Fila, out var meta))
            {
                f.ParametroLabel = meta.Parametro;
                f.UnidadLabel = meta.Unidad;
            }
        }

        return new MonitoreoHospitalarioSheetDto
        {
            IdOrden = idOrden,
            Nhcl = nhcl,
            Hoja = hoja,
            Fecha = filas.FirstOrDefault()?.Fecha ?? DateTime.Today,
            MedicoResponsable = cabMedico ?? string.Empty,
            Cerrada = string.Equals(cierre?.Trim(), "S", StringComparison.OrdinalIgnoreCase),
            HojasDisponibles = hojas,
            FilasMonitoreo = filas,
            MedicamentosRegistrados = meds,
            NotasChequeoQuirurgico = notasChequeo,
            ObservacionesPorHora = obsHoras
        };
    }

    private async Task InicializarHojaMonitoreoAsync(int idOrden, int nhcl, int hoja, int idUsuario)
    {
        await _db.ExecuteAsync(@"
            INSERT INTO hvt_bloqueMonitoreo (fila, idorden, nhcl, hoja, fecha, responsable)
            SELECT v.fila, @IdOrden, @Nhcl, @Hoja, CAST(GETDATE() AS date), @Resp
            FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12),
                         (13),(14),(15),(16),(17),(18),(19),(20),(21),(22),(23),(24)) v(fila)
            WHERE NOT EXISTS (
                SELECT 1 FROM hvt_bloqueMonitoreo x
                WHERE x.idorden=@IdOrden AND x.nhcl=@Nhcl AND ISNULL(x.hoja,1)=@Hoja AND x.fila=v.fila);",
            new { IdOrden = idOrden, Nhcl = nhcl, Hoja = hoja, Resp = idUsuario });
    }

    public async Task<int> CrearNuevaHojaMonitoreoAsync(int idOrden, int nhcl, int idUsuario)
    {
        await ValidarOrdenPacienteAsync(idOrden, nhcl);

        var maxHoja = await _db.ExecuteScalarAsync<int?>(
            "SELECT MAX(hoja) FROM hvt_bloqueMonitoreo WHERE idorden = @IdOrden AND nhcl = @Nhcl",
            new { IdOrden = idOrden, Nhcl = nhcl }) ?? 0;

        int nuevaHoja = maxHoja + 1;
        await InicializarHojaMonitoreoAsync(idOrden, nhcl, nuevaHoja, idUsuario);
        return nuevaHoja;
    }

    public async Task GuardarMonitoreoHospitalarioAsync(MonitoreoHospitalarioSheetDto sheet, int idUsuario)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        await ValidarOrdenPacienteAsync(sheet.IdOrden, sheet.Nhcl);
        ValidarFilas(sheet.FilasMonitoreo, 24, "monitoreo");
        ValidarValoresMonitoreo(sheet.FilasMonitoreo);

        var sql = new StringBuilder("SET XACT_ABORT ON; BEGIN TRANSACTION;");
        var parametros = new DynamicParameters(new
        {
            sheet.IdOrden,
            sheet.Nhcl,
            sheet.Hoja,
            sheet.Fecha,
            Resp = idUsuario
        });
        AgregarActualizacionMonitoreo(sql, parametros, sheet.FilasMonitoreo);
        sql.Append("COMMIT TRANSACTION;");

        await using var connection = await _db.OpenConnectionAsync();
        var filasActualizadas = await connection.ExecuteAsync(sql.ToString(), parametros, commandTimeout: 15);
        if (filasActualizadas != 24)
            throw new InvalidOperationException($"Se esperaban 24 filas y SQL actualizó {filasActualizadas}.");

        await _db.RegistrarBitacoraAsync(
            $"Guardó Monitoreo Hospitalario Orden={sheet.IdOrden} Hoja={sheet.Hoja}",
            idUsuario, "Hosp_Monitoreo");
    }

    private static void AgregarActualizacionMonitoreo(
        StringBuilder sql,
        DynamicParameters parametros,
        IReadOnlyList<MonitoreoFilaDto> filas)
    {
        var columnas = new[] { (Columna: "item", Propiedad: "Item") }.Concat(
            Matriz24HorasBaseDto.HorasOrden.Select(h => ($"txt{h}", $"Txt{h}")));

        sql.Append(" UPDATE hvt_bloqueMonitoreo SET ");
        bool primera = true;
        foreach (var (columna, propiedad) in columnas)
        {
            if (!primera) sql.Append(',');
            primera = false;
            sql.Append(columna).Append(" = CASE fila ");
            var propertyInfo = typeof(MonitoreoFilaDto).GetProperty(propiedad)
                ?? throw new InvalidOperationException($"No existe la propiedad {propiedad}.");
            foreach (var fila in filas)
            {
                string nombre = $"MON_{fila.Fila}_{propiedad}";
                sql.Append("WHEN ").Append(fila.Fila).Append(" THEN @").Append(nombre).Append(' ');
                parametros.Add(nombre, propertyInfo.GetValue(fila));
            }
            sql.Append("ELSE ").Append(columna).Append(" END ");
        }

        sql.Append(@", fecha=@Fecha, responsable=@Resp
            WHERE idorden=@IdOrden AND nhcl=@Nhcl AND ISNULL(hoja,1)=@Hoja;")
            .Append(" IF @@ROWCOUNT <> 24 THROW 50001, 'La hoja de monitoreo está incompleta en SQL Server.', 1;");
    }

    private static void ValidarValoresMonitoreo(IEnumerable<MonitoreoFilaDto> filas)
    {
        foreach (var fila in filas)
        {
            var regla = MonitoreoHospitalarioSheetDto.ObtenerRegla(fila.Fila);
            foreach (var hora in Matriz24HorasBaseDto.HorasOrden)
            {
                var valor = fila.GetValorHora(hora);
                if (string.IsNullOrWhiteSpace(valor)) continue;

                if (regla.EsNumerico)
                {
                    if (!decimal.TryParse(valor, NumberStyles.Number, CultureInfo.CurrentCulture, out var numero) &&
                        !decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out numero))
                        throw new ArgumentException($"{fila.ParametroLabel}, hora {hora}: debe ingresar un número.");
                    if (numero < regla.Minimo || numero > regla.Maximo)
                        throw new ArgumentException($"{fila.ParametroLabel}, hora {hora}: el valor permitido es {regla.Ayuda}.");
                }
                else if (regla.ValoresPermitidos is { Length: > 0 } &&
                         !regla.ValoresPermitidos.Contains(valor.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"{fila.ParametroLabel}, hora {hora}: use {regla.Ayuda}.");
                }
            }
        }
    }

    public async Task CerrarMonitoreoHospitalarioAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var count = await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM hvt_cabMonitoreo WHERE idOrden = @IdOrden",
            new { IdOrden = idOrden });

        if (count > 0)
        {
            await _db.ExecuteAsync(
                "UPDATE hvt_cabMonitoreo SET cierre = 'S' WHERE idOrden = @IdOrden",
                new { IdOrden = idOrden });
        }
        else
        {
            await _db.ExecuteAsync(
                "INSERT INTO hvt_cabMonitoreo (idOrden, fecha, estado, cierre) VALUES (@IdOrden, CAST(GETDATE() AS date), 'A', 'S')",
                new { IdOrden = idOrden });
        }

        if (_farmaciaService is not null)
        {
            await _farmaciaService.LiberarReservasSobrantesOrdenAsync(
                idOrden, 0, _session.IdUser, "Liberación automática de reserva no utilizada al cerrar Monitoreo 24h");
        }
    }

    public async Task<(bool Exito, string Mensaje)> RegistrarMedicamentoMonitoreoAsync(
        MonitoreoMedInputModel input, int idUsuario, int idLocalidad)
    {
        if (input.OrdenId <= 0 || input.Nhcl <= 0 || string.IsNullOrWhiteSpace(input.CodigoProducto) || string.IsNullOrWhiteSpace(input.NombreProducto))
            return (false, "Seleccione un paciente y un producto válido.");
        if (input.Cantidad <= 0)
            return (false, "La cantidad debe ser mayor que cero.");
        if (!_session.IsAuthenticated)
            return (false, "Sesión no autenticada.");
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, input.OrdenId, input.Nhcl);

        int sedeId = idLocalidad > 0 ? idLocalidad : 1;

        var parametros = new
        {
            input.OrdenId,
            input.Nhcl,
            Hora = input.HoraAdministracion.ToString(@"hh\:mm"),
            Fecha = input.FechaAdministracion.Date,
            input.CodigoProducto,
            Precio = input.PrecioUnitario,
            Indicaciones = (input.Indicaciones ?? string.Empty).Trim().ToUpperInvariant(),
            input.Cantidad,
            Usuario = idUsuario,
            Localidad = sedeId,
            Producto = input.NombreProducto.Trim().ToUpperInvariant(),
            input.Via,
            input.Iniciales,
            input.Funcion,
            input.Funcionario,
            input.Iva,
            input.IdBC,
            input.Medida,
            input.Bodega
        };

        if (input.SoloReservar)
        {
            const string sqlReserva = @"
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;

                DECLARE @EmpresaOrden INT = NULL, @SucursalInventario INT = @Localidad, @LocalidadOrden INT = @Localidad;
                SELECT TOP 1
                    @EmpresaOrden = NULLIF(ISNULL(NULLIF(o.idEmpresa, 0), l.idEmpresa), 0),
                    @SucursalInventario = ISNULL(NULLIF(l.idSucursal, 0), @SucursalInventario),
                    -- La fila guarda la sucursal de la orden, que es donde queda apartado el stock.
                    @LocalidadOrden = ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), @LocalidadOrden)
                FROM dbo.vt_ordenAtencion o
                LEFT JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
                WHERE o.ordenAten_id = @OrdenId AND o.ordenAten_nhcl = @Nhcl;

                IF @EmpresaOrden IS NULL
                   OR EXISTS (SELECT 1 FROM hvt_cabMonitoreo WHERE idOrden = @OrdenId AND cierre = 'S')
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -1;
                    RETURN;
                END

                DECLARE @CodProdInt INT = TRY_CAST(@IdBC AS INT);
                IF @CodProdInt IS NULL OR @CodProdInt <= 0
                BEGIN
                    SELECT TOP 1 @CodProdInt = p.CODIGO
                    FROM dbo.PRODUCTO p
                    WHERE p.IDEMPRESA = @EmpresaOrden
                      AND (p.CODIGO_PRINCIPAL = @CodigoProducto OR CAST(p.CODIGO AS VARCHAR(50)) = @CodigoProducto);
                END

                IF @CodProdInt IS NULL OR @CodProdInt <= 0
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -3;
                    RETURN;
                END

                DECLARE @IdEmpresa INT = NULL, @StockActual DECIMAL(18,4) = 0, @StockReservado DECIMAL(18,4) = 0, @CostoPromedio DECIMAL(18,4) = 0;
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                    @IdEmpresa = e.id_empresa,
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt AND e.id_empresa = @EmpresaOrden AND e.id_sucursal = @SucursalInventario
                ORDER BY e.stock_actual DESC;

                IF @IdEmpresa IS NULL OR (@StockActual - @StockReservado - @StockVencido) < @Cantidad
                BEGIN
                    ROLLBACK TRANSACTION;
                    SELECT -4;
                    RETURN;
                END

                UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                SET stock_reservado = @StockReservado + @Cantidad,
                    fecha_actualizacion = SYSUTCDATETIME()
                WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInventario AND id_empresa = @IdEmpresa;

                INSERT INTO dbo.hvt_cabMonitoreoMedBC (
                    ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                    indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                    via, origen, iniciales, funcion, funcionario, estado, grupo, modulo,
                    med_iva, med_iddinamics, med_medida, med_bodega, observaciones
                ) VALUES (
                    @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProducto, @Precio, 0,
                    @Indicaciones, @Cantidad, @Usuario, @LocalidadOrden, @Producto,
                    @Via, 'K', @Iniciales, @Funcion, @Funcionario, 'A', 'PENDIENTE', 'Monitoreo',
                    @Iva, @IdBC, @Medida, @Bodega, 'Apartado en reserva para hospitalización'
                );

                DECLARE @IdRes INT = CONVERT(INT, SCOPE_IDENTITY());

                INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                    codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                    cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                    metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                ) VALUES (
                    @CodProdInt, @IdEmpresa, @SucursalInventario, 'RESERVA',
                    @Cantidad, @CostoPromedio, ROUND(@Cantidad * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                    'PROMEDIO', 'HOSP_RESERVA', 'ORDEN:' + CAST(@OrdenId AS VARCHAR(20)), @Usuario, SYSUTCDATETIME(),
                    'Reserva para hospitalización · Orden #' + CAST(@OrdenId AS VARCHAR(20)) + ' NHCL #' + CAST(@Nhcl AS VARCHAR(20)) +
                    CASE WHEN @Bodega <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END
                );

                COMMIT TRANSACTION;
                SELECT @IdRes;";

            int idRes = await _db.ExecuteScalarAsync<int>(sqlReserva, parametros);
            if (idRes == -4)
                return (false, "Stock libre insuficiente en la sucursal actual para apartar esa cantidad.");
            if (idRes <= 0)
                return (false, "La orden no está disponible o el monitoreo está cerrado.");

            _inventarioService.InvalidarCacheCatalogo();
            return (true, $"{input.Cantidad} {input.Medida} reservada(s) para el paciente. Solo se descontará y cobrará lo que se aplique.");
        }

        const string sql = @"
            IF NOT EXISTS (SELECT 1 FROM vt_ordenAtencion WHERE ordenAten_id = @OrdenId AND ordenAten_nhcl = @Nhcl)
               OR EXISTS (SELECT 1 FROM hvt_cabMonitoreo WHERE idOrden = @OrdenId AND cierre = 'S')
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT -1;
                RETURN;
            END

            INSERT INTO hvt_cabMonitoreoMedBC (
                ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod,
                indicacionesprod, cantprod, usuario, localidad, proddescripcion,
                via, origen, iniciales, funcion, funcionario, estado, grupo, modulo,
                med_iva, med_iddinamics, med_medida, med_bodega, observaciones
            )
            VALUES (
                @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProducto, @Precio, 0,
                @Indicaciones, @Cantidad, @Usuario, @Localidad, @Producto,
                @Via, 'K', @Iniciales, @Funcion, @Funcionario, 'A', 'PENDIENTE', 'Monitoreo',
                @Iva, @IdBC, @Medida, @Bodega, NULL
            );

            ";

        int idInserted = await _db.ExecuteScalarAsync<int>(
            FarmaciaService.GuardarSalidaClinica(sql, "MON"),
            parametros);

        if (idInserted == -4)
            return (false, "Stock disponible insuficiente en la sucursal actual (considerando unidades reservadas de otras órdenes).");
        if (idInserted <= 0)
            return (false, "La orden no está disponible o el monitoreo está cerrado.");

        _inventarioService.InvalidarCacheCatalogo();
        return (true, $"{input.Cantidad} {input.Medida} aplicada(s) al paciente y descontada(s) del inventario.");
    }

    public async Task<bool> ActualizarMedicamentoMonitoreoAsync(
        int idRegistro, int idOrden, int nhcl, int cantidad, string indicaciones, string via)
    {
        if (cantidad <= 0) return false;
        await ValidarOrdenPacienteAsync(idOrden, nhcl);

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            IF EXISTS (SELECT 1 FROM dbo.vt_salidaClinicaLote WHERE Origen = 'MON' AND IdRegistro = @Id)
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END;


            IF EXISTS (SELECT 1 FROM hvt_cabMonitoreo WHERE idOrden = @IdOrden AND cierre = 'S')
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @CantAnterior DECIMAL(18,4), @CodProdInt INT, @CodProdStr VARCHAR(50), @Localidad INT, @Bodega VARCHAR(120), @EstadoFarmacia VARCHAR(50);
            SELECT TOP 1
                @CantAnterior = ISNULL(cantprod, 0),
                @CodProdInt = TRY_CAST(med_iddinamics AS INT),
                @CodProdStr = codigoprod,
                @Localidad = ISNULL(localidad, 0),
                @Bodega = ISNULL(med_bodega, ''),
                @EstadoFarmacia = ISNULL(grupo, 'PENDIENTE')
            FROM hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
            WHERE id = @Id AND ordenId = @IdOrden AND ISNULL(nhcl, 0) IN (0, @Nhcl) AND modulo = 'Monitoreo';

            IF @CantAnterior IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @IdEmpresa INT = NULL, @SucursalInv INT = NULL;
            SELECT TOP 1
                @IdEmpresa = COALESCE(l.idEmpresa, o.idEmpresa),
                @SucursalInv = ISNULL(NULLIF(l.idSucursal, 0), l.loc_id)
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            INNER JOIN dbo.vt_localidades l WITH (NOLOCK)
                ON l.loc_id = ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), @Localidad)
            WHERE o.ordenAten_id = @IdOrden;

            IF @IdEmpresa IS NULL OR @SucursalInv IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE (p.CODIGO_PRINCIPAL = @CodProdStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr)
                  AND p.IDEMPRESA = @IdEmpresa;
            END

            DECLARE @Delta DECIMAL(18,4) = @Cantidad - @CantAnterior;
            IF @Delta <> 0 AND @CodProdInt > 0
            BEGIN
                DECLARE @ExisteInv BIT = 0, @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4), @CostoPromedio DECIMAL(18,4);
                DECLARE @StockVencido DECIMAL(18,4) = 0;
                SELECT TOP 1 @StockVencido = " + LotesVencidos.DeExistencia + @",
                    @ExisteInv = 1,
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt
                  AND e.id_empresa = @IdEmpresa
                  AND e.id_sucursal = @SucursalInv;

                IF @ExisteInv = 1
                BEGIN
                    IF @Delta > 0 AND (@StockActual - @StockReservado - @StockVencido) < @Delta
                    BEGIN
                        ROLLBACK TRANSACTION;
                        SELECT 0;
                        RETURN;
                    END

                    IF @EstadoFarmacia = 'ENTREGADO'
                    BEGIN
                        DECLARE @NuevoStock DECIMAL(18,4) = CASE WHEN @StockActual - @Delta < 0 THEN 0 ELSE @StockActual - @Delta END;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_actual = @NuevoStock,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInv AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInv, CASE WHEN @Delta > 0 THEN 'SALIDA' ELSE 'ENTRADA' END,
                            ABS(@Delta), @CostoPromedio, ROUND(ABS(@Delta) * @CostoPromedio, 4), @NuevoStock, ROUND(@NuevoStock * @CostoPromedio, 4),
                            'PROMEDIO', 'MONITOREO', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Ajuste Monitoreo 24h Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                            CASE WHEN @Bodega <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END
                        );
                    END
                    ELSE
                    BEGIN
                        DECLARE @NuevoReservado DECIMAL(18,4) = CASE WHEN @StockReservado + @Delta < 0 THEN 0 ELSE @StockReservado + @Delta END;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = @NuevoReservado,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInv AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInv, CASE WHEN @Delta > 0 THEN 'RESERVA' ELSE 'RESERVA_LIBERADA' END,
                            ABS(@Delta), @CostoPromedio, ROUND(ABS(@Delta) * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                            'PROMEDIO', 'FARMACIA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Ajuste de reserva en cola de Farmacia · Monitoreo 24h Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                            CASE WHEN @Bodega <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END
                        );
                    END
                END
            END

            UPDATE hvt_cabMonitoreoMedBC
            SET cantprod = @Cantidad, indicacionesprod = @Indicaciones, via = @Via
            WHERE id = @Id AND ordenId = @IdOrden AND ISNULL(nhcl, 0) IN (0, @Nhcl) AND modulo = 'Monitoreo';

            COMMIT TRANSACTION;
            SELECT 1;";

        var ok = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                Id = idRegistro,
                IdOrden = idOrden,
                Nhcl = nhcl,
                Cantidad = cantidad,
                Indicaciones = indicaciones.Trim().ToUpperInvariant(),
                Via = via.Trim(),
                IdUsuario = _session.IdUser > 0 ? _session.IdUser : 1
            }) > 0;

        if (ok) _inventarioService.InvalidarCacheCatalogo();
        return ok;
    }

    public async Task<bool> EliminarMedicamentoMonitoreoAsync(int idRegistro, int idOrden, int nhcl)
    {
        await ValidarOrdenPacienteAsync(idOrden, nhcl);

        var cerrada = await _db.ExecuteScalarAsync<int>(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM hvt_cabMonitoreo WHERE idOrden = @IdOrden AND cierre = 'S') THEN 1 ELSE 0 END",
            new { IdOrden = idOrden }) > 0;
        if (cerrada) return false;

        if (_farmaciaService is not null)
        {
            return await _farmaciaService.RevertirSalidaClinicaDirectaAsync("MON", idRegistro, idOrden, 0, _session.IdUser, "Retiro en Monitoreo 24h");
        }

        const string sql = @"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            IF EXISTS (SELECT 1 FROM dbo.vt_salidaClinicaLote WHERE Origen = 'MON' AND IdRegistro = @Id)
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END;


            IF EXISTS (SELECT 1 FROM hvt_cabMonitoreo WHERE idOrden = @IdOrden AND cierre = 'S')
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @CantAnterior DECIMAL(18,4), @CodProdInt INT, @CodProdStr VARCHAR(50), @Localidad INT, @Bodega VARCHAR(120), @EstadoFarmacia VARCHAR(50);
            SELECT TOP 1
                @CantAnterior = ISNULL(cantprod, 0),
                @CodProdInt = TRY_CAST(med_iddinamics AS INT),
                @CodProdStr = codigoprod,
                @Localidad = ISNULL(localidad, 0),
                @Bodega = ISNULL(med_bodega, ''),
                @EstadoFarmacia = ISNULL(grupo, 'PENDIENTE')
            FROM hvt_cabMonitoreoMedBC WITH (UPDLOCK, HOLDLOCK)
            WHERE id = @Id AND ordenId = @IdOrden AND ISNULL(nhcl, 0) IN (0, @Nhcl) AND modulo = 'Monitoreo';

            IF @CantAnterior IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            DECLARE @IdEmpresa INT = NULL, @SucursalInv INT = NULL;
            SELECT TOP 1
                @IdEmpresa = COALESCE(l.idEmpresa, o.idEmpresa),
                @SucursalInv = ISNULL(NULLIF(l.idSucursal, 0), l.loc_id)
            FROM dbo.vt_ordenAtencion o WITH (NOLOCK)
            INNER JOIN dbo.vt_localidades l WITH (NOLOCK)
                ON l.loc_id = ISNULL(NULLIF(o.ordenAten_idlocalidad, 0), @Localidad)
            WHERE o.ordenAten_id = @IdOrden;

            IF @IdEmpresa IS NULL OR @SucursalInv IS NULL
            BEGIN
                ROLLBACK TRANSACTION;
                SELECT 0;
                RETURN;
            END

            IF @CodProdInt IS NULL OR @CodProdInt <= 0
            BEGIN
                SELECT TOP 1 @CodProdInt = p.CODIGO
                FROM dbo.PRODUCTO p
                WHERE (p.CODIGO_PRINCIPAL = @CodProdStr OR CAST(p.CODIGO AS VARCHAR(50)) = @CodProdStr)
                  AND p.IDEMPRESA = @IdEmpresa;
            END

            IF @CantAnterior > 0 AND @CodProdInt > 0
            BEGIN
                DECLARE @ExisteInv BIT = 0, @StockActual DECIMAL(18,4), @StockReservado DECIMAL(18,4), @CostoPromedio DECIMAL(18,4);
                SELECT TOP 1
                    @ExisteInv = 1,
                    @StockActual = e.stock_actual,
                    @StockReservado = ISNULL(e.stock_reservado, 0),
                    @CostoPromedio = ISNULL(e.costo_promedio, 0)
                FROM dbo.ECONTAX_INVENTARIO_EXISTENCIA e WITH (UPDLOCK, HOLDLOCK)
                WHERE e.codigo_producto = @CodProdInt
                  AND e.id_empresa = @IdEmpresa
                  AND e.id_sucursal = @SucursalInv;

                IF @ExisteInv = 1
                BEGIN
                    IF @EstadoFarmacia = 'ENTREGADO'
                    BEGIN
                        DECLARE @NuevoStock DECIMAL(18,4) = @StockActual + @CantAnterior;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_actual = @NuevoStock,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInv AND id_empresa = @IdEmpresa;

                        DECLARE @IdLoteReintegro BIGINT;
                        SELECT TOP 1 @IdLoteReintegro = l.id_lote
                        FROM dbo.ECONTAX_INVENTARIO_LOTE l WITH (UPDLOCK, HOLDLOCK)
                        WHERE l.codigo_producto = @CodProdInt AND l.id_sucursal = @SucursalInv AND l.id_empresa = @IdEmpresa
                        ORDER BY l.id_lote DESC;

                        IF @IdLoteReintegro IS NOT NULL
                        BEGIN
                            UPDATE dbo.ECONTAX_INVENTARIO_LOTE
                            SET cantidad_disponible = cantidad_disponible + @CantAnterior
                            WHERE id_lote = @IdLoteReintegro;
                        END

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInv, 'ENTRADA',
                            @CantAnterior, @CostoPromedio, ROUND(@CantAnterior * @CostoPromedio, 4), @NuevoStock, ROUND(@NuevoStock * @CostoPromedio, 4),
                            'PROMEDIO', 'MONITOREO', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Reintegro por retiro en Monitoreo 24h Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                            CASE WHEN @Bodega <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END
                        );
                    END
                    ELSE
                    BEGIN
                        DECLARE @NuevoReservado DECIMAL(18,4) = CASE WHEN @StockReservado - @CantAnterior < 0 THEN 0 ELSE @StockReservado - @CantAnterior END;
                        UPDATE dbo.ECONTAX_INVENTARIO_EXISTENCIA
                        SET stock_reservado = @NuevoReservado,
                            fecha_actualizacion = SYSUTCDATETIME()
                        WHERE codigo_producto = @CodProdInt AND id_sucursal = @SucursalInv AND id_empresa = @IdEmpresa;

                        INSERT INTO dbo.ECONTAX_INVENTARIO_MOVIMIENTO (
                            codigo_producto, id_empresa, id_sucursal, tipo_movimiento,
                            cantidad, costo_unitario, costo_total, saldo_cantidad, saldo_costo,
                            metodo_valoracion, referencia_tipo, referencia, id_usuario, fecha_movimiento, observacion
                        ) VALUES (
                            @CodProdInt, @IdEmpresa, @SucursalInv, 'RESERVA_LIBERADA',
                            @CantAnterior, @CostoPromedio, ROUND(@CantAnterior * @CostoPromedio, 4), @StockActual, ROUND(@StockActual * @CostoPromedio, 4),
                            'PROMEDIO', 'FARMACIA_COLA', 'ORDEN:' + CAST(@IdOrden AS VARCHAR(20)), @IdUsuario, SYSUTCDATETIME(),
                            'Liberación de reserva en cola de Farmacia por retiro en Monitoreo 24h Orden #' + CAST(@IdOrden AS VARCHAR(20)) +
                            CASE WHEN @Bodega <> '' THEN ' · Bodega: ' + @Bodega ELSE '' END
                        );
                    END
                END
            END

            DELETE FROM hvt_cabMonitoreoMedBC
            WHERE id = @Id AND ordenId = @IdOrden AND ISNULL(nhcl, 0) IN (0, @Nhcl) AND modulo = 'Monitoreo';

            COMMIT TRANSACTION;
            SELECT 1;";

        var ok = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                Id = idRegistro,
                IdOrden = idOrden,
                Nhcl = nhcl,
                IdUsuario = _session.IdUser > 0 ? _session.IdUser : 1
            }) > 0;

        if (ok) _inventarioService.InvalidarCacheCatalogo();
        return ok;
    }

    // ========================================================================
    // NOTAS IMPORTANTES Y OBSERVACIONES POR HORA
    // ========================================================================

    public async Task AgregarNotaImportanteAsync(int idOrden, int nhcl, string observacion, string tipo, int idUsuario, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        if (string.IsNullOrWhiteSpace(observacion)) return;

        await _db.ExecuteAsync(@"
            INSERT INTO hvt_importante (idOrden, nhcl, hora, fecha, observacion, estado, usuario, localidad, tipo)
            VALUES (@IdOrden, @Nhcl, @Hora, CAST(GETDATE() AS date), @Obs, 'A', @Usuario, @Localidad, @Tipo)",
            new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Hora = DateTime.Now.ToString("HH:mm"),
                Obs = observacion.Trim().ToUpperInvariant(),
                Usuario = idUsuario,
                Localidad = idLocalidad,
                Tipo = tipo
            });
    }

    public async Task EliminarNotaImportanteAsync(int idNota)
    {
        if (!_session.IsAuthenticated) return;
        await _db.ExecuteAsync($@"
            UPDATE n SET n.estado = 'I'
            FROM hvt_importante n
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = n.idOrden
            WHERE n.id = @Id
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))",
            new { Id = idNota, UsuarioEmpresa = _session.IdUser });
    }

    public async Task AgregarObservacionHoraAsync(int idOrden, int nhcl, string hora, string observacion, int responsable, int idLocalidad)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        if (string.IsNullOrWhiteSpace(observacion)) return;

        await _db.ExecuteAsync(@"
            INSERT INTO hvt_observacioneshoras (idOrden, nhcl, hora, observacion, responsable, estado, localidad)
            VALUES (@IdOrden, @Nhcl, @Hora, @Obs, @Resp, 'A', @Loc)",
            new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Hora = hora,
                Obs = observacion.Trim().ToUpperInvariant(),
                Resp = responsable,
                Loc = idLocalidad
            });
    }

    public async Task EliminarObservacionHoraAsync(int idObs)
    {
        if (!_session.IsAuthenticated) return;
        await _db.ExecuteAsync($@"
            UPDATE obs SET obs.estado = 'I'
            FROM hvt_observacioneshoras obs
            INNER JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = obs.idOrden
            WHERE obs.id = @Id
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))",
            new { Id = idObs, UsuarioEmpresa = _session.IdUser });
    }

    // ========================================================================
    // 4. BANDEJA E INGRESO A HOSPITALIZACIÓN
    // ========================================================================

    private async Task AsegurarTablaIngresoHospitalizacionAsync()
    {
        if (_ingresoSchemaVerificado) return;
        await _ingresoSchemaLock.WaitAsync();
        try
        {
            if (_ingresoSchemaVerificado) return;
            await _db.ExecuteAsync(@"
            IF OBJECT_ID('dbo.hvt_ingresoHospitalizacion', 'U') IS NULL
            CREATE TABLE dbo.hvt_ingresoHospitalizacion (
                id INT IDENTITY(1,1) PRIMARY KEY,
                idOrden INT NOT NULL,
                nhcl INT NOT NULL,
                idJaula INT NULL,
                ubicacionJaula NVARCHAR(150) NOT NULL CONSTRAINT DF_hvt_ingHosp_ubic DEFAULT(''),
                indicaciones NVARCHAR(MAX) NOT NULL CONSTRAINT DF_hvt_ingHosp_ind DEFAULT(''),
                hidratacionFluidoterapia NVARCHAR(MAX) NOT NULL CONSTRAINT DF_hvt_ingHosp_hidr DEFAULT(''),
                dietaCuidados NVARCHAR(MAX) NOT NULL CONSTRAINT DF_hvt_ingHosp_dieta DEFAULT(''),
                fechaIngreso DATETIME NOT NULL CONSTRAINT DF_hvt_ingHosp_fecha DEFAULT(GETDATE()),
                idUsuario INT NOT NULL DEFAULT(0),
                estado CHAR(1) NOT NULL CONSTRAINT DF_hvt_ingHosp_est DEFAULT('A'),
                reqHospitalizacionOverride BIT NULL,
                reqCirugiaOverride BIT NULL,
                CONSTRAINT UQ_hvt_ingHosp_orden UNIQUE (idOrden)
            );
            IF COL_LENGTH('dbo.hvt_ingresoHospitalizacion', 'reqHospitalizacionOverride') IS NULL
                ALTER TABLE dbo.hvt_ingresoHospitalizacion ADD reqHospitalizacionOverride BIT NULL;
            IF COL_LENGTH('dbo.hvt_ingresoHospitalizacion', 'reqCirugiaOverride') IS NULL
                ALTER TABLE dbo.hvt_ingresoHospitalizacion ADD reqCirugiaOverride BIT NULL;
            IF OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NULL
                ALTER TABLE dbo.qvt_calendario_cirugias ADD id_orden INT NULL;");
            _ingresoSchemaVerificado = true;
        }
        finally
        {
            _ingresoSchemaLock.Release();
        }
    }

    private async Task SincronizarOrdenesCirugiasProgramadasSinOrdenAsync()
    {
        if (!_session.IsAuthenticated) return;
        await _db.ExecuteAsync($@"
            SET XACT_ABORT ON;
            IF OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NOT NULL
            BEGIN
                BEGIN TRANSACTION;
                DECLARE @Sec INT, @Nhcl INT, @CodMed INT, @Loc INT, @Fecha DATE, @Hora VARCHAR(20), @UserIng INT;
                DECLARE @EmpresaCirugia INT = ({AlcanceEmpresaClinica.Empresa});
                DECLARE cur_cir CURSOR LOCAL FAST_FORWARD FOR
                    SELECT sec, nhcl, codmed, localidad, CAST(fechacirugia AS DATE),
                        RTRIM(ISNULL(horainicio, '08:00')), ISNULL(NULLIF(usering, 0), @UsuarioEmpresa)
                    FROM dbo.qvt_calendario_cirugias WITH (UPDLOCK, HOLDLOCK)
                    WHERE ISNULL(estado, 'A') = 'A'
                      AND (id_orden IS NULL OR id_orden <= 0)
                      AND localidad IN ({AlcanceEmpresaClinica.Localidades})
                      AND nhcl IN ({AlcanceEmpresaClinica.Pacientes})
                      AND CAST(fechacirugia AS DATE) >= CAST(GETDATE() AS DATE);

                OPEN cur_cir;
                FETCH NEXT FROM cur_cir INTO @Sec, @Nhcl, @CodMed, @Loc, @Fecha, @Hora, @UserIng;
                WHILE @@FETCH_STATUS = 0
                BEGIN
                    DECLARE @IdCliente INT = 0, @NombreProp NVARCHAR(200) = '', @TipoOrigen VARCHAR(5) = 'M', @IdEsp INT = 0, @Prefijo VARCHAR(10) = 'CIR', @SigNum INT = 1;
                    SELECT TOP 1
                        @IdCliente = ISNULL(p.mas_idcliente, 0),
                        @NombreProp = LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))),
                        @TipoOrigen = ISNULL(NULLIF(RTRIM(p.mas_origen), ''), 'M')
                    FROM dbo.vt_pacientes p
                    LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
                    WHERE p.mas_nhcl = @Nhcl;

                    {AlcanceEmpresaClinica.SeleccionarEspecialidadCirugia("@CodMed")}

                    SELECT @SigNum = COUNT(1) + 1
                    FROM dbo.vt_ordenAtencion
                    WHERE CAST(ordenAten_fecha AS DATE) = @Fecha AND ordenAten_esp_numero = @IdEsp
                      AND ordenAten_idlocalidad IN (SELECT l.loc_id FROM dbo.vt_localidades l
                          WHERE l.idEmpresa = @EmpresaCirugia);

                    DECLARE @TurnoCodigo VARCHAR(20) = @Prefijo + '-' + RIGHT('00' + CAST(@SigNum AS VARCHAR(10)), CASE WHEN @SigNum < 100 THEN 2 ELSE LEN(CAST(@SigNum AS VARCHAR(10))) END);

                    INSERT INTO dbo.vt_ordenAtencion (
                        ordenAten_nombre, ordenAten_idcliente, ordenAten_nhcl, ordenAten_idMedico,
                        ordenAten_estado, ordenAten_fecha, ordenAten_esp_numero, ordenAten_idlocalidad,
                        ordenAten_hora, ordenAten_IdUsuario, ordenaten_IPOrigen, ordenAten_etapa,
                        ordenAten_Tipo, ordenAten_Despacho, ordenAten_turno,
                        ordenAten_esProcedimiento, ordenAten_triajeMedico, ordenAten_tipoConsulta, idEmpresa
                    ) VALUES (
                        @NombreProp, @IdCliente, @Nhcl, @CodMed,
                        'A', @Fecha, @IdEsp, @Loc,
                        @Hora, @UserIng, 'AgendaCirugia', 'Quirófano',
                        @TipoOrigen, 4, @TurnoCodigo,
                        0, 0, 3, @EmpresaCirugia
                    );

                    DECLARE @NuevaOrd INT = CAST(SCOPE_IDENTITY() AS INT);
                    UPDATE dbo.qvt_calendario_cirugias SET id_orden = @NuevaOrd WHERE sec = @Sec;

                    FETCH NEXT FROM cur_cir INTO @Sec, @Nhcl, @CodMed, @Loc, @Fecha, @Hora, @UserIng;
                END
                CLOSE cur_cir;
                DEALLOCATE cur_cir;
                COMMIT TRANSACTION;
            END", new { UsuarioEmpresa = _session.IdUser });
    }

    public async Task<List<OrdenHospitalizacionColaDto>> ObtenerColaHospitalizacionAsync(string? filtro = null, int? idLocalidad = null)
    {
        await AsegurarTablaIngresoHospitalizacionAsync();
        await SincronizarOrdenesCirugiasProgramadasSinOrdenAsync();
        var tieneFiltro = !string.IsNullOrWhiteSpace(filtro);
        var filtroWhere = tieneFiltro
            ? "AND (p.mas_nombre LIKE @Filtro OR c.pa_apellidos LIKE @Filtro OR c.pa_nombres LIKE @Filtro OR CAST(o.ordenAten_folioEmpresa AS VARCHAR(20)) LIKE @Filtro OR CAST(p.mas_folioEmpresa AS VARCHAR(20)) LIKE @Filtro)"
            : string.Empty;

        var sql = $@"
            SELECT TOP (80)
                o.ordenAten_id AS OrdenAtencionId,
                p.mas_nhcl AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                RTRIM(ISNULL(c.pa_apellidos, '')) + ' ' + RTRIM(ISNULL(c.pa_nombres, '')) AS Cliente,
                RTRIM(ISNULL(e.especie_descripcion, 'No Definida')) AS Especie,
                CASE WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'H' THEN 'Hembra'
                     WHEN RTRIM(ISNULL(p.mas_sexo, '')) = 'M' THEN 'Macho'
                     ELSE RTRIM(ISNULL(p.mas_sexo, 'Indefinido')) END AS Sexo,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                CASE WHEN ISNULL(o.ordenAten_esProcedimiento, 0) = 1 THEN 'Procedimiento'
                     ELSE RTRIM(ISNULL(esp.es_descripcion, '')) END AS Especialidad,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    fm.med_fecha,
                    o.ordenAten_fecha,
                    GETDATE()
                ) AS FechaOrden,
                RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                RTRIM(ISNULL(o.ordenAten_etapa, 'Consulta')) AS Etapa,
                ing.idJaula AS JaulaId,
                ISNULL(ing.ubicacionJaula, '') AS JaulaCodigo,
                CAST(CASE WHEN ing.id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS YaIngresado,
                CAST(CASE WHEN fm.sec IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS TieneSoap,
                COALESCE(CASE WHEN fm.sec IS NOT NULL THEN o.ordenAten_id ELSE NULL END, fmUlt.med_orden, 0) AS UltimoOrdenSoapId,
                CAST(COALESCE(
                    ing.reqHospitalizacionOverride,
                    CAST(ISNULL(fm.med_requiereHospitalizacion, 0) AS BIT),
                    0
                ) AS BIT) AS RequiereHospitalizacion,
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
                                       AND EXISTS (SELECT 1 FROM qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A')))
                         THEN 1 ELSE 0 END
                ) AS BIT) AS RequiereCirugia,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_Protocolo qp WITH (NOLOCK)
                    WHERE qp.idOrden = o.ordenAten_id
                      AND (NULLIF(LTRIM(RTRIM(ISNULL(qp.horaInicio, ''))), '') IS NOT NULL
                           OR NULLIF(LTRIM(RTRIM(ISNULL(qp.horaFin, ''))), '') IS NOT NULL)
                ) THEN 1 ELSE 0 END AS BIT) AS TieneCirugiaIniciada,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_Protocolo qp WITH (NOLOCK)
                    WHERE qp.idOrden = o.ordenAten_id
                      AND NULLIF(LTRIM(RTRIM(ISNULL(qp.horaFin, ''))), '') IS NOT NULL
                ) THEN 1 ELSE 0 END AS BIT) AS TieneCirugiaFinalizada,
                CAST(CASE WHEN EXISTS (
                    SELECT 1 FROM qvt_formulario_alta fa WITH (NOLOCK)
                    WHERE fa.idOrden = o.ordenAten_id
                ) THEN 1 ELSE 0 END AS BIT) AS TieneAlta
            FROM vt_ordenAtencion o
            INNER JOIN vt_pacientes p ON o.ordenAten_nhcl = p.mas_nhcl
            INNER JOIN vt_clientes c ON p.mas_idcliente = c.pa_codigo
            LEFT JOIN vt_especie e ON p.mas_especie = e.especie_id
            LEFT JOIN vt_usuarios u ON o.ordenAten_idMedico = u.user_numero
            LEFT JOIN vt_especialidades esp ON o.ordenAten_esp_numero = esp.es_id
            LEFT JOIN hvt_ingresoHospitalizacion ing ON ing.idOrden = o.ordenAten_id AND ing.estado = 'A'
            OUTER APPLY (
                SELECT TOP (1) fmTop.sec, fmTop.med_requiereHospitalizacion, fmTop.med_pregunta, fmTop.med_fecha
                FROM vt_fichamedica fmTop
                WHERE fmTop.med_orden = o.ordenAten_id
                ORDER BY fmTop.sec DESC
            ) fm
            OUTER APPLY (
                SELECT TOP (1) fmPrev.med_orden
                FROM vt_fichamedica fmPrev
                WHERE fmPrev.med_nhcl = o.ordenAten_nhcl
                  AND ISNULL(fmPrev.med_orden, 0) > 0
                ORDER BY fmPrev.med_fecha DESC, fmPrev.sec DESC
            ) fmUlt
            WHERE (
                (fm.sec IS NOT NULL AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
                OR ing.id IS NOT NULL
                OR (
                    fm.sec IS NULL
                    AND (
                        ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                        OR ISNULL(o.ordenAten_Despacho, 0) = 4
                        OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                        OR (OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL
                            AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NOT NULL
                            AND EXISTS (SELECT 1 FROM qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A'))
                    )
                )
            )
              AND ISNULL(o.ordenAten_estado, 'A') <> 'I'
              -- Con la ficha cerrada sigue en la bandeja hasta que se le dé el alta, que desactiva el ingreso.
              AND (ISNULL(o.cierrehospi, 'N') <> 'S' OR ing.estado = 'A')
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})))
              AND (@IdLocalidad IS NULL OR @IdLocalidad <= 0 OR o.ordenAten_idlocalidad = @IdLocalidad)
              {filtroWhere}
            ORDER BY CASE WHEN ing.id IS NULL THEN 0 ELSE 1 END, o.ordenAten_id DESC";

        if (!_session.IsAuthenticated) return [];

        return (await _db.QueryAsync<OrdenHospitalizacionColaDto>(sql, new
        {
            Filtro = $"%{filtro?.Trim()}%",
            IdLocalidad = idLocalidad,
            UsuarioEmpresa = _session.IdUser
        })).ToList();
    }

    public async Task<Dictionary<int, TiemposEtapasOrdenDto>> ObtenerTiemposEtapasOrdenesAsync(IEnumerable<int> idsOrdenes)
    {
        if (!_session.IsAuthenticated) return new();
        var ids = idsOrdenes.Where(id => id > 0).Distinct().Take(1000).ToList();
        if (ids.Count == 0) return new();

        string sql = $@"
            SELECT
                o.ordenAten_id AS IdOrden,
                COALESCE(
                    TRY_CAST(CONCAT(CONVERT(varchar(10), o.ordenAten_fecha, 23), ' ', NULLIF(LTRIM(RTRIM(CONVERT(varchar(20), o.ordenAten_hora))), '')) AS datetime),
                    o.ordenAten_fecha
                ) AS FechaCreacion,
                triajeIni.Fecha AS InicioTriaje,
                triajeFin.Fecha AS FinTriaje,
                consIni.Fecha AS InicioConsulta,
                COALESCE(fm.med_fecha, CASE WHEN o.ordenAten_estado = 'T' THEN o.ordenAten_fechaProcesado END) AS FinConsulta,
                ing.fechaIngreso AS FechaIngresoHosp,
                prot.InicioCirugia,
                prot.FinCirugia,
                o.ordenAten_fechaInicioRecuperacion AS InicioRecuperacion,
                o.ordenAten_fechaFinRecuperacion AS FinRecuperacion,
                alta.FechaAlta,
                CASE WHEN o.ordenAten_estado = 'T' THEN o.ordenAten_fechaProcesado END AS FechaFinOrden
            FROM vt_ordenAtencion o WITH (NOLOCK)
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS Fecha
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de triaje Orden #', o.ordenAten_id)
            ) triajeIni
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS Fecha
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Triaje de ingreso completado Orden #', o.ordenAten_id)
            ) triajeFin
            OUTER APPLY (
                SELECT MIN(v.vit_idFechaMod) AS Fecha
                FROM vt_vitacora v WITH (NOLOCK)
                WHERE v.vit_detalle = CONCAT('Inicio de consulta Orden #', o.ordenAten_id)
            ) consIni
            OUTER APPLY (
                SELECT TOP (1) fmTop.med_fecha
                FROM vt_fichamedica fmTop WITH (NOLOCK)
                WHERE fmTop.med_orden = o.ordenAten_id
                ORDER BY fmTop.sec DESC
            ) fm
            OUTER APPLY (
                SELECT TOP (1) i.fechaIngreso
                FROM hvt_ingresoHospitalizacion i WITH (NOLOCK)
                WHERE i.idOrden = o.ordenAten_id AND i.estado = 'A'
                ORDER BY i.id ASC
            ) ing
            OUTER APPLY (
                SELECT TOP (1)
                    TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaInicio)), '')) AS datetime) AS InicioCirugia,
                    TRY_CAST(CONCAT(CONVERT(varchar(10), COALESCE(qp.fecha, o.ordenAten_fecha), 23), ' ', NULLIF(LTRIM(RTRIM(qp.horaFin)), '')) AS datetime) AS FinCirugia
                FROM qvt_Protocolo qp WITH (NOLOCK)
                WHERE qp.idOrden = o.ordenAten_id
                ORDER BY qp.id DESC
            ) prot
            OUTER APPLY (
                SELECT TOP (1) fa.fecha_ing AS FechaAlta
                FROM qvt_formulario_alta fa WITH (NOLOCK)
                WHERE fa.idOrden = o.ordenAten_id
                ORDER BY fa.id DESC
            ) alta
            WHERE o.ordenAten_id IN @Ids
              AND (o.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
                   OR EXISTS (SELECT 1 FROM dbo.vt_localidades l WHERE l.loc_id = o.ordenAten_idlocalidad AND l.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})));";

        var rows = await _db.QueryAsync<TiemposEtapasOrdenDto>(sql, new { Ids = ids, UsuarioEmpresa = _session.IdUser });
        return rows.ToDictionary(r => r.IdOrden, r => r);
    }

    private sealed class PrefacturacionLineaRaw
    {
        public string Origen { get; set; } = string.Empty;
        public int CodigoProducto { get; set; }
        public string CodigoPrincipal { get; set; } = string.Empty;
        public string NombreProducto { get; set; } = string.Empty;
        public string UnidadMedida { get; set; } = "UNIDAD";
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public string CodigoImpuestoSri { get; set; } = "2";
        public string PorcentajeImpuestoRaw { get; set; } = string.Empty;
    }

    private static decimal ResolverPorcentajeIvaPrefactura(string? codigoImpuesto, string? porcentajeRaw)
    {
        var cod = (codigoImpuesto ?? string.Empty).Trim();
        var raw = (porcentajeRaw ?? string.Empty).Trim().Replace("%", "");
        if (cod != "2") return 0m;
        return raw switch
        {
            "0" or "6" or "7" or "" => 0m,
            "2" => 12m,
            "3" => 14m,
            "4" => 15m,
            "5" => 5m,
            _ when decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var pct) && pct >= 0m && pct <= 30m => pct,
            _ => 15m
        };
    }

    public async Task<PrefacturacionResumenDto> ObtenerPrefacturacionAcumuladaAsync(int idOrden)
    {
        var resumen = new PrefacturacionResumenDto { IdOrden = idOrden };
        if (idOrden <= 0 || !_session.IsAuthenticated) return resumen;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var idEmpresaOrden = await _db.ExecuteScalarAsync<int>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser });
        if (idEmpresaOrden <= 0) return resumen;

        const string sql = @"
            ;WITH SalidasNetas AS (
                SELECT
                    d.Origen,
                    d.IdRegistro,
                    MAX(d.CodigoProducto) AS CodigoProducto,
                    SUM(CASE WHEN d.Cantidad - ISNULL(d.Devuelto, 0) - ISNULL(d.Merma, 0) > 0
                             THEN d.Cantidad - ISNULL(d.Devuelto, 0) - ISNULL(d.Merma, 0)
                             ELSE 0 END) AS CantidadNeta
                FROM dbo.vt_salidaClinicaLote d WITH (NOLOCK)
                WHERE d.IdOrden = @IdOrden
                GROUP BY d.Origen, d.IdRegistro
            ),
            Consumos AS (
                -- 1. Consumos entregados desde Monitoreo / Ficha 24h (hvt_cabMonitoreoMedBC)
                SELECT
                    'Ficha 24h' AS Origen,
                    COALESCE(NULLIF(s.CodigoProducto, 0), NULLIF(TRY_CAST(m.med_iddinamics AS INT), 0), prMatch.CODIGO, 0) AS CodigoProducto,
                    ISNULL(RTRIM(m.codigoprod), '') AS CodigoFallback,
                    ISNULL(RTRIM(m.proddescripcion), '') AS NombreFallback,
                    'UNIDAD' AS UnidadFallback,
                    CAST(COALESCE(s.CantidadNeta, ISNULL(m.cantprod, 0)) AS DECIMAL(18,4)) AS Cantidad,
                    CAST(ISNULL(m.precioprod, 0) AS DECIMAL(18,4)) AS PrecioFallback
                FROM dbo.hvt_cabMonitoreoMedBC m WITH (NOLOCK)
                LEFT JOIN SalidasNetas s ON s.Origen = 'MON' AND s.IdRegistro = m.id
                OUTER APPLY (
                    SELECT TOP 1 p2.CODIGO
                    FROM VeterinariaFacturacion.dbo.PRODUCTO p2 WITH (NOLOCK)
                    WHERE p2.IDEMPRESA = @IdEmpresaOrden
                      AND (p2.CODIGO_PRINCIPAL = m.codigoprod OR CAST(p2.CODIGO AS VARCHAR(50)) = m.codigoprod)
                ) prMatch
                WHERE m.ordenId = @IdOrden
                  AND m.modulo = 'Monitoreo'
                  AND ISNULL(m.estado, 'A') = 'A'
                  AND (m.grupo = 'ENTREGADO' OR s.CantidadNeta > 0)
                  AND COALESCE(s.CantidadNeta, ISNULL(m.cantprod, 0)) > 0

                UNION ALL

                -- 2. Consumos descargados de Ficha 24h, Quirófano (tras Finalizar cirugía) y Recuperación (qvt_productosUtilizados)
                SELECT
                    CASE
                        WHEN q.modulo IN ('EnfermeriaIng', 'FichaHospital', 'Kardex') THEN 'Ficha 24h'
                        WHEN q.modulo IN ('Recuperacion', 'SalaRecuperacion', 'PostOperatorio', 'Recuperacion-Fluido') THEN 'Recuperación'
                        WHEN q.modulo IN ('Vacunacion', 'Desparasitacion', 'Antiparasitario') THEN 'Procedimientos'
                        WHEN q.modulo IN ('Triaje', 'TriajeIngreso') THEN 'Triaje'
                        WHEN q.modulo IN ('Consulta', 'FichaMedica') THEN 'Consulta'
                        WHEN q.modulo IN ('Recetario', 'Receta', 'Farmacia') THEN 'Recetario / Farmacia'
                        ELSE 'Quirófano / Cirugía'
                    END AS Origen,
                    COALESCE(NULLIF(s.CodigoProducto, 0), prMatch.CODIGO, 0) AS CodigoProducto,
                    ISNULL(RTRIM(CONVERT(VARCHAR(50), q.codigoprod)), '') AS CodigoFallback,
                    ISNULL(RTRIM(q.proddescripcion), '') AS NombreFallback,
                    'UNIDAD' AS UnidadFallback,
                    CAST(COALESCE(s.CantidadNeta, ISNULL(q.cantprod, 0)) AS DECIMAL(18,4)) AS Cantidad,
                    CAST(ISNULL(q.precioprod, 0) AS DECIMAL(18,4)) AS PrecioFallback
                FROM dbo.qvt_productosUtilizados q WITH (NOLOCK)
                LEFT JOIN SalidasNetas s ON s.Origen = 'QUI' AND s.IdRegistro = q.id
                OUTER APPLY (
                    SELECT TOP 1 p2.CODIGO
                    FROM VeterinariaFacturacion.dbo.PRODUCTO p2 WITH (NOLOCK)
                    WHERE p2.IDEMPRESA = @IdEmpresaOrden
                      AND (p2.CODIGO_PRINCIPAL = CONVERT(VARCHAR(50), q.codigoprod)
                           OR CAST(p2.CODIGO AS VARCHAR(50)) = CONVERT(VARCHAR(50), q.codigoprod))
                ) prMatch
                WHERE q.ordenId = @IdOrden
                  AND ISNULL(q.estado, 'Vigente') IN ('Vigente', 'A')
                  AND (s.CantidadNeta > 0 OR ISNULL(q.observaciones, '') LIKE '%[[]FARMACIA:ENTREGADO]%' OR ISNULL(q.observaciones, '') LIKE '%[[]SIN_INV]%')
                  AND COALESCE(s.CantidadNeta, ISNULL(q.cantprod, 0)) > 0

                UNION ALL

                -- 3. Medicación aplicada en consulta (ya descargada al guardar SOAP)
                SELECT
                    'Consulta' AS Origen,
                    ISNULL(vm.med_idProdu, 0) AS CodigoProducto,
                    CAST(ISNULL(vm.med_idProdu, 0) AS VARCHAR(50)) AS CodigoFallback,
                    ISNULL(RTRIM(vm.med_otroMedicamento), '') AS NombreFallback,
                    'UNIDAD' AS UnidadFallback,
                    CAST(ISNULL(vm.med_cantidad, 0) AS DECIMAL(18,4)) AS Cantidad,
                    CAST(0 AS DECIMAL(18,4)) AS PrecioFallback
                FROM dbo.vt_medicinas vm WITH (NOLOCK)
                WHERE vm.med_id_orden = @IdOrden
                  AND LTRIM(RTRIM(ISNULL(vm.med_tipo, ''))) = 'C'
                  AND LTRIM(RTRIM(ISNULL(vm.med_estado, ''))) = 'Descargado'
                  AND CAST(ISNULL(vm.med_cantidad, 0) AS DECIMAL(18,4)) > 0
            )
            SELECT
                c.Origen,
                c.CodigoProducto,
                COALESCE(NULLIF(LTRIM(RTRIM(pr.CODIGO_PRINCIPAL)), ''), NULLIF(c.CodigoFallback, ''), CAST(c.CodigoProducto AS VARCHAR(50))) AS CodigoPrincipal,
                COALESCE(NULLIF(LTRIM(RTRIM(pr.NOMBRE)), ''), NULLIF(c.NombreFallback, ''), 'Producto') AS NombreProducto,
                COALESCE(NULLIF(LTRIM(RTRIM(pr.UNIDAD_MEDIDA)), ''), c.UnidadFallback, 'UNIDAD') AS UnidadMedida,
                c.Cantidad,
                CASE
                    WHEN ISNULL(pr.VALOR_UNITARIO, 0) > 0 AND ISNULL(pr.FACTOR_CONVERSION_INVENTARIO, 1) > 1
                        THEN CAST(ROUND(pr.VALOR_UNITARIO / pr.FACTOR_CONVERSION_INVENTARIO, 4) AS DECIMAL(18,4))
                    WHEN ISNULL(pr.VALOR_UNITARIO, 0) > 0
                        THEN CAST(pr.VALOR_UNITARIO AS DECIMAL(18,4))
                    ELSE c.PrecioFallback
                END AS PrecioUnitario,
                ISNULL(RTRIM(pr.CODIGOIMPUESTO), '2') AS CodigoImpuestoSri,
                ISNULL(RTRIM(pr.PORCENTAJEIMPUESTO), '') AS PorcentajeImpuestoRaw
            FROM Consumos c
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr WITH (NOLOCK)
                ON pr.CODIGO = c.CodigoProducto AND pr.IDEMPRESA = @IdEmpresaOrden;";

        var lineas = (await _db.QueryAsync<PrefacturacionLineaRaw>(sql, new { IdOrden = idOrden, IdEmpresaOrden = idEmpresaOrden })).ToList();

        resumen.Items = lineas
            .GroupBy(x => x.CodigoProducto > 0
                ? $"ID:{x.CodigoProducto}"
                : $"TXT:{x.NombreProducto.Trim().ToUpperInvariant()}|{x.UnidadMedida.Trim().ToUpperInvariant()}")
            .Select(g =>
            {
                var first = g.First();
                var precio = g.Select(x => x.PrecioUnitario).FirstOrDefault(p => p > 0m);
                var ivaPct = ResolverPorcentajeIvaPrefactura(first.CodigoImpuestoSri, first.PorcentajeImpuestoRaw);
                var origenes = string.Join(", ", g.Select(x => x.Origen).Where(o => !string.IsNullOrWhiteSpace(o)).Distinct());
                return new PrefacturacionItemAcumuladoDto
                {
                    CodigoProducto = first.CodigoProducto,
                    CodigoPrincipal = first.CodigoPrincipal,
                    NombreProducto = first.NombreProducto,
                    UnidadMedida = first.UnidadMedida,
                    CantidadTotal = g.Sum(x => x.Cantidad),
                    VecesAplicado = g.Count(),
                    Origenes = origenes,
                    PrecioUnitario = precio,
                    PorcentajeIva = ivaPct
                };
            })
            .OrderBy(x => x.NombreProducto)
            .ToList();

        var estadia = await AdmisionFacturacionService.CalcularEstadiaHospitalizacionAsync(_db, idOrden, idEmpresaOrden);
        if (estadia.Aplica)
        {
            resumen.Items.Insert(0, new PrefacturacionItemAcumuladoDto
            {
                CodigoProducto = EFactCatalogService.CodigoHospitalizacionDefault,
                CodigoPrincipal = "HOSP-DIA",
                NombreProducto = $"Hospitalización ({estadia.EtiquetaDuracion})",
                UnidadMedida = "DIA",
                CantidadTotal = estadia.DiasProporcionales,
                VecesAplicado = 1,
                Origenes = $"Estadía ({estadia.FechaInicio:dd/MM HH:mm} - {estadia.FechaFin:dd/MM HH:mm})",
                PrecioUnitario = estadia.PrecioDia,
                PorcentajeIva = 0m
            });
        }

        var rec = await AdmisionFacturacionService.CalcularRecuperacionAsync(_db, idOrden, idEmpresaOrden);
        if (rec.Aplica)
        {
            resumen.Items.Insert(estadia.Aplica ? 1 : 0, new PrefacturacionItemAcumuladoDto
            {
                CodigoProducto = EFactCatalogService.CodigoRecuperacionDefault,
                CodigoPrincipal = "RECUP-HR",
                NombreProducto = $"Recuperación ({rec.EtiquetaDuracion})",
                UnidadMedida = "HORA",
                CantidadTotal = rec.HorasCobrables,
                VecesAplicado = 1,
                Origenes = $"Recuperación ({rec.FechaInicio:dd/MM HH:mm} - {rec.FechaFin:dd/MM HH:mm})",
                PrecioUnitario = rec.PrecioHora,
                PorcentajeIva = 0m
            });
        }

        return resumen;
    }

    public async Task<IngresoHospitalizacionDto> ObtenerIngresoHospitalizacionAsync(int idOrden, int nhcl)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await ValidarOrdenPacienteAsync(idOrden, nhcl);
        await AsegurarTablaIngresoHospitalizacionAsync();

        var existente = await _db.QueryFirstOrDefaultAsync<IngresoHospitalizacionDto>(@"
            SELECT id AS Id, idOrden AS IdOrden, nhcl AS Nhcl, idJaula AS IdJaula,
                   ISNULL(ubicacionJaula, '') AS UbicacionJaula,
                   ISNULL(indicaciones, '') AS Indicaciones,
                   ISNULL(hidratacionFluidoterapia, '') AS HidratacionFluidoterapia,
                   ISNULL(dietaCuidados, '') AS DietaCuidados,
                   fechaIngreso AS FechaIngreso, idUsuario AS IdUsuario, estado AS Estado
            FROM hvt_ingresoHospitalizacion
            WHERE idOrden = @IdOrden AND nhcl = @Nhcl",
            new { IdOrden = idOrden, Nhcl = nhcl });

        return existente ?? new IngresoHospitalizacionDto { IdOrden = idOrden, Nhcl = nhcl };
    }

    public async Task GuardarIngresoHospitalizacionAsync(IngresoHospitalizacionDto dto, int idUsuario)
    {
        ArgumentNullException.ThrowIfNull(dto);
        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            throw new UnauthorizedAccessException("La sesión no está autorizada para registrar la hospitalización.");
        if (dto.IdOrden <= 0 || dto.Nhcl <= 0)
            throw new ArgumentException("La orden y NHCL son obligatorios para iniciar la hospitalización.");

        await ValidarOrdenPacienteAsync(dto.IdOrden, dto.Nhcl);
        await AsegurarTablaIngresoHospitalizacionAsync();

        var ubicacion = (dto.UbicacionJaula ?? string.Empty).Trim();
        var indicaciones = (dto.Indicaciones ?? string.Empty).Trim();
        var hidratacion = (dto.HidratacionFluidoterapia ?? string.Empty).Trim();
        var dieta = (dto.DietaCuidados ?? string.Empty).Trim();

        await _db.ExecuteAsync($@"
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            DECLARE @JaulaAnterior int = (SELECT idJaula FROM dbo.hvt_ingresoHospitalizacion WITH (UPDLOCK, HOLDLOCK)
                WHERE idOrden = @IdOrden);

            IF @IdJaula IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM dbo.vt_jaulas j WITH (UPDLOCK, HOLDLOCK)
                JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id = @IdOrden AND o.ordenAten_idlocalidad = j.jau_localidad
                WHERE j.jau_id = @IdJaula AND j.jau_id IN ({AlcanceEmpresaClinica.Jaulas}) AND j.jau_estado = 'A'
                  AND (j.jau_orden_actual = @IdOrden OR (j.jau_ocupada = 0 AND j.jau_orden_actual IS NULL)))
                THROW 51042, 'La jaula no está disponible en la sucursal de esta orden.', 1;

            IF EXISTS (SELECT 1 FROM hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden)
            BEGIN
                UPDATE hvt_ingresoHospitalizacion
                SET idJaula = @IdJaula,
                    ubicacionJaula = @UbicacionJaula,
                    indicaciones = @Indicaciones,
                    hidratacionFluidoterapia = @HidratacionFluidoterapia,
                    dietaCuidados = @DietaCuidados,
                    idUsuario = @IdUsuario,
                    estado = 'A'
                WHERE idOrden = @IdOrden;
            END
            ELSE
            BEGIN
                INSERT INTO hvt_ingresoHospitalizacion
                    (idOrden, nhcl, idJaula, ubicacionJaula, indicaciones, hidratacionFluidoterapia, dietaCuidados, idUsuario, estado)
                VALUES
                    (@IdOrden, @Nhcl, @IdJaula, @UbicacionJaula, @Indicaciones, @HidratacionFluidoterapia, @DietaCuidados, @IdUsuario, 'A');
            END

            DECLARE @EsHosp BIT = COALESCE(
                (SELECT TOP 1 reqHospitalizacionOverride FROM hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden),
                (SELECT TOP 1 CAST(ISNULL(med_requiereHospitalizacion, 0) AS BIT) FROM vt_fichamedica WHERE med_orden = @IdOrden ORDER BY sec DESC),
                0
            );

            UPDATE vt_ordenAtencion
            SET ordenAten_etapa = CASE WHEN @EsHosp = 1 THEN 'Hospitalización' ELSE 'Quirófano' END
            WHERE ordenAten_id = @IdOrden AND ISNULL(cierrehospi, 'N') <> 'S';

            IF OBJECT_ID('dbo.vt_jaulas', 'U') IS NOT NULL
            BEGIN
                IF @JaulaAnterior IS NOT NULL AND @JaulaAnterior > 0 AND (@IdJaula IS NULL OR @IdJaula <> @JaulaAnterior)
                    UPDATE vt_jaulas SET jau_ocupada = 0, jau_nhcl_actual = NULL, jau_orden_actual = NULL
                    WHERE jau_id = @JaulaAnterior AND jau_orden_actual = @IdOrden AND jau_id IN ({AlcanceEmpresaClinica.Jaulas});

                IF @IdJaula IS NOT NULL AND @IdJaula > 0
                    UPDATE vt_jaulas SET jau_ocupada = 1, jau_nhcl_actual = @Nhcl, jau_orden_actual = @IdOrden WHERE jau_id = @IdJaula;
            END;
            COMMIT TRANSACTION;",
            new
            {
                dto.IdOrden,
                dto.Nhcl,
                IdJaula = dto.IdJaula is > 0 ? dto.IdJaula : null,
                UbicacionJaula = ubicacion,
                Indicaciones = indicaciones,
                HidratacionFluidoterapia = hidratacion,
                DietaCuidados = dieta,
                IdUsuario = idUsuario,
                UsuarioEmpresa = idUsuario
            });

        await _db.RegistrarBitacoraAsync(
            $"Ingreso a hospitalización Orden={dto.IdOrden} Jaula={(string.IsNullOrWhiteSpace(ubicacion) ? "Sin asignar" : ubicacion)}",
            idUsuario, "Hosp_BandejaOrdenes");
    }

    public async Task<(bool TieneDatosCirugia, bool TieneDatosHospitalizacion)> VerificarDatosModulosOrdenAsync(int idOrden, int nhcl)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        await AsegurarTablaIngresoHospitalizacionAsync();
        const string sql = @"
            SELECT
                CAST(CASE WHEN
                    (OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL AND EXISTS (
                        SELECT 1 FROM qvt_calendario_cirugias
                        WHERE estado = 'A'
                          AND ((COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NOT NULL AND id_orden = @IdOrden)
                               OR ((COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NULL OR id_orden IS NULL) AND nhcl = @Nhcl AND fechacirugia >= CAST(GETDATE() AS date)))))
                    OR EXISTS (SELECT 1 FROM qvt_preanestesia WHERE orden = @IdOrden)
                    OR EXISTS (SELECT 1 FROM qvt_verificacion WHERE fichamedr = @IdOrden)
                    OR (OBJECT_ID('dbo.qvt_monitorizacion_anestesia', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM qvt_monitorizacion_anestesia WHERE id_orden = @IdOrden))
                    OR EXISTS (SELECT 1 FROM qvt_RegistroAnestesia WHERE idOrden = @IdOrden)
                    OR EXISTS (SELECT 1 FROM qvt_Protocolo WHERE idOrden = @IdOrden)
                    OR EXISTS (SELECT 1 FROM qvt_observaciones_recuperacion WHERE idOrden = @IdOrden AND estado = 'A')
                    OR EXISTS (SELECT 1 FROM qvt_enfFechas WHERE idOrdenAtencion = @IdOrden AND diaPostquirurgico IS NOT NULL AND diaPostquirurgico > 0)
                THEN 1 ELSE 0 END AS BIT) AS TieneCirugia,
                CAST(CASE WHEN
                    EXISTS (
                        SELECT 1 FROM hvt_ingresoHospitalizacion
                        WHERE idOrden = @IdOrden AND estado = 'A'
                          AND NULLIF(LTRIM(RTRIM(ISNULL(indicaciones, '') + ISNULL(hidratacionFluidoterapia, '') + ISNULL(dietaCuidados, ''))), '') IS NOT NULL
                    )
                    OR EXISTS (SELECT 1 FROM qvt_enfSignosVitales WHERE idOrdenAtencion = @IdOrden)
                    OR EXISTS (SELECT 1 FROM hvt_bloque1ficha WHERE idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(ISNULL(medicacion, ''))), '') IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM hvt_bloque2ficha WHERE idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(ISNULL(alimentacion, ''))), '') IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM hvt_bloque3ficha WHERE idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(ISNULL(fluidoterapia, ''))), '') IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM hvt_bloqueMonitoreo WHERE idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(
                        ISNULL(txt1,'') + ISNULL(txt2,'') + ISNULL(txt3,'') + ISNULL(txt4,'') +
                        ISNULL(txt5,'') + ISNULL(txt6,'') + ISNULL(txt7,'') + ISNULL(txt8,'') +
                        ISNULL(txt9,'') + ISNULL(txt10,'') + ISNULL(txt11,'') + ISNULL(txt12,'') +
                        ISNULL(txt13,'') + ISNULL(txt14,'') + ISNULL(txt15,'') + ISNULL(txt16,'') +
                        ISNULL(txt17,'') + ISNULL(txt18,'') + ISNULL(txt19,'') + ISNULL(txt20,'') +
                        ISNULL(txt21,'') + ISNULL(txt22,'') + ISNULL(txt23,'') + ISNULL(txt24,''))), '') IS NOT NULL)
                THEN 1 ELSE 0 END AS BIT) AS TieneHospitalizacion;";

        var res = await _db.QueryFirstOrDefaultAsync<(bool TieneCirugia, bool TieneHospitalizacion)>(sql, new { IdOrden = idOrden, Nhcl = nhcl });
        return (res.TieneCirugia, res.TieneHospitalizacion);
    }

    public async Task<(bool TienePreanestesia, bool TienePausaSeguridad)> ObtenerEstadoFlujoCirugiaAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        if (idOrden <= 0) return (false, false);
        const string sql = @"
            SELECT
                CAST(CASE WHEN EXISTS (SELECT 1 FROM qvt_preanestesia WHERE orden = @IdOrden) THEN 1 ELSE 0 END AS BIT) AS TienePreanestesia,
                CAST(CASE WHEN EXISTS (SELECT 1 FROM qvt_verificacion WHERE fichamedr = @IdOrden) THEN 1 ELSE 0 END AS BIT) AS TienePausaSeguridad;";
        return await _db.QueryFirstOrDefaultAsync<(bool TienePreanestesia, bool TienePausaSeguridad)>(sql, new { IdOrden = idOrden });
    }

    public async Task<bool> ActualizarIndicacionesModalAsync(int idOrden, int nhcl, bool requiereCirugia, bool requiereHospitalizacion, int idUsuario)
    {
        if (!requiereCirugia && !requiereHospitalizacion)
            throw new InvalidOperationException("Mantén activa Cirugía o Hospitalización.");

        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
        if (idOrden <= 0 || nhcl <= 0) return false;
        await ValidarOrdenPacienteAsync(idOrden, nhcl);
        await AsegurarTablaIngresoHospitalizacionAsync();

        var actuales = await VerificarDatosModulosOrdenAsync(idOrden, nhcl);
        if (!requiereCirugia && actuales.TieneDatosCirugia)
            throw new InvalidOperationException("No se puede deshabilitar Cirugía porque ya existen registros en sus módulos.");
        if (!requiereHospitalizacion && actuales.TieneDatosHospitalizacion)
            throw new InvalidOperationException("No se puede deshabilitar Hospitalización porque ya existen registros en sus módulos.");

        await _db.ExecuteAsync(@"
            IF EXISTS (SELECT 1 FROM vt_fichamedica WHERE med_orden = @IdOrden AND med_nhcl = @Nhcl)
            BEGIN
                UPDATE vt_fichamedica
                SET med_pregunta = @Pregunta,
                    med_requiereHospitalizacion = @ReqHosp,
                    med_idmodifica = @IdUsuario,
                    med_fechamodifica = GETDATE()
                WHERE med_orden = @IdOrden AND med_nhcl = @Nhcl;
            END

            IF EXISTS (SELECT 1 FROM hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden)
            BEGIN
                UPDATE hvt_ingresoHospitalizacion
                SET reqHospitalizacionOverride = @ReqHospBit,
                    reqCirugiaOverride = @ReqCirBit,
                    idUsuario = @IdUsuario,
                    estado = 'A'
                WHERE idOrden = @IdOrden;
            END
            ELSE
            BEGIN
                INSERT INTO hvt_ingresoHospitalizacion
                    (idOrden, nhcl, idUsuario, estado, reqHospitalizacionOverride, reqCirugiaOverride)
                VALUES
                    (@IdOrden, @Nhcl, @IdUsuario, 'A', @ReqHospBit, @ReqCirBit);
            END

            UPDATE vt_ordenAtencion
            SET ordenAten_etapa = CASE WHEN @ReqHospBit = 1 THEN 'Hospitalización' WHEN @ReqCirBit = 1 THEN 'Quirófano' ELSE ordenAten_etapa END
            WHERE ordenAten_id = @IdOrden AND ISNULL(cierrehospi, 'N') <> 'S';",
            new
            {
                IdOrden = idOrden,
                Nhcl = nhcl,
                Pregunta = requiereCirugia ? "S" : "N",
                ReqHosp = requiereHospitalizacion ? 1 : 0,
                ReqHospBit = requiereHospitalizacion,
                ReqCirBit = requiereCirugia,
                IdUsuario = idUsuario
            });

        await _db.RegistrarBitacoraAsync(
            $"Actualizó indicaciones desde bandeja Orden={idOrden} Cirugía={requiereCirugia} Hosp={requiereHospitalizacion}",
            idUsuario, "Hosp_BandejaOrdenes");
        return true;
    }

    public async Task<bool> OrdenRequiereCirugiaAsync(int idOrden)
    {
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        if (idOrden <= 0) return false;
        await AsegurarTablaIngresoHospitalizacionAsync();
        var req = await _db.ExecuteScalarAsync<bool>(@"
            SELECT CAST(COALESCE(
                (SELECT TOP 1 reqCirugiaOverride FROM hvt_ingresoHospitalizacion WHERE idOrden = @IdOrden AND estado = 'A'),
                (SELECT TOP 1 CAST(CASE WHEN UPPER(RTRIM(ISNULL(med_pregunta, 'N'))) = 'S' THEN 1 ELSE 0 END AS BIT)
                 FROM vt_fichamedica WHERE med_orden = @IdOrden ORDER BY sec DESC),
                (SELECT TOP 1 CAST(CASE WHEN ISNULL(o.ordenAten_tipoConsulta, 0) = 3
                                          OR ISNULL(o.ordenAten_Despacho, 0) = 4
                                          OR RTRIM(ISNULL(o.ordenAten_etapa, '')) = 'Quirófano'
                                          OR (OBJECT_ID('dbo.qvt_calendario_cirugias', 'U') IS NOT NULL
                                              AND COL_LENGTH('dbo.qvt_calendario_cirugias', 'id_orden') IS NOT NULL
                                              AND EXISTS (SELECT 1 FROM qvt_calendario_cirugias q WHERE q.id_orden = o.ordenAten_id AND q.estado = 'A'))
                                        THEN 1 ELSE 0 END AS BIT)
                 FROM vt_ordenAtencion o WHERE o.ordenAten_id = @IdOrden),
                0
            ) AS BIT)",
            new { IdOrden = idOrden });
        return req;
    }

    public async Task<List<OrdenHospitalizacionColaDto>> ObtenerOrdenesParaEpicrisisAsync(int? idLocalidad = null)
    {
        if (!_session.IsAuthenticated) return [];
        await AsegurarTablaIngresoHospitalizacionAsync();
        var loc = idLocalidad is > 0 ? idLocalidad.Value : (_session.Localidad > 0 ? _session.Localidad : 1);

        var sql = $@"
            SELECT TOP (150)
                o.ordenAten_id AS OrdenAtencionId,
                p.mas_nhcl AS Nhcl,
                RTRIM(ISNULL(p.mas_nombre, '')) AS Paciente,
                LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) AS Cliente,
                RTRIM(ISNULL(e.especie_descripcion, 'No Definida')) AS Especie,
                RTRIM(ISNULL(p.mas_sexo, '')) AS Sexo,
                RTRIM(ISNULL(u.user_nombre, '')) AS Medico,
                COALESCE(ing.fechaIngreso, o.ordenAten_fecha, GETDATE()) AS FechaOrden,
                RTRIM(ISNULL(o.ordenAten_estado, 'A')) AS Estado,
                RTRIM(ISNULL(o.ordenAten_etapa, 'Hospitalización')) AS Etapa,
                ing.idJaula AS JaulaId,
                ISNULL(ing.ubicacionJaula, '') AS JaulaCodigo,
                CAST(CASE WHEN ing.id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS YaIngresado,
                CAST(1 AS BIT) AS RequiereHospitalizacion,
                CAST(CASE WHEN ISNULL(o.cierrehospi, 'N') = 'S'
                            OR EXISTS (SELECT 1 FROM dbo.qvt_formulario_alta fa WHERE fa.idOrden = o.ordenAten_id)
                            OR EXISTS (SELECT 1 FROM dbo.vt_epicrisis ep WHERE ep.IdOrden = o.ordenAten_id AND ep.FechaEgreso IS NOT NULL)
                          THEN 1 ELSE 0 END AS BIT) AS TieneAlta
            FROM dbo.vt_ordenAtencion o
            INNER JOIN dbo.vt_localidades loc ON loc.loc_id = o.ordenAten_idlocalidad
                AND loc.idEmpresa IN ({AlcanceEmpresaClinica.Empresa})
            INNER JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            LEFT JOIN dbo.vt_especie e ON e.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            OUTER APPLY (
                SELECT TOP 1 h.id, h.idJaula, h.ubicacionJaula, h.fechaIngreso
                FROM dbo.hvt_ingresoHospitalizacion h
                WHERE h.idOrden = o.ordenAten_id
                ORDER BY h.id DESC
            ) ing
            WHERE o.ordenAten_idlocalidad = @Loc
              AND (
                  ing.id IS NOT NULL
                  OR EXISTS (SELECT 1 FROM dbo.vt_fichamedica fm WHERE fm.med_orden = o.ordenAten_id AND ISNULL(fm.med_requiereHospitalizacion, 0) = 1)
                  OR EXISTS (SELECT 1 FROM dbo.vt_epicrisis ep WHERE ep.IdOrden = o.ordenAten_id)
              )
            ORDER BY
                CASE WHEN ISNULL(o.cierrehospi, 'N') = 'S'
                          OR EXISTS (SELECT 1 FROM dbo.qvt_formulario_alta fa WHERE fa.idOrden = o.ordenAten_id)
                     THEN 1 ELSE 0 END,
                COALESCE(ing.fechaIngreso, o.ordenAten_fecha) DESC,
                o.ordenAten_id DESC";

        return (await _db.QueryAsync<OrdenHospitalizacionColaDto>(sql, new
        {
            Loc = loc,
            UsuarioEmpresa = _session.IdUser
        })).ToList();
    }

    public async Task<EpicrisisResumenCompletoDto> ObtenerEpicrisisCompletaAsync(int idOrden, int nhcl)
    {
        var resumen = new EpicrisisResumenCompletoDto { IdOrden = idOrden, Nhcl = nhcl };
        if (idOrden <= 0) return resumen;

        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden);
        var p = new { IdOrden = idOrden };

        // Cada bloque se lee por separado: un dato con formato inesperado en una
        // sección no debe impedir que el médico vea el resto de la hospitalización.
        async Task<List<T>> LeerAsync<T>(string seccion, string sql, object? parametros = null)
        {
            try { return (await _db.QueryAsync<T>(sql, parametros ?? p)).ToList(); }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Epicrisis orden {IdOrden}: no se pudo leer {Seccion}.", idOrden, seccion);
                resumen.Advertencias.Add(seccion);
                return [];
            }
        }

        // 1. Cabecera paciente + orden
        var cab = await _db.QueryFirstOrDefaultAsync<dynamic>(@"
            SELECT TOP 1
                o.ordenAten_id AS IdOrden,
                o.ordenAten_nhcl AS Nhcl,
                o.ordenAten_fecha AS FechaOrden,
                RTRIM(ISNULL(p.mas_nombre, '')) AS PacienteNombre,
                RTRIM(ISNULL(esp.especie_descripcion, '')) AS Especie,
                RTRIM(ISNULL(r.des_raza, '')) AS Raza,
                CASE RTRIM(ISNULL(p.mas_sexo, '')) WHEN 'M' THEN 'Macho' WHEN 'H' THEN 'Hembra' ELSE RTRIM(ISNULL(p.mas_sexo, '')) END AS Sexo,
                LTRIM(RTRIM(ISNULL(c.pa_apellidos, '') + ' ' + ISNULL(c.pa_nombres, ''))) AS PropietarioNombre,
                RTRIM(ISNULL(c.pa_cedula, '')) AS PropietarioCedula,
                COALESCE(NULLIF(LTRIM(RTRIM(c.pa_movil)), ''), NULLIF(LTRIM(RTRIM(c.pa_telefono)), ''), '') AS PropietarioTelefono,
                RTRIM(ISNULL(u.user_nombre, '')) AS MedicoTratante
            FROM dbo.vt_ordenAtencion o
            LEFT JOIN dbo.vt_pacientes p ON p.mas_nhcl = o.ordenAten_nhcl
            LEFT JOIN dbo.vt_especie esp ON esp.especie_id = p.mas_especie
            LEFT JOIN dbo.vt_razas r ON r.id_raza = p.mas_raza
            LEFT JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = o.ordenAten_idMedico
            WHERE o.ordenAten_id = @IdOrden", p);

        if (cab != null)
        {
            resumen.Nhcl = cab.Nhcl ?? nhcl;
            resumen.FechaOrden = cab.FechaOrden;
            resumen.PacienteNombre = cab.PacienteNombre ?? string.Empty;
            resumen.Especie = cab.Especie ?? string.Empty;
            resumen.Raza = cab.Raza ?? string.Empty;
            resumen.Sexo = cab.Sexo ?? string.Empty;
            resumen.PropietarioNombre = cab.PropietarioNombre ?? string.Empty;
            resumen.PropietarioCedula = cab.PropietarioCedula ?? string.Empty;
            resumen.PropietarioTelefono = cab.PropietarioTelefono ?? string.Empty;
            resumen.MedicoTratante = cab.MedicoTratante ?? string.Empty;
        }

        var nhclReal = resumen.Nhcl > 0 ? resumen.Nhcl : nhcl;

        // 2. Ingreso a hospitalización (jaula, indicaciones, fluidoterapia y dieta de ingreso)
        try { resumen.Ingreso = await ObtenerIngresoHospitalizacionAsync(idOrden, nhclReal); }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Epicrisis orden {IdOrden}: no se pudo leer el ingreso.", idOrden);
            resumen.Advertencias.Add("Ingreso a hospitalización");
        }

        // 3. Anamnesis / Ficha médica de ingreso
        resumen.Anamnesis = (await LeerAsync<EpicrisisAnamnesisResumenDto>("Ficha médica de ingreso", @"
            SELECT TOP 1
                med_fecha AS Fecha,
                ISNULL(med_motivo, '') AS Motivo,
                ISNULL(med_anamnesis, '') AS Anamnesis,
                ISNULL(med_objetivo, '') AS Objetivo,
                ISNULL(med_analisis, '') AS Analisis,
                ISNULL(med_plan, '') AS [Plan],
                ISNULL(tratamiento, '') AS Tratamiento,
                ISNULL(observacionesyrecomendaciones, '') AS Recomendaciones,
                CAST(ISNULL(peso, 0) AS decimal(18,2)) AS Peso,
                CAST(ISNULL(temperatura, 0) AS decimal(18,2)) AS Temperatura,
                CAST(ISNULL(frecuenciacardiaca, 0) AS int) AS FrecuenciaCardiaca,
                CAST(ISNULL(frecuenciarespiratoria, 0) AS int) AS FrecuenciaRespiratoria,
                ISNULL(pronosticotueri, '') AS Pronostico
            FROM dbo.vt_fichamedica
            WHERE med_orden = @IdOrden
            ORDER BY sec DESC")).FirstOrDefault();

        // 4. Diagnósticos (dig_descripcion es TEXT y cie_codigo es INT: se convierten antes de comparar o recortar)
        resumen.Diagnosticos = await LeerAsync<EpicrisisDiagnosticoDto>("Diagnósticos", @"
            SELECT
                RTRIM(ISNULL(d.dig_codigoDiag, '')) AS Codigo,
                COALESCE(NULLIF(LTRIM(RTRIM(c.cie_diagnostico)), ''),
                         NULLIF(LTRIM(RTRIM(CAST(d.dig_descripcion AS varchar(max)))), ''),
                         N'Diagnóstico registrado') AS Descripcion,
                CASE WHEN RTRIM(ISNULL(d.dig_tipo, 'D')) = 'P' THEN 'Presuntivo' ELSE 'Definitivo' END AS Tipo
            FROM dbo.vt_diagnosticos d
            LEFT JOIN dbo.vt_cie10 c ON CAST(c.cie_codigo AS varchar(20)) = RTRIM(d.dig_codigoDiag)
            WHERE d.dig_id_orden = @IdOrden
            ORDER BY d.sec");

        // 5. Evoluciones médicas
        resumen.Evoluciones = await LeerAsync<EpicrisisEvolucionDto>("Evoluciones médicas", @"
            SELECT
                e.idEvolucion AS Numero,
                CASE WHEN e.fecha IS NOT NULL AND TRY_CAST(e.hora AS time) IS NOT NULL
                     THEN CAST(CAST(e.fecha AS date) AS datetime) + CAST(TRY_CAST(e.hora AS time) AS datetime)
                     ELSE COALESCE(e.fecha, e.fechaRegistro, GETDATE()) END AS Fecha,
                RTRIM(ISNULL(u.user_nombre, N'Médico')) AS Medico,
                ISNULL(e.descripcion, '') AS Descripcion,
                ISNULL(e.estadoEvolucion, 'A') AS Estado
            FROM dbo.vt_EvolucionMedico e
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = e.idUser
            WHERE e.idOrden = @IdOrden
            ORDER BY e.fecha, TRY_CAST(e.hora AS time), e.idEvolucion");

        // 6. Signos vitales de enfermería
        resumen.SignosVitales = await LeerAsync<EpicrisisSignoDto>("Signos vitales", @"
            SELECT
                ISNULL(fecha, GETDATE()) AS FechaHora,
                ISNULL(CAST(temp AS varchar(20)), '') AS Temperatura,
                ISNULL(CAST(pulso AS varchar(20)), '') AS FrecuenciaCardiaca,
                ISNULL(resp, '') AS FrecuenciaRespiratoria,
                CASE WHEN NULLIF(sistolica, '') IS NOT NULL OR NULLIF(diastolica, '') IS NOT NULL
                     THEN CONCAT(ISNULL(sistolica, ''), '/', ISNULL(diastolica, ''))
                     ELSE '' END AS Presion,
                '' AS Peso,
                LTRIM(CONCAT(ISNULL(hora, ''), ' ', ISNULL(tipo, ''))) AS Observacion
            FROM dbo.qvt_enfSignosVitales
            WHERE idOrdenAtencion = @IdOrden
              -- El formulario de enfermería crea filas vacías de plantilla: solo se listan las tomas con algún valor.
              AND (temp IS NOT NULL OR ISNULL(pulso, 0) > 0 OR NULLIF(LTRIM(RTRIM(resp)), '') IS NOT NULL
                   OR NULLIF(LTRIM(RTRIM(sistolica)), '') IS NOT NULL OR NULLIF(LTRIM(RTRIM(diastolica)), '') IS NOT NULL)
            ORDER BY fecha, sec");

        // 7. Balance hídrico de enfermería
        resumen.BalanceHidrico = await LeerAsync<EpicrisisBalanceDto>("Balance hídrico", @"
            SELECT fecha AS Fecha,
                   ISNULL(totalIng, '') AS Ingresos,
                   ISNULL(totalElm, '') AS Egresos,
                   ISNULL(tipo, '') AS Tipo
            FROM dbo.qvt_enfBalanceHidrico
            WHERE idOrdenAtencion = @IdOrden
              AND (ISNULL(TRY_CAST(totalIng AS decimal(18,2)), 0) <> 0 OR ISNULL(TRY_CAST(totalElm AS decimal(18,2)), 0) <> 0)
            ORDER BY fecha, sec");

        // 8. Ficha de hospitalización: medicación, alimentación y fluidoterapia indicadas por hoja/día
        static string HorasMarcadas(string alias) => string.Join(" + ",
            Enumerable.Range(1, 24).Select(h => $"CASE WHEN NULLIF(LTRIM(RTRIM({alias}.txt{h})), '') IS NOT NULL THEN 1 ELSE 0 END"));

        resumen.FichaHospitalizacion = await LeerAsync<EpicrisisFichaItemDto>("Ficha de hospitalización", $@"
            SELECT N'Medicación' AS Bloque, ISNULL(b.hoja, 1) AS Hoja, ISNULL(b.dia, 1) AS Dia, b.fecha AS Fecha,
                   LTRIM(RTRIM(b.medicacion)) AS Descripcion,
                   LTRIM(CONCAT(
                       CASE WHEN b.mgkg IS NOT NULL THEN CONCAT(CAST(CAST(b.mgkg AS decimal(18,2)) AS varchar(20)), ' mg/kg  ') ELSE '' END,
                       CASE WHEN b.ml IS NOT NULL THEN CONCAT(CAST(CAST(b.ml AS decimal(18,2)) AS varchar(20)), ' ml') ELSE '' END)) AS Detalle,
                   RTRIM(ISNULL(v.via, '')) AS Via,
                   RTRIM(ISNULL(r.des_ritmo, '')) AS Ritmo,
                   {HorasMarcadas("b")} AS HorasMarcadas,
                   RTRIM(ISNULL(u.user_nombre, '')) AS Responsable
            FROM dbo.hvt_bloque1ficha b
            LEFT JOIN dbo.qvt_via v ON v.id = b.via
            LEFT JOIN dbo.hvt_ritmo r ON r.id = b.ritmo
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(b.medicacion)), '') IS NOT NULL
            UNION ALL
            SELECT N'Alimentación', ISNULL(b.hoja, 1), ISNULL(b.dia, 1), b.fecha,
                   LTRIM(RTRIM(b.alimentacion)),
                   LTRIM(CONCAT(
                       CASE WHEN NULLIF(LTRIM(RTRIM(b.gr)), '') IS NOT NULL THEN CONCAT(LTRIM(RTRIM(b.gr)), '  ') ELSE '' END,
                       CASE WHEN b.cald IS NOT NULL THEN CONCAT(CAST(CAST(b.cald AS decimal(18,2)) AS varchar(20)), ' kcal/día  ') ELSE '' END)),
                   '',
                   RTRIM(ISNULL(r.des_ritmo, '')),
                   {HorasMarcadas("b")},
                   RTRIM(ISNULL(u.user_nombre, ''))
            FROM dbo.hvt_bloque2ficha b
            LEFT JOIN dbo.hvt_ritmo r ON r.id = b.ritmo
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(b.alimentacion)), '') IS NOT NULL
            UNION ALL
            SELECT N'Fluidoterapia', ISNULL(b.hoja, 1), ISNULL(b.dia, 1), b.fecha,
                   LTRIM(RTRIM(b.fluidoterapia)),
                   LTRIM(CONCAT(
                       CASE WHEN b.mldia IS NOT NULL THEN CONCAT(CAST(CAST(b.mldia AS decimal(18,2)) AS varchar(20)), ' ml/día  ') ELSE '' END,
                       CASE WHEN b.mlh IS NOT NULL THEN CONCAT(CAST(CAST(b.mlh AS decimal(18,2)) AS varchar(20)), ' ml/h  ') ELSE '' END,
                       CASE WHEN b.gotas IS NOT NULL THEN CONCAT(CAST(CAST(b.gotas AS decimal(18,2)) AS varchar(20)), ' gotas/min') ELSE '' END)),
                   '',
                   '',
                   {HorasMarcadas("b")},
                   RTRIM(ISNULL(u.user_nombre, ''))
            FROM dbo.hvt_bloque3ficha b
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = b.responsable
            WHERE b.idorden = @IdOrden AND NULLIF(LTRIM(RTRIM(b.fluidoterapia)), '') IS NOT NULL
            ORDER BY Hoja, Bloque, Descripcion");

        // 9. Medicación aplicada en hospitalización y quirófano (registro de aplicaciones)
        resumen.Medicaciones = await LeerAsync<AplicacionClinicaOrdenDto>("Medicación aplicada", @"
            SELECT
                ISNULL(m.modulo, 'HOSPITALIZACION') AS Origen,
                m.id AS IdRegistro,
                ISNULL(RTRIM(m.codigoprod), '') AS CodigoProducto,
                ISNULL(m.proddescripcion, '') AS NombreProducto,
                CAST(ISNULL(m.cantprod, 0) AS decimal(18,4)) AS Cantidad,
                ISNULL(NULLIF(LTRIM(RTRIM(m.med_medida)), ''), 'UNIDAD') AS UnidadMedida,
                ISNULL(m.via, '') AS Via,
                ISNULL(m.indicacionesprod, '') AS Indicaciones,
                COALESCE(NULLIF(LTRIM(RTRIM(m.funcionario)), ''), 'Personal clínico') AS Responsable,
                ISNULL(m.fecha, GETDATE()) AS FechaHora,
                ISNULL(m.hora, '') AS HoraAplicacion
            FROM dbo.hvt_cabMonitoreoMedBC m
            WHERE m.ordenId = @IdOrden
              AND ISNULL(m.estado, 'A') = 'A'
              AND ISNULL(m.grupo, '') <> 'PENDIENTE'
              AND ISNULL(m.cantprod, 0) > 0
            ORDER BY m.fecha, m.hora, m.id");

        // 10. Notas importantes y observaciones por hora del personal
        var notas = await LeerAsync<EpicrisisNotaDto>("Notas importantes", @"
            SELECT i.fecha AS Fecha, ISNULL(i.hora, '') AS Hora,
                   CASE ISNULL(i.tipo, 'I') WHEN 'I' THEN N'Importante' WHEN 'O' THEN N'Observación' WHEN 'N' THEN N'Nota' ELSE i.tipo END AS Tipo,
                   ISNULL(i.observacion, '') AS Texto,
                   RTRIM(ISNULL(u.user_nombre, '')) AS Responsable
            FROM dbo.hvt_importante i
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = i.usuario
            WHERE i.idOrden = @IdOrden AND ISNULL(i.estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(i.observacion)), '') IS NOT NULL");
        notas.AddRange(await LeerAsync<EpicrisisNotaDto>("Observaciones por hora", @"
            SELECT h.hora AS Fecha, ISNULL(CONVERT(varchar(5), h.hora, 108), '') AS Hora,
                   N'Observación horaria' AS Tipo,
                   ISNULL(h.observacion, '') AS Texto,
                   RTRIM(ISNULL(u.user_nombre, '')) AS Responsable
            FROM dbo.hvt_observacioneshoras h
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = h.responsable
            WHERE h.idOrden = @IdOrden AND ISNULL(h.estado, 'A') = 'A'
              AND NULLIF(LTRIM(RTRIM(h.observacion)), '') IS NOT NULL"));
        resumen.Notas = notas.OrderBy(n => n.Fecha ?? DateTime.MaxValue).ThenBy(n => n.Hora).ToList();

        // 11. Exámenes de laboratorio e imagenología (el catálogo de productos es por empresa)
        var idEmpresa = 0;
        try { idEmpresa = await _db.ExecuteScalarAsync<int>(AlcanceEmpresaClinica.Empresa, new { UsuarioEmpresa = _session.IdUser }); }
        catch (Exception ex) { _logger?.LogWarning(ex, "Epicrisis orden {IdOrden}: no se pudo resolver la empresa.", idOrden); }

        resumen.Examenes = await LeerAsync<EpicrisisExamenDto>("Exámenes", @"
            SELECT N'Laboratorio' AS Area, ISNULL(l.labO_fecha, GETDATE()) AS Fecha,
                   COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(LTRIM(RTRIM(l.labO_observaciones)), ''), N'Examen de laboratorio') AS Nombre,
                   ISNULL(l.labO_estado, 'Pendiente') AS Estado,
                   ISNULL(l.labO_observaciones, '') AS Observacion
            FROM dbo.vt_labOrdenes l
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = l.labO_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE l.labO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(l.labO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            UNION ALL
            SELECT N'Imagenología' AS Area, ISNULL(r.rxO_fecha, GETDATE()) AS Fecha,
                   COALESCE(NULLIF(RTRIM(pr.NOMBRE), ''), NULLIF(LTRIM(RTRIM(r.rxO_observaciones)), ''), N'Estudio de imagen') AS Nombre,
                   ISNULL(r.rxO_estado, 'Pendiente') AS Estado,
                   ISNULL(r.rxO_observaciones, '') AS Observacion
            FROM dbo.vt_rxOrdenes r
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO pr ON pr.CODIGO = r.rxO_idProdu AND pr.IDEMPRESA = @IdEmpresa
            WHERE r.rxO_id_orden = @IdOrden
              AND UPPER(LTRIM(RTRIM(ISNULL(r.rxO_estado, '')))) NOT IN ('ANULADO', 'ELIMINADO', 'CANCELADO')
            ORDER BY Fecha", new { IdOrden = idOrden, IdEmpresa = idEmpresa });

        // 12. Cirugías agendadas y protocolo quirúrgico
        resumen.Cirugias = await LeerAsync<EpicrisisCirugiaDto>("Cirugías", @"
            SELECT
                q.fechacirugia AS Fecha,
                ISNULL(q.nomprocedimiento, 'Cirugía') AS Procedimiento,
                RTRIM(ISNULL(q.nommedico, '')) AS Cirujano,
                RTRIM(ISNULL(q.nomanestesiologo, '')) AS Anestesiologo,
                '' AS Hallazgos,
                ISNULL(q.estado, 'A') AS Estado
            FROM dbo.qvt_calendario_cirugias q
            WHERE q.id_orden = @IdOrden
            ORDER BY q.fechacirugia");

        resumen.Protocolos = await LeerAsync<EpicrisisProtocoloDto>("Protocolo quirúrgico", @"
            SELECT p.fecha AS Fecha,
                   ISNULL(p.tipoCirugia, '') AS TipoCirugia,
                   COALESCE(NULLIF(LTRIM(RTRIM(p.procedimientoQuir)), ''), NULLIF(LTRIM(RTRIM(p.principal)), ''), '') AS Procedimiento,
                   ISNULL(p.hallazgos, '') AS Hallazgos,
                   ISNULL(p.complicaciones, '') AS Complicaciones,
                   ISNULL(p.sintesis, '') AS Sintesis,
                   p.duracionMinutos AS DuracionMinutos
            FROM dbo.qvt_Protocolo p
            WHERE p.idOrden = @IdOrden
            ORDER BY p.fecha, p.id");

        // 13. Receta de alta (vt_medicinas)
        resumen.RecetaAlta = await LeerAsync<string>("Receta de alta", @"
            SELECT CONCAT(
                COALESCE(NULLIF(LTRIM(RTRIM(p.NOMBRE)), ''), NULLIF(LTRIM(RTRIM(m.med_otroMedicamento)), ''), 'Medicamento'),
                ' — Cant: ', CAST(CAST(COALESCE(NULLIF(m.med_cantidad1, 0), m.med_cantidad, 0) AS decimal(18,2)) AS varchar(20)),
                CASE WHEN ISNULL(m.med_indicaciones, '') <> '' THEN ' · ' + m.med_indicaciones ELSE '' END
            )
            FROM dbo.vt_medicinas m
            LEFT JOIN VeterinariaFacturacion.dbo.PRODUCTO p ON p.CODIGO = m.med_idProdu AND p.IDEMPRESA = @IdEmpresa
            WHERE m.med_id_orden = @IdOrden
              AND ISNULL(m.med_tipo, 'M') IN ('M', 'I')
            ORDER BY m.sec", new { IdOrden = idOrden, IdEmpresa = idEmpresa });

        // 14. Formulario de alta (cuidados, dieta, medicación y, si aplica, fallecimiento)
        resumen.Alta = (await LeerAsync<EpicrisisAltaDto>("Formulario de alta", @"
            SELECT TOP 1
                a.fecha_ing AS Fecha,
                ISNULL(a.cuidadosgenerales, '') AS CuidadosGenerales,
                ISNULL(a.permitido, '') AS Permitido,
                ISNULL(a.nopermitido, '') AS NoPermitido,
                ISNULL(a.dieta, '') AS Dieta,
                ISNULL(a.medicacion, '') AS Medicacion,
                CAST(ISNULL(a.fallecio, 0) AS bit) AS Fallecio,
                a.fecha_fallecimiento AS FechaFallecimiento,
                ISNULL(a.causa_fallecimiento, '') AS CausaFallecimiento,
                ISNULL(a.observaciones_fallecimiento, '') AS ObservacionesFallecimiento
            FROM dbo.qvt_formulario_alta a
            WHERE a.idOrden = @IdOrden
            ORDER BY a.id DESC")).FirstOrDefault();

        var inicioEstancia = resumen.Ingreso?.FechaIngreso ?? resumen.FechaOrden;

        // 15. Datos guardados de Epicrisis
        EpicrisisDto? ep = null;
        try
        {
            ep = await _db.QueryFirstOrDefaultAsync<EpicrisisDto>(@"
                SELECT Id, IdOrden, Nhcl,
                       ISNULL(ResumenIngreso, '') AS ResumenIngreso, ISNULL(EvolucionHospitalaria, '') AS EvolucionHospitalaria,
                       ISNULL(ProcedimientosRealizados, '') AS ProcedimientosRealizados,
                       ISNULL(TratamientoIntrahospitalario, '') AS TratamientoIntrahospitalario,
                       ISNULL(Complicaciones, '') AS Complicaciones, ISNULL(CondicionEgreso, 'Estable') AS CondicionEgreso,
                       ISNULL(IndicacionesAlta, '') AS IndicacionesAlta, ISNULL(RecomendacionesDieta, '') AS RecomendacionesDieta,
                       ProximoControl, ISNULL(MedicoResponsable, '') AS MedicoResponsable, FechaEgreso,
                       ISNULL(ObservacionesAdicionales, '') AS ObservacionesAdicionales
                FROM dbo.vt_epicrisis WHERE IdOrden = @IdOrden", p);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Epicrisis orden {IdOrden}: no se pudo leer la epicrisis guardada.", idOrden);
            resumen.Advertencias.Add("Epicrisis guardada");
        }

        resumen.Registrado = ConstruirRegistrado(resumen);
        if (ep is null)
        {
            var alta = resumen.Alta;
            ep = new EpicrisisDto
            {
                IdOrden = idOrden,
                Nhcl = nhclReal,
                CondicionEgreso = alta?.Fallecio == true ? "Fallecido" : "Estable",
                MedicoResponsable = string.IsNullOrWhiteSpace(resumen.MedicoTratante) ? _session.NombreUsuario : resumen.MedicoTratante,
                // Sin formulario de alta el paciente sigue hospitalizado: no se propone fecha de egreso,
                // porque guardarla lo movería a la lista de egresados.
                FechaEgreso = alta?.Fallecio == true ? alta.FechaFallecimiento ?? alta.Fecha : alta?.Fecha
            };
        }
        resumen.Epicrisis = ep;
        if (resumen.Epicrisis.IdOrden <= 0) resumen.Epicrisis.IdOrden = idOrden;
        if (resumen.Epicrisis.Nhcl <= 0) resumen.Epicrisis.Nhcl = nhclReal;

        var finEstancia = resumen.Epicrisis.FechaEgreso ?? resumen.Alta?.Fecha ?? DateTime.Now;
        if (inicioEstancia is DateTime inicio && finEstancia >= inicio)
            resumen.DiasEstancia = Math.Max(1, (int)Math.Ceiling((finEstancia.Date - inicio.Date).TotalDays) + 1);

        return resumen;
    }

    /// <summary>
    /// Agrupa por campo de la epicrisis lo que ya registraron los demás módulos (ficha médica, evoluciones,
    /// ficha de hospitalización, quirófano, exámenes y alta). Se recalcula en cada lectura y es de solo
    /// lectura: corregirlo corresponde al módulo de origen.
    /// </summary>
    private static EpicrisisRegistradoDto ConstruirRegistrado(EpicrisisResumenCompletoDto r)
    {
        var reg = new EpicrisisRegistradoDto();

        static void Agregar(List<EpicrisisDatoRegistradoDto> lista, string fuente, string? texto)
        {
            texto = texto?.Trim();
            if (string.IsNullOrWhiteSpace(texto)) return;
            if (lista.Any(x => x.Fuente == fuente && string.Equals(x.Texto, texto, StringComparison.OrdinalIgnoreCase))) return;
            lista.Add(new EpicrisisDatoRegistradoDto { Fuente = fuente, Texto = texto });
        }
        static string Unir(params string?[] partes) =>
            string.Join(" · ", partes.Select(x => x?.Trim()).Where(x => !string.IsNullOrWhiteSpace(x)));
        static string Fecha(DateTime? f) => f is not DateTime d ? string.Empty
            : d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy") : d.ToString("dd/MM/yyyy HH:mm");
        static string Hojas(IEnumerable<int> hojas)
        {
            var lista = hojas.Distinct().Order().ToList();
            return lista.Count == 1 ? $"hoja {lista[0]}" : $"hojas {string.Join(", ", lista)}";
        }

        // Ingreso: ficha médica, diagnósticos e indicaciones de ingreso
        if (r.Anamnesis is { } a)
        {
            Agregar(reg.ResumenIngreso, "Motivo de consulta", a.Motivo);
            Agregar(reg.ResumenIngreso, "Anamnesis", a.Anamnesis);
            Agregar(reg.ResumenIngreso, "Examen objetivo", a.Objetivo);
            Agregar(reg.ResumenIngreso, "Análisis", a.Analisis);
            Agregar(reg.ResumenIngreso, "Plan", a.Plan);
            Agregar(reg.ResumenIngreso, "Constantes de ingreso", Unir(
                a.Peso > 0 ? $"Peso {a.Peso:0.##} kg" : null,
                a.Temperatura > 0 ? $"T° {a.Temperatura:0.#} °C" : null,
                a.FrecuenciaCardiaca > 0 ? $"FC {a.FrecuenciaCardiaca} lpm" : null,
                a.FrecuenciaRespiratoria > 0 ? $"FR {a.FrecuenciaRespiratoria} rpm" : null,
                string.IsNullOrWhiteSpace(a.Pronostico) ? null : $"Pronóstico {a.Pronostico}"));
        }
        foreach (var d in r.Diagnosticos)
            Agregar(reg.ResumenIngreso, $"Diagnóstico {d.Tipo.ToLowerInvariant()}", Unir(d.Codigo, d.Descripcion));
        Agregar(reg.ResumenIngreso, "Indicaciones de ingreso", r.Ingreso?.Indicaciones);

        // Evolución: evoluciones médicas y notas marcadas como importantes
        foreach (var e in r.Evoluciones)
            Agregar(reg.EvolucionHospitalaria, Unir("Evolución", Fecha(e.Fecha), e.Medico), e.Descripcion);
        foreach (var n in r.Notas.Where(n => n.Tipo == "Importante"))
            Agregar(reg.EvolucionHospitalaria, Unir("Nota importante", Fecha(n.Fecha), n.Hora, n.Responsable), n.Texto);

        // Procedimientos: protocolo quirúrgico, cirugías agendadas y exámenes
        foreach (var pq in r.Protocolos)
            Agregar(reg.ProcedimientosRealizados, Unir("Protocolo quirúrgico", Fecha(pq.Fecha)),
                Unir(pq.TipoCirugia, pq.Procedimiento, pq.DuracionMinutos is int min ? $"{min} min" : null));
        foreach (var c in r.Cirugias)
            Agregar(reg.ProcedimientosRealizados, Unir("Cirugía", Fecha(c.Fecha)),
                Unir(c.Procedimiento, string.IsNullOrWhiteSpace(c.Cirujano) ? null : $"Cirujano: {c.Cirujano}",
                    string.IsNullOrWhiteSpace(c.Anestesiologo) ? null : $"Anestesiólogo: {c.Anestesiologo}"));
        foreach (var ex in r.Examenes)
            Agregar(reg.ProcedimientosRealizados, Unir(ex.Area, Fecha(ex.Fecha)), Unir(ex.Nombre, ex.Estado));

        // Tratamiento: ficha de hospitalización (agrupada por indicación) y medicación aplicada
        foreach (var g in r.FichaHospitalizacion.Where(f => f.Bloque is "Medicación" or "Fluidoterapia")
                     .GroupBy(f => (f.Bloque, Texto: Unir(f.Descripcion, f.Detalle, f.Via, f.Ritmo))))
            Agregar(reg.TratamientoIntrahospitalario, $"{g.Key.Bloque} · ficha {Hojas(g.Select(f => f.Hoja))}", g.Key.Texto);
        Agregar(reg.TratamientoIntrahospitalario, "Fluidoterapia de ingreso", r.Ingreso?.HidratacionFluidoterapia);
        foreach (var g in r.Medicaciones.GroupBy(m => (Nombre: m.NombreProducto.Trim(), Unidad: m.UnidadMedida.Trim())))
            Agregar(reg.TratamientoIntrahospitalario, "Aplicado",
                $"{g.Key.Nombre} — {g.Sum(m => m.Cantidad):0.##} {g.Key.Unidad} en {g.Count()} aplicación(es)");

        // Complicaciones registradas en quirófano
        foreach (var pq in r.Protocolos)
            Agregar(reg.Complicaciones, Unir("Protocolo quirúrgico", Fecha(pq.Fecha)), pq.Complicaciones);

        // Alta: formulario de alta y receta
        if (r.Alta is { } alta)
        {
            if (alta.Fallecio)
                Agregar(reg.IndicacionesAlta, "Fallecimiento", Unir(Fecha(alta.FechaFallecimiento), alta.CausaFallecimiento, alta.ObservacionesFallecimiento));
            Agregar(reg.IndicacionesAlta, "Cuidados generales", alta.CuidadosGenerales);
            Agregar(reg.IndicacionesAlta, "Permitido", alta.Permitido);
            Agregar(reg.IndicacionesAlta, "No permitido", alta.NoPermitido);
            Agregar(reg.IndicacionesAlta, "Medicación al alta", alta.Medicacion);
            Agregar(reg.RecomendacionesDieta, "Formulario de alta", alta.Dieta);
        }
        foreach (var receta in r.RecetaAlta)
            Agregar(reg.IndicacionesAlta, "Receta", receta);

        // Dieta: ingreso y alimentación de la ficha
        Agregar(reg.RecomendacionesDieta, "Dieta de ingreso", r.Ingreso?.DietaCuidados);
        foreach (var g in r.FichaHospitalizacion.Where(f => f.Bloque == "Alimentación")
                     .GroupBy(f => Unir(f.Descripcion, f.Detalle, f.Ritmo)))
            Agregar(reg.RecomendacionesDieta, $"Alimentación · ficha {Hojas(g.Select(f => f.Hoja))}", g.Key);

        return reg;
    }

    public async Task<bool> GuardarEpicrisisAsync(EpicrisisDto dto, int idUsuario)
    {
        if (dto.IdOrden <= 0) return false;
        await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, dto.IdOrden);

        const string sql = @"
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
                );";

        await _db.ExecuteAsync(sql, new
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
        return true;
    }
}
