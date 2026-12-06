---
tags:
  - arquitectura
  - motor
aliases:
  - "llama-server"
  - "Proceso local"
---

# Motor local (llama-server)

La inferencia corre en un proceso aparte, lanzado por [[EC.Provider]].

## Cómo se lanza

```text
bin/llama-server.exe --host 127.0.0.1 --port 18080 -c 6144 <modelo.gguf> <capas GPU> <extraArgs>
```

- Solo escucha en **loopback**: el puerto no debe exponerse a la LAN.
- La API local **no usa API key**: la frontera de confianza es el loopback y el firewall.
- Espera `/health` antes del primer turno, con `provider.startupTimeoutSec`.

## Configuración que importa

| Clave | Efecto |
|---|---|
| `provider.exe` | Binario del motor (portable en `bin/`). |
| `provider.model` | GGUF activo. |
| `provider.ctx` | Ventana de contexto; umbral de compactación. |
| `provider.gpuLayers` | Capas en GPU. |
| `provider.extraArgs` | Argumentos libres. |

Los modelos se detectan solos en `models/`, incluidos los divididos en varios shards
(`-00001-of-00002.gguf`), y se muestran como uno solo.

Relacionado: [[Configuracion]], [[EC.Provider]], [[Vision general]].