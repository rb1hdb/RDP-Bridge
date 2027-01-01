<div align="right">
  <a href="security.md">🇺🇸 English</a> &nbsp;|&nbsp;
  <a href="pt/security.md">🇧🇷 Português</a> &nbsp;|&nbsp;
  <a href="es/security.md">🇪🇸 Español</a>
</div>

# RDP-Bridge — Security

## Threat model

RDP-Bridge assumes:

- The **host machine** (Windows 11) is trusted and controlled by the operator.
- The **VM** (Windows Server) is a testing or lab environment that the operator owns or has explicit authorization to access.
- The **RDP session** (`mstsc.exe`) was established legitimately by the operator.
- An attacker does not have an interactive session on the host machine.

The purpose of the security controls is to **limit blast radius**: even if the MCP layer is abused (e.g., by a malicious prompt or a compromised MCP client), the Worker on the VM should not allow access beyond its explicitly configured scope.

RDP-Bridge is **not** designed to defend against a fully compromised host.

---

## Identity and privileges

### Current state (v1.0.0)

The Worker runs as the interactive RDP user. This is an intentional limitation, documented below.

### Planned (v1.3.0 — not scheduled)

- A dedicated local account `rdpbridge-worker` will be created on the VM with least privilege (no admin, no interactive login rights).
- The Worker process will run under this account.
- `rdp_execute whoami.exe` must return `rdpbridge-worker`, not the RDP session user.

---

## IPC — Named Pipe (`\\.\pipe\RDPBridge`)

### Current state (v1.0.0)

The Named Pipe is created without explicit `PipeSecurity`. Any local process on the host can connect.

### Planned (v1.3.0 — not scheduled)

- Explicit `PipeSecurity` will restrict connections to the SID of the MCP Server process.
- Other local processes will be rejected.
- A first attempt at an explicit `PipeSecurity` broke the DVC channel (`E_FAIL` in the
  client plugin) and was reverted, so this item needs a different approach.

---

## Path validation

The Worker validates all paths before execution or file access:

- `Path.GetFullPath` resolves canonical paths, eliminating `..` traversal.
- The resolved path is checked against each entry in `allowed_directories` / `allowed_upload_directories` using a prefix comparison on the canonical form.
- `GetFinalPathNameByHandle` resolves symbolic links and junctions before the prefix check, preventing escape via reparse points.

A path that does not resolve to a prefix within the allowed list is rejected with an error; no fallback or partial match is accepted.

---

## Process execution

- All processes are launched via `ProcessStartInfo.ArgumentList` — arguments are passed as a list, never concatenated into a command line.
- `cmd.exe /c` is never used as a default wrapper.
- The working directory is set to `worker-config.json → working_directory`; it defaults to the first `allowed_directories` entry.

---

## File transfers

Upload flow:

1. The file name is checked for path separators (`/`, `\`) and traversal sequences before any disk write.
2. Bytes are written to a temporary file (`.tmp` suffix).
3. The SHA-256 digest of the received bytes is computed and compared against the digest sent by the host.
4. Only if the digests match is the temporary file renamed to the final destination atomically.
5. On mismatch the temporary file is deleted and an error is returned; no partial file remains.

Download flow:

1. The requested path is validated against `allowed_directories` and `allowed_upload_directories`.
2. The file is read and chunked; the SHA-256 of the full content is included in the final response frame.
3. The host verifies the digest after reassembly.

---

## Logging

- By default, `capture_stdout` and `capture_stderr` are `true`; output is returned to the MCP caller and not persisted to disk.
- No tokens, API keys, or secrets are logged by the Worker or the MCP Server.
- Disabling `capture_stdout` / `capture_stderr` in `worker-config.json` suppresses output from reaching the MCP caller.

---

## Protocol

- Every message carries a `protocol_version`, `message_type`, `request_id`, `operation`, and `created_at` field.
- Responses are correlated to requests via `request_id`; mismatched IDs are discarded.
- Fragmented messages are reassembled before dispatch; a frame with an unexpected fragment index is rejected.

---

## Known limitations and residual risks

| Risk | Severity | Mitigation / Status |
|---|---|---|
| Worker runs as interactive RDP user | High | Planned — dedicated account in v1.3.0 (not scheduled) |
| Named Pipe has no ACL | Medium | Planned — pipe ACL in v1.3.0 (not scheduled) |
| No rate limiting on `rdp_execute` | Low | Out of scope for v1 |
| No audit log of executed commands | Low | Stdout/stderr returned to caller; persistent audit log out of scope for v1 |

---

## Security support

RDP-Bridge provides no security support and accepts no vulnerability reports. See
[SECURITY.md](../.github/SECURITY.md) for the policy and the fork alternative.
