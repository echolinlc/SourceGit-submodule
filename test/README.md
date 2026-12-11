# 批量子模块验证套件

这些套件都放在 `src/test`，验证 `src/src/Batch`（批量操作内核）、批量拉取/提交流程和向导 UI。

## 前置条件

本机 .NET SDK 在 `E:\ai_test\SourceGit-submodule\dotnet`。运行脚本会自动设置 `DOTNET_ROOT` 和 `PATH`。

## 运行全部本地套件

```powershell
pwsh -File E:\ai_test\SourceGit-submodule\test\run-all.ps1
```

也可以在 IDE 中打开 `src/test/SourceGit.Tests.slnx`，其中已包含当前所有测试项目和主工程依赖。

## 套件

| 目录 | 覆盖 |
|---|---|
| `p1-planner` | 批量计划、按名称/路径/仓库版本解析 |
| `p5-tag` | tag 自增、预发布后缀、冲突检测 |
| `p6-matrix` | 批量操作矩阵 |
| `p7-nested` | 父/子/孙嵌套子模块 |
| `p8-selection` | 选择解析 |
| `p10-ui` | 无头 Avalonia UI 与向导端到端 |
| `p11-discovery` | 本地扫描、远程项目枚举、OneDev 页面解析 |
| `p12-direct` | 远程直连模式 |
| `p13-model` | 批量计划、执行、隔离、回滚、验证 |
| `p14-two-stage` | 批量拉取候选、批量提交发布、结果确认流程 |
| `p15-batch-commit` | 批量提交发布预览，检查确认变更集不重复 |

`_p2verify` 是早期验证，依赖本机 OneDev 服务，因此不加入 `run-all.ps1`，但已纳入 `SourceGit.Tests.slnx`。
