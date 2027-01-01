<div align="right">
  <a href="configuration.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="pt/configuration.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="es/configuration.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Configuration & Startup Reference

## How the components connect

RDP-Bridge has five components that must be started in a specific order. Understanding
their relationships explains why the order matters and what to do when something fails.

```
┌─────────────────────────────────────────────────────────────────────┐
│  HOST (Windows 11)                                                  │
│                                                                     │
│  Claude Code  ──stdio──▶  MCP Server  ──Named Pipe──▶  DVC Client   │
│                           (always on)   \\.\pipe\RDPBridge  Plugin  │
│                                                          │          │
│                                               RDP DVC Channel       │
└──────────────────────────────────────────────────│──────────────────┘
                                                   │  (mstsc.exe session)
┌──────────────────────────────────────────────────│──────────────────┐
│  VM (Windows Server)                             │                  │
│                                                  ▼                  │
│                   DVC Server + RDP-Bridge Worker                    │
│           (one process: executes tools, file transfers)             │
└─────────────────────────────────────────────────────────────────────┘
```

**MCP Server** runs on the host as a child process of Claude Code (stdio transport).
It connects to the Named Pipe on demand — no persistent connection needed.

**DVC Client Plugin** is a COM LocalServer registered in the host's registry. When
`mstsc.exe` connects to a session it activates the plugin via COM, which opens the
Dynamic Virtual Channel (`dvc::sample::simpleplugin`) and starts the Named Pipe server.

**DVC Server + Worker** run in a single process inside the RDP session on the VM. The Worker reads
`worker-config.json` from its own directory on startup and uses it for all path
validation and resource limits.

---

## Startup sequence (order is mandatory)

The DVC channel can only be opened when **both sides are ready at the same moment**.
Failing to follow this order produces Error 31 (`WTSVirtualChannelOpenEx failed: 31`).

```
Step 1 ── HOST ──  Register DVC Client Plugin (once, survives reboots)
Step 2 ── HOST ──  Connect mstsc.exe to the VM
              └──▶ mstsc activates the DVC Client Plugin via COM
                   Plugin opens the Named Pipe server on the host side
Step 3 ── VM ───  Start the DVC Server inside the RDP session
              └──▶ DVC channel is established
                   Worker begins accepting requests
Step 4 ── HOST ──  (MCP Server starts automatically when Claude Code loads it)
Step 5 ── VERIFY── rdp_status() → { "channel_open": true }
```

**Why Step 3 must come after Step 2:**
The DVC Server calls `WTSVirtualChannelOpenEx` to open the channel on the VM side.
This call succeeds only after the client side (mstsc + plugin) has already registered
the channel. If the server starts before the client is active, the call returns
Error 31 and the server exits. Reconnect mstsc to fix it.

**Step 1 only needs to happen once.** Registration survives reboots. After the first
install, the sequence is always Steps 2 → 3 → verify.

---

## Step 1 — Register the DVC Client Plugin (first install only)

The plugin is a COM LocalServer. mstsc.exe finds it via the registry and activates it
at connection time.

```powershell
# From the repository root on the host:
.\scripts\install-client.ps1
```

What it does:
1. Copies `vm-share\client-trim\rdp-simple-plugin-client-csharp.exe` to
   `%LOCALAPPDATA%\RDP-Bridge\`
2. Runs `rdp-simple-plugin-client-csharp.exe /register` — writes the COM LocalServer
   entry under `HKCU\SOFTWARE\Classes\CLSID\{d9b80669-c06a-4bd1-9cb1-3b7168c9e3a3}`
3. Adds a startup entry so the process relaunches automatically after a host reboot

To register machine-wide (all users, requires admin):
```powershell
.\scripts\install-client.ps1 -Machine
```

To uninstall:
```powershell
.\scripts\uninstall-client.ps1
```

---

## Step 2 — Connect mstsc.exe

Open a standard RDP session to the VM. No special flags needed beyond what your
`.rdp` file already has.

When mstsc connects it reads the registry, finds the plugin CLSID, and activates our
COM LocalServer. The plugin process opens `\\.\pipe\RDPBridge` and waits for the DVC
Server on the VM side. Started in a visible window, it reports each of these steps:

![DVC client plugin on the host: listener created, channel connected, Named Pipe server started](images/host-client-plugin.png)

**After a disconnect/reconnect** the plugin is re-activated automatically. No action
needed on the host side unless the plugin process was killed — in that case run
`.\scripts\install-client.ps1` again or start the exe manually.

---

## Step 3 — Start the DVC Server inside the RDP session

Inside the RDP session on the VM, run (from the install directory, e.g. `C:\RDP-Bridge`):

```
<server-dir>\rdp-simple-plugin-server-csharp.exe
```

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

If you see `WTSVirtualChannelOpenEx failed: 31`, the client plugin is not active —
go back to Step 2 (reconnect mstsc.exe) and try again.

The server **must run inside the RDP session**, not as a Windows Service or in Session 0.
To keep it running after you close the terminal, use a scheduled task triggered at
session logon:

```powershell
# Run inside the RDP session on the VM
schtasks /Create /TN "RDP-Bridge-Server" /TR "<server-dir>\rdp-simple-plugin-server-csharp.exe" /SC ONLOGON /RL HIGHEST /F
```

---

## worker-config.json — full reference

Place this file next to `rdp-simple-plugin-server-csharp.exe` on the VM.
The server loads it at startup; if the file is absent, built-in defaults apply.
The file supports `//` line comments.

See `config/worker.example.json` for a ready-to-edit template.

### `allowed_directories` (array of strings, required for tool execution)

Directories from which tools may be **executed** (`rdp_execute`) or **downloaded**
(`rdp_download`). Subdirectories are not automatically included — add them explicitly
if needed.

```json
"allowed_directories": [
  "C:\\MyTools\\bin",
  "C:\\Windows\\System32"
]
```

Path validation uses physical resolution (`GetFinalPathNameByHandle`) — symlinks and
junctions that escape these directories are rejected.

### `allowed_upload_directories` (array of strings, required for uploads)

Directories where the host may **upload** files (`rdp_upload`). These directories are
also accepted as sources for `rdp_download`. Keep this separate from
`allowed_directories` to prevent uploads from overwriting trusted executables.

```json
"allowed_upload_directories": [
  "C:\\MyTools\\workspace",
  "C:\\MyTools\\scripts"
]
```

### `working_directory` (string, default: first entry of `allowed_directories`)

Default working directory for tool execution. Can be overridden per call.

```json
"working_directory": "C:\\MyTools\\bin"
```

### `max_file_size_bytes` (integer, default: `10485760` — 10 MB)

Maximum size for a single upload or download. The protocol hard cap is 16 MB
(`MaxMessageBytes` in `ProtocolConstants.cs`) — do not exceed it.

```json
"max_file_size_bytes": 10485760
```

### `default_timeout_seconds` (integer, default: `300`)

Timeout applied to `rdp_execute` when the caller does not specify one.

### `max_timeout_seconds` (integer, default: `1800`)

Hard ceiling on the timeout a caller may request. Requests above this value are capped.

### `execute_grace_seconds` (integer, default: `5`)

How long `rdp_execute` waits for the process before answering `queued` + `task_id`. Commands
that finish within the grace return the full result directly; longer ones keep running and the
result comes from `rdp_task_status`. `0` queues every execute immediately.

### `capture_stdout` / `capture_stderr` (boolean, default: `true`)

Whether to collect stdout/stderr from tool executions. Set to `false` for tools that
produce very large output you do not need.

### `max_output_bytes` (integer, default: `10485760` — 10 MB)

Maximum combined stdout+stderr per task. Output beyond this limit is truncated
(`truncated: true` in the response).

### `scan_depth` (integer, default: `2`)

How many directory levels deep `rdp_inventory` scans inside each `allowed_directory`.

---

## Updating worker-config.json without rebuilding

1. Edit the config locally.
2. Upload it to an upload directory on the VM:
   ```
   rdp_upload("<local-path>\\worker-config.json", "<upload-dir>")
   ```
3. Copy it next to the server exe:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<upload-dir>\\worker-config.json' '<server-dir>\\worker-config.json' -Force"])
   ```
4. Restart the server inside the RDP session (the rdp_execute restart kills the channel
   before it can respond — do it manually or via a scheduled task).
5. Verify: `rdp_status()` → `{ "channel_open": true }`

---

## Reconnect / restart reference

| Situation | Action |
|---|---|
| mstsc disconnected and reconnected | Start the DVC Server in the VM session (Step 3) |
| DVC Server crashed | Start it again in the VM session |
| Client plugin killed on host | Run `.\scripts\install-client.ps1` or start the exe manually |
| `pipe_unavailable` from any tool | Client plugin not running — see above |
| `channel_open: false` from `rdp_status` | DVC Server not running in the VM session |
| Error 31 on the VM server | Client plugin not active — reconnect mstsc first |
| MCP tools missing in Claude Code | Restart Claude Code (tool list is fixed at session start) |
