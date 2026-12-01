<#
.SYNOPSIS
    Runs ChipDocs locally: Postgres in Docker, the API on http://localhost:5092, then the desktop app.

.DESCRIPTION
    Starts Docker Desktop if needed, starts Postgres (docker compose), builds, starts the API and waits
    until it answers, then opens the desktop app. The API's log prints in this window.
    Press Ctrl+C to stop the API. Postgres keeps running; stop it with `docker compose down`.

.PARAMETER NoDesktop
    Start Postgres and the API only, e.g. when the desktop app is already open or you run it from your IDE.

.EXAMPLE
    .\dev.ps1
.EXAMPLE
    .\dev.ps1 -NoDesktop
#>
param([switch]$NoDesktop)

Set-Location $PSScriptRoot
$apiUrl = 'http://localhost:5092'

function Test-DockerEngine {
    $ErrorActionPreference = 'SilentlyContinue'
    docker version --format '{{.Server.Version}}' *> $null
    return $LASTEXITCODE -eq 0
}

function Test-Api {
    try {
        return (Invoke-WebRequest "$apiUrl/health" -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200
    }
    catch {
        return $false
    }
}

# 1. Docker
if (-not (Test-DockerEngine)) {
    $dockerDesktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
    if (-not (Test-Path $dockerDesktop)) {
        throw 'Docker is not running and Docker Desktop was not found. Start Docker, then run this again.'
    }

    Write-Host 'Starting Docker Desktop...'
    Start-Process $dockerDesktop
    $deadline = (Get-Date).AddMinutes(3)
    while (-not (Test-DockerEngine)) {
        if ((Get-Date) -gt $deadline) {
            throw 'Docker Desktop did not start within 3 minutes. Check its window for an error.'
        }
        Start-Sleep -Seconds 3
    }
}

# 2. Postgres
Write-Host 'Starting Postgres...'
docker compose up -d --wait db
if ($LASTEXITCODE -ne 0) {
    throw 'Postgres did not start. See the output above.'
}

# 3. Build. The desktop app's files can't be replaced while it's open.
if (-not $NoDesktop -and (Get-Process ChipDocs.Desktop -ErrorAction SilentlyContinue)) {
    throw 'The ChipDocs desktop app is already open. Close it first, or run .\dev.cmd -NoDesktop to start just the API.'
}

# A running API locks its own files, so leave it out of the build if one is already up.
$apiAlreadyRunning = Test-Api
$buildTarget = if ($NoDesktop) { 'src/ChipDocs.Api' }
               elseif ($apiAlreadyRunning) { 'src/ChipDocs.Desktop' }
               else { 'ChipDocs.slnx' }
Write-Host 'Building...'
dotnet build $buildTarget -nologo -v q
if ($LASTEXITCODE -ne 0) {
    throw 'Build failed. See the errors above.'
}

# 4. API
$api = $null
if ($apiAlreadyRunning -or (Test-Api)) {
    Write-Host "An API is already answering at $apiUrl; using it."
}
else {
    Write-Host "Starting the API on $apiUrl..."
    $api = Start-Process dotnet -ArgumentList 'run', '--project', 'src/ChipDocs.Api', '--no-build', '--launch-profile', 'http' `
        -NoNewWindow -PassThru

    $deadline = (Get-Date).AddSeconds(60)
    while (-not (Test-Api)) {
        if ($api.HasExited) {
            throw "The API stopped (exit code $($api.ExitCode)). See its output above."
        }
        if ((Get-Date) -gt $deadline) {
            throw 'The API did not answer on /health within 60 seconds.'
        }
        Start-Sleep -Seconds 1
    }
}

# 5. Desktop app
if (-not $NoDesktop) {
    Write-Host 'Opening the desktop app...'
    Start-Process dotnet -ArgumentList 'run', '--project', 'src/ChipDocs.Desktop', '--no-build' -NoNewWindow
}

if ($api) {
    Write-Host "ChipDocs API is running at $apiUrl. Press Ctrl+C to stop it." -ForegroundColor Green
    try {
        Wait-Process -Id $api.Id
    }
    finally {
        if (-not $api.HasExited) {
            # Stop `dotnet run` and the API process it started. It may exit on its own meanwhile.
            taskkill /PID $api.Id /T /F 2>&1 | Out-Null
        }
    }
}
