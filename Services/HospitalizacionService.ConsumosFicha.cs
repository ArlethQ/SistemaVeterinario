using System.Globalization;
using System.Text.Json;
using Dapper;
using HosvetKardex.Web.Models;
using Microsoft.Data.SqlClient;

namespace HosvetKardex.Web.Services;

public partial class HospitalizacionService
{
    private sealed record AplicacionFicha(int Codigo, decimal Cantidad, string Unidad, int Hora, string Via);
    private sealed record SalidaFicha(string Aplicacion, string Origen, int IdRegistro, decimal Cantidad, bool SalidaPropia, int Codigo);
    private sealed record SalidaDisponible(string Origen, int IdRegistro, decimal Disponible);
    private sealed record LoteFicha(long IdLote, decimal Cantidad);
    private sealed record ProductoFicha(int Localidad, string DisplayName, string Unidad, decimal Precio);

    private const string BuscarProductoOrdenFichaSql = """
        SELECT CAST(sede.loc_id AS int) AS Localidad,
               ISNULL(p.NOMBRE, '') AS DisplayName,
               UPPER(LTRIM(ISNULL(RTRIM(p.UNIDAD_MEDIDA), ''))) AS Unidad,
               CAST(CASE WHEN ISNULL(p.VALOR_UNITARIO, 0) > 0 THEN p.VALOR_UNITARIO /
                   CASE WHEN p.FACTOR_CONVERSION_INVENTARIO > 1 THEN p.FACTOR_CONVERSION_INVENTARIO ELSE 1 END
                   ELSE ISNULL(e.costo_promedio, 0) END AS decimal(18,4)) AS Precio
        FROM dbo.vt_ordenAtencion o
        JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad AND ISNULL(sede.loc_estado, 'A') = 'A'
        JOIN dbo.PRODUCTO p ON p.CODIGO = @Codigo AND (
            p.IDEMPRESA = sede.idEmpresa OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (
                SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = sede.idEmpresa
            )))
        JOIN dbo.ECONTAX_INVENTARIO_EXISTENCIA e ON e.codigo_producto = p.CODIGO
            AND e.id_empresa = sede.idEmpresa AND e.id_sucursal = sede.idSucursal
        WHERE o.ordenAten_id = @IdOrden;
        """;

    private const string InsertarSalidaFicha = """
        INSERT INTO dbo.qvt_productosUtilizados (
            ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod, cantprod,
            usuario, localidad, proddescripcion, via, origen, iniciales, funcion, funcionario, estado, modulo, tipo
        ) VALUES (
            @OrdenId, @Nhcl, @Hora, @Fecha, @CodigoProd, @Precio, 0, @Indicaciones, @Cantidad,
            @Usuario, @Localidad, @Descripcion, @Via, 'E', 'HOSP', 'Hospitalización', @Funcionario, 'Vigente', 'FichaHospital', 'M'
        );
        """;

    private async Task<int> SincronizarConsumosFichaAsync(
        SqlConnection connection, SqlTransaction transaction, FichaHospitalizacionSheetDto sheet, int usuario)
    {
        var llave = new { sheet.IdOrden, sheet.Nhcl, sheet.Hoja };
        var estado = await connection.QuerySingleAsync<(bool Cerrada, bool Facturada)>("""
            SELECT CAST(CASE WHEN cierrehospi = 'S' THEN 1 ELSE 0 END AS bit),
                   CAST(CASE WHEN ordenaten_factura = 'S' AND ISNULL(ordenaten_numfacBC, '') NOT LIKE 'PROF-%' THEN 1 ELSE 0 END AS bit)
            FROM dbo.vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
            WHERE ordenAten_id = @IdOrden AND ordenAten_nhcl = @Nhcl;
            """, llave, transaction);
        if (estado.Cerrada) throw new InvalidOperationException("La ficha de hospitalización está cerrada.");

        var json = await connection.QuerySingleOrDefaultAsync<string>("""
            SELECT datos FROM dbo.hvt_ficha_hospitalizacion_detalle
            WHERE idorden = @IdOrden AND nhcl = @Nhcl AND hoja = @Hoja;
            """, llave, transaction);
        var anterior = json is null ? null : JsonSerializer.Deserialize<DetalleFichaHospitalizacion>(json);
        if (sheet.DetalleActualizado is not { } detalle)
        {
            if (anterior?.ProductosCatalogo.Count > 0)
                throw new InvalidOperationException("Abra la ficha actualizada para editar una hoja vinculada a inventario.");
            return 0;
        }
        if (detalle.Revision != (anterior?.Revision ?? 0))
            throw new InvalidOperationException("La hoja cambió en otra ventana. Vuelva a abrirla antes de guardar.");

        var salidas = (await connection.QueryAsync<SalidaFicha>("""
            SELECT c.Aplicacion, c.Origen, c.IdRegistro, c.Cantidad, c.SalidaPropia, d.Codigo
            FROM dbo.hvt_ficha_consumo c WITH (UPDLOCK, HOLDLOCK)
            CROSS APPLY (SELECT MAX(CodigoProducto) AS Codigo FROM dbo.vt_salidaClinicaLote
                         WHERE Origen = c.Origen AND IdRegistro = c.IdRegistro) d
            WHERE c.IdOrden = @IdOrden AND c.Nhcl = @Nhcl AND c.Hoja = @Hoja;
            """, llave, transaction)).ToLookup(x => x.Aplicacion);
        var codigos = detalle.ProductosCatalogo.Values.Distinct().ToArray();
        var sinInventario = codigos.Length == 0
            ? new HashSet<int>()
            : (await connection.QueryAsync<int>("""
                SELECT p.CODIGO
                FROM dbo.vt_ordenAtencion o
                JOIN dbo.vt_localidades sede ON sede.loc_id = o.ordenAten_idlocalidad
                JOIN dbo.PRODUCTO p ON (
                    p.IDEMPRESA = sede.idEmpresa OR (p.IDEMPRESA IS NULL AND p.IDUSUARIO IN (
                        SELECT 1000000 + loc_id FROM dbo.vt_localidades WHERE idEmpresa = sede.idEmpresa
                    )))
                WHERE o.ordenAten_id = @IdOrden AND p.CODIGO IN @Codigos
                  AND p.INVENTARIO = 0;
                """, new { sheet.IdOrden, Codigos = codigos }, transaction)).ToHashSet();
        var aplicaciones = ObtenerAplicacionesFicha(sheet, salidas.Select(x => x.Key).ToHashSet(), sinInventario);
        if (salidas.Any(s => aplicaciones.TryGetValue(s.Key, out var aplicacion) && s.Any(d => d.Codigo != aplicacion.Codigo)))
            throw new InvalidOperationException("Retire las marcas del producto anterior y guarde antes de registrar otro producto en la misma fila.");
        var retiradas = salidas.Where(x => !aplicaciones.ContainsKey(x.Key)).SelectMany(x => x).ToList();
        var nuevas = aplicaciones.Where(x => !salidas.Contains(x.Key)).ToList();
        if (estado.Facturada && (retiradas.Count > 0 || nuevas.Count > 0))
            throw new InvalidOperationException("Los consumos de una orden facturada se corrigen desde Facturación.");

        foreach (var salida in retiradas)
        {
            if (salida.SalidaPropia)
            {
                var lotes = (await connection.QueryAsync<LoteFicha>("""
                    SELECT IdLote, Cantidad - Devuelto - Merma AS Cantidad
                    FROM dbo.vt_salidaClinicaLote
                    WHERE Origen = @Origen AND IdRegistro = @IdRegistro AND Cantidad > Devuelto + Merma;
                    """, salida, transaction)).ToList();
                var localidad = await connection.ExecuteScalarAsync<int>("""
                    SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden;
                    """, llave, transaction);
                foreach (var lote in lotes)
                {
                    var ok = await connection.ExecuteScalarAsync<int>(FarmaciaService.DevolverSalidaClinicaSql,
                        new { salida.Origen, Registro = salida.IdRegistro, Lote = lote.IdLote, lote.Cantidad,
                            Localidad = localidad, Usuario = usuario, Merma = false, RevertirFicha = true }, transaction);
                    if (ok != 1)
                        throw new InvalidOperationException("No se pudo revertir la aplicación. Revise la devolución del lote en Farmacia.");
                }
            }
            await connection.ExecuteAsync("""
                DELETE dbo.hvt_ficha_consumo WHERE IdOrden = @IdOrden AND Nhcl = @Nhcl AND Hoja = @Hoja
                    AND Aplicacion = @Aplicacion AND Origen = @Origen AND IdRegistro = @IdRegistro;
                """, new { sheet.IdOrden, sheet.Nhcl, sheet.Hoja, salida.Aplicacion, salida.Origen, salida.IdRegistro }, transaction);
        }

        foreach (var (clave, aplicacion) in nuevas.OrderBy(x => x.Value.Codigo))
        {
            var producto = await connection.QueryFirstOrDefaultAsync<ProductoFicha>(BuscarProductoOrdenFichaSql,
                new { sheet.IdOrden, aplicacion.Codigo }, transaction);
            if (producto is null)
                throw new InvalidOperationException($"El producto #{aplicacion.Codigo} de la fila {clave} no tiene existencias registradas en la sucursal de la orden.");
            if (!string.IsNullOrEmpty(aplicacion.Unidad) && NormalizarUnidad(producto.Unidad) != aplicacion.Unidad)
                throw new InvalidOperationException($"La unidad de inventario de {producto.DisplayName} es {producto.Unidad}. Registre la cantidad en su unidad correspondiente.");

            var restante = aplicacion.Cantidad;
            var disponibles = await connection.QueryAsync<SalidaDisponible>("""
                SELECT d.Origen, d.IdRegistro,
                    SUM(d.Cantidad - d.Devuelto - d.Merma) - ISNULL(usado.Cantidad, 0) AS Disponible
                FROM dbo.vt_salidaClinicaLote d WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN dbo.hvt_cabMonitoreoMedBC m ON d.Origen = 'MON' AND m.id = d.IdRegistro
                LEFT JOIN dbo.qvt_productosUtilizados q ON d.Origen = 'QUI' AND q.id = d.IdRegistro
                OUTER APPLY (SELECT SUM(c.Cantidad) AS Cantidad FROM dbo.hvt_ficha_consumo c
                    WHERE c.Origen = d.Origen AND c.IdRegistro = d.IdRegistro) usado
                WHERE d.IdOrden = @IdOrden AND d.IdLocalidad = @Localidad AND d.CodigoProducto = @Codigo
                  AND d.IdEmpresa = (SELECT idEmpresa FROM dbo.vt_localidades WHERE loc_id = @Localidad)
                  AND ((m.grupo = 'ENTREGADO' AND ISNULL(m.estado, 'A') = 'A')
                    OR (q.modulo = 'EnfermeriaIng' AND ISNULL(q.estado, 'Vigente') IN ('Vigente','A')))
                GROUP BY d.Origen, d.IdRegistro, usado.Cantidad
                HAVING SUM(d.Cantidad - d.Devuelto - d.Merma) > ISNULL(usado.Cantidad, 0)
                ORDER BY d.Origen, d.IdRegistro;
                """, new { sheet.IdOrden, producto.Localidad, aplicacion.Codigo }, transaction);

            foreach (var salida in disponibles)
            {
                if (restante == 0) break;
                var cantidad = Math.Min(restante, salida.Disponible);
                await VincularSalidaAsync(clave, salida.Origen, salida.IdRegistro, cantidad, false);
                restante -= cantidad;
            }
            if (restante == 0) continue;

            var registro = await connection.ExecuteScalarAsync<int>(
                FarmaciaService.GuardarSalidaClinica(InsertarSalidaFicha, "QUI"), new
                {
                    OrdenId = sheet.IdOrden, sheet.Nhcl, producto.Localidad, Usuario = usuario,
                    CodigoProd = aplicacion.Codigo.ToString(CultureInfo.InvariantCulture),
                    Descripcion = producto.DisplayName, producto.Precio, producto.Unidad, Cantidad = restante, aplicacion.Via,
                    Hora = $"{aplicacion.Hora % 24:00}:00",
                    Fecha = sheet.Fecha.Date.AddDays(aplicacion.Hora <= 6 || aplicacion.Hora == 24 ? 1 : 0),
                    Indicaciones = $"Ficha de hospitalización #{sheet.Hoja}, {clave}",
                    Funcionario = _session.CurrentUser?.NombreCompleto ?? "Hospitalización"
                }, transaction);
            if (registro <= 0)
                throw new InvalidOperationException($"No se pudo descargar {restante:0.####} {producto.Unidad} de {producto.DisplayName}. Revise el stock disponible de la orden.");
            await VincularSalidaAsync(clave, "QUI", registro, restante, true);
        }

        var aplicacionesSinInv = ObtenerAplicacionesFicha(sheet, new HashSet<string>(), sinInventario, soloSinInventario: true);
        var prefijoSinInv = $"FichaHosp/{sheet.Hoja}/";
        var clavesActivasSinInv = aplicacionesSinInv.Keys.Select(k => $"{prefijoSinInv}{k}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (sinInventario.Count > 0 || anterior?.ProductosCatalogo.Count > 0)
        {
            var existentesSinInv = (await connection.QueryAsync<(int Id, string Clave)>("""
                SELECT id AS Id, ISNULL(claveConsumoFicha, '') AS Clave
                FROM dbo.qvt_productosUtilizados
                WHERE ordenId = @IdOrden AND nhcl = @Nhcl
                  AND modulo = 'FichaHospital'
                  AND ISNULL(observaciones, '') = '[SIN_INV]'
                  AND claveConsumoFicha LIKE @Prefijo;
                """, new { sheet.IdOrden, sheet.Nhcl, Prefijo = prefijoSinInv + "%" }, transaction)).ToList();

            foreach (var ex in existentesSinInv)
            {
                if (!clavesActivasSinInv.Contains(ex.Clave))
                {
                    await connection.ExecuteAsync("DELETE FROM dbo.qvt_productosUtilizados WHERE id = @Id;", new { ex.Id }, transaction);
                }
            }

            if (aplicacionesSinInv.Count > 0)
            {
                var localidadSinInv = await connection.ExecuteScalarAsync<int>(
                    "SELECT ordenAten_idlocalidad FROM dbo.vt_ordenAtencion WHERE ordenAten_id = @IdOrden;", llave, transaction);
                var codsSinInv = aplicacionesSinInv.Values.Select(v => v.Codigo).Distinct().ToArray();
                var metaSinInv = (await connection.QueryAsync<(int Codigo, string CodigoPrincipal, string Nombre, decimal Precio)>("""
                    SELECT p.CODIGO AS Codigo,
                           COALESCE(NULLIF(LTRIM(RTRIM(p.CODIGO_PRINCIPAL)), ''), CAST(p.CODIGO AS varchar(50))) AS CodigoPrincipal,
                           ISNULL(p.NOMBRE, 'Producto') AS Nombre,
                           CAST(CASE
                               WHEN ISNULL(p.VALOR_UNITARIO, 0) > 0 AND ISNULL(p.FACTOR_CONVERSION_INVENTARIO, 1) > 1
                                   THEN ROUND(p.VALOR_UNITARIO / p.FACTOR_CONVERSION_INVENTARIO, 4)
                               ELSE ISNULL(p.VALOR_UNITARIO, 0)
                           END AS decimal(18,4)) AS Precio
                    FROM dbo.PRODUCTO p
                    WHERE p.CODIGO IN @Codigos;
                    """, new { Codigos = codsSinInv }, transaction)).ToDictionary(x => x.Codigo);

                foreach (var (clave, aplicacion) in aplicacionesSinInv)
                {
                    if (!metaSinInv.TryGetValue(aplicacion.Codigo, out var meta)) continue;
                    var claveFull = $"{prefijoSinInv}{clave}";
                    var cant = aplicacion.Cantidad > 0 ? aplicacion.Cantidad : 1m;
                    await connection.ExecuteAsync("""
                        IF EXISTS (SELECT 1 FROM dbo.qvt_productosUtilizados WHERE ordenId = @IdOrden AND claveConsumoFicha = @ClaveFull)
                            UPDATE dbo.qvt_productosUtilizados
                            SET codigoprod = @CodigoProd, precioprod = @Precio, cantprod = @Cantidad,
                                proddescripcion = @Nombre, indicacionesprod = @Indicaciones, estado = 'Vigente', observaciones = '[SIN_INV]'
                            WHERE ordenId = @IdOrden AND claveConsumoFicha = @ClaveFull;
                        ELSE
                            INSERT INTO dbo.qvt_productosUtilizados (
                                ordenId, nhcl, hora, fecha, codigoprod, precioprod, stockprod, indicacionesprod,
                                cantprod, usuario, localidad, proddescripcion, via, origen, iniciales, funcion,
                                funcionario, estado, modulo, tipo, claveConsumoFicha, observaciones
                            ) VALUES (
                                @IdOrden, @Nhcl, @Hora, @Fecha, @CodigoProd, @Precio, 0, @Indicaciones,
                                @Cantidad, @Usuario, @Localidad, @Nombre, @Via, 'E', 'HO', 'Hospitalización',
                                @Funcionario, 'Vigente', 'FichaHospital', 'M', @ClaveFull, '[SIN_INV]'
                            );
                        """, new
                    {
                        sheet.IdOrden,
                        sheet.Nhcl,
                        ClaveFull = claveFull,
                        CodigoProd = meta.CodigoPrincipal,
                        meta.Precio,
                        meta.Nombre,
                        Cantidad = cant,
                        Hora = $"{aplicacion.Hora % 24:00}:00",
                        Fecha = sheet.Fecha.Date.AddDays(aplicacion.Hora <= 6 || aplicacion.Hora == 24 ? 1 : 0),
                        Indicaciones = $"Ficha de hospitalización #{sheet.Hoja}, {clave} (sin inventario)",
                        Usuario = usuario,
                        Localidad = localidadSinInv,
                        aplicacion.Via,
                        Funcionario = _session.CurrentUser?.NombreCompleto ?? "Hospitalización"
                    }, transaction);
                }
            }
        }
        return detalle.Revision + 1;

        Task VincularSalidaAsync(string clave, string origen, int registro, decimal cantidad, bool propia) =>
            connection.ExecuteAsync("""
                INSERT INTO dbo.hvt_ficha_consumo
                    (IdOrden, Nhcl, Hoja, Aplicacion, Origen, IdRegistro, Cantidad, SalidaPropia)
                VALUES (@IdOrden, @Nhcl, @Hoja, @Clave, @Origen, @Registro, @Cantidad, @Propia);
                """, new { sheet.IdOrden, sheet.Nhcl, sheet.Hoja, Clave = clave, Origen = origen,
                    Registro = registro, Cantidad = cantidad, Propia = propia }, transaction);
    }

    private static Dictionary<string, AplicacionFicha> ObtenerAplicacionesFicha(
        FichaHospitalizacionSheetDto sheet, HashSet<string> existentes, HashSet<int> sinInventario, bool soloSinInventario = false)
    {
        var detalle = sheet.DetalleActualizado!;
        var resultado = new Dictionary<string, AplicacionFicha>();
        foreach (var fila in sheet.Bloque1Medicacion)
            AgregarHoras($"Medicacion/{fila.Fila}", fila.GetValorHora, fila.Ml, string.Empty, fila.Via?.ToString(CultureInfo.InvariantCulture));
        foreach (var fila in sheet.Bloque2Alimentacion)
            AgregarHoras($"Alimentacion/{fila.Fila}", fila.GetValorHora, CantidadFicha(fila.Gr), string.Empty, null);

        foreach (var seccion in DetalleFichaHospitalizacion.Secciones.Where(s => s.Campos[0] is "Infusión" or "Fluido" or "Agua" or "Sonda" or "Vía"))
        {
            for (int fila = 0; fila < detalle.FilasDisponibles(seccion); fila++)
            {
                var clave = seccion.Clave(fila, 0);
                if (seccion.Campos[0] == "Infusión" && detalle.InfusionesBloqueadas.Contains(clave)) continue;
                if (!detalle.ProductosCatalogo.ContainsKey(clave) || detalle.Obtener(clave).Length == 0) continue;
                switch (seccion.Campos[0])
                {
                    case "Sonda":
                    case "Vía":
                        if (detalle.Obtener(seccion.Clave(fila, 1)).Length > 0)
                            Agregar(clave, 1, string.Empty, 0, null);
                        break;
                    case "Agua":
                        AgregarHoras(clave, hora => detalle.Obtener(seccion.Clave(fila, seccion.Campos.Length +
                            Array.IndexOf(Matriz24HorasBaseDto.HorasOrden, hora))),
                            CantidadFicha(detalle.Obtener(seccion.Clave(fila, 1))), string.Empty, null);
                        break;
                    default:
                        var colMlH = seccion.Campos[0] == "Infusión" ? 2 : 4;
                        var mlH = CantidadFicha(detalle.Obtener(seccion.Clave(fila, colMlH)));
                        for (int columna = seccion.Campos.Length; columna < seccion.Encabezados.Length; columna++)
                        {
                            var hora = Matriz24HorasBaseDto.HorasOrden[columna - seccion.Campos.Length];
                            var valor = detalle.Obtener(seccion.Clave(fila, columna));
                            if (valor.Length > 0)
                                Agregar($"{clave}/{hora}", CantidadFicha(valor) ?? mlH, string.Empty, hora, null, clave);
                        }
                        break;
                }
            }
        }
        return resultado;

        void AgregarHoras(string clave, Func<int, string?> valorHora, decimal? cantidad, string unidad, string? via)
        {
            if (!detalle.ProductosCatalogo.ContainsKey(clave)) return;
            foreach (int hora in Matriz24HorasBaseDto.HorasOrden)
                if (!string.IsNullOrWhiteSpace(valorHora(hora)))
                    Agregar($"{clave}/{hora}", cantidad, unidad, hora, via, clave);
        }

        void Agregar(string clave, decimal? cantidad, string unidad, int hora, string? via, string? claveProducto = null)
        {
            var codigo = detalle.ProductosCatalogo[claveProducto ?? clave];
            if (soloSinInventario)
            {
                if (!sinInventario.Contains(codigo)) return;
                resultado.Add(clave, new AplicacionFicha(codigo, cantidad is > 0 ? cantidad.Value : 1m,
                    unidad, hora, string.IsNullOrWhiteSpace(via) ? "-" : via));
                return;
            }
            if (!existentes.Contains(clave) && sinInventario.Contains(codigo)) return;
            if (!existentes.Contains(clave) && (cantidad is null or <= 0 || decimal.Round(cantidad.Value, 4) != cantidad.Value))
                throw new InvalidOperationException($"Indique la cantidad aplicada{(string.IsNullOrEmpty(unidad) ? "" : $" en {unidad}")} antes de guardar ({clave}).");
            resultado.Add(clave, new AplicacionFicha(codigo, cantidad ?? 0,
                unidad, hora, string.IsNullOrWhiteSpace(via) ? "-" : via));
        }
    }

    private static decimal? CantidadFicha(string? valor) =>
        decimal.TryParse(valor?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cantidad)
            ? cantidad : null;

    private static string NormalizarUnidad(string unidad) => unidad switch
    {
        "ML" or "MILILITRO" or "MILILITROS" => "ML",
        "G" or "GR" or "GRAMO" or "GRAMOS" => "G",
        "UN" or "UND" or "UNIDAD" or "UNIDADES" => "UNIDAD",
        _ => unidad
    };

    public async Task<(bool Exito, string Mensaje)> RegistrarInfusionCalculadoraAsync(
        int idOrden, int nhcl, int hoja,
        string nombreInfusion, decimal pesoKg,
        int? codigoFarmaco, string? nombreFarmaco, decimal volumenFarmacoMl,
        int? codigoDiluyente, string? nombreDiluyente, decimal volumenDiluyenteMl,
        decimal velocidadMlHora, decimal volumenFinalMl, string dosisTexto, decimal duracionHoras,
        int idUsuario)
    {
        if (idOrden <= 0 || nhcl <= 0)
            return (false, "No hay una orden activa seleccionada.");

        if (!_session.IsAuthenticated || _session.IdUser != idUsuario)
            return (false, "No se pudo verificar el usuario de la ficha.");

        var cs = _db.GetConnectionString();
        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            await AlcanceEmpresaClinica.ExigirOrdenAsync(_db, _session, idOrden, nhcl);
            var estado = await connection.QuerySingleAsync<(bool Cerrada, bool Facturada)>("""
                SELECT CAST(CASE WHEN cierrehospi = 'S' THEN 1 ELSE 0 END AS bit),
                       CAST(CASE WHEN ordenaten_factura = 'S' AND ISNULL(ordenaten_numfacBC, '') NOT LIKE 'PROF-%' THEN 1 ELSE 0 END AS bit)
                FROM dbo.vt_ordenAtencion WITH (UPDLOCK, HOLDLOCK)
                WHERE ordenAten_id = @IdOrden AND ordenAten_nhcl = @Nhcl;
                """, new { IdOrden = idOrden, Nhcl = nhcl }, transaction);

            if (estado.Cerrada)
                return (false, "La ficha de hospitalización está cerrada.");
            if (estado.Facturada)
                return (false, "La orden ya está facturada y no admite nuevos consumos.");

            if (pesoKg > 0)
            {
                var pesoRedondeado = Math.Round(pesoKg, 2);
                await connection.ExecuteAsync(
                    "UPDATE dbo.vt_pacientes SET tue_peso = @Peso WHERE mas_nhcl = @Nhcl;",
                    new { Peso = pesoRedondeado, Nhcl = nhcl }, transaction);

                await connection.ExecuteAsync("""
                    ;WITH UltimaFicha AS (
                        SELECT TOP 1 sec FROM dbo.vt_fichamedica WHERE med_orden = @IdOrden ORDER BY sec DESC
                    )
                    UPDATE f SET peso = @Peso
                    FROM dbo.vt_fichamedica f
                    INNER JOIN UltimaFicha u ON u.sec = f.sec;
                    """, new { Peso = pesoRedondeado, IdOrden = idOrden }, transaction);
            }
            var funcionario = _session.CurrentUser?.NombreCompleto ?? "Hospitalización";
            var ahora = DateTime.Now;
            var horaActual = ahora.ToString("HH:mm");
            var fechaHoy = ahora.Date;

            var items = new List<(int Codigo, decimal Cantidad, string Etiqueta)>();
            if (codigoFarmaco is > 0 && volumenFarmacoMl > 0)
                items.Add((codigoFarmaco.Value, Math.Round(volumenFarmacoMl, 4), $"Fármaco ({nombreFarmaco})"));
            if (codigoDiluyente is > 0 && volumenDiluyenteMl > 0)
                items.Add((codigoDiluyente.Value, Math.Round(volumenDiluyenteMl, 4), $"Diluyente ({nombreDiluyente})"));

            foreach (var item in items)
            {
                if (item.Cantidad <= 0) continue;

                var producto = await connection.QueryFirstOrDefaultAsync<ProductoFicha>(BuscarProductoOrdenFichaSql,
                    new { IdOrden = idOrden, item.Codigo }, transaction);

                if (producto is null)
                    throw new InvalidOperationException($"El producto {item.Etiqueta} no tiene inventario en la sucursal de la orden.");

                var indicaciones = $"Infusión: {nombreInfusion} · Ficha #{hoja} · {dosisTexto} · {velocidadMlHora:0.##} ml/h ({duracionHoras:0.##} h, vol. {volumenFinalMl:0.##} ml)";
                var registro = await connection.ExecuteScalarAsync<int>(
                    FarmaciaService.GuardarSalidaClinica(InsertarSalidaFicha, "QUI"), new
                    {
                        OrdenId = idOrden,
                        Nhcl = nhcl,
                        producto.Localidad,
                        Usuario = idUsuario,
                        CodigoProd = item.Codigo.ToString(CultureInfo.InvariantCulture),
                        Descripcion = producto.DisplayName,
                        producto.Precio,
                        producto.Unidad,
                        Cantidad = item.Cantidad,
                        Via = "IV",
                        Hora = horaActual,
                        Fecha = fechaHoy,
                        Indicaciones = indicaciones,
                        Funcionario = funcionario
                    }, transaction);

                if (registro <= 0)
                    throw new InvalidOperationException($"No hay suficientes existencias para descargar {item.Cantidad:0.####} {producto.Unidad} de {producto.DisplayName}.");
            }

            await transaction.CommitAsync();
            return (true, $"Infusión \"{nombreInfusion}\" creada y descargada correctamente.");
        }
        catch (Exception ex)
        {
            if (transaction.Connection is not null)
                await transaction.RollbackAsync();
            return (false, ex.Message);
        }
    }
}
