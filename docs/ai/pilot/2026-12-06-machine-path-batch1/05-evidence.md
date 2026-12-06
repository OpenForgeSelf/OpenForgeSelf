# 证据 — 2026-12-06-machine-path-batch1

## 验收结果（2026-12-06 实测；来源等级：Verified——全部命令本机实际执行，输出原文见下）

| 验收项 | 结果 |
| --- | --- |
| `check-commit-hygiene.ps1 -Staged`（5 文件 6 行） | PASS，hits=0 |
| 非证据区机器标识检索（hygiene.denylist 词表，排除 docs/ai、11-troubleshooting、05-guides） | 空 |
| 国标号 GB/T 数字形似误命中 | 已用排除式确认非个人标识 |
| host-api-token.ts 等价性 | 默认路径 `${USERPROFILE ?? HOME}/.forgeself/...` 与原硬编码同指用户主目录；显式 env 优先级不变 |

## 证据命令

```bash
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/check-commit-hygiene.ps1 -Staged
# check-commit-hygiene: PASS (files=5 lines=6 hits=0)

# 机器标识检索：用 .forgeself/commit-hygiene.denylist.txt 词表对非证据区跑 git grep，结果空
# （检索词为本地拒绝列表词条，按铁律 1 不入库，仅记规则 ID）
```

## 备注

- 本批为棘轮存量行清理（pre-commit 只拦新增行，存量按批准批次推进）。
- docs/ai/pilot 与 docs/11-troubleshooting 证据区另有约 650 处 abs-drive/abs-unc/abs-posix 存量，属后续批次。
