using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;

namespace HosvetKardex.Web.Components.Pages;

// La demo no usa servicios de producción, credenciales, archivos ni base de datos.
// Cada instancia mantiene sus propios registros de ejemplo.
public partial class DemoVeterinaria : IDisposable
{
    private static readonly DemoVista[] Menu = DemoCatalogoVistas.Menu;
    private record Modulo(string Id, string NombreRegistro, string Detalle, string Responsable, string Inicial, string Accion, string Final, bool Paciente = true, bool Importe = false, bool Cantidad = false, bool SoloLectura = false);
    private static readonly Modulo[] Modulos = [
        new("planes","Plan","Modalidad","Vigencia","Disponible","Seleccionar","Seleccionado",false),
        new("apuntes","Apunte","Título","Médico","Borrador","Registrar apunte","Registrado"),
        new("signos","Control","Observación","Auxiliar","Registrado","Confirmar","Confirmado"),
        new("transfusion","Ficha de transfusión","Componente sanguíneo","Médico","En registro","Finalizar","Finalizada"),
        new("epicrisis","Epicrisis","Motivo de ingreso","Médico","Borrador","Guardar epicrisis","Registrada"),
        new("diagnosticos","Diagnóstico","Descripción","Código","Activo","Inactivar","Inactivo",false),
        new("recordatorios","Recordatorio","Motivo","Responsable","Pendiente","Completar","Completado"),
        new("recetas","Receta","Producto / indicaciones","Médico","Emitida","","En farmacia",Cantidad:true),
        new("vacunas","Registro","Vacuna / desparasitación","Médico","Aplicada","Programar refuerzo","Refuerzo programado"),
        new("hospital","Ingreso","Motivo / jaula","Médico","Hospitalizado","Dar alta","Alta"),
        new("monitoreo","Monitoreo","Constantes / observación","Auxiliar","Registrado","Confirmar","Confirmado"),
        new("evoluciones","Evolución","Evaluación","Médico","Borrador","Guardar evolución","Registrada"),
        new("documentos","Documento","Consentimiento / alta","Médico","Borrador","Firmar (simulado)","Firmado (demo)"),
        new("cirugias","Cirugía","Procedimiento / sala","Cirujano","Programada","Iniciar cirugía","En cirugía"),
        new("pausa","Lista de verificación","Verificaciones","Responsable","Pendiente","Confirmar","Completa"),
        new("anestesia","Registro de anestesia","Observaciones","Anestesiólogo","En registro","Finalizar","Finalizado"),
        new("protocolo","Protocolo","Procedimiento","Cirujano","En registro","Finalizar","Finalizado"),
        new("recuperacion","Recuperación","Observaciones","Responsable","En recuperación","Dar alta","Alta"),
        new("farmacia","Despacho","Producto","Responsable","Pendiente","Despachar","Despachado",Cantidad:true),
        new("laboratorio","Orden diagnóstica","Examen solicitado","Médico","Solicitada","Registrar resultado","En resultados"),
        new("resultados","Resultado","Resultado / informe","Laboratorio","Pendiente","Subir resultado","REALIZADO"),
        new("prefactura","Pre-factura","Concepto","Responsable","Pendiente","Generar factura (demo)","Facturada",Importe:true),
        new("facturas","Factura","Concepto","Cajero","Emitida (demo)","Registrar cobro","Pagada (demo)",Importe:true),
        new("caja","Movimiento de caja","Concepto","Cajero","Abierto","Cerrar","Cerrado",false,true),
        new("emisor","Configuración","Dato del emisor (ficticio)","Responsable","Pendiente","Validar (demo)","Validado (demo)",false),
        new("proveedores","Proveedor","Nombre comercial","Contacto","Activo","Inactivar","Inactivo",false),
        new("compras","Orden de compra","Producto","Proveedor","Pendiente","Recibir compra","Recibida",false,true,true),
        new("cartera","Cuenta","Concepto","Tercero","Pendiente","Registrar pago (demo)","Pagada (demo)",false,true),
        new("asientos","Asiento","Concepto","Cuenta","Pendiente","Contabilizar (demo)","Contabilizado",false,true),
        new("bodegas","Bodega","Nombre","Ubicación","Activa","Inactivar","Inactiva",false),
        new("movimientos","Movimiento","Producto","Tipo (Entrada/Salida)","Pendiente","Confirmar movimiento","Aplicado",false,false,true),
        new("servicios","Servicio","Nombre","Categoría","Activo","Inactivar","Inactivo",false,true),
        new("catalogos","Catálogo","Nombre","Tipo","Activo","Inactivar","Inactivo",false),
        new("localidades","Localidad","Nombre","Especialidad","Activa","Inactivar","Inactiva",false),
        new("consultorios","Consultorio","Nombre","Piso","Disponible","Ocupar","Ocupado",false),
        new("salas","Sala","Nombre","Ubicación","Disponible","Reservar","Reservada",false),
        new("jaulas","Jaula","Nombre","Área","Disponible","Ocupar","Ocupada",false),
        new("usuarios","Usuario","Nombre","Rol","Activo","Inactivar","Inactivo",false),
        new("roles","Rol","Nombre","Permisos simulados","Activo","Inactivar","Inactivo",false),
        new("auditoria","Evento","Actividad","Usuario","Registrado","","Registrado",false,SoloLectura:true),
        new("movil","Invitación","Correo ficticio","Responsable","Pendiente","Simular invitación","Invitado (demo)"),
        new("perfil","Perfil","Nombre","Rol / contacto ficticio","Activo","","Activo",false)
    ];

    private record PacienteDemo { public int Id; public string Nombre = ""; public string Especie = "Canino"; public string Tutor = ""; public string Raza = ""; public string Sexo = "Hembra"; public string Documento = ""; public string Email = ""; public string Telefono = ""; public string Direccion = ""; public string Esterilizado = "No"; public DateTime Nacimiento = DateTime.Today.AddYears(-3); public string Microchip = ""; public bool InvitarMovil; public DateTime? FechaFallecido; public string MotivoFallecido=""; }
    private record CitaDemo { public int Id; public int PacienteId; public DateTime Fecha = DateTime.Today; public DateTime Hora = DateTime.Today.AddHours(11); public string Motivo = ""; public string Medico = "Dra. Demo"; public string Estado = "Agendada"; public string TipoConsulta = "Consulta general"; public string Modalidad = "Presencial"; public string Especialidad = "Medicina general"; }
    private class OrdenDemo { public int Id; public int PacienteId; public string Motivo = ""; public string Medico = "Dra. Demo"; public string Estado = "Triaje"; public string Prioridad = "Estándar"; public DateTime Fecha = DateTime.Now; public DateTime? InicioTriaje; public DateTime? FinTriaje; public DateTime? InicioConsulta; public DateTime? FinConsulta; public decimal Peso; public decimal Temperatura; public int Frecuencia; public int Respiratoria; public string Temperamento = "Tranquilo"; public string Evaluacion = ""; public string Diagnostico = ""; public string Indicaciones = ""; public string Antecedentes = ""; public string TipoConsulta = "Consulta general"; public string Modalidad = "Presencial"; public string Especialidad = "Medicina general"; public bool TriajeMedico = true; public bool Procedimiento; public bool ControlRevision; public int CitaOrigenId; public decimal Tllc; public int Deshidratacion; public int Icc = 5; public string Pulso = ""; public string ObservacionTriaje = ""; public string Esterilizado = "No"; public string Mucosas = ""; public string Auscultacion = ""; public string Palpacion = ""; public string Hallazgos = ""; public string ReflejoTusigeno = ""; public string Linfonodos = ""; public string Tiroides = ""; public string Piel = ""; public string CavidadOral = ""; public string Pronostico = "Bueno"; public string EstadoParte = "PENDIENTE"; public string PlanTerapeutico = ""; public string Recomendaciones = ""; public string CodigoDiagnostico = ""; public string Subjetivo = ""; public string Objetivo = ""; public string Analisis = ""; public string Plan = ""; public string DiagnosticoTipo = "Presuntivo"; public DateTime? ProximoControl; public bool RequiereHospitalizacion; public bool RequiereCirugia; public string Alimentacion = ""; public string Convivencia = ""; public List<DetalleClinico> Detalles = []; public List<(string Codigo,string Tipo,string Observacion)> DiagnosticosRegistrados=[]; public List<(string Alimentacion,string Convivencia,string Descripcion)> AntecedentesRegistrados=[]; }
    private record Registro { public int Id; public int PacienteId; public string Detalle = ""; public string Responsable = ""; public DateTime Fecha = DateTime.Today; public string Estado = ""; public decimal Valor; public decimal Cobrado; public int OrigenId; public decimal Cantidad = 1; public string Notas = ""; public int OrdenId; public string Categoria = "Control"; public string Prioridad = "Normal"; public bool AvisoTutor; public decimal Temperatura; public int Fc; public int Fr; public decimal Medicion; public string LoginUsuario="",EmailUsuario="",CelularUsuario="",CedulaUsuario="",EspecialidadUsuario="",TipoMedicoUsuario="P"; public bool LeidoDemo; public DateTime? ProximaDemo; public bool Verificado1; public bool Verificado2; public bool Verificado3; }
    private record DetalleClinico(string Tipo, string Nombre, int Cantidad, string Notas) { public int RegistroId; public int ProductoId; public bool Confirmado; }
    private class Producto { public int Id; public string Nombre = ""; public string Categoria = ""; public decimal Stock; public decimal Precio; public string Codigo="",Subcategoria="",Presentacion="Unidad",Estado="Activo"; }
    private class SucursalDemo {
        public List<PacienteDemo> Pacientes = [];
        public List<PisoClinicoDto> PisosDemo = [];
        public List<CitaDemo> Citas = [];
        public List<OrdenDemo> Ordenes = [];
        public List<Producto> Productos = [];
        public Dictionary<string,List<Registro>> Registros = []; public DatosDemoExtra Extra = new(); public List<TurnoDemo> Turnos=[]; public List<BloqueoDemo> Bloqueos=[]; public Dictionary<string,HojaClinicaDemo> Hojas=[];
    }

    private Dictionary<string,SucursalDemo> Sucursales = [];
    private string Sucursal = "Matriz Demo";
    private SucursalDemo Datos => Sucursales[Sucursal];
    private List<PacienteDemo> Pacientes => Datos.Pacientes;
    private List<CitaDemo> Citas => Datos.Citas;
    private List<OrdenDemo> Ordenes => Datos.Ordenes;
    private List<Producto> Productos => Datos.Productos;
    private string Vista = "inicio", Mensaje = "", Error = "", Filtro = "", BuscarMenu = "", EstadoFiltro = "";
    private bool MenuCerrado, ConfirmarReinicio;
    private HashSet<string> GruposAbiertos = ["Admisión","Consulta e historia"];
    private string? Modal, DesplazarA, TutorAbierto;
    private OrdenDemo? Seleccionada;
    private PacienteDemo EditPaciente = new();
    private CitaDemo EditCita = new();
    private OrdenDemo EditOrden = new();
    private Registro EditRegistro = new();
    private Producto EditProducto = new();
    private int Tab; private PacienteDemo? ResumenPaciente; private int TabResumen; private string MedicoAgenda = ""; private DateTime FechaAgenda = DateTime.Today; private bool TodasFechas; private string TipoDetalle = "Receta", NombreDetalle = "", NotasDetalle = ""; private int CantidadDetalle = 1; private string MedicamentoDemo = "", PosologiaDemo = "", ServicioDemo = "", CategoriaServicioDemo = "Procedimientos", PrioridadServicioDemo = "Rutina", ObservacionServicioDemo = "", InsumoDemo = "", ViaDemo = ""; private int CantidadRecetaDemo = 1, CantidadInsumoDemo = 1;
    private static readonly string[] TiposConsulta = ["Consulta general","Control","Vacunación","Urgencia","Procedimiento"];
    private IEnumerable<string> Especialidades=>Registros("catalogos").Where(r=>r.Responsable=="Especialidad"&&r.Estado=="Activo").Select(r=>r.Detalle);
    private static readonly string[] Pestanas = ["1. Examen físico, constantes y temperamento","2. Evaluación clínica y plan","3. Diagnósticos y prescripción","4. Antecedentes y carnet vacunas"];
    private string FiltroRecordatorio="", FiltroCategoria="";
    private bool CoincideRecordatorio(Registro r,string filtro) => filtro switch {"Hoy"=>r.Estado!="Completado"&&r.Fecha.Date==DateTime.Today,"Próximos"=>r.Estado!="Completado"&&r.Fecha.Date>DateTime.Today,"Vencidos"=>r.Estado!="Completado"&&r.Fecha.Date<DateTime.Today,"Completados"=>r.Estado=="Completado",_=>true};
    private int PacienteExpediente=1, PacienteFactura=1;
    private int ProductoFactura=1, CantidadFactura=1;
    private List<(int ProductoId,int Cantidad)> LineasFactura=[];
    private readonly Dictionary<int,HashSet<string>> PermisosPorUsuarioDemo=new();
    private readonly Dictionary<int,HashSet<string>> BorradorPermisosDemo=new();
    private readonly Dictionary<int,HashSet<string>> ExclusionesUsuarioDemo=new(), BorradorExclusionesUsuarioDemo=new();
    private int UsuarioPermisosId=1;
    private void AgregarLineaFactura(){if(CantidadFactura<1||!Productos.Any(p=>p.Id==ProductoFactura&&p.Estado=="Activo"))return;LineasFactura.Add((ProductoFactura,CantidadFactura));}
    private decimal TotalFactura=>CargosFacturaDemo.Sum(r=>r.Valor)+LineasFactura.Sum(l=>(Productos.FirstOrDefault(p=>p.Id==l.ProductoId)?.Precio??0)*l.Cantidad);
    private void EmitirFacturaDemo()=>EmitirFacturaFlujoDemo();
    private Registro? UsuarioPermisosActual=>Registros("usuarios").FirstOrDefault(u=>u.Id==UsuarioPermisosId);
    private bool EsAdministradorPermisosDemo=>UsuarioPermisosActual?.Responsable=="Administrador";
    private HashSet<string> PermisosDemo
    {
        get
        {
            if(EsAdministradorPermisosDemo)return DemoSesion.Cuenta?.VistasPermitidas.ToHashSet(StringComparer.OrdinalIgnoreCase)??new(StringComparer.OrdinalIgnoreCase);
            if(!BorradorPermisosDemo.TryGetValue(UsuarioPermisosId,out var borrador))
            {
                borrador=PermisosPorUsuarioDemo.TryGetValue(UsuarioPermisosId,out var guardado)?
                    new HashSet<string>(guardado,StringComparer.OrdinalIgnoreCase):
                    new HashSet<string>(PermisosRolPredeterminadoDemo(UsuarioPermisosActual?.Responsable).Where(VistaCuentaDemo),StringComparer.OrdinalIgnoreCase);
                BorradorPermisosDemo[UsuarioPermisosId]=borrador;
            }
            borrador.RemoveWhere(id=>!VistaCuentaDemo(id));return borrador;
        }
    }
    private HashSet<string> ExclusionesBorradorDemo { get { if(!BorradorExclusionesUsuarioDemo.TryGetValue(UsuarioPermisosId,out var x)){x=new HashSet<string>(ExclusionesUsuarioDemo.TryGetValue(UsuarioPermisosId,out var guardadas)?guardadas:ExclusionesRolDemo(UsuarioPermisosActual?.Responsable),StringComparer.OrdinalIgnoreCase);BorradorExclusionesUsuarioDemo[UsuarioPermisosId]=x;}return x;} }
    private HashSet<string> PermisosEfectivosUsuarioDemo=>EsAdministradorPermisosDemo?PermisosDemo:DemoCatalogoVistas.Expandir(PermisosDemo,ExclusionesBorradorDemo,Menu.Where(v=>VistaCuentaDemo(v.Id)).Select(v=>v.Id));
    private void CambiarPermiso(string id,bool valor){if(EsAdministradorPermisosDemo||id=="inicio"||!VistaCuentaDemo(id))return;if(valor){PermisosDemo.Add(id);ExclusionesBorradorDemo.Remove(id);}else{PermisosDemo.Remove(id);ExclusionesBorradorDemo.Add(id);}}
    private void GuardarPermisosUsuarioDemo()
    {
        if(!VistaPermitidaDemo("permisos")||EsAdministradorPermisosDemo||UsuarioPermisosActual is null)return;
        PermisosPorUsuarioDemo[UsuarioPermisosId]=new HashSet<string>(PermisosDemo,StringComparer.OrdinalIgnoreCase);
        ExclusionesUsuarioDemo[UsuarioPermisosId]=new HashSet<string>(ExclusionesBorradorDemo,StringComparer.OrdinalIgnoreCase);
        Registrar("Permisos simulados guardados: "+UsuarioPermisosActual.Detalle);
        Aviso("Permisos del usuario de ejemplo guardados. La cuenta demo conserva el alcance asignado por el superadministrador.");
    }
    [Parameter] public string? RutaDemo {get;set;}
    private static readonly Dictionary<string,string> RutasDemo = DemoCatalogoVistas.Rutas;
    private void NavegarDemo(string vista,int? orden=null)
    {
        if(!PuedeAccederDemo(vista))return;
        var ruta="/demo/"+RutasDemo[vista]+(orden.HasValue?"/"+orden.Value:"");
        if(orden.HasValue && (vista is ("triaje" or "anamnesis" or "recetas") || ModulosClinicaDemo.Contains(vista)) && Ordenes.FirstOrDefault(o=>o.Id==orden.Value) is { } ordenClinica)ruta+="/"+ordenClinica.PacienteId;
        if(!string.Equals(new Uri(NavegacionDemo.Uri).AbsolutePath,ruta,StringComparison.OrdinalIgnoreCase))NavegacionDemo.NavigateTo(ruta);
    }
    protected override void OnParametersSet()
    {
        var ruta=(RutaDemo??"").Trim('/');
        ruta=ruta.ToLowerInvariant();
        if(DemoCatalogoVistas.IdRutaMenu(ruta) is { } idExacto)ruta=RutasDemo[idExacto];
        if(ruta.Length==0){if(Vista!="inicio")CambiarVista("inicio",false);return;}
        var destino=RutasDemo.OrderByDescending(x=>x.Value.Length).FirstOrDefault(x=>ruta==x.Value||ruta.StartsWith(x.Value+"/",StringComparison.Ordinal));
        if(destino.Key is null||DemoCatalogoVistas.IdRuta("/demo/"+ruta)!=destino.Key||!VistaPermitidaDemo(destino.Key))
        {
            CambiarVista("inicio",false);
            NavegacionDemo.NavigateTo("/demo/dashboard", replace: true);
            return;
        }
        if(Vista!=destino.Key)CambiarVista(destino.Key,false);
        if(destino.Key=="nuevafactura"&&ruta.Length>destino.Value.Length&&int.TryParse(ruta[(destino.Value.Length+1)..],out var pedido))
        {
            var cargo=Registros("prefactura").FirstOrDefault(r=>r.OrdenId==pedido&&r.Estado=="Pendiente");
            if(cargo is not null){FacturaOrdenDemo=pedido;PacienteFactura=cargo.PacienteId;}
        }
        if(destino.Key is ("farmacia" or "prefactura") || ModulosClinicaDemo.Contains(destino.Key)){var contexto=ruta.Length>destino.Value.Length?ruta[(destino.Value.Length+1)..]:"";if(int.TryParse(contexto.Split('/')[0],out var ordenContexto)&&Ordenes.FirstOrDefault(o=>o.Id==ordenContexto) is { } ordenVinculada){FiltroOrdenModulo=ordenVinculada.Id;PacienteOrdenModulo=ordenVinculada.PacienteId;IdCirugiaClinicaDemo=CirugiasClinicasDemo.FirstOrDefault(r=>r.OrdenId==ordenContexto)?.Id??0;}else{FiltroOrdenModulo=PacienteOrdenModulo=0;}}
        if(destino.Key is ("apuntes" or "expediente")){var contextoHistoria=ruta.Length>destino.Value.Length?ruta[(destino.Value.Length+1)..]:"";if(int.TryParse(contextoHistoria,out int nhclHistoria)){if(destino.Key=="apuntes")NhclApuntesDemo=nhclHistoria;else PacienteExpediente=nhclHistoria;}}
        if(destino.Key=="recetas"){var restoReceta=ruta.Length>destino.Value.Length?ruta[(destino.Value.Length+1)..]:"";if(int.TryParse(restoReceta.Split('/')[0],out var rx))SeleccionarOrdenRecetaDemo(rx,false);else FiltroOrdenModulo=0;}
        if(destino.Key is "triaje" or "anamnesis" or "historial")
        {
            var resto=ruta.Length>destino.Value.Length?ruta[(destino.Value.Length+1)..]:"";
            if(int.TryParse(resto.Split('/')[0],out var id)){var o=Ordenes.FirstOrDefault(o=>o.Id==id);if(o is not null&&(destino.Key switch{"historial"=>o.Estado=="Finalizada","triaje"=>o.Estado=="Triaje","anamnesis"=>o.Estado is "Triaje" or "Consulta",_=>false})&&Seleccionada?.Id!=o.Id){Seleccionada=o;FichaTriajeDemo=o.Estado=="Triaje"?CrearFichaTriaje(o):null;Tab=0;DesplazarA="atencion-demo-abierta";}}
            else if(Seleccionada is not null){Seleccionada=null;DesplazarA="listado-demo";}
        }
    }
    private static string IconoGrupo(string grupo)=>grupo switch {"Admisión"=>"admission","Auxiliares"=>"kardex","Consulta e historia"=>"consultation","Hospitalización 24h"=>"hospital","Quirófano y anestesia"=>"surgery","Laboratorio e imagen"=>"diagnostic","Facturación"=>"billing","Compras"=>"bi-bag-check","Inventarios"=>"bi-box-seam","Contabilidad"=>"bi-journal-bookmark","Configuración clínica"=>"consultation","Organización"=>"hospital","Seguridad"=>"security",_=>"bi-grid"};
    // Visual shells use the same page-specific classes as the corresponding real route.
    private string ClaseVista=>Vista switch
    {
        "inicio"=>"vet-dashboard-page", "vacunas"=>"consulta-clinica", "asignarstock"=>"contabilidad-shell", "cirugias" or "recetas"=>"consulta-clinica", "laboratorio"=>"diagnostic-orders", "pacientes"=>"clients-page", "agenda"=>"agenda-page", "ordenes" or "triaje"=>"triage-page",
        "anamnesis"=>"soap-view", "historial" or "seguimiento" or "apuntes" or "expediente" or "epicrisis" or "farmacia" or "reportes" or "tiempos"=>"consulta-clinica",
        "recordatorios"=>"rec-page", "hospital"=>"hosp-bandeja-page", "monitoreo"=>"ficha-view ficha-ajustada", "signos"=>"signos-view",
        "pausa"=>"pausa-view", "evoluciones"=>"evolucion-view", "transfusion"=>"clinical-forms-page", "documentos"=>"consulta-clinica autorizaciones-alta",
        "anestesia"=>"anesthesia-view", "recuperacion"=>"recuperacion-view", "protocolo"=>"protocolo-view", "resultados"=>"results-view",
        "nuevafactura" or "notacredito" or "notadebito" or "registrarcompra"=>"bg-light-modern docs-unified-page",
        "guia"=>"bg-light-modern docs-unified-page compact-guia-page", "liquidacion"=>"bg-light-modern docs-unified-page compact-liquidacion-page", "retencion"=>"bg-light-modern docs-unified-page compact-import-page",
        "facturas" or "notascredito" or "notasdebito" or "retenciones" or "guias" or "liquidaciones"=>"facturas-shell",
        "compras"=>"purchase-orders-page purchase-flow-shell", "recepciones"=>"purchase-receptions-page purchase-flow-shell", "miscompras" or "descargarsri"=>"purchase-flow-shell",
        "pagar" or "registrarpago" or "estadoproveedor"=>"payable-shell", "cartera"=>"abono-shell", "terceros" or "proveedores" or "firma" or "emisor"=>"entity-shell",
        "inventario"=>"inventory-shell", "bodegas"=>"bodega-shell", "movimientos"=>"inventory-operations-shell", "reportesinventario"=>"inventory-report-shell", "fiscalizacion"=>"fisc-shell",
        "caja" or "asientos" or "plancuentas" or "configasientos" or "asientospendientes" or "diario" or "mayor" or "balancecomprobacion" or "balancegeneral" or "estadoresultados" or "flujoefectivo" or "bancos" or "anticipos" or "activosregistro" or "activoscategorias" or "activosmovimientos" or "activosdepreciacion" or "activosreportes" or "intangiblesregistro" or "intangiblescategorias" or "intangiblesmovimientos" or "intangiblesamortizacion" or "intangiblesreportes" or "nominaempleados" or "nominarubros" or "nominaroles"=>"contabilidad-shell",
        "consultorios" or "jaulas"=>"clinical-kardex organizacion-kardex", "salas"=>"clinical-kardex organizacion-kardex salas-quirofano",
        "productos" or "servicios" or "diagnosticos"=>"consulta-clinica", "catalogos" or "localidades" or "roles"=>"catalog-page",
        "usuarios"=>"users-page", "permisos"=>"permissions-page", "auditoria"=>"audit-page", "perfil"=>"vet-profile", "planes"=>"subscriptions-page",
        "secuencias"=>"points-page", "recargas"=>"recargas-shell", "configcontable"=>"config-shell", "infusiones"=>"infusion-page",
        _=>""
    };
    private string ClaseEncabezado=>Vista switch
    {
        "agenda"=>"agenda-hero mb-3 p-3 bg-white", "ordenes"=>"triage-hero bg-white", "hospital"=>"bandeja-hero",
        "monitoreo"=>"ficha-hero no-print", "signos"=>"signos-hero no-print", "pausa"=>"pausa-hero", "evoluciones"=>"evolucion-hero",
        "anestesia"=>"anesthesia-hero no-print", "transfusion"=>"clinical-titlebar shadow-sm", "recuperacion"=>"recuperacion-header", "protocolo"=>"protocolo-header",
        "facturas"=>"facturas-hero", "prefactura"=>"bg-white border-start border-4 border-warning",
        "compras" or "miscompras" or "recepciones"=>"purchase-hero", "inventario"=>"inventory-hero", "bodegas"=>"bodega-hero", "movimientos"=>"inventory-hero",
        "laboratorio"=>"diagnostic-orders-hero", "cartera"=>"abono-hero", "caja" or "asientos"=>"contabilidad-header", _=>""
    };
    private string ClaseTituloClinicaDemo=>Vista switch
    {
        "signos"=>"signos-heading", "anestesia"=>"anesthesia-title", "protocolo"=>"protocolo-heading", "recuperacion"=>"recuperacion-heading", "evoluciones"=>"evolucion-heading", _=>"consulta-titulo"
    };
    private string ClaseAccionesClinicaDemo=>Vista switch
    {
        "signos"=>"signos-actions", "anestesia"=>"anesthesia-actions", "protocolo" or "recuperacion"=>"d-flex flex-wrap gap-2 align-items-center", _=>"consulta-acciones"
    };
    private string ClaseIcono=>Vista switch {"agenda"=>"agenda-hero-icon","ordenes"=>"triage-hero-icon",_=>""};
    private DemoVista Actual => Menu.First(m=>m.Id==Vista);
    private Modulo? ModuloActual => Modulos.FirstOrDefault(m=>m.Id==Vista);
    private IEnumerable<DemoVista> DestinosBusqueda => MenuPlanDemo.Where(m=>Coincide(m.Nombre+" "+m.Grupo,BuscarMenu));
    private IEnumerable<CitaDemo> CitasVisibles => CitasAgendaFiltradasDemo.Where(c=>(TodasFechas || c.Fecha.Date==FechaAgenda.Date) && (MedicoAgenda==""||c.Medico==MedicoAgenda) && Coincide(PacienteNombre(c.PacienteId)+" "+TutorNombre(c.PacienteId)+" "+c.Motivo+" "+c.Medico,Filtro) && (EstadoFiltro=="" || c.Estado==EstadoFiltro)).OrderBy(c=>c.Fecha).ThenBy(c=>c.Hora);
    private IEnumerable<OrdenDemo> OrdenesVisibles => Ordenes.Where(o=>(Vista switch {"triaje"=>o.Estado=="Triaje","anamnesis"=>o.Estado is "Consulta" or "Triaje","historial"=>o.Estado=="Finalizada",_=>true}) && Coincide(PacienteNombre(o.PacienteId)+" "+TutorNombre(o.PacienteId)+" "+o.Motivo+" "+o.Id,Filtro) && (EstadoFiltro==""||o.Estado==EstadoFiltro)).OrderBy(o=>o.Prioridad=="Emergencia"?0:o.Prioridad=="Prioritario"?1:2).ThenBy(o=>o.Fecha);
    // Adaptador en memoria para el componente real de la cola clínica.
    private IReadOnlyList<OrdenAtencionResumenDto> ColaDemo => OrdenesVisibles.Select(o => new OrdenAtencionResumenDto
    {
        IdOrden=o.Id, Nhcl=o.PacienteId, Mascota=PacienteNombre(o.PacienteId),
        Propietario=TutorNombre(o.PacienteId), Especie=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Especie??"",
        Especialidad=o.Especialidad, Medico=o.Medico, Enfermero="Auxiliar Demo",
        TriajeMedico=o.TriajeMedico, EsProcedimiento=o.Procedimiento, PuedeAbrirCola=true,
        Fecha=o.Fecha, FechaAsignacion=o.Fecha, FechaLlegada=o.Fecha, FechaRecepcion=o.Fecha,
        RecibidaPor="Recepción Demo", InicioTriaje=o.InicioTriaje,
        FinTriaje=o.Estado=="Consulta"?(o.FinTriaje??o.Fecha):o.FinTriaje, InicioConsulta=o.InicioConsulta,
        ColorTriaje=o.Prioridad=="Emergencia"?"red":o.Prioridad=="Prioritario"?"yellow":"green"
    }).ToList();
    private FichaMedicaCompletaDto? FichaTriajeDemo;
    private FichaMedicaCompletaDto CrearFichaTriaje(OrdenDemo o)=>new()
    {
        MedOrden=o.Id,MedNhcl=o.PacienteId,MedTipoConsulta=o.TipoConsulta,MedMotivo=o.Motivo,
        MedEspecie=Pacientes.FirstOrDefault(p=>p.Id==o.PacienteId)?.Especie??"",
        Esterilizado=o.Esterilizado=="Sí"?"S":"N",Temperamento=o.Temperamento.ToUpperInvariant(),
        Peso=o.Peso,Temperatura=o.Temperatura,FrecuenciaCardiaca=o.Frecuencia,FrecuenciaRespiratoria=o.Respiratoria,
        TiempoLlenadoCapilar=(int)o.Tllc,Deshidratacion=o.Deshidratacion,IndiceCondicionCorporal=o.Icc,Cp=o.Pulso,MedApuntes=o.ObservacionTriaje,
        ColorTriaje=o.Temperamento=="Agresivo"?"imagenes/temperamento/rojo.png":o.Temperamento=="A la defensiva"?"imagenes/temperamento/amarillo.png":"imagenes/temperamento/blanco.png"
    };
    private PacienteHeaderDto PacienteTriaje(OrdenDemo o)
    {
        var p=Pacientes.First(x=>x.Id==o.PacienteId);
        return new(){Nhcl=p.Id,OrdenAtencionId=o.Id,PacienteNombre=p.Nombre,ClienteNombre=p.Tutor,Especie=p.Especie,
          Raza=p.Raza,Sexo=p.Sexo,FechaNacimiento=p.Nacimiento,EdadAnios=Math.Max(0,DateTime.Today.Year-p.Nacimiento.Year),MedicoResponsable=o.Medico};
    }
    private IReadOnlyList<FarmacoStockDto> StockTriajeDemo=>Productos.Select(p=>new FarmacoStockDto{Id=p.Id.ToString(),Number=p.Id.ToString(),DisplayName=p.Nombre,Inventory=p.Stock,Available=p.Stock,UnitPrice=p.Precio,BaseUnitOfMeasureCode="UNIDAD",Location="",ManejaInventario=false}).ToList();
    private bool AplicarInsumoTriajeDemo(string codigo,decimal cantidad)
    {
        if(Seleccionada is not { } o||cantidad<=0||!int.TryParse(codigo,out int id))return false;
        var prod=Productos.FirstOrDefault(x=>x.Id==id);
        if(prod is null)return false;
        var pre=AgregarRegistro("prefactura",o.PacienteId,prod.Nombre,"Triaje",valor:prod.Precio*cantidad,cantidad:cantidad);pre.OrdenId=o.Id;
        Registrar($"Insumo aplicado en triaje {Folio(o.Id)}");
        return true;
    }
    private void GuardarFichaTriajeDemo(FichaMedicaCompletaDto f)
    {
        if(Seleccionada is not { } o)return;
        o.Peso=f.Peso;o.Temperatura=f.Temperatura;o.Frecuencia=(int)f.FrecuenciaCardiaca;o.Respiratoria=(int)f.FrecuenciaRespiratoria;
        o.Tllc=f.TiempoLlenadoCapilar;o.Deshidratacion=f.Deshidratacion;o.Icc=f.IndiceCondicionCorporal;o.Pulso=f.Cp;o.ObservacionTriaje=f.MedApuntes;
        o.Esterilizado=f.Esterilizado=="S"?"Sí":"No";o.Temperamento=System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(f.Temperamento.ToLowerInvariant());
        GuardarAtencion();
    }
    private void AbrirDesdeCola(int id)
    {
        var orden=Ordenes.FirstOrDefault(o=>o.Id==id);
        if(orden is null||!PuedeAccederDemo(DestinoAtencionDemo(orden)))return;
        if(orden.Estado=="Triaje")orden.InicioTriaje??=DateTime.Now;
        else if(orden.Estado=="Consulta")
        {
            if(Ordenes.Any(o=>o.Id!=id&&o.Medico==orden.Medico&&o.Estado=="Consulta"&&o.InicioConsulta.HasValue)){
                Error="Existe una consulta abierta. Guarda la anamnesis o vuelve a dejarla en espera.";
                return;
            }
            orden.InicioConsulta??=DateTime.Now;
        }
        Abrir(orden);
    }
    private void OrdenEnEsperaDemo(int id)
    {
        var orden=Ordenes.FirstOrDefault(o=>o.Id==id);
        if(orden is null)return;
        orden.InicioConsulta=null;
        if(Seleccionada?.Id==id)CerrarAtencion();
        Aviso("Orden en espera.");
    }
    private async Task AnularOrdenDemo(int id)
    {
        var orden=Ordenes.FirstOrDefault(o=>o.Id==id);
        if(orden is null)return;
        var respuesta=await JS.InvokeAsync<System.Text.Json.JsonElement>("Swal.fire",new {title="¿Anular la orden?",text="La orden saldrá de la cola clínica de demostración.",icon="warning",showCancelButton=true,confirmButtonText="Anular",cancelButtonText="Cancelar"});
        if(!respuesta.TryGetProperty("isConfirmed",out var confirmar)||!confirmar.GetBoolean())return;
        orden.Estado="Anulada";
        if(Seleccionada?.Id==id)CerrarAtencion();
        Aviso("Orden anulada.");
    }
    private static bool Coincide(string texto,string filtro) => texto.Contains(filtro.Trim(),StringComparison.CurrentCultureIgnoreCase);
    private static int Siguiente(IEnumerable<int> ids) => ids.DefaultIfEmpty(0).Max()+1;
    private string PacienteNombre(int id) => Pacientes.FirstOrDefault(p=>p.Id==id)?.Nombre ?? "—";
    private string TutorNombre(int id) => Pacientes.FirstOrDefault(p=>p.Id==id)?.Tutor ?? "—";
    private static string Folio(int id) => $"DEMO-{id:000}";
    private static string Moneda(decimal valor) => "$ "+valor.ToString("N2", System.Globalization.CultureInfo.InvariantCulture);
    private List<Registro> Registros(string modulo) => Datos.Registros[modulo];
    private IEnumerable<Registro> RegistrosVisibles(Modulo m) => Registros(m.Id).Where(r=>(FiltroOrdenModulo==0||r.OrdenId==FiltroOrdenModulo)&&Coincide(r.Detalle+" "+r.Responsable+" "+PacienteNombre(r.PacienteId)+" "+TutorNombre(r.PacienteId)+" "+Folio(r.OrdenId)+" "+Folio(r.Id),Filtro) && (EstadoFiltro==""||r.Estado==EstadoFiltro)).OrderByDescending(r=>r.Id);
    private int Pendientes(string id) => Registros(id).Count(r=>r.Estado==Modulos.First(m=>m.Id==id).Inicial);

    protected override void OnInitialized() => Reiniciar(false);
    private void Reiniciar(bool navegar=true)
    {
        Sucursales = new() { ["Matriz Demo"]=CrearSucursal(false) };
        Sucursal="Matriz Demo"; ConfirmarReinicio=false; TutorAbierto=null; FiltroCategoria=FiltroRecordatorio="";
        LineasFactura.Clear(); UsuarioPruebaDemo=null;PermisosRolesDemo.Clear();EditorRolDemo=null;EditorUsuarioOriginalDemo=null;PermisosPorUsuarioDemo.Clear();BorradorPermisosDemo.Clear();ExclusionesUsuarioDemo.Clear();BorradorExclusionesUsuarioDemo.Clear();ExclusionesRolesDemo.Clear();UsuarioPermisosId=1; AccesosOcultosDemo.Clear();
        GruposAbiertos=["Admisión","Consulta e historia"]; SubgruposFacturaDemo.Clear(); SubgruposFacturaDemo.Add("Facturas");
        PersonalizarAccesosDemo=false; LimpiarFiltrosFacturasDemo(); VistaAgendaDemo="semana"; EspecialidadAgendaDemo=MedicoAgenda=""; TodasFechas=false; FechaAgenda=DateTime.Today; CambiarVista("inicio",navegar);
    }
    private static SucursalDemo CrearSucursal(bool segunda)
    {
        var d=new SucursalDemo();
        foreach(var dia in Enum.GetValues<DayOfWeek>().Where(dia=>dia!=DayOfWeek.Sunday))
        {
            d.Turnos.Add(new(ProfesionalDemo,dia,TimeSpan.FromHours(9),TimeSpan.FromHours(17),"Consultorio demo"));
            d.Turnos.Add(new("Administrador Demo",dia,TimeSpan.FromHours(9),TimeSpan.FromHours(17),"Consultorio demo"));
        }
        // Las listas de otros módulos permanecen vacías para mantener los
        // adaptadores existentes sin cargar ningún dato ajeno al plan.
        foreach(var m in Modulos) d.Registros[m.Id]=[];
        d.Pacientes=[
            new(){Id=1,Nombre="Luna",Tutor="Tutor Demo A",Raza="Labrador"},
            new(){Id=2,Nombre="Milo",Tutor="Tutor Demo B",Especie="Felino",Raza="Mestizo",Sexo="Macho"},
            new(){Id=3,Nombre="Nala",Tutor="Tutor Demo C",Raza="Poodle"},
            new(){Id=4,Nombre="Simba",Tutor="Tutor Demo D",Especie="Felino",Sexo="Macho",Raza="Común"}
        ];
        foreach(var p in d.Pacientes){p.Documento=$"DEMO-{p.Id:000}";p.Email=$"tutor{p.Id}@example.invalid";p.Telefono="0990000000";p.Direccion="Dirección de prueba";}
        d.Productos=[new(){Id=1,Nombre="Guantes",Categoria="Insumos",Precio=1.20m},
            new(){Id=2,Nombre="Gasas",Categoria="Insumos",Precio=0.80m},
            new(){Id=3,Nombre="Producto veterinario demo",Categoria="Farmacia",Precio=8.50m}];
        d.Citas=[new(){Id=1,PacienteId=1,Hora=DateTime.Today.AddHours(9),Motivo="Control general",Estado="Recibida"},
            new(){Id=2,PacienteId=2,Hora=DateTime.Today.AddHours(9.5),Motivo="Revisión de rutina",Estado="Recibida"},
            new(){Id=3,PacienteId=3,Hora=DateTime.Today.AddHours(10),Motivo="Control preventivo"}];
        d.Ordenes=[new(){Id=1,PacienteId=1,Motivo="Control general"},
            new(){Id=2,PacienteId=2,Motivo="Revisión de rutina",Estado="Consulta",Peso=4.2m,Temperatura=38.4m,FinTriaje=DateTime.Now.AddMinutes(-20)},
            new(){Id=3,PacienteId=4,Motivo="Consulta de ejemplo",Estado="Finalizada",Evaluacion="Revisión ficticia",Diagnostico="Control de ejemplo"},
            new(){Id=4,PacienteId=1,Motivo="Control preventivo",Estado="Finalizada",Evaluacion="Revisión ficticia",Diagnostico="Control general"}];
        Registro Seed(string id,string detalle,string responsable,int paciente=0,decimal valor=0,decimal cantidad=1)
        {
            var m=Modulos.First(x=>x.Id==id);var l=d.Registros[id];
            var r=new Registro(){Id=l.Count+1,PacienteId=paciente,Detalle=detalle,Responsable=responsable,Estado=m.Inicial,Valor=valor,Cantidad=cantidad};
            l.Add(r);return r;
        }
        Seed("apuntes","Apunte de seguimiento",ProfesionalDemo,1);
        Seed("diagnosticos","Control general","DEMO-01");
        Seed("planes","Plan Gratuito (demo)","Sin vencimiento");
        var recordatorio=Seed("recordatorios","Control preventivo",ProfesionalDemo,1);recordatorio.Categoria="Vacuna";recordatorio.AvisoTutor=true;
        var receta=Seed("recetas","Producto veterinario demo",ProfesionalDemo,2);receta.OrdenId=2;receta.Estado="Emitida";receta.Notas="Indicaciones ficticias de demostración";
        d.Ordenes[1].Detalles.Add(new("Receta",receta.Detalle,1,receta.Notas){RegistroId=receta.Id,ProductoId=3});
        var vacuna=Seed("vacunas","Vacuna de ejemplo",ProfesionalDemo,1);vacuna.Categoria="Vacunación";vacuna.ProximaDemo=DateTime.Today.AddMonths(6);
        Seed("prefactura","Consulta general","Administrador Demo",4,25).OrdenId=3;
        Seed("facturas","Consulta de ejemplo","Administrador Demo",1,25).OrdenId=4;
        // Una factura de ejemplo consume uno de los cinco documentos iniciales.
        d.Extra.DocumentosDisponibles=Math.Max(0,(PlanGratuitoDemo.Documentos??0)-1);
        d.Extra.Libro.Clear();d.Extra.Libro.Add(new(DateTime.Today,"Factura DEMO-001","1.01.03","4.01.01",25));d.Extra.CategoriasBien.Clear();
        Seed("emisor","Veterinaria Demo - sin conexión SRI","Administrador Demo");
        Seed("servicios","Consulta general","Consulta",0,25);Seed("servicios","Procedimiento de ejemplo","Procedimientos",0,10);
        Seed("catalogos","Canino","Especie");Seed("catalogos","Felino","Especie");Seed("catalogos","Otro","Especie");
        foreach(var esp in new[]{"Medicina general","Cirugía","Medicina interna"})Seed("catalogos",esp,"Especialidad");
        foreach(var pet in d.Pacientes)if(!d.Registros["catalogos"].Any(r=>r.Responsable=="Raza"&&r.Detalle==pet.Raza))Seed("catalogos",pet.Raza,"Raza").Notas=pet.Especie;
        foreach(var grupo in d.Productos.Select(p=>p.Categoria).Distinct())Seed("catalogos",grupo,"Bien").Categoria="operativo:grupos-productos";
        foreach(var grupo in d.Registros["servicios"].Select(p=>p.Responsable).Distinct())Seed("catalogos",grupo,"Servicio").Categoria="operativo:grupos-servicios";
        Seed("catalogos","Control","Diagnóstico").Categoria="operativo:grupos-diagnosticos";
        Seed("localidades","Matriz Demo","Medicina general");
        Seed("usuarios","Administrador Demo","Administrador");Seed("usuarios",ProfesionalDemo,"Médico");Seed("roles","Administrador","Predeterminado");Seed("roles","Médico","Predeterminado");
        Seed("auditoria","Inicio de la demostración","Administrador Demo");Seed("perfil","Administrador Demo","Administrador");
        return d;
    }
    private void CambiarVista(string vista,bool navegar=true)
    {
        if(!PuedeAccederDemo(vista))return;
        Vista=vista; CatalogoTipoDemo="";GrupoCatalogoDemo="";EditorCatalogoOriginalDemo=null;EditorProductoOriginalDemo=null;EditorClinicoDemo=null; UsuarioClaveDemo=null;ClaveUsuarioDemo=""; EditorUsuarioOriginalDemo=null; EditorRolDemo=null; RegistroAuditoriaDemo=null; TabClinicoDemo=""; FiltroClinicoDemo=""; FechaHojaDemo=DateTime.Today; IdCirugiaClinicaDemo=0; NhclApuntesDemo=0; VerPrefacturaAnamnesisDemo=false; BuscarDiagnosticoDemo=""; ReiniciarFlujosDemo(); ReiniciarFormularioExtra(); Modal=null; ResumenPaciente=null; Seleccionada=null; Filtro=EstadoFiltro=BuscarMenu=Mensaje=Error=""; Tab=0;
        var grupo=Actual.Grupo; if(grupo!="") GruposAbiertos.Add(grupo); if(grupo=="Facturación") SubgruposFacturaDemo.Add(SubgrupoFactura(vista));
        DesplazarA="demo-vista"; if(navegar)NavegarDemo(vista);
        SincronizarLayoutDemo();
    }
    private bool PermiteRutaMenuDemo(string ruta)
    {
        var id = DemoCatalogoVistas.IdRutaMenu(ruta);
        return id is not null && VistaPermitidaDemo(id) && !Datos.Extra.Ocultos.Contains(id);
    }
    private static string InicialesDemo(string nombre)
    {
        var partes = nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length >= 2
            ? $"{char.ToUpperInvariant(partes[0][0])}{char.ToUpperInvariant(partes[1][0])}"
            : partes.Length == 1 && partes[0].Length > 0
                ? partes[0][..Math.Min(2, partes[0].Length)].ToUpperInvariant()
                : "AD";
    }
    private void SincronizarLayoutDemo()
    {
        var usuarioNombre = UsuarioPruebaDemo?.Detalle ?? "Administrador Demo";
        var usuarioRol = UsuarioPruebaDemo?.Responsable ?? "Administrador";
        var destinos = MenuVisibleDemo
            .Select(m => (m.Nombre, "/demo/" + RutasDemo[m.Id]))
            .ToArray();
        DemoLayout.Actualizar(
            veterinaria: DemoSesion.Cuenta?.Veterinaria ?? "Veterinaria Demo",
            sucursales: Sucursales.Keys.ToArray(),
            sucursal: Sucursal,
            usuarioNombre: usuarioNombre,
            usuarioRol: usuarioRol,
            iniciales: InicialesDemo(usuarioNombre),
            enUsuarioPrueba: UsuarioPruebaDemo is not null,
            venceUtc: DemoSesion.Cuenta?.VenceUtc,
            recordatoriosPendientes: Pendientes("recordatorios"),
            puedeRecordatorios: VistaPermitidaDemo("recordatorios"),
            puedeAgenda: VistaPermitidaDemo("agenda"),
            puedePerfil: VistaPermitidaDemo("perfil"),
            destinosBusqueda: destinos,
            permiteRuta: PermiteRutaMenuDemo,
            onCambiarSucursal: CambiarSucursalNombreAsync,
            onVolverAdmin: () => _ = InvokeAsync(() => { VolverAdministradorDemo(); StateHasChanged(); }),
            onSolicitarReinicio: () => _ = InvokeAsync(() => { ConfirmarReinicio = true; StateHasChanged(); }),
            onSalir: CerrarSesionDemoAsync);
    }
    private Task CambiarSucursalNombreAsync(string s)
    {
        if (Sucursales.ContainsKey(s))
        {
            Sucursal = s;
            TutorAbierto = null;
            LineasFactura.Clear();
            PacienteFactura = PacienteExpediente = Pacientes.FirstOrDefault()?.Id ?? 0;
            CambiarVista(Vista);
            StateHasChanged();
        }
        return Task.CompletedTask;
    }
    private void CambiarSucursal(ChangeEventArgs args) { if(args.Value is string s && Sucursales.ContainsKey(s)){Sucursal=s; TutorAbierto=null; LineasFactura.Clear(); PacienteFactura=PacienteExpediente=Pacientes.FirstOrDefault()?.Id??0; CambiarVista(Vista);} }
    private readonly HashSet<string> SubgruposFacturaDemo = ["Facturas"];
    private void AlternarSubgrupoFacturaDemo(string grupo) { if(!SubgruposFacturaDemo.Remove(grupo)) SubgruposFacturaDemo.Add(grupo); }
    private void AlternarGrupo(string grupo) { if(!GruposAbiertos.Remove(grupo)) GruposAbiertos.Add(grupo); }
    private void AbrirMenu(string vista) { CambiarVista(vista); MenuCerrado=false; }
    private void Aviso(string mensaje) { Mensaje=mensaje; Error=""; }
    private void Registrar(string texto)
    {
        var l=Registros("auditoria"); l.Add(new(){Id=Siguiente(l.Select(r=>r.Id)),Detalle=texto,Responsable="Administrador Demo",Estado="Registrado",Fecha=DateTime.Today});
    }
    private void CerrarModal() { Modal=null; Error=""; }
    private void NuevoPaciente(PacienteDemo? p=null) { if(!PuedeAccederDemo("pacientes"))return; EditPaciente=p is null?new():p with { }; Modal="paciente"; Error=""; }
    private void GuardarPaciente() { if(!PuedeAccederDemo("pacientes"))return; if(string.IsNullOrWhiteSpace(EditPaciente.Nombre)||string.IsNullOrWhiteSpace(EditPaciente.Tutor)){Error="Completa el nombre y el tutor.";return;} var existente=Pacientes.FindIndex(p=>p.Id==EditPaciente.Id); if(existente>=0) Pacientes[existente]=EditPaciente; else {if(Pacientes.Count>=PlanGratuitoDemo.Pacientes.GetValueOrDefault()){Error="El plan Gratuito permite hasta 20 pacientes.";return;}EditPaciente.Id=Siguiente(Pacientes.Select(p=>p.Id));Pacientes.Add(EditPaciente);} if(EditPaciente.InvitarMovil)InvitarTutorDemo(EditPaciente); Registrar("Paciente guardado: "+EditPaciente.Nombre); CerrarModal(); Aviso("Paciente guardado correctamente."); }
    private void NuevaCita(CitaDemo? cita=null) { if(!PuedeAccederDemo("agenda"))return; EditCita=cita is null?new(){PacienteId=Pacientes.FirstOrDefault()?.Id??0,Fecha=FechaAgenda,Medico=MedicoAgenda==""?"Dra. Demo":MedicoAgenda}:cita with { }; Modal="cita"; Error=""; }
    private void GuardarCita() { if(!PuedeAccederDemo("agenda"))return; if(!TieneProfesionalDemo(EditCita.Medico)){Error="Selecciona el veterinario disponible.";return;} if(!Pacientes.Any(p=>p.Id==EditCita.PacienteId)||string.IsNullOrWhiteSpace(EditCita.Motivo)){Error="Selecciona un paciente y registra el motivo.";return;} if(!HorariosCita.Any(h=>h.TimeOfDay==EditCita.Hora.TimeOfDay)){Error="Selecciona un horario disponible para el médico.";return;} if(Citas.Any(c=>c.Id!=EditCita.Id && c.Estado!="Cancelada"&&c.Fecha.Date==EditCita.Fecha.Date&&c.Medico==EditCita.Medico&&c.Hora.ToString("HH:mm")==EditCita.Hora.ToString("HH:mm"))){Error="El médico tiene una cita en ese horario.";return;} var idx=Citas.FindIndex(c=>c.Id==EditCita.Id);if(idx>=0) Citas[idx]=EditCita;else{EditCita.Id=Siguiente(Citas.Select(c=>c.Id));Citas.Add(EditCita);} FechaAgenda=EditCita.Fecha;Registrar("Cita guardada");CerrarModal();Aviso("Cita agendada correctamente."); }
    private void Recibir(CitaDemo c)
    {
        if(c.Estado is "Recibida" or "Cancelada" || !PuedeAccederDemo("ordenes"))return;
        CambiarVista("ordenes");
        EditOrden=new(){PacienteId=c.PacienteId,Motivo=c.Motivo,Medico=c.Medico,TipoConsulta=c.TipoConsulta,Modalidad=c.Modalidad,Especialidad=c.Especialidad,CitaOrigenId=c.Id};
        BusquedaRecepcionDemo="";Modal="orden";
    }
    private void CancelarCita(CitaDemo c){if(c.Estado=="Recibida")return;c.Estado="Cancelada";Registrar("Cita cancelada");Aviso("Cita cancelada.");}
    private void NuevaOrden(int paciente=0) { if(!PuedeAccederDemo("ordenes"))return; if(Vista!="ordenes")CambiarVista("ordenes"); EditOrden=new(){PacienteId=paciente,Medico=""};BusquedaRecepcionDemo="";Modal="orden";Error=""; }
    private void GuardarOrden()
    {
        if(!PuedeAccederDemo("ordenes"))return;
        if(!Pacientes.Any(p=>p.Id==EditOrden.PacienteId)){Error="Seleccione primero un paciente (NHCL) de la lista.";return;}
        if(!EditOrden.Procedimiento&&string.IsNullOrWhiteSpace(EditOrden.Medico)){Error="Seleccione el médico tratante.";return;}
        if(EditOrden.ControlRevision){EditOrden.TipoConsulta="Control / Revisión";EditOrden.TriajeMedico=true;}
        if(EditOrden.Procedimiento){EditOrden.TipoConsulta="Procedimiento";if(string.IsNullOrWhiteSpace(EditOrden.Medico))EditOrden.Medico="Administrador Demo";}
        if(!TieneProfesionalDemo(EditOrden.Medico)){Error="Selecciona el veterinario disponible.";return;} EditOrden.Estado=EditOrden.TriajeMedico||EditOrden.Procedimiento?"Triaje":"Consulta";
        if(EditOrden.Estado=="Consulta")EditOrden.FinTriaje=DateTime.Now;
        if(string.IsNullOrWhiteSpace(EditOrden.Motivo))EditOrden.Motivo=EditOrden.TipoConsulta;
        var cita=Citas.FirstOrDefault(c=>c.Id==EditOrden.CitaOrigenId);
        if(cita is not null){if(cita.Estado is "Recibida" or "Cancelada"){Error="La cita ya no está disponible.";return;}cita.Estado="Recibida";}
        EditOrden.Id=Siguiente(Ordenes.Select(o=>o.Id));Ordenes.Add(EditOrden);Registrar("Orden creada "+Folio(EditOrden.Id));CerrarModal();Aviso("Orden registrada y enviada a sala de espera.");
    }
    private void Abrir(OrdenDemo o) { var destino=DestinoAtencionDemo(o);if(!PuedeAccederDemo(destino))return;if(Vista!=destino) CambiarVista(destino,false); if(o.Estado=="Triaje")o.InicioTriaje??=DateTime.Now; else if(o.Estado=="Consulta")o.InicioConsulta??=DateTime.Now;Seleccionada=o;FichaTriajeDemo=o.Estado=="Triaje"?CrearFichaTriaje(o):null;Tab=0;ProductoVacunaDemo=ObservacionVacunaDemo="";FechaVacunaDemo=DateTime.Today;ProximaVacunaDemo=DateTime.Today.AddYears(1);NombreDetalle=NotasDetalle=MedicamentoDemo=PosologiaDemo=ServicioDemo=ObservacionServicioDemo=InsumoDemo=ViaDemo="";CantidadDetalle=CantidadRecetaDemo=CantidadInsumoDemo=1;TipoDetalle="Receta";Mensaje=Error="";DesplazarA="atencion-demo-abierta"; NavegarDemo(Vista,o.Id); }
    private void AbrirPacienteModulo(string vista,int paciente){if(!PuedeAccederDemo(vista))return;CambiarVista(vista,false);if(vista=="apuntes")NhclApuntesDemo=paciente;else if(vista=="expediente")PacienteExpediente=paciente;else Filtro=PacienteNombre(paciente);NavegarDemo(vista,vista is ("apuntes" or "expediente")?paciente:null);}
    private void CerrarAtencion(){Seleccionada=null;DesplazarA="listado-demo";NavegarDemo(Vista);}
    private void GuardarAtencion()
    {
        if(Seleccionada is not { } o||o.Estado=="Finalizada"||!PuedeAccederDemo(Vista))return;
        if(o.Estado=="Triaje")
        {
            o.FinTriaje=DateTime.Now;
            if(o.Procedimiento){o.Estado="Finalizada";var p=AgregarRegistro("prefactura",o.PacienteId,"Procedimiento "+Folio(o.Id),"Caja Demo",Registros("servicios").FirstOrDefault(s=>s.Responsable=="Procedimientos")?.Valor??0);p.OrdenId=o.Id;Aviso("Procedimiento finalizado.");}
            else{o.Estado="Consulta";Aviso("Triaje finalizado. La orden pasó a anamnesis.");}
        }
        else
        {
            if(string.IsNullOrWhiteSpace(o.Motivo)||string.IsNullOrWhiteSpace(o.TipoConsulta)){Error="Completa el motivo y tipo de consulta.";Tab=1;return;}
            if(o.DiagnosticosRegistrados.Count==0){Error="Agrega al menos un diagnóstico antes de finalizar.";Tab=2;return;}
            if(o.ProximoControl is DateTime fecha&&fecha.Date<DateTime.Today){Error="La fecha de próximo control no puede ser anterior a hoy.";Tab=1;return;}
            if(o.Peso<0||o.Temperatura<0||o.Frecuencia<0||o.Respiratoria<0||o.Tllc<0||o.Deshidratacion<0){Error="Las constantes no pueden ser negativas.";Tab=0;return;}
            if(!ConfirmarAplicadosFlujoDemo(o)){Tab=2;return;}
            o.Diagnostico=string.Join("; ",o.DiagnosticosRegistrados.Select(d=>d.Observacion));o.FinConsulta=DateTime.Now;o.Estado="Finalizada";
            var consulta=Registros("servicios").FirstOrDefault(s=>s.Detalle==o.TipoConsulta&&s.Estado=="Activo")??Registros("servicios").FirstOrDefault(s=>s.Responsable=="Consulta"&&s.Estado=="Activo");
            if(consulta is not null&&!o.ControlRevision){var cargo=AgregarRegistro("prefactura",o.PacienteId,consulta.Detalle,o.Medico,consulta.Valor);cargo.OrdenId=o.Id;cargo.Categoria="Consulta";}
            if(VistaPermitidaDemo("hospital")&&o.RequiereHospitalizacion){var ingreso=AgregarRegistro("hospital",o.PacienteId,"Ingreso desde anamnesis",o.Medico);ingreso.OrdenId=o.Id;ingreso.Estado="Pendiente ingreso";}
            if(VistaPermitidaDemo("cirugias")&&o.RequiereCirugia){var cirugia=AgregarRegistro("cirugias",o.PacienteId,"Cirugía solicitada",o.Medico);cirugia.OrdenId=o.Id;cirugia.Estado="Pendiente programación";}
            if(o.ProximoControl is DateTime control)AgregarRegistro("recordatorios",o.PacienteId,"Próximo control",o.Medico).Fecha=control;
            Aviso("Anamnesis guardada. La orden se cerró y los consumos confirmados pasaron a pre-facturación.");
        }
        Registrar("Atención guardada "+Folio(o.Id));CerrarAtencion();
    }
    private Registro AgregarRegistro(string id,int paciente,string detalle,string responsable,decimal valor=0,decimal cantidad=1){var l=Registros(id);var r=new Registro(){Id=Siguiente(l.Select(r=>r.Id)),PacienteId=paciente,Detalle=detalle,Responsable=responsable,Estado=Modulos.First(m=>m.Id==id).Inicial,Valor=valor,Cantidad=cantidad};l.Add(r);return r;}
    private void NuevoRegistro(Modulo m,Registro? r=null){if(!PuedeAccederDemo(m.Id))return;EditRegistro=r is null?new(){PacienteId=m.Paciente?(PacienteOrdenModulo>0?PacienteOrdenModulo:Pacientes.FirstOrDefault()?.Id??0):0,OrdenId=FiltroOrdenModulo,Estado=m.Inicial,Categoria=m.Id is "laboratorio" or "resultados"?"Laboratorio":"Control"}:r with { };Modal="registro";Error="";}
    private void GuardarRegistro(){var m=ModuloActual;if(m is null||m.SoloLectura||!VistaPermitidaDemo(m.Id))return;if(m.Id=="usuarios"&&EditRegistro.Responsable is not ("Administrador" or "Médico")){Error="Selecciona un perfil del plan.";return;}if(m.Id=="usuarios"&&EditRegistro.Responsable.Equals("Médico",StringComparison.OrdinalIgnoreCase)&&EditRegistro.Estado=="Activo"&&Registros("usuarios").Count(r=>r.Id!=EditRegistro.Id&&r.Estado=="Activo"&&r.Responsable.Equals("Médico",StringComparison.OrdinalIgnoreCase))>=PlanGratuitoDemo.Veterinarios){Error="El plan Gratuito incluye un veterinario.";return;}if(string.IsNullOrWhiteSpace(EditRegistro.Detalle)|| (m.Paciente&&!Pacientes.Any(p=>p.Id==EditRegistro.PacienteId)) || EditRegistro.Valor<0 || EditRegistro.Cantidad<1){Error="Completa los datos requeridos.";return;}var l=Registros(m.Id);var idx=l.FindIndex(r=>r.Id==EditRegistro.Id);if(idx>=0)l[idx]=EditRegistro;else{EditRegistro.Id=Siguiente(l.Select(r=>r.Id));l.Add(EditRegistro);}Registrar(m.NombreRegistro+" guardado");CerrarModal();Aviso("Registro guardado correctamente.");}
    private void EjecutarAccion(Modulo m,Registro r) {
        if(!VistaPermitidaDemo(m.Id)||r.Estado!=m.Inicial || m.Accion=="")return; if(m.Id=="pausa" && !(r.Verificado1 && r.Verificado2 && r.Verificado3)){Error="Abre la lista y confirma todas las verificaciones.";return;}
        if(m.Id=="cirugias"){IniciarCirugiaFlujoDemo(r);return;} if(m.Id=="farmacia"){DespacharFlujoDemo(r);return;} if(m.Id=="facturas"){AbrirCobroFacturaDemo(r);return;} if(m.Id=="prefactura"){AbrirFacturaOrdenDemo(r.OrdenId,r.PacienteId);return;} if(m.Id=="resultados"){AbrirResultadoFlujoDemo(r);return;} if(m.Id=="laboratorio"){if(!VistaPermitidaDemo("resultados"))return;var informe=Registros("resultados").FirstOrDefault(x=>x.OrigenId==r.Id);if(informe is not null){CambiarVista("resultados");AbrirResultadoFlujoDemo(informe);}else{Error="Este servicio no requiere informe diagnóstico.";}return;} if(m.Id is "compras" or "movimientos") {
            var p=Productos.FirstOrDefault(p=>string.Equals(p.Nombre,r.Detalle,StringComparison.OrdinalIgnoreCase));
            if(p is null){Error="Selecciona un producto registrado en inventario (edita el registro).";return;}
            decimal cambio=m.Id=="farmacia"|| (m.Id=="movimientos" && r.Responsable.Equals("Salida",StringComparison.OrdinalIgnoreCase))?-r.Cantidad:r.Cantidad;
            if(m.Id=="movimientos" && !r.Responsable.Equals("Salida",StringComparison.OrdinalIgnoreCase)&&!r.Responsable.Equals("Entrada",StringComparison.OrdinalIgnoreCase)){Error="El tipo debe ser Entrada o Salida.";return;}
            if(p.Stock+cambio<0){Error="Existencias insuficientes.";return;}p.Stock+=cambio;
            if(m.Id!="movimientos"){var mov=AgregarRegistro("movimientos",0,p.Nombre,cambio<0?"Salida":"Entrada",cantidad:r.Cantidad);mov.Estado="Aplicado";}
        }
        if(m.Id=="vacunas")AgregarRegistro("recordatorios",r.PacienteId,"Refuerzo: "+r.Detalle,r.Responsable).Fecha=DateTime.Today.AddDays(30);
        if(m.Id=="asientos"){ContabilizarExtra(r);return;}

        if(m.Id=="protocolo"){var rec=AgregarRegistro("recuperacion",r.PacienteId,"Recuperación: "+r.Detalle,r.Responsable);rec.OrdenId=r.OrdenId;rec.OrigenId=r.OrigenId;}
        r.Estado=m.Final;Registrar(m.Accion+" "+Folio(r.Id));Aviso(m.Accion+" completado en la demostración.");
    }
    private void NuevoProducto(Producto? p=null){EditProducto=p is null?new():new(){Id=p.Id,Nombre=p.Nombre,Categoria=p.Categoria,Stock=p.Stock,Precio=p.Precio,Codigo=p.Codigo,Subcategoria=p.Subcategoria,Presentacion=p.Presentacion,Estado=p.Estado};Modal="producto";Error="";}
    private void GuardarProducto(){EditProducto.Stock=0;if(string.IsNullOrWhiteSpace(EditProducto.Nombre)||EditProducto.Stock<0||EditProducto.Precio<0){Error="Revisa los datos del producto.";return;}if(Productos.Any(p=>p.Id!=EditProducto.Id&&p.Nombre.Equals(EditProducto.Nombre,StringComparison.OrdinalIgnoreCase))){Error="El producto ya existe.";return;}var idx=Productos.FindIndex(p=>p.Id==EditProducto.Id);if(idx>=0)Productos[idx]=EditProducto;else{EditProducto.Id=Siguiente(Productos.Select(p=>p.Id));Productos.Add(EditProducto);}Registrar("Producto guardado");CerrarModal();Aviso("Producto actualizado.");}
    private IEnumerable<DateTime> HorariosCita => HorariosProgramadosDemo(EditCita);
    private void ConfirmarCita(CitaDemo c){ if(c.Estado!="Agendada")return;c.Estado="Confirmada";Registrar("Cita confirmada "+Folio(c.Id));Aviso("Cita confirmada."); }
    private void VerResumen(PacienteDemo p){ResumenPaciente=p;TabResumen=0;Modal="resumen";Error="";}
    private void AgregarRecetaDemo(OrdenDemo o)=>RegistrarRecetaFlujoDemo(o);
    private void AgregarServicioDemo(OrdenDemo o)=>RegistrarServicioFlujoDemo(o);
    private void AgregarInsumoConsultaDemo(OrdenDemo o)=>RegistrarAplicadoFlujoDemo(o);
    private void AgregarDetalle(OrdenDemo o){if(string.IsNullOrWhiteSpace(NombreDetalle)||CantidadDetalle<1){Error="Selecciona el producto o registra el examen.";return;}o.Detalles.Add(new(TipoDetalle,NombreDetalle,CantidadDetalle,NotasDetalle));NombreDetalle=NotasDetalle="";CantidadDetalle=1;Error="";}
    private async Task DesplazarAsync(){var id=DesplazarA;DesplazarA=null;if(id is null)return;try { await JS.InvokeVoidAsync("hosvetIrAAtencion",id); } catch(JSDisconnectedException){} catch(JSException){} }
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if(firstRender){_permisosRenderizados=DemoSesion.Cuenta?.VistasPermitidas.ToHashSet(StringComparer.OrdinalIgnoreCase);_venceRenderizado=DemoSesion.Cuenta?.VenceUtc;_=VigilarPermisosDemoAsync(_vidaDemo.Token);}
        await DesplazarAsync();
    }
    private readonly CancellationTokenSource _vidaDemo=new();
    private HashSet<string>? _permisosRenderizados;
    private DateTimeOffset? _venceRenderizado;
    private async Task VigilarPermisosDemoAsync(CancellationToken token)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(8));
        try
        {
            while(await timer.WaitForNextTickAsync(token))
                await InvokeAsync(async()=>
                {
                    if(token.IsCancellationRequested)return;
                    var anterior=_permisosRenderizados;
                    var vence=_venceRenderizado;
                    if(!await DemoSesion.RestaurarAsync())
                    {
                        if(!token.IsCancellationRequested)NavegacionDemo.NavigateTo("/demo-finalizada",replace:true);
                        return;
                    }
                    if(token.IsCancellationRequested)return;
                    var actuales=DemoSesion.Cuenta!.VistasPermitidas;
                    if(!VistaPermitidaDemo(Vista)||anterior is null||!anterior.SetEquals(actuales)||vence!=DemoSesion.Cuenta.VenceUtc)
                    {
                        _permisosRenderizados=actuales.ToHashSet(StringComparer.OrdinalIgnoreCase);_venceRenderizado=DemoSesion.Cuenta.VenceUtc;
                        if(!VistaPermitidaDemo(Vista))
                        {
                            CambiarVista("inicio",false);
                            Error="Tu administrador retiró el acceso a esta vista.";
                            NavegacionDemo.NavigateTo("/demo/dashboard",replace:true);
                        }
                        else
                        {
                            // Close secondary forms as they may belong to a recently removed view.
                            Modal=null;ResumenPaciente=null;VerPrefacturaAnamnesisDemo=false;EditorUsuarioOriginalDemo=null;UsuarioClaveDemo=null;ClaveUsuarioDemo="";EditorRolDemo=null;RegistroAuditoriaDemo=null;EditorProductoOriginalDemo=null;EditorCatalogoOriginalDemo=null;EditorClinicoDemo=null;
                            ReiniciarFlujosDemo();
                            Aviso("Se actualizaron los permisos de tu cuenta demo.");
                        }
                    }
                    StateHasChanged();
                    SincronizarLayoutDemo();
                });
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { }
        catch(ObjectDisposedException) { }
        catch(InvalidOperationException) when(token.IsCancellationRequested) { }
    }
    public void Dispose(){DemoLayout.Reset();_vidaDemo.Cancel();_vidaDemo.Dispose();}
    private string DestinoAtencionDemo(OrdenDemo o)=>o.Estado=="Finalizada"?"historial":o.Estado=="Triaje"&&Vista=="triaje"?"triaje":"anamnesis";
}
