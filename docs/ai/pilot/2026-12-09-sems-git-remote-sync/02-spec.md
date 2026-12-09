# 02 · 规格 — sems Git 远端同步

## 1. 契约增量（向后兼容，纯加字段）

`GET /api/projects/{id}/git/status` 的 `GitStatusData` 新增（camelCase，`[JsonPropertyName]` 固定）：

| 字段 | 类型 | 语义 | 无值时 |
| --- | --- | --- | --- |
| `upstream` | string? | 上游短名（`origin/main`） | null（无上游 / detached） |
| `ahead` | int? | 待推送数（本地领先上游） | null |
| `behind` | int? | 待拉取数（落后上游） | null |

来源：porcelain v2 头 `# branch.upstream <name>`、`# branch.ab +<ahead> -<behind>`（无上游时 branch.ab 整行不出现）。

## 2. 新服务 `GitRemoteService`（`IGitRemoteService`）

| 方法 | git 命令 | 语义 |
| --- | --- | --- |
| `Fetch(projectId)` | `git fetch` | 刷新远端认知；成功/失败均回读 status 返回 |
| `Push(projectId)` | `git push`；失败且 stderr 含 `has no upstream branch` → 重试 `git push -u origin HEAD` | 首推自动设上游（对标 VS Code publish） |
| `Pull(projectId)` | `git pull --ff-only` | 仅快进合并；分叉由 git 拒绝 |

- 返回统一 `SemsResult<GitStatusData>`：操作后回读状态，前端一次拿全（与分支服务「操作后回读列表」同型）。
- 防挂起：子进程注入 `GIT_TERMINAL_PROMPT=0`；超时 fetch/pull 60s、push 120s（网络放宽）。
- 错误分类 `GitRemoteErrors.Classify`：分叉拒绝 / 推送被拒 / 工作区会被覆盖 / 无远端或远端不可达 / 认证失败 / 无上游 / 其余 GitUnavailable。

## 3. HTTP 端点（ProjectsController）

| 端点 | 返回 |
| --- | --- |
| `POST /api/projects/{id}/git/fetch` | `{success:true,data:GitStatusData}`；设计内不可用 `200 + success=false + message` |
| `POST /api/projects/{id}/git/push` | 同上 |
| `POST /api/projects/{id}/git/pull` | 同上 |

## 4. 前端（ProjectGitView 改动页签头部）

- `git-meta` 行分支名后加 `↑N ↓M` 徽标（upstream 非 null 才显示）；组头计数旁加「N 项待提交」聚合徽标。
- 工具行加三按钮：获取（fetch）/ 拉取（pull --ff-only）/ 推送（push，`runWithConfirm` 二次确认，文案列分支与待推送数）。
- 无上游：获取/拉取禁用 + tooltip「当前分支未设置上游」；推送保持可点（支持首推）。
- 操作后用返回的 data 原地刷新（保留折叠/滚动逻辑不变）。
- 失败信息在页面行内展示（errorMessage 模式），不弹错误窗。

## 5. 交互设计（Interaction Design）

- 头部一行：`⎇ main ↑2 ↓3 ｜ N 项待提交`；↑↓ 徽标仅 upstream 非 null 时显示，detached 显示既有游离文案。
- 工具行三按钮「获取 / 拉取 / 推送」常驻；无上游：获取/拉置 disabled + tooltip「当前分支未设置上游」，推送保持可点（首推）。
- 推送点击 → confirmOps 二次确认（列分支名与待推送数），取消零请求。
- 操作中按钮 loading 防重复点击；结果行内留痕：成功绿色提示（计数即时归零），失败红色中文（不弹错误窗）。
- 无新增路由 / 页签 / 弹层；焦点与键盘行为沿用 ElButton 默认。

## 6. 非目标

- 不加 MCP 工具（维持 main 现状 24 个不变；main 上 `EngineeringPluginsControllerTests` 断言 23 已陈旧，归属另卡，不动）。
- 不做 stage/unstage/commit/discard、diff、merge/rebase 策略、远端管理（增删 remote）。
- 不动 `wt-sems-git-panel` 旧 worktree。

## 7. 用户验证清单

- [ ] 有上游分支：↑↓ 计数与 `git status -sb` 一致；fetch 后 ↓N 变化可见。
- [ ] push 确认弹窗 → 成功后 ↑N 归零；远端领先被拒给中文引导先拉取。
- [ ] pull --ff-only：快进成功 ↓N 归零；分叉仓被拒且无合并提交产生。
- [ ] 无上游：↑↓ 隐藏、获取/拉取禁用；推送自动 `-u` 首推成功。
- [ ] 非 git 仓 / 未装 git / 无远端 / 凭据失败 / 超时：可读中文提示，不挂起。
- [ ] MCP `list_tools` 维持 24 个（本特性零新增）。
