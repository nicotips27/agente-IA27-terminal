---
tags:
  - modulo
aliases:
  - "EC.Provider.psm1"
---

# EC.Provider

Arranca y detiene el `llama-server` portable y habla con él por SSE.

## Qué hace

- Lanza el proceso con `--host 127.0.0.1`, puerto, contexto, capas GPU y argumentos extra
  (ver [[Motor local llama-server]]).
- Espera `/health` antes del primer turno.
- Hace POST a `/v1/chat/completions` con `stream: true` y muestra los tokens en vivo.
- Traduce errores HTTP y de transporte a mensajes legibles.
- Detiene el proceso al cerrar la GUI o la consola.

## Detalle de diseño

El stream se consume token a token para que la consola y la GUI puedan mostrar la respuesta
mientras se genera. La GUI además agrupa la salida en lotes de 120 ms: ver [[Scroll estable]].

Relacionado: [[EC.Core]], [[Flujo de una respuesta]], [[Configuracion]].