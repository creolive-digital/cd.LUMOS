# Bug tracker

## Task02.04 validation notes and security gate

No new owner credential incident. Owner13:32 AI-tool success supersedes pending live checks. Open effective Codex isolation/auth/config/extensions/tree-containment gates are tracked in WORKSPACE_SECURITY; generation remains disabled and these are not marked resolved.

Actual development fixture issue: initial Windows-junction test cleanup hit UnauthorizedAccessException during recursive fixture removal (14/15 security cases passed). Explicit boundary-checked FSCTL unlink of the owned junction before fixture deletion fixed cleanup; all15 cases then passed and final expanded suite passes320. No outside/owner files or existing processes were removed. This was test fixture cleanup, not a change to credentials, OS permissions or sandbox configuration. Historical BUG-001/002 remain preserved.

## BUG-002 — Local Cloud authentication configuration missing (resolved)

Owner initially received `Cloud startup failed. Check local credentials and loopback port availability.` User-scope checks confirmed missing references LUMOS_OWNER_TOKEN, LUMOS_DEVICE_TOKENS, LUMOS_DEVICE_TOKEN and LUMOS_DEVICE_ID. The owner configured local authentication outside the repository and then completed the approximately10:55 live conversation verification successfully on2026-12-21. Resolved by local configuration; no source fix was required. Values were not supplied, inspected, regenerated or changed by the agent.

The temporary Verify-LocalConnectivity.ps1 script supplies ephemeral credentials to its own child processes only. It does not provision persistent User-scope owner/device settings for normal Cloud/Agent startup. Existing credentials must not be regenerated; follow the RUNBOOK presence-only checks and separate manual setup/startup instructions. The generic startup error remains intentionally sanitized.

## BUG-001 — Project IDs configured in API-key references (resolved)

- Reported/resolved by owner on 2026-12-21, before the successful 09:50 verification.
- Symptom: initial live smoke returned InvalidRequest for all three providers. Independent model-catalog diagnostics returned HTTP 400, INVALID_ARGUMENT and Google ErrorInfo reason API_KEY_INVALID.
- Root cause: Google Cloud Project IDs had been configured instead of actual API keys in the three referenced variables. No values are recorded here.
- Resolution: owner corrected credentials outside tracked files. All three independent generation probes then succeeded: 18 input, 5 output, 23 total tokens; zero thought/cached tokens. No source change was needed to resolve the credential incident.
- Diagnostic follow-up implemented/verified in Task02.02: typed google.rpc.ErrorInfo/API_KEY_INVALID maps to AuthenticationFailed without raw messages/metadata/keys. Seven InvalidApiKeyReasonIsClassifiedSafely cases pass, including malformed/unrelated metadata and restriction precedence. Ordinary INVALID_ARGUMENT remains InvalidRequest. The incident itself required no source fix; this is subsequent diagnostic hardening.
- Prevention: reference names identify where to resolve a secret; a project ID is not an API key. Operator checks credential type/restrictions without displaying it; no automatic regeneration or alternate-project routing.
