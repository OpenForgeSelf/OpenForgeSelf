# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **删除只做安全删除**（V1）：`git branch -d`，未合并/当前分支由 git 拒绝并转中文提示，UI 不提供 `-D` 强删入口
   —— 误删提交不可逆，风险不对称；强删留命令行出口并写进确认文案。
2. **不新增 sems_* 工具**（V2）：本轮需求面是界面管理，MCP 面维持 23 个；避免未审批的对外写能力扩张。
3. **页签不进 hash 路由**（V3）：workbench hash 归宿主所有且默认内存路由，页签态以组件内 ref 管理（决策记录 04 §V3）。
4. **写操作返回刷新后的完整列表**（V4）：创建/切换/删除成功后统一回读 for-each-ref，前端一次拿全，免二次请求竞态。
5. **package.json 提交面切割**：该文件工作区混合并行会话的依赖重构；本提交以合成 blob 只入库版本行 1.3.0→1.4.0，
   重构留并行会话自提（「不混入无关改动」的用户约束落实）。

### 风险与剩余
6. **发布链 plugin 重建路径失效（跨会话缺口，未修）**：并行会话移除了各插件 web/package.json 的 `build` 脚本
   （构建改走宿主 vite 出树 scripts/build-plugin-web.ps1），但 scripts/release/build-frontend.ps1 版本变更分支仍调
   `pnpm build` → 任何插件 bump 版本必炸（本卡实证）。绕行：手动跑 build-plugin-web.ps1 后回写
   artifacts/frontend-build-versions.json 记录。根治属并行会话重构收尾（改 build-frontend 或补 build 脚本），
   需与对方协调，记 TODO 待批。
7. **浏览器点击级走查未闭环**：in-app Browser 面板未开启（NATIVE_BROWSER_VIEWPORT_UNAVAILABLE），
   页签默认态/确认弹窗取消路径仅有结构级（AX 树）+ API 级证据；点击与截图待面板开启后补。
8. Api.Tests 既有 3 红命中基线登记，未在本卡处置。
9. 既有 gitApi.spec.ts 落在 vitest include 之外（*.spec.ts 预留给 Playwright e2e）——存量约定问题，非本卡引入，
   已在 04 附注，另卡处理。
