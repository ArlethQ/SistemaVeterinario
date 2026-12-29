using System.Text.Json;
using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas/{idVinculo:int}")]
public sealed class MovilPeluqueriaController(
    MovilAccesoService movilAcceso,
    IPeluqueriaService peluqueriaService) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h &&
        h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : "";

    private async Task<IActionResult> EjecutarAsync(
        int idVinculo,
        int? nhcl,
        Func<MovilAccesoService.AlcanceMovil, Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl = "private, no-store";
        var (sesion, alcance) = await movilAcceso.AutorizarConsultaAsync(Token, idVinculo, nhcl);
        if (!sesion)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });
        if (alcance is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta veterinaria o mascota." });

        if (!await peluqueriaService.TieneModuloPeluqueriaActivoEmpresaAsync(alcance.IdEmpresa))
            return StatusCode(StatusCodes.Status403Forbidden,
                new { exito = false, mensaje = "Esta veterinaria no tiene habilitado el módulo de Peluquería." });

        return await accion(alcance);
    }

    [HttpGet("peluqueria/servicios")]
    public Task<IActionResult> Servicios(int idVinculo, [FromQuery] string? buscar = null) =>
        EjecutarAsync(idVinculo, null, async a =>
        {
            var servicios = await peluqueriaService.ObtenerServiciosPeluqueriaEmpresaAsync(a.IdEmpresa, buscar);
            return Ok(new
            {
                exito = true,
                mensaje = "OK",
                servicios = servicios.Select(s =>
                {
                    var valorIva = Math.Round(s.PrecioUnitario * s.TarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
                    return new
                    {
                        codigoProducto = s.CodigoProducto,
                        codigoPrincipal = s.CodigoPrincipal,
                        nombre = s.Nombre,
                        subcategoria = s.Subcategoria,
                        precioUnitario = s.PrecioUnitario,
                        tarifaIva = s.TarifaIva,
                        valorIva,
                        precioConIva = Math.Round(s.PrecioUnitario + valorIva, 2, MidpointRounding.AwayFromZero)
                    };
                })
            });
        });

    [HttpGet("peluqueria/disponibilidad")]
    public Task<IActionResult> Disponibilidad(
        int idVinculo,
        [FromQuery] int idLocalidad,
        [FromQuery] int? idResponsable = null,
        [FromQuery] DateTime? fecha = null,
        [FromQuery] int duracion = 60,
        [FromQuery] int? nhcl = null) =>
        EjecutarAsync(idVinculo, nhcl, async a =>
        {
            var personal = await peluqueriaService.ObtenerPersonalHabilitadoAsync(a.IdEmpresa, idLocalidad > 0 ? idLocalidad : null);
            var slots = idLocalidad > 0 && idResponsable is > 0 && fecha.HasValue
                ? await peluqueriaService.ObtenerSlotsPeluqueriaAsync(a.IdEmpresa, idLocalidad, idResponsable.Value, fecha.Value, duracion, nhcl)
                : [];
            return Ok(new
            {
                exito = true,
                mensaje = "OK",
                personal = personal.Select(p => new { id = p.IdUsuario, nombre = p.Nombre, rol = p.Rol }),
                slots = slots.Select(s => new { horaInicio = s.HoraInicio, horaFin = s.HoraFin, disponible = s.Disponible, motivo = s.Motivo })
            });
        });

    [HttpGet("mascotas/{nhcl:int}/peluqueria-activa")]
    public Task<IActionResult> PeluqueriaActiva(int idVinculo, int nhcl) =>
        EjecutarAsync(idVinculo, nhcl, async a =>
        {
            var ord = await peluqueriaService.ObtenerOrdenActivaMovilAsync(a.IdEmpresa, nhcl);
            if (ord is null)
                return Ok(new { exito = true, mensaje = "OK", peluqueria = (object?)null });

            string[] claves = ["EN_ESPERA", "PREPARANDO", "EN_SERVICIO", "LISTO_RETIRO"];
            string[] titulos = ["En espera", "Preparando para servicio", "En servicio", "Listo para retirar"];
            DateTime?[] fechas = [ord.FechaCreacion, ord.FechaPreparando, ord.FechaEnServicio ?? ord.FechaInicioBano ?? ord.FechaInicioCorte, ord.FechaListoRetiro];
            var estadoNorm = PeluqueriaService.NormalizarEstadoOrden(ord.Estado);
            int idx = Math.Clamp(Array.IndexOf(claves, estadoNorm), 0, claves.Length - 1);

            return Ok(new
            {
                exito = true,
                mensaje = "OK",
                peluqueria = new
                {
                    idOrden = ord.IdOrden,
                    folio = ord.FolioTexto,
                    estadoClave = claves[idx],
                    estadoEtiqueta = titulos[idx],
                    fecha = ord.FechaCreacion.ToString("dd/MM/yyyy"),
                    servicios = string.Join(", ", ord.Items.Where(i => i.TipoLinea == "SERVICIO").Select(i => i.NombreItem)),
                    responsable = ord.ResponsableNombre,
                    sucursal = ord.NombreSucursal,
                    notas = ord.NotasPeluquero ?? "",
                    subtotal = ord.Subtotal,
                    totalIva = ord.TotalIva,
                    total = ord.Total,
                    facturado = ord.Facturado,
                    numeroFactura = ord.NumeroFactura,
                    items = ord.Items.Select(i => new
                    {
                        idDetalle = i.IdDetalle,
                        tipoLinea = i.TipoLinea,
                        subtipo = i.SubtipoAplicacion,
                        nombre = i.NombreItem,
                        subcategoria = i.Subcategoria,
                        unidadMedida = i.UnidadMedida,
                        porPaquete = i.PorPaquete,
                        factorConversion = i.FactorConversion,
                        cantidad = i.Cantidad,
                        precioUnitario = i.PrecioUnitario,
                        tarifaIva = i.TarifaIva,
                        subtotal = i.Subtotal,
                        valorIva = i.ValorIva,
                        total = i.Total
                    }).ToList(),
                    etapas = claves.Select((clave, i) => new
                    {
                        clave,
                        titulo = titulos[i],
                        descripcion = titulos[i],
                        estado = i < idx ? "completado" : i == idx ? "en_proceso" : "pendiente",
                        fechaHoraTexto = fechas[i]?.ToString("dd/MM/yyyy HH:mm") ?? ""
                    }).ToList(),
                    fotos = ord.Fotos.Select(f =>
                    {
                        var tFoto = movilAcceso.CrearTokenRecursoMovil("peluqueria", idVinculo, a.IdEmpresa, f.IdFoto);
                        return new
                        {
                            idFoto = f.IdFoto,
                            etapa = f.Etapa,
                            descripcion = f.Descripcion,
                            fechaSubida = f.FechaSubida.ToString("dd/MM/yyyy HH:mm"),
                            url = $"/api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria/ordenes/{ord.IdOrden}/fotos/{f.IdFoto}?v={f.IdFoto}&t={Uri.EscapeDataString(tFoto)}"
                        };
                    }).ToList()
                }
            });
        });

    [HttpGet("mascotas/{nhcl:int}/peluqueria/ordenes/{idOrden:int}/fotos/{idFoto:int}")]
    public async Task<IActionResult> FotoOrden(int idVinculo, int nhcl, int idOrden, int idFoto, [FromQuery] string? t = null)
    {
        Response.Headers.CacheControl = "private, no-store";
        int idEmpresa;
        if (!string.IsNullOrWhiteSpace(t))
        {
            if (!movilAcceso.ValidarTokenRecursoMovil(t, "peluqueria", idVinculo, idFoto, out idEmpresa)
                || !await movilAcceso.VinculoRecursoMovilVigenteAsync(idVinculo,idEmpresa,nhcl))
                return Unauthorized();
            if (!await peluqueriaService.TieneModuloPeluqueriaActivoEmpresaAsync(idEmpresa))
                return StatusCode(StatusCodes.Status403Forbidden);
        }
        else
        {
            var (sesion, alcance) = await movilAcceso.AutorizarConsultaAsync(Token, idVinculo, nhcl);
            if (!sesion) return Unauthorized();
            if (alcance is null) return NotFound();
            if (!await peluqueriaService.TieneModuloPeluqueriaActivoEmpresaAsync(alcance.IdEmpresa))
                return StatusCode(StatusCodes.Status403Forbidden);
            idEmpresa = alcance.IdEmpresa;
        }

        var nombre = await peluqueriaService.ObtenerNombreFotoMovilAsync(idEmpresa, nhcl, idOrden, idFoto);
        var info = peluqueriaService.ResolverRutaFotoFisica(idEmpresa, idOrden, nombre);
        if (info is null) return NotFound();
        return PhysicalFile(info.Value.Ruta, info.Value.ContentType);
    }

    [HttpGet("mascotas/{nhcl:int}/peluqueria/citas")]
    public Task<IActionResult> Citas(int idVinculo, int nhcl) =>
        EjecutarAsync(idVinculo, nhcl, async a =>
        {
            var citas = await peluqueriaService.ObtenerCitasMovilAsync(a.IdEmpresa, a.PaCodigo, nhcl);
            var catalogo = citas.Any(c => !string.IsNullOrWhiteSpace(c.ServiciosIdsJson))
                ? (await peluqueriaService.ObtenerServiciosPeluqueriaEmpresaAsync(a.IdEmpresa)).ToDictionary(s => s.CodigoProducto, s => s)
                : new Dictionary<int, PeluqueriaServicioDto>();

            return Ok(new
            {
                exito = true,
                mensaje = "OK",
                citas = citas.Select(c =>
                {
                    decimal subEst = 0m, ivaEst = 0m;
                    if (!string.IsNullOrWhiteSpace(c.ServiciosIdsJson) && catalogo.Count > 0)
                    {
                        try
                        {
                            var ids = JsonSerializer.Deserialize<List<int>>(c.ServiciosIdsJson) ?? [];
                            foreach (var idServ in ids)
                            {
                                if (catalogo.TryGetValue(idServ, out var sv))
                                {
                                    var lineSub = Math.Round(sv.PrecioUnitario, 2, MidpointRounding.AwayFromZero);
                                    var lineIva = Math.Round(lineSub * sv.TarifaIva / 100m, 2, MidpointRounding.AwayFromZero);
                                    subEst += lineSub;
                                    ivaEst += lineIva;
                                }
                            }
                        }
                        catch { }
                    }

                    return new
                    {
                        idCita = c.IdCita,
                        folio = c.FolioTexto,
                        sucursal = c.NombreSucursal,
                        responsable = c.ResponsableNombre,
                        fecha = c.FechaCita.ToString("yyyy-MM-dd"),
                        horaInicio = c.HoraInicio,
                        horaFin = c.HoraFin,
                        duracionMinutos = c.DuracionMinutos,
                        servicios = c.ServiciosResumen,
                        estado = c.Estado,
                        estadoTexto = PeluqueriaService.EtiquetaEstadoCita(c.Estado),
                        observaciones = c.Observaciones,
                        subtotalEstimado = subEst,
                        ivaEstimado = ivaEst,
                        totalEstimado = Math.Round(subEst + ivaEst, 2, MidpointRounding.AwayFromZero)
                    };
                })
            });
        });

    public sealed record AgendarPeluqueriaMovilBody(
        int IdLocalidad,
        int IdResponsable,
        DateTime FechaCita,
        string HoraInicio,
        int DuracionMinutos,
        List<int>? ServiciosIds,
        string? Observaciones);

    public sealed record CancelarCitaBody(string? Motivo);

    [HttpPost("mascotas/{nhcl:int}/peluqueria/citas")]
    public Task<IActionResult> AgendarCita(int idVinculo, int nhcl, [FromBody] AgendarPeluqueriaMovilBody body) =>
        EjecutarAsync(idVinculo, nhcl, async a =>
        {
            var req = new PeluqueriaCrearCitaRequest
            {
                IdLocalidad = body.IdLocalidad,
                Nhcl = nhcl,
                IdResponsable = body.IdResponsable,
                FechaCita = body.FechaCita,
                HoraInicio = body.HoraInicio,
                DuracionMinutos = body.DuracionMinutos > 0 ? body.DuracionMinutos : 60,
                ServiciosIds = body.ServiciosIds ?? [],
                Observaciones = body.Observaciones,
                Origen = "MOVIL"
            };
            var res = await peluqueriaService.CrearCitaAsync(a.IdEmpresa, req, idUsuarioCreo: null, idClienteForzado: a.PaCodigo);
            return res.Exito
                ? Ok(new { exito = true, mensaje = res.Mensaje, idCita = res.Id, folio = res.FolioTexto })
                : Conflict(new { exito = false, mensaje = res.Mensaje });
        });

    [HttpPost("mascotas/{nhcl:int}/peluqueria/citas/{idCita:int}/cancelar")]
    public Task<IActionResult> CancelarCita(int idVinculo, int nhcl, int idCita, [FromBody] CancelarCitaBody? body) =>
        EjecutarAsync(idVinculo, nhcl, async a =>
        {
            var res = await peluqueriaService.CambiarEstadoCitaAsync(idCita, "CANCELADA", body?.Motivo ?? "Cancelada por el cliente", a.IdEmpresa, a.PaCodigo);
            return res.Exito ? Ok(new { exito = true, mensaje = res.Mensaje }) : Conflict(new { exito = false, mensaje = res.Mensaje });
        });
}
