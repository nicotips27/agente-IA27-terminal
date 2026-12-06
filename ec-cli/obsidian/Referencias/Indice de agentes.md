---
tags:
  - referencia
  - agentes
aliases:
  - "Agentes"
---

# Indice de agentes

Los 7 agentes definidos en `config/agents.json`. Cada uno tiene su propio system prompt, su lista de herramientas permitidas y su modo.

Se cambian con `/agent <nombre>` o `Shift+Tab` (solo los `primary` y `all`).

| Agente | Etiqueta | Modo | Herramientas |
|---|---|---|---|
| [[code]] | DESARROLLO | all | 15 |
| [[review]] | REVISION | primary | 8 |
| [[sec]] | SEGURIDAD | primary | 9 |
| [[scan]] | ESCNER | primary | 7 |
| [[router]] | ROUTER | primary | 10 |
| [[plan]] | PLAN | primary | 8 |
| [[helper]] | AYUDANTE | subagent | 6 |

Ver tambien: [[Indice de herramientas]], [[Indice de comandos]].

