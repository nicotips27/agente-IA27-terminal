---
tags:
  - modulo
aliases:
  - "EC.Web.psm1"
---

# EC.Web

Búsqueda y fetch web con política de egreso propia. No es un cliente HTTP genérico.

## Cadena de controles

1. Red habilitada para la sesión (`web.enabled`) y confirmación explícita.
2. Validación de esquema (solo HTTPS salvo `web.allowHttp`), puerto permitido, credenciales
   embebidas, longitud y destino.
3. Resolución DNS y bloqueo de direcciones privadas, reservadas y de metadata
   (`Test-ECPrivateAddress`).
4. Apertura de TCP contra una IP ya validada; TLS 1.2 con el *hostname* original.
5. Redirecciones: se resuelven y **se revalidan** a mano, máximo cuatro, sin arrastrar credenciales.
6. Timeout, límite de bytes, `Content-Type`, codificación y truncado de contexto.
7. Devolución al agente como **dato no confiable** + auditoría redactada.

## Proveedores

| Proveedor | Clave |
|---|---|
| `duckduckgo` | Por defecto, sin clave. |
| `brave` | `BRAVE_SEARCH_API_KEY` en el entorno. |
| `searxng` | `web.searxngEndpoint` configurado. |

Las claves **nunca** se guardan en `config/` ni se heredan a procesos hijos.

Relacionado: [[Seguridad y permisos]], [[Indice de herramientas]], [[Configuracion]].