# Evidence — pluginApi.ts lint 修复

## Verified（实测来源：本机命令直跑，exit code + 输出正文）

- AC1 验证（2026-12-09）：
  - 命令：`pnpm -C ForgeSelf.Web lint`
  - 修复前：`✖ 33 problems (1 error, 32 warnings)`，exit 1；error 为 `pluginApi.ts 345:7 no-useless-assignment`
  - 修复后：`✖ 32 problems (0 errors, 32 warnings)`，exit 0
- AC2 验证（2026-12-09）：
  - 命令：`pnpm run type-check`（`vue-tsc -b`）
  - 结果：exit 0，无输出（通过）——TS 定值分析确认 catch 必抛时 try/catch 后 `body` 已赋值，去掉初始化器不引入编译错误。

## Derived（推断，未经独立实测）

- warning 32 条为存量 any/格式类，本次未触碰，数量与修复前一致（由 lint 输出对比得出）。
