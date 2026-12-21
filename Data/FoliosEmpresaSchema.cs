using Microsoft.Data.SqlClient;

namespace HosvetKardex.Web.Data;

internal static class FoliosEmpresaSchema
{
    internal sealed record Entidad(string Nombre, string Tabla, string Id, string Folio, string? Padre = null, string? Referencia = null)
    {
        internal string Empresa => Padre is null ? "idEmpresa" : "folioIdEmpresa";
    }

    // Only business records with a verified primary key and source of company ownership.
    internal static readonly Entidad[] Entidades =
    [
        new("CLIENTE", "vt_clientes", "pa_codigo", "pa_folioEmpresa"),
        new("NHCL", "vt_pacientes", "mas_nhcl", "mas_folioEmpresa"),
        new("ORDEN", "vt_ordenAtencion", "ordenAten_id", "ordenAten_folioEmpresa"),
        new("CITA", "vt_citas", "ci_id", "ci_folioEmpresa"),
        new("EVOLUCION", "vt_EvolucionMedico", "idEvolucion", "folioEmpresa", "ORDEN", "idOrden"),
        new("LABORATORIO", "vt_labOrdenes", "sec", "folioEmpresa", "ORDEN", "labO_id_orden"),
        new("IMAGENOLOGIA", "vt_rxOrdenes", "sec", "folioEmpresa", "ORDEN", "rxO_id_orden"),
        new("RECETA", "vt_cabecerareceta", "idficha", "folioEmpresa", "NHCL", "nhcl"),
        new("AUTORIZACION", "vt_autorizaciones", "autorizacion_id", "folioEmpresa", "NHCL", "autorizacion_nhcl"),
        new("CIRUGIA", "qvt_calendario_cirugias", "sec", "folioEmpresa", "NHCL", "nhcl"),
        new("ANESTESIA", "qvt_RegistroAnestesia", "idRegistro", "folioEmpresa", "ORDEN", "idOrden"),
        new("ISTAT", "vt_istat", "sec", "folioEmpresa", "NHCL", "is_nhcl"),
        new("INFORME_LAB", "vt_labInformes", "labI_id", "folioEmpresa", "NHCL", "labI_nhcl"),
        new("INFORME_RX", "vt_rxInformes", "rxI_id", "folioEmpresa", "NHCL", "rxI_nhcl"),
        new("INFORME_ECO", "vt_ecoInformes", "ecoI_id", "folioEmpresa", "NHCL", "ecoI_nhcl"),
        new("INFORME_ENDO", "vt_endoInformes", "endoI_id", "folioEmpresa", "NHCL", "endoI_nhcl"),
        new("INFORME_MED", "vt_medInformes", "medI_id", "folioEmpresa", "NHCL", "medI_nhcl"),
    ];

    internal static async Task AsegurarAsync(SqlConnection connection)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandTimeout = 120;
        async Task Ejecutar(string sql) { cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync(); }

        await Ejecutar("""
            DECLARE @Lock int;
            EXEC @Lock = sys.sp_getapplock @Resource='ForVets.FoliosEmpresa.Schema', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=60000;
            IF @Lock < 0 THROW 51030, 'No se pudo bloquear la migración de folios.', 1;
            IF OBJECT_ID(N'dbo.vt_foliosEmpresa', N'U') IS NULL
                CREATE TABLE dbo.vt_foliosEmpresa (
                    idEmpresa int NOT NULL REFERENCES dbo.EMPRESA(idEmpresa), entidad varchar(40) NOT NULL,
                    ultimoFolio bigint NOT NULL, PRIMARY KEY(idEmpresa, entidad));
            IF OBJECT_ID(N'dbo.vt_foliosSucursal', N'U') IS NULL
                CREATE TABLE dbo.vt_foliosSucursal (
                    idEmpresa int NOT NULL REFERENCES dbo.EMPRESA(idEmpresa),
                    idLocalidad int NOT NULL,
                    entidad varchar(40) NOT NULL,
                    ultimoFolio bigint NOT NULL,
                    PRIMARY KEY(idEmpresa, idLocalidad, entidad));
            """);

        foreach (var e in Entidades)
        {
            var tabla = $"dbo.[{e.Tabla}]";
            cmd.CommandText = $"SELECT CASE WHEN OBJECT_ID(N'{tabla}',N'U') IS NOT NULL AND COL_LENGTH(N'{tabla}',N'{e.Id}') IS NOT NULL THEN 1 ELSE 0 END";
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1) continue;
            var padre = Entidades.FirstOrDefault(x => x.Nombre == e.Padre);
            if (padre is null)
            {
                cmd.CommandText = $"SELECT CASE WHEN COL_LENGTH(N'{tabla}',N'idEmpresa') IS NULL THEN 0 ELSE 1 END";
                if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1) continue;
            }
            else
            {
                cmd.CommandText = $"SELECT CASE WHEN COL_LENGTH(N'{tabla}',N'{e.Referencia}') IS NULL OR COL_LENGTH(N'dbo.{padre.Tabla}',N'{padre.Empresa}') IS NULL THEN 0 ELSE 1 END";
                if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1) continue;
                await Ejecutar($"IF COL_LENGTH(N'{tabla}',N'{e.Empresa}') IS NULL ALTER TABLE {tabla} ADD [{e.Empresa}] int NULL;");
            }
            await Ejecutar($"IF COL_LENGTH(N'{tabla}',N'{e.Folio}') IS NULL ALTER TABLE {tabla} ADD [{e.Folio}] bigint NULL;");

            if (e.Nombre == "NHCL")
                await Ejecutar("UPDATE p SET idEmpresa=c.idEmpresa FROM dbo.vt_pacientes p JOIN dbo.vt_clientes c ON c.pa_codigo=p.mas_idcliente WHERE p.idEmpresa IS NULL AND c.idEmpresa IS NOT NULL;");
            if (e.Nombre == "ORDEN")
            {
                await Ejecutar("UPDATE o SET idEmpresa=l.idEmpresa FROM dbo.vt_ordenAtencion o JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad WHERE o.idEmpresa IS NULL AND l.idEmpresa IS NOT NULL;");

                string AsignarOrdenPorSucursal(string origen) => $"""
                    DECLARE @Pendientes TABLE (Id int PRIMARY KEY, Empresa int NOT NULL, Localidad int NOT NULL);
                    INSERT @Pendientes(Id,Empresa,Localidad)
                    SELECT t.[ordenAten_id], COALESCE(t.[idEmpresa], l.idEmpresa), ISNULL(t.[ordenAten_idlocalidad], 0)
                    FROM {origen} t
                    LEFT JOIN dbo.vt_localidades l ON l.loc_id = t.[ordenAten_idlocalidad]
                    WHERE t.[ordenAten_folioEmpresa] IS NULL AND COALESCE(t.[idEmpresa], l.idEmpresa) IS NOT NULL;
                    IF EXISTS (SELECT 1 FROM @Pendientes)
                    BEGIN
                        DECLARE @Reservados TABLE (Empresa int NOT NULL, Localidad int NOT NULL, Ultimo bigint, Cantidad bigint, PRIMARY KEY (Empresa, Localidad));
                        MERGE dbo.vt_foliosSucursal WITH (HOLDLOCK) AS f
                        USING (SELECT Empresa, Localidad, COUNT_BIG(*) Cantidad FROM @Pendientes GROUP BY Empresa, Localidad) AS s
                        ON f.idEmpresa=s.Empresa AND f.idLocalidad=s.Localidad AND f.entidad='ORDEN'
                        WHEN MATCHED THEN UPDATE SET ultimoFolio=f.ultimoFolio+s.Cantidad
                        WHEN NOT MATCHED THEN INSERT(idEmpresa,idLocalidad,entidad,ultimoFolio) VALUES(s.Empresa,s.Localidad,'ORDEN',s.Cantidad)
                        OUTPUT inserted.idEmpresa, inserted.idLocalidad, inserted.ultimoFolio, s.Cantidad INTO @Reservados;
                        ;WITH n AS (
                            SELECT p.Id, p.Empresa, p.Localidad,
                                   r.Ultimo - r.Cantidad + ROW_NUMBER() OVER(PARTITION BY p.Empresa, p.Localidad ORDER BY p.Id) Folio
                            FROM @Pendientes p
                            JOIN @Reservados r ON r.Empresa=p.Empresa AND r.Localidad=p.Localidad)
                        UPDATE t SET t.[ordenAten_folioEmpresa]=n.Folio, t.[idEmpresa]=COALESCE(t.[idEmpresa], n.Empresa)
                        FROM dbo.vt_ordenAtencion t JOIN n ON n.Id=t.[ordenAten_id];
                    END;
                    """;

                await Ejecutar($"""
                    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.vt_ordenAtencion') AND name=N'UX_vt_ordenAtencion_folioEmpresa')
                        DROP INDEX [UX_vt_ordenAtencion_folioEmpresa] ON dbo.vt_ordenAtencion;
                    MERGE dbo.vt_foliosSucursal WITH (HOLDLOCK) AS f
                    USING (SELECT idEmpresa Empresa, ISNULL(ordenAten_idlocalidad, 0) Localidad, MAX(ordenAten_folioEmpresa) Ultimo
                           FROM dbo.vt_ordenAtencion WITH (TABLOCKX,HOLDLOCK)
                           WHERE idEmpresa IS NOT NULL AND ordenAten_folioEmpresa IS NOT NULL
                           GROUP BY idEmpresa, ISNULL(ordenAten_idlocalidad, 0)) AS s
                    ON f.idEmpresa=s.Empresa AND f.idLocalidad=s.Localidad AND f.entidad='ORDEN'
                    WHEN MATCHED AND f.ultimoFolio<s.Ultimo THEN UPDATE SET ultimoFolio=s.Ultimo
                    WHEN NOT MATCHED THEN INSERT(idEmpresa,idLocalidad,entidad,ultimoFolio) VALUES(s.Empresa,s.Localidad,'ORDEN',s.Ultimo);
                    {AsignarOrdenPorSucursal("dbo.vt_ordenAtencion")}
                    """);
                await Ejecutar("""
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.vt_ordenAtencion') AND name=N'UX_vt_ordenAtencion_folioSucursal')
                        CREATE UNIQUE INDEX [UX_vt_ordenAtencion_folioSucursal]
                        ON dbo.vt_ordenAtencion (idEmpresa, ordenAten_idlocalidad, ordenAten_folioEmpresa)
                        WHERE ordenAten_folioEmpresa IS NOT NULL AND ordenAten_idlocalidad IS NOT NULL;
                    """);
                await Ejecutar($"""
                    CREATE OR ALTER TRIGGER dbo.[TR_vt_ordenAtencion_FolioEmpresa] ON dbo.vt_ordenAtencion AFTER INSERT AS
                    BEGIN
                        SET NOCOUNT ON;
                        {AsignarOrdenPorSucursal("inserted")}
                    END;
                    """);
                continue;
            }
            if (e.Nombre == "CITA")
                await Ejecutar("UPDATE c SET idEmpresa=l.idEmpresa FROM dbo.vt_citas c JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad WHERE c.idEmpresa IS NULL AND l.idEmpresa IS NOT NULL;");

            // Preserve the original owner; child records inherit the company via their clinical parent.
            var join = padre is null ? "" : $" INNER JOIN dbo.[{padre.Tabla}] p ON p.[{padre.Id}]=t.[{e.Referencia}]";
            var empresa = padre is null ? $"t.[{e.Empresa}]" : $"p.[{padre.Empresa}]";
            var asignacion = $"t.[{e.Folio}]=n.Folio" + (padre is null ? "" : $",t.[{e.Empresa}]=n.Empresa");
            string Asignar(string origen) => $"""
                DECLARE @Pendientes TABLE (Id int PRIMARY KEY, Empresa int NOT NULL);
                INSERT @Pendientes(Id,Empresa)
                SELECT t.[{e.Id}],{empresa} FROM {origen} t {join}
                WHERE t.[{e.Folio}] IS NULL AND {empresa} IS NOT NULL;
                IF EXISTS (SELECT 1 FROM @Pendientes)
                BEGIN
                    DECLARE @Reservados TABLE (Empresa int PRIMARY KEY, Ultimo bigint, Cantidad bigint);
                    MERGE dbo.vt_foliosEmpresa WITH (HOLDLOCK) AS f
                    USING (SELECT Empresa,COUNT_BIG(*) Cantidad FROM @Pendientes GROUP BY Empresa) AS s
                    ON f.idEmpresa=s.Empresa AND f.entidad='{e.Nombre}'
                    WHEN MATCHED THEN UPDATE SET ultimoFolio=f.ultimoFolio+s.Cantidad
                    WHEN NOT MATCHED THEN INSERT(idEmpresa,entidad,ultimoFolio) VALUES(s.Empresa,'{e.Nombre}',s.Cantidad)
                    OUTPUT inserted.idEmpresa, inserted.ultimoFolio, s.Cantidad INTO @Reservados;
                    ;WITH n AS (
                        SELECT p.Id,p.Empresa,r.Ultimo-r.Cantidad+ROW_NUMBER() OVER(PARTITION BY p.Empresa ORDER BY p.Id) Folio
                        FROM @Pendientes p JOIN @Reservados r ON r.Empresa=p.Empresa)
                    UPDATE t SET {asignacion} FROM {tabla} t JOIN n ON n.Id=t.[{e.Id}];
                END;
                """;

            // Backfill above the greatest previously allocated number (including deleted records).
            await Ejecutar($"""
                MERGE dbo.vt_foliosEmpresa WITH (HOLDLOCK) AS f
                USING (SELECT [{e.Empresa}] Empresa,MAX([{e.Folio}]) Ultimo FROM {tabla} WITH (TABLOCKX,HOLDLOCK)
                    WHERE [{e.Empresa}] IS NOT NULL AND [{e.Folio}] IS NOT NULL GROUP BY [{e.Empresa}]) AS s
                ON f.idEmpresa=s.Empresa AND f.entidad='{e.Nombre}'
                WHEN MATCHED AND f.ultimoFolio<s.Ultimo THEN UPDATE SET ultimoFolio=s.Ultimo
                WHEN NOT MATCHED THEN INSERT(idEmpresa,entidad,ultimoFolio) VALUES(s.Empresa,'{e.Nombre}',s.Ultimo);
                {Asignar(tabla)}
                """);
            await Ejecutar($"""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'{tabla}') AND name=N'UX_{e.Tabla}_folioEmpresa')
                    CREATE UNIQUE INDEX [UX_{e.Tabla}_folioEmpresa] ON {tabla} ([{e.Empresa}],[{e.Folio}]) WHERE [{e.Folio}] IS NOT NULL;
                """);
            await Ejecutar($"""
                CREATE OR ALTER TRIGGER dbo.[TR_{e.Tabla}_FolioEmpresa] ON {tabla} AFTER INSERT AS
                BEGIN
                    SET NOCOUNT ON;
                    {Asignar("inserted")}
                END;
                """);
        }

        await transaction.CommitAsync();
    }
}
