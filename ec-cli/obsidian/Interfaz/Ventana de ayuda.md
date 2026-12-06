---
tags:
  - gui
aliases:
  - "HelpDialogForm"
  - "Ventana de Ayuda"
---

# Ventana de ayuda

El botón **Ayuda** y `Ctrl+/` abren `HelpDialogForm` (`src/launcher/EC.GuiHelp.cs`). Antes enviaban
`/help` al worker y la respuesta se escribía en la consola.

> [!note] El comando sigue existiendo
> `/help` sigue disponible en la consola; solo cambió la ruta del atajo gráfico.

## Qué ofrece

- Texto **seleccionable y copiable** (`RichTextBox` de solo lectura con `ShortcutsEnabled`).
- `Ctrl+C` copia la selección; si no hay selección, copia la línea completa. `Ctrl+A` selecciona todo.
- Menú contextual: copiar selección, copiar línea, copiar todo, seleccionar todo, insertar comando.
- Botones: **COPIAR TODO**, **COPIAR SELECCION**, **INSERTAR**, **CERRAR**.
- Filtro instantáneo por comando, descripción o sección, con contador de coincidencias.
- **Doble clic** (o INSERTAR) devuelve el comando a la ventana principal, que lo escribe en el
  campo de entrada y le da foco.
- Secciones: atajos de teclado, comandos agrupados por categoría y comandos personalizados.

## Dato de diseño

El pie usa una tabla de dos columnas (texto a la izquierda, acciones a la derecha) para que el
texto nunca se monte sobre los botones.

Relacionado: [[Paleta de comandos]], [[Indice de comandos]], [[Atajos de teclado]], [[Tema y controles]].