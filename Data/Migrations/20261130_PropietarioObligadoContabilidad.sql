IF COL_LENGTH(N'dbo.vt_clientes', N'pa_tipopersona') IS NULL
    ALTER TABLE dbo.vt_clientes ADD pa_tipopersona VARCHAR(50) NULL;

IF COL_LENGTH(N'dbo.vt_clientes', N'pa_obligadocontabilidad') IS NULL
    ALTER TABLE dbo.vt_clientes ADD pa_obligadocontabilidad BIT NULL;
