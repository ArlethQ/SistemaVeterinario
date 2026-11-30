SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'VeterinariaFacturacion'
    THROW 51020, 'Ejecute esta migracion en VeterinariaFacturacion.', 1;

-- Cambiar a 1 para aplicar la lista revisada.
DECLARE @Aplicar bit = 0;
DECLARE @Tablas TABLE (
    ObjectId int PRIMARY KEY,
    Esquema sysname NOT NULL,
    Tabla sysname NOT NULL
);

INSERT INTO @Tablas (ObjectId, Esquema, Tabla)
SELECT t.object_id, SCHEMA_NAME(t.schema_id), t.name
FROM sys.tables AS t
WHERE t.is_ms_shipped = 0
  AND NOT EXISTS (
      SELECT 1 FROM sys.columns AS c
      WHERE c.object_id = t.object_id AND LOWER(c.name) = N'idempresa'
  );

SELECT Esquema, Tabla FROM @Tablas ORDER BY Esquema, Tabla;
IF @Aplicar = 0 RETURN;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Sql nvarchar(max);
    DECLARE @Esquema sysname;
    DECLARE @Tabla sysname;

    WHILE EXISTS (SELECT 1 FROM @Tablas)
    BEGIN
        SELECT TOP (1) @Esquema = Esquema, @Tabla = Tabla
        FROM @Tablas ORDER BY Esquema, Tabla;

        SET @Sql = N'ALTER TABLE ' + QUOTENAME(@Esquema) + N'.' + QUOTENAME(@Tabla)
                 + N' ADD idEmpresa int NULL;';
        EXEC sys.sp_executesql @Sql;

        DELETE FROM @Tablas WHERE Esquema = @Esquema AND Tabla = @Tabla;
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
