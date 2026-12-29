# Owner Installation Guide — LUMOS First Deployment

This guide walks through every step required to bring LUMOS live on the Contabo VPS for the first time.

**Prerequisites**: Phase 06 complete; local dev machine with .NET 10 SDK and git installed; SSH access to the VPS.

---

## Step 1: Run VPS preflight

```bash
# On VPS
bash deploy/ubuntu/vps-preflight.sh > /tmp/preflight-report.txt 2>&1
cat /tmp/preflight-report.txt
```

Fill in `docs/VPS_PREFLIGHT_REPORT.md` with actual values. Confirm:
- Ports 5150 and 5140 are available
- SQL Server container is running and bound to 127.0.0.1:1433
- Nginx is installed

---

## Step 2: Obtain Let's Encrypt certificate

```bash
# On VPS as root
certbot certonly --nginx -d 207-180-224-129.sslip.io
```

If Nginx is not yet configured for the hostname, use standalone mode:

```bash
# Stop Nginx temporarily if needed for standalone challenge
certbot certonly --standalone -d 207-180-224-129.sslip.io
```

Verify:

```bash
ls /etc/letsencrypt/live/207-180-224-129.sslip.io/
# Should show fullchain.pem, privkey.pem, cert.pem, chain.pem
```

---

## Step 3: Run bootstrap.sh (one-time)

```bash
# On VPS as root — copy deploy/ubuntu/ from local to VPS first
scp -r deploy/ubuntu/ root@207.180.224.129:/tmp/lumos-bootstrap/

# Then on VPS
sudo bash /tmp/lumos-bootstrap/bootstrap.sh \
  --hostname 207-180-224-129.sslip.io \
  --public-port 5150 \
  --internal-port 5140
```

**Important**: Save the ed25519 private key printed at the end immediately. It is deleted from the server.

Also save the `VPS_SSH_KNOWN_HOSTS` output printed by bootstrap.sh.

---

## Step 4: Create /etc/lumos configuration files

### cloud.env

```bash
# On VPS as root
cp /tmp/lumos-bootstrap/config/cloud.env.example /etc/lumos/cloud.env
nano /etc/lumos/cloud.env
```

Fill in:
- `LUMOS_OWNER_TOKEN` — 44-char base64: `openssl rand -base64 32`
- `LUMOS_DEVICE_TOKENS` — JSON: `{"pc-one":"<44-char-base64-token>"}`
- Other env vars as documented in the file

**Permissions**:
```bash
chmod 640 /etc/lumos/cloud.env
chown root:lumos /etc/lumos/cloud.env
```

### production.json

```bash
cp /tmp/lumos-bootstrap/config/production.example.json /etc/lumos/production.json
nano /etc/lumos/production.json
# No changes needed for sslip.io deployment — values match defaults
chmod 640 /etc/lumos/production.json
chown root:lumos /etc/lumos/production.json
```

### persistence.json

```bash
cp /tmp/lumos-bootstrap/config/persistence.example.json /etc/lumos/persistence.json
nano /etc/lumos/persistence.json
# Fill in the SQL Server runtime password
chmod 640 /etc/lumos/persistence.json
chown root:lumos /etc/lumos/persistence.json
```

---

## Step 5: Set browser login password

```bash
# On VPS as root (copy Setup-BrowserAuth.sh to VPS first)
bash /tmp/lumos-bootstrap/../Setup-BrowserAuth.sh
# When prompted, enter the browser login password
```

This creates `/etc/lumos/browser-auth.json` with correct permissions.

---

## Step 6: Provision SQL Server database

```bash
# Replace <sa_password> with your SQL Server sa password
SA_PASS="<sa_password>"
CONTAINER=$(docker ps --format "{{.Names}}" | head -1)

# Run provisioning scripts inside the container
docker exec -i "$CONTAINER" /opt/mssql-tools/bin/sqlcmd \
  -S 127.0.0.1 -U sa -P "$SA_PASS" \
  < deploy/ubuntu/sql/provision-database.sql

docker exec -i "$CONTAINER" /opt/mssql-tools/bin/sqlcmd \
  -S 127.0.0.1 -U sa -P "$SA_PASS" \
  < deploy/ubuntu/sql/create-login.sql

docker exec -i "$CONTAINER" /opt/mssql-tools/bin/sqlcmd \
  -S 127.0.0.1 -U sa -P "$SA_PASS" -d LUMOS \
  < deploy/ubuntu/sql/runtime-permissions.sql
```

---

## Step 7: Apply EF Core migrations

```bash
# On local dev machine (or VPS if .NET SDK installed)
export LUMOS_DB_CONFIG=/etc/lumos/persistence.json
export LUMOS_DEPLOY_MODE=Production
export LUMOS_PRODUCTION_CONFIG=/etc/lumos/production.json

dotnet ef database update \
  --project src/Lumos.Persistence \
  --startup-project src/Lumos.Cloud
```

Verify:

```bash
docker exec -i "$CONTAINER" /opt/mssql-tools/bin/sqlcmd \
  -S 127.0.0.1 -U lumos_runtime -P "<runtime_pass>" -d LUMOS \
  < deploy/ubuntu/sql/verify-schema.sql
```

---

## Step 8: Configure GitHub Actions

In GitHub repository **Settings → Environments → New environment**:

- Name: `production`
- Deployment branches: Tag pattern `v*`

**Add secrets** (Settings → Environments → production → Secrets):

| Name | Value |
|---|---|
| `VPS_SSH_PRIVATE_KEY` | Private key from bootstrap.sh output |
| `VPS_SSH_KNOWN_HOSTS` | Known hosts from bootstrap.sh output |

**Add variables** (Settings → Environments → production → Variables):

| Name | Value |
|---|---|
| `VPS_HOST` | `207.180.224.129` |
| `VPS_SSH_PORT` | `22` |
| `VPS_DEPLOY_USER` | `lumos-deploy` |
| `LUMOS_PUBLIC_URL` | `https://207-180-224-129.sslip.io:5150` |
| `LUMOS_DEPLOY_PATH` | `/opt/lumos` |

---

## Step 9: Push first release tag

```bash
# On local dev machine
git checkout main
git pull origin main
git tag v7.0.0 -m "Phase 07: first production deployment"
git push origin v7.0.0
```

Watch the **Actions** tab in GitHub. The build + deploy pipeline runs automatically.

---

## Step 10: Verify

```bash
# Public health check (from any machine)
curl https://207-180-224-129.sslip.io:5150/health/live
# Expected: HTTP 200

# Detailed health (loopback, from VPS)
curl http://127.0.0.1:5140/health/status
```

Open the browser and navigate to `https://207-180-224-129.sslip.io:5150` to verify the UI loads and login works.

---

## Step 11: Install LUMOS Desktop on Windows

Download `LUMOS-Setup-{version}.exe` from the GitHub Release page (created in Step 9) and run it as administrator. The installer:

1. Copies the Desktop app and Agent to `%ProgramFiles%\LUMOS\`
2. Creates `%ProgramData%\LUMOS\service\` with restrictive ACLs (NetworkService read-only, owner full)
3. Registers the LUMOS Agent as an auto-start Windows Service (`sc create ... start=auto obj=NT AUTHORITY\NetworkService`)
4. Configures failure recovery (automatic restart at 5 s / 10 s / 30 s)
5. Grants interactive users start/stop without elevation (`sc sdset`)
6. Launches the LUMOS Desktop tray app

**SmartScreen warning**: The installer is unsigned (EV code-signing certificate not yet obtained). Windows Defender SmartScreen will show "Windows protected your PC" on first run. Click **More info → Run anyway** to proceed. This warning will disappear once the installer is signed or accumulates sufficient reputation.

### After installation

LUMOS Desktop launches and shows the **enrollment window**. Enter:
- **Server URL**: `https://207-180-224-129.sslip.io:5150` (must be HTTPS for remote servers — `http://` is blocked by the enrollment window)
- **Pairing code**: generate one from the LUMOS web UI (`Settings → Pair Device`) while logged in as the owner
- **Device name**: e.g. `My PC`

After successful pairing, the Desktop app writes the device token to `%ProgramData%\LUMOS\service\` and starts the LUMOS Agent service. The service connects to the Cloud over HTTPS WebSocket.

### Upgrading

Run the new installer over the existing installation. The installer calls `sc stop` before copying new files, then `sc start` via the Desktop app after launch. No manual steps required.

### Uninstalling

Use **Settings → Apps** or run the uninstaller from `%ProgramFiles%\LUMOS\`. The uninstaller stops and deletes the service and removes all installed files.

---

## Code signing (unavailable in this release)

The installer (`LUMOS-Setup-{version}.exe`) and all binaries are **unsigned**. Code signing requires an EV (Extended Validation) code-signing certificate from a CA such as DigiCert or Sectigo. Without it:

- Windows SmartScreen shows an "Unknown publisher" warning on the installer
- Automatic update downloads (`UpdateChecker`) are unsigned ZIPs from GitHub Releases
- Some corporate environments may block unsigned executables via AppLocker

This is a known limitation of the current release. Signed automatic updates are explicitly deferred to a future release when an EV certificate is available.

---

## Troubleshooting

| Symptom | Check |
|---|---|
| `403 Forbidden` on all requests | Physical IP check failing — Nginx not on loopback or UseForwardedHeaders misconfigured |
| `500` on startup | /etc/lumos/cloud.env or production.json malformed |
| Microphone blocked | Not on HTTPS; or Permissions-Policy wrong |
| Browser auth not loading | LUMOS_BROWSER_AUTH_CONFIG env var missing or file permissions wrong |
| Agent not connecting | LUMOS_CLOUD_URL set to HTTP instead of HTTPS |
| `JsonException` on startup | production.json has `_comment` fields or wrong property names |
