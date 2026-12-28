// GLTFLoader placeholder — the real Three.js GLTFLoader add-on is NOT included.
//
// License (applies to the real file once installed):
//   Three.js GLTFLoader · MIT License
//   Copyright © 2010-2024 three.js authors
//   Source: examples/jsm/loaders/GLTFLoader.js (Three.js r167+)
//
// Owner: replace this file with the GLTFLoader from the Three.js r167+ release.
// See scripts/Install-ThreeJs.ps1 for the download/verification procedure.
//
// This stub exports a no-op GLTFLoader so avatar-engine.js can import it safely.
// The load() call always fails, triggering the static PNG fallback.
export class GLTFLoader {
    load(_path, _onLoad, _onProgress, onError) {
        const e = new Error('GLTFLoader: real Three.js GLTFLoader not installed. See scripts/Install-ThreeJs.ps1.');
        if (typeof onError === 'function') onError(e);
    }
}
