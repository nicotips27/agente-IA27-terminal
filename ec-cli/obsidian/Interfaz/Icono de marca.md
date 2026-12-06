---
tags:
  - gui
aliases:
  - "Icono"
  - "ec.ico"
---

# Icono de marca

`scripts/New-ECIcon.ps1` genera `src/launcher/ec.ico` con los tamaños 16, 24, 32, 48, 64, 128 y 256 px.

## Diseño

- **Squircle** (superelipse |x|^n + |y|^n) gris grafito con degradado vertical.
- **Anillo de acento** degradado de `#0A84FF` a `#5AC8FA`, el mismo lenguaje que la GUI.
- **Prompt `>_`** dibujado con geometría pura: no depende de ninguna fuente del sistema.
- Brillo superior suave para el aspecto "vidrio" de macOS.

## Dos decisiones de calidad

- **Supermuestreo**: el motivo se pinta una vez a 1024 px y cada tamaño se reduce con
  `HighQualityBicubic`, así 16 px se ve tan limpio como 256 px.
- **Diseño compacto por debajo de 48 px**: a ese tamaño el prompt completo no se lee, así que se
  sustituye por un chevrón único y grueso y el anillo se engorda un punto.

El ICO se escribe sin compresión (DIB de 32 bits + máscara AND vacía), válido desde Windows XP hasta
Windows 11. `Build-Launcher.ps1` lo pasa a `csc.exe` con `/win32icon`.

Relacionado: [[Tema y controles]], [[Operacion y build]].