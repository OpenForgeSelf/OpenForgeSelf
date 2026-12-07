---
feature: none
task_kind: chore
risk:
  level: L1
---

# Mini-Task：dev-stack 就绪后默认打开浏览器并注入 #token=

- **卡**：无；用户 2026-12-07 本地 rebase 验证时要求「取 token 再打开」，并改 dev-stack 默认行为。
- **授权**：用户 2026-12-07 指令
- **形态**：轻量工件链（mini-task + 05/06/07）

## Interaction Design

无界面交互：仅改 `scripts/dev-stack.ps1` 开发者入口；浏览器 URL 与托盘 `#token=` 契约一致（`authInit.consumeTokenFromHash`）。

## 验收（AC）

- AC1：起栈成功且读到 ApiToken 时，状态文件含 `openUrl`，控制台打印「打开」行。
- AC2：默认调用系统浏览器打开 `openUrl`；`-NoOpen` 或 `FORGESELF_DEVSTACK_NO_OPEN=1` 不打开。
- AC3：`-OpenPath /agents` 生成 `…/agents#token=…`。