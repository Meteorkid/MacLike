using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;

namespace MacLike.Core.App.ViewModels;

public sealed class ComponentsViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public ComponentsViewModel(MainViewModel main)
    {
        _main = main;
        RefreshCommand = new RelayCommand(() => _main.RefreshAll("组件状态已刷新。"));
        Refresh();
    }

    public ObservableCollection<ComponentRowViewModel> Rows { get; } = new();

    public ICommand RefreshCommand { get; }

    public string Summary => $"{_main.States.Count(s => s.Installed)}/{_main.States.Count} 已装 · {_main.States.Count(s => s.Running)} 个运行中";

    public string InstallerHint => _main.Core.Installer.IsAvailable
        ? "安装由 MacLike.ps1 统一执行（直连 GitHub，失败自动走镜像）。"
        : "找不到 MacLike.ps1，安装按钮不可用；请从完整工具包运行 Core。";

    public void Refresh()
    {
        Rows.Clear();
        foreach (var state in _main.States.OrderBy(s => s.Descriptor.Group).ThenBy(s => s.Descriptor.Name))
        {
            Rows.Add(new ComponentRowViewModel(_main, state));
        }

        OnPropertyChanged(nameof(Summary), nameof(InstallerHint));
    }
}
