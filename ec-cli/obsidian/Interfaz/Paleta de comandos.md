---
tags:
  - gui
aliases:
  - "CommandPaletteForm"
  - "Ctrl+P"
---

# Paleta de comandos

`CommandPaletteForm` (`src/launcher/EC.GuiPalette.cs`) se abre con **Ctrl+P** desde cualquier
control de la ventana.

## Comportamiento

- Modal sin marco, con el mismo *card* oscuro que el resto.
- Buscador instantáneo sobre nombre, descripción y categoría.
- Navegación con flechas, `Enter` ejecuta el comando elegido y `Esc` cierra.
- Lista dibujada a mano (`OwnerDrawFixed`): comando a la izquierda, descripción al centro y
  categoría a la derecha.

## Origen de los datos

Usa el mismo catálogo que la ventana de ayuda: `MainForm.GetEcCommandCatalog()`, así que ambas
siempre muestran lo mismo. Ver [[Ventana de ayuda]] y [[Indice de comandos]].

Relacionado: [[Atajos de teclado]], [[Tema y controles]], [[MainForm]].