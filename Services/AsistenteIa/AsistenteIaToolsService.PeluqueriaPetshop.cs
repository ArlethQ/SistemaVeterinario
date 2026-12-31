using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HosvetKardex.Web.Models;

namespace HosvetKardex.Web.Services.AsistenteIa;

// Consultas de Peluquería y Petshop, con las mismas consultas que usan sus pantallas para que las cantidades coincidan.
public sealed partial class AsistenteIaToolsService
{
    private const int MaxFilasTienda = 8;
    /// <summary>Cierra el trámite de la cita médica: si no, la siguiente heredaba "baño" como motivo.</summary>
    internal const string EsOtraAgenda = "ES_DE_PELUQUERIA";

    // Propiedades y no campos: entre archivos de una clase parcial no se sabe qué campo estático se crea antes, y podían llegar vacías a la lista.
    private static OpenAiToolDefinition ToolPeluqueria => new()
    {
        Name = "consultar_peluqueria",
        Description = "Consulta la PELUQUERÍA de mascotas (baño, corte de pelo, uñas, spa): sus citas, horarios libres, órdenes y servicios con precio. Es una agenda distinta de la médica: úsala siempre que digan peluquería, baño, corte de pelo o un número PC-0000 o PEL-0000. Solo consulta: para agendar está `proponer_agendar_peluqueria`.",
        ParametersSchema = OpenAiClientService.ParseSchema("""
            {
              "type": "object",
              "properties": {
                "que": { "type": "string", "enum": ["citas", "horarios", "ordenes", "servicios"], "description": "'citas': agenda. 'horarios': horas libres de un día. 'ordenes': mascotas en atención, en qué etapa van y sus totales. 'servicios': qué se ofrece y cuánto cuesta." },
                "texto": { "type": "string", "description": "Mascota, tutor, responsable, número o nombre del servicio, solo si lo dijo." },
                "estado": { "type": "string", "enum": ["PROGRAMADA", "CONFIRMADA", "EN_ATENCION", "COMPLETADA", "CANCELADA", "EN_ESPERA", "PREPARANDO", "EN_SERVICIO", "LISTO_RETIRO", "ENTREGADO", "CANCELADO"], "description": "Solo si lo pidió. Citas: PROGRAMADA a CANCELADA. Órdenes: EN_ESPERA a CANCELADO." },
                "fechaInicio": { "type": "string", "description": "YYYY-MM-DD, para citas y horarios. Por defecto hoy." },
                "fechaFin": { "type": "string", "description": "YYYY-MM-DD, para citas." },
                "sucursal": { "type": "string", "description": "Nombre de la sucursal si la mencionó, o 'todas'." }
              },
              "required": ["que"]
            }
            """)
    };

    private static OpenAiToolDefinition ToolPetshop => new()
    {
        Name = "consultar_petshop",
        Description = "Consulta la tienda PETSHOP que ven los clientes en la app e-ForPets: los pedidos y los productos publicados. Úsala cuando digan petshop, tienda, pedidos o un número PET-0000. No crea ni cambia nada.",
        ParametersSchema = OpenAiClientService.ParseSchema("""
            {
              "type": "object",
              "properties": {
                "que": { "type": "string", "enum": ["pedidos", "productos"] },
                "texto": { "type": "string", "description": "Cliente, número de pedido o nombre del producto, solo si lo dijo." },
                "estado": { "type": "string", "enum": ["RESERVADO", "EN_PREPARACION", "LISTO_RETIRO", "EN_CAMINO", "FACTURADO", "CANCELADO", "PUBLICADOS", "NO_PUBLICADOS", "AGOTADOS"], "description": "Solo si lo pidió. Pedidos: RESERVADO a CANCELADO. Productos: PUBLICADOS (por defecto), NO_PUBLICADOS o AGOTADOS." },
                "sucursal": { "type": "string", "description": "Nombre de la sucursal si la mencionó, o 'todas' (solo pedidos)." }
              },
              "required": ["que"]
            }
            """)
    };

    internal bool PuedeVerPeluqueria(PermisosNavegacion permisos) => TieneAlgunPermiso(permisos, "peluqueria/citas", "peluqueria/ordenes");
    internal bool PuedeVerPetshop(PermisosNavegacion permisos) => TieneAlgunPermiso(permisos, "petshop/pedidos", "petshop/catalogo");

    [GeneratedRegex(@"^(?:(?:una?|la|el|para|cita|turno|de|en|hacerle)\s+)*(?:peluquer\w*|grooming|bano|banar\w*|corte de (?:pelo|unas)|cortar\w* (?:el pelo|las unas)|masaje|paquete completo|deslanad\w*|desenred\w*|cepillado(?! dental)|perfume)\b")]
    private static partial Regex RegexPidePeluqueria();

    private static bool EsDePeluqueria(string texto) => RegexPidePeluqueria().IsMatch(AsistenteIaKnowledgeCatalog.Normalizar(texto));

    /// <summary>La IA suele mandar "baño" o "peluquería" como motivo de una consulta médica.</summary>
    private static bool PidePeluqueria(JsonElement args) => LeerTexto(args, "atencion").Equals("peluqueria", StringComparison.OrdinalIgnoreCase)
        || EsDePeluqueria(LeerTexto(args, "motivo")) || EsDePeluqueria(LeerTexto(args, "especialidad"));

    private static decimal ConIva(decimal precio, decimal tarifa) => Math.Round(precio * (1 + tarifa / 100m), 2, MidpointRounding.AwayFromZero);

    /// <summary>"$4.60 con IVA ($4.00 + 15 %)". Con los tres datos por separado, la IA daba solo uno y decía "sin IVA" de lo que no lo paga.</summary>
    /// <param name="breve">En una lista no hace falta repetir en cada línea que no paga IVA.</param>
    internal static string PrecioEscrito(decimal precio, decimal tarifa, bool breve = false)
    {
        static string Dolares(decimal n) => $"${n.ToString("F2", CultureInfo.InvariantCulture)}";
        return tarifa > 0m ? $"{Dolares(ConIva(precio, tarifa))} con IVA ({Dolares(precio)} + {tarifa.ToString("0.##", CultureInfo.InvariantCulture)} %)" : $"{Dolares(precio)}{(breve ? string.Empty : ", no paga IVA")}";
    }

    private static string? NotaRecorte(int total) => total > MaxFilasTienda
        ? $"Son {MaxFilasTienda} de {total}: muestra máximo 5, di el total y que el resto se ve en la pantalla del botón." : null;

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarPeluqueriaAsync(JsonElement args, int idEmpresa, PermisosNavegacion permisos)
    {
        var que = LeerTexto(args, "que").ToLowerInvariant();
        string ruta = que == "ordenes" ? "peluqueria/ordenes" : "peluqueria/citas";
        if (que == "servicios" ? !PuedeVerPeluqueria(permisos) : !TieneAlgunPermiso(permisos, ruta))
            return RespuestaSinPermiso(que == "ordenes" ? "Tu usuario no tiene acceso a las órdenes de peluquería."
                : que == "servicios" ? "Tu usuario no tiene acceso a Peluquería." : "Tu usuario no tiene acceso a la agenda de peluquería.");

        var sucursal = ResolverSucursal(LeerTexto(args, "sucursal"), await ObtenerSucursalesPermitidasAsync());
        if (sucursal.Error is not null) return RespuestaError(sucursal.Error);
        if (!LeerFecha(LeerTexto(args, "fechaInicio"), out var inicio) || !LeerFecha(LeerTexto(args, "fechaFin"), out var fin))
            return RespuestaError("Las fechas deben tener el formato YYYY-MM-DD.");
        var texto = LeerTexto(args, "texto").TrimStart('#');
        var estado = LeerTexto(args, "estado").ToUpperInvariant();
        var enlaces = EnlaceA(ruta, permisos);

        return que switch
        {
            "citas" => await CitasPeluqueriaAsync(sucursal.Id, sucursal.Nombre, texto, estado, inicio, fin, enlaces),
            "horarios" => await HorariosPeluqueriaAsync(idEmpresa, sucursal.Id, sucursal.Nombre, texto, inicio, enlaces),
            "ordenes" => await OrdenesPeluqueriaAsync(sucursal.Id, sucursal.Nombre, texto, estado, enlaces),
            "servicios" => await ServiciosPeluqueriaAsync(idEmpresa, texto, enlaces),
            _ => RespuestaError("Indica en `que` si son citas, horarios, ordenes o servicios.")
        };
    }

    private async Task<ResultadoEjecucionToolIa> CitasPeluqueriaAsync(int? idSucursal, string sucursal, string texto, string estado,
        DateTime? inicio, DateTime? fin, List<EnlaceNavegacionIaDto> enlaces)
    {
        var hoy = DateTime.UtcNow.AddHours(-5).Date;
        // "¿Cuándo tiene cita Luna?": sin fecha y con un nombre se busca en todas.
        bool todas = inicio is null && fin is null && texto.Length > 0;
        var desde = todas ? new DateTime(2000, 1, 1) : inicio ?? fin ?? hoy;
        var hasta = todas ? new DateTime(2100, 1, 1) : fin ?? desde;
        if (hasta < desde) (desde, hasta) = (hasta, desde);

        var citas = (await peluqueriaService.ObtenerCitasAsync(idSucursal, desde, hasta))
            .Where(c => texto.Length == 0 || ContieneTexto(c.MascotaNombre, texto) || ContieneTexto(c.ClienteNombre, texto)
                || ContieneTexto(c.ResponsableNombre, texto) || ContieneTexto(c.ServiciosResumen, texto) || MismoTexto(c.FolioTexto, texto)).ToList();
        int canceladas = citas.Count(c => c.Estado == "CANCELADA");
        citas = citas.Where(c => estado.Length == 0 ? c.Estado != "CANCELADA" : c.Estado == estado).ToList();
        // Primero lo que viene; lo ya pasado, de lo más reciente a lo más antiguo.
        if (todas) citas = [.. citas.Where(c => c.FechaCita >= hoy), .. citas.Where(c => c.FechaCita < hoy).Reverse()];

        string cuando = todas ? "en todas las fechas" : desde != hasta ? $"del {FechaLarga(desde)} al {FechaLarga(hasta)}"
            : desde == hoy ? "para hoy" : $"para el {FechaLarga(desde)}";
        var payload = JsonSerializer.Serialize(new
        {
            agenda = "Peluquería (no es la agenda médica)",
            sucursal,
            fechas = cuando,
            totalCitas = citas.Count,
            canceladasNoIncluidas = estado.Length == 0 && canceladas > 0 ? canceladas : (int?)null,
            nota = NotaRecorte(citas.Count),
            citas = citas.Take(MaxFilasTienda).Select(c => new
            {
                cita = c.FolioTexto,
                fecha = c.FechaCita.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                hora = $"{c.HoraInicio} a {c.HoraFin}",
                mascota = c.MascotaNombre,
                tutor = c.ClienteNombre,
                responsable = c.ResponsableNombre,
                servicios = c.ServiciosResumen,
                estado = PeluqueriaService.EtiquetaEstadoCita(c.Estado),
                sucursal = idSucursal is null ? c.NombreSucursal : null,
                agendadaDesde = c.Origen == "MOVIL" ? "la app e-ForPets" : null,
                orden = c.OrdenFolioTexto.Length > 0 ? c.OrdenFolioTexto : null
            })
        }, JsonExpediente);
        if (citas.Count > 0 || texto.Length > 0) return new(payload, enlaces);
        string calificadas = estado.Length == 0 ? "" : $" en estado {PeluqueriaService.EtiquetaEstadoCita(estado).ToLowerInvariant()}";
        string anuladas = estado.Length > 0 ? "" : canceladas switch { 0 => "", 1 => " Hay una cancelada.", _ => $" Hay {canceladas} canceladas." };
        return new(payload, enlaces, null, $"No hay citas de peluquería{calificadas} {cuando} en {(idSucursal is null ? "ninguna sucursal" : sucursal)}.{anuladas}", EsAviso: true);
    }

    private async Task<ResultadoEjecucionToolIa> HorariosPeluqueriaAsync(int idEmpresa, int? idSucursal, string sucursal, string texto,
        DateTime? dia, List<EnlaceNavegacionIaDto> enlaces)
    {
        if (idSucursal is not int id) return RespuestaError("Los horarios se consultan de una sucursal a la vez. Pregunta de cuál.");
        var hoy = DateTime.UtcNow.AddHours(-5).Date;
        var fecha = dia ?? hoy;
        if (fecha < hoy) return RespuestaAviso("Esa fecha ya pasó. Dime un día desde hoy en adelante.");

        var personal = await peluqueriaService.ObtenerPersonalHabilitadoAsync(idEmpresa, id);
        if (personal.Count == 0)
            return RespuestaAviso($"No hay nadie habilitado para peluquería en {sucursal}. Un administrador lo habilita en Usuarios.", enlaces);
        var elegidos = texto.Length == 0 ? personal : personal.Where(p => ContieneTexto(p.Nombre, texto)).ToList();
        if (elegidos.Count == 0) elegidos = personal;

        var libres = new List<object>();
        foreach (var p in elegidos.Take(MaxFilasTienda))
        {
            var horas = (await peluqueriaService.ObtenerSlotsPeluqueriaAsync(idEmpresa, id, p.IdUsuario, fecha)).Where(s => s.Disponible).Select(s => s.HoraInicio).ToList();
            libres.Add(new { responsable = p.Nombre, horasDeInicioLibres = horas, nota = horas.Count == 0 ? "Sin horas libres ese día" : null });
        }
        return new(JsonSerializer.Serialize(new
        {
            agenda = "Peluquería",
            sucursal,
            dia = FechaLarga(fecha),
            nota = "Calculado para un turno de 60 minutos. Resume las horas seguidas como rango. Si quiere una, ofrécele prepararla: `proponer_agendar_peluqueria`.",
            libres
        }, JsonExpediente), enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> OrdenesPeluqueriaAsync(int? idSucursal, string sucursal, string texto, string estado,
        List<EnlaceNavegacionIaDto> enlaces)
    {
        var ordenes = await peluqueriaService.ObtenerOrdenesAsync(idSucursal, estado, texto);
        // Sin buscar una concreta ni un estado interesan las que siguen en atención, no las ya entregadas.
        bool soloActivas = texto.Length == 0 && estado.Length == 0;
        if (soloActivas) ordenes = ordenes.Where(o => PeluqueriaService.NormalizarEstadoOrden(o.Estado) is not ("ENTREGADO" or "CANCELADO")).ToList();
        var payload = JsonSerializer.Serialize(new
        {
            area = "Peluquería (no son órdenes médicas)",
            sucursal,
            alcance = soloActivas ? "Solo las que siguen en atención" : null,
            total = ordenes.Count,
            cantidadPorEtapa = ordenes.GroupBy(o => PeluqueriaService.EtiquetaEstadoOrden(o.Estado)).ToDictionary(g => g.Key, g => g.Count()),
            nota = NotaRecorte(ordenes.Count),
            ordenes = ordenes.Take(MaxFilasTienda).Select(o => new
            {
                orden = o.FolioTexto,
                fecha = o.FechaCreacion.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                mascota = o.MascotaNombre,
                tutor = o.ClienteNombre,
                etapa = PeluqueriaService.EtiquetaEstadoOrden(o.Estado),
                responsable = o.ResponsableNombre,
                advertencias = string.IsNullOrWhiteSpace(o.AlergiasAdvertencias) ? null : o.AlergiasAdvertencias,
                detalle = o.Items.Select(i => $"{i.Cantidad:0.##} × {i.NombreItem}"),
                totalConIva = o.Total,
                factura = o.Facturado ? o.NumeroFactura ?? "Facturada" : "Sin facturar",
                sucursal = idSucursal is null ? o.NombreSucursal : null
            })
        }, JsonExpediente);
        return ordenes.Count == 0 && texto.Length == 0
            ? new(payload, enlaces, null, $"No hay órdenes de peluquería {(soloActivas ? "en atención" : $"en estado {PeluqueriaService.EtiquetaEstadoOrden(estado).ToLowerInvariant()}")} en {(idSucursal is null ? "ninguna sucursal" : sucursal)}.", EsAviso: true)
            : new(payload, enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> ServiciosPeluqueriaAsync(int idEmpresa, string texto, List<EnlaceNavegacionIaDto> enlaces)
    {
        var todos = await peluqueriaService.ObtenerServiciosPeluqueriaEmpresaAsync(idEmpresa);
        // "baño de gato" debe encontrar BAÑO GATO: se comparan las palabras, no la frase.
        // Aquí "gato" sí importa, y PalabrasUtiles lo descarta.
        var palabras = AsistenteIaKnowledgeCatalog.Normalizar(texto).Split([' ', ',', '.', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 2 && p is not ("para" or "del" or "con" or "los" or "las" or "una" or "servicio" or "peluqueria")).ToList();
        var encontrados = palabras.Count == 0 ? todos : todos.Where(s => palabras.All(p => ContieneTexto(s.Nombre, p))).ToList();
        bool sinCoincidencia = encontrados.Count == 0 && todos.Count > 0;
        if (sinCoincidencia) encontrados = todos;
        const int maximo = 25; // Son pocos y cortos: mejor que la IA los tenga todos para comparar precios.
        return new(JsonSerializer.Serialize(new
        {
            area = "Servicios de peluquería",
            total = encontrados.Count,
            nota = "El precio ya viene escrito con su IVA: cópialo tal cual."
                + (sinCoincidencia ? " Ninguno se llama como lo escribió: dilo y ofrece los más parecidos." : "")
                + (encontrados.Count > 5 ? " Muestra los más útiles y di cuántos hay." : ""),
            servicios = encontrados.Take(maximo).Select(s => new
            {
                servicio = s.Nombre,
                precio = PrecioEscrito(s.PrecioUnitario, s.TarifaIva)
            })
        }, JsonExpediente), enlaces);
    }

    private async Task<ResultadoEjecucionToolIa> EjecutarConsultarPetshopAsync(JsonElement args, PermisosNavegacion permisos)
    {
        var que = LeerTexto(args, "que").ToLowerInvariant();
        if (que is not ("pedidos" or "productos")) return RespuestaError("Indica en `que` si son pedidos o productos.");
        string ruta = que == "pedidos" ? "petshop/pedidos" : "petshop/catalogo";
        if (!TieneAlgunPermiso(permisos, ruta))
            return RespuestaSinPermiso(que == "pedidos" ? "Tu usuario no tiene acceso a los pedidos de Petshop." : "Tu usuario no tiene acceso al catálogo de Petshop.");

        var sucursal = ResolverSucursal(LeerTexto(args, "sucursal"), await ObtenerSucursalesPermitidasAsync());
        if (sucursal.Error is not null) return RespuestaError(sucursal.Error);
        var texto = LeerTexto(args, "texto").TrimStart('#');
        var estado = LeerTexto(args, "estado").ToUpperInvariant();
        var enlaces = EnlaceA(ruta, permisos);
        string donde = sucursal.Id is null ? "ninguna sucursal" : sucursal.Nombre;

        if (que == "pedidos")
        {
            if (estado is "PUBLICADOS" or "NO_PUBLICADOS" or "AGOTADOS") estado = string.Empty;
            var pedidos = await petshopService.ObtenerPedidosWebAsync(sucursal.Id, estado, texto);
            var datos = JsonSerializer.Serialize(new
            {
                area = "Pedidos Petshop",
                sucursal = sucursal.Nombre,
                total = pedidos.Count,
                cantidadPorEstado = pedidos.GroupBy(p => PetshopService.EtiquetaEstado(p.Estado)).ToDictionary(g => g.Key, g => g.Count()),
                nota = NotaRecorte(pedidos.Count),
                pedidos = pedidos.Take(MaxFilasTienda).Select(p => new
                {
                    pedido = p.FolioTexto,
                    fecha = p.FechaCreacion.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    cliente = p.ClienteNombre,
                    estado = PetshopService.EtiquetaEstado(p.Estado),
                    entrega = p.ModalidadEntrega == "DOMICILIO" ? "A domicilio" : "Retiro en tienda",
                    pago = PetshopService.EtiquetaMetodoPago(p.MetodoPago),
                    detalle = p.Items.Select(i => $"{i.Cantidad:0.##} × {i.NombreProducto}"),
                    total = p.Total,
                    factura = p.NumeroFactura,
                    motivoCancelacion = p.MotivoCancelacion,
                    hechoDesde = p.Origen == "MOVIL" ? "la app e-ForPets" : "el sistema",
                    sucursal = sucursal.Id is null ? p.NombreSucursal : null
                })
            }, JsonExpediente);
            return pedidos.Count == 0 && texto.Length == 0
                ? new(datos, enlaces, null, $"No hay pedidos de Petshop{(estado.Length > 0 ? $" en estado {PetshopService.EtiquetaEstado(estado).ToLowerInvariant()}" : "")} en {donde}.", EsAviso: true)
                : new(datos, enlaces);
        }

        if (sucursal.Id is not int idLocalidad) return RespuestaError("El catálogo de Petshop es distinto en cada sucursal. Pregunta de cuál.");
        var filtro = estado is "NO_PUBLICADOS" or "AGOTADOS" ? estado : "PUBLICADOS";
        var productos = await petshopService.ObtenerCatalogoAdminAsync(idLocalidad, texto);
        // Un producto que se busca por su nombre se muestra aunque no esté publicado: suele ser justo lo que preguntan.
        var lista = (texto.Length > 0 && estado.Length == 0 ? productos : filtro switch
        {
            "NO_PUBLICADOS" => productos.Where(p => !p.Publicado),
            "AGOTADOS" => productos.Where(p => p.Publicado && p.OutOfStock),
            _ => productos.Where(p => p.Publicado)
        }).ToList();
        var catalogo = JsonSerializer.Serialize(new
        {
            area = "Catálogo de Petshop (lo que ve el cliente en la app)",
            sucursal = sucursal.Nombre,
            total = lista.Count,
            nota = "El precio ya viene escrito con su IVA: cópialo tal cual. Un producto sin publicar no lo ve el cliente. " + NotaRecorte(lista.Count),
            productos = lista.Take(MaxFilasTienda).Select(p => new
            {
                producto = p.Nombre,
                publicado = p.Publicado,
                precio = PrecioEscrito(p.PrecioUnitario, p.TarifaIva),
                stockDisponible = p.ManejaInventario ? Math.Round(p.StockDisponible, 2) : (decimal?)null,
                disponibilidad = p.AgotadoManual ? "Marcado como agotado a mano" : p.SinStockAutomatico ? "Agotado: sin stock" : "Disponible",
                entrega = PetshopService.EtiquetaModalidad(p.ModalidadEfectiva)
            })
        }, JsonExpediente);
        return lista.Count == 0 && texto.Length == 0
            ? new(catalogo, enlaces, null, filtro switch
            {
                "AGOTADOS" => $"No hay productos publicados agotados en el Petshop de {sucursal.Nombre}.",
                "NO_PUBLICADOS" => $"No hay productos sin publicar en el Petshop de {sucursal.Nombre}.",
                _ => $"Todavía no hay productos publicados en el Petshop de {sucursal.Nombre}."
            }, EsAviso: true)
            : new(catalogo, enlaces);
    }
}
