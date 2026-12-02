# Mini-Task：sems Git 页签化 + 分支管理（v1.4.0）

- **卡**：无看板卡；源自用户 2026-12-02 直接指令（sems 插件 git 功能从单「改动」视图改页签制，新增「分支管理」）
- **授权**：用户 2026-12-02 原始需求 + 「用户已放行，继续闭环」（本地目录发布 + 页面走查）+ 「先提交一版」
- **Interaction Design**：有界面交互——Git 页顶部双页签（改动/分支管理，默认改动）；分支面板：当前分支徽标、
  创建表单（可选「创建后立即切换」）、每行切换/删除操作、删除走 runWithConfirm 二次确认（取消零请求）、
  detached 横幅、空态、操作错误持久横幅、禁用态写明原因（当前分支不可删）。详见 docs/04 需求文档 §交互。

## 背景与缺口
sems 的 git 集成此前只有「改动」只读视图（docs/03，1.3.0 落地），分支列表/切换/管理均为非目标。
用户新需求：页签化 + 至少「列本地分支标当前、创建、切换」；现有 git CLI 集成支持安全删除，故纳入删除。

## 改动
- 后端：新增 Services/GitBranchService.cs（GitBranchNames 校验 / GitBranchListParser 解析 for-each-ref /
  GitBranchErrors 分类，均纯函数可直测；git CLI 参数列表传递不经 shell，沿用 03 §G-AC8.3 口径）；
  ProjectsController 注入 IGitBranchService，新增 4 端点：GET/POST `/api/projects/{id}/git/branches`、
  POST `…/branches/switch`、DELETE `…/branches?name=`；设计内不可用=HTTP 200+success=false（G-AC1.2 同型）。
- 前端：ProjectGitView 页签化（默认 changes）；新增 GitBranchesView；gitApi 增 4 个 API 函数 + 解封辅助；
  confirmOps 增 deleteBranchMessage。删除只走 branch -d 安全删除，不提供 -D（决策 V1）。
- 版本：plugin.json 1.3.0→1.4.0；web/package.json 同步 1.4.0（本卡只含版本行，同目录依赖重构属并行会话）。
- 文档：docs/04-git-branches-requirements.md（B-FR/B-AC + 契约表 + 决策 V1–V4）；03 非目标行标注 superseded；
  docs/README 索引 03/04。

## 验收对照
- AC1 默认显示「改动」页签，原功能不回归 → tab 默认 'changes'，改动视图未动；见 05
- AC2 分支管理列出本地分支并标识当前（含 detached 态） → for-each-ref + Parser；单测/集成/REST 实测；见 05
- AC3 创建分支（可选创建后立即切换） → git branch / git switch -c；集成测试 + REST 实测；见 05
- AC4 切换分支 → git switch；工作区脏时 git 拒绝转中文冲突提示；见 05
- AC5 删除分支（安全删除）→ git branch -d，未合并/当前分支拒绝并给可读中文；二次确认取消零请求；见 05
- AC6 无编译/类型/lint 错误，测试对基线无新增红 → 四命令契约 + 定向测试；见 05
- AC7 本地目录发布（-Sign -UpdateDir）成功且包内 sems 1.4.0 布局完整、签名 Valid → 见 05
