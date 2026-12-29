# Setup and operations runbook

## Phase 06 — Production deployment (Ubuntu VPS)

### Prerequisites

Install these on the Ubuntu VPS before deploying:
- Ubuntu 22.04 LTS or 24.04 LTS
- .NET Runtime 10.0 (or deploy self-contained binary — Publish-Lumos.ps1 uses `--self-contained`)
- Nginx 1.18+
- SQL Server 2025 for Linux (or use SQLite for local dev only)

### VPS diagnostic (read-only, no changes)

```bash
# Run from the repo on dev machine, then scp to VPS (or run inline)
bash deploy/ubuntu/vps-preflight.sh
```

### First-time host preparation

```bash
# Run as root on VPS (creates lumos user and directory structure)
sudo bash deploy/ubuntu/prepare-host.sh
```

### Production configuration

```bash
# 1. Copy and fill in the env template (NEVER commit real values)
sudo cp deploy/ubuntu/config/cloud.env.example /etc/lumos/cloud.env
sudo chown root:lumos /etc/lumos/cloud.env
sudo chmod 0640 /etc/lumos/cloud.env
sudo nano /etc/lumos/cloud.env   # fill in tokens, DB password

# 2. Copy and fill in the production JSON config
sudo cp deploy/ubuntu/config/production.example.json /etc/lumos/production.json
sudo chown root:lumos /etc/lumos/production.json
sudo chmod 0640 /etc/lumos/production.json
sudo nano /etc/lumos/production.json  # set publicOrigin, schedulerEnabled, etc.
```

### SQL Server setup

```bash
# Run these SQL scripts in order as a sysadmin (sa or equivalent):
# 1. Create database
sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -i deploy/ubuntu/sql/provision-database.sql
# 2. Create application login
sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -i deploy/ubuntu/sql/create-login.sql
# 3. Run EF Core migrations (from dev machine; requires LUMOS_DB_CONFIG set)
#    LUMOS_EF_PROVIDER=sqlserver dotnet ef database update --project src/Lumos.Persistence --startup-project src/Lumos.Cloud
# 4. Grant runtime permissions (run AFTER migrations)
sqlcmd -S 127.0.0.1,1433 -U sa -P <password> -d LUMOS -i deploy/ubuntu/sql/runtime-permissions.sql
# 5. Verify
sqlcmd -S 127.0.0.1,1433 -U lumos_app -P <password> -d LUMOS -i deploy/ubuntu/sql/verify-schema.sql
```

### Nginx setup

```bash
# Copy template and replace PLACEHOLDER_DOMAIN and LUMOS_INTERNAL_PORT
sudo cp deploy/ubuntu/nginx/lumos.conf.template /etc/nginx/sites-available/lumos
sudo sed -i 's/PLACEHOLDER_DOMAIN/your-domain.example.com/g' /etc/nginx/sites-available/lumos
sudo sed -i 's/LUMOS_INTERNAL_PORT/5140/g' /etc/nginx/sites-available/lumos
sudo ln -sf /etc/nginx/sites-available/lumos /etc/nginx/sites-enabled/lumos
sudo nginx -t && sudo systemctl reload nginx
```

### Systemd service installation

```bash
# Copy template and install
sudo cp deploy/ubuntu/systemd/lumos-cloud.service.template /etc/systemd/system/lumos-cloud.service
sudo systemctl daemon-reload
sudo systemctl enable lumos-cloud
```

### Deploy a new release

```powershell
# On dev machine: build and package
.\scripts\Publish-Lumos.ps1 -Version 6.0.0

# Copy to VPS
scp artifacts/publish/6.0.0/lumos-cloud-6.0.0-linux-x64.tar.gz user@vps:/tmp/

# On VPS: deploy (--dry-run first to verify)
bash deploy/ubuntu/deploy.sh --version 6.0.0 --artifact /tmp/lumos-cloud-6.0.0-linux-x64.tar.gz --dry-run
bash deploy/ubuntu/deploy.sh --version 6.0.0 --artifact /tmp/lumos-cloud-6.0.0-linux-x64.tar.gz
```

### Verify production deployment

```powershell
# On dev machine (requires LUMOS_OWNER_TOKEN env var)
.\scripts\Verify-Deployment.ps1 -BaseUrl https://your-domain.example.com
```

### Rollback

```bash
# On VPS
bash deploy/ubuntu/rollback.sh          # dry-run first recommended
bash deploy/ubuntu/rollback.sh --dry-run
```

### Backup (SQL Server)

```bash
# backup.sh generates the SQL statement; run with a DBA account
bash deploy/ubuntu/backup.sh
# Then execute the printed BACKUP DATABASE statement with appropriate credentials
```

### Remote Windows Agent setup (Phase 06)

Set the Cloud URL to the HTTPS domain on the Windows host before starting Agent:

```powershell
$env:LUMOS_CLOUD_URL   = 'https://your-domain.example.com'
$env:LUMOS_DEVICE_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
$env:LUMOS_DEVICE_ID    = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',    'User')
dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore
```

Agent validates that the URL is HTTPS before connecting. No `ServerCertificateCustomValidationCallback` bypass.

## Phase 05 — Windows capability engine setup

### Application registry (config/applications.json)

The `apps.*` capabilities require an application registry. A minimal example ships at `config/applications.json`. Edit it to add or remove permitted applications. Unknown keys fail closed.

```powershell
# Verify config is valid JSON before starting Agent:
Get-Content config/applications.json | ConvertFrom-Json | Out-Null
Write-Host "applications.json valid"
```

### Workspace registry (config/workspaces.json)

The `files.*` capabilities require a workspace registry. A minimal example ships at `config/workspaces.json`. Workspaces have a `localPath`, `allowedExtensions` list, and `allowWrite` flag (default false).

```powershell
# Verify config is valid JSON:
Get-Content config/workspaces.json | ConvertFrom-Json | Out-Null
Write-Host "workspaces.json valid"
```

### Capability permissions

| Capability IDs | Level | Approval required |
|---|---|---|
| `system.info`, `system.battery`, `agent.health` | L1 ReadOnly | None |
| `apps.list`, `apps.launch`, `apps.close`, `apps.status` | L2 Controlled | Owner auth only |
| `files.list`, `files.read`, `files.workspaces`, `files.metadata`, `files.search` | L2 Controlled | Owner auth only |
| `screen.capture` | L3 Sensitive | Single-use approval token |

L4 capabilities are permanently disabled and cannot be enabled.

### Complete Phase 05 test run

```powershell
dotnet restore Lumos.slnx --artifacts-path artifacts/task0509/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/task0509/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/task0509/build --logger 'console;verbosity=minimal'
node --test scripts/Verify-MobileShell.mjs
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --no-restore --artifacts-path artifacts/task0509/build -o artifacts/task0509/publish
```

Expected: 680 .NET pass, 15 JS pass, 0 failures, 0 NuGet vulnerability advisories.

## Phase 04 — Persistence, memory and embedding setup

### Database initialization

The database initializes automatically on Cloud startup when `LUMOS_DB_CONFIG` is set (or `config/persistence.json` exists).

**SQLite (default for local dev):**
No server required. The DB file is created at `%LOCALAPPDATA%\LUMOS\lumos.db`.

```powershell
# Minimal config (defaults to SQLite):
# No LUMOS_DB_CONFIG needed — will use built-in defaults.
# Or create config/persistence.json:
@'
{
  "provider": "sqlite",
  "connectionString": "Data Source={userDataDir}/lumos.db",
  "maxConversations": 1000,
  "maxMessagesPerConversation": 500,
  "maxMemoryRecords": 10000,
  "backupDirectory": "{userDataDir}/backups"
}
'@ | Set-Content config/persistence.json

# Point Cloud to it:
$env:LUMOS_DB_CONFIG = (Resolve-Path './config/persistence.json').Path
```

**SQL Server 2025 (production):**
Create a restricted login on the SQL Server instance. Store the connection string in a file outside the repository.

```powershell
# Example — owner runs on VPS, NOT on dev machine:
$env:LUMOS_DB_CONFIG = 'C:\Users\Owner\lumos-prod.json'
# lumos-prod.json:
# { "provider": "sqlserver", "connectionString": "Server=localhost;Database=LUMOS;User Id=lumos_app;Password=...;TrustServerCertificate=false;" }
```

### Memory engine configuration

```powershell
# Optional — defaults are sensible without this file:
$env:LUMOS_MEMORY_CONFIG = (Resolve-Path './config/memory.json').Path
# config/memory.json:
# { "enabled": true, "maxMemoryContextTokens": 2048, "maxRetrievedMemories": 10, "autoSuggestMemories": true, "requireOwnerConfirmation": true }
```

### Embedding provider configuration (opt-in, incurs API charges)

Embeddings are OFF by default. To enable:

```powershell
$env:LUMOS_EMBEDDING_CONFIG = (Resolve-Path './config/embedding.json').Path
# config/embedding.json:
# { "autoEmbed": true, "maxTextsPerBatch": 20 }
```

This requires a valid Gemini API key in the existing provider configuration. Never set `autoEmbed:true` without owner authorization.

### SQLite backup

```powershell
# Manual backup (stop Cloud first to avoid file lock):
$backupDir = "$env:LOCALAPPDATA\LUMOS\backups"
New-Item -ItemType Directory -Force $backupDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmm'
Copy-Item "$env:LOCALAPPDATA\LUMOS\lumos.db" "$backupDir\lumos-$stamp.db"
```

### SQLite restore

```powershell
# Stop Cloud before restoring:
Copy-Item "$backupDir\lumos-20261228-1200.db" "$env:LOCALAPPDATA\LUMOS\lumos.db" -Force
```

### SQL Server 2025 backup (owner runs on VPS)

```sql
-- Run in SSMS or sqlcmd on the VPS (NOT on dev machine):
BACKUP DATABASE [LUMOS]
TO DISK = N'D:\Backups\LUMOS\lumos-20261228.bak'
WITH COMPRESSION, CHECKSUM, STATS = 10;
```

### Complete Phase 04 test run

```powershell
dotnet restore Lumos.slnx --artifacts-path artifacts/task0409/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/task0409/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/task0409/build --logger 'console;verbosity=minimal'
node --test scripts/Verify-MobileShell.mjs
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --no-restore --artifacts-path artifacts/task0409/build -o artifacts/task0409/publish
```

Expected: 601 .NET pass, 15 JS pass, 0 failures.

## Task03.03 — Gemini Live voice (current)

Voice requires LUMOS_LIVE_CONFIG in addition to all Task03.02 variables. Build and publish before starting, then run Cloud with the extra variable. Voice endpoint: `https://localhost:5141/api/browser/voice/session` (WebSocket, browser session required).

### Non-billable verification

```powershell
Set-Location F:\My\cd\cd.LUMOS
dotnet restore Lumos.slnx --artifacts-path artifacts/task0303/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/task0303/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/task0303/build --logger 'trx;LogFileName=live-voice.trx' --results-directory artifacts/task0303
node --test scripts/Verify-MobileShell.mjs
./scripts/Verify-LiveVoice.ps1
```

Expected: 467 .NET passed, 0 failed; 15 JS passed, 0 failed.

### Cloud startup with voice enabled

```powershell
Set-Location F:\My\cd\cd.LUMOS
$browserAuthPath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Lumos/browser-auth.json'
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --artifacts-path artifacts/task0303/build -o artifacts/task0303/mobile-publish

$env:LUMOS_BROWSER_AUTH_CONFIG = $browserAuthPath
$env:LUMOS_BROWSER_PORT = '5141'
$env:LUMOS_PORT = '5140'
$env:LUMOS_MOBILE_WWW_ROOT = (Resolve-Path artifacts/task0303/mobile-publish/wwwroot).Path
$env:LUMOS_OWNER_TOKEN   = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN',   'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN  = $null; $env:LUMOS_DEVICE_ID = $null
$env:LUMOS_GEMINI_CONFIG       = (Resolve-Path './config/gemini.providers.json').Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path './config/conversation.json').Path
$env:LUMOS_LIVE_CONFIG         = (Resolve-Path './config/gemini-live.json').Path
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore --no-launch-profile --artifacts-path artifacts/task0303/build
```

LUMOS_LIVE_CONFIG must resolve to config/gemini-live.json. If the file is missing or its credentialReference is not set, voice endpoint returns 503. All other startup behavior is unchanged from Task03.02.

### Certificate requirement (BUG-021 — OPEN)

Voice sessions require HTTPS and a valid browser session. The locally installed certificate is NOT trusted in the root store:

```text
dotnet dev-certs https --check   # exit 6 = cert exists but not trusted
```

Fix requires administrative elevation (run once, then restart browsers):

```powershell
# Run as Administrator:
dotnet dev-certs https --trust
dotnet dev-certs https --check   # expect exit 0 after trust
```

**BUG-021 is OPEN.** No cert trust modification was made. Actual Chrome voice testing is blocked until the owner runs the trust command in an elevated shell.

### Owner-explicit live voice verification (possible API charges)

After Cloud is running with LUMOS_LIVE_CONFIG set and a trusted certificate:

```powershell
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
./scripts/Verify-LiveVoice.ps1 -AllowApiCharges
```

The script verifies config parse, credential presence, .NET and JS tests, and then probes the Cloud voice endpoint. Full end-to-end voice (mic + audio) requires the browser login flow at https://localhost:5141/login → Chat → voice button.

### Nonsecret voice config

`config/gemini-live.json` supplies the Live model, credentialReference, maxConcurrentSessions, maxSessionDurationSeconds, allowedVoices and defaultVoice. Unknown/unsafe properties fail closed. Edit and restart Cloud to pick up changes. The credentialReference must name an environment variable (e.g. LUMOS_GEMINI_KEY_01) holding the Gemini API key — never put the key value in this file.

## Day09 secure owner commands (current Task03.02)

Run in PowerShell7 from the repository. Credential setup defaults to a dedicated private directory outside the repository; do not pass a shared directory because its ACL is restricted. Existing credentials are not overwritten without a prompt. These owner operations have NOT been executed automatically.

```powershell
Set-Location F:\My\cd\cd.LUMOS
# Owner-only certificate creation/trust. Stop if the trust check fails.
dotnet dev-certs https --trust
dotnet dev-certs https --check --trust
$browserAuthPath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Lumos/browser-auth.json'
./scripts/Setup-BrowserAuth.ps1 -ConfigurationPath $browserAuthPath

dotnet restore Lumos.slnx --artifacts-path artifacts/day09/build
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --artifacts-path artifacts/day09/build -o artifacts/day09/mobile-publish
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/day09/build
# Publish first: the final acceptance suite also verifies actual published hosting.
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/day09/build --logger 'trx;LogFileName=owner-final.trx' --results-directory artifacts/day09
node --test scripts/Verify-MobileShell.mjs

$env:LUMOS_BROWSER_AUTH_CONFIG = $browserAuthPath
$env:LUMOS_BROWSER_PORT = '5141'
$env:LUMOS_PORT = '5140'
$env:LUMOS_MOBILE_WWW_ROOT = (Resolve-Path artifacts/day09/mobile-publish/wwwroot).Path
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN = $null
$env:LUMOS_DEVICE_ID = $null
$env:LUMOS_GEMINI_CONFIG = (Resolve-Path config/gemini.providers.json).Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path config/conversation.json).Path
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore --no-launch-profile --artifacts-path artifacts/day09/build
```

Open `https://localhost:5141/login`. Verify sign-in, refresh conversation list, select/open, text send (only with authorized charges), delete and logout. Browser tool execution is disabled. Never bypass a browser certificate warning. Published asset/API TLS checks are not actual Chrome interaction. Physical phones/visual acceptance remain owner-pending.

In a second terminal from the repository:

```powershell
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
# Non-generation verification; temporary session/conversation cleaned up in finally.
./scripts/Verify-MobileConversation.ps1 -CloudUrl http://127.0.0.1:5140 -BrowserUrl https://localhost:5141
# Only with explicit owner acceptance of possible Gemini charges:
./scripts/Verify-MobileConversation.ps1 -CloudUrl http://127.0.0.1:5140 -BrowserUrl https://localhost:5141 -AllowApiCharges
```

Passwords are prompted securely. Live mode sends one text POST, max128 output tokens, tools=false, failover=false, no verifier retry. Current provider configuration allows up to two physical attempts within30s. Uncertain POSTs are never replayed automatically. Cleanup failures return failure. If expiry prevents cleanup, reauthenticate to remove only the temporary conversation or restart the local Cloud to clear volatile state. The verifier does not wait2h for expiry: deterministic .NET clock tests cover exact2h idle and24h absolute deadlines.

### Installed runtime maintenance (checked 2026-12-28)

SDKs:9.0.318,10.0.200,10.0.404 (pinned). .NET/ASP.NET:8.0.31,9.0.20,10.0.4,10.0.8,10.0.15. Newest10.x is10.0.15; WindowsDesktop also includes10.0.15. No installation/removal/restart was performed.

Microsoft's [December10.0.16 release notes](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.16/10.0.16.md) identify security servicing for runtime/ASP.NET and SDK10.0.405. Owner should update .NET/ASP.NET10 to10.0.16 or newer supported servicing, SDK to10.0.405 or newer compatible servicing, then deliberately review global.json's exact pin and rerun tests. The pin remains10.0.404 because its replacement is not installed. [CVE-2026-136568](https://github.com/dotnet/aspnetcore/security/advisories/GHSA-rqwp-67g9-2w53) includes ASP.NET10.0.15. Mobile10.0.16 packages do not patch the installed server runtime. Other December fixes concern Kestrel, Blazor Server, Windows QUIC, Linux TLS and NuGet; applicability depends on features. No exploit testing was conducted.

[Microsoft's support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) lists .NET8/9 as out of support. Owner should inventory consumers and migrate/remove those installations in a separately approved maintenance task. This review does not certify unrelated applications or OS support.

### Open exit gates

Actual trust check returned No valid certificate found. Actual integrated Chrome flow, owner credential/live verification, visual/device acceptance and runtime servicing remain OPEN. Task03.02 is not closed. Task03.03 must wait for owner verification. Task02.04 production Codex stays disabled.

## Task03.01 — local PWA only, no credentials or live API

Use a separate terminal. Cloud/Agent can remain running; the PWA does not connect to them. Do not regenerate credentials or copy tokens into browser settings. Development URL is **http://127.0.0.1:5180**; it was actually observed listening on IPv4 loopback.

~~~powershell
Set-Location 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx --artifacts-path artifacts/task0301/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/task0301/build
dotnet test Lumos.slnx --no-restore --no-build --artifacts-path artifacts/task0301/build --logger 'console;verbosity=minimal' --logger 'trx;LogFileName=mobile-owner.trx' --results-directory artifacts/task0301
dotnet run --project src/Lumos.Mobile/Lumos.Mobile.csproj --no-restore --no-build --artifacts-path artifacts/task0301/build --launch-profile http
~~~

Open http://127.0.0.1:5180 in a local browser. Ctrl+C stops only this terminal's Mobile host. If5180 is occupied, inspect its owner before selecting another reviewed loopback-only port; do not stop existing owner processes. If rebuilding these same Mobile artifacts while this host is active, stop/restart **only the Mobile host** after build so .NET's static-asset metadata/integrity/compression paths are refreshed. Cloud/Agent are unrelated and must remain untouched. Isolated build paths avoid their locked ordinary outputs.

### Public offline shell verification (separate publish/host)

Requires already installed Node (verified24.13.1) for the optional dependency-free test host/scripts. No npm install, browser downloads, login or AI usage is needed. Publish, then keep the local static host running in its own terminal:

~~~powershell
dotnet publish src/Lumos.Mobile/Lumos.Mobile.csproj -c Release --no-restore --artifacts-path artifacts/task0301/build -o artifacts/task0301/publish
node scripts/Serve-MobileShell.mjs
~~~

Open http://127.0.0.1:5181, allow the public service worker to finish installing, then normally reload once so it controls the page. In browser developer tools switch network offline and normally reload Home or /settings; the UI should remain explicit about disconnected/unavailable features. Return online afterward. Do not use a hard/shift reload to judge worker caching: Chrome intentionally bypasses the worker for that navigation. Initial online install and retained browser storage are required; eviction is possible. Development5180 intentionally has no offline fetch handler.

Android/desktop: browser menu install if offered. iOS Safari: Share → Add to Home Screen where available. No universal automatic install prompt, LAN/public listener, real mobile connection or HTTPS deployment has been verified. A phone's localhost is not the PC; actual phone access needs a separate approved HTTPS setup, not a0.0.0.0/CORS workaround.

### Reproducible automatic shell/browser checks

With the matching dev/published host running:

~~~powershell
node --test scripts/Verify-MobileShell.mjs
node scripts/Verify-MobileBrowser.mjs
node scripts/Verify-MobileBrowser.mjs --published
~~~

Browser script requires the already installed Chrome at its documented Windows path. It launches a fresh repo-local headless profile with a minimal environment, never the owner's browser/profile, and closes its own browser. It makes no backend/Gemini/Codex request. Published mode captures actual viewport screenshots to docs/images/task0301 and writes sanitized JSON evidence under ignored artifacts/task0301. No physical device/install claim. No --no-sandbox flag or permission bypass. Optional SDK native wasm-tools optimization was not installed; its publish recommendation is informational, not a passed mobile performance gate.

### Owner manual checklist — still requires owner review

- Launch the actual local app; check browser console/network for unexpected errors or remote requests.
- Review branding, spacing/contrast, keyboard Tab/skip link/focus and touch controls at phone/tablet/desktop/landscape/zoom; scroll all content above bottom navigation.
- Visit /onboarding and /avatars; choose Male/Female, return Home, reload, switch from Settings; inspect both pressed states and persistence notice.
- Change language/motion; reload. Confirm language is currently a saved preference, not full translated UI; OS reduced motion also applies.
- With synthetic corrupted UI preference only, reload and verify safe default recovery; blocked storage should report tab-only persistence. Do not put credentials into storage.
- Navigate Home/Chat/Devices/Tasks/Approvals/Settings/Login and an unknown route. Check honest unavailable/unknown states and disabled microphone/send/sign-in. No session or execution success should appear.
- Confirm both approved human PNGs load on /avatars, Home and Settings; choose each, reload and check selection persists. Verify no stretched/cropped faces, no stale image-pending labels, static-only captions and a safe placeholder on image-load failure. Follow AVATAR_ASSET_SPEC for reviewed replacements; preserve original files and compare hashes.
- Check manifest/install menu and iOS instructions where supported; review actual installed icon/safe areas on real devices when an approved HTTPS environment exists.
- Verify published offline shell as above; confirm no API/auth/private responses in Cache Storage and no queued/replayed operation. Close all app tabs and reopen online to test version updates.
- Confirm no microphone/camera permission request at startup or interaction; actual human animation/voice/wake word remain unavailable.
- Review Task03.01 exit criteria. Codex isolation gate remains OPEN; no actual generation/repository review is authorized.

Actual screenshots: [desktop](images/task0301/home-desktop.png), [phone viewport](images/task0301/home-mobile.png), [landscape](images/task0301/home-landscape.png), [Settings](images/task0301/settings-mobile.png). They show a real headless browser with emulated viewports, not physical phones. Exact signatures/source/config/test behavior: CODE_REFERENCE_TASK_0301. Security/runtime patch limitation: MOBILE_SECURITY/BUG_TRACKER. Do not start03.02 or push automatically.

## Task02.04 — Codex preflight and separate Owner approval

**Production Codex generation/actual repository review are disabled.** The runtime has no enable switch. Read CODEX_INTEGRATION, CODEX_RUNTIME, WORKSPACE_SECURITY and TASK_APPROVAL before configuration. Supported CLI flags do not close the effective isolation/auth/config/extensions/tree-containment gates. Tests/fake process success are not live proof.

Owner13:32 AI discovery/ping verification succeeded; exact evidence is preserved in the five required docs. Codex verification is separate and pending. Do not install/update/login/logout, copy auth files, provision accounts/ACLs or weaken managed requirements for this task. Existing owner/device/Gemini credentials remain untouched.

### Build without interrupting owner processes

Actual agent checks used repository-local isolated artifacts, leaving existing owner Cloud/Agent running:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx --artifacts-path artifacts/task0204/build
dotnet build Lumos.slnx --no-restore --artifacts-path artifacts/task0204/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/task0204/build
./scripts/Verify-LocalConnectivity.ps1 -ArtifactsPath artifacts/task0204/build -RunPostman
```

Verified clean six-project build/320 cases and real separate-process ping/IPv4 loopback/19 local noauth assertions. No command above invokes authenticated Codex or Gemini generation. Verifier stops only its own synthetic child processes and does not persist owner auth.

Before starting updated normal binaries on5140, owner stops their old Cloud/Agent with Ctrl+C in their own terminals. Do not kill arbitrary processes or use a second instance to reset provider/account restrictions. Existing credential setup/BUG-002 guidance below remains valid; temporary connectivity tests never provision persistent credentials.

### Safe local CLI discovery, no generation

These operator commands read installation metadata only, never auth/profile/config values:

```powershell
Get-Command codex -All | Select-Object CommandType, Name, Source
codex --version
codex exec --help
codex sandbox --help
$codexNative = Join-Path $env:APPDATA 'npm/node_modules/@openai/codex/node_modules/@openai/codex-win32-x64/vendor/x86_64-pc-windows-msvc/bin/codex.exe'
& $codexNative --version
Get-FileHash -LiteralPath $codexNative -Algorithm SHA256
```

Observed0.179.0 and native digest A6820F2E507DA17CA63F7D27B0AB1DAE8481895F99F8F3192924C6C0FDDD2213 on2026-12-21. This is evidence, not automatic publisher trust or future pin. Owner independently reviews their actual canonical native executable. .cmd/.ps1/npm wrapper paths are not accepted by the runtime. Never pass a model/API executable/flags, use dangerous bypass/automatic approval switches or run doctor/auth commands to reveal account material.

### Optional local configuration and approved synthetic fixture

Default config/codex.runtime.json has null executable/hash and zero approved workspaces. The intended real lumos/F:\My\cd\cd.LUMOS workspace is not enabled. Use a separately created/reviewed harmless synthetic Git fixture without secrets; do not copy project/source/credentials into it. Keep its root inside repository artifacts for this local slice. Creation/review is an explicit owner setup action, not a runtime filesystem tool.

Use an ignored local configuration file, e.g. artifacts/codex.runtime.local.json. Review/edit it yourself; do not overwrite existing owner configuration or credentials. Example shape only (substitute reviewed paths/hash; it does not enable generation):

```json
{
  "executablePath": "C:\\reviewed\\native\\codex.exe",
  "executableSha256": "<reviewed 64 hexadecimal file digest>",
  "queueCapacity": 4,
  "recordCapacity": 128,
  "workspaces": [
    {
      "id": "lumos-synthetic",
      "displayName": "LUMOS synthetic fixture",
      "path": "F:\\My\\cd\\cd.LUMOS\\artifacts\\codex-synthetic",
      "expectedOrigin": "https://example.invalid/lumos-synthetic.git",
      "approved": true,
      "synthetic": true
    }
  ]
}
```

Set approved/synthetic only after reviewing actual fixture content and local path. Registry requires a real .git directory, exact origin and strict core/origin metadata, no Git executable settings/includes/hooks/alternates, no instruction/skill/config/secret filenames or reparse points. Unexpected ordinary Git settings can make a fixture ineligible; inspect the safe configuration shape rather than weaken checks/organization policy. Filename checks do not prove harmless contents or OS confinement. Invalid optional config disables Codex only and preserves ping.

### Terminal1 — updated Cloud

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN = $null
$env:LUMOS_DEVICE_ID = $null
$env:LUMOS_PORT = '5140'
$env:LUMOS_GEMINI_CONFIG = (Resolve-Path './config/gemini.providers.json').Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path './config/conversation.json').Path
dotnet ./artifacts/task0204/build/bin/Lumos.Cloud/debug/Lumos.Cloud.dll
```

### Terminal2 — updated standard-user Agent

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_DEVICE_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
$env:LUMOS_DEVICE_ID = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID', 'User')
$env:LUMOS_OWNER_TOKEN = $null
$env:LUMOS_DEVICE_TOKENS = $null
$env:LUMOS_CLOUD_URL = 'http://127.0.0.1:5140'
$env:LUMOS_CODEX_CONFIG = (Resolve-Path './artifacts/codex.runtime.local.json').Path
dotnet ./artifacts/task0204/build/bin/Lumos.Agent/debug/Lumos.Agent.dll
```

Omit LUMOS_CODEX_CONFIG to use the disabled output default. No variable values are printed or passed as process arguments. New configuration loads once; no remote reconfiguration or live enable toggle. No administrator elevation.

### Terminal3 — non-generation preflight

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
./scripts/Verify-CodexRuntime.ps1 -Preflight -TargetDeviceId pc-one -WorkspaceId lumos-synthetic
```

Requires connected authenticated Agent and locally configured native executable/approved synthetic workspace. Only metadata GETs and fixed Agent version/help probes, generationRequests=0. It prints safe IDs/booleans/version/blocker. Defaults show NotConfigured/no eligible workspace; with reviewed setup expect liveEnabled=False and IsolationUnverified. A successful preflight proves no effective sandbox confidentiality/auth/extension/tree control.

### Separate Owner API proposal/review/approval

The following are explicit operator recipes, not implementation-agent execution. Review the exact owned proposal in your authenticated API client before the approval line. Reviews may use Codex account allocation/possible charges once future verified execution is available. Current production gate prevents process start even after approval.

```powershell
$codexBase = 'http://127.0.0.1:5140'
$codexHeaders = @{ Authorization = 'Bearer ' + [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User') }
Invoke-RestMethod -Uri "$codexBase/api/codex/pc-one/availability" -Headers $codexHeaders -TimeoutSec 10
Invoke-RestMethod -Uri "$codexBase/api/codex/pc-one/workspaces" -Headers $codexHeaders -TimeoutSec 10
$codexBody = @{ targetDeviceId='pc-one'; workspaceId='lumos-synthetic'; instruction='Review the harmless synthetic Add function only.'; timeoutSeconds=120; kind='ReadOnlyReview' } | ConvertTo-Json -Compress
$codexProposed = Invoke-RestMethod -Method Post -Uri "$codexBase/api/codex/tasks" -Headers $codexHeaders -ContentType 'application/json' -Body $codexBody -TimeoutSec 10
$codexTaskId = $codexProposed.task.proposal.taskId
$codexOwned = Invoke-RestMethod -Uri "$codexBase/api/codex/tasks/$codexTaskId" -Headers $codexHeaders -TimeoutSec 10

# Stop here and review exact device/workspace/kind/instruction/deadlines.
# Only the owner may deliberately execute the following approval after that review.
$codexApprovalBody = @{ proposal=$codexOwned.task.proposal; confirmReadOnlyReview=$true } | ConvertTo-Json -Depth 8 -Compress
$codexApproved = Invoke-RestMethod -Method Post -Uri "$codexBase/api/codex/tasks/$codexTaskId/approve" -Headers $codexHeaders -ContentType 'application/json' -Body $codexApprovalBody -TimeoutSec 10
$codexStatus = Invoke-RestMethod -Uri "$codexBase/api/codex/tasks/$codexTaskId" -Headers $codexHeaders -TimeoutSec 10
$codexStatus.task | Select-Object state, code, approvalId, cancellationRequested

# Alternative Owner decision before approval: reject the same awaiting task.
# Invoke-RestMethod -Method Post -Uri "$codexBase/api/codex/tasks/$codexTaskId/reject" -Headers $codexHeaders -ContentType 'application/json' -Body '{}' -TimeoutSec 10

# Dedicated Owner cancellation when appropriate; intent is not termination proof.
# Invoke-RestMethod -Method Post -Uri "$codexBase/api/codex/tasks/$codexTaskId/cancel" -Headers $codexHeaders -ContentType 'application/json' -Body '{}' -TimeoutSec 10

# Only after Succeeded: sanitized numeric result (otherwise409 ResultUnavailable).
# Invoke-RestMethod -Uri "$codexBase/api/codex/tasks/$codexTaskId/result" -Headers $codexHeaders -TimeoutSec 10
Remove-Variable codexHeaders
```

No natural-language/model decision authorizes approval; do not automate replay of the approval POST after uncertainty. Read state first. Cloud caps records128 and does not delete/reuse task identities; no task deletion endpoint. No raw review/source/findings content is returned by this initial result contract.

### Live verification mode — blocked pending security hardening

Only after the separately verified isolation implementation and Owner acceptance, and one separately approved synthetic task, use:

```powershell
$codexApprovedTaskId = [guid](Read-Host 'Exact previously owner-approved synthetic task UUID')
./scripts/Verify-CodexRuntime.ps1 -Live -AllowCodexUsage -ApprovedTaskId $codexApprovedTaskId -TargetDeviceId pc-one -WorkspaceId lumos-synthetic
```

This observes exactly one bound existing approved task; proposes/approves/submits/cancels/replays zero tasks. It requires explicit possible-usage/charge acknowledgment before credentials/requests. Script cannot enable live execution and currently refuses liveEnabled=False. It validates task+approval/device/workspace/kind/success/actual numeric process result, not model prose. Prints sanitized evidence only; no raw prompts/errors/output/credentials. Preflight40s/live400s total, HTTP10s, polling200ms; timeout never cancels someone else's task. No cleanup of owner tasks/files.

### Troubleshooting

| Symptom | Safe action |
|---|---|
| NotConfigured | Owner reviews existing nonsecret config path/native pin/eligible synthetic workspace; do not read auth files |
| InvalidExecutable/UnsupportedVersion | Canonical native .exe/hash/version/help mismatch; no shim/auto update/fallback |
| InvalidWorkspace | Review path/reparse/identity/metadata/secret/instruction restrictions; do not substitute actual source |
| IsolationUnverified | Expected live blocker; no setting/approval can bypass, follow WORKSPACE_SECURITY gates |
|401/403 | Owner token absent/invalid or Device role; never disable auth or put tokens in URL |
|400/409 | Bad/mutated/expired/reused decision; retrieve owned state, do not auto replay |
|429 | Bounded records/queue full; no evasion by reset/replay, inspect existing tasks |
| Uncertain/TerminationUncertain | Runtime quarantined; investigate actual owned state, never infer stopped or launch replacement |
| Missing task after Cloud restart | Deliberate in-memory loss; cached Agent reports cannot reconstruct approval or restart execution |
| Parent exited but tree unknown | No successful live attestation; OS containment adapter remains required |

No Phase03/automatic commit/push/deployment.

## Task02.03 — current setup and owner verification

This is the current procedure; older sections below preserve historical checkpoints. Owner text-conversation verification succeeded2026-12-21 approximately10:55. **Live AI-tool verification is still pending.** All commands here are operator recipes, not agent execution. Never print credentials or run historical provisioning/removal steps against already configured owner variables.

### Prevent BUG-002: persistent configuration versus ephemeral verification

Verify-LocalConnectivity.ps1 creates temporary child-process credentials only. Its success does not configure the normal Cloud/Agent User environment. The owner resolved BUG-002 by configuring four missing local-auth references outside the repository; no source fix, auth bypass or regeneration was required. Gemini API-key references do not supply local Owner/Device authentication.

Presence-only check (prints reference names/booleans, never values):

```powershell
foreach ($lumosAuthReference in @('LUMOS_OWNER_TOKEN','LUMOS_DEVICE_TOKENS','LUMOS_DEVICE_TOKEN','LUMOS_DEVICE_ID')) {
    [pscustomobject]@{
        Reference = $lumosAuthReference
        UserScopePresent = ![string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($lumosAuthReference, 'User'))
    }
}
```

All four must be configured for the two normal terminals. Presence does not prove valid32-byte canonical Base64 tokens, distinct credentials or matching device map. Never display/serialize the retrieved values while diagnosing. Use existing owner configuration; do not rerun the historical first-time generation or removal blocks. For a genuinely new unconfigured development installation only, the preserved Phase01 setup recipe describes format; secret entry remains owner controlled and outside tracked files.

### Build and verify before starting updated processes

The owner Cloud was running during implementation and locked Debug DLLs. It was left running. **Stop your existing Cloud and Agent with Ctrl+C in their own terminals before ordinary rebuild**, then:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore
```

Verified implementation-agent alternative while leaving the owner's process untouched:

```powershell
dotnet build Lumos.slnx --artifacts-path artifacts/task0203/build
dotnet test Lumos.slnx --no-build --no-restore --artifacts-path artifacts/task0203/build
./scripts/Verify-LocalConnectivity.ps1 -ArtifactsPath artifacts/task0203/build -RunPostman
```

ArtifactsPath is optional and must resolve inside this repository. It selects fresh bin/{project}/debug binaries; no arbitrary outside path or owner process termination. The synthetic verifier launches its own loopback processes and cleans up only those children. It makes no Gemini request and does not provision persistent auth.

### Terminal 1 — updated Cloud

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN = $null
$env:LUMOS_DEVICE_ID = $null
$env:LUMOS_PORT = '5140'
$env:LUMOS_GEMINI_CONFIG = (Resolve-Path './config/gemini.providers.json').Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path './config/conversation.json').Path
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore
```

Listener remains127.0.0.1 only. Gemini references resolve lazily, Process then authorized Windows User scope, on explicit owner message generation. Startup/discovery has no Gemini request or key lookup. Missing optional Gemini configuration does not break direct ping; missing local auth fails startup closed. Settings load once; rebuild/restart after nonsecret edits. Do not reset provider state to evade restrictions.

### Terminal 2 — standard-user Agent

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_DEVICE_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
$env:LUMOS_DEVICE_ID = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID', 'User')
$env:LUMOS_OWNER_TOKEN = $null
$env:LUMOS_DEVICE_TOKENS = $null
$env:LUMOS_CLOUD_URL = 'http://127.0.0.1:5140'
dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore
```

The ID/token must match the server's existing mapping. No administrator elevation, executable command arguments, new tools or system changes. Agent still supports only existing system.ping.

### Terminal 3 — owner-only live AI-tool smoke, possible charges

After review and explicit acceptance of possible API charges:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
./scripts/Verify-AITools.ps1 -AllowApiCharges -TargetDeviceId pc-one
```

Replace pc-one only with your actual registered connected device ID. Requires updated running Cloud and Agent. At most2 message POSTs,128 output tokens per round, no failover, maximum4 rounds/3 executions each. Maximum3 provider attempts per round yields≤24 generation attempts overall; default2 yields≤16. Whole270s, HTTP125s, separate5s cleanup. Server's shorter default20s tool operation/5s tool/30s conversation budgets remain effective.

The script verifies discovery execution metadata, then Completed/PongVerified for target, nonempty task/invocation IDs, and GET /api/tasks/{id} matching original request, result/task/protocol status and exactpong. It never accepts assistant text as proof, prints no text/keys/raw errors, and deletes only its own temporary session. Final-round token numbers are labeled accordingly; provider totals are available separately. Model compliance/availability remains live-pending until owner supplies sanitized output. A failed or lost POST is not automatically replayed.

### Manual owner HTTP inspection

The next message POST may incur charges and deliberately opts into read-only tool data. Read-only discovery/health/usage/history/task GETs do not generate AI output.

```powershell
$lumosBase = 'http://127.0.0.1:5140'
$lumosHeaders = @{ Authorization = 'Bearer ' + [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User') }
Invoke-RestMethod -Uri "$lumosBase/api/tools" -Headers $lumosHeaders -TimeoutSec 5
$lumosCreated = Invoke-RestMethod -Method Post -Uri "$lumosBase/api/conversations" -Headers $lumosHeaders -ContentType 'application/json' -Body '{}' -TimeoutSec 5
$lumosConversationId = $lumosCreated.session.conversationId
$lumosBody = @{ text='Use system_ping for pc-one and report the verified result.'; maxOutputTokens=128; authorizeTransientFailover=$false; enableTools=$true } | ConvertTo-Json -Compress
$lumosReply = Invoke-RestMethod -Method Post -Uri "$lumosBase/api/conversations/$lumosConversationId/messages" -Headers $lumosHeaders -ContentType 'application/json' -Body $lumosBody -TimeoutSec 125
$lumosReply.executions | Select-Object toolName, invocationId, targetDeviceId, taskId, status, code, elapsedMilliseconds
$lumosVerifiedPing = @($lumosReply.executions | Where-Object { $_.toolName -eq 'system_ping' -and $_.status -eq 'Completed' -and $_.code -eq 'PongVerified' })
if ($lumosVerifiedPing.Count -eq 1) {
    Invoke-RestMethod -Uri "$lumosBase/api/tasks/$($lumosVerifiedPing[0].taskId)" -Headers $lumosHeaders -TimeoutSec 5
}
Invoke-RestMethod -Uri "$lumosBase/api/providers/health" -Headers $lumosHeaders -TimeoutSec 10
Invoke-RestMethod -Uri "$lumosBase/api/providers/usage" -Headers $lumosHeaders -TimeoutSec 10
Invoke-RestMethod -Method Delete -Uri "$lumosBase/api/conversations/$lumosConversationId" -Headers $lumosHeaders -TimeoutSec 125
Remove-Variable lumosHeaders
```

Never paste the headers/token into chat, URL or logs. HTTP200 means final text was committed, not tool success. Inspect evidence independently. Generic model prose without an executed tool has an empty executions array. Failed model requests may still include completed earlier operations in safe error metadata.

### Troubleshooting this task

| Symptom | Action without revealing secrets |
|---|---|
| Generic startup failure | Check four presence booleans, map/token format and loopback port; do not regenerate existing values |
| /api/tools404 or enableTools rejected | Old binary still running; stop your process and rebuild/start updated Cloud |
|401 /403 | Missing/invalid local Owner token or Device role; never disable auth |
| Offline /UnsupportedDevice | Start authorized Agent; confirm exact registered ID; discovery is a point-in-time snapshot |
| InvalidArguments /UnknownTool | Only closed schemas/two reviewed names accepted; extra instructions cannot expand permission |
| ParallelCallsUnsupported /ModelRoundLimit /TooManyCalls | Safe bounded termination; no parallel support or extra execution |
| Uncertain /TimedOut /Cancelled | Query available task correlation; inspect history before any deliberate resubmission; never auto-replay |
| Provider failure after tool | Execution evidence may remain completed even though visible turn failed; no second execution is needed |
| UsageRestricted /PolicyHold | Respect quota/billing/policy and investigate; no key/project rotation/restarts to evade |
| MissingCredential /AuthenticationFailed | Owner privately checks configured references/API-key type; no raw API errors or diagnostics |
| Missing old sessions/evidence | Intentional memory-only storage/eviction, no recovery or persistent memory |

See AI_TOOL_REGISTRY for hard settings, FUNCTION_CALLING for provider continuation/usage and TOOL_SECURITY for threat/state diagrams. Earlier runbook sections are historical wherever they claim no tools, pending text-conversation verification or automatic next-task scope.

## Task 02.02 — conversations (current)

Normal development verification uses synthetic Gemini stores/fake HTTP and makes no real generation request:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --logger 'console;verbosity=minimal' --results-directory artifacts/task0202 --logger 'trx;LogFileName=final.trx'
postman collection lint postman/collections/local-security
./scripts/Verify-LocalConnectivity.ps1 -RunPostman
```

Actual final build0 warnings/errors;184 tests passed,0 failed/skipped. Real separate-process pong/IPv4-loopback and10 saved unauthorized HTTP assertions passed; none invokes Gemini. Provider live smoke was separately executed by the owner at09:50 on2026-12-21, all three Succeeded; exact evidence in PHASE_02/DEV_LOG. BUG-001 (Project IDs instead of API keys) was corrected by the owner; no source fix was needed for credential validity. Do not print or regenerate credentials.

### Terminal 1 — start Cloud with optional Gemini configuration

Existing owner/device User variables must already be configured using the preserved Phase01 procedure below. These commands retrieve only local auth into process memory, never print values or pass them as arguments. Gemini references resolve lazily inside the Cloud only on explicit owner message submission.

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_PORT = '5140'
$env:LUMOS_GEMINI_CONFIG = (Resolve-Path './config/gemini.providers.json').Path
$env:LUMOS_CONVERSATION_CONFIG = (Resolve-Path './config/conversation.json').Path
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore --no-launch-profile
```

Only127.0.0.1 listens. Without explicit path variables, Cloud reads copied output/config files; rebuild after editing those source files or use absolute paths above. Settings load once, no runtime reload/reset endpoint. Missing/invalid optional files disable generation safely; owner/device credential failure still fails Cloud startup. No key lookup or generation occurs at startup. Stop with Ctrl+C. Agent startup in a second terminal remains unchanged in the preserved Phase01 runbook and is optional for text conversations.

### Terminal 2/3 — owner HTTP examples (potential Gemini charges on message POSTs)

The following are operator recipes, not commands executed by the implementation agent. Creating/listing/reading/deleting sessions and reading monitoring have no model cost. Each explicit message POST can generate billable output and availability retries. Do not automatically replay an uncertain message POST.

```powershell
$conversationBase = 'http://127.0.0.1:5140'
$conversationHeaders = @{ Authorization = 'Bearer ' + [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User') }
$conversationCreated = Invoke-RestMethod -Method Post -Uri "$conversationBase/api/conversations" -Headers $conversationHeaders -ContentType 'application/json' -Body '{}' -TimeoutSec 5
$conversationId = $conversationCreated.session.conversationId
Invoke-RestMethod -Uri "$conversationBase/api/conversations" -Headers $conversationHeaders -TimeoutSec 5

# Explicit owner submission: may incur Gemini API charges.
$conversationBody = @{ text = 'Hello LUMOS. Please reply briefly in English.'; maxOutputTokens = 128; authorizeTransientFailover = $false } | ConvertTo-Json -Compress
$conversationReply = Invoke-RestMethod -Method Post -Uri "$conversationBase/api/conversations/$conversationId/messages" -Headers $conversationHeaders -ContentType 'application/json' -Body $conversationBody -TimeoutSec 125
$conversationReply.session.messages | Select-Object role, content

Invoke-RestMethod -Uri "$conversationBase/api/conversations/$conversationId" -Headers $conversationHeaders -TimeoutSec 125
Invoke-RestMethod -Uri "$conversationBase/api/providers/health" -Headers $conversationHeaders -TimeoutSec 10
Invoke-RestMethod -Uri "$conversationBase/api/providers/usage" -Headers $conversationHeaders -TimeoutSec 10
Invoke-RestMethod -Method Delete -Uri "$conversationBase/api/conversations/$conversationId" -Headers $conversationHeaders -TimeoutSec 125
Remove-Variable conversationHeaders
```

For a next turn, POST only the next text to the same ID; Cloud supplies bounded prior visible turns, correct roles and configured system instructions. Do not send system/role/owner/tool fields. History returns untrusted plain text; never execute it or render raw HTML. Device tokens authorize none of these routes.

### Owner-only live conversation smoke — possible API charges

**Not run by the implementation agent.** Once Cloud is running and the owner accepts possible charges:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
./scripts/Verify-Conversation.ps1 -AllowApiCharges
# Optional literal loopback root for another local port:
# ./scripts/Verify-Conversation.ps1 -AllowApiCharges -BaseUrl 'http://127.0.0.1:5141'
```

At most two harmless128-token message POSTs, failoverfalse. Existing per-provider availability retries can make up to3 physical attempts each (up to6 overall); default settings allow2 each. No project rotation, automatic reconfiguration or retry of whole conversation submissions. Script requires charge flag before owner-token lookup, validates loopback URL, disables redirects/cookies, uses270-second total/125-second HTTP deadlines and separate5-second cleanup. It creates one temporary session, remembers/retrieves a harmless code word, checks4 visible messages and deletes only its own UUID. Model output/code word are never printed. A cleanup warning means session expires by TTL; no arbitrary deletion.

Expected output shape only, **not live evidence**:

```text
CONVERSATION: id=<uuid> turn=1 status=Succeeded elapsedMs=<n> inputTokens=<n or unknown> outputTokens=<n or unknown> totalTokens=<n or unknown>
CONVERSATION: id=<same uuid> turn=2 status=Succeeded elapsedMs=<n> inputTokens=<n or unknown> outputTokens=<n or unknown> totalTokens=<n or unknown>
MULTI-TURN VERIFIED: id=<same uuid> turns=2 visibleMessages=4 codeWordCorrelated=True
```

Provide only sanitized output/date/configured model for review. Live provider smoke success is not live conversation success; keep conversation acceptance unchecked until this actual owner execution succeeds. Missing opt-in refuses before lookup; raw script/auth/provider exceptions are suppressed.

### Conversation troubleshooting and limitations

| Symptom | Safe interpretation / action |
|---|---|
| 401 /403 | Missing/invalid local owner auth or Device role; never put tokens in URL/body or disable auth |
| 400 /413 | Wrong JSON/unknown fields/empty UUID/text/output bound, or conversation body exceeds64 KiB; inspect only nonsecret shape |
| 404 | Unknown, foreign, deleted, expired or malformed session ID; restart also loses sessions |
| 429 Busy | Per-session operation queue full; stop parallel submissions and inspect current history before deliberate retry |
| 503 CapacityExceeded | Bounded session capacity; review/delete owned sessions or allow TTL, not blind restarts |
| 503 ProviderUnavailable | Check safe monitoring configurationStatus, trusted config path/model/reference spelling; missing setup does not affect ping |
| 503 MissingCredential/AuthenticationFailed | Owner checks credential type/scope/restrictions without printing values; a Project ID is not an API key. API_KEY_INVALID now maps to AuthenticationFailed; no alternate-key fallback |
| 503 UsageRestricted/PolicyHold/LocalRateLimited/CoolingDown | Respect upstream/local limits and operator investigation; do not rotate projects/keys or reset instances to evade restrictions |
| 502 | Provider failed/blocked/invalid/uncertain/output-limited answer; history not partially appended, remote charges possible |
| 504 / cancellation | Whole operation/provider budget or caller abort; remote work or an earlier commit may already exist; inspect history before another deliberate submission |
| Missing old context | Complete pairs trimmed by physical/context limits; no automatic summary/memory retrieval |
| Missing sessions after restart | Intentional in-memory storage; no recovery/database/durable idempotency |
| Unexpected model claim | Text is untrusted, not evidence of execution; no tools/PC access/function calling are available |

Configure limits/personality only in nonsecret conversation.json (table in CONVERSATION_ENGINE); owner display name is not auth identity. Do not add keys, private personal data or file contents to system instructions. User environment is not an encrypted production vault; string memory cannot promise erasure. Cost estimates are not bills/hard caps. Stop after Task02.02 owner review; no Task02.03/commit/push/deployment automatically. Older procedures below describe preserved checkpoints where superseded.


## Phase 02 / Task 01 — provider infrastructure (current)

Phase01 closure was approved in the addendum; its security limitations and exact owner pong remain in PHASE01. Do not modify/regenerate the owner's already configured Gemini keys. Current source names only LUMOS_GEMINI_KEY_01/02/03; do not print values, dump environment/configuration or put credentials in command-line arguments.

Build and normal tests (no real provider factory/keys or live Gemini HTTP):

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --results-directory artifacts/phase02 --logger 'trx;LogFileName=providers.trx'
```

Actual evidence: six-project Debug build0 warnings/errors and121 tests passed. New Gemini tests use synthetic stores and fake HTTP handlers; existing actual loopback SignalR tests remain. No new NuGet package. `./scripts/Verify-LocalConnectivity.ps1` remains a local-only regression check; it does not call Gemini.

### Nonsecret configuration review

`config/gemini.providers.json` supplies providers, model/priority, logical refs and resilience/rate/optional USD cost inputs. Schema/defaults are in GEMINI_INTEGRATION; unknown/unsafe properties fail closed. Default modelgemini-3.5-flash-lite is configurable; owner project access is unverified. Both alternate targets defaultfalse; normal requests must independently authorize availability failover. Do not enable flags/change priority/reset instances to route around quota/billing/policy restrictions. Prices defaultnull; do not infer zero cost. No provider endpoint exists in Cloud; library use is future integration, not a deployed service.

### Owner-only live smoke — possible API charges

**Only the owner should execute this after reviewing possible API charges. The implementation agent did not execute it.** Normal tests/CI must never run this command or use real credentials. Build first, then run explicitly in a Windows PowerShell terminal:

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges
# Optional currently supported model override (nonsecret name only):
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges -Model gemini-3.5-flash-lite
# Optional owner-selected nonsecret configuration file:
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges -ConfigurationPath './config/gemini.providers.json'
```

Each invocation is a **new potentially chargeable run**. With the supplied config: up to three generation attempts, one independently per provider, fixed `Reply with only OK.` text, output cap128 each, default30-second per-provider logical deadline. No model-list/token-count/billing API probes, retries, automatic failover or key rotation. Missing credential stops that provider before HTTP. The helper reports only safe provider status, whole-probe elapsed milliseconds and available input/output/total/thought/cached counts; no model text or auth exception. Console Ctrl+C cancels the current operation and skips remaining probes. API processing/charges may already have occurred before cancellation.

Expected output **shape only, not actual live evidence**:

```text
provider=gemini-primary status=<safe outcome> elapsedMs=<number> inputTokens=<number or unknown> outputTokens=<number or unknown> totalTokens=<number or unknown> thoughtTokens=<number or unknown> cachedTokens=<number or unknown>
```

Script and console refuse missing explicit acknowledgment before store lookup. Internal helper also checks acknowledgment and overrides normal retry/target settings. Owner console resolves Process first, then Windows User if Process absent/empty; it does not require re-entering or regenerating existing keys. A nonempty malformed Process override fails closed. If a process has a stale override, owner can open a fresh terminal or deliberately fix that override without displaying values; implementation never changes it automatically. Linux production defaults Process-only; a reviewed vault adapter can implement ISecretStore later.

Exit0 means every configured provider returned usable text in that run;1 means at least one nonsuccess/incomplete result;2 means invocation/config/runtime refusal;3 cancelled (PowerShell converts nonzero to a fixed safe error). Collect only sanitized output lines/date/model/config reference for review. **Do not mark live verification complete until the owner supplies successful actual output.** Nonempty references,121 tests and the no-opt-in refusal check do not establish API access.

| Safe outcome | Action without exposing values |
|---|---|
| MissingCredential | Check logical reference spelling/scope/permission or stale Process override; do not dump values or silently try other keys |
| AuthenticationFailed | Owner checks the specific project's credential validity/restrictions; no automatic fallback or regeneration |
| UsageRestricted / PolicyHold | Stop functional requests; owner reviews Google quota/billing/policy/API access. Do not cycle projects/keys or reset state to evade limits |
| InvalidRequest | Review model identifier, supported Developer API/model access and bounded text/output fields; raw error intentionally suppressed |
| ContentBlocked | Respect provider content decision; no alternate-project fallback |
| ServiceUnavailable / CoolingDown | Respect Retry-After/circuit; only explicitly authorized availability policy may select another target |
| LocalRateLimited | Wait for local rate window; do not route around configured ceiling |
| DeadlineExceeded / TransportFailure / Cancelled | Outcome/charges may be uncertain; no automatic retry/failover for uncertain transport/deadline |
| OutputLimited | Output cap reached without text; still only one attempt, no automatic larger/second generation. Owner may choose a suitable model in a separately acknowledged run |
| InvalidResponse | Schema/size/usage invalid; do not log raw body or treat mocked compatibility as live proof |

No live provider verification, production vault, durable usage/billing ledger, distributed rate/hold enforcement, hard spending cap or model/tool orchestration is implemented. See API_KEY_MANAGEMENT/API_USAGE_TRACKING/SECURITY. Stop at Task02.01 owner review; do not commit/push automatically.

## Preserved Phase 01 runbook
Task 02 runs locally only. See PHASE_01 for authorization and final review gate. Current procedures precede the retained historical foundation runbook below. Commands here are recipes; DEV_LOG distinguishes actual verification runs. Run as a standard Windows user in `F:\My\cd\cd.LUMOS`.

## Task 02 — build and automated verification

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore --results-directory artifacts/task02 --logger 'trx;LogFileName=connectivity.trx'
./scripts/Verify-LocalConnectivity.ps1
# Optional saved HTTP checks; requires the installed Postman CLI, no login:
postman collection lint postman/collections/local-security
./scripts/Verify-LocalConnectivity.ps1 -RunPostman
```

The script starts only its own built DLL processes with fresh RNG credentials in child process environments, uses an ephemeral loopback port, submits/retrieves a correlated pong, inspects actual Windows listener bindings and checks captured process logs for its credentials. It stops only its own temporary children in finally. Its 60-second overall deadline bounds polling and optional Postman execution; shutdown cleanup is separate. It does not change User credentials, write secret files or deploy. Postman checks send no credentials, use --no-report-events and are supplementary to the full real-SignalR xUnit suite. CLI 1.74.0 reports no authorization data but still runs these local requests; no login/update/workspace creation is needed. Normal .NET tests do not depend on Postman.

## Task 02 — configure operator development credentials

The following optional manual setup writes **User-scope environment variables outside this repository** so separate terminals can retrieve the same values without putting credentials in process arguments or command history. Execute deliberately as the owner; these commands were not executed by the implementation agent. User-scope environment is not an encrypted secret vault and persists until cleanup; restrict this to isolated local development. Do not print variables, enable transcripts containing expanded secret values, or paste tokens into chat/logs. Production requires another identity mechanism and TLS.

Run once in a setup PowerShell terminal (no token values are printed):

```powershell
$taskOwnerToken = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$taskDeviceToken = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
[Environment]::SetEnvironmentVariable('LUMOS_OWNER_TOKEN', $taskOwnerToken, 'User')
[Environment]::SetEnvironmentVariable('LUMOS_DEVICE_TOKENS', (@{ 'pc-one' = $taskDeviceToken } | ConvertTo-Json -Compress), 'User')
[Environment]::SetEnvironmentVariable('LUMOS_DEVICE_TOKEN', $taskDeviceToken, 'User')
[Environment]::SetEnvironmentVariable('LUMOS_DEVICE_ID', 'pc-one', 'User')
Remove-Variable taskOwnerToken, taskDeviceToken
```

Cloud token mapping format is a JSON object from device ID to token, 1–16 entries. Every token must be a distinct canonical Base64 encoding of exactly 32 random bytes. Device IDs allow 1–64 ASCII letters/digits/._-. No default/reusable credentials exist. Both programs reject command-line application configuration; the .NET CLI's own --project/--no-build options are unaffected.

## Task 02 — Terminal 1: Cloud

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_OWNER_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
$env:LUMOS_DEVICE_TOKENS = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$env:LUMOS_DEVICE_TOKEN = $null
$env:LUMOS_DEVICE_ID = $null
$env:LUMOS_PORT = '5140'
dotnet run --project src/Lumos.Cloud/Lumos.Cloud.csproj --no-build --no-restore --no-launch-profile
```

Only `127.0.0.1:5140` listens. LUMOS_PORT can select another port (1–65535); update the Agent/client URL accordingly. ASPNETCORE_URLS, Kestrel settings, launch profile applicationUrl and appsettings do not override the coded listener. Port 0 is reserved for the internal integration fixture. No forwarded-header trust or public binding exists. The host deliberately runs Production environment semantics to avoid detailed development exception responses, even when launched from the Development profile. Framework diagnostic logs are suppressed; safe application task IDs/statuses remain visible. Missing credentials or port/startup failure prints a fixed generic error and exits 2 before serving authenticated work.

## Task 02 — Terminal 2: Agent

```powershell
Set-Location -LiteralPath 'F:\My\cd\cd.LUMOS'
$env:LUMOS_DEVICE_ID = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID', 'User')
$env:LUMOS_DEVICE_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
$env:LUMOS_OWNER_TOKEN = $null
$env:LUMOS_DEVICE_TOKENS = $null
$env:LUMOS_CLOUD_URL = 'http://127.0.0.1:5140'
dotnet run --project src/Lumos.Agent/Lumos.Agent.csproj --no-build --no-restore
```

Wait for `Agent registered`. This process stays running until Ctrl+C. It opens only an outbound WebSocket. The URL must use a literal loopback IP and HTTP, with no credentials/query/fragment/custom path. Initial connection failures retry with delay 250 ms doubling to at most five seconds; each start/register operation has a five-second deadline. Established disconnects use automatic delays 0/1/2/5 seconds and re-register; exhausted reconnect restarts the initial retry loop. Ctrl+C cooperatively stops the worker; stop/disposal each have bounded deadlines. The only tool is fixed pong; no shell, filesystem, GUI, Codex or model operation exists.

## Task 02 — Terminal 3: owner ping and retrieval

```powershell
$taskBaseUrl = 'http://127.0.0.1:5140'
$taskOwnerHeaders = @{ Authorization = 'Bearer ' + [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User') }
Invoke-RestMethod -Uri "$taskBaseUrl/api/agents" -Headers $taskOwnerHeaders -TimeoutSec 5
$taskId = [guid]::NewGuid()
$taskCreated = [DateTimeOffset]::UtcNow
$taskBody = @{
    taskId = $taskId.ToString()
    protocolVersion = 1
    targetDeviceId = 'pc-one'
    tool = 'system.ping'
    createdAtUtc = $taskCreated.ToString('O')
    expiresAtUtc = $taskCreated.AddMinutes(1).ToString('O')
} | ConvertTo-Json -Compress
$taskAccepted = Invoke-RestMethod -Method Post -Uri "$taskBaseUrl/api/tasks" -Headers $taskOwnerHeaders -ContentType 'application/json' -Body $taskBody -TimeoutSec 5
$taskWaitUntil = [DateTimeOffset]::UtcNow.AddSeconds(10)
do {
    $taskSnapshot = Invoke-RestMethod -Uri "$taskBaseUrl/api/tasks/$taskId" -Headers $taskOwnerHeaders -TimeoutSec 5
    if ($taskSnapshot.status -notin @('Dispatched', 'Running')) { break }
    if ([DateTimeOffset]::UtcNow -ge $taskWaitUntil) { throw 'Timed out waiting for ping result.' }
    Start-Sleep -Milliseconds 100
} while ($true)
$taskSnapshot
if ($taskSnapshot.status -ne 'Succeeded' -or $taskSnapshot.result.output -ne 'pong' -or $taskSnapshot.result.taskId -ne $taskId.ToString()) { throw 'Ping correlation or status failed.' }
Remove-Variable taskOwnerHeaders
```

Expected: 202 accepted with Location /api/tasks/{id}; snapshot eventually Succeeded, output pong and identical task ID. Timestamp strings must have UTC offset zero (O-format +00:00 is accepted); lifetime maximum five minutes. No extra JSON fields or executable arguments are permitted. Acknowledgment/result can arrive before the 202 response, so its snapshot need not remain Dispatched. GET lazily records expiry if necessary.

## Task 02 — errors, reconnect and cleanup

| Symptom | Meaning / action |
|---|---|
| Exit 2 before startup | Check required environment configuration/port without printing credentials; generic errors intentionally omit details |
| 401 | Header absent/invalid; no token in URLs; use correctly generated credentials |
| 403 | Wrong owner/device role or unrelated device/connection; do not share identities |
| 400 InvalidRequest/UnsupportedProtocol/UnsupportedTool | Inspect safe request shape, version=1, system.ping and UTC timestamps; never add commands |
| 404 UnknownTask | ID is absent or Cloud restarted; do not assume execution failed |
| 409 DuplicateTask | ID already reserved; retrieve existing status instead of minting a retry ID |
| 410 Expired | Deadline elapsed; late execution/results rejected; confirm clock and intended lifetime |
| 503 AgentOffline | No current authenticated target connection; wait for registration, then retry same unreserved ID if still valid |
| 503 CapacityExceeded | Cloud retained 4096 IDs, or Agent live cache full; stop submissions, inspect state; restart loses dedup/history |
| 503 DispatchUnavailable / HTTP request cancelled | Delivery outcome uncertain; GET by the original ID, do not blindly retry side effects |
| Agent repeatedly retries | Verify Cloud address/port/token mapping and device ID; only one active connection per device; Ctrl+C stops retry |
| UnknownTask when replaying cached results | Expected after Cloud restart; state was volatile; cached result replay does not re-execute tools |
| Port conflict | Choose another loopback port and matching client URL; do not kill unrelated processes |

Stop Agent and Cloud with Ctrl+C before revoking/changing environment credentials. Cloud loads its immutable credential snapshot once; restart is required to apply changes. Disconnect does not reset task state. There is no automatic redispatch, durable reconciliation or cancel-task HTTP API in this slice. Agent cache survives a connection change but not a process restart. Review unresolved task IDs before restarting either process.

Optional cleanup of the **manual User-scope variables created above**, executed by the owner after stopping both processes:

```powershell
foreach ($taskKey in @('LUMOS_OWNER_TOKEN', 'LUMOS_DEVICE_TOKENS', 'LUMOS_DEVICE_TOKEN', 'LUMOS_DEVICE_ID')) {
    [Environment]::SetEnvironmentVariable($taskKey, $null, 'User')
    [Environment]::SetEnvironmentVariable($taskKey, $null, 'Process')
}
$env:LUMOS_CLOUD_URL = $null
$env:LUMOS_PORT = $null
```

Do not commit/push Task 02 changes automatically. Owner must review the diff, credential limitations, test evidence and Phase 01 exit criteria. No Phase 02/deployment procedure is enabled here.

## Historical foundation runbook — superseded by Task 02 above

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
