# Checks that the stack's HTTP endpoints respond. Exits non-zero if any check fails.
. "$PSScriptRoot/_common.ps1"

$e = Read-DotEnv
$checks = [ordered]@{
    'agentgateway LLM listener' = "http://localhost:$(Get-Port $e 'AGW_PORT' 8080)/v1/models"
    'agentgateway admin UI'     = "http://localhost:$(Get-Port $e 'AGW_ADMIN_PORT' 15000)/ui/"
    'otel-collector'            = "http://localhost:$(Get-Port $e 'OTELCOL_HEALTH_PORT' 13133)/"
    'Langfuse'                  = "http://localhost:$(Get-Port $e 'LANGFUSE_PORT' 3000)/api/public/health"
}

$failed = 0
foreach ($name in $checks.Keys) {
    $url = $checks[$name]
    try {
        $r = Invoke-WebRequest -Uri $url -TimeoutSec 5 -UseBasicParsing -SkipHttpErrorCheck
        $ok = $r.StatusCode -ge 200 -and $r.StatusCode -lt 300
        $detail = "HTTP $($r.StatusCode)"
    } catch {
        $ok = $false
        $detail = $_.Exception.Message
    }
    if ($ok) {
        Write-Host ("  [ OK ] {0,-28} {1}" -f $name, $url) -ForegroundColor Green
    } else {
        Write-Host ("  [FAIL] {0,-28} {1}  ({2})" -f $name, $url, $detail) -ForegroundColor Red
        $failed++
    }
}

if ($failed -gt 0) {
    Write-Host "$failed check(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host "All checks passed." -ForegroundColor Green
