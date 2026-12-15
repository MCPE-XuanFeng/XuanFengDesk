# 更新日志

本项目遵循 [语义化版本](https://semver.org/lang/zh-CN/)。

## [1.0.0] - 2026-12-15

首个版本。XuanFeng 的 Windows 桌面重制版，使用 Fluent Design 重构界面。

### 新增

- **多实例管理**：导入开服包目录、新建空实例、实例列表、右键菜单（重命名/重扫/删除）
- **运行控制**：启动 / 停止 / 重启，崩溃自动重启（最多 3 次），PID / CPU / 内存 / 运行时长实时采样
- **实时控制台**：stdout/stderr 双流合并、ANSI 16/256 色解析、命令历史（↑↓）、快捷指令、日志导出
- **依赖诊断**：PE 导入表解析（x86/x64 识别、缺失 DLL 定位）、运行期退出码探测与翻译
- **闪退自动诊断**：进程 3 秒内异常退出时自动探测解释器并给出可执行修复路径
- **文件管理**：目录浏览、双击编辑、新建/重命名/删除、在资源管理器中显示
- **文本编辑器**：GBK/UTF-8 自动识别并按原编码写回，Ctrl+S 保存，未保存提示
- **插件与配置**：插件清单（启用/禁用/删除）、`server.properties` 图形化编辑
- **设置**：深/浅主题、6 种强调色、亚克力开关、ANSI 开关、确认开关、实例级运行时路径与启动参数
- **Fluent Design 自绘控件**：Mica 背景、DWM 亚克力、深色标题栏、圆角卡片、动画按钮/导航项/开关、Toast
- **无头自测**：`--selftest`（25 项）与 `--run`（端到端），结论写入 `data\selftest.log`
- **CI**：GitHub Actions 自动编译、自测、打包、发布 Release

### 技术要点

- 单文件 132 KB，仅依赖系统自带 .NET Framework 4.x
- 绿色便携：配置写在 exe 旁 `data\`，整包可迁移
- 不依赖 busybox/PTY（Windows 进程天然持有控制台管道，命令直接生效）
- 无 NuGet 依赖：UI 全自绘，JSON 读写用内置解析器

### 修复（开发期自测发现）

- `MiniJson` 对截断 JSON 解析时 `Substring` 越界导致崩溃
- `ServerLayout.Kind` 默认值写死 `"pocketmine"`，导致空目录被误判且错误提示永不触发
- UCRT apiset（`api-ms-win-crt-*`）被错误列入系统 DLL 白名单，产生"依赖齐全"的假阳性
- 配置目录硬编码 `%APPDATA%`，在受限环境下启动即崩
- `FluentNavItem` 将同一控件加入两个父容器触发 `InvalidOperationException`
- 无界面模式下 `Win.Dispatcher` 为 null 导致空引用

### 已知问题

- 真 Mica 材质需 Windows 11 22000+，Win10 回退为亚克力近似
- FRP 内网穿透页未实现
- `pocketmine.yml` 仅只读展示

---

## 待办

- [ ] FRP 内网穿透配置页
- [ ] Nukkit 实例的 `server.properties` 独立编辑器
- [ ] 世界存档备份 / 还原
- [ ] 插件市场直连下载（Poggit API）
- [ ] 多实例同时运行（当前同一时刻仅运行一个）
- [ ] 深色/浅色主题热切换（当前重建窗口）
- [ ] 国际化（当前仅简体中文）
