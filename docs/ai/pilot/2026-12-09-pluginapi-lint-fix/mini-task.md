# Mini Task — pluginApi.ts readSource 无用初始化器 lint error 清零

> Task ID：2026-12-09-pluginapi-lint-fix｜轻量形态｜risk: L0（纯 lint 修复，无行为变更）

## Intent

`pnpm -C ForgeSelf.Web lint` 存量唯一 error（`pluginApi.ts:345` no-useless-assignment）导致 lint 契约命令 exit 1，阻塞「lint 0 error」收口。根因：`readSource` 中 `let body = {}` 初始值永不被读（try 内必然重新赋值，catch 内必然抛出）。

## Spec

- `ForgeSelf.Web/src/services/pluginApi.ts` 的 `readSource`：去掉 `body` 的无用初始化器 `= {}`，补一行中文注释说明定值依据。
- 不改任何运行时逻辑、不改函数签名、不动调用方。

## Interaction Design

无界面交互：纯 TypeScript 服务层静态修复，不涉及任何 UI/组件/样式。

## Plan / Allowed

- Allowed：仅改 `ForgeSelf.Web/src/services/pluginApi.ts`（1 处）。
- Forbidden：不动其它 lint warning（32 条存量 warning 归属另卡）；不动后端；不动 dist。

## Task

1. 去掉初始化器，加注释。
2. 验证：lint 0 error + vue-tsc type-check 通过。

## 验收标准

- AC1：`pnpm -C ForgeSelf.Web lint` 退出码 0，error 数为 0（warning 维持 32 条不变）。
- AC2：`pnpm run type-check`（vue-tsc -b）退出码 0——确认 TS 定值分析下 try/catch 后 `body` 已赋值。
