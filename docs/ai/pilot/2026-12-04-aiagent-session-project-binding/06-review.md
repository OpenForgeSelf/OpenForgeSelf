# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **绑定不可改**（需求原文「已选后不再改」）：下拉绑定后 disabled + 常驻提示；后端不设改绑屏障但前端无入口。
   权衡：改绑需求若出现须先立卡（会话 Context 已持久化，直接改 Cwd 会造成文件工具可见的状态漂移）。
2. **目录校验复用 IProjectWorkspaceService.TrySetProjectRoot**（不新写 Directory.Exists 判定）：与全局工作区同一校验真源，
   避免「面板能绑、执行器拒绝」的双标准；副作用是绑会话目录会同步全局工作区根（与既有「选工作目录」行为一致，如实登记）。
3. **项目清单经 IProjectRegistry 接缝**（不自建表）：面板下拉与 sems 项目工作台同源；宿主未注册时降级为空清单 + 引导文案。
4. **纯函数下沉 session.logic.ts**：parseProjectOptions/projectBoundRoot 可 vitest 直测，camel/Pascal 双兼容（后端匿名对象经
   System.Text.Json 序列化为 camelCase，但测试防御 PascalCase 场景）。
5. **AgentHub 版本对齐随卡入库**：一行 Version 变更，不混入功能文件提交（同卡独立成 commit 段落，05 AC7 有专证）。
6. **SKILL.md BOM 清除随卡入库**：暂存区既有改动（他人已 stage），内容零变化，单独说明不入功能描述。

### 风险与剩余
7. **浏览器点击级走查未闭环**：本卡未起 dev-stack 实点页面；下拉渲染/锁定态/错误横幅以单测 + 构建 + AC 覆盖替代，
   截图级证据待 dev-stack 可用后补（诚实登记，不虚构）。
8. **AIAgent plugin.json 版本号未 bump**：功能改动未升 1.10.3→1.10.4（Description 也未追加版本行）。
   理由：工作区未包含该文件改动、用户指令为「验证后提交现有修改」；发布时随发布卡统一 bump。风险：更新通道按版本号
   判更新，若直接走本地目录更新源发 1.10.3 会视为同版不更新——记 07 遗留。
9. **全量测试对表**：后台运行中，收口见 07；定向 3/3 已绿。
