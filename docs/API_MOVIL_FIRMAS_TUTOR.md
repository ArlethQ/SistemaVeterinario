# E-ForPets — flujo de firmas del tutor (backend v2)

## Implementado

- En **Consentimientos y autorizaciones**, guarda el documento y pulsa **Enviar al tutor**. Selecciona Solo tutor (original sin firma médica), Médico y tutor (PDF médico validado), o Solo médico (informativo). Se congela el PDF exacto publicado con SHA-256; una misma copia y modalidad no duplica la solicitud.
- El listado móvil añade el contrato v2 y la bandera requiereFirmaMedico únicamente a las solicitudes publicadas. Las solicitudes anteriores conservan el requisito médico por defecto. Documentos anteriores conservan su consulta, sin habilitar acciones de firma por inferencia.
- La ruta `v2/pdf?versionDocumento=...` entrega la copia publicada, no un PDF regenerado. `v2/subir-escaneado` acepta un PDF completo o una imagen por página (JPEG/PNG), hasta 15 MiB en total; valida contenido y número de páginas. El estado pasa a `en_revision`, nunca a firmado automáticamente.
- La clínica descarga los adjuntos, aprueba o rechaza con observación. Se conserva cada intento, versión y evento en SQL. Las consultas móviles y revisiones se limitan a la empresa, sucursal, orden, vínculo, cuenta y mascota correspondientes.
- El perfil móvil `/api/movil/perfil/certificado/v2` permite consultar, guardar/reemplazar y eliminar el PKCS#12 del tutor sobre HTTPS. Verifica identificación de los vínculos activos, atributo serialNumber del sujeto X.500, clave privada, vigencia, cadena de confianza y revocación. El contenedor se cifra con Data Protection en un propósito específico por cuenta e identificador; no se guarda la contraseña. La eliminación exige inicio de sesión reciente. Se limitan los intentos de carga.
- Las rutas antiguas de firma y escaneo devuelven 410. Se eliminó el sello de tutor que podía confundirse con una firma digital y la selección del primer `.p12` disponible.
- Las tablas se crean de forma idempotente al acceder a los servicios. No se ejecutaron cambios contra una base de producción durante el desarrollo.

## Pendiente / bloqueado intencionalmente

- Renderizador de páginas del PDF exacto (no recrear el PDF mediante QuestPDF). `v2/preview` devuelve 501 para versiones existentes hasta integrar dicho renderizador. El móvil ofrece abrir/descargar el original.
- Firma digital del tutor: `firmaHabilitada=false`, `puedeFirmarElectronicamente=false` y la ruta de firma v2 devuelve 501. Hace falta confirmar una conexión HTTPS segura a API.Firma, un renderizador exacto y pruebas de firma incremental preservando la cadena y todas las firmas anteriores. No se envía un certificado personal ni su contraseña a la API HTTP.
- Valores predeterminados por plantilla, notificación automática de nuevas solicitudes y consulta visual del historial de versiones anteriores. El historial ya se conserva, la revisión web muestra la solicitud vigente y su último intento.
- Validar los formatos de identificación de certificados ecuatorianos reales: se acepta el serialNumber X.500 de 10 dígitos exactos; cualquier formato no reconocido se rechaza de forma segura.
- Validar en un entorno de pruebas con una base SQL Server, PKCS#12 autorizados, confianza de CA y conectividad OCSP/CRL. No publicar antes de realizar estas pruebas.

## Pruebas de aceptación

1. Publicar tres consentimientos: solo tutor sin firma médica, médico y tutor con PDF médico validado, y solo médico informativo. Confirmar que los dos primeros aparecen en Pendientes, y que los modos con médico rechazan un PDF sin su firma.
2. Descargar el original y comprobar su SHA-256 antes y después de recibir un escaneo. Subir PDF de una página incorrecta, foto cambiada de extensión, archivo de más de 15 MiB y solicitud de otro tutor: todos deben rechazarse. Enviar todas las páginas válidas y comprobar En revisión.
3. Rechazar con observación desde la orden, reenviar y aprobar. Confirmar el registro de ambos intentos y que el PDF médico fue preservado. Repetir simultáneamente el envío y verificar que solo se acepta uno.
4. Republicar una versión distinta. El móvil con una versión anterior no debe poder enviarla. Cambiar de empresa, sucursal o mascota y confirmar que no se accede al PDF/adjuntos de terceros.
5. Cargar un certificado correcto, uno ajeno, uno vencido, uno sin clave privada y una contraseña incorrecta. Confirmar errores funcionales y que la contraseña no queda persistida. Intentar sustituir/eliminar con ID obsoleto o eliminar con sesión antigua.
6. Verificar que las rutas antiguas no firman y que, mientras no exista integración segura, el móvil no habilita el botón de firma electrónica personal.
