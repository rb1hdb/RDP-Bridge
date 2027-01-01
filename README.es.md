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
[![Build](https://github.com/rb1hdb/RDP-Bridge/actions/workflows/build.yml/badge.svg)](https://github.com/rb1hdb/RDP-Bridge/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/rb1hdb/RDP-Bridge)](https://github.com/rb1hdb/RDP-Bridge/releases/latest)

> **Estado:** herramienta de laboratorio funcional, en desarrollo — endurecimiento de seguridad pendiente (v1.3.0, sin fecha). Vea [ROADMAP.md](ROADMAP.md).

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
| `rdp_task_status` | Obtiene el resultado completo de una tarea por su `task_id` (o su estado en ejecución) |
| `rdp_cancel` | Solicita la cancelación de una tarea por su `task_id` |
| `rdp_upload` | Envía un archivo del host a la VM (verificación SHA-256) |
| `rdp_download` | Descarga un archivo de la VM al host (verificación SHA-256) |

## Requisitos

| Componente | Requisito |
|---|---|
| SO del host | Windows 11 x64 |
| SO de la VM | Windows Server (cualquier edición con RDP) — nada que instalar: el servidor es autocontenido |
| Compilar desde el código fuente | SDK de .NET 8 en el host (los binarios precompilados del Release no necesitan .NET) |
| PowerShell | 5.1+ (incluido en Windows 11 — sin instalación adicional) |
| Cliente RDP | `mstsc.exe` con sesión activa hacia la VM |

> .NET 8 llegó al final del soporte de Microsoft en noviembre de 2026. Los binarios precompilados
> incluyen ese runtime; el paso a .NET 10 (v1.2.0) está en la [hoja de ruta](ROADMAP.md).

*Probado en un host (Windows 11 x64) y dos VM Windows Server. Otros entornos no han sido probados.*

## Inicio rápido

### 1 — Obtener el código fuente y los binarios

```powershell
git clone https://github.com/rb1hdb/rdp-bridge.git
cd rdp-bridge
```

**Opción A — descargar los binarios precompilados (sin necesidad del SDK de .NET).** Obtenga
`rdp-simple-plugin-client-csharp.exe`, `rdp-bridge-vm.zip` y `rdp-bridge-mcp.exe` del último
[Release](https://github.com/rb1hdb/rdp-bridge/releases/latest) y téngalos a mano para los pasos 2 y 3.
Los ejecutables no están firmados digitalmente: SmartScreen de Windows puede avisar la primera vez
que se ejecute uno desde una copia descargada — elija **Más información → Ejecutar de todas formas**.

**Opción B — compilar desde el código fuente (requiere el SDK de .NET 8).**

```powershell
.\scripts\build.ps1
```

**Recomendado — configurar el worker antes de compilar:**

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edite config\worker-config.local.json: sustituya C:\YourTools por las rutas reales de sus herramientas
.\scripts\build.ps1   # lo copia automáticamente → vm-share\server-trim\worker-config.json
```

> **¿Por qué molestarse?** Sin configuración, el worker solo permite `C:\Windows\System32`:
> `rdp_inventory` devuelve cientos de binarios del sistema y sus propias herramientas quedan
> inaccesibles. Añada el directorio de sus herramientas para obtener un inventario limpio y útil.

### 2 — Instalar el plugin cliente (host) y desplegar el servidor (VM)

A partir de una compilación local:

```powershell
.\scripts\install-client.ps1
```

Con los binarios precompilados, apunte el script al plugin descargado:

```powershell
.\scripts\install-client.ps1 -ClientExe "$env:USERPROFILE\Downloads\rdp-simple-plugin-client-csharp.exe"
```

Esto instala e inicia el plugin cliente DVC en el **host**. Luego, dentro de la sesión
RDP, despliegue e inicie el servidor en la **VM**. Solo `rdp-bridge-vm.zip` va a la VM; el plugin
cliente y el servidor MCP se quedan en el host.

1. Conecte `mstsc.exe` a la VM (carga el plugin cliente automáticamente al conectar).
2. Copie el servidor a la VM (p. ej. `C:\RDP-Bridge\`) vía portapapeles RDP o Explorer:
   - **Compilación local:** todo el directorio `vm-share\server-trim\` — el exe del servidor y,
     si lo creó, su `worker-config.json`.
   - **Release:** extraiga `rdp-bridge-vm.zip` — el exe del servidor y
     `worker-config.example.json`. Renombre el ejemplo a `worker-config.json` y ajuste
     las rutas.
3. Inicie el servidor dentro de la sesión RDP:
   ```powershell
   Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
   ```
   Espere `[SimpleServer] Channel opened successfully` en la nueva ventana de consola.

![Servidor DVC en ejecución dentro de la sesión RDP en la VM, terminando en "Channel opened successfully"](docs/images/vm-server-channel-open.png)

*Salida esperada en la VM (en el ejemplo, instalado en `C:\RDP-Bridge`).*

### 3 — Registrar el servidor MCP

**Desde el código fuente (requiere el SDK de .NET 8):**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\ruta\a\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use la ruta absoluta de su clon: el servidor se inicia desde el directorio en el que
arranca el cliente MCP, así que una ruta relativa en `--project` no se resolvería.

**Desde el exe precompilado (sin SDK — `rdp-bridge-mcp.exe` de los Releases):**

```bash
claude mcp add rdp-bridge "C:\ruta\a\rdp-bridge-mcp.exe" -s user
```

**Otros clientes MCP** — configurar con:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\ruta\\a\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
}
```

### 4 — Verificar

En cualquier cliente MCP:

```
rdp_status()  →  { "channel_open": true, "channel_id": 1 }
```

Si `channel_open` es `false`, el canal DVC no está establecido — reconecte el `mstsc.exe`.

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
- El Worker se ejecuta como el usuario RDP interactivo y el Named Pipe del host no tiene ACL. Una
  cuenta de worker dedicada, con mínimos privilegios, y una ACL del pipe están planificadas para la v1.3.0, aún
  sin fecha — vea [ROADMAP.md](ROADMAP.md).

Consulte [`docs/security.md`](docs/security.md) para el modelo de amenazas completo, controles implementados y limitaciones conocidas.
RDP-Bridge no ofrece soporte de seguridad — consulte [`SECURITY.md`](.github/SECURITY.md).

## Documentación

- [Guía de instalación](docs/es/installation.md)
- [Referencia de configuración e inicialización](docs/es/configuration.md)
- [Guía de uso](docs/es/usage.md)
- [Solución de problemas](docs/es/troubleshooting.md)
- [Seguridad](docs/es/security.md)

Las guías también están en [English](docs/installation.md) y
[Português](docs/pt/installation.md) — cada guía tiene un selector de idioma en la parte
superior.

## Mantenimiento

Este proyecto se mantiene para un caso de uso específico. Los issues, pull requests y reportes de
vulnerabilidades no se atienden. Siéntase libre de hacer un fork y adaptarlo a sus necesidades.

## Licencia

Este proyecto está licenciado bajo la **Licencia MIT** — vea [LICENSE](LICENSE).

Avisos de terceros (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
