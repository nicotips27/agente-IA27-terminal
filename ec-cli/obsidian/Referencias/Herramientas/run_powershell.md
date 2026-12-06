---
tags:
  - herramienta
  - tool
aliases:
  - "run_powershell"
---

# run_powershell

> [!tip] Definicion en el codigo
> `src/EC.Tools.psm1` -> `Register-ECTool`

**Prompt que ve el modelo**

```text
run_powershell(script, timeoutSec?) -> ejecuta un script de PowerShell 5.1 en el workspace y devuelve stdout/stderr reales. Requiere confirmacion.
```

| Propiedad | Valor |
|---|---|
| Nombre | `run_powershell` |
| Parametros requeridos | `script` |
| Control | Requiere confirmacion |

Relacionado: [[Indice de herramientas]], [[EC.Tools]], [[Seguridad y permisos]]
