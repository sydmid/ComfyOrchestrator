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
    "dotnet.*ComfyOrchestrator",
    "comfy-mprocs-"
)

$combinedPattern = ($patterns -join "|")
$killedPids = New-Object 'System.Collections.Generic.HashSet[int]'

function Stop-ProcessTree {
    param([int]$ProcessId)
    if ($killedPids.Contains($ProcessId)) { return }
    $null = $killedPids.Add($ProcessId)
    & taskkill.exe /PID $ProcessId /T /F 2>$null | Out-Null
    Stop-Process -Id $ProcessId -Force -ErrorAction SilentlyContinue
}

$found = 0
try {
    $processes = Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object {
        $_.CommandLine -and ($_.CommandLine -match $combinedPattern)
    }

    if ($processes) {
        foreach ($proc in $processes) {
            Write-Host "Stopping process tree: $($proc.ProcessId) - $($proc.Name)" -ForegroundColor Cyan
            Stop-ProcessTree -ProcessId $proc.ProcessId
            $found++
        }
    }
} catch {
    Write-Warning "Could not inspect command lines via WMI/CIM. Attempting fallback termination..."
}

# Fallback check by process name and window title
$procNames = @("dotnet", "node", "mprocs")
foreach ($name in $procNames) {
    Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object {
        $_.MainWindowTitle -match "mock-comfy|api|frontend|comfy-dev"
    } | ForEach-Object {
        Stop-ProcessTree -ProcessId $_.Id
        $found++
    }
}

Write-Host "Cleanup completed! ($found process tree(s) terminated)" -ForegroundColor Green
Write-Host "Development environment stopped" -ForegroundColor Green
