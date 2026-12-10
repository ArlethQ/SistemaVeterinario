SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.Auditoria', N'U') IS NULL
    THROW 51047, 'La tabla dbo.Auditoria debe existir antes de aplicar esta migración.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.Auditoria', N'IdEmpresa') IS NULL
        ALTER TABLE dbo.Auditoria ADD IdEmpresa INT NULL;

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.Auditoria')
          AND name = N'IX_Auditoria_Empresa_Fecha'
    )
        EXEC(N'CREATE INDEX IX_Auditoria_Empresa_Fecha
               ON dbo.Auditoria (IdEmpresa, Fecha DESC, IdAuditoria DESC);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
