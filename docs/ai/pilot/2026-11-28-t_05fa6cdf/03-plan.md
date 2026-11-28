# 03 Plan — 执行方案

前置事实：本 worktree @ 4a16726d = ba386cc3(==main) + merge 父卡分支（串行门内取父卡成果，零文件交集）。

## 步骤
1. **§0 预飞**：工作日记（done）
2. **串行门**：基 == main 确认；merge 父卡分支取基线与 hooks 依赖 → merge 4a16726d 全门禁绿（done）
3. **预检① NO_PROXY**：curl 死端口探针；现值 502 假红 → 规则值 `localhost,127.0.0.1,::1` rc=7 真绕行（done）
4. **预检② TEMP**：可写探针 + `.temp/tmp` 重定向注入（done）
5. **预检③ 缺件**：SQLite 双 DLL + 15/15 插件 dist（`pnpm install && pnpm build` 逐插件）+ deps 盘点（done）
6. **深档全量**：playwright 默认 config，workers=4 retries=0 list reporter，日志重定向 `.temp/e2e-full-20261128-1.log`（done：254/144/93/5/12，8.9m）
7. **提取与裁决**：编号错误区 93 块解析 → 结构化 JSON；93 份 error-context 快照 1:1 主证据；逐红归 A-G 七类（done）
8. **基线追加**：e2e 段 v0→v1（生成器产出 → 人工审查 → 文件手术 46→162 行，后端段逐字节未动）；双向机械对账 MATCH=93（done）
9. **pilot 00-07 + 提交**：工件链补齐规范索引 → commit（Pilot trailer）→ request-review（本步）

## 闸门
- 闸门1（规格批准）：tl 派卡体即规格（board 惯例）
- 闸门2（成果验收）：request-review → @qa 亲跑核对日志↔基线逐条一致、@review 盯基线 diff
- 闸门3（提交）：merge 归 @tl（review 放行 + qa 绿证后）

## 备用路径
globalSetup fail-fast → 重跑一次；端口占用 → 7102/7002 预检已空；Chrome 缺失 → channel:'chrome' 本机在位。
