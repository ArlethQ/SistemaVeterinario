using System.Globalization;
using System.Net;
using System.Net.Mail;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

/// <summary>Avisos al tutor basados en fechas de control registradas por el equipo clínico.</summary>
internal static class PrevencionCorreoAutomatico
{
    private const string EsquemaSql = """
        IF OBJECT_ID('dbo.vt_prevencion_correo','U') IS NOT NULL RETURN;
        SET XACT_ABORT ON;
        BEGIN TRAN;
        DECLARE @lock int;
        EXEC @lock=sys.sp_getapplock @Resource='Vet.PrevencionCorreo.v1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
        IF @lock<0 THROW 50001,'No se pudo preparar los avisos preventivos.',1;
        IF OBJECT_ID('dbo.vt_prevencion_correo','U') IS NULL
        BEGIN
            CREATE TABLE dbo.vt_prevencion_correo(
                Id bigint IDENTITY PRIMARY KEY, idEmpresa int NOT NULL, idLocalidad int NOT NULL, idSucursal int NOT NULL,
                Origen varchar(15) NOT NULL, IdOrigen int NOT NULL, Nhcl int NOT NULL, IdTutor int NOT NULL,
                FechaControl date NOT NULL, Categoria nvarchar(40) NOT NULL, Estado nvarchar(30) NOT NULL,
                IntentoUtc datetime2 NULL);
            CREATE UNIQUE INDEX UX_vt_prevencion_correo_control ON dbo.vt_prevencion_correo(idEmpresa,Origen,IdOrigen,FechaControl);
            CREATE INDEX IX_vt_prevencion_correo_estado ON dbo.vt_prevencion_correo(Estado,FechaControl);
        END;
        COMMIT;
        """;

    // Se consideran únicamente registros vigentes con una fecha próxima y una orden que acredita la sucursal.
    // No se generan avisos retroactivos para controles vencidos.
    private const string CandidatosSql = """
        SELECT l.idEmpresa,l.loc_id idLocalidad,l.idSucursal,'Prevencion' Origen,v.vacuna_id IdOrigen,
               p.mas_nhcl Nhcl,t.pa_codigo IdTutor,CONVERT(date,v.vacuna_revacunacion) FechaControl,
               CASE WHEN UPPER(ISNULL(v.vacuna_tipo,'')) LIKE 'DESPARASIT%' THEN N'Desparasitación'
                    WHEN UPPER(ISNULL(v.vacuna_tipo,'')) LIKE 'ANTIPARASIT%' THEN N'Antiparasitario externo'
                    ELSE N'Vacunación' END Categoria,
               RTRIM(ISNULL(t.pa_email,'')) Correo,LTRIM(RTRIM(ISNULL(t.pa_nombres,'')+' '+ISNULL(t.pa_apellidos,''))) Tutor,
               RTRIM(p.mas_nombre) Paciente,RTRIM(e.nombre) Empresa,RTRIM(l.loc_descripcion) Sucursal,
               e.LogoDocumentos Logo
        FROM dbo.vt_vacunas v
        JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=v.vacuna_orden AND o.ordenAten_nhcl=v.vacuna_nhcl
        JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad AND (o.idEmpresa=l.idEmpresa OR o.idEmpresa IS NULL) AND ISNULL(l.loc_estado,'A')='A'
        JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa AND e.estado=1
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
        JOIN dbo.vt_pacientes p ON p.mas_nhcl=v.vacuna_nhcl AND (p.idEmpresa=l.idEmpresa OR p.idEmpresa IS NULL)
        JOIN dbo.vt_clientes t ON t.pa_codigo=p.mas_idcliente AND t.idEmpresa=l.idEmpresa AND ISNULL(t.pa_estado,'A')='A'
        WHERE ISNULL(v.vacuna_estado,'A')='A' AND ISNULL(o.ordenAten_estado,'A')<>'I' AND v.vacuna_revacunacion>=@Hoy AND v.vacuna_revacunacion<@Hasta
          AND (UPPER(ISNULL(v.vacuna_tipo,N'Vacunación')) LIKE 'VACUN%' OR UPPER(v.vacuna_tipo) LIKE 'DESPARASIT%' OR UPPER(v.vacuna_tipo) LIKE 'ANTIPARASIT%')
          AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
          AND NOT EXISTS (
              SELECT 1 FROM dbo.vt_vacunas x
              JOIN dbo.vt_ordenAtencion xo ON xo.ordenAten_id=x.vacuna_orden AND xo.ordenAten_nhcl=x.vacuna_nhcl
              JOIN dbo.vt_localidades xl ON xl.loc_id=xo.ordenAten_idlocalidad AND xl.idEmpresa=l.idEmpresa
              WHERE x.vacuna_nhcl=v.vacuna_nhcl AND ISNULL(x.vacuna_estado,'A')='A'
                AND (x.vacuna_fecha>v.vacuna_fecha OR (x.vacuna_fecha=v.vacuna_fecha AND x.vacuna_id>v.vacuna_id))
                AND (x.vacuna_idprod=v.vacuna_idprod
                     OR (UPPER(ISNULL(v.vacuna_tipo,'')) LIKE 'DESPARASIT%' AND UPPER(ISNULL(x.vacuna_tipo,'')) LIKE 'DESPARASIT%')
                     OR (UPPER(ISNULL(v.vacuna_tipo,'')) LIKE 'ANTIPARASIT%' AND UPPER(ISNULL(x.vacuna_tipo,'')) LIKE 'ANTIPARASIT%')))
        UNION ALL
        SELECT l.idEmpresa,l.loc_id,l.idSucursal,'Control',f.sec,p.mas_nhcl,t.pa_codigo,
               CONVERT(date,TRY_CONVERT(datetime,f.contmtiempo)),N'Control clínico',
               RTRIM(ISNULL(t.pa_email,'')),LTRIM(RTRIM(ISNULL(t.pa_nombres,'')+' '+ISNULL(t.pa_apellidos,''))),
               RTRIM(p.mas_nombre),RTRIM(e.nombre),RTRIM(l.loc_descripcion),e.LogoDocumentos
        FROM dbo.vt_fichamedica f
        JOIN dbo.vt_ordenAtencion o ON o.ordenAten_id=f.med_orden AND o.ordenAten_nhcl=f.med_nhcl
        JOIN dbo.vt_localidades l ON l.loc_id=o.ordenAten_idlocalidad AND (o.idEmpresa=l.idEmpresa OR o.idEmpresa IS NULL) AND ISNULL(l.loc_estado,'A')='A'
        JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa AND e.estado=1
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
        JOIN dbo.vt_pacientes p ON p.mas_nhcl=f.med_nhcl AND (p.idEmpresa=l.idEmpresa OR p.idEmpresa IS NULL)
        JOIN dbo.vt_clientes t ON t.pa_codigo=p.mas_idcliente AND t.idEmpresa=l.idEmpresa AND ISNULL(t.pa_estado,'A')='A'
        WHERE ISNULL(f.med_estado,'A')='A' AND ISNULL(o.ordenAten_estado,'A')<>'I' AND TRY_CONVERT(datetime,f.contmtiempo)>=@Hoy AND TRY_CONVERT(datetime,f.contmtiempo)<@Hasta
          AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
          AND NOT EXISTS (
              SELECT 1 FROM dbo.vt_fichamedica x
              JOIN dbo.vt_ordenAtencion xo ON xo.ordenAten_id=x.med_orden AND xo.ordenAten_nhcl=x.med_nhcl
              JOIN dbo.vt_localidades xl ON xl.loc_id=xo.ordenAten_idlocalidad AND xl.idEmpresa=l.idEmpresa
              WHERE x.med_nhcl=f.med_nhcl AND ISNULL(x.med_estado,'A')='A' AND x.sec>f.sec)
          AND NOT EXISTS (
              SELECT 1 FROM dbo.vt_citas c
              JOIN dbo.vt_localidades cl ON cl.loc_id=c.ci_localidad AND cl.idEmpresa=l.idEmpresa
              WHERE c.ci_nhcl=f.med_nhcl AND (c.idEmpresa=l.idEmpresa OR c.idEmpresa IS NULL)
                AND CONVERT(date,c.ci_fecha)=CONVERT(date,TRY_CONVERT(datetime,f.contmtiempo))
                AND ISNULL(c.ci_estado,'A')='A' AND ISNULL(c.ci_estadocita,'N') IN ('N','C'))
        """;

    private sealed class Pendiente
    {
        public long Id { get; set; }
        public DateTime FechaControl { get; set; }
        public string Categoria { get; set; } = "";
    }
    private sealed class Destino
    {
        public string Correo { get; set; } = "";
        public string Tutor { get; set; } = "";
        public string Paciente { get; set; } = "";
        public string Empresa { get; set; } = "";
        public string Sucursal { get; set; } = "";
        public byte[]? Logo { get; set; }
    }

    internal static async Task ProcesarAsync(ISqlDataService db, IEmailService correo, ILogger logger, CancellationToken ct)
    {
        var ahora=RecordatorioService.Ahora;
        if (ahora.Hour<9) return;
        await db.ExecuteAsync(EsquemaSql);
        var fechas=new { Hoy=ahora.Date,Hasta=ahora.Date.AddDays(4) };
        // Reservar los avisos en una cola persistente. La clave única evita repetirlos incluso entre instancias.
        await db.ExecuteAsync($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            DECLARE @lock int;
            EXEC @lock=sys.sp_getapplock @Resource='Vet.PrevencionCorreo.Cola', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
            IF @lock<0 THROW 50001,'No se pudo verificar los avisos preventivos.',1;
            UPDATE dbo.vt_prevencion_correo SET Estado=N'Revisar envío'
            WHERE Estado='Enviando' AND IntentoUtc<DATEADD(minute,-15,SYSUTCDATETIME());
            ;WITH candidatos AS ({CandidatosSql})
            INSERT dbo.vt_prevencion_correo(idEmpresa,idLocalidad,idSucursal,Origen,IdOrigen,Nhcl,IdTutor,FechaControl,Categoria,Estado)
            SELECT TOP 40 c.idEmpresa,c.idLocalidad,c.idSucursal,c.Origen,c.IdOrigen,c.Nhcl,c.IdTutor,c.FechaControl,c.Categoria,'Programado'
            FROM candidatos c
            WHERE NULLIF(c.Correo,'') IS NOT NULL AND NOT EXISTS(
                SELECT 1 FROM dbo.vt_prevencion_correo q
                WHERE q.idEmpresa=c.idEmpresa AND q.Origen=c.Origen AND q.IdOrigen=c.IdOrigen AND q.FechaControl=c.FechaControl)
            ORDER BY c.FechaControl,c.IdOrigen;
            UPDATE dbo.vt_prevencion_correo SET Estado='Cancelado' WHERE Estado='Programado' AND FechaControl<@Hoy;
            COMMIT;
            """,fechas);
        for (int i=0;i<20&&!ct.IsCancellationRequested;i++)
        {
            var p=await db.QueryFirstOrDefaultAsync<Pendiente>("""
                ;WITH cola AS(
                    SELECT TOP 1 * FROM dbo.vt_prevencion_correo WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                    WHERE Estado='Programado' AND FechaControl>=@Hoy ORDER BY FechaControl,Id)
                UPDATE cola SET Estado='Enviando',IntentoUtc=SYSUTCDATETIME()
                OUTPUT inserted.Id,inserted.FechaControl,inserted.Categoria;
                """,fechas);
            if(p is null) break;
            string estado="Fallido";
            try
            {
                var d=await db.QueryFirstOrDefaultAsync<Destino>($"""
                    ;WITH candidatos AS ({CandidatosSql})
                    SELECT TOP 1 c.Correo,c.Tutor,c.Paciente,c.Empresa,c.Sucursal,c.Logo
                    FROM dbo.vt_prevencion_correo q JOIN candidatos c
                      ON c.idEmpresa=q.idEmpresa AND c.idLocalidad=q.idLocalidad AND c.idSucursal=q.idSucursal
                      AND c.Origen=q.Origen AND c.IdOrigen=q.IdOrigen AND c.FechaControl=q.FechaControl
                      AND c.Nhcl=q.Nhcl AND c.IdTutor=q.IdTutor
                    WHERE q.Id=@Id AND q.Estado='Enviando';
                    """,new {p.Id,fechas.Hoy,fechas.Hasta});
                if(d is null) estado="Cancelado";
                else if(!MailAddress.TryCreate(d.Correo,out var direccion)) estado="Sin destinatario";
                else
                {
                    var tutor = WebUtility.HtmlEncode(d.Tutor);
                    var paciente = WebUtility.HtmlEncode(d.Paciente);
                    var fecha = p.FechaControl.ToString("dddd, dd 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-EC"));
                    var detalles = PlantillaCorreoEmpresarial.TarjetaDetalles(
                        ("Mascota", d.Paciente),
                        ("Motivo", p.Categoria),
                        ("Fecha prevista", fecha),
                        ("Sucursal", d.Sucursal));
                    var cuerpoHtml = $"""
                        <p style="margin:0 0 12px;">Hola <strong>{tutor}</strong>,</p>
                        <p style="margin:0 0 4px;">Te recordamos el próximo control preventivo registrado para <strong>{paciente}</strong>.</p>
                        {detalles}
                        <p style="margin:0 0 10px;">Comunícate con tu veterinaria para confirmar o agendar una cita.</p>
                        <p style="margin:0;">Gracias por confiar en nosotros.</p>
                        """;
                    var html = PlantillaCorreoEmpresarial.Construir(
                        d.Empresa,
                        string.IsNullOrWhiteSpace(d.Sucursal) ? "Cuidado preventivo" : $"Sucursal {d.Sucursal}",
                        "CUIDADO PREVENTIVO",
                        "Recordatorio de cuidado preventivo",
                        cuerpoHtml,
                        "Este aviso no es una cita confirmada ni una indicación de tratamiento.",
                        tieneLogo: d.Logo is { Length: > 0 },
                        colorBadgeFondo: "#dcfce7",
                        colorBadgeTexto: "#15803d");
                    await correo.EnviarAsync(direccion.Address, "Recordatorio de cuidado de tu mascota", html, ct, logoInline: d.Logo);
                    estado="Enviado";
                }
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){throw;}
            catch(Exception ex){logger.LogWarning(ex,"No se pudo enviar el aviso preventivo {Id}.",p.Id);}
            await db.ExecuteAsync("UPDATE dbo.vt_prevencion_correo SET Estado=@Estado WHERE Id=@Id AND Estado='Enviando'",new{p.Id,Estado=estado});
        }
    }
}
