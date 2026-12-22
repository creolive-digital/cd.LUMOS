# LUMOS — Personal AI

## Current Task03.01 — local Mobile PWA foundation

Owner-approved Blazor WebAssembly PWA architecture and male/female human concepts are implemented as a separate local interface foundation. Nine screens, responsive navy/cyan design, exact approved logo, validated nonsecret avatar/language/motion preferences and a publish-only public offline shell. Both exact owner-approved male/female PNGs are imported and selectable on Home, avatar selection and Settings. Their original bytes and 3:4 aspect ratio are preserved; explicit placeholders remain only for unavailable images.

Start locally at http://127.0.0.1:5180 using the exact [runbook commands/checklist](docs/RUNBOOK.md). See [Phase03 roadmap](docs/PHASE_03.md), [Mobile PWA](docs/MOBILE_PWA.md), [design system](docs/UI_DESIGN_SYSTEM.md), [avatar engine/assets](docs/AVATAR_ENGINE.md), [asset specification](docs/AVATAR_ASSET_SPEC.md), [mobile security](docs/MOBILE_SECURITY.md) and [exact code catalog](docs/CODE_REFERENCE_TASK_0301.md). Actual screenshots are in docs/images/task0301. Baseline320 passed; expanded363 .NET cases and9 JavaScript cache/storage cases pass; final browser/build evidence is in DEV_LOG.

This browser is not authenticated or connected to Cloud. Voice/microphone, live chat/devices/tasks/approvals and realistic3D are explicitly unavailable. Existing backend functionality remains intact. **Codex isolation acceptance is still OPEN; actual generation/repository review stays disabled.** Mobile proceeds independently, not by closing Phase02 security gates. Installed shared-runtime patch follow-up is recorded in BUG_TRACKER; no system update was performed. No Task03.02, automatic commit/push or deployment. Earlier task sections below preserve history where superseded.

## Current Task 02.04 — approval infrastructure, live Codex blocked

Owner AI-tool smoke succeeded2026-12-21 at13:32: discovery and actual correlated pong verified; exact evidence/final-round-only916 tokens are preserved in Phase02/progress/journal/registry/function docs.

Implemented: additive typed Codex protocol, Agent-local bounded runtime/process boundary, approved synthetic workspace validation, immutable single-use Owner approval, eight Owner APIs and separately opted-in Gemini proposal/status tools. Existing ping/conversations/provider policy remain. No new project/reference/package. See [Codex integration](docs/CODEX_INTEGRATION.md), [runtime](docs/CODEX_RUNTIME.md), [workspace security](docs/WORKSPACE_SECURITY.md), [approval](docs/TASK_APPROVAL.md), [exact catalog](docs/CODE_REFERENCE_TASK_0204.md), [runbook](docs/RUNBOOK.md).

Verified complete isolated build0 warnings/errors13.14s;320 automated cases pass,0 failed/skipped,17s (245 preserved+75 new). Real SignalR with fake Codex verifies exact approval/task/result correlation and no replay; actual Windows junction rejection tested; separate processes return matching pong on IPv4 loopback;19 saved authentication checks pass.

**Real Codex generation and actual repository review remain disabled.** Read-only flags do not establish confidentiality or full process containment. Production policy has no enable override; owner approval cannot bypass it. Existing authentication/effective config/extensions/OS read isolation/tree termination require separate verified hardening. No authenticated Codex generation or credential extraction occurred. Owner-only preflight/live-observation script is available; live remains pending. No automatic commit/push, Phase03, writes/automation/deployment. GitHub publication was separately requested by the owner after implementation. Prior sections are historical where superseded.

## Current Task 02.03 — authenticated read-only AI tools

Owner-authorized Gemini function calling is implemented with two explicit tools: list_connected_devices and system_ping. Existing conversation clients stay text-only unless enableTools:true. Application code validates/authorizes every call and verifies actual correlated SignalR pong; model prose is never execution proof. See [registry](docs/AI_TOOL_REGISTRY.md), [wire flow](docs/FUNCTION_CALLING.md), [security](docs/TOOL_SECURITY.md), [exact API catalog](docs/CODE_REFERENCE_TASK_0203.md) and [setup/owner verification](docs/RUNBOOK.md).

Verified: all245 automated cases pass (184 preserved plus61 new), complete six-project build0 warnings/errors, fake Gemini→real Cloud/WebSocket Agent ping, separate-process pong/IPv4-loopback and11 saved authentication assertions. Build used repository-local artifacts because the owner's running Cloud locked ordinary Debug DLLs; it was left running. No real Gemini request or credential lookup was performed by tests.

Owner's2026-12-21 approximately10:55 two-turn conversation verification is recorded verbatim in PHASE_02/PROGRESS/DEV_LOG/CONVERSATION_ENGINE (269 input,37 output,306 total). BUG-002 was resolved by owner local-auth configuration; no source fix or credential regeneration. Live AI-tool verification remains pending explicit owner execution: ./scripts/Verify-AITools.ps1 -AllowApiCharges -TargetDeviceId pc-one, after starting updated Cloud and Agent.

History/tasks/audit/usage/deduplication remain volatile; no durable recovery or cross-message exactly-once behavior. Local HTTP/User-environment secret limitations remain. Changes await owner review; no Task02.04, automatic commit/push or deployment. Earlier sections below preserve historical checkpoints and are superseded where they state no function tools or pending live conversation evidence.
Your Voice. Your World. Your AI.

## Task 02.02 — conversations and Cloud integration (current)

Cloud now references Brain and provides seven owner-authenticated conversation/monitoring routes. Bounded in-memory sessions use ownership checks, absolute expiry, complete-turn commits and per-session synchronization. One Cloud-lifetime provider manager preserves quota/circuit/cooldown/usage state. Gemini receives structured user/model contents and separate configurable LUMOS system instructions; flagged thoughts/signatures are excluded from assistant history. Missing Gemini configuration leaves SignalR available.

Owner provider smoke passed2026-12-21 at09:50: all three providers succeeded,18 input/5 output/23 total tokens, zero thought/cached tokens. BUG-001 was corrected by the owner outside source; typed invalid-key diagnostics now report AuthenticationFailed. Final six-project build: **0 warnings/errors;184 automated tests passed**. Real separate-process pong/IPv4 loopback and10 saved unauthorized HTTP checks passed. Gemini tests use synthetic credentials/fake HTTP only.

**Live conversation verification and owner review remain pending.** No voice, function calling, PC tools, Codex, database, PWA, deployment, automatic commit/push or Task02.03. See [conversation API/design](docs/CONVERSATION_ENGINE.md), [current code catalog](docs/CODE_REFERENCE_TASK_0202.md), [bug tracker](docs/BUG_TRACKER.md), [runbook](docs/RUNBOOK.md) and [evidence](docs/DEV_LOG.md). Superseded descriptions below are historical checkpoints.

Status: Phase01 closed by owner approval; Task02.01 live provider verification passed2026-12-21. Task02.02 conversations and Cloud integration are implemented/automatically verified; live conversation verification and owner review remain pending. No deployment or tool execution.

## Start here
1. Read `docs/PROJECT_SPEC.md` and `docs/ARCHITECTURE.md`.
2. Preserve this README, AGENTS.md, documentation history and `LUMOS-logo.png`. Repository: https://github.com/creolive-digital/cd.LUMOS (created private during the earlier authorized publication).
3. Install .NET SDK **10.0.404**, pinned by `global.json`; target framework is `net10.0`, language C# 14. SDK roll-forward is disabled.
4. Read `docs/PHASE_02.md` for the active provider task and `docs/RUNBOOK.md` for local startup and the owner-only Gemini smoke command. Run as a standard user.
5. Record actual results in `docs/PROGRESS.md` and `docs/DEV_LOG.md`.

Documentation index: PROJECT_SPEC (scope), ARCHITECTURE (design), PHASE_01 (first implementation), PROGRESS (phase tracker), CODE_REFERENCE (function catalog), CONCEPTS (learning notes), DEV_LOG (daily log), DECISIONS (design decisions), SECURITY (security rules), RUNBOOK (operations), AGENTS.md (Codex instructions).

## Gemini provider infrastructure — Task 02.01

`src/Lumos.Brain` supplies referenced credential resolution, a fixed-origin Gemini REST adapter, configurable priority providers, explicit availability failover gates, rate/cooldown/circuit controls and per-provider known/unknown usage/cost accounting. `tools/Lumos.GeminiVerify` is a guarded owner-only diagnostic; neither Cloud nor Agent references Brain or calls Gemini. There are six solution projects; production projects emit XML documentation. No new NuGet packages were added.

The owner's three existing Windows User references are mapped in `config/gemini.providers.json`; values were never inspected, copied into agent context, modified or regenerated. Process overrides take precedence, with explicit Windows User fallback for the owner verifier. Normal provider tests use synthetic stores and mocked HTTP only. The Cloud test/host bootstrap no longer enumerates ambient environment configuration.

Build:0 warnings/errors; automated tests:121 passed,0 failed/skipped, including the earlier local transport coverage and new provider tests. This does **not** prove live key/model/quota/billing access. See [Gemini integration](docs/GEMINI_INTEGRATION.md), [key management](docs/API_KEY_MANAGEMENT.md), [usage accounting](docs/API_USAGE_TRACKING.md) and [Task 02.01 reference](docs/CODE_REFERENCE_PHASE_02.md). Live smoke requires the owner to acknowledge possible charges; it makes at most one independent generation attempt per configured provider and prints sanitized metadata only. No live Gemini requests were made during implementation.

## Current local connectivity

Cloud binds explicitly to `127.0.0.1:5140` (optional `LUMOS_PORT`). Separately authenticated owner/device identities use header-only bearer tokens from environment variables. Startup fails closed without valid distinct credentials. Only `system.ping` is supported; the Agent returns `pong` with the same task ID. There is no executable command field.

Owner-only HTTP: `GET /api/agents`, `POST /api/tasks`, `GET /api/tasks/{taskId}`. Device-only SignalR: `/agentHub`. Cloud validates identity, assignment, UTC expiry and state transitions; the Agent validates again and deduplicates execution. Only bounded in-memory state exists; restart-safe recovery/deduplication is not implemented. Reconnect reconciles cached results, never blindly replays work. See [local API contract](docs/LOCAL_API.md), [current code reference](docs/CODE_REFERENCE_TASK_02.md) and [security requirements](docs/SECURITY.md).

Verified: Debug build 0 warnings/errors; 45 tests passed, including the original four architecture cases, real Kestrel/WebSocket ping, negative auth/state checks, disconnect/reconnect and cancellation. The standalone `scripts/Verify-LocalConnectivity.ps1` launches both executables with ephemeral credentials, checks correlation and verifies the listener. Use `-RunPostman` for the saved unauthenticated HTTP boundary checks; exact results are recorded in DEV_LOG. No credentials are stored in tracked files or passed as process arguments. The owner subsequently authorized GitHub publication; Phase 01 exit review remains separate.

## Historical solution foundation

```text
Lumos.slnx
global.json
src/
  Lumos.Cloud/       ASP.NET Core Web API host; no application endpoints
  Lumos.Agent/       Console startup message; exits without executing tasks
  Lumos.Contracts/   Empty shared class library; protocol types deferred
tests/
  Lumos.Tests/       xUnit architecture tests (four cases)
```

Cloud and Agent each reference Contracts. Tests reference all three production projects; Contracts has no project references. All projects enable nullable analysis and implicit usings. Production projects generate XML documentation. At the foundation checkpoint only Tests had NuGet packages; Task 02 adds SignalR Client and Logging.Console 10.0.15 to Agent. See CODE_REFERENCE and its Task 02 catalog for versions/configuration.

From the repository root in PowerShell:

```powershell
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=normal'
```

Foundation checkpoint: restore succeeded; Debug build had 0 warnings/errors; 4 architecture tests passed. That checkpoint did not establish runtime authentication. Subsequent publication, Task02 connectivity and approved Phase01 closure are recorded separately in DEV_LOG. Gemini provider infrastructure is now authorized under PHASE02; orchestration, desktop automation and deployment remain deferred.
