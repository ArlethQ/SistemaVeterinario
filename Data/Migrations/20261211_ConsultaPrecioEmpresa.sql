-- Tabla de precios por empresa para los 3 servicios de consulta predeterminados
IF OBJECT_ID(N'dbo.CONSULTA_PRECIO_EMPRESA', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CONSULTA_PRECIO_EMPRESA (
        IdEmpresa INT NOT NULL,
        NombreConsulta NVARCHAR(120) NOT NULL,
        Precio DECIMAL(18,2) NOT NULL CHECK (Precio >= 0),
        FechaActualizacion DATETIME2 NOT NULL DEFAULT (GETUTCDATE()),
        CONSTRAINT PK_CONSULTA_PRECIO_EMPRESA PRIMARY KEY (IdEmpresa, NombreConsulta)
    );
END;
GO
