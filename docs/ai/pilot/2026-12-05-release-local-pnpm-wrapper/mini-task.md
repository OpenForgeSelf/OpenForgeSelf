---
feature: 036
task_kind: chore
risk:
  level: L2
---

# Mini-Task：pnpm run release 一键宿主打包 + 修复统一依赖后插件构建通道

- **卡**：无看板卡；源自用户 2026-12-05 直接指令「加个脚本到 package.json … 方便执行」
  →「pnpm run release 即可直接打包宿主zip，改完测试下跑一跑」→「上面都搞完了先提交一把」
- **授权**：用户 2026-12-05 指令链
- **形态**：轻量工件链（mini-task.md + 05/06/07）

## Interaction Design

无界面交互（2026-10-30 规则声明）：本批纯工程链——CLI 包装脚本、发布链构建通道、
版本号 bump、技能文档。不改任何用户可见界面；使用方是开发者终端（`pnpm run release`
的命令行输出沿用 release-local.ps1 原有回显），无新增界面交互点。

## 背景与动机

1. 宿主打包命令 `pwsh scripts/release/release-local.ps1 -Sign …` 过长，用户要求
   `pnpm run release` 一键直达：缺省版本 + 签名，附加参数自动接上，重复参数外部优先。
2. 实跑暴露**发布链潜伏缺陷**：12-03 `bdb844ff`「插件前端依赖统一进宿主」删光了
   14 个插件的 `web/package.json` `build` 脚本，但发布链 `build-frontend.ps1` 仍跑
   `pnpm build`——此前全靠 12-01 构建缓存 `[skip]` 掩盖，一旦插件版本 bump
   （本批正是），发布链当场红 `Command "build" not found`。
3. 同时查明 TodoTracker/AIAgent/SmartTerminal 三插件 12-03~12-05 改码后均漏 bump
   `web/package.json` 版本 → dist 停在旧批（特征串探针证实），正是技能
   `build-frontend 缓存判据`条款描述的「改码不 bump 版本改动被静默吞掉」。

## 变更清单

| 文件 | 变更 |
|---|---|
| `package.json` | + `"release": "node scripts/release-local.cjs"` |
| `scripts/release-local.cjs`（新） | 包装：固定 `-Sign`，缺省版本/`-UpdateDir` 由 PS 脚本兜底，附加参数透传，重复参数外部优先，`--help` 支持 |
| `scripts/release/build-frontend.ps1` | 插件段新增 `Invoke-PluginWebBuild`：走 `scripts/build-plugin-web.ps1` 出树通道（宿主 vite），构建前 `pnpm install --dir ForgeSelf.Web` 补宿主依赖（`@xterm/xterm` 声明未装曾致 SmartTerminal 解析失败）；失败时重跑输出可见 |
| `Plugins/TodoTracker/web/package.json` | version 1.1.0 → **1.2.0**（破缓存 [skip]） |
| `Plugins/AIAgent/web/package.json` | version 1.3.0 → **1.4.0** |
| `Plugins/SmartTerminal/web/package.json` | version 2.0.0 → **2.2.0**（与 plugin.json 对齐） |
| `.agents/skills/plugin-development/SKILL.md` | 新增铁律 12d「改插件先 bump 版本」（plugin.json + web/package.json 两处，改码前做）；维护闭环加第 ⓪ 步；步骤 0.5；收尾步骤 6 补核对提示 |

## 验收标准

1. `pnpm run release` 无参真打包出 zip，SHA256 与 `SHA256SUMS.txt` 一致；
2. 包内三插件 dist 与本地重建产物字节一致（含 12-03~12-05 全部前端改动）；
3. 附加参数（`-SkipFrontend` / `-MinFreeGB 9999`）正确透传；
4. plugin-development 技能条文与实际流程一致。
