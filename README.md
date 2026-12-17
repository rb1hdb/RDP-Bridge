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

> Execute tools inside a Windows Server through an existing `mstsc.exe` RDP session — no SSH, no extra TCP ports.

RDP-Bridge exposes a [Model Context Protocol](https://modelcontextprotocol.io) server that lets Claude Code run commands, transfer files, and query tool inventory on a remote Windows Server, using the **RDP Dynamic Virtual Channel** as the sole transport.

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
| `rdp_task_status` | Query the state of a running or completed task |
| `rdp_cancel` | Cancel a running task |
| `rdp_upload` | Upload a file from host to VM (SHA-256 verified) |
| `rdp_download` | Download a file from VM to host (SHA-256 verified) |

## Requirements

| Component | Requirement |
|---|---|
| Host OS | Windows 11 x64 |
| VM OS | Windows Server (any edition with RDP) |
| Runtime | .NET 8 SDK (host and VM) |
| RDP client | `mstsc.exe` with an active session to the VM |

## Quick Start

### 1 — Build

```powershell
# MCP Server (host)
dotnet build src/rdp-bridge-mcp -c Release

# DVC Server (VM) — single-file, self-contained
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim
```

### 2 — Deploy server to VM

Copy `vm-share/server-trim/rdp-simple-plugin-server-csharp.exe` to any directory on the VM
and run it **inside the RDP session** (it must run in the session, not as a background service).

```powershell
Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe -NoNewWindow
```

Or start it manually after copying (double-click in Explorer inside the RDP session):

```
<vm-install-dir>\rdp-simple-plugin-server-csharp.exe
```

Place a `worker-config.json` next to the exe to set allowed directories, timeouts and size
limits. See `config/worker.example.json` for all options. If the file is absent, built-in
defaults apply.

### 3 — Build and run the DVC client plugin (host)

```powershell
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim

Start-Process vm-share/client-trim/rdp-simple-plugin-client-csharp.exe
```

The client process must be running when `mstsc.exe` has an active session. If you restart
`mstsc.exe`, restart the client process too.

### 4 — Register MCP with Claude Code

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

### 5 — Verify

In Claude Code (or any MCP host):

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
- Named Pipe ACL and a dedicated low-privilege worker account are planned for v1.0.

See [`docs/security.md`](docs/security.md) for the full threat model, implemented controls, and known limitations.
To report a vulnerability, see [`SECURITY.md`](.github/SECURITY.md).

## Documentation

- [Installation guide](docs/installation.md)
- [Configuration & startup reference](docs/configuration.md)
- [Usage guide](docs/usage.md)
- [Troubleshooting](docs/troubleshooting.md)
- [Security](docs/security.md)

## Maintenance

This project is maintained for a specific use case and is not actively seeking external contributions. Feel free to fork and adapt it to your needs.

## License

This project is licensed under the **MIT License** — see [LICENSE](LICENSE).

Third-party notices (Microsoft `rdp-dvc-plugin-samples`, MIT): [LICENSES/](LICENSES/).
