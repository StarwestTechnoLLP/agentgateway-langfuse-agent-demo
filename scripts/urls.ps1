# Prints the local URLs of the stack and the Langfuse login.
. "$PSScriptRoot/_common.ps1"

$urls = Get-StackUrls
foreach ($k in $urls.Keys) { Write-Host ("  {0,-24} {1}" -f $k, $urls[$k]) }

$e = Read-DotEnv
if ($e.LANGFUSE_INIT_USER_EMAIL) {
    Write-Host ""
    Write-Host ("  Langfuse login: {0}  (password: LANGFUSE_INIT_USER_PASSWORD in .env)" -f $e.LANGFUSE_INIT_USER_EMAIL)
}
