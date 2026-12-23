# Security

The current application uses documented Windows APIs and explicit allowlisted setting adapters. It runs as the current user and requires no account, telemetry or background service by default. Recovery data is stored under the current user's local application data. The installer currently has no digital signature.

Do not publish sensitive machine identifiers, configuration backups, security details or personal information in public issues. Report ordinary functionality bugs through the repository's issue tracker. For a suspected vulnerability, use GitHub's private vulnerability reporting facility if enabled; if unavailable, request a private contact method through the repository owner without disclosing exploit details publicly.

## Implementation constraints

- Never execute imported scripts or arbitrary remote commands.
- Preserve Windows security, update, recovery, networking, authentication and accessibility mechanisms.
- Privileged operations, when needed, require a narrowly scoped separately audited helper and explicit confirmation.
- Treat backup/import files as untrusted input and validate setting identity, ranges, paths and schema.
- Verify writes and retain originals for restoration; display changes require a timed independent recovery path.
- Document supported dependencies and licenses. Do not claim signing until signing has actually been completed.
