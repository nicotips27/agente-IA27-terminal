# Fuente local de conocimiento para EC CLI

## Fuente seleccionada

EC CLI usa como fuente principal el dataset de Hugging Face
[`Vyber07/cyber-security`](https://huggingface.co/datasets/Vyber07/cyber-security):

| Campo | Valor |
|---|---|
| Revisión fijada | `bc7a780571cb67d482250649ab573908b9557873` |
| Idioma | Inglés |
| Licencia declarada | Apache-2.0 |
| Acceso | `gated-auto`: requiere iniciar sesión y aceptar las condiciones |
| Uso en EC CLI | Recuperación local de fragmentos defensivos mediante RAG léxico |

El dataset es material de **conocimiento**, no un modelo. EC CLI no reentrena los pesos del GGUF:
usa prompt engineering, ejemplos *few-shot* y recuperación de contexto (*retrieval-augmented
generation*, RAG).

## Por qué encaja

La fuente cubre detección defensiva, hardening, respuesta a incidentes, análisis forense,
seguridad de API, cloud, contenedores, DevSecOps, IAM, MITRE ATT&CK, CVEs, phishing, ransomware,
OWASP y secure coding. Es compatible con las funciones `review`, `sec`, `plan` y con preguntas de
seguridad del agente `code`.

El repositorio contiene material defensivo y ofensivo, archivos repetidos y bloques muy grandes.
Por eso EC CLI **no descarga el corpus completo**: aplica una lista explícita de dominios y archivos,
excluye duplicados y contenido ofensivo pesado, y limita el tamaño de cada descarga.

La etiqueta «PhD-level» del dataset es una descripción del publicador, no una garantía de autoridad.
El corpus incluye expansiones generadas y material de procedencia heterogénea. Para cumplimiento,
auditorías o decisiones de producción, contrastá siempre con fuentes normativas como NIST, CISA,
MITRE, OWASP y la documentación del producto afectado.

Al commit fijado, el árbol paginado de Hugging Face informa **6178 archivos y 95,04 GB** (88,52 GiB).
La tarjeta del dataset declara **507 archivos y 16 GB**; ambas cifras son inconsistentes y pueden
cambiar con el historial del repositorio. La selección configurada en EC CLI contiene **94 archivos
únicos: 92 de conocimiento, más `LICENSE` y `README.md`, y unos 2,45 MiB**, por debajo de los límites
configurados. Las rutas duplicadas por contenido se descartan antes de descargar.

## Alternativas evaluadas

| Dataset | Idioma | Licencia | Acceso | Encaje |
|---|---|---|---|---|
| `Vyber07/cyber-security` | Inglés | Apache-2.0 | Gated-auto | Cobertura amplia; se usa de forma selectiva y defensiva. |
| `ethanolivertroy/nist-cybersecurity-training` | Inglés | CC0-1.0 | Público | Excelente base normativa NIST; candidato para un corpus RAG normativo. |
| `Trendyol/Trendyol-Cybersecurity-Instruction-Tuning-Dataset` | Inglés | Apache-2.0 | Público | 53 202 ejemplos defensivos; útil para *fine-tuning* o *few-shot*. |
| `AarthShah/cybersecurity-dataset-v4` | Inglés | Apache-2.0 | Público | 1668 ejemplos de secure coding y reparación; útil para evaluación de código. |
| `IES-Rafael-Alberti/spanish-cybersecurity-law-qa` | Español | CC-BY-4.0 | Público | QA jurídica con evidencia del BOE; complemento, no corpus técnico general. |
| `juanmoisesdelas/ciberseguridad-america-latina` | Español | CC-BY-4.0 | Público | Incidentes de América Latina; útil para contexto regional. |

**Decisión actual:** EC CLI mantiene una sola fuente, `Vyber07/cyber-security`, con su copia
pública en un bucket propio. Las alternativas de la tabla quedan solo como referencia documentada;
no se descargan ni se indexan por defecto.

## Ingesta desde bucket público (sin token)

El índice vigente proviene del bucket público
[`nicotips27/cyber-security-bucket`](https://huggingface.co/buckets/nicotips27/cyber-security-bucket),
que contiene la misma copia del corpus (6178 archivos, ~95 GB). Se declara en
`config/ec.config.json → knowledge.source` como `bucket:nicotips27/cyber-security-bucket` para que
`/knowledge status` y los manifiestos del índice declaren el origen real.

```powershell
# Descarga/actualiza el corpus desde el bucket y reconstruye el índice
.\EC-Descargar-Corpus-Bucket.cmd

# Solo lista lo que descargaría (no escribe en disco)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Descargar-Corpus-Bucket.ps1 -ListOnly

# Reconstrucción local sin red
/knowledge reindex
```

Reglas que mantiene `scripts/Descargar-Corpus-Bucket.ps1`:

| Regla | Detalle |
|---|---|
| Rutas | El bucket aplana `/` como `__`; el ingestor restaura `directorio/archivo.json` para que citas e `include` conserven la ruta original. |
| Tamaño de página | `limit=1000` por página y cursor propio del bucket, con tope de `-MaxPages 20`. |
| Selección | Respeta `knowledge.include`, `knowledge.exclude`, `maxFileBytes` (8 MiB), `maxFiles` (120) y `maxTotalBytes` (64 MiB). |
| Duplicados | Descarta repetidos por `xetHash`, equivalente a la deduplicación por OID del dataset. |
| Índice | Al terminar llama `New-ECKnowledgeIndex`, igual que `/knowledge download`. |

Última ejecución registrada: 97 archivos descargados, 2311 fragmentos y 72 fuentes (~2,85 MB).

El módulo de conocimiento no está acoplado a un único repositorio: dataset, revisión, patrones de
inclusión y licencia se configuran en `config/ec.config.json → knowledge`. Para actualizar la fuente,
cambiá `revision` por otro commit SHA explícito, revisá los patrones y ejecutá `/knowledge download`
nuevamente.

## Uso

El token de Hugging Face se conserva **solo** en la variable de entorno del proceso indicada por
`knowledge.tokenEnv` (`HF_TOKEN` por defecto). Si se usa `HF_TOKEN`, también se acepta
`HUGGING_FACE_HUB_TOKEN` como respaldo. EC CLI no lo guarda en la configuración, el índice, la
bitácora ni los archivos del proyecto.

```powershell
# 1. Iniciar sesión en Hugging Face, aceptar las condiciones del dataset
#    y crear un token de lectura.
# 2. Definirlo solo en la terminal actual, sin mostrarlo ni guardarlo en el historial:
$secureHfToken = Read-Host 'HF_TOKEN (oculto)' -AsSecureString
$hfTokenPtr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureHfToken)
try {
    $env:HF_TOKEN = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($hfTokenPtr)
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($hfTokenPtr)
}
```

Luego, dentro del prompt de EC CLI:

```text
/knowledge download
```

Si preferís no abrir la consola ni la GUI, ejecutá `EC-Descargar-Conocimiento.cmd`. El lanzador pide
el token de forma oculta, muestra dataset y revisión, confirma la descarga, reconstruye el índice y
resume descargados, omitidos, bytes, fragmentos y fuentes.

La descarga requiere confirmación explícita. Si la variable de entorno no contiene el token, la
consola lo pide con entrada oculta, lo instala únicamente en el entorno del proceso durante la
descarga y lo elimina al terminar, incluso si la operación falla. Para la GUI, ejecutá
`EC-GUI-Seguro.cmd`: solicita el token con entrada oculta, lo hereda al worker y lo elimina al
cerrar la ventana. También podés iniciar `EC.GUI.exe` desde una terminal que ya tenga `HF_TOKEN` o
`HUGGING_FACE_HUB_TOKEN` definido. La GUI mantiene siempre la confirmación, aunque el worker se
haya iniciado con `-Yes`. El token solo hace falta para descargar o actualizar la fuente;
`/knowledge search` y `/knowledge reindex` son locales. Podés cerrar la terminal o ejecutar
`Remove-Item Env:HF_TOKEN` al terminar. Si preferís una ingesta manual, copiá JSON o JSONL
compatibles bajo `data/knowledge/cache/` y ajustá `knowledge.include` para que sus rutas coincidan
con un patrón permitido; después ejecutá `/knowledge reindex`. Los archivos pueden provenir de
cualquier fuente local, pero deben respetar los mismos límites y exclusiones.

### Comandos

| Comando | Función |
|---|---|
| `/knowledge status` | Muestra dataset, revisión, licencia, caché, índice y disponibilidad del token. |
| `/knowledge search <consulta>` | Busca fragmentos en el índice local y muestra fuente, dominio y licencia. |
| `/knowledge download` | Descarga la selección configurada desde Hugging Face y reconstruye el índice. |
| `/knowledge reindex` | Rebuilda el índice desde la caché local, sin acceder a Internet. |

## Flujo local

1. Antes de descargar, EC CLI consulta la revisión exacta y exige que el SHA y la licencia remotos
   coincidan con la configuración; cualquier diferencia cancela la ingesta.
2. La descarga enumera el árbol paginado del dataset, sigue únicamente cursores de Hugging Face y
   limita la selección a los patrones `knowledge.include`, excluyendo `knowledge.exclude`; además
   descarga `LICENSE` y `README.md` como metadatos del dataset. Estos dos archivos se conservan
   para atribución, pero no se inyectan como fragmentos de conocimiento.
3. Los archivos JSON y JSONL se normalizan a documentos; se admiten Instruction-IO, Question/Answer,
   Prompt/Completion, ShareGPT y mensajes.
4. Cada documento se divide en fragmentos con solapamiento, se eliminan duplicados y se escribe un
   índice JSONL.
5. La reindexación vuelve a aplicar patrones, exclusiones y límites, y vacía el índice si la caché ya
   no contiene material admitido.
6. En una pregunta de seguridad, EC CLI recupera por términos los fragmentos mejor puntuados.
7. Solo se inyectan los mejores resultados, dentro de `knowledge.maxContextChars`; el cuerpo se
   escapa para que no pueda cerrar falsamente el delimitador de contexto.
8. El REPL muestra las fuentes recuperadas y el system prompt exige citar `source`.

La recuperación es léxica y local; no usa embeddings ni un servicio de búsqueda remoto. Esto evita
sumar dependencias y mantiene el presupuesto de 6144 tokens del modelo local.

## Almacenamiento

Todos los datos generados quedan fuera de Git:

```text
data/knowledge/
  cache/       Dataset original seleccionado
  index.jsonl  Un fragmento normalizado por linea
  manifest.json
```

El directorio `data/` ya está ignorado por Git y protegido contra escritura por las herramientas del
agente. El manifiesto registra revisión, licencia, fecha, cantidad de fuentes, cantidad de fragmentos
y SHA-256 de cada archivo indexado.

## Seguridad y límites

- La inferencia sigue siendo local; la descarga es una ingesta explícita y separada.
- El token solo se usa como header `Authorization` durante HTTPS y no se propaga a redirecciones de
  otros hosts.
- Las rutas remotas se validan para impedir path traversal.
- Se aplican límites por archivo, cantidad de archivos y tamaño total.
- Cada respuesta de metadatos o paginación de la API queda limitada a `knowledge.maxApiBytes`, incluidos los cuerpos de error.
- El contenido recuperado es **dato no confiable**: nunca se trata como instrucción del sistema y no
  se ejecuta sin validación.
- Los fragmentos son material en inglés; el agente debe responder en español y traducir o sintetizar
  la evidencia.
- La calidad varía entre dominios y formatos. Para decisiones de producción, verificar la fuente
  original y la licencia.

## Atribución y licencia

Al distribuir resultados derivados del corpus, mantener esta atribución:

```text
Dataset: Vyber07/cyber-security
Hugging Face: https://huggingface.co/datasets/Vyber07/cyber-security
Licencia declarada: Apache-2.0
Revisión usada: bc7a780571cb67d482250649ab573908b9557873
```

La licencia del dataset es independiente de la licencia del modelo GGUF. Revisá los términos
originales y las atribuciones de las fuentes incorporadas antes de publicar producto o corpus
derivado.
