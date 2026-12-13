---
description: Revision solo lectura de los cambios actuales del workspace.
agent: code
---

Revisiona el estado actual del workspace y reporta hallazgos en espanol.

Reglas obligatorias:
- NO modifiques archivos ni ejecutes comandos que cambien estado.
- Usa herramientas de lectura y `git_status` para entender el contexto.
- Si necesitas el diff, podes ejecutar comandos de solo lectura como
  `git status --short` y `git diff --stat`.

Formato de cada hallazgo:
severidad | archivo | hunk | hallazgo | fix sugerido

Donde severidad es ALTA, MEDIA o BAJA, y hunk es el encabezado del hunk de git
(por ejemplo `@@ -10,7 +10,7 @@`), no un numero de linea inventado.

Si no hay hallazgos, responde explicitamente: `OK: sin hallazgos`.
Si hay archivos binarios o cambios de config, marca que no se revisan en detalle.