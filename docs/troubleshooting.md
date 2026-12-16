# RDP-Bridge — Troubleshooting

## `rdp_status` returns `channel_open: false`

**Cause:** The DVC channel is not established.

**Check:**
1. Is the DVC client plugin running on the host?
   ```powershell
   Get-Process rdp-simple-plugin-client-csharp -ErrorAction SilentlyContinue
   ```
2. Is the DVC server running inside the RDP session on the VM?
3. Is the `mstsc.exe` session active (not disconnected)?

**Fix:** Ensure the server is running in the VM session, then restart the client plugin on the host. If the session was disconnected and reconnected, do both.

---

## `WTSVirtualChannelOpenEx failed: 31` on the VM server

**Cause:** Error 31 (`ERROR_GEN_FAILURE`) — the DVC channel registration on the client side
(mstsc.exe / host) is not ready when the server tries to open it.

**Fix:** Disconnect and reconnect the `mstsc.exe` session. The client plugin must be running
**before** the server attempts to open the channel.

---

## MCP tools unavailable in Claude Code session

**Cause:** The MCP server failed to connect at session start (e.g., the process was killed
during a build). Tool availability is locked at session start and does not recover.

**Fix:** Restart Claude Code to start a new session.

---

## `pipe_unavailable` error from any MCP tool

**Cause:** The Named Pipe `\\.\pipe\RDPBridge` is not open — the DVC client plugin is not
running.

**Fix:** Start the DVC client plugin executable on the host (see [Installation guide](installation.md), step 3).

---

## `rdp_execute` returns `timed_out`

**Cause:** The tool ran longer than `timeout_seconds` (default 300s).

**Fix:**
- Pass a higher `timeout_seconds` (up to `max_timeout_seconds`, default 1800s).
- If the tool is expected to be long-running, increase `max_timeout_seconds` in `worker-config.json`.

---

## `path_denied` on `rdp_execute`

**Cause:** The executable path resolves outside `allowed_directories`.

**Fix:** Add the directory to `allowed_directories` in `worker-config.json` on the VM and restart the server.

---

## `path_denied` on `rdp_upload`

**Cause:** The destination directory is not in `allowed_upload_directories`.

**Fix:** Add the directory to `allowed_upload_directories` in `worker-config.json` on the VM and restart the server.

---

## `hash_mismatch` on `rdp_upload`

**Cause:** The file was corrupted in transit or the wrong SHA-256 was provided.

**Fix:** Retry the upload. If the error persists, check available disk space on the VM.

---

## `file_too_large` on `rdp_upload` or `rdp_download`

**Cause:** The file exceeds `max_file_size_bytes` (default 10 MB).

**Fix:** Increase `max_file_size_bytes` in `worker-config.json` on the VM (also note the
protocol cap: `MaxMessageBytes` = 16 MB in `ProtocolConstants.cs`).

---

## Stdout is truncated (`truncated: true`)

**Cause:** The tool output exceeded `max_output_bytes` (default 10 MB).

**Fix:**
- Increase `max_output_bytes` in `worker-config.json` and restart the server.
- Or redirect tool output to a file on the VM and use `rdp_download` to retrieve it.

---

## MCP server not appearing after `claude mcp add`

**Fix:**
```bash
claude mcp list          # verify the entry exists
claude mcp remove rdp-bridge
claude mcp add rdp-bridge \
    dotnet run --project src/rdp-bridge-mcp --no-build -c Release \
    -s user
```

Then restart Claude Code.
