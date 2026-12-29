# Project specification — baseline v0.1

## Phase 06 scope — Ubuntu production infrastructure (2026-12-29)

Owner-authorized Phase 06 delivers all infrastructure required to run LUMOS Cloud on the owner's Ubuntu VPS with Nginx, SQL Server 2025, and remote Windows Agent connectivity.

**Phase 06 deliverables:**

- Security hardening — ActionApproval session binding (RequesterSessionIdHash), constant-time comparison, cross-session theft prevention
- Production configuration architecture — DeploymentMode enum, ProductionConfiguration (fail-closed), startup validation
- SQL Server 2025 integration — DesignTimeDbContextFactory for migrations, SQL provisioning scripts (provision-database, create-login, runtime-permissions, verify-schema)
- Secure remote Windows Agent — AgentSettings HTTPS support, AgentReconnectPolicy (bounded 60s cap)
- Nginx configuration — lumos.conf.template (Variant A HTTPS, Variant B staging-only), security headers, WebSocket proxy
- Ubuntu hosting — prepare-host.sh (lumos service user, directories), systemd service template with security hardening
- Monitoring and logging — HealthEndpoints (/health/live /health/ready /health/status /health/db), backup.sh
- Deployment automation — deploy.sh, rollback.sh, health-check.sh, Publish-Lumos.ps1, Verify-Deployment.ps1; dry-run support
- WorkflowExecutionEngine — real step execution via CapabilityCoordinator; L3 screen.* blocked in automated workflows

**New files:** `deploy/ubuntu/` (8 bash scripts), `deploy/ubuntu/nginx/lumos.conf.template`, `deploy/ubuntu/systemd/lumos-cloud.service.template`, `deploy/ubuntu/config/production.example.json`, `deploy/ubuntu/config/cloud.env.example`, `deploy/ubuntu/sql/` (4 SQL scripts), `scripts/Publish-Lumos.ps1`, `scripts/Verify-Deployment.ps1`.  
**New env vars:** `LUMOS_DEPLOY_MODE`, `LUMOS_PRODUCTION_CONFIG`, `LUMOS_EF_PROVIDER` (design-time only).  
**Tests:** 737 .NET pass, 15 JS pass (up from 680/15). 57 new Phase 06 tests.

## Phase 04 scope — Persistent storage, memory and personalization (2026-12-28)

Owner-authorized Phase 04 introduces durable persistence, long-term memory and owner personalization to the LUMOS platform.

**Phase 04 deliverables:**

- `Lumos.Persistence` class library — EF Core 10, SQLite (dev) + SQL Server 2025 (production), entities, repositories, hybrid search
- Owner profile — persistent display name, preferred language, response style, avatar, voice, timezone, memory enable/disable
- Persistent conversation history — restart-safe text conversation storage with pagination, search, rename, delete
- Long-term memory engine — explicit facts, preferences, decisions, goals, reminders, summaries; AI suggestions require owner confirmation
- Semantic memory retrieval — IEmbeddingProvider abstraction, Gemini text-embedding-004 (opt-in), SyntheticEmbeddingProvider (tests), hybrid keyword + cosine search
- Memory-aware conversation — bounded memory context injection (non-trusted, clearly delimited), injection resistance, suggestion extraction
- Memory management UI — Memory.razor, ConversationHistory.razor, Settings.razor profile + privacy section
- Memory privacy and security — deletion transaction, audit log, export, antiforgery on mutations, no memory in browser storage

**New env vars:** `LUMOS_DB_CONFIG`, `LUMOS_MEMORY_CONFIG`, `LUMOS_EMBEDDING_CONFIG`.  
**Production database:** Microsoft SQL Server 2025 (owner's Contabo VPS — not connected during Phase 04 development).  
**Tests:** 601 .NET pass, 15 JS pass (up from 523/15).

## Task03.03 scope — Gemini Live voice (2026-12-28)

Owner-authorized Gemini Live voice integration for the existing authenticated browser session. Bidirectional PCM audio proxied through Cloud; API key server-only; microphone access requires explicit user action. No ambient recording, no audio persistence, no public listener.

Implemented: Brain Live layer (`LiveProviderConfiguration`, `IGeminiLiveClientFactory`, `IGeminiLiveSession`), Cloud voice gateway (`VoiceSessionCoordinator`, `BrowserVoiceEndpoints`, `VoiceProxy`), Mobile voice service (`VoicePhase`, `VoiceState`, `voice-engine.js`, `pcm-capture-processor.js`), nonsecret config (`config/gemini-live.json`, `LUMOS_LIVE_CONFIG`), verification script (`Verify-LiveVoice.ps1`), 5 new documentation files. 462 .NET tests pass; 15 JS tests pass.

Chrome voice testing is blocked by BUG-021 (no trusted cert). Owner must run `dotnet dev-certs https --trust` in an elevated shell, restart browsers, then verify at https://localhost:5141.

Task02.04 production Codex generation remains unconditionally disabled. Do not begin Task03.04 or commit/push automatically.

## Day09 Task03.02 final acceptance corrections (2026-12-28)

Supersedes older completion/security claims below. Task03.02 remains owner-acceptance pending; Task03.03 has not started. Clean starting main: cf7f6c8. No commit, push, deployment, runtime installation, owner credential provisioning or real Gemini request.

Browser APIs/WASM are denied on HTTP even with HTTPS disabled. Enabling HTTPS without a certificate or explicit validated server-only LUMOS_BROWSER_AUTH_CONFIG fails startup. Setup defaults outside the repository and restricts directory permissions before writing credentials. Login always requires pre-auth; replacement revokes the presented old cookie; logout validates origin and antiforgery. Browser API no-store precedes authorization. Session access/expiry/revocation are synchronized. Browser tools are disabled server-side and in UI pending authoritative execution evidence. Conversation list/open/delete controls are added.

Actual trust check: dotnet dev-certs https --check --trust returned No valid certificate found. Published asset hosting and fake-Gemini API tests use real TLS with explicit synthetic-root chain and hostname validation. They do not certify actual Chrome interaction. Trusted-browser, owner visual/live verification and runtime servicing remain OPEN. No certificate bypass or trust-store changes were made. See RUNBOOK and DEV_LOG for commands/evidence. Task02.04 production execution remains disabled.


## Current owner-approved scope — Task03.01,2026-12-21

Blazor WebAssembly PWA with .NET10/C#14, separate browser-only project, responsive premium design and approved male/female static portrait choice. If exact owner files are absent, use explicit placeholders and documented import; no unrelated identities or3D claim. Persist only validated avatar/language/reduced-motion preferences. Provide honest disconnected shells for the nine requested screens, safe manifest/published offline shell and a reviewed future avatar extension boundary.

No browser auth/backend/API/voice/media permissions, rigged model, native project, Codex generation, network exposure or deployment. Actual authentication/text integration belongs to separately authorized03.02. Owner permits Phase03 independently while Task02.04 isolation/config/auth/process containment gate stays OPEN and production Codex execution remains disabled. Preserve backend auth/loopback/resilience/correlation and historical evidence. PHASE_03 is the active plan; older no-mobile/Phase03 boundaries below are historical where superseded.

## Current authorized scope — Task02.04

Implement only owner-approved read-only Codex review infrastructure. Codex runs on Agent, never Cloud; Gemini proposes with a separate explicit opt-in and cannot approve, cancel or launch. Exact immutable workspace ID/device/kind/instruction/limits bind a single-use Owner decision. Workspace paths/executable/options are trusted local configuration only. Long-running work is asynchronous/bounded, typed protocol/evidence authoritative; no automatic replay or source/output transfer to Gemini.

Infrastructure and fake/real-local transport verification are implemented;320 tests pass/build0 warnings/errors. Real generation is blocked by an unconditional production isolation gate: effective read confidentiality/auth/config/extension review and whole-process containment are unverified. Only approved synthetic fixtures are eligible for metadata; actual lumos source workspace is not enabled. No model/tool approval, arbitrary shell, writes, commits/pushes/deployment, desktop/voice/mobile/database/VPS or Phase03. Earlier scopes below are historical.

## Current authorized scope — Task 02.03, 2026-12-21

Owner authorizes structured Gemini function declarations/calls/responses, secure application-enforced allowlist, and only Cloud list_connected_devices and existing Agent system_ping. Explicit owner message opt-in, bounded model→tool→model rounds, safe evidence and real authenticated correlation are implemented. No natural-language command execution/new Windows capability. Brain now references Contracts; Cloud composes interfaces; Agent remains Contracts-only.

Hard limits/typed contracts/API changes are in AI_TOOL_REGISTRY and CODE_REFERENCE_TASK_0203; orchestration/signature flow in FUNCTION_CALLING; threats/states in TOOL_SECURITY. Final245 tests/build0 warnings/errors/real local transport evidence are in DEV_LOG. Owner conversation live evidence is verified; live AI tools remain owner-pending. Task02.04, shell, Codex, filesystem changes, desktop/browser controls, app launching, voice, database, mobile and deployment remain outside scope. No automatic publication. Earlier scope statements are historical checkpoints where superseded.

## Current authorized scope — Task02.02,2026-12-21

Owner provider smoke succeeded09:50 for all three providers (18 input,5 output,23 total tokens). Implement bounded in-memory multi-turn Brain conversations and owner-only Cloud session/message/health/usage APIs, configurable personality, structured Gemini roles/system instructions and shared provider state. Preserve local SignalR/auth/listeners and existing credential/resilience policies. This supersedes the earlier standalone-only boundary below for this task.

Only explicit submitted text, bounded visible history and nonsecret configured instructions are sent to Gemini; no automatic PC-data collection. No Live voice, function calling, PC execution, Codex runtime, database, PWA, VPS, automatic publication or Task02.03. Live/chargeable conversation checks require owner execution. Sessions/provider state are process-local and lost on restart; live conversation verification and final owner review remain pending.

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

Phase 01 foundation/local transport is now formally closed by the owner's 2026-12-20 addendum, preserving the owner-correlated pong b9c5bdf2-0eb3-4da4-95d1-441ab6cd7845 and all development security limitations. The local transport slice is not the full mobile/voice MVP.

Active Task 02.01: standalone Gemini provider infrastructure and owner-only live diagnostic, not conversation orchestration or AI tool execution. Implement Process/optional Windows User/future-vault credential references, configurable providers, conservative authorized availability failover, rate/backoff/circuit/deadline controls and usage/cost estimates. The three existing key references were reported nonempty by the owner; credential values must not be inspected, displayed, copied, logged, committed or automatically changed. No live Gemini requests may be automatically executed. Live verification stays pending until owner execution. Codex runtime, mobile, desktop, databases and VPS deployment remain deferred; no automatic commit/push. PHASE_02 is the current task plan.
