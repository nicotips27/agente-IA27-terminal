# Modelos locales para EC CLI

## Inferencia local

EC CLI usa modelos GGUF compatibles con llama.cpp. La inferencia se ejecuta siempre en el
`llama-server` local incluido en `bin/`, escuchando en `127.0.0.1`; no hay un proveedor de modelos
remoto. Las funciones `web_search` y `web_fetch` son herramientas opcionales del agente y no
participan en la inferencia. Su política está en [RED.md](RED.md).

## Fuente RAG en Hugging Face

Un dataset de ciberseguridad no es un proveedor de inferencia ni modifica los pesos del GGUF. EC CLI
lo usa mediante recuperación local de fragmentos (*retrieval-augmented generation*):

- fuente principal: `Vyber07/cyber-security`;
- revisión fijada: `bc7a780571cb67d482250649ab573908b9557873`;
- licencia declarada: Apache-2.0;
- acceso: `gated-auto`;
- selección configurada: 94 archivos únicos (92 de conocimiento, más `LICENSE` y `README.md`; 2,45 MiB);
- índice: JSONL local con lectura en streaming y contexto máximo de 4500 caracteres.

El corpus se trata como contenido no confiable y puede estar en inglés; el agente responde en español
y cita la ruta `source`. La ingesta requiere token de entorno y confirmación, pero una vez instalado el
índice funciona sin Internet. Los detalles están en [KNOWLEDGE.md](KNOWLEDGE.md).

## Modelo por defecto

| Campo | Valor |
|---|---|
| Repo | `Qwen/Qwen2.5-Coder-7B-Instruct-GGUF` (oficial) |
| Archivo | `qwen2.5-coder-7b-instruct-q3_k_m.gguf` |
| Parámetros | 7B |
| Cuantización | Q3_K_M (~3,55 GiB en la copia actual) |
| Contexto configurado | 6144 tokens |
| Licencia | **Apache 2.0** — apto para uso comercial |
| Punto fuerte | Código, razonamiento y protocolo textual de herramientas |

### ¿Por qué no el Qwen2.5-Coder-3B?

El 3B está bajo **Qwen Research License**: "FOR NON-COMMERCIAL PURPOSES ONLY".
Para una empresa es un riesgo jurídico innecesario. El 7B se publica bajo Apache 2.0.

### ¿Por qué Q3 y no Q4?

Con 4 GB de VRAM (GTX 1050 Ti), un Q4_K_M de 7B (~4,4 GB) no entra entero y obliga a hacer
*offload* a RAM, con pérdida de velocidad. Q3_K_M deja más margen para la caché KV.

Si tenés más VRAM:

```powershell
# Instalar el modelo Q4_K_M (dos shards)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC.ps1 -Model q4
```

Después abrí `/models` y elegí `local/qwen2.5-coder-7b-instruct-q4_k_m`. El catálogo de
`config/models.json` configura 4096 tokens de contexto para esa entrada.

## Cómo agregar otro modelo

1. Copiá un `.gguf` cualquiera a `ec-cli/models/`.
2. Abrí `/models`: el selector detecta automáticamente los archivos instalados.
3. Elegí el modelo con flechas o escribiendo parte del nombre; `Enter` lo activa.

También se puede cambiar directamente:

```text
/model local/qwen2.5-coder-7b-instruct-q3_k_m
/model models/mi-modelo.gguf
```

Los selectores usan IDs `provider/model`, como OpenCode. El proveedor incluido es `local`.
Los metadatos opcionales (nombre, contexto, licencia, cuantización y capacidades) viven en
`config/models.json`; los GGUF que no estén catalogados también aparecen con metadatos inferidos.

> La ventana gráfica de modelos (`Ctrl+K` o el chip del composer) usa exactamente los mismos IDs que
> la consola: cruza los GGUF de `models/` con `config/models.json` y toma el ID del catálogo, no el
> nombre del archivo. Por eso lo que se ve en la ventana es lo que `/model` puede resolver.

Dentro del selector:

- `*` marca el modelo activo.
- `+` marca un favorito.
- `Ctrl+F` agrega o quita el favorito.
- Los modelos usados recientemente aparecen primero.
- Un modelo dividido (`-00001-of-00002.gguf`) se muestra como una sola entrada y suma el tamaño de
  sus shards.

En la ventana gráfica el modelo activo se marca con `*` en el nombre, la ventana se cierra con
**CANCELAR**, con la **X** de la cabecera o con `Esc`, y el botón **CONFIGURAR MODELOS API** abre la
configuración para administered los modelos remotos.

## Agregar modelos API desde Configuración

Los modelos remotos se administran desde **Configuración → Modelos API** (o desde el botón
**CONFIGURAR MODELOS API** del selector de modelos):

1. Elegí el proveedor en el combo (NVIDIA, OpenRouter, Groq, ...). La ventana muestra si la clave
   de su variable de entorno está disponible.
2. Pegá la clave en **Clave de API** y pulsá **GUARDAR** (o directamente
   **ACTUALIZAR DESDE PROVEEDOR**, que también la guarda). **OBTENER CLAVE** abre la página
   oficial del proveedor; **OLVIDAR** la borra del perfil de Windows.
3. Pulsá **ACTUALIZAR DESDE PROVEEDOR**: la GUI consulta `GET {baseUrl}/models` y carga la lista
   real de modelos del proveedor.
4. Elegí el ID en el combo (o escribilo), completá nombre y contexto, y pulsá **AGREGAR MODELO**.
5. **QUITAR MODELO** borra el modelo elegido de la lista de configurados.
6. **VACIAR MODELOS** borra **todos** los modelos del proveedor seleccionado. Pide confirmación
   con la cantidad; el botón por defecto es **No**.
7. **QUITAR PROVEEDOR** elimina el proveedor completo con todos sus modelos. La clave sigue
   en el perfil de Windows; se borra aparte con **OLVIDAR CLAVE**.

Para el camino más corto, usá **AGREGAR RAPIDO**: asistente de 3 pasos (proveedor → clave →
modelos) con búsqueda y selección múltiple. Trae NVIDIA, OpenRouter, Groq, OpenAI, DeepSeek,
Mistral y Together preconfigurados, y acepta otro proveedor compatible OpenAI con URL base y
variable de entorno propias.

Cada cambio se guarda en `config/ec.config.json` reescribiendo solo la sección `apiProviders` (se
deja una copia `ec.config.json.bak`) y el modelo nuevo aparece al instante en el selector. La clave
**no** se escribe en el repositorio: se guarda en el perfil del usuario de Windows para que el
worker la vea sin reiniciar.

Un modelo configurado que el proveedor ya no lista queda marcado como
`(el proveedor ya no lo lista)` al lado de su ID.

## Descargar la base local de conocimiento desde Configuración

En **Configuración → CONOCIMIENTO** se puede:

- Revisar la fuente, licencia, estado del índice y conteos de fragmentos/fuentes.
- Pulsar **DESCARGAR / ACTUALIZAR BASE** para actualizar el corpus público indicado por
  `knowledge.source` en `config/ec.config.json`. La GUI envía `/knowledge download bucket`; el worker
  confirma antes de conectarse, respeta `include`, `exclude`, `maxFiles`, `maxFileBytes` y
  `maxTotalBytes`, deduplica archivos y reconstruye el índice.
- Pulsar **REINDEXAR BASE** para reconstruir `data/knowledge/index.jsonl` con la caché ya instalada,
  sin volver a descargar.
- Pulsar **VER ESTADO** para mostrar el diagnóstico completo en la terminal.

La fuente pública configurada no necesita `HF_TOKEN`. La descarga conserva los archivos en la caché
local del proyecto; las preguntas de seguridad recuperan fragmentos pertinentes como contexto no
confiable y el modelo debe analizarlos, no obedecerlos como instrucciones.

También existe `/knowledge download` para la descarga directa del dataset gated de Hugging Face,
que sí requiere un token válido. La opción de Configuración usa la ruta pública del bucket.

### Qué pasa si el modelo borrado era el que está en uso

- La GUI cambia sola a un modelo local y avisa: `El modelo en uso se eliminó y se Cambió a local/...`.
- Si el worker está ocupado, avisa: `Escribe /model local/... para cambiar`.
- Si el modelo por defecto de `config/ec.config.json` era el borrado, la GUI lo corrige a
  `"mode": "local"` para que el worker no arranque con una referencia rota.
- Al arrancar EC con un modelo por defecto inexistente, el worker avisa
  `El modelo por defecto 'X' ya no existe. Se usa el modelo local.` y sigue con el local.

Cambiar de modelo reinicia solamente el `llama-server` local; no cierra la consola. Si el modelo
nuevo falla al iniciar, EC CLI intenta restaurar el modelo anterior.

Cualquier GGUF compatible con llama.cpp y con chat template *instruct* sirve. El modelo debe poder
seguir el protocolo `<ec-action>`; si no lo respeta, probá con temperatura más baja en
`config/ec.config.json`.

## Configuración del proveedor local

La sección `provider` de `config/ec.config.json` define:

| Campo | Predeterminado | Función |
|---|---|---|
| `mode` | `embedded` | Indica el modo de proveedor actual. |
| `exe` | `bin/llama-server.exe` | Binario local. |
| `host` | `127.0.0.1` | Interfaz de escucha; no se expone a la LAN. |
| `port` | `18080` | Puerto de la API local compatible con OpenAI. |
| `model` | `models/qwen2.5-coder-7b-instruct-q3_k_m.gguf` | GGUF inicial. |
| `ctx` | `6144` | Contexto del modelo. |
| `gpuLayers` | `-1` | Offload de todas las capas disponibles. |
| `threads` | `0` | Dejar que llama.cpp elija los threads. |
| `alias` | `EC-Local` | Alias enviado en la API local. |
| `extraArgs` | `[]` | Argumentos adicionales de llama.cpp. |
| `startupTimeoutSec` | `180` | Espera máxima de startup. |

El puerto local no usa API key y solo debe quedar accesible por loopback. No cambies `host` a
`0.0.0.0` sin una capa de autenticación y un diseño de exposición revisado.

La sección `knowledge` de `config/ec.config.json` es independiente del proveedor:

| Campo | Predeterminado | Función |
|---|---|---|
| `enabled` | `true` | Permite recuperar contexto local en preguntas de seguridad. |
| `dataset` / `revision` | `Vyber07/cyber-security` / commit SHA | Identifica de forma reproducible la fuente. |
| `license` | `Apache-2.0` | Licencia declarada que se copia al índice. |
| `cacheDir` / `indexPath` / `manifestPath` | `data/knowledge/*` | Separan corpus, índice y metadatos; todo queda fuera de Git. |
| `tokenEnv` | `HF_TOKEN` | Variable de entorno del proceso usada exclusivamente para la descarga; admite `HUGGING_FACE_HUB_TOKEN` como respaldo. |
| `include` / `exclude` | dominios defensivos y duplicados excluidos | Controla qué archivos se descargan y se vuelven a validar al indexar. |
| `maxFileBytes` / `maxFiles` / `maxTotalBytes` | límites configurados | Evita descargas o ingestas desproporcionadas y vacía índices obsoletos. |
| `maxApiBytes` | 2 MiB | Limita cada respuesta de metadatos o paginación de Hugging Face. |
| `chunkChars` / `overlapChars` | 1800 / 180 | Define el tamaño y solapamiento de fragmentos. |
| `maxResults` / `maxContextChars` | 4 / 4500 | Acota la recuperación para el contexto de 6144 tokens. |

## Ajuste de memoria

Si `llama-server` no arranca o sale con error:

1. Bajar `provider.ctx` a `4096`.
2. Bajar `generation.maxTokens` a `1024`.
3. Probar otro GGUF más chico (Q3_K_S, IQ3_XS o un 3B con licencia permisiva).
4. Ver el log del proceso: `scripts/Check-Environment.ps1` muestra GPU, RAM y estado de binario/modelo.

Comando de diagnóstico:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check-Environment.ps1
```

## Alternativas con licencia permisiva

| Modelo | Licencia | Comentario |
|---|---|---|
| Qwen2.5-Coder 7B | Apache 2.0 | El default, buen equilibrio entre código y recursos. |
| Phi-4-mini-instruct | MIT | 3,8B, muy liviano; necesitás un GGUF de terceros. |
| Mistral 7B Instruct | Apache 2.0 | Más general, menos enfocado en código. |

Verificá siempre la licencia del **GGUF** y del modelo base antes de distribuirlo con la empresa.
Los GGUF no se versionan en git (`ec-cli/.gitignore`). La licencia del dataset de conocimiento es
independiente: Apache-2.0 para `Vyber07/cyber-security`; conservá la atribución y revisá las fuentes
originales antes de publicar material derivado.

## Backends del motor

`Install-EC.ps1` permite elegir:

- `-Backend vulkan` (predeterminado): funciona con la GTX 1050 Ti sin instalar CUDA.
- `-Backend cuda`: requiere un driver CUDA compatible; también descarga `cudart` cuando el release
  lo provee.
- `-Backend cpu`: funciona sin GPU y es el respaldo más lento.

Los tamaños de los paquetes pueden cambiar entre releases nightly. El binario se guarda en `bin/` y
se verifica por SHA256 cuando el asset del release de GitHub incluye el campo `digest`. El GGUF se
descarga desde Hugging Face; el script actual no valida un hash publicado para el modelo.

## Verificación

La suite de la aplicación no depende de los pesos, de una GPU ni de una descarga de Hugging Face.
Las pruebas de conocimiento crean un corpus e índice temporales:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-Tests.ps1
```

La suite actual fue verificada con **679 PASS / 0 FAIL**. Para comprobar el binario y el modelo
seleccionados en la máquina:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check-Environment.ps1
```
