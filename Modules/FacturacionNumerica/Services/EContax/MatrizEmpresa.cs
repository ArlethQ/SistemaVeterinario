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

    public const string PrepararContabilidadSql = RegistrarLocalidadSql + "\n" + """
        DECLARE @LocalidadMatriz int, @TitularContable int;
        SELECT TOP (1) @LocalidadMatriz=CONVERT(int,l.loc_id), @TitularContable=e.IdTitular
        FROM dbo.vt_localidades l
        JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal
        WHERE l.idEmpresa=@EmpresaMatriz AND l.idSucursal=1 AND s.estado=1
          AND ISNULL(l.loc_estado,'A')='A'
        ORDER BY l.loc_id;

        IF @LocalidadMatriz IS NULL
            THROW 51014, 'La empresa debe tener una sucursal Matriz activa.', 1;

        IF @TitularContable IS NULL
        BEGIN
            SET @TitularContable=1000000+@LocalidadMatriz;
            DECLARE @CorreoTecnico nvarchar(200)=CONCAT('facturacion-localidad-',@LocalidadMatriz,'@local.invalid');
            IF NOT EXISTS (SELECT 1 FROM dbo.Usuarios WITH (UPDLOCK,HOLDLOCK) WHERE IdUsuario=@TitularContable)
            BEGIN
                SET IDENTITY_INSERT dbo.Usuarios ON;
                BEGIN TRY
                    INSERT INTO dbo.Usuarios
                        (IdUsuario,Nombres,Apellidos,NombreEmpresa,Email,PasswordHash,CuentaBloqueada,
                         FechaCreacion,Estado,ClaveTemporal,SaldoDocumentos,idEmpresa)
                    SELECT @TitularContable,N'Matriz',N'',nombre,@CorreoTecnico,
                           CONVERT(nvarchar(128),HASHBYTES('SHA2_512',CONVERT(nvarchar(36),NEWID())),2),
                           1,GETDATE(),1,1,0,idEmpresa
                    FROM dbo.EMPRESA WHERE idEmpresa=@EmpresaMatriz;
                    SET IDENTITY_INSERT dbo.Usuarios OFF;
                END TRY
                BEGIN CATCH
                    SET IDENTITY_INSERT dbo.Usuarios OFF;
                    THROW;
                END CATCH;
            END;

            IF NOT EXISTS (SELECT 1 FROM dbo.Usuarios WHERE IdUsuario=@TitularContable AND Email=@CorreoTecnico AND Estado=1)
                THROW 51015, 'La cuenta técnica de Matriz no está disponible.', 1;
            IF NOT EXISTS (SELECT 1 FROM dbo.ECONTAX_USUARIO_CONTEXTO WITH (UPDLOCK,HOLDLOCK) WHERE id_usuario=@TitularContable)
                INSERT INTO dbo.ECONTAX_USUARIO_CONTEXTO (id_usuario,id_empresa,id_sucursal,estado)
                VALUES (@TitularContable,@EmpresaMatriz,1,1);

            UPDATE dbo.EMPRESA SET IdTitular=@TitularContable WHERE idEmpresa=@EmpresaMatriz;
        END;

        IF NOT EXISTS (
            SELECT 1 FROM dbo.ECONTAX_USUARIO_CONTEXTO a
            JOIN dbo.Usuarios u ON u.IdUsuario=a.id_usuario AND u.Estado=1
            WHERE a.id_usuario=@TitularContable AND a.id_empresa=@EmpresaMatriz
              AND a.estado=1 AND a.Suspendido=0)
            THROW 51016, 'La empresa no tiene un titular contable con acceso activo.', 1;

        IF OBJECT_ID('dbo.VeterinariaFacturacionTenant', 'U') IS NOT NULL
           AND @TitularContable = 1000000 + @LocalidadMatriz
           AND NOT EXISTS (
               SELECT 1 FROM dbo.VeterinariaFacturacionTenant WITH (UPDLOCK, HOLDLOCK)
               WHERE IdLocalidad = @LocalidadMatriz)
        BEGIN
            INSERT INTO dbo.VeterinariaFacturacionTenant
                (IdLocalidad, IdUsuarioFacturacion, IdEmpresa, IdSucursal, Estado)
            VALUES (@LocalidadMatriz, @TitularContable, @EmpresaMatriz, 1, 1);
        END;
        """;
}
