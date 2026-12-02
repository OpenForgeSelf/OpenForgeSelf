# Final Report（07）

## 交付
- 后端：GitBranchService.cs 增 GitCommits/GitCommitInfo/GitCommitListData/GitCommitListParser（纯函数）/
  ListCommits（skip/take 分页 + take+1 探测 + 200 钳制）/Classify 补 NotFound 措辞；
  ProjectsController.cs 增 GET `/api/projects/{id}/git/branches/commits`。
- 前端：gitApi.ts 增 getGitBranchCommits / formatCommitTime / GIT_COMMIT_PAGE_SIZE；
  GitBranchesView.vue 分支行 chevron 展开提交面板（reactive Map 按分支缓存；
  加载/空态/行内错误+重试/条件「更多」/到底结束态；写操作后整体重置）。
- 测试：GitBranchNamesAndParserTests.cs（+GitCommitListParserTests 7 例、Classify 1 例）；
  GitBranchServiceIntegrationTests.cs（+5 例：56 提交分页/越界/默认量/404/400）；
  SemsControllerTests.cs（+commits 端点状态码矩阵）；gitBranchApi.test.ts（11→20 用例）。
- 文档：docs/04-git-branches-requirements.md §3b C-FR/C-AC、契约表 +1 行、决策 V5–V7、版本标注 1.5.0。
- 版本：plugin.json 与 web/package.json（版本行）→ 1.5.0；本地目录发布入 updates（项目上级目录）。

## Validation
- 四命令契约（判据取日志正文）：build 0 错误；lint 0 error；Sems 过滤集全绿
  （Plugins/Sems.Tests 84/84 + SemsControllerTests 18/18）；冒烟 9/9。
- 前端：vitest 23/23；check-theme-tokens OK；vue-tsc 对 gitApi.ts 0 告警；
  build-plugin-web -Plugin Sems 产物 index.js/style.css 正常。
- REST 实跑：50+7 两页 hasMore 语义正确；404/400/200+success=false 中文原因齐全。
- 界面：dev-stack :7399 /sems 加载 v1.5.0（结构级）；点击级走查待用户开 in-app Browser 面板补做。

## 问题类归档
- 本卡无新增生产缺陷（`%00`/`%x00` 差异为本卡开发期被自有集成测试拦截的实现坑，
  已固化为解析器注释 + docs/04 实现落点说明，不立独立问题类；若二次复发再按逃逸入台账）。

## 重构提案
- 无（改动全部落在既有 GitBranchService 文件与 sems web 既有模块内，未引入新分层）。

## 悬空教训
- 「同一数据两种 git 命令的 format 语法不等价」这条已进 06-6 与代码注释；
  若后续有人给 for-each-ref 侧改用 `%x00` 也应兼容——两种写法在 for-each-ref 下都出真 NUL，无风险。
