# Configuración externa y rotación de credenciales

## Credenciales que deben rotarse

- Usuario y contraseña de SQL Server presentes anteriormente en configuración versionada.
- Credenciales de base de datos incluidas en `Web.config` del sistema WebForms, incluso las comentadas.
- Credenciales SMTP y OAuth históricas del sistema WebForms.
- Secreto de aplicación usado para envío por Microsoft Graph.
- Tokens, claves o usuarios de integración E-FACT.

La rotación debe realizarla el responsable de cada ambiente. No se intentó cambiar credenciales externas ni ejecutar operaciones contra producción.

## Configuración requerida

El repositorio mantiene vacíos los valores sensibles. Configurarlos mediante variables de entorno, Secret Manager o `appsettings.Local.json`, que está excluido de Git.

Claves esperadas:

- `ConnectionStrings__VeterinariaConnection`
- `GraphMail__TenantId`
- `GraphMail__ClientId`
- `GraphMail__ClientSecret`
- `GraphMail__SenderEmail`
- `Smtp__Usuario`
- `Smtp__Password`
- Configuración sensible de E-FACT según el ambiente autorizado.

No copiar secretos del sistema legado. Usar credenciales nuevas después de completar la rotación.

## Firmas clínicas al publicar

La publicación incluye las carpetas `App_Data/FirmasClinicas/Claves` y `App_Data/certs/path`. El perfil de carpeta conserva los archivos existentes en el destino. Si subes la publicación por FileZilla, copia los archivos sobre la instalación existente y conserva su carpeta `App_Data/FirmasClinicas`.

Para conservar las firmas aunque se reemplace toda la carpeta del sitio, configura `FirmaClinica__DirectorioDatos` con la ruta absoluta de una carpeta privada y persistente fuera del sitio. Para trasladar las firmas existentes, detén la aplicación, copia el contenido completo de la carpeta `App_Data/FirmasClinicas` del servidor a esa ruta, incluida `Claves`, y concede al proceso de IIS permisos de lectura y escritura en el destino antes de iniciar el sitio. Verifica el certificado desde **Mi perfil**.

En Windows, las claves de cifrado clínicas están vinculadas al equipo que las generó. Para usar en el servidor un certificado que solo está en el equipo local, cárgalo desde **Mi perfil** del sitio publicado.

## Estado de autenticación

- Sesión anónima por defecto y rutas internas protegidas antes de crear la página solicitada.
- Expiración por inactividad: 30 minutos.
- Límite de inicio de sesión: 5 intentos por usuario en una ventana de 15 minutos.
- Autorregistro deshabilitado: el legado administra cuentas desde el módulo de usuarios.
- Recuperación automática deshabilitada hasta disponer de correo configurable y almacenamiento seguro para tokens de un solo uso.
- El hash SHA-1 histórico sigue siendo una deuda de compatibilidad. No se cambió el esquema ni se inventó una columna para hashes modernos sin validar la base de pruebas.
