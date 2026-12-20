# LUMOS — Personal AI
Your Voice. Your World. Your AI.

Status: Phase 01 solution foundation implemented and locally verified on 2026-12-20; owner review pending. Authenticated connectivity and deployment remain pending.

## Start here
1. Read `docs/PROJECT_SPEC.md` and `docs/ARCHITECTURE.md`.
2. Keep this README, AGENTS.md, existing documents and `LUMOS-logo.png` in the repository. Verify repository privacy separately; no Git remote was configured during foundation work.
3. Install .NET SDK **10.0.404**, pinned by `global.json`; target framework is `net10.0`, language C# 14. SDK roll-forward is disabled.
4. Read `docs/PHASE_01.md` for the current foundation scope and deferred connectivity work. Run development commands as a standard user.
5. Record actual results in `docs/PROGRESS.md` and `docs/DEV_LOG.md`.

Documentation index: PROJECT_SPEC (scope), ARCHITECTURE (design), PHASE_01 (first implementation), PROGRESS (phase tracker), CODE_REFERENCE (function catalog), CONCEPTS (learning notes), DEV_LOG (daily log), DECISIONS (design decisions), SECURITY (security rules), RUNBOOK (operations), AGENTS.md (Codex instructions).

## Solution foundation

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

Cloud and Agent each reference Contracts. Tests reference all three production projects; Contracts has no project references. All projects enable nullable analysis and implicit usings. Production projects generate XML documentation. Only Tests has NuGet package dependencies; see `docs/CODE_REFERENCE.md` for versions and configuration details.

From the repository root in PowerShell:

```powershell
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=normal'
```

Verified: restore succeeded; Debug build had 0 warnings and 0 errors; 4 tests passed, 0 failed, 0 skipped. These tests guard project references, not runtime authentication or task execution. See `docs/DEV_LOG.md` for actual commands and `docs/RUNBOOK.md` for local startup. No SignalR, Gemini, desktop automation, deployment, commit or push was performed. Review the foundation acceptance evidence before authorizing further work.
