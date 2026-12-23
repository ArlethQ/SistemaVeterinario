-- Costo de laboratorio e imagenología enviados a terceros.
-- Solo agrega estructura: no modifica precios, facturas ni asientos existentes.
IF COL_LENGTH('dbo.PRODUCTO', 'COSTO_SERVICIO') IS NULL
    ALTER TABLE dbo.PRODUCTO
    ADD COSTO_SERVICIO DECIMAL(18,2) NOT NULL
        CONSTRAINT DF_PRODUCTO_COSTO_SERVICIO DEFAULT (0);
GO
