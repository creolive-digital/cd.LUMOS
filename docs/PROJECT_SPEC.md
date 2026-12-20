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
Windows version, SDK availability, VPS OS/domain/TLS setup, Gemini key and supported voice models, Codex CLI auth, and Sinhala latency/accuracy are not verified. Validate these before dependent phases. PWA microphone generally requires HTTPS; foreground voice is the initial target, not continuous background listening on iOS.
