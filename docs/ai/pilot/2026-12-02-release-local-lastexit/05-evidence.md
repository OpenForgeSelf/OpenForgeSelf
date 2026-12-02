# Evidence（05）

## 改前（缺陷现场，12-01 R1）
- 裸跑 `pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/release/release-local.ps1 -Sign`
  （build-frontend 全 [skip] 路径）：
  `release-local.ps1: 无法处理参数 '$LASTEXITCODE'，因为未设置该变量`，EXIT=1，
  artifacts/release 无本轮版本 zip（签名段未执行 = 无包）。

## 改后（12-02 实测，来源等级：Verified）
1. **解析门禁**：release-local.ps1 全文件 PowerShell 解析检查 → parse-errors=0。
2. **AC1 门禁**：复刻 R1 触发条件（StrictMode + build-frontend 全 [skip]）跑脚本头部门禁 →
   CHILD-OK，零 LASTEXITCODE 报错（改前此处必炸）。
3. **AC2 端到端**：用户原样命令
   `pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/release/release-local.ps1 -Sign`
   → EXIT=0，`ALL DONE in 85s`，日志零 LASTEXITCODE 报错；[skip] 路径走到（16 条 skip，
   即 R1 必炸路径）；签名段 ok（26s）；UpdateDir SHA256 复核 PASS（1 file rechecked）；
   独立 sha256sum 复算 = SHA256SUMS.txt 记录值一致。
4. 产物：`OpenForgeSelf-2.4.22.2612020850-win-x64.zip`（148.3 MB）落 updates 目录（项目上级），
   SHA256SUMS.txt 同批指向该包。

## AC3 说明（诚实边界）
`if (-not $?)` 对三类失败的覆盖属代码层语义验证（exit N≠0 / throw / 原生非零退出）；未构造
「子脚本故意失败」的注入实测。证据等级：AC1/AC2 = Verified，AC3 = 代码层覆盖。
