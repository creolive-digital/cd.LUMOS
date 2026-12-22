# Avatar asset specification

## Owner-approved static asset import

Approved identities: professional male and female human concepts, midnight navy clothing/electric cyan accents. Expected exact names:

- src/Lumos.Mobile/wwwroot/images/avatars/lumos-avatar-male.png
- src/Lumos.Mobile/wwwroot/images/avatars/lumos-avatar-female.png

Both exact owner-approved PNGs are now imported and enabled by AvatarAssets.MaleImported/FemaleImported=true. No pixel, color, crop, compression, metadata or aspect-ratio edits were performed. Existing CSS object-fit:contain/object-position:center renders the complete image in the available portrait region; it does not turn static PNGs into animated models.

| File | Dimensions | Original bytes | SHA256 |
|---|---|---|---|
|lumos-avatar-male.png|1086x1448 (3:4)|2238159|153190E4D2185D397673B53BDD8B17448769842E1C79142699A43879927867B3|
|lumos-avatar-female.png|1086x1448 (3:4)|2146206|161299F1FF62FD88091EC8475B4A4689A3DE7202E85EF00CBF0524639311EF66|

These original files total4,384,365 bytes (about4.18MiB) and exceed the suggested ≤1MB per-image target below. They were deliberately preserved rather than silently optimized. Any future derivative/recompression needs owner review; cold download/offline cache cost increases by the original asset sizes, and physical-device performance is not measured.

The shared AvatarPortrait automatically uses them on Home, /avatars and Settings. Selector labels now say Approved static portrait; an actual image-load failure renders Approved image could not load, while an unimported flag still renders Approved image not imported. Replacements must be the exact owner-approved files at these names, with reviewed dimensions/hashes updated in regression tests/catalog; do not download substitute identities or remove/change owner metadata automatically. Rebuild/publish, close old PWA windows and reopen online for the updated shell. Tests require each import flag to match file presence and preserve these original PNG hashes.

Final verification 2026-12-22: `ApprovedPortraitBytesArePreserved` regression tests confirmed both SHA256 hashes, 1086×1448 dimensions and PNG signature bytes against the actual owner-supplied files. `ApprovedAssetPathsAndImportFlagsAgree` confirmed import flags match file presence. Browser published verification confirmed naturalWidth=1086/naturalHeight=1448, objectFit=contain, filter=none, transform=none, opacity=1 in the live rendered DOM; both PNGs cached by service worker; offline selection/persistence verified. Seven actual-portrait screenshots captured to docs/images/task0301. Historical Task03.01 foundation screenshots used placeholders before the owner supplied these files; current screenshots supersede that asset status without deleting the historical journal.

Inspect portrait framing in both selection and home at phone/landscape/desktop sizes; object-fit:contain preserves faces. Verify corrupt/missing asset falls back with no retry loop, and update asset status wording if both images have been imported. Never alter the approved root logo; Mobile's copy must retain its SHA256. No resizing or derivative logo was created in this task. Avatar PNGs remain static2D and cannot implement facial animation.

Recommended static portrait export budget: ≤1MB per approved image, sRGB PNG with sensible dimensions (roughly768–1200px portrait), correct alpha if approved; optimize only with owner approval and retain originals outside delivered public assets as appropriate. These remain future optimization targets; the delivered originals above are larger and are intentionally preserved unchanged.

## Future rigged model deliverable (separate task)

| Area | Required reviewed specification |
|---|---|
|Format|GLB/glTF2.0, self-contained reviewed textures/buffers, no executable scripts/external URLs|
|Identity/licensing|Owner approves likeness and clothing; provenance, model releases/consent, commercial modification/redistribution rights and third-party notices recorded; no unlicensed scans|
|Naming|lumos-human-male-v1.glb / lumos-human-female-v1.glb; stable model/rig version and manifest; node names Root,Head,Jaw,Eye_L,Eye_R; avoid duplicate ambiguous IDs|
|Topology|Consistent neutral head/mouth, deformable lip/eyelid loops, no visible seams at approved camera distance; review blend-shape topology compatibility|
|Rig|Documented bone hierarchy, transform/unit/orientation conventions, jaw/eye/head controls, no hidden animation dependencies|
|Morphs|blink_L,blink_R,jawOpen,mouthClose,smile_L,smile_R,browRaise,browFrown; reviewed neutral/silence and viseme vocabulary AA,EE,IH,OH,OU,FV,MBP,L,WQ,CH,TH plus language-specific evaluation|
|Controls|Morph weights0..1, bounded blend duration, additive blink/gaze/head channels, neutral reset and interruption sequence binding; avoid mechanically combining incompatible shapes|
|Textures|Initial target1K–2K PBR basecolor/normal/roughness/metallic; correct color spaces, atlasing and reviewed mobile compression fallback; no embedded private metadata|
|Performance targets|One visible avatar; target≤50k triangles,≤4 materials/draw calls,≤12MB compressed model+textures,≤128MB avatar GPU allocation,30fps sustainable on reviewed midrange phone; cap DPR≤1.5 initially|
|Delivery|Static fallback PNGs, preview renders, rig/morph inventory, license/provenance, texture inventory, model hashes and measured phone evidence|

Budgets are proposed design targets only and require Task03.04/03.09 measurements; no3D artifact or GPU benchmark exists now. Final viseme convention/model topology must be chosen together with the verified audio timing pipeline; Sinhala and English compatibility is a separate acceptance gate. Validate files with a reviewed glTF validator/security inspection before distribution; do not load arbitrary external assets. Evaluate model memory during load/unload/context loss and retain reduced-motion/static mode. Paid avatar streaming requires separate owner approval.
