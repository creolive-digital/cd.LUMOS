# Voice security

## Invariants — must never be relaxed

These are non-negotiable constraints enforced at both the server and browser layers. Each has a corresponding test.

| Invariant | Enforcement point |
|---|---|
| Gemini API key never sent to browser | `GeminiLiveClientFactory` resolves `SecretValue` server-side only; `SecretValue.BuildWebSocketUri` appends it to the Gemini WSS URL — not the browser WS URL |
| Microphone requires explicit user interaction | `getUserMedia` is called only inside `start()`, which must be triggered by a user gesture; never called at page load or on timer |
| No automatic microphone activation | `start()` is not called automatically; no wake word, no auto-start |
| No audio persistence by default | No `localStorage.setItem`, `sessionStorage.*`, `IndexedDB`, or `Cache API` writes for audio data |
| No audio caching in service worker | Service worker excludes `/api/browser/voice/*`; no `cache.put` on binary audio responses |
| No credential persistence in browser storage | Session cookie is HttpOnly (not accessible via JS); no token written to localStorage/sessionStorage |
| Voice sessions require HTTPS | `BrowserVoiceEndpoints` returns 403 when request arrives over HTTP (checked via `browserPort` HTTPS enforcement middleware) |
| Voice sessions require authentication | Returns 401 without a valid `lumos-session` cookie |
| No plaintext WebSocket upgrade | Returns 400 when request is not a WebSocket upgrade |
| WebSocket upgrade requires explicit Origin | Absent or mismatched `Origin` header on WebSocket upgrade → 403; browsers always send Origin on WS upgrades, so absence indicates a non-browser client |
| Voice session terminates on logout/expiry | Active voice session is terminated within 500 ms of the browser session being revoked or expiring |
| No automatic reconnect | `voice-engine.js` does not reconnect after `ended` or `error`; user must tap Start again |
| No automatic audio replay | Interrupted sessions are not resumed automatically |

## API key isolation (BFF pattern)

The browser connects to `wss://127.0.0.1:5141/api/browser/voice/session`. This URL contains no API key. The Cloud proxy:

1. Authenticates the browser session via `lumos-session` cookie
2. Resolves `credentialReference` from the nonsecret config to a `SecretValue`
3. Calls `SecretValue.BuildWebSocketUri(geminiBaseUri)` — this appends `?key=...` to the Gemini WSS URL only
4. Forwards audio between browser and Gemini

The API key exists only in Cloud process memory during the session lifetime. It is never logged, printed, or returned in any response header or body.

## Microphone permission gating

`getUserMedia` is called after:
1. Browser WebSocket is open (`readyState === 1`)
2. Cloud has sent `{"type":"ready"}` (Gemini session established)
3. The `start()` call itself was triggered from a user gesture (browser security context requirement)

The microphone track is not released on mute — `track.stop()` is called only when the session ends (`stop()` or `ended`/`error` event).

## HTTPS enforcement

`BrowserVoiceEndpoints` checks the HTTPS enforcement middleware before any authentication:

```
Request to /api/browser/voice/session
  │
  ▼  IsHttps check (via browserPort enforcement)
  ├─ HTTP → 403 Forbidden (even if credentials valid)
  │
  ▼  Cookie authentication
  ├─ No cookie → 401 Unauthorized
  │
  ▼  WebSocket upgrade check
  ├─ Not WS → 400 Bad Request
  │
  ▼  Session coordinator capacity
  ├─ At capacity → 503 Service Unavailable
  │
  ▼  Live factory check
  ├─ No factory → 503 Service Unavailable
  │
  ▼  Session established
```

## Session authentication and origin

Voice uses the same `lumos-session` cookie as browser text conversation (Task03.02). The cookie is:
- `HttpOnly` — not accessible via JavaScript
- `Secure` — sent only over HTTPS
- `SameSite=Strict` — not sent on cross-origin requests

Origin validation for WebSocket upgrades uses `BrowserGatewayOptions.IsValidExplicitOrigin`, which requires exactly one `Origin` header matching `https://127.0.0.1:{browserPort}` or `https://localhost:{browserPort}`. Browsers always send an `Origin` header on WebSocket upgrades; an absent header indicates a programmatic client attempting to bypass same-origin enforcement. This is explicitly rejected with 403.

Plain HTTP requests (login, session check, etc.) use `IsValidOrigin`, which accepts an absent `Origin` header because same-origin HTTP navigations may omit it.

## Session capacity, revocation, and lifetime

`VoiceSessionCoordinator` maintains a thread-safe set of active session IDs:
- `TryStart(out Guid sessionId)` returns `false` when at `MaxConcurrentSessions` capacity
- `Release(Guid sessionId)` is called in a `finally` block when the session proxy exits, regardless of how it ended
- `Dispose()` clears all slots (called on Cloud shutdown)

A disconnecting browser WebSocket causes the proxy loop to exit its receive task, which triggers cleanup and `Release`. Sessions do not leak on disconnect.

**Session revocation during active voice**: `BrowserVoiceEndpoints` starts a background `WatchSessionAsync` task when a voice session begins. This task polls `BrowserSessionStore.IsActive(browserSessionId)` at a configured interval (default 5 s). When the browser session is revoked (logout, idle timeout, explicit removal), `IsActive` returns `false`, the proxy is cancelled, and the voice WebSocket connection is closed from the server side. This prevents a voice session from continuing after the browser session that authorized it has been terminated.

## No audio storage

The service worker (`service-worker.published.js`) is verified by automated tests to:
- Never intercept `/api/browser/voice/*` paths
- Never call `cache.put` on API responses
- Not cache any binary or audio response

`voice-engine.js` is verified by automated tests (`Verify-MobileShell.mjs`) to:
- Contain no `localStorage.setItem` calls
- Contain no `sessionStorage.*` calls
- Contain no `getDisplayMedia` (screen capture)

## Session duration limit

`LiveProviderConfiguration.MaxSessionDurationSeconds` (default 900, range 60–900) is passed to `GeminiLiveClientFactory`. Gemini also enforces its own session duration limit. Sessions that exceed the limit are terminated by either side; Cloud sends `{"type":"ended","reason":"session_complete"}` on clean exit.

## Concurrent session limit

`LiveProviderConfiguration.MaxConcurrentSessions` (default 2, range 1–10) bounds the `VoiceSessionCoordinator`. This prevents unbounded resource consumption. Cloud returns 503 `{"type":"error","code":"capacity_exceeded"}` when the limit is reached.

## Dev certificate blocker (BUG-021 — OPEN)

```
dotnet dev-certs https --check   # exit 6 = cert exists but NOT trusted
dotnet dev-certs https           # generates/regenerates cert (exit 0)
dotnet dev-certs https --trust   # requires admin elevation — NOT YET RUN
```

Exit code 6 means the certificate is in `CurrentUser/My` but not in the Trusted Root store. The browser will show a certificate error and block the WebSocket connection.

**Fix**: run `dotnet dev-certs https --trust` in an elevated (admin) PowerShell terminal.

**No bypass was made**: LUMOS never disables certificate validation. All test TLS uses an isolated generated root with explicit `X509ChainTrustMode.CustomRootTrust` and hostname validation — not `RemoteCertificateValidationCallback` returning `true` unconditionally.

This blocker prevents actual Chrome/WASM voice testing until the owner runs the trust command.

## Related documents

- [GEMINI_LIVE.md](GEMINI_LIVE.md) — BFF architecture and API key handling
- [VOICE_ENGINE.md](VOICE_ENGINE.md) — JavaScript security contract
- [MOBILE_SECURITY.md](MOBILE_SECURITY.md) — broader Mobile security model
- [BUG_TRACKER.md](BUG_TRACKER.md) — BUG-021 (no trusted cert)
