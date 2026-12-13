param(
  [Parameter(Mandatory = $true)][string]$Plugin,
  [string]$Template = 'AIAgent',
  [switch]$Force
)
$ErrorActionPreference = 'Stop'

# Resolve repo root: scripts/ -> plugin-frontend-scaffold/ -> skills/ -> .agents/ -> repo
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')
# 插件源码在仓库根 Plugins/<PascalCase>/（不是 ForgeSelf.Api/Plugins/ —— 那是宿主的插件装载器运行时目录）。
# 本脚本原先写的是旧路径，插件目录搬迁后一直没跟：2026-10-07 跑 TodoTracker 时报
# "Template web not found: <repo>\ForgeSelf.Api\Plugins\AIAgent\web"，故改为仓库根 Plugins。
$src = Join-Path $repo "Plugins/$Template/web"
$dst = Join-Path $repo "Plugins/$Plugin/web"

if (Test-Path $dst) {
  if (-not $Force) { Write-Error "Destination already exists: $dst. Use -Force to overwrite."; exit 1 }
  Remove-Item $dst -Recurse -Force
}
if (-not (Test-Path $src)) { Write-Error "Template web not found: $src"; exit 1 }

Write-Host "[scaffold] copy $Template/web -> $Plugin/web (exclude node_modules, dist)"
Copy-Item $src $dst -Recurse -Exclude @('node_modules', 'dist')

Write-Host "[scaffold] refresh shared dependency shims (host-side)"
$shimScript = Join-Path $repo "ForgeSelf.Web/scripts/generate-shared-shims.mjs"
if (Test-Path $shimScript) { node $shimScript } else { Write-Warning "shim script missing: $shimScript" }

Write-Host "[scaffold] build plugin frontend (out-of-tree build channel)"
# 2026-12-03 上游起插件 web 不再有本地 build 脚本与独立 devDeps（依赖统一进宿主树），
# 插件目录内不再本地安装/构建；统一走宿主树内出树构建。
& pwsh -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts/build-plugin-web.ps1') -Plugin $Plugin
if ($LASTEXITCODE -ne 0) { throw "build-plugin-web.ps1 failed (exit=$LASTEXITCODE)" }

Write-Host "[scaffold] run pluginViewLoader unit test (host-side)"
Push-Location (Join-Path $repo "ForgeSelf.Web")
try { pnpm run test src/utils/__tests__/pluginViewLoader.test.ts }
finally { Pop-Location }

Write-Host "[scaffold] done. Next steps:"
Write-Host "  1. Edit components in $dst"
Write-Host "  2. Register 'frontend' in Plugins/$Plugin/plugin.json (see docs/05-guides/plugin-frontend-development.md)"
Write-Host "  3. Publish & verify with .agents/skills/plugin-publish-verify/"
