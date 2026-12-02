# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **判据选型**：改 `if (-not $?)` 而非预置 `$LASTEXITCODE=0`——预置只是止血（12-01 wrapper 做法），
   掩盖「子脚本 throw 不更新 $LASTEXITCODE」的另一半缺陷；`$?` 恒已定义且语义即「上一条命令是否成功」，
   是 PowerShell 判子脚本成败的正解。
2. **影响面**：仅 release-local.ps1 六处判据 + 注释；子脚本零改动；参数面不变
   （-Sign / -UpdateDir / -SkipFrontend / -Version 语义均不变）。

### 风险与剩余
3. `if (-not $?)` 无法捕获「子脚本 stderr 有报错但 exit 0」类软失败——发布链历史一直如此，不在本卡范围。
4. **遗留独立隐患（未修，待批）**：publish-host.ps1 对 Tray 直接 `dotnet publish -r win-x64`，
   依赖增量还原缓存里的 rid assets（12-01 R3 NETSDK1047 实证）；本机 obj 已补齐故未再炸，
   干净环境首次发布仍会炸。修法（待用户批准）：发布 Tray 前补 `dotnet restore -r win-x64`。
