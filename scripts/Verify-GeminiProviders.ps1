<#
.SYNOPSIS
Owner-only live Gemini smoke test. May incur API charges.
.DESCRIPTION
Requires explicit -AllowApiCharges. Nonsecret arguments only. One independent generation
attempt per configured provider, at most128 output tokens, no retries/failover, safe metadata only.
Never run automatically in CI/tests. Does not change any environment credential.
.EXAMPLE
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges
.EXAMPLE
./scripts/Verify-GeminiProviders.ps1 -AllowApiCharges -Model gemini-3.5-flash-lite
#>
[CmdletBinding()]
param(
    [switch] $AllowApiCharges,
    [string] $ConfigurationPath = (Join-Path $PSScriptRoot '../config/gemini.providers.json'),
    [string] $Model
)

$ErrorActionPreference = 'Stop'
if (!$AllowApiCharges) {
    throw 'No live requests made. Owner execution and awareness of possible API charges require -AllowApiCharges.'
}
$repository = Split-Path -Parent $PSScriptRoot
$verifier = Join-Path $repository 'tools/Lumos.GeminiVerify/bin/Debug/net10.0/Lumos.GeminiVerify.dll'
if (!(Test-Path -LiteralPath $verifier)) { throw 'Build the Debug solution before owner verification.' }
$arguments = @($verifier, '--allow-api-charges', $ConfigurationPath)
if ($Model) { $arguments += $Model }
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw 'One or more provider checks did not succeed. Review sanitized statuses; do not print credentials.' }
