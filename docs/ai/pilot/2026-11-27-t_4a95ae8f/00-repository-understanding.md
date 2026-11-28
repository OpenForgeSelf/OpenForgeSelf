# 00 Repository Understanding — t_4a95ae8f（0号卡：AGENTS.md 收敛 + 命令契约实测）

## 仓库定位
OpenForgeSelf（铸己匣）：.NET 10 桌面宿主 + 插件化 AI Agent 平台。解决方案 `ForgeSelf.slnx` 实测 27 工程。

## 分层实况（2026-11-27 逐 csproj 实测 ProjectReference）
- `ForgeSelf.Core` → 无内部引用（最底层）
- `ForgeSelf.Abstractions` → Core（Abstractions 并非最底层，卡面枚举顺序与实况不符，以实况为准）
- `ForgeSelf.Host` → Abstractions（唯一）
- `ForgeSelf.Api` → Host + Core + Abstractions（Plugins/* 与 UpdateAgent 均为 `ReferenceOutputAssembly=false` 构建顺序引用）
- `ForgeSelf.Bootstrapper` → 零内部引用（Exe 根启动器，动态加载）；`ForgeSelf.UpdateAgent` → 零内部引用
- `ForgeSelf.Tray` → Host；插件 `Plugins/<X>` → Core + Abstractions（20 个插件一致）
- 测试工程：Abstractions.Tests(46)/Core.Tests(40)/Tray.Tests(19)/Api.Tests(4072)/SmartTerminal.Tests(48，链接编译)/DbAdminTests(174，链接编译) 全部在 slnx；AIAgent.Tests 不在 slnx

## 命令体系实况
- 后端：`dotnet test ForgeSelf.slnx --nologo`（实测 4399 用例/38 红/23m4s）；`dotnet build ForgeSelf.slnx --nologo`（exit 0/0 错误/1847 存量警告/47.6s）
- 前端：pnpm 10.13.1 + Node ≥20；`ForgeSelf.Web/package.json` scripts 含 lint(eslint)/check(vue-tsc+eslint+组件规范)
- pwsh 轨道：`scripts/run-gates.ps1` 等，按仓库铁律 L199 重定向读日志正文判结果
- `build.ps1` = 打包发布链（有 publish/ 副作用），不纳入四命令契约
- 无 .editorconfig、无 global.json（SDK 11.0.100）；`dotnet format --verify-no-changes` 与 `--whitespace` 口径均 exit 2（存量格式违规，lint 契约不可用 dotnet format）

## 门禁体系实况
- 共享 `.git/hooks/`：pre-commit 五道门 + commit-msg 要求 `Pilot:` trailer（非豁免文件触发）
- `scripts/verify-pilot-artifacts.ps1`：00-07 八件 + 02≥5 节 + 04 头部块（risk/expected_files/feature/rollback）+ AC 覆盖 + Interaction 声明
- 豁免白名单（pilot-exemption-allowlist.json）：.gitignore、docs/**、README*、根 *.md、allowlist 自身 → AGENTS.md / docs/adr / docs/ai/pilot 豁免 Pilot trailer；`scripts/check-agents-md.sh` 不豁免

## 本地文件约定
- `.forgeself/` 与 `/TODO.md` 均 gitignore（本机活队列，不入库）；工作日记 `.forgeself/memory/YYYY-MM-DD.md`
- 本卡工作区：worktree `.worktrees/t_4a95ae8f`（仓库主克隆同级目录下），分支 `forge-self/t_4a95ae8f-0-agents.md`
