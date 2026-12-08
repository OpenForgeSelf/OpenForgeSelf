# Mini Task — 插件 Git 源码地址与拉取 + 管理交互提示

> Task ID：2026-12-08-plugin-git-source-ui｜轻量形态

## Intent

插件市场与设置页缺少按插件配置 Git 仓库、拉取源码到 `src/` 的界面；多数操作失败只写控制台。需复用既有 `plugin.source.*` 与 GitHub 绑定能力，并补齐用户可见反馈。

## Spec

- 后端：`GET/PUT /api/plugin/{id}/source`、`POST .../source/pull`；地址落 `.forge/source.json`；拉取只动 `src/`（克隆或 `pull --ff-only`），已绑定 GitHub 且开启自动附凭据时带 `http.extraheader`。
- 前端：`PluginSourcePanel.vue`（市场弹窗、详情「源码仓库」、设置页「源码」）；设置页插件列表改为真实 API，去掉假数据。
- 交互：启用/禁用/更新/导入导出/卸载等成功或失败均 `ElMessage`；区分「更新版本」与「拉取源码」文案。

## Interaction Design

- 保存地址 → 可拉取；GitHub 未绑定时提示公开/私有差异 + 绑定入口。
- 拉取 → toast 含服务端原因（无 git、src 非空拒绝覆盖、私有库无凭据等）。
- 五态：加载（v-loading）、空（未填地址）、出错（toast + 行内）、正常。

## 验收标准

- AC1：`SaveSource` 拒绝非 https；空串清除；往返读写 `source.json`。
- AC2：未保存地址时 `PullSource` 提示先保存。
- AC3：`src/` 非 git 且非空时拒绝覆盖。
- AC4：设置/市场/详情可打开源码面板并保存+拉取（手验或单测锚定 API 层）。
- AC5：插件列表页切换启用、更新失败等不再仅 `console.error`。

## Plan / Allowed

Api：`PluginController`、`PluginHostTools`、`PluginSourceGitDto`；Web：`PluginSourcePanel`、`PluginsPanel`、`PluginStore/Detail/Updates/ImportExport` 等提示；测试 `PluginSourceGitTests.cs`。

**Forbidden**：不改 `plugin.json` 冻结字段；不自动替换 `versions/` 当前包。

## 验证

`dotnet test --filter PluginSourceGitTests`；`dotnet build ForgeSelf.Api.csproj -p:BuildProjectReferences=false`；前端 `pnpm -C ForgeSelf.Web lint`（环境具备时）。