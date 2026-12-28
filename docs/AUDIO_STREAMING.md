# Audio streaming — PCM formats and buffer design

## Format summary

| Direction | Sample rate | Bit depth | Channels | Byte order | Transport |
|---|---|---|---|---|---|
| Browser → Cloud → Gemini (input) | 16kHz | 16-bit signed | Mono | Little-endian | Binary WS frames → base64 JSON |
| Gemini → Cloud → Browser (output) | 24kHz | 16-bit signed | Mono | Little-endian | base64 JSON → binary WS frames |

## Capture pipeline

```
Microphone (device rate — typically 48kHz or 44.1kHz)
  │
  ▼  MediaStreamSource.connect(AudioWorkletNode)
AudioWorklet thread  (pcm-capture-processor.js)
  │  chunkSize = 4096 Float32 samples
  │  accumulates until full chunk, then port.postMessage(Float32Array, [buffer])
  ▼
Main thread  (voice-engine.js, port.onmessage)
  │
  ▼  resampleToInt16(floatSamples, fromRate)
16-bit PCM Int16Array  (16kHz)
  │
  ▼  ws.send(int16array.buffer)
Cloud WebSocket  →  base64 JSON  →  Gemini Live
```

## AudioWorklet details

`pcm-capture-processor.js` is registered as the `pcm-capture-processor` worklet name. It is loaded via `audioWorklet.addModule('js/pcm-capture-processor.js')`.

- Input: Float32Array samples from the browser's audio pipeline at the device native rate
- Chunk size: 4096 samples
- At 48kHz: one chunk ≈ 85.3ms of audio
- Transfer mechanism: `Float32Array` posted as a [transferable](https://developer.mozilla.org/en-US/docs/Web/API/Web_Workers_API/Transferable_objects) — zero-copy hand-off to main thread

## Resampling algorithm

`resampleToInt16(floatSamples, fromRate)` in voice-engine.js:

```
if fromRate == 16000:
    output = floatSamples.map(s => clamp(s * 32767, -32768, 32767))
else:
    ratio = fromRate / 16000
    outLen = floor(floatSamples.length / ratio)
    for i in 0..outLen-1:
        srcPos = i * ratio
        lo = floor(srcPos)
        hi = min(lo + 1, floatSamples.length - 1)
        t = srcPos - lo
        sample = floatSamples[lo] * (1 - t) + floatSamples[hi] * t
        output[i] = clamp(sample * 32767, -32768, 32767)
```

### Example: 48kHz → 16kHz

```
Input:  4096 Float32 samples at 48kHz
ratio:  48000 / 16000 = 3
outLen: floor(4096 / 3) = 1365
Output: 1365 Int16 samples
Bytes:  1365 × 2 = 2730
```

### Example: 44.1kHz → 16kHz

```
Input:  4096 Float32 samples at 44100Hz
ratio:  44100 / 16000 = 2.75625
outLen: floor(4096 / 2.75625) = 1486
Output: 1486 Int16 samples
Bytes:  1486 × 2 = 2972
```

## Gemini input encoding

Before sending to Gemini, Cloud base64-encodes the raw binary PCM bytes:

```json
{
  "realtimeInput": {
    "audio": {
      "data": "<base64(16-bit PCM 16kHz little-endian)>",
      "mimeType": "audio/pcm;rate=16000"
    }
  }
}
```

The binary WebSocket frame from the browser is forwarded as-is after base64 encoding. No additional framing or headers are added to the PCM data.

## Gemini output decoding

Cloud receives:

```json
{
  "serverContent": {
    "modelTurn": {
      "parts": [{ "inlineData": { "data": "<base64 PCM>", "mimeType": "audio/pcm;rate=24000" } }]
    }
  }
}
```

Cloud base64-decodes the `data` field and sends the raw bytes as a binary WebSocket message to the browser. The browser's `schedulePcmPlayback` treats every binary message as a 16-bit PCM 24kHz buffer.

## Playback buffering

```javascript
function schedulePcmPlayback(pcmBuffer) {
    // Decode Int16 PCM to Float32 for AudioContext
    const int16 = new Int16Array(pcmBuffer);
    const float32 = Float32Array.from(int16, s => s / 32768);
    
    const audioBuffer = audioCtx.createBuffer(1, float32.length, 24000);
    audioBuffer.getChannelData(0).set(float32);
    
    const source = audioCtx.createBufferSource();
    source.buffer = audioBuffer;
    source.connect(audioCtx.destination);
    
    const when = Math.max(audioCtx.currentTime, _playHead);
    source.start(when);
    _playHead = when + audioBuffer.duration;
}
```

`_playHead` ensures consecutive audio segments are scheduled back-to-back with no silence gaps, even if PCM frames arrive faster than real time.

## Interruption handling

When Cloud receives `serverContent.interrupted: true` from Gemini, it sends `{"type":"interrupted"}` to the browser. The engine:

1. Resets `_playHead = 0` — the next scheduled audio starts at `currentTime`, not after the previous segment
2. Calls `OnVoiceListening()` to notify Blazor the user can speak again

Already-scheduled `BufferSource` nodes from the previous turn will still play briefly due to Web Audio scheduling latency, but the queue is effectively cleared for new audio.

## Latency components

| Stage | Approximate latency |
|---|---|
| AudioWorklet chunk accumulation | ~85ms (4096 samples at 48kHz) |
| WebSocket send + TLS (loopback) | <1ms |
| Cloud base64 encode + Gemini forward | <1ms |
| Gemini processing | varies by model load |
| Gemini PCM response → Cloud decode | <1ms |
| Browser WebSocket receive + schedule | <5ms |

The dominant latency is Gemini model processing time. The 85ms capture buffer is a fixed floor on input latency.

## Related documents

- [VOICE_ENGINE.md](VOICE_ENGINE.md) — JavaScript engine design and playback code
- [GEMINI_LIVE.md](GEMINI_LIVE.md) — Gemini Live API protocol
- [VOICE_API_CONTRACTS.md](VOICE_API_CONTRACTS.md) — exact message formats
