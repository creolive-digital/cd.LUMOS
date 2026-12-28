<#
.SYNOPSIS
    Downloads the Three.js r167+ ES module browser build and GLTFLoader for local hosting.

.DESCRIPTION
    Three.js is NOT included in the repository.
    Run this script once to place the real files in wwwroot/js/ so the avatar WebGL renderer works.
    Without these files the avatar falls back to static portrait PNG (no empty canvas shown).

    Files installed:
        src/Lumos.Mobile/wwwroot/js/three.module.min.js
        src/Lumos.Mobile/wwwroot/js/three-gltf-loader.module.js

    License: Three.js is MIT-licensed.
        https://github.com/mrdoob/three.js/blob/dev/LICENSE

    After installing, restart the Mobile dev server for the new files to be served.
    The importmap in index.html already maps "three" → /js/three.module.min.js.

.NOTES
    Requires internet access. Only run when you understand and accept the Three.js MIT license.
    After running, verify file hashes match the expected values for r167+.
#>
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$WwwRoot = Join-Path $PSScriptRoot '..\src\Lumos.Mobile\wwwroot\js'
$WwwRoot = (Resolve-Path $WwwRoot).Path

# Three.js r167 ES module browser build (minified).
# Update this URL when upgrading to a newer release.
$ThreeJsVersion = 'r167'
$ThreeModuleUrl = "https://unpkg.com/three@0.167.1/build/three.module.min.js"
$GltfLoaderUrl  = "https://unpkg.com/three@0.167.1/examples/jsm/loaders/GLTFLoader.js"

$ThreeDest  = Join-Path $WwwRoot 'three.module.min.js'
$GltfDest   = Join-Path $WwwRoot 'three-gltf-loader.module.js'

Write-Host "Installing Three.js $ThreeJsVersion to: $WwwRoot"
Write-Host ""
Write-Host "Three.js is MIT-licensed: https://github.com/mrdoob/three.js/blob/dev/LICENSE"
Write-Host ""

$confirm = Read-Host "Proceed with download? (y/N)"
if ($confirm -ne 'y') { Write-Host "Cancelled."; exit 0 }

Write-Host "Downloading three.module.min.js..."
Invoke-WebRequest -Uri $ThreeModuleUrl -OutFile $ThreeDest -UseBasicParsing

Write-Host "Downloading GLTFLoader..."
# GLTFLoader imports from 'three' — replace the bare specifier with the local path
# so the module resolves correctly from wwwroot/js/ without the importmap (direct import).
$gltfContent = (Invoke-WebRequest -Uri $GltfLoaderUrl -UseBasicParsing).Content
$gltfContent = $gltfContent -replace "from 'three'", "from './three.module.min.js'"
Set-Content -Path $GltfDest -Value $gltfContent -Encoding UTF8 -NoNewline

Write-Host ""
Write-Host "Done. Files written:"
Write-Host "  $ThreeDest"
Write-Host "  $GltfDest"
Write-Host ""
Write-Host "Restart the Mobile dev server to serve the new files."
Write-Host "Owner: verify SHA256 hashes against the Three.js release page before shipping."
