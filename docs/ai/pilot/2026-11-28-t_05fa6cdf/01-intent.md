# 01 Intent — e2e 全量基线实测 + 基线文件 e2e 段 v1

- 卡：t_05fa6cdf（assignee: impl，父卡 t_4a95ae8f 已 review approved）。
- **意图**：基线单一来源 `scripts/test-baseline.txt` 已由 0号卡落地（后端段 v1=38 红实测；e2e 段 v0=Unknown）。本卡补齐 e2e 段 v1，使 qa 对表机制覆盖 e2e 维度（DoD5）。
- **为什么现在做**：0号卡交付留了 e2e v0=Unknown 缺口——qa 对所有后续卡的对表在 e2e 维度处于盲区。
- **成功定义**：同一基线文件追加 e2e 段 v1（同一段式、单一来源），证据头齐（as-of SHA/日期/命令档位），每条红有归属裁决，环境红不进基线，与旧数字「e2e 82 failed」差异裁决在案。
- **非目标**：不修任何 e2e 红、不改 e2e/生产代码、不新建 docs/ai/ 下第二个基线文件、不改门禁脚本（对表接线属公共契约变更须 ADR）。
