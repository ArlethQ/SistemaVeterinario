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
### Tercera migración de componentes originales

Se utilizan directamente las vistas de producción Mis compras, Cuentas por pagar,
Registrar pago, Estado de cuenta por proveedor, Reportes de inventario, Bodegas,
Plan de cuentas, Pisos y consultorios, Salas de quirófano, Jaulas, Registro y
Movimientos de activos e intangibles y sus pantallas mensuales de depreciación
y amortización. Los adaptadores DemoComprasAdaptador, DemoBienesAdaptador,
DemoOrganizacionAdaptador, DemoPlanCuentasAdaptador, DemoBodegasAdaptador y
DemoLotesBienesAdaptador operan sobre los registros de la instancia demo,
sin invocar los servicios operativos. Se conservó el cálculo de infusiones
y reportes internos ya conectados desde la demo.

- Compras, pagos y estado del proveedor comparten la misma lista y libro contable
  de prueba. La anulación requiere una compra sin recepción, pago ni documento
  relacionado. El pago requiere el permiso de registrar pagos.
- Inventario: el reporte filtra los movimientos ficticios y permite descargar
  PDF, Excel y CSV de prueba. El catálogo de bodegas todavía no distribuye
  las existencias ficticias entre bodegas; el stock permanece por sucursal.
- Activos/intangibles: categorías, registros, movimientos, reportes y lotes
  comparten el historial; el lote de prueba permite simular, aprobar,
  contabilizar y revertir sin generar asientos de producción.
- Organización: pisos, consultorios, salas y jaulas guardan relaciones
  en memoria. Las jaulas ocupadas siguen vinculadas a las órdenes ficticias.
- Plan de cuentas: edición e importación local de Excel; configurar el mapeo
  requiere también el permiso de configuración de asientos.
- Se eliminaron los estilos copiados para esas vistas, sus secciones de
  marcado alternativas y algunos controles duplicados en el host demo.

**Pendiente de migración completa:** el catálogo contiene 108 entradas,
incluidas las excluidas por seguridad. Las pantallas compuestas más grandes
(Admisión y agenda, anamnesis, historial, recetario, hospitalización y
quirófano, farmacia, diagnóstico, emisión y listado de comprobantes,
registro y recepción de compras, inventario operativo, cartera de clientes,
asientos y configuración contable, nómina y otros catálogos) todavía
requieren adaptar sus servicios y componentes anidados. No se debe
presentar el proyecto como una demo completamente reutilizada.

**Pruebas funcionales pendientes en un entorno autorizado:** crear una cuenta
demo con permisos específicos; retirar individualmente cada permiso y comprobar
menú, rutas y acciones; crear compra, recibir, pagar parcialmente y verificar
saldo; crear piso, consultorio y jaula, probar ocupación y alta; registrar un
bien y consultar su historial, simular y revertir un lote; exportar datos
ficticios; navegar con todas las variantes del menú; reiniciar y verificar
que desaparezcan los datos de esa instancia. Validar también las mismas
vistas en producción con una base de pruebas, sin datos reales.

### Revisión de aislamiento de las demostraciones

Las pantallas públicas usan AuthPageShell: solicitud, activación por invitación,
inicio de sesión y finalización. Se conserva el diseño del acceso normal.

Las cuentas demo no son usuarios operativos. La sesión usa un circuito separado
al entrar y salir de /demo; el circuito demo no puede restaurar la identidad real.
Los componentes reutilizados siguen necesitando adaptadores explícitos y los
datos de trabajo se almacenan por instancia. El acceso a ISqlDataService
(conexión y cadena), la apertura de conexiones EF, el cliente HTTP interno,
los clientes registrados por IHttpClientFactory y el envío SMTP integrado
se bloquean en el contexto de ejecución demo. No se suscribe triaje demo
al evento de procedimientos reales. La invitación se envía únicamente desde
la administración autorizada y su página tiene política no-referrer/no-store.

El repositorio de cuentas demo accede exclusivamente a VT_DEMO_CUENTA y no
ejecuta migraciones de esquema operativo. Por compatibilidad usa
VeterinariaConnection si no existe DemoCuentasConnection. Si se requiere
aislamiento físico, configurar DemoCuentasConnection con una base independiente
(o una identidad SQL restringida a la tabla y su esquema), provisionar las
cuentas vigentes antes del cambio y verificar permisos de la cuenta SQL.
No hay separación física garantizada por defecto. No asumir que el bloqueo de
los clientes registrados cubre conexiones directas, archivos o integraciones
futuras que eludan estos servicios.

Pruebas de aceptación antes de publicar (base de pruebas aislada):
- Sin cuenta demo, /demo/dashboard y rutas directas deben redirigir al acceso.
- Dos cuentas demo y dos navegadores: crear registros y comparar; no compartir datos.
- Abrir demo desde sesión real, verificar identidad anónima en el circuito demo;
  salir y verificar que se exige una sesión real válida para las rutas operativas.
- Revocar, vencer y retirar permisos mientras una demo está abierta.
- Probar todas las vistas habilitadas, importaciones/exportaciones y acciones de
  factura, firma, correo y cobro sin datos reales. No debe haber consultas o
  escrituras operativas ni conexión con SRI, SMTP o pasarelas desde la demo.
- Intentar acceder a fotos, documentos privados y API operativa sin sesión real.
- Verificar que VT_DEMO_CUENTA sea la única tabla consultada por el flujo de acceso;
  comprobar auditoría SQL antes y después de los recorridos.
Estas pruebas de integración no se sustituyen por una compilación exitosa.

### Consulta de invitaciones desde el listado

La columna Invitación / QR permite abrir y cerrar el enlace de activación,
descargar su QR y reenviar el correo sin renovar una invitación vigente.
La cuenta conserva TokenHash para validar la activación y TokenProtegido
(cifrado con ASP.NET Core Data Protection) para recuperar el enlace solo
desde la administración autorizada. Se agrega la columna de forma idempotente.
Se elimina el valor recuperable al activar o desactivar la cuenta. Una
invitación anterior a este cambio no permite recuperar su token a partir
del hash: deberá renovarse expresamente, lo que invalida el QR anterior.
Conservar las claves de Data Protection en el servidor para recuperar las
invitaciones vigentes entre reinicios y publicaciones. Si no están disponibles,
puede renovarse la invitación. Los grupos de permisos demo y la sección
general pueden contraerse sin alterar la selección ni sus dependencias.

Para cuentas ACTIVA se muestra Ver QR de acceso, que genera un enlace de
inicio de sesión con el identificador opaco de la cuenta. No contiene el
token de activación, correo, contraseña o sesión. El inicio de sesión exige
las credenciales correctas de esa misma cuenta y verifica vigencia y bloqueo.
No se renueva ni reactiva ninguna cuenta para mostrar este QR.

### Consistencia de permisos y nómina
- Menú demo: cada enlace exige la vista efectiva correspondiente; las excepciones
  heredadas de producción (asientos, cartera e inventarios) no se aplican a demos.
- Se distinguen consultorios y salas; las rutas alias se resuelven explícitamente.
  Las rutas desconocidas o excluidas regresan al dashboard con reemplazo de URL.
- La búsqueda y los accesos de nómina verifican el permiso efectivo. Se reutilizan
  EmpleadosNomina, RubrosAnticiposNomina y RolesPagoNomina con DemoNominaState
  (memoria por sucursal/cuenta). No se invoca el servicio de nómina operativo
  salvo su cálculo estático puro. Los borradores pueden editarse, anularse e
  imprimirse marcados como demo; la contabilización definitiva permanece oculta.
- Prueba de regresión: habilitar solo asientos, excluir nómina y sus tres vistas,
  verificar que no aparezca el grupo; habilitar exclusivamente una vista de
  nómina con las relacionadas excluidas, verificar enlaces y acceso directo.
  Repetir con cartera, fiscalización y configuración/asientos pendientes.
