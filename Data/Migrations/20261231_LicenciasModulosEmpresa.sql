-- ============================================================================
-- Migración: Control centralizado de licencias y módulos por empresa
-- Fecha: 2026-12-31
-- IMPORTANTE: SOLO crea tablas nuevas. NO modifica (ALTER/DROP) tablas
--             existentes para mantener 100% intacto el sistema publicado.
-- ============================================================================

SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.vt_empresa_licencia', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_empresa_licencia (
        IdEmpresa INT NOT NULL PRIMARY KEY,
        ModoLicencia VARCHAR(20) NOT NULL CONSTRAINT DF_vt_emp_lic_Modo DEFAULT ('SUSCRIPCION'),
        PlanManual VARCHAR(20) NULL,
        VigenciaManualHasta DATETIME2 NULL,
        Suspendida BIT NOT NULL CONSTRAINT DF_vt_emp_lic_Susp DEFAULT (0),
        MotivoSuspension NVARCHAR(300) NULL,
        OverrideEBravus TINYINT NULL,
        OverridePetshop TINYINT NULL,
        OverridePeluqueria TINYINT NULL,
        OverrideConsultorio TINYINT NULL,
        OverrideClinica TINYINT NULL,
        OverrideHospital TINYINT NULL,
        OverrideAsistenteIa TINYINT NULL,
        CuotaIaMensualManual INT NULL,
        NotasInternas NVARCHAR(500) NULL,
        ActualizadoPor NVARCHAR(150) NULL,
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_emp_lic_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
END;

IF OBJECT_ID(N'dbo.vt_empresa_licencia_historial', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_empresa_licencia_historial (
        IdHistorial INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        IdEmpresa INT NOT NULL,
        Accion NVARCHAR(80) NOT NULL,
        DetalleAnterior NVARCHAR(1000) NULL,
        DetalleNuevo NVARCHAR(1000) NULL,
        Motivo NVARCHAR(300) NULL,
        UsuarioSuperadmin NVARCHAR(150) NOT NULL,
        Fecha DATETIME2 NOT NULL CONSTRAINT DF_vt_emp_lichist_Fec DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );

    CREATE INDEX IX_vt_empresa_licencia_historial_EmpFec
        ON dbo.vt_empresa_licencia_historial (IdEmpresa, Fecha DESC);
END;
