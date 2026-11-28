# 06 Review（主线实现自审结论）

## Final Decision
APPROVED

## 审查范围
- diff 范围：后端 5 文件（GitStatusService 新建 464 行 / ProjectService / ProjectsController / SemsPlugin / ToolExtensions）+ 测试工程 4 文件 + 前端 6 文件 + slnx + 03 文档，无越权文件（宿主仅 SemsControllerTests 构造器适配）。
- 规格符合性：初版实现（四组 + isRepo=false）与 03 需求文档拍板冲突，已重写为恰两组 + GitUnavailable→200；重写后逐 AC 对照无遗留（见 05-evidence.md 映射）。
- 只读纪律：全链路仅 `git status` 一条查询命令，ArgumentList 传参，无任何写操作（G-AC2）。
- 旧树隔离：wt-sems-git-panel 未提交旧实现一字未动，两版不混线（用户既定纪律）。

## 发现与处置
- `? src/` 折叠目录实测发现 → `--untracked-files=all` 修正（文档 U1 + 代码注释同步）。
- ForgeSelf.Api.Tests 两处 `new ProjectsController(service)` 因构造器新参编译失败 → Moq stub 补参，16/16 复绿。
- 中文路径、路径含空格、重命名 origPath 消费均有单测锁定。

## 遗留声明
- 51888 网关跑旧构建，Git 端点/工具未部署（宿主更新由用户执行，属部署面非本卡范围）。
- wt-sems-git-panel 旧树处置（删/留）待用户拍板。
