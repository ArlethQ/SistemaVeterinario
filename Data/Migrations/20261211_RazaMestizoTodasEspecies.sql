-- Asegura la raza 'MESTIZO' en todas las especies activas (excepto Exóticos) y pasa las razas a mayúsculas
UPDATE dbo.vt_razas
SET des_raza = UPPER(des_raza)
WHERE des_raza IS NOT NULL;
GO

DELETE r
FROM dbo.vt_razas r
INNER JOIN dbo.vt_especie e ON e.especie_id = r.id_especie
WHERE LTRIM(RTRIM(LOWER(e.especie_descripcion))) LIKE 'exotic%'
  AND LTRIM(RTRIM(LOWER(r.des_raza))) = 'mestizo';
GO

INSERT INTO dbo.vt_razas (des_raza, id_especie, estado, idEmpresa)
SELECT 'MESTIZO', e.especie_id, 'A', e.idEmpresa
FROM dbo.vt_especie e
WHERE ISNULL(e.especie_estado, 'A') = 'A'
  AND LTRIM(RTRIM(LOWER(e.especie_descripcion))) NOT LIKE 'exotic%'
  AND NOT EXISTS (
      SELECT 1
      FROM dbo.vt_razas r
      WHERE r.id_especie = e.especie_id
        AND ISNULL(r.idEmpresa, -1) = ISNULL(e.idEmpresa, -1)
        AND LTRIM(RTRIM(LOWER(r.des_raza))) = 'mestizo'
  );
GO
