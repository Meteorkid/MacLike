using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Domain.Components;

namespace MacLike.Core.Application.Services;

public enum ApplyActionKind
{
    StartProcess = 0,
    StopProcess = 1,
    EnableStartup = 2,
    DisableStartup = 3,
    ExportThemePack = 4,
}

public sealed record ApplyAction(ApplyActionKind Kind, string ComponentId, string Description);

public sealed class ApplyPlan
{
    public required ResolvedTheme ResolvedTheme { get; init; }

    public required IReadOnlyList<ApplyAction> Actions { get; init; }

    /// <summary>主题包输出根目录；null 表示默认 exports 目录。</summary>
    public string? ExportDirectory { get; init; }

    public bool HasChanges => Actions.Any(a => a.Kind != ApplyActionKind.ExportThemePack);
}

public sealed record ApplyActionOutcome(ApplyAction Action, bool Success, string Message, bool Skipped);

public sealed class ApplyResult
{
    public required bool DryRun { get; init; }

    public required IReadOnlyList<ApplyActionOutcome> Outcomes { get; init; }

    public int FailedCount => Outcomes.Count(o => !o.Success && !o.Skipped);

    public bool Success => FailedCount == 0;

    public string Summary => DryRun
        ? $"演练：计划 {Outcomes.Count} 步，未改动系统。"
        : $"执行 {Outcomes.Count} 步，失败 {FailedCount} 步。";
}

/// <summary>
/// 主题生效编排：只动 MacLike 自己管的进程与启动项，
/// 第三方组件的私有设置一律不猜、不写。
/// </summary>
public sealed class ThemeApplyService
{
    private readonly ThemePackExporter _exporter;
    private readonly IProcessService _process;
    private readonly IStartupService _startup;
    private readonly ILogService _log;

    public ThemeApplyService(
        ThemePackExporter exporter,
        IProcessService process,
        IStartupService startup,
        ILogService log)
    {
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _process = process ?? throw new ArgumentNullException(nameof(process));
        _startup = startup ?? throw new ArgumentNullException(nameof(startup));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public ApplyPlan BuildPlan(ResolvedTheme resolved, IReadOnlyList<ComponentState> states, string? exportDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(states);

        var actions = new List<ApplyAction>();
        var dockId = resolved.DockProviderId;
        var target = states.FirstOrDefault(s => string.Equals(s.Id, dockId, StringComparison.OrdinalIgnoreCase) && s.Installed);

        if (target is not null)
        {
            if (!target.Running)
            {
                actions.Add(new ApplyAction(ApplyActionKind.StartProcess, dockId, $"启动 {target.Name}"));
            }

            if (target.Descriptor.Startup && !target.StartupEnabled)
            {
                actions.Add(new ApplyAction(ApplyActionKind.EnableStartup, dockId, $"{target.Name} 设为开机自启"));
            }
        }

        foreach (var dock in states.Where(s => s.Group == ComponentGroup.Dock && s.Installed && !string.Equals(s.Id, dockId, StringComparison.OrdinalIgnoreCase)))
        {
            if (dock.Running)
            {
                actions.Add(new ApplyAction(ApplyActionKind.StopProcess, dock.Id, $"停止 {dock.Name}（Dock 只能留一个）"));
            }

            if (dock.StartupEnabled)
            {
                actions.Add(new ApplyAction(ApplyActionKind.DisableStartup, dock.Id, $"取消 {dock.Name} 的开机自启"));
            }
        }

        foreach (var id in resolved.RequiredComponentIds.Where(id => !string.Equals(id, dockId, StringComparison.OrdinalIgnoreCase)))
        {
            var state = states.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
            if (state is { Installed: true, Running: false } && !string.IsNullOrWhiteSpace(state.ResolvedPath))
            {
                actions.Add(new ApplyAction(ApplyActionKind.StartProcess, id, $"启动 {state.Name}"));
            }
        }

        actions.Add(new ApplyAction(ApplyActionKind.ExportThemePack, string.Empty, "导出主题包（配置 + 说明）"));
        return new ApplyPlan { ResolvedTheme = resolved, Actions = actions, ExportDirectory = exportDirectory };
    }

    public ApplyResult Execute(ApplyPlan plan, IReadOnlyList<ComponentState> states, bool dryRun)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(states);

        var outcomes = new List<ApplyActionOutcome>();

        foreach (var action in plan.Actions)
        {
            if (dryRun)
            {
                outcomes.Add(new ApplyActionOutcome(action, true, "演练：未执行", true));
                continue;
            }

            try
            {
                var message = ExecuteOne(action, plan, states);
                outcomes.Add(new ApplyActionOutcome(action, true, message, false));
                _log.Info($"apply: {action.Kind} {action.ComponentId} -> {message}");
            }
            catch (Exception ex)
            {
                _log.Error($"apply 失败：{action.Kind} {action.ComponentId}", ex);
                outcomes.Add(new ApplyActionOutcome(action, false, ex.Message, false));
            }
        }

        return new ApplyResult { DryRun = dryRun, Outcomes = outcomes };
    }

    private string ExecuteOne(ApplyAction action, ApplyPlan plan, IReadOnlyList<ComponentState> states)
    {
        switch (action.Kind)
        {
            case ApplyActionKind.StartProcess:
            {
                var state = RequireState(states, action.ComponentId);
                if (string.IsNullOrWhiteSpace(state.ResolvedPath))
                {
                    throw new InvalidOperationException($"{state.Name} 没有可执行路径，跳过启动。");
                }

                _process.Start(state.ResolvedPath, null, Path.GetDirectoryName(state.ResolvedPath));
                return $"已启动 {state.Name}";
            }

            case ApplyActionKind.StopProcess:
            {
                var state = RequireState(states, action.ComponentId);
                var name = string.IsNullOrWhiteSpace(state.Descriptor.Proc)
                    ? Path.GetFileNameWithoutExtension(state.ResolvedPath)
                    : state.Descriptor.Proc;
                var count = _process.Stop(name);
                return $"已停止 {state.Name}（{count} 个进程）";
            }

            case ApplyActionKind.EnableStartup:
            {
                var state = RequireState(states, action.ComponentId);
                if (string.IsNullOrWhiteSpace(state.ResolvedPath))
                {
                    throw new InvalidOperationException($"{state.Name} 没有可执行路径，无法设置自启。");
                }

                var ok = _startup.Add(state.Name, state.ResolvedPath, Path.GetDirectoryName(state.ResolvedPath));
                return ok ? $"已设置 {state.Name} 开机自启" : $"{state.Name} 自启已存在";
            }

            case ApplyActionKind.DisableStartup:
            {
                var state = RequireState(states, action.ComponentId);
                var ok = _startup.Remove(state.Name);
                return ok ? $"已取消 {state.Name} 开机自启" : $"{state.Name} 本来就没有自启";
            }

            case ApplyActionKind.ExportThemePack:
            {
                var result = _exporter.Export(plan.ResolvedTheme, states, plan.ExportDirectory);
                return $"主题包：{result.Directory}";
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(action), action.Kind, "未知动作");
        }
    }

    private static ComponentState RequireState(IReadOnlyList<ComponentState> states, string id)
    {
        var state = states.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        return state ?? throw new InvalidOperationException($"找不到组件状态：{id}");
    }
}

