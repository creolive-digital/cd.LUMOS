# Deployment Pipeline

## End-to-end sequence

```
Dev machine                           VPS
-----------                           ---
1. dotnet test (737 pass)
2. Publish-Lumos.ps1 -Version X.Y.Z
   → artifacts/publish/X.Y.Z/lumos-cloud-X.Y.Z-linux-x64.tar.gz
3. scp artifact to VPS /tmp/     ---->
                                      4. bash deploy.sh --version X.Y.Z --artifact /tmp/...
                                         (runs preflight, extracts, activates, starts, health-check)
5. Verify-Deployment.ps1 -BaseUrl https://domain  <----
```

## Step 1 — Build and publish

```powershell
# Full test cycle first
dotnet restore Lumos.slnx
dotnet build Lumos.slnx --no-restore
dotnet test Lumos.slnx --no-build --no-restore

# Publish self-contained linux-x64 binary
.\scripts\Publish-Lumos.ps1 -Version 6.0.0
```

`Publish-Lumos.ps1` calls `dotnet publish` with `-r linux-x64 --self-contained true` and archives the output to a `.tar.gz` artifact. No .NET runtime is required on the VPS.

## Step 2 — Preflight checks (VPS)

`deploy.sh` calls `deploy/ubuntu/preflight.sh` before extracting anything:

- `dotnet` runtime not required (self-contained binary)
- `lumos` user exists
- Target release directory does not already exist
- Nginx passes `nginx -t`
- Port `5140` is not in use by another process
- `/etc/lumos/cloud.env` exists and is readable by `lumos`

## Step 3 — Activate release (VPS)

```bash
bash deploy/ubuntu/deploy.sh \
  --version 6.0.0 \
  --artifact /tmp/lumos-cloud-6.0.0-linux-x64.tar.gz
```

The deploy script:
1. Extracts artifact to `/opt/lumos/releases/6.0.0/`
2. Stops `lumos-cloud` service
3. Updates `/opt/lumos/current` symlink
4. Reloads systemd and starts the service
5. Calls `health-check.sh` (polls `/health/live` up to 10 times)

## Step 4 — Verify (dev machine)

```powershell
.\scripts\Verify-Deployment.ps1 -BaseUrl https://your-domain.example.com
# With owner token:
.\scripts\Verify-Deployment.ps1 -BaseUrl https://your-domain.example.com `
    -OwnerToken $env:LUMOS_OWNER_TOKEN
```

Checks: `/health/live` (200), `/health/ready` (200), `/health/status` (200 + version shown).

## Dry-run mode

All scripts support dry-run; nothing is changed:

```bash
bash deploy.sh --version 6.0.0 --artifact /tmp/... --dry-run
bash rollback.sh --dry-run
```

```powershell
.\scripts\Publish-Lumos.ps1 -Version 6.0.0 -DryRun
```

## Security rules

- Never store tokens or connection strings in deployment scripts or tracked files
- Never pass credentials as command-line arguments (visible in `ps aux`)
- Tokens are always read from `/etc/lumos/cloud.env` by the service
- SQL Server port `1433` is never publicly exposed
- VPS diagnostic is read-only: `deploy/ubuntu/vps-preflight.sh` makes no changes

## Rollback

See `docs/ROLLBACK_AND_RECOVERY.md`.
