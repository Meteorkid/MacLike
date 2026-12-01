using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MacLike.Core.Application.Abstractions;

namespace MacLike.Core.Infrastructure.Logging;

/// <summary>按天滚动的文件日志。写失败绝不影响主流程。</summary>
public sealed class FileLogService : ILogService
{
    private readonly object _gate = new();
    private readonly bool _debugEnabled = string.Equals(
        Environment.GetEnvironmentVariable("MACLIKE_DEBUG"), "1", StringComparison.Ordinal);

    public FileLogService(string logDirectory)
    {
        LogDirectory = logDirectory;
        Directory.CreateDirectory(logDirectory);
    }

    public string LogDirectory { get; }

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message, Exception? exception = null) => Write("WARN", message, exception);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    public void Debug(string message)
    {
        if (_debugEnabled)
        {
            Write("DEBUG", message);
        }
    }

    /// <summary>供 UI 展示最近日志，不参与接口约定。</summary>
    public IReadOnlyList<string> Recent(int maxLines = 200)
    {
        try
        {
            var file = Directory.EnumerateFiles(LogDirectory, "maclike-*.log")
                .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (file is null)
            {
                return Array.Empty<string>();
            }

            var lines = File.ReadAllLines(file);
            return lines.Length <= maxLines ? lines : lines[^maxLines..];
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private void Write(string level, string message, Exception? exception = null)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
            if (exception is not null)
            {
                line += Environment.NewLine + exception;
            }

            lock (_gate)
            {
                var path = Path.Combine(LogDirectory, $"maclike-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
            }
        }
        catch
        {
            // 日志永远不能把程序带崩。
        }
    }
}
