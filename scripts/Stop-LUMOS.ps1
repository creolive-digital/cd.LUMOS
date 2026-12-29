# Stop-LUMOS.ps1 — Stop the SSH tunnel and Agent started by Start-LUMOS.ps1.
#
# Reads the PID file written by Start-LUMOS.ps1. Falls back to process-name scan
# if the PID file is absent (e.g. after a crash or manual window close).

$ErrorActionPreference = "Continue"

$pidFile = Join-Path $env:TEMP "lumos-session.pids"
$stopped = 0

if (Test-Path $pidFile) {
    $pids = Get-Content $pidFile -ErrorAction SilentlyContinue
    foreach ($p in $pids) {
        $pid2 = [int]$p
        if ($pid2 -le 0) { continue }
        try {
            Stop-Process -Id $pid2 -Force -ErrorAction Stop
            Write-Host "Stopped PID $pid2"
            $stopped++
        } catch {
            Write-Host "PID $pid2 not found (already exited)"
        }
    }
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

# Fallback: also kill any ssh tunnel forwarding our specific port, and Lumos.Agent.exe.
$fallbackProcs = Get-Process -Name "ssh" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -match "lumos" -or $_.CommandLine -match "5140" }
foreach ($p in @($fallbackProcs)) {
    try { Stop-Process -Id $p.Id -Force; Write-Host "Stopped ssh PID $($p.Id) (fallback)"; $stopped++ } catch {}
}

$agentProcs = Get-Process -Name "Lumos.Agent" -ErrorAction SilentlyContinue
foreach ($p in @($agentProcs)) {
    try { Stop-Process -Id $p.Id -Force; Write-Host "Stopped Lumos.Agent PID $($p.Id) (fallback)"; $stopped++ } catch {}
}

if ($stopped -eq 0) {
    Write-Host "No LUMOS session processes found."
} else {
    Write-Host ""
    Write-Host "LUMOS session stopped ($stopped process(es) terminated)."
}
