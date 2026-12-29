# LUMOS HTTP Deployment Test
# Tests non-sensitive public endpoints over plain HTTP.
#
# PURPOSE: Verify that the lumos-nginx reverse proxy is running and routing
# correctly to the LUMOS Cloud backend after initial deployment.
#
# SECURITY CONSTRAINTS (HTTP-only phase):
#   - Only tests endpoints that do NOT require authentication or transmit credentials.
#   - Does NOT test browser login (/api/browser/login) over HTTP.
#   - Does NOT test conversations, PC-control, or any capability over HTTP.
#   - The owner token is NEVER sent over HTTP — authenticated health endpoints
#     (/health/db, /health/status) are excluded from this script.
#   - Use this script only as a go/no-go check; do not test sensitive features over HTTP.
#
# HTTP LIMITATIONS (documented per owner requirement):
#   - Browser microphone (Gemini Live voice) requires HTTPS. Unavailable over HTTP.
#   - PWA install prompt requires HTTPS. Unavailable over HTTP.
#   - Service Worker registration requires HTTPS. Unavailable over HTTP.
#   - Session cookies are sent without Secure flag over HTTP (cookie theft risk on shared networks).
#   - SameSite=Strict mitigates CSRF but does not protect against network interception.
#   - Restrict HTTP access to trusted networks. Do not use public Wi-Fi for testing.
#   - Switch to HTTPS before enabling full browser auth or voice features in production.
#
# Usage:
#   # Basic connectivity test (default: http://207.180.224.129:5150)
#   pwsh scripts/Test-HttpDeployment.ps1
#
#   # Custom endpoint
#   pwsh scripts/Test-HttpDeployment.ps1 -BaseUrl http://207.180.224.129:5150
#
#   # Expect 502 before first Cloud deploy (nginx up, Kestrel not yet deployed)
#   pwsh scripts/Test-HttpDeployment.ps1 -Expect502

param(
    [string]$BaseUrl = "http://207.180.224.129:5150",
    [switch]$Expect502
)

$ErrorActionPreference = "Continue"

function Test-Endpoint {
    param(
        [string]$Url,
        [int[]]$ExpectedCodes,
        [string]$Label,
        [hashtable]$Headers = @{}
    )
    try {
        $response = Invoke-WebRequest -Uri $Url -Method GET `
            -Headers $Headers `
            -SkipHttpErrorCheck `
            -TimeoutSec 15 `
            -UseBasicParsing
        $code = [int]$response.StatusCode
        $ok = $code -in $ExpectedCodes
        $symbol = if ($ok) { "[PASS]" } else { "[FAIL]" }
        Write-Host "$symbol  $Label"
        Write-Host "       URL:    $Url"
        Write-Host "       Status: $code (expected: $($ExpectedCodes -join ' or '))"
        if (-not $ok) {
            $bodyText = if ($response.Content -is [byte[]]) {
                [System.Text.Encoding]::UTF8.GetString($response.Content, 0, [Math]::Min(200, $response.Content.Length))
            } else {
                $s = "$($response.Content)"; $s.Substring(0, [Math]::Min(200, $s.Length))
            }
            Write-Host "       Body:   $bodyText" -ForegroundColor Yellow
        }
        return $ok
    } catch {
        Write-Host "[FAIL]  $Label" -ForegroundColor Red
        Write-Host "        URL:   $Url"
        Write-Host "        Error: $_" -ForegroundColor Red
        return $false
    }
}

$baseUri = $BaseUrl.TrimEnd('/')

Write-Host ""
Write-Host "==========================================================="
Write-Host "  LUMOS HTTP Deployment Test"
Write-Host "  Endpoint: $baseUri"
Write-Host "  Time:     $(Get-Date -Format 'yyyy-MM-ddTHH:mm:ssZ' -AsUTC)"
if ($Expect502) { Write-Host "  Mode:     Nginx-only (expect 502 before first Cloud deploy)" }
Write-Host "==========================================================="
Write-Host ""
Write-Host "NOTE: HTTP phase — testing public non-authenticated endpoints only."
Write-Host "      Microphone, PWA, and service worker require HTTPS."
Write-Host ""

$pass = 0
$fail = 0
$results = @()

# ---- Test 1: nginx connectivity ----
# If nginx container is up but Cloud not yet deployed, /health/live returns 502.
# If Cloud is deployed and running, returns 200.
$liveExpected = if ($Expect502) { @(502) } else { @(200) }
$r = Test-Endpoint -Url "$baseUri/health/live" -ExpectedCodes $liveExpected -Label "GET /health/live (liveness)"
if ($r) { $pass++ } else { $fail++ }
$results += [pscustomobject]@{ Endpoint = "/health/live"; Pass = $r }

# ---- Test 2: readiness (200 when DB connected, 503 without DB) ----
if (-not $Expect502) {
    $r = Test-Endpoint -Url "$baseUri/health/ready" -ExpectedCodes @(200, 503) -Label "GET /health/ready (readiness, 503 acceptable if DB not configured)"
    if ($r) { $pass++ } else { $fail++ }
    $results += [pscustomobject]@{ Endpoint = "/health/ready"; Pass = $r }
}

# ---- Test 3: nginx is reachable at all (any HTTP response means nginx is up) ----
# A 404 or 302 from nginx is acceptable — it means nginx is handling the request.
$r = Test-Endpoint -Url "$baseUri/" -ExpectedCodes @(200, 302, 403, 404, 502, 503) -Label "GET / (nginx reachable — 403=HTTP restriction active, 502=pre-deploy)"
if ($r) { $pass++ } else { $fail++ }
$results += [pscustomobject]@{ Endpoint = "/"; Pass = $r }

# ---- Test 4: Verify security headers are present ----
if (-not $Expect502) {
    try {
        $resp = Invoke-WebRequest -Uri "$baseUri/health/live" -SkipHttpErrorCheck -TimeoutSec 10 -UseBasicParsing
        $headers = $resp.Headers
        $headerChecks = @(
            @{ Name = "X-Content-Type-Options"; Expected = "nosniff" },
            @{ Name = "X-Frame-Options"; Expected = "DENY" }
        )
        foreach ($check in $headerChecks) {
            $val = $headers[$check.Name]
            $ok = $null -ne $val -and ($val -is [string] -and $val -eq $check.Expected -or $val -contains $check.Expected)
            $symbol = if ($ok) { "[PASS]" } else { "[WARN]" }
            Write-Host "$symbol  Security header: $($check.Name) = $($val -join ', ') (expected: $($check.Expected))"
            if ($ok) { $pass++ } else { $fail++ }
            $results += [pscustomobject]@{ Endpoint = "header:$($check.Name)"; Pass = $ok }
        }
    } catch {
        Write-Host "[SKIP]  Security header check skipped: $_"
    }
}

# ---- Test 5: Verify that SSL cookie endpoints return a usable response ----
# /api/browser/antiforgery returns 503 (browser auth not configured) or 200 (configured).
# This test does NOT send any password or token — it only checks the endpoint exists.
if (-not $Expect502) {
    $r = Test-Endpoint -Url "$baseUri/api/browser/antiforgery" -ExpectedCodes @(200, 403, 503) -Label "GET /api/browser/antiforgery (403=HTTP-restricted, 503=not configured, 200=configured)"
    if ($r) { $pass++ } else { $fail++ }
    $results += [pscustomobject]@{ Endpoint = "/api/browser/antiforgery"; Pass = $r }

    # ---- Test 6: Verify 401/403 on unauthenticated owner API (not leaking info) ----
    # This checks the auth middleware responds correctly — no credentials are sent.
    $r = Test-Endpoint -Url "$baseUri/api/status" -ExpectedCodes @(401, 403) -Label "GET /api/status without auth (expect 401/403 — no credentials sent)"
    if ($r) { $pass++ } else { $fail++ }
    $results += [pscustomobject]@{ Endpoint = "/api/status (no auth)"; Pass = $r }
}

# ---- Summary ----
Write-Host ""
Write-Host "==========================================================="
$total = $pass + $fail
Write-Host "  Results: $pass/$total passed"
if ($fail -gt 0) {
    Write-Host "  FAIL: $fail test(s) failed" -ForegroundColor Red
} else {
    Write-Host "  All tests passed." -ForegroundColor Green
}
Write-Host ""
Write-Host "  NOT TESTED (requires HTTPS or authenticated session):"
Write-Host "    - /health/db    (requires owner token — do not send over HTTP)"
Write-Host "    - /health/status (requires owner token — do not send over HTTP)"
Write-Host "    - /api/browser/login (do not transmit real credentials over HTTP)"
Write-Host "    - Conversations, PC-control, all capability endpoints"
Write-Host "    - Gemini Live voice (requires HTTPS + microphone permission)"
Write-Host "    - PWA install, service worker registration (require HTTPS)"
Write-Host "==========================================================="
Write-Host ""

if ($fail -gt 0) { exit 1 } else { exit 0 }
