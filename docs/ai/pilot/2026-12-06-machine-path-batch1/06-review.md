# Review — 2026-12-06-machine-path-batch1

## 结论

APPROVED（L1 轻量批，自评通过；证据见 05-evidence.md）。

## 审查点

1. **语义等价**：host-api-token.ts 默认回退路径由硬编码改为 `${USERPROFILE ?? HOME}` 派生，指同一用户主目录；显式 `FORGE_SETTING_CONFIG` / `E2E_FORGESETTING_CONFIG` 优先级不变。
2. **门禁合规**：-Staged 全绿；改写均落在棘轮存量行，无新增行命中。
3. **范围克制**：仅 5 个非证据区文件；pilot/troubleshooting 证据区存量未顺手扩大，留待后续批次拍板。
