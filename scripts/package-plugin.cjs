#!/usr/bin/env node
// npm/pnpm 友好包装：scripts/package-plugin.ps1 只接受 PascalCase 插件目录名，
// 本脚本额外支持传 kebab 运行时 id（plugin.json 的 Id），二者都归一到目录名后转发。
// 其余参数原样透传给 package-plugin.ps1（如 -Force / -DryRun / -Configuration Release / -OutDir <dir>）。
//
// 用法：
//   pnpm run package:plugin SmartTerminal
//   pnpm run package:plugin smart-terminal -Force
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const repoRoot = path.resolve(__dirname, '..');
const pluginsDir = path.join(repoRoot, 'Plugins');
const psScript = path.join(__dirname, 'package-plugin.ps1');

function readJsonSafe(file) {
  try {
    // 去 BOM：plugin.json 可能带 UTF-8 BOM，JSON.parse 会抛错
    const text = fs.readFileSync(file, 'utf8').replace(/^/, '');
    return JSON.parse(text);
  } catch {
    return null;
  }
}

function listPluginDirs() {
  if (!fs.existsSync(pluginsDir)) return [];
  return fs
    .readdirSync(pluginsDir, { withFileTypes: true })
    .filter((d) => d.isDirectory())
    .map((d) => d.name);
}

// 把用户输入（PascalCase 目录名 或 kebab id）解析成 Plugins/ 下真实目录名。
function resolvePluginDir(name) {
  const dirs = listPluginDirs();
  const lower = name.toLowerCase();
  // 1) 目录名精确匹配（大小写不敏感）→ 覆盖 PascalCase 输入
  const byDir = dirs.find((d) => d.toLowerCase() === lower);
  if (byDir && fs.existsSync(path.join(pluginsDir, byDir, byDir + '.csproj'))) return byDir;
  // 2) 扫各 plugin.json 的 Id 匹配 → 覆盖 kebab 输入
  for (const d of dirs) {
    const mf = path.join(pluginsDir, d, 'plugin.json');
    if (!fs.existsSync(mf)) continue;
    const j = readJsonSafe(mf);
    const id = String((j && (j.Id || j.id)) || '').toLowerCase();
    if (id && id === lower) return d;
  }
  // 3) 兜底：目录名匹配（无 csproj 也让 PS 抛它自己的错误）
  return byDir || null;
}

const argv = process.argv.slice(2);
if (argv.length === 0 || argv[0] === '-h' || argv[0] === '--help') {
  console.log(
    'Usage: pnpm run package:plugin <plugin-dir-PascalCase | plugin-id-kebab> [flags forwarded to package-plugin.ps1]\n' +
      '  e.g. pnpm run package:plugin SmartTerminal\n' +
      '       pnpm run package:plugin smart-terminal -Force\n' +
      'Flags: -Force -DryRun -Configuration <Debug|Release> -OutDir <dir> -Source <dir>'
  );
  process.exit(argv.length === 0 ? 1 : 0);
}

const wanted = argv[0];
const rest = argv.slice(1);

const dir = resolvePluginDir(wanted);
if (!dir) {
  console.error(`[package:plugin] 无法把 "${wanted}" 解析为 Plugins/<Dir>（已尝试目录名与各 plugin.json 的 Id）。`);
  console.error(`可用插件目录：${listPluginDirs().join(', ') || '(未找到 Plugins 目录)'}`);
  process.exit(2);
}
if (dir.toLowerCase() !== wanted.toLowerCase()) {
  console.log(`[package:plugin] 解析：${wanted} -> Plugins/${dir}`);
}

const child = spawnSync(
  'pwsh',
  ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', psScript, '-Plugin', dir, ...rest],
  { stdio: 'inherit', cwd: repoRoot }
);

if (child.error) {
  console.error('[package:plugin] 启动 pwsh 失败：', child.error.message);
  console.error('仓库铁律要求 pwsh(7.x)，禁用 powershell(5.1)；确认 pwsh 在 PATH 上。');
  process.exit(1);
}
process.exit(child.status == null ? 1 : child.status);
