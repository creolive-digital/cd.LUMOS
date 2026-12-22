# Browser Authentication

Backend-for-Frontend (BFF) session-cookie authentication added to Lumos.Cloud for Task03.02. The browser never receives or stores the owner bearer token or any Gemini API key; all backend access is proxied through Cloud over the same loopback origin.

## Session lifecycle

```
Browser                     Cloud (127.0.0.1:5141 HTTPS)
  POST /api/browser/login ──────────────────────────────▶
  { "password": "..." }
                            ← PBKDF2-SHA256 verify (310k iterations)
                            ← Rate limit check (5/15min per IP)
                            ← BrowserSessionStore.Create("owner")
  ◀── Set-Cookie: lumos-session=<id>; HttpOnly; Secure; SameSite=Strict
  ◀── { "isAuthenticated": true, "antiforgeryToken": "<token>" }

  GET /api/browser/session  ──────────────────────────────▶
  Cookie: lumos-session=<id>
                            ← BrowserAuthenticationHandler reads cookie
                            ← Session validated against BrowserSessionStore
  ◀── { "isAuthenticated": true, "antiforgeryToken": "<token>" }

  POST /api/browser/conversations ────────────────────────▶
  Cookie: lumos-session=<id>
  X-XSRF-Token: <antiforgeryToken>
  { }
  ◀── 201 Created

  POST /api/browser/logout ───────────────────────────────▶
  Cookie: lumos-session=<id>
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
| `LUMOS_MOBILE_WWW_ROOT` | Path to Blazor WASM output to serve | `src\Lumos.Mobile\wwwroot` |

Both are optional. When `LUMOS_BROWSER_PORT` is 0 (default), no browser endpoints are registered.

## Security properties

| Property | Implementation |
|---|---|
| Password hashing | PBKDF2-SHA256, 310,000 iterations, 32-byte output, 16-byte random salt |
| Timing-safe compare | `CryptographicOperations.FixedTimeEquals` |
| Session cookie | `HttpOnly=true, Secure=IsHttps, SameSite=Strict, Path=/` |
| Session fixation | New random session ID on every login |
| Session capacity | Max 16 concurrent sessions; 24h TTL |
| Rate limiting | 5 failed attempts per IP per 15-minute sliding window → 429 |
| Antiforgery | Session-bound 32-byte random token returned in login response body |
| Token transport | `X-XSRF-Token` header; never in URL parameters or cookies |
| Error messages | Generic ("Invalid credentials."); no hash/salt/algorithm disclosure |
| Storage | No localStorage, no sessionStorage, no bearer token in WASM |
| Listener scope | IPv4 loopback only; no LAN/public listener |

## Antiforgery enforcement

All state-mutating browser endpoints require the `X-XSRF-Token` header:

| Endpoint | Method | Antiforgery required |
|---|---|---|
| `/api/browser/login` | POST | No (AllowAnonymous) |
| `/api/browser/logout` | POST | No |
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

- `BrowserAuthTests` (10 tests): session endpoint, login/logout, rate limiting, antiforgery, isolation
- `BrowserConversationTests` (11 tests): auth enforcement, CRUD, provider health, tool discovery, bearer isolation
