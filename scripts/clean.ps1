# Removes containers, network AND data volumes after explicit confirmation.
. "$PSScriptRoot/_common.ps1"
Assert-EnvFile

Write-Host "This deletes ALL stack data (Langfuse traces, users, projects, databases)." -ForegroundColor Yellow
Write-Host -NoNewline "Type 'yes' to continue: "
$answer = [Console]::ReadLine()

if ($answer -ne 'yes') {
    Write-Host "Aborted - nothing was removed."
    exit 0
}

Push-Location $script:Root
try {
    docker compose --env-file .env --profile agent down -v --remove-orphans
    exit $LASTEXITCODE
} finally { Pop-Location }
