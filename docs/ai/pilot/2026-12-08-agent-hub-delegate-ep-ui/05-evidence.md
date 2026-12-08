# 05 Evidence — AgentHub 委派 EP 表单

> 阶段：Stage 7｜每项标注来源等级：Verified / Inferred / Unknown。

| AC | 结果 | 证据（来源等级） |
| --- | --- | --- |
| AC1 | Pass | `AgentHubView.vue` 委派 `ElSelect` + `listSharedProjects` `loadFailed`（Verified，2026-12-08） |
| AC2 | Pass | `imageModeModal.spec.ts` 断言 `.ok-ep-dialog`（Verified，2026-12-08） |
| AC3 | Pass | `pnpm -C Plugins/AgentHub/web test` → 58 passed（Verified，2026-12-08） |

命令（本 worktree，Verified）：

- `pnpm -C Plugins/AgentHub/web run build` → exit 0（2026-12-08）
- `pnpm -C Plugins/AgentHub/web test` → 5 files / 58 tests（2026-12-08）