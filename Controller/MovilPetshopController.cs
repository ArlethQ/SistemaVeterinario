using HosvetKardex.Web.Models;
using HosvetKardex.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HosvetKardex.Web.Controller;

[ApiController]
[AllowAnonymous]
[Route("api/movil/clinicas/{idVinculo:int}/petshop")]
public sealed class MovilPetshopController(
    MovilAccesoService movilAcceso,
    IPetshopService petshopService) : ControllerBase
{
    private string Token => Request.Headers.Authorization.ToString() is string h &&
        h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h["Bearer ".Length..].Trim() : "";

    private async Task<IActionResult> EjecutarAsync(
        int idVinculo,
        Func<MovilAccesoService.AlcanceMovil, Task<IActionResult>> accion)
    {
        Response.Headers.CacheControl = "private, no-store";
        var (sesion, alcance) = await movilAcceso.AutorizarConsultaAsync(Token, idVinculo, null);
        if (!sesion)
            return Unauthorized(new { exito = false, mensaje = "Tu sesión ha expirado. Inicia sesión nuevamente." });
        if (alcance is null)
            return NotFound(new { exito = false, mensaje = "No tienes acceso a esta veterinaria." });

        if (!await petshopService.TieneModuloPetshopActivoEmpresaAsync(alcance.IdEmpresa))
            return StatusCode(StatusCodes.Status403Forbidden,
                new { exito = false, mensaje = "Esta veterinaria no tiene habilitado el módulo Petshop." });

        return await accion(alcance);
    }

    [HttpGet("sucursales")]
    public Task<IActionResult> Sucursales(int idVinculo) => EjecutarAsync(idVinculo, async a =>
    {
        var lista = await petshopService.ObtenerSucursalesMovilAsync(a.IdEmpresa);
        return Ok(new
        {
            exito = true,
            mensaje = "OK",
            sucursales = lista.Select(s => new
            {
                idLocalidad = s.IdLocalidad,
                nombre = s.NombreSucursal,
                direccion = s.DireccionSucursal,
                telefono = s.TelefonoSucursal,
                modalidadEntrega = s.ModalidadEntrega,
                costoEnvio = s.CostoEnvio,
                metodosPago = new
                {
                    efectivo = s.PermiteEfectivo,
                    tarjeta = s.PermiteTarjeta,
                    transferencia = s.PermiteTransferencia,
                    deuna = s.PermiteDeuna
                },
                datosTransferencia = s.DatosTransferencia,
                datosDeuna = s.DatosDeuna,
                observaciones = s.ObservacionesTienda,
                cantidadPublicados = s.CantidadPublicados
            })
        });
    });

    [HttpGet("productos")]
    public Task<IActionResult> Productos(
        int idVinculo,
        [FromQuery] int idLocalidad,
        [FromQuery] int? categoria = null,
        [FromQuery] string? buscar = null) => EjecutarAsync(idVinculo, async a =>
    {
        if (idLocalidad <= 0)
            return BadRequest(new { exito = false, mensaje = "Indica la sucursal (idLocalidad)." });

        var productos = await petshopService.ObtenerCatalogoMovilAsync(a.IdEmpresa, idLocalidad, buscar, categoria);
        return Ok(new
        {
            exito = true,
            mensaje = "OK",
            productos = productos.Select(p => new
            {
                codigoProducto = p.CodigoProducto,
                codigoPrincipal = p.CodigoPrincipal,
                nombre = p.Nombre,
                idCategoria = p.IdCategoria,
                categoria = p.Categoria,
                subcategoria = p.Subcategoria,
                unidadMedida = p.UnidadMedida,
                factorConversion = p.FactorConversion,
                permiteElegirPresentacion = p.TienePresentacionPaquete,
                precioUnitario = p.PrecioUnitario,
                precioPaquete = p.PrecioUnitario,
                precioUnidadBase = p.PrecioUnidadBase,
                tarifaIva = p.TarifaIva,
                manejaInventario = p.ManejaInventario,
                stockDisponible = p.ManejaInventario ? p.StockDisponible : (decimal?)null,
                paquetesDisponibles = p.ManejaInventario && p.TienePresentacionPaquete ? p.PaquetesDisponiblesEnteros : (decimal?)null,
                agotadoManual = p.AgotadoManual,
                outOfStock = p.OutOfStock,
                modalidadEntrega = p.ModalidadEfectiva,
                descripcion = p.DescripcionPetshop,
                fotoUrl = string.IsNullOrWhiteSpace(p.FotoNombre)
                    ? null
                    : $"/api/movil/clinicas/{idVinculo}/petshop/productos/{p.CodigoProducto}/foto?idLocalidad={idLocalidad}&v={Uri.EscapeDataString(p.FotoNombre)}&t={Uri.EscapeDataString(movilAcceso.CrearTokenRecursoMovil("petshop", idVinculo, a.IdEmpresa, p.CodigoProducto))}"
            })
        });
    });

    [HttpGet("productos/{codigo:int}/foto")]
    public async Task<IActionResult> FotoProducto(int idVinculo, int codigo, [FromQuery] int idLocalidad, [FromQuery] string? t = null)
    {
        Response.Headers.CacheControl = "private, no-store";
        if (idLocalidad <= 0) return NotFound();

        int idEmpresa;
        if (!string.IsNullOrWhiteSpace(t))
        {
            if (!movilAcceso.ValidarTokenRecursoMovil(t, "petshop", idVinculo, codigo, out idEmpresa)
                || !await movilAcceso.VinculoRecursoMovilVigenteAsync(idVinculo,idEmpresa))
                return Unauthorized();
            if (!await petshopService.TieneModuloPetshopActivoEmpresaAsync(idEmpresa))
                return StatusCode(StatusCodes.Status403Forbidden);
        }
        else
        {
            var (sesion, alcance) = await movilAcceso.AutorizarConsultaAsync(Token, idVinculo, null);
            if (!sesion) return Unauthorized();
            if (alcance is null) return NotFound();
            if (!await petshopService.TieneModuloPetshopActivoEmpresaAsync(alcance.IdEmpresa))
                return StatusCode(StatusCodes.Status403Forbidden);
            idEmpresa = alcance.IdEmpresa;
        }

        var nombre = await petshopService.ObtenerFotoNombreProductoMovilAsync(idEmpresa, idLocalidad, codigo);
        var archivo = petshopService.ResolverRutaFotoFisica(idEmpresa, nombre);
        if (archivo is null) return NotFound();
        return PhysicalFile(archivo.Value.Ruta, archivo.Value.ContentType);
    }

    [HttpGet("pedidos")]
    public Task<IActionResult> MisPedidos(int idVinculo) => EjecutarAsync(idVinculo, async a =>
    {
        var pedidos = await petshopService.ObtenerPedidosMovilAsync(a.IdEmpresa, a.PaCodigo);
        return Ok(new
        {
            exito = true,
            mensaje = "OK",
            pedidos = pedidos.Select(p => new
            {
                idPedido = p.IdPedido,
                folio = p.FolioTexto,
                idLocalidad = p.IdLocalidad,
                sucursal = p.NombreSucursal,
                modalidadEntrega = p.ModalidadEntrega,
                direccionEntrega = p.DireccionEntrega,
                referenciaEntrega = p.ReferenciaEntrega,
                metodoPago = p.MetodoPago,
                costoEnvio = p.CostoEnvio,
                subtotal = p.Subtotal,
                totalIva = p.TotalIva,
                total = p.Total,
                estado = p.Estado,
                estadoTexto = PetshopService.EtiquetaEstado(p.Estado),
                observaciones = p.ObservacionesCliente,
                motivoCancelacion = p.MotivoCancelacion,
                canceladoPor = p.CanceladoPor,
                numeroFactura = p.NumeroFactura,
                fechaCreacion = p.FechaCreacion,
                fechaFacturado = p.FechaFacturado,
                items = p.Items.Select(d => new
                {
                    idDetalle = d.IdDetalle,
                    codigoProducto = d.CodigoProducto,
                    codigoPrincipal = d.CodigoPrincipal,
                    nombre = d.NombreProducto,
                    unidadMedida = d.UnidadMedida,
                    porPaquete = d.PorPaquete,
                    factorConversion = d.FactorConversion,
                    cantidad = d.Cantidad,
                    cantidadBase = d.CantidadBase,
                    precioUnitario = d.PrecioUnitario,
                    tarifaIva = d.TarifaIva,
                    subtotal = d.Subtotal,
                    valorIva = d.ValorIva,
                    total = d.Total,
                    estadoLinea = d.EstadoLinea
                })
            })
        });
    });

    public sealed record CrearPedidoMovilBody(
        int IdLocalidad,
        string ModalidadEntrega,
        string? DireccionEntrega,
        string? ReferenciaEntrega,
        string MetodoPago,
        string? Observaciones,
        List<CrearPedidoMovilItem> Items);

    public sealed record CrearPedidoMovilItem(int CodigoProducto, decimal Cantidad, bool? PorPaquete = null);
    public sealed record CancelarPedidoMovilBody(string? Motivo);

    [HttpPost("pedidos")]
    public Task<IActionResult> CrearPedido(int idVinculo, [FromBody] CrearPedidoMovilBody body) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var req = new PetshopCrearPedidoRequest
            {
                IdLocalidad = body.IdLocalidad,
                IdCliente = a.PaCodigo,
                ModalidadEntrega = body.ModalidadEntrega,
                DireccionEntrega = body.DireccionEntrega,
                ReferenciaEntrega = body.ReferenciaEntrega,
                MetodoPago = body.MetodoPago,
                ObservacionesCliente = body.Observaciones,
                Origen = "MOVIL",
                Items = (body.Items ?? []).Select(i => new PetshopCrearPedidoItemRequest
                {
                    CodigoProducto = i.CodigoProducto,
                    Cantidad = i.Cantidad,
                    PorPaquete = i.PorPaquete
                }).ToList()
            };

            var res = await petshopService.CrearPedidoAsync(a.IdEmpresa, req, idUsuarioCreo: null);
            return res.Exito
                ? Ok(new { exito = true, mensaje = res.Mensaje, idPedido = res.IdPedido, folio = res.FolioTexto })
                : BadRequest(new { exito = false, mensaje = res.Mensaje });
        });

    [HttpPost("pedidos/{idPedido:int}/cancelar")]
    public Task<IActionResult> CancelarPedido(int idVinculo, int idPedido, [FromBody] CancelarPedidoMovilBody? body) =>
        EjecutarAsync(idVinculo, async a =>
        {
            var res = await petshopService.CancelarPedidoAsync(
                idPedido,
                canceladoPor: "CLIENTE",
                motivo: body?.Motivo,
                idEmpresaForzada: a.IdEmpresa,
                idClienteForzado: a.PaCodigo,
                idUsuario: 1);

            return res.Exito
                ? Ok(new { exito = true, mensaje = res.Mensaje, idPedido = res.IdPedido, folio = res.FolioTexto })
                : BadRequest(new { exito = false, mensaje = res.Mensaje });
        });
}
