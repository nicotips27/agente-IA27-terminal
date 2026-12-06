---
tags:
  - agente
  - agent
aliases:
  - "helper"
  - "/helper"
---

# AYUDANTE

> [!info] Definicion
> `config/agents.json` -> agente `helper`

**Descripcion**

Agente aislado para tareas de investigacion delegadas por el agente principal.

| Propiedad | Valor |
|---|---|
| Modo | `subagent` |
| Herramientas | `list_dir`, `read_file`, `search_text`, `web_search`, `web_fetch`, `load_skill` |

Es un subagente: no se puede elegir como principal con `/agent`, solo como destino de la herramienta [[subagent]].

Relacionado: [[Indice de agentes]], [[EC.Agents]], [[Seguridad y permisos]]
