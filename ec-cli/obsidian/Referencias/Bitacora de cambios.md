---
tags:
  - referencia
aliases:
  - "Changelog"
---

# Bitácora de cambios del vault

Resumen de lo que se fue incorporando al proyecto, en orden inverso.

## Interfaz

- **Ayuda en ventana propia**: botón Ayuda y `Ctrl+/` abren un modal con comandos seleccionables,
  copiables e insertables en el campo de entrada. Ver [[Ventana de ayuda]].
- **Icono rediseñado**: squircle macOS con anillo de acento y prompt `>_`, generado por
  `scripts/New-ECIcon.ps1`. Ver [[Icono de marca]].
- **Avisos de sonido**: dos WAV heredados de IA27 Terminal, reproducción asíncrona y control ON/OFF
  con `Ctrl+M`. Ver [[Sonidos de notificacion]].
- **Paleta de comandos** con `Ctrl+P`, filtro instantáneo y navegación por teclado.
  Ver [[Paleta de comandos]].
- **Chrome propio** con controles rojo/ámbar/verde y redimensionado nativo.
- **Scroll estable** con medición en píxeles y lotes de 120 ms. Ver [[Scroll estable]].

## Proyecto

- Capacidades OpenCode V2: instrucciones, comandos, skills, permisos finos, adjuntos, shell local,
  compactación, snapshots y subagentes. Ver [[EC.Extensions]].
- Herramienta `browser` con sesión persistente y driver Python local.
- Agente `router` con auditoría defensiva y guía legítima de recuperación de clave WiFi.
- Base de conocimiento RAG local con descarga desde dataset o bucket público.
  Ver [[Conocimiento local RAG]].

Relacionado: [[Pruebas]], [[Operacion y build]].