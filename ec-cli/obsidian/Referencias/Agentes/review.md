---
tags:
  - agente
  - agent
aliases:
  - "review"
  - "/review"
---

# REVISION

> [!info] Definicion
> `config/agents.json` -> agente `review`

**Descripcion**

Revision de codigo en modo solo lectura (OWASP, secretos, calidad).

| Propiedad | Valor |
|---|---|
| Modo | `primary` |
| Herramientas | `list_dir`, `read_file`, `search_text`, `web_search`, `web_fetch`, `git_status`, `audit_tail`, `load_skill` |

Relacionado: [[Indice de agentes]], [[EC.Agents]], [[Seguridad y permisos]]
