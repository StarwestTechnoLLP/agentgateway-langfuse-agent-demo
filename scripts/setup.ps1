# Creates .env from .env.example if it does not exist, generating random secrets.
# Never overwrites an existing .env.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$example = Join-Path $root '.env.example'
$envFile = Join-Path $root '.env'

if (Test-Path $envFile) {
    Write-Host ".env already exists - left unchanged." -ForegroundColor Yellow
    exit 0
}

function New-Secret([int]$length = 32) {
    # Alphanumeric only, so values are safe inside URLs (e.g. DATABASE_URL).
    $chars = [char[]]'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789'
    $bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes($length)
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}

function New-Hex64 {
    [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLower()
}

$content = Get-Content $example -Raw
$content = [regex]::Replace($content, '__GENERATE_HEX64__', { param($m) New-Hex64 })
$content = [regex]::Replace($content, '__GENERATE__', { param($m) New-Secret })
# Write without BOM so docker compose parses it cleanly.
[System.IO.File]::WriteAllText($envFile, $content, [System.Text.UTF8Encoding]::new($false))

Write-Host "Created .env with freshly generated secrets." -ForegroundColor Green
Write-Host ""
Write-Host "Now edit .env and fill in your Azure OpenAI values:" -ForegroundColor Cyan
Write-Host "  AZURE_OPENAI_RESOURCE_NAME   (the <name> in <name>.openai.azure.com)"
Write-Host "  AZURE_OPENAI_DEPLOYMENT      (your model deployment name)"
Write-Host "  AZURE_OPENAI_API_KEY"
Write-Host "  AZURE_OPENAI_API_VERSION     (keep 'v1' unless you need a dated version)"
Write-Host ""
Write-Host "Then run: make up"
