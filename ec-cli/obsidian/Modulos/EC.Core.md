---
tags:
  - modulo
aliases:
  - "EC.Core.psm1"
---

# EC.Core

Estado global, configuración, rutas, sandbox, CIDR de nmap, sesiones y auditoría. Es el módulo que
todos los demás usan como base.

## Responsabilidades

| Área | Funciones representativas |
|---|---|
| Configuración | `Get-ECConfig`, `Set-ECRuntime`, `Get-ECWorkspaceRoot` |
| Rutas y sandbox | `Test-ECPathAllowed`, `Resolve-ECWorkspacePath` |
| Red nmap | `Test-ECNetworkTarget`, `Test-ECCidrContains`, `Test-ECPrivateAddress` |
| Sesiones | `Save-ECSession`, `Load-ECSession` |
| Auditoría | `Write-ECAudit`, `Get-ECWebAuditDetails` |

## Conceptos que dependen de él

- El **workspace** es la base de todas las rutas relativas.
- Los *hard denies* (`.git`, `bin/`, `models/`, `data/`, `.env`, llaves privadas, destinos públicos)
  se evalúan antes que cualquier regla finita.
- `data/` guarda auditoría, sesiones, estado de UI, snapshots y conocimiento: nada de eso se versiona.

Relacionado: [[Seguridad y permisos]], [[Configuracion]], [[EC.REPL]], [[Estructura del proyecto]].