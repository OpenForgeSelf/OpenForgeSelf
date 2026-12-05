# 06 Review（2026-12-05）

## 审查范围

package.json / scripts/release-local.cjs（新）/ scripts/release/build-frontend.ps1 /
三插件 web/package.json 版本 bump / plugin-development SKILL.md / pilot 工件。

## 发现与处置

| # | 发现 | 等级 | 处置 |
|---|---|---|---|
| R1 | `build-frontend.ps1` 插件段失败时先静默（`*> $null`）再重跑打印输出——多跑一遍构建才报错 | CONSIDER | 保留：pwsh 不回显 stdout 是历史坑（plugin-publish-verify 记载），首跑静默只为拿到 `$LASTEXITCODE`，重跑才可见；代价可接受 |
| R2 | `Invoke-PluginWebBuild` 每个插件构建前都跑一次 `pnpm install --dir ForgeSelf.Web`（幂等，已装时 ~1s） | CONSIDER | 保留：15 插件共 ~15s，换取「宿主依赖声明未装」这类半态自愈；比首插件前装一次更抗中途依赖变更 |
| R3 | 旧 `Invoke-PnpmBuild` 宿主段仍保留 `pnpm install --frozen-lockfile`（cwd=ForgeSelf.Web）；插件段新通道不带 frozen-lockfile | CONSIDER | 保留：插件依赖已统一进宿主，插件段无独立 lockfile 可 frozen；宿主段原样未动 |
| R4 | `release-local.cjs` 默认参数去重逻辑只对 `-Sign` 这一个默认值生效 | CONSIDER | 保留：包装层只固定注入 `-Sign` 一项，逻辑与需求一致（外部优先）；将来加默认值时该集合可扩展 |
| R5 | `.gitignore` 改动（+`memory/2026-12-04.md`）不属本批，未纳入提交 | OK | 留在工作树，归属用户 |
| R6 | 未跟踪 `Plugins/AIAgent/web/pnpm-lock.yaml`（12-05 09:56 生成，114 字节空壳 importers） | CONSIDER | 不入库：12-03 统一后插件已无独立依赖（所有插件 lockfile 均已删，`git ls-files` 0 命中）；该文件是本机 `pnpm install` 误触产物，内容空，留工作树不提交 |

## 门禁结果

- check-commit-hygiene: PASS (files=7 lines=100 hits=0)
- check-engineering-rules: PASS
- Pilot trailer 目录存在性：本目录（随本批创建）
- 真实打包：2.4.22.2612051031 出包 + SHA256 一致 + 包内 dist 字节一致（见 05）

## 结论

## Final Decision: APPROVED（自评，待 review 复核）

可以提交。发布链对「统一依赖后的插件」恢复可用，缓存判据与版本纪律对齐。
