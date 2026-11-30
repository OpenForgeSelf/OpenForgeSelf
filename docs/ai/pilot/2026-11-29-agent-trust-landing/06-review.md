# Review

## 审查八问（逐项回答）

1. 实现是否满足 Intent：本批要求的进入文案核对已落地。运行应用取证仍留在后续，Intent 已写明本批不做。
2. 是否符合 Spec：菜单名和路由缺一或对不上出处时失败；16 份现有地图没有因此新增 `trust.feature-map`。
3. 是否超出 Scope：没有改基线、唯一写入方、业务页面和 e2e。
4. 是否改了不该改的文件：没有。
5. 测试是否覆盖验收：夹具测试通过，并包含现编入口必须失败的用例。产品检查只剩既有的类选择器失败。
6. 回归风险：合法地图若以后删掉 `plugin.json` 出处，会新失败。这是预期。
7. 架构是否不一致：仍用原来的 `trust.feature-map` 和 `selector-sources`，没有另起一套地图目录。
8. Evidence 是否够：两条命令的原文都在 05。
9. 问题类：无命中。不是缺陷类任务。

## Requirement Check

PASS。本批四条验收里，夹具、无新增地图失败、基线数字未改，均已发生。产品命令整体失败来自 Spec 明确排除的 `trust.selector`。

## Scope Check

PASS。

## Test Check

PASS。`check-agent-trust.test: PASS`。产品检查的唯一失败是 Spec 排除项。

## Architecture Check

PASS。

## Risk

L1。类选择器守卫对当前工作区仍是红的，后续信任闭环命令会被同一条拦住。

## Findings

- Minor：产品检查不能单独作为本批绿灯，因为既有 `trust.selector` 仍失败。已在 Spec 和 05 写明，没有用改基线换绿灯。

## Final Decision

APPROVED

W1 的结论保持。W2–W5 的证据在 05 后半。W6 复跑 `16 passed`，堆快照大于 0。`home.spec.ts` 的 `.hero-card` 不在本轮范围。C4、C9、C10、C11、C12 仍不做，原因在 `02-spec.md`。
