# Mobile security boundary — Task03.01

## Current trust model

The PWA is a public inspectable local UI shell, not an authenticated application session. It has no references to Cloud/Agent/Brain/Contracts, no backend HttpClient, credential resolver, provider settings or executable tool implementation. There is no API URL/token field, real login handler, live text submission, microphone/camera capture or permission request. Normal tests never access actual Gemini/Codex credentials or generation. UI copy distinguishes not connected/unknown/unavailable; model/execution results are not fabricated.

Cloud remains127.0.0.1-only and header-authenticated. No CORS, wildcard origin, LAN/public binding or new Cloud route was added. Mobile's separate development origin is127.0.0.1:5180; published-shell test host is127.0.0.1:5181. Both are development-only. Do not embed owner/device bearer tokens or Gemini keys in WASM, index/manifest, launch settings, source, query strings, localStorage or build artifacts. No backend configuration is copied to Mobile. Public artifacts and assets are not confidential.

## Persistence and cache

| Surface | Allowed | Excluded |
|---|---|---|
|localStorage|Only versioned avatar/language/reduced-motion preferences|Tokens, identity/session grants, messages, task/approval/private state|
|WASM/static files|Reviewed public UI code, approved assets, manifest|Secret environment/settings/configuration, backend binaries|
|Service-worker cache|Explicit integrity-listed public shell/framework assets|Auth/API/private responses, arbitrary JSON/config, query-bearing or Authorization requests, non-GET writes|
|Offline behavior|Known local screens with honest disconnected state|Queued/replayed messages, tools, approval/cancel requests or claimed execution|

PreferenceCodec treats storage as untrusted: bounded closed schema/enum validation; corrupt content defaults silently, storage exceptions are not displayed/logged. Razor escapes strings; no model Markdown/raw HTML rendering or dynamic script execution is introduced. Icon path data is fixed. Asset URLs are application-owned and exact; no third-party identity or arbitrary URL lookup. Headless verification uses a new repo-local profile and a child environment allowlist, not the owner's profile/extensions. It closes only its own browser; existing Cloud/Agent processes are not stopped.

## Future Task03.02 requirements (not implemented)

~~~mermaid
flowchart LR
    Browser[Reviewed browser] -->|Same-origin HTTPS| Front[Backend-for-frontend / static host]
    Front --> Session[Server-managed secure HttpOnly session]
    Session --> Auth[Owner authorization plus CSRF/origin controls]
    Auth --> Cloud[Existing application services]
    Cloud --> Secrets[Server-only credential resolver]
    Browser -. no direct secret .-> Secrets
~~~

Choose a reviewed production identity mechanism and session/revocation/idle/absolute expiry rules. Use Secure/HttpOnly/SameSite cookies with CSRF/origin checks for writes, session fixation protection and server ownership. Configure trusted HTTPS certificates/domain, secure headers/CSP compatible with WASM/import maps, no wildcard CORS, safe error handling and logout cache/state clearing. No browser-accessible bearer owner token. Reassess XSS/rendering, response/resource limits, sensitive history, third-party scripts, caching and rate limits before live integration. These recommendations are requirements for the next reviewed task, not implemented auth claims.

Real mobile network access requires a separately approved HTTPS setup; a phone cannot use the PC's127.0.0.1. Do not publish local HTTP/bearer authentication to a LAN/internet/VPS. Current frontend does not establish a hardened public deployment or complete security-header policy. Future microphone requires informed foreground consent; camera is excluded.

## Open limitations and incident follow-up

Task02.04 Codex isolation/auth/effective configuration/extensions/process containment acceptance remains OPEN; production generation is unconditionally disabled. Mobile approval views cannot bypass it. All existing local-HTTP/environment-secret/volatile task/session limitations remain.

The initial SDK template pulled Microsoft.Extensions.Validation10.0.15 with NU1903. Mobile's two direct packages were moved to10.0.16 and resolved Validation10.0.16 without suppressions. [Microsoft advisory CVE-2026-136568](https://github.com/advisories/GHSA-rqwp-67g9-2w53) also identifies ASP.NET Core shared runtimes before10.0.16 as affected. The installed10.0.15 runtime and existing backend runtime maintenance are a separate open owner action; no system SDK/runtime update, owner process restart or unrelated dependency change was performed. Zero build warnings is not proof of runtime patch compliance. See BUG_TRACKER and DEV_LOG.

Physical-device install/offline/permissions/assistive-technology tests and actual human/3D assets remain pending. Browser synthetic viewport evidence does not certify OS behavior, GPU budgets, privacy isolation or background wake listening.
