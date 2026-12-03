SET XACT_ABORT ON;
SET NOCOUNT ON;

IF DB_NAME() <> N'VeterinariaFacturacion'
    THROW 51020, 'Ejecute esta migracion en VeterinariaFacturacion.', 1;

BEGIN TRANSACTION;

-- Completa el vínculo fiscal técnico usando la sucursal contable ya registrada.
-- Las discrepancias quedan visibles en el diagnóstico y requieren una decisión.
UPDATE t
SET IdEmpresa = l.idEmpresa,
    IdSucursal = l.idSucursal,
    FechaActualizacion = SYSUTCDATETIME()
FROM dbo.VeterinariaFacturacionTenant t
JOIN dbo.vt_localidades l ON l.loc_id = t.IdLocalidad
JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal
WHERE (t.IdEmpresa IS NULL OR t.IdSucursal IS NULL)
  AND (t.IdEmpresa IS NULL OR t.IdEmpresa = l.idEmpresa)
  AND (t.IdSucursal IS NULL OR t.IdSucursal = l.idSucursal)
  AND t.IdUsuarioFacturacion = 1000000 + l.loc_id;

INSERT INTO dbo.VeterinariaFacturacionTenant
    (IdLocalidad, IdUsuarioFacturacion, IdEmpresa, IdSucursal, Estado)
SELECT l.loc_id, u.IdUsuario, l.idEmpresa, l.idSucursal, 1
FROM dbo.vt_localidades l
JOIN dbo.EMPRESA e ON e.idEmpresa = l.idEmpresa AND e.estado = 1
JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal AND s.estado = 1
JOIN dbo.Usuarios u ON u.IdUsuario = 1000000 + l.loc_id
    AND u.Email = CONCAT('facturacion-localidad-', CONVERT(int, l.loc_id), '@local.invalid')
    AND u.Estado = 1 AND u.CuentaBloqueada = 1
WHERE ISNULL(l.loc_estado, 'A') = 'A'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.VeterinariaFacturacionTenant t WITH (UPDLOCK, HOLDLOCK)
      WHERE t.IdLocalidad = l.loc_id OR t.IdUsuarioFacturacion = u.IdUsuario);

COMMIT TRANSACTION;

SELECT l.loc_id AS Localidad, l.loc_descripcion AS Nombre,
       l.idEmpresa AS EmpresaClinica, l.idSucursal AS SucursalContable,
       t.IdEmpresa AS EmpresaFiscal, t.IdSucursal AS SucursalFiscal,
       CASE
           WHEN s.idSucursal IS NULL THEN N'Sin sucursal contable válida'
           WHEN t.IdLocalidad IS NULL THEN N'Sin vínculo fiscal'
           WHEN t.IdEmpresa = l.idEmpresa AND t.IdSucursal = l.idSucursal THEN N'Vinculado'
           ELSE N'Revisar vínculo fiscal'
       END AS EstadoVinculo
FROM dbo.vt_localidades l
LEFT JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal
LEFT JOIN dbo.VeterinariaFacturacionTenant t ON t.IdLocalidad = l.loc_id
WHERE ISNULL(l.loc_estado, 'A') = 'A'
ORDER BY l.idEmpresa, l.loc_id;

SELECT u.user_numero AS Usuario, l.loc_id AS Localidad,
       u.idEmpresa AS EmpresaUsuario, l.idEmpresa AS EmpresaLocalidad
FROM dbo.vt_usuarioLocalidades a
JOIN dbo.vt_usuarios u ON u.user_numero = a.ul_idUsuario AND u.user_estado = 'A'
JOIN dbo.vt_localidades l ON l.loc_id = a.ul_idLocalidad AND ISNULL(l.loc_estado, 'A') = 'A'
WHERE ISNULL(a.ul_estado, 'A') = 'A'
  AND (u.idEmpresa <> l.idEmpresa
       OR (u.idEmpresa IS NULL AND l.idEmpresa IS NOT NULL)
       OR (u.idEmpresa IS NOT NULL AND l.idEmpresa IS NULL))
ORDER BY u.user_numero, l.loc_id;
