# Production Architecture

## Stack overview

```
Internet (HTTPS :443)
        |
    [ Nginx ]  — TLS termination, security headers, WebSocket upgrade
        |
    [ Kestrel ]  127.0.0.1:5140  — LUMOS Cloud (ASP.NET Core)
        |
    [ SQL Server 2025 ]  127.0.0.1:1433  — private, never publicly exposed
```

The Windows Agent connects outbound over HTTPS from the owner's PC to Nginx, then via
SignalR to Kestrel. The Agent does not need an inbound port on the VPS.

## Deployment modes

`DeploymentMode` (`src/Lumos.Cloud/Configuration/DeploymentMode.cs`):

| Mode | Description |
|---|---|
| `LocalDevelopment` | SQLite, HTTP loopback only, no Nginx, dev credentials from env vars |
| `Production` | SQL Server 2025, HTTPS via Nginx, `ProductionConfiguration` required, fail-closed startup |

Selected at runtime via `LUMOS_DEPLOY_MODE` environment variable (default: `LocalDevelopment`).

## ProductionConfiguration

`src/Lumos.Cloud/Configuration/ProductionConfiguration.cs` — a `sealed record` loaded from
`LUMOS_PRODUCTION_CONFIG` (path to `/etc/lumos/production.json`).

Key properties:

| Property | Type | Default | Constraint |
|---|---|---|---|
| `PublicOrigin` | `string?` | — | Required; must be absolute HTTPS URI |
| `TrustedProxies` | `string` | `"127.0.0.1"` | Comma-separated IP list |
| `InternalPort` | `int` | `5140` | 1–65535 |
| `RequireHttps` | `bool` | `true` | — |
| `SchedulerEnabled` | `bool` | `true` | — |
| `DeploymentVersion` | `string?` | — | Shown in `/health/status` |
| `LogLevel` | `string` | `"Information"` | — |
| `HealthDetailPublic` | `bool` | `false` | — |

`ValidateForProduction()` throws `InvalidOperationException` on any invalid value.
`JsonUnmappedMemberHandling.Disallow` causes unknown JSON properties to fail closed.

## Forwarded headers (reverse proxy trust)

In Production mode, `CloudApplication.Build()` applies `UseForwardedHeaders()`:

```csharp
var fwdOptions = new ForwardedHeadersOptions
{
    ForwardedHeaders = XForwardedFor | XForwardedProto | XForwardedHost,
    ForwardLimit = 1
};
fwdOptions.KnownProxies.Clear();
fwdOptions.KnownIPNetworks.Clear();
foreach (var addr in productionConfig.GetTrustedProxyAddresses())
    fwdOptions.KnownProxies.Add(addr);
app.UseForwardedHeaders(fwdOptions);
```

This sets `Request.IsHttps` from `X-Forwarded-Proto: https` only when the request comes from
a trusted proxy IP (default: `127.0.0.1`). Arbitrary clients cannot spoof the scheme.

## Security headers middleware

Applied on all responses before routing:

```
X-Content-Type-Options: nosniff
X-Frame-Options: DENY
Referrer-Policy: strict-origin-when-cross-origin
Permissions-Policy: microphone=(), camera=(), geolocation=()
```

## HTTPS enforcement

The browser surface (`/api/browser/*`, WASM static files) is blocked on HTTP:

- **Production**: `httpsOk = context.Request.IsHttps` (set via `X-Forwarded-Proto` above)
- **LocalDevelopment**: `httpsOk = browserPort > 0 && IsHttps && LocalPort == browserPort`

`/health/*` and `/agentHub` are excluded from HTTPS enforcement.

## SQL Server 2025 constraints

- Never exposed to the internet; `localhost:1433` only
- Connection string: `Encrypt=true; TrustServerCertificate=false` — mandatory
- Application account `lumos_app` has DML only (no ALTER, no CREATE, no DROP)
- Schema managed by EF Core migrations; `DesignTimeDbContextFactory` enables `dotnet ef migrations add`

## Remote Windows Agent

`AgentSettings` (`src/Lumos.Agent/AgentSettings.cs`) enforces:

| Scheme | Host | Allowed |
|---|---|---|
| `http` | loopback (127.0.0.1 / ::1) | Yes — local development |
| `https` | any hostname | Yes — production via Nginx |
| `http` | non-loopback | No — rejected at startup |

`IsRemoteHttps` property is `true` when connecting via HTTPS. No
`ServerCertificateCustomValidationCallback` is set; default OS certificate validation applies.
Certificate bypass (`TrustServerCertificate`, custom validators) is not used.

## Directory structure on the VPS

```
/opt/lumos/
  releases/<version>/   versioned release archives
  current -> releases/<version>  symlink; deploy.sh updates atomically
/etc/lumos/
  production.json        nonsecret configuration (owner-readable)
  cloud.env              secrets + connection string (owner root:lumos 0640)
/var/lib/lumos/
  backups/               SQL Server backup files
/var/log/lumos/          log output (journald also captures via systemd)
```
