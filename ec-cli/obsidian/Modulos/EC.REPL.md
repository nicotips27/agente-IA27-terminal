---
tags:
  - modulo
aliases:
  - "EC.REPL.psm1"
---

# EC.REPL

El bucle interactivo: banner, panel de estado, comandos de barra y ciclo de herramientas.

## Qué concentra

- Banner **IR3C5.CORE** con la máscara ASCII y el panel `INTRA-NET` (modelo, origen, motor).
- Todos los comandos `/`: ver [[Indice de comandos]].
- El bucle de herramientas: acciones, confirmaciones, resultados y rondas máximas.
- Modo *worker* de la GUI (`Read-ECGuiCommand`) y cancelación por token.
- Inyección de conocimiento y compactación dentro del turno.

## Identidad visual

| Elemento | Origen |
|---|---|
| Nombre del terminal | `brand.terminal` en la configuración |
| Arte ASCII | `Get-ECIr3c5Art` |
| Panel de estado | `Show-ECStatusPanel`, se refresca al cambiar modelo, workspace o red |

Relacionado: [[Flujo de una respuesta]], [[Indice de comandos]], [[MainForm]].