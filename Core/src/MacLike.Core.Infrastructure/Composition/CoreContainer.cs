using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MacLike.Core.Application.Abstractions;
using MacLike.Core.Application.Adapters;
using MacLike.Core.Application.Diagnostics;
using MacLike.Core.Application.Icons;
using MacLike.Core.Application.Licensing;
using MacLike.Core.Application.Paths;
using MacLike.Core.Application.Release;
using MacLike.Core.Application.Services;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Conflicts;
using MacLike.Core.Domain.Health;
using MacLike.Core.Domain.Host;
using MacLike.Core.Domain.Theme;
using MacLike.Core.Infrastructure.Diagnostics;
using MacLike.Core.Infrastructure.FileSystem;
using MacLike.Core.Infrastructure.Icons;
using MacLike.Core.Infrastructure.Installer;
using MacLike.Core.Infrastructure.Logging;
using MacLike.Core.Infrastructure.Processes;
using MacLike.Core.Infrastructure.Registry;
using MacLike.Core.Infrastructure.Startup;
using MacLike.Core.Infrastructure.Storage;
using MacLike.Core.Infrastructure.SystemInfo;
using MacLike.Core.Infrastructure.Windhawk;

namespace MacLike.Core.Infrastructure.Composition;

/// <summary>
/// 组合根：App / CLI / 测试都从这里拿同一套对象，避免三个前端各接各的线。
/// 构造过程只读系统，不安装、不改设置。
/// </summary>
public sealed class CoreContainer
{
    private CoreContainer(
        AppPaths paths,
        ILogService log,
        IFileSystem fileSystem,
        IProcessService process,
        IStartupService startup,
        IRegistryQuery registry,
        ISystemInfoProvider systemInfo,
        IWindhawkInspector windhawk,
        IInstallerLauncher installer,
        IComponentCatalogProvider catalogProvider,
        ComponentCatalog catalog,
        IThemeStore themeStore,
        ISettingsStore settingsStore,
        ISnapshotStore snapshotStore,
        ComponentScanner scanner,
        ConflictAnalyzer conflicts,
        HealthEvaluator health,
        ThemePackExporter exporter,
        ThemeImportService themeImport,
        ThemePackImportService themePackImport,
        ThemeProfileService themeProfiles,
        IconPackService icons,
        LiquiDockIconService dockIcons,
        ReleaseManifestService release,
        ReleaseSigningService releaseSigning,
        ReleaseArchiveSigner releaseArchiveSigner,
        UpdateStagingService updateStaging,
        ComponentConfigAdapterService configAdapters,
        SupportBundleService supportBundle,
        SnapshotService snapshots,
        ThemeApplyService apply,
        LicenseService license)
    {
        Paths = paths;
        Log = log;
        FileSystem = fileSystem;
        Process = process;
        Startup = startup;
        Registry = registry;
        SystemInfo = systemInfo;
        Windhawk = windhawk;
        Installer = installer;
        CatalogProvider = catalogProvider;
        Catalog = catalog;
        ThemeStore = themeStore;
        SettingsStore = settingsStore;
        SnapshotStore = snapshotStore;
        Scanner = scanner;
        Conflicts = conflicts;
        Health = health;
        Exporter = exporter;
        ThemeImport = themeImport;
        ThemePackImport = themePackImport;
        ThemeProfiles = themeProfiles;
        Icons = icons;
        DockIcons = dockIcons;
        Release = release;
        ReleaseSigning = releaseSigning;
        ReleaseArchiveSigner = releaseArchiveSigner;
        UpdateStaging = updateStaging;
        ConfigAdapters = configAdapters;
        SupportBundle = supportBundle;
        Snapshots = snapshots;
        Apply = apply;
        License = license;
    }

    public AppPaths Paths { get; }

    public ILogService Log { get; }

    public IFileSystem FileSystem { get; }

    public IProcessService Process { get; }

    public IStartupService Startup { get; }

    public IRegistryQuery Registry { get; }

    public ISystemInfoProvider SystemInfo { get; }

    public IWindhawkInspector Windhawk { get; }

    public IInstallerLauncher Installer { get; }

    public IComponentCatalogProvider CatalogProvider { get; }

    public ComponentCatalog Catalog { get; }

    public IThemeStore ThemeStore { get; }

    public ISettingsStore SettingsStore { get; }

    public ISnapshotStore SnapshotStore { get; }

    public ComponentScanner Scanner { get; }

    public ConflictAnalyzer Conflicts { get; }

    public HealthEvaluator Health { get; }

    public ThemePackExporter Exporter { get; }

    public ThemeImportService ThemeImport { get; }

    public ThemePackImportService ThemePackImport { get; }

    public ThemeProfileService ThemeProfiles { get; }

    public IconPackService Icons { get; }

    public LiquiDockIconService DockIcons { get; }

    public ReleaseManifestService Release { get; }

    public ReleaseSigningService ReleaseSigning { get; }

    public ReleaseArchiveSigner ReleaseArchiveSigner { get; }

    public UpdateStagingService UpdateStaging { get; }

    public ComponentConfigAdapterService ConfigAdapters { get; }

    public SupportBundleService SupportBundle { get; }

    public SnapshotService Snapshots { get; }

    public ThemeApplyService Apply { get; }

    /// <summary>官方构建 7 天试用/激活码授权（MIT 源码自行编译不受限）。</summary>
    public LicenseService License { get; }

    public static CoreContainer CreateDefault(string? packageRoot = null, string? dataRoot = null, string? licenseBaseUrl = null)
    {
        var root = PackageLocator.Find(packageRoot) ?? Environment.CurrentDirectory;
        var paths = string.IsNullOrWhiteSpace(dataRoot)
            ? AppPaths.CreateDefault(root)
            : new AppPaths(
                Path.GetFullPath(Environment.ExpandEnvironmentVariables(dataRoot.Trim())),
                root);
        paths.EnsureCreated();

        var log = new FileLogService(paths.LogsDirectory);
        var fileSystem = new PhysicalFileSystem();
        var process = new ProcessService();
        var startup = new StartupService();
        var registry = new RegistryQuery();
        var systemInfo = new SystemInfoProvider();
        var windhawk = new WindhawkInspector(registry);
        var installer = new InstallerLauncher(root, log);
        var catalogProvider = new ManifestCatalogProvider(root, log);
        var catalog = catalogProvider.Load();

        var themeStore = new JsonThemeStore(paths.ThemeFilePath, log);
        var settingsStore = new JsonSettingsStore(paths.SettingsFilePath, log);
        var snapshotStore = new JsonSnapshotStore(paths.SnapshotsDirectory, log);

        var scanner = new ComponentScanner(catalog, fileSystem, process, startup, registry, log);
        var conflicts = new ConflictAnalyzer();
        var health = new HealthEvaluator();
        var exporter = new ThemePackExporter(fileSystem, paths, log);
        var themeImport = new ThemeImportService(fileSystem, themeStore, log);
        var themePackImport = new ThemePackImportService(fileSystem, paths, themeImport, log);
        var themeProfiles = new ThemeProfileService(fileSystem, themeStore, log, paths.ProfilesDirectory);
        var icons = new IconPackService(fileSystem, log, paths.IconsDirectory);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dockIcons = new LiquiDockIconService(
            fileSystem,
            log,
            Path.Combine(localAppData, "LiquiDock", "items.txt"),
            Path.Combine(paths.ComponentConfigBackupsDirectory, "liquidock"));
        var release = new ReleaseManifestService(fileSystem, log);
        var releaseSigning = new ReleaseSigningService(fileSystem, log);
        var releaseArchiveSigner = new ReleaseArchiveSigner(release, releaseSigning, fileSystem, log);
        var updateStaging = new UpdateStagingService(release, releaseSigning, fileSystem, log);
        var configAdapters = new ComponentConfigAdapterService(new IComponentConfigAdapter[]
        {
            new MuelleConfigAdapter(fileSystem, log, backupDirectory: Path.Combine(paths.ComponentConfigBackupsDirectory, "muelle")),
            new FlowLauncherConfigAdapter(fileSystem, log, backupDirectory: Path.Combine(paths.ComponentConfigBackupsDirectory, "flow")),
        });
        var supportBundle = new SupportBundleService(paths, log);
        var snapshots = new SnapshotService(snapshotStore, startup, themeStore, log);
        var apply = new ThemeApplyService(exporter, process, startup, log);
        var license = new LicenseService(paths.LicenseFilePath, new HttpLicenseApiClient(licenseBaseUrl));

        return new CoreContainer(
            paths, log, fileSystem, process, startup, registry, systemInfo, windhawk, installer,
            catalogProvider, catalog, themeStore, settingsStore, snapshotStore,
            scanner, conflicts, health, exporter, themeImport, themePackImport, themeProfiles, icons, dockIcons, release, releaseSigning, releaseArchiveSigner, updateStaging, configAdapters, supportBundle, snapshots, apply, license);
    }

    public ConflictContext BuildContext(ThemeDocument theme, IReadOnlyList<ComponentState> states)
        => new ConflictContext
        {
            Theme = theme,
            Components = states,
            System = SystemInfo.GetProfile(),
            WindhawkMods = Windhawk.GetMods(),
            StartupEntries = Startup.List().Select(e => e.Label).ToList(),
        };

    /// <summary>一次扫描 + 校验 + 冲突 + 评分，UI 和 CLI 共用。</summary>
    public HealthReport Check(ThemeDocument theme, IReadOnlyList<ComponentState>? states = null)
    {
        var validation = ThemeValidator.Validate(theme);
        var current = states ?? Scanner.Scan();
        var conflictReport = Conflicts.Analyze(BuildContext(theme, current));
        return Health.Evaluate(theme, current, conflictReport, SystemInfo.GetProfile(), validation);
    }

    /// <summary>构造诊断包数据；只读，不修改配置。</summary>
    public SupportBundleData BuildSupportBundleData(ThemeDocument? theme = null, IReadOnlyList<ComponentState>? states = null)
    {
        theme ??= ThemeStore.Load();
        var current = states ?? Scanner.Scan();
        var report = Check(theme, current);
        var conflicts = Conflicts.Analyze(BuildContext(theme, current));

        return new SupportBundleData
        {
            System = SystemInfo.GetProfile(),
            Theme = theme,
            Settings = SettingsStore.Load(),
            Health = report,
            Conflicts = conflicts,
            Components = current,
            Adapters = ConfigAdapters.PreviewAll(theme, current),
            Snapshots = SnapshotStore.List(50),
            DataRoot = Paths.DataRoot,
            PackageRoot = Paths.PackageRoot,
            Version = CoreInfo.Version,
        };
    }

    public SupportBundleResult CreateSupportBundle(string? outputRoot = null)
    {
        try
        {
            return SupportBundle.Create(BuildSupportBundleData(), outputRoot);
        }
        catch (Exception ex)
        {
            Log.Error("导出诊断包失败", ex);
            throw;
        }
    }
}
