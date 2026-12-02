$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $issues = @()

    # 1. Check for stray scratch files (.cjs, .mjs, .tmp, .orig) outside node_modules / dist / .angular
    $allowedPatterns = @(
        '\\node_modules\\',
        '\\web\\dist\\',
        '\\web\\\.angular\\',
        '\\bin\\',
        '\\obj\\'
    )

    $strayFiles = Get-ChildItem -Path $repoRoot -Recurse -File -Force -ErrorAction SilentlyContinue |
        Where-Object {
            $_.Extension -in @('.cjs', '.mjs', '.tmp', '.orig') -and
            -not ($allowedPatterns | Where-Object { $_.FullName -match $_ })
        }

    foreach ($f in $strayFiles) {
        $issues += "Stray scratch file found: $($f.FullName)"
    }

    # 2. Check for leftover E2E temp/output dirs
    foreach ($dirName in @('.e2e-tmp', 'test-results', 'web\test-results', 'web\.e2e-tmp')) {
        $p = Join-Path $repoRoot $dirName
        if (Test-Path $p) {
            $issues += "Leftover test artifact directory: $p"
        }
    }

    # 3. Check for stray DB files outside .data
    $strayDbs = Get-ChildItem -Path $repoRoot -Recurse -File -Force -ErrorAction SilentlyContinue |
        Where-Object {
            ($_.Extension -in @('.db', '.db-wal', '.db-shm', '.db-journal')) -and
            ($_.FullName -notmatch '\\\.data\\') -and
            ($_.FullName -notmatch '\\bin\\') -and
            ($_.FullName -notmatch '\\obj\\')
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
