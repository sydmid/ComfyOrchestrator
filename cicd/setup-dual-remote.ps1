<#
.SYNOPSIS
    Configures GitHub as the primary fetch/push #1 target on 'origin' and adds
    the local Gitea server as push #2 for ComfyOrchestrator (single-repo).

.EXAMPLE
    .\cicd\setup-dual-remote.ps1
    .\cicd\setup-dual-remote.ps1 -GiteaUrl "http://192.168.1.21:3000/admin/ComfyOrchestrator.git"
#>

[CmdletBinding()]
param(
    [string]$GithubUrl = "https://github.com/sydmid/ComfyOrchestrator.git",
    [string]$GiteaUrl = "http://192.168.1.21:3000/admin/ComfyOrchestrator.git",
    [string]$RemoteName = "origin"
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw "'git' CLI not found in PATH."
}

Push-Location $RepoRoot
try {
    if (-not (Test-Path (Join-Path $RepoRoot ".git"))) {
        throw "Not a git repository: $RepoRoot"
    }

    $currentFetch = (& git remote get-url $RemoteName 2>$null)
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($currentFetch)) {
        & git remote add $RemoteName $GithubUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to add remote '$RemoteName'." }
        $fetchUrl = $GithubUrl
    } else {
        $fetchUrl = $currentFetch.Trim()
        if ($fetchUrl -ne $GithubUrl) {
            Write-Warning "Primary fetch URL on '$RemoteName' is '$fetchUrl' (expected '$GithubUrl'). Keeping existing fetch URL."
        }
    }

    $existingPushUrls = @(& git remote get-url --push --all $RemoteName 2>$null | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne "" })
    $expectedPushUrls = @($fetchUrl, $GiteaUrl)

    $alreadyConfigured = ($existingPushUrls.Count -eq 2) -and
                         ($existingPushUrls[0] -eq $expectedPushUrls[0]) -and
                         ($existingPushUrls[1] -eq $expectedPushUrls[1])

    if ($alreadyConfigured) {
        Write-Host "[ok] Dual-push already configured on '$RemoteName':" -ForegroundColor Green
    } else {
        # Ensure GitHub remains push URL #1, then append local Gitea as push URL #2
        & git remote set-url --push $RemoteName $fetchUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to set primary push URL on '$RemoteName'." }

        & git remote set-url --add --push $RemoteName $GiteaUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to add Gitea push URL on '$RemoteName'." }

        Write-Host "[ok] Dual-push enabled on '$RemoteName':" -ForegroundColor Green
    }

    Write-Host "     Fetch & Push #1 (GitHub): $fetchUrl" -ForegroundColor DarkGray
    Write-Host "     Push #2 (Local Gitea):    $GiteaUrl" -ForegroundColor DarkGray
    Write-Host ""
    Write-Host "Current remotes:" -ForegroundColor Cyan
    & git remote -v
    Write-Host ""
    Write-Host "Example dual-push commands:" -ForegroundColor Cyan
    Write-Host "  git push $RemoteName main --follow-tags" -ForegroundColor Gray
    Write-Host "  git push $RemoteName HEAD:main --follow-tags" -ForegroundColor Gray
}
finally {
    Pop-Location
}
