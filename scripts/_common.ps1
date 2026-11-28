# Shared helpers, dot-sourced by the other scripts.
$ErrorActionPreference = 'Stop'
$script:Root = Split-Path -Parent $PSScriptRoot
$script:EnvFile = Join-Path $script:Root '.env'

function Assert-EnvFile {
    if (-not (Test-Path $script:EnvFile)) {
        Write-Host "No .env file found. Run 'make setup' first, then fill in the Azure OpenAI values." -ForegroundColor Red
        exit 1
    }
}

# Reads .env into a hashtable (KEY=VALUE lines; comments and blanks ignored).
function Read-DotEnv {
    $values = @{}
    if (Test-Path $script:EnvFile) {
        foreach ($line in Get-Content $script:EnvFile) {
            if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)$') {
                $values[$Matches[1]] = $Matches[2].Trim().Trim('"')
            }
        }
    }
    $values
}

function Get-Port([hashtable]$envValues, [string]$name, [int]$default) {
    if ($envValues.ContainsKey($name) -and $envValues[$name]) { [int]$envValues[$name] } else { $default }
}

function Get-StackUrls {
    $e = Read-DotEnv
    [ordered]@{
        'Langfuse UI'            = "http://localhost:$(Get-Port $e 'LANGFUSE_PORT' 3000)"
        'agentgateway LLM (v1)'  = "http://localhost:$(Get-Port $e 'AGW_PORT' 8080)/v1"
        'agentgateway admin UI'  = "http://localhost:$(Get-Port $e 'AGW_ADMIN_PORT' 15000)/ui"
        'OTLP gRPC'              = "http://localhost:$(Get-Port $e 'OTLP_GRPC_PORT' 4317)"
        'OTLP HTTP'              = "http://localhost:$(Get-Port $e 'OTLP_HTTP_PORT' 4318)"
        'Collector health'       = "http://localhost:$(Get-Port $e 'OTELCOL_HEALTH_PORT' 13133)"
    }
}
