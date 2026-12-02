# Evidence（05）

来源等级：全部 Verified（测试断言/日志正文/REST 实响应摘录），除注明外均为 2026-12-02 本卡实测。

## AC1 展开首屏 50 条 + 字段齐全（sha/author/date/subject，从新到旧）
- 单测 GitBranchNamesAndParserTests.cs → GitCommitListParserTests.Parse_RealLogOutput_FieldsAndOrder：
  两行 NUL 分隔 fixture 断言字段值、顺序、中文作者保留。
- 集成测试 ListCommits_Paginates_FiftyThenRest（临时目录真实 git，main 造 56 条提交）：
  第一页 50 条、`commits[0].Subject == "c055"`（最新在前）、每条 sha 恰 7 位、author/date 非空。
- REST 实测（dev-stack 后端，一次性仓库 .temp/walkthrough-repo-163422，57 条提交）：
  `GET /api/projects/2/git/branches/commits?name=main&skip=0&take=50` →
  `{"success":true,"data":{"commits":[…50 条],"hasMore":true}}`，
  首条 subject「feat: 分页演示提交 055」，日期为含时区偏移的 ISO 8601。

## AC2 hasMore 语义（take+1 探测）
- 单测 Parse_ExactlyTakeRecords_NoPhantomMore（50 行喂 take=50 → hasMore=false）；
  Parse_TakePlusOne_TruncatesAndFlagsMore（51 行 → 截断 50 + hasMore=true）。
- REST：page1 hasMore=true；page2（skip=50）恰 7 条 + hasMore=false。

## AC3 skip 续载 / 越界
- 集成 ListCommits_SkipBeyondHistory_ReturnsEmpty：skip=100 → 空列表 + hasMore=false，非错误。
- REST page2：`skip=50` 返回剩余 7 条（首条 005，末条 init），与 `git rev-list --count main`=57 相符。

## AC4 参数钳制
- 集成 ListCommits_ZeroTake_UsesDefaultPageSize：take=0 → 按默认 50 返回 + hasMore=true。
- 代码口径：pageSize = take<=0 ? 50 : min(take, 200)（MaxCommitPageSize，防整仓 log 入内存）。

## AC5 错误与边界
- 集成 ListCommits_InvalidName_ReturnsInvalid400：含空格分支名 → Invalid/400，不执行 git。
- 集成 ListCommits_UnknownBranch_NotFound404 + REST：`name=nope` → 404
  `{"success":false,"message":"目标分支不存在（读取提交历史）。"}`；
  分类依据 git log 真实 stderr（ambiguous argument / unknown revision），单测
  Classify_LogUnknownRevision_NotFound 用 2026-12-02 一次性仓库探测到的原句做 fixture。
- 非 git 目录沿用 WithProject 同型 WithCommits：目录不可达/非仓库 → GitUnavailable（HTTP 200 + success=false）。

## AC6 特殊字符提交标题
- 单测 Parse_SubjectWithTabsAndUnicode_Preserved（中文 + tab + 冒号原样保留）、
  Parse_MissingDateField_DateIsNull、Parse_ShortRecordSkipped（残行防御跳过）、
  Parse_EmptyAndNull_ReturnsEmpty。git 侧 `-c core.quotepath=false` + `%x00` 分隔（关键实证：
  log 的 pretty 语法不解释 `%00`，会原样输出——第一版集成测试即因此全 0 条，改 `%x00` 后 84/84 绿）。

## AC7 契约四命令 + 门禁 + 发布
- `dotnet test Plugins/Sems.Tests`：通过 84 / 失败 0。
- `dotnet test ForgeSelf.Api.Tests --filter ~SemsControllerTests`：通过 18 / 失败 0。
- `dotnet build ForgeSelf.slnx`：已成功生成，0 错误。
- `pnpm -C ForgeSelf.Web lint`：exit 0（0 error，28 存量 warning）。
- `dotnet test ForgeSelf.slnx --filter Category=Smoke`：通过 9 / 失败 0。
- `node scripts/check-theme-tokens.mjs`：OK（568 token）；`vue-tsc --noEmit gitApi.ts`：0 输出。
- vitest（Plugins/Sems/web/src）：23 通过（gitBranchApi.test.ts 11→20 用例）。
- 浏览器点击级走查未闭环（in-app Browser 面板未开，NATIVE_BROWSER_VIEWPORT_UNAVAILABLE；
  不绕面用脚本模拟点击）——结构级证据：dev-stack :7399 /sems 页可见「SEMS 项目工作台 v1.5.0」与项目列表。
