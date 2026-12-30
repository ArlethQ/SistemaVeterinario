-- Módulo de Feedback (Clínicas + Superadministración)
-- CERO modificaciones a tablas existentes: solo crea tablas nuevas dedicadas.

IF OBJECT_ID(N'dbo.vt_feedback', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_feedback (
        IdFeedback INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_feedback PRIMARY KEY,
        IdEmpresa INT NOT NULL,
        NombreEmpresa NVARCHAR(200) NOT NULL,
        IdLocalidad INT NOT NULL,
        NombreSucursal NVARCHAR(150) NOT NULL,
        IdUsuario INT NOT NULL,
        UsuarioLogin NVARCHAR(100) NOT NULL,
        UsuarioNombre NVARCHAR(150) NOT NULL,
        UsuarioRol NVARCHAR(100) NOT NULL,
        UsuarioCorreo NVARCHAR(200) NULL,
        Categoria VARCHAR(30) NOT NULL,
        Prioridad VARCHAR(20) NOT NULL CONSTRAINT DF_vt_feedback_Prioridad DEFAULT ('NORMAL'),
        ModuloRelacionado NVARCHAR(120) NULL,
        Asunto NVARCHAR(160) NOT NULL,
        Mensaje NVARCHAR(MAX) NOT NULL,
        Estado VARCHAR(20) NOT NULL CONSTRAINT DF_vt_feedback_Estado DEFAULT ('NUEVO'),
        NotaSuperadmin NVARCHAR(1000) NULL,
        IdSuperadminAtendio INT NULL,
        NombreSuperadminAtendio NVARCHAR(150) NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_feedback_FechaCreacion DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaActualizacion DATETIME2 NULL,
        FechaAtencion DATETIME2 NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Fecha')
    CREATE INDEX IX_vt_feedback_Fecha ON dbo.vt_feedback (FechaCreacion DESC, IdFeedback DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Empresa_Usuario')
    CREATE INDEX IX_vt_feedback_Empresa_Usuario ON dbo.vt_feedback (IdEmpresa, IdUsuario, FechaCreacion DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_feedback') AND name = N'IX_vt_feedback_Estado')
    CREATE INDEX IX_vt_feedback_Estado ON dbo.vt_feedback (Estado, FechaCreacion DESC);

IF OBJECT_ID(N'dbo.vt_feedback_seed_log', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_feedback_seed_log (
        Clave VARCHAR(80) NOT NULL CONSTRAINT PK_vt_feedback_seed_log PRIMARY KEY,
        FechaEjecucion DATETIME2 NOT NULL CONSTRAINT DF_vt_feedback_seed_log_Fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
END;
