using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using HosvetKardex.Web.Data;
using Simetric.DTOs;
using Simetric.DTOs.EContax;
using Simetric.Models;
using Simetric.Services;
using Simetric.Services.EContax;
using System.ComponentModel.DataAnnotations;

namespace HosvetKardex.Web.Services;

public sealed class CompraSuscripcion
{
    public Guid Id { get; set; }
    public string Plan { get; set; } = "";
    public string Empresa { get; set; } = "";
    public string? Ruc { get; set; }
    public string Contacto { get; set; } = "";
    public string Correo { get; set; } = "";
    public string? UsuarioAdministrador { get; set; }
    public bool CorreoOcupado { get; set; }
    public string Telefono { get; set; } = "";
    public string Documento { get; set; } = "";
    public string Direccion { get; set; } = "";
    public int Extras { get; set; }
    public bool Petshop { get; set; }
    public bool Contax { get; set; }
    public decimal Total { get; set; }
    public string Estado { get; set; } = "";
    public DateTime Fecha { get; set; }
    public DateTime? PagadaUtc { get; set; }
    public DateTime? VigenciaHasta { get; set; }
    public string? OrigenUrl { get; set; }
    public string? PaymentUrl { get; set; }
    public string? ComprobanteNombre { get; set; }
    public string? ComprobanteBase64 { get; set; }
    public int? IdEmpresa { get; set; }
    public bool BackOfficeRegistrado { get; set; }
    public bool TieneClaveAdministrador { get; set; }
    public bool TieneAdministrador { get; set; }
    public string? Referencia { get; set; }
    public string? Autorizacion { get; set; }
    public string Descripcion => $"Suscripción e-ForVets {Id:N}";
    public string CustomValue => $"subscription:{Id:N}";
}

public sealed class SuscripcionesService(ISqlDataService db, PagoService pagos,
    NumericaBackOfficeService backOffice, ILogger<SuscripcionesService> logger)
{
    private static readonly SemaphoreSlim SchemaLock = new(1,1);
    private static bool schemaReady;
    internal async Task AsegurarAsync()
    {
        if (schemaReady) return;
        await SchemaLock.WaitAsync();
        try
        {
            if (schemaReady) return;
            await db.ExecuteAsync("""
                IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.VT_SUSCRIPCION_COMPRA(
                        Id uniqueidentifier NOT NULL PRIMARY KEY,
                        [Plan] varchar(20) NOT NULL,
                        Empresa nvarchar(200) NOT NULL, Ruc varchar(13) NULL,
                        Contacto nvarchar(150) NOT NULL, Correo nvarchar(200) NOT NULL,
                        Telefono nvarchar(30) NOT NULL, Documento varchar(13) NOT NULL,
                        Direccion nvarchar(200) NOT NULL,
                        Extras int NOT NULL, Petshop bit NOT NULL, Contax bit NOT NULL,
                        Total decimal(18,2) NOT NULL,
                        Estado varchar(24) NOT NULL, Fecha datetime2 NOT NULL,
                        PagadaUtc datetime2 NULL, VigenciaHasta datetime2 NULL,
                        IdEmpresa int NULL, BackOfficeRegistrado bit NOT NULL DEFAULT 0,
                        Referencia nvarchar(150) NULL, Autorizacion nvarchar(150) NULL
                    );
                    CREATE UNIQUE INDEX UX_VT_SUSCRIPCION_EMPRESA ON dbo.VT_SUSCRIPCION_COMPRA(IdEmpresa) WHERE IdEmpresa IS NOT NULL;
                END
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'ClaveAdministradorHash') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD ClaveAdministradorHash nvarchar(512) NULL;
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'UsuarioAdministrador') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD UsuarioAdministrador nvarchar(200) NULL;
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'OrigenUrl') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD OrigenUrl nvarchar(300) NULL;
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'PaymentUrl') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD PaymentUrl nvarchar(500) NULL;
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'ComprobanteNombre') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD ComprobanteNombre nvarchar(200) NULL;
                IF COL_LENGTH(N'dbo.VT_SUSCRIPCION_COMPRA', N'ComprobanteBase64') IS NULL
                    ALTER TABLE dbo.VT_SUSCRIPCION_COMPRA ADD ComprobanteBase64 nvarchar(max) NULL;
                IF COL_LENGTH(N'dbo.vt_usuarios', N'user_login_solo') IS NULL
                    ALTER TABLE dbo.vt_usuarios ADD user_login_solo bit NULL;
                IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_CORREO', N'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.VT_SUSCRIPCION_CORREO(
                        IdCompra uniqueidentifier NOT NULL,
                        Tipo tinyint NOT NULL,
                        FechaUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        EnviadoUtc datetime2 NULL,
                        Intentos int NOT NULL DEFAULT 0,
                        ProximoIntentoUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
                        BloqueoHastaUtc datetime2 NULL,
                        Token uniqueidentifier NULL,
                        CONSTRAINT PK_VT_SUSCRIPCION_CORREO PRIMARY KEY (IdCompra,Tipo)
                    );
                END;
                """);
            schemaReady = true;
        }
        finally { SchemaLock.Release(); }
    }

    public async Task<(Guid Id, string? Url, string? ErrorPagomedios)> ComprarAsync(CompraSuscripcion compra, Uri origen, string clave, string confirmacion)
    {
        var plan = CatalogoSuscripciones.Obtener(compra.Plan);
        compra.Total = CatalogoSuscripciones.Total(plan, compra.Extras, compra.Petshop, compra.Contax);
        compra.Empresa = Validar(compra.Empresa, 200, "nombre de la veterinaria");
        compra.Contacto = Validar(compra.Contacto, 150, "nombre del contacto");
        compra.Correo = Validar(compra.Correo, 200, "correo");
        if (!new EmailAddressAttribute().IsValid(compra.Correo)) throw new InvalidOperationException("Ingresa un correo válido.");
        if (clave != confirmacion) throw new InvalidOperationException("Las contraseñas no coinciden.");
        var hashAdministrador = HashAdministrador(clave);
        compra.UsuarioAdministrador = string.IsNullOrWhiteSpace(compra.UsuarioAdministrador)
            ? compra.Correo : Validar(compra.UsuarioAdministrador, 200, "usuario de acceso");
        if (string.Equals(compra.UsuarioAdministrador, "admin", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Selecciona otro usuario de acceso.");
        if (await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.vt_usuarios WHERE user_login=@Usuario OR user_email=@Usuario", new { Usuario=compra.UsuarioAdministrador }) > 0)
            throw new InvalidOperationException("El usuario de acceso ya está registrado. Elige un usuario diferente; puedes conservar el correo de contacto.");
        compra.Telefono = Validar(compra.Telefono, 30, "teléfono");
        compra.Ruc = string.IsNullOrWhiteSpace(compra.Ruc) ? null : compra.Ruc.Trim();
        if (compra.Ruc is not null && (compra.Ruc.Length != 13 || !compra.Ruc.All(char.IsAsciiDigit)))
            throw new InvalidOperationException("Ingresa un RUC válido de 13 dígitos o déjalo vacío.");
        compra.Documento = compra.Total > 0 ? Validar(compra.Documento, 13, "identificación del comprador") : "";
        if (compra.Total > 0 && (compra.Documento.Length is not (10 or 13) || !compra.Documento.All(char.IsAsciiDigit)))
            throw new InvalidOperationException("Ingresa la cédula o RUC del comprador.");
        compra.Direccion = compra.Total > 0 ? Validar(compra.Direccion, 200, "dirección de facturación") : "";
        compra.Id = Guid.NewGuid();
        compra.Fecha = DateTime.UtcNow;
        compra.OrigenUrl = origen.GetLeftPart(UriPartial.Authority);
        compra.Estado = compra.Total == 0 ? "Solicitada" : "Pendiente";
        await AsegurarAsync();
        var parametros = new DynamicParameters(compra);
        parametros.Add("HashAdministrador", hashAdministrador);
        await db.ExecuteAsync("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            INSERT dbo.VT_SUSCRIPCION_COMPRA
            (Id,[Plan],Empresa,Ruc,Contacto,Correo,Telefono,Documento,Direccion,Extras,Petshop,Contax,Total,Estado,Fecha,ClaveAdministradorHash,UsuarioAdministrador,OrigenUrl)
            VALUES (@Id,@Plan,@Empresa,@Ruc,@Contacto,@Correo,@Telefono,@Documento,@Direccion,@Extras,@Petshop,@Contax,@Total,@Estado,@Fecha,@HashAdministrador,@UsuarioAdministrador,@OrigenUrl)
            INSERT dbo.VT_SUSCRIPCION_CORREO(IdCompra,Tipo) VALUES(@Id,1);
            COMMIT;
            """, parametros);
        if (compra.Total == 0) return (compra.Id, null, null);
        var (paymentUrl, errPago) = await GenerarEnlacePagomediosInternoAsync(compra, origen);
        return (compra.Id, paymentUrl, errPago);
    }

    public async Task<(string? Url, string? Error)> GenerarEnlacePagomediosAsync(Guid id, Uri origen)
    {
        var compra = await ObtenerAsync(id);
        if (compra is null || compra.Total <= 0) return (null, "No se encontró la solicitud de compra.");
        return await GenerarEnlacePagomediosInternoAsync(compra, origen);
    }

    private async Task<(string? Url, string? Error)> GenerarEnlacePagomediosInternoAsync(CompraSuscripcion compra, Uri origen)
    {
        var resultado = await pagos.CrearSolicitudRecargaAsync(new PagomediosRequest
        {
            Third = new ThirdParty { Name = compra.Contacto, Document = compra.Documento,
                DocumentType = compra.Documento.Length == 13 ? "04" : "05",
                Type = compra.Documento.Length == 13 ? "Company" : "Individual",
                Email = compra.Correo, Phones = compra.Telefono, Address = compra.Direccion },
            Description = compra.Descripcion, CustomValue = compra.CustomValue,
            Amount = compra.Total, AmountWithTax = EFactDocumentPricing.CalcularSubtotalDesdeTotal(compra.Total),
            TaxValue = EFactDocumentPricing.CalcularIvaDesdeTotal(compra.Total),
            NotifyUrl = new Uri(origen, $"/api/pagomedios/notificacion-suscripcion?purchase={compra.Id:N}").AbsoluteUri
        });
        var paymentUrl = resultado.IsSuccess && Uri.TryCreate(resultado.PaymentUrl, UriKind.Absolute, out var url)
            && url.Scheme == Uri.UriSchemeHttps ? url.AbsoluteUri : null;
        if (!string.IsNullOrWhiteSpace(paymentUrl))
        {
            await db.ExecuteAsync("UPDATE dbo.VT_SUSCRIPCION_COMPRA SET PaymentUrl=@paymentUrl WHERE Id=@Id", new { paymentUrl, compra.Id });
            return (paymentUrl, null);
        }
        return (null, string.IsNullOrWhiteSpace(resultado.ErrorMessage) ? "No se pudo generar el enlace de PagoMedios." : resultado.ErrorMessage);
    }

    public async Task RegistrarTransferenciaSuscripcionAsync(Guid id, string referencia, string? archivoNombre, byte[]? archivoBytes)
    {
        await AsegurarAsync();
        var refLimpia = Validar(referencia, 150, "número de comprobante o referencia");
        var base64 = archivoBytes is { Length: > 0 } ? Convert.ToBase64String(archivoBytes) : null;
        var nomLimpio = string.IsNullOrWhiteSpace(archivoNombre) ? null : Cortar(archivoNombre.Trim(), 200);
        var filas = await db.ExecuteAsync("""
            UPDATE dbo.VT_SUSCRIPCION_COMPRA
            SET Estado='Transferencia', Referencia=@Referencia, Autorizacion='TRANSFERENCIA',
                ComprobanteNombre=COALESCE(@Nombre, ComprobanteNombre),
                ComprobanteBase64=COALESCE(@Base64, ComprobanteBase64)
            WHERE Id=@Id AND Estado IN ('Pendiente','Transferencia');
            """, new { Id = id, Referencia = refLimpia, Nombre = nomLimpio, Base64 = base64 });
        if (filas <= 0) throw new InvalidOperationException("La solicitud ya no está pendiente de pago.");
    }

    public async Task AprobarPagoManualAsync(Guid id, SessionStateService sesion, CancellationToken ct = default)
    {
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
        await AsegurarAsync();
        await db.ExecuteAsync("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            UPDATE dbo.VT_SUSCRIPCION_COMPRA
            SET Estado='Pagada', PagadaUtc=COALESCE(PagadaUtc, SYSUTCDATETIME()),
                Autorizacion=COALESCE(NULLIF(Autorizacion,''), 'MANUAL')
            WHERE Id=@id AND Estado IN ('Pendiente','Transferencia');
            IF @@ROWCOUNT > 0 AND NOT EXISTS (SELECT 1 FROM dbo.VT_SUSCRIPCION_CORREO WITH(UPDLOCK,HOLDLOCK) WHERE IdCompra=@id AND Tipo=2)
                INSERT dbo.VT_SUSCRIPCION_CORREO(IdCompra,Tipo) VALUES(@id,2);
            COMMIT;
            """, new { id });
        var compra = await ObtenerAsync(id);
        if (compra is not null) await RegistrarBackOfficeAsync(compra, ct);
    }

    public Task<CompraSuscripcion?> ObtenerPublicoAsync(Guid id) => ObtenerAsync(id);

    public Task<bool> ConfirmarPublicoAsync(Guid id) => ConfirmarAsync(id);

    internal async Task<CompraSuscripcion?> ObtenerAsync(Guid id)
    {
        await AsegurarAsync();
        return await db.QueryFirstOrDefaultAsync<CompraSuscripcion>("SELECT * FROM dbo.VT_SUSCRIPCION_COMPRA WHERE Id=@id", new { id });
    }

    public async Task<string?> EstadoPublicoAsync(Guid id) => (await ObtenerAsync(id))?.Estado;

    internal async Task<bool> ConfirmarAsync(Guid id, CancellationToken ct = default)
    {
        var compra = await ObtenerAsync(id);
        if (compra is null || compra.Total <= 0) return false;
        if (compra.PagadaUtc is null)
        {
            var pago = await pagos.ConfirmarRecargaAsync(compra.Descripcion, compra.CustomValue, compra.Total);
            if (pago is null) return false;
            await db.ExecuteAsync("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                UPDATE dbo.VT_SUSCRIPCION_COMPRA SET Estado='Pagada', PagadaUtc=SYSUTCDATETIME(),
                    Referencia=@Referencia, Autorizacion=@Autorizacion
                WHERE Id=@id AND Estado='Pendiente' AND PagadaUtc IS NULL;
                IF @@ROWCOUNT > 0 AND NOT EXISTS (SELECT 1 FROM dbo.VT_SUSCRIPCION_CORREO WITH(UPDLOCK,HOLDLOCK) WHERE IdCompra=@id AND Tipo=2)
                    INSERT dbo.VT_SUSCRIPCION_CORREO(IdCompra,Tipo) VALUES(@id,2);
                COMMIT;
                """, new { id, Referencia = Cortar(pago.Reference ?? "",150), Autorizacion = Cortar(pago.AuthorizationCode ?? "",150) });
            compra = await ObtenerAsync(id);
        }
        if (compra?.PagadaUtc is null) return false;
        await RegistrarBackOfficeAsync(compra, ct);
        return true;
    }

    private async Task RegistrarBackOfficeAsync(CompraSuscripcion compra, CancellationToken ct)
    {
        if (compra.BackOfficeRegistrado || compra.PagadaUtc is null || compra.Total <= 0) return;
        var marca = $"[Suscripcion:{compra.Id:N}]";
        var detalle = $"Suscripción {CatalogoSuscripciones.Obtener(compra.Plan).Nombre} mensual";
        if (compra.Extras > 0) detalle += $" + {compra.Extras} usuarios";
        if (compra.Petshop) detalle += " + Petshop";
        if (compra.Contax) detalle += " + e-Bravus";
        try
        {
            await backOffice.RegistrarVentaAsync(new ReporteVentaBackOffice {
                Cliente = Cortar($"{compra.Empresa} | {compra.Correo}",150), Producto = "E-FORVETS",
                PlanPaquete = Cortar(detalle,100), Valor = compra.Total,
                Fecha = compra.PagadaUtc.Value.AddHours(-5), Canal = "Web Veterinaria",
                Vendedor = "Pago en línea", Estado = "pagada", FormaPago = "DeUna",
                Observacion = Cortar($"{marca} | Suscripción nueva | Empresa: {compra.Empresa} | Ref: {compra.Referencia} / {compra.Autorizacion}",500)
            }, ct, marca);
            await db.ExecuteAsync("UPDATE dbo.VT_SUSCRIPCION_COMPRA SET BackOfficeRegistrado=1 WHERE Id=@Id", new {compra.Id});
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Pendiente sincronización BackOffice de suscripción {Id}", compra.Id);
        }
    }

    internal async Task ReintentarBackOfficeAsync(CancellationToken ct)
    {
        await AsegurarAsync();
        var pendientes = await db.QueryAsync<CompraSuscripcion>("SELECT TOP (50) * FROM dbo.VT_SUSCRIPCION_COMPRA WHERE PagadaUtc IS NOT NULL AND BackOfficeRegistrado=0 ORDER BY Fecha");
        foreach (var compra in pendientes) { ct.ThrowIfCancellationRequested(); await RegistrarBackOfficeAsync(compra, ct); }
    }

    public async Task<IReadOnlyList<CompraSuscripcion>> ListarAdministracionAsync(SessionStateService sesion)
    {
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
        await AsegurarAsync();
        return (await db.QueryAsync<CompraSuscripcion>("""
            SELECT c.*, CONVERT(bit,CASE WHEN c.ClaveAdministradorHash IS NOT NULL THEN 1 ELSE 0 END) AS TieneClaveAdministrador,
                CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dbo.vt_usuarios u WHERE u.user_login=c.Correo OR u.user_email=c.Correo)
                    THEN 1 ELSE 0 END) AS CorreoOcupado,
                CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dbo.vt_usuarios u WHERE u.idEmpresa=c.IdEmpresa
                    AND u.user_tipouser_numero=1 AND u.user_estado='A') THEN 1 ELSE 0 END) AS TieneAdministrador
            FROM dbo.VT_SUSCRIPCION_COMPRA c ORDER BY c.Fecha DESC
            """)).ToList();
    }

    private static string HashAdministrador(string clave)
    {
        if (string.IsNullOrWhiteSpace(clave) || clave.Length < 8 || clave.Length > 128)
            throw new InvalidOperationException("La contraseña debe tener entre 8 y 128 caracteres.");
        return SuperadministracionService.CrearHashClave(clave);
    }

    // Ejecutado dentro de la transacción del alta; nunca vincula un usuario de otra empresa.
    private const string AltaAdministradorSql = """
        DECLARE @HashAlta nvarchar(512), @CorreoAlta nvarchar(200), @NombreAlta nvarchar(150), @TelAlta nvarchar(30), @LoginAlta nvarchar(200);
        SELECT @HashAlta=COALESCE(ClaveAdministradorHash,@hashTemporal), @CorreoAlta=Correo,
               @NombreAlta=Contacto, @TelAlta=Telefono, @LoginAlta=COALESCE(NULLIF(@usuarioAlta,''),NULLIF(UsuarioAdministrador,''),Correo)
        FROM dbo.VT_SUSCRIPCION_COMPRA WITH(UPDLOCK,HOLDLOCK)
        WHERE Id=@id AND IdEmpresa=@empresa AND Estado='Activa';
        IF @CorreoAlta IS NULL THROW 51020, 'La contratación no está activa.', 1;
        IF NOT EXISTS (SELECT 1 FROM dbo.vt_usuarios WITH(UPDLOCK,HOLDLOCK)
            WHERE idEmpresa=@empresa AND user_tipouser_numero=1 AND user_estado='A')
        BEGIN
            IF @HashAlta IS NULL THROW 51021, 'Define una contraseña para el administrador.', 1;
            IF EXISTS (SELECT 1 FROM dbo.vt_usuarios WITH(UPDLOCK,HOLDLOCK)
                WHERE user_login=@LoginAlta OR user_email=@LoginAlta)
                THROW 51022, 'El usuario de acceso ya está registrado. Elige otro usuario y conserva el correo de contacto.', 1;
            IF LOWER(@LoginAlta)='admin' THROW 51022, 'Selecciona otro usuario de acceso.', 1;
            DECLARE @MatrizAlta int, @TitularAlta int;
            SELECT TOP (1) @MatrizAlta=CONVERT(int,l.loc_id), @TitularAlta=e.IdTitular
            FROM dbo.vt_localidades l JOIN dbo.EMPRESA e ON e.idEmpresa=l.idEmpresa
            WHERE l.idEmpresa=@empresa AND l.idSucursal=1 AND ISNULL(l.loc_estado,'A')='A' AND e.estado=1;
            IF @MatrizAlta IS NULL OR @TitularAlta IS NULL
                THROW 51023, 'No se encontró la matriz activa de la nueva empresa.', 1;
            INSERT dbo.vt_usuarios (user_nombre,user_login,user_clave,user_clave_segura,user_iniciales,user_email,
                user_celular,user_convensional,user_cedula,user_tipouser_numero,user_esp_numero,user_tipomedico,
                user_observaciones,user_estado,user_fechacambio,idEmpresa,idUsuarioFacturacion,user_login_solo)
            VALUES(@NombreAlta,@LoginAlta,'',@HashAlta,'AD',@CorreoAlta,@TelAlta,'','',1,0,'N','','A',GETDATE(),@empresa,@TitularAlta,
                CASE WHEN @LoginAlta=@CorreoAlta THEN 0 ELSE 1 END);
            DECLARE @UsuarioAlta int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.vt_usuarioLocalidades(ul_idUsuario,ul_idLocalidad,ul_estado)
            VALUES(@UsuarioAlta,@MatrizAlta,'A');
            UPDATE dbo.VT_SUSCRIPCION_COMPRA SET UsuarioAdministrador=@LoginAlta WHERE Id=@id AND IdEmpresa=@empresa;
        END;
        UPDATE dbo.VT_SUSCRIPCION_COMPRA SET ClaveAdministradorHash=NULL WHERE Id=@id AND IdEmpresa=@empresa;
        IF EXISTS (SELECT 1 FROM dbo.vt_usuarios WHERE idEmpresa=@empresa AND user_tipouser_numero=1
            AND user_estado='A' AND user_email=@CorreoAlta)
           AND NOT EXISTS (SELECT 1 FROM dbo.VT_SUSCRIPCION_CORREO WITH(UPDLOCK,HOLDLOCK) WHERE IdCompra=@id AND Tipo=3)
            INSERT dbo.VT_SUSCRIPCION_CORREO(IdCompra,Tipo) VALUES(@id,3);
        """;

    public async Task<int> CrearNuevaEmpresaAsync(Guid id, SessionStateService sesion, EContaxOrganizacionService organizacion, string? claveTemporal = null, string? usuarioAdministrador = null)
    {
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
        var compra = await ObtenerAsync(id) ?? throw new InvalidOperationException("No existe la solicitud.");
        var hashTemporal = string.IsNullOrEmpty(claveTemporal) ? null : HashAdministrador(claveTemporal);
        var usuarioAlta = string.IsNullOrWhiteSpace(usuarioAdministrador) ? null : Validar(usuarioAdministrador, 200, "usuario de acceso");
        if (compra.IdEmpresa is int existente)
        {
            // Recuperación de altas anteriores que quedaron sin administrador.
            await db.ExecuteAsync("""
                SET XACT_ABORT ON; BEGIN TRANSACTION;
                UPDATE dbo.VT_SUSCRIPCION_COMPRA SET Estado='Activa'
                WHERE Id=@id AND IdEmpresa=@empresa AND Estado='Solicitada' AND Total=0 AND [Plan]='gratuito';
                """ + AltaAdministradorSql + "COMMIT;",
                new { id, empresa=existente, hashTemporal, usuarioAlta });
            return existente;
        }
        if (compra.Estado is not ("Pagada" or "Solicitada")) throw new InvalidOperationException("La solicitud no está lista para activar.");
        return await organizacion.CrearEmpresaAsync(new EContaxEmpresaCreateDto { Nombre=compra.Empresa, Ruc=compra.Ruc },
            async (context, empresa) =>
            {
        var plan = CatalogoSuscripciones.Obtener(compra.Plan);
        // Reutilizar la cuenta de documentos de la nueva empresa. El beneficio ilimitado
        // se distingue de cualquier compra monetaria y caduca junto a la suscripción.
        var historial = plan.Documentos is null
            ? System.Text.Json.JsonSerializer.Serialize(new[] { new CompraDocumentosHistorialItem {
                Id = compra.Id.ToString("N"), IdEmpresa=empresa, Fecha=DateTime.Now,
                Descripcion="Beneficio incluido en suscripción " + plan.Nombre,
                FormaPago="Beneficio de suscripción", Estado="Incluido", SaldoAplicado=true,
                EsIlimitado=true, VigenciaHasta=DateTime.Now.AddMonths(1)
            } }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
            : "[]";
        await context.Database.ExecuteSqlRawAsync("""
            SET XACT_ABORT ON;

            IF NOT EXISTS(SELECT 1 FROM dbo.VT_SUSCRIPCION_COMPRA WITH(UPDLOCK,HOLDLOCK)
                WHERE Id=@id AND Estado IN ('Pagada','Solicitada') AND IdEmpresa IS NULL)
                THROW 51000, 'No se pudo vincular la nueva suscripción.', 1;
            IF NOT EXISTS(SELECT 1 FROM dbo.EMPRESA_CUENTA_DOCUMENTOS WITH(UPDLOCK,HOLDLOCK) WHERE IdEmpresa=@empresa)
                INSERT dbo.EMPRESA_CUENTA_DOCUMENTOS(IdEmpresa,SaldoDocumentos,HistorialComprasDocumentosJson)
                    VALUES(@empresa,@documentos,@historial);
            ELSE
            BEGIN
                IF EXISTS(SELECT 1 FROM dbo.EMPRESA_CUENTA_DOCUMENTOS WHERE IdEmpresa=@empresa
                    AND (SaldoDocumentos<>0 OR COALESCE(HistorialComprasDocumentosJson,'[]') NOT IN ('','[]')))
                    THROW 51000, 'La cuenta de documentos nueva debe estar vacía.', 1;
                UPDATE dbo.EMPRESA_CUENTA_DOCUMENTOS SET SaldoDocumentos=@documentos,
                    HistorialComprasDocumentosJson=@historial WHERE IdEmpresa=@empresa;
            END;
            UPDATE dbo.VT_SUSCRIPCION_COMPRA SET IdEmpresa=@empresa, Estado='Activa',
                VigenciaHasta=CASE WHEN Total=0 THEN NULL ELSE DATEADD(month,1,SYSUTCDATETIME()) END
            WHERE Id=@id AND Estado IN ('Pagada','Solicitada') AND IdEmpresa IS NULL;

            """ + AltaAdministradorSql, new SqlParameter("@id",id), new SqlParameter("@empresa",empresa),
                new SqlParameter("@documentos",plan.Documentos ?? 0), new SqlParameter("@historial",historial),
                new SqlParameter("@hashTemporal", System.Data.SqlDbType.NVarChar, 512) { Value = (object?)hashTemporal ?? DBNull.Value },
                new SqlParameter("@usuarioAlta", System.Data.SqlDbType.NVarChar, 200) { Value = (object?)usuarioAlta ?? DBNull.Value });
            });
    }

    public async Task<(bool Exito, string Mensaje)> ReabrirSolicitudGratuitaAsync(Guid id, SessionStateService sesion)
    {
        if (!await sesion.PuedeAdministrarEmpresasAsync()) throw new UnauthorizedAccessException();
        await AsegurarAsync();
        var resultado = await db.ExecuteScalarAsync<string>("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @cambio int;
            UPDATE c SET Estado='Solicitada'
            FROM dbo.VT_SUSCRIPCION_COMPRA c
            WHERE c.Id=@id AND c.[Plan]='gratuito' AND c.Total=0 AND c.Estado='Activa'
              AND c.IdEmpresa IS NOT NULL AND c.PagadaUtc IS NULL
              AND NOT EXISTS (SELECT 1 FROM dbo.vt_usuarios u WITH(UPDLOCK,HOLDLOCK) WHERE u.idEmpresa=c.IdEmpresa AND u.user_estado='A');
            SET @cambio=@@ROWCOUNT;
            SELECT CASE
                WHEN @cambio=1 THEN 'Regresada'
                WHEN c.Estado='Solicitada' AND c.[Plan]='gratuito' AND c.Total=0 THEN 'Solicitada'
                WHEN c.[Plan]<>'gratuito' OR c.Total<>0 OR c.PagadaUtc IS NOT NULL THEN 'Pago'
                WHEN c.IdEmpresa IS NULL THEN 'SinEmpresa'
                WHEN EXISTS (SELECT 1 FROM dbo.vt_usuarios u WHERE u.idEmpresa=c.IdEmpresa AND u.user_estado='A') THEN 'Usuarios'
                ELSE 'Estado'
            END FROM dbo.VT_SUSCRIPCION_COMPRA c WHERE c.Id=@id;
            COMMIT;
            """, new { id });
        return resultado switch
        {
            "Regresada" or "Solicitada" => (true, "La solicitud está pendiente de aprobación. La empresa se conservó."),
            "Usuarios" => (false, "La veterinaria ya tiene usuarios activos. Para proteger sus accesos, utiliza Completar administrador sin regresar la solicitud."),
            "Pago" => (false, "Solo se pueden regresar solicitudes gratuitas sin pago."),
            "SinEmpresa" => (false, "La solicitud aún no tiene una empresa asociada."),
            "Estado" => (false, "El estado actual de la solicitud no permite regresar el alta."),
            _ => (false, "No se encontró la solicitud.")
        };
    }

    public async Task<CompraSuscripcion?> ActualAsync(SessionStateService sesion)
    {
        if (!sesion.IsAuthenticated || sesion.EmpresaId is not > 0) return null;
        // Las empresas preexistentes no requieren migración ni alta comercial.
        return await db.QueryFirstOrDefaultAsync<CompraSuscripcion>("""
            IF OBJECT_ID(N'dbo.VT_SUSCRIPCION_COMPRA', N'U') IS NOT NULL
                EXEC sys.sp_executesql N'SELECT * FROM dbo.VT_SUSCRIPCION_COMPRA WHERE IdEmpresa=@id', N'@id int', @id=@empresa;
            ELSE SELECT CAST(NULL AS uniqueidentifier) AS Id WHERE 1=0;
            """, new { empresa=sesion.EmpresaId.Value });
    }

    private static string Validar(string? valor,int max,string campo)
    {
        valor = valor?.Trim();
        if (string.IsNullOrWhiteSpace(valor) || valor.Length>max) throw new InvalidOperationException($"Completa correctamente {campo}.");
        return valor;
    }
    private static string Cortar(string texto,int max) => texto.Length > max ? texto[..max] : texto;
}

public sealed class SuscripcionesBackOfficeWorker(IServiceScopeFactory scopes, ILogger<SuscripcionesBackOfficeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await using var scope = scopes.CreateAsyncScope(); await scope.ServiceProvider.GetRequiredService<SuscripcionesService>().ReintentarBackOfficeAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { logger.LogWarning(ex,"No se sincronizaron suscripciones en este ciclo."); }
        }
    }
}
