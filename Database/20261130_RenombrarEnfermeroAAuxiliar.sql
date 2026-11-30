-- Renombrar rol y registros de Enfermero/Enfermera a Auxiliar (idempotente)
SET XACT_ABORT ON;
BEGIN TRANSACTION;

UPDATE dbo.vt_tipos_usuarios
SET tipuser_descripcion = 'Auxiliar'
WHERE tipuser_numero = 11
  AND UPPER(LTRIM(RTRIM(ISNULL(tipuser_descripcion, '')))) IN ('ENFERMERIA', 'ENFERMERÍA', 'ENFERMERO', 'ENFERMERA', 'ENFERMERO/A', 'ENFERMERA/O');

UPDATE dbo.qvt_productosUtilizados
SET funcion = 'Auxiliar'
WHERE UPPER(LTRIM(RTRIM(ISNULL(funcion, '')))) IN ('ENFERMERO', 'ENFERMERA', 'ENFERMERO/A', 'ENFERMERA/O');

UPDATE dbo.hvt_cabMonitoreoMedBC
SET funcion = 'Auxiliar'
WHERE UPPER(LTRIM(RTRIM(ISNULL(funcion, '')))) IN ('ENFERMERO', 'ENFERMERA', 'ENFERMERO/A', 'ENFERMERA/O');

UPDATE dbo.vt_usuarios
SET user_nombre = 'Auxiliar'
WHERE UPPER(LTRIM(RTRIM(ISNULL(user_nombre, '')))) = 'ENFERMERO';

UPDATE dbo.vt_menuDinamico
SET descripcion = 'Atención auxiliar'
WHERE UPPER(LTRIM(RTRIM(ISNULL(descripcion, '')))) IN ('ENFERMERIA', 'ENFERMERÍA');

UPDATE dbo.vt_menuDinamico
SET descripcion = 'Kardex auxiliar'
WHERE UPPER(LTRIM(RTRIM(ISNULL(descripcion, '')))) IN ('KARDEX ENFERMERIA', 'KARDEX ENFERMERÍA');

COMMIT TRANSACTION;
