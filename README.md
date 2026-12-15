# 玄风桌面版 · XuanFeng Desk

<div align="left">

![Platform](https://img.shields.io/badge/platform-Windows%207%2B-0078D4?style=flat-square)
![.NET](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?style=flat-square)
![UI](https://img.shields.io/badge/UI-WPF%20%C2%B7%20Fluent%20Design-2B88D8?style=flat-square)
![License](https://img.shields.io/badge/license-AGPL--3.0-blue?style=flat-square)
![Build](https://img.shields.io/github/actions/workflow/status/MCPE-XuanFeng/XuanFengDesk/build.yml?style=flat-square&label=build)

</div>

> [XuanFeng](https://github.com/MCPE-XuanFeng/XuanFeng) 的 Windows 桌面重制版。
> 上游是 Android 上基于 Material Design 3 的 PocketMine-MP / Nukkit 服务端管理工具；
> 本项目用 **C# / WPF** 重写，界面按 **Fluent Design** 重新设计。

---

## 特性

| | |
| --- | --- |
| **单文件 132 KB** | 不需要 .NET SDK、NuGet、WebView2，只依赖系统自带 .NET Framework 4.x |
| **绿色便携** | 配置写在 exe 旁的 `data\`，整包拷走即可迁移 |
| **多实例管理** | 同时维护多个服务端，一键启停、崩溃自动重启 |
| **实时控制台** | ANSI 256 色解析、命令历史、快捷指令、日志导出 |
| **依赖诊断** | PE 导入表静态分析 + 运行期退出码探测，秒定位"双击闪退" |
| **图形化配置** | `server.properties` 可视化编辑，插件启用/禁用 |
| **Fluent 界面** | Mica 材质、亚克力模糊、深色标题栏、自绘动画控件 |

---

## 快速开始

### 方式一：直接运行

1. 从 [Releases](../../releases) 下载 `XuanFengDesk-Windows.zip`
2. 解压，双击 `XuanFengDesk.exe`
3. 左侧「我的服务器」→ **＋** → **导入开服包目录**
4. 选择含 `PocketMine-MP.phar` 的文件夹，例如 `0.14.x开服包重制版\PocketMine`
5. 点 **启动**，界面自动跳到控制台

### 方式二：命令行直达

```bat
XuanFengDesk.exe "D:\0.14.x开服包重制版\PocketMine"
```

---

## 界面

| 页面 | 功能 |
| --- | --- |
| **仪表盘** | 实例列表、启停控制、PID/CPU/内存/运行时长、运行环境诊断卡片 |
| **控制台** | 实时 stdout/stderr、命令输入（↑↓ 历史）、快捷指令、导出日志 |
| **文件管理** | 目录浏览、双击编辑、新建/重命名/删除 |
| **插件与配置** | 插件清单（启用/禁用/删除）、`server.properties` 图形化编辑 |
| **设置** | 深/浅主题、强调色、亚克力、实例级参数、ANSI 开关 |

---

## 与上游的功能对应

| 上游 Android | 桌面版 | 说明 |
| --- | --- | --- |
| `MainActivity` | 仪表盘 | 多实例、启停、实时采样 |
| `ServerUtils.runPocketMine()` | `ServerRuntime.BuildArgs` | `php -c php.ini PocketMine-MP.phar` |
| `ServerUtils.runNukkit()` | 同上 | `java -Xms.. -Xmx.. -jar *.jar` |
| `ServerUtils.findServerEntry()` | `ServerScanner.Scan` | 逐级探测 phar → 源码入口 → jar |
| `ConsoleActivity` | 控制台页 | ANSI 解析、命令历史 |
| `FileManagerActivity` | 文件管理页 | 浏览/编辑/删除 |
| `TextEditorActivity` | 独立编辑窗口 | GBK/UTF-8 自动识别并按原编码写回 |
| `PhpManager` | 依赖诊断 | 静态分析 + 运行期探测双保险 |
| `AppSettings` | 设置页 | 主题/强调色/参数 |

### 桌面端的两处关键改动

**1. 不再需要 busybox / PTY**

上游为绕过 Android 上 `stream_isatty()` 为假导致命令被吞的问题，要用 `busybox script` 造伪终端。
Windows 下进程本身持有实名控制台管道，直接写 stdin 即可——命令输入是真实生效的。

**2. 闪退自动诊断**

上游遇到 `php.exe` 起不来，用户只能看到 CMD 一闪而过。桌面版在进程 3 秒内异常退出时
自动探测解释器，把加载器退出码翻译成人话写进控制台。

---

## 实测记录：0.14.x 开服包

测试包：`0.14.x开服包重制版`（Genisys 1.1dev，Minecraft v0.14.3 alpha，protocol 70，PHP 7.0）。

**识别结果全部正确**

```
服务端类型 : pocketmine
入口文件   : PocketMine-MP.phar
PHP 解释器 : bin\php\php.exe   (x86)
插件       : 15 个
端口       : 19132
```

phar manifest：`name=Genisys, version=1.1dev, api=2.0.0, minecraft=v0.14.3 alpha, protocol=70`

### 发现的真实缺陷

`php.exe` 导入表声明 15 个依赖，其中 11 个 `api-ms-win-crt-*.dll` 在测试机上不存在：

```
MISSING api-ms-win-crt-runtime-l1-1-0.dll
MISSING api-ms-win-crt-stdio-l1-1-0.dll
MISSING api-ms-win-crt-heap-l1-1-0.dll
...（共 11 项）
```

运行期探测返回 `0xC000007B`。

> **重要经验**：UCRT apiset 缺失时，Windows 加载器会**误报成 007B（格式错误）**，
> 而不是直觉上的 0135（找不到 DLL）。仅凭退出码会误判成"位数不符"，
> 必须和导入表交叉验证。

这正是原版 `运行服务器.cmd` 双击闪退的根因。桌面版对此提供：启动前预检告警、
退出后自动诊断、以及仪表盘上的「安装运行库 / 打开目录 / 重新扫描」闭环。

### 附带发现

开服包 `bin\php\` 下混着 7 个 **x64** DLL（`glib-2.dll`、`gmodule-2.dll`、`libenchant.dll`、
`libpq.dll`、`libsasl.dll`、`php7apache2_4.dll`、`php7phpdbg.dll`），而 `php.exe` 是 x86。

它们不在启动路径上（`php.exe` 直接依赖仅 `php7ts.dll`、`WS2_32`、`KERNEL32`、`VCRUNTIME140` 及 UCRT apiset），
所以不影响启动；但启用 `enchant` / `pgsql` 扩展就会踩坑。

---

## 构建

### 前置要求

- Windows 7 SP1 或更高
- .NET Framework 4.x（系统自带）
- **无需** .NET SDK、NuGet、Visual Studio

### 本地构建

```powershell
.\build.ps1                 # 输出 build\XuanFengDesk.exe
.\build.ps1 -Run            # 编译并启动
.\build.ps1 -Configuration Debug
```

脚本会动态探测 `csc.exe` 与 GAC 中的 WPF 引用程序集，因此在开发机和 CI 上都能用。

### 测试

```powershell
# 25 项功能自测（传开服包目录可测真实识别链路）
XuanFengDesk.exe --selftest "D:\0.14.x开服包重制版\PocketMine"

# 端到端：真实启动 → 采样 → 发命令 → 停止
XuanFengDesk.exe --selftest "D:\0.14.x开服包重制版\PocketMine" --run
```

结果同时写入 `data\selftest.log`。无样本时相关检查标记为 `SKIP` 而非失败。

**当前状态：25 项通过 / 0 失败**

自测实际抓出并修复的缺陷：

| # | 缺陷 | 后果 |
| --- | --- | --- |
| 1 | `MiniJson` 对截断 JSON 的 `Substring` 越界 | 配置损坏时启动崩溃 |
| 2 | `ServerLayout.Kind` 默认值写死 `"pocketmine"` | 空目录被误判，错误提示永不触发 |
| 3 | UCRT apiset 被错列入系统 DLL 白名单 | **依赖齐全的假阳性**，掩盖真实故障 |
| 4 | 配置目录硬编码 `%APPDATA%` | 受限环境启动即崩 |
| 5 | `FluentNavItem` 同一控件加入两个父容器 | `InvalidOperationException` |
| 6 | 无界面模式下 `Win.Dispatcher` 为 null | 空引用 |

---

## 源码结构

```
src/
├── App.cs            应用单例：全局状态、实例启停、日志总线、闪退诊断
├── SelfTest.cs       无头自测（--selftest / --run）
├── Theme.cs          Fluent 设计令牌（色板/圆角/阴影/Mica）
├── Native.cs         DWM 亚克力、深色标题栏、拖拽
├── Controls.cs       FluentButton / FluentNavItem / FluentSwitch / 图标字形
├── MainWindow.cs     壳层：标题栏 + NavigationView + 内容宿主
├── DashboardPage.cs  仪表盘：实例列表、启停、采样、环境诊断
├── ConsolePage.cs    控制台：ANSI 解析、命令历史、日志导出
├── FilesPage.cs      文件管理 + 独立编辑器窗口
├── PluginsPage.cs    插件清单 + server.properties 编辑
├── SettingsPage.cs   外观/运行/实例参数/关于
├── ServerEngine.cs   服务端发现、参数构建、进程托管、编码探测
├── PeInspector.cs    PE 导入表解析 + 依赖探测 + 退出码翻译
├── Config.cs         极简 JSON 读写（内置解析器）
└── Dialogs.cs        文件夹选择、文本输入对话框
```

---

## Fluent Design 实现

全部控件自绘，不依赖任何 UI 库：

| 组件 | 实现 |
| --- | --- |
| Mica 背景 | 多层 `RadialGradientBrush` + `LinearGradientBrush` 合成 `DrawingBrush` |
| 亚克力 | P/Invoke `SetWindowCompositionAttribute` + `ACCENT_ENABLE_ACRYLICBLURBEHIND` |
| 深色标题栏 | `DwmSetWindowAttribute` 的 `DWMWA_USE_IMMERSIVE_DARK_MODE`（含旧版本号回退） |
| 自定义标题栏 | 无边框 + `WM_NCLBUTTONDOWN` 拖拽 + 自绘窗口按钮 |
| 按钮 | `ControlTemplate` 重写，悬停/按下用 `ColorAnimation` 做 120ms 缓动 |
| 导航项 | 圆角 pill + 左侧 3px 强调色指示条 |
| 开关 | 自绘 ToggleSwitch，滑块 `ThicknessAnimation` |
| 卡片 | 1px 半透明描边 + `DropShadowEffect` |
| 提示条 | 右下角淡入淡出 Toast |

色板、圆角、阴影集中在 `Theme.cs`，深/浅两套一一对应。

---

## 已知限制

- 仅 Windows（WPF）。真 Mica 需 Win11 22000+，Win10 回退为亚克力近似。
- FRP 内网穿透页未实现（桌面端通常无需）。
- `pocketmine.yml` 仅只读展示；图形化编辑覆盖 `server.properties`。
- 未做 PHP 扩展自动下载（Android 端用的是专用构建，Windows 侧应使用官方 PHP for Windows）。

---

## 贡献

见 [CONTRIBUTING.md](CONTRIBUTING.md)。提交前请确保 `.\build.ps1` 与 `--selftest` 均通过。

---

## 致谢

- [MCPE-XuanFeng/XuanFeng](https://github.com/MCPE-XuanFeng/XuanFeng) — 上游项目
- [BlueLight-PMMP](https://github.com/BlueLightJapan/BlueLightAPP) — 上游的上游
- [PocketMine-MP](https://github.com/pmmp/PocketMine-MP) — 服务端内核

---

## 许可

[GNU AGPL-3.0](LICENSE)

本项目是自由软件：你可以再分发之和/或依照由自由软件基金会发布的