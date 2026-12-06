---
tags:
  - gui
aliases:
  - "Scroll"
  - "Consola estable"
---

# Scroll estable

Problema original: la consola rebotaba al fondo cuando el usuario subía a leer el historial
mientras el modelo seguía escribiendo.

## Solución

Tres mediciones nativas combinadas:

| Medición | Para qué |
|---|---|
| `EM_GETSCROLLPOS` / `EM_SETSCROLLPOS` | Scroll exacto en **píxeles** |
| `GetScrollInfo` | `nMax`, `nPage`, `nPos`: el fondo visual real es `nMax - nPage` |
| `GetPositionFromCharIndex` | *Fallback* si `GetScrollInfo` no responde |

## Flujo

1. `OnConsoleVScroll` marca `consoleUserScrolled` según `IsConsoleAtBottomNative` (tolerancia de una
   línea).
2. `FlushConsoleSegments` guarda la posición antes del append, inserta el lote con un único
   `AppendText`, aplica los colores y **restaura** la posición si el usuario está leyendo.
3. Si está en el fondo, `ScrollConsoleToBottom` usa el mismo cálculo para que detección y
   seguimiento sean coherentes.
4. Lotes de **120 ms**: menos repintados con salidas masivas.

El resultado verificado fue 0 desviaciones mientras el usuario lee arriba.

Relacionado: [[MainForm]], [[EC.Provider]].