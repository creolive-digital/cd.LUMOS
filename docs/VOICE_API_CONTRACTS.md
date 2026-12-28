# Voice API contracts

## Browser ↔ Cloud WebSocket

Endpoint: `wss://127.0.0.1:{browserPort}/api/browser/voice/session`
Authentication: `lumos-session` HttpOnly cookie (same as text conversation)
Protocol: text frames for JSON control messages; binary frames for raw PCM audio

### Browser → Cloud (text)

#### start

Sent after WebSocket open. Cloud waits up to 15 seconds for this message.

```json
{ "type": "start", "voice": "Kore", "language": "en-US" }
```

| Field | Type | Constraint |
|---|---|---|
| `type` | string | must be `"start"` |
| `voice` | string | must be in `AllowedVoices` (Puck, Charon, Kore, Fenrir, Aoede) |
| `language` | string | BCP-47 language tag (e.g. `"en-US"`, `"si"`) |

#### end

Signals end of user's audio turn. Cloud forwards `realtimeInput.audioStreamEnd` to Gemini.

```json
{ "type": "end" }
```

### Cloud → Browser (text)

#### ready

Sent after Gemini `setupComplete` is received. Browser may now send audio.

```json
{ "type": "ready" }
```

#### turn_complete

Sent when Gemini signals `serverContent.turnComplete: true`. Browser can send audio for the next turn.

```json
{ "type": "turn_complete" }
```

#### interrupted

Sent when Gemini signals `serverContent.interrupted: true`. Browser should discard any buffered audio playback.

```json
{ "type": "interrupted" }
```

#### ended

Sent when the session completes normally or due to an unrecoverable condition. Cloud closes the WebSocket after sending this message.

```json
{ "type": "ended", "reason": "session_complete" }
{ "type": "ended", "reason": "error" }
```

#### error

Sent when session creation fails (before `ready`). Cloud closes the WebSocket after sending this message.

```json
{ "type": "error", "code": "auth_failed" }
{ "type": "error", "code": "provider_unavailable" }
{ "type": "error", "code": "setup_failed" }
{ "type": "error", "code": "capacity_exceeded" }
```

| Code | Cause |
|---|---|
| `auth_failed` | `GeminiLiveClientFactory.CreateSessionAsync` returned `AuthenticationFailed` |
| `provider_unavailable` | returned `ProviderUnavailable` |
| `setup_failed` | returned `InvalidSetup` |
| `capacity_exceeded` | `VoiceSessionCoordinator.TryStart` returned false |

### Browser → Cloud (binary)

Raw 16-bit PCM, 16kHz, mono, little-endian. No framing header. Cloud forwards directly to Gemini after base64-encoding.

### Cloud → Browser (binary)

Raw 16-bit PCM, 24kHz, mono, little-endian. No framing header. Cloud sends the base64-decoded bytes from Gemini `inlineData` directly.

## HTTP pre-upgrade status codes

| Condition | Status |
|---|---|
| Request arrives over HTTP (not HTTPS) | 403 Forbidden |
| No valid `lumos-session` cookie | 401 Unauthorized |
| Valid session but not a WebSocket upgrade | 400 Bad Request |
| At `MaxConcurrentSessions` capacity | 503 Service Unavailable |
| `LUMOS_LIVE_CONFIG` not set / factory not registered | 503 Service Unavailable |
| WebSocket upgrade accepted | 101 Switching Protocols |

## Cloud ↔ Gemini Live WebSocket

Endpoint: `wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent?key={apiKey}`

API key appended by `SecretValue.BuildWebSocketUri`. Never exposed to browser.

### Cloud → Gemini (setup — first message)

```json
{
  "setup": {
    "model": "models/gemini-2.0-flash-live-001",
    "generationConfig": {
      "responseModalities": ["AUDIO"],
      "speechConfig": {
        "voiceConfig": { "prebuiltVoiceConfig": { "voiceName": "Kore" } },
        "languageCode": "en-US"
      }
    },
    "realtimeInputConfig": { "automaticActivityDetection": { "disabled": false } }
  }
}
```

Optional `systemInstruction` field added when `LiveProviderConfiguration.SystemInstruction` is set:

```json
{
  "setup": {
    ...
    "systemInstruction": { "parts": [{ "text": "Be concise." }] }
  }
}
```

### Gemini → Cloud (setup confirmation)

```json
{ "setupComplete": {} }
```

### Cloud → Gemini (audio input)

```json
{
  "realtimeInput": {
    "audio": {
      "data": "<base64-encoded Int16 LE PCM>",
      "mimeType": "audio/pcm;rate=16000"
    }
  }
}
```

### Cloud → Gemini (end of turn)

```json
{ "realtimeInput": { "audioStreamEnd": true } }
```

### Gemini → Cloud (audio output)

```json
{
  "serverContent": {
    "modelTurn": {
      "parts": [{ "inlineData": { "data": "<base64 PCM>", "mimeType": "audio/pcm;rate=24000" } }]
    }
  }
}
```

### Gemini → Cloud (turn complete)

```json
{ "serverContent": { "turnComplete": true } }
```

### Gemini → Cloud (interrupted)

```json
{ "serverContent": { "interrupted": true } }
```

## Enumerations

### VoicePhase (Mobile — `src/Lumos.Mobile/Voice/VoicePhase.cs`)

| Value | Meaning | Trigger |
|---|---|---|
| `Idle` | No session | Initial state; after `OnVoiceSessionEnd` |
| `Connecting` | WebSocket connecting | On `start()` call |
| `Ready` | Gemini setup complete | On `ready` message received |
| `Listening` | Mic active, waiting for user | After `ready`, after `turn_complete`, after `interrupted` |
| `Thinking` | User ended turn, Gemini processing | After `end` sent (optional intermediate state) |
| `Speaking` | Gemini audio playing | On first binary audio frame from Cloud |
| `Error` | Session error | On `error` control message or WS error |
| `Unavailable` | No live factory configured | When `IGeminiLiveClientFactory.IsConfigured == false` |

### LiveSessionStatus (Brain — `src/Lumos.Brain/Live/GeminiLiveClient.cs`)

| Value | Meaning |
|---|---|
| `Connected` | Session created successfully |
| `AuthenticationFailed` | API key invalid or rejected |
| `ProviderUnavailable` | Gemini service unreachable |
| `InvalidSetup` | Setup message rejected by Gemini |

### LiveServerEventType (Brain — `src/Lumos.Brain/Live/GeminiLiveClient.cs`)

| Value | Meaning | JSON source |
|---|---|---|
| `Audio` | PCM audio frame from Gemini | `serverContent.modelTurn.parts[].inlineData` |
| `TurnComplete` | Gemini finished its turn | `serverContent.turnComplete: true` |
| `Interrupted` | Gemini interrupted mid-turn | `serverContent.interrupted: true` |

## WebSocket close codes

| Code | Meaning |
|---|---|
| 1000 (Normal Closure) | Clean session end after `ended` message |

Cloud sends `ended` as a text frame, then initiates WebSocket close with status 1000. The browser should echo the close handshake.

## Related documents

- [GEMINI_LIVE.md](GEMINI_LIVE.md) — Gemini Live API and BFF architecture
- [VOICE_ENGINE.md](VOICE_ENGINE.md) — JavaScript engine and state machine
- [AUDIO_STREAMING.md](AUDIO_STREAMING.md) — PCM binary format details
- [VOICE_SECURITY.md](VOICE_SECURITY.md) — security constraints
