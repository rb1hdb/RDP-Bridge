# Roadmap

## v1.1.0 — Asynchronous execution (planned, not scheduled)

**Status:** Planned — not scheduled

The highest-value item: today the VM server answers one request at a time and `rdp_execute`
only returns when the process ends, so a long command blocks every other call and
`rdp_cancel` cannot interrupt what is running. The primary use case - running tools that
take minutes - is exactly the case that breaks.

### Design

- The read loop stops blocking on execution: `execute` requests start in the background and
  return immediately.
- Hybrid contract, to keep fast commands backward compatible: a process that ends within a
  short grace period (configurable, default ~5 s) returns the final result as today; one
  that is still running when the grace expires returns `status: queued` + `task_id`, and the
  client polls.
- `rdp_task_status` returns the full record when the task is finished (`exit_code`, `stdout`,
  `stderr`, `duration_ms`), not just the state.
- `rdp_cancel` kills a running task for real: the worker is no longer blocked, so the
  cancellation token reaches the process.
- Responses of deferred tasks are queued and flushed between channel reads (the WTS API does
  not support concurrent read and write - the read loop already polls with a timeout, so it
  has natural flush points).
- Config gains the grace period (`execute_grace_seconds`); the file-handle mode stays
  synchronous (it is not the default).

### Acceptance criteria

- [ ] A command that runs longer than the grace period returns `queued` + `task_id` within
      seconds, and every other `rdp_*` call keeps working while it runs.
- [ ] `rdp_task_status` returns the full result once the task finished.
- [ ] `rdp_cancel` interrupts a running task (`state: cancelled`).
- [ ] Fast commands (under the grace period) behave exactly as in v1.0.1.
- [ ] End-to-end battery green on the real VM before the release commit.

---

## v1.2.0 — .NET 10 LTS (planned, not scheduled)

**Status:** Planned — not scheduled

- .NET 8 reached the end of Microsoft's support in November 2026. The self-contained binaries
  embed that runtime and no longer receive runtime security fixes.
- Retarget the projects and `global.json`, rerun the end-to-end checks, publish a new release.

---

## v1.3.0 — Security hardening (planned, not scheduled)

**Status:** Planned — not scheduled

Security hardening to reduce the attack surface of the RDP-Bridge Worker and IPC pipe.

### Dedicated service account (VM)

- Create a local `rdpbridge-worker` account on the VM with least privilege (no admin, no interactive login).
- Grant read/execute on tool directories; read/write on upload workspace only.
- Configure the Worker to run as `rdpbridge-worker` (Windows scheduled task with `RunAs` or Windows Service with `LogOnAsService`).
- `rdp_execute whoami.exe` must return `rdpbridge-worker`, not the interactive RDP user.
- Update `install-worker.ps1` and `uninstall-worker.ps1` to create, configure, and remove the account.

### Named Pipe ACL (host)

- Add explicit `PipeSecurity` to `NamedPipeServerStream` in the DVC Client Plugin, restricting access to the SID of the MCP Server process.
- Reject connections from other local processes.
- Update `install-client.ps1` to verify and document the applied ACL.
- A first attempt at an explicit `PipeSecurity` on the pipe stream broke the DVC channel
  (`E_FAIL` in the client plugin) and was reverted. This item needs a different approach
  before it is retried.

### Security review

- Confirm logs do not capture stdout/stderr by default (configurable).
- Confirm process arguments use `ArgumentList`, not command-line concatenation.
- Confirm path canonicalization covers junctions and symbolic links.
- Confirm SHA-256 is verified before renaming uploaded temporary files.
- Confirm no success response is returned without actual confirmation.

### Security documentation (`docs/security.md`)

- Threat model: what RDP-Bridge protects and against what.
- Identity and privileges: service account, filesystem permissions.
- IPC: Named Pipe, ACL, protection against unauthorized local clients.
- Protocol: request correlation, envelope validation.
- Transfers: hash verification, authorized destinations, size limits.
- Logs: what is recorded, what is omitted, retention policy.
- Known limitations and residual risks.

### Acceptance criteria

- [ ] `rdp_execute whoami.exe` returns `rdpbridge-worker`.
- [ ] Named Pipe rejects a connection from a local process with a different identity.
- [ ] Worker logs do not contain stdout/stderr by default.
- [ ] Install scripts create and configure the service account without manual steps.
- [ ] `docs/security.md` covers threat model and design decisions.
- [ ] Final security review has no open critical findings.

---

## Out of scope (v1)

The following are explicitly out of scope and will not be addressed in v1:

- Automatic creation or control of RDP sessions.
- Multi-user concurrent access on the Named Pipe.
- Active Directory or Group Policy integration.
- Generic TCP tunneling over RDP.
- Running commands without logging.
- Automating GUI-only applications.
- Supporting multiple VMs simultaneously.
- Persistent interactive shell.
