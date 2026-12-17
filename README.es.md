<div align="right">
  <a href="README.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="README.pt.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="README.es.md">🇪🇸 Español</a>
</div>

# RDP-Bridge

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![License: MIT](https://img.shields.io/badge/License-MIT-F7D460.svg)](LICENSE)
[![MCP](https://img.shields.io/badge/MCP-compatible-00A67E?logo=anthropic&logoColor=white)](https://modelcontextprotocol.io)
[![Transport](https://img.shields.io/badge/transport-RDP%20DVC-1E3A5F)](https://github.com/microsoft/rdp-dvc-plugin-samples)

> Ejecuta herramientas en un Windows Server a través de una sesión `mstsc.exe` ya establecida — sin SSH, sin puertos TCP adicionales.

RDP-Bridge expone un servidor [Model Context Protocol](https://modelcontextprotocol.io) que permite a Claude Code ejecutar comandos, transferir archivos y consultar el inventario de herramientas en un Windows Server remoto, usando el **RDP Dynamic Virtual Channel** como único transporte.

> **Solo uso autorizado.** Utilice RDP-Bridge exclusivamente en sistemas de su propiedad o para los que tenga permiso escrito explícito para realizar pruebas. Los autores no asumen responsabilidad por uso no autorizado o ilegal.

## Arquitectura

```
Claude Code (host · Windows 11)
  │  stdio
  ▼
RDP-Bridge MCP Server          src/rdp-bridge-mcp/
  │  Named Pipe  \\.\pipe\RDPBridge
  ▼
DVC Client Plugin              rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client/
  │  RDP Dynamic Virtual Channel  (sesión mstsc.exe existente)
  ▼
DVC Server (VM · Windows Server)
  │
  ▼
RDP-Bridge Worker              src/rdp-bridge-worker/
  │
  ▼
<vm-tools-dir>\<herramienta>
```

## Herramientas MCP

| Herramienta | Descripción |
|---|---|
| `rdp_status` | Verifica el estado del canal DVC y del worker |
| `rdp_execute` | Ejecuta una herramienta en la VM (stdout, stderr, exit code) |
| `rdp_inventory` | Lista los ejecutables disponibles en los directorios autorizados |
| `rdp_task_status` | Consulta el estado de una tarea en ejecución o completada |
| `rdp_cancel` | Cancela una tarea en ejecución |
| `rdp_upload` | Envía un archivo del host a la VM (verificación SHA-256) |
| `rdp_download` | Descarga un archivo de la VM al host (verificación SHA-256) |

## Requisitos

| Componente | Requisito |
|---|---|
| OS del host | Windows 11 x64 |
| OS de la VM | Windows Server (cualquier edición con RDP) |
| Runtime | .NET 8 SDK (host y VM) |
| Cliente RDP | `mstsc.exe` con sesión activa hacia la VM |

## Inicio rápido

### 1 — Build

```powershell
# MCP Server (host)
dotnet build src/rdp-bridge-mcp -c Release

# DVC Server (VM) — binario único, self-contained
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim
```

### 2 — Deploy del servidor en la VM

Copie `vm-share/server-trim/rdp-simple-plugin-server-csharp.exe` a cualquier directorio
en la VM y ejecútelo **dentro de la sesión RDP** (debe ejecutarse en la sesión, no como servicio).

```powershell
Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe -NoNewWindow
```

O manualmente, después de copiar el exe (doble clic en el Explorer dentro de la sesión RDP):

```
<vm-install-dir>\rdp-simple-plugin-server-csharp.exe
```

Coloque un `worker-config.json` junto al exe para configurar directorios autorizados,
timeouts y límites de tamaño. Vea `config/worker.example.json` para todas las opciones.

### 3 — Build y ejecución del plugin DVC cliente (host)

```powershell
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim

Start-Process vm-share/client-trim/rdp-simple-plugin-client-csharp.exe
```

El proceso cliente debe estar en ejecución mientras `mstsc.exe` tenga una sesión activa.
Si reinicia `mstsc.exe`, reinicie también el proceso cliente.

### 4 — Registrar el MCP en Claude Code

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

### 5 — Verificar

En Claude Code (o en cualquier host MCP):

```
rdp_status()  →  { "channel_open": true, "channel_id": 1 }
```

Si `channel_open` es `false`, el canal DVC no está establecido — reconecte `mstsc.exe`.

## Configuración

Copie `config/worker.example.json` al directorio del servidor en la VM y renómbrelo
`worker-config.json`. El servidor lo carga al iniciar; si está ausente, usa los valores
predeterminados integrados.

Campos principales:

| Campo | Descripción |
|---|---|
| `allowed_directories` | Directorios desde los que se pueden ejecutar o descargar herramientas |
| `allowed_upload_directories` | Directorios donde se aceptan cargas desde el host |
| `max_file_size_bytes` | Tamaño máximo de archivo para upload/download (predeterminado: 10 MB) |
| `default_timeout_seconds` | Timeout de ejecución predeterminado (predeterminado: 300 s) |
| `max_timeout_seconds` | Límite máximo de timeout (predeterminado: 1800 s) |
| `max_output_bytes` | Máximo de stdout+stderr por tarea (predeterminado: 10 MB) |

## Seguridad

- El worker valida todas las rutas con resolución física (`GetFinalPathNameByHandle`) para prevenir escapes vía symlink/junction.
- Los nombres de archivo en las cargas se verifican para separadores de ruta y secuencias de traversal antes de escribir.
- Los archivos se escriben en una ruta temporal y se renombran atómicamente solo después de la verificación SHA-256.
- ACL del Named Pipe y cuenta de worker dedicada con mínimos privilegios están planificados para la v1.0.

Consulte [`docs/security.md`](docs/security.md) para el modelo de amenazas completo, controles implementados y limitaciones conocidas.
Para reportar una vulnerabilidad, consulte [`SECURITY.md`](.github/SECURITY.md).

## Documentación

- [Guía de instalación](docs/installation.md)
- [Referencia de configuración e inicialización](docs/configuration.md)
- [Guía de uso](docs/usage.md)
- [Solución de problemas](docs/troubleshooting.md)
- [Seguridad](docs/security.md)

## Mantenimiento

Este proyecto se mantiene para un caso de uso específico y no está buscando activamente contribuciones externas. Siéntase libre de hacer un fork y adaptarlo a sus necesidades.

## Licencia

Este proyecto está licenciado bajo la **Licencia MIT** — vea [LICENSE](LICENSE).

Avisos de terceros (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
