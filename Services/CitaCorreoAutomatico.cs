using System.Globalization;
using System.Net;
using System.Net.Mail;
using HosvetKardex.Web.Data;

namespace HosvetKardex.Web.Services;

// Cola persistente de correos de agenda. No se envían citas históricas al iniciar el servicio.
internal static class CitaCorreoAutomatico
{
    internal static Task AsegurarEsquemaAsync(ISqlDataService db) => db.ExecuteAsync("""
        IF OBJECT_ID('dbo.vt_cita_correo','U') IS NOT NULL RETURN;
        SET XACT_ABORT ON;
        BEGIN TRAN;
        DECLARE @lock int;
        EXEC @lock=sys.sp_getapplock @Resource='Vet.CitaCorreo.v1', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
        IF @lock < 0 THROW 50001,'No se pudo preparar los avisos de agenda.',1;
        IF OBJECT_ID('dbo.vt_cita_correo','U') IS NULL
        BEGIN
            CREATE TABLE dbo.vt_cita_correo (
                Id bigint IDENTITY PRIMARY KEY, IdCita int NOT NULL, idEmpresa int NOT NULL, idLocalidad int NOT NULL,
                idSucursal int NOT NULL, Nhcl int NOT NULL, IdTutor int NOT NULL, FechaCita datetime2(0) NOT NULL,
                Tipo varchar(20) NOT NULL, FechaEnvio datetime2(0) NOT NULL, Estado nvarchar(30) NOT NULL DEFAULT 'Programado',
                IntentoUtc datetime2 NULL);
            CREATE INDEX IX_vt_cita_correo_pendiente ON dbo.vt_cita_correo(Estado,FechaEnvio);
            CREATE INDEX IX_vt_cita_correo_cita ON dbo.vt_cita_correo(IdCita,idEmpresa,FechaCita,Tipo);
        END;
        COMMIT;
        """);

    // Fecha y hora locales de Ecuador, leídas de la cita persistida (no de valores de pantalla).
    private const string FechaCitaSql = """
        DATEADD(second,DATEDIFF(second,CONVERT(time(0),'00:00:00'),TRY_CONVERT(time(0),c.ci_hora)),
            CONVERT(datetime2(0),CONVERT(date,c.ci_fecha)))
        """;

    // Se ejecuta dentro de la misma transacción que guarda/reagenda la cita.
    // @IdCita identifica la cita que acaba de guardar una operación previamente autorizada.
    internal static string ProgramarSql => $"""
        DECLARE @AhoraCorreo datetime2(0)=DATEADD(hour,-5,SYSUTCDATETIME());
        UPDATE q SET Estado='Cancelado'
        FROM dbo.vt_cita_correo q JOIN dbo.vt_citas c ON c.ci_id=q.IdCita AND c.idEmpresa=q.idEmpresa
        WHERE c.ci_id=@IdCita AND q.Estado='Programado'
          AND (q.idLocalidad<>c.ci_localidad OR q.FechaCita<>{FechaCitaSql});
        INSERT dbo.vt_cita_correo(IdCita,idEmpresa,idLocalidad,idSucursal,Nhcl,IdTutor,FechaCita,Tipo,FechaEnvio)
        SELECT c.ci_id,l.idEmpresa,l.loc_id,l.idSucursal,p.mas_nhcl,t.pa_codigo,fecha.FechaCita,envio.Tipo,envio.FechaEnvio
        FROM dbo.vt_citas c
        JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad AND l.idEmpresa=c.idEmpresa AND ISNULL(l.loc_estado,'A')='A'
        JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa AND e.estado=1
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
        JOIN dbo.vt_pacientes p ON p.mas_nhcl=c.ci_nhcl AND (p.idEmpresa=l.idEmpresa OR p.idEmpresa IS NULL)
        JOIN dbo.vt_clientes t ON t.pa_codigo=p.mas_idcliente AND t.idEmpresa=l.idEmpresa AND ISNULL(t.pa_estado,'A')='A'
        CROSS APPLY (VALUES ({FechaCitaSql})) fecha(FechaCita)
        CROSS APPLY (VALUES ('Confirmacion',@AhoraCorreo),('Recordatorio',DATEADD(hour,-24,fecha.FechaCita))) envio(Tipo,FechaEnvio)
        WHERE c.ci_id=@IdCita AND ISNULL(c.ci_estado,'A')='A' AND ISNULL(c.ci_estadocita,'N') IN ('N','C')
          AND fecha.FechaCita>@AhoraCorreo
          AND (envio.Tipo='Confirmacion' OR envio.FechaEnvio>@AhoraCorreo)
          AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
          AND NOT EXISTS (
            SELECT 1 FROM dbo.vt_cita_correo q WITH(UPDLOCK,HOLDLOCK)
            WHERE q.IdCita=c.ci_id AND q.idEmpresa=l.idEmpresa AND q.idLocalidad=l.loc_id AND q.idSucursal=l.idSucursal
              AND q.FechaCita=fecha.FechaCita AND q.Tipo=envio.Tipo AND q.Estado<>'Cancelado');
        """;

    // Aviso de cancelación. ActivaSql va antes de cancelar y CancelarSql después, en la misma transacción.
    // Usa su propio estado de espera: 'Programado' se descarta solo cuando la cita deja de estar vigente.
    internal const string ActivaSql = """
        DECLARE @CitaActiva bit=CASE WHEN EXISTS(SELECT 1 FROM dbo.vt_citas WHERE ci_id=@IdCita
            AND ISNULL(ci_estado,'A')='A' AND ISNULL(ci_estadocita,'N') IN ('N','C')) THEN 1 ELSE 0 END;
        """;

    internal static string CancelarSql => $"""
        DECLARE @AhoraCorreo datetime2(0)=DATEADD(hour,-5,SYSUTCDATETIME());
        UPDATE dbo.vt_cita_correo SET Estado='Cancelado' WHERE IdCita=@IdCita AND Estado='Programado';
        IF @CitaActiva=1
        INSERT dbo.vt_cita_correo(IdCita,idEmpresa,idLocalidad,idSucursal,Nhcl,IdTutor,FechaCita,Tipo,FechaEnvio,Estado)
        SELECT c.ci_id,l.idEmpresa,l.loc_id,l.idSucursal,p.mas_nhcl,t.pa_codigo,fecha.FechaCita,'Cancelacion',@AhoraCorreo,'Por avisar'
        FROM dbo.vt_citas c
        JOIN dbo.vt_localidades l ON l.loc_id=c.ci_localidad AND l.idEmpresa=c.idEmpresa AND ISNULL(l.loc_estado,'A')='A'
        JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa AND e.estado=1
        JOIN dbo.SUCURSAL s ON s.idEmpresa=l.idEmpresa AND s.idSucursal=l.idSucursal AND s.estado=1
        JOIN dbo.vt_pacientes p ON p.mas_nhcl=c.ci_nhcl AND (p.idEmpresa=l.idEmpresa OR p.idEmpresa IS NULL)
        JOIN dbo.vt_clientes t ON t.pa_codigo=p.mas_idcliente AND t.idEmpresa=l.idEmpresa AND ISNULL(t.pa_estado,'A')='A'
        CROSS APPLY (VALUES ({FechaCitaSql})) fecha(FechaCita)
        WHERE c.ci_id=@IdCita AND c.ci_estado='I' AND fecha.FechaCita>@AhoraCorreo
          AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S');
        """;

    private sealed class Pendiente
    {
        public long Id { get; set; }
        public string Tipo { get; set; } = "";
        public DateTime FechaCita { get; set; }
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

    private static string CitaVigenteSql => $"""
        c.ci_id=q.IdCita AND c.idEmpresa=q.idEmpresa AND c.ci_localidad=q.idLocalidad AND c.ci_nhcl=q.Nhcl
        AND ISNULL(c.ci_estado,'A')='A' AND ISNULL(c.ci_estadocita,'N') IN ('N','C')
        AND {FechaCitaSql}=q.FechaCita AND q.FechaCita>@Ahora
        """;

    // El aviso de cancelación exige lo contrario: que la cita siga cancelada.
    private static string CitaParaEnviarSql => $"""
        ((q.Tipo<>'Cancelacion' AND {CitaVigenteSql})
         OR (q.Tipo='Cancelacion' AND c.ci_id=q.IdCita AND c.idEmpresa=q.idEmpresa AND c.ci_nhcl=q.Nhcl
             AND c.ci_estado='I' AND q.FechaCita>@Ahora))
        """;

    internal static async Task ProcesarAsync(ISqlDataService db, IEmailService correo, ILogger logger, CancellationToken ct)
    {
        await AsegurarEsquemaAsync(db);
        var ahora = RecordatorioService.Ahora;
        await db.ExecuteAsync($"""
            UPDATE q SET Estado='Cancelado' FROM dbo.vt_cita_correo q
            WHERE q.Estado='Programado' AND NOT EXISTS(SELECT 1 FROM dbo.vt_citas c WHERE {CitaVigenteSql});
            UPDATE dbo.vt_cita_correo SET Estado=N'Revisar envío'
            WHERE Estado='Enviando' AND IntentoUtc<DATEADD(minute,-15,SYSUTCDATETIME());
            """,new { Ahora=ahora });
        for (int i=0; i<20 && !ct.IsCancellationRequested; i++)
        {
            var p=await db.QueryFirstOrDefaultAsync<Pendiente>("""
                ;WITH cola AS (
                    SELECT TOP 1 * FROM dbo.vt_cita_correo WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                    WHERE Estado IN ('Programado','Por avisar') AND FechaEnvio<=@Ahora ORDER BY FechaEnvio,Id)
                UPDATE cola SET Estado='Enviando',IntentoUtc=SYSUTCDATETIME()
                OUTPUT inserted.Id,inserted.Tipo,inserted.FechaCita;
                """, new { Ahora=RecordatorioService.Ahora });
            if (p is null) break;
            var estado="Fallido";
            try
            {
                // Revalidar la cita antes de enviar, incluido el tutor actual y el alcance de empresa/sucursal.
                var d=await db.QueryFirstOrDefaultAsync<Destino>($"""
                    SELECT RTRIM(ISNULL(t.pa_email,'')) Correo,
                           LTRIM(RTRIM(ISNULL(t.pa_nombres,'')+' '+ISNULL(t.pa_apellidos,''))) Tutor,
                           RTRIM(p.mas_nombre) Paciente,RTRIM(e.nombre) Empresa,RTRIM(l.loc_descripcion) Sucursal,
                           e.LogoDocumentos Logo
                    FROM dbo.vt_cita_correo q JOIN dbo.vt_citas c ON {CitaParaEnviarSql}
                    JOIN dbo.EMPRESA e ON e.idEmpresa=q.idEmpresa AND e.estado=1
                    JOIN dbo.vt_localidades l ON l.loc_id=q.idLocalidad AND l.idEmpresa=q.idEmpresa AND l.idSucursal=q.idSucursal AND ISNULL(l.loc_estado,'A')='A'
                    JOIN dbo.SUCURSAL s ON s.idEmpresa=q.idEmpresa AND s.idSucursal=q.idSucursal AND s.estado=1
                    JOIN dbo.vt_pacientes p ON p.mas_nhcl=q.Nhcl AND (p.idEmpresa=q.idEmpresa OR p.idEmpresa IS NULL) AND p.mas_idcliente=q.IdTutor
                    JOIN dbo.vt_clientes t ON t.pa_codigo=p.mas_idcliente AND t.idEmpresa=q.idEmpresa AND ISNULL(t.pa_estado,'A')='A'
                    WHERE q.Id=@Id AND q.Estado='Enviando'
                      AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S');
                    """, new { p.Id, Ahora=RecordatorioService.Ahora });
                if (d is null) estado="Cancelado";
                else if (!MailAddress.TryCreate(d.Correo,out var direccion)) estado="Sin destinatario";
                else
                {
                    string tutor = WebUtility.HtmlEncode(d.Tutor), mascota = WebUtility.HtmlEncode(d.Paciente);
                    string fecha = p.FechaCita.ToString("dddd, dd 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-EC"));
                    string hora = p.FechaCita.ToString("HH:mm");
                    var (asunto, badge, badgeFondo, badgeTexto, titulo, texto, cierre) = p.Tipo switch
                    {
                        "Cancelacion" => ("Cita veterinaria cancelada", "CITA CANCELADA", "#fee2e2", "#b91c1c", "Tu cita ha sido cancelada", "Te informamos que se canceló la cita", "Si deseas agendar una nueva fecha, comunícate con tu veterinaria."),
                        "Confirmacion" => ("Cita veterinaria agendada", "CITA AGENDADA", "#dcfce7", "#15803d", "Tu cita ha sido agendada", "Hemos registrado una cita", "Si necesitas cambiar el horario, comunícate con tu veterinaria."),
                        _ => ("Recordatorio de tu cita veterinaria", "RECORDATORIO DE CITA", "#e0f2fe", "#0369a1", "Te recordamos tu próxima cita", "Te esperamos en la cita programada", "Si necesitas cambiar el horario, comunícate con tu veterinaria.")
                    };
                    var detalles = PlantillaCorreoEmpresarial.TarjetaDetalles(
                        ("Mascota", d.Paciente),
                        ("Fecha", fecha),
                        ("Hora", $"{hora} (Ecuador)"),
                        ("Sucursal", d.Sucursal));
                    var cuerpoHtml = $"""
                        <p style="margin:0 0 12px;">Hola <strong>{tutor}</strong>,</p>
                        <p style="margin:0 0 4px;">{texto} para <strong>{mascota}</strong>.</p>
                        {detalles}
                        <p style="margin:0 0 10px;">{cierre}</p>
                        <p style="margin:0;">Gracias por confiar en nosotros.</p>
                        """;
                    var html = PlantillaCorreoEmpresarial.Construir(
                        d.Empresa,
                        string.IsNullOrWhiteSpace(d.Sucursal) ? "Atención veterinaria" : $"Sucursal {d.Sucursal}",
                        badge,
                        titulo,
                        cuerpoHtml,
                        "Este es un mensaje automático de tu veterinaria. Por favor no respondas a este correo si no es necesario.",
                        tieneLogo: d.Logo is { Length: > 0 },
                        colorBadgeFondo: badgeFondo,
                        colorBadgeTexto: badgeTexto);
                    await correo.EnviarAsync(direccion.Address, asunto, html, ct, logoInline: d.Logo);
                    estado="Enviado";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { logger.LogWarning(ex,"No se pudo enviar el correo de cita {Id}.",p.Id); }
            await db.ExecuteAsync("UPDATE dbo.vt_cita_correo SET Estado=@Estado WHERE Id=@Id AND Estado='Enviando'", new {p.Id,Estado=estado});
        }
    }
}
