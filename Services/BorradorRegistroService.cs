using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

// Los borradores son independientes de los registros definitivos. Nunca ejecutan una operación clínica o contable.
public sealed class BorradorRegistroService(ISqlDataService db, SessionStateService session)
{
    public sealed record Alcance(int Empresa, int Localidad, int Usuario);
    public sealed class Registro
    {
        public string Clave { get; set; } = "";
        public string Contenido { get; set; } = "";
        public DateTime FechaUtc { get; set; }
    }

    private bool _esquema;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Alcance? Actual => session.IsAuthenticated && session.EmpresaId is > 0 && session.Localidad > 0
        ? new(session.EmpresaId.Value, session.Localidad, session.IdUser) : null;

    private async Task<int> PrepararAsync(Alcance alcance, string clave)
    {
        if (Actual != alcance || clave.Length is 0 or > 180)
            throw new UnauthorizedAccessException();
        await _gate.WaitAsync();
        try
        {
            if (!_esquema)
            {
                await db.ExecuteAsync("""
                    IF OBJECT_ID('dbo.vt_borradorRegistro', 'U') IS NULL
                    BEGIN
                        SET XACT_ABORT ON;
                        BEGIN TRANSACTION;
                        DECLARE @lock int;
                        EXEC @lock = sys.sp_getapplock @Resource='Vet.Borradores.v1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
                        IF @lock < 0 THROW 50001, 'No se pudo preparar borradores.', 1;
                        IF OBJECT_ID('dbo.vt_borradorRegistro', 'U') IS NULL
                            CREATE TABLE dbo.vt_borradorRegistro(
                                idEmpresa int NOT NULL, idLocalidad int NOT NULL, idSucursal int NOT NULL, idUsuario int NOT NULL,
                                Clave nvarchar(180) NOT NULL, Contenido nvarchar(max) NOT NULL, FechaUtc datetime2 NOT NULL,
                                CONSTRAINT PK_vt_borradorRegistro PRIMARY KEY(idEmpresa,idLocalidad,idSucursal,idUsuario,Clave));
                        COMMIT;
                    END
                    """);
                _esquema = true;
            }
            var sucursal = await db.ExecuteScalarAsync<int>("""
                SELECT l.idSucursal FROM dbo.vt_localidades l
                JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
                WHERE l.idEmpresa=@Empresa AND l.loc_id=@Localidad AND ISNULL(l.loc_estado,'A')='A'
                """, alcance);
            if (sucursal <= 0 || Actual != alcance) throw new UnauthorizedAccessException();
            return sucursal;
        }
        finally { _gate.Release(); }
    }

    // Adaptadores para formularios clínicos con su propio mecanismo de autosave.
    private Alcance RequerirAlcance() => Actual ?? throw new UnauthorizedAccessException();
    public async Task<string?> LeerActualAsync(string clave) => (await LeerAsync(RequerirAlcance(), clave))?.Contenido;
    public Task GuardarActualAsync(string clave, string contenido) => GuardarAsync(RequerirAlcance(), clave, contenido);
    public Task EliminarActualAsync(string clave) => EliminarAsync(RequerirAlcance(), clave);
    public async Task<Registro?> LeerAsync(Alcance alcance, string clave)
    {
        var sucursal = await PrepararAsync(alcance, clave);
        return await db.QueryFirstOrDefaultAsync<Registro>("""
            SELECT Clave, Contenido, FechaUtc FROM dbo.vt_borradorRegistro
            WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND idUsuario=@Usuario AND Clave=@Clave
            """, new { alcance.Empresa, alcance.Localidad, Sucursal = sucursal, alcance.Usuario, Clave = clave });
    }

    public async Task GuardarAsync(Alcance alcance, string clave, string contenido)
    {
        if (contenido.Length > 1_000_000) throw new InvalidOperationException("El borrador supera el tamaño permitido.");
        var sucursal = await PrepararAsync(alcance, clave);
        await db.ExecuteAsync("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            UPDATE dbo.vt_borradorRegistro WITH (UPDLOCK, SERIALIZABLE)
            SET Contenido=@Contenido, FechaUtc=SYSUTCDATETIME()
            WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND idUsuario=@Usuario AND Clave=@Clave;
            IF @@ROWCOUNT=0
                INSERT dbo.vt_borradorRegistro(idEmpresa,idLocalidad,idSucursal,idUsuario,Clave,Contenido,FechaUtc)
                VALUES(@Empresa,@Localidad,@Sucursal,@Usuario,@Clave,@Contenido,SYSUTCDATETIME());
            COMMIT;
            """, new { alcance.Empresa, alcance.Localidad, Sucursal = sucursal, alcance.Usuario, Clave = clave, Contenido = contenido });
    }

    public async Task<List<Registro>> ListarAsync(Alcance alcance)
    {
        var sucursal = await PrepararAsync(alcance, "listado");
        return (await db.QueryAsync<Registro>("""
            SELECT Clave, FechaUtc FROM dbo.vt_borradorRegistro
            WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND idUsuario=@Usuario
            ORDER BY FechaUtc DESC
            """, new { alcance.Empresa, alcance.Localidad, Sucursal = sucursal, alcance.Usuario })).ToList();
    }
    public async Task EliminarAsync(Alcance alcance, string clave)
    {
        var sucursal = await PrepararAsync(alcance, clave);
        await db.ExecuteAsync("""
            DELETE dbo.vt_borradorRegistro
            WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND idUsuario=@Usuario AND Clave=@Clave
            """, new { alcance.Empresa, alcance.Localidad, Sucursal = sucursal, alcance.Usuario, Clave = clave });
    }
}
