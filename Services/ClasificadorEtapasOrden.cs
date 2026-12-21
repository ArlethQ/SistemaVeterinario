using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services;

/// <summary>
/// Clasifica las órdenes por estado clínico. Lo comparten Recepción de órdenes y el asistente IA
/// para que ambos muestren siempre las mismas cantidades.
/// </summary>
public sealed class ClasificadorEtapasOrden(
    IReadOnlyCollection<OrdenAtencionResumenDto> ordenes,
    IReadOnlyCollection<OrdenHospitalizacionColaDto> colaHospCirugia,
    IReadOnlyCollection<OrdenActivaResumenDto> ordenesActivasCola,
    IReadOnlyDictionary<int, TiemposEtapasOrdenDto> tiemposEtapas)
{
    public string ObtenerEstadoClinico(OrdenAtencionResumenDto orden)
    {
        if (orden.Estado == "T") return "FINALIZADO";
        if (orden.Estado == "P" || orden.TieneAlta) return "PRE_ALTA";

        tiemposEtapas.TryGetValue(orden.IdOrden, out var tiempoRec);
        if (string.Equals(orden.Etapa, "Recuperacion", StringComparison.OrdinalIgnoreCase)
            || (tiempoRec?.InicioRecuperacion.HasValue == true && !tiempoRec.FinRecuperacion.HasValue))
            return "RECUPERACION";

        var cola = colaHospCirugia.FirstOrDefault(c => c.OrdenAtencionId == orden.IdOrden);
        if (cola != null)
        {
            if (cola.TieneAlta) return "PRE_ALTA";
            if (!cola.YaIngresado)
            {
                if (cola.RequiereCirugia) return "QUIROFANO_PENDIENTE";
                if (cola.RequiereHospitalizacion) return "HOSP_PENDIENTE";
            }
            else
            {
                if (cola.RequiereCirugia && !cola.TieneCirugiaFinalizada)
                    return cola.TieneCirugiaIniciada ? "CIRUGIA" : "PRE_CIRUGIA";
                if (cola.RequiereHospitalizacion)
                    return "HOSPITALIZACION";
                if (cola.RequiereCirugia)
                    return "PRE_ALTA";
            }
        }

        if (orden.TieneHospitalizacionActiva) return "HOSPITALIZACION";
        if (orden.TieneProtocoloQuirurgico) return "CIRUGIA";
        if (string.Equals(orden.Etapa, "Hospitalización", StringComparison.OrdinalIgnoreCase) || orden.TipoDespacho == 3)
            return "HOSP_PENDIENTE";
        if (string.Equals(orden.Etapa, "Quirófano", StringComparison.OrdinalIgnoreCase) || orden.TipoDespacho == 4)
            return "QUIROFANO_PENDIENTE";

        return orden.Estado switch
        {
            "A" => "ESPERA",
            "E" when orden.InicioTriaje.HasValue && !orden.FinTriaje.HasValue => "TRIAJE",
            "E" when orden.FinTriaje.HasValue && !orden.InicioConsulta.HasValue && !orden.EsProcedimiento => "ESPERA_CONSULTA",
            "E" => "CONSULTA",
            _ => "OTRO"
        };
    }

    private static OrdenAtencionResumenDto MapearDesdeCola(OrdenHospitalizacionColaDto c) => new()
    {
        IdOrden = c.OrdenAtencionId,
        Nhcl = c.Nhcl,
        Mascota = c.Paciente,
        Propietario = c.Cliente,
        Especie = c.Especie,
        Medico = c.Medico,
        Especialidad = c.Especialidad,
        Fecha = c.FechaOrden.Date,
        Hora = c.FechaOrden.ToString("dd/MM HH:mm"),
        Estado = c.Estado,
        Etapa = c.Etapa,
        TieneAlta = c.TieneAlta
    };

    private static OrdenAtencionResumenDto MapearDesdeActiva(OrdenActivaResumenDto a) => new()
    {
        IdOrden = a.OrdenAtencionId,
        Nhcl = a.Nhcl,
        Mascota = a.Paciente,
        Propietario = a.Cliente,
        Especie = a.Especie,
        IdMedico = a.IdMedico,
        Medico = a.Medico,
        Especialidad = a.Especialidad,
        EsProcedimiento = a.EsProcedimiento,
        Fecha = a.FechaOrden.Date,
        Hora = a.FechaOrden.ToString("dd/MM HH:mm"),
        Estado = a.Estado.Trim(),
        Etapa = a.Etapa
    };

    private string ClasificarOrdenActiva(OrdenActivaResumenDto a)
    {
        var est = a.Estado.Trim();
        tiemposEtapas.TryGetValue(a.OrdenAtencionId, out var t);

        if (est == "A")
        {
            if (t?.FinTriaje is not null && t.InicioConsulta is null && !a.EsProcedimiento)
                return "ESPERA_CONSULTA";
            return "ESPERA";
        }
        if (est == "E")
        {
            if (t?.InicioTriaje is not null && t.FinTriaje is null)
                return "TRIAJE";
            if (t?.FinTriaje is not null && t.InicioConsulta is null && !a.EsProcedimiento)
                return "ESPERA_CONSULTA";
            return "CONSULTA";
        }
        return "OTRO";
    }

    public List<OrdenAtencionResumenDto> FiltrarPorEtapa(string etapa)
    {
        if (etapa is "QUIROFANO_PENDIENTE" or "PRE_CIRUGIA" or "CIRUGIA" or "HOSP_PENDIENTE" or "HOSPITALIZACION")
        {
            IEnumerable<OrdenHospitalizacionColaDto> desdeCola = etapa switch
            {
                "QUIROFANO_PENDIENTE" => colaHospCirugia.Where(c => !c.YaIngresado && c.RequiereCirugia),
                "PRE_CIRUGIA" => colaHospCirugia.Where(c => c.YaIngresado && c.RequiereCirugia && !c.TieneCirugiaIniciada && !c.TieneCirugiaFinalizada),
                "CIRUGIA" => colaHospCirugia.Where(c => c.YaIngresado && c.RequiereCirugia && c.TieneCirugiaIniciada && !c.TieneCirugiaFinalizada),
                "HOSP_PENDIENTE" => colaHospCirugia.Where(c => !c.YaIngresado && c.RequiereHospitalizacion),
                "HOSPITALIZACION" => colaHospCirugia.Where(c => c.YaIngresado && c.RequiereHospitalizacion && (!c.RequiereCirugia || c.TieneCirugiaFinalizada)),
                _ => []
            };

            var lista = desdeCola.Select(MapearDesdeCola).ToList();
            var idsEnLista = lista.Select(x => x.IdOrden).ToHashSet();
            var idsEnCola = colaHospCirugia.Select(x => x.OrdenAtencionId).ToHashSet();

            foreach (var o in ordenes)
            {
                if (!idsEnLista.Contains(o.IdOrden) && !idsEnCola.Contains(o.IdOrden) && ObtenerEstadoClinico(o) == etapa)
                    lista.Add(o);
            }

            return lista.OrderBy(o => o.IdOrden).ToList();
        }

        if (etapa is "ESPERA" or "TRIAJE" or "ESPERA_CONSULTA" or "CONSULTA")
        {
            var lista = ordenes.Where(o => ObtenerEstadoClinico(o) == etapa).ToList();
            var idsEnLista = lista.Select(x => x.IdOrden).ToHashSet();
            var idsEnHoy = ordenes.Select(x => x.IdOrden).ToHashSet();
            var idsEnColaHosp = colaHospCirugia.Select(x => x.OrdenAtencionId).ToHashSet();

            foreach (var a in ordenesActivasCola)
            {
                if (!idsEnLista.Contains(a.OrdenAtencionId) && !idsEnHoy.Contains(a.OrdenAtencionId) && !idsEnColaHosp.Contains(a.OrdenAtencionId)
                    && ClasificarOrdenActiva(a) == etapa)
                {
                    lista.Add(MapearDesdeActiva(a));
                    idsEnLista.Add(a.OrdenAtencionId);
                }
            }

            return lista.OrderBy(o => o.IdOrden).ToList();
        }

        return ordenes.Where(o => ObtenerEstadoClinico(o) == etapa).OrderBy(o => o.IdOrden).ToList();
    }
}
