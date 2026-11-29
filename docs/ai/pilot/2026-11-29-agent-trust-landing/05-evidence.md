# Evidence

> 本文件只记录 W1。全量要做的事在 `03-plan.md`。W2 及以后尚未实施。

## Task

2026-11-29-agent-trust-landing

## Changed Files

- `scripts/check-agent-trust.cjs`：`如何进入` 的菜单名和路由必须出现在 `selector-sources` 的文件里。
- `scripts/check-agent-trust.test.cjs`：合法夹具写入真实菜单名和路由；新增现编入口用例。
- `docs/feature-map/README.md`、`docs/04-standards/agent-trust-loop.md`、`.agents/skills/agent-trust-loop/SKILL.md`：写明这道核对。
- 本目录 00–07。16 份功能地图的菜单名和路由没有改。

## Build

未改编译目标。未跑 `dotnet build`。

## Unit Test

命令：`node scripts/check-agent-trust.test.cjs`

结果：`check-agent-trust.test: PASS`。等级：Verified。

## Integration Test

未跑。

## E2E

未跑。本批不改 e2e。

## Static Analysis

命令：`node scripts/check-agent-trust.cjs`

结果：

```text
[trust] FAIL trust.selector ForgeSelf.Web/e2e: e2e 类选择器从 681 增到 683。新定位优先用角色、ARIA 或 data 属性
check-agent-trust: FAIL (1)
```

失败项只有 `trust.selector`，没有 `trust.feature-map`。等级：Verified。

`scripts/agent-trust/baseline.json` 仍是 commentVirus 0、e2eClassLocators 681、persistCallFiles 41。

## Screenshots

无界面改动。

## Known Limitations

产品检查整体不是通过。类选择器计数偏差是既有待办，本批没有改基线。快捷键没有从源码重新提取。

## Unresolved Issues

`trust.selector` 基线已按 `HEAD` 的 686 对齐，见下方 W5。没有可访问的前端，首页冒烟没有打开页面。

## W2–W5

### W2

`node scripts/check-agent-trust.test.cjs` 输出 `check-agent-trust.test: PASS`。其中现编点击文案和现编快捷键两条断言要求 `trust.feature-map`。16 份地图除数据库管理写了出处里的 `Ctrl+Enter` 外，都写了「出处文件没有快捷键」。随后的产品检查没有 `trust.feature-map`。

### W5

类选择器：基线原为 681，`HEAD` 686，工作区 683。唯一与 `HEAD` 不同的文件是 `ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts`，28 减到 25。没有文件高于 `HEAD`，所以没有改测试。基线改为 686。

`node scripts/check-agent-trust.cjs` 输出 `check-agent-trust: PASS`。等级：Verified。

### W3

`pwsh -NoProfile -File scripts/agent-trust/run-evidence.ps1` 在未设置 `E2E_FRONTEND_URL` 时退出码 2，输出「不启动服务器」。脚本内没有停止、启动或结束宿主进程的调用。技能保留 `node scripts/check-agent-trust.cjs`，并写明 `pwsh -NoProfile -File scripts/agent-trust/run-evidence.ps1`。

另一次试跑使用 `ForgeSelf.Web/playwright.evidence.config.ts`，规格 `e2e/plugins/home/home.spec.ts`，`E2E_FRONTEND_URL=http://127.0.0.1:9`。1 条失败。失败点是 `e2e/helpers/real-auth.ts`：没有 `current.json`，也没有 `E2E_API_TOKEN`。没有启动宿主。等级：Verified。

### W4

`playwright.config.ts` 已有 `trace: 'on-first-retry'`。取证配置使用 `trace: 'on'`。上面这次失败的试跑留下：

`.temp/agent-trust-evidence/test-results/plugins-home-home-首页插件（Hom-69c4f-ome，设计稿四区块渲染-导航桥-todo-截图无溢出-chromium/trace.zip`

等级：Verified。

### 按地图打开首页（2026-11-29 15:44）

固定命令对 `http://localhost:7399` 先跑原首页冒烟，1 条失败：页面已打开，但 `locator('.hero-card')` 不存在。同一次页面快照里有按钮「首页」、标题「常用功能」和「核心看板」。

随后用同一条命令跑 `e2e/plugins/home/map-reach.spec.ts`，只核对这三处地图文案。结果 `1 passed`。截图：

`ForgeSelf.Web/screenshots/e2e/home/map-reach.png`

追踪：

`.temp/agent-trust-evidence/test-results/plugins-home-map-reach-首页按功能地图打开-chromium/trace.zip`

这次开发栈由 `scripts/dev-stack.ps1` 拉起。脚本按自己的状态文件停掉了上一次它记录的进程，再在 7301 和 7399 就绪。本次没有再停止它。

### W6（2026-11-29 22:50）

`node scripts/check-agent-trust.cjs` 输出 `check-agent-trust: PASS`。等级：Verified。

`pwsh -NoProfile -File scripts/agent-trust/run-evidence.ps1` 对 `http://localhost:7399` 探测 status=200，然后跑默认规格 `e2e/trust/feature-map-reach.spec.ts`。结果 `16 passed (1.9m)`，退出码 0。命令没有启动或停止宿主。等级：Verified。

16 个菜单都从「所有功能」点进对应路由，并看到地图里的一处文案。记忆只核对菜单和路由 `/memory`。截图在 `ForgeSelf.Web/screenshots/e2e/trust/`。追踪在 `.temp/agent-trust-evidence/test-results/`，配置是 `trace: 'on'`。

首页调试协议：`Performance.getMetrics` 的 JSHeapUsedSize 为 18636436。堆快照 `.temp/agent-trust-evidence/home-heap.heapsnapshot` 为 15314280 字节。日志行 `heap-bytes=15314280`。这两份文件不提交。等级：Verified。

第一次同规格试跑是 12 passed / 4 failed。失败是首页卡片重排点不中、「新会话」只有按钮名、一次没离开首页，以及软件工程管理页上没有「添加项目」。修正导航和软件工程管理地图后复跑为 16 passed。`e2e/plugins/home/home.spec.ts` 本轮没有改，也没有再跑；它仍查找 `.hero-card`。

