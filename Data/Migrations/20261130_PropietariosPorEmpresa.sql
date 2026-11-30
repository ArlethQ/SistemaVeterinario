SET XACT_ABORT ON;

IF DB_NAME() <> N'VeterinariaFacturacion'
    THROW 51010, 'Base de datos inesperada.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.vt_usuarios WHERE LOWER(RTRIM(user_login)) = 'admin' AND idEmpresa = 1000001 AND user_estado = 'A')
       OR NOT EXISTS (SELECT 1 FROM dbo.vt_usuarios WHERE LOWER(RTRIM(user_login)) = 'am' AND idEmpresa = 1000002 AND user_estado = 'A')
        THROW 51011, 'La asignacion de empresas a admin y AM cambio.', 1;

    IF COL_LENGTH(N'dbo.vt_clientes', N'idEmpresa') IS NULL
        ALTER TABLE dbo.vt_clientes ADD idEmpresa INT NULL;

    EXEC sys.sp_executesql N'
        IF EXISTS (
            SELECT 1 FROM dbo.vt_pacientes p
            JOIN dbo.vt_clientes c ON c.pa_codigo = p.mas_idcliente
            JOIN dbo.vt_ordenAtencion o ON o.ordenAten_nhcl = p.mas_nhcl
            LEFT JOIN dbo.vt_localidades l ON l.loc_id = o.ordenAten_idlocalidad
            WHERE c.idEmpresa IS NULL AND (l.idEmpresa IS NULL OR l.idEmpresa <> 1000001)
        )
            THROW 51012, ''Hay propietarios sin asignar con ordenes fuera de la empresa historica.'', 1;

        UPDATE dbo.vt_clientes
        SET idEmpresa = 1000001
        WHERE idEmpresa IS NULL;
    ';

    IF OBJECT_ID(N'dbo.FK_vt_clientes_EMPRESA', N'F') IS NULL
        ALTER TABLE dbo.vt_clientes WITH CHECK
            ADD CONSTRAINT FK_vt_clientes_EMPRESA FOREIGN KEY (idEmpresa) REFERENCES dbo.EMPRESA(idEmpresa);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_clientes') AND name = N'IX_vt_clientes_idEmpresa')
        EXEC(N'CREATE INDEX IX_vt_clientes_idEmpresa ON dbo.vt_clientes (idEmpresa, pa_codigo);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
