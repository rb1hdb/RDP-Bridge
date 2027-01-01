# Changelog

All notable changes to RDP-Bridge are documented in this file.

## [Unreleased]

> Security hardening (v1.3.0) is planned but not scheduled — see [ROADMAP.md](ROADMAP.md).

---

## [1.2.0] — 2027-01-01

Migration to .NET 10 LTS: the self-contained binaries embed a runtime that receives Microsoft's
security fixes again.

### Changed

- All first-party projects and the Simple/dotnet samples retarget `net8.0` → `net10.0`;
  `global.json` pins SDK 10.0.x and the workflows request it. 39/39 tests green on net10.0,
  analyzers and warnings-as-errors unchanged and clean, and the end-to-end battery verified on
  the real VM. Docs now require the .NET 10 SDK to build from source.

---

## [1.1.0] — 2027-01-01

Asynchronous execution: long commands no longer block the bridge and `rdp_cancel` cancels
for real. Static analysis is on and enforced on every build.

### Added

- **Asynchronous execution (the v1.1.0 goal).** `rdp_execute` no longer blocks the bridge.
  Commands that finish within `execute_grace_seconds` (new config, default 5 s) return the
  full result as before; longer ones answer `queued` + `task_id` immediately, every other
  `rdp_*` call keeps working while they run, `rdp_cancel` interrupts running tasks for real,
  and `rdp_task_status` returns the complete record (`exit_code`, `stdout`, `stderr`,
  `duration_ms`) once the task ends. Exactly one response is delivered per request, so the
  pipe protocol is unchanged. The long-job `Start-Process` workaround is no longer needed.
- Static analysis is on and enforced: .NET analyzers with warnings-as-errors on all
  first-party projects (new `Directory.Build.props`; the vendored samples keep their own
  build), and a CodeQL workflow scans the C# code on every push and weekly, with results in
  the repository's Security tab. The strict build surfaced one finding, fixed
  (`FragmentPayload` is now sealed). The MCP tool-schema parameter names (`task_id`,
  `timeout_seconds`, ...) are exempt from the naming rule where they are the wire contract.

---

## [1.0.1] — 2026-12-31

Security fix release: the path-validation boundary is fail-closed and junction-aware, with
adversarial tests proving the two escapes it closes.

### Fixed

- **`PathValidator` is now fail-closed and junction-aware.** The component that keeps execution
  and file reads inside the allowed directories silently fell back to the lexical path whenever
  the physical target could not be opened — and directories could never be opened with a plain
  file handle at all. New adversarial tests proved two escapes: a directory junction inside an
  upload root redirected writes outside the root, and a junction whose target denied access was
  validated from its lexical path. Resolution now fails closed (any failure except "not found"
  is rejected with `path_denied`) and directories are opened with `FILE_FLAG_BACKUP_SEMANTICS`
  so junctions resolve to their real targets. 16 adversarial tests lock the boundary; the two
  escapes fail on the previous build and pass on this one.
- `scripts/install-worker.ps1` and `scripts/uninstall-worker.ps1` only stop a server that runs
  from their own install directory. Previously any running server was killed by process name,
  so uninstalling a scratch copy took the real one down.
- All scripts are ASCII-only. PowerShell 5.1 reads BOM-less files with the system ANSI code
  page, and an em dash inside a string decoded into a quote on machines that do not use UTF-8:
  `install-worker.ps1` parsed without errors and then did nothing after the session check. CI
  now rejects non-ASCII characters in `scripts/`.

### Documentation

- All five guides (`docs/`) are translated into Portuguese (`docs/pt/`) and Spanish (`docs/es/`),
  with a language switcher at the top of every guide; the READMEs link the guides in their own
  language.
- SmartScreen note for the unsigned executables, "only the zip goes to the VM", the .NET 8
  end-of-support note and its roadmap item, and build and release badges in the READMEs. The
  release carries a `SHA256SUMS.txt` with the digests of the three binaries.
- `docs/usage.md`: the non-zero-exit example uses `findstr`, which ships with Windows.
- READMEs carry a status label (functional lab tool, in development) and state the tested
  environments; the ROADMAP gains a technical-debt section (untested security boundary,
  analysis discipline, asynchronous execution).

---

## [1.0.0] — 2026-12-31

First stable release: pre-built binaries on GitHub Releases, a single security policy, and
documentation aligned across the three languages.

### Added

- GitHub Releases with pre-built, self-contained binaries — `rdp-bridge-vm.zip` (VM server),
  `rdp-simple-plugin-client-csharp.exe` (host plugin) and `rdp-bridge-mcp.exe` (host MCP
  server) — so installing needs no .NET SDK. Release notes are taken from this file and the
  binaries carry the tag version.
- `config/worker-config.local.json`: `scripts/build.ps1` stages a local worker config to
  `vm-share/server-trim/worker-config.json`. The file is gitignored; `config/worker.example.json`
  is the template. Without a config only `C:\Windows\System32` is allowed.
- `tests/rdp-bridge-tests` (xUnit): locks the execute status contract with real processes,
  the MCP response formatting and envelope framing. Run with `dotnet test tests/rdp-bridge-tests`.
- `global.json` pins the .NET 8 SDK for reproducible local builds and CI.
- Setup screenshots in the READMEs and in the installation, configuration and usage guides.

### Changed

- **`rdp_execute` status reports what the Worker could do, not the exit code.** A process
  that runs to termination is `completed` whatever its `exit_code`; timeouts and
  cancellations have their own statuses (`timed_out`, `cancelled`) instead of sharing
  `failed`. The record now carries its own `status`. Consumers that treated `completed` as
  "success" must check `exit_code` (see `docs/usage.md`). Requires redeploying both the VM
  server and the host MCP server; mixed versions are lossless in either deploy order.
- `src/rdp-bridge-mcp/RdpBridgeTools.cs`: `FormatResponse` only collapses `error` to
  `error_code`/`error_message`; every other status returns the record as is. Previously any
  `failed` status dropped the whole record, so a non-zero exit returned
  `{status: failed, error_code: null, error_message: null}` with no exit code or output.
  The `rdp_execute` and `rdp_task_status` descriptions now state that `completed` does not
  mean success.
- PowerShell requirement is 5.1+ (built into Windows 11): `*.ps1` files are checked out with
  CRLF line endings (`.gitattributes`) so they parse on PowerShell 5.
- MCP tool descriptions and the worker scripts no longer carry project-specific paths.
  `install-worker.ps1`, `uninstall-worker.ps1` and `restart.ps1` default to `C:\RDP-Bridge`,
  and `uninstall-worker.ps1` takes the same `-WorkspaceDir`/`-ToolsDir` parameters as the
  installer instead of deleting hard-coded directories.
- `rdp-bridge-vm.zip` ships `worker-config.example.json` instead of a ready-made
  `worker-config.json`, so unpacking over an existing install never replaces the operator's
  configuration.
- CI builds on every push to `main` and `release/**`, runs the tests and publishes all three
  binaries; the release workflow tests before publishing and no longer hides build errors.

### Removed

- `config/host.example.json` (unused).

### Documentation

- Security policy: RDP-Bridge is provided as is, accepts no vulnerability reports and offers
  no SLA. Known limitations are documented; hardening is planned for v1.0.1, not scheduled.
- READMEs in English, Portuguese and Spanish are back in sync: pre-built binary path
  (`install-client.ps1 -ClientExe`), absolute path for the MCP registration, and accurate
  .NET requirements (only needed to build from source; the VM needs nothing).
- `docs/configuration.md`: the Worker runs in the same process as the DVC Server, and the
  expected outputs match the real program output. `docs/troubleshooting.md`: fixed a stale
  cross-reference.
- `rdp_execute` is documented as what it is — synchronous, one request at a time on the VM
  server — in the tool descriptions, the READMEs and `docs/usage.md`; `rdp_cancel` is described
  as a request that cannot interrupt a running task. `docs/troubleshooting.md` gains the matching
  entry for "every call but `rdp_status` times out".
- Third-party notice records the upstream commit of `microsoft/rdp-dvc-plugin-samples` and
  the files changed locally.

---

## [0.6.2] — 2026-12-17

**Script UX and documentation polish**.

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

**Restart script and documentation fixes**.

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
