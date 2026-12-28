# Gemini Live API integration

## What is Gemini Live

Gemini Live is Google's bidirectional audio streaming API. It uses a persistent WebSocket connection to exchange real-time audio frames with a Gemini model. The browser never connects to Gemini directly — LUMOS uses a Backend-For-Frontend (BFF) proxy in Lumos.Cloud to keep the API key server-side.

## BFF architecture

```
Browser (WASM)
    │  wss://127.0.0.1:5141/api/browser/voice/session
    │  (session cookie, same origin, HTTPS only)
    ▼
Lumos.Cloud  ─── BrowserVoiceEndpoints.cs / VoiceProxy
    │  wss://generativelanguage.googleapis.com/ws/...BidiGenerateContent?key={apiKey}
    │  (API key resolved from LUMOS_GEMINI_KEY_* server-side, never to browser)
    ▼
Gemini Live WSS
```

The browser sends and receives raw PCM frames over binary WebSocket messages. Control messages (start, end, ready, turn_complete, etc.) are JSON text frames. The API key is appended to the Gemini WSS URL as a query parameter by `SecretValue.BuildWebSocketUri` and exists only in Cloud process memory.

## Provider configuration

Set `LUMOS_LIVE_CONFIG` to the absolute path of `config/gemini-live.json` before starting Cloud. Cloud reads and validates the file once at startup; restart required after changes. If the variable is absent or the file is invalid, the voice factory is not registered and all voice endpoint requests return 503.

```json
{
  "model": "models/gemini-2.0-flash-live-001",
  "credentialReference": "LUMOS_GEMINI_KEY_01",
  "maxConcurrentSessions": 2,
  "maxSessionDurationSeconds": 900,
  "allowedVoices": ["Puck", "Charon", "Kore", "Fenrir", "Aoede"],
  "defaultVoice": "Kore",
  "systemInstruction": null
}
```

Field constraints enforced by `LiveProviderConfiguration.Validate()`:

| Field | Constraint |
|---|---|
| `model` | Must start `models/gemini-` and contain only URL-safe characters |
| `credentialReference` | Non-empty string; resolved from Process then User env scope at session time |
| `maxConcurrentSessions` | 1–10 |
| `maxSessionDurationSeconds` | 60–900 |
| `allowedVoices` | Non-empty; each entry letters only |
| `defaultVoice` | Letters only; must be in `allowedVoices` |
| `systemInstruction` | Optional; max 4096 characters |

Unknown JSON fields fail deserialization (`JsonUnmappedMemberHandling.Disallow`).

## Gemini Live protocol messages

### Client → Gemini (setup)

Sent once immediately after WebSocket connect:

```json
{
  "setup": {
    "model": "models/gemini-2.0-flash-live-001",
    "generationConfig": {
      "responseModalities": ["AUDIO"],
      "speechConfig": {
        "voiceConfig": {
          "prebuiltVoiceConfig": { "voiceName": "Kore" }
        },
        "languageCode": "en-US"
      }
    },
    "realtimeInputConfig": {
      "automaticActivityDetection": { "disabled": false }
    }
  }
}
```

If `systemInstruction` is set in config, a `systemInstruction.parts[].text` field is included.

### Server → Client (setup confirmation)

```json
{ "setupComplete": {} }
```

Cloud waits for `setupComplete` before sending `{"type":"ready"}` to the browser. If not received within the connection timeout, the session fails.

### Client → Gemini (audio input)

```json
{
  "realtimeInput": {
    "audio": {
      "data": "<base64-encoded 16-bit PCM 16kHz mono little-endian>",
      "mimeType": "audio/pcm;rate=16000"
    }
  }
}
```

### Client → Gemini (end of turn)

```json
{ "realtimeInput": { "audioStreamEnd": true } }
```

### Server → Client (audio output)

```json
{
  "serverContent": {
    "modelTurn": {
      "parts": [{ "inlineData": { "data": "<base64 PCM 24kHz>", "mimeType": "audio/pcm;rate=24000" } }]
    }
  }
}
```

### Server → Client (turn complete)

```json
{ "serverContent": { "turnComplete": true } }
```

### Server → Client (interrupted)

```json
{ "serverContent": { "interrupted": true } }
```

## Session lifecycle

```
Cloud connects to Gemini WSS
  │
  ├─ sends setup message
  │
  ◀─ receives setupComplete
  │
Cloud sends {"type":"ready"} to browser
  │
  ◀── Browser sends binary PCM 16kHz frames
  │
  ──► Cloud forwards as realtimeInput.audio to Gemini
  │
  ◀── Gemini sends audio/turnComplete/interrupted
  │
  ──► Cloud forwards to browser (binary PCM or JSON)
  │
  ◀── Browser sends {"type":"end"}
  │
  ──► Cloud sends audioStreamEnd to Gemini
  │
Cloud sends {"type":"ended","reason":"session_complete"} and closes
```

## Known limitations

- Maximum session duration: 900 seconds (enforced by `MaxSessionDurationSeconds`; Gemini may also enforce its own limit).
- VAD: `automaticActivityDetection.disabled: false` — Gemini controls voice activity detection; there is no manual override in the current implementation.
- No audio reconnect: session errors require a new start from the browser.
- Concurrent sessions: bounded by `MaxConcurrentSessions` (1–10); 503 returned when at capacity.
- Trusted dev certificate required for browser testing (BUG-021 — OPEN; see VOICE_SECURITY.md).

## Related documents

- [VOICE_API_CONTRACTS.md](VOICE_API_CONTRACTS.md) — exact browser↔cloud and cloud↔Gemini message contracts
- [VOICE_SECURITY.md](VOICE_SECURITY.md) — security constraints and invariants
- [VOICE_ENGINE.md](VOICE_ENGINE.md) — JavaScript voice engine design
- [AUDIO_STREAMING.md](AUDIO_STREAMING.md) — PCM formats, resampling, and buffer design
