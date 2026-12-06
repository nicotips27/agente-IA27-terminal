---
tags:
  - referencia
  - operacion
aliases:
  - "Build"
  - "Compilar"
---

# Operación y build

## Compilar los lanzadores

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Launcher.ps1
```

Usa `csc.exe` de .NET Framework 4.x, incluido en Windows: no hay que instalar nada. Genera:

- `EC.exe` (consola)
- `EC.GUI.exe` (interfaz)
- `src/launcher/ec.ico` (icono multi-tamaño, ver [[Icono de marca]])

Para compilar sin escribir artefactos en el repo:

```powershell
$build = Join-Path $env:TEMP 'ec-cli-build-verify'
New-Item -ItemType Directory -Path $build -Force | Out-Null
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Launcher.ps1 `
  -NoIcon `
  -Output (Join-Path $build 'EC.exe') `
  -GuiOutput (Join-Path $build 'EC.GUI.exe')
```

## Pruebas

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-Tests.ps1
```

Ver [[Pruebas]].

## Accesos directos

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Install-EC-Shortcut.ps1
```

Crea **EC CLI** (gráfico) y **EC CLI - Consola**. Si falta `EC.GUI.exe`, el gráfico cae al lanzador
de consola disponible.

## Arranque

| Vía | Comando |
|---|---|
| Gráfico | doble clic en `EC.GUI.exe` |
| GUI con token oculto | `EC-GUI-Seguro.cmd` |
| Consola | `EC.exe` o `EC.cmd` |
| Consola con worker | `scripts/Start-EC.ps1` |

## Lo que no se versiona

`bin/` (motor), `models/` (GGUF), `data/` (auditoría, sesiones, UI, snapshots, conocimiento) y los
ejecutables generados.

Relacionado: [[Estructura del proyecto]], [[Configuracion]], [[Inicio]].