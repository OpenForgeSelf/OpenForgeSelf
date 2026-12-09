# Final Report — 工具调用目的 `_purpose` 审计

## Summary

审计链路补齐「为什么调」维度：所有工具参数 schema 单源注入可选 `_purpose`（一句话调用目的），执行前剥离不透传，随 `tool/call` 日志、投影轨迹、`ToolExecution.Purpose` 落库，前端工具卡展开可见「目的」节。

## Validation

- AC1 ✓：build 0 错误。
- AC2 ✓：Abstractions 15 + Api 6 新用例全绿。
- AC3 ✓：受影响面回归 80 全绿。
- AC4 ✓：AIAgent web vitest 311 全绿；lint 0 error。
- AC5 ✓：剥离/落库断言通过（详见 05-evidence.md）。

## Review

06-review.md 结论 APPROVED（L1，兼容性新增，审计与执行解耦）。

## 遗留

- 全量 `dotnet test` 基线对表未跑（约 23 分钟），建议下次全量批顺带判责（已回写 TODO.md）。
- 历史旧会话无 `_purpose`（生效只对新调用），属预期。
