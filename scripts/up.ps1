# Starts the whole stack, waits until healthy, prints URLs.
. "$PSScriptRoot/_common.ps1"
Assert-EnvFile

Push-Location $script:Root
try {
    Write-Host "Starting stack (first start can take 1-3 minutes while Langfuse runs migrations)..." -ForegroundColor Cyan
    docker compose --env-file .env up -d --wait --wait-timeout 300
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Stack did not become healthy. Check 'make ps' and 'make logs s=<service>'." -ForegroundColor Red
        exit $LASTEXITCODE
    }
} finally { Pop-Location }

Write-Host ""
Write-Host "Stack is up." -ForegroundColor Green
& "$PSScriptRoot/urls.ps1"
