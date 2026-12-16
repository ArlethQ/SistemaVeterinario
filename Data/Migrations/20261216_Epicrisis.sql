-- Epicrisis de hospitalización: una por orden de atención.
-- Coincide con la tabla ya creada en la base de desarrollo; es idempotente.
IF OBJECT_ID(N'dbo.vt_epicrisis', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_epicrisis (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdOrden int NOT NULL,
        Nhcl int NOT NULL,
        IdEmpresa int NULL,
        ResumenIngreso nvarchar(max) NULL,
        EvolucionHospitalaria nvarchar(max) NULL,
        ProcedimientosRealizados nvarchar(max) NULL,
        TratamientoIntrahospitalario nvarchar(max) NULL,
        Complicaciones nvarchar(max) NULL,
        CondicionEgreso nvarchar(80) NULL,
        IndicacionesAlta nvarchar(max) NULL,
        RecomendacionesDieta nvarchar(max) NULL,
        ProximoControl datetime2 NULL,
        MedicoResponsable nvarchar(150) NULL,
        FechaEgreso datetime2 NULL,
        ObservacionesAdicionales nvarchar(max) NULL,
        IdUsuario int NULL,
        FechaRegistro datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        FechaActualizacion datetime2 NOT NULL DEFAULT (SYSUTCDATETIME())
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_vt_epicrisis_Orden' AND object_id = OBJECT_ID(N'dbo.vt_epicrisis'))
    CREATE UNIQUE INDEX UX_vt_epicrisis_Orden ON dbo.vt_epicrisis (IdOrden);
GO
