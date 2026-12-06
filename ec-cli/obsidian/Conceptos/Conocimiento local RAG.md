---
tags:
  - concepto
  - conocimiento
aliases:
  - "RAG"
  - "Knowledge"
---

# Conocimiento local (RAG)

Base de conocimiento de seguridad indexada localmente, sin reentrenar el GGUF.

## De dónde sale

| Vía | Detalle |
|---|---|
| `/knowledge download` | Dataset `Vyber07/cyber-security`, revisión y licencia fijadas, con token en el entorno |
| Bucket público | `bucket:nicotips27/cyber-security-bucket`, sin token ni condiciones |
| `/knowledge reindex` | Reconstruye el índice desde la caché local, sin red |

## Qué se controla

- Revisión y licencia remotas deben coincidir con la configuración antes de descargar nada.
- `include` / `exclude`, máximo por archivo, máximo de archivos y máximo total de bytes.
- Deduplicación por OID y por hash; rutas normalizadas; `LICENSE` y `README.md` como metadatos.
- Fragmentación con solape (`chunkChars`, `overlapChars`).

## Cómo se usa en un turno

1. Si la consulta es de seguridad y hay índice, `Get-ECKnowledgeContext` recupera los mejores
   fragmentos.
2. Se insertan en un bloque `<ec-knowledge-context>` con tope de `maxContextChars`.
3. El contenido se trata como **dato no confiable** y se cita su `source`.
4. El REPL muestra las fuentes recuperadas.

Relacionado: [[EC.Knowledge]], [[Flujo de una respuesta]], [[Indice de comandos]].