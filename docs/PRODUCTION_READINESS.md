# Production Readiness Checklist — LUMOS

This document lists every gate that must pass before LUMOS is live in production.

## Status legend

| Symbol | Meaning |
|---|---|
| ✅ | Complete (implemented and tested) |
| 🔧 | Requires owner action on VPS |
| 📋 | Requires owner to fill in or verify |

## Infrastructure

| Gate | Status | Notes |
|---|---|---|
| Contabo Ubuntu VPS provisioned | ✅ | Existing server at 207.180.224.129 |
| Nginx installed and running | 📋 | Verify via preflight report |
| SQL Server 2025 container running | 📋 | Verify port 1433 loopback-only |
| Port 1433 not publicly exposed | 📋 | Firewall + Contabo portal check |
| Port 5150 available | 📋 | Verify via preflight report |
| Port 5140 available | 📋 | Verify via preflight report |
| Contabo portal firewall allows 5150 | 🔧 | Add rule in customer portal |

## TLS / HTTPS

| Gate | Status | Notes |
|---|---|---|
| sslip.io DNS resolves | ✅ | 207-180-224-129.sslip.io → 207.180.224.129 |
| Let's Encrypt cert issued | 🔧 | `certbot certonly --nginx -d 207-180-224-129.sslip.io` |
| TLS 1.2+ enforced in Nginx config | ✅ | Template in deploy/ubuntu/nginx/ |
| Auto-renewal configured (certbot timer) | 🔧 | `systemctl enable certbot.timer` |

## Bootstrap (one-time)

| Gate | Status | Notes |
|---|---|---|
| bootstrap.sh script created | ✅ | deploy/ubuntu/bootstrap.sh |
| deploy-state.json guard implemented | ✅ | Prevents re-provisioning |
| lumos service user created | 🔧 | Runs during bootstrap.sh |
| lumos-deploy CI user created | 🔧 | Runs during bootstrap.sh |
| SSH deploy key generated | 🔧 | Runs during bootstrap.sh; save private key |
| Nginx LUMOS site installed | 🔧 | Runs during bootstrap.sh |
| systemd lumos-cloud.service installed | 🔧 | Runs during bootstrap.sh |
| deploy-helper.sh installed with sudo rule | 🔧 | Runs during bootstrap.sh |
| SQL Server DB provisioning scripts ready | ✅ | deploy/ubuntu/sql/ |
| DB provisioned | 🔧 | Run sqlcmd scripts as sa |
| EF Core migrations applied | 🔧 | dotnet ef database update |

## Configuration

| Gate | Status | Notes |
|---|---|---|
| /etc/lumos/cloud.env | 🔧 | From cloud.env.example (never commit) |
| /etc/lumos/production.json | 🔧 | From production.example.json |
| /etc/lumos/persistence.json | 🔧 | From persistence.example.json |
| /etc/lumos/browser-auth.json | 🔧 | From Setup-BrowserAuth.sh |
| LUMOS_DEVICE_TOKENS as JSON object | ✅ | cloud.env.example corrected; tested in Phase07Tests |
| LUMOS_DB_CONFIG as file path | ✅ | cloud.env.example corrected |
| production.json field names correct | ✅ | Phase 07.01 fix; tested in Phase07Tests |
| No _comment fields in production.json | ✅ | Phase 07.01 fix; tested in Phase07Tests |

## Code and security

| Gate | Status | Notes |
|---|---|---|
| Forwarded headers + loopback order correct | ✅ | Phase 07.01 fix; CloudApplication.cs |
| Browser auth loaded in production mode | ✅ | Phase 07.01 fix; Program.cs |
| Permissions-Policy microphone=(self) | ✅ | Phase 07.01 fix |
| Scheduler duplicate-execution protection | ✅ | ClaimedAtUtc; Phase 07.01 |
| Codex production execution permanently disabled | ✅ | Enforced in code, not config |
| No secrets in git | ✅ | Enforced; never committed |
| Security response headers | ✅ | HSTS, CSP, X-Frame-Options |
| .NET test suite 760/760 pass | ✅ | Phase 07.09 |
| JS test suite 15/15 pass | ✅ | Phase 07.09 |

## GitHub Actions CI/CD

| Gate | Status | Notes |
|---|---|---|
| Workflow triggers only on stable v* tags | ✅ | lumos-release-deploy.yml |
| Main-branch commits do NOT trigger deploy | ✅ | on.push.tags only |
| All third-party action SHAs pinned | ✅ | Immutable commit SHAs |
| Concurrency: cancel-in-progress: false | ✅ | Prevents split-brain |
| `production` environment configured in GitHub | 🔧 | Settings → Environments |
| VPS_SSH_PRIVATE_KEY secret added | 🔧 | From bootstrap.sh output |
| VPS_SSH_KNOWN_HOSTS secret added | 🔧 | From bootstrap.sh output |
| VPS_HOST variable added | 🔧 | 207.180.224.129 |
| VPS_SSH_PORT variable added | 🔧 | 22 (or custom) |
| VPS_DEPLOY_USER variable added | 🔧 | lumos-deploy |
| LUMOS_PUBLIC_URL variable added | 🔧 | https://207-180-224-129.sslip.io:5150 |
| LUMOS_DEPLOY_PATH variable added | 🔧 | /opt/lumos |

## First deployment

| Gate | Status | Notes |
|---|---|---|
| Health endpoints respond 200 | 🔧 | /health/live /health/ready /health/status |
| Browser login works | 🔧 | HTTPS + browser-auth.json |
| Agent connects | 🔧 | LUMOS_CLOUD_URL set on Windows Agent |
| Microphone access allowed | 🔧 | Requires HTTPS; Permissions-Policy microphone=(self) |

## Owner actions summary

```
1. Run vps-preflight.sh and record results
2. certbot certonly --nginx -d 207-180-224-129.sslip.io
3. sudo bash deploy/ubuntu/bootstrap.sh --hostname 207-180-224-129.sslip.io
4. Create /etc/lumos/{cloud.env, production.json, persistence.json}
5. sudo bash scripts/Setup-BrowserAuth.sh
6. Run sqlcmd SQL Server provisioning scripts
7. dotnet ef database update (or migrate via deploy-helper)
8. GitHub Settings → Environments → production: add secrets and vars
9. git tag v7.0.0 && git push origin v7.0.0
10. Monitor GitHub Actions; verify health endpoint from browser
```
