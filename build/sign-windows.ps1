# ============================================================
# SDS Studio — Windows code-signing shim (house pattern)
#
# This repo does NOT hold any signing config, secrets, or the signing tool.
# It DELEGATES to the ONE central shared signer used by every KE4CON app (a
# sign.ps1 kept on the owner's computer, outside every repository), which holds the
# single signing configuration and signs ALL of the apps under one publisher identity.
# Where it lives is set per computer with an environment variable (below) — its path,
# the signing account and the certificate profile are deliberately NOT written in this
# public repository (KE4CON Engineering Standard, DISTRIBUTION.md).
#
# Signing is OPTIONAL and CREDENTIAL-GATED. The central signer skips cleanly
# (leaving UNSIGNED output) unless you are logged in with `az login`. So the
# same build pipeline produces signed OR unsigned output with no changes.
#
# Resolution order for the central signer (first that exists wins):
#   1. $env:SIGN_SCRIPT               — full path to the shared sign.ps1
#   2. $env:SIGNING_DIR\sign.ps1      — the folder that holds it
# If neither is set or the file is missing, this shim WARNS and SKIPS (unsigned),
# never failing. One-time setup on a signing computer (PowerShell):
#   [Environment]::SetEnvironmentVariable('SIGN_SCRIPT', '<full path to sign.ps1>', 'User')
#
# USAGE:
#   pwsh build/sign-windows.ps1 "path\to\App.exe" ["path\to\Setup.exe" ...]
# ============================================================
param(
    [Parameter(Mandatory = $true, ValueFromRemainingArguments = $true)]
    [string[]] $Files
)

$ErrorActionPreference = "Stop"

# ── Resolve the central signer ────────────────────────────────────────────────
$signScript = $env:SIGN_SCRIPT
if (-not $signScript -and $env:SIGNING_DIR) {
    $signScript = Join-Path $env:SIGNING_DIR "sign.ps1"
}
if (-not $signScript -or -not (Test-Path $signScript)) {
    Write-Warning "Central signer not found ('$signScript') - SKIPPING signing. Output will be UNSIGNED."
    Write-Warning "Set `$env:SIGN_SCRIPT or `$env:SIGNING_DIR to point at the shared sign.ps1 to enable signing."
    exit 0
}

# Delegate. The central signer itself gates on `az login` and skips cleanly if
# not logged in, so we simply forward the files to it.
Write-Host "Delegating to central signer: $signScript" -ForegroundColor Cyan
& $signScript @Files
exit $LASTEXITCODE
