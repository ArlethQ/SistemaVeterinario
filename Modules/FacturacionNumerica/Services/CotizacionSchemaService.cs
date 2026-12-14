using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Simetric.Data;
using Simetric.Models;

namespace Simetric.Services;

public sealed class CotizacionSchemaService(IDbContextFactory<AppDbContext> dbFactory)
{
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);
    private static bool schemaEnsured;

    public async Task EnsureSchemaAsync()
    {
        if (schemaEnsured) return;

        await SchemaLock.WaitAsync();
        try
        {
            if (schemaEnsured) return;

            await using var context = await dbFactory.CreateDbContextAsync();
            await context.Database.ExecuteSqlRawAsync("""
                IF OBJECT_ID(N'[dbo].[COTIZACION]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[COTIZACION] (
                        [ID_COTIZACION] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_COTIZACION] PRIMARY KEY,
                        [ID_USUARIO] INT NOT NULL,
                        [FECHA_CREACION] DATETIME2 NOT NULL,
                        [TOTAL_ESTIMADO] DECIMAL(18,2) NOT NULL
                    );
                    CREATE INDEX [IX_COTIZACION_ID_USUARIO_FECHA] ON [dbo].[COTIZACION] ([ID_USUARIO], [FECHA_CREACION] DESC);
                END;
                IF OBJECT_ID(N'[dbo].[COTIZACION_DETALLE]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[COTIZACION_DETALLE] (
                        [ID_DETALLE] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_COTIZACION_DETALLE] PRIMARY KEY,
                        [ID_COTIZACION] INT NOT NULL,
                        [CODIGO_PRODUCTO] INT NOT NULL,
                        [NOMBRE_PRODUCTO] NVARCHAR(250) NOT NULL,
                        [PRECIO_UNITARIO] DECIMAL(18,2) NOT NULL,
                        [CANTIDAD] INT NOT NULL,
                        [TOTAL_LINEA] DECIMAL(18,2) NOT NULL,
                        CONSTRAINT [FK_COTIZACION_DETALLE_COTIZACION] FOREIGN KEY ([ID_COTIZACION])
                            REFERENCES [dbo].[COTIZACION]([ID_COTIZACION]) ON DELETE CASCADE
                    );
                END;
                IF COL_LENGTH(N'dbo.COTIZACION', N'TITULO') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [TITULO] NVARCHAR(200) NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'ID_CLIENTE') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [ID_CLIENTE] INT NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'FORMA_PAGO') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [FORMA_PAGO] NVARCHAR(10) NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'DETALLE') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [DETALLE] NVARCHAR(1000) NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'ESTADO') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [ESTADO] NVARCHAR(30) NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'FECHA_APROBACION') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [FECHA_APROBACION] DATETIME2 NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'FECHA_VIGENCIA') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [FECHA_VIGENCIA] DATETIME2 NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'CODFACTURA') IS NULL ALTER TABLE [dbo].[COTIZACION] ADD [CODFACTURA] INT NULL;
                IF COL_LENGTH(N'dbo.COTIZACION_DETALLE', N'DETALLE') IS NULL ALTER TABLE [dbo].[COTIZACION_DETALLE] ADD [DETALLE] NVARCHAR(500) NULL;
                IF COL_LENGTH(N'dbo.COTIZACION_DETALLE', N'DESCUENTO') IS NULL ALTER TABLE [dbo].[COTIZACION_DETALLE] ADD [DESCUENTO] DECIMAL(18,2) NOT NULL CONSTRAINT [DF_COTIZACION_DETALLE_DESCUENTO] DEFAULT (0);
                IF COL_LENGTH(N'dbo.COTIZACION_DETALLE', N'TARIFA_IVA') IS NULL ALTER TABLE [dbo].[COTIZACION_DETALLE] ADD [TARIFA_IVA] INT NOT NULL CONSTRAINT [DF_COTIZACION_DETALLE_TARIFA_IVA] DEFAULT (0);
                IF COL_LENGTH(N'dbo.COTIZACION', N'folioEmpresa') IS NULL ALTER TABLE dbo.COTIZACION ADD folioEmpresa bigint NULL;
                IF COL_LENGTH(N'dbo.COTIZACION', N'folioIdEmpresa') IS NULL ALTER TABLE dbo.COTIZACION ADD folioIdEmpresa int NULL;
                """);
            await context.Database.ExecuteSqlRawAsync("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @Lock int;
                EXEC @Lock=sys.sp_getapplock @Resource='ForVets.FoliosEmpresa.Schema',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=60000;
                IF @Lock<0 THROW 51030,'No se pudo bloquear la migración de folios.',1;
                IF OBJECT_ID(N'dbo.vt_foliosEmpresa',N'U') IS NULL
                    CREATE TABLE dbo.vt_foliosEmpresa(idEmpresa int NOT NULL REFERENCES dbo.EMPRESA(idEmpresa),entidad varchar(40) NOT NULL,ultimoFolio bigint NOT NULL,PRIMARY KEY(idEmpresa,entidad));
                IF OBJECT_ID(N'dbo.vt_localidades',N'U') IS NOT NULL
                    EXEC(N'UPDATE c SET folioIdEmpresa=l.idEmpresa FROM dbo.COTIZACION c JOIN dbo.vt_localidades l ON l.loc_id=c.ID_USUARIO-1000000 WHERE c.folioIdEmpresa IS NULL AND c.ID_USUARIO>1000000;');
                UPDATE c SET folioIdEmpresa=e.idEmpresa FROM dbo.COTIZACION c
                JOIN (SELECT IdTitular,MIN(idEmpresa) idEmpresa FROM dbo.EMPRESA GROUP BY IdTitular HAVING COUNT(*)=1) e ON e.IdTitular=c.ID_USUARIO
                WHERE c.folioIdEmpresa IS NULL;
                MERGE dbo.vt_foliosEmpresa WITH(HOLDLOCK) AS f
                USING (SELECT folioIdEmpresa Empresa, MAX(folioEmpresa) Ultimo FROM dbo.COTIZACION WITH(TABLOCKX,HOLDLOCK) WHERE folioIdEmpresa IS NOT NULL AND folioEmpresa IS NOT NULL GROUP BY folioIdEmpresa) s
                ON f.idEmpresa=s.Empresa AND f.entidad='PROFORMA'
                WHEN MATCHED AND f.ultimoFolio<s.Ultimo THEN UPDATE SET ultimoFolio=s.Ultimo
                WHEN NOT MATCHED THEN INSERT(idEmpresa,entidad,ultimoFolio) VALUES(s.Empresa,'PROFORMA',s.Ultimo);
                DECLARE @Reservas TABLE(Empresa int PRIMARY KEY,Ultimo bigint,Cantidad bigint);
                MERGE dbo.vt_foliosEmpresa WITH(HOLDLOCK) AS f
                USING(SELECT folioIdEmpresa Empresa, COUNT_BIG(*) Cantidad FROM dbo.COTIZACION WHERE folioIdEmpresa IS NOT NULL AND folioEmpresa IS NULL GROUP BY folioIdEmpresa) s
                ON f.idEmpresa=s.Empresa AND f.entidad='PROFORMA'
                WHEN MATCHED THEN UPDATE SET ultimoFolio=f.ultimoFolio+s.Cantidad
                WHEN NOT MATCHED THEN INSERT(idEmpresa,entidad,ultimoFolio) VALUES(s.Empresa,'PROFORMA',s.Cantidad)
                OUTPUT inserted.idEmpresa,inserted.ultimoFolio,s.Cantidad INTO @Reservas;
                ;WITH n AS (SELECT ID_COTIZACION,r.Ultimo-r.Cantidad+ROW_NUMBER() OVER(PARTITION BY folioIdEmpresa ORDER BY ID_COTIZACION) Folio FROM dbo.COTIZACION c JOIN @Reservas r ON r.Empresa=c.folioIdEmpresa WHERE c.folioEmpresa IS NULL)
                UPDATE c SET folioEmpresa=n.Folio FROM dbo.COTIZACION c JOIN n ON n.ID_COTIZACION=c.ID_COTIZACION;
                IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.COTIZACION') AND name=N'UX_COTIZACION_folioEmpresa')
                    CREATE UNIQUE INDEX UX_COTIZACION_folioEmpresa ON dbo.COTIZACION(folioIdEmpresa,folioEmpresa) WHERE folioEmpresa IS NOT NULL;
                COMMIT TRANSACTION;
                """);
            schemaEnsured = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }

    public static async Task GuardarNuevaAsync(AppDbContext context, Cotizacion cotizacion, int empresa)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (empresa > 0)
        {
            await using var cmd = context.Database.GetDbConnection().CreateCommand();
            cmd.Transaction = transaction.GetDbTransaction();
            cmd.CommandText = """
                DECLARE @Folio bigint;
                UPDATE dbo.vt_foliosEmpresa WITH(UPDLOCK,HOLDLOCK) SET @Folio=ultimoFolio=ultimoFolio+1 WHERE idEmpresa=@Empresa AND entidad='PROFORMA';
                IF @@ROWCOUNT=0 BEGIN INSERT dbo.vt_foliosEmpresa(idEmpresa,entidad,ultimoFolio) VALUES(@Empresa,'PROFORMA',1); SET @Folio=1; END;
                SELECT @Folio;
                """;
            var parametro = cmd.CreateParameter(); parametro.ParameterName = "@Empresa"; parametro.Value = empresa; cmd.Parameters.Add(parametro);
            cotizacion.FolioEmpresa = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            cotizacion.FolioIdEmpresa = empresa;
        }
        context.Cotizaciones.Add(cotizacion);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
