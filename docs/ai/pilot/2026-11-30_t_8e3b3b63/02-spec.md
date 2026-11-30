# 02 Spec — t_8e3b3b63

> 阶段：Stage 2｜可验证的验收口径。

## Interaction Design

无界面交互：本卡为构建工具链配置修复（tsconfig paths）+ 一处 e2e spec import 代码错，不涉及任何 UI/交互变更。

## 验收标准（AC）

- **AC1**：`pnpm --dir ForgeSelf.Web build` exit 0（全仓 build 恢复绿，1231 → 0）。
- **AC2**：若定性为工具链/配置问题，修复方案落盘 ADR 短评（根因 + 为何这样修），交 review 复核。
- **AC3**：`pnpm --dir ForgeSelf.Web lint` 与 `pnpm --dir ForgeSelf.Web test` 保持 exit 0（不引入新红）。

## 定性假设（待验证，fe 初判）

vue-tsc 2.2.12 `-b` project-references 对 Plugins 两个 ~11 万字节大 SFC 的 setup 绑定推断丢失，环境性/基线性问题。**须先隔离复现归因，不得按此假设直接动代码。**

## 验证命令

```
pnpm --dir ForgeSelf.Web build    # AC1
pnpm --dir ForgeSelf.Web lint     # AC3
pnpm --dir ForgeSelf.Web test     # AC3
```

## 风险与回滚

- 风险 L1：仅类型层解析配置 + 一行 import，无运行时行为变化；最坏情形 = build 仍红，回滚 = `git revert <commit>`。
- 影响面：app/ct 两 program 内所有 `vue` 导入解析路径（结果与原先宿主代码解析结果同一路径，仅插件源码从失败变为成功）。
