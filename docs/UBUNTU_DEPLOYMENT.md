# Ubuntu Deployment

LUMOS Cloud runs as a systemd service on Ubuntu, proxied by Nginx, with SQL Server 2025 for persistence. The service user `lumos` has no login shell and no sudo rights.

## Directory structure

| Path | Purpose | Owner | Mode |
|---|---|---|---|
| `/opt/lumos/releases/<version>/` | Versioned release binaries | `lumos:lumos` | `0755` |
| `/opt/lumos/current` | Symlink to active release | `lumos:lumos` | — |
| `/etc/lumos/production.json` | Nonsecret production config | `root:lumos` | `0640` |
| `/etc/lumos/cloud.env` | Secret env vars (tokens, DB conn) | `root:lumos` | `0640` |
| `/var/lib/lumos/` | Runtime data (backups, etc.) | `lumos:lumos` | `0750` |
| `/var/log/lumos/` | Application logs | `lumos:lumos` | `0755` |

Run `deploy/ubuntu/prepare-host.sh` once to create the user, groups, and all directories.

## Environment variables

Set in `/etc/lumos/cloud.env` (never committed to git):

| Variable | Description |
|---|---|
| `LUMOS_DEPLOY_MODE` | `Production` |
| `LUMOS_PRODUCTION_CONFIG` | `/etc/lumos/production.json` |
| `LUMOS_OWNER_TOKEN` | Bearer token for owner access |
| `LUMOS_DEVICE_TOKENS` | Comma-separated device tokens |
| `LUMOS_DB_CONFIG` | SQL Server connection string (`Encrypt=true;TrustServerCertificate=false`) |

## Deployment sequence

1. **Build and publish** (dev machine):
   ```powershell
   .\scripts\Publish-Lumos.ps1 -Version 6.0.0
   # Produces: artifacts/publish/6.0.0/lumos-cloud-6.0.0-linux-x64.tar.gz
   ```

2. **Copy artifact to VPS** (dev machine, SSH required):
   ```bash
   scp artifacts/publish/6.0.0/lumos-cloud-6.0.0-linux-x64.tar.gz user@vps:/tmp/
   ```

3. **Deploy on VPS** (requires sudo):
   ```bash
   bash deploy/ubuntu/deploy.sh --version 6.0.0 --artifact /tmp/lumos-cloud-6.0.0-linux-x64.tar.gz
   ```
   The script: runs preflight checks, extracts to `/opt/lumos/releases/6.0.0/`, stops the service, activates the symlink, starts the service, and runs a health check.

4. **Verify** (dev machine):
   ```powershell
   .\scripts\Verify-Deployment.ps1 -BaseUrl https://your-domain.example.com
   ```

## Rollback

```bash
bash deploy/ubuntu/rollback.sh
```

The script identifies the previous release directory, prompts for confirmation, switches the symlink, and restarts the service. **Database schema rollback must be coordinated separately** — application rollback does not revert EF Core migrations.

## Service management

```bash
systemctl status lumos-cloud
systemctl restart lumos-cloud
journalctl -u lumos-cloud -f          # live logs
journalctl -u lumos-cloud --since today
```

## Dry-run mode

All deploy scripts support `--dry-run` to print actions without executing them:

```bash
bash deploy.sh --version 6.0.0 --artifact /tmp/artifact.tar.gz --dry-run
bash rollback.sh --dry-run
```
