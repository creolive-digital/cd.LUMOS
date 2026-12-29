# Remote Agent connectivity

How the Windows Agent connects to the Cloud server over a public HTTPS endpoint.

## Architecture

```
Windows Agent (remote)
    │
    │  HTTPS + SignalR (outbound only)
    ▼
Nginx (VPS, port 443, TLS termination)
    │
    │  HTTP (loopback, port 5140)
    ▼
Lumos.Cloud (Kestrel, 127.0.0.1:5140)
```

The Agent establishes an outbound SignalR connection. Cloud never initiates connections to the Agent.

## AgentSettings validation

`AgentSettings` (src/Lumos.Agent/AgentSettings.cs) validates the Cloud URL at startup:

| URL scheme | Hostname | Allowed | IsRemoteHttps |
|---|---|---|---|
| `http://` | loopback (127.0.0.1) | Yes | false |
| `https://` | any | Yes | true |
| `http://` | non-loopback | No — throws | — |

There is no `ServerCertificateCustomValidationCallback` override. Standard .NET certificate validation applies. Never bypass certificate validation; use a CA-trusted or properly configured self-signed certificate.

## AgentReconnectPolicy

`AgentReconnectPolicy` (src/Lumos.Agent/AgentReconnectPolicy.cs) implements `IRetryPolicy` for `WithAutomaticReconnect`:

| Attempt | Delay |
|---|---|
| 0 | 0 s (immediate) |
| 1 | 2 s |
| 2 | 5 s |
| 3 | 10 s |
| 4 | 30 s |
| 5+ | 60 s (cap) |

`NextRetryDelay` never returns null — the Agent always retries. This allows the owner to restart Cloud without reconfiguring or restarting the Agent. The 60-second cap prevents unbounded reconnect storms.

## Remote configuration

On the Windows Agent host:

```powershell
$env:LUMOS_CLOUD_URL   = 'https://your-domain.example.com'
$env:LUMOS_DEVICE_ID   = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',   'User')
$env:LUMOS_DEVICE_TOKEN = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
```

`LUMOS_CLOUD_URL` must use `https://` for a remote VPS. HTTP is only accepted on loopback.

## Certificate requirements

- The VPS domain must have a valid TLS certificate (Let's Encrypt or CA-signed).
- SQL Server 2025 (loopback) also requires `Encrypt=true; TrustServerCertificate=false` — a separate certificate configured for the SQL Server instance.
- Never use `TrustServerCertificate=true` as a workaround in production.

## SignalR hub

The Agent connects to `/agentHub`. Authentication uses the device bearer token. The hub is served by Cloud's Kestrel listener; Nginx proxies the WebSocket upgrade (via `proxy_set_header Upgrade $http_upgrade`).

## Security constraints

- Tokens are never passed as process arguments or logged.
- The Agent runs as a standard user; it does not require admin privileges.
- No capability is executed without first passing through Cloud's task lifecycle validation.
