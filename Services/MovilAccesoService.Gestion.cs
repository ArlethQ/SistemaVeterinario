namespace HosvetKardex.Web.Services;

public sealed partial class MovilAccesoService
{
    private async Task<int?> AlcanceGestionAsync(bool global)
    {
        if (!session.IsAuthenticated) throw new UnauthorizedAccessException();
        if (global)
        {
            if (!session.EsSuperadministrador || await db.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.vt_usuarios u JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero=u.user_tipouser_numero
                WHERE u.user_numero=@Actor AND u.user_estado='A' AND r.tipuser_es_superadmin=1 AND ISNULL(r.tipuser_estado,'A')='A'
                """, new { Actor = session.IdUser }) == 0) throw new UnauthorizedAccessException();
            return null;
        }
        if (session.EmpresaId is not int empresa || empresa <= 0 ||
            !(await auth.ObtenerPermisosNavegacionAsync("admision/clientes-pacientes")).Permite("admision/clientes-pacientes") ||
            session.EmpresaId != empresa || !session.IsAuthenticated) throw new UnauthorizedAccessException();
        return empresa;
    }

    private const string ConsultaGestion = """
        SELECT TOP (200) c.pa_codigo AS PaCodigo, c.idEmpresa AS IdEmpresa, RTRIM(ISNULL(e.nombre,'')) AS Empresa,
            LTRIM(RTRIM(CONCAT(RTRIM(c.pa_nombres),' ',RTRIM(c.pa_apellidos)))) AS Nombre,
            LTRIM(RTRIM(ISNULL(c.pa_email,''))) AS Correo,
            ISNULL(v.IdVinculo,0) AS IdVinculo, ISNULL(a.IdAcceso,0) AS IdAcceso,
            ISNULL(v.Estado,'') AS Estado, v.FechaCreacion AS FechaInvitacion,
            CAST(CASE WHEN a.IdAcceso IS NOT NULL AND a.Activo=0 THEN 1 ELSE 0 END AS BIT) AS Bloqueada,
            CAST(CASE WHEN v.Estado='A' AND a.DebeCambiarClave=1 AND a.PaCodigo=c.pa_codigo AND a.FechaUltimoIngreso IS NULL THEN 1 ELSE 0 END AS BIT) AS CredencialesPendientes,
            CASE WHEN @Empresa IS NULL THEN a.FechaUltimoIngreso END AS UltimoIngreso
        FROM dbo.vt_clientes c JOIN dbo.EMPRESA e ON e.idEmpresa=c.idEmpresa
        LEFT JOIN dbo.vt_clientes_movil_vinculo v ON v.PaCodigo=c.pa_codigo AND v.IdEmpresa=c.idEmpresa
        LEFT JOIN dbo.vt_clientes_acceso_movil a ON a.IdAcceso=v.IdAcceso AND LOWER(RTRIM(a.Correo))=LOWER(LTRIM(RTRIM(c.pa_email)))
        WHERE c.pa_estado='A' AND (@Empresa IS NULL OR c.idEmpresa=@Empresa)
          AND (@PaCodigo IS NULL OR c.pa_codigo=@PaCodigo)
          AND (@Filtro='' OR CONCAT(c.pa_nombres,' ',c.pa_apellidos,' ',c.pa_email,' ',e.nombre) LIKE '%'+@Filtro+'%')
        ORDER BY e.nombre, c.pa_apellidos, c.pa_nombres, c.pa_codigo;
        """;

    public async Task<IReadOnlyList<AccesoMovilGestion>> ListarGestionAsync(string? filtro)
    {
        await AlcanceGestionAsync(true);
        await EnsureSchemaAsync();
        return (await db.QueryAsync<AccesoMovilGestion>(ConsultaGestion, new { Empresa = (int?)null, PaCodigo = (int?)null, Filtro = (filtro ?? "").Trim() })).ToList();
    }

    public async Task<AccesoMovilGestion?> ObtenerGestionAsync(int paCodigo, bool global = false)
    {
        var empresa = await AlcanceGestionAsync(global);
        await EnsureSchemaAsync();
        return await db.QueryFirstOrDefaultAsync<AccesoMovilGestion>(ConsultaGestion, new { Empresa = empresa, PaCodigo = paCodigo, Filtro = "" });
    }

    public async Task<ResultadoInvitacionMovil> EnviarGestionAsync(int paCodigo, bool global = false)
    {
        var ficha = await ObtenerGestionAsync(paCodigo, global);
        if (ficha is null) return new(false, "No se encontró el propietario.");
        if (!EsCorreoValido(ficha.Correo)) return new(false, "Registra un correo válido en la ficha del propietario.");
        if (ficha.Bloqueada) return new(false, "El acceso móvil está bloqueado. Contacta con soporte.");
        if (ficha.IdAcceso == 0)
            return await InvitarPropietarioAsync(paCodigo, ficha.Nombre, ficha.Correo, gestionGlobal: global);
        if (ficha.Estado == "A" && !ficha.CredencialesPendientes) return new(false, "El propietario ya está vinculado.");

        // Solo la ficha que originó una cuenta sin estrenar puede renovar sus credenciales temporales.
        var nuevaClave = GenerarClaveTemporal();
        var hash = Hasher.HashPassword(ficha.Correo, nuevaClave);
        var anterior = await db.QueryFirstOrDefaultAsync<ReenvioRegistro>("""
            SET NOCOUNT ON; SET XACT_ABORT ON; BEGIN TRANSACTION;
            DECLARE @AnteriorHash nvarchar(500), @AnteriorFecha datetime2, @Respuesta datetime2, @Estado char(1);
            SELECT @AnteriorHash=a.ClaveHash,@AnteriorFecha=v.FechaCreacion,@Respuesta=v.FechaRespuesta,@Estado=v.Estado
            FROM dbo.vt_clientes_movil_vinculo v WITH (UPDLOCK,HOLDLOCK)
            JOIN dbo.vt_clientes_acceso_movil a WITH (UPDLOCK,HOLDLOCK) ON a.IdAcceso=v.IdAcceso
            JOIN dbo.vt_clientes c ON c.pa_codigo=v.PaCodigo AND c.idEmpresa=v.IdEmpresa
            WHERE v.IdVinculo=@IdVinculo AND v.PaCodigo=@PaCodigo AND v.IdEmpresa=@IdEmpresa AND a.IdAcceso=@IdAcceso
              AND c.pa_estado='A' AND LOWER(LTRIM(RTRIM(c.pa_email)))=LOWER(a.Correo) AND LOWER(a.Correo)=LOWER(@Correo)
              AND a.Activo=1 AND v.FechaCreacion<=DATEADD(MINUTE,-2,GETDATE())
              AND ((@CredencialesPendientes=0 AND v.Estado IN ('P','R')) OR
                   (@CredencialesPendientes=1 AND v.Estado='A' AND a.PaCodigo=@PaCodigo AND a.DebeCambiarClave=1 AND a.FechaUltimoIngreso IS NULL));
            IF @Estado IS NULL BEGIN ROLLBACK; RETURN; END;
            DECLARE @Fecha datetime2=GETDATE();
            UPDATE dbo.vt_clientes_movil_vinculo SET FechaCreacion=@Fecha, Estado=CASE WHEN @CredencialesPendientes=1 THEN 'A' ELSE 'P' END,
                FechaRespuesta=CASE WHEN @CredencialesPendientes=1 THEN FechaRespuesta ELSE NULL END WHERE IdVinculo=@IdVinculo;
            IF @CredencialesPendientes=1 UPDATE dbo.vt_clientes_acceso_movil SET ClaveHash=@Hash WHERE IdAcceso=@IdAcceso;
            COMMIT;
            SELECT @AnteriorHash AS HashAnterior,@AnteriorFecha AS FechaAnterior,@Respuesta AS RespuestaAnterior,@Estado AS EstadoAnterior,@Fecha AS Fecha;
            """, new { ficha.IdVinculo, ficha.PaCodigo, ficha.IdEmpresa, ficha.IdAcceso, ficha.Correo, ficha.CredencialesPendientes, Hash = hash });
        if (anterior is null) return new(false, "El estado cambió o el correo se envió recientemente. Actualiza la ficha.");
        try
        {
            var logo = await db.QueryFirstOrDefaultAsync<byte[]?>(
                "SELECT LogoDocumentos FROM dbo.EMPRESA WHERE idEmpresa = @IdEmpresa",
                new { ficha.IdEmpresa });
            if (ficha.CredencialesPendientes)
                await emailService.EnviarAsync(ficha.Correo, "Tus credenciales de acceso a e-ForPets",
                    ConstruirCorreoCredenciales(ficha.Nombre, ficha.Empresa, ficha.Correo, nuevaClave, logo is { Length: > 0 }), default, logoInline: logo);
            else
                await emailService.EnviarAsync(ficha.Correo, $"{ficha.Empresa} te invita a conectarte en e-ForPets",
                    ConstruirCorreoInvitacion(ficha.Nombre, ficha.Empresa, logo is { Length: > 0 }), default, logoInline: logo);
            return new(true, $"Correo enviado a {ficha.Correo}.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error reenviando acceso móvil al propietario {PaCodigo}", paCodigo);
            await db.ExecuteAsync("""
                SET XACT_ABORT ON; BEGIN TRANSACTION;
                IF @CredencialesPendientes=1 UPDATE dbo.vt_clientes_acceso_movil SET ClaveHash=@HashAnterior
                    WHERE IdAcceso=@IdAcceso AND ClaveHash=@Hash AND FechaUltimoIngreso IS NULL AND DebeCambiarClave=1;
                UPDATE dbo.vt_clientes_movil_vinculo SET Estado=@EstadoAnterior, FechaCreacion=@FechaAnterior, FechaRespuesta=@RespuestaAnterior
                    WHERE IdVinculo=@IdVinculo AND FechaCreacion=@Fecha AND (@CredencialesPendientes=1 OR (Estado='P' AND FechaRespuesta IS NULL));
                COMMIT;
                """, new { ficha.IdAcceso, ficha.IdVinculo, ficha.CredencialesPendientes, Hash = hash, anterior.HashAnterior, anterior.EstadoAnterior, anterior.FechaAnterior, anterior.RespuestaAnterior, anterior.Fecha });
            return new(false, "No se pudo enviar el correo. Intenta de nuevo.");
        }
    }

    public async Task<bool> DesvincularGestionAsync(int paCodigo, bool global = false)
    {
        if (!session.IsAuthenticated || (!session.EsSuperadministrador && session.TipoUser != 1)) return false;
        var actor = session.IdUser;
        var ficha = await ObtenerGestionAsync(paCodigo, global);
        if (ficha is null || ficha.IdVinculo == 0 || !session.IsAuthenticated || session.IdUser != actor ||
            (!global && session.EmpresaId != ficha.IdEmpresa)) return false;
        return await db.ExecuteAsync("""
            UPDATE v SET Estado='R', FechaRespuesta=GETDATE()
            FROM dbo.vt_clientes_movil_vinculo v
            WHERE v.IdVinculo=@IdVinculo AND v.PaCodigo=@PaCodigo AND v.IdEmpresa=@IdEmpresa AND v.Estado IN ('A','P')
              AND EXISTS (
                  SELECT 1 FROM dbo.vt_usuarios u JOIN dbo.vt_tipos_usuarios r ON r.tipuser_numero=u.user_tipouser_numero
                  WHERE u.user_numero=@Actor AND u.user_estado='A' AND ISNULL(r.tipuser_estado,'A')='A'
                    AND (r.tipuser_es_superadmin=1 OR (@Global=0 AND u.user_tipouser_numero=1 AND EXISTS (
                        SELECT 1 FROM dbo.vt_usuarioContexto contexto WHERE contexto.user_numero=u.user_numero
                            AND contexto.user_estado='A' AND contexto.idEmpresa=v.IdEmpresa)))
              );
            """, new { ficha.IdVinculo, ficha.PaCodigo, ficha.IdEmpresa, Actor = actor, Global = global }) == 1;
    }

    public async Task<bool> CambiarBloqueoGestionAsync(int idAcceso, bool bloquear)
    {
        await AlcanceGestionAsync(true);
        await EnsureSchemaAsync();
        return await db.ExecuteAsync("UPDATE dbo.vt_clientes_acceso_movil SET Activo=@Activo WHERE IdAcceso=@IdAcceso;", new { IdAcceso = idAcceso, Activo = !bloquear }) == 1;
    }

    private sealed class ReenvioRegistro
    {
        public string HashAnterior { get; set; } = "";
        public string EstadoAnterior { get; set; } = "";
        public DateTime FechaAnterior { get; set; }
        public DateTime? RespuestaAnterior { get; set; }
        public DateTime Fecha { get; set; }
    }
}

public sealed class AccesoMovilGestion
{
    public int PaCodigo { get; set; }
    public int IdEmpresa { get; set; }
    public string Empresa { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Correo { get; set; } = "";
    public int IdVinculo { get; set; }
    public int IdAcceso { get; set; }
    public string Estado { get; set; } = "";
    public bool Bloqueada { get; set; }
    public bool CredencialesPendientes { get; set; }
    public DateTime? FechaInvitacion { get; set; }
    public DateTime? UltimoIngreso { get; set; }
    public string EstadoVisible => !MovilAccesoService.EsCorreoValido(Correo) ? "Sin correo válido" : IdAcceso == 0 ? "Sin vincular" : Bloqueada ? "Bloqueado" : Estado switch { "A" when CredencialesPendientes => "Credenciales enviadas", "A" => "Vinculado", "P" => "Invitación pendiente", "R" => "No vinculado", _ => "Sin vincular" };
    public bool PuedeEnviar => MovilAccesoService.EsCorreoValido(Correo) && !Bloqueada && (IdAcceso == 0 || Estado != "A" || CredencialesPendientes);
    public string AccionEnvio => IdAcceso == 0 ? "Enviar invitación" : CredencialesPendientes && Estado == "A" ? "Reenviar credenciales" : "Reenviar invitación";
}
