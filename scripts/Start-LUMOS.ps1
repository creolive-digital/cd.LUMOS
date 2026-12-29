# Start-LUMOS.ps1 — Establish SSH tunnel to VPS, start local Agent, and open LUMOS in the browser.
#
# Architecture:
#   SSH tunnel : Windows 127.0.0.1:5140  →  VPS 127.0.0.1:5140  (Kestrel direct, bypasses nginx)
#   Agent      : connects to http://127.0.0.1:5140 (HTTP loopback — valid per AgentSettings)
#   Browser    : http://127.0.0.1:5140   (127.0.0.1 is a secure browser context — mic API works)
#
# Requirements (run once before first use):
#   1. VPS lumos-cloud.service must be running.
#      Verify: Invoke-WebRequest http://207.180.224.129:5150/health/live
#   2. SSH key must exist at one of the two checked paths below.
#   3. Agent must be published (run once — 10 s):
#      dotnet publish src/Lumos.Agent/Lumos.Agent.csproj -c Release -r win-x64 --self-contained true `
#        -p:PublishSingleFile=true -o artifacts/acceptance/agent
#   4. User env vars must be set:
#      LUMOS_DEVICE_TOKEN and LUMOS_DEVICE_ID (Windows User scope, never in process arguments)
#   5. Create the desktop shortcut (run once):
#      pwsh scripts/New-LumosShortcut.ps1
#
# Usage:
#   pwsh scripts/Start-LUMOS.ps1               # start tunnel + agent + browser
#   pwsh scripts/Start-LUMOS.ps1 -NoAgent      # tunnel only (manual agent control)
#   pwsh scripts/Start-LUMOS.ps1 -NoBrowser    # tunnel + agent, no browser auto-open
#   pwsh scripts/Start-LUMOS.ps1 -TunnelPort 5141  # alternative local port if 5140 is in use

param(
    [switch]$NoAgent,
    [switch]$NoBrowser,
    [int]$TunnelPort = 5140,
    [string]$VpsHost = "207.180.224.129",
    [int]$VpsSshPort = 22,
    [string]$VpsUser = "root",
    [int]$VpsKestrelPort = 5140
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot

# ---- Locate SSH key ----
$sshKeyPaths = @(
    "$env:USERPROFILE\.ssh\github_vps_key",
    "F:\My\sssh\id_rsa"
)
$sshKey = $null
foreach ($p in $sshKeyPaths) {
    if (Test-Path $p) { $sshKey = $p; break }
}
if (-not $sshKey) {
    Write-Error "SSH key not found. Checked:`n$($sshKeyPaths -join "`n")"
    exit 1
}

# ---- Locate Agent binary ----
$agentExe = Join-Path $repoRoot "artifacts\acceptance\agent\Lumos.Agent.exe"
if (-not $NoAgent -and -not (Test-Path $agentExe)) {
    Write-Error @"
Agent binary not found: $agentExe
Publish it once with:
  dotnet publish src/Lumos.Agent/Lumos.Agent.csproj -c Release -r win-x64 --self-contained true ``
    -p:PublishSingleFile=true -o artifacts/acceptance/agent
"@
    exit 1
}

# ---- Check required User env vars ----
if (-not $NoAgent) {
    $deviceToken = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
    $deviceId    = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',    'User')
    if ([string]::IsNullOrWhiteSpace($deviceToken) -or [string]::IsNullOrWhiteSpace($deviceId)) {
        Write-Error "LUMOS_DEVICE_TOKEN and LUMOS_DEVICE_ID must be set in Windows User environment variables."
        exit 1
    }
}

$cloudUrl = "http://127.0.0.1:$TunnelPort"

Write-Host ""
Write-Host "======================================================"
Write-Host "  LUMOS Personal Acceptance Session"
Write-Host "  VPS:        $VpsHost`:$VpsKestrelPort (Kestrel)"
Write-Host "  Tunnel:     $cloudUrl"
Write-Host "  SSH key:    $sshKey"
Write-Host "======================================================"
Write-Host ""

# ---- Kill any stale tunnel / agent from a previous session ----
# Use a PID file so we target only our own processes.
$pidFile = Join-Path $env:TEMP "lumos-session.pids"
if (Test-Path $pidFile) {
    $oldPids = Get-Content $pidFile -ErrorAction SilentlyContinue
    foreach ($p in $oldPids) {
        try { Stop-Process -Id ([int]$p) -Force -ErrorAction SilentlyContinue } catch {}
    }
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

$sessionPids = @()

# ---- Start SSH tunnel ----
Write-Host "[1/3] Starting SSH tunnel ($cloudUrl → $VpsHost`:$VpsKestrelPort)..."
$sshArgs = @(
    "-i", $sshKey,
    "-o", "StrictHostKeyChecking=yes",
    "-o", "ExitOnForwardFailure=yes",
    "-o", "ServerAliveInterval=30",
    "-o", "ServerAliveCountMax=3",
    "-N",                                     # no remote command
    "-L", "${TunnelPort}:127.0.0.1:${VpsKestrelPort}",
    "-p", $VpsSshPort,
    "$VpsUser@$VpsHost"
)
$tunnelProc = Start-Process -FilePath "ssh" -ArgumentList $sshArgs -WindowStyle Hidden -PassThru
$sessionPids += $tunnelProc.Id

# Wait up to 15 s for tunnel to become reachable.
$deadline = [DateTime]::UtcNow.AddSeconds(15)
$tunnelReady = $false
while ([DateTime]::UtcNow -lt $deadline) {
    Start-Sleep -Milliseconds 500
    try {
        $resp = Invoke-WebRequest "$cloudUrl/health/live" -TimeoutSec 2 -UseBasicParsing -ErrorAction Stop
        if ($resp.StatusCode -eq 200) { $tunnelReady = $true; break }
    } catch {}
    if ($tunnelProc.HasExited) { break }
}

if (-not $tunnelReady) {
    Write-Error "SSH tunnel did not become ready within 15 s. Check VPS reachability and SSH key."
    Stop-Process -Id $tunnelProc.Id -Force -ErrorAction SilentlyContinue
    exit 1
}
Write-Host "       Tunnel ready. Health: 200 OK" -ForegroundColor Green

# ---- Start Agent ----
if (-not $NoAgent) {
    Write-Host "[2/3] Starting LUMOS Agent..."
    $agentEnv = [System.Collections.Generic.Dictionary[string,string]]::new()
    $agentEnv["LUMOS_CLOUD_URL"]    = $cloudUrl
    $agentEnv["LUMOS_DEVICE_TOKEN"] = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN', 'User')
    $agentEnv["LUMOS_DEVICE_ID"]    = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',    'User')
    # Explicitly clear owner-only variables so the Agent doesn't see them even if set in process scope.
    $agentEnv["LUMOS_OWNER_TOKEN"]   = ""
    $agentEnv["LUMOS_DEVICE_TOKENS"] = ""

    $agentPsi = [System.Diagnostics.ProcessStartInfo]::new($agentExe)
    $agentPsi.UseShellExecute   = $false
    $agentPsi.WindowStyle       = [System.Diagnostics.ProcessWindowStyle]::Minimized
    $agentPsi.WorkingDirectory  = Split-Path $agentExe
    foreach ($kv in $agentEnv.GetEnumerator()) {
        $agentPsi.Environment[$kv.Key] = $kv.Value
    }
    $agentProc = [System.Diagnostics.Process]::Start($agentPsi)
    $sessionPids += $agentProc.Id

    # Wait up to 10 s for the Agent to register (shows in /api/agents).
    $ownerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
    $agentReady = $false
    if (-not [string]::IsNullOrWhiteSpace($ownerToken)) {
        $deadline2 = [DateTime]::UtcNow.AddSeconds(10)
        while ([DateTime]::UtcNow -lt $deadline2) {
            Start-Sleep -Milliseconds 500
            try {
                $agents = Invoke-RestMethod "$cloudUrl/api/agents" `
                    -Headers @{ Authorization = "Bearer $ownerToken" } -TimeoutSec 2 -ErrorAction Stop
                if ($agents.Count -gt 0) { $agentReady = $true; break }
            } catch {}
        }
    } else {
        Start-Sleep -Seconds 3   # no owner token to poll — give agent time to connect
        $agentReady = $true
    }
    $status = if ($agentReady) { "Connected" } else { "Starting (verify in browser Devices tab)" }
    $color  = if ($agentReady) { "Green" } else { "Yellow" }
    Write-Host "       Agent: $status" -ForegroundColor $color
} else {
    $sessionPids += 0   # placeholder so the PID file has consistent structure
    Write-Host "[2/3] Agent: skipped (-NoAgent)" -ForegroundColor Yellow
}

# ---- Save PIDs for Stop-LUMOS.ps1 ----
$sessionPids | Set-Content $pidFile

# ---- Open browser ----
if (-not $NoBrowser) {
    Write-Host "[3/3] Opening LUMOS in browser: $cloudUrl/"
    Start-Process "$cloudUrl/"
} else {
    Write-Host "[3/3] Browser: skipped (-NoBrowser)" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "======================================================"
Write-Host "  LUMOS session is running."
Write-Host "  Browser URL : $cloudUrl/"
Write-Host "  Login hint  : password is in `$env:TEMP\lumos_browser_auth.json"
Write-Host "  Stop        : pwsh scripts/Stop-LUMOS.ps1"
Write-Host "  PID file    : $pidFile"
Write-Host "======================================================"
Write-Host ""
Write-Host "Keeping this window open monitors the tunnel. Close it or run Stop-LUMOS.ps1 to end the session."
Write-Host ""

# Keep the window alive so the user can see the tunnel is active.
# Ctrl+C will fall through to the finally block which stops the tunnel.
try {
    $tunnelProc.WaitForExit()
} finally {
    Write-Host ""
    Write-Host "Tunnel process exited. Cleaning up..."
    if (-not $agentProc -or $agentProc.HasExited -eq $null) {
        # skip
    } else {
        try { $agentProc.Kill($true) } catch {}
    }
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}
