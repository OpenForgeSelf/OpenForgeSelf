# 07 最终报告（2026-12-05）

## 任务

用户指令链：① 加 `pnpm run release` 一键打包脚本（缺省版本+签名，参数透传，外部优先）
→ ② 实测跑通 → ③ 顺带检查三插件版本是否同步 bump → ④ 完善 plugin-development 技能
（改插件先 bump 版本）→ ⑤ 提交。

## 交付

1. **`pnpm run release` 一键宿主打包**（`scripts/release-local.cjs` 新增 + package.json 注册）
   - 无参 = csproj 版本行补时间码 + 固定 `-Sign` + 落 `../updates`
   - 附加参数透传；重复参数外部输入优先；`--help` 可用
2. **发布链缺陷修复**：`build-frontend.ps1` 插件段改走 `build-plugin-web.ps1` 出树通道，
   构建前补宿主 `pnpm install`。缺陷根因 = 12-03 依赖统一删插件 build 脚本未同步发布链，
   被构建缓存掩盖至今，本批 bump 版本后暴露。
3. **三插件版本补 bump**：TodoTracker 1.2.0 / AIAgent 1.4.0 / SmartTerminal 2.2.0
   （web/package.json），使 12-03~12-05 积压前端改动（PTY 终端 / 助手驱动终端 /
   项目下拉）真正进包。
4. **技能回流**：plugin-development 铁律 12d「改插件先 bump 版本」+ 维护闭环 ⓪ 步。

## 验证结论

- 真打包 2.4.22.2612051031：92s 完成，SHA256 与 SHA256SUMS 逐字一致，
  包内三插件 dist 字节数与本地重建产物一致，签名段 6 文件时间戳链正常。
- 全部证据见 05-evidence.md；审查结论见 06-review.md。

## 状态

COMPLETED（用户动线成本 = 1 步：`pnpm run release`；无不可达入口）。

## 遗留

- 工作树尚有不属本批的 `.gitignore` 改动与空壳 `Plugins/AIAgent/web/pnpm-lock.yaml`
  （见 06 R5/R6），归属用户处置。
- 发布后的运行实例只读复验待用户在页面点「检查更新 → 下载 → 重启并更新」后进行。
