// LUMOS avatar engine — browser side of the reviewed 3D avatar renderer.
//
// Security contract:
//   • No credentials, API keys, tokens, or private data passed into this module.
//   • Only reviewed local model IDs map to GLB paths; no URLs from AI/HTTP/user messages.
//   • No audio recording, microphone, or camera access.
//   • Static image fallback when Three.js is unavailable or hardware is unsupported.
//   • WebGL context loss is detected and falls back gracefully.
//   • MODEL_PATHS is a frozen whitelist; runtime additions are not accepted.

(() => {
    // Reviewed local model IDs and their repository-relative paths. Never modified at runtime.
    const MODEL_PATHS = Object.freeze({
        'lumos-male-v1':   '/models/avatars/lumos-human-male-v1.glb',
        'lumos-female-v1': '/models/avatars/lumos-human-female-v1.glb',
    });

    const VALID_STATES = new Set(['idle', 'listening', 'thinking', 'speaking', 'executing']);

    // Morph target names expected from the reviewed GLB assets (see AVATAR_ASSET_SPEC).
    const MORPH_VISEME = Object.freeze({
        AA: 'jawOpen', EE: 'mouthClose', IH: 'mouthClose', OH: 'jawOpen',
        OU: 'mouthClose', FV: 'mouthClose', MBP: 'mouthClose', L: 'mouthClose',
        WQ: 'mouthClose', CH: 'mouthClose', TH: 'mouthClose',
    });
    const ALL_MORPHS = Object.freeze(['jawOpen', 'mouthClose', 'blink_L', 'blink_R', 'smile_L', 'smile_R', 'browRaise', 'browFrown']);

    let _handleSeq = 0;
    const _renderers = new Map();

    async function tryImportThree() {
        try { return await import('./three.module.js'); } catch { return null; }
    }

    async function tryLoadGltf(path) {
        try {
            const { GLTFLoader } = await import('./three-gltf-loader.module.js');
            return await new Promise((resolve, reject) => new GLTFLoader().load(path, resolve, undefined, reject));
        } catch { return null; }
    }

    function releaseMeshResources(root) {
        try {
            root.traverse(obj => {
                try { if (obj.geometry) obj.geometry.dispose(); } catch {}
                try {
                    if (obj.material) {
                        const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                        for (const m of mats) m.dispose();
                    }
                } catch {}
            });
        } catch {}
    }

    function applyViseme(state, elapsed) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary || !state.visemes.length) return;
        const dict = mesh.morphTargetDictionary;
        let active = null;
        for (const v of state.visemes) {
            if (v.timeSeconds <= elapsed) active = v;
            else break;
        }
        if (active) {
            const morph = MORPH_VISEME[active.visemeName];
            if (morph !== undefined && dict[morph] !== undefined)
                mesh.morphTargetInfluences[dict[morph]] = Math.min(1, Math.max(0, active.weight));
        } else {
            for (const morph of ['jawOpen', 'mouthClose']) {
                if (dict[morph] !== undefined) mesh.morphTargetInfluences[dict[morph]] = 0;
            }
        }
    }

    function resetMorphs(state) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        for (const morph of ALL_MORPHS) {
            if (dict[morph] !== undefined) mesh.morphTargetInfluences[dict[morph]] = 0;
        }
    }

    async function initialize(host, reviewedModelId, reducedMotion, budgets) {
        if (!(host instanceof Element)) return -1;
        // Reject any model ID not in the reviewed whitelist.
        if (reviewedModelId !== null && reviewedModelId !== undefined) {
            if (typeof reviewedModelId !== 'string' || !Object.prototype.hasOwnProperty.call(MODEL_PATHS, reviewedModelId)) return -1;
        }

        const THREE = await tryImportThree();
        if (!THREE) return -1;

        const rect = host.getBoundingClientRect();
        const width = rect.width > 0 ? rect.width : 400;
        const height = rect.height > 0 ? rect.height : 500;
        const maxDpr = (typeof budgets?.maxPixelRatio === 'number') ? budgets.maxPixelRatio : 2;

        let webglRenderer;
        try {
            webglRenderer = new THREE.WebGLRenderer({ antialias: !reducedMotion, powerPreference: 'default', alpha: true });
        } catch {
            return -1;
        }

        webglRenderer.setSize(width, height);
        webglRenderer.setPixelRatio(Math.min(window.devicePixelRatio ?? 1, maxDpr));
        host.appendChild(webglRenderer.domElement);

        const scene = new THREE.Scene();
        const camera = new THREE.PerspectiveCamera(45, width / height, 0.1, 100);
        camera.position.set(0, 1.6, 2.5);
        camera.lookAt(0, 1.4, 0);

        const ambient = new THREE.AmbientLight(0xffffff, 0.6);
        scene.add(ambient);
        const keyLight = new THREE.DirectionalLight(0xffffff, 0.8);
        keyLight.position.set(1, 2, 2);
        scene.add(keyLight);

        const id = ++_handleSeq;
        const state = {
            mode: 'webgl', host, renderer: webglRenderer, scene, camera,
            mixer: null, morphMesh: null, rafId: null,
            clock: new THREE.Clock(),
            visemes: [],
            currentState: 'idle',
        };
        _renderers.set(id, state);

        // WebGL context loss — remove from active map and stop the render loop.
        webglRenderer.domElement.addEventListener('webglcontextlost', e => {
            e.preventDefault();
            _renderers.delete(id);
            if (state.rafId) { cancelAnimationFrame(state.rafId); state.rafId = null; }
        }, { once: true });

        // Load reviewed GLB model asynchronously; renderer works with an empty scene until loaded.
        const modelPath = reviewedModelId ? MODEL_PATHS[reviewedModelId] : null;
        if (modelPath) {
            tryLoadGltf(modelPath).then(gltf => {
                if (!_renderers.has(id) || !gltf) return;
                state.scene.add(gltf.scene);
                gltf.scene.traverse(child => {
                    if (child.isMesh && child.morphTargetInfluences?.length && !state.morphMesh)
                        state.morphMesh = child;
                });
                if (gltf.animations?.length)
                    state.mixer = new THREE.AnimationMixer(gltf.scene);
            });
        }

        function loop() {
            if (!_renderers.has(id)) return;
            const delta = state.clock.getDelta();
            const elapsed = state.clock.elapsedTime;
            if (state.mixer) state.mixer.update(delta);
            applyViseme(state, elapsed);
            webglRenderer.render(scene, camera);
            state.rafId = requestAnimationFrame(loop);
        }
        state.rafId = requestAnimationFrame(loop);

        return id;
    }

    function setState(handle, avatarState) {
        const s = _renderers.get(handle);
        if (!s) return;
        s.currentState = VALID_STATES.has(avatarState) ? avatarState : 'idle';
    }

    function setAudioTimeline(handle, visemes) {
        const s = _renderers.get(handle);
        if (!s) return;
        if (!Array.isArray(visemes)) { s.visemes = []; return; }
        s.visemes = visemes
            .filter(v => v && typeof v.timeSeconds === 'number' && typeof v.visemeName === 'string' && typeof v.weight === 'number')
            .slice(0, 2000)
            .sort((a, b) => a.timeSeconds - b.timeSeconds);
    }

    function interrupt(handle, seqId) {
        const s = _renderers.get(handle);
        if (!s) return;
        s.visemes = [];
        resetMorphs(s);
    }

    function resize(handle, viewport) {
        const s = _renderers.get(handle);
        if (!s || s.mode !== 'webgl') return;
        const w = typeof viewport?.width === 'number' && viewport.width > 0 ? viewport.width : s.host.offsetWidth;
        const h = typeof viewport?.height === 'number' && viewport.height > 0 ? viewport.height : s.host.offsetHeight;
        if (w <= 0 || h <= 0) return;
        s.renderer.setSize(w, h);
        s.camera.aspect = w / h;
        s.camera.updateProjectionMatrix();
    }

    function dispose(handle) {
        const s = _renderers.get(handle);
        if (!s) return;
        _renderers.delete(handle);
        if (s.rafId) { cancelAnimationFrame(s.rafId); s.rafId = null; }
        if (s.mixer) s.mixer.stopAllAction();
        if (s.renderer) {
            if (s.renderer.domElement?.parentNode) s.renderer.domElement.remove();
            s.renderer.dispose();
        }
        if (s.scene) releaseMeshResources(s.scene);
    }

    window.lumosAvatar = Object.freeze({ initialize, setState, setAudioTimeline, interrupt, resize, dispose });
})();
