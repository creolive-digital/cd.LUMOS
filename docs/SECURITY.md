# Security requirements
- Private repository; never commit API keys, tokens or passwords. Use development secret store and secure production secret injection; redact logs.
- Separate owner/device identities; verify authorization per task and result; TLS for remote transport. Do not expose PC ports. Use VPN/private access where practical.
- Run as standard Windows user; use explicit allowed paths and tools. Avoid credential folders, browser passwords, work production data and unrelated repositories.
- Treat model output, webpages and files as untrusted input. Validate arguments, expiry, IDs, paths and policy independently of model instructions.
- Require explicit owner approval tied to exact operation for deletion, external sending, Git push, deployment, purchases or sensitive disclosures. Deny unsupported actions.
- Bound process runtime, output and permissions; retain audit trail without secrets. Provide emergency stop and device revocation. Test auth bypass, path traversal, replay, duplicate delivery and prompt injection before remote release.
