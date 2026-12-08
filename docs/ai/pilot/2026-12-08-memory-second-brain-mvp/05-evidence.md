# Evidence（05）

来源等级：Verified（2026-12-08，worktree `feat/memory-second-brain` 合入前）。

## AC1 脉络收束写事实

- `MemoryThreadMvpTests.Open_AddClip_SanitizesSecrets_AndSettle_WritesMemoryWithSource`：片段含 `api_key=` 脱敏；`Source=memory:thread:{id}`。

## AC2 开场上下文

- `MemoryThreadMvpTests.BuildContextPromptAsync_MergesFactsAndThreadBriefs`：`FactsBlock` 含事实标题，`ThreadsBlock` 含脉络标题。

## AC3 工具注册

- `MemoryThreadMvpTests.MemorySystemPlugin_Registers_Six_Thread_Tools`：6 个 `memory_thread_*`。

## AC4 sems_git_log

- `SemsGitLogToolTests.GitLog_UnregisteredRoot_ReturnsFailure`：`success=false`，error 含「未登记」。

## AC5 文档

- 已增 `docs/02-features/014-second-brain-handoff.md`，`014` / `second-brain` / `docs/README.md` 已索引。

## 回归命令

```powershell
dotnet test ForgeSelf.Api.Tests\ForgeSelf.Api.Tests.csproj --nologo --no-build --filter "FullyQualifiedName~MemoryThreadMvpTests|FullyQualifiedName~SemsGitLogToolTests"
```

结果：通过 4，失败 0（2026-12-08）。