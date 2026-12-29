# New-LumosShortcut.ps1 — Create a branded LUMOS desktop shortcut.
#
# Run once from the repository root:
#   pwsh scripts/New-LumosShortcut.ps1
#
# The shortcut opens a minimized PowerShell window, starts the SSH tunnel + Agent,
# and launches the browser. The window stays open to keep the tunnel alive;
# close it or run Stop-LUMOS.ps1 to end the session.

param(
    [string]$ShortcutName = "LUMOS",
    [switch]$Desktop,       # place on Desktop (default)
    [switch]$Taskbar        # also try to pin to taskbar (requires user interaction)
)

$ErrorActionPreference = "Stop"

$repoRoot  = Split-Path -Parent $PSScriptRoot
$startScript = Join-Path $repoRoot "scripts\Start-LUMOS.ps1"

if (-not (Test-Path $startScript)) {
    Write-Error "Start-LUMOS.ps1 not found at: $startScript"
    exit 1
}

# Prefer the LUMOS logo PNG as the icon source (convert via .ico if needed).
# Fall back to PowerShell's own icon if none is available.
$logoPng = Join-Path $repoRoot "LUMOS-logo.png"
$icoDir  = Join-Path $repoRoot "artifacts\acceptance"
$icoPath = Join-Path $icoDir "LUMOS.ico"
$iconToUse = $null

if (Test-Path $logoPng) {
    # Try to convert PNG→ICO using System.Drawing (available in .NET 6+ on Windows).
    try {
        New-Item -ItemType Directory -Force $icoDir | Out-Null
        Add-Type -AssemblyName System.Drawing
        $bmp = [System.Drawing.Bitmap]::new($logoPng)
        # Resize to 32×32 for the icon.
        $icon32 = [System.Drawing.Bitmap]::new(32, 32)
        $g = [System.Drawing.Graphics]::FromImage($icon32)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.DrawImage($bmp, 0, 0, 32, 32)
        $g.Dispose()
        $bmp.Dispose()

        # Write ICO: 1-image ICO file header + BITMAPINFOHEADER + pixel data.
        $ms = [System.IO.MemoryStream]::new()
        $icon32.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngBytes = $ms.ToArray()
        $ms.Dispose()
        $icon32.Dispose()

        $fs = [System.IO.FileStream]::new($icoPath, [System.IO.FileMode]::Create)
        $bw = [System.IO.BinaryWriter]::new($fs)
        # ICO header
        $bw.Write([uint16]0)    # reserved
        $bw.Write([uint16]1)    # ICO type
        $bw.Write([uint16]1)    # 1 image
        # Directory entry
        $bw.Write([byte]32)     # width
        $bw.Write([byte]32)     # height
        $bw.Write([byte]0)      # palette
        $bw.Write([byte]0)      # reserved
        $bw.Write([uint16]1)    # color planes
        $bw.Write([uint16]32)   # bits per pixel
        $bw.Write([uint32]$pngBytes.Length)  # size
        $bw.Write([uint32]22)   # offset (6 header + 16 dir entry)
        $bw.Write($pngBytes)
        $bw.Dispose()
        $fs.Dispose()
        $iconToUse = $icoPath
        Write-Host "Icon generated: $icoPath"
    } catch {
        Write-Host "PNG-to-ICO conversion failed ($($_.Exception.Message)); using PowerShell icon."
    }
}

if (-not $iconToUse) {
    $iconToUse = (Get-Command pwsh.exe).Source
}

# ---- Create the .lnk shortcut ----
$desktopPath = [Environment]::GetFolderPath('Desktop')
$lnkPath     = Join-Path $desktopPath "$ShortcutName.lnk"

$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($lnkPath)
$shortcut.TargetPath       = (Get-Command pwsh.exe).Source
$shortcut.Arguments        = "-NoProfile -NonInteractive -WindowStyle Minimized -File `"$startScript`""
$shortcut.WorkingDirectory = $repoRoot
$shortcut.Description      = "Start LUMOS personal assistant (SSH tunnel + Agent + browser)"
$shortcut.IconLocation     = "$iconToUse,0"
$shortcut.WindowStyle      = 7   # 7 = minimized
$shortcut.Save()

Write-Host ""
Write-Host "Desktop shortcut created: $lnkPath"
Write-Host "Double-click it to start LUMOS."
Write-Host ""
Write-Host "To remove: Remove-Item `"$lnkPath`""
