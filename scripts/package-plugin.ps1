#!/usr/bin/env pwsh
# Package a single plugin into a .zip release (flat root).
# .forgeself-plugin is no longer produced or accepted by the host.
#
# Package layout (root): plugin.json + entry DLL (+ deps) + web/dist/**
# Host-shared assemblies and their pdb (ForgeSelf.* / NewLife.* / XCode / MX) are EXCLUDED.
# Microsoft.Extensions.* dll/pdb are excluded too; the host already provides them.
# A 3-part Version in plugin.json is stamped with yyMMddHHmm inside the package only.
#
# Usage:
#   pwsh -NoProfile -File scripts/package-plugin.ps1 -Plugin AIAgent
#   pwsh -NoProfile -File scripts/package-plugin.ps1 -Source <plugin-src-dir>

[CmdletBinding()]
param(
    [string] $Plugin,
    [string] $Source,
    [string] $OutDir,
    [ValidateSet('Debug', 'Release')] [string] $Configuration = 'Release',
    [switch] $Force,
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
$repoRoot = Resolve-Path (Join-Path $scriptDir '..')

# 统一交付目录（2026-11-15 输入25 用户立）：主仓根上级 OpenForgeSelfPluginUpdates，避免各插件/各工作树输出目录不一致。
# worktree 里 .git 是文件（gitdir: <主仓>/.git/worktrees/<名>），据此反解主仓根，投递到主仓根上级的同一目录。
function Get-PluginPackageDeliveryDir([string] $rootPath) {
    $gitPath = Join-Path $rootPath '.git'
    $mainRoot = $null
    if (Test-Path -LiteralPath (Join-Path $gitPath 'HEAD')) {
        $mainRoot = $rootPath
    }
    elseif (Test-Path -LiteralPath $gitPath -PathType Leaf) {
        $line = (Get-Content -LiteralPath $gitPath -TotalCount 1)
        if ($line -like 'gitdir:*') {
            $gitdir = $line.Substring(7).Trim()
            $p = Split-Path -Parent $gitdir
            $p = Split-Path -Parent $p
            $mainRoot = Split-Path -Parent $p
        }
    }
    if (-not $mainRoot) { return $null }
    return Join-Path (Split-Path -Parent $mainRoot) 'OpenForgeSelfPluginUpdates'
}

function Test-PluginPackageRelExcluded([string] $relative) {
    # AgentHub 的 RuntimeWorker 源码与生产依赖（2026-12-05 用户立：随包构建分发，不在线安装）
    # 随包分发，不按通用 src 规则剥除；node_modules 仅 RuntimeWorker 下的放行
    if ($relative -like 'RuntimeWorker/src/*' -or $relative -like 'RuntimeWorker\src\*') { return $false }
    if ($relative -like 'RuntimeWorker/dist/*' -or $relative -like 'RuntimeWorker\dist\*') { return $false }
    if ($relative -eq 'RuntimeWorker/package.json' -or $relative -eq 'RuntimeWorker\package.json') { return $false }
    if ($relative -eq 'RuntimeWorker/tsconfig.json' -or $relative -eq 'RuntimeWorker\tsconfig.json') { return $false }
    if ($relative -like 'RuntimeWorker/node_modules/*' -or $relative -like 'RuntimeWorker\node_modules\*') { return $false }
    foreach ($part in ($relative -split '[\\/]')) {
        if ($part -in @('src', '.git', 'tests', '.forge', '.github')) { return $true }
        # RuntimeWorker 之外的 node_modules 一律剥除（通用防泄规则）
        if ($part -eq 'node_modules') { return $true }
    }
    if ($relative -like '*.forgeself-plugin') { return $true }
    return $false
}

function Test-HostSharedPackageFile([string] $pathOrName) {
    $name = [System.IO.Path]::GetFileName($pathOrName)
    if ([string]::IsNullOrWhiteSpace($name)) { return $false }
    $ext = [System.IO.Path]::GetExtension($name)
    if ($ext -ne '.dll' -and $ext -ne '.pdb') { return $false }
    if ($name -like 'ForgeSelf.*' -or $name -like 'NewLife.*') { return $true }
    # Microsoft.Extensions.* 默认按宿主共享剥除，但 AI 抽象包不在任何共享框架、宿主不提供
    # （MCP C# SDK 依赖 Microsoft.Extensions.AI.Abstractions；宿主缺它会导致插件加载失败、网关降级，
    #  2026-11-28 :51888 实测踩坑），故 AI 系列必须随插件打包。
    if ($name -like 'Microsoft.Extensions.AI*') { return $false }
    if ($name -like 'Microsoft.Extensions.*') { return $true }
    if ($name -eq 'XCode.dll' -or $name -eq 'XCode.pdb' -or $name -eq 'MX.dll' -or $name -eq 'MX.pdb') { return $true }
    return $false
}

if (-not $OutDir) {
    $OutDir = Join-Path (Join-Path $repoRoot 'artifacts') 'plugin-packages'
}

if (-not $Plugin -and -not $Source) { throw "Pass -Plugin or -Source" }

$csproj = if ($Source) {
    $found = @(Get-ChildItem -LiteralPath $Source -Filter *.csproj -File -ErrorAction SilentlyContinue)
    if ($found.Count -eq 0) {
        $srcRoot = Join-Path $Source 'src'
        if (Test-Path -LiteralPath $srcRoot) {
            $found = @(Get-ChildItem -LiteralPath $srcRoot -Filter *.csproj -File -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -notmatch '[\\/](tests|bin|obj)[\\/]' })
        }
    }
    if ($found.Count -eq 0) { throw "No csproj under -Source $Source" }
    $found[0].FullName
} else {
    Join-Path $repoRoot "Plugins/$Plugin/$Plugin.csproj"
}
$sourceManifest = if ($Source) { Join-Path $Source 'plugin.json' } else { Join-Path $repoRoot "Plugins/$Plugin/plugin.json" }

if (-not (Test-Path $csproj)) { throw "Plugin csproj not found: $csproj" }
if (-not (Test-Path $sourceManifest)) { throw "Plugin manifest not found: $sourceManifest" }

# Read source plugin.json (fields are PascalCase; use .NET API to avoid PS5.1 encoding pitfalls)
$jsonText = [System.IO.File]::ReadAllText($sourceManifest, [System.Text.Encoding]::UTF8)
try {
    $sourceJson = $jsonText | ConvertFrom-Json
    $sourceVersion = [string]$sourceJson.Version
    $sourceId      = [string]$sourceJson.Id
    $sourceEntry   = [string]$sourceJson.EntryAssembly
    $sourceName    = [string]$sourceJson.Name
} catch {
    throw "Failed to parse plugin.json as JSON: $_"
}
if ([string]::IsNullOrWhiteSpace($sourceEntry)) { $sourceEntry = "$(if ($Plugin) { $Plugin } else { 'Plugin' }).dll" }
if ([string]::IsNullOrWhiteSpace($sourceVersion)) { throw "plugin.json missing Version field" }

# Same rule as scripts/release/release-lib.ps1 Get-FullReleaseVersion: 3 segments gain a 10-digit timestamp.
$releaseVersion = $sourceVersion
if ($sourceVersion -match '^\d+\.\d+\.\d+$') {
    $releaseVersion = "$sourceVersion.$((Get-Date).ToString('yyMMddHHmm'))"
}

$safeName = if ([string]::IsNullOrWhiteSpace($sourceName)) { $sourceId } else { ($sourceName -replace '[^\w\.-]+', '') }
if ([string]::IsNullOrWhiteSpace($safeName)) { $safeName = $sourceId }
$pkgName = "$safeName-$releaseVersion.zip"
$pkgPath = Join-Path $OutDir $pkgName

Write-Host "==============================================================="
Write-Host "[package-plugin] Plugin:      $sourceId"
Write-Host "[package-plugin] Version:     $releaseVersion"
Write-Host "[package-plugin] Entry:       $sourceEntry"
Write-Host "[package-plugin] Package:     $pkgPath"
Write-Host "[package-plugin] DryRun:      $DryRun"
Write-Host "==============================================================="

# Idempotency: package already exists and -Force not set -> skip
if ((Test-Path $pkgPath) -and -not $Force) {
    Write-Host "[package-plugin] Package already exists and -Force not set: skip."
    Write-Host "[package-plugin] To overwrite, add -Force; to package a new version, bump Version in plugin.json and rerun."
    exit 0
}

if ($DryRun) { Write-Host "[package-plugin] DRY-RUN: would publish + zip to $pkgPath"; exit 0 }

# 1) dotnet publish plugin csproj
$publishTemp = Join-Path ([System.IO.Path]::GetTempPath()) ("plugin-package-pub-" + [Guid]::NewGuid().ToString('N'))
$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("plugin-package-stage-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $publishTemp | Out-Null
New-Item -ItemType Directory -Force -Path $staging | Out-Null

# 1.0) AgentHub RuntimeWorker 随包构建 + 生产依赖（2026-12-05 用户立：不在线安装，随打包一起）。
#      pnpm install 失败必须中止——绝不出「源码在、依赖没带上」的半成品包。
#      strict-dep-builds=false：pnpm 12 对已声明 --ignore-scripts 的安装仍会因
#      「Ignored build scripts」误报 ERR_PNPM_IGNORED_BUILDS（2026-12-06 实测），显式关掉。
$runtimeWorkerDir = Join-Path (Split-Path -Parent $csproj) 'RuntimeWorker'
if (Test-Path (Join-Path $runtimeWorkerDir 'package.json')) {
    Write-Host "[package-plugin] RuntimeWorker: pnpm install --prod (hoisted, ignore-scripts)"
    & pnpm --dir $runtimeWorkerDir install --prod --frozen-lockfile --config.node-linker=hoisted --ignore-scripts --config.strict-dep-builds=false
    if ($LASTEXITCODE -ne 0) { throw "RuntimeWorker pnpm install failed (exit=$LASTEXITCODE) - fail closed, no package produced" }
    # dist 由 csproj BuildRuntimeWorker target 在 publish 期间按需构建；此处硬校验兜底
    if (-not (Test-Path (Join-Path $runtimeWorkerDir 'dist\index.js'))) {
        throw "RuntimeWorker/dist/index.js missing after publish - source/build desync, fail closed"
    }
    $oarEntry = Join-Path $runtimeWorkerDir 'node_modules\@botiverse\oar\package.json'
    if (-not (Test-Path $oarEntry)) {
        throw "RuntimeWorker/node_modules missing @botiverse/oar - install incomplete, fail closed"
    }
    Write-Host "[package-plugin] RuntimeWorker: dist + prod node_modules verified"
}

Write-Host "[package-plugin] dotnet publish $Plugin ($Configuration) -> $publishTemp"
& dotnet publish $csproj -c $Configuration -o $publishTemp --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit=$LASTEXITCODE)" }

$entryPath = Join-Path $publishTemp $sourceEntry
if (-not (Test-Path $entryPath)) { throw "Published output missing entry DLL: $entryPath" }

# 宿主共享程序集及其 pdb、以及 Microsoft.Extensions.*：由宿主加载，不进插件包。
# 若拷进插件包，插件 ALC 会再加载一份副本 → IPlugin 等类型身份不一致 → 宿主启动即崩/插件无效。

# 2) Stage: plugin.json + entry DLL + deps (excl. host-shared) + web/dist
Copy-Item -LiteralPath $sourceManifest -Destination (Join-Path $staging 'plugin.json') -Force
$stagedManifest = Join-Path $staging 'plugin.json'
$manifestText = [System.IO.File]::ReadAllText($stagedManifest, [System.Text.Encoding]::UTF8)
$manifestText = [regex]::Replace($manifestText, '("Version"\s*:\s*")[^"]*"', ('${1}' + $releaseVersion + '"'))
$manifestText = [regex]::Replace($manifestText, '("version"\s*:\s*")[^"]*"', ('${1}' + $releaseVersion + '"'))
[System.IO.File]::WriteAllText($stagedManifest, $manifestText, [System.Text.UTF8Encoding]::new($false))

$sourceWebDist = if ($Source) { Join-Path $Source 'web/dist' } else { Join-Path (Join-Path (Join-Path (Join-Path $repoRoot 'Plugins') $Plugin) 'web') 'dist' }
if (Test-Path $sourceWebDist) {
    $webDest = Join-Path $staging (Join-Path 'web' 'dist')
    New-Item -ItemType Directory -Force -Path $webDest | Out-Null
    Copy-Item -Path (Join-Path $sourceWebDist '*') -Destination $webDest -Recurse -Force
    Write-Host "[package-plugin] Web assets staged from: $sourceWebDist"
}
else {
    Write-Host "[package-plugin] No web/dist dir: plugin ships backend only (skip)."
}

# 2.1) RuntimeWorker 生产 node_modules：publish 不带 node_modules（csproj 未列），从源码目录补拷。
#      hoisted 扁平树（无符号链接）可直接复制；zip 解压后即用，安装侧零 npm 步骤。
#      用 robocopy 而非 Copy-Item：万级硬链接小文件的递归拷贝 Copy-Item 偶发
#      「Could not find file」中断（2026-12-05 实测，22/32 文件即断）；robocopy 自带重试。
if (Test-Path (Join-Path $runtimeWorkerDir 'node_modules')) {
    $nmDest = Join-Path $staging (Join-Path 'RuntimeWorker' 'node_modules')
    & robocopy (Join-Path $runtimeWorkerDir 'node_modules') $nmDest '/E' '/NFL' '/NDL' '/NJH' '/NP' '/R:3' '/W:1' | Out-Null
    # robocopy 退出码 0-7 均为成功（1=有文件拷贝）；>=8 才是失败
    if ($LASTEXITCODE -ge 8) { throw "RuntimeWorker node_modules robocopy failed (exit=$LASTEXITCODE)" }
    Write-Host "[package-plugin] RuntimeWorker node_modules staged (robocopy exit=$LASTEXITCODE)"
}

Get-ChildItem -LiteralPath $publishTemp -File | Where-Object { -not (Test-HostSharedPackageFile $_.Name) -and -not (Test-PluginPackageRelExcluded $_.Name) } | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $staging -Force
}
Get-ChildItem -LiteralPath $publishTemp -Directory | ForEach-Object {
    Get-ChildItem -LiteralPath $_.FullName -File -Recurse | Where-Object { -not (Test-HostSharedPackageFile $_.Name) } | ForEach-Object {
        $rel = $_.FullName.Substring($publishTemp.Length).TrimStart('\', '/')
        if (Test-PluginPackageRelExcluded $rel) { return }
        $target = Join-Path $staging $rel
        $targetDir = [System.IO.Path]::GetDirectoryName($target)
        if (-not (Test-Path $targetDir)) { New-Item -ItemType Directory -Force -Path $targetDir | Out-Null }
        Copy-Item -LiteralPath $_.FullName -Destination $target -Force
    }
}

# 3) Zip package. Host only accepts .zip.
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
if (Test-Path $pkgPath) { Remove-Item -LiteralPath $pkgPath -Force }
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $pkgPath -CompressionLevel Optimal

# 4) Verify + hash. Fail closed if host-shared files, source, or the retired extension slipped in.
if (-not (Test-Path $pkgPath)) { throw "Package not produced: $pkgPath" }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$opened = [System.IO.Compression.ZipFile]::OpenRead($pkgPath)
try {
    $names = @($opened.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
    # RuntimeWorker/node_modules 内是第三方依赖自带的 .github/tests/src 等目录，属依赖本体，不按仓库 hygiene 判
    $nmPrefix = 'RuntimeWorker/node_modules/'
    $bad = @($names | Where-Object {
        $_ -notlike "$nmPrefix*" -and (
            $_ -match '(^|/)(\.git|tests|\.forge|\.github)(/|$)' -or
            $_ -like '*.forgeself-plugin' -or
            (Test-HostSharedPackageFile ([System.IO.Path]::GetFileName($_)))
        )
    })
    # RuntimeWorker/src 与 dist（随包构建分发的源码+产物）允许；其余顶层/嵌套 src 目录仍禁止入包
    $bad += @($names | Where-Object {
        $_ -match '(^|/)src(/|$)' -and
        $_ -notmatch '(^|/)RuntimeWorker/src(/|$)' -and
        $_ -notlike "$nmPrefix*"
    })
    if ($bad.Count -gt 0) { throw "Package hygiene failed: $($bad -join ', ')" }
    # AgentHub 随包构建硬校验：RuntimeWorker 必须带 dist/index.js 与 oar 依赖，缺任一 = 源码/产物脱节
    if ($names | Where-Object { $_ -eq 'RuntimeWorker/src/index.ts' }) {
        if (-not ($names | Where-Object { $_ -eq 'RuntimeWorker/dist/index.js' })) {
            throw "Package contains RuntimeWorker source but NOT dist/index.js - build desync, fail closed"
        }
        if (-not ($names | Where-Object { $_ -like 'RuntimeWorker/node_modules/@botiverse/oar/*' -or $_ -like 'RuntimeWorker/node_modules/@botiverse/oar/**' })) {
            throw "Package contains RuntimeWorker source but NOT @botiverse/oar node_modules - fail closed"
        }
        Write-Host "[package-plugin] RuntimeWorker bundle verified: dist/index.js + @botiverse/oar present"
    }
    Write-Host "[package-plugin] Zip entries:"
    $names | ForEach-Object { Write-Host "  $_" }
}
finally { $opened.Dispose() }
$hash = (Get-FileHash -LiteralPath $pkgPath -Algorithm SHA256).Hash
Write-Host "[package-plugin] Package OK: $pkgPath"
Write-Host "[package-plugin] SHA256: $hash"

# cleanup temp dirs
Remove-Item -LiteralPath $publishTemp -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue

# 5) Deliver: 统一交付目录（默认主仓根上级 OpenForgeSelfPluginUpdates；worktree 打包同样落到主仓侧该目录）。
#    复制失败只告警不失败：本地 artifacts 副本仍在（回滚点）。
$deliveryDir = Get-PluginPackageDeliveryDir $repoRoot
if ($deliveryDir) {
    try {
        New-Item -ItemType Directory -Force -Path $deliveryDir | Out-Null
        Copy-Item -LiteralPath $pkgPath -Destination $deliveryDir -Force
        Write-Host "[package-plugin] Delivered: $(Join-Path $deliveryDir (Split-Path -Leaf $pkgPath))"
    }
    catch {
        Write-Warning "[package-plugin] Delivery copy failed (local package kept): $($_.Exception.Message)"
    }
}

Write-Host ""
Write-Host "Next steps: put this .zip into the plugin update source directory."
Write-Host "The host scans *.zip only. .forgeself-plugin is retired."
exit 0
