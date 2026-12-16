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
# MCP Server
dotnet build src/rdp-bridge-mcp -c Release

# DVC Server (VM binary)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-server `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/server-trim

# DVC Client Plugin (host binary)
dotnet publish rdp-dvc-plugin-samples/Simple/dotnet/rdp-simple-plugin-client `
    -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true `
    -o vm-share/client-trim
```

---

## 2 — Map a shared drive to the VM (optional but convenient)

```powershell
subst V: <repo-root>\vm-share
```

In `Default.rdp`, add `drivestoredirect:s:V:` before connecting.
Note: `mstsc.exe` overwrites the `.rdp` file on disconnect — reconfigure before reconnecting.

---

## 3 — Deploy server to the VM

Inside the RDP session on the VM:

```
# Copy from V:\server-trim\ (or any shared path)
copy V:\server-trim\rdp-simple-plugin-server-csharp.exe C:\AIRedTeam\RDP-Bridge\

# Create directories
mkdir C:\AIRedTeam\RDP-Bridge
mkdir C:\AIRedTeam\Workspace

# Copy and rename configuration
copy V:\...\config\worker.example.json C:\AIRedTeam\RDP-Bridge\worker-config.json
```

Edit `worker-config.json` to match your environment (paths, timeouts, size limits).

### Start the server

```
C:\AIRedTeam\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
```

The server must run **inside the RDP session** — it uses `WTSVirtualChannelOpenEx` which
requires a session context. Run it in the foreground or as a scheduled task triggered at
session logon.

Expected output:

```
RDP DVC Simple Plugin Server (C#)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Waiting for client connection...
```

---

## 4 — Run the DVC client plugin (host)

```powershell
Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe `
    -RedirectStandardOutput client.log -NoNewWindow
```

This process establishes the DVC channel on the host side and starts the Named Pipe server
(`\\.\pipe\RDPBridge`). It must be running whenever the RDP session is active.

---

## 5 — Register MCP with Claude Code

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

The `-s user` flag registers the server globally for your user account.

---

## 6 — Verify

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

If you restart `mstsc.exe` or the VM:

1. Kill the DVC client plugin process on the host.
2. Reconnect `mstsc.exe`.
3. Start the DVC server on the VM inside the new session.
4. Start the DVC client plugin on the host.
5. The MCP server reconnects automatically on the next tool call.

---

## Update procedure

1. Build new binaries (step 1).
2. Kill the DVC client plugin on the host.
3. Copy new server exe to the VM.
4. Restart server on VM and client plugin on host.
5. No MCP server restart needed if only the worker/server changed.
