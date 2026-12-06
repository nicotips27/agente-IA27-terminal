---
tags:
  - referencia
  - comandos
aliases:
  - "Slash commands"
---

# Indice de comandos

Los comandos de barra que acepta el REPL. Se ejecutan con `/nombre` en la consola y tambien desde la GUI (paleta con `Ctrl+P`, ventana de ayuda con `Ctrl+/`).

Los comandos personalizados del proyecto se agregan en `.ec/commands/*.md` y se invocan con su propio nombre.

| Comando | Que hace | Categoria |
|---|---|---|
| `/help` | Muestra la ayuda completa de EC CLI | General |
| `/commands` | Lista comandos integrados y personalizados | General |
| `/skills` | Lista los skills disponibles del proyecto | General |
| `/agents` | Lista agentes y sus modos | Agentes |
| `/agent` | Cambia el agente activo | Agentes |
| `/harness` | Envia una mision al agente activo | Agentes |
| `/tools` | Lista herramientas del agente actual | General |
| `/status` | Estado del modelo local y del workspace | General |
| `/models` | Abre el selector de modelos | Modelos |
| `/model` | Cambia de modelo | Modelos |
| `/use` | Alias de /model | Modelos |
| `/workspace` | Abre el selector de rutas de trabajo | Workspace |
| `/path` | Alias rapido de /workspace | Workspace |
| `/network` | Estado y control de la red web | Red |
| `/knowledge` | Gestiona la base local de seguridad | Conocimiento |
| `/scan` | Escaneo activo autorizado | Seguridad |
| `/router` | Auditoria defensiva del router propio | Seguridad |
| `/permissions` | Politica y reglas finas | Seguridad |
| `/audit` | Ultimos eventos de auditoria | Seguridad |
| `/session` | Gestiona las sesiones (new, list, save, load) | General |
| `/clear` | Limpia la consola actual | General |
| `/compact` | Compacta el contexto del historial | Contexto |
| `/undo` | Revierte el ultimo turno con snapshot | Contexto |
| `/redo` | Reaplica el turno deshecho | Contexto |
| `/config` | Muestra la configuracion efectiva | General |
| `/history` | Muestra el historial de comandos | General |
| `/exit` | Cierra la sesion | General |

Ver tambien: [[Indice de herramientas]], [[EC.REPL]], [[Ventana de ayuda]].

