# Roadmap

## v1.0.2 — Security hardening (planned, not scheduled)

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

## Technical debt (tracked, not scheduled)

Priority after the hardening above.

1. **Asynchronous execution.** The VM server answers one request at a time and `rdp_execute`
   only returns when the process ends, so a long command blocks every other call and
   `rdp_cancel` cannot interrupt what is running. Respond `queued` + `task_id` immediately and
   let clients poll `rdp_task_status`.

Static analysis discipline was on this list and is now done: analyzers run with
warnings-as-errors on every build and CodeQL scans the C# code on every push and weekly.

---

## Not scheduled

### .NET 10 LTS (v1.0.3)

- .NET 8 reached the end of Microsoft's support in November 2026. The self-contained binaries
  embed that runtime and no longer receive runtime security fixes.
- Retarget the projects and `global.json`, rerun the end-to-end checks, publish a new release.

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
