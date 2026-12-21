<#
.SYNOPSIS
Owner-only live conversation verification. May incur Gemini API charges.
.DESCRIPTION
Requires an already running local Cloud and explicit -AllowApiCharges. At most two
message POSTs with128 output tokens each. No failover permission. Normal provider
availability retries still apply (maximum3 attempts per submission,6 overall).
Never run automatically in CI/tests. Prints only sanitized IDs/status/time/usage.
.EXAMPLE
./scripts/Verify-Conversation.ps1 -AllowApiCharges
#>
[CmdletBinding()]
param(
    [switch] $AllowApiCharges,
    [string] $BaseUrl = 'http://127.0.0.1:5140'
)

$ErrorActionPreference = 'Stop'
if (!$AllowApiCharges) { throw 'No live requests made. Owner execution and possible API charges require -AllowApiCharges.' }

function Invoke-LumosConversationJson {
    param(
        [string] $Method,
        [string] $Path,
        [object] $Payload,
        [System.Threading.CancellationToken] $CancellationToken
    )
    $conversationRequest = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), $Path)
    try {
        if ($null -ne $Payload) {
            $conversationRequest.Content = [System.Net.Http.StringContent]::new(($Payload | ConvertTo-Json -Compress), [System.Text.Encoding]::UTF8, 'application/json')
        }
        $conversationResponse = $conversationHttp.SendAsync($conversationRequest, $CancellationToken).GetAwaiter().GetResult()
        try {
            if (!$conversationResponse.IsSuccessStatusCode) { throw 'Local conversation operation did not succeed.' }
            $conversationResponse.Content.ReadAsStringAsync($CancellationToken).GetAwaiter().GetResult() | ConvertFrom-Json
        } finally { $conversationResponse.Dispose() }
    } finally { $conversationRequest.Dispose() }
}

$conversationId = $null
$conversationHttp = $null
$conversationDeadline = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(270))
try {
    $conversationUri = $null
    $conversationIp = $null
    if (![Uri]::TryCreate($BaseUrl, [UriKind]::Absolute, [ref] $conversationUri) -or $conversationUri.Scheme -ne 'http' -or
        ![System.Net.IPAddress]::TryParse($conversationUri.Host, [ref] $conversationIp) -or ![System.Net.IPAddress]::IsLoopback($conversationIp) -or
        $conversationUri.UserInfo -or $conversationUri.Query -or $conversationUri.Fragment -or $conversationUri.AbsolutePath -ne '/') {
        throw 'Only a literal loopback HTTP root URL is allowed.'
    }
    $conversationOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'Process')
    if ([string]::IsNullOrEmpty($conversationOwnerToken) -and $IsWindows) {
        $conversationOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
    }
    $conversationTokenBytes = [Convert]::FromBase64String($conversationOwnerToken)
    if ($conversationTokenBytes.Length -ne 32 -or [Convert]::ToBase64String($conversationTokenBytes) -cne $conversationOwnerToken) { throw 'Invalid local owner credential.' }
    $conversationHandler = [System.Net.Http.HttpClientHandler]::new()
    $conversationHandler.AllowAutoRedirect = $false
    $conversationHandler.UseCookies = $false
    $conversationHttp = [System.Net.Http.HttpClient]::new($conversationHandler)
    $conversationHttp.BaseAddress = $conversationUri
    $conversationHttp.Timeout = [TimeSpan]::FromSeconds(125)
    $conversationHttp.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $conversationOwnerToken)
    $conversationCreated = Invoke-LumosConversationJson -Method POST -Path '/api/conversations' -Payload @{} -CancellationToken $conversationDeadline.Token
    $conversationParsedId = [guid]::Empty
    if ($conversationCreated.status -ne 'Succeeded' -or ![guid]::TryParse($conversationCreated.session.conversationId, [ref] $conversationParsedId) -or $conversationParsedId -eq [guid]::Empty) {
        throw 'Invalid creation response.'
    }
    $conversationId = $conversationParsedId.ToString()
    $conversationMarker = 'lumos-check-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $conversationPrompts = @("Remember this harmless verification code word: $conversationMarker. Reply briefly.", 'What verification code word did I give you? Reply only with that word.')
    for ($conversationTurn = 0; $conversationTurn -lt 2; $conversationTurn++) {
        $conversationWatch = [System.Diagnostics.Stopwatch]::StartNew()
        $conversationResult = Invoke-LumosConversationJson -Method POST -Path "/api/conversations/$conversationId/messages" -Payload @{
            text = $conversationPrompts[$conversationTurn]; maxOutputTokens = 128; authorizeTransientFailover = $false
        } -CancellationToken $conversationDeadline.Token
        if ($conversationResult.status -ne 'Succeeded' -or $conversationResult.session.messages.Count -ne (($conversationTurn + 1) * 2) -or
            $conversationResult.session.messages[-1].role -ne 'Assistant' -or [string]::IsNullOrWhiteSpace($conversationResult.session.messages[-1].content)) {
            throw 'Conversation turn did not produce a visible answer.'
        }
        if ($conversationTurn -eq 1 -and !$conversationResult.session.messages[-1].content.Contains($conversationMarker, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Multi-turn code-word correlation was not verified.'
        }
        $conversationUsage = $conversationResult.generation.usage
        $conversationInput = if ($null -ne $conversationUsage.inputTokens) { [long] $conversationUsage.inputTokens } else { 'unknown' }
        $conversationOutput = if ($null -ne $conversationUsage.outputTokens) { [long] $conversationUsage.outputTokens } else { 'unknown' }
        $conversationTotal = if ($null -ne $conversationUsage.totalTokens) { [long] $conversationUsage.totalTokens } else { 'unknown' }
        Write-Output "CONVERSATION: id=$conversationId turn=$($conversationTurn + 1) status=Succeeded elapsedMs=$($conversationWatch.ElapsedMilliseconds) inputTokens=$conversationInput outputTokens=$conversationOutput totalTokens=$conversationTotal"
    }
    $conversationHistory = Invoke-LumosConversationJson -Method GET -Path "/api/conversations/$conversationId" -CancellationToken $conversationDeadline.Token
    if ($conversationHistory.session.messages.Count -ne 4) { throw 'Stored history was not verified.' }
    Write-Output "MULTI-TURN VERIFIED: id=$conversationId turns=2 visibleMessages=4 codeWordCorrelated=True"
} catch {
    throw 'Conversation verification failed. Check sanitized owner API statuses; raw diagnostics are suppressed.'
} finally {
    if ($conversationHttp -and $conversationId) {
        $conversationCleanup = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(5))
        try { Invoke-LumosConversationJson -Method DELETE -Path "/api/conversations/$conversationId" -CancellationToken $conversationCleanup.Token | Out-Null }
        catch { Write-Warning 'Temporary conversation cleanup was not confirmed; its absolute TTL still applies.' }
        finally { $conversationCleanup.Dispose() }
    }
    if ($conversationHttp) { $conversationHttp.Dispose() }
    $conversationDeadline.Dispose()
    Remove-Variable conversationOwnerToken, conversationTokenBytes -ErrorAction SilentlyContinue
}
