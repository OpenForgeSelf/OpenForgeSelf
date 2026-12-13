#!/usr/bin/env pwsh
<#
.SYNOPSIS
  插件构建产物体积守卫：任一 Plugins/<X>/bin/<cfg>/<tfm> 的文件数超阈值即红。
.DESCRIPTION
  背景（2026-12-13 P0）：AgentHub.csproj 的 StageRuntimeWorkerDeps 把 RuntimeWorker/node_modules/**
  整棵拷进构建产物（95,539 文件 / 541 MB），dev 宿主 shadow-copy 装载期要「全量枚举 + 逐文件 SHA256 +
  全量复制」→ 启动被拖成 ~10.5 分钟，宿主走不到绑定端口（不是死锁，是同步 IO 忙等）。
  本脚本是该缺陷的「类级防复发」守卫：下一个插件一旦也 stage 前端依赖树，立即报红，
  而不是让开发者再等 10 分钟才发现。
  判据用<b>文件数</b>而非字节数：字节数会被单个大二进制带偏（BrowserUse 的 .playwright/node.exe 单文件 88 MB），
  而 shadow 拷贝耗时的主因是文件数（实测 ~178 文件/s → 95,539 文件 ≈ 10.5 分钟）。
  与 dev-only shadow copy 相互独立：本脚本对 Production / 发布链同样有效（发布链也整树 stage 插件 bin）。
.EXAMPLE
  pwsh -NoProfile -File scripts/check-plugin-bin-size.ps1
  pwsh -NoProfile -File scripts/check-plugin-bin-size.ps1 -MaxFiles 500
#>
[CmdletBinding()]
param(
    # 单个构建输出目录（bin/<cfg>/<tfm>）允许的最大文件数。
    [int]$MaxFiles = 2000,
    # 插件根目录覆盖（默认 <repo>/Plugins）；用于对某个子集做体检。
    [string]$PluginsRoot = ''
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $PluginsRoot) { $PluginsRoot = Join-Path $repoRoot 'Plugins' }
if (-not (Test-Path -LiteralPath $PluginsRoot -PathType Container)) {
    Write-Host "[check-plugin-bin-size] 插件根不存在，跳过：$PluginsRoot"
    exit 0
}

# 数文件（超过上限即提前返回 —— AgentHub 那种 10 万级目录 1 秒内就能判红，不必全量遍历）
function Count-Files([string]$Dir, [int]$Limit) {
    $count = 0
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($Dir)
    while ($stack.Count -gt 0) {
        $d = $stack.Pop()
        try {
            foreach ($f in [System.IO.Directory]::EnumerateFiles($d)) {
                $count++
                if ($count -gt $Limit) { return $count }
            }
            foreach ($s in [System.IO.Directory]::EnumerateDirectories($d)) { $stack.Push($s) }
        } catch { }
    }
    return $count
}

# 列出该输出目录下「文件数最多的一级子目录」——告警时直接告诉开发者是哪棵子树爆了
function Get-TopDirs([string]$Dir, [int]$Top = 3) {
    $rows = @()
    try {
        foreach ($sub in [System.IO.Directory]::EnumerateDirectories($Dir)) {
            $rows += [pscustomobject]@{ Name = [System.IO.Path]::GetFileName($sub); Files = (Count-Files $sub $MaxFiles) }
        }
    } catch { }
    return $rows | Sort-Object Files -Descending | Select-Object -First $Top
}

$violations = New-Object System.Collections.Generic.List[string]
$checked = 0
Write-Host "[check-plugin-bin-size] 插件根：$PluginsRoot"
Write-Host "[check-plugin-bin-size] 阈值：单个 bin/<cfg>/<tfm> 最多 $MaxFiles 个文件"

foreach ($plugin in Get-ChildItem -LiteralPath $PluginsRoot -Directory -ErrorAction SilentlyContinue) {
    $bin = Join-Path $plugin.FullName 'bin'
    if (-not (Test-Path -LiteralPath $bin -PathType Container)) { continue }

    foreach ($cfg in Get-ChildItem -LiteralPath $bin -Directory -ErrorAction SilentlyContinue) {
        foreach ($tfm in Get-ChildItem -LiteralPath $cfg.FullName -Directory -ErrorAction SilentlyContinue) {
            $checked++
            $n = Count-Files $tfm.FullName $MaxFiles
            $rel = $tfm.FullName.Substring($repoRoot.Length + 1).Replace('\', '/')
            if ($n -gt $MaxFiles) {
                Write-Host "[check-plugin-bin-size] RED  $rel  文件数 > $MaxFiles（实测计数已提前终止）"
                foreach ($row in (Get-TopDirs $tfm.FullName)) {
                    Write-Host ("[check-plugin-bin-size]      子目录 {0}/  文件数 {1}" -f $row.Name, $row.Files)
                }
                $violations.Add("$rel（> $MaxFiles 文件）")
            } else {
                Write-Host ("[check-plugin-bin-size] ok   {0}  文件数 {1}" -f $rel, $n)
            }
        }
    }
}

Write-Host ''
if ($violations.Count) {
    Write-Host "[check-plugin-bin-size] FAIL：$($violations.Count) 个构建输出目录文件数超阈值（> $MaxFiles）："
    $violations | ForEach-Object { Write-Host "  - $_" }
    Write-Host "[check-plugin-bin-size] 处置：构建产物不得整树 stage 前端依赖树（node_modules 等）；"
    Write-Host "[check-plugin-bin-size]       依赖走发布/打包链安装，别进 bin（否则 dev shadow 装载会按文件数线性拖慢宿主启动）。"
    exit 1
}
Write-Host "[check-plugin-bin-size] OK：$checked 个构建输出目录全部在 $MaxFiles 文件以内"
exit 0
