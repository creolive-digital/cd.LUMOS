// LUMOS voice engine — browser side of the authenticated voice gateway.
//
// Security contract:
//   • No credentials, API keys, or persistent audio storage.
//   • Microphone requires explicit user action (lumosVoice.start() called only from button click).
//   • Audio is never cached, stored, or persisted beyond the active session.
//   • WebSocket must connect to the same HTTPS origin; wss:// is derived from window context.
//   • Microphone stream is released on stop() and on any error.
//
// Protocol (Cloud ↔ Browser):
//   Browser → Cloud text:   {"type":"start","voice":"Kore","language":"en-US"}
//   Cloud → Browser text:   {"type":"ready"} | {"type":"turn_complete"} | {"type":"interrupted"}
//                           | {"type":"error","code":"..."} | {"type":"ended","reason":"..."}
//   Browser → Cloud binary: raw PCM Int16 LE at 16 kHz (mic audio)
//   Cloud → Browser binary: raw PCM Int16 LE at 24 kHz (model audio)

(() => {
    let _ws = null;
    let _audioCtx = null;
    let _micStream = null;
    let _workletNode = null;
    let _dotNet = null;
    let _muted = false;
    let _playHead = 0;

    function cleanup() {
        _muted = false;
        _playHead = 0;
        if (_workletNode) { try { _workletNode.disconnect(); } catch {} _workletNode = null; }
        if (_micStream) { _micStream.getTracks().forEach(t => { try { t.stop(); } catch {} }); _micStream = null; }
        if (_ws) {
            const ws = _ws;
            _ws = null;
            if (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING) {
                try { ws.close(1000, 'Session ended.'); } catch {}
            }
        }
        if (_audioCtx) { try { _audioCtx.close(); } catch {} _audioCtx = null; }
    }

    function notifyState(method, ...args) {
        if (_dotNet) {
            try { _dotNet.invokeMethod(method, ...args); } catch {}
        }
    }

    // Schedules playback of a raw PCM Int16 LE buffer at 24 kHz.
    function schedulePcmPlayback(pcmBuffer) {
        if (!_audioCtx || !pcmBuffer || pcmBuffer.byteLength === 0) return;
        const sampleCount = pcmBuffer.byteLength / 2;
        const audioBuf = _audioCtx.createBuffer(1, sampleCount, 24000);
        const data = audioBuf.getChannelData(0);
        const dv = new DataView(pcmBuffer);
        for (let i = 0; i < sampleCount; i++) {
            data[i] = dv.getInt16(i * 2, true) / 32768.0;
        }
        const src = _audioCtx.createBufferSource();
        src.buffer = audioBuf;
        src.connect(_audioCtx.destination);
        const now = _audioCtx.currentTime;
        const start = Math.max(now + 0.005, _playHead);
        src.start(start);
        _playHead = start + audioBuf.duration;
    }

    // Resamples Float32 audio from device rate to 16 kHz using linear interpolation, encodes to Int16 LE.
    function resampleToInt16(floatSamples, fromRate) {
        if (fromRate === 16000) {
            const out = new Int16Array(floatSamples.length);
            for (let i = 0; i < floatSamples.length; i++) {
                out[i] = Math.max(-32768, Math.min(32767, Math.round(floatSamples[i] * 32767)));
            }
            return out.buffer;
        }
        const ratio = fromRate / 16000;
        const outLen = Math.floor(floatSamples.length / ratio);
        const out = new Int16Array(outLen);
        for (let i = 0; i < outLen; i++) {
            const srcF = i * ratio;
            const srcIdx = Math.floor(srcF);
            const frac = srcF - srcIdx;
            const s0 = floatSamples[srcIdx] ?? 0;
            const s1 = floatSamples[Math.min(srcIdx + 1, floatSamples.length - 1)];
            const v = s0 + (s1 - s0) * frac;
            out[i] = Math.max(-32768, Math.min(32767, Math.round(v * 32767)));
        }
        return out.buffer;
    }

    // Sets up ongoing WebSocket message handlers after the session is ready.
    function attachSessionHandlers() {
        _ws.onmessage = e => {
            if (e.data instanceof ArrayBuffer) {
                // Binary frame: raw PCM 24 kHz audio from model.
                notifyState('OnVoiceSpeaking');
                schedulePcmPlayback(e.data);
            } else {
                try {
                    const msg = JSON.parse(e.data);
                    if (msg.type === 'turn_complete') notifyState('OnVoiceListening');
                    else if (msg.type === 'interrupted') {
                        // Reset playback head so post-interruption audio does not queue behind
                        // already-scheduled samples from the cancelled model turn.
                        _playHead = 0;
                        notifyState('OnVoiceListening');
                    }
                    else if (msg.type === 'ended') {
                        const reason = typeof msg.reason === 'string' ? msg.reason : 'ended';
                        cleanup();
                        notifyState('OnVoiceSessionEnd', reason);
                    } else if (msg.type === 'error') {
                        const code = typeof msg.code === 'string' ? msg.code : 'server_error';
                        cleanup();
                        notifyState('OnVoiceError', code);
                    }
                } catch {}
            }
        };
        _ws.onerror = () => {
            cleanup();
            notifyState('OnVoiceError', 'ws_error');
        };
        _ws.onclose = e => {
            const isAlreadyCleaned = !_ws;
            cleanup();
            if (!isAlreadyCleaned) {
                if (e.code === 1000) notifyState('OnVoiceSessionEnd', 'ws_closed');
                else notifyState('OnVoiceError', 'ws_closed');
            }
        };
    }

    async function start(wsUrl, voice, language, dotNetRef) {
        if (_ws) return;
        _dotNet = dotNetRef;

        try {
            _ws = new WebSocket(wsUrl);
            _ws.binaryType = 'arraybuffer';

            // Wait for server "ready" acknowledgment (up to 20 s).
            await new Promise((resolve, reject) => {
                const timer = setTimeout(() => reject(new Error('setup_timeout')), 20000);
                const onMsg = e => {
                    if (!(e.data instanceof ArrayBuffer)) {
                        try {
                            const msg = JSON.parse(e.data);
                            if (msg.type === 'ready') {
                                clearTimeout(timer);
                                _ws.removeEventListener('message', onMsg);
                                resolve();
                            } else if (msg.type === 'error') {
                                clearTimeout(timer);
                                _ws.removeEventListener('message', onMsg);
                                reject(new Error(msg.code || 'server_error'));
                            }
                        } catch {}
                    }
                };
                _ws.addEventListener('message', onMsg);
                _ws.addEventListener('error', () => { clearTimeout(timer); reject(new Error('ws_error')); });
                _ws.addEventListener('close', e => {
                    clearTimeout(timer);
                    if (e.code !== 1000) reject(new Error('ws_closed'));
                    else reject(new Error('ws_closed'));
                });
                _ws.addEventListener('open', () => {
                    _ws.send(JSON.stringify({ type: 'start', voice, language }));
                });
            });

            notifyState('OnVoiceReady');
            attachSessionHandlers();

            // Request microphone (requires secure context and user gesture).
            _micStream = await navigator.mediaDevices.getUserMedia({
                audio: { channelCount: 1, sampleRate: { ideal: 16000 }, echoCancellation: true, noiseSuppression: true },
                video: false
            });
            _audioCtx = new AudioContext();
            const deviceRate = _audioCtx.sampleRate;

            // Load AudioWorklet processor from same origin (no Blob URL to avoid CSP issues).
            await _audioCtx.audioWorklet.addModule('/js/pcm-capture-processor.js');

            const source = _audioCtx.createMediaStreamSource(_micStream);
            _workletNode = new AudioWorkletNode(_audioCtx, 'lumos-pcm-capture');
            _workletNode.port.onmessage = e => {
                if (_muted || !_ws || _ws.readyState !== WebSocket.OPEN) return;
                const encoded = resampleToInt16(e.data, deviceRate);
                _ws.send(encoded);
            };
            source.connect(_workletNode);

            notifyState('OnVoiceListening');
        } catch (err) {
            const name = err?.name ?? '';
            const msg = typeof err?.message === 'string' ? err.message : '';
            const code = name === 'NotAllowedError' ? 'mic_denied'
                : name === 'NotFoundError' ? 'mic_unavailable'
                : msg || 'start_error';
            cleanup();
            notifyState('OnVoiceError', code);
        }
    }

    function stop() {
        const had = !!_ws;
        if (_ws && _ws.readyState === WebSocket.OPEN) {
            try { _ws.send(JSON.stringify({ type: 'end' })); } catch {}
        }
        cleanup();
        if (had) notifyState('OnVoiceSessionEnd', 'user_stopped');
        _dotNet = null;
    }

    function mute() { _muted = true; }
    function unmute() { _muted = false; }

    window.lumosVoice = Object.freeze({ start, stop, mute, unmute });
})();
