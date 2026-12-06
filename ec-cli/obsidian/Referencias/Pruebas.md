---
tags:
  - referencia
  - pruebas
aliases:
  - "Run-Tests"
---

# Suite de pruebas

La suite corre sin dependencias externas (no hace falta Pester):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-Tests.ps1
```

- **Aserciones totales:** 252
- **Grupos declarados:** Conocimiento local: normalizacion, indexacion, retrieval y contexto acotado, Entrenamiento del agente: idioma, rutas, cancelaciones y tareas simples, Interfaz IR3C5.CORE: banner, panel de estado y marcas de cambio, Red, herramientas web, cancelacion y auditoria (suite offline), Extensiones OpenCode V2: instrucciones, comandos, skills, permisos, contexto y snapshots, Atajos de consola: ciclo de agentes, paleta de comandos y registro opcional

Cubre SSRF, confirmacion y cancelacion web, redaccion de auditoria, no herencia de claves, RAG local, la herramienta `browser`, el agente `router`, las capacidades OpenCode V2 y toda la capa grafica (tema, paleta, ayuda, sonidos, icono, atajos).

Ver tambien: [[Operacion y build]], [[Indice de comandos]].

