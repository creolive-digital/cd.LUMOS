#Requires -Version 7
<#
.SYNOPSIS
    Verifies that a deployed LUMOS Cloud instance is healthy.
.DESCRIPTION
    Checks /health/live (anonymous) and /health/ready (anonymous) over HTTPS.
    Checks /health/status (owner auth) if -OwnerToken is provided.
    Does NOT modify any state; read-only. Never prints credentials.
.PARAMETER BaseUrl
    Public HTTPS base URL of the deployment, e.g. "https://your-domain.example.com".
.PARAMETER OwnerToken
    Bearer token for owner-authenticated health checks. Optional.
    Supply via environment variable LUMOS_OWNER_TOKEN to avoid shell history exposure.
.PARAMETER MaxRetries
    Number of times to retry on failure (default: 5, 3s apart).
.EXAMPLE
    .\scripts\Verify-Deployment.ps1 -BaseUrl https://lumos.example.com
    .\scripts\Verify-Deployment.ps1 -BaseUrl https://lumos.example.com -OwnerToken $env:LUMOS_OWNER_TOKEN
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^https://')]
    [string]$BaseUrl,

    [string]$OwnerToken = $env:LUMOS_OWNER_TOKEN,

    [int]$MaxRetries = 5
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$BaseUrl = $BaseUrl.TrimEnd('/')

function Invoke-HealthCheck {
    param(
        [string]$Path,
        [string]$Label,
        [hashtable]$Headers = @{},
        [int]$ExpectedStatus = 200
    )
    $url = "$BaseUrl$Path"
    Write-Host "[...] $Label ($url)"
    $attempt = 0
    while ($attempt -lt $MaxRetries) {
        $attempt++
        try {
            $response = Invoke-WebRequest -Uri $url -Headers $Headers -TimeoutSec 10 -SkipHttpErrorCheck
            if ($response.StatusCode -eq $ExpectedStatus) {
                Write-Host "[ OK] $Label — HTTP $($response.StatusCode)"
                return $response
            }
            Write-Host "      Attempt $attempt/$MaxRetries — HTTP $($response.StatusCode)"
        } catch {
            Write-Host "      Attempt $attempt/$MaxRetries — $($_.Exception.Message)"
        }
        if ($attempt -lt $MaxRetries) { Start-Sleep 3 }
    }
    throw "FAIL: $Label — no successful response after $MaxRetries attempts."
}

Write-Host "LUMOS Deployment Verification — $BaseUrl — $(Get-Date -Format u)"
Write-Host ""

# 1. Liveness
Invoke-HealthCheck -Path '/health/live' -Label 'Liveness' | Out-Null

# 2. Readiness
Invoke-HealthCheck -Path '/health/ready' -Label 'Readiness' | Out-Null

# 3. Status (authenticated)
if ($OwnerToken) {
    $authHeaders = @{ Authorization = "Bearer $OwnerToken" }
    $resp = Invoke-HealthCheck -Path '/health/status' -Label 'Status (owner)' -Headers $authHeaders
    $body = $resp.Content | ConvertFrom-Json -ErrorAction SilentlyContinue
    if ($body) {
        Write-Host "      version=$($body.version)  agents=$($body.activeAgents)  persistence=$($body.persistenceEnabled)"
    }
} else {
    Write-Host "[---] Status (owner) — skipped (no LUMOS_OWNER_TOKEN)"
}

Write-Host ""
Write-Host "Deployment verification passed."
