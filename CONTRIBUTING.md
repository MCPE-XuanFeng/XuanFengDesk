# 贡献指南

感谢你对玄风桌面版的兴趣。本项目是 [XuanFeng](https://github.com/MCPE-XuanFeng/XuanFeng) 的 Windows 移植版。

## 开发环境

| 需要的 | 不需要的 |
| --- | --- |
| Windows 7 SP1+ | .NET SDK |
| .NET Framework 4.x（系统自带） | NuGet |
| 可选：Visual Studio 2019+ 或 VS Code | WebView2 运行时 |
| 可选：.NET Framework 4.x 开发包（装 VS 时附带） | Node.js / npm |

项目刻意保持"零依赖"：所有 UI 控件自绘，配置读写用内置的极简 JSON 解析器。
**提交 PR 时请勿引入 NuGet 包**——这会破坏 `build.ps1` 的免安装特性。

## 构建

```powershell
.\build.ps1              # 编译到 build\XuanFengDesk.exe
.\build.ps1 -Run         # 编译并启动
.\build.ps1 -Configuration Debug
```

`build.ps1` 会动态探测 `csc.exe` 与 GAC 中的 WPF 引用程序集，跨机器可用。

## 测试

提交前**必须**跑通：

```powershell
# 基础自测（不传样本目录时会跳过样本相关检查）
XuanFengDesk.exe --selftest

# 带真实开服包
XuanFengDesk.exe --selftest "D:\0.14.x开服包重制版\PocketMine"

# 端到端（真实启动/停止）
XuanFengDesk.exe --selftest "D:\0.14.x开服包重制版\PocketMine" --run
```

自测结论在 `data\selftest.log`，退出码即失败项数。

### 新增测试

在 `src/SelfTest.cs` 里加一段 `Check("名称", 条件, "详情")` 即可。
依赖外部样本的检查请用 `Skip("名称", "原因")`，避免在 CI 上误报失败。

## 代码约定

### 语言与目标

- C# 5 语法（`csc.exe` 4.7 编译器不支持 `$""` 插值、`?.`、`nameof` 等）
- 目标 .NET Framework 4.7，`/platform:anycpu`
- **不要**使用 `System.Text.Json`（.NET Framework 无此程序集），配置读写走 `MiniJson`

### 命名

- 类/方法/属性：`PascalCase`
- 私有字段：`_camelCase`
- 常量：`PascalCase`（如 `Glyph.Home`）

### UI

- 所有控件在 `src/Controls.cs` 中自绘，颜色/圆角/阴影统一取自 `Theme`
- 新增颜色请同时补 `Theme.Dark[]` 与 `Theme.Light[]` 两套色板
- 图标字形用 `Glyph` 常量（Segoe Fluent Icons），别硬编码字符

### 注释

- 公开 API 用 XML 文档注释
- **在意图不明显的地方写明"为什么"**，例如：

```csharp
// UCRT apiset 缺失时 Windows 加载器会误报 007B，
// 所以必须和导入表交叉验证，不能只凭退出码下结论。
```

## 提交 PR

1. Fork → 建分支（`feat/xxx` 或 `fix/xxx`）
2. 改动尽量聚焦，一个 PR 一件事
3. 确保 `build.ps1` 与 `--selftest` 均通过
4. PR 描述里说明：**改了什么、为什么、怎么验证的**
5. CI 会跑 `build.yml`，红了请先修

## 报告问题

请附上：

- Windows 版本（`winver`）
- `data\selftest.log` 内容
- 控制台里的诊断输出（尤其"闪退诊断"那几行）

若与具体开服包相关，说明服务端类型与版本（如 Genisys 1.1dev / PocketMine 0.14.3）。

## 许可

贡献即表示你同意以 [AGPL-3.0](LICENSE) 授权你的改动。
