---
tags:
  - modulo
aliases:
  - "EC.Tools.psm1"
---

# EC.Tools

Registro y ejecución de herramientas con guardarrailes.

## Ciclo de una herramienta

```text
modelo emite <ec-action>{json}
  -> Get-ECActionsFromText detecta el bloque
  -> permiso del agente
  -> hard denies del sandbox
  -> Get-ECPermissionDecision (allow | ask | deny)
  -> confirmación si corresponde
  -> snapshot previo (si escribe)
  -> handler
  -> auditoría + <ec-tool-result> de vuelta al modelo
```

## Registro

Las 17 herramientas se registran con `Register-ECTool` y se describen al modelo en su *system
prompt*. Ver el detalle de cada una en [[Indice de herramientas]].

## Guardarrail transversal

`Invoke-ECProcess` arranca procesos hijos con:

- salida UTF-8 determinista (`PYTHONUTF8`, `PYTHONIOENCODING`);
- **sin** `HF_TOKEN`, `HUGGING_FACE_HUB_TOKEN` ni claves de búsqueda en el entorno;
- timeouts por comando (`security.commandTimeoutSec`) y por escaneo (`security.scanTimeoutSec`).

Relacionado: [[Seguridad y permisos]], [[Flujo de una respuesta]], [[Indice de comandos]].