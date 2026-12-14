using HosvetKardex.Web.Data;
using System.Net;
using System.Net.Mail;

namespace HosvetKardex.Web.Services;

// Procesa correos manuales y la cola persistente automática de citas.
public sealed class RecordatorioCorreoWorker(IServiceScopeFactory scopes, ILogger<RecordatorioCorreoWorker> logger) : BackgroundService
{
    private DateTime _proximaPrevencionUtc = DateTime.MinValue;
    private sealed class Pendiente { public int Id { get; set; } public int Empresa { get; set; } public int Localidad { get; set; } public int Sucursal { get; set; } public int Nhcl { get; set; } public DateTime Fecha { get; set; } public string Categoria { get; set; } = ""; }
    private sealed class Destino { public string Correo { get; set; } = ""; public string Paciente { get; set; } = ""; public string Empresa { get; set; } = ""; }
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
                    SELECT TOP 1 RTRIM(c.pa_email) Correo,RTRIM(p.mas_nombre) Paciente,RTRIM(e.nombre) Empresa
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
                    var categoria=WebUtility.HtmlEncode(p.Categoria);
                    var empresa=WebUtility.HtmlEncode(d.Empresa);
                    var paciente=WebUtility.HtmlEncode(d.Paciente);
                    var html=$"""
                        <div style="font-family:Arial,sans-serif;max-width:560px;margin:auto;color:#18354f">
                          <div style="background:#07568c;color:#fff;padding:22px;border-radius:12px 12px 0 0"><strong>{empresa}</strong><h2 style="margin:10px 0 0">Recordatorio de tu veterinaria</h2></div>
                          <div style="border:1px solid #dce8ef;padding:24px;border-radius:0 0 12px 12px">
                            <p>Hola,</p><p>Te recordamos un compromiso relacionado con <strong>{paciente}</strong>.</p>
                            <p style="background:#f0f6fc;border:1px solid #dce8ef;padding:14px;border-radius:8px"><strong>Motivo:</strong> {categoria}<br><strong>Fecha:</strong> {p.Fecha:dd/MM/yyyy}<br><strong>Hora:</strong> {p.Fecha:HH:mm} (Ecuador)</p>
                            <p>Comunícate con tu veterinaria para confirmar los detalles.</p><p>Gracias por confiar en nosotros.</p>
                          </div>
                        </div>
                        """;
                    await scope.ServiceProvider.GetRequiredService<IEmailService>().EnviarAsync(address.Address,"Recordatorio de tu veterinaria",html,ct);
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
