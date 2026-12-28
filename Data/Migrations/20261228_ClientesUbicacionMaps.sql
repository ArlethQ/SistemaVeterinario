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
