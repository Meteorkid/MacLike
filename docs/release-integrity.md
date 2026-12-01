# 发布完整性与签名

`release.json` 是 v1.11 新增、v1.12 扩展签名的发布包自描述文件，v1.14 补上本机密钥生成与公钥指纹，v1.15 补上公钥目录轮换和指纹固定，v1.19 补上“校验后暂存但不替换”，v1.19.1 补上暂存区重复覆盖保护和列表/清理，v1.19.2 补上释放字节统计和临时残留清理，v1.19.3 补上 `update verify` 暂存深验证，v1.19.4 补上暂存写操作的跨进程锁，v1.19.5 补上 `staging.json` schema 校验与坏元数据容错，v1.19.6 把设置页暂存列表拆成版本、完整性、签名、大小、更新状态和元数据六列，v1.19.7 新增 `update stats` 暂存体积与可更新汇总，v1.19.8 给 `clean` / `prune` 补上重解析点、越界路径和未知目录防御；v1.19.9 对齐 CLI 帮助、README、architecture 和设置页文案；v1.20.0 只做最终审计、版本收口和发布包复核，不新增替换能力。它记录包内每个文件的相对路径、字节数和 SHA256，用来发现下载损坏、打包漏文件、被替换的单个 DLL；可选 `signature` 用包外 RSA 公钥验证发布者身份。

## 生成

`build.ps1` 在 publish 和复制文档之后自动执行：

```powershell
maclike-cli release manifest .\dist
maclike-cli release verify .\dist
```

生成的文件固定在发布根目录：

```json
{
  "product": "MacLike Core",
  "version": "1.20.0",
  "channel": "stable",
  "generatedAt": "2026-11-29T...",
  "totalSize": 1000000,
  "files": [
    {
      "path": "MacLikeCore.exe",
      "size": 161280,
      "sha256": "..."
    }
  ],
  "signature": {
    "algorithm": "RSA-PSS-SHA256",
    "keyId": "release-test",
    "value": "base64..."
  }
}
```

`release.json` 自身不进入文件列表，避免自引用。

## 签名与验签

签名只覆盖 `release.json` 的规范化内容（不含 `signature` 字段），不覆盖 zip 字节；文件完整性由逐文件 SHA256 负责。私钥只在签名时读取，公钥必须从包外提供，不能放在被校验的包里。

先生成一对 RSA 密钥（v1.14.0 起可用内置命令，私钥离线保存，不要提交到仓库）：

```powershell
maclike-cli release keygen --out .\keys --key-id release-2026
```

- 固定写出 `release-private.pem`（PKCS#8）和 `release-public.pem`（SPKI），RSA-3072。
- 目录已有同名密钥时默认拒绝；确认覆盖要加 `--yes`。
- 输出公钥 SHA256 指纹（冒号分隔的十六进制），可用于和发布页/可信渠道核对。
- 也可以自行用 `RSA.Create(3072)` 手动生成，两种来源的 PEM 等价。

轮换或固定信任公钥：

```powershell
# 信任目录：按文件名顺序尝试目录下所有 .pem，匹配签名即通过
maclike-cli release verify .\dist --pubkey .\trusted-keys --require-signature

# 指纹固定：即使签名本身有效，公钥指纹不符也拒绝
maclike-cli release verify .\dist --pubkey .\trusted-keys --fingerprint <公钥SHA256> --require-signature
```

- `--pubkey` 为目录时只读该目录第一层 `*.pem`，不递归；空目录直接失败。
- `--fingerprint` 接受 64 位十六进制，带不带冒号都可以；它需要和 `--pubkey` 同时使用。
- 指纹固定用来防“换掉公钥再重签”，比单独验签更适合固定生产信任根。

然后签名、验签：

```powershell
maclike-cli release sign .\dist --key .\keys\release-private.pem --key-id release-2026
maclike-cli release sign .\MacLike-Core-v1.20.0.zip --key .\keys\release-private.pem --key-id release-2026 --pubkey .\keys\release-public.pem
maclike-cli release verify .\dist --pubkey .\keys\release-public.pem --require-signature
maclike-cli update check .\MacLike-Core-v1.20.0.zip --pubkey .\keys\release-public.pem --require-signature
```

- `release sign <zip>` 会先校验原 zip，再临时解压、签清单、重新打包；默认输出 `<原名>-signed.zip`，不覆盖输入。
- 需要指定输出用 `--out`；目标已存在时要覆盖，必须加 `--yes`。
- 签名后的 zip 会回读校验，确保重打包没有丢文件；`--pubkey` 会同时验签。
- `--require-signature` 没有有效签名会直接失败；它必须和 `--pubkey` 一起用。
- 设置页「用公钥验签…」可选择包外 PEM 公钥，验证当前安装的 `release.json`；它只验证清单，文件完整性仍需「验证当前安装」。
- `release verify` / `update check` 验签成功或失败都会输出公钥 SHA256 指纹；JSON 字段为 `publicKeyFingerprint`，设置页验签状态也会显示。
- RSA 密钥至少 2048 位；过短的密钥会被拒绝。
- 不带 `--pubkey` 时只做完整性校验，输出会明确标注“未验签”。
- build 可以用 `-SigningKey <私钥.pem> -PublicKey <公钥.pem> -SigningKeyId <id>` 一步生成签名包；不提供时生成未签名包，不伪造签名。
- 测试使用运行时生成的临时 RSA 密钥，不包含任何生产密钥。

## 校验

```powershell
maclike-cli release verify .\dist
maclike-cli release verify .\MacLike-Core-v1.20.0.zip
maclike-cli update check .\MacLike-Core-v1.20.0.zip
```

- 目录校验：逐个文件核对大小和 SHA256，并拒绝清单外多出的文件。
- zip 校验：在内存中流式读取，不落盘；支持 zip 根目录直接放文件，或只有一个包根目录（如 `MacLike-Core-v1.20.0/`）。
- zip 安全：拒绝绝对路径、`..`、反斜杠、盘符、空段、重复条目；最多 4096 个条目、解压后最多 256 MB。
- `update check` 只比较清单版本和当前版本，返回 `up-to-date` / `update-available` / `installed-newer`；不联网、不下载、不替换任何文件。

## 暂存（不替换）

v1.19 起，预检通过后可以只把更新包解压到数据根下，当前程序仍然不动：

```powershell
# 假设当前安装 1.20.0，暂存的是一个更高版本
maclike-cli update stage .\MacLike-Core-v1.21.0.zip --pubkey .\trusted --fingerprint <公钥SHA256> --require-signature
maclike-cli update list
maclike-cli update stats
maclike-cli update stats --json
maclike-cli update verify 1.21.0
maclike-cli update verify all
maclike-cli update clean 1.21.0 --yes
maclike-cli update prune --yes
```

- 只接受 `.zip`，且版本必须高于当前版本；同版本或旧版本拒绝。
- 先做完整性校验，再解压到数据根下的 `updates\<版本>\app`；同级 `staging.json` 记录 schema 版本、归档 SHA256、文件数、总大小、暂存时间和签名状态。新写入固定 schema v1；旧文件缺少 `schemaVersion` 兼容读取。
- 元数据缺失、JSON 损坏、必填字段无效或 schema 高于当前支持版本时，目录仍会被 `update list` 列出并标记问题；`update verify` 会把这些情况计入失败并返回 3。元数据不作为替换授权的唯一依据。
- 解压后按清单再核对一次所有文件的大小和 SHA256，失败不落位。
- 提供公钥时验签失败即拒绝；`--require-signature` 没有公钥直接拒绝；指纹需要和公钥一起使用。
- 设置页「暂存更新包（不替换）」使用同一服务，暂存目录可用「打开暂存目录」查看。
- 同包重复暂存只返回“已暂存”，不重写元数据；同版本不同包默认拒绝，CLI 要 `--yes`、设置页要确认后才覆盖暂存区。
- `stage` / `clean` / `prune` 写 `updates` 前会获取按 updates 根哈希命名的命名 Mutex；同一数据根跨进程串行，默认等 30 秒，超时明确失败，不继续覆盖或删除。
- `update list` 列出暂存版本并回读完整性、元数据、签名和版本状态；`update stats` 汇总暂存版本数、占用字节、清单内容字节、可更新数和临时残留，`--json` 输出机器可读字段；`update verify <版本|all>` 对每个暂存目录做深验证，异常时退出码为 3；`update clean <版本|all> --yes` 只清理名称可识别且有暂存标记的版本目录并报告释放字节，未知目录和越界版本拒绝，不碰当前程序。
- `update prune --yes` 只清理 `.extract-` / `.stage-` / `.old-` 加 32 位十六进制 GUID 的真实临时目录；未知前缀目录保留；`updates` 根或候选目录树内出现重解析点时拒绝删除，不跟随链接。
- 设置页「清理全部暂存…」和「清理临时残留…」都需二次确认，且只写 `updates`。
- 暂存不等于安装：当前安装目录、启动项、组件配置都不变，也不会自动重启。应用/替换尚未实现。

## 边界

这是**发布清单签名，不是 Windows Authenticode**：

- SHA256 + RSA 签名能发现文件损坏、漏打包、被单独替换，以及没有私钥的人改写清单。
- 它不能替代 `.exe` 的 Authenticode 签名，也不会让 SmartScreen 变绿；Windows 可执行文件仍应单独签。
- 公钥的分发是信任根：必须从可信渠道拿到 `release-public.pem`，不能从待验证的 zip 里取。
- 当前有暂存器和暂存区管理，没有自动替换器；`update check` 只提示版本，`update stage` 只解压到 `updates`，`update list` / `update stats` / `update verify` / `update clean` / `update prune` 只读或只动暂存区，都不会执行升级；写操作有跨进程锁，元数据有 schema 校验，`clean` / `prune` 还拒绝重解析点、越界路径和未知目录，但锁和元数据都不等于安装授权。
- 不把 `release.json` 或包内公钥当成信任根；签名验证必须显式给包外公钥。
