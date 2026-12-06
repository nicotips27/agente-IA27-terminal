# Vault de Obsidian — EC CLI

Este directorio es un **vault de Obsidian** con el proyecto EC CLI documentado en notas enlazadas.

## Cómo abrirlo

1. Abrí Obsidian.
2. **Open folder as vault** → elegí la carpeta `ec-cli/obsidian`.
3. Empezá por [[Inicio]] (o `Ctrl+O` y escribí «Inicio»).

No hace falta ningún plugin: todo usa enlaces internos entre notas, etiquetas y callouts estándar. Si instalás
**Dataview** y **Graph View** vas a poder explorar las relaciones entre módulos, herramientas y agentes.

## Cómo está organizado

| Carpeta | Contenido |
|---|---|
| Raíz | [[Inicio]]: panel de control del vault. |
| `Arquitectura/` | Cómo encajan el worker, el bridge y el motor local. |
| `Modulos/` | Una nota por módulo de `src/`. |
| `Interfaz/` | La capa gráfica WinForms: ventana, paleta, ayuda, sonidos, icono. |
| `Referencias/` | Índices generados desde el código: comandos, herramientas, agentes, configuración. |
| `Conceptos/` | Decisiones de diseño, seguridad y conocimiento local. |

## Mantenerlo al día

Las notas de `Referencias/` se generan desde el código real (herramientas, agentes, configuración,
pruebas). Si cambiás `src/EC.Tools.psm1`, `config/agents.json` o `config/ec.config.json`, regeneralas
para que el vault no quede desactualizado.