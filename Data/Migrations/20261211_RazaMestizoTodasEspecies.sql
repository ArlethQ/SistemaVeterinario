-- Asegura la raza 'Mestizo' en todas las especies activas (predeterminadas y por empresa)
INSERT INTO dbo.vt_razas (des_raza, id_especie, estado, idEmpresa)
SELECT 'MESTIZO', e.especie_id, 'A', e.idEmpresa
FROM dbo.vt_especie e
WHERE ISNULL(e.especie_estado, 'A') = 'A'
  AND NOT EXISTS (
      SELECT 1
      FROM dbo.vt_razas r
      WHERE r.id_especie = e.especie_id
        AND ISNULL(r.idEmpresa, -1) = ISNULL(e.idEmpresa, -1)
        AND LTRIM(RTRIM(LOWER(r.des_raza))) = 'mestizo'
  );
GO
