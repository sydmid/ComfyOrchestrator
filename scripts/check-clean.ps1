$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $issues = @()

    $allowedPatterns = @(
        '\\node_modules\\',
        '\\web\\dist\\',
        '\\web\\\.angular\\',
        '\\bin\\',
        '\\obj\\'
    )

    $strayFiles = Get-ChildItem -Path $repoRoot -Recurse -File -Force -ErrorAction SilentlyContinue |
        Where-Object {
            $full = $_.FullName
            ($_.Extension -in @('.cjs', '.mjs', '.tmp', '.orig')) -and
            -not ($allowedPatterns | Where-Object { $full -match $_ })
        }

    foreach ($f in $strayFiles) {
        $issues += "Stray scratch file found: $($f.FullName)"
    }

    foreach ($dirName in @('.e2e-tmp', 'test-results', 'web\test-results', 'web\.e2e-tmp')) {
        $p = Join-Path $repoRoot $dirName
        if (Test-Path $p) {
            $issues += "Leftover test artifact directory: $p"
        }
    }

    $strayDbs = Get-ChildItem -Path $repoRoot -Recurse -File -Force -ErrorAction SilentlyContinue |
        Where-Object {
            $full = $_.FullName
            ($_.Extension -in @('.db', '.db-wal', '.db-shm', '.db-journal')) -and
            ($full -notmatch '\\\.data\\') -and
            -not ($allowedPatterns | Where-Object { $full -match $_ })
        }

    foreach ($db in $strayDbs) {
        $issues += "Stray database file outside .data: $($db.FullName)"
    }

    if ($issues.Count -gt 0) {
        Write-Host "Repo cleanliness check FAILED:" -ForegroundColor Red
        $issues | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
        exit 1
    }

    Write-Host "Repo cleanliness check PASSED." -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
