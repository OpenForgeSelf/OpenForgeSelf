# 05 · Evidence（轻量任务 · 证据等级 Verified = 本会话命令直读）

| # | 证据 | 结果 |
|---|---|---|
| E1 | pre-commit 首闸（2026-12-17 02:38Z 回执原文） | design:check PASS（style-tokens 468 vs 基线 2501，较基线减 2033；compliance a=170 vs 基线 a=209；image-mode-float 新增全透明浮层 0）；check:theme PASS（568 Element token；白名单 7 命名空间 + 39 独立 token）；commit-hygiene PASS（files=3 lines=7 hits=0）；engineering-rules PASS。FAIL 仅 Pilot 工件链缺失（豁免白名单外 3 文件 + 无 trailer）→ 提交被拒未落库 |
| E2 | git grep -n "btn-primary" -- Plugins/Sems/web/src/workbench/workbench.css | line 34 = `.wb .btn-primary{background:var(--el-color-primary);color:var(--primary-contrast, var(--el-bg-color));box-shadow:var(--el-box-shadow-lighter)}`（AC1 达成：不再是裸 --el-bg-color；line 30-33 附根因注释） |
| E3 | 出树构建（宿主 vite v6.4.3，§3.2 兜底） | exit 0；93 模块转换；style.css 145.97kB / index.js 228.14kB；built in 738ms；产物时间 2026-12-16 15:05:44+08:00 |
| E4 | dist/style.css 抽查（Select-String） | 命中 `color:var(--primary-contrast, var(--el-bg-color))`（AC3 达成：修复进构建产物） |
| E5 | pnpm run package:plugin Sems -Force（第二次，版本修正后） | exit 0；版本戳 1.6.2.2612171001；包条目 = plugin.json / Sems.dll / Sems.pdb / Sems.deps.json / web/dist/{index.js,style.css} / System.CodeDom.dll / System.Management.dll / runtimes；无宿主共享 DLL 泄入；Package OK |
| E6 | zip 内抽读（System.IO.Compression） | 包内 plugin.json Version = 1.6.2.2612171001；包内 style.css 修复串 = True（AC4 达成） |
| E7 | SHA256 双落点比对 | EFFE6DC43C743817AF0E6CD289175803A82CC15B3A7F8DEA37D541F8C68E808C；395806 B；artifacts/plugin-packages 与 OpenForgeSelfPluginUpdates 两份同哈希 |
| E8 | 版本 bump 落盘复核（写入协议） | plugin.json = 1.6.2（终端 WriteAllText + Select-String + read_file 三通道一致）；web/package.json = 1.6.2（write 回执 + read_file 一致） |

## 过程偏差（透明化）
- D1：write_file 通道对 plugin.json 版本行两次静默吞写（回执缺失、读回复核不变）→ 首次打包版本串错为 1.6.1.2612161510；改终端 PowerShell（UTF-8 无 BOM）写入并双通道复核后重打为 1.6.2.2612171001。
- D2：错误版本串旧 zip 两份（artifacts + 交付目录）清理触发人工审批（ap-6423c1d1b70a436395c9ff92e857d5ae，未获批未删）；误装风险零（版本判定 1.6.2 串更高）。
- D3：插件内 node_modules 残缺（vite 缺失）→ 按技能 §3.2 兜底走宿主树出树构建（包装配置 publicDir:false）。

## 未跑项（如实）
前端 lint / vitest / 冒烟 e2e / dotnet 全量未跑：改动面为 1 处 CSS 取值 + 2 处版本号，无逻辑变更；与本改动有交集的门禁已由 E1 四闸覆盖，构建与打包链路由 E3-E7 实证。