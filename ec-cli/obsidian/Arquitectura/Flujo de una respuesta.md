---
tags:
  - arquitectura
  - flujo
aliases:
  - "Turno del agente"
---

# Flujo de una respuesta

Qué pasa desde que escribís un mensaje hasta que el modelo termina.

## Secuencia

1. **Armar el contexto**: system prompt del agente + instrucciones del proyecto (`AGENTS.md`) +
   catálogo de skills (solo id y descripción).
2. **Compactar** si el historial supera `compaction.threshold` respecto de `provider.ctx`.
3. **Inyectar conocimiento** si la consulta es de seguridad y hay índice local, dentro de
   `<ec-knowledge-context>` y con tope de `maxContextChars`.
4. **Llamar al modelo**: POST a `http://127.0.0.1:18080/v1/chat/completions` con `stream: true`.
5. **Extraer acciones**: bloques `<ec-action>` con JSON.
6. **Por cada acción**:
   - permiso del agente (`Test-ECAgentPermission`);
   - *hard denies* del sandbox;
   - reglas finas (`allow` / `ask` / `deny`);
   - confirmación si hace falta;
   - snapshot del estado previo si escribe;
   - ejecución del handler;
   - auditoría en `data/audit.log`;
   - devolución al modelo como `<ec-tool-result>`.
7. **Cerrar el turno**: `Complete-ECSnapshotTurn` atribuye los archivos modificados para que
   funcionen `/undo` y `/redo`.
8. **Repetir** hasta que no haya acciones o se llegue a `generation.maxToolRounds` (8).

## Cancelación

`Esc` o el botón DETENER envía `cancel` → el bridge lo traduce a `__EC_CANCEL__` → el REPL activa
`CancelGeneration` → se corta el turno y se muestra `[GENERACION CANCELADA]`.

Relacionado: [[EC.REPL]], [[EC.Tools]], [[Seguridad y permisos]], [[Conocimiento local RAG]],
[[Cancelacion y snapshots]].