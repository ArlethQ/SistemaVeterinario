# API Móvil Petshop (`e-ForPets`)

Todos los endpoints requieren el header `Authorization: Bearer <token_movil>` y pertenecen al vínculo activo del cliente con la clínica (`idVinculo`).

Si la veterinaria no tiene habilitado el complemento **Petshop** en su plan (o está vencido), todos los endpoints responden `403 Forbidden`:
```json
{ "exito": false, "mensaje": "Esta veterinaria no tiene habilitado el módulo Petshop." }
```

---

## 1. Listar sucursales con Petshop activo
- `GET /api/movil/clinicas/{idVinculo}/petshop/sucursales`
- Devuelve modalidad (`TIENDA`, `DOMICILIO`, `AMBAS`), costo de envío, métodos de pago directos habilitados (`efectivo`, `tarjeta`, `transferencia`, `deuna`), datos bancarios/DeUna y notas.

## 2. Listar catálogo publicado de una sucursal
- `GET /api/movil/clinicas/{idVinculo}/petshop/productos?idLocalidad={id}&categoria={opcional}&buscar={opcional}`
- Incluye:
  - `manejaInventario`: `true` si controla stock en `ECONTAX_INVENTARIO_EXISTENCIA`.
  - `unidadMedida`: unidad base de inventario (ej. `ML`, `UNIDAD`, `G`).
  - `factorConversion`: cuántas unidades base contiene 1 paquete (`> 1` cuando el producto maneja presentación paquete/unidad).
  - `permiteElegirPresentacion`: `true` cuando `factorConversion > 1` (la app debe mostrar selector *Por paquete* / *Por `{unidadMedida}`*).
  - `precioUnitario` / `precioPaquete`: precio de 1 paquete completo.
  - `precioUnidadBase`: precio unitario calculado (`precioPaquete / factorConversion`, redondeado a 4 decimales).
  - `stockDisponible`: cantidad libre en unidades base (o `null` si no maneja inventario).
  - `paquetesDisponibles`: paquetes completos disponibles (`floor(stockDisponible / factorConversion)`), o `null` si no aplica.
  - `agotadoManual`: `true` si la clínica marcó manualmente *Out of Stock*.
  - `outOfStock`: `true` si está agotado manual **o** sin stock disponible.
  - `modalidadEntrega`: `TIENDA`, `DOMICILIO` o `AMBAS`.
  - `descripcion`: descripción exclusiva del Petshop.
  - `fotoUrl`: ruta protegida para descargar la foto (`GET .../foto?idLocalidad={id}`).

## 3. Foto de producto
- `GET /api/movil/clinicas/{idVinculo}/petshop/productos/{codigo}/foto?idLocalidad={id}`
- Devuelve el binario de imagen (`image/png`, `image/jpeg`, `image/webp`) con `Cache-Control: private, no-store`.

## 4. Mis pedidos
- `GET /api/movil/clinicas/{idVinculo}/petshop/pedidos`
- Lista los pedidos del cliente autenticado en esa clínica con estados: `RESERVADO`, `EN_PREPARACION`, `LISTO_RETIRO`, `EN_CAMINO`, `FACTURADO`, `CANCELADO`.
- Cada ítem de `items` incluye `unidadMedida`, `porPaquete`, `factorConversion`, `cantidad` (en la presentación elegida) y `cantidadBase` (equivalente en unidades base reservadas/descargadas).

## 5. Crear pedido (reserva stock sin caducidad)
- `POST /api/movil/clinicas/{idVinculo}/petshop/pedidos`
```json
{
  "idLocalidad": 2,
  "modalidadEntrega": "DOMICILIO",
  "direccionEntrega": "Av. Shyris y NNUU",
  "referenciaEntrega": "Edificio azul, piso 3",
  "metodoPago": "DEUNA",
  "observaciones": "Llamar al llegar",
  "items": [
    { "codigoProducto": 1234, "cantidad": 2, "porPaquete": true },
    { "codigoProducto": 8587, "cantidad": 3, "porPaquete": false }
  ]
}
```
- `porPaquete` (opcional): `true` compra por paquete completo (`cantidad * factorConversion` unidades base reservadas), `false` compra por unidad base (`unidadMedida`, usando `precioUnidadBase`). Si se omite (`null`), por defecto usa `true` cuando `factorConversion > 1` y `false` en caso contrario.
- Valida modalidad permitida, método de pago habilitado, que cada ítem esté publicado, no esté marcado como `Out of Stock` y tenga stock suficiente (si maneja inventario).
- Reserva el stock en `ECONTAX_INVENTARIO_EXISTENCIA.stock_reservado` **sin caducidad automática**. El stock real (`stock_actual`) se descarga únicamente al facturar el pedido en la clínica.

## 6. Cancelar pedido (libera stock al instante)
- `POST /api/movil/clinicas/{idVinculo}/petshop/pedidos/{idPedido}/cancelar`
```json
{ "motivo": "Ya no lo necesito" }
```
- Solo permitido si el pedido aún no ha sido `FACTURADO` ni `CANCELADO`.
- Libera inmediatamente toda la reserva de `stock_reservado` y registra `RESERVA_LIBERADA` en `ECONTAX_INVENTARIO_MOVIMIENTO`.
