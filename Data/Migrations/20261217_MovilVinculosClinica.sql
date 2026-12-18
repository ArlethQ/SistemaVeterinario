-- e-ForPets: una cuenta movil (correo) puede estar vinculada a varias clinicas.
-- Ejecutar ANTES de publicar la version que usa vt_clientes_movil_vinculo.
-- Es idempotente y compatible con la version publicada anterior. Si esa version siguio
-- creando accesos despues de ejecutarlo, basta con volver a ejecutarlo al publicar.
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.vt_clientes_acceso_movil', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.vt_clientes_acceso_movil (
            IdAcceso INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
            PaCodigo INT NOT NULL,
            IdEmpresa INT NULL,
            Correo NVARCHAR(180) NOT NULL,
            ClaveHash NVARCHAR(500) NOT NULL,
            DebeCambiarClave BIT NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_DebeCambiar DEFAULT (1),
            Activo BIT NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_Activo DEFAULT (1),
            FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_acceso_movil_FechaCreacion DEFAULT (GETDATE()),
            FechaUltimoCambio DATETIME2 NULL,
            FechaUltimoIngreso DATETIME2 NULL
        );
        CREATE UNIQUE INDEX UQ_vt_clientes_acceso_movil_Correo ON dbo.vt_clientes_acceso_movil (Correo);
    END;

    -- PaCodigo queda solo como ficha de origen; la relacion vigente esta en los vinculos.
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.vt_clientes_acceso_movil')
               AND name = N'UQ_vt_clientes_acceso_movil_PaCodigo')
        DROP INDEX UQ_vt_clientes_acceso_movil_PaCodigo ON dbo.vt_clientes_acceso_movil;

    -- Estado: P = invitacion pendiente, A = aceptada, R = rechazada.
    IF OBJECT_ID(N'dbo.vt_clientes_movil_vinculo', N'U') IS NULL
    BEGIN
        CREATE TABLE dbo.vt_clientes_movil_vinculo (
            IdVinculo INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_vt_clientes_movil_vinculo PRIMARY KEY,
            IdAcceso INT NOT NULL,
            PaCodigo INT NOT NULL,
            IdEmpresa INT NULL,
            Estado CHAR(1) NOT NULL,
            FechaCreacion DATETIME2 NOT NULL CONSTRAINT DF_vt_clientes_movil_vinculo_FechaCreacion DEFAULT (GETDATE()),
            FechaRespuesta DATETIME2 NULL,
            CONSTRAINT FK_vt_clientes_movil_vinculo_acceso FOREIGN KEY (IdAcceso)
                REFERENCES dbo.vt_clientes_acceso_movil (IdAcceso),
            CONSTRAINT CK_vt_clientes_movil_vinculo_Estado CHECK (Estado IN ('P', 'A', 'R'))
        );
        CREATE UNIQUE INDEX UQ_vt_clientes_movil_vinculo_PaCodigo ON dbo.vt_clientes_movil_vinculo (PaCodigo);
        CREATE INDEX IX_vt_clientes_movil_vinculo_IdAcceso ON dbo.vt_clientes_movil_vinculo (IdAcceso, Estado);
    END;

    -- Los accesos existentes ya pertenecen a la clinica que los creo.
    EXEC sys.sp_executesql N'
        INSERT INTO dbo.vt_clientes_movil_vinculo (IdAcceso, PaCodigo, IdEmpresa, Estado, FechaCreacion, FechaRespuesta)
        SELECT a.IdAcceso, a.PaCodigo, c.idEmpresa, ''A'', a.FechaCreacion, a.FechaCreacion
        FROM dbo.vt_clientes_acceso_movil a
        JOIN dbo.vt_clientes c ON c.pa_codigo = a.PaCodigo
        WHERE NOT EXISTS (SELECT 1 FROM dbo.vt_clientes_movil_vinculo v
                          WHERE v.PaCodigo = a.PaCodigo OR v.IdAcceso = a.IdAcceso);';

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
