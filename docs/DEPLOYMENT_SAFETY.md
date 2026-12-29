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
| One-time provisioning | Owner | bootstrap.sh (run once — Docker Compose nginx, users, systemd unit) |
| Recurring deployment | GitHub Actions | lumos-release-deploy.yml → deploy-helper.sh |
| SQL Server provisioning | Owner | sqlcmd scripts (manual) |
| EF Core migrations | Owner | dotnet ef (manual or conditional in helper) |
| HTTP proxy | bootstrap.sh | docker compose -p lumos up -d (starts lumos-nginx container) |
| HTTPS upgrade path | Owner (future) | Add ssl_certificate to /etc/lumos/nginx/lumos.conf and restart container |
| Secret creation | Owner | /etc/lumos/ files (manual) |

## Safe deploy-helper.sh design

The VPS-side deployment helper (`/opt/lumos/deploy-helper.sh`) is scoped to:

1. **Acquire deployment lock** — `flock` on a stable inode; prevents concurrent deployments; lock is released (`flock -u`) on EXIT but the file is never deleted
2. **Copy to root-owned staging** — artifact copied to `/run/lumos/deploy-staging-XXXX` before verification (closes TOCTOU window); single EXIT trap conditionally cleans staging
3. **Validate artifact** — checksum file is rewritten to reference the exact staged filename before `sha256sum --check` runs (prevents filename mismatch when artifact is renamed during staging)
4. **Inspect archive** — single-pass `tar -tvzf`; rejects symlinks (`l`), hardlinks (`h`), device files (`c`/`b`), FIFOs (`p`), absolute paths, and path traversal
5. **Extract to versioned directory** — `/opt/lumos/releases/VERSION/`; owned root:lumos; not writable by runtime account
6. **Stop old service** — `systemctl stop lumos-cloud`
7. **Define rollback** — `_rollback()` defined before first possible invocation
8. **Update symlink** — `/opt/lumos/current → releases/VERSION/` (atomic `ln -Tfn`)
9. **Start new service** — `systemctl start lumos-cloud`; rollback on failure
10. **Liveness check** — waits up to 90s for `/health/live` to return 200; rollback on failure
11. **Readiness check** — waits up to 90s for `/health/ready` to return 200; rollback on failure
12. **Database check** — explicit `GET /health/db` with owner auth; rollback on failure
13. **Version verification** — `GET /health/status` with owner auth; fails and rolls back if endpoint unreachable, body empty, version unparseable, or version mismatches expected; never silently skips
14. **Public endpoint check** — `GET publicOrigin/health/live` from `--public-url` parameter or `production.json`; rollback on failure (works for HTTP or HTTPS)
15. **Prune old releases** — keeps last 5 releases; removes older versioned directories

## Fail-safe behavior

| Situation | Behavior |
|---|---|
| deploy-state.json missing | deploy-helper.sh exits 1; no deployment |
| cloud.env missing | deploy-helper.sh exits 1; no deployment |
| Checksum mismatch | deploy-helper.sh exits 1; artifact discarded; staging cleaned |
| Unsafe archive entry (symlink, hardlink, device, traversal) | deploy-helper.sh exits 1; extraction never starts |
| `/health/db` returns non-200 | Automatic rollback to previous release |
| `/health/status` unreachable or empty | Automatic rollback; never silently skips |
| Version mismatch (`/health/status` ≠ expected) | Automatic rollback |
| Public endpoint check fails | Automatic rollback |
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
| `/etc/lumos/nginx/` | Never touched by pipeline | Nginx container config (static) |
| `/opt/lumos/releases/` | Newest 5 kept | Prune after each deployment |
| SQL Server container | Never touched by pipeline | Owner manages separately |
| `lumos-nginx` Docker container | Never touched by pipeline | Managed by bootstrap / docker compose |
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

## Docker and UFW firewall interaction

Docker uses iptables DNAT (NAT table) to forward ports to containers. This bypasses UFW INPUT rules
entirely — the `DOCKER-USER` chain on this VPS is empty. Any port mapped by Docker (`0.0.0.0:PORT`)
is effectively publicly accessible regardless of UFW.

**Implication for port 1433:** SQL Server (`creolive-sql2025`) maps `0.0.0.0:1433 → container:1433`.
Adding a UFW deny rule for port 1433 does NOT protect it from Docker-forwarded traffic. Only
blocking at the Contabo network-layer firewall (customer portal) or removing the Docker port mapping
would restrict external access. This is acknowledged as an infra security risk outside LUMOS scope.

**LUMOS nginx uses `network_mode: host`** — the `lumos-nginx` container shares the host's network
namespace entirely. It is NOT subject to Docker bridge networking or Docker port-mapping. It listens
directly on the host's port 5150 (opened via `ufw allow 5150/tcp`) and proxies to Kestrel via
`127.0.0.1:5140` on the host loopback — identical behaviour to a systemd nginx. The Docker/UFW
bypass does not apply to LUMOS nginx; UFW INPUT rules govern port 5150 normally.

**LUMOS Kestrel binds `127.0.0.1:5140`** (loopback only — not Docker-mapped, not externally
reachable). The loopback security check in the application enforces this boundary at the app layer.

## Resource limits rationale

The VPS has 7.8 GB total RAM. SQL Server (`creolive-sql2025`) consumes approximately 4.8 GB.
Available for all other processes (kernel, journald, other apps, LUMOS): ~1.4 GB.

LUMOS systemd unit uses:
- `MemoryHigh=512M` — soft limit, triggers GC pressure before hard cap
- `MemoryMax=750M` — hard limit, OOM kills LUMOS before kernel kills SQL Server or other apps
- `MemorySwapMax=0` — prevents swap thrashing under memory pressure

Do not raise `MemoryMax` above 750M without first reviewing current SQL Server memory consumption.

## Emergency stop

```bash
# Stop LUMOS without rollback
systemctl stop lumos-cloud

# Verify stopped
systemctl status lumos-cloud
```

## HTTP-only initial deployment — known limitations

The initial production deployment uses plain HTTP (`http://207.180.224.129:5150`). The following
browser capabilities require a **secure context** (HTTPS or localhost) and are **unavailable** until
HTTPS is enabled:

| Feature | Status | Reason |
|---|---|---|
| Browser microphone (voice input) | Disabled | Requires secure context — `MediaDevices.getUserMedia` blocked on HTTP |
| Wake-word detection | Disabled | Requires microphone access — same restriction |
| PWA install prompt | Disabled | `beforeinstallprompt` does not fire over HTTP |
| Service worker / offline caching | Disabled | Service workers require HTTPS or localhost |
| `SameSite=None; Secure` cookies | Not applicable | Session cookies use `SameSite=Strict; Secure=false` over HTTP |

**Security notice — session cookies over HTTP:**
Session tokens are transmitted unencrypted over public HTTP. Do not transmit real credentials,
private conversations, or sensitive data over the public endpoint until HTTPS is enabled. Use
only for integration testing with non-sensitive data.

**Path to HTTPS (no host port changes needed):**
1. Obtain a TLS certificate (existing Let's Encrypt cert at `/etc/letsencrypt/live/207.180.224.129/` can be reused after renewal)
2. Update `/etc/lumos/nginx/lumos.conf`: change `listen 5150;` to `listen 5150 ssl;` and add `ssl_certificate` / `ssl_certificate_key` directives
3. Restart the container: `docker compose -p lumos restart lumos-nginx`
4. Update `/etc/lumos/production.json`: change `publicOrigin` to `https://207.180.224.129:5150` and `requireHttps` to `true`
5. Restart Kestrel: `systemctl restart lumos-cloud`

Ports 5150 and 5140 do not change.

## Server-side HTTP restriction

Nginx is configured to block all paths except `/health/live` and `/health/ready` over plain HTTP.
This restriction is enforced at the nginx layer independently of Cloud application-level authentication —
it cannot be bypassed by modifying a test script or sending a crafted request.

Verified externally from dev machine (2026-12-29T07:10Z):

| Path | Expected over HTTP | Actual |
|---|---|---|
| `GET /health/live` | 502 (nginx up, Cloud not deployed) | 502 ✓ |
| `GET /health/ready` | 502 (nginx up, Cloud not deployed) | 502 ✓ |
| `GET /` | 403 (HTTP restriction) | 403 ✓ |
| `GET /api/status` | 403 (HTTP restriction) | 403 ✓ |
| `GET /api/browser/antiforgery` | 403 (HTTP restriction) | 403 ✓ |

The 403 response body is: `HTTP access is restricted to health endpoints only. Full LUMOS functionality requires HTTPS.`

## Current deployment status (2026-12-29)

| Component | Status |
|---|---|
| `lumos-nginx` Docker container | Running (`network_mode: host`, port 5150) |
| UFW 5150/tcp | Open |
| External port 5150 (Contabo network) | Reachable |
| `lumos-cloud.service` | Enabled — not started (waiting for first artifact) |
| `/etc/lumos/cloud.env` | Placeholder tokens — owner must fill |
| `/etc/lumos/persistence.json` | Placeholder — owner must fill after DB provisioned |
| LUMOS database | Not provisioned — owner approval required |
| GitHub Actions secrets | Set (2026-12-29T07:05Z) |
| GitHub Actions `production` environment | Created |
| First CI/CD deploy | Pending v1.0.0 tag |
