# ComfyOrchestrator - Root Justfile

# Configure PowerShell as the shell on Windows without affecting Unix/Linux
set windows-shell := ["powershell.exe", "-NoLogo", "-ExecutionPolicy", "Bypass", "-Command"]

default:
    @just --list

# ==============================================================================
# Development Environment (MockComfy + API + Angular Frontend)
# ==============================================================================

# Start full development session against real ComfyUI (192.168.1.156:8188, API :5080, Angular :4200)
[windows]
start-dev:
    powershell.exe -ExecutionPolicy Bypass -File .\start-dev-session.ps1

# Start development session against local MockComfy (:8189) instead of real ComfyUI
[windows]
start-dev-mock:
    powershell.exe -ExecutionPolicy Bypass -File .\start-dev-session.ps1 -WithMock

# Stop development session on Windows
[windows]
stop-dev:
    powershell.exe -ExecutionPolicy Bypass -File .\stop-dev-session.ps1

# Start frontend application only on Windows
[windows]
start-front:
    powershell.exe -ExecutionPolicy Bypass -File .\start-dev-session.ps1 -FrontendOnly

# Start backend services only on Windows (MockComfy + API)
[windows]
start-back:
    powershell.exe -ExecutionPolicy Bypass -File .\start-dev-session.ps1 -BackendOnly

alias start-frontend := start-front
alias start-backend := start-back

# ==============================================================================
# Run (Production / Built SPA served by API on :5080)
# ==============================================================================

# Build Angular frontend into src/ComfyOrchestrator.Api/wwwroot
[windows]
build-wwwroot:
    if (-not (Test-Path "web\node_modules")) { npm --prefix web install }; npm --prefix web run build; $dest = "src\ComfyOrchestrator.Api\wwwroot"; if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }; New-Item -ItemType Directory -Force -Path $dest | Out-Null; Copy-Item -Recurse -Force "web\dist\web\browser\*" $dest

# Build frontend into wwwroot and run API in Production mode (:5080 -> 192.168.1.156:8188)
[windows]
run: build-wwwroot
    if (-not (Test-Path "tools\ffmpeg\ffmpeg.exe") -and (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { $env:Media__FfmpegPath = "ffmpeg"; $env:Media__FfprobePath = "ffprobe" }; $env:ASPNETCORE_ENVIRONMENT = "Production"; $env:ComfyUi__BaseUrl = "http://192.168.1.156:8188"; $env:Storage__MediaRoot = "./.data"; dotnet run --project src/ComfyOrchestrator.Api

# ==============================================================================
# Individual Service Runners
# ==============================================================================

# Run MockComfy emulator (:8189)
[windows]
run-mock:
    $flags = if ($env:COMFY_NO_RESTORE -eq "1") { "--no-restore" } else { "" }; dotnet run $flags --project src/ComfyOrchestrator.MockComfy

# Run ComfyOrchestrator API (:5080)
[windows]
run-api:
    if (-not (Test-Path "tools\ffmpeg\ffmpeg.exe") -and (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { $env:Media__FfmpegPath = "ffmpeg"; $env:Media__FfprobePath = "ffprobe" }; $env:ASPNETCORE_ENVIRONMENT = "Development"; $flags = if ($env:COMFY_NO_RESTORE -eq "1") { "--no-restore" } else { "" }; dotnet run $flags --project src/ComfyOrchestrator.Api

# Watch ComfyOrchestrator API (:5080) with hot reload
[windows]
watch-api:
    if (-not (Test-Path "tools\ffmpeg\ffmpeg.exe") -and (Get-Command ffmpeg -ErrorAction SilentlyContinue)) { $env:Media__FfmpegPath = "ffmpeg"; $env:Media__FfprobePath = "ffprobe" }; $env:ASPNETCORE_ENVIRONMENT = "Development"; $flags = if ($env:COMFY_NO_RESTORE -eq "1") { "--no-restore" } else { "" }; dotnet watch run $flags --project src/ComfyOrchestrator.Api

# Run Angular dev server (:4200, proxies /api and /hubs to :5080)
[windows]
run-web:
    if (-not (Test-Path "web\node_modules")) { npm --prefix web install }; Set-Location web; npm start

# ==============================================================================
# Build, Test & Hygiene
# ==============================================================================

# Build entire solution (.NET 10 & Angular frontend)
build: build-backend build-frontend

# Build backend (.NET 10)
build-backend:
    dotnet build ComfyOrchestrator.slnx --nologo

# Build frontend (Angular)
[windows]
build-frontend:
    if (-not (Test-Path "web\node_modules")) { npm --prefix web install }; npm --prefix web run build

# Install frontend npm dependencies
install-web:
    npm --prefix web install

# Clean .NET build artifacts
clean:
    dotnet clean ComfyOrchestrator.slnx --nologo

# Run all .NET tests (Unit + Integration)
test:
    dotnet test ComfyOrchestrator.slnx --nologo

# Run unit tests
test-unit:
    dotnet test tests/ComfyOrchestrator.UnitTests/ComfyOrchestrator.UnitTests.csproj --nologo

# Run integration tests
test-integration:
    dotnet test tests/ComfyOrchestrator.IntegrationTests/ComfyOrchestrator.IntegrationTests.csproj --nologo

# Run Playwright E2E tests
test-e2e:
    npm --prefix web run e2e

# Verify repository cleanliness (stray files, test artifacts, stray DBs)
[windows]
check-clean:
    powershell.exe -ExecutionPolicy Bypass -File .\scripts\check-clean.ps1
