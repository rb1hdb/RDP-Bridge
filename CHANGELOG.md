# Changelog

All notable changes to RDP-Bridge are documented in this file.

## [Unreleased] — v1.0.0

> Hardening (Sprint 7). See [ROADMAP.md](ROADMAP.md).

---

## [0.6.2] — 2026-12-17

**Script UX and documentation polish** (Sprint 6 appendix, continued).

- `scripts/build.ps1`: kill running MCP server before build (releases DLL lock); simplified
  Next steps to a single entry.
- `scripts/install-client.ps1`: start plugin with `-WindowStyle Hidden` (no terminal
  pollution); Next steps rewritten with explicit `[HOST]`/`[VM]` labels; mstsc connect
  added as explicit step; server start opens new window so the user sees channel output;
  `rdp_status()` removed from user-facing steps (MCP-internal); `restart.ps1` reference
  added for subsequent restarts.
- `scripts/restart.ps1`: start plugin with `-WindowStyle Hidden`; `[HOST]`/`[VM]` labels
  in ACTION REQUIRED prompt; pipe detection changed from `Test-Path` to
  `NamedPipeClientStream.Connect` (the only reliable method on Windows).
- `docs/installation.md`: installation steps reordered — install client plugin (step 2),
  connect mstsc (step 3), deploy server to VM (step 4); restart procedure now uses
  `restart.ps1` as primary method with manual steps in a collapsible section.
- `src/rdp-bridge-mcp/RdpBridgeTools.cs`: fixed CS8602 — `Status` is `string?`; use
  `(response.Status ?? string.Empty).ToLowerInvariant()`.
- `rdp-simple-plugin-client/Program.cs`: fixed IL3000 — replaced `Assembly.Location`
  (empty in single-file apps) with `Environment.ProcessPath`.

## [0.6.1] — 2026-12-17

**Restart script and documentation fixes** (Sprint 6 appendix).

- `scripts/restart.ps1`: single command to restart the DVC channel — kills the host client
  plugin, restarts it, prints the exact VM commands, and polls the Named Pipe until the
  channel is confirmed up (or times out with a clear error).
- `docs/installation.md`: updated restart procedure with explicit order and warning that
  the VM server must be started *after* mstsc loads the client plugin (starting before
  causes `WTSVirtualChannelOpenEx failed: 31`).
- `scripts/build.ps1`: fixed `-q` flag (was MSBuild question mode; correct form is `-v q`);
  fixed Next steps message (removed invalid `install-worker.ps1` reference for the VM).
- `config/worker.example.json`: removed `//` comments (invalid JSON).
- `README` / `docs`: removed "VM" assumption from taglines; authorized use disclaimer;
  `docs/security.md` threat model; `.github/SECURITY.md`; `.github/workflows/build.yml` CI.

## [0.6.0] — 2026-12-16

**Installation and configuration.**

- `WorkerConfig.LoadFromFile()`: worker reads `worker-config.json` from its own directory at startup; falls back to safe defaults if the file is absent.
- `config/worker.example.json`: reference configuration with generic paths.
- `docs/installation.md`: step-by-step installation guide for host and VM.
- `docs/troubleshooting.md`: common errors and recovery procedures.
- `README.md` / `README.pt.md` / `README.es.md`: trilingual documentation with badges and generic paths.
- `scripts/build.ps1`, `install-client.ps1`, `uninstall-client.ps1`, `install-worker.ps1`, `uninstall-worker.ps1`: reproducible build and install scripts.
- `LICENSE`, `LICENSES/rdp-dvc-plugin-samples.md`: licensing.

## [0.5.0] — 2026-12-15

**File transfer (upload / download).**

- `rdp_upload`: sends a local file to an allowed directory on the VM with SHA-256 integrity verification.
- `rdp_download`: retrieves a file from the VM to the host.
- `FileTransferHandler` on the Worker: chunked transfer, hash verification, path validation.
- Transfer size limit configurable via `max_file_size_bytes`.

## [0.4.0] — 2026-12-14

**MCP server and IPC.**

- `rdp_execute`, `rdp_inventory`, `rdp_task_status`, `rdp_cancel`, `rdp_status` exposed as MCP tools via `ModelContextProtocol` SDK.
- Named Pipe `\\.\pipe\RDPBridge` as IPC between MCP Server (host) and DVC Client Plugin (loaded by `mstsc.exe`).
- Async request/response correlation by `request_id`.
- `rdp_status`: reports whether the DVC channel is open.

## [0.3.0] — 2026-12-13

**Worker.**

- `ProcessExecutor`: launches processes using `ProcessStartInfo.ArgumentList` (no command-line concatenation).
- `PathValidator`: canonical path resolution with `Path.GetFullPath` + prefix check; resists directory-traversal and symlink attacks.
- `ToolInventory`: lists executables in `AllowedDirectories` up to `scan_depth`.
- `TaskManager`: tracks running tasks; supports async polling and cancellation.
- `WorkerConfig`: typed configuration with defaults.

## [0.2.0] — 2026-12-12

**Protocol and DVC integration.**

- `FrameCodec`: length-prefixed framing (4-byte little-endian header).
- Fragmentation and reassembly for messages larger than the DVC MTU.
- Versioned JSON envelope: `protocol_version`, `message_type`, `request_id`, `operation`, `created_at`, `payload`.
- DVC Client Plugin adapted from the Microsoft reference project; sends frames over the virtual channel.
- DVC Server adapted to receive frames and dispatch to the Worker.

## [0.1.0] — 2026-12-11

**Base DVC transport.**

- Validated end-to-end DVC communication using the [microsoft/rdp-dvc-plugin-samples](https://github.com/microsoft/rdp-dvc-plugin-samples) Simple .NET example without modifications.
- Confirmed: COM plugin registration, `mstsc.exe` loads the client plugin, messages flow host → VM and VM → host over an existing RDP session.
- No SSH, no extra TCP connection between host and VM.
