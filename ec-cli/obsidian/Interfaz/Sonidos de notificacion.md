---
tags:
  - gui
aliases:
  - "Sonidos"
  - "Notificaciones"
---

# Sonidos de notificación

`src/launcher/EC.GuiNotifications.cs` recupera los dos WAV originales de IA27 Terminal y los
reproduce con `winmm!PlaySoundW` en modo `SND_ASYNC`.

| Evento | Sonido |
|---|---|
| Respuesta terminada | `notificacion/Notificaciones 1.wav` |
| Permiso, selección o entrada requerida | `notificacion/Notificaciones error.wav` |
| Error del worker | `notificacion/Notificaciones error.wav` |

## Reglas

- La reproducción es **asíncrona**: no frena el streaming ni el pipe.
- Si falta el archivo o `winmm` no responde, se usa `MessageBeep` como reserva.
- El aviso de "respuesta terminada" solo suena en turnos del modelo, no en comandos informativos
  como `/help`.
- El botón lateral **Sonido** o `Ctrl+M` activa o silencia los avisos; al reactivarlos se reproduce
  una muestra de confirmación. El control sigue disponible durante la generación.

Relacionado: [[Atajos de teclado]], [[MainForm]], [[Worker y bridge JSON]].