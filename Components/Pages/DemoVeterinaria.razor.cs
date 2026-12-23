using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Components.Pages;

// La demo no usa servicios de producción, credenciales, archivos ni base de datos.
// Cada instancia mantiene sus propios registros de ejemplo.
public partial class DemoVeterinaria
{
    private record Destino(string Id, string Nombre, string Icono, string Grupo, string Seccion);
    private static readonly Destino[] Menu = [
        new("inicio","Dashboard","bi-grid","", "General"),
        new("planes","Planes y suscripciones","bi-credit-card","", "General"),
        new("pacientes","Clientes, tutores y mascotas","bi-people","Admisión","Gestión"),
        new("ordenes","Recepción de órdenes","bi-clipboard2-plus","Admisión","Gestión"),
        new("agenda","Agenda de citas","bi-calendar-week","Admisión","Gestión"),
        new("triaje","Triaje de ingreso","bi-heart-pulse","Auxiliares","Gestión"),
        new("seguimiento","Seguimiento clínico","bi-activity","","Gestión"),
        new("recordatorios","Recordatorios","bi-bell","","Gestión"),
        new("anamnesis","Anamnesis","bi-journal-medical","Consulta e historia","Atención clínica"),
        new("apuntes","Apuntes a historias","bi-journal-text","Consulta e historia","Atención clínica"),
        new("historial","Historial de órdenes","bi-clock-history","Consulta e historia","Atención clínica"),
        new("recetas","Recetario médico","bi-prescription2","Consulta e historia","Atención clínica"),
        new("expediente","Expediente / Lotes fichas","bi-folder","Consulta e historia","Atención clínica"),
        new("vacunas","Vacunas y desparasitación","bi-shield-plus","Consulta e historia","Atención clínica"),
        new("hospital","Bandeja de órdenes","bi-hospital","Hospitalización 24h","Atención clínica"),
        new("signos","Signos y balance hídrico","bi-activity","Hospitalización 24h","Atención clínica"),
        new("monitoreo","Ficha de hospitalización y monitoreo","bi-clipboard2-pulse","Hospitalización 24h","Atención clínica"),
        new("evoluciones","Evolución médica","bi-activity","Hospitalización 24h","Atención clínica"),
        new("transfusion","Transfusiones sanguíneas","bi-droplet","Hospitalización 24h","Atención clínica"),
        new("epicrisis","Epicrisis","bi-file-medical","Hospitalización 24h","Atención clínica"),
        new("documentos","Consentimientos y alta","bi-file-earmark-text","Hospitalización 24h","Atención clínica"),
        new("cirugias","Programación clínica","bi-calendar2-check","","Atención clínica"),
        new("pausa","Pausa de seguridad","bi-check2-square","Quirófano y anestesia","Atención clínica"),
        new("anestesia","Monitorización de anestesia","bi-heart-pulse","Quirófano y anestesia","Atención clínica"),
        new("protocolo","Protocolo quirúrgico","bi-clipboard2-check","Quirófano y anestesia","Atención clínica"),
        new("recuperacion","Sala de recuperación","bi-hospital","Quirófano y anestesia","Atención clínica"),
        new("farmacia","Farmacia y despacho","bi-capsule","","Atención clínica"),
        new("laboratorio","Órdenes de diagnóstico","bi-eyedropper","Laboratorio e imagen","Atención clínica"),
        new("resultados","Bandeja de resultados","bi-file-earmark-medical","Laboratorio e imagen","Atención clínica"),
        new("prefactura","Pre-facturación veterinaria","bi-receipt","Facturación","Administración"),
        new("nuevafactura","Nueva Factura","bi-receipt","Facturación","Administración"),
        new("facturas","Mis facturas","bi-receipt-cutoff","Facturación","Administración"),
        new("caja","Arqueo de caja","bi-wallet2","Facturación","Administración"),
        new("firma","Firma","bi-pen","Facturación","Administración"),
        new("emisor","Emisor","bi-pen","Facturación","Administración"),
        new("proveedores","Proveedores","bi-truck","Compras","Administración"),
        new("compras","Órdenes de compra","bi-cart","Compras","Administración"),
        new("cartera","Cuentas Por Cobrar","bi-cash-stack","Cartera","Administración"),
        new("asientos","Asientos contables","bi-journal-bookmark","Contabilidad","Administración"),
        new("inventario","Inventarios / Kardex","bi-box-seam","Inventarios","Administración"),
        new("bodegas","Bodegas","bi-house-door","Inventarios","Administración"),
        new("movimientos","Operaciones de inventario","bi-arrow-left-right","Inventarios","Administración"),
        new("reportes","Reportes clínicos","bi-bar-chart","","Administración"),
        new("diagnosticos","Diagnósticos","bi-list-check","Configuración clínica","Sistema"),
        new("productos","Productos de la veterinaria","bi-box","Configuración clínica","Sistema"),
        new("servicios","Servicios de la veterinaria","bi-list-check","Configuración clínica","Sistema"),
        new("catalogos","Catálogos clínicos","bi-list-ul","Configuración clínica","Sistema"),
        new("localidades","Localidades y especialidades","bi-geo-alt","Configuración clínica","Sistema"),
        new("consultorios","Pisos y consultorios","bi-door-open","Organización","Sistema"),
        new("salas","Salas de quirófano","bi-hospital","Organización","Sistema"),
        new("jaulas","Jaulas","bi-grid-3x3","Organización","Sistema"),
        new("usuarios","Usuarios","bi-person-gear","Seguridad","Sistema"),
        new("roles","Roles","bi-shield-check","Seguridad","Sistema"),
        new("permisos","Asignar permisos","bi-shield-lock","Seguridad","Sistema"),
        new("auditoria","Bitácora de auditoría","bi-clock-history","Seguridad","Sistema"),
        new("movil","Usuarios E-ForPets","bi-phone","","Sistema"),
        new("perfil","Mi perfil","bi-person-circle","","Sistema"),
        new("guia","Guía de Remisión","bi-truck","Facturación","Administración"),
        new("liquidacion","Liquidación de Compra","bi-file-earmark-plus","Facturación","Administración"),
        new("notacredito","Nota de Crédito","bi-file-earmark-minus","Facturación","Administración"),
        new("notadebito","Nota de Débito","bi-file-earmark-plus","Facturación","Administración"),
        new("notascredito","Mis Notas de Crédito","bi-folder2-open","Facturación","Administración"),
        new("retenciones","Mis Retenciones","bi-folder2-open","Facturación","Administración"),
        new("guias","Mis Guías de Remisión","bi-folder2-open","Facturación","Administración"),
        new("liquidaciones","Mis Liquidaciones Compras","bi-folder2-open","Facturación","Administración"),
        new("notasdebito","Mis Notas de Débito","bi-folder2-open","Facturación","Administración"),
        new("retencion","Retención de compra","bi-receipt","Facturación","Administración"),
        new("secuencias","Cajas y secuencias","bi-gear","Facturación","Administración"),
        new("recargas","Recargar documentos","bi-credit-card","Facturación","Administración"),
        new("registrarcompra","Registrar la compra","bi-receipt","Compras","Administración"),
        new("recepciones","Recepción de compra","bi-box-arrow-in-down","Compras","Administración"),
        new("miscompras","Mis compras","bi-folder2-open","Compras","Administración"),
        new("descargarsri","Descargar compras SRI","bi-cloud-download","Compras","Administración"),
        new("pagar","Cuentas Por Pagar","bi-wallet2","Cartera","Administración"),
        new("registrarpago","Registrar pago","bi-cash-stack","Cartera","Administración"),
        new("estadoproveedor","Estado de cuenta proveedores","bi-list-columns","Cartera","Administración"),
        new("terceros","Clientes / Terceros","bi-people","Cartera","Administración"),
        new("asignarstock","Asignar stock a productos","bi-box-seam","Inventarios","Administración"),
        new("reportesinventario","Reportes de inventario","bi-bar-chart","Inventarios","Administración"),
        new("fiscalizacion","Productos sujetos a fiscalización","bi-clipboard-check","Inventarios","Administración"),
        new("plancuentas","Plan de cuentas","bi-journal-bookmark","Contabilidad","Administración"),
        new("configasientos","Configuración de asientos","bi-gear","Contabilidad","Administración"),
        new("asientospendientes","Asientos pendientes","bi-clock-history","Contabilidad","Administración"),
        new("diario","Libro diario","bi-journal","Contabilidad","Administración"),
        new("mayor","Libro mayor","bi-journal-text","Contabilidad","Administración"),
        new("balancecomprobacion","Balance de comprobación","bi-table","Contabilidad","Administración"),
        new("balancegeneral","Balance general","bi-bar-chart","Contabilidad","Administración"),
        new("estadoresultados","Estado de resultados","bi-bar-chart-line","Contabilidad","Administración"),
        new("flujoefectivo","Flujo de efectivo","bi-cash-stack","Contabilidad","Administración"),
        new("bancos","Bancos y conciliación","bi-bank","Contabilidad","Administración"),
        new("anticipos","Anticipos","bi-cash-coin","Contabilidad","Administración"),
        new("menus","Organización de menús","bi-list-nested","Configuración clínica","Sistema"),
        new("configcontable","Configuración contable","bi-gear","Seguridad","Sistema"),
        new("tiempos","Reportes internos","bi-stopwatch","Seguridad","Sistema"),
        new("infusiones","Calculadora de infusiones","bi-calculator","Hospitalización 24h","Atención clínica"),
        new("activosregistro","Registro de activos","bi-journal-text","Activos fijos","Administración"),
        new("activoscategorias","Categorías de activos","bi-journal-text","Activos fijos","Administración"),
        new("activosmovimientos","Movimientos de activos","bi-journal-text","Activos fijos","Administración"),
        new("activosdepreciacion","Depreciación mensual","bi-journal-text","Activos fijos","Administración"),
        new("activosreportes","Reportes de activos","bi-journal-text","Activos fijos","Administración"),
        new("intangiblesregistro","Registro de intangibles","bi-journal-text","Intangibles","Administración"),
        new("intangiblescategorias","Categorías de intangibles","bi-journal-text","Intangibles","Administración"),
        new("intangiblesmovimientos","Movimientos de intangibles","bi-journal-text","Intangibles","Administración"),
        new("intangiblesamortizacion","Amortización mensual","bi-journal-text","Intangibles","Administración"),
        new("intangiblesreportes","Reportes de intangibles","bi-journal-text","Intangibles","Administración"),
        new("nominaempleados","Empleados y contratos","bi-journal-text","Nómina","Administración"),
        new("nominarubros","Rubros y anticipos","bi-journal-text","Nómina","Administración"),
        new("nominaroles","Roles de pago","bi-journal-text","Nómina","Administración")
    ];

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
    private record Registro { public int Id; public int PacienteId; public string Detalle = ""; public string Responsable = ""; public DateTime Fecha = DateTime.Today; public string Estado = ""; public decimal Valor; public decimal Cobrado; public int OrigenId; public decimal Cantidad = 1; public string Notas = ""; public int OrdenId; public string Categoria = "Control"; public string Prioridad = "Normal"; public bool AvisoTutor; public decimal Temperatura; public int Fc; public int Fr; public decimal Medicion; public bool Verificado1; public bool Verificado2; public bool Verificado3; }
    private record DetalleClinico(string Tipo, string Nombre, int Cantidad, string Notas) { public int RegistroId; public int ProductoId; public bool Confirmado; }
    private class Producto { public int Id; public string Nombre = ""; public string Categoria = ""; public decimal Stock; public decimal Precio; }
    private class SucursalDemo {
        public List<PacienteDemo> Pacientes = [];
        public List<CitaDemo> Citas = [];
        public List<OrdenDemo> Ordenes = [];
        public List<Producto> Productos = [];
        public Dictionary<string,List<Registro>> Registros = []; public DatosDemoExtra Extra = new(); public List<TurnoDemo> Turnos=[]; public List<BloqueoDemo> Bloqueos=[]; public Dictionary<string,HojaClinicaDemo> Hojas=[];
    }

    private Dictionary<string,SucursalDemo> Sucursales = [];
    private string Sucursal = "Matriz Quito";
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
    private int Tab; private PacienteDemo? ResumenPaciente; private int TabResumen; private string MedicoAgenda = ""; private DateTime FechaAgenda = DateTime.Today; private bool TodasFechas; private string TipoDetalle = "Receta", NombreDetalle = "", NotasDetalle = ""; private int CantidadDetalle = 1; private string MedicamentoDemo = "", PosologiaDemo = "", ServicioDemo = "", CategoriaServicioDemo = "Laboratorio", PrioridadServicioDemo = "Rutina", ObservacionServicioDemo = "", InsumoDemo = "", ViaDemo = ""; private int CantidadRecetaDemo = 1, CantidadInsumoDemo = 1;
    private static readonly string[] TiposConsulta = ["Consulta general","Control","Vacunación","Urgencia","Procedimiento"];
    private static readonly string[] Especialidades = ["Medicina general","Cirugía","Medicina interna"];
    private static readonly string[] Pestanas = ["1. Examen físico, constantes y temperamento","2. Evaluación clínica y plan","3. Diagnósticos y prescripción","4. Antecedentes y carnet vacunas"];
    private string FiltroRecordatorio="", FiltroCategoria="", PlanDemo="Clínica";
    private bool CoincideRecordatorio(Registro r,string filtro) => filtro switch {"Hoy"=>r.Estado!="Completado"&&r.Fecha.Date==DateTime.Today,"Próximos"=>r.Estado!="Completado"&&r.Fecha.Date>DateTime.Today,"Vencidos"=>r.Estado!="Completado"&&r.Fecha.Date<DateTime.Today,"Completados"=>r.Estado=="Completado",_=>true};
    private void SeleccionarPlan(string nombre){PlanDemo=nombre;Aviso("Plan seleccionado en la demostración. No se realizará ningún cobro.");}
    private int PacienteExpediente=1, PacienteFactura=1;
    private int ProductoFactura=1, CantidadFactura=1;
    private List<(int ProductoId,int Cantidad)> LineasFactura=[];
    private HashSet<string> PermisosDemo=["pacientes","agenda","anamnesis"];
    private string UsuarioPermisos="Dra. Demo";
    private void AgregarLineaFactura(){if(CantidadFactura<1||!Productos.Any(p=>p.Id==ProductoFactura))return;LineasFactura.Add((ProductoFactura,CantidadFactura));}
    private decimal TotalFactura=>CargosFacturaDemo.Sum(r=>r.Valor)+LineasFactura.Sum(l=>(Productos.FirstOrDefault(p=>p.Id==l.ProductoId)?.Precio??0)*l.Cantidad);
    private void EmitirFacturaDemo()=>EmitirFacturaFlujoDemo();
    private void CambiarPermiso(string id,bool valor){if(valor)PermisosDemo.Add(id);else PermisosDemo.Remove(id);}
    [Parameter] public string? RutaDemo {get;set;}
    private static readonly Dictionary<string,string> RutasDemo = new()
    {
        ["inicio"]="dashboard",["planes"]="suscripciones",["pacientes"]="admision/clientes-pacientes",["ordenes"]="admision/ordenes",["agenda"]="admision/citas",["triaje"]="admision/triaje",["seguimiento"]="seguimiento/clinico",["recordatorios"]="gestion/recordatorios",
        ["anamnesis"]="consulta/fichamedica",["historial"]="consulta/fichamedica/historial",["apuntes"]="consulta/historial/apuntes",["recetas"]="consulta/recetario",["expediente"]="consulta/imprimir-fichas",["vacunas"]="consulta/carnet",
        ["hospital"]="kardex/ordenes",["signos"]="kardex/signos",["monitoreo"]="hospitalizacion/ficha-actualizada",["evoluciones"]="consulta/evoluciones",["transfusion"]="hospitalizacion/fichas-complementarias",["epicrisis"]="hospitalizacion/epicrisis",["documentos"]="consulta/autorizaciones",
        ["cirugias"]="programacion/clinica",["pausa"]="quirofano/pausa-seguridad",["anestesia"]="quirofano/monitorizacion-anestesia",["protocolo"]="quirofano/protocolo",["recuperacion"]="quirofano/recuperacion",["farmacia"]="farmacia",["laboratorio"]="diagnostico/laboratorio",["resultados"]="diagnostico/bandeja",
        ["prefactura"]="facturacion/proformas",["nuevafactura"]="facturacion/nueva",["facturas"]="facturas",["caja"]="contabilidad/arqueo-caja",["emisor"]="facturacion/configuracion/emisor",["firma"]="facturacion/configuracion/firma",
        ["proveedores"]="contabilidad/proveedores",["compras"]="contabilidad/compras/ordenes",["cartera"]="contabilidad/cuentas-por-cobrar",["asientos"]="contabilidad/libros/asientos",["inventario"]="contabilidad/inventarios",["bodegas"]="contabilidad/inventarios/bodegas",["movimientos"]="contabilidad/inventarios/operaciones",["reportes"]="reportes/clinicos",["productos"]="administracion/productos",["servicios"]="administracion/servicios",["diagnosticos"]="administracion/diagnosticos",["catalogos"]="administracion/catalogos",["localidades"]="administracion/localidades",["consultorios"]="programacion/consultorios",["salas"]="programacion/salas-quirofano",["jaulas"]="programacion/jaulas",["usuarios"]="administracion/usuarios",["roles"]="administracion/roles",["permisos"]="administracion/roles-permisos",["auditoria"]="administracion/bitacora",["movil"]="administracion/usuarios-eforpets",["perfil"]="mi-perfil",
        ["guia"]="facturacion/guia-remision",
        ["liquidacion"]="compras/nueva-liquidacion",
        ["notacredito"]="facturacion/nota-credito",
        ["notadebito"]="facturacion/nota-debito",
        ["notascredito"]="facturacion/notas-credito-generadas",
        ["retenciones"]="facturacion/retenciones-generadas",
        ["guias"]="facturacion/guias-remision-generadas",
        ["liquidaciones"]="compras/liquidaciones-generadas",
        ["notasdebito"]="facturacion/notas-debito-generadas",
        ["retencion"]="compras/importar-xml",
        ["secuencias"]="facturacion/configuracion/caja",
        ["recargas"]="contabilidad/compra-documentos",
        ["registrarcompra"]="contabilidad/compras/nueva-factura",
        ["recepciones"]="contabilidad/compras/recepciones",
        ["miscompras"]="contabilidad/mis-compras",
        ["descargarsri"]="contabilidad/compras/descargar-sri",
        ["pagar"]="contabilidad/cuentas-por-pagar",
        ["registrarpago"]="contabilidad/cuentas-por-pagar/registrar",
        ["estadoproveedor"]="contabilidad/cuentas-por-pagar/estado-cuenta",
        ["terceros"]="contabilidad/clientes",
        ["asignarstock"]="contabilidad/inventarios/asignar-stock",
        ["reportesinventario"]="contabilidad/inventarios/reportes",
        ["fiscalizacion"]="contabilidad/inventarios/fiscalizacion",
        ["plancuentas"]="contabilidad/libros/plan-cuentas",
        ["configasientos"]="contabilidad/libros/configuracion-asientos",
        ["asientospendientes"]="contabilidad/libros/asientos-pendientes",
        ["diario"]="contabilidad/libros/libro-diario",
        ["mayor"]="contabilidad/libros/libro-mayor",
        ["balancecomprobacion"]="contabilidad/libros/balance-comprobacion",
        ["balancegeneral"]="contabilidad/libros/balance-general",
        ["estadoresultados"]="contabilidad/libros/estado-resultados",
        ["flujoefectivo"]="contabilidad/libros/flujo-efectivo",
        ["bancos"]="contabilidad/bancos",
        ["anticipos"]="contabilidad/anticipos",
        ["menus"]="administracion/menus",
        ["configcontable"]="contabilidad/configuracion/general",
        ["tiempos"]="reportes/tiempos-internos",
        ["infusiones"]="hospitalizacion/calculadora-infusiones",
        ["activosregistro"]="contabilidad/activos-fijos/registro",
        ["activoscategorias"]="contabilidad/activos-fijos/categorias",
        ["activosmovimientos"]="contabilidad/activos-fijos/movimientos",
        ["activosdepreciacion"]="contabilidad/activos-fijos/depreciacion",
        ["activosreportes"]="contabilidad/activos-fijos/reportes",
        ["intangiblesregistro"]="contabilidad/activos-fijos/intangibles/registro",
        ["intangiblescategorias"]="contabilidad/activos-fijos/intangibles/categorias",
        ["intangiblesmovimientos"]="contabilidad/activos-fijos/intangibles/movimientos",
        ["intangiblesamortizacion"]="contabilidad/activos-fijos/intangibles/amortizacion",
        ["intangiblesreportes"]="contabilidad/activos-fijos/intangibles/reportes",
        ["nominaempleados"]="contabilidad/nomina/empleados",
        ["nominarubros"]="contabilidad/nomina/rubros-anticipos",
        ["nominaroles"]="contabilidad/nomina/roles"
    };
    private void NavegarDemo(string vista,int? orden=null)
    {
        var ruta="/demo/"+RutasDemo[vista]+(orden.HasValue?"/"+orden.Value:"");
        if(orden.HasValue && (vista is ("triaje" or "anamnesis" or "recetas") || ModulosClinicaDemo.Contains(vista)) && Ordenes.FirstOrDefault(o=>o.Id==orden.Value) is { } ordenClinica)ruta+="/"+ordenClinica.PacienteId;
        if(!string.Equals(new Uri(NavegacionDemo.Uri).AbsolutePath,ruta,StringComparison.OrdinalIgnoreCase))NavegacionDemo.NavigateTo(ruta);
    }
    protected override void OnParametersSet()
    {
        var ruta=(RutaDemo??"").Trim('/');
        ruta=ruta switch
        {
            "contabilidad/compras/importar-xml"=>"compras/importar-xml",
            "contabilidad/compras/liquidaciones-generadas"=>"compras/liquidaciones-generadas",
            "contabilidad/compras/nueva-liquidacion"=>"compras/nueva-liquidacion",
            "contabilidad/facturacion/retenciones-generadas"=>"facturacion/retenciones-generadas",
            "diagnostico/imagenologia"=>"diagnostico/laboratorio",
            _=>ruta
        };
        if(ruta.Length==0){if(Vista!="inicio")CambiarVista("inicio",false);return;}
        var destino=RutasDemo.OrderByDescending(x=>x.Value.Length).FirstOrDefault(x=>ruta==x.Value||ruta.StartsWith(x.Value+"/",StringComparison.Ordinal));
        if(destino.Key is null)return;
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
            if(int.TryParse(resto.Split('/')[0],out var id)){var o=Ordenes.FirstOrDefault(o=>o.Id==id);if(o is not null&&Seleccionada?.Id!=o.Id){Seleccionada=o;FichaTriajeDemo=o.Estado=="Triaje"?CrearFichaTriaje(o):null;Tab=0;DesplazarA="atencion-demo-abierta";}}
            else if(Seleccionada is not null){Seleccionada=null;DesplazarA="listado-demo";}
        }
    }
    private static string IconoGrupo(string grupo)=>grupo switch {"Admisión"=>"admission","Auxiliares"=>"kardex","Consulta e historia"=>"consultation","Hospitalización 24h"=>"hospital","Quirófano y anestesia"=>"surgery","Laboratorio e imagen"=>"diagnostic","Facturación"=>"billing","Compras"=>"bi-bag-check","Inventarios"=>"bi-box-seam","Contabilidad"=>"bi-journal-bookmark","Configuración clínica"=>"consultation","Organización"=>"hospital","Seguridad"=>"security",_=>"bi-grid"};
    private string ClaseVista=>Vista switch {"agenda"=>"agenda-page","ordenes"=>"triage-page","hospital"=>"hosp-bandeja-page","monitoreo"=>"ficha-view ficha-ajustada","pausa"=>"pausa-view","evoluciones"=>"evolucion-view","anestesia"=>"mon-view","recuperacion"=>"recuperacion-view","protocolo"=>"protocolo-view","facturas"=>"facturas-shell","usuarios"=>"users-page","roles"=>"catalog-page","planes"=>"subscriptions-page",_=>""};
    private string ClaseEncabezado=>Vista switch {"agenda"=>"agenda-hero mb-3 p-3 bg-white","ordenes"=>"triage-hero bg-white","hospital"=>"bandeja-hero","monitoreo"=>"ficha-hero no-print","pausa"=>"pausa-hero","evoluciones"=>"evolucion-hero","recuperacion"=>"recuperacion-header mb-3","protocolo"=>"protocolo-header mb-3","facturas"=>"facturas-hero","prefactura"=>"bg-white border-start border-4 border-warning",_=>""};
    private string ClaseIcono=>Vista switch {"agenda"=>"agenda-hero-icon","ordenes"=>"triage-hero-icon",_=>""};
    private Destino Actual => Menu.First(m=>m.Id==Vista);
    private Modulo? ModuloActual => Modulos.FirstOrDefault(m=>m.Id==Vista);
    private IEnumerable<Destino> DestinosBusqueda => Menu.Where(m=>Coincide(m.Nombre+" "+m.Grupo,BuscarMenu));
    private IEnumerable<CitaDemo> CitasVisibles => Citas.Where(c=>(TodasFechas || c.Fecha.Date==FechaAgenda.Date) && (MedicoAgenda==""||c.Medico==MedicoAgenda) && Coincide(PacienteNombre(c.PacienteId)+" "+TutorNombre(c.PacienteId)+" "+c.Motivo+" "+c.Medico,Filtro) && (EstadoFiltro=="" || c.Estado==EstadoFiltro)).OrderBy(c=>c.Fecha).ThenBy(c=>c.Hora);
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
    private IReadOnlyList<FarmacoStockDto> StockTriajeDemo=>Productos.Select(p=>new FarmacoStockDto{Id=p.Id.ToString(),Number=p.Id.ToString(),DisplayName=p.Nombre,Inventory=p.Stock,Available=p.Stock,UnitPrice=p.Precio,BaseUnitOfMeasureCode="UNIDAD",Location="Bodega principal",ManejaInventario=true}).ToList();
    private bool AplicarInsumoTriajeDemo(string codigo,decimal cantidad)
    {
        if(Seleccionada is not { } o||cantidad<=0||!int.TryParse(codigo,out int id))return false;
        var prod=Productos.FirstOrDefault(x=>x.Id==id);
        if(prod is null||prod.Stock<cantidad)return false;
        prod.Stock-=cantidad;
        var mov=AgregarRegistro("movimientos",0,prod.Nombre,"Salida",cantidad:cantidad);mov.Estado="Aplicado";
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
        if(orden is null)return;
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
        Sucursales = new() { ["Matriz Quito"]=CrearSucursal(false), ["Matriz Cumbayá"]=CrearSucursal(true) };
        Sucursal="Matriz Quito"; ConfirmarReinicio=false; TutorAbierto=null; PlanDemo="Clínica"; FiltroCategoria=FiltroRecordatorio=""; LineasFactura.Clear(); PermisosDemo=["pacientes","agenda","anamnesis"]; CambiarVista("inicio",navegar);
    }
    private static SucursalDemo CrearSucursal(bool segunda)
    {
        var d=new SucursalDemo();foreach(var dia in Enum.GetValues<DayOfWeek>().Where(dia=>dia!=DayOfWeek.Sunday)){d.Turnos.Add(new("Dra. Demo",dia,TimeSpan.FromHours(9),TimeSpan.FromHours(17),"Consultorio 01"));d.Turnos.Add(new("Dr. Demo",dia,TimeSpan.FromHours(9),TimeSpan.FromHours(17),"Consultorio 02"));}
        foreach(var m in Modulos) d.Registros[m.Id]=[];
        d.Pacientes=segunda ? [new(){Id=1,Nombre="Rocky",Tutor="Tutor Demo E",Raza="Mestizo"}] :
            [new(){Id=1,Nombre="Luna",Tutor="Tutor Demo A",Raza="Labrador"},new(){Id=2,Nombre="Milo",Tutor="Tutor Demo B",Especie="Felino",Raza="Mestizo",Sexo="Macho"},new(){Id=3,Nombre="Nala",Tutor="Tutor Demo C",Raza="Poodle"},new(){Id=4,Nombre="Simba",Tutor="Tutor Demo D",Especie="Felino",Sexo="Macho",Raza="Común"}];
        foreach(var p in d.Pacientes){p.Documento=$"DEMO-{p.Id:000}";p.Email=$"tutor{p.Id}@example.invalid";p.Telefono="0990000000";p.Direccion="Dirección de prueba";}
        d.Productos=[new(){Id=1,Nombre="Guantes",Categoria="Insumos",Stock=50,Precio=1.20m},new(){Id=2,Nombre="Gasas",Categoria="Insumos",Stock=35,Precio=0.80m},new(){Id=3,Nombre="Producto veterinario demo",Categoria="Farmacia",Stock=12,Precio=8.50m}];
        if(!segunda) {
            d.Citas=[new(){Id=1,PacienteId=1,Hora=DateTime.Today.AddHours(9),Motivo="Control general",Estado="Recibida"},new(){Id=2,PacienteId=2,Hora=DateTime.Today.AddHours(9.5),Motivo="Revisión de rutina",Estado="Recibida"},new(){Id=3,PacienteId=3,Hora=DateTime.Today.AddHours(10),Motivo="Control preventivo"}];
            d.Ordenes=[new(){Id=1,PacienteId=1,Motivo="Control general"},new(){Id=2,PacienteId=2,Motivo="Revisión de rutina",Estado="Consulta",Peso=4.2m,Temperatura=38.4m},new(){Id=3,PacienteId=4,Motivo="Consulta de ejemplo",Estado="Finalizada",Evaluacion="Revisión ficticia",Diagnostico="Control de ejemplo"}];
        }
        void Seed(string id,string detalle,string responsable,int paciente=0,decimal valor=0,decimal cantidad=1) {
            var m=Modulos.First(x=>x.Id==id); var l=d.Registros[id];
            l.Add(new(){Id=l.Count+1,PacienteId=paciente,Detalle=detalle,Responsable=responsable,Estado=m.Inicial,Valor=valor,Cantidad=cantidad});
        }
        Seed("apuntes","Apunte de seguimiento","Dra. Demo",1); Seed("signos","Control de signos","Auxiliar Demo",1); Seed("transfusion","Componente de ejemplo","Dra. Demo",1); Seed("epicrisis","Observación clínica","Dra. Demo",1); Seed("diagnosticos","Control general","DEMO-01"); Seed("planes","Plan Clínica (demo)","Mensual"); Seed("recordatorios","Control preventivo","Dra. Demo",1); d.Registros["recordatorios"][0].Categoria="Vacuna";d.Registros["recordatorios"][0].AvisoTutor=true;
        Seed("recetas","Producto veterinario demo","Dra. Demo",1); d.Registros["recetas"][0].Estado="En farmacia"; Seed("vacunas","Carnet de ejemplo","Dra. Demo",1);
        Seed("hospital","Observación - Jaula 01","Dra. Demo",1);var idHospitalDemo=Siguiente(d.Ordenes.Select(o=>o.Id));d.Ordenes.Add(new(){Id=idHospitalDemo,PacienteId=1,Motivo="Ingreso de demostración",Estado="Finalizada",RequiereHospitalizacion=true});d.Registros["hospital"][0].OrdenId=idHospitalDemo; Seed("monitoreo","Registro ficticio de constantes","Auxiliar Demo",1);
        Seed("evoluciones","Seguimiento de ejemplo","Dra. Demo",1); Seed("documentos","Consentimiento de ejemplo","Dra. Demo",1);
        Seed("cirugias","Procedimiento de demostración","Dra. Demo",1); Seed("pausa","Identificación y equipo de prueba","Equipo Demo",1);
        Seed("anestesia","Registro simulado","Equipo Demo",1); Seed("protocolo","Protocolo de demostración","Dra. Demo",1); Seed("recuperacion","Observación ficticia","Auxiliar Demo",1);var idQuirDemo=Siguiente(d.Ordenes.Select(o=>o.Id));d.Ordenes.Add(new(){Id=idQuirDemo,PacienteId=segunda?1:3,Motivo="Procedimiento de demostración",Estado="Finalizada",RequiereCirugia=true});foreach(var clave in new[]{"cirugias","pausa","anestesia","protocolo","recuperacion"}){d.Registros[clave][0].OrdenId=idQuirDemo;d.Registros[clave][0].PacienteId=segunda?1:3;}foreach(var clave in new[]{"signos","monitoreo","evoluciones","transfusion","epicrisis","documentos"})d.Registros[clave][0].OrdenId=idHospitalDemo;
        Seed("farmacia","Producto veterinario demo","Auxiliar Demo",1,0,1); d.Registros["farmacia"][0].OrigenId=d.Registros["recetas"][0].Id; Seed("laboratorio","Hemograma de ejemplo","Dra. Demo",1); Seed("resultados","Resultado ficticio pendiente","Laboratorio Demo",1); d.Registros["laboratorio"][0].Categoria="Laboratorio";d.Registros["resultados"][0].Categoria="Laboratorio";d.Registros["resultados"][0].OrigenId=d.Registros["laboratorio"][0].Id;foreach(var clave in new[]{"recetas","farmacia","laboratorio","resultados"}){d.Registros[clave][0].OrdenId=segunda?1:2;d.Registros[clave][0].PacienteId=segunda?1:2;}d.Registros["recetas"][0].Notas="Indicaciones ficticias de demostración";if(!segunda)d.Ordenes[1].Detalles.Add(new("Receta",d.Registros["recetas"][0].Detalle,1,d.Registros["recetas"][0].Notas){RegistroId=d.Registros["recetas"][0].Id,ProductoId=3});
        Seed("prefactura","Consulta general","Caja Demo",segunda?1:4,25); if(!segunda)d.Registros["prefactura"][0].OrdenId=3;else{var idConsulta=Siguiente(d.Ordenes.Select(o=>o.Id));d.Ordenes.Add(new(){Id=idConsulta,PacienteId=1,Motivo="Consulta de ejemplo",Estado="Finalizada",Diagnostico="Control de ejemplo"});d.Registros["prefactura"][0].OrdenId=idConsulta;} Seed("facturas","Consulta de ejemplo","Caja Demo",1,25); Seed("caja","Apertura de caja demo","Caja Demo",0,50);
        Seed("emisor","Veterinaria Demo - sin conexión SRI","Administrador Demo"); Seed("proveedores","Proveedor de prueba","Contacto Demo"); Seed("compras","Guantes","Proveedor de prueba",0,12,10);
        Seed("cartera","Cuenta de ejemplo","Tutor Demo A",0,25); Seed("asientos","Apertura simulada","Caja",0,50);d.Registros["asientos"][0].Estado="Contabilizado";
        Seed("bodegas","Bodega principal","Planta baja"); Seed("movimientos","Gasas","Entrada",0,0,5);
        Seed("servicios","Consulta general","Consulta",0,25); Seed("servicios","Hemograma de ejemplo","Laboratorio",0,15); Seed("servicios","Perfil de laboratorio demo","Laboratorio",0,30); Seed("servicios","Radiografía de ejemplo","Imagenología",0,20); Seed("servicios","Ecografía de ejemplo","Imagenología",0,25); Seed("servicios","Sesión de fisioterapia demo","Fisioterapia",0,15); Seed("servicios","Procedimiento de ejemplo","Procedimientos",0,10); Seed("catalogos","Canino","Especie"); Seed("localidades","Matriz de demostración","Medicina general");
        Seed("consultorios","Consultorio 01","Piso 1");Seed("consultorios","Consultorio 02","Piso 1"); Seed("salas","Quirófano 01","Piso 1"); Seed("jaulas","Jaula 01","Hospitalización");var jaulaDemo=d.Registros["jaulas"][0];jaulaDemo.Estado="Ocupada";jaulaDemo.PacienteId=1;jaulaDemo.OrdenId=idHospitalDemo;d.Registros["hospital"][0].OrigenId=jaulaDemo.Id;
        Seed("usuarios","Administrador Demo","Administrador"); Seed("usuarios","Dra. Demo","Médico"); Seed("roles","Médico","Consulta, agenda y recetas");
        Seed("auditoria","Inicio de la demostración","Administrador Demo"); Seed("movil","tutor@example.invalid","Recepción Demo",1); Seed("perfil","Administrador Demo","Administrador");
        foreach(var id in new[]{"monitoreo","anestesia","signos"}){var r=d.Registros[id][0];r.Temperatura=38.4m;r.Fc=88;r.Fr=24;r.Medicion=id=="anestesia"?98:0;r.Fecha=DateTime.Today.AddHours(9);} if(!segunda){
            d.Extra.Compras.Add(new CompraPrueba{Id=1,Proveedor="Proveedor de prueba",Numero="DEMO-COMPRA-001",ProductoId=1,Cantidad=5,Costo=1.20m});
            d.Extra.Bienes.Add(new BienDemo{Id=1,Tipo="Activo",Codigo="ACT-DEMO-001",Nombre="Equipo de consulta ficticio",Categoria="Equipos",Costo=600,Ubicacion="Consultorio demo",Responsable="Administrador Demo"});
            d.Extra.Bienes.Add(new BienDemo{Id=2,Tipo="Intangible",Codigo="INT-DEMO-001",Nombre="Licencia de ejemplo",Categoria="Licencias",Costo=360});
            d.Extra.Empleados.Add(new EmpleadoPrueba{Id=1,Documento="DEMO-EMP-01",Nombre="Empleado",Apellido="Demo",Cargo="Auxiliar",Sueldo=500});
        }
        return d;
    }
    private void CambiarVista(string vista,bool navegar=true)
    {
        Vista=vista; TabClinicoDemo=""; FiltroClinicoDemo=""; FechaHojaDemo=DateTime.Today; IdCirugiaClinicaDemo=0; NhclApuntesDemo=0; VerPrefacturaAnamnesisDemo=false; BuscarDiagnosticoDemo=""; ReiniciarFlujosDemo(); ReiniciarFormularioExtra(); Modal=null; ResumenPaciente=null; Seleccionada=null; Filtro=EstadoFiltro=BuscarMenu=Mensaje=Error=""; Tab=0;
        var grupo=Actual.Grupo; if(grupo!="") GruposAbiertos.Add(grupo); if(grupo=="Facturación") SubgruposFacturaDemo.Add(SubgrupoFactura(vista));
        DesplazarA="demo-vista"; if(navegar)NavegarDemo(vista);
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
    private void NuevoPaciente(PacienteDemo? p=null) { EditPaciente=p is null?new():p with { }; Modal="paciente"; Error=""; }
    private void GuardarPaciente() { if(string.IsNullOrWhiteSpace(EditPaciente.Nombre)||string.IsNullOrWhiteSpace(EditPaciente.Tutor)){Error="Completa el nombre y el tutor.";return;} var existente=Pacientes.FindIndex(p=>p.Id==EditPaciente.Id); if(existente>=0) Pacientes[existente]=EditPaciente; else {EditPaciente.Id=Siguiente(Pacientes.Select(p=>p.Id));Pacientes.Add(EditPaciente);} if(EditPaciente.InvitarMovil && !Registros("movil").Any(r=>r.PacienteId==EditPaciente.Id)){AgregarRegistro("movil",EditPaciente.Id,string.IsNullOrWhiteSpace(EditPaciente.Email)?"tutor@example.invalid":EditPaciente.Email,"Recepción Demo");} Registrar("Paciente guardado: "+EditPaciente.Nombre); CerrarModal(); Aviso("Paciente guardado correctamente."); }
    private void NuevaCita(CitaDemo? cita=null) { EditCita=cita is null?new(){PacienteId=Pacientes.FirstOrDefault()?.Id??0,Fecha=FechaAgenda,Medico=MedicoAgenda==""?"Dra. Demo":MedicoAgenda}:cita with { }; Modal="cita"; Error=""; }
    private void GuardarCita() { if(!Pacientes.Any(p=>p.Id==EditCita.PacienteId)||string.IsNullOrWhiteSpace(EditCita.Motivo)){Error="Selecciona un paciente y registra el motivo.";return;} if(!HorariosCita.Any(h=>h.TimeOfDay==EditCita.Hora.TimeOfDay)){Error="Selecciona un horario disponible para el médico.";return;} if(Citas.Any(c=>c.Id!=EditCita.Id && c.Estado!="Cancelada"&&c.Fecha.Date==EditCita.Fecha.Date&&c.Medico==EditCita.Medico&&c.Hora.ToString("HH:mm")==EditCita.Hora.ToString("HH:mm"))){Error="El médico tiene una cita en ese horario.";return;} var idx=Citas.FindIndex(c=>c.Id==EditCita.Id);if(idx>=0) Citas[idx]=EditCita;else{EditCita.Id=Siguiente(Citas.Select(c=>c.Id));Citas.Add(EditCita);} FechaAgenda=EditCita.Fecha;Registrar("Cita guardada");CerrarModal();Aviso("Cita agendada correctamente."); }
    private void Recibir(CitaDemo c)
    {
        if(c.Estado is "Recibida" or "Cancelada")return;
        CambiarVista("ordenes");
        EditOrden=new(){PacienteId=c.PacienteId,Motivo=c.Motivo,Medico=c.Medico,TipoConsulta=c.TipoConsulta,Modalidad=c.Modalidad,Especialidad=c.Especialidad,CitaOrigenId=c.Id};
        BusquedaRecepcionDemo="";Modal="orden";
    }
    private void CancelarCita(CitaDemo c){if(c.Estado=="Recibida")return;c.Estado="Cancelada";Registrar("Cita cancelada");Aviso("Cita cancelada.");}
    private void NuevaOrden(int paciente=0) { if(Vista!="ordenes")CambiarVista("ordenes"); EditOrden=new(){PacienteId=paciente,Medico=""};BusquedaRecepcionDemo="";Modal="orden";Error=""; }
    private void GuardarOrden()
    {
        if(!Pacientes.Any(p=>p.Id==EditOrden.PacienteId)){Error="Seleccione primero un paciente (NHCL) de la lista.";return;}
        if(!EditOrden.Procedimiento&&string.IsNullOrWhiteSpace(EditOrden.Medico)){Error="Seleccione el médico tratante.";return;}
        if(EditOrden.ControlRevision){EditOrden.TipoConsulta="Control / Revisión";EditOrden.TriajeMedico=true;}
        if(EditOrden.Procedimiento){EditOrden.TipoConsulta="Procedimiento";if(string.IsNullOrWhiteSpace(EditOrden.Medico))EditOrden.Medico="Administrador Demo";}
        EditOrden.Estado=EditOrden.TriajeMedico||EditOrden.Procedimiento?"Triaje":"Consulta";
        if(EditOrden.Estado=="Consulta")EditOrden.FinTriaje=DateTime.Now;
        if(string.IsNullOrWhiteSpace(EditOrden.Motivo))EditOrden.Motivo=EditOrden.TipoConsulta;
        var cita=Citas.FirstOrDefault(c=>c.Id==EditOrden.CitaOrigenId);
        if(cita is not null){if(cita.Estado is "Recibida" or "Cancelada"){Error="La cita ya no está disponible.";return;}cita.Estado="Recibida";}
        EditOrden.Id=Siguiente(Ordenes.Select(o=>o.Id));Ordenes.Add(EditOrden);Registrar("Orden creada "+Folio(EditOrden.Id));CerrarModal();Aviso("Orden registrada y enviada a sala de espera.");
    }
    private void Abrir(OrdenDemo o) { var destino=o.Estado=="Triaje"?"triaje":o.Estado=="Consulta"?"anamnesis":"historial";if(Vista!=destino) CambiarVista(destino,false); if(o.Estado=="Triaje")o.InicioTriaje??=DateTime.Now; else if(o.Estado=="Consulta")o.InicioConsulta??=DateTime.Now;Seleccionada=o;FichaTriajeDemo=o.Estado=="Triaje"?CrearFichaTriaje(o):null;Tab=0;NombreDetalle=NotasDetalle=MedicamentoDemo=PosologiaDemo=ServicioDemo=ObservacionServicioDemo=InsumoDemo=ViaDemo="";CantidadDetalle=CantidadRecetaDemo=CantidadInsumoDemo=1;TipoDetalle="Receta";Mensaje=Error="";DesplazarA="atencion-demo-abierta"; NavegarDemo(Vista,o.Id); }
    private void AbrirPacienteModulo(string vista,int paciente){CambiarVista(vista,false);if(vista=="apuntes")NhclApuntesDemo=paciente;else if(vista=="expediente")PacienteExpediente=paciente;else Filtro=PacienteNombre(paciente);NavegarDemo(vista,vista is ("apuntes" or "expediente")?paciente:null);}
    private void CerrarAtencion(){Seleccionada=null;DesplazarA="listado-demo";NavegarDemo(Vista);}
    private void GuardarAtencion()
    {
        if(Seleccionada is not { } o||o.Estado=="Finalizada")return;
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
            if(o.RequiereHospitalizacion){var ingreso=AgregarRegistro("hospital",o.PacienteId,"Ingreso desde anamnesis",o.Medico);ingreso.OrdenId=o.Id;ingreso.Estado="Pendiente ingreso";}
            if(o.RequiereCirugia){var cirugia=AgregarRegistro("cirugias",o.PacienteId,"Cirugía solicitada",o.Medico);cirugia.OrdenId=o.Id;cirugia.Estado="Pendiente programación";}
            if(o.ProximoControl is DateTime control)AgregarRegistro("recordatorios",o.PacienteId,"Próximo control",o.Medico).Fecha=control;
            Aviso("Anamnesis guardada. La orden se cerró y los consumos confirmados pasaron a pre-facturación.");
        }
        Registrar("Atención guardada "+Folio(o.Id));CerrarAtencion();
    }
    private Registro AgregarRegistro(string id,int paciente,string detalle,string responsable,decimal valor=0,decimal cantidad=1){var l=Registros(id);var r=new Registro(){Id=Siguiente(l.Select(r=>r.Id)),PacienteId=paciente,Detalle=detalle,Responsable=responsable,Estado=Modulos.First(m=>m.Id==id).Inicial,Valor=valor,Cantidad=cantidad};l.Add(r);return r;}
    private void NuevoRegistro(Modulo m,Registro? r=null){EditRegistro=r is null?new(){PacienteId=m.Paciente?(PacienteOrdenModulo>0?PacienteOrdenModulo:Pacientes.FirstOrDefault()?.Id??0):0,OrdenId=FiltroOrdenModulo,Estado=m.Inicial,Categoria=m.Id is "laboratorio" or "resultados"?"Laboratorio":"Control"}:r with { };Modal="registro";Error="";}
    private void GuardarRegistro(){var m=ModuloActual;if(m is null||m.SoloLectura)return;if(string.IsNullOrWhiteSpace(EditRegistro.Detalle)|| (m.Paciente&&!Pacientes.Any(p=>p.Id==EditRegistro.PacienteId)) || EditRegistro.Valor<0 || EditRegistro.Cantidad<1){Error="Completa los datos requeridos.";return;}var l=Registros(m.Id);var idx=l.FindIndex(r=>r.Id==EditRegistro.Id);if(idx>=0)l[idx]=EditRegistro;else{EditRegistro.Id=Siguiente(l.Select(r=>r.Id));l.Add(EditRegistro);}Registrar(m.NombreRegistro+" guardado");CerrarModal();Aviso("Registro guardado correctamente.");}
    private void EjecutarAccion(Modulo m,Registro r) {
        if(r.Estado!=m.Inicial || m.Accion=="")return; if(m.Id=="pausa" && !(r.Verificado1 && r.Verificado2 && r.Verificado3)){Error="Abre la lista y confirma todas las verificaciones.";return;}
        if(m.Id=="cirugias"){IniciarCirugiaFlujoDemo(r);return;} if(m.Id=="farmacia"){DespacharFlujoDemo(r);return;} if(m.Id=="facturas"){AbrirCobroFacturaDemo(r);return;} if(m.Id=="prefactura"){AbrirFacturaOrdenDemo(r.OrdenId,r.PacienteId);return;} if(m.Id=="resultados"){AbrirResultadoFlujoDemo(r);return;} if(m.Id=="laboratorio"){var informe=Registros("resultados").FirstOrDefault(x=>x.OrigenId==r.Id);if(informe is not null){CambiarVista("resultados");AbrirResultadoFlujoDemo(informe);}else{Error="Este servicio no requiere informe diagnóstico.";}return;} if(m.Id is "compras" or "movimientos") {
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
    private void NuevoProducto(Producto? p=null){EditProducto=p is null?new():new(){Id=p.Id,Nombre=p.Nombre,Categoria=p.Categoria,Stock=p.Stock,Precio=p.Precio};Modal="producto";Error="";}
    private void GuardarProducto(){if(string.IsNullOrWhiteSpace(EditProducto.Nombre)||EditProducto.Stock<0||EditProducto.Precio<0){Error="Revisa los datos del producto.";return;}if(Productos.Any(p=>p.Id!=EditProducto.Id&&p.Nombre.Equals(EditProducto.Nombre,StringComparison.OrdinalIgnoreCase))){Error="El producto ya existe.";return;}var idx=Productos.FindIndex(p=>p.Id==EditProducto.Id);if(idx>=0)Productos[idx]=EditProducto;else{EditProducto.Id=Siguiente(Productos.Select(p=>p.Id));Productos.Add(EditProducto);}Registrar("Producto guardado");CerrarModal();Aviso("Producto actualizado.");}
    private IEnumerable<DateTime> HorariosCita => HorariosProgramadosDemo(EditCita);
    private void ConfirmarCita(CitaDemo c){ if(c.Estado!="Agendada")return;c.Estado="Confirmada";Registrar("Cita confirmada "+Folio(c.Id));Aviso("Cita confirmada."); }
    private void VerResumen(PacienteDemo p){ResumenPaciente=p;TabResumen=0;Modal="resumen";Error="";}
    private void AgregarRecetaDemo(OrdenDemo o)=>RegistrarRecetaFlujoDemo(o);
    private void AgregarServicioDemo(OrdenDemo o)=>RegistrarServicioFlujoDemo(o);
    private void AgregarInsumoConsultaDemo(OrdenDemo o)=>RegistrarAplicadoFlujoDemo(o);
    private void AgregarDetalle(OrdenDemo o){if(string.IsNullOrWhiteSpace(NombreDetalle)||CantidadDetalle<1){Error="Selecciona el producto o registra el examen.";return;}o.Detalles.Add(new(TipoDetalle,NombreDetalle,CantidadDetalle,NotasDetalle));NombreDetalle=NotasDetalle="";CantidadDetalle=1;Error="";}
    private async Task DesplazarAsync(){var id=DesplazarA;DesplazarA=null;if(id is null)return;try { await JS.InvokeVoidAsync("hosvetIrAAtencion",id); } catch(JSDisconnectedException){} catch(JSException){} }
    protected override Task OnAfterRenderAsync(bool firstRender)=>DesplazarAsync();
}
