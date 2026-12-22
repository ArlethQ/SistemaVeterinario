-- Costo de laboratorio e imagenología enviados a terceros.
-- Solo agrega estructura: no modifica precios, facturas ni asientos existentes.
IF COL_LENGTH('dbo.PRODUCTO', 'COSTO_SERVICIO') IS NULL
    ALTER TABLE dbo.PRODUCTO
    ADD COSTO_SERVICIO DECIMAL(18,2) NOT NULL
        CONSTRAINT DF_PRODUCTO_COSTO_SERVICIO DEFAULT (0);
GO

-- Exámenes vendidos que cubre cada factura de compra del laboratorio externo.
-- CodLinea es la línea de DETALLEFACTURA: un examen vendido pertenece a una sola compra.
IF OBJECT_ID(N'dbo.COMPRA_EXAMEN_EXTERNO', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.COMPRA_EXAMEN_EXTERNO (
        CodLinea INT NOT NULL CONSTRAINT PK_COMPRA_EXAMEN_EXTERNO PRIMARY KEY,
        CodCompra INT NOT NULL,
        IdEmpresa INT NOT NULL,
        CostoEstimado DECIMAL(18,2) NOT NULL,
        CostoReal DECIMAL(18,2) NOT NULL,
        IdUsuario INT NOT NULL,
        Fecha DATETIME2 NOT NULL CONSTRAINT DF_COMPRA_EXAMEN_EXTERNO_Fecha DEFAULT (SYSDATETIME())
    );
    CREATE INDEX IX_COMPRA_EXAMEN_EXTERNO_Compra ON dbo.COMPRA_EXAMEN_EXTERNO (CodCompra);
END;
GO
