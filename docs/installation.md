# RDP-Bridge — Installation Guide

## Prerequisites

### Host (Windows 11)
- .NET 8 SDK
- `mstsc.exe` (built into Windows — no extra install needed)
- Claude Code

### VM (Windows Server)
- .NET 8 Runtime or SDK
- RDP enabled and accessible from the host

---

## 1 — Build

From the repository root on the host:

```powershell
.\scripts\build.ps1
```

Or manually:

```powershell
# MCP Server
dotnet build src/rdp-bridge-mcp -c Release

# DVC Server (VM binary — single-file, self-contained)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim

# DVC Client Plugin (host binary — single-file, self-contained)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim
```

---

## 2 — Deploy server to the VM

Copy `vm-share/server-trim/rdp-simple-plugin-server-csharp.exe` to any directory on the VM.
The easiest way is to drag-and-drop it via the RDP Explorer window.

Inside the RDP session on the VM, start the server:

```powershell
Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe -NoNewWindow
```

Or just double-click the exe in Explorer inside the RDP session.

The server **must run inside the RDP session** — it uses `WTSVirtualChannelOpenEx` which
requires a session context. Run it in the foreground or as a scheduled task triggered at
session logon.

Expected output (channel opens immediately if the host client is already running):

```
RDP DVC Simple Plugin Server (C#)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Channel opened successfully
[SimpleServer] Entering WTS API mode (Ctrl+C to exit)...
```

If instead you see `Opening channel...` with no further output, the host client plugin is
not running yet — complete step 3 and reconnect `mstsc.exe`.

### Configuration

Copy `config/worker.example.json` to `<vm-install-dir>\worker-config.json` and edit it
to set your tool directories, workspace, timeouts and size limits. The server loads it on
startup; if the file is absent it falls back to built-in defaults.

---

## 3 — Install the DVC client plugin (host)

```powershell
.\scripts\install-client.ps1
```

This registers the COM LocalServer, adds it to startup, and starts it now.

Or manually:

```powershell
# Register
vm-share\client-trim\rdp-simple-plugin-client-csharp.exe /register

# Start
Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe -NoNewWindow
```

This process establishes the DVC channel on the host side and starts the Named Pipe server
(`\\.\pipe\RDPBridge`). It must be running whenever the RDP session is active.

---

## 4 — Register MCP with Claude Code

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

The `-s user` flag registers the server globally for your user account.

---

## 5 — Verify

In Claude Code, call:

```
rdp_status()
```

Expected response:

```json
{ "channel_open": true, "channel_id": 1 }
```

If `channel_open` is `false`, see [Troubleshooting](troubleshooting.md).

---

## Restart procedure

If you restart `mstsc.exe` or the VM, follow this order exactly:

1. Kill the DVC client plugin process on the host:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-client-csharp -Force -ErrorAction SilentlyContinue
   ```
2. Start the DVC client plugin on the host:
   ```powershell
   Start-Process "$env:LOCALAPPDATA\RDP-Bridge\rdp-simple-plugin-client-csharp.exe" -NoNewWindow
   ```
3. Connect (or reconnect) `mstsc.exe` to the VM — this loads the plugin into the session.
4. Inside the RDP session on the VM, restart the DVC server:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue
   Start-Sleep 1
   Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe -NoNewWindow
   ```
   Expected output: `Channel opened successfully`.
5. The MCP server reconnects automatically on the next tool call.

> **Order matters:** the host client plugin must be running and `mstsc.exe` must be connected
> *before* the VM server is started. Starting the server first results in
> `WTSVirtualChannelOpenEx failed: 31` (client not connected).

**Shortcut:** `.\scripts\restart.ps1 -VmInstallDir <vm-install-dir>` automates steps 1–3
on the host, prints the VM commands at the right moment, and waits for the Named Pipe to
confirm the channel is up.

---

## Update procedure

1. Build new binaries: `.\scripts\build.ps1`
2. Kill the DVC client plugin on the host.
3. Copy the new server exe to the VM and restart it inside the RDP session.
4. Start the DVC client plugin on the host: `.\scripts\install-client.ps1`
5. No MCP server restart needed if only the worker/server changed.
