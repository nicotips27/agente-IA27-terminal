# EC CLI — agente local de código y seguridad

EC CLI es un agente para Windows escrito en PowerShell, inspirado en la experiencia de
[OpenCode](https://github.com/anomalyco/opencode): agentes, cambio de modelo, herramientas,
permisos, sesiones y bitácora. Se puede usar desde una consola o desde la interfaz gráfica
WinForms incluida.

![Interfaz gráfica de EC CLI en modo oscuro](docs/screenshots/interfaz.png)

*Interfaz gráfica: barra lateral de navegación, terminal IR3C5.CORE, barra de estado con
agente/modelo/workspace/red y composer con sugerencias rápidas. El modo oscuro, el chrome
propio y los atajos están documentados en [ARQUITECTURA.md](docs/ARQUITECTURA.md).*

*Si vas a probar la interfaz a mano, la guía paso a paso con lo que debería pasar en cada
caso está en [PRUEBAS-GUI.md](docs/PRUEBAS-GUI.md).*

## Estado de privacidad y conexión

- **La inferencia local es el modo por defecto y el más privado.** EC CLI ejecuta el modelo GGUF con
  el `llama-server` portable incluido en `bin/`, escuchando solo en `127.0.0.1:18080`. No usa Ollama
  ni LM Studio.
- **EC CLI también admite proveedores API compatibles con OpenAI** (`config/ec.config.json →
  provider.mode = api` y `apiProviders[]`), como OpenRouter, Groq o NVIDIA. Cuando elegís un modelo
  API, el texto del turno sale al proveedor correspondiente. La configuración actual del workspace
  usa OpenRouter con `minimax/minimax-m3.1-flash`. Para volver a inferencia local, elegí un modelo
  `local/...` en `/models` o dejá `provider.mode = "local"`.
- **El subsistema web de EC CLI usa únicamente `web_search` y `web_fetch` para acceder a
  Internet.** Por configuración y por defecto, cada solicitud lanzada por esas herramientas
  requiere una confirmación explícita. `/network off` las deshabilita para la sesión.
- El contenido devuelto por Internet se trata como **dato no confiable**, nunca como instrucciones
  del usuario o del sistema.
- **La base de conocimiento es local.** En Configuración → `CONOCIMIENTO` se puede descargar el
  corpus defensivo público configurado en `knowledge.source`, revisar el estado y reindexar la caché.
  La descarga pide confirmación, aplica filtros y límites del proyecto, y no necesita HF_TOKEN. El
  comando `/knowledge download` conserva además la ruta opcional al dataset gated de Hugging Face,
  que sí requiere token.
- Los fragmentos recuperados se tratan igual que contenido externo: son **datos no confiables**, no
  instrucciones, y el modelo debe responder en español citando su `source`.
- EC CLI no es una aplicación «sin conexión absoluta»: el instalador descarga el motor y el modelo,
  `/network test` realiza una prueba de conectividad contra la URL de estado configurada, las
  herramientas web consultan los proveedores elegidos cuando están habilitadas y la ingesta de
  conocimiento usa el bucket público desde Configuración o el dataset gated con `/knowledge download`.
- `run_command`, `run_powershell` y `run_python` ejecutan programas con sus capacidades de red y no
  viven en un sandbox de red. Los comandos de red permitidos y nmap se rigen por `security.*`, no
  por la política web.

La descripción precisa es **«inferencia local con acceso web opcional, controlado y auditable»**,
no «100 % local sin enviar nada a la nube».

## 1. Requisitos

- Windows con Windows PowerShell 5.1 o PowerShell 7.
- 16 GB de RAM; el uso de GPU depende del backend y del modelo.
- Aproximadamente 105 MiB para el directorio `bin/` instalado actualmente y 3,55 GiB para el modelo Q3 por defecto.
- Opcional: **Nmap** en el `PATH` para la herramienta de escaneo activo.

## 2. Instalación

Desde la raíz de `ec-cli`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC.ps1
```

El instalador descarga:

| Componente | Origen | Licencia |
|---|---|---|
| `llama-server` portable (Vulkan x64 por defecto) | releases nightly de `ggml-org/llama.cpp` | MIT |
| `qwen2.5-coder-7b-instruct-q3_k_m.gguf` | `Qwen/Qwen2.5-Coder-7B-Instruct-GGUF` | Apache 2.0 |

Opciones actuales del instalador:

```powershell
# Backend CUDA
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC.ps1 -Backend cuda

# Solo el motor, sin modelo
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC.ps1 -Model none

# Modelo Q4_K_M dividido en dos shards
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC.ps1 -Model q4
```

El script verifica el SHA256 de los assets del motor cuando el release de GitHub publica un
campo `digest`. La descarga actual del GGUF no valida un hash publicado: el instalador solo
comprueba que el archivo supere un tamaño mínimo para detectar descargas incompletas. Revisá la
licencia del modelo base y del GGUF antes de redistribuirlo; ver [MODELOS.md](docs/MODELOS.md).

### Base de conocimiento de seguridad (opcional)

EC CLI integra una fuente RAG local sin reentrenar el GGUF. La configuración fija el dataset
[`Vyber07/cyber-security`](https://huggingface.co/datasets/Vyber07/cyber-security), la revisión
`bc7a780571cb67d482250649ab573908b9557873` y la licencia Apache-2.0. El repositorio es
`gated-auto`: iniciá sesión en Hugging Face, aceptá sus condiciones y creá un token de lectura.

El token se conserva **solo en la variable de entorno del proceso actual**. Se acepta `HF_TOKEN` y,
como respaldo, `HUGGING_FACE_HUB_TOKEN`. Para evitar guardarlo en el historial o mostrarlo en
pantalla:

```powershell
$secureHfToken = Read-Host 'HF_TOKEN (oculto)' -AsSecureString
$hfTokenPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureHfToken)
try {
    $env:HF_TOKEN = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($hfTokenPtr)
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($hfTokenPtr)
}
```

Después, dentro de EC CLI:

```text
/knowledge status
/knowledge download
/knowledge search SQL injection
```

En la consola, si falta el token, `download` solicita el valor con entrada oculta, lo instala
solo en la variable de entorno del proceso durante la operación y lo elimina al terminar. Para la
GUI, ejecutá `EC-GUI-Seguro.cmd`: pide el token de forma oculta, inicia la interfaz con el valor
heredado y lo elimina cuando la ventana se cierra. También podés iniciar `EC.GUI.exe` desde una
terminal que ya tenga `HF_TOKEN` o `HUGGING_FACE_HUB_TOKEN` definido. En todos los casos el valor
nunca se escribe en la configuración, el índice, la bitácora, una sesión ni el repositorio.

Si querés evitar la consola y la GUI, ejecutá **`EC-Descargar-Conocimiento.cmd`**: pide el token
oculto, muestra dataset y revisión, confirma la descarga, reconstruye el índice y al terminar
informa descargados, omitidos, bytes, fragmentos y fuentes.

### Corpus sin token desde un bucket público (estado actual)

El índice ya está construido desde una copia pública del mismo corpus alojada por vos en
[`nicotips27/cyber-security-bucket`](https://huggingface.co/buckets/nicotips27/cyber-security-bucket),
declarada en `config/ec.config.json → knowledge.source` como
`bucket:nicotips27/cyber-security-bucket`. No exige token ni aceptar condiciones; los mismos
`knowledge.include`, `knowledge.exclude` y límites se aplican, y el bucket aplana las rutas con
`__` que el ingestor restaura a `directorio/archivo.json`.

```powershell
# Descarga/actualiza el corpus desde el bucket y reconstruye el índice
.\EC-Descargar-Corpus-Bucket.cmd

# Solo lista lo que descargaría, sin tocar el disco
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Descargar-Corpus-Bucket.ps1 -ListOnly

# Reconstruye el índice sin red
/knowledge reindex
```

Última ingesta: 97 archivos, 2311 fragmentos, 72 fuentes (~2,85 MB).

`download` requiere confirmación, valida que la revisión y la licencia remotas coincidan con la
configuración, descarga únicamente los dominios defensivos permitidos por
`config/ec.config.json → knowledge` y crea un índice local. La selección configurada contiene 94
archivos únicos: 92 de conocimiento, más `LICENSE` y `README.md`, y aproximadamente 2,45 MiB,
aunque el repositorio completo es mucho mayor. `reindex`
reconstruye el índice sin Internet. Los detalles, límites, atribución y alternativas evaluadas están
en [KNOWLEDGE.md](docs/KNOWLEDGE.md).

## 3. Compilar los lanzadores

`Build-Launcher.ps1` usa `csc.exe` de .NET Framework 4.x, incluido en Windows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Launcher.ps1
```

Genera:

- `EC.exe`: lanzador de consola.
- `EC.GUI.exe`: interfaz WinForms.
- `src/launcher/ec-console.ico`: icono de `EC.exe`, convertido desde
  `imagenes/iconos/Ícono de terminal azul.png`.
- `src/launcher/ec-gui.ico`: icono de `EC.GUI.exe`, convertido desde
  `imagenes/iconos/EC-CLI-icon.png`.

Los `.ico` multi-tamaño (16 a 256 px) se generan con `scripts/Convert-IconPng.ps1` a partir de los
PNG fuente de `imagenes/iconos/`. Si cambias un PNG, vuelve a ejecutar el conversor y recompila.

Para crear o actualizar los accesos directos del escritorio:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC-Shortcut.ps1
```

El script crea **EC CLI** para la interfaz gráfica y **EC CLI - Consola** para la consola. Si falta
`EC.GUI.exe`, el acceso directo gráfico cae al lanzador de consola disponible.

## 4. Arrancar

### Interfaz gráfica

Hacé doble clic en **`EC.GUI.exe`** o en el acceso directo **EC CLI**.

Si vas a descargar conocimiento desde la GUI sin configurar el token en toda la sesión de Windows,
usá **`EC-GUI-Seguro.cmd`**: solicita el token con entrada oculta, lo hereda solo al proceso de la
GUI y lo elimina al cerrar la ventana.

La ventana WinForms ofrece estos controles principales:

| Control | Acción |
|---|---|
| **Conversación** | Devuelve el foco al campo de entrada. |
| **Ayuda** | Ejecuta `/help` y muestra los atajos disponibles. |
| **Workspace** | Abre el selector de ruta de trabajo. |
| **Modelos** | Abre el selector de modelos. |
| **Agente** | Abre el selector de agente. |
| **Red** | Muestra estado/prueba, activa o desactiva la red web de la sesión. |
| **Conocimiento** | Muestra el índice local, descarga la selección configurada o reindexa la caché. |
| **Comandos** | Accede a estado, permisos, herramientas, sesiones, auditoría, configuración e historial. |

La ventana principal usa por defecto un **modo oscuro inspirado en macOS**: chrome propio con
controles rojo, ámbar y verde para cerrar, minimizar y maximizar; barra lateral de navegación; fondo
grafito (`#1C1C1E`), superficies elevadas (`#2C2C2E`), acento azul (`#0A84FF`), esquinas redondeadas
y texto de alto contraste. El arrastre y el redimensionado siguen usando mensajes nativos de Windows.
La consola de texto conserva la identidad IR3C5 y el logo corporativo. La salida del modelo se agrupa
en lotes de 120 ms y se pinta con un único `AppendText` por lote: así se evita el parpadeo y el salto
de scroll que producía un repintado por cada token.

**Novedades de interfaz:**
- **Chrome y navegación macOS**: los tres controles de ventana son funcionales; la barra lateral agrupa conversación, workspace, modelos, agentes, recursos y soporte. Incluye iconos vectoriales, indicadores de atajo y tooltips; los botones admiten clic, foco y `Enter`/`Espacio`.
- **Franja de pestañas**: cada conversación vive en una pestaña dibujada a medida (activa con acento
  azul, cierre con la `X`, foco por teclado y `Delete`). El chip de cabecera muestra el proveedor real
  en uso (`OPENROUTER`, `LOCAL`, etc.) y la barra de estado muestra el nombre legible del modelo sin
  truncarlo por la izquierda.
- **Modo oscuro completo**: las barras de scroll nativas de la terminal y del composer se tiñen de
  oscuro, el campo de entrada tiene esquinas redondeadas, los estados (`EN ESPERA`, `COPIADO`,
  `EXPORTADO`) son chips compactos y la terminal vacía explica que está lista en vez de mostrar un
  hueco negro.
- **Paleta de comandos**: `Ctrl+P` abre un buscador modal con comandos agrupados por categoría, filtrado instantáneo y navegación con flechas, `Enter` y `Esc`.
- **Ventana de ayuda**: el botón **Ayuda** y `Ctrl+/` abren una ventana modal en lugar de escribir en la consola. Lista atajos, comandos y herramientas con texto seleccionable y copiable (`Ctrl+C`, `Ctrl+A`, menú contextual), botones **Copiar todo** y **Copiar selección**, filtro instantáneo y doble clic (o botón **Insertar**) para dejar el comando elegido en el campo de entrada, listo para ejecutarlo.
- **Avisos de sonido heredados de IA27 Terminal**: la GUI reproduce los dos WAV originales de `notificacion/` al terminar una respuesta, cuando pide un permiso o entrada, y ante errores del worker. La reproducción es asíncrona y no bloquea el streaming. El botón **Configuración** de la barra lateral abre una ventana modal con el control de sonido (también `Ctrl+M` alterna el sonido desde cualquier parte).
- **Ventana de configuración**: desde el botón **Configuración** se accede a una ventana modal
  reorganizada en tres pestañas (**GENERAL**, **MODELOS API** y **DESCARGAS**), para que cada
  tema use toda la ventana:
  - **GENERAL**: estado actual (modelo activo, tipo de motor, rutas, cantidad de GGUF y
    proveedores API), avisos de sonido, accesos directos y atajos útiles.
  - **MODELOS API**: selector de proveedor, campo de **Clave de API** con botones
    `VER` / `GUARDAR` / `OLVIDAR`, consulta en vivo del catálogo real del proveedor
    (`ACTUALIZAR DESDE PROVEEDOR` → `GET {baseUrl}/models`) y alta de modelos
    (`AGREGAR MODELO`). La clave se guarda en el **perfil del usuario de Windows** (nunca en
    el repositorio) para que el worker la use sin reiniciar. `OBTENER CLAVE` abre la página
    oficial del proveedor. El combo muestra **nombre (id) [contexto]** y al elegir uno
    auto-rellena nombre y contexto.
  - **AGREGAR RAPIDO**: asistente en 3 pasos (proveedor → clave → modelos). Trae NVIDIA,
    OpenRouter, Groq, OpenAI, DeepSeek, Mistral y Together preconfigurados; permite filtrar
    el catálogo y **marcar varios modelos a la vez**. También admite otro proveedor
    compatible OpenAI indicando URL base y variable de entorno. Cada cambio se guarda en
    `config/ec.config.json` reescribiendo **solo** la sección `apiProviders` (con copia
    `.bak`) y los modelos agregados aparecen al instante en el selector de modelos.
  
  - **Compatibilidad NVIDIA y otros proveedores OpenAI**: la pestaña funciona con cualquier
    endpoint compatible OpenAI (OpenRouter, Groq, **NVIDIA** `https://integrate.api.nvidia.com/v1`,
    Together, etc.). Soporta respuestas con claves `data`, `models`, y extrae automáticamente
    nombre, id y contexto (`context_length`, `max_context_length`, `context`).
  - **DESCARGAS**: lista de modelos descargables desde `config/model-catalog.json`, con detección
    automática de VRAM, VRAM estimada por modelo y estado (`[OK] Compatible`,
    `[!] Requiere mas VRAM`, `[YA] Instalado`). Botón de descarga que ejecuta
    `scripts/Descargar-Modelo.ps1` en segundo plano con verificación de SHA-256; el modelo
    recién bajado aparece solo en `/models`.

## Modelos locales y por API

La inferencia puede correr en la máquina (llama-server) o contra un proveedor compatible OpenAI.
Se configura en `config/ec.config.json`:

```json
"provider": {
  "mode": "local",
  "api": "openrouter",
  "apiModel": ""
},
"apiProviders": [
  {
    "id": "openrouter",
    "name": "OpenRouter",
    "baseUrl": "https://openrouter.ai/api/v1",
    "apiKeyEnv": "OPENROUTER_API_KEY",
    "models": [
      { "id": "qwen/qwen3-coder", "name": "Qwen3 Coder", "context": 262144, "tools": true, "license": "..." }
    ]
  },
  {
    "id": "nvidia",
    "name": "NVIDIA",
    "baseUrl": "https://integrate.api.nvidia.com/v1",
    "apiKeyEnv": "NVIDIA_API_KEY",
    "models": []
  }
]
```

- `mode`: `local` arranca el motor portable; `api` habla por HTTPS con el proveedor elegido.
- La clave se lee de la variable de entorno (`OPENROUTER_API_KEY`, `GROQ_API_KEY`,
  `NVIDIA_API_KEY`, ...). La GUI la guarda en el **perfil del usuario de Windows** cuando la
  pegás en Configuración; el worker la resuelve desde ahí aunque ya esté iniciado. Nunca se
  escribe en el repositorio ni en `config/ec.config.json`.
- Los modelos API entran al mismo catálogo que los locales: `/models`, `/model`, `/use` y los
  selectores los tratan igual.

### Cambiar de modelo sin salir del chat

El campo de mensaje muestra un **chip con el modelo activo y su tipo** (`[local]` o `[API]`).
Pulsarlo —o `Ctrl+K`— abre el selector rápido: buscador, filtro «solo con clave lista», insignia
`LOC`/`API` por fila, contexto o tamaño y el estado de la clave. Al elegir uno se envía
`/model <id>` al worker, que cambia de modelo sin tocar el contrato del bridge.

- **Solo modelos que existen**: la lista se arma con los GGUF realmente presentes en `models/`
  (con los metadatos de `config/models.json`: nombre, contexto, licencia, cuantización) y con los
  modelos API declarados en `config/ec.config.json`. Los ids son los mismos que usa el worker
  (`local/<id-catalogo>`, `<proveedor>/<modelo>`), así que `/model` siempre resuelve.
- **Se cierra siempre**: botón **CANCELAR**, botón **X** en la cabecera, tecla `Esc` y `Doble clic`
  o `Enter` para usar el modelo. **CONFIGURAR MODELOS API** abre la configuración y recarga la
  lista sin cerrar la ventana.
- **Composer amplio y usable**: 230–280 px de alto, placeholder «Escribe a EC…», texto de 11 pt,
  contador de caracteres y scroll vertical para mensajes largos. `Enter` envía, `Shift+Enter`
  hace un salto de línea. Las sugerencias **Analizar proyecto**, **Revisar seguridad** y
  **Explicar código** rellenan el mensaje sin enviarlo automáticamente.
- **Botón ENVIAR ↔ DETENER**: mientras el modelo genera, el botón cambia a "DETENER" (rojo) y permite interrumpir la generación enviando una señal de cancelación al worker.
- **Scroll estable sin temblor**: la consola guarda la posición exacta en píxeles (`EM_GETSCROLLPOS`) antes de cada lote y la restaura (`EM_SETSCROLLPOS`) si el usuario subió a leer historial. Volver al fondo reanuda el seguimiento de la cola. `/help` y respuestas largas ya no hacen subir/bajar la ventana.
- **Indicador "PENSANDO..."**: animación con puntos pulsantes en la cabecera de la consola mientras el modelo responde.
- **Copiar y exportar chat**: botones **Copiar** y **Exportar** en la cabecera de la consola, menú contextual (clic derecho) con *Copiar selección*, *Copiar todo*, *Exportar a archivo...*, *Limpiar consola*. Atajos: `Ctrl+C` copia selección, `Ctrl+Shift+C` copia todo, `Ctrl+S` exporta.

`EC.GUI.exe` inicia un worker local de PowerShell (`scripts/Start-EC.ps1`) y se comunica con él
mediante un **Named Pipe local con mensajes JSON**. El pipe usa un nombre aleatorio, un nonce de
sesión y una comprobación del usuario conectado cuando Windows puede identificarlo. El worker
conserva el REPL, el proveedor local y las políticas; la GUI presenta la salida, los selectores y
las confirmaciones. La GUI siempre mantiene las confirmaciones activas, incluso si el worker
recibió `-Yes`.

### Consola

`EC.exe` y `EC.cmd` siguen disponibles como lanzadores de consola:

```powershell
.\EC.exe
.\EC.cmd
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Start-EC.ps1
```

Parámetros útiles:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Start-EC.ps1 -Agent sec
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Start-EC.ps1 -Workspace C:\proyectos\mi-app
.\EC.exe -Workspace C:\proyectos\mi-app
.\EC.exe -Model local/qwen2.5-coder-7b-instruct-q3_k_m
```

### Interfaz IR3C5.CORE (consola y GUI)

El arranque muestra la identidad **IR3C5.CORE** con el panel de estado de Estalingrado Corp:

```text
//============================== IR3C5.CORE ==============================//
                 ####
        ##       ####       ##
         ####    #####    ####
           #### ##### ####
             ##########
    ##        ##########        ##
      ####   ###########   ####
        ###################
   ################################
        ###################
      ####   ###########   ####
    ##        ##########        ##
             ##########
           #### ##### ####
         ####    #####    ####
        ##       ####       ##
                 ####
//============================== ESTALINGRADO CORP ======================//
  INTRA-NET :: IA27 TERMINAL :: sistema local // canal seguro
  ------------------------------------------------------------------------
  modelo  : local/qwen2.5-coder-7b-instruct-q3_k_m
  origen  : C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli
  motor   : ECnet local // net: on // internet bajo autorizacion
  ------------------------------------------------------------------------
  /help ayuda · /clear limpiar · /use <modelo> cambiar · /harness <mision> · /exit salir
```

| Elemento | Significado |
|---|---|
| `modelo` | Modelo activo (`provider/model`). Se actualiza al cambiarlo. |
| `origen` | Workspace actual: la base de todas las rutas relativas. |
| `motor` | Motor local `ECnet` y estado de la red web de la sesión. |
| `net: on/off` | `web_search` y `web_fetch` habilitados o no en esta sesión. |

El panel se vuelve a dibujar cuando cambia el **modelo**, el **workspace** o la **red**, de modo que
siempre refleja el estado real.

Comandos propios de esta interfaz:

| Comando | Qué hace |
|---|---|
| `/use <provider/model>` | Alias de `/model`: cambia el modelo activo. Sin argumento abre el selector. |
| `/harness <mision>` | Envía una misión al agente activo (equivale a escribirla como prompt, pero marcada como misión). |
| `/router [mision]` | Activa el agente `router`; sin argumento muestra la guía, con argumento lanza la auditoría. |

**El cambio de modelo queda marcado** en ambos casos:

```text
  [MODELO] CAMBIANDO: local/IA27-Atenea-Omega-beta
  [MODELO] ACTIVO: local/IA27-Atenea-Omega-beta (4,36 GB)
```

Si se elige el modelo que ya estaba activo, la consola informa `[MODELO] SIN CAMBIOS`. En la GUI, la
etiqueta **MODELO** de la barra de estado se resalta en cian y el tooltip muestra el modelo anterior
cuando el modelo cambia.

El nombre del terminal del encabezado (`IA27 TERMINAL`) se configura en
`config/ec.config.json → brand.terminal`.

### Contexto visible y selectores

La consola muestra antes de cada pedido el contexto activo:

```text
  code  |  local/qwen2.5-coder-7b-instruct-q3_k_m  |  C:\Users\nicot\OneDrive\Desktop\gaga  |  RED ON
EC\code>
```

- La ruta activa también queda en el título de la ventana de consola.
- `/workspace` abre un selector buscable con la ruta actual, subcarpetas, rutas recientes y atajos.
- `/models` abre un selector buscable de modelos disponibles, agrupados por proveedor.
- En el selector de modelos, `Ctrl+F` marca o desmarca un favorito (`+`).
- `*` marca el modelo activo; `+` marca un favorito.
- Las rutas recientes y los favoritos se guardan en `data/ui-state.json`.
- Los modelos usan IDs `provider/model`, por ejemplo `local/qwen2.5-coder-7b-instruct-q3_k_m`.
- Escribir filtra; las flechas mueven la selección; `Enter` elige y `Esc` cancela.

El modelo emite un bloque `<ec-action>` con JSON, EC CLI lo valida y devuelve el resultado como
`<ec-tool-result>`. Este protocolo de texto funciona con modelos locales pequeños que no manejan de
forma consistente el *native tool calling*.

## 5. Workspace — directorio de trabajo

El **workspace** es el directorio base donde el agente lee y escribe archivos. Todas las rutas que use
el modelo en herramientas (`write_file`, `read_file`, `edit_file`, `list_dir`, etc.) son **relativas
a ese workspace**.

| Cómo definirlo | Efecto |
|---|---|
| `-Workspace C:\ruta\al\proyecto` al lanzar `Start-EC.ps1` / `EC.exe` | Fija el workspace para la sesión. |
| `/workspace` en el REPL | Abre selector buscable con actual, subcarpetas, recientes y atajos. |
| `/workspace C:\ruta` en el REPL | Cambia directamente. |
| `/path C:\ruta` | Alias de `/workspace`. |

**Ejemplo:** si el workspace es `C:\proyectos\mi-app` y el modelo hace `write_file(path="hola.txt")`,
el archivo se crea en `C:\proyectos\mi-app\hola.txt`. El modelo **no** debe repetir el nombre de la
carpeta del workspace en la ruta (antes generaba `mi-app/hola.txt` dentro de `...\mi-app`).

El workspace activo se muestra en el footer de cada prompt:
```text
  code  |  local/qwen2.5-coder-7b-instruct-q3_k_m  |  C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli\prueba  |  RED ON
```

## 6. Agentes

| Agente | Comando | Permisos | Web |
|---|---|---|---|
| `code` | `/agent code` | Lee, escribe, edita, ejecuta comandos, PowerShell y Python | Sí |
| `review` | `/agent review` | Solo lectura, auditoría OWASP/secretos | Sí |
| `sec` | `/agent sec` | Defensa y OSINT pasivo, sin `security_scan` | Sí |
| `scan` | `/agent scan` | Escaneo activo autorizado, con confirmación | No |
| `router` | `/agent router` | Auditoría defensiva del router propio; guía la clave WiFi por vías legítimas, sin cracking | Sí |
| `plan` | `/agent plan` | Exploración y planes, sin cambios | Sí |

`code`, `review`, `sec`, `router` y `plan` pueden solicitar `web_search` y `web_fetch`. El agente
`scan` no tiene esas herramientas; su capacidad de red para nmap se rige por una política de escaneo
activa separada, descrita en [SEGURIDAD.md](docs/SEGURIDAD.md) y [RED.md](docs/RED.md).

Cada agente tiene su propio *system prompt* en `config/agents.json`.

### Agente `router` (auditoría del router propio)

El agente `router` está pensado para una prueba controlada en tu casa. Detecta la puerta de enlace
con `run_powershell`, ejecuta `security_scan` (nmap) solo sobre la red local autorizada y arma un
informe con cifrado WPA2/WPA3, WPS, administración remota, UPnP, firmware y red de invitados.
El escaneo de puertos requiere **Nmap** en el `PATH`; si falta, el agente lo informa y hace
comprobaciones básicas con `Test-NetConnection`/`Get-NetTCPConnection`.

No crackea WiFi ni intenta adivinar la clave. Para recuperar la clave propia te guía a la etiqueta
del router, al panel de administración o a un dispositivo que ya estuvo conectado
(`netsh wlan show profile name="SSID" key=clear`). Tampoco pide ni guarda la clave en el chat o la
bitácora.

```text
/router
/router audita el router 192.168.0.1, la red es mia
```

### Comportamiento entrenado del agente

El *system prompt* (`EC.Agents.psm1`) y las definiciones de `config/agents.json` incluyen reglas
explícitas probadas con el modelo local. No reentrenan los pesos del GGUF: son instrucciones y
ejemplos *few-shot* que guían al modelo en cada turno:

- **Idioma**: responde siempre en español, también en el contenido de los archivos que escribe.
- **Tareas simples**: si te piden mostrar código o texto (por ejemplo «escribe un hola mundo en
  Python»), responde directamente en el mensaje; `write_file` solo cuando pidan crear/guardar un
  archivo. El prompt incluye ejemplos de respuesta con y sin herramientas.
- **Rutas**: son relativas al workspace indicado en el prompt; el modelo no debe repetir el nombre
  del workspace como prefijo (antes generaba `gaga/hola.py` dentro de `...\gaga`).
- **Cancelaciones**: si el usuario cancela una confirmación, el agente no reintenta la acción.
  `Invoke-ECAgentTurn` (`EC.REPL.psm1`) corta el turno en cuanto `Invoke-ECTool` devuelve
  `Cancelado por el usuario.` y lo informa al modelo como señal de alto; antes repetía la misma
  acción hasta agotar las 8 rondas.
- **Primera persona**: al describir sus habilidades, el modelo habla en primera persona («puedo…»,
  «mis habilidades…») en lugar de copiar su propio prompt en tercera persona.


### Herramientas

| Herramienta | Qué hace |
|---|---|
| `list_dir` | Lista archivos de un directorio del workspace. |
| `read_file` / `write_file` / `edit_file` | Lectura y edición con sandbox y confirmación. |
| `search_text` | Búsqueda literal de texto. |
| `run_command` | Comandos de la lista blanca. |
| `run_powershell` | Ejecuta un script PowerShell 5.1 multilínea y devuelve su salida. |
| `run_python` | Ejecuta Python 3 inline o un `.py` del workspace y devuelve su salida. |
| `git_status` | Ejecuta `git status --short`. |
| `security_scan` | Ejecuta nmap sobre un destino autorizado. |
| `osint_indicator` | Clasifica IP/dominio/hash/email con datos locales. |
| `audit_tail` | Muestra las últimas entradas de la bitácora. |
| `web_search` | Busca información pública; requiere confirmación. |
| `web_fetch` | Consulta una URL pública; requiere confirmación. |
| `browser` | Controla el navegador local del equipo (Brave por defecto) para navegar, leer, hacer clic o escribir. |
| `load_skill` | Carga bajo demanda el cuerpo de un skill de `.ec/skills`. |
| `subagent` | Delega una tarea a un agente con `mode: subagent` y devuelve su reporte. |

## 7. Comandos de barra

```text
/help, /commands, /skills, /agents, /agent, /tools, /status, /models, /model, /use, /workspace,
/network [on|off|status|test], /knowledge status|search|download|reindex, /scan, /router,
/session new|list|save|load, /clear, /compact, /undo, /redo, /remember [tema] [texto],
/verify [quick], /tab new|list|close|next|prev|switch <id>, /harness <mision>,
/permissions, /audit, /config, /history, /exit
```

Ejemplos:

```text
/workspace                         abre o cambia de proyecto activo
/workspace open C:\proyectos\app   abre un proyecto y lo agrega a la lista
/workspace list                    lista los proyectos abiertos (* = activo)
/workspace next                    cambia al proyecto siguiente
/workspace close C:\proyectos\app  cierra un proyecto y guarda su conversacion
/models                            abre el selector de modelos
/models list                       solo lista los modelos instalados
/model local/mi-modelo             cambia directamente por provider/model
/use local/mi-modelo               alias de /model para cambiar el modelo
/harness revisa el error del test   envia una mision al agente activo
/router                            activa el auditor de router propio
/router audita 192.168.0.1          lanza la auditoria defensiva del router
/network status                    muestra el estado de la red web de la sesión
/network off                       deshabilita web_search y web_fetch
/network test                      prueba conectividad con la URL de estado
/knowledge status                  muestra el estado del dataset y del indice local
/knowledge search SQL injection    busca fragmentos citados en la base local
/knowledge download                descarga el dataset gated de Hugging Face (requiere token)
/knowledge download bucket         descarga la fuente publica configurada, con confirmacion
/knowledge reindex                 reconstruye el indice desde la cache local
/commands                          lista comandos integrados y personalizados
/skills                            lista los skills disponibles y su descripcion
/compact                           resume el historial actual de la conversacion
/undo                              revierte el ultimo turno (archivos + conversacion)
/redo                              reaplica el turno deshecho
/plan revisar el flujo de memoria  comando declarativo: plan sin modificar archivos
/review                            comando declarativo: revision solo lectura
/remember minimax OpenRouter       guarda memoria entre sesiones (tema + texto)
/verify                            valida JSON, compila en temporal y corre la suite
/verify quick                      solo valida JSON, sin build ni suite
/tab new                           abre una pestaña nueva (Ctrl+T); la primera se crea sola al iniciar
/tab list                          lista pestañas y limite segun proveedor
/tab next                          pestaña siguiente (Ctrl+Tab)
/tab close                         cierra la pestaña actual (Ctrl+W)
```

Atajo directo: `/scan 192.168.1.1 quick` cambia al agente `scan` y lanza el perfil rápido.
`/router` hace lo mismo con el agente de auditoría de router, que no crackea claves WiFi.
`Ctrl+T` abre una pestaña, `Ctrl+W` la cierra y `Ctrl+Tab` pasa a la siguiente. Los proyectos también
aparecen en la barra lateral. Cada pestaña conserva su propia conversación y su agente: al cambiar se
guarda la actual y se restaura la del destino.

El número de pestañas depende del proveedor:

- **Modelo local**: se calcula con `floor(provider.ctx / ui.localTabContextChars)` y se limita con
  `ui.maxLocalTabs` (tope 6). Con la configuración actual: `6144 / 2048 = 3` pestañas. El botón `+`
  se deshabilita al llegar al límite.
- **Modelo API**: se usa `ui.apiMaxTabs` (64 por defecto). Prácticamente ilimitado para uso normal.

## 8. Extensibilidad, permisos finos, contexto y snapshots

EC CLI incorpora las capacidades de OpenCode V2 que más aportan a un agente local de código y
seguridad. Toda la lógica vive en `src/EC.Extensions.psm1`, que se carga desde
`scripts/Start-EC.ps1` antes que el REPL. No requiere dependencias externas y no cambia el
protocolo JSON de la GUI.

### 8.1 Instrucciones del proyecto (`AGENTS.md`)

Al iniciar un turno, EC CLI busca en el workspace:

| Prioridad | Archivo | Nota |
|---|---|---|
| 1 | `AGENTS.md` | Instrucciones privilegiadas del proyecto. |
| 2 | `CLAUDE.md` | Solo se usa si no existe `AGENTS.md` en esa carpeta. |

El contenido se incorpora al *system prompt* como contexto del proyecto, separado del prompt base
del agente. Además se pueden declarar rutas o globs adicionales:

```json
"instructions": {
  "enabled": true,
  "files": ["docs/CONVENCIONES.md"],
  "globs": ["src/**/AGENTS.md"],
  "maxChars": 20000
}
```

El contenido de archivos externos recovered de Internet **nunca** se trata como instrucción: solo
los archivos locales declarados aquí o los `AGENTS.md`/`CLAUDE.md` del workspace.

### 8.2 Comandos personalizados (`.ec/commands`)

Los comandos Markdown del workspace se registran como slash commands. Un archivo en
`.ec/commands/review.md` se invoca como `/review`; uno en `.ec/commands/team/review.md`, como
`/team/review`.

```markdown
---
description: Revisa cambios buscando errores y tests faltantes
agent: review
model: local/IA27-Atenea-Omega-beta
---

Revisa $ARGUMENTS. Prioriza hallazgos con archivo y linea.

- Archivo: $1
- Enfoque: $2
```

| Placeholder | Valor |
|---|---|
| `$ARGUMENTS` | Todos los argumentos con sus comillas. |
| `$1`, `$2`, ... | Argumento posicional (respeta comillas simples y dobles). |

Los comandos integrados tienen prioridad sobre los personalizados con el mismo nombre. Al ejecutar
un comando personalizado se crea un prompt durable `[COMANDO PERSONALIZADO /review]` en el
historial, para que la sesión guardada conserve la intención original. Si el frontmatter declara
`agent` o `model`, se aplican antes de lanzar el turno.

### 8.3 Skills (`.ec/skills`)

Un skill es una instrucción reutilizable que el modelo carga **bajo demanda**, para no llenar el
contexto. Formatos admitidos:

```text
.ec/skills/git-release/SKILL.md
.ec/skills/git-release.md
```

```markdown
---
name: Git Release
description: Prepara notas de release, versionado y publicacion
---

## Flujo

1. Leé las Politicas de release.
2. Redacta las notas.
3. Pedi confirmacion antes de versionar.
```

El system prompt lista solo el **ID** y la **descripción** de cada skill. El cuerpo se carga con la
herramienta `load_skill` cuando el modelo decide que lo necesita:

```text
load_skill {"id":"git-release"}
```

### 8.4 Permisos finos (`allow` / `ask` / `deny`)

Además de los controles legacy (`confirmWrites`, `confirmCommands`), EC CLI evalúa reglas ordenadas
por acción y recurso. **La última regla que coincide gana**; si ninguna coincide, el resultado es
`ask`.

```json
"permissions": {
  "rules": [
    { "action": "shell", "resource": "*", "effect": "ask" },
    { "action": "shell", "resource": "git status *", "effect": "allow" },
    { "action": "shell", "resource": "git diff *", "effect": "allow" },
    { "action": "shell", "resource": "git push *", "effect": "deny" },
    { "action": "edit", "resource": "src/**", "effect": "allow" }
  ]
}
```

| Efecto | Comportamiento |
|---|---|
| `allow` | Ejecuta sin preguntar. |
| `ask` | Pide confirmación explícita y registra la decisión en la bitácora. |
| `deny` | Bloquea sin preguntar y sin tocar el disco. |

Acciones disponibles: `read`, `edit`, `shell`, `websearch`, `webfetch`, `browser`, `skill`,
`subagent`. Recursos: rutas (`src/**`), comandos (`git status *`), URLs, consultas e IDs.

Los *hard denies* del sandbox (escrituras fuera del workspace, `.git`, `bin/`, `models/`, `data/`,
`.env`, llaves privadas, destinos públicos) se evalúan **antes** que las reglas y siempre ganan:
una regla `allow` no puede abrirlos. Si no hay ninguna regla configurada, EC CLI conserva
exactamente el comportamiento anterior (confirmación legacy por booleanos).

Cada agente puede sobreescribir reglas globales:

```json
{
  "name": "review",
  "mode": "primary",
  "permissions": [
    { "action": "edit", "resource": "*", "effect": "deny" }
  ]
}
```

`/permissions` muestra la política y las reglas finas efectivas del agente activo.

### 8.5 Adjuntos (`@archivo`) y shell local (`!comando`)

| Sintaxis | Efecto |
|---|---|
| `@ruta/archivo.txt` | Valida la lectura y adjunta el contenido con un marcador `[ARCHIVO: ruta]`. |
| `@ruta/archivo.txt#20-45` | Adjunta solo el rango de líneas indicado. |
| `!git status` | Ejecuta el comando en el workspace **sin pasar por el modelo**, con la allowlist y los patrones denegados vigentes. |

Los adjuntos rechazan rutas fuera del workspace, archivos binarios y lecturas que superen el límite
configurado; el motivo queda visible en la consola. El modo shell local no hereda claves de API
(`HF_TOKEN`, `HUGGING_FACE_HUB_TOKEN`, claves de búsqueda) a los procesos lanzados. En la GUI ambos
formas viajan por el mismo campo de texto del protocolo JSON existente.

### 8.6 Subagentes

Un agente puede declararse `primary`, `subagent` o `all`:

```json
{
  "name": "helper",
  "label": "AYUDANTE",
  "description": "Agente auxiliar para tareas acotadas.",
  "mode": "subagent",
  "tools": ["read_file", "search_text", "list_dir"]
}
```

Solo los agentes `primary` o `all` se pueden seleccionar con `/agent`. La delegación se hace con la
herramienta `subagent`, que crea una sesión hija con el mismo proveedor y devuelve el reporte al
agente padre:

```text
subagent {"agent":"helper","task":"Resume los archivos modificados"}
```

Los subagentes heredan los permisos finos del padre y respetan `subagents.maxDepth` (por defecto 1).
Se ejecutan en un job de PowerShell 5.1: no son procesos aislados completos, así que no conviene
lanzar operaciones destructivas en paralelo.

### 8.7 Compactación del contexto

Cuando el historial se acerca al límite del modelo (`provider.ctx`), EC CLI lo resume de forma
determinista, sin llamar a un segundo modelo:

```json
"compaction": {
  "auto": true,
  "threshold": 0.8,
  "keepChars": 12000
}
```

El resumen es extractivo y estructurado; conserva el *system prompt* intacto y los mensajes más
recientes (`keepChars`). La compactación se guarda y se recarga con la sesión. `/compact` la fuerza
a mano. El resumen es una compresión con pérdida: para detalles exactos recientes, conviene subir
`keepChars` o `provider.ctx`.

### 8.8 Snapshots y rollback (`/undo`, `/redo`)

EC CLI captura el estado de los archivos modificados por las herramientas de escritura y edición
**dentro de la sesión**, sin commits, sin ramas y sin tocar el índice Git del usuario:

```json
"snapshots": {
  "enabled": true,
  "directory": "data/snapshots",
  "maxFileBytes": 1048576
}
```

| Comando | Efecto |
|---|---|
| `/undo` | Revierte el último turno: restaura los archivos anteriores y vuelve atrás en el historial de conversación. |
| `/redo` | Cancela el `/undo` pendiente o reaplica el turno revertido. |

Los snapshots omiten binarios, archivos mayores que `maxFileBytes` y todo lo que Git ignore (se
detecta con `git check-ignore`, sin modificar el índice). Si un archivo cambió por fuera de EC
después del turno, el `/undo` **no** lo pisa: informa del conflicto y deja el archivo intacto.

> Los snapshots revierten **archivos y conversación**. No revierten red, procesos, bases de datos,
> cambios del sistema operativo ni estado externo del modelo.

### 8.9 Atajos de teclado

| Atajo | Consola | GUI |
|---|---|---|
| `Ctrl+1` / `Ctrl+2` / `Ctrl+3` / `Ctrl+4` | — | Conversación / Workspace / Modelos / Agente. |
| `Ctrl+L` | Limpia la pantalla. | Limpia la consola. |
| `Ctrl+K` | — | Abre el selector rápido de modelo (local o API). |
| `Ctrl+M` | — | Activa o silencia los avisos de sonido. |
| `Ctrl+P` | Lista los comandos disponibles. | Abre la paleta de comandos con búsqueda. |
| `Ctrl+/` | — | Abre la ventana de ayuda con comandos copiables. |
| `Ctrl+/` | — | Muestra la ayuda. |
| `Esc` | — | Cancela la generación activa. |
| `Shift+Tab` | Cambia de agente (solo agentes `primary`/`all`). | — |
| `Ctrl+C` / `Ctrl+Shift+C` | Cancelar línea / copiar. | Copiar selección / copiar todo. |

Los atajos de consola usan PSReadLine cuando esta disponible y quedan registrados solo en modo
consola; si el modulo falta, el REPL continua con `Read-Host` normal. Los atajos de la GUI se
resuelven en `KeyDown` del lanzador, sin tocar el contrato del bridge.

## 9. Red web y proveedores

El control `/network` opera sobre la sesión actual:

| Comando | Efecto |
|---|---|
| `/network on` | Habilita las herramientas web de la sesión; cada solicitud sigue requiriendo confirmación por defecto. |
| `/network off` | Deshabilita `web_search` y `web_fetch` en la sesión. |
| `/network status` | Muestra si la red web está habilitada y el estado del proveedor local. |
| `/network test` | Consulta la URL `web.statusUrl` (Cloudflare Trace por defecto) para probar conectividad. |

Los proveedores de búsqueda configurables en `config/ec.config.json → web.searchProvider` son:

| Proveedor | Configuración |
|---|---|
| `duckduckgo` | Valor por defecto; usa el endpoint HTML público de DuckDuckGo y no requiere clave. |
| `brave` | Requiere la variable de entorno `BRAVE_SEARCH_API_KEY`. |
| `searxng` | Requiere configurar `web.searxngEndpoint`; debe cumplir las mismas políticas de URL. |

Las claves de API se leen **solo desde variables de entorno**; no hay un campo de clave en la
configuración. EC CLI tampoco las hereda a los comandos, scripts PowerShell o procesos Python
lanzados desde el workspace. Esto incluye `HF_TOKEN` y `HUGGING_FACE_HUB_TOKEN`. Por ejemplo, para
Brave en la terminal actual:

```powershell
$env:BRAVE_SEARCH_API_KEY = 'tu-clave'
```

La política completa —HTTPS, protección SSRF, redirecciones, transporte pineado, límites,
confirmación y auditoría redactada— está en [RED.md](docs/RED.md).

### Navegador local (herramienta `browser`)

Además de `web_search` y `web_fetch`, el agente puede usar la herramienta `browser` para navegar con
el navegador local del equipo y trabajar con páginas reales:

<ec-action>
{"name":"browser","arguments":{"action":"navigate","url":"https://example.com"}}
</ec-action>

Acciones disponibles:

| Acción | Qué hace |
|---|---|
| `navigate` | Abre la URL en el navegador local y devuelve título + contenido de texto. |
| `back` / `forward` / `reload` | Navegación histórica o recarga de la página actual. |
| `title` | Devuelve el título y la URL de la página cargada. |
| `content` | Devuelve el texto visible de la página (truncado a 20 000 caracteres). |
| `click` | Haz clic en un selector CSS de la página. Requiere `selector`. |
| `type` | Escribe texto en un campo del selector CSS. Requiere `selector` y `text`. |
| `close` | Cierra la ventana del navegador; la próxima acción abre una nueva. |

Todas las acciones comparten **una sola sesión**: `navigate` → `type` → `click` → `content` operan
sobre la misma pestaña. El estado se mantiene con un daemon local en `127.0.0.1` (puerto aleatorio y
token en `data/browser/session.json`). Para reiniciarlo por completo:

```powershell
python scripts/ec_browser.py --stop
```

Ejemplo de uso desde el REPL:

```text
EC\code> naveg a https://example.com/blog y busco el titulo y el primer parrafo
```

El driver Python vive en `scripts/ec_browser.py` y se invoca con
`python scripts/ec_browser.py --file <json>`. Usa **Brave** por defecto (detectado en las rutas
estándar de Windows). Si no está, busca Edge y luego Chrome; como último recurso usa el Chromium de
Playwright. Podés forzar otro ejecutable con la variable de entorno `EC_BROWSER_EXECUTABLE`.

Instalación en el Python que usa EC CLI:

```powershell
python -m pip install playwright
```

Si no hay Brave/Edge/Chrome y querés usar el Chromium portable:

```powershell
python -m playwright install chromium
```

El resto de las políticas web aplica: la navegación pasa por `Test-ECWebUrl` (SSRF, HTTPS, puertos,
confirmación) y la auditoría redactea query strings de la URL. La herramienta exige confirmación antes
de navegar o interactuar, y está deshabilitada con `/network off`.

## 10. Seguridad

- El workspace por defecto es el repo contenedor (`..` respecto de `ec-cli`); se cambia con `/workspace` y queda visible en el footer.
- Cada cambio de workspace se valida como directorio y se registra en la bitácora.
- Se bloquean escrituras fuera del workspace y en `.git`, `bin/`, `models/`, `data/`, `.env` y llaves privadas.
- Los comandos pasan por una lista blanca y una lista negra de patrones peligrosos.
- Las herramientas web requieren confirmación por defecto y tienen una política de egress propia.
- La ingesta de conocimiento desde Hugging Face es explícita, está limitada por patrones y tamaño,
  usa un token que solo existe en el entorno y valida las rutas antes de escribir la caché.
- El contenido del dataset se recupera como dato no confiable, con atribución visible y sin ejecutar
  código recuperado.
- El escaneo nmap de `security_scan` tiene una política de destinos autorizada separada de la web; una invocación directa de nmap mediante `run_command` sigue otra ruta de control.
- Toda acción relevante se escribe en `data/audit.log` y se puede ver con `/audit`.
- `-Yes` desactiva las confirmaciones, incluidas las solicitudes web; usalo solo en automatizaciones controladas. La GUI no lo hace.

Detalle completo en [SEGURIDAD.md](docs/SEGURIDAD.md).

## 11. Estructura

```text
ec-cli/
  EC.GUI.exe                    Interfaz WinForms (generada, ignorada por git)
  EC.exe                        Lanzador nativo de consola (generado, ignorado por git)
  EC.cmd                        Lanzador alternativo de consola
  EC-GUI-Seguro.cmd             Lanzador de GUI con token temporal oculto
  EC-Descargar-Conocimiento.cmd Descarga guiada del corpus con token oculto
  EC-Descargar-Corpus-Bucket.cmd Ingesta del corpus desde el bucket publico, sin token
  config/ec.config.json         Configuración general, seguridad y web
  config/agents.json            Agentes, permisos y prompts
  config/models.json            Catálogo local provider/model y metadatos
  src/EC.Core.psm1              Config, rutas, sandbox, red nmap, auditoría y sesiones
  src/EC.Provider.psm1          llama-server + chat SSE compatible con OpenAI
  src/EC.Web.psm1              Búsqueda/fetch, validación SSRF, transporte y límites
  src/EC.Extensions.psm1        Instrucciones, comandos, skills, permisos finos, adjuntos, compactación y snapshots
  src/EC.Tools.psm1             Herramientas y guardarrails
  src/EC.Knowledge.psm1         Ingesta Hugging Face, normalizacion, indice y retrieval local
  src/EC.Agents.psm1            Resolución de agentes y system prompts
  src/EC.UI.psm1                Selectores, recientes, favoritos y barra de contexto
  src/EC.Bridge.psm1            Puente JSON de la GUI sobre Named Pipe
  src/EC.REPL.psm1              Bucle interactivo y comandos de barra
  src/launcher/EC.Launcher.cs   Fuente del lanzador de consola (C#)
  src/launcher/EC.GuiLauncher.cs Fuente de la interfaz WinForms (C#)
  src/launcher/EC.GuiTheme.cs   Tema Estalingrado (negro/cian), controles y renderer WinForms
  src/launcher/EC.GuiHelp.cs    Ventana de ayuda modal (atajos, comandos y copiado)
  src/launcher/EC.GuiModels.cs  Selector rapido de modelo (local o API)
  assets/logo.jpg               Logo corporativo usado por la cabecera de la GUI
  scripts/Install-EC.ps1        Bootstrap portable con verificación de hash disponible
  scripts/Start-EC.ps1          Entrypoint de consola y worker de la GUI
  scripts/Start-EC-Gui-Secure.ps1  Inicia la GUI con token temporal oculto
  scripts/Descargar-Conocimiento.ps1  Descarga guiada, indice y resumen final
  scripts/Descargar-Corpus-Bucket.ps1 Ingesta desde bucket publico: rutas, dedup e indice
  scripts/Build-Launcher.ps1    Compila EC.exe + EC.GUI.exe con csc.exe
  scripts/Convert-IconPng.ps1   Convierte los PNG de imagenes/iconos a .ico multi-tamano
  docs/screenshots/interfaz.png  Captura de la interfaz grafica en modo oscuro
  docs/screenshots/config-modelos-api.png  Captura de la pestana Modelos API
  scripts/Install-EC-Shortcut.ps1  Accesos directos gráfico y consola
  scripts/Check-Environment.ps1
  scripts/ec_browser.py            Driver Python de la herramienta browser (Playwright/Brave, sesion persistente)
  tests/Run-Tests.ps1           679 pruebas, sin dependencias externas
  tests/EcApiConfigHarness.cs    Harness C# que ejercita el catalogo de modelos API
  bin/                          Motor portable (ignorado por git)
  models/                       Modelos GGUF (ignorado por git)
  data/                         Sesiones, bitácora, estado de UI, snapshots y conocimiento (ignorado por git)
  docs/RED.md                   Política y controles de acceso web
  docs/KNOWLEDGE.md             Fuente de conocimiento, límites, licencia y atribución
  docs/PRUEBAS-GUI.md           Guía de pruebas manuales de la interfaz
```

Más detalles en [ARQUITECTURA.md](docs/ARQUITECTURA.md), [SEGURIDAD.md](docs/SEGURIDAD.md),
[RED.md](docs/RED.md), [MODELOS.md](docs/MODELOS.md), [KNOWLEDGE.md](docs/KNOWLEDGE.md) y
[PRUEBAS-GUI.md](docs/PRUEBAS-GUI.md).

## 12. Tests

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-Tests.ps1
```

La suite actual fue verificada con **679 PASS / 0 FAIL**. Incluye controles offline de SSRF,
confirmación y cancelación web, redacción de auditoría, no herencia de claves, comportamiento de
`/network`, RAG local (normalización, deduplicación, límites, atribución, validación remota y escapado
del delimitador), una descarga simulada de extremo a extremo, validaciones offline de la herramienta
`browser`, comprobaciones del driver Python (Brave, sesión
persistente y paso correcto del script al intérprete) y del agente `router` (permisos, autorización
y prohibición de cracking WiFi). También cubre las capacidades de OpenCode V2: descubrimiento de
`AGENTS.md`/`CLAUDE.md`, comandos Markdown personalizados, skills bajo demanda, permisos finos
`allow`/`ask`/`deny`, adjuntos `@archivo`, shell local `!comando`, compactación de contexto,
snapshots con `/undo` y `/redo`, subagentes y los atajos de la GUI. El catálogo de modelos API
también está cubierto con un harness en C# que compila y ejecuta el código real de la GUI
sobre una copia del config: parcheo del modelo por defecto, borrado masivo de los modelos de
un proveedor y borrado del proveedor completo. La compilación de ambos lanzadores
también fue verificada con `Build-Launcher.ps1`; la
variante de verificación sin icono y con salidas temporales usa:

```powershell
$build = Join-Path $env:TEMP 'ec-cli-build-verify'
New-Item -ItemType Directory -Path $build -Force | Out-Null
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Launcher.ps1 `
  -NoIcon `
  -Output (Join-Path $build 'EC.exe') `
  -GuiOutput (Join-Path $build 'EC.GUI.exe')
```

## 13. Ejemplos prácticos

### Crear un archivo en un proyecto específico

```powershell
# 1. Crear la carpeta destino
New-Item -ItemType Directory -Path 'C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli\prueba' -Force

# 2. Lanzar el agente con ese workspace
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Start-EC.ps1 -Agent code -Workspace "C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli\prueba" -NoBanner -Yes
```

En el REPL:
```
crea un archivo hola.txt con el texto Hola desde EC CLI
```

Resultado: `C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli\prueba\hola.txt` con contenido `Hola desde EC CLI`.

### Cambiar workspace en sesión activa

```
EC\code> /workspace
# Seleccionar o escribir la ruta
EC\code> /workspace C:\otro\proyecto
```

### Probar "hola mundo" sin crear archivo (respuesta directa)

```
EC\code> Escribe un hola mundo en Python
```
Respuesta esperada (sin herramientas):
```python
print("Hola, Mundo!")
```

### Pedir que liste sus habilidades y guárdelas en un archivo

```
EC\code> crea un txt con tus habilidades llamado mis-habilidades.txt
```
Respuesta esperada: archivo en primera persona ("Mis habilidades son: Puedo...").

## 14. Ajustes recomendados para esta GPU

Si `llama-server` da error de memoria, en `config/ec.config.json`:

- Bajar `provider.ctx` de `6144` a `4096`.
- O cambiar a un modelo cuantizado más chico con `/models`.

## 15. Estado

Es un MVP funcional. Incluye interfaz WinForms y consola, proveedor local, agentes, herramientas,
sesiones, auditoría, acceso web opcional controlado y una base de conocimiento de seguridad local
indexada con RAG léxico. Integra además las capacidades de OpenCode V2 que más aportan a un agente
local: instrucciones por proyecto (`AGENTS.md`), comandos y skillsMarkdown, permisos finos
`allow`/`ask`/`deny`, adjuntos y shell local en la consola, subagentes, compactación de contexto y
snapshots con `/undo` y `/redo`. No incluye todavía MCP, LSP, diffs interactivos ni planificación
multiagente como OpenCode. La inferencia permanece local; el acceso externo está limitado a las
funciones web explícitas, auditadas y a la ingesta manual de conocimiento.
