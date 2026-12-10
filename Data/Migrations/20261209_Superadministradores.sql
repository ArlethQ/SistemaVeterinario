SET XACT_ABORT ON;

IF COL_LENGTH('dbo.vt_usuarios', 'idEmpresa') IS NULL OR COL_LENGTH('dbo.vt_localidades', 'idSucursal') IS NULL
    THROW 51022, 'Aplique primero la migracion 20261109_UnificarEmpresaVeterinariaContabilidad.', 1;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.vt_tipos_usuarios', 'idEmpresa') IS NULL
    ALTER TABLE dbo.vt_tipos_usuarios ADD idEmpresa int NULL;

IF COL_LENGTH('dbo.vt_tipos_usuarios', 'tipuser_es_superadmin') IS NULL
    ALTER TABLE dbo.vt_tipos_usuarios ADD tipuser_es_superadmin bit NULL;

IF COL_LENGTH('dbo.vt_usuarios', 'user_clave_segura') IS NULL
    ALTER TABLE dbo.vt_usuarios ADD user_clave_segura nvarchar(256) NULL;

IF COL_LENGTH('dbo.vt_vitacora', 'idEmpresa') IS NULL
    ALTER TABLE dbo.vt_vitacora ADD idEmpresa int NULL;

IF COL_LENGTH('dbo.vt_vitacora', 'idLocalidad') IS NULL
    ALTER TABLE dbo.vt_vitacora ADD idLocalidad int NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.vt_tipos_usuarios')
               AND name = 'UX_vt_tipos_usuarios_Superadmin')
    EXEC(N'CREATE UNIQUE INDEX UX_vt_tipos_usuarios_Superadmin
           ON dbo.vt_tipos_usuarios(tipuser_es_superadmin) WHERE tipuser_es_superadmin = 1');

EXEC(N'
    IF NOT EXISTS (SELECT 1 FROM dbo.vt_tipos_usuarios WITH (UPDLOCK, HOLDLOCK) WHERE tipuser_es_superadmin = 1)
        INSERT dbo.vt_tipos_usuarios (tipuser_descripcion, tipuser_estado, idEmpresa, tipuser_es_superadmin)
        VALUES (''Superadministrador'', ''A'', NULL, 1);
');

-- La vista conserva el usuario real para la auditoría y aplica el contexto
-- validado por el servidor exclusivamente al superadministrador de la sesión.
EXEC(N'CREATE OR ALTER VIEW dbo.vt_usuarioContexto AS
    SELECT u.user_numero, u.user_login, u.user_estado, u.idUsuarioFacturacion,
           CASE WHEN rol.tipuser_es_superadmin = 1 THEN e.idEmpresa ELSE u.idEmpresa END AS idEmpresa,
           CASE WHEN rol.tipuser_es_superadmin = 1 AND ISNULL(rol.tipuser_estado, ''A'') = ''A''
                THEN 1 ELSE u.user_tipouser_numero END AS user_tipouser_numero,
           CONVERT(bit, ISNULL(rol.tipuser_es_superadmin, 0)) AS EsSuperadministrador
    FROM dbo.vt_usuarios u
    LEFT JOIN dbo.vt_tipos_usuarios rol ON rol.tipuser_numero = u.user_tipouser_numero
    LEFT JOIN dbo.vt_localidades l ON rol.tipuser_es_superadmin = 1
        AND u.user_numero = TRY_CONVERT(int, SESSION_CONTEXT(N''ForVets.Superadmin''))
        AND l.loc_id = TRY_CONVERT(int, SESSION_CONTEXT(N''ForVets.Localidad''))
        AND ISNULL(l.loc_estado, ''A'') = ''A''
    LEFT JOIN dbo.SUCURSAL s ON s.idEmpresa = l.idEmpresa AND s.idSucursal = l.idSucursal AND s.estado = 1
    LEFT JOIN dbo.EMPRESA e ON e.idEmpresa = s.idEmpresa AND e.estado = 1
    WHERE ISNULL(rol.tipuser_es_superadmin, 0) = 0 OR
          (e.idEmpresa IS NOT NULL AND ISNULL(rol.tipuser_estado, ''A'') = ''A'');
');

COMMIT TRANSACTION;
