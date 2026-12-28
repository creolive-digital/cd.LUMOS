# Voice engine — JavaScript design

## Overview

`src/Lumos.Mobile/wwwroot/js/voice-engine.js` implements the browser-side voice session. It is an IIFE that exposes a single frozen API object: `window.lumosVoice`. The engine has no dependencies, no credentials, and makes no network requests other than the WebSocket connection it is explicitly handed.

## API surface

```javascript
window.lumosVoice = Object.freeze({ start, stop, mute, unmute });
```

| Method | Signature | Description |
|---|---|---|
| `start` | `(wsUrl, voice, language, dotNetRef) → Promise` | Initiates a session; resolves after `ready` |
| `stop` | `() → void` | Ends the session; harmless if no session active |
| `mute` | `() → void` | Suppresses PCM sends to WebSocket (mic track stays open) |
| `unmute` | `() → void` | Re-enables PCM sends |

`dotNetRef` is a `DotNetObjectReference` from `VoiceState.cs` for JS→.NET callbacks. It may be `null` in isolated tests.

## State machine

Matches `VoicePhase` enum in `src/Lumos.Mobile/Voice/VoicePhase.cs`:

```
Idle
  │  start() called
  ▼
Connecting  ──── OnVoiceConnecting() callback
  │  WebSocket open, start message sent, ready received
  ▼
Ready  ────────── getUserMedia + AudioWorklet setup
  │  worklet processing starts
  ▼
Listening  ──── OnVoiceListening() callback
  │  Gemini sends audio frames
  ▼
Speaking  ──── OnVoiceSpeaking() callback
  │  Audio drains or interruption event received
  ▼
Listening  (loop until session ends)
  │  ended / error
  ▼
Idle  ────────── OnVoiceSessionEnd(reason) callback

Error / Unavailable  (terminal; reached on session error or WS failure)
```

## WebSocket lifecycle

1. `new WebSocket(wsUrl)` — connection to Cloud `/api/browser/voice/session` (HTTPS required)
2. On `open`: sends `{"type":"start","voice":"Kore","language":"en-US"}` as text
3. Waits up to 20 seconds for `{"type":"ready"}` text message from Cloud
4. On `ready`: calls `getUserMedia({audio:true})` → creates `AudioContext` → loads pcm-capture-processor.js via `audioWorklet.addModule`
5. Session is now live; binary frames flow in both directions
6. On `{"type":"ended"}` or `{"type":"error"}`: cleanup and notify `.NET`
7. On `stop()`: sends `{"type":"end"}` text to Cloud, then cleans up

## AudioWorklet (capture)

`pcm-capture-processor.js` runs in the AudioWorklet thread:
- `chunkSize`: 4096 samples (≈85ms at 48kHz device rate)
- Accumulates incoming Float32 samples; on each full chunk posts `Float32Array` as a transferable back to the main thread via `port.postMessage`

In the main thread the worklet's `port.onmessage` handler:
1. Receives the `Float32Array` data
2. Calls `resampleToInt16(data, audioContext.sampleRate)` to downsample to 16kHz
3. Sends the resulting `Int16Array.buffer` as a binary WebSocket message (if not muted and WS is open)

## PCM resampling

```javascript
function resampleToInt16(floatSamples, fromRate) {
    if (fromRate === 16000) {
        // passthrough: just convert Float32 → Int16
    } else {
        // linear interpolation downsampling
        const ratio = fromRate / 16000;
        const outLen = Math.floor(floatSamples.length / ratio);
        // interpolate and clamp to Int16 range
    }
}
```

Example at 48kHz: ratio=3, outLen=floor(4096/3)=1365 Int16 samples → 2730 bytes sent per chunk.

See [AUDIO_STREAMING.md](AUDIO_STREAMING.md) for full format details.

## Playback scheduling

Cloud sends 16-bit PCM 24kHz frames as binary WebSocket messages. The engine schedules them for gapless playback:

```
binary message received
  │
  ▼
schedulePcmPlayback(pcmBuffer)
  │  creates AudioBuffer (24kHz, mono, Float32 from Int16 decode)
  │  creates BufferSource node, connects to destination
  │  starts at max(currentTime, _playHead)
  │  _playHead += buffer.duration
```

`_playHead` accumulates scheduled time to prevent gaps between consecutive audio segments. On interruption (`{"type":"interrupted"}`), `_playHead` is reset to 0 so the next audio starts immediately.

## DotNet interop callbacks

Called via `dotNetRef.invokeMethodAsync(name, ...args)`. The corresponding `[JSInvokable]` methods are on `VoiceState.cs`:

| Callback | Trigger |
|---|---|
| `OnVoiceConnecting` | WebSocket open |
| `OnVoiceListening` | ready received; also after turn_complete or interrupted |
| `OnVoiceSpeaking` | First audio binary frame received from Cloud |
| `OnVoiceSessionEnd(reason)` | Session ended; `reason` is `"user_stopped"`, `"session_complete"`, or `"error"` |

If `dotNetRef` is null (test context), callbacks are skipped silently.

## Mute / unmute

`mute()` sets an internal `_muted` flag. The worklet message handler checks this flag before calling `ws.send(binaryFrame)`. The microphone track and AudioWorklet remain active while muted — only the WebSocket send is suppressed. `unmute()` clears the flag; subsequent chunks are forwarded immediately.

The microphone track (`stream.getTracks().forEach(t => t.stop())`) is released only on `stop()` or session end, not on mute.

## Security contract

The engine source contains a security comment:

> "No credentials, API keys, or persistent audio storage. Microphone requires explicit user action..."

Enforced properties:
- No `localStorage.setItem`, `sessionStorage.*`, `IndexedDB`, or `Cache` writes
- No `getDisplayMedia` (screen capture)
- No hardcoded credential references
- `getUserMedia` is called only inside the `start()` flow — which the browser can only trigger from an explicit user gesture
- The engine never automatically reconnects after session end

## Related documents

- [AUDIO_STREAMING.md](AUDIO_STREAMING.md) — PCM formats, resampling math, buffer design
- [VOICE_SECURITY.md](VOICE_SECURITY.md) — security constraints
- [VOICE_API_CONTRACTS.md](VOICE_API_CONTRACTS.md) — exact protocol messages
