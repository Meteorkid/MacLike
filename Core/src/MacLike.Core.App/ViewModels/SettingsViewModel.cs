using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using MacLike.Core.Application.Licensing;
using MacLike.Core.Application.Release;
using MacLike.Core.App.Mvvm;
using MacLike.Core.Domain.Host;
using MacLike.Core.Infrastructure.Logging;

namespace MacLike.Core.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private const string CoreStartupLabel = "MacLike Core";

    private readonly MainViewModel _main;
    private string _releaseStatus = "点击「验证当前安装」核对 release.json 与每个文件的 SHA256；只读，不联网。";
    private string _signatureStatus = "未选择公钥；清单即使带签名也不会验签。";
    private string _expectedFingerprint = string.Empty;
    private string _updatePackageStatus = "尚未选择更新包。";
    private string _stagedUpdatesStatus = "尚未检查暂存区。";
    private string? _updatePackagePath;
    private string? _updatePublicKeyPath;
    private string _licenseCode = string.Empty;
    private string _licenseMessage = string.Empty;
    private bool _licenseBusy;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        OpenDataCommand = new RelayCommand(() => Open(_main.Core.Paths.DataRoot));
        OpenLogsCommand = new RelayCommand(() => Open(_main.Core.Paths.LogsDirectory));
        OpenThemeCommand = new RelayCommand(() => Open(_main.Core.Paths.ThemeFilePath));
        OpenExportsCommand = new RelayCommand(() => Open(_main.Core.Paths.ExportsDirectory));
        ExportBundleCommand = new RelayCommand(ExportBundle);
        VerifyReleaseCommand = new RelayCommand(VerifyRelease);
        VerifySignatureCommand = new RelayCommand(VerifySignature);
        SelectUpdatePackageCommand = new RelayCommand(SelectUpdatePackage);
        VerifyUpdateSignatureCommand = new RelayCommand(VerifyUpdateSignature);
        StageUpdatePackageCommand = new RelayCommand(StageUpdatePackage);
        RefreshStagedUpdatesCommand = new RelayCommand(RefreshStagedUpdates);
        CleanAllStagedCommand = new RelayCommand(CleanAllStaged);
        PruneStagedOrphansCommand = new RelayCommand(PruneStagedOrphans);
        OpenUpdatesCommand = new RelayCommand(() => Open(_main.Core.Paths.UpdatesDirectory));
        RefreshLogsCommand = new RelayCommand(RefreshLogs);
        ActivateLicenseCommand = new RelayCommand(() => _ = ActivateLicenseAsync(), () => !_licenseBusy);
        RefreshLicenseCommand = new RelayCommand(() => _ = RefreshLicenseAsync(), () => !_licenseBusy);
        DeactivateLicenseCommand = new RelayCommand(() => _ = DeactivateLicenseAsync(), () => !_licenseBusy);
        Refresh();
    }

    public ICommand OpenDataCommand { get; }

    public ICommand OpenLogsCommand { get; }

    public ICommand OpenThemeCommand { get; }

    public ICommand OpenExportsCommand { get; }

    public ICommand ExportBundleCommand { get; }

    public ICommand VerifyReleaseCommand { get; }

    public ICommand VerifySignatureCommand { get; }

    public ICommand SelectUpdatePackageCommand { get; }

    public ICommand VerifyUpdateSignatureCommand { get; }

    public ICommand StageUpdatePackageCommand { get; }

    public ICommand RefreshStagedUpdatesCommand { get; }

    public ICommand CleanAllStagedCommand { get; }

    public ICommand PruneStagedOrphansCommand { get; }

    public ICommand OpenUpdatesCommand { get; }

    public ICommand RefreshLogsCommand { get; }

    public ICommand ActivateLicenseCommand { get; }

    public ICommand RefreshLicenseCommand { get; }

    public ICommand DeactivateLicenseCommand { get; }

    public string LicenseStatusText =>
        $"{_main.LicenseStatus.StateTextZh}" +
        (_main.LicenseStatus.ExpiresAt is { } expiry
            ? $" · 至 {expiry.ToLocalTime():yyyy-MM-dd HH:mm}（剩余 {_main.LicenseStatus.DaysRemaining ?? 0} 天）"
            : string.Empty);

    public string LicenseHintText =>
        "官方构建首次启动免费试用 7 天；到期锁定付费功能，主题/快照等数据保留，激活入口始终可用。" +
        $"激活码最多绑定 {LicenseService.MaxDevices} 台设备，可解绑本机；已激活离线宽限 {LicenseService.OfflineGraceDays} 天。" +
        $"建议价 {LicenseService.SuggestedPriceTextZh}。源码为 MIT，自行编译不受激活限制，收费定位为官方构建、授权与支持。";

    public string LicenseMessage => _licenseMessage.Length > 0 ? _licenseMessage : _main.LicenseStatus.MessageZh;

    public string LicenseCode
    {
        get => _licenseCode;
        set => SetProperty(ref _licenseCode, value);
    }

    public void RefreshLicense()
        => OnPropertyChanged(nameof(LicenseStatusText), nameof(LicenseHintText), nameof(LicenseMessage));

    private async Task ActivateLicenseAsync()
    {
        await RunLicenseOperationAsync(
            () => _main.Core.License.ActivateAsync(LicenseCode)).ConfigureAwait(true);
        if (_main.LicenseStatus.IsUsable)
        {
            LicenseCode = string.Empty;
        }
    }

    private Task RefreshLicenseAsync()
        => RunLicenseOperationAsync(() => _main.Core.License.RefreshAsync());

    private Task DeactivateLicenseAsync()
        => RunLicenseOperationAsync(() => _main.Core.License.DeactivateAsync());

    private async Task RunLicenseOperationAsync(
        Func<Task<LicenseOperationResult>> operation)
    {
        _licenseBusy = true;
        try
        {
            var result = await operation().ConfigureAwait(true);
            _licenseMessage = result.MessageZh;
            _main.SetStatus(result.MessageZh);
        }
        catch (Exception ex)
        {
            _licenseMessage = "授权操作失败：" + ex.Message;
            _main.Core.Log.Warn("授权操作失败", ex);
        }
        finally
        {
            _licenseBusy = false;
            _main.RefreshLicenseStatus();
            RefreshLicense();
        }
    }

    public ObservableCollection<string> Logs { get; } = new();

    public ObservableCollection<StagedUpdateDisplay> StagedUpdates { get; } = new();

    public bool StartWithWindows
    {
        get => _main.Core.Startup.Exists(CoreStartupLabel);
        set
        {
            try
            {
                var exe = Environment.ProcessPath ?? string.Empty;
                var changed = value
                    ? _main.Core.Startup.Add(CoreStartupLabel, exe, System.IO.Path.GetDirectoryName(exe))
                    : _main.Core.Startup.Remove(CoreStartupLabel);

                _main.SetStatus(changed
                    ? (value ? "已设置 MacLike Core 开机自启。" : "已取消 MacLike Core 开机自启。")
                    : "启动项没有变化。");
            }
            catch (Exception ex)
            {
                _main.Core.Log.Warn("修改 Core 开机自启失败", ex);
                _main.SetStatus("修改自启失败：" + ex.Message);
            }

            OnPropertyChanged();
        }
    }

    public string SystemDetail => $"{_main.Report.System.Caption} {_main.Report.System.Version} · build {_main.Report.System.BuildNumber} · {( _main.Report.System.IsAdmin ? "管理员" : "标准权限")}";

    public string DataRoot => _main.Core.Paths.DataRoot;

    public string PackageRoot => string.IsNullOrEmpty(_main.Core.Paths.PackageRoot) ? "(未找到 manifest.json)" : _main.Core.Paths.PackageRoot!;

    public string ThemePath => _main.Core.Paths.ThemeFilePath;

    public string LogsPath => _main.Core.Paths.LogsDirectory;

    public string ExportsPath => _main.Core.Paths.ExportsDirectory;

    public string UpdatesPath => _main.Core.Paths.UpdatesDirectory;

    public string InstallerPath => _main.Core.Installer.IsAvailable ? _main.Core.Installer.ScriptPath : "缺失";

    public string Version => _main.VersionText;

    public string ReleaseStatus => _releaseStatus;

    public string SignatureStatus => _signatureStatus;

    public string ExpectedFingerprint
    {
        get => _expectedFingerprint;
        set
        {
            if (_expectedFingerprint == value)
            {
                return;
            }

            _expectedFingerprint = value;
            OnPropertyChanged();
        }
    }

    public string UpdatePackageStatus => _updatePackageStatus;

    public string StagedUpdatesStatus => _stagedUpdatesStatus;

    public void Refresh()
    {
        RefreshLogs();
        RefreshLicense();
        OnPropertyChanged(nameof(StartWithWindows), nameof(SystemDetail), nameof(DataRoot),
            nameof(PackageRoot), nameof(ThemePath), nameof(LogsPath), nameof(ExportsPath), nameof(UpdatesPath),
            nameof(InstallerPath), nameof(Version), nameof(ReleaseStatus), nameof(SignatureStatus), nameof(ExpectedFingerprint), nameof(UpdatePackageStatus), nameof(StagedUpdatesStatus));
    }

    private void ExportBundle()
    {
        try
        {
            var result = _main.Core.CreateSupportBundle();
            _main.SetStatus($"诊断包已导出：{Path.GetFileName(result.FilePath)}（{result.SizeBytes / 1024.0:0.0} KB）");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Error("导出诊断包失败", ex);
            _main.SetStatus("导出诊断包失败：" + ex.Message);
        }
    }

    private void VerifyRelease()
    {
        var result = _main.Core.Release.VerifyPath(AppContext.BaseDirectory);
        _releaseStatus = result.Ok
            ? result.Message
            : result.Message + (result.Issues.Count == 0 ? string.Empty : " " + result.Issues[0]);
        _main.SetStatus(result.Ok ? "发布完整性校验通过。" : "发布完整性校验失败。");
        OnPropertyChanged(nameof(ReleaseStatus));
    }

    private void VerifySignature()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 release 公钥",
            Filter = "PEM 公钥 (*.pem)|*.pem|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        VerifySignature(dialog.FileName, ExpectedFingerprint);
    }

    private void VerifySignature(string publicKeyPath, string expectedFingerprint)
    {
        try
        {
            var manifestPath = Path.Combine(AppContext.BaseDirectory, ReleaseManifestService.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                _signatureStatus = "当前安装没有 release.json，无法验签。";
                _main.SetStatus("缺少 release.json，无法验证发布签名。");
                OnPropertyChanged(nameof(SignatureStatus));
                return;
            }

            var fingerprint = string.IsNullOrWhiteSpace(expectedFingerprint) ? null : expectedFingerprint.Trim();
            var manifest = _main.Core.Release.Load(manifestPath);
            var check = _main.Core.ReleaseSigning.Verify(manifest, publicKeyPath, fingerprint);
            var fingerprintText = check.PublicKeyFingerprint is null
                ? string.Empty
                : " 公钥指纹：" + check.PublicKeyFingerprint;
            _signatureStatus = check.Ok
                ? check.Message + "（只验证清单；文件完整性请用上方「验证当前安装」）" + fingerprintText
                : check.Message + fingerprintText;
            _main.SetStatus(check.Ok ? "发布清单签名验证通过。" : "发布清单签名验证失败。");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn("验证发布签名失败", ex);
            _signatureStatus = "验签失败：" + ex.Message;
            _main.SetStatus("验证发布签名失败。");
        }

        OnPropertyChanged(nameof(SignatureStatus));
    }

    private void SelectUpdatePackage()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 MacLike 更新包",
            Filter = "发布包 (*.zip)|*.zip|发布清单 (release.json)|release.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        PreflightUpdatePackage(dialog.FileName);
    }

    private void PreflightUpdatePackage(string packagePath)
    {
        try
        {
            var verify = _main.Core.Release.VerifyPath(packagePath);
            if (!verify.Ok || verify.Manifest is null)
            {
                _updatePackagePath = null;
                _updatePackageStatus = verify.Message +
                    (verify.Issues.Count == 0 ? string.Empty : " " + verify.Issues[0]);
                _main.SetStatus("更新包预检失败。");
                return;
            }

            var versionCheck = _main.Core.Release.Check(verify.Manifest, CoreInfo.Version);
            _updatePackagePath = packagePath;
            _updatePublicKeyPath = null;
            var signatureText = verify.Manifest.Signature is null
                ? "清单未签名。"
                : "清单带签名，尚未验签。";
            _updatePackageStatus = $"{verify.Message} {versionCheck.Message} {signatureText}";
            _main.SetStatus(versionCheck.UpdateAvailable
                ? "发现可用更新。"
                : "更新包版本不高于当前版本。");
        }
        catch (Exception ex)
        {
            _updatePackagePath = null;
            _main.Core.Log.Warn("更新包预检失败", ex);
            _updatePackageStatus = "更新包预检失败：" + ex.Message;
            _main.SetStatus("更新包预检失败。");
        }
        finally
        {
            OnPropertyChanged(nameof(UpdatePackageStatus));
        }
    }

    private void VerifyUpdateSignature()
    {
        if (string.IsNullOrWhiteSpace(_updatePackagePath))
        {
            _updatePackageStatus = "请先选择更新包。";
            _main.SetStatus("请先选择更新包。");
            OnPropertyChanged(nameof(UpdatePackageStatus));
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择更新包公钥",
            Filter = "PEM 公钥 (*.pem)|*.pem|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var verify = _main.Core.Release.VerifyPath(_updatePackagePath);
            if (!verify.Ok || verify.Manifest is null)
            {
                _updatePackageStatus = verify.Message;
                _main.SetStatus("更新包完整性校验失败，无法验签。");
                return;
            }

            var versionCheck = _main.Core.Release.Check(verify.Manifest, CoreInfo.Version);
            var fingerprint = string.IsNullOrWhiteSpace(ExpectedFingerprint) ? null : ExpectedFingerprint.Trim();
            var check = _main.Core.ReleaseSigning.Verify(verify.Manifest, dialog.FileName, fingerprint);
            var fingerprintText = check.PublicKeyFingerprint is null
                ? string.Empty
                : " 公钥指纹：" + check.PublicKeyFingerprint;
            _updatePublicKeyPath = check.Ok ? dialog.FileName : null;
            _updatePackageStatus = $"{verify.Message} {versionCheck.Message} {check.Message}{fingerprintText}";
            _main.SetStatus(check.Ok ? "更新包签名验证通过。" : "更新包签名验证失败。");
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn("更新包验签失败", ex);
            _updatePackageStatus = "更新包验签失败：" + ex.Message;
            _main.SetStatus("更新包验签失败。");
        }
        finally
        {
            OnPropertyChanged(nameof(UpdatePackageStatus));
        }
    }

    private void StageUpdatePackage()
    {
        if (string.IsNullOrWhiteSpace(_updatePackagePath))
        {
            _updatePackageStatus = "请先选择更新包。";
            _main.SetStatus("请先选择更新包。");
            OnPropertyChanged(nameof(UpdatePackageStatus));
            return;
        }

        try
        {
            var result = _main.Core.UpdateStaging.Stage(
                _updatePackagePath,
                CoreInfo.Version,
                _main.Core.Paths.UpdatesDirectory,
                _updatePublicKeyPath,
                string.IsNullOrWhiteSpace(ExpectedFingerprint) ? null : ExpectedFingerprint.Trim(),
                requireSignature: false);
            if (!result.Ok && result.RequiresOverwriteConfirmation)
            {
                var choice = System.Windows.MessageBox.Show(
                    "同版本暂存目录已存在且内容不同。是否覆盖暂存区？当前程序仍不会被替换。",
                    "覆盖暂存更新",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Warning);
                if (choice == System.Windows.MessageBoxResult.Yes)
                {
                    result = _main.Core.UpdateStaging.Stage(
                        _updatePackagePath,
                        CoreInfo.Version,
                        _main.Core.Paths.UpdatesDirectory,
                        _updatePublicKeyPath,
                        string.IsNullOrWhiteSpace(ExpectedFingerprint) ? null : ExpectedFingerprint.Trim(),
                        requireSignature: false,
                        overwrite: true);
                }
            }

            _updatePackageStatus = result.Message;
            if (result.SignatureCheck is { } check && check.PublicKeyFingerprint is { } fingerprint)
            {
                _updatePackageStatus += " 公钥指纹：" + fingerprint;
            }

            _main.SetStatus(result.Ok
                ? (result.AlreadyStaged ? "该更新包已暂存，未重复写入。" : "更新包已暂存，当前程序未替换。")
                : "更新包暂存失败。");
            if (result.Ok)
            {
                RefreshStagedUpdates();
            }
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn("暂存更新包失败", ex);
            _updatePackageStatus = "暂存更新包失败：" + ex.Message;
            _main.SetStatus("暂存更新包失败。");
        }
        finally
        {
            OnPropertyChanged(nameof(UpdatePackageStatus));
        }
    }

    private void RefreshStagedUpdates()
    {
        StagedUpdates.Clear();
        try
        {
            var list = _main.Core.UpdateStaging.List(_main.Core.Paths.UpdatesDirectory, CoreInfo.Version);
            if (!list.Ok)
            {
                _stagedUpdatesStatus = list.Message;
                _main.SetStatus("检查暂存更新失败。");
                return;
            }

            if (list.Updates.Count == 0)
            {
                _stagedUpdatesStatus = "暂无暂存更新。";
                return;
            }

            foreach (var update in list.Updates)
            {
                StagedUpdates.Add(StagedUpdateDisplay.From(update));
            }

            _stagedUpdatesStatus = list.Message + " 悬停行可查看问题详情；当前程序仍不会被替换。";
        }
        catch (Exception ex)
        {
            StagedUpdates.Clear();
            _main.Core.Log.Warn("检查暂存更新失败", ex);
            _stagedUpdatesStatus = "检查暂存更新失败：" + ex.Message;
            _main.SetStatus("检查暂存更新失败。");
        }
        finally
        {
            OnPropertyChanged(nameof(StagedUpdatesStatus));
        }
    }

    private void CleanAllStaged()
    {
        var choice = System.Windows.MessageBox.Show(
            "清理 updates 下的全部暂存版本？只删除暂存包，不替换、不关闭当前程序。",
            "清理全部暂存",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning);
        if (choice != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        var result = _main.Core.UpdateStaging.Clean(
            _main.Core.Paths.UpdatesDirectory,
            "all",
            all: true,
            confirmed: true);
        _main.SetStatus(result.Ok ? result.Message : "暂存区清理失败。");
        RefreshStagedUpdates();
    }

    private void PruneStagedOrphans()
    {
        var choice = System.Windows.MessageBox.Show(
            "清理暂存过程中遗留的 32 位 GUID 临时目录（.extract / .stage / .old）？未知目录和已完成的暂存版本不会删除。",
            "清理临时残留",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question);
        if (choice != System.Windows.MessageBoxResult.Yes)
        {
            return;
        }

        var result = _main.Core.UpdateStaging.CleanOrphans(
            _main.Core.Paths.UpdatesDirectory,
            confirmed: true);
        _main.SetStatus(result.Ok ? result.Message : "临时残留清理失败。");
        RefreshStagedUpdates();
    }

    private void RefreshLogs()
    {
        Logs.Clear();
        if (_main.Core.Log is FileLogService fileLog)
        {
            foreach (var line in fileLog.Recent(40))
            {
                Logs.Add(line);
            }
        }
    }

    private void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _main.Core.Log.Warn($"打开路径失败：{path}", ex);
            _main.SetStatus("打开失败：" + ex.Message);
        }
    }
}
