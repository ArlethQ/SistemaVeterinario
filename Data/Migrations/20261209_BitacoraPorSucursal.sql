SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.vt_vitacora', N'U') IS NULL OR COL_LENGTH(N'dbo.vt_vitacora', N'idEmpresa') IS NULL
    THROW 51021, 'Aplique primero la migracion 20261208_BitacoraPorEmpresa.', 1;

IF COL_LENGTH(N'dbo.vt_vitacora', N'idLocalidad') IS NULL
    ALTER TABLE dbo.vt_vitacora ADD idLocalidad INT NULL;
