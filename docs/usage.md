<div align="right">
  <a href="usage.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="pt/usage.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="es/usage.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Usage Guide

## Uploading files to the VM

### Upload to an allowed upload directory (simple)

If the destination is listed in `allowed_upload_directories` in `worker-config.json`:

```
rdp_upload("<local-path>", "<remote-upload-dir>", "<filename>")
```

### Upload to a tools directory (two-step)

`allowed_directories` (tool execution) and `allowed_upload_directories` (uploads) are
separate by design — this prevents uploads from silently replacing trusted executables.
To deploy a new tool binary into an execution directory, upload it to the workspace first,
then move it with `rdp_execute`:

```
rdp_upload("<local-path>/<tool.exe>", "<upload-dir>")

rdp_execute("powershell", ["-NonInteractive", "-Command",
  "Move-Item '<upload-dir>\\<tool.exe>' '<tools-dir>\\' -Force"])
```

Replace `<upload-dir>` and `<tools-dir>` with the paths configured in `worker-config.json`.

---

## Downloading files from the VM

```
rdp_download("<remote-path>", "<local-dir>", "<filename>")
```

The source path must be under `allowed_directories` or `allowed_upload_directories`.

---

## Updating worker-config.json

To add a directory, change a timeout, or adjust size limits without rebuilding:

1. Edit `worker-config.json` locally (use `config/worker.example.json` as reference).
2. Upload it to the workspace:
   ```
   rdp_upload("worker-config.json", "<upload-dir>", "worker-config.json")
   ```
3. Move it next to the server exe:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Copy-Item '<upload-dir>\\worker-config.json' '<server-dir>\\worker-config.json' -Force"])
   ```
4. Restart the server:
   ```
   rdp_execute("powershell", ["-NonInteractive", "-Command",
     "Stop-Process -Name rdp-simple-plugin-server-csharp -Force -ErrorAction SilentlyContinue; Start-Sleep 1; Start-Process '<server-dir>\\rdp-simple-plugin-server-csharp.exe' -NoNewWindow"])
   ```
5. Verify: `rdp_status()` → `{ "channel_open": true }`

---

## Listing available tools

```
rdp_inventory()
```

Returns all executables found in `allowed_directories` up to `scan_depth` levels deep.

---

## Running a tool

```
rdp_execute("<executable-name-or-path>", ["arg1", "arg2"])
```

- Pass the bare executable name (e.g. `"python"`) if it is in `allowed_directories`; the
  worker resolves it against each allowed directory in order.
- Pass a full path for executables outside the search path.
- Use `timeout_seconds` to override the default timeout for long-running tools.

`rdp_execute` accepts the command and answers fast. Commands that finish within
`execute_grace_seconds` (default 5 s) return their full result directly, exactly as before;
longer ones return `{ "status": "queued", "task_id": "..." }` immediately — the command keeps
running on the VM and every other `rdp_*` call keeps working meanwhile. Poll
`rdp_task_status(task_id)` until it returns the full record (`exit_code`, `stdout`, `stderr`,
`duration_ms`); `rdp_cancel(task_id)` interrupts a running task, and tasks that already
finished answer `cancelled: false`. Long jobs no longer need the detached `Start-Process`
workaround — note the `task_id` and poll when you need the result.

The response of a finished command carries the `task_id` of the execution; `rdp_task_status`
returns the complete record (kept for 30 minutes, cleared when the VM server restarts).

### Reading the result

`rdp_execute` returns `status` plus `exit_code`, `stdout`, `stderr` and `duration_ms`.
The status tells what the bridge could do — it never derives from the exit code:

| `status` | Meaning | `exit_code` |
|---|---|---|
| `completed` | The process ran to termination on its own | The program's own exit code, zero or not |
| `timed_out` | The worker killed it at the deadline | -1 |
| `cancelled` | The worker killed it on `rdp_cancel` | -1 |
| `queued` | Still running — `task_id` came back instead of a result; poll `rdp_task_status` | — |
| `error` | Nothing ran (validation or launch failure) | — see `error_code` |

`completed` does **not** mean the command succeeded. Judge the result with `exit_code` and
`stderr`: for most tools success is `completed` with `exit_code: 0`, but some tools use
non-zero codes as ordinary results (`robocopy`, `findstr`). The tool description says so,
which is how MCP clients are told on every call.

### What the VM server logs

The server window on the VM logs every request it handles: the command line that was
launched, the exit code, how long it took and whether it timed out. It is the first place to
look when a call does not return what you expect — the `exec=` line shows what actually ran,
and the `done` line shows `exit=` and `timedOut=`. A queued task shows as
`op=execute req=... queued (still running)` until its `done` line arrives.

![DVC server log on the VM: each request with its command line, exit code, duration and timedOut flag — including a non-zero exit reported as a normal completion and a ping killed at the deadline](images/vm-server-execution-log.png)

In the capture, `exit=3` is logged as an ordinary completion (`timedOut=False`), and the
`ping` killed at its deadline is logged as `exit=-1 timedOut=True`.

---

## File size limits

The default maximum file size for upload and download is **10 MB**. For larger files,
increase `max_file_size_bytes` in `worker-config.json` (also note the protocol cap:
`MaxMessageBytes` = 16 MB in `ProtocolConstants.cs`).
