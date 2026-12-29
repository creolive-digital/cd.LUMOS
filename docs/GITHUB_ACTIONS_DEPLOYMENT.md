# GitHub Actions Deployment — LUMOS

## Overview

LUMOS uses a single GitHub Actions workflow that fires **only on stable semantic version tags** pushed to the `main` branch. Normal commits, branch pushes, PRs, and pre-release tags do NOT trigger deployment.

Workflow file: `.github/workflows/lumos-release-deploy.yml`

## Trigger

```yaml
on:
  push:
    tags:
      - 'v[0-9]+.[0-9]+.[0-9]+'
```

Accepted: `v1.0.0`, `v7.3.14`, `v0.0.1`  
Rejected: `v1.0.0-beta`, `v1.0`, `1.0.0`, `main`, `feature/x`

## Security model

| Concern | Implementation |
|---|---|
| Deployment secrets isolated | Only the `deploy` job runs in the `production` environment; `build` job has `contents: read` only |
| SSH credentials | ed25519 deploy key; StrictHostKeyChecking=yes; destroyed after job |
| No password-based SSH | Private key in GitHub Actions secret; password-based SSH disabled on VPS |
| Concurrency | `cancel-in-progress: false` — no split-brain state |
| Tag commit on main | Workflow validates `git merge-base --is-ancestor` before deploying |
| Third-party action pins | All `uses:` entries use immutable commit SHAs, not floating version tags |
| VPS-side authorization | deploy-helper.sh invoked via `sudo` with scoped sudoers rule; nothing else can run as root |

## Jobs

### Build

Runs in an ephemeral Ubuntu CI runner with no production secrets.

| Step | What it does |
|---|---|
| Validate tag | Rejects non-semver tags |
| Checkout | `actions/checkout@<SHA>` on the exact tagged commit |
| Validate on main | `git merge-base --is-ancestor` check |
| .NET SDK | Installed from `global.json` pin |
| Restore | `dotnet restore` |
| Vulnerability check | `dotnet list package --vulnerable`; fails on Critical/High |
| Build | `dotnet build -c Release` |
| .NET tests | `dotnet test` — full 760-test suite |
| JS tests | `node --test scripts/Verify-MobileShell.mjs` |
| Publish Cloud | linux-x64 self-contained |
| Publish Mobile | Blazor WASM; embedded in Cloud publish |
| Publish Agent | win-x64 self-contained single file |
| Create archives | .tar.gz for Cloud, .zip for Agent |
| Checksums | SHA-256 for each archive |
| Upload artifacts | Stored in GitHub Actions for 30 days |

### Deploy

Runs in the `production` environment (requires environment protection rules configured by owner).

| Step | What it does |
|---|---|
| Download artifact | Cloud archive + checksum |
| Configure SSH | Write deploy key to ~/.ssh/deploy_key; add known hosts |
| Prepare staging dir | mkdir /tmp/lumos-deploy on VPS |
| Transfer artifact | scp over SSH |
| Activate release | `sudo /opt/lumos/deploy-helper.sh --version ...` |
| Verify health | `curl /health/live` on public HTTPS URL |
| Create GitHub Release | Creates release with artifacts attached |
| Clean up SSH key | Removed with `if: always()` |

## GitHub repository configuration required

### Environment: `production`

Create in **Settings → Environments → New environment**.

Recommended protection rules:
- Required reviewers: 1 (optional — owner judgment)
- Deployment branches: **Tag pattern**: `v*`

### Secrets (Settings → Environments → production → Add secret)

| Secret name | Value | Source |
|---|---|---|
| `VPS_SSH_PRIVATE_KEY` | ed25519 private key (PEM) | bootstrap.sh output |
| `VPS_SSH_KNOWN_HOSTS` | `ssh-keyscan -H <VPS_IP>` output | bootstrap.sh output |

### Variables (Settings → Environments → production → Add variable)

| Variable name | Example value | Notes |
|---|---|---|
| `VPS_HOST` | `207.180.224.129` | VPS IP address |
| `VPS_SSH_PORT` | `22` | SSH port (or non-default) |
| `VPS_DEPLOY_USER` | `lumos-deploy` | Created by bootstrap.sh |
| `LUMOS_PUBLIC_URL` | `https://207-180-224-129.sslip.io:5150` | Used for health check |
| `LUMOS_DEPLOY_PATH` | `/opt/lumos` | Installation root |

## First deployment

```bash
# On local machine
git tag v7.0.0
git push origin v7.0.0
```

Then watch **Actions** tab in GitHub. The workflow runs:
1. Build + test (5-10 minutes)
2. Deploy (2-3 minutes)
3. Health check
4. GitHub Release created

## Rollback

The deploy-helper.sh on the VPS automatically rolls back if the health check fails.

Manual rollback:
```bash
# On VPS as root (or sudo)
/opt/lumos/deploy-helper.sh --version PREV_VERSION --activate-only
```

## Adding new release tag

```bash
git tag v7.1.0
git push origin v7.1.0
```

## Monitoring a deployment

```bash
# On VPS: watch journal during deployment
journalctl -u lumos-cloud -f

# From any machine: health endpoint
curl https://207-180-224-129.sslip.io:5150/health/status
```

## Security notes

- **NEVER** store secrets in `vars` (only in `secrets`).
- **NEVER** push to `main` and expect deployment — it must be a tag.
- The `VPS_SSH_PRIVATE_KEY` grants SSH access to the VPS as `lumos-deploy`. Rotate it if compromised: re-run the key generation step in bootstrap.sh (manual procedure; do not re-run full bootstrap.sh).
- Action SHAs were pinned on 2026-12-29. Rotate them periodically by updating to new immutable SHAs after reviewing change logs.
