# 01 Intent — t_8e3b3b63

> 阶段：Stage 1｜为什么有这张卡。

## 来源

- 源头卡 t_c3d53312（Vault UI）验收发现 `pnpm --dir ForgeSelf.Web build` exit 2，报 **1231 个 TS 错误**，全部位于存量文件（该卡 6 文件 0 错误，零因果）。
- fe 已给归属证据：三文件 `git status` 干净 = HEAD 原文。tl 独立取证复核：错误分布 = DbAdminView.vue 824 + SmartTerminalView.vue 406 + e2e/trust/feature-map-reach.spec.ts 1；非这三文件错误 = 0。

## 意图

1. **先定性再动手**：确认是工具链/配置问题还是代码类型缺口，不允许盲目大改。
2. 修复后全仓 build 恢复绿（AC1），且 lint / test 不引入新红（AC3）。
3. 若定性为工具链/配置问题，修复方案落盘 ADR 短评（AC2）。

## 非目标

- 不重构两个插件 SFC 的业务代码。
- 不改插件 web 包的依赖安装方式（除非定性要求）。
- 不动 e2e 测试语义（仅修一处 import 代码错）。
