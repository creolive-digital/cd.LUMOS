// AudioWorklet processor for microphone capture.
// Runs in isolated AudioWorklet thread. No network access, no storage, no credentials.
// Accumulates native-rate Float32 samples; transfers chunks to the main thread for resampling.
class PcmCaptureProcessor extends AudioWorkletProcessor {
    constructor() {
        super();
        // Accumulate ~85 ms at 48 kHz (4096 / 48000 ≈ 0.085 s).
        this._chunkSize = 4096;
        this._buf = [];
    }

    process(inputs) {
        const channel = inputs[0]?.[0];
        if (!channel) return true;
        for (let i = 0; i < channel.length; i++) this._buf.push(channel[i]);
        if (this._buf.length >= this._chunkSize) {
            const data = new Float32Array(this._buf.splice(0, this._chunkSize));
            this.port.postMessage(data, [data.buffer]);
        }
        return true;
    }
}

registerProcessor('lumos-pcm-capture', PcmCaptureProcessor);
