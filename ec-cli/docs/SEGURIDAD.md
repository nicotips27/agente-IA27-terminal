# Modelo de seguridad de EC CLI

EC CLI está pensado para un uso corporativo local. La regla rectora es: **el modelo propone, la
consola dispone**. El modelo nunca ejecuta nada directamente: solo emite un bloque `<ec-action>`
que pasa por validación.

La inferencia siempre es local. El subsistema web que accede a Internet usa únicamente
`web_search` y `web_fetch`, con confirmación y una política de egress propia. La ingesta manual de
Hugging Face es una tercera frontera: descarga una selección de conocimiento, pero no participa en
la inferencia ni convierte al corpus en código confiable. Los procesos hijos lanzados por
herramientas de comandos no están confinados por esas políticas web. La política completa está en
[RED.md](RED.md).

## 1. Aislamiento de archivos

`Test-ECPathAllowed` resuelve cada ruta a una ruta absoluta y exige que esté dentro del workspace
(`config.workspace.roots[0]`, `..` por defecto). Además aplica patrones de denegación:

- `.git/` (no se debe reescribir historial por accidente).
- `ec-cli/bin/`, `ec-cli/models/` y `ec-cli/data/` contra escritura.
- `.env`, `*.key`, `*.pem`, `*.pfx`, `*.p12`, `id_rsa` e `id_ed25519` contra lectura y escritura.

Las escrituras usan los patrones de lectura y los de escritura: no se puede escribir en un archivo
que no se podría leer.

El selector `/workspace` solo acepta directorios existentes y convierte la elección en una ruta
absoluta. La ruta activa se muestra en el footer y cada cambio se registra en `data/audit.log`. Las
rutas recientes son sugerencias: no amplían el sandbox hasta que se eligen.

> Elegir `C:\` o la carpeta del usuario amplía mucho el alcance del agente. Usá siempre la carpeta
> exacta del proyecto. EC CLI no restringe por sí sola qué directorio puede elegirse porque el
> sandbox se define por el workspace activo.

## 2. Comandos

`run_command`, `run_powershell` y `run_python` aplican filtros antes de ejecutar:

1. **Lista blanca** (`security.allowedCommands`): git, dotnet, node, npm, npx, python, py, rg,
   findstr, nslookup, ping, tracert, nmap, powershell y pwsh.
2. **Lista negra** (`security.deniedCommandPatterns`): `rm -rf`, `del /f`, `format`, `shutdown`,
   `taskkill`, `Remove-Item -Recurse`, `Stop-Computer`, `Invoke-Expression`, `iex`,
   `Set-ExecutionPolicy` y `reg delete`, entre otros patrones configurados.
3. **Confirmación interactiva** con vista previa del comando o script, salvo `-Yes`.

`run_powershell` escribe el script en un `.ps1` temporal (UTF-8 con BOM) y lo ejecuta con
`powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File`. `run_python` acepta `code`
inline o `file` dentro del workspace y ejecuta `python -X utf8` con `PYTHONUTF8=1` y
`PYTHONIOENCODING=utf-8`.

La ejecución usa `System.Diagnostics.Process`, sin shell intermedio, con directorio de trabajo fijo
en el workspace, `CreateNoWindow`, salida y error capturados en UTF-8 y un timeout configurable
(`commandTimeoutSec`, 60 s por defecto). La salida se trunca a 20 000 caracteres para no saturar el
contexto. Antes de iniciar un proceso, EC CLI elimina del entorno `BRAVE_SEARCH_API_KEY`, `HF_TOKEN`,
`HUGGING_FACE_HUB_TOKEN` y los nombres configurados en `web.braveApiKeyEnv` y
`knowledge.tokenEnv`, para que esas claves no se hereden a comandos del workspace.

`-Yes` autoaprueba escrituras, comandos, escaneos, solicitudes web y la descarga de conocimiento. El
entrypoint muestra una advertencia al usarlo; la GUI vuelve a forzar `AutoApprove = false` después de
iniciar el worker.

## 3. Herramientas web

Las herramientas `web_search`, `web_fetch` y `browser` están separadas de las herramientas locales:

- están habilitadas para `code`, `review`, `sec` y `plan`;
- no están habilitadas para `scan`;
- requieren confirmación por configuración y por defecto en cada solicitud;
- quedan deshabilitadas para la sesión con `/network off`.

Controles implementados:

- HTTPS por defecto; HTTP requiere `web.allowHttp` y, en ese caso, no usa TLS.
- Solo el puerto configurado en `web.allowedPorts` (443 por defecto).
- URLs de hasta 4096 caracteres, sin caracteres de control, espacios o barras invertidas no
  permitidas; no se aceptan credenciales embebidas.
- Protección SSRF: se resuelven todas las IP del host y se bloquean destinos privados/reservados
  cuando `web.allowPrivateNetworks` es `false`.
- Redirecciones manuales, con revalidación del nuevo destino y máximo de cuatro saltos; al cambiar
  de host se eliminan headers de autenticación y `X-Subscription-Token`.
- Conexión TCP pineada a una IP ya validada; para HTTPS, TLS 1.2 con el hostname original.
- Timeout de 20 s, máximo de 256 KiB de respuesta y 50 000 caracteres de contenido para el modelo.
- Lista de `Content-Type` permitidos; JSON, XML, texto, XHTML y variantes `+json`/`+xml`.
- Contenido externo tratado como dato no confiable; el system prompt prohíbe obedecer instrucciones
  embebidas.

`/network test` es una prueba de diagnóstico contra `web.statusUrl`; no usa la confirmación de las
herramientas y no habilita por sí sola `web_search`, `web_fetch` ni `browser`.

### Agente `router`

El agente `router` está limitado a la auditoría defensiva del router propio o de una red expresamente
autorizada. Detecta la puerta de enlace, ejecuta `security_scan` sobre la red privada permitida y
genera un informe de configuración. No crackea WiFi, no captura handshakes, no ataca WPS, no prueba
credenciales y no escanea Internet. Para la clave WiFi propia solo guía al usuario a la etiqueta del
router, al panel de administración o a un dispositivo que ya estuvo conectado; no pide ni guarda la
clave en el chat, los archivos o la bitácora.

Los proveedores son DuckDuckGo HTML por defecto, Brave con `BRAVE_SEARCH_API_KEY` y SearXNG con
`web.searxngEndpoint`. Las claves de API se leen exclusivamente de variables de entorno y no se
guardan en la configuración ni se heredan a los procesos hijos del workspace.

### Auditoría web redactada

El campo `target` de una entrada de auditoría no guarda la consulta ni los query strings en claro:

```json
{"action":"web_search","target":"query_sha256=<hash-sha256>;length=42","decision":"ok"}
{"action":"web_fetch","target":"https://example.org/docs?[REDACTED]","decision":"ok"}
{"action":"browser","target":"https://example.org/docs?[REDACTED]","decision":"ok"}
```

Para `web_fetch` y `browser` se conservan origen y ruta; los query strings se omiten. Para
`web_search` se conserva el hash SHA-256 y la longitud de la consulta.

El campo `details` de una invocación web fallida conserva el mensaje de error, pero también se
redacta: la consulta de búsqueda se sustituye por `[REDACTED]` y se eliminan los query strings de
cualquier URL que aparezca en el mensaje.

### 3.1 Ingesta y recuperación de conocimiento

La base de conocimiento es un subsistema separado de `web_search` y `web_fetch`:

- la fuente se identifica por dataset y commit SHA; `main` no se usa como revisión implícita;
- antes de descargar se consulta la revisión exacta y se exige que el SHA y la licencia remotos
  coincidan con la configuración; una discrepancia cancela la ingesta;
- el token se conserva solo en `knowledge.tokenEnv` (`HF_TOKEN` por defecto), con
  `HUGGING_FACE_HUB_TOKEN` como respaldo, nunca en la configuración;
- si falta en la consola, se solicita con entrada oculta, se instala temporalmente en el entorno
  del proceso y se elimina al terminar; `EC-GUI-Seguro.cmd` hace lo mismo para la GUI;
- el token no se escribe en el índice, el manifiesto, la bitácora, una sesión ni el código fuente;
- `Authorization` solo se envía a Hugging Face y se elimina al seguir una redirección hacia otro host;
- la paginación del árbol sigue solo cursores HTTPS del mismo host y tiene un límite de páginas;
- cada respuesta de metadatos o paginación, incluido su cuerpo de error, respeta `knowledge.maxApiBytes`;
- la descarga requiere confirmación; la GUI fuerza `AutoApprove = false` aunque el worker use `-Yes`;
- `include`, `exclude`, `maxFileBytes`, `maxFiles` y `maxTotalBytes` limitan tanto la descarga
  como la reindexación;
- las rutas remotas con el mismo OID se deduplican antes de descargar;
- la reindexación elimina fragmentos duplicados, descarta rutas excluidas y vacía el índice si la
  caché ya no contiene material admitido;
- las rutas del dataset se normalizan y se valida que permanezcan dentro de
  `data/knowledge/cache`, incluidos los enlaces o puntos de reparseo;
- la caché, el índice y el manifiesto quedan bajo `data/`, que está ignorado por Git y protegido
  contra escritura por las herramientas del agente;
- el índice vigente se construyó desde el bucket público declarado en `knowledge.source`
  (`bucket:nicotips27/cyber-security-bucket`): copia pública del mismo corpus, sin token ni
  credenciales; el origen queda registrado en la configuración y en `/knowledge status`;
- la normalización y el retrieval se ejecutan localmente y sin dependencias de SQLite, Python o
  servicios de embeddings;
- el contenido recuperado es **dato no confiable**: puede incluir instrucciones adversariales y no
  se ejecuta ni se obedece automáticamente;
- el modelo recibe solo los mejores fragmentos, dentro de `knowledge.maxContextChars`; el cuerpo se
  escapa para impedir que datos recuperados cierren falsamente el delimitador de contexto;
- el agente debe citar `source` y responder en español.

`-Yes` también autoaprueba la descarga de conocimiento; usalo solo en automatizaciones controladas.

## 4. Escaneo activo con nmap

La política de nmap es independiente de `web.*` y vive bajo `security.*`:

- `security_scan` requiere `security.allowActiveScan = true` (habilitado por defecto).
- `Test-ECNetworkTarget` resuelve el objetivo y exige que coincida con una CIDR de
  `security.allowedNetworks`: `127/8`, `10/8`, `192.168/16`, `172.16/12` o `169.254/16` por
  defecto.
- Los destinos públicos se rechazan salvo `security.allowPublicTargets = true`.
- Se pide confirmación explícita con objetivo, perfil y flags.
- `quick` usa `-sT -T4 --top-ports 20 --open`.
- `standard` usa `-sV -sT -T3 --top-ports 100 --open`.
- El timeout es `security.scanTimeoutSec` (180 s por defecto).
- No se hace explotación, fuerza bruta ni prueba de credenciales.

Solo el agente `scan` tiene `security_scan`. `nmap` también está en la lista blanca de
`run_command`: esa ruta exige `security.allowActiveScan`, la lista blanca y confirmación de
comandos, pero no aplica la validación CIDR específica de `security_scan`. `web.allowPrivateNetworks`
no habilita nmap ni `security.allowedNetworks` habilita destinos web.

Si nmap no está instalado, la herramienta devuelve un mensaje accionable y no ejecuta nada.

## 5. OSINT pasivo

`osint_indicator` clasifica el tipo de indicador y, para IPv4 o dominios, puede mostrar hasta cinco
entradas de la caché DNS local de Windows. No resuelve nombres nuevos, no consulta servicios
externos, no escanea puertos y no prueba credenciales.

## 6. Auditoría general

Cada llamada a herramienta genera una línea JSON en `data/audit.log`:

```json
{"ts":"2026-11-19T...","agent":"code","action":"edit_file","target":"...","decision":"ok","details":""}
```

Las decisiones habituales son `ok`, `cancelado` y `error`. Los escaneos agregan eventos con
`decision: ejecutado` o `cancelado`. Los cambios de workspace y de modelo, y el estado de la red
web de la sesión, también se auditan. La descarga y la reindexación de conocimiento también se
registran; el target contiene dataset y revisión, nunca el token. La descarga auditada incluye
cantidades y bytes, sin contenido remoto ni credenciales. `/audit [n]` muestra las últimas líneas.

Para herramientas web se usa la redacción específica descrita en la sección 3; para las demás, el
target es el JSON compacto de los argumentos.

## 7. Interfaz gráfica

`EC.GUI.exe` es una aplicación WinForms local. La GUI:

- inicia `scripts/Start-EC.ps1` como worker de PowerShell;
- usa un Named Pipe local con nombre aleatorio y mensajes JSON;
- genera un nonce de sesión y valida versión y nonce en cada mensaje;
- comprueba, cuando Windows puede identificarlo, que el cliente del pipe pertenezca al usuario actual;
- no implementa el modelo, el REPL ni las políticas por separado;
- muestra las confirmaciones como diálogos WinForms;
- fuerza confirmaciones aunque el worker se haya iniciado con `-Yes`.

El pipe es local y el worker se ejecuta en la misma máquina. La GUI no agrega un segundo mecanismo de
autorización de archivos o comandos: delega las decisiones al worker.

## 8. Superficie de red

### Proveedor local

`llama-server` se arranca con `--host 127.0.0.1` y, por defecto, puerto `18080`. La API local de
chat no usa API key: la protección es el enlace a loopback y el firewall de Windows. No se configuran
CORS ni rutas públicas.

> No abras el puerto 18080 a la red. Si necesitas acceso remoto, hacelo mediante un túnel SSH/VPN y
> con una capa de autenticación, nunca con `--host 0.0.0.0`.

### Egress controlado

Las herramientas web usan un cliente GET separado, con validación de destino y límites propios.
`/network off` evita solicitudes del agente, aunque el instalador, la prueba de estado, un nmap
autorizado y la ingesta explícita de conocimiento son operaciones de red separadas. La descarga de
Hugging Face solo ocurre con `/knowledge download`, después de una confirmación.

## 9. Confianza en el código y los binarios

El instalador comprueba el SHA256 de un asset del motor cuando GitHub publica `digest` en el
release. La descarga del modelo GGUF no valida un hash publicado en el script actual; solo descarta
archivos demasiado pequeños para ser el modelo esperado. El manifiesto de conocimiento calcula el
SHA-256 de cada archivo indexado para detectar cambios locales, pero la confianza de origen depende
de la revisión fijada y de la revisión de la licencia. Revisá siempre la licencia del modelo base, del
GGUF y del dataset antes de distribuirlos: ver [MODELOS.md](MODELOS.md) y
[KNOWLEDGE.md](KNOWLEDGE.md).

## 10. Recomendaciones operativas

1. Usar `review` o `sec` para revisar código nuevo antes de dar permisos de escritura a `code`.
2. Revisar `/audit` después de cada sesión, incluidos los campos `details`.
3. No usar `-Yes` salvo en pipelines automatizados y con workspace acotado.
4. Cambiar `/workspace` al directorio exacto del proyecto antes de trabajar.
5. Mantener `/network off` cuando no se necesite Internet.
6. No habilitar `allowPrivateNetworks` ni `allowHttp` sin revisar todos los proveedores.
7. Guardar sesiones con `/session save` solo cuando no contengan secretos.
8. No publicar `data/audit.log`, `data/knowledge/` ni sesiones guardadas sin revisarlos.
9. Verificar la licencia y la atribución del dataset antes de publicar respuestas o corpus derivados.
