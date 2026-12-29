# Systemd Service

LUMOS Cloud runs as a systemd service under the `lumos` user. The service template is at `deploy/ubuntu/systemd/lumos-cloud.service.template`.

## Installation

```bash
# After editing the template to match your paths/ports:
cp deploy/ubuntu/systemd/lumos-cloud.service.template /etc/systemd/system/lumos-cloud.service
systemctl daemon-reload
systemctl enable lumos-cloud
systemctl start lumos-cloud
```

## Key settings

| Setting | Value | Purpose |
|---|---|---|
| `Type` | `exec` | PID tracking; systemd monitors the binary directly |
| `User` / `Group` | `lumos` | Non-root service user |
| `WorkingDirectory` | `/opt/lumos/current` | Active release symlink |
| `ExecStart` | `/opt/lumos/current/Lumos.Cloud` | Self-contained binary |
| `EnvironmentFile` | `/etc/lumos/cloud.env` | Secrets loaded from restricted file |
| `Restart` | `on-failure` | Auto-restart on non-zero exit |
| `RestartSec` | `5s` | Delay before restart |
| `StartLimitBurst` | `3` per 60s | Prevents crash-loop storms |

## Security hardening directives

```ini
NoNewPrivileges=true
PrivateTmp=true
PrivateDevices=true
ProtectSystem=strict
ProtectHome=true
ProtectKernelTunables=true
ProtectKernelModules=true
ProtectControlGroups=true
RestrictSUIDSGID=true
LockPersonality=true
RestrictRealtime=true
RestrictNamespaces=true
RestrictAddressFamilies=AF_INET AF_INET6
```

`MemoryDenyWriteExecute=false` is required for .NET runtime JIT compilation.

## Filesystem access

```ini
ReadOnlyPaths=/opt/lumos /etc/lumos
ReadWritePaths=/var/lib/lumos /var/log/lumos
```

The service binary and configuration are read-only; only the data and log directories are writable.

## Resource limits

```ini
LimitNOFILE=65536
MemoryMax=1G
```

## Logging

Logs go to journald via stdout/stderr:

```ini
StandardOutput=journal
StandardError=journal
SyslogIdentifier=lumos-cloud
```

Query logs:
```bash
journalctl -u lumos-cloud -f              # follow
journalctl -u lumos-cloud --since today   # today only
journalctl -u lumos-cloud -p err          # errors only
```

## Graceful shutdown

`TimeoutStopSec=30s` — systemd sends SIGTERM and waits 30 seconds for the process to drain active connections before sending SIGKILL.

## Kestrel URL

The service sets `ASPNETCORE_URLS=http://127.0.0.1:5140` to bind only to the IPv4 loopback. Nginx is the public listener on port 443.
