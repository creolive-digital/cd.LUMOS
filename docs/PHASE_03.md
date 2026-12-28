# Phase 03 — Mobile PWA and future voice/avatar roadmap

### Actual Day09 verification

Final build:0 warnings/errors (17.23s). .NET:406 passed,0 failed/skipped (396 preserved +10 new rows;50s). JavaScript:9/9 pass. Actual Release WASM publish succeeded; real-TLS published index/hashed boot-file hosting and synthetic fake-Gemini API CRUD verified. Both PowerShell scripts parse;7 invalid-URL probes rejected. Portrait PNG diff empty and integrity regressions pass. See DEV_LOG for commands and unsuccessful intermediate runs.

Actual Chrome/WASM execution remains unverified: trusted localhost certificate absent. Owner positive verifier/live run, visual/device acceptance and runtime servicing remain open. Task03.02 is not closed and Task03.03 is not authorized to start.


## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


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

## Autonomous Full-Phase Development Policy — 2026-12-28

Owner authorized Autonomous Full-Phase Development (see AGENTS.md). Full .NET/JS/regression test suite to run at Task03.09. Tasks 03.04–09 continue without per-subtask acceptance halts. Security controls and existing tests preserved throughout. Deferred testing does not authorize unsafe production execution or deployment.

## Task03.09 acceptance evidence — 2026-12-28

| Criterion | Evidence/status |
|---|---|
| Existing baseline | Clean main 14ad909 (Tasks 03.04–03.08 committed); isolated restore succeeded |
| .NET build | 0 errors, 0 warnings (`dotnet build Lumos.slnx --artifacts-path artifacts/task0309/build`) |
| .NET test suite | **523 passed, 0 failed, 0 skipped** (29 s) |
| JavaScript tests | **15 passed, 0 failed** (`node --test scripts/Verify-MobileShell.mjs`) — preferences, service worker, voice engine |
| Release publish | Succeeded — `dotnet publish Lumos.Mobile.csproj -c Release`; WASM output to artifacts/task0309/publish |
| Architecture tests | Pass (included in 523 above); Mobile→∅ enforced; no illegal project references |
| Task03.03 voice | 467 tests from prior pass still included in 523 total |
| Task03.04 avatar engine | 24 AvatarEngineTests pass; MODEL_PATHS freeze verified |
| Task03.05 lip sync | 10 VoiceEngineJsTests pass; amplitude timeline, viseme protocol |
| Task03.06 facial animation | Covered by render-loop security invariants; correctness unverified pending browser/assets |
| Task03.07 wake word | 11 WakeDetectorTests pass; privacy constraints verified |
| Task03.08 device/tasks | 11 BrowserDeviceTests pass; auth enforcement + no-store confirmed |
| CODE_REFERENCE | `docs/CODE_REFERENCE_TASK_0303_TO_0308.md` created |
| DEV_LOG | Tasks 03.05–03.09 entries added |
| PROGRESS.md | Updated with final Phase 03 status |
| AGENTS.md / CLAUDE.md | Autonomous Full-Phase Development Policy recorded |

**Open blockers (unverified pending owner actions):**
- BUG-021 OPEN: trusted localhost cert (admin elevation required)
- Three.js r167+ + GLB assets: `Install-ThreeJs.ps1`; WebGL unverified
- Gemini Live viseme delivery: Verify-LiveVoice.ps1 -AllowApiCharges
- SpeechRecognition wake word: Chrome/Edge browser only
- Physical mobile device installation + offline testing

## Tasks 03.04–03.08 implementation notes (2026-12-28)

Tasks 03.04–03.08 implemented in one phase-based development pass. Build 0 errors; 523 tests pass.

### Task03.04 (complete)
avatar-engine.js fully rewritten: renderer lifecycle fixed (canvas only appended after GLB load succeeds, never replaced by empty WebGL scene), Three.js placeholders created, importmap populated, .gitignore updated for GLB files, Install-ThreeJs.ps1 download script provided. AvatarRenderer.cs race condition fixed (concurrent DisposeAsync during InitializeAsync await). AvatarPortrait.razor: model-change detection and CancellationTokenSource for navigation cancellation.

### Task03.05 — Lip synchronization
voice-engine.js: amplitude timeline per PCM chunk (RMS), getAudioTime(), getAmplitudeAt(t) exported on lumosVoice. avatar-engine.js render loop: amplitude-based jaw animation (approximation, not phoneme). Phoneme-based viseme pipeline: type=visemes message → OnVoiceVisemes → VoiceVisemeFrame[] → setAudioTimeline. **Not yet verified against a real Gemini Live session.** VoiceVisemeFrame.cs DTO created.

### Task03.06 — Facial animation
Implemented in avatar-engine.js render loop: auto-blinking (2–7 s, 400 ms cycle), state-based morph targets (browRaise for Listening, browFrown for Thinking, smile for Idle/Speaking), lerp transitions (3 Hz smooth), reducedMotion snaps to target immediately. Unverified pending Three.js/GLB assets.

### Task03.07 — Hey Lumos wake word
wake-detector.js: opt-in SpeechRecognition (Chrome/Edge only); WAKE_PATTERNS regex; OnWakeWord .NET callback. WakeDetectorState.cs scoped service: CheckSupportAsync, StartDetectionAsync, StopDetectionAsync. Settings.razor: opt-in toggle with privacy notice (browser speech service disclosure). Home.razor: reactive wake word status. **Background listening on locked screen/closed PWA is not supported and not promised.**

### Task03.08 — Device and task management
BrowserDeviceEndpoints.cs: GET /api/browser/devices (Agents()), GET /api/browser/tasks (RecentTasks(50)). Both require BrowserOwner auth and return Cache-Control: no-store. TaskCoordinator.RecentTasks(int max) added. BrowserApiClient: ListDevicesAsync, ListTasksAsync. Devices.razor and Tasks.razor: real data with loading/empty/error states. Codex gate unchanged.

| Deliverable | Status |
|---|---|
| `avatar-engine.js` | Rewritten — lifecycle fix; amplitude lip sync; facial animation; Three.js placeholders; unverified |
| `AvatarRenderer.cs` | Race condition fixed |
| `AvatarPortrait.razor` | Model-change detection + CancellationTokenSource |
| `voice-engine.js` | Amplitude timeline, getAudioTime, getAmplitudeAt, viseme message |
| `wake-detector.js` | Opt-in SpeechRecognition; Chrome/Edge only |
| `WakeDetectorState.cs` | Scoped service; opt-in; OnWakeWord callback |
| `BrowserDeviceEndpoints.cs` | GET /api/browser/devices + /api/browser/tasks |
| `Devices.razor`, `Tasks.razor` | Real data from Cloud API |
| Owner asset placement | Deferred — `three.module.min.js`, `three-gltf-loader.module.js`, `lumos-human-*.glb` |
| Browser WebGL execution | Implemented but unverified — static PNG fallback active |

## Task03.03 acceptance evidence (corrected 2026-12-28)

Ten post-completion corrections applied: model updated to `models/gemini-live-1`, voice library expanded to 30, WebSocket Origin enforcement added, session revocation detection added, cleanup timeout tuned, test URL-decode bug fixed. No new features; original avatar portraits unchanged.

| Criterion | Evidence/status |
|---|---|
| Existing baseline | Clean main 1a51e35; isolated restore/build; 406 prior tests pass |
| Brain Live layer | IGeminiLiveClientFactory/IGeminiLiveSession; GeminiLiveClientFactory/GeminiLiveSession; LiveProviderConfiguration/LiveSessionOptions in Lumos.Brain |
| Cloud voice gateway | VoiceSessionCoordinator (1-10 max, thread-safe); BrowserVoiceEndpoints (/api/browser/voice/session); VoiceProxy class; Origin enforcement; session revocation watch |
| Mobile voice layer | VoicePhase enum; VoiceState scoped service; JSInvokable callbacks; pcm-capture-processor.js; voice-engine.js |
| Config | config/gemini-live.json (models/gemini-live-1; 30 voices); LUMOS_LIVE_CONFIG env var; Verify-LiveVoice.ps1 |
| Security | API key server-only; mic requires explicit user action; no audio persistence; HTTPS enforcement; WebSocket Origin enforcement; session revocation terminates active voice sessions |
| .NET tests | **467 passed, 0 failed** (406 prior + 34 LiveProtocol + 14 VoiceSession + 11 VoiceGateway + 2 model/voice validation) |
| JS tests | 15 passed, 0 failed (9 prior + 6 voice-engine) |
| BUG-021 | Trusted cert OPEN; fix requires admin elevation; no bypass made |
| BUG-003 | ASP.NET Core runtime 10.0.15 patch deferred; no SDK/runtime change |
| Documentation | 5 new voice docs + existing docs updated including RUNBOOK/PROGRESS/PHASE_03/DEV_LOG/BUG_TRACKER/VOICE_SECURITY |
| Exit review | Owner trusted-cert setup, actual Chrome voice session, Verify-LiveVoice.ps1 -AllowApiCharges owner execution pending; no commit/push performed |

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
