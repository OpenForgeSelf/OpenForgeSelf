# 05 证据 — agenthub-ci-worker-auto-install

## Verified（实测来源：CI 日志 API 直取 + 本机命令直跑，exit code + 输出正文）

## E1 失败现场（CI run 48754721849，job 149879115664，日志行 803-809）

```
[AgentHub] RuntimeWorker TS 源码有变更（或产物缺失），执行 pnpm run build
> tsc -p tsconfig.json
'tsc' is not recognized as an internal or external command,
operable program or batch file.
WARN  Local package.json exists, but node_modules missing, did you mean to install?
AgentHub.csproj(107,5): error : RuntimeWorker 构建失败（pnpm run build exit=1）
```

结论：failure（构建 5 分钟即止，Release/publish-release 步骤未执行）。

## E2 根因链（逐环实证）

1. `git check-ignore Plugins/AgentHub/RuntimeWorker/dist/index.js` → 命中 gitignore → CI 无 dist。
2. csproj target `BuildRuntimeWorker`：Outputs=`RuntimeWorker\dist\index.js` 不存在 → target 必执行。
3. target 内直接 `pnpm run build`，无任何 install 前置 → fresh checkout 无 node_modules → tsc 缺失。
4. 全仓 csproj grep：`pnpm run build` 仅 AgentHub 一处（其余插件前端走 build-frontend.ps1 统一链，不受影响）。

## E3 修复内容（AgentHub.csproj）

- BuildRuntimeWorker 内 build 前新增条件 Exec：`!Exists('RuntimeWorker\node_modules\typescript\package.json')` → `pnpm install --frozen-lockfile`。
- install exit≠0 → Error（不出包语义与 build 失败一致）。

## E4 本地冒烟（修复后）

- `dotnet build Plugins/AgentHub/AgentHub.csproj --nologo` → exit 0，0 错误（161 存量警告不变）。
- 本地 node_modules\typescript 在位 → install 分支跳过，dist 未过期 → target skip，行为与改前一致。

## E5 CI 终判（重打 tag 后回填）

- 新 Release run：PASS（见 07-final-report 回填行）。
