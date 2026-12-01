using System;
using System.Collections.Generic;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Components;

namespace MacLike.Core.Application.Services;

/// <summary>
/// 把 manifest 描述 + 系统探测结果合成运行时状态。
/// 探测是只读的，扫描失败不会中断整体体检。
/// </summary>
public sealed class ComponentScanner
{
    private readonly ComponentCatalog _catalog;
    private readonly IFileSystem _fileSystem;
    private readonly IProcessService _process;
    private readonly IStartupService _startup;
    private readonly IRegistryQuery _registry;
    private readonly ILogService _log;

    public ComponentScanner(
        ComponentCatalog catalog,
        IFileSystem fileSystem,
        IProcessService process,
        IStartupService startup,
        IRegistryQuery registry,
        ILogService log)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
        _process = process ?? throw new ArgumentNullException(nameof(process));
        _startup = startup ?? throw new ArgumentNullException(nameof(startup));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public IReadOnlyList<ComponentState> Scan()
    {
        var results = new List<ComponentState>(_catalog.Components.Count);

        foreach (var descriptor in _catalog.Components)
        {
            var state = new ComponentState { Descriptor = descriptor };

            try
            {
                if (!string.IsNullOrWhiteSpace(descriptor.Exe))
                {
                    var exe = _fileSystem.ExpandPath(descriptor.Exe);
                    state.ResolvedPath = exe;
                    state.Installed = _fileSystem.FileExists(exe);
                }

                if (!state.Installed && !string.IsNullOrWhiteSpace(descriptor.Dir))
                {
                    var dir = _fileSystem.ExpandPath(descriptor.Dir);
                    if (_fileSystem.DirectoryExists(dir))
                    {
                        var exes = _fileSystem.EnumerateFiles(dir, "*.exe", recursive: true);
                        if (exes.Count > 0)
                        {
                            state.Installed = true;
                            state.ResolvedPath = exes[0];
                        }
                    }
                }

                if (!state.Installed && !string.IsNullOrWhiteSpace(descriptor.Display))
                {
                    state.Installed = _registry.FindDisplayName(descriptor.Display) is not null;
                }

                if (!string.IsNullOrWhiteSpace(descriptor.Proc))
                {
                    state.Running = _process.IsRunning(descriptor.Proc);
                }

                state.StartupEnabled = _startup.Exists(descriptor.Name);
            }
            catch (Exception ex)
            {
                state.Note = "扫描失败，其余组件不受影响";
                _log.Warn($"扫描组件 {descriptor.Id} 时出错", ex);
            }

            results.Add(state);
        }

        return results;
    }
}
