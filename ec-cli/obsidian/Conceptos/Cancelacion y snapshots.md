---
tags:
  - concepto
aliases:
  - "Undo"
  - "Snapshots"
---

# Cancelación y snapshots

Dos mecanismos para deshacer: cortar una generación en curso y revertir un turno completo.

## Cancelar una generación

```text
Esc o boton DETENER
  -> mensaje JSON `cancel` por el pipe
  -> token especial __EC_CANCEL__
  -> flag CancelGeneration en el runtime
  -> se corta el bucle de herramientas y el streaming
  -> [GENERACION CANCELADA]
```

`Invoke-ECAgentTurn` e `Invoke-ECChat` comprueban el flag en cada token y en cada ronda.

## Snapshots y rollback

| Comando | Efecto |
|---|---|
| `/undo` | Revierte el último turno: archivos + conversación |
| `/redo` | Cancela el `/undo` pendiente o reaplica el turno |

Detalles:

- No usan Git: nada de `commit`, `stash` ni cambios en el índice del usuario.
- El estado previo se guarda como contenido en `data/snapshots/<session>/` con un manifiesto JSON
  por turno: ruta, hash antes, hash después y archivo de respaldo.
- Al revertir se compara el hash actual con el registrado: si el archivo cambió por fuera, el
  rollback **se cancela** para ese archivo y se informa el conflicto.
- Se excluyen binarios, archivos mayores a `snapshots.maxFileBytes` y todo lo que Git ignora
  (detección con `git check-ignore`, de solo lectura).

> [!warning] Alcance
> Los snapshots revierten archivos y conversación. No revierten red, procesos, bases de datos,
> cambios del sistema operativo ni estado externo del modelo.

Relacionado: [[EC.Extensions]], [[Flujo de una respuesta]], [[Atajos de teclado]].