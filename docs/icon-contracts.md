# Dock 自定义图标公开契约核查

核查日期：2026-11-27。结论只覆盖本轮实际读过文档和源码的版本；组件升级后要重新核对。

## 判定标准

一个 Dock 组件可以进入 Core 的自动图标接入，必须同时满足：

1. 有公开文档或公开源码明确声明逐项图标字段；
2. 字段路径、块格式和值类型稳定，能写出可回读的例子；
3. 不需要写注册表私有键、内存注入或未公开的内部数据库；
4. 写入前可备份，写入后能再读同一份文件确认。

只“能改”但没公开说明的，不算契约；只写建议值，不自动落盘。

## 结论

| 组件 | 逐项图标公开契约 | 证据 | 本轮决定 |
|---|---|---|---|
| **LiquiDock v0.3.0** | ✅ 有 | README 的 Items 章节公开 `%LOCALAPPDATA%\LiquiDock\items.txt` 的 `[item]` 块与 `icon` 字段；`ItemStore.cpp` 明确解析 `icon` / `iconfull` / `icon-credit` | **接入**：只改普通 `[item]` 的 `icon` |
| Muelle v0.1.25 | ❌ 未确认 | README 只说明启动、固定、排序、分组和 Dock 外观；`muelle-config` 适配器只写尺寸/位置/隐藏/Genie/菜单栏/外观，没有逐应用图标键 | 不写；继续用建议值 |
| FrostDock v1.5 | ❌ 未确认 | README 只说明右键固定/取消固定；固定项由内部 `PinnedStore.cs` 管理，没有公开的逐项图标配置格式 | 不写；继续用建议值 |
| MacWin v2.1.1 | ❌ 未确认 | README/仓库没有公开的逐项图标配置文件或稳定键 | 不写 |
| Windhawk `mac-island-dock` | ❌ 未确认 | 模组设置由 Windhawk 自己的存储管理，没有公开稳定的逐项图标文件契约 | 不写 |
| Windows 快捷方式 `.lnk` | ⚠️ 系统契约有，但不在本轮范围 | `IShellLink` / `.lnk` 图标是 Windows 公开能力，但会改用户快捷方式，需要单独的选择、备份和恢复流程 | 暂不启用 |

## LiquiDock 契约细节

来源：

- README（v0.3.0）：<https://github.com/niss1m/liquidock/blob/v0.3.0/README.md>
- 解析实现（v0.3.0）：`src/model/ItemStore.cpp`
- 源码归档：<https://codeload.github.com/niss1m/liquidock/zip/refs/tags/v0.3.0>

文件：`%LOCALAPPDATA%\LiquiDock\items.txt`

```ini
[item]
path    = C:\Program Files\Firefox\firefox.exe
label   = Firefox
icon    = C:\Icons\firefox.png

[item]
system  = recycle-bin
label   = Recycle Bin
icon    = C:\Icons\trash-empty.png
iconfull= C:\Icons\trash-full.png
```

- `[item]` 块；`label`、`path`、`icon` 是普通项字段。
- `icon` 是图片路径，支持 png/jpg/bmp/ico/gif/tiff；不写 `icon` 时由 shell 取程序图标。
- `system` 是内置项（如回收站），`kind` 可为 `separator` / `settings` / `plugin`；这些块不参与自动图标替换。
- 文件支持手工编辑；解析器忽略空行和 `#` 注释，键名区分大小写。
- Dock 只监听 `settings.txt` 和插件文件；`items.txt` 改动后需要重启 LiquiDock（或从它自己的界面触发重载）才会显示。
- LiquiDock 自己保存时会重写整个文件，未知键可能被丢掉；Core 只在本次写入时保留未知键和注释，不承诺它们能穿过 LiquiDock 的下一次保存。

## Core 的写入边界

v1.10 的 `LiquiDockIconService`：

- 只匹配普通 `[item]`：有 `path`、没有 `system`、`kind` 不是 separator/settings/plugin，且没有 `icon-credit`（避免覆盖有署名的第三方图标）。
- 匹配键：图标包的 id 或名称，对比 Dock 项的 `label` 或程序文件名，忽略大小写、空格、连字符、下划线。
- 只写 `icon` 字段；已有则替换，没有则插在 `label` 后（无 label 时插在 `path` 后）。
- 写前把 `items.txt` 备份到 `%LOCALAPPDATA%\MacLike\backups\components\liquidock\items.bak-时间戳`。
- 写后回读，确认每个匹配项的 `icon` 都等于新路径；失败则恢复原文件。
- 不动 `iconfull`、`icon-credit`、`path`、`label`、`system`、`kind` 和其他未知行；带 `icon-credit` 的项直接跳过。
- 不停止、不重启 LiquiDock；运行中写入时明确提示需要重启才可见。

## 仍然不做

- 不把图标写到 Muelle / FrostDock / MacWin / Windhawk 的私有配置。
- 不替换 `.exe` 自身资源，不改系统图标缓存。
- 不替换 Windows 快捷方式；那是另一条需要独立备份/恢复的路径。
- 不把“源码里能读到一个字段”当成公开契约；必须有文档或示例能说明它是给用户/外部工具用的。
