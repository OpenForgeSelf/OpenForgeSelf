# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **sems 清单为唯一真源，插件回流不反向**：AIAgent/AgentHub 只往 IProjectRegistry 登记，不自建项目表；清单结构零变更（非破坏性）。
2. **HostProjectRegistry.Register 归一匹配**：去尾分隔符+大小写不敏感（实测 MindHub 双档根因），Root 形态不一致时校正；只收敛双档不改语义，既有调用方行为不变。
3. **回流是软依赖**：DelegationRuntime 的 IProjectRegistry 可空注入（4 参构造委托 6 参兼容既有调用），登记失败只 Warn 不阻断委派——项目清单是辅助视图，不能挡主链路。
4. **AIAgent 加载失败与真空态区分**：projectsLoadFailed 标记贯穿 normalizePanel/catch，避免「接口挂了」被误读成「没有项目」引导用户错误操作。
5. **AgentHub 前端用 datalist 而非强制下拉**：委派 Cwd 常有清单外目录（临时仓库等），联想保留手填，不收窄能力。
6. **http.ts 自行解 sems 信封**：Sems ProjectsController 返回 {success,total,projects} 非 ApiResponse，request 剥壳不生效——局部适配，不动全局 request。

### 风险与剩余
7. **AgentHubDelegationRuntimeTests 4 条存量红**：判责非本批（stash 对表 IDENTICAL-FAIL-SET），已记 TODO.md；修复责任归属 DelegationRuntime 生命周期/事件流时序，独立批处理。
8. **浏览器点击级走查未闭环**：本卡未起 dev-stack 实点页面；下拉/datalist 渲染以单测 + 构建 + 出树产物探针替代，截图级证据待 dev-stack 可用后补（诚实登记，不虚构）。
9. **.gitignore 预存 2 行（memory/、pnpm-lock.yaml）未随批提交**：非本批所改，等用户安排。
