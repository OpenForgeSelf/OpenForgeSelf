# Final Report（07）

## 交付
- 后端：Plugins/Sems/Services/GitBranchService.cs（新增，含校验/解析/错误分类纯函数）；
  ProjectsController.cs 新增 4 个 /git/branches 端点；SemsPlugin.cs 注册 IGitBranchService。
- 前端：ProjectGitView.vue 页签化（默认「改动」）；GitBranchesView.vue（新增）；gitApi.ts 4 个 API 函数；
  confirmOps.ts deleteBranchMessage。
- 测试：Plugins/Sems.Tests 两个新文件（单测+真实 git 集成）；ForgeSelf.Api.Tests/SemsControllerTests.cs 端点映射；
  Plugins/Sems/web/src/gitBranchApi.test.ts（vitest 16 用例）。
- 文档：docs/04-git-branches-requirements.md（新增）、03 非目标标注、docs/README 索引。
- 版本：plugin.json 与 web/package.json → 1.4.0；本地目录发布 2.4.22.2612021633 入 updates（项目上级）。

## Validation
- 四命令契约：build 0 错误；lint 0 error；Sems 过滤集测试全绿（3 红命中基线登记，非本卡）；冒烟通过。
- 定向复验：GitBranch 过滤集 48/48（门禁修复后）；vue-tsc exit 0；vitest 16/16。
- 发布：日志正文 ALL DONE 97s、签名校验 6/6、UpdateDir SHA256 复核 PASS；包内 plugins/Sems 布局
  （Sems.dll + plugin.json 1.4.0 + web/dist）核验；signtool verify → Valid。
- 界面：/sems 工作台 v1.4.0 加载，双页签与分支数据 API 实测正确（REST 表见 05）。
- AC1–AC7 = Verified，唯 AC1 点击级细节为结构级证据（见 06 风险 7）。

## Review
- 自评 APPROVED；跨会话缺口（build-frontend pnpm 重建路径）与点击走查收尾记录在 06，待后续批次。
