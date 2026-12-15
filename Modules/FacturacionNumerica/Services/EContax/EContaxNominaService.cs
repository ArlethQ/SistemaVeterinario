using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Models.EContax;

namespace Simetric.Services.EContax;

public sealed class EContaxNominaService
{
    public const decimal PorcentajeIessPersonal = 0.0945m;
    public const decimal PorcentajeIessPatronal = 0.1115m;
    public const decimal PorcentajeFondoReserva = 0.0833m;

    private static readonly SemaphoreSlim SchemaGate = new(1, 1);
    private static volatile bool _schemaEnsured;

    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly EContaxContabilidadService _contabilidad;

    public EContaxNominaService(
        IDbContextFactory<AppDbContext> dbFactory,
        EContaxContabilidadService contabilidad)
    {
        _dbFactory = dbFactory;
        _contabilidad = contabilidad;
    }

    private async Task<SqlConnection> OpenConnectionAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var connStr = db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("No se encontró la cadena de conexión para Nómina.");
        var conn = new SqlConnection(connStr);
        await conn.OpenAsync();
        return conn;
    }

    public async Task EnsureSchemaAsync()
    {
        if (_schemaEnsured) return;
        await SchemaGate.WaitAsync();
        try
        {
            if (_schemaEnsured) return;
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteAsync("""
IF OBJECT_ID(N'[dbo].[ECONTAX_NOMINA_EMPLEADO]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_NOMINA_EMPLEADO] (
        [IdEmpleado] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [IdSucursal] INT NULL,
        [Identificacion] NVARCHAR(20) NOT NULL,
        [Nombres] NVARCHAR(120) NOT NULL,
        [Apellidos] NVARCHAR(120) NOT NULL,
        [Cargo] NVARCHAR(120) NOT NULL,
        [Departamento] NVARCHAR(120) NULL,
        [Correo] NVARCHAR(160) NULL,
        [Telefono] NVARCHAR(40) NULL,
        [FechaIngreso] DATE NOT NULL,
        [FechaSalida] DATE NULL,
        [TipoContrato] NVARCHAR(40) NOT NULL DEFAULT('INDEFINIDO'),
        [SueldoBase] DECIMAL(18,2) NOT NULL DEFAULT(470),
        [AfiliadoIess] BIT NOT NULL DEFAULT(1),
        [MensualizaDecimoTercero] BIT NOT NULL DEFAULT(1),
        [MensualizaDecimoCuarto] BIT NOT NULL DEFAULT(1),
        [AplicaFondoReserva] BIT NOT NULL DEFAULT(0),
        [MensualizaFondoReserva] BIT NOT NULL DEFAULT(1),
        [Banco] NVARCHAR(100) NULL,
        [NumeroCuenta] NVARCHAR(50) NULL,
        [Activo] BIT NOT NULL DEFAULT(1),
        [FechaCreacion] DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME())
    );
    CREATE INDEX [IX_ECONTAX_NOMINA_EMPLEADO_EMP] ON [dbo].[ECONTAX_NOMINA_EMPLEADO] ([IdEmpresa], [Activo]);
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_NOMINA_RUBRO]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_NOMINA_RUBRO] (
        [IdRubro] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [Codigo] NVARCHAR(30) NOT NULL,
        [Nombre] NVARCHAR(140) NOT NULL,
        [Tipo] NVARCHAR(20) NOT NULL DEFAULT('INGRESO'),
        [AportaIess] BIT NOT NULL DEFAULT(0),
        [EsFijo] BIT NOT NULL DEFAULT(0),
        [ValorDefault] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [Activo] BIT NOT NULL DEFAULT(1)
    );
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_NOMINA_ANTICIPO]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_NOMINA_ANTICIPO] (
        [IdAnticipo] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [IdEmpleado] INT NOT NULL,
        [Fecha] DATE NOT NULL,
        [Monto] DECIMAL(18,2) NOT NULL,
        [SaldoPendiente] DECIMAL(18,2) NOT NULL,
        [NumeroCuotas] INT NOT NULL DEFAULT(1),
        [ValorCuota] DECIMAL(18,2) NOT NULL,
        [Motivo] NVARCHAR(250) NULL,
        [Estado] NVARCHAR(20) NOT NULL DEFAULT('ACTIVO'),
        CONSTRAINT [FK_ECONTAX_NOMINA_ANT_EMP] FOREIGN KEY ([IdEmpleado])
            REFERENCES [dbo].[ECONTAX_NOMINA_EMPLEADO]([IdEmpleado])
    );
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_NOMINA_ROL]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_NOMINA_ROL] (
        [IdRol] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa] INT NOT NULL,
        [IdSucursal] INT NULL,
        [Periodo] NVARCHAR(10) NOT NULL,
        [Anio] INT NOT NULL,
        [Mes] INT NOT NULL,
        [FechaGeneracion] DATE NOT NULL,
        [SbuVigente] DECIMAL(18,2) NOT NULL DEFAULT(470),
        [TotalIngresos] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalDescuentos] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalAportePatronal] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalProvisiones] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalNetoPagar] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [Estado] NVARCHAR(20) NOT NULL DEFAULT('BORRADOR'),
        [IdAsientoContable] INT NULL,
        [Observacion] NVARCHAR(300) NULL,
        [CreadoPor] INT NOT NULL,
        [FechaCreacion] DATETIME2 NOT NULL DEFAULT(SYSUTCDATETIME())
    );
END;

IF OBJECT_ID(N'[dbo].[ECONTAX_NOMINA_ROL_DETALLE]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ECONTAX_NOMINA_ROL_DETALLE] (
        [IdDetalle] INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdRol] INT NOT NULL,
        [IdEmpleado] INT NOT NULL,
        [Identificacion] NVARCHAR(20) NOT NULL,
        [NombreEmpleado] NVARCHAR(240) NOT NULL,
        [Cargo] NVARCHAR(120) NOT NULL,
        [DiasTrabajados] INT NOT NULL DEFAULT(30),
        [SueldoBase] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [SueldoGanado] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [HorasExtras] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [OtrosIngresosGravables] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [OtrosIngresosNoGravables] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [DecimoTerceroMensual] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [DecimoCuartoMensual] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [FondoReservaMensual] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalIngresos] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [AportePersonalIess] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [AnticiposDescontados] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [OtrosDescuentos] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [TotalDescuentos] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [NetoPagar] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [AportePatronalIess] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [DecimoTerceroProv] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [DecimoCuartoProv] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [FondoReservaProv] DECIMAL(18,2) NOT NULL DEFAULT(0),
        [AfiliadoIess] BIT NOT NULL DEFAULT(1),
        [MensualizaDecimoTercero] BIT NOT NULL DEFAULT(1),
        [MensualizaDecimoCuarto] BIT NOT NULL DEFAULT(1),
        [AplicaFondoReserva] BIT NOT NULL DEFAULT(0),
        [MensualizaFondoReserva] BIT NOT NULL DEFAULT(1),
        [Observacion] NVARCHAR(250) NULL,
        CONSTRAINT [FK_ECONTAX_NOMINA_DET_ROL] FOREIGN KEY ([IdRol])
            REFERENCES [dbo].[ECONTAX_NOMINA_ROL]([IdRol]) ON DELETE CASCADE
    );
END;
""");
            _schemaEnsured = true;
        }
        finally
        {
            SchemaGate.Release();
        }
    }

    private async Task<EContaxUserContext> InicializarAsync(int userId)
    {
        await EnsureSchemaAsync();
        return await _contabilidad.EnsureInicializadoAsync(userId);
    }

    // ==================== EMPLEADOS ====================

    public async Task<List<EContaxNominaEmpleado>> ListarEmpleadosAsync(int userId, bool soloActivos = false)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        var sql = """
            SELECT * FROM dbo.ECONTAX_NOMINA_EMPLEADO
            WHERE IdEmpresa = @IdEmpresa
              AND (@SoloActivos = 0 OR Activo = 1)
            ORDER BY Apellidos, Nombres
            """;
        var lista = await conn.QueryAsync<EContaxNominaEmpleado>(sql, new { actor.IdEmpresa, SoloActivos = soloActivos ? 1 : 0 });
        return lista.ToList();
    }

    public async Task<EContaxNominaEmpleado> GuardarEmpleadoAsync(int userId, EContaxNominaEmpleado emp)
    {
        var actor = await InicializarAsync(userId);
        if (string.IsNullOrWhiteSpace(emp.Identificacion))
            throw new InvalidOperationException("La identificación del empleado es obligatoria.");
        if (string.IsNullOrWhiteSpace(emp.Nombres) || string.IsNullOrWhiteSpace(emp.Apellidos))
            throw new InvalidOperationException("Nombres y apellidos son obligatorios.");
        if (emp.SueldoBase <= 0)
            throw new InvalidOperationException("El sueldo base debe ser mayor a cero.");

        emp.IdEmpresa = actor.IdEmpresa;
        emp.IdSucursal ??= actor.IdSucursal;
        emp.Identificacion = emp.Identificacion.Trim();
        emp.Nombres = emp.Nombres.Trim();
        emp.Apellidos = emp.Apellidos.Trim();
        emp.Cargo = string.IsNullOrWhiteSpace(emp.Cargo) ? "Colaborador" : emp.Cargo.Trim();

        await using var conn = await OpenConnectionAsync();
        if (emp.IdEmpleado == 0)
        {
            var id = await conn.ExecuteScalarAsync<int>("""
                INSERT INTO dbo.ECONTAX_NOMINA_EMPLEADO
                    (IdEmpresa, IdSucursal, Identificacion, Nombres, Apellidos, Cargo, Departamento, Correo, Telefono,
                     FechaIngreso, FechaSalida, TipoContrato, SueldoBase, AfiliadoIess, MensualizaDecimoTercero,
                     MensualizaDecimoCuarto, AplicaFondoReserva, MensualizaFondoReserva, Banco, NumeroCuenta, Activo)
                VALUES
                    (@IdEmpresa, @IdSucursal, @Identificacion, @Nombres, @Apellidos, @Cargo, @Departamento, @Correo, @Telefono,
                     @FechaIngreso, @FechaSalida, @TipoContrato, @SueldoBase, @AfiliadoIess, @MensualizaDecimoTercero,
                     @MensualizaDecimoCuarto, @AplicaFondoReserva, @MensualizaFondoReserva, @Banco, @NumeroCuenta, @Activo);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, emp);
            emp.IdEmpleado = id;
        }
        else
        {
            await conn.ExecuteAsync("""
                UPDATE dbo.ECONTAX_NOMINA_EMPLEADO SET
                    Identificacion = @Identificacion,
                    Nombres = @Nombres,
                    Apellidos = @Apellidos,
                    Cargo = @Cargo,
                    Departamento = @Departamento,
                    Correo = @Correo,
                    Telefono = @Telefono,
                    FechaIngreso = @FechaIngreso,
                    FechaSalida = @FechaSalida,
                    TipoContrato = @TipoContrato,
                    SueldoBase = @SueldoBase,
                    AfiliadoIess = @AfiliadoIess,
                    MensualizaDecimoTercero = @MensualizaDecimoTercero,
                    MensualizaDecimoCuarto = @MensualizaDecimoCuarto,
                    AplicaFondoReserva = @AplicaFondoReserva,
                    MensualizaFondoReserva = @MensualizaFondoReserva,
                    Banco = @Banco,
                    NumeroCuenta = @NumeroCuenta,
                    Activo = @Activo
                WHERE IdEmpleado = @IdEmpleado AND IdEmpresa = @IdEmpresa
                """, emp);
        }

        return emp;
    }

    // ==================== RUBROS ====================

    public async Task<List<EContaxNominaRubro>> ListarRubrosAsync(int userId)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        await EnsureRubrosDefaultAsync(conn, actor.IdEmpresa);
        var lista = await conn.QueryAsync<EContaxNominaRubro>(
            "SELECT * FROM dbo.ECONTAX_NOMINA_RUBRO WHERE IdEmpresa = @IdEmpresa ORDER BY Tipo, Codigo",
            new { actor.IdEmpresa });
        return lista.ToList();
    }

    private static async Task EnsureRubrosDefaultAsync(SqlConnection conn, int idEmpresa)
    {
        var count = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.ECONTAX_NOMINA_RUBRO WHERE IdEmpresa = @IdEmpresa",
            new { IdEmpresa = idEmpresa });
        if (count > 0) return;

        var defaults = new[]
        {
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "HE50", Nombre = "Horas Suplementarias (50%)", Tipo = "INGRESO", AportaIess = true },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "HE100", Nombre = "Horas Extraordinarias (100%)", Tipo = "INGRESO", AportaIess = true },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "COM", Nombre = "Comisiones y Bonos Gravables", Tipo = "INGRESO", AportaIess = true },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "MOV", Nombre = "Movilización / Alimentación", Tipo = "INGRESO", AportaIess = false },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "ANT", Nombre = "Anticipo de Sueldo", Tipo = "DESCUENTO", AportaIess = false },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "PQIESS", Nombre = "Préstamo Quirografario IESS", Tipo = "DESCUENTO", AportaIess = false },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "PHIESS", Nombre = "Préstamo Hipotecario IESS", Tipo = "DESCUENTO", AportaIess = false },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "IR", Nombre = "Retención Impuesto a la Renta", Tipo = "DESCUENTO", AportaIess = false },
            new EContaxNominaRubro { IdEmpresa = idEmpresa, Codigo = "OTRDES", Nombre = "Otros Descuentos / Multas", Tipo = "DESCUENTO", AportaIess = false }
        };

        await conn.ExecuteAsync("""
            INSERT INTO dbo.ECONTAX_NOMINA_RUBRO (IdEmpresa, Codigo, Nombre, Tipo, AportaIess, EsFijo, ValorDefault, Activo)
            VALUES (@IdEmpresa, @Codigo, @Nombre, @Tipo, @AportaIess, @EsFijo, @ValorDefault, 1)
            """, defaults);
    }

    public async Task GuardarRubroAsync(int userId, EContaxNominaRubro rubro)
    {
        var actor = await InicializarAsync(userId);
        if (string.IsNullOrWhiteSpace(rubro.Codigo) || string.IsNullOrWhiteSpace(rubro.Nombre))
            throw new InvalidOperationException("Código y nombre del rubro son obligatorios.");

        rubro.IdEmpresa = actor.IdEmpresa;
        rubro.Codigo = rubro.Codigo.Trim().ToUpperInvariant();
        rubro.Nombre = rubro.Nombre.Trim();
        rubro.Tipo = string.Equals(rubro.Tipo, "DESCUENTO", StringComparison.OrdinalIgnoreCase) ? "DESCUENTO" : "INGRESO";

        await using var conn = await OpenConnectionAsync();
        if (rubro.IdRubro == 0)
        {
            await conn.ExecuteAsync("""
                INSERT INTO dbo.ECONTAX_NOMINA_RUBRO (IdEmpresa, Codigo, Nombre, Tipo, AportaIess, EsFijo, ValorDefault, Activo)
                VALUES (@IdEmpresa, @Codigo, @Nombre, @Tipo, @AportaIess, @EsFijo, @ValorDefault, @Activo)
                """, rubro);
        }
        else
        {
            await conn.ExecuteAsync("""
                UPDATE dbo.ECONTAX_NOMINA_RUBRO SET
                    Codigo = @Codigo, Nombre = @Nombre, Tipo = @Tipo, AportaIess = @AportaIess,
                    EsFijo = @EsFijo, ValorDefault = @ValorDefault, Activo = @Activo
                WHERE IdRubro = @IdRubro AND IdEmpresa = @IdEmpresa
                """, rubro);
        }
    }

    // ==================== ANTICIPOS Y PRÉSTAMOS ====================

    public async Task<List<EContaxNominaAnticipo>> ListarAnticiposAsync(int userId)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        var lista = await conn.QueryAsync<EContaxNominaAnticipo>("""
            SELECT a.*, (e.Nombres + ' ' + e.Apellidos) AS NombreEmpleado
            FROM dbo.ECONTAX_NOMINA_ANTICIPO a
            INNER JOIN dbo.ECONTAX_NOMINA_EMPLEADO e ON a.IdEmpleado = e.IdEmpleado
            WHERE a.IdEmpresa = @IdEmpresa
            ORDER BY a.Fecha DESC, a.IdAnticipo DESC
            """, new { actor.IdEmpresa });
        return lista.ToList();
    }

    public async Task RegistrarAnticipoAsync(int userId, EContaxNominaAnticipo ant)
    {
        var actor = await InicializarAsync(userId);
        if (ant.IdEmpleado <= 0)
            throw new InvalidOperationException("Seleccione un empleado.");
        if (ant.Monto <= 0)
            throw new InvalidOperationException("El monto debe ser mayor a cero.");
        if (ant.NumeroCuotas <= 0)
            ant.NumeroCuotas = 1;

        ant.IdEmpresa = actor.IdEmpresa;
        ant.SaldoPendiente = Math.Round(ant.Monto, 2);
        ant.ValorCuota = Math.Round(ant.Monto / ant.NumeroCuotas, 2);
        ant.Estado = "ACTIVO";

        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync("""
            INSERT INTO dbo.ECONTAX_NOMINA_ANTICIPO
                (IdEmpresa, IdEmpleado, Fecha, Monto, SaldoPendiente, NumeroCuotas, ValorCuota, Motivo, Estado)
            VALUES
                (@IdEmpresa, @IdEmpleado, @Fecha, @Monto, @SaldoPendiente, @NumeroCuotas, @ValorCuota, @Motivo, @Estado)
            """, ant);
    }

    public async Task AnularAnticipoAsync(int userId, int idAnticipo)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync(
            "UPDATE dbo.ECONTAX_NOMINA_ANTICIPO SET Estado = 'ANULADO', SaldoPendiente = 0 WHERE IdAnticipo = @IdAnticipo AND IdEmpresa = @IdEmpresa",
            new { IdAnticipo = idAnticipo, actor.IdEmpresa });
    }

    // ==================== ROLES DE PAGO ====================

    public static void RecalcularDetalle(EContaxNominaRolDetalle d, decimal sbuVigente)
    {
        var dias = Math.Clamp(d.DiasTrabajados, 0, 30);
        d.DiasTrabajados = dias;
        d.SueldoGanado = Math.Round(d.SueldoBase * dias / 30m, 2);

        var baseIess = Math.Round(d.SueldoGanado + d.HorasExtras + d.OtrosIngresosGravables, 2);
        d.AportePersonalIess = d.AfiliadoIess ? Math.Round(baseIess * PorcentajeIessPersonal, 2) : 0m;
        d.AportePatronalIess = d.AfiliadoIess ? Math.Round(baseIess * PorcentajeIessPatronal, 2) : 0m;

        var d3 = Math.Round(baseIess / 12m, 2);
        d.DecimoTerceroMensual = d.MensualizaDecimoTercero ? d3 : 0m;
        d.DecimoTerceroProv = d.MensualizaDecimoTercero ? 0m : d3;

        var d4 = Math.Round((sbuVigente / 12m) * dias / 30m, 2);
        d.DecimoCuartoMensual = d.MensualizaDecimoCuarto ? d4 : 0m;
        d.DecimoCuartoProv = d.MensualizaDecimoCuarto ? 0m : d4;

        var fr = d.AplicaFondoReserva ? Math.Round(baseIess * PorcentajeFondoReserva, 2) : 0m;
        d.FondoReservaMensual = d.MensualizaFondoReserva ? fr : 0m;
        d.FondoReservaProv = d.MensualizaFondoReserva ? 0m : fr;

        d.TotalIngresos = Math.Round(
            d.SueldoGanado + d.HorasExtras + d.OtrosIngresosGravables + d.OtrosIngresosNoGravables
            + d.DecimoTerceroMensual + d.DecimoCuartoMensual + d.FondoReservaMensual, 2);

        d.TotalDescuentos = Math.Round(d.AportePersonalIess + d.AnticiposDescontados + d.OtrosDescuentos, 2);
        d.NetoPagar = Math.Round(d.TotalIngresos - d.TotalDescuentos, 2);
    }

    public async Task<List<EContaxNominaRol>> ListarRolesAsync(int userId)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        var lista = await conn.QueryAsync<EContaxNominaRol>("""
            SELECT r.*, a.NumeroAsiento
            FROM dbo.ECONTAX_NOMINA_ROL r
            LEFT JOIN dbo.ECONTAX_ASIENTO_CONTABLE a ON r.IdAsientoContable = a.IdAsiento
            WHERE r.IdEmpresa = @IdEmpresa
            ORDER BY r.Anio DESC, r.Mes DESC, r.IdRol DESC
            """, new { actor.IdEmpresa });
        return lista.ToList();
    }

    public async Task<EContaxNominaRol?> ObtenerRolAsync(int userId, int idRol)
    {
        var actor = await InicializarAsync(userId);
        await using var conn = await OpenConnectionAsync();
        var rol = await conn.QueryFirstOrDefaultAsync<EContaxNominaRol>("""
            SELECT r.*, a.NumeroAsiento
            FROM dbo.ECONTAX_NOMINA_ROL r
            LEFT JOIN dbo.ECONTAX_ASIENTO_CONTABLE a ON r.IdAsientoContable = a.IdAsiento
            WHERE r.IdRol = @IdRol AND r.IdEmpresa = @IdEmpresa
            """, new { IdRol = idRol, actor.IdEmpresa });
        if (rol is null) return null;

        var dets = await conn.QueryAsync<EContaxNominaRolDetalle>(
            "SELECT * FROM dbo.ECONTAX_NOMINA_ROL_DETALLE WHERE IdRol = @IdRol ORDER BY NombreEmpleado",
            new { IdRol = idRol });
        rol.Detalles = dets.ToList();
        return rol;
    }

    public async Task<EContaxNominaRol> GenerarRolBorradorAsync(int userId, int anio, int mes, decimal sbuVigente = 470m, string? observacion = null)
    {
        var actor = await InicializarAsync(userId);
        if (mes is < 1 or > 12) throw new InvalidOperationException("Mes inválido.");
        var periodo = $"{anio:D4}-{mes:D2}";

        await using var conn = await OpenConnectionAsync();
        var existente = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.ECONTAX_NOMINA_ROL WHERE IdEmpresa = @IdEmpresa AND Periodo = @Periodo AND Estado <> 'ANULADO'",
            new { actor.IdEmpresa, Periodo = periodo });
        if (existente > 0)
            throw new InvalidOperationException($"Ya existe un rol de pagos activo para el periodo {periodo}.");

        var empleados = (await conn.QueryAsync<EContaxNominaEmpleado>(
            "SELECT * FROM dbo.ECONTAX_NOMINA_EMPLEADO WHERE IdEmpresa = @IdEmpresa AND Activo = 1 ORDER BY Apellidos, Nombres",
            new { actor.IdEmpresa })).ToList();
        if (empleados.Count == 0)
            throw new InvalidOperationException("No existen empleados activos registrados. Registra al menos un empleado primero.");

        var anticipos = (await conn.QueryAsync<EContaxNominaAnticipo>(
            "SELECT * FROM dbo.ECONTAX_NOMINA_ANTICIPO WHERE IdEmpresa = @IdEmpresa AND Estado = 'ACTIVO' AND SaldoPendiente > 0",
            new { actor.IdEmpresa })).ToList();

        var fechaFinMes = new DateTime(anio, mes, DateTime.DaysInMonth(anio, mes));
        var detalles = new List<EContaxNominaRolDetalle>();

        foreach (var e in empleados)
        {
            var cuotaAnticipo = anticipos
                .Where(a => a.IdEmpleado == e.IdEmpleado)
                .Sum(a => Math.Min(a.SaldoPendiente, a.ValorCuota));

            var aplicaFr = e.AplicaFondoReserva || (fechaFinMes - e.FechaIngreso).TotalDays >= 365;
            var det = new EContaxNominaRolDetalle
            {
                IdEmpleado = e.IdEmpleado,
                Identificacion = e.Identificacion,
                NombreEmpleado = e.NombreCompleto,
                Cargo = e.Cargo,
                DiasTrabajados = 30,
                SueldoBase = e.SueldoBase,
                AnticiposDescontados = Math.Round(cuotaAnticipo, 2),
                AfiliadoIess = e.AfiliadoIess,
                MensualizaDecimoTercero = e.MensualizaDecimoTercero,
                MensualizaDecimoCuarto = e.MensualizaDecimoCuarto,
                AplicaFondoReserva = aplicaFr,
                MensualizaFondoReserva = e.MensualizaFondoReserva
            };
            RecalcularDetalle(det, sbuVigente);
            detalles.Add(det);
        }

        var rol = new EContaxNominaRol
        {
            IdEmpresa = actor.IdEmpresa,
            IdSucursal = actor.IdSucursal,
            Periodo = periodo,
            Anio = anio,
            Mes = mes,
            FechaGeneracion = fechaFinMes,
            SbuVigente = sbuVigente,
            TotalIngresos = Math.Round(detalles.Sum(x => x.TotalIngresos), 2),
            TotalDescuentos = Math.Round(detalles.Sum(x => x.TotalDescuentos), 2),
            TotalAportePatronal = Math.Round(detalles.Sum(x => x.AportePatronalIess), 2),
            TotalProvisiones = Math.Round(detalles.Sum(x => x.DecimoTerceroProv + x.DecimoCuartoProv + x.FondoReservaProv), 2),
            TotalNetoPagar = Math.Round(detalles.Sum(x => x.NetoPagar), 2),
            Estado = "BORRADOR",
            Observacion = observacion,
            CreadoPor = actor.IdUsuario,
            Detalles = detalles
        };

        using var tx = conn.BeginTransaction();
        try
        {
            rol.IdRol = await conn.ExecuteScalarAsync<int>("""
                INSERT INTO dbo.ECONTAX_NOMINA_ROL
                    (IdEmpresa, IdSucursal, Periodo, Anio, Mes, FechaGeneracion, SbuVigente,
                     TotalIngresos, TotalDescuentos, TotalAportePatronal, TotalProvisiones, TotalNetoPagar,
                     Estado, Observacion, CreadoPor)
                VALUES
                    (@IdEmpresa, @IdSucursal, @Periodo, @Anio, @Mes, @FechaGeneracion, @SbuVigente,
                     @TotalIngresos, @TotalDescuentos, @TotalAportePatronal, @TotalProvisiones, @TotalNetoPagar,
                     @Estado, @Observacion, @CreadoPor);
                SELECT CAST(SCOPE_IDENTITY() AS INT);
                """, rol, tx);

            foreach (var d in detalles)
            {
                d.IdRol = rol.IdRol;
                await conn.ExecuteAsync("""
                    INSERT INTO dbo.ECONTAX_NOMINA_ROL_DETALLE
                        (IdRol, IdEmpleado, Identificacion, NombreEmpleado, Cargo, DiasTrabajados, SueldoBase, SueldoGanado,
                         HorasExtras, OtrosIngresosGravables, OtrosIngresosNoGravables, DecimoTerceroMensual, DecimoCuartoMensual,
                         FondoReservaMensual, TotalIngresos, AportePersonalIess, AnticiposDescontados, OtrosDescuentos,
                         TotalDescuentos, NetoPagar, AportePatronalIess, DecimoTerceroProv, DecimoCuartoProv, FondoReservaProv,
                         AfiliadoIess, MensualizaDecimoTercero, MensualizaDecimoCuarto, AplicaFondoReserva, MensualizaFondoReserva, Observacion)
                    VALUES
                        (@IdRol, @IdEmpleado, @Identificacion, @NombreEmpleado, @Cargo, @DiasTrabajados, @SueldoBase, @SueldoGanado,
                         @HorasExtras, @OtrosIngresosGravables, @OtrosIngresosNoGravables, @DecimoTerceroMensual, @DecimoCuartoMensual,
                         @FondoReservaMensual, @TotalIngresos, @AportePersonalIess, @AnticiposDescontados, @OtrosDescuentos,
                         @TotalDescuentos, @NetoPagar, @AportePatronalIess, @DecimoTerceroProv, @DecimoCuartoProv, @FondoReservaProv,
                         @AfiliadoIess, @MensualizaDecimoTercero, @MensualizaDecimoCuarto, @AplicaFondoReserva, @MensualizaFondoReserva, @Observacion)
                    """, d, tx);
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return (await ObtenerRolAsync(userId, rol.IdRol))!;
    }

    public async Task ActualizarDetallesRolAsync(int userId, EContaxNominaRol rol)
    {
        var actor = await InicializarAsync(userId);
        if (rol.Estado != "BORRADOR")
            throw new InvalidOperationException("Solo se pueden editar roles en estado BORRADOR.");

        foreach (var d in rol.Detalles)
            RecalcularDetalle(d, rol.SbuVigente);

        rol.TotalIngresos = Math.Round(rol.Detalles.Sum(x => x.TotalIngresos), 2);
        rol.TotalDescuentos = Math.Round(rol.Detalles.Sum(x => x.TotalDescuentos), 2);
        rol.TotalAportePatronal = Math.Round(rol.Detalles.Sum(x => x.AportePatronalIess), 2);
        rol.TotalProvisiones = Math.Round(rol.Detalles.Sum(x => x.DecimoTerceroProv + x.DecimoCuartoProv + x.FondoReservaProv), 2);
        rol.TotalNetoPagar = Math.Round(rol.Detalles.Sum(x => x.NetoPagar), 2);

        await using var conn = await OpenConnectionAsync();
        using var tx = conn.BeginTransaction();
        try
        {
            foreach (var d in rol.Detalles)
            {
                await conn.ExecuteAsync("""
                    UPDATE dbo.ECONTAX_NOMINA_ROL_DETALLE SET
                        DiasTrabajados = @DiasTrabajados, SueldoGanado = @SueldoGanado,
                        HorasExtras = @HorasExtras, OtrosIngresosGravables = @OtrosIngresosGravables,
                        OtrosIngresosNoGravables = @OtrosIngresosNoGravables,
                        DecimoTerceroMensual = @DecimoTerceroMensual, DecimoCuartoMensual = @DecimoCuartoMensual,
                        FondoReservaMensual = @FondoReservaMensual, TotalIngresos = @TotalIngresos,
                        AportePersonalIess = @AportePersonalIess, AnticiposDescontados = @AnticiposDescontados,
                        OtrosDescuentos = @OtrosDescuentos, TotalDescuentos = @TotalDescuentos,
                        NetoPagar = @NetoPagar, AportePatronalIess = @AportePatronalIess,
                        DecimoTerceroProv = @DecimoTerceroProv, DecimoCuartoProv = @DecimoCuartoProv,
                        FondoReservaProv = @FondoReservaProv, Observacion = @Observacion
                    WHERE IdDetalle = @IdDetalle AND IdRol = @IdRol
                    """, d, tx);
            }

            await conn.ExecuteAsync("""
                UPDATE dbo.ECONTAX_NOMINA_ROL SET
                    SbuVigente = @SbuVigente,
                    TotalIngresos = @TotalIngresos,
                    TotalDescuentos = @TotalDescuentos,
                    TotalAportePatronal = @TotalAportePatronal,
                    TotalProvisiones = @TotalProvisiones,
                    TotalNetoPagar = @TotalNetoPagar,
                    Observacion = @Observacion
                WHERE IdRol = @IdRol AND IdEmpresa = @IdEmpresa
                """, new
            {
                rol.SbuVigente,
                rol.TotalIngresos,
                rol.TotalDescuentos,
                rol.TotalAportePatronal,
                rol.TotalProvisiones,
                rol.TotalNetoPagar,
                rol.Observacion,
                rol.IdRol,
                actor.IdEmpresa
            }, tx);

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public async Task<EContaxAsientoContable> AprobarYContabilizarRolAsync(int userId, int idRol)
    {
        var actor = await InicializarAsync(userId);
        var rol = await ObtenerRolAsync(userId, idRol)
            ?? throw new InvalidOperationException("Rol de pagos no encontrado.");

        if (rol.Estado == "CONTABILIZADO")
            throw new InvalidOperationException("Este rol de pagos ya fue contabilizado.");
        if (rol.Estado == "ANULADO")
            throw new InvalidOperationException("No se puede contabilizar un rol anulado.");

        var ingresosGrav = rol.Detalles.Sum(d => d.SueldoGanado + d.HorasExtras + d.OtrosIngresosGravables + d.OtrosIngresosNoGravables);
        var aportePers = rol.Detalles.Sum(d => d.AportePersonalIess);
        var aportePatr = rol.Detalles.Sum(d => d.AportePatronalIess);
        var d3Mens = rol.Detalles.Sum(d => d.DecimoTerceroMensual);
        var d3Prov = rol.Detalles.Sum(d => d.DecimoTerceroProv);
        var d4Mens = rol.Detalles.Sum(d => d.DecimoCuartoMensual);
        var d4Prov = rol.Detalles.Sum(d => d.DecimoCuartoProv);
        var frMens = rol.Detalles.Sum(d => d.FondoReservaMensual);
        var frProv = rol.Detalles.Sum(d => d.FondoReservaProv);
        var antDesc = rol.Detalles.Sum(d => d.AnticiposDescontados);
        var otrosDesc = rol.Detalles.Sum(d => d.OtrosDescuentos);
        var neto = rol.Detalles.Sum(d => d.NetoPagar);

        var asiento = await _contabilidad.RegistrarAsientoNominaAsync(
            userId,
            rol.IdRol,
            rol.Periodo,
            rol.FechaGeneracion,
            ingresosGrav,
            aportePers,
            aportePatr,
            d3Mens,
            d3Prov,
            d4Mens,
            d4Prov,
            frMens,
            frProv,
            antDesc,
            otrosDesc,
            neto,
            rol.Observacion)
            ?? throw new InvalidOperationException("No se pudo generar el asiento contable para la nómina.");

        await using var conn = await OpenConnectionAsync();
        using var tx = conn.BeginTransaction();
        try
        {
            await conn.ExecuteAsync("""
                UPDATE dbo.ECONTAX_NOMINA_ROL SET
                    Estado = 'CONTABILIZADO',
                    IdAsientoContable = @IdAsiento
                WHERE IdRol = @IdRol AND IdEmpresa = @IdEmpresa
                """, new { IdAsiento = asiento.IdAsiento, rol.IdRol, actor.IdEmpresa }, tx);

            // Descontar saldo de anticipos activos
            foreach (var d in rol.Detalles.Where(x => x.AnticiposDescontados > 0))
            {
                var porAplicar = d.AnticiposDescontados;
                var ants = (await conn.QueryAsync<EContaxNominaAnticipo>(
                    "SELECT * FROM dbo.ECONTAX_NOMINA_ANTICIPO WHERE IdEmpresa = @IdEmpresa AND IdEmpleado = @IdEmpleado AND Estado = 'ACTIVO' AND SaldoPendiente > 0 ORDER BY Fecha, IdAnticipo",
                    new { actor.IdEmpresa, d.IdEmpleado }, tx)).ToList();

                foreach (var ant in ants)
                {
                    if (porAplicar <= 0) break;
                    var desc = Math.Min(ant.SaldoPendiente, porAplicar);
                    var nuevoSaldo = Math.Round(ant.SaldoPendiente - desc, 2);
                    var nuevoEstado = nuevoSaldo <= 0 ? "PAGADO" : "ACTIVO";
                    await conn.ExecuteAsync(
                        "UPDATE dbo.ECONTAX_NOMINA_ANTICIPO SET SaldoPendiente = @Saldo, Estado = @Estado WHERE IdAnticipo = @IdAnticipo",
                        new { Saldo = nuevoSaldo, Estado = nuevoEstado, ant.IdAnticipo }, tx);
                    porAplicar = Math.Round(porAplicar - desc, 2);
                }
            }

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }

        return asiento;
    }

    public async Task AnularRolAsync(int userId, int idRol)
    {
        var actor = await InicializarAsync(userId);
        var rol = await ObtenerRolAsync(userId, idRol)
            ?? throw new InvalidOperationException("Rol de pagos no encontrado.");

        if (rol.IdAsientoContable is > 0)
        {
            try
            {
                await _contabilidad.ReversarAsientoAsync(userId, rol.IdAsientoContable.Value, $"Anulación rol de pagos {rol.Periodo}");
            }
            catch { }
        }

        await using var conn = await OpenConnectionAsync();
        await conn.ExecuteAsync(
            "UPDATE dbo.ECONTAX_NOMINA_ROL SET Estado = 'ANULADO' WHERE IdRol = @IdRol AND IdEmpresa = @IdEmpresa",
            new { IdRol = idRol, actor.IdEmpresa });
    }
}
