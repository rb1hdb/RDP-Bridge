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

Long-running tasks return a `task_id`. Poll with `rdp_task_status("<task_id>")` or
cancel with `rdp_cancel("<task_id>")`.

---

## File size limits

The default maximum file size for upload and download is **10 MB**. For larger files,
increase `max_file_size_bytes` in `worker-config.json` (also note the protocol cap:
`MaxMessageBytes` = 16 MB in `ProtocolConstants.cs`).
