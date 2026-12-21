# LUMOS UI design system

Owner-approved identity: LUMOS Personal AI; “Your Voice. Your World. Your AI.”; future wake word “Hey Lumos”. Approved root LUMOS-logo.png is preserved; its Mobile copy is byte-identical. Male/female photorealistic concepts are approved, but their expected image files are absent. The geometric placeholder is explicitly labeled, not a substitute human identity.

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

Desktop: two-column editorial home and large assistant portrait, horizontal navigation, max-width reading surfaces. At700px and below: one-column home/portrait, fixed five-item bottom navigation, touch controls and env(safe-area-inset-*) padding.1000px collapses Settings;380px tightens spacing; short landscape view has a dedicated layout rule. Human PNGs use object-fit:contain, never face-cropping cover. Current missing-image placeholders cannot prove the framing of future supplied portraits.

Reusable components live in Components/, with MainLayout as shell; responsibilities/strong parameters are in CODE_REFERENCE_TASK_0301. Local links may explore unavailable screens but cannot submit backend work. No fake conversations/device cards/results are rendered. Avoid creating data-shaped samples that could be mistaken for actual evidence.

## Accessibility and motion

Skip-to-content is the first keyboard target; focus-visible uses cyan outline; route changes focus h1. Landmarks, aria-labels, explicit form labels, pressed-state avatar buttons, real disabled mic/send/sign-in and live persistence/loading status support keyboard and screen-reader navigation. Decorative SVGs are aria-hidden; actual avatar images have static-image alt text and fall back on error. Essential controls are at least44px; checkbox's encompassing label increases its hit area. Reduced-motion CSS honors both OS media query and the persisted setting. There are no animation loops; only short desktop hover transitions. Static waveform is labeled inactive and captures no audio.

Actual screenshot files are generated from the published headless browser under docs/images/task0301; they are implementation evidence, not human-asset concepts or physical-phone screenshots. Review at390x844,844x390 and1440x1000; test320px and tablet/keyboard zoom manually as well. No heavy blur/video/3D/dependency was introduced.
