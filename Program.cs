using HosvetKardex.Web.Components;
using HosvetKardex.Web.Data;
using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;
using HosvetKardex.Web.Services.AsistenteIa;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Simetric.Data;
using Simetric.Services;
using Simetric.Services.EContax;

var aprovisionarSuperadministrador = args.Length > 0 && args[0] == "--aprovisionar-superadministrador";
var builder = WebApplication.CreateBuilder(aprovisionarSuperadministrador ? [] : args);
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});

// Configuración local no versionada para credenciales y secretos de desarrollo.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

var entornoDemo = await DemoComercialEntorno.ConfigurarAsync(builder.Configuration);
builder.Services.AddSingleton(entornoDemo);
builder.Services.AddScoped<DemoComercialService>();
builder.Services.AddScoped<DemoCuentasService>();
builder.Services.AddScoped<DemoCuentaData>();
builder.Services.AddScoped<DemoAislamiento>();
builder.Services.AddScoped<DemoLayoutState>();
builder.Services.AddTransient<DemoBloqueoHttp>();
builder.Services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler<DemoBloqueoHttp>());
builder.Services.AddScoped<DemoSesionService>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage.ProtectedSessionStorage>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, DemoCuentaCircuitHandler>();
if (entornoDemo.Activo)
{
    builder.Services.AddTransient<DemoSinRedExternaHandler>();
    builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, DemoCircuitHandler>();
    builder.Services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler<DemoSinRedExternaHandler>());
    builder.Services.AddDataProtection().SetApplicationName("EForVets.DemoComercial");
}

if (aprovisionarSuperadministrador)
{
    if (args.Length != 3)
    {
        Console.Error.WriteLine("Uso: --aprovisionar-superadministrador <correo> <nombre completo>");
        return 1;
    }
    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("VeterinariaConnection")))
    {
        Console.Error.WriteLine("Configura primero la conexión VeterinariaConnection de la base de destino.");
        return 1;
    }

    return await AprovisionamientoSuperadministrador.EjecutarAsync(builder.Configuration, args[1], args[2]);
}

if (!entornoDemo.Activo && string.IsNullOrWhiteSpace(builder.Configuration["FirmaClinicaApi:ApiKey"]) &&
    Uri.TryCreate(builder.Configuration["FirmaClinicaApi:Url"], UriKind.Absolute, out var urlFirmaConfigurada))
{
    var secretosFirma = new ConfigurationBuilder()
        .SetBasePath(builder.Environment.ContentRootPath)
        .AddJsonFile("App_Data/FirmasClinicas/api-local.json", optional: true)
        .Build();
    if (Uri.TryCreate(secretosFirma["Url"], UriKind.Absolute, out var urlFirmaSecreto) &&
        urlFirmaConfigurada == urlFirmaSecreto)
        builder.Configuration["FirmaClinicaApi:ApiKey"] = secretosFirma["ApiKey"];
}

if (!entornoDemo.Activo && builder.Environment.IsDevelopment() &&
    string.IsNullOrWhiteSpace(builder.Configuration["FirmaClinicaApi:ApiKey"]) &&
    Uri.TryCreate(builder.Configuration["FirmaClinicaApi:Url"], UriKind.Absolute, out var urlFirmaLocal) &&
    urlFirmaLocal == new Uri("https://localhost:7165/"))
{
    var directorioApiFirma = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "API.Firma"));
    if (Directory.Exists(directorioApiFirma))
    {
        var configuracionApiFirma = new ConfigurationBuilder()
            .SetBasePath(directorioApiFirma)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .Build();
        builder.Configuration["FirmaClinicaApi:ApiKey"] = configuracionApiFirma["ApiSecurity:ApiKey"];
    }
}

// La validacion de certificados pertenece al facturador migrado. Conservamos
// el mismo endpoint de E-FACT y, durante el desarrollo con ambos repositorios,
// reutilizamos su clave sin copiarla ni exponerla en este codigo fuente.
builder.Configuration["FirmaInfoApi:Url"] ??= "http://68.178.204.190:8090/api/firma/info";
builder.Configuration["FirmaInfoApi:RutaFirmasBase"] ??= "App_Data";
if (!entornoDemo.Activo && string.IsNullOrWhiteSpace(builder.Configuration["FirmaInfoApi:ApiKey"]))
{
    var eFactDirectory = Path.GetFullPath(Path.Combine(
        builder.Environment.ContentRootPath,
        "..",
        "E-FACT",
        "Simetric"));
    var eFactSettingsPath = Path.Combine(eFactDirectory, "appsettings.json");
    if (File.Exists(eFactSettingsPath))
    {
        var eFactConfiguration = new ConfigurationBuilder()
            .SetBasePath(eFactDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .Build();
        builder.Configuration["FirmaInfoApi:ApiKey"] =
            eFactConfiguration["FirmaInfoApi:ApiKey"];
    }
}

// Configuración global de exportación QuestPDF
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
QuestPDF.Settings.UseSystemFonts = true;
QuestPDF.Settings.ThrowOnMissingFontFamilies = false;

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(InternalApiAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, InternalApiAuthenticationHandler>(
        InternalApiAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddControllers(options =>
{
    options.Filters.Add<AlcanceApiFacturacionFilter>();
    options.Filters.Add<HosvetKardex.Web.Controller.ErrorApiMovilFilter>();
})
    .AddApplicationPart(typeof(Simetric.Controllers.FacturasController).Assembly)
    .ConfigureApplicationPartManager(partes =>
        partes.FeatureProviders.Add(new ControladoresHeredadosExcluidos()));

// Servicios de datos, negocio, inventario y reportería PDF/Excel
builder.Services.AddScoped<ISqlDataService, SqlDataService>();
builder.Services.AddScoped<FoliosEmpresaService>();
builder.Services.AddSingleton<SessionControlService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<SesionesDocumentos>();
builder.Services.AddSingleton<NotificacionClinicaHub>();
builder.Services.AddScoped<INotificacionClinicaService, NotificacionClinicaService>();
builder.Services.AddScoped<RecordatorioService>();
builder.Services.AddScoped<BorradorRegistroService>();
if (!entornoDemo.Activo) builder.Services.AddHostedService<RecordatorioCorreoWorker>();
builder.Services.AddScoped<SessionStateService>();
builder.Services.AddScoped<TutorialesVeterinariaService>();
builder.Services.AddScoped<VeterinariaAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp =>
    sp.GetRequiredService<VeterinariaAuthenticationStateProvider>());
builder.Services.AddScoped<IAuthService, HosvetKardex.Web.Services.AuthService>();
builder.Services.AddScoped<SuperadministracionService>();
builder.Services.AddScoped<IInventarioService, InventarioService>();
builder.Services.AddScoped<IFarmaciaService, FarmaciaService>();
builder.Services.AddHostedService<LiberacionReservasHospitalizacionWorker>();
builder.Services.AddScoped<IKardexService, KardexService>();
builder.Services.AddScoped<ArchivosSeguimientoService>();
builder.Services.AddScoped<IHospitalizacionService, HospitalizacionService>();
builder.Services.AddScoped<IFichasClinicasComplementariasService, FichasClinicasComplementariasService>();
builder.Services.AddScoped<IQuirofanoService, QuirofanoService>();
builder.Services.AddScoped<IConsultaExternaService, ConsultaExternaService>();
builder.Services.AddScoped<ILaboratorioImagenService, LaboratorioImagenService>();
builder.Services.AddScoped<IAdmisionFacturacionService, AdmisionFacturacionService>();
builder.Services.AddScoped<IPetshopService, PetshopService>();
builder.Services.AddScoped<IPeluqueriaService, PeluqueriaService>();
builder.Services.AddScoped<IFeedbackService, FeedbackService>();
builder.Services.AddSingleton<SoporteHub>();
builder.Services.AddScoped<ISoporteService, SoporteService>();
builder.Services.AddSingleton<LicenciaEmpresaHub>();
builder.Services.AddScoped<ILicenciaEmpresaService, LicenciaEmpresaService>();
builder.Services.AddScoped<MovilAccesoService>();
builder.Services.AddScoped<IFacturacionIntegradaService, FacturacionIntegradaService>();
builder.Services.AddScoped<FacturacionPageAccessService>();
builder.Services.AddScoped<IAdministracionClinicaService, AdministracionClinicaService>();
builder.Services.AddScoped<IGestionMigradaService, GestionMigradaService>();
builder.Services.AddScoped<IReporteTiemposInternosService, ReporteTiemposInternosService>();
builder.Services.AddScoped<IEFactCatalogService, EFactCatalogService>();
builder.Services.AddScoped<IdentidadDocumentosService>();
builder.Services.AddScoped<Simetric.Services.IIdentidadComprobantes, IdentidadComprobantesService>();
builder.Services.AddScoped<IReportExportService, ReportExportService>();
builder.Services.AddScoped<ReportesProveedoresService>();
builder.Services.AddSingleton<NumericaBackOfficeService>();

// Módulo original de Numerica: utiliza la misma base integrada y la sesión veterinaria.
var numericaConnection = builder.Configuration.GetConnectionString("VeterinariaConnection") ?? string.Empty;
if (numericaConnection.StartsWith("ConnectionString=", StringComparison.OrdinalIgnoreCase))
    numericaConnection = numericaConnection["ConnectionString=".Length..];
if (!string.IsNullOrWhiteSpace(numericaConnection))
{
    var csbNumerica = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(numericaConnection)
    {
        ConnectRetryCount = 3,
        ConnectRetryInterval = 2
    };
    numericaConnection = csbNumerica.ConnectionString;
}
builder.Configuration["ConnectionStrings:DefaultConnection"] = numericaConnection;
builder.Configuration["Documentos:SaldoPorEmpresa"] = "true";

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(numericaConnection, sql => sql.EnableRetryOnFailure(
        maxRetryCount: 3,
        maxRetryDelay: TimeSpan.FromSeconds(3),
        errorNumbersToAdd: [-1, 19, 64, 233, 10053, 10054])).AddInterceptors(new DemoBloqueoEf()));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<InternalApiToken>();
builder.Services.AddScoped(sp => new HttpClient(new InternalApiHeaderHandler(
    sp.GetRequiredService<InternalApiToken>(), sp.GetRequiredService<SessionStateService>(),
    new Uri(sp.GetRequiredService<NavigationManager>().BaseUri)))
{
    BaseAddress = new Uri(sp.GetRequiredService<NavigationManager>().BaseUri),
    Timeout = TimeSpan.FromSeconds(60)
});

builder.Services.AddSingleton<SqlAuditService>();
builder.Services.AddSingleton<AuditService>();
builder.Services.AddSingleton<CurrentUserContext>();
builder.Services.AddSingleton<AuditActorResolver>();
builder.Services.AddScoped<ICajaSerieResolver, CajaSerieResolver>();
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.AddScoped<HosvetKardex.Web.Services.IEmailService, HosvetKardex.Web.Services.EmailService>();
builder.Services.AddScoped<global::IEmailService, global::EmailService>();
builder.Services.AddScoped<IFacturaPdfService, FacturaPdfService>();
builder.Services.AddScoped<IGuiaRemisionPdfService, GuiaRemisionPdfService>();
builder.Services.AddScoped<ILiquidacionCompraPdfService, LiquidacionCompraPdfService>();
builder.Services.AddScoped<INotaCreditoPdfService, NotaCreditoPdfService>();
builder.Services.AddScoped<INotaDebitoPdfService, NotaDebitoPdfService>();
builder.Services.AddScoped<IRetencionPdfService, RetencionPdfService>();
builder.Services.AddScoped<IdentificacionService>();
builder.Services.AddScoped<FacturacionService>();
builder.Services.AddScoped<SecurityService>();
builder.Services.AddScoped<IMenuService, MenuService>();
builder.Services.AddScoped<TaxService>();
builder.Services.AddScoped<ProductCategoryService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<TipoClienteService>();
builder.Services.AddScoped<ClienteService>();
// Pagomedios consume una API externa también desde controladores y workers sin circuito Blazor.
builder.Services.AddHttpClient(PagomediosTokenProvider.ClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("e-ForVets/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<PagomediosTokenProvider>();
builder.Services.AddHttpClient<PagoService>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<RecargasDocumentosService>();
builder.Services.AddScoped<SuscripcionesService>();
builder.Services.AddScoped<SuscripcionesCorreoService>();
if (!entornoDemo.Activo) builder.Services.AddHostedService<SuscripcionesCorreoWorker>();
if (!entornoDemo.Activo) builder.Services.AddHostedService<SuscripcionesBackOfficeWorker>();
if (!entornoDemo.Activo) builder.Services.AddHostedService<ConciliacionTransferenciasDocumentos>();
builder.Services.AddScoped<IUsuarioService, UsuarioService>();
builder.Services.AddScoped<IEmpresaVeterinariaActual, EmpresaVeterinariaActual>();
builder.Services.AddScoped<IProveedorService, ProveedorService>();
builder.Services.AddScoped<AbonoService>();
builder.Services.AddScoped<CuentasPagarService>();
builder.Services.AddScoped<FacturaCompraManualService>();
builder.Services.AddScoped<ExamenesExternosService>();
builder.Services.AddScoped<GuiaRemisionService>();
builder.Services.AddScoped<NotaCreditoService>();
builder.Services.AddScoped<NotaDebitoService>();
builder.Services.AddScoped<RetencionGeneradaService>();
builder.Services.AddScoped<RetencionesService>();
builder.Services.AddScoped<RetencionCorreoService>();
builder.Services.AddScoped<ComprobanteRetencionGenerator>();
builder.Services.AddScoped<ComprasXmlService>();
builder.Services.AddScoped<LiquidacionCompraService>();
builder.Services.AddScoped<LiquidacionCompraXmlGenerator>();
builder.Services.AddScoped<ISimpleExcelExportService, SimpleExcelExportService>();
builder.Services.AddScoped<IFacturasExcelService, FacturasExcelService>();
builder.Services.AddScoped<ReporteComprobantesService>();
builder.Services.AddScoped<IReporteComprobantesPdfService, ReporteComprobantesPdfService>();
builder.Services.AddScoped<IReporteComprobantesExcelService, ReporteComprobantesExcelService>();
builder.Services.AddScoped<IEstadoCuentaExcelService, EstadoCuentaExcelService>();
builder.Services.AddScoped<IEstadoCuentaPdfService, EstadoCuentaPdfService>();
builder.Services.AddScoped<SweetAlertService>();
builder.Services.AddScoped<InitialSequencePromptService>();
builder.Services.AddScoped<ComprobanteCorreoEstadoService>();
builder.Services.AddScoped<EmisionControlService>();
builder.Services.AddScoped<CompraDocumentosFacturacionService>();
builder.Services.AddScoped<EmisorSistemaService>();
builder.Services.AddScoped<EmisorOnboardingService>();
builder.Services.AddScoped<ConfiguracionService>();
builder.Services.AddScoped<AdminCajaSecuenciaService>();
builder.Services.AddScoped<EmisorCertificadoProtector>();
builder.Services.AddScoped<EmisorCertificadoValidator>();
builder.Services.AddScoped<FirmaPathResolver>();
builder.Services.AddScoped<FacturaStoredProcedureBootstrapService>();
builder.Services.AddSingleton<FacturaPersistenceSchemaService>();
builder.Services.AddSingleton<CotizacionSchemaService>();
builder.Services.AddScoped<DemoCatalogService>();
builder.Services.AddScoped<UbicacionEcuadorCatalogService>();
builder.Services.AddHttpClient<CedulaLookupService>(client =>
{
    client.BaseAddress = new Uri("http://nessoftfact-001-site6.atempurl.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
    // ComisionesService es utilizado por la emision de facturas. No se habilitan
    // los portales comerciales de aliados ni el back-office de Numerica.
builder.Services.AddScoped<ComisionesService>();
builder.Services.AddScoped<EContaxErpSchemaService>();
builder.Services.AddScoped<EContaxConfigContribuyenteService>();
builder.Services.AddScoped<EContaxArqueoCajaService>();
builder.Services.AddScoped<EContaxAlertasVencimientoService>();
builder.Services.AddScoped<EContaxAtsService>();
builder.Services.AddScoped<EContaxReglaAsientoService>();
builder.Services.AddScoped<EContaxContabilidadService>();
builder.Services.AddScoped<EContaxAsientosPendientesService>();
builder.Services.AddScoped<EContaxNominaService>();
builder.Services.AddScoped<EContaxBancoService>();
builder.Services.AddScoped<EContaxAnticipoService>();
builder.Services.AddScoped<EContaxActivosFijosService>();
builder.Services.AddScoped<EContaxAmortizacionService>();
builder.Services.AddScoped(sp => new EContaxTenantService(
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>(), sp.GetRequiredService<IConfiguration>(),
    empresasGestionadasPorPlataforma: true));
builder.Services.AddScoped<EContaxSeguridadService>();
builder.Services.AddScoped<EContaxInventarioService>();
builder.Services.AddScoped<EContaxSharedDataService>();
builder.Services.AddScoped<EContaxAdministracionService>();
builder.Services.AddScoped<EContaxFacturacionService>();
builder.Services.AddScoped(sp => new EContaxOrganizacionService(
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>(), sp.GetRequiredService<EContaxTenantService>(),
    sp.GetRequiredService<SessionStateService>().PuedeAdministrarEmpresasAsync,
    sp.GetRequiredService<IEmpresaVeterinariaActual>()));
builder.Services.AddScoped<EContaxBodegaService>();
// La veterinaria conserva un catálogo compartido anterior a la asignación por empresa.
builder.Services.AddScoped(sp => new EContaxCatalogService(
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>(),
    sp.GetRequiredService<EContaxTenantService>(),
    sp.GetRequiredService<EContaxSeguridadService>(),
    incluirProductosSinEmpresa: true));
builder.Services.AddScoped<IEContaxInventarioReportePdfService, EContaxInventarioReportePdfService>();
builder.Services.AddScoped<EContaxOrdenCompraService>();
builder.Services.AddScoped<EContaxRecepcionCompraService>();
builder.Services.AddScoped(sp => new EContaxOrganizacionBootstrapService(
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>(), empresasGestionadasPorPlataforma: true));
builder.Services.AddSingleton<TutorialRegistryService>();
builder.Services.AddScoped<TutorialStateService>();
builder.Services.AddScoped<MenuStateService>();
builder.Services.AddScoped<AppAccessService>();
builder.Services.AddScoped<SelectedAppServiceStateService>();
builder.Services.Configure<OpenAiOptions>(builder.Configuration.GetSection(OpenAiOptions.SectionName));
builder.Services.AddHttpClient<OpenAiClientService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(40);
});
builder.Services.AddScoped<AsistenteIaKnowledgeCatalog>();
builder.Services.AddScoped<AsistenteIaExpedienteService>();
builder.Services.AddScoped<DosisMedicamentosService>();
builder.Services.AddScoped<AsistenteIaToolsService>();
builder.Services.AddScoped<AsistenteIaService>();
builder.Services.AddScoped<ConsumoIaService>();
builder.Services.AddHttpClient<FirmaInfoApiService>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddHttpClient<GeocodificacionMapsService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("e-ForVets-SistemaVeterinario/1.0");
});
var directorioDatosConfigurado = builder.Configuration["FirmaClinica:DirectorioDatos"];
var directorioFirmasClinicas = directorioDatosConfigurado;
if (string.IsNullOrWhiteSpace(directorioFirmasClinicas))
{
    directorioFirmasClinicas = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "FirmasClinicas");
}
else
{
    directorioFirmasClinicas = DirectorioPrivado(directorioFirmasClinicas, "FirmaClinica:DirectorioDatos");
}
builder.Services.AddSingleton(new DirectorioFirmaClinica(directorioFirmasClinicas));
builder.Services.AddKeyedSingleton<IDataProtectionProvider>("FirmaClinica", (services, _) =>
{
    var datos = services.GetRequiredService<DirectorioFirmaClinica>();
    var directorio = new DirectoryInfo(Path.Combine(datos.Ruta, "Claves"));
    return DataProtectionProvider.Create(directorio, opciones =>
    {
        opciones.SetApplicationName("HosvetKardex.FirmaClinica");
        opciones.DisableAutomaticKeyGeneration();
        if (OperatingSystem.IsWindows())
            opciones.ProtectKeysWithDpapi(protectToLocalMachine: true);
    });
});

var ambitoCertificados = builder.Environment.IsProduction()
    ? builder.Environment.EnvironmentName
    : $"{builder.Environment.EnvironmentName}/{Environment.MachineName}";
var rutaCertificadosConfigurada = builder.Configuration["FirmaClinica:DirectorioCertificados"];
var rutaBaseFacturacion = builder.Configuration["FirmaInfoApi:RutaFirmasBase"]?.Trim();
var usaAlmacenEnProyecto = builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(rutaCertificadosConfigurada);
var datosLocales = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var rutaLocalAnterior = string.IsNullOrWhiteSpace(datosLocales) ? null
    : Path.Combine(datosLocales, "HosvetKardex", "FirmaClinica", ambitoCertificados);
builder.Services.AddSingleton(new AlmacenCertificadosClinicos(ambitoCertificados, () =>
{
    if (usaAlmacenEnProyecto)
    {
        var rutaProyecto = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "FirmasClinicas",
            "AlmacenCertificados", ambitoCertificados);
        if (EstaDentroDe(rutaProyecto, builder.Environment.WebRootPath))
            throw new AlmacenCertificadosSinConfigurarException();

        return rutaProyecto;
    }

    var ruta = rutaCertificadosConfigurada;
    if (string.IsNullOrWhiteSpace(ruta))
    {
        if (rutaLocalAnterior is not null)
            ruta = rutaLocalAnterior;
        else if (!string.IsNullOrWhiteSpace(directorioDatosConfigurado))
            ruta = Path.Combine(directorioFirmasClinicas, "AlmacenCertificados", ambitoCertificados);
        else if (!string.IsNullOrWhiteSpace(rutaBaseFacturacion) &&
                 Path.IsPathFullyQualified(rutaBaseFacturacion) && EsDirectorioPrivado(rutaBaseFacturacion))
            ruta = Path.Combine(rutaBaseFacturacion, "FirmasClinicas", "AlmacenCertificados", ambitoCertificados);
        else
        {
            var rutaAppData = Path.Combine(directorioFirmasClinicas, "AlmacenCertificados", ambitoCertificados);
            if (EstaDentroDe(rutaAppData, builder.Environment.WebRootPath))
                throw new AlmacenCertificadosSinConfigurarException();

            return rutaAppData;
        }
    }

    return DirectorioPrivado(ruta, "FirmaClinica:DirectorioCertificados");
}, usaAlmacenEnProyecto ? rutaLocalAnterior : null));
builder.Services.AddScoped<CertificadosClinicosService>();

string DirectorioPrivado(string ruta, string clave)
{
    if (!Path.IsPathFullyQualified(ruta))
        throw new InvalidOperationException($"{clave} debe ser una ruta absoluta.");

    if (!EsDirectorioPrivado(ruta))
        throw new InvalidOperationException($"{clave} debe quedar fuera de la aplicación y de los archivos públicos.");

    return Path.GetFullPath(ruta);
}

bool EsDirectorioPrivado(string ruta) => !EstaDentroDe(ruta, builder.Environment.ContentRootPath) &&
    !EstaDentroDe(ruta, builder.Environment.WebRootPath);

static bool EstaDentroDe(string ruta, string? raiz)
{
    if (string.IsNullOrEmpty(raiz)) return false;

    var relativa = Path.GetRelativePath(raiz, ruta);
    return !Path.IsPathRooted(relativa) && relativa != ".." &&
        !relativa.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}

builder.Services.AddHttpClient<FirmaAltaService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);
    client.MaxResponseContentBufferSize = 10 * 1024 * 1024;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("FirmaTutorLoopback",client =>
{
    client.Timeout=TimeSpan.FromSeconds(90);
    client.MaxResponseContentBufferSize=10*1024*1024;
}).ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false});
builder.Services.AddHttpClient<SriXmlProcessorService>(client => client.Timeout = TimeSpan.FromSeconds(90));

var app = builder.Build();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/activar-demo"))
    {
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Cache-Control"] = "no-store";
    }
    await next();
});

if (entornoDemo.Activo)
{
    app.Use(async (context, next) =>
    {
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Path.StartsWithSegments("/api/movil") ||
            context.Request.Path.StartsWithSegments("/api/pagos") ||
            context.Request.Path.StartsWithSegments("/api/pagomedios"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        await next();
    });
}

// Asegurar columna SUJETO_FISCALIZACION en dbo.PRODUCTO antes de cualquier consulta EF
using (var scopeInit = app.Services.CreateScope())
{
    try
    {
        var bootstrapEContax = scopeInit.ServiceProvider.GetRequiredService<EContaxOrganizacionBootstrapService>();
        await bootstrapEContax.EnsureSchemaAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo preparar el esquema de organización e inventario EContax.");
    }

    try
    {
        var petshopService = scopeInit.ServiceProvider.GetRequiredService<IPetshopService>();
        await petshopService.EnsureSchemaAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo preparar el esquema del módulo Petshop.");
    }

    try
    {
        var peluqueriaService = scopeInit.ServiceProvider.GetRequiredService<IPeluqueriaService>();
        await peluqueriaService.EnsureSchemaAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo preparar el esquema del módulo Peluquería.");
    }

    try
    {
        var licenciaService = scopeInit.ServiceProvider.GetRequiredService<ILicenciaEmpresaService>();
        await licenciaService.EnsureSchemaAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo preparar el esquema del control de licencias por empresa.");
    }

    try
    {
        var dbFactoryInit = scopeInit.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var ctxInit = await dbFactoryInit.CreateDbContextAsync();
        await ctxInit.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID('dbo.PRODUCTO', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.PRODUCTO', 'SUJETO_FISCALIZACION') IS NULL
                ALTER TABLE dbo.PRODUCTO
                ADD SUJETO_FISCALIZACION BIT NOT NULL
                    CONSTRAINT DF_PRODUCTO_SUJETO_FISCALIZACION DEFAULT (0);");
        // Mismo contenido que Data/Migrations/20261222_CostoServiciosExternos.sql
        await ctxInit.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID('dbo.PRODUCTO', 'U') IS NOT NULL
               AND COL_LENGTH('dbo.PRODUCTO', 'COSTO_SERVICIO') IS NULL
                ALTER TABLE dbo.PRODUCTO
                ADD COSTO_SERVICIO DECIMAL(18,2) NOT NULL
                    CONSTRAINT DF_PRODUCTO_COSTO_SERVICIO DEFAULT (0);");
        // Misma tabla que Data/Migrations/20261223_ExamenesPorLineaDeCompra.sql
        await ctxInit.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID('dbo.COMPRA_EXAMEN_LINEA', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.COMPRA_EXAMEN_LINEA (
                    Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_COMPRA_EXAMEN_LINEA PRIMARY KEY,
                    CodCompra INT NOT NULL,
                    CodLineaCompra INT NOT NULL,
                    CodLinea INT NOT NULL,
                    IdEmpresa INT NOT NULL,
                    Cantidad DECIMAL(18,4) NOT NULL CONSTRAINT CK_COMPRA_EXAMEN_LINEA_Cantidad CHECK (Cantidad > 0),
                    CostoEstimado DECIMAL(18,2) NOT NULL,
                    CostoReal DECIMAL(18,2) NOT NULL,
                    IdUsuario INT NOT NULL,
                    Fecha DATETIME2 NOT NULL CONSTRAINT DF_COMPRA_EXAMEN_LINEA_Fecha DEFAULT (SYSDATETIME()),
                    CONSTRAINT UQ_COMPRA_EXAMEN_LINEA UNIQUE (CodLineaCompra, CodLinea)
                );
                CREATE INDEX IX_COMPRA_EXAMEN_LINEA_Compra ON dbo.COMPRA_EXAMEN_LINEA (CodCompra);
                CREATE INDEX IX_COMPRA_EXAMEN_LINEA_Examen ON dbo.COMPRA_EXAMEN_LINEA (CodLinea);
            END;");
    }
    catch { }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/api/movil"),
    branch => branch.UseHttpsRedirection());
app.UseMiddleware<HosvetKardex.Web.Controller.ErrorApiMovil>();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapPost("/sesion/documentos", SesionesDocumentos.VincularNavegador);
app.UseMiddleware<DocumentosPrivadosMiddleware>();

// Mantiene privados los datos de la aplicación y el acceso directo a las fotografías clínicas.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/App_Data/FirmasClinicas", StringComparison.OrdinalIgnoreCase) ||
        context.Request.Path.StartsWithSegments("/App_Data/DocumentosPrivados", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    if (context.Request.Path.StartsWithSegments("/PacientesFotos", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
});

// Sirve archivos generados en tiempo de ejecución, como fotografías de pacientes.
app.UseStaticFiles();
app.MapStaticAssets();

// Fotografías cargadas después de publicar/compilar, resueltas por NHCL (solo con token firmado).
app.MapGet("/pacientes-fotos/{nhcl:int}", async (int nhcl, long? t, string? s, HttpContext context, IWebHostEnvironment env,
    SessionControlService sessionControl, SesionesDocumentos sesiones, SessionStateService sesion, ISqlDataService sql) =>
{
    context.Response.Headers.CacheControl = "private, no-store";
    if (!t.HasValue || !sessionControl.ValidarFotoToken(nhcl, t.Value, s))
        return Results.Unauthorized();

    var documento = sesiones.Obtener(context.Request.Cookies[SesionesDocumentos.Cookie]);
    if (documento is null || !await sesion.RestaurarParaDocumentosAsync(documento)) return Results.Unauthorized();
    if (!await AlcanceEmpresaClinica.PuedeConsultarPacienteAsync(sql, sesion, nhcl)) return Results.NotFound();

    string directorio = Path.Combine(env.WebRootPath, "PacientesFotos");
    if (!Directory.Exists(directorio)) return Results.NotFound();
    string? archivo = Directory.EnumerateFiles(directorio, $"{nhcl}.*").FirstOrDefault();
    if (archivo is null) return Results.NotFound();
    string contentType = Path.GetExtension(archivo).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };
    return Results.File(archivo, contentType);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
return 0;
