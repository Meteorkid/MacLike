# MacLike

**Windows 的 macOS 化整合层，不是第 12 个 Dock。**

MacLike 不替换 Explorer、不改系统 DLL、不把一堆安装器塞进你的文件夹。它把 Windhawk、Muelle、LiquiDock、FrostDock、AltSnap、QuickLook、Flow Launcher、LocalSend 这些开源组件协调成一套：一份 `theme.json` 作为主题唯一真源，一套组件状态，一套 Dock 冲突规则，一套 0–100 体检评分，再加上可验证、可回滚、可隔离的数据层。

> Windows 10/11 · .NET 9 · v1.20.0 · 128 个测试 · MIT

[下载 Windows 运行包](https://github.com/Meteorkid/MacLike/releases/download/v1.20.0/MacLike-Core-v1.20.0.zip) · [下载源码包](https://github.com/Meteorkid/MacLike/releases/download/v1.20.0/MacLike-Core-v1.20.0-source.zip) · [下载完整项目包](https://github.com/Meteorkid/MacLike/releases/download/v1.20.0/MacLike-Project-v1.20.0.zip) · [Release 说明](https://github.com/Meteorkid/MacLike/releases/tag/v1.20.0)

> 产品页与二创社区：[Meteor Store](https://www.imagentx.top/zh/products/maclike) · [讨论与二创社区](https://www.imagentx.top/zh/products/maclike/community)

> Also from Meteor Store: [XIsland](https://www.imagentx.top/zh/products/xisland?utm_source=github&utm_medium=readme&utm_campaign=maclike) — macOS 刘海灵动岛，集中查看和审批 Claude Code / Codex / Cursor 会话（7 天试用）。

![MacLike Core 总览](docs/screenshots/overview.png)

*MacLike Core v1.20.0 的总览页：健康分、系统与组件摘要、待处理问题和常用操作都在一屏内。截图使用隔离数据目录，未安装第三方组件，因此显示的是安全的初始状态。*

---

## 先看清楚：MacLike 有两层

| 层 | 入口 | 它负责什么 | 它不做什么 |
|---|---|---|---|
| **组件整合包** | `MacLike.cmd` / `MacLike.ps1` | 下载、解压、安装、启动、还原 Windhawk、Dock、QuickLook 等第三方组件 | 不接管主题，不做体检评分，不写入组件私有配置 |
| **MacLike Core** | `MacLikeCore.exe` / `maclike-cli.exe` | `theme.json`、主题分发、冲突仲裁、体检、快照、主题包/图标包、发布完整性、更新暂存 | 不下载组件、不替换当前程序、不自动重启、不改系统文件 |

只用组件整合包，可以很快把桌面“看起来像 mac”；用 Core，才有一套可检查、可解释、可回滚的状态。两者共用同一个 `manifest.json` 和同一套 `MacLike.ps1` 安装桥，所以不会出现两份组件清单各说各话。

---

## 30 秒上手

### 只想先把桌面变成 mac 风格

1. 解压运行包，双击 `MacLike.cmd`。
2. 选 `1` 安装核心包：Windhawk + AltSnap，约 11 MB，需要一次管理员权限。
3. 打开 Windhawk，点 **Explore mods**，安装这四个模组：
   - `Mac Island & Dock`：顶部菜单栏 + Dock
   - `MacOS Minimize Animation`：精灵最小化
   - `Mac-style Text Navigation`：Ctrl/Alt + 方向键按词跳转
   - `macOS Gestures - Mission Control`：三指上滑查看所有窗口
4. 想要更多，回到菜单按需安装：`2` Dock、`3` 空格预览、`4` 动态壁纸、`5` 光标、`6` Spotlight 搜索、`7` 隔空投送。

菜单 `9` 是一键还原。所有落地文件都在 `apps\` 和 `downloads\`，卸载不需要翻系统目录。

### 想用 Core 的界面和体检

1. 解压 `MacLike-Core-v1.20.0.zip`。
2. 双击 `MacLikeCore.exe`。程序是托盘应用，关闭主窗口只会收进托盘。
3. 第一次打开先看 **总览**：健康分、系统信息、组件状态、待处理问题一目了然。
4. 点 **主题** 调整 Dock 提供方、图标尺寸、圆角、模糊材质；点 **组件** 安装组件；点 **体检** 查看每条问题的修复建议。
5. 想安装到当前用户，运行 `install.ps1`；卸载运行 `uninstall.ps1`，默认保留主题、日志和快照。

> 运行包是 framework-dependent 的，目标机器需要 **.NET 9 Desktop Runtime**。如果你不想装运行时，可以在源码目录执行 `build.ps1 -SelfContained` 生成自带运行时的版本。

---

## 为什么不是“再装一个 Dock”

多数 macOS 化方案的问题是：每个组件都有一套设置、一个开机启动项、一个配置文件。装三个 Dock 之后，桌面看起来像 mac，系统状态却像一团乱麻。

MacLike Core 解决的就是这团乱麻：

- **一份主题真源**：颜色、圆角、材质、Dock 尺寸、菜单栏、动效统一写进 `theme.json`，再翻译成各组件的建议值。
- **一套冲突规则**：多个 Dock 同时运行、同时自启、Windhawk 任务栏模组与独立 Dock 打架，体检会直接指出并给出可执行的修复。
- **一套回滚边界**：应用主题前自动快照；回滚只恢复主题和 MacLike 自己管理的启动项，不碰其它软件。
- **一套完整性链路**：Release 包带 `release.json`，逐文件核对 SHA256；可选 RSA-PSS 清单签名；更新包只预检和暂存，不自动替换。
- **一套隔离方式**：`--data-root` 把主题、日志、快照、图标、档案全部切到独立目录，便携运行和 UI 回归都不会污染真实配置。

---

## 核心能力

| 能力 | 状态 | 说明 |
|---|---|---|
| 主题唯一真源 | ✅ | `theme.json` 校验、保存、解析成每个组件的建议值 |
| 主题档案 | ✅ | 工作/娱乐/演示等主题存在 `profiles` 目录，一键切换，应用前备份当前主题 |
| 图标包 | ✅ | `.icns`/PNG → 16–1024 PNG + 多尺寸 `icon.ico`；可随主题包导出 |
| Dock 冲突仲裁 | ✅ | 检测多 Dock 同时运行/自启，并支持一键停掉多余实例 |
| 组件启停/自启 | ✅ | 只操作 MacLike 清单内组件，启动项统一 `MacLike - *` 前缀 |
| 0–100 体检 | ✅ | 主题错误、缺失组件、Dock 冲突、Win10 限制合成评分 |
| 快照/回滚 | ✅ | 应用前自动快照；只恢复主题和 MacLike 管理的启动项 |
| 主题包 | ✅ | 目录或单个 `.zip` 导入/导出，可携带图标包 |
| 组件配置适配 | ✅ | 只写 Muelle / Flow 的公开字段；LiquiDock 按公开 `items.txt` 契约接入图标 |
| 发布完整性 | ✅ | `release.json` 逐文件记录大小和 SHA256，目录/zip 均可核对 |
| 清单签名 | ✅ 可选 | RSA-PSS-SHA256，公钥从包外提供，支持公钥目录轮换和指纹固定 |
| 更新包预检 | ✅ | 本地 zip/release.json 的完整性、版本和签名检查，不联网、不下载 |
| 更新包暂存 | ✅ | 校验通过的包解压到 `updates\<版本>\app`，不替换当前程序 |
| 数据根隔离 | ✅ | UI/CLI 支持 `--data-root`，主题、日志、快照、图标、档案都落在指定目录 |
| 系统文件修改 | ❌ 从不 | 不替换 explorer、不改系统主题 DLL、不写 HKLM |

### 为什么有些东西不“全自动”

Muelle 和 Flow 有公开的 JSON 配置模型，Core 可以做受控适配：只改声明过的键，写前备份，写后回读，未知键原样保留。Windhawk 1.7.x 等组件的内部设置没有公开稳定契约，强行写注册表或私有文件就是猜。Core 的取舍是——**能安全自动的自动，不能安全的给可执行建议**。

---

## 界面导览

MacLike Core 是 WPF 托盘应用，主窗口有六个页面。下面六张图全部来自 v1.20.0 的真实运行窗口，不是设计稿。

### 总览

健康分、系统版本、组件数量、主题摘要和待处理问题集中在一页。可以直接应用主题、查看体检、重新扫描或跳转主题设置。

![MacLike Core 总览页](docs/screenshots/overview.png)

### 主题

可视化编辑全部主题 token：强调色、界面字体、圆角、模糊材质、Dock 提供方/位置/高度/图标尺寸/悬停放大/自动隐藏，以及菜单栏、动效和组件目标。保存前会校验，非法值不会被写进 `theme.json`。

![MacLike Core 主题页](docs/screenshots/theme.png)

### 组件

11 个组件的安装、启动、停止、开机自启和打开仓库都在这里。每个组件都能单独关掉；安装统一走 `MacLike.ps1`，Core 不重复实现下载、镜像和解压逻辑。

![MacLike Core 组件页](docs/screenshots/components.png)

### 体检

按严重程度列出问题、详情和修复建议。Dock 冲突支持一键修复；缺失组件会直接给出安装入口。评分范围 0–100，空机器通常是 80 分 + 4 条警告，装齐目标组件后可以到 100 分。

![MacLike Core 体检页](docs/screenshots/health.png)

### 快照

每次应用主题前自动留一份快照。快照只记录主题、MacLike 管理的启动项和组件安装状态，不导出用户其它配置。回滚也只恢复这些内容。

![MacLike Core 快照页](docs/screenshots/snapshot.png)

### 设置

Core 开机自启、系统信息、版本与完整性、RSA 验签、期望指纹、更新包预检与暂存、暂存状态表都在这一页。所有验证默认只读：不联网、不下载、不替换当前程序。

![MacLike Core 设置页](docs/screenshots/settings.png)

> 截图说明：运行在 Windows 11 25H2（build 26200）上，使用 `--data-root` 指向临时隔离目录。截图里的 `0/11 已装`、`80 分` 和四条警告是未安装第三方组件的初始状态，不是错误。

---

## 命令行速查

Core 的 UI 和 CLI 共用同一套服务，行为一致。完整命令见 [`Core/README.md`](Core/README.md)。

| 命令 | 用途 |
|---|---|
| `maclike-cli status` | 系统、主题和 11 个组件状态 |
| `maclike-cli check` | 体检评分，退出码 1 表示有错误 |
| `maclike-cli conflicts` | 查看 11 条冲突规则命中情况 |
| `maclike-cli doctor` | 路径、权限、安装器、Windhawk、最近日志 |
| `maclike-cli components` | 组件清单与状态 |
| `maclike-cli profiles` | 列出/保存/切换主题档案 |
| `maclike-cli icons build logo.icns` | 从 `.icns`/PNG 生成图标包 |
| `maclike-cli pack inspect <目录\|zip>` | 校验主题包，不写文件 |
| `maclike-cli pack import <目录\|zip> --yes` | 导入主题包并安装包内图标 |
| `maclike-cli apply` | 只打印生效计划（安全默认） |
| `maclike-cli apply --yes` | 先快照，再执行 |
| `maclike-cli restore --latest` | 回滚最近快照 |
| `maclike-cli release verify .\dist` | 只读核对 `release.json` 与逐文件 SHA256 |
| `maclike-cli release verify .\dist --pubkey .\trusted --require-signature` | 校验并验证 RSA-PSS 清单签名 |
| `maclike-cli update check <zip>` | 校验 + 验签 + 比较版本，不下载 |
| `maclike-cli update stage <zip>` | 把更高版本解压到 `updates\<版本>\app`，不替换 |
| `maclike-cli update list` | 列出暂存版本并回读完整性 |
| `maclike-cli update stats --json` | 汇总暂存版本、占用字节、可更新数和临时残留 |
| `maclike-cli update verify <版本\|all>` | 深验证暂存包，异常返回退出码 3 |
| `maclike-cli update clean <版本\|all> --yes` | 只清理可识别版本目录 |
| `maclike-cli update prune --yes` | 只清理 32 位 GUID 临时残留 |

退出码：`0` 正常；`1` 体检发现错误；`2` 用法/参数错误；`3` 执行有失败项。

`apply` 默认是演练，必须显式 `--yes` 才动系统；执行前一定会创建快照。更新暂存也一样：`stage` 只写 `updates`，不碰当前安装目录，也不自动重启。

---

## 发布完整性、签名与更新边界

每个 Release 根目录都有 `release.json`，记录发布文件的相对路径、大小和 SHA256。v1.20.0 的运行包清单是 **29 个文件 / 1,191,288 bytes**，当前**未签名**。这不是 Windows Authenticode；它是发布包内容清单。

```powershell
# 只读核对当前安装
maclike-cli release verify .\dist

# 用包外 PEM 公钥验证清单签名
maclike-cli release verify .\dist --pubkey .\trusted\release-public.pem --require-signature

# 公钥目录轮换 + 指纹固定
maclike-cli release verify .\dist --pubkey .\trusted --fingerprint <公钥SHA256> --require-signature
```

安全链路的设计边界：

- 私钥只在签名时读取，不内置生产密钥，不写进发布包。
- 公钥必须从包外提供；`--pubkey` 可以指向单个 PEM 或只放公钥的目录。
- `--fingerprint` 把信任固定到指定 SHA256；签名有效但公钥换人时仍然拒绝。
- `release keygen` 可离线生成 RSA-3072 密钥对，默认拒绝覆盖已有密钥。
- zip 也可以先校验再签名并重打包；签名不会执行包内脚本。
- 更新包只做预检/暂存，**不自动替换、不自动重启、不自动下载**。

### Release 资产

| 资产 | 大小 | SHA256 |
|---|---:|---|
| `MacLike-Core-v1.20.0.zip` | 528,806 bytes | `E1A5D1D8E29C578123A07425E430AEF7530E167A3FF9FD57BAC4B49AD53265A1` |
| `MacLike-Core-v1.20.0-source.zip` | 277,126 bytes | `A16FDC013B74F419247F999ADA88A0A6AF929C6AFBE970949126E7170F1CA4B3` |
| `MacLike-Project-v1.20.0.zip` | 1,604,256 bytes | `C30F3E29E47D858E6FBD64581A49E8689E9B1F06687CE8E03E5F327B726145B0` |
| `SHA256SUMS.txt` | 286 bytes | `b3979898e25285084caeb32725a1461d2a7210c91e8bde2cf14647c778642519` |

---

## 数据与安全边界

默认数据目录是 `%LOCALAPPDATA%\MacLike`；启动时加 `--data-root <目录>` 可以整体切换。

| 内容 | 默认位置 |
|---|---|
| 主题 | `%LOCALAPPDATA%\MacLike\theme.json` |
| 设置 | `%LOCALAPPDATA%\MacLike\settings.json` |
| 日志 | `%LOCALAPPDATA%\MacLike\logs\maclike-YYYYMMDD.log` |
| 快照 | `%LOCALAPPDATA%\MacLike\snapshots\snapshot-*.json` |
| 主题档案 | `%LOCALAPPDATA%\MacLike\profiles\*.json` |
| 图标包 | `%LOCALAPPDATA%\MacLike\icons\<名称>\` |
| 主题包 | `%LOCALAPPDATA%\MacLike\exports\maclike-*/` |
| 更新暂存 | `%LOCALAPPDATA%\MacLike\updates\<版本>\app` + `staging.json` |
| 发布清单 | 发布包根目录 `release.json` |

硬边界：

- 启动项只写当前用户「启动」文件夹，文件名固定 `MacLike - *.lnk`；卸载/回滚只删这一批。
- 快照只记录主题 + MacLike 管理的启动项 + 组件安装状态，不导出用户其它配置。
- 配置适配器只改声明的键：Muelle 的 `%APPDATA%\Muelle\config.json`、Flow 的 `%APPDATA%\FlowLauncher\Settings\Settings.json`；组件运行中、配置缺失或 JSON 损坏时拒绝写入。
- LiquiDock 图标只写公开文档声明的 `%LOCALAPPDATA%\LiquiDock\items.txt` 普通项 `icon` 字段，不碰 system/separator/settings/plugin 项；写前备份、写后回读。
- 不写 HKLM、不改系统文件、不结束非清单内进程。
- 更新 `clean` / `prune` 只动暂存区，拒绝重解析点和未知目录；未知目录保留。
- Core 不保存任何安装凭据；需要管理员时由 `MacLike.ps1` 自行提权。

---

## 组件与支持矩阵

| 组件 | 组 | 安装方式 | Win11 | Win10 | 作用 |
|---|---|---|---|---|---|
| **Windhawk** | 核心 | 安装器 | ✅ | ⚠️ | 任务栏/菜单栏模组平台；任务栏模组依赖 Win11 |
| **AltSnap** | 核心 | 便携 zip | ✅ | ✅ | Alt + 任意位置拖窗/缩放 |
| **Muelle** | Dock | 安装器 | ✅ | ✅ | 玻璃 Dock + 菜单栏 + 精灵动画 |
| **LiquiDock** | Dock | 便携 zip | ✅ | ✅ | 1 MB 液态玻璃 Dock |
| **FrostDock** | Dock | 单文件 | ✅ | ✅ | Dock + 顶栏 + 快速搜索 |
| **MacWin** | Dock | 安装器 | ✅ | ✅ | 精灵动画、squircle 圆角、桌面小组件 |
| **QuickLook** | 工具 | MSI | ✅ | ✅ | 空格键预览 |
| **WinDynamicDesktop** | 工具 | 便携 | ✅ | ✅ | 按日出日落切换动态壁纸 |
| **Flow Launcher** | 搜索 | 安装器 | ✅ | ✅ | Alt+Space 全局搜索 |
| **LocalSend** | 分享 | 便携 zip | ✅ | ✅ | 局域网互传 |
| **macOS 光标** | 工具 | 手动 zip | ✅ | ✅ | 指针样式 |

**推荐组合**

- **极简（11 MB）**：Windhawk 四个模组 + AltSnap。菜单栏、Dock、精灵动画、Mission Control 都有。
- **日常（约 110 MB）**：极简 + Muelle（关掉 Windhawk 的 Dock）+ QuickLook。最像 mac，也最稳。
- **全套（约 300 MB）**：再加 Flow Launcher、LocalSend、动态壁纸、光标。

Dock 只能留一个。Windhawk 的 `Mac Island & Dock`、LiquiDock、Muelle、FrostDock、MacWin 同时开会互相打架，Core 的体检会直接指出来。

---

## 项目结构

```text
MacLike/
├─ MacLike.cmd                双击入口（组件菜单）
├─ MacLike.ps1                组件安装/卸载/还原逻辑
├─ manifest.json              组件清单：下载地址、体积、许可、安装方式
├─ Core/
│  ├─ MacLike.Core.sln        Domain / Application / Infrastructure / App / CLI / Tests
│  ├─ src/
│  │  ├─ MacLike.Core.Domain          主题模型、组件描述、冲突、体检、快照
│  │  ├─ MacLike.Core.Application     用例编排、ThemeResolver、HealthEvaluator
│  │  ├─ MacLike.Core.Infrastructure  文件、进程、启动项、注册表、Windhawk 探测
│  │  ├─ MacLike.Core.App             WPF 托盘 + 六页界面
│  │  └─ MacLike.Core.Cli             命令行
│  ├─ tests/                          128 个 xunit 测试
│  ├─ build.ps1                       Release 构建 + 测试 + 发布到 dist
│  └─ install.ps1 / uninstall.ps1     当前用户安装/卸载
├─ docs/
│  ├─ screenshots/              README 使用的六页真实截图
│  ├─ architecture.md          架构、规则与边界
│  ├─ release-integrity.md     release.json、RSA 签名、目录/zip 校验
│  ├─ windhawk-mods.md         模组清单与逐步安装
│  ├─ theme-pack.md            主题包方案与风险
│  ├─ icon-contracts.md        Dock 逐项图标公开契约核查
│  └─ more-projects.md         评估过但未收录的项目
└─ LICENSE                     MIT
```

Core 的依赖方向严格单向：`Domain ← Application ← Infrastructure ← App/Cli`。Domain 不碰 IO，Application 不碰 Windows API，所有系统能力通过端口注入，所以核心规则可以在没有 Windows 的机器上跑单测。

---

## 构建与测试

要求：Windows 10/11 x64；开发需要 .NET SDK 9，运行需要 .NET 9 Desktop Runtime。

```powershell
# 构建全部
dotnet build .\MacLike.Core.sln -c Release

# 跑 128 个单测
dotnet test .\MacLike.Core.sln -c Release

# 直接运行开发版
dotnet run --project .\src\MacLike.Core.App
dotnet run --project .\src\MacLike.Core.Cli -- status

# 构建发布目录
.\build.ps1

# 自带运行时发布（目标机无需安装 .NET）
.\build.ps1 -SelfContained
```

构建完成后，`Core\dist\` 里会得到：

- `MacLikeCore.exe`：WPF 托盘应用
- `maclike-cli.exe`：命令行
- `release.json`：发布完整性清单
- `README.md`、`docs/`、`manifest.json`、`MacLike.ps1`

v1.20.0 的回归状态：**Release 构建 0 警告 / 0 错误，128 个测试全部通过，`release verify` 复核通过**。

### 用隔离数据根跑 UI 回归

```powershell
$root = Join-Path $env:TEMP ("MacLike-ui-" + [guid]::NewGuid().ToString("N"))
.\Core\dist\MacLikeCore.exe --data-root $root
# 结束后删除 $root，真实 %LOCALAPPDATA%\MacLike 不受影响
```

`--data-root` 会隔离主题、日志、快照、图标、档案和单实例互斥；CI 或截图回归都应该用它。

---

## 已知限制

- **任务栏类模组只对 Windows 11 完整生效**。Win10 可以用 AltSnap、QuickLook、动态壁纸、Flow、LocalSend 这些外围件。
- **Dock 只能留一个**。多个 Dock 同时运行会冲突，Core 会报错并给出可自动修复项。
- **Store / UWP 应用不吃第三方主题**，这是 Windows 的限制，不是 MacLike 的问题。
- **系统大版本更新后**，Windhawk 模组可能短暂失效；等作者适配，或用 `restore` 退回原样。
- **当前发布包未做 Authenticode 签名**，Windows SmartScreen 可能提示未知发布者。请用 Release 的 `SHA256SUMS.txt` 核对下载文件，并用 `release verify` 核对包内容。
- **不启用自动替换、自动下载、自动重启、备份回滚或 Authenticode**。更新包只会预检和暂存，真正替换仍然需要单独实现和显式授权。
- macOS 是 Apple Inc. 的商标。MacLike 是非官方开源项目，与 Apple 没有关联。

---

## 参与与反馈

- 发现组件版本过期：改 `manifest.json`，附上官方 Release 地址和 SHA256。
- 发现 Dock/模组冲突：在 Issue 里给出 `maclike-cli conflicts --json` 和 `maclike-cli doctor` 的输出。
- 想加新组件：先确认它有公开稳定配置契约；没有契约就只进入建议清单，不进入自动适配。
- 想改 UI：先跑 `dotnet test`，再用 `--data-root` 做一次六页导航回归。

## 试用与激活（官方构建）

官方构建首次启动免费试用 **7 天**。试用/授权到期后，付费功能（应用主题、安装/启动组件、改开机自启、自动修复冲突，以及 CLI 的 `install` 与带 `--yes` 的写操作）锁定；只读查看、体检、导出、回滚和激活入口始终保留，主题、快照等数据不会被删除。

- 激活：在 Core「设置 → 试用与激活」输入激活码，或 `maclike-cli license activate <激活码>`。同一激活码最多绑定 **3 台**设备，可在设置页或 `maclike-cli license deactivate` 解绑本机释放名额。
- 查看/刷新：`maclike-cli license` 查看状态，`maclike-cli license refresh` 联网刷新租约；已激活设备离线宽限 **3 天**。
- 授权服务：`https://www.imagentx.top/api/software-licenses/{trial,activate,refresh,deactivate}`（`productId=maclike`），可用环境变量 `MACLIKE_LICENSE_BASE_URL` 或 CLI `--license-base-url` 覆盖；客户端不内置任何密钥，本地只存设备标识与租约，不存激活码明文。
- 价格：¥9.9 买断为**建议价，待确认**，不是已定版售价。
- 诚实说明：MacLike 源码为 **MIT**，任何人都可以自行编译使用，不受激活机制限制。收费定位是官方构建、授权与支持，不撤销源码的 MIT 权利。

## 许可

Core 代码 MIT。集成的第三方组件各自遵循其仓库许可证（见 `manifest.json` 的 `license` 字段）；MacLike 不重新分发它们的二进制，只调用官方安装器或官方 Release 下载。
