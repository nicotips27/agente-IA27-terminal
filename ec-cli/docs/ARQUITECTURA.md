# Arquitectura de EC CLI

## Visión general

EC CLI tiene dos interfaces sobre el mismo worker de PowerShell:

```text
 Interfaz WinForms                     Consola
 EC.GUI.exe                            EC.exe / EC.cmd
      |                                     |
      | Named Pipe local (JSON)              | Read-Host
      v                                     v
 +---------------------------------------------------+
 | scripts/Start-EC.ps1 -> EC.REPL.psm1             |
 | comandos /, turnos del agente, herramientas       |
 +-------------------+----------------+-------------+
                     |                |             |
                     v                v             v
              EC.Agents.psm1    EC.Tools.psm1   EC.UI.psm1
                     |                |             |
                     |                +-----+-------+
                     |                      |
                     |                      v
                     |                EC.Core.psm1
                     |                rutas, sandbox,
                     |                sesiones, auditoría
                     |                      |
          +----------+----------+           |
          |          |          |           |
          v          v          v           |
   EC.Provider  EC.Web     EC.Bridge       |
       |          |          |             |
       |          |          +-------------+---------+
       |          |                    |
       v          v                    v
 llama-server   Internet            config/*.json
 127.0.0.1     controlado
       |
 models/*.gguf

  EC.REPL.psm1 -> EC.Knowledge.psm1 -> data/knowledge/{cache,index.jsonl,manifest.json}
 EC.REPL.psm1 -> EC.Extensions.psm1 -> data/snapshots/<session>/
```

La inferencia siempre pasa por el proveedor local. El acceso web mediado está aislado en
`EC.Web.psm1` y solo se usa desde `web_search` y `web_fetch`. La ingesta opcional de Hugging Face y
la recuperación de conocimiento están aisladas en `EC.Knowledge.psm1`; el corpus se trata como dato no
confiable. Las herramientas genéricas de comandos pueden ejecutar procesos con capacidades de red y
no usan estos clientes ni estas políticas.

## Componentes de entrada

### Interfaz WinForms

`EC.GUI.exe` es una aplicación Windows Forms compilada desde `src/launcher/EC.GuiLauncher.cs` y
`src/launcher/EC.GuiTheme.cs`:

- aplica la identidad Estalingrado Corp (negro `#09090B`, cian `#06B6D4`, logo y superficies oscuras);
- dibuja las pestañas, los chips de estado y los botones con controles propios
  (`EcTabButton`, `EcChipLabel`, `EcActionButton`) para no depender del render por defecto de WinForms;
- tiñe de oscuro las barras de scroll nativas (`ApplyDarkScrollbars`): localiza las ventanas hijas de
  clase `ScrollBar` del control y les aplica `DarkMode_Explorer` más el atributo de modo oscuro de DWM;
- usa un chip de cabecera con el proveedor real en uso y un nombre de modelo legible en la barra de
  estado (`ShortenModel`), sin truncar el identificador por la izquierda;
- muestra un estado inicial en la terminal cuando todavía no hay salida;
- agrupa la salida del modelo en lotes de 120 ms y pinta cada lote con un único `AppendText`;
  antes se podía observar un trepidado de scroll por cada token del modelo.
- crea un `NamedPipeServerStream` local con un nombre aleatorio;
- genera un nonce de sesión y lo entrega al worker mediante `EC_GUI_NONCE`;
- inicia `scripts/Start-EC.ps1` como worker de PowerShell;
- envía comandos y respuestas por JSON sobre el pipe;
- muestra stdout/stderr del worker, estado, selectores y confirmaciones;
- usa diálogos propios para selección, entrada de texto y confirmación;
- comprueba, cuando Windows puede identificarlo, que el cliente del pipe pertenezca al usuario actual;
- al cerrar por acción del usuario, pregunta antes de salir (`No` por defecto); al confirmar, pide `/exit` al worker y detiene el proveedor local como respaldo.

El worker se conecta al servidor como `NamedPipeClientStream`. `EC.Bridge.psm1` traduce el protocolo
JSON y conecta los handlers de consola con la GUI:

| Evento/dato | Dirección | Uso |
|---|---|---|
| `hello` | worker → GUI | Handshake inicial con PID del worker. |
| `command` | GUI → worker | Ejecuta un comando o mensaje del REPL. |
| `cancel`  | GUI → worker | Interrumpe la generación en curso del modelo. |
| `answer` | GUI → worker | Respuesta a `confirm`, `select` o `prompt`. |
| `confirm` | worker → GUI | Solicita aprobación de una operación sensible. |
| `select` | worker → GUI | Abre un selector buscable. |
| `prompt` | worker → GUI | Solicita texto. |
| `state` | worker → GUI | Publica agente, modelo, workspace, estado web y PID del proveedor. |
| `output` / `clear` | worker → GUI | Salida de consola y limpieza. |
| `idle` / `pong` / `exit` | worker → GUI | Sincronización y cierre. |

Cada mensaje JSON incluye una versión de protocolo y el nonce de sesión; el worker rechaza mensajes
con versión o nonce incorrectos y limita el tamaño de cada línea. La GUI no implementa inferencia ni
políticas: delega el trabajo al worker. Además, `EC.REPL.psm1` fuerza `AutoApprove = false` en modo
GUI para que un `-Yes` externo no omita las confirmaciones.

### Consola

`EC.exe` y `EC.cmd` inician el mismo `scripts/Start-EC.ps1`. `EC.cmd` fija UTF-8, cambia el
título y pasa sus argumentos; `EC.exe` es el lanzador nativo equivalente. Los dos siguen siendo
fallbacks de consola cuando no se usa `EC.GUI.exe`.

## Interfaz IR3C5.CORE y panel de estado

`EC.REPL.psm1` implementa la identidad visual IR3C5.CORE:

| Función | Responsabilidad |
|---|---|
| `Get-ECIr3c5Art` | Devuelve el arte ASCII de la máscara IR3C5 (ASCII puro, sin dependencia de codepage). |
| `Get-ECStatusModelLabel` | Resuelve el modelo activo: runtime `ModelId`, catálogo o archivo de `provider.model`. |
| `Show-ECStatusPanel` | Dibuja el panel `INTRA-NET / modelo / origen / motor` y la ayuda rápida. |
| `Show-ECBanner` | Banner completo: arte + panel de estado. |

El panel se refresca desde `Invoke-ECSlashCommand` cuando cambian el modelo (`/model`, `/use`),
el workspace (`/workspace`, `/path`) o la red (`/network on|off`). El nombre del terminal del
encabezado sale de `brand.terminal` en `config/ec.config.json`.

`Invoke-ECModelSelection` marca el cambio de modelo de forma explícita:

```text
  [MODELO] CAMBIANDO: local/IA27-Atenea-Omega-beta
  [MODELO] ACTIVO: local/IA27-Atenea-Omega-beta (4,36 GB)
```

y usa `[MODELO] SIN CAMBIOS` cuando el modelo seleccionado ya era el activo. En la GUI,
`EC.GuiLauncher.cs` conserva `lastModel` y resalta la etiqueta **MODELO** de la barra de estado
cuando el identificador cambia.

Comandos agregados con esta interfaz:

| Comando | Comportamiento |
|---|---|
| `/use <provider/model>` | Alias de `/model`; sin argumento abre el selector interactivo. |
| `/harness <mision>` | Agrega la misión al contexto y ejecuta un turno del agente activo. |
| `/router [mision]` | Activa el agente `router`; sin argumento muestra la guía y con argumento lanza la auditoría. |

## Flujo de una respuesta

1. `Start-ECRepl` arma la lista de mensajes con el system prompt del agente activo. El prompt
   incorpora las instrucciones del proyecto (`AGENTS.md`/`CLAUDE.md` y las rutas declaradas en
   `instructions`) y el catálogo de skills disponibles (solo identificador y descripción).
2. Si la consulta es de seguridad y existe un índice local, `Get-ECKnowledgeContext` recupera los
   mejores fragmentos y los inserta temporalmente, antes de la pregunta actual, dentro del bloque
   `<ec-knowledge-context>`. El límite `knowledge.maxContextChars` evita saturar el modelo.
3. `Invoke-ECAutoCompaction` resume el historial si supera `compaction.threshold` respecto de
   `provider.ctx`, conservando el system prompt y los mensajes recientes.
4. `Invoke-ECChat` hace POST a `http://127.0.0.1:18080/v1/chat/completions` con `stream: true` y
   muestra los tokens en vivo.
5. `Get-ECActionsFromText` extrae bloques `<ec-action>...</ec-action>` de la respuesta.
6. Por cada acción:
   - verifica el permiso del agente con `Test-ECAgentPermission`;
   - aplica los hard denies del sandbox (rutas, allowlist de comandos, CIDR de escaneo);
   - resuelve las reglas finas con `Get-ECPermissionDecision` (`allow`, `ask` o `deny`);
   - pide confirmación si la política la requiere;
   - registra el estado previo del archivo cuando la herramienta escribe (`Register-ECFileSnapshot`);
   - ejecuta el handler;
   - escribe el evento en `data/audit.log`;
   - devuelve el resultado al modelo como `<ec-tool-result>`.
7. Al terminar el turno, `Complete-ECSnapshotTurn` atribuye los archivos modificados al turno para
   que `/undo` y `/redo` puedan revertirlo.
8. Se repite hasta que el modelo responde sin acciones o se alcanza
   `generation.maxToolRounds` (8 por defecto). El contexto temporal se elimina al terminar el turno,
   incluso si se cancela o falla la generación.

## Módulo de extensiones (capacidades OpenCode V2)

`EC.Extensions.psm1` concentra las capacidades de extensibilidad y control que EC CLI no tenía:
descubrimiento de instrucciones, comandos y skills Markdown, permisos finos, adjuntos de archivos,
shell local, compactación de contexto, snapshots con rollback y delegación a subagentes.

Se carga desde `scripts/Start-EC.ps1` antes que `EC.Tools.psm1` y `EC.REPL.psm1`, de modo que las
herramientas y el REPL pueden resolver sus funciones al invocarlas. No depende de ningún paquete
externo y no altera el protocolo JSON de la GUI: todo lo nuevo viaja como texto por el campo de
entrada existente.

### Capas y responsabilidades

| Grupo | Funciones principales | Responsabilidad |
|---|---|---|
| Instrucciones | `Get-ECProjectInstructions`, `Get-ECInstructionCandidateFiles` | Descubrir `AGENTS.md`/`CLAUDE.md` y las rutas o globs declarados en `instructions`. |
| Comandos | `Get-ECCustomCommands`, `Split-ECCommandArguments`, `Expand-ECCommandTemplate` | Descubrir `.ec/commands/**.md`, parsear frontmatter y expandir `$ARGUMENTS` / `$1`. |
| Skills | `Get-ECSkills`, `Get-ECSkill` | Descubrir `.ec/skills/<id>/SKILL.md` y `.ec/skills/<id>.md`; exponer solo metadatos. |
| Permisos | `Get-ECPermissionDecision`, `Invoke-ECFinePermission`, `Test-ECHardPermission` | Resolver `allow`/`ask`/`deny` por acción y recurso, con hard denies del sandbox por delante. |
| Entrada | `Convert-ECPromptWithAttachments`, `Invoke-ECLocalShellCommand` | Expandir `@archivo` y ejecutar `!comando` en el workspace. |
| Contexto | `Compact-ECMessages`, `Invoke-ECAutoCompaction`, `New-ECExtractiveSummary` | Resumir el historial de forma determinista y conservar el system prompt. |
| Snapshots | `New-ECSnapshotTurn`, `Register-ECFileSnapshot`, `Undo-ECSnapshot`, `Redo-ECSnapshot` | Capturar y revertir cambios de archivo por turno sin tocar Git. |
| Orquestación | `Invoke-ECSubagent`, `Get-ECAgentMode`, `Test-ECAgentSelectable` | Delegar a agentes `subagent` y filtrar los seleccionables como principal. |

### Decisión de permisos

El orden de evaluación es deliberado y no negociable:

```text
1. Sandbox / allowlist / CIDR      -> deny HARD  (nunca pregunta, nunca ejecuta)
2. Permiso del agente (tools[])     -> deny       (tool no declarada)
3. Reglas finas (última que coincide) -> allow | ask | deny
4. Regla alguna coincidente          -> ask       (comportamiento por defecto)
```

`Test-ECHardPermission` se ejecuta antes de `Get-ECPermissionDecision`, de modo que una regla
`allow` del usuario no puede abrir `.git`, `bin/`, `models/`, `data/`, `.env` ni una llave privada.
Cuando `permissions.rules` está vacío, `Test-ECFinePermissionsActive` devuelve `false` y el flujo
cae en la confirmación legacy por booleanos, preservando el comportamiento previo.

Los overrides por agente (`permissions` en `config/agents.json`) se anteponen a las reglas globales:
el agente gana cuando su regla coincide.

### Flujo de un turno con las extensiones

```text
Entrada del usuario
  |
  +-- empieza por '/'  -> Invoke-ECSlashCommand
  |                       built-in o comando personalizado de .ec/commands
  |                       (prompt durable [COMANDO PERSONALIZADO /x])
  +-- empieza por '!'  -> Invoke-ECLocalShellCommand (no pasa por el modelo)
  +-- contiene '@'     -> Convert-ECPromptWithAttachments (adjunta y valida)
  |
  v
System prompt = prompt del agente
             + instrucciones del proyecto (AGENTS.md / CLAUDE.md / config)
             + catalogo de skills (solo id + descripcion)
  |
  v
Invoke-ECAutoCompaction   -> si el historial supera el umbral, resume lo antiguo
  |
  v
Invoke-ECAgentTurn
  |
  +-- cada tool call pasa por Invoke-ECFinePermission
  +-- write_file / edit_file registran el estado previo (snapshot del turno)
  |
  v
Complete-ECSnapshotTurn   -> atribuye los archivos modificados al turno
```

### Snapshots sin Git

Los snapshots no usan `git stash`, ni `git commit`, ni `git checkout`, ni modifican el índice o las
ramas del usuario. El estado previo de cada archivo se guarda como contenido en
`data/snapshots/<session>/`, junto con un manifiesto JSON que registra, por turno:

| Campo | Significado |
|---|---|
| `path` | Ruta relativa al workspace. |
| `beforeExists` | Si el archivo existía antes del turno. |
| `beforeHash` | Hash SHA-256 del contenido previo. |
| `afterHash` | Hash SHA-256 del contenido posterior. |
| `backup` | Archivo de copia dentro del directorio de snapshots. |

Al ejecutar `/undo`, `Test-ECSnapshotRestoreSafe` compara el hash actual con el registrado después
del turno: si el archivo cambió por fuera de EC, el rollback se cancela para ese archivo y se informa
del conflicto. Los binarios, los archivos mayores que `snapshots.maxFileBytes` y los ignorados por
Git se excluyen desde el inicio; la detección de ignorados usa `git check-ignore`, una operación de
solo lectura.

### Subagentes

`Invoke-ECSubagent` crea una sesión hija aislada con su propio historial, reutiliza el proveedor
local y devuelve un reporte al agente padre. El proceso se ejecuta en un `Start-Job` de PowerShell
5.1: el aislamiento es de estado, no de proceso. Por eso `subagents.maxDepth` está acotado (1 por
defecto), el subagente hereda los permisos finos del padre y solo los agentes con `mode: subagent` o
`all` pueden ser destino de una delegación.

## Flujo web

1. Un agente habilitado solicita `web_search` o `web_fetch`.
2. `EC.Tools.psm1` verifica que la red esté habilitada para la sesión y solicita confirmación.
   La confirmación ocurre antes de resolver DNS o abrir sockets.
3. `EC.Web.psm1` valida esquema, puerto, credenciales embebidas, longitud y destino.
4. Resuelve el host y bloquea direcciones privadas/reservadas si `allowPrivateNetworks` es `false`.
5. Abre TCP directamente contra una IP validada; para HTTPS establece TLS 1.2 con el hostname
   original. HTTP solo existe si se habilitó explícitamente `web.allowHttp`.
6. Si hay redirección, la resuelve y revalida manualmente; permite un máximo de cuatro y elimina
   credenciales al cambiar de host.
7. Aplica timeout, límites de bytes, `Content-Type`, codificación y truncado de contexto.
8. Devuelve el contenido al agente como dato no confiable y registra una auditoría redactada.

Los proveedores disponibles son DuckDuckGo HTML (predeterminado), Brave y SearXNG. Las claves de
API se leen solo de variables de entorno y se eliminan del entorno de los comandos hijos. La
especificación completa está en [RED.md](RED.md).

## Flujo de conocimiento local

`EC.Knowledge.psm1` implementa una ingesta y recuperación local, separada del cliente web:

1. `/knowledge download` exige confirmación y obtiene el token desde `knowledge.tokenEnv`, con
   `HUGGING_FACE_HUB_TOKEN` como respaldo. Si falta en la consola, lo solicita con entrada oculta y
   lo elimina del entorno al terminar. `EC-GUI-Seguro.cmd` hace lo mismo para la GUI. El token no
   se escribe en ningún archivo del proyecto.
1b. `EC-Descargar-Corpus-Bucket.cmd` (script `scripts/Descargar-Corpus-Bucket.ps1`) toma el mismo
   corpus desde el bucket público declarado en `knowledge.source`, sin token ni condiciones: enumera
   el árbol del bucket con paginación por cursor, restaura las rutas aplanadas `dir__archivo.json`
   a `dir/archivo.json`, deduplica por `xetHash`, respeta `include`/`exclude`/límites y llama a
   `New-ECKnowledgeIndex`. Es la vía con la que está construido el índice actual.
2. EC CLI consulta la revisión exacta y exige que el SHA y la licencia remotos coincidan con la
   configuración antes de enumerar o descargar cualquier archivo.
3. Enumera de forma recursiva el árbol del dataset fijado, siguiendo la paginación por cursor de
   Hugging Face y aceptando solo páginas del mismo host.
4. Aplica `knowledge.include` y `knowledge.exclude`, descarta rutas duplicadas por OID y aplica
   límites por archivo, cantidad y bytes; también conserva `LICENSE` y `README.md` como metadatos.
5. Los JSON y JSONL seleccionados se normalizan a documentos y se dividen en fragmentos.
6. `New-ECKnowledgeIndex` revalida patrones, exclusiones y límites, elimina duplicados y escribe
   `index.jsonl` y `manifest.json` de forma atómica.
7. `Search-ECKnowledge` recorre el índice línea por línea y puntúa coincidencias de términos en
   título, dominio y texto.
8. `Get-ECKnowledgeContext` conserva solo los mejores resultados, escapa el contenido y respeta
   estrictamente `maxContextChars`.
9. El REPL muestra las fuentes recuperadas. El contenido puede estar en inglés, pero el agente debe
   sintetizarlo en español y citar `source`.

No se usa un backend de embeddings: la recuperación es léxica, determinista y compatible con Windows
PowerShell 5.1 sin instalar SQLite ni otros componentes. El detalle del dataset, la licencia y sus
limitaciones está en [KNOWLEDGE.md](KNOWLEDGE.md).

## Política de escaneo activa

Nmap no forma parte del cliente web. `security_scan` usa la sección `security.*` de la
configuración para resolver el destino, comprobar las CIDR autorizadas y aplicar los perfiles
`quick` o `standard`. La herramienta existe para los agentes `scan` y `router`.

La lista general de comandos incluye `nmap`, por lo que una invocación directa de nmap mediante
`run_command` se controla por `security.allowActiveScan`, la lista blanca y la confirmación de
comandos, pero no por la comprobación CIDR específica de `security_scan`. Son dos caminos distintos
y no comparten el permiso `web.allowPrivateNetworks`.

## ¿Por qué un protocolo de texto y no tool calling nativo?

Los modelos locales de 3B–7B suelen tener un tool calling nativo inconsistente. El bloque
`<ec-action>` con JSON funciona con cualquier modelo *instruct* que respete el prompt, es legible
en la bitácora y hace que el comportamiento sea predecible. `EC.Provider.psm1` acumula
`tool_calls` del stream por si se habilita el modo nativo más adelante.

## Módulos

| Módulo | Responsabilidad |
|---|---|
| `EC.Core.psm1` | Estado global, configuración, rutas, sandbox, CIDR de nmap, sesiones y auditoría. |
| `EC.Provider.psm1` | Arranca/detiene `llama-server`, espera `/health`, streaming SSE y errores HTTP. |
| `EC.Web.psm1` | Búsqueda/fetch, validación SSRF, redirecciones, transporte pineado, límites y redacción de auditoría. |
| `EC.Extensions.psm1` | Instrucciones del proyecto, comandos y skills Markdown, permisos finos, adjuntos, shell local, compactación, snapshots y subagentes. |
| `EC.Tools.psm1` | Registro de herramientas, ejecución, confirmaciones, guardarrails y logging. |
| `EC.Knowledge.psm1` | Ingesta selectiva de Hugging Face, normalización, índice local y recuperación acotada. |
| `EC.Agents.psm1` | Catálogo de agentes, permisos, modo y construcción del system prompt. |
| `EC.UI.psm1` | Selectores buscables, catálogo `provider/model`, recientes, favoritos, completion de comandos y barra de contexto. |
| `EC.Bridge.psm1` | Protocolo JSON de la GUI sobre Named Pipe. |
| `EC.REPL.psm1` | Interfaz, banner IR3C5, panel de estado, comandos `/`, bucle de herramientas y modo worker de la GUI. |

`Start-EC.ps1` importa todos los módulos con `-Global -Force -DisableNameChecking`, de modo que las
funciones de un módulo puedan resolver las de los demás. El orden actual es Core, Provider, Web,
Extensions, Tools, Knowledge, Agents, UI, Bridge y REPL.

## Proceso local

`EC.Provider.psm1` ejecuta `bin/llama-server.exe` con:

- `--host 127.0.0.1`;
- `--port 18080` por defecto;
- el modelo GGUF seleccionado;
- `-c 6144` por defecto;
- la cantidad de capas GPU y argumentos extra de `config/ec.config.json`.

La API local de chat no usa API key. La frontera de confianza es el enlace loopback y el firewall
del sistema; el puerto no debe exponerse a la LAN.

## Datos en disco

Elementos versionados:

- `config/ec.config.json`: proveedor, generación, seguridad, web, conocimiento, UI, workspace, marca (`brand.terminal`), permisos finos, instrucciones, comandos, skills, compactación, snapshots y subagentes.
- `config/agents.json`: agentes, permisos, modo (`primary`/`subagent`/`all`) y prompts.
- `config/models.json`: metadatos del catálogo `provider/model`.

Elementos locales o generados:

- `bin/`: `llama-server.exe` y DLLs del backend elegido.
- `models/`: archivos GGUF.
- `data/audit.log`: una línea JSON por acción.
- `data/sessions/*.json`: conversaciones guardadas con workspace, modelo y agente.
- `data/ui-state.json`: rutas recientes, modelos recientes y favoritos.
- `data/knowledge/cache/`: selección original descargada del dataset.
- `data/knowledge/index.jsonl`: fragmentos normalizados para lectura en streaming.
- `data/knowledge/manifest.json`: revisión, licencia, hashes y estadísticas del índice.
- `data/snapshots/<session>/`: copias previas de archivos y manifiesto por turno, para `/undo` y `/redo`.
- `EC.exe`, `EC.GUI.exe` y `src/launcher/ec.ico`: artefactos generados por el build.

## Selección de contexto

`/workspace` y `/models` comparten el mismo motor de selección de `EC.UI.psm1`:

1. Se enumeran candidatos disponibles.
2. El usuario filtra escribiendo o mueve con las flechas.
3. `Enter` confirma; `Esc` cancela.
4. El workspace se valida como directorio y actualiza el system prompt.
5. El modelo se reinicia de forma transaccional: si el nuevo `llama-server` no inicia, se intenta
   restaurar el anterior.
6. El footer muestra siempre `agente | provider/model | workspace | RED ON/OFF`.

Los recientes y favoritos viven en `data/ui-state.json`; la selección activa vive en el proceso
actual.

## Cancelación de generación

La GUI expone un botón **DETENER** (rojo) que reemplaza a **ENVIAR** mientras el modelo está generando.
Al pulsarlo, la GUI envía un mensaje JSON de tipo `cancel` al worker a través del Named Pipe.
El bridge (`EC.Bridge.psm1`) lo traduce al token especial `__EC_CANCEL__` que `Read-ECGuiCommand` devuelve.
El REPL (`EC.REPL.psm1`) detecta ese token, activa el flag `CancelGeneration` en el runtime y corta el bucle.
`Invoke-ECAgentTurn` y `Invoke-ECChat` verifican el flag en cada token y en cada ronda de herramientas, y
lanzan una excepción `'CANCELLED'` que se captura para mostrar `[GENERACION CANCELADA]` y volver al prompt.

## Interfaz macOS y chrome propio

La GUI separa el sistema visual (`EC.GuiTheme.cs`), la paleta de comandos (`EC.GuiPalette.cs`), los
avisos de sonido (`EC.GuiNotifications.cs`) y la ventana con su worker (`EC.GuiLauncher.cs`).
El modo oscuro predeterminado usa fondo `#1C1C1E`, superficies `#2C2C2E`, acento `#0A84FF`, texto
`#F5F5F7` y radios suaves. Los colores secundarios de éxito, advertencia y error también están
ajustados para conservar contraste sobre grafito. `ApplyNativeDarkMode` aplica `DarkMode_Explorer`
al RichTextBox y a los selectores para que sus barras de desplazamiento no conserven el tema claro.
`EcCardPanel`, `EcActionButton`, `EcSidebarButton` y `EcWindowButton` encapsulan el dibujo, los
estados hover/pressed/focus y la accesibilidad de los controles.

La ventana principal usa `FormBorderStyle.None`. Los controles rojo, ámbar y verde ejecutan cierre,
minimizado y maximizado reales. `ReleaseCapture` + `WM_NCLBUTTONDOWN` conservan el arrastre nativo y
`WM_NCHITTEST` habilita el redimensionado desde los bordes. `MaximizedBounds` respeta la barra de
tareas y DWM redondea las esquinas cuando Windows lo admite.

El contenido se organiza en una barra lateral de 218 px y un área principal con cabecera, terminal,
barra de estado y composer. Los botones laterales usan `EcGlyphKind` para dibujar iconos vectoriales
y muestran hints de atajo y tooltips. La barra lateral anima el cambio entre 218 y 64 px con easing
cúbico; si Windows deshabilita los efectos visuales, cambia sin animación. Los botones `EcActionButton`
hacen una transición breve de color al pasar el cursor, con timer detenido al terminar y liberado al
disponer el control. El composer añade acciones rápidas que rellenan prompts sin enviarlos. `Ctrl+P`
abre `CommandPaletteForm`, un diálogo modal con filtrado instantáneo, categorías y navegación completa
por teclado. `EcDialogForm` aplica la barra de título oscura nativa a los diálogos de confirmación,
selección y entrada.

El composer ocupa entre 230 y 280 px del alto de la ventana (`composerHeight`) para que el campo
trabaje con 4–5 líneas visibles. `inputBox` es multilínea con scroll vertical, placeholder
superpuesto y contador de caracteres; los botones laterales de acciones rápidas no roban altura al
texto. Enviar o detener sigue yendo por el mismo pipe JSON.

`EcActionButton` dibuja directamente `Text` y lo sincroniza en `OnTextChanged`, por lo que
ENVIAR/DETENER ya no depende de un segundo rótulo interno. Nada de esta capa cambia el pipe JSON,
los comandos del worker, los permisos ni el streaming.

### Ayuda en ventana propia

El botón **Ayuda** y `Ctrl+/` abren `HelpDialogForm` (`EC.GuiHelp.cs`), un modal sin marco con el
mismo lenguaje visual que la paleta. Antes enviaban `/help` al worker y la respuesta se escribía en
la consola; ahora la información se presenta en una ventana donde el usuario puede trabajar con
ella:

- el contenido es un `RichTextBox` de solo lectura con `ShortcutsEnabled`, selección con mouse y
  teclado, `Ctrl+C` para copiar (si no hay selección copia la línea completa), `Ctrl+A` para
  seleccionar todo y un menú contextual oscuro con *Copiar selección*, *Copiar línea actual*,
  *Copiar todo*, *Seleccionar todo* e *Insertar comando*;
- botones **COPIAR TODO**, **COPIAR SELECCION**, **INSERTAR** y **CERRAR** en una tabla de dos
  columnas (texto a la izquierda, acciones a la derecha) para que nunca se solapen;
- filtro instantáneo por comando, descripción o sección, con contador de coincidencias;
- doble clic sobre una línea (o el botón INSERTAR) devuelve el comando a la ventana principal, que
  lo escribe en el campo de entrada y le da foco: el usuario lo revisa y pulsa Enter;
- el catálogo sale de `MainForm.GetEcCommandCatalog()`, el mismo que usa la paleta, más una
  sección de atajos, de modo que no puede desactualizarse respecto de `Ctrl+P`;

El comando `/help` sigue existiendo y se sigue enviando al worker: solo cambia la ruta que usa el
atajo gráfico. La inferencia, los permisos y el pipe JSON no se tocan.

## Icono de marca

`scripts/New-ECIcon.ps1` genera `src/launcher/ec.ico` con los tamaños 16, 24, 32, 48, 64, 128 y 256
px. El diseño usa el mismo lenguaje visual que la GUI: squircle (superelipse |x|^n + |y|^n) gris
grafito con degradado vertical, anillo en el acento macOS (`#0A84FF` a `#5AC8FA`), brillo superior
suave y un prompt `>_` dibujado con líneas y extremos redondeados.

Dos decisiones de calidad:

- **Supermuestreo**: el motivo se pinta una sola vez a 1024 px y cada tamaño se reduce con
  `HighQualityBicubic` y `CompositingMode.SourceCopy`, de modo que 16 px no presenta escalones ni
  halos de alpha.
- **Diseño compacto por debajo de 48 px**: a ese tamaño el prompt completo deja de leerse, así que
  se sustituye por un chevrón único y grueso, y el anillo se engorda un punto.

El ICO se escribe sin compresión (DIB de 32 bits más máscara AND vacía, que Windows ignora cuando
existe canal alfa), por lo que es válido desde Windows XP hasta Windows 11. No se usa ninguna fuente
del sistema: el prompt es geometría pura. `Build-Launcher.ps1` invoca `Save-ECIcon` antes de compilar
y pasa el resultado a `csc.exe` con `/win32icon`.

## Proveedores API

La inferencia puede ser local o remota. `provider.mode` en `config/ec.config.json` decide cuál:
`local` arranca `llama-server` y `api` habla por HTTP con un proveedor compatible OpenAI.

`provider.mode`, `provider.api` (id del proveedor) y `provider.apiModel` (id del modelo) fijan el
activo. Los proveedores se declaran en `apiProviders`, cada uno con:

| Campo | Significado |
|---|---|
| `id` / `name` | Identificador y etiqueta visible. |
| `baseUrl` | Base HTTPS del proveedor (se le agrega `/chat/completions`). |
| `apiKeyEnv` | Variable de entorno con la clave. **Nunca** se guarda en el repo. |
| `models[]` | Modelos ofrecidos: `id`, `name`, `context`, `tools`, `license`. |

`Invoke-ECChat` ramifica según el modo: en `api` delega en `Invoke-ECApiChat`, que envía la clave en
la cabecera `Authorization` y reutiliza el mismo parseo SSE del proveedor local. `Set-ECApiModel`
cambia de modelo sin arrancar ningún proceso; `Set-ECLocalModel` vuelve a levantarlo.

Los modelos API entran al mismo catálogo que los locales (`Kind = api`, sin ruta de archivo), así
que `/models`, `/model`, `/use`, los selectores y el atajo `Ctrl+K` los tratan igual. Una entrada
sin `repo`/`file` equivalente —es decir, sin `baseUrl` y `models` reales— no tiene sentido aquí: el
catálogo se construye desde la configuración, no desde rutas inventadas.

### Selector rápido desde el chat

El composer muestra un chip con el modelo activo y su tipo (`[local]` o `[API]`). Pulsarlo —o `Ctrl+K`—
abre `ModelPickerForm` (`EC.GuiModels.cs`): buscador, filtro «solo con clave lista», insignia
`LOC`/`API` por fila, contexto o tamaño, y el estado de la clave de cada modelo API. Al elegir uno
la GUI envía `/model <id>` al worker, que resuelve el catálogo mixto y cambia sin reescribir el
contrato del bridge.

El catálogo de la ventana se arma con `ModelPickerForm.ReadAvailableModels()`, que replica las reglas
de `Get-ECModelCatalog` del worker:

- **Locales**: se recorren los GGUF reales de `models/` y se cruzan con los metadatos de
  `config/models.json` (coincidencia por nombre de archivo). El id es el del catálogo
  (`local/<id-de-models.json>`), no el nombre del archivo; por eso `/model` siempre resuelve. Los
  shards de un mismo modelo se suman en el tamaño y se muestran como una sola entrada.
- **API**: se leen los `apiProviders` de `config/ec.config.json` con `EcApiConfig.ReadProviders()`.

La ventana se cierra por **CANCELAR**, por la **X** de la cabecera y con **Esc** (`OnKeyDown`); los
botones viven en su propia fila, anclados a la derecha, de modo que nunca quedan debajo de la lista
y el clic llega al botón. **CONFIGURAR MODELOS API** abre `SettingsDialogForm` y recarga la lista.

## Selectores nativos de workspace, modelo y agente

Workspace, modelo y agente se eligen en ventanas WinForms propias, no en menús de consola:

| Atajo | Ventana | Archivo |
|---|---|---|
| `Ctrl+2` | `WorkspacePickerForm` | `src/launcher/EC.GuiWorkspaces.cs` |
| `Ctrl+3` | `ModelPickerForm` | `src/launcher/EC.GuiModels.cs` |
| `Ctrl+4` | `AgentPickerForm` | `src/launcher/EC.GuiAgents.cs` |

Los botones de la barra lateral (Workspace, Modelos, Agente) abren la misma ventana, así que el
camino del atajo y el del botón nunca divergen.

### WorkspacePickerForm

Agrupa las rutas en «Actual», «Recientes», «Carpeta padre», «Atajos» y «Subcarpetas», con el tiempo
de uso relativo leído de `data/ui-state.json`. Acepta una ruta escrita a mano con validación en vivo,
un `FolderBrowserDialog` para explorar, «subir un nivel» y un menú contextual por fila. Los nombres
repetidos se desambiguan con su ruta completa. Al elegir una ruta que no venía de la lista original
(entrada manual, carpeta explorada o navegación), la GUI responde `custom=true`.

### AgentPickerForm

Lee `config/agents.json` sin tocar el worker y ordena los agentes como `Get-ECAgents`: seleccionables
primero y luego por nombre. Cada fila muestra el modo (`ALL`/`PRI`/`SUB`), la cantidad de herramientas y
la temperatura; el agente activo se marca con `*` y se preselecciona. El filtro busca por nombre,
etiqueta o descripción, y «Solo agentes seleccionables» oculta los subagentes. Un subagente se puede
ver pero no elegir, con el motivo explicado en el panel de detalle.

### Ruteo por el puente

Los comandos escritos en el chat (`/workspace`, `/agent`) llegan al worker, que pide la selección con
`Select-ECMenuItem -Kind 'workspace'|'agent'`. El bridge lo traduce a `SelectOption` con los campos
`kind` y `allowCustom`; el launcher abre la ventana nativa correspondiente y responde con el valor y
la marca `custom`. El handler del worker sigue siendo compatible con las llamadas de siempre
(título, lista de opciones, `allowCustom`, `kind`).

El `SelectionForm` genérico se conserva para las selecciones que no tienen ventana propia: ahora dibuja
dos líneas por opción (grupo y nombre arriba, descripción abajo) en lugar de una línea concatenada que
se cortaba, y reutiliza las fuentes en `Dispose` para no filtrar recursos GDI.

## Avisos de sonido

`EC.GuiNotifications.cs` recupera los dos WAV originales de IA27 Terminal desde `notificacion/`:
`Notificaciones 1.wav` para una respuesta terminada y `Notificaciones error.wav` para permisos,
selecciones, entradas requeridas y errores del worker. `PlaySoundW` se invoca con `SND_ASYNC`, de
modo que el audio corre en segundo plano y no frena el streaming ni el pipe. Si falta un archivo o
`winmm` no responde, se usa `MessageBeep` como reserva.

El estado `completionNotificationPending` solo se activa para turnos del modelo, no para comandos
informativos como `/help`. El botón **Configuración** (icono de engranaje) en la barra lateral abre
`SettingsDialogForm`, un modal organizado en cuatro pestañas (`GENERAL`, `MODELOS API`, `DESCARGAS`, `CONOCIMIENTO`);
`SelectSettingsPage` muestra un panel por vez para que cada tema use toda la ventana:

- **GENERAL**: estado actual (modelo activo, tipo de motor, rutas de configuración y modelos,
  cantidad de GGUF y proveedores API), toggle de sonido, accesos directos y atajos útiles.
- **Toggle de sonido**: checkbox que refleja el estado actual y permite activar/desactivar los avisos; el texto de estado cambia dinámicamente.
- **Modelos API** (`EC.GuiApiModels.cs`, `EC.GuiApiQuickAdd.cs` + `SettingsDialogForm`): selector de proveedor con el estado de la clave (`lista` / `falta`), campo de clave con `VER`/`GUARDAR`/`OLVIDAR`, lista de los modelos configurados de ese proveedor, consulta en vivo del catálogo real (`GET {baseUrl}/models` en segundo plano), alta (`AGREGAR MODELO`) y baja (`QUITAR MODELO`) de modelos, vaciado completo del proveedor (`VACIAR MODELOS`), y creación de proveedores (`NUEVO PROVEEDOR`). **AGREGAR RAPIDO** abre un asistente de 3 pasos con proveedores preconfigurados (NVIDIA, OpenRouter, Groq, OpenAI, DeepSeek, Mistral, Together), filtro del catálogo y selección múltiple. `EcApiKeys` guarda la clave en el **perfil del usuario de Windows** (nunca en el repositorio); `Get-ECApiKey` en el worker consulta ese perfil, la sesión y el equipo, en ese orden, para no exigir reiniciar la aplicación. Cada cambio se guarda con `EcApiConfig.SaveProviders`, que reescribe **solo** el arreglo `apiProviders` de `config/ec.config.json` (deja una copia `.bak` y valida el JSON antes y después de escribir). Un modelo configurado que el proveedor ya no lista queda marcado como tal.

Si el modelo en uso desaparece, la GUI cambia sola a un modelo local y avisa: `El modelo en uso se elimino y se Cambio a local/...`. Si el worker está ocupado, avisa: `Escribe /model local/... para cambiar`. Si el modelo por defecto de `config/ec.config.json` era el borrado, la GUI lo corrige a `"mode": "local"` para que el worker no arranque con una referencia rota. Al arrancar EC con un modelo por defecto inexistente, el worker avisa `El modelo por defecto 'X' ya no existe. Se usa el modelo local.` y sigue con el local.
- **Descarga de modelos** (pestaña **DESCARGAS**): lista el catálogo curado de `config/model-catalog.json` con filas altas de dos líneas (`OnDrawDownloadEntry`, `ItemHeight = 48`) donde se ven nombre, cuantización, parámetros, tamaño, contexto, licencia y badge `[OK]`/`[YA]`/`[VRAM]`. La ventana detecta la VRAM disponible vía WMI (`GetAvailableVRAM`) y marca cada modelo como `[OK] Compatible`, `[!] Requiere mas VRAM` o `[YA] Instalado`. La VRAM estimada se calcula sobre el **tamaño real del archivo** más un 15 % de margen para el contexto KV y los buffers de llama.cpp (`EstimateVRAM`). Al pulsar **DESCARGAR** se invoca `scripts/Descargar-Modelo.ps1`, que verifica tamaño y SHA-256 contra Hugging Face; al terminar, `Get-ECModelCatalog` descubre el archivo nuevo en `models/` y aparece en `/models` sin tocar `models.json`.
- **Base de conocimiento** (pestaña **CONOCIMIENTO**): muestra dataset, bucket configurado, licencia y estado de `data/knowledge/manifest.json`. **DESCARGAR / ACTUALIZAR BASE** cierra el diálogo y envía `/knowledge download bucket` al worker; este valida `knowledge.source`, confirma la conexión, invoca el descargador existente `scripts/Descargar-Corpus-Bucket.ps1`, aplica las reglas `include`/`exclude` y límites, escribe en la caché local y reconstruye el índice. La descarga pública no requiere token. **REINDEXAR BASE** ejecuta `/knowledge reindex` sin redescargar; **VER ESTADO** ejecuta `/knowledge status`. El corpus recuperado es dato no confiable y solo se adjunta como contexto cuando la consulta coincide con los patrones de conocimiento configurados.

> `models.json` y el catálogo no son lo mismo: `models.json` describe los modelos **ya instalados** (rutas locales), mientras que `config/model-catalog.json` lista modelos **descargables** con repositorio y archivo verificados. Una entrada sin `repo` o sin `file` se descarta: no se aceptan rutas inventadas.
- El control de sonido sigue disponible globalmente con `Ctrl+M` desde cualquier parte de la aplicación.

## Scroll inteligente y estable en la consola

La consola (`RichTextBox`) combina tres mediciones nativas:

- `EM_GETSCROLLPOS` / `EM_SETSCROLLPOS` leen y restauran el scroll en **píxeles**, sin depender del
  índice de carácter (que con `WordWrap` se desplaza decenas de caracteres por línea).
- `GetScrollInfo` entrega `nMax`, `nPage` y `nPos`. El fondo visual es `nMax - nPage` (≈1466 px en
  la consola de prueba), no `nMax` (≈1830 px) ni lo que deja `ScrollToCaret()` (≈1455 px, 11 px corto).
- `GetPositionFromCharIndex(TextLength)` es el fallback cuando `GetScrollInfo` no responde.

Flujo:

- `OnConsoleVScroll` marca `consoleUserScrolled` según `IsConsoleAtBottomNative` (tolerancia de una
  altura de línea). Al volver al fondo, el flag se limpia y el follow se reanuda.
- `FlushConsoleSegments` decide una sola vez por lote: guarda `GetConsoleScrollY()` antes del append,
  inserta todo el texto con un único `AppendText`, aplica colores sobre el rango ya insertado
  (`ConsoleColorRun`) y restaura ese mismo Y si el usuario está leyendo. Si está en el fondo,
  `ScrollConsoleToBottom` usa `GetConsoleBottomScrollY()` para que detección y follow sean coherentes.
- Lotes de flush a **120 ms** → menos repintados durante salidas masivas (`/help`, logs largos).

Resultado verificado con harness: 40 + 30 muestras con **0 desviaciones** mientras el usuario está
arriba, fondo detectado correctamente y follow reanudado. `/help` + respuesta larga ya no hace
subir/bajar la ventana.

## Copiar y exportar consola

La cabecera de la consola incluye dos botones secundarios con esquinas redondeadas:
- **Copiar**: copia la selección actual al portapapeles; si no hay selección, copia todo el contenido.
- **Exportar**: abre un `SaveFileDialog` para guardar el chat completo como `.txt` con cabecera (fecha, agente, modelo, workspace).

Además, la consola expone un **menú contextual** (clic derecho) con:
- *Copiar selección* (`Ctrl+C`)
- *Copiar todo* (`Ctrl+Shift+C`)
- *Exportar a archivo...* (`Ctrl+S`)
- *Limpiar consola* (envía `/clear` al worker)

La consola (`RichTextBox`) tiene `ShortcutsEnabled = true` y `HideSelection = false` para permitir
selección estándar de Windows, copiar con teclado y arrastre de selección con ratón.

## Atajos de teclado

La GUI tiene `KeyPreview = true` y resuelve los atajos globales en `OnKeyDown`; por eso funcionan con
cualquier control enfocado sin tocar la selección estándar:

| Atajo | Acción | Nota |
|---|---|---|
| `Ctrl+1` / `Ctrl+2` / `Ctrl+3` / `Ctrl+4` | Conversación / Workspace / Modelos / Agente. | Navegación principal. |
| `Ctrl+L` | Limpia la consola. | No usa `Keys.C`, por lo que no interfiere con copiar. |
| `Ctrl+K` | Abre el selector rápido de modelo (local o API). | También desde el chip junto al campo de mensaje. |
| `Ctrl+M` | Activa o silencia los avisos de sonido. | Reproduce una muestra al reactivarlo. |
| `Ctrl+P` | Abre la paleta de comandos. | Búsqueda instantánea y selección con teclado. |
| `Ctrl+/` | Muestra la ayuda. | `Keys.Oem2` en teclado español. |
| `Esc` | Cancela la generación activa. | Usa el mismo mensaje `cancel` que el botón DETENER. |
| `Ctrl+C` / `Ctrl+Shift+C` | Copiar selección / copiar todo. | Comportamiento nativo de `RichTextBox`, sin cambios. |
| `Enter` / `Shift+Enter` | Enviar / salto de línea. | Gestionado por el campo de entrada. |

El REPL de consola acepta `Ctrl+L` para limpiar y `Ctrl+P` para listar comandos; `Shift+Tab` cicla
entre los agentes `primary`/`all` seleccionables. Los atajos se resuelven en la GUI, no en el worker:
el contrato del bridge sigue siendo texto sobre JSON.

## Puntos de extensión

- **Nuevo agente**: agregar un objeto a `config/agents.json` con `tools` y `prompt`; opcionalmente
  `mode` (`primary`, `subagent`, `all`) y `permissions` con overrides finos.
- **Nueva herramienta**: definir un handler y registrarla con `Register-ECTool` en
  `EC.Tools.psm1`; luego agregar el nombre a los agentes autorizados.
- **Nuevo proveedor de búsqueda**: implementar una función equivalente a las de `EC.Web.psm1` y
  derivarla en `Invoke-ECWebSearch`; debe respetar el cliente HTTP validado.
- **Otra fuente de conocimiento**: cambiar dataset, revisión, licencia y patrones en
  `config/ec.config.json → knowledge`; el normalizador admite JSON, JSONL, ShareGPT, mensajes e
  Instruction-IO.
- **Otro backend de recuperación**: sustituir la puntuación léxica de `EC.Knowledge.psm1` por un
  índice de postings o embeddings, conservando el límite de contexto y la atribución.
- **Otro motor local**: configurar `provider.exe` y sus argumentos; el contrato actual es un
  servidor compatible con `/v1/chat/completions`.
- **Otra marca**: cambiar `config/ec.config.json → brand` y el banner en `EC.REPL.psm1`.
- **Instrucciones del proyecto**: agregar `AGENTS.md` (o `CLAUDE.md`) al workspace, o declarar rutas
  y globs en `config/ec.config.json → instructions`.
- **Comando reutilizable**: crear `.ec/commands/<nombre>.md` con frontmatter y plantilla; se expone
  como `/<nombre>` sin recompilar.
- **Flujo profesional preconfigurado**: `.ec/commands/plan.md` (agente `plan`) y
  `.ec/commands/review.md` (agente `code`, solo lectura) ya vienen en el workspace. Se complementan
  con `/remember` para memoria entre sesiones y `/verify` para validar el proyecto.
- **Skill reutilizable**: crear `.ec/skills/<id>/SKILL.md` (o `.ec/skills/<id>.md`); el modelo lo
  carga bajo demanda con `load_skill`.
- **Política de permisos**: agregar reglas ordenadas en `config/ec.config.json → permissions.rules`;
  la última que coincide gana, salvo los hard denies del sandbox.
- **Otro destino de subagente**: declarar un agente con `mode: subagent` en `config/agents.json` y
  habilitarlo como destino de la herramienta `subagent`.

## Decisiones compatibles con OpenCode

| OpenCode | EC CLI |
|---|---|
| Agentes `build` / `plan` / `general` | `code` / `plan` + `review`, `sec`, `scan`, `router` |
| `Tab` para cambiar de agente | `/agent <nombre>` o botón **Agente** |
| Permisos por herramienta | `agents.json` + políticas en `ec.config.json` |
| Sesiones | `/session` |
| Modelos `provider/model` | Catálogo `local/model` + selector `/models` |
| Ubicación/proyecto | Selector `/workspace` + recientes y footer de contexto |
| Tools (bash, edit, read, grep) | `run_command`, `run_powershell`, `run_python`, `edit_file`, `read_file`, `search_text` |
| Provider configurable | `llama-server` portable por defecto |
| Herramientas de red | `web_search`, `web_fetch` y `browser`, con confirmación y política separada |
| Contexto del proyecto | `/knowledge` para una base RAG local, citada y acotada por turno |
| `AGENTS.md` / `CLAUDE.md` | Descubrimiento en el workspace, con `CLAUDE.md` como fallback |
| `.opencode/commands/*.md` | `.ec/commands/**.md` con `$ARGUMENTS` y `$1`, frontmatter `agent`/`model` |
| `.opencode/skills/<id>/SKILL.md` | `.ec/skills/<id>/SKILL.md` y `.ec/skills/<id>.md`, cargados con `load_skill` |
| Permisos `allow` / `ask` / `deny` por recurso | `permissions.rules` en configuración + overrides por agente |
| Adjuntar contexto con `@archivo` | `@ruta` y `@ruta#20-45` en la consola y en el campo de la GUI |
| Modo shell con `!comando` | `!comando` ejecuta localmente, sin pasar por el modelo |
| Subagentes (`mode: subagent`) | `mode: primary\|subagent\|all` + herramienta `subagent` |
| Compactación automática | `compaction.auto` con resumen extractivo determinista |
| Snapshots con `/undo` y `/redo` | Snapshots internos en `data/snapshots/`, sin commits ni cambios en Git |

## Build y tests verificados

```powershell
# Compila EC.exe, EC.GUI.exe y el icono
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Launcher.ps1

# Suite sin dependencias externas
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-Tests.ps1
```

La suite actual fue verificada con **679 PASS / 0 FAIL**. La compilación de ambos ejecutables también
fue verificada usando salidas temporales y `-NoIcon` para no escribir artefactos en el repositorio.

### Memoria y verificación del flujo

- `/remember [tema] [texto]` guarda `<workspace>/.opencode/context/<tema>-memory.json` de forma
  atómica: `.tmp`, validación con `ConvertFrom-Json` y `Move-Item -Force`. Solo acepta temas
  `^[a-z0-9-]+$`.
- `Get-ECMemoryContext` carga como máximo tres entradas `*-memory.json`, ordenadas por `date`, con
  tope de 2000 caracteres, y **concatena el resultado en el system prompt**. Los mensajes `system`
  sobreviven a la compactación; por eso la memoria no se inyecta como mensaje `user`.
- `/verify` recorre los JSON de configuración, compila `Build-Launcher.ps1` a un directorio temporal
  con `-NoIcon` y ejecuta la suite en un proceso separado. Limpia secuencias ANSI antes de parsear
  `Resultado: N PASS / M FAIL`, para no depender del color de la consola.

### Varios proyectos abiertos

`data/ui-state.json` incorpora `openWorkspaces` y `activeWorkspace` (máximo 8 proyectos). Cada
proyecto tiene una sesión propia en `security.sessionDir`, con nombre derivado del SHA256 de su ruta
(`ws-<hash>`), para que la conversación no se mezcle al cambiar de carpeta.

- `/workspace open <ruta>`, `/workspace list`, `/workspace next`, `/workspace prev` y
  `/workspace close [ruta]` gestionan la lista; `/workspace <ruta>` abre o cambia al instante.
- Al cambiar de proyecto se guarda la conversación actual y se restaura la del destino, incluido su
  agente. El mensaje `system` se reconstruye siempre con el workspace activo.
- La GUI lee directamente `data/ui-state.json` y muestra la sección **PROYECTOS** en la barra
  lateral.

### Pestañas de conversacion

Cada pestaña es una sesion independiente con id `tab-<8 hex>`, guardada en `sessions/tab-<id>.json`.
`ui-state.json` conserva `tabs` y `activeTabId`. Al cambiar se guarda la conversacion actual y se
restaura la del destino, incluido el agente. El worker publica `maxTabs` y `activeTabId` en el evento
`state`; la GUI dibuja una franja de pestañas sobre la consola y deshabilita `+` al llegar al limite.

`Get-ECMaximumTabs` define el limite:

- local: `floor(provider.ctx / ui.localTabContextChars)`, acotado por `ui.maxLocalTabs` y por un tope
  de 6. Valor actual: 3.
- API: `ui.apiMaxTabs` (64 por defecto).

Comandos: `/tab new`, `/tab list`, `/tab close`, `/tab next`, `/tab prev`, `/tab switch <id>`.
Atajos: `Ctrl+T`, `Ctrl+W`, `Ctrl+Tab`.

## Automatización de pruebas de interfaz (EcProbe / ecprobe.exe)

Para validar la interfaz gráfica sin depender de inspección visual manual, se creó
una herramienta de automatización completa (`ecprobe.exe`) que usa UI Automation
(.NET UIAutomationClient + UIAutomationTypes) y mensajes de ventana (PostMessage /
SendMessage) para interactuar con la GUI de forma programática.

### Capacidades de ecprobe.exe

| Comando | Descripción |
|---|---|
| `ecprobe <proceso> list` | Lista ventanas visibles del proceso con título y clase. |
| `ecprobe <proceso> tree <titulo> [max]` | Árbol de controles UIA con nombre, tipo, bounds, estado. |
| `ecprobe <proceso> text <titulo>` | Contenido del Document/RichTextBox principal (consola). |
| `ecprobe <proceso> buttons <titulo>` | Enumera todos los botones (InvokePattern) con HWND nativo. |
| `ecprobe <proceso> find <titulo> <query>` | Busca controles cuyo nombre contenga el texto. |
| `ecprobe <proceso> click <titulo> <nombre>` | Ejecuta Invoke/Toggle/Expand/Select sobre el control. |
| `ecprobe <proceso> press <titulo> <nombre> [N]` | WM_LBUTTONDOWN/UP directo al HWND del control (N veces). |
| `ecprobe <proceso> mouse <titulo> <nombre>` | SendInput con coordenadas absolutas (clic real). |
| `ecprobe <proceso> type <titulo> <nombre> <texto>` | WM_CHAR secuencia de caracteres al HWND. |
| `ecprobe <proceso> key <titulo> <nombre> <tecla>` | WM_KEYDOWN/UP (esc, enter, down, up, tab, letras). |
| `ecprobe <proceso> erase <titulo> <nombre> <N>` | Envía N backspaces (VK_BACK=0x08). |
| `ecprobe <proceso> force <titulo>` | SetForegroundWindow + AttachThreadInput + SwitchToThisWindow. |
| `ecprobe <proceso> topmost <titulo>` | SetWindowPos HWND_TOPMOST. |
| `ecprobe <proceso> focus <titulo> <nombre>` | SetFocus vía UIA. |

La sonda detecta el HWND nativo de cada control (`NativeWindowHandle`) y puede
enviar mensajes de ventana directamente, lo que evita problemas de foco cuando
otra aplicación (el navegador del usuario) está elevada y tapa la pantalla.

### Escritorio virtual de pruebas (ecdesk.exe)

Como la ventana del usuario (OpenCode/Chrome) siempre queda por encima incluso
con `HWND_TOPMOST`, se implementó `ecdesk.exe` que crea un escritorio virtual
aislado (`CreateDesktop` + `SetThreadDesktop` + `CreateProcess` con
`STARTUPINFO.Desktop`). En ese escritorio solo corre `EC.GUI.exe`, así que:

- Los clics sintéticos (PostMessage/SendMessage) llegan al control correcto.
- UI Automation ve los controles sin interferencias.
- Las pruebas pueden ejecutarse en paralelo sin "robar" el foco al usuario.

Uso:

```powershell
ecdesk.exe create ECTEST "C:\...\EC.GUI.exe"
ecdesk.exe run ECTEST ecprobe.exe EC.GUI list
ecdesk.exe run ECTEST ecprobe.exe EC.GUI press "EC CLI" "MODELO"
ecdesk.exe run ECTEST ecprobe.exe EC.GUI tree "Cambiar de modelo" 40
```

### Hallazgos de la automatización

Al ejecutar la sonda contra la GUI real se validó:

- **Selector de workspace** (`Ctrl+2` / botón Workspace): abre "Cambiar de workspace",
  muestra grupos (ACTUAL, RECIENTES, CARPETAS, ATAJOS, SUBCARPETAS) con
  encabezados, desambiguación de nombres duplicados ("Desktop (OneDrive)" vs
  "Desktop (nicot)"), campo de ruta manual con validación en vivo ("existe" /
  "no existe"), botón "Ver carpeta padre", "Explorar disco", y casilla
  "Incluir subcarpetas anidadas" que carga un nivel extra (42 items totales).
  `ToString()` de `EcWorkspaceEntry` ahora devuelve el nombre visible (no la
  ruta), así que lectores de pantalla y UIA anuncian la fila correctamente.

- **Selector de modelo** (`Ctrl+3` / botón Modelos / chip MODELO / `Ctrl+K`):
  abre "Seleccionar modelo (* activo, + favorito)" con 43 items (locales + API),
  filtro instantáneo (Edit HWND 3932630), detalle de dos líneas (nombre + id /
  proveedor + tamaño/contexto), botones Seleccionar / Cancelar, cierre por Esc.
  El filtro reduce a 9 items escribiendo "qwen". El chip del composer es un
  `EcActionButton` (secundario) con texto dinámico "MODELO: local/... [local]".

- **Selector de agente** (`Ctrl+4` / botón Agente): abre "Cambiar de agente"
  (760x560), 6 agentes de `config/agents.json`, filtro (Edit HWND 1181056),
  casilla "Solo agentes seleccionables" (TogglePattern), filas con badge
  ALL/PRI/SUB, nº herramientas, temperatura, detalle multilínea. Subagentes
  (router, scan, sec) visibles pero deshabilitados (botón "Usar el agente
  seleccionado" desactivado).

- **Composer**: campo multilínea "Entrada de comandos de EC CLI" (Edit), contador
  "N / 16384 caracteres", botón ENVIAR, sugerencias (Analizar proyecto, Revisar
  seguridad, Explicar codigo). `ecprobe` puede escribir, borrar, enviar Enter.

- **Consola**: Document con TextPattern legible; muestra banner IR3C5.CORE,
  estado (modelo, origen, motor, RED), y la salida del worker.

- **Ayuda** (`Ctrl+/` / botón Ayuda): modal con lista de comandos, atajos,
  filtrable, doble clic o botón "Insertar" pone el comando en el inputBox.

- **Configuración**: modal de 3 pestañas (GENERAL, MODELOS API, DESCARGAS),
  detectada por clase `Chrome_WidgetWin_1` (abre ventana de navegador para
  "Obtener clave" de proveedores API).

### Pruebas de regresión automatizadas

La sonda permite escribir tests que se ejecutan en el escritorio virtual:

1. Iniciar `EC.GUI.exe` en `ECTEST`.
2. `ecprobe list` → confirmar ventana principal.
3. `ecprobe press "EC CLI" "MODELO"` → abrir selector.
4. `ecprobe tree "Seleccionar modelo" 5` → validar items=43.
5. `ecprobe type "Seleccionar modelo" "3932630" "qwen"` → filtrar.
6. `ecprobe tree "Seleccionar modelo" 5` → validar items=9.
7. `ecprobe key "Seleccionar modelo" "3932630" "esc"` → cerrar.
8. `ecprobe press "EC CLI" "MODELO"` → reabrir.
9. `ecprobe click "Seleccionar modelo" "Seleccionar"` → confirmar selección.
10. `ecprobe text "EC CLI"` → validar que el chip cambió.

Todo esto se ejecuta sin interfaz gráfica visible para el usuario, en segundo
plano, y genera un archivo `probe-out.txt` con la salida completa para CI/CD.
