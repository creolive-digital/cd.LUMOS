// LUMOS avatar engine — WebGL avatar renderer with facial animation and audio-driven lip sync.
//
// Security contract:
//   • No credentials, API keys, tokens, or private data passed into this module.
//   • Only reviewed local model IDs map to GLB paths; the whitelist is frozen at load time.
//   • No audio recording, microphone, or camera access.
//   • The static image fallback is kept until the WebGL renderer AND model are confirmed ready.
//     A missing or invalid GLB never replaces the portrait with an empty WebGL scene.
//   • WebGL context loss falls back gracefully to static.
//   • No external network requests; all assets are locally hosted.
//
// Lip synchronization modes (Task03.05):
//   • Amplitude-based: jawOpen morph driven by RMS amplitude from voice-engine.js audio clock.
//     This is an approximation — jaw movement correlates with volume, not individual phonemes.
//   • Timestamp-based (phoneme): timestamped viseme data set via setAudioTimeline(); activated
//     when the Cloud sends phoneme timing. Requires Gemini Live API viseme support.
//     Not yet verified against an actual live session.
//
// Facial animation (Task03.06):
//   • Auto-blinking every 2–7 s with a 400 ms open→close→open cycle.
//   • State-based morph targets (browRaise for Listening, browFrown for Thinking, etc.) lerped smoothly.
//   • Blinking and state transitions are disabled in reduced-motion mode.
//
// Asset requirements (not included — see scripts/Install-ThreeJs.ps1 and AVATAR_ASSET_SPEC.md):
//   • wwwroot/js/three.module.min.js  — Three.js r167+ ES module browser build
//   • wwwroot/js/three-gltf-loader.module.js  — Three.js GLTFLoader add-on module
//   • wwwroot/models/avatars/lumos-human-male-v1.glb
//   • wwwroot/models/avatars/lumos-human-female-v1.glb

(() => {
    // Reviewed local model IDs and their repository-relative paths. Never modified at runtime.
    const MODEL_PATHS = Object.freeze({
        'lumos-male-v1':   '/models/avatars/lumos-human-male-v1.glb',
        'lumos-female-v1': '/models/avatars/lumos-human-female-v1.glb',
    });

    const VALID_STATES = new Set(['idle', 'listening', 'thinking', 'speaking', 'executing']);

    // Morph target names expected from reviewed GLB assets (see AVATAR_ASSET_SPEC.md).
    const MORPH_VISEME = Object.freeze({
        AA: 'jawOpen', EE: 'mouthClose', IH: 'mouthClose', OH: 'jawOpen',
        OU: 'mouthClose', FV: 'mouthClose', MBP: 'mouthClose', L: 'mouthClose',
        WQ: 'mouthClose', CH: 'mouthClose', TH: 'mouthClose',
    });
    const ALL_MORPHS = ['jawOpen', 'mouthClose', 'blink_L', 'blink_R', 'smile_L', 'smile_R', 'browRaise', 'browFrown'];

    // State-based target morph values for smooth expression transitions.
    const STATE_MORPHS = Object.freeze({
        idle:      { smile_L: 0.08, smile_R: 0.08, browRaise: 0,    browFrown: 0    },
        listening: { smile_L: 0.08, smile_R: 0.08, browRaise: 0.22, browFrown: 0    },
        thinking:  { smile_L: 0,    smile_R: 0,    browRaise: 0,    browFrown: 0.18 },
        speaking:  { smile_L: 0.08, smile_R: 0.08, browRaise: 0,    browFrown: 0    },
        executing: { smile_L: 0,    smile_R: 0,    browRaise: 0.1,  browFrown: 0    },
    });

    // Blink animation constants (milliseconds from THREE.Clock elapsed time).
    const BLINK_CLOSE_MS = 120;
    const BLINK_HOLD_MS  = 80;
    const BLINK_OPEN_MS  = 160;
    const BLINK_TOTAL_MS = BLINK_CLOSE_MS + BLINK_HOLD_MS + BLINK_OPEN_MS;
    const BLINK_MIN_MS   = 2200;
    const BLINK_RANGE_MS = 5000;

    let _handleSeq = 0;
    const _renderers = new Map();

    async function tryImportThree() {
        try { return await import('./three.module.min.js'); } catch { return null; }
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
                    const mats = Array.isArray(obj.material) ? obj.material : (obj.material ? [obj.material] : []);
                    for (const m of mats) m.dispose();
                } catch {}
            });
        } catch {}
    }

    function findMorphMesh(root) {
        let found = null;
        try {
            root.traverse(child => {
                if (!found && child.isMesh && child.morphTargetInfluences?.length) found = child;
            });
        } catch {}
        return found;
    }

    // ── Lip animation ──────────────────────────────────────────────────────────────────────────────

    // Applies timestamped viseme data (phoneme-based). Timestamps are relative to turn start.
    function applyTimestampedViseme(state, turnElapsed) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        let active = null;
        for (const v of state.visemes) {
            if (v.timeSeconds <= turnElapsed) active = v;
            else break;
        }
        if (active) {
            const morph = MORPH_VISEME[active.visemeName];
            if (morph !== undefined && dict[morph] !== undefined)
                mesh.morphTargetInfluences[dict[morph]] = Math.min(1, Math.max(0, active.weight));
        } else {
            if (dict['jawOpen'] !== undefined) mesh.morphTargetInfluences[dict['jawOpen']] = 0;
            if (dict['mouthClose'] !== undefined) mesh.morphTargetInfluences[dict['mouthClose']] = 0;
        }
    }

    // Applies amplitude-driven jaw (approximation of lip sync — volume-correlated, not phoneme-based).
    function applyAmplitudeJaw(state, audioTime) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        const amplitude = window.lumosVoice?.getAmplitudeAt?.(audioTime) ?? 0;
        if (dict['jawOpen'] !== undefined) {
            const target = Math.min(1, amplitude * 0.55);
            const current = mesh.morphTargetInfluences[dict['jawOpen']] ?? 0;
            const speed = target > current ? 0.6 : 0.15;
            mesh.morphTargetInfluences[dict['jawOpen']] = current + (target - current) * speed;
        }
        if (dict['mouthClose'] !== undefined) mesh.morphTargetInfluences[dict['mouthClose']] = 0;
    }

    // ── Blinking (Task03.06) ───────────────────────────────────────────────────────────────────────

    function animateBlink(state, nowMs) {
        if (state.reducedMotion) return;
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        if (dict['blink_L'] === undefined && dict['blink_R'] === undefined) return;

        if (nowMs >= state.nextBlinkAtMs) {
            state.blinkPhaseStartMs = nowMs;
            state.nextBlinkAtMs = nowMs + BLINK_MIN_MS + Math.random() * BLINK_RANGE_MS;
        }

        let blinkVal = 0;
        if (state.blinkPhaseStartMs !== null) {
            const elapsed = nowMs - state.blinkPhaseStartMs;
            if (elapsed < BLINK_CLOSE_MS) {
                blinkVal = elapsed / BLINK_CLOSE_MS;
            } else if (elapsed < BLINK_CLOSE_MS + BLINK_HOLD_MS) {
                blinkVal = 1;
            } else if (elapsed < BLINK_TOTAL_MS) {
                blinkVal = 1 - (elapsed - BLINK_CLOSE_MS - BLINK_HOLD_MS) / BLINK_OPEN_MS;
            } else {
                blinkVal = 0;
                state.blinkPhaseStartMs = null;
            }
        }

        if (dict['blink_L'] !== undefined) mesh.morphTargetInfluences[dict['blink_L']] = blinkVal;
        if (dict['blink_R'] !== undefined) mesh.morphTargetInfluences[dict['blink_R']] = blinkVal;
    }

    // ── State-based expression (Task03.06) ────────────────────────────────────────────────────────

    function animateStateMorphs(state, delta) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        const targets = STATE_MORPHS[state.currentState] ?? STATE_MORPHS.idle;
        // Snap immediately in reduced-motion; otherwise lerp at ~3 Hz.
        const lerpSpeed = state.reducedMotion ? 1 : Math.min(1, delta * 3);
        for (const [morph, targetVal] of Object.entries(targets)) {
            if (dict[morph] === undefined) continue;
            const current = mesh.morphTargetInfluences[dict[morph]] ?? 0;
            mesh.morphTargetInfluences[dict[morph]] = current + (targetVal - current) * lerpSpeed;
        }
    }

    // ── Morph reset ────────────────────────────────────────────────────────────────────────────────

    function resetMorphs(state) {
        const mesh = state.morphMesh;
        if (!mesh?.morphTargetDictionary) return;
        const dict = mesh.morphTargetDictionary;
        for (const morph of ALL_MORPHS) {
            if (dict[morph] !== undefined) mesh.morphTargetInfluences[dict[morph]] = 0;
        }
    }

    // ── Render loop ────────────────────────────────────────────────────────────────────────────────

    function makeLoop(id, state, webglRenderer, scene, camera) {
        function loop() {
            if (!_renderers.has(id)) return;
            const delta = state.clock.getDelta();
            const nowMs = state.clock.elapsedTime * 1000;

            if (state.mixer) state.mixer.update(delta);

            // Lip synchronization: phoneme-based if timeline set, amplitude-based otherwise.
            const audioTime = window.lumosVoice?.getAudioTime?.() ?? 0;
            if (state.visemes.length > 0) {
                const turnElapsed = Math.max(0, audioTime - state.turnStartAudioTime);
                applyTimestampedViseme(state, turnElapsed);
            } else {
                applyAmplitudeJaw(state, audioTime);
            }

            // Facial animation (after lip to avoid blink overriding jaw).
            animateBlink(state, nowMs);
            animateStateMorphs(state, delta);

            webglRenderer.render(scene, camera);
            state.rafId = requestAnimationFrame(loop);
        }
        return loop;
    }

    // ── Public API ─────────────────────────────────────────────────────────────────────────────────

    async function initialize(host, reviewedModelId, reducedMotion, budgets) {
        if (!(host instanceof Element)) return -1;
        if (reviewedModelId === null || reviewedModelId === undefined) return -1;
        if (typeof reviewedModelId !== 'string' || !Object.prototype.hasOwnProperty.call(MODEL_PATHS, reviewedModelId)) return -1;

        const THREE = await tryImportThree();
        if (!THREE) return -1;

        const rect = host.getBoundingClientRect();
        const width  = rect.width  > 0 ? rect.width  : 400;
        const height = rect.height > 0 ? rect.height : 500;
        const maxDpr = typeof budgets?.maxPixelRatio === 'number' ? budgets.maxPixelRatio : 2;

        let webglRenderer;
        try {
            webglRenderer = new THREE.WebGLRenderer({ antialias: !reducedMotion, powerPreference: 'default', alpha: true });
        } catch { return -1; }

        webglRenderer.setSize(width, height);
        webglRenderer.setPixelRatio(Math.min(window.devicePixelRatio ?? 1, maxDpr));
        // Canvas is NOT appended yet — only after model loads successfully.

        const scene = new THREE.Scene();
        const camera = new THREE.PerspectiveCamera(45, width / height, 0.1, 100);
        camera.position.set(0, 1.6, 2.5);
        camera.lookAt(0, 1.4, 0);

        scene.add(new THREE.AmbientLight(0xffffff, 0.6));
        const keyLight = new THREE.DirectionalLight(0xffffff, 0.8);
        keyLight.position.set(1, 2, 2);
        scene.add(keyLight);

        // Load the reviewed GLB model (required — returns -1 if unavailable).
        const modelPath = MODEL_PATHS[reviewedModelId];
        const gltf = await tryLoadGltf(modelPath);
        if (!gltf) {
            webglRenderer.dispose();
            return -1;
        }

        scene.add(gltf.scene);
        const morphMesh = findMorphMesh(gltf.scene);
        const mixer = gltf.animations?.length ? new THREE.AnimationMixer(gltf.scene) : null;

        // Model confirmed loaded — now append canvas to DOM.
        webglRenderer.domElement.style.cssText = 'width:100%;height:100%;object-fit:cover;position:absolute;top:0;left:0;';
        host.appendChild(webglRenderer.domElement);

        const id = ++_handleSeq;
        const nowMs = performance.now();
        const state = {
            mode: 'webgl', host, renderer: webglRenderer, scene, camera,
            mixer, morphMesh, rafId: null,
            clock: new THREE.Clock(),
            visemes: [], turnStartAudioTime: 0,
            currentState: 'idle',
            reducedMotion: !!reducedMotion,
            nextBlinkAtMs: nowMs + BLINK_MIN_MS + Math.random() * BLINK_RANGE_MS,
            blinkPhaseStartMs: null,
        };
        _renderers.set(id, state);

        // WebGL context loss — remove from active map, stop render loop.
        webglRenderer.domElement.addEventListener('webglcontextlost', e => {
            e.preventDefault();
            _renderers.delete(id);
            if (state.rafId) { cancelAnimationFrame(state.rafId); state.rafId = null; }
        }, { once: true });

        const loop = makeLoop(id, state, webglRenderer, scene, camera);
        state.rafId = requestAnimationFrame(loop);

        return id;
    }

    function setState(handle, avatarState) {
        const s = _renderers.get(handle);
        if (!s) return;
        s.currentState = VALID_STATES.has(avatarState) ? avatarState : 'idle';
    }

    // Timeline timestamps are relative to turn start (0 = when speaking began).
    // The audio clock reference is captured from voice-engine.js when this is called.
    function setAudioTimeline(handle, visemes) {
        const s = _renderers.get(handle);
        if (!s) return;
        // Capture the current audio clock position as the turn reference point.
        s.turnStartAudioTime = window.lumosVoice?.getAudioTime?.() ?? 0;
        if (!Array.isArray(visemes)) { s.visemes = []; return; }
        s.visemes = visemes
            .filter(v => v && typeof v.timeSeconds === 'number' && typeof v.visemeName === 'string' && typeof v.weight === 'number')
            .slice(0, 2000)
            .sort((a, b) => a.timeSeconds - b.timeSeconds);
    }

    function interrupt(handle) {
        const s = _renderers.get(handle);
        if (!s) return;
        s.visemes = [];
        s.turnStartAudioTime = 0;
        resetMorphs(s);
    }

    function resize(handle, viewport) {
        const s = _renderers.get(handle);
        if (!s || s.mode !== 'webgl') return;
        const w = typeof viewport?.width  === 'number' && viewport.width  > 0 ? viewport.width  : s.host.offsetWidth;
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
