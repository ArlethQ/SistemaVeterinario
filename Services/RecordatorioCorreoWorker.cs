using HosvetKardex.Web.Data;
using System.Net;
using System.Net.Mail;

namespace HosvetKardex.Web.Services;

// Procesa correos manuales y la cola persistente automática de citas.
public sealed class RecordatorioCorreoWorker(IServiceScopeFactory scopes, ILogger<RecordatorioCorreoWorker> logger) : BackgroundService
{
    private DateTime _proximaPrevencionUtc = DateTime.MinValue;
    private sealed class Pendiente { public int Id { get; set; } public int Empresa { get; set; } public int Localidad { get; set; } public int Sucursal { get; set; } public int Nhcl { get; set; } public DateTime Fecha { get; set; } public string Categoria { get; set; } = ""; }
    private sealed class Destino { public string Correo { get; set; } = ""; public string Paciente { get; set; } = ""; public string Tutor { get; set; } = ""; public string Empresa { get; set; } = ""; public string Sucursal { get; set; } = ""; public byte[]? Logo { get; set; } }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while(await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { await ProcesarAsync(stoppingToken); }
                catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { break; }
                catch(Exception ex) { logger.LogWarning(ex,"No se pudieron procesar los correos de recordatorios."); }
            }
        }
        catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
    }

    private async Task ProcesarAsync(CancellationToken ct)
    {
        using var scope=scopes.CreateScope();
        var db=scope.ServiceProvider.GetRequiredService<ISqlDataService>();
        try
        {
            await CitaCorreoAutomatico.ProcesarAsync(db, scope.ServiceProvider.GetRequiredService<IEmailService>(), logger, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { logger.LogWarning(ex, "No se pudieron procesar los correos de agenda."); }
        if (DateTime.UtcNow >= _proximaPrevencionUtc)
        {
            _proximaPrevencionUtc = DateTime.UtcNow.AddMinutes(10);
            try
            {
                await PrevencionCorreoAutomatico.ProcesarAsync(db, scope.ServiceProvider.GetRequiredService<IEmailService>(), logger, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { logger.LogWarning(ex, "No se pudieron procesar los avisos preventivos."); }
        }
        await RecordatorioService.AsegurarEsquemaAsync(db);
        // Un envío interrumpido es incierto: no se vuelve a enviar automáticamente para evitar duplicados.
        await db.ExecuteAsync("UPDATE dbo.vt_recordatorio SET CorreoEstado='Revisar envío' WHERE CorreoEstado='Enviando' AND CorreoIntentoUtc<DATEADD(minute,-15,SYSUTCDATETIME())");
        for(int i=0;i<20&&!ct.IsCancellationRequested;i++)
        {
            var p=await db.QueryFirstOrDefaultAsync<Pendiente>("""
                ;WITH pendiente AS (
                    SELECT TOP 1 * FROM dbo.vt_recordatorio WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                    WHERE CorreoEstado='Programado' AND Completado=0 AND Fecha<=@Ahora
                    ORDER BY Fecha,Id)
                UPDATE pendiente SET CorreoEstado='Enviando',CorreoIntentoUtc=SYSUTCDATETIME()
                OUTPUT inserted.Id,inserted.idEmpresa Empresa,inserted.idLocalidad Localidad,inserted.idSucursal Sucursal,
                    inserted.Nhcl,inserted.Fecha,inserted.Categoria;
                """,new{Ahora=RecordatorioService.Ahora});
            if(p is null) break;
            var estado="Fallido";
            try
            {
                var d=await db.QueryFirstOrDefaultAsync<Destino>("""
                    SELECT TOP 1 RTRIM(c.pa_email) Correo,RTRIM(p.mas_nombre) Paciente,
                           LTRIM(RTRIM(ISNULL(c.pa_nombres,'')+' '+ISNULL(c.pa_apellidos,''))) Tutor,
                           RTRIM(e.nombre) Empresa,RTRIM(l.loc_descripcion) Sucursal,e.LogoDocumentos Logo
                    FROM dbo.vt_recordatorio r
                    JOIN dbo.EMPRESA e ON e.idEmpresa=r.idEmpresa AND e.estado=1
                    JOIN dbo.vt_localidades l ON l.loc_id=r.idLocalidad AND l.idEmpresa=r.idEmpresa AND l.idSucursal=r.idSucursal AND ISNULL(l.loc_estado,'A')='A'
                    JOIN dbo.SUCURSAL s ON s.idEmpresa=r.idEmpresa AND s.idSucursal=r.idSucursal AND s.estado=1
                    JOIN dbo.vt_pacientes p ON p.mas_nhcl=r.Nhcl AND (p.idEmpresa=r.idEmpresa OR p.idEmpresa IS NULL) AND p.mas_idcliente=r.IdTutorCorreo
                    JOIN dbo.vt_clientes c ON c.pa_codigo=p.mas_idcliente AND c.idEmpresa=r.idEmpresa
                    JOIN dbo.vt_usuarios u ON u.user_numero=r.Creador AND u.idEmpresa=r.idEmpresa AND u.user_estado='A'
                    WHERE r.Id=@Id AND r.idEmpresa=@Empresa AND r.idLocalidad=@Localidad AND r.idSucursal=@Sucursal
                        AND r.CorreoEstado='Enviando' AND r.Completado=0 AND ISNULL(c.pa_estado,'A')='A'
                        AND (u.user_tipouser_numero IN (1,4,12) OR EXISTS(SELECT 1 FROM dbo.vt_usuarioLocalidades ul WHERE ul.ul_idUsuario=u.user_numero AND ul.ul_idLocalidad=r.idLocalidad AND ISNULL(ul.ul_estado,'A')='A')) AND UPPER(CONVERT(varchar(10),ISNULL(p.fallecido,0))) NOT IN ('1','TRUE','S')
                    """,p);
                if(d is not null && MailAddress.TryCreate(d.Correo,out var address))
                {
                    var saludo = string.IsNullOrWhiteSpace(d.Tutor) ? "Hola," : $"Hola <strong>{WebUtility.HtmlEncode(d.Tutor)}</strong>,";
                    var paciente = WebUtility.HtmlEncode(d.Paciente);
                    var detalles = PlantillaCorreoEmpresarial.TarjetaDetalles(
                        ("Mascota", d.Paciente),
                        ("Motivo", p.Categoria),
                        ("Fecha", p.Fecha.ToString("dd/MM/yyyy")),
                        ("Hora", $"{p.Fecha:HH:mm} (Ecuador)"),
                        ("Sucursal", d.Sucursal));
                    var cuerpoHtml = $"""
                        <p style="margin:0 0 12px;">{saludo}</p>
                        <p style="margin:0 0 4px;">Te recordamos un compromiso relacionado con <strong>{paciente}</strong>.</p>
                        {detalles}
                        <p style="margin:0 0 10px;">Comunícate con tu veterinaria para confirmar los detalles.</p>
                        <p style="margin:0;">Gracias por confiar en nosotros.</p>
                        """;
                    var html = PlantillaCorreoEmpresarial.Construir(
                        d.Empresa,
                        string.IsNullOrWhiteSpace(d.Sucursal) ? "Atención veterinaria" : $"Sucursal {d.Sucursal}",
                        "RECORDATORIO",
                        "Recordatorio de tu veterinaria",
                        cuerpoHtml,
                        "Este es un mensaje automático de tu veterinaria.",
                        tieneLogo: d.Logo is { Length: > 0 });
                    await scope.ServiceProvider.GetRequiredService<IEmailService>().EnviarAsync(address.Address, "Recordatorio de tu veterinaria", html, ct, logoInline: d.Logo);
                    estado="Enviado";
                }
                else estado="Sin destinatario";
            }
            catch(Exception ex) { logger.LogWarning(ex,"Error de envío del recordatorio {Id}.",p.Id); }
            await db.ExecuteAsync("UPDATE dbo.vt_recordatorio SET CorreoEstado=@Estado WHERE Id=@Id AND idEmpresa=@Empresa AND idLocalidad=@Localidad AND CorreoEstado='Enviando'",
                new {p.Id,p.Empresa,p.Localidad,Estado=estado});
        }
    }
}
