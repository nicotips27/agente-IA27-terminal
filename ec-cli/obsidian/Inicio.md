---
tags:
  - mapa
  - inicio
aliases:
  - "MOC EC CLI"
---

# Inicio — EC CLI

Panel de control del vault. Desde acá se llega a todo.

## Qué es EC CLI

Agente local de **código y seguridad** para Windows, escrito en PowerShell, con consola e interfaz
gráfica WinForms. La inferencia corre siempre contra un `llama-server` local en `127.0.0.1:18080`;
la web es opcional, controlada y auditada.

- Empezar por: [[Vision general]]
- Ver el mapa completo: [[Estructura del proyecto]]

## Mapa del vault

### Arquitectura
- [[Vision general]]
- [[Worker y bridge JSON]]
- [[Flujo de una respuesta]]
- [[Motor local llama-server]]
- [[Estructura del proyecto]]

### Módulos
- [[EC.Core]] · [[EC.Provider]] · [[EC.Web]] · [[EC.Extensions]] · [[EC.Tools]]
- [[EC.Knowledge]] · [[EC.Agents]] · [[EC.UI]] · [[EC.Bridge]] · [[EC.REPL]]

### Interfaz gráfica
- [[MainForm]] · [[Tema y controles]] · [[Paleta de comandos]] · [[Ventana de ayuda]]
- [[Sonidos de notificacion]] · [[Icono de marca]] · [[Scroll estable]] · [[Atajos de teclado]]

### Referencias (índices)
- [[Indice de comandos]] · [[Indice de herramientas]] · [[Indice de agentes]]
- [[Configuracion]] · [[Pruebas]] · [[Glosario]] · [[Bitacora de cambios]]

### Conceptos
- [[Decisiones de diseno]] · [[Seguridad y permisos]] · [[Conocimiento local RAG]]

## Accesos rápidos del proyecto

| Necesito… | Dónde mirar |
|---|---|
| Entender una respuesta del modelo | [[Flujo de una respuesta]] |
| Saber qué herramientas hay | [[Indice de herramientas]] |
| Saber qué puede hacer un agente | [[Indice de agentes]] |
| Cambiar un parámetro | [[Configuracion]] |
| Entender por qué algo se diseñó así | [[Decisiones de diseno]] |
| Compilar o probar | [[Operacion y build]] |
| Un atajo de la GUI | [[Atajos de teclado]] |

> [!note] Estado
> Suite de pruebas: ver [[Pruebas]]. Interfaz: modo oscuro macOS, chrome propio y paleta de comandos.