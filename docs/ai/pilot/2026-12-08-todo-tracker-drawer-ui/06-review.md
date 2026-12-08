# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **创建与详情共用抽屉壳**：减少顶栏字段噪音；创建成功即上下文切换到同条详情，符合「记完接着补」动线。
2. **详情先读后改**：齐备项摘要展示 + 按需编辑，避免六段手风琴全开即空。
3. **store 不在 create 内 selectTodo**：由 Composer 统一选中，避免双选与抽屉状态竞态。
4. **dev-stack InstanceId**：与 main 的 OpenPath 正交，合并时两参数均保留。
5. **dist 仍 gitignore**：交付依赖 `build-plugin-web`；版本号 bump 在 plugin.json / package.json。

### 风险与剩余
6. **全量 Smoke 未在本机闭环**：dll 锁定；建议在无运行宿主时复跑契约四命令。
7. **Playwright e2e 未本卡执行**：依赖 CI 或后续 e2e 卡补跑。