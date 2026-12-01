# Windhawk 模组清单（macOS 造型的核心）

Windhawk 是内存级模组平台：不改系统文件、不替换 DLL，关掉即恢复。mac 化的观感基本都来自这里，而且每个模组只有几十 KB。

安装方式：`MacLike.ps1 core` 会装好 Windhawk 并打开它，剩下的在应用里点几下。

1. 打开 Windhawk → 左侧 **Explore mods**
2. 搜索框输入下面的英文名 → 点 **Install** → 等 Compiling 跑完
3. 点模组上的齿轮进设置，按需勾选；不满意就 **Disable**，随时可退

---

## 必装四件（mac 感 85%）

| 模组（搜索名） | ID | 作用 | 许可 |
|---|---|---|---|
| **Mac Island & Dock** | `mac-island-dock` | 屏幕顶部一条"岛"：菜单栏、控制中心、通知、媒体、托盘图标；同时把任务栏换成 macOS 式 Dock | GPL-3.0 |
| **MacOS Minimize Animation** | `macos-minimize-animation` | 窗口最小化/恢复/关闭的精灵动画，mac 的灵魂 | MIT |
| **macOS Gestures - Mission Control** | `macos-gestures-mission-control` | 三指/四指上滑调出所有窗口的实时预览，下滑 App Exposé，左右切应用（触控板用户必备） | MIT |
| **Mac-style Text Navigation** | `mac-text-keys` | Ctrl+方向 = 行首/行尾，Alt+方向 = 按词跳，接近 mac 的 Cmd/Option | MIT |

建议设置：
- Mac Island & Dock：Dock 放底部、开启顶部菜单栏、隐藏原生任务栏；高度别拉太满，留一点呼吸感。
- MacOS Minimize Animation：动画时长默认即可，关闭动画建议开（关窗口也有精灵效果）。
- Mission Control：三指上滑是默认手势；和 Windows 自带的三指切换桌面会冲突，装上后去 `设置 → 蓝牙和其他设备 → 触控板 → 三指手势` 把系统手势关掉。
- Mac-style Text Navigation：默认即可，冲突少。

## 可选（按口味）

| 模组 | ID | 作用 | 备注 |
|---|---|---|---|
| macOS magnifying cursor | `mac-magnifying-cursor` | 快速晃动鼠标时放大指针（Shake to Find） | 小玩具，几乎无感 |
| Volu - macOS Volume HUD | `volu-macos-volume-hud` | 仿 mac 的音量 HUD + 音量音效 | 会和原生 OSD 叠一下 |
| Taskbar on top | `taskbar-on-top` | 把 Win11 任务栏整体挪到顶部 | 不用 Island Dock 时的替代方案 |
| Taskbar Labels | `taskbar-labels` | 任务栏图标带文字标签 | 想保留原生任务栏时用 |
| MacOS Style Dock | `macos-style-dock` | 把 Win11 任务栏直接变成放大 Dock（不换菜单栏） | 和 Island Dock 二选一 |
| Mac OS 27 Finder Bar | `mac-os-27-finder-bar` | macOS 27 风格的全局菜单栏 + 控制中心 | 实验性，尝鲜再上 |
| Windows 11 Taskbar Styler | `windows-11-taskbar-styler` | 用主题字符串彻底改任务栏样式 | 进阶，配置错了会难看，可一键禁用 |
| Windows 11 Start Menu Styler | `windows-11-start-menu-styler` | 同样方式改开始菜单 | 进阶 |
| Dynamic Island for Windows | `dynamic-island-for-windows` | iPhone 灵动岛式胶囊，显示媒体/下载/电量 | 和 Mac Island 二选一 |

---

## 冲突规则（重要）

- `mac-island-dock`、`macos-style-dock`、`taskbar-on-top` **三者只能开一个**，都动任务栏。
- Windhawk 的 Dock 和独立 Dock（LiquiDock / Muelle / FrostDock / MacWin）**只能留一个**，否则两个 Dock 抢位置。
- `macos-gestures-mission-control` 和 Windows 自带的三指手势冲突，装之前先关系统手势。
- 卸载 Windhawk 前，先把所有模组 Disable，再卸程序；否则个别进程可能还挂着注入，重启一次最干净。
- 系统大版本更新（比如 24H2 → 25H2）后，任务栏类模组要等作者适配，期间可以先用 `MacLike.ps1 restore` 回到原生。

## 手动装模组失败怎么办

Windhawk 第一次编译模组需要联网拉工具链，国内网络偶尔会卡在 Compiling。等 1–2 分钟；还不行就退出重进，或挂代理再试。装好的模组在 `%LOCALAPPDATA%\Windhawk\Mods`，`MacLike.ps1 status` 会显示数量。
