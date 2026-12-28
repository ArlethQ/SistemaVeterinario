-- Módulo Peluquería: 6 tablas dedicadas (sin alterar tablas clínicas ni de inventario heredadas).
-- Todas las fechas se almacenan en hora Ecuador (UTC-5).

IF OBJECT_ID(N'dbo.vt_peluqueria_personal', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_personal (
        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdEmpresa INT NOT NULL,
        IdUsuario INT NOT NULL,
        Activo BIT NOT NULL CONSTRAINT DF_vt_pel_pers_Activo DEFAULT (1),
        Observaciones NVARCHAR(300) NULL,
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_pers_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        CONSTRAINT UQ_vt_peluqueria_personal_EmpUsr UNIQUE (IdEmpresa, IdUsuario)
    );
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_cita', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_cita (
        IdCita INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FolioEmpresa BIGINT NOT NULL,
        IdEmpresa INT NOT NULL,
        IdLocalidad INT NOT NULL,
        IdCliente INT NOT NULL,
        Nhcl INT NOT NULL,
        MascotaNombre NVARCHAR(150) NOT NULL,
        ClienteNombre NVARCHAR(200) NOT NULL,
        ClienteTelefono NVARCHAR(50) NULL,
        IdResponsable INT NOT NULL,
        FechaCita DATE NOT NULL,
        HoraInicio VARCHAR(5) NOT NULL,
        HoraFin VARCHAR(5) NOT NULL,
        DuracionMinutos INT NOT NULL CONSTRAINT DF_vt_pel_cita_Dur DEFAULT (60),
        ServiciosResumen NVARCHAR(600) NULL,
        ServiciosIdsJson NVARCHAR(MAX) NULL,
        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_pel_cita_Est DEFAULT ('PROGRAMADA'),
        Origen VARCHAR(15) NOT NULL CONSTRAINT DF_vt_pel_cita_Orig DEFAULT ('WEB'),
        Observaciones NVARCHAR(500) NULL,
        MotivoCancelacion NVARCHAR(300) NULL,
        IdOrdenGenerada INT NULL,
        IdUsuarioCreo INT NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_cita_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_cita_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        CONSTRAINT UQ_vt_peluqueria_cita_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
    );
    CREATE INDEX IX_vt_peluqueria_cita_EmpLocFecha
        ON dbo.vt_peluqueria_cita (IdEmpresa, IdLocalidad, FechaCita, Estado);
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_orden (
        IdOrden INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FolioEmpresa BIGINT NOT NULL,
        IdEmpresa INT NOT NULL,
        IdLocalidad INT NOT NULL,
        IdSucursalInventario INT NOT NULL,
        IdCita INT NULL,
        IdCliente INT NOT NULL,
        ClienteNombre NVARCHAR(200) NOT NULL,
        ClienteIdentificacion NVARCHAR(25) NULL,
        ClienteTelefono NVARCHAR(50) NULL,
        ClienteCorreo NVARCHAR(200) NULL,
        Nhcl INT NOT NULL,
        MascotaNombre NVARCHAR(150) NOT NULL,
        MascotaEspecie NVARCHAR(80) NULL,
        MascotaRaza NVARCHAR(100) NULL,
        IdResponsableAsignado INT NULL,
        IdUsuarioCreo INT NULL,
        IdUsuarioInicio INT NULL,
        IdUsuarioFinalizo INT NULL,
        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_pel_ord_Est DEFAULT ('EN_ESPERA'),
        Temperamento VARCHAR(30) NULL,
        Peso DECIMAL(10,2) NULL,
        Temperatura DECIMAL(5,2) NULL,
        EstadoPelaje NVARCHAR(120) NULL,
        AlergiasAdvertencias NVARCHAR(400) NULL,
        ObservacionesIngreso NVARCHAR(500) NULL,
        NotasPeluquero NVARCHAR(1000) NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ord_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaInicio DATETIME2 NULL,
        FechaInicioBano DATETIME2 NULL,
        FechaInicioCorte DATETIME2 NULL,
        FechaPreparando DATETIME2 NULL,
        FechaEnServicio DATETIME2 NULL,
        FechaListoRetiro DATETIME2 NULL,
        FechaEntrega DATETIME2 NULL,
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ord_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Sub DEFAULT (0),
        TotalIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Iva DEFAULT (0),
        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_ord_Tot DEFAULT (0),
        EnviadoFacturacion BIT NOT NULL CONSTRAINT DF_vt_pel_ord_EnvFact DEFAULT (0),
        Facturado BIT NOT NULL CONSTRAINT DF_vt_pel_ord_Fact DEFAULT (0),
        CodFactura INT NULL,
        NumeroFactura VARCHAR(50) NULL,
        FechaFacturado DATETIME2 NULL,
        CONSTRAINT UQ_vt_peluqueria_orden_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
    );
    CREATE INDEX IX_vt_peluqueria_orden_EmpLocEstado
        ON dbo.vt_peluqueria_orden (IdEmpresa, IdLocalidad, Estado, FechaCreacion DESC);
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_orden_det', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_orden_det (
        IdDetalle INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_det_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
        TipoLinea VARCHAR(20) NOT NULL CONSTRAINT DF_vt_pel_det_Tipo DEFAULT ('SERVICIO'),
        SubtipoAplicacion VARCHAR(30) NULL,
        CodigoProducto INT NOT NULL,
        CodigoPrincipal NVARCHAR(70) NULL,
        NombreItem NVARCHAR(500) NOT NULL,
        Subcategoria NVARCHAR(150) NULL,
        UnidadMedida VARCHAR(30) NULL,
        FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_Factor DEFAULT (1),
        PorPaquete BIT NOT NULL CONSTRAINT DF_vt_pel_det_PorPaq DEFAULT (0),
        Cantidad DECIMAL(18,4) NOT NULL,
        CantidadBase DECIMAL(18,4) NOT NULL,
        PrecioUnitario DECIMAL(18,4) NOT NULL,
        TarifaIva DECIMAL(5,2) NOT NULL CONSTRAINT DF_vt_pel_det_TarIva DEFAULT (0),
        CodigoImpuestoSri VARCHAR(10) NOT NULL CONSTRAINT DF_vt_pel_det_CodImp DEFAULT ('2'),
        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Sub DEFAULT (0),
        ValorIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Iva DEFAULT (0),
        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_pel_det_Tot DEFAULT (0),
        ManejaInventario BIT NOT NULL CONSTRAINT DF_vt_pel_det_ManInv DEFAULT (0),
        CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_CantRes DEFAULT (0),
        YaDescargadoInventario BIT NOT NULL CONSTRAINT DF_vt_pel_det_Desc DEFAULT (0),
        IdVacuna INT NULL,
        Observacion NVARCHAR(300) NULL,
        IdUsuarioRegistro INT NULL,
        FechaRegistro DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_det_FecReg DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
    CREATE INDEX IX_vt_peluqueria_orden_det_Orden
        ON dbo.vt_peluqueria_orden_det (IdOrden);
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_evento', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_evento (
        IdEvento INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_ev_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
        IdEmpresa INT NOT NULL,
        TipoEvento VARCHAR(30) NOT NULL,
        EstadoAnterior VARCHAR(25) NULL,
        EstadoNuevo VARCHAR(25) NULL,
        IdUsuario INT NULL,
        NombreUsuario NVARCHAR(150) NULL,
        RolUsuario NVARCHAR(80) NULL,
        Detalle NVARCHAR(400) NULL,
        FechaEvento DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_ev_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
    CREATE INDEX IX_vt_peluqueria_evento_EmpFecha
        ON dbo.vt_peluqueria_evento (IdEmpresa, FechaEvento DESC);
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_foto', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_peluqueria_foto (
        IdFoto INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdOrden INT NOT NULL CONSTRAINT FK_vt_peluqueria_foto_Orden REFERENCES dbo.vt_peluqueria_orden(IdOrden),
        IdEmpresa INT NOT NULL,
        Etapa VARCHAR(20) NOT NULL CONSTRAINT DF_vt_pel_foto_Etapa DEFAULT ('DESPUES'),
        NombreArchivo NVARCHAR(260) NOT NULL,
        Descripcion NVARCHAR(300) NULL,
        IdUsuarioSubio INT NULL,
        FechaSubida DATETIME2 NOT NULL CONSTRAINT DF_vt_pel_foto_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
    CREATE INDEX IX_vt_peluqueria_foto_Orden
        ON dbo.vt_peluqueria_foto (IdOrden);
END;

-- Complemento comercial en VT_SUSCRIPCION_COMPRA
IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'Peluqueria') IS NULL
BEGIN
    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA
        ADD Peluqueria BIT NOT NULL CONSTRAINT DF_VT_SUSCRIPCION_Peluqueria DEFAULT (0);
END;

-- Rol predeterminado global: Peluquero (Id = 15, no eliminable, disponible para todas las empresas)
IF NOT EXISTS (SELECT 1 FROM dbo.vt_tipos_usuarios WHERE tipuser_numero = 15)
BEGIN
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios ON;
    INSERT INTO dbo.vt_tipos_usuarios (tipuser_numero, tipuser_descripcion, tipuser_estado, tip_enfermeria, idEmpresa, tipuser_es_superadmin)
    VALUES (15, 'Peluquero', 'A', 'N', NULL, 0);
    SET IDENTITY_INSERT dbo.vt_tipos_usuarios OFF;
END;

-- Columnas idempotentes para etapas simplificadas (PREPARANDO / EN_SERVICIO) y reserva de inventario
IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.vt_peluqueria_orden', N'FechaPreparando') IS NULL
BEGIN
    ALTER TABLE dbo.vt_peluqueria_orden ADD FechaPreparando DATETIME2 NULL;
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_orden', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.vt_peluqueria_orden', N'FechaEnServicio') IS NULL
BEGIN
    ALTER TABLE dbo.vt_peluqueria_orden ADD FechaEnServicio DATETIME2 NULL;
END;

IF OBJECT_ID(N'dbo.vt_peluqueria_orden_det', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.vt_peluqueria_orden_det', N'CantidadReservada') IS NULL
BEGIN
    ALTER TABLE dbo.vt_peluqueria_orden_det
        ADD CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_pel_det_CantRes DEFAULT (0);
END;
