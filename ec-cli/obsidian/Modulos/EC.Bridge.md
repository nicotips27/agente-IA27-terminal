---
tags:
  - modulo
aliases:
  - "EC.Bridge.psm1"
---

# EC.Bridge

Traduce el protocolo JSON de la GUI a llamadas del REPL.

## Función

- Lee cada línea del pipe, valida versión y nonce, y la convierte en una acción del worker.
- Conecta los *handlers* de consola con la GUI: salida, estado, confirmaciones, selectores.
- Convierte `cancel` en el token `__EC_CANCEL__` que `Read-ECGuiCommand` devuelve al REPL.
- Avisa con `idle` cuando el worker está listo para otro comando.

## Reglas

- El REPL fuerza `AutoApprove = false` en modo GUI.
- La GUI se conecta como cliente al pipe que ella misma creó; el nombre es aleatorio por sesión.

Relacionado: [[Worker y bridge JSON]], [[MainForm]], [[Cancelacion y snapshots]].