using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Domain.Snapshot;

namespace MacLike.Core.App.ViewModels;

public sealed class SnapshotRowViewModel
{
    public SnapshotRowViewModel(SnapshotDocument snapshot)
    {
        Snapshot = snapshot;
    }

    public SnapshotDocument Snapshot { get; }

    public string FileName => Snapshot.FileName;

    public string TimeText => Snapshot.CapturedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string Name => string.IsNullOrWhiteSpace(Snapshot.Name) ? "未命名快照" : Snapshot.Name;

    public string Detail => $"主题：{Snapshot.Theme.Name} · 启动项 {Snapshot.StartupEntries.Count} · 组件 {Snapshot.Components.Count}";
}

public sealed class SnapshotsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private SnapshotRowViewModel? _selected;
    private string _status = "快照保存在本机，只记录 MacLike 自己管理的启动项。";

    public SnapshotsViewModel(MainViewModel main)
    {
        _main = main;
        CreateCommand = new RelayCommand(Create);
        RestoreCommand = new RelayCommand(Restore, () => _selected is not null);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        Refresh();
    }

    public ObservableCollection<SnapshotRowViewModel> Items { get; } = new();

    public ICommand CreateCommand { get; }

    public ICommand RestoreCommand { get; }

    public ICommand OpenFolderCommand { get; }

    public SnapshotRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (SetProperty(ref _selected, value))
            {
                ((RelayCommand)RestoreCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string Folder => _main.Core.Paths.SnapshotsDirectory;

    public bool IsEmpty => Items.Count == 0;

    public void Refresh()
    {
        var selectedFile = _selected?.FileName;
        Items.Clear();
        foreach (var snapshot in _main.Core.SnapshotStore.List(20))
        {
            Items.Add(new SnapshotRowViewModel(snapshot));
        }

        _selected = selectedFile is null
            ? Items.FirstOrDefault()
            : Items.FirstOrDefault(i => i.FileName == selectedFile) ?? Items.FirstOrDefault();
        OnPropertyChanged(nameof(Selected), nameof(IsEmpty), nameof(Folder));
    }

    private void Create()
    {
        try
        {
            var snapshot = _main.Core.Snapshots.Capture("manual", _main.Theme, _main.States);
            Status = $"已创建：{snapshot.FileName}";
            _main.SetStatus(Status);
            Refresh();
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("创建快照失败", ex);
            Status = "创建失败：" + ex.Message;
        }
    }

    private void Restore()
    {
        if (_selected is null)
        {
            return;
        }

        var answer = System.Windows.MessageBox.Show(
            $"回滚到 {_selected.FileName}？\n\n主题会恢复，Dock 自启状态会按快照调整；其它软件的开机启动项不受影响。",
            "回滚快照",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.OK)
        {
            return;
        }

        try
        {
            var result = _main.Core.Snapshots.Restore(_selected.Snapshot, _main.States);
            Status = string.Join(" ", result.Messages);
            _main.ReloadThemeFromDisk();
            _main.RefreshAll(Status);
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("回滚失败", ex);
            Status = "回滚失败：" + ex.Message;
        }
    }

    private void OpenFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_main.Core.Paths.SnapshotsDirectory) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn("打开快照目录失败", ex);
            Status = "打开目录失败：" + ex.Message;
        }
    }
}

