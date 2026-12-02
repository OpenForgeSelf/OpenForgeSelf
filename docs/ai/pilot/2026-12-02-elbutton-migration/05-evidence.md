# Evidence（05）

> 来源等级：除「诚实边界」一节外，均为 Verified（项目负责人本机实跑，命令 + 输出原文）。

## 1. 改动规模（Verified：git diff --numstat 汇总）

- 宿主 `ForgeSelf.Web`：82 文件，+1234/-695。
- 插件 `Plugins/*`：15 个插件、100 文件，+1149/-1110。
- 合计 182 文件、+2383/-1805。手写 `<button>` → `<el-button>` 约 929 处。

## 2. 宿主三段门禁（Verified：命令原文）

```
cd ForgeSelf.Web
pnpm lint   → 28 problems (0 errors, 28 warnings)   LINT=0   （28 条均为既有 warning）
pnpm check  → [component-conventions] PASS（story 6 个 / ct.spec 6 个，均已注册、配对、标注） CHECK=0
pnpm test   → Test Files 134 passed (134) / Tests 1353 passed (1353)   TEST=0
```

## 3. 迁移覆盖（Verified：源码计数）

```
宿主 原生 <button 行数 22，<el-button 411
插件 原生 <button 行数 121（含本轮恢复的 3 处结构性折叠行行首），<el-button 530
```

保留项均为非按钮语义：设计系统展厅样册 68（`mq-btn` 带 `data-mq-wear` 演示标记等）、可点击卡片/列表项、tag 删除叉、`role=switch` 自绘开关、下拉菜单项，以及宿主 `ApiKeysPanel` 1 处运行时 `innerHTML` 字符串按钮（Vue 不编译字符串）。

## 4. 接手复查发现并修复的两个问题（Verified：复跑对照）

### 4.1 宿主测试实测 55 红（与前端开发自报「全绿」不符）

- 复跑 `pnpm test`：`8 failed | 126 passed (134)`，`55 failed | 1297 passed (1352)`，全部集中在 `Plugins/AIAgent`。
- 报错原文：`TypeError: Cannot read properties of null (reading 'ce')`，栈中同时出现
  `Plugins/AIAgent/web/node_modules/.pnpm/@vue+runtime-core@3.5.42/...`（插件那份 Vue）
  与 `node_modules/.pnpm/@vue+runtime-core@3.5.38/...`（宿主 Vue）——双实例。
- 根因：AIAgent 组件改 el-button 后 `import { ElButton } from 'element-plus'`，宿主 vitest 中 element-plus 作为外部化依赖从插件自己的 node_modules 解析，连带其自带的 Vue 版本。
- 修复：`ForgeSelf.Web/vitest.config.ts` 测试期 alias 增加 `'element-plus': ${hostModules}/element-plus`（与既有 `vue`、`@vue/test-utils` 同一手法）。
- 修复后单文件验证：`ContextBar.test.ts` 22/22 通过（修复前 19 红）。

### 4.2 BlockRenderer 折叠行行首的版式契约回归

- 契约用例 `三种可折叠行的行首都以图标槽开头` 红：`expected <span class>(4) to be <span class="aiw-ico">(2)`，即 EP 在按钮内自动包了一层 span，`.aiw-ico` 不再是行首第一个元素。
- 源码注释明写该契约的理由：「箭头不再作为独立元素参与排版——那会让图标整体右移一格，一列消息的左缘就对不齐」。
- 裁决：`BlockRenderer.vue` 的 thinking / tool / group 三个行首恢复为 `<button type="button">`；其余 AIAgent 按钮保持 el-button。
- 恢复后该文件 22/22 通过。

### 4.3 契约测试随架构更新

- `widget-contract.test.ts` 原断言「手绘按钮类 > 5」是迁移前事实，改为「> 0（扫描器不空转）」，并新增守卫「模板中 `<el-button` > 20」。
- 全量复跑：`134 passed (134) / 1353 passed (1353)`。

## 5. 插件构建（Verified：build-plugin-web 原文）

- 15 个插件出树构建由前端开发完成；本轮改动 AIAgent 后由项目负责人重建：
  `pwsh scripts/build-plugin-web.ps1 -Plugin AIAgent` → `built in 549ms`，产物 `index.js 112029 bytes` / `style.css 54249 bytes`，EXIT=0。

## 6. 诚实边界（未验证 / 不在本批）

- **未做全量三模式（亮色/暗色/背景图）视觉走查**：三模式截图只覆盖过上一单点的「编辑档案」按钮，本轮未逐页视觉复核；判据为组件契约测试 + 构建 + 语义 class 透传。
- **未跑后端 dotnet test**：本批零后端代码改动。
- **未跑 e2e / 冒烟**：按钮改造不影响接口契约，e2e 基线本就 93 红，本轮未重跑。
- AIAgent 插件自身 `pnpm test`（独立入口）依赖残缺属既有问题，未在本批修复。
- 已安装插件实例仍加载旧 bundle，需 `package-plugin` 才可见。
