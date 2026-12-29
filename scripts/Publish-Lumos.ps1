#Requires -Version 7
<#
.SYNOPSIS
    Publishes the LUMOS Cloud binary as a versioned release artifact.
.DESCRIPTION
    Runs dotnet publish for Lumos.Cloud (self-contained, linux-x64, Release)
    and produces a tar.gz artifact suitable for deploy.sh.
    Does NOT deploy to any server or push to git.
.PARAMETER Version
    Semantic version string, e.g. "6.0.0".
.PARAMETER ArtifactsPath
    Local directory to place the publish output and tar.gz. Defaults to artifacts/publish/<version>.
.PARAMETER DryRun
    Print commands without executing them.
.EXAMPLE
    .\scripts\Publish-Lumos.ps1 -Version 6.0.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+')]
    [string]$Version,

    [string]$ArtifactsPath,

    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src/Lumos.Cloud/Lumos.Cloud.csproj'

if (-not $ArtifactsPath) {
    $ArtifactsPath = Join-Path $repo "artifacts/publish/$Version"
}

$publishDir = Join-Path $ArtifactsPath 'dist'
$tarName    = "lumos-cloud-$Version-linux-x64.tar.gz"
$tarPath    = Join-Path $ArtifactsPath $tarName

function Invoke-Step {
    param([string]$Label, [scriptblock]$Block)
    Write-Host "[...] $Label"
    if (-not $DryRun) {
        & $Block
        if ($LASTEXITCODE -ne 0) { throw "Step '$Label' failed (exit $LASTEXITCODE)." }
    } else {
        Write-Host "    [DRY-RUN] skipped"
    }
    Write-Host "[ OK] $Label"
}

Write-Host "LUMOS Publish — version=$Version — $(Get-Date -Format u)"
if ($DryRun) { Write-Host "(DRY RUN)" }

# Confirm solution builds before publishing
Invoke-Step "restore" {
    dotnet restore "$repo/Lumos.slnx"
}

Invoke-Step "build (verify)" {
    dotnet build "$repo/Lumos.slnx" --no-restore -c Release
}

Invoke-Step "publish Lumos.Cloud (self-contained linux-x64)" {
    New-Item -ItemType Directory -Force -Path $publishDir | Out-Null
    dotnet publish $project `
        -c Release `
        --no-restore `
        -r linux-x64 `
        --self-contained true `
        -p:Version=$Version `
        -o $publishDir
}

Invoke-Step "create tar.gz artifact" {
    New-Item -ItemType Directory -Force -Path $ArtifactsPath | Out-Null
    # Use tar (available on Windows 10+ and all Linux hosts)
    Push-Location $publishDir
    tar -czf $tarPath .
    Pop-Location
}

Write-Host ""
Write-Host "Artifact: $tarPath"
Write-Host "Copy to VPS with: scp '$tarPath' user@vps:/tmp/"
Write-Host "Then run: bash deploy/ubuntu/deploy.sh --version $Version --artifact /tmp/$tarName"
Write-Host ""
Write-Host "Done."
