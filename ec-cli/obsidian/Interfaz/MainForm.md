---
tags:
  - gui
aliases:
  - "Ventana principal"
  - "MainForm"
---

# MainForm

La ventana de `EC.GUI.exe` (fuente: `src/launcher/EC.GuiLauncher.cs`). Es el frente del worker; no
implementa lógica del agente.

## Estructura

```text
+-----------------------------------------------------------+
| controles rojo / ambar / verde   EC CLI      IR3C5.CORE   |  <- chrome propio
+---------+-------------------------------------------------+
| barra   |  cabecera: Terminal | SALIDA EN VIVO  Copiar    |
| lateral |  consola (RichTextBox, lotes de 120 ms)          |
| 218 px  |  barra de estado: AGENTE MODELO WORKSPACE RED   |
|         |  composer: mensaje + acciones rapidas + ENVIAR   |
+---------+-------------------------------------------------+
```

## Piezas

| Pieza | Nota |
|---|---|
| Chrome | `FormBorderStyle.None` + `ReleaseCapture` / `WM_NCHITTEST` |
| Barra lateral | `EcSidebarButton` con iconos vectoriales, hints y tooltips |
| Consola | `RichTextBox` con scroll estable ([[Scroll estable]]) |
| Composer | Acciones rápidas que rellenan el prompt sin enviarlo |
| Barra de estado | Modelo y workspace abreviados (`ShortenTail`, `LeafName`) |
| ENVIAR ↔ DETENER | Cambia a rojo durante la generación y envía `cancel` |
| Diálogos | `EcDialogForm` con barra de título nativa oscura |

## Worker

Arranca `scripts/Start-EC.ps1`, crea el Named Pipe y habla JSON: [[Worker y bridge JSON]].

Relacionado: [[Tema y controles]], [[Atajos de teclado]], [[Sonidos de notificacion]].