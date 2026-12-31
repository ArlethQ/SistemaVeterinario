using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

public static class AccesoPlanVeterinaria
{
    private static readonly HashSet<string> Basicas = new(StringComparer.OrdinalIgnoreCase)
    {
        "dashboard","mi-perfil","suscripciones","feedback","soporte","admision/clientes-pacientes","admision/ordenes","admision/citas",
        "gestion/recordatorios","consulta/fichamedica","consulta/historial","consulta/historial/apuntes",
        "consulta/recetario","consulta/recetario/sin-orden","consulta/imprimir-fichas","reportes/imprimir-fichas",
        "administracion/catalogos","administracion/diagnosticos","administracion/productos","administracion/servicios","facturacion/productos",
        "administracion/usuarios","administracion/roles","administracion/roles-permisos","administracion/bitacora",
        "administracion/localidades","administracion/menus","facturacion/proformas","facturacion/nueva","facturas",
        "facturacion/configuracion/emisor","facturacion/configuracion/firma","emisor","firma",
        "facturacion/nota-credito","facturacion/nota-debito","facturacion/notas-credito-generadas","facturacion/notas-debito-generadas",
        "facturacion/guia-remision","facturacion/guias-remision-generadas",
        "contabilidad/compra-documentos","contabilidad/saldo-documentos","contabilidad/emisor","contabilidad/configuracion/firma",
        "contabilidad/facturacion/nueva","contabilidad/facturacion/documentos","contabilidad/reportes/documentos",
        "contabilidad/facturacion/nota-credito","contabilidad/facturacion/nota-debito",
        "contabilidad/facturacion/notas-credito-generadas","contabilidad/facturacion/notas-debito-generadas",
        "contabilidad/facturacion/guia-remision","contabilidad/facturacion/guias-remision-generadas",
        "contabilidad/configuracion/puntos-emision","contabilidad/productos","contabilidad/clientes","contabilidad/perfil"
    };

    private static readonly HashSet<string> Consultorio = new(StringComparer.OrdinalIgnoreCase)
    {
        "seguimiento/clinico","admision/triaje","diagnostico/laboratorio","diagnostico/imagenologia","diagnostico/bandeja",
        "programacion/consultorios","programacion/clinica","reportes/clinicos","reportes/tiempos-internos"
    };

    private static readonly HashSet<string> Clinica = new(StringComparer.OrdinalIgnoreCase)
    {
        "kardex/ordenes","kardex/signos","kardex/enfermeria","consulta/evoluciones","consulta/autorizaciones",
        "hospitalizacion/ficha","hospitalizacion/epicrisis","hospitalizacion/calculadora-infusiones","quirofano/pausa-seguridad",
        "quirofano/monitorizacion-anestesia","quirofano/protocolo","quirofano/recuperacion","programacion/jaulas",
        "administracion/catalogos-operativos","operaciones/clinicas"
    };

    public static bool Permite(CompraSuscripcion compra, string ruta) =>
        Permite(LicenciaEfectivaEmpresa.DesdeCompra(compra), ruta);

    public static bool Permite(LicenciaEfectivaEmpresa licencia, string ruta)
    {
        var clave = PermisosNavegacion.Normalizar(ruta);

        if (licencia.EstaSuspendida)
            return clave is "dashboard" or "mi-perfil" or "suscripciones" or "soporte" or "feedback";

        if (Basicas.Contains(clave)) return true;
        if (Consultorio.Contains(clave)) return licencia.PermiteConsultorio;
        if (Clinica.Contains(clave)) return licencia.PermiteClinica;
        if (clave == "hospitalizacion/fichas-complementarias") return licencia.PermiteHospital;

        if (clave == "petshop" || clave.StartsWith("petshop/", StringComparison.OrdinalIgnoreCase))
            return licencia.PermitePetshop;

        if (clave == "peluqueria" || clave.StartsWith("peluqueria/", StringComparison.OrdinalIgnoreCase))
            return licencia.PermitePeluqueria;

        if (EsRutaEBravus(clave))
            return licencia.PermiteEBravus;

        return licencia.EsHeredadoSinRestriccion;
    }

    public static bool EsRutaEBravus(string claveNormalizada) =>
        claveNormalizada == "contabilidad" ||
        claveNormalizada.StartsWith("contabilidad/", StringComparison.OrdinalIgnoreCase) ||
        claveNormalizada.StartsWith("compras/", StringComparison.OrdinalIgnoreCase) ||
        claveNormalizada is "farmacia" or "mi-caja" or "facturacion/configuracion/caja" or "facturacion/retenciones-generadas";
}
