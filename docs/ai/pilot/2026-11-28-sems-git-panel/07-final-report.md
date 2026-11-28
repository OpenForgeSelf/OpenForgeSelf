# 07 Final Report：2026-11-28-sems-git-panel

## 结论
Sems Git 状态栏全链路落地：后端只读服务（恰两组 + 目录树 + 500 截断 + 可配置超时）+ 第 23 个对外工具 `sems_git_status` + HTTP 端点 `GET api/projects/{id}/git/status` + 工作台第六栏只读视图。同一份服务两个消费面（G-AC1b.1 逐字段一致）。测试：后端 23/23 + 宿主回归 16/16 + 前端 75/75，全解决方案 0 错误。

## Validation
- G-AC1–G-AC11 全部有 Verified 证据（见 05-evidence.md 映射表）。
- 实测修正一处规格外必要项：`--untracked-files=all`（`?` 记录默认折叠目录，无法按树组织；VS Code 同款参数，文档 U1 已同步）。

## Review
- 自审 APPROVED（06-review.md）：规格符合性、只读纪律、旧树隔离三项均过。

## 遗留
1. 部署：51888 网关跑旧构建，宿主更新由用户执行。
2. 旧树：wt-sems-git-panel（~800 行未提交旧实现）处置待用户拍板。
