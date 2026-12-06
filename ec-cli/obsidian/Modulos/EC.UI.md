---
tags:
  - modulo
aliases:
  - "EC.UI.psm1"
---

# EC.UI

Selectores, estado de interfaz y barra de contexto. Es la capa que comparten consola y GUI.

## Piezas

| Pieza | Qué hace |
|---|---|
| Selector de workspace | Actual, subcarpetas, recientes y ruta manual |
| Selector de modelos | Agrupado por `provider/model`, con `*` (activo) y `+` (favorito) |
| Recientes y favoritos | Persistidos en `data/ui-state.json` |
| Barra de contexto | `agente | provider/model | workspace | RED ON/OFF` |

## Reglas de uso

- Escribir filtra; flechas mueven; `Enter` confirma; `Esc` cancela.
- Los IDs de modelo usan el formato `provider/model`, por ejemplo
  `local/qwen2.5-coder-7b-instruct-q3_k_m`.
- El estado de UI es local: no se versiona.

Relacionado: [[Configuracion]], [[EC.Core]], [[Indice de comandos]].