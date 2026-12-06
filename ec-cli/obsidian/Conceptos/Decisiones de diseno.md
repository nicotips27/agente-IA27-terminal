---
tags:
  - concepto
  - decisiones
aliases:
  - "ADR"
  - "Por que"
---

# Decisiones de diseño

Registro corto de por qué el proyecto es como es.

## ¿Por qué PowerShell y no Python o Node?

Porque el objetivo era correr en cualquier Windows sin instalar nada: PowerShell 5.1 viene con el
sistema. Los módulos `.psm1` se importan con `-Global -DisableNameChecking` y no hay dependencias
externas.

## ¿Por qué protocolo de texto (`<ec-action>`) y no *tool calling* nativo?

Los modelos locales de 3B–7B tienen *tool calling* inconsistente. El bloque con JSON funciona con
cualquier *instruct*, es legible en la bitácora y hace el comportamiento predecible.

## ¿Por qué Named Pipe y no HTTP local?

El pipe tiene nombre aleatorio, *nonce* de sesión y verificación de usuario: es más difícil de
interceptar que un puerto abierto, y no exige abrir nada en el firewall.

## ¿Por qué RAG léxico y no embeddings?

Para no depender de SQLite ni de modelos de embedding: la recuperación es determinista, explicable y
cabe en PowerShell 5.1.

## ¿Por qué la GUI en WinForms compilado con `csc.exe`?

Para no exigir SDK ni NuGet: `csc.exe` viene con .NET Framework 4.x. El resultado es dos ejecutables
que se abren con doble clic.

## ¿Por qué la ayuda en ventana y no en la consola?

Porque la consola mezcla la conversación con la interfaz. Una ventana modal permite buscar, copiar y
pegar comandos sin ensuciar el historial: ver [[Ventana de ayuda]].

## ¿Por qué modo oscuro por defecto?

La herramienta se usa durante horas leyendo texto monoespaciado: el fondo grafito reduce la fatiga y
el acento azul mantiene el contraste. Ver [[Tema y controles]].

Relacionado: [[Vision general]], [[Estructura del proyecto]].