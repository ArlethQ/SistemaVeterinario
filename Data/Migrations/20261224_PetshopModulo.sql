-- Módulo Petshop (Opción C): 4 tablas dedicadas.
-- CERO modificaciones a tablas existentes (PRODUCTO, ECONTAX_INVENTARIO_EXISTENCIA, vt_ordenAtencion, etc.).
-- Todas las fechas se almacenan en hora Ecuador (UTC-5).

IF OBJECT_ID(N'dbo.vt_petshop_config', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_petshop_config (
        IdConfig INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdEmpresa INT NOT NULL,
        IdLocalidad INT NOT NULL,
        Activo BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Activo DEFAULT (1),
        ModalidadEntrega VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_config_Mod DEFAULT ('AMBAS'),
        CostoEnvio DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_config_Envio DEFAULT (0),
        PermiteEfectivo BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Efec DEFAULT (1),
        PermiteTarjeta BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Tarj DEFAULT (1),
        PermiteTransferencia BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Transf DEFAULT (1),
        PermiteDeuna BIT NOT NULL CONSTRAINT DF_vt_petshop_config_Deuna DEFAULT (1),
        DatosTransferencia NVARCHAR(500) NULL,
        DatosDeuna NVARCHAR(300) NULL,
        ObservacionesTienda NVARCHAR(500) NULL,
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_config_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        IdUsuarioModifica INT NULL,
        CONSTRAINT UQ_vt_petshop_config_EmpLoc UNIQUE (IdEmpresa, IdLocalidad)
    );
END;

IF OBJECT_ID(N'dbo.vt_petshop_producto', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_petshop_producto (
        IdPetshopProducto INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdEmpresa INT NOT NULL,
        IdLocalidad INT NOT NULL,
        CodigoProducto INT NOT NULL,
        Publicado BIT NOT NULL CONSTRAINT DF_vt_petshop_prod_Pub DEFAULT (0),
        AgotadoManual BIT NOT NULL CONSTRAINT DF_vt_petshop_prod_Agot DEFAULT (0),
        ModalidadOverride VARCHAR(20) NULL,
        DescripcionPetshop NVARCHAR(1000) NULL,
        FotoNombre NVARCHAR(260) NULL,
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_prod_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        IdUsuarioModifica INT NULL,
        CONSTRAINT UQ_vt_petshop_prod_EmpLocCod UNIQUE (IdEmpresa, IdLocalidad, CodigoProducto)
    );
END;

IF OBJECT_ID(N'dbo.vt_petshop_pedido', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_petshop_pedido (
        IdPedido INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FolioEmpresa BIGINT NOT NULL,
        IdEmpresa INT NOT NULL,
        IdLocalidad INT NOT NULL,
        IdSucursalInventario INT NOT NULL,
        IdCliente INT NOT NULL,
        ClienteNombre NVARCHAR(200) NOT NULL,
        ClienteIdentificacion NVARCHAR(25) NULL,
        ClienteTelefono NVARCHAR(50) NULL,
        ClienteCorreo NVARCHAR(200) NULL,
        ModalidadEntrega VARCHAR(20) NOT NULL,
        DireccionEntrega NVARCHAR(400) NULL,
        ReferenciaEntrega NVARCHAR(300) NULL,
        MetodoPago VARCHAR(25) NOT NULL,
        CostoEnvio DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Envio DEFAULT (0),
        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Sub DEFAULT (0),
        TotalIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Iva DEFAULT (0),
        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_ped_Tot DEFAULT (0),
        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_petshop_ped_Est DEFAULT ('RESERVADO'),
        Origen VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_ped_Orig DEFAULT ('MOVIL'),
        ObservacionesCliente NVARCHAR(500) NULL,
        MotivoCancelacion NVARCHAR(300) NULL,
        CanceladoPor VARCHAR(20) NULL,
        IdUsuarioCancelo INT NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_ped_FecCrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_petshop_ped_FecAct DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaFacturado DATETIME2 NULL,
        CodFactura INT NULL,
        NumeroFactura VARCHAR(50) NULL,
        IdUsuarioFacturo INT NULL,
        IdUsuarioCreo INT NULL,
        CONSTRAINT UQ_vt_petshop_pedido_EmpFolio UNIQUE (IdEmpresa, FolioEmpresa)
    );
    CREATE INDEX IX_vt_petshop_pedido_EmpLocEstado
        ON dbo.vt_petshop_pedido (IdEmpresa, IdLocalidad, Estado, FechaCreacion DESC);
END;

IF OBJECT_ID(N'dbo.vt_petshop_pedido_det', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_petshop_pedido_det (
        IdDetalle INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdPedido INT NOT NULL CONSTRAINT FK_vt_petshop_pedido_det_Pedido REFERENCES dbo.vt_petshop_pedido(IdPedido),
        CodigoProducto INT NOT NULL,
        CodigoPrincipal NVARCHAR(70) NULL,
        NombreProducto NVARCHAR(1000) NOT NULL,
        ManejaInventario BIT NOT NULL,
        UnidadMedida VARCHAR(30) NULL,
        Cantidad DECIMAL(18,4) NOT NULL,
        CantidadReservada DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Res DEFAULT (0),
        FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Factor DEFAULT (1),
        PorPaquete BIT NOT NULL CONSTRAINT DF_vt_petshop_det_PorPaq DEFAULT (0),
        PrecioUnitario DECIMAL(18,4) NOT NULL,
        TarifaIva DECIMAL(5,2) NOT NULL CONSTRAINT DF_vt_petshop_det_TarIva DEFAULT (0),
        CodigoImpuestoSri VARCHAR(10) NOT NULL CONSTRAINT DF_vt_petshop_det_CodImp DEFAULT ('2'),
        Subtotal DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Sub DEFAULT (0),
        ValorIva DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Iva DEFAULT (0),
        Total DECIMAL(18,2) NOT NULL CONSTRAINT DF_vt_petshop_det_Tot DEFAULT (0),
        EstadoLinea VARCHAR(20) NOT NULL CONSTRAINT DF_vt_petshop_det_Est DEFAULT ('RESERVADO')
    );
    CREATE INDEX IX_vt_petshop_pedido_det_Pedido
        ON dbo.vt_petshop_pedido_det (IdPedido);
END;

IF COL_LENGTH(N'dbo.vt_petshop_pedido_det', N'FactorConversion') IS NULL
    ALTER TABLE dbo.vt_petshop_pedido_det ADD FactorConversion DECIMAL(18,4) NOT NULL CONSTRAINT DF_vt_petshop_det_Factor DEFAULT (1);
IF COL_LENGTH(N'dbo.vt_petshop_pedido_det', N'PorPaquete') IS NULL
    ALTER TABLE dbo.vt_petshop_pedido_det ADD PorPaquete BIT NOT NULL CONSTRAINT DF_vt_petshop_det_PorPaq DEFAULT (0);
