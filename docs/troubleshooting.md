<div align="right">
  <a href="troubleshooting.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="pt/troubleshooting.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="es/troubleshooting.md">🇪🇸 Español</a>
</div>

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

**Cause:** The MCP server could not be started when the session began — for example, the session
started while `build.ps1` was rebuilding it. The tool list is fixed at session start and does not
recover within that session.

**Fix:** Restart Claude Code to start a new session. (A server that was killed mid-session is a
different case: whether it comes back on the next tool call depends on the MCP client. If the
`rdp_*` tools stay unavailable, restart the client.)

---

## `pipe_unavailable` error from any MCP tool

**Cause:** The Named Pipe `\\.\pipe\RDPBridge` is not open — the DVC client plugin is not
running.

**Fix:** Start the DVC client plugin executable on the host (see [Installation guide](installation.md), step 2).

---

## `rdp_task_status` returns `not_found` for a task_id that existed

**Cause:** Task records are kept for 30 minutes and live in the VM server's memory — restarting
the server (or the VM) clears them, and `queued` task ids from before the restart are gone.

**Fix:** Re-run the command. If it happened without a restart, the task ran more than 30 minutes
ago (records expire).

---

## `rdp_status` works but every other call times out (builds before v1.1.0)

**Cause:** On builds before v1.1.0 the VM server handled one request at a time and `rdp_execute`
blocked until the process ended — a long command froze every other call until it finished or hit
its `timeout_seconds`.

**Fix:** Update the VM server to v1.1.0 or later: commands longer than the grace period return
`queued` + `task_id` immediately and every other call keeps working. To stop a stuck command on
an old build, restart the server inside the RDP session.

---

## `rdp_execute` returns `completed` with a non-zero `exit_code`

**Cause:** Nothing is wrong with the bridge. `completed` means the process ran to
termination; the exit code is the program's own result (missing arguments, invalid
credentials, ...).

**Fix:** Read `stderr` (and `stdout`). For most tools success is `completed` with
`exit_code: 0`. See [usage.md](usage.md), "Reading the result".

---

## `rdp_execute` returns `{"status":"failed","error_code":null,"error_message":null}`

**Cause:** The MCP server and the Worker are both on the old build, which turned a non-zero
exit code into `failed` and then dropped the exit code and the output.

**Fix:** Rebuild the host (`.\scripts\build.ps1`) and redeploy the VM server. Until then,
end the command with `; exit 0` and print `$LASTEXITCODE` to see the real result.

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
    dotnet run --project "C:\path\to\rdp-bridge\src\rdp-bridge-mcp" --no-build -c Release \
    -s user
```

Then restart Claude Code.
