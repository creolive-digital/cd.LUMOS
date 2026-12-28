# Browser Authentication

## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


Backend-for-Frontend (BFF) session-cookie authentication added to Lumos.Cloud for Task03.02. The browser never receives or stores the owner bearer token or any Gemini API key; all backend access is proxied through Cloud over the same loopback origin.

## Session lifecycle

```
Browser                     Cloud (localhost:5141 HTTPS)
  GET /api/browser/antiforgery ──────────────────────────▶
                            ← BrowserPreAuthStore.Generate()
  ◀── { "preAuthToken": "<token>" }

  POST /api/browser/login ──────────────────────────────▶
  { "password": "...", "preAuthToken": "<token>" }
  X-Pre-Auth-Token: <token>
                            ← Rate limit check (5/15min per IP)
                            ← BrowserPreAuthStore.Consume(token) [when browserPort > 0]
                            ← PBKDF2-SHA256 verify (310k iterations)
                            ← BrowserSessionStore.Create("owner")
  ◀── Set-Cookie: lumos-session=<id>; HttpOnly; Secure; SameSite=Strict
  ◀── { "isAuthenticated": true, "antiforgeryToken": "<token>" }

  GET /api/browser/session  ──────────────────────────────▶
  Cookie: lumos-session=<id>
                            ← BrowserAuthenticationHandler reads cookie
                            ← Session validated against BrowserSessionStore
                            ← Idle timeout checked; _lastAccess updated
  ◀── { "isAuthenticated": true, "antiforgeryToken": "<token>" }

  POST /api/browser/conversations ────────────────────────▶
  Cookie: lumos-session=<id>
  X-XSRF-Token: <antiforgeryToken>
  { }
  ◀── 201 Created

  POST /api/browser/logout ───────────────────────────────▶
  Cookie: lumos-session=<id>
  X-XSRF-Token: <antiforgeryToken>
                            ← AuthenticateAsync("Browser") verifies session
                            ← Antiforgery validated (IsAntiforgeryValid)
                            ← Session removed from store
  ◀── Set-Cookie: lumos-session=; Expires=1970-01-01
  ◀── 200 OK
```

## Configuration

**Password setup (run once per machine):**
```powershell
.\scripts\Setup-BrowserAuth.ps1
```
Writes `config/browser-auth.json`:
```json
{ "version": 1, "saltBase64": "<16-byte base64>", "hashBase64": "<32-byte base64>" }
```
The plaintext password is never written to disk. `config/` must be in `.gitignore`.

**Environment variables for browser access:**

| Variable | Purpose | Example |
|---|---|---|
| `LUMOS_BROWSER_PORT` | HTTPS Kestrel listener port for browser | `5141` |
| `LUMOS_MOBILE_WWW_ROOT` | Path to published Blazor WASM output | `artifacts\task0302\mobile-publish\wwwroot` |

Both are optional. When `LUMOS_BROWSER_PORT` is 0 (default), no browser endpoints are registered. `LUMOS_MOBILE_WWW_ROOT` must point to the **published** output (`dotnet publish` output), not the source `wwwroot`.

## Security properties

| Property | Implementation |
|---|---|
| Password hashing | PBKDF2-SHA256, 310,000 iterations, 32-byte output, 16-byte random salt |
| Timing-safe compare | `CryptographicOperations.FixedTimeEquals` |
| Session cookie | `HttpOnly=true, Secure=true (unconditional), SameSite=Strict, Path=/` |
| Session fixation | New random session ID on every login |
| Session capacity | Max 16 concurrent sessions; 2h idle timeout; 24h absolute TTL |
| Rate limiting | 5 failed attempts per IP per 15-minute sliding window → 429 |
| Rate-then-pre-auth order | Rate limit checked BEFORE pre-auth token consumed (prevents token farming) |
| Pre-auth antiforgery | Single-use 10-minute `X-Pre-Auth-Token` required on login when `browserPort > 0`; max 100 tokens |
| Antiforgery | Session-bound 32-byte random token returned in login response body |
| Token transport | `X-XSRF-Token` header on mutations; `X-Pre-Auth-Token` on login; never in URL |
| Logout antiforgery | `AuthenticateAsync("Browser")` + `IsAntiforgeryValid` required before session revocation |
| Origin validation | `Origin` header validated on POST/DELETE mutations when `browserPort > 0` |
| HTTPS enforcement | `/api/browser/*` and WASM static paths return 403 on HTTP port when `browserPort > 0` |
| Cache-Control | `no-store` / `Pragma: no-cache` on all auth and conversation responses |
| Error messages | Generic ("Invalid credentials."); no hash/salt/algorithm disclosure |
| Storage | No localStorage, no sessionStorage, no bearer token in WASM |
| Listener scope | IPv4 loopback only; no LAN/public listener |

## Antiforgery enforcement

All state-mutating browser endpoints require the `X-XSRF-Token` header:

| Endpoint | Method | Antiforgery required |
|---|---|---|
| `/api/browser/antiforgery` | GET | No (pre-auth token issuance) |
| `/api/browser/login` | POST | No (uses pre-auth token when `browserPort > 0`) |
| `/api/browser/logout` | POST | **Yes** (when authenticated) |
| `/api/browser/session` | GET | No |
| `/api/browser/conversations` | POST (create) | **Yes** |
| `/api/browser/conversations/{id}/messages` | POST (send) | **Yes** |
| `/api/browser/conversations/{id}` | DELETE | **Yes** |
| `/api/browser/conversations` | GET | No |
| `/api/browser/conversations/{id}` | GET | No |
| `/api/browser/providers/health` | GET | No |
| `/api/browser/providers/usage` | GET | No |
| `/api/browser/tools` | GET | No |

Antiforgery check is `BrowserEndpoints.IsAntiforgeryValid()` — constant-time comparison of session-bound token vs `X-XSRF-Token` header.

## Authentication schemes

| Scheme name | Handler | Triggered by | Used for |
|---|---|---|---|
| `Local` | `LocalAuthenticationHandler` | `Authorization: Bearer <token>` | Agent, Owner, Device endpoints |
| `Browser` | `BrowserAuthenticationHandler` | `Cookie: lumos-session=<id>` | `/api/browser/*` endpoints |

**Important:** `/api/browser/session` calls `AuthenticateAsync("Browser")` explicitly because `AllowAnonymous` bypasses the authorization middleware that would otherwise invoke the scheme.

The `BrowserOwner` policy specifies `AddAuthenticationSchemes("Browser")` — bearer tokens cannot satisfy it; they receive 401.

## What is NOT supported

- No owner bearer token exposure to Blazor WASM
- No Gemini API key in browser assets
- No credential in `appsettings.json` or any file served by the WASM host
- No CORS configuration (same-origin serving only)
- No automatic password creation; owner must run `Setup-BrowserAuth.ps1`
- No default or hardcoded password

## Test coverage

- `BrowserAuthTests` (14 tests): session endpoint, login/logout, rate limiting, antiforgery, logout antiforgery 403, Secure cookie attribute, Cache-Control header, pre-auth endpoint
- `BrowserConversationTests` (11 tests): auth enforcement, CRUD, provider health, tool discovery, bearer isolation
- `BrowserHttpsEnforcementTests` (6 tests): session/login/conversations/antiforgery blocked on HTTP when `browserPort > 0`; owner API unaffected; `browserPort=0` bypasses enforcement
