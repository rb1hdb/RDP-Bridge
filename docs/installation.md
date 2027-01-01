<div align="right">
  <a href="installation.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="pt/installation.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="es/installation.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Installation Guide

## Prerequisites

### Host (Windows 11)
- Windows 11 x64
- PowerShell 5.1+ (built into Windows 11 — no extra install needed)
- To build from source: .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`). The pre-built
  binaries on the [Releases](https://github.com/rb1hdb/rdp-bridge/releases/latest) page need no .NET.
- `mstsc.exe` (built into Windows — no extra install needed)
- An MCP client (Claude Code or any other)

### VM (Windows Server)
- Windows Server with RDP enabled and reachable from the host
- Nothing to install: the server ships as a self-contained single-file executable

---

## 1 — Get the binaries

**From the Release (no SDK needed).** Download `rdp-bridge-vm.zip` (VM server),
`rdp-simple-plugin-client-csharp.exe` (host plugin) and `rdp-bridge-mcp.exe` (host MCP server)
from the [latest Release](https://github.com/rb1hdb/rdp-bridge/releases/latest). The steps below
say where each one goes. The executables are not code-signed: Windows SmartScreen may warn the
first time one is run from a downloaded copy — choose **More info → Run anyway**.

**From source**, on the host:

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

### Worker config (recommended)

The build script automatically stages your local config to `vm-share/server-trim/worker-config.json`
if `config/worker-config.local.json` exists. **This step is strongly recommended** — without
it the worker only allows `C:\Windows\System32`, so `rdp_inventory` returns hundreds of
system binaries and your own tools are unreachable.

```powershell
Copy-Item config\worker.example.json config\worker-config.local.json
# Edit config\worker-config.local.json: replace C:\YourTools with your actual tool paths
.\scripts\build.ps1   # stages it to vm-share\server-trim\worker-config.json
```

The server loads `worker-config.json` from its own directory on startup; if the file is absent
it falls back to built-in defaults (only `C:\Windows\System32` is accessible).

---

## 2 — Install the DVC client plugin (host)

```powershell
# Source build
.\scripts\install-client.ps1

# Release binary
.\scripts\install-client.ps1 -ClientExe "<download-dir>\rdp-simple-plugin-client-csharp.exe"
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

When started in a visible window, the plugin reports what it is doing — listener created,
channel connected, Named Pipe server started:

![DVC client plugin on the host: listener created, channel connected, Named Pipe server started](images/host-client-plugin.png)

---

## 3 — Connect mstsc.exe to the VM (host)

Open `mstsc.exe` and connect to the VM. This loads the DVC client plugin automatically
into the RDP session via COM — the plugin does not need to be restarted separately.

---

## 4 — Deploy server to the VM

Only the server goes to the VM; the client plugin and the MCP server stay on the host.

- **Source build:** copy the entire `vm-share/server-trim/` directory to the VM — it contains
  the server exe and your `worker-config.json` (if you set one up).
- **Release:** extract `rdp-bridge-vm.zip` into the VM install directory (e.g. `C:\RDP-Bridge\`).
  The archive ships `worker-config.example.json`: rename it to `worker-config.json` and edit
  the paths. **Upgrading?** Copy only the new server exe and keep your existing
  `worker-config.json` — the one in the archive is an example.

The easiest way to copy is via the RDP Explorer window or RDP clipboard.

Inside the RDP session on the VM, start the server:

```powershell
Start-Process C:\RDP-Bridge\rdp-simple-plugin-server-csharp.exe
```

Add `-NoNewWindow` to keep the output in the current window instead of opening a new one.
You can also double-click the exe in Explorer inside the RDP session.

The server **must run inside the RDP session** — it uses `WTSVirtualChannelOpenEx` which
requires a session context.

Expected output:

```
RDP DVC Simple Plugin Server (C#)
This application must run inside an RDP session.

Using WTS API mode (default)
[SimpleServer] Starting SimpleServer (PID=XXXX)
[SimpleServer] Mode: WTS API
[SimpleServer] Opening channel 'dvc::sample::simpleplugin'...
[SimpleServer] Channel opened successfully
[SimpleServer] Entering WTS API mode (Ctrl+C to exit)...
```

![DVC server running inside the RDP session on the VM, ending with "Channel opened successfully"](images/vm-server-channel-open.png)

If instead you see `Opening channel...` with no further output, `mstsc.exe` is not yet
connected — reconnect and try again.

---

## 5 — Register MCP server

**Claude Code — source build:**

```bash
claude mcp add rdp-bridge \
    dotnet run --project "C:\path\to\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Use the absolute path of your clone: the server is launched from whatever directory the
MCP client starts in, so a relative `--project` path would not resolve.

**Claude Code — Release binary (no SDK needed):**

```bash
claude mcp add rdp-bridge "C:\path\to\rdp-bridge-mcp.exe" -s user
```

The `-s user` flag registers the server globally for your user account.

**Other MCP clients** — configure with:

```json
{
  "command": "dotnet",
  "args": ["run", "--project", "C:\\path\\to\\rdp-bridge\\src\\rdp-bridge-mcp", "--no-build", "-c", "Release"]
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

1. Get the new binaries: `.\scripts\build.ps1` or download the new Release.
2. Kill the DVC client plugin on the host.
3. Copy the new server exe to the VM and restart it inside the RDP session. Keep your
   existing `worker-config.json` — the one shipped in `rdp-bridge-vm.zip` is an example.
4. Start the DVC client plugin on the host: `.\scripts\install-client.ps1` (or
   `.\scripts\install-client.ps1 -ClientExe "<download-dir>\rdp-simple-plugin-client-csharp.exe"`
   with the Release binary).
5. No MCP server restart needed if only the worker/server changed.
