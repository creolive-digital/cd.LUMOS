# Mobile PWA — Task03.01

## Phase 04 — Memory and conversation history UI (2026-12-28)

New pages added to the Blazor WASM PWA:

**`Pages/Memory.razor`** — route `/memory`
- Requires `AuthorizeView` (BrowserOwner session)
- Category filter chips: All / Fact / Preference / Project / Decision / Goal / Reminder / Summary
- Keyword search (calls `GET /api/browser/memory/search?q=...`)
- Memory card list: content, category badge, confirmed/pending badge, source, timestamps, Edit/Delete
- Pending suggestions section: Approve / Reject buttons
- Memory enable/disable toggle (calls `PUT /api/browser/profile`)
- Storage count indicator

**`Pages/ConversationHistory.razor`** — route `/history`
- Requires `AuthorizeView`
- Paginated conversation list ordered by most recent
- Keyword search
- Rename conversation (inline edit)
- Delete conversation (with cascade)

**`Pages/Settings.razor`** additions:
- Profile section: DisplayName, PreferredLanguage, ResponseStyle, TimeZoneId
- Data & Privacy section: ConversationRetentionDays, memory enable/disable toggle, memory export link

**Service worker:** `/api/browser/memory/*`, `/api/browser/history/*`, `/api/browser/profile/*` are all excluded from service worker caching (dynamic auth API pattern). No private data cached offline.

**Navigation:** Memory and ConversationHistory pages added to nav menu.

## Task03.03 voice integration (2026-12-28)

Task03.03 adds a Blazor voice service and JavaScript voice engine to the existing authenticated browser shell.

New Mobile source files:
- `src/Lumos.Mobile/Voice/VoicePhase.cs` — `VoicePhase` enum: Idle/Connecting/Ready/Listening/Thinking/Speaking/Error/Unavailable
- `src/Lumos.Mobile/Voice/VoiceState.cs` — scoped Blazor service; `StartAsync`, `StopAsync`, `Mute`, `Unmute`; JSInvokable callbacks
- `src/Lumos.Mobile/wwwroot/js/voice-engine.js` — `window.lumosVoice` frozen API; WS lifecycle; PCM resample; gapless playback
- `src/Lumos.Mobile/wwwroot/js/pcm-capture-processor.js` — AudioWorklet processor; 4096-sample chunks; Float32 transferable

Voice requires:
- HTTPS (same LUMOS_BROWSER_PORT HTTPS as Task03.02)
- Valid browser session cookie
- Cloud running with LUMOS_LIVE_CONFIG set
- Trusted localhost cert (BUG-021 OPEN — owner must run `dotnet dev-certs https --trust`)

No new project references. Zero Mobile→Cloud static reference maintained. Service worker cache exclusions cover all `/api/browser/voice/*` paths. No audio is cached, stored, or replayed offline.

## Day09 current boundary

Day09 adds conversation list/open/delete controls and fixes concrete auth-provider DI. The browser surface requires enabled HTTPS and validated server-only credentials. Browser tools remain disabled. Actual Chrome verification is blocked by missing trusted localhost TLS; see RUNBOOK and PROGRESS.

## Task03.01 final avatar integration — 2026-12-22

Both exact owner PNGs verified and enabled. Original SHA256/1086×1448 dimensions confirmed by regression tests. Home, /avatars and Settings render shared `AvatarPortrait` with `object-fit:contain`; no image pixels modified. Premium CSS treatment added (see UI_DESIGN_SYSTEM): `.assistant-panel` ambient glow, `.avatar-portrait` richer letterbox background, `::after` vignette (z-index:1, pointer-events:none) blending portrait edges into navy; captions z-index:2. `object-fit:contain/object-position:center` and all accessibility attributes preserved; browser-verified objectFit=contain/filter=none/transform=none/opacity=1. Service worker `shellFiles` already contained both PNG paths; no worker change required. Actual final build0 warnings/errors37.2s; 365 .NET tests pass11s; 9 Node shell tests pass; Chrome 10/10 published assertion groups pass, 0 console errors; both PNGs cached and verified offline. Seven actual-portrait screenshots in docs/images/task0301. The original 363-test placeholder checkpoint below remains historical.

## Architecture and official research

A standalone Microsoft.NET.Sdk.BlazorWebAssembly net10.0 project runs C# components in the browser. It is a separate local static application, not hosted inside Cloud and not a Blazor Server circuit. No production project reference, HttpClient, authentication service or backend configuration is registered. Existing six projects are preserved. Tests compile-link the actual pure preference/asset source to test it without referencing the WASM executable.

SDK10.0.404 exposes dotnet new blazorwasm --pwa --empty --framework net10.0. The .NET10 [Microsoft PWA documentation](https://learn.microsoft.com/en-us/aspnet/core/blazor/progressive-web-app/?view=aspnetcore-10.0) and [hosting documentation](https://learn.microsoft.com/en-us/aspnet/core/blazor/?view=aspnetcore-10.0) were checked on2026-12-21. The implementation follows the published-versus-development worker split and verifies the published result separately. The two direct Microsoft packages are10.0.16, not the vulnerable10.0.15 selected initially by the installed template. No third-party browser package or CDN/font was added.

~~~mermaid
flowchart LR
    Browser[Isolated local browser] --> UI[Lumos.Mobile WASM and Razor]
    UI --> Prefs[Scoped validated preference store]
    Prefs --> JS[Two fixed JavaScript storage functions]
    JS --> Storage[Three nonsecret local preferences]
    UI --> Avatar[Static portrait or explicit placeholder]
    Browser --> Worker[Publish-only service worker]
    Worker --> Cache[Integrity-listed public application shell]
    Future[Future reviewed same-origin HTTPS session boundary] -. Task03.02 .-> Cloud[Existing loopback Cloud]
    Cloud <-->|Existing authenticated SignalR| Agent[Existing Agent]
    Agent --> Gate[Codex isolation gate OPEN and generation disabled]
~~~

The dotted Cloud path is a future architecture, not an implemented network connection.

## Screens, routes and honest states

| Route | Component | Current behavior |
|---|---|---|
|/|Pages/Home.razor|Selected static portrait/placeholder, disconnected preview, inactive waveform, disabled mic, local navigation|
|/onboarding|Pages/Onboarding.razor|Welcome, approved branding, avatar/install guidance; initial HTML also provides a loading splash|
|/avatars|Pages/Avatars.razor|Male/female nonsecret choice, persistence status, continue link|
|/chat|Pages/Chat.razor|Empty conversation and disabled composer; no text submitted/stored|
|/devices|Pages/Devices.razor|Unknown device status/not connected; no fabricated list|
|/tasks|Pages/Tasks.razor|No task data loaded; no claimed execution|
|/approvals|Pages/Approvals.razor|No approval data loaded; cannot authorize/cancel anything|
|/settings|Pages/Settings.razor|Avatar/language/motion; unavailable audio; install guidance|
|/login|Pages/Login.razor|Information shell, disabled sign-in, no credential fields/session grant|
|/not-found and unknown client routes|Pages/NotFound.razor|Accessible local home recovery|

App Router/RouteView handle navigation and focus h1. MainLayout owns one subscription to scoped PreferenceStore, initializes after first render, shows LoadingState, wraps views in ErrorBoundary/ErrorState and unsubscribes/cancels on disposal. There is no global conversation/device/task/auth state. Installation instructions are informative, never a simulated successful install. No beforeinstallprompt assumption or camera/microphone permission request.

## Preference flow

~~~mermaid
sequenceDiagram
    participant UI as MainLayout / Settings
    participant Store as PreferenceStore
    participant JS as lumosPreferences
    participant Disk as Browser localStorage
    UI->>Store: InitializeAsync(lifetime cancellation)
    Store->>JS: read()
    JS->>Disk: getItem(fixed versioned UI key)
    Disk-->>Store: bounded untrusted JSON or unavailable
    Store->>Store: Decode closed schema or defaults
    Store-->>UI: Changed / validated appearance
    UI->>Store: UpdateAsync(exact appearance values)
    Store->>Store: Validate and serialize through gate
    Store->>JS: write(bounded JSON)
    JS->>Disk: setItem(fixed key only)
    JS-->>Store: success or false
    Store-->>UI: In-memory state plus explicit persistence status
~~~

Format key lumos.ui-preferences.v1 has exactly version:1, avatar:Male|Female, language:English|Sinhala|Mixed and reducedMotion:boolean. Maximum256 UTF-16 characters, JSON depth2, no extra/duplicate fields or numeric enum strings. Default Female/English/false; system reduced motion applies independently in CSS. Corrupt storage is not echoed/logged or automatically erased. Denied reads/writes fall back to this tab's memory. Updates are serialized by SemaphoreSlim; only the last completed valid state persists. Caller cancellation propagates. No cross-tab synchronization, encryption, account synchronization or authentication meaning. The language setting is a preference; this task's UI remains English.

## Installation and caching

Manifest id/start_url/scope "/" and standalone display; navy theme/background. Icon references the1254-square original approved PNG copied byte-for-byte. It is not advertised as maskable; automatic crop acceptance and physical installed appearance require owner device testing. No identity replacement or image resizing was performed.

Development at http://127.0.0.1:5180 registers a worker with no fetch/cache interception. Release publish uses service-worker.published.js and generated hash/version manifest. The test-only Node host serves that output on127.0.0.1:5181 with no API and denied microphone/camera permissions.

Worker install precaches only explicit public shell filenames and reviewed _framework resource extensions that also appear in the build manifest. Requests use integrity and credentials:omit. API/auth/config/private JSON, unknown runtime data, external origins, queries, non-GET and Authorization-bearing requests are not intercepted or cached. Navigations to the fixed public UI routes receive cached index.html. No runtime response writes, background sync, API queue or request replay exists. Unknown routes can show NotFound online; offline fallback is limited to the declared app routes. Avatar import filenames are allowed only if they actually occur in the build manifest.

Versioned lumos-shell- caches are installed atomically; activation removes only older LUMOS shell versions. No skipWaiting/clients.claim forces an update into an active tab. Close all tabs/installed windows, reopen online, then confirm the updated version. Old tabs may continue displaying an older shell until closed. The browser may evict offline storage; initial online load and successful installation are prerequisites. Future session/API work must re-review this cache policy and clear any newly introduced private runtime state on logout; none is implemented now.

Android/desktop: use browser installation UI if offered. iOS: Safari Share → Add to Home Screen where supported. Loopback is a local development secure-context exception in compatible browsers, not a mobile network/TLS deployment. A phone's127.0.0.1 is the phone itself. No LAN listener/CORS or public hosting was enabled.

## Verification and limitations

Actual Task03.01 evidence on2026-12-21: baseline320/320 passed; expanded363/363 passed,0 failed/skipped16s; complete build0 warnings/errors12.86s and successful Release publish;9 Node worker/storage tests pass. Installed Chrome159.0.8154.113 development9/published10 assertion groups pass, zero console errors/unhandled exceptions.223 development and54 published unique observed HTTP page-request URLs stayed on their respective local origins, with no API/agentHub request. Published worker control, public-only cache inventory, normal network-offline reload and deep Settings render were actually verified.

Agent visual inspection: actual [desktop](images/task0301/home-desktop.png), [390x844 phone viewport](images/task0301/home-mobile.png), [844x390 landscape](images/task0301/home-landscape.png) and [Settings](images/task0301/settings-mobile.png) screenshots reviewed; portrait phone mic sits above bottom navigation. These are headless viewport captures, not physical phones. Owner UI/keyboard/assistive-technology/installation/real-device review remains pending via RUNBOOK checklist. The original foundation checkpoint used placeholders; current asset-import framing evidence follows separately below. No3D performance or physical-device certification is claimed.

Use [RUNBOOK](RUNBOOK.md) for exact build, dev/published startup, browser test and owner manual checklist. xUnit tests cover real preference logic, corruption/validation, serialized updates, storage errors/cancellation, exact assets/manifest, routes and frontend boundaries. Node9 tests execute actual JavaScript in synthetic browser/Cache API environments. Verify-MobileBrowser.mjs uses installed headless Chrome with a fresh repo-local profile and only SystemRoot/TEMP/TMP child environment; it does not attach to the owner's browser or invoke a live provider. It records actual DOM/route/preference/keyboard/viewport/manifest/network/offline evidence and screenshots. See DEV_LOG for actual results; installation and phone certification are separate.

No physical Android/iOS testing, universal installation claim, measured production 3D performance, live auth/chat/audio/PC operations or background listening. wasm-tools optional native optimization was not installed; SDK publish reported its recommendation. The unchanged original logo is1,369,428 bytes; performance optimization of branding requires reviewed derivative assets. Public WASM is inspectable; never add secret-bearing configuration/source. Full public API/component/JS/script catalog: [CODE_REFERENCE_TASK_0301](CODE_REFERENCE_TASK_0301.md).
