# API Móvil de Peluquería (`e-ForPets`)

Todos los endpoints requieren `Authorization: Bearer <token_movil>` y respetan el vínculo activo (`idVinculo`).
Si la clínica no tiene el complemento **Peluquería** activo (plan *Hospital* o extra contratado), responden `403 Forbidden`.

---

## 1. Catálogo de servicios y precios
- `GET /api/movil/clinicas/{idVinculo}/peluqueria/servicios?buscar={opcional}`

## 2. Personal y horarios disponibles
- `GET /api/movil/clinicas/{idVinculo}/peluqueria/disponibilidad?idLocalidad={id}&idResponsable={opcional}&fecha={YYYY-MM-DD}&duracion={60}&nhcl={opcional}`
- Valida automáticamente cruces con **citas médicas**, **cirugías**, **bloqueos**, **otras peluquerías** y **la misma mascota**.

## 3. Estado en vivo (igual que Cirugía)
- `GET /api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria-activa`
- Devuelve `estadoClave`, `estadoEtiqueta`, `responsable`, `servicios`, `etapas` (`EN_ESPERA`, `PREPARANDO`, `EN_SERVICIO`, `LISTO_RETIRO`) con `estado: "completado" | "en_proceso" | "pendiente"` y `fotos` subidas por la clínica.

## 4. Foto de una orden
- `GET /api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria/ordenes/{idOrden}/fotos/{idFoto}`

## 5. Citas de peluquería
- `GET /api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria/citas`
- `POST /api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria/citas`
- `POST /api/movil/clinicas/{idVinculo}/mascotas/{nhcl}/peluqueria/citas/{idCita}/cancelar`

Las notificaciones automáticas de cambio de etapa (`PELUQUERIA_PREPARANDO`, `PELUQUERIA_EN_SERVICIO`, `PELUQUERIA_LISTO_RETIRO`) se emiten desde `GET /api/movil/clinicas/{idVinculo}/notificaciones`.
