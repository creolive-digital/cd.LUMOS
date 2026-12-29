# Phase 06 — Ubuntu Cloud Infrastructure, Nginx, SQL Server 2025, Secure Remote Connectivity

## Overview

Phase 06 delivers production infrastructure: Ubuntu hosting, Nginx reverse proxy, SQL Server 2025
integration, secure remote Windows Agent connectivity, production deployment scripts, monitoring
endpoints, and security hardening. All 9 tasks are complete.

**Final acceptance — 2026-12-29**

| Check | Result |
|---|---|
| `dotnet test` (737 tests) | **737 passed, 0 failed, 0 skipped** |
| `node --test Verify-MobileShell.mjs` (15 tests) | **15 passed, 0 failed** |
| Release publish (Blazor WASM) | Succeeded |
| Build warnings | 1 pre-existing XML-comment warning (non-blocking) |

## Task summary

| Task | Deliverables | Status |
|---|---|---|
| 06.01 Security hardening | `ActionApproval.RequesterSessionIdHash` + `RequestCorrelationId`; session-binding enforcement in `ActionApprovalCoordinator.ValidateAndConsumeAsync`; `WorkflowExecutionEngine` real executor; `AgentReconnectPolicy` bounded backoff | Complete |
| 06.02 Production configuration | `Configuration/DeploymentMode.cs`; `Configuration/ProductionConfiguration.cs` (fail-closed, `JsonUnmappedMemberHandling.Disallow`, `ValidateForProduction()`, `GetTrustedProxyAddresses()`); `Program.cs` production mode startup | Complete |
| 06.03 SQL Server 2025 | `DesignTimeDbContextFactory` for `dotnet ef migrations`; `deploy/ubuntu/sql/` scripts (provision-database, create-login, runtime-permissions, verify-schema) | Complete |
| 06.04 Secure remote Agent | `AgentSettings.IsRemoteHttps`; HTTP allowed on loopback only, HTTPS allowed on any host; `AgentReconnectPolicy` (0 s→2 s→5 s→10 s→30 s→60 s, never null) | Complete |
| 06.05 Nginx + HTTPS | `deploy/ubuntu/nginx/lumos.conf.template` (Variant A: Let's Encrypt HTTPS; Variant B: HTTP SSH-tunnel only); HSTS, CSP, X-Frame-Options, WebSocket upgrade map | Complete |
| 06.06 Ubuntu hosting | `deploy/ubuntu/systemd/lumos-cloud.service.template`; `deploy/ubuntu/prepare-host.sh`; hardened systemd unit (NoNewPrivileges, PrivateTmp, ReadWritePaths) | Complete |
| 06.07 Logging and monitoring | `Health/HealthEndpoints.cs` (`/health/live`, `/health/ready`, `/health/status`, `/health/db`); `deploy/ubuntu/health-check.sh`; `deploy/ubuntu/backup.sh` | Complete |
| 06.08 Deployment automation | `deploy/ubuntu/deploy.sh`; `deploy/ubuntu/rollback.sh`; `deploy/ubuntu/preflight.sh`; `deploy/ubuntu/vps-preflight.sh`; `scripts/Publish-Lumos.ps1`; `scripts/Verify-Deployment.ps1`; `deploy/ubuntu/config/production.example.json`; `deploy/ubuntu/config/cloud.env.example` | Complete |
| 06.09 Final testing | 737 .NET tests, 15 JS tests, Blazor publish | Complete |

## New source files

### Lumos.Cloud
- `src/Lumos.Cloud/Configuration/DeploymentMode.cs` — `LocalDevelopment` / `Production` enum
- `src/Lumos.Cloud/Configuration/ProductionConfiguration.cs` — strongly typed, fail-closed config record
- `src/Lumos.Cloud/Health/HealthEndpoints.cs` — four health routes
- `src/Lumos.Cloud/Workflow/WorkflowStepDefinition.cs` — step schema with `Validate()`
- `src/Lumos.Cloud/Workflow/WorkflowExecutionEngine.cs` — step dispatcher; blocks L3 (`screen.*`) in workflows

### Lumos.Agent
- `src/Lumos.Agent/AgentReconnectPolicy.cs` — `IRetryPolicy`; caps at 60 s; never returns null

### Lumos.Persistence
- `src/Lumos.Persistence/DesignTimeDbContextFactory.cs` — `IDesignTimeDbContextFactory<LumosDbContext>`; `LUMOS_EF_PROVIDER=sqlserver` selects SQL Server

## Modified source files

| File | Change |
|---|---|
| `src/Lumos.Persistence/Entities/ActionApproval.cs` | Added `RequesterSessionIdHash`, `RequestCorrelationId` |
| `src/Lumos.Persistence/LumosDbContext.cs` | Entity config for new fields; index on `RequesterSessionIdHash` |
| `src/Lumos.Cloud/ActionApprovalCoordinator.cs` | Session-binding validation (`CryptographicOperations.FixedTimeEquals`); `HashSessionId()` helper |
| `src/Lumos.Cloud/Browser/BrowserApprovalEndpoints.cs` | Passes session hash to coordinator |
| `src/Lumos.Cloud/Browser/BrowserCapabilityEndpoints.cs` | Passes session hash to `ValidateAndConsumeAsync` |
| `src/Lumos.Cloud/Browser/BrowserWorkflowEndpoints.cs` | Added `ExecuteWorkflowAsync`, `CancelExecutionAsync` |
| `src/Lumos.Cloud/Browser/BrowserGatewayOptions.cs` | `FromProduction(ProductionConfiguration)` factory; public-origin validation |
| `src/Lumos.Cloud/CloudApplication.cs` | `UseForwardedHeaders` (KnownIPNetworks); security headers middleware; `HealthEndpoints.Map`; production config wiring |
| `src/Lumos.Cloud/Program.cs` | Production mode: loads `LUMOS_PRODUCTION_CONFIG`, calls `ValidateForProduction()` |
| `src/Lumos.Agent/AgentSettings.cs` | Added `IsRemoteHttps`; allows HTTP loopback or HTTPS any-host |
| `src/Lumos.Agent/AgentRuntime.cs` | `WithAutomaticReconnect(new AgentReconnectPolicy())` |

## New test files

- `tests/Lumos.Tests/ProductionConfigurationTests.cs` — 20 unit tests
- `tests/Lumos.Tests/SecurityHardeningTests.cs` — 11 persistence + hash tests
- `tests/Lumos.Tests/HealthEndpointTests.cs` — 11 integration tests
- `tests/Lumos.Tests/Phase06Tests.cs` — 15 unit/integration tests

## Deploy artifacts

```
deploy/ubuntu/
  vps-preflight.sh         read-only VPS diagnostic
  preflight.sh             deployment readiness checks
  prepare-host.sh          creates service user and directory structure
  deploy.sh                versioned release deploy with health check
  rollback.sh              revert to previous release
  health-check.sh          polls /health/live
  backup.sh                documents SQL Server backup procedure
  nginx/lumos.conf.template
  systemd/lumos-cloud.service.template
  config/production.example.json
  config/cloud.env.example
  sql/provision-database.sql
  sql/create-login.sql
  sql/runtime-permissions.sql
  sql/verify-schema.sql
scripts/
  Publish-Lumos.ps1        dotnet publish → self-contained linux-x64 tar.gz
  Verify-Deployment.ps1    health check against deployed HTTPS endpoint
```

## Owner actions required before first production deploy

1. Provision Ubuntu VPS; run `deploy/ubuntu/prepare-host.sh`
2. Install .NET 10 runtime, Nginx, SQL Server 2025 on the VPS
3. Obtain TLS certificate for the domain (Let's Encrypt or CA)
4. Copy `deploy/ubuntu/nginx/lumos.conf.template` → `/etc/nginx/sites-available/lumos`; replace `PLACEHOLDER_DOMAIN`
5. Create `/etc/lumos/production.json` from `deploy/ubuntu/config/production.example.json`
6. Create `/etc/lumos/cloud.env` from `deploy/ubuntu/config/cloud.env.example`; fill real secrets
7. Run SQL provisioning scripts against SQL Server
8. Run `scripts/Publish-Lumos.ps1 -Version 6.0.0` to build the artifact
9. Copy artifact to VPS; run `deploy/ubuntu/deploy.sh --version 6.0.0 --artifact ...`
10. Run `scripts/Verify-Deployment.ps1 -BaseUrl https://your-domain`

No automatic commit or push. No automatic deployment.
