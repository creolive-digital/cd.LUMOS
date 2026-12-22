#Requires -Version 7.0
<#
.SYNOPSIS
    Interactive PBKDF2-SHA256 password setup for Lumos browser authentication.
.DESCRIPTION
    Prompts the owner for a password, hashes it using PBKDF2-SHA256 (310,000 iterations,
    32-byte output, 16-byte random salt) and writes config/browser-auth.json.
    The plaintext password is never written to disk or logged.
    Re-running replaces any existing credential.
.NOTES
    Security requirements enforced by this script:
      - Minimum 12 characters, must include uppercase, lowercase, digit and special character.
      - Confirmation prompt prevents accidental typos.
      - File is written with restricted permissions (owner read/write only on Windows).
      - No default password is ever created automatically.
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$configDir = Join-Path $repoRoot 'config'
$outputFile = Join-Path $configDir 'browser-auth.json'

Write-Host ''
Write-Host 'LUMOS Browser Authentication Setup' -ForegroundColor Cyan
Write-Host '===================================' -ForegroundColor Cyan
Write-Host ''
Write-Host 'This script hashes your owner password and writes config/browser-auth.json.'
Write-Host 'The plaintext password is never stored.' -ForegroundColor Yellow
Write-Host ''

# --- validation helper ---------------------------------------------------------
function Test-PasswordStrength {
    param([System.Security.SecureString]$Secure)
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($Secure)
    try {
        $plain = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
        if ($plain.Length -lt 12) { return 'Password must be at least 12 characters.' }
        if ($plain.Length -gt 128) { return 'Password must be at most 128 characters.' }
        if ($plain -notmatch '[A-Z]') { return 'Password must include at least one uppercase letter.' }
        if ($plain -notmatch '[a-z]') { return 'Password must include at least one lowercase letter.' }
        if ($plain -notmatch '\d') { return 'Password must include at least one digit.' }
        if ($plain -notmatch '[^A-Za-z0-9]') { return 'Password must include at least one special character.' }
        return $null
    } finally {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

function Get-SecureHash {
    param([System.Security.SecureString]$Secure)
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($Secure)
    try {
        $plain = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
        # PBKDF2-SHA256: 310,000 iterations, 16-byte salt, 32-byte output — matches BrowserCredentials.cs
        $saltBytes = [byte[]]::new(16)
        [System.Security.Cryptography.RandomNumberGenerator]::Fill($saltBytes)
        $plainBytes = [System.Text.Encoding]::UTF8.GetBytes($plain)
        $hashBytes = [System.Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2(
            $plainBytes, $saltBytes, 310000,
            [System.Security.Cryptography.HashAlgorithmName]::SHA256, 32)
        return @{
            SaltBase64 = [Convert]::ToBase64String($saltBytes)
            HashBase64 = [Convert]::ToBase64String($hashBytes)
        }
    } finally {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    }
}

function SecureStringsMatch {
    param([System.Security.SecureString]$A, [System.Security.SecureString]$B)
    $bstrA = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($A)
    $bstrB = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($B)
    try {
        return [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstrA) -ceq `
               [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstrB)
    } finally {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstrA)
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstrB)
    }
}

# --- existing credential warning -----------------------------------------------
if (Test-Path $outputFile) {
    Write-Host 'WARNING: config/browser-auth.json already exists.' -ForegroundColor Yellow
    $overwrite = Read-Host 'Overwrite? (yes/no)'
    if ($overwrite -ne 'yes') {
        Write-Host 'Aborted — existing credential unchanged.' -ForegroundColor Gray
        exit 0
    }
}

# --- password prompt loop -------------------------------------------------------
$attempts = 0
while ($true) {
    if ($attempts -ge 5) {
        Write-Host 'Too many invalid attempts. Exiting.' -ForegroundColor Red
        exit 1
    }
    $attempts++

    $pwd1 = Read-Host -Prompt 'Enter owner password' -AsSecureString
    $validationError = Test-PasswordStrength $pwd1
    if ($validationError) {
        Write-Host "  $validationError" -ForegroundColor Red
        $pwd1.Dispose()
        continue
    }

    $pwd2 = Read-Host -Prompt 'Confirm owner password' -AsSecureString
    if (-not (SecureStringsMatch $pwd1 $pwd2)) {
        Write-Host '  Passwords do not match. Try again.' -ForegroundColor Red
        $pwd1.Dispose()
        $pwd2.Dispose()
        continue
    }
    $pwd2.Dispose()
    break
}

# --- hash and write -------------------------------------------------------------
Write-Host ''
Write-Host 'Hashing password (PBKDF2-SHA256, 310,000 iterations)...' -ForegroundColor Gray
$hash = Get-SecureHash $pwd1
$pwd1.Dispose()

if (-not (Test-Path $configDir)) {
    New-Item -ItemType Directory -Path $configDir | Out-Null
}

$json = [PSCustomObject]@{
    version    = 1
    saltBase64 = $hash.SaltBase64
    hashBase64 = $hash.HashBase64
} | ConvertTo-Json -Compress

Set-Content -Path $outputFile -Value $json -Encoding UTF8 -NoNewline

# Restrict file permissions to current user only (Windows).
# FAIL SAFE: if permissions cannot be applied, remove the file to prevent insecure storage.
try {
    $acl = Get-Acl $outputFile
    $acl.SetAccessRuleProtection($true, $false)
    $rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
        [System.Security.Principal.WindowsIdentity]::GetCurrent().Name,
        'FullControl', 'Allow')
    $acl.AddAccessRule($rule)
    Set-Acl -Path $outputFile -AclObject $acl
} catch {
    Remove-Item -Path $outputFile -Force -ErrorAction SilentlyContinue
    Write-Host ''
    Write-Host "  ERROR: Could not restrict file permissions: $_" -ForegroundColor Red
    Write-Host '  The credential file was removed to prevent insecure storage.' -ForegroundColor Red
    Write-Host '  Ensure you have full control over the config/ directory and try again.' -ForegroundColor Yellow
    exit 1
}

Write-Host ''
Write-Host 'Browser credential written to config/browser-auth.json' -ForegroundColor Green
Write-Host ''
Write-Host 'Next steps:' -ForegroundColor Cyan
Write-Host '  1. Confirm config/browser-auth.json is in .gitignore (do NOT add all of config/).'
Write-Host '  2. Publish the Mobile PWA and note the wwwroot output path:'
Write-Host '       dotnet publish src\Lumos.Mobile\Lumos.Mobile.csproj -c Release -o artifacts\task0302\mobile-publish'
Write-Host '  3. Set environment variables and start Cloud (use the PUBLISHED wwwroot, not the source tree):'
Write-Host '       $env:LUMOS_BROWSER_PORT = "5141"'
Write-Host '       $env:LUMOS_MOBILE_WWW_ROOT = "artifacts\task0302\mobile-publish\wwwroot"'
Write-Host '       dotnet run --project src\Lumos.Cloud'
Write-Host '  4. Open https://localhost:5141 in a browser to verify the WASM app loads.'
Write-Host '  5. Run the verification script: scripts\Verify-MobileConversation.ps1'
Write-Host ''
