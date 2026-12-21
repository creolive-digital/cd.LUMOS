<#
.SYNOPSIS
Owner-only live AI-tool verification; Gemini requests may incur API charges.
.DESCRIPTION
Requires an already running updated local Cloud and authorized Agent. Never run in
CI. At most two message POSTs,128 output tokens per model round, no failover.
Hard server bounds:4 rounds,3 executions per message; at most24 generation
attempts overall under the maximum3 attempts per provider. Only discovery and ping.
Prints application evidence, never model text, credentials or raw provider errors.
.EXAMPLE
./scripts/Verify-AITools.ps1 -AllowApiCharges -TargetDeviceId pc-one
#>
[CmdletBinding()]
param(
    [switch] $AllowApiCharges,
    [string] $BaseUrl = 'http://127.0.0.1:5140',
    [string] $TargetDeviceId = 'pc-one'
)

$ErrorActionPreference = 'Stop'
if (!$AllowApiCharges) { throw 'No live requests made. Explicit owner execution and possible charges require -AllowApiCharges.' }

function Invoke-LumosToolJson {
    param([string] $Method, [string] $Path, [object] $Payload, [System.Threading.CancellationToken] $CancellationToken)
    $toolRequest = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), $Path)
    try {
        if ($null -ne $Payload) {
            $toolRequest.Content = [System.Net.Http.StringContent]::new(($Payload | ConvertTo-Json -Compress -Depth 8), [System.Text.Encoding]::UTF8, 'application/json')
        }
        $toolResponse = $toolHttp.SendAsync($toolRequest, $CancellationToken).GetAwaiter().GetResult()
        try {
            if (!$toolResponse.IsSuccessStatusCode) { throw 'Local tool verification operation failed.' }
            $toolResponse.Content.ReadAsStringAsync($CancellationToken).GetAwaiter().GetResult() | ConvertFrom-Json
        } finally { $toolResponse.Dispose() }
    } finally { $toolRequest.Dispose() }
}

$toolConversationId = $null
$toolHttp = $null
$toolDeadline = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(270))
try {
    $toolUri = $null
    if (![Uri]::TryCreate($BaseUrl, [UriKind]::Absolute, [ref] $toolUri) -or
        $toolUri.Scheme -ne 'http' -or $toolUri.Host -ne '127.0.0.1' -or
        $toolUri.UserInfo -or $toolUri.Query -or $toolUri.Fragment -or $toolUri.AbsolutePath -ne '/') {
        throw 'Only the IPv4 loopback HTTP root URL is allowed.'
    }
    if ($TargetDeviceId -cnotmatch '^[A-Za-z0-9._-]{1,64}$') { throw 'Invalid target device identity.' }
    $toolOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'Process')
    if ([string]::IsNullOrEmpty($toolOwnerToken) -and $IsWindows) {
        $toolOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
    }
    $toolTokenBytes = [Convert]::FromBase64String($toolOwnerToken)
    if ($toolTokenBytes.Length -ne 32 -or [Convert]::ToBase64String($toolTokenBytes) -cne $toolOwnerToken) { throw 'Invalid local owner credential.' }
    $toolHandler = [System.Net.Http.HttpClientHandler]::new()
    $toolHandler.AllowAutoRedirect = $false
    $toolHandler.UseCookies = $false
    $toolHttp = [System.Net.Http.HttpClient]::new($toolHandler)
    $toolHttp.BaseAddress = $toolUri
    $toolHttp.Timeout = [TimeSpan]::FromSeconds(125)
    $toolHttp.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $toolOwnerToken)
    $toolAgents = @(Invoke-LumosToolJson -Method GET -Path '/api/agents' -CancellationToken $toolDeadline.Token)
    if (@($toolAgents | Where-Object DeviceId -ceq $TargetDeviceId).Count -ne 1) { throw 'Target authorized Agent must already be connected.' }
    $toolDefinitions = @(Invoke-LumosToolJson -Method GET -Path '/api/tools' -CancellationToken $toolDeadline.Token)
    if (@($toolDefinitions | Where-Object Name -ceq 'system_ping').Count -ne 1 -or
        @($toolDefinitions | Where-Object Name -ceq 'list_connected_devices').Count -ne 1) { throw 'Updated allowlisted tool definitions are unavailable.' }
    $toolCreated = Invoke-LumosToolJson -Method POST -Path '/api/conversations' -Payload @{} -CancellationToken $toolDeadline.Token
    $toolParsedId = [guid]::Empty
    if ($toolCreated.status -ne 'Succeeded' -or ![guid]::TryParse($toolCreated.session.conversationId, [ref] $toolParsedId) -or $toolParsedId -eq [guid]::Empty) { throw 'Invalid temporary session.' }
    $toolConversationId = $toolParsedId.ToString()
    $toolPrompts = @(
        'Use list_connected_devices now. Briefly summarize only the verified connectivity.',
        "Use system_ping exactly once for targetDeviceId $TargetDeviceId. Report only the verified actual outcome."
    )
    for ($toolTurn = 0; $toolTurn -lt 2; $toolTurn++) {
        $toolWatch = [System.Diagnostics.Stopwatch]::StartNew()
        $toolResult = Invoke-LumosToolJson -Method POST -Path "/api/conversations/$toolConversationId/messages" -Payload @{
            text = $toolPrompts[$toolTurn]; maxOutputTokens = 128; authorizeTransientFailover = $false; enableTools = $true
        } -CancellationToken $toolDeadline.Token
        if ($toolResult.status -ne 'Succeeded' -or $toolResult.modelRounds -gt 4 -or $toolResult.executions.Count -gt 4) { throw 'Bounded AI turn was not successful.' }
        $toolExpectedName = if ($toolTurn -eq 0) { 'list_connected_devices' } else { 'system_ping' }
        $toolExpectedCode = if ($toolTurn -eq 0) { 'DevicesListed' } else { 'PongVerified' }
        $toolEvidence = @($toolResult.executions | Where-Object { $_.toolName -ceq $toolExpectedName -and $_.status -ceq 'Completed' -and $_.code -ceq $toolExpectedCode })
        if ($toolEvidence.Count -ne 1) { throw 'Authoritative tool evidence was not verified.' }
        $toolInvocation = [guid]::Empty
        if (![guid]::TryParse($toolEvidence[0].invocationId, [ref] $toolInvocation) -or $toolInvocation -eq [guid]::Empty) { throw 'Invalid invocation correlation.' }
        $toolTaskText = 'none'
        if ($toolTurn -eq 1) {
            $toolTaskId = [guid]::Empty
            if ($toolEvidence[0].targetDeviceId -cne $TargetDeviceId -or ![guid]::TryParse($toolEvidence[0].taskId, [ref] $toolTaskId) -or $toolTaskId -eq [guid]::Empty) { throw 'Missing ping correlation.' }
            $toolTask = Invoke-LumosToolJson -Method GET -Path "/api/tasks/$toolTaskId" -CancellationToken $toolDeadline.Token
            if ($toolTask.status -cne 'Succeeded' -or $toolTask.request.taskId -ne $toolTaskId -or
                $toolTask.request.targetDeviceId -cne $TargetDeviceId -or $toolTask.request.tool -cne 'system.ping' -or $toolTask.request.protocolVersion -ne 1 -or
                $toolTask.result.taskId -ne $toolTaskId -or $toolTask.result.status -cne 'Succeeded' -or
                $toolTask.result.output -cne 'pong' -or $toolTask.result.errorCode -cne 'None' -or $toolTask.result.protocolVersion -ne 1) { throw 'Actual correlated pong was not verified.' }
            $toolTaskText = $toolTaskId.ToString()
        }
        $toolUsage = $toolResult.generation.usage
        $toolInput = if ($null -ne $toolUsage.inputTokens) { [long] $toolUsage.inputTokens } else { 'unknown' }
        $toolOutput = if ($null -ne $toolUsage.outputTokens) { [long] $toolUsage.outputTokens } else { 'unknown' }
        $toolTotal = if ($null -ne $toolUsage.totalTokens) { [long] $toolUsage.totalTokens } else { 'unknown' }
        Write-Output "AI TOOL: conversationId=$toolConversationId tool=$toolExpectedName invocationId=$toolInvocation taskId=$toolTaskText status=Completed code=$toolExpectedCode elapsedMs=$($toolWatch.ElapsedMilliseconds) finalRoundInputTokens=$toolInput finalRoundOutputTokens=$toolOutput finalRoundTotalTokens=$toolTotal"
    }
    Write-Output "AI TOOLS VERIFIED: conversationId=$toolConversationId discovery=True correlatedPong=True"
} catch {
    throw 'AI-tool verification failed. Check sanitized owner statuses, local authentication, Agent connectivity and Gemini configuration; raw errors are suppressed.'
} finally {
    if ($toolHttp -and $toolConversationId) {
        $toolCleanup = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(5))
        try { Invoke-LumosToolJson -Method DELETE -Path "/api/conversations/$toolConversationId" -CancellationToken $toolCleanup.Token | Out-Null }
        catch { Write-Warning 'Temporary verification conversation cleanup was not confirmed; absolute TTL still applies.' }
        finally { $toolCleanup.Dispose() }
    }
    if ($toolHttp) { $toolHttp.Dispose() }
    $toolDeadline.Dispose()
    Remove-Variable toolOwnerToken, toolTokenBytes -ErrorAction SilentlyContinue
}
