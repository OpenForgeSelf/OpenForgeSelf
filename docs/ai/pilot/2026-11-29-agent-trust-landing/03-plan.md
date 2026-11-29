# Plan

> 这是全部要做的事。实施时按编号顺序，做完一项把状态改成已做，并补那一项的证据。不要另写一份计划。

## 工作项

| 编号 | 状态 | 做什么 | 文件 | 完成判据 |
| --- | --- | --- | --- | --- |
| W1 | 已做 | 「如何进入」的菜单名和路由必须出现在出处文件里 | `scripts/check-agent-trust.cjs`、`scripts/check-agent-trust.test.cjs` | `05-evidence.md`：夹具 PASS；产品检查无新的 `trust.feature-map` |
| W2 | 已做 | 「如何使用」的点击或标题文案必须出现在出处文件里。有界面源码的地图至少一处。没有快捷键的地图写「出处文件没有快捷键」；写了快捷键就必须在出处里 | 同上，加上因此对不上的 `docs/feature-map/*.md`。只改对不上的文案，不改已经与 `plugin.json` 一致的菜单名和路由 | 夹具里现编点击文案失败；真实地图无新增 `trust.feature-map`；每份地图要么有出处中的快捷键，要么有「出处文件没有快捷键」 |
| W3 | 已做 | 一条固定命令运行已有插件冒烟并写出日志路径。技能改为指向这条命令，保留 `node scripts/check-agent-trust.cjs` | 新增 `scripts/agent-trust/run-evidence.ps1`；改 `.agents/skills/agent-trust-loop/SKILL.md`；改 `docs/04-standards/agent-trust-loop.md` | 脚本存在；技能里的命令和脚本路径一致；脚本不调用停止、启动或杀掉宿主的参数；试跑一条已有冒烟，05 记录真实输出 |
| W4 | 已做 | 查看现有 Playwright 配置有没有 trace。有则 W3 的命令打开并写出路径。没有则停止 | `ForgeSelf.Web` 下现有 Playwright 配置，以及 W3 的脚本 | 05 里有 trace 路径，或有「仓库没有现成追踪入口」 |
| W5 | 已做 | 查清类选择器 681、工作区计数、`HEAD` 计数各来自哪些文件，再决定改测试还是改基线 | `scripts/agent-trust/baseline.json`，以及查清后的 e2e 文件 | `node scripts/check-agent-trust.cjs` 不再报 `trust.selector`；若改了基线，05 列出多出来的文件 |
| W6 | 已做 | 在已经能访问的前端上，从「所有功能」打开每份地图的菜单名，确认路由和一处用法文案可见。首页用 Playwright 已有的调试协议记下性能计数和堆快照，文件只放 `.temp`，不入库、不新增依赖 | `ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`；`scripts/agent-trust/run-evidence.ps1` 的默认规格改为这份 | 05 记下每条通过或失败。堆快照文件存在且大小大于 0。不改 `home.spec.ts` 里已有的类选择器 |

依赖：W4 在 W3 之后。W2 与 W5 可以分开做，互不修改对方的文件。W5 不在 W2 里顺手改基线。

## 明确没有工作项的主张

| 主张 | 为什么没有待办 |
| --- | --- |
| C4 形式化验证 | 转写称为开放问题 |
| C5 纠正顺序、C6 约定写法、C7 目录和依赖 | 技能和检查已经在 |
| C9 整库禁注释 | `not-taken-decisions.md` 073 |
| C10 全库清债 | 转写允许先用 lint 止血，不立刻清干净 |
| C11 外循环机器人 | 073，直到用户明确要求把告警源接到自动修复 |
| C12 技能插件 Pystack | 转写没有可实施的内容 |
| 唯一写入方、例外复审 | 不是已读转写里的主张。现有检查保留，不扩大，也不删除 |
| 把地图搬进技能目录、用程序重写地图正文 | 技能已经指向 `docs/feature-map/`。重写会盖掉手写的用法说明 |

## Files To Change

下一项只改 W2 的文件。W3、W4、W5 在各自开工时再改，避免一份改动混入三项。

- `scripts/check-agent-trust.cjs`
  - reason: W2 增加「如何使用」文案和快捷键核对。
- `scripts/check-agent-trust.test.cjs`
  - reason: W2 的合法夹具和现编文案用例。
- `docs/feature-map/*.md`
  - reason: 只修正 W2 检查报出的、出处对不上的句子，或补上「出处文件没有快捷键」。
- `docs/feature-map/README.md`、`docs/04-standards/agent-trust-loop.md`、`.agents/skills/agent-trust-loop/SKILL.md`
  - reason: 与 W2 的新核对范围一致。

## Implementation Steps

1. 开工 W2 前重读本文件和 `02-spec.md` 的 W2 节。
2. 先改夹具，确认现编点击文案失败、合法地图通过，再改真实地图。
3. W2 的证据另写一节，不改写 W1 已经发生的命令输出。
4. W2 做完再按本表做 W5 或 W3。不在同一次改动里做两项。

## Test Plan

W2：`node scripts/check-agent-trust.test.cjs`，以及 `node scripts/check-agent-trust.cjs`。后者允许仍因 `trust.selector` 失败，不允许新增 `trust.feature-map`。

W3：按脚本的真实试跑记录，不把未运行写成通过。

W5：产品检查不再报 `trust.selector`。

## Verification

```bash
node scripts/check-agent-trust.test.cjs
node scripts/check-agent-trust.cjs
```

W3 开工后，验证命令改为该脚本的实际路径，写进当时的 04，不在本文件预写一条还不存在的调用。

## Plan 偏差记录

2026-11-29 15:02：此前 02 和 03 只写了 W1。本文件改为全量工作项。W1 的代码和 `05-evidence.md` 保持原样。

2026-11-29 15:30：W5 的基线取 `HEAD` 总数 686，不取工作区 683。工作区比 `HEAD` 少，没有新增类选择器需要改回角色定位。W3 的试跑没有可访问的前端，脚本按规格退出；另用取证配置执行了首页冒烟，在注入令牌前失败，trace 已留下。没有启动宿主。

2026-11-29 22:34：用户要求把还没做的主张做完。C4、C9、C10、C11、C12 保持不做，原因写在 `02-spec.md`「明确不做」。仍缺的是页面是否按地图打开，以及性能计数和堆快照。这两项列为 W6。进入方式按当前壳层：先点「所有功能」，再点功能名。地图正文里的「侧栏菜单」仍只表示 `plugin.json` 的菜单名。

2026-11-29 22:50：软件工程管理打开后的页面是「项目工作台」，地图里的「添加项目」不在这一屏。用法文案改成「项目工作台」，出处补 `Plugins/Sems/web/src/workbench/WorkbenchView.vue`。复跑 `16 passed`。
