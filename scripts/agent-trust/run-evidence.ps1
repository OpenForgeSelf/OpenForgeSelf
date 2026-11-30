# 对已经能访问的前端跑一条现有冒烟，并留下日志。
# 本脚本不启动、不停止、不结束宿主进程。
param(
    [string]$Spec = 'e2e/trust/feature-map-reach.spec.ts'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$logDir = Join-Path $repo '.temp\agent-trust-evidence'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$log = Join-Path $logDir 'last.log'
$web = Join-Path $repo 'ForgeSelf.Web'

function Write-Log([string]$Line) {
    $Line | Tee-Object -FilePath $log -Append
}

Set-Content -Path $log -Value "spec=$Spec" -Encoding utf8
$url = $env:E2E_FRONTEND_URL
if (-not $url) {
    Write-Log 'E2E_FRONTEND_URL 未设置。不启动服务器。'
    Write-Log "log=$log"
    exit 2
}

try {
    $probe = Invoke-WebRequest -Uri $url -MaximumRedirection 0 -TimeoutSec 5 -SkipHttpErrorCheck
    Write-Log "probe=$url status=$($probe.StatusCode)"
} catch {
    Write-Log "probe=$url failed=$($_.Exception.Message)"
    Write-Log '前端不可达。不启动服务器。'
    Write-Log "log=$log"
    exit 2
}

Push-Location $web
try {
    & pnpm exec playwright test $Spec --config=playwright.evidence.config.ts --reporter=list *>&1 |
        Tee-Object -FilePath $log -Append
    $code = $LASTEXITCODE
} finally {
    Pop-Location
}

$traces = Get-ChildItem -Path (Join-Path $logDir 'test-results') -Filter trace.zip -Recurse -ErrorAction SilentlyContinue
if ($traces) {
    Write-Log ("trace=" + ($traces | Select-Object -First 1).FullName)
} else {
    Write-Log 'trace=none'
}
Write-Log "exit=$code"
Write-Log "log=$log"
exit $code
