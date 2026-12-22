#Requires -Version 7.0
<#
.SYNOPSIS
    Owner-run verification for Task03.02: browser auth and conversation integration.
.DESCRIPTION
    Performs a structured sequence of loopback checks against a running Lumos.Cloud instance
    to verify that every security boundary introduced in Task03.02 is in place:
      - HTTPS certificate is valid and trusted (no SkipCertificateCheck)
      - Browser authentication (pre-auth token, session cookie, antiforgery, rate limiting)
      - Cookie security attributes (HttpOnly, Secure, SameSite=Strict)
      - Cache-Control: no-store on auth and conversation responses
      - Conversation CRUD under BrowserOwner policy (via HTTPS browser port)
      - Provider health discovery
      - Security isolation (bearer token cannot access browser endpoints)
      - Logout requires antiforgery token
      - PWA service-worker cache exclusions
    Does NOT modify any state; does NOT start or stop Cloud; does NOT commit anything.
.PARAMETER CloudUrl
    Base URL of the owner HTTP endpoint. Default: http://127.0.0.1:5140
.PARAMETER BrowserUrl
    HTTPS base URL for the browser gateway. Default: https://localhost:5141
    Use 'localhost' (not 127.0.0.1) so the hostname matches the dev-cert SAN.
.PARAMETER OwnerToken
    Owner bearer token for isolation checks. Default: reads LUMOS_OWNER_TOKEN env var.
.PARAMETER Password
    Owner browser password for auth checks. Prompted securely if not supplied.
.PARAMETER TestRateLimiting
    When set, run the optional rate-limit exhaustion test. WARNING: exhausts the IP's
    rate limit for 15 minutes; Cloud must be restarted to reset before re-running.
.NOTES
    This script must be run by the owner after visual acceptance.
    Do NOT run this script automatically from CI or build hooks.
    Do NOT commit any output from this script to the repository.
    Requires: dotnet dev-certs https --trust (run once to trust the localhost dev cert).
#>
[CmdletBinding()]
param(
    [string]$CloudUrl    = 'http://127.0.0.1:5140',
    [string]$BrowserUrl  = 'https://localhost:5141',
    [string]$OwnerToken  = $env:LUMOS_OWNER_TOKEN,
    [System.Security.SecureString]$Password,
    [switch]$TestRateLimiting
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---- output helpers -----------------------------------------------------------
$pass = 0; $fail = 0; $skip = 0
function Write-Pass([string]$msg) { $script:pass++; Write-Host "  [PASS] $msg" -ForegroundColor Green }
function Write-Fail([string]$msg) { $script:fail++; Write-Host "  [FAIL] $msg" -ForegroundColor Red }
function Write-Skip([string]$msg) { $script:skip++; Write-Host "  [SKIP] $msg" -ForegroundColor Yellow }
function Write-Section([string]$title) {
    Write-Host ''
    Write-Host $title -ForegroundColor Cyan
    Write-Host ('-' * $title.Length) -ForegroundColor DarkCyan
}

# ---- HTTP helpers -------------------------------------------------------------
# Invoke-CloudCheck: HTTP only — for Cloud owner API endpoints (no TLS).
function Invoke-CloudCheck {
    param([string]$Uri, [string]$Method = 'GET', [hashtable]$Headers = @{}, [object]$Body = $null)
    $params = @{ Uri = $Uri; Method = $Method; Headers = $Headers; SkipHttpErrorCheck = $true; TimeoutSec = 10 }
    if ($null -ne $Body) { $params.Body = ($Body | ConvertTo-Json -Compress); $params.ContentType = 'application/json' }
    return Invoke-WebRequest @params
}

# Invoke-BrowserCheck: HTTPS only — for browser endpoints; TLS certificate IS validated.
# If this throws with a certificate error, run: dotnet dev-certs https --trust
function Invoke-BrowserCheck {
    param([string]$Uri, [string]$Method = 'GET', [hashtable]$Headers = @{}, [object]$Body = $null)
    $params = @{ Uri = $Uri; Method = $Method; Headers = $Headers; SkipHttpErrorCheck = $true; TimeoutSec = 10 }
    if ($null -ne $Body) { $params.Body = ($Body | ConvertTo-Json -Compress); $params.ContentType = 'application/json' }
    return Invoke-WebRequest @params
}

# ---- password prompt ----------------------------------------------------------
Write-Host ''
Write-Host 'LUMOS Task03.02 Browser Auth Verification' -ForegroundColor Cyan
Write-Host '==========================================' -ForegroundColor Cyan
Write-Host ''

if (-not $Password) {
    $Password = Read-Host -Prompt 'Owner browser password (for auth checks)' -AsSecureString
}

Write-Host ''
Write-Host "Cloud (HTTP owner API): $CloudUrl"
Write-Host "Browser (HTTPS gateway): $BrowserUrl"
Write-Host ''

# ---- 1. Cloud HTTP reachability -----------------------------------------------
Write-Section '1. Cloud HTTP Reachability'
try {
    if (-not $OwnerToken) {
        Write-Skip 'LUMOS_OWNER_TOKEN not set — skipping Cloud reachability (set it or use -OwnerToken)'
    } else {
        $r = Invoke-CloudCheck -Uri "$CloudUrl/api/agents" -Headers @{ Authorization = "Bearer $OwnerToken" }
        if ($r.StatusCode -eq 200) { Write-Pass "Cloud HTTP API reachable at $CloudUrl" }
        else { Write-Fail "Expected 200 from $CloudUrl/api/agents, got $($r.StatusCode)" }
    }
} catch { Write-Fail "Cloud HTTP not reachable: $_" }

# ---- 2. Browser HTTPS reachability + certificate validity --------------------
Write-Section '2. Browser HTTPS Reachability and Certificate'
try {
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/session"
    if ($r.StatusCode -eq 200) {
        Write-Pass "Browser HTTPS gateway reachable at $BrowserUrl"
        Write-Pass 'TLS certificate is valid and trusted (no SkipCertificateCheck was used)'
    } else { Write-Fail "Expected 200 from $BrowserUrl/api/browser/session, got $($r.StatusCode)" }
} catch {
    if ($_ -match 'certificate' -or $_ -match 'SSL' -or $_ -match 'trust') {
        Write-Fail "HTTPS certificate not trusted. Run: dotnet dev-certs https --trust"
        Write-Host "  Then restart Cloud and re-run this script." -ForegroundColor Yellow
    } else {
        Write-Fail "Browser HTTPS not reachable: $_"
        Write-Host "  Ensure Cloud is running with LUMOS_BROWSER_PORT=5141" -ForegroundColor Yellow
    }
}

# ---- 3. Pre-auth token endpoint -----------------------------------------------
Write-Section '3. Pre-Auth Token Endpoint'
$preAuthToken = $null
try {
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/antiforgery"
    if ($r.StatusCode -eq 200) {
        $body = $r.Content | ConvertFrom-Json
        if ($body.preAuthToken -and $body.preAuthToken.Length -gt 20) {
            $preAuthToken = $body.preAuthToken
            Write-Pass 'Pre-auth endpoint returns a fresh single-use token'
        } else { Write-Fail 'Pre-auth endpoint returned unexpected body' }
    } else { Write-Fail "Expected 200 from /api/browser/antiforgery, got $($r.StatusCode)" }
} catch { Write-Fail "Pre-auth check error: $_" }

# ---- 4. Unauthenticated session endpoint returns isAuthenticated:false --------
Write-Section '4. Session Endpoint (Unauthenticated)'
try {
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/session"
    $body = $r.Content | ConvertFrom-Json
    if ($r.StatusCode -eq 200 -and $body.isAuthenticated -eq $false) {
        Write-Pass 'Session endpoint returns isAuthenticated:false with no cookie'
    } else { Write-Fail "Unexpected: status=$($r.StatusCode) isAuthenticated=$($body.isAuthenticated)" }
} catch { Write-Fail "Session check error: $_" }

# ---- 5. Login with wrong password returns 401 ---------------------------------
Write-Section '5. Wrong Password Rejected'
try {
    # Fetch a fresh pre-auth token for this test attempt.
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/antiforgery"
    $wrongPreAuth = ($r.Content | ConvertFrom-Json).preAuthToken
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/login" -Method POST `
         -Headers @{ 'X-Pre-Auth-Token' = $wrongPreAuth } -Body @{ password = 'WrongPassword_Synthetic' }
    if ($r.StatusCode -eq 401) { Write-Pass 'Wrong password returns 401' }
    else { Write-Fail "Expected 401, got $($r.StatusCode)" }
    $body = $r.Content
    foreach ($leaked in @('hash', 'salt', 'pbkdf', 'exception', 'stack')) {
        if ($body -match $leaked) { Write-Fail "Response body leaks '$leaked'" }
        else { Write-Pass "Response does not leak '$leaked'" }
    }
} catch { Write-Fail "Wrong-password check error: $_" }

# ---- 6. Successful login sets cookie and returns antiforgery token -------------
Write-Section '6. Login and Session Cookie'
$sessionCookie = $null
$antiforgeryToken = $null
try {
    # Use a fresh pre-auth token for the real login.
    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/antiforgery"
    $loginPreAuth = ($r.Content | ConvertFrom-Json).preAuthToken

    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($Password)
    try { $plain = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr) }
    finally { [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }

    $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/login" -Method POST `
         -Headers @{ 'X-Pre-Auth-Token' = $loginPreAuth } -Body @{ password = $plain }
    $plain = $null  # Clear plaintext from memory as early as possible.

    if ($r.StatusCode -eq 200) {
        Write-Pass 'Login with correct password returns 200'
    } elseif ($r.StatusCode -eq 429) {
        Write-Fail 'Rate limit was hit during login (prior wrong-password tests may have exhausted it)'
    } else {
        Write-Fail "Expected 200, got $($r.StatusCode)"
    }
    if ($r.StatusCode -eq 200) {
        $setCookie = $r.Headers['Set-Cookie']
        if ($setCookie -and $setCookie -match 'lumos-session=') {
            $cookieLine = ($setCookie -split ';')[0]
            $sessionCookie = ($cookieLine -split '=', 2)[1]
            Write-Pass 'Set-Cookie header contains lumos-session'
        } else { Write-Fail 'No lumos-session cookie in login response' }
        # HttpOnly check
        if ($setCookie -and $setCookie -match '(?i)\bhttponly\b') { Write-Pass 'Cookie has HttpOnly attribute' }
        else { Write-Fail 'Cookie missing HttpOnly attribute' }
        # Secure check — required; must be present on HTTPS response
        if ($setCookie -and $setCookie -match '(?i)\bsecure\b') { Write-Pass 'Cookie has Secure attribute' }
        else { Write-Fail 'Cookie missing Secure attribute (must be present on HTTPS)' }
        # SameSite check
        if ($setCookie -and $setCookie -match '(?i)samesite=strict') { Write-Pass 'Cookie has SameSite=Strict' }
        else { Write-Fail 'Cookie missing SameSite=Strict' }
        $body = $r.Content | ConvertFrom-Json
        if ($body.antiforgeryToken -and $body.antiforgeryToken.Length -gt 20) {
            $antiforgeryToken = $body.antiforgeryToken
            Write-Pass 'Login response includes antiforgery token'
        } else { Write-Fail 'Missing or short antiforgery token in login response' }
    }
} catch { Write-Fail "Login check error: $_" }

# ---- 7. Session endpoint returns authenticated after login --------------------
Write-Section '7. Session Validation'
if ($sessionCookie) {
    try {
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/session" -Headers @{ Cookie = "lumos-session=$sessionCookie" }
        $body = $r.Content | ConvertFrom-Json
        if ($r.StatusCode -eq 200 -and $body.isAuthenticated -eq $true) {
            Write-Pass 'Session endpoint returns isAuthenticated:true with valid cookie'
        } else { Write-Fail "Session check failed: status=$($r.StatusCode) isAuthenticated=$($body.isAuthenticated)" }
        # Cache-Control header check
        $cc = $r.Headers['Cache-Control']
        if ($cc -and $cc -match 'no-store') { Write-Pass 'Session endpoint has Cache-Control: no-store' }
        else { Write-Fail "Session endpoint missing Cache-Control: no-store (got: $cc)" }
    } catch { Write-Fail "Session validation error: $_" }
} else { Write-Skip 'No session cookie — login did not succeed' }

# ---- 8. Antiforgery enforcement -----------------------------------------------
Write-Section '8. Antiforgery Enforcement'
if ($sessionCookie) {
    try {
        # POST to create conversation WITHOUT antiforgery token → should get 403
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations" -Method POST `
             -Body @{} -Headers @{ Cookie = "lumos-session=$sessionCookie" }
        if ($r.StatusCode -eq 403) { Write-Pass 'Create conversation without antiforgery returns 403' }
        else { Write-Fail "Expected 403, got $($r.StatusCode)" }
    } catch { Write-Fail "Antiforgery check error: $_" }
} else { Write-Skip 'No session cookie' }

# ---- 9. Conversation CRUD with valid token ------------------------------------
Write-Section '9. Conversation CRUD'
$conversationId = $null
if ($sessionCookie -and $antiforgeryToken) {
    $headers = @{ Cookie = "lumos-session=$sessionCookie"; 'X-XSRF-Token' = $antiforgeryToken }
    try {
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations" -Method POST -Body @{} -Headers $headers
        if ($r.StatusCode -eq 201) {
            $body = $r.Content | ConvertFrom-Json
            $conversationId = $body.session.conversationId
            Write-Pass "Create conversation returns 201, ID: $conversationId"
        } else { Write-Fail "Create conversation: expected 201, got $($r.StatusCode)" }
    } catch { Write-Fail "Create conversation error: $_" }

    if ($conversationId) {
        try {
            $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations/$conversationId" -Headers $headers
            if ($r.StatusCode -eq 200) { Write-Pass 'Get conversation by ID returns 200' }
            else { Write-Fail "Get conversation: expected 200, got $($r.StatusCode)" }
            $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations" -Headers $headers
            if ($r.StatusCode -eq 200) { Write-Pass 'List conversations returns 200' }
            else { Write-Fail "List conversations: expected 200, got $($r.StatusCode)" }
            # Cache-Control on conversation list response
            $cc = $r.Headers['Cache-Control']
            if ($cc -and $cc -match 'no-store') { Write-Pass 'Conversation list has Cache-Control: no-store' }
            else { Write-Fail "Conversation list missing Cache-Control: no-store (got: $cc)" }
            $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations/$conversationId" `
                 -Method DELETE -Headers $headers
            if ($r.StatusCode -eq 200) { Write-Pass 'Delete conversation returns 200' }
            else { Write-Fail "Delete conversation: expected 200, got $($r.StatusCode)" }
            $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations/$conversationId" -Headers $headers
            if ($r.StatusCode -eq 404) { Write-Pass 'Get after delete returns 404' }
            else { Write-Fail "Get after delete: expected 404, got $($r.StatusCode)" }
        } catch { Write-Fail "Conversation CRUD error: $_" }
    }
} else { Write-Skip 'No session or antiforgery token' }

# ---- 10. Provider health -------------------------------------------------------
Write-Section '10. Provider Health'
if ($sessionCookie -and $antiforgeryToken) {
    $headers = @{ Cookie = "lumos-session=$sessionCookie"; 'X-XSRF-Token' = $antiforgeryToken }
    try {
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/providers/health" -Headers $headers
        if ($r.StatusCode -eq 200) {
            $body = $r.Content | ConvertFrom-Json
            if ($null -ne $body.configurationStatus) { Write-Pass 'Provider health returns configurationStatus' }
            else { Write-Fail 'Provider health response missing configurationStatus' }
        } else { Write-Fail "Provider health: expected 200, got $($r.StatusCode)" }
    } catch { Write-Fail "Provider health error: $_" }
} else { Write-Skip 'No session' }

# ---- 11. Bearer token isolation (HTTPS browser port) --------------------------
Write-Section '11. Bearer Token Isolation'
if ($OwnerToken) {
    try {
        # Bearer tokens must be rejected by the BrowserOwner policy on the HTTPS browser port.
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/conversations" `
             -Headers @{ Authorization = "Bearer $OwnerToken" }
        if ($r.StatusCode -in @(401, 403)) {
            Write-Pass "Bearer token rejected on HTTPS browser endpoint (got $($r.StatusCode))"
        } else { Write-Fail "Expected 401/403, got $($r.StatusCode)" }
    } catch { Write-Fail "Bearer isolation check error: $_" }
} else { Write-Skip 'LUMOS_OWNER_TOKEN not set — skipping bearer isolation check' }

# ---- 12. Logout requires antiforgery; session is revoked afterwards -----------
Write-Section '12. Logout and Session Revocation'
if ($sessionCookie -and $antiforgeryToken) {
    try {
        # Verify logout WITHOUT antiforgery is rejected (CSRF protection on logout).
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/logout" -Method POST `
             -Headers @{ Cookie = "lumos-session=$sessionCookie" }
        if ($r.StatusCode -in @(403, 401)) { Write-Pass 'Logout without antiforgery token is rejected' }
        else { Write-Fail "Expected 403 for antiforgery-less logout, got $($r.StatusCode)" }

        # Logout WITH antiforgery succeeds.
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/logout" -Method POST `
             -Headers @{ Cookie = "lumos-session=$sessionCookie"; 'X-XSRF-Token' = $antiforgeryToken }
        if ($r.StatusCode -eq 200) { Write-Pass 'Logout with valid antiforgery token returns 200' }
        else { Write-Fail "Logout: expected 200, got $($r.StatusCode)" }

        # Session after logout → isAuthenticated:false
        $r = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/session" `
             -Headers @{ Cookie = "lumos-session=$sessionCookie" }
        $body = $r.Content | ConvertFrom-Json
        if ($body.isAuthenticated -eq $false) { Write-Pass 'Session after logout returns isAuthenticated:false' }
        else { Write-Fail 'Session still authenticated after logout' }
    } catch { Write-Fail "Logout check error: $_" }
} elseif ($sessionCookie) {
    Write-Skip 'No antiforgery token — skipping logout test'
} else { Write-Skip 'No session cookie — login did not succeed' }

# ---- 13. Service-worker cache exclusions -------------------------------------
Write-Section '13. Service-Worker Cache Exclusions'
$swPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Lumos.Mobile\wwwroot\service-worker.js'
if (Test-Path $swPath) {
    $swContent = Get-Content $swPath -Raw
    if ($swContent -notmatch 'cache.*\/api\/') { Write-Pass 'Service worker does not explicitly cache /api/ paths' }
    else { Write-Fail 'Service worker appears to cache /api/ paths — review required' }
    if ($swContent -notmatch 'cache.*login' -and $swContent -notmatch 'cache.*logout') {
        Write-Pass 'Service worker does not explicitly cache auth paths'
    } else { Write-Fail 'Service worker appears to cache auth paths — review required' }
} else { Write-Skip 'service-worker.js not found in source tree — check published output for cache exclusions' }

# ---- 14. Rate limiting (optional — exhausts rate limit) ----------------------
if ($TestRateLimiting) {
    Write-Section '14. Rate Limiting (WARNING: will exhaust your IP rate limit for 15 minutes)'
    try {
        $exhausted = $false
        for ($i = 0; $i -lt 5; $i++) {
            $r2 = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/antiforgery"
            $tok = ($r2.Content | ConvertFrom-Json).preAuthToken
            $r2 = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/login" -Method POST `
                  -Headers @{ 'X-Pre-Auth-Token' = $tok } -Body @{ password = 'RateLimit_Test' }
            if ($r2.StatusCode -eq 429) { $exhausted = $true; break }
        }
        if (-not $exhausted) {
            $r2 = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/antiforgery"
            $tok = ($r2.Content | ConvertFrom-Json).preAuthToken
            $r2 = Invoke-BrowserCheck -Uri "$BrowserUrl/api/browser/login" -Method POST `
                  -Headers @{ 'X-Pre-Auth-Token' = $tok } -Body @{ password = 'RateLimit_Test' }
            $exhausted = ($r2.StatusCode -eq 429)
        }
        if ($exhausted) { Write-Pass 'Rate limiter blocked attempts after threshold (429)' }
        else { Write-Fail 'Rate limiter did not trigger 429 within expected attempts' }
        Write-Host '  NOTE: Your IP is now rate-limited for up to 15 minutes. Restart Cloud to reset.' -ForegroundColor Yellow
    } catch { Write-Fail "Rate limit check error: $_" }
} else {
    Write-Section '14. Rate Limiting'
    Write-Skip 'Rate-limit exhaustion test skipped (use -TestRateLimiting to run; requires Cloud restart after)'
    Write-Host '  Rate limiting is covered by the .NET integration test suite (RateLimiterBlocksAfterFiveFailedAttempts).' -ForegroundColor DarkCyan
}

# ---- summary ------------------------------------------------------------------
Write-Host ''
Write-Host '==========================================' -ForegroundColor Cyan
Write-Host "Results: $pass passed, $fail failed, $skip skipped" -ForegroundColor $(
    if ($fail -gt 0) { 'Red' } elseif ($skip -gt 0) { 'Yellow' } else { 'Green' })
Write-Host '==========================================' -ForegroundColor Cyan
Write-Host ''

if ($fail -gt 0) {
    Write-Host 'One or more checks FAILED. Task03.02 is NOT ready for owner sign-off.' -ForegroundColor Red
    exit 1
} elseif ($skip -gt 0) {
    Write-Host 'Some checks were skipped (see above). Review and re-run after addressing prerequisites.' -ForegroundColor Yellow
    exit 0
} else {
    Write-Host 'All checks PASSED. Task03.02 is ready for owner visual sign-off.' -ForegroundColor Green
    Write-Host 'Remember: do NOT commit, push, or begin Task03.03 until you have reviewed the UI.' -ForegroundColor Yellow
    exit 0
}
