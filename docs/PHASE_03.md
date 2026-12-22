# Phase 03 — Mobile PWA and future voice/avatar roadmap

## Owner authorization — 2026-12-21

The owner approved Blazor WebAssembly PWA, ASP.NET Core .NET 10/C# 14, mobile-first responsive UI and the two male/female photorealistic human avatar concepts. Task03.01 may proceed independently of Task02.04. This supersedes older historical “no Phase03/mobile” scope statements only for the foundation described here.

**Task02.04 effective Codex isolation/security acceptance remains OPEN. Real Codex generation and actual repository review remain disabled.** No gate was changed. Phase02 is not declared closed.

## Task03.01 acceptance evidence

| Criterion | Evidence/status |
|---|---|
| Existing baseline | Clean main 0e93fe2; isolated restore succeeded; build 0 warnings/errors,28.65s;320 passed,0 failed/skipped,22s; baseline.trx |
| Browser architecture | Seventh project Lumos.Mobile, standalone .NET10 PWA; zero project references; no backend client/auth service |
| Design/screens | Nine requested screens plus not-found, responsive token-based dark system; actual screenshot evidence under docs/images/task0301 |
| Avatars | Both exact approved male/female PNGs imported; flags true; original bytes/3:4 content preserved; selection/Home/Settings share AvatarPortrait with load-error fallback |
| Preferences | Closed version1 schema; bounded parsing, corrupt/default recovery, serialized updates, blocked-storage memory fallback; xUnit and actual-browser checks |
| Install/offline | Manifest and publish-only static shell; worker excludes API/auth/private data, writes, query and Authorization requests; update waiting behavior documented |
| Final automated checks | Asset-import follow-up: build0 warnings/errors37.2s; Release publish succeeded;365 .NET tests passed,0 failures/skips11s (PNG SHA256/dimensions confirmed);9 Node shell checks pass |
| Browser/device verification | Chrome159.0.8154.113 published10/10 assertion groups pass;0 console errors/exceptions; vignette/glow CSS verified with objectFit=contain/filter=none/transform=none; both PNGs cached offline; portrait selection/persistence offline verified; 7 actual-portrait screenshots in docs/images/task0301; physical Android/iOS/install pending |
| Premium portrait CSS | `.assistant-panel` ambient cyan glow; `.avatar-portrait` richer letterbox background; `::after` vignette blends portrait edges (z-index:1); captions z-index:2 above vignette; object-fit:contain/object-position:center preserved; no image pixels modified |
| Browser safety | No credentials/API configuration/HttpClient/backend references, microphone/camera capture, session grants, request replay or fake execution |
| Codex gate | Unchanged, OPEN; production isolation policy still denies real execution |
| Missing deliverables outside this foundation | Physical-device/install/a11y/performance certification, rigged/animated avatars, secure browser authentication and live features; static PNG import is complete |
| Exit review | Owner UI/exit review pending; GitHub publication separately authorized after the report; no Task03.02 or deployment |

No completion percentage. Conditional avatar placeholders satisfy the explicitly authorized missing-asset behavior; they do not implement realistic animated humans.

## Task03.02 acceptance evidence

| Criterion | Evidence/status |
|---|---|
| Existing baseline | Clean main ca4af6c; restore; build 0 warnings/errors; 365 passed, 0 failed |
| BFF auth architecture | BrowserCredentials, BrowserSessionStore, BrowserLoginLimiter, BrowserAuthenticationHandler, BrowserEndpoints, BrowserConversationEndpoints in Lumos.Cloud |
| Session security | HttpOnly/Secure/SameSite=Strict; session fixation prevention; PBKDF2-SHA256 310k iterations; antiforgery via X-XSRF-Token |
| Mobile integration | BrowserApiClient, BrowserAuthenticationStateProvider, ConversationState, Chat.razor, Login.razor all use AuthorizeView |
| Real conversation | IConversationService.SendAuthorizedAsync through BrainRuntime; messages in-memory only |
| Security isolation | No bearer token or Gemini key in WASM; no localStorage tokens; loopback-only |
| Automated tests | 396 total (386 prior + 4 BrowserAuth security + 6 BrowserHttpsEnforcement); 0 failures |
| Security corrections | HTTPS enforcement; Secure=true unconditional; pre-auth antiforgery; logout antiforgery; origin validation; Cache-Control: no-store; idle timeout; ACL fail-closed; conversation state cleared on logout |
| Owner scripts | Setup-BrowserAuth.ps1 (ACL fail-closed); Verify-MobileConversation.ps1 (SkipCertificateCheck removed; localhost URL; pre-auth; logout antiforgery) |
| Documentation | BROWSER_AUTH.md; CONVERSATION_INTEGRATION.md; MOBILE_SECURITY.md; DECISIONS/CODE_REFERENCE/BUG_TRACKER updated |
| Security gates | Task02.04 Codex gate remains OPEN; production generation disabled |
| Exit review | Owner visual/exit review pending; Verify-MobileConversation.ps1 owner execution pending |

## Proposed tasks and dependencies

| Task | Scope | Dependencies and acceptance gate |
|---|---|---|
|03.01|PWA foundation/design/avatar selection|Complete; owner UI review pending|
|03.02|Secure browser authentication and real text chat|Complete (pending owner visual sign-off); security corrections applied; 396 tests pass|
|03.03|Gemini Live voice/audio interruption|03.02; current official Live model/access/usage limits; consented microphone, bounded streaming and interruption tests|
|03.04|Rigged male/female assets and renderer|Owner-approved licensed GLB/glTF with reviewed asset pipeline; WebGL/JS interop, static fallback and measured phone budgets|
|03.05|Audio-to-viseme lip synchronization|03.03+03.04; timestamped audio/viseme clock; Sinhala/English compatibility evaluation|
|03.06|Natural eye/head/facial animation|03.04+03.05; independent state controls, bounded animation, reduced motion|
|03.07|Foreground Hey Lumos detection|03.03; supported detector/licensing, explicit foreground opt-in, energy/privacy/device evidence|
|03.08|Device/task/approval integration|03.02 and authoritative existing backend evidence; role/ownership checks; Codex remains independently gated|
|03.09|Android/iOS/performance/a11y/HTTPS|Prior UI/voice/avatar work; actual supported phones/browsers, installation/offline/update/secure-session tests and measured budgets|

Wake word is branding only now. Background listening on a locked phone or closed PWA is not promised. Photorealistic 3D production is a separate asset/engineering deliverable and may extend the original21-day estimate. No automatic next task. Review [MOBILE_PWA](MOBILE_PWA.md), [MOBILE_SECURITY](MOBILE_SECURITY.md), [AVATAR_ASSET_SPEC](AVATAR_ASSET_SPEC.md) and [RUNBOOK](RUNBOOK.md).
