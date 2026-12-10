IF COL_LENGTH(N'dbo.EMPRESA', N'LogoDocumentos') IS NULL
    ALTER TABLE dbo.EMPRESA ADD LogoDocumentos varbinary(max) NULL;
