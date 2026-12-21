# Avatar asset specification

## Owner-approved static asset import

Approved identities: professional male and female human concepts, midnight navy clothing/electric cyan accents. Expected exact names:

- src/Lumos.Mobile/wwwroot/images/avatars/lumos-avatar-male.png
- src/Lumos.Mobile/wwwroot/images/avatars/lumos-avatar-female.png

Both are currently absent. No replacement identity was downloaded or generated. Obtain the actual approved PNGs from the owner, review rights and remove sensitive metadata through an owner-approved asset workflow. Copy exact approved files into this directory, set AvatarAssets.MaleImported/FemaleImported in src/Lumos.Mobile/Avatars/AvatarAssets.cs to true only for files actually imported, then rebuild/publish. Import flags are public nonsecret asset configuration, not execution gates. Tests require each flag to match file presence.

Inspect portrait framing in both selection and home at phone/landscape/desktop sizes; object-fit:contain preserves faces. Verify corrupt/missing asset falls back with no retry loop, and update asset status wording if both images have been imported. Never alter the approved root logo; Mobile's copy must retain its SHA256. No resizing or derivative logo was created in this task. Avatar PNGs remain static2D and cannot implement facial animation.

Recommended static portrait export budget: ≤1MB per approved image, sRGB PNG with sensible dimensions (roughly768–1200px portrait), correct alpha if approved; optimize only with owner approval and retain originals outside delivered public assets as appropriate. These are import targets, not a claim about absent images.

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
