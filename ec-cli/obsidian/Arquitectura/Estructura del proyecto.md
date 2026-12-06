---
tags:
  - arquitectura
aliases:
  - "Estructura del proyecto"
---

# Estructura del proyecto

```text
ec-cli/
  EC.GUI.exe                    Interfaz WinForms (generada, ignorada por git)
  EC.exe / EC.cmd               Lanzadores de consola (generados)
  EC-GUI-Seguro.cmd             GUI con token temporal oculto
  config/ec.config.json         Configuración general, seguridad y web
  config/agents.json            Agentes, permisos, modo y prompts
  config/models.json            Catálogo local provider/model
  src/EC.Core.psm1              Config, rutas, sandbox, CIDR nmap, sesiones, auditoría
  src/EC.Provider.psm1          llama-server + chat SSE
  src/EC.Web.psm1               Búsqueda/fetch, SSRF, transporte, límites
  src/EC.Extensions.psm1        Instrucciones, comandos, skills, permisos finos, adjuntos,
                                shell local, compactación, snapshots, subagentes
  src/EC.Tools.psm1             Registro de herramientas y guardarrails
  src/EC.Knowledge.psm1         Ingesta, índice local y retrieval
  src/EC.Agents.psm1            Catálogo de agentes y system prompts
  src/EC.UI.psm1                Selectores, recientes, favoritos, barra de contexto
  src/EC.Bridge.psm1            Protocolo JSON sobre Named Pipe
  src/EC.REPL.psm1              Banner IR3C5, comandos /, bucle de herramientas
  src/launcher/*.cs             Fuente C# de EC.exe y EC.GUI.exe
  scripts/Build-Launcher.ps1    Compila los lanzadores y el icono
  scripts/New-ECIcon.ps1        Genera el .ico multi-tamaño
  scripts/Start-EC.ps1          Entrypoint de consola y worker de la GUI
  scripts/Start-EC-Gui-Secure.ps1   GUI con token temporal oculto
  tests/Run-Tests.ps1           Suite sin dependencias externas
  notificacion/*.wav            Sonidos heredados de IA27 Terminal
  docs/screenshots/             Capturas de la interfaz
  bin/  models/  data/          Motor, GGUF y estado local (ignorados por git)
```

## Orden de carga

`Start-EC.ps1` importa los módulos con `-Global -Force -DisableNameChecking` en el orden:
Core, Provider, Web, Extensions, Tools, Knowledge, Agents, UI, Bridge, REPL.

Relacionado: [[Operacion y build]], [[Vision general]].