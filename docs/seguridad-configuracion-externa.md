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
- `OpenAI__ApiKey` (asistente IA). `appsettings.Local.json` no se publica: el servidor necesita su propia clave. Sin ella, o si es inválida o la cuenta no tiene saldo, el usuario solo ve que el asistente no está disponible; el motivo queda en el registro del servidor.
- Configuración sensible de E-FACT según el ambiente autorizado.

No copiar secretos del sistema legado. Usar credenciales nuevas después de completar la rotación.

## Firmas clínicas al publicar

1. Aplica `Data/Migrations/20261209_CertificadosClinicos.sql` en la base de `ConnectionStrings__VeterinariaConnection`. La tabla guarda la referencia al archivo PKCS#12 y su contraseña cifrada por empresa, médico y entorno.
2. Si republicas sobrescribiendo archivos en Plesk o FileZilla, conserva `App_Data/FirmasClinicas` y todas sus subcarpetas en el servidor. Cuando IIS carece de un directorio de datos del usuario y de una ruta externa configurada, el sistema guarda los nuevos certificados y claves en `App_Data/FirmasClinicas/AlmacenCertificados/Production`. La identidad del sitio necesita permisos de lectura y escritura. Si tu proceso reemplaza todo el directorio del sitio, configura `FirmaClinica__DirectorioCertificados` con una ruta absoluta privada fuera del sitio.
3. Durante la primera actualización, conserva los datos anteriores y sus claves. Si ya configuraste `FirmaClinica__DirectorioDatos`, conserva esa ruta. Si usabas la ruta predeterminada, conserva `App_Data/FirmasClinicas` en la instalación. Al consultar el certificado en **Mi perfil** o al firmar, el sistema migra el archivo `.bin` si todavía puede descifrarlo. Si la clave anterior se perdió, el médico puede cargar su certificado original desde **Mi perfil**.

Sube por FileZilla desde la carpeta de salida configurada en `FolderProfile` y conserva `App_Data/FirmasClinicas` y `appsettings.Local.json` en el servidor. La publicación se detiene si la carpeta de salida contiene copias de esos datos provenientes de una publicación anterior.

En desarrollo local, cuando falta la configuración explícita, se usa `App_Data/FirmasClinicas/AlmacenCertificados/Development/<equipo>` dentro de la solución. Al abrir el certificado registrado, la aplicación puede recuperarlo junto con sus claves desde el AppData de Windows que usaba antes. Desarrollo y producción tienen registros separados en SQL Server aunque se conecten a la misma base. Las instancias de desarrollo de distintos equipos también quedan separadas. Para usar una firma en el publicado, el titular la registra desde **Mi perfil** del publicado. En Windows, las claves de cifrado están protegidas con DPAPI en el equipo que las generó. Conserva el equipo, la carpeta privada y la base al republicar. Un traslado a otro servidor requiere recuperar el certificado original o planificar una migración de claves.

`FirmaClinica__DirectorioDatos` sigue controlando la ubicación de los PDF clínicos firmados. Si IIS no dispone de un directorio de datos de usuario y falta `FirmaClinica__DirectorioCertificados`, el sitio usa `AlmacenCertificados` dentro de `FirmaClinica__DirectorioDatos` cuando esa ruta externa ya está configurada. También puede usar una subcarpeta clínica independiente de `FirmaInfoApi__RutaFirmasBase` si E-FACT tiene una ruta absoluta y privada fuera del sitio. Conserva estas carpetas y sus claves al actualizar el sitio.

## Estado de autenticación

- Sesión anónima por defecto y rutas internas protegidas antes de crear la página solicitada.
- Expiración por inactividad: 30 minutos.
- Límite de inicio de sesión: 5 intentos por usuario en una ventana de 15 minutos.
- Autorregistro deshabilitado: el legado administra cuentas desde el módulo de usuarios.
- Recuperación automática deshabilitada hasta disponer de correo configurable y almacenamiento seguro para tokens de un solo uso.
- Las cuentas existentes conservan el hash SHA-1 por compatibilidad. Las cuentas de superadministración guardan un hash PBKDF2 con sal mediante el gestor de contraseñas de ASP.NET Core Identity.

## Alta inicial de superadministración

Aplica la migración `Data/Migrations/20261209_Superadministradores.sql` a la base configurada en `VeterinariaConnection` antes de actualizar la aplicación. La migración requiere que la base ya tenga la estructura de `20261109_UnificarEmpresaVeterinariaContabilidad.sql`. Registra el rol y agrega el almacenamiento del hash de sus cuentas.

Desde el repositorio, ejecuta este comando con la conexión de esa misma base configurada.

```powershell
dotnet run --project HosvetKardex.Web.csproj --no-launch-profile -- --aprovisionar-superadministrador aquintana@numericasoftware.com "A. Quintana"
```

El comando solicita la contraseña sin mostrarla en pantalla. En una ejecución no interactiva, entrega la contraseña mediante el secreto `Superadministracion__ClaveInicial`. Retira ese secreto del entorno al terminar. Si el correo ya pertenece a una cuenta existente, el comando informa el conflicto y conserva la cuenta.

Al iniciar sesión, el superadministrador puede elegir un hospital y una sucursal activa o abrir **Inicio** desde el portal. El menú lateral de superadministración ofrece **Empresas** y **Superadministradores**, incluso cuando todavía no hay sucursales activas. Cada cuenta global tiene su propio correo y contraseña.
