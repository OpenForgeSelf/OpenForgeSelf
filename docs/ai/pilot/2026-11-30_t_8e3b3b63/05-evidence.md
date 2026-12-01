# 05 Evidence — t_8e3b3b63

> 阶段：Stage 5｜每条证据可复制复跑（命令 + 关键输出）。日志均在执行机 /tmp（临时），关键数字已摘录。

## 定性证据链（修复前）

| # | 实验 | 命令要点 | 结果 | 来源等级 |
|---|---|---|---|---|
| E1 | 复现基线 | `pnpm --dir ForgeSelf.Web build` | exit 2，**1231 error TS**（TS2339×1080 / TS7006×146 / TS2307×4 / TS2305×1） | Verified |
| E2 | 隔离 + vue 可解析 | scratch 工程 paths 映射 vue | 真实 114KB DbAdminView.vue **0 错** → 文件无类型缺口 | Verified |
| E3 | 隔离 + vue 不可解析 | 同上去掉映射 | 45 错（TS7006×43 + TS2307），**无崩塌** | Verified |
| E4 | 崩塌单因子 | app 选项逐组二分 | `types:["vitest/globals"]` 可解析 + vue 不可解析 → **412 错崩塌**（`Property 'X' does not exist on type '{}'`） | Verified |
| E5 | -p vs -b 对照 | 同一 tsconfig.app.json | `-p`（app 单项目）**0 错**；`-b tsconfig.app.json` 单项目 **0 错**；`-b`（solution 四项目）615 错 | Verified |
| E6 | references 二分 | 临时 solution 文件 | `[app,node]`=0、`[app,e2e]`=0、**`[app,ct]`=615** → 翻转项 = ct program | Verified |
| E7 | 日志程序化 diff | python 对比 pre/post | pre-fix 615 唯一站点**每站点恰好 ×2**（app/ct 两 program 重复上报）；post-fix ×1，站点集合零增减 | Verified |

来源等级口径：Verified = 本 worktree 实跑命令 + 日志原文摘录；无 Inferred 项（全部结论有复跑证据）。

## 修复后验证

- **AC1** ✅：`pnpm --dir ForgeSelf.Web build` → **exit 0**，`grep -c "error TS" = 0`，vite `✓ built in 18.58s`。
- **AC3** ✅：`pnpm --dir ForgeSelf.Web lint` → **exit 0**（0 error）；`pnpm --dir ForgeSelf.Web test` → **exit 0**，`Test Files 133 passed (133) / Tests 1338 passed (1338)`。
- 中间态留痕：仅加 app paths（未加 ct）时 solution build 615 → 0 依赖 ct paths 同步修复，证明两 program 都需要映射。

## AC2 证据（定性 + ADR 落盘）

- **AC2** ✅：定性结论 = 工具链/配置问题（E2 证明文件无类型缺口；E4 证明崩塌双因子；E5/E6 证明 -b solution 与 ct program 参与度）。决策落盘：`docs/adr/0002-fix-web-build-vue-module-resolution.md`（Status: Proposed，含被否备选两案），索引已更新 `docs/adr/README.md`。

## 归属与基线对表

- 出向缩水：1231 个 build 红全部归零，归属 = 本卡修复 diff（tsconfig paths + e2e import），无删测试、无 skip，符合预注册对表算法（集合 diff 判责，出向须对应修复 diff）。
- `scripts/test-baseline.txt` 未登记 build 红（grep 无 vue-tsc/1231 条目），无需改基线文件。
