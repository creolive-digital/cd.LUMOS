# Phase 07 — Production Deployment, Ubuntu + IP HTTPS + GitHub Actions CI/CD

## Overview

Phase 07 delivers the first live VPS deployment of LUMOS: production blocker corrections, IP-based HTTPS via sslip.io, SQL Server 2025 Docker integration, GitHub Actions release pipeline, and a clean separation between one-time bootstrap provisioning and recurring versioned deployments.

**VPS**: Contabo Ubuntu, IP 207.180.224.129  
**Public port**: 5150 (Nginx HTTPS)  
**Internal port**: 5140 (Kestrel loopback)  
**Public hostname**: 207-180-224-129.sslip.io (sslip.io DNS for Let's Encrypt)  
**Public URL**: https://207-180-224-129.sslip.io:5150

## Task summary

| Task | Description | Status |
|---|---|---|
| 07.01 | Production blocker corrections | Complete |
| 07.02 | Final application integration review | Complete |
| 07.03 | Read-only VPS discovery (vps-preflight.sh) | Complete |
| 07.04 | Port selection and isolated hosting | Complete |
| 07.05 | IP-address HTTPS via sslip.io + Certbot | Complete (documented; cert issuance pending owner action) |
| 07.06 | Existing SQL Server Docker integration | Complete (scripts ready; DB provisioning pending owner action) |
| 07.07 | Production deployment layout | Complete |
| 07.08 | GitHub Actions version-tag workflow | Complete |
| 07.09 | Phase 07 testing | Complete — 760 .NET pass, 15 JS pass |

## Task 07.01 — Production blocker corrections

### Forwarded headers + loopback enforcement

**Bug**: `UseForwardedHeaders` was registered after the loopback enforcement middleware.  
After it ran, `Connection.RemoteIpAddress` became the client's real IP, causing all production browser requests to be rejected with 403.

**Fix** (`CloudApplication.cs`): Added a physical-connection loopback check middleware that runs **before** `UseForwardedHeaders`. This validates the actual TCP peer (Nginx on 127.0.0.1) while allowing `UseForwardedHeaders` to overwrite `RemoteIpAddress` with the forwarded client IP for the rest of the pipeline.

### Browser authentication in production mode

**Bug**: `Program.cs` only loaded `BrowserCredentials` when `browserPort > 0`. In production, `browserPort = 0` (Nginx handles TLS), so browser auth was never initialized and all browser endpoints were unreachable.

**Fix**: Browser credentials are now loaded when `browserPort > 0` **or** `productionConfig != null`.

### Permissions-Policy microphone

**Bug**: `microphone=()` in security headers completely disabled microphone access, breaking Gemini Live voice.

**Fix**: Changed to `microphone=(self)` — allows microphone from the application's own HTTPS origin; camera and geolocation remain fully disabled.

### Configuration inconsistencies fixed

| File | Issue | Fix |
|---|---|---|
| `deploy/ubuntu/config/production.example.json` | `_comment`/`_note` fields fail `JsonUnmappedMemberHandling.Disallow`; wrong field names `sessionTimeoutMinutes`/`absoluteSessionTimeoutMinutes` | Removed comment fields; corrected to `sessionIdleTimeoutMinutes` / `sessionAbsoluteLifetimeHours` |
| `deploy/ubuntu/config/cloud.env.example` | `LUMOS_DEVICE_TOKENS` shown as comma-separated list (wrong); `LUMOS_DB_CONFIG` shown as connection string (wrong — it's a file path) | Corrected both; added `LUMOS_BROWSER_AUTH_CONFIG` |
| `deploy/ubuntu/sql/verify-schema.sql` | Table names `ConversationTurns` and `MemoryEntries` don't match EF model (`ConversationMessages`, `MemoryRecords`) | Fixed all table names; added missing tables |

### Scheduler duplicate-execution protection

Added `ClaimedAtUtc` column to `ScheduledTask`. `GetDueTasksAsync` excludes tasks claimed within the last 10 minutes. `ClaimTaskAsync` performs an atomic `ExecuteUpdateAsync` where `ClaimedAtUtc IS NULL`. Scheduler claims before dispatching and clears the claim after successful schedule advance.

## Production stack

```
Browser / Remote Agent (Windows)
        ↓ HTTPS :5150 (TLS 1.2+, Let's Encrypt via sslip.io)
     Nginx (reverse proxy, security headers, WebSocket upgrade)
        ↓ HTTP 127.0.0.1:5140 (loopback, X-Forwarded-Proto/For/Host)
   Kestrel / Lumos.Cloud
        ↓ EF Core 10 / SQL Server 2025
   SQL Server (127.0.0.1:1433, inside Docker container, never publicly exposed)
```

## Bootstrap vs deploy

| Script | When | What it does |
|---|---|---|
| `deploy/ubuntu/bootstrap.sh` | Once, before first deployment | Creates users, dirs, firewall rules, Nginx config, systemd service, SSH deploy key, DB provisioning instructions |
| `deploy/ubuntu/deploy-helper.sh` | Every release (invoked by GitHub Actions) | Verifies artifact, activates versioned release, restarts service, health check, rollback on failure |
| `.github/workflows/lumos-release-deploy.yml` | On every `v*` tag push | Build + test + publish + transfer + activate + verify |

## New files

```
deploy/ubuntu/bootstrap.sh              one-time VPS provisioning
deploy/ubuntu/deploy-helper.sh          recurring release activation
deploy/ubuntu/config/persistence.example.json  DB config file example
scripts/Setup-BrowserAuth.sh            Linux browser-auth credential setup
.github/workflows/lumos-release-deploy.yml   release pipeline
```

## Modified files

```
src/Lumos.Cloud/CloudApplication.cs     loopback + forwarded-headers fix; microphone=(self)
src/Lumos.Cloud/Program.cs              browser auth in production mode
src/Lumos.Persistence/Entities/ScheduledTask.cs   ClaimedAtUtc property
src/Lumos.Persistence/Repositories/ISchedulerRepository.cs   ClaimTaskAsync
src/Lumos.Persistence/Repositories/SchedulerRepository.cs    claim implementation
src/Lumos.Cloud/SchedulerService.cs    claim before fire; clear after advance
deploy/ubuntu/config/production.example.json  field name corrections
deploy/ubuntu/config/cloud.env.example  token format and DB config corrections
deploy/ubuntu/sql/verify-schema.sql     correct table names
deploy/ubuntu/vps-preflight.sh          Docker, SQL Server, port availability checks
```

## Test results

| Suite | Result |
|---|---|
| `dotnet test` (760 tests) | **760 passed, 0 failed** |
| `node --test Verify-MobileShell.mjs` | **15 passed** |
| Release publish (Blazor WASM) | **Succeeded** |
| Build errors | **0** |

**23 new tests in Phase07Tests.cs** cover: BrowserGatewayOptions production wiring, Permissions-Policy microphone, ProductionConfiguration correct/wrong field names, LocalCredentials token format, scheduler claim duplicate prevention, scheduler stale claim exclusion, release tag validation, sslip.io hostname derivation, IP-based publicOrigin validation.

## Owner actions required before first production deployment

1. Run `bash deploy/ubuntu/vps-preflight.sh` and record findings in `docs/VPS_PREFLIGHT_REPORT.md`
2. Obtain Let's Encrypt cert: `certbot certonly --nginx -d 207-180-224-129.sslip.io`
3. Run `sudo bash deploy/ubuntu/bootstrap.sh --hostname 207-180-224-129.sslip.io` on the VPS
4. Create `/etc/lumos/cloud.env`, `/etc/lumos/production.json`, `/etc/lumos/persistence.json` from examples
5. Run `sudo bash scripts/Setup-BrowserAuth.sh` to set browser login password
6. Provision SQL Server: run `deploy/ubuntu/sql/` scripts as DBA
7. Run EF Core migrations against production SQL Server
8. Add GitHub Actions secrets and variables (see `docs/GITHUB_ACTIONS_DEPLOYMENT.md`)
9. Push first release tag: `git tag v7.0.0 && git push origin v7.0.0`
