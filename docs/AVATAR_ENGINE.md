# Avatar engine — static foundation and future boundary

## Task03.03 voice integration note (2026-12-28)

`VoiceState` (Task03.03) manages the voice session lifecycle and exposes `VoicePhase` (Idle/Connecting/Ready/Listening/Thinking/Speaking/Error/Unavailable). The existing `AvatarPortrait` component is a visual seam; it currently renders static PNGs regardless of `VoicePhase`. Future Task03.04/03.05 will route `VoicePhase.Listening/Thinking/Speaking` to the reviewed GLB adapter for animated states and lip synchronization. No avatar code was changed in Task03.03.

## Implemented now

AvatarPortrait(Choice:AvatarChoice, Size:PortraitSize) is the single portrait-rendering boundary. AvatarSelector emits only Male/Female; PreferenceStore owns nonsecret selection. MainLayout applies reduced motion. The portrait component uses explicit AvatarAssets import flags and exact owner-approved relative filenames; absent assets render a labeled geometric placeholder, and image error falls back without an error/retry loop. The DOM marks data-renderer="static". There is no animation engine, Three.js package, WebGL context, lip sync, eye tracking, audio analysis or microphone access.

Both exact owner-approved PNGs are supplied and enabled; SHA256/1086×1448 verified2026-12-22 in regression tests and live browser DOM. They are used on Home, avatar selection and Settings without modifying bytes or appearance. Premium CSS presentation added: `.avatar-portrait` has a richer letterbox background (ambient blue-teal at the top quarter) and a `::after` vignette that blends the portrait edges into the navy background while keeping the face-area center transparent. `object-fit:contain` and `object-position:center` are preserved; no cropping or face clipping. Portraits are static2D images; no rig or morph targets. Use AVATAR_ASSET_SPEC for hashes/dimensions/import procedure; do not substitute identities.

## Future reviewed extension point (not implemented)

Keep page/preference/navigation independent of rendering. A future adapter can replace AvatarPortrait's static branch and own one disposable JS module/context attached to a bounded host element. Planned module API, not existing interop:

- initialize(host, reviewedModelId, reducedMotion, budgets) → opaque local renderer handle.
- setState(handle, Idle|Listening|Thinking|Speaking|Executing) → no authorization or tool execution.
- setAudioTimeline(handle, bounded timestamped visemes) and interrupt(handle, sequenceId) → synchronize playback and mouth reset.
- resize(handle, viewport) and dispose(handle) → release observers, animation frame, buffers, textures and WebGL resources.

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
