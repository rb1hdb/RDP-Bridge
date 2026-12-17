# Security Policy

## Supported versions

| Version | Supported |
|---|---|
| 0.6.x (latest) | ✅ |
| < 0.6 | ❌ |

## Reporting a vulnerability

If you discover a security vulnerability in RDP-Bridge, please **do not open a public issue**.

Report it privately by opening a [GitHub Security Advisory](../../security/advisories/new)
or by emailing the maintainer (see the GitHub profile for contact details).

Please include:

- A description of the vulnerability and its potential impact.
- Steps to reproduce or a proof-of-concept.
- The affected version(s).

You can expect an acknowledgement within **5 business days** and a resolution timeline
within **30 days**, depending on severity.

## Scope

The following are **in scope**:

- Path traversal or escape from `allowed_directories` / `allowed_upload_directories`.
- Unauthorized execution of commands through the Named Pipe (`\\.\pipe\RDPBridge`).
- Protocol-level issues (request forgery, replay attacks, envelope bypass).
- SHA-256 verification bypass during file transfers.
- Information disclosure through logs or error messages.

The following are **out of scope**:

- Vulnerabilities requiring physical access to the host or VM.
- Misconfiguration of `worker-config.json` by the operator (e.g., adding `C:\` as an allowed directory).
- Vulnerabilities in `mstsc.exe` or the Windows RDP stack itself.
- Issues in `microsoft/rdp-dvc-plugin-samples` — report those upstream.

## Security design

See [`docs/security.md`](../docs/security.md) for the threat model, implemented controls,
and known limitations.
