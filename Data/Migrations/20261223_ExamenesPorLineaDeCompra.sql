-- Une cada producto de la factura del laboratorio con los exámenes vendidos que cobra.
-- Reemplaza a COMPRA_EXAMEN_EXTERNO, que solo admitía una compra por examen.
IF OBJECT_ID(N'dbo.COMPRA_EXAMEN_LINEA', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.COMPRA_EXAMEN_LINEA (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_COMPRA_EXAMEN_LINEA PRIMARY KEY,
        CodCompra INT NOT NULL,
        CodLineaCompra INT NOT NULL,   -- COMPRASDETALLEFAC.codLinea
        CodLinea INT NOT NULL,         -- DETALLEFACTURA.codlinea (examen vendido)
        IdEmpresa INT NOT NULL,
        Cantidad DECIMAL(18,4) NOT NULL CONSTRAINT CK_COMPRA_EXAMEN_LINEA_Cantidad CHECK (Cantidad > 0),
        CostoEstimado DECIMAL(18,2) NOT NULL,
        CostoReal DECIMAL(18,2) NOT NULL,
        IdUsuario INT NOT NULL,
        Fecha DATETIME2 NOT NULL CONSTRAINT DF_COMPRA_EXAMEN_LINEA_Fecha DEFAULT (SYSDATETIME()),
        CONSTRAINT UQ_COMPRA_EXAMEN_LINEA UNIQUE (CodLineaCompra, CodLinea)
    );
    CREATE INDEX IX_COMPRA_EXAMEN_LINEA_Compra ON dbo.COMPRA_EXAMEN_LINEA (CodCompra);
    CREATE INDEX IX_COMPRA_EXAMEN_LINEA_Examen ON dbo.COMPRA_EXAMEN_LINEA (CodLinea);
END;
GO

-- La tabla anterior se elimina únicamente si está vacía.
IF OBJECT_ID(N'dbo.COMPRA_EXAMEN_EXTERNO', N'U') IS NOT NULL
    EXEC(N'IF NOT EXISTS (SELECT 1 FROM dbo.COMPRA_EXAMEN_EXTERNO) DROP TABLE dbo.COMPRA_EXAMEN_EXTERNO;');
GO
