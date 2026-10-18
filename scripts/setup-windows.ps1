# ============================================================
# SDS Studio — one-command setup for Windows 10/11
#
# Open PowerShell (Start menu > type "PowerShell" > Windows PowerShell) and paste:
#
#   irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex
#
# Downloads the latest SDS Studio installer from GitHub, checks it, and runs it. Press Enter at
# every question to accept the default shown in [brackets]. Windows asks "Do you want to allow
# this app to make changes?" once — click Yes.
#
# Options (use this form to pass them):
#   & ([scriptblock]::Create((irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1))) -Yes
#   -Yes            Accept every default without asking (quiet install)
#   -DryRun         Show what would be done; change nothing
#   -Version 1.2.0  Install that release instead of the latest
#
# Works in Windows PowerShell 5.1 (built into Windows) and PowerShell 7.
# ============================================================
param(
    [switch]$Yes,
    [switch]$DryRun,
    [string]$Version = ""
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # makes Invoke-WebRequest much faster in PowerShell 5.1
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Repo = "KE4CON/SdsStudio"
$Api  = "https://api.github.com/repos/$Repo/releases"
$Headers = @{ "User-Agent" = "sdsstudio-setup"; "Accept" = "application/vnd.github+json" }

function Step($t) { Write-Host ""; Write-Host "==> $t" -ForegroundColor Cyan }
function Ok($t)   { Write-Host "  OK: $t" -ForegroundColor Green }
function Note($t) { Write-Host "  NOTE: $t" -ForegroundColor Yellow }
function Fail($t) { Write-Host ""; Write-Host "ERROR: $t" -ForegroundColor Red; throw "SDS Studio setup stopped." }

# Ask a yes/no question; Enter accepts the default.
function Ask-YesNo([string]$Question, [bool]$Default) {
    $hint = if ($Default) { "Y/n" } else { "y/N" }
    if ($Yes) {
        Write-Host "  $Question [$hint] (default: $(if ($Default) { 'Y' } else { 'N' }))"
        return $Default
    }
    while ($true) {
        $a = Read-Host "  $Question [$hint]"
        if ([string]::IsNullOrWhiteSpace($a)) { return $Default }
        switch -Regex ($a.Trim()) {
            '^(y|yes)$' { return $true }
            '^(n|no)$'  { return $false }
            default     { Write-Host "  Please type y or n (or just press Enter for the default)." }
        }
    }
}

Write-Host "SDS Studio setup for Windows - Uniden SDS100 / SDS200 programming and control" -ForegroundColor White
if ($DryRun) { Note "Dry run: nothing will be changed." }

# ── Check this PC ─────────────────────────────────────────────────────────────
Step "Checking this PC"
if (-not [Environment]::Is64BitOperatingSystem) {
    Fail "SDS Studio needs 64-bit Windows 10 or 11. This PC runs 32-bit Windows."
}
$osArch = $env:PROCESSOR_ARCHITECTURE
if ($env:PROCESSOR_ARCHITEW6432) { $osArch = $env:PROCESSOR_ARCHITEW6432 }
if ($osArch -eq "ARM64") {
    Note "This is a Windows on ARM PC. SDS Studio is built for x64 and runs through Windows' built-in x64 emulation."
}
Ok "64-bit Windows ($osArch)"

# ── Find the release ──────────────────────────────────────────────────────────
Step "Finding the latest SDS Studio"
$Version = $Version -replace '^v', ''
$relUrl = if ($Version) { "$Api/tags/v$Version" } else { "$Api/latest" }
try {
    $rel = Invoke-RestMethod -Uri $relUrl -Headers $Headers -TimeoutSec 30
} catch {
    Fail "Could not reach GitHub ($relUrl). Check the internet connection, or download the installer by hand from https://github.com/$Repo/releases"
}
$asset = $rel.assets | Where-Object { $_.name -match 'windows-x64-Setup\.exe$' } | Select-Object -First 1
if (-not $asset) { Fail "Release $($rel.tag_name) has no Windows installer. See https://github.com/$Repo/releases" }
Ok "SDS Studio $($rel.tag_name) ($($asset.name))"

if (-not (Ask-YesNo "Download and install SDS Studio $($rel.tag_name)?" $true)) {
    Write-Host "  Nothing changed."
    return
}

# ── Download + check ──────────────────────────────────────────────────────────
Step "Downloading"
$dir = Join-Path $env:TEMP ("SdsStudioSetup-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
$file = Join-Path $dir $asset.name
if ($DryRun) {
    Write-Host "  [dry-run] download $($asset.browser_download_url) to $file"
} else {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $file -Headers $Headers -UseBasicParsing
    Ok "Downloaded $([math]::Round((Get-Item $file).Length / 1MB)) MB"

    $sums = $rel.assets | Where-Object { $_.name -eq 'SHA256SUMS.txt' } | Select-Object -First 1
    if ($sums) {
        $text = (Invoke-WebRequest -Uri $sums.browser_download_url -Headers $Headers -UseBasicParsing).Content
        if ($text -is [byte[]]) { $text = [Text.Encoding]::UTF8.GetString($text) }
        $line = ($text -split "`n") | Where-Object { $_ -match ("\s\*?" + [regex]::Escape($asset.name) + "\s*$") } | Select-Object -First 1
        if ($line) {
            $expected = ($line -split '\s+')[0].ToLowerInvariant()
            $actual = (Get-FileHash -Algorithm SHA256 -Path $file).Hash.ToLowerInvariant()
            if ($expected -ne $actual) { Fail "The download is damaged (checksum mismatch). Run this setup again." }
            Ok "Download checked (SHA-256)"
        }
    } else {
        Note "No checksum list in this release - skipping the download check."
    }
}

# ── Install ───────────────────────────────────────────────────────────────────
Step "Installing"
$quiet = Ask-YesNo "Install with the recommended settings, without the installer screens?" $true
$installerArgs = if ($quiet) { @("/S") } else { @() }
Write-Host "  Windows will ask 'Do you want to allow this app to make changes to your device?' - click Yes."
if ($DryRun) {
    Write-Host "  [dry-run] run $file $($installerArgs -join ' ')"
} else {
    try {
        $p = if ($installerArgs.Count -gt 0) {
            Start-Process -FilePath $file -ArgumentList $installerArgs -Wait -PassThru
        } else {
            Start-Process -FilePath $file -Wait -PassThru
        }
    } catch {
        Fail "The installer did not start ($($_.Exception.Message)). If you clicked No on the Windows question, run this setup again and click Yes."
    }
    if ($p.ExitCode -ne 0) {
        Fail "The installer stopped (code $($p.ExitCode)). If you clicked No on the Windows question, run this setup again and click Yes."
    }
    Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue
}
$installDir = Join-Path $env:ProgramFiles "SDS Studio"
Ok "SDS Studio is installed in $installDir"
Write-Host "  The command-line tool is $installDir\sds.exe"

if ($quiet -and (Ask-YesNo "Open SDS Studio now?" $true)) {
    $exe = Join-Path $installDir "SdsStudio.exe"
    if ($DryRun) { Write-Host "  [dry-run] start $exe" } else { Start-Process -FilePath $exe }
}

Step "All done"
Write-Host "  Start SDS Studio from the Start menu or the desktop shortcut."
Write-Host "  If Windows shows 'Windows protected your PC', click 'More info' and then 'Run anyway' (one time only)."
Write-Host "  Installation Guide and help: https://github.com/$Repo"
