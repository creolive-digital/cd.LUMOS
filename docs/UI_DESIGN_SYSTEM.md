# LUMOS UI design system

Owner-approved identity: LUMOS Personal AI; “Your Voice. Your World. Your AI.”; future wake word “Hey Lumos”. Approved root LUMOS-logo.png is preserved; its Mobile copy is byte-identical. Both owner-approved male/female PNGs are imported unchanged. Their3:4 image content is contained without cropping or CSS appearance transforms; geometric placeholders remain an explicitly labeled load-error fallback, not a substitute identity.

## Tokens and composition

Source: src/Lumos.Mobile/wwwroot/css/app.css; all values are CSS custom properties.

| Token | Value | Purpose |
|---|---|---|
|--navy|#070D18|App background/PWA theme|
|--surface|#101B2D|Controls/panels|
|--cyan|#22D3EE|Restrained accents/primary action/focus|
|--blue|#2563EB|Reserved secondary brand accent|
|--text|#F8FAFC|Headings/body emphasis|
|--muted|#94A3B8|Secondary copy/disconnected indicator|
|--border|#26364D|Subtle panel/separator outlines|
|--success|#10B981|Reserved evidence-backed positive state|
|--warning|#F59E0B|Reserved warning state|
|--error|#EF4444|Sanitized runtime error boundary|
|--space-1/2/3/4/6/8/12|.25/.5/.75/1/1.5/2/3rem|Spacing scale|
|--radius|24px|Primary surface radius|
|--content-width|1180px|Desktop content maximum|
|--nav-height|76px|Mobile bottom navigation clearance|

Success/warning tokens are not fabricated operational badges. System font stack uses installed Inter only if available, otherwise system-ui/-apple-system/Segoe UI/sans-serif; no font is downloaded or redistributed. Typography uses responsive clamp headings and a restrained hierarchy. Navy/cyan contrast is suitable for primary controls; secondary text is #94A3B8 against navy/surface. Disabled controls convey unavailable state in text, not color alone; a full measured assistive-technology audit remains pending.

Desktop: two-column editorial home and large assistant portrait, horizontal navigation, max-width reading surfaces. At700px and below: one-column home/portrait, fixed five-item bottom navigation, touch controls and env(safe-area-inset-*) padding.1000px collapses Settings;380px tightens spacing; short landscape view has a dedicated layout rule. Human PNGs use object-fit:contain, never face-cropping cover. The supplied1086x1448 portraits retain all image content; static image framing is checked in the actual browser. Rigged animation and physical-device performance are not established by that check.

**Premium portrait treatment (Task03.01 final):** `.assistant-panel` has `box-shadow:0 0 60px #22d3ee07, inset 0 1px 0 #22d3ee18` for a subtle ambient cyan glow and top highlight. `.avatar-portrait` background uses `radial-gradient(ellipse 55% 60% at 50% 28%,#102a4266,transparent 68%), var(--navy)` for a richer blue-teal ambient behind the subject and navy letterbox base. `.avatar-portrait::after` is a vignette pseudo-element (pointer-events:none; z-index:1) with `radial-gradient(ellipse 88% 82% at 50% 38%,transparent 50%,#070d1854 100%)` — the center remains transparent so the face area shows clearly; edges blend into the navy background. `.asset-caption` and `.placeholder-caption` carry z-index:2 to remain above the vignette layer. No image pixels, object-fit:contain, object-position:center or accessibility attributes were changed. Browser verified: objectFit=contain, filter=none, transform=none, opacity=1, zero console errors.

Reusable components live in Components/, with MainLayout as shell; responsibilities/strong parameters are in CODE_REFERENCE_TASK_0301. Local links may explore unavailable screens but cannot submit backend work. No fake conversations/device cards/results are rendered. Avoid creating data-shaped samples that could be mistaken for actual evidence.

## Accessibility and motion

Skip-to-content is the first keyboard target; focus-visible uses cyan outline; route changes focus h1. Landmarks, aria-labels, explicit form labels, pressed-state avatar buttons, real disabled mic/send/sign-in and live persistence/loading status support keyboard and screen-reader navigation. Decorative SVGs are aria-hidden; actual avatar images have static-image alt text and fall back on error. Essential controls are at least44px; checkbox's encompassing label increases its hit area. Reduced-motion CSS honors both OS media query and the persisted setting. There are no animation loops; only short desktop hover transitions. Static waveform is labeled inactive and captures no audio.

Actual screenshot files are generated from the published headless browser under docs/images/task0301; they are implementation evidence, not human-asset concepts or physical-phone screenshots. Review at390x844,844x390 and1440x1000; test320px and tablet/keyboard zoom manually as well. No heavy blur/video/3D/dependency was introduced.

## Phase 04 — Memory page design patterns

The Memory page (`Pages/Memory.razor`) follows the existing midnight navy + cyan design system.

**Category filter chips:** Horizontal scrollable row of pill buttons below the page heading. Active chip: cyan background (`--cyan`) with navy text. Inactive: surface background with muted text and cyan border. Chips snap to touch targets (min 44 px height).

**Memory cards:** List of cards using `--surface` background, `--border` border, `--radius` corners. Each card shows:
- Content (up to 3 lines, truncated with ellipsis)
- Category badge (small cyan-outlined pill, e.g. "fact", "preference")
- Confirmed/pending badge: confirmed = green, pending = amber
- Source type (muted text: "explicit" | "ai_suggestion" | "conversation_summary")
- Timestamps (muted, right-aligned)
- Edit and Delete icon buttons (accessible with aria-labels)

**Pending suggestions section:** Visually separated by a dashed `--border` divider. Suggestion cards show amber "Pending" badge with Approve (success green) and Reject (error red) buttons. Approve requires explicit tap — no auto-confirm.

**Conversation history list:** Cards showing conversation title, message count, last updated date. Rename (pencil icon, inline edit), Delete (trash icon, confirm dialog). Load-more pagination button at the bottom of the list.

**Empty states:** Illustrated empty-state placeholder ("No memories saved yet") with an action button to add the first memory. Never shows fabricated sample data.

Both approved original male/female avatar portraits remain unchanged throughout Phase 04.
