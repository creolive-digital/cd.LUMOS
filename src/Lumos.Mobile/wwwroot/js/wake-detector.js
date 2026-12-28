// LUMOS wake-word detector — opt-in SpeechRecognition-based foreground wake-word detection.
//
// Security and privacy constraints (non-negotiable):
//   • Never starts automatically. Requires explicit user opt-in via Settings.
//   • Never activates on a locked screen, minimized browser tab, or closed PWA.
//   • Audio is processed by the browser's built-in speech service (Chrome → Google,
//     Edge → Microsoft). It is NOT sent to LUMOS servers. Users are informed before opt-in.
//   • No audio recording, storage, or transmission to LUMOS backends.
//   • SpeechRecognition is a foreground browser API; background wake-word detection
//     on a closed or locked device is not supported and is not promised.
//   • Chrome/Edge only. Firefox and Safari do not implement the SpeechRecognition API.
//   • The .NET callback receives only a short (≤128 char) transcript excerpt confirming
//     the wake phrase was detected; no raw audio stream is forwarded.

(() => {
    // Matches spoken variations of the wake phrase. English only (SpeechRecognition lang = en-US).
    const WAKE_PATTERNS = /\b(?:hey\s+lumos|hi\s+lumos|okay\s+lumos|ok\s+lumos)\b/i;

    let _recognition = null;
    let _dotNet = null;
    let _active = false;

    function isSupported() {
        return typeof window.SpeechRecognition !== 'undefined' || typeof window.webkitSpeechRecognition !== 'undefined';
    }

    function notifyWakeWord(phrase) {
        if (_dotNet) try { _dotNet.invokeMethod('OnWakeWord', phrase); } catch {}
    }

    function notifyState(method, ...args) {
        if (_dotNet) try { _dotNet.invokeMethod(method, ...args); } catch {}
    }

    function start(dotNetRef) {
        if (_active || !isSupported()) return;
        _dotNet = dotNetRef;
        _active = true;

        const SpeechRecognitionCtor = window.SpeechRecognition ?? window.webkitSpeechRecognition;
        _recognition = new SpeechRecognitionCtor();
        _recognition.continuous = true;
        _recognition.interimResults = true;
        _recognition.lang = 'en-US';
        _recognition.maxAlternatives = 1;

        _recognition.onresult = e => {
            for (let i = e.resultIndex; i < e.results.length; i++) {
                const transcript = e.results[i]?.[0]?.transcript ?? '';
                if (WAKE_PATTERNS.test(transcript)) {
                    notifyWakeWord(transcript.trim().slice(0, 128));
                    return;
                }
            }
        };

        _recognition.onerror = e => {
            // 'no-speech' is routine; don't treat as an error.
            if (e.error !== 'no-speech') {
                _active = false;
                _recognition = null;
                notifyState('OnWakeDetectorError', e.error ?? 'speech_error');
            }
        };

        _recognition.onend = () => {
            if (_active) {
                // Restart to maintain continuous listening while opted in.
                try { _recognition?.start(); } catch {
                    _active = false;
                    notifyState('OnWakeDetectorError', 'restart_failed');
                }
            }
        };

        try {
            _recognition.start();
        } catch (err) {
            _active = false;
            _recognition = null;
            notifyState('OnWakeDetectorError', err?.name === 'SecurityError' ? 'security_error' : 'start_failed');
        }
    }

    function stop() {
        _active = false;
        if (_recognition) {
            try { _recognition.stop(); } catch {}
            _recognition = null;
        }
        _dotNet = null;
    }

    window.lumosWake = Object.freeze({ isSupported, start, stop });
})();
