---
tags:
  - referencia
  - configuracion
aliases:
  - "ec.config.json"
---

# Configuracion efectiva

`config/ec.config.json` es la unica fuente de configuracion. Estas son sus claves actuales (99 en total).

| Clave | Valor |
|---|---|
| `brand.name.` | `"EC CLI"` |
| `brand.company.` | `"Estalingrado Corp"` |
| `brand.tagline.` | `"Agente local de codigo y seguridad"` |
| `brand.url.` | `"https://estalingradocorp.com.ar/"` |
| `brand.version.` | `"0.2.0"` |
| `brand.prompt.` | `"EC"` |
| `brand.terminal.` | `"IA27 TERMINAL"` |
| `provider.mode.` | `"embedded"` |
| `provider.exe.` | `"bin/llama-server.exe"` |
| `provider.host.` | `"127.0.0.1"` |
| `provider.port.` | `18080` |
| `provider.model.` | `"models/qwen2.5-coder-7b-instruct-q3_k_m.gguf"` |
| `provider.ctx.` | `6144` |
| `provider.gpuLayers.` | `-1` |
| `provider.threads.` | `0` |
| `provider.alias.` | `"EC-Local"` |
| `provider.extraArgs.` | `[]` |
| `provider.startupTimeoutSec.` | `180` |
| `generation.temperature.` | `0.2` |
| `generation.topP.` | `0.9` |
| `generation.maxTokens.` | `2048` |
| `generation.requestTimeoutSec.` | `600` |
| `generation.maxToolRounds.` | `8` |
| `security.confirmWrites.` | `true` |
| `security.confirmCommands.` | `true` |
| `security.allowActiveScan.` | `true` |
| `security.allowPublicTargets.` | `false` |
| `security.allowedNetworks.` | `["127.0.0.0/8", "10.0.0.0/8", "192.168.0.0/16", "172.16.0.0/12", "1...` |
| `security.allowedCommands.` | `["git", "dotnet", "node", "npm", "npx", "python", "py", "rg", "find...` |
| `security.deniedCommandPatterns.` | `["(?i)(rm\\s+-rf|del\\s+/f|format\\s|shutdown|taskkill|Remove-Item\...` |
| `security.commandTimeoutSec.` | `60` |
| `security.scanTimeoutSec.` | `180` |
| `security.auditLog.` | `"data/audit.log"` |
| `security.sessionDir.` | `"data/sessions"` |
| `web.enabled.` | `true` |
| `web.confirmRequests.` | `true` |
| `web.searchProvider.` | `"duckduckgo"` |
| `web.requestTimeoutSec.` | `20` |
| `web.maxResponseBytes.` | `262144` |
| `web.maxModelChars.` | `50000` |
| `web.maxResults.` | `8` |
| `web.allowHttp.` | `false` |
| `web.allowPrivateNetworks.` | `false` |
| `web.allowedPorts.` | `[443]` |
| `web.userAgent.` | `"EC-CLI/0.2 local-security-console"` |
| `web.statusUrl.` | `"https://www.cloudflare.com/cdn-cgi/trace"` |
| `web.statusTimeoutSec.` | `5` |
| `web.braveApiKeyEnv.` | `"BRAVE_SEARCH_API_KEY"` |
| `web.searxngEndpoint.` | `""` |
| `knowledge.enabled.` | `true` |
| `knowledge.dataset.` | `"Vyber07/cyber-security"` |
| `knowledge.revision.` | `"bc7a780571cb67d482250649ab573908b9557873"` |
| `knowledge.license.` | `"Apache-2.0"` |
| `knowledge.source.` | `"bucket:nicotips27/cyber-security-bucket"` |
| `knowledge.cacheDir.` | `"data/knowledge/cache"` |
| `knowledge.indexPath.` | `"data/knowledge/index.jsonl"` |
| `knowledge.manifestPath.` | `"data/knowledge/manifest.json"` |
| `knowledge.tokenEnv.` | `"HF_TOKEN"` |
| `knowledge.include.` | `["LICENSE", "README.md", "cybersecurity-knowledge-expansion/*.json"...` |
| `knowledge.exclude.` | `["*__dup1*", "*aws_pdf_chunks*", "*code_train*", "*Cybersecurity-Sh...` |
| `knowledge.maxFileBytes.` | `8388608` |
| `knowledge.maxFiles.` | `120` |
| `knowledge.maxTotalBytes.` | `67108864` |
| `knowledge.maxApiBytes.` | `2097152` |
| `knowledge.chunkChars.` | `1800` |
| `knowledge.overlapChars.` | `180` |
| `knowledge.maxResults.` | `4` |
| `knowledge.maxContextChars.` | `4500` |
| `knowledge.queryPatterns.` | `["(?i)\\b(seguridad|ciberseguridad|cyber|ciber)\\b", "(?i)\\b(vulne...` |
| `ui.stateFile.` | `"data/ui-state.json"` |
| `ui.recentLimit.` | `10` |
| `workspace.roots.` | `[".."]` |
| `workspace.writeDenyPatterns.` | `["(^|[\\\\/])\\.git([\\\\/]|$)", "(^|[\\\\/])ec-cli[\\\\/]bin([\\\\...` |
| `workspace.readDenyPatterns.` | `["(^|[\\\\/])\\.git([\\\\/]|$)", "(^|[\\\\/])ec-cli[\\\\/]bin([\\\\...` |
| `workspace.maxReadBytes.` | `262144` |
| `permissions.rules.` | `[]` |
| `instructions.enabled.` | `true` |
| `instructions.files.` | `[]` |
| `instructions.globs.` | `[]` |
| `instructions.maxChars.` | `20000` |
| `commands.enabled.` | `true` |
| `commands.directory.` | `".ec/commands"` |
| `skills.enabled.` | `true` |
| `skills.directory.` | `".ec/skills"` |
| `skills.maxChars.` | `50000` |
| `compaction.auto.` | `true` |
| `compaction.threshold.` | `0.8` |
| `compaction.keepChars.` | `12000` |
| `snapshots.enabled.` | `true` |
| `snapshots.directory.` | `"data/snapshots"` |
| `snapshots.maxFileBytes.` | `1048576` |
| `subagents.enabled.` | `true` |
| `subagents.maxDepth.` | `1` |
| `theme.primary.` | `"Cyan"` |
| `theme.secondary.` | `"Green"` |
| `theme.warning.` | `"Yellow"` |
| `theme.error.` | `"Red"` |
| `theme.muted.` | `"DarkGray"` |
| `defaultAgent.` | `"code"` |

Ninguna clave de API vive aqui: se leen solo de variables de entorno. Ver [[Seguridad y permisos]] y [[EC.Core]].

