---
tags:
  - modulo
aliases:
  - "EC.Extensions.psm1"
---

# EC.Extensions

Las capacidades tipo OpenCode V2 que EC CLI agregó sobre el núcleo.

## Grupos

| Grupo | Capacidad |
|---|---|
| Instrucciones | `AGENTS.md` (con `CLAUDE.md` como reserva), rutas y globs de `instructions` |
| Comandos | `.ec/commands/**.md` con frontmatter y `$ARGUMENTS`, `$1`, `$2` |
| Skills | `.ec/skills/<id>/SKILL.md` o `.ec/skills/<id>.md`, cargados a demanda |
| Permisos finos | `allow` / `ask` / `deny` por acción y recurso |
| Entrada | Adjuntos `@archivo` y `@archivo#20-45`; shell local `!comando` |
| Contexto | Compactación determinista y extractiva |
| Snapshots | `New-ECSnapshotTurn`, `Undo-ECSnapshot`, `Redo-ECSnapshot` |
| Orquestación | Subagentes `mode: subagent` con profundidad acotada |

## Reglas que conviene recordar

- La **última** regla que coincide gana; si no hay ninguna, el comportamiento es `ask`.
- Los *hard denies* del sandbox van **antes** que las reglas: una regla `allow` no puede abrirlos.
- Los snapshots no usan Git: si el archivo cambió por fuera, el `/undo` se cancela y avisa.
- `!comando` no hereda claves de API ni de Hugging Face.

Relacionado: [[Seguridad y permisos]], [[Cancelacion y snapshots]], [[EC.Tools]], [[Configuracion]].