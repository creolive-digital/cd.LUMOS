<#
.SYNOPSIS
Runs built Cloud/Agent processes with ephemeral credentials and verifies a real correlated ping.
.DESCRIPTION
Development-only test. No secrets are printed, persisted or passed in arguments.
Uses bounded polling and cleans up only its own child processes. Optional Postman run sends no credentials.
#>
[CmdletBinding()]
param([switch] $RunPostman, [string] $ArtifactsPath)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$cloudDll = Join-Path $repository 'src/Lumos.Cloud/bin/Debug/net10.0/Lumos.Cloud.dll'
$agentDll = Join-Path $repository 'src/Lumos.Agent/bin/Debug/net10.0/Lumos.Agent.dll'
if ($ArtifactsPath) {
    $artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repository $ArtifactsPath))
    $workspacePrefix = [System.IO.Path]::GetFullPath($repository).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    if (!$artifactRoot.StartsWith($workspacePrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'ArtifactsPath must stay inside this repository.' }
    $cloudDll = Join-Path $artifactRoot 'bin/Lumos.Cloud/debug/Lumos.Cloud.dll'
    $agentDll = Join-Path $artifactRoot 'bin/Lumos.Agent/debug/Lumos.Agent.dll'
}
if (!(Test-Path -LiteralPath $cloudDll) -or !(Test-Path -LiteralPath $agentDll)) { throw 'Build Debug before verification.' }
$ownerToken = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$deviceToken = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = ([System.Net.IPEndPoint] $listener.LocalEndpoint).Port
$listener.Stop()
$address = "http://127.0.0.1:$port"
$children = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$captures = [System.Collections.Generic.List[System.Threading.Tasks.Task[string]]]::new()
$deadline = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(60))
$http = [System.Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromSeconds(3)
$http.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $ownerToken)
try {
    foreach ($dll in @($cloudDll, $agentDll)) {
        $startInfo = [System.Diagnostics.ProcessStartInfo]::new('dotnet')
        $startInfo.ArgumentList.Add($dll)
        $startInfo.WorkingDirectory = $repository
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        foreach ($key in @('LUMOS_OWNER_TOKEN', 'LUMOS_DEVICE_TOKENS', 'LUMOS_DEVICE_ID', 'LUMOS_DEVICE_TOKEN', 'LUMOS_CLOUD_URL', 'LUMOS_PORT')) {
            $startInfo.Environment.Remove($key) | Out-Null
        }
        if ($dll -eq $cloudDll) {
            $startInfo.Environment['LUMOS_OWNER_TOKEN'] = $ownerToken
            $startInfo.Environment['LUMOS_DEVICE_TOKENS'] = (@{ 'pc-one' = $deviceToken } | ConvertTo-Json -Compress)
            $startInfo.Environment['LUMOS_PORT'] = [string] $port
        } else {
            $startInfo.Environment['LUMOS_DEVICE_ID'] = 'pc-one'
            $startInfo.Environment['LUMOS_DEVICE_TOKEN'] = $deviceToken
            $startInfo.Environment['LUMOS_CLOUD_URL'] = $address
        }
        $child = [System.Diagnostics.Process]::Start($startInfo)
        $children.Add($child)
        $captures.Add($child.StandardOutput.ReadToEndAsync())
        $captures.Add($child.StandardError.ReadToEndAsync())
    }
    $connected = $false
    while (!$connected) {
        $deadline.Token.ThrowIfCancellationRequested()
        if ($children | Where-Object HasExited) { throw 'A local child process exited before registration.' }
        try {
            $response = $http.GetAsync("$address/api/agents", $deadline.Token).GetAwaiter().GetResult()
            try {
                if ($response.IsSuccessStatusCode) {
                    $agents = $response.Content.ReadAsStringAsync($deadline.Token).GetAwaiter().GetResult() | ConvertFrom-Json
                    $connected = @($agents | Where-Object DeviceId -eq 'pc-one').Count -eq 1
                }
            } finally { $response.Dispose() }
        } catch [System.Net.Http.HttpRequestException] { }
        if (!$connected) { [System.Threading.Tasks.Task]::Delay(50, $deadline.Token).GetAwaiter().GetResult() | Out-Null }
    }
    $taskId = [guid]::NewGuid().ToString()
    $created = [DateTimeOffset]::UtcNow
    $request = @{ taskId = $taskId; protocolVersion = 1; targetDeviceId = 'pc-one'; tool = 'system.ping';
        createdAtUtc = $created.ToString('O'); expiresAtUtc = $created.AddMinutes(1).ToString('O') } | ConvertTo-Json -Compress
    $body = [System.Net.Http.StringContent]::new($request, [System.Text.Encoding]::UTF8, 'application/json')
    try {
        $response = $http.PostAsync("$address/api/tasks", $body, $deadline.Token).GetAwaiter().GetResult()
        try { if ([int] $response.StatusCode -ne 202) { throw 'Ping submission was not accepted.' } }
        finally { $response.Dispose() }
    } finally { $body.Dispose() }
    do {
        $response = $http.GetAsync("$address/api/tasks/$taskId", $deadline.Token).GetAwaiter().GetResult()
        try {
            if (!$response.IsSuccessStatusCode) { throw 'Task retrieval failed.' }
            $snapshot = $response.Content.ReadAsStringAsync($deadline.Token).GetAwaiter().GetResult() | ConvertFrom-Json
        } finally { $response.Dispose() }
        if ($snapshot.status -in @('Failed', 'Expired')) { throw 'Ping did not succeed.' }
        if ($snapshot.status -ne 'Succeeded') { [System.Threading.Tasks.Task]::Delay(10, $deadline.Token).GetAwaiter().GetResult() | Out-Null }
    } while ($snapshot.status -ne 'Succeeded')
    if ($snapshot.result.taskId -ne $taskId -or $snapshot.result.output -ne 'pong') { throw 'Ping correlation or output mismatch.' }
    Write-Output "REAL PROCESS E2E: taskId=$taskId resultTaskId=$($snapshot.result.taskId) status=$($snapshot.status) output=$($snapshot.result.output)"
    $bindings = @(Get-NetTCPConnection -State Listen -OwningProcess $children[0].Id)
    if ($bindings.Count -ne 1 -or $bindings[0].LocalAddress -ne '127.0.0.1' -or $bindings[0].LocalPort -ne $port) {
        throw 'Unexpected Cloud listener.'
    }
    Write-Output 'Verified Cloud listener: IPv4 loopback only.'
    if ($RunPostman) {
        $postmanInfo = [System.Diagnostics.ProcessStartInfo]::new((Get-Command postman).Source)
        foreach ($argument in @('collection', 'run', (Join-Path $repository 'postman/collections/local-security'), '--env-var', "base_url=$address", '--no-report-events')) {
            $postmanInfo.ArgumentList.Add($argument)
        }
        $postmanInfo.UseShellExecute = $false
        $postmanInfo.CreateNoWindow = $true
        $postmanInfo.RedirectStandardOutput = $true
        $postmanInfo.RedirectStandardError = $true
        $postmanProcess = [System.Diagnostics.Process]::Start($postmanInfo)
        try {
            $postmanOutput = $postmanProcess.StandardOutput.ReadToEndAsync()
            $postmanError = $postmanProcess.StandardError.ReadToEndAsync()
            $postmanProcess.WaitForExitAsync($deadline.Token).GetAwaiter().GetResult() | Out-Null
            Write-Output $postmanOutput.GetAwaiter().GetResult()
            if ($postmanProcess.ExitCode -ne 0) { throw 'Postman boundary assertions failed.' }
        } finally {
            if (!$postmanProcess.HasExited) { $postmanProcess.Kill($true) }
            $postmanProcess.Dispose()
        }
    }
} finally {
    foreach ($child in $children) {
        if (!$child.HasExited) { $child.Kill($true) }
        $child.WaitForExit(5000) | Out-Null
        $child.Dispose()
    }
    foreach ($capture in $captures) {
        $log = $capture.GetAwaiter().GetResult()
        if ($log.Contains($ownerToken) -or $log.Contains($deviceToken)) { throw 'Credential appeared in captured process logs.' }
    }
    $http.Dispose()
    $deadline.Dispose()
}
