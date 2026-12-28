-- Recargas y saldo de OpenAI, para la pantalla Consumo de IA (superadministración).
-- Idempotente: se puede ejecutar más de una vez. No modifica datos existentes.

IF OBJECT_ID('dbo.vt_ia_saldo', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_ia_saldo (
        IdMovimiento   INT IDENTITY(1,1) PRIMARY KEY,
        Tipo           VARCHAR(10) NOT NULL CHECK (Tipo IN ('RECARGA', 'SALDO')), -- SALDO: el que muestra OpenAI en ese momento
        MontoUsd       DECIMAL(10,2) NOT NULL CHECK (MontoUsd >= 0),
        Nota           NVARCHAR(200) NULL,
        IdUsuario      INT NOT NULL,
        NombreUsuario  NVARCHAR(160) NULL,
        Fecha          DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Anulado        BIT NOT NULL DEFAULT 0
    );
END;
