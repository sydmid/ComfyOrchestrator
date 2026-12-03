<#
.SYNOPSIS
    ComfyOrchestrator Development Environment - Windows Session Runner
    Starts development services (MockComfy, API, Angular frontend) in tmux tabs (if -Tmux specified),
    Windows Terminal tabs (if available), or separate PowerShell windows.
#>

[CmdletBinding()]
param(
    [switch]$BackendOnly,
    [switch]$FrontendOnly,
    [switch]$WithMock,
    [switch]$SeparateWindows,
    [switch]$NewWindow,
    [switch]$Tmux,
    [Alias("Offline")]
    [switch]$NoRestore
)

if ($NoRestore) {
    $env:COMFY_NO_RESTORE = "1"
}

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ProjectDir = (Resolve-Path $ScriptDir).Path
$FrontendDir = (Resolve-Path (Join-Path $ProjectDir "web")).Path

Write-Host "Starting ComfyOrchestrator development environment..." -ForegroundColor Cyan
Write-Host "Project Directory:  $ProjectDir" -ForegroundColor DarkGray
Write-Host "Frontend Directory: $FrontendDir" -ForegroundColor DarkGray

$hasWt = [bool](Get-Command wt.exe -ErrorAction SilentlyContinue)

$isNativeTmux = [bool](Get-Command tmux.exe -ErrorAction SilentlyContinue)
$isWslTmux = $false
if (-not $isNativeTmux -and (Get-Command wsl.exe -ErrorAction SilentlyContinue)) {
    $wslTmuxVer = wsl.exe tmux -V 2>$null
    if ($LASTEXITCODE -eq 0 -and $wslTmuxVer -match "tmux") {
        $isWslTmux = $true
    }
}
$hasTmux = $isNativeTmux -or $isWslTmux

function Invoke-TmuxRunner {
    if ($isNativeTmux) {
        & tmux.exe @args
    } else {
        & wsl.exe tmux @args
    }
}

$services = @()

if (-not $FrontendOnly) {
    Write-Host "Pre-building ComfyOrchestrator solution to avoid parallel build locks..." -ForegroundColor Cyan
    $sln = Join-Path $ProjectDir "ComfyOrchestrator.slnx"
    if ($NoRestore) {
        dotnet build $sln --no-restore -v q --nologo
    } else {
        dotnet build $sln -v q --nologo
    }

    if ($WithMock) {
        $services += @{ Title = "mock-comfy"; Delay = 0; Command = "just run-mock" }
        $services += @{ Title = "api"; Delay = 1; Command = "`$env:ComfyUi__BaseUrl = 'http://127.0.0.1:8189'; just watch-api" }
    } else {
        $services += @{ Title = "api"; Delay = 0; Command = "just watch-api" }
    }
}

if (-not $BackendOnly) {
    if (-not (Test-Path (Join-Path $FrontendDir "node_modules"))) {
        Write-Host "Installing frontend dependencies (web/node_modules missing)..." -ForegroundColor Cyan
        npm --prefix $FrontendDir install
    }
    $frontendDelay = if ($FrontendOnly) { 0 } else { 2 }
    $services += @{ Title = "frontend"; Delay = $frontendDelay; Command = "npm start"; WorkingDir = $FrontendDir }
}

if ($services.Count -eq 0) {
    Write-Warning "No services selected to start."
    return
}

if ($Tmux) {
    if (-not $hasTmux) {
        Write-Error "tmux is not available. Please ensure tmux is installed natively or within WSL."
        return
    }

    Write-Host "Launching services inside a tmux session ('comfy-dev')..." -ForegroundColor Green

    Invoke-TmuxRunner kill-session -t comfy-dev 2>$null

    for ($i = 0; $i -lt $services.Count; $i++) {
        $svc = $services[$i]
        $workDir = if ($svc.WorkingDir) { $svc.WorkingDir } else { $ProjectDir }
        $cmd = "Set-Location '$workDir';"
        if ($svc.Delay -gt 0) {
            $cmd += " Start-Sleep -Seconds $($svc.Delay);"
        }
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " Write-Host '  Starting $($svc.Title)...' -ForegroundColor Cyan;"
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " $($svc.Command)"

        $encodedCmd = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($cmd))
        $psCmd = "powershell.exe -ExecutionPolicy Bypass -NoExit -EncodedCommand $encodedCmd"

        if ($i -eq 0) {
            Invoke-TmuxRunner new-session -d -s comfy-dev -n $svc.Title $psCmd
            Invoke-TmuxRunner set-option -t comfy-dev mouse on
        } else {
            Invoke-TmuxRunner new-window -t comfy-dev -n $svc.Title $psCmd
        }
    }

    Invoke-TmuxRunner select-window -t comfy-dev:0
    Write-Host "All requested services initiated in tmux session 'comfy-dev'!" -ForegroundColor Green

    if ($NewWindow) {
        $tmuxExe = if ($isNativeTmux) { "tmux.exe" } else { "wsl.exe" }
        $tmuxArgs = if ($isNativeTmux) { @("attach-session", "-t", "comfy-dev") } else { @("tmux", "attach-session", "-t", "comfy-dev") }
        if ($hasWt) {
            Start-Process wt.exe -ArgumentList @($tmuxExe, $tmuxArgs)
        } else {
            Start-Process cmd.exe -ArgumentList @("/c", "start", "`"comfy-dev`"", $tmuxExe, $tmuxArgs)
        }
    } else {
        Write-Host "Attaching to tmux session (Ctrl+B then [0-9] to switch tabs | Ctrl+B then d to detach)..." -ForegroundColor Cyan
        Invoke-TmuxRunner attach-session -t comfy-dev
        Write-Host "Detached from 'comfy-dev' session. Services continue running in the background." -ForegroundColor Yellow
        Write-Host "Reattach anytime with: $(if ($isWslTmux) { 'wsl tmux attach -t comfy-dev' } else { 'tmux attach -t comfy-dev' })" -ForegroundColor DarkGray
        Write-Host "To stop all services, run: .\stop-dev-session.ps1" -ForegroundColor DarkGray
    }
} elseif ($hasWt -and -not $SeparateWindows) {
    $targetWindow = if ($NewWindow) { "new" } else { "0" }
    if ($targetWindow -eq "0") {
        Write-Host "Launching services as separate tabs in the current terminal window..." -ForegroundColor Green
    } else {
        Write-Host "Launching services in a new Windows Terminal window..." -ForegroundColor Green
    }
    $wtArgs = @("-w", $targetWindow)
    for ($i = 0; $i -lt $services.Count; $i++) {
        $svc = $services[$i]
        $workDir = if ($svc.WorkingDir) { $svc.WorkingDir } else { $ProjectDir }
        $cmd = "Set-Location '$workDir';"
        if ($svc.Delay -gt 0) {
            $cmd += " Start-Sleep -Seconds $($svc.Delay);"
        }
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " Write-Host '  Starting $($svc.Title)...' -ForegroundColor Cyan;"
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " $($svc.Command)"

        $encodedCmd = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($cmd))

        if ($i -gt 0) {
            $wtArgs += ";"
        }
        $wtArgs += @("new-tab", "--title", $svc.Title, "-d", $workDir, "powershell.exe", "-ExecutionPolicy", "Bypass", "-NoExit", "-EncodedCommand", $encodedCmd)
    }
    Start-Process wt.exe -ArgumentList $wtArgs
} else {
    if ($SeparateWindows) {
        Write-Host "Launching services in separate PowerShell windows..." -ForegroundColor Cyan
    } else {
        Write-Host "Windows Terminal not found. Launching separate PowerShell windows..." -ForegroundColor Yellow
    }
    foreach ($svc in $services) {
        $workDir = if ($svc.WorkingDir) { $svc.WorkingDir } else { $ProjectDir }
        $cmd = "Set-Location '$workDir'; `$Host.UI.RawUI.WindowTitle = '$($svc.Title)';"
        if ($svc.Delay -gt 0) {
            $cmd += " Start-Sleep -Seconds $($svc.Delay);"
        }
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " Write-Host '  Starting $($svc.Title)...' -ForegroundColor Cyan;"
        $cmd += " Write-Host '=========================================' -ForegroundColor Cyan;"
        $cmd += " $($svc.Command)"

        $encodedCmd = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($cmd))
        Start-Process cmd.exe -ArgumentList "/c", "start", "`"$($svc.Title)`"", "powershell.exe", "-WindowStyle", "Normal", "-ExecutionPolicy", "Bypass", "-NoExit", "-EncodedCommand", $encodedCmd
    }
}

Write-Host "All requested services initiated!" -ForegroundColor Green
if (-not $FrontendOnly) {
    if ($WithMock) {
        Write-Host "  MockComfy: http://127.0.0.1:8189" -ForegroundColor DarkGray
    } else {
        Write-Host "  ComfyUI:   http://192.168.1.156:8188 (remote)" -ForegroundColor DarkGray
    }
    Write-Host "  API:       http://127.0.0.1:5080" -ForegroundColor DarkGray
}
if (-not $BackendOnly) {
    Write-Host "  Frontend:  http://localhost:4200" -ForegroundColor DarkGray
}
