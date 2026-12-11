# 06 Review — agenthub-ci-worker-auto-install

## 结论（Final Decision）

放行。单文件、单分支、条件守卫式修复，风险 L1 与申报一致。

## 技术核对

- **判据选择**：`node_modules\typescript\package.json` 而非 `node_modules\.bin`——.bin 在 pnpm 布局是符号链接目录，Windows CI 上 Exists 判定跨符号链接有歧义；typescript 是 devDependencies 中提供 tsc 的实体包目录，判定稳定。
- **`--frozen-lockfile`**：lock 文件在库（pnpm-lock.yaml 实证），CI 可复现安装；本地已装时整个 Exec 被条件跳过，不触碰既有 node_modules。
- **engine WARN**：package.json engines node>=24，CI node 22 → pnpm 仅 WARN 不 fail（E1 日志实证 WARN 之下 install/build 正常语义），不构成阻塞。
- **幂等性**：AC2 本地冒烟通过；条件不满足时新增代码零副作用。
- **不修 dist 入库**：dist 不入库是正确取向（构建产物不入库），修复方向是让 CI 具备现场构建能力，而非提交产物绕过——与打包链「禁止带旧产物出包」铁律同向。

## 遗留

- 无阻塞项。engine 22 vs 24 的版本差属另一议题（CI 能构建即达标），不在本卡扩权。
