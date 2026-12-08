SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.vt_vitacora', N'U') IS NULL
    THROW 51020, 'Ejecute esta migracion en la base de datos veterinaria.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.vt_vitacora', N'idEmpresa') IS NULL
        ALTER TABLE dbo.vt_vitacora ADD idEmpresa int NULL;

    -- La empresa del usuario permite recuperar el historial con un autor identificado.
    -- Si el evento referencia una orden, su empresa también debe coincidir.
    EXEC sys.sp_executesql N'
        UPDATE v SET idEmpresa = autor.idEmpresa
        FROM dbo.vt_vitacora v
        INNER JOIN dbo.vt_usuarios autor ON autor.user_numero = v.vit_idUser
        INNER JOIN dbo.EMPRESA empresa ON empresa.idEmpresa = autor.idEmpresa
        CROSS APPLY (VALUES (CHARINDEX(''orden #'', LOWER(v.vit_detalle)))) marca(Posicion)
        CROSS APPLY (VALUES (SUBSTRING(v.vit_detalle, marca.Posicion + LEN(''orden #''), 32))) referencia(Texto)
        LEFT JOIN dbo.vt_ordenAtencion orden ON marca.Posicion > 0
            AND orden.ordenAten_id = TRY_CONVERT(int, LEFT(referencia.Texto,
                PATINDEX(''%[^0-9]%'', CONCAT(referencia.Texto, '' '')) - 1))
        LEFT JOIN dbo.vt_localidades sede ON sede.loc_id = orden.ordenAten_idlocalidad
        WHERE v.idEmpresa IS NULL
          AND (marca.Posicion = 0 OR (orden.ordenAten_id IS NOT NULL
              AND COALESCE(orden.idEmpresa, sede.idEmpresa) = autor.idEmpresa));';

    IF NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.vt_vitacora') AND name = N'IX_vt_vitacora_Empresa_Fecha'
    )
        EXEC(N'CREATE INDEX IX_vt_vitacora_Empresa_Fecha
               ON dbo.vt_vitacora (idEmpresa, vit_idFechaMod DESC, vit_id DESC);');

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
