# CLAUDE.md

Autonomous Full-Phase Development Policy is now active (see AGENTS.md). RC Finalization complete (2026-12-29); 816 .NET pass; JsonElement deserialization bug fixed in PipeSessionBridgeClient (BridgeResponse.Result now JsonElement?); pipe server identity check via RunAsClient (NetworkService/SYSTEM/Admins only); session bridge 30-s reconnect loop (StartReconnectLoop with IHostApplicationLifetime.ApplicationStopping); installer fix ({%USERDOMAIN} env-var expansion; icon path corrected); LUMOS-Setup-1.0.1.exe built; code signing unavailable (EV cert required); installer must be run manually with admin; E2E verification pending installer execution. Product Stabilization complete (2026-12-29); 816 .NET pass; Windows capabilities now functional in Agent (AddWindowsCapabilities + ICapabilityExecutor injected); service auto-start + failure recovery + user start/stop via sc sdset; restrictive ACLs on %ProgramData%\LUMOS\service\ (NetworkService RX only); session bridge IPC (ISessionBridge/NullSessionBridge in Windows, PipeSessionBridgeClient in Agent, SessionBridgeServer in Desktop) for screen.capture and apps.launch from service mode; WebView2 navigation locked to LUMOS origin; microphone permission scoped to LUMOS origin only; EnrollmentWindow rejects http:// for non-local servers; UpdateChecker opens download URL on balloon click. Phase 08 complete (2026-12-29); 816 .NET pass, 15 JS pass; per-user data isolation (IConversationRepository + IMemoryRepository scoped by Guid? userId); Windows Service installer (sc create/delete, %ProgramData%\LUMOS\service\, NetworkService, DPAPI LocalMachine token); AgentConfigFile.cs file-based fallback config; Desktop ServiceController integration; WebView2 microphone PermissionRequested grant; UpdateChecker daily GitHub releases check. Multi-user registration (Milestone 2+3, b47295e — 2026-12-29); 816 .NET pass; UserAccount entity, DB auth, Windows Service, WebView2. Phase 07 complete (Task07.09 — 2026-12-29); forwarded-headers ordering fix; Permissions-Policy microphone=(self); sslip.io IP-based HTTPS; bootstrap.sh + deploy-helper.sh; CI/CD workflow; 11 new docs. Phase 06 (ProductionConfiguration, HealthEndpoints, WorkflowExecutionEngine, Ubuntu deploy scripts, Nginx/systemd templates) complete at Task06.09. Phase 05 (Lumos.Windows, capability engine, scheduler, automation, approval) complete at Task05.09. Phase 04 (Lumos.Persistence, EF Core 10, SQLite/SQL Server 2025) complete at Tasks 04.01–04.09. Task03.03 voice corrections and Task03.02 corrections supersede older claims. Use docs/RUNBOOK.md current secure commands. Browser tools are disabled; actual trusted-browser/owner acceptance remains pending. Do not commit or push automatically.

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Critical reading

Before changing code, read `AGENTS.md`, `docs/ARCHITECTURE.md`, the active phase doc (`docs/PHASE_07.md`), and `docs/RUNBOOK.md`. Record actual results in `docs/PROGRESS.md` and `docs/DEV_LOG.md`. Update `docs/CODE_REFERENCE*.md` for every new or changed public member.

## SDK and toolchain

- .NET SDK **10.0.404**, pinned in `global.json` with `rollForward: disable`. Roll-forward is disabled; install the exact SDK if selection fails.
- Target framework `net10.0`, language C# 14.
- Node.js 24+ required only for Mobile shell/browser verification scripts.

## Build, test, run

```powershell
# Standard build/test cycle (stop running Cloud/Agent first to avoid locked DLLs)
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=minimal'

# Isolated build that doesn't interfere with running owner processes
dotnet restore Lumos.slnx --artifacts-path artifacts/taskXXXX/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/taskXXXX/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/taskXXXX/build

# Run a single test class or method
dotnet test Lumos.slnx --no-build --no-restore --filter "FullyQualifiedName~MobileFoundationTests"

# Mobile PWA dev server (http://127.0.0.1:5180)
dotnet run --project src/Lumos.Mobile/Lumos.Mobile.csproj --no-restore --no-build \
  --artifacts-path artifacts/task0301/build --launch-profile http

# Publish offline shell, then serve it (http://127.0.0.1:5181)
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --no-restore \
  --artifacts-path artifacts/task0301/build -o artifacts/task0301/publish
node scripts/Serve-MobileShell.mjs

# Mobile shell/browser automated checks (requires running dev or published host)
node --test scripts/Verify-MobileShell.mjs
node scripts/Verify-MobileBrowser.mjs            # dev host
node scripts/Verify-MobileBrowser.mjs --published # published shell

# Local connectivity smoke (no credentials, spawns its own processes)
./scripts/Verify-LocalConnectivity.ps1 -ArtifactsPath artifacts/taskXXXX/build
```

## Running Cloud and Agent (requires owner-configured User env vars)

**Terminal 1 — Cloud** (127.0.0.1:5140):
```powershell
$env:LUMOS_OWNER_TOKEN   = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN',   'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN  = $null; $env:LUMOS_DEVICE_ID = $null
$env:LUMOS_PORT = '5140'
$env:LUMOS_GEMINI_CONFIG       = (Resolve-Path './config/gemini.providers.json').Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path './config/conversation.json').Path
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore
```

**Terminal 2 — Agent** (outbound WebSocket to Cloud):
```powershell
$env:LUMOS_DEVICE_TOKEN  = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
$env:LUMOS_DEVICE_ID     = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',    'User')
$env:LUMOS_OWNER_TOKEN   = $null; $env:LUMOS_DEVICE_TOKENS = $null
$env:LUMOS_CLOUD_URL = 'http://127.0.0.1:5140'
dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore
```

## Project structure and strict dependency graph

Nine projects in `Lumos.slnx`. Architecture tests enforce these edges — adding a reference not listed here will break the build:

| Project | Type | References |
|---|---|---|
| `src/Lumos.Contracts` | Class library | _(none)_ |
| `src/Lumos.Brain` | Class library | Contracts, Persistence |
| `src/Lumos.Cloud` | ASP.NET Core Web API | Brain, Contracts, Persistence |
| `src/Lumos.Agent` | Console | Contracts, **Windows** |
| `src/Lumos.Mobile` | Blazor WASM PWA | _(zero project references)_ |
| `src/Lumos.Persistence` | Class library | Contracts only |
| `src/Lumos.Windows` | Class library | Contracts, Persistence |
| `tests/Lumos.Tests` | xUnit | Cloud, Agent, Brain, Contracts, Persistence, Windows _(compile-links Mobile files)_ |
| `tools/Lumos.GeminiVerify` | Console (owner-only) | Brain |

**Mobile is an isolated island.** It has zero project references; Tests compile-link its preference/asset files directly. A dedicated architecture guard verifies `Mobile → ∅`.

## Architecture summary

- **Contracts**: immutable DTOs, task lifecycle enums, protocol version; no business logic.
- **Brain**: Gemini REST adapter, `ProviderManager` singleton (quota/circuit/cooldown/usage), conversation orchestration, function-calling registry/executor. Never directly executes OS actions.
- **Cloud**: owner-authenticated HTTP + device-authenticated SignalR hub; `TaskCoordinator` for dispatch/dedup; `ConversationService` backed by Brain; Codex proposal/approval routes. All listeners are **IPv4 loopback only** (`127.0.0.1`). Credentials load once at startup; restart required to apply changes.
- **Agent**: outbound SignalR only; validates and deduplicates tasks; executes `system.ping` and Windows capabilities via `WindowsCapabilityExecutor`; runs as a standard user.
- **Windows**: Windows capability engine. `IWindowsCapability` → `WindowsCapabilityRegistry` → `WindowsCapabilityPolicy` → `WindowsCapabilityExecutor`. Capabilities: `system.info`/`system.battery`/`agent.health` (L1), `apps.*`/`files.*` (L2), `screen.capture` (L3). L4 permanently disabled. `PathValidator` enforces workspace sandboxing. `ApplicationRegistry` / `WorkspaceRegistry` load from `config/applications.json` / `config/workspaces.json`.
- **Persistence**: EF Core 10 DbContext; entities include ScheduledTask, Reminder, CapabilityExecution, WorkflowDefinition, ActionApproval. `ActionApproval.TokenHash` is null while pending; set on approval. SQLite UNIQUE index treats NULLs as distinct.
- **Mobile**: standalone Blazor WASM PWA. `PreferenceStore` → `localStorage` via fixed nonsecret key. `AvatarPortrait` is the future renderer seam (no Three.js/voice/animation). No Cloud traffic exists; future integration requires a separate approved task.

## Task lifecycle

`Queued → Dispatched → Running → Succeeded / Failed / Cancelled / Expired`

Acknowledgment and result reporting are separate messages. Disconnect does not prove failure. Terminal results are immutable; identical terminal reports are accepted; altered ones are rejected. All in-memory only — no durable store; Cloud restart loses all task state.

## Security constraints (enforced, not advisory)

- Codex generation and repository review are **unconditionally disabled in production**. There is no enable override; owner approval cannot bypass the production gate.
- No command-line application configuration; `ASPNETCORE_URLS`, Kestrel and launch-profile `applicationUrl` cannot override the coded loopback listener.
- No query-string auth, no free-form instruction fields, no unrestricted shell.
- Raw source/review/thought output never reaches Gemini; numeric Codex results are owner-only.
- Never print credential values, pass tokens as process arguments, or put secrets in tracked files.

## Nonsecret config files

- `config/gemini.providers.json` — Gemini provider list, model, priority, resilience settings.
- `config/conversation.json` — session limits, system instructions, context trim settings.
- `config/applications.json` — application registry for `apps.*` capabilities (Phase 05).
- `config/workspaces.json` — workspace registry for `files.*` capabilities (Phase 05).
- `config/codex.runtime.json` — Codex runtime (default: null executable, zero approved workspaces).

Unknown/unsafe properties in these files fail closed. Edit and restart Cloud to pick up changes.

## Owner-only scripts (possible API charges — never run automatically)

```powershell
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges          # provider smoke
./scripts/Verify-Conversation.ps1    -AllowApiCharges          # multi-turn conversation
./scripts/Verify-AITools.ps1         -AllowApiCharges -TargetDeviceId pc-one  # function calling
./scripts/Verify-CodexRuntime.ps1    -Preflight -TargetDeviceId pc-one -WorkspaceId lumos-synthetic
```

The `-AllowApiCharges` flag is required; scripts refuse before credential lookup without it. Never replay an uncertain POST automatically.
