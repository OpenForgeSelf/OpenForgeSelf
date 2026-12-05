# 05 证据（2026-12-05）

来源等级标注：Verified = 本卡命令输出/日志正文/实测画面直接摘录；Recorded = 本卡改造当时实测、
事后补记。本卡证据全部为 Verified（当轮真执行，日志留档 `.temp/release-final3.log`、
`.temp/bf-test.log`）。

## 1. 包装脚本行为验证（pnpm run release）（Verified，命令真执行 + 日志摘录）

| 场景 | 命令 | 结果 |
|---|---|---|
| 帮助 | `pnpm run release --help` | 输出用法说明，exit 0 |
| 无参 = 缺省版本真打包 | `pnpm run release` | `release-local: Version=2.4.22 -> release=2.4.22.2612051031`，`ALL DONE in 92s`，exit 0 |
| 缺省版本解析 | 同上日志 | `version line from ForgeSelf.Api.csproj (VersionPrefix) = 2.4.22`（读 csproj 版本行，不手填） |
| 附加参数透传 | `pnpm run release -- -MinFreeGB 9999` | 磁盘水位闸门按 9999GB 触发中止（参数到达 PS 脚本） |
| 显式版本 | `pnpm run release 2.4.99 -- -MinFreeGB 9999` | 日志含 `2.4.99`（透传成功） |
| 中途无参 bug | 首版把「无参」当帮助 | 修复：仅 `-h/--help` 显式传入才显示帮助；无参 = 直接打包 |

## 2. 发布链缺陷的复现与修复证据（Verified，失败/成功日志正文摘录）

**复现**（bump 版本后首跑，触发缓存 miss）：

```
--- plugin-web/AIAgent : ...\Plugins\AIAgent\web
Error: ERR_PNPM_RECURSIVE_EXEC_FIRST_FAIL
  × Command "build" not found
Exception: pnpm build (plugin-web/AIAgent) failed with exit code 1
```

根因链：`bdb844ff`（12-03）删 14 个插件 `build` 脚本 → `build-frontend.ps1` 仍跑 `pnpm build` →
只有 AgentHub 幸免（该提交对它只加了 test 行）。此前 manifest 记录（12-01/12-02）与
package.json 版本相等恒 `[skip]`，缺陷被掩盖；本批 bump 后缓存 miss 当场暴露。

**修复后**（`Invoke-PluginWebBuild` 出树通道）：删 `artifacts/frontend-build-versions.json`
强制全量重建，15 个插件 dist 全部重建成功（.temp/bf-test.log，exit 0），
dist mtime 全部落在本批时间窗（10:23–10:29）。

**附带修复**：宿主 `ForgeSelf.Web/package.json` 12-03 声明 `@xterm/xterm`+`@xterm/addon-fit`
但 node_modules 未装（12-03 后无人 install），SmartTerminal 出树构建
`Rollup failed to resolve import "@xterm/xterm"` → `pnpm -C ForgeSelf.Web install` 后构建通过，
xterm 代码内联进 dist（516KB）。

## 3. 版本 bump 后 dist 内容验证（Verified，特征串探针实测命中数）

| 插件 | 探针（来源批次） | 旧 dist | 新 dist |
|---|---|---|---|
| TodoTracker | `tt-filter-proj`（adb7b6fb 12-05 项目下拉） | 0 命中 | **1 命中** |
| AIAgent | `defaultAgentName` 语义 + 115697 字节（3d3bcaae 12-04） | 旧 114859 | **新 115697** |
| SmartTerminal | `通用助手`（3d3bcaae 12-04 default-agent-name） | 0 命中 | **1 命中**；xterm 内联（516KB） |

## 4. 终包验证 2.4.22.2612051031（Verified，SHA256 实算 + ZipFile 条目字节数）

```
../updates/OpenForgeSelf-2.4.22.2612051031-win-x64.zip  157,007,222 bytes
SHA256SUMS.txt: d2a78a6db3e1552de8aa9b0b3045fd9ec4da146436a64721a00b0289e2e08b6c
实算:           d2a78a6db3e1552de8aa9b0b3045fd9ec4da146436a64721a00b0289e2e08b6c  ✓ 逐字一致
签名段: [4/5] 签名 6 个文件，时间戳链 sectigo→digicert→globalsign→comodoca（-Sign 固定注入）
```

包内插件 dist 抽查（ZipFile 条目字节数 vs 本地重建产物）：

```
versions/2.4.22.2612051031/plugins/AIAgent/web/dist/index.js       | 115697  ✓
versions/2.4.22.2612051031/plugins/SmartTerminal/web/dist/index.js | 516622  ✓
versions/2.4.22.2612051031/plugins/TodoTracker/web/dist/index.js   | 105267  ✓
```

## 5. stash 事故记录（并行会话干扰，已恢复）

10:00 另一会话执行「外部文件改写保护」`git stash`，把本批当时工作树改动
（3 bump + SKILL.md + package.json + wrapper）收进 `stash@{0}`
（`bcace3e5 On main: pre-foreign-file-rewrite-protection`）。发现过程：重跑 release 时
三插件仍报旧版本 `[skip]` → `git stash list` 定位 → `git stash apply --index` 恢复
（先 `git checkout -- package.json` 解决同内容冲突）→ 验证 bump 全部回位 → drop stash。

## 6. 技能条文更新

`.agents/skills/plugin-development/SKILL.md`：
- 铁律 12d：改插件先 bump 两处版本（plugin.json + web/package.json），改码**前**做；
  附本次三插件实证与「为什么 web/package.json 必须动」（缓存判据只看它）。
- 维护闭环流程图加 `⓪ bump 版本`；步骤清单加 0.5；收尾步骤 6 加「别把 bump 留到收尾」。
