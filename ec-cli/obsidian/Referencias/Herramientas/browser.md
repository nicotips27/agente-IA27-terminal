---
tags:
  - herramienta
  - tool
aliases:
  - "browser"
---

# browser

> [!tip] Definicion en el codigo
> `src/EC.Tools.psm1` -> `Register-ECTool`

**Prompt que ve el modelo**

```text
browser(action, url?, selector?, text?, timeoutSec?) -> controla el navegador local de la maquina (Chrome). Acciones: navigate, back, forward, reload, title, content, click, type, close. Requiere confirmacion.
```

| Propiedad | Valor |
|---|---|
| Nombre | `browser` |
| Parametros requeridos | `action` |
| Control | Requiere confirmacion |

Relacionado: [[Indice de herramientas]], [[EC.Tools]], [[Seguridad y permisos]]
