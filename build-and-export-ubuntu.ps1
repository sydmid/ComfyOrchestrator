<#
.SYNOPSIS
    ComfyOrchestrator - Windows-to-Ubuntu Build & Export Script
    Builds the Angular 21 SPA, cross-publishes ComfyOrchestrator.Api (.NET 10)
    for Linux (linux-x64), writes strict UTF-8 no-BOM LF runtime files, computes
    SHA256SUMS, and packages a versioned .tar.gz archive.

.DESCRIPTION
    Compatible with Windows PowerShell 5.1 and PowerShell 7+.

.EXAMPLE
    .\build-and-export-ubuntu.ps1
    .\build-and-export-ubuntu.ps1 -Version "v1.0.0" -SelfContained
    .\build-and-export-ubuntu.ps1 -UploadToGitea -GiteaUrl "http://192.168.1.21:3000" -GiteaOwner "admin"
#>

[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$Rid = "linux-x64",
    [switch]$SelfContained,
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [Alias("Offline")]
    [switch]$NoRestore,
    [string]$Output = "",
    [switch]$NoTar,
    [switch]$UploadToGitea,
    [string]$GiteaUrl = "",
    [string]$GiteaOwner = "",
    [string]$GiteaToken = "",
    [string]$PackageName = ""
)

$ErrorActionPreference = "Stop"

if ($UploadToGitea -and $NoTar) {
    throw "Cannot specify -UploadToGitea together with -NoTar."
}

if ([string]::IsNullOrWhiteSpace($GiteaUrl))   { $GiteaUrl   = $env:GITEA_URL }
if ([string]::IsNullOrWhiteSpace($GiteaOwner)) { $GiteaOwner = $env:GITEA_OWNER }
if ([string]::IsNullOrWhiteSpace($GiteaToken)) { $GiteaToken = $env:GITEA_TOKEN }
if ([string]::IsNullOrWhiteSpace($PackageName)) {
    if (-not [string]::IsNullOrWhiteSpace($env:PACKAGE_NAME)) {
        $PackageName = $env:PACKAGE_NAME
    } else {
        $PackageName = "comfy-orchestrator-ubuntu"
    }
}

function Write-UnixFile {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Content
    )
    $lfContent = ($Content -replace "`r`n", "`n") -replace "`r", "`n"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $lfContent, $utf8NoBom)
}

function Invoke-CheckedCommand {
    param(
        [Parameter(Mandatory = $true)][string]$Exe,
        [string[]]$Arguments = @()
    )
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code ${LASTEXITCODE}: $Exe $($Arguments -join ' ')"
    }
}

function Get-GitValue {
    param(
        [string]$RepoDir,
        [string[]]$GitArgs,
        [string]$Fallback = "unknown"
    )
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        return $Fallback
    }
    try {
        $out = & git -C $RepoDir @GitArgs 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($out)) {
            return ($out | Select-Object -First 1).ToString().Trim()
        }
    } catch {
        # Ignore git lookup errors
    }
    return $Fallback
}

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ApiCsproj = (Resolve-Path (Join-Path $ScriptDir "src\ComfyOrchestrator.Api\ComfyOrchestrator.Api.csproj")).Path
$FrontendDir = (Resolve-Path (Join-Path $ScriptDir "web")).Path

$GitSha = Get-GitValue -RepoDir $ScriptDir -GitArgs @("rev-parse", "HEAD") -Fallback "unknown"
$ShortSha = Get-GitValue -RepoDir $ScriptDir -GitArgs @("rev-parse", "--short", "HEAD") -Fallback "local"
$BuildUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")

if ([string]::IsNullOrWhiteSpace($Version)) {
    $exactTag = Get-GitValue -RepoDir $ScriptDir -GitArgs @("describe", "--tags", "--exact-match", "--match", "v*", "HEAD") -Fallback ""
    if (-not [string]::IsNullOrWhiteSpace($exactTag)) {
        $Version = $exactTag
    } else {
        $utcStamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss")
        $Version = "${utcStamp}-${ShortSha}"
    }
}

$OutputRoot = if ([string]::IsNullOrWhiteSpace($Output)) {
    Join-Path $ScriptDir "dist-ubuntu-release"
} else {
    $Output
}

$ReleaseName = "comfy-orchestrator-ubuntu-$Version"
$StageDir = Join-Path $OutputRoot $ReleaseName
$AppOutDir = Join-Path $StageDir "app"

if (Test-Path $StageDir) {
    Remove-Item -Path $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $AppOutDir -Force | Out-Null

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " ComfyOrchestrator Windows -> Ubuntu Release Builder" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "  Version:       $Version" -ForegroundColor White
Write-Host "  UTC Timestamp: $BuildUtc" -ForegroundColor DarkGray
Write-Host "  Git SHA:       $GitSha" -ForegroundColor DarkGray
Write-Host "  Target RID:    $Rid (SelfContained=$($SelfContained.IsPresent), Config=$Configuration)" -ForegroundColor DarkGray
Write-Host "============================================================" -ForegroundColor Cyan

# ------------------------------------------------------------------------------
# Step 1: Build Angular 21 Production SPA
# ------------------------------------------------------------------------------
Write-Host ""
Write-Host "Building Angular 21 production bundle..." -ForegroundColor Cyan
if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
    throw "'npm' not found in PATH."
}

Push-Location $FrontendDir
try {
    if (-not (Test-Path "node_modules") -and -not $NoRestore) {
        Write-Host "Installing frontend dependencies (npm ci)..." -ForegroundColor Cyan
        Invoke-CheckedCommand -Exe "npm" -Arguments @("ci")
    }
    Invoke-CheckedCommand -Exe "npm" -Arguments @("run", "build", "--", "--configuration=production")
} finally {
    Pop-Location
}

$builtBrowserDir = Join-Path $FrontendDir "dist\web\browser"
if (-not (Test-Path (Join-Path $builtBrowserDir "index.html"))) {
    $indexHtml = Get-ChildItem -Path (Join-Path $FrontendDir "dist") -Filter "index.html" -Recurse -File | Select-Object -First 1
    if (-not $indexHtml) {
        throw "Could not locate compiled index.html under $FrontendDir\dist"
    }
    $builtBrowserDir = $indexHtml.DirectoryName
}

# ------------------------------------------------------------------------------
# Step 2: Cross-Publish ComfyOrchestrator.Api (.NET 10 -> Linux)
# ------------------------------------------------------------------------------
Write-Host ""
$scFlag = if ($SelfContained) { "true" } else { "false" }
Write-Host "Cross-publishing ComfyOrchestrator.Api ($Rid, SelfContained=$scFlag, Config=$Configuration)..." -ForegroundColor Cyan

# Prevent MSBuild from interpreting an inherited VERSION env var as $(Version)
Remove-Item Env:VERSION -ErrorAction SilentlyContinue
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "'dotnet' CLI not found in PATH."
}

$pubArgs = @(
    "publish", $ApiCsproj,
    "-c", $Configuration,
    "-r", $Rid,
    "--self-contained", $scFlag,
    "-o", $AppOutDir,
    "--nologo",
    "-v", "m"
)
if ($NoRestore) { $pubArgs += "--no-restore" }
Invoke-CheckedCommand -Exe "dotnet" -Arguments $pubArgs

# Never ship local Development appsettings inside Production Ubuntu release bundles
$devSettings = Join-Path $AppOutDir "appsettings.Development.json"
if (Test-Path $devSettings) {
    Remove-Item -Path $devSettings -Force
}

$wwwrootOut = Join-Path $AppOutDir "wwwroot"
if (Test-Path $wwwrootOut) {
    Remove-Item -Path $wwwrootOut -Recurse -Force
}
New-Item -ItemType Directory -Path $wwwrootOut -Force | Out-Null
Copy-Item -Path (Join-Path $builtBrowserDir "*") -Destination $wwwrootOut -Recurse -Force

$nativeBin = Join-Path $AppOutDir "ComfyOrchestrator.Api"
$dllFile = Join-Path $AppOutDir "ComfyOrchestrator.Api.dll"

if ($SelfContained -and (Test-Path $nativeBin)) {
    $entryType = "bin"
    $entryFile = "ComfyOrchestrator.Api"
} elseif (Test-Path $dllFile) {
    $entryType = "dll"
    $entryFile = "ComfyOrchestrator.Api.dll"
} else {
    throw "Expected published entry file not found in $AppOutDir"
}

Write-Host "  [ok] API published ($entryType`: $entryFile) + Angular wwwroot bundled" -ForegroundColor Green

# ------------------------------------------------------------------------------
# Step 3: Write VERSION, release-meta.json, and systemd launcher wrapper
# ------------------------------------------------------------------------------
Write-UnixFile -Path (Join-Path $StageDir "VERSION") -Content "$Version`n"

$MetaObj = [ordered]@{
    version          = $Version
    timestampUtc     = $BuildUtc
    gitSha           = $GitSha
    rid              = $Rid
    selfContained    = [bool]$SelfContained.IsPresent
    configuration    = $Configuration
    entryType        = $entryType
    entryFile        = $entryFile
    frontendIncluded = $true
}
$MetaJson = ($MetaObj | ConvertTo-Json -Depth 4) + "`n"
$MetaPath = Join-Path $StageDir "release-meta.json"
Write-UnixFile -Path $MetaPath -Content $MetaJson

$RunAppSh = @'
#!/usr/bin/env bash
set -euo pipefail

BASE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_DIR="${BASE_DIR}/app"

if ! command -v dotnet >/dev/null 2>&1; then
    for candidate in "${DOTNET_ROOT:-}" "$HOME/.dotnet" "/usr/local/dotnet" "/usr/share/dotnet"; do
        if [[ -n "$candidate" && -x "$candidate/dotnet" ]]; then
            export DOTNET_ROOT="$candidate"
            export PATH="$candidate:$PATH"
            break
        fi
    done
fi

cd "$APP_DIR"
if [[ -x "./ComfyOrchestrator.Api" ]]; then
    exec "./ComfyOrchestrator.Api"
fi

exec dotnet "./ComfyOrchestrator.Api.dll"
'@
Write-UnixFile -Path (Join-Path $StageDir "run-app.sh") -Content ($RunAppSh + "`n")

# ------------------------------------------------------------------------------
# Step 4: Package .tar.gz, Compute SHA256SUMS & Optional Gitea Upload
# ------------------------------------------------------------------------------
Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host " Export Complete! Version: $Version" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green
Write-Host "Staged directory: $StageDir" -ForegroundColor DarkGray

if (-not $NoTar) {
    $winTar = Join-Path $env:SystemRoot "System32\tar.exe"
    $tarExe = $null
    if (Test-Path $winTar) {
        $tarExe = $winTar
    } else {
        $foundTar = Get-Command tar.exe -ErrorAction SilentlyContinue
        if ($foundTar) { $tarExe = $foundTar.Source }
    }
    if (-not $tarExe) {
        throw "System32\tar.exe not found; cannot build Linux .tar.gz release archive."
    }

    $tarFileName = "$ReleaseName.tar.gz"
    $tarPath = Join-Path $OutputRoot $tarFileName
    $latestTar = Join-Path $OutputRoot "comfy-orchestrator-ubuntu-latest.tar.gz"
    $shaFile = Join-Path $OutputRoot "SHA256SUMS"
    $localShaFile = Join-Path $OutputRoot "$ReleaseName.sha256"

    Write-Host "Creating archive: $tarPath" -ForegroundColor Cyan
    Push-Location $OutputRoot
    try {
        Invoke-CheckedCommand -Exe $tarExe -Arguments @("-czf", $tarFileName, $ReleaseName)
    } finally {
        Pop-Location
    }
    Copy-Item -Path $tarPath -Destination $latestTar -Force

    $tarHash = (Get-FileHash -Path $tarPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $metaHash = (Get-FileHash -Path $MetaPath -Algorithm SHA256).Hash.ToLowerInvariant()

    $shaContent = "$tarHash  comfy-orchestrator-ubuntu.tar.gz`n$metaHash  release-meta.json`n"
    Write-UnixFile -Path $shaFile -Content $shaContent
    Write-UnixFile -Path $localShaFile -Content "$tarHash  $tarFileName`n"

    Write-Host "Archive ready:   $tarPath" -ForegroundColor Green
    Write-Host "SHA256SUMS:      $shaFile" -ForegroundColor Green

    if ($UploadToGitea) {
        if ([string]::IsNullOrWhiteSpace($GiteaUrl))   { throw "-GiteaUrl or env GITEA_URL is required with -UploadToGitea." }
        if ([string]::IsNullOrWhiteSpace($GiteaOwner)) { throw "-GiteaOwner or env GITEA_OWNER is required with -UploadToGitea." }
        if ([string]::IsNullOrWhiteSpace($GiteaToken)) { throw "-GiteaToken or env GITEA_TOKEN is required with -UploadToGitea." }

        $baseUrl = "$($GiteaUrl.TrimEnd('/'))/api/packages/$GiteaOwner/generic/$PackageName"
        $headers = @{ Authorization = "token $GiteaToken" }

        Write-Host ""
        Write-Host "Uploading $Version to Gitea Generic Package Registry ($baseUrl)..." -ForegroundColor Cyan

        Invoke-RestMethod -Method Put -Uri "$baseUrl/$Version/comfy-orchestrator-ubuntu.tar.gz" -Headers $headers -InFile $tarPath -ContentType "application/gzip" | Out-Null
        Invoke-RestMethod -Method Put -Uri "$baseUrl/$Version/release-meta.json" -Headers $headers -InFile $MetaPath -ContentType "application/json" | Out-Null
        Invoke-RestMethod -Method Put -Uri "$baseUrl/$Version/SHA256SUMS" -Headers $headers -InFile $shaFile -ContentType "text/plain" | Out-Null

        Write-Host "Updating 'latest' pointer..." -ForegroundColor Cyan
        foreach ($rname in @("comfy-orchestrator-ubuntu.tar.gz", "release-meta.json", "SHA256SUMS")) {
            try { Invoke-RestMethod -Method Delete -Uri "$baseUrl/latest/$rname" -Headers $headers | Out-Null } catch { }
        }

        Invoke-RestMethod -Method Put -Uri "$baseUrl/latest/comfy-orchestrator-ubuntu.tar.gz" -Headers $headers -InFile $tarPath -ContentType "application/gzip" | Out-Null
        Invoke-RestMethod -Method Put -Uri "$baseUrl/latest/release-meta.json" -Headers $headers -InFile $MetaPath -ContentType "application/json" | Out-Null
        Invoke-RestMethod -Method Put -Uri "$baseUrl/latest/SHA256SUMS" -Headers $headers -InFile $shaFile -ContentType "text/plain" | Out-Null

        Write-Host "Published $Version (with SHA256SUMS) and updated 'latest' in Gitea Package Registry." -ForegroundColor Green
    }
}
