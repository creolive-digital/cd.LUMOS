# Production Configuration

## Overview

`ProductionConfiguration` (`src/Lumos.Cloud/Configuration/ProductionConfiguration.cs`) is a
`sealed record` that holds all nonsecret production settings. It is loaded from a JSON file at
startup; the application refuses to start if the file is missing or invalid.

Secrets (tokens, database passwords, API keys) are never stored in this file. They belong in
`/etc/lumos/cloud.env` (owner `root:lumos`, mode `0640`).

## Environment variables

| Variable | Description |
|---|---|
| `LUMOS_DEPLOY_MODE` | `Production` or `LocalDevelopment` (default). |
| `LUMOS_PRODUCTION_CONFIG` | Absolute path to the JSON file (e.g. `/etc/lumos/production.json`). Required when `LUMOS_DEPLOY_MODE=Production`. |

## Properties

| Property | JSON key | Type | Default | Constraint |
|---|---|---|---|---|
| `PublicOrigin` | `publicOrigin` | `string?` | — | Required in Production; absolute HTTPS URI |
| `TrustedProxies` | `trustedProxies` | `string` | `"127.0.0.1"` | Comma-separated IPv4/IPv6 addresses |
| `InternalPort` | `internalPort` | `int` | `5140` | 1–65535 |
| `BrowserPort` | `browserPort` | `int` | `0` | 0 = disabled; use Nginx TLS instead |
| `RequireHttps` | `requireHttps` | `bool` | `true` | — |
| `SessionIdleTimeoutMinutes` | `sessionIdleTimeoutMinutes` | `int` | `120` | 5–1440 |
| `SessionAbsoluteLifetimeHours` | `sessionAbsoluteLifetimeHours` | `int` | `24` | 1–168 |
| `ApiRateLimitPerMinute` | `apiRateLimitPerMinute` | `int` | `300` | 0 = unlimited |
| `MaxRequestBodyBytes` | `maxRequestBodyBytes` | `long` | `65536` | — |
| `LogLevel` | `logLevel` | `string` | `"Information"` | — |
| `DeploymentVersion` | `deploymentVersion` | `string?` | — | Shown in `/health/status` |
| `HealthDetailPublic` | `healthDetailPublic` | `bool` | `false` | — |
| `SchedulerEnabled` | `schedulerEnabled` | `bool` | `true` | — |

## Validation

`ValidateForProduction()` is called at startup in Production mode. It throws
`InvalidOperationException` for any of:

- `PublicOrigin` is null, empty, or not an absolute HTTPS URI
- `InternalPort` is outside 1–65535
- `BrowserPort` is outside 0–65535
- `SessionIdleTimeoutMinutes` is outside 5–1440
- `SessionAbsoluteLifetimeHours` is outside 1–168
- Any entry in `TrustedProxies` is not a parseable IP address

## Fail-closed loading

```csharp
// Program.cs (Production path)
var config = await ProductionConfiguration.LoadAsync(configPath, ct);
config.ValidateForProduction();
```

`LoadAsync` throws `InvalidOperationException` if the file does not exist. This prevents silent
misconfiguration: the process exits with a clear error rather than running in an unknown state.

## Unknown property handling

The record is decorated with `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`.
Any JSON key not present in the record definition causes deserialization to throw. This catches
typos and prevents silent property drift between config files and code.

## Trusted proxy parsing

`GetTrustedProxyAddresses()` splits `TrustedProxies` on commas, trims whitespace, and parses
each entry with `IPAddress.TryParse`. Invalid entries throw `InvalidOperationException`. The
returned list is passed directly to `ForwardedHeadersOptions.KnownProxies`.

## Example file

`deploy/ubuntu/config/production.example.json`:

```json
{
  "publicOrigin": "https://your-domain.example.com",
  "trustedProxies": "127.0.0.1",
  "internalPort": 5140,
  "requireHttps": true,
  "sessionTimeoutMinutes": 60,
  "absoluteSessionTimeoutMinutes": 480,
  "logLevel": "Information",
  "deploymentVersion": "6.0.0",
  "healthDetailPublic": false,
  "schedulerEnabled": true
}
```

Copy to `/etc/lumos/production.json` and replace `publicOrigin` with the real domain.

## File permissions

```
/etc/lumos/production.json   root:lumos  0640  (nonsecret; readable by service user)
/etc/lumos/cloud.env         root:lumos  0640  (secrets; never commit or print)
```

The systemd unit loads `/etc/lumos/cloud.env` via `EnvironmentFile=` and sets
`LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json`.
