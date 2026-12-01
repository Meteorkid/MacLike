using System;
using System.Collections.Generic;
using MacLike.Core.Domain.Host;

namespace MacLike.Core.Application.Abstractions;

public sealed record StartupEntryInfo(string Label, string TargetPath);

/// <summary>文件系统端口，测试时用内存实现替换。</summary>
public interface IFileSystem
{
    string ExpandPath(string path);

    bool FileExists(string path);

    bool DirectoryExists(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string content);

    byte[] ReadAllBytes(string path);

    void WriteAllBytes(string path, byte[] content);

    void EnsureDirectory(string path);

    IReadOnlyList<string> EnumerateFiles(string directory, string pattern, bool recursive = false);

    void DeleteFile(string path);
}

/// <summary>进程端口。</summary>
public interface IProcessService
{
    bool IsRunning(string processName);

    bool Start(string executablePath, string? arguments = null, string? workingDirectory = null);

    int Stop(string processName);
}

/// <summary>开机启动项端口，只管理 "MacLike - *" 前缀的快捷方式。</summary>
public interface IStartupService
{
    IReadOnlyList<StartupEntryInfo> List();

    bool Exists(string label);

    bool Add(string label, string targetPath, string? workingDirectory = null);

    bool Remove(string label);
}

/// <summary>卸载注册表查询，用于判断第三方安装器类组件是否已装。</summary>
public interface IRegistryQuery
{
    string? FindDisplayName(string pattern);
}

public interface ISystemInfoProvider
{
    SystemProfile GetProfile();
}

/// <summary>Windhawk 探测：安装位置、数据目录、已装模组 id。</summary>
public interface IWindhawkInspector
{
    bool IsInstalled { get; }

    string DataDirectory { get; }

    IReadOnlyList<string> GetMods();
}

/// <summary>调用 MacLike.ps1 安装缺失组件。</summary>
public interface IInstallerLauncher
{
    bool IsAvailable { get; }

    string ScriptPath { get; }

    bool Launch(string action);
}

/// <summary>结构化日志端口。</summary>
public interface ILogService
{
    string LogDirectory { get; }

    void Info(string message);

    void Warn(string message, Exception? exception = null);

    void Error(string message, Exception? exception = null);

    void Debug(string message);
}
