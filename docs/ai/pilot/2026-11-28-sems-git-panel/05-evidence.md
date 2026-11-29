# 05 Evidence（来源等级：Verified = 本机实测原始输出）

## 传感器 1：解析单测（Verified）
- `dotnet test Plugins/Sems.Tests`（主工作区 main）
- 结果：exit=0，**23/23 绿**（GitStatusParserTests 19 + GitStatusServiceIntegrationTests 4）。

## 传感器 2：真实 git 进程集成（Verified，Sems.Tests 内 4 用例）
| # | 探针 | 实测结果 |
|---|---|---|
| 1 | 真实仓库三类变更（已跟踪修改 + staged 新增 + 中文目录未跟踪） | branch=main、head 7 位十六进制、恰两组、中文路径逐文件 `? src/中文 目录/文件.txt`（-uall 生效） |
| 2 | 非 git 目录 | GitUnavailable + StatusCode=200（G-AC1.2 设计内结果）+ 文案含「不是 Git 仓库」 |
| 3 | 未登记 root | NotFound + 404 |
| 4 | maxChanges=2 / 3 个变更 | truncated=true 且仅显示 2 条（G-AC9.4） |

## 传感器 3：porcelain v2 真实输出对照（Verified，$TMPDIR 探针仓库）
- `git -c core.quotepath=false status --porcelain=v2 -z --branch` 实测：`# branch.oid`/`# branch.head` 头带空格（3 段）；`? src/` 证明 `?` 记录默认**折叠目录** → 补 `--untracked-files=all` 逐文件展开（VS Code 同款参数），文档 U1 行与实现同步修正。

## 传感器 4：宿主回归（Verified）
- `dotnet test ForgeSelf.Api.Tests --filter SemsControllerTests`：**16/16 绿**（构造器补 IGitStatusService stub 后）。
- `dotnet build ForgeSelf.slnx`：**0 错误**（1847 警告全部为存量）。

## 传感器 5：前端（Verified）
- `pnpm build`（Plugins/Sems/web）：60 modules，built in 474ms。
- `pnpm test`：**75/75 绿**（11 文件，含新增 gitApi.spec.ts 5 用例：data 解封 / success=false→reason / 后端缺 data 抛错 / 5xx 上抛 / 请求路径）。

## 传感器 6：e2e 浏览器实测（Verified，2026-11-29 补）—— 抓出 D1 双重解包缺陷
- 环境：e2e 实例宿主（FORGESELF_INSTANCE_ID=e2e，:7102），真实浏览器打开 Sems 工作台 → 项目外壳 → 第六栏 Git。
- **红灯（修复前）**：UI 显示「读取失败：读取 Git 状态失败：后端未返回 data」；同刻 `fetch /api/projects/1/git/status` 直接 200 + data（HTTP/后端均正常）。
- **根因**：`http.ts request()` 已解封 `{success,data}→data`（L102-104），`gitApi.getGitStatus` 却按 envelope 检查 `resp.data` → 永远落抛错分支。spec mock 了 envelope 形状（{success,data}）与真实 http 行为脱节 → 单测全绿但 UI 必挂。
- **修复**：getGitStatus 按 `groups` 数组判定成功 + `success===false` 分支 + envelope 兜底；spec mock 同步为解包形状，新增 envelope 兼容用例（防御 http 行为回退）。
- **绿灯**：`npx vitest run`（Plugins/Sems/web）**76/76 绿**（11 文件，gitApi.spec 6 用例）；UI 实测：`main 72940ff` + 「更改 3」树（Plugins→Sems→web→src→gitApi.ts M / gitApi.spec.ts M；sems-e2e-dir→sub→inner.txt ?）+「暂存的更改 1」（sems-e2e-probe.txt A）；目录展开/收起（5↔4 行，is-open 切换）；首层默认展开、子层不展开均符合 G-AC3.3。

## AC 覆盖映射
G-AC1.1 恰两组→传感器 2#1 + 单测 Parse_AlwaysReturns；G-AC1.2→传感器 2#2；G-AC1b.1→单测封套断言 + gitApi.spec；G-AC2.1 中文/空格路径→单测 + 传感器 2#1；G-AC2.2 同文件两组→单测；G-AC2.3 重命名→单测（2 记录 + origPath 消费）；G-AC2.5 空仓库→单测；G-AC3.1/3.3 树 count+首层展开→单测 + 前端 expanded 默认集；G-AC6.1 组 label→单测 labels 断言；G-AC8.3 参数列表→代码 ArgumentList + 传感器 3；G-AC9.1 git 缺失文案→单测 Describe；G-AC9.3 超时可注入→构造参数；G-AC9.4 截断→传感器 2#4 + 单测；G-AC5.1 第六栏→WorkbenchView NAV /git + isProjectRoute。
