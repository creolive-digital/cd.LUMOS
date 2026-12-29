# LUMOS Personal Acceptance Testing Guide

This document describes how to run the LUMOS personal assistant on your Windows PC against
the deployed VPS Cloud backend.

---

## Architecture

```
Your Windows PC                   VPS (207.180.224.129)
─────────────────                 ─────────────────────
Browser                           Nginx :5150
   │  http://127.0.0.1:5140          (HTTP restriction — health only)
   │                                     │
   ├──SSH tunnel (encrypted)──────► Kestrel :5140 (direct)
   │                                     │
Lumos.Agent.exe                   SQL Server :1433
   │  http://127.0.0.1:5140             │
   └──SSH tunnel (encrypted)──────► Same Kestrel :5140
```

**Why the tunnel goes directly to Kestrel (port 5140) rather than Nginx (port 5150):**
- Nginx enforces HTTP restrictions that block all endpoints except `/health/*`.
- Kestrel on `127.0.0.1:5140` is not accessible from the internet (loopback-only).
- SSH forwards an encrypted loopback connection; the browser treats `127.0.0.1` as a secure
  context (equivalent to HTTPS) — microphone API works without a TLS certificate.
- The Agent accepts HTTP from loopback IPs (enforcement in `AgentSettings.cs`).

---

## One-Time Setup

### 1. Publish the Agent binary (run once; ~15 s)

```powershell
Set-Location F:\My\cd\cd.LUMOS
dotnet publish src/Lumos.Agent/Lumos.Agent.csproj `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -o artifacts/acceptance/agent
```

The binary is written to `artifacts/acceptance/agent/Lumos.Agent.exe`.
Re-run this only when the Agent source code changes.

### 2. Retrieve your browser auth password

The browser login password was generated during VPS deployment and saved to a temp file:

```powershell
Get-Content "$env:TEMP\lumos_browser_auth.json"
```

Store this password in your password manager. The temp file can be deleted after you have
saved the password elsewhere.

### 3. Create the Desktop shortcut (run once)

```powershell
Set-Location F:\My\cd\cd.LUMOS
pwsh scripts/New-LumosShortcut.ps1
```

This places a **LUMOS** shortcut on your Desktop.

---

## Daily Use

### Start

Double-click the **LUMOS** desktop shortcut, or:

```powershell
Set-Location F:\My\cd\cd.LUMOS
pwsh scripts/Start-LUMOS.ps1
```

The script:
1. Opens an SSH tunnel: `127.0.0.1:5140` → VPS Kestrel
2. Starts `Lumos.Agent.exe` (connects through the tunnel)
3. Opens `http://127.0.0.1:5140/` in your default browser

**Login:** navigate to `http://127.0.0.1:5140/login` and enter your browser auth password.

### Stop

```powershell
pwsh scripts/Stop-LUMOS.ps1
```

Or close the PowerShell window that was opened by Start-LUMOS.ps1.

---

## Acceptance Test Checklist

Work through these in order after logging in.

### Health and connectivity

- [ ] `http://207.180.224.129:5150/health/live` → 200 `{"status":"alive"}` (public VPS)
- [ ] `http://207.180.224.129:5150/health/ready` → 200 `{"status":"ready"}` (DB connected)
- [ ] Browser opens `http://127.0.0.1:5140/` and loads the LUMOS mobile PWA shell
- [ ] Login at `/login` succeeds with your browser auth password

### AI Chat

- [ ] Open Chat; type a greeting; receive a Gemini AI response
- [ ] Multi-turn: ask a follow-up; response maintains context
- [ ] Long response renders correctly without truncation

### Memory

- [ ] Ask LUMOS to remember something specific (e.g. "Remember that my favourite colour is blue")
- [ ] Start a new conversation; ask "what do you remember about me?" — confirm the fact is recalled
- [ ] Visit Memory tab; verify the stored memory is listed

### Device Connectivity

- [ ] Navigate to Devices; confirm `pc-one` (or your device ID) appears as Connected
- [ ] Request a system ping: `Use system_ping for pc-one and report the result`
  — expect PongVerified in the response

### PC-Control Capabilities (L1 — read-only, no approval required)

- [ ] Ask for system info: `What hardware is in this PC?` → `system.info` runs
- [ ] Ask for battery status: `What is the current battery level?` → `system.battery` runs

### PC-Control Capabilities (L2 — requires owner auth)

- [ ] Ask to list open applications: `What apps are currently running?` → `apps.list` runs
- [ ] Ask to list a workspace: `List files in my documents workspace` → `files.list` runs

### PC-Control Capabilities (L3 — single-use approval)

- [ ] Ask for a screenshot: `Take a screenshot of my current screen`
  — expect an approval prompt before execution

### Voice Compatibility (browser-side)

- [ ] At `http://127.0.0.1:5140/`, open browser DevTools → Console
- [ ] Confirm no "feature unavailable over HTTP" errors (127.0.0.1 = secure context)
- [ ] Microphone permission dialog appears when you tap the voice button (if voice is configured)
- [ ] If `LUMOS_LIVE_CONFIG` is set on VPS: attempt a voice session
- [ ] If voice returns 503: see **Known Limitations** below

---

## Known Limitations

### Voice (Gemini Live)

**Status: blocked unless `LUMOS_LIVE_CONFIG` is configured on the VPS.**

The VPS `cloud.env` does not currently set `LUMOS_LIVE_CONFIG`. To enable voice:
1. Create `config/gemini-live.json` with the voice model and credential reference.
2. Add `LUMOS_LIVE_CONFIG=/etc/lumos/gemini-live.json` to `/etc/lumos/cloud.env` on the VPS.
3. Restart `lumos-cloud.service`.

Voice WebSocket uses `IsValidExplicitOrigin` (requires Origin header) with `publicOrigin =
http://127.0.0.1:5140`. As long as the browser connects from that origin, voice WebSocket
upgrade will pass the origin check.

### HTTPS / PWA install / Service Worker

The tunnel uses plain HTTP (`http://127.0.0.1:5140`). `localhost`/`127.0.0.1` are secure browser
contexts, so microphone, clipboard, and other Permissions-Policy-gated APIs work. However:
- **PWA install prompt** requires HTTPS with a valid TLS certificate.
- **Service Worker** requires HTTPS (or localhost). The service worker registers on `127.0.0.1`,
  so offline mode should work from this URL.
- **Secure cookie flag** is not set over plain HTTP (acceptable for local-loopback testing;
  network traffic is fully encrypted by SSH).

### Session expiry

Browser sessions expire after 120 minutes idle or 24 hours absolute (configured in
`production.json`). Re-login is required after expiry.

### Public endpoint limitations (nginx HTTP restriction remains active)

`http://207.180.224.129:5150/` only serves:
- `/health/live` → 200
- `/health/ready` → 200
- All other paths → 403

This is intentional and unchanged. Acceptance testing uses the SSH tunnel directly.

### Codex generation

Codex generation and repository review are unconditionally disabled in production.
The browser shows the Codex capability but all requests return 403/disabled.

### Mobile device access

The LUMOS web UI is accessible from the Windows PC via the SSH tunnel. Access from a
phone or tablet requires separate setup (HTTPS + cert or a localhost-forwarding app).

---

## Troubleshooting

| Symptom | Action |
|---|---|
| Tunnel fails to start | Check VPS reachability: `ssh -i ~/.ssh/github_vps_key root@207.180.224.129 "echo ok"` |
| Health check times out | VPS `lumos-cloud.service` may have restarted; check `http://207.180.224.129:5150/health/live` |
| Browser shows 403 on `/api/browser/*` | The tunnel may be pointing to nginx (port 5150) instead of Kestrel (5140). Re-run Start-LUMOS.ps1. |
| Origin error on login | VPS `publicOrigin` may have been reset. SSH in and verify `/etc/lumos/production.json` has `"publicOrigin": "http://127.0.0.1:5140"` |
| Agent not appearing in Devices | Check `LUMOS_DEVICE_TOKEN`/`LUMOS_DEVICE_ID` User env vars; verify they match the VPS cloud.env `LUMOS_DEVICE_TOKENS` map |
| `Cloud startup failed` after VPS change | Check `/var/log/lumos/lumos-cloud.log` on VPS for the specific startup error |
| Voice returns 503 | `LUMOS_LIVE_CONFIG` is not set on VPS (see Known Limitations above) |
| Screen capture request hangs | L3 capability requires a single-use approval token; check the Approvals tab |
| Session expired mid-test | Re-login; session tokens are in-memory and expire on idle/absolute deadline |

---

## VPS Configuration Notes (changed for acceptance testing)

The following change was made to `/etc/lumos/production.json` on 2026-12-29 to enable tunnel access:

| Field | Before | After |
|---|---|---|
| `publicOrigin` | `http://207.180.224.129:5150` | `http://127.0.0.1:5140` |

This change:
- Allows the browser's `Origin: http://127.0.0.1:5140` to match the server's expected origin.
- Does **not** affect health endpoints (they don't check origin).
- Does **not** affect the Agent SignalR connection (no origin check on WebSocket from Agent).
- Prevents direct browser login from `http://207.180.224.129:5150` (nginx blocks those anyway).

Reverting (when HTTPS is configured in future):
```bash
python3 -c "
import json
with open('/etc/lumos/production.json') as f: c = json.load(f)
c['publicOrigin'] = 'https://your-domain.example.com'
c['requireHttps'] = True
with open('/etc/lumos/production.json', 'w') as f: json.dump(c, f, indent=2)
"
systemctl restart lumos-cloud.service
```
