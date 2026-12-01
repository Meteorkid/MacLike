using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Processes;

public sealed class ProcessService : IProcessService
{
    private static readonly char[] Separators = { '|', ',', ';' };

    public bool IsRunning(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        foreach (var raw in processName.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileNameWithoutExtension(raw.Trim());
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            try
            {
                if (Process.GetProcessesByName(name).Length > 0)
                {
                    return true;
                }
            }
            catch
            {
                // 权限不足时跳过，继续看下一个。
            }
        }

        return false;
    }

    public bool Start(string executablePath, string? arguments = null, string? workingDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return false;
        }

        try
        {
            var info = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments ?? string.Empty,
                WorkingDirectory = workingDirectory ?? Path.GetDirectoryName(executablePath) ?? string.Empty,
                UseShellExecute = true,
            };
            Process.Start(info);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public int Stop(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return 0;
        }

        var killed = 0;
        foreach (var raw in processName.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileNameWithoutExtension(raw.Trim());
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            foreach (var process in Process.GetProcessesByName(name))
            {
                try
                {
                    using (process)
                    {
                        process.Kill(entireProcessTree: true);
                        killed++;
                    }
                }
                catch
                {
                    try
                    {
                        process.Kill();
                        killed++;
                    }
                    catch
                    {
                        // 进程可能已经退出，或没有权限。
                    }
                }
            }
        }

        return killed;
    }
}
