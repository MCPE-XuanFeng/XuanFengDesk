---
name: 缺陷报告
about: 报告一个可复现的问题
title: '[Bug] '
labels: bug
assignees: ''
---

## 现象

<!-- 一句话描述：期望什么，实际什么 -->

## 复现步骤

1.
2.
3.

**是否稳定复现？** 每次 / 偶发（约 __%）

## 环境

| 项 | 值 |
| --- | --- |
| Windows 版本 | <!-- winver 结果，如 Windows 10 22H2 19045 --> |
| 程序版本 | <!-- 如 v1.0.0 --> |
| 服务端类型 | <!-- PocketMine / Nukkit / Genisys --> |
| 服务端版本 | <!-- 如 Genisys 1.1dev (Minecraft 0.14.3) --> |
| PHP / Java | <!-- PHP 7.0 x86 / Java 21 --> |

## 日志

<details>
<summary>data\selftest.log</summary>

```
<!-- 粘贴内容 -->
```

</details>

<details>
<summary>控制台输出（含闪退诊断）</summary>

```
<!-- 粘贴内容。若为"双击闪退"类问题，请附上仪表盘的依赖诊断卡片内容 -->
```

</details>

## 截图

<!-- 界面问题请附图 -->

## 已尝试

- [ ] 已安装 VC++ 运行库（vc_redist x86/x64）
- [ ] 已点「重新扫描」
- [ ] 已用官方 CMD 脚本对比验证过服务端本身可用
- [ ] 已删除 `data\config.json` 重置配置后重试
