# MacLike Core · 设计说明 v1.20.0

> 不做第 12 个 Dock，做这些工具之间缺的那层"总控"。
> 本文描述的是**已经实现并跑通**的版本；功能清单与使用方式见 `Core\README.md`。

## 1. 定位

Windows 的界面不归第三方应用画：任务栏、窗口边框、开始菜单属于 explorer + DWM。现有开源生态已经把单点做到很高水位——Dock 有 Muelle / FrostDock / LiquiDock / MacWin，菜单栏和动画有 Windhawk，预览有 QuickLook，窗口拖拽有 AltSnap，搜索有 Flow Launcher，传输有 LocalSend。缺的不是第 12 个组件，而是**让它们看起来像一套东西、并且能安全退回去**的那一层。

所以 Core 的边界是：

- 不重写 Dock / 菜单栏 / 预览器 / 注入引擎。
- 不改系统文件、不替换 shell、不写 HKLM。
- 负责主题分发、冲突仲裁、体检评分、安装桥、快照回滚。

## 2. 工程结构

```
MacLike.Core.sln
├─ src/MacLike.Core.Domain          纯模型与规则（无 IO、无 Windows API）
│  ├─ Theme/ThemeDocument           主题 token + 默认值
│  ├─ Theme/ThemeValidator          纯函数校验
│  ├─ Components/                   组件描述、状态、清单
│  ├─ Conflicts/                    冲突发现、报告、上下文
│  ├─ Health/                       体检问题与评分
│  ├─ Host/SystemProfile            系统画像
│  └─ Snapshot/SnapshotDocument     快照模型
├─ src/MacLike.Core.Application     用例与端口
│  ├─ Abstractions/                 文件、进程、启动项、注册表、Windhawk、安装器、日志
│  ├─ Services/ThemeResolver        主题 → 各组件建议值
│  ├─ Services/ComponentScanner     清单 + 系统探测 → 运行时状态
│  ├─ Services/ConflictAnalyzer     11 条冲突规则
│  ├─ Services/HealthEvaluator      0–100 评分
│  ├─ Services/ThemeApplyService    生成计划、执行计划
│  ├─ Services/SnapshotService      快照、回滚
│  └─ Services/ThemePackExporter    主题包 6 件套 + 可选图标包
│  └─ Services/ThemePackImportService 校验/导入主题包（目录或 zip）与图标资源
│  └─ Icons/LiquiDockIconService    按公开 items.txt 契约接入逐项图标
│  └─ Release/ReleaseManifestService 发布清单、目录/zip 校验与版本检查
│  └─ Release/ReleaseSigningService  release.json 的 RSA-PSS 包外签名/验签
│  └─ Release/ReleaseArchiveSigner  zip 先校验、再解压签名并重打包
│  └─ Release/UpdateStagingService  更新包验后解压到 updates\版本，并负责列表/统计/验证/清理
├─ src/MacLike.Core.Infrastructure   Windows 适配
│  ├─ 文件/进程/启动文件夹/注册表/系统画像
│  ├─ Windhawk 只读探测
│  ├─ MacLike.ps1 安装桥
│  ├─ JSON 主题/设置/快照存储
│  └─ Composition/CoreContainer     组合根
├─ src/MacLike.Core.App              WPF 托盘 + 六页 UI
├─ src/MacLike.Core.Cli              status/check/doctor/apply/restore/...
└─ tests/MacLike.Core.Tests          128 个 xunit 用例
```

依赖方向严格单向：`Domain ← Application ← Infrastructure ← App/Cli`。规则层不依赖 Windows，因此可以在任意平台跑单测；Windows 能力全部通过接口注入，测试用内存实现替换。

## 3. 主题总线

唯一真源是 `%LOCALAPPDATA%\MacLike\theme.json`：

```json
{
  "schemaVersion": 1,
  "name": "MacLike Default",
  "appearance": {
    "accent": "#0A84FF",
    "cornerRadius": 12,
    "font": "Segoe UI Variable",
    "blur": "acrylic"
  },
  "dock": {
    "position": "bottom",
    "height": 64,
    "iconSize": 48,
    "magnify": 1.35,
    "autoHide": false
  },
  "menuBar": {
    "enabled": true,
    "height": 28,
    "showClock": true,
    "showBattery": true,
    "showControlCenter": true
  },
  "motion": {
    "minimize": "genie",
    "durationMs": 320,
    "easing": "ease-out"
  },
  "targets": {
    "dockProvider": "muelle",
    "useWindhawkMenuBar": true,
    "useAltSnap": true,
    "useQuickLook": true
  }
}
```

`ThemeResolver` 把它翻译成：

- Dock 内边距 `(height - iconSize) / 2`、图标间距 `max(6, iconSize / 6)`、放大夹紧到 1.0–1.8。
- Dock provider → 组件 id（muelle / liquidock / frostdock / macwin / windhawk）。
- 菜单栏是否需要 Windhawk：只有 Muelle 和 Windhawk 自带菜单栏，其余组合必须补 Windhawk。
- 每个组件的建议串（中文），写进主题包的 `hints.json` / `apply.md`。

**不做第三方配置写死**：Muelle 的图标列表、Windhawk 模组的私有设置没有稳定契约，Core 只给数值和操作步骤；任何能安全自动化的动作（启停、自启、快照）才自动执行。

主题可以导出，也可以导入：外部 `theme.json` 先解析、再走同一套 `ThemeValidator`，通过后才写入；写入前把当前文件备份成 `theme.json.bak-时间戳`，校验失败绝不覆盖。CLI 的 `theme import` 默认只预览，加 `--yes` 才落盘。

## 4. 冲突仲裁（11 条规则）

| code | 严重度 | 触发 | 可自动修 |
|---|---|---|---|
| `DOCK_MISSING` | 警告 | 一个 Dock 都没装 | 否 |
| `DOCK_MULTIPLE_RUNNING` | 错误 | ≥2 个 Dock 同时运行 | 是（保留主题指定的） |
| `DOCK_THEME_NOT_INSTALLED` | 警告 | 主题选的 Dock 没装 | 否 |
| `DOCK_DRIFT` | 警告 | 只跑了一个，但不是主题指定的 | 是（切到主题 Dock） |
| `DOCK_IDLE` | 提示 | 装了但没运行 | 否 |
| `DOCK_WINDHAWK_VS_APP` | 警告 | `mac-island-dock` + 独立 Dock 同时开 | 是（关 Windhawk Dock 部分/停独立 Dock） |
| `WINDHAWK_TASKBAR_MODS` | 错误 | `mac-island-dock` 与 `macos-style-dock` 同开 | 否（需人工二选一） |
| `GESTURE_SYSTEM_CONFLICT` | 提示 | 装了 Mission Control 手势模组 | 否（提示关系统三指） |
| `WINDHAWK_ON_WIN10` | 错误 | Win10 上装了 Windhawk | 否 |
| `DOCK_MULTIPLE_STARTUP` | 警告 | ≥2 个 Dock 都开机自启 | 是 |
| `MENUBAR_PROVIDER_MISSING` | 警告 | 开菜单栏但 Windhawk 没装且 provider 不是 Muelle | 否 |

优先顺序：`muelle > windhawk > frostdock > liquidock > macwin`；如果主题指定的正在跑，优先保留主题。

## 5. 体检评分

```
score = 100
      - 主题错误 × 15
      - 主题警告 × 5
      - 冲突错误 × 12
      - 冲突警告 × 5
      - 缺失必需组件 × 5
      - 非 Win11 × 8
clamp(0, 100)
```

等级：≥90 优秀 / ≥75 良好 / ≥60 及格 / ≥40 需要处理 / <40 较差。提示级问题不扣分。

问题按 `Severity` 降序排列，每条带 code、区域、详情、修复建议，UI 与 CLI 共用同一份报告。

## 6. 生效与回滚

`ThemeApplyService` 先出计划（纯数据），执行时逐条 try/catch：

1. 停掉非目标 Dock；
2. 启动目标 Dock（已装且未运行）；
3. 目标 Dock 设自启、其余取消；
4. 启动缺失的 AltSnap / QuickLook / Windhawk；
5. 导出主题包。

执行前 `SnapshotService.Capture` 记录主题、启动项、组件安装/自启状态。回滚只还原：

- `theme.json`
- `MacLike - *` 启动项
- 核心自己管理的组件自启

不碰用户其它启动项，不碰第三方私有配置。

CLI 的安全默认：`apply` 不带 `--yes` 只打印计划；带 `--yes` 才执行。UI 弹确认框，同样先快照。

### 6.1 组件配置适配器

`ComponentConfigAdapterService` 管理两份有公开 JSON 模型的配置：

- Muelle：`%APPDATA%\Muelle\config.json`，写 iconSize、magnification、magnifiedSize、dockPosition、autoHide、smartHide、genie、genieSpeed、menuBar、appearance。
- Flow Launcher：`%APPDATA%\FlowLauncher\Settings\Settings.json`，写 UseDropShadowEffect、BackdropType、UseAnimation、AnimationSpeed、CustomAnimationLength。

规则：

1. 字段名来自项目公开源码/配置模型，不靠猜测；主题没有的维度（Flow 的 Theme、ColorScheme）不改。
2. 只改声明键，`pinned`、`groups`、插件数据等未知键原样保留。
3. 组件运行中拒绝写入；配置文件不存在或 JSON 损坏时拒绝。Core 不自动杀进程、不替用户保存组件状态。
4. 写前把原文件备份到 `%LOCALAPPDATA%\MacLike\backups\components\<id>\`，写后重新读取并校验目标值；备份可列出、可恢复，恢复前会把当前文件另存为 `before-restore`。
5. CLI `adapters preview/apply/apply-all/backups/restore` 与主题页「同步组件配置」调用同一个服务；`apply` / `restore` 不带 `--yes` 只预览。

Windhawk 1.7.x 的模组参数没有公开稳定写入契约，暂不提供写适配器，避免“看起来能用、升级就坏”。

### 6.2 主题档案

主题档案把多套 `theme.json` 存在 `%LOCALAPPDATA%\MacLike\profiles\*.json`，用于工作/娱乐/演示等场景快速切换。

- 保存：以档案名生成安全文件名，深拷贝当前主题并把 `Name` 改为档案名；先过同一套 `ThemeValidator`，校验失败不落盘。
- 应用：按 id 或名称读取档案，应用前再次校验；当前 `theme.json` 先备份成 `.bak-时间戳`，再原子写入。
- 删除只允许删除 profiles 目录内枚举到的档案，不删任意路径。
- CLI `profiles` 与主题页「主题档案」调用同一个 `ThemeProfileService`；保存、应用、删除默认都是预览，`--yes` 才执行。

### 6.3 图标包

图标包把 `.icns` / PNG 转成通用资源，存在 `%LOCALAPPDATA%\MacLike\icons\<名称>\`：

- ICNS 只读取容器内的 PNG 变体，按像素面积选最大的一张；不解析老式 ARGB/JPEG2000 块，遇到没有 PNG 变体的文件直接报错。
- 输出 16/32/48/64/128/256/512/1024 PNG，并从 16–256 生成多尺寸 `icon.ico`（PNG frame 格式）。
- 每个包写 `manifest.json`，记录源文件、源 SHA256、尺寸、主图、ICO 和时间。
- 同名包自动追加 `-2`、`-3`，不覆盖已有目录。
- 只生成资源，不替换系统图标、不写第三方 Dock 私有配置；接入哪个 Dock 由后续拿到公开契约后再做。

### 6.4 主题包携带图标资源

主题包导出复用 `ThemePackExporter`，在 6 个配置/说明文件之外，可选携带一个已生成的图标包：

- CLI：`export-theme --icon-pack <id|名称> --out <目录>`；找不到图标包时退出码 2。
- UI：主题页「图标包」卡片选择「随主题包导出」，导出时把选中的包一起带上。
- 目标结构：`icons/<id>/`，内部保留 PNG、`icon.ico` 和 `manifest.json`；`pack.json` 增加 `iconPack`，记录 id、尺寸、文件数。
- 复制前检查目录存在、`manifest.json` 存在、路径不越界；导出目录按时间戳独立创建，不改图标包源目录。
- 仍然只带资源：不自动替换系统图标，也不写任何 Dock 的私有配置。

### 6.5 主题包导入

`ThemePackImportService` 读取 Core 自己导出的目录结构或 `.zip`，先校验再写：

- 接受包含 `theme.json` 的目录；也接受包含同样结构的 `.zip`，先解压到 `%TEMP%\MacLike\pack-import\zip-*`，校验和导入完成后自动清理。
- zip 根目录可直接放 `theme.json`，也支持只包一层包根目录（如 `MacLike-Theme/`，里面再放 `theme.json`）；根目录同时混有其他文件或多个目录时拒绝，避免选错包。
- zip 解压拒绝绝对路径、盘符/冒号、`..` 穿越、越界目标、重复条目、超过 4096 个条目或解压后超过 256 MB 的包；不执行包内任何文件。
- `theme.json` 复用 `ThemeImportService` 的解析、校验、`.bak-时间戳` 备份和原子写入。
- 如果存在 `pack.json` 且声明 `iconPack`，要求 `icons/<id>/manifest.json` 存在；图标 id 不能为空或包含路径分隔符，目录必须在包内。
- 预览阶段只读，不创建导出目录或图标目录；CLI `pack inspect` / `pack import` 默认预览。
- `pack import --yes` 先导入主题，再把图标资源复制到本地 `icons/`；同名图标自动使用 `-2`、`-3`，绝不覆盖已有目录。
- 复制失败时如实报告“主题已导入，但图标包安装失败”，不假装整包成功；不执行包内脚本或可执行文件。
- CLI `pack inspect/import` 与主题页「导入主题包」「导入 zip 主题包」使用同一个服务。

### 6.6 主题包 zip 导出

`ThemePackExporter.ExportZip` 把目录主题包压成单个 `.zip`，供分发和 `pack import` 回读：

- 先在 `%TEMP%\MacLike\export-zip\pack-*` 生成与目录导出完全相同的 6 个配置/说明文件和可选图标资源。
- 使用 `ZipFile.CreateFromDirectory` 压缩，zip 根目录就是 `theme.json`、`pack.json` 等文件；不额外包一层父目录。
- 输出到 `--out` 或 `%LOCALAPPDATA%\MacLike\exports`，文件名沿用 `maclike-时间戳.zip`；同名自动追加 `-2`。
- 无论成功失败都删除临时目录；zip 内仍然不包含可执行文件，不自动替换系统图标，不写 Dock 私有配置。
- CLI `export-theme --zip [--icon-pack <id>]` 与主题页「导出 zip 主题包」共用同一实现。

### 6.7 Dock 自定义图标接入

`LiquiDockIconService` 只接有公开契约的 LiquiDock，文件是 `%LOCALAPPDATA%\LiquiDock\items.txt`：

- 公开契约：LiquiDock v0.3.0 README 明确 `[item]` 块和逐项 `icon` 字段；`ItemStore.cpp` 解析 `icon` / `iconfull` / `icon-credit`。核查记录见 `docs/icon-contracts.md`。
- 只处理普通应用项：有 `path`、没有 `system`、没有 `icon-credit`，且 `kind` 不是 `separator` / `settings` / `plugin`；回收站等内置项和有署名的第三方图标项不自动改。
- 匹配：图标包 id 或名称对比 Dock 项的 `label` 或程序文件名，忽略大小写、空格、连字符、下划线。
- 已有 `icon` 就替换值；没有就插在 `label` 后（无 label 时插在 `path` 后）。保留注释、空行、未知键、其他块和 `iconfull`。
- 写前备份到 `backups\components\liquidock\items.bak-时间戳`；写后回读每个匹配项，失败则恢复原文件。
- 运行中可写，但 LiquiDock 不监听 `items.txt`，需要重启 Dock 才显示；Core 不替用户停止或重启它。
- CLI `icons apply liquidock <图标包>` 默认预览，`--yes` 才写；主题页「接入 LiquiDock 图标」共用同一服务。
- Muelle / FrostDock / MacWin / Windhawk 没有确认逐项图标契约，仍然只给建议值，不写私有配置；Windows `.lnk` 是另一条需要独立备份/恢复的路径，暂不启用。

### 6.8 发布完整性与更新检查

`ReleaseManifestService` 给每次 Release 生成根目录 `release.json`，记录逐文件相对路径、大小和 SHA256；`build.ps1` 在 publish 和复制 docs 后自动生成并回验。

- `release manifest <目录>`：生成清单，不进入文件列表自身。
- `release verify [目录|.zip|release.json]`：目录逐个核对大小/SHA256，并拒绝清单外文件；zip 在内存中流式读取，支持根目录或单层包根目录。
- zip 安全：拒绝绝对路径、`..`、反斜杠、盘符、空段、重复条目；最多 4096 个条目、解压后最多 256 MB；不执行包内文件。
- `update check <目录|.zip|release.json>`：先校验完整性，再比较清单版本和当前版本；只输出 `up-to-date` / `update-available` / `installed-newer`，不联网、不下载、不替换文件。
- 设置页「验证当前安装」只读校验应用目录下的 `release.json`；找不到就明确提示这不是完整发布包。
- 边界：纯 SHA256 清单不能证明发布者身份；能同时替换清单和文件的人仍可伪造。v1.12 的 RSA-PSS 签名把发布者身份建立在包外公钥上，但仍不代替 Windows Authenticode。
- 明细见 `docs/release-integrity.md`。

### 6.9 发布清单签名

`ReleaseSigningService` 给 `release.json` 增加可选的 RSA-PSS-SHA256 签名：

- 签名覆盖清单的规范化 JSON（固定字段顺序、文件按路径排序、时间转 UTC、不含 `signature` 本身），因此空白/文件顺序变化不会破坏验签。
- `release sign <目录> --key <私钥.pem> --key-id <id>`：用包外私钥签名并写回 `release.json`；不提供私钥时 build 保持未签名，不伪造。
- `release keygen --out <目录> --key-id <id>`：生成 RSA-3072 密钥对，固定写出 `release-private.pem` / `release-public.pem`；默认拒绝覆盖，`--yes` 才覆盖。输出公钥 SHA256 指纹（冒号分隔十六进制）。
- `release sign <zip>`：先校验原 zip，再临时解压、签 `release.json`、重新打包；默认输出 `-signed.zip`，不原地覆盖，不执行包内脚本。签名后的 zip 会再回读校验。
- `release verify ... --pubkey <公钥.pem|目录> --require-signature`：`--pubkey` 为文件时验单个公钥；为目录时只读第一层 `*.pem` 并逐个尝试。`--fingerprint <SHA256>` 可把信任固定到唯一公钥，签名有效但指纹不符仍失败。RSA 密钥至少 2048 位。验签结果携带公钥指纹，CLI/JSON/设置页均可见。
- `update check ... --pubkey ... --require-signature`：先做文件完整性，再验签，最后比较版本；仍不下载、不替换。
- 设置页「用公钥验签…」选择包外 PEM 公钥，验证当前安装的 `release.json`；只验证清单，文件完整性仍由「验证当前安装」负责。
- 公钥不能放在被校验的 zip 内；私钥只在签名时读取，不写入发布包。
- 设置页验签支持可选期望 SHA256 指纹：留空只验签名，填写后与签名公钥指纹不一致即拒绝。
- 设置页更新包预检只做完整性、版本和签名检查；选中包后不会下载、解压安装或替换当前程序。

### 6.10 更新包暂存与管理

`UpdateStagingService` 在 v1.19 把“预检通过”推进到“已放到独立暂存区”，v1.19.1 补上重复覆盖保护和暂存区管理，v1.19.2 再补上清理与残留回收，v1.19.3 补上暂存深验证，v1.19.4 补上写操作跨进程串行化，v1.19.5 补上 `staging.json` schema 校验和坏元数据容错，v1.19.6 把设置页暂存列表拆成六列展示，v1.19.7 补上 `update stats` 汇总，v1.19.8 为 `clean` / `prune` 补上重解析点、越界路径和未知目录的防御，v1.19.9 只做帮助、文档和设置页文案对齐，v1.20.0 只做版本收口、全量回归和发布包复核，暂存语义不变，但仍不替换程序：

- `update stage <zip>` / 设置页「暂存更新包（不替换）」先做完整性校验，再拒绝不高于当前版本的包。
- 暂存目录为数据根下 `updates\<版本>\app`，`staging.json` 记录 schema 版本、归档 SHA256、文件数、总字节、暂存时间和签名状态。新写入固定 schema v1；缺少 `schemaVersion` 的旧文件按兼容模式读取；JSON 损坏、必填字段无效或 schema 高于当前支持版本时，元数据不用于填充可信字段，但目录仍可被列出。
- 解压复用 zip 安全边界：拒绝绝对路径、`..`、盘符、重复条目；最多 4096 项、解压后最多 256 MB。
- 解压后按 `release.json` 再核对一次每个文件的大小和 SHA256，校验失败不进入暂存目录。
- 可选 `--pubkey` / `--fingerprint` / `--require-signature`；提供公钥时验签失败即拒绝。签名状态只记在 `staging.json`，应用前仍需再次验证。
- 只用临时目录做替换式落位；失败清理临时目录，不在 `updates` 留下半成品。当前安装目录、启动项和系统设置都不改。
- 同版本同归档 SHA256 且暂存完整时返回“已暂存”，不重写 `staging.json`；同版本不同内容默认拒绝并标记需要覆盖确认，CLI 要 `--yes`、设置页要确认对话框，覆盖范围仍只是暂存区。
- `update list` 扫描 `updates` 下带 `staging.json` 或 `app\release.json` 的版本，回读文件完整性、元数据状态、签名状态和是否高于当前版本，按版本降序输出；坏元数据只标记问题，不中断整个列表。
- `update verify <版本|all>` 复用同一套暂存检查，对每个目录回读文件完整性、元数据、签名和版本状态；单版本缺失、文件被篡改或元数据缺失/损坏/schema 不受支持时退出码为 3，空 `all` 视为无需验证。
- `update stats` 复用 `update list` 的检查，汇总暂存版本数、暂存目录实际占用字节、清单内容字节、可更新版本数、GUID 临时残留项数和残留字节；可更新只计完整性、元数据和版本三项都通过，重解析点不跟随并列入提示；`--json` 输出同名字段。
- `Stage` / `Clean` / `CleanOrphans` 在写 `updates` 前获取按 updates 根规范路径哈希命名的命名 Mutex；同一数据根跨进程串行，默认等 30 秒，超时返回明确错误，不继续覆盖或删除。`list` / `verify` 保持只读，不抢锁。
- `update clean <版本|all> --yes` 只删除名称是合法 `Version`、且目录内有 `staging.json` 或 `app\release.json` 的暂存目录，并统计释放字节；未知目录、非版本名和越界版本一律拒绝；`updates` 根或待删目录树内出现重解析点时拒绝删除，不跟随链接。
- `update prune --yes` 只清理 `.extract-` / `.stage-` / `.old-` 后接 32 位十六进制 GUID 的真实临时目录；未知前缀目录、正常暂存版本和无关目录保留；`updates` 根或候选目录树内出现重解析点时拒绝删除。
- 设置页「检查暂存」用六列表格显示版本、完整性、签名、大小、更新状态和元数据；异常行按状态着色，问题详情放在行悬停文本；「清理全部暂存…」和「清理临时残留…」仍必须二次确认，且只写 `updates`。
- 这不是 Windows Authenticode；`.exe` 的系统信任仍需单独证书。

### 6.11 数据根隔离

`CoreContainer.CreateDefault(packageRoot, dataRoot)` 允许把状态根从默认 `%LOCALAPPDATA%\MacLike` 切到任意目录：

- CLI 全局参数 `--data-root <目录>`；UI 启动参数 `MacLikeCore.exe --data-root <目录>`。
- 主题、设置、日志、快照、图标、主题档案、配置备份、主题包 `exports` 和更新暂存 `updates` 全部落在该根目录内。
- UI 单实例互斥名按规范化后的数据根取 SHA256 前 16 位，不同数据根可同时运行，默认安装仍保持单实例。
- 不提供数据根时行为不变；显式数据根路径会展开环境变量并规范化为绝对路径。
- 该能力用于便携运行、回归测试和隔离诊断，不会自动迁移或复制旧数据。

## 7. 权限与安全边界

- 默认普通用户；安装组件时由 `MacLike.ps1` 自行 UAC 提权。
- 写操作只有七处：`%LOCALAPPDATA%\MacLike`、当前用户启动文件夹、组件进程的启停、经适配器声明的第三方配置文件及其备份、LiquiDock 公开 `items.txt` 的普通项 `icon` 字段及其备份、zip 导入/导出的 `%TEMP%\MacLike` 临时目录（会话结束即删除）、构建期发布目录的 `release.json`。
- 注册表只读，用于识别卸载表和 Windhawk 安装位置。
- 不下载、不校验、不重分发组件二进制；下载逻辑仍归已有的 `MacLike.ps1`。
- 单实例 Mutex，避免两个 Core 同时改配置。

**诊断包边界**：只读收集系统画像、主题、设置、体检、冲突、组件状态、配置适配器状态（字段差异，不含配置原文）、快照元信息和最近 5 个日志（单文件尾部截断 512 KB）；不打包第三方组件私有配置原文、完整快照内容或可执行文件。包内 README 明确提示机器名、用户名和本地路径的隐私风险，发送前需人工检查。

## 8. 性能目标与实际

- 常驻进程：WPF + 托盘，无后台轮询；只在用户操作或托盘菜单触发时扫描。
- 扫描是进程/文件枚举，11 个组件在一台普通机器上 < 100 ms。
- 无数据库、无服务、无驱动；卸载等于删目录。

## 9. 不做什么

- 不自己实现 Dock、菜单栏、Mission Control、预览器的渲染。
- 不替换 explorer、不注入、不改系统 dll。
- 不做全家桶安装包；组件按需下载。
- 不追求像素级复刻，追求"配置一致、行为一致、能退回"。

## 10. 已验证的成功标准

1. 所有组件的 Dock 高度、图标尺寸、动画时长出自同一份 `theme.json`。✅
2. 多 Dock 同时运行/自启会被识别为冲突，并可一键保留主题指定的那个。✅
3. 体检一页纸列出主题错误、缺失组件、Dock 冲突、系统限制。✅
4. 一键回滚主题 + 启动项，不重装系统。✅
5. `dotnet test` 128 个用例全绿；CLI 与 UI 共用同一套规则。✅
6. 外部 `theme.json` 可预览、校验、备份后导入，失败不覆盖当前主题。✅
7. 设置页可一键导出诊断 zip；CLI `support-bundle` 同样可用，包内不含配置原文和完整快照。✅
8. Muelle / Flow 的公开配置可由主题预览、备份后写入，未知键保留；运行中或配置损坏时拒绝。✅
9. 主题可保存为多个档案并快速切换，应用前备份当前主题，档案损坏时拒绝。✅
10. `.icns` / PNG 可生成 16–1024 PNG 与多尺寸 `icon.ico`，不覆盖旧包、不替换系统图标。✅
11. 主题包可选携带图标包到 `icons/<id>/`，`pack.json` 记录资源信息，复制校验失败时整包导出失败。✅
12. 导出的主题包可 `pack inspect` / `pack import` 回来；导入先校验、备份主题，图标同名自动后缀，不覆盖旧目录。✅
13. 主题包 `.zip` 可安全解压、校验、导入并在结束后清理临时目录；支持单层包根目录，路径穿越、重复条目和超限包被拒绝。✅
14. `export-theme --zip` 可导出单文件主题包，zip 根目录可直接 `pack inspect/import` 回读。✅
15. 图标包可按 LiquiDock 公开 `items.txt` 契约写入逐项 `icon`；只改普通应用项、跳过 system/icon-credit，写前备份、写后回读，运行中提示重启。✅
16. Release 包根目录带 `release.json`；目录和 zip 都能逐文件核对 SHA256，`update check` 只比较版本、不联网、不替换。✅
17. `release.json` 可选 RSA-PSS 签名；包外公钥验签，`--require-signature` 缺签名即失败，且不把公钥放进包内。设置页可直接选 PEM 公钥验签。✅
18. `release sign <zip>` 支持先校验原包、再解压签清单并重打包；签名后 zip 回读校验通过，默认不覆盖输入。✅
19. `release keygen` 可离线生成 RSA-3072 PEM 密钥对；验签输出公钥 SHA256 指纹，JSON/CLI/设置页一致；默认不覆盖旧密钥。✅
20. `release verify` / `update check` 的 `--pubkey` 可指向公钥目录并逐个尝试；`--fingerprint` 可固定唯一信任公钥，指纹不符时即使签名有效也拒绝。✅
21. `--data-root` 可把主题、日志、快照、图标、档案、导出和更新暂存切到独立目录；UI 单实例互斥按数据根区分。已用隔离目录完成真实 UI 点击导入 zip 主题包回归。✅
22. 设置页「用公钥验签…」已用临时 RSA-3072 密钥签名的运行包完成点击回归，界面显示签名有效与公钥指纹；顶部数据根说明已改为默认路径 + `--data-root`。✅
23. 「验证当前安装」完成成功与损坏两条 UI 路径；设置页「期望指纹（可选）」接入 `--fingerprint` 同等语义，正确指纹通过、错误指纹拒绝。✅
24. 设置页「更新包预检」支持本地 zip/release.json，展示完整性、版本和签名状态；可选用包外公钥和期望指纹继续验签，不下载、不替换。✅
25. `update stage` / 设置页「暂存更新包（不替换）」把更高版本解压到 `updates\<版本>\app` 并回读校验；当前安装目录不变。✅
26. `update verify <版本|all>` 深验证暂存版本的文件完整性、签名与版本状态；文件被篡改或目录缺失时返回 3，空 `all` 不报错。✅
27. `stage` / `clean` / `prune` 共用按 updates 根哈希命名的跨进程 Mutex；外部持锁时短超时失败且不删目录，两个不同包并发暂存时一个成功、另一个进入覆盖确认。✅
28. `staging.json` 固定写 schema v1；旧文件缺少 `schemaVersion` 兼容读取；损坏、缺失或未来 schema 在 `list` 中只标记问题，在 `verify` 中返回 3，并有旧版/损坏/未来/缺失四条测试。✅
29. 设置页暂存列表拆成版本、完整性、签名、大小、更新状态和元数据六列；异常行按状态着色，问题详情放在行悬停提示；五类元数据状态和四档字节单位均有测试，临时数据根 UI 回归实际读到六列值。✅
30. `update stats` 汇总暂存版本数、实际占用字节、清单内容字节、可更新数和临时残留数，支持 `--json`；空目录、正常汇总、损坏包与当前版本持平均有测试，临时数据根 CLI 回归通过。✅
31. `clean` / `prune` 拒绝 `updates` 根与待删目录树内的重解析点、越界版本名和不可识别目录；`prune` 只接受真实 GUID 临时名，未知目录保留；五条负向路径测试通过。✅
32. CLI 帮助、`Core\README.md`、本设计说明、`release-integrity.md` 和设置页文案已对齐：冲突规则统一为 11 条，数据根含 `updates`/`exports`，清理说明写 32 位 GUID 临时目录与联接保护。✅

## 11. 后续

- 确定生产签名密钥的公钥分发渠道；轮换已可用公钥目录 + 指纹固定，但仍需可信渠道分发公钥。
- 给其他 Dock 找逐项图标的公开契约；没有就不写，继续只发建议值。
- 用真实发布证书给 `.exe` 做 Authenticode；再做下载、自动替换和增量分发。
- 更新包暂存已实现；自动替换必须单独设计备份、回滚、运行中进程退出和用户确认。
- 企业策略下发。

