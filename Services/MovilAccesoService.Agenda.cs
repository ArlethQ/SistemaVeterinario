using Dapper;

namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private const string VinculoVigenteSql = """
        EXISTS(SELECT 1 FROM dbo.vt_clientes_movil_vinculo v
          JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa AND ISNULL(c.pa_estado,'A')='A'
          JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND a.Activo=1 AND a.DebeCambiarClave=0
            AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
          JOIN dbo.vt_pacientes p ON p.mas_idcliente=v.PaCodigo AND (p.idEmpresa=v.IdEmpresa OR (p.idEmpresa IS NULL AND v.IdEmpresa=1000001))
          WHERE v.IdVinculo=@IdVinculo AND v.IdAcceso=@IdAcceso AND v.IdEmpresa=@IdEmpresa AND v.Estado='A'
            AND p.mas_nhcl=@Nhcl AND p.mas_estado='A' AND ISNULL(p.fallecido,0)=0)
        """;

    private static readonly SemaphoreSlim SchemaConsultasLock = new(1,1);
    private static bool _schemaConsultas;
    private async Task AsegurarConsultasMovilAsync()
    {
        if (_schemaConsultas) return;
        await SchemaConsultasLock.WaitAsync();
        try
        {
            if (_schemaConsultas) return;
            await db.ExecuteAsync("""
                SET XACT_ABORT ON;
                BEGIN TRAN;
                DECLARE @lock int;
                EXEC @lock=sys.sp_getapplock @Resource='Vet.MovilConsultas.v1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
                IF @lock<0 THROW 50001,'No se pudo preparar el módulo móvil.',1;
                IF OBJECT_ID('dbo.vt_movil_cita_accion','U') IS NULL
                    CREATE TABLE dbo.vt_movil_cita_accion(
                        Id int IDENTITY PRIMARY KEY, IdCita int NOT NULL, IdVinculo int NOT NULL, IdAcceso int NOT NULL,
                        IdEmpresa int NOT NULL, Accion varchar(20) NOT NULL, FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME());
                IF OBJECT_ID('dbo.vt_movil_notificacion','U') IS NULL
                    CREATE TABLE dbo.vt_movil_notificacion(
                        Id int IDENTITY PRIMARY KEY, IdVinculo int NOT NULL, IdEmpresa int NOT NULL, Nhcl int NOT NULL,
                        IdReferencia int NOT NULL, ClaveEstado varchar(40) NOT NULL, Titulo nvarchar(150) NOT NULL,
                        Mensaje nvarchar(400) NOT NULL, Leida bit NOT NULL DEFAULT 0, FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        CONSTRAINT UQ_vt_movil_notificacion UNIQUE(IdVinculo,IdEmpresa,Nhcl,IdReferencia,ClaveEstado));
                COMMIT;
                """);
            _schemaConsultas=true;
        }
        finally { SchemaConsultasLock.Release(); }
    }

    public async Task<int> AgendarMovilAsync(AlcanceMovil a,int nhcl,int idLocalidad,int idMedico,DateTime fecha,string hora,string? observacion)
    {
        if(idLocalidad<=0 || idMedico<=0 || !TimeSpan.TryParse(hora,out var t) || t<TimeSpan.Zero || t>=TimeSpan.FromDays(1)) return 0;
        hora=t.ToString(@"hh\:mm");
        if(!(await SlotsMovilAsync(a,idLocalidad,idMedico,fecha)).Contains(hora)) return 0;
        if(observacion?.Length>250) return 0;
        await AsegurarConsultasMovilAsync();
        await CitaCorreoAutomatico.AsegurarEsquemaAsync(db);
        var id=await db.ExecuteScalarAsync<int>($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            IF NOT ({VinculoVigenteSql}) OR NOT EXISTS(SELECT 1 FROM dbo.vt_usuarios u WHERE u.user_numero=@IdMedico AND {MedicoHorarioSql})
              OR DATEADD(minute,DATEDIFF(minute,CAST('00:00' AS time),TRY_CONVERT(time,@Hora)),CAST(@Fecha AS datetime))<=DATEADD(hour,-5,SYSUTCDATETIME())
              OR EXISTS(SELECT 1 FROM dbo.vt_citas c WITH(UPDLOCK,HOLDLOCK)
                 WHERE c.ci_usuario=@IdMedico AND (c.idEmpresa=@IdEmpresa OR (c.idEmpresa IS NULL AND EXISTS(SELECT 1 FROM dbo.vt_localidades loc WHERE loc.loc_id=c.ci_localidad AND loc.idEmpresa=@IdEmpresa))) AND c.ci_fecha>=@Fecha AND c.ci_fecha<DATEADD(day,1,@Fecha)
                   AND DATEDIFF(minute,TRY_CONVERT(time,@Hora),TRY_CONVERT(time,c.ci_hora))=0 AND ({CitaEstadoSql})<>'X')
            BEGIN
                ROLLBACK; SELECT 0; RETURN;
            END;
            INSERT dbo.vt_citas(ci_nombre,ci_nombremas,ci_fecha,ci_hora,ci_estadocita,ci_telefono,ci_observacion,
              ci_localidad,ci_usuario,ci_usuarioEjecuta,ci_nhcl,ci_estado,ci_tipoConsulta,ci_modalidad,ci_email,ci_tipo,idEmpresa)
            SELECT LTRIM(RTRIM(CONCAT(c.pa_nombres,' ',c.pa_apellidos))),p.mas_nombre,@Fecha,@Hora,'N',c.pa_movil,@Observacion,
              @IdLocalidad,@IdMedico,0,@Nhcl,'A',1,'PRESENCIAL',c.pa_email,'M',@IdEmpresa
            FROM dbo.vt_clientes c JOIN dbo.vt_pacientes p ON p.mas_idcliente=c.pa_codigo
            WHERE c.pa_codigo=@PaCodigo AND c.idEmpresa=@IdEmpresa AND p.mas_nhcl=@Nhcl AND (p.idEmpresa=@IdEmpresa OR (p.idEmpresa IS NULL AND @IdEmpresa=1000001));
            DECLARE @IdCita int=CAST(SCOPE_IDENTITY() AS int);
            INSERT dbo.vt_movil_cita_accion(IdCita,IdVinculo,IdAcceso,IdEmpresa,Accion)
            VALUES(@IdCita,@IdVinculo,@IdAcceso,@IdEmpresa,'AGENDAR');
            {CitaCorreoAutomatico.ProgramarSql}
            COMMIT;
            SELECT @IdCita;
            """,new { a.IdEmpresa,a.IdAcceso,a.IdVinculo,a.PaCodigo,Nhcl=nhcl,IdLocalidad=idLocalidad,IdMedico=idMedico,Fecha=fecha.Date,Hora=hora,Observacion=observacion?.Trim()??"" });
        return id;
    }

    public async Task<bool> EstadoCitaMovilAsync(AlcanceMovil a,int nhcl,int idCita,bool confirmar)
    {
        await AsegurarConsultasMovilAsync();
        await CitaCorreoAutomatico.AsegurarEsquemaAsync(db);
        return await db.ExecuteScalarAsync<int>($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            UPDATE c SET ci_estadocita=@Estado,ci_estado=CASE WHEN @Estado='X' THEN 'I' ELSE 'A' END
            FROM dbo.vt_citas c JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad AND l.idEmpresa=@IdEmpresa
            WHERE c.ci_id=@IdCita AND c.ci_nhcl=@Nhcl AND (c.idEmpresa=@IdEmpresa OR c.idEmpresa IS NULL)
              AND ({CitaEstadoSql}) IN ('N','C') AND {VinculoVigenteSql}
              AND DATEADD(minute,DATEDIFF(minute,CAST('00:00' AS time),TRY_CONVERT(time,c.ci_hora)),CAST(CAST(c.ci_fecha AS date) AS datetime))>DATEADD(hour,-5,SYSUTCDATETIME());
            DECLARE @Cantidad int=@@ROWCOUNT;
            IF @Cantidad>0
            BEGIN
              INSERT dbo.vt_movil_cita_accion(IdCita,IdVinculo,IdAcceso,IdEmpresa,Accion)
              VALUES(@IdCita,@IdVinculo,@IdAcceso,@IdEmpresa,CASE WHEN @Estado='C' THEN 'CONFIRMAR' ELSE 'CANCELAR' END);
              IF @Estado='X' UPDATE dbo.vt_cita_correo SET Estado='Cancelado' WHERE IdCita=@IdCita AND idEmpresa=@IdEmpresa AND Estado='Programado';
            END;
            COMMIT;
            SELECT @Cantidad;
            """,new { a.IdEmpresa,a.IdAcceso,a.IdVinculo,Nhcl=nhcl,IdCita=idCita,Estado=confirmar?"C":"X" })>0;
    }

    private sealed class CirugiaMovilRow
    {
        public int IdCirugia { get; set; }
        public int IdOrden { get; set; }
        public DateTime Fecha { get; set; }
        public string Procedimiento { get; set; }="";
        public string Medico { get; set; }="";
        public string HoraInicio { get; set; }="";
        public string HoraFin { get; set; }="";
        public DateTime? InicioCirugia { get; set; }
        public DateTime? FinCirugia { get; set; }
        public DateTime? Ingreso { get; set; }
        public DateTime? Recuperacion { get; set; }
    }

    private async Task<CirugiaMovilRow?> BuscarCirugiaMovilAsync(AlcanceMovil a,int nhcl)
    {
        var columnas=await ColumnasMovilAsync("qvt_calendario_cirugias");
        if(columnas.Count==0 || !columnas.Contains("id_orden")) return null;
        var colsProtocolo=await ColumnasMovilAsync("qvt_Protocolo");
        string filtroCirugia=colsProtocolo.Contains("id_cirugia")?"AND (p.id_cirugia=q.sec OR (ISNULL(p.id_cirugia,0)=0 AND NOT EXISTS(SELECT 1 FROM dbo.qvt_calendario_cirugias otra WHERE otra.id_orden=q.id_orden AND otra.sec<>q.sec AND ISNULL(otra.estado,'A')='A')))":"AND NOT EXISTS(SELECT 1 FROM dbo.qvt_calendario_cirugias otra WHERE otra.id_orden=q.id_orden AND otra.sec<>q.sec AND ISNULL(otra.estado,'A')='A')";
        return await db.QueryFirstOrDefaultAsync<CirugiaMovilRow>($"""
            SELECT TOP 1 q.sec AS IdCirugia,ISNULL(q.id_orden,0) AS IdOrden,q.fechacirugia AS Fecha,
              RTRIM(ISNULL(q.nomprocedimiento,'')) AS Procedimiento,RTRIM(ISNULL(q.nommedico,'')) AS Medico,
              RTRIM(ISNULL(q.horainicio,'')) AS HoraInicio,RTRIM(ISNULL(q.horafinalizacion,'')) AS HoraFin,
              prot.InicioCirugia,prot.FinCirugia,ing.Ingreso,o.ordenAten_fechaInicioRecuperacion AS Recuperacion
            FROM dbo.qvt_calendario_cirugias q
            JOIN dbo.vt_localidades l ON l.loc_id=q.localidad AND l.idEmpresa=@IdEmpresa
            JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=q.id_orden AND o.ordenAten_nhcl=q.nhcl
            OUTER APPLY(SELECT TOP 1
                TRY_CONVERT(datetime,CONCAT(CONVERT(varchar(10),COALESCE(p.fecha,o.ordenAten_fecha),23),' ',NULLIF(RTRIM(p.horaInicio),''))) AS InicioCirugia,
                TRY_CONVERT(datetime,CONCAT(CONVERT(varchar(10),COALESCE(p.fecha,o.ordenAten_fecha),23),' ',NULLIF(RTRIM(p.horaFin),''))) AS FinCirugia
              FROM dbo.qvt_Protocolo p WHERE p.idOrden=o.ordenAten_id {filtroCirugia} ORDER BY p.id DESC) prot
            OUTER APPLY(SELECT MIN(i.fechaIngreso) AS Ingreso FROM dbo.hvt_ingresoHospitalizacion i
                WHERE i.idOrden=o.ordenAten_id AND ISNULL(i.estado,'A')='A') ing
            WHERE {OrdenMovilSql} AND q.nhcl=@Nhcl AND ISNULL(q.estado,'A')='A'
              AND ISNULL(o.ordenAten_estado,'A') NOT IN ('T','P','I') AND ISNULL(o.cierrehospi,'N')<>'S'
              AND o.ordenAten_fechaFinRecuperacion IS NULL AND NOT EXISTS(SELECT 1 FROM dbo.qvt_formulario_alta f WHERE f.idOrden=o.ordenAten_id)
            ORDER BY CASE WHEN o.ordenAten_fechaInicioRecuperacion IS NOT NULL OR prot.InicioCirugia IS NOT NULL OR ing.Ingreso IS NOT NULL THEN 0 ELSE 1 END,
              q.fechacirugia,q.horainicio,q.sec
            """,ParametrosMovil(a,nhcl));
    }

    private static readonly string[] ClavesCirugiaMovil=["PARA_CIRUGIA","PRE_CIRUGIA","EN_CIRUGIA","EN_RECUPERACION"];
    private static readonly string[] TitulosCirugiaMovil=["Para cirugía","Precirugía","En cirugía","En recuperación"];
    private static int EtapaActual(CirugiaMovilRow c) => c.Recuperacion.HasValue || c.FinCirugia.HasValue ? 3 : c.InicioCirugia.HasValue ? 2 : c.Ingreso.HasValue ? 1 : 0;

    public async Task<object?> CirugiaMovilAsync(AlcanceMovil a,int nhcl)
    {
        var c=await BuscarCirugiaMovilAsync(a,nhcl);
        if(c is null) return null;
        int etapa=EtapaActual(c);
        DateTime?[] fechas=[null,c.Ingreso,c.InicioCirugia,c.Recuperacion??c.FinCirugia];
        return new { c.IdCirugia,c.IdOrden,estadoClave=ClavesCirugiaMovil[etapa],estadoEtiqueta=TitulosCirugiaMovil[etapa],
            fechaCirugia=c.Fecha.ToString("dd/MM/yyyy"),c.Procedimiento,medicoResponsable=c.Medico,
            tiempoEstimado=TimeSpan.TryParse(c.HoraInicio,out var ini)&&TimeSpan.TryParse(c.HoraFin,out var fin)&&fin>ini ? $"{(fin-ini).TotalMinutes:0} min" : "",
            observaciones="",etapas=ClavesCirugiaMovil.Select((clave,i)=>new { clave,titulo=TitulosCirugiaMovil[i],descripcion=TitulosCirugiaMovil[i],
                estado=i<etapa?"completado":i==etapa?"en_proceso":"pendiente",fechaHoraTexto=fechas[i]?.ToString("dd/MM/yyyy HH:mm")??"" }).ToList() };
    }

    private const string NotificacionMascotaSql = """
        EXISTS(SELECT 1 FROM dbo.vt_pacientes p WHERE p.mas_nhcl=n.Nhcl AND p.mas_idcliente=@PaCodigo
          AND (p.idEmpresa=@IdEmpresa OR (p.idEmpresa IS NULL AND @IdEmpresa=1000001)) AND p.mas_estado='A' AND ISNULL(p.fallecido,0)=0)
        """;

    public async Task<List<Dictionary<string,object?>>> NotificacionesMovilAsync(AlcanceMovil a)
    {
        await AsegurarConsultasMovilAsync();
        var mascotas=await db.QueryAsync<int>("""
            SELECT mas_nhcl FROM dbo.vt_pacientes WHERE mas_idcliente=@PaCodigo
            AND (idEmpresa=@IdEmpresa OR (idEmpresa IS NULL AND @IdEmpresa=1000001)) AND mas_estado='A' AND ISNULL(fallecido,0)=0
            """,a);
        foreach(var nhcl in mascotas)
        {
            var c=await BuscarCirugiaMovilAsync(a,nhcl);
            if(c is not null)
            {
                var etapa=EtapaActual(c);
                await db.ExecuteAsync($"""
                    INSERT dbo.vt_movil_notificacion(IdVinculo,IdEmpresa,Nhcl,IdReferencia,ClaveEstado,Titulo,Mensaje)
                    SELECT @IdVinculo,@IdEmpresa,@Nhcl,@IdReferencia,@Clave,@Titulo,@Mensaje
                    WHERE {VinculoVigenteSql}
                      AND NOT EXISTS(SELECT 1 FROM dbo.vt_movil_notificacion WITH(UPDLOCK,HOLDLOCK)
                        WHERE IdVinculo=@IdVinculo AND IdEmpresa=@IdEmpresa AND Nhcl=@Nhcl AND IdReferencia=@IdReferencia AND ClaveEstado=@Clave)
                    """,new { a.IdEmpresa,a.IdVinculo,a.IdAcceso,Nhcl=nhcl,IdReferencia=c.IdCirugia,Clave=ClavesCirugiaMovil[etapa],
                        Titulo=TitulosCirugiaMovil[etapa],Mensaje=$"El estado de la cirugía de tu mascota es: {TitulosCirugiaMovil[etapa]}." });
            }

            // Notificaciones automáticas de Peluquería en vivo
            if (await db.ExecuteScalarAsync<int>("SELECT CASE WHEN OBJECT_ID('dbo.vt_peluqueria_orden', 'U') IS NOT NULL THEN 1 ELSE 0 END") == 1)
            {
                var pel = await db.QueryFirstOrDefaultAsync<(int IdOrden, string Estado, string Mascota)?>(
                    """
                    SELECT TOP (1) IdOrden, Estado, MascotaNombre
                    FROM dbo.vt_peluqueria_orden WITH (NOLOCK)
                    WHERE IdEmpresa=@IdEmpresa AND Nhcl=@Nhcl AND Estado IN ('PREPARANDO','EN_SERVICIO','EN_BANO','EN_CORTE','LISTO_RETIRO')
                    ORDER BY FechaActualizacion DESC, IdOrden DESC;
                    """, new { a.IdEmpresa, Nhcl = nhcl });
                if (pel is { } pAct)
                {
                    var (clavePel, tituloPel, msgPel) = PeluqueriaService.NormalizarEstadoOrden(pAct.Estado) switch
                    {
                        "PREPARANDO" => ("PELUQUERIA_PREPARANDO", "Peluquería: Preparando para servicio", $"{pAct.Mascota} está siendo preparado para su servicio."),
                        "EN_SERVICIO" => ("PELUQUERIA_EN_SERVICIO", "Peluquería: En servicio", $"{pAct.Mascota} está siendo atendido en peluquería."),
                        _ => ("PELUQUERIA_LISTO_RETIRO", "Peluquería: ¡Listo para retirar!", $"{pAct.Mascota} está listo para ser retirado.")
                    };
                    await db.ExecuteAsync($"""
                        INSERT dbo.vt_movil_notificacion(IdVinculo,IdEmpresa,Nhcl,IdReferencia,ClaveEstado,Titulo,Mensaje)
                        SELECT @IdVinculo,@IdEmpresa,@Nhcl,@IdReferencia,@Clave,@Titulo,@Mensaje
                        WHERE {VinculoVigenteSql}
                          AND NOT EXISTS(SELECT 1 FROM dbo.vt_movil_notificacion WITH(UPDLOCK,HOLDLOCK)
                            WHERE IdVinculo=@IdVinculo AND IdEmpresa=@IdEmpresa AND Nhcl=@Nhcl AND IdReferencia=@IdReferencia AND ClaveEstado=@Clave)
                        """, new { a.IdEmpresa, a.IdVinculo, a.IdAcceso, Nhcl = nhcl, IdReferencia = pAct.IdOrden, Clave = clavePel, Titulo = tituloPel, Mensaje = msgPel });
                }
            }
        }
        return await FilasMovilAsync($"""
            SELECT n.Id AS id,n.Nhcl AS nhcl,n.IdReferencia AS idReferencia,n.ClaveEstado AS claveEstado,
              n.Titulo AS titulo,n.Mensaje AS mensaje,n.Leida AS leida,
              CONCAT(CONVERT(varchar(10),DATEADD(hour,-5,n.FechaUtc),103),' ',CONVERT(varchar(5),DATEADD(hour,-5,n.FechaUtc),108)) AS fechaTexto
            FROM dbo.vt_movil_notificacion n WHERE n.IdVinculo=@IdVinculo AND n.IdEmpresa=@IdEmpresa AND {NotificacionMascotaSql}
            ORDER BY n.FechaUtc DESC,n.Id DESC
            """,a);
    }

    public async Task<bool> LeerNotificacionesMovilAsync(AlcanceMovil a,int? id)
    {
        await AsegurarConsultasMovilAsync();
        return await db.ExecuteAsync($"""
            UPDATE n SET Leida=1 FROM dbo.vt_movil_notificacion n
            WHERE n.IdVinculo=@IdVinculo AND n.IdEmpresa=@IdEmpresa AND (@Id IS NULL OR n.Id=@Id) AND {NotificacionMascotaSql}
            """,new { a.IdVinculo,a.IdEmpresa,a.PaCodigo,Id=id })>0;
    }
}
