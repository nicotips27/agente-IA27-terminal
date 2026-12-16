# /models-available - Modelos API funcionales

Muestra los modelos probados que responden correctamente a chat/completions.

## Uso
```
/models-available
/models-available openrouter
/models-available nvidia
```

## Modelos funcionales (probados 15/12/2026)

### OpenRouter ( funcionan todos )
| Proveedor | Modelo | Status |
|-----------|--------|--------|
| OpenRouter | minimax/minimax-m3.1-flash | ✓ OK |
| OpenRouter | qwen/qwen3.5-flash-02-23 | ✓ OK |
| OpenRouter | openai/gpt-4.1-mini | ✓ OK |
| OpenRouter | google/gemini-2.5-flash-lite | ✓ OK |
| OpenRouter | anthropic/claude-sonnet-4.5 | ✓ OK |
| OpenRouter | mistralai/mistral-small-3.1-24b-instruct | ✓ OK |
| OpenRouter | moonshotai/kimi-k3 | ✓ OK |
| OpenRouter | qwen/qwen4-35b-a3b | ✓ OK |

### NVIDIA (clave actual revocada/403)
Los modelos de NVIDIA no están accesibles con la clave actual.
Posibles causas: clave revocada, cuota agotada, o acceso restringido.

### Groq
Sin probar (no tienes GROQ_API_KEY configurada)

## Para cambiar de proveedor

1. Configurar la API key del nuevo proveedor:
   ```powershell
   [Environment]::SetEnvironmentVariable('OPENROUTER_API_KEY', 'sk-or-...', 'User')
   ```

2. En EC CLI, usar `/model` para seleccionar un modelo disponible

3. Alternativamente, editar `config/ec.config.json`:
   ```json
   "provider": {
     "mode": "api",
     "api": "openrouter",
     "apiModel": "openai/gpt-4.1-mini"
   }
   ```