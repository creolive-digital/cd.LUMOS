# Run-PlaywrightTests.ps1 — Start Cloud, Agent, Mobile dev server, then run Playwright tests.
#
# Usage:
#   pwsh scripts/Run-PlaywrightTests.ps1              # headless
#   pwsh scripts/Run-PlaywrightTests.ps1 -Headed      # show browser window
#   pwsh scripts/Run-PlaywrightTests.ps1 -Filter health  # run tests matching "health"
#
# Prerequisites:
#   1. Build exists: dotnet build Lumos.slnx --artifacts-path artifacts/check-local/build
#   2. npm packages + browser: cd tests/playwright && npm install && npx playwright install chromium
#   3. LUMOS_OWNER_TOKEN, LUMOS_DEVICE_TOKENS, LUMOS_DEVICE_TOKEN, LUMOS_DEVICE_ID in User env vars

param(
    [switch]$Headed,
    [string]$Filter = ""
)

$ErrorActionPreference = "Stop"
$repoRoot  = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repoRoot "artifacts\check-local\build"
$logDir    = Join-Path $repoRoot "artifacts\playwright-run"
$cloudExe  = Join-Path $artifacts "bin\Lumos.Cloud\debug\Lumos.Cloud.exe"
$agentExe  = Join-Path $artifacts "bin\Lumos.Agent\debug\Lumos.Agent.exe"
$pwDir     = Join-Path $repoRoot "tests\playwright"

New-Item -ItemType Directory -Force -Path $logDir | Out-Null

# ---- Verify prerequisites ----
if (-not (Test-Path $cloudExe)) {
    Write-Error "Cloud binary not found: $cloudExe`nRun: dotnet build Lumos.slnx --artifacts-path artifacts/check-local/build"
}
if (-not (Test-Path $agentExe)) {
    Write-Error "Agent binary not found: $agentExe`nRun: dotnet build Lumos.slnx --artifacts-path artifacts/check-local/build"
}
if (-not (Test-Path (Join-Path $pwDir "node_modules\.bin\playwright"))) {
    Write-Error "Playwright not installed.`n  cd tests\playwright && npm install && npx playwright install chromium"
}

# ---- Helper: kill any process listening on a port ----
function Stop-PortProcess([int]$port) {
    $lines = & netstat -ano 2>$null | Select-String ":$port\s+LISTENING"
    foreach ($line in $lines) {
        if ("$line" -match '\s+(\d+)\s*$') {
            $pid_ = [int]$Matches[1]
            Write-Host "  Killing stale PID $pid_ on port $port" -ForegroundColor DarkYellow
            taskkill /F /T /PID $pid_ 2>$null | Out-Null
        }
    }
}

Write-Host ""
Write-Host "==========================================" -ForegroundColor Cyan
Write-Host "  LUMOS Playwright Test Session"           -ForegroundColor Cyan
Write-Host "==========================================" -ForegroundColor Cyan

Stop-PortProcess 5140
Stop-PortProcess 5180
Start-Sleep -Milliseconds 600

# Collect user env vars once
$ownerToken   = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN',   'User')
$deviceTokens = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKENS', 'User')
$deviceToken  = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_TOKEN',  'User')
$deviceId     = [Environment]::GetEnvironmentVariable('LUMOS_DEVICE_ID',     'User')
$geminiCfg    = (Resolve-Path (Join-Path $repoRoot "config\gemini.providers.json")).Path
$convCfg      = (Resolve-Path (Join-Path $repoRoot "config\conversation.json")).Path

$procs   = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$exitCode = 1

try {
    # =====================================================
    # 1. CLOUD
    # =====================================================
    Write-Host "`n[1/3] Starting Cloud (127.0.0.1:5140)..."

    # Set env vars in current scope — Start-Process inherits them at creation time
    $env:LUMOS_OWNER_TOKEN         = $ownerToken
    $env:LUMOS_DEVICE_TOKENS       = $deviceTokens
    $env:LUMOS_PORT                = "5140"
    $env:LUMOS_BROWSER_PORT        = "0"
    $env:LUMOS_GEMINI_CONFIG       = $geminiCfg
    $env:LUMOS_CONVERSATION_CONFIG = $convCfg
    $env:LUMOS_DEVICE_TOKEN        = ""
    $env:LUMOS_DEVICE_ID           = ""

    $cloudProc = Start-Process -FilePath $cloudExe `
        -WorkingDirectory $repoRoot `
        -PassThru -NoNewWindow `
        -RedirectStandardOutput "$logDir\cloud.log" `
        -RedirectStandardError  "$logDir\cloud.err"
    $procs.Add($cloudProc)

    # Clear owner vars before next process
    $env:LUMOS_OWNER_TOKEN   = ""
    $env:LUMOS_DEVICE_TOKENS = ""

    Write-Host "  Waiting for /health/live (up to 30 s)..."
    $cloudReady = $false
    $deadline   = [DateTime]::UtcNow.AddSeconds(30)
    while ([DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 500
        if ($cloudProc.HasExited) { throw "Cloud exited early — see $logDir\cloud.log" }
        try {
            $r = Invoke-WebRequest "http://127.0.0.1:5140/health/live" `
                -TimeoutSec 2 -UseBasicParsing -ErrorAction Stop
            if ($r.StatusCode -eq 200) { $cloudReady = $true; break }
        } catch {}
    }
    if (-not $cloudReady) { throw "Cloud did not respond in 30 s — see $logDir\cloud.log" }
    Write-Host "  Cloud: 200 OK on /health/live" -ForegroundColor Green

    # =====================================================
    # 2. AGENT
    # =====================================================
    Write-Host "`n[2/3] Starting Agent (→ Cloud on 5140)..."

    $env:LUMOS_DEVICE_TOKEN  = $deviceToken
    $env:LUMOS_DEVICE_ID     = $deviceId
    $env:LUMOS_CLOUD_URL     = "http://127.0.0.1:5140"
    $env:LUMOS_OWNER_TOKEN   = ""
    $env:LUMOS_DEVICE_TOKENS = ""

    $agentProc = Start-Process -FilePath $agentExe `
        -WorkingDirectory $repoRoot `
        -PassThru -NoNewWindow `
        -RedirectStandardOutput "$logDir\agent.log" `
        -RedirectStandardError  "$logDir\agent.err"
    $procs.Add($agentProc)

    # Clear device vars before Mobile (Mobile needs none of these)
    $env:LUMOS_DEVICE_TOKEN = ""
    $env:LUMOS_DEVICE_ID    = ""
    $env:LUMOS_CLOUD_URL    = ""

    # Poll until device appears in /api/agents (up to 15 s)
    $agentReady = $false
    $deadline2  = [DateTime]::UtcNow.AddSeconds(15)
    while ([DateTime]::UtcNow -lt $deadline2) {
        Start-Sleep -Milliseconds 600
        try {
            $agents = Invoke-RestMethod "http://127.0.0.1:5140/api/agents" `
                -Headers @{ Authorization = "Bearer $ownerToken" } `
                -TimeoutSec 2 -ErrorAction Stop
            if ($agents.Count -gt 0) { $agentReady = $true; break }
        } catch {}
    }
    if ($agentReady) { Write-Host "  Agent: device connected" -ForegroundColor Green }
    else             { Write-Host "  Agent: not yet visible in /api/agents (may still be connecting)" -ForegroundColor Yellow }

    # =====================================================
    # 3. MOBILE DEV SERVER
    # =====================================================
    Write-Host "`n[3/3] Starting Mobile dev server (127.0.0.1:5180)..."

    # dotnet run needs to find the right binary via artifacts path
    $mobileProc = Start-Process -FilePath "dotnet" `
        -ArgumentList @(
            "run",
            "--project", "$repoRoot\src\Lumos.Mobile\Lumos.Mobile.csproj",
            "--no-build", "--no-restore",
            "--artifacts-path", $artifacts,
            "--launch-profile", "http"
        ) `
        -WorkingDirectory $repoRoot `
        -PassThru -NoNewWindow `
        -RedirectStandardOutput "$logDir\mobile.log" `
        -RedirectStandardError  "$logDir\mobile.err"
    $procs.Add($mobileProc)

    Write-Host "  Waiting for Mobile dev server (up to 90 s)..."
    $mobileReady = $false
    $deadline3   = [DateTime]::UtcNow.AddSeconds(90)
    while ([DateTime]::UtcNow -lt $deadline3) {
        Start-Sleep -Milliseconds 1000
        if ($mobileProc.HasExited) { throw "Mobile dev server exited early — see $logDir\mobile.log" }
        try {
            $r = Invoke-WebRequest "http://127.0.0.1:5180" `
                -TimeoutSec 3 -UseBasicParsing -ErrorAction Stop
            if ($r.StatusCode -eq 200) { $mobileReady = $true; break }
        } catch {}
    }
    if (-not $mobileReady) { throw "Mobile dev server did not respond in 90 s — see $logDir\mobile.log" }
    Write-Host "  Mobile: serving on 127.0.0.1:5180" -ForegroundColor Green

    # =====================================================
    # 4. PLAYWRIGHT
    # =====================================================
    Write-Host ""
    Write-Host "==========================================" -ForegroundColor Cyan
    Write-Host "  Running Playwright tests"                -ForegroundColor Cyan
    Write-Host "==========================================" -ForegroundColor Cyan

    # Pass secrets to test process via env vars (never CLI args)
    $env:LUMOS_OWNER_TOKEN = $ownerToken
    $env:LUMOS_DEVICE_ID   = $deviceId

    $pwArgs = @("playwright", "test")
    if ($Headed) { $pwArgs += "--headed" }
    if ($Filter) { $pwArgs += "--grep", $Filter }

    Push-Location $pwDir
    try {
        & npx @pwArgs
        $exitCode = $LASTEXITCODE
    } finally {
        Pop-Location
    }

    Write-Host ""
    if ($exitCode -eq 0) { Write-Host "All tests passed." -ForegroundColor Green }
    else                 { Write-Host "Some tests failed (exit $exitCode)." -ForegroundColor Red }
    Write-Host "HTML report: artifacts\playwright-report\index.html"
}
finally {
    Write-Host "`nStopping apps..."
    foreach ($p in $procs) {
        if ($p -and -not $p.HasExited) {
            taskkill /F /T /PID $p.Id 2>$null | Out-Null
        }
    }
    # Clear secrets from session env
    Remove-Item Env:\LUMOS_OWNER_TOKEN   -ErrorAction SilentlyContinue
    Remove-Item Env:\LUMOS_DEVICE_ID     -ErrorAction SilentlyContinue
    Remove-Item Env:\LUMOS_DEVICE_TOKEN  -ErrorAction SilentlyContinue
    Remove-Item Env:\LUMOS_DEVICE_TOKENS -ErrorAction SilentlyContinue
    Write-Host "Logs saved to: $logDir"
}

exit $exitCode
