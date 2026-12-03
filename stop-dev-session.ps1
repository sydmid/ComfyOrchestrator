<#
.SYNOPSIS
    ComfyOrchestrator Development Environment - Process Killer (Windows)
    Stops all running frontend and backend processes.
#>

[CmdletBinding()]
param()

Write-Host "Stopping ComfyOrchestrator development environment..." -ForegroundColor Yellow

$patterns = @(
    "ng\s+serve",
    "npm.*start",
    "dotnet.*ComfyOrchestrator"
)

$combinedPattern = ($patterns -join "|")

$found = 0
try {
    $processes = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
        $_.CommandLine -and ($_.CommandLine -match $combinedPattern)
    }

    if ($processes) {
        foreach ($proc in $processes) {
            Write-Host "Stopping process: $($proc.ProcessId) - $($proc.Name)" -ForegroundColor Cyan
            Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
            $found++
        }
    }
} catch {
    Write-Warning "Could not inspect command lines via WMI/CIM. Attempting fallback termination..."
}

# Fallback check by process name and window title
$procNames = @("dotnet", "node")
foreach ($name in $procNames) {
    Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object {
        $_.MainWindowTitle -match "mock-comfy|api|frontend"
    } | ForEach-Object {
        Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
        $found++
    }
}

# Terminate 'comfy-dev' tmux session if active
try {
    $hasNativeTmux = [bool](Get-Command tmux.exe -ErrorAction SilentlyContinue)
    $hasWslTmux = [bool](Get-Command wsl.exe -ErrorAction SilentlyContinue)

    $tmuxSessionActive = $false
    if ($hasNativeTmux) {
        tmux.exe has-session -t comfy-dev 2>$null
        $tmuxSessionActive = ($LASTEXITCODE -eq 0)
    } elseif ($hasWslTmux) {
        wsl.exe tmux has-session -t comfy-dev 2>$null
        $tmuxSessionActive = ($LASTEXITCODE -eq 0)
    }

    if ($tmuxSessionActive) {
        Write-Host "Terminating 'comfy-dev' tmux session..." -ForegroundColor Cyan
        if ($hasNativeTmux) {
            tmux.exe kill-session -t comfy-dev 2>$null
        } else {
            wsl.exe tmux kill-session -t comfy-dev 2>$null
        }
    }
} catch {}

Write-Host "Cleanup completed! ($found process(es) terminated)" -ForegroundColor Green
Write-Host "Development environment stopped" -ForegroundColor Green
