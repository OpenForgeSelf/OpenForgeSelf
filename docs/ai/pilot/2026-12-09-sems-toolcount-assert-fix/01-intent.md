# 01 · Intent — sems 工具计数断言修复

## 用户指令

> 把 46b16c5f 那个断言也同步到 main

## 目标

- main 上 `Apply_Registers_EngineeringPluginService_Without_Changing_Tool_Count` 守卫测试转绿（23 → 24）。
- 基线对表闭环：判责归属 46b16c5f 的红就地修复，不再以「非我的红」挂账。

## 成功判据

- 该测试单跑通过；Sems 相关后端测试子集内此红消失。
- 差异仅限断言文件一处（严格圈定范围）。
