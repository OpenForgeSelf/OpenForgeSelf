# Evidence（05）

## 门禁（Verified）

```
pnpm -C ForgeSelf.Web exec vitest run \
  ../Plugins/AIAgent/web/src/assistant/project.pick.test.ts \
  ../Plugins/AIAgent/web/src/assistant/project.panel.test.ts \
  ../Plugins/AIAgent/web/src/assistant/assistant.layout.test.ts
→ 20/20 通过

pwsh scripts/build-plugin-web.ps1 -Plugin AIAgent
→ exit 0，dist/index.js 含 project-pick / project-picks 标记
```

## AC

- **AC1/AC2**：`project.pick.test.ts` 锁住目录页列表渲染、点击 `selectProject` 且不 emit `open`；`useAgentSession.selectProject` 保留工作区 layer。
- **AC3**：`isProjectBound` 锁定语义不变（project.panel.test.ts 14 例仍绿）。
- **AC4**：出树构建通过（见上）。