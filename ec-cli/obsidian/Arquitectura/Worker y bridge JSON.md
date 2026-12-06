---
tags:
  - arquitectura
  - bridge
aliases:
  - "Bridge JSON"
  - "Named Pipe"
---

# Worker y bridge JSON

La GUI no implementa ninguna lógica del agente: arranca un worker de PowerShell y le habla por un
**Named Pipe local con mensajes JSON**.

## Handshake

1. La GUI crea un `NamedPipeServerStream` con **nombre aleatorio**.
2. Genera un *nonce* de sesión y lo pasa al worker con `EC_GUI_NONCE`.
3. El worker se conecta como `NamedPipeClientStream`.
4. Cada mensaje lleva **versión de protocolo + nonce**; el worker rechaza los que no coincidan y
   limita el tamaño de línea.
5. Si Windows puede identificar al cliente, se comprueba que sea el **mismo usuario**.

## Mensajes

| Dirección | Tipo | Para qué sirve |
|---|---|---|
| GUI → worker | `command` | Ejecutar un comando o un prompt |
| GUI → worker | `cancel` | Interrumpir la generación |
| GUI → worker | `answer` | Responder un `confirm`, `select` o `prompt` |
| worker → GUI | `hello` | Handshake con el PID del worker |
| worker → GUI | `state` | Agente, modelo, workspace, red y PID del proveedor |
| worker → GUI | `output` / `clear` | Salida de consola y limpieza |
| worker → GUI | `confirm` / `select` / `prompt` | Pedir aprobación, elegir opción o texto |
| worker → GUI | `idle` / `pong` / `exit` | Sincronización y cierre |

## Regla importante

El REPL fuerza `AutoApprove = false` en modo GUI: un `-Yes` de la terminal **no** puede saltear las
confirmaciones gráficas. La GUI siempre mantiene los diálogos activos.

Relacionado: [[EC.Bridge]], [[MainForm]], [[Flujo de una respuesta]].