using System.Text.RegularExpressions;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using HosvetKardex.Web.Services;
using Microsoft.Data.SqlClient;

namespace HosvetKardex.Web.Data;

public interface ISqlDataService
{
    string GetConnectionString();
    Task<SqlConnection> OpenConnectionAsync();
    Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameters = null);
    Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameters = null);
    Task<T?> ExecuteScalarAsync<T>(string sql, object? parameters = null);
    Task<int> ExecuteAsync(string sql, object? parameters = null);
    Task<int> ExecuteBatchAsync(IEnumerable<(string Sql, object? Parameters)> commands);
    Task<DataTable> GetDataTableAsync(string sql, params SqlParameter[] parameters);
    Task<int> RegistrarBitacoraAsync(string detalle, int idUser, string ip = "127.0.0.1", string hostname = "BlazorClient", int? idLocalidad = null);
    string HashPasswordSha1(string plainText);
    (int Anios, int Meses) CalcularEdad(DateTime? fechaNacimiento);
    bool ValidarCedulaRuc(string identificacion);
}

public class SqlDataService : ISqlDataService
{
    private readonly string _connectionString;
    private readonly ILogger<SqlDataService> _logger;
    private readonly IServiceProvider _services;
    private static DateTime _circuitOpenUntil = DateTime.MinValue;

    public SqlDataService(IConfiguration configuration, ILogger<SqlDataService> logger, IServiceProvider services)
    {
        var rawConn = configuration.GetConnectionString("VeterinariaConnection")
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión 'VeterinariaConnection'.");

        var builder = new SqlConnectionStringBuilder(rawConn)
        {
            ConnectTimeout = 15,
            ConnectRetryCount = 3,
            ConnectRetryInterval = 2
        };
        _connectionString = builder.ConnectionString;
        _logger = logger;
        _services = services;
    }

    public string GetConnectionString() { ExigirProduccion(); return _connectionString; }
    private void ExigirProduccion() => _services.GetRequiredService<DemoAislamiento>().ExigirCircuitoProduccion();


    private static volatile bool _schemaVerified = false;
    private static readonly SemaphoreSlim _schemaLock = new(1, 1);

    private async Task EnsureSchemaCompatibilityAsync(SqlConnection connection)
    {
        if (_schemaVerified) return;
        await _schemaLock.WaitAsync();
        try
        {
            if (_schemaVerified) return;
            try
            {
                await FoliosEmpresaSchema.AsegurarAsync(connection);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso de compatibilidad de esquema FoliosEmpresa (folios duplicados pendientes de depurar).");
            }
            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = @"
                    IF OBJECT_ID(N'dbo.EMPRESA', N'U') IS NOT NULL
                       AND COL_LENGTH(N'dbo.EMPRESA', N'LogoDocumentos') IS NULL
                        ALTER TABLE dbo.EMPRESA ADD LogoDocumentos varbinary(max) NULL;
                    -- Catálogos clínicos: NULL identifica opciones generales; las personalizadas
                    -- quedan asociadas a la empresa que las crea, sin reasignar datos históricos.
                    IF OBJECT_ID(N'dbo.hvt_condicion', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.hvt_condicion', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.hvt_condicion ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.hvt_ritmo', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.hvt_ritmo', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.hvt_ritmo ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.qvt_via', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.qvt_via', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.qvt_via ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.vt_obtension', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.vt_obtension', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.vt_obtension ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.vt_nombres_cientificos', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.vt_nombres_cientificos', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.vt_nombres_cientificos ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.vt_motivomuerte', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.vt_motivomuerte', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.vt_motivomuerte ADD idEmpresa INT NULL;
                    IF OBJECT_ID(N'dbo.vt_color', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.vt_color', N'idEmpresa') IS NULL
                        ALTER TABLE dbo.vt_color ADD idEmpresa INT NULL;

                    IF OBJECT_ID(N'dbo.vt_certificadosClinicos', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.vt_certificadosClinicos (
                            IdEmpresa int NOT NULL,
                            IdUsuario int NOT NULL,
                            Ambito nvarchar(128) NOT NULL,
                            IdArchivo uniqueidentifier NULL,
                            ClaveCifrada varbinary(max) NULL,
                            CONSTRAINT PK_vt_certificadosClinicos PRIMARY KEY (IdEmpresa, IdUsuario, Ambito),
                            CONSTRAINT CK_vt_certificadosClinicos_ArchivoClave CHECK (
                                (IdArchivo IS NULL AND ClaveCifrada IS NULL)
                                OR (IdArchivo IS NOT NULL AND ClaveCifrada IS NOT NULL)
                            )
                        );
                    END;

                    IF OBJECT_ID(N'dbo.vt_vitacora', N'U') IS NOT NULL
                       AND COL_LENGTH(N'dbo.vt_vitacora', N'idLocalidad') IS NULL
                        ALTER TABLE dbo.vt_vitacora ADD idLocalidad INT NULL;

                    IF COL_LENGTH(N'dbo.vt_ordenAtencion', N'ordenaten_factura') IS NULL
                        ALTER TABLE dbo.vt_ordenAtencion ADD ordenaten_factura char(1) NULL;
                    IF COL_LENGTH(N'dbo.vt_ordenAtencion', N'ordenaten_numfacBC') IS NULL
                        ALTER TABLE dbo.vt_ordenAtencion ADD ordenaten_numfacBC varchar(50) NULL;

                    IF OBJECT_ID(N'dbo.vt_archivoSeguimientoClinico', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.vt_archivoSeguimientoClinico (
                            Id int IDENTITY PRIMARY KEY, IdEmpresa int NOT NULL, Nhcl int NOT NULL,
                            IdOrden int NOT NULL, IdCirugia int NULL, IdEvolucion int NULL, IdUsuario int NOT NULL,
                            Origen nvarchar(24) NOT NULL, Seguimiento nvarchar(120) NULL,
                            Estado nvarchar(20) NULL, Momento nvarchar(12) NULL,
                            Observacion nvarchar(500) NOT NULL, Nombre nvarchar(255) NOT NULL,
                            Mime varchar(80) NOT NULL, Contenido varbinary(max) NOT NULL,
                            FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME()
                        );
                        CREATE INDEX IX_archivoSeguimientoClinico_Historia
                            ON dbo.vt_archivoSeguimientoClinico(IdEmpresa, Nhcl, FechaUtc DESC);
                    END;
                    IF OBJECT_ID(N'dbo.vt_salidaClinicaLote', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.vt_salidaClinicaLote (
                            Origen char(3) NOT NULL, IdRegistro int NOT NULL, IdLote bigint NOT NULL,
                            IdOrden int NOT NULL, IdLocalidad int NOT NULL, IdEmpresa int NOT NULL,
                            CodigoProducto int NOT NULL, Cantidad decimal(18,4) NOT NULL,
                            Devuelto decimal(18,4) NOT NULL DEFAULT 0,
                            PRIMARY KEY (Origen, IdRegistro, IdLote),
                            CHECK (Devuelto >= 0 AND Devuelto <= Cantidad)
                        );
                        CREATE INDEX IX_vt_salidaClinicaLote_Orden ON dbo.vt_salidaClinicaLote (IdOrden);
                    END;
                    IF COL_LENGTH('dbo.vt_salidaClinicaLote', 'Merma') IS NULL
                        ALTER TABLE dbo.vt_salidaClinicaLote ADD Merma decimal(18,4) NOT NULL DEFAULT 0;
                    IF OBJECT_ID(N'dbo.hvt_ficha_hospitalizacion_detalle', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.hvt_ficha_hospitalizacion_detalle (
                            idorden int NOT NULL, nhcl int NOT NULL, hoja int NOT NULL, datos nvarchar(max) NOT NULL,
                            PRIMARY KEY (idorden, nhcl, hoja), CHECK (ISJSON(datos) = 1)
                        );
                    END;
                    IF COL_LENGTH('dbo.qvt_productosUtilizados', 'claveConsumoFicha') IS NULL
                        ALTER TABLE dbo.qvt_productosUtilizados ADD claveConsumoFicha varchar(100) NULL;
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.qvt_productosUtilizados')
                                   AND name = 'UX_qvt_productosUtilizados_ConsumoFicha')
                        EXEC(N'CREATE UNIQUE INDEX UX_qvt_productosUtilizados_ConsumoFicha
                            ON dbo.qvt_productosUtilizados (ordenId, claveConsumoFicha) WHERE claveConsumoFicha IS NOT NULL');
                    IF OBJECT_ID(N'dbo.hvt_ficha_consumo', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.hvt_ficha_consumo (
                            IdOrden int NOT NULL, Nhcl int NOT NULL, Hoja int NOT NULL,
                            Aplicacion nvarchar(140) NOT NULL, Origen char(3) NOT NULL, IdRegistro int NOT NULL,
                            Cantidad decimal(18,4) NOT NULL CHECK (Cantidad > 0), SalidaPropia bit NOT NULL,
                            PRIMARY KEY (IdOrden, Nhcl, Hoja, Aplicacion, Origen, IdRegistro)
                        );
                        CREATE INDEX IX_hvt_ficha_consumo_Salida
                            ON dbo.hvt_ficha_consumo (Origen, IdRegistro) INCLUDE (Cantidad);
                    END;
                    IF OBJECT_ID(N'dbo.vt_proformaCargosManuales', N'U') IS NULL
                    BEGIN
                        CREATE TABLE dbo.vt_proformaCargosManuales (
                            IdRegistro int IDENTITY(1,1) PRIMARY KEY,
                            IdOrden int NOT NULL,
                            OrigenModulo varchar(20) NOT NULL,
                            CodigoItemBc nvarchar(50) NOT NULL,
                            DescripcionItem nvarchar(1000) NOT NULL,
                            Cantidad decimal(18,4) NOT NULL CHECK (Cantidad > 0),
                            PrecioUnitario decimal(18,4) NOT NULL CHECK (PrecioUnitario >= 0),
                            IdUsuario int NOT NULL,
                            FechaCargo datetime2 NOT NULL DEFAULT (SYSDATETIME())
                        );
                        CREATE INDEX IX_vt_proformaCargosManuales_Orden
                            ON dbo.vt_proformaCargosManuales (IdOrden, IdRegistro);
                    END;
                    IF EXISTS (
                        SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS 
                        WHERE TABLE_NAME = 'qvt_productosUtilizados' 
                          AND COLUMN_NAME = 'codigoprod' 
                          AND DATA_TYPE = 'int'
                    )
                    BEGIN
                        ALTER TABLE qvt_productosUtilizados ALTER COLUMN codigoprod varchar(50) NULL;
                    END;
                    IF EXISTS (
                        SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS 
                        WHERE TABLE_NAME = 'qvt_productosUtilizados' 
                          AND COLUMN_NAME = 'cantprod' 
                          AND DATA_TYPE = 'int'
                    )
                    BEGIN
                        ALTER TABLE qvt_productosUtilizados ALTER COLUMN cantprod decimal(18,2) NULL;
                    END;

                    IF OBJECT_ID(N'dbo.vt_autorizaciones', N'U') IS NOT NULL
                    BEGIN
                        IF COL_LENGTH(N'dbo.vt_autorizaciones', N'autorizacion_archivo_url') IS NULL
                            ALTER TABLE dbo.vt_autorizaciones
                                ADD autorizacion_archivo_url nvarchar(1000) NULL;

                        IF COL_LENGTH(N'dbo.vt_autorizaciones', N'autorizacion_archivo_nombre') IS NULL
                            ALTER TABLE dbo.vt_autorizaciones
                                ADD autorizacion_archivo_nombre nvarchar(260) NULL;

                        IF NOT EXISTS (
                            SELECT 1 FROM sys.indexes
                            WHERE object_id = OBJECT_ID(N'dbo.vt_autorizaciones')
                              AND name = N'IX_vt_autorizaciones_nhcl_fecha')
                            CREATE INDEX IX_vt_autorizaciones_nhcl_fecha
                                ON dbo.vt_autorizaciones (autorizacion_nhcl, autorizacion_fecha DESC);
                    END;

                    DECLARE @CatalogosEmpresa nvarchar(max);
                    SELECT @CatalogosEmpresa = STRING_AGG(
                        CAST(N'ALTER TABLE dbo.' + QUOTENAME(t.name) + N' ADD idEmpresa int NULL;' AS nvarchar(max)), N' ')
                    FROM sys.tables t
                    WHERE t.schema_id = SCHEMA_ID(N'dbo')
                      AND t.name IN (N'vt_especie', N'vt_razas', N'vt_clase', N'vt_ingreso', N'vt_especialidades',
                                     N'vt_cie10', N'vt_grupos_diagnosticos', N'vt_pruebas_laboratorio', N'vt_grupos_laboratorio')
                      AND COL_LENGTH(N'dbo.' + t.name, N'idEmpresa') IS NULL;
                    IF @CatalogosEmpresa IS NOT NULL EXEC sys.sp_executesql @CatalogosEmpresa;

                    IF OBJECT_ID(N'dbo.vt_formatos', N'U') IS NOT NULL
                    BEGIN
                        IF COL_LENGTH(N'dbo.vt_formatos', N'form_es_sistema') IS NULL
                            ALTER TABLE dbo.vt_formatos
                                ADD form_es_sistema bit NULL;
                        IF COL_LENGTH(N'dbo.vt_formatos', N'idEmpresa') IS NULL
                            ALTER TABLE dbo.vt_formatos ADD idEmpresa int NULL;
                        IF COL_LENGTH(N'dbo.vt_formatos', N'form_idOrigen') IS NULL
                            ALTER TABLE dbo.vt_formatos ADD form_idOrigen int NULL;
                        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_formatos')
                            AND name = N'UX_vt_formatos_empresa_origen')
                            EXEC(N'CREATE UNIQUE INDEX UX_vt_formatos_empresa_origen
                                ON dbo.vt_formatos(idEmpresa, form_idOrigen) WHERE form_idOrigen IS NOT NULL');

                        UPDATE dbo.vt_formatos
                        SET form_es_sistema = CASE WHEN form_id <= 8 THEN 1 ELSE 0 END
                        WHERE form_es_sistema IS NULL;
                    END;

                    IF OBJECT_ID(N'dbo.vt_ordenAtencion', N'U') IS NOT NULL
                       AND COL_LENGTH(N'dbo.vt_ordenAtencion', N'ordenAten_tipoConsulta') IS NULL
                    BEGIN
                        ALTER TABLE dbo.vt_ordenAtencion
                            ADD ordenAten_tipoConsulta INT NULL;
                    END;

                    IF EXISTS (
                        SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                        WHERE TABLE_NAME = 'vt_fichamedica'
                          AND COLUMN_NAME = 'med_tipoconsulta'
                          AND CHARACTER_MAXIMUM_LENGTH IS NOT NULL
                          AND CHARACTER_MAXIMUM_LENGTH < 150
                    )
                    BEGIN
                        ALTER TABLE dbo.vt_fichamedica ALTER COLUMN med_tipoconsulta varchar(150) NULL;
                    END;

                    IF OBJECT_ID(N'dbo.vt_fichamedica', N'U') IS NOT NULL
                       AND COL_LENGTH(N'dbo.vt_fichamedica', N'med_requiereHospitalizacion') IS NULL
                    BEGIN
                        ALTER TABLE dbo.vt_fichamedica
                            ADD med_requiereHospitalizacion bit NOT NULL CONSTRAINT DF_vt_fichamedica_req_hosp DEFAULT (0);
                    END;";
                await cmd.ExecuteNonQueryAsync();
                _schemaVerified = true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso de compatibilidad de esquema qvt_productosUtilizados.");
                _schemaVerified = true;
            }
        }
        finally
        {
            _schemaLock.Release();
        }
    }
    public async Task<SqlConnection> OpenConnectionAsync()
    {
        ExigirProduccion();
        if (DateTime.UtcNow < _circuitOpenUntil)
        {
            throw new InvalidOperationException("Circuit breaker activo: SQL Server remoto no alcanzable.");
        }

        SessionStateService? session = null;
        try { session = _services.GetService<SessionStateService>(); }
        catch (ObjectDisposedException) { }
        var esSuperadministrador = session?.EsSuperadministrador == true;
        var usuario = session?.IdUser ?? 0;
        var localidad = session?.Localidad ?? 0;
        var connection = new SqlConnection(esSuperadministrador
            ? new SqlConnectionStringBuilder(_connectionString) { ApplicationName = "ForVets.Superadmin" }.ConnectionString
            : _connectionString);
        try
        {
            await connection.OpenAsync();
            if (esSuperadministrador)
                await connection.ExecuteAsync("""
                    EXEC sys.sp_set_session_context @key=N'ForVets.Superadmin', @value=@Usuario;
                    EXEC sys.sp_set_session_context @key=N'ForVets.Localidad', @value=@Localidad;
                    """, new { Usuario = usuario, Localidad = localidad }, commandTimeout: 15);
            await EnsureSchemaCompatibilityAsync(connection);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            _circuitOpenUntil = DateTime.UtcNow.AddSeconds(5);
            throw;
        }
    }

    private static bool EsErrorTransporteTransitorio(SqlException ex) =>
        ex.Number is -1 or 19 or 64 or 233 or 10053 or 10054
        || ex.Message.Contains("Physical connection is not usable", StringComparison.OrdinalIgnoreCase);

    // Si la conexión se corta no se sabe si el servidor alcanzó a confirmar, así que solo se repiten las lecturas.
    // Llenar tablas temporales o variables de tabla (#x, @x) no cuenta como escritura.
    private static readonly Regex SqlEscribe = new(
        @"\b(UPDATE|DELETE|MERGE|EXEC|EXECUTE|TRUNCATE|ALTER|CREATE|DROP)\b|\bINSERT\s+(?!INTO\b)[^@#\s]|\bINTO\s+[^@#\s]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private async Task<T> ExecuteWithDeadlockRetryAsync<T>(Func<Task<T>> operation, string? sqlLectura = null)
    {
        const int maxRetriesDeadlock = 3;
        const int maxRetriesTransporte = 2;
        int transportAttempts = 0;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (SqlException ex) when (ex.Number == 1205 && attempt < maxRetriesDeadlock)
            {
                int delayMs = (attempt + 1) * 75 + Random.Shared.Next(15, 60);
                _logger.LogWarning(ex, "Deadlock SQL (1205) detectado; reintentando operación ({Attempt}/{MaxRetries}) en {DelayMs} ms.", attempt + 1, maxRetriesDeadlock, delayMs);
                await Task.Delay(delayMs);
            }
            catch (SqlException ex) when (sqlLectura is not null && transportAttempts < maxRetriesTransporte && EsErrorTransporteTransitorio(ex) && !SqlEscribe.IsMatch(sqlLectura))
            {
                transportAttempts++;
                _logger.LogWarning(ex, "Error transitorio de transporte SQL ({Number}); limpiando pool y reintentando lectura ({Attempt}/{MaxRetries}).", ex.Number, transportAttempts, maxRetriesTransporte);
                try
                {
                    using var tempConn = new SqlConnection(_connectionString);
                    SqlConnection.ClearPool(tempConn);
                }
                catch { }
                await Task.Delay(150);
            }
        }
    }

    public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        return await ExecuteWithDeadlockRetryAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync();
            return await connection.QueryAsync<T>(sql, parameters, commandTimeout: 30);
        }, sqlLectura: sql);
    }

    public async Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameters = null)
    {
        return await ExecuteWithDeadlockRetryAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync();
            return await connection.QueryFirstOrDefaultAsync<T>(sql, parameters, commandTimeout: 30);
        }, sqlLectura: sql);
    }

    public async Task<T?> ExecuteScalarAsync<T>(string sql, object? parameters = null)
    {
        return await ExecuteWithDeadlockRetryAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync();
            return await connection.ExecuteScalarAsync<T>(sql, parameters, commandTimeout: 30);
        });
    }

    public async Task<int> ExecuteAsync(string sql, object? parameters = null)
    {
        try
        {
            return await ExecuteWithDeadlockRetryAsync(async () =>
            {
                await using var connection = await OpenConnectionAsync();
                return await connection.ExecuteAsync(sql, parameters, commandTimeout: 30);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ejecutando comando en SQL Server.");
            throw;
        }
    }

    public async Task<int> ExecuteBatchAsync(IEnumerable<(string Sql, object? Parameters)> commands)
    {
        try
        {
            return await ExecuteWithDeadlockRetryAsync(async () =>
            {
                await using var connection = await OpenConnectionAsync();
                await using var transaction = await connection.BeginTransactionAsync();
                int total = 0;
                try
                {
                    foreach (var (sql, parameters) in commands)
                    {
                        total += await connection.ExecuteAsync(sql, parameters, transaction, commandTimeout: 30);
                    }
                    await transaction.CommitAsync();
                    return total;
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ejecutando lote transaccional en SQL Server.");
            throw;
        }
    }

    public async Task<DataTable> GetDataTableAsync(string sql, params SqlParameter[] parameters)
    {
        return await ExecuteWithDeadlockRetryAsync(async () =>
        {
            var dt = new DataTable();
            await using var connection = await OpenConnectionAsync();
            await using var cmd = new SqlCommand(sql, connection) { CommandTimeout = 15 };
            if (parameters is { Length: > 0 })
            {
                // Copias: un parámetro no puede pertenecer a dos comandos y aquí puede haber reintento.
                cmd.Parameters.AddRange(parameters.Select(p => (SqlParameter)((ICloneable)p).Clone()).ToArray());
            }
            await using var reader = await cmd.ExecuteReaderAsync();
            dt.Load(reader);
            return dt;
        }, sqlLectura: sql);
    }

    public async Task<int> RegistrarBitacoraAsync(string detalle, int idUser, string ip = "127.0.0.1", string hostname = "BlazorClient", int? idLocalidad = null)
    {
        // La sesión usa este servicio para restaurarse, por eso se resuelve al registrar.
        if (idLocalidad is null && idUser > 0)
        {
            var session = _services.GetRequiredService<SessionStateService>();
            if (session.IsAuthenticated && session.IdUser == idUser)
                idLocalidad = session.Localidad;
        }

        const string sql = @"
            INSERT INTO dbo.vt_vitacora (vit_detalle, vit_idUser, vit_idFechaMod, ip, hostname, idEmpresa, idLocalidad)
            SELECT @Detalle, @IdUser, @FechaMod, @Ip, @Hostname, COALESCE(l.idEmpresa, u.idEmpresa), l.loc_id
            FROM (VALUES (@IdUser)) actor(Id)
            LEFT JOIN dbo.vt_usuarios u ON u.user_numero = actor.Id
            LEFT JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero = u.user_tipouser_numero
            LEFT JOIN dbo.vt_localidades l ON l.loc_id = @IdLocalidad
                AND (l.idEmpresa = u.idEmpresa OR r.tipuser_es_superadmin = 1)";

        return await ExecuteAsync(sql, new
        {
            Detalle = detalle,
            IdUser = idUser,
            FechaMod = DateTime.Now,
            Ip = ip,
            Hostname = hostname,
            IdLocalidad = idLocalidad
        });
    }

    public string HashPasswordSha1(string plainText)
    {
        if (string.IsNullOrWhiteSpace(plainText)) return string.Empty;
        var bytes = Encoding.UTF8.GetBytes(plainText.Trim());
        var hash = SHA1.HashData(bytes);
        return Convert.ToHexString(hash);
    }

    public (int Anios, int Meses) CalcularEdad(DateTime? fechaNacimiento)
    {
        if (!fechaNacimiento.HasValue) return (0, 0);
        var nac = fechaNacimiento.Value;
        var hoy = DateTime.Today;
        int anios = hoy.Year - nac.Year;
        int meses = hoy.Month - nac.Month;
        if (hoy.Day < nac.Day)
        {
            meses--;
        }
        if (meses < 0)
        {
            anios--;
            meses += 12;
        }
        return (Math.Max(0, anios), Math.Max(0, meses));
    }

    public bool ValidarCedulaRuc(string identificacion)
    {
        if (string.IsNullOrWhiteSpace(identificacion)) return false;
        string tipo = identificacion.Trim().Length == 13 ? "RUC" : "CEDULA";
        return EcuadorDocumentoValidador.Validar(tipo, identificacion).EsValido;
    }
}
