using System.Text.Json;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

// Unique catalog for the account editor, demo menu and route validation.
public sealed record DemoVista(string Id,string Nombre,string Icono,string Grupo,string Seccion);
public static class DemoCatalogoVistas
{
    public static readonly DemoVista[] Menu = [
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
        new("anestesia","Monitorización de operación","bi-heart-pulse","Quirófano y anestesia","Atención clínica"),
        new("protocolo","Protocolo quirúrgico","bi-clipboard2-check","Quirófano y anestesia","Atención clínica"),
        new("recuperacion","Sala de recuperación","bi-hospital","Quirófano y anestesia","Atención clínica"),
        new("farmacia","Farmacia y despacho","bi-capsule","","Atención clínica"),
        new("laboratorio","Órdenes de diagnóstico","bi-eyedropper","Laboratorio e imagen","Atención clínica"),
        new("resultados","Bandeja de resultados","bi-file-earmark-medical","Laboratorio e imagen","Atención clínica"),
        new("prefactura","Pre-facturación veterinaria","bi-receipt","Facturación","Administración"),
        new("nuevafactura","Nueva Factura","bi-receipt","Facturación","Administración"),
        new("facturas","Mis Facturas","bi-receipt-cutoff","Facturación","Administración"),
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


    public static readonly Dictionary<string,string> Rutas = new()
    {
        ["inicio"]="dashboard",["planes"]="suscripciones",["pacientes"]="admision/clientes-pacientes",["ordenes"]="admision/ordenes",["agenda"]="admision/citas",["triaje"]="admision/triaje",["seguimiento"]="seguimiento/clinico",["recordatorios"]="gestion/recordatorios",
        ["anamnesis"]="consulta/fichamedica",["historial"]="consulta/historial",["apuntes"]="consulta/historial/apuntes",["recetas"]="consulta/recetario",["expediente"]="consulta/imprimir-fichas",["vacunas"]="consulta/carnet",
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

    // Never offer real integrations or purchasing/configuration of external credentials.
    private static readonly HashSet<string> Excluidas = new(StringComparer.OrdinalIgnoreCase)
        {"planes","firma","emisor","recargas","descargarsri","movil","menus"};
    public static IReadOnlyList<DemoVista> Disponibles {get;}=Menu.Where(m=>Rutas.ContainsKey(m.Id)&&!Excluidas.Contains(m.Id)).ToArray();
    private static readonly HashSet<string> Ids = new(Disponibles.Select(m=>m.Id),StringComparer.OrdinalIgnoreCase);
    // Adapter for the real permission editor. IDs are stable within this catalog,
    // not IDs of the production menu database.
    public static int IdEditor(string id)=>Array.FindIndex(Menu,v=>v.Id.Equals(id,StringComparison.OrdinalIgnoreCase))+1;
    public static string? ClaveEditor(int id)=>id>0&&id<=Menu.Length?Menu[id-1].Id:null;
    public static IReadOnlyCollection<MenuItemModel> MenuEditor(IEnumerable<DemoVista> vistas)=>vistas
        .Where(v=>v.Id!="inicio").Select(v=>new MenuItemModel{Id=IdEditor(v.Id),Descripcion=v.Nombre,Url=Rutas[v.Id],Icono=v.Icono,Habilitado=true}).ToArray();
    // Demo dependencies model the actual workflow, not permissions to live services.
    // Direction matters: e.g. viewing products does not grant billing or purchases.
    private static readonly Dictionary<string,string[]> Dependencias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pacientes"]=["agenda","ordenes"], ["agenda"]=["pacientes","ordenes"],
        ["ordenes"]=["pacientes","agenda","triaje","anamnesis"], ["triaje"]=["ordenes","pacientes"],
        ["anamnesis"]=["historial","apuntes","expediente","recetas","vacunas","diagnosticos"],
        ["historial"]=["pacientes","anamnesis","apuntes","expediente"], ["apuntes"]=["historial"], ["expediente"]=["historial"],
        ["recetas"]=["pacientes"], ["vacunas"]=["pacientes"], ["seguimiento"]=["historial","recordatorios"], ["recordatorios"]=["pacientes"],
        ["hospital"]=["ordenes","monitoreo","signos","evoluciones","transfusion","epicrisis","documentos","farmacia","laboratorio","cirugias","jaulas"],
        ["signos"]=["monitoreo"], ["monitoreo"]=["hospital","infusiones"], ["evoluciones"]=["hospital","recetas"],
        ["transfusion"]=["hospital"], ["epicrisis"]=["hospital"], ["documentos"]=["hospital"], ["infusiones"]=["monitoreo"],
        ["cirugias"]=["ordenes","consultorios","salas","pausa","anestesia","protocolo","recuperacion"],
        ["pausa"]=["cirugias","anestesia","protocolo"], ["anestesia"]=["cirugias","protocolo"], ["protocolo"]=["cirugias","recuperacion"], ["recuperacion"]=["cirugias","monitoreo"],
        ["farmacia"]=["recetas","productos","inventario"], ["laboratorio"]=["ordenes","resultados"], ["resultados"]=["laboratorio"],
        ["prefactura"]=["ordenes","nuevafactura"], ["nuevafactura"]=["pacientes","productos","servicios","facturas","caja"],
        ["facturas"]=["caja","nuevafactura"], ["caja"]=["facturas"], ["cartera"]=["facturas","caja","terceros"],
        ["guia"]=["guias","productos","terceros"], ["guias"]=["guia"], ["notacredito"]=["facturas","notascredito"], ["notascredito"]=["notacredito"],
        ["notadebito"]=["facturas","notasdebito"], ["notasdebito"]=["notadebito"], ["liquidacion"]=["proveedores","liquidaciones"], ["liquidaciones"]=["liquidacion"],
        ["retencion"]=["miscompras","retenciones"], ["retenciones"]=["retencion"], ["secuencias"]=["caja"],
        ["compras"]=["proveedores","productos","registrarcompra","miscompras","recepciones"],
        ["registrarcompra"]=["proveedores","productos","miscompras","recepciones"], ["recepciones"]=["miscompras","inventario"], ["miscompras"]=["registrarcompra"],
        ["pagar"]=["registrarpago","estadoproveedor","miscompras"], ["registrarpago"]=["pagar"], ["estadoproveedor"]=["pagar","proveedores"],
        ["inventario"]=["productos","bodegas","movimientos"], ["movimientos"]=["inventario"], ["asignarstock"]=["inventario"],
        ["reportesinventario"]=["inventario"], ["fiscalizacion"]=["inventario"],
        ["asientos"]=["plancuentas","configasientos","asientospendientes","diario"], ["diario"]=["asientos"], ["mayor"]=["asientos"],
        ["balancecomprobacion"]=["mayor"], ["balancegeneral"]=["balancecomprobacion"], ["estadoresultados"]=["balancecomprobacion"], ["flujoefectivo"]=["diario"],
        ["configasientos"]=["plancuentas"], ["asientospendientes"]=["asientos"], ["bancos"]=["asientos"], ["anticipos"]=["terceros","asientos"],
        ["configcontable"]=["plancuentas","configasientos"],
        ["activosregistro"]=["activoscategorias","activosmovimientos","activosdepreciacion","activosreportes"],
        ["activosmovimientos"]=["activosregistro"], ["activosdepreciacion"]=["activosregistro","asientos"], ["activosreportes"]=["activosregistro"],
        ["intangiblesregistro"]=["intangiblescategorias","intangiblesmovimientos","intangiblesamortizacion","intangiblesreportes"],
        ["intangiblesmovimientos"]=["intangiblesregistro"], ["intangiblesamortizacion"]=["intangiblesregistro","asientos"], ["intangiblesreportes"]=["intangiblesregistro"],
        ["nominaempleados"]=["nominarubros"], ["nominarubros"]=["nominaempleados"], ["nominaroles"]=["nominaempleados","nominarubros","asientos"],
        ["reportes"]=["historial"], ["tiempos"]=["agenda","ordenes"],
        ["productos"]=["catalogos"], ["servicios"]=["catalogos"], ["consultorios"]=["localidades"], ["salas"]=["consultorios"], ["jaulas"]=["consultorios"],
        ["usuarios"]=["roles"], ["roles"]=["permisos"], ["permisos"]=["usuarios","roles"]
    };
    public static HashSet<string> Expandir(IEnumerable<string> seleccion,IEnumerable<string>? excluidas=null,IEnumerable<string>? limite=null)
    {
        var bloqueadas=(excluidas??[]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var permitidas=limite is null?Ids:limite.Where(Ids.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resultado=seleccion.Where(id=>permitidas.Contains(id)&&!bloqueadas.Contains(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pendientes=new Queue<string>(resultado);
        while(pendientes.TryDequeue(out var id))
            if(Dependencias.TryGetValue(id,out var relacionadas))
                foreach(var relacionada in relacionadas)
                    if(permitidas.Contains(relacionada)&&!bloqueadas.Contains(relacionada)&&resultado.Add(relacionada))pendientes.Enqueue(relacionada);
        resultado.Add("inicio");
        return resultado;
    }

    public static IReadOnlyList<DemoVista> PlanGratuito => Disponibles.Where(v=>
        AccesoPlanVeterinaria.Permite(new CompraSuscripcion{Plan="gratuito",Estado="Activa"},Rutas[v.Id])).ToArray();
    public sealed record ConfiguracionVistas(string[] Seleccionadas,string[] Excluidas);
    private static HashSet<string> NormalizarIds(IEnumerable<string> valores)=>valores.Where(Ids.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public static string SerializarSeleccion(IEnumerable<string> seleccion,IEnumerable<string>? excluidas=null)
    {
        var bloqueadas=NormalizarIds(excluidas??[]);bloqueadas.Remove("inicio");
        var ids=NormalizarIds(seleccion);ids.ExceptWith(bloqueadas);
        return JsonSerializer.Serialize(new ConfiguracionVistas(ids.Order().ToArray(),bloqueadas.Order().ToArray()));
    }
    private static ConfiguracionVistas? LeerConfiguracion(SolicitudDemo cuenta)
    {
        if(cuenta.VistasJson is null)return null;
        try{return JsonSerializer.Deserialize<ConfiguracionVistas>(cuenta.VistasJson);}
        catch(JsonException){return null;}
    }
    public static bool UsaDependencias(SolicitudDemo cuenta)=>LeerConfiguracion(cuenta) is not null;
    public static HashSet<string> Exclusiones(SolicitudDemo cuenta)=>NormalizarIds(LeerConfiguracion(cuenta)?.Excluidas??[]);
    public static HashSet<string> Seleccion(SolicitudDemo cuenta)
    {
        if(LeerConfiguracion(cuenta) is { } config)return NormalizarIds(config.Seleccionadas??[]);
        if(cuenta.VistasJson is not null)
        {
            try{return NormalizarIds(JsonSerializer.Deserialize<string[]>(cuenta.VistasJson)??[]);}
            catch(JsonException){return new(StringComparer.OrdinalIgnoreCase);}
        }
        return Legado(cuenta.Facturacion,cuenta.Contabilidad);
    }
    // Old saved arrays keep their exact entitlement until the administrator saves the new configuration.
    public static HashSet<string> Resolver(SolicitudDemo cuenta)=>UsaDependencias(cuenta)?Expandir(Seleccion(cuenta),Exclusiones(cuenta)):Seleccion(cuenta).Append("inicio").ToHashSet(StringComparer.OrdinalIgnoreCase);
    private static HashSet<string> Legado(bool facturacion,bool contabilidad)
    {
        var f=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"prefactura","nuevafactura","facturas","caja","productos","servicios"};
        var c=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"proveedores","compras","cartera","terceros","asientos","plancuentas","diario","mayor","balancecomprobacion","balancegeneral","estadoresultados","flujoefectivo"};
        return Disponibles.Where(m=>f.Contains(m.Id)?facturacion:c.Contains(m.Id)?contabilidad:
            !Rutas[m.Id].StartsWith("facturacion/",StringComparison.OrdinalIgnoreCase)&&!Rutas[m.Id].StartsWith("contabilidad/",StringComparison.OrdinalIgnoreCase)&&!Rutas[m.Id].StartsWith("compras/",StringComparison.OrdinalIgnoreCase)&&
            AccesoPlanVeterinaria.Permite(new CompraSuscripcion{Plan="gratuito",Estado="Activa"},Rutas[m.Id]))
            .Select(m=>m.Id).Append("inicio").ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    // Demo aliases are explicit: production normalization can merge distinct views.
    public static string? IdRutaMenu(string ruta)
    {
        ruta = ruta.Trim('/').ToLowerInvariant();
        if (ruta.StartsWith("demo/")) ruta = ruta[5..];
        ruta = ruta switch
        {
            "hospitalizacion/ficha" => "hospitalizacion/ficha-actualizada",
            "consulta/fichamedica/historial" => "consulta/historial",
            "diagnostico/imagenologia" => "diagnostico/laboratorio",
            "contabilidad/facturacion/retenciones-generadas" => "facturacion/retenciones-generadas",
            "contabilidad/compras/importar-xml" => "compras/importar-xml",
            "contabilidad/compras/nueva-liquidacion" => "compras/nueva-liquidacion",
            "contabilidad/compras/liquidaciones-generadas" => "compras/liquidaciones-generadas",
            _ => ruta
        };
        var id = Rutas.FirstOrDefault(x => x.Value.Equals(ruta, StringComparison.OrdinalIgnoreCase)).Key;
        return id is not null && Ids.Contains(id) ? id : null;
    }

    public static bool ContextoRutaPermitido(string id, string sufijo)
    {
        if (sufijo.Length == 0) return true;
        var partes = sufijo.Split('/');
        if (partes.Any(p => !int.TryParse(p, out var n) || n <= 0)) return false;
        return id switch
        {
            "triaje" or "anamnesis" or "recetas" or "signos" or "monitoreo" or "evoluciones" or "transfusion" or "epicrisis" or "documentos" or "pausa" or "anestesia" or "protocolo" or "recuperacion" => partes.Length <= 2,
            "historial" or "apuntes" or "expediente" or "nuevafactura" or "prefactura" or "farmacia" => partes.Length == 1,
            _ => false
        };
    }

    public static string? IdRuta(string path)
    {
        var ruta = path.Trim('/').ToLowerInvariant();
        if (ruta == "demo") return "inicio";
        if (!ruta.StartsWith("demo/")) return null;
        ruta = ruta[5..];
        if (IdRutaMenu(ruta) is { } exacta) return exacta;
        var destino = Rutas.OrderByDescending(x => x.Value.Length).FirstOrDefault(x => ruta.StartsWith(x.Value + "/", StringComparison.OrdinalIgnoreCase));
        return destino.Key is not null && Ids.Contains(destino.Key) && ContextoRutaPermitido(destino.Key, ruta[(destino.Value.Length+1)..]) ? destino.Key : null;
    }

    public static string DuracionTexto(int minutos) => string.Join(" ",new[]{minutos/1440>0?$"{minutos/1440} d":null,minutos%1440/60>0?$"{minutos%1440/60} h":null,minutos%60>0?$"{minutos%60} min":null}.Where(x=>x is not null));
}

