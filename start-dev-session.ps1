<#
.SYNOPSIS
    ComfyOrchestrator Development Environment - Windows Session Runner
    Starts development services (MockComfy, API, Angular frontend) in mprocs TUI (if -Mprocs/-Tui specified),
    Windows Terminal tabs (if available), or separate PowerShell windows.
#>

[CmdletBinding()]
param(
    [switch]$BackendOnly,
    [switch]$FrontendOnly,
    [switch]$WithMock,
    [switch]$SeparateWindows,
    [switch]$NewWindow,
    [Alias("Tui")]
    [switch]$Mprocs,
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

$psExe = (Get-Process -Id $PID).Path
if (-not $psExe -or -not (Test-Path $psExe)) {
    $psExe = Join-Path $PSHOME "powershell.exe"
}

$hasWt = [bool](Get-Command wt.exe -ErrorAction SilentlyContinue)
$mprocsPath = $null
$mprocsCmd = Get-Command mprocs -ErrorAction SilentlyContinue
if ($mprocsCmd) {
    $mprocsPath = $mprocsCmd.Source
} else {
    $mprocsCandidates = @(
        (Join-Path $env:LOCALAPPDATA "Microsoft\WinGet\Links\mprocs.exe"),
        (Join-Path $env:USERPROFILE "scoop\shims\mprocs.exe"),
        (Join-Path $env:USERPROFILE ".cargo\bin\mprocs.exe")
    )
    foreach ($candidate in $mprocsCandidates) {
        if ($candidate -and (Test-Path $candidate)) {
            $mprocsPath = $candidate
            break
        }
    }
}

$useMprocs = $false
if ($Mprocs) {
    if ($mprocsPath) {
        $useMprocs = $true
    } else {
        Write-Warning "mprocs was not found in PATH. Install it with: winget install pvolok.mprocs"
        Write-Host "Falling back to default Windows Terminal tab mode..." -ForegroundColor Yellow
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

if ($useMprocs) {
    Write-Host "Launching services inside mprocs TUI..." -ForegroundColor Green

    $mprocsConfigPath = Join-Path ([System.IO.Path]::GetTempPath()) "comfy-mprocs-$PID.yaml"
    $yamlLines = @("procs:")

    foreach ($svc in $services) {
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
        $escapedWorkDir = $workDir.Replace('\', '\\').Replace('"', '\"')

        $escapedPsExe = $psExe.Replace('\', '\\').Replace('"', '\"')
        $yamlLines += "  $($svc.Title):"
        $yamlLines += "    cmd: [`"$escapedPsExe`", `"-NoProfile`", `"-ExecutionPolicy`", `"Bypass`", `"-EncodedCommand`", `"$encodedCmd`"]"
        $yamlLines += "    cwd: `"$escapedWorkDir`""
        $yamlLines += "    stop: `"hard-kill`""
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllLines($mprocsConfigPath, $yamlLines, $utf8NoBom)

    if ($NewWindow) {
        if ($hasWt) {
            Start-Process wt.exe -ArgumentList @("-d", $ProjectDir, $mprocsPath, "--config", $mprocsConfigPath)
        } else {
            Start-Process cmd.exe -ArgumentList @("/c", "start", "`"comfy-dev`"", $mprocsPath, "--config", $mprocsConfigPath)
        }
        Write-Host "mprocs launched in a new window. Config: $mprocsConfigPath" -ForegroundColor DarkGray
    } else {
        try {
            & $mprocsPath --config $mprocsConfigPath
        } finally {
            Remove-Item -Path $mprocsConfigPath -Force -ErrorAction SilentlyContinue
        }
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
        $wtArgs += @("new-tab", "--title", $svc.Title, "-d", $workDir, $psExe, "-ExecutionPolicy", "Bypass", "-NoExit", "-EncodedCommand", $encodedCmd)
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
        Start-Process cmd.exe -ArgumentList "/c", "start", "`"$($svc.Title)`"", $psExe, "-WindowStyle", "Normal", "-ExecutionPolicy", "Bypass", "-NoExit", "-EncodedCommand", $encodedCmd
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
