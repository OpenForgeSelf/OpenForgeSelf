# Evidence（05）

来源等级：除注明外全部 Verified（命令输出/日志正文摘录，2026-12-05 本卡实测，主仓 worktree 分支 fix/agent-project-registry-align）。

## AC1 AIAgent 读共享清单 + 回流登记

- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~AgentFacadeProjectBinding"` →
  日志正文：「已通过! - 失败： 0，通过： 4」（3 既有 + 新增 SetSessionProject_RegistersUntrackedProject_IntoSharedRegistry，
  断言 registered.Source == "ai-agent"）（Verified）。

## AC2 AgentHub 回流登记

- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~AgentHubDelegationRuntimeTests"` →
  日志正文：「已通过! - 失败： 0，通过： 2」为本批新增 2 条（入队时_工作目录回流登记宿主项目清单：断言
  Registered 含 Root==dir 且 Source=="agent-hub"；无工作目录_不触发项目回流：Registered 为空）（Verified）。
- 同过滤集另有 4 条存量红（终态写入先于原子准入/运行中取消/不同messageId的文本增量/AppendEvent超长JSON）——
  **判责**：`git stash push -m "agenthub-backflow-wip" -- <4 相关文件>` 后重跑同批，失败名单 IDENTICAL-FAIL-SET
  （仅耗时差异），证实与本批无关；不在 scripts/test-baseline.txt v1 后端 38 红清单内，已记 TODO.md（2026-12-05）。

## AC3 既有测试不回归

- 冒烟 `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"` →「已通过！ - 失败： 0，通过： 9」（exit 0）（Verified）。

## AC4 构建/lint/前端构建

- `dotnet build ForgeSelf.slnx --nologo` → exit 0，0 错误（Verified）。
- `pnpm -C ForgeSelf.Web lint` → exit 0，0 error（Verified）。
- `pwsh scripts/build-plugin-web.ps1 -Plugin AIAgent` / `-Plugin AgentHub` → 均 exit 0
  （AIAgent index.js 115906 B / AgentHub index.js 153880 B，含修复标记 projectsLoadFailed / agent-hub-project-roots）（Verified）。

## AC5 发布产物核验（用户追加指令「打个本地zip包」）

- `pwsh scripts/release/release-local.ps1 -Version 2.4.22 -Sign` → 出包 **2.4.22.2612051203**
  （首跑 MSB4166 环境性崩溃，MSBUILDDEBUGPATH+禁节点重用重跑即过；日志 artifacts/release-log-261205-1205.txt）。
- SHA256 复算一致（f0750d39…4605add）；签名 Status=Valid + Sectigo 时间戳（6/6 校验通过）；
  探针验证包内 AIAgent.dll 含 "ai-agent"、AgentHub.dll 含 "agent-hub" 串（本批改动确认进包）。
- **工作树快照声明**：包内含本批未提交改动（用户随后指令提交），无他批在途改动混入。
