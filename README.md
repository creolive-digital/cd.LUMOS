# LUMOS — Personal AI
Your Voice. Your World. Your AI.

Status: Phase 01 / Task 02 authenticated local SignalR connectivity implemented and verified on 2026-12-20; owner review pending. No Phase 02 or deployment has begun.

## Start here
1. Read `docs/PROJECT_SPEC.md` and `docs/ARCHITECTURE.md`.
2. Preserve this README, AGENTS.md, documentation history and `LUMOS-logo.png`. Repository: https://github.com/creolive-digital/cd.LUMOS (created private during the earlier authorized publication).
3. Install .NET SDK **10.0.404**, pinned by `global.json`; target framework is `net10.0`, language C# 14. SDK roll-forward is disabled.
4. Read `docs/PHASE_01.md` for Task 02 authorization and `docs/RUNBOOK.md` for environment credentials and separate-terminal startup. Run as a standard user.
5. Record actual results in `docs/PROGRESS.md` and `docs/DEV_LOG.md`.

Documentation index: PROJECT_SPEC (scope), ARCHITECTURE (design), PHASE_01 (first implementation), PROGRESS (phase tracker), CODE_REFERENCE (function catalog), CONCEPTS (learning notes), DEV_LOG (daily log), DECISIONS (design decisions), SECURITY (security rules), RUNBOOK (operations), AGENTS.md (Codex instructions).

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

Foundation checkpoint: restore succeeded; Debug build had 0 warnings/errors; 4 architecture tests passed. That checkpoint did not establish runtime authentication. Subsequent owner-authorized publication and Task 02 connectivity are recorded separately in DEV_LOG. Gemini, desktop automation and deployment remain out of scope.
