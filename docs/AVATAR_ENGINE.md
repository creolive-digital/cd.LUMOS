# Avatar engine — static foundation and future boundary

## Task03.03 voice integration note (2026-12-28)

`VoiceState` (Task03.03) manages the voice session lifecycle and exposes `VoicePhase` (Idle/Connecting/Ready/Listening/Thinking/Speaking/Error/Unavailable). Task03.04 added the routing: `AvatarPortrait.Phase` parameter accepts a nullable VoicePhase and forwards it to `AvatarRenderer.SetVoicePhaseAsync`, which maps it to avatar state strings. No avatar code was changed in Task03.03.

## Task03.04 implementation (2026-12-28)

`avatar-engine.js` (`wwwroot/js/avatar-engine.js`) implements the full `window.lumosAvatar` frozen API: `initialize`, `setState`, `setAudioTimeline`, `interrupt`, `resize`, `dispose`. The MODULE_PATHS frozen whitelist enforces that only `lumos-male-v1` and `lumos-female-v1` can map to GLB paths; any other reviewedModelId returns -1. Three.js is loaded via dynamic `import('./three.module.js')` and falls back to static (-1 handle) if unavailable. The GLTFLoader is loaded via `import('./three-gltf-loader.module.js')` for model loading; model load is best-effort and deferred asynchronously so the render loop starts immediately with an empty scene. Viseme playback drives `jawOpen`/`mouthClose` morph targets from a sorted timeline. WebGL context loss fires once and removes the renderer from the active map.

`AvatarRenderer.cs` (`src/Lumos.Mobile/Avatar/AvatarRenderer.cs`) is the C# adapter: `ReviewedAvatarModel` (None/LumosMaleV1/LumosFemaleV1), `AvatarRenderMode` (Static/WebGl), `AvatarViseme` record, and `AvatarRenderer : IAsyncDisposable`. Internal `ModelIds` and `PhaseStates` dictionaries map C# types to JS strings. All eight `VoicePhase` values map to known states (covered by 24 AvatarEngineTests).

`AvatarPortrait.razor` updated: static PNG branch preserved inside `@if (_renderer?.IsInitialized != true)` so the existing MobileFoundationTests assertions (`IsAvailable(Choice) && !_imageFailed`, `@onerror="ImageFailed"`) continue to pass. `data-renderer` is now dynamic (`"webgl"` when renderer is active, `"static"` otherwise). Three new parameters added: `Phase` (nullable VoicePhase), `ReducedMotion` (bool), `Model` (ReviewedAvatarModel).

**Deferred to owner asset import:** `three.module.js`, `three-gltf-loader.module.js`, and the two reviewed GLB files. No WebGL rendering occurs until these are manually placed in `wwwroot/js/` and `wwwroot/models/avatars/`.

## Implemented before Task03.04 (static foundation)

AvatarPortrait(Choice:AvatarChoice, Size:PortraitSize) is the single portrait-rendering boundary. AvatarSelector emits only Male/Female; PreferenceStore owns nonsecret selection. MainLayout applies reduced motion. The portrait component uses explicit AvatarAssets import flags and exact owner-approved relative filenames; absent assets render a labeled geometric placeholder, and image error falls back without an error/retry loop. The DOM marks data-renderer="static". There is no animation engine, Three.js package, WebGL context, lip sync, eye tracking, audio analysis or microphone access.

Both exact owner-approved PNGs are supplied and enabled; SHA256/1086×1448 verified2026-12-22 in regression tests and live browser DOM. They are used on Home, avatar selection and Settings without modifying bytes or appearance. Premium CSS presentation added: `.avatar-portrait` has a richer letterbox background (ambient blue-teal at the top quarter) and a `::after` vignette that blends the portrait edges into the navy background while keeping the face-area center transparent. `object-fit:contain` and `object-position:center` are preserved; no cropping or face clipping. Portraits are static2D images; no rig or morph targets. Use AVATAR_ASSET_SPEC for hashes/dimensions/import procedure; do not substitute identities.

## Implemented adapter API (Task03.04)

The module API described below is now implemented in `avatar-engine.js` and `AvatarRenderer.cs`. It is unverified in the browser pending Three.js/GLB asset placement.

- `initialize(host, reviewedModelId, reducedMotion, budgets)` → opaque integer handle (-1 = static fallback).
- `setState(handle, Idle|Listening|Thinking|Speaking|Executing)` → no authorization or tool execution.
- `setAudioTimeline(handle, bounded timestamped visemes)` and `interrupt(handle, sequenceId)` → synchronize playback and mouth reset.
- `resize(handle, viewport)` and `dispose(handle)` → release observers, animation frame, buffers, textures and WebGL resources.

Only reviewed local model IDs may map to GLB files; no model URLs supplied by AI/HTTP/user messages. No prompts/tokens/source/tasks passed into avatar JavaScript. The future C# adapter must own CancellationToken/lifetime, reject stale sequence IDs, bound frame/audio queues, stop on interruption/navigation and release resources. Authentication and tool authorization remain server concerns; “executing” is a visual projection of verified task evidence, never permission or proof.

~~~mermaid
flowchart TD
    Preferences[Validated UI preferences] --> Portrait[Current AvatarPortrait static boundary]
    Portrait --> Image[Approved static PNG or explicit placeholder]
    State[Future verified assistant/audio state] -.-> Adapter[Future disposable C# renderer adapter]
    Adapter -. JS interop .-> WebGL[Future reviewed Three.js/WebGL module]
    Assets[Reviewed rigged GLB and morph targets] -.-> WebGL
    Motion[Reduced-motion / capability / memory checks] -.-> Fallback[Static fallback]
    WebGL -. failures .-> Fallback
~~~

## Future acceptance requirements

Rigged GLB/glTF human models; facial morphs with viseme mouth shapes and jaw; independent eye blinking/gaze, subtle head motion and natural expressions. Audio clock, sequence IDs, interruption cancellation and silent/idle reset must be authoritative; do not animate from model text alone. Evaluate Sinhala/English timing/phoneme coverage against actual compatible voices; a generic viseme map is not proof of Sinhala quality. Respect reduced motion/system preference, tab visibility, background suspension, WebGL loss and unsupported hardware using the static fallback.

Target one active avatar, bounded render loop only while visible, shared mesh/materials where appropriate, capped device-pixel ratio and quality tiers. Never promise background rendering or wake listening on a closed/locked PWA. Performance budgets in AVATAR_ASSET_SPEC are proposed gates, not measurements. No paid streaming avatar service or production-ready3D asset is included.
