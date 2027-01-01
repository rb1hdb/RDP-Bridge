# Security Policy

## No security support

RDP-Bridge is maintained for a specific use case and is provided **as is**. Vulnerability
reports are **not accepted**: there is no private reporting channel and no response SLA, and
security-related issues opened on GitHub are not triaged.

## Known limitations

RDP-Bridge documents what it does not protect against, so you can decide whether it fits
your environment. The main limitations of v1.0.0:

- The Worker on the VM runs as the interactive RDP user.
- The host Named Pipe (`\\.\pipe\RDPBridge`) has no ACL — any local process can connect.

The full threat model, implemented controls and residual risks are in
[`docs/security.md`](../docs/security.md). Security hardening is planned for v1.3.0 but not scheduled
(see [`ROADMAP.md`](../ROADMAP.md)).

## Forks

If you need stronger guarantees, fork the project and adapt it — the MIT license allows it.
Issues in [`microsoft/rdp-dvc-plugin-samples`](https://github.com/microsoft/rdp-dvc-plugin-samples)
belong upstream.
