# MacLike · 给 Windows 换一套 macOS 的手感

一个不装全家桶、不替换系统、随时能还原的轻量方案。整个文件夹只有几个文本文件，程序全部**按需下载**。

双击 **`MacLike.cmd`** 就能用。

---

## 30 秒上手

1. 双击 `MacLike.cmd`
2. 选 `1` —— 装核心包（Windhawk + AltSnap，约 11 MB，需要一次管理员权限）
3. Windhawk 打开后，点 **Explore mods**，按名字搜这四个并 Install：
   - `Mac Island & Dock` —— 顶部菜单栏 + Dock
   - `MacOS Minimize Animation` —— 精灵最小化
   - `Mac-style Text Navigation` —— Ctrl/Alt + 方向键，像 mac 那样跳行跳词
   - `macOS Gestures - Mission Control` —— 三指上滑调出所有窗口（触控板用户必备）
4. 想要更多，回菜单按需加：`2` Dock、`3` 空格预览、`4` 动态壁纸、`5` 光标、`6` Spotlight 搜索、`7` 隔空投送。

没有任何一步会把系统改到回不去。菜单 `9` 是一键还原。

想要图形界面、主题统一、Dock 冲突自动仲裁、体检评分和一键回滚？用 **MacLike Core**（`Core\` 目录，v1.20.0）：托盘应用 + 命令行，一份 `theme.json` 管所有组件，支持主题档案快速切换、图标包生成与主题包（目录/zip）导入导出、`.bak` 备份，设置页可导出诊断包、验证发布完整性并用包外 PEM 公钥验证清单签名，主题页可把 Muelle / Flow 的公开配置备份后同步，也可按 LiquiDock 公开的 `items.txt` 契约接入 Dock 图标；发布清单可选用包外 RSA 私钥签名，zip 也能先校验再直接签；`release keygen` 可离线生成密钥对并显示公钥指纹；验签支持公钥目录轮换和 `--fingerprint` 固定信任根，设置页也可填期望指纹；`--data-root` 可把全部状态切到独立目录；设置页能预检本地更新包，并可把校验通过的包暂存到 `updates\版本`，同包重复不重写、同版本不同包需确认，`update list` / `update stats` / `update verify` / `update clean` / `update prune` 可检查、汇总、深验证、清理暂存区或临时残留，暂存写操作还有跨进程锁，`staging.json` 也做 schema 校验和坏元数据分级报告，设置页暂存列表按版本、完整性、签名、大小、更新状态和元数据分列显示，`clean` / `prune` 还会拒绝重解析点和未知目录，但仍不替换当前程序。v1.20.0 是 8 小时窗口的最终审计版本：只做版本收口、全量回归、发布包复核和收尾记录，未新增替换能力。安装仍然复用本包的 `MacLike.ps1`。

---

## 为什么是这个结构（三轮设计）

**第 1 轮｜把能下的都塞进文件夹**
算了一下：QuickLook 90 MB + 动态壁纸 72 MB + FrostDock 71 MB + 主题包 + 各路安装器，轻松 300 MB 起。版本会过期、解压要人管、还容易和系统更新打架。违背"不要太笨重"。

**第 2 轮｜全自动装完所有东西**
撞到三个硬墙：Windhawk 官方仓库只有 GUI，没有静默装模组的命令行；MacWin 的安装器没公开静默参数；主题补丁（UltraUXThemePatcher）本身就是高危操作、不该自动跑。全自动只能做成"半自动 + 假装成功"，反而更糟。

**第 3 轮｜定稿：分层 + 按需下载 + 一条还原**
- 能自动的（下载、解压、静默安装、开机自启、卸载）全部脚本化；
- 不能自动的（Windhawk 模组、光标方案）做成"两步清单"，写在屏幕上和 `docs/` 里；
- 默认只装 **11 MB** 的核心包，其余每个都是独立菜单项，装不装自己决定；
- 所有落地物集中在 `apps\` 和 `downloads\`，卸载 = 删目录 + 还原两个启动项。

第二轮扩充时又按同一套标准筛了一遍：只收 star 高、近一年有提交、许可是 MIT/GPL/Apache 的项目，宁缺毋滥（评估过但没收的见 `docs/more-projects.md`）。

---

## 四层结构

| 层 | 组件 | 体积 | 许可 | 补的是哪块 mac 体验 |
|---|---|---|---|---|
| **核心** | Windhawk | 11 MB | GPL-3.0 | 造型与动画的载体（内存级 mod，不动系统文件） |
| **核心** | AltSnap | 0.2 MB | GPL-3.0 | Alt + 任意位置拖窗 / 右键缩放，不用抓标题栏 |
| 造型 | LiquiDock | 1 MB | 见仓库 | 纯液态玻璃 Dock，最轻 |
| 造型 | **Muelle** | 4 MB | MIT | 玻璃 Dock + 菜单栏 + 精灵效果，观感最接近 macOS |
| 造型 | MacWin | 4.5 MB | GPL-3.0 | 精灵动画、squircle 圆角、桌面小组件 |
| 造型 | FrostDock | 71 MB | MIT | Dock + 顶栏 + 快速搜索，单文件 |
| 工具 | QuickLook | 90 MB | GPL-3.0 | 空格键预览（对应 Quick Look） |
| 工具 | WinDynamicDesktop | 72 MB | MPL-2.0 | 按日出日落换的 macOS 动态壁纸 |
| 工具 | macOS 光标 | 10 MB | MIT | 指针样式，最后一个"看起来像"的细节 |
| 习惯 | **Flow Launcher** | 97 MB | MIT | Alt+Space 全局搜索，对应 Spotlight（16k star） |
| 习惯 | **LocalSend** | 25 MB | Apache-2.0 | 局域网互传，对应 AirDrop（100k star） |

Windhawk 模组（KB 级，不占空间）才是 mac 感的大头，清单见 `docs/windhawk-mods.md`。

## 三套推荐组合

- **极简（11 MB）**：Windhawk 四个模组 + AltSnap。菜单栏、Dock、精灵动画、Mission Control 都有了。
- **日常（约 110 MB）**：极简 + Muelle（关掉 Windhawk 的 Dock）+ QuickLook。最像 mac，也最稳。
- **全套（约 300 MB）**：再加 Flow Launcher、LocalSend、动态壁纸、光标。

---

## 目录

```
MacLike\
├─ MacLike.cmd        双击入口（菜单）
├─ MacLike.ps1        全部逻辑，可命令行调用
├─ manifest.json      组件清单：地址、体积、许可、安装方式
├─ downloads\         安装包缓存（可随时删）
├─ apps\              绿色版程序（删了就等于卸载）
├─ Core\              MacLike Core：托盘 UI + CLI + 体检/回滚（见 Core\README.md）
└─ docs\
   ├─ windhawk-mods.md   模组清单与逐步安装
   ├─ more-projects.md   扫过但没收录的项目，附理由
   ├─ theme-pack.md      主题皮方案与风险（默认不装）
   ├─ icon-contracts.md  Dock 逐项图标公开契约核查（LiquiDock 已接入）
   ├─ release-integrity.md  release.json、RSA 签名、目录/zip 校验与更新暂存边界
   └─ architecture.md    Core 的架构、规则与边界（v1.20.0 最终版）
```

命令行用法：

```powershell
powershell -ExecutionPolicy Bypass -File MacLike.ps1 core
powershell -ExecutionPolicy Bypass -File MacLike.ps1 dock -Dock muelle
powershell -ExecutionPolicy Bypass -File MacLike.ps1 flow
powershell -ExecutionPolicy Bypass -File MacLike.ps1 status
powershell -ExecutionPolicy Bypass -File MacLike.ps1 restore -Force
powershell -ExecutionPolicy Bypass -File MacLike.ps1 core -ProxyUrl http://127.0.0.1:7897
```

直连 GitHub 偶尔不通：脚本会先直连，失败后自动换 `ghproxy.net` 这类加速镜像（第三方中转，介意就加 `-NoMirror`），已下过的包会缓存，不重复下载。

---

## 还原

菜单 `9`，或 `MacLike.ps1 restore -Force`。它会：

- 停掉 AltSnap / Dock / QuickLook / 动态壁纸 / Flow / LocalSend / Windhawk；
- 删掉 `MacLike - *.lnk` 开机启动项；
- 静默卸载 QuickLook、Windhawk、Flow Launcher、Muelle；
- 删掉 `apps\`（加 `-Purge` 连安装包缓存一起清）。

手工项：MacWin 到「应用和功能」卸载；光标在鼠标设置里换回 Windows 默认；如果你自己打过主题补丁，用 UltraUXThemePatcher 还原。

## 边界与风险

- **任务栏类模组只对 Windows 11 完整生效**。Win11 的 `Mac Island & Dock`、`macos-gestures-mission-control` 都依赖它；Win10 只能用 AltSnap、QuickLook、壁纸、Flow、LocalSend 这些外围件。
- **Dock 只能留一个**。Windhawk 的 `Mac Island & Dock`、LiquiDock、Muelle、FrostDock、MacWin 同时开必然打架。
- **系统大版本更新后**，Windhawk 模组可能短暂失效，等作者适配或用 `restore` 退回原样。
- **Store / UWP 应用不吃第三方主题**，这是 Windows 的硬限制，不是本包的问题。
- 所有程序都从各自 GitHub Releases 直连下载，没有第三方中转（仅在直连失败时回退镜像）；脚本只做下载、解压、调用官方安装器，不改系统文件、不写服务、不碰内核。
- 各组件许可见上表，均为自由/开源许可；二次分发请保留各自 LICENSE。
