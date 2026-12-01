SET XACT_ABORT ON;
SET NOCOUNT ON;

IF DB_NAME() <> N'VeterinariaFacturacion'
    THROW 51020, 'Ejecute esta migracion en VeterinariaFacturacion.', 1;

IF COL_LENGTH('dbo.PROVEEDORES', 'idEmpresa') IS NULL
    ALTER TABLE dbo.PROVEEDORES ADD idEmpresa int NULL;
GO

IF DB_NAME() <> N'VeterinariaFacturacion'
    THROW 51020, 'Ejecute esta migracion en VeterinariaFacturacion.', 1;

-- Un proveedor histórico solo se asigna si su identificación tiene una única empresa comprobable.
-- Los proveedores compartidos o sin cliente vinculado requieren revisión de su titularidad.
;WITH EmpresaPorIdentificacion AS (
    SELECT NumeroIdentificacion, MIN(idEmpresa) AS IdEmpresa
    FROM dbo.CLIENTES
    WHERE NULLIF(LTRIM(RTRIM(NumeroIdentificacion)), '') IS NOT NULL
    GROUP BY NumeroIdentificacion
    HAVING COUNT(DISTINCT idEmpresa) = 1
       AND COUNT(idEmpresa) = COUNT(*)
)
UPDATE p
SET p.idEmpresa = e.IdEmpresa
FROM dbo.PROVEEDORES p
JOIN EmpresaPorIdentificacion e ON e.NumeroIdentificacion = p.ruc
WHERE p.idEmpresa IS NULL;