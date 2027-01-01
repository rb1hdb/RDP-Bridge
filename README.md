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

> **Status:** functional lab tool, in development — security hardening pending (v1.3.0, not scheduled). See [ROADMAP.md](ROADMAP.md).

> Execute tools inside a Windows Server through an existing `mstsc.exe` RDP session — no SSH, no extra TCP ports.

RDP-Bridge exposes a [Model Context Protocol](https://modelcontextprotocol.io) server that lets any MCP client run commands, transfer files, and query tool inventory on a remote Windows Server, using the **RDP Dynamic Virtual Channel** as the sole transport.

> **Authorized use only.** Use RDP-Bridge exclusively on systems you own or have explicit written permission to test. The authors assume no responsibility for unauthorized or illegal use.

## Architecture

```
Claude Code (host · Windows 11)
  │  stdio
  ▼
RDP-Bridge MCP Server          src/rdp-bridge-mcp/
  │  Named Pipe  \\.\pipe\RDPBridge
  ▼
DVC Client Plugin              rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client/
  │  RDP Dynamic Virtual Channel  (existing mstsc.exe session)
  ▼
DVC Server (Windows Server)
  │
  ▼
RDP-Bridge Worker              src/rdp-bridge-worker/
  │
  ▼
<vm-tools-dir>\<tool>
```

## MCP Tools

| Tool | Description |
|---|---|
| `rdp_status` | Check DVC channel and worker status |
| `rdp_execute` | Run a tool in the VM (stdout, stderr, exit code) |
| `rdp_inventory` | List available executables in allowed directories |
| `rdp_task_status` | Get the full result of a task by `task_id` (or its running state) |
| `rdp_cancel` | Request cancellation of a task by `task_id` |
| `rdp_upload` | Upload a file from host to VM (SHA-256 verified) |
| `rdp_download` | Download a file from VM to host (SHA-256 verified) |

## Requirements

| Component | Requirement |
|---|---|
| Host OS | Windows 11 x64 |
| VM OS | Windows Server (any edition with RDP) — nothing to install, the server is self-contained |
| Build from source | .NET 8 SDK on the host (the pre-built Release binaries need no .NET) |
| PowerShell | 5.1+ (built into Windows 11 — no extra install needed) |
| RDP client | `mstsc.exe` with an active session to the VM |

> .NET 8 reached the end of Microsoft's support in November 2026. The pre-built binaries embed
> that runtime; the move to .NET 10 (v1.2.0) is on the [roadmap](ROADMAP.md).

*Tested on one host (Windows 11 x64) and two Windows Server VMs. Other environments are untested.*

## Quick Start

### 1 — Get the source and the binaries

```powershell
git clone https://github.com/rb1hdb/rdp-bridge.git
cd rdp-bridge
```

**Option A — download the pre-built binaries (no .NET SDK needed).** Get
`rdp-simple-plugin-client-csharp.exe`, `rdp-bridge-vm.zip` and `rdp-bridge-mcp.exe` from the latest
[Release](https://github.com/rb1hdb/rdp-bridge/releases/latest) and keep them for steps 2 and 3.
The executables are not code-signed: Windows SmartScreen may warn the first time one is run from
a downloaded copy — choose **More info → Run anyway**.

**Option B — build from source (requires the .NET 8 SDK).**

```powershell
.\scripts\build.ps1
```

**Recommended — set up a worker config before building:**

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edit config\worker-config.local.json: replace C:\YourTools with your actual tool paths
.\scripts\build.ps1   # automatically stages it → vm-share\server-trim\worker-config.json
```

> **Why bother?** Without a config the worker only allows `C:\Windows\System32`, which
> means `rdp_inventory` returns hundreds of system binaries and your own tools are
> unreachable. Add your tool directory to get a clean, useful inventory.

### 2 — Install the client plugin (host) and deploy the server (VM)

From a source build:

```powershell
.\scripts\install-client.ps1
```

With the pre-built binaries, point the script at the downloaded plugin:

```powershell
.\scripts\install-client.ps1 -ClientExe "$env:USERPROFILE\Downloads\rdp-simple-plugin-client-csharp.exe"
```

This installs and starts the DVC client plugin on the **host**. Then, inside the RDP
session, deploy and start the server on the **VM**. Only `rdp-bridge-vm.zip` goes to the VM;
the client plugin and the MCP server stay on the host.

1. Connect `mstsc.exe` to the VM (loads the client plugin automatically on connect).
2. Copy the server to the VM (e.g. `C:\RDP-Bridge\`) via RDP clipboard or Explorer:
   - **Source build:** the whole `vm-share\server-trim\` directory — the server exe and,
     if you set one up, your `worker-config.json`.
   - **Release:** extract `rdp-bridge-vm.zip` — the server exe and
     `worker-config.example.json`. Rename the example to `worker-config.json` and edit
     the paths.
3. Start the server inside the RDP session:
   ```powershell
   Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
   ```
   Wait for `[SimpleServer] Channel opened successfully` in the new console window.

![DVC server running inside the RDP session on the VM, ending with "Channel opened successfully"](docs/images/vm-server-channel-open.png)

*Expected output on the VM (in the example, installed at `C:\RDP-Bridge`).*

### 3 — Register the MCP server

**From source (requires .NET 8 SDK):**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\path\to\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use the absolute path of your clone: the server is launched from whatever directory the
MCP client starts in, so a relative `--project` path would not resolve.

**From the pre-built exe (no SDK needed — `rdp-bridge-mcp.exe` from Releases):**

```bash
claude mcp add rdp-bridge "C:\path\to\rdp-bridge-mcp.exe" -s user
```

**Other MCP clients** — configure with:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\path\\to\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
}
```

### 4 — Verify

In any MCP client:

```
rdp_status()  →  { "channel_open": true, "channel_id": 1 }
```

If `channel_open` is `false`, the DVC channel is not established — reconnect `mstsc.exe`.

## Configuration

Copy `config/worker.example.json` to the VM directory next to the server executable
and rename it `worker-config.json`. The server loads it on startup; if the file is absent
it falls back to built-in defaults.

Key fields:

| Field | Description |
|---|---|
| `allowed_directories` | Directories from which tools may be executed or downloaded |
| `allowed_upload_directories` | Directories where uploads from the host are accepted |
| `max_file_size_bytes` | Maximum upload/download file size (default: 10 MB) |
| `default_timeout_seconds` | Default execution timeout (default: 300 s) |
| `max_timeout_seconds` | Hard cap on timeout (default: 1800 s) |
| `max_output_bytes` | Maximum stdout+stderr per task (default: 10 MB) |

## Security notes

- The worker validates all paths with physical resolution (`GetFinalPathNameByHandle`) to prevent symlink/junction escapes.
- File names in uploads are checked for path separators and traversal sequences before the file is written.
- Files are written to a temporary path and renamed atomically only after SHA-256 verification.
- The Worker runs as the interactive RDP user and the host Named Pipe has no ACL. A dedicated
  low-privilege worker account and a pipe ACL are planned for v1.3.0, not scheduled yet — see
  [ROADMAP.md](ROADMAP.md).

See [`docs/security.md`](docs/security.md) for the full threat model, implemented controls, and known limitations.
RDP-Bridge provides no security support — see [`SECURITY.md`](.github/SECURITY.md).

## Documentation

- [Installation guide](docs/installation.md)
- [Configuration & startup reference](docs/configuration.md)
- [Usage guide](docs/usage.md)
- [Troubleshooting](docs/troubleshooting.md)
- [Security](docs/security.md)

The guides are also available in [Português](docs/pt/installation.md) and
[Español](docs/es/installation.md) — every guide has a language switcher at the top.

## Maintenance

This project is maintained for a specific use case. Issues, pull requests and vulnerability
reports are not triaged. Feel free to fork and adapt it to your needs.

## License

This project is licensed under the **MIT License** — see [LICENSE](LICENSE).

Third-party notices (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
