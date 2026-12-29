# Pruebas manuales de la interfaz

Guía para probar `EC.GUI.exe` a mano. Cada bloque dice **qué hacer** y **qué tiene que pasar**.
Si algo falla, el detalle está en `ec-cli/ec-gui-error.log` (lo escribe la GUI cuando un control
revienta) y en `ec-cli/audit.log` (lo escribe el worker).

Antes de empezar:

```powershell
cd C:\Users\nicot\OneDrive\Desktop\gaga\ec-cli
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Build-Launcher.ps1
.\EC.GUI.exe
```

Estado actual del repo: suite en **679 PASS / 0 FAIL** (cambios locales sin commit).

---

## 1. Arranque

Abrir `EC.GUI.exe`. No debería aparecer ningún cartel de error.

Lo que se ve:

- Barra de título oscura con los tres puntos rojo/ámbar/verde a la izquierda y
  `Estalingrado Corp` a la derecha.
- Título `Conversación` con el subtítulo `Asistente local de codigo y seguridad`.
- Arriba a la derecha: `IR3C5.CORE` y un chip con el proveedor real (`OPENROUTER`
  si el modo es API, `LOCAL` si el motor es local).
- Debajo, la franja de pestañas con **una** pestaña `Conversación` ya creada y el botón `+`.
- La terminal arranca vacía con el mensaje `La terminal esta lista. Escribe una instruccion,
  usa /help o elige una sugerencia del composer.` hasta que el worker escribe el primer lote.
- La barra de estado dice `AGENTE <agente>  MODELO <modelo>  WORKSPACE <carpeta>  RED ON  PRIVADO`.

Cómo saber si algo va mal: si la terminal queda negra sin texto ni mensaje, o si la barra de
estado muestra `MODELO -`, el worker no conectó. Revisar `ec-gui-error.log`.

---

## 2. Barra de estado y modelo activo

Este es el bug que se corrigió: antes la GUI mostraba el GGUF local aunque el worker usara
un modelo por API.

1. Con `config/ec.config.json` en `"mode": "api"` y `"apiModel": "minimax/minimax-m3.1-flash"`,
   mirar la barra de estado al arrancar.
   Esperado: `MODELO minimax-m3.1-flash` (sin `...` adelante) y el chip del composer dice
   `MODELO: minimax-m3.1-flash  [API]`.
   Fallo si: aparece `...m2.5-coder...` o muestra `qwen2.5-coder`: el worker y la GUI no están
   de acuerdo en el modelo.
2. Pasar el mouse sobre la etiqueta `MODELO`: el tooltip muestra el id completo
   (`openrouter/minimax/minimax-m3.1-flash`).
3. Escribir `/status` en el composer y `Enter`: el panel de la terminal tiene que decir el
   mismo modelo que la barra de estado.

---

## 3. Pestañas

**3.1 Crear y numerar**

- `Ctrl+T` o botón `+`: aparece una pestaña nueva y queda activa.
- `/tab list` en el composer: lista las pestañas con el contador `(n/límite)`.
- Esperado: el límite que informa la consola coincide con el número que acepta el botón `+`.

**3.2 Cambiar**

- `Ctrl+Tab`: pasa a la siguiente pestaña.
- Clic sobre una pestaña inactiva: se activa y su contenido cambia.
- Esperado: la pestaña activa tiene acento cian en el borde superior y texto claro; las
  inactivas quedan atenuadas.

**3.3 Cerrar**

- Clic en la `X` de la pestaña (aparece al pasar el mouse o si está activa).
- `Ctrl+W` o `/tab close`.
- Clic derecho sobre una pestaña y `Cerrar pestaña`.
- Esperado: si cerrás la activa, queda otra activa y el contador baja. No se puede cerrar
  la última pestaña que queda.

**3.4 Contenido independiente**

1. En la pestaña 1 escribir `/remember prueba-a` y `Enter`.
2. `Ctrl+T`, en la pestaña 2 escribir `/status`.
3. Volver con `Ctrl+Tab`.
   Esperado: la pestaña 1 sigue mostrando su conversación, la pestaña 2 la suya. Cada
   pestaña guarda su sesión en `ec-cli/sessions/tab-<id>.json`.

**3.5 Agente por pestaña**

1. En la pestaña 1 poner `/agent plan`.
2. `Ctrl+T`, poner `/agent code`.
3. Volver a la pestaña 1 y mirar la etiqueta `AGENTE`:
   Esperado: `AGENTE plan` en la primera y `AGENTE code` en la segunda.

---

## 4. Límite de pestañas por proveedor

La API (`ui.apiMaxTabs`, 64 por defecto) deja abrir muchas. El local se calcula con
`floor(provider.ctx / ui.localTabContextChars)` y se corta con `ui.maxLocalTabs`.

Para probar el límite local sin tocar la configuración real:

1. Cerrar la GUI.
2. En `config/ec.config.json` cambiar `"mode": "api"` a `"mode": "local"` (guardar copia primero).
3. Abrir la GUI: con `ctx: 6144` y `localTabContextChars: 2048` el límite es **3**.
4. `Ctrl+T` dos veces: la tercera tiene que fallar con el mensaje de límite en la consola y el
   botón `+` queda deshabilitado, con el tooltip `Limite de 3 pestanas para el proveedor activo`.
5. Restaurar `"mode": "api"`.

Para cambiar el límite sin editar código: `ui.maxLocalTabs` (local) y `ui.apiMaxTabs` (API) en
`config/ec.config.json`.

---

## 5. Composer

**5.1 Chip de modelo**

- Clic en `MODELO: ... [API]` o `Ctrl+K`: abre el selector de modelos.
- Elegir uno: el chip, la barra de estado y la terminal tienen que mostrar el mismo modelo.

**5.2 Envío**

- Escribir texto: `ENVIAR` se habilita y el contador sube (`n / 16384 caracteres`).
- `Enter` envía, `Shift+Enter` mete una línea nueva sin enviar.
- Escribir `@` seguido de un nombre de archivo: adjunta el archivo (lo confirma el worker).
- Si el worker está ocupado, `ENVIAR` pasa a `DETENER` y corta la generación.
- Si se corta la conexión, el borrador **se conserva** en el campo.

**5.3 Sugerencias**

- `Analizar proyecto`, `Revisar seguridad` y `Explicar codigo`: rellenan el campo con el
  prompt listo para enviar.

**5.4 Scroll**

- Escribir muchas líneas en el campo: aparece la barra de scroll **oscura** a la derecha,
  no blanca. Es el mismo criterio que la terminal.

---

## 6. Terminal

- La barra de scroll tiene que ser oscura. Si se ve blanca, el tema no se aplicó.
- `Copiar` deja el texto en el portapapeles y el chip pasa a `COPIADO` unos segundos.
- `Exportar` pide ruta y escribe el archivo; el chip dice `EXPORTADO`.
- Mientras el modelo responde, el chip muestra `PENSANDO ...` en tono cian y `EN ESPERA`
  cuando termina.
- Si escribís más de una línea, el auto-scroll te sigue al fondo salvo que hayas hecho
  scroll hacia arriba: ahí se queda quieto hasta que vuelvas al fondo.
- `/clear` limpia la terminal y vuelve a aparecer el estado `La terminal esta lista`.

---

## 7. Barra lateral

- `Ctrl+B` o el botón `<<`/`>>`: pliega la barra a iconos y la vuelve a desplegar.
- Secciones: `GENERAL` (Conversacion, Workspace, Modelos, Agente), `PROYECTOS`, `RECURSOS`
  (Red, Conocimiento, Comandos) y `SOPORTE` (Ayuda, Configuracion).
- Sin proyectos abiertos, `PROYECTOS` muestra `Ninguno abierto / Usa /workspace para agregar`.
- Abrir un proyecto: `/workspace C:\Users\nicot\Downloads\j` (o una ruta permitida). Aparece
  en la lista y queda marcado. `Ctrl+Tab` ya no cambia de proyecto: cambia de pestaña.
  Para cambiar de proyecto, clic en la lista o `/workspace next` / `/workspace prev`.

---

## 8. Responsive

- Ventana de 1312x672: se ve todo.
- Reducir a ~960x620: la tarjeta `100% LOCAL` de la barra lateral se oculta para ceder espacio,
  el composer se mantiene entre 230 y 280 px, y el estado se acorta (`RED ON` sin `NET`).
- Ventana angosta: la barra de estado muestra solo lo esencial; `WORKSPACE` y `PRIVADO`
  desaparecen antes que el `AGENTE` y el `MODELO`.

---

## 9. Modales

- `Ctrl+P`: paleta de comandos. Escribir para filtrar, flechas para mover, `Enter` ejecuta,
  `Esc` cierra. Las categorías agrupan `Pestanas` (`/tab ...`).
- `Ctrl+/` o el botón `Ayuda`: ventana de ayuda con filtro y doble clic para insertar el
  comando en el campo.
- `Configuracion` (barra lateral o `Ctrl+M` para el sonido): ventana con pestañas
  `GENERAL`, `MODELOS API`, `DESCARGAS`, `CONOCIMIENTO`.
- En todos los modales el scroll y los listados deben ser oscuros, sin blanco.
- `Ctrl+B`: la barra lateral se expande/contrae con una transición corta; con las animaciones de Windows desactivadas, el cambio debe ser inmediato.
- Pasar el mouse sobre botones primarios y secundarios: el color cambia suavemente, sin parpadeos ni retrasar el clic.
- Pulsar `X`, `Alt+F4` o `Salir`: aparece `Confirmar salida`, con `No` seleccionado por defecto. Elegir `No` deja la app, el worker y la conversación activos; elegir `Sí` cierra EC CLI normalmente.

---

## 10. Modelos API: agregar y borrar

Pestaña `MODELOS API` de la ventana de Configuración.

![Pestaña Modelos API con los botones de agregar y quitar](screenshots/config-modelos-api.png)

**10.1 Agregar (lo que hay que probar)**

1. `AGREGAR RAPIDO` abre un diálogo de 3 pasos: proveedor, clave, modelos.
2. Elegir `NVIDIA`, pegar la clave y pulsar `CARGAR MODELOS DISPONIBLES`.
3. Marcar dos o tres modelos y pulsar `AGREGAR MODELO`.
4. Esperado: los modelos aparecen en la lista de la izquierda y en `Ctrl+K`.

**10.2 Quitar un solo modelo**

- Seleccionar un modelo de la lista y pulsar `QUITAR MODELO`.
- Esperado: desaparece de la lista y de `config/ec.config.json`. La clave no se toca.

**10.3 Vaciar todos los modelos de un proveedor (NVIDIA)**

1. Elegir `NVIDIA` en el combo de arriba.
2. Pulsar `VACIAR MODELOS`.
3. Aparece una confirmación: `Quitar los N modelos de NVIDIA?`. Salir con `No` no cambia nada.
4. Confirmar con `Si`.
5. Esperado:
   - La lista de modelos queda vacía.
   - Abajo dice `Modelos borrados: nvidia (N)`.
   - La clave sigue puesta: `Clave lista (NVIDIA_API_KEY, usuario de Windows)`.
   - `config/ec.config.json` tiene el proveedor `nvidia` con `"models": []`.

**10.4 Quitar el proveedor completo**

1. Con `NVIDIA` elegido, pulsar `QUITAR PROVEEDOR`.
2. Confirmar con `Si`.
3. Esperado:
   - `NVIDIA` desaparece del combo de proveedores.
   - Abajo dice `Proveedor quitado: nvidia (N modelos)`.
   - El combo muestra el proveedor que quedó (por ejemplo `OpenRouter`).
   - La clave `NVIDIA_API_KEY` sigue en el usuario de Windows: se borra aparte con `OLVIDAR CLAVE`.

**10.5 Qué pasa si el modelo borrado era el que está en uso**

- Si el modelo activo era del proveedor borrado, la GUI cambia sola a un modelo local y lo
  avisa: `El modelo en uso se elimino y se Cambio a local/...`.
- Si el worker está ocupado en ese momento, avisa: `Escribe /model local/... para cambiar`.
- Si el modelo por defecto de `config/ec.config.json` era el borrado, la GUI lo corrige a
  `"mode": "local"` para que el worker no arranque con una referencia rota.
- Al arrancar EC con un modelo por defecto inexistente, el worker avisa
  `El modelo por defecto 'X' ya no existe. Se usa el modelo local.` y sigue con el local.

**10.6 Volver a agregar lo borrado**

- `AGREGAR RAPIDO` de nuevo y repetir el paso 10.1. Los modelos vuelven a la lista.
- Sirve para probar si el ciclo borrar/agregar es entendible sin leer documentación.

---

## 11. Base local de conocimiento

En Configuración, abrir la pestaña `CONOCIMIENTO`.

1. Revisar la fuente, licencia, estado del índice y cantidad de fragmentos/fuentes.
2. Pulsar `DESCARGAR / ACTUALIZAR BASE`.
3. Esperado: el diálogo se cierra, el worker pide confirmación antes de acceder a Hugging Face y empieza a actualizar la caché local. Esta ruta usa el bucket público y no debe pedir `HF_TOKEN`.
4. Confirmar con **No**: la descarga se cancela y no debe comenzar la ingesta.
5. Repetir y confirmar con **Sí**: al finalizar, la terminal informa cuántos archivos se descargaron, cuáles ya estaban, bytes, fragmentos y fuentes.
6. Reabrir Configuración → `CONOCIMIENTO`: el estado debe mostrar `INDEXADA` y conteos actualizados.
7. Pulsar `REINDEXAR BASE`: reconstruye el índice desde la caché, sin tráfico de red.
8. Pulsar `VER ESTADO`: el worker muestra fuente, licencia, estado, cache e índice.
9. Verificar que la GUI no muestra ni registra el valor de ningún token. El corpus solo debe aparecer como contexto en consultas que coinciden con `knowledge.queryPatterns`.

Comandos equivalentes:

```
/knowledge download bucket   descarga el bucket público configurado, con confirmación
/knowledge reindex           reconstruye el índice desde la caché local
/knowledge status            muestra el estado detallado
```

---

## 12. Verificar el proyecto por dentro

Desde el composer, con la GUI andando:

```
/verify          valida JSON, compila, corre la suite y limpia ANSI del resultado
/verify quick    solo la validacion de JSON
/tab list        pestañas y límite activo
/status          panel de estado (modelo, origen, motor, red)
/diag            diagnóstico de proveedores: clave presente y modelo que responde
```

Por consola, desde `ec-cli`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\Run-Tests.ps1
```

Tiene que terminar en `679 PASS / 0 FAIL`.

---

## 13. Si algo falla

1. `ec-cli/ec-gui-error.log`: excepciones de la GUI, con el nombre del control que falló.
2. `ec-cli/audit.log`: comandos y resultados del lado del worker.
3. `ec-cli/data/ui-state.json`: pestañas abiertas, `activeTabId` y proyectos. Se puede
   borrar para volver al estado limpio (se recrea solo; se pierden las pestañas).
4. Las sesiones por pestaña viven en `ec-cli/sessions/tab-<id>.json`.
5. `ec-cli/config/ec.config.json.bak`: copia de la última configuración guardada desde la
   GUI. Si un borrado dejó el config raro, se puede copiar de vuelta a mano.

Lo que conviene copiar al reportar: qué acción, qué se esperaba, qué salió, y las últimas
líneas de esos dos logs.