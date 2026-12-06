---
tags:
  - concepto
  - seguridad
aliases:
  - "Permisos"
  - "Sandbox"
---

# Seguridad y permisos

Tres capas que se evalúan **en este orden** y donde la primera siempre gana.

```text
1. Sandbox / allowlist / CIDR      -> deny HARD   (nunca pregunta, nunca ejecuta)
2. Permiso del agente (tools[])     -> deny        (herramienta no declarada)
3. Reglas finas (ultima coincide)  -> allow | ask | deny
4. Sin regla coincidente            -> ask         (comportamiento por defecto)
```

## Hard denies

Escrituras fuera del *workspace* y en `.git`, `bin/`, `models/`, `data/`, `.env` y llaves privadas.
Ninguna regla `allow` del usuario puede abrirlas.

## Reglas finas

```json
"permissions": {
  "rules": [
    { "action": "shell", "resource": "git status *", "effect": "allow" },
    { "action": "edit", "resource": "src/**", "effect": "ask" }
  ]
}
```

Acciones: `read`, `edit`, `shell`, `websearch`, `webfetch`, `browser`, `skill`, `subagent`.
Cada agente puede sobreescribir las globales.

## Claves y secretos

- Se leen **solo** de variables de entorno: `BRAVE_SEARCH_API_KEY`, `HF_TOKEN`,
  `HUGGING_FACE_HUB_TOKEN`.
- Nunca se guardan en `config/`, en la bitácora ni en una sesión.
- No se heredan a comandos, PowerShell o procesos Python hijos.
- La auditoría guarda `query_sha256=` en lugar de la consulta y marca `[REDACTED]`.

## Auditoría

Una línea JSON por acción en `data/audit.log`, visible con `/audit` y con la herramienta
`audit_tail`. Las cancelaciones quedan registradas como `cancelado`.

Relacionado: [[Indice de herramientas]], [[Indice de agentes]], [[Configuracion]], [[EC.Extensions]].