namespace Simetric.Services.EContax;

public static class MatrizEmpresa
{
    // El prefijo clínico es opcional y admite dos caracteres. El código de establecimiento queda en SUCURSAL.
    public const string RegistrarLocalidadSql = """
        INSERT dbo.vt_localidades
            (loc_descripcion, loc_direccion, loc_telefono, loc_ruc, loc_administrador,
             loc_estado, loc_nom_empresa, loc_prefijo, loc_region, idCiudad, prov_id, idEmpresa, idSucursal)
        SELECT s.nombre, COALESCE(NULLIF(s.direccion, ''), 'Por configurar'), '',
               COALESCE(e.ruc, ''), '', 'A', LEFT(e.nombre, 150), NULL, '',
               ubicacion.id_Ciudad, ubicacion.prov_id, e.idEmpresa, s.idSucursal
        FROM dbo.EMPRESA e
        JOIN dbo.SUCURSAL s ON s.idEmpresa = e.idEmpresa
        CROSS JOIN (
            SELECT TOP (1) c.id_Ciudad, p.prov_id
            FROM dbo.vt_ciudad c JOIN dbo.vt_provincias p ON p.prov_id = c.id_provincia
            ORDER BY p.prov_id, c.id_Ciudad
        ) ubicacion
        WHERE e.idEmpresa = @EmpresaMatriz AND e.estado = 1
          AND s.idSucursal = 1 AND s.nombre = 'Matriz' AND s.codigo = '001' AND s.estado = 1
          AND NOT EXISTS (
              SELECT 1 FROM dbo.vt_localidades l WITH (UPDLOCK, HOLDLOCK)
              WHERE l.idEmpresa = e.idEmpresa AND l.idSucursal = s.idSucursal
          );
        """;
}
