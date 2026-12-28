# Code Reference — Tasks 03.03–03.08

Phase 03 avatar, lip sync, facial animation, wake word, device/task management.

---

## Task03.03 — Gemini Live Voice

### Brain — `src/Lumos.Brain/`

#### `LiveProviderConfiguration` (class)
Path: `Gemini/Live/LiveProviderConfiguration.cs`  
Purpose: Validated configuration DTO for Gemini Live (JSON-deserialized; unknown members fail closed).  
Key properties: `Model` (safe model string), `AllowedVoices` (letters-only validated), `MaxConcurrentSessions` (1–10), `MaxSessionDurationSeconds` (60–900), `DefaultVoice`.  
Errors: Throws on unknown JSON keys; `SafeModel`/`SafeVoice` throw if validation fails.  
Tests: `LiveProtocolTests.CurrentProductionModelPassesValidation`, `FullVoiceLibraryPassesValidation`.

#### `IGeminiLiveClientFactory` / `GeminiLiveClientFactory` (interface + class)
Path: `Gemini/Live/GeminiLiveClientFactory.cs`  
Purpose: Creates Gemini Live WSS sessions; builds key-bearing URI via `SecretValue.BuildWebSocketUri` (key= query string never logged).  
Tests: `LiveProtocolTests`.

#### `IGeminiLiveSession` / `GeminiLiveSession` (interface + class)
Path: `Gemini/Live/GeminiLiveSession.cs`  
Purpose: Channel-backed receive loop; `ParseAndEnqueueEvent` decodes audio/interrupted/turnComplete/visemes events from Gemini Live WSS.  
Side effects: Queues `LiveEvent` records into an unbounded channel; caller must drain.  
Security: Never logs raw Gemini payloads.

#### `LiveSessionOptions` (record)
Path: `Gemini/Live/LiveSessionOptions.cs`  
Properties: `Voice`, `LanguageCode`, `SystemInstructions` (nullable).

### Cloud — `src/Lumos.Cloud/`

#### `VoiceSessionCoordinator` (class)
Path: `Browser/VoiceSessionCoordinator.cs`  
Purpose: Thread-safe bounded registry of active browser voice sessions. Enforces `MaxConcurrentSessions`.  
Methods: `TryStart(sessionId) → bool`, `Release(sessionId)`, `Dispose()`.  
Tests: `VoiceSessionCoordinatorTests` (concurrent stress, 50 workers, max=3).

#### `BrowserVoiceEndpoints` (static class)
Path: `Browser/BrowserVoiceEndpoints.cs`  
Purpose: Maps `GET /api/browser/voice/session` (WebSocket upgrade). Gates: HTTPS, BrowserOwner auth, coordinator capacity, Origin header enforcement.  
Session revocation: `WatchSessionAsync` polls `BrowserSessionStore.IsActive` at `SessionRevocationCheckInterval` (default 5 s; override for tests via `internal static`).  
Tests: `VoiceGatewayTests` (11 tests including Origin enforcement and session revocation).

#### `VoiceProxy` (class, internal)
Path: `Browser/VoiceProxy.cs`  
Purpose: Bidirectional pump between Browser WebSocket and Gemini Live WSS. Forced cancellation uses 500 ms `WaitAsync` after `Abort()`.

### Mobile — `src/Lumos.Mobile/`

#### `VoicePhase` (enum)
Path: `Voice/VoicePhase.cs`  
Values: `Idle`, `Connecting`, `Ready`, `Listening`, `Thinking`, `Speaking`, `Error`, `Unavailable`.

#### `VoiceState` (class, Scoped)
Path: `Voice/VoiceState.cs`  
Purpose: Blazor scoped service; manages `DotNetObjectReference`; exposes `JSInvokable` callbacks to voice-engine.js.  
Methods: `OnVoiceStateChanged(string phase)`, `OnVoiceError(string code)`, `OnVoiceVisemes(string json)` (Task03.05).  
Events: `StateChanged`, `ErrorReceived`, `VisemesReceived` (Task03.05).

#### `VoiceVisemeFrame` (record)
Path: `Voice/VoiceVisemeFrame.cs`  
Properties: `double TimeSeconds`, `string VisemeName`, `double Weight`.  
Added in Task03.05 to carry Gemini Live viseme events to the avatar renderer.

#### `voice-engine.js`
Path: `wwwroot/js/voice-engine.js`  
API: `window.lumosVoice` frozen — `start(url, voice, language, dotNetRef)`, `stop()`, `mute()`, `unmute()`, `getAudioTime()` (Task03.05), `getAmplitudeAt(t)` (Task03.05).  
Security: Mic requires explicit user action; no key/token; no audio persistence; no localStorage/sessionStorage.  
Task03.05 additions: `_amplitudeTimeline[]` bounded at 4096; `computeRms(floatData)`; amplitude entries in `schedulePcmPlayback`; `visemes` message type → `notifyState('OnVoiceVisemes', ...)`.

#### `pcm-capture-processor.js`
Path: `wwwroot/js/pcm-capture-processor.js`  
Purpose: AudioWorklet. Emits 4096-sample Float32 transferable chunks to voice-engine.js.

---

## Task03.04 — 3D Avatar Engine

### Mobile — `src/Lumos.Mobile/`

#### `ReviewedAvatarModel` (enum)
Path: `Avatar/AvatarRenderer.cs`  
Values: `Male`, `Female`.  
Security: Only these two model IDs map through MODEL_PATHS whitelist in avatar-engine.js.

#### `AvatarRenderMode` (enum)
Path: `Avatar/AvatarRenderer.cs`  
Values: `WebGL`, `StaticPng`.  
Purpose: Tracks whether the renderer is using WebGL or the PNG fallback.

#### `AvatarViseme` (record)
Path: `Avatar/AvatarRenderer.cs`  
Properties: `double TimeSeconds`, `string Name`, `double Weight`.

#### `AvatarRenderer` (class, implements IAsyncDisposable)
Path: `Avatar/AvatarRenderer.cs`  
Purpose: C# adapter for `window.lumosAvatar` JS API. Manages lifecycle, state, viseme timeline. Race condition fix: `DisposeAsync` nulls `_js` before returning; `InitializeAsync` checks `_js is null` after every await.  
Methods: `InitializeAsync(elementRef, model, reducedMotion)`, `SetStateAsync(VoicePhase)`, `SetAudioTimelineAsync(IReadOnlyList<AvatarViseme>)`, `InterruptAsync()`, `ResizeAsync()`, `DisposeAsync()`.

#### `AvatarPortrait.razor` (component)
Path: `Components/AvatarPortrait.razor`  
Parameters: `ReviewedAvatarModel Model`, `VoicePhase Phase`, `bool ReducedMotion`.  
Task03.04 additions: model-change detection (`_prevModel`), `CancellationTokenSource _disposeCts` for navigation cancellation, `OnAfterRenderAsync` lifecycle, `DisposeAsync`.

#### `avatar-engine.js`
Path: `wwwroot/js/avatar-engine.js`  
API: `window.lumosAvatar` frozen — `initialize(el, modelId, reducedMotion)`, `setState(handle, state)`, `setAudioTimeline(handle, frames)`, `interrupt(handle)`, `resize(handle)`, `dispose(handle)`.  
MODEL_PATHS whitelist: `lumos-male-v1 → /models/avatars/lumos-human-male-v1.glb`, `lumos-female-v1 → /models/avatars/lumos-human-female-v1.glb`. Frozen at IIFE open.  
Task03.04 lifecycle fix: `initialize()` awaits GLB load before appending canvas; returns -1 on failure.  
importmap: `{"imports":{"three":"/js/three.module.min.js"}}` resolves GLTFLoader bare specifier.

#### `three.module.min.js` (placeholder)
Path: `wwwroot/js/three.module.min.js`  
Owner replaces with Three.js r167+ ES module build (Install-ThreeJs.ps1).

#### `three-gltf-loader.module.js` (stub)
Path: `wwwroot/js/three-gltf-loader.module.js`  
Owner replaces with real GLTFLoader (Install-ThreeJs.ps1).

#### `Install-ThreeJs.ps1`
Path: `scripts/Install-ThreeJs.ps1`  
Purpose: Downloads Three.js r167+ from unpkg.com and patches GLTFLoader import paths.

---

## Task03.05 — Lip Synchronization

See `VoiceVisemeFrame` (above) and `voice-engine.js` amplitude additions (above).

#### `VoiceState.OnVoiceVisemes` (JSInvokable)
Path: `Voice/VoiceState.cs`  
Signature: `[JSInvokable] void OnVoiceVisemes(string json)`  
Purpose: Deserializes `VoiceVisemeFrame[]` and fires `VisemesReceived` event. Voice-engine delivers Gemini Live `type=visemes` payloads here.

---

## Task03.06 — Facial Animation

Entirely in `avatar-engine.js`. No new .NET public members.

**Blinking:** 2–7 s random intervals; 400 ms cycle; `eyeBlinkL`/`eyeBlinkR` morph targets.  
**STATE_MORPHS:** `{idle: {smile_L:0.08, smile_R:0.08}, listening: {browRaiseL:0.22, browRaiseR:0.22}, thinking: {browFrown:0.18}, speaking: {smile_L:0.05, smile_R:0.05}}`.  
**Lerp transitions:** α≈0.17 per 60 Hz frame; `reducedMotion` snaps immediately (α=1).

---

## Task03.07 — Hey Lumos Wake Word

#### `WakeDetectorState` (class, Scoped, implements IAsyncDisposable)
Path: `Voice/WakeDetectorState.cs`  
Purpose: Blazor scoped service; wraps `window.lumosWake` JS API. Opt-in only; never auto-starts.  
Methods: `CheckSupportAsync() → bool`, `StartDetectionAsync()`, `StopDetectionAsync()`.  
JSInvokable: `OnWakeWord(string phrase)` fires `WakeWordDetected`. `OnWakeDetectorError(string code)` sets `IsActive = false`.  
Events: `WakeWordDetected`, `Changed`.  
Security: Never calls `getUserMedia`; audio goes to browser's speech service (not LUMOS); Chrome/Edge only.

#### `wake-detector.js`
Path: `wwwroot/js/wake-detector.js`  
API: `window.lumosWake` frozen — `isSupported()`, `start(dotNetRef)`, `stop()`.  
WAKE_PATTERNS: `/\b(?:hey\s+lumos|hi\s+lumos|okay\s+lumos|ok\s+lumos)\b/i`.  
Security: No `getUserMedia`/`getDisplayMedia`; no credentials; never auto-invokes `lumosWake.start()`.

---

## Task03.08 — Device and Task Management

### Cloud — `src/Lumos.Cloud/`

#### `BrowserDeviceEndpoints` (static class)
Path: `Browser/BrowserDeviceEndpoints.cs`  
Endpoints:  
- `GET /api/browser/devices` — returns `BrowserDeviceList` (connected agents). Requires BrowserOwner auth. Cache-Control: no-store.  
- `GET /api/browser/tasks` — returns `BrowserTaskList` (up to 50 recent tasks). Requires BrowserOwner auth. Cache-Control: no-store.

#### `TaskCoordinator.RecentTasks` (method)
Path: `TaskCoordinator.cs`  
Signature: `internal TaskSnapshot[] RecentTasks(int max)`  
Purpose: Returns up to `max` recent tasks ordered by `CreatedAtUtc` descending. Lock-safe.

### Mobile — `src/Lumos.Mobile/`

#### `BrowserDeviceInfo` (record)
Path: `Auth/BrowserApiDtos.cs`  
Properties: `string DeviceId`, `int ProtocolVersion`, `DateTimeOffset ConnectedAtUtc`.  
JSON: `device_id`, `protocol_version`, `connected_at_utc`.

#### `BrowserDeviceList` (record)
Path: `Auth/BrowserApiDtos.cs`  
Properties: `BrowserDeviceInfo[] Devices`.

#### `BrowserTaskSummary` (record)
Path: `Auth/BrowserApiDtos.cs`  
Properties: `Guid TaskId`, `string Tool`, `string TargetDeviceId`, `string Status`, `DateTimeOffset CreatedAtUtc`, `DateTimeOffset ExpiresAtUtc`, `string? Output`, `string? ErrorCode`.

#### `BrowserTaskList` (record)
Path: `Auth/BrowserApiDtos.cs`  
Properties: `BrowserTaskSummary[] Tasks`.

#### `BrowserApiClient.ListDevicesAsync` (method)
Path: `Auth/BrowserApiClient.cs`  
Signature: `Task<BrowserDeviceList?> ListDevicesAsync(CancellationToken ct = default)`  
Purpose: GET /api/browser/devices; returns null on auth failure or error.

#### `BrowserApiClient.ListTasksAsync` (method)
Path: `Auth/BrowserApiClient.cs`  
Signature: `Task<BrowserTaskList?> ListTasksAsync(CancellationToken ct = default)`  
Purpose: GET /api/browser/tasks; returns null on auth failure or error.
