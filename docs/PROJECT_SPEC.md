# Project specification — baseline v0.1
## Objective
A private, single-owner personal AI assistant accessible through a mobile PWA with live voice and text, capable of securely dispatching tasks to the owner's Windows PC. Gemini is the proposed conversational model; Codex CLI handles software development in explicitly allowed workspaces. Contabo VPS hosts the control plane.

## MVP
Authenticated mobile user can send a typed command; cloud dispatches a typed task to the authenticated PC agent; agent executes a harmless allowlisted operation, returns status/result; add voice and restricted Codex integration after core transport works.

## V1 scope
Voice streaming, basic Sinhala/English evaluation, task history, app launch, explicitly requested screenshots, constrained file search, Codex tasks, browser automation within approved contexts, persistent tasks, memory, reminders, approval flow and audit logging. Phone calls over cellular, unattended login/unlock, arbitrary shell and enterprise multi-tenancy are out of scope.

## Success criteria
- Unauthorized clients cannot dispatch tasks or read results.
- Task identity is unique; duplicate delivery cannot repeat side effects.
- Offline PC is shown as offline; expired work is not silently executed.
- Voice disconnection does not cancel a deliberately queued task unless requested.
- User can stop tasks; destructive/external actions require approval.
- Documentation and tests match the implemented version.

## Assumptions / unknowns
Observed locally on 2026-12-20: Windows 10 build 19045 x64, .NET SDK 10.0.404, .NET runtime 10.0.15, PowerShell 7.7.1, Git 2.50.1.windows.1 and Codex CLI 0.179.0. The owner reported ChatGPT CLI authentication; it was not rechecked and no credentials were accessed. Repository branch was `main`, initially clean, with no configured remote; hosting privacy remains unverified.

VPS OS/domain/TLS setup, Gemini key and supported voice models, and Sinhala latency/accuracy remain unverified. Validate these before dependent phases. PWA microphone generally requires HTTPS; foreground voice is the initial target, not continuous background listening on iOS.

## Active implementation boundary — 2026-12-20

Task 01 initially authorized Solution Foundation only. The owner subsequently authorized Phase 01 / Task 02, authenticated local SignalR Steps 2–4. The implemented loopback-only owner/device ping establishes the local transport slice; it does not establish the full mobile/voice MVP. Gemini, Codex runtime, mobile, desktop automation, databases and Contabo deployment remain deferred. Task 02 has no automatic commit/push authorization. See PHASE_01 for current evidence and owner exit review.
