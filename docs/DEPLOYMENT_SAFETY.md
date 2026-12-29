# Deployment Safety — LUMOS

## Core principle

**Production infrastructure changes (firewall, Nginx, systemd, SQL Server) are NEVER performed by the CI/CD pipeline.**

The pipeline (`lumos-release-deploy.yml`) only:
1. Builds and tests the application
2. Transfers the compiled artifact
3. Invokes `deploy-helper.sh` to activate the versioned release
4. Verifies the health endpoint
5. Rolls back automatically on failure

## Separation of concerns

| Concern | Who | How |
|---|---|---|
| One-time provisioning | Owner | bootstrap.sh (run once) |
| Recurring deployment | GitHub Actions | lumos-release-deploy.yml → deploy-helper.sh |
| SQL Server provisioning | Owner | sqlcmd scripts (manual) |
| EF Core migrations | Owner | dotnet ef (manual or conditional in helper) |
| TLS certificate issuance | Owner | certbot (manual) |
| Secret creation | Owner | /etc/lumos/ files (manual) |

## Safe deploy-helper.sh design

The VPS-side deployment helper (`/opt/lumos/deploy-helper.sh`) is scoped to:

1. **Acquire deployment lock** — `flock` on a lock file; prevents concurrent deployments
2. **Validate artifact** — SHA-256 checksum verification before extraction
3. **Verify bootstrap guard** — fails if `/etc/lumos/deploy-state.json` does not exist (refuses to deploy on unprovisioned server)
4. **Verify existing config** — fails if `/etc/lumos/cloud.env` or `production.json` are missing
5. **Extract to versioned directory** — `/opt/lumos/releases/VERSION/`
6. **Stop old service** — `systemctl stop lumos-cloud`
7. **Update symlink** — `/opt/lumos/current → releases/VERSION/`
8. **Start new service** — `systemctl start lumos-cloud`
9. **Health check** — waits up to 30s for `/health/live` to return 200
10. **Rollback on failure** — restores previous symlink and restarts old version
11. **Prune old releases** — keeps last 2 releases for rollback

## Fail-safe behavior

| Situation | Behavior |
|---|---|
| deploy-state.json missing | deploy-helper.sh exits 1; no deployment |
| cloud.env missing | deploy-helper.sh exits 1; no deployment |
| Checksum mismatch | deploy-helper.sh exits 1; artifact discarded |
| Health check fails after deploy | Automatic rollback to previous release |
| Concurrent deployment attempt | flock blocks; second attempt waits then runs |
| cancel-in-progress: false in GH Actions | In-flight deployment finishes; next queued after |

## What is preserved across deployments

| Item | Preserved by | Notes |
|---|---|---|
| `/etc/lumos/cloud.env` | Never touched by pipeline | Secrets stay out of releases |
| `/etc/lumos/production.json` | Never touched by pipeline | Config file |
| `/etc/lumos/persistence.json` | Never touched by pipeline | DB config |
| `/etc/lumos/browser-auth.json` | Never touched by pipeline | Browser credentials |
| `/opt/lumos/releases/` | Only newest 2 kept | Prune after each deployment |
| SQL Server container | Never touched by pipeline | Owner manages separately |
| Nginx configuration | Never touched by pipeline | Owner manages separately |
| Firewall rules | Never touched by pipeline | Owner manages separately |

## Manual rollback

If automatic rollback fails or is insufficient:

```bash
# On VPS as root
# List available releases
ls /opt/lumos/releases/

# Activate a specific previous version
systemctl stop lumos-cloud
ln -sfn /opt/lumos/releases/7.0.0 /opt/lumos/current
systemctl start lumos-cloud

# Verify
sleep 5
curl http://127.0.0.1:5140/health/live
```

## Production migration safety

EF Core migrations in LUMOS are additive (new tables/columns). No destructive migrations are permitted without explicit owner review.

The deploy-helper.sh **does not apply migrations automatically** unless the owner explicitly configures it. Migrations are applied manually after verifying the schema change is correct.

## Credential rotation

Rotating any credential in `/etc/lumos/cloud.env` requires:

1. Update the credential file on the VPS
2. `systemctl restart lumos-cloud`
3. No deployment tag needed — this is a configuration change, not a code change

## Emergency stop

```bash
# Stop LUMOS without rollback
systemctl stop lumos-cloud

# Verify stopped
systemctl status lumos-cloud
```
