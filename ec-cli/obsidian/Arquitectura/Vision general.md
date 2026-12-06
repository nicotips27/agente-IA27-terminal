---
tags:
  - arquitectura
aliases:
  - "Vision general"
---

# Visión general

EC CLI es **un worker de PowerShell con dos frontales**. No hay un servidor, no hay servicio: la
consola o la GUI arrancan el mismo motor y hablan con él.

```text
 Interfaz WinForms                     Consola
 EC.GUI.exe                            EC.exe / EC.cmd
      |                                     |
      | Named Pipe local (JSON)              | Read-Host
      v                                     v
 +---------------------------------------------------+
 | scripts/Start-EC.ps1 -> EC.REPL.psm1             |
 | comandos /, turnos del agente, herramientas       |
 +-------------------+----------------+-------------+
                     |                |             |
                     v                v             v
              EC.Agents.psm1    EC.Tools.psm1   EC.UI.psm1
                     |                |
                     +-----+----------+
                           v
                     EC.Core.psm1
                     rutas, sandbox,
                     sesiones, auditoria
```

## Fronteras claras

| Frontera | Regla |
|---|---|
| Inferencia | Siempre local: [[Motor local llama-server]] |
| Web | Solo `web_search`, `web_fetch` y `browser`, con confirmación y auditoría |
| Archivos | Solo dentro del *workspace*, con *hard denies* ([[Seguridad y permisos]]) |
| Conocimiento | Índice local, recuperación léxica ([[Conocimiento local RAG]]) |

## Qué NO es

- No es "100 % local sin enviar nada": la web es opcional pero existe.
- No usa Ollama, LM Studio ni un proveedor remoto de inferencia.
- No hace *native tool calling*: usa el protocolo de texto `<ec-action>`.

Relacionado: [[Worker y bridge JSON]], [[Flujo de una respuesta]], [[Estructura del proyecto]].