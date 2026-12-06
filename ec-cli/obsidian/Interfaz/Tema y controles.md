---
tags:
  - gui
aliases:
  - "Tema oscuro"
  - "EC.GuiTheme.cs"
---

# Tema y controles

El sistema visual vive en `src/launcher/EC.GuiTheme.cs` y es modo oscuro por defecto.

## Tokens

| Token | Color | Uso |
|---|---|---|
| `Background` | `#1C1C1E` | Fondo de ventana |
| `Surface` | `#2C2C2E` | Tarjetas y superficies elevadas |
| `SurfaceRaised` | `#3A3A3C` | Cabeceras y pies |
| `Terminal` | `#1B1B1D` | Consola y cajas de texto |
| `Sidebar` | `#242426` | Barra lateral |
| `Cyan` | `#0A84FF` | Acento |
| `CyanBright` | `#409CFF` | Acento activo |
| `Text` / `Muted` / `MutedDim` | `#F5F5F7` / `#A1A1A6` / `#8E8E93` | Texto |
| `Success` / `Warning` / `Danger` | `#30D158` / `#FFD60A` / `#FF453A` | Estados |

## Controles propios

| Control | Qué hace |
|---|---|
| `EcCardPanel` | Tarjeta con esquinas redondeadas |
| `EcActionButton` | Botón primario/secundario, dibuja `Text` directamente |
| `EcSidebarButton` | Botón lateral con selección redondeada y *tooltip* |
| `EcWindowButton` | Controles rojo/ámbar/verde de ventana |
| `EcGlyphs` | Iconos vectoriales (`EcGlyphKind`), sin imágenes |
| `EcToolStripRenderer` | Menús contextuales oscuros |

## Integración nativa

- `ApplyNativeDarkMode` aplica `DarkMode_Explorer` a `RichTextBox` y `ListBox` para que las barras
  de desplazamiento también sean oscuras.
- `ApplyNativeDarkTitleBar` pone la barra de título nativa en oscuro en los diálogos.

Relacionado: [[MainForm]], [[Paleta de comandos]], [[Ventana de ayuda]], [[Icono de marca]].