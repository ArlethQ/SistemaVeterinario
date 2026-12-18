-- Script idempotente para las tablas del Asistente IA en e-ForVets (VeterinariaFacturacion)
-- Referencia: docs/PLAN_ASISTENTE_IA.md (Sección 3)

IF OBJECT_ID('dbo.vt_ia_conversaciones', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_ia_conversaciones (
        IdConversacion     BIGINT IDENTITY(1,1) PRIMARY KEY,
        IdEmpresa          INT NOT NULL,
        IdSucursal         INT NULL,
        IdUsuario          INT NOT NULL,
        Titulo             NVARCHAR(160) NULL,
        RutaOrigen         NVARCHAR(200) NULL,
        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        FechaUltimaAct     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Activa             BIT NOT NULL DEFAULT 1
    );
    CREATE INDEX IX_vt_ia_conv_empresa_usuario
        ON dbo.vt_ia_conversaciones (IdEmpresa, IdUsuario, Activa, FechaUltimaAct DESC);
END;

IF OBJECT_ID('dbo.vt_ia_mensajes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_ia_mensajes (
        IdMensaje          BIGINT IDENTITY(1,1) PRIMARY KEY,
        IdConversacion     BIGINT NOT NULL FOREIGN KEY REFERENCES dbo.vt_ia_conversaciones(IdConversacion),
        IdEmpresa          INT NOT NULL,
        Rol                VARCHAR(20) NOT NULL, -- 'user' | 'assistant' | 'tool'
        Contenido          NVARCHAR(MAX) NULL,
        ToolName           NVARCHAR(100) NULL,
        ToolPayloadJson    NVARCHAR(MAX) NULL,
        AccionEstado       VARCHAR(20) NULL,     -- NULL | 'PENDIENTE' | 'CONFIRMADA' | 'CANCELADA' | 'ERROR'
        Modelo             NVARCHAR(60) NULL,
        PromptTokens       INT NULL,
        CompletionTokens   INT NULL,
        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_vt_ia_msg_conv
        ON dbo.vt_ia_mensajes (IdConversacion, IdMensaje);
    CREATE INDEX IX_vt_ia_msg_empresa_fecha
        ON dbo.vt_ia_mensajes (IdEmpresa, FechaCreacion DESC);
END;

-- Limpieza: las filas de herramientas ('tool') no son acciones confirmables;
-- versiones anteriores las guardaban como PENDIENTE.
IF OBJECT_ID('dbo.vt_ia_mensajes', 'U') IS NOT NULL
    UPDATE dbo.vt_ia_mensajes
    SET AccionEstado = NULL
    WHERE Rol = 'tool' AND AccionEstado IS NOT NULL;
