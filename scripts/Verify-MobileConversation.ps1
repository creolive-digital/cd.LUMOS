#Requires -Version 7.0
<#
.SYNOPSIS
Checks a running HTTPS browser gateway; generation requires -AllowApiCharges.
.DESCRIPTION
Uses only its own temporary session/conversation. No redirects or TLS validation bypass.
Live mode sends one 128-token text request, tools/failover disabled; no client retry.
Server provider retry limits still apply. Errors never print response bodies or secrets.
#>
[CmdletBinding()]
param(
    [string]$CloudUrl = 'http://127.0.0.1:5140',
    [string]$BrowserUrl = 'https://localhost:5141',
    [Security.SecureString]$Password,
    [string]$OwnerToken = $env:LUMOS_OWNER_TOKEN,
    [switch]$AllowApiCharges
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Validate before prompting or touching secrets. Exact canonical loopback origins only.
if ($CloudUrl -notmatch '\Ahttp://127\.0\.0\.1:([1-9][0-9]{0,4})\z' -or [int]$Matches[1] -gt 65535) { throw 'Invalid owner loopback URL.' }
if ($BrowserUrl -notmatch '\Ahttps://localhost:([1-9][0-9]{0,4})\z' -or [int]$Matches[1] -gt 65535) { throw 'Invalid HTTPS browser loopback URL.' }
if ([string]::IsNullOrWhiteSpace($OwnerToken)) { throw 'Owner token required for mandatory bearer isolation check.' }
if (-not $Password) { $Password = Read-Host 'Owner browser password' -AsSecureString }
$handler = [Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$handler.UseCookies = $false
$client = [Net.Http.HttpClient]::new($handler)
$client.Timeout = [TimeSpan]::FromSeconds(90)
$cookie = $null; $xsrf = $null; $conversation = $null; $failed = $false; $checks = 0
function Assert-Check([bool]$Condition) {
    if (-not $Condition) { throw 'Mandatory browser acceptance check failed.' }
    $script:checks++
}
function Request([string]$Path, [string]$Method = 'GET', $Body = $null, [bool]$Authenticated = $false, [bool]$Antiforgery = $true, [string]$Origin = $BrowserUrl, [string]$PreAuth = '', [bool]$Bearer = $false) {
    $req = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), "$BrowserUrl$Path")
    try {
        $req.Headers.Add('Origin', $Origin)
        if ($Bearer) { $req.Headers.Add('Authorization', "Bearer $OwnerToken") }
        if ($Authenticated) {
            $req.Headers.Add('Cookie', "lumos-session=$script:cookie")
            if ($Antiforgery) { $req.Headers.Add('X-XSRF-Token', $script:xsrf) }
        }
        if ($PreAuth) { $req.Headers.Add('X-Pre-Auth-Token', $PreAuth) }
        if ($null -ne $Body) { $req.Content = [Net.Http.StringContent]::new(($Body | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json') }
        $response = $client.SendAsync($req).GetAwaiter().GetResult()
        try {
            $text = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            $json = if ($text) { $text | ConvertFrom-Json } else { $null }
            $setCookie = if ($response.Headers.Contains('Set-Cookie')) { @($response.Headers.GetValues('Set-Cookie')) -join ';' } else { '' }
            # Retain only our newly created cleanup handles before security assertions can fail.
            if ($Path -eq '/api/browser/login' -and $Method -eq 'POST' -and $setCookie -match 'lumos-session=([^;]+)') {
                $script:cookie = $Matches[1]
                if ($json -and $json.PSObject.Properties['antiforgeryToken']) { $script:xsrf = $json.antiforgeryToken }
            }
            if ($Path -eq '/api/browser/conversations' -and $Method -eq 'POST' -and [int]$response.StatusCode -eq 201 -and $json) {
                $script:conversation = $json.session.conversationId
            }
            Assert-Check ($response.Headers.CacheControl.NoStore -eq $true)
            Assert-Check ([int]$response.StatusCode -notin 300..399)
            return @{ Status = [int]$response.StatusCode; Body = $json; Cookie = $setCookie }
        } finally { $response.Dispose() }
    } finally { $req.Dispose() }
}
try {
    # HTTP must never serve browser APIs or WASM.
    foreach ($path in @('/api/browser/session', '/api/browser/antiforgery', '/', '/_framework/blazor.webassembly.js')) {
        $r = $client.GetAsync("$CloudUrl$path").GetAwaiter().GetResult()
        try { Assert-Check ([int]$r.StatusCode -eq 403) } finally { $r.Dispose() }
    }
    $r = Request '/api/browser/conversations' -Bearer $true; Assert-Check ($r.Status -eq 401)
    $r = Request '/api/browser/session'; Assert-Check ($r.Status -eq 200 -and -not $r.Body.isAuthenticated)
    $r = Request '/api/browser/login' 'POST' @{password='synthetic-invalid'}; Assert-Check ($r.Status -eq 403)
    $pre = (Request '/api/browser/antiforgery').Body.preAuthToken
    $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Password)
    try { $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr); $r = Request '/api/browser/login' 'POST' @{password=$plain} -PreAuth $pre }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr); $plain = $null }
    # Capture cleanup state before asserting any other login response properties.
    if ($r.Cookie -match 'lumos-session=([^;]+)') { $cookie = $Matches[1] }
    if ($r.Body) { $xsrf = $r.Body.antiforgeryToken }
    Assert-Check ($r.Status -eq 200 -and $cookie -and $xsrf)
    foreach ($attribute in @('httponly', 'secure', 'samesite=strict')) { Assert-Check ($r.Cookie -match "(?i)$attribute") }
    $r = Request '/api/browser/session' -Authenticated $true; Assert-Check $r.Body.isAuthenticated
    $r = Request '/api/browser/conversations' 'POST' @{} $true $false; Assert-Check ($r.Status -eq 403)
    $r = Request '/api/browser/logout' 'POST' -Authenticated $true -Origin 'https://example.invalid'; Assert-Check ($r.Status -eq 403)
    $r = Request '/api/browser/logout' 'POST' -Authenticated $true -Antiforgery $false; Assert-Check ($r.Status -eq 403)
    $r = Request '/api/browser/conversations' 'POST' @{} $true
    if ($r.Status -eq 201) { $conversation = $r.Body.session.conversationId }
    Assert-Check ($r.Status -eq 201 -and $conversation)
    $r = Request '/api/browser/conversations' -Authenticated $true; Assert-Check ($r.Status -eq 200 -and $conversation -in $r.Body.conversations.conversationId)
    $r = Request "/api/browser/conversations/$conversation" -Authenticated $true; Assert-Check ($r.Status -eq 200)
    $r = Request "/api/browser/conversations/$conversation/messages" 'POST' @{text='tools forbidden';enableTools=$true} $true; Assert-Check ($r.Status -eq 403)
    if ($AllowApiCharges) {
        $r = Request "/api/browser/conversations/$conversation/messages" 'POST' @{text='Reply with OK.';maxOutputTokens=128;enableTools=$false;authorizeTransientFailover=$false} $true
        Assert-Check ($r.Status -eq 200 -and $r.Body.session.messages.Count -eq 2)
        Write-Host 'Opted-in bounded live text verification succeeded; no generated text printed.'
    }
    $r = Request "/api/browser/conversations/$conversation" 'DELETE' -Authenticated $true; Assert-Check ($r.Status -eq 200)
    $r = Request "/api/browser/conversations/$conversation" -Authenticated $true; Assert-Check ($r.Status -eq 404); $conversation = $null
} catch { $failed = $true; Write-Host 'Browser verification failed. Check HTTPS trust, configuration and mandatory server controls.' }
finally {
    if ($conversation -and $cookie -and $xsrf) {
        try { $r = Request "/api/browser/conversations/$conversation" 'DELETE' -Authenticated $true; if ($r.Status -notin @(200,404)) { $failed = $true } }
        catch { $failed = $true; Write-Host 'Temporary conversation cleanup failed.' }
    }
    if ($cookie -and $xsrf) {
        try {
            $r = Request '/api/browser/logout' 'POST' -Authenticated $true; Assert-Check ($r.Status -eq 200)
            $r = Request '/api/browser/session' -Authenticated $true; Assert-Check (-not $r.Body.isAuthenticated)
        } catch { $failed = $true; Write-Host 'Temporary session cleanup or revocation check failed.' }
    }
    $client.Dispose(); $cookie = $null; $xsrf = $null
}
Write-Host "Mandatory checks completed: $checks; live generation opted in: $([bool]$AllowApiCharges)"
if ($failed) { exit 1 }
exit 0
