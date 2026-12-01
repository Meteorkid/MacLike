using System;
using System.Diagnostics;
using System.IO;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Installer;

/// <summary>
/// 安装桥：Core 不算下载、不签名校验，直接复用已经验证过的 MacLike.ps1，
/// 保证"一个安装入口、两套前端"不会各装各的。
/// </summary>
public sealed class InstallerLauncher : IInstallerLauncher
{
    private readonly ILogService _log;

    public InstallerLauncher(string? packageRoot, ILogService log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
        var root = string.IsNullOrWhiteSpace(packageRoot)
            ? Composition.PackageLocator.Find()
            : packageRoot;

        ScriptPath = root is null ? string.Empty : Path.Combine(root, "MacLike.ps1");
        PackageRoot = root ?? string.Empty;
    }

    public string PackageRoot { get; }

    public string ScriptPath { get; }

    public bool IsAvailable => !string.IsNullOrWhiteSpace(ScriptPath) && File.Exists(ScriptPath);

    public bool Launch(string action)
    {
        if (!IsAvailable)
        {
            _log.Warn("找不到 MacLike.ps1，无法启动安装器。");
            return false;
        }

        try
        {
            var host = ResolveHost();
            var arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{ScriptPath}\" {action}".TrimEnd();
            var info = new ProcessStartInfo
            {
                FileName = host,
                Arguments = arguments,
                WorkingDirectory = PackageRoot,
                UseShellExecute = true,
            };

            Process.Start(info);
            _log.Info($"已调起安装器：{action}");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error($"调起安装器失败：{action}", ex);
            return false;
        }
    }

    private static string ResolveHost()
    {
        var pwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
        if (File.Exists(pwsh))
        {
            return pwsh;
        }

        var system32 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
        return File.Exists(system32) ? system32 : "powershell.exe";
    }
}
