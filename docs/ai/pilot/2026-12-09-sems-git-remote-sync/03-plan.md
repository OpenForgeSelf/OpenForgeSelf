# 03 · 计划 — sems Git 远端同步

## 步骤（Loop Engineering）

1. **后端契约**：`GitStatusData` 加 upstream/ahead/behind；`ParseHeader` 解析 branch.upstream / branch.ab。
2. **后端服务**：新建 `GitRemoteService.cs`（接口 + 服务 + 错误分类），注入 `IGitStatusService` 回读状态；`Execute` 沿用 GitBranchService 同型（env 注入 + 超时覆盖参数）。
3. **端点与注册**：ProjectsController 三端点 + SemsPlugin AddScoped。
4. **后端单测**：头解析（有/无上游/detached）、GitRemoteErrors 分类表、push 两步逻辑（fake 进程难做 → 两步逻辑抽纯函数 `NextPushArgs(stderr)` 可直测）。
5. **前端**：gitApi.ts 类型 + fetch/push/pull 封装；ProjectGitView.vue 徽标 + 按钮 + 确认；gitApi.spec.ts 扩展。
6. **验证**：`dotnet build` → Sems 测试子集 → `pnpm -C Plugins/Sems/web test` → lint → 基线对表。
7. **收尾**：05 需求文档、103 特性卡、pilot 05-07、Sems TODO、汇报。

## 决策记录

| 决策 | 选择 | 理由 |
| --- | --- | --- |
| ahead/behind 数据源 | porcelain v2 branch.ab 头 | 零新进程；fetch 后自动新鲜 |
| 状态回读 | 注入 IGitStatusService | 不复制解析逻辑，单一真相 |
| push 两步 | 裸 push 失败→`push -u origin HEAD` | 不盲改上游；两步逻辑抽纯函数可测 |
| pull 策略 | `--ff-only`（用户拍板 B） | 待拉取可消化且零合并冲突风险 |
| push 超时 | 120s（fetch/pull 60s） | 大仓推送 + 可能的 GCM 人工输密码窗口 |
| Execute 复用 | GitRemoteService 自带同型实现 | 不动 GitBranchService（最小改动）；提取公共属重构另立卡 |
