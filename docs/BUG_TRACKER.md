# Bug tracker

## BUG-001 — Project IDs configured in API-key references (resolved)

- Reported/resolved by owner on 2026-12-21, before the successful 09:50 verification.
- Symptom: initial live smoke returned InvalidRequest for all three providers. Independent model-catalog diagnostics returned HTTP 400, INVALID_ARGUMENT and Google ErrorInfo reason API_KEY_INVALID.
- Root cause: Google Cloud Project IDs had been configured instead of actual API keys in the three referenced variables. No values are recorded here.
- Resolution: owner corrected credentials outside tracked files. All three independent generation probes then succeeded: 18 input, 5 output, 23 total tokens; zero thought/cached tokens. No source change was needed to resolve the credential incident.
- Diagnostic follow-up implemented/verified in Task02.02: typed google.rpc.ErrorInfo/API_KEY_INVALID maps to AuthenticationFailed without raw messages/metadata/keys. Seven InvalidApiKeyReasonIsClassifiedSafely cases pass, including malformed/unrelated metadata and restriction precedence. Ordinary INVALID_ARGUMENT remains InvalidRequest. The incident itself required no source fix; this is subsequent diagnostic hardening.
- Prevention: reference names identify where to resolve a secret; a project ID is not an API key. Operator checks credential type/restrictions without displaying it; no automatic regeneration or alternate-project routing.
