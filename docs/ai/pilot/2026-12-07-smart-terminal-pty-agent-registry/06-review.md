# Review（06）

## Final Decision: APPROVED

1. 根因与 PC-057 不变量一致：PTY 与 V2 双表不同步，修复为单入口 `TryLivePty`。
2. 守卫 G1 覆盖三工具 + 关闭后会话消失，非 Windows 环境测试 Skip 与 PC 台账一致。
3. 权限未放宽：写命令仍审批，无 `st_resolve_approval` 新增。
4. 范围限于 SmartTerminal + Api.Tests + §11 文档；版本补丁 2.2.1。

## 遗留

运行中宿主 :51888 需按 plugin-publish-verify 侧载 2.2.1 后对用户原始 `p04bbf97810` 场景做一次实机复验（未在本卡阻断合并）。