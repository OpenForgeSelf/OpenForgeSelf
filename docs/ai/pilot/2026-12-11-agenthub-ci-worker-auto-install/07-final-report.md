# 07 最终报告 — agenthub-ci-worker-auto-install

## 结果

**完成**。AgentHub.csproj 单文件修复：RuntimeWorker 构建前置依赖补装（条件 install 分支），CI fresh checkout 环境自足。

## 修改清单

| 文件 | 变更 |
|------|------|
| Plugins/AgentHub/AgentHub.csproj | BuildRuntimeWorker 内 build 前新增条件 `pnpm install --frozen-lockfile`（判据 node_modules\typescript\package.json 缺失）+ install 失败 Error |
| 本 pilot 4 工件 | mini-task / 05 / 06 / 07 |

## 决策记录

- **修 install 而非提交 dist**：构建产物不入库 + 「禁止带旧产物出包」铁律，根因级修复是让 CI 具备现场构建能力。
- **判据用 typescript 包目录**：避开 pnpm .bin 符号链接在 Windows CI 的 Exists 判定歧义。
- **install 失败即 Error**：与 build 失败同语义，杜绝「静默跳过 → 带缺依赖出包」。

## 4. Validation & Review

- 本地冒烟（E4）：dotnet build 0 错误，已装场景幂等（install 分支跳过）。
- CI 终判（E5，已回填）：tag `v2.4.22.2612111741` Release run 48756549569 **success**（9 分钟），Release 产物 `OpenForgeSelf-2.4.22.2612111741-win-x64.zip`（339,269,266 B）+ SHA256SUMS.txt 自动发布，Release notes 含 tag annotation 与 recent commits。
- Review：06 放行（Final Decision），判据/幂等/失败语义三项核对通过。

## 5. 教训

- **仓库重建 = CI 环境归零**：本地依赖不等于 CI 依赖，任何 csproj 内嵌包管理器调用的 target，首次上 CI 前须核「fresh checkout 能否自足」。此教训适用于未来新增的随包构建步骤。
