SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.vt_pisos', N'U') IS NULL OR OBJECT_ID(N'dbo.vt_consultorios', N'U') IS NULL
    THROW 51043, 'Ejecute esta migracion en la base veterinaria con las tablas clinicas instaladas.', 1;

DECLARE @EmpresaHistorica int = 1000001;
IF NOT EXISTS (SELECT 1 FROM dbo.EMPRESA WHERE idEmpresa = @EmpresaHistorica AND estado = 1)
    THROW 51044, 'La empresa historica 1000001 no existe o esta inactiva.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.vt_pisos', N'idEmpresa') IS NULL
        ALTER TABLE dbo.vt_pisos ADD idEmpresa int NULL;
    IF COL_LENGTH(N'dbo.vt_consultorios', N'idEmpresa') IS NULL
        ALTER TABLE dbo.vt_consultorios ADD idEmpresa int NULL;

    EXEC sys.sp_executesql N'
        UPDATE p SET idEmpresa = @Empresa
        FROM dbo.vt_pisos p JOIN dbo.vt_localidades l ON l.loc_id = p.piso_localidad
        WHERE (p.idEmpresa IS NULL OR p.idEmpresa = 0) AND l.idEmpresa = @Empresa;

        UPDATE c SET idEmpresa = @Empresa
        FROM dbo.vt_consultorios c JOIN dbo.vt_pisos p ON p.piso_id = c.cons_piso
        WHERE (c.idEmpresa IS NULL OR c.idEmpresa = 0) AND p.idEmpresa = @Empresa;',
        N'@Empresa int', @EmpresaHistorica;

    IF OBJECT_ID(N'dbo.vt_jaulas', N'U') IS NOT NULL
    BEGIN
        IF COL_LENGTH(N'dbo.vt_jaulas', N'idEmpresa') IS NULL
            ALTER TABLE dbo.vt_jaulas ADD idEmpresa int NULL;

        EXEC sys.sp_executesql N'
            UPDATE j SET idEmpresa = @Empresa
            FROM dbo.vt_jaulas j
            JOIN dbo.vt_pisos p ON p.piso_id = j.jau_piso AND p.piso_localidad = j.jau_localidad
            JOIN dbo.vt_consultorios c ON c.cons_id = j.jau_consultorio AND c.cons_piso = p.piso_id
            WHERE (j.idEmpresa IS NULL OR j.idEmpresa = 0) AND p.idEmpresa = @Empresa AND c.idEmpresa = @Empresa;',
            N'@Empresa int', @EmpresaHistorica;
    END;

    IF OBJECT_ID(N'dbo.vt_lab_perfiles', N'U') IS NOT NULL
    BEGIN
        IF COL_LENGTH(N'dbo.vt_lab_perfiles', N'idEmpresa') IS NULL
            ALTER TABLE dbo.vt_lab_perfiles ADD idEmpresa int NULL;

        EXEC sys.sp_executesql N'
            UPDATE dbo.vt_lab_perfiles SET idEmpresa = @Empresa WHERE idEmpresa IS NULL OR idEmpresa = 0;',
            N'@Empresa int', @EmpresaHistorica;

        IF OBJECT_ID(N'dbo.vt_lab_perfil_detalle', N'U') IS NOT NULL
        BEGIN
            IF COL_LENGTH(N'dbo.vt_lab_perfil_detalle', N'idEmpresa') IS NULL
                ALTER TABLE dbo.vt_lab_perfil_detalle ADD idEmpresa int NULL;

            EXEC sys.sp_executesql N'
                UPDATE d SET idEmpresa = @Empresa
                FROM dbo.vt_lab_perfil_detalle d JOIN dbo.vt_lab_perfiles p ON p.id = d.id_perfil
                WHERE (d.idEmpresa IS NULL OR d.idEmpresa = 0) AND p.idEmpresa = @Empresa;',
                N'@Empresa int', @EmpresaHistorica;
        END;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
