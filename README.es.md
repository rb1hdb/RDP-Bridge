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

RDP-Bridge expone un servidor [Model Context Protocol](https://modelcontextprotocol.io) que permite a cualquier cliente MCP ejecutar comandos, transferir archivos y consultar el inventario de herramientas en un Windows Server remoto, usando el **RDP Dynamic Virtual Channel** como único transporte.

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

### 1 — Clonar

```powershell
git clone https://github.com/rb1hdb/rdp-bridge.git
cd rdp-bridge
```

### 2 — Build

```powershell
.\scripts\build.ps1
```

Compila todos los componentes y prepara `vm-share/server-trim/` (exe del servidor + config).

**Opcional — personalizar la config del worker antes del build:**

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json (defina allowed_directories, etc.)
.\scripts\build.ps1   # lo copia automáticamente → vm-share\server-trim\worker-config.json
```

Sin config, solo las herramientas de `C:\Windows\System32` son accesibles en la VM.

### 3 — Instalar el plugin cliente y desplegar el servidor en la VM

```powershell
.\scripts\install-client.ps1
```

Esto instala e inicia el plugin cliente DVC en el **host**. Luego, dentro de la sesión
RDP, despliegue e inicie el servidor en la **VM**:

1. Conecte `mstsc.exe` a la VM (carga el plugin cliente automáticamente al conectar).
2. Copie `vm-share\server-trim\` a la VM (p. ej. `C:\RDPBridge\`) vía portapapeles RDP
   o Explorer. Contiene el exe del servidor y `worker-config.json`.
3. Inicie el servidor dentro de la sesión RDP:
   ```powershell
   Start-Process C:\RDPBridge\rdp-simple-plugin-server-csharp.exe
   ```
   Espere `[SimpleServer] Channel opened successfully` en la nueva ventana de consola.

### 4 — Registrar el servidor MCP

**Claude Code:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

**Otros clientes MCP** — configurar con:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "src/rdp-bridge-mcp", "--no-build", "-c", "Release"],
  "cwd": "<raíz-del-repo>"
}
```

### 5 — Verificar

En cualquier cliente MCP:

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
