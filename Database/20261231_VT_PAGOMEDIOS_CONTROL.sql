-- Ejecutar en la base de veterinaria ANTES de publicar la nueva versión.
-- No modifica saldos, facturas ni compras existentes. Reversible solo mediante una migración revisada.
SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.VT_PAGOMEDIOS_CONTROL', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.VT_PAGOMEDIOS_CONTROL (
        Tipo varchar(20) NOT NULL,
        CompraId uniqueidentifier NOT NULL,
        IdEmpresa int NULL,
        Modo char(1) NOT NULL,
        Monto decimal(18,2) NOT NULL,
        Descripcion nvarchar(250) NOT NULL,
        ValorPersonalizado nvarchar(250) NOT NULL,
        Estado varchar(12) NOT NULL,
        UuidPagomedios uniqueidentifier NULL,
        Referencia nvarchar(150) NULL,
        CreadoUtc datetime2(3) NOT NULL CONSTRAINT DF_VT_PAGO_Creado DEFAULT SYSUTCDATETIME(),
        AplicadoUtc datetime2(3) NULL,
        CONSTRAINT PK_VT_PAGOMEDIOS_CONTROL PRIMARY KEY (Tipo, CompraId),
        CONSTRAINT CK_VT_PAGO_Tipo CHECK (Tipo IN ('Recarga','Suscripcion')),
        CONSTRAINT CK_VT_PAGO_Modo CHECK (Modo IN ('0','1')),
        CONSTRAINT CK_VT_PAGO_Monto CHECK (Monto > 0),
        CONSTRAINT CK_VT_PAGO_Estado CHECK (
            (Estado='Pendiente' AND UuidPagomedios IS NULL AND AplicadoUtc IS NULL)
            OR (Estado='Aplicado' AND UuidPagomedios IS NOT NULL AND AplicadoUtc IS NOT NULL))
    );
    CREATE UNIQUE INDEX UX_VT_PAGO_ModoUuid ON dbo.VT_PAGOMEDIOS_CONTROL(Modo, UuidPagomedios)
        WHERE UuidPagomedios IS NOT NULL;
END
ELSE
BEGIN
    IF COL_LENGTH(N'dbo.VT_PAGOMEDIOS_CONTROL',N'UuidPagomedios') IS NULL
       OR NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.VT_PAGOMEDIOS_CONTROL')
                      AND name=N'UX_VT_PAGO_ModoUuid' AND is_unique=1)
        THROW 51064, 'La tabla existente no tiene el esquema esperado. Revisar antes de continuar.', 1;
END;
COMMIT;
