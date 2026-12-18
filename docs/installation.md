# RDP-Bridge — Installation Guide

## Prerequisites

### Host (Windows 11)
- PowerShell 7+ (`winget install Microsoft.PowerShell` — required to run the build scripts)
- .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`)
- `mstsc.exe` (built into Windows — no extra install needed)
- An MCP client (Claude Code or any other)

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

## 2 — Install the DVC client plugin (host)

```powershell
.\scripts\install-client.ps1
```

This registers the COM LocalServer, adds it to startup, and starts it silently in the
background. It must be running whenever the RDP session is active.

Or manually:

```powershell
# Register
vm-share\client-trim\rdp-simple-plugin-client-csharp.exe /register

# Start (hidden — no terminal window)
Start-Process vm-share\client-trim\rdp-simple-plugin-client-csharp.exe -WindowStyle Hidden
```

---

## 3 — Connect mstsc.exe to the VM (host)

Open `mstsc.exe` and connect to the VM. This loads the DVC client plugin automatically
into the RDP session via COM — the plugin does not need to be restarted separately.

---

## 4 — Deploy server to the VM

Copy the entire `vm-share/server-trim/` directory to the VM — it contains the server exe
and the worker config (if you have one). The easiest way is via the RDP Explorer window
or RDP clipboard.

Inside the RDP session on the VM, start the server:

```powershell
Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe
```

Or double-click the exe in Explorer inside the RDP session.

The server **must run inside the RDP session** — it uses `WTSVirtualChannelOpenEx` which
requires a session context.

Expected output (a new console window opens):

```
RDP DVC Simple Plugin Server (C#)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Channel opened successfully
[SimpleServer] Entering WTS API mode (Ctrl+C to exit)...
```

If instead you see `Opening channel...` with no further output, `mstsc.exe` is not yet
connected — reconnect and try again.

### Configuration

The build script automatically stages your local config to `vm-share/server-trim/worker-config.json`
if `config/worker-config.local.json` exists. **This step is strongly recommended** — without
it the worker only allows `C:\Windows\System32`, so `rdp_inventory` returns hundreds of
system binaries and your own tools are unreachable.

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edit config\worker-config.local.json: replace C:\YourTools with your actual tool paths
.\scripts\build.ps1   # stages it to vm-share\server-trim\worker-config.json
```

Then copy `vm-share\server-trim\worker-config.json` to the VM together with the exe.
The server loads `worker-config.json` on startup; if the file is absent it falls back
to built-in defaults (only `C:\Windows\System32` is accessible).

---

## 5 — Register MCP server

**Claude Code:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

The `-s user` flag registers the server globally for your user account.

**Other MCP clients** — configure with:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "src/rdp-bridge-mcp", "--no-build", "-c", "Release"],
  "cwd": "<repo-root>"
}
```

---

## 6 — Verify

In any MCP client, call:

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

If you restart `mstsc.exe` or the VM, run on the **host**:

```powershell
.\scripts\restart.ps1 -VmInstallDir <vm-install-dir>
```

The script kills and restarts the host client plugin, then prints the exact steps to
complete on the VM and waits for the Named Pipe to confirm the channel is up.

> **Order matters:** the host client plugin must be running and `mstsc.exe` must be
> connected *before* the VM server is started. Starting the server first results in
> `WTSVirtualChannelOpenEx failed: 31` (client not connected).

<details>
<summary>Manual steps (without restart.ps1)</summary>

1. **[HOST]** Kill the DVC client plugin:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-client-csharp -Force -ErrorAction SilentlyContinue
   ```
2. **[HOST]** Start the DVC client plugin:
   ```powershell
   Start-Process "$env:LOCALAPPDATA\RDP-Bridge\rdp-simple-plugin-client-csharp.exe" -WindowStyle Hidden
   ```
3. **[HOST]** Connect (or reconnect) `mstsc.exe` — this loads the plugin into the session.
4. **[VM]** Inside the RDP session, restart the DVC server:
   ```powershell
   Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue
   Start-Sleep 1
   Start-Process <vm-install-dir>\rdp-simple-plugin-server-csharp.exe
   ```
   Expected output: `[SimpleServer] Channel opened successfully`.
5. The MCP server reconnects automatically on the next tool call.

</details>

---

## Update procedure

1. Build new binaries: `.\scripts\build.ps1`
2. Kill the DVC client plugin on the host.
3. Copy the new server exe to the VM and restart it inside the RDP session.
4. Start the DVC client plugin on the host: `.\scripts\install-client.ps1`
5. No MCP server restart needed if only the worker/server changed.
