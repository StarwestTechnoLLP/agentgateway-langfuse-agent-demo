# Lists Makefile targets that carry a '## description' comment.
$makefile = Join-Path (Split-Path -Parent $PSScriptRoot) 'Makefile'
Write-Host "agentgateway + Langfuse POC - make targets:" -ForegroundColor Cyan
Write-Host ""
foreach ($line in Get-Content $makefile) {
    if ($line -match '^([a-zA-Z0-9_-]+):.*?##\s*(.+)$') {
        Write-Host ("  make {0,-14} {1}" -f $Matches[1], $Matches[2])
    }
}
Write-Host ""
Write-Host "Options:  s=<service> (logs)   p=""<prompt>"" (agent, agent-docker)"
