#!/usr/bin/env node
// pnpm 友好包装：pnpm run release = 本地打包宿主 zip（默认版本 + 签名）。
// 等价于 pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/release/release-local.ps1 -Sign
// - 缺省版本：release-local.ps1 自己读 ForgeSelf.Api.csproj 版本行补时间码（2026-10-30 起）。
// - 缺省 -UpdateDir：release-local.ps1 自己落到 ../updates（项目上级，运行实例设置页配好的更新源）。
// - 附加参数原样透传；与包装层固定的参数重复时，外面输入的优先（如 -SkipFrontend / -MinFreeGB 9999）。
// 用法：
//   pnpm run release                        # csproj 版本 + 时间码，签好名，落 ../updates
//   pnpm run release 2.3.0                  # 显式三段号
//   pnpm run release -- -SkipFrontend       # 附加开关
//   pnpm run release -- -MinFreeGB 9999     # 覆盖任意 PS 参数（外部输入优先）
const { spawnSync } = require('child_process');
const path = require('path');

const repoRoot = path.resolve(__dirname, '..');
const psScript = path.join(repoRoot, 'scripts', 'release', 'release-local.ps1');

const argv = process.argv.slice(2);
const raw = argv.filter((a) => a !== '--');
if (raw.length > 0 && (raw[0] === '-h' || raw[0] === '--help')) {
  console.log(
    'Usage: pnpm run release [version] [-- <extra flags forwarded to release-local.ps1>]\n' +
      '  e.g. pnpm run release\n' +
      '       pnpm run release 2.3.0\n' +
      '       pnpm run release -- -SkipFrontend\n' +
      '       pnpm run release -- -MinFreeGB 9999\n' +
      'Defaults: -Sign always on; version falls back to ForgeSelf.Api.csproj version line\n' +
      '(3-part + yyMMddHHmm timecode); -UpdateDir falls back to ../updates.\n' +
      'Extra flags win over wrapper defaults when repeated.'
  );
  process.exit(0);
}

// 包装层固定注入的参数；用户在外部再传同名参数时以用户的为准。
const defaults = ['-Sign'];
const userFlags = new Set(
  raw
    .filter((a) => a.startsWith('-'))
    .map((a) => a.replace(/^-[a-z]+:*/i, '-').split(':')[0].split('=')[0].toLowerCase())
);
// 开关参数只有布尔形态，缺省注入后如果用户也传了同一个开关，PowerShell 重复 switch 无害，
// 但按"外部优先"的约定：同名直接去重，不再注入默认值。
const dedupedDefaults = defaults.filter((d) => !userFlags.has(d.toLowerCase()));

const pwshArgs = ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', psScript, ...dedupedDefaults, ...raw];
const result = spawnSync('pwsh', pwshArgs, { stdio: 'inherit' });

if (result.error) {
  console.error(`[release-local.cjs] failed to launch pwsh: ${result.error.message}`);
  process.exit(1);
}
process.exit(result.status ?? 1);
