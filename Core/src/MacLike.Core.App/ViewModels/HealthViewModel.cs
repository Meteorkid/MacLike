using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Domain.Health;

namespace MacLike.Core.App.ViewModels;

public sealed class HealthViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string _fixMessage = string.Empty;

    public HealthViewModel(MainViewModel main)
    {
        _main = main;
        CheckCommand = new RelayCommand(() => _main.RefreshAll("体检已重新执行。"));
        FixCommand = new RelayCommand(Fix);
        ThemeCommand = new RelayCommand(() => _main.Navigate("theme"));
        Refresh();
    }

    public ObservableCollection<HealthIssue> Issues { get; } = new();

    public ICommand CheckCommand { get; }

    public ICommand FixCommand { get; }

    public ICommand ThemeCommand { get; }

    public int Score => _main.Report.Score;

    public double ScorePercent => _main.Report.Score;

    public string Grade => _main.Report.Grade;

    public string Summary => _main.Report.Summary;

    public string SystemLine => _main.SystemLine;

    public string ComponentLine => _main.ComponentLine;

    public string FixMessage
    {
        get => _fixMessage;
        private set => SetProperty(ref _fixMessage, value);
    }

    public bool HasIssues => Issues.Count > 0;

    public bool HasConflicts => _main.Report.Issues.Count(i => i.Area == HealthArea.Conflicts) > 0;

    public bool CanAutoFix => _main.HasAutoFixableConflicts;

    public string IssueHeader => Issues.Count == 0
        ? "没有发现问题"
        : $"共 {Issues.Count} 项 · {_main.Report.ErrorCount} 个错误 · {_main.Report.WarningCount} 个警告";

    public void Refresh()
    {
        Issues.Clear();
        foreach (var issue in _main.Report.Issues)
        {
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(Score), nameof(ScorePercent), nameof(Grade), nameof(Summary),
            nameof(SystemLine), nameof(ComponentLine), nameof(HasIssues), nameof(HasConflicts), nameof(CanAutoFix), nameof(IssueHeader));
    }

    private void Fix()
    {
        var count = _main.AutoFixConflicts();
        FixMessage = count == 0 ? "没有可自动修复的 Dock 冲突。" : $"已处理 {count} 处冲突。";
        _main.SetStatus(FixMessage);
    }
}
