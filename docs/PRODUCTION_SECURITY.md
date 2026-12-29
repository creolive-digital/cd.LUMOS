# Production security

Security architecture for LUMOS running on Ubuntu with Nginx and SQL Server 2025.

## Security layers

| Layer | Mechanism |
|---|---|
| Network perimeter | Nginx listens on 443 (TLS 1.2+). All other ports are loopback or firewall-blocked. |
| TLS termination | Nginx; Kestrel binds to 127.0.0.1:5140 only. Never exposed publicly. |
| Authentication | Bearer token (LUMOS_OWNER_TOKEN / LUMOS_DEVICE_TOKENS). No query-string auth accepted. |
| Authorization | ASP.NET Core policies: Owner, Device, BrowserOwner. |
| Transport integrity | HTTPS enforced: browser surface blocked on HTTP in production mode. |
| IP restriction | All connections must come from loopback (127.0.0.1). Non-loopback requests return 403. |

## Forwarded headers

In production, `UseForwardedHeaders` is applied before all middleware:

- `KnownIPNetworks.Clear()` and `KnownProxies` populated from `ProductionConfiguration.TrustedProxies` (default `127.0.0.1`).
- `ForwardLimit = 1`: only the first proxy hop is trusted.
- Ambient network trust is explicitly removed. Only the configured proxy IPs may set forwarded headers.
- After processing, `Request.IsHttps` reflects the client-facing scheme set by Nginx via `X-Forwarded-Proto`.

## Security response headers

Applied by middleware to every response:

| Header | Value |
|---|---|
| `X-Content-Type-Options` | `nosniff` |
| `X-Frame-Options` | `DENY` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Permissions-Policy` | `microphone=(), camera=(), geolocation=()` |

HSTS (`max-age=63072000; includeSubDomains; preload`) is set by Nginx, not Kestrel.

## HTTPS enforcement

Browser surface (`/api/browser/*`, WASM static files) and production mode:

- **Production**: `Request.IsHttps` must be true (set by `X-Forwarded-Proto: https` from Nginx). Returns 403 otherwise.
- **LocalDevelopment**: requires direct TLS on the configured `browserPort`. Returns 403 on the HTTP port.
- `/health/*` endpoints are excluded from HTTPS enforcement to allow internal monitoring tools.

## SQL Server

- Binds to `127.0.0.1:1433`. Never exposed to the internet; not opened in the firewall.
- Connection string must include `Encrypt=true`.
- `TrustServerCertificate=true` is prohibited. Use a CA-trusted or self-signed certificate registered with SQL Server.
- Application login `lumos_app` has least-privilege permissions (SELECT/INSERT/UPDATE/DELETE on schema dbo, VIEW DEFINITION). ALTER, CONTROL, BACKUP are explicitly denied.

## Credentials

- `LUMOS_OWNER_TOKEN` and `LUMOS_DEVICE_TOKENS` are stored in `/etc/lumos/cloud.env`.
- File permissions: `root:lumos`, mode `0640`. Not world-readable.
- Never committed to git. Never passed as process arguments. Never logged.
- `LUMOS_DB_CONFIG` (connection string with password) is also in `/etc/lumos/cloud.env`.
- Tokens are 32-byte CSPRNG values, Base64-encoded (44 characters).

## Codex production gate

Codex generation and repository review are unconditionally disabled in production. There is no owner override or environment variable to enable it. The Task 02.04 production gate is enforced in code with no bypass path.

## No query-string auth

The Cloud server rejects any request containing `?access_token=` in the query string with HTTP 400. All credentials must be in the `Authorization: Bearer` header.

## Audit trail

L3 capability approvals and executions are recorded in `ActionApproval` and `CapabilityExecution` with hashed tokens (never raw). Audit records are append-only.
