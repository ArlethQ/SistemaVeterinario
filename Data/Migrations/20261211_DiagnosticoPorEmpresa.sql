IF OBJECT_ID(N'dbo.vt_cie10_empresa', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_cie10_empresa (
        idEmpresa int NOT NULL REFERENCES dbo.EMPRESA(idEmpresa),
        cie_codigo int NOT NULL,
        descripcion nvarchar(300) NULL,
        idGrupo int NULL,
        tipo nvarchar(1) NULL,
        oculto bit NOT NULL DEFAULT (0),
        CONSTRAINT PK_vt_cie10_empresa PRIMARY KEY (idEmpresa, cie_codigo)
    );
END;
