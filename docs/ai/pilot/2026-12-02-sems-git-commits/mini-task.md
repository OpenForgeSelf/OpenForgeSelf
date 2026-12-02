# Mini-Task：sems 分支展开提交列表 + 加载更多（v1.5.0）

- **卡**：无看板卡；源自用户 2026-12-02 直接指令（分支管理页签每个分支可点开展开，显示最新 50 条提交，
  还有更多则显示「更多」按钮逐批加载，交互照 docs/03、04 记录的竞品做，不漏 sha/作者/时间、空态、加载中、条件更多等细节）
- **授权**：用户新需求原文 + 本轮「本地插件发布指令仍有效，按项目规范提交并走本地目录发布链」
- **Interaction Design**：有界面交互——分支行左侧 chevron 展开/收起提交面板；每行 = 7 位短哈希（等宽）+
  标题（超长省略带悬浮全文）+ 作者 + 相对时间（刚刚/分钟前/小时前/天前，>30 天转绝对日期）；
  首屏展开拉最新 50 条（行内 spinner），`hasMore=true` 才出现「更多」（点击 loading 续载下一批），
  到底显示「已加载全部 N 条提交」结束态；读取失败行内留痕 + 重试且不动已加载页；无提交分支显示空态文案；
  写操作（建/切/删）成功或列表刷新后整体重置展开缓存。详见 docs/04 §3b C-FR/C-AC。

## 背景与缺口
1.4.0 的分支管理只到「列表/创建/切换/删除」，看不到分支的提交历史。用户要求按竞品（docs/03 结论：
信息组织学 VS Code Source Control；分页学 GitHub commits 的 Older 范式）补充分页提交列表。

## 改动
- 后端：GitBranchService.cs 新增 GitCommits.DefaultPageSize=50、GitCommitInfo/GitCommitListData DTO、
  GitCommitListParser（`%h%x00%an%x00%aI%x00%s` NUL 分隔 + take+1 探测 hasMore，纯函数）、
  ListCommits（名校验→skip/take 钳制上限 200→git log→Classify）；GitBranchErrors.Classify 补
  unknown revision / ambiguous argument 归 NotFound；IGitBranchService 接口增 ListCommits。
  ProjectsController 新增 GET `/api/projects/{id}/git/branches/commits?name=&skip=&take=`。
- 前端：gitApi.ts 增 getGitBranchCommits / formatCommitTime / GIT_COMMIT_PAGE_SIZE；
  GitBranchesView.vue 分支行改 br-item 包裹（行 + 展开面板），reactive Map 按分支缓存提交页状态，
  「更多」条件显示、到底显式结束态。
- 版本：plugin.json 1.4.0→1.5.0；web/package.json 同步 1.5.0（本卡只含版本行，同目录依赖重构属并行会话）。
- 文档：docs/04-git-branches-requirements.md 追加 §3b C-FR/C-AC、契约表 commits 行、决策 V5–V7、标题/状态改跨 1.4/1.5。

## 验收对照
- AC1 展开首屏最新 50 条，字段齐全（sha/author/date/subject）且从新到旧 → 单测 + 集成 + REST 实测；见 05
- AC2 hasMore 语义：恰 take 条不虚报、take+1 截断且真报；「更多」仅 hasMore 时出现 → 单测锁死；见 05
- AC3 skip 续载：第二页返回余量、hasMore=false；越界 skip 返回空列表非错误 → 集成测试 + REST；见 05
- AC4 参数钳制：take<=0 回退 50、上限 200 → 集成测试；见 05
- AC5 错误与边界：非法名 400、分支不存在 404（含 git log 真实 stderr 措辞）、非仓库 200+success=false；见 05
- AC6 中文/特殊字符提交标题不损坏（quotepath=false + NUL 分隔，tab/冒号/中文保留）→ 单测；见 05
- AC7 无编译/类型/lint 错误，测试对基线无新增红；发布链产物版本号一致 → 四命令契约 + 发布日志；见 05
