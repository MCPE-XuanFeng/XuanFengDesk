## 改动内容

<!-- 一句话说明这个 PR 做了什么 -->

## 为什么

<!-- 解决什么问题？关联 Issue？ -->

Closes #

## 类型

- [ ] 缺陷修复
- [ ] 新功能
- [ ] 重构（无行为变化）
- [ ] 文档
- [ ] 构建 / CI

## 影响范围

<!-- 勾选受影响的模块 -->

- [ ] `src/App.cs`（全局状态、实例启停）
- [ ] `src/ServerEngine.cs`（服务端发现、进程托管）
- [ ] `src/PeInspector.cs`（依赖诊断）
- [ ] `src/Theme.cs` / `src/Controls.cs`（Fluent 控件）
- [ ] `src/MainWindow.cs`（壳层）
- [ ] 页面：`Dashboard` / `Console` / `Files` / `Plugins` / `Settings`
- [ ] `src/SelfTest.cs`（测试）
- [ ] `.github/`（CI）

## 验证方式

<!-- 必填：怎么证明这个改动是对的 -->

- [ ] `.\build.ps1` 编译通过
- [ ] `XuanFengDesk.exe --selftest` 通过（0 失败）
- [ ] `XuanFengDesk.exe --selftest <开服包目录> --run` 通过
- [ ] 手动验证：<!-- 描述操作步骤 -->

### 测试环境

- Windows 版本：
- 服务端类型/版本：<!-- 如 Genisys 1.1dev (0.14.3) / Nukkit -->

### 自测输出

```
<!-- 粘贴 data\selftest.log 的结论部分 -->
```

## 截图

<!-- UI 改动请附改动前后对比 -->

## 检查清单

- [ ] 未引入 NuGet 依赖
- [ ] 使用 C# 5 语法（无 `$""` 插值 / `?.` / `nameof`）
- [ ] 新增颜色同时补了深/浅两套色板
- [ ] 公开 API 有 XML 注释；不明显的逻辑写明了"为什么"
- [ ] 改动已记入 `CHANGELOG.md`
