# Cuentas demo en e-ForVets (misma instalación)

El superadministrador entra en Cuentas demo, selecciona duración y módulos,
crea una cuenta y comparte la invitación desde la pantalla. Las solicitudes
públicas se reciben desde la landing. Las credenciales y expiraciones se
guardan en VT_DEMO_CUENTA mediante VeterinariaConnection de la instalación
existente; no se requiere otro SQL Server ni otra URL. La tabla se crea si
no existe y no altera las tablas de usuarios, empresas o facturación.

La cuenta activa inicia en /demo-acceso y usa una sesión independiente y
protegida. No puede entrar a los módulos reales con sus credenciales.
Los datos clínicos/contables de la demo son simulados en memoria, no se
guardan en los registros operativos, no emiten al SRI ni realizan pagos.
La invitación es de un uso y vale 48 horas; las pruebas empiezan en la
activación y se revocan al desactivar o vencer. El enlace manual usa
la URL actual; los enlaces localhost solo sirven en la máquina local.
Publicar únicamente tras comprobar los permisos y flujo demo con datos
ficticios en una base de pruebas. No ejecutar PrepararDemoComercial.sql
en la base normal; corresponde a la antigua instalación independiente.

## Configuración individual de las vistas y de la duración

- El superadministrador elige vistas principales agrupadas por los módulos del
  menú de demostración; únicamente se conceden las vistas seleccionadas.
- Inicio siempre está autorizado. Se excluyen configuraciones de credenciales,
  compra de documentos, acceso móvil real y descargas del SRI.
- El catálogo de vistas, menú y rutas directas comparten la definición
  DemoCatalogoVistas. No se asignan roles de producción.
- VT_DEMO_CUENTA agrega automáticamente DuracionMinutos y VistasJson de
  forma idempotente. Las cuentas anteriores conservan su duración y permisos.
- La duración admite días, horas y minutos. El vencimiento se calcula en UTC
  desde la activación y se presenta en hora Ecuador. Editar la duración de una
  cuenta activa recalcula respecto de la activación original; no reinicia el plazo.
- Los permisos se verifican al restaurar la sesión y al interactuar en una
  ruta demo; el menú y las rutas no habilitadas se restringen.
- Las pantallas usan componentes y estilos de e-ForVets, con operaciones y
  registros ficticios. No sustituyen las vistas de producción conectadas a SQL.

La casilla de cada vista indica el permiso efectivo para esa cuenta. Desmarcar y guardar la vista retira el acceso sin importar las relaciones con otras vistas. Dashboard es la única excepción. La sesión abierta revalida al interactuar y se refresca periódicamente sin recargar los datos ficticios.

## Reutilización de la interfaz de producción

Dashboard, Recordatorios, Apuntes a historias, Expediente de fichas y Carnet preventivo
renderizan los componentes Razor de producción; se retiran sus copias.
Los parámetros Demo* llegan desde la vista demo autorizada. Los datos y operaciones
se manejan en memoria, los enlaces permanecen bajo /demo, los folios son ficticios y
los PDF de expediente usan la exportación de pruebas. Los borradores operativos,
alertas de producción y eventos de sesión real no se montan en estas vistas demo.

Las demás vistas aún tienen adaptaciones de demo que deben migrarse de la misma
forma. El generador CSS conserva los estilos de esas adaptaciones solamente.
### Acceso e invitaciones

El correo registrado es el identificador de acceso predeterminado, incluso para
cuentas antiguas. El superadministrador puede asignar además un nombre de usuario
único al crear la cuenta. Las cuentas anteriores conservan sus alias originales.
El código QR se genera localmente (QRCoder) con el mismo enlace de activación:
vence a las 48 horas, es de un solo uso y nunca contiene la contraseña.
No se utiliza un proveedor externo para generar ni almacenar el QR.

### Segunda migración de vistas originales

Se reutilizan Seguimiento clínico, Pausa de seguridad, el buscador de órdenes
clínicas, los catálogos clínicos y Bitácora de auditoría, así como Libro Diario,
Libro Mayor, Balance de comprobación, Balance general, Estado de resultados,
Flujo de efectivo, categorías y reportes de activos fijos e intangibles.
Cada adaptador recibe datos en memoria y conserva los permisos de la cuenta demo.
Las exportaciones contables se identifican como documentos de prueba.
Se eliminan los componentes Demo*Original.razor que duplicaban esas vistas.

Quedan adaptaciones inline y flujos por migrar en DemoVeterinaria.razor,
especialmente Admisión, Agenda, Anamnesis, Recetario, farmacia, hospitalización,
diagnóstico, facturación, inventario, compras, cartera y otros módulos contables.
No se debe activar una vista original sin sustituir primero sus accesos de datos,
archivos, identidad, integraciones, notificaciones y navegación.