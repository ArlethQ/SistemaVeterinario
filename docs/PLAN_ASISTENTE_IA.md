# Plan Técnico: Asistente IA integrado en e-ForVets (OpenAI / ChatGPT)

> **Propósito de este documento:** Servir como plano maestro de arquitectura, seguridad y ejecución paso a paso para implementar un asistente de IA dentro de **e-ForVets (`SistemaVeterinario`)**, permitiendo continuidad sin pérdida de contexto entre agentes (**Antigravity / Orchestrator**, **Claude Code** y **Codex**).

---

## 1. Objetivo y Alcance

Integrar un asistente conversacional flotante (tipo *Copilot* en `MainLayout.razor`) impulsado por la API de OpenAI (`Responses` / `Chat Completions` con *Function Calling / Tools*) que ayude a veterinarios, recepcionistas y administradores a:

1. **Navegación y guía del sistema:** Responder *"¿dónde hago X?"*, explicar flujos de trabajo y devolver **botones clicables** que navegan directamente a la pantalla correspondiente (mostrando **solo** rutas permitidas para el rol actual).
2. **Consultas en vivo (solo lectura):** Buscar pacientes/propietarios, consultar órdenes activas, verificar precios/stock de productos y revisar citas del día **exclusivamente dentro de la empresa y sucursal activas**.
3. **Acciones guiadas con confirmación obligatoria (escritura):** Crear productos o servicios en el catálogo, agendar citas médicas, crear recordatorios, etc. **Nunca ejecuta una escritura sin que el usuario presione "Confirmar"** en una tarjeta de vista previa dentro del chat.
4. **Fase posterior (Fase 3 — Clínica y Comercial):** Contexto de la pantalla/paciente abierto (resumen de historial, apoyo en redacción clínica/epicrisis) y cuotas de tokens por hospital/plan.

---

## 2. Reglas de Seguridad y Arquitectura (NO NEGOCIABLES)

Todo agente que implemente este plan **debe** respetar estas reglas:

1. **API Key solo en backend:**
   - Guardar la clave en `appsettings.Local.json` (no versionado en Git) o variable de entorno `OpenAI__ApiKey`.
   - Sección de configuración sugerida en `appsettings.json` (valores vacíos/defaults sin secretos):
     ```json
     "OpenAI": {
       "ApiKey": "",
       "BaseUrl": "https://api.openai.com/v1/",
       "DefaultModel": "gpt-4o-mini",
       "ComplexModel": "gpt-4o",
       "MaxTokensPerResponse": 900,
       "MaxMessagesInContext": 16,
       "DailyLimitPerCompany": 300,
       "Enabled": true
     }
     ```
   - **Nunca** exponer el token al navegador ni en logs.

2. **Aislamiento multiempresa estricto:**
   - Resolver siempre `IdEmpresa` desde `IEmpresaVeterinariaActual` (`EmpresaVeterinariaActual.ObtenerAsync()`) o `SessionStateService` (`Session.EmpresaId`, `Session.Localidad`, `Session.IdUser`).
   - **Jamás** aceptar `IdEmpresa`, `IdUsuario` o `IdSucursal` como parámetros provenientes del modelo de IA. Las *tools* siempre inyectan el contexto de sesión del servidor.

3. **Respeto total a roles y permisos:**
   - Antes de sugerir una ruta o ejecutar una herramienta, validar contra el servicio de permisos actual (`Permisos.Permite(ruta)` / `Session`).
   - El catálogo de rutas entregado al *system prompt* se filtra dinámicamente por el usuario logueado.

4. **Confirmación explícita en acciones de escritura (*Human-in-the-loop*):**
   - Toda herramienta que inserte, actualice o elimine datos (`crear_producto`, `crear_servicio`, `agendar_cita`, etc.) se ejecuta en **dos pasos**:
     1. La IA propone la acción -> el backend valida datos y permisos, y devuelve un `AccionPendienteIaDto` (con resumen legible y payload JSON) que la UI muestra como tarjeta con botones **Confirmar** / **Cancelar**.
     2. Solo al pulsar **Confirmar** el backend ejecuta el servicio real de negocio (`EFactCatalogService`, `AdmisionFacturacionService`, etc.) y registra el evento en auditoría.

5. **Protección contra inyección y costos:**
   - Límite máximo de 4 iteraciones de *tool calls* por turno de usuario.
   - Timeout HTTP de 30–45 segundos en `HttpClient`.
   - Rate limit / cuota diaria por empresa configurable (`DailyLimitPerCompany`).
   - Registrar consumo de tokens (`PromptTokens`, `CompletionTokens`, `Model`) en BD para métricas y control de costos.

---

## 3. Esquema de Base de Datos (SQL Server)

Crear script idempotente en `scripts/sql/010-asistente-ia.sql` (y asegurar ejecución segura) con dos tablas nuevas en `dbo`:

### 3.1 `dbo.vt_ia_conversaciones`
```sql
IF OBJECT_ID('dbo.vt_ia_conversaciones', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_ia_conversaciones (
        IdConversacion     BIGINT IDENTITY(1,1) PRIMARY KEY,
        IdEmpresa          INT NOT NULL,
        IdSucursal         INT NULL,
        IdUsuario          INT NOT NULL,
        Titulo             NVARCHAR(160) NULL,
        RutaOrigen         NVARCHAR(200) NULL,
        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        FechaUltimaAct     DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Activa             BIT NOT NULL DEFAULT 1
    );
    CREATE INDEX IX_vt_ia_conv_empresa_usuario
        ON dbo.vt_ia_conversaciones (IdEmpresa, IdUsuario, Activa, FechaUltimaAct DESC);
END
```

### 3.2 `dbo.vt_ia_mensajes`
```sql
IF OBJECT_ID('dbo.vt_ia_mensajes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.vt_ia_mensajes (
        IdMensaje          BIGINT IDENTITY(1,1) PRIMARY KEY,
        IdConversacion     BIGINT NOT NULL FOREIGN KEY REFERENCES dbo.vt_ia_conversaciones(IdConversacion),
        IdEmpresa          INT NOT NULL,
        Rol                VARCHAR(20) NOT NULL, -- 'user' | 'assistant' | 'tool' | 'consumo'
        Contenido          NVARCHAR(MAX) NULL,
        ToolName           NVARCHAR(100) NULL,
        ToolPayloadJson    NVARCHAR(MAX) NULL,
        AccionEstado       VARCHAR(20) NULL,     -- NULL | 'PENDIENTE' | 'CONFIRMADA' | 'CANCELADA' | 'ERROR'
        Modelo             NVARCHAR(60) NULL,
        PromptTokens       INT NULL,
        CompletionTokens   INT NULL,
        FechaCreacion      DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_vt_ia_msg_conv
        ON dbo.vt_ia_mensajes (IdConversacion, IdMensaje);
    CREATE INDEX IX_vt_ia_msg_empresa_fecha
        ON dbo.vt_ia_mensajes (IdEmpresa, FechaCreacion DESC);
END
```

---

## 4. Arquitectura de Archivos a Crear / Modificar

### 4.1 Archivos nuevos
| Archivo | Responsabilidad |
|---|---|
| `Models/AsistenteIaModels.cs` | DTOs: `MensajeChatIaDto`, `RespuestaAsistenteIaDto`, `EnlaceNavegacionIaDto`, `AccionPendienteIaDto`, `ResultadoAccionIaDto`, `OpenAiOptions`. |
| `Services/AsistenteIa/OpenAiClientService.cs` | Cliente HTTP tipado (`HttpClient`) hacia `POST /v1/chat/completions` con soporte de `tools`, manejo de errores/timeout y lectura de `usage` (tokens). Sin dependencias externas pesadas (usa `System.Text.Json`). |
| `Services/AsistenteIa/AsistenteIaKnowledgeCatalog.cs` | Catálogo estructurado de módulos, flujos y rutas reales de e-ForVets (reutilizando las rutas de `MainLayout.razor` / `NavMenu.razor`), filtrado por `Permisos.Permite(...)`. |
| `Services/AsistenteIa/AsistenteIaToolsService.cs` | Registro y ejecución de herramientas (*Function Calling*) separadas en **Solo Lectura** y **Propuesta de Escritura + Confirmación**. Inyecta servicios existentes (`EFactCatalogService`, `AdmisionFacturacionService`, `ISqlDataService`, `IEmpresaVeterinariaActual`, `SessionStateService`). |
| `Services/AsistenteIa/AsistenteIaService.cs` | Orquestador principal: arma el *system prompt* con contexto de usuario/ruta/módulos permitidos, persiste mensajes en `vt_ia_conversaciones`/`vt_ia_mensajes`, controla cuota diaria por empresa, ejecuta el bucle de *tool calls* (máx. 4 vueltas) y procesa `ConfirmarAccionAsync` / `CancelarAccionAsync`. |
| `Components/Shared/AsistenteIaWidget.razor` | Botón flotante + drawer lateral derecho (estilo coherente con `MainLayout` / `e-ForVets`): historial de chat, chips de preguntas rápidas, botones de navegación directa (`NavigationManager.NavigateTo`), tarjeta de confirmación para acciones de escritura y botón "Nueva conversación". |
| `Components/Shared/AsistenteIaWidget.razor.css` | Estilos aislados del botón flotante, panel lateral responsivo, burbujas, tarjetas de acción y estados de carga. |
| `scripts/sql/010-asistente-ia.sql` | Script SQL de creación de tablas e índices. |

### 4.2 Archivos existentes a modificar (mínimo impacto)
| Archivo | Cambio puntual |
|---|---|
| `appsettings.json` | Agregar bloque `OpenAI` con defaults (sin `ApiKey`). |
| `appsettings.Local.json` | Colocar la `OpenAI:ApiKey` real en local (no versionado). |
| `Program.cs` | Registrar `OpenAiOptions`, `AddHttpClient<OpenAiClientService>(...)` y servicios Scoped (`AsistenteIaKnowledgeCatalog`, `AsistenteIaToolsService`, `AsistenteIaService`). |
| `Components/Layout/MainLayout.razor` | Renderizar `<AsistenteIaWidget RutaActual="@Nav.Uri" />` cuando `!EsSuperadministracion && Session.IsAuthenticated && Session.EmpresaId is > 0`. |

---

## 5. Catálogo de Herramientas (Tools) por Fase

### Fase 1 — Navegación y Solo Lectura (riesgo cero)
1. `buscar_modulo_sistema(consulta)`
   - Busca en `AsistenteIaKnowledgeCatalog` (filtrado por permisos del usuario) y devuelve nombre, explicación breve y ruta exacta para renderizar botón **"Ir a [Módulo]"**.
2. `buscar_paciente_o_tutor(texto)`
   - Consulta `AdmisionFacturacionService` / `vt_pacientes` + `vt_clientes` filtrado por `IdEmpresa`. Devuelve NHCL, nombre mascota, especie, tutor y enlace al expediente.
3. `consultar_catalogo_productos_servicios(texto, tipo)`
   - Consulta `EFactCatalogService` (`B` bien / `S` servicio / todos) para la empresa actual: código, descripción, precio, IVA, categoría/subcategoría y stock disponible.
4. `consultar_citas_agenda(fechaInicio, fechaFin)`
   - Consulta `vt_citas` para la empresa/sucursal activa (incluyendo `ci_modalidad`: Presencial, En línea, A domicilio).
5. `consultar_ordenes_activas(filtro)`
   - Lista órdenes recientes o en curso de la empresa actual con su etapa actual.

#### Peluquería y Petshop (2026-12-28, solo lectura)
- `consultar_peluqueria`: citas, horas libres, órdenes y precios de los servicios.
- `consultar_petshop`: pedidos y productos publicados o agotados.
- Usan `IPeluqueriaService` e `IPetshopService`, igual que sus pantallas, y exigen el permiso de cada una. Pedir una cita médica para baño o corte de pelo lleva a la Agenda de peluquería.

### Fase 2 — Acciones Guiadas con Confirmación Obligatoria
> Todas requieren que el usuario haga clic en **Confirmar** en la tarjeta del chat.

1. `proponer_crear_producto(descripcion, codigo, categoria, subcategoria, precio, ivaPorcentaje, controlaInventario, unidad, costoPromedio, porcentajeGanancia)`
   - Valida permiso sobre `/administracion/productos`, resuelve categoría/subcategoría válida para **Bienes** (recordar: en `Procedimientos` solo *Vacunas*, *Desparasitantes* y *Antiparasitarios externos* son bienes) y genera tarjeta de confirmación.
   - Al confirmar: crea el producto en la empresa actual vía `EFactCatalogService`.
2. `proponer_crear_servicio(descripcion, codigo, categoria, subcategoria, precio, ivaPorcentaje)`
   - Valida permiso sobre `/administracion/servicios`, resuelve categoría/subcategoría válida para **Servicios** y genera tarjeta de confirmación.
   - Al confirmar: crea el servicio en la empresa actual vía `EFactCatalogService`.
3. `proponer_agendar_cita(nhcl, fechaHora, motivo, modalidad)`
   - Valida permiso sobre `/admision/citas`, verifica que el paciente pertenezca a la empresa actual y permite elegir `PRESENCIAL` / `ONLINE` / `DOMICILIO`.
   - Al confirmar: agenda la cita usando `AdmisionFacturacionService.AgendarCitaAsync`.

### Fase 3 — Asistente Clínico Contextual y Control Comercial (después del MVP)
1. Contexto automático de la pantalla abierta (si está en `/kardex/ordenes` o `/consulta/fichamedica`, pasar `IdOrden`/`Nhcl` activo solo si el usuario da clic en *"Analizar paciente actual"*).
2. Herramientas de apoyo clínico (solo borrador/sugerencia, nunca guarda en historia clínica sin revisión médica):
   - `resumir_historial_paciente(nhcl)`
   - `redactar_borrador_indicaciones_alta(idOrden)`
3. Panel de administración/superadministración para ver consumo de tokens por empresa y habilitar/deshabilitar el asistente según el plan de suscripción.

---

## 6. Plan de Ejecución Paso a Paso (Checklist para Agentes)

> **Instrucción para Antigravity / Claude Code / Codex:** Marcar cada paso con `[x]` conforme se complete y verifique con `dotnet build`.

### Fase 1 — Infraestructura, Seguridad y MVP de Chat (3–5 horas)
- [x] **Paso 1.1 (BD):** Crear `scripts/sql/010-asistente-ia.sql` y ejecutarlo en la base `VeterinariaFacturacion` para crear `vt_ia_conversaciones` y `vt_ia_mensajes`.
- [x] **Paso 1.2 (Config & Modelos):** Agregar sección `OpenAI` en `appsettings.json` (sin clave) y crear `Models/AsistenteIaModels.cs`.
- [x] **Paso 1.3 (Cliente OpenAI):** Implementar `Services/AsistenteIa/OpenAiClientService.cs` usando `HttpClient` + `System.Text.Json` (soporte `messages`, `tools`, `tool_calls`, `usage`, manejo de errores HTTP 401/429/500 con mensajes amigables en español).
- [x] **Paso 1.4 (Catálogo de Conocimiento):** Implementar `Services/AsistenteIa/AsistenteIaKnowledgeCatalog.cs` con descripciones claras de cada módulo de e-ForVets y filtrado por `Permisos.Permite(...)`.
- [x] **Paso 1.5 (Tools Solo Lectura):** Implementar `Services/AsistenteIa/AsistenteIaToolsService.cs` con las 5 herramientas de Fase 1 (todas filtradas por `IdEmpresa`).
- [x] **Paso 1.6 (Orquestador):** Implementar `Services/AsistenteIa/AsistenteIaService.cs` (system prompt en español veterinario/e-ForVets, loop de tools máx. 4 pasos, persistencia en SQL, control de cuota diaria por empresa).
- [x] **Paso 1.7 (DI & UI):** Registrar servicios en `Program.cs`, crear `Components/Shared/AsistenteIaWidget.razor` + `.css` e integrarlo en `Components/Layout/MainLayout.razor`.
- [x] **Paso 1.8 (Verificación Fase 1):** Compilar con `dotnet build`, probar con la `ApiKey` en `appsettings.Local.json`:
  - Preguntar *"¿Dónde configuro los precios de consulta?"* -> debe responder y mostrar botón clicable a `/administracion/servicios`.
  - Preguntar *"¿Cuánto stock tenemos de [producto]?"* -> debe consultar solo la empresa actual.
  - Verificar que un usuario sin permiso a un módulo no reciba enlaces a ese módulo.

### Fase 2 — Acciones Guiadas con Confirmación (4–6 horas)
- [x] **Paso 2.1 (Crear Producto):** Implementar `proponer_crear_producto` + ejecución confirmada vía `EFactCatalogService` (respetando `IdEmpresa`, categorías/subcategorías de Bienes y cálculo opcional de precio por margen).
- [x] **Paso 2.2 (Crear Servicio):** Implementar `proponer_crear_servicio` + ejecución confirmada vía `EFactCatalogService`.
- [x] **Paso 2.3 (Agendar Cita):** Implementar `proponer_agendar_cita` (con soporte de `PRESENCIAL` / `ONLINE` / `DOMICILIO`) + ejecución confirmada vía `AdmisionFacturacionService`.
- [ ] **Paso 2.3b (Modificar y cancelar citas):** `proponer_modificar_cita` (fecha, hora, médico, motivo, modalidad) y `proponer_cancelar_cita` (con motivo; queda cancelada, no se borra), en `AsistenteIaToolsService.Citas.cs`. Probado con el modelo real y guardado simulado; falta guardar uno de verdad en la app.
- [ ] **Paso 2.3c (Programar cirugía):** `proponer_programar_cirugia`, en 4 pasos (paciente, cirugía y fecha; cirujano; horario; equipo y sala), con las reglas de Programación clínica. Probado hasta la tarjeta; falta guardar una de verdad en la app.
- [x] **Paso 2.4 (UI de Confirmación):** En `AsistenteIaWidget.razor`, renderizar tarjeta visual con los campos propuestos, botón **Confirmar y guardar** y botón **Cancelar**, actualizando `AccionEstado` en `vt_ia_mensajes`.
- [x] **Paso 2.4b (Editar y desactivar):** `proponer_editar_producto` y `proponer_desactivar_producto` (baja lógica vía `EFactCatalogService.EliminarProductoAsync`, con aviso de stock). Crear, editar y desactivar exigen administrador (`TipoUser == 1`), igual que la pantalla de catálogo.
- [ ] **Paso 2.5 (Verificación Fase 2):** Compilar y probar flujo completo de creación de producto, cancelación y confirmación, verificando que el registro aparezca solo en la empresa activa.

### Fase 3 — Contexto Clínico y Control Comercial (1–2 días)
- [x] **Paso 3.1:** Botón contextual *"Analizar expediente abierto"* con resumen de historial del paciente (`resumir_historial_paciente`, `AsistenteIaExpedienteService`; solo lectura, exige `consulta/historial` o `consulta/fichamedica`). Implementado y compilado; pendiente de probar en la app.
- [ ] **Paso 3.2:** Borrador asistido de recomendaciones de alta / epicrisis (`preparar_borrador_alta`; solo lectura, con botón para copiar y sin insertar ni guardar en la epicrisis). Implementado y compilado; pendiente de probar en la app.
- [ ] **Paso 3.3:** Consumo por empresa y saldo estimado: hecho en `/administracion/consumo-ia` (requiere `scripts/sql/011-consumo-ia.sql`). Falta la activación por plan de suscripción.
- [ ] **Paso 3.4:** Tabla de dosis con su fuente (`scripts/sql/012-dosis-medicamentos.sql`: 585 dosis de 143 medicamentos para perros y gatos, del manual de Plumb de 2010, de Botana y de fichas oficiales). Se usan sin revisión una por una: cada respuesta avisa que tiene referencia y pide confirmarla; la fuente, sin página, se dice al preguntarla. Script ejecutado el 2026-12-30, pendiente de probar en la app; una fila `RECHAZADA` deja de usarse.

### Reglas de conversación (revisión del 2026-12-24)
- **Errores de OpenAI:** nada técnico llega al chat. Clave, créditos o dirección mal configurados muestran `OpenAiClientService.NoDisponible` y la causa va al registro del servidor. Al reabrir la ventana ese aviso ya no aparece.
- **Listas:** pocas opciones, el total y el botón a la pantalla. Si no hay coincidencias, solo se ofrece lo que comparte la palabra principal del nombre, diciendo que no es lo mismo.
- **Trámites:** lo que ya se dijo se conserva y se muestra desde el primer paso, y lo que nadie dijo se descarta. «Sí», «no», «ninguna de esas», «no entiendo» y «olvídalo» se contestan sin llamar a la IA.
- **Expediente:** el código decide de qué paciente es la pregunta: el que se nombra, el que se acaba de abrir en pantalla o el que se venía hablando. Su expediente se adjunta sin esperar a que la IA lo pida, y la misma lectura sirve 75 segundos.
- **Precios:** siempre salen de una consulta. Si la IA escribe uno que no está en los datos ni en la conversación, no se muestra y se la obliga a buscarlo.
- **Revisión de la respuesta** (`AsistenteIaService.Revision.cs`): antes de mostrarla se comprueba que nombre al paciente correcto, que no le atribuya signos que no constan y que no niegue un fármaco sin motivo. Si algo falla, la IA la reescribe una vez.
- **Fármacos:** lo que contraindica un antiinflamatorio lo busca el código en el expediente, con su fecha. Ver «Fármacos y expediente», más abajo.
- **Dosis, mientras no haya ninguna aprobada:** las cifras las da el modelo y pueden estar mal: meloxicam en perros sale a veces a la mitad (0.1 y luego 0.05 mg/kg; la ficha indica 0.2 y luego 0.1). Llevan el aviso «Dosis no verificada».
- **Dosis, desde que haya una aprobada:** solo se dan las de la tabla, y de un medicamento sin aprobar no se da ninguna cifra; por eso conviene aprobar de una vez todo el grupo de prioridad 1. Las preguntas sencillas las contesta el código sin llamar a la IA. En las demás, la IA tiene que usar `consultar_dosis` y se comprueba cada cifra antes de mostrarla (`AsistenteIaService.Dosis.cs`); si insiste en otra, se quita. El aviso verde dice quién la aprobó y de dónde sale. Un cambio en la tabla tarda hasta 5 minutos en verse.

### Respuestas cortas, menos instrucciones y dos modelos (2026-12-31)
- **Temas** (`TemasIa.cs`): el código decide de qué trata la pregunta y envía solo las instrucciones (`AsistenteIaService.Instrucciones.cs`) y las herramientas de ese tema. Si falta una, la IA la pide con `abrir_area`. Cada petición pasó de unos 16.500 a unos 5.700 tokens. Una herramienta nueva hay que ponerla también en `Reparto`; si no, la IA no la recibe.
- **Modelos:** `DefaultModel` (gpt-4o-mini) para lo general y las acciones; `ComplexModel` (gpt-4o) para expedientes, altas y preguntas clínicas. En una misma pregunta el pequeño puede buscar y el grande redactar: lo que gastó el otro queda en una fila aparte con `Rol = 'consumo'`, que el chat no lee y la pantalla Consumo de IA suma.
- **Expediente:** ya no acompaña a las preguntas de otra cosa («¿cuántas órdenes hay activas?» después de ver a un paciente).
- **Largo:** de una a tres frases o hasta cinco viñetas. El código quita introducciones y despedidas, y si una respuesta que no es clínica pasa de 700 caracteres o de 9 líneas, la IA la acorta una vez.
- **Preguntas frecuentes** (`Services/PreguntasFrecuentes.cs`, las mismas de Soporte): si es la misma pregunta, contesta el código con esa respuesta; si se parece, se la entrega `buscar_modulo_sistema`. Al cambiar una pantalla hay que revisar su pregunta.
- **Sin llamar a la IA:** saludos, «gracias», «ok», despedidas y preguntas frecuentes.

### Fármacos y expediente (2026-12-31)
En la primera prueba con la IA real dio la dosis de meloxicam sin decir que la paciente tenía una gastritis de hacía 20 días. Desde entonces no depende de la IA:
- **Qué se lee** (`AsistenteIaService.Hallazgos.cs`): diagnósticos, notas, alergias, advertencias, antecedentes y recetas del paciente. «No vomita» o «gastritis resuelta» no cuentan como enfermedad.
- **Tabla `Vigilados`:** por cada enfermedad, cuántos días impide un antiinflamatorio y cuántos solo se menciona. Sale de la ficha del meloxicam y se contrastó con el catálogo de diagnósticos; **falta que la revise la veterinaria**.
- **Si la IA lo calla**, se le pide que lo reescriba; si insiste, el código antepone «**Ojo:** en su expediente consta…». Si propone otro antiinflamatorio como alternativa, se quita esa frase.
- **Marcas:** Rimadyl cuenta como carprofeno (`DosisMedicamentosService.ConGenericos`). Una marca nueva se agrega en los sinónimos de la tabla de dosis y, si es un antiinflamatorio, también en `AinesVeterinarios`.
- **Peso:** no se calcula con uno imposible (un gato de 50 kg). La respuesta dice con qué peso se calculó y de qué día es.
- **Resumen y alta:** el resumen agrega los diagnósticos que la IA omita, y en el borrador de alta lo que falta queda como `[Completar: …]`.
- **Alergia a un alimento:** si falta en la alimentación del borrador de alta, la agrega el código (`AvisarAlergiaEnBorrador`).
- **Prueba con la IA real:** repetida el 2026-12-31 con LUNA; avisó de la gastritis con meloxicam y con Rimadyl.

### Citas de peluquería desde el chat (2026-12-31)
- **Herramienta:** `proponer_agendar_peluqueria` (`AsistenteIaToolsService.CitasPeluqueria.cs`). Pide mascota, servicios, día y hora con opciones reales, prepara la tarjeta y guarda con `PeluqueriaService.CrearCitaAsync`, el mismo método de la pantalla.
- **Servicios:** el código decide cuáles son (`ResolverServicios` y `RevisarServicios`). «Baño» a secas pregunta el tamaño; «el mediano» contesta solo a eso; «agrégale uñas» y «quítale el corte» cambian la lista.
- **Duración:** 60 minutos, como en la pantalla, salvo que digan otra. **Responsable:** si hay varios libres, se pregunta.
- **No hace:** cambiar ni cancelar una cita de peluquería; se indica la pantalla.
- **Pendiente:** probarlo con la IA real.

---

## 7. Prompt de Continuación para Claude Code / Codex

Cuando continúes el desarrollo en otro agente, puedes copiar y pegar esto:

> *"Lee `docs/PLAN_ASISTENTE_IA.md` completo. Revisa el estado del checklist y los archivos ya creados en el repositorio. Continúa desde el primer paso pendiente respetando todas las reglas de seguridad multiempresa (`IEmpresaVeterinariaActual` / `SessionStateService`), permisos (`Permisos.Permite`) y confirmación obligatoria antes de escribir datos. Al terminar cada paso, verifica con `dotnet build` y marca el checkbox en `docs/PLAN_ASISTENTE_IA.md`."*
