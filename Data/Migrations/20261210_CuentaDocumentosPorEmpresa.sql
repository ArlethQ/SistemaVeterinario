SET XACT_ABORT ON;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.EMPRESA_CUENTA_DOCUMENTOS', N'U') IS NULL
BEGIN
    IF EXISTS (
        SELECT 1 FROM dbo.Usuarios u WITH (UPDLOCK, HOLDLOCK)
        WHERE NULLIF(LTRIM(RTRIM(u.HistorialComprasDocumentosJson)), '') IS NOT NULL
          AND ISJSON(u.HistorialComprasDocumentosJson) <> 1
          AND EXISTS (SELECT 1 FROM dbo.EMPRESA e WHERE e.IdTitular = u.IdUsuario)
    )
        THROW 51031, 'Hay titulares con un historial no valido. Revise los datos antes de migrar.', 1;

    SELECT u.IdUsuario, j.[key] AS Orden, j.value AS Compra,
           TRY_CONVERT(int, COALESCE(JSON_VALUE(CASE WHEN j.type = 5 THEN j.value END, '$.idEmpresa'),
                                     JSON_VALUE(CASE WHEN j.type = 5 THEN j.value END, '$.IdEmpresa'))) AS IdEmpresa
    INTO #ComprasDocumentos
    FROM dbo.Usuarios u WITH (UPDLOCK, HOLDLOCK)
    CROSS APPLY OPENJSON(CASE WHEN ISJSON(u.HistorialComprasDocumentosJson) = 1 THEN u.HistorialComprasDocumentosJson ELSE N'[]' END) j
    WHERE j.type = 5;

    SELECT IdUsuario, IdEmpresa INTO #TitularEmpresa FROM (
        SELECT IdTitular AS IdUsuario, idEmpresa AS IdEmpresa FROM dbo.EMPRESA WITH (UPDLOCK, HOLDLOCK)
        WHERE IdTitular > 0
        UNION
        SELECT c.IdUsuario, c.IdEmpresa FROM #ComprasDocumentos c JOIN dbo.EMPRESA e ON e.idEmpresa = c.IdEmpresa
    ) vinculos;

    SELECT IdUsuario, MIN(IdEmpresa) AS IdEmpresa INTO #TitularesUnicos
    FROM #TitularEmpresa GROUP BY IdUsuario HAVING COUNT(*) = 1;

    IF EXISTS (
        SELECT 1 FROM #TitularEmpresa t JOIN dbo.Usuarios u ON u.IdUsuario = t.IdUsuario
        WHERE NOT EXISTS (SELECT 1 FROM #TitularesUnicos s WHERE s.IdUsuario = t.IdUsuario)
          AND (ISNULL(u.SaldoDocumentos, 0) > 0 OR EXISTS (
              SELECT 1 FROM #ComprasDocumentos c WHERE c.IdUsuario = t.IdUsuario AND ISNULL(c.IdEmpresa, 0) <= 0))
    )
        THROW 51032, 'Concilie los saldos o compras sin empresa de titulares relacionados con varias empresas.', 1;

    IF EXISTS (
        SELECT 1 FROM #ComprasDocumentos c WHERE c.IdEmpresa > 0
          AND NOT EXISTS (SELECT 1 FROM dbo.EMPRESA e WHERE e.idEmpresa = c.IdEmpresa)
          AND EXISTS (SELECT 1 FROM #TitularEmpresa t WHERE t.IdUsuario = c.IdUsuario)
    )
        THROW 51033, 'Hay compras ligadas a empresas inexistentes. Revise el historial antes de migrar.', 1;

    CREATE TABLE dbo.EMPRESA_CUENTA_DOCUMENTOS (
        IdEmpresa int NOT NULL CONSTRAINT PK_EMPRESA_CUENTA_DOCUMENTOS PRIMARY KEY,
        SaldoDocumentos int NOT NULL CONSTRAINT CK_EMPRESA_CUENTA_DOCUMENTOS_Saldo CHECK (SaldoDocumentos >= 0),
        FechaUltimaRecargaDocumentos datetime2 NULL,
        HistorialComprasDocumentosJson nvarchar(max) NULL,
        CONSTRAINT FK_EMPRESA_CUENTA_DOCUMENTOS_EMPRESA FOREIGN KEY (IdEmpresa) REFERENCES dbo.EMPRESA(idEmpresa)
    );

    INSERT dbo.EMPRESA_CUENTA_DOCUMENTOS (IdEmpresa, SaldoDocumentos, FechaUltimaRecargaDocumentos)
    SELECT e.idEmpresa, ISNULL(SUM(CASE WHEN u.SaldoDocumentos > 0 THEN u.SaldoDocumentos ELSE 0 END), 0),
           MAX(u.FechaUltimaRecargaDocumentos)
    FROM dbo.EMPRESA e LEFT JOIN #TitularesUnicos t ON t.IdEmpresa = e.idEmpresa
    LEFT JOIN dbo.Usuarios u ON u.IdUsuario = t.IdUsuario GROUP BY e.idEmpresa;

    ;WITH Compras AS (
        SELECT e.idEmpresa AS IdEmpresa, c.IdUsuario, c.Orden,
               JSON_MODIFY(c.Compra, '$.idEmpresa', e.idEmpresa) AS Compra
        FROM #ComprasDocumentos c LEFT JOIN #TitularesUnicos t ON t.IdUsuario = c.IdUsuario
        JOIN dbo.EMPRESA e ON e.idEmpresa = CASE WHEN c.IdEmpresa > 0 THEN c.IdEmpresa ELSE t.IdEmpresa END
    ), Historial AS (
        SELECT IdEmpresa, CONCAT(N'[', STRING_AGG(Compra, N',') WITHIN GROUP (ORDER BY IdUsuario, TRY_CONVERT(int, Orden)), N']') AS Compras
        FROM Compras GROUP BY IdEmpresa
    )
    UPDATE cuenta SET HistorialComprasDocumentosJson = h.Compras
    FROM dbo.EMPRESA_CUENTA_DOCUMENTOS cuenta JOIN Historial h ON h.IdEmpresa = cuenta.IdEmpresa;
END;

COMMIT TRANSACTION;
