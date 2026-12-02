# Review（06）

## Final Decision: APPROVED（项目负责人验收；含两处经核实的偏离，见下）

## 验收过程与判断

1. **不接受「自报全绿」**。前端开发报告宿主 `pnpm test` 134 文件/1352 用例全绿；项目负责人独立复跑同一命令，实测 **8 文件 / 55 用例失败**，全部集中在 `Plugins/AIAgent`。自报不可采信，以复跑为准。
2. **根因定位（依赖解析，不是按钮逻辑）**：AIAgent 组件改为 el-button 后开始 `import { ElButton } from 'element-plus'`。宿主 vitest 中 `element-plus` 作为外部化依赖从**插件自己的 node_modules** 解析，连带使用插件那份 Vue（3.5.42），与宿主的 Vue（3.5.38）组成双实例，组件树渲染直接抛 `Cannot read properties of null (reading 'ce')`。修复：`ForgeSelf.Web/vitest.config.ts` 的测试期 alias 增加 `element-plus → 宿主 node_modules`，与既有 `vue` / `@vue/test-utils` 的处理保持一致（该处注释本就写明目的是「指向宿主同一份实例，避免 Vue 双实例」）。修复后同一批用例 19/19 转绿，全量复跑仅剩 2 红。
3. **两处真实回归，未按「改测试让它绿」草率收口**：
   - `BlockRenderer.vue` 的折叠行行首（thinking / tool / group 三个 `<button class="aiw-*__head">`）改成 `el-button` 后，Element Plus 强制在按钮内包一层 `<span>`，破坏了源码注释里写明的版式契约——「行首是图标槽，箭头不单独占位，否则整列消息左缘对不齐」。组件契约测试正是守这条，实测红。**裁决：这三处恢复为原生 `<button type="button">`**，作为「结构性折叠行行首」的显式例外（它们不是标准按钮形态，EP 的内层 span 会改写其 DOM/排版契约）。其余 AIAgent 按钮保持 el-button。
   - `widget-contract.test.ts` 的「能抽到按钮类」断言要求手绘按钮类 > 5 个，这是迁移**前**的事实前提；迁移后手绘按钮只剩上面几个结构性例外，断言必然失真。**裁决：把该断言改为「扫描器不空转（> 0）」，并新增一条「模板中 el-button 数量 > 20」的迁移守卫**，让契约随新架构继续有效，而不是简单放宽。
4. **范围核对**：改动 182 文件（宿主 82 / 15 个插件 100），+2383/-1805。刻意保留 139 处非按钮语义元素（设计系统展厅样册、可点击卡片/列表项、tag 删除叉、自绘开关、下拉菜单项、`innerHTML` 字符串按钮）。
5. **不并入本批**：`Plugins/AgentHub/plugin.json` 版本号（他人改动）、`Plugins/AIAgent/web/pnpm-lock.yaml`（前端开发试装依赖后回滚 package.json 的残留，lock 与 package.json 已不一致，提交它会带进不一致的依赖树）。

## 风险与剩余

- **未做全量三模式视觉走查**（亮色/暗色/背景图）：本轮只以组件契约测试 + 构建通过作为判据，视觉层面抽查有限，属如实边界。
- **运行实例仍是旧 bundle**：插件前端为预编译产物，源码改了但未 `package-plugin`，已安装插件看不出变化，需另行打包才对用户可见。
- 旧按钮样式类保留作视觉兜底，未清理（清理后才完全是 EP 外观），属可选后续。
- AIAgent 插件自身 `pnpm test` 的依赖残缺是既有问题，不在本批范围。
