/*
 * 精简设置页 ViewModel（游戏路径、注入方式、主题、壁纸、应用内无损更新与目录入口）
 */

using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using PlumTool.Constants;
using PlumTool.Contracts.Services;
using PlumTool.Helpers;
using PlumTool.Messages;
using PlumTool.Services;
using PlumTool.Services.Background;
using Windows.Storage.Pickers;

namespace PlumTool.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ILocalSettingsService _localSettings;
    private readonly IGameConfigService _gameConfigService;
    private readonly IGameLauncherService _gameLauncherService;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly IBackgroundRenderer _backgroundRenderer;
    private readonly IAppUpdateService _appUpdateService;

    private bool _isLoading = true;
    private CancellationTokenSource? _updateCts;
    private AppUpdateCheckResult? _latestCheckResult;

    [ObservableProperty] private string _gamePath = string.Empty;
    [ObservableProperty] private string _gameInfoSummary = "未配置游戏目录";
    [ObservableProperty] private int _injectionModuleIndex;
    [ObservableProperty] private bool _isConflictCheckEnabled = true;
    [ObservableProperty] private bool _isConflictMainDllOnly = true;

    [ObservableProperty] private int _themeIndex;
    [ObservableProperty] private int _backgroundSourceIndex;
    [ObservableProperty] private string _customBackgroundPath = string.Empty;
    [ObservableProperty] private bool _isCustomBackgroundSelected;

    // 应用内更新状态
    [ObservableProperty] private bool _autoCheckUpdateOnStartup = true;
    [ObservableProperty] private string _gitHubMirrorPrefix = string.Empty;
    [ObservableProperty] private string _updateStatusText = "点击“检查更新”从 GitHub Releases 获取最新版本";
    [ObservableProperty] private string _releaseNotesText = string.Empty;
    [ObservableProperty] private bool _hasReleaseNotes;
    [ObservableProperty] private bool _isApplyingUpdate;
    [ObservableProperty] private bool _isUpdateBusy;
    [ObservableProperty] private bool _canDownloadUpdate;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private bool _isProgressIndeterminate;
    [ObservableProperty] private string _downloadProgressText = string.Empty;

    public string AppVersionText => $"PlumTool v{AppVersionHelper.NumericVersion}";
    public string LatestTagText => _latestCheckResult?.LatestTag ?? string.Empty;
    public string DataDirectoryPath => AppPaths.RootDir;
    public string PluginsDirectoryPath => AppPaths.PluginsDir;

    public SettingsViewModel(
        ILocalSettingsService localSettings,
        IGameConfigService gameConfigService,
        IGameLauncherService gameLauncherService,
        IThemeSelectorService themeSelectorService,
        IBackgroundRenderer backgroundRenderer,
        IAppUpdateService appUpdateService)
    {
        _localSettings = localSettings;
        _gameConfigService = gameConfigService;
        _gameLauncherService = gameLauncherService;
        _themeSelectorService = themeSelectorService;
        _backgroundRenderer = backgroundRenderer;
        _appUpdateService = appUpdateService;
    }

    public async Task LoadAsync()
    {
        _isLoading = true;
        try
        {
            GamePath = await _gameConfigService.GetSavedGamePathAsync() ?? string.Empty;
            await RefreshGameInfoAsync();

            var module = await _gameLauncherService.GetInjectionModuleAsync();
            InjectionModuleIndex = string.Equals(module, "EXE", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

            var conflictEnabled = await _localSettings.ReadSettingAsync(PluginConflictSettings.CheckEnabledKey);
            IsConflictCheckEnabled = conflictEnabled == null || Convert.ToBoolean(conflictEnabled);

            var mainOnly = await _localSettings.ReadSettingAsync(PluginConflictSettings.MainDllOnlyKey);
            IsConflictMainDllOnly = mainOnly == null || Convert.ToBoolean(mainOnly);

            ThemeIndex = _themeSelectorService.Theme switch
            {
                ElementTheme.Light => 1,
                ElementTheme.Dark => 2,
                _ => 0
            };

            var bgSource = (await _localSettings.ReadSettingAsync(LocalSettingsService.BackgroundSourceKey))?.ToString() ?? "Official";
            var bgServer = (await _localSettings.ReadSettingAsync(LocalSettingsService.BackgroundServerKey))?.ToString() ?? "CN";
            CustomBackgroundPath = (await _localSettings.ReadSettingAsync(LocalSettingsService.CustomBackgroundPathKey))?.ToString() ?? string.Empty;

            BackgroundSourceIndex = string.Equals(bgSource, "Custom", StringComparison.OrdinalIgnoreCase)
                ? 2
                : string.Equals(bgServer, "OS", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            IsCustomBackgroundSelected = BackgroundSourceIndex == 2;

            AutoCheckUpdateOnStartup = await _appUpdateService.GetAutoCheckOnStartupAsync();

            // 更新任务进行中切回设置页时，保持当前进度与镜像输入状态不被覆盖
            if (!IsUpdateBusy)
            {
                GitHubMirrorPrefix = await _appUpdateService.GetMirrorPrefixAsync();

                // 若启动静默检查已获取到结果，进入设置页直接展示，无需重复请求
                if (_appUpdateService.LastCheckResult != null)
                {
                    ApplyCheckResult(_appUpdateService.LastCheckResult);
                }
            }
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task RefreshGameInfoAsync()
    {
        if (string.IsNullOrWhiteSpace(GamePath) || !Directory.Exists(GamePath))
        {
            GameInfoSummary = "未配置有效游戏目录";
            return;
        }

        var cfg = await _gameConfigService.LoadGameConfigAsync(GamePath);
        GameInfoSummary = cfg != null
            ? $"检测到：{cfg.ServerType} · 版本 {cfg.Version}"
            : "目录存在，但未读取到完整游戏信息";
    }

    partial void OnInjectionModuleIndexChanged(int value)
    {
        if (_isLoading) return;
        _ = _gameLauncherService.SetInjectionModuleAsync(value == 1 ? "EXE" : "DLL");
    }

    partial void OnIsConflictCheckEnabledChanged(bool value)
    {
        if (_isLoading) return;
        _ = _localSettings.SaveSettingAsync(PluginConflictSettings.CheckEnabledKey, value);
    }

    partial void OnIsConflictMainDllOnlyChanged(bool value)
    {
        if (_isLoading) return;
        _ = _localSettings.SaveSettingAsync(PluginConflictSettings.MainDllOnlyKey, value);
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (_isLoading) return;
        var theme = value switch
        {
            1 => ElementTheme.Light,
            2 => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        _ = _themeSelectorService.SetThemeAsync(theme);
    }

    partial void OnBackgroundSourceIndexChanged(int value)
    {
        IsCustomBackgroundSelected = value == 2;
        if (_isLoading) return;
        _ = ApplyBackgroundSourceAsync(value);
    }

    partial void OnAutoCheckUpdateOnStartupChanged(bool value)
    {
        if (_isLoading) return;
        _ = _appUpdateService.SetAutoCheckOnStartupAsync(value);
    }

    private async Task ApplyBackgroundSourceAsync(int index)
    {
        if (index == 2)
        {
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Custom");
        }
        else
        {
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Official");
            await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundServerKey, index == 1 ? "OS" : "CN");
        }

        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
    }

    [RelayCommand]
    private async Task SaveMirrorPrefixAsync()
    {
        if (!await TryPersistMirrorPrefixAsync(notifyInvalid: true))
        {
            return;
        }

        var msg = string.IsNullOrWhiteSpace(GitHubMirrorPrefix)
            ? "已清空镜像前缀，将直连 GitHub 下载更新。"
            : $"已保存加速镜像前缀：{GitHubMirrorPrefix}";

        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "镜像配置已保存",
            msg,
            NotificationType.Success,
            3000));
    }

    private async Task<bool> TryPersistMirrorPrefixAsync(bool notifyInvalid)
    {
        if (!UpdateVersionHelper.TryNormalizeMirrorPrefix(GitHubMirrorPrefix, out var normalized))
        {
            if (notifyInvalid)
            {
                WeakReferenceMessenger.Default.Send(new NotificationMessage(
                    "加速镜像前缀格式无效",
                    "请填写有效的 http:// 或 https:// 地址（如 https://gh-proxy.org/），或留空直连 GitHub。",
                    NotificationType.Warning,
                    5000));
            }

            return false;
        }

        GitHubMirrorPrefix = normalized;
        await _appUpdateService.SetMirrorPrefixAsync(normalized);
        return true;
    }

    [RelayCommand]
    private async Task CheckForUpdateAsync()
    {
        if (IsUpdateBusy) return;

        if (!await TryPersistMirrorPrefixAsync(notifyInvalid: true))
        {
            return;
        }

        IsUpdateBusy = true;
        UpdateStatusText = "正在连接 GitHub Releases 检查最新版本...";

        try
        {
            var result = await _appUpdateService.CheckForUpdateAsync();
            ApplyCheckResult(result);

            if (!result.Success)
            {
                WeakReferenceMessenger.Default.Send(new NotificationMessage(
                    "检查更新失败",
                    result.ErrorMessage,
                    NotificationType.Warning,
                    5000));
            }
            else if (result.HasUpdate)
            {
                WeakReferenceMessenger.Default.Send(new NotificationMessage(
                    $"发现新版本 {result.LatestTag}",
                    "点击“立即下载并更新”即可自动保留所有插件与配置完成升级。",
                    NotificationType.Success,
                    4500));
            }
            else
            {
                WeakReferenceMessenger.Default.Send(new NotificationMessage(
                    "已是最新版本",
                    $"当前版本 v{result.CurrentVersion} 已是最新。",
                    NotificationType.Information,
                    3000));
            }
        }
        finally
        {
            IsUpdateBusy = false;
        }
    }

    public async Task DownloadAndApplyUpdateAsync()
    {
        if (IsUpdateBusy || _latestCheckResult == null || string.IsNullOrWhiteSpace(_latestCheckResult.DownloadUrl))
        {
            return;
        }

        if (!await TryPersistMirrorPrefixAsync(notifyInvalid: true))
        {
            return;
        }

        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        IsApplyingUpdate = true;
        IsUpdateBusy = true;
        DownloadProgress = 0;
        IsProgressIndeterminate = false;
        DownloadProgressText = "正在连接下载源...";

        try
        {
            var progress = new Progress<AppUpdateDownloadProgress>(p =>
            {
                if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0)
                {
                    IsProgressIndeterminate = false;
                    DownloadProgress = p.Percentage;
                    DownloadProgressText =
                        $"正在下载更新包：{FormatFileSize(p.BytesReceived)} / {FormatFileSize(p.TotalBytes.Value)} ({p.Percentage:F0}%)";
                }
                else
                {
                    IsProgressIndeterminate = true;
                    DownloadProgressText = $"正在下载更新包：{FormatFileSize(p.BytesReceived)}...";
                }
            });

            var zipPath = await _appUpdateService.DownloadUpdatePackageAsync(
                _latestCheckResult.DownloadUrl,
                GitHubMirrorPrefix,
                progress,
                ct);

            await LaunchUpdateFromZipCoreAsync(zipPath, deleteSourceZipAfterUpdate: true, ct);
        }
        catch (OperationCanceledException)
        {
            DownloadProgressText = "已取消下载更新。";
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "已取消更新",
                "下载任务已中止，你可以调整加速镜像前缀后重试。",
                NotificationType.Information,
                3500));
        }
        catch (Exception ex)
        {
            DownloadProgressText = $"更新失败：{ex.Message}";
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "在线更新失败",
                $"{ex.Message}（也可尝试填写加速镜像前缀或改用本地 ZIP 无损更新）",
                NotificationType.Error,
                6500));
        }
        finally
        {
            IsApplyingUpdate = false;
            IsUpdateBusy = false;
            IsProgressIndeterminate = false;
        }
    }

    public async Task ApplyLocalZipUpdateAsync(string zipFilePath)
    {
        if (IsUpdateBusy || string.IsNullOrWhiteSpace(zipFilePath))
        {
            return;
        }

        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        IsApplyingUpdate = true;
        IsUpdateBusy = true;
        IsProgressIndeterminate = true;

        try
        {
            await LaunchUpdateFromZipCoreAsync(zipFilePath, deleteSourceZipAfterUpdate: false, ct);
        }
        catch (OperationCanceledException)
        {
            DownloadProgressText = "已取消更新。";
        }
        catch (Exception ex)
        {
            DownloadProgressText = $"本地更新失败：{ex.Message}";
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "本地更新失败",
                ex.Message,
                NotificationType.Error,
                6000));
        }
        finally
        {
            IsApplyingUpdate = false;
            IsUpdateBusy = false;
            IsProgressIndeterminate = false;
        }
    }

    private async Task LaunchUpdateFromZipCoreAsync(string zipFilePath, bool deleteSourceZipAfterUpdate, CancellationToken ct)
    {
        IsProgressIndeterminate = true;
        DownloadProgressText = "正在校验更新包并智能合并主插件 config.ini...";

        var launched = await _appUpdateService.PrepareAndLaunchUpdateAsync(
            zipFilePath,
            deleteSourceZipAfterUpdate,
            ct);
        if (!launched)
        {
            DownloadProgressText = "已取消管理员授权，本次更新未执行。";
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "更新已取消",
                "未获得目录写入权限，软件将继续保持当前版本运行。",
                NotificationType.Warning,
                4000));
            return;
        }

        DownloadProgressText = "准备完成，正在退出并启动新版 PlumTool...";
        await Task.Delay(200, CancellationToken.None);
        Environment.Exit(0);
    }

    [RelayCommand]
    private void CancelUpdate()
    {
        _updateCts?.Cancel();
    }

    [RelayCommand]
    private void OpenReleasesPage()
    {
        var url = !string.IsNullOrWhiteSpace(_latestCheckResult?.ReleasePageUrl)
            ? _latestCheckResult.ReleasePageUrl
            : ApiEndpoints.GitHubReleasesPageUrl;
        OpenUrl(url);
    }

    private void ApplyCheckResult(AppUpdateCheckResult result)
    {
        _latestCheckResult = result;
        OnPropertyChanged(nameof(LatestTagText));

        if (!result.Success)
        {
            CanDownloadUpdate = false;
            HasReleaseNotes = false;
            ReleaseNotesText = string.Empty;
            UpdateStatusText = result.ErrorMessage;
            return;
        }

        var sizeText = result.AssetSizeBytes > 0 ? $"，{FormatFileSize(result.AssetSizeBytes)}" : string.Empty;
        if (result.HasUpdate)
        {
            CanDownloadUpdate = !string.IsNullOrWhiteSpace(result.DownloadUrl);
            UpdateStatusText = CanDownloadUpdate
                ? $"发现新版本：{result.LatestTag}（{result.AssetName}{sizeText}）"
                : $"发现新版本：{result.LatestTag}（该 Release 未附带 ZIP 便携包，请前往 Releases 页面查看）";
        }
        else
        {
            CanDownloadUpdate = false;
            UpdateStatusText = $"当前已是最新版本（当前 v{result.CurrentVersion} / 远端最新 {result.LatestTag}）";
        }

        ReleaseNotesText = result.ReleaseNotes;
        HasReleaseNotes = !string.IsNullOrWhiteSpace(result.ReleaseNotes);
    }

    [RelayCommand]
    private async Task AutoDetectGamePathAsync()
    {
        var detected = await GamePathFinder.FindGamePathAsync();
        if (string.IsNullOrWhiteSpace(detected))
        {
            WeakReferenceMessenger.Default.Send(new NotificationMessage(
                "未找到游戏目录",
                "未能在注册表或常见默认路径中自动识别游戏，请手动选择游戏安装目录。",
                NotificationType.Warning,
                5000));
            return;
        }

        GamePath = detected;
        await _gameConfigService.SaveGamePathAsync(detected);
        await RefreshGameInfoAsync();
        WeakReferenceMessenger.Default.Send(new GamePathChangedMessage(detected));
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "自动识别成功",
            $"已识别游戏目录：{detected}",
            NotificationType.Success,
            4000));
    }

    [RelayCommand]
    private async Task BrowseGamePathAsync()
    {
        var folder = await FilePickerService.PickFolderAsync(null, PickerLocationId.ComputerFolder);
        if (string.IsNullOrWhiteSpace(folder)) return;

        GamePath = folder;
        await _gameConfigService.SaveGamePathAsync(folder);
        await RefreshGameInfoAsync();
        WeakReferenceMessenger.Default.Send(new GamePathChangedMessage(folder));
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "游戏路径已保存",
            folder,
            NotificationType.Success,
            3500));
    }

    [RelayCommand]
    private async Task BrowseCustomBackgroundAsync()
    {
        var file = await FilePickerService.PickOpenFileAsync(
            null,
            new[] { ("静态图片文件", new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp" }) },
            PickerLocationId.PicturesLibrary);

        if (string.IsNullOrWhiteSpace(file)) return;

        CustomBackgroundPath = file;
        await _localSettings.SaveSettingAsync(LocalSettingsService.CustomBackgroundPathKey, file);
        await _localSettings.SaveSettingAsync(LocalSettingsService.BackgroundSourceKey, "Custom");
        BackgroundSourceIndex = 2;
        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
    }

    [RelayCommand]
    private void RefreshWallpaper()
    {
        _backgroundRenderer.ClearImageCaches();
        WeakReferenceMessenger.Default.Send(new BackgroundRefreshMessage());
        WeakReferenceMessenger.Default.Send(new NotificationMessage(
            "壁纸已刷新",
            "正在重新同步主页壁纸。",
            NotificationType.Information,
            2500));
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (!string.IsNullOrWhiteSpace(GamePath) && Directory.Exists(GamePath))
        {
            OpenFolder(GamePath);
        }
    }

    [RelayCommand]
    private void OpenPluginsFolder()
    {
        Directory.CreateDirectory(AppPaths.PluginsDir);
        OpenFolder(AppPaths.PluginsDir);
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        AppPaths.EnsureDirectories();
        OpenFolder(AppPaths.RootDir);
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, Verb = "open" });
        }
        catch
        {
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
        }
    }
}
