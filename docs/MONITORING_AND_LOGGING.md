# Monitoring and Logging

## Health endpoints

Registered by `Health/HealthEndpoints.cs` (`HealthEndpoints.Map(app, productionConfig)`).

### GET /health/live

- **Auth**: Anonymous
- **Returns**: `200 { "status": "alive" }` if the process is running
- **Purpose**: Load balancer / uptime monitor probe; confirms the process has not crashed
- **Never exposes**: API keys, tokens, connection strings, conversation data

### GET /health/ready

- **Auth**: Anonymous
- **Returns**: `200 { "status": "ready" }` when `BrainRuntime` is initialized; `503` otherwise
- **Purpose**: Startup readiness probe; avoids routing traffic to a partially initialised instance
- **Never exposes**: Provider configuration, model names, private data

### GET /health/status

- **Auth**: Owner Bearer token
- **Returns**:
  ```json
  {
    "version": "6.0.0",
    "activeAgents": 1,
    "providerStatus": { "configured": true },
    "persistenceEnabled": true,
    "schedulerEnabled": true
  }
  ```
- **Purpose**: Owner dashboard health check; version confirmation after deploy
- **Never exposes**: API keys, raw provider URLs, connection strings, session data

### GET /health/db

- **Auth**: Owner Bearer token
- **Returns**: `200 { "status": "connected", "provider": "sqlserver" }` on success; `200 { "status": "skipped" }` when persistence is not configured; `503` on failure
- **Implementation**: Calls `LumosDbContext.Database.CanConnectAsync()` — does not issue any application queries or Gemini calls
- **Never exposes**: The connection string or database credentials

## Shell health check

`deploy/ubuntu/health-check.sh` polls `/health/live` via `curl` with a 10-attempt retry loop
(2 s between attempts). Used by `deploy.sh` and `rollback.sh` after service start.

```bash
bash deploy/ubuntu/health-check.sh
```

## PowerShell deployment verification

`scripts/Verify-Deployment.ps1` checks all public health endpoints against a live HTTPS deployment:

```powershell
.\scripts\Verify-Deployment.ps1 -BaseUrl https://lumos.example.com
.\scripts\Verify-Deployment.ps1 -BaseUrl https://lumos.example.com -OwnerToken $env:LUMOS_OWNER_TOKEN
```

Steps:
1. `GET /health/live` — anonymous; retries up to `MaxRetries` times
2. `GET /health/ready` — anonymous
3. `GET /health/status` — owner auth; prints version and agent count if `-OwnerToken` provided

The script does not print the token value.

## Structured logging

The systemd unit sets:

```
StandardOutput=journal
StandardError=journal
SyslogIdentifier=lumos-cloud
```

All process output is captured by journald. View logs:

```bash
journalctl -u lumos-cloud -f           # follow
journalctl -u lumos-cloud -n 200       # last 200 lines
journalctl -u lumos-cloud --since today
```

The application uses ASP.NET Core's default `ILogger`. Framework logs (`Microsoft.*`) are
filtered to `LogLevel.None` in `CloudApplication.Build()` to suppress verbose request pipeline
noise. Only application-namespace logs are emitted.

Minimum log level in production is controlled by `ProductionConfiguration.LogLevel`
(default `"Information"`). Set to `"Warning"` to reduce volume; `"Debug"` for diagnostics
(not recommended in production — may surface request path detail).

## Security header monitoring

All responses include:
- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy: strict-origin-when-cross-origin`
- `Permissions-Policy: microphone=(), camera=(), geolocation=()`

Nginx adds `Strict-Transport-Security` with `max-age=63072000; includeSubDomains; preload`
(see `deploy/ubuntu/nginx/lumos.conf.template`).

## Database backup

`deploy/ubuntu/backup.sh` documents the SQL Server backup procedure. It does not execute the
backup automatically. The DBA must run the printed `BACKUP DATABASE` statement using an account
with `BACKUP DATABASE` permission. The script outputs the target path and a retention reminder
(keep 7 days, delete older with `find`).
