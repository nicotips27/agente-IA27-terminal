---
tags:
  - referencia
  - herramientas
aliases:
  - "Tools"
---

# Indice de herramientas

Las 17 herramientas del registro. Se registran con `Register-ECTool` en [[EC.Tools]] y el modelo las invoca con bloques `<ec-action>`.

Todas pasan por el permiso del agente, los hard denies del sandbox y las reglas finas: [[Seguridad y permisos]].

| Herramienta | Que hace | Confirmacion |
|---|---|---|
| [[list_dir]] | lista archivos de un directorio del workspace. | no |
| [[read_file]] | lee un archivo de texto del workspace. | no |
| [[write_file]] | crea o sobrescribe un archivo. | si |
| [[edit_file]] | reemplaza un fragmento unico. | si |
| [[search_text]] | busca texto literal en archivos. | no |
| [[run_command]] | ejecuta un comando permitido. | si |
| [[run_powershell]] | ejecuta un script de PowerShell 5. | si |
| [[run_python]] | ejecuta Python 3 con codigo inline o un archivo . | si |
| [[security_scan]] | escaneo nmap pasivo de puertos sobre destino autorizado (quick|standard). | si |
| [[osint_indicator]] | clasifica un indicador usando solo datos locales (sin red). | no |
| [[git_status]] | estado del repositorio (git status --short). | no |
| [[audit_tail]] | ultimas lineas de la bitacora de auditoria. | no |
| [[web_search]] | busca informacion publica en Internet. | si |
| [[web_fetch]] | consulta una URL HTTPS publica y devuelve texto. | si |
| [[browser]] | controla el navegador local de la maquina (Chrome). | si |
| [[load_skill]] | carga el cuerpo de un skill local por ID. | no |
| [[subagent]] | crea una sesion hija aislada con un agente subagent y devuelve su reporte. | no |

Ver tambien: [[Indice de comandos]], [[Indice de agentes]].

