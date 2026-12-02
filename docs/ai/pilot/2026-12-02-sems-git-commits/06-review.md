# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **分页方向用 skip/take 偏移而非游标**（V6）：本地 git log 顺序稳定、单仓量级小；写操作成功后整体
   重置展开缓存规避 HEAD 变化的陈旧问题。游标（`--before=<sha>`）留作大仓优化备选，本期不做。
2. **每批 50 条**（V5，用户 2026-12-02 拍板）：GitHub 竞品默认 35；50 贴合本项目「上限从简」纪律；
   后端仍加 take 上限 200 钳制防误传超大参数（接口防御与用户拍板不冲突）。
3. **提交行不做点击进详情**（V7）：无 diff/详情端点配套，竞品（VS Code 分支树 / GitHub 列表页首屏）
   展开态本身也只到「一行一条」粒度；避免半吊子详情面板。
4. **错误分类复用 GitBranchErrors.Classify**：不新增独立枚举，log 的「分支不存在」措辞
   （ambiguous argument / unknown revision）并入 NotFound 匹配集，REST/界面口径与 1.4.0 完全一致。
5. **package.json 提交面切割（再次）**：该文件工作区仍混有并行会话的 build 脚本/devDependencies 删除；
   本提交以合成 blob 只入库版本行 1.4.0→1.5.0；`Plugins/Sems/web/pnpm-lock.yaml` 的整份清空属并行会话，
   不入库。

### 风险与剩余
6. **git 两种 format 语法的 NUL 差异是本轮唯一实现级踩坑**：`for-each-ref` 解释 `%00` 为 NUL，
   `git log --format` 原样输出 `%00`（真 NUL 须写 `%x00`）。首轮集成测试 2 例全 0 条即暴露，
   修复后 84/84 绿；差异已写进解析器注释与 docs/04 实现落点。若后续给 MCP 工具面加 log 能力，
   直接引用 `GitCommitListParser.LogFormat` 常量即可，勿再手拼。
7. **浏览器点击级走查仍未闭环**（同 1.4.0 遗留）：in-app Browser 面板未开导致指针操作被拒；
   REST 数据链路、页面加载 v1.5.0、测试三层均有实证，唯像素/点击体验待用户开面板补看。
8. **build-frontend.ps1 的 `pnpm build` 重建路径对所有插件仍失效**（并行会话移除 build 脚本所致，
   见 1.4.0 卡 06-6）：本卡发布走「manifest 版本对齐 → [skip] 复用新鲜 dist」绕行，
   根治仍待并行会话收尾，已在 TODO 跟踪。
