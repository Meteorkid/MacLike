using System;
using System.IO;

namespace MacLike.Core.Application.Paths;

/// <summary>
/// 应用的所有落地路径集中在这里，避免各服务自己拼 %LOCALAPPDATA%。
/// 用户数据默认放在 %LOCALAPPDATA%\MacLike；显式数据根可切到便携目录，卸载默认仍只需删一个目录。
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string dataRoot, string? packageRoot = null)
    {
        if (string.IsNullOrWhiteSpace(dataRoot))
        {
            throw new ArgumentException("dataRoot 不能为空", nameof(dataRoot));
        }

        DataRoot = dataRoot;
        PackageRoot = packageRoot ?? string.Empty;
        ThemeFilePath = Path.Combine(dataRoot, "theme.json");
        SettingsFilePath = Path.Combine(dataRoot, "settings.json");
        LicenseFilePath = Path.Combine(dataRoot, "license.json");
        LogsDirectory = Path.Combine(dataRoot, "logs");
        SnapshotsDirectory = Path.Combine(dataRoot, "snapshots");
        ExportsDirectory = Path.Combine(dataRoot, "exports");
    }

    public string DataRoot { get; }

    public string? PackageRoot { get; }

    public string ThemeFilePath { get; }

    public string SettingsFilePath { get; }

    /// <summary>官方构建授权状态（试用/激活租约）；不存激活码明文。</summary>
    public string LicenseFilePath { get; }

    public string LogsDirectory { get; }

    public string SnapshotsDirectory { get; }

    public string ExportsDirectory { get; }

    /// <summary>主题档案目录：保存多套 theme.json，供工作/娱乐/演示快速切换。</summary>
    public string ProfilesDirectory => Path.Combine(DataRoot, "profiles");

    /// <summary>图标包目录：从 .icns / PNG 生成的 PNG + ICO 资源。</summary>
    public string IconsDirectory => Path.Combine(DataRoot, "icons");

    /// <summary>组件私有配置的写入前备份，按组件 id 分目录。</summary>
    public string ComponentConfigBackupsDirectory => Path.Combine(DataRoot, "backups", "components");

    /// <summary>已校验但尚未应用的更新包暂存目录，按版本号分目录。</summary>
    public string UpdatesDirectory => Path.Combine(DataRoot, "updates");

    public static AppPaths CreateDefault(string? packageRoot = null)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new AppPaths(Path.Combine(localAppData, "MacLike"), packageRoot);
    }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(SnapshotsDirectory);
        Directory.CreateDirectory(ExportsDirectory);
        Directory.CreateDirectory(ComponentConfigBackupsDirectory);
        Directory.CreateDirectory(ProfilesDirectory);
        Directory.CreateDirectory(IconsDirectory);
        Directory.CreateDirectory(UpdatesDirectory);
    }
}
