# Bug tracker

## Phase 06 — fixed bugs (2026-12-29)

| ID | Description | Status |
|---|---|---|
| BUG-040 | `WorkflowExecutionEngine.WaitForCompletionAsync` used `out` parameters in an `async` method (CS1988 build error) | FIXED — refactored to `WaitResult` record return type |
| BUG-041 | `HealthEndpoints` used complex record types (`PersistenceConfiguration?`, `ProductionConfiguration?`) as direct minimal API handler parameters; ASP.NET Core inferred them as request body parameters, causing `InvalidOperationException` on host startup and breaking 168 tests | FIXED — switched to `HttpContext.RequestServices.GetService<T>()` for optional services |
| BUG-042 | `ProviderManager.IsAnyProviderAvailable()` does not exist; `HealthEndpoints.cs` referenced it | FIXED — replaced with `brain.Providers is not null` check |
| BUG-043 | `ForwardedHeadersOptions.KnownNetworks` is obsolete in ASP.NET Core 10.0 (ASPDEPR005) | FIXED — changed to `KnownIPNetworks.Clear()` |
| BUG-032 | NuGet NU1903 warnings: transitive from EF Core 10 SQLite provider | OPEN — carry-over; non-blocking |
| BUG-021 | Trusted localhost certificate absent (admin elevation required) | OPEN — Phase 03 carry-over |

## Phase 04 — open and noted items (2026-12-28)

| ID | Description | Status |
|---|---|---|
| BUG-032 | NuGet NU1903 warnings: `System.Security.Cryptography.Xml` 9.0.0 (8 advisories), `SQLitePCLRaw.lib.e_sqlite3` 2.1.11, `System.Security.Cryptography.Pkcs` 9.0.4 — transitive from EF Core 10.0.0 SQLite provider. Non-blocking; no code changes possible without EF Core provider update. | OPEN — transitive, deferred to EF Core patch |
| BUG-033 | CS1591 missing XML doc on `OwnerProfileDto()` default constructor in `MemoryApiDtos.cs`. Non-blocking warning. | OPEN — low priority |
| BUG-021 | Trusted localhost certificate absent (admin elevation required) | OPEN — Phase 03 carry-over |
| BUG-003 | ASP.NET Core runtime maintenance patch deferred | OPEN — Phase 03 carry-over |

## Task03.03 Final Voice Compatibility Corrections (2026-12-28)

| Finding | Correction | Status |
|---|---|---|
| BUG-026 `gemini-2.0-flash-live-001` is a legacy model not in current docs | Updated `config/gemini-live.json` model to `models/gemini-live-1` (current stable GA); new `CurrentProductionModelPassesValidation` test | FIXED |
| BUG-027 Voice library had only 5 voices; Google now publishes 30 Studio voices | Added 25 voices to `allowedVoices`; new `FullVoiceLibraryPassesValidation` test | FIXED |
| BUG-028 WebSocket Origin enforcement absent; non-browser clients could bypass same-origin policy | `HandleVoiceSessionAsync` now detects WS upgrade and calls `IsValidExplicitOrigin`; absent or mismatched Origin → 403; new `VoiceWebSocketWithNoOriginReturns403` and `VoiceWebSocketWithWrongOriginReturns403` tests | FIXED |
| BUG-029 Active voice session not terminated on browser logout/session expiry | Added `WatchSessionAsync` fire-and-forget task; polls `BrowserSessionStore.IsActive` at configurable interval; fires `sessionExpiryCts` on revocation; new `VoiceSessionTerminatesOnBrowserSessionRevocation` test | FIXED |
| BUG-030 `VoiceProxy.RunAsync` used 5 s WaitAsync even on forced cancellation | Changed to 500 ms WaitAsync when `cancellation.IsCancellationRequested`; `_browser.Abort()` unblocks pending receive immediately | FIXED |
| BUG-031 Test `VoiceSessionTerminatesOnBrowserSessionRevocation` timeout: URL-encoded cookie ≠ session store key | ASP.NET Core encodes cookie values in Set-Cookie; `LoginAsync` returns encoded value; `sessionStore.Remove` received encoded key ≠ decoded key in store; fixed with `Uri.UnescapeDataString` | FIXED |

BUG-021 (no trusted cert) and BUG-003 (runtime servicing) remain OPEN from prior tasks.

## Task03.03 findings (2026-12-28)

| Finding | Correction / verification | Status |
|---|---|---|
| BUG-023 VoiceGatewayTests missing using directives | Added `using Microsoft.Extensions.DependencyInjection` and `using Lumos.Brain` | FIXED |
| BUG-024 LiveSessionOptions null-assignment tests failed | C# `required` does not add runtime null guard; `null!` bypasses compile check; replaced with round-trip/optional tests | FIXED |
| BUG-025 JS binary frame detection via instanceof unreliable in vm | Replaced `instanceof ArrayBuffer` with `typeof s !== 'string'` check | FIXED |

BUG-021 (no trusted cert) and BUG-003 (runtime servicing) remain OPEN from prior tasks.

## Day09 findings (2026-12-28)

Earlier BUG-007/009/010 closure did not cover disabled-gateway/logout cases.

| Finding | Correction / verification | Status |
|---|---|---|
| BUG-014 disabled HTTPS exposed HTTP browser surface | unconditional guard, five disabled-surface cases | corrected |
| BUG-015 credential path mismatch | explicit absolute server-only path, public-root/reparse/size rejection | corrected |
| BUG-016 verifier unsafe URLs/redirects/errors/cleanup | canonical URL checks before secrets, no redirects, fixed error text, mandatory assertions, finally cleanup, live opt-in | corrected; owner run pending |
| BUG-017 logout origin and prior session after login | same-origin logout, old presented cookie revoked | corrected, TLS tests |
| BUG-018 auth errors cacheable | no-store before authorization | corrected |
| BUG-019 registry races | synchronized capacity/access/expiry/revocation | corrected |
| BUG-020 tools lack authoritative UI evidence | server refuses tools, discovery empty, checkbox disabled | corrected by disabling |
| BUG-022 concrete auth provider missing from DI | Register concrete BrowserAuthenticationStateProvider and alias AuthenticationStateProvider; Login/Chat use the same instance | corrected; actual browser interaction pending |
| BUG-021 no trusted localhost certificate | trust check returned no valid certificate | OPEN, actual Chrome acceptance blocked |
| BUG-003 runtime servicing | .NET/ASP.NET10.0.15 and SDK10.0.404 require updates | OPEN, owner maintenance |


## Task03.02 security correction findings — 2026-12-22

All BUG-006 through BUG-013 were identified during the Task03.02 security correction pass and are FIXED.

### BUG-013 — `Secure=true` conditional on `IsHttps` (FIXED)

`AppendSessionCookie` and `ClearSessionCookie` set `Secure = response.HttpContext.Request.IsHttps`. When Cloud runs behind a proxy or in a test with a plain HTTP connection, the flag would be `false`, allowing cookie transport over cleartext. Fixed: `Secure = true` unconditionally.

### BUG-012 — `FindDevCertificate` accepted certs without accessible private key (FIXED)

The `Where` clause did not check `c.HasPrivateKey`. On machines where a localhost cert exists but the private key is in a different store or is inaccessible (e.g. enrolled via policy), `Kestrel` would fail at runtime when attempting to bind TLS. Fixed: added `&& c.HasPrivateKey` to the filter.

### BUG-011 — Logout did not validate antiforgery (FIXED)

`POST /api/browser/logout` removed the session before validating antiforgery. A CSRF attack could force logout without the browser's knowledge. Fixed: `LogoutAsync` now calls `AuthenticateAsync("Browser")` and validates `IsAntiforgeryValid` before revoking the session.

### BUG-010 — No pre-auth antiforgery on login (FIXED)

An unauthenticated attacker could enumerate the login endpoint without the PBKDF2 cost mattering at the server (because rate limiting alone is bypassable by IP rotation). Fixed: `GET /api/browser/antiforgery` issues a single-use 10-minute token; login requires the token when `browserPort > 0`.

### BUG-009 — Origin validation missing on mutation endpoints (FIXED)

`POST /api/browser/conversations/*` and `DELETE` mutations did not check the `Origin` header. Cross-origin requests from a different local tab or port could reach these endpoints. Fixed: `ConversationGroupFilter` validates the `Origin` header against `https://localhost:{browserPort}` and `https://127.0.0.1:{browserPort}` on POST/DELETE when `browserPort > 0`.

### BUG-008 — No `Cache-Control: no-store` on auth responses (FIXED)

Login, logout, session, and conversation endpoints did not set cache-control headers. Browsers and intermediaries could cache auth responses. Fixed: `NoCacheHeaders()` helper sets `Cache-Control: no-store` and `Pragma: no-cache` on all auth and conversation endpoints.

### BUG-007 — Browser surface accessible on HTTP port when HTTPS configured (FIXED)

When `browserPort > 0`, `/api/browser/*` and WASM static paths were accessible on the plain HTTP port. A local process could reach them without TLS. Fixed: HTTPS enforcement middleware inserted after loopback check returns 403 on HTTP for all browser surface paths when `browserPort > 0`.

### BUG-006 — `Setup-BrowserAuth.ps1` ACL failure left insecure credential file (FIXED)

When the ACL restriction failed (e.g. insufficient permission on the `config/` directory), the script printed a warning but left `browser-auth.json` on disk with default permissions. Fixed: the ACL failure block now calls `Remove-Item -Force` on the output file and exits 1 to fail closed.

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
