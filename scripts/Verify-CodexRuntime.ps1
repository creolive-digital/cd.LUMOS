<#
.SYNOPSIS
Owner-only Codex runtime preflight and optional observation of one separately approved synthetic review.
.DESCRIPTION
Preflight makes authenticated loopback metadata requests only; no generation.
Live mode additionally requires -AllowCodexUsage and an existing separately Owner-approved task ID.
This script never proposes, approves, replays or cancels a task. Actual execution
is disabled while production isolation is unverified, regardless of flags.
Codex account usage/possible charges apply to separately approved reviews.
.EXAMPLE
./scripts/Verify-CodexRuntime.ps1 -Preflight -TargetDeviceId pc-one -WorkspaceId lumos-synthetic
.EXAMPLE
./scripts/Verify-CodexRuntime.ps1 -Live -AllowCodexUsage -ApprovedTaskId <owner-approved-uuid> -TargetDeviceId pc-one -WorkspaceId lumos-synthetic
#>
[CmdletBinding(DefaultParameterSetName = 'Preflight')]
param(
    [Parameter(ParameterSetName = 'Preflight')] [switch] $Preflight,
    [Parameter(Mandatory, ParameterSetName = 'Live')] [switch] $Live,
    [Parameter(ParameterSetName = 'Live')] [switch] $AllowCodexUsage,
    [Parameter(ParameterSetName = 'Live')] [guid] $ApprovedTaskId = [guid]::Empty,
    [string] $BaseUrl = 'http://127.0.0.1:5140',
    [string] $TargetDeviceId = 'pc-one',
    [string] $WorkspaceId = 'lumos-synthetic'
)

$ErrorActionPreference = 'Stop'
if ($Live -and !$AllowCodexUsage) { throw 'No live verification performed. Explicit owner account-usage/possible-charge acknowledgment requires -AllowCodexUsage.' }
if ($Live -and $ApprovedTaskId -eq [guid]::Empty) { throw 'No live verification performed. A separately owner-approved task ID is required.' }

function Get-LumosCodexJson {
    param([string] $Path)
    $codexResponse = $codexHttp.GetAsync($Path, $codexDeadline.Token).GetAwaiter().GetResult()
    try {
        if (!$codexResponse.IsSuccessStatusCode) { throw 'Local Codex operation unavailable.' }
        $codexResponse.Content.ReadAsStringAsync($codexDeadline.Token).GetAwaiter().GetResult() | ConvertFrom-Json
    } finally { $codexResponse.Dispose() }
}

$codexHttp = $null
$codexDeadline = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($(if ($Live) { 400 } else { 40 })))
try {
    $codexUri = $null
    if (![Uri]::TryCreate($BaseUrl, [UriKind]::Absolute, [ref] $codexUri) -or
        $codexUri.Scheme -ne 'http' -or $codexUri.Host -ne '127.0.0.1' -or $codexUri.AbsolutePath -ne '/' -or
        $codexUri.UserInfo -or $codexUri.Query -or $codexUri.Fragment -or
        $TargetDeviceId -cnotmatch '^[A-Za-z0-9._-]{1,64}$' -or $WorkspaceId -cnotmatch '^[A-Za-z0-9._-]{1,64}$') {
        throw 'Only validated identifiers and the IPv4 loopback HTTP root are permitted.'
    }
    $codexOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'Process')
    if ([string]::IsNullOrEmpty($codexOwnerToken) -and $IsWindows) {
        $codexOwnerToken = [Environment]::GetEnvironmentVariable('LUMOS_OWNER_TOKEN', 'User')
    }
    $codexTokenBytes = [Convert]::FromBase64String($codexOwnerToken)
    if ($codexTokenBytes.Length -ne 32 -or [Convert]::ToBase64String($codexTokenBytes) -cne $codexOwnerToken) { throw 'Invalid local Owner credential.' }
    $codexHandler = [System.Net.Http.HttpClientHandler]::new()
    $codexHandler.AllowAutoRedirect = $false
    $codexHandler.UseCookies = $false
    $codexHttp = [System.Net.Http.HttpClient]::new($codexHandler)
    $codexHttp.BaseAddress = $codexUri
    $codexHttp.Timeout = [TimeSpan]::FromSeconds(10)
    $codexHttp.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $codexOwnerToken)
    $codexAgents = @(Get-LumosCodexJson -Path '/api/agents')
    if (@($codexAgents | Where-Object DeviceId -ceq $TargetDeviceId).Count -ne 1) { throw 'Authenticated target Agent is not connected.' }
    $codexAvailabilityResponse = Get-LumosCodexJson -Path "/api/codex/$TargetDeviceId/availability"
    $codexWorkspaceResponse = Get-LumosCodexJson -Path "/api/codex/$TargetDeviceId/workspaces"
    $codexApprovedWorkspace = @($codexWorkspaceResponse.workspaces | Where-Object { $_.id -ceq $WorkspaceId -and $_.synthetic -eq $true })
    $codexAvailability = $codexAvailabilityResponse.availability
    $codexVersion = if ($codexAvailability.version -cmatch '^\d{1,6}\.\d{1,6}\.\d{1,6}$') { [string]$codexAvailability.version } else { 'unknown' }
    $codexSafeCodes = @('None','NotConfigured','Unavailable','UnsupportedVersion','InvalidExecutable','IsolationUnverified','ConfigurationUnreviewed','InvalidWorkspace','AgentOffline','TerminationUncertain')
    $codexCode = if ($codexAvailability.code -cin $codexSafeCodes) { [string]$codexAvailability.code } else { 'Unavailable' }
    $codexInstalled = $codexAvailability.installed -eq $true
    $codexNonInteractive = $codexAvailability.nonInteractiveSupported -eq $true
    $codexReadOnly = $codexAvailability.readOnlySupported -eq $true
    $codexLiveAllowed = $codexAvailability.liveExecutionEnabled -eq $true
    $codexSynthetic = $codexApprovedWorkspace.Count -eq 1
    Write-Output "CODEX PREFLIGHT: deviceId=$TargetDeviceId workspaceId=$WorkspaceId installed=$codexInstalled version=$codexVersion nonInteractive=$codexNonInteractive readOnlyFlag=$codexReadOnly liveEnabled=$codexLiveAllowed blocker=$codexCode synthetic=$codexSynthetic"
    if (!$codexInstalled -or !$codexNonInteractive -or !$codexReadOnly -or !$codexSynthetic) { throw 'Installation/configuration/approved synthetic fixture preflight incomplete.' }
    if (!$Live) {
        Write-Output "CODEX PREFLIGHT VERIFIED: generationRequests=0 liveEnabled=$codexLiveAllowed"
        return
    }
    if (!$codexLiveAllowed) { throw 'Live execution disabled: effective confidentiality/policy/containment not verified.' }
    $codexWatch = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $codexDeadline.Token.ThrowIfCancellationRequested()
        $codexTaskResponse = Get-LumosCodexJson -Path "/api/codex/tasks/$ApprovedTaskId"
        $codexTask = $codexTaskResponse.task
        $codexApproval = [guid]::Empty
        if ($codexTask.proposal.taskId -ne $ApprovedTaskId -or $codexTask.proposal.request.targetDeviceId -cne $TargetDeviceId -or
            $codexTask.proposal.request.workspaceId -cne $WorkspaceId -or $codexTask.proposal.request.kind -cne 'ReadOnlyReview' -or
            ![guid]::TryParse($codexTask.approvalId, [ref] $codexApproval) -or $codexApproval -eq [guid]::Empty -or
            $codexTask.state -cin @('Proposed','AwaitingApproval','Rejected')) { throw 'Exact separately approved task binding was not verified.' }
        if ($codexTask.state -ceq 'Succeeded') {
            $codexResultResponse = Get-LumosCodexJson -Path "/api/codex/tasks/$ApprovedTaskId/result"
            $codexResult = $codexResultResponse.result
            if ($codexResultResponse.taskId -ne $ApprovedTaskId -or $codexResultResponse.state -cne 'Succeeded' -or
                $codexResultResponse.code -cne 'None' -or $null -eq $codexResult -or $codexResult.exitCode -ne 0 -or
                $codexResult.findingCount -lt 0 -or $codexResult.findingCount -gt 1000 -or
                $codexResult.eventCount -lt 1 -or $codexResult.eventCount -gt 128) { throw 'Actual typed process result not verified.' }
            Write-Output "CODEX LIVE VERIFIED: taskId=$ApprovedTaskId approvalId=$codexApproval deviceId=$TargetDeviceId workspaceId=$WorkspaceId state=Succeeded exitCode=0 findingCount=$([int]$codexResult.findingCount) elapsedMs=$($codexWatch.ElapsedMilliseconds) tasksObserved=1 tasksSubmittedByScript=0"
            break
        }
        if ($codexTask.state -cnotin @('Approved','Queued','Running')) { throw 'Task is failed, cancelled, timed out or uncertain; no success claimed.' }
        [System.Threading.Tasks.Task]::Delay(200, $codexDeadline.Token).GetAwaiter().GetResult() | Out-Null
    }
} catch {
    throw 'Codex verification incomplete. Review sanitized preflight/task status and documented isolation blockers. No task was proposed, approved, replayed or cancelled by this script; raw diagnostics are suppressed.'
} finally {
    if ($codexHttp) { $codexHttp.Dispose() }
    $codexDeadline.Dispose()
    Remove-Variable codexOwnerToken, codexTokenBytes -ErrorAction SilentlyContinue
}
