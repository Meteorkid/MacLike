using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Application.Icons;
using MacLike.Core.Application.Licensing;
using MacLike.Core.Application.Release;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Common;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Health;
using MacLike.Core.Domain.Host;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Infrastructure.Composition;
using MacLike.Core.Infrastructure.Icons;
using MacLike.Core.Infrastructure.Logging;

namespace MacLike.Core.Cli;

internal static class Commands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static int Run(CoreContainer core, CliOptions options)
    {
        // 首次启动开始 7 天试用；到期只锁付费写操作，只读/导出/回滚/激活入口保留。
        if (options.Command is not ("license" or "version"))
        {
            var license = core.License.EnsureTrialAsync().GetAwaiter().GetResult();
            if (!license.IsUsable && RequiresLicense(options))
            {
                if (options.Json)
                {
                    WriteJson(new { ok = false, license = ToLicenseDto(license), message = license.MessageZh });
                }
                else
                {
                    Console.Error.WriteLine(license.MessageZh);
                    Console.Error.WriteLine("激活：maclike-cli license activate <激活码>（最多 3 台，可解绑）");
                }

                return 3;
            }
        }

        return options.Command switch
        {
            "status" => Status(core, options),
            "check" => Check(core, options),
            "conflicts" => Conflicts(core, options),
            "doctor" => Doctor(core, options),
            "support-bundle" => SupportBundle(core, options),
            "components" => Components(core, options),
            "adapters" => Adapters(core, options),
            "profiles" => Profiles(core, options),
            "icons" => Icons(core, options),
            "release" => Release(core, options),
            "update" => Update(core, options),
            "pack" => Pack(core, options),
            "export-theme" => ExportTheme(core, options),
            "apply" => Apply(core, options),
            "restore" => Restore(core, options),
            "install" => Install(core, options),
            "theme" => Theme(core, options),
            "license" => License(core, options),
            "version" => Version(options),
            _ => Unknown(options),
        };
    }

    public static void PrintHelp()
    {
        Console.WriteLine(@"MacLike Core CLI — 主题总线 / 冲突仲裁 / 体检 / 回滚

用法：maclike-cli <命令> [选项]

命令：
  status               一眼看清系统、主题、11 个组件的状态
  check                体检：校验主题 + 冲突 + 缺失组件，输出评分
  conflicts            只列冲突规则的结果，以及哪些能自动修复
  doctor               环境自检（路径、权限、安装器、Windhawk、日志）
  support-bundle       导出诊断包 zip（主题/设置/体检/冲突/组件/日志）
  components           列出组件清单与安装状态
  adapters             列出可读写的组件配置适配器
  adapters preview <id> 预览某个组件的配置差异（只读）
  adapters apply <id>  预览；加 --yes 才备份并写入
  adapters apply-all    预览所有可用适配器；加 --yes 才批量写入
  adapters backups <id> 列出该组件的配置备份
  adapters restore <id> [备份文件]  恢复最近备份；加 --yes 才写入
  profiles             列出主题档案
  profiles save <名称> 预览保存当前主题为档案；加 --yes 才写入
  profiles use <名称>  预览应用档案；加 --yes 才备份并覆盖当前主题
  profiles delete <名称> 预览删除档案；加 --yes 才删除
  icons                列出图标包
  icons build <文件>   从 .icns / PNG 生成 16–1024 PNG + icon.ico（输出到 icons/）
  icons apply liquidock <图标包>  预览把图标写入 LiquiDock 公开 items.txt；加 --yes 才备份并写入
  release manifest <目录> 生成 release.json（逐文件 SHA256/大小）
  release keygen --out <目录> 生成 RSA-3072 PEM 密钥对（私钥离线保存）
  release sign <目录|.zip> 用包外 RSA 私钥签名；zip 会先校验再重新打包（--key + --key-id）
  release verify [目录|.zip|release.json] 只读校验发布完整性；加 --pubkey 验签（文件或公钥目录）
  update check <目录|.zip|release.json> 校验清单、可选验签并比较版本，不联网、不替换文件
  update stage <更新包.zip> 校验并可选验签，把更高版本解压暂存到 updates\<版本>；不替换当前程序
  update list          列出暂存版本并回读校验
  update stats [--json] 汇总暂存版本数、占用字节、可更新数和临时残留数
  update verify <版本|all> 深验证暂存版本完整性、元数据、签名与版本状态；有异常返回 3
  update clean <版本|all> 只清理 updates 下可识别的版本暂存目录；拒绝重解析点和未知目录；必须加 --yes
  update prune         清理本次生成的 .extract-/.stage-/.old- GUID 临时残留；拒绝重解析点；必须加 --yes
  pack inspect <目录|.zip> 校验主题包（不改文件）
  pack import <目录|.zip> 预览导入；加 --yes 才写主题 + 安装包内图标
  theme                打印当前主题（--json 输出原文）
  theme validate <文件> 只校验外部 theme.json，不写文件
  theme import <文件>  预览导入；加 --yes 才覆盖 theme.json（自动备份）
  export-theme [--zip] [--icon-pack <名称>] 导出主题包（配置 + 说明，可选图标包）
  apply                生成生效计划；加 --yes 才真正执行
  restore              回滚：--latest 或 --snapshot <文件>
  install <组件id>     调起 MacLike.ps1 安装指定组件
  license              查看官方构建试用/激活状态（首次运行开始 7 天试用）
  license activate <激活码>  输入激活码激活本机（最多 3 台）
  license refresh      联网刷新授权租约（离线宽限 3 天）
  license deactivate   解绑本机，释放名额（数据保留）
  version              版本信息

通用选项：
  --json               机器可读输出
  --yes, -y            确认执行（apply / restore / adapters apply / profiles save / profiles use / profiles delete / pack import / icons apply / update clean / update prune；update stage 覆盖同版本暂存也要 --yes）
  --dry-run            只演练，不改系统
  --out <目录>         导出目录
  --icon-pack <名称>   主题包携带的图标包（icons list 里的 id 或名称）
  --zip                 导出为单个 .zip 主题包（与 pack import 配套）
  --snapshot <文件>    指定快照
  --latest             使用最近一份快照
  --package-root <目录> 指定 MacLike 包根
  --key <私钥.pem>      release sign 的 RSA 私钥（只在签名时读取）
  --pubkey <公钥.pem|目录> release verify / update check / update stage / release sign 的包外 RSA 公钥；目录会尝试其中所有 .pem
  --fingerprint <SHA256>  可与 --pubkey 同用，只接受指定公钥指纹（64 位十六进制，可带冒号）
  --data-root <目录>      指定 MacLike 数据根（默认 %LOCALAPPDATA%\MacLike；用于便携/隔离测试）
  --license-base-url <URL> 授权服务地址（默认 https://www.imagentx.top，也可用环境变量 MACLIKE_LICENSE_BASE_URL）
  --key-id <id>         签名标识，默认 maclike-release
  --require-signature    没有有效签名时直接失败（需同时给 --pubkey）

退出码：0 正常；1 体检发现错误；2 用法错误；3 执行有失败项。");
    }


    /// <summary>到期后锁定的付费写操作；只读、预览、导出、回滚与激活入口始终保留。</summary>
    private static bool RequiresLicense(CliOptions options)
    {
        var sub = options.Arguments.Count == 0 ? string.Empty : options.Arguments[0].ToLowerInvariant();
        return options.Command switch
        {
            "install" => true,
            "apply" => options.Yes,
            "adapters" => options.Yes && sub is "apply" or "apply-all" or "restore",
            "profiles" => options.Yes && sub is "save" or "use" or "delete",
            "icons" => sub == "build" || (options.Yes && sub == "apply"),
            "pack" => options.Yes && sub == "import",
            "theme" => options.Yes && sub == "import",
            _ => false,
        };
    }

    private static object ToLicenseDto(LicenseStatus status) => new
    {
        state = status.State.ToString(),
        stateText = status.StateTextZh,
        usable = status.IsUsable,
        expiresAt = status.ExpiresAt?.ToString("o"),
        daysRemaining = status.DaysRemaining,
        maxDevices = LicenseService.MaxDevices,
        suggestedPrice = LicenseService.SuggestedPriceTextZh,
        message = status.MessageZh,
    };

    private static int License(CoreContainer core, CliOptions options)
    {
        var sub = options.Arguments.Count == 0 ? "status" : options.Arguments[0].ToLowerInvariant();
        LicenseOperationResult? operation = null;
        LicenseStatus status;
        switch (sub)
        {
            case "status":
            case "trial":
                status = core.License.EnsureTrialAsync().GetAwaiter().GetResult();
                break;
            case "activate":
                if (options.Arguments.Count < 2)
                {
                    Console.Error.WriteLine("用法：maclike-cli license activate <激活码>");
                    return 2;
                }

                operation = core.License.ActivateAsync(options.Arguments[1]).GetAwaiter().GetResult();
                status = operation.Status;
                break;
            case "refresh":
                operation = core.License.RefreshAsync().GetAwaiter().GetResult();
                status = operation.Status;
                break;
            case "deactivate":
                operation = core.License.DeactivateAsync().GetAwaiter().GetResult();
                status = operation.Status;
                break;
            default:
                Console.Error.WriteLine($"未知 license 子命令：{sub}（可用 status/activate/refresh/deactivate）");
                return 2;
        }

        if (options.Json)
        {
            WriteJson(new
            {
                ok = operation?.Success ?? true,
                license = ToLicenseDto(status),
                message = operation?.MessageZh ?? status.MessageZh,
            });
        }
        else
        {
            Console.WriteLine($"授权状态：{status.StateTextZh}");
            if (status.ExpiresAt is { } expiry)
            {
                Console.WriteLine($"到期：{expiry.ToLocalTime():yyyy-MM-dd HH:mm}（剩余 {status.DaysRemaining ?? 0} 天）");
            }

            Console.WriteLine(operation?.MessageZh ?? status.MessageZh);
            Console.WriteLine("说明：源码为 MIT，自行编译不受激活限制；收费定位为官方构建、授权与支持。");
        }

        return operation is { Success: false } ? 3 : 0;
    }

    private static int Unknown(CliOptions options)
    {
        Console.Error.WriteLine($"未知命令：{options.Command}");
        PrintHelp();
        return 2;
    }

    private static int Release(CoreContainer core, CliOptions options)
    {
        var sub = options.Arguments.Count == 0 ? "verify" : options.Arguments[0].ToLowerInvariant();
        if (sub == "manifest")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine("release manifest 需要目标目录。用法：release manifest <目录>");
                return 2;
            }

            try
            {
                var directory = options.Arguments[1];
                var manifest = core.Release.Create(directory, CoreInfo.Version);
                core.Release.Write(directory, manifest);
                if (options.Json)
                {
                    WriteJson(ToReleaseManifestDto(manifest));
                }
                else
                {
                    Console.WriteLine($"已生成 {Path.Combine(directory, ReleaseManifestService.ManifestFileName)}");
                    Console.WriteLine($"版本 {manifest.Version} · {manifest.Files.Count} 个文件 · {manifest.TotalSize} bytes");
                }

                return 0;
            }
            catch (Exception ex)
            {
                if (options.Json)
                {
                    WriteJson(new { ok = false, message = ex.Message });
                }
                else
                {
                    Console.Error.WriteLine("生成 release.json 失败：" + ex.Message);
                }

                return 3;
            }
        }

        if (sub == "keygen")
        {
            if (string.IsNullOrWhiteSpace(options.Out))
            {
                Console.Error.WriteLine("用法：release keygen --out <目录> [--key-id <id>] [--yes]");
                return 2;
            }

            try
            {
                var pair = core.ReleaseSigning.GenerateKeyPair(
                    options.Out,
                    options.KeyId ?? "maclike-release",
                    overwrite: options.Yes);
                if (options.Json)
                {
                    WriteJson(new
                    {
                        ok = true,
                        keyId = pair.KeyId,
                        keySize = pair.KeySize,
                        privateKey = pair.PrivateKeyPath,
                        publicKey = pair.PublicKeyPath,
                        fingerprint = pair.PublicKeyFingerprint,
                    });
                }
                else
                {
                    Console.WriteLine($"已生成 RSA-{pair.KeySize} 发布签名密钥：{pair.KeyId}");
                    Console.WriteLine("私钥：" + pair.PrivateKeyPath + "（离线保存，不要提交到仓库）");
                    Console.WriteLine("公钥：" + pair.PublicKeyPath);
                    Console.WriteLine("公钥指纹（SHA256）：" + pair.PublicKeyFingerprint);
                }

                return 0;
            }
            catch (Exception ex)
            {
                if (options.Json)
                {
                    WriteJson(new { ok = false, message = ex.Message });
                }
                else
                {
                    Console.Error.WriteLine("生成密钥失败：" + ex.Message);
                }

                return 3;
            }
        }

        if (sub == "sign")
        {
            if (options.Arguments.Count < 2 || string.IsNullOrWhiteSpace(options.KeyPath))
            {
                Console.Error.WriteLine("用法：release sign <目录|.zip> --key <私钥.pem> [--key-id <id>] [--out <签名后的.zip>] [--yes]");
                return 2;
            }

            try
            {
                var target = options.Arguments[1];
                if (string.Equals(Path.GetExtension(target), ".zip", StringComparison.OrdinalIgnoreCase))
                {
                    var archiveResult = core.ReleaseArchiveSigner.Sign(
                        target,
                        options.KeyPath,
                        options.KeyId ?? "maclike-release",
                        outputPath: options.Out,
                        publicKeyPath: options.PublicKeyPath,
                        expectedFingerprint: options.Fingerprint,
                        overwrite: options.Yes);
                    if (options.Json)
                    {
                        WriteJson(new
                        {
                            ok = archiveResult.SignatureCheck?.Ok ?? true,
                            message = archiveResult.Message,
                            source = archiveResult.SourceArchivePath,
                            output = archiveResult.OutputArchivePath,
                            fileCount = archiveResult.FileCount,
                            sizeBytes = archiveResult.SizeBytes,
                            signature = ToReleaseSignatureDto(archiveResult.Manifest.Signature),
                            signatureCheck = ToSignatureCheckDto(archiveResult.SignatureCheck),
                        });
                    }
                    else
                    {
                        Console.WriteLine(archiveResult.Message);
                        Console.WriteLine("说明：已先校验原 zip，再解压、签清单并重新打包；未执行包内脚本。");
                        if (archiveResult.SignatureCheck is not null)
                        {
                            Console.WriteLine(archiveResult.SignatureCheck.Message);
                        }
                    }

                    return archiveResult.SignatureCheck is null || archiveResult.SignatureCheck.Ok ? 0 : 3;
                }

                var directory = target;
                var manifestPath = Path.Combine(directory, ReleaseManifestService.ManifestFileName);
                var manifest = core.Release.Load(manifestPath);
                var signed = core.ReleaseSigning.Sign(manifest, options.KeyPath, options.KeyId ?? "maclike-release");
                core.Release.Write(directory, signed);
                var check = options.PublicKeyPath is null
                    ? null
                    : core.ReleaseSigning.VerifyTrusted(signed, options.PublicKeyPath, options.Fingerprint);
                if (options.Json)
                {
                    WriteJson(new
                    {
                        ok = check?.Ok ?? true,
                        message = check?.Message ?? "已签名；未提供 --pubkey，未验证。",
                        signature = ToReleaseSignatureDto(signed.Signature),
                    });
                }
                else
                {
                    Console.WriteLine($"已写入签名：{signed.Signature?.KeyId} / {signed.Signature?.Algorithm}");
                    Console.WriteLine(Path.Combine(directory, ReleaseManifestService.ManifestFileName));
                    if (check is not null)
                    {
                        Console.WriteLine(check.Message);
                        if (check.PublicKeyFingerprint is { } fingerprint)
                        {
                            Console.WriteLine("公钥指纹（SHA256）：" + fingerprint);
                        }
                    }
                }

                return check is null || check.Ok ? 0 : 3;
            }
            catch (Exception ex)
            {
                if (options.Json)
                {
                    WriteJson(new { ok = false, message = ex.Message });
                }
                else
                {
                    Console.Error.WriteLine("签名失败：" + ex.Message);
                }

                return 3;
            }
        }

        if (sub == "verify")
        {
            var path = options.Arguments.Count >= 2 ? options.Arguments[1] : AppContext.BaseDirectory;
            var result = core.Release.VerifyPath(path);
            var auth = Authenticate(core, result, options);
            if (options.Json)
            {
                WriteJson(ToReleaseVerifyDto(result, result.Ok && auth.Ok, auth.Message, auth.Check));
            }
            else
            {
                Console.WriteLine(result.Message);
                Console.WriteLine(auth.Message);
                if (auth.Check?.PublicKeyFingerprint is { } fingerprint)
                {
                    Console.WriteLine("公钥指纹（SHA256）：" + fingerprint);
                }
                Console.WriteLine("路径：" + result.Root);
                foreach (var issue in result.Issues.Take(12))
                {
                    Console.WriteLine("  · " + issue);
                }

                if (result.Issues.Count > 12)
                {
                    Console.WriteLine($"  … 另 {result.Issues.Count - 12} 项");
                }
            }

            return result.Ok && auth.Ok ? 0 : 3;
        }

        Console.Error.WriteLine($"未知 release 子命令：{sub}");
        Console.Error.WriteLine("用法：release [manifest|keygen|sign|verify] <目录|.zip|release.json>");
        return 2;
    }

    private static int Update(CoreContainer core, CliOptions options)
    {
        var sub = options.Arguments.Count == 0 ? string.Empty : options.Arguments[0].ToLowerInvariant();
        if (sub is not ("check" or "stage" or "list" or "stats" or "verify" or "clean" or "prune"))
        {
            Console.Error.WriteLine("用法：update check <目录|.zip|release.json>");
            Console.Error.WriteLine("      update stage <更新包.zip> [--pubkey <公钥>] [--fingerprint <SHA256>] [--require-signature] [--yes]");
            Console.Error.WriteLine("      update list");
            Console.Error.WriteLine("      update stats [--json]");
            Console.Error.WriteLine("      update verify <版本|all>");
            Console.Error.WriteLine("      update clean <版本|all> 只清理可识别版本暂存目录；拒绝重解析点和未知目录；必须加 --yes");
            Console.Error.WriteLine("      update prune 只清理 GUID 临时残留；拒绝重解析点；必须加 --yes");
            return 2;
        }

        if (sub == "stats")
        {
            var stats = core.UpdateStaging.Stats(core.Paths.UpdatesDirectory, CoreInfo.Version);
            if (options.Json)
            {
                WriteJson(new
                {
                    ok = stats.Ok,
                    message = stats.Message,
                    stagedVersionCount = stats.StagedVersionCount,
                    totalBytes = stats.TotalBytes,
                    payloadBytes = stats.PayloadBytes,
                    updatableCount = stats.UpdatableCount,
                    temporaryResidualCount = stats.TemporaryResidualCount,
                    temporaryResidualBytes = stats.TemporaryResidualBytes,
                    versions = stats.Versions,
                    issues = stats.Issues,
                });
            }
            else
            {
                var writer = stats.Ok ? Console.Out : Console.Error;
                writer.WriteLine(stats.Message);
                if (stats.Versions.Count > 0)
                {
                    writer.WriteLine("版本：" + string.Join("、", stats.Versions));
                }

                foreach (var issue in stats.Issues.Take(12))
                {
                    writer.WriteLine("  · " + issue);
                }
            }

            return stats.Ok ? 0 : 3;
        }

        if (sub == "list")
        {
            var list = core.UpdateStaging.List(core.Paths.UpdatesDirectory, CoreInfo.Version);
            if (options.Json)
            {
                WriteJson(new
                {
                    ok = list.Ok,
                    message = list.Message,
                    updates = list.Updates.Select(ToStagedUpdateDto),
                });
            }
            else
            {
                var writer = list.Ok ? Console.Out : Console.Error;
                writer.WriteLine(list.Message);
                foreach (var update in list.Updates)
                {
                    var state = update.IntegrityOk ? "完整" : ("异常：" + update.IntegrityMessage);
                    var signature = update.SignatureKeyId is null
                        ? "未签名"
                        : (update.SignatureVerified ? "已验签" : "带签名未验签");
                    var newer = update.NewerThanCurrent ? "可更新" : "不高于当前";
                    var metadata = update.MetadataOk ? string.Empty : " · 元数据异常：" + update.MetadataStatus;
                    writer.WriteLine($"  {update.Version} · {update.FileCount} 文件 · {update.TotalSize} bytes · {state} · {signature} · {newer}{metadata}");
                    writer.WriteLine($"    {update.AppRoot}");
                    foreach (var issue in update.Issues.Take(3))
                    {
                        writer.WriteLine("    · " + issue);
                    }
                }
            }

            return list.Ok ? 0 : 3;
        }

        if (sub == "verify")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine("update verify 缺少版本号或 all。");
                return 2;
            }

            var version = options.Arguments[1];
            var verifyStaged = core.UpdateStaging.Verify(
                core.Paths.UpdatesDirectory,
                version,
                all: string.Equals(version, "all", StringComparison.OrdinalIgnoreCase),
                currentVersion: CoreInfo.Version);
            if (options.Json)
            {
                WriteJson(new
                {
                    ok = verifyStaged.Ok,
                    message = verifyStaged.Message,
                    target = verifyStaged.Target,
                    updates = verifyStaged.Updates.Select(ToStagedUpdateDto),
                    issues = verifyStaged.Issues,
                });
            }
            else
            {
                var writer = verifyStaged.Ok ? Console.Out : Console.Error;
                writer.WriteLine(verifyStaged.Message);
                foreach (var update in verifyStaged.Updates)
                {
                    var state = update.IntegrityOk ? "完整" : ("异常：" + update.IntegrityMessage);
                    var signature = update.SignatureKeyId is null
                        ? "未签名"
                        : (update.SignatureVerified ? "已验签" : "带签名未验签");
                    var metadata = update.MetadataOk ? string.Empty : " · 元数据异常：" + update.MetadataStatus;
                    writer.WriteLine($"  {update.Version} · {state} · {signature} · {update.FileCount} 文件 · {update.TotalSize} bytes{metadata}");
                }

                foreach (var issue in verifyStaged.Issues.Take(12))
                {
                    writer.WriteLine("  · " + issue);
                }
            }

            return verifyStaged.Ok ? 0 : 3;
        }

        if (sub == "prune")
        {
            var prune = core.UpdateStaging.CleanOrphans(core.Paths.UpdatesDirectory, options.Yes);
            if (options.Json)
            {
                WriteJson(new
                {
                    ok = prune.Ok,
                    message = prune.Message,
                    requiresConfirmation = prune.RequiresConfirmation,
                    removedEntries = prune.RemovedEntries,
                    removedBytes = prune.RemovedBytes,
                    issues = prune.Issues,
                });
            }
            else
            {
                var writer = prune.Ok ? Console.Out : Console.Error;
                writer.WriteLine(prune.Message);
                foreach (var issue in prune.Issues.Take(12))
                {
                    writer.WriteLine("  · " + issue);
                }
            }

            return prune.Ok ? 0 : 3;
        }

        if (sub == "clean")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine("update clean 缺少版本号或 all。");
                return 2;
            }

            var version = options.Arguments[1];
            var clean = core.UpdateStaging.Clean(
                core.Paths.UpdatesDirectory,
                version,
                all: string.Equals(version, "all", StringComparison.OrdinalIgnoreCase),
                confirmed: options.Yes);
            if (options.Json)
            {
                WriteJson(new
                {
                    ok = clean.Ok,
                    message = clean.Message,
                    requiresConfirmation = clean.RequiresConfirmation,
                    removedVersions = clean.RemovedVersions,
                    removedBytes = clean.RemovedBytes,
                    issues = clean.Issues,
                });
            }
            else
            {
                var writer = clean.Ok ? Console.Out : Console.Error;
                writer.WriteLine(clean.Message);
                foreach (var issue in clean.Issues.Take(12))
                {
                    writer.WriteLine("  · " + issue);
                }
            }

            return clean.Ok ? 0 : 3;
        }

        if (options.Arguments.Count < 2)
        {
            Console.Error.WriteLine($"update {sub} 缺少发布清单或发布包路径。");
            return 2;
        }

        if (sub == "stage")
        {
            var staged = core.UpdateStaging.Stage(
                options.Arguments[1],
                CoreInfo.Version,
                core.Paths.UpdatesDirectory,
                options.PublicKeyPath,
                options.Fingerprint,
                options.RequireSignature,
                overwrite: options.Yes);
            if (options.Json)
            {
                WriteJson(ToUpdateStagingDto(staged));
            }
            else
            {
                var writer = staged.Ok ? Console.Out : Console.Error;
                writer.WriteLine(staged.Message);
                foreach (var issue in staged.Issues.Take(12))
                {
                    writer.WriteLine("  · " + issue);
                }

                if (staged.SignatureCheck?.PublicKeyFingerprint is { } fingerprint)
                {
                    writer.WriteLine("公钥指纹（SHA256）：" + fingerprint);
                }

                if (staged.Ok)
                {
                    writer.WriteLine("只暂存到数据根下；当前程序未替换。");
                }
            }

            return staged.Ok ? 0 : 3;
        }

        var verify = core.Release.VerifyPath(options.Arguments[1]);
        if (!verify.Ok || verify.Manifest is null)
        {
            if (options.Json)
            {
                WriteJson(ToReleaseVerifyDto(verify, false, verify.Message, null));
            }
            else
            {
                Console.Error.WriteLine(verify.Message);
                foreach (var issue in verify.Issues.Take(12))
                {
                    Console.Error.WriteLine("  · " + issue);
                }
            }

            return 3;
        }

        var auth = Authenticate(core, verify, options);
        if (!auth.Ok)
        {
            if (options.Json)
            {
                WriteJson(ToReleaseVerifyDto(verify, false, auth.Message, auth.Check));
            }
            else
            {
                Console.Error.WriteLine(auth.Message);
            }

            return 3;
        }

        var check = core.Release.Check(verify.Manifest, CoreInfo.Version);
        if (options.Json)
        {
            WriteJson(new
            {
                releaseCheck = ToReleaseCheckDto(check),
                signatureCheck = ToSignatureCheckDto(auth.Check),
                manifest = ToReleaseManifestDto(verify.Manifest),
            });
        }
        else
        {
            Console.WriteLine(verify.Message);
            Console.WriteLine(auth.Message);
            if (auth.Check?.PublicKeyFingerprint is { } fingerprint)
            {
                Console.WriteLine("公钥指纹（SHA256）：" + fingerprint);
            }
            Console.WriteLine(check.Message);
            Console.WriteLine("只做校验和版本比较；不下载、不替换文件。");
        }

        return 0;
    }

    private static (bool Ok, string Message, ReleaseSignatureCheck? Check) Authenticate(
        CoreContainer core,
        ReleaseVerifyResult result,
        CliOptions options)
    {
        if (!result.Ok || result.Manifest is null)
        {
            return (false, "完整性校验未通过，跳过验签。", null);
        }

        if (options.Fingerprint is not null && options.PublicKeyPath is null)
        {
            return (false, "提供了 --fingerprint，但没有提供 --pubkey；无法定位信任公钥。", null);
        }

        if (options.PublicKeyPath is not null)
        {
            var check = core.ReleaseSigning.VerifyTrusted(
                result.Manifest,
                options.PublicKeyPath,
                options.Fingerprint);
            return (check.Ok, check.Message, check);
        }

        if (options.RequireSignature)
        {
            return (false, "要求有效签名，但没有提供 --pubkey；无法验证。", null);
        }

        return result.Manifest.Signature is null
            ? (true, "清单未签名（仅做完整性校验）。", null)
            : (true, "清单带签名，但未提供 --pubkey，未验签。", null);
    }

    private static object ToReleaseManifestDto(ReleaseManifest manifest)
        => new
        {
            product = manifest.Product,
            version = manifest.Version,
            channel = manifest.Channel,
            generatedAt = manifest.GeneratedAt,
            totalSize = manifest.TotalSize,
            fileCount = manifest.Files.Count,
            files = manifest.Files.Select(f => new { path = f.Path, size = f.Size, sha256 = f.Sha256 }),
            signature = ToReleaseSignatureDto(manifest.Signature),
        };

    private static object ToReleaseVerifyDto(
        ReleaseVerifyResult result,
        bool ok,
        string authMessage,
        ReleaseSignatureCheck? signatureCheck)
        => new
        {
            ok,
            integrityOk = result.Ok,
            message = result.Message,
            authMessage,
            root = result.Root,
            issues = result.Issues,
            signatureCheck = ToSignatureCheckDto(signatureCheck),
            manifest = result.Manifest is null ? null : ToReleaseManifestDto(result.Manifest),
        };

    private static object? ToReleaseSignatureDto(ReleaseSignature? signature)
        => signature is null
            ? null
            : new
            {
                algorithm = signature.Algorithm,
                keyId = signature.KeyId,
                value = signature.Value,
            };

    private static object? ToSignatureCheckDto(ReleaseSignatureCheck? check)
        => check is null
            ? null
            : new
            {
                ok = check.Ok,
                message = check.Message,
                keyId = check.KeyId,
                publicKeyFingerprint = check.PublicKeyFingerprint,
            };

    private static object ToStagedUpdateDto(StagedUpdateInfo update)
        => new
        {
            version = update.Version,
            packageRoot = update.PackageRoot,
            appRoot = update.AppRoot,
            appExists = update.AppExists,
            integrityOk = update.IntegrityOk,
            integrityMessage = update.IntegrityMessage,
            fileCount = update.FileCount,
            totalSize = update.TotalSize,
            stagedAt = update.StagedAt,
            archiveSha256 = update.ArchiveSha256,
            signatureKeyId = update.SignatureKeyId,
            signatureVerified = update.SignatureVerified,
            newerThanCurrent = update.NewerThanCurrent,
            metadataStatus = update.MetadataStatus.ToString(),
            metadataSchemaVersion = update.MetadataSchemaVersion,
            metadataOk = update.MetadataOk,
            metadataMessage = update.MetadataMessage,
            issues = update.Issues,
        };

    private static object ToUpdateStagingDto(UpdateStagingResult result)
        => new
        {
            ok = result.Ok,
            message = result.Message,
            alreadyStaged = result.AlreadyStaged,
            requiresOverwriteConfirmation = result.RequiresOverwriteConfirmation,
            version = result.Version,
            stagingRoot = result.StagingRoot,
            fileCount = result.FileCount,
            totalSize = result.TotalSize,
            issues = result.Issues,
            signatureCheck = ToSignatureCheckDto(result.SignatureCheck),
            manifest = result.Manifest is null ? null : ToReleaseManifestDto(result.Manifest),
        };

    private static object ToReleaseCheckDto(ReleaseCheckResult result)
        => new
        {
            status = result.Status,
            message = result.Message,
            currentVersion = result.CurrentVersion,
            manifestVersion = result.ManifestVersion,
            updateAvailable = result.UpdateAvailable,
        };

    private static int Version(CliOptions options)
    {
        if (options.Json)
        {
            WriteJson(new { name = CoreInfo.Name, version = CoreInfo.Version, runtime = Environment.Version.ToString() });
        }
        else
        {
            Console.WriteLine($"{CoreInfo.Name} {CoreInfo.Version}（CLI）");
            Console.WriteLine($"运行时 .NET {Environment.Version}");
        }

        return 0;
    }

    private static int Status(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        var states = core.Scanner.Scan();
        var profile = core.SystemInfo.GetProfile();
        var resolved = ThemeResolver.Resolve(theme);

        if (options.Json)
        {
            WriteJson(new
            {
                profile,
                theme = new
                {
                    theme.Name,
                    theme.Appearance.Accent,
                    dockProvider = resolved.DockProviderId,
                    dockProviderName = resolved.DockProviderName,
                    dockHeight = theme.Dock.Height,
                    iconSize = theme.Dock.IconSize,
                    menuBar = theme.MenuBar.Enabled,
                },
                components = states.Select(ToComponentDto),
            });
            return 0;
        }

        Console.WriteLine($"MacLike Core · {profile.Caption} build {profile.BuildNumber} · {(profile.IsAdmin ? "管理员" : "普通权限")}");
        Console.WriteLine($"用户 {profile.UserName} @ {profile.MachineName} · {profile.Architecture} · .NET {profile.DotNetVersion}");
        Console.WriteLine();
        Console.WriteLine($"主题：{theme.Name}");
        Console.WriteLine($"  Dock：{resolved.DockProviderName}（{resolved.DockProviderId}） · 高度 {theme.Dock.Height}px · 图标 {theme.Dock.IconSize}px · 放大 {resolved.EffectiveMagnify:0.00}×");
        Console.WriteLine($"  菜单栏：{(theme.MenuBar.Enabled ? $"开 {theme.MenuBar.Height}px" : "关")} · 强调色 {theme.Appearance.Accent} · 模糊 {theme.Appearance.Blur}");
        Console.WriteLine($"  动效：{theme.Motion.Minimize} {theme.Motion.DurationMs}ms {theme.Motion.Easing}");
        Console.WriteLine();

        var installed = states.Count(s => s.Installed);
        var running = states.Count(s => s.Running);
        Console.WriteLine($"组件 {installed}/{states.Count} 已装，{running} 个在运行：");
        foreach (var state in states)
        {
            var flags = string.Join(" ", new[]
            {
                state.Installed ? "已装" : "未装",
                state.Running ? "运行中" : string.Empty,
                state.StartupEnabled ? "自启" : string.Empty,
            }.Where(f => f.Length > 0));

            Console.WriteLine($"  {(state.Installed ? "[x]" : "[ ]")} {Pad(state.Name, 18)} {Pad(state.Group.ToString(), 8)} {flags}");
        }

        Console.WriteLine();
        Console.WriteLine($"数据目录：{core.Paths.DataRoot}");
        return 0;
    }

    private static int Check(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        var states = core.Scanner.Scan();
        var report = core.Check(theme, states);

        if (options.Json)
        {
            WriteJson(report);
            return report.ErrorCount > 0 ? 1 : 0;
        }

        Console.WriteLine($"体检得分：{report.Score}/100 · {report.Grade}");
        Console.WriteLine($"{report.System.Caption} build {report.System.BuildNumber} · 组件 {report.InstalledCount}/{report.ComponentCount} 已装 · {report.RunningCount} 个在运行");
        Console.WriteLine(report.Summary);
        Console.WriteLine();

        if (report.Issues.Count == 0)
        {
            Console.WriteLine("没有发现需要处理的问题。");
            return 0;
        }

        foreach (var issue in report.Issues)
        {
            var color = issue.Severity switch
            {
                Severity.Error => ConsoleColor.Red,
                Severity.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.Gray,
            };

            WriteColored($"[{SeverityText(issue.Severity)}] {issue.Title}", color);
            if (!string.IsNullOrWhiteSpace(issue.Detail))
            {
                Console.WriteLine($"      {issue.Detail}");
            }

            if (!string.IsNullOrWhiteSpace(issue.FixHint))
            {
                Console.WriteLine($"      建议：{issue.FixHint}");
            }
        }

        return report.ErrorCount > 0 ? 1 : 0;
    }

    private static int Conflicts(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        var states = core.Scanner.Scan();
        var context = new ConflictContext
        {
            Theme = theme,
            Components = states,
            System = core.SystemInfo.GetProfile(),
            WindhawkMods = core.Windhawk.GetMods(),
            StartupEntries = core.Startup.List().Select(e => e.Label).ToList(),
        };
        var report = core.Conflicts.Analyze(context);

        if (options.Json)
        {
            WriteJson(report);
            return report.HasErrors ? 1 : 0;
        }

        if (report.Findings.Count == 0)
        {
            Console.WriteLine("没有发现冲突。");
            return 0;
        }

        Console.WriteLine($"发现 {report.Findings.Count} 条冲突");
        foreach (var finding in report.Findings)
        {
            var color = finding.Severity switch
            {
                Severity.Error => ConsoleColor.Red,
                Severity.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.Gray,
            };
            var auto = finding.AutoFixable ? "可自动修" : "需人工";
            WriteColored($"[{SeverityText(finding.Severity)}] {finding.Code} · {auto}", color);
            Console.WriteLine($"      {finding.Title}");
            if (!string.IsNullOrWhiteSpace(finding.Detail))
            {
                Console.WriteLine($"      {finding.Detail}");
            }

            if (!string.IsNullOrWhiteSpace(finding.FixHint))
            {
                Console.WriteLine($"      建议：{finding.FixHint}");
            }
        }

        return report.HasErrors ? 1 : 0;
    }

    private static int Doctor(CoreContainer core, CliOptions options)
    {
        var profile = core.SystemInfo.GetProfile();
        var windhawk = core.Windhawk;
        var mods = windhawk.GetMods();
        var recent = core.Log is FileLogService fileLog ? fileLog.Recent(20) : Array.Empty<string>();

        if (options.Json)
        {
            WriteJson(new
            {
                profile,
                paths = new
                {
                    dataRoot = core.Paths.DataRoot,
                    packageRoot = core.Paths.PackageRoot,
                    theme = core.Paths.ThemeFilePath,
                    logs = core.Paths.LogsDirectory,
                },
                installer = new { available = core.Installer.IsAvailable, script = core.Installer.ScriptPath },
                windhawk = new { installed = windhawk.IsInstalled, dataDirectory = windhawk.DataDirectory, mods },
                catalogCount = core.Catalog.Components.Count,
                recentLogs = recent,
            });
            return 0;
        }

        Console.WriteLine("== 环境 ==");
        Console.WriteLine($"系统：{profile.Caption} {profile.Version} build {profile.BuildNumber}（{(profile.IsWindows11 ? "Win11" : "低于 Win11")}）");
        Console.WriteLine($"权限：{(profile.IsAdmin ? "管理员" : "普通用户（安装组件会触发 UAC）")}");
        Console.WriteLine($"架构：{profile.Architecture}　.NET {profile.DotNetVersion}");
        Console.WriteLine();
        Console.WriteLine("== 路径 ==");
        Console.WriteLine($"数据目录：{core.Paths.DataRoot}");
        Console.WriteLine($"包根目录：{(string.IsNullOrEmpty(core.Paths.PackageRoot) ? "(未找到 manifest.json)" : core.Paths.PackageRoot)}");
        Console.WriteLine($"主题文件：{core.Paths.ThemeFilePath}");
        Console.WriteLine($"日志目录：{core.Paths.LogsDirectory}");
        Console.WriteLine($"快照目录：{core.Paths.SnapshotsDirectory}");
        Console.WriteLine();
        Console.WriteLine("== 安装器 ==");
        Console.WriteLine($"MacLike.ps1：{(core.Installer.IsAvailable ? core.Installer.ScriptPath : "缺失")}");
        Console.WriteLine($"清单组件：{core.Catalog.Components.Count} 个");
        Console.WriteLine();
        Console.WriteLine("== Windhawk ==");
        Console.WriteLine($"已安装：{(windhawk.IsInstalled ? "是" : "否")}");
        Console.WriteLine($"数据目录：{windhawk.DataDirectory}");
        Console.WriteLine($"模组：{(mods.Count == 0 ? "无" : string.Join("、", mods))}");
        Console.WriteLine();
        Console.WriteLine("== 最近日志 ==");
        if (recent.Count == 0)
        {
            Console.WriteLine("（暂无）");
        }
        else
        {
            foreach (var line in recent)
            {
                Console.WriteLine(line);
            }
        }

        return 0;
    }

    private static int SupportBundle(CoreContainer core, CliOptions options)
    {
        try
        {
            var result = core.CreateSupportBundle(options.Out);
            if (options.Json)
            {
                WriteJson(new
                {
                    file = result.FilePath,
                    sizeBytes = result.SizeBytes,
                    entries = result.EntryCount,
                });
            }
            else
            {
                Console.WriteLine($"诊断包已导出：{result.FilePath}");
                Console.WriteLine($"大小：{result.SizeBytes / 1024.0:0.0} KB　条目：{result.EntryCount}");
                Console.WriteLine("包含：summary / system / theme / settings / health / conflicts / components / adapters / snapshots / manifest / 最近日志");
                Console.WriteLine("不含：第三方私有配置、完整快照内容、可执行文件。");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("导出诊断包失败：" + ex.Message);
            return 3;
        }
    }

    private static int Adapters(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        var states = core.Scanner.Scan();

        if (options.Arguments.Count == 0)
        {
            var list = core.ConfigAdapters.PreviewAll(theme, states);
            if (options.Json)
            {
                WriteJson(list.Select(ToAdapterDto));
                return 0;
            }

            Console.WriteLine("组件配置适配器（只写已声明的键；写入前备份，运行中拒绝写入）：");
            Console.WriteLine($"{"id",-8} {"组件",-16} {"状态",-24} {"变化",4}  配置");
            foreach (var preview in list)
            {
                var state = preview.Installed ? preview.StatusText : "未安装";
                Console.WriteLine($"{preview.ComponentId,-8} {Pad(preview.ComponentName, 16)} {Pad(state, 24)} {preview.ChangedCount,4}  {preview.FilePath}");
            }

            Console.WriteLine();
            Console.WriteLine("预览：maclike-cli adapters preview muelle");
            Console.WriteLine("写入：maclike-cli adapters apply muelle --yes");
            return 0;
        }

        var sub = options.Arguments[0].ToLowerInvariant();
        if (sub == "apply-all")
        {
            var previews = core.ConfigAdapters.PreviewAll(theme, states);
            var applicable = previews.Where(p => p.CanApply).ToList();
            var blocked = previews.Where(p => p.Installed && p.State != ComponentConfigState.Ready).ToList();

            if (options.Json)
            {
                WriteJson(new
                {
                    dryRun = !options.Yes,
                    applicable = applicable.Select(ToAdapterDto),
                    blocked = blocked.Select(ToAdapterDto),
                });
            }
            else
            {
                Console.WriteLine($"可同步 {applicable.Count} 个，需先处理 {blocked.Count} 个：");
                foreach (var preview in previews)
                {
                    PrintAdapterPreview(preview);
                }

                if (applicable.Count == 0)
                {
                    Console.WriteLine("没有可写的配置。");
                }
            }

            if (!options.Yes || applicable.Count == 0)
            {
                if (!options.Yes)
                {
                    Console.WriteLine("以上为预览；确认写入请加 --yes。");
                }

                return 0;
            }

            var failures = 0;
            foreach (var preview in applicable)
            {
                var result = core.ConfigAdapters.Apply(preview.ComponentId, theme, states);
                Console.WriteLine($"[{preview.ComponentId}] {result.Message}");
                if (result.Failed)
                {
                    failures++;
                }
            }

            return failures == 0 ? 0 : 3;
        }

        if (sub is "backups" or "restore")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine("缺少组件 id，例如：muelle 或 flow");
                return 2;
            }

            var backupId = options.Arguments[1];
            IReadOnlyList<string> backups;
            try
            {
                backups = core.ConfigAdapters.Backups(backupId);
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }

            if (sub == "backups")
            {
                if (options.Json)
                {
                    WriteJson(new { id = backupId, backups });
                }
                else if (backups.Count == 0)
                {
                    Console.WriteLine($"{backupId} 没有配置备份。");
                }
                else
                {
                    Console.WriteLine($"{backupId} 的配置备份（最新在前）：");
                    foreach (var backup in backups)
                    {
                        Console.WriteLine("  " + backup);
                    }
                }

                return 0;
            }

            var selected = options.Arguments.Count >= 3
                ? options.Arguments[2]
                : backups.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(selected))
            {
                Console.Error.WriteLine($"{backupId} 没有可恢复的配置备份。");
                return 2;
            }

            if (!options.Yes)
            {
                Console.WriteLine($"将恢复：{selected}");
                Console.WriteLine("恢复前会把当前文件另存为 .before-restore-时间戳；加 --yes 执行。");
                return 0;
            }

            var restored = core.ConfigAdapters.Restore(backupId, selected, states);
            if (options.Json)
            {
                WriteJson(restored);
            }
            else
            {
                Console.WriteLine(restored.Message);
            }

            return restored.Applied ? 0 : 3;
        }

        if (sub is not ("preview" or "apply"))
        {
            Console.Error.WriteLine($"未知 adapters 子命令：{sub}");
            Console.Error.WriteLine("用法：adapters [preview|apply|apply-all] [组件id]");
            return 2;
        }

        if (options.Arguments.Count < 2)
        {
            Console.Error.WriteLine("缺少组件 id，例如：muelle 或 flow");
            return 2;
        }

        var id = options.Arguments[1];
        ComponentConfigPreview one;
        try
        {
            one = core.ConfigAdapters.Preview(id, theme, states);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        if (options.Json)
        {
            if (options.Yes && sub == "apply")
            {
                var result = core.ConfigAdapters.Apply(id, theme, states);
                WriteJson(new { preview = ToAdapterDto(one), result });
                return result.Failed ? 3 : 0;
            }

            WriteJson(ToAdapterDto(one));
            return 0;
        }

        PrintAdapterPreview(one);
        if (sub == "preview")
        {
            return 0;
        }

        if (!options.Yes)
        {
            Console.WriteLine("以上为预览；确认备份并写入请加 --yes。");
            return 0;
        }

        var applied = core.ConfigAdapters.Apply(id, theme, states);
        Console.WriteLine(applied.Message);
        return applied.Failed ? 3 : 0;
    }

    private static object ToAdapterDto(ComponentConfigPreview preview)
        => new
        {
            id = preview.ComponentId,
            name = preview.ComponentName,
            path = preview.FilePath,
            installed = preview.Installed,
            running = preview.ComponentRunning,
            state = preview.State.ToString(),
            status = preview.StatusText,
            canApply = preview.CanApply,
            changedCount = preview.ChangedCount,
            changes = preview.Changes.Select(c => new
            {
                key = c.Key,
                label = c.Label,
                current = c.CurrentValue,
                proposed = c.ProposedValue,
                changed = c.Changed,
                note = c.Note,
            }),
        };

    private static void PrintAdapterPreview(ComponentConfigPreview preview)
    {
        Console.WriteLine($"{preview.ComponentName}（{preview.ComponentId}）");
        Console.WriteLine($"  配置：{preview.FilePath}");
        Console.WriteLine($"  状态：{preview.StatusText}　可写：{(preview.Writable ? "是" : "否")}　变化：{preview.ChangedCount} 项");
        foreach (var change in preview.Changes.Where(c => c.Changed))
        {
            Console.WriteLine($"    · {change.Label}（{change.Key}）：{change.CurrentValue} → {change.ProposedValue}");
        }

        if (preview.Changes.Count == 0)
        {
            Console.WriteLine("    （没有可读取的字段）");
        }
    }

    private static int Profiles(CoreContainer core, CliOptions options)
    {
        var sub = options.Arguments.Count == 0
            ? "list"
            : options.Arguments[0].ToLowerInvariant();

        if (sub == "list")
        {
            var profiles = core.ThemeProfiles.List();
            if (options.Json)
            {
                WriteJson(profiles.Select(ToProfileDto));
                return 0;
            }

            Console.WriteLine("主题档案（保存在 " + core.Paths.ProfilesDirectory + "）：");
            if (profiles.Count == 0)
            {
                Console.WriteLine("  还没有档案。先用 profiles save <名称> --yes 保存当前主题。");
                return 0;
            }

            foreach (var profile in profiles)
            {
                var mark = profile.Valid ? "[x]" : "[!]";
                Console.WriteLine($"  {mark} {Pad(profile.Name, 20)} {profile.Id,-24} {profile.Summary}");
            }

            Console.WriteLine();
            Console.WriteLine("应用：maclike-cli profiles use <名称> --yes");
            return 0;
        }

        if (sub is "save" or "use" or "delete")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine($"{sub} 缺少档案名称。用法：profiles {sub} <名称>");
                return 2;
            }

            var name = options.Arguments[1];
            if (sub == "save")
            {
                return SaveProfile(core, options, name);
            }

            if (sub == "use")
            {
                return UseProfile(core, options, name);
            }

            return DeleteProfile(core, options, name);
        }

        Console.Error.WriteLine($"未知 profiles 子命令：{sub}");
        Console.Error.WriteLine("用法：profiles [list|save|use|delete] <名称>");
        return 2;
    }

    private static int SaveProfile(CoreContainer core, CliOptions options, string name)
    {
        var theme = core.ThemeStore.Load();
        var preview = theme.Clone();
        preview.Name = name;
        var validation = ThemeValidator.Validate(preview);

        if (options.Json)
        {
            if (!options.Yes)
            {
                WriteJson(new
                {
                    name,
                    path = core.ThemeProfiles.GetPathForName(name),
                    saved = false,
                    validation,
                });
                return validation.ErrorCount > 0 ? 1 : 0;
            }

            var jsonSave = core.ThemeProfiles.Save(name, theme, overwrite: true);
            WriteJson(new
            {
                name,
                path = jsonSave.FilePath,
                saved = jsonSave.Saved,
                message = jsonSave.Message,
                profile = jsonSave.Profile is null ? null : ToProfileDto(jsonSave.Profile),
                validation,
            });
            return jsonSave.Saved ? 0 : 3;
        }

        Console.WriteLine($"档案名称：{name}");
        Console.WriteLine($"保存目录：{core.ThemeProfiles.ProfileDirectory}");
        Console.WriteLine($"校验：{(validation.IsValid ? "通过" : "未通过")}（{validation.ErrorCount} 个错误、{validation.WarningCount} 个警告）");
        PrintValidationIssues(validation);

        if (!validation.IsValid)
        {
            Console.WriteLine("未保存：先修正主题错误。");
            return 1;
        }

        var existing = core.ThemeProfiles.List()
            .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            Console.WriteLine($"同名档案已存在：{existing.FilePath}");
            if (!options.Yes)
            {
                Console.WriteLine("加 --yes 会覆盖这份档案；当前 theme.json 不受影响。");
            }
        }
        else if (!options.Yes)
        {
            Console.WriteLine("以上为保存预览；未写入档案。确认保存请加 --yes。");
        }

        if (!options.Yes)
        {
            return 0;
        }

        var result = core.ThemeProfiles.Save(name, theme, overwrite: true);
        Console.WriteLine(result.Message);
        return result.Saved ? 0 : 3;
    }

    private static int UseProfile(CoreContainer core, CliOptions options, string name)
    {
        var inspected = core.ThemeProfiles.Inspect(name);
        if (options.Json)
        {
            if (options.Yes && inspected.Validation.IsValid && inspected.Theme is not null)
            {
                var jsonUse = core.ThemeProfiles.Apply(inspected);
                WriteJson(new
                {
                    requested = inspected.Requested,
                    path = inspected.FilePath,
                    profile = inspected.Profile is null ? null : ToProfileDto(inspected.Profile),
                    validation = inspected.Validation,
                    applied = jsonUse.Applied,
                    backupPath = jsonUse.BackupPath,
                    message = jsonUse.Message,
                });
                return jsonUse.Applied ? 0 : 3;
            }

            WriteJson(new
            {
                requested = inspected.Requested,
                path = inspected.FilePath,
                profile = inspected.Profile is null ? null : ToProfileDto(inspected.Profile),
                validation = inspected.Validation,
                applied = false,
            });
            return inspected.Validation.ErrorCount > 0 ? 1 : 0;
        }

        Console.WriteLine($"档案：{inspected.Profile?.Name ?? inspected.Requested}（{inspected.FilePath}）");
        Console.WriteLine($"校验：{(inspected.Validation.IsValid ? "通过" : "未通过")}（{inspected.Validation.ErrorCount} 个错误、{inspected.Validation.WarningCount} 个警告）");
        PrintValidationIssues(inspected.Validation);

        if (!inspected.Validation.IsValid || inspected.Theme is null)
        {
            Console.WriteLine("未应用：档案未通过校验。");
            return 1;
        }

        Console.WriteLine($"主题：{inspected.Theme.Name} · Dock {inspected.Theme.Targets.DockProvider} · {inspected.Theme.Dock.Height}px");
        if (!options.Yes)
        {
            Console.WriteLine();
            Console.WriteLine("以上为应用预览；未改动 theme.json。确认写入请加 --yes；当前主题会自动备份为 .bak-时间戳。");
            return 0;
        }

        var applied = core.ThemeProfiles.Apply(inspected);
        if (!applied.Applied)
        {
            Console.Error.WriteLine(applied.Message);
            return 3;
        }

        Console.WriteLine(applied.Message);
        return 0;
    }

    private static int DeleteProfile(CoreContainer core, CliOptions options, string name)
    {
        var existing = core.ThemeProfiles.List()
            .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.Id, name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            Console.Error.WriteLine($"找不到主题档案：{name}");
            return 2;
        }

        if (options.Json)
        {
            if (!options.Yes)
            {
                WriteJson(new { id = existing.Id, name = existing.Name, path = existing.FilePath, deleted = false });
                return 0;
            }

            var deleted = core.ThemeProfiles.Delete(existing.Id);
            WriteJson(new { id = existing.Id, name = existing.Name, path = existing.FilePath, deleted });
            return deleted ? 0 : 3;
        }

        Console.WriteLine($"将删除：{existing.Name}（{existing.FilePath}）");
        if (!options.Yes)
        {
            Console.WriteLine("以上为删除预览；确认删除请加 --yes。");
            return 0;
        }

        var ok = core.ThemeProfiles.Delete(existing.Id);
        Console.WriteLine(ok ? "档案已删除。" : "删除失败，请查看日志。");
        return ok ? 0 : 3;
    }

    private static object ToProfileDto(ThemeProfileInfo profile)
        => new
        {
            id = profile.Id,
            name = profile.Name,
            path = profile.FilePath,
            valid = profile.Valid,
            summary = profile.Summary,
        };

    private static void PrintValidationIssues(ValidationResult validation)
    {
        foreach (var issue in validation.Issues)
        {
            var color = issue.Severity switch
            {
                Severity.Error => ConsoleColor.Red,
                Severity.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.Gray,
            };
            WriteColored($"[{SeverityText(issue.Severity)}] {issue.Path}：{issue.Message}", color);
        }
    }

    private static int Icons(CoreContainer core, CliOptions options)
    {
        var sub = options.Arguments.Count == 0
            ? "list"
            : options.Arguments[0].ToLowerInvariant();

        if (sub == "list")
        {
            var packs = core.Icons.List();
            if (options.Json)
            {
                WriteJson(packs.Select(ToIconPackDto));
                return 0;
            }

            Console.WriteLine("图标包（保存在 " + core.Paths.IconsDirectory + "）：");
            if (packs.Count == 0)
            {
                Console.WriteLine("  还没有图标包。用 icons build <文件.icns|png> 生成。");
                return 0;
            }

            foreach (var pack in packs)
            {
                Console.WriteLine($"  {pack.Id,-20} {pack.Directory}");
                Console.WriteLine($"    {string.Join("/", pack.Sizes.Select(s => s + "px"))} · {pack.FileCount} 个文件 · {pack.CreatedAt:yyyy-MM-dd HH:mm}");
            }

            return 0;
        }

        if (sub == "apply")
        {
            if (options.Arguments.Count < 3)
            {
                Console.Error.WriteLine("icons apply 缺少目标或图标包。用法：icons apply liquidock <图标包>");
                return 2;
            }

            var target = options.Arguments[1].ToLowerInvariant();
            if (target != "liquidock")
            {
                Console.Error.WriteLine($"暂不支持该 Dock：{target}。当前只接入有公开 items.txt 契约的 LiquiDock。");
                return 2;
            }

            var requested = options.Arguments[2].Trim();
            var match = core.Icons.List().FirstOrDefault(pack =>
                string.Equals(pack.Id, requested, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pack.Name, requested, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                Console.Error.WriteLine($"找不到图标包：{requested}。先运行 icons list 查看可用 id。");
                return 2;
            }

            var iconPack = new DockIconPack(match.Id, match.Name, match.PrimaryPngPath);
            var preview = core.DockIcons.Preview(iconPack);
            if (options.Json)
            {
                if (!preview.CanApply)
                {
                    WriteJson(DockIconPreviewJson(preview));
                    return 3;
                }

                if (!options.Yes)
                {
                    WriteJson(DockIconPreviewJson(preview));
                    return 0;
                }

                var jsonApplied = core.DockIcons.Apply(iconPack);
                WriteJson(DockIconApplyJson(preview, jsonApplied));
                return jsonApplied.Applied ? 0 : 3;
            }

            Console.WriteLine($"LiquiDock items：{preview.ItemsPath}");
            Console.WriteLine($"图标包：{match.Id}（{match.PrimaryPngPath}）");
            Console.WriteLine(preview.StatusText);
            foreach (var item in preview.Matches)
            {
                Console.WriteLine($"  · {item.Label}  [{item.MatchReason}]  {item.Path}");
                Console.WriteLine($"    icon：{(item.CurrentIcon.Length == 0 ? "(未设置)" : item.CurrentIcon)}");
            }

            if (!preview.CanApply)
            {
                return 3;
            }

            if (!options.Yes)
            {
                Console.WriteLine();
                Console.WriteLine("以上为预览，未改动 items.txt。确认写入请加 --yes；写前会备份当前文件。");
                return 0;
            }

            var applied = core.DockIcons.Apply(iconPack);
            if (!applied.Applied)
            {
                Console.Error.WriteLine(applied.Message);
                return 3;
            }

            Console.WriteLine();
            Console.WriteLine(applied.Message);
            Console.WriteLine("备份：" + (applied.BackupPath ?? "(无)"));
            return 0;
        }

        if (sub == "build")
        {
            if (options.Arguments.Count < 2)
            {
                Console.Error.WriteLine("icons build 缺少输入文件。用法：icons build <文件.icns|png>");
                return 2;
            }

            var result = core.Icons.Build(options.Arguments[1]);
            if (options.Json)
            {
                WriteJson(new
                {
                    built = result.Built,
                    message = result.Message,
                    pack = result.Pack is null ? null : ToIconPackDto(result.Pack),
                });
                return result.Built ? 0 : 3;
            }

            if (!result.Built)
            {
                Console.Error.WriteLine(result.Message);
                return 3;
            }

            var pack = result.Pack!;
            Console.WriteLine(result.Message);
            Console.WriteLine("目录：" + pack.Directory);
            Console.WriteLine("PNG：" + string.Join("、", pack.Sizes.Select(s => $"{s}px")));
            Console.WriteLine("ICO：" + pack.IcoPath);
            return 0;
        }

        Console.Error.WriteLine($"未知 icons 子命令：{sub}");
        Console.Error.WriteLine("用法：icons [list|build|apply] <文件|图标包>");
        return 2;
    }

    private static object DockIconPreviewJson(DockIconPreview preview)
        => new
        {
            itemsPath = preview.ItemsPath,
            fileExists = preview.FileExists,
            status = preview.StatusText,
            canApply = preview.CanApply,
            matches = preview.Matches.Select(m => new
            {
                label = m.Label,
                path = m.Path,
                currentIcon = m.CurrentIcon,
                reason = m.MatchReason,
                line = m.LineNumber,
            }),
        };

    private static object DockIconApplyJson(DockIconPreview preview, DockIconApplyResult result)
        => new
        {
            applied = result.Applied,
            message = result.Message,
            itemsPath = result.ItemsPath,
            backupPath = result.BackupPath,
            changedCount = result.ChangedCount,
            matches = preview.Matches.Select(m => new { label = m.Label, path = m.Path }),
        };

    private static object ToIconPackDto(IconPackInfo pack)
        => new
        {
            id = pack.Id,
            name = pack.Name,
            directory = pack.Directory,
            sourcePath = pack.SourcePath,
            sourceType = pack.SourceType,
            createdAt = pack.CreatedAt,
            sizes = pack.Sizes,
            primaryPng = pack.PrimaryPngPath,
            ico = pack.IcoPath,
            fileCount = pack.FileCount,
        };

    private static int Components(CoreContainer core, CliOptions options)
    {
        var states = core.Scanner.Scan();

        if (options.Json)
        {
            WriteJson(states.Select(ToComponentDto));
            return 0;
        }

        Console.WriteLine($"{"id",-12} {"名称",-20} {"组",-6} {"大小",6}  {"状态",-16} 许可证");
        foreach (var state in states)
        {
            var d = state.Descriptor;
            Console.WriteLine($"{d.Id,-12} {Pad(d.Name, 20)} {d.Group.ToString(),-6} {d.SizeMb,5:0.0}M  {Pad(StatusText(state), 16)} {d.License}");
        }

        Console.WriteLine();
        Console.WriteLine("安装：maclike-cli install <id>");
        return 0;
    }

    private static int Theme(CoreContainer core, CliOptions options)
    {
        if (options.Arguments.Count == 0)
        {
            return PrintCurrentTheme(core, options);
        }

        var sub = options.Arguments[0].ToLowerInvariant();
        if (sub is not ("import" or "validate"))
        {
            Console.Error.WriteLine($"未知 theme 子命令：{sub}");
            Console.Error.WriteLine("用法：maclike-cli theme [validate|import] <文件>");
            return 2;
        }

        if (options.Arguments.Count < 2)
        {
            Console.Error.WriteLine("缺少 theme.json 路径。");
            return 2;
        }

        return ImportTheme(core, options, sub == "import");
    }

    private static int PrintCurrentTheme(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        if (options.Json)
        {
            WriteJson(theme);
            return 0;
        }

        Console.WriteLine($"主题文件：{core.Paths.ThemeFilePath}");
        Console.WriteLine($"名称：{theme.Name}　schema {theme.SchemaVersion}");
        Console.WriteLine($"外观：{theme.Appearance.Accent} / 圆角 {theme.Appearance.CornerRadius} / 字体 {theme.Appearance.Font} / {theme.Appearance.Blur}");
        Console.WriteLine($"Dock：{theme.Targets.DockProvider} / {theme.Dock.Position} / {theme.Dock.Height}px / 图标 {theme.Dock.IconSize}px / 放大 {theme.Dock.Magnify:0.00}");
        Console.WriteLine($"菜单栏：{(theme.MenuBar.Enabled ? "开" : "关")} / {theme.MenuBar.Height}px / 时钟 {(theme.MenuBar.ShowClock ? "是" : "否")}");
        Console.WriteLine($"动效：{theme.Motion.Minimize} / {theme.Motion.DurationMs}ms / {theme.Motion.Easing}");
        Console.WriteLine($"目标：AltSnap {(theme.Targets.UseAltSnap ? "开" : "关")} / QuickLook {(theme.Targets.UseQuickLook ? "开" : "关")} / Windhawk 菜单栏 {(theme.Targets.UseWindhawkMenuBar ? "开" : "关")}");
        return 0;
    }

    private static int ImportTheme(CoreContainer core, CliOptions options, bool import)
    {
        var path = options.Arguments[1];
        var inspected = core.ThemeImport.Inspect(path);

        if (options.Json)
        {
            WriteJson(new
            {
                source = inspected.SourcePath,
                imported = inspected.Imported,
                backupPath = inspected.BackupPath,
                message = inspected.Message,
                validation = inspected.Validation,
                theme = inspected.Theme,
            });
            return inspected.Validation.ErrorCount > 0 ? 1 : 0;
        }

        Console.WriteLine($"主题文件：{inspected.SourcePath}");
        Console.WriteLine($"校验：{(inspected.Validation.IsValid ? "通过" : "未通过")}（{inspected.Validation.ErrorCount} 个错误、{inspected.Validation.WarningCount} 个警告）");
        foreach (var issue in inspected.Validation.Issues)
        {
            var color = issue.Severity switch
            {
                Severity.Error => ConsoleColor.Red,
                Severity.Warning => ConsoleColor.Yellow,
                _ => ConsoleColor.Gray,
            };
            WriteColored($"[{SeverityText(issue.Severity)}] {issue.Path}：{issue.Message}", color);
        }

        if (!inspected.Validation.IsValid)
        {
            Console.WriteLine("未写入：先修正上面的错误。");
            return 1;
        }

        if (!import)
        {
            Console.WriteLine("校验通过；未写入 theme.json。");
            return 0;
        }

        if (!options.Yes)
        {
            Console.WriteLine();
            Console.WriteLine("以上为导入预览，未改动 theme.json。确认写入请加 --yes；当前主题会自动备份为 .bak-时间戳。");
            return 0;
        }

        var applied = core.ThemeImport.Apply(inspected);
        if (!applied.Imported)
        {
            Console.Error.WriteLine("导入失败：" + applied.Message);
            return 3;
        }

        Console.WriteLine($"已导入主题：{applied.Theme?.Name}");
        Console.WriteLine($"备份：{applied.BackupPath ?? "当前没有旧主题文件"}");
        Console.WriteLine("下一步：maclike-cli check");
        return 0;
    }

    private static int ExportTheme(CoreContainer core, CliOptions options)
    {
        var theme = core.ThemeStore.Load();
        var resolved = ThemeResolver.Resolve(theme);
        var states = core.Scanner.Scan();

        ThemePackIconPack? iconPack = null;
        if (!string.IsNullOrWhiteSpace(options.IconPack))
        {
            var requested = options.IconPack.Trim();
            var match = core.Icons.List().FirstOrDefault(pack =>
                string.Equals(pack.Id, requested, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pack.Name, requested, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                Console.Error.WriteLine($"找不到图标包：{requested}。先运行 icons list 查看可用 id。");
                return 2;
            }

            iconPack = new ThemePackIconPack(match.Id, match.Directory, match.Sizes);
        }

        if (options.Zip)
        {
            var archive = core.Exporter.ExportZip(resolved, states, options.Out, iconPack);
            if (options.Json)
            {
                WriteJson(new
                {
                    file = archive.FilePath,
                    sizeBytes = archive.SizeBytes,
                    entries = archive.EntryCount,
                    iconPackId = archive.IconPackId,
                    iconPackFileCount = archive.IconPackFileCount,
                });
            }
            else
            {
                Console.WriteLine($"主题包 zip 已导出：{archive.FilePath}");
                Console.WriteLine($"大小：{archive.SizeBytes / 1024.0:0.0} KB　条目：{archive.EntryCount}");
                if (archive.IconPackId is not null)
                {
                    Console.WriteLine($"图标包：{archive.IconPackId}（{archive.IconPackFileCount} 个文件）");
                }
            }

            return 0;
        }

        var result = core.Exporter.Export(resolved, states, options.Out, iconPack);

        if (options.Json)
        {
            WriteJson(new
            {
                directory = result.Directory,
                files = result.Files,
                iconPackId = result.IconPackId,
                iconPackFileCount = result.IconPackFileCount,
                iconPackFiles = result.IconPackFiles,
                totalFileCount = result.TotalFileCount,
            });
            return 0;
        }

        Console.WriteLine($"主题包已导出：{result.Directory}");
        foreach (var file in result.Files)
        {
            Console.WriteLine("  " + Path.GetFileName(file));
        }

        if (result.IconPackId is not null)
        {
            Console.WriteLine($"  图标包：{result.IconPackId}（{result.IconPackFileCount} 个文件，位于 icons/{result.IconPackId}/）");
        }

        return 0;
    }

    private static int Pack(CoreContainer core, CliOptions options)
    {
        if (options.Arguments.Count < 1)
        {
            Console.Error.WriteLine("用法：maclike-cli pack inspect <目录|.zip> 或 pack import <目录|.zip> [--yes]");
            return 2;
        }

        var action = options.Arguments[0].ToLowerInvariant();
        if (action is not ("inspect" or "import"))
        {
            Console.Error.WriteLine("未知 pack 子命令：" + action);
            return 2;
        }

        if (options.Arguments.Count < 2)
        {
            Console.Error.WriteLine("缺少主题包路径（目录或 .zip）。");
            return 2;
        }

        var inspected = core.ThemePackImport.Inspect(options.Arguments[1]);
        try
        {
            if (options.Json && !(action == "import" && options.Yes))
            {
                WriteJson(PackJson(inspected, applied: null));
                return inspected.Validation.IsValid ? 0 : 1;
            }

            Console.WriteLine($"主题包：{inspected.SourcePackPath}" + (inspected.IsArchive ? "（zip）" : string.Empty));
            Console.WriteLine($"主题：{inspected.ThemeImport.Theme?.Name ?? "（无法解析）"}　{inspected.ThemePath}");
            Console.WriteLine($"校验：{(inspected.Validation.IsValid ? "通过" : "未通过")}（{inspected.Validation.ErrorCount} 个错误、{inspected.Validation.WarningCount} 个警告）");
            PrintValidationIssues(inspected.Validation);

            if (inspected.SourceIconPackId is not null)
            {
                Console.WriteLine($"图标包：{inspected.SourceIconPackId}（{inspected.IconPackFileCount} 个文件）→ icons/{inspected.IconPackId}");
            }
            else
            {
                Console.WriteLine("图标包：无");
            }

            if (!inspected.Validation.IsValid)
            {
                return 1;
            }

            if (action == "inspect" || !options.Yes)
            {
                Console.WriteLine();
                Console.WriteLine("以上为预览，未改动主题或图标目录。确认导入请运行：pack import <目录|.zip> --yes");
                return 0;
            }

            var applied = core.ThemePackImport.Apply(inspected);
            if (options.Json)
            {
                WriteJson(PackJson(inspected, applied));
            }
            else
            {
                Console.WriteLine();
                Console.WriteLine(applied.Message);
                Console.WriteLine($"主题备份：{applied.ThemeImport.BackupPath ?? "当前没有旧主题文件"}");
                if (applied.IconPackId is not null && applied.Imported)
                {
                    Console.WriteLine($"图标目录：{applied.IconPackDirectory}");
                }
            }

            if (!applied.ThemeImported)
            {
                return 3;
            }

            return applied.Imported ? 0 : 3;
        }
        finally
        {
            core.ThemePackImport.Cleanup(inspected);
        }
    }

    private static object PackJson(ThemePackImportResult inspected, ThemePackImportResult? applied)
    {
        var current = applied ?? inspected;
        return new
        {
            sourcePath = inspected.SourcePackPath,
            directory = inspected.SourcePackPath,
            archive = inspected.IsArchive,
            themeName = inspected.ThemeImport.Theme?.Name,
            valid = inspected.Validation.IsValid,
            errorCount = inspected.Validation.ErrorCount,
            warningCount = inspected.Validation.WarningCount,
            iconPackId = inspected.SourceIconPackId,
            iconPackTargetId = inspected.IconPackId,
            iconPackFileCount = current.IconPackFileCount,
            themeImported = current.ThemeImported,
            imported = current.Imported,
            backupPath = current.ThemeImport.BackupPath,
            message = current.Message,
        };
    }

    private static int Apply(CoreContainer core, CliOptions options)    {
        var theme = core.ThemeStore.Load();
        var validation = ThemeValidator.Validate(theme);
        if (!validation.IsValid)
        {
            Console.Error.WriteLine("主题校验未通过，先修正再应用：");
            foreach (var issue in validation.Issues.Where(i => i.Severity == Severity.Error))
            {
                Console.Error.WriteLine($"  {issue.Path}: {issue.Message}");
            }

            return 2;
        }

        var states = core.Scanner.Scan();
        var resolved = ThemeResolver.Resolve(theme);
        var plan = core.Apply.BuildPlan(resolved, states, options.Out);

        if (options.Json && !options.Yes)
        {
            WriteJson(new { dryRun = true, actions = plan.Actions });
            return 0;
        }

        Console.WriteLine($"生效计划（Dock={resolved.DockProviderName}）：");
        if (plan.Actions.Count == 0)
        {
            Console.WriteLine("  没有可执行的步骤。");
        }

        foreach (var action in plan.Actions)
        {
            Console.WriteLine($"  - {action.Description}");
        }

        if (!options.Yes)
        {
            Console.WriteLine();
            Console.WriteLine("以上为演练，未改动系统。确认执行请加 --yes；只看计划可用 --dry-run。");
            return 0;
        }

        var snapshot = core.Snapshots.Capture("before-apply", theme, states);
        Console.WriteLine();
        Console.WriteLine($"已创建快照：{snapshot.FileName}");

        var result = core.Apply.Execute(plan, states, dryRun: options.DryRun);
        foreach (var outcome in result.Outcomes)
        {
            var prefix = outcome.Skipped ? "跳过" : outcome.Success ? "完成" : "失败";
            Console.WriteLine($"[{prefix}] {outcome.Action.Description} → {outcome.Message}");
        }

        Console.WriteLine(result.Summary);
        return result.Success ? 0 : 3;
    }

    private static int Restore(CoreContainer core, CliOptions options)
    {
        SnapshotDocument? snapshot;
        if (!string.IsNullOrWhiteSpace(options.SnapshotFile))
        {
            snapshot = core.SnapshotStore.Load(options.SnapshotFile!);
        }
        else if (options.Latest)
        {
            snapshot = core.SnapshotStore.List(1).FirstOrDefault();
        }
        else
        {
            var all = core.SnapshotStore.List(10);
            Console.WriteLine("可用快照：");
            foreach (var item in all)
            {
                Console.WriteLine($"  {item.FileName}  {item.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {item.Name}");
            }

            if (all.Count == 0)
            {
                Console.WriteLine("  （没有快照）");
            }

            Console.WriteLine();
            Console.WriteLine("用法：restore --latest 或 restore --snapshot <文件名>");
            return 2;
        }

        if (snapshot is null)
        {
            Console.Error.WriteLine("找不到指定快照。");
            return 2;
        }

        if (!options.Yes)
        {
            Console.WriteLine($"将回滚到：{snapshot.FileName}（{snapshot.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}）");
            Console.WriteLine("加 --yes 执行。");
            return 0;
        }

        var states = core.Scanner.Scan();
        var result = core.Snapshots.Restore(snapshot, states);

        if (options.Json)
        {
            WriteJson(result);
            return 0;
        }

        foreach (var message in result.Messages)
        {
            Console.WriteLine(message);
        }

        return 0;
    }

    private static int Install(CoreContainer core, CliOptions options)
    {
        if (options.Arguments.Count == 0)
        {
            Console.Error.WriteLine("用法：install <组件id>（用 components 查看 id）");
            return 2;
        }

        var id = options.Arguments[0];
        var descriptor = core.Catalog.Find(id);
        if (descriptor is null)
        {
            Console.Error.WriteLine($"未知组件：{id}");
            return 2;
        }

        if (string.IsNullOrWhiteSpace(descriptor.InstallAction))
        {
            Console.Error.WriteLine($"{descriptor.Name} 没有安装动作，请手动安装。");
            return 2;
        }

        var launched = core.Installer.Launch(descriptor.InstallAction);
        if (!launched)
        {
            Console.Error.WriteLine("安装器调起失败，检查 MacLike.ps1 是否存在。");
            return 3;
        }

        Console.WriteLine($"已调起安装：{descriptor.Name}（{descriptor.InstallAction}）");
        return 0;
    }

    private static object ToComponentDto(ComponentState state)
    {
        var d = state.Descriptor;
        return new
        {
            d.Id,
            d.Name,
            group = d.Group.ToString(),
            d.Kind,
            installed = state.Installed,
            running = state.Running,
            startup = state.StartupEnabled,
            path = state.ResolvedPath,
            sizeMb = d.SizeMb,
            license = d.License,
            repo = d.Repo,
            note = state.Note,
        };
    }

    private static string StatusText(ComponentState state)
    {
        var parts = new List<string>();
        if (state.Installed)
        {
            parts.Add("已装");
        }

        if (state.Running)
        {
            parts.Add("运行");
        }

        if (state.StartupEnabled)
        {
            parts.Add("自启");
        }

        return parts.Count == 0 ? "未装" : string.Join("/", parts);
    }

    private static string SeverityText(Severity severity) => severity switch
    {
        Severity.Error => "错误",
        Severity.Warning => "警告",
        _ => "提示",
    };

    private static string Pad(string value, int width)
    {
        var current = DisplayWidth(value);
        if (current >= width)
        {
            return value;
        }

        return value + new string(' ', width - current);
    }

    private static int DisplayWidth(string value)
    {
        var width = 0;
        foreach (var ch in value)
        {
            width += ch > '\u007F' ? 2 : 1;
        }

        return width;
    }

    private static void WriteColored(string text, ConsoleColor color)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }

    private static void WriteJson(object payload)
        => Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
}
