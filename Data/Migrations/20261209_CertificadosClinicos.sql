SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.vt_certificadosClinicos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_certificadosClinicos (
        IdEmpresa int NOT NULL,
        IdUsuario int NOT NULL,
        Ambito nvarchar(128) NOT NULL,
        IdArchivo uniqueidentifier NULL,
        ClaveCifrada varbinary(max) NULL,
        CONSTRAINT PK_vt_certificadosClinicos PRIMARY KEY (IdEmpresa, IdUsuario, Ambito),
        CONSTRAINT CK_vt_certificadosClinicos_ArchivoClave CHECK (
            (IdArchivo IS NULL AND ClaveCifrada IS NULL)
            OR (IdArchivo IS NOT NULL AND ClaveCifrada IS NOT NULL)
        )
    );
END;
