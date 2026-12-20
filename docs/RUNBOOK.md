# Setup and operations runbook
Phase 01 foundation runs locally only. See PHASE_01 for the active scope and deferred connectivity gate. The commands below are development recipes; DEV_LOG distinguishes commands actually executed from recipes. Run as a standard Windows user in `F:\My\cd\cd.LUMOS`.

Before VPS deployment: verify OS, TLS/domain, private network, firewall, secret storage, process restart, persistence/backup and rollback. Before mobile voice: verify HTTPS, microphone permission, device compatibility and model access. Before enabling PC tools: verify interactive session, least privilege and stop control.

Incident procedure: stop agent, revoke device credentials, stop queue dispatch, inspect redacted logs, rotate exposed credentials if necessary, and reconcile pending tasks before re-enabling.

## Verified prerequisites and build

Observed 2026-12-20: Windows 10 x64 build 19045; .NET SDK 10.0.404; .NET runtime and ASP.NET shared runtime 10.0.15; PowerShell 7.7.1; Git 2.50.1.windows.1; Codex CLI 0.179.0. The supplied CLI version was 0.174.0; the observed version takes precedence in the journal. CLI authentication was reported by the owner, not independently checked. No application credentials are needed by the foundation. The repository had no remote; verify privacy before publishing anything.

```powershell
dotnet --info
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=normal'
```

Actual results: restore succeeded, Debug build succeeded (0 warnings/0 errors), four reference-boundary tests passed (0 failed/0 skipped). Run the build again after changing source; `--no-build` runs existing binaries. Tests read project files beneath the checkout and must not be copied elsewhere as a standalone artifact. Production XML documentation is generated under each project's ignored `bin/Debug/net10.0/` directory.

`global.json` pins SDK 10.0.404 and disables roll-forward. If SDK selection fails, install that exact SDK or obtain owner review for a deliberate pin change. A .NET runtime alone is insufficient. For restore failure, inspect configured NuGet access and local permissions without displaying tokens. No private feed or credentials were added. Build does not treat all warnings as errors; inspect warning counts explicitly.

## Local executables

Agent command (executed successfully, exit code 0):

```powershell
dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore
```

Expected and observed stdout: `LUMOS Agent foundation ready. Task execution is not configured.` The process then exits. It does not connect, wait for work or execute tools.

Cloud commands (derived from source configuration; **not executed during foundation verification**):

```powershell
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore
# To use base configuration without the launch profile:
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore --no-launch-profile
```

Default URL in both modes is `http://localhost:5140`. The `http` launch profile supplies `ASPNETCORE_ENVIRONMENT=Development`, launch messages and no browser opening. Without a profile, the framework uses its normal environment selection; base settings still supply the URL. Stop with Ctrl+C. No HTTPS certificate setup is needed for this local HTTP scaffold.

There are no mapped application endpoints, authentication, SignalR hub or OpenAPI document. A request with no matching endpoint is expected to return 404; HTTP behavior and host startup were not tested. `AllowedHosts=localhost;127.0.0.1;[::1]` filters host headers and does not authenticate callers or determine network binding. Base logging levels are Information/default and Warning/Microsoft.AspNetCore. Trusted local environment/CLI overrides can change binding and other configuration; do not expose this scaffold remotely. If the port is occupied, choose a free loopback port by reviewed local configuration and record it; do not terminate unrelated processes.

## Source hygiene and review

`.gitignore` excludes bin/obj, TestResults/artifacts, package outputs, IDE state, logs, `.env*`, `secrets.json`, `appsettings.Local.json` and private key/certificate extensions. It cannot guarantee absence of secrets; manually inspect new files and the diff. `appsettings.Local.json` is ignored as a convention but is not automatically loaded. Framework environment/JSON providers remain available; do not put secrets in process arguments or checked-in settings. No credentials/API keys were created or read.

Preserve AGENTS.md, SECURITY.md, existing documentation history and `LUMOS-logo.png`. Expected logo SHA-256: `12615704580A917C67F92F817F6F70ACC16B8B9EAFAC5C88982F065C2CEE220F`.

Before review, inspect `git status --short`, tracked diff and every untracked source/config file (plain `git diff` does not show new files). No commit, push or deployment is authorized by this task. Ask the owner to review foundation evidence and the remaining Phase 01 exit criteria. There is no deployed service to roll back; no runtime operational security validation is implied by the passing architecture tests.
