# MacLike Core 1.20.0

Windows 的 macOS 化 **整合层**，不是第 12 个 Dock。

它把散落的开源组件（Windhawk、Muelle、LiquiDock、FrostDock、AltSnap、QuickLook、Flow Launcher、LocalSend……）协调成一套：一份 `theme.json` 当唯一真源，负责主题分发、组件配置适配、主题档案切换、图标包生成、冲突仲裁、体检评分、快照回滚、诊断导出，以及主题包与可选图标资源的导入/导出。v1.10 起，图标包可按 LiquiDock 公开的 `items.txt` 契约接入它的 Dock；v1.11 起，每个 Release 包带 `release.json`，可离线核对完整性并做版本检查；v1.12 起，清单可选 RSA-PSS 包外签名/验签；v1.13 起，zip 也能先校验再直接签名并重打包；v1.14 补上本机 RSA 密钥对生成与公钥指纹，签名工作流可以完全离线自举；v1.15 支持用公钥目录轮换信任根，并可用指纹固定唯一信任公钥；v1.16 支持把 UI/CLI 的数据根切到独立目录，便于便携运行和隔离回归；v1.17 让设置页验签也能填期望指纹，签名有效但公钥换人时仍然拒绝；v1.18 补上设置页的离线更新包预检，可选包验签和版本比较；v1.19 把校验通过的更新包暂存到独立 `updates\<版本>`，但不替换当前程序；v1.19.1 补上暂存区重复覆盖保护和 `update list` / `update clean`，设置页也能检查暂存状态；v1.19.2 补上暂存区清理入口、清理体积统计和 `update prune` 临时残留清理。v1.19.3 新增 `update verify <版本|all>`，对暂存版本做完整性、签名和版本状态的深验证，异常时返回退出码 3，方便脚本在 apply 前拦截坏包。v1.19.4 给暂存写操作加上按 `updates` 根哈希命名的跨进程 Mutex：`stage`、`clean`、`prune` 串行执行，30 秒内拿不到锁会明确失败，避免并发覆盖和半删除。v1.19.5 给 `staging.json` 补上 schema 校验：当前写 schema v1，旧文件缺少 `schemaVersion` 按兼容模式读取；元数据缺失、损坏或来自更高版本时，`update list` 仍能列出目录并标记问题，`update verify` 则把它计入失败。v1.19.6 把设置页暂存列表拆成版本、完整性、签名、大小、更新状态和元数据六列，行悬停可看问题详情，不再把全部状态拼成一段文本。v1.19.7 新增 `update stats`，一次汇总暂存版本数、实际占用字节、清单内容字节、可更新版本数、临时残留项数和残留字节，支持 `--json` 供脚本读取。v1.19.8 加固清理边界：`clean` 只接受可识别的版本暂存目录，`prune` 只清理本轮生成的 32 位 GUID 临时名；两者都拒绝重解析点根目录，并拒绝删除目录树内任何重解析点，未知目录一律保留。v1.19.9 做交付前一致性审计：CLI 帮助补齐 `release manifest`、`update stats --json` 和 `--yes` 覆盖范围，README/architecture/release-integrity 对齐冲突规则、数据根与暂存目录位置，设置页文案同步 GUID 清理和联接保护；不新增替换能力。v1.20.0 是最终审计版本：只做版本收口、全量回归、发布包复核和收尾记录，不新增功能。

```
┌─────────────────────────────────────────────┐
│  App (WPF 托盘 + 六个页面)  │  CLI (脚本/CI)  │
├─────────────────────────────────────────────┤
│  Application：ThemeResolver / ConflictAnalyzer │
│               HealthEvaluator / Snapshot / Apply│
├─────────────────────────────────────────────┤
│  Domain：主题模型、组件描述、冲突、体检、快照   │
├─────────────────────────────────────────────┤
│  Infrastructure：文件、进程、启动项、注册表、   │
│                  Windhawk 探测、安装器桥接      │
└─────────────────────────────────────────────┘
```

依赖方向严格单向：`Domain ← Application ← Infrastructure ← App/Cli`。Domain 不碰 IO，Application 不碰 Windows API，所有系统能力通过端口注入，因此核心规则可以在没有 Windows 的机器上单测。

## 它真正能做什么

| 能力 | 状态 | 说明 |
|---|---|---|
| 主题唯一真源 | ✅ 自动 | `theme.json` 校验、保存、解析成每个组件的建议值 |
| 主题档案 | ✅ 自动 | 工作/娱乐/演示等 `theme.json` 存在 `profiles` 目录，一键切换，应用前备份当前主题 |
| 图标包 | ✅ 生成/随包/接入 | `.icns`/PNG → 16–1024 PNG + 多尺寸 `icon.ico`；可随主题包导出；可按 LiquiDock 公开 `items.txt` 契约接入逐项图标，不擅自替换系统图标 |
| Dock 冲突仲裁 | ✅ 自动 | 多个 Dock 同时跑 / 同时自启时给出错误，并可一键停掉多余的 |
| 组件启停 / 自启 | ✅ 自动 | 只操作 MacLike 清单内的组件，启动项统一 `MacLike - *` 前缀 |
| 体检评分 | ✅ 自动 | 主题错误、缺失组件、Dock 冲突、Win10 限制，合成 0–100 分 |
| 快照 / 回滚 | ✅ 自动 | 应用前自动快照；只回滚主题和 MacLike 管理的启动项 |
| 主题包导出/导入 | ✅ 自动 | 导出目录或单个 `.zip`，可选携带图标包；导入支持目录或 `.zip`，校验 theme.json 后安装包内图标资源 |
| 发布完整性 | ✅ 自动 | Release 根目录生成 `release.json`；目录/zip 逐文件核对 SHA256，拒绝清单外文件；`update check` 只比较版本，不联网、不替换文件 |
| 更新包预检 | ✅ | 设置页可选本地 zip/release.json，显示完整性、版本和签名状态；只预检，不下载、不安装、不替换 |
| 更新包暂存 | ✅ | `update stage` 和设置页把通过完整性/版本检查的包解压到 `updates\<版本>\app`；同包重复不重写，同版本不同包要 `--yes` 才覆盖；`stage`/`clean`/`prune` 用跨进程 Mutex 串行化，超时明确失败；`staging.json` 校验 schema 版本并对旧版/缺失/损坏元数据分级报告；`update list` 检查暂存完整性，`update stats` 汇总版本数、占用字节、可更新数和临时残留，`update verify <版本\|all>` 做深验证并在异常时返回 3，`update clean` 只清理可识别版本目录，`update prune` 只清理 GUID 临时目录，两者都拒绝重解析点和未知目录；设置页以六列表格显示版本、完整性、签名、大小、更新状态和元数据，问题详情放在行悬停提示 |
| 发布签名 | ✅ 可选 | `release.json` 可选 RSA-PSS-SHA256 签名；私钥只在签名时读取，公钥必须从包外提供；不内置生产密钥 |
| zip 直接签名 | ✅ 可选 | `release sign <zip>` 先校验原包，再解压签清单并重打包；默认输出 `-signed.zip`，不执行包内脚本 |
| 数据根隔离 | ✅ | CLI/UI 支持 `--data-root`；主题、日志、快照、图标、档案都落在指定目录，便于便携运行和回归测试 |
| 密钥与指纹 | ✅ 可选 | `release keygen` 生成 RSA-3072 PEM 密钥对；`verify`/`update check` 输出公钥 SHA256 指纹；`--pubkey` 可指向公钥目录，`--fingerprint` 固定唯一信任公钥；设置页可选填期望指纹；不内置生产密钥 |
| 组件安装 | ✅ 桥接 | 调起已验证的 `MacLike.ps1`，不重复实现下载/镜像/解压 |
| Muelle / Flow 配置 | ✅ 适配器 | 只写公开稳定的字段；运行中拒绝写入，写前备份、写后回读校验 |
| 其他组件私有设置 | ⚠️ 建议值 | Windhawk 模组参数等没有公开稳定契约，Core 给数值和步骤，不猜着写 |
| 系统文件修改 | ❌ 从不 | 不替换 explorer、不改系统主题 dll、不写 HKLM |

**为什么不是“所有第三方都全自动改”**：Muelle 和 Flow 有公开的 JSON 配置模型，可以做受控适配；Windhawk 1.7.x 等组件的内部设置没有公开稳定契约，强行写注册表/私有文件就是猜。Core 的取舍是——**能安全自动的自动，不能安全的给到可执行建议**，并且每一步都可回滚。

## 构建与运行

要求：Windows 10/11 x64，.NET SDK 9（开发）/ .NET 9 Desktop Runtime（运行）。

```powershell
# 构建全部（Domain / Application / Infrastructure / App / CLI / Tests）
dotnet build .\MacLike.Core.sln -c Release

# 跑 128 个单测
dotnet test .\MacLike.Core.sln -c Release

# 直接运行（开发）
dotnet run --project .\src\MacLike.Core.App
dotnet run --project .\src\MacLike.Core.Cli -- status
```

发布：

```powershell
.\build.ps1                 # Release 构建 + 测试 + 发布到 dist\
.\build.ps1 -SelfContained  # 自带运行时（约 70MB+，目标机无需装 .NET）
```

`dist\` 里会得到 `MacLikeCore.exe`（托盘应用）和 `maclike-cli.exe`（命令行），依赖同一个 `MacLike.Core.Infrastructure.dll`，行为完全一致。

安装到当前用户（不需要管理员，不写系统目录）：

```powershell
.\install.ps1              # 复制到 %LOCALAPPDATA%\MacLike\Core + 开始菜单快捷方式
.\uninstall.ps1            # 删除程序与快捷方式，保留主题/日志/快照
.\uninstall.ps1 -PurgeData # 连数据一起删
```

发布包里的 `install.ps1` 同时在包根和 `Core\` 目录可用：有 `dist\` 时自动取 `dist\`，没有时把当前目录当成程序目录。

## 命令行

```powershell
maclike-cli status                 # 系统 / 主题 / 11 个组件一眼看清
maclike-cli check                  # 体检评分，退出码 1 表示有错误
maclike-cli conflicts              # 只看 11 条冲突规则命中情况与可自动修标记
maclike-cli conflicts --json
maclike-cli doctor                 # 路径、权限、安装器、Windhawk、最近日志
maclike-cli support-bundle         # 导出诊断 zip 到 exports；--out 可指定目录
maclike-cli components             # 组件清单与状态
maclike-cli adapters               # Muelle / Flow 配置适配器与差异
maclike-cli adapters preview muelle
maclike-cli adapters apply muelle --yes
maclike-cli adapters apply-all --yes
maclike-cli adapters backups muelle
maclike-cli adapters restore muelle --yes
maclike-cli profiles               # 列出主题档案
maclike-cli profiles save 工作 --yes
maclike-cli profiles use 工作 --yes
maclike-cli profiles delete 工作 --yes
maclike-cli icons                  # 列出图标包
maclike-cli icons build logo.icns  # 生成 16–1024 PNG + icon.ico
maclike-cli icons apply liquidock firefox  # 预览写入 LiquiDock items.txt；--yes 才备份并写入
maclike-cli release manifest .\dist  # 生成 release.json（逐文件 SHA256/大小）
maclike-cli release verify .\dist  # 只读校验 release.json 与逐文件 SHA256
maclike-cli --data-root D:\MacLikeProfile status  # 用独立数据根，不碰当前用户配置
maclike-cli release keygen --out .\keys --key-id release-2026  # 生成 RSA-3072 PEM 密钥对；私钥离线保存
maclike-cli release sign .\dist --key .\keys\release-private.pem --key-id release-2026
maclike-cli release sign .\MacLike-Core-v1.20.0.zip --key .\keys\release-private.pem --key-id release-2026 --pubkey .\keys\release-public.pem  # 先校验，再解压签清单并重打包
maclike-cli release verify .\dist --pubkey .\keys\release-public.pem --require-signature  # 输出签名状态与公钥指纹
New-Item -ItemType Directory -Path .\trusted -Force | Out-Null; Copy-Item .\keys\release-public.pem .\trusted\release-2026.pem  # 信任目录只放公钥
maclike-cli release verify .\dist --pubkey .\trusted --fingerprint <公钥SHA256> --require-signature  # 信任目录轮换 + 指纹固定（目录只放公钥）
maclike-cli update check .\MacLike-Core-v1.20.0.zip --pubkey .\trusted --require-signature  # 校验+验签+比较版本
maclike-cli update stage .\MacLike-Core-v1.21.0.zip --pubkey .\trusted --require-signature  # 校验+验签，再把更高版本解压到 updates\1.21.0\app，不替换程序
maclike-cli update list  # 列出暂存版本并回读校验
maclike-cli update stats  # 汇总暂存版本数、占用字节、可更新数和临时残留数
maclike-cli update stats --json  # 同上，机器可读
maclike-cli update verify 1.21.0  # 深验证单个暂存版本（完整性/元数据/签名）；异常返回 3
maclike-cli update verify all  # 深验证全部暂存版本；异常返回 3
maclike-cli update clean 1.21.0 --yes  # 只清理 updates 下可识别版本目录，并报告释放字节
maclike-cli update prune --yes  # 只清理 .extract-/.stage-/.old- 的 32 位 GUID 临时残留
maclike-cli pack inspect D:\packs\maclike-*  # 校验主题包目录，不写文件
maclike-cli pack inspect D:\packs\maclike.zip  # 校验 zip 主题包，自动临时解压
maclike-cli pack import D:\packs\maclike-* --yes  # 导入主题 + 安装包内图标
maclike-cli pack import D:\packs\maclike.zip --yes  # 从 zip 导入
maclike-cli theme --json           # 打印 theme.json
maclike-cli theme validate X.json  # 只校验外部主题，不写文件
maclike-cli theme import X.json    # 预览导入（安全默认）
maclike-cli theme import X.json --yes  # 备份旧主题后写入
maclike-cli export-theme --out D:\packs
maclike-cli export-theme --zip --out D:\packs  # 直接导出单个 zip 主题包
maclike-cli export-theme --zip --icon-pack maclike --out D:\packs  # zip + 图标资源
maclike-cli apply                  # 只打印生效计划（安全默认）
maclike-cli apply --yes            # 先快照，再执行
maclike-cli apply --yes --json
maclike-cli restore --latest       # 回滚最近快照
maclike-cli restore --snapshot snapshot-20261125-223000-123.json
maclike-cli install muelle         # 调起 MacLike.ps1 安装
maclike-cli license                # 官方构建试用/激活状态（首次运行开始 7 天试用）
maclike-cli license activate <码>  # 激活本机（最多 3 台）
maclike-cli license refresh        # 刷新授权（离线宽限 3 天）
maclike-cli license deactivate     # 解绑本机（数据保留）
```

退出码：`0` 正常；`1` 体检发现错误；`2` 用法/参数错误；`3` 执行有失败项。

`apply` 的默认行为是**演练**，必须显式 `--yes` 才动系统；执行前一定会创建快照。

## 界面

- **总览**：健康分、系统/组件摘要、待处理问题、应用主题/体检/修复冲突。
- **主题**：可视化编辑全部 token（强调色、圆角、模糊、Dock 尺寸与放大、菜单栏、动效、组件目标），保存前校验；支持保存/切换/删除主题档案，导入 `.icns`/PNG 生成图标包，导入外部 `theme.json`（先校验再备份旧文件）、导出目录或 zip 主题包，导出时可把选中的图标包一起带上，也可从目录或 zip 导入主题包并安装包内图标；可把图标包按 LiquiDock 公开 `items.txt` 契约接入 Dock；可预览、同步 Muelle / Flow 的公开配置字段，也可恢复最近备份。
- **组件**：11 个组件的安装、启动、停止、开机自启、打开仓库；安装统一走 `MacLike.ps1`。
- **体检**：按严重程度列出问题、详情和修复建议；Dock 冲突支持一键修复。
- **快照**：新建、查看、回滚、打开目录。
- **设置**：Core 开机自启、数据/日志/安装器路径、最近日志；一键导出诊断包 zip；「验证当前安装」只读核对发布清单，「用公钥验签…」用包外 PEM 验证清单签名；「更新包预检与暂存」可选择本地更新包、验证签名/指纹、暂存到 `updates\<版本>`、检查六列暂存状态、清理暂存或 GUID 临时残留、打开暂存目录，全程不替换当前程序。

关闭主窗口 = 收进托盘；托盘双击恢复，菜单里有"立即体检 / 应用主题 / 退出"。

## 数据与边界

| 内容 | 位置 |
|---|---|
| 主题 | `%LOCALAPPDATA%\MacLike\theme.json` |
| 设置 | `%LOCALAPPDATA%\MacLike\settings.json` |
| 日志 | `%LOCALAPPDATA%\MacLike\logs\maclike-YYYYMMDD.log` |
| 快照 | `%LOCALAPPDATA%\MacLike\snapshots\snapshot-*.json` |
| 主题包 | `%LOCALAPPDATA%\MacLike\exports\maclike-*/` |
| 主题档案 | `%LOCALAPPDATA%\MacLike\profiles\*.json` |
| 图标包 | `%LOCALAPPDATA%\MacLike\icons\<名称>\`（PNG + `icon.ico` + manifest） |
| 更新暂存 | `%LOCALAPPDATA%\MacLike\updates\<版本>\app`（程序文件）+ 同级 `staging.json`（元数据） |
| 发布清单 | 发布包根目录 `release.json`（逐文件大小 + SHA256，不进入自身列表） |
| 主题包临时解压 | `%TEMP%\MacLike\pack-import\zip-*\`（zip 导入结束即删除） |
| 组件配置备份 | `%LOCALAPPDATA%\MacLike\backups\components\<组件id>\*.bak-*` |

安全边界：

- 启动项只写当前用户「启动」文件夹，文件名固定 `MacLike - *.lnk`；卸载/回滚只删这一批。
- 快照只记录主题 + MacLike 管理的启动项 + 组件安装状态，不导出用户其它配置。
- 配置适配器只改声明的键：Muelle 的 `%APPDATA%\Muelle\config.json`、Flow 的 `%APPDATA%\FlowLauncher\Settings\Settings.json`；组件运行中、配置文件缺失或 JSON 损坏时拒绝写入。
- LiquiDock 图标只写它公开文档声明的 `%LOCALAPPDATA%\LiquiDock\items.txt` 普通项 `icon` 字段；不碰 `system`/`kind=separator|settings|plugin`/`icon-credit` 项；写前备份、写后回读，运行中提示重启 Dock。其他 Dock 没有确认契约就不写。
- 配置适配器写入前把原文件备份到 `backups\components`，写入使用临时文件替换，写入后回读校验；未知键原样保留。
- 更新包只预检/暂存到 `updates`，不下载、不替换当前程序；`clean` / `prune` 只动暂存区，拒绝重解析点、越界版本与不可识别目录，未知临时目录保留。
- 不写 HKLM、不改系统文件、不结束非清单内进程。
- 安装需要管理员时由 `MacLike.ps1` 自行提权，Core 不保存任何凭据。

## 支持矩阵

| 组件 | 组 | 安装方式 | Win11 | Win10 | 备注 |
|---|---|---|---|---|---|
| Windhawk | 核心 | 安装器 | ✅ | ⚠️ | 任务栏模组依赖 Win11 |
| AltSnap | 核心 | 便携 zip | ✅ | ✅ | Alt 拖动/缩放 |
| QuickLook | 工具 | MSI | ✅ | ✅ | 空格预览 |
| Muelle | Dock | 安装器 | ✅ | ✅ | 玻璃 Dock + 菜单栏 + 精灵动画 |
| LiquiDock | Dock | 便携 zip | ✅ | ✅ | 1 MB 液态玻璃 |
| FrostDock | Dock | 单文件 | ✅ | ✅ | Dock + 顶栏 + 搜索 |
| MacWin | Dock | 安装器 | ✅ | ✅ | 成套 mac 化 |
| WinDynamicDesktop | 工具 | 便携 | ✅ | ✅ | 动态壁纸 |
| Flow Launcher | 搜索 | 安装器 | ✅ | ✅ | Alt+Space |
| LocalSend | 分享 | 便携 zip | ✅ | ✅ | 局域网互传 |
| macOS 光标 | 工具 | 手动 zip | ✅ | ✅ | 鼠标设置里选方案 |

## 测试

`dotnet test` 覆盖 128 个用例：

- 主题校验：默认合法、空文档、非法色值、圆角/高度/图标越界、未知 provider、菜单栏提供方警告。
- 主题解析：Muelle 不需要 Windhawk、FrostDock 需要、Windhawk 单组件、开关目标、放大倍数夹紧。
- 冲突仲裁：缺 Dock、多 Dock 运行、多 Dock 自启、Windhawk Dock 与独立 Dock、两个任务栏模组、Win10 限制、主题与安装不一致、手势模组提示。
- 体检评分：空机器 80 分 / 4 警告、非法主题扣分、Win10 与非管理员提示、装齐组件 100 分。
- 生效与快照：计划生成、演练零副作用、真实执行启停与导出、快照捕获/回滚、主题包 6 个文件、携带图标包时复制资源并写入 `pack.json`。
- 组件适配器：Muelle 字段映射与未知键保留、运行中拒绝写入、配置缺失/损坏拦截、Flow 材质与动效映射、备份与回读校验、备份恢复。
- 主题档案：保存/列出/应用、同名覆盖保护、非法主题与损坏 JSON 拦截、应用前备份、只删除指定档案。
- 图标解析：ICNS 头部/长度校验、挑最大 PNG 变体、无 PNG 变体返回空、截断块报错。
- 主题包导入：定向检查、导入主题并安装图标、同名图标自动后缀不覆盖、损坏 `pack.json` 拒绝写入；`.zip` 导入解压到临时目录、完成后清理，路径穿越条目拒绝。
- 主题包 zip 导出：目录结构生成 `.zip`、临时目录清理、导出后可直接 `pack import` 回读。
- LiquiDock 图标接入：标签/程序名匹配、跳过 system/settings/plugin/icon-credit、注释与未知键保留、写前备份、无匹配/图标缺失不写、写后回读。
- 发布完整性：目录/zip 清单回读、SHA256 与大小不符、清单外文件、路径穿越、重复路径、版本比较。
- 发布签名：临时 RSA 密钥签名/验签、改写清单失败、错误公钥失败、未签名拒绝、文件顺序不影响规范化字节、未签名清单不输出空 signature。
- zip 签名：先校验原包，再解压签清单并重打包；签名后 zip 回读与验签通过，含清单外文件的包被拒绝。
- 主题包 zip：支持根目录或单层包根目录；路径穿越、重复条目、超限包被拒绝。
- 密钥工作流：`release keygen` 生成 RSA-3072 PEM 并回读指纹一致；默认拒绝覆盖已有密钥，`--yes` 才允许。
- 信任根轮换：公钥目录会逐个尝试 `.pem`，只有匹配签名才通过；`--fingerprint` 与签名公钥不一致时拒绝，即使签名本身有效。
- 设置页验签：可选填期望 SHA256 指纹；签名有效但指纹不符时，界面显示失败而不是通过。
- 数据根隔离：显式数据根下的 `theme.json`、`settings.json`、`icons`、`profiles`、`logs` 都位于根目录内，不写默认 `%LOCALAPPDATA%\MacLike`。
- 更新暂存：更高版本 zip 解压到 `updates\版本\app` 并回读校验，写 `staging.json`；同版本或旧版本拒绝暂存；同包重复暂存不重写，同版本不同包默认拒绝，`--yes` 才覆盖；提供公钥时必须验签通过，错误公钥拒绝。
- 暂存管理：`update list` 按版本列出暂存包并回读完整性、签名和版本状态；`update verify <版本|all>` 对暂存目录做深验证，完整性或元数据异常时返回退出码 3；`update clean <版本|all> --yes` 只删除 updates 内名称可识别的版本目录并报告释放字节，不碰当前程序；`update prune --yes` 只清理 32 位 GUID 后缀的 `.extract/.stage/.old` 临时目录，未知前缀目录保留。
- 暂存并发：外部持有同名 Mutex 时，`clean` 在短超时后明确失败且不删目录；两个不同包并发 `stage` 同一版本时，一个成功、另一个进入覆盖确认分支。
- 暂存元数据：新写入的 `staging.json` 带 schema v1；旧文件缺少 `schemaVersion` 按兼容模式读取；元数据损坏、缺失或 schema 高于当前支持版本时，`list` 仍返回目录并标记 `MetadataStatus`，`verify` 返回失败并给出具体原因。
- 暂存统计：`update stats` 汇总暂存版本数、实际占用字节、清单内容字节、可更新数和临时残留项数；字节只统计暂存目录与严格 GUID 临时目录，重解析点不跟随；可更新数只计完整性、元数据和版本三项都通过的条目；支持 JSON 输出。
- 清理安全：`clean` 拒绝 updates 根目录或暂存目录树内的重解析点、越界版本名和非可识别目录；`prune` 拒绝重解析点，只接受 `.extract-` / `.stage-` / `.old-` 加 32 位十六进制 GUID 的临时名，未知目录保留。
- 暂存列表展示：健康行按版本、完整性、签名、大小、更新状态、元数据分列；异常行标出完整性失败、未签名、不可更新和损坏元数据；字节大小覆盖 B/KB/MB/GB，问题详情进入行悬停文本。

## 版本与后续

v1.0 是"能日常用"的整合层：主题、冲突、体检、回滚、安装桥、托盘 UI、CLI、测试全部可用。

v1.1 补上主题交换闭环：`theme import` / `theme validate`、UI 导入与导出、写入前 `.bak` 备份；39 个单测覆盖解析、校验、备份与不覆盖失败路径。

v1.2 补上诊断闭环：`support-bundle` / 设置页「导出诊断包」生成 zip，包含系统、主题、设置、体检、冲突、组件、配置适配器状态、快照元信息和最近日志，不含第三方私有配置与完整快照。版本号收口到 `CoreInfo` 单一常量。

v1.3 补上组件配置适配器：Muelle 的 `%APPDATA%\Muelle\config.json` 和 Flow 的 `%APPDATA%\FlowLauncher\Settings\Settings.json` 做受控读写；只改公开键、保留未知键、运行中拒绝、写前备份、写后回读；备份可列出并恢复，恢复前再存一份 `before-restore`；CLI `adapters` 和主题页「同步组件配置」共用同一服务；测试总数 45。

v1.4 补上主题档案：把当前主题保存为 `%LOCALAPPDATA%\MacLike\profiles\*.json`，CLI `profiles` 和主题页「主题档案」共用同一服务；档案保存/应用都先校验，应用前备份 `theme.json`，同名覆盖需要明确确认；测试总数 50。

v1.5 补上图标包：`icons build` 和主题页「图标包」从 `.icns`/PNG 生成 16–1024 PNG + 多尺寸 `icon.ico`，存入 `%LOCALAPPDATA%\MacLike\icons`；ICNS 只读取 PNG 变体，不猜私有编码；生成不覆盖已有目录，不替换系统图标；测试总数 54。

v1.6 把图标包接进主题包：`export-theme --icon-pack <id>` 和主题页「随主题包导出」把选中的图标包复制到 `icons/<id>/`，`pack.json` 记录 id、尺寸和文件数；仍然只带资源，不自动替换系统图标、不写 Dock 私有配置；测试总数 56。

v1.7 补上主题包导入闭环：`pack inspect` 预览校验，`pack import --yes` 备份当前主题后导入，并把包内图标资源安装到本地 `icons/`；同名图标自动用 `-2` 后缀，不覆盖已有目录；主题页「导入主题包」使用同一个服务；测试总数 60。

v1.8 补上 zip 主题包导入：`pack inspect/import` 与主题页新增的「导入 zip 主题包」接受 `.zip`，安全解压到临时目录、复用同一套 `theme.json` / `pack.json` / 图标校验，完成后自动清理；拒绝绝对路径、`..` 穿越、超量条目和解压体积上限，不执行包内任何文件；测试总数 63。

v1.9 补上 zip 主题包导出：`export-theme --zip` 和主题页「导出 zip 主题包」先在临时目录生成同样结构，再压缩成单个 `.zip` 并清理临时目录；zip 可直接被 `pack inspect/import` 回读，图标包仍为可选资源；测试总数 64。

v1.10 补上 Dock 图标接入：只接有公开契约的 LiquiDock `%LOCALAPPDATA%\LiquiDock\items.txt`，图标包 id/名称匹配 Dock 标签或程序文件名，只改普通 `[item]` 的 `icon`，跳过 system/separator/settings/plugin 和带 `icon-credit` 的第三方项；写前备份、写后回读，运行中提示重启；CLI `icons apply liquidock <图标包>` 默认预览，主题页「接入 LiquiDock 图标」共用同一服务。契约核查见 `docs/icon-contracts.md`；测试总数 70。

v1.11 补上发布完整性：`build.ps1` 在发布目录生成 `release.json`，记录逐文件相对路径、大小和 SHA256；`release verify` 支持目录、zip、release.json，拒绝清单外文件、路径穿越、重复条目和超限包；`update check` 先校验再比较版本，只提示不下载、不替换。设置页「验证当前安装」复用同一服务。这是完整性清单，不是代码签名；测试总数 77。

v1.12 补上发布清单签名：`release.json` 可选 RSA-PSS-SHA256 签名，签名覆盖规范化清单而不是 zip 字节；`release sign` 用包外私钥签名，`release verify --pubkey --require-signature` 用包外公钥验签，`update check` 可强制签名。build 不提供私钥时保持未签名，不内置生产密钥。这仍不是 Windows Authenticode；测试总数 82。

v1.12.1 把验签入口接进设置页：新增「用公钥验签…」，选择包外 PEM 公钥即可验证当前安装的 `release.json` 签名；只验证清单，文件完整性仍由「验证当前安装」负责。未签名清单不再输出空 `signature` 字段，测试总数 83。

v1.13.0 补上 zip 直接签名：`release sign <zip>` 会先做完整性校验，再临时解压、签 `release.json`、重新打包；默认输出独立的 `-signed.zip`，也支持 `--out` 和 `--yes` 覆盖。签名后的 zip 已回读校验并自动验签；测试总数 85。

v1.13.1 把主题包 zip 导入补齐：支持“压缩文件夹”产生的单层包根目录（如 `MacLike-Theme/theme.json`），根目录混有其他文件或多个目录时拒绝；重复 zip 条目也会被拒绝。测试总数 87。

v1.14.0 补上签名密钥自举：`release keygen --out <目录> --key-id <id>` 生成 RSA-3072 PEM 密钥对，固定文件名 `release-private.pem` / `release-public.pem`，默认拒绝覆盖；`release verify` / `update check` / 设置页验签都会显示公钥 SHA256 指纹，JSON 增加 `publicKeyFingerprint`。私钥仍只用于本地签名，交付包不内置生产密钥；测试总数 89。

v1.15.0 补上信任根轮换：`--pubkey` 可以指向单个 PEM 或一个公钥目录，目录里所有 `.pem` 会按文件名顺序尝试；`--fingerprint` 把信任固定到指定 SHA256 指纹，签名有效但公钥不对仍然拒绝。目录轮换和指纹固定都覆盖 `release verify`、`update check`、zip 签名后的自动回验；测试总数 91。

v1.16.0 补上数据根隔离：`MacLikeCore.exe --data-root <目录>` 和 `maclike-cli --data-root <目录>` 会把主题、日志、快照、图标、档案都写到指定目录；UI 单实例互斥也按数据根区分，默认真实用户配置不受影响。已用这个隔离目录完成一次真实 UI 点击回归：主题页 → 导入 zip 主题包 → 选择包 → 确认 → `MacLike Default` 导入成功，`theme.json` 写入并生成 `theme.json.bak-*` 备份；测试总数 92。

v1.16.1 修正设置页的数据根说明：顶部不再写死“所有数据集中在 `%LOCALAPPDATA%\MacLike`”，改为默认路径 + `--data-root` 说明；设置页“用公钥验签…”已用临时 RSA-3072 密钥签名的运行包完成真实点击回归，界面显示签名有效及公钥指纹。另完成“验证当前安装”的成功与损坏两条 UI 路径：正常包显示 29 文件校验通过，篡改 `README.md` 后显示大小不符。

v1.17.0 把指纹固定补到设置页：验签区新增“期望指纹（可选）”，可填 64 位 SHA256（带不带冒号均可）；留空只验签名，填写后签名有效但指纹不符仍会拒绝。UI 已用正确指纹和错误指纹两条路径回归。

v1.18.0 补上设置页“更新包预检”：可选本地 zip 或 release.json，先做完整性校验，再用清单版本与当前版本比较；可继续选择包外公钥做验签，并沿用上方期望指纹。预检只读，不下载、不安装、不替换文件。

v1.19.0 补上更新包暂存：`update stage <zip>` 和设置页“暂存更新包（不替换）”把完整性校验通过、版本更高的包解压到数据根下 `updates\<版本>\app`，并在同级写 `staging.json`（归档 SHA256、文件数、时间、签名状态）。可选 `--pubkey` / `--fingerprint` / `--require-signature`；提供公钥时验签失败即拒绝。整个过程不碰当前安装目录，也不自动重启；真正替换仍需后续显式授权与单独实现。

v1.19.1 加固暂存区：同一个 zip 重复暂存只报告“已暂存”，不重写 `staging.json`；同版本不同包默认拒绝，CLI 要 `--yes`、设置页要确认对话框后才覆盖暂存区。新增 `update list`（按版本列出、回读完整性/签名/版本状态）和 `update clean <版本|all> --yes`（只删除 `updates` 内的有效暂存目录）。设置页新增“检查暂存”，显示暂存版本数和每个版本的状态。

v1.19.2 补上暂存区清理：`update clean` 返回释放字节；设置页新增“清理全部暂存…”和“清理临时残留…”，都需确认且只动 `updates`。新增 `update prune --yes`，只删除 `.extract-*` / `.stage-*` / `.old-*` 临时目录，保留正常暂存版本和无关目录；遇到重解析点拒绝清理。测试总数 100。

v1.19.3 补上暂存深验证：`update verify <版本|all>` 复用暂存检查，回读每个版本的文件完整性、签名和版本状态；单版本缺失、目录损坏或文件被篡改时返回退出码 3，空 `all` 视为无需验证。CLI 实测覆盖“暂存 1.19.3 → 验证通过 → 篡改 exe → 验证失败 → 清理后空验证通过”。测试总数 103。

v1.19.4 补上暂存写操作串行化：`Stage` / `Clean` / `CleanOrphans` 在写 `updates` 前获取按 updates 根规范路径哈希命名的命名 Mutex，同一数据根跨进程串行；默认等待 30 秒，超时返回“另一个暂存操作正在使用…”而不是继续覆盖。锁只覆盖写操作，`list` / `verify` 仍只读。测试新增外部持锁超时和两包并发暂存两条路径，总数 105。

v1.19.5 补上暂存元数据容错：新写入的 `staging.json` 使用 schema v1；缺少 `schemaVersion` 的旧文件按兼容模式读取；JSON 损坏、必填字段无效或 schema 高于当前支持版本时，`update list` 仍会列出暂存目录并标记问题，不会因为坏元数据整页失败；`update verify` 则把元数据问题计入失败并返回退出码 3。测试新增旧版、损坏、未来 schema 和缺失元数据四条路径，总数 109。

v1.19.6 补上设置页暂存列表结构化：`StagedUpdateDisplay` 把暂存状态拆成版本、完整性、签名、大小、更新状态和元数据六列，异常行按状态着色，完整性错误、元数据问题和逐文件问题进入行悬停详情；不再把全部状态拼成一段文本。新增健康行、异常行、五种元数据状态和四档字节单位测试，总数 121。临时数据根 UI 回归实际读到 `1.20.0 / 完整 / 未签名 / 1.11 MB / 可更新 / 正常`。

v1.19.7 补上暂存统计：`update stats` 复用 `update list` 的暂存检查，汇总版本数、暂存目录实际占用字节、清单内容字节、可更新版本数、已知临时残留项数和残留字节；可更新只计完整性、元数据和版本三项都通过，重解析点不跟随、只记提示。支持 `--json`，新增空目录、正常汇总、损坏包与当前版本持平三条测试，总数 124。临时数据根 CLI 实测 `1.20.0` 暂存包显示 `629 bytes`，加入 `.extract-dead` 后残留计数为 1。

v1.19.8 加固清理安全：`clean` 只识别 `Version` 可解析且名称安全的版本目录，未知目录与越界版本名一律拒绝；`updates` 根或待删目录树内出现重解析点时拒绝删除。`prune` 只清理 `.extract-` / `.stage-` / `.old-` 后接 32 位十六进制 GUID 的真实临时目录，未知前缀目录保留；统计也使用同一严格识别规则。新增根目录联接、嵌套联接、未知目录、越界路径与未知临时名五条负向路径，总数 128。

v1.19.9 做交付前一致性审计：修正 architecture 的冲突规则数（10 → 11）和暂存服务职责，补上 `updates` 数据根说明；CLI 帮助补 `release manifest`、`update stats [--json]` 和 `update prune --yes`，README 命令表补 `release manifest`，设置页标题改为「更新包预检与暂存」并把清理说明改成 32 位 GUID 临时目录与联接保护。测试总数保持 128，无新增替换能力。

v1.20.0 是 8 小时窗口的最终审计版本：只做版本收口、全量构建与测试、`release verify` 复核、运行包/源码包重生成和状态收尾，不新增功能，不改变暂存或清理语义，也不启用替换、下载、回滚、重启或 Authenticode。

后续：

1. 确定生产签名密钥的公钥分发渠道；轮换已可用公钥目录 + 指纹固定，但仍需可信渠道分发公钥。
2. 给其他 Dock 找逐项图标的公开契约；没有就不写，继续只发建议值。
3. 用真实发布证书给 `.exe` 做 Authenticode；再考虑自动更新/增量分发。
4. 企业策略下发。

## 试用与激活（官方构建）

官方构建首次启动免费试用 **7 天**。试用/授权到期后，付费功能（应用主题、安装/启动组件、改开机自启、自动修复冲突，以及 CLI 的 `install` 与带 `--yes` 的写操作）锁定；只读查看、体检、导出、回滚和激活入口始终保留，主题、快照等数据不会被删除。

- 激活：在 Core「设置 → 试用与激活」输入激活码，或 `maclike-cli license activate <激活码>`。同一激活码最多绑定 **3 台**设备，可在设置页或 `maclike-cli license deactivate` 解绑本机释放名额。
- 查看/刷新：`maclike-cli license` 查看状态，`maclike-cli license refresh` 联网刷新租约；已激活设备离线宽限 **3 天**。
- 授权服务：`https://www.imagentx.top/api/software-licenses/{trial,activate,refresh,deactivate}`（`productId=maclike`），可用环境变量 `MACLIKE_LICENSE_BASE_URL` 或 CLI `--license-base-url` 覆盖；客户端不内置任何密钥，本地只存设备标识与租约，不存激活码明文。
- 价格：¥9.9 买断为**建议价，待确认**，不是已定版售价。
- 诚实说明：MacLike 源码为 **MIT**，任何人都可以自行编译使用，不受激活机制限制。收费定位是官方构建、授权与支持，不撤销源码的 MIT 权利。

## 许可

Core 代码 MIT。集成的第三方组件各自遵循其仓库许可证（见 manifest 的 `license` 字段），Core 不重新分发它们的二进制，只调用安装器下载。


