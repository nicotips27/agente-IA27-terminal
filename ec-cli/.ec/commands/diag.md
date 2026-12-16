# /diag - Diagnóstico de proveedores

Muestra el estado de las API keys y prueba modelos disponibles.

## Uso
```
/diag
/diag openrouter
/diag nvidia
```

## Salida
Lista cada proveedor con:
- Estado de la API key (presente/ausente)
- URL base del proveedor
- Pruebas rápidas de los primeros 5 modelos (status HTTP)

## Ejemplo
```
Proveedor: openrouter
  Base URL: https://openrouter.ai/api/v1
  API Key: OPENROUTER_API_KEY [presente]
  Probando modelos...
    minimax/minimax-m3.1-flash: 200
    qwen3.5-flash-02-23: 200
```