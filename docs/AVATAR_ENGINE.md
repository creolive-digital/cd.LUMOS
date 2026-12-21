# Avatar engine — static foundation and future boundary

## Implemented now

AvatarPortrait(Choice:AvatarChoice, Size:PortraitSize) is the single portrait-rendering boundary. AvatarSelector emits only Male/Female; PreferenceStore owns nonsecret selection. MainLayout applies reduced motion. The portrait component uses explicit AvatarAssets import flags and exact owner-approved relative filenames; absent assets render a labeled geometric placeholder, and image error falls back without an error/retry loop. The DOM marks data-renderer="static". There is no animation engine, Three.js package, WebGL context, lip sync, eye tracking, audio analysis or microphone access.

No approved human image file was supplied in the repository. Asset import is deliberate and reviewed; use AVATAR_ASSET_SPEC, not unrelated portraits. These2D images do not contain a rig or morph targets.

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
