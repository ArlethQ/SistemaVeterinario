-- Módulo de Soporte Técnico (Solo Admins de Clínica + Superadministración)
-- CERO modificaciones a tablas existentes: solo crea tablas nuevas dedicadas.

IF OBJECT_ID(N'dbo.vt_soporte_config', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_soporte_config (
        IdConfig INT NOT NULL CONSTRAINT PK_vt_soporte_config PRIMARY KEY,
        WhatsappNumero VARCHAR(25) NOT NULL CONSTRAINT DF_vt_soporte_cfg_wa DEFAULT ('593958617913'),
        CorreoSoporte NVARCHAR(200) NOT NULL CONSTRAINT DF_vt_soporte_cfg_mail DEFAULT (N'soporte@numericasoftware.com'),
        HorarioAtencion NVARCHAR(160) NOT NULL CONSTRAINT DF_vt_soporte_cfg_hor DEFAULT (N'Lunes a Viernes 09:00 - 18:00'),
        NotificarPorCorreo BIT NOT NULL CONSTRAINT DF_vt_soporte_cfg_notif DEFAULT (1),
        FechaActualizacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_cfg_fecha DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
END;

IF NOT EXISTS (SELECT 1 FROM dbo.vt_soporte_config WHERE IdConfig = 1)
BEGIN
    INSERT INTO dbo.vt_soporte_config (IdConfig, WhatsappNumero, CorreoSoporte, HorarioAtencion, NotificarPorCorreo)
    VALUES (1, '593958617913', N'soporte@numericasoftware.com', N'Lunes a Viernes 09:00 - 18:00', 1);
END;

IF OBJECT_ID(N'dbo.vt_soporte_ticket', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_soporte_ticket (
        IdTicket INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_ticket PRIMARY KEY,
        Codigo VARCHAR(20) NOT NULL,
        IdEmpresa INT NOT NULL,
        NombreEmpresa NVARCHAR(200) NOT NULL,
        PlanEmpresa NVARCHAR(60) NULL,
        IdLocalidad INT NOT NULL,
        NombreSucursal NVARCHAR(150) NOT NULL,
        IdUsuarioCreador INT NOT NULL,
        UsuarioLogin NVARCHAR(100) NOT NULL,
        UsuarioNombre NVARCHAR(150) NOT NULL,
        UsuarioCorreo NVARCHAR(200) NULL,
        UsuarioTelefono NVARCHAR(40) NULL,
        Categoria VARCHAR(30) NOT NULL,
        Prioridad VARCHAR(20) NOT NULL CONSTRAINT DF_vt_soporte_ticket_prio DEFAULT ('NORMAL'),
        ModuloRelacionado NVARCHAR(120) NULL,
        Asunto NVARCHAR(180) NOT NULL,
        Estado VARCHAR(25) NOT NULL CONSTRAINT DF_vt_soporte_ticket_est DEFAULT ('ABIERTO'),
        IdSuperadminAsignado INT NULL,
        NombreSuperadminAsignado NVARCHAR(150) NULL,
        SinLeerSuperadmin BIT NOT NULL CONSTRAINT DF_vt_soporte_ticket_ulsa DEFAULT (1),
        SinLeerCliente BIT NOT NULL CONSTRAINT DF_vt_soporte_ticket_ulcl DEFAULT (0),
        UltimoMensajeResumen NVARCHAR(220) NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_ticket_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaUltimoMensaje DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_ticket_fult DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME())),
        FechaCierre DATETIME2 NULL
    );
END;

IF OBJECT_ID(N'dbo.vt_soporte_mensaje', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_soporte_mensaje (
        IdMensaje INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_mensaje PRIMARY KEY,
        IdTicket INT NOT NULL CONSTRAINT FK_vt_soporte_mensaje_ticket FOREIGN KEY REFERENCES dbo.vt_soporte_ticket(IdTicket) ON DELETE CASCADE,
        EsSuperadmin BIT NOT NULL CONSTRAINT DF_vt_soporte_msg_sa DEFAULT (0),
        EsNotaInterna BIT NOT NULL CONSTRAINT DF_vt_soporte_msg_ni DEFAULT (0),
        IdAutor INT NOT NULL,
        AutorNombre NVARCHAR(150) NOT NULL,
        AutorLogin NVARCHAR(100) NOT NULL,
        Mensaje NVARCHAR(MAX) NOT NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_msg_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
END;

IF OBJECT_ID(N'dbo.vt_soporte_adjunto', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_soporte_adjunto (
        IdAdjunto INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_soporte_adjunto PRIMARY KEY,
        IdTicket INT NOT NULL CONSTRAINT FK_vt_soporte_adj_ticket FOREIGN KEY REFERENCES dbo.vt_soporte_ticket(IdTicket),
        IdMensaje INT NOT NULL CONSTRAINT FK_vt_soporte_adj_mensaje FOREIGN KEY REFERENCES dbo.vt_soporte_mensaje(IdMensaje) ON DELETE CASCADE,
        IdEmpresa INT NOT NULL,
        NombreArchivo NVARCHAR(255) NOT NULL,
        MimeType VARCHAR(80) NOT NULL,
        TamanoBytes INT NOT NULL,
        Contenido VARBINARY(MAX) NOT NULL,
        FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_soporte_adj_fcrea DEFAULT (DATEADD(hour, -5, SYSUTCDATETIME()))
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_Empresa')
    CREATE INDEX IX_vt_soporte_ticket_Empresa ON dbo.vt_soporte_ticket (IdEmpresa, FechaUltimoMensaje DESC, IdTicket DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_Estado')
    CREATE INDEX IX_vt_soporte_ticket_Estado ON dbo.vt_soporte_ticket (Estado, Prioridad, FechaUltimoMensaje DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_SinLeerSA')
    CREATE INDEX IX_vt_soporte_ticket_SinLeerSA ON dbo.vt_soporte_ticket (SinLeerSuperadmin) WHERE SinLeerSuperadmin = 1;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_ticket') AND name = N'IX_vt_soporte_ticket_SinLeerCli')
    CREATE INDEX IX_vt_soporte_ticket_SinLeerCli ON dbo.vt_soporte_ticket (IdEmpresa, IdUsuarioCreador, SinLeerCliente) WHERE SinLeerCliente = 1;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_mensaje') AND name = N'IX_vt_soporte_mensaje_Ticket')
    CREATE INDEX IX_vt_soporte_mensaje_Ticket ON dbo.vt_soporte_mensaje (IdTicket, FechaCreacion ASC, IdMensaje ASC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_soporte_adjunto') AND name = N'IX_vt_soporte_adjunto_Mensaje')
    CREATE INDEX IX_vt_soporte_adjunto_Mensaje ON dbo.vt_soporte_adjunto (IdMensaje, IdAdjunto ASC);
