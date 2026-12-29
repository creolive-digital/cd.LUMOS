# Mobile security boundary — Task03.01

## Phase 06 — HTTPS requirement and production configuration (2026-12-29)

| Control | Implementation |
|---|---|
| HTTPS-only browser surface | In production (`DeploymentMode.Production`), `Request.IsHttps` is set by `X-Forwarded-Proto` from Nginx. HTTPS enforcement middleware returns 403 on `/api/browser/*` if the forwarded scheme is not HTTPS. |
| `ProductionConfiguration` server-side only | `ProductionConfiguration` is registered in DI but never serialized to any HTTP response or WASM bundle. The `publicOrigin` and version are surfaced only in owner-authenticated `/health/status`. |
| Security response headers on all responses | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: microphone=(), camera=(), geolocation=()` |
| No secrets in nginx template | `deploy/ubuntu/nginx/lumos.conf.template` contains no credentials; uses `PLACEHOLDER_DOMAIN` and `LUMOS_INTERNAL_PORT` placeholders |
| No secrets in WASM assets | Verification: Blazor WASM publish does not include connection strings, tokens, or production config |

## Phase 04 — memory and persistence security controls (2026-12-28)

| Control | Implementation |
|---|---|
| No memory in service worker | `/api/browser/memory/*`, `/api/browser/history/*`, `/api/browser/profile/*` match the existing `api/|auth/|appsettings` exclusion pattern in `service-worker.published.js`; never cached |
| No memory in browser storage | Memory and conversation data never written to `localStorage`, `sessionStorage` or `IndexedDB` |
| No export cached | `GET /api/browser/memory/export` streamed as `text/csv` download; no `cache.put` call |
| All mutations require antiforgery | `BrowserMemoryEndpoints`, `BrowserProfileEndpoints`, `BrowserPersistentConversationEndpoints` all check `X-XSRF-Token` on POST/PUT/DELETE operations |
| DB credentials never reach browser | `PersistenceConfiguration` is server-side only; connection string not in WASM assets or HTTP responses |
| Memory content sanitized before injection | `MemoryRetrievalService.SanitizeContent()` strips injection patterns; `<`/`>` HTML-encoded |
| AI suggestions isolated | `IsOwnerConfirmed=false` suggestions excluded from retrieval until owner explicitly confirms |

## Task03.03 voice security controls (2026-12-28)

Voice adds microphone access and a bidirectional audio WebSocket proxy. All prior Task03.02 controls remain in force.

New voice-specific controls enforced in `voice-engine.js` and `BrowserVoiceEndpoints`:

| Control | Implementation |
|---|---|
| Microphone requires explicit user action | `getUserMedia` only inside `start()` — never called at page load or automatically |
| API key never in browser | `GeminiLiveClientFactory` resolves key server-side; only the BFF WebSocket URL reaches the browser |
| HTTPS required | Voice endpoint returns 403 on HTTP port; same `browserPort > 0` HTTPS enforcement as conversation |
| Session cookie required | Voice endpoint returns 401 without valid browser session cookie |
| No audio persistence | PCM binary frames not written to `localStorage`, `sessionStorage`, `IndexedDB`, `Cache API`, or service worker |
| Session duration limit | Cloud-enforced 900s max; Cloud closes session and sends `ended` |
| Concurrent session limit | `VoiceSessionCoordinator` 1-10 slots; 503 at capacity |
| Mute | Suppresses binary sends to Cloud WebSocket; mic track continues (stop on session end) |
| Session end cleanup | `stop()` sends `{"type":"end"}`, closes WebSocket, calls `track.stop()`, drops AudioContext |
| No ambient recording | No background `getUserMedia`; no pcm-capture-processor accumulation outside active session |

See [VOICE_SECURITY.md](VOICE_SECURITY.md) for the complete control list and threat model.

## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


## Current trust model

The PWA is a public inspectable local UI shell, not an authenticated application session. It has no references to Cloud/Agent/Brain/Contracts, no backend HttpClient, credential resolver, provider settings or executable tool implementation. There is no API URL/token field, real login handler, live text submission, microphone/camera capture or permission request. Normal tests never access actual Gemini/Codex credentials or generation. UI copy distinguishes not connected/unknown/unavailable; model/execution results are not fabricated.

Cloud remains127.0.0.1-only and header-authenticated. No CORS, wildcard origin, LAN/public binding or new Cloud route was added. Mobile's separate development origin is127.0.0.1:5180; published-shell test host is127.0.0.1:5181. Both are development-only. Do not embed owner/device bearer tokens or Gemini keys in WASM, index/manifest, launch settings, source, query strings, localStorage or build artifacts. No backend configuration is copied to Mobile. Public artifacts and assets are not confidential.

## Persistence and cache

| Surface | Allowed | Excluded |
|---|---|---|
|localStorage|Only versioned avatar/language/reduced-motion preferences|Tokens, identity/session grants, messages, task/approval/private state|
|WASM/static files|Reviewed public UI code, approved assets, manifest|Secret environment/settings/configuration, backend binaries|
|Service-worker cache|Explicit integrity-listed public shell/framework assets|Auth/API/private responses, arbitrary JSON/config, query-bearing or Authorization requests, non-GET writes|
|Offline behavior|Known local screens with honest disconnected state|Queued/replayed messages, tools, approval/cancel requests or claimed execution|

PreferenceCodec treats storage as untrusted: bounded closed schema/enum validation; corrupt content defaults silently, storage exceptions are not displayed/logged. Razor escapes strings; no model Markdown/raw HTML rendering or dynamic script execution is introduced. Icon path data is fixed. Asset URLs are application-owned and exact; no third-party identity or arbitrary URL lookup. Headless verification uses a new repo-local profile and a child environment allowlist, not the owner's profile/extensions. It closes only its own browser; existing Cloud/Agent processes are not stopped.

## Task03.02 security controls — implemented 2026-12-22

~~~mermaid
flowchart LR
    Browser[Reviewed browser] -->|Same-origin HTTPS localhost:5141| Front[BFF in Lumos.Cloud]
    Front --> Session[BrowserSessionStore: HttpOnly/Secure/SameSite cookie]
    Session --> Auth[BrowserAuthenticationHandler + antiforgery + origin checks]
    Auth --> Cloud[IConversationService / BrainRuntime]
    Cloud --> Secrets[Server-only credential resolver]
    Browser -. no direct secret .-> Secrets
~~~

**Implemented controls (Task03.02 security corrections, 396 tests pass):**

| Control | Implementation |
|---|---|
| HTTPS-only browser surface | `/api/browser/*` and WASM static paths return 403 on HTTP port when `browserPort > 0`; enforced before static-file middleware |
| `Secure=true` unconditional | Session cookie `Secure=true` always; not conditional on `IsHttps` |
| Pre-auth antiforgery on login | `GET /api/browser/antiforgery` issues single-use 10-minute token; required by login when `browserPort > 0` |
| Rate-then-pre-auth order | Rate limit checked before pre-auth token consumed; prevents token farming via rate-limited exhaustion |
| Logout antiforgery | `AuthenticateAsync("Browser")` + `IsAntiforgeryValid` required before session revocation |
| Origin validation | `Origin` header validated against `https://localhost:{port}` on POST/DELETE mutations when `browserPort > 0` |
| Cache-Control: no-store | Added to all auth and conversation HTTP responses |
| Idle session timeout | 2-hour idle timeout tracked in `BrowserSessionStore._lastAccess`; absolute 24h unchanged |
| Dev cert private key | `FindDevCertificate` requires `HasPrivateKey`; cert without accessible key is not used |
| ACL failure on credential file | `Setup-BrowserAuth.ps1` deletes the credential file and exits 1 if ACL cannot be restricted |
| Conversation state cleared on logout | `Login.razor.LogoutAsync()` calls `ConversationState.ClearLocalState()` before `AuthState.NotifyLogout()` |

**Still pending:** Real mobile network access requires a separately approved HTTPS setup; a phone cannot use the PC's `127.0.0.1`. Do not publish local HTTP/bearer authentication to a LAN/internet/VPS. Future microphone requires informed foreground consent; camera is excluded.

## Open limitations and incident follow-up

Task02.04 Codex isolation/auth/effective configuration/extensions/process containment acceptance remains OPEN; production generation is unconditionally disabled. Mobile approval views cannot bypass it. All existing local-HTTP/environment-secret/volatile task/session limitations remain.

The initial SDK template pulled Microsoft.Extensions.Validation10.0.15 with NU1903. Mobile's two direct packages were moved to10.0.16 and resolved Validation10.0.16 without suppressions. [Microsoft advisory CVE-2026-136568](https://github.com/advisories/GHSA-rqwp-67g9-2w53) also identifies ASP.NET Core shared runtimes before10.0.16 as affected. The installed10.0.15 runtime and existing backend runtime maintenance are a separate open owner action; no system SDK/runtime update, owner process restart or unrelated dependency change was performed. Zero build warnings is not proof of runtime patch compliance. See BUG_TRACKER and DEV_LOG.

Physical-device install/offline/permissions/assistive-technology tests and actual human/3D assets remain pending. Browser synthetic viewport evidence does not certify OS behavior, GPU budgets, privacy isolation or background wake listening.
