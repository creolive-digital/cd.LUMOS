# Bug tracker

## Task03.01 implementation verification and maintenance findings

### BUG-003 — SDK template dependency advisory (Mobile resolved; shared-runtime follow-up OPEN)

The installed10.0.404 Blazor template selected Microsoft packages10.0.15, pulling Microsoft.Extensions.Validation10.0.15. Actual restore/build emitted NU1903 for CVE-2026-136568/GHSA-rqwp-67g9-2w53 (initial build1 warning,0 errors). Reviewed official Microsoft advisory and changed only the new Mobile direct WebAssembly/DevServer references to10.0.16; restored Validation10.0.16 and build returned0 warnings/errors without audit suppression. This was an implementation dependency finding, not an owner credential incident.

The advisory also covers ASP.NET Core shared runtimes<10.0.16. Local --list-runtimes still reports newest installed10.0.15. Owner runtime patch/restart maintenance is OPEN and is not resolved by browser NuGet packages. No SDK/runtime installation/update or existing owner process restart was performed. Existing loopback/Owner auth reduces exposure, not a patch-compliance guarantee. A separate reviewed maintenance task is recommended.

### BUG-004 — external linked logo empty in development (resolved)

Initial csproj external Content link published the approved logo correctly but development static-web-asset mapping returned an empty200 response/naturalWidth0. Actual headless assertion failed. Replaced the link with a byte-identical wwwroot/images/lumos-logo.png copy, preserved original SHA256 and added equality test. Development/published branding checks must pass; no image identity/edit/resize was performed.

### BUG-005 — reduced-motion checkbox literal checked value (resolved)

Actual headless selection test timed out because HTML checked="Preferences.Current.ReducedMotion" was a nonempty literal, making the checkbox initially checked. Corrected to the Razor boolean expression; browser regression now checks initial false, actual click, persisted true and motion class after reload. This was a new UI implementation defect, not a change to OS accessibility settings.

Other recorded test-fixture failures: Cache.match mock initially reused a consumed Response (fixed to clone like the real API); published test host initially404ed unknown extensionless UI routes (fixed public SPA fallback with reserved API/auth rejection); hard reload bypassed the worker (test now normal reload with network cache disabled); a rebuilt active Mobile host retained stale static-asset metadata (restart only the task-owned Mobile host, plus wait for styled DOM). Historical failures are retained in DEV_LOG; they do not count as acceptance passes. CUA browser tool initialization failed; actual screenshots use an isolated installed Chrome test harness instead.

Task02.04 isolation/auth/config/extensions/process containment remains OPEN with production generation disabled. BUG-001/002 and all historical owner evidence below remain unchanged.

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
