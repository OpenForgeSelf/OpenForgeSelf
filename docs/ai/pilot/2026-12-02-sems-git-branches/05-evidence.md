# Evidence（05）

来源等级：全部 Verified（日志正文/断言输出摘录），除注明外均为 2026-12-02 本卡实测。

## AC1 页签化默认「改动」
- ProjectGitView.vue：`const tab = ref<GitTab>('changes')`；改动 canvas 原模板整体保留在 `v-if="tab === 'changes'"` 分支。
- vue-tsc -b 与 eslint 通过（见 AC6）；浏览器点击级走查未闭环（见 07 遗留），结构级证据：dev-stack :7399
  /sems 页 AX 树可见「改动/分支管理」两页签与 v1.4.0 版本标。

## AC2 分支列表 / 当前标识 / detached
- 单测 Plugins/Sems.Tests/GitBranchNamesAndParserTests.cs：for-each-ref 真实格式 fixture（`*` + NUL 分隔）
  → current 标记、7 位短哈希、Ordinal 排序、detached 判定均断言通过。
- 集成测试 GitBranchServiceIntegrationTests.cs（临时目录真实 git init）通过。
- REST 实测（dev-stack 后端，一次性仓库 .temp/walkthrough-repo-163422）：
  `GET /api/projects/2/git/branches` → `{"success":true,"data":{"branches":[feature/login,false;
  hotfix/notes,false; main,current=true],"detached":false}}`，与 `git branch` 回读一致。

## AC3 创建（含立即切换）
- `POST …/git/branches {"name":"feature/wt-check","checkout":true}` → success=true 且该分支 current=true；
  仓库 `git branch` 显示 `* feature/wt-check`（操作后回读）。
- 重复创建同名 → HTTP 409（`curl -w %{http_code}` 实测）。
- 非法名 `-bad` → `{"success":false,"message":"分支名不能以 - 开头（会被 git 当作参数）"}`。

## AC4 切换
- `POST …/branches/switch {"name":"main"}` → success=true，current 标记回到 main（回读一致）。
- 工作区脏 + 覆盖冲突场景：GitBranchErrors.Classify 命中「would be overwritten/local changes」→ Conflict 中文提示
  （单测断言；真实 git stderr 措辞已在 scratch 仓探测核对）。

## AC5 安全删除 + 二次确认
- `DELETE …/branches?name=hotfix%2Fnotes`（已合并）→ success=true，列表移除。
- `DELETE …/branches?name=feature%2Flogin`（未合并）→ `success:false`「该分支存在未合并的提交，安全删除被 git 拒绝…」，
  分支保留（集成测试同款断言）。
- 前端删除走 runWithConfirm：vitest gitBranchApi.test.ts 断言「用户取消 → action 零调用」；
  deleteBranchMessage 文案含「安全删除、未合并会被拒绝、不动工作区文件」并有断言。

## AC6 门禁与测试（对表基线）
- `dotnet build ForgeSelf.slnx --nologo`：exit 0，0 错误（48s 基线量级）。
- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~Sems"`：Sems.Tests 全绿、
  Abstractions.Tests 4/4；Api.Tests 160/163，3 红逐条命中 scripts/test-baseline.txt 既有登记（RunnerServiceTests），
  非本卡新增。
- 修复复验（门禁拦截后）：`dotnet test Plugins/Sems.Tests/Sems.Tests.csproj --filter FullyQualifiedName~GitBranch`
  → 日志正文「已通过! - 失败: 0，通过: 48，总计: 48」。
- `pnpm -C ForgeSelf.Web lint`：exit 0（0 error）；`vue-tsc -b` exit 0；
  vitest 插件前端：16/16 通过（gitBranchApi.test.ts）。

## AC7 本地目录发布（-Sign -UpdateDir）
- 日志 .temp/release-local-20261202-2.log 正文：
  `Version=2.4.22 -> release=2.4.22.2612021633`；`[skip] plugin-web/Sems: package.json version 1.4.0 unchanged,
  reusing artifact …web\dist\index.js`；`签名完成：新增 4 / 跳过 2 / 失败 0；校验通过：6 / 6`；
  `release-local: UpdateDir SHA256 verification PASS (1 file(s) rechecked)`；`ALL DONE in 97s`。
- 包内核验：updates 目录 zip 148.3 MB；`unzip -p` 列出 `versions/2.4.22.2612021633/plugins/Sems/` 含
  Sems.dll + plugin.json（Id=sems, Version=1.4.0, entry=web/dist/index.js）+ web/dist/index.js(220032B)+style.css；
  SHA256SUMS.txt 含该包名条目。
- signtool 独立复核（提交后样式修正重建 dist 再验）：`signtool verify /pa` → `Successfully verified … Valid`，
  Subject=CN=OpenForgeSelf 铸己匣。

## 门禁拦截与修复留痕（非绕过）
- pre-commit 主题门禁 FAIL：GitBranchesView 徽标 `color: #fff` → 改 `var(--el-bg-color)`（workbench.css 既有同款），
  并重建 dist（index.js/style.css 16:57）。
- pre-commit 卫生门禁 FAIL：测试 fixture 含盘符绝对路径的假 git stderr 串 → 改为相对占位 `./repo`，测试复跑 48/48。
- 两修均为门禁要求，未使用 --no-verify。
