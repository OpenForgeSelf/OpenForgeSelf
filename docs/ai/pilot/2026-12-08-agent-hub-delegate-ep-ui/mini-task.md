# Mini Task — AgentHub 委派项目下拉与 Element Plus 表单

> Task ID：2026-12-08-agent-hub-delegate-ep-ui｜轻量形态

## Intent

委派表单「工作目录」改为可选「项目」下拉（`GET /api/projects`）；AgentHub 插件界面原生表单与手搓弹层统一为 Element Plus（ElDialog / ElSelect / ElInput 等），并与 main 已有「去掉 ok-btn 皮肤」口径对齐；图片模式玻璃弹窗规则迁移到 ElDialog。

## Interaction Design

- 发起委派：项目 `ElSelect` 可清空；清单失败 / 为空各有说明。
- 登记 / 授信 / 模型 / 安装：`ElDialog`；图片模式下半透明玻璃面。
- 按钮仅 `el-button` 的 `type`/`size`，不叠 `ok-btn` 皮肤。

## 验收标准

- AC1：委派可不选项目；选项来自共享项目清单，加载失败有空态文案。
- AC2：登记/授信/模型/安装弹窗为 ElDialog；`imageModeModal.spec.ts` 断言 ElDialog 选择器。
- AC3：`pnpm -C Plugins/AgentHub/web test` 全绿。

## Plan / Allowed

`Plugins/AgentHub/web/src/*`、`http.ts` 的 `listSharedProjects` 返回形态。

## 验证

`pnpm -C Plugins/AgentHub/web test`；`pnpm -C Plugins/AgentHub/web run build`。