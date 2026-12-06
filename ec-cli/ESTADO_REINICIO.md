# Estado actual - 2026-11-26

## Modelos descargados y listos
- `models/xtools-at_Qwensploit-V2-9B-CyberSecurity-Qwen3.5-Q4_K_M.gguf` (5.7 GB, SHA-256 verificado)
- `models/Qwen3.5-4B-Claude-3xMerge-Jackrong-UNCENSORED-heretic.Q4_K_M.gguf` (2.65 GB, SHA-256 verificado)

## Configuración actualizada
- `config/models.json` incluye 4 modelos cybersecurity + IA27:
  1. `qwensploit-v2-9b-cybersec-q4_k_m` — 9B, Q4_K_M, ctx 6144, licencia "other"
  2. `qwensploit-v2-4b-cybersec-q4_k_m` — 4B, Q4_K_M, ctx 6144, licencia "other"
  3. `qwen2.5-7b-instruct-abliterated-q4_k_m` — 7B, Q4_K_M, ctx 6144, Apache-2.0 (base)
  4. `ia27-atenea-omega-beta` — local existente
  5. Los dos Qwen2.5 Coder originales

## Pruebas realizadas
- **9B (CPU-only, ngl=0)**: Health OK, generación funcional, ~4.4 tok/s, 78s para 320 tokens.
  - Respuesta: streaming devuelve cadena vacía en `message.content`; el contenido real llega vía `reasoning_content` (Qwen3 con `enable_thinking`).
- **4B**: No llegó a probarse por interrupción; modelo más ligero debería dar ~8-10 tok/s en CPU.

## Conocimiento (RAG)
- Corpus activo: **bucket público** `nicotips27/cyber-security-bucket` (copia del dataset gated, sin token ni condiciones).
- Ingesta: `scripts/Descargar-Corpus-Bucket.ps1` (respeta `knowledge.include`/`exclude`, límites, dedup por `xetHash`) y reconstruye el índice con `New-ECKnowledgeIndex`.
- Rutas normalizadas: el bucket aplana `/` como `__`; el script restaura `dir/archivo.json`.
- Dataset `Vyber07/cyber-security` queda como fuente original (gated) solo si se aceptan condiciones.
- Token compartido en chat: **revocar y crear uno nuevo** en https://huggingface.co/settings/tokens.

## Para continuar tras reinicio
```powershell
cd C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli

# Opción A: modelo 4B (más rápido, menos VRAM/RAM)
.\bin\llama-server.exe -m models\Qwen3.5-4B-Claude-3xMerge-Jackrong-UNCENSORED-heretic.Q4_K_M.gguf -c 6144 -ngl 0 --port 18080

# Opción B: modelo 9B (más capaz, más lento en CPU)
.\bin\llama-server.exe -m models\xtools-at_Qwensploit-V2-9B-CyberSecurity-Qwen3.5-Q4_K_M.gguf -c 6144 -ngl 0 --port 18080

# En la GUI/consola:
# /use local/qwensploit-v2-4b-cybersec-q4_k_m
# /use local/qwensploit-v2-9b-cybersec-q4_k_m
```

## Estado RAG (listo y verificado)
- Índice activo: 2311 fragmentos, 72 fuentes, 2.984 KB de caché.
- Consultas de prueba recuperan y devuelven contexto acotado a 4500 caracteres.
- `/knowledge status` muestra la línea `Ingesta : bucket:nicotips27/cyber-security-bucket`.
- Para refrescar: `.\EC-Descargar-Corpus-Bucket.cmd` (o `-ListOnly` para solo listar).
- Ruta del dataset gated (`/knowledge download`) sigue disponible si preferís token: requiere
  aceptar condiciones y revocar el token que quedó escrito en el chat.

## Modelos
- 4B y 9B registrados en `config/models.json` y descargados con SHA-256 verificado.
- 9B arrancado en CPU: ~4,4 tok/s de generación, ~17 tok/s de prompt eval.
- 9B devolvía el texto en `reasoning_content` (modelo con `enable_thinking`); para forzar
  respuesta directa pasar `chat_template_kwargs.enable_thinking=false` o leer ese campo.
- 4B quedó sin prueba de generación (se interrumpió); probarlo primero por velocidad.

## Notas
- GPU: GTX 1050 Ti 4 GB → `-ngl 20-30` si cabe (probar y vigilar OOM).
- 9B con `enable_thinking=false` o parsear `reasoning_content` para ver la respuesta real.
- Suite: 274 PASS / 0 FAIL. Binarios y módulos intactos.
- Repo: `ec-cli/` sigue sin trackear, sin commit ni push.