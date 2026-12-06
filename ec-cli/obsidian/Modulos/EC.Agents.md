---
tags:
  - modulo
aliases:
  - "EC.Agents.psm1"
---

# EC.Agents

Resuelve el catálogo de agentes y construye cada *system prompt*.

## Qué resuelve

- Listado de agentes y su modo (`primary`, `subagent`, `all`).
- Permisos por herramienta (`Test-ECAgentPermission`).
- El system prompt efectivo: prompt base + instrucciones del proyecto + catálogo de skills.

## Contenido del prompt

| Bloque | Para qué |
|---|---|
| Protocolo de herramientas | Cómo emitir `<ec-action>` y leer `<ec-tool-result>`. |
| Reglas de seguridad | Sandbox, confirmaciones, datos no confiables. |
| Instrucciones del proyecto | `AGENTS.md`, `CLAUDE.md`, rutas y globs configurados. |
| Catálogo de skills | Solo id y descripción; el cuerpo se carga con `load_skill`. |
| Ejemplos *few-shot* | Respuesta con y sin herramientas, y en primera persona. |

Ver el detalle de cada agente en [[Indice de agentes]].

Relacionado: [[EC.Extensions]], [[Flujo de una respuesta]], [[Seguridad y permisos]].