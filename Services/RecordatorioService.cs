using HosvetKardex.Web.Data;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Services;
using Simetric.Services.EContax;

namespace HosvetKardex.Web.Services;

public sealed class RecordatorioItem
{
    public string Clave { get; set; } = "";
    public int Id { get; set; }
    public string Categoria { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string Detalle { get; set; } = "";
    public DateTime Fecha { get; set; }
    public string Prioridad { get; set; } = "Normal";
    public string Ruta { get; set; } = "/gestion/recordatorios";
    public string Responsable { get; set; } = "";
    public bool Completado { get; set; }
    public bool Leido { get; set; }
    public string CorreoEstado { get; set; } = "";
    public bool EsManual => Id > 0;
    public bool TieneHora => EsManual || Categoria is "Agenda" or "Hospitalización";
    public bool EstaVencido => !Completado && (TieneHora
        ? Fecha < RecordatorioService.Ahora : Fecha.Date < RecordatorioService.Ahora.Date);
}

public sealed class RecordatorioNuevo
{
    public string Categoria { get; set; } = "General";
    public string Titulo { get; set; } = "";
    public string Detalle { get; set; } = "";
    public DateTime Fecha { get; set; } = RecordatorioService.Ahora.AddHours(1);
    public string Prioridad { get; set; } = "Normal";
    public int Responsable { get; set; }
    public bool EnviarCorreo { get; set; }
    public int Nhcl { get; set; }
}

public sealed class RecordatorioResumen
{
    public List<RecordatorioItem> Items { get; init; } = [];
    public List<string> FuentesNoDisponibles { get; init; } = [];
}

public sealed class UsuarioRecordatorio
{
    public int Id { get; set; }
    public string Nombre { get; set; } = "";
}

public sealed class RecordatorioService(ISqlDataService db, SessionStateService session, IAuthService auth,
    IDbContextFactory<AppDbContext> factory, NotificacionClinicaHub hub,
    IServiceProvider services, ILogger<RecordatorioService> logger)
{
    public static DateTime Ahora => DateTime.UtcNow.AddHours(-5);
    public static readonly string[] Categorias = ["General", "Agenda", "Vacunación", "Hospitalización", "Seguimiento", "Laboratorio", "Inventario", "Facturación", "Contabilidad", "Administración"];
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (int Usuario, int Empresa, int Localidad, int Rol) _cacheScope;
    private DateTime _cacheHasta;
    private List<RecordatorioItem> _automaticos = [];
    private List<string> _errores = [];
    private sealed record Alcance(int Usuario, int Empresa, int Localidad, int Sucursal, int Rol)
    {
        public bool Admin => Rol==1;
        public bool Medico => Rol==2;
    }
    private sealed class Sede { public int IdEmpresa { get; set; } public int IdSucursal { get; set; } public int Rol { get; set; } }

    private async Task<Alcance> AlcanceAsync()
    {
        if (!session.IsAuthenticated || session.EmpresaId is not > 0) throw new UnauthorizedAccessException("Selecciona una empresa y sucursal.");
        int usuario = session.IdUser, localidad = session.Localidad, empresa = session.EmpresaId.Value;
        var sede = await db.QueryFirstOrDefaultAsync<Sede>("""
            SELECT l.idEmpresa, l.idSucursal, u.user_tipouser_numero Rol
            FROM dbo.vt_localidades l
            JOIN dbo.vt_usuarioContexto u ON u.user_numero=@UsuarioEmpresa AND u.idEmpresa=l.idEmpresa AND u.user_estado='A'
            JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
            WHERE l.loc_id=@IdLocalidad AND ISNULL(l.loc_estado,'A')='A'
              AND
            """ + " " + AuthService.AlcanceLocalidadUsuario,
            new { IdLocalidad = localidad, UsuarioEmpresa = usuario });
        if (sede is null || sede.IdEmpresa != empresa || sede.IdSucursal <= 0 ||
            !session.IsAuthenticated || session.IdUser != usuario || session.EmpresaId != empresa || session.Localidad != localidad)
            throw new UnauthorizedAccessException("Sucursal no autorizada.");
        if (sede.Rol<=0) throw new UnauthorizedAccessException("Usuario no autorizado.");
        return new(usuario, empresa, localidad, sede.IdSucursal, sede.Rol);
    }

    internal static Task AsegurarEsquemaAsync(ISqlDataService datos) => datos.ExecuteAsync("""
        IF OBJECT_ID('dbo.vt_recordatorio','U') IS NOT NULL AND OBJECT_ID('dbo.vt_recordatorio_lectura','U') IS NOT NULL AND COL_LENGTH('dbo.vt_recordatorio','CorreoIntentoUtc') IS NOT NULL AND COL_LENGTH('dbo.vt_recordatorio','IdTutorCorreo') IS NOT NULL AND COL_LENGTH('dbo.vt_recordatorio_lectura','idSucursal') IS NOT NULL RETURN;
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @lock int;
        EXEC @lock = sys.sp_getapplock @Resource='Vet.Recordatorios.v1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
        IF @lock < 0 THROW 50001, 'No se pudo preparar recordatorios.', 1;
        IF OBJECT_ID('dbo.vt_recordatorio','U') IS NULL
        BEGIN
            CREATE TABLE dbo.vt_recordatorio(
                Id int IDENTITY PRIMARY KEY, idEmpresa int NOT NULL, idLocalidad int NOT NULL, idSucursal int NOT NULL,
                Creador int NOT NULL, Responsable int NOT NULL, Categoria nvarchar(40) NOT NULL,
                Titulo nvarchar(160) NOT NULL, Detalle nvarchar(1000) NOT NULL, Fecha datetime2 NOT NULL,
                Prioridad nvarchar(15) NOT NULL, Completado bit NOT NULL DEFAULT 0, FechaCreacionUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                Nhcl int NULL, CorreoEstado nvarchar(20) NOT NULL DEFAULT 'No solicitado', CorreoIntentoUtc datetime2 NULL, IdTutorCorreo int NULL);
            CREATE INDEX IX_vt_recordatorio_alcance ON dbo.vt_recordatorio(idEmpresa,idLocalidad,Responsable,Completado,Fecha);
            CREATE INDEX IX_vt_recordatorio_correo ON dbo.vt_recordatorio(CorreoEstado,Fecha);
        END;
        IF COL_LENGTH('dbo.vt_recordatorio','CorreoIntentoUtc') IS NULL ALTER TABLE dbo.vt_recordatorio ADD CorreoIntentoUtc datetime2 NULL;
        IF COL_LENGTH('dbo.vt_recordatorio','IdTutorCorreo') IS NULL ALTER TABLE dbo.vt_recordatorio ADD IdTutorCorreo int NULL;
        IF OBJECT_ID('dbo.vt_recordatorio_lectura','U') IS NULL
        BEGIN
            CREATE TABLE dbo.vt_recordatorio_lectura(
                idEmpresa int NOT NULL, idLocalidad int NOT NULL, idSucursal int NOT NULL, Usuario int NOT NULL, Clave nvarchar(150) NOT NULL,
                FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                CONSTRAINT PK_vt_recordatorio_lectura PRIMARY KEY(idEmpresa,idLocalidad,idSucursal,Usuario,Clave));
        END;
        IF COL_LENGTH('dbo.vt_recordatorio_lectura','idSucursal') IS NULL
        BEGIN
            ALTER TABLE dbo.vt_recordatorio_lectura ADD idSucursal int NOT NULL DEFAULT 0;
            EXEC(N'UPDATE r SET idSucursal=l.idSucursal FROM dbo.vt_recordatorio_lectura r JOIN dbo.vt_localidades l ON l.loc_id=r.idLocalidad AND l.idEmpresa=r.idEmpresa WHERE l.idSucursal IS NOT NULL;
            ALTER TABLE dbo.vt_recordatorio_lectura DROP CONSTRAINT PK_vt_recordatorio_lectura;
            ALTER TABLE dbo.vt_recordatorio_lectura ADD CONSTRAINT PK_vt_recordatorio_lectura PRIMARY KEY(idEmpresa,idLocalidad,idSucursal,Usuario,Clave);');
        END;
        COMMIT;
        """);

    public async Task<List<UsuarioRecordatorio>> UsuariosAsync()
    {
        var a = await AlcanceAsync();
        if (!a.Admin) return [new() { Id = a.Usuario, Nombre = session.NombreUsuario }];
        return (await db.QueryAsync<UsuarioRecordatorio>("""
            SELECT u.user_numero Id, RTRIM(p.user_nombre) Nombre FROM dbo.vt_usuarioContexto u JOIN dbo.vt_usuarios p ON p.user_numero=u.user_numero
            JOIN dbo.vt_localidades l ON l.loc_id=@Localidad AND l.idEmpresa=u.idEmpresa
            WHERE u.user_estado='A' AND u.idEmpresa=@Empresa AND
            """ + AuthService.AlcanceLocalidadUsuario + " ORDER BY p.user_nombre", a)).ToList();
    }

    public async Task CrearAsync(RecordatorioNuevo n)
    {
        var a = await AlcanceAsync();
        if (!Categorias.Contains(n.Categoria) || string.IsNullOrWhiteSpace(n.Titulo) || n.Titulo.Length > 160 ||
            n.Detalle.Length > 1000 || n.Fecha < Ahora.AddMinutes(-1) || n.Prioridad is not ("Normal" or "Alta"))
            throw new InvalidOperationException("Revisa el título, la fecha y los datos del recordatorio.");
        int responsable = n.Responsable > 0 ? n.Responsable : a.Usuario;
        if ((!a.Admin && responsable != a.Usuario) || !(await UsuariosAsync()).Any(x => x.Id == responsable))
            throw new UnauthorizedAccessException("Responsable no autorizado para esta sucursal.");
        int? tutorCorreo = null;
        if (n.EnviarCorreo)
        {
            var permisos = await auth.ObtenerPermisosNavegacionAsync(null);
            if (n.Categoria is not ("Agenda" or "Vacunación" or "Seguimiento") ||
                !(permisos.Permite("admision/clientes-pacientes") || permisos.Permite(n.Categoria switch { "Agenda" => "admision/citas", "Vacunación" => "consulta/vacunas", _ => "seguimiento/clinico" })) || n.Nhcl <= 0)
                throw new InvalidOperationException("Selecciona un paciente de tu empresa para programar el correo.");
            tutorCorreo = await db.QueryFirstOrDefaultAsync<int?>("""
                SELECT TOP 1 c.pa_codigo FROM dbo.vt_pacientes p JOIN dbo.vt_clientes c ON c.pa_codigo=p.mas_idcliente
                WHERE p.mas_nhcl=@Nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND c.idEmpresa=@Empresa
                  AND ISNULL(c.pa_estado,'A')='A' AND NULLIF(LTRIM(RTRIM(c.pa_email)),'') IS NOT NULL
                  AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
                  AND (EXISTS(SELECT 1 FROM dbo.vt_ordenAtencion o WHERE o.ordenAten_nhcl=p.mas_nhcl AND o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL) AND (@Medico=0 OR o.ordenAten_idMedico=@Usuario))
                       OR EXISTS(SELECT 1 FROM dbo.vt_citas ci WHERE ci.ci_nhcl=p.mas_nhcl AND ci.ci_localidad=@Localidad AND (ci.idEmpresa=@Empresa OR ci.idEmpresa IS NULL) AND (@Medico=0 OR ci.ci_usuario=@Usuario)))
                """, new { a.Empresa,a.Localidad,n.Nhcl,a.Usuario,a.Medico });
            if (tutorCorreo is not > 0)
                throw new InvalidOperationException("El paciente no tiene un tutor con correo registrado en esta sucursal.");
        }
        await AsegurarEsquemaAsync(db);
        if (await AlcanceAsync() != a) throw new UnauthorizedAccessException("La sesión cambió. Vuelve a abrir el formulario.");
        await db.ExecuteAsync("""
            INSERT dbo.vt_recordatorio(idEmpresa,idLocalidad,idSucursal,Creador,Responsable,Categoria,Titulo,Detalle,Fecha,Prioridad,Nhcl,CorreoEstado,IdTutorCorreo)
            VALUES(@Empresa,@Localidad,@Sucursal,@Usuario,@Responsable,@Categoria,@Titulo,@Detalle,@Fecha,@Prioridad,@Nhcl,@CorreoEstado,@IdTutorCorreo)
            """, new { a.Empresa,a.Localidad,a.Sucursal,a.Usuario,Responsable=responsable,n.Categoria,Titulo=n.Titulo.Trim(),Detalle=n.Detalle.Trim(),n.Fecha,n.Prioridad,
                Nhcl=n.EnviarCorreo ? (int?)n.Nhcl : null,CorreoEstado=n.EnviarCorreo ? "Programado" : "No solicitado",IdTutorCorreo=tutorCorreo });
        hub.NotificarCambio(responsable);
    }

    public async Task CompletarAsync(int id)
    {
        var a = await AlcanceAsync();
        await AsegurarEsquemaAsync(db);
        await db.ExecuteAsync("""
            UPDATE dbo.vt_recordatorio SET Completado=1, CorreoEstado=CASE WHEN CorreoEstado='Programado' THEN 'Cancelado' ELSE CorreoEstado END
            WHERE Id=@Id AND idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal
              AND (@Admin=1 OR Responsable=@Usuario OR Creador=@Usuario)
            """, new { a.Empresa,a.Localidad,a.Sucursal,a.Usuario,a.Admin,Id=id });
        hub.NotificarCambio();
    }

    public async Task MarcarLeidosAsync(IEnumerable<string> claves)
    {
        var a = await AlcanceAsync();
        var visibles = (await ObtenerAsync()).Items.Select(x => x.Clave).ToHashSet(StringComparer.Ordinal);
        foreach (var clave in claves.Distinct().Where(visibles.Contains).Take(200))
            await db.ExecuteAsync("""
                INSERT dbo.vt_recordatorio_lectura(idEmpresa,idLocalidad,idSucursal,Usuario,Clave)
                SELECT @Empresa,@Localidad,@Sucursal,@Usuario,@Clave
                WHERE NOT EXISTS(SELECT 1 FROM dbo.vt_recordatorio_lectura WITH(UPDLOCK,HOLDLOCK)
                    WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND Usuario=@Usuario AND Clave=@Clave)
                """, new { a.Empresa,a.Localidad,a.Sucursal,a.Usuario,Clave=clave });
    }

    public async Task<RecordatorioResumen> ObtenerAsync(bool recargar = false)
    {
        await _gate.WaitAsync();
        try
        {
            var a = await AlcanceAsync();
            var permisos = await auth.ObtenerPermisosNavegacionAsync(null);
            await AsegurarEsquemaAsync(db);
            var manuales = (await db.QueryAsync<RecordatorioItem>("""
                SELECT TOP 500 CONCAT('REC:M:',r.Id) Clave,r.Id,r.Categoria,r.Titulo,r.Detalle,r.Fecha,r.Prioridad,r.Completado,r.CorreoEstado,
                       ISNULL(RTRIM(u.user_nombre),'') Responsable
                FROM dbo.vt_recordatorio r LEFT JOIN dbo.vt_usuarios u ON u.user_numero=r.Responsable AND u.idEmpresa=r.idEmpresa
                WHERE r.idEmpresa=@Empresa AND r.idLocalidad=@Localidad AND r.idSucursal=@Sucursal
                  AND (@Admin=1 OR r.Responsable=@Usuario OR r.Creador=@Usuario)
                ORDER BY r.Completado,r.Fecha
                """, a)).ToList();
            var scope = (a.Usuario,a.Empresa,a.Localidad,a.Rol);
            if (recargar || _cacheScope != scope || _cacheHasta <= DateTime.UtcNow)
            {
                (_automaticos,_errores) = await CargarAutomaticosAsync(a,permisos);
                _cacheScope = scope;
                _cacheHasta = DateTime.UtcNow.AddMinutes(3);
            }
            var leidos = (await db.QueryAsync<string>("SELECT Clave FROM dbo.vt_recordatorio_lectura WHERE idEmpresa=@Empresa AND idLocalidad=@Localidad AND idSucursal=@Sucursal AND Usuario=@Usuario",a)).ToHashSet();
            var items = manuales.Concat(_automaticos.Where(x=>permisos.Permite(x.Ruta))).OrderBy(x=>x.Completado).ThenBy(x=>x.Fecha).ToList();
            // Las instancias automáticas de la caché pertenecen exclusivamente a este contexto.
            foreach (var item in items) item.Leido=leidos.Contains(item.Clave);
            if (!session.IsAuthenticated || session.IdUser!=a.Usuario || session.EmpresaId!=a.Empresa || session.Localidad!=a.Localidad)
                return new();
            return new() { Items=items, FuentesNoDisponibles=[.._errores] };
        }
        finally { _gate.Release(); }
    }

    private async Task<(List<RecordatorioItem>,List<string>)> CargarAutomaticosAsync(Alcance a, PermisosNavegacion permisos)
    {
        var items = new List<RecordatorioItem>();
        var errores = new List<string>();
        var hoy=Ahora.Date;
        var args=new { a.Empresa,a.Localidad,a.Sucursal,a.Usuario,a.Medico,Hoy=hoy,Hasta=hoy.AddDays(8),Desde=hoy.AddDays(-30) };
        async Task Consultar(string categoria,string ruta,string sql)
        {
            if (!permisos.Permite(ruta)) return;
            try
            {
                foreach(var row in await db.QueryAsync<RecordatorioItem>(sql,args))
                {
                    row.Categoria=categoria; row.Ruta="/"+ruta; row.Prioridad=row.Fecha<hoy ? "Alta" : "Normal";
                    items.Add(row);
                }
            }
            catch(Exception ex) { logger.LogWarning(ex,"No se pudo consultar recordatorios de {Categoria}.",categoria); errores.Add(categoria); }
        }
        await Consultar("Agenda","admision/citas","""
            SELECT TOP 100 CONCAT('REC:C:',c.ci_id,':',CONVERT(char(10),c.ci_fecha,23),':',RTRIM(c.ci_hora)) Clave,
                CASE c.ci_tipoConsulta WHEN 3 THEN 'Cirugía programada' WHEN 4 THEN 'Control programado' ELSE 'Próxima cita' END Titulo,
                RTRIM(ISNULL(c.ci_nombremas,'')) Detalle,
                COALESCE(TRY_CONVERT(datetime,CONCAT(CONVERT(char(10),c.ci_fecha,23),' ',RTRIM(c.ci_hora))),c.ci_fecha) Fecha
            FROM dbo.vt_citas c WHERE c.ci_localidad=@Localidad AND (c.idEmpresa=@Empresa OR c.idEmpresa IS NULL)
             AND (@Medico=0 OR c.ci_usuario=@Usuario) AND ISNULL(c.ci_estado,'A')='A'
             AND ISNULL(c.ci_estadocita,'N') IN ('N','C') AND c.ci_fecha>=@Hoy AND c.ci_fecha<@Hasta ORDER BY Fecha
            """);
        await Consultar("Vacunación",permisos.Permite("seguimiento/clinico")?"seguimiento/clinico":"consulta/vacunas","""
            SELECT TOP 100 CONCAT('REC:V:',v.vacuna_id,':',CONVERT(char(10),v.vacuna_revacunacion,23)) Clave,
                CONCAT(ISNULL(v.vacuna_tipo,'Vacunación'),' pendiente') Titulo,RTRIM(p.mas_nombre) Detalle,v.vacuna_revacunacion Fecha
            FROM dbo.vt_vacunas v LEFT JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=v.vacuna_orden AND o.ordenAten_nhcl=v.vacuna_nhcl
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=v.vacuna_nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND EXISTS(SELECT 1 FROM dbo.vt_clientes tutor WHERE tutor.pa_codigo=p.mas_idcliente AND tutor.idEmpresa=@Empresa)
            WHERE ((o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL)) OR (ISNULL(v.vacuna_orden,0)=0 AND v.idEmpresa=@Empresa))
             AND (@Medico=0 OR v.vacuna_iduser=@Usuario) AND ISNULL(v.vacuna_estado,'A')='A' AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
             AND v.vacuna_revacunacion>=@Desde AND v.vacuna_revacunacion<@Hasta
             AND NOT EXISTS(SELECT 1 FROM dbo.vt_vacunas x WHERE x.vacuna_nhcl=v.vacuna_nhcl AND x.vacuna_idprod=v.vacuna_idprod
                 AND ISNULL(x.vacuna_estado,'A')='A' AND x.vacuna_fecha>v.vacuna_fecha)
            ORDER BY Fecha
            """);
        await Consultar("Seguimiento","seguimiento/clinico","""
            SELECT TOP 100 CONCAT('REC:S:',f.sec,':',CONVERT(char(10),TRY_CONVERT(datetime,f.contmtiempo),23)) Clave,
              'Control clínico pendiente' Titulo,RTRIM(p.mas_nombre) Detalle,TRY_CONVERT(datetime,f.contmtiempo) Fecha
            FROM dbo.vt_fichamedica f JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=f.med_orden AND o.ordenAten_nhcl=f.med_nhcl
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=f.med_nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND EXISTS(SELECT 1 FROM dbo.vt_clientes tutor WHERE tutor.pa_codigo=p.mas_idcliente AND tutor.idEmpresa=@Empresa)
            WHERE o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL)
              AND (@Medico=0 OR f.med_iduser=@Usuario) AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
              AND ISNULL(f.med_estado,'A')='A' AND TRY_CONVERT(datetime,f.contmtiempo)>=@Desde AND TRY_CONVERT(datetime,f.contmtiempo)<@Hasta
              AND NOT EXISTS(SELECT 1 FROM dbo.vt_fichamedica x WHERE x.med_nhcl=f.med_nhcl AND ISNULL(x.med_estado,'A')='A' AND x.sec>f.sec)
            ORDER BY Fecha
            """);
        await Consultar("Hospitalización","hospitalizacion/ficha","""
            SELECT TOP 100 CONCAT('REC:H:',o.ordenAten_id,':',CONVERT(char(10),@Hoy,23)) Clave,
                'Revisar ficha y tratamientos de hospitalización' Titulo,RTRIM(p.mas_nombre) Detalle,DATEADD(hour,8,CAST(@Hoy AS datetime)) Fecha
            FROM dbo.vt_ordenAtencion o JOIN dbo.vt_pacientes p ON p.mas_nhcl=o.ordenAten_nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND EXISTS(SELECT 1 FROM dbo.vt_clientes tutor WHERE tutor.pa_codigo=p.mas_idcliente AND tutor.idEmpresa=@Empresa)
            WHERE o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL)
              AND (@Medico=0 OR o.ordenAten_idMedico=@Usuario) AND ISNULL(o.ordenAten_estado,'A') IN ('A','E')
              AND EXISTS(SELECT 1 FROM dbo.hvt_ingresoHospitalizacion h WHERE h.idOrden=o.ordenAten_id AND h.estado='A')
            ORDER BY o.ordenAten_id
            """);
        await Consultar("Laboratorio",permisos.Permite("diagnostico/bandeja")?"diagnostico/bandeja":"diagnostico/laboratorio","""
            SELECT TOP 100 CONCAT('REC:L:',l.sec) Clave,'Examen de laboratorio pendiente' Titulo,RTRIM(p.mas_nombre) Detalle,l.labO_fecha Fecha
            FROM dbo.vt_labOrdenes l JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=l.labO_id_orden AND o.ordenAten_nhcl=l.labO_nhcl
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=l.labO_nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND EXISTS(SELECT 1 FROM dbo.vt_clientes tutor WHERE tutor.pa_codigo=p.mas_idcliente AND tutor.idEmpresa=@Empresa)
            WHERE o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL)
              AND (@Medico=0 OR o.ordenAten_idMedico=@Usuario) AND UPPER(RTRIM(ISNULL(l.labO_estado,'POR REALIZAR'))) IN ('POR REALIZAR','POR FACTURAR','PENDIENTE')
              AND l.labO_fecha>=@Desde ORDER BY Fecha
            """);
        await Consultar("Laboratorio",permisos.Permite("diagnostico/bandeja")?"diagnostico/bandeja":"diagnostico/imagenologia","""
            SELECT TOP 100 CONCAT('REC:RX:',r.sec) Clave,'Estudio de imagen pendiente' Titulo,RTRIM(p.mas_nombre) Detalle,r.rxO_fecha Fecha
            FROM dbo.vt_rxOrdenes r JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=r.rxO_id_orden AND o.ordenAten_nhcl=r.rxO_nhcl
            JOIN dbo.vt_pacientes p ON p.mas_nhcl=r.rxO_nhcl AND (p.idEmpresa=@Empresa OR p.idEmpresa IS NULL) AND EXISTS(SELECT 1 FROM dbo.vt_clientes tutor WHERE tutor.pa_codigo=p.mas_idcliente AND tutor.idEmpresa=@Empresa)
            WHERE o.ordenAten_idlocalidad=@Localidad AND (o.idEmpresa=@Empresa OR o.idEmpresa IS NULL)
              AND (@Medico=0 OR o.ordenAten_idMedico=@Usuario) AND UPPER(RTRIM(ISNULL(r.rxO_estado,'POR REALIZAR'))) IN ('POR REALIZAR','POR FACTURAR','PENDIENTE')
              AND r.rxO_fecha>=@Desde ORDER BY Fecha
            """);
        // Usar fuentes contables con filtros explícitos de empresa y sucursal.
        await using var context=await factory.CreateDbContextAsync();
        var fiscal=1_000_000+a.Localidad;
        async Task Fuente(string categoria,string ruta,Func<Task> cargar)
        {
            if(!permisos.Permite(ruta)) return;
            try {
                if (ruta.StartsWith("contabilidad/",StringComparison.Ordinal) && ruta!="contabilidad/saldo-documentos" &&
                    !await services.GetRequiredService<EContaxSeguridadService>().PuedeAccederRutaAsync(fiscal,ruta)) return;
                await cargar();
            }
            catch(Exception ex) { logger.LogWarning(ex,"Recordatorios: {Categoria} no disponible.",categoria); errores.Add(categoria); }
        }
        void Add(string key,string cat,string titulo,string detalle,DateTime fecha,string ruta) =>
            items.Add(new(){Clave="REC:"+key,Categoria=cat,Titulo=titulo,Detalle=detalle,Fecha=fecha,Ruta="/"+ruta,Prioridad=fecha<hoy?"Alta":"Normal"});
        await Fuente("Inventario","contabilidad/inventarios",async()=>{
            var lotes=await context.EContaxInventarioLotes.AsNoTracking().Where(x=>x.IdEmpresa==a.Empresa&&x.IdSucursal==a.Sucursal&&x.CantidadDisponible>0&&x.FechaVencimiento!=null&&x.FechaVencimiento<hoy.AddDays(31))
                .OrderBy(x=>x.FechaVencimiento).Take(100).ToListAsync();

            var bajos=await context.EContaxInventarioExistencias.AsNoTracking().Where(x=>x.IdEmpresa==a.Empresa&&x.IdSucursal==a.Sucursal&&x.StockMinimo>0&&x.StockActual-x.StockReservado<x.StockMinimo).GroupBy(x=>x.CodigoProducto).Select(g=>g.Key).Take(100).ToListAsync();
            var codigos=lotes.Select(x=>x.CodigoProducto).Concat(bajos).Distinct().ToArray();
            var nombres=await context.Productos.AsNoTracking().Where(p=>p.Idempresa==a.Empresa&&codigos.Contains(p.Codigo)).ToDictionaryAsync(p=>p.Codigo,p=>p.Nombre??"Producto");
            foreach(var x in lotes) Add($"LOTE:{x.IdLote}:{x.FechaVencimiento:yyyyMMdd}","Inventario","Lote por vencer o vencido",$"{nombres.GetValueOrDefault(x.CodigoProducto,"Producto de inventario")} · Lote {x.NumeroLote}",x.FechaVencimiento!.Value,"contabilidad/inventarios");
            foreach(var codigo in bajos) Add($"STOCK:{codigo}:{hoy:yyyyMMdd}","Inventario","Stock bajo",nombres.GetValueOrDefault(codigo,"Producto de inventario"),hoy,"contabilidad/inventarios");
        });
        await Fuente("Facturación","facturacion/proformas",async()=>{
            var filas=await services.GetRequiredService<IAdmisionFacturacionService>().BuscarOrdenesParaFacturaAsync("");
            var ids=filas.Where(x=>x.FacturadoBc!="S").Select(x=>x.IdOrden).Distinct().Take(100).ToArray();
            if(ids.Length==0) return;
            var autorizadas=(await db.QueryAsync<int>("SELECT ordenAten_id FROM dbo.vt_ordenAtencion WHERE ordenAten_id IN @Ids AND ordenAten_idlocalidad=@Localidad AND (idEmpresa=@Empresa OR idEmpresa IS NULL)",new{Ids=ids,a.Localidad,a.Empresa})).ToHashSet();
            foreach(var x in filas.Where(x=>autorizadas.Contains(x.IdOrden))) Add($"PREF:{x.IdOrden}","Facturación","Orden pendiente de facturar",x.MascotaNombre,x.FechaOrden,"facturacion/proformas");
        });
        await Fuente("Facturación","facturas",async()=>{
            var pendientes=await context.Facturas.AsNoTracking().Where(x=>x.Idempresa==a.Empresa&&x.Idsucursal==a.Sucursal&&x.Estado==true&&x.Autorizado!=true&&(x.Estadoenviosri==null||x.Estadoenviosri!="AUTORIZADO")).Select(x=>new{x.Codfactura,x.Numfactura}).Take(100).ToListAsync();
            foreach(var x in pendientes) Add($"SRI:{x.Codfactura}","Facturación","Comprobante pendiente de autorización",x.Numfactura??"",hoy,"facturas");
        });
        await Fuente("Administración","contabilidad/saldo-documentos",async()=>{
            var cuenta=await context.CuentasDocumentosEmpresa.AsNoTracking().FirstOrDefaultAsync(x=>x.IdEmpresa==a.Empresa);
            if(cuenta!=null&&cuenta.SaldoDocumentos<=10&&RecargasDocumentosService.ObtenerPlanVigente(RecargasDocumentosService.LeerHistorial(cuenta.HistorialComprasDocumentosJson),Ahora)==null)
                Add($"SALDO:{hoy:yyyyMMdd}","Administración","Saldo de documentos bajo",$"{cuenta.SaldoDocumentos} documentos disponibles",hoy,
                    permisos.Permite("contabilidad/compra-documentos") ? "contabilidad/compra-documentos" : "dashboard");
        });
        await Fuente("Administración","facturacion/configuracion/firma",async()=>{
            var emisores=await context.Emisores.AsNoTracking().Where(x=>x.IdEmpresa==a.Empresa&&x.Estado&&!x.EsEmisorSistema).Select(x=>x.Codigo).ToListAsync();
            foreach(var codigo in emisores)
            {
                var expiracion=await context.EsignFirmaValidacionApiLogs.AsNoTracking().Where(x=>x.CodEmisor==codigo).OrderByDescending(x=>x.FechaValidacion).Select(x=>x.FechaExpiracion).FirstOrDefaultAsync();
                if(expiracion is DateTime fecha && fecha<hoy.AddDays(31))
                    Add($"FIRMA:{codigo}:{fecha:yyyyMMdd}","Administración","Revisar vigencia de la firma electrónica","Según la última validación registrada",fecha,"facturacion/configuracion/firma");
            }
        });
        // Los saldos se calculan con los servicios existentes; volver a validar la pertenencia de cada documento.
        await Fuente("Contabilidad","contabilidad/cuentas-por-cobrar",async()=>{
            var filas=await services.GetRequiredService<AbonoService>().GetFacturasCreditoPendientes(fiscal);
            var ids=await context.Facturas.AsNoTracking().Where(x=>x.Idempresa==a.Empresa&&x.Idsucursal==a.Sucursal).Select(x=>x.Codfactura).ToListAsync();
            foreach(var x in filas.Where(x=>ids.Contains(x.IdFactura)&&x.SaldoPendiente>0&&x.FechaVencimiento.HasValue&&x.FechaVencimiento.Value<hoy.AddDays(8)).Take(100))
                Add($"CXC:{x.IdFactura}:{x.FechaVencimiento:yyyyMMdd}","Contabilidad","Cuenta por cobrar",x.NumFactura,x.FechaVencimiento!.Value,"contabilidad/cuentas-por-cobrar");
        });
        await Fuente("Contabilidad","contabilidad/cuentas-por-pagar",async()=>{
            var filas=await services.GetRequiredService<CuentasPagarService>().ListarAsync(fiscal);
            var ids=await context.ComprasFacturas.AsNoTracking().Where(x=>x.IdEmpresa==a.Empresa&&x.IdSucursal==a.Sucursal).Select(x=>x.CodFactura).ToListAsync();
            foreach(var x in filas.Where(x=>ids.Contains(x.IdFactura)&&x.SaldoPendiente>0&&x.FechaVencimiento.HasValue&&x.FechaVencimiento.Value<hoy.AddDays(8)).Take(100))
                Add($"CXP:{x.IdFactura}:{x.FechaVencimiento:yyyyMMdd}","Contabilidad","Cuenta por pagar",x.NumeroDocumento,x.FechaVencimiento!.Value,"contabilidad/cuentas-por-pagar");
        });
        return (items.GroupBy(x=>x.Clave).Select(g=>g.First()).ToList(),errores.Distinct().ToList());
    }
}
